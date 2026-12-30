using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 11: welders and projector in a fight, the stock of repair parts, and three leftovers of earlier tasks.</summary>
public partial class Repair11
{
    static readonly string[] Parts = { "SteelPlate", "Construction", "MetalGrid", "LargeTube", "SmallTube", "Motor", "Computer", "RadioCommunication" };
    static readonly int[] Want = { 4040, 920, 330, 194, 60, 50, 68, 2 };

    readonly World w = new World();
    readonly Ship ship;
    Program p;
    P foe;                                  // the turret that aims at an enemy

    public Repair11()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Sensor.F["DetectedEntities"] = a => null;
        ship.Projector.V["IsProjecting"] = true;
        ship.Projector.V["RemainingBlocks"] = 0;
    }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    T F<T>(string field) { return World.Fld<T>(p, field); }
    string Text() { return w.Screen(ship.Pb, 0).Get<string>("Text"); }

    void Enemy()
    {
        foe = ship.Gatlings[0];
        var at = new Vector3D(0, 0, -500);
        foe.V["HasTarget"] = true;
        foe.F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(77, "foe", MyDetectedEntityType.SmallGrid, at, MatrixD.CreateTranslation(at),
            Vector3.Zero, MyRelationsBetweenPlayerAndBlock.Enemies, new BoundingBoxD(at - 5, at + 5), 1);
    }

    void NoEnemy() { foe.V["HasTarget"] = false; }
    void Welders(bool on) { Assert.Equal(4, ship.Welders.Count); foreach (var x in ship.Welders) Assert.Equal(on, x.Get<bool>("Enabled")); }
    void Projector(bool on) { Assert.Equal(on, ship.Projector.Get<bool>("Enabled")); }
    int WelderWrites() { return ship.Welders.Sum(x => x.Writes); }

    // ---- welders

    [Fact(DisplayName = "t11 spokoj: spawarki wylaczone; wrog: wlaczone; 119 s po: wlaczone; 121 s po: wylaczone")]
    public void WeldersInAFight()
    {
        Start();
        Welders(false);
        Enemy(); w.Sec(3);
        Welders(true);
        NoEnemy(); w.Sec(1);
        double last = F<double>("_foeT");
        while (w.Time < last + 118.5) w.Tick();
        Welders(true);
        while (w.Time < last + 122) w.Tick();
        Welders(false);
    }

    [Fact(DisplayName = "t11 obrazenia bez wroga wlaczaja spawarki")]
    public void DamageStartsWelders()
    {
        Start();
        w.Slim(ship.Gyros[1]).V["CurrentDamage"] = 100f;
        w.Sec(4);
        Welders(true);
    }

    [Fact(DisplayName = "t11 spawarka wlaczona recznie w spokoju: wylaczona")]
    public void HandSwitched()
    {
        Start();
        ship.Welders[0].V["Enabled"] = true;
        w.Sec(2);
        Welders(false);
    }

    [Fact(DisplayName = "t11 spawarka z Ignore nietknieta")]
    public void IgnoredWelder()
    {
        ship.Welders[0].V["CustomName"] = "Welder Ignore";
        ship.Welders[0].V["Enabled"] = true;
        ship.Projector.V["CustomName"] = "Projector Ignore";
        ship.Projector.V["Enabled"] = true;
        Start();
        w.Sec(10);
        Assert.True(ship.Welders[0].Get<bool>("Enabled"));
        Projector(true);
        Enemy(); w.Sec(3); NoEnemy(); w.Sec(125);
        Assert.True(ship.Welders[0].Get<bool>("Enabled"));
        Projector(true);
        Assert.DoesNotContain("Enabled", ship.Welders[0].Log);
        Assert.DoesNotContain("Enabled", ship.Projector.Log);
    }

    [Fact(DisplayName = "t11 przejecie w walce: zero zapisow do spawarek")]
    public void TakeoverInAFight()
    {
        Start();
        Enemy(); w.Sec(3);
        Welders(true);
        var second = w.Boot(ship.Pb2);
        w.Tick();
        int before = WelderWrites();
        w.Destroy(ship.Pb);
        for (int i = 0; i < 120; i++) { w.Tick(); Welders(true); }
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.Equal(before, WelderWrites());
    }

    [Fact(DisplayName = "t11 przejecie w spokoju przy wylaczonych spawarkach: zostaja wylaczone, projektor gasnie po kilku sekundach")]
    public void TakeoverInPeace()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Tick();
        w.Destroy(ship.Pb);
        ship.Projector.V["Enabled"] = true;
        w.Sec(14);
        Assert.True(World.Fld<bool>(second, "_main"));
        Welders(false);
        Projector(false);
    }

    [Theory(DisplayName = "t11 przejecie w walce tylko z obrazen: spawarki pracuja dalej, gasna WelderKeep po przejeciu")]
    [InlineData(false)]     // nothing seen at all
    [InlineData(true)]      // welders found on in peace: the same, the new block cannot tell
    public void TakeoverAfterDamage(bool handSwitched)
    {
        Start();
        if (!handSwitched) { w.Slim(ship.Gyros[1]).V["CurrentDamage"] = 100f; w.Sec(4); Welders(true); }
        var second = w.Boot(ship.Pb2);
        w.Tick();
        if (handSwitched) foreach (var x in ship.Welders) x.V["Enabled"] = true;
        int before = WelderWrites();
        w.Destroy(ship.Pb);
        double at = w.Time;
        while (w.Time < at + 118) { w.Tick(); Welders(true); }
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.Equal(before, WelderWrites());
        Assert.True(World.Fld<double>(second, "_hitT") < 0);      // the timer is the welders' alone
        Assert.True(World.Fld<double>(second, "_foeT") < 0);
        w.Sec(5);
        Welders(false);
    }

    // ---- projector

    [Fact(DisplayName = "t11 projektor wlaczony w walce, wylaczony po oknie przy RemainingBlocks == 0")]
    public void ProjectorInAFight()
    {
        Start();
        Projector(false);
        ship.Projector.V["RemainingBlocks"] = 3;
        Enemy(); w.Sec(4);
        Projector(true);
        Assert.Equal(3, F<int>("_missing"));
        Assert.Contains("Brakuje blokow (projektor): 3", Text());
        ship.Projector.V["RemainingBlocks"] = 0;
        w.Sec(3);
        Assert.Equal(0, F<int>("_missing"));
        Projector(true);                                    // the next armour shot off is seen by the projector alone
        NoEnemy(); w.Sec(125);
        Projector(false);
    }

    [Fact(DisplayName = "t11 po naprawie do zera nastepna walka znow wlacza projektor i liczy braki bez obrazen blokow z terminalem")]
    public void NextFight()
    {
        Start();
        Enemy(); w.Sec(4); NoEnemy(); w.Sec(125);
        Assert.Equal(0, F<int>("_missing"));
        Projector(false);
        ship.Projector.V["RemainingBlocks"] = 7;            // armour
        Enemy(); w.Sec(4);
        Projector(true);
        Assert.Equal(7, F<int>("_missing"));
    }

    [Fact(DisplayName = "t11 projektor pracuje, ale nie ma projekcji: _missing == -1")]
    public void NoProjection()
    {
        Start();
        ship.Projector.V["RemainingBlocks"] = 3;
        Enemy(); w.Sec(4);
        Assert.Equal(3, F<int>("_missing"));
        ship.Projector.V["IsProjecting"] = false;
        w.Sec(2);
        Assert.Equal(-1, F<int>("_missing"));
        Assert.DoesNotContain("Brakuje blokow", Text());
    }

    [Fact(DisplayName = "t11 po oknie projektor wylaczony takze z brakami")]
    public void ProjectorAfterTheWindow()
    {
        Start();
        ship.Projector.V["RemainingBlocks"] = 2;
        Enemy(); w.Sec(4); NoEnemy();
        w.Sec(100);
        Projector(true);
        w.Sec(25);
        Projector(false);
        Assert.Equal(2, F<int>("_missing"));
    }

    [Theory(DisplayName = "t11 zniknal blok w spokoju: projektor wlaczony przez cale okno po uszkodzeniu, _missing == RemainingBlocks")]
    [InlineData(0)]
    [InlineData(2)]
    public void ProjectorAfterALoss(int remaining)
    {
        Start();
        Projector(false);
        ship.Projector.V["RemainingBlocks"] = remaining;
        w.Destroy(ship.Lights[0]);
        w.Sec(4);
        Projector(true);
        Assert.Equal(remaining, F<int>("_missing"));
        w.Sec(6);
        Projector(true);                                    // the loss is damage: the whole window
        w.Sec(120);
        Projector(false);
    }

    [Fact(DisplayName = "t11 brak projektora: _missing == -1, brak wyjatku")]
    public void NoProjector()
    {
        w.Destroy(ship.Projector);
        Start();
        Enemy(); w.Sec(5);
        Assert.Equal(-1, F<int>("_missing"));
        Assert.DoesNotContain("Brakuje blokow", Text());
        Welders(true);
    }

    // ---- stock

    Cargo store;                            // of the base
    P far;                                  // its connector

    void Base(long owner = 1, string without = "")
    {
        var grid = w.NewGrid("Base", () => MatrixD.Identity);
        far = w.Add<IMyShipConnector>("Base Connector", "CubeGrid", grid.O, "OwnerId", owner);
        var box = w.Add<IMyCargoContainer>("Base Cargo", "CubeGrid", grid.O);
        store = w.GiveCargo(box, 1000)[0];
        foreach (string part in Parts) if (part != without) store.Add("Component", part, 10000);
        ship.Connector.V["OtherConnector"] = far.O;
    }

    void Dock() { ship.Connector.V["Status"] = MyShipConnectorStatus.Connected; }
    double Have(string part) { return ship.Containers.Sum(c => w.CargoOf(c).Amount(part)); }
    int Taken() { return store.Inv.Count("TransferItemTo"); }

    [Fact(DisplayName = "t11 zadokowany do wlasnej bazy: po 10 s stan SteelPlate rosnie, najwyzej jeden typ na sekunde")]
    public void Stocking()
    {
        Base();
        Start();
        Dock();
        for (int s = 0; s < 10; s++)
        {
            var was = Parts.Select(Have).ToArray();
            w.Sec(1);
            Assert.True(Parts.Where((x, i) => Have(x) != was[i]).Count() <= 1, "second " + s);
        }
        for (int i = 0; i < Parts.Length; i++) Assert.Equal(Want[i], Have(Parts[i]));
        w.Sec(10);
        Assert.Equal("", F<string>("_stockLack"));
        Assert.DoesNotContain("Brak w zapasie", Text());
    }

    [Fact(DisplayName = "t11 baza przeszukana raz na dokowanie, po oddokowaniu od nowa")]
    public void OneSearch()
    {
        Base(without: "Motor");
        Start();
        int before = w.Searches();
        Dock(); w.Sec(30);
        Assert.Equal(before + 1, w.Searches());
        ship.Connector.V["Status"] = MyShipConnectorStatus.Unconnected; w.Sec(3);
        store.Add("Component", "Motor", 10);
        Dock(); w.Sec(10);
        Assert.Equal(before + 2, w.Searches());
        Assert.Equal(10, Have("Motor"));
    }

    [Fact(DisplayName = "t11 zapas pelny: zero TransferItemTo")]
    public void Full()
    {
        Base();
        var box = w.CargoOf(ship.Containers[0]);
        for (int i = 0; i < Parts.Length; i++) box.Add("Component", Parts[i], Want[i]);
        Start();
        int before = w.Searches();
        Dock(); w.Sec(20);
        Assert.Equal(0, Taken());
        Assert.Equal(before, w.Searches());
        Assert.Equal("", F<string>("_stockLack"));
    }

    [Fact(DisplayName = "t11 konektor polaczony z cudza siatka: zero TransferItemTo")]
    public void Foreign()
    {
        Base(owner: 2);
        Start();
        Dock(); w.Sec(20);
        Assert.Equal(0, Taken());
        Assert.Contains("SteelPlate 4040", F<string>("_stockLack"));
    }

    [Fact(DisplayName = "t11 baza nie ma Motor: _stockLack zawiera \"Motor\"")]
    public void NoMotor()
    {
        Base(without: "Motor");
        Start();
        Dock(); w.Sec(20);
        Assert.Equal("Motor 50", F<string>("_stockLack"));
        Assert.Contains("Brak w zapasie: Motor 50", Text());
    }

    [Fact(DisplayName = "t11 bierze tyle, ile sie miesci; kontener z Ignore w bazie zostaje")]
    public void Room()
    {
        Base();
        foreach (var c in ship.Containers) w.CargoOf(c).Inv.V["MaxVolume"] = (MyFixedPoint)0;
        w.CargoOf(ship.Containers[3]).Inv.V["MaxVolume"] = (MyFixedPoint)0.3001;    // 100 steel plates
        Start();
        Dock();
        for (int i = 0; i < 60 && Have("SteelPlate") == 0; i++) w.Tick();
        Assert.Equal(100, Have("SteelPlate"));
        var box = w.Blocks.Single(b => b.Get<string>("CustomName") == "Base Cargo");
        box.V["CustomName"] = "Base Cargo Ignore";
        int before = Taken();
        w.Sec(45);
        Assert.Equal(before, Taken());
    }

    // More containers on the base; kv for Add.
    P More(string name, params object[] kv)
    {
        var grid = w.Blocks.Single(b => b.Get<string>("CustomName") == "Base Cargo").V["CubeGrid"];
        var box = w.Add<IMyCargoContainer>(name, new object[] { "CubeGrid", grid }.Concat(kv).ToArray());
        w.GiveCargo(box, 1000);
        return box;
    }

    [Fact(DisplayName = "t11 duza baza: w jednym przebiegu najwyzej BasePerRun kontenerow, czesci i tak dochodza")]
    public void BigBase()
    {
        Base(without: "Motor");
        var first = store;
        var boxes = Enumerable.Range(0, 200).Select(i => More("Box " + i)).ToList();
        var last = w.CargoOf(boxes[199]);
        foreach (var item in first.Items.ToList()) { last.Add(item.Type, item.Amount); first.Add(item.Type, -item.Amount); }
        Start();
        Dock();
        int most = 0, before = w.Searches();
        for (int i = 0; i < 70 * 6; i++)
        {
            foreach (var b in boxes) b.Used = false;
            int searched = w.Searches();
            w.Tick();
            if (w.Searches() == searched) most = Math.Max(most, boxes.Count(b => b.Used));    // the one search asks every block
        }
        Assert.InRange(most, 1, 40);
        Assert.Equal(before + 1, w.Searches());
        foreach (string part in Parts) Assert.Equal(part == "Motor" ? 0 : Want[Array.IndexOf(Parts, part)], Have(part));
        // The base has no Motor: gone through once, then left alone for BaseAgain.
        var empty = w.CargoOf(boxes[0]).Inv;
        int looks = empty.Count("FindItem");
        w.Sec(90);
        Assert.InRange(empty.Count("FindItem") - looks, 1, 3);
    }

    [Fact(DisplayName = "t11 baza bez przenosnika: w przebiegu najwyzej jedno zrodlo i ograniczona liczba sprawdzen")]
    public void CutConveyor()
    {
        Base();
        var sources = new List<Cargo> { store };
        for (int i = 0; i < 9; i++) { var c = w.CargoOf(More("Box " + i)); c.Add("Component", "SteelPlate", 100); sources.Add(c); }
        foreach (var c in sources) c.Inv.F["CanTransferItemTo"] = a => false;
        Start();
        Dock();
        int most = 0;
        for (int i = 0; i < 30 * 6; i++)
        {
            int was = sources.Sum(c => c.Inv.Count("CanTransferItemTo"));
            w.Tick();
            most = Math.Max(most, sources.Sum(c => c.Inv.Count("CanTransferItemTo")) - was);
        }
        Assert.InRange(most, 1, ship.Containers.Count);
        Assert.All(sources, c => Assert.True(c.Inv.Count("CanTransferItemTo") > 0));      // the others are tried later
    }

    [Fact(DisplayName = "t11 bloki sojusznika na bazie: nic z nich nie brane")]
    public void AllysBlocks()
    {
        Base(without: "Motor");
        var theirs = w.CargoOf(More("Ally Box", "OwnerId", 2L));
        theirs.Add("Component", "Motor", 100);
        Start();
        Dock(); w.Sec(20);
        Assert.Equal(0, Have("Motor"));
        Assert.Equal(100, theirs.Amount("Motor"));
    }

    [Fact(DisplayName = "t11 czesci tylko z ladowni bazy: nie ze spawarki ani assemblera")]
    public void CargoOnly()
    {
        Base(without: "Motor");
        var grid = w.Blocks.Single(b => b.Get<string>("CustomName") == "Base Cargo").V["CubeGrid"];
        var others = new[] { w.Add<IMyShipWelder>("Base Welder", "CubeGrid", grid), w.Add<IMyAssembler>("Base Assembler", "CubeGrid", grid) };
        var held = others.Select(b => w.GiveCargo(b, 1000)[0]).ToList();
        foreach (var c in held) c.Add("Component", "Motor", 100);
        Start();
        Dock(); w.Sec(20);
        Assert.Equal(0, Have("Motor"));
        Assert.All(held, c => Assert.Equal(100, c.Amount("Motor")));
    }

    [Fact(DisplayName = "t11 nieznana czesc na liscie: jeden napis, bez wyjatku")]
    public void UnknownPart()
    {
        Base();
        Start();
        p.TestReadStock("SteelPlate:10,NieMaTakiej:5,Motor:x");
        Dock(); w.Sec(5);
        Assert.Equal(10, Have("SteelPlate"));
        Assert.Equal(1, Text().Split(new[] { "NieMaTakiej" }, StringSplitOptions.None).Length - 1);
        Assert.Contains("Motor:x", Text());
    }

    // ---- leftovers: what counts as a hit

    P Slim(P block, float damage) { var s = w.Slim(block); s.V["CurrentDamage"] = damage; return s; }

    [Fact(DisplayName = "t11 samo spawanie to nie trafienie")]
    public void WeldingIsNoHit()
    {
        foreach (var t in ship.Thrusters.Take(10)) Slim(t, 500);
        Start();
        for (int d = 450; d >= 0; d -= 50) { foreach (var t in ship.Thrusters.Take(10)) Slim(t, d); w.Sec(1); }
        w.Sec(3);
        Assert.True(F<double>("_hitT") < 0);
    }

    [Fact(DisplayName = "t11 trafienie w trakcie spawania liczy sie")]
    public void HitWhileWelding()
    {
        foreach (var t in ship.Thrusters) Slim(t, 500);
        Start();
        double at = w.Time;
        // Much more is welded away than the hit adds, all in one pass.
        foreach (var t in ship.Thrusters) Slim(t, 100);
        Slim(ship.Gyros[1], 30);
        w.Sec(2.5);
        Assert.InRange(F<double>("_hitT"), at, at + 2.5);
    }

    [Fact(DisplayName = "t11 Ignore dodane albo zdjete z uszkodzonego bloku to nie trafienie")]
    public void IgnoreIsNoHit()
    {
        Start();
        Slim(ship.Gyros[1], 100); w.Sec(4);
        double hit = F<double>("_hitT");
        ship.Gyros[1].V["CustomName"] = "Gyro Ignore"; w.Sec(5);
        Assert.Equal(hit, F<double>("_hitT"));
        ship.Gyros[1].V["CustomName"] = "Gyro"; w.Sec(5);
        Assert.Equal(hit, F<double>("_hitT"));
        ship.Gyros[1].V["CustomName"] = "Gyro Ignore"; Slim(ship.Gyros[1], 300); w.Sec(5);
        ship.Gyros[1].V["CustomName"] = "Gyro"; w.Sec(5);              // worse while left alone: no hit when it comes back
        Assert.Equal(hit, F<double>("_hitT"));
    }

    [Fact(DisplayName = "t11 zniszczony blok z Ignore to trafienie")]
    public void IgnoredBlockLost()
    {
        ship.Gyros[1].V["CustomName"] = "Gyro Ignore";
        Start();
        double at = w.Time;
        w.Destroy(ship.Gyros[1]);
        w.Sec(2.5);
        Assert.InRange(F<double>("_hitT"), at, at + 2.5);
    }

    // ---- leftovers: ice, oxygen alarm

    [Fact(DisplayName = "t11 lod odciety od generatorow: najwyzej jedno zrodlo na sekunde")]
    public void IceCutOff()
    {
        var sources = ship.Containers.Take(5).Select(c => w.CargoOf(c)).ToList();
        foreach (var c in sources) { c.Add("Ore", "Ice", 100); c.Inv.F["TransferItemTo"] = a => false; }
        foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.5;
        Start();
        for (int s = 0; s < 5; s++)
        {
            int was = sources.Sum(c => c.Inv.Count("TransferItemTo"));
            w.Sec(1);
            Assert.InRange(sources.Sum(c => c.Inv.Count("TransferItemTo")) - was, 0, 6);
        }
        Assert.All(sources, c => Assert.True(c.Inv.Count("TransferItemTo") > 0));      // the others are tried later
    }

    [Fact(DisplayName = "t11 odswiez: alarm tlenu zostaje, poki tlen nie jest zmierzony")]
    public void OxygenAlarmStays()
    {
        foreach (var t in ship.OxygenTanks) t.V["FilledRatio"] = 0.4;
        Start();
        Assert.Contains("MALO TLENU", Text());
        while (F<long>("_run") % 6 != 5) w.Tick();
        w.Tick("odswiez");                                  // the panel of this run comes before the tanks are read again
        Assert.False(F<bool>("_supplied"));
        Assert.Contains("MALO TLENU", Text());
    }
}
