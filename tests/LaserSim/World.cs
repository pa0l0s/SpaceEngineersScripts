using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Serialization;
using System.Text;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

/// <summary>One message that a script sent. To = 0: a broadcast.</summary>
public class Sent
{
    public long From, To;
    public string Tag;
    public object Data;
    public TransmissionDistance Distance;
    public double Time;
}

/// <summary>A grid with one programmable block that runs the script: a base or a ship. It has a place, a velocity, a radio and laser antennas.</summary>
public class Side
{
    public readonly World World;
    public readonly P Grid, Pb, Pit;
    public readonly List<P> Blocks = new List<P>();
    public readonly List<P> Ants = new List<P>();
    /// <summary>World matrix of the grid, with its place.</summary>
    public MatrixD M = MatrixD.Identity;
    public Vector3D Vel;                                // m/s, world axes
    /// <summary>m, the range of the radio antenna; 0 = off. Two sides hear each other by radio when each is in the range of the other.</summary>
    public double Radio;
    /// <summary>true: the script does not run and nothing reaches it (the programmable block is off).</summary>
    public bool Off;
    public ScriptingClass.Program Prog;
    public P Runtime;
    public string Echo = "", Panel = "";
    internal double LastRun = double.NaN;
    internal readonly Queue<MyIGCMessage> Unicast = new Queue<MyIGCMessage>();
    internal readonly Dictionary<string, Queue<MyIGCMessage>> Broadcast = new Dictionary<string, Queue<MyIGCMessage>>();
    internal readonly Dictionary<string, object> Listeners = new Dictionary<string, object>();

    internal Side(World w, string name, Vector3D at, bool isStatic)
    {
        World = w;
        M.Translation = at;
        Grid = new P(typeof(IMyCubeGrid));
        Grid.V["EntityId"] = w.NextId();
        Grid.V["CustomName"] = name;
        Grid.V["IsStatic"] = isStatic;
        Grid.F["GetPosition"] = a => Pos;
        Grid.F["get_WorldMatrix"] = a => M;
        Pb = Add<IMyProgrammableBlock>("PB " + name, "SurfaceCount", 1);
        var screen = new P(typeof(IMyTextSurface));
        screen.F["WriteText"] = a => { Panel = ((bool)a[1] ? Panel : "") + a[0]; return true; };
        Pb.F["GetSurface"] = a => screen.O;
        Pit = Add<IMyShipController>("Kokpit " + name, "IsMainCockpit", false);
        Pit.F["GetShipVelocities"] = a => new MyShipVelocities(Vel, Vector3D.Zero);
    }

    public long Id { get { return Pb.Get<long>("EntityId"); } }
    public Vector3D Pos { get { return M.Translation; } set { M.Translation = value; } }

    /// <summary>A working block of type T on this grid. kv: name of the property, value, name, value...</summary>
    public P Add<T>(string name, params object[] kv) where T : IMyTerminalBlock
    {
        var p = new P(typeof(T));
        p.V["CustomName"] = name;
        p.V["CustomData"] = "";
        p.V["EntityId"] = World.NextId();
        p.V["CubeGrid"] = Grid.O;
        p.V["IsFunctional"] = true;
        p.V["Enabled"] = true;
        p.V["Local"] = Vector3D.Zero;
        for (int i = 0; i < kv.Length; i += 2) p.V[(string)kv[i]] = kv[i + 1];
        p.F["get_IsWorking"] = a => World.Working(p);
        p.F["GetPosition"] = a => Vector3D.Transform(p.Get<Vector3D>("Local"), M);
        p.F["IsSameConstructAs"] = a => { var o = P.Of(a[0]); return o != null && ReferenceEquals(o.V["CubeGrid"], Grid.O); };
        Blocks.Add(p);
        return p;
    }

    /// <summary>A laser antenna at a place of the grid (m, grid axes); up is where its head looks, away from the hull.</summary>
    public P AddAnt(string name, Vector3D local, Vector3D up)
    {
        var p = Add<IMyLaserAntenna>(name, "Local", local, "LocalUp", up, "Range", World.BlockRange, "Status", MyLaserAntennaStatus.Idle);
        p.F["get_WorldMatrix"] = a =>
        {
            Vector3D u = World.Up(p);
            return MatrixD.CreateWorld(World.At(p), Vector3D.CalculatePerpendicularVector(u), u);
        };
        p.F["SetTargetCoords"] = a => { World.Aim(p, (string)a[0]); return null; };
        p.F["Connect"] = a => { World.Connect(p); return null; };
        Ants.Add(p);
        return p;
    }

    /// <summary>Turns the grid on the spot.</summary>
    public void Turn(MatrixD rotation)
    {
        Vector3D at = Pos;
        M = M.GetOrientation() * rotation;
        M.Translation = at;
    }

    /// <summary>How many of its laser antennas are connected.</summary>
    public int Links { get { return Ants.Count(a => a.Get<MyLaserAntennaStatus>("Status") == MyLaserAntennaStatus.Connected); } }

    /// <summary>A private field of the script, by name.</summary>
    public T F<T>(string field)
    {
        return (T)typeof(ScriptingClass.Program).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(Prog);
    }
}

/// <summary>A small piece of the game for the laser link: bases and ships that move, radio by range, laser antennas that link as in the game
/// (docs/laser-protocol.md: one side aims at a place, any free antenna within 10 m of it answers, both must be in range and in sight),
/// and the messages between the programmable blocks, which pass by radio or over a laser link. Everything is in the instance.</summary>
public class World
{
    public const double Dt = 1 / 6.0;                   // s, one Update10
    public const float BlockRange = 200000;             // m, the range of a laser antenna before a script sets it
    public const double AimPlay = 10;                   // m: the game takes an antenna this near to the place aimed at
    /// <summary>An antenna does not see through its own hull: the other one must be higher than this over its floor (sine).
    /// A bit lower than LaserFace of the script, so what the script tries can work.</summary>
    public const double Hull = -0.3;
    /// <summary>s between two looks of the game whether a link still holds (docs/laser-protocol.md: about every 100 frames).</summary>
    public const double LosSec = 1.7;

    public double Time;
    public readonly List<Side> Sides = new List<Side>();
    public readonly List<Sent> Sent = new List<Sent>();
    readonly List<KeyValuePair<Sent, List<Side>>> _air = new List<KeyValuePair<Sent, List<Side>>>();   // sent in this step, and who hears it
    readonly List<P[]> _links = new List<P[]>();
    long _nextId = 100001;
    double _losT;
    /// <summary>How many links broke so far.</summary>
    public int Breaks;

    internal long NextId() { return _nextId++; }

    // The game runs scripts with a culture that writes 6.5, whatever Windows is set to (seen on the screens in the game): so do the tests.
    static World() { CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; }

    /// <summary>A station with two laser antennas, 30 m apart, one up and one down. ants = 0: none.</summary>
    public Side Base(string name, Vector3D at, bool isStatic = true, int ants = 2)
    {
        var s = new Side(this, name, at, isStatic);
        if (ants > 0) s.AddAnt("Laser gora", new Vector3D(0, 15, 0), Vector3D.Up);
        if (ants > 1) s.AddAnt("Laser dol", new Vector3D(0, -15, 0), Vector3D.Down);
        Sides.Add(s);
        return s;
    }

    /// <summary>A ship with two laser antennas on opposite sides, 20 m apart.</summary>
    public Side Ship(string name, Vector3D at, int ants = 2)
    {
        var s = new Side(this, name, at, false);
        if (ants > 0) s.AddAnt("Laser gora", new Vector3D(0, 10, 0), Vector3D.Up);
        if (ants > 1) s.AddAnt("Laser dol", new Vector3D(0, -10, 0), Vector3D.Down);
        Sides.Add(s);
        return s;
    }

    Side Of(P block) { return Sides.First(s => s.Blocks.Contains(block)); }
    internal Vector3D At(P block) { return Vector3D.Transform(block.Get<Vector3D>("Local"), Of(block).M); }
    internal Vector3D Up(P ant) { return Vector3D.TransformNormal(ant.Get<Vector3D>("LocalUp"), Of(ant).M); }
    internal bool Working(P b) { return b.Get<bool>("IsFunctional") && b.Get<bool>("Enabled"); }

    // ------------------------------------------------------------ laser antennas

    static void Status(P ant, MyLaserAntennaStatus s) { ant.V["Status"] = s; }
    P Other(P ant) { var l = _links.FirstOrDefault(x => x[0] == ant || x[1] == ant); return l == null ? null : l[0] == ant ? l[1] : l[0]; }

    internal void Aim(P ant, string gps)
    {
        Cut(ant);
        var f = gps.Split(':');
        ant.V["Aim"] = new Vector3D(double.Parse(f[2], CultureInfo.InvariantCulture), double.Parse(f[3], CultureInfo.InvariantCulture), double.Parse(f[4], CultureInfo.InvariantCulture));
    }

    // The antenna goes on looking at the place it was given until something answers there.
    internal void Connect(P ant)
    {
        if (!ant.V.ContainsKey("Aim") || Other(ant) != null) return;
        Status(ant, MyLaserAntennaStatus.Connecting);
        Try(ant);
    }

    void Try(P ant)
    {
        if (!Working(ant)) return;
        Vector3D aim = ant.Get<Vector3D>("Aim");
        Side mine = Of(ant);
        P to = Sides.Where(s => s != mine).SelectMany(s => s.Ants)
            .Where(b => Other(b) == null && !b.Get<bool>("IsPermanent") && Vector3D.Distance(At(b), aim) <= AimPlay)
            .OrderBy(b => Vector3D.Distance(At(b), aim)).FirstOrDefault();
        if (to == null || !Sees(ant, to)) return;
        _links.Add(new[] { ant, to });
        Status(ant, MyLaserAntennaStatus.Connected); Status(to, MyLaserAntennaStatus.Connected);
    }

    /// <summary>Both work, neither is hidden (V["Hidden"], set by a test), each is in the range of the other and over its floor.</summary>
    bool Sees(P a, P b)
    {
        if (!Working(a) || !Working(b) || a.Get<bool>("Hidden") || b.Get<bool>("Hidden")) return false;
        Vector3D d = At(b) - At(a);
        double far = d.Length();
        if (far > a.Get<float>("Range") || far > b.Get<float>("Range")) return false;
        d /= Math.Max(far, 1e-9);
        return d.Dot(Up(a)) > Hull && (-d).Dot(Up(b)) > Hull;
    }

    void Cut(P ant)
    {
        P o = Other(ant);
        if (o == null) return;
        _links.RemoveAll(x => x[0] == ant || x[1] == ant);
        Breaks++;
        Status(ant, MyLaserAntennaStatus.Idle); Status(o, MyLaserAntennaStatus.Idle);
    }

    void Lasers()
    {
        if (Time - _losT >= LosSec - 1e-9)
        {
            _losT = Time;
            foreach (var l in _links.ToList()) if (!Sees(l[0], l[1])) Cut(l[0]);
        }
        foreach (var s in Sides)
            foreach (var a in s.Ants)
                if (a.Get<MyLaserAntennaStatus>("Status") == MyLaserAntennaStatus.Connecting) Try(a);
    }

    /// <summary>s to wait until the game has surely seen that a link is cut.</summary>
    public const double CutSec = LosSec + 2 * Dt;

    public bool Linked(Side a, Side b) { return _links.Any(l => Of(l[0]) == a && Of(l[1]) == b || Of(l[0]) == b && Of(l[1]) == a); }

    /// <summary>A message passes: by radio, each in the range of the other, or over a laser link.</summary>
    public bool Reach(Side a, Side b)
    {
        if (a == b) return true;
        if (a.Off || b.Off) return false;
        double far = Vector3D.Distance(a.Pos, b.Pos);
        return a.Radio >= far && b.Radio >= far || Linked(a, b);
    }

    // ------------------------------------------------------------ programmable blocks

    /// <summary>Puts the script into the programmable block of a side and compiles it, like Recompile in the game.</summary>
    public ScriptingClass.Program Boot(Side s)
    {
        s.Runtime = new P(typeof(IMyGridProgramRuntimeInfo));
        s.Runtime.V["MaxInstructionCount"] = 50000;
        s.Runtime.V["LastRunTimeMs"] = 0.1;
        s.LastRun = double.NaN;
        s.Prog = (ScriptingClass.Program)FormatterServices.GetUninitializedObject(typeof(ScriptingClass.Program));
        var igc = Igc(s);
        var terminal = new P(typeof(IMyGridTerminalSystem));
        terminal.F["GetBlocksOfType"] = a => { Collect(s.Blocks.Select(b => b.O), (IList)a[0], (Delegate)a[1]); return null; };
        terminal.F["GetBlocks"] = a => { Collect(s.Blocks.Select(b => b.O), (IList)a[0], null); return null; };
        // The game fills these before the constructor of the script runs: so do we.
        var parts = new Dictionary<Type, object>
        {
            { typeof(IMyGridTerminalSystem), terminal.O },
            { typeof(IMyProgrammableBlock), s.Pb.O },
            { typeof(IMyGridProgramRuntimeInfo), s.Runtime.O },
            { typeof(IMyGridProgramWorldInfo), new P(typeof(IMyGridProgramWorldInfo)).O },
            { typeof(Action<string>), (Action<string>)(t => s.Echo += t + "\n") },
            { typeof(Func<IMyIntergridCommunicationSystem>), (Func<IMyIntergridCommunicationSystem>)(() => (IMyIntergridCommunicationSystem)igc.O) },
            { typeof(string), "" },
        };
        foreach (var f in typeof(MyGridProgram).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            object part;
            if (parts.TryGetValue(f.FieldType, out part)) f.SetValue(s.Prog, part);
        }
        try { typeof(ScriptingClass.Program).GetConstructor(Type.EmptyTypes).Invoke(s.Prog, null); }
        catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        return s.Prog;
    }

    public void BootAll() { foreach (var s in Sides) if (s.Prog == null) Boot(s); }

    /// <summary>One Update10: the sides move, the lasers link or break, the messages of the step before arrive, every script runs.</summary>
    public void Tick()
    {
        Time += Dt;
        foreach (var s in Sides) s.Pos += s.Vel * Dt;
        Lasers();
        var now = _air.ToList();
        _air.Clear();
        foreach (var m in now)
        {
            var msg = new MyIGCMessage(m.Key.Data, m.Key.Tag, m.Key.From);
            foreach (var s in m.Value)
            {
                if (s.Off) continue;
                if (m.Key.To == s.Id) s.Unicast.Enqueue(msg);
                else if (m.Key.To == 0 && s.Broadcast.ContainsKey(m.Key.Tag)) s.Broadcast[m.Key.Tag].Enqueue(msg);
            }
        }
        foreach (var s in Sides.ToList())
        {
            if (s.Prog == null || s.Off) continue;
            // FromSeconds rounds to whole milliseconds on this framework: 1/6 s would be 167 ms and the clock of the script would run fast.
            s.Runtime.V["TimeSinceLastRun"] = TimeSpan.FromTicks(double.IsNaN(s.LastRun) ? 0 : (long)Math.Round((Time - s.LastRun) * TimeSpan.TicksPerSecond));
            s.LastRun = Time;
            s.Echo = "";
            try { s.Prog.Main("", UpdateType.Update10); }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        }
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

    // ------------------------------------------------------------ messages (IGC). Who hears a message is settled when it is sent.

    /// <summary>A message as if a script had sent it to one programmable block: a test writes what no script of ours would. Arrives in the next Tick.</summary>
    public void Inject(Side from, Side to, string tag, object data)
    {
        _air.Add(new KeyValuePair<Sent, List<Side>>(new Sent { From = from.Id, To = to.Id, Tag = tag, Data = data, Distance = TransmissionDistance.AntennaRelay, Time = Time }, new List<Side> { to }));
    }

    P Igc(Side me)
    {
        var igc = new P(typeof(IMyIntergridCommunicationSystem));
        var unicast = Listener(typeof(IMyUnicastListener), me.Unicast);
        Func<long, Side> who = id => Sides.FirstOrDefault(s => s.Id == id && s.Prog != null);
        Action<long, string, object, TransmissionDistance> send = (to, tag, data, far) =>
        {
            var s = new Sent { From = me.Id, To = to, Tag = tag, Data = data, Distance = far, Time = Time };
            Sent.Add(s);
            var hear = far == TransmissionDistance.CurrentConstruct ? new List<Side>() : Sides.Where(x => x != me && Reach(me, x)).ToList();
            _air.Add(new KeyValuePair<Sent, List<Side>>(s, hear));
        };
        igc.F["get_Me"] = a => me.Id;
        igc.F["get_UnicastListener"] = a => unicast.O;
        igc.F["IsEndpointReachable"] = a => { var t = who((long)a[0]); return t != null && Reach(me, t); };
        igc.F["RegisterBroadcastListener"] = a =>
        {
            string tag = (string)a[0];
            object l;
            if (!me.Listeners.TryGetValue(tag, out l))
            {
                var p = Listener(typeof(IMyBroadcastListener), me.Broadcast[tag] = new Queue<MyIGCMessage>());
                p.V["Tag"] = tag;
                p.V["IsActive"] = true;
                l = me.Listeners[tag] = p.O;
            }
            return l;
        };
        igc.F["SendBroadcastMessage"] = a => { send(0, (string)a[0], a[1], (TransmissionDistance)a[2]); return null; };
        igc.F["SendUnicastMessage"] = a =>
        {
            var t = who((long)a[0]);
            if (t == null || !Reach(me, t)) return false;
            send((long)a[0], (string)a[1], a[2], TransmissionDistance.AntennaRelay);
            return true;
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

    // ------------------------------------------------------------ what a ship sees

    /// <summary>What a turret or a sensor tells of another grid.</summary>
    public static MyDetectedEntityInfo Seen(long id, string name, Vector3D at, Vector3D vel, bool enemy = true)
    {
        return new MyDetectedEntityInfo(id, name, MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, (Vector3)vel,
            enemy ? MyRelationsBetweenPlayerAndBlock.Enemies : MyRelationsBetweenPlayerAndBlock.FactionShare, new BoundingBoxD(at - 5, at + 5), 0);
    }

    /// <summary>A turret that aims at what the function gives (an empty info: at nothing).</summary>
    public static P Turret(Side s, Func<MyDetectedEntityInfo> target)
    {
        var p = s.Add<IMyLargeTurretBase>("Wiezyczka");
        p.F["GetTargetedEntity"] = a => target();
        return p;
    }

    /// <summary>A sensor with these grids in its field; the last one is also LastDetectedEntity.</summary>
    public static P Sensor(Side s, params MyDetectedEntityInfo[] seen)
    {
        var p = s.Add<IMySensorBlock>("Sensor");
        p.F["DetectedEntities"] = a => { var l = (List<MyDetectedEntityInfo>)a[0]; l.Clear(); l.AddRange(seen); return null; };
        p.F["get_LastDetectedEntity"] = a => seen.Length > 0 ? seen[seen.Length - 1] : default(MyDetectedEntityInfo);
        return p;
    }
}
