using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program : MyGridProgram
    {
        /// Copy code from here

        // =====================================================================
        // Laser Scout: a small ion drone that patrols far from the base by itself (blueprint LaserScoutDroneS_1). It keeps the radio silent and
        // a laser link to the base: over it the base hears of everybody the drone sees, and a player in the base can use its cameras.
        // From an enemy it runs (AI Defensive and AI Flight) while its turrets shoot. Hit by somebody it does not see, the turrets take neutrals for a while.
        // Out of the port and into it by radio, as AssaultDrone. Flying and docking come from there: a fix belongs in both.
        // Commands: patrol, wroc, stop, odswiez. See README.md.
        // =====================================================================

        // ------- CONFIG -------
        // The route: GPS lines in Custom Data of this block. It flies to the place and patrols round it until it is called back (wroc) or has to go home
        // (power, ammunition, damage); with several lines one lap at each, then from the first again. Without a line: random places round the base, once each.
        const double AreaKm = 15;                    // km round a GPS place; the line Okolica= of Custom Data goes before it, 0 = only from place to place
        const int AreaLegs = 8;                      // corners of a lap
        const double RandomKm = 100;                 // km from the base at most; the line Promien= of Custom Data goes before it
        const int RandomPoints = 3;                  // places in one patrol; the line Punkty= goes before it
        const double ArriveM = 300;                  // m from a place: it counts as reached
        const double PortSec = 60;                   // s in the port at least between two patrols
        static readonly bool NeedLink = true;        // no laser link, no patrol: it waits beside the base for one, and turns back when it is lost for long
        static readonly double[] LinkPlaces = { 500, 1500, 1500, 2500 };   // m from the hull of the base: it waits for the link here, then there, farther each time.
                                                     // Less than RadioM: the radio has to reach her. Places 1, 2 and 4 are on the side of her laser antenna, 3 on the other one
        const double LinkPlaceSec = 45;              // s at each place: two tries of an antenna
        const double LinkWait = 120;                 // s, only without NeedLink: then it leaves without the link
        const double LinkAgain = 300;                // s in the port until the next try
        const double LinkLost = 105;                 // s without the link on the way, then towards the base until it is there again, and on with the patrol
        const double LinkStop = 45;                  // s without it, on with the patrol, it may be back in a moment; then it flies aside, out from behind what stands between, for the rest of LinkLost
        const double LinkFirm = 5;                   // s the link has to stand before the drone leaves the base
        // The enemy
        const double CalmSec = 30;                   // s without an enemy until the flee ends
        const float FleeAway = 2500;                 // m from the enemy, for AI Defensive
        const double AvoidM = 4000;                  // m it keeps from where it met an enemy,
        const double AvoidSec = 600;                 // for so long; places in there are left out
        const double BaseGuardM = 3000;              // m from the hull of the base: on its way home so near it flies on into the port instead of running
        static readonly bool NeutralOnHit = true;    // hit again and again with no enemy in sight: the turrets take ALL neutrals in range
        const double NeutralKeep = 60;               // s after the last hit
        const double NeutralWait = 5;                // s without an enemy before a hit counts
        const double NeutralGap = 20;                // s between two hits at most
        // Radio silence
        const float SosRange = 50000;                // m: damaged and not able to get home it calls with its beacon as far as that, 0 = it stays silent. Everybody sees it
        const double SosOn = 3, SosEvery = 30;       // s of each call, and from one to the next
        const double LinkBow = 25;                   // deg between the way it flies and the line to the base, at least, when the goal is far: straight away from her
                                                     // or to her the laser would go along the own hull. So it flies a bow (up to 10 % longer) and its nose
                                                     // and cameras still look exactly where it flies. 0 = straight
        const double BlindSpeed = 20;                // m/s at most until the nose points where it flies
        const int LinkLogMax = 200;                  // lines about the laser link in Custom Data of the first laser antenna, the oldest go first. 0 = none
        const int LogMax = 100;                      // targets, and as many asteroids, kept as GPS lines in Custom Data of the Remote Control; the oldest go first. 0 = none
        const float QuietRange = 50;                 // m: antenna and beacon on patrol and in a flee
        const double RadioM = 3000;                  // m from the hull of the base: nearer, on the way in or out, the antenna reaches her
        static readonly double[] SeekRanges = { 5000, 15000, 50000 };  // m: no answer where the base should be: it asks as far as that, 3 s each
        const double SeekWait = 60, SeekSec = 30;    // s of silence before the first one, and between two
        // Supplies
        const double ReadyCharge = 0.60;             // battery level needed to leave the port
        const double HomeCharge = 0.30;              // battery level that sends it home
        const double DoomCharge = 0.03;              // it can only wait for help below that
        const double UranDefault = 5;                // kg for each reactor, the line Uran= in its Custom Data
        const double HomeUran = 1;                   // kg in all reactors together that send it home
        const int AmmoDefault = 30;                  // magazines in the largest container, the line Amunicja= in its Custom Data
        const string AmmoFull = "pelno";             // the same line of all other containers (beside the guns): as much as goes in. A number there = so many
        static readonly bool NeedAmmo = true;        // no ammunition: no patrol, and home from one
        static readonly bool OrderAmmo = true;       // in the port: ammunition that the base does not have is ordered in her assembler
        const string AmmoBlueprints = "MediumCalibreAmmo=Position0110_MediumCalibreAmmo";   // item=blueprint, more of them after commas. The API
                                                     // does not say which blueprint makes an item; without an entry the name of the item is tried
        const double AmmoSec = 10;                   // s between two looks into the stores of the base
        const int MinThrust = 2;                     // thrusters that have to work in each direction, otherwise home
        const int MinGyros = 1;                      // gyros that have to work, otherwise home
        // Flying
        const double Cruise = 100;                   // m/s. The API does not give the speed limit of the server
        const double PeekM = 4000;                   // m at most that the camera at the nose looks ahead for asteroids and ships
        const double TightSpeed = 15;                // m/s at most while the sensor (50 m) has an asteroid or a large ship beside the drone
        const double RockPad = 80;                   // m kept from what it finds there
        const double FlyG = 0.5;                     // m/s2: where the gravity of a planet is stronger it does not fly to
        const double ManualSec = 180;                // s after the player let go of the controls: it goes on by itself
        const double HomeForget = 30;                // s without an answer in a port or standing: any base of the channel may be its base
        const double KeepM = 20;                     // m it keeps from small ships that the sensor sees, not in the lane of a port
        const double KeepPush = 5;                   // m/s at most that it moves aside
        const double TurnM = 300;                    // m from the place before the port: farther it flies nose first
        const double CorridorSpeed = 4;              // m/s in front of the port
        const double TouchSpeed = 0.3;               // m/s at contact
        const double StandOff = 30;                  // m in front of the port, at least; always outside the sphere around the base
        const double Clearance = 10;                 // m kept from the sphere around the base
        const double PastFace = 1.5;                 // m behind the face of the port it goes on, slowly, looking for the magnet of the port
        const int MaxTries = 5;                      // failed approaches before it gives up and waits beside the base
        const double MaxPush = 0.9;                  // share of the thrust it uses
        const double AttitudeSign = -1;              // SE gyro override polarity; 1 if the drone turns away
        // Blocks
        static readonly bool NameBlocks = true;      // names every block: prefix.what side number. A name that starts with the prefix stays
        const string NamePrefix = "";                // "" = capitals and digits of the name of the grid
        static readonly bool StatusLights = true;    // red = enemy, orange = broken, yellow = waits or comes home for a reason, blue = patrol, green = fine
        const double CpuMs = 0.1;                    // ms for one tick of the game on the average; a line CpuTick= in Custom Data goes before it
        const string BaseKey = "Baza";               // the line of Custom Data with the place of the base and her laser antennas: Baza=x;y;z;radius;x,y,z;x,y,z
        const string IgnoreTag = "Ignore";           // the line Ignore=1 in Custom Data of a block, or the word in its name: the script leaves it alone
        // ----------------------

        enum St { Idle, Docked, Leave, Patrol, Flee, Home, Dock, Stuck }
        static readonly string[] Names = { "STOI", "W PORCIE", "ODLATUJE", "PATROL", "UCIEKA", "WRACA", "DOKUJE", "CZEKA NA POMOC" };
        const double Kick = 0.3;               // m/s2, enough to get a standing drone moving
        const double Tau = 0.8, LaneTau = 0.4; // s, how fast a velocity error is worked off; the same close to the port
        const string Order = "rozkaz";

        // Something to fly round: an asteroid, a ship, the place of an enemy, a planet.
        class Rock { public double FeltT = -1e9; public long Id; public Vector3D C; public double R, Till; public bool Planet; }
        // An enemy the base has not heard of yet, or not lately.
        class Foe { public Vector3D At, V; public string Name; public double T, Told = -1e9; public bool New; }

        St _st = St.Idle;
        double _t, _dt, _stT, _slowT = -9, _thrT, _flyT, _tau = Tau, _kickT;
        string _why = "", _homeWhy = "", _panel = "", _hurtTxt = "", _dbg = "", _aiBad = "";
        readonly List<IMyTerminalBlock> _own = new List<IMyTerminalBlock>(), _stores = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyReactor> _reacs = new List<IMyReactor>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyInteriorLight> _lights = new List<IMyInteriorLight>();
        readonly List<IMyTurretControlBlock> _ctcs = new List<IMyTurretControlBlock>();
        readonly List<IMyDefensiveCombatBlock> _defs = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        static readonly Color[] Moods = { new Color(50, 220, 90), new Color(60, 160, 255), new Color(255, 200, 30), new Color(255, 110, 0), new Color(255, 30, 20) };
        readonly List<MyDetectedEntityInfo> _seen = new List<MyDetectedEntityInfo>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly List<IMyAssembler> _asm = new List<IMyAssembler>();
        readonly List<MyProductionItem> _queue = new List<MyProductionItem>();
        readonly List<Rock> _rocks = new List<Rock>();
        readonly Dictionary<long, Foe> _foes = new Dictionary<long, Foe>();
        readonly List<Vector3D> _route = new List<Vector3D>();
        readonly List<int> _side6 = new List<int>();       // of each thruster: which way it pushes
        readonly List<float> _set = new List<float>();     // of each thruster: the override it has
        readonly Vector3D[] _dir = new Vector3D[6];
        readonly double[] _force = new double[6], _push = new double[6];
        readonly int[] _count = new int[6];                // thrusters that work, each way
        readonly StringBuilder _sb = new StringBuilder();
        IMyRemoteControl _rc;
        IMyShipController _pit { get { return _rc; } }     // the axes of the ship, for Scanner.cs
        IMyShipConnector _con;
        readonly List<IMyCameraBlock> _eyes = new List<IMyCameraBlock>();      // look ahead
        readonly List<IMyTerminalBlock> _small = new List<IMyTerminalBlock>();      // the other containers: ammunition beside the guns
        IMyTerminalBlock _box;                           // the container with the spare ammunition
        IMyTextSurface _scr;
        readonly Random _rnd = new Random();
        Vector3D _p, _v, _n, _g, _grav, _wish, _ball, _ballV, _upLocal = Vector3D.Up, _seatUp = Vector3D.Up, _fleeDir, _meet;
        double _mass = 1000, _massT, _acc, _charge, _uran, _ballR, _face = 0.25, _foeT = -1e9, _cantT = -1, _magT = -1, _missT, _stallT, _ballT = -1e9, _offT, _bestD = 1e9;
        double _time { get { return _t; } }                // for Scanner.cs and Share.cs
        Vector3D _pos { get { return _p; } }
        long _run;
        float _gx = float.NaN, _gy, _gz;
        int _gyroOk, _hurt, _ammo, _tries, _wp, _near, _peek;
        long _seatPort;
        bool _weak, _foe, _wantOut, _ballKnown, _back, _lined, _was, _nearPort;
        bool _auto;            // patrols by itself, one after another: the command patrol; wroc and stop end it
        bool _hold;            // stop: it does nothing by itself, not even a flee
        bool _pilot;           // the player took the controls in flight
        double _handT;         // when they were last touched
        bool _far;             // on patrol: had its link beside the base and went
        int _wait; double _waitT, _waitAt;     // the place of LinkPlaces, since when it is on the way there, since when it is there (-1 = not yet)
        Vector3D _side; double _sideT = -1e9; int _sideN;      // the way aside after the link broke, since when, how often so far
        bool _toBase;          // on patrol: looks for the lost link nearer to the base
        int _cuts;             // how often that happened on the way to this place
        double _linkT, _upT;   // when the link was there last; since when it is there without a break
        bool _random;          // the route is made up, not from Custom Data
        int _leg, _lap;        // at a GPS place: 0 = on the way to it, then the corner of the lap; laps so far, each in another plane
        string _routeText;     // the Custom Data it was read from
        St _after = St.Patrol; // what it goes on with after a flee
        bool _self;            // in this flee the script flies, the AI blocks do not
        double _aiT;           // when the AI blocks last flew
        readonly List<Vector3I> _cells = new List<Vector3I>();     // the blocks of the drone's grid, for the damage
        float _hp = -1;        // what they had left a second ago
        double _blow0 = -1e9, _blowT = -1e9, _neutT = -1e9;        // first and last hit of a row; the last one that counted as shot at
        bool _neut;            // the turrets take neutrals
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        double _sosT = -1e9; string _sosWas = "";
        double _loudT, _loudR, _seekT, _lostT = -1;
        int _seekN;
        double _ammoT, _moorT, _noteT, _readT;
        double _nextT;         // no patrol before that: the last one found no link
        string _ammoTxt = "", _msg = "";

        // Names the blocks and sets them up, whatever the blueprint left in them.
        public Program()
        {
            _dpOther = NetHear;
            _netOn += LaserHear;
            _ldMax = CpuMs; LoadRead(Me.CustomData);
            Scan();
            St saved = Load();
            ReadBase();
            Setup();
            Cells();
            DockRadioStart(_con, false);       // the antenna is the business of Antenna()
            Measure();
            _far = true; _linkT = _t;
            // The server starts anew every few hours: a patrol goes on. Pasted from a blueprint or let go by hand it does not fly off by itself.
            if (saved == St.Flee) saved = St.Patrol;
            if (saved == St.Patrol && !(_auto && _ballKnown)) saved = St.Home;
            if (saved == St.Patrol) Route(false);
            if (!Attached && saved == St.Home) _homeWhy = Order;
            Enter(Attached ? St.Docked : saved == St.Patrol ? St.Patrol : saved == St.Idle || saved == St.Docked ? St.Idle : St.Home);
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // State, what the radio of the port knows, the port it has stood in and how it was turned there, the switches, the place of the route, a made up route.
        // The id at the end: a drone pasted from a blueprint is another one.
        public void Save()
        {
            LogWrite(true);
            LinkWrite(true);
            string r = "";
            if (_random) foreach (var q in _route) r += (r.Length > 0 ? "/" : "") + Whole(q, ",");
            Storage = (int)_st + "|" + DockRadioSave() + "|" + _seatPort + "|" + Whole(_seatUp * 1e4, ",") + "|" + (_hold ? 1 : 0) + "|" + (_auto ? 1 : 0) + "|" + _wp + "|" + r + "|" + _leg + "|" + _lap + "@" + Me.EntityId;
        }

        static string Whole(Vector3D v, string by) { return Math.Round(v.X).ToString("0", NetAny) + by + Math.Round(v.Y).ToString("0", NetAny) + by + Math.Round(v.Z).ToString("0", NetAny); }

        St Load()
        {
            var s = (Storage ?? "").Split('@');
            long id; int st; Vector3D v;
            if (s.Length != 2 || !long.TryParse(s[1], out id) || id != Me.EntityId) return St.Idle;
            var f = s[0].Split('|');
            if (f.Length != 8 && f.Length != 10 || !int.TryParse(f[0], out st) || st < 0 || st > (int)St.Stuck) return St.Idle;
            DockRadioLoad(f[1]);
            if (long.TryParse(f[2], out _seatPort) && LaserVec(f[3], out v) && v.LengthSquared() > 1) _seatUp = Vector3D.Normalize(v); else _seatPort = 0;
            _hold = f[4] == "1"; _auto = f[5] == "1";
            int.TryParse(f[6], out _wp);
            foreach (var q in f[7].Split('/')) if (LaserVec(q, out v)) { _route.Add(v); _random = true; }
            // 8 fields: the version that did not stay at a place.
            if (f.Length == 10) { int.TryParse(f[8], out _leg); int.TryParse(f[9], out _lap); _leg = (int)MathHelper.Clamp(_leg, 0, AreaLegs); }
            return (St)st;
        }

        // ---------- Custom Data ----------

        // The line key=text of a block, "" = there is none.
        static string Line(IMyTerminalBlock b, string key)
        {
            foreach (var l in b.CustomData.Split('\n'))
            {
                int e = l.IndexOf('=');
                if (e > 0 && l.Substring(0, e).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return l.Substring(e + 1).Trim();
            }
            return "";
        }

        static double Number(IMyTerminalBlock b, string key, double other)
        {
            double v;
            return NetNum(Line(b, key).Replace(',', '.'), out v) && v >= 0 ? v : other;
        }

        // Puts key=text in the place of the line, or below the others.
        static void Note(IMyTerminalBlock b, string key, string text)
        {
            var lines = new List<string>(b.CustomData.Split('\n'));
            int i = lines.FindIndex(x => { int e = x.IndexOf('='); return e > 0 && x.Substring(0, e).Trim().Equals(key, StringComparison.OrdinalIgnoreCase); });
            if (i < 0 && lines.Count == 1 && lines[0].Trim().Length == 0) i = 0;
            if (i < 0) lines.Add(key + "=" + text); else lines[i] = key + "=" + text;
            text = string.Join("\n", lines);
            if (text != b.CustomData) b.CustomData = text;
        }

        static void Default(IMyTerminalBlock b, string key, double v) { if (Line(b, key).Length == 0) Note(b, key, v.ToString("0.##", NetAny)); }

        static bool Ignored(IMyTerminalBlock b) { return b.CustomName.Contains(IgnoreTag) || Line(b, IgnoreTag) == "1"; }

        Vector3D _noted;       // the place of the base as it stands in Custom Data
        string _antsNoted = "";

        void ReadBase()
        {
            var f = Line(Me, BaseKey).Split(';');
            Vector3D at; double r = 0;
            if (f.Length < 3 || !LaserVec(f[0] + "," + f[1] + "," + f[2], out at)) return;
            if (f.Length > 3) NetNum(f[3], out r);
            _noted = _ball = at; _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
            _ballR = r > 0 ? r : 100;
            ReadAnts();
            _antsNoted = Ants();
        }

        // Her laser antennas: aimed at before she is heard.
        void ReadAnts()
        {
            var f = Line(Me, BaseKey).Split(';');
            Vector3D at;
            for (int i = 4; i < f.Length && _llAt.Count < 4; i++) if (LaserVec(f[i], out at)) _llAt.Add(at);
        }

        // Of this base and not where she has left: the game links only within 10 m of an antenna.
        string Ants()
        {
            string t = "";
            foreach (var a in _llAt) if (Vector3D.Distance(a, _ball) < _ballR + 50) t += ";" + Whole(a, ",");
            return t;
        }

        // Written when she is at a new place or has other antennas, every 30 s at most.
        void NoteBase(bool now = false)
        {
            string ants = Ants();
            if (!now && (_t < _noteT || Vector3D.DistanceSquared(_ball, _noted) < 200 * 200 && (ants == _antsNoted || ants == ""))) return;
            _noteT = _t + 30; _noted = _ball; _antsNoted = ants;
            Note(Me, BaseKey, Whole(_ball, ";") + ";" + Math.Round(_ballR).ToString("0", NetAny) + ants);
        }

        // Once a minute in the port: where this base and her laser antennas are.
        void Moor()
        {
            var port = _con.OtherConnector;
            if (port == null || _t < _moorT) return;
            _moorT = _t + 60;
            var l = new List<IMyLaserAntenna>();
            GridTerminalSystem.GetBlocksOfType(l, a => a.IsSameConstructAs(port) && !Ignored(a));
            if (l.Count > 0) _llAt.Clear();
            _llVel = Vector3D.Zero;
            foreach (var a in l) if (_llAt.Count < 4) _llAt.Add(a.GetPosition());
            NoteBase(true);
        }

        // ---------- blocks ----------

        void Scan()
        {
            _own.Clear(); _thr.Clear(); _gyros.Clear(); _bats.Clear(); _reacs.Clear(); _beacons.Clear(); _ants.Clear(); _lights.Clear(); _ctcs.Clear(); _defs.Clear(); _moves.Clear();
            ScanClear();
            _rc = null; _con = null; _eyes.Clear(); _box = null; _small.Clear(); _thrT = 0;
            GridTerminalSystem.GetBlocksOfType(_own, b => b.IsSameConstructAs(Me));      // not the base behind the connector
            double kg = 0;
            foreach (var b in _own)
            {
                kg += b.Mass;
                ScanTake(b);
                bool no = Ignored(b);
                if (!(Take(b, _thr) || Take(b, _gyros) || Take(b, _bats)) && !no)
                    if (!(Take(b, _reacs) || Take(b, _ants) || Take(b, _lights) || Take(b, _ctcs) || Take(b, _defs))) Take(b, _moves);
                if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                if (b is IMyShipConnector && !no) _con = (IMyShipConnector)b;
                if (b is IMyCargoContainer && !no)
                {
                    bool most = _box == null || b.GetInventory().MaxVolume > _box.GetInventory().MaxVolume;
                    if (!most) _small.Add(b); else { if (_box != null) _small.Add(_box); _box = b; }
                }
            }
            // The camera at the nose looks where it flies; the others follow contacts.
            if (_rc != null) foreach (var c in _cams) if (!Ignored(c) && c.CubeGrid == _rc.CubeGrid && Vector3D.Dot(c.WorldMatrix.Forward, _rc.WorldMatrix.Forward) > 0.99) _eyes.Add(c);
            foreach (var c in _eyes) _cams.Remove(c);
            if (_massT == 0 && _mass == 1000) _mass = Math.Max(100, kg * 1.2);       // until it is weighed in flight: a guess for the armour
            if (_con != null) _face = _con.CubeGrid.GridSize * (_con.Max - _con.Min + 1).AbsMax() / 2.0;
            LaserSetup(_own.FindAll(b => !Ignored(b)));
        }

        void Setup()
        {
            _aiBad = "";
            Rename();
            Default(Me, "Promien", RandomKm); Default(Me, "Punkty", RandomPoints); Default(Me, "Okolica", AreaKm);
            foreach (var b in _own)
            {
                if (Ignored(b)) continue;
                if (b.ShowOnHUD) b.ShowOnHUD = false;
                if (b is IMyReflectorLight) ((IMyReflectorLight)b).Enabled = false;
                // The range first, then the block comes on: not a moment at the range it was left with.
                var beacon = b as IMyBeacon;
                if (beacon != null) { beacon.Radius = QuietRange; beacon.Enabled = true; beacon.HudText = ""; _beacons.Add(beacon); }
                var cam = b as IMyCameraBlock;
                if (cam != null) cam.Enabled = cam.EnableRaycast = true;
                var las = b as IMyLaserAntenna;
                if (las != null) { las.Enabled = true; las.IsPermanent = false; }
            }
            foreach (var a in _ants) { a.Radius = QuietRange; a.EnableBroadcasting = !Attached; a.Enabled = true; }
            foreach (var b in _bats) { b.Enabled = true; b.ChargeMode = ChargeMode.Auto; }     // the only one: on Recharge a base without power would switch the drone off for good
            foreach (var r in _reacs) { r.Enabled = true; Default(r, "Uran", UranDefault); }
            if (_box != null) Default(_box, "Amunicja", AmmoDefault);
            foreach (var b in _small) if (Line(b, "Amunicja").Length == 0) Note(b, "Amunicja", AmmoFull);
            foreach (var g in _gyros) g.GyroPower = 1;
            foreach (var z in _sens) if (!Ignored(z)) Sensor(z);
            foreach (var t in _turrets) if (!Ignored(t)) Turret(t);
            foreach (var c in _ctcs) Gimbal(c);
            foreach (var d in _defs) Defence(d);
            foreach (var m in _moves) { m.CollisionAvoidance = true; m.SpeedLimit = (float)Cruise; if (m.GetProperty(BehaviorId) == null) Bad(NoBehavior); }
            if (_rc != null) _rc.SetAutoPilotEnabled(false);
            if (_con != null) { _con.ThrowOut = _con.CollectAll = false; _con.Enabled = true; }
            _scr = Me.SurfaceCount > 0 ? Me.GetSurface(0) : null;
            if (_scr != null) { _scr.ContentType = ContentType.TEXT_AND_IMAGE; _scr.FontSize = 1.1f; _scr.Alignment = TextAlignment.LEFT; }
        }

        // All round, as far as it reaches: who comes near.
        void Sensor(IMySensorBlock z)
        {
            z.LeftExtend = z.RightExtend = z.TopExtend = z.BottomExtend = z.FrontExtend = z.BackExtend = z.MaxRange;
            z.DetectSmallShips = z.DetectLargeShips = z.DetectStations = z.DetectPlayers = z.DetectOwner = z.DetectFriendly = z.DetectNeutral = z.DetectEnemy = true;
            z.DetectAsteroids = true;
            z.DetectSubgrids = z.DetectFloatingObjects = false;
            z.PlayProximitySound = false;
            z.Enabled = true;
        }

        void Turret(IMyLargeTurretBase t)
        {
            try
            {
                t.Enabled = t.TargetEnemies = t.TargetSmallGrids = t.TargetLargeGrids = t.TargetStations = t.TargetCharacters = true;
                t.TargetNeutrals = _neut;
                t.TargetMissiles = t.TargetMeteors = false;      // the slow shells of an assault cannon do not hit them
                t.Range = t.GetProperty("Range").As<float>().GetMaximum(t);
            }
            catch (Exception e) { Bad("Wiezyczki: ustaw recznie zasieg i cele (" + e.Message + ")"); }
        }

        // The camera on rotors. Without a gun on it, it may look at neutrals too: eyes that shoot at nobody.
        void Gimbal(IMyTurretControlBlock c)
        {
            try
            {
                var tools = new List<IMyFunctionalBlock>();
                c.GetTools(tools);
                c.Enabled = c.AIEnabled = c.TargetSmallGrids = c.TargetLargeGrids = c.TargetStations = c.TargetCharacters = true;
                c.TargetNeutrals = tools.Count == 0;
                c.TargetFriends = c.TargetMissiles = c.TargetMeteors = false;
                c.Range = c.GetProperty("Range").As<float>().GetMaximum(c);
            }
            catch (Exception e) { Bad("Turret Controller: ustaw recznie (" + e.Message + ")"); }
        }

        // It runs from the enemy it sees as soon as the AI Flight block is on, and it is on always: it also finds enemies far beyond the reach of the turrets.
        // The mode and the distance are only in the terminal, not in the API. A server with another version of the game must not stop the script here.
        void Defence(IMyDefensiveCombatBlock d)
        {
            d.Enabled = true;
            foreach (var set in new Action[]
            {
                () => d.FleeTrigger = FleeTrigger.Always,
                () => d.LockTarget = true,
                () => d.SetValue<long>("FleeMode", 0),           // 0 = away from the target, 1 = to a GPS or a beacon
                () => d.SetValueFloat("FleeDistance", FleeAway),
                () => d.SetValueBool("EvasiveManeuvers", true),
                () =>
                {
                    // It would run from every trader.
                    var q = d.SearchEnemyComponent;
                    if (q != null && (q.TargetingLockOptions & MyGridTargetingRelationFiltering.Neutral) != 0) q.TargetingLockOptions &= ~MyGridTargetingRelationFiltering.Neutral;
                }
            })
                try { set(); } catch (Exception e) { Bad("AI Defensive: ustaw recznie ucieczke (" + e.Message + ")"); }
            Behave(d, true);
        }

        const string BehaviorId = "ActivateBehavior", NoBehavior = "Wlacz recznie AI Behavior w blokach AI";
        void Bad(string t) { if (!_aiBad.Contains(t)) _aiBad += t + "\n"; }

        // The switch "AI Behavior" of an AI block: the API has no property for it.
        void Behave(IMyTerminalBlock b, bool on)
        {
            try { if (b.GetValueBool(BehaviorId) != on) b.SetValueBool(BehaviorId, on); }
            catch (Exception) { Bad(NoBehavior); }
        }

        // The AI Flight block flies only in a flee: otherwise the game does not listen to the thrusters of the script.
        void Ai(bool fly)
        {
            foreach (var m in _moves)
            {
                if (!Ok(m)) continue;
                if (!fly) Behave(m, false);
                m.Enabled = fly;
                if (fly) Behave(m, true);
            }
        }

        bool AiFlies()
        {
            bool run = false;
            foreach (var d in _defs) run |= Ok(d) && d.IsWorking && d.IsFleeing;
            foreach (var m in _moves) if (Ok(m) && m.IsWorking && (run || m.IsAutoPilotEnabled && m.CurrentWaypoint != null)) return true;
            return false;
        }

        void Rename()
        {
            string pre = NamePrefix.Length > 0 ? NamePrefix : Short(Me.CubeGrid.CustomName);
            if (!NameBlocks || _rc == null) return;
            if (pre.Length == 0) { Bad("Nazwa siatki bez wielkich liter i cyfr: bloki bez nazw"); return; }
            pre += ".";
            var taken = new HashSet<string>();
            var groups = new Dictionary<string, List<IMyTerminalBlock>>();
            foreach (var b in _own)
            {
                if (b.CustomName.StartsWith(pre)) { taken.Add(b.CustomName); continue; }
                string full = pre + Called(b);
                List<IMyTerminalBlock> g;
                if (!groups.TryGetValue(full, out g)) groups[full] = g = new List<IMyTerminalBlock>();
                g.Add(b);
            }
            foreach (var g in groups)
            {
                // The numbers go by place. One block alone has none.
                g.Value.Sort((a, b) => a.Min.CompareTo(b.Min));
                int n = 0;
                foreach (var b in g.Value)
                {
                    string name = g.Key;
                    if (g.Value.Count > 1 || taken.Contains(name)) do name = g.Key + " " + ++n; while (taken.Contains(name));
                    taken.Add(name);
                    b.CustomName = name;
                }
            }
        }

        // The name of a block without prefix and number.
        string Called(IMyTerminalBlock b)
        {
            string now = b.CustomName, mark = "";
            if (now.Contains(IgnoreTag)) { mark = " " + IgnoreTag; now = now.Replace(IgnoreTag, "").Trim(); }
            int k, sp = now.LastIndexOf(' ');
            if (sp > 0 && int.TryParse(now.Substring(sp + 1), out k)) now = now.Substring(0, sp);      // a number that the game gave
            var m = b.WorldMatrix;
            if (b is IMyThrust) now = "Thruster " + SideOf(m.Backward);      // the way it pushes the ship
            else if (b is IMyLargeTurretBase) now = "Turret " + SideOf(m.Up);
            else if (b is IMyLaserAntenna) now = "Laser " + SideOf(m.Up);
            else if (b is IMyCameraBlock) now = b.CubeGrid == _rc.CubeGrid ? "Camera " + SideOf(m.Forward) : "Camera Gimbal";
            else if (b is IMyShipConnector) now = "Connector " + SideOf(m.Forward);
            else if (b is IMyRadioAntenna) now = "Radio";
            else if (b is IMyBeacon) now = "Beacon";
            else if (b is IMyDefensiveCombatBlock) now = "AI Defensive";
            else if (b is IMyFlightMovementBlock) now = "AI Flight";
            else if (b is IMyTurretControlBlock) now = "Turret Controller";
            else if (b == Me) now = "PB";
            return now + mark;
        }

        string SideOf(Vector3D d)
        {
            var m = _rc.WorldMatrix;
            double f = Vector3D.Dot(d, m.Forward), u = Vector3D.Dot(d, m.Up);
            return Math.Abs(f) > 0.7 ? f > 0 ? "Front" : "Back" : Math.Abs(u) > 0.7 ? u > 0 ? "Up" : "Down" : Vector3D.Dot(d, m.Right) > 0 ? "Right" : "Left";
        }

        static string Short(string name)
        {
            string s = "";
            foreach (char c in name ?? "") if (char.IsUpper(c) || char.IsDigit(c)) s += c;
            return s;
        }

        // There, whole and of this ship.
        bool Ok(IMyTerminalBlock b) { return b != null && !b.Closed && b.IsFunctional && b.IsSameConstructAs(Me) && !((b is IMyLargeTurretBase || b is IMySensorBlock || b is IMyCameraBlock) && Ignored(b)); }

        bool Attached { get { return _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected; } }
        // The player flies it, also after the command stop.
        bool Hand { get { return _st == St.Idle && !Attached && Ok(_rc) && (_pilot || _rc.IsUnderControl); } }
        bool Flying { get { return _st != St.Idle && _st != St.Docked; } }

        // The connector of the base it is locked to, 0 = none.
        long Mate() { return Attached && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0; }

        // In the port the blocks are switched off on purpose; in flight a second after the start they have to run.
        bool Usable(IMyTerminalBlock b) { return Ok(b) && (!Flying || _t - _flyT < 1 || b.IsWorking); }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            // An error stops the script: it must not leave thrusters and gyros overridden.
            try { Run(argument); }
            catch (Exception) { Release(true); throw; }
        }

        double _skip;          // s of the runs left out
        void Run(string argument)
        {
            double dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _t += dt; _skip += dt;
            NetTick(dt);
            LoadMeter();
            // Never near a port nor beside an enemy.
            bool calm = _st == St.Idle || _st == St.Docked && !_wantOut || (_st == St.Patrol || _st == St.Home) && !Close(RadioM);
            if (string.IsNullOrWhiteSpace(argument) && calm && !_foe && LoadRest(_st == St.Idle || _st == St.Docked ? LoadIdle : 30)) { _dpT += dt; return; }
            _dt = _skip; _skip = 0; _run++;
            // Just let go of the port: the measured mass is still that of both ships.
            bool held = Attached;
            if (_was && !held) _massT = _t + 0.2;
            _was = held;
            bool sec = _t - _slowT >= 1 || _massT > 0 && _t >= _massT;
            Measure();
            if (sec) { _slowT = _t; Slow(); }
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower());
            bool lane = _st == St.Dock || _st == St.Leave && !Attached;
            // Moved to another base: the old one is remembered, and a base does not answer a ship that names another.
            if (_dpHome != 0 && (_st == St.Idle || Attached) && Math.Min(DockAge, _t) > HomeForget) _dpHome = 0;
            DockRadioTick(_wantOut || lane || _st == St.Leave || _st == St.Home && _nearPort && _tries < MaxTries, lane, !Attached && _seatPort != 0 && _dpPort == _seatPort);
            PlaceBase();
            PinTake();
            Link();
            if (Flying) Watch();
            _tau = Tau;
            Step();
            Peek();
            RayTick();
            Magnet();
            Antenna();     // after Step: locked in the port in this run it is silent in this run
            Lights();
            if (sec) Tell();
            Echo(_panel + "\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount + "\n" + LoadText());
            // Close to the port the place of a moving port must not be old.
            Runtime.UpdateFrequency = _st == St.Dock || _st == St.Leave ? UpdateFrequency.Update1
                : (_st == St.Idle && !Hand || _st == St.Docked && !_wantOut) && !_foe && _t >= _loudT ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }

        // Where the base is: from her answer about the port (by radio or over the laser), from the connector, from her laser antennas.
        void PlaceBase()
        {
            if (DockHasPort) { _ball = _dpMsg.Item4; _ballV = _dpMsg.Item2 + _dpMsg.Item3.Cross(_dpMsg.Item4 - _dpMsg.Item1.Translation); _ballR = _dpMsg.Item5; _ballT = _t - DockAge; _ballKnown = true; NoteBase(); }
            else if (Attached && _con.OtherConnector != null && DockAge > 20)
            {
                var hull = _con.OtherConnector.CubeGrid.WorldVolume;
                _ball = hull.Center; _ballV = _v; _ballR = hull.Radius; _ballT = _t; _ballKnown = true;
            }
            else if (LaserOn && _llAt.Count > 0 && Vector3D.Distance(_llAt[0], BallNow()) > _ballR + 50)
            {
                _ball = _llAt[0] + _llVel * (_netT - _llGot); _ballV = _llVel; _ballT = _t; if (_ballR <= 0) _ballR = 100; _ballKnown = true; NoteBase();
            }
            if (_st == St.Docked && Attached) Moor();
        }

        // Nearer to the hull of the base than m.
        bool Close(double m) { return _ballKnown && Vector3D.Distance(_p, BallNow()) < _ballR + m; }

        // ---------- the laser ----------

        // The module lets the antennas take turns. Here the one on the side of the base goes first, so that the link is back at once when the drone has turned the other
        // one to her. After a minute without success every antenna has its turn, as the module does it.
        void Link()
        {
            LaserFree(_st == St.Docked && Attached);
            // A base that has another ship says so, and the module forgets her antennas: from Custom Data again.
            if (!_llFree && _llAt.Count == 0 && _ballKnown && _t >= _readT) { _readT = _t + 30; ReadAnts(); }
            if (!_llFree && _llAnt.Count > 1 && _llAt.Count > 0)
            {
                int best = -1; double most = -2;
                Vector3D to = Vector3D.Normalize(_llAt[0] - _p);
                for (int i = 0; i < _llAnt.Count; i++)
                {
                    double d = Ok(_llAnt[i]) && _llAnt[i].IsWorking ? Vector3D.Dot(_llAnt[i].WorldMatrix.Up, to) : -2;
                    if (d > most) { most = d; best = i; }
                }
                if (best >= 0)
                    if (_llUp) _llLast = best;         // LaserTick begins with that one in the run in which the link breaks
                    else if (_t - _linkT < 30 || !_far) while (_llTurn % _llAnt.Count != best) _llTurn++;
            }
            LaserTick(_v);
            if (_llPeer != 0) _peer = _llPeer;
            _linked = LaserOn || Joined() || Reached();
            if (_linked) _linkT = _t; else _upT = _t;
            LinkLog();
        }

        // The link stands: the player in the base reaches the drone. LaserOn of the module also wants a word of the script of the base in the last 9 s;
        // while that one is silent the link is no less there, and the drone must not turn back for it.
        bool _linked;
        long _peer;            // the programmable block of the base, also after the module has let go of her

        // The game itself: the script of the base can be reached from here. With the radio at QuietRange only the laser can be the way; it is the same way by
        // which the player in the base opens the terminal of the drone.
        bool Reached()
        {
            if (_llFree || _peer == 0 || Close(QuietRange * 2)) return false;
            foreach (var a in _ants) if (Ok(a) && a.IsWorking && a.EnableBroadcasting && a.Radius > QuietRange + 1) return false;
            return IGC.IsEndpointReachable(_peer);
        }

        // An antenna is connected and its other end is at the base, not at some other station.
        bool Joined()
        {
            if (_llFree || !_ballKnown) return false;
            foreach (var a in _llAnt)
            {
                if (!Ok(a) || !a.IsWorking || a.Status != MyLaserAntennaStatus.Connected) continue;
                Vector3D to = a.TargetCoords;
                if (Vector3D.Distance(to, BallNow()) < _ballR + 300 || _llAt.Exists(x => Vector3D.Distance(x, to) < 50)) return true;
            }
            return false;
        }

        // What the script sees of the link, to compare with what the player sees: a line for every change, every 500 m and every 30 s.
        readonly List<string> _linkLog = new List<string>();
        string _linkWas = ""; double _linkLogT = -1e9, _linkLookT = -1e9, _linkKm, _linkSaveT = -1e9;

        void LinkLog()
        {
            if (LinkLogMax <= 0 || Attached || !_ballKnown || _llAnt.Count == 0 || _t - _linkLookT < 1) return;
            _linkLookT = _t;
            double km = Vector3D.Distance(_p, BallNow()) / 1000, age = _netT - _llGot;
            long who = _llPeer != 0 ? _llPeer : _peer;
            string what = _linked ? "LACZE" : "BRAK", far = "";
            foreach (var a in _llAnt)
            {
                if (!Ok(a)) { what += " | uszkodzona"; continue; }
                what += " | " + SideOf(a.WorldMatrix.Up) + " " + (a.IsWorking ? a.Status.ToString() : "nie dziala");
                // How far from the base the point lies at which it is aimed.
                far += " | zasieg " + (a.Range / 1000).ToString("0.0", NetAny) + " km, cel " + Math.Min(999999, Vector3D.Distance(a.TargetCoords, BallNow())).ToString("0") + " m od bazy";
            }
            // gra: the game says that the script of the base can be reached; baza: her last word is fresh; widzi: her own antennas are connected, by that word.
            what += " | gra " + (who == 0 ? "?" : IGC.IsEndpointReachable(who) ? "tak" : "nie") + " | baza " + (_llPeer == 0 ? "nieznana" : age < 3 * LaserSay ? "mowi" : "milczy") + " | widzi " + (_llNot ? "nie" : _llOn.ToString());
            if (what == _linkWas && Math.Abs(km - _linkKm) < 0.5 && _t - _linkLogT < 30) { LinkWrite(); return; }
            _linkWas = what; _linkKm = km; _linkLogT = _t;
            float radio = 0;
            foreach (var a in _ants) if (Ok(a) && a.IsWorking && a.EnableBroadcasting) radio = Math.Max(radio, a.Radius);
            _linkLog.Add("LL " + DateTime.Now.ToString("HH.mm.ss") + " " + km.ToString("0.00", NetAny) + " km " + what + far + " | slowo " + (age > 9999 ? "-" : age.ToString("0") + " s") + " | radio " + radio.ToString("0") + " m | " + _v.Length().ToString("0") + " m/s");
            LinkWrite();
        }

        // The lines go below those of the player; 10 s apart, as every change of Custom Data is sent to all players.
        void LinkWrite(bool now = false)
        {
            if (_linkLog.Count == 0 || _llAnt.Count == 0 || !Ok(_llAnt[0]) || !now && _t - _linkSaveT < 10) return;
            _linkSaveT = _t;
            var lines = new List<string>(_llAnt[0].CustomData.Split('\n'));
            lines.RemoveAll(x => x.Trim().Length == 0);
            lines.AddRange(_linkLog);
            _linkLog.Clear();
            int n = 0;
            for (int i = lines.Count - 1; i >= 0; i--) if (lines[i].StartsWith("LL ") && ++n > LinkLogMax) lines.RemoveAt(i);
            _llAnt[0].CustomData = string.Join("\n", lines);
        }

        // For the player. When the link stands but the base does not confirm it, that is in her script or her antennas; when there is none, what each antenna does.
        string LinkText()
        {
            if (_linked) return "LASER: polaczony" + (LaserOn ? "" : "\nSkrypt bazy " + (_llPeer == 0 ? "nie zna drona (ma inny statek?)" : _llNot ? "nie widzi tego lacza" : "milczy od " + Math.Min(9999, _netT - _llGot).ToString("0") + " s"));
            if (_llFree || _llAnt.Count == 0) return LaserText();
            string t = "LASER: rozlaczony, " + (_llPeer == 0 ? "szukam bazy" : "celuje");
            foreach (var x in _llAnt)
                t += "\n  " + SideOf(x.WorldMatrix.Up) + ": " + (!Ok(x) || !x.IsWorking ? "nie dziala" : x.Status == MyLaserAntennaStatus.Connected ? "polaczona, ale nie z baza" : x.Status == MyLaserAntennaStatus.OutOfRange ? "za daleko"
                    : x.Status == MyLaserAntennaStatus.Idle ? "czeka" : x.Status == MyLaserAntennaStatus.RotatingToTarget ? "obraca sie" : "szuka anteny bazy");
            return t;
        }

        // Turns the drone round its nose until the antenna that needs the least turning looks at the base. rad.
        double LinkRoll(Vector3D n)
        {
            if (!_ballKnown) return 0;
            Vector3D to = BallNow() - _p, q = to - n * Vector3D.Dot(to, n);
            if (q.Length() < 0.1 * to.Length()) return 0;      // straight to her or away from her: both antennas see her past the hull
            double best = 9;
            foreach (var a in _llAnt)
            {
                if (!Ok(a) || !a.IsWorking) continue;
                Vector3D u = a.WorldMatrix.Up, p = u - n * Vector3D.Dot(u, n);
                if (p.Length() < 0.3) continue;
                double r = Math.Atan2(Vector3D.Dot(p.Cross(q), n), Vector3D.Dot(p, q));
                if (Math.Abs(r) < Math.Abs(best)) best = r;
            }
            return best > 8 || Math.Abs(best) < 0.03 ? 0 : best;
        }

        // ---------- who is around ----------

        // Once a second. The base hears of enemies by name and place (WROG: she calls the combat drones), and the scanners of everybody else too (WIDZE).
        // Both go over the laser; the radio reaches only QuietRange.
        void Foes()
        {
            bool foe = ScanLook();
            foreach (var t in _ctcs) if (Ok(t) && t.IsWorking && t.HasTarget) foe |= See(t.GetTargetedEntity(), "kontroler");
            foreach (var c in _contacts) if (c.Rel == Enemy && _t - c.SeenT < TurretFresh) Mind(c.Id, Where(c), c.Vel, c.Name);
            foreach (var c in _contacts) if (c.Id > 0 && _t - c.SeenT < TurretFresh && !Friend(c.Rel)) Log(c.Rel == Enemy ? 'W' : 'N', c.Id, Where(c), c.Name);
            foreach (var e in _sensed) Stone(e);       // in every state, also while the AI blocks fly
            LogWrite();
            // The AI Defensive block sees farther than the turrets, but tells no place, only the id: then the base gets the place of the drone.
            foreach (var d in _defs)
            {
                var s = Ok(d) && d.IsWorking ? d.SearchEnemyComponent : null;
                if (s == null || !s.FoundEnemyId.HasValue) continue;
                foe = true;
                Foe had;
                if (!_foes.TryGetValue(s.FoundEnemyId.Value, out had) || _t - had.T > 10) { Mind(s.FoundEnemyId.Value, _p, Vector3D.Zero, "wrog w poblizu drona"); Log('?', s.FoundEnemyId.Value, _p, "kolo drona"); }
            }
            _foe = foe;
            if (foe)
            {
                _foeT = _t;
                var near = Nearest();
                _meet = near != null && _t - near.SeenT < 10 ? Where(near) : _p;
            }
            ShareTick(_v);
            // Seen without a link: told when it is there again.
            List<long> old = null;
            foreach (var f in _foes)
            {
                var e = f.Value;
                if (_t - e.T > 600) { if (old == null) old = new List<long>(); old.Add(f.Key); continue; }
                if (!e.New || _t - e.Told < LaserFoeSec || _llPeer == 0) continue;
                double age = _t - e.T;
                if (NetSend(_llPeer, "WROG", "id=" + f.Key + ";" + NetPut("poz", e.At) + NetPut("v", age > 30 ? Vector3D.Zero : e.V) + "nazwa=" + e.Name.Replace(';', ' ').Replace('=', ' ') + ";" + (age > 2 ? NetPut("wiek", age) : ""))) { e.Told = _t; e.New = false; _told++; }
            }
            if (old != null) foreach (var k in old) _foes.Remove(k);
        }
        int _told;             // reports the base got

        void Mind(long id, Vector3D at, Vector3D v, string name)
        {
            Foe f;
            if (!_foes.TryGetValue(id, out f)) { if (_foes.Count > 30) return; _foes[id] = f = new Foe(); }
            f.At = at; f.V = v; f.Name = name ?? ""; f.T = _t; f.New = true;
        }

        // ---------- what it has found: GPS lines in Custom Data of the Remote Control ----------
        // Not in this block: here GPS lines are the route.

        readonly Dictionary<string, string> _log = new Dictionary<string, string>();      // start of the line -> the line, still to be written
        readonly HashSet<string> _logged = new HashSet<string>();
        double _logT; bool _logNew;

        // kind: W enemy, N neutral, ? an enemy near the drone, place unknown, A asteroid, P planet. One line for each thing, with the last place and time.
        void Log(char kind, long id, Vector3D at, string name)
        {
            if (LogMax <= 0 || Attached) return;
            string key = "GPS:" + kind + " " + (Math.Abs(id) % 10000).ToString("0000") + " ";
            bool stone = kind == 'A' || kind == 'P';
            if (_logged.Add(key)) _logNew = true; else if (stone) return;
            name = (name ?? "").Replace(':', ' ').Replace('\n', ' ').Trim();
            if (name.Length > 13) name = name.Substring(0, 13).Trim();
            // The game takes 32 characters for a name.
            _log[key] = key + name + " " + DateTime.Now.ToString("dd.MM HH.mm", NetAny) + ":" + Whole(at, ":") + ":" + (kind == 'W' || kind == '?' ? "#FFFF3030" : kind == 'N' ? "#FFFFFFFF" : "#FFB08040") + ":";
        }

        // Something new within 5 s, new places of the known every 30 s: all of Custom Data goes over the network.
        void LogWrite(bool now = false)
        {
            if (_log.Count == 0 || !Ok(_rc) || !now && _t - _logT < (_logNew ? 5 : 30)) return;
            _logT = _t; _logNew = false;
            var lines = new List<string>(_rc.CustomData.Split('\n'));
            lines.RemoveAll(x => x.Trim().Length == 0 || x.Length > 11 && _log.ContainsKey(x.Substring(0, 11)));
            lines.AddRange(_log.Values);
            _log.Clear();
            int stones = 0, ships = 0;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                string x = lines[i];
                // Lines of the player stay.
                if (x.Length < 12 || !x.StartsWith("GPS:") || "WN?AP".IndexOf(x[4]) < 0 || x[5] != ' ' || x[10] != ' ') continue;
                if ((x[4] == 'A' || x[4] == 'P' ? ++stones : ++ships) > LogMax) lines.RemoveAt(i);
            }
            _rc.CustomData = string.Join("\n", lines);
        }

        // Shot at by somebody it does not see: the game does not say by whom, so for a while every neutral is a target of the turrets.
        // One blow, a crash too, shows in two looks at most; a later one is another blow.
        void Neutrals()
        {
            float hp = Hp();
            bool hit = _hp >= 0 && hp < _hp - 1 && _st != St.Dock && _st != St.Leave && !Attached;
            _hp = hp;
            if (_foe) _blowT = -1e9;
            if (hit && _t - _foeT >= NeutralWait)
            {
                if (_t - _blowT > NeutralGap) _blow0 = _t; else if (_t - _blow0 > 1.5) _neutT = _t;
                _blowT = _t;
            }
            _neut = NeutralOnHit && !Attached && _t - _neutT < NeutralKeep;
            foreach (var t in _turrets) if (Ok(t) && t.TargetNeutrals != _neut) try { t.TargetNeutrals = _neut; } catch (Exception) { Bad("Wiezyczki: ustaw recznie cele"); }
        }

        const int CellsMax = 4000;         // cells of the box of the grid looked through at the start; a bigger ship is measured by its terminal blocks only

        // Where the grid of the drone has blocks, each block once, and every cell of its armour.
        void Cells()
        {
            _cells.Clear();
            var g = Me.CubeGrid;
            Vector3I lo = g.Min, hi = g.Max, n = hi - lo + Vector3I.One;
            if ((long)n.X * n.Y * n.Z > CellsMax)
            {
                for (int i = 0; i < _own.Count; i++) if (_own[i].CubeGrid == g) _cells.Add(_own[i].Position);
                return;
            }
            for (int x = lo.X; x <= hi.X; x++)
                for (int y = lo.Y; y <= hi.Y; y++)
                    for (int z = lo.Z; z <= hi.Z; z++)
                    {
                        var at = new Vector3I(x, y, z);
                        var b = g.GetCubeBlock(at);
                        if (b != null ? b.Position == at : g.CubeExists(at)) _cells.Add(at);
                    }
        }

        // What the blocks of the grid have left. Armour the game does not show to a script: it counts while it is there,
        // so only a piece shot away is noticed, not one that is dented.
        float Hp()
        {
            float hp = 0;
            var g = Me.CubeGrid;
            for (int i = 0; i < _cells.Count; i++)
            {
                var c = g.GetCubeBlock(_cells[i]);
                if (c != null) hp += c.BuildIntegrity - c.CurrentDamage;
                else if (g.CubeExists(_cells[i])) hp += 2;
            }
            return hp;
        }

        // ---------- the way ahead ----------

        int _sweep, _eyeTurn;  // rays so far over the whole field of the cameras; whose turn it is, the way ahead or the field

        // One ray of a camera at the nose. By turns along the way it flies (the middle and round it: nothing to fly into) and over the whole field in front, to find
        // what lies aside. The second kind only when the camera has range left for the first: the way ahead never waits for it.
        // Flown by the player the nose tells where to look, and it is only for the log: what is in the way is the business of the player.
        void Peek()
        {
            bool hand = Hand;
            if (!hand && _st != St.Patrol && _st != St.Home && !(_st == St.Flee && _self)) return;
            // All cameras at the nose take turns: the one that has gathered the most range.
            IMyCameraBlock eye = null;
            foreach (var o in _eyes) if (Ok(o) && o.IsWorking && (eye == null || o.AvailableScanRange > eye.AvailableScanRange)) eye = o;
            if (eye == null) return;
            double s = _v.Length(), look = Math.Min(PeekM, 300 + 5 * s + s * s / (1.1 * Math.Max(0.5, _acc))), most = eye.RaycastDistanceLimit;
            if (hand) look = PeekM;
            if (most >= 0) look = Math.Min(look, most);
            double wide = most >= 0 ? Math.Min(PeekM, most) : PeekM;
            bool side = _eyeTurn % (hand ? 4 : 2) != 0;
            // With one or two cameras everything goes into the way ahead; with more the cameras save for the field while it has its turn.
            if (side && eye.AvailableScanRange < wide + (hand ? 20 : look)) { if (hand) return; _eyeTurn++; if (_eyes.Count > 2) return; side = false; }
            if (!side && eye.AvailableScanRange < look + 20) return;
            _eyeTurn++;
            Vector3D f = side || hand || s <= 5 ? eye.WorldMatrix.Forward : _v / s, a = Vector3D.CalculatePerpendicularVector(f), b = f.Cross(a), at;
            if (side)
            {
                // Points that fill the cone evenly and never repeat: every gap gets its ray in time.
                _sweep++;
                double cos = 1 - (1 - Math.Cos(MathHelper.ToRadians(Math.Max(0, eye.RaycastConeLimit - 1)))) * (_sweep * 0.7548776662 % 1), sin = Math.Sqrt(1 - cos * cos), w = 2 * Math.PI * (_sweep * 0.5698402910 % 1);
                at = eye.GetPosition() + (f * cos + (a * Math.Cos(w) + b * Math.Sin(w)) * sin) * wide;
            }
            else
            {
                // Every other one straight ahead, the rest round it, near and far.
                int k = hand ? 0 : _peek++ % 16;
                bool outer = k > 8;
                k = k % 2 == 0 ? 0 : k / 2 + 1;
                double w = k * Math.PI / 2 + (outer ? Math.PI / 4 : 0);
                at = eye.GetPosition() + f * look + (k == 0 ? Vector3D.Zero : (a * Math.Cos(w) + b * Math.Sin(w)) * (outer ? 40 : 12));
            }
            if (!eye.CanScan(at)) return;
            var e = eye.Raycast(at);
            if (e.IsEmpty() || _grids.Contains(e.EntityId)) return;
            bool grid = e.Type == BigGrid || e.Type == Boat;
            // Not the base itself: she has her own sphere. Nor what flies as the drone does.
            Vector3D c = e.BoundingBox.Center, hit = e.HitPosition.HasValue ? e.HitPosition.Value : c;
            if (_ballKnown && grid && Vector3D.Distance(c, BallNow()) < _ballR + 50) return;
            if (See(e, ByRay)) Mind(e.EntityId, e.Position, e.Velocity, e.Name);
            if (!grid && e.Type != MyDetectedEntityType.Asteroid && e.Type != MyDetectedEntityType.Planet) return;
            bool planet = e.Type == MyDetectedEntityType.Planet;
            Stone(e);
            if (hand) return;
            // Seen aside: kept as an obstacle while there is room for those on the way, and not the rock the base stands on.
            if (side && !_rocks.Exists(r => r.Id == e.EntityId) && (_rocks.Count >= 8 || _ballKnown && Vector3D.Distance(hit, BallNow()) < _ballR + RadioM)) return;
            double half = e.BoundingBox.HalfExtents.Length(), to = Vector3D.Distance(c, hit);
            // The box of an asteroid is much larger than the stone. How far the stone goes on this side the ray says; later rays make it larger.
            Bar(e.EntityId, c, planet ? to + 5000 : grid ? half + RockPad : Math.Min(half, to * 1.4) + RockPad, planet || !grid ? 3600 : 60, planet);
        }

        void Bar(long id, Vector3D c, double r, double sec, bool planet = false)
        {
            var k = _rocks.Find(x => x.Id == id);
            if (k == null)
            {
                if (_rocks.Count >= 12) _rocks.RemoveAt(0);
                _rocks.Add(k = new Rock { Id = id, R = r });
            }
            k.C = c; k.R = Math.Max(k.R, r); k.Till = _t + sec; k.Planet = planet;
        }

        // It cannot fly to q: something is there.
        bool Barred(Vector3D q) { return _rocks.Exists(k => Vector3D.Distance(q, k.C) < k.R); }

        // Once a second: a planet pulls. Her place the game tells; the gravity ends a few km farther out.
        void Gravity()
        {
            _rocks.RemoveAll(k => k.Till < _t);
            Vector3D c;
            if (_grav.Length() > FlyG && Ok(_rc) && _rc.TryGetPlanetPosition(out c)) Bar(-1, c, Vector3D.Distance(_p, c) + 1000, 3600, true);
        }

        // ---------- commands ----------

        void Command(string c)
        {
            _pilot = false; _msg = "";
            if (c == "patrol")
            {
                _hold = false; _auto = true; _why = "";
                if (Attached) { _stT = _t - PortSec; _nextT = 0; }
                else if (_ballKnown) Start(false); else { _homeWhy = Order; Enter(St.Home); }
                Save();
            }
            else if (c == "wroc" || c == "dok" || c == "dock")
            {
                _hold = false; _auto = false; _wantOut = false; _why = "";
                if (Attached) { if (_st != St.Docked) Enter(St.Docked); Save(); return; }
                _homeWhy = Order; _tries = 0;
                Enter(St.Home);
            }
            else if (c == "stop")
            {
                _hold = true; _auto = false; _wantOut = false; _why = "stop: nic nie robi sam, az dasz patrol albo wroc";
                Enter(Attached ? St.Docked : St.Idle);
            }
            else if (c == "odswiez")
            {
                double m = _mass;
                Release(_st != St.Docked); Scan(); _mass = m; Setup(); Cells(); _hp = -1;
                DockRadioStart(_con, false); Measure();
                if (_st == St.Docked) Release(false); else if (_st == St.Flee && !_self) Ai(true);
                _msg = "bloki ustawione od nowa";
            }
            else _msg = "nie znam: " + c;
        }

        // ---------- the route ----------

        // fresh: a new patrol, from the first place. Otherwise the one under way, with what the player has changed in Custom Data.
        void Route(bool fresh)
        {
            _routeText = Me.CustomData;
            if (fresh) { _wp = _leg = _cuts = 0; }
            _area = Number(Me, "Okolica", AreaKm) * 1000;
            var gps = new List<Vector3D>();
            foreach (var l in _routeText.Split('\n'))
            {
                var f = l.Trim().Split(':');
                Vector3D q;
                if (f.Length >= 5 && f[0].Trim().ToUpperInvariant() == "GPS" && LaserVec(f[2] + "," + f[3] + "," + f[4], out q)) gps.Add(q);
            }
            if (gps.Count > 0)
            {
                if (_random || _wp < 0 || _wp >= gps.Count) _wp = _leg = 0;
                // The player has moved the place it is at, in flight: there first.
                else if (_wp < _route.Count && Vector3D.Distance(_route[_wp], gps[_wp]) > 1) _leg = 0;
                _random = false; _route.Clear(); _route.AddRange(gps);
                return;
            }
            if (_random && !fresh && _route.Count > 0) return;
            _random = true; _route.Clear(); _wp = 0;
            double far = Number(Me, "Promien", RandomKm) * 1000;
            int n = (int)MathHelper.Clamp(Number(Me, "Punkty", RandomPoints), 1, 20);
            for (int tries = 0; _route.Count < n && tries < 200; tries++)
            {
                // Anywhere in the outer part of the ball: near the base there is nothing to scout.
                var d = new Vector3D(_rnd.NextDouble() * 2 - 1, _rnd.NextDouble() * 2 - 1, _rnd.NextDouble() * 2 - 1);
                double l = d.Length();
                if (l > 1 || l < 0.01) continue;
                Vector3D q = BallNow() + d / l * far * (0.4 + 0.6 * _rnd.NextDouble());
                if (!Barred(q)) _route.Add(q);
            }
        }

        // port: just left it, so it waits for its link first. In space it goes on from where it was.
        void Start(bool port)
        {
            bool fresh = port || _route.Count == 0 || _wp >= _route.Count;
            Route(fresh);
            _far = !port && !Close(RadioM); _toBase = false; _wait = 0; _waitT = _t; _waitAt = -1; _linkT = Math.Max(_linkT, _t - LinkStop);
            Enter(St.Patrol);
        }

        double _area;          // m

        // Where it flies to now: the place, or a corner of the lap round it. Every other lap is half as wide, and each lies in another plane: in time it sees
        // the whole neighbourhood.
        Vector3D Goal()
        {
            Vector3D q = _route[_wp];
            if (_random || _leg == 0) return q;
            double turn = 2 * Math.PI * _leg / AreaLegs, tilt = _lap * 1.1;
            Vector3D side = new Vector3D(Math.Cos(tilt), 0, Math.Sin(tilt)), up = new Vector3D(-Math.Sin(tilt) * 0.7, 0.71, Math.Cos(tilt) * 0.7);
            return q + (side * Math.Cos(turn) + up * Math.Sin(turn)) * _area * (_lap % 2 == 0 ? 1 : 0.5);
        }

        // place: on to the next place, the rest of the lap is left out.
        void Next(bool place = false)
        {
            _cuts = 0;
            if (_random) _wp++;
            else if (!place && _area > 0 && _leg < AreaLegs) _leg++;
            else
            {
                _lap++;
                // With one place it stays round it; otherwise to the next, and after the last from the first again.
                _wp = (_wp + 1) % _route.Count;
                _leg = _route.Count == 1 && _area > 0 ? 1 : 0;
            }
            Save();
        }

        // Why it has to go home, null = it need not.
        string Tired()
        {
            bool gun = false, las = false;
            foreach (var t in _turrets) gun |= Ok(t);
            foreach (var a in _llAnt) las |= Ok(a);
            string c = Limp();
            return c ?? (_charge < HomeCharge ? "malo pradu" : _reacs.Count > 0 && _uran < HomeUran ? "malo uranu"
                : NeedAmmo && _turrets.Count > 0 && !gun ? "wiezyczki zniszczone" : NeedAmmo && _turrets.Count > 0 && _ammo == 0 ? "brak amunicji" : NeedLink && !las ? "brak sprawnej anteny laserowej" : null);
        }

        // What it flies with is down to too little.
        string Limp()
        {
            for (int k = 0; k < 6; k++) if (_count[k] < MinThrust) return "uszkodzony naped";
            return _gyroOk < MinGyros ? "zyroskopy uszkodzone" : null;
        }

        string NotReady()
        {
            string c = Cant() ?? Tired();
            return c ?? (_charge < ReadyCharge ? "bateria sie laduje" : _llAt.Count == 0 && NeedLink ? "baza bez anteny laserowej" : null);
        }

        // Why it cannot fly at all, null = it can.
        string Cant() { return !Ok(_rc) ? "brak Remote Control" : _gyroOk == 0 ? "zyroskopy zniszczone" : _weak ? "brak ciagu w jedna strone" : _charge < DoomCharge ? "koniec pradu" : null; }

        // ---------- once a second ----------

        void Slow()
        {
            double max = 0, now = 0;
            bool rea = false;
            foreach (var b in _bats) if (Ok(b) && b.Enabled) { now += b.CurrentStoredPower; max += b.MaxStoredPower; }
            _uran = 0; _ammo = 0; _hurt = 0; _hurtTxt = "";
            foreach (var b in _own)
            {
                bool gone = b.Closed || !b.IsSameConstructAs(Me);
                if (!gone)
                {
                    for (int k = 0; k < b.InventoryCount; k++)
                    {
                        _items.Clear(); b.GetInventory(k).GetItems(_items);
                        foreach (var i in _items)
                            if (i.Type.TypeId.EndsWith("AmmoMagazine")) _ammo += (int)i.Amount;
                            else if (b is IMyReactor && i.Type.SubtypeId == "Uranium") _uran += (double)i.Amount;
                    }
                    var s = b.CubeGrid.GetCubeBlock(b.Position);
                    if (s != null && s.MaxIntegrity > 0 && (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity >= 0.99f) continue;
                }
                if (++_hurt <= 4) _hurtTxt += (_hurt > 1 ? ", " : "") + (gone ? "BRAK " : "") + b.CustomName;
            }
            foreach (var r in _reacs) rea |= Ok(r);
            _charge = max > 0 ? now / max : rea && _uran > 0 ? 1 : 0;
            // In the port the base gives the power; the uranium is for the way.
            bool burn = _st != St.Docked || !Attached || _charge < ReadyCharge || _charge < ReadyCharge + 0.1 && _reacs.Exists(r => Ok(r) && r.Enabled);
            foreach (var r in _reacs) if (Ok(r) && r.Enabled != burn) r.Enabled = burn;
            if (!Attached && Ok(_rc) && (_massT <= 0 || _t >= _massT)) { _mass = Math.Max(1, _rc.CalculateShipMass().PhysicalMass); _massT = 0; }
            Foes();
            Neutrals();
            Gravity();
            if (_st == St.Patrol && Me.CustomData != _routeText) Route(false);
            Refill();
        }

        // ---------- supplies, in the port ----------

        // It only brings in. What the player has put into a container of the drone stays there, and only the free room is filled.

        class Need { public IMyInventory To; public MyItemType What; public double N; public string Stuck; }
        readonly List<Need> _needs = new List<Need>();

        void Refill()
        {
            if (_st != St.Docked || !Attached) { _ammoTxt = ""; _ammoT = 0; return; }
            var host = _con.OtherConnector;
            if (_t < _ammoT || host == null) return;
            _ammoT = _t + AmmoSec; _ammoTxt = ""; _needs.Clear();
            var types = new List<MyItemType>();
            MyItemType shell = new MyItemType();
            bool any = false;
            foreach (var t in _turrets)
            {
                if (!Ok(t)) continue;
                var inv = t.GetInventory();
                types.Clear(); inv.GetAcceptedItems(types);
                if (types.Count == 0) continue;
                if (!any) { shell = types[0]; any = true; }
                Want(inv, types[0], 1e9);
            }
            // The guns first, then the containers beside them, then the spare.
            if (any) foreach (var b in _small) if (Ok(b)) Want(b.GetInventory(), shell, Number(b, "Amunicja", 1e9) - (double)b.GetInventory().GetItemAmount(shell));
            if (any && Ok(_box)) Want(_box.GetInventory(), shell, Number(_box, "Amunicja", AmmoDefault) - (double)_box.GetInventory().GetItemAmount(shell));
            var u = MyItemType.MakeIngot("Uranium");
            foreach (var r in _reacs) if (Ok(r)) Want(r.GetInventory(), u, Number(r, "Uran", UranDefault) - (double)r.GetInventory().GetItemAmount(u));
            if (_needs.Count == 0) return;
            // Only the ship it stands in, and not her guns and reactors: what is in them stays there.
            _stores.Clear(); GridTerminalSystem.GetBlocksOfType(_stores, b => b.HasInventory && b.IsSameConstructAs(host) && !(b is IMyUserControllableGun) && !(b is IMyReactor) && !Ignored(b));
            foreach (var b in _stores)
                for (int k = 0; k < b.InventoryCount; k++)
                {
                    var inv = b.GetInventory(k);
                    foreach (var n in _needs)
                    {
                        if (n.N < 0.1) continue;
                        _items.Clear(); inv.GetItems(_items);
                        foreach (var i in _items)
                        {
                            if (n.N < 0.1 || i.Type != n.What) continue;
                            // She has it, but no conveyor leads there, or only a small one.
                            if (!inv.CanTransferItemTo(n.To, n.What)) { n.Stuck = ((IMyTerminalBlock)n.To.Owner).CustomName; continue; }
                            double q = Math.Min(n.N, (double)i.Amount);
                            if (inv.TransferItemTo(n.To, i, (MyFixedPoint)q)) n.N -= q;
                        }
                    }
                }
            double left = 0, ur = 0;
            string stuck = "";
            foreach (var n in _needs) if (n.N >= 0.1) if (n.Stuck != null) stuck = "Nie dochodzi z bazy: " + n.Stuck + " (przenosniki)\n"; else if (n.What == u) ur += n.N; else if (n.What == shell) left += n.N;
            if (ur > 0) _ammoTxt = "Uran: w bazie brakuje " + ur.ToString("0.#") + " kg\n";
            _ammoTxt += stuck;
            if (left >= 1) _ammoTxt += Ask(shell, (int)Math.Ceiling(left), host);
        }

        // Not more than there is room for: a full container is no reason to order.
        void Want(IMyInventory to, MyItemType what, double n)
        {
            // Uranium is asked for by the kg and always fits; the ammunition by what there is room for.
            if (what.TypeId.EndsWith("AmmoMagazine"))
            {
                double vol = what.GetItemInfo().Volume;
                n = Math.Min(n, vol > 0 ? Math.Floor(((double)to.MaxVolume - (double)to.CurrentVolume) / vol + 1e-6) : n < 1e8 ? n : 0);
            }
            if (n >= 0.1) _needs.Add(new Need { To = to, What = what, N = n });
        }

        // What the base does not have, less what her assemblers have in their queues already.
        string Ask(MyItemType what, int n, IMyTerminalBlock host)
        {
            string t = "Amunicja: w bazie brakuje " + n + " szt.";
            if (!OrderAmmo) return t;
            _asm.Clear(); GridTerminalSystem.GetBlocksOfType(_asm, a => a.IsSameConstructAs(host) && a.IsFunctional && a.Enabled && a.Mode == MyAssemblerMode.Assembly && !Ignored(a));
            IMyAssembler who = null;
            MyDefinitionId id, use = new MyDefinitionId();
            int wait = 0;
            foreach (var a in _asm)
            {
                if (!Blueprint(a, what.SubtypeId, out id)) continue;
                _queue.Clear(); a.GetQueue(_queue);
                foreach (var q in _queue) if (q.BlueprintId == id) wait += (int)q.Amount;
                if (who == null && !a.Repeating) { who = a; use = id; }
            }
            if (wait >= n) return t + ", w kolejce " + wait;
            if (who == null) return t + ", nie ma kto zrobic";
            who.AddQueueItem(use, (double)(n - wait));
            return t + ", zamowiono " + (n - wait);
        }

        // The blueprint that makes this item in this assembler: the one written in AmmoBlueprints, without an entry the name of the item.
        bool Blueprint(IMyAssembler a, string item, out MyDefinitionId id)
        {
            id = new MyDefinitionId();
            string name = item;
            string[] map = AmmoBlueprints.Split(',');
            for (int i = 0; i < map.Length; i++)
            {
                int eq = map[i].IndexOf('=');
                if (eq > 0 && map[i].Substring(0, eq).Trim() == item) { name = map[i].Substring(eq + 1).Trim(); break; }
            }
            if (!MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + name, out id)) return false;
            try { return a.CanUseBlueprint(id); } catch (Exception) { return false; }
        }

        // ---------- radio silence ----------

        // QuietRange everywhere but on the way in or out of the port, and near the base without the laser: by radio the two find each other again. In the port it is silent: the messages go through the connector.
        void Antenna()
        {
            double want = QuietRange, far = _ballKnown ? Vector3D.Distance(_p, BallNow()) + 500 : 2000;
            bool port = _st == St.Leave || _st == St.Dock || _st == St.Home || _st == St.Patrol && (!_far || !_linked) || _st == St.Idle && !_linked;
            if (port && (!_ballKnown || Close(RadioM))) want = Math.Max(2000, far);
            if (_t < _loudT) want = Math.Max(want, _loudR);
            want = Math.Max(want, Sos());
            foreach (var a in _ants)
            {
                if (!Ok(a)) continue;
                if (!Attached && Math.Abs(a.Radius - want) > (want > QuietRange ? 50 : 0.5)) a.Radius = (float)want;
                if (a.EnableBroadcasting == Attached) a.EnableBroadcasting = !Attached;
            }
        }

        // Nobody finds a silent wreck: what cannot get home says now and then where it is. Not while an enemy is near. The range of the call, 0 = none.
        double Sos()
        {
            bool sos = SosRange > 0 && !Attached && !_foe && !_pilot && (_st == St.Stuck || _st == St.Home && _why.Contains("zabierz mnie"));
            if (!sos) _sosT = -1e9;
            else if (_t - _sosT >= SosEvery) _sosT = _t;
            bool on = sos && _t - _sosT < SosOn;
            string text = sos ? Me.CubeGrid.CustomName + ": " + _why : "";
            foreach (var b in _beacons)
            {
                if (!Ok(b)) continue;
                float r = on ? SosRange : QuietRange;
                if (Math.Abs(b.Radius - r) > 0.5) b.Radius = r;
                if (text != _sosWas) b.HudText = text;
            }
            _sosWas = text;
            return on ? SosRange : 0;
        }

        // colour 0 green, 1 blue, 2 yellow, 3 orange, 4 red, and how fast they blink.
        void Lights()
        {
            if (!StatusLights) return;
            int c; float blink = 0;
            if (_st == St.Stuck) { c = 3; blink = 0.5f; }
            else if (_st == St.Flee || _foe || _neut) { c = 4; blink = 0.5f; }
            else if (_hurt > 0) { c = 3; blink = 1.5f; }
            else if (_st == St.Patrol && !_toBase) c = 1;
            else if (_st == St.Docked ? _auto && NotReady() != null : _why.Length > 0) { c = 2; blink = 1.5f; }
            else c = 0;
            foreach (var l in _lights)
            {
                if (!Ok(l)) continue;
                if (!l.Enabled) l.Enabled = true;
                if (l.Color != Moods[c]) l.Color = Moods[c];
                if (Math.Abs(l.BlinkIntervalSeconds - blink) > 0.01f) l.BlinkIntervalSeconds = blink;
                if (Math.Abs(l.BlinkLength - 50) > 0.5f) l.BlinkLength = 50;
            }
        }

        // Where the base is now, from her last answer. For flying; the warhead asks NearBase.
        Vector3D BallNow() { return _ball + _ballV * Math.Min(_t - _ballT, 60); }
        // Her speed to go with that place: none once the place is no longer moved on.
        Vector3D BallVel() { return _t - _ballT < 60 ? _ballV : Vector3D.Zero; }

        // ---------- the port of this manoeuvre ----------

        // Beside the hull only the answers about this one port count: another port in an answer must not move the axis.
        // Without answers the drone goes on with the last one, moved on at the speed the port had.
        long _pin;
        MatrixD _pm = MatrixD.Identity;
        Vector3D _pv, _pw, _pBar = new Vector3D(0, -1, 0);
        bool _pGo, _pWorks;
        double _pT = -1e9;

        void PinTake()
        {
            // Never an answer older than what it has: the port measured at the moment of letting go is newer.
            if (_pin == 0 || !DockHasPort || _dpPort != _pin || _t - DockAge <= _pT) return;
            _pm = _dpMsg.Item1; _pv = _dpMsg.Item2; _pw = _dpMsg.Item3; _pT = _t - DockAge;
            _pGo = _dpMsg.Item6.Item1; _pWorks = _dpMsg.Item6.Item2; _pBar = _dpMsg.Item6.Item6;
        }

        double PinAge { get { return _t - _pT; } }

        MatrixD PinNow()
        {
            var m = _pm;
            double age = Math.Min(PinAge, 60), turn = _pw.Length();
            Vector3D at = m.Translation + _pv * age;
            if (turn > 1e-6) m *= MatrixD.CreateFromAxisAngle(_pw / turn, turn * Math.Min(age, 3));
            m.Translation = at;
            return m;
        }

        void Measure()
        {
            // Without the Remote Control the programmable block knows enough to brake.
            bool rc = Ok(_rc);
            MatrixD m = rc ? _rc.WorldMatrix : Me.WorldMatrix;
            _p = rc ? _rc.CenterOfMass : Me.GetPosition();
            _v = rc ? _rc.GetShipVelocities().LinearVelocity : (Vector3D)Me.CubeGrid.LinearVelocity;
            _n = Ok(_con) ? _con.WorldMatrix.Forward : m.Backward;
            _g = Perp(m.Up, _n);
            _grav = rc ? _rc.GetNaturalGravity() : Vector3D.Zero;
            _dir[0] = m.Right; _dir[1] = m.Left; _dir[2] = m.Up; _dir[3] = m.Down; _dir[4] = m.Backward; _dir[5] = m.Forward;
            if (_t >= _thrT) Thrusters();
            double low = double.MaxValue;
            for (int k = 0; k < 6; k++) low = Math.Min(low, _force[k]);
            _weak = low < 1;
            _acc = low * MaxPush / _mass;
        }

        // Every question to a block costs the server time: asked twice a second, remembered in between.
        void Thrusters()
        {
            _thrT = _t + 0.5; _gx = float.NaN;
            for (int k = 0; k < 6; k++) { _force[k] = 0; _count[k] = 0; }
            _gyroOk = 0; _side6.Clear(); _set.Clear();
            for (int i = 0; i < _thr.Count; i++)
            {
                if (!Ok(_thr[i])) { _side6.Add(0); _set.Add(0); continue; }
                int side = Side(_thr[i]);
                _side6.Add(side); _set.Add(_thr[i].ThrustOverridePercentage);
                if (Usable(_thr[i])) { _count[side]++; _force[side] += _thr[i].MaxEffectiveThrust; }
            }
            for (int i = 0; i < _gyros.Count; i++) if (Usable(_gyros[i])) _gyroOk++;
        }

        // Which of the six directions this thruster pushes the drone in.
        int Side(IMyThrust t)
        {
            Vector3D d = t.WorldMatrix.Backward;
            for (int k = 0; k < 5; k++) if (Vector3D.Dot(d, _dir[k]) > 0.7) return k;
            return 5;
        }

        // ---------- states ----------

        void Watch()
        {
            if (Ok(_rc) && _rc.IsUnderControl && (_rc.MoveIndicator.LengthSquared() > 0.01f || _rc.RotationIndicator.LengthSquared() > 0.01f || Math.Abs(_rc.RollIndicator) > 0.01f))
            {
                Enter(St.Idle);
                _pilot = true; _handT = _t; _why = "przejales stery";
                return;
            }
            string c = Cant();
            if (c == null || _st == St.Stuck) { if (_st != St.Stuck) _cantT = -1; return; }
            // A few seconds: a block that was just switched on does not work yet.
            if (_cantT < 0) _cantT = _t;
            if (_t - _cantT > 3) { _why = c + ", zabierz mnie"; Enter(Attached ? St.Docked : St.Stuck); }
        }

        void Enter(St s)
        {
            if (!Flying) _flyT = _t;
            if (_st == St.Dock || _st == St.Leave) _hp = -1;       // what it lost touching the port is not a hit
            _lostT = -1; _seekN = 0;
            _st = s; _stT = _t; _back = false; _missT = 0; _magT = -1; _stallT = 0; _offT = 0; _bestD = 1e9; _lined = false; _nearPort = false; _cantT = -1;
            if (s != St.Docked) _wantOut = false;
            if (s != St.Idle) _pilot = false;
            if (s != St.Leave && s != St.Dock) { _pin = 0; DockRadioKeep(0); }
            Release(s != St.Docked);
            _self = false; _aiT = _t;
            Ai(s == St.Flee);
            // The script flies with the dampeners off; the AI blocks and a parked drone want them on.
            if (Ok(_rc)) _rc.DampenersOverride = s == St.Idle || s == St.Docked || s == St.Flee;
            if (s == St.Docked)
            {
                _tries = 0; _ammoT = 0; _moorT = 0; _rocks.RemoveAll(k => !k.Planet);
                // How it stands here: the next time it comes in turned the same way.
                var o = _con.OtherConnector;
                if (o != null) { _seatPort = o.EntityId; _seatUp = Vector3D.TransformNormal(Perp(_g, o.WorldMatrix.Forward), MatrixD.Transpose(o.WorldMatrix)); }
            }
            Save();
        }

        // Overrides off. on: the drone flies or hangs in space; otherwise it is parked in the port,
        // where running thrusters and gyros would push the base.
        void Release(bool on)
        {
            _thrT = 0; _set.Clear(); _gx = float.NaN;
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) { _thr[i].ThrustOverridePercentage = 0; _thr[i].Enabled = on; }
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed)
                {
                    var g = _gyros[i];
                    g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false; g.Enabled = on;
                }
        }

        void RunAway(St after)
        {
            _after = after; _why = "";
            // Without a place for the enemy: back where it came from, there was nobody.
            var c = Nearest();
            _fleeDir = c != null && _t - c.SeenT < 10 ? _p - Where(c) : -_v;
            _fleeDir = _fleeDir.LengthSquared() > 1 ? Vector3D.Normalize(_fleeDir) : _dir[4];
            Enter(St.Flee);
        }

        void GoHome(string why) { _homeWhy = why; _why = ""; _tries = 0; Enter(St.Home); }

        void Step()
        {
            if (Attached && _st != St.Docked && _st != St.Leave && _st != St.Dock) { _why = ""; Enter(St.Docked); return; }
            switch (_st)
            {
                case St.Idle:
                    if (Ok(_rc) && _rc.IsUnderControl) { _handT = _t; break; }
                    if (_hold) break;
                    // The player has let go of the controls: on with what it was doing.
                    if (_pilot)
                    {
                        double wait = ManualSec - (_t - _handT);
                        if (wait > 0) { _why = "reczne sterowanie, sam za " + wait.ToString("0") + " s"; break; }
                        if (_auto && _ballKnown) { _why = ""; Start(false); } else GoHome("nikt nie steruje");
                        break;
                    }
                    if (_foe) { if (_auto || _ballKnown) RunAway(_auto ? St.Patrol : St.Home); }
                    break;

                case St.Docked:
                    if (!Attached) { _why = "odpiety recznie"; Enter(St.Idle); break; }
                    if (!_auto) { _wantOut = false; if (!_hold) _why = ""; break; }
                    string no = _foe ? "wrog przy bazie" : NotReady();
                    if (no != null) { _why = "patrol czeka: " + no; _wantOut = false; break; }
                    double rest = Math.Max(_stT + PortSec, _nextT) - _t;
                    if (rest > 0) { _why = "patrol za " + rest.ToString("0") + " s" + (_t < _nextT ? ": nie bylo lacza laserowego" : ""); break; }
                    _wantOut = true;
                    if (!DockGo || _dpPort != Mate() || _dpMsg.Item3.Length() >= 0.005) { _why = DockHasPort ? "czekam na zgode bazy" : "czekam na sygnal bazy"; break; }
                    _why = "";
                    _upLocal = _seatUp;        // out the way it stands: the connector is not in the middle of the drone
                    // The port it really stands in, as it is now and moving as the drone moves with it: enough to get out without the radio.
                    var oc = _con.OtherConnector;
                    Vector3I of = Base6Directions.GetIntVector(oc.Orientation.Forward), os = oc.Max - oc.Min + Vector3I.One;
                    _pin = oc.EntityId; _pm = oc.WorldMatrix; _pT = _t; _pBar = new Vector3D(0, -1, 0);
                    _pm.Translation += _pm.Forward * (Math.Abs(of.X * os.X + of.Y * os.Y + of.Z * os.Z) * oc.CubeGrid.GridSize * 0.5);
                    // Locked to her the drone turns as the base turns.
                    _pw = Ok(_rc) ? _rc.GetShipVelocities().AngularVelocity : Vector3D.Zero;
                    _pv = _v + _pw.Cross(_pm.Translation - _p);
                    DockRadioKeep(_pin);
                    Enter(St.Leave);
                    break;

                case St.Leave:
                    if (Attached) { _con.Disconnect(); _con.Enabled = false; break; }
                    if (Corridor(true)) { if (_auto) Start(true); else GoHome(Order); }
                    break;

                case St.Patrol:
                    Patrol();
                    break;

                case St.Flee:
                    Flee();
                    break;

                case St.Home:
                    Home();
                    break;

                case St.Dock:
                    if (!Ok(_con)) GiveUp("connector uszkodzony, odlatuje");
                    else if (Attached)
                    {
                        if (Mate() == _pin) { _why = ""; Enter(St.Docked); break; }
                        _con.Disconnect();
                        GiveUp("to nie moj port, odlatuje");
                    }
                    // No answer about this port, or the base gives another one or none: out along the last axis, then it asks anew.
                    // It stays on that axis, moved on at the last speed of the port, until it is out of the lane: no turn to another port in there.
                    MatrixD pt = PinNow();
                    double outD = Vector3D.Dot(_p - pt.Translation, pt.Forward);
                    if (PinAge > 3) GiveUp("zgubiony sygnal portu, odlatuje");
                    else if (!_pWorks) GiveUp("port zajety albo bez pradu, odlatuje");
                    else if (!_pGo || _pw.Length() >= 0.005) GiveUp("baza cofnela zgode, odlatuje");
                    else if (_pBar.Y >= 0 && _pBar.X < outD) GiveUp("cos stoi przed portem, odlatuje");
                    // Held by the magnet of the port: since when, without a break.
                    bool near = !_back && Ok(_con) && _con.Status == MyShipConnectorStatus.Connectable;
                    long other = near && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0;
                    if (other != 0 && other != _pin) { GiveUp("to nie moj port, odlatuje"); near = false; }
                    // Its own port, with her consent, in reach of the magnet: locked at once, before anything can call the approach off.
                    if (!near) _magT = -1;
                    else
                    {
                        if (_magT < 0) _magT = _t;
                        _con.Connect();
                        if (Attached && Mate() == _pin) { _why = ""; Enter(St.Docked); break; }
                        // In the magnet and it does not lock: out, the lane is not held for good.
                        if (_t - _magT > 3) GiveUp("port nie zapina, poprawiam podejscie nr " + (_tries + 2));
                    }
                    if (Corridor(_back) && _back) { Enter(St.Home); break; }
                    break;

                case St.Stuck:
                    Drive(-_v);
                    if (Cant() != null) _cantT = -1;
                    else { if (_cantT < 0) _cantT = _t; if (_t - _cantT > 3) GoHome("po awarii"); }
                    break;
            }
        }

        // Beside the hull the base hides her own antenna. So it waits out in the open, on the side where that antenna stands, each time farther away, and
        // turned with its side to her: then one of its two antennas looks straight at the base.
        void WaitLink()
        {
            if (_wait >= LinkPlaces.Length) { _nextT = _t + LinkAgain; GoHome("brak lacza laserowego"); return; }
            Vector3D ball = BallNow(), side = _llAt.Count > 0 ? _llAt[0] + _llVel * Math.Min(_netT - _llGot, 60) - ball : Vector3D.Zero;
            // An antenna in the middle of the base, or none known: the side it is on.
            if (side.Length() < 5) side = _p - ball;
            if (side.Length() < 1) side = _g;
            side.Normalize();
            if (_wait == 2) side = -side;
            Vector3D q = ball + side * (_ballR + LinkPlaces[_wait]), to = Vector3D.Normalize(ball - _p);
            double left = Vector3D.Distance(_p, q);
            if (left > 100) Fly(q, BallVel());
            else { GoTo(q, BallVel()); Aim(Perp(_dir[5], to), Vector3D.Zero, true); }
            if (_waitAt < 0 && left < 50) { _waitAt = _t; _llTryT = Math.Min(_llTryT, _netT - LaserTry + 3); }
            _why = "czekam na lacze laserowe, miejsce " + (_wait + 1) + "/" + LinkPlaces.Length + ": " + (Vector3D.Distance(_p, ball) - _ballR).ToString("0") + " m od bazy";
            // Something in the way: after 2 min the next place.
            if (_linked && _llPeer != 0) return;
            if (_waitAt >= 0 ? _t - _waitAt > LinkPlaceSec : _t - _waitT > 120) { _wait++; _waitT = _t; _waitAt = -1; }
        }

        void Patrol()
        {
            if (!_ballKnown) { GoHome("nie wiem, gdzie jest baza"); return; }
            // Beside the base it does not lead the enemy away into the dark: back into the port.
            if (_foe) { if (_far) RunAway(St.Patrol); else GoHome("wrog przy bazie"); return; }
            string tired = Tired();
            if (tired != null) { GoHome(tired); return; }
            if (!_far)
            {
                // Beside the base, where the radio still tells the two antennas of each other.
                if (_linked && _llPeer != 0 && _t - _upT > LinkFirm || !NeedLink && _t - _stT > LinkWait) _far = true;
                else { WaitLink(); return; }
            }
            Vector3D ball = BallNow();
            if (_toBase)
            {
                // The link again for a few seconds: on with the patrol. The second time on the way to the same place something stands between: the next place.
                if (_t - _upT > 5) { _toBase = false; if (++_cuts >= 2) Next(true); }
                else if (Close(RadioM)) { _toBase = _far = false; _wait = 0; _waitT = _t; _waitAt = -1; return; }
            }
            else if (NeedLink && _t - _linkT > LinkLost) _toBase = true;
            else if (NeedLink && _t - _linkT > LinkStop)
            {
                // Something stands between: it flies aside, neither nearer nor farther, and comes out from behind it. Its side is to the base then, so an antenna
                // looks straight at her and the module aims again and again. To the side where the goal lies; the next time to the other one.
                Vector3D to = Vector3D.Normalize(ball - _p);
                if (_sideT < _linkT) { _sideT = _t; _side = Perp(Goal() - _p, to) * (_sideN++ % 2 == 0 ? 1 : -1); }
                _side = Perp(_side, to);
                Fly(_p + _side * 3000, Vector3D.Zero);
                _why = "lacze zerwane: lece w bok, powrot za " + (LinkLost - _t + _linkT).ToString("0") + " s";
                return;
            }
            // What is barred is left out. Once through all of them in a run at most: round a GPS place there is no end.
            double near = _random || _area <= 0 ? ArriveM : Math.Min(ArriveM, _area / 4);
            int all = _random ? _route.Count : _route.Count * (AreaLegs + 1);
            for (int i = 0; i <= all && _wp < _route.Count && (Barred(Goal()) || Vector3D.Distance(_p, Goal()) < near); i++) Next();
            if (_wp >= _route.Count) { GoHome("trasa przeleciana"); return; }
            Vector3D q = _toBase ? ball : Goal();
            if (!_toBase && (Barred(q) || Vector3D.Distance(_p, q) < near))
            {
                // Nowhere to go for now (an enemy was there, a rock), or one place without a neighbourhood: it stands and watches.
                Drive(-_v); Aim(_dir[5], Vector3D.Zero, true);
                _why = Barred(q) ? "rejon zasloniety albo byl tam wrog, czekam" : "na miejscu, pilnuje";
                return;
            }
            double d = Vector3D.Distance(_p, q);
            Fly(q, Vector3D.Zero);
            _why = _toBase ? "szukam lacza: lece w strone bazy" : (_leg > 0 && !_random ? "okolica punktu " : "punkt ") + (_wp + 1) + "/" + _route.Count + (_random ? " (losowy)" : _leg > 0 ? ", odcinek " + _leg + "/" + AreaLegs : "") + ", " + (d / 1000).ToString("0.0") + " km";
            if (!_toBase && NeedLink && _t - _linkT > 5) _why += "\nbez lacza, szukam za " + Math.Max(0, LinkStop - _t + _linkT).ToString("0") + " s";
        }

        // The AI blocks fly. When they do not (broken, or switched off on this server) the script does it, straight away from the enemy.
        void Flee()
        {
            if (_t - _foeT > CalmSec)
            {
                // What it met stands there for a while yet: round it.
                Bar(-2, _meet, AvoidM, AvoidSec);
                string tired = Tired();
                if (_after == St.Home || tired != null) GoHome(tired ?? Order);
                else Start(false);
                return;
            }
            _why = "wrog " + (_t - _foeT).ToString("0") + " s temu";
            if (!_self)
            {
                if (AiFlies()) _aiT = _t;
                else if (_t - _aiT > 4) { _self = true; Ai(false); if (Ok(_rc)) _rc.DampenersOverride = false; }
                return;
            }
            var c = Nearest();
            if (c != null && _t - c.SeenT < 10) { Vector3D a = _p - Where(c); if (a.LengthSquared() > 1) _fleeDir = Vector3D.Normalize(a); }
            GoTo(_p + _fleeDir * 10000, Vector3D.Zero);
            Ahead(_fleeDir);
        }

        void Home()
        {
            // So near she protects it better than any flee.
            if (_foe && !Close(BaseGuardM)) { RunAway(St.Home); return; }
            if (!DockHasPort)
            {
                // Far away the base may not be heard: back to where it was.
                // Silence: asks as one that wants in, then the radio forgets the old base after 10 s and any base may answer.
                Vector3D ball = BallNow();
                double way = Vector3D.Distance(_p, ball), stop = _ballR + 150;
                _nearPort = DockAge > 5 && Close(RadioM);
                if (_ballKnown && way > stop + 20) { _why = "wracam w zasieg bazy, " + (way / 1000).ToString("0.0") + " km"; Fly(ball + (_p - ball) * (stop / way), Vector3D.Zero); return; }
                _nearPort = DockAge > 5;
                Hold();
                if (DockAge <= 5) { _why = "czekam na wolny port"; _lostT = -1; return; }
                // Silence where she should be, or it never knew of one: now and then it asks farther, each time for 3 s.
                if (_lostT < 0) { _lostT = _t; _seekT = _t + SeekWait; }
                _why = "szukam bazy: brak odpowiedzi";
                if (_t > _seekT) { _loudR = SeekRanges[_seekN++ % SeekRanges.Length]; _loudT = _t + 3; _seekT = _t + SeekSec; }
                return;
            }
            MatrixD port = DockPortNow();
            Vector3D f = port.Forward, q = port.Translation + f * StandDist(port), qv = DockSpeed + _dpMsg.Item3.Cross(q - port.Translation);
            // A long way it flies nose first. Near the port it turns the connector to it.
            double far = Vector3D.Distance(_p, q);
            if (far > TurnM) Fly(q, qv); else { GoTo(q, qv); Aim(-f, Vector3D.Zero); }
            _nearPort = far < 150;
            if (!Ok(_con)) { _why = "connector uszkodzony, zabierz mnie"; return; }
            if (_tries >= MaxTries) { _why = "nie moge zadokowac, zabierz mnie"; return; }
            _why = far > 1000 ? "do portu " + (far / 1000).ToString("0.0") + " km" : _why.StartsWith("czekam") || _why.StartsWith("wracam w") || _why.StartsWith("szukam") || _why.StartsWith("do portu") ? "" : _why;
            if (far > 1.5 || (_v - qv).Length() > 0.3 || Vector3D.Dot(_n, f) > -0.998) return;
            if (!DockGo || _dpMsg.Item3.Length() >= 0.005) { _why = !_dpMsg.Item6.Item2 ? "czekam: port zajety albo bez pradu" : "czekam na zgode bazy"; return; }
            // Where it has stood it fits turned the same way; in a new port square to the blocks of the base, the nearest of the four ways.
            _upLocal = Vector3D.TransformNormal(Perp(_g, f), MatrixD.Transpose(port));
            if (_dpPort == _seatPort) _upLocal = _seatUp;
            else _upLocal = Math.Abs(_upLocal.X) > Math.Abs(_upLocal.Y) ? new Vector3D(Math.Sign(_upLocal.X), 0, 0) : new Vector3D(0, _upLocal.Y < 0 ? -1 : 1, 0);
            _pin = _dpPort; _pT = -1e9; PinTake(); DockRadioKeep(_pin);
            Enter(St.Dock);
        }

        // A connector pulls again 4 s after it let go. Switched off it does not: off while the drone flies out of the port.
        void Magnet()
        {
            if (!Ok(_con) || Attached) return;
            bool on = !(_st == St.Leave || _st == St.Dock && _back);
            if (!on) { MatrixD m = PinNow(); on = Vector3D.Dot(_con.GetPosition() + _n * _face - m.Translation, m.Forward) > 6; }
            if (_con.Enabled != on) _con.Enabled = on;
        }

        // Out of the corridor again; every approach counts once.
        void GiveUp(string why)
        {
            if (_back) return;
            _back = true; _stT = _t; _tries++;
            _why = why;
        }

        // No port to fly to: stands still, beside the base as she moves.
        void Hold()
        {
            Drive(Avoid(DockAge < 30 ? DockSpeed : Vector3D.Zero) - _v);
            Aim(_n, Vector3D.Zero);
        }

        // Velocity of a point that moves with the port of this manoeuvre.
        Vector3D PointV(MatrixD port, Vector3D p) { return _pv + _pw.Cross(p - port.Translation); }

        // On the axis of the port, outside the sphere around the base.
        double StandDist(MatrixD port)
        {
            if (!_ballKnown) return StandOff + 10;
            Vector3D o = port.Translation - BallNow();
            double r = _ballR + Clearance + 7, b = Vector3D.Dot(o, port.Forward), s = b * b - o.LengthSquared() + r * r;
            return Math.Max(StandOff, s > 0 ? -b + Math.Sqrt(s) : 0);
        }

        // Flies along the axis of the port, connector first to the port. True at the outer end.
        bool Corridor(bool leave)
        {
            MatrixD port = PinNow();
            Vector3D f = port.Forward, up = Perp(Vector3D.TransformNormal(_upLocal, port), f);
            // Where the centre of mass has to be for the two connectors to meet.
            Vector3D c = Ok(_con) ? _con.GetPosition() + _n * _face - _p : _n * 2;
            Vector3D goal = port.Translation + f * Vector3D.Dot(c, _n) - up * Vector3D.Dot(c, _g) + f.Cross(up) * Vector3D.Dot(c, _n.Cross(_g));
            Vector3D x = _p - goal, u = _v - PointV(port, goal);
            double d = Vector3D.Dot(x, f);
            // The last metres brisker: a few cm off, a weak push hardly moves it.
            bool near = !leave && d < 6;
            if (near) _tau = LaneTau;
            Vector3D lat = x - f * d, side = lat * (near ? -0.8 : -0.4);
            double off = lat.Length(), l = side.Length(), lean = Vector3D.Dot(_n, -f), want;
            if (l > 1) side /= l;
            _dbg = "";
            if (leave)
            {
                // Out it keeps the turn it has: turning inside the port would hit its walls.
                Aim(d < 3 ? _n : -f, d < 3 ? Vector3D.Zero : up);
                if (PinAge < 3 && _pBar.Y > Vector3D.Dot(_p - port.Translation, f))
                {
                    // The way out is barred: stands still beside the base until it is free.
                    _why = "czekam: droga od portu zaslonieta";
                    Drive(side - u);
                    return false;
                }
                if (_why.StartsWith("czekam")) _why = "";
                want = d < 3 ? 1.5 : CorridorSpeed;
                Drive(f * Math.Min(want, 0.6 + _acc * (_t - _stT)) + side - u);
                return Vector3D.Dot(_p - port.Translation, f) > StandDist(port) - 1;
            }
            Aim(-f, up);
            // Gentle braking on the last 6 m: real speed runs about a second behind the wanted one, and it has to be centred by then.
            want = -Math.Min(CorridorSpeed, Math.Sqrt(TouchSpeed * TouchSpeed + 2 * Math.Min(0.15, 0.2 * _acc) * Math.Max(0, Math.Min(d, 6) - 1.5) + 2 * Math.Min(0.4, 0.25 * _acc) * Math.Max(0, d - 6)));
            // Not in line yet: wait there. The room for error shrinks towards the port.
            // 2 m before the port it stops until it is centred: a block may stand right beside the last metres.
            double tol = d > 2.5 ? 0.15 + 0.05 * d : 0.12, roll = Vector3D.Dot(_g, up);
            bool held = Ok(_con) && _con.Status == MyShipConnectorStatus.Connectable;
            _lined = off < tol && lean > 0.995 && (d > 8 || roll > 0.99);
            // Nearly in line, without a break: after 4 s of that on it goes all the same, the magnet forgives that much.
            _offT = !_lined && off < 0.3 && lean > 0.98 && roll > 0.98 ? _offT + _dt : 0;
            bool go = _lined || _offT > 4;
            _dbg = "Podejscie: " + d.ToString("0.00") + " m do czola, bok " + off.ToString("0.00") + " m, kat " + (Math.Acos(Math.Min(1, lean)) * 57.3).ToString("0.0")
                + ", obrot " + (Math.Acos(MathHelper.Clamp(roll, -1, 1)) * 57.3).ToString("0.0") + (held ? ", MAGNES" : go ? ", w osi" : ", ustawiam sie");
            if (held) { Drive(side - u); return false; }     // the magnet of the port has it: Step locks it, nothing calls it off
            // Not in line: it waits there, never backs away. Seen in the game: with a tighter limit it hung 2 m before the port for good.
            if (!go) want = 0;
            else
            {
                if (!_lined) want = -0.1;
                // From the face on slowly, until the connector says that the port is near: where the magnet of an inset port
                // catches is not known for sure.
                if (d < 0.5) want = Math.Max(want, -0.15);
                if (d < -PastFace) want = 0;
            }
            // On the last 6 m: time without getting 3 cm closer while it wants to go on. Under a metre: time of waiting.
            bool moving = want < 0;
            if (d >= 6) { _missT = 0; _bestD = d; }
            else if (moving)
            {
                if (d < _bestD - 0.03) { _bestD = d; _missT = 0; } else _missT += _dt;
                if (_missT > 2 && d < 0.5) want = 0;         // stopped by the port itself: no pushing, out and again
            }
            _stallT = d < 1 && !moving ? _stallT + _dt : 0;
            Drive(f * want + side - u);
            if (_missT > 5 || _stallT > 15 || _t - _stT > 180) GiveUp("poprawiam podejscie nr " + (_tries + 2));
            return false;
        }

        // ---------- flying ----------

        // Aside from the small ships the sensor sees. Of two drones the one with the lower number flies on and the other
        // gives way; from one that does not give way it keeps half the distance.
        readonly List<Vector3D> _cAway = new List<Vector3D>(), _cVel = new List<Vector3D>();   // the small ships near: the way from each, its speed
        readonly List<double> _cMay = new List<double>();                                    // and how fast it may come at each

        double _tightT = -1e9; // when the sensor had something big beside the drone last

        // What the sensor has: an asteroid or a large ship so near is flown round at the distance it has now, and slowly. Also what the cameras cannot see:
        // beside, above, behind. At full speed 50 m are too few to stop in, there only the cameras help.
        void Feel(MyDetectedEntityInfo e)
        {
            bool stone = e.Type == MyDetectedEntityType.Asteroid || e.Type == MyDetectedEntityType.Planet;
            if (!stone && e.Type != BigGrid || _grids.Contains(e.EntityId)) return;
            Stone(e);
            // At the base it stands among such things: her own hull, the asteroid she is built on. There the way is the one of the port.
            if (Close(300)) return;
            Vector3D c = e.BoundingBox.Center;
            _tightT = _t;
            Bar(e.EntityId, c, stone ? Vector3D.Distance(_p, c) : e.BoundingBox.HalfExtents.Length() + RockPad, stone ? 3600 : 60);
            _rocks.Find(x => x.Id == e.EntityId).FeltT = _t;
        }

        // An asteroid or a planet into the log.
        void Stone(MyDetectedEntityInfo e)
        {
            bool planet = e.Type == MyDetectedEntityType.Planet;
            if (planet || e.Type == MyDetectedEntityType.Asteroid) Log(planet ? 'P' : 'A', e.EntityId, e.BoundingBox.Center, planet ? "planeta" : "asteroida");
        }

        // want: the velocity it is about to ask for; back comes the one it may ask for.
        Vector3D Avoid(Vector3D want)
        {
            Vector3D push = Vector3D.Zero, side = Vector3D.Zero, res;
            long me = Me.CubeGrid.EntityId;
            double a = 0.55 * _acc;
            _near = 0;
            _cAway.Clear(); _cVel.Clear(); _cMay.Clear();
            for (int i = 0; i < _sens.Count; i++)
            {
                if (!Ok(_sens[i]) || !_sens[i].IsWorking) continue;
                _seen.Clear(); _sens[i].DetectedEntities(_seen);
                for (int k = 0; k < _seen.Count; k++)
                {
                    Feel(_seen[k]);
                    if (_seen[k].Type != MyDetectedEntityType.SmallGrid || _grids.Contains(_seen[k].EntityId)) continue;
                    Vector3D away = _p - _seen[k].Position;
                    double d = away.Length(), keep = _seen[k].EntityId < me ? KeepM : KeepM / 2;
                    if (d < 0.01) continue;
                    away /= d;
                    Vector3D ev = _seen[k].Velocity;
                    // Faster at the other than it can stop before the distance to keep, now or by what it asks for.
                    double closing = -Vector3D.Dot(_v - ev, away), asked = -Vector3D.Dot(want - ev, away), may = d > keep ? Math.Sqrt(2 * a * (d - keep)) : 0;
                    _cAway.Add(away); _cVel.Add(ev); _cMay.Add(may);
                    if (closing > may || asked > may)
                    {
                        // To the side by an axis of the world: two drones head on turn opposite ways.
                        Vector3D turn = Vector3D.Up.Cross(away);
                        if (turn.LengthSquared() < 0.01) turn = Vector3D.Right.Cross(away);
                        side += Vector3D.Normalize(turn) * 2;
                        _near++;
                    }
                    else if (d < keep) _near++;
                    if (d < keep) push += away * ((keep - d) * 0.5);
                }
                break;      // one sensor is enough
            }
            if (_cAway.Count == 0) return want;
            double l = push.Length();
            if (l > KeepPush) push *= KeepPush / l;
            res = want + push + side;
            // No faster at any of them than it can stop: a few times over, the turn away from one may be the way to another.
            for (int pass = 0; pass < 3; pass++)
                for (int k = 0; k < _cAway.Count; k++)
                {
                    double asked = -Vector3D.Dot(res - _cVel[k], _cAway[k]);
                    if (asked > _cMay[k]) res += _cAway[k] * (asked - _cMay[k]);
                }
            // Close to the base nothing of all that may send it towards her.
            if (_ballKnown)
            {
                Vector3D to = BallNow() - _p, delta = res - want;
                double far = to.Length();
                if (far > 1 && far < _ballR + Clearance + KeepM) { to /= far; res -= to * Math.Max(0, Vector3D.Dot(delta, to)); }
            }
            return res;
        }

        // To a point that moves with velocity pv, round what stands in the way and round the base.
        void GoTo(Vector3D q, Vector3D pv, bool nose = false)
        {
            Vector3D e = q - _p;
            double d = e.Length(), a = 0.55 * _acc, lag = 1.5;
            double sp = Math.Min(Cruise, Math.Sqrt(a * a * lag * lag + 2 * a * d) - a * lag);
            Vector3D way = d > 0.01 ? e / d : Vector3D.Zero;
            if (nose && d > 1500) way = Bow(way);
            // Not fast to where the cameras do not look yet.
            if (nose && _eyes.Count > 0 && Vector3D.Dot(_dir[5], _wish.Length() > 3 ? Vector3D.Normalize(_wish) : way) < 0.8) sp = Math.Min(sp, BlindSpeed);
            Vector3D go = Avoid(way * sp + pv);
            if (_t - _tightT < 1 && go.Length() > TightSpeed) go = Vector3D.Normalize(go) * TightSpeed;
            foreach (var k in _rocks)
            {
                double to = Vector3D.Distance(_p, k.C), there = Vector3D.Distance(q, k.C);
                if (k.Planet && to < k.R && there > k.R) { go = (_p - k.C) / Math.Max(1, to) * sp; continue; }      // out of her gravity first
                // In it already, or the goal is: past it at the distance it has.
                double r = Math.Min(k.R, Math.Min(to, there) - 5);
                if (r > 5) go = Round(go, d, k.C, r, Vector3D.Zero);
                // The sensor has it: not a metre nearer, and a little away from it while it goes past.
                if (_t - k.FeltT < 1 && to > 1)
                {
                    Vector3D off = (_p - k.C) / to;
                    double away = Vector3D.Dot(go, off);
                    if (away < 3) go += off * (3 - away);
                }
            }
            // The way round the base has the last word, also when she is silent: by the last she said.
            Drive((DockHasPort ? Round(go, d, DockBall, DockBallR + Clearance, DockSpeed) : _ballKnown ? Round(go, d, BallNow(), _ballR + Clearance, BallVel()) : go) - _v);
        }

        // Turns a wanted velocity aside when it leads through a sphere at c that moves with velocity bv.
        Vector3D Round(Vector3D vel, double ahead, Vector3D c, double R, Vector3D bv)
        {
            Vector3D w = vel - bv, q = _p - c;
            double dist = q.Length(), s = w.Length();
            if (dist < 1 || s < 0.01) return vel;
            Vector3D qn = q / dist, wn = w / s;
            if (dist < R - 4) return Vector3D.Dot(qn, wn) > 0.3 ? vel : bv + qn * 3;   // inside the sphere: straight out first
            double along = -Vector3D.Dot(q, wn);
            if (along <= 0 || along > ahead) return vel;
            Vector3D miss = q + wn * along;
            if (miss.Length() >= R) return vel;
            Vector3D m = miss.Length() > 0.5 ? miss : Vector3D.CalculatePerpendicularVector(qn);
            m = Perp(m, qn);
            double sin = Math.Min(1, R / dist), cos = Math.Sqrt(1 - sin * sin);
            double slow = dist < 3 * R ? Math.Min(s, Math.Max(3, Math.Sqrt(0.55 * _acc * R))) : s;
            return bv + (m * sin - qn * cos) * slow;
        }

        // Thrust that works off the velocity error dv.
        void Drive(Vector3D dv)
        {
            _wish = dv + _v;
            Vector3D a = dv / _tau;
            // The game holds a ship that stands still against a weak push: a short stronger one gets it going.
            double wish = _wish.Length();
            if (_v.Length() < 0.01 && wish > 0.01 && _t >= _kickT) _kickT = _t + 0.15;
            if (_t < _kickT && a.Length() < Kick && wish > 0.01) a = Vector3D.Normalize(_wish) * Kick;
            a -= _grav;            // the dampeners are off: what a planet still pulls
            for (int k = 0; k < 6; k++)
            {
                double need = Vector3D.Dot(a, _dir[k]) * _mass;
                _push[k] = need > 0 && _force[k] > 0 ? Math.Min(MaxPush, need / _force[k]) : 0;
            }
            if (_set.Count != _thr.Count) Thrusters();       // looked up anew in this run
            for (int i = 0; i < _thr.Count; i++)
            {
                float o = (float)_push[_side6[i]], was = _set[i];
                if (o < 0.002f) o = 0;
                // Every change goes over the network: skip the tiny ones.
                if (Math.Abs(was - o) <= 0.004f && (o != 0 || was == 0) || !Ok(_thr[i])) continue;
                _thr[i].ThrustOverridePercentage = o; _set[i] = o;
            }
        }

        // The way to go instead of dir: not nearer than LinkBow to the line to the base, so the roll can lift an antenna clear of the own hull.
        Vector3D Bow(Vector3D dir)
        {
            Vector3D to = _ballKnown ? BallNow() - _p : Vector3D.Zero;
            if (to.Length() < 1 || _llAnt.Count == 0) return dir;
            to.Normalize();
            double c = Vector3D.Dot(dir, to), most = Math.Cos(MathHelper.ToRadians(LinkBow));
            if (Math.Abs(c) < 0.7) return dir;
            // Nearly along the line: on the side where the nose is already, one long bow. Once the goal lies far enough to another side it turns there
            // round the line, not through it: the antenna never loses her.
            bool along = Math.Abs(c) > most;
            Vector3D off = Perp(_dir[5], to);
            if (!along)
            {
                Vector3D want = Perp(dir, to);
                double turn = Math.Atan2(Vector3D.Dot(off.Cross(want), to), Vector3D.Dot(off, want));
                if (Math.Abs(turn) < 0.6 || Vector3D.Dot(_dir[5], dir) < 0.3) return dir;
                turn = Math.Sign(turn) * 0.5;
                off = off * Math.Cos(turn) + to.Cross(off) * Math.Sin(turn);
            }
            double cos = along ? Math.Sign(c) * most : c;
            return to * cos + off * Math.Sqrt(1 - cos * cos);
        }

        // A long way: nose and cameras first, also round an obstacle.
        void Fly(Vector3D q, Vector3D pv)
        {
            GoTo(q, pv, true);
            Ahead(q - _p);
        }

        // The nose to where it is about to fly; other: when it stands.
        void Ahead(Vector3D other)
        {
            Vector3D f = _wish.Length() > 3 ? _wish : _v.Length() > 3 ? _v : other;
            if (f.Length() > 0.01) Aim(Vector3D.Normalize(f), Vector3D.Zero, true);
        }

        // Turns the connector to dir and, when given, the top of the drone to up.
        // nose: not the connector but the front of the Remote Control, for a long way. Round its nose the drone then turns a laser antenna to the base.
        void Aim(Vector3D dir, Vector3D up, bool nose = false)
        {
            Vector3D n = nose ? _dir[5] : _n;
            Vector3D x = n.Cross(dir); double s = x.Length(), c = Vector3D.Dot(n, dir), ang = Math.Atan2(s, c);
            Vector3D w = s > 1e-6 ? x / s * Rate(ang) : c < 0 ? (nose ? _dir[2] : _g) * Rate(Math.PI) : Vector3D.Zero;
            if (nose && ang < 0.8) w += n * Rate(LinkRoll(n));
            if (!nose && up != Vector3D.Zero && ang < 0.8)
            {
                Vector3D p = Perp(up, _n);
                w += _n * Rate(Math.Atan2(Vector3D.Dot(_g.Cross(p), _n), Vector3D.Dot(_g, p)));
            }
            // Never quite zero. The game puts a slow ship to sleep unless a gyro override turns it, and thrusters do not move a sleeping one.
            // To and fro, less than 0.1 degree.
            if (w.Length() < 0.001) w = _n * ((long)_t % 2 == 0 ? 0.001 : -0.001);
            w *= AttitudeSign;
            // The same as before: nothing to tell.
            float gx = (float)Vector3D.Dot(w, _dir[0]), gy = (float)Vector3D.Dot(w, _dir[2]), gz = (float)Vector3D.Dot(w, _dir[4]);
            if (Math.Abs(gx - _gx) < 0.0005f && Math.Abs(gy - _gy) < 0.0005f && Math.Abs(gz - _gz) < 0.0005f) return;
            _gx = gx; _gy = gy; _gz = gz;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ok(g)) continue;
                Vector3D l = Vector3D.TransformNormal(w, MatrixD.Transpose(g.WorldMatrix));
                g.Pitch = (float)l.X; g.Yaw = (float)l.Y; g.Roll = (float)l.Z;
                g.GyroOverride = true;
            }
        }

        static double Rate(double ang) { return MathHelper.Clamp(ang * 1.5, -0.7, 0.7); }

        // v without its part along unit, normalised.
        static Vector3D Perp(Vector3D v, Vector3D unit)
        {
            Vector3D r = v - unit * Vector3D.Dot(v, unit);
            return r.LengthSquared() > 1e-8 ? Vector3D.Normalize(r) : Vector3D.CalculatePerpendicularVector(unit);
        }

        // ---------- panel ----------

        void Tell()
        {
            _sb.Clear();
            _sb.Append("ZWIAD: ").Append(Names[(int)_st]).Append(_auto ? "  (patrole wlaczone)" : "").Append('\n');
            if (_st == St.Home && _homeWhy.Length > 0) _sb.Append("Powod: ").Append(_homeWhy).Append('\n');
            if (_why.Length > 0) _sb.Append(_why).Append('\n');
            if (_msg.Length > 0) _sb.Append(_msg).Append('\n');
            _sb.Append(LinkText()).Append('\n');
            _sb.Append("Bateria ").Append((_charge * 100).ToString("0")).Append("%  Uran ").Append(_uran.ToString("0.0")).Append(" kg  Amunicja ").Append(_ammo).Append('\n');
            if (_ammoTxt.Length > 0) _sb.Append(_ammoTxt.TrimEnd('\n')).Append('\n');
            _sb.Append("Wrog: ").Append(_foe ? "TAK" : "nie").Append("  Widze: ").Append(_contacts.Count).Append("  Zgloszen: ").Append(_told).Append('\n');
            if (_neut) _sb.Append("Ostrzal: strzelam do neutralnych, jeszcze ").Append((NeutralKeep - _t + _neutT).ToString("0")).Append(" s\n");
            if (_ballKnown && !Attached) _sb.Append("Do bazy ").Append((Vector3D.Distance(_p, BallNow()) / 1000).ToString("0.0")).Append(" km\n");
            if (_st != St.Patrol && _st != St.Flee) _sb.Append(DockRadioText()).Append("  [kanal ").Append(_dpCh).Append("]\n");
            if (_st == St.Dock && _dbg.Length > 0) _sb.Append(_dbg).Append('\n');
            string miss = (_rc == null ? "Remote Control, " : "") + (_con == null ? "connector, " : "") + (_defs.Count == 0 ? "AI Defensive, " : "") + (_moves.Count == 0 ? "AI Flight, " : "")
                + (_turrets.Count == 0 ? "wiezyczki, " : "") + (_ants.Count == 0 ? "antena radiowa, " : "") + (_eyes.Count == 0 ? "kamera do przodu, " : "");
            _sb.Append(_aiBad);
            if (miss.Length > 0) _sb.Append("Brak: ").Append(miss.TrimEnd(',', ' ')).Append('\n');
            if (_hurt > 0) _sb.Append("Uszkodzone (").Append(_hurt).Append("): ").Append(_hurtTxt).Append(_hurt > 4 ? ", ..." : "").Append('\n');
            string t = _sb.ToString();
            if (t == _panel) return;
            _panel = t;
            if (_scr != null) _scr.WriteText(t);
        }

        //Copy to here
    }
}
