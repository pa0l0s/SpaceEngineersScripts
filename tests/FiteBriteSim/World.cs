using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Serialization;
using Sandbox.Definitions;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRage.ObjectBuilders;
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

/// <summary>The content of one inventory.</summary>
public class Cargo
{
    public P Inv;
    public readonly List<MyInventoryItem> Items = new List<MyInventoryItem>();
    /// <summary>What GetAcceptedItems tells: a test or Ship fills it for a gun. Nothing else of the simulator looks at it.</summary>
    public readonly List<MyItemType> Accepts = new List<MyItemType>();
    /// <summary>How much of anything fits, in units of the items (the volumes of the game are not loaded). A transfer fills it up to that; Add of a test does not look.</summary>
    public double Room = double.PositiveInfinity;
    /// <summary>false: no conveyor way to or from it.</summary>
    public bool Linked = true;
    uint _nextId = 1;

    /// <summary>type "Ore", "Ingot", "Component", "AmmoMagazine"; subtype "Ice". Adds to a stack that is there; a negative amount takes away.</summary>
    public void Add(string type, string subtype, double amount) { Add(new MyItemType("MyObjectBuilder_" + type, subtype), (MyFixedPoint)amount); }

    public void Add(MyItemType type, MyFixedPoint amount)
    {
        int i = Items.FindIndex(x => x.Type == type);
        uint id = i < 0 ? _nextId++ : Items[i].ItemId;
        MyFixedPoint sum = amount + (i < 0 ? (MyFixedPoint)0 : Items[i].Amount);
        if (i >= 0) Items.RemoveAt(i);
        if (sum > 0) Items.Insert(i < 0 ? Items.Count : i, new MyInventoryItem(type, id, sum));
    }

    public double Amount(string subtype) { return Items.Where(x => x.Type.SubtypeId == subtype).Sum(x => (double)x.Amount); }
}

/// <summary>A small piece of the game for one test: blocks, programmable blocks, messages between them and a rigid body that turns and flies.
/// Adapted from tests/LargeFighterSim/World.cs: connectors, warheads, sensors, AI Offensive blocks.
/// Everything is in the instance, so tests may run side by side.</summary>
public class World
{
    public const double Dt = 1 / 6.0;                   // s, one Update10
    const int Substeps = 10;                            // the game ticks 60 times a second

    /// <summary>A programmable block with a script in it.</summary>
    class Cpu
    {
        public P Pb, Runtime;
        public MyGridProgram Prog;
        public Action<string, UpdateType> Main;
        public string Echo = "";
        public double LastRun = double.NaN;
        public bool Halted;
        public readonly Queue<MyIGCMessage> Unicast = new Queue<MyIGCMessage>();
        public readonly Dictionary<string, Queue<MyIGCMessage>> Broadcast = new Dictionary<string, Queue<MyIGCMessage>>();
        public readonly Dictionary<string, object> Listeners = new Dictionary<string, object>();
        public long Id { get { return Pb.Get<long>("EntityId"); } }
    }

    public double Time;                                 // s since the start
    public readonly List<P> Blocks = new List<P>();     // in the order of GridTerminalSystem; a test may turn it round
    public readonly P Grid;                             // the grid of the ship
    public readonly List<Sent> Sent = new List<Sent>(); // every message sent so far
    /// <summary>Endpoints outside this world (drones, bases) that a unicast reaches.</summary>
    public readonly HashSet<long> Reachable = new HashSet<long>();
    /// <summary>Does a message of the first (EntityId of a programmable block, or an endpoint outside) reach the second? null = always. See Radio.cs.</summary>
    public Func<long, long, bool> Hears;
    /// <summary>Runs at the start of every step: what else moves in this world.</summary>
    public Action Before;
    /// <summary>true: messages are sent but never arrive.</summary>
    public bool IgcDead;

    // ---- the rigid body
    /// <summary>World matrix of the ship: the axes of the grid, the place of the centre of mass. The grid itself starts at -Com from there.</summary>
    public MatrixD W = MatrixD.Identity;
    public Vector3D Pos { get { return W.Translation; } set { W.Translation = value; } }
    public Vector3D Vel, Omega;                         // m/s and rad/s, in world axes
    public Vector3D Grav;                               // m/s2, natural gravity in world axes
    /// <summary>m, the centre of mass in the axes of the grid: the blocks of the blueprint weighed with the masses of Content/Data.</summary>
    public Vector3D Com = new Vector3D(0, -0.3, -2.65);
    public double Mass = 272000, BaseMass = 272000;     // kg, dry: the blocks of the blueprint add up to 271,853
    public double InertiaPerKg = 60;                    // m2: 1.62e7 kg m2 of the same blocks, the mean of the three axes
    public double GyroTorque = 3.36e7;                  // Nm of one large gyroscope (CubeBlocks_Control.sbc)
    public double IonEff = 1;                           // 1 in vacuum, 0.2 at the ground of a planet with air
    /// <summary>m above the ground, for TryGetPlanetElevation. NaN = no planet. Does not change by itself.</summary>
    public double Altitude = double.NaN;
    /// <summary>The dampeners: what thrusters without an override do about the speed.</summary>
    public bool Dampeners = true;
    /// <summary>true: Vel stays as it is, as if the dampeners balanced gravity. Turning still works.</summary>
    public bool Hover;

    readonly List<Cpu> _cpus = new List<Cpu>();
    readonly List<KeyValuePair<Sent, long>> _air = new List<KeyValuePair<Sent, long>>();   // sent in this step; to whom (0 = everybody)
    readonly Dictionary<P, P[]> _screens = new Dictionary<P, P[]>();
    readonly Dictionary<P, Cargo[]> _cargo = new Dictionary<P, Cargo[]>();
    readonly Dictionary<P, P> _slims = new Dictionary<P, P>();
    readonly P _terminal;
    long _nextId = 100001;

    static World()
    {
        // MyItemType and BlockDefinition look their type names up in this registry. Once in the process.
        var builders = Assembly.Load("SpaceEngineers.ObjectBuilders");
        foreach (var a in new[] { builders, typeof(MyObjectBuilderType).Assembly, typeof(MyDefinitionId).Assembly, typeof(MyGridProgram).Assembly }.Distinct())
            MyObjectBuilderType.RegisterFromAssembly(a, true);
        Components();
    }

    // MyItemType.GetItemInfo() asks the definitions of the game, which are not loaded: the ammunition is put there. Any other item stays unknown.
    static void Components()
    {
        var set = typeof(MyDefinitionManager).GetField("m_definitions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(MyDefinitionManager.Static);
        var byId = (IDictionary)set.GetType().GetField("m_definitionsById", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(set);
        // The magazines of the guns of the ship: m3 of one, from Content/Data/AmmoMagazines.sbc.
        string[] names = { "MediumCalibreAmmo", "NATO_25x184mm", "LargeCalibreAmmo", "AntiPersonnelTurret_Mag" };
        float[] volume = { 0.03f, 0.016f, 0.1f, 0.008f };
        for (int i = 0; i < names.Length; i++)
        {
            var d = new MyPhysicalItemDefinition();
            d.Id = new MyDefinitionId(MyObjectBuilderType.Parse("MyObjectBuilder_AmmoMagazine"), names[i]);
            d.Volume = volume[i];
            byId[d.Id] = d;
        }
    }

    public World()
    {
        Grid = NewGrid("Fite Brite Drone_7", () => MatrixD.CreateTranslation(-Com) * W, true);
        _terminal = Terminal();
    }

    // ------------------------------------------------------------ blocks

    /// <summary>A grid. Blocks are put on it with "CubeGrid", grid.O in Add. Another grid is another construct.</summary>
    public P NewGrid(string name, Func<MatrixD> matrix, bool large = false)
    {
        double cell = large ? 2.5 : 0.5;
        var g = new P(typeof(IMyCubeGrid));
        g.V["EntityId"] = _nextId++;
        g.V["CustomName"] = name;
        g.V["GridSizeEnum"] = large ? MyCubeSize.Large : MyCubeSize.Small;
        g.V["GridSize"] = (float)cell;
        g.F["get_WorldMatrix"] = a => matrix();
        g.F["GetPosition"] = a => matrix().Translation;
        g.F["GridIntegerToWorld"] = a => Vector3D.Transform((Vector3D)(Vector3I)a[0] * cell, matrix());
        g.F["WorldToGridInteger"] = a => Vector3I.Round(Vector3D.Transform((Vector3D)a[0], MatrixD.Invert(matrix())) / cell);
        g.F["IsSameConstructAs"] = a => ReferenceEquals(a[0], g.O);
        g.F["get_Min"] = a => On(g).Aggregate(Vector3I.Zero, (m, b) => Vector3I.Min(m, Min(b)));
        g.F["get_Max"] = a => On(g).Aggregate(Vector3I.Zero, (m, b) => Vector3I.Max(m, Max(b)));
        g.F["get_WorldAABB"] = a => Box(g).TransformSlow(matrix());
        g.F["get_WorldVolume"] = a => { var b = Box(g); return new BoundingSphereD(Vector3D.Transform(b.Center, matrix()), b.HalfExtents.Length()); };
        g.F["CubeExists"] = a => At(g, (Vector3I)a[0]) != null;
        g.F["GetCubeBlock"] = a => { var b = At(g, (Vector3I)a[0]); return b == null ? null : Slim(b).O; };
        return g;
    }

    // m, the cells of a grid in its own axes.
    static BoundingBoxD Box(P g)
    {
        var o = (IMyCubeGrid)g.O;
        return new BoundingBoxD(((Vector3D)o.Min - 0.5) * o.GridSize, ((Vector3D)o.Max + 0.5) * o.GridSize);
    }

    IEnumerable<P> On(P grid) { return Blocks.Where(b => ReferenceEquals(b.V["CubeGrid"], grid.O) && !b.Get<bool>("Closed")); }
    P At(P grid, Vector3I place) { return On(grid).FirstOrDefault(b => Vector3I.Max(place, Min(b)) == place && Vector3I.Min(place, Max(b)) == place); }

    /// <summary>The box of all cells of a grid as it stands now, for "do they overlap".</summary>
    public static MyOrientedBoundingBoxD Hull(P grid) { return new MyOrientedBoundingBoxD(Box(grid), ((IMyCubeGrid)grid.O).WorldMatrix); }

    /// <summary>The cells a block fills: V["Min"] and V["Max"], or the one cell of V["Position"] when nobody set them.</summary>
    public static Vector3I Min(P b) { return b.Get<Vector3I>(b.V.ContainsKey("Min") ? "Min" : "Position"); }
    public static Vector3I Max(P b) { return b.Get<Vector3I>(b.V.ContainsKey("Max") ? "Max" : "Position"); }

    /// <summary>A block of type T, working and switched on, on the grid of the ship unless "CubeGrid" says otherwise.
    /// kv: name of the property, value, name, value... Its WorldMatrix follows from "Position" and "Orientation".</summary>
    public P Add<T>(string name, params object[] kv) where T : IMyTerminalBlock
    {
        var p = new P(typeof(T));
        p.V["CustomName"] = name;
        p.V["CustomData"] = "";
        p.V["EntityId"] = _nextId++;
        p.V["OwnerId"] = 1L;
        p.V["CubeGrid"] = Grid.O;
        p.V["Position"] = new Vector3I(Blocks.Count, 0, 0);             // a cell of its own, all in one row: the box of the grid stays small
        p.V["Orientation"] = new MyBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
        p.V["IsFunctional"] = true;
        p.V["IsWorking"] = true;        // what is left when the block is whole and switched on: false = no power
        p.V["Enabled"] = true;
        for (int i = 0; i < kv.Length; i += 2) p.V[(string)kv[i]] = kv[i + 1];
        p.F["get_Min"] = a => Min(p);
        p.F["get_Max"] = a => Max(p);
        p.F["get_IsWorking"] = a => Working(p);
        p.F["get_WorldMatrix"] = a => Matrix(p);
        p.F["GetPosition"] = a => Matrix(p).Translation;
        p.F["get_WorldAABB"] = a => new BoundingBoxD(new Vector3D(-1.25), new Vector3D(1.25)).TransformSlow(Matrix(p));
        p.F["IsSameConstructAs"] = a => a[0] != null && ReferenceEquals(P.Of(a[0]).V["CubeGrid"], p.V["CubeGrid"]);
        p.F["HasLocalPlayerAccess"] = a => true;
        p.F["HasPlayerAccess"] = a => true;
        p.F["get_InventoryCount"] = a => _cargo.ContainsKey(p) ? _cargo[p].Length : 0;
        p.F["get_HasInventory"] = a => _cargo.ContainsKey(p);
        p.F["GetInventory"] = a => { int i = a.Length > 0 ? (int)a[0] : 0; return _cargo.ContainsKey(p) && i < _cargo[p].Length ? _cargo[p][i].Inv.O : null; };
        if (typeof(IMyShipController).IsAssignableFrom(typeof(T))) Controller(p);
        if (typeof(IMyThrust).IsAssignableFrom(typeof(T))) Thruster(p);
        if (typeof(IMyDoor).IsAssignableFrom(typeof(T))) Door(p);
        if (typeof(IMyLargeTurretBase).IsAssignableFrom(typeof(T))) Turret(p);
        if (typeof(IMyShipConnector).IsAssignableFrom(typeof(T))) Connector(p);
        if (typeof(IMyWarhead).IsAssignableFrom(typeof(T))) Warhead(p);
        if (typeof(IMyAssembler).IsAssignableFrom(typeof(T))) Assembler(p);
        if (typeof(IMySensorBlock).IsAssignableFrom(typeof(T))) Sensor(p);
        if (typeof(IMyOffensiveCombatBlock).IsAssignableFrom(typeof(T))) Offensive(p);
        if (typeof(IMyTextSurface).IsAssignableFrom(typeof(T))) Surface(p, new Vector2(512, 512), new Vector2(512, 512));
        Blocks.Add(p);
        return p;
    }

    /// <summary>The block is gone: GridTerminalSystem does not know it, the script sees Closed.</summary>
    public void Destroy(P block) { block.V["Closed"] = true; block.V["IsFunctional"] = false; }

    public static bool Working(P b) { return b.Get<bool>("IsWorking") && b.Get<bool>("Enabled") && b.Get<bool>("IsFunctional") && !b.Get<bool>("Closed"); }

    /// <summary>World matrix of a block; its place is the middle of the cells it fills.</summary>
    public static MatrixD Matrix(P b)
    {
        var o = b.Get<MyBlockOrientation>("Orientation");
        var grid = (IMyCubeGrid)b.V["CubeGrid"];
        var local = MatrixD.CreateWorld((Vector3D)(Min(b) + Max(b)) * (grid.GridSize / 2), Base6Directions.GetVector(o.Forward), Base6Directions.GetVector(o.Up));
        return local * grid.WorldMatrix;
    }

    /// <summary>BlockDefinition as in the game: Def("Thrust", "LargeBlockSmallHydrogenThrust").</summary>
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

    /// <summary>The queue of an assembler: a test may add to it, take from it, or finish it by hand.</summary>
    public List<KeyValuePair<MyDefinitionId, double>> Queue(P assembler) { return (List<KeyValuePair<MyDefinitionId, double>>)assembler.V["Queue"]; }

    // It can make the blueprints whose subtype is in V["Makes"] (a HashSet of string) and makes nothing by itself. Two inventories: 0 input, 1 output.
    // In the game (MyAssembler.UpdateAssembleMode) what is made stays in the output: it is pushed out only while that is more than 75 % full.
    void Assembler(P p)
    {
        var queue = new List<KeyValuePair<MyDefinitionId, double>>();
        p.V["Queue"] = queue;
        p.V["Makes"] = new HashSet<string>();
        p.V["Mode"] = MyAssemblerMode.Assembly;
        var cargo = GiveCargo(p, 4, 2);
        p.F["get_InputInventory"] = a => cargo[0].Inv.O;
        p.F["get_OutputInventory"] = a => cargo[1].Inv.O;
        p.F["CanUseBlueprint"] = a => ((HashSet<string>)p.V["Makes"]).Contains(((MyDefinitionId)a[0]).SubtypeName);
        p.F["AddQueueItem"] = a =>
        {
            var id = (MyDefinitionId)a[0];
            if (!((HashSet<string>)p.V["Makes"]).Contains(id.SubtypeName)) throw new NullReferenceException("the game does not check the blueprint");
            queue.Add(new KeyValuePair<MyDefinitionId, double>(id, a[1] is MyFixedPoint ? (double)(MyFixedPoint)a[1] : Convert.ToDouble(a[1])));
            return null;
        };
        p.F["GetQueue"] = a =>
        {
            var l = (List<MyProductionItem>)a[0];
            l.Clear();
            for (int i = 0; i < queue.Count; i++) l.Add(new MyProductionItem((uint)i + 1, queue[i].Key, (MyFixedPoint)queue[i].Value));
            return null;
        };
    }

    /// <summary>Gives a block count inventories. "CurrentVolume" of Inv does not follow the items (the API of the game would need its definitions): a test sets it.</summary>
    public Cargo[] GiveCargo(P block, double maxVolume = 1, int count = 1)
    {
        var all = new Cargo[count];
        for (int i = 0; i < count; i++)
        {
            var c = all[i] = new Cargo { Inv = new P(typeof(IMyInventory)) };
            c.Inv.V["MaxVolume"] = (MyFixedPoint)maxVolume;                 // m3
            c.Inv.V["CurrentVolume"] = (MyFixedPoint)0;
            c.Inv.V["Owner"] = block.O;
            c.Inv.V["CanPutItems"] = true;
            c.Inv.F["get_ItemCount"] = a => c.Items.Count;
            c.Inv.F["GetItemAt"] = a => (int)a[0] < c.Items.Count ? c.Items[(int)a[0]] : (MyInventoryItem?)null;
            c.Inv.F["GetItemAmount"] = a => c.Items.Where(x => x.Type == (MyItemType)a[0]).Aggregate((MyFixedPoint)0, (s, x) => s + x.Amount);
            c.Inv.F["FindItem"] = a => c.Items.Where(x => x.Type == (MyItemType)a[0]).Select(x => (MyInventoryItem?)x).FirstOrDefault();
            c.Inv.F["ContainItems"] = a => c.Items.Any(x => x.Type == (MyItemType)a[1] && x.Amount >= (MyFixedPoint)a[0]);
            c.Inv.F["GetItems"] = a => { Collect(c.Items.Cast<object>(), (IList)a[0], (Delegate)a[1], false); return null; };
            c.Inv.F["GetAcceptedItems"] = a => { Collect(c.Accepts.Cast<object>(), (IList)a[0], (Delegate)a[1], false); return null; };
            c.Inv.F["IsConnectedTo"] = a => true;
            c.Inv.F["CanTransferItemTo"] = a => c.Linked && Behind(a[0]).Linked;
            c.Inv.F["CanItemsBeAdded"] = a => c.Inv.Get<MyFixedPoint>("CurrentVolume") < c.Inv.Get<MyFixedPoint>("MaxVolume");
            c.Inv.F["TransferItemTo"] = a => Move(c, a);
        }
        return _cargo[block] = all;
    }

    public Cargo CargoOf(P block, int i = 0) { return _cargo[block][i]; }

    Cargo Behind(object inv) { return _cargo.Values.SelectMany(x => x).First(x => ReferenceEquals(x.Inv.O, inv)); }

    bool Move(Cargo from, object[] a)
    {
        if (!(a[1] is MyInventoryItem)) throw new NotSupportedException("World: only TransferItemTo(inventory, item, amount) is simulated");
        var to = Behind(a[0]);
        if (!from.Linked || !to.Linked) return false;
        var item = (MyInventoryItem)a[1];
        int i = from.Items.FindIndex(x => x.ItemId == item.ItemId);
        if (i < 0) return false;
        MyFixedPoint n = a[2] == null ? from.Items[i].Amount : MyFixedPoint.Min((MyFixedPoint)a[2], from.Items[i].Amount);
        double room = to.Room - to.Items.Sum(x => (double)x.Amount);
        if ((double)n > room) n = (MyFixedPoint)Math.Max(0, room);
        if (n <= 0) return true;                // as in the game: true says that it was tried, not that something fitted
        from.Add(item.Type, -n);
        to.Add(item.Type, n);
        return true;
    }

    // ------------------------------------------------------------ screens

    /// <summary>Gives a cockpit or a programmable block count screens; size: the visible part, texture: the whole.</summary>
    public void GiveScreens(P block, int count, Vector2 texture, Vector2 size) { GiveScreens(block, texture, Enumerable.Repeat(size, count).ToArray()); }

    /// <summary>The same with a visible part for each screen.</summary>
    public void GiveScreens(P block, Vector2 texture, params Vector2[] sizes)
    {
        var all = new P[sizes.Length];
        for (int i = 0; i < all.Length; i++) Surface(all[i] = new P(typeof(IMyTextSurface)), texture, sizes[i]);
        _screens[block] = all;
        block.F["get_SurfaceCount"] = a => all.Length;
        block.F["GetSurface"] = a => (int)a[0] < all.Length ? all[(int)a[0]].O : null;
    }

    /// <summary>A screen of GiveScreens. What is on it: V["Text"]; V["Sprites"] (List of MySprite) of the last frame. Count("WriteText"), Count("DrawFrame").</summary>
    public P Screen(P block, int i = 0) { return _screens[block][i]; }

    static void Surface(P s, Vector2 texture, Vector2 size)
    {
        s.V["TextureSize"] = texture;
        s.V["SurfaceSize"] = size;
        s.V["Text"] = "";
        s.V["Sprites"] = new List<MySprite>();
        s.F["WriteText"] = a => { s.V["Text"] = ((bool)a[1] ? s.Get<string>("Text") : "") + a[0]; return true; };
        s.F["GetText"] = a => s.V["Text"];
        // Not the font of the game: about right for its Monospace.
        s.F["MeasureStringInPixels"] = a =>
        {
            var lines = a[0].ToString().Split('\n');
            return new Vector2(lines.Max(l => l.Length) * 19.5f * (float)a[2], lines.Length * 28.8f * (float)a[2]);
        };
        s.F["DrawFrame"] = a => new MySpriteDrawFrame(f => { var c = f.ToCollection(); s.V["Sprites"] = c.Sprites == null ? new List<MySprite>() : c.Sprites.ToList(); });
    }

    // ------------------------------------------------------------ behaviour of some blocks

    void Controller(P p)
    {
        p.V["CanControlShip"] = true;
        p.V["ControlThrusters"] = true;
        // One switch for the whole ship, whichever controller it is asked through.
        p.V["DampenersOverride"] = true;
        p.F["get_DampenersOverride"] = a => Dampeners;
        p.F["set_DampenersOverride"] = a => { Dampeners = (bool)a[0]; return null; };
        p.F["GetNaturalGravity"] = a => Grav;
        p.F["GetTotalGravity"] = a => Grav;
        p.F["GetShipSpeed"] = a => Vel.Length();
        p.F["GetShipVelocities"] = a => new MyShipVelocities(Vel, Omega);
        p.F["CalculateShipMass"] = a => new MyShipMass((float)BaseMass, (float)Mass, (float)Mass);
        p.F["get_CenterOfMass"] = a => Pos;
        p.F["TryGetPlanetElevation"] = a => { a[1] = double.IsNaN(Altitude) ? 0 : Altitude; return !double.IsNaN(Altitude); };
    }

    // MaxThrust comes from Add; ThrustOverridePercentage (0..1) is what V keeps.
    void Thruster(P p)
    {
        p.V["ThrustOverridePercentage"] = 0f;
        // Cut to 0..1 and 0..max, as the game does.
        p.F["set_ThrustOverridePercentage"] = a => p.V["ThrustOverridePercentage"] = MathHelper.Clamp((float)a[0], 0f, 1f);
        p.F["get_MaxEffectiveThrust"] = a => (float)Effective(p);
        p.F["get_ThrustOverride"] = a => p.Get<float>("ThrustOverridePercentage") * p.Get<float>("MaxThrust");
        p.F["set_ThrustOverride"] = a => p.V["ThrustOverridePercentage"] = MathHelper.Clamp((float)a[0] / p.Get<float>("MaxThrust"), 0f, 1f);
        p.F["get_CurrentThrust"] = a => (float)(Working(p) ? Effective(p) * p.Get<float>("ThrustOverridePercentage") : 0);
        p.F["get_CurrentThrustPercentage"] = a => Working(p) ? p.Get<float>("ThrustOverridePercentage") * 100 : 0f;
    }

    double Effective(P p)
    {
        bool hydrogen = p.V.ContainsKey("BlockDefinition") && p.Get<SerializableDefinitionId>("BlockDefinition").SubtypeName.Contains("Hydrogen");
        return p.Get<float>("MaxThrust") * (hydrogen ? 1 : IonEff);
    }

    // Of the terminal properties only the range slider of a turret, for its maximum: V["MaxRange"].
    static void Turret(P p)
    {
        var range = new P(typeof(ITerminalProperty<float>));
        range.F["GetMaximum"] = a => p.V.ContainsKey("MaxRange") ? p.Get<float>("MaxRange") : 800f;
        p.F["GetProperty"] = a => (string)a[0] == "Range" ? range.O : null;
        // As in the game: a target is what GetTargetedEntity, set by a test, tells about.
        p.F["get_HasTarget"] = a => p.F.ContainsKey("GetTargetedEntity") && !((MyDetectedEntityInfo)p.F["GetTargetedEntity"](null)).IsEmpty();
    }

    // Locks to V["Near"] (the mock of another connector, set by a test: the port in reach of the magnet) and lets go.
    static void Connector(P p)
    {
        p.V["Status"] = MyShipConnectorStatus.Unconnected;
        p.F["get_Status"] = a => p.Get<bool>("Locked") ? MyShipConnectorStatus.Connected
            : p.V.ContainsKey("Near") && p.V["Near"] != null && p.Get<bool>("Enabled") ? MyShipConnectorStatus.Connectable : MyShipConnectorStatus.Unconnected;
        p.F["get_OtherConnector"] = a => p.V.ContainsKey("Near") && p.V["Near"] != null && (p.Get<bool>("Locked") || p.Get<bool>("Enabled")) ? ((P)p.V["Near"]).O : null;
        p.F["get_IsConnected"] = a => p.Get<bool>("Locked");
        p.F["Connect"] = a => { if (p.V.ContainsKey("Near") && p.V["Near"] != null && p.Get<bool>("Enabled")) p.V["Locked"] = true; return null; };
        // Let go it is out of reach at once: the script switches the magnet off and flies away, and nothing here moves the port after it.
        p.F["Disconnect"] = a => { var o = p.V.ContainsKey("Near") ? (P)p.V["Near"] : null; if (o != null) { o.V["Near"] = null; o.V["Locked"] = false; } p.V["Near"] = null; p.V["Locked"] = false; return null; };
        p.F["ToggleConnect"] = a => { p.V["Locked"] = !p.Get<bool>("Locked") && p.V.ContainsKey("Near") && p.V["Near"] != null; return null; };
    }

    /// <summary>Locks the connector to a port of another grid, as a player would with P; port = null: apart and out of reach.</summary>
    public static void Lock(P connector, P port)
    {
        connector.V["Near"] = port;
        connector.V["Locked"] = port != null;
        if (port != null) { port.V["Near"] = connector; port.V["Locked"] = true; }
    }

    // Counts down by flags only: Count("Detonate") tells whether it went off.
    static void Warhead(P p)
    {
        p.V["DetonationTime"] = 10f;
        p.F["StartCountdown"] = a => { p.V["IsCountingDown"] = true; return true; };
        p.F["StopCountdown"] = a => { p.V["IsCountingDown"] = false; return true; };
        p.F["Detonate"] = a => { p.V["Detonated"] = true; return null; };
    }

    // What it sees: V["Seen"], a List of MyDetectedEntityInfo that a test fills.
    static void Sensor(P p)
    {
        p.V["MaxRange"] = 50f;
        p.V["Seen"] = new List<MyDetectedEntityInfo>();
        p.F["DetectedEntities"] = a => { var l = (List<MyDetectedEntityInfo>)a[0]; l.Clear(); l.AddRange((List<MyDetectedEntityInfo>)p.V["Seen"]); return null; };
    }

    /// <summary>The search part of an AI Offensive block: V["FoundEnemyId"] (a long, or null = nobody), V["TargetingLockOptions"].</summary>
    public P Search(P offensive) { return _search[offensive]; }
    readonly Dictionary<P, P> _search = new Dictionary<P, P>();

    // No attack patterns: the script takes what the search part says.
    void Offensive(P p)
    {
        var s = _search[p] = new P(typeof(IMySearchEnemyComponent));
        s.V["FoundEnemyId"] = null;
        s.V["TargetingLockOptions"] = MyGridTargetingRelationFiltering.Enemy;
        p.F["get_SearchEnemyComponent"] = a => s.O;
    }

    // Opens and closes at once.
    static void Door(P p)
    {
        Action<bool> set = open => { p.V["Status"] = open ? DoorStatus.Open : DoorStatus.Closed; p.V["OpenRatio"] = open ? 1f : 0f; };
        set(false);
        p.F["OpenDoor"] = a => { set(true); return null; };
        p.F["CloseDoor"] = a => { set(false); return null; };
        p.F["ToggleDoor"] = a => { set(p.Get<float>("OpenRatio") <= 0); return null; };
    }

    // ------------------------------------------------------------ programmable blocks

    /// <summary>Puts the script into a programmable block and compiles it, like Recompile in the game. A second Boot of the same block replaces the script.</summary>
    public ScriptingClass.Program Boot(P pb, string storage = "") { return (ScriptingClass.Program)Boot(pb, typeof(ScriptingClass.Program), storage); }

    /// <summary>The same with another script: the class of its program.</summary>
    public MyGridProgram Boot(P pb, Type script, string storage = "")
    {
        _cpus.RemoveAll(c => c.Pb == pb);
        var cpu = new Cpu { Pb = pb, Runtime = new P(typeof(IMyGridProgramRuntimeInfo)) };
        cpu.Runtime.V["MaxInstructionCount"] = 50000;
        cpu.Runtime.V["LastRunTimeMs"] = 0.1;
        cpu.Prog = (MyGridProgram)FormatterServices.GetUninitializedObject(script);
        cpu.Main = (Action<string, UpdateType>)Delegate.CreateDelegate(typeof(Action<string, UpdateType>), cpu.Prog, script.GetMethod("Main", new[] { typeof(string), typeof(UpdateType) }));
        var igc = Igc(cpu);
        // The game fills these before the constructor of the script runs: so do we.
        var parts = new Dictionary<Type, object>
        {
            { typeof(IMyGridTerminalSystem), _terminal.O },
            { typeof(IMyProgrammableBlock), pb.O },
            { typeof(IMyGridProgramRuntimeInfo), cpu.Runtime.O },
            { typeof(IMyGridProgramWorldInfo), new P(typeof(IMyGridProgramWorldInfo)).O },
            { typeof(Action<string>), (Action<string>)(s => cpu.Echo += s + "\n") },
            { typeof(Func<IMyIntergridCommunicationSystem>), (Func<IMyIntergridCommunicationSystem>)(() => (IMyIntergridCommunicationSystem)igc.O) },
            { typeof(string), storage },
        };
        foreach (var f in typeof(MyGridProgram).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            object part;
            if (parts.TryGetValue(f.FieldType, out part)) f.SetValue(cpu.Prog, part);
        }
        _cpus.Add(cpu);
        try { script.GetConstructor(Type.EmptyTypes).Invoke(cpu.Prog, null); }
        catch (TargetInvocationException e) { cpu.Halted = true; ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        return cpu.Prog;
    }

    /// <summary>One Update10: delivers the messages of the step before, runs Main of every programmable block that works, then moves the ship.
    /// arg goes to one block only: to, or the first one of the ship. An exception of a script comes out here, and the game would not run that script again: neither do we.</summary>
    public void Tick(string arg = "", P to = null)
    {
        Time += Dt;
        if (Before != null) Before();
        Deliver();
        foreach (var cpu in _cpus.ToList())
        {
            string mine = cpu.Pb == (to ?? _cpus.First(c => ReferenceEquals(c.Pb.V["CubeGrid"], Grid.O)).Pb) ? arg : "";
            if (cpu.Halted || !Working(cpu.Pb)) continue;
            // Update1 runs every step as well (a step is 1/6 s, not 1/60); Update100 alone every tenth step.
            var freq = cpu.Runtime.Get<UpdateFrequency>("UpdateFrequency");
            bool update = (freq & (UpdateFrequency.Update1 | UpdateFrequency.Update10)) != 0
                || (freq & UpdateFrequency.Update100) != 0 && (double.IsNaN(cpu.LastRun) || Time - cpu.LastRun > 10 * Dt - 1e-6);
            if (!update && mine.Length == 0) continue;
            cpu.Runtime.V["TimeSinceLastRun"] = TimeSpan.FromSeconds(double.IsNaN(cpu.LastRun) ? 0 : Time - cpu.LastRun);
            cpu.LastRun = Time;
            cpu.Echo = "";
            try { cpu.Main(mine, (update ? UpdateType.Update10 : 0) | (mine.Length > 0 ? UpdateType.Terminal : 0)); }
            catch { cpu.Halted = true; throw; }
        }
        // Locked to a port the ship is one body with the base, and the bases here stand still.
        if (Blocks.Any(b => ReferenceEquals(b.V["CubeGrid"], Grid.O) && b.O is IMyShipConnector && b.Get<bool>("Locked"))) { Vel = Omega = Vector3D.Zero; return; }
        for (int i = 0; i < Substeps; i++) Move(Dt / Substeps);
    }

    public void Sec(double s) { for (int i = 0, n = (int)Math.Round(s / Dt); i < n; i++) Tick(); }

    /// <summary>Stops the script of a block that otherwise works (as after an error in it), or lets it go on.</summary>
    public void Halt(P pb, bool on = true) { _cpus.First(c => c.Pb == pb).Halted = on; }

    /// <summary>What the script wrote with Echo in its last run.</summary>
    public string Echo(P pb) { return _cpus.First(c => c.Pb == pb).Echo; }
    /// <summary>What the script has in Storage now.</summary>
    public static string StorageOf(ScriptingClass.Program prog)
    {
        return (string)typeof(MyGridProgram).GetProperty("Storage", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(prog);
    }

    /// <summary>The runtime info mock of one programmable block.</summary>
    public P RuntimeOf(P pb) { return _cpus.First(c => c.Pb == pb).Runtime; }

    /// <summary>All writes to block properties by scripts so far.</summary>
    public int Writes() { return Blocks.Sum(b => b.Writes); }

    /// <summary>How many times the scripts asked GridTerminalSystem for blocks, all searches together.
    /// GetBlockWithId is not one: the game looks that one block up by its id.</summary>
    public int Searches() { return _terminal.Calls.Where(c => c.Key != "GetBlockWithId").Sum(c => c.Value); }

    /// <summary>A private field of the script.</summary>
    public static T Fld<T>(object prog, string field) { return (T)Field(prog, field).GetValue(prog); }
    public static void Set(object prog, string field, object v) { Field(prog, field).SetValue(prog, v); }

    static FieldInfo Field(object prog, string name)
    {
        var f = prog.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        if (f == null) throw new MissingFieldException("Program", name);
        return f;
    }

    P Terminal()
    {
        var t = new P(typeof(IMyGridTerminalSystem));
        Func<IEnumerable<P>> there = () => Blocks.Where(b => !b.Get<bool>("Closed"));
        t.F["GetBlocks"] = a => { Collect(there().Select(b => b.O), (IList)a[0], null, true); return null; };
        t.F["GetBlocksOfType"] = a => { Collect(there().Select(b => b.O), (IList)a[0], (Delegate)a[1], true); return null; };
        t.F["SearchBlocksOfName"] = a => { Collect(there().Where(b => b.Get<string>("CustomName").Contains((string)a[0])).Select(b => b.O), (IList)a[1], (Delegate)a[2], true); return null; };
        t.F["GetBlockWithName"] = a => there().Where(b => b.Get<string>("CustomName") == (string)a[0]).Select(b => b.O).FirstOrDefault();
        t.F["GetBlockWithId"] = a => there().Where(b => b.Get<long>("EntityId") == (long)a[0]).Select(b => b.O).FirstOrDefault();
        t.F["CanAccess"] = a => true;
        return t;
    }

    // Fills a List<T> of the script with what is a T and passes the filter. A null list: only the filter runs, as in the game.
    static void Collect(IEnumerable<object> from, IList list, Delegate filter, bool clear)
    {
        if (list == null && filter == null) return;
        Type type = list != null ? list.GetType().GetGenericArguments()[0] : filter.GetType().GetGenericArguments()[0];
        if (list != null && clear) list.Clear();
        foreach (object o in from.ToList())
        {
            if (!type.IsInstanceOfType(o)) continue;
            try { if (filter != null && !(bool)filter.DynamicInvoke(o)) continue; }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
            if (list != null) list.Add(o);
        }
    }

    // ------------------------------------------------------------ messages (IGC). Message callbacks are not simulated.

    /// <summary>A message from outside (a drone, a base): to one programmable block, or with to = 0 to every listener. Arrives in the next Tick.</summary>
    public void Send(long from, long to, string tag, object data)
    {
        _air.Add(new KeyValuePair<Sent, long>(new Sent { From = from, To = to, Tag = tag, Data = data, Distance = TransmissionDistance.AntennaRelay, Time = Time }, to));
    }

    void Deliver()
    {
        var now = _air.ToList();
        _air.Clear();
        if (IgcDead) return;
        foreach (var m in now)
        {
            var s = m.Key;
            var msg = new MyIGCMessage(s.Data, s.Tag, s.From);
            var from = _cpus.FirstOrDefault(c => c.Id == s.From);
            foreach (var c in _cpus)
            {
                bool near = from != null && ReferenceEquals(from.Pb.V["CubeGrid"], c.Pb.V["CubeGrid"]);
                if (c.Id == s.From || !near && (s.Distance != TransmissionDistance.AntennaRelay || Hears != null && !Hears(s.From, c.Id))) continue;
                if (m.Value == c.Id) c.Unicast.Enqueue(msg);
                else if (m.Value == 0 && c.Broadcast.ContainsKey(s.Tag)) c.Broadcast[s.Tag].Enqueue(msg);
            }
        }
    }

    P Igc(Cpu cpu)
    {
        var igc = new P(typeof(IMyIntergridCommunicationSystem));
        var unicast = Listener(typeof(IMyUnicastListener), cpu.Unicast);
        Func<long, bool> reach = id => (Reachable.Contains(id) || _cpus.Any(c => c.Id == id && Working(c.Pb))) && (Hears == null || Hears(cpu.Id, id));
        Action<long, string, object, TransmissionDistance> send = (to, tag, data, far) =>
        {
            var s = new Sent { From = cpu.Id, To = to, Tag = tag, Data = data, Distance = far, Time = Time };
            Sent.Add(s);
            _air.Add(new KeyValuePair<Sent, long>(s, to));
        };
        igc.F["get_Me"] = a => cpu.Id;
        igc.F["get_UnicastListener"] = a => unicast.O;
        igc.F["IsEndpointReachable"] = a => reach((long)a[0]);
        igc.F["RegisterBroadcastListener"] = a =>
        {
            string tag = (string)a[0];
            object l;
            if (cpu.Listeners.TryGetValue(tag, out l)) { P.Of(l).V["IsActive"] = true; }
            else
            {
                var p = Listener(typeof(IMyBroadcastListener), cpu.Broadcast[tag] = new Queue<MyIGCMessage>());
                p.V["Tag"] = tag;
                p.V["IsActive"] = true;
                l = cpu.Listeners[tag] = p.O;
            }
            return l;
        };
        igc.F["DisableBroadcastListener"] = a =>
        {
            var p = P.Of(a[0]);
            p.V["IsActive"] = false;
            cpu.Broadcast.Remove(p.Get<string>("Tag"));
            cpu.Listeners.Remove(p.Get<string>("Tag"));
            return null;
        };
        igc.F["GetBroadcastListeners"] = a => { Collect(cpu.Listeners.Values, (IList)a[0], (Delegate)a[1], true); return null; };
        igc.F["SendBroadcastMessage"] = a => { send(0, (string)a[0], a[1], (TransmissionDistance)a[2]); return null; };
        igc.F["SendUnicastMessage"] = a =>
        {
            if (!reach((long)a[0])) return false;
            send((long)a[0], (string)a[1], a[2], TransmissionDistance.AntennaRelay);
            return true;
        };
        return igc;
    }

    static P Listener(Type type, Queue<MyIGCMessage> queue)
    {
        var l = new P(type);
        l.V["MaxWaitingMessages"] = 25;
        l.F["get_HasPendingMessage"] = a => queue.Count > 0;
        l.F["AcceptMessage"] = a => queue.Count > 0 ? queue.Dequeue() : default(MyIGCMessage);
        return l;
    }

    // ------------------------------------------------------------ flight

    void Move(double dt)
    {
        var mine = Blocks.Where(b => ReferenceEquals(b.V["CubeGrid"], Grid.O) && Working(b)).ToList();
        if (!Hover)
        {
            Vector3D force = Vector3D.Zero;
            foreach (var t in mine.Where(b => b.O is IMyThrust))        // the flame goes Forward, the ship the other way
                force += Matrix(t).Backward * Effective(t) * t.Get<float>("ThrustOverridePercentage");
            force += Free(mine, dt);
            Vel += (Grav + force / Mass) * dt;
        }
        Turn(mine, dt);
        Vector3D place = Pos + Vel * dt;
        double w = Omega.Length();
        if (w > 1e-9) W = MatrixD.Orthogonalize(W * MatrixD.CreateFromAxisAngle(Omega / w, w * dt));
        Pos = place;
    }

    // Thrusters without an override: the keys of whoever sits at the controls (V["MoveIndicator"]: x right, y up, z back), and the dampeners against the speed on the other axes.
    // As in the game: any override above zero, however small, takes a thruster away from both (MyThrust.IsOverridden).
    Vector3D Free(List<P> mine, double dt)
    {
        var seat = mine.FirstOrDefault(b => b.O is IMyShipController && b.Get<bool>("IsUnderControl"));
        Vector3D keys = seat == null ? Vector3D.Zero : Vector3D.TransformNormal((Vector3D)seat.Get<Vector3>("MoveIndicator"), Matrix(seat)), sum = Vector3D.Zero;
        if (keys == Vector3D.Zero && (!Dampeners || Vel == Vector3D.Zero)) return sum;
        var free = mine.Where(b => b.O is IMyThrust && b.Get<float>("ThrustOverridePercentage") <= 0).Select(t => new { Push = Matrix(t).Backward, Force = Effective(t) }).ToList();
        foreach (var axis in new[] { W.Right, W.Left, W.Up, W.Down, W.Backward, W.Forward })
        {
            double most = free.Where(t => Vector3D.Dot(t.Push, axis) > 0.7).Sum(t => t.Force), key = Vector3D.Dot(keys, axis), slip = -Vector3D.Dot(Vel, axis);
            if (Math.Abs(key) > 0.01) sum += axis * (most * MathHelper.Clamp(key, 0, 1));
            else if (Dampeners && slip > 0) sum += axis * Math.Min(most, slip * Mass / dt);
        }
        return sum;
    }

    /// <summary>What a sensor or the game tells about somebody or something at a place.</summary>
    public static MyDetectedEntityInfo Seen(Vector3D at, MyRelationsBetweenPlayerAndBlock relation, MyDetectedEntityType type = MyDetectedEntityType.CharacterHuman)
    {
        return new MyDetectedEntityInfo(777, "x", type, null, MatrixD.Identity, Vector3.Zero, relation, new BoundingBoxD(at - 0.9, at + 0.9), 0);
    }

    // Gyroscopes with an override turn the ship to the speed they are set to; otherwise the pilot turns it, and with the mouse at rest it stops.
    void Turn(List<P> mine, double dt)
    {
        var gyros = mine.Where(b => b.O is IMyGyro).ToList();
        if (gyros.Count == 0) return;
        double most = GyroTorque * gyros.Sum(g => g.Get<float>("GyroPower")) / (Mass * InertiaPerKg);     // rad/s2
        var set = gyros.Where(g => g.Get<bool>("GyroOverride")).ToList();
        Vector3D acc;
        if (set.Count > 0)
        {
            Vector3D want = Vector3D.Zero;
            // The signs of an override are the reverse of the axes of the block (seen in the game, src/OrbitDrone).
            foreach (var g in set) want -= Vector3D.TransformNormal(new Vector3D(g.Get<float>("Pitch"), g.Get<float>("Yaw"), g.Get<float>("Roll")), Matrix(g));
            acc = (want / set.Count - Omega) * 5;
        }
        else
        {
            var seat = mine.FirstOrDefault(b => b.O is IMyShipController && b.Get<bool>("IsUnderControl"));
            Vector2 mouse = seat == null ? Vector2.Zero : seat.Get<Vector2>("RotationIndicator");
            float roll = seat == null ? 0 : seat.Get<float>("RollIndicator");
            var stick = new Vector3D(-mouse.X, -mouse.Y, -roll);        // mouse down: nose down; right: to the right; roll +: clockwise
            if (stick.Length() > 1) stick.Normalize();
            acc = stick.Length() > 0 ? Vector3D.TransformNormal(stick, Matrix(seat)) * most : -Omega / dt;
        }
        double a = acc.Length();
        if (a > most) acc *= most / a;
        Omega += acc * dt;
    }
}
