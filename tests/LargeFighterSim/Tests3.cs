using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 3: naming as plain logic.</summary>
public class Unit3
{
    // The cockpit of the ship: forward is Down of the grid, up is Backward, so its right is Left of the grid.
    static readonly MatrixD Pit = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Down, Vector3D.Backward);

    [Theory(DisplayName = "t3 Side: kierunek wzgledem osi kokpitu, nie siatki")]
    [InlineData(0, -1, 0, "Front")]
    [InlineData(0, 1, 0, "Back")]
    [InlineData(0, 0, 1, "Up")]
    [InlineData(0, 0, -1, "Down")]
    [InlineData(1, 0, 0, "Left")]
    [InlineData(-1, 0, 0, "Right")]
    public void Side(int x, int y, int z, string side) { Assert.Equal(side, Program.TestSideOf(new Vector3D(x, y, z), Pit)); }

    [Theory(DisplayName = "t3 Short: wielkie litery i cyfry")]
    [InlineData("LargeFighterMK1", "LFMK1")]
    [InlineData("maly statek", "")]
    [InlineData(null, "")]
    public void Short(string grid, string pre) { Assert.Equal(pre, Program.TestShort(grid)); }

    [Theory(DisplayName = "t3 BaseName: nazwa z typu, podtypu, kierunku i odleglosci w bok")]
    [InlineData("CameraBlock", "LargeCameraBlock", "Up", 0, "Camera Up")]
    [InlineData("Thrust", "LargeBlockSmallHydrogenThrust", "Back", 0, "Thruster H2 Back")]
    [InlineData("Thrust", "LargeBlockSmallModularThruster", "Down", 0, "Thruster Ion Down")]
    [InlineData("LargeMissileTurret", "LargeCalibreTurret", "Up", 0, "Artillery Top")]
    [InlineData("LargeMissileTurret", "LargeBlockMediumCalibreTurret", "Down", 0, "Assault Bottom")]
    [InlineData("LargeGatlingTurret", "", "Left", 0, "Gatling Left")]
    [InlineData("InteriorTurret", "LargeInteriorTurret", "Front", 0, "Interior Front")]
    [InlineData("LargeMissileTurret", "", "Up", 0, "old")]                  // a turret of another kind keeps its name
    [InlineData("ShipConnector", "Connector", "Down", 0, "Connector Down")]
    [InlineData("ShipWelder", "LargeShipWelder", "Up", 3.5, "Welder Wing Right")]
    [InlineData("ShipWelder", "LargeShipWelder", "Up", -3.5, "Welder Wing Left")]
    [InlineData("ShipWelder", "LargeShipWelder", "Up", 3, "Welder Tank")]   // 3 cells is not yet a wing
    [InlineData("Decoy", "LargeDecoy", "Up", -7, "Decoy Wing Left")]
    [InlineData("Decoy", "LargeDecoy", "Up", 0, "Decoy Tank")]
    [InlineData("MyProgrammableBlock", "", "Up", 0, "PB")]
    [InlineData("Gyro", "LargeBlockGyro", "Up", 9, "old")]
    public void BaseName(string type, string subtype, string side, double off, string expected)
    {
        Assert.Equal(expected, Program.TestBaseName("MyObjectBuilder_" + type, subtype, side, off, "old"));
    }

    static List<IMyTerminalBlock> Group(params Vector3I[] places)
    {
        var w = new World();
        return places.Select(p => (IMyTerminalBlock)w.Add<IMyCameraBlock>("c", "Position", p).O).ToList();
    }

    static IEnumerable<string> Names(IEnumerable<IMyTerminalBlock> g) { return g.Select(b => b.CustomName); }

    [Fact(DisplayName = "t3 numeracja grupy wedlug Min: X, potem Y, potem Z; pojedynczy bez numeru; zajete numery sa pomijane")]
    public void Numbers()
    {
        var g = Group(new Vector3I(1, 0, 0), new Vector3I(0, 1, 0), new Vector3I(0, 0, 1), new Vector3I(0, 0, 0));
        Program.TestNumber(new List<IMyTerminalBlock>(g), "P.C", false, new HashSet<string>());
        Assert.Equal(new[] { "P.C 4", "P.C 3", "P.C 2", "P.C 1" }, Names(g));

        var one = Group(Vector3I.Zero);
        Program.TestNumber(one, "P.C", false, new HashSet<string>());
        Assert.Equal(new[] { "P.C" }, Names(one));
        Program.TestNumber(one, "P.C", true, new HashSet<string>());            // PB and Tank always have a number
        Assert.Equal(new[] { "P.C 1" }, Names(one));

        var later = Group(Vector3I.Zero);                                        // a block that came after the others were named
        Program.TestNumber(later, "P.C", false, new HashSet<string> { "P.C", "P.C 1", "P.C 3" });
        Assert.Equal(new[] { "P.C 2" }, Names(later));

        var w = new World();                                                     // programmable blocks go by EntityId, not by place
        var pbs = new List<IMyTerminalBlock>
        {
            (IMyTerminalBlock)w.Add<IMyProgrammableBlock>("a", "Position", new Vector3I(9, 0, 0)).O,
            (IMyTerminalBlock)w.Add<IMyProgrammableBlock>("b", "Position", new Vector3I(0, 0, 0)).O,
        };
        var order = pbs.ToList();
        pbs.Reverse();
        Program.TestNumber(pbs, "P.PB", true, new HashSet<string>());
        Assert.Equal(new[] { "P.PB 1", "P.PB 2" }, Names(order));
    }
}

/// <summary>Task 3: names and settings of the blocks on the mock ship.</summary>
public class Setup3
{
    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Setup3() { ship = new Ship(w); }

    // The lower block becomes the main one in its first run and goes through the blocks in the next ones.
    void Start() { p = w.Boot(ship.Pb); w.Tick(); Settle(w, p); }

    // Runs until the pass over the blocks is over.
    static void Settle(World world, Program prog)
    {
        for (int i = 0; i < 200 && World.Fld<bool>(prog, "_busy"); i++) world.Tick();
        Assert.False(World.Fld<bool>(prog, "_busy"));
        Assert.True(World.Fld<bool>(prog, "_setupDone"));
    }

    static string Name(P b) { return b.Get<string>("CustomName"); }
    static string[] Sorted(IEnumerable<P> blocks) { return blocks.Select(Name).OrderBy(x => x, StringComparer.Ordinal).ToArray(); }
    static string[] Full(params string[] names) { return names.Select(x => "LFMK1." + x).OrderBy(x => x, StringComparer.Ordinal).ToArray(); }
    static Base6Directions.Direction Forward(P b) { return b.Get<MyBlockOrientation>("Orientation").Forward; }

    [Fact(DisplayName = "t3 kamery: Front 1..7, Back 1, Back 2, Up, Down, Left, Right")]
    public void Cameras()
    {
        Start();
        Assert.Equal(Full("Camera Front 1", "Camera Front 2", "Camera Front 3", "Camera Front 4", "Camera Front 5", "Camera Front 6", "Camera Front 7",
            "Camera Back 1", "Camera Back 2", "Camera Up", "Camera Down", "Camera Left", "Camera Right"), Sorted(ship.Cameras));
        Assert.Equal("LFMK1.Camera Left", Name(ship.Cameras[0]));        // at x = 4, looks to Right of the grid: Left of the cockpit
        Assert.Equal("LFMK1.Camera Right", Name(ship.Cameras[1]));
    }

    [Fact(DisplayName = "t3 wiezyczki: Artillery Top 1, Artillery Top 2, Artillery Bottom; Gatling Left 1, Left 2")]
    public void Turrets()
    {
        foreach (var t in ship.Turrets) t.V["CustomName"] = t.Get<string>("CustomName").Replace(" [Cel]", "");      // the mark: Tests21
        Start();
        Assert.Equal(new[] { "LFMK1.Artillery Top 1", "LFMK1.Artillery Top 2", "LFMK1.Artillery Bottom" }, ship.Artillery.Select(Name));
        Assert.Equal(Full("Gatling Right 1", "Gatling Right 2", "Gatling Left 1", "Gatling Left 2", "Gatling Top", "Gatling Bottom"), Sorted(ship.Gatlings));
        Assert.Equal(Full("Assault Top 1", "Assault Top 2", "Assault Bottom 1", "Assault Bottom 2", "Assault Bottom 3"), Sorted(ship.Assault));
        Assert.Equal(4, ship.InteriorTurrets.Count(t => Name(t).StartsWith("LFMK1.Interior ")));
    }

    [Fact(DisplayName = "t3 silnik: kierunek pchania, nie plomienia")]
    public void Thrusters()
    {
        Start();
        // Forward of a thruster is where its flame goes. Up of the grid is the back of the cockpit: such a one pushes to the front.
        var front = ship.Thrusters.Where(t => Forward(t) == Base6Directions.Direction.Up).ToList();
        Assert.NotEmpty(front);
        Assert.All(front, t => Assert.Matches(@"^LFMK1\.Thruster (H2|Ion) Front \d+$", Name(t)));
        Assert.Matches(@"^LFMK1\.Thruster H2 Front \d+$", Name(ship.Thrusters[0]));     // the large one
        Assert.All(ship.Thrusters.Where(t => Forward(t) == Base6Directions.Direction.Forward), t => Assert.Contains(" Up ", Name(t)));
        Assert.Equal(79, ship.Thrusters.Select(Name).Distinct().Count());
    }

    [Fact(DisplayName = "t3 reszta blokow: skrzydla i zbiornik, konektor, PB, pozostale z dotychczasowa nazwa")]
    public void Others()
    {
        ship.Containers[0].V["CustomName"] = "Tools";
        Start();
        Assert.Equal(new[] { "LFMK1.Welder Wing Left", "LFMK1.Welder Wing Right", "LFMK1.Welder Tank 1", "LFMK1.Welder Tank 2" }, ship.Welders.Select(Name));
        Assert.Equal(new[] { "LFMK1.Decoy Wing Right", "LFMK1.Decoy Wing Left" }, ship.Decoys.Select(Name));
        Assert.Equal("LFMK1.Connector Down", Name(ship.Connector));
        Assert.Equal("LFMK1.PB 1", Name(ship.Pb));
        Assert.Equal("LFMK1.PB 2", Name(ship.Pb2));
        Assert.Equal("LFMK1.Control Seat 1", Name(ship.Pit));                 // by place, not by the number the game gave
        Assert.Equal("LFMK1.Control Seat 2", Name(ship.RearPit));
        Assert.Equal("LFMK1.Beacon", Name(ship.Beacon));
        Assert.Equal("LFMK1.Tools", Name(ship.Containers[0]));
        Assert.All(w.Blocks, b => Assert.StartsWith("LFMK1.", Name(b)));
        Assert.Equal(w.Blocks.Count, w.Blocks.Select(Name).Distinct().Count());
    }

    [Fact(DisplayName = "t3 nazwa zaczynajaca sie od LFMK1. zostaje")]
    public void OwnName()
    {
        ship.Cameras[2].V["CustomName"] = "LFMK1.Camera Front 1";           // the player's own, on any camera
        ship.Gyros[0].V["CustomName"] = "LFMK1.Moj zyroskop";
        Start();
        Assert.Equal("LFMK1.Camera Front 1", Name(ship.Cameras[2]));
        Assert.Equal("LFMK1.Moj zyroskop", Name(ship.Gyros[0]));
        Assert.DoesNotContain("CustomName", ship.Cameras[2].Log);
        Assert.Equal(13, ship.Cameras.Select(Name).Distinct().Count());      // the number 1 is taken
    }

    [Fact(DisplayName = "t3 blok z Ignore: nazwa i ustawienia bez zmian")]
    public void Ignored()
    {
        var left = new[] { ship.Cameras[0], ship.Artillery[0], ship.Antennas[0], ship.Welders[0], ship.Doors[0], ship.Gyros[0], ship.Move, ship.Sensor };
        foreach (var b in left) { b.V["CustomName"] = "x Ignore"; b.V["ShowOnHUD"] = true; }
        ship.Gyros[0].V["GyroOverride"] = true;
        ((IMyDoor)ship.Doors[0].O).OpenDoor();
        Start();
        w.Sec(20);
        Assert.All(left, b => { Assert.Equal(0, b.Writes); Assert.Equal("x Ignore", Name(b)); });
        Assert.Equal(0, ship.Doors[0].Count("CloseDoor"));
    }

    [Fact(DisplayName = "t3 numeracja ta sama po odwroceniu kolejnosci blokow w GridTerminalSystem")]
    public void SameNumbersInAnyOrder()
    {
        Start();
        var w2 = new World();
        var other = new Ship(w2);
        var first = w2.Blocks.ToList();                     // the same blocks in the same order as in w
        w2.Blocks.Reverse();
        var p2 = w2.Boot(other.Pb); w2.Tick(); Settle(w2, p2);
        Assert.Equal(w.Blocks.Select(Name), first.Select(Name));
    }

    [Fact(DisplayName = "t3 drugi Setup nic nie zapisuje")]
    public void Twice()
    {
        ((IMyDoor)ship.Doors[0].O).OpenDoor();
        Start();
        w.Sec(2);                                           // the lights get their state after the first screen
        // The log of the chosen target (task 16) gets one line at every start, on the scanner: not a setting.
        Func<int> logs = () => ship.Lcd.Log.Count(x => x == "CustomData");
        Assert.Equal(1, logs());
        int writes = w.Writes() - logs(), closed = ship.Doors.Sum(d => d.Count("CloseDoor"));
        Assert.True(writes > 100);
        Assert.Equal(1, closed);
        p.TestSetup();
        Settle(w, p);
        w.Sec(20);
        p = w.Boot(ship.Pb); w.Tick(); Settle(w, p);        // Recompile
        Assert.Equal(2, logs());
        Assert.Equal(writes, w.Writes() - logs());
        Assert.Equal(closed, ship.Doors.Sum(d => d.Count("CloseDoor")));
    }

    [Fact(DisplayName = "t3 anteny 1000 m i nadawanie; beacon wylaczony; spawarki, projektor, Move wylaczone; kamery EnableRaycast")]
    public void Settings()
    {
        foreach (var b in w.Blocks) b.V["ShowOnHUD"] = true;
        ship.Antennas[0].V["EnableBroadcasting"] = false;
        ship.Antennas[1].V["Enabled"] = false;
        foreach (var g in ship.Gyros) { g.V["GyroPower"] = 0.3f; g.V["GyroOverride"] = true; }
        ((IMyDoor)ship.Doors[4].O).OpenDoor();
        Start();
        Assert.All(w.Blocks, b => Assert.False(b.Get<bool>("ShowOnHUD")));
        Assert.All(ship.Antennas, a => { Assert.True(a.Get<bool>("Enabled")); Assert.True(a.Get<bool>("EnableBroadcasting")); Assert.Equal(1000f, a.Get<float>("Radius")); });
        Assert.False(ship.Beacon.Get<bool>("Enabled"));
        Assert.All(ship.Welders, x => Assert.False(x.Get<bool>("Enabled")));
        Assert.False(ship.Projector.Get<bool>("Enabled"));
        Assert.False(ship.Move.Get<bool>("Enabled"));
        Assert.True(ship.Move.Get<bool>("CollisionAvoidance"));
        Assert.True(ship.Move.Get<bool>("AlignToPGravity"));
        Assert.Equal(0, ship.Def.Writes - ship.Def.Log.Count(x => x == "CustomName" || x == "ShowOnHUD"));
        Assert.All(ship.Cameras, c => Assert.True(c.Get<bool>("EnableRaycast")));
        Assert.All(ship.Gyros, g => { Assert.Equal(1f, g.Get<float>("GyroPower")); Assert.False(g.Get<bool>("GyroOverride")); });
        Assert.All(ship.Doors, d => Assert.Equal(DoorStatus.Closed, d.Get<DoorStatus>("Status")));
    }

    [Fact(DisplayName = "t3 wiezyczki: zasieg maksymalny z suwaka i cele wedlug typu")]
    public void Targets()
    {
        foreach (var t in ship.Turrets) t.V["TargetNeutrals"] = true;
        Start();
        Assert.All(ship.Artillery, t => Assert.Equal(2000f, t.Get<float>("Range")));
        Assert.All(ship.Assault, t => Assert.Equal(1400f, t.Get<float>("Range")));
        Func<P, string> targets = t => string.Join(" ", new[] { "LargeGrids", "Stations", "SmallGrids", "Missiles", "Characters", "Meteors", "Neutrals", "Enemies" }
            .Where(x => t.Get<bool>("Target" + x)));
        Assert.All(ship.Artillery, t => Assert.Equal("LargeGrids Stations SmallGrids Enemies", targets(t)));
        Assert.All(ship.Assault, t => Assert.Equal("LargeGrids Stations SmallGrids Enemies", targets(t)));
        Assert.All(ship.Gatlings, t => Assert.Equal("SmallGrids Missiles Characters Meteors Enemies", targets(t)));
        Assert.All(ship.InteriorTurrets, t => Assert.Equal("SmallGrids Missiles Characters Enemies", targets(t)));
    }

    [Fact(DisplayName = "t3 czujnik: zasieg na caly kadlub, wykrywa graczy, wlasciciela i sojusznikow")]
    public void Sensor()
    {
        ship.Sensor.V["Enabled"] = false;
        Start();
        var s = (IMySensorBlock)ship.Sensor.O;
        Assert.True(s.Enabled && s.DetectPlayers && s.DetectOwner && s.DetectFriendly);
        var m = s.WorldMatrix;
        Action<Vector3D, float> reaches = (dir, extend) =>
        {
            double end = w.Blocks.Max(b => Vector3D.Dot(World.Matrix(b).Translation - s.GetPosition(), dir));
            Assert.InRange(extend, Math.Min(s.MaxRange, end + 1.25), Math.Min(s.MaxRange, end + 8));
        };
        reaches(m.Left, s.LeftExtend); reaches(m.Right, s.RightExtend); reaches(m.Up, s.TopExtend);
        reaches(m.Down, s.BottomExtend); reaches(m.Forward, s.FrontExtend); reaches(m.Backward, s.BackExtend);
    }

    // The script's own mark ("LF zasieg ") is not dropped here: a call ends it and puts the remembered values back (Tests10).
    [Theory(DisplayName = "t3 antena ze znacznikiem \"SWFNet zasieg 5000\": znacznik usuniety, zasieg 1000")]
    [InlineData("SWFNet zasieg 5000", "")]
    [InlineData("moje\nSWFNet zasieg 3000", "moje")]
    public void OldMark(string data, string left)
    {
        ship.Antennas[0].V["CustomData"] = data;
        ship.Antennas[0].V["Radius"] = 2000f;
        Start();
        Assert.Equal(left, ship.Antennas[0].Get<string>("CustomData"));
        Assert.Equal(1000f, ship.Antennas[0].Get<float>("Radius"));
    }

    [Fact(DisplayName = "t3 blad wlasciwosci terminala wiezyczki: skrypt dziala, komunikat w _msg")]
    public void TurretFails()
    {
        ship.Artillery[0].F["GetProperty"] = a => null;
        ship.Assault[0].F["set_TargetSmallGrids"] = a => { throw new InvalidOperationException("atrapa"); };
        Start();
        Assert.Contains("Wiezyczki", World.Fld<string>(p, "_msg"));
        Assert.Contains("Wiezyczki", w.Echo(ship.Pb));
        Assert.All(ship.Artillery.Skip(1), t => Assert.Equal(2000f, t.Get<float>("Range")));
        Assert.All(ship.Gatlings, t => Assert.True(t.Get<bool>("TargetMeteors")));
        Assert.Equal("LFMK1.Camera Up", Name(ship.Cameras[11]));       // the rest of Setup was done
        w.Sec(20);
    }

    [Fact(DisplayName = "t3 Setup w porcjach: jeden przebieg zapisuje najwyzej SetupPerRun blokow")]
    public void Slices()
    {
        foreach (var b in w.Blocks) b.V["ShowOnHUD"] = true;           // every block has something to set and a name to get
        int per = 40, runs = 2 * w.Blocks.Count / per + 1, done = 0;
        p = w.Boot(ship.Pb);
        Assert.Equal(0, w.Writes());                                   // the constructor only looks for the blocks
        Assert.Equal(per, World.Fld<int>(p, "SetupPerRun"));
        w.Tick();
        Assert.Contains("Ustawianie blokow", w.Echo(ship.Pb));
        for (int i = 2; i <= runs + 10; i++)
        {
            var before = w.Blocks.Select(b => b.Writes).ToList();
            w.Tick();
            int touched = w.Blocks.Where((b, k) => b.Writes > before[k]).Count();
            Assert.True(touched <= per, "run " + i + " wrote " + touched + " blocks");
            if (done == 0 && World.Fld<bool>(p, "_setupDone")) done = i;
        }
        Assert.InRange(done, 2, runs);
        Assert.DoesNotContain("Ustawianie blokow", w.Echo(ship.Pb));
        Assert.All(w.Blocks, b => { Assert.StartsWith("LFMK1.", Name(b)); Assert.False(b.Get<bool>("ShowOnHUD")); });
    }

    // Switched on and open, as in a fight or a flight from one; with the line an old call for help left.
    void Busy()
    {
        foreach (var x in ship.Welders) x.V["Enabled"] = true;
        ship.Projector.V["Enabled"] = true;
        ship.Move.V["Enabled"] = true;
        ((IMyDoor)ship.Doors[0].O).OpenDoor();
        ship.Antennas[0].V["CustomData"] = "SWFNet zasieg 5000";
    }

    void AssertBusy()
    {
        Assert.All(ship.Welders, x => Assert.True(x.Get<bool>("Enabled")));
        Assert.True(ship.Projector.Get<bool>("Enabled"));
        Assert.True(ship.Move.Get<bool>("Enabled"));
        Assert.Equal(DoorStatus.Open, ship.Doors[0].Get<DoorStatus>("Status"));
        // The call for help it tells of is over (nothing is damaged): the repair module puts back what the mark says and drops it.
        for (int i = 0; i < 18 && ship.Antennas[0].Get<string>("CustomData") != ""; i++) w.Tick();
        Assert.Equal("", ship.Antennas[0].Get<string>("CustomData"));
        Assert.Equal(5000f, ship.Antennas[0].Get<float>("Radius"));
    }

    [Fact(DisplayName = "t3 start glownego bloku: Move, spawarki, projektor wylaczone, drzwi zamkniete, stary znacznik usuniety")]
    public void StartState()
    {
        Busy();
        Start();
        Assert.All(ship.Welders, x => Assert.False(x.Get<bool>("Enabled")));
        Assert.False(ship.Projector.Get<bool>("Enabled"));
        Assert.False(ship.Move.Get<bool>("Enabled"));
        Assert.Equal(DoorStatus.Closed, ship.Doors[0].Get<DoorStatus>("Status"));
        Assert.Equal("", ship.Antennas[0].Get<string>("CustomData"));
    }

    [Fact(DisplayName = "t3 odswiez w trakcie pracy: nowy blok dostaje nazwe, a Move, spawarki, projektor i drzwi zostaja")]
    public void NewBlockKeepsTheState()
    {
        Start();
        Busy();
        var cam = w.Add<IMyCameraBlock>("Camera 14", "DefinitionDisplayNameText", "Camera", "BlockDefinition", World.Def("CameraBlock", "LargeCameraBlock"));
        w.Tick("odswiez");
        Settle(w, p);
        Assert.StartsWith("LFMK1.Camera ", Name(cam));
        Assert.True(cam.Get<bool>("EnableRaycast"));
        AssertBusy();
    }

    [Theory(DisplayName = "t3 przejecie przez drugi blok nie rusza Move, spawarek, projektora ani drzwi")]
    [InlineData(true)]          // the main one is destroyed in flight
    [InlineData(false)]         // the second starts beside a silent main one and takes over later
    public void TakeoverKeepsTheState(bool wasMain)
    {
        if (wasMain) Start();
        var second = w.Boot(ship.Pb2);
        w.Tick();
        Assert.False(World.Fld<bool>(second, "_main"));
        Busy();
        if (wasMain) w.Destroy(ship.Pb);
        w.Sec(wasMain ? 3 : 7);          // a destroyed main block is replaced at once, a silent one after TakeOver
        Assert.True(World.Fld<bool>(second, "_main"));
        Settle(w, second);
        Assert.Equal("LFMK1.PB 2", Name(ship.Pb2));                    // names and settings are its work now
        // Welders found on are kept for WelderKeep, the projector with them.
        AssertBusy();
        w.Sec(4);                                                      // and the start state never comes
        Assert.True(ship.Move.Get<bool>("Enabled"));
        Assert.Equal(DoorStatus.Open, ship.Doors[0].Get<DoorStatus>("Status"));
        Assert.DoesNotContain("SWFNet zasieg", ship.Antennas[0].Get<string>("CustomData"));
    }

    // ---- Side() is for any later task, at any time

    static VRage.Game.ModAPI.Ingame.IMyCubeBlock Block(P b) { return (VRage.Game.ModAPI.Ingame.IMyCubeBlock)b.O; }

    [Fact(DisplayName = "t3 Side: dziala przed pierwszym Setup, bez nazywania i po zmianie kokpitu; bez kokpitu pusty napis")]
    public void SideAnyTime()
    {
        ship.Pit.V["IsMainCockpit"] = true;                            // the one in use
        w.Grid.V["CustomName"] = "statek";                             // no prefix: nothing is named
        p = w.Boot(ship.Pb);
        Assert.Equal("Left", p.TestSide(Block(ship.Cameras[0])));      // before the first Setup
        w.Tick(); Settle(w, p);
        Assert.Equal("Left", p.TestSide(Block(ship.Cameras[0])));
        Assert.Equal("Up", p.TestSide(Block(ship.Cameras[11])));

        // The rear cockpit turned round: when it is the one in use, the answers are its own.
        ship.RearPit.V["Orientation"] = new MyBlockOrientation(Base6Directions.Direction.Up, Base6Directions.Direction.Backward);
        w.Destroy(ship.Pit);
        Assert.Equal("Right", p.TestSide(Block(ship.Cameras[0])));      // at once, without a new look at the grid

        w.Destroy(ship.RearPit); w.Destroy(ship.Remote);
        Assert.Equal("", p.TestSide(Block(ship.Cameras[0])));
    }

    // ---- the start state and pauses

    // The first slice done, welders, projector, Move and doors not reached yet.
    void StartAndOneSlice() { Busy(); p = w.Boot(ship.Pb); w.Tick(); Assert.True(World.Fld<bool>(p, "_busy")); }

    void AssertStartState()
    {
        Assert.All(ship.Welders, x => Assert.False(x.Get<bool>("Enabled")));
        Assert.False(ship.Projector.Get<bool>("Enabled"));
        Assert.False(ship.Move.Get<bool>("Enabled"));
        Assert.Equal(DoorStatus.Closed, ship.Doors[0].Get<DoorStatus>("Status"));
        Assert.Equal("", ship.Antennas[0].Get<string>("CustomData"));
    }

    void AssertAllNamed()
    {
        var there = w.Blocks.Where(b => !b.Get<bool>("Closed")).ToList();
        Assert.All(there, b => Assert.StartsWith("LFMK1.", Name(b)));
        Assert.Equal(there.Count, there.Select(Name).Distinct().Count());
    }

    void Pause(double seconds) { ship.Pb.V["IsWorking"] = false; w.Sec(seconds); ship.Pb.V["IsWorking"] = true; w.Tick(); }

    [Fact(DisplayName = "t3 przerwa 2 s w trakcie pierwszego przejscia: stan wyjsciowy dokonczony")]
    public void PauseDuringTheFirstPass()
    {
        StartAndOneSlice();
        Pause(2);
        Settle(w, p);
        AssertStartState();
        AssertAllNamed();
    }

    [Fact(DisplayName = "t3 przerwa dluzsza niz TakeOver w trakcie pierwszego przejscia: stan wyjsciowy juz nie")]
    public void LongPauseDuringTheFirstPass()
    {
        StartAndOneSlice();
        Pause(8);                                                      // the other block may have worked the ship meanwhile
        Settle(w, p);
        AssertBusy();
        AssertAllNamed();
    }

    [Fact(DisplayName = "t3 po czuwaniu niedokonczony stan wyjsciowy przepada")]
    public void StandbyDropsThePendingStartState()
    {
        StartAndOneSlice();
        ship.Pb.V["CustomName"] = Name(ship.Pb) + " Ignore";           // stands by
        w.Sec(1);
        Assert.False(World.Fld<bool>(p, "_main"));
        ship.Pb.V["CustomName"] = "Programmable Block";
        w.Sec(1);
        Assert.True(World.Fld<bool>(p, "_main"));
        Settle(w, p);
        AssertBusy();
    }

    // ---- the pass and what happens meanwhile

    [Fact(DisplayName = "t3 przejecie w trakcie przejscia: drugi blok konczy nazwy bez powtorzen")]
    public void TakeoverDuringThePass()
    {
        p = w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);
        w.Sec(1);                                                      // some names are written, not all
        Assert.InRange(w.Blocks.Count(b => Name(b).StartsWith("LFMK1.")), 1, w.Blocks.Count - 1);
        Assert.True(World.Fld<bool>(p, "_busy"));
        w.Destroy(ship.Pb);
        w.Sec(2);
        Settle(w, second);
        AssertAllNamed();
    }

    [Fact(DisplayName = "t3 blok zniszczony w trakcie przejscia: reszta nazwana")]
    public void DestroyedDuringThePass()
    {
        p = w.Boot(ship.Pb); w.Tick();
        w.Destroy(ship.Cameras[0]);                                    // not looked at yet
        w.Destroy(ship.Gyros[0]);                                      // looked at, waits for its name
        var other = w.NewGrid("Odlamek", () => MatrixD.CreateTranslation(100, 0, 0));
        ship.Gyros[1].V["CubeGrid"] = other.O;                         // the same, but split off the ship
        Settle(w, p);
        Assert.Equal("Camera", Name(ship.Cameras[0]));
        Assert.Equal("Gyroscope", Name(ship.Gyros[0]));
        Assert.Equal("Gyroscope 2", Name(ship.Gyros[1]));
        Assert.All(w.Blocks.Except(new[] { ship.Cameras[0], ship.Gyros[0], ship.Gyros[1] }), b => Assert.StartsWith("LFMK1.", Name(b)));
    }

    [Fact(DisplayName = "t3 przejecie nie zapisuje w blokach zamknietych ani odlaczonych od konstrukcji")]
    public void TakeoverLeavesLostBlocks()
    {
        p = w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);                                  // its lists are from now
        var other = w.NewGrid("Odlamek", () => MatrixD.CreateTranslation(100, 0, 0));
        var lost = new[] { ship.Gyros[0], ship.Gyros[1], ship.Cameras[0] };
        w.Destroy(ship.Pb);
        foreach (var b in lost) b.V["ShowOnHUD"] = true;
        foreach (var g in ship.Gyros) g.V["GyroOverride"] = true;
        w.Destroy(ship.Gyros[0]);
        ship.Gyros[1].V["CubeGrid"] = other.O;
        ship.Cameras[0].V["CubeGrid"] = other.O;
        w.Sec(2);
        Assert.True(World.Fld<bool>(second, "_main"));
        Settle(w, second);
        Assert.All(lost, b => Assert.Equal(0, b.Writes));
    }

    [Fact(DisplayName = "t3 zniszczony nazwany blok: nazwy pozostalych bez zmian")]
    public void DestroyedNamedBlock()
    {
        Start();
        var names = w.Blocks.Select(Name).ToList();
        w.Destroy(ship.Cameras[2]); w.Destroy(ship.Containers[0]);
        w.Tick("odswiez"); w.Sec(20);
        Assert.Equal(names, w.Blocks.Select(Name));
    }

    P NewCamera()
    {
        return w.Add<IMyCameraBlock>("Camera 14", "DefinitionDisplayNameText", "Camera", "BlockDefinition", World.Def("CameraBlock", "LargeCameraBlock"));
    }

    [Fact(DisplayName = "t3 kokpit zniszczony w trakcie przejscia: kierunki od nastepnego, nie ze zniszczonego")]
    public void CockpitLostDuringThePass()
    {
        ship.Pit.V["IsMainCockpit"] = true;                            // the one in use
        p = w.Boot(ship.Pb); w.Tick();
        w.Destroy(ship.Pit);
        ship.Pit.F["get_WorldMatrix"] = a => MatrixD.Identity;         // what a removed block answers is not to be trusted
        Settle(w, p);
        Assert.Equal("LFMK1.Camera Left", Name(ship.Cameras[0]));
        Assert.Equal("LFMK1.Camera Up", Name(ship.Cameras[11]));
    }

    [Fact(DisplayName = "t3 ostatni kokpit zniszczony w trakcie przejscia: bez nazw zamiast zlych")]
    public void LastCockpitLostDuringThePass()
    {
        p = w.Boot(ship.Pb); w.Tick();
        foreach (var seat in new[] { ship.Pit, ship.RearPit, ship.Remote }) { w.Destroy(seat); seat.F["get_WorldMatrix"] = a => MatrixD.Identity; }
        Settle(w, p);
        Assert.Equal("Camera", Name(ship.Cameras[0]));
        Assert.True(ship.Cameras[0].Get<bool>("EnableRaycast"));
    }

    [Fact(DisplayName = "t3 nazwa siatki bez wielkich liter i cyfr: komunikat w _msg")]
    public void NoPrefixMessage()
    {
        w.Grid.V["CustomName"] = "statek";
        Start();
        Assert.Contains("NamePrefix", World.Fld<string>(p, "_msg"));
        Assert.Contains("NamePrefix", w.Echo(ship.Pb));
        Assert.Equal("Camera", Name(ship.Cameras[0]));
    }

    // ---- the lists are built at the start

    [Theory(DisplayName = "t3 blok dodany po starcie: bez nazwy, ustawien, zapisow i przebudowy list az do odswiez albo Recompile")]
    [InlineData(false)]
    [InlineData(true)]
    public void AddedAfterStart(bool recompile)
    {
        Start();
        w.Sec(2);                                           // the lights get their state after the first screen
        var names = w.Blocks.Select(Name).ToList();
        var cam = w.Add<IMyCameraBlock>("Camera 14", "DefinitionDisplayNameText", "Camera", "Orientation",
            new MyBlockOrientation(Base6Directions.Direction.Down, Base6Directions.Direction.Backward), "BlockDefinition", World.Def("CameraBlock", "LargeCameraBlock"));
        int writes = w.Writes(), searches = w.Searches();
        w.Sec(60);
        Assert.Equal("Camera 14", Name(cam));
        Assert.False(cam.Get<bool>("EnableRaycast"));
        Assert.Equal(writes, w.Writes());
        Assert.Equal(searches, w.Searches());
        Assert.Equal(13, World.Fld<System.Collections.ICollection>(p, "_cams").Count);

        if (recompile) p = w.Boot(ship.Pb);
        w.Tick(recompile ? "" : "odswiez"); Settle(w, p);
        Assert.Equal("LFMK1.Camera Front 8", Name(cam));
        Assert.True(cam.Get<bool>("EnableRaycast"));
        Assert.Equal(names, w.Blocks.Take(names.Count).Select(Name));
    }

    [Fact(DisplayName = "t3 po zniszczeniu blokow zaden przebieg nie szuka po siatce, tylko przejecie raz; _pit nastepny z listy")]
    public void NoSearchAfterALoss()
    {
        ship.Pit.V["IsMainCockpit"] = true;                            // the one in use
        Start();
        var second = w.Boot(ship.Pb2);
        w.Tick();
        int searches = w.Searches();
        w.Destroy(ship.Cameras[0]); w.Destroy(ship.Gyros[0]); w.Destroy(ship.Pit);
        w.Sec(20);
        Assert.Same(ship.RearPit.O, World.Fld<object>(p, "_pit"));
        w.Destroy(ship.RearPit);
        w.Sec(1);
        Assert.Same(ship.Remote.O, World.Fld<object>(p, "_pit"));
        Assert.Equal(searches, w.Searches());
        w.Destroy(ship.Pb);                                             // the second reads the list once as it takes over (task 18)
        w.Sec(20);
        Assert.True(World.Fld<bool>(second, "_main"));
        Settle(w, second);
        Assert.Same(ship.Remote.O, World.Fld<object>(second, "_pit"));
        w.Destroy(ship.Remote);
        w.Sec(1);
        Assert.Null(World.Fld<object>(second, "_pit"));
        Assert.Equal(searches + 1, w.Searches());
    }

    [Fact(DisplayName = "t3 czuwajacy blok nie nazywa i nie ustawia")]
    public void Standby()
    {
        w.Boot(ship.Pb2);                                              // alone, but waiting for the lower one
        w.Sec(4);
        Assert.Equal(0, w.Writes());
    }

    [Fact(DisplayName = "t3 bez kokpitu i Remote Control: nazwy czekaja, ustawienia ida")]
    public void NoCockpit()
    {
        w.Destroy(ship.Pit); w.Destroy(ship.RearPit); w.Destroy(ship.Remote);
        Start();
        Assert.Equal("Camera", Name(ship.Cameras[0]));
        Assert.True(ship.Cameras[0].Get<bool>("EnableRaycast"));
    }
}
