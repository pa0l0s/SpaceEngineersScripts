using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 7: the engine and the alarm thresholds as plain logic.</summary>
public class Unit7
{
    [Theory(DisplayName = "t7 EngineWanted: progi wlaczenia i wylaczenia, rezerwa lotu")]
    // running, batteries, hydrogen -> runs
    [InlineData(false, 0.19, 1.0, true)]
    [InlineData(false, 0.21, 1.0, false)]
    [InlineData(true, 0.49, 1.0, true)]
    [InlineData(true, 0.51, 1.0, false)]
    [InlineData(false, 0.10, 0.32, false)]      // just above the reserve: not started for that
    [InlineData(true, 0.10, 0.32, true)]        // a running one goes on down to the reserve
    [InlineData(false, 0.04, 0.32, true)]
    [InlineData(false, 0.06, 0.25, false)]
    [InlineData(true, 0.06, 0.25, true)]        // started below 5%, stops at 10%
    [InlineData(true, 0.11, 0.25, false)]
    [InlineData(false, 0.04, 0.25, true)]
    [InlineData(false, -1.0, 0.25, true)]       // no battery left to measure
    [InlineData(false, 0.10, -1.0, true)]       // no tank to keep a reserve in
    public void Engine(bool on, double bat, double h2, bool runs) { Assert.Equal(runs, Program.TestEngineWanted(on, bat, h2)); }

    [Theory(DisplayName = "t7 Low: alarm gasnie dopiero powyzej progu z zapasem")]
    [InlineData(0.24, false, true)]
    [InlineData(0.26, false, false)]
    [InlineData(0.26, true, true)]
    [InlineData(0.29, true, false)]
    [InlineData(-1.0, true, false)]             // nothing to measure
    public void Alarm(double value, bool was, bool low) { Assert.Equal(low, Program.TestLow(value, 0.25, 0.03, was)); }
}

/// <summary>Task 7: generators and the hydrogen engine of the mock ship.</summary>
public class Gas7
{
    static readonly Color Yellow = new Color(255, 200, 0), White = new Color(255, 255, 255);

    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Gas7()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Sensor.F["DetectedEntities"] = a => null;
        var box = w.CargoOf(ship.Containers[0]);
        foreach (string kind in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm", "AntiPersonnelTurret_Mag" }) box.Add("AmmoMagazine", kind, 100);
    }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    void Ice(double kg = 1000) { w.CargoOf(ship.Containers[1]).Add("Ore", "Ice", kg); }
    void H2(double part) { foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = part; }
    void O2(double part) { foreach (var t in ship.OxygenTanks) t.V["FilledRatio"] = part; }
    void Bat(double part) { foreach (var b in ship.Batteries) b.V["CurrentStoredPower"] = (float)(3 * part); }
    void Fuel() { foreach (var r in ship.Reactors) w.CargoOf(r).Add("Ingot", "Uranium", 5); }
    void Dock() { ship.Connector.V["Status"] = MyShipConnectorStatus.Connected; }
    void Levels(double h2, double o2) { H2(h2); O2(o2); w.Sec(3); }
    void Battery(double part) { Bat(part); w.Sec(3); }
    void Gens(bool on) { Assert.Equal(6, ship.Generators.Count); foreach (var g in ship.Generators) Assert.Equal(on, g.Get<bool>("Enabled")); }
    void Engine(bool on) { Assert.Equal(on, ship.Engine.Get<bool>("Enabled")); }
    string Text() { return w.Screen(ship.Pb, 0).Get<string>("Text"); }
    int Switches() { return ship.Generators.Concat(new[] { ship.Engine }).Sum(b => b.Log.Count(n => n == "Enabled")); }

    [Fact(DisplayName = "t7 wodor 100%, tlen 100%: generatory wylaczone")]
    public void Full() { Ice(); Start(); Gens(false); }

    [Fact(DisplayName = "t7 wodor 89%: wlaczone; rosnie do 95%: nadal wlaczone; 99%: wylaczone")]
    public void Hydrogen()
    {
        Ice(); Start();
        Levels(0.95, 1); Gens(false);
        Levels(0.89, 1); Gens(true);
        Levels(0.95, 1); Gens(true);
        Levels(0.992, 1); Gens(false);
        Levels(0.95, 1); Gens(false);
    }

    [Fact(DisplayName = "t7 wodor 100%, tlen 49%: wlaczone do tlenu 90%")]
    public void Oxygen()
    {
        Ice(); Start();
        Levels(1, 0.49); Gens(true);
        Levels(1, 0.85); Gens(true);
        Levels(1, 0.91); Gens(false);
        Levels(1, 0.6); Gens(false);
    }

    [Fact(DisplayName = "t7 brak lodu: wylaczone, alarm MALO TLENU przy tlenie 40%")]
    public void NoIce()
    {
        Start();
        Levels(0.8, 0.6);
        Gens(false);
        Assert.DoesNotContain("MALO TLENU", Text());
        foreach (var l in ship.Lights) Assert.Equal(White, l.Get<Color>("Color"));
        Levels(0.8, 0.4);
        Gens(false);
        Assert.Contains("! MALO TLENU, BRAK LODU", Text());
        foreach (var l in ship.Lights) Assert.Equal(Yellow, l.Get<Color>("Color"));
        Levels(0.8, 0.52);                                            // above the threshold, inside the margin
        Assert.Contains("MALO TLENU", Text());
        Levels(0.8, 0.6);
        Assert.DoesNotContain("MALO TLENU", Text());
    }

    [Fact(DisplayName = "t7 zadokowany i wodor rosnie: generatory wylaczone")]
    public void Docked()
    {
        Ice(); Start();
        Levels(0.5, 1); Gens(true);
        Dock();
        H2(0.5); w.Sec(2); Gens(false);                               // the base is given its chance
        for (int i = 1; i <= 30; i++) { H2(0.5 + i * 0.01); w.Sec(1); Gens(false); }
    }

    [Fact(DisplayName = "t7 zadokowany, baza nic nie daje: po 15 s wlasny lod, az do pelna")]
    public void DockedDry()
    {
        foreach (var g in ship.Generators) g.V["Enabled"] = false;   // as left by the last stay
        Ice(); Dock(); H2(0.5); Start();                              // 8 s in port
        Gens(false);
        w.Sec(12);
        Gens(true);
        Levels(0.7, 1); Gens(true);                                   // its own gas: not taken for the base
        Levels(1, 1); Gens(false);
    }

    [Fact(DisplayName = "t7 generatory dostaja lod z ladowni")]
    public void Feed()
    {
        Ice(); Start();
        Assert.Equal(0, ship.Generators.Sum(g => w.CargoOf(g).Amount("Ice")));
        Levels(0.5, 1);
        Assert.Equal(1000, ship.Generators.Sum(g => w.CargoOf(g).Amount("Ice")));
    }

    [Fact(DisplayName = "t7 reaktor pracuje, baterie 10%: silnik wodorowy wylaczony")]
    public void ReactorWorks()
    {
        Fuel(); Start();
        Battery(0.1);
        Engine(false);
        Assert.DoesNotContain("SILNIK", Text());
    }

    [Fact(DisplayName = "t7 reaktor z moca bez uranu w ekwipunku tez pracuje; wylaczony nie")]
    public void ReactorOutput()
    {
        foreach (var r in ship.Reactors) r.V["CurrentOutput"] = 5f;
        Start();
        Battery(0.1); Engine(false);
        foreach (var r in ship.Reactors) r.V["Enabled"] = false;
        w.Sec(3); Engine(true);
    }

    [Fact(DisplayName = "t7 reaktory bez uranu, baterie 19%: wlaczony; baterie 50%: wylaczony")]
    public void Empty()
    {
        Start(); Engine(false);
        Battery(0.3); Engine(false);
        Battery(0.19); Engine(true);
        Assert.Contains("! SILNIK H2 PRACUJE", Text());
        Assert.Contains("! BRAK URANU", Text());
        foreach (var l in ship.Lights) Assert.Equal(White, l.Get<Color>("Color"));        // neither turns the lights yellow
        Battery(0.45); Engine(true);
        Battery(0.51); Engine(false);
        Battery(0.3); Engine(false);
    }

    [Fact(DisplayName = "t7 reaktory bez uranu, wodor 25%, baterie 10%: wylaczony; baterie 4%: wlaczony")]
    public void Reserve()
    {
        Start();
        H2(0.25); Battery(0.11); Engine(false);
        Battery(0.04); Engine(true);
        Battery(0.08); Engine(true);
        Battery(0.11); Engine(false);
        Battery(0.08); Engine(false);
    }

    [Fact(DisplayName = "t7 w porcie: silnik wylaczony")]
    public void Port()
    {
        Start();
        Battery(0.04); Engine(true);
        Dock(); w.Sec(3); Engine(false);
    }

    [Fact(DisplayName = "t7 generator i silnik z Ignore: nietkniete")]
    public void Ignored()
    {
        ship.Generators[0].V["CustomName"] = "Gen Ignore";
        ship.Engine.V["CustomName"] = "Engine Ignore";
        Ice(); Start();
        Levels(0.5, 1); Battery(0.04);
        Levels(1, 1);
        Assert.Equal(0, ship.Generators[0].Writes);
        Assert.Equal(0, ship.Engine.Writes);
        Assert.False(ship.Generators[1].Get<bool>("Enabled"));
    }

    [Theory(DisplayName = "t7 przejecie: pracujacy silnik i generatory pracuja dalej")]
    [InlineData(false)]
    [InlineData(true)]
    public void Takeover(bool docked)
    {
        Ice();
        w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);
        w.Sec(8);
        Levels(0.5, 1); Battery(0.04);
        if (docked)
        {
            Dock(); w.Sec(20);                                        // the base gives nothing: own ice
            Battery(0.04); Engine(false);
        }
        else Engine(true);
        Gens(true);
        w.Halt(ship.Pb);
        Levels(0.95, 1); Battery(0.3);                                // between the thresholds: only the blocks tell what was on
        int at = Switches();
        w.Sec(12);
        Assert.True(World.Fld<bool>(second, "_main"));
        Gens(true);
        Engine(!docked);
        Assert.Equal(at, Switches());
    }

    [Fact(DisplayName = "t7 bez zmiany stanu zero przelaczen")]
    public void Steady()
    {
        Ice(); Start();
        Levels(0.5, 1); Battery(0.04);
        int at = Switches();
        w.Sec(20);
        Assert.Equal(at, Switches());
    }

    [Fact(DisplayName = "t7 alarm Malo wodoru gasnie dopiero powyzej progu z zapasem")]
    public void HydrogenMargin()
    {
        Start();
        H2(0.26); w.Sec(3); Assert.DoesNotContain("Malo wodoru", Text());
        H2(0.24); w.Sec(3); Assert.Contains("Malo wodoru", Text());
        H2(0.26); w.Sec(3); Assert.Contains("Malo wodoru", Text());
        foreach (var l in ship.Lights) Assert.Equal(Yellow, l.Get<Color>("Color"));
        H2(0.29); w.Sec(3); Assert.DoesNotContain("Malo wodoru", Text());
        foreach (var l in ship.Lights) Assert.Equal(White, l.Get<Color>("Color"));
    }

    [Fact(DisplayName = "t7 alarm Malo amunicji gasnie dopiero powyzej progu z zapasem")]
    public void AmmoMargin()
    {
        Start();
        var box = w.CargoOf(ship.Containers[0]);
        box.Add("AmmoMagazine", "NATO_25x184mm", -45); w.Sec(3); Assert.DoesNotContain("Malo amunicji", Text());     // 55
        box.Add("AmmoMagazine", "NATO_25x184mm", -10); w.Sec(3); Assert.Contains("Malo amunicji", Text());           // 45
        box.Add("AmmoMagazine", "NATO_25x184mm", 10); w.Sec(3); Assert.Contains("Malo amunicji", Text());            // 55
        box.Add("AmmoMagazine", "NATO_25x184mm", 6); w.Sec(3); Assert.DoesNotContain("Malo amunicji", Text());       // 61
    }

    const string NoPower = "! BRAK ZASILANIA: silnik H2 niedostepny";

    [Theory(DisplayName = "t7 silnik potrzebny, a zaden nie moze ruszyc: nie pisze, ze pracuje, tylko ze brak zasilania")]
    [InlineData("damaged")]
    [InlineData("destroyed")]
    [InlineData("missing")]
    [InlineData("ignore")]
    public void NoEngine(string how)
    {
        if (how == "missing") w.Destroy(ship.Engine);
        if (how == "ignore") ship.Engine.V["CustomName"] = "Engine Ignore";
        Start();
        if (how == "damaged") ship.Engine.V["IsFunctional"] = false;
        if (how == "destroyed") w.Destroy(ship.Engine);
        Assert.DoesNotContain("BRAK ZASILANIA", Text());             // batteries full: not wanted
        int writes = ship.Engine.Writes;
        Battery(0.1);
        Assert.DoesNotContain("SILNIK H2 PRACUJE", Text());
        Assert.Contains(NoPower, Text());
        Assert.Equal(writes, ship.Engine.Writes);
        foreach (var l in ship.Lights) Assert.NotEqual(Yellow, l.Get<Color>("Color"));    // a destroyed engine is a hit: red
        Battery(0.6);
        Assert.DoesNotContain("BRAK ZASILANIA", Text());
    }

    [Theory(DisplayName = "t7 baterie, ktore nie oddaja pradu (Recharge, wylaczone), nie licza sie dla silnika")]
    [InlineData(true)]
    [InlineData(false)]
    public void IdleBatteries(bool recharge)
    {
        Start();
        Bat(0.1);
        for (int i = 0; i < 3; i++)
        {
            var b = ship.Batteries[i];
            b.V["CurrentStoredPower"] = 3f;
            if (recharge) b.V["ChargeMode"] = ChargeMode.Recharge; else b.V["Enabled"] = false;
        }
        w.Sec(3);                                                     // all together 49%, those that feed the ship 10%
        Engine(true);
    }

    [Fact(DisplayName = "t7 przejecie w porcie przez blok, ktory byl glowny w locie: generatory pracuja dalej")]
    public void TakeoverAfterFlight()
    {
        Ice();
        w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);
        w.Sec(8);
        w.Halt(ship.Pb); w.Sec(12);                                   // the second works in flight
        Assert.True(World.Fld<bool>(second, "_main"));
        w.Halt(ship.Pb, false); w.Sec(8);
        Assert.False(World.Fld<bool>(second, "_main"));
        Levels(0.5, 1); Dock(); w.Sec(25);                            // the base gives nothing: own ice
        Gens(true);
        w.Halt(ship.Pb); w.Sec(12);
        Assert.True(World.Fld<bool>(second, "_main"));
        Gens(true);
    }

    [Theory(DisplayName = "t7 brak zbiornika tlenu i lodu: alarm MALO TLENU")]
    [InlineData(true)]
    [InlineData(false)]
    public void NoOxygenTank(bool missing)
    {
        if (missing) foreach (var t in ship.OxygenTanks) w.Destroy(t);
        Start();
        if (!missing) foreach (var t in ship.OxygenTanks) t.V["IsFunctional"] = false;
        w.Sec(3);
        Assert.Contains("! MALO TLENU, BRAK LODU", Text());
        foreach (var l in ship.Lights) Assert.Equal(Yellow, l.Get<Color>("Color"));
        Ice(); w.Sec(3);
        Assert.DoesNotContain("MALO TLENU", Text());
        Gens(true);
    }

    [Fact(DisplayName = "t7 lod trafia do nastepnego generatora, gdy pierwszy nie ma polaczenia")]
    public void FeedCut()
    {
        var box = w.CargoOf(ship.Containers[1]).Inv;
        var move = box.F["TransferItemTo"];
        var cut = w.CargoOf(ship.Generators[0]).Inv.O;
        box.F["TransferItemTo"] = a => ReferenceEquals(a[0], cut) ? (object)false : move(a);
        Ice(); Start();
        Levels(0.5, 1);
        Assert.Equal(0, w.CargoOf(ship.Generators[0]).Amount("Ice"));
        Assert.Equal(1000, w.CargoOf(ship.Generators[1]).Amount("Ice"));
    }

    [Fact(DisplayName = "t7 zniszczone reaktory: silnik rusza")]
    public void ReactorsDestroyed()
    {
        Fuel(); Start();
        foreach (var r in ship.Reactors) w.Destroy(r);
        Battery(0.1);
        Engine(true);
    }

    [Theory(DisplayName = "t7 brak zbiornikow: nic sie nie wywraca")]
    [InlineData(true)]
    [InlineData(false)]
    public void NoTanks(bool missing)
    {
        var tanks = ship.HydrogenTanks.Concat(ship.OxygenTanks).ToList();
        if (missing) foreach (var t in tanks) w.Destroy(t);
        Ice(); Start();
        if (!missing) foreach (var t in tanks) w.Destroy(t);
        w.Sec(3);
        Gens(true);                                                   // no tank to breathe from: they make it on demand
        Battery(0.1);
        Engine(true);
    }

    [Theory(DisplayName = "t7 brak generatorow: nic sie nie wywraca")]
    [InlineData(true)]
    [InlineData(false)]
    public void NoGenerators(bool missing)
    {
        if (missing) foreach (var g in ship.Generators) w.Destroy(g);
        Ice(); Start();
        if (!missing) foreach (var g in ship.Generators) w.Destroy(g);
        int writes = ship.Generators.Sum(g => g.Writes);
        Levels(0.5, 0.4);
        Assert.Equal(writes, ship.Generators.Sum(g => g.Writes));
        Assert.Equal(1000, w.CargoOf(ship.Containers[1]).Amount("Ice"));
    }
}
