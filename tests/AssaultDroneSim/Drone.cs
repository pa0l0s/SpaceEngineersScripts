using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

/// <summary>A small drone on the grid of a World, with the kinds of blocks that src/AssaultDrone looks for: not the blueprint, one or two of each.
/// It starts free in space at the origin, at rest, battery full, 5 magazines in the gun, nothing seen.</summary>
public class Drone
{
    public const float AmmoM3 = 0.03f;      // one MediumCalibreAmmo, as World tells the game's definitions
    public const float GunM3 = 0.3f;        // room for 10 of them
    public const float Thrust = 30000;      // N each way: 6 m/s2 at the 5 t of World.Mass

    readonly World _w;
    public readonly P Pb, Rc, Con, Gyro, Battery, Antenna, Beacon, Warhead, Gun, Off, Move, Sensor, IgnoredLight;
    public readonly List<P> Lights = new List<P>(), Thrusters = new List<P>();
    public readonly Cargo Magazine;
    public ScriptingClass.Program Prog;

    public Drone(World w)
    {
        _w = w;
        Pb = w.Add<IMyProgrammableBlock>("Programmable Block");
        w.GiveScreens(Pb, 1, new Vector2(512, 512), new Vector2(512, 320));
        Rc = w.Add<IMyRemoteControl>("Remote Control");
        // The connector looks back: the drone backs into its port.
        Con = w.Add<IMyShipConnector>("Connector", "Orientation", new MyBlockOrientation(Base6Directions.Direction.Backward, Base6Directions.Direction.Up),
            "BlockDefinition", World.Def("ShipConnector", "SmallBlockInsetConnector"));
        Gyro = w.Add<IMyGyro>("Gyroscope", "GyroPower", 1f);
        Battery = w.Add<IMyBatteryBlock>("Battery", "MaxStoredPower", 1f, "CurrentStoredPower", 1f);
        Antenna = w.Add<IMyRadioAntenna>("Antenna", "Radius", 1234f, "EnableBroadcasting", true);
        Beacon = w.Add<IMyBeacon>("Beacon", "Radius", 1000f);
        Warhead = w.Add<IMyWarhead>("Warhead");
        Gun = w.Add<IMySmallMissileLauncher>("Assault Cannon");
        Off = w.Add<IMyOffensiveCombatBlock>("AI Offensive");
        Move = w.Add<IMyFlightMovementBlock>("AI Flight");
        Sensor = w.Add<IMySensorBlock>("Sensor");
        for (int i = 0; i < 2; i++) Lights.Add(w.Add<IMyInteriorLight>("Interior Light " + (i + 1), "Color", Color.White, "BlinkIntervalSeconds", 0f, "BlinkLength", 10f));
        IgnoredLight = w.Add<IMyInteriorLight>("Cabin Light Ignore", "Color", Color.White, "BlinkIntervalSeconds", 0f, "BlinkLength", 10f);
        // One thruster for each way. It pushes the ship to its own Backward.
        foreach (var d in Base6Directions.EnumDirections)
        {
            var flame = Base6Directions.GetFlippedDirection(d);
            Thrusters.Add(w.Add<IMyThrust>("Ion Thruster " + d, "MaxThrust", Thrust,
                "Orientation", new MyBlockOrientation(flame, Base6Directions.GetPerpendicular(flame)), "BlockDefinition", World.Def("Thrust", "SmallBlockSmallThrust")));
        }
        Magazine = w.GiveCargo(Gun, GunM3)[0];
        Magazine.Accepts.Add(Ammo);
        Magazine.Inv.F["get_CurrentVolume"] = a => (MyFixedPoint)(Magazine.Amount(Ammo.SubtypeId) * AmmoM3);
        Magazine.Add(Ammo, 5);
    }

    // Not a static field: MyItemType needs the registry that the first World fills.
    public static MyItemType Ammo { get { return new MyItemType("MyObjectBuilder_AmmoMagazine", "MediumCalibreAmmo"); } }

    /// <summary>Recompile: a new Program in the programmable block, with this Storage.</summary>
    public ScriptingClass.Program Boot(string storage = "") { return Prog = _w.Boot(Pb, storage); }

    public string State { get { return Prog.TestState; } }
    public T F<T>(string field) { return World.Fld<T>(Prog, field); }
    public void Set(string field, object v) { World.Set(Prog, field, v); }
    public string Storage { get { return World.StorageOf(Prog); } }
    public string Panel { get { return F<string>("_panel"); } }

    /// <summary>Battery level 0..1; the script reads it once a second.</summary>
    public void Charge(double part) { Battery.V["CurrentStoredPower"] = (float)part; }

    /// <summary>What the AI Offensive block has found: the id of an enemy, null = nobody.</summary>
    public void Enemy(long? id) { _w.Search(Off).V["FoundEnemyId"] = id.HasValue ? (object)id.Value : null; }

    /// <summary>A small grid that the sensor sees; id below that of the drone's grid: one that the drone gives way to less.</summary>
    public void See(long id, Vector3D at, Vector3D velocity)
    {
        ((List<MyDetectedEntityInfo>)Sensor.V["Seen"]).Add(new MyDetectedEntityInfo(id, "ship " + id, MyDetectedEntityType.SmallGrid, null, MatrixD.CreateTranslation(at),
            (Vector3)velocity, MyRelationsBetweenPlayerAndBlock.Owner, new BoundingBoxD(at - 2, at + 2), 0));
    }

    public long GridId { get { return _w.Grid.Get<long>("EntityId"); } }

    /// <summary>Puts the drone into a port and locks it there: its connector against the face of the port.</summary>
    public void SitIn(P port)
    {
        MatrixD pm = World.Matrix(port);
        // The connector looks along Backward of the grid: Forward of the grid out of the port.
        _w.W = MatrixD.CreateWorld(Vector3D.Zero, pm.Forward, pm.Up);
        _w.Vel = _w.Omega = Vector3D.Zero;
        Vector3D face = pm.Translation + pm.Forward * 1.25, mine = World.Matrix(Con).Translation - pm.Forward * 0.25;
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

/// <summary>A station with one port, a container and an assembler on a grid of its own, and the radio of the base as far as the drone hears it:
/// the answers of TrafficControl to PaoloDock.ask, sent by the test.</summary>
public class Base
{
    readonly World _w;
    public readonly P Grid, Port, Store, Assembler;
    public readonly Cargo Stock;
    public long Id = 900001;       // the programmable block of the base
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
            "Orientation", new MyBlockOrientation(Base6Directions.Direction.Right, Base6Directions.Direction.Up), "BlockDefinition", World.Def("ShipConnector", "ConnectorSmall"));
        Store = w.Add<IMyCargoContainer>("Base Cargo", "CubeGrid", Grid.O, "Position", new Vector3I(0, 0, 0));
        Stock = w.GiveCargo(Store, 100)[0];
        Assembler = w.Add<IMyAssembler>("Base Assembler", "CubeGrid", Grid.O, "Position", new Vector3I(1, 0, 0));
    }

    public long PortId { get { return Port.Get<long>("EntityId"); } }

    /// <summary>The middle of the face of the port, Forward out of it.</summary>
    public MatrixD Face { get { var m = World.Matrix(Port); m.Translation += m.Forward * 1.25; return m; } }

    /// <summary>One answer to the drone, as on PaoloDock.port. port = false: the base has no free port (TrafficControl.NoPort).</summary>
    public void Answer(Drone to, bool go = true, bool works = true, bool port = true, string channel = null)
    {
        var data = port
            ? new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(Face, Vector3D.Zero, Vector3D.Zero, Centre, Radius,
                new MyTuple<bool, bool, long, long, long, Vector3D>(go, works, PortId, 0, Id, new Vector3D(0, -1, 0)))
            : new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(MatrixD.Identity, Vector3D.Zero, Vector3D.Zero, Vector3D.Zero, 0,
                new MyTuple<bool, bool, long, long, long, Vector3D>(false, false, 0, 0, Id, new Vector3D(1e9, -1e9, 0)));
        _w.Send(Id, to.Pb.Get<long>("EntityId"), (channel ?? ScriptingClass.Program.TestDockChannel) + ".port", data);
    }
}
