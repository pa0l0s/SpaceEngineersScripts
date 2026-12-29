using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;
using VRage.Game;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 6: which state wins, as plain logic.</summary>
public class Unit6
{
    [Theory(DisplayName = "t6 LightState: najwyzszy stan z tabeli wygrywa")]
    // flee, hit, foe, low, repair, docked -> 0 flee, 1 hit, 2 enemy, 3 low, 4 repair, 5 docked, 6 calm
    [InlineData(true, true, true, true, true, true, 0)]
    [InlineData(false, true, true, true, true, true, 1)]
    [InlineData(false, false, true, true, true, true, 2)]
    [InlineData(false, false, false, true, true, true, 3)]
    [InlineData(false, false, false, false, true, true, 4)]
    [InlineData(false, false, false, false, false, true, 5)]
    [InlineData(false, false, false, false, false, false, 6)]
    public void State(bool flee, bool hit, bool foe, bool low, bool repair, bool docked, int state)
    {
        Assert.Equal(state, Program.TestLightState(flee, hit, foe, low, repair, docked));
    }
}

/// <summary>Task 6: the lights of the mock ship show its state.</summary>
public class Lights6
{
    static readonly Color Red = new Color(255, 0, 0), Orange = new Color(255, 110, 0), Yellow = new Color(255, 200, 0),
        Green = new Color(0, 255, 0), White = new Color(255, 255, 255), Other = new Color(1, 2, 3);
    const float Fast = 0.5f, Slow = 1.5f, Steady = 0;

    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Lights6()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Def.V["FleeTrigger"] = FleeTrigger.Always;
        ship.Sensor.F["DetectedEntities"] = a => null;
        // Enough of every kind: an empty hold is "low on ammunition".
        var box = w.CargoOf(ship.Containers[0]);
        foreach (string kind in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm", "AntiPersonnelTurret_Mag" }) box.Add("AmmoMagazine", kind, 100);
        foreach (var l in ship.Lights) l.V["Color"] = Other;         // whatever the lights showed before
    }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    int Writes() { return ship.Lights.Sum(l => l.Writes); }
    void LowHydrogen() { foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.2; }
    void Damage() { w.Slim(ship.Gyros[1]).V["CurrentDamage"] = 100f; }
    void Dock() { ship.Connector.V["Status"] = MyShipConnectorStatus.Connected; }

    void Enemy(bool there)
    {
        var turret = ship.Gatlings[2];
        turret.V["HasTarget"] = there;
        turret.F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(7, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero,
            MyRelationsBetweenPlayerAndBlock.Enemies, new BoundingBoxD(), 1);
    }

    // Nobody aboard, and the Move block flies where the Defensive block sends it.
    void Flee()
    {
        ship.Pit.V["IsUnderControl"] = false;
        w.Sec(12);
        ship.Move.V["IsAutoPilotEnabled"] = true;
        ship.Move.V["CurrentWaypoint"] = new P(typeof(IMyAutopilotWaypoint)).O;
        ship.Def.V["IsFleeing"] = true;
        w.Sec(2);
    }

    static void Shows(P light, Color color, float blink)
    {
        Assert.Equal(color, light.Get<Color>("Color"));
        Assert.Equal(blink, light.Get<float>("BlinkIntervalSeconds"));
        Assert.Equal(50f, light.Get<float>("BlinkLength"));
    }

    void All(Color color, float blink)
    {
        Assert.Equal(15, ship.Lights.Count);
        foreach (var l in ship.Lights) Shows(l, color, blink);
    }

    [Fact(DisplayName = "t6 ucieczka: czerwone szybkie")]
    public void Fleeing() { Start(); Flee(); All(Red, Fast); }

    [Fact(DisplayName = "t6 obrazenia: czerwone wolne")]
    public void Hit()
    {
        Start();
        Damage();
        w.Sec(3);
        All(Red, Slow);
        w.Sec(26);                                                    // the hit came within 2.5 s: still under 30 s
        All(Red, Slow);
        w.Sec(5);
        All(White, Steady);
    }

    [Fact(DisplayName = "t6 wrog: pomaranczowe")]
    public void Foe()
    {
        Start();
        Enemy(true);
        w.Sec(2);
        All(Orange, Steady);
        Enemy(false);
        w.Sec(57);                                                    // as long as the screen says a fight lasts
        All(Orange, Steady);
        w.Sec(5);
        All(White, Steady);
    }

    [Fact(DisplayName = "t6 malo wodoru: zolte")]
    public void Low() { Start(); LowHydrogen(); w.Sec(3); All(Yellow, Slow); }

    [Fact(DisplayName = "t6 malo amunicji: zolte")]
    public void LowAmmunition()
    {
        Start();
        w.CargoOf(ship.Containers[0]).Add("AmmoMagazine", "NATO_25x184mm", -60);
        w.Sec(3);
        All(Yellow, Slow);
    }

    [Fact(DisplayName = "t6 zadokowany: zielone")]
    public void Docked() { Start(); Dock(); w.Sec(3); All(Green, Steady); }

    [Fact(DisplayName = "t6 spokoj: biale")]
    public void Calm() { Start(); All(White, Steady); }

    [Fact(DisplayName = "t6 pilot w fotelu, wrog, Defensive ma wspolrzedne ucieczki, Move wylaczony: pomaranczowe")]
    public void DefensiveWantsToFleeWithPilot()
    {
        Start();
        Enemy(true);
        ship.Def.V["IsFleeing"] = true;                 // the game: true as soon as it has flee coordinates
        w.Sec(3);
        Assert.False(ship.Move.Get<bool>("Enabled"));
        All(Orange, Steady);
        Assert.DoesNotContain("Ucieczka: LECI", w.Screen(ship.Pb, 0).Get<string>("Text"));
    }

    [Fact(DisplayName = "t6 zadokowany, blok Move z Ignore leci z Defensive: czerwone szybkie")]
    public void FlyingFleeBeatsDock()
    {
        ship.Move.V["CustomName"] = "AI Move Ignore";   // the script does not switch it off
        Start();
        Dock();
        ship.Def.V["IsFleeing"] = true;
        Route();
        All(Red, Fast);
    }

    [Fact(DisplayName = "t6 zadokowany, Defensive ucieka, blok Move wylaczony przez skrypt: zielone")]
    public void FleeBeatsDock()
    {
        Start();
        Dock();
        w.Sec(2);
        All(Green, Steady);
        // Docked, the script starts no flee and switches a Move block off: nothing flies, whatever Defensive wants.
        ship.Def.V["IsFleeing"] = true;
        ship.Move.V["Enabled"] = true;
        ship.Move.V["IsAutoPilotEnabled"] = true;
        ship.Move.V["CurrentWaypoint"] = new P(typeof(IMyAutopilotWaypoint)).O;
        w.Sec(3);
        Assert.False(ship.Move.Get<bool>("Enabled"));
        All(Green, Steady);
    }

    [Fact(DisplayName = "t6 bez zmiany stanu zero zapisow")]
    public void NoWrites()
    {
        Start();
        ship.Lights[3].V["Color"] = Other;                            // by hand: a script that compares in every second would undo it
        int at = Writes();
        w.Sec(10);
        Assert.Equal(at, Writes());
        Assert.Equal(Other, ship.Lights[3].Get<Color>("Color"));
    }

    void Route()
    {
        ship.Move.V["Enabled"] = true;
        ship.Move.V["IsAutoPilotEnabled"] = true;
        ship.Move.V["CurrentWaypoint"] = new P(typeof(IMyAutopilotWaypoint)).O;
        w.Sec(3);
    }

    [Fact(DisplayName = "t6 trasa ustawiona recznie z pilotem na pokladzie nie miga na czerwono")]
    public void RouteWithPilot()
    {
        Start();
        Route();
        Assert.True(p.TestFleeing());
        Assert.Contains("Ucieczka: LECI", w.Screen(ship.Pb, 0).Get<string>("Text"));
        All(White, Steady);
    }

    [Fact(DisplayName = "t6 trasa bez pilota miga na czerwono")]
    public void RouteAway()
    {
        ship.Def.V["FleeTrigger"] = FleeTrigger.Never;
        Start();
        ship.Pit.V["IsUnderControl"] = false;
        w.Sec(12);
        Route();
        All(Red, Fast);
    }

    [Fact(DisplayName = "t6 swiatlo z Ignore nietkniete")]
    public void Ignored()
    {
        ship.Lights[2].V["CustomName"] = "Lamp Ignore";
        Start();
        LowHydrogen();
        w.Sec(3);
        Assert.Equal(0, ship.Lights[2].Writes);
        Shows(ship.Lights[1], Yellow, Slow);
    }

    [Fact(DisplayName = "t6 nowe swiatlo po Refresh dostaje biezacy stan")]
    public void NewLight()
    {
        Start();
        var added = w.Add<IMyInteriorLight>("New light", "Color", Other);
        LowHydrogen();
        w.Sec(4);
        Assert.Equal(0, added.Writes);                                // not known yet
        int at = Writes();
        w.Tick("odswiez");
        w.Sec(3);
        Shows(added, Yellow, Slow);
        Assert.Equal(at, Writes());                                   // the others show it already
    }

    [Fact(DisplayName = "t6 wylaczone swiatlo zostaje wylaczone")]
    public void SwitchedOff()
    {
        ship.Lights[4].V["Enabled"] = false;
        Start();
        LowHydrogen();
        w.Sec(3);
        Assert.False(ship.Lights[4].Get<bool>("Enabled"));
        Assert.DoesNotContain("Enabled", ship.Lights[4].Log);
        Shows(ship.Lights[4], Yellow, Slow);
    }

    [Fact(DisplayName = "t6 uszkodzone swiatlo dostaje stan i po naprawie nie pokazuje starego")]
    public void DamagedLight()
    {
        Start();
        ship.Lights[5].V["IsFunctional"] = false;
        LowHydrogen();
        w.Sec(3);
        Shows(ship.Lights[5], Yellow, Slow);
    }

    [Theory(DisplayName = "t6 przejecie bez zmiany stanu: zero zapisow w swiatla")]
    [InlineData(false)]
    [InlineData(true)]
    public void TakeoverSteady(bool low)
    {
        if (low) LowHydrogen();
        w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);
        w.Sec(10);
        All(low ? Yellow : White, low ? Slow : Steady);
        int at = Writes();
        w.Halt(ship.Pb);
        w.Sec(12);
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.Equal(at, Writes());
    }

    [Fact(DisplayName = "t6 przejecie przy innym stanie: kazde swiatlo zapisane raz")]
    public void TakeoverChanged()
    {
        w.Boot(ship.Pb);
        w.Boot(ship.Pb2);
        w.Sec(10);
        w.Halt(ship.Pb);
        foreach (var l in ship.Lights) l.Log.Clear();
        LowHydrogen();
        w.Sec(12);
        All(Yellow, Slow);
        foreach (var l in ship.Lights) Assert.Equal(new[] { "Color", "BlinkIntervalSeconds" }, l.Log);
    }
}
