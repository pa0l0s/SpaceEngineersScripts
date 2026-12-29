using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 4: the braking distance and the bars as plain logic.</summary>
public class Unit4
{
    // The order of Base6Directions.Direction: Forward, Backward, Left, Right, Up, Down.
    static double[] Push(double each) { return new[] { each, each, each, each, each, each }; }

    [Theory(DisplayName = "t4 droga hamowania przy 100 m/s w prozni = v*v/(2*ciag_hamujacy/masa)")]
    [InlineData(0, 0, -100, 1)]       // flying forward (-z of the cockpit): the thrusters that push backward brake
    [InlineData(0, 0, 100, 0)]
    [InlineData(100, 0, 0, 2)]        // to the right: the ones that push left
    [InlineData(-100, 0, 0, 3)]
    [InlineData(0, 100, 0, 5)]
    [InlineData(0, -100, 0, 4)]
    public void Vacuum(double x, double y, double z, int brake)
    {
        var push = new double[6];
        push[brake] = 14.8e6;
        double want = 100 * 100 / (2 * 14.8e6 / 1480e3);                // 500 m
        Assert.InRange(Program.TestStopDist(new Vector3D(x, y, z), Vector3D.Zero, push, 1480e3), want * 0.95, want * 1.05);
    }

    [Fact(DisplayName = "t4 w grawitacji 1 g lot w dol: droga dluzsza niz w prozni")]
    public void Gravity()
    {
        var down = new Vector3D(0, -50, 0);
        double vacuum = Program.TestStopDist(down, Vector3D.Zero, Push(30e6), 1480e3);
        double planet = Program.TestStopDist(down, new Vector3D(0, -9.81, 0), Push(30e6), 1480e3);
        Assert.True(planet > vacuum * 1.5, planet + " / " + vacuum);
        Assert.InRange(planet, 0.95 * 2500 / (2 * (30e6 / 1480e3 - 9.81)), 1.05 * 2500 / (2 * (30e6 / 1480e3 - 9.81)));
        Assert.Equal(-1, Program.TestStopDist(down, new Vector3D(0, -9.81, 0), Push(1e6), 1480e3));     // falls whatever it does
        Assert.Equal(0, Program.TestStopDist(Vector3D.Zero, new Vector3D(0, -9.81, 0), Push(1e6), 1480e3));
    }

    [Theory(DisplayName = "t4 pasek na ekranie")]
    [InlineData(1.0, "Tlen    ██████████ 100%")]
    [InlineData(0.8, "Tlen    ████████░░  80%")]
    [InlineData(0.0, "Tlen    ░░░░░░░░░░   0%")]
    [InlineData(-1, "Tlen    brak")]
    public void Bar(double part, string text) { Assert.Equal(text, Program.TestBar("Tlen", part)); }
}

/// <summary>Task 4: measurements, status screen and doors on the mock ship.</summary>
public class Measure4
{
    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Measure4() { ship = new Ship(w); }

    // Boots and runs until the ship is set up and every value has been read.
    void Start() { p = w.Boot(ship.Pb); w.Sec(10); }

    T F<T>(string field) { return World.Fld<T>(p, field); }
    double Time { get { return F<double>("_time"); } }
    string Screen { get { return w.Screen(ship.Pb).Get<string>("Text"); } }

    // The texts on a screen of the cockpit, "|" around each: 0 LOT, 1 ENERGIA, 2 WALKA, 4 NAPRAWA, 5 GAZ. In order of drawing.
    IEnumerable<MySprite> Texts(int i) { return w.Screen(ship.Pit, i).Get<List<MySprite>>("Sprites").Where(s => s.Type == SpriteType.TEXT && s.Data != null); }
    string Icons(int i) { return "|" + string.Join("|", Texts(i).Select(s => s.Data)) + "|"; }
    static readonly Color Red = new Color(255, 60, 45);
    Cargo Box(int i = 0) { return w.CargoOf(ship.Containers[i]); }

    // m/s2 of the world that the cockpit sees as its forward / up.
    Vector3D Forward { get { return World.Matrix(ship.Pit).Forward; } }
    Vector3D Up { get { return World.Matrix(ship.Pit).Up; } }

    double Thrust(Vector3D push)
    {
        return ship.Thrusters.Where(t => World.Working(t) && Vector3D.Dot(World.Matrix(t).Backward, push) > 0.9)
            .Sum(t => (double)t.Get<float>("MaxThrust") * (t.Get<VRage.ObjectBuilders.SerializableDefinitionId>("BlockDefinition").SubtypeName.Contains("Hydrogen") ? 1 : w.IonEff));
    }

    [Fact(DisplayName = "t4 _push[Up] = suma MaxEffectiveThrust silnikow pchajacych w gore kokpitu")]
    public void PushUp()
    {
        w.IonEff = 0.2;
        ship.Face(Vector3D.Right, Vector3D.Forward);                  // the axes of the cockpit, not those of the world or the grid
        var off = ship.Thrusters.First(t => Vector3D.Dot(World.Matrix(t).Backward, Up) > 0.9);
        off.V["Enabled"] = false;
        Start();
        var push = F<double[]>("_push");
        Assert.True(Thrust(Up) > 0);
        Assert.Equal(Thrust(Up), push[(int)Base6Directions.Direction.Up], 0);
        Assert.Equal(Thrust(-Forward), push[(int)Base6Directions.Direction.Backward], 0);
        off.V["Enabled"] = true;
        w.Sec(0.7);                                                   // twice a second
        Assert.Equal(Thrust(Up), F<double[]>("_push")[(int)Base6Directions.Direction.Up], 0);
    }

    [Fact(DisplayName = "t4 droga hamowania na ekranie: ruch do przodu hamuja silniki pchajace w tyl")]
    public void StopOnScreen()
    {
        w.Hover = true;
        w.Vel = Forward * 100;
        Start();
        Assert.Equal(100, F<double>("_speed"), 3);
        double want = 100 * 100 / (2 * Thrust(-Forward) / w.Mass);
        Assert.Contains("Predkosc 100 m/s", Screen);
        Assert.Contains("Hamowanie " + want.ToString("0") + " m", Screen);
        Assert.Contains("|predkosc|" + 100.0.ToString("0.0") + " m/s|", Icons(0));
        Assert.Contains("|hamowanie|" + want.ToString("0") + " m  ", Icons(0));
    }

    [Fact(DisplayName = "t4 _h2, _o2, _batPct z atrap; brak zbiornikow: -1")]
    public void Levels()
    {
        ship.HydrogenTanks[0].V["FilledRatio"] = 0.0;                 // 15 of 18 million litres
        ship.OxygenTanks[0].V["FilledRatio"] = 0.4;
        ship.Batteries[0].V["CurrentStoredPower"] = 0f;
        Box().Add("Ore", "Ice", 700);
        Box(1).Add("Ore", "Ice", 500);
        Box().Add("Ingot", "Uranium", 2);
        w.CargoOf(ship.Reactors[0]).Add("Ingot", "Uranium", 3.5);
        Box().Add("AmmoMagazine", "NATO_25x184mm", 100);
        w.CargoOf(ship.Gatlings[0]).Add("AmmoMagazine", "NATO_25x184mm", 20);
        w.CargoOf(ship.Artillery[0]).Add("AmmoMagazine", "LargeCalibreAmmo", 30);
        Start();
        Assert.Equal(3.0 / 18, F<double>("_h2"), 6);
        Assert.Equal(0.4, F<double>("_o2"), 6);
        Assert.Equal(6.0 / 7, F<double>("_batPct"), 6);
        Assert.Equal(1200, F<double>("_ice"), 3);
        Assert.Equal(5.5, F<double>("_uran"), 3);
        Assert.Contains("NATO_25x184mm 120", Screen);
        Assert.Contains("LargeCalibreAmmo 30", Screen);
        Assert.Contains("Lod 1200 kg", Screen);
        Assert.Contains("|120|", Icons(2));
        Assert.Contains("|30|", Icons(2));
        Assert.Contains("|17%|40%|" + 1.2.ToString("0.0") + " t|", Icons(5));
        Assert.Contains("|86%|", Icons(1));
        Assert.Equal((float)w.Mass, F<double>("_mass"), 0);

        foreach (var t in ship.HydrogenTanks.Concat(ship.OxygenTanks).Concat(ship.Batteries)) w.Destroy(t);
        w.Sec(3);
        Assert.Equal(-1, F<double>("_h2"));
        Assert.Equal(-1, F<double>("_o2"));
        Assert.Equal(-1, F<double>("_batPct"));
        Assert.Contains("Wodor   brak", Screen);
        Assert.Contains("|-|-|" + 1.2.ToString("0.0") + " t|", Icons(5));
    }

    [Fact(DisplayName = "t4 amunicja: rodzaj, ktory sie skonczyl, zostaje z zerem i alarmem")]
    public void AmmoGone()
    {
        Box().Add("AmmoMagazine", "NATO_25x184mm", 100);
        Start();
        Assert.DoesNotContain("Malo amunicji: NATO", Screen);
        Assert.Contains("|100|", Icons(2));
        Box().Add("AmmoMagazine", "NATO_25x184mm", -100);
        w.Sec(4);
        Assert.Contains("Malo amunicji: NATO_25x184mm 0", Screen);
        Assert.Equal(4, Texts(2).Count(s => s.Data == "0" && s.Color == Red));
    }

    [Theory(DisplayName = "t4 prog amunicji: 49 sztuk alarm, 50 nie")]
    [InlineData(49, true)]
    [InlineData(50, false)]
    public void AmmoThreshold(int pieces, bool alarm)
    {
        Box().Add("AmmoMagazine", "NATO_25x184mm", pieces);
        Start();
        Assert.Equal(alarm, Screen.Contains("Malo amunicji: NATO_25x184mm " + pieces));
        Assert.Equal(alarm, Assert.Single(Texts(2), s => s.Data == pieces.ToString()).Color == Red);
    }

    [Fact(DisplayName = "t4 amunicja: tylko rodzaje, ktore przyjmuja bronie statku; rodzaj, ktorego nie ma wcale, tez alarmuje")]
    public void AmmoOfTheGuns()
    {
        Box().Add("AmmoMagazine", "SemiAutoPistolMagazine", 3);       // left by somebody: no gun of the ship takes it
        Box().Add("AmmoMagazine", "NATO_25x184mm", 500);
        Start();
        Assert.DoesNotContain("Pistol", Screen);
        Assert.Contains("Malo amunicji: MediumCalibreAmmo 0", Screen);
        Assert.Contains("Malo amunicji: LargeCalibreAmmo 0", Screen);
        Assert.Contains("Malo amunicji: AntiPersonnelTurret_Mag 0", Screen);
        Assert.Contains("\n NATO_25x184mm 500", Screen);
        Assert.Equal(4, w.Screen(ship.Pit, 2).Get<List<MySprite>>("Sprites").Count(s => s.Data != null && s.Data.StartsWith("MyObjectBuilder_AmmoMagazine/")));
        Assert.Contains("|0|0|0|500|", Icons(2));
    }

    [Fact(DisplayName = "t4 bez kokpitu i Remote Control: predkosc i droga hamowania to brak")]
    public void NoPit()
    {
        w.Hover = true;
        w.Vel = Forward * 100;
        Start();
        w.Destroy(ship.Pit); w.Destroy(ship.RearPit); w.Destroy(ship.Remote);
        w.Sec(3);
        string text = w.Screen(ship.Pb).Get<string>("Text");
        Assert.Contains("Predkosc brak", text);
        Assert.Contains("Hamowanie brak", text);
    }

    [Fact(DisplayName = "t4 uszkodzony blok ustawia _hitT; Fight przez 60 s, potem nie")]
    public void Damaged()
    {
        Start();
        Assert.False(p.TestFight);                                    // the first pass over the blocks is no hit
        Assert.True(F<double>("_hitT") < 0);
        w.Slim(ship.Gyros[1]).V["CurrentDamage"] = 100f;
        double at = Time;
        w.Sec(3);
        double hit = F<double>("_hitT");
        Assert.InRange(hit, at, at + 2.5);
        Assert.True(p.TestFight);
        Assert.Contains("Uszkodzone: 1", Screen);
        Assert.Contains("WALKA", Screen);
        Assert.Contains("|WALKA: TRAFIENIE|", Icons(2));
        Assert.StartsWith("|1|0|", Icons(4));
        w.Sec(hit + 59 - Time);
        Assert.True(p.TestFight);
        w.Sec(3);
        Assert.False(p.TestFight);
        Assert.Equal(hit, F<double>("_hitT"));                       // the same damage is no new hit
    }

    [Fact(DisplayName = "t4 zniknal blok: _hitT")]
    public void Lost()
    {
        Start();
        double at = Time;
        w.Destroy(ship.Lights[3]);
        w.Sec(3);
        Assert.InRange(F<double>("_hitT"), at, at + 2.5);
        Assert.Contains("stracone: 1", Screen);
        Assert.StartsWith("|0|1|", Icons(4));
    }

    [Fact(DisplayName = "t4 odswiez po stracie bloku nie udaje obrazen")]
    public void RefreshIsNoHit()
    {
        Start();
        w.Destroy(ship.Lights[3]);
        w.Add<IMyCameraBlock>("Camera new");
        w.Slim(w.Blocks.Last()).V["BuildIntegrity"] = 10f;
        w.Tick("odswiez");
        w.Sec(6);
        Assert.True(F<double>("_hitT") < 0);
    }

    [Fact(DisplayName = "t4 odswiez zaraz po stracie bloku, bez nowych blokow: brak obrazen")]
    public void RefreshAfterALossIsNoHit()
    {
        Start();
        w.Destroy(ship.Lights[3]);                                    // one block fewer than in the pass before
        w.Tick("odswiez");
        w.Sec(6);
        Assert.True(F<double>("_hitT") < 0);
        Assert.Contains("stracone: 0", Screen);
    }

    static void Target(P turret, VRage.Game.MyRelationsBetweenPlayerAndBlock who)
    {
        turret.V["HasTarget"] = true;
        turret.F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(7, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, who,
            new BoundingBoxD(), 1);
    }

    [Fact(DisplayName = "t4 wiezyczka z celem Enemies ustawia _foeT; z celem Neutral nie")]
    public void Turrets()
    {
        Start();
        Target(ship.Gatlings[2], VRage.Game.MyRelationsBetweenPlayerAndBlock.Neutral);
        w.Sec(3);
        Assert.True(F<double>("_foeT") < 0);
        Assert.False(p.TestFight);
        Target(ship.Gatlings[2], VRage.Game.MyRelationsBetweenPlayerAndBlock.Enemies);
        w.Sec(1.2);
        Assert.InRange(F<double>("_foeT"), Time - 1.2, Time);
        Assert.True(p.TestFight);
    }

    [Fact(DisplayName = "t4 blok Defensive ze znalezionym wrogiem ustawia _foeT")]
    public void Defensive()
    {
        var search = new P(typeof(IMySearchEnemyComponent));
        ship.Def.F["get_SearchEnemyComponent"] = a => search.O;
        Start();
        Assert.True(F<double>("_foeT") < 0);
        search.V["FoundEnemyId"] = 5L;
        w.Sec(1.2);
        Assert.InRange(F<double>("_foeT"), Time - 1.2, Time);
    }

    [Fact(DisplayName = "t4 Held(): \"\" w locie, powod przy konektorze Connected i przy podwoziu IsLocked")]
    public void Held()
    {
        Start();
        Assert.Equal("", p.TestHeld());
        ship.Connector.V["Status"] = MyShipConnectorStatus.Connectable;
        w.Sec(1.2);
        Assert.Equal("", p.TestHeld());
        ship.Connector.V["Status"] = MyShipConnectorStatus.Connected;
        w.Sec(1.2);
        Assert.True(F<bool>("_docked"));
        Assert.Contains("konektor", p.TestHeld());
        ship.Connector.V["Status"] = MyShipConnectorStatus.Unconnected;
        ship.Gears[1].V["IsLocked"] = true;
        w.Sec(1.2);
        Assert.False(F<bool>("_docked"));
        Assert.True(F<bool>("_geared"));
        Assert.Contains("podwozie", p.TestHeld());
    }

    [Theory(DisplayName = "t4 Held(): uszkodzony albo nazwany Ignore konektor i podwozie tez trzymaja statek")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void HeldByABadBlock(bool port, bool damaged)
    {
        P b = port ? ship.Connector : ship.Gears[0];
        if (port) b.V["Status"] = MyShipConnectorStatus.Connected; else b.V["IsLocked"] = true;
        if (damaged) b.V["IsFunctional"] = false; else b.V["CustomName"] = "Port Ignore";
        Start();
        Assert.Contains(port ? "konektor" : "podwozie", p.TestHeld());
    }

    [Fact(DisplayName = "t4 drzwi otwarte: zamkniete najpozniej po 30 s; drzwi z Ignore zostaja otwarte")]
    public void Doors()
    {
        ship.Doors[1].V["CustomName"] = "Airlock Ignore";
        Start();
        var door = (IMyDoor)ship.Doors[0].O;
        var ignored = (IMyDoor)ship.Doors[1].O;
        for (int i = 0; i < 3; i++)                                   // whenever it was opened
        {
            door.OpenDoor(); ignored.OpenDoor();
            w.Sec(30.2);
            Assert.Equal(DoorStatus.Closed, door.Status);
            Assert.Equal(DoorStatus.Open, ignored.Status);
            w.Sec(7);
        }
        // only the open ones are told to close
        Assert.Equal(0, ship.Doors[5].Count("CloseDoor"));            // never opened, never told
    }

    [Fact(DisplayName = "t4 ekran: WriteText tylko gdy tekst sie zmienil")]
    public void OnlyChanges()
    {
        Start();
        P seat = w.Screen(ship.Pit), own = w.Screen(ship.Pb);
        Assert.Contains("LARGE FIGHTER", own.Get<string>("Text"));
        Assert.Contains("|predkosc|", Icons(0));
        int b = own.Count("WriteText"), writes = own.Writes, set = seat.Writes;
        w.Sec(20);
        Assert.Equal(b, own.Count("WriteText"));
        Assert.Equal(writes, own.Writes);
        Assert.Equal(set, seat.Writes);                               // the kind of the screen is set once
        ship.HydrogenTanks[0].V["FilledRatio"] = 0.5;
        w.Sec(3);
        Assert.Equal(b + 1, own.Count("WriteText"));

        // The pilot changes the seat: the screens follow.
        ship.Pit.V["IsUnderControl"] = false;
        ship.RearPit.V["IsUnderControl"] = true;
        P rear = w.Screen(ship.RearPit);
        int drawn = rear.Count("DrawFrame");
        w.Sec(3);
        Assert.InRange(rear.Count("DrawFrame") - drawn, 2, 4);
        Assert.Equal(0, seat.Count("WriteText") + rear.Count("WriteText"));    // no text panel in the cockpits any more
    }

    [Theory(DisplayName = "t4 malo wodoru (20%): alarm; 50%: brak")]
    [InlineData(0.2, true)]
    [InlineData(0.5, false)]
    public void LowHydrogen(double filled, bool alarm)
    {
        foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = filled;
        Start();
        Assert.Equal(alarm, Screen.Contains("Malo wodoru"));
        // The ship has no ammunition: that alarm takes turns with this one.
        bool shown = false;
        for (int i = 0; i < 30; i++) { w.Tick(); shown |= Icons(0).Contains("|Malo wodoru|"); }
        Assert.Equal(alarm, shown);
    }

    [Fact(DisplayName = "t4 zaden przebieg nie czyta wiecej niz ReadPerRun + ScanPerRun + RepairPerRun + 11 blokow i 6 dla ekranow")]
    public void BoundedRuns()
    {
        for (int i = 0; i < 200; i++) w.GiveCargo(w.Add<IMyCargoContainer>("More " + i), 1);
        Box().Add("Ore", "Ice", 5);
        w.CargoOf(w.Blocks.Last()).Add("Ore", "Ice", 7);
        p = w.Boot(ship.Pb);
        w.Sec(24);                                                    // names and settings are done, and the one look at all thrusters (FixFlame)
        int most = 0;
        for (int i = 0; i < 40 * 6; i++)
        {
            foreach (var b in w.Blocks) b.Used = false;
            w.Tick();
            most = Math.Max(most, w.Blocks.Count(b => b.Used));
        }
        Assert.InRange(most, 1, 80 + 20 + 15 + 11 + 6);              // for the icon screens: 4 welders, a cockpit, the kit
        Assert.Equal(12, F<double>("_ice"), 3);
    }

    [Theory(DisplayName = "t4 blok przejmujacy wysyla znak zycia w tym samym przebiegu")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void BeatAtTakeover(int phase)
    {
        w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);
        w.Sec(10);
        for (int i = 0; i < phase; i++) w.Tick();
        w.Destroy(ship.Pb);
        for (int i = 0; i < 60 && !World.Fld<bool>(second, "_main"); i++) w.Tick();
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.Contains(w.Sent, s => s.From == ship.Pb2.Get<long>("EntityId") && s.Tag.StartsWith("LF.hb.") && s.Time == w.Time);
    }

    [Fact(DisplayName = "t4 czuwajacy blok niczego nie mierzy, nie pisze na ekran kokpitu i nie zamyka drzwi")]
    public void Standby()
    {
        var second = w.Boot(ship.Pb2);
        ((IMyDoor)ship.Doors[0].O).OpenDoor();
        long main = ship.Pb.Get<long>("EntityId");
        for (int i = 0; i < 40; i++)                                  // longer than DoorSec; the sign of life of a main block keeps it standing by
        {
            w.Send(main, 0, "LF.hb." + w.Grid.Get<long>("EntityId"), main);
            w.Sec(1);
        }
        Assert.False(World.Fld<bool>(second, "_main"));
        Assert.Equal(-1, World.Fld<double>(second, "_h2"));
        for (int i = 0; i < 6; i++) Assert.Equal(0, w.Screen(ship.Pit, i).Count("WriteText") + w.Screen(ship.Pit, i).Count("DrawFrame"));
        Assert.Equal(DoorStatus.Open, ((IMyDoor)ship.Doors[0].O).Status);
    }
}
