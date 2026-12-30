using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Serialization;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRage.ObjectBuilders;
using VRageMath;

/// <summary>One message that the script sent. To = 0: a broadcast. Reached: a unicast got through.</summary>
public class Sent
{
    public long To;
    public string Tag;
    public object Data;
    public TransmissionDistance Distance;
    public double Time;
    public bool Reached;
    /// <summary>The ships that got it: for a broadcast those in the range of the antenna of the base.</summary>
    public readonly List<Ship> Heard = new List<Ship>();
}

/// <summary>A grid with blocks in cells: the base, or the hull of a ship. Its blocks are one construct.</summary>
public class Hull
{
    public readonly World World;
    public readonly P Grid;
    public readonly List<P> Blocks = new List<P>();
    /// <summary>Cells filled with armour: no terminal block, but something stands there.</summary>
    public readonly HashSet<Vector3I> Armour = new HashSet<Vector3I>();
    public MatrixD M = MatrixD.Identity;
    public Vector3D Vel, Omega;                         // m/s and rad/s, world axes
    public readonly double Cell;                        // m
    /// <summary>The hull this one hangs on by a rotor, piston or hinge, or itself: the same construct.</summary>
    public readonly Hull Root;
    public readonly List<Hull> Parts = new List<Hull>();
    int _auto;

    internal Hull(World w, string name, Vector3D at, bool large, Hull root = null)
    {
        World = w; Cell = large ? 2.5 : 0.5; Root = root ?? this;
        M.Translation = at;
        var g = Grid = new P(typeof(IMyCubeGrid));
        g.V["EntityId"] = w.NextId();
        g.V["CustomName"] = name;
        g.V["GridSizeEnum"] = large ? MyCubeSize.Large : MyCubeSize.Small;
        g.V["GridSize"] = (float)Cell;
        g.V["IsStatic"] = false;
        g.V["Construct"] = Root;
        g.F["get_WorldMatrix"] = a => M;
        g.F["GetPosition"] = a => M.Translation;
        g.F["get_LinearVelocity"] = a => (Vector3)Vel;
        g.F["GridIntegerToWorld"] = a => Vector3D.Transform((Vector3D)(Vector3I)a[0] * Cell, M);
        g.F["IsSameConstructAs"] = a => a[0] != null && ReferenceEquals(P.Of(a[0]).V["Construct"], Root);
        g.F["get_Min"] = a => Cells().Aggregate(Vector3I.Zero, Vector3I.Min);
        g.F["get_Max"] = a => Cells().Aggregate(Vector3I.Zero, Vector3I.Max);
        g.F["get_WorldAABB"] = a => Box().TransformSlow(M);
        g.F["get_WorldVolume"] = a => { var b = Box(); return new BoundingSphereD(Vector3D.Transform(b.Center, M), b.HalfExtents.Length()); };
        g.F["CubeExists"] = a => Armour.Contains((Vector3I)a[0]) || At((Vector3I)a[0]) != null;
        g.F["GetCubeBlock"] = a => { var b = At((Vector3I)a[0]); return b == null ? null : World.Slim(b).O; };
    }

    public Vector3D Pos { get { return M.Translation; } set { M.Translation = value; } }

    IEnumerable<P> Alive() { return Blocks.Where(b => !b.Get<bool>("Closed")); }
    IEnumerable<Vector3I> Cells() { return Alive().SelectMany(b => new[] { World.Min(b), World.Max(b) }).Concat(Armour); }
    P At(Vector3I c) { return Alive().FirstOrDefault(b => Vector3I.Max(c, World.Min(b)) == c && Vector3I.Min(c, World.Max(b)) == c); }
    BoundingBoxD Box() { var o = (IMyCubeGrid)Grid.O; return new BoundingBoxD(((Vector3D)o.Min - 0.5) * Cell, ((Vector3D)o.Max + 0.5) * Cell); }

    /// <summary>A block of type T, whole, working and switched on. kv: name of the property, value, name, value...
    /// "Position" is its cell (one of a row out of the way when not given), "Orientation" how it stands.</summary>
    public P Add<T>(string name, params object[] kv) where T : IMyTerminalBlock
    {
        var p = new P(typeof(T));
        p.V["CustomName"] = name;
        p.V["CustomData"] = "";
        p.V["EntityId"] = World.NextId();
        p.V["OwnerId"] = 1L;
        p.V["CubeGrid"] = Grid.O;
        p.V["Position"] = new Vector3I(_auto % 5 - 2, 3, _auto / 5); _auto++;
        p.V["Orientation"] = new MyBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
        p.V["BlockDefinition"] = World.Def(Kind(typeof(T)), "");
        p.V["IsFunctional"] = true;
        p.V["IsWorking"] = true;        // what is left when the block is whole and switched on: false = no power
        p.V["Enabled"] = true;
        for (int i = 0; i < kv.Length; i += 2) p.V[(string)kv[i]] = kv[i + 1];
        p.F["get_Min"] = a => World.Min(p);
        p.F["get_Max"] = a => World.Max(p);
        p.F["get_IsWorking"] = a => World.Working(p);
        p.F["get_WorldMatrix"] = a => Matrix(p);
        p.F["GetPosition"] = a => Matrix(p).Translation;
        p.F["IsSameConstructAs"] = a => a[0] != null && ReferenceEquals(P.Of(P.Of(a[0]).V["CubeGrid"]).V["Construct"], Root);
        if (typeof(IMyShipController).IsAssignableFrom(typeof(T)))
        {
            p.F["GetShipVelocities"] = a => new MyShipVelocities(Vel, Omega);
            p.F["GetShipSpeed"] = a => Vel.Length();
            p.F["get_CenterOfMass"] = a => M.Translation;
        }
        if (typeof(IMyTextSurface).IsAssignableFrom(typeof(T))) World.Surface(p);
        Blocks.Add(p);
        return p;
    }

    static string Kind(Type t)
    {
        return t == typeof(IMyShipConnector) ? "ShipConnector" : t == typeof(IMyRadioAntenna) ? "RadioAntenna" : t == typeof(IMyLaserAntenna) ? "LaserAntenna"
            : t == typeof(IMyTextPanel) ? "TextPanel" : t == typeof(IMyProgrammableBlock) ? "MyProgrammableBlock" : t == typeof(IMyBatteryBlock) ? "BatteryBlock"
            : t == typeof(IMyGyro) ? "Gyro" : t == typeof(IMyThrust) ? "Thrust" : t == typeof(IMyProjector) ? "Projector" : t == typeof(IMyMotorStator) ? "MotorStator" : "Cockpit";
    }

    /// <summary>World matrix of a block; its place is the middle of the cells it fills.</summary>
    public MatrixD Matrix(P b)
    {
        var o = b.Get<MyBlockOrientation>("Orientation");
        return MatrixD.CreateWorld((Vector3D)(World.Min(b) + World.Max(b)) * (Cell / 2), Base6Directions.GetVector(o.Forward), Base6Directions.GetVector(o.Up)) * M;
    }

    /// <summary>A grid on a rotor of this one: another grid of the same construct. at: its place in the axes of this hull, m.</summary>
    public Hull Part(string name, Vector3D at)
    {
        var part = new Hull(World, name, Vector3D.Transform(at, M), true, Root);
        Root.Parts.Add(part);
        Add<IMyMotorStator>("Rotor " + name, "TopGrid", part.Grid.O);
        return part;
    }

    /// <summary>All blocks of the construct that still stand.</summary>
    public IEnumerable<P> All() { return new[] { Root }.Concat(Root.Parts).SelectMany(h => h.Blocks).Where(b => !b.Get<bool>("Closed")); }

    /// <summary>A connector in a cell, its face looks that way.</summary>
    public P Connector(string name, Vector3I cell, Base6Directions.Direction face, string subtype = "Connector")
    {
        return Add<IMyShipConnector>(name, "Position", cell, "Orientation", new MyBlockOrientation(face, Base6Directions.GetPerpendicular(face)), "BlockDefinition", World.Def("ShipConnector", subtype));
    }
}

/// <summary>What a ship got from the base on its port channel, in words.</summary>
public class Answer
{
    public MatrixD Face;
    public Vector3D Vel, Omega, Ball, Blocked;
    public double BallR, Time;
    public bool Go, Works;
    public long Port, Other, Base;
    public string Tag;
}

/// <summary>A ship or a welder drone that talks to the base by radio: no script runs in it, the test says what it asks.
/// It asks like src/Modules/DockRadio.cs: every second, with the base and the port from the last answer.</summary>
public class Ship
{
    public readonly World World;
    public readonly Hull Hull;
    public readonly P Con;
    /// <summary>Its programmable block: the sender of its messages.</summary>
    public readonly long Pb;
    public readonly bool Drone;
    /// <summary>m, the range of its antenna; 0 = it has none that works: nothing passes either way.</summary>
    public double Radio = 5000;
    /// <summary>false: a ship of another player, the terminal of the base does not show its blocks while it is docked.</summary>
    public bool Shared = true;
    /// <summary>The flags it asks with every second; -1 = it is silent.</summary>
    public int Flags = -1;
    public double Half = 2, Len = 6;
    /// <summary>Base and port it names; taken from every answer unless Fixed.</summary>
    public long Home, Port;
    public bool Fixed;
    public readonly List<Answer> Got = new List<Answer>();
    /// <summary>Everything the script sent to its programmable block; Got has only the answers a ship script would take.</summary>
    public readonly List<Sent> Inbox = new List<Sent>();
    internal double AskT = -1e9;

    internal Ship(World w, string name, Vector3D at, bool drone)
    {
        World = w; Drone = drone;
        Hull = new Hull(w, name, at, true);
        Con = Hull.Connector("Connector " + name, Vector3I.Zero, Base6Directions.Direction.Forward);
        Pb = w.NextId();
    }

    public long ConId { get { return Con.Get<long>("EntityId"); } }
    /// <summary>The broadcasts of the base that reached it.</summary>
    public readonly List<Sent> Heard = new List<Sent>();
    public Answer Last { get { return Got.Count > 0 ? Got[Got.Count - 1] : null; } }
    /// <summary>It may enter the lane or undock, as DockGo of src/Modules/DockRadio.cs has it: the last answer is not older than 3 s,
    /// names a port that works, gives the consent and no blocked stretch of the lane.</summary>
    public bool MayGo { get { return Last != null && Last.Port != 0 && World.Time - Last.Time < 3 && Last.Go && Last.Works && Last.Blocked.Y < 0; } }
    public bool Docked { get { return Con.Get<MyShipConnectorStatus>("Status") == MyShipConnectorStatus.Connected; } }

    /// <summary>One question now, as the script of a ship sends it.</summary>
    public void Ask(int flags)
    {
        AskT = World.Time;
        long known = Docked && !Fixed ? P.Of(Con.V["OtherConnector"]).Get<long>("EntityId") : Port;
        if (Drone) World.Say(this, ScriptingClass.Program.TestDroneChannel + ".dron", new MyTuple<long, long, long, int>(ConId, Home, known, flags));
        else World.Say(this, ScriptingClass.Program.TestDockChannel + ".ask", new MyTuple<long, long, long, int, double, double>(ConId, Home, known, flags, Half, Len));
    }

    internal void Hear(Sent s)
    {
        Inbox.Add(s);
        if (!(s.Data is MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)) return;
        var d = (MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)s.Data;
        var a = new Answer { Face = d.Item1, Vel = d.Item2, Omega = d.Item3, Ball = d.Item4, BallR = d.Item5, Go = d.Item6.Item1, Works = d.Item6.Item2,
            Port = d.Item6.Item3, Other = d.Item6.Item4, Base = d.Item6.Item5, Blocked = d.Item6.Item6, Time = s.Time, Tag = s.Tag };
        // As DockRadioHear: only its own channel counts, and of a base it knows only that base.
        if (s.Tag != (Drone ? ScriptingClass.Program.TestDroneChannel : ScriptingClass.Program.TestDockChannel) + ".port" || Home != 0 && a.Base != Home) return;
        Got.Add(a);
        if (!Fixed) { Home = a.Base; Port = a.Port; }
    }
}

/// <summary>A small piece of the game for src/TrafficControl: one base (a station or a ship) whose programmable block runs the script,
/// and ships and drones around it that talk by radio and dock to its connectors. Everything is in the instance.</summary>
public class World
{
    public const double Dt = 1 / 6.0;                   // s, one Update10

    public double Time;
    public readonly Hull Base;
    public readonly P Pb, Pit, Antenna;
    public readonly List<Ship> Ships = new List<Ship>();
    /// <summary>Everything the script sent, in order.</summary>
    public readonly List<Sent> Sent = new List<Sent>();
    public ScriptingClass.Program Prog;
    public P Runtime;
    public string Echo = "";
    /// <summary>The screen of the programmable block, and how many times the script wrote it.</summary>
    public string Panel = "";
    public int PanelWrites;

    readonly Dictionary<P, P> _slims = new Dictionary<P, P>();
    readonly List<KeyValuePair<MyIGCMessage, bool>> _air = new List<KeyValuePair<MyIGCMessage, bool>>();   // on its way to the script; true = a unicast
    readonly Queue<MyIGCMessage> _unicast = new Queue<MyIGCMessage>();
    readonly Dictionary<string, Queue<MyIGCMessage>> _broadcast = new Dictionary<string, Queue<MyIGCMessage>>();
    readonly Dictionary<string, object> _listeners = new Dictionary<string, object>();
    long _nextId = 100001;
    double _lastRun = double.NaN;

    internal long NextId() { return _nextId++; }

    static World()
    {
        // The game runs scripts with a culture that writes 6.5, whatever Windows is set to: so do the tests.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        // BlockDefinition looks its type names up in this registry. Once in the process.
        var builders = Assembly.Load("SpaceEngineers.ObjectBuilders");
        foreach (var a in new[] { builders, typeof(MyObjectBuilderType).Assembly, typeof(MyDefinitionId).Assembly, typeof(MyGridProgram).Assembly }.Distinct())
            MyObjectBuilderType.RegisterFromAssembly(a, true);
    }

    /// <summary>A base with a programmable block, a cockpit, a radio antenna and two connectors: "Port A" looks right (+X), "Port B" left.
    /// station: it never moves (IsStatic).</summary>
    public World(bool station = true, int ports = 2)
    {
        Base = new Hull(this, "Baza", Vector3D.Zero, true);
        Base.Grid.V["IsStatic"] = station;
        Pb = Base.Add<IMyProgrammableBlock>("PB Kontrola", "SurfaceCount", 1);
        var screen = new P(typeof(IMyTextSurface));
        screen.F["WriteText"] = a => { Panel = ((bool)a[1] ? Panel : "") + a[0]; PanelWrites++; return true; };
        Pb.F["GetSurface"] = a => screen.O;
        Pit = Base.Add<IMyCockpit>("Kokpit", "IsMainCockpit", true);
        Antenna = Base.Add<IMyRadioAntenna>("Antena", "Radius", 500f, "EnableBroadcasting", false);
        if (ports > 0) PortA = Base.Connector("Port A", new Vector3I(5, 0, 0), Base6Directions.Direction.Right);
        if (ports > 1) PortB = Base.Connector("Port B", new Vector3I(-5, 0, 0), Base6Directions.Direction.Left);
    }

    public P PortA, PortB;
    public long Id { get { return Pb.Get<long>("EntityId"); } }
    public static long IdOf(P block) { return block.Get<long>("EntityId"); }

    /// <summary>A ship that asks on DockChannel.</summary>
    public Ship Ship(string name, Vector3D? at = null) { var s = new Ship(this, name, at ?? new Vector3D(300, 0, 0), false); Ships.Add(s); return s; }
    /// <summary>A welder drone: asks on DroneChannel.</summary>
    public Ship Drone(string name, Vector3D? at = null) { var s = new Ship(this, name, at ?? new Vector3D(0, 300, 0), true); Ships.Add(s); return s; }

    // ------------------------------------------------------------ blocks

    /// <summary>The cells a block fills: V["Min"] and V["Max"], or the one cell of V["Position"] when nobody set them.</summary>
    public static Vector3I Min(P b) { return b.Get<Vector3I>(b.V.ContainsKey("Min") ? "Min" : "Position"); }
    public static Vector3I Max(P b) { return b.Get<Vector3I>(b.V.ContainsKey("Max") ? "Max" : "Position"); }

    public static bool Working(P b) { return b.Get<bool>("IsWorking") && b.Get<bool>("Enabled") && b.Get<bool>("IsFunctional") && !b.Get<bool>("Closed"); }

    /// <summary>The block is gone: GridTerminalSystem does not know it, the script sees Closed.</summary>
    public void Destroy(P block)
    {
        block.V["Closed"] = true; block.V["IsFunctional"] = false;
        // A connector that is gone holds nothing any more.
        var other = P.Of(block.Get<object>("OtherConnector"));
        if (other != null) { other.V["Status"] = MyShipConnectorStatus.Unconnected; other.V["OtherConnector"] = null; }
        block.V["Status"] = MyShipConnectorStatus.Unconnected; block.V["OtherConnector"] = null;
    }

    /// <summary>BlockDefinition as in the game: Def("ShipConnector", "Connector").</summary>
    public static SerializableDefinitionId Def(string type, string subtype)
    {
        return new SerializableDefinitionId(MyObjectBuilderType.Parse("MyObjectBuilder_" + type), subtype);
    }

    /// <summary>What CubeGrid.GetCubeBlock returns for this block: set MaxIntegrity, BuildIntegrity, CurrentDamage in V.</summary>
    public P Slim(P block)
    {
        P s;
        if (_slims.TryGetValue(block, out s)) return s;
        s = _slims[block] = new P(typeof(IMySlimBlock));
        s.V["MaxIntegrity"] = 1000f;
        s.V["BuildIntegrity"] = 1000f;
        s.V["CurrentDamage"] = 0f;
        s.F["get_FatBlock"] = a => block.O;
        foreach (string same in new[] { "Position", "BlockDefinition", "CubeGrid", "OwnerId" }) { string n = same; s.F["get_" + n] = a => block.V.ContainsKey(n) ? block.V[n] : null; }
        s.F["get_IsFullIntegrity"] = a => s.Get<float>("BuildIntegrity") >= s.Get<float>("MaxIntegrity") && s.Get<float>("CurrentDamage") <= 0;
        return s;
    }

    /// <summary>Damage: that share of the block is left (1 = whole).</summary>
    public void Hurt(P block, double left) { Slim(block).V["CurrentDamage"] = (float)(1000 * (1 - left)); }

    // A screen that keeps the sprites of its last frame in V["Sprites"].
    internal static void Surface(P s)
    {
        s.V["TextureSize"] = new Vector2(512, 512);
        s.V["SurfaceSize"] = new Vector2(512, 512);
        s.V["Sprites"] = new List<MySprite>();
        s.V["Frames"] = 0;
        // Not the font of the game: about right for its Monospace.
        s.F["MeasureStringInPixels"] = a =>
        {
            var lines = a[0].ToString().Split('\n');
            return new Vector2(lines.Max(l => l.Length) * 19.5f * (float)a[2], lines.Length * 28.8f * (float)a[2]);
        };
        s.F["DrawFrame"] = a => new MySpriteDrawFrame(f =>
        {
            var c = f.ToCollection();
            s.V["Sprites"] = c.Sprites == null ? new List<MySprite>() : c.Sprites.ToList();
            s.V["Frames"] = s.Get<int>("Frames") + 1;
        });
    }

    /// <summary>The texts on a screen after its last frame, top to bottom.</summary>
    public static List<string> Texts(P screen)
    {
        return screen.Get<List<MySprite>>("Sprites").Where(x => x.Type == SpriteType.TEXT && x.Data != null).OrderBy(x => x.Position.Value.Y).Select(x => x.Data).ToList();
    }

    /// <summary>The ship stands in a port of the base: both connectors are locked to each other.</summary>
    public void Dock(Ship s, P port)
    {
        // Face to face: the connector of the ship (its cell 0, looking forward) looks into the port, the two faces touch.
        var host = Hulls().First(h => h.Blocks.Contains(port));
        MatrixD m = host.Matrix(port);
        s.Hull.M = MatrixD.CreateWorld(m.Translation + m.Forward * (host.Cell / 2 + s.Hull.Cell / 2), -m.Forward, m.Up);
        s.Con.V["Status"] = MyShipConnectorStatus.Connected; port.V["Status"] = MyShipConnectorStatus.Connected;
        s.Con.V["OtherConnector"] = port.O; port.V["OtherConnector"] = s.Con.O;
    }

    public void Undock(Ship s)
    {
        var port = P.Of(s.Con.V["OtherConnector"]);
        s.Con.V["Status"] = MyShipConnectorStatus.Unconnected; s.Con.V["OtherConnector"] = null;
        if (port != null) { port.V["Status"] = MyShipConnectorStatus.Unconnected; port.V["OtherConnector"] = null; }
    }

    IEnumerable<Hull> Hulls() { return new[] { Base }.Concat(Base.Parts); }

    // What the terminal of the base shows: its own blocks, on every grid of it, and those of the ships of the same owner docked to it.
    IEnumerable<object> Seen()
    {
        return Base.All().Concat(Ships.Where(s => s.Docked && s.Shared).SelectMany(s => s.Hull.Blocks)).Where(b => !b.Get<bool>("Closed")).Select(b => b.O);
    }

    // ------------------------------------------------------------ radio

    /// <summary>m, how far the base is heard: its longest working antenna that broadcasts. 0 = none.</summary>
    public double Range()
    {
        return Base.All().Where(b => b.O is IMyRadioAntenna && Working(b) && b.Get<bool>("EnableBroadcasting")).Select(b => (double)b.Get<float>("Radius")).DefaultIfEmpty(0).Max();
    }

    double Far(Ship s) { return Vector3D.Distance(Base.Matrix(Pb).Translation, s.Hull.Pos); }
    /// <summary>What the base sends by radio reaches the ship: it is docked, or in the range of the base and has an antenna.</summary>
    public bool ToShip(Ship s) { return s.Docked || s.Radio > 0 && Range() >= Far(s); }
    /// <summary>What the ship sends reaches the base: it is docked, or the base is in its range and has a working antenna.</summary>
    public bool ToBase(Ship s) { return s.Docked || s.Radio >= Far(s) && Base.All().Any(b => b.O is IMyRadioAntenna && Working(b)); }

    // ------------------------------------------------------------ the programmable block

    /// <summary>Puts the script into the programmable block and compiles it, like Recompile in the game.</summary>
    public ScriptingClass.Program Boot()
    {
        Runtime = new P(typeof(IMyGridProgramRuntimeInfo));
        Runtime.V["MaxInstructionCount"] = 50000;
        Runtime.V["LastRunTimeMs"] = 0.1;
        _lastRun = double.NaN;
        _listeners.Clear(); _broadcast.Clear(); _unicast.Clear();
        Prog = (ScriptingClass.Program)FormatterServices.GetUninitializedObject(typeof(ScriptingClass.Program));
        var igc = Igc();
        var terminal = new P(typeof(IMyGridTerminalSystem));
        terminal.F["GetBlocksOfType"] = a => { Collect(Seen(), (IList)a[0], (Delegate)a[1]); return null; };
        terminal.F["GetBlockWithId"] = a => { var l = new List<IMyTerminalBlock>(); Collect(Seen(), l, null); return l.FirstOrDefault(b => b.EntityId == (long)a[0]); };
        terminal.F["GetBlocks"] = a => { Collect(Seen(), (IList)a[0], null); return null; };
        // The game fills these before the constructor of the script runs: so do we.
        var parts = new Dictionary<Type, object>
        {
            { typeof(IMyGridTerminalSystem), terminal.O },
            { typeof(IMyProgrammableBlock), Pb.O },
            { typeof(IMyGridProgramRuntimeInfo), Runtime.O },
            { typeof(IMyGridProgramWorldInfo), new P(typeof(IMyGridProgramWorldInfo)).O },
            { typeof(Action<string>), (Action<string>)(t => Echo += t + "\n") },
            { typeof(Func<IMyIntergridCommunicationSystem>), (Func<IMyIntergridCommunicationSystem>)(() => (IMyIntergridCommunicationSystem)igc.O) },
            { typeof(string), "" },
        };
        foreach (var f in typeof(MyGridProgram).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            object part;
            if (parts.TryGetValue(f.FieldType, out part)) f.SetValue(Prog, part);
        }
        try { typeof(ScriptingClass.Program).GetConstructor(Type.EmptyTypes).Invoke(Prog, null); }
        catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        return Prog;
    }

    /// <summary>One Update10: what was said the step before arrives, the hulls move, the ships that talk ask (once a second), the script runs.</summary>
    public void Tick(string arg = "")
    {
        if (Prog == null) Boot();
        Time += Dt;
        Base.Pos += Base.Vel * Dt;
        // What was said in the step before arrives now; what the ships say in this step arrives in the next one.
        var now = _air.ToList();
        _air.Clear();
        foreach (var s in Ships) { s.Hull.Pos += (s.Docked ? Base.Vel : s.Hull.Vel) * Dt; if (s.Flags >= 0 && Time - s.AskT >= 1 - 1e-9) s.Ask(s.Flags); }
        foreach (var m in now)
        {
            if (m.Value) _unicast.Enqueue(m.Key);
            else if (_broadcast.ContainsKey(m.Key.Tag)) _broadcast[m.Key.Tag].Enqueue(m.Key);
        }
        // FromSeconds rounds to whole milliseconds on this framework: 1/6 s would be 167 ms and the clock of the script would run fast.
        Runtime.V["TimeSinceLastRun"] = TimeSpan.FromTicks(double.IsNaN(_lastRun) ? 0 : (long)Math.Round((Time - _lastRun) * TimeSpan.TicksPerSecond));
        _lastRun = Time;
        Echo = "";
        try { Prog.Main(arg, arg.Length > 0 ? UpdateType.Terminal : UpdateType.Update10); }
        catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
    }

    public void Sec(double s) { for (int i = 0, n = (int)Math.Round(s / Dt); i < n; i++) Tick(); }

    /// <summary>Runs until the test is true, at most that many seconds. Tells whether it became true.</summary>
    public bool Until(Func<bool> done, double maxSec)
    {
        for (int i = 0, n = (int)Math.Round(maxSec / Dt); i < n && !done(); i++) Tick();
        return done();
    }

    // Fills a List<T> of the script with what is a T and passes the filter.
    static void Collect(IEnumerable<object> from, IList list, Delegate filter)
    {
        if (list == null) return;
        Type type = list.GetType().GetGenericArguments()[0];
        list.Clear();
        foreach (object o in from.ToList())
        {
            if (!type.IsInstanceOfType(o)) continue;
            try { if (filter != null && !(bool)filter.DynamicInvoke(o)) continue; }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
            list.Add(o);
        }
    }

    // ------------------------------------------------------------ messages (IGC)

    /// <summary>A broadcast of a ship; the script hears it in the next Tick when the base is in the range of the ship and it listens on that tag then.</summary>
    public void Say(Ship from, string tag, object data) { Say(ToBase(from) ? from.Pb : 0, tag, data); }
    /// <summary>A broadcast of any programmable block of the faction in range, by its id. 0: nobody hears it.</summary>
    public void Say(long from, string tag, object data) { if (from != 0) _air.Add(new KeyValuePair<MyIGCMessage, bool>(new MyIGCMessage(data, tag, from), false)); }
    /// <summary>A message to the programmable block of the base only.</summary>
    public void Tell(Ship from, string tag, object data) { if (ToBase(from)) _air.Add(new KeyValuePair<MyIGCMessage, bool>(new MyIGCMessage(data, tag, from.Pb), true)); }

    /// <summary>What the script sent on a tag (the whole tag), oldest first.</summary>
    public List<Sent> Out(string tag) { return Sent.Where(s => s.Tag == tag).ToList(); }

    P Igc()
    {
        var igc = new P(typeof(IMyIntergridCommunicationSystem));
        var unicast = Listener(typeof(IMyUnicastListener), _unicast);
        Func<long, Ship> who = id => Ships.FirstOrDefault(s => s.Pb == id);
        igc.F["get_Me"] = a => Id;
        igc.F["get_UnicastListener"] = a => unicast.O;
        // By radio, to the ships docked here only, or to this construct only (where no ship is).
        Func<Ship, TransmissionDistance, bool> reach = (t, far) => far == TransmissionDistance.AntennaRelay ? ToShip(t) : far == TransmissionDistance.ConnectedConstructs && t.Docked;
        igc.F["IsEndpointReachable"] = a => { var t = who((long)a[0]); return t != null && reach(t, (TransmissionDistance)a[1]); };
        igc.F["RegisterBroadcastListener"] = a =>
        {
            string tag = (string)a[0];
            object l;
            if (!_listeners.TryGetValue(tag, out l))
            {
                var p = Listener(typeof(IMyBroadcastListener), _broadcast[tag] = new Queue<MyIGCMessage>());
                p.V["Tag"] = tag;
                p.V["IsActive"] = true;
                l = _listeners[tag] = p.O;
            }
            return l;
        };
        igc.F["SendBroadcastMessage"] = a =>
        {
            var s = new Sent { To = 0, Tag = (string)a[0], Data = a[1], Distance = (TransmissionDistance)a[2], Time = Time };
            Sent.Add(s);
            foreach (var t in Ships) if (reach(t, s.Distance)) { s.Heard.Add(t); t.Heard.Add(s); }
            s.Reached = s.Heard.Count > 0;
            return null;
        };
        igc.F["SendUnicastMessage"] = a =>
        {
            var t = who((long)a[0]);
            var s = new Sent { To = (long)a[0], Tag = (string)a[1], Data = a[2], Distance = TransmissionDistance.AntennaRelay, Time = Time, Reached = t != null && ToShip(t) };
            Sent.Add(s);
            if (s.Reached) { s.Heard.Add(t); t.Hear(s); }
            return s.Reached;
        };
        return igc;
    }

    static P Listener(Type type, Queue<MyIGCMessage> queue)
    {
        var l = new P(type);
        l.F["get_HasPendingMessage"] = a => queue.Count > 0;
        l.F["AcceptMessage"] = a => queue.Count > 0 ? queue.Dequeue() : default(MyIGCMessage);
        return l;
    }
}
