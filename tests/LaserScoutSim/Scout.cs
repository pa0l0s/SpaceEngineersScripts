using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Dir = VRageMath.Base6Directions.Direction;

/// <summary>The blocks of the blueprint LaserScoutDroneS_1 that the script looks for, turned as they are there, with its world: a station with a port,
/// the radio of TrafficControl (ports and laser), asteroids for the camera, and laser antennas that see the base only from their own side of the hull.</summary>
public class Scout
{
    public readonly World W = new World();
    public readonly P Pb, Rc, Con, Battery, Radio, Beacon, Def, Move, Ctc, Eye, Gimbal, Sensor, Box;
    public readonly List<P> Small = new List<P>();         // the containers beside the turrets
    public readonly List<P> Lasers = new List<P>(), Turrets = new List<P>(), Gyros = new List<P>(), Reactors = new List<P>(), Thrusters = new List<P>();
    public readonly List<P> Eyes = new List<P>();          // the other five at the nose
    public readonly P Search = new P(typeof(IMySearchEnemyComponent)), BaseGrid, Port, BaseLaser, Store;
    public readonly Cargo Stock;
    public Vector3D Centre = new Vector3D(20000, 0, 0);
    public const double Radius = 100;
    public const long BaseId = 900001;
    public bool BaseRadio = true, BaseLaserOn = true, AiWorks = true, Busy, Mute;       // Mute: her script says nothing about the laser
    public Func<P, bool> Shadow = a => false;    // what else hides the base from an antenna
    public double Hidden;                       // s (W.Time) until which something stands between the drone and the base
    public readonly List<BoundingSphereD> Stones = new List<BoundingSphereD>();
    public ScriptingClass.Program Prog;
    public double Linked, Flown, MaxRadio, NearestStone = 1e9;       // s with a laser link and s in flight since Count0(); the widest radio
    readonly Dictionary<P, double> _aimT = new Dictionary<P, double>();
    int _heard;

    static MyBlockOrientation O(Dir f, Dir u) { return new MyBlockOrientation(f, u); }

    public Scout()
    {
        W.Grid.V["CustomName"] = "LaserScoutDroneS"; W.Mass = 8000; W.BaseMass = 7000;
        Pb = W.Add<IMyProgrammableBlock>("Programmable Block");
        W.GiveScreens(Pb, 1, new Vector2(512, 512), new Vector2(512, 320));
        Rc = W.Add<IMyRemoteControl>("Remote Control");
        Con = W.Add<IMyShipConnector>("Connector", "Orientation", O(Dir.Backward, Dir.Up), "BlockDefinition", World.Def("ShipConnector", "ConnectorMedium"));
        for (int i = 0; i < 2; i++) Gyros.Add(W.Add<IMyGyro>("Gyroscope " + (i + 1)));
        Battery = W.Add<IMyBatteryBlock>("Battery", "MaxStoredPower", 1f, "CurrentStoredPower", 1f);
        for (int i = 0; i < 2; i++) { var r = W.Add<IMyReactor>("Small Reactor " + (i + 1)); Reactors.Add(r); W.GiveCargo(r); W.CargoOf(r).Add("Ingot", "Uranium", 5); }
        Radio = W.Add<IMyRadioAntenna>("Antenna", "Radius", 5000f, "EnableBroadcasting", true);
        Beacon = W.Add<IMyBeacon>("Beacon", "Radius", 20000f);
        foreach (var u in new[] { Dir.Up, Dir.Down }) Lasers.Add(Laser(W.Add<IMyLaserAntenna>("Laser Antenna", "Orientation", O(Dir.Forward, u), "Range", 50000f)));
        foreach (var u in new[] { Dir.Left, Dir.Right }) { var t = W.Add<IMyLargeMissileTurret>("Assault Cannon Turret", "Orientation", O(Dir.Forward, u)); Turrets.Add(t); Gun(t); }
        Def = W.Add<IMyDefensiveCombatBlock>("AI Defensive (Combat)"); Behaviour(Def);
        Def.F["get_SearchEnemyComponent"] = a => Search.O;
        Search.V["FoundEnemyId"] = null; Search.V["TargetingLockOptions"] = MyGridTargetingRelationFiltering.Enemy | MyGridTargetingRelationFiltering.Neutral;
        Move = W.Add<IMyFlightMovementBlock>("AI Flight (Move)"); Behaviour(Move);
        Def.F["get_IsFleeing"] = a => AiWorks && Search.V["FoundEnemyId"] != null && World.Working(Move) && Move.Get<bool>("On");
        Ctc = W.Add<IMyTurretControlBlock>("Custom Turret Controller"); Range(Ctc);
        Eye = Camera(W.Add<IMyCameraBlock>("Camera"));
        for (int i = 2; i < 7; i++) Eyes.Add(Camera(W.Add<IMyCameraBlock>("Camera " + i)));
        Gimbal = Camera(W.Add<IMyCameraBlock>("Camera s", "CubeGrid", W.Grid.O, "Orientation", O(Dir.Left, Dir.Forward)));
        Sensor = W.Add<IMySensorBlock>("Sensor");
        Sensor.F["DetectedEntities"] = a =>
        {
            var l = (List<MyDetectedEntityInfo>)a[0]; l.Clear();
            for (int i = 0; Sensor.Get<bool>("DetectAsteroids") && i < Stones.Count; i++) if (Vector3D.Distance(W.Pos, Stones[i].Center) < Stones[i].Radius + 50) l.Add(Rock(i, null));
            return null;
        };
        Box = W.Add<IMyCargoContainer>("Medium Cargo Container"); Hold(Box, 1);
        for (int i = 0; i < 2; i++) { var b = W.Add<IMyCargoContainer>("Small Cargo Container"); Small.Add(b); Hold(b, 0.61); }
        foreach (Dir d in Base6Directions.EnumDirections)
            for (int i = 0; i < 4; i++)
                Thrusters.Add(W.Add<IMyThrust>("Ion Thruster", "MaxThrust", 14400f, "Orientation", O(Base6Directions.GetFlippedDirection(d), Base6Directions.GetPerpendicular(d)),
                    "BlockDefinition", World.Def("Thrust", "SmallBlockSmallModularThruster")));
        BaseGrid = W.NewGrid("Base", () => MatrixD.CreateTranslation(Centre), true); BaseGrid.V["IsStatic"] = true;
        Port = W.Add<IMyShipConnector>("Port", "CubeGrid", BaseGrid.O, "Position", new Vector3I(40, 0, 0), "Orientation", O(Dir.Right, Dir.Up), "BlockDefinition", World.Def("ShipConnector", "Connector"));
        BaseLaser = W.Add<IMyLaserAntenna>("Base Laser", "CubeGrid", BaseGrid.O, "Position", new Vector3I(0, 20, 0));
        Store = W.Add<IMyCargoContainer>("Base Cargo", "CubeGrid", BaseGrid.O, "Position", new Vector3I(0, 0, 0));
        Stock = W.GiveCargo(Store, 100)[0];
        Stock.Add("Ingot", "Uranium", 100); Stock.Add("AmmoMagazine", "MediumCalibreAmmo", 100);
    }

    static P Laser(P a)
    {
        a.V["Status"] = MyLaserAntennaStatus.Idle;
        a.F["SetTargetCoords"] = x => { a.V["Goal"] = x[0]; var g = ((string)x[0]).Split(':'); var c = System.Globalization.CultureInfo.InvariantCulture; a.V["TargetCoords"] = new Vector3D(double.Parse(g[2], c), double.Parse(g[3], c), double.Parse(g[4], c)); return null; };
        a.F["Connect"] = x => { a.V["Status"] = MyLaserAntennaStatus.Connecting; return null; };
        a.F["GetActionWithName"] = x => { var act = new P(typeof(ITerminalAction)); act.F["Apply"] = y => { a.V["Status"] = MyLaserAntennaStatus.Idle; return null; }; return act.O; };
        return a;
    }

    static void Range(P t) { var r = new P(typeof(ITerminalProperty<float>)); r.F["GetMaximum"] = a => 600f; t.F["GetProperty"] = a => (string)a[0] == "Range" ? r.O : null; }

    // Shells take 30 l, everything else 1 l.
    void Hold(P b, double room)
    {
        var c = W.GiveCargo(b, room)[0];
        c.Inv.F["get_CurrentVolume"] = a => (MyFixedPoint)c.Items.Sum(i => (double)i.Amount * (i.Type == Ammo ? 0.03 : 0.001));
    }

    void Gun(P t)
    {
        Range(t);
        var c = W.GiveCargo(t, 0.09)[0];
        c.Accepts.Add(Ammo); c.Add(Ammo, 3);
        c.Inv.F["get_CurrentVolume"] = a => (MyFixedPoint)(c.Amount("MediumCalibreAmmo") * 0.03);
        t.F["get_HasTarget"] = a => t.V.ContainsKey("Sees");
        t.F["GetTargetedEntity"] = a => t.V.ContainsKey("Sees") ? t.V["Sees"] : new MyDetectedEntityInfo();
    }
    public static MyItemType Ammo { get { return new MyItemType("MyObjectBuilder_AmmoMagazine", "MediumCalibreAmmo"); } }

    static void Behaviour(P b)
    {
        var p = new P(typeof(ITerminalProperty<bool>));
        p.F["GetValue"] = a => b.Get<bool>("On"); p.F["SetValue"] = a => { b.V["On"] = a[1]; return null; };
        var any = new Dictionary<string, P>();
        foreach (string n in new[] { "EvasiveManeuvers" }) { string k = n; var q = any[k] = new P(typeof(ITerminalProperty<bool>)); q.F["SetValue"] = a => { b.V[k] = a[1]; return null; }; }
        var l = any["FleeMode"] = new P(typeof(ITerminalProperty<long>)); l.F["SetValue"] = a => { b.V["FleeMode"] = a[1]; return null; };
        var f = any["FleeDistance"] = new P(typeof(ITerminalProperty<float>)); f.F["SetValue"] = a => { b.V["FleeDistance"] = a[1]; return null; };
        b.F["GetProperty"] = a => (string)a[0] == "ActivateBehavior" ? p.O : any.ContainsKey((string)a[0]) ? any[(string)a[0]].O : null;
    }

    MyDetectedEntityInfo Rock(int i, Vector3D? hit)
    {
        var box = new BoundingBoxD(Stones[i].Center - Stones[i].Radius * 1.5, Stones[i].Center + Stones[i].Radius * 1.5);
        return new MyDetectedEntityInfo(7000 + i, "Asteroid", MyDetectedEntityType.Asteroid, hit, MatrixD.Identity, Vector3.Zero, MyRelationsBetweenPlayerAndBlock.NoOwnership, box, 0);
    }

    P Camera(P c)
    {
        c.V["RaycastDistanceLimit"] = -1.0; c.V["RaycastConeLimit"] = 45f; c.V["Charge"] = 0.0;
        c.F["get_AvailableScanRange"] = a => c.Get<double>("Charge");
        Func<object[], bool> can = a =>
        {
            Vector3D d = (Vector3D)a[0] - World.Matrix(c).Translation;
            return d.Length() <= c.Get<double>("Charge") && Vector3D.Dot(Vector3D.Normalize(d), World.Matrix(c).Forward) > 0.71;
        };
        c.F["CanScan"] = a => can(a);
        c.F["Raycast"] = a =>
        {
            if (!can(a)) return new MyDetectedEntityInfo();
            Vector3D from = World.Matrix(c).Translation, d = (Vector3D)a[0] - from; double l = d.Length();
            c.V["Charge"] = c.Get<double>("Charge") - l;
            for (int i = 0; i < Stones.Count; i++)
            {
                double? hit = new RayD(from, d / l).Intersects(Stones[i]);
                if (!hit.HasValue || hit.Value > l) continue;
                return Rock(i, from + d / l * hit.Value);
            }
            return new MyDetectedEntityInfo();
        };
        return c;
    }

    public static MyDetectedEntityInfo Ship(long id, Vector3D at, MyRelationsBetweenPlayerAndBlock who, string name = "Zly")
    { return new MyDetectedEntityInfo(id, name, MyDetectedEntityType.LargeGrid, null, MatrixD.CreateTranslation(at), Vector3.Zero, who, new BoundingBoxD(at - 20, at + 20), 0); }

    public Scout Boot(string storage = "") { Prog = W.Boot(Pb, storage); return this; }
    public string Storage { get { return World.StorageOf(Prog); } }
    public string State { get { return World.Fld<object>(Prog, "_st").ToString(); } }
    public string Panel { get { return World.Fld<string>(Prog, "_panel"); } }
    public T F<T>(string f) { return World.Fld<T>(Prog, f); }
    public void Data(string t) { Pb.V["CustomData"] = t; }
    public double ToBase { get { return Vector3D.Distance(W.Pos, Centre); } }
    public bool Linked1 { get { return Lasers.Any(Up); } }
    static bool Up(P a) { return a.Get<MyLaserAntennaStatus>("Status") == MyLaserAntennaStatus.Connected; }
    public List<Sent> Kind(string k) { return W.Sent.Where(s => s.Tag == "SWFNet" && s.From == Pb.Get<long>("EntityId") && ((MyTuple<long, long, string, string>)s.Data).Item3 == k).ToList(); }
    public static string Text(Sent s) { return ((MyTuple<long, long, string, string>)s.Data).Item4; }

    public void SitIn()
    {
        MatrixD pm = World.Matrix(Port);
        W.W = MatrixD.CreateWorld(Vector3D.Zero, pm.Forward, pm.Up); W.Vel = W.Omega = Vector3D.Zero;
        W.Pos = pm.Translation + pm.Forward * 1.25 - (World.Matrix(Con).Translation - pm.Forward * 0.25);
        World.Lock(Con, Port);
    }

    bool Sees(P a)
    {
        var m = World.Matrix(a);
        // The head stands on its own side of the hull: it sees past the horizon a little.
        return W.Time >= Hidden && !Shadow(a) && BaseLaserOn && Vector3D.Dot(m.Up, Vector3D.Normalize(World.Matrix(BaseLaser).Translation - m.Translation)) > -0.15
            && Vector3D.Distance(m.Translation, World.Matrix(BaseLaser).Translation) < a.Get<float>("Range");
    }

    public void Count0() { Linked = Flown = MaxRadio = 0; NearestStone = 1e9; }

    public void Step(string arg = "")
    {
        foreach (var c in Eyes.Concat(new[] { Eye, Gimbal })) c.V["Charge"] = c.Get<double>("Charge") + 2000 * World.Dt;
        // Lasers: the link stands 2 s after the antenna was aimed at the one of the base.
        foreach (var a in Lasers)
        {
            var st = a.Get<MyLaserAntennaStatus>("Status");
            if (st == MyLaserAntennaStatus.Connected && (!Sees(a) || !World.Working(a))) a.V["Status"] = MyLaserAntennaStatus.SearchingTargetForAntenna;
            if (st != MyLaserAntennaStatus.Connecting) { _aimT.Remove(a); continue; }
            if (!_aimT.ContainsKey(a)) _aimT[a] = W.Time;
            var g = a.Get<string>("Goal").Split(':'); var c = System.Globalization.CultureInfo.InvariantCulture;
            var at = new Vector3D(double.Parse(g[2], c), double.Parse(g[3], c), double.Parse(g[4], c));
            if (W.Time - _aimT[a] > 2 && Sees(a) && Vector3D.Distance(at, World.Matrix(BaseLaser).Translation) < 10 && !Lasers.Any(Up)) a.V["Status"] = MyLaserAntennaStatus.Connected;
        }
        // The base answers what reaches her: over the laser, by radio when the drone's antenna is wide enough, through the connector.
        bool locked = Con.Get<bool>("Locked"), radio = BaseRadio && Radio.Get<bool>("EnableBroadcasting") && Radio.Get<float>("Radius") >= ToBase && ToBase < 20000;
        bool way = locked || radio || Linked1;
        if (way) W.Reachable.Add(BaseId); else W.Reachable.Remove(BaseId);
        for (; _heard < W.Sent.Count; _heard++)
        {
            var s = W.Sent[_heard];
            if (!way) continue;
            long me = Pb.Get<long>("EntityId");
            if (s.Tag == "PaoloDock.ask" && BaseRadio)
            {
                var face = World.Matrix(Port); face.Translation += face.Forward * 1.25;
                W.Send(BaseId, me, "PaoloDock.port", new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(face, Vector3D.Zero, Vector3D.Zero, Centre, Radius,
                    new MyTuple<bool, bool, long, long, long, Vector3D>(true, true, Port.Get<long>("EntityId"), 0, BaseId, new Vector3D(0, -1, 0))));
            }
            if (s.Tag == "SWFNet" && ((MyTuple<long, long, string, string>)s.Data).Item3 == "LASER" && BaseLaserOn && !Mute && !Text(s).StartsWith("koniec"))
            {
                var p = World.Matrix(BaseLaser).Translation; var inv = System.Globalization.CultureInfo.InvariantCulture;
                W.Send(BaseId, me, "SWFNet", new MyTuple<long, long, string, string>(BaseId, me, "LASER", Busy ? "zajety=1" :
                    "n=1;on=" + (Linked1 ? 1 : 0) + ";v=0,0,0;p0=" + p.X.ToString("0.#", inv) + "," + p.Y.ToString("0.#", inv) + "," + p.Z.ToString("0.#", inv) + ";"));
            }
        }
        // The magnet of the port.
        if (!locked)
        {
            Vector3D mine = World.Matrix(Con).Translation + World.Matrix(Con).Forward * 0.25, face = World.Matrix(Port).Translation + World.Matrix(Port).Forward * 1.25;
            bool near = Vector3D.Distance(mine, face) < 0.5; Con.V["Near"] = near ? Port : null;
        }
        // The AI blocks run away from the enemy: a steady push.
        if (Def.Get<bool>("IsFleeing") || (bool)Def.F["get_IsFleeing"](null)) { if (W.Vel.Length() < 90) W.Vel += new Vector3D(0, 1, 0); }
        W.Tick(arg);
        if (!Con.Get<bool>("Locked")) { Flown += World.Dt; if (Linked1) Linked += World.Dt; }
        MaxRadio = Math.Max(MaxRadio, Math.Max(Radio.Get<float>("Radius"), Beacon.Get<float>("Radius")));
        foreach (var s in Stones) NearestStone = Math.Min(NearestStone, Vector3D.Distance(W.Pos, s.Center) - s.Radius);
    }

    public void Sec(double s) { for (int i = 0, n = (int)(s / World.Dt); i < n; i++) Step(); }
    /// <summary>Runs until the state is st; false: not within sec.</summary>
    public bool Until(Func<bool> yes, double sec) { for (int i = 0, n = (int)(sec / World.Dt); i < n; i++) { if (yes()) return true; Step(); } return yes(); }
    public void Hurt(P b, float d = 100) { var s = W.Slim(b); s.V["CurrentDamage"] = s.Get<float>("CurrentDamage") + d; }
}
