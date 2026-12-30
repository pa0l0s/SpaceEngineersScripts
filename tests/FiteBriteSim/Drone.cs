using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Dir = VRageMath.Base6Directions.Direction;

/// <summary>The ship of the blueprint "Fite Brite Drone_7" on the grid of a World: its functional blocks where the blueprint has them, so its box,
/// its connector and its thrust each way are the real ones. No armour; blocks the script has no use for yet (reactors, tanks, ...) are left out.
/// The front of the cockpit is Down of the grid, its top is Forward of the grid, the connector looks to Up of the grid: the tail.
/// It starts free in space at the origin, at rest, batteries full, 5 magazines in every gun, nothing seen.</summary>
public class Drone
{
    /// <summary>N of one LargeBlockSmallModularThruster, and of the LargeBlockSmallHydrogenThrust: ForceMagnitude in Content/Data/CubeBlocks.</summary>
    public const float Ion = 345600, Hydrogen = 1080000;
    const float TerminalKg = 220000;
    /// <summary>m from the middle of the connector to its face.</summary>
    public const double Face = 1.25;

    readonly World _w;
    public readonly P Pb, Rc, Pit, Con, Antenna, Beacon, Warhead, Gun, Off, Move, Sensor, IgnoredLight, H2Thruster, Lcd;
    /// <summary>Thrusters: the 22 ion ones only.</summary>
    public readonly List<P> Lights = new List<P>(), Thrusters = new List<P>(), Gyros = new List<P>(), Batteries = new List<P>(), Antennas = new List<P>(), Lasers = new List<P>(),
        Assault = new List<P>(), Gatlings = new List<P>(), Interior = new List<P>(), Cams = new List<P>();
    public ScriptingClass.Program Prog;

    /// <summary>hydrogen = false: the ship without its hydrogen thruster.</summary>
    public Drone(World w, bool hydrogen = true)
    {
        _w = w;
        Pb = One<IMyProgrammableBlock>("Programmable Block", -1, -1, -1, Dir.Left, Dir.Forward);
        w.GiveScreens(Pb, 1, new Vector2(512, 512), new Vector2(512, 320));
        Rc = One<IMyRemoteControl>("Remote Control", 0, 0, -2, Dir.Down, Dir.Forward);
        Pit = One<IMyCockpit>("Cockpit", 0, -6, -2, Dir.Down, Dir.Forward);
        w.GiveScreens(Pit, 6, new Vector2(256, 256), new Vector2(256, 192));
        Con = One<IMyShipConnector>("Connector", 0, 5, -1, Dir.Up, Dir.Backward);
        Con.V["BlockDefinition"] = World.Def("ShipConnector", "Connector");
        for (int i = -2; i <= 2; i += 4) { var g = One<IMyGyro>("Gyroscope", i, 1, -1, Dir.Down, i < 0 ? Dir.Left : Dir.Right); g.V["GyroPower"] = 1f; Gyros.Add(g); }
        foreach (var at in new[] { new Vector3I(-1, -2, -1), new Vector3I(-2, -1, -1), new Vector3I(1, -2, -1), new Vector3I(2, -1, -1) })
        {
            var b = One<IMyBatteryBlock>("Battery", at.X, at.Y, at.Z, at.X == 2 ? Dir.Left : Dir.Right, Dir.Forward);
            b.V["MaxStoredPower"] = 3f; b.V["CurrentStoredPower"] = 3f;
            Batteries.Add(b);
        }
        for (int i = -4; i <= 4; i += 8)
        {
            var a = Box<IMyRadioAntenna>("Antenna", new Vector3I(i, -2, -1), new Vector3I(i, 0, -1), i > 0 ? Dir.Forward : Dir.Backward, Dir.Down);
            a.V["Radius"] = 1234f; a.V["EnableBroadcasting"] = true;
            Antennas.Add(a);
        }
        Antenna = Antennas[0];
        Lasers.Add(Box<IMyLaserAntenna>("Laser Antenna", new Vector3I(4, 3, -1), new Vector3I(5, 3, -1), Dir.Up, Dir.Right));
        Lasers.Add(Box<IMyLaserAntenna>("Laser Antenna 2", new Vector3I(-5, 3, -1), new Vector3I(-4, 3, -1), Dir.Up, Dir.Left));
        Beacon = Box<IMyBeacon>("Beacon", new Vector3I(0, 1, -2), new Vector3I(0, 2, -2), Dir.Forward, Dir.Up);
        Beacon.V["Radius"] = 1000f;
        Warhead = One<IMyWarhead>("Warhead", 1, -1, -1, Dir.Forward, Dir.Up);
        Off = One<IMyOffensiveCombatBlock>("AI Offensive", -1, -3, -1, Dir.Forward, Dir.Up);
        Move = One<IMyFlightMovementBlock>("AI Flight", 1, -4, -1, Dir.Down, Dir.Forward);
        Sensor = One<IMySensorBlock>("Sensor", -1, 0, 1, Dir.Backward, Dir.Down);
        for (int i = 0; i < 4; i++) Lights.Add(Light("Interior Light " + (i + 1), new Vector3I(i % 2 == 0 ? -1 : 1, i < 2 ? -7 : 5, -1) * new Vector3I(i < 2 ? 1 : 2, 1, 1)));
        IgnoredLight = Light("Cabin Light Ignore", new Vector3I(0, -4, 0));

        Gun = Box<IMySmallMissileLauncher>("Artillery", new Vector3I(0, -9, -1), new Vector3I(0, -6, -1), Dir.Down, Dir.Backward);
        Load(Gun, "LargeCalibreAmmo");
        Assault.Add(Box<IMyLargeMissileTurret>("Assault Cannon Turret", new Vector3I(-1, -6, -4), new Vector3I(1, -4, -3), Dir.Down, Dir.Forward));
        Assault.Add(Box<IMyLargeMissileTurret>("Assault Cannon Turret 2", new Vector3I(-1, -6, 1), new Vector3I(1, -4, 2), Dir.Down, Dir.Backward));
        Gatlings.Add(Box<IMyLargeGatlingTurret>("Gatling Turret", new Vector3I(-1, -3, -5), new Vector3I(1, -1, -3), Dir.Down, Dir.Forward));
        Gatlings.Add(Box<IMyLargeGatlingTurret>("Gatling Turret 2", new Vector3I(-1, -3, 1), new Vector3I(1, -1, 3), Dir.Down, Dir.Backward));
        foreach (var at in new[] { new Vector3I(-1, 2, -3), new Vector3I(1, 2, -3), new Vector3I(-1, 3, 1), new Vector3I(1, 3, 1) })
            Interior.Add(One<IMyLargeInteriorTurret>("Interior Turret", at.X, at.Y, at.Z, Dir.Left, Dir.Forward));
        foreach (var g in Assault) Load(g, "MediumCalibreAmmo");
        foreach (var g in Gatlings) Load(g, "NATO_25x184mm");
        foreach (var g in Interior) Load(g, "AntiPersonnelTurret_Mag");

        Lcd = One<IMyTextPanel>("Transparent LCD", 0, -7, -2, Dir.Backward, Dir.Forward);
        Lcd.V["BlockDefinition"] = World.Def("TextPanel", "TransparentLCDLarge");
        foreach (var at in new[] { new Vector3I(-1, -8, -1), new Vector3I(1, -8, -1), new Vector3I(-2, -4, -1), new Vector3I(2, -4, -1), new Vector3I(0, -5, 0) })
        {
            var c = One<IMyCameraBlock>("Camera", at.X, at.Y, at.Z, Dir.Down, Dir.Forward);
            c.F["CanScan"] = a => true;
            Cams.Add(c);
        }

        // Where the flame goes, and the cells. The ship is pushed the other way: 6 forward (to Down of the grid), 4 back, 4 up, 4 down, 2 right, 2 left.
        foreach (int x in new[] { -3, -2, -1, 1, 2, 3 }) Thruster(Dir.Up, x, 3, -1, x, 4, -1);
        foreach (int x in new[] { -3, 3 }) Thruster(Dir.Down, x, -1, -1, x, 0, -1);
        foreach (int x in new[] { -1, 1 }) Thruster(Dir.Down, x, -6, -1, x, -5, -1);
        foreach (int x in new[] { -2, -1, 1, 2 }) { Thruster(Dir.Forward, x, 0, -2, x, 0, -1); Thruster(Dir.Backward, x, 2, -1, x, 2, 0); }
        foreach (int y in new[] { 1, 2 }) { Thruster(Dir.Left, -4, y, -1, -3, y, -1); Thruster(Dir.Right, 3, y, -1, 4, y, -1); }
        if (hydrogen)
        {
            H2Thruster = One<IMyThrust>("Hydrogen Thruster", 0, 4, 0, Dir.Up, Dir.Backward);
            H2Thruster.V["MaxThrust"] = Hydrogen;
            H2Thruster.V["BlockDefinition"] = World.Def("Thrust", "LargeBlockSmallHydrogenThrust");
        }
        // What the terminal blocks of the blueprint weigh together, in equal parts: the script guesses from it until it can weigh the ship.
        var mine = w.Blocks.Where(b => ReferenceEquals(b.V["CubeGrid"], w.Grid.O)).ToList();
        foreach (var b in mine) b.V["Mass"] = TerminalKg / mine.Count;
    }

    P Box<T>(string name, Vector3I min, Vector3I max, Dir forward, Dir up) where T : IMyTerminalBlock
    {
        return _w.Add<T>(name, "Position", min, "Min", min, "Max", max, "Orientation", new MyBlockOrientation(forward, up));
    }

    P One<T>(string name, int x, int y, int z, Dir forward, Dir up) where T : IMyTerminalBlock { return Box<T>(name, new Vector3I(x, y, z), new Vector3I(x, y, z), forward, up); }

    P Light(string name, Vector3I at)
    {
        var l = Box<IMyInteriorLight>(name, at, at, Dir.Backward, Dir.Right);
        l.V["Color"] = Color.White; l.V["BlinkIntervalSeconds"] = 0f; l.V["BlinkLength"] = 10f;
        return l;
    }

    void Thruster(Dir flame, int x0, int y0, int z0, int x1, int y1, int z1)
    {
        var t = Box<IMyThrust>("Ion Thruster " + (Thrusters.Count + 1), new Vector3I(x0, y0, z0), new Vector3I(x1, y1, z1), flame, Base6Directions.GetPerpendicular(flame));
        t.V["MaxThrust"] = Ion;
        t.V["BlockDefinition"] = World.Def("Thrust", "LargeBlockSmallModularThruster");
        Thrusters.Add(t);
    }

    // The magazine a gun takes, and 5 of them in it.
    void Load(P gun, string ammo)
    {
        var c = _w.GiveCargo(gun, 1)[0];
        c.Accepts.Add(Mag(ammo));
        c.Add(Mag(ammo), 5);
    }

    static MyItemType Mag(string subtype) { return new MyItemType("MyObjectBuilder_AmmoMagazine", subtype); }

    /// <summary>The magazines of these guns, all of them: n in each.</summary>
    public void Rounds(double n, params P[] guns)
    {
        foreach (var g in guns) { var c = _w.CargoOf(g); var t = c.Accepts[0]; c.Add(t, (MyFixedPoint)(n - c.Amount(t.SubtypeId))); }
    }

    /// <summary>The guns that decide whether it can fight: the artillery and both assault turrets.</summary>
    public P[] BigGuns { get { return new[] { Gun }.Concat(Assault).ToArray(); } }

    /// <summary>All gyroscopes broken, or whole again.</summary>
    public void GyrosWork(bool on) { foreach (var g in Gyros) g.V["IsFunctional"] = on; }

    /// <summary>The middle of the face of the connector.</summary>
    public Vector3D Tip { get { var c = World.Matrix(Con); return c.Translation + c.Forward * Face; } }

    /// <summary>What a ship saves that hangs in space with nobody aboard since her last port, and does not know the base.</summary>
    public string Fresh { get { return "0|0;0|0|0|0|10000|0|||||0@" + Pb.Get<long>("EntityId"); } }

    /// <summary>Recompile: a new Program in the programmable block, with this Storage; none given: Fresh. "" is a block that never ran: for all it knows somebody is aboard.</summary>
    public ScriptingClass.Program Boot(string storage = null) { return Prog = _w.Boot(Pb, storage ?? Fresh); }

    public string State { get { return Prog.TestState; } }
    public T F<T>(string field) { return World.Fld<T>(Prog, field); }
    public void Set(string field, object v) { World.Set(Prog, field, v); }
    public string Storage { get { return World.StorageOf(Prog); } }
    public string Panel { get { return F<string>("_panel"); } }

    /// <summary>Battery level 0..1; the script reads it once a second.</summary>
    public void Charge(double part) { foreach (var b in Batteries) b.V["CurrentStoredPower"] = (float)(3 * part); }

    /// <summary>What the AI Offensive block has found: the id of an enemy, null = nobody.</summary>
    public void Enemy(long? id) { _w.Search(Off).V["FoundEnemyId"] = id.HasValue ? (object)id.Value : null; }

    /// <summary>The pilot in the cockpit, or not.</summary>
    public void Sit(bool on = true) { Pit.V["IsUnderControl"] = on; }

    /// <summary>Somebody 20 m beside the ship, as the sensor reports him; null = nobody there.</summary>
    public void Beside(MyRelationsBetweenPlayerAndBlock? who)
    {
        Sensor.V["Seen"] = who == null ? new List<MyDetectedEntityInfo>() : new List<MyDetectedEntityInfo> { World.Seen(_w.Pos + new Vector3D(20, 0, 0), who.Value) };
    }

    /// <summary>Puts the drone into a port and locks it there: its connector against the face of the port.</summary>
    public void SitIn(P port)
    {
        MatrixD pm = World.Matrix(port);
        // The connector looks along Up of the grid: Down of the grid, the front of the cockpit, out of the port.
        _w.W = MatrixD.CreateWorld(Vector3D.Zero, pm.Up, -pm.Forward);
        _w.Vel = _w.Omega = Vector3D.Zero;
        Vector3D face = pm.Translation + pm.Forward * 1.25, mine = Tip;
        _w.Pos = face - mine;
        World.Lock(Con, port);
    }

    /// <summary>Steps of the world for sec seconds; each: before every step, with the number of the step.</summary>
    public void Run(double sec, Action<int> each = null)
    {
        for (int i = 0, n = (int)Math.Round(sec / World.Dt); i < n; i++) { if (each != null) each(i); _w.Tick(); }
    }

    /// <summary>Messages the drone sent on a channel so far.</summary>
    public List<Sent> SentOn(string tag) { long me = Pb.Get<long>("EntityId"); return _w.Sent.Where(s => s.From == me && s.Tag == tag).ToList(); }
}

/// <summary>A station with one port and a container on a grid of its own, and the radio of the base as far as the drone hears it:
/// the answers of TrafficControl to PaoloDock.ask, sent by the test.</summary>
public class Base
{
    readonly World _w;
    public readonly P Grid, Port, Store;
    public readonly Cargo Stock;
    public readonly long Id = 900001;       // the programmable block of the base
    public Vector3D Centre;
    public double Radius = 100;             // m, the sphere round the base in her answers

    public Base(World w, Vector3D centre)
    {
        _w = w;
        Centre = centre;
        Grid = w.NewGrid("Base", () => MatrixD.CreateTranslation(Centre), true);
        Grid.V["IsStatic"] = true;
        // The port looks along +X of the base, 100 m from her middle: on the sphere.
        Port = w.Add<IMyShipConnector>("Port", "CubeGrid", Grid.O, "Position", new Vector3I(40, 0, 0),
            "Orientation", new MyBlockOrientation(Base6Directions.Direction.Right, Base6Directions.Direction.Up), "BlockDefinition", World.Def("ShipConnector", "Connector"));
        Store = w.Add<IMyCargoContainer>("Base Cargo", "CubeGrid", Grid.O, "Position", new Vector3I(0, 0, 0));
        Stock = w.GiveCargo(Store, 100)[0];
    }

    public long PortId { get { return Port.Get<long>("EntityId"); } }

    /// <summary>Makes the base a solid box of 202 x 62 x 62 m, the face of the port in the middle of its +X side; the sphere of her answers is the one round it, as TrafficControl sends it.</summary>
    public void Solid()
    {
        foreach (int s in new[] { -1, 1 }) _w.Add<IMyCargoContainer>("Corner", "CubeGrid", Grid.O, "Position", new Vector3I(40, 12, 12) * s);
        Radius = ((IMyCubeGrid)Grid.O).WorldVolume.Radius;
    }

    /// <summary>The middle of the face of the port, Forward out of it.</summary>
    public MatrixD Face { get { var m = World.Matrix(Port); m.Translation += m.Forward * 1.25; return m; } }

    /// <summary>One answer to the drone, as on PaoloDock.port. port = false: the base has no free port (TrafficControl.NoPort).</summary>
    public void Answer(Drone to, bool go = true, bool works = true, bool port = true)
    {
        var data = port
            ? new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(Face, Vector3D.Zero, Vector3D.Zero, Centre, Radius,
                new MyTuple<bool, bool, long, long, long, Vector3D>(go, works, PortId, 0, Id, new Vector3D(0, -1, 0)))
            : new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(MatrixD.Identity, Vector3D.Zero, Vector3D.Zero, Vector3D.Zero, 0,
                new MyTuple<bool, bool, long, long, long, Vector3D>(false, false, 0, 0, Id, new Vector3D(1e9, -1e9, 0)));
        _w.Send(Id, to.Pb.Get<long>("EntityId"), ScriptingClass.Program.TestDockChannel + ".port", data);
    }
}
