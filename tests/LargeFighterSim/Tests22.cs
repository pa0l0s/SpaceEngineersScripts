using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 22: hits again and again with no enemy in sight switch the turrets to neutrals, for a while.</summary>
public class Neutral22
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies;

    readonly World w = new World();
    readonly Ship ship;
    Program p;
    float damage;

    public Neutral22() { ship = new Ship(w); ship.Pit.V["IsMainCockpit"] = true; }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }

    // One blow: several blocks at once, each more damaged than before.
    void Blow()
    {
        damage += 100f;
        foreach (var b in ship.Gyros.Take(2).Concat(ship.Decoys.Take(2))) w.Slim(b).V["CurrentDamage"] = damage;
    }

    // n blows, gap s apart.
    void Fire(int n, double gap = 2.5) { for (int i = 0; i < n; i++) { Blow(); w.Sec(gap); } }

    bool On { get { return World.Fld<bool>(p, "_neut"); } }
    void AssertNeutrals(bool on) { Assert.Equal(on, On); Assert.All(ship.Turrets, t => Assert.Equal(on, t.Get<bool>("TargetNeutrals"))); }
    string Panel { get { return w.Screen(ship.Pb).Get<string>("Text"); } }

    void Enemy()
    {
        ship.Gatlings[0].V["HasTarget"] = true;
        var at = World.Matrix(ship.Pit).Translation + new Vector3D(0, 0, 900);
        ship.Gatlings[0].F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(7, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, Foe, new BoundingBoxD(at - 10, at + 10), 1);
    }

    [Fact(DisplayName = "t22 ostrzal bez wroga w zasiegu: wiezyczki biora neutralnych, 60 s po ostatnim trafieniu przestaja")]
    public void FireWithoutEnemy()
    {
        Start();
        AssertNeutrals(false);
        Fire(5);
        w.Sec(2);
        AssertNeutrals(true);
        Assert.Contains("WALKA: neutralni", Panel);
        w.Sec(50);
        AssertNeutrals(true);
        w.Sec(15);
        AssertNeutrals(false);
        Assert.DoesNotContain("neutralni", Panel);
    }

    [Fact(DisplayName = "t22 trafienia trwaja: tryb trwa dalej")]
    public void GoesOn()
    {
        Start();
        Fire(40);                                                     // 100 s
        AssertNeutrals(true);
    }

    [Fact(DisplayName = "t22 jedno uderzenie (stluczka), takze w wiele blokow naraz: nic")]
    public void OneBlow()
    {
        Start();
        for (int i = 0; i < 12; i++)                                  // wherever in the pass it falls
        {
            Blow();
            w.Sec(30 + i / 6.0);
            AssertNeutrals(false);
        }
    }

    [Fact(DisplayName = "t22 wrog w zasiegu: trafienia sa jego, neutralni nie; takze gdy wrog potem znika")]
    public void EnemyInSight()
    {
        Start();
        Enemy();
        w.Sec(2);
        Fire(6);
        AssertNeutrals(false);
        ship.Gatlings[0].V["HasTarget"] = false;
        w.Sec(20);
        AssertNeutrals(false);
    }

    [Fact(DisplayName = "t22 zadokowany: nic")]
    public void Docked()
    {
        ship.Connector.V["Status"] = MyShipConnectorStatus.Connected;
        Start();
        Fire(6);
        AssertNeutrals(false);
    }

    [Fact(DisplayName = "t22 czuwajacy blok nie rusza wiezyczek; po przejeciu neutralni sa wylaczeni")]
    public void Standby()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(8);
        Fire(5);
        AssertNeutrals(true);
        Assert.False(World.Fld<bool>(second, "_neut"));
        w.Destroy(ship.Pb);
        w.Sec(90);
        Assert.All(ship.Turrets, t => Assert.False(t.Get<bool>("TargetNeutrals")));
    }
}
