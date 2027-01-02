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

/// <summary>The ship of the blueprint "RailgunDroneP_4" on the grid of a World: every functional block where blocks.txt has it (type, subtype, min, max, forward, up, kg).
/// The front of the cockpit is Forward of the grid; its only connector looks to the back. Called Drone because Radio.cs knows the ship by that name.
/// It starts free in space at the origin, at rest, batteries and tanks full, 7 magazines in every gun, nobody aboard, nothing seen; the AI blocks as the blueprint has them: Defensive at work.</summary>
public class Drone
{
    public const float Ion = 345600, Hydrogen = 1080000;
    public const double Face = 1.25;

    readonly World _w;
    public readonly P Pb, Rc, Pit, Con, Beacon, Def, Off, Move, Lcd, Antenna, Ring = new P(typeof(IMyOffensiveCombatCircleOrbit)), Stay = new P(typeof(IMyOffensiveCombatStayAtRange));
    public readonly List<P> All = new List<P>(), Antennas = new List<P>(), Lasers = new List<P>(), Batteries = new List<P>(), Gyros = new List<P>(), Thrusters = new List<P>(), Rails = new List<P>(), Gatlings = new List<P>(),
        Reactors = new List<P>(), H2 = new List<P>(), Boxes = new List<P>(), Cams = new List<P>();
    /// <summary>What the terminal of the AI blocks holds, by the name of the property.</summary>
    public readonly Dictionary<string, object> DefSet = new Dictionary<string, object> { { "ActivateBehavior", true } },
        OffSet = new Dictionary<string, object> { { "ActivateBehavior", false }, { "OffensiveCombatCircleOrbit_FacingMode", 1L } },
        MoveSet = new Dictionary<string, object> { { "ActivateBehavior", false } };
    public ScriptingClass.Program Prog;

    /// <summary>antenna: the blueprint has none; true puts one on top, as the user is to do.</summary>
    public Drone(World w, bool antenna = true)
    {
        _w = w;
        w.Grid.V["CustomName"] = "RailgunDroneP";
        // Measured from the blueprint with the masses of Content/Data.
        w.Com = new Vector3D(0, -7.55, 2.98); w.Mass = w.BaseMass = 358000;
        foreach (string line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "blocks.txt")).Concat(antenna ? new[] { "RadioAntenna LargeBlockCompactRadioAntennaReskin 0 -1 3 0 -1 3 Forward Up 200" } : new string[0]))
        {
            var f = line.Split(' ');
            if (f.Length < 11) continue;
            string sub = f[1] == "-" ? "" : f[1];
            var n = f.Skip(2).Take(6).Select(int.Parse).ToArray();
            P b = Make(f[0], sub);
            b.V["BlockDefinition"] = World.Def(f[0], sub);
            Vector3I min = new Vector3I(n[0], n[1], n[2]), max = new Vector3I(n[3], n[4], n[5]);
            b.V["Position"] = (min + max) / 2; b.V["Min"] = min; b.V["Max"] = max; b.V["Mass"] = float.Parse(f[10]);
            b.V["Orientation"] = new MyBlockOrientation((Dir)Enum.Parse(typeof(Dir), f[8]), (Dir)Enum.Parse(typeof(Dir), f[9]));
            All.Add(b);
            switch (f[0])
            {
                case "MyProgrammableBlock": Pb = b; w.GiveScreens(b, 1, new Vector2(512, 512), new Vector2(512, 320)); break;
                case "RemoteControl": Rc = b; break;
                case "Cockpit": Pit = b; w.GiveScreens(b, 6, new Vector2(256, 256), new Vector2(256, 192)); break;
                case "ShipConnector": w.GiveCargo(b, 8); Con = b; break;
                case "Beacon": Beacon = b; b.V["Radius"] = 20000f; break;
                case "DefensiveCombatBlock": Def = b; b.V["FleeTrigger"] = FleeTrigger.Always; break;
                case "OffensiveCombatBlock": Off = b; b.V["UpdateTargetInterval"] = 30; break;
                case "FlightMovementBlock": Move = b; b.V["SpeedLimit"] = 100f; break;
                case "TextPanel": Lcd = b; break;
                case "RadioAntenna": Antenna = b; Antennas.Add(b); b.V["Radius"] = 1234f; b.V["EnableBroadcasting"] = true; break;
                case "BatteryBlock": Batteries.Add(b); b.V["MaxStoredPower"] = 3f; b.V["CurrentStoredPower"] = 3f; break;
                case "Gyro": Gyros.Add(b); b.V["GyroPower"] = 0.5f; break;
                case "Thrust": Thrusters.Add(b); b.V["MaxThrust"] = Hydrogen; break;
                case "LargeGatlingTurret": Gatlings.Add(b); Load(b, "NATO_25x184mm"); break;
                case "InteriorTurret": Load(b, "AutomaticRifle"); break;
                case "SmallMissileLauncherReload": Rails.Add(b); Load(b, "LargeRailgunAmmo"); break;
                case "Reactor": Reactors.Add(b); b.V["MaxOutput"] = 15f; w.GiveCargo(b, 1); break;
                case "OxygenTank": H2.Add(b); b.V["FilledRatio"] = 1.0; b.V["Capacity"] = 1e6f; break;
                case "CargoContainer": Boxes.Add(b); w.GiveCargo(b, 15); break;
                case "CameraBlock": Cams.Add(b); b.F["CanScan"] = a => a[0] is Vector3D && Vector3D.Dot(Vector3D.Normalize((Vector3D)a[0] - World.Matrix(b).Translation), World.Matrix(b).Forward) > 0.71; b.F["Raycast"] = a => default(MyDetectedEntityInfo); break;
            }
        }
        Terminal(Def, DefSet); Terminal(Move, MoveSet); Terminal(Off, OffSet);
        // The game runs one combat block at a time.
        After(OffSet, DefSet); After(DefSet, OffSet);
        Off.F["GetAttackPatternIds"] = a => { ((List<long>)a[0]).AddRange(new[] { 1L, 2L }); return a[0]; };
        Off.V["SelectedAttackPattern"] = 1L;
        Off.F["TryGetSelectedAttackPattern"] = a =>
        {
            long id = a.Length == 2 ? (long)a[0] : Off.Get<long>("SelectedAttackPattern");
            a[a.Length - 1] = (id == 2 ? Ring : Stay).O;
            return true;
        };
    }

    readonly Dictionary<Dictionary<string, object>, Dictionary<string, object>> _rival = new Dictionary<Dictionary<string, object>, Dictionary<string, object>>();
    void After(Dictionary<string, object> a, Dictionary<string, object> b) { _rival[a] = b; }

    void Terminal(P b, Dictionary<string, object> set)
    {
        var all = new Dictionary<string, P>();
        foreach (var kv in set.ToList())
        {
            string id = kv.Key;
            var p = all[id] = new P(typeof(ITerminalProperty<>).MakeGenericType(kv.Value.GetType()));
            p.V["Id"] = id; p.V["TypeName"] = kv.Value is long ? "Int64" : "Boolean";
            p.F["GetValue"] = a => set[id];
            p.F["SetValue"] = a =>
            {
                set[id] = a[1];
                Dictionary<string, object> other;
                if (id == "ActivateBehavior" && (bool)a[1] && _rival.TryGetValue(set, out other)) other[id] = false;
                return null;
            };
        }
        b.F["GetProperty"] = a => all.ContainsKey((string)a[0]) ? all[(string)a[0]].O : null;
    }

    P Make(string type, string sub)
    {
        switch (type)
        {
            case "MyProgrammableBlock": return _w.Add<IMyProgrammableBlock>("Programmable Block");
            case "RemoteControl": return _w.Add<IMyRemoteControl>("Remote Control");
            case "Cockpit": return _w.Add<IMyCockpit>("Fighter Cockpit");
            case "ShipConnector": return _w.Add<IMyShipConnector>("Connector");
            case "Beacon": return _w.Add<IMyBeacon>("Beacon");
            case "DefensiveCombatBlock": return _w.Add<IMyDefensiveCombatBlock>("AI Defensive (Combat)");
            case "OffensiveCombatBlock": return _w.Add<IMyOffensiveCombatBlock>("AI Offensive (Combat)");
            case "FlightMovementBlock": return _w.Add<IMyFlightMovementBlock>("AI Flight (Move)");
            case "TextPanel": return _w.Add<IMyTextPanel>("LCD Panel");
            case "RadioAntenna": return _w.Add<IMyRadioAntenna>("Compact Antenna");
            case "BatteryBlock": return _w.Add<IMyBatteryBlock>("Battery " + (Batteries.Count + 1));
            case "Gyro": return _w.Add<IMyGyro>("Gyroscope " + (Gyros.Count + 1));
            case "Thrust": return _w.Add<IMyThrust>("Small Hydrogen Thruster " + (Thrusters.Count + 1));
            case "LargeGatlingTurret": return _w.Add<IMyLargeGatlingTurret>("Gatling Turret");
            case "InteriorTurret": return _w.Add<IMyLargeInteriorTurret>("Interior Turret");
            case "SmallMissileLauncherReload": return _w.Add<IMySmallMissileLauncherReload>("Railgun");
            case "Reactor": return _w.Add<IMyReactor>("Small Reactor " + (Reactors.Count + 1));
            case "OxygenTank": return _w.Add<IMyGasTank>("Small Hydrogen Tank");
            case "CargoContainer": return _w.Add<IMyCargoContainer>("Small Cargo Container " + (Boxes.Count + 1));
            case "CameraBlock": return _w.Add<IMyCameraBlock>("Camera");
            default: return _w.Add<IMyDoor>(type);      // the survival kit: nothing the script has a use for
        }
    }

    void Load(P gun, string ammo)
    {
        var c = _w.GiveCargo(gun, 1)[0];
        c.Accepts.Add(new MyItemType("MyObjectBuilder_AmmoMagazine", ammo));
        c.Add(c.Accepts[0], 7);
    }

    public static bool On(Dictionary<string, object> set) { return (bool)set["ActivateBehavior"]; }
    /// <summary>The AI Flight block flies the ship.</summary>
    public bool Flies { get { return World.Working(Move) && On(MoveSet); } }
    /// <summary>The AI Offensive block watches.</summary>
    public bool Watches { get { return World.Working(Off) && On(OffSet); } }

    /// <summary>The middle of the face of the rear connector.</summary>
    public Vector3D Tip { get { var c = World.Matrix(Con); return c.Translation + c.Forward * Face; } }

    /// <summary>Recompile: a new Program in the programmable block, with this Storage.</summary>
    public ScriptingClass.Program Boot(string storage = "") { return Prog = _w.Boot(Pb, storage); }

    public string State { get { return Prog.TestState; } }
    public T F<T>(string field) { return World.Fld<T>(Prog, field); }
    public string Storage { get { return World.StorageOf(Prog); } }
    public string Panel { get { return F<string>("_panel"); } }
    public string Name(P b) { return b.Get<string>("CustomName"); }
    public string Data(P b) { return b.Get<string>("CustomData") ?? ""; }
    public void Charge(double part) { foreach (var b in Batteries) b.V["CurrentStoredPower"] = (float)(3 * part); }
    public void Fill(double h2) { foreach (var t in H2) t.V["FilledRatio"] = h2; }
    /// <summary>What the AI Offensive block has found; null = nobody.</summary>
    public void Enemy(long? id) { _w.Search(Off).V["FoundEnemyId"] = id.HasValue ? (object)id.Value : null; }
    public void Sit(bool on = true) { Pit.V["IsUnderControl"] = on; }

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

    /// <summary>MW a railgun takes now: more than 1 = it charges. The API tells it only through the real component of the game.</summary>
    public void Power(P gun, Func<float> mw)
    {
        var kind = new MyDefinitionId(typeof(VRage.Game.ObjectBuilders.Definitions.MyObjectBuilder_GasProperties), "Electricity");
        var sink = new Sandbox.Game.EntityComponents.MyResourceSinkComponent();
        sink.Init(VRage.Utils.MyStringHash.NullOrEmpty, new VRage.Game.Components.MyResourceSinkInfo { ResourceTypeId = kind, MaxRequiredInput = 500, RequiredInputFunc = mw }, null);
        var all = new VRage.Game.Components.MyEntityComponentContainer((VRage.ModAPI.IMyEntity)null); all.Add(typeof(Sandbox.Game.EntityComponents.MyResourceSinkComponent), sink);
        gun.F["get_Components"] = a => { sink.SetInputFromDistributor(kind, mw(), true); return all; };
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
    public bool Mute;
    public void Answer(Drone to, bool go = true, bool works = true, bool port = true, bool turned = false)
    {
        if (Mute) return;
        var face = Face; if (turned) { var at = face.Translation; face = MatrixD.CreateWorld(at, face.Backward, face.Up); }
        var data = port
            ? new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(face, Vector3D.Zero, Vector3D.Zero, Centre, Radius,
                new MyTuple<bool, bool, long, long, long, Vector3D>(go, works, PortId, 0, Id, new Vector3D(0, -1, 0)))
            : new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(MatrixD.Identity, Vector3D.Zero, Vector3D.Zero, Vector3D.Zero, 0,
                new MyTuple<bool, bool, long, long, long, Vector3D>(false, false, 0, 0, Id, new Vector3D(1e9, -1e9, 0)));
        _w.Send(Id, to.Pb.Get<long>("EntityId"), ScriptingClass.Program.TestDockChannel + ".port", data);
    }
}
