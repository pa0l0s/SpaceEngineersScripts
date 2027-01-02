using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Dir = VRageMath.Base6Directions.Direction;

/// <summary>The ship of the blueprint "HydroFighterS_2" on the grid of a World: every functional block where blocks.txt has it (type, subtype, min, max, forward, up, kg).
/// The front of the cockpit is Forward of the grid; its only connector looks to the back. Called Drone because Radio.cs knows the ship by that name.
/// It starts free in space at the origin, at rest, batteries and tanks full, 5 magazines in every gun, nobody aboard, nothing seen.</summary>
public class Drone
{
    public const float Ion = 345600, Hydrogen = 1080000;
    public const double Face = 1.25;

    readonly World _w;
    public readonly P Pb, Rc, Pit, Con, Beacon, Def, Off, Move, Sensor, Engine, Jump, O2, Lcd;
    public readonly List<P> All = new List<P>(), Antennas = new List<P>(), Lasers = new List<P>(), Batteries = new List<P>(), Gyros = new List<P>(), IonThr = new List<P>(), H2Thr = new List<P>(),
        Lights = new List<P>(), Gatlings = new List<P>(), BigGuns = new List<P>(), Gens = new List<P>(), Reactors = new List<P>(), H2 = new List<P>(), Boxes = new List<P>(), Cams = new List<P>();
    /// <summary>What the terminal of the Defensive and of the Move block holds, by the name of the property.</summary>
    public readonly Dictionary<string, object> DefSet = new Dictionary<string, object> { { "FleeMode", 1L }, { "FleeDistance", 100f }, { "EvasiveManeuvers", false }, { "ActivateBehavior", false } },
        OffSet = new Dictionary<string, object> { { "ActivateBehavior", true } },
        MoveSet = new Dictionary<string, object> { { "ActivateBehavior", true } };
    public readonly P Search;
    public ScriptingClass.Program Prog;

    /// <summary>blocks5.txt: HydroFighterS_5, with an LCD, an interior turret and no hydrogen engine.</summary>
    public Drone(World w, string file = "blocks.txt")
    {
        _w = w;
        w.Grid.V["CustomName"] = "HydroFighterS";
        w.Grid.F["get_LinearVelocity"] = a => (Vector3)w.Vel;
        // Measured from the blueprint with the masses of Content/Data.
        w.Com = new Vector3D(0, -12.45, -6.55); w.Mass = w.BaseMass = 1134991; w.InertiaPerKg = 129;
        if (file == "blocks5.txt") { w.Com = new Vector3D(-0.01, -12.54, -6.19); w.Mass = w.BaseMass = 1211391; }
        foreach (string line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file)))
        {
            var f = line.Split(' ');
            if (f.Length < 11 || f[0] == "Passage") continue;
            string sub = f[1] == "-" ? "" : f[1];
            var n = f.Skip(2).Take(6).Select(int.Parse).ToArray();
            var at = new MyBlockOrientation((Dir)Enum.Parse(typeof(Dir), f[8]), (Dir)Enum.Parse(typeof(Dir), f[9]));
            P b = Make(f[0], sub);
            foreach (var kv in new Dictionary<string, object> { { "Position", (new Vector3I(n[0], n[1], n[2]) + new Vector3I(n[3], n[4], n[5])) / 2 }, { "Min", new Vector3I(n[0], n[1], n[2]) }, { "Max", new Vector3I(n[3], n[4], n[5]) }, { "Orientation", at }, { "Mass", float.Parse(f[10]) } }) b.V[kv.Key] = kv.Value;
            All.Add(b);
            switch (f[0])
            {
                case "MyProgrammableBlock": Pb = b; w.GiveScreens(b, 1, new Vector2(512, 512), new Vector2(512, 320)); break;
                case "RemoteControl": Rc = b; break;
                case "Cockpit": Pit = b; w.GiveScreens(b, 6, new Vector2(256, 256), new Vector2(256, 192)); break;
                case "ShipConnector": w.GiveCargo(b, 8); Con = b; break;
                case "Beacon": Beacon = b; b.V["Radius"] = 1000f; break;
                case "DefensiveCombatBlock": Def = b; break;
                case "OffensiveCombatBlock": Off = b; break;
                case "FlightMovementBlock": Move = b; break;
                case "SensorBlock": Sensor = b; break;
                case "TextPanel": Lcd = b; break;
                case "InteriorTurret": Load(b, "NATO_5p56x45mm"); break;
                case "HydrogenEngine": Engine = b; b.V["Enabled"] = false; break;
                case "JumpDrive": Jump = b; b.V["MaxStoredPower"] = 3f; b.V["CurrentStoredPower"] = 3f; break;
                case "RadioAntenna": Antennas.Add(b); b.V["Radius"] = 1234f; b.V["EnableBroadcasting"] = true; break;
                case "LaserAntenna": Lasers.Add(b); break;
                case "BatteryBlock": Batteries.Add(b); b.V["MaxStoredPower"] = 3f; b.V["CurrentStoredPower"] = 3f; break;
                case "Gyro": Gyros.Add(b); b.V["GyroPower"] = 0.5f; break;
                case "Thrust": bool h = sub.Contains("Hydrogen"); (h ? H2Thr : IonThr).Add(b); b.V["MaxThrust"] = h ? Hydrogen : Ion; break;
                case "InteriorLight": Lights.Add(b); b.V["Color"] = Color.White; b.V["BlinkIntervalSeconds"] = 0f; b.V["BlinkLength"] = 10f; break;
                case "LargeGatlingTurret": Gatlings.Add(b); Load(b, "NATO_25x184mm"); break;
                case "LargeMissileTurret": BigGuns.Add(b); Load(b, sub == "LargeCalibreTurret" ? "LargeCalibreAmmo" : "MediumCalibreAmmo"); break;
                case "OxygenGenerator": Gens.Add(b); w.GiveCargo(b, 10); break;
                case "Reactor": Reactors.Add(b); b.V["MaxOutput"] = 15f; w.GiveCargo(b, 1); break;
                case "OxygenTank": b.V["FilledRatio"] = 1.0; b.V["Capacity"] = sub == "LargeHydrogenTank" ? 15e6f : sub.Length > 0 ? 1e6f : 1e5f; if (sub.Contains("Hydrogen")) H2.Add(b); else O2 = b; break;
                case "CargoContainer": Boxes.Add(b); w.GiveCargo(b, 15); break;
                case "CameraBlock": Cams.Add(b); b.F["CanScan"] = a => true; break;
            }
        }
        Search = new P(typeof(IMySearchEnemyComponent));
        Search.V["TargetingLockOptions"] = MyGridTargetingRelationFiltering.Enemy | MyGridTargetingRelationFiltering.Neutral;
        Def.F["get_SearchEnemyComponent"] = a => Search.O;
        Def.V["FleeTrigger"] = FleeTrigger.Never;
        Terminal(Def, DefSet); Terminal(Move, MoveSet); Terminal(Off, OffSet);
        // The Move block flies when it is on, its behavior too, and the Defensive block has seen somebody.
        Def.F["get_IsFleeing"] = a => World.Working(Def) && Runs && Search.V.ContainsKey("FoundEnemyId") && Search.V["FoundEnemyId"] != null;
    }

    /// <summary>The Move block may fly the ship.</summary>
    public bool Runs { get { return World.Working(Move) && (bool)MoveSet["ActivateBehavior"]; } }

    static void Terminal(P b, Dictionary<string, object> set)
    {
        var all = new Dictionary<string, P>();
        foreach (var kv in set.ToList())
        {
            string id = kv.Key;
            var p = all[id] = new P(typeof(ITerminalProperty<>).MakeGenericType(kv.Value.GetType()));
            p.V["Id"] = id;
            p.F["GetValue"] = a => set[id];
            p.F["SetValue"] = a => { set[id] = a[1]; return null; };
        }
        b.F["GetProperty"] = a => all.ContainsKey((string)a[0]) && set.ContainsKey((string)a[0]) ? all[(string)a[0]].O : null;
    }

    P Make(string type, string sub)
    {
        P b;
        switch (type)
        {
            case "MyProgrammableBlock": b = _w.Add<IMyProgrammableBlock>("Programmable Block"); break;
            case "RemoteControl": b = _w.Add<IMyRemoteControl>("Remote Control"); break;
            case "Cockpit": b = _w.Add<IMyCockpit>("Control Seat"); break;
            case "ShipConnector": b = _w.Add<IMyShipConnector>("Connector"); break;
            case "Beacon": b = _w.Add<IMyBeacon>("Beacon"); break;
            case "DefensiveCombatBlock": b = _w.Add<IMyDefensiveCombatBlock>("AI Defensive (Combat)"); break;
            case "OffensiveCombatBlock": b = _w.Add<IMyOffensiveCombatBlock>("AI Offensive (Combat)"); break;
            case "FlightMovementBlock": b = _w.Add<IMyFlightMovementBlock>("AI Flight (Move)"); break;
            case "TextPanel": b = _w.Add<IMyTextPanel>("LCD Panel"); break;
            case "InteriorTurret": b = _w.Add<IMyLargeInteriorTurret>("Interior Turret"); break;
            case "SensorBlock": b = _w.Add<IMySensorBlock>("Sensor"); break;
            case "HydrogenEngine": b = _w.Add<IMyPowerProducer>("Hydrogen Engine"); break;
            case "JumpDrive": b = _w.Add<IMyJumpDrive>("Jump Drive"); break;
            case "RadioAntenna": b = _w.Add<IMyRadioAntenna>("Compact Antenna"); break;
            case "LaserAntenna": b = _w.Add<IMyLaserAntenna>("Laser Antenna"); break;
            case "BatteryBlock": b = _w.Add<IMyBatteryBlock>("Battery"); break;
            case "Gyro": b = _w.Add<IMyGyro>("Gyroscope"); break;
            case "Thrust": b = _w.Add<IMyThrust>("Small Thruster"); break;
            case "InteriorLight": b = _w.Add<IMyInteriorLight>("Interior Light"); break;
            case "LargeGatlingTurret": b = _w.Add<IMyLargeGatlingTurret>("Gatling Turret"); break;
            case "LargeMissileTurret": b = _w.Add<IMyLargeMissileTurret>("Turret"); b.V["MaxRange"] = 1400f; break;
            case "OxygenGenerator": b = _w.Add<IMyGasGenerator>("O2/H2 Generator"); break;
            case "Reactor": b = _w.Add<IMyReactor>("Small Reactor"); break;
            case "OxygenTank": b = _w.Add<IMyGasTank>("Tank"); break;
            case "CargoContainer": b = _w.Add<IMyCargoContainer>("Small Cargo Container"); break;
            case "CameraBlock": b = _w.Add<IMyCameraBlock>("Camera"); break;
            default: b = _w.Add<IMyDoor>(type); break;      // doors, survival kit: nothing the script has a use for
        }
        b.V["BlockDefinition"] = World.Def(type, sub);
        return b;
    }

    void Load(P gun, string ammo)
    {
        var c = _w.GiveCargo(gun, 1)[0];
        c.Accepts.Add(new MyItemType("MyObjectBuilder_AmmoMagazine", ammo));
        c.Add(c.Accepts[0], 5);
    }

    /// <summary>The middle of the face of the rear connector.</summary>
    public Vector3D Tip { get { var c = World.Matrix(Con); return c.Translation + c.Forward * Face; } }

    /// <summary>Recompile: a new Program in the programmable block, with this Storage.</summary>
    public ScriptingClass.Program Boot(string storage = "") { return Prog = _w.Boot(Pb, storage); }

    public string State { get { return Prog.TestState; } }
    public T F<T>(string field) { return World.Fld<T>(Prog, field); }
    public void Set(string field, object v) { World.Set(Prog, field, v); }
    public string Storage { get { return World.StorageOf(Prog); } }
    public string Panel { get { return F<string>("_panel"); } }
    public string Name(P b) { return b.Get<string>("CustomName"); }
    public void Charge(double part) { foreach (var b in Batteries) b.V["CurrentStoredPower"] = (float)(3 * part); }
    public void Fill(double h2, double o2 = 1) { foreach (var t in H2) t.V["FilledRatio"] = h2; O2.V["FilledRatio"] = o2; }
    /// <summary>What the AI Defensive block has found; null = nobody.</summary>
    public void Enemy(long? id) { Search.V["FoundEnemyId"] = id.HasValue ? (object)id.Value : null; }
    public void Sit(bool on = true) { Pit.V["IsUnderControl"] = on; }
    /// <summary>What the sensor sees: people at these places.</summary>
    public void People(MyRelationsBetweenPlayerAndBlock who, params Vector3D[] at) { Sensor.V["Seen"] = at.Select(x => World.Seen(x, who)).ToList(); }
    /// <summary>An enemy ship that a turret aims at.</summary>
    public void Target(Vector3D at, long id = 4242)
    {
        Gatlings[0].F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(id, "Zly", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, MyRelationsBetweenPlayerAndBlock.Enemies, new BoundingBoxD(at - 5, at + 5), 0);
    }
    public void NoTarget() { Gatlings[0].F.Remove("GetTargetedEntity"); }

    /// <summary>Puts the ship into a port and locks the rear connector there.</summary>
    public void SitIn(P port)
    {
        MatrixD pm = World.Matrix(port);
        _w.W = MatrixD.CreateWorld(Vector3D.Zero, pm.Forward, pm.Up);
        _w.Vel = _w.Omega = Vector3D.Zero;
        Vector3D face = pm.Translation + pm.Forward * 1.25, mine = Tip;
        _w.Pos = face - mine;
        World.Lock(Con, port);
    }

    public void Run(double sec, Action<int> each = null)
    {
        for (int i = 0, n = (int)Math.Round(sec / World.Dt); i < n; i++) { if (each != null) each(i); _w.Tick(); }
    }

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
