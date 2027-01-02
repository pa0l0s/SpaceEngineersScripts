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
        // RailgunDrone: a hydrogen ship with two fixed railguns (blueprint RailgunDroneP) that lives in a port of the base and defends her by itself.
        // Made from src/FiteBriteDrone: a fix in code that both have belongs in both.
        // In the port or standing in space its AI Offensive block watches for enemies. When one shows up it flies out to it with AI Flight. As soon as a camera has
        // the enemy, AI Flight goes off and this script flies the circle at full speed, aims and fires the railguns by turns (Battle). It brings the ship home and docks it, by radio or from memory. It does the switching of the AI blocks: their own toolbars cannot be written by a script.
        // Every start names all blocks and sets them: nothing but the list of weapons in the AI Offensive block is left to the player, the API has no way to it.
        // It does all that whoever sits in it. stop hands it to the pilot at once; auto, atak and wroc take it back, and so does PilotGoneSec after he has left the seat.
        // Left out of what FiteBriteDrone does: the warhead and the hydrogen engine. This ship has neither.
        // With modules: calls the welder drone, scanner on an LCD, icons on the cockpit screens. The laser link of FiteBriteDrone is left out: no laser antenna, no room.
        // In the port it takes what its blocks are short of, by the lines in their Custom Data, and gives the base what is over.
        // Commands: atak, wroc (dock), stop, auto, odswiez (looks for new blocks), skaner.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool AutoLaunch = true;      // leaves the port by itself when AI Offensive sees an enemy
        const double LaunchSec = 3;                  // s the enemy has to be seen before that
        const double ConsentSec = 10;                // s it waits for the consent of the base
        const double CalmSec = 45;                   // s without an enemy until it goes home
        const double AttackSec = 180;                // the same after the command atak
        const float OrbitM = 1700;                   // m, the circle of AI Offensive round the enemy (100-2000). Railguns reach 2000
        const float FightSpeed = 100;                // m/s, AI Flight: on the way to the enemy, and while no camera has him
        static readonly bool OwnOrbit = true;        // true: this script flies the circle, aims and fires; false: AI Flight does, slower, both railguns at once
        const double OrbitSpeed = 100;               // m/s on that circle, the limit of the server. Less when the thrust to the front cannot hold it
        const double RailSpeed = 2000, RailRange = 2000; // m/s and m of a railgun shell: the game does not tell them
        const double RailGap = 30;                   // s between two shots, by turns: half of what one railgun needs to charge (59 s)
        const double LostSec = 4;                    // s no camera sees the enemy until AI Flight takes over again
        const double BlindSec = 20;                  // s without any camera on the enemy until AI Flight may fire the railguns, both at once
        const double FeelSec = 12;                   // s of flight a camera looks ahead on the circle: something there turns it
        const int SearchSec = 5;                     // s between two searches of AI Offensive; the game allows 5-60
        const double LeashM = 4500;                  // m from the base at most: an enemy at 2500 m and the circle behind it. Her antenna has to reach that far
        const double HitSec = 60;                    // s after a hit in which it leaves the port with HomeCharge and HomeH2
        const double ReadyCharge = 0.60, HomeCharge = 0.30; // battery: to leave the port; sends it home
        const double ReadyH2 = 0.50, HomeH2 = 0.30;  // the same for hydrogen, while the ship needs it to fly every way
        const double DoomCharge = 0.05;              // battery at which it cannot come back, without a reactor
        const double H2Fill = 0.90;                  // the O2/H2 generator runs below this
        const double IceMin = 1;                     // kg of ice that counts as "there is ice"
        const double PilotGoneSec = 180;             // s after the pilot has left the seat until stop is over. Given with nobody seated, stop holds until somebody has sat there
        static readonly bool SensorSetup = true;     // sets the sensor: people, full range
        static readonly bool RadarNeedsMove = false; // true when AI Offensive finds nothing in the port with AI Flight off
        static readonly bool NameBlocks = true;      // names all blocks: RDP.Railgun 1. A name that begins with the prefix stays
        const string NamePrefix = "";                // "" = capitals and digits of the name of the grid
        static readonly float BeaconRange = 0;       // m, 0 = beacon off. Everybody in this range sees the ship
        const double Cruise = 100;                   // m/s on the way home
        const double TurnSec = 15;                   // s of flight before the port at which it turns the connector to it
        const double CorridorSpeed = 4;              // m/s in front of the port
        const double TouchSpeed = 0.2;               // m/s at contact
        const double Clearance = 10;                 // m between the sphere around the base and the hull
        const double PastFace = 1.5;                 // m behind the face of the port it goes on looking for its magnet
        const string BaseKey = "Baza";               // line of Custom Data with the place of the base: Baza=x;y;z;radius. Written by itself
        const string DockKey = "Dok";                // the same for the port: Dok=place;out of it;top of the ship. It docks there without a radio
        const double DeafSec = 30;                   // s beside a base that does not answer until it docks from memory
        const float RadioRange = 5000;               // m, radio antennas. More than LeashM: the base has to hear the ship
        static readonly bool StatusLights = true;    // interior lights show the state: README
        static readonly bool CockpitScreens = true;  // icons on the screens of the cockpit while somebody is seated
        const int ScrFlight = 0, ScrEnergy = 1, ScrGas = 2; // which screen shows what, -1 = none. 0 top centre, 1 top left, 2 top right, 3 keyboard, 4 bottom left, 5 bottom right
        const double LowGas = 0.25, LowUran = 50;    // red on the screens below: gas (share), uranium (kg); yellow below twice as much
        const int LowShots = 10;                     // the same for railgun rounds
        // Written into Custom Data of a block where the line is missing; then the line counts, not these. 0 = takes none:
        const double UranAll = 200;                  // kg of uranium for all reactors together: each gets its part (Uran=34)
        const double IceDefault = 500;               // ice in every O2/H2 generator (Lod=500)
        const double ShellDefault = 150, AmmoDefault = 200; // spare magazines for the big guns; for gatlings and the like (Zapas LargeRailgunAmmo=150)
        static readonly bool UnloadRest = true;      // in a port of your own base: what is over those lines goes into her containers, and all else from containers and connector
        const string AmmoKey = "Ammo", ScanKey = "Skaner"; // Custom Data: Ammo=1 container for spare magazines, Skaner=1 LCD of the scanner. Put in by itself. Ignore=1: the script leaves that block alone
        const double SupplySec = 10;                 // s until it asks again for what the base did not have
        const int MaxTries = 5;                      // failed approaches before it waits beside the base
        const double MaxPush = 0.9;                  // share of the thrust it uses
        const int MinThrust = 2, MinGyros = 2;       // fewer thrusters for any one way, or gyros: it goes home and stays there
        const int ScanKept = 10;                     // targets on the scanner, no timers: a new one pushes out the one without a signal for longest
        const double PeekM = 5000;                   // m, rays ahead of the nose find ships, 0 = off
        const double CpuMs = 0.15;                   // ms per game tick, 0 = no limit
        const double AttitudeSign = -1;              // SE gyro override polarity; 1 if the drone turns away
        // ----------------------

        enum St { Idle, Docked, Leave, Fight, Home, Dock, Doomed }
        static readonly string[] Names = { "STOI", "W PORCIE", "ODLATUJE", "WALCZY", "WRACA", "DOKUJE", "CZEKA NA RATUNEK" };
        const double Kick = 0.3;               // m/s2, enough to get a standing drone moving
        const double Tau = 0.8, LaneTau = 0.4; // s, how fast a velocity error is worked off; the same close to the port
        const string Calm = "spokoj", Order = "rozkaz", Fresh = "Bloki odswiezone", Fetch = ", zabierz mnie";
        const float Grip = 0.001f;             // the smallest override, see Drive

        St _st = St.Idle;
        double _time, _dt, _stT, _slowT = -9, _thrT, _flyT, _tau = Tau, _kickT;
        string _why = "", _homeWhy = "", _panel = "", _hurtTxt = "", _dbg = "";
        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>(), _tmp = new List<IMyTerminalBlock>();     // _tmp: the blocks of this ship; the modules read it too
        readonly List<IMyThrust> _thr = new List<IMyThrust>();     // all, hydrogen too
        readonly List<IMyDefensiveCombatBlock> _defs = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        readonly List<IMyReactor> _reacs = new List<IMyReactor>();
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();     // without "Ignore"
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyInteriorLight> _lights = new List<IMyInteriorLight>();
        static readonly Color[] Moods = { new Color(50, 220, 90), new Color(60, 160, 255), new Color(255, 200, 30), new Color(255, 110, 0), new Color(255, 30, 20), Color.White };
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<bool> _big = new List<bool>();      // of each gun: it decides whether the ship can fight
        readonly List<IMyOffensiveCombatBlock> _offs = new List<IMyOffensiveCombatBlock>();
        readonly List<IMyTurretControlBlock> _ctcs = new List<IMyTurretControlBlock>();
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<IMyShipController> _seats = new List<IMyShipController>();       // cockpits, seats and the Remote Control
        readonly List<long> _ids = new List<long>();
        readonly List<MyItemType> _types = new List<MyItemType>();
        readonly List<HashSet<string>> _shells = new List<HashSet<string>>();   // of each gun: the ammunition it takes; empty = the game did not say
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly List<int> _side6 = new List<int>();       // of each thruster: which way it pushes
        readonly List<float> _set = new List<float>();     // of each thruster: the override it has
        readonly Vector3D[] _dir = new Vector3D[6];
        readonly double[] _force = new double[6], _push = new double[6];
        readonly StringBuilder _sb = new StringBuilder();
        IMyRemoteControl _rc;
        IMyShipController _pit;                // the cockpit; without one, or while it is broken, the Remote Control. The modules measure the ship by it
        IMyShipController _cab;                // the cockpit itself, null = the ship has none
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();     // all of them, for the modules; _con is the one it docks with
        IMyShipConnector _con;
        IMyTextSurface _scr;
        Vector3D _p, _v, _n, _g, _wish, _ball, _ballV, _upLocal = Vector3D.Up, _seatUp = Vector3D.Up;
        double _mass = 1000, _massT, _acc, _charge, _ballR, _hull, _face = 1.25, _foeT = -1, _calmT, _cantT = -1, _wantT, _magT = -1, _missT, _stallT, _ballT, _offT, _bestD = 1e9;
        float _gx = float.NaN, _gy, _gz;
        int _gyroOk, _hurt, _ammo, _shots, _tries;       // _shots: the part of _ammo that the big guns take
        long _seatPort;
        readonly int[] _cnt = new int[6];        // thrusters that work, by the way they push
        bool _weak, _foe, _wantOut, _ballKnown, _back, _lined, _was, _nearPort;
        readonly List<Vector3I> _cells = new List<Vector3I>();     // the blocks of the drone's grid, for the damage
        double _hitT = -1e9;       // when the drone was last damaged
        bool _rush;        // leaves the port under fire: with the battery it has
        float _hp = -1;    // what the blocks of the drone had left a second ago
        double _h2 = -1, _o2 = -1;       // mean fill 0..1 of the working hydrogen and oxygen tanks, -1 = no such tank
        bool _gas;                       // one side at least has hydrogen thrusters only: without hydrogen it does not fly
        double _ice, _uran;              // kg in all inventories of the ship
        bool _reacOn, _reacUp;           // a reactor gives power; one could
        bool _hold;        // manual: after stop the pilot flies and the script only helps him. Until auto, atak, wroc, or PilotGoneSec after he left
        bool _had;         // somebody has been seated since the stop
        bool _sits;        // somebody is seated, looked at once a second
        string _cantWhy;   // what _cantT counts for
        double _sitT;      // when somebody was last seated, in manual
        bool _ordered;     // this fight was ordered by atak: it looks for an enemy longer
        bool _tail;        // on the way home it has begun to turn the connector to the port
        bool _own;         // in a fight: this script flies and fires, AI Flight is off
        int _leash;        // in a fight: 0 = not decided yet, 1 = begun beyond the leash, 2 = the leash holds

        public Program()
        {
            // The queue of messages to this block is one for all: DockRadioTick reads it and asks Net.cs first.
            // HelpHear is not added here: Service.cs does it, and twice would answer the drone twice.
            _dpOther = NetHear;
            _netOn += m => { if (m.Kind == "ZAPAS" && !m.All) _cant = m.Get("brak"); };
            _scanMore = DrawDock; _scanShot = Clear; _scanKeep = 1e9; _scanMax = ScanKept;
            _netOn += ShareHear;
            _gsQuiet = true;                   // the range of the antennas is set by Radio() alone, with Stealth and without
            _ldMax = CpuMs; LoadRead(Me.CustomData);
            Find();
            St saved = Load();
            ReadBase();
            Setup();
            Cells();
            DockRadioStart(_con, false);       // the antennas are the business of Radio()
            Measure();
            // Pasted from a blueprint or let go by hand it does not fly off by itself.
            Enter(Attached ? St.Docked : saved == St.Fight ? St.Fight : saved == St.Idle || saved == St.Docked ? St.Idle : St.Home);
            if (_st == St.Home) _homeWhy = Order;
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // The state, what the radio of the port knows, the port it has stood in and how it was turned there, manual (1), _had (2), the place of the base.
        // The id at the end: a ship pasted from a blueprint is another one.
        public void Save()
        {
            Vector3D b = BallNow();
            Storage = (int)_st + "|" + DockRadioSave() + "|" + _seatPort + "|" + Math.Round(_seatUp.X * 1e4) + "|" + Math.Round(_seatUp.Y * 1e4) + "|" + Math.Round(_seatUp.Z * 1e4) + "|" + ((_hold ? 1 : 0) + (_had ? 2 : 0))
                + "|" + (_ballKnown ? Math.Round(b.X) + "|" + Math.Round(b.Y) + "|" + Math.Round(b.Z) + "|" + Math.Round(_ballR) : "|||") + "@" + Me.EntityId;
        }

        Vector3D _noted;       // the place of the base as it stands in Custom Data
        bool _notedOk;
        double _noteT;

        // The numbers in the first line key=a;b;c of Custom Data that can be read; null = none. With a point, whatever the language of the server.
        double[] Numbers(string key, int least)
        {
            foreach (var line in Me.CustomData.Split('\n'))
            {
                var t = line.Trim();
                if (!t.StartsWith(key + "=")) continue;
                var f = t.Substring(key.Length + 1).Split(';');
                var n = new double[Math.Max(f.Length, least)];
                int ok = 0;
                while (ok < f.Length && NetNum(f[ok], out n[ok])) ok++;
                if (ok >= least) return n;
            }
            return null;
        }

        void Note(string key, string text)
        {
            var lines = new List<string>(Me.CustomData.Split('\n'));
            int i = lines.FindIndex(l => l.Trim().StartsWith(key + "="));
            if (i < 0 && lines.Count == 1 && lines[0].Trim().Length == 0) i = 0;
            if (i < 0) lines.Add(key + "=" + text); else lines[i] = key + "=" + text;
            Me.CustomData = string.Join("\n", lines);
        }
        static string Three(Vector3D v, string f) { return v.X.ToString(f, NetAny) + ";" + v.Y.ToString(f, NetAny) + ";" + v.Z.ToString(f, NetAny); }

        // Custom Data knows the base and the port: newer than Storage, which the game writes only when it saves.
        void ReadBase()
        {
            var n = Numbers(DockKey, 9);
            if (n != null)
            {
                Vector3D f = new Vector3D(n[3], n[4], n[5]);
                _dokOk = f.LengthSquared() > 0.5;
                if (_dokOk) { f.Normalize(); _dok = MatrixD.CreateWorld(new Vector3D(n[0], n[1], n[2]), f, Perp(new Vector3D(n[6], n[7], n[8]), f)); }
            }
            n = Numbers(BaseKey, 3);
            if (n == null) return;
            _noted = new Vector3D(n[0], n[1], n[2]); _notedOk = true;
            _ball = _noted; _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
            if (n.Length > 3 && n[3] > 0) _ballR = n[3]; else if (_ballR <= 0) _ballR = 100;
        }

        // The base answered: her place into Custom Data, when it is new by 200 m and not more often than every 30 s.
        void NoteBase()
        {
            if (_time < _noteT || _notedOk && Vector3D.DistanceSquared(_ball, _noted) < 200 * 200) return;
            _noteT = _time + 30; _noted = _ball; _notedOk = true;
            Note(BaseKey, Three(_ball, "0") + ";" + Num(_ballR));
        }

        MatrixD _dok;          // the port it stood in last: the middle of its face, Forward out of it, Up the top of the ship as it stood there
        bool _dokOk;
        double _dokT;

        // In the port, whenever it is another one or has moved: her place into Custom Data. Only of a friend: a trader is no home.
        void NoteDock()
        {
            _dokT = _time + 10;
            var o = _con.OtherConnector;
            if (o == null || !Friend(o.GetUserRelationToOwner(Me.OwnerId))) return;
            // No radio has told where the base is: the hull behind the port is taken for her.
            if (DockAge > 5) { var hull = o.CubeGrid.WorldVolume; _ball = hull.Center; _ballV = _v; _ballR = hull.Radius; _ballT = _time; _ballKnown = true; NoteBase(); }
            MatrixD m = FaceOf(o);
            m = MatrixD.CreateWorld(m.Translation, m.Forward, Perp(_g, m.Forward));
            if (_dokOk && Vector3D.Distance(m.Translation, _dok.Translation) < 0.2 && Vector3D.Dot(m.Forward, _dok.Forward) > 0.99999 && Vector3D.Dot(m.Up, _dok.Up) > 0.9999) return;
            _dok = m; _dokOk = true;
            Note(DockKey, Three(m.Translation, "0.00") + ";" + Three(m.Forward, "0.00000") + ";" + Three(m.Up, "0.00000"));
        }

        // The middle of the face of a connector of the base, Forward out of it.
        static MatrixD FaceOf(IMyShipConnector o)
        {
            MatrixD m = o.WorldMatrix;
            Vector3I f = Base6Directions.GetIntVector(o.Orientation.Forward), s = o.Max - o.Min + Vector3I.One;
            m.Translation += m.Forward * (Math.Abs(f.X * s.X + f.Y * s.Y + f.Z * s.Z) * o.CubeGrid.GridSize * 0.5);
            return m;
        }

        St Load()
        {
            var s = (Storage ?? "").Split('@');
            long id; int st; double x, y, z;
            if (s.Length != 2 || !long.TryParse(s[1], out id) || id != Me.EntityId) return St.Idle;
            var f = s[0].Split('|');
            if (f.Length < 11 || !int.TryParse(f[0], out st) || st < 0 || st > (int)St.Doomed) return St.Idle;
            DockRadioLoad(f[1]);
            if (long.TryParse(f[2], out _seatPort) && double.TryParse(f[3], out x) && double.TryParse(f[4], out y) && double.TryParse(f[5], out z) && x * x + y * y + z * z > 1)
                _seatUp = Vector3D.Normalize(new Vector3D(x, y, z));
            else _seatPort = 0;
            int bits;
            int.TryParse(f[6], out bits);
            _hold = (bits & 1) != 0;
            _had = (bits & 2) != 0;            // PilotGoneSec counts from here
            if (double.TryParse(f[7], out x) && double.TryParse(f[8], out y) && double.TryParse(f[9], out z) && double.TryParse(f[10], out _ballR))
            {
                // Where the base was: enough to fly back into her radio range.
                _ball = new Vector3D(x, y, z); _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
            }
            return (St)st;
        }

        // ---------- blocks ----------

        void Find()
        {
            _tmp.Clear(); _cons.Clear(); _thr.Clear(); _gyros.Clear(); _bats.Clear(); _ants.Clear(); _beacons.Clear(); _guns.Clear(); _offs.Clear(); _moves.Clear(); _lights.Clear(); _defs.Clear(); _big.Clear();
            _reacs.Clear(); _gens.Clear(); _tanks.Clear();
            _seats.Clear(); _ctcs.Clear(); ScanClear();
            _rc = null; _pit = null; _con = null; _thrT = 0;
            GridTerminalSystem.GetBlocks(_all);
            double kg = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;      // skips the base behind the connector
                _tmp.Add(b); kg += b.Mass;
                // A cryo chamber is a cockpit for the game, but who lies in it is absent.
                if (b is IMyShipController && !(b is IMyCryoChamber)) _seats.Add((IMyShipController)b);
                ScanTake(b); Take(b, _ctcs);
                if (_scan == null && b is IMyTextPanel && Flag(b, ScanKey) > 0 && !Ignored(b)) _scan = (IMyTextPanel)b;
                if (b is IMyThrust) _thr.Add((IMyThrust)b);
                else if (b is IMyGyro) _gyros.Add((IMyGyro)b);
                else if (b is IMyBatteryBlock) _bats.Add((IMyBatteryBlock)b);
                else if (b is IMyReactor) _reacs.Add((IMyReactor)b);
                else if (b is IMyGasGenerator) { if (!Ignored(b)) _gens.Add((IMyGasGenerator)b); }
                else if (b is IMyGasTank) _tanks.Add((IMyGasTank)b);
                else if (b is IMyRadioAntenna) { if (!Ignored(b)) _ants.Add((IMyRadioAntenna)b); }
                else if (b is IMyBeacon) _beacons.Add((IMyBeacon)b);
                else if (b is IMyInteriorLight) { if (!Ignored(b)) _lights.Add((IMyInteriorLight)b); }
                else if (b is IMyUserControllableGun) { if (!Ignored(b)) _guns.Add((IMyUserControllableGun)b); }
                else if (b is IMyOffensiveCombatBlock) _offs.Add((IMyOffensiveCombatBlock)b);
                else if (b is IMyDefensiveCombatBlock) _defs.Add((IMyDefensiveCombatBlock)b);
                else if (b is IMyFlightMovementBlock) _moves.Add((IMyFlightMovementBlock)b);
                else if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                else if (b is IMyCockpit) { if (_pit == null && ((IMyCockpit)b).CanControlShip) _pit = (IMyCockpit)b; }
                else if (b is IMyShipConnector) { _con = (IMyShipConnector)b; _cons.Add(_con); }
            }
            _cab = _pit;
            if (_pit == null) _pit = _rc;
            _huds.Clear();
            var p = _cab as IMyTextSurfaceProvider;
            for (int k = 0; CockpitScreens && p != null && !Ignored(_cab) && k < 3; k++)
                if (_hudNo[k] >= 0 && _hudNo[k] < p.SurfaceCount) _huds.Add(new KeyValuePair<int, IMyTextSurface>(k, p.GetSurface(_hudNo[k])));
            _all.Clear();
            // Until it is weighed in flight: the blocks with a terminal, and a guess for the armour.
            _mass = Math.Max(100, kg * 1.2);
            if (_con != null)
            {
                _face = _con.CubeGrid.GridSize * (_con.Max - _con.Min + 1).AbsMax() / 2.0;
            }
            _shells.Clear();
            for (int i = 0; i < _guns.Count; i++)
            {
                var set = new HashSet<string>();
                _types.Clear(); _guns[i].GetInventory().GetAcceptedItems(_types);
                for (int k = 0; k < _types.Count; k++) set.Add(_types[k].SubtypeId);
                _shells.Add(set);
                // The ship fights with its railguns; the turrets only guard it. With none left it does not go out, whatever the turrets still have.
                _big.Add(Rail(_guns[i]));
            }
        }

        // Runs on every start and recompile: names the blocks and sets them up, whatever the blueprint or the player left in them.
        // start = false: only new blocks are looked for, and somebody may be flying with his lights on and a course set.
        void Setup(bool start = true)
        {
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                b.ShowOnHUD = false;
                if (start && b is IMyReflectorLight) ((IMyReflectorLight)b).Enabled = false;
            }
            // No panel is marked as the scanner: a transparent LCD is, or else any other.
            for (int i = 0; _scan == null && i < _tmp.Count * 2; i++)
            {
                var b = _tmp[i % _tmp.Count];
                if (b is IMyTextPanel && (i >= _tmp.Count || b.BlockDefinition.SubtypeId.Contains("TransparentLCD")) && !Ignored(b) && Flag(b, ScanKey) < 0) { Put(b, ScanKey + "=1"); _scan = (IMyTextPanel)b; }
            }
            for (int i = 0; i < _bats.Count; i++) _bats[i].Enabled = true;
            Radio();
            for (int i = 0; i < _beacons.Count; i++)
            {
                _beacons[i].Enabled = BeaconRange > 0;
                if (BeaconRange > 0) _beacons[i].Radius = BeaconRange;
            }
            for (int i = 0; i < _gyros.Count; i++) _gyros[i].GyroPower = 1;
            if (start && _rc != null) _rc.SetAutoPilotEnabled(false);
            if (_con != null) { _con.ThrowOut = false; _con.CollectAll = false; }
            for (int i = 0; i < _moves.Count; i++) { _moves[i].CollisionAvoidance = true; _moves[i].SpeedLimit = FightSpeed; }
            for (int i = 0; SensorSetup && i < _sens.Count; i++)
            {
                var z = _sens[i];
                if (Ignored(z)) continue;
                z.Enabled = z.DetectPlayers = z.DetectOwner = z.DetectFriendly = z.DetectEnemy = true;
                z.DetectAsteroids = z.DetectFloatingObjects = false;
                z.LeftExtend = z.RightExtend = z.TopExtend = z.BottomExtend = z.FrontExtend = z.BackExtend = z.MaxRange;
            }
            // Off in every new camera: the fight and the port need the rays, the scanner too.
            for (int i = 0; i < _cams.Count; i++) if (!Ignored(_cams[i])) _cams[i].EnableRaycast = true;
            for (int i = 0; i < _reacs.Count; i++) _reacs[i].Enabled = true;
            // The AI blocks are newer than the rest of the API: a server with another version must not stop the script here.
            try
            {
                // Never used: the game runs one combat block at a time, and that is AI Offensive.
                for (int i = 0; i < _defs.Count; i++) _defs[i].FleeTrigger = FleeTrigger.Never;
                for (int i = 0; i < _offs.Count; i++)
                {
                    var o = _offs[i];
                    o.Enabled = true;
                    // Neutral ships are no enemies: with them on, the ship would leave the port for every trader.
                    var q = o.SearchEnemyComponent;
                    if (q != null && (q.TargetingLockOptions & MyGridTargetingRelationFiltering.Neutral) != 0) q.TargetingLockOptions &= ~MyGridTargetingRelationFiltering.Neutral;
                    o.TargetPriority = OffensiveCombatTargetPriority.Closest;
                    o.UpdateTargetInterval = SearchSec;
                    _ids.Clear(); o.GetAttackPatternIds(_ids);
                    for (int k = 0; k < _ids.Count; k++)
                    {
                        IMyAttackPatternComponent c;
                        if (!o.TryGetSelectedAttackPattern(_ids[k], out c)) continue;
                        var ring = c as IMyOffensiveCombatCircleOrbit;
                        if (ring == null) continue;
                        o.SelectedAttackPattern = _ids[k];
                        ring.CircleDistance = OrbitM;
                        // It turns what its fixed guns need to the enemy, not a side that somebody chose.
                        if (o.GetProperty(Facing) != null) o.SetValue(Facing, 0L);
                    }
                }
            }
            catch (Exception e) { _why = "blok AI Offensive: ustaw recznie (" + e.Message + ")"; }
            Wants();
            Rename();                          // after the marks: some names go by them
            _scr = Me.SurfaceCount > 0 ? Me.GetSurface(0) : null;
            if (_scr != null) { _scr.ContentType = ContentType.TEXT_AND_IMAGE; _scr.FontSize = 1.1f; _scr.Alignment = TextAlignment.LEFT; }
        }

        const string Facing = "OffensiveCombatCircleOrbit_FacingMode";

        // ---------- names and marks ----------

        // A line of Custom Data: Ammo=1, or the word alone. -1 = no such line, 0 = switched off.
        static int Flag(IMyTerminalBlock b, string key)
        {
            string d = b.CustomData;
            if (d.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                foreach (var line in d.Split('\n'))
                {
                    var f = line.Split('=');
                    if (f[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return f.Length > 1 && f[1].Trim() == "0" ? 0 : 1;
                }
            return -1;
        }
        // In the name too: the modules look there.
        static bool Ignored(IMyTerminalBlock b) { return b.CustomName.Contains(IgnoreTag) || Flag(b, IgnoreTag) > 0; }
        static void Put(IMyTerminalBlock b, string line) { string d = b.CustomData; b.CustomData = d + (d.Length == 0 || d.EndsWith("\n") ? "" : "\n") + line; }

        // prefix.what side number. A name that starts with the prefix stays: the player may rename any block and it is kept.
        void Rename()
        {
            string pre = NamePrefix.Length > 0 ? NamePrefix : Short(Me.CubeGrid.CustomName);
            if (!NameBlocks || pre.Length == 0) return;
            pre += ".";
            // The grid has another name now: the old prefix goes. Which one it was stands before the name of this block.
            string old = Me.CustomName.Split('.')[0];
            old = Short(old) == old && old != Me.CustomName ? old + "." : "";
            var taken = new HashSet<string>();
            var groups = new Dictionary<string, List<IMyTerminalBlock>>();
            foreach (var b in _tmp)
            {
                string now = b.CustomName;
                if (now.StartsWith(pre)) { taken.Add(now); continue; }
                if (old != "" && now.StartsWith(old)) { b.CustomName = pre + now.Substring(old.Length); taken.Add(b.CustomName); continue; }
                string full = pre + Called(b, now);
                List<IMyTerminalBlock> g;
                if (!groups.TryGetValue(full, out g)) groups[full] = g = new List<IMyTerminalBlock>();
                g.Add(b);
            }
            foreach (var g in groups)
            {
                // The numbers go by place, from one corner of the ship. One block alone has none.
                g.Value.Sort((a, b) => a.Min.CompareTo(b.Min));
                int n = 0;
                foreach (var b in g.Value)
                {
                    string name = g.Key;
                    if (g.Value.Count > 1 || taken.Contains(name)) do name = g.Key + " " + ++n; while (taken.Contains(name));
                    b.CustomName = name;
                }
            }
        }

        // The name of a block without prefix and number.
        string Called(IMyTerminalBlock b, string now)
        {
            string mark = "";
            if (now.Contains(IgnoreTag)) { mark = " " + IgnoreTag; now = now.Replace(IgnoreTag, "").Trim(); }
            // A number that the game gave goes.
            int k, sp = now.LastIndexOf(' ');
            if (sp > 0 && int.TryParse(now.Substring(sp + 1), out k)) now = now.Substring(0, sp);
            var m = b.WorldMatrix;
            string way = SideOf(m.Forward);
            if (b == Me) now = "PB";
            else if (b is IMyThrust) now = (Hydrogen(b) ? "Thruster H2 " : "Thruster Ion ") + SideOf(m.Backward);     // the way it pushes the ship
            else if (b is IMyLargeTurretBase) now = (b is IMyLargeGatlingTurret ? "Gatling " : "Turret ") + SideOf(m.Up);
            else if (Rail(b)) now = "Railgun";
            else if (b is IMyCameraBlock) now = "Camera " + way;
            else if (b is IMyShipConnector) now = "Connector " + way;
            else if (b is IMyOffensiveCombatBlock) now = "AI Offensive";
            else if (b is IMyDefensiveCombatBlock) now = "AI Defensive";
            else if (b is IMyFlightMovementBlock) now = "AI Flight";
            else if (b is IMyGyro) now = "Gyro";
            else if (b is IMyReactor) now = "Reactor";
            else if (b is IMyBatteryBlock) now = "Battery";
            else if (b is IMyGasTank) now = Hydrogen(b) ? "Tank H2" : "Tank O2";
            else if (b is IMyCargoContainer) now = Flag(b, AmmoKey) > 0 ? "Cargo Ammo" : "Cargo";
            else if (b is IMyRadioAntenna) now = "Antenna";
            else if (b is IMyBeacon) now = "Beacon";
            else if (b is IMyRemoteControl) now = "Remote Control";
            else if (b == _cab) now = "Cockpit";
            else if (b == _scan) now = "LCD Skaner";
            return now + mark;
        }

        // The side of the ship a direction of the world points to, seen from the cockpit.
        string SideOf(Vector3D d)
        {
            var m = _pit != null ? _pit.WorldMatrix : Me.CubeGrid.WorldMatrix;
            double f = Vector3D.Dot(d, m.Forward), u = Vector3D.Dot(d, m.Up);
            return Math.Abs(f) > 0.7 ? f > 0 ? "Front" : "Back" : Math.Abs(u) > 0.7 ? u > 0 ? "Up" : "Down" : Vector3D.Dot(d, m.Right) > 0 ? "Right" : "Left";
        }

        // The new blocks, set as the state wants them. State, order, place of the base and the measured mass stay. The command odswiez, and Service.cs
        // when the drone has put a lost block back: on no clock.
        void Refresh()
        {
            double mass = _mass;
            Find();
            _mass = mass;
            Setup(false);
            Cells(); _hp = Hp();               // blocks more or less are no hit
            DockRadioStart(_con, false);
            Ai(_st == St.Fight);
            Charging();
            if (_st == St.Docked) Release(false);
            Measure();                         // the thrusters of the new list
        }

        static string Short(string name)
        {
            string s = "";
            foreach (char c in name ?? "") if (char.IsUpper(c) || char.IsDigit(c)) s += c;
            return s;
        }

        // There, whole and of this ship. "Ignore" counts only for what looks around: a gyro or a thruster with it is flown with all the same.
        bool Ok(IMyTerminalBlock b)
        {
            return b != null && Ours(b) && b.IsFunctional && !((b is IMyLargeTurretBase || b is IMySensorBlock || b is IMyCameraBlock) && Ignored(b));
        }

        bool Attached { get { return _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected; } }
        bool Flying { get { return _st == St.Leave || _st == St.Fight || _st == St.Home || _st == St.Dock || _st == St.Doomed; } }

        // The connector of the base it is locked to, 0 = none.
        long Mate() { return Attached && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0; }

        // In the port the blocks are switched off on purpose; in flight a second after the start they have to run.
        bool Usable(IMyTerminalBlock b) { return Ok(b) && (!Flying || _time - _flyT < 1 || b.IsWorking); }

        // The switch "AI Behavior" of an AI block: the API has no property for it.
        void Behave(IMyTerminalBlock b, bool on)
        {
            if (!Ours(b) || _aiBad) return;
            // A server with another version of the game must not stop the script here.
            try { if (b.GetProperty("ActivateBehavior") != null && b.GetValueBool("ActivateBehavior") != on) b.SetValueBool("ActivateBehavior", on); }
            catch (Exception) { _aiBad = true; }
        }

        bool _aiBad;       // the switch cannot be set from a script here: the player sets it

        // fly: the AI blocks fly the drone and shoot. Otherwise the AI Offensive block only watches; in manual it is off too.
        // Broken ones as well: they would come back switched on when they are welded.
        void Ai(bool fly)
        {
            bool move = fly && !_own || RadarNeedsMove && !_hold && _st == St.Docked;
            for (int i = 0; i < _moves.Count; i++)
            {
                if (!Ours(_moves[i])) continue;
                if (!move) Behave(_moves[i], false);
                _moves[i].Enabled = move;
                if (move) Behave(_moves[i], true);
            }
            for (int i = 0; i < _defs.Count; i++) Behave(_defs[i], false);
            for (int i = 0; i < _offs.Count; i++) { if (Ours(_offs[i])) _offs[i].Enabled = !_hold; Behave(_offs[i], !_hold); }
            // Turrets guard the ship always. A gun that looks straight ahead is off outside a fight: in the port a cannon must not fire at all. In manual it is the pilot's.
            // A railgun that is off does not charge, nor does it lose its charge: it stays on. The game fires it only with the AI Flight block at work, or this script (Battle): off while AI Flight flies, or both would go at once.
            for (int i = 0; i < _guns.Count; i++)
            {
                bool aims = _guns[i] is IMyLargeTurretBase;
                if (Ours(_guns[i]) && (aims || !_hold)) _guns[i].Enabled = aims || (fly ? !OwnOrbit || _own || _free || !Rail(_guns[i]) : !move && Rail(_guns[i]));
            }
        }

        // Once, when he takes over: the drone left the guns that look straight ahead off, and he must be able to shoot.
        void GunsOn()
        {
            for (int i = 0; i < _guns.Count; i++) if (Ours(_guns[i]) && !(_guns[i] is IMyLargeTurretBase)) _guns[i].Enabled = true;
        }

        // Where the ship's axes, speed and mass come from, null = both are gone. Never the grid: the cockpit of this ship looks to Down of its grid.
        IMyShipController Helm { get { return Ok(_rc) ? _rc : Ok(_pit) ? _pit : null; } }

        // Why it cannot fight, null = it can: one whole big gun and one magazine for the big guns are enough.
        string NoGuns()
        {
            bool gun = false;
            for (int i = 0; i < _guns.Count; i++) if (_big[i] && Ok(_guns[i])) gun = true;
            return _guns.Count == 0 ? "brak dzial" : !gun ? "dziala uszkodzone" : _shots == 0 ? "brak amunicji" : null;
        }

        bool Hunted()
        {
            for (int i = 0; i < _offs.Count; i++)
            {
                var o = _offs[i];
                if (!Ok(o) || !o.IsWorking) continue;
                var s = o.SearchEnemyComponent;
                if (s != null && s.FoundEnemyId.HasValue) return true;
                IMyAttackPatternComponent c;
                if (o.TryGetSelectedAttackPattern(out c) && c != null && c.HasEnemy) return true;
            }
            return false;
        }

        // ---------- somebody there ----------

        // Somebody controls a cockpit. Asked of damaged ones too. Turrets and the Remote Control as well: the game takes the cockpit
        // from a pilot while he looks through one of them, and he is aboard all the same.
        bool Seated()
        {
            for (int i = 0; i < _seats.Count; i++) if (Ours(_seats[i]) && _seats[i].IsUnderControl) return true;
            for (int i = 0; i < _turrets.Count; i++) if (Ours(_turrets[i]) && _turrets[i].IsUnderControl) return true;
            return false;
        }

        // Once a second. Nobody becomes the pilot by sitting down, but who has been one and left the seat is gone after PilotGoneSec.
        void Seats()
        {
            _sits = Seated();
            if (!_hold) return;
            if (_sits) { _sitT = _time; if (!_had) { _had = true; Save(); } }
            else if (_had && _time - _sitT >= PilotGoneSec) Auto();
        }

        // From the pilot back to the script.
        void Auto()
        {
            _why = "";
            if (!_hold) return;
            _hold = _had = false;
            Enter(St.Idle);
        }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            // An error stops the script: it must not leave thrusters and gyros overridden.
            try { Run(argument); }
            catch (Exception)
            {
                // Each by itself: the block that caused it may do it again. Without the dampeners she would fly on for good.
                foreach (var a in new Action[] { () => Release(true), () => Helm.DampenersOverride = true }) try { a(); } catch (Exception) { }
                throw;
            }
        }

        double _tickT = -1, _hullT = -9;       // when Lights and Talk ran last; the walk over the hull
        bool _hullDue;
        string _echo = "";

        void Run(string argument)
        {
            LoadMeter();
            double last = Runtime.TimeSinceLastRun.TotalSeconds;
            _dt += last;
            // Too dear for the server: this run is left out, its time goes to the next one. Never near a port, with a command, or when the ship was let go or somebody sat down or got up.
            if (_st != St.Dock && _st != St.Leave && Attached == _was && Seated() == _sits && string.IsNullOrWhiteSpace(argument) && LoadRest(_own ? 10 : Flying ? 20 : _sits ? 30 : LoadIdle))
            {
                // DockRadio.cs and Net.cs count only the time since the last run by themselves: an old consent of the base must not look new.
                _dpT += last; _netT += last;
                Echo(_echo); return;
            }
            _time += _dt; _run++;
            // Just let go of the port: the measured mass is still that of both ships.
            bool held = Attached;
            if (_was != held) _massT = held ? 0 : _time + 0.2;
            _was = held;
            bool sec = _time - _slowT >= 1 || _massT > 0 && _time >= _massT;
            if (sec) { _slowT = _time; Slow(); if (_st != St.Docked || _time - _hullT > 2.5) _hullDue = true; }
            // The walk over the hull not in the run of the inventories, unless every run is that one.
            if (_hullDue && (!sec || Runtime.UpdateFrequency == UpdateFrequency.Update100)) { _hullDue = false; _hullT = _time; Hull(); }
            // In the lane of a port there are 60 runs a second: what needs no more than ten waits for its turn. Never the flying.
            bool tick = sec || _time - _tickT > 0.09;
            Measure();
            if (sec) Seats();
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower().Replace('\u00f3', 'o').Replace('\u0107', 'c').Replace('\u015b', 's').Replace('\u017c', 'z'));     // typed with Polish letters
            // The radio first: what Step decides rests on the newest place of the base. The flags are those of the run before.
            bool lane = _st == St.Dock || _st == St.Leave && !Attached;
            DockRadioTick(_wantOut || lane || _st == St.Leave || _st == St.Home && _nearPort && _tries < MaxTries, lane, !Attached && _seatPort != 0 && _dpPort == _seatPort);
            // The time and the place of the answer itself: the same answer read again a second later is not newer.
            if (DockHasPort) { _ball = _dpMsg.Item4; _ballV = _dpMsg.Item2 + _dpMsg.Item3.Cross(_dpMsg.Item4 - _dpMsg.Item1.Translation); _ballR = _dpMsg.Item5; _ballT = _time - DockAge; _ballKnown = true; NoteBase(); }
            else if (!_ballKnown && Attached && Ok(_con) && _con.OtherConnector != null)
            {
                // Nobody has told where the base is: the ship it is locked to is taken for her. With a place known it may be somebody else's.
                var hull = _con.OtherConnector.CubeGrid.WorldVolume;
                _ball = hull.Center; _ballV = _v; _ballR = hull.Radius; _ballT = _time; _ballKnown = true; NoteBase();
            }
            PinTake();
            if (Flying) Watch();
            _tau = Tau;
            Step();
            Magnet();
            tick |= _st != St.Dock && _st != St.Leave;
            if (tick) { _tickT = _time; Lights(); Talk(sec); }     // after Step: by the state it is in now
            else _netT += last;                     // the clock of Net.cs, which Talk moves on
            // In a run that does not look around (Foes) one of three: a frame of the scanner, a screen of the cockpit, a ray. By the clock: beside a port there are 60 runs a second. Nobody seated: no picture.
            if (!sec || Runtime.UpdateFrequency == UpdateFrequency.Update100)
            {
                if (_sits && _time >= _drawT) Frame();
                else if (!Screen() && !Attached) { RayTick(); Peek(); }
            }
            if (sec)
            {
                if (_st == St.Docked && Attached && _time >= _dokT) NoteDock();
                Power();
                Supply();
                Ask();
                Tell();
            }
            // In every run: the game wipes what the last one wrote.
            if (tick) _echo = _panel + "\nKanal: " + _dpCh + "\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount + "\n" + LoadText();
            Echo(_echo);
            _dt = 0;
            // Close to the port the place of a moving port must not be old.
            // At rest slowly, but not with a drone at work (it gets a frame every 0.3 s), nor while a way to a damaged block is looked for, nor free in space
            // In the port the connector carries the messages as well.
            // Nor before the screens of the cockpit say that nobody is seated: a few seconds.
            bool busy = _nhWho != 0 || _hudLeft > 0 || _fxTry >= 0 && _fxList.Count > 0;
            Runtime.UpdateFrequency = _st == St.Dock || _st == St.Leave ? UpdateFrequency.Update1
                : (_st == St.Idle || _st == St.Docked && !_wantOut) && !_foe && !_sits && !busy ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }

        // Heard just now, or she stood still when she was last seen: then she is there without a radio too.
        bool BallSure { get { return _ballKnown && (_time - _ballT <= 3 || _ballV.Length() < 0.1); } }

        // Decided once, at the first sure place of the base in this fight.
        void Leash()
        {
            if (!BallSure) return;
            bool inside = Vector3D.Distance(_p, BallNow()) <= LeashM;
            if (_leash == 0) _leash = inside ? 2 : 1; else if (inside) _leash = 2;
        }

        const int CellsMax = 2500;         // cells of the box of the grid looked through once, at the start (the game limits the work of one run); RailgunDroneP_2 has 5 x 9 x 13 = 585.
                                           // A bigger one is measured by its terminal blocks only

        // Where the grid of the drone has blocks, each block once, and every cell of its armour.
        void Cells()
        {
            _cells.Clear();
            var g = Me.CubeGrid;
            Vector3I lo = g.Min, hi = g.Max, n = hi - lo + Vector3I.One;
            if ((long)n.X * n.Y * n.Z > CellsMax)
            {
                for (int i = 0; i < _tmp.Count; i++) if (_tmp[i].CubeGrid == g) _cells.Add(_tmp[i].Position);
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

        void Command(string c)
        {
            if (c == "stop")
            {
                bool his = _hold;
                _hold = true; _had = Seated(); _sitT = _time; _why = ""; _wantOut = false;
                Enter(St.Idle);
                if (!his) GunsOn();
            }
            else if (c == "auto") Auto();
            else if (c == "atak")
            {
                string no = Attached ? NotReady() : Cant();
                if (no != null) { _why = no; return; }     // refused: whose the ship is stays as it was
                Auto();
                _why = "";
                // Not beside the port: out of the lane first.
                if (_st == St.Dock && !Attached) { GiveUp("atak, odlatuje"); _tries = 0; }
                else if (Attached) { _wantOut = true; _wantT = _time; }
                else if (_st != St.Leave) Enter(St.Fight);
                _ordered = true;
            }
            else if (c == "wroc" || c == "dock")
            {
                Auto();
                _why = ""; _wantOut = _ordered = false;
                if (Attached) { if (_st != St.Docked) Enter(St.Docked); return; }
                _homeWhy = Order; _tries = 0;
                if (_st != St.Dock) Enter(St.Home);        // docking already: it goes on
            }
            else if (c == "skaner") { _why = ScanSwitch(); Frame(); }      // at once: with nobody there no other frame would wipe it
            else if (c == "odswiez") { _why = Fresh; Refresh(); }
            else _why = "nie znam: " + c;
        }

        string NotReady(double charge = ReadyCharge)
        {
            string c = Cant();
            if (c != null && c != NoPower) return c;
            if (Lame) return "uszkodzony naped";
            if (_charge < charge) return charge < ReadyCharge ? "malo pradu" : "bateria sie laduje";
            if (Thirsty(charge < ReadyCharge ? HomeH2 : ReadyH2)) return Dry;
            return NoGuns();
        }

        const string Dry = "malo wodoru";
        bool Thirsty(double low) { return _gas && _h2 < low; }
        static bool Rail(IMyTerminalBlock b) { return (b.BlockDefinition.SubtypeId ?? "").Contains("Railgun"); }
        static bool Hydrogen(IMyTerminalBlock b) { return (b.BlockDefinition.SubtypeId ?? "").Contains("Hydrogen"); }

        const string NoPower = "koniec pradu", NoSide = "brak ciagu w jedna strone";
        // One way has only its last thruster left, or the ship its last gyro. Before that it fights on. Nothing is compared with the start: a Recompile does not mend a wreck.
        bool Lame { get { return _gyroOk < MinGyros || Array.Exists(_cnt, n => n < MinThrust); } }

        // The interior lights: colour 0 green, 1 blue, 2 yellow, 3 orange, 4 red, 5 white, and how fast they blink.
        void Lights()
        {
            if (!StatusLights || _lights.Count == 0) return;
            int c; float blink;
            if (_st == St.Doomed || !_hold && Cant() != null) { c = 3; blink = 0.5f; }
            // In manual the AI Offensive block is off (_foe says nothing) and there is no St.Fight: what the turrets and the sensor see now.
            else if (_st == St.Fight || _hold && Nearest(true) != null) { c = 4; blink = 0.5f; }
            else if (_nhWho != 0) { c = 1; blink = 0; }        // before the damage: that is what it comes for
            else if (_hurt > 0) { c = 3; blink = 1.5f; }
            else if (_st == St.Docked ? NotReady() != null : _st == St.Home && _homeWhy != Calm || _why.Length > 0 && _why != Fresh && !_why.StartsWith("Skaner")
                || _hold && (_shots == 0 || Cant() != null)) { c = 2; blink = 1.5f; }
            else { c = _hold ? 5 : 0; blink = Flying ? 3 : 0; }
            // Read every run, written only where a light differs: also one that a player changed by hand.
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                if (!Ok(l)) continue;
                if (!l.Enabled) l.Enabled = true;
                if (l.Color != Moods[c]) l.Color = Moods[c];
                if (Math.Abs(l.BlinkIntervalSeconds - blink) > 0.01f) l.BlinkIntervalSeconds = blink;
                if (Math.Abs(l.BlinkLength - 50) > 0.5f) l.BlinkLength = 50;
            }
        }

        // Why it cannot fly home, null = it can. Empty batteries, or none, are no reason while a reactor gives power or a hydrogen engine works.
        string Cant() { return _gyroOk == 0 ? "gyro zniszczone" : _weak ? NoSide : _charge < DoomCharge && !_reacOn ? NoPower : null; }

        // Once a second: things that change slowly.
        void Slow()
        {
            double max = 0, now = 0;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i]) && _bats[i].Enabled) { now += _bats[i].CurrentStoredPower; max += _bats[i].MaxStoredPower; }
            _charge = max > 0 ? now / max : 0;
            // The modules know the ship by _pit alone: while the cockpit is shot away or broken, the Remote Control does.
            if (Ok(_cab)) _pit = _cab; else if (Ok(_rc)) _pit = _rc;
            var helm = Helm;
            if (!Attached && helm != null && (_massT <= 0 || _time >= _massT)) { _mass = Math.Max(1, helm.CalculateShipMass().PhysicalMass); _massT = 0; }
            Gas();
            _foe = Hunted();
            _ammo = _shots = 0; _hurt = 0; _hurtTxt = ""; _ice = _uran = 0;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                bool gone = b.Closed || !b.IsSameConstructAs(Me);
                if (!gone)
                {
                    for (int k = 0; k < b.InventoryCount; k++)
                    {
                        var inv = b.GetInventory(k);
                        _items.Clear(); inv.GetItems(_items);
                        for (int j = 0; j < _items.Count; j++)
                        {
                            var it = _items[j].Type;
                            if (it.SubtypeId == "Ice" && it.TypeId.EndsWith("Ore")) _ice += (double)_items[j].Amount;
                            if (it.SubtypeId == "Uranium" && it.TypeId.EndsWith("Ingot")) _uran += (double)_items[j].Amount;
                            if (!it.TypeId.EndsWith("AmmoMagazine")) continue;
                            // Only what a working gun takes and can get: in it already, or with a conveyor way to it.
                            bool can = false, big = false;
                            for (int g = 0; !big && g < _guns.Count; g++)
                                if ((!can || _big[g]) && Ok(_guns[g]) && (_shells[g].Count == 0 || _shells[g].Contains(it.SubtypeId)) && (_guns[g] == b || inv.CanTransferItemTo(_guns[g].GetInventory(), it)))
                                { can = true; big = _big[g]; }
                            if (can) _ammo += (int)_items[j].Amount;
                            if (big) _shots += (int)_items[j].Amount;
                        }
                    }
                    var s = b.CubeGrid.GetCubeBlock(b.Position);
                    if (s != null && s.MaxIntegrity > 0 && (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity >= 0.99f) continue;
                }
                if (++_hurt <= 4) _hurtTxt += (_hurt > 1 ? ", " : "") + (gone ? "BRAK " : "") + b.CustomName;
            }
        }

        void Hull()
        {
            float hp = Hp();
            // Since the last look: hit. Not on the way in or out of a port, where it may only have touched her.
            if (_hp >= 0 && hp < _hp - 1 && _st != St.Dock && _st != St.Leave) _hitT = _time;
            _hp = hp;
        }

        // ---------- radio, repairs: the modules ----------

        const double StartSec = 60;            // s after a recompile without a call for the drone
        // Every run.
        void Talk(bool sec)
        {
            string no = Away();
            _nhQuiet = no.Length > 0;
            // The job goes with the drone: the module would go on measuring ways and sending frames for nobody. After the silence only a fresh check calls.
            if (_nhQuiet) { if (_fxJob != null || _fxAlt != null) { FixDrop(); _fxAlt = null; } _fxJobT = -1e9; }
            // While no drone may come the ship is not checked for it: that costs time in a fight, and switches the projector on. A second after that it is.
            if (!ListReady() || _nhQuiet) _fxScanT = _time - RepairScanSec + 1;
            // The ship comes before the drone: what was dark for it burns again at once, not after FlameSec. Only after a start there is time:
            // the drone may still be in the nozzle.
            if (_nhQuiet && no != JustOn) _fxFireT = _fxDarkT = -1e9;
            GuestTick(no);                         // with the clock of Net.cs in it
            if (!FixOn) NetTick(Runtime.TimeSinceLastRun.TotalSeconds);
            if (sec)
            {
                ScanLook();
                foreach (var t in _ctcs) if (Ok(t) && t.IsWorking && t.HasTarget) See(t.GetTargetedEntity());
                ShareTick(_v);
            }
            if (sec) Radio();
        }

        // Why no welder drone may come, "" = it may. Then the ship does not call either.
        string Away()
        {
            return _st == St.Fight ? "walka" : _st == St.Leave || _st == St.Home || _st == St.Dock ? "leci" : Keys() ? "pilot leci"
                : _v.Length() > 1 ? (_hold ? "pilot leci" : "leci") : _time < StartSec ? JustOn : "";
        }
        const string JustOn = "start";

        // Somebody at the controls wants to move: before the ship does.
        bool Keys()
        {
            for (int i = 0; i < _seats.Count; i++) if (Ok(_seats[i]) && _seats[i].IsUnderControl && _seats[i].MoveIndicator != Vector3.Zero) return true;
            return false;
        }

        void Radio()
        {
            for (int i = 0; i < _ants.Count; i++)
            {
                var a = _ants[i];
                if (!Ok(a)) continue;
                // It cannot find the base without its radio.
                if (!a.Enabled) a.Enabled = true;
                if (!a.EnableBroadcasting) a.EnableBroadcasting = true;
                if (a.Radius != RadioRange) a.Radius = RadioRange;
            }
        }

        // For Scanner.cs: runs since the start, and where the ship is.
        long _run;
        Vector3D _pos { get { return _p; } }
        double _drawT;                         // when the next frame of the scanner is due
        void Frame() { _drawT = _time + 0.49; ScanDraw(); }

        const int ListWork = 8000;             // blocks of the list compared in one run, about a third of the work the game allows

        // The list of lost blocks (tools/bplist.py) in Custom Data is read in one run and put over the ship in the next, by a sample of her blocks. Service.cs does both in
        // one run with every block: 79 times 256 here, too near to the 50,000 instructions at which the game stops a script. As in src/LargeFighter. true: done.
        bool ListReady()
        {
            if (!RepairAsk || !Rebuild || _fxSeen || _fxErr.Length > 0) return true;
            if (_pit == null || _pit.Closed) return false;
            if (!_fxRead)
            {
                _fxRead = true;
                try { FixRead(); } catch (Exception) { _fxErr = "lista w Custom Data uszkodzona, wklej ja jeszcze raz"; }
                return false;
            }
            if (_fxMade.Count == 0) return true;
            var all = new List<IMyTerminalBlock>(_tmp);
            int n = Math.Min(all.Count, Math.Max(5, ListWork / _fxMade.Count));
            _tmp.Clear();
            for (int i = 0; i < n; i++) _tmp.Add(all[i * all.Count / n]);
            _fxSeen = FixZero(_pit.CubeGrid);
            _tmp.Clear(); _tmp.AddRange(all);
            if (!_fxSeen) _fxErr = "lista w Custom Data jest innego statku";
            return true;
        }

        // ---------- power ----------

        // By litres: the tanks may be of different sizes.
        void Gas()
        {
            double h = 0, o = 0, hn = 0, on = 0;
            foreach (var t in _tanks)
            {
                // One that is off, or a player's own one on Stockpile, gives the thrusters nothing.
                if (!Ok(t) || !t.IsWorking || Ignored(t) && t.Stockpile) continue;
                double l = Math.Max(1, t.Capacity);
                if (Hydrogen(t)) { h += t.FilledRatio * l; hn += l; } else { o += t.FilledRatio * l; on += l; }
            }
            _h2 = hn > 0 ? h / hn : -1; _o2 = on > 0 ? o / on : -1;
        }

        // Once a second: the hydrogen engine is the last source of power, the generator fills its tank from ice. In the port the base charges the batteries.
        void Power()
        {
            // A reactor without uranium does not work.
            double max = 0, now = 0;
            for (int i = 0; i < _reacs.Count; i++)
            {
                var r = _reacs[i];
                if (Ok(r) && r.IsWorking) { max += r.MaxOutput; now += r.CurrentOutput; }
            }
            _reacOn = now > 0; _reacUp = max > 0;
            bool make = _h2 < H2Fill && (_ice >= IceMin || Attached);
            for (int i = 0; i < _gens.Count; i++) if (Ok(_gens[i]) && _gens[i].Enabled != make) _gens[i].Enabled = make;
        }

        // ---------- supplies from the base ----------

        // What one block is to hold of one thing: the line Key=Aim in its Custom Data. Kind: 0 uranium, 1 ice, 2 ammunition.
        class Want
        {
            public IMyTerminalBlock Block; public IMyInventory Inv; public MyItemType Type; public string Key; public int Kind;
            public double Aim, Have, T;        // T: not asked for before that
            public bool None, Full;            // the base had none; there was no room
            public bool Low { get { return Aim - Have >= (Kind == 2 ? 1 : Math.Max(0.001, Aim * 0.05)); } }     // what burns all the time is not taken by the crumb
        }
        static readonly MyItemType Ice = MyItemType.MakeOre("Ice"), Uranium = MyItemType.MakeIngot("Uranium");
        readonly List<Want> _wants = new List<Want>();
        readonly List<IMyCargoContainer> _store = new List<IMyCargoContainer>();      // of the base in whose port it stands
        static readonly string[] Goods = { "uran", "lod", "amunicja" };
        long _storeOf;                         // the port they were looked for from
        bool _storeOld;                        // something was not in them: look again
        double _storeT, _aimT, _askT;
        bool _asked; long _askTo;              // a list of what is short stands in the base; whom it went to
        string _cant = "";                     // the kinds the base has said she cannot make

        // Who is to be filled with what, and the lines that are missing. When the blocks were looked for.
        void Wants()
        {
            _wants.Clear();
            // Whole kilos that add up to UranAll: the first ones take one more.
            var mine = _reacs.FindAll(x => !Ignored(x));
            for (int i = 0; i < mine.Count; i++) Wish(mine[i], 0, "Uran", Uranium, Math.Floor(UranAll / mine.Count) + (i < UranAll % mine.Count ? 1 : 0));
            for (int i = 0; i < _gens.Count; i++) Wish(_gens[i], 1, "Lod", Ice, IceDefault);
            IMyTerminalBlock box = null;
            bool tag = false;
            double near = 0;
            Vector3D mid = Me.CubeGrid.WorldVolume.Center;
            for (int i = 0; !tag && i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (!(b is IMyCargoContainer) || Ignored(b)) continue;
                int f = Flag(b, AmmoKey);
                if (f == 0) continue;
                tag = f > 0;
                // Where magazines lie already the guns have a conveyor way to. None has any: the nearest to the middle of the ship.
                double d = Vector3D.Distance(b.GetPosition(), mid);
                _items.Clear(); b.GetInventory().GetItems(_items);
                foreach (var it in _items) if (it.Type.TypeId.EndsWith("AmmoMagazine")) d -= 1e3 + (double)it.Amount;
                if (tag || box == null || d < near) { box = b; near = d; }
            }
            if (box != null)
            {
                if (!tag) Put(box, AmmoKey + "=1");
                var kinds = new HashSet<string>();
                // The big guns first: what they take too goes by their number.
                for (int p = 0; p < 2; p++) for (int i = 0; i < _shells.Count; i++) if (_big[i] == (p == 0)) foreach (string k in _shells[i]) if (kinds.Add(k)) Wish(box, 2, "Zapas " + k, MyItemType.MakeAmmo(k), p == 0 ? ShellDefault : AmmoDefault);
            }
            Aims();
        }

        void Wish(IMyTerminalBlock b, int kind, string key, MyItemType type, double most)
        {
            var inv = b.GetInventory();
            if (inv == null) return;
            if (Line(b.CustomData, key) < 0) Put(b, key + "=" + most);
            _wants.Add(new Want { Block = b, Inv = inv, Type = type, Key = key, Kind = kind });
        }

        // The number behind key=, -1 = no such line. One that cannot be read is 0: nothing is taken for it.
        static double Line(string data, string key)
        {
            foreach (var line in data.Split('\n'))
            {
                var f = line.Split('=');
                double v;
                if (f.Length > 1 && f[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    return double.TryParse(f[1].Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0 ? v : 0;
            }
            return -1;
        }

        void Aims()
        {
            _aimT = _time + SupplySec;
            foreach (var w in _wants) w.Aim = Ignored(w.Block) ? 0 : Math.Max(0, Line(w.Block.CustomData, w.Key));     // marked with Ignore later: nothing more for it
        }

        // Once a second, after Power(). At most one transfer, or one look for a thing that is short.
        void Supply()
        {
            // A reactor or a generator on the conveyor would fill itself from the base, past the amount: off in the port, and before contact. In flight on: it draws what the ship has in her hold.
            bool alone = !Attached && _st != St.Dock;
            foreach (var w in _wants)
            {
                var g = w.Block as IMyGasGenerator;
                if (g != null && w.Aim > 0 && Ok(g) && g.UseConveyorSystem != alone) g.UseConveyorSystem = alone;
                var r = w.Block as IMyReactor;
                if (r != null && w.Aim > 0 && Ok(r) && r.UseConveyorSystem != alone) r.UseConveyorSystem = alone;
            }
            long port = _st == St.Docked ? Mate() : 0;
            if (port != _storeOf)
            {
                _storeOf = port; _store.Clear(); _storeOld = true; _storeT = 0; _aimT = 0; _cant = ""; _lootB = _lootI = 0;
                foreach (var w in _wants) { w.T = 0; w.None = w.Full = false; }
            }
            if (_time >= _aimT) Aims();
            if (port == 0) return;
            Want next = null;
            foreach (var w in _wants)
            {
                if (w.Block.Closed) continue;
                w.Have = (double)w.Inv.GetItemAmount(w.Type);
                if (!w.Low) w.None = w.Full = false;
                else if (_time >= w.T && Ok(w.Block) && (next == null || w.T < next.T)) next = w;     // who has waited longest
            }
            // By turns: a base that has nothing to give must not keep the rest aboard, nor a full one the ship empty.
            _turn = !_turn;
            if (UnloadRest && (_turn || next == null) && Unload()) return;
            if (next != null) Take(next);
        }

        bool _turn;
        int _lootB, _lootI;                    // the block and the stack to look at next: what is stuck does not hold up those behind it

        // One stack into a container of the base with the same owner: from containers and connectors all that no line of the block asks for and what is over it, from a reactor the uranium over its line.
        // false = nothing moved: the ship may take something in this run.
        bool Unload()
        {
            Stores();
            for (; _lootB < _tmp.Count; _lootB++, _lootI = 0)
            {
                var b = _tmp[_lootB];
                bool fuel = b is IMyReactor;
                if (!(fuel || b is IMyCargoContainer || b is IMyShipConnector) || !Ok(b) || Ignored(b)) continue;
                var inv = b.GetInventory();
                if (inv == null) continue;
                for (; _lootI < inv.ItemCount; _lootI++)
                {
                    var it = inv.GetItemAt(_lootI);
                    if (!it.HasValue) continue;
                    var type = it.Value.Type;
                    var w = _wants.Find(x => x.Block == b && x.Type == type);
                    // A reactor with 0 in its line is the player's. Ice stays where a generator burns it.
                    if (fuel && (w == null || w.Aim <= 0) || type == Ice && _gens.Count > 0) continue;
                    double had = (double)inv.GetItemAmount(type), over = had - (w != null ? w.Aim : Math.Max(0, Line(b.CustomData, "Zapas " + type.SubtypeId)));     // the line counts also while the gun for it is lost
                    if (over < 0.01) continue;
                    foreach (var s in _store)
                    {
                        if (s.Closed || s.OwnerId != Me.OwnerId || !inv.CanTransferItemTo(s.GetInventory(), type)) continue;
                        inv.TransferItemTo(s.GetInventory(), it.Value, (MyFixedPoint)Math.Min(over, (double)it.Value.Amount));
                        if ((double)inv.GetItemAmount(type) < had) { _askT = 0; return true; }
                    }
                    _lootI++; _storeOld = true;
                    return false;
                }
            }
            _lootB = _lootI = 0;
            return false;
        }

        void Stores()
        {
            if (!_storeOld || _time < _storeT) return;
            _storeOld = false; _storeT = _time + SupplySec;
            var port = _con.OtherConnector;
            GridTerminalSystem.GetBlocksOfType(_store, c => c.IsSameConstructAs(port) && !Ignored(c));
        }

        // From the first container of the base that has it and a conveyor way here. Never from her other blocks, nor from another ship in her ports.
        void Take(Want w)
        {
            Stores();
            for (int i = 0; i < _store.Count; i++)
            {
                if (_store[i].Closed) continue;
                var from = _store[i].GetInventory();
                var it = from.FindItem(w.Type);
                if (!it.HasValue || !from.CanTransferItemTo(w.Inv, w.Type)) continue;
                double had = w.Have, n = Math.Min(w.Aim - had, (double)it.Value.Amount);
                from.TransferItemTo(w.Inv, it.Value, (MyFixedPoint)(w.Kind == 2 ? Math.Floor(n) : n));
                // The answer of the game does not say whether anything fitted.
                w.Have = (double)w.Inv.GetItemAmount(w.Type);
                w.None = false; w.Full = w.Have <= had;
                if (w.Kind == 2) _askT = 0;    // told at once: she would have made again what has just left her stores
                // A generator at work is short again at once: what is filled rests, and what is not goes behind the others.
                w.T = _time + (w.Full || !w.Low ? SupplySec : 0);
                return;
            }
            _storeOld = true;
            foreach (var x in _wants) if (x.Type == w.Type) { x.None = true; x.T = _time + SupplySec; }
        }

        // Once a second, after Supply(): what spare magazines must lie in the base for this ship, on the way home and in the port. Flight control there
        // has the rest made. The whole list every time; she forgets it 60 s after the last one.
        void Ask()
        {
            bool on = _st == St.Home || _st == St.Dock || _st == St.Docked;
            if (on ? _time < _askT : !_asked) return;
            _askT = _time + SupplySec;
            string t = "";
            if (on) foreach (var w in _wants)
            {
                double n = w.Kind == 2 && Ok(w.Block) ? Math.Floor(w.Aim - (double)w.Inv.GetItemAmount(w.Type)) : 0;
                if (n > 0) t += (t.Length > 0 ? "," : "") + "AmmoMagazine/" + w.Type.SubtypeId + ":" + n.ToString("0", NetAny);
            }
            // Nothing short any more, or it flies off: the list that stands is taken back, once, where it was sent.
            if (t.Length == 0 && !_asked) return;
            _asked = t.Length > 0;
            // One that is gone or out of reach: to everybody.
            if (_asked) _askTo = _dpHome;
            t = "lista=" + t + ";";
            if (_askTo == 0 || !NetSend(_askTo, "ZAPAS", t)) { _askTo = 0; NetSend(0, "ZAPAS", t); }
        }

        // For the panel, in the port: how much of what it is to have it has.
        string Got()
        {
            string t = "";
            for (int k = 0; _st == St.Docked && k < 3; k++)
            {
                double aim = 0, have = 0;
                bool none = false, full = false, asked = false;
                foreach (var w in _wants)
                    if (w.Kind == k && w.Aim > 0 && Ok(w.Block)) { aim += w.Aim; have += Math.Min(w.Aim, w.Have); full |= w.Full; if (w.None) { if (k == 2 && !_cant.Contains(w.Type.SubtypeId)) asked = true; else none = true; } }
                if (aim > 0) t += (t.Length > 0 ? ", " : "") + Goods[k] + " " + Math.Round(have) + "/" + Math.Round(aim) + (asked ? " zlecono" + (none ? ", reszty brak w bazie" : "") : none ? " brak w bazie" : full ? " brak miejsca" : "");
            }
            return t;
        }

        // Where the base is now, from her last answer.
        Vector3D BallNow() { return _ball + _ballV * Math.Min(_time - _ballT, 60); }
        // Her speed to go with that place: none once the place is no longer moved on.
        Vector3D BallVel() { return _time - _ballT < 60 ? _ballV : Vector3D.Zero; }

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
            if (_pin == 0 || !DockHasPort || _dpPort != _pin || _time - DockAge <= _pT) return;
            _pm = _dpMsg.Item1; _pv = _dpMsg.Item2; _pw = _dpMsg.Item3; _pT = _time - DockAge;
            _pGo = _dpMsg.Item6.Item1; _pWorks = _dpMsg.Item6.Item2; _pBar = _dpMsg.Item6.Item6;
        }

        double PinAge { get { return _time - _pT; } }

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
            // Without a Remote Control and a cockpit the programmable block knows enough to brake.
            var h = Helm;
            MatrixD m = h != null ? h.WorldMatrix : Me.WorldMatrix;
            _p = h != null ? h.CenterOfMass : Me.GetPosition();
            _v = h != null ? h.GetShipVelocities().LinearVelocity : (Vector3D)Me.CubeGrid.LinearVelocity;
            _n = Ok(_con) ? _con.WorldMatrix.Forward : m.Backward;
            _g = Perp(m.Up, _n);
            _dir[0] = m.Right; _dir[1] = m.Left; _dir[2] = m.Up; _dir[3] = m.Down; _dir[4] = m.Backward; _dir[5] = m.Forward;
            if (_time >= _thrT) Thrusters();
            double low = double.MaxValue;
            for (int k = 0; k < 6; k++) low = Math.Min(low, _force[k]);
            _weak = low < 1;
            _acc = low * MaxPush / _mass;
        }

        // Every question to a block costs the server time: asked twice a second, remembered in between.
        void Thrusters()
        {
            _thrT = _time + 0.5; _gx = float.NaN;
            for (int k = 0; k < 6; k++) { _force[k] = 0; _cnt[k] = 0; }
            _gyroOk = 0; _side6.Clear(); _set.Clear();
            int ion = 0;
            for (int i = 0; i < _thr.Count; i++)
            {
                if (!Ok(_thr[i])) { _side6.Add(0); _set.Add(0); continue; }
                int side = Side(_thr[i]);
                if (!Hydrogen(_thr[i])) ion |= 1 << side;
                _side6.Add(side); _set.Add(_thr[i].ThrustOverridePercentage);
                if (Usable(_thr[i])) { _cnt[side]++; _force[side] += _thr[i].MaxEffectiveThrust; }
            }
            _gas = ion != 63;
            for (int i = 0; i < _gyros.Count; i++) if (Usable(_gyros[i])) _gyroOk++;
            // m from the centre of mass that no block sticks out of, however the ship turns. The centre of mass is inside its own ball (docked it is that of both ships).
            var ball = Me.CubeGrid.WorldVolume;
            _hull = ball.Radius + Math.Min(ball.Radius, Vector3D.Distance(ball.Center, _p));
        }

        // Which of the six directions this thruster pushes the drone in.
        int Side(IMyThrust t)
        {
            Vector3D d = t.WorldMatrix.Backward;
            for (int k = 0; k < 5; k++) if (Vector3D.Dot(d, _dir[k]) > 0.7) return k;
            return 5;
        }

        // ---------- when to give up ----------

        void Watch()
        {
            if (_st == St.Doomed) return;
            string c = Cant();
            if (c == null) { _cantT = -1; return; }
            // A few seconds of the same reason: a block that was just switched on does not work yet.
            if (_cantT < 0 || c != _cantWhy) { _cantT = _time; _cantWhy = c; }
            if (_time - _cantT <= 3) return;
            // Somebody in the seat: let go. An empty battery is no reason for that: letting go does not help it.
            bool here = Seated();
            if (here && c == NoPower) return;
            // Not in the lane of a port: as long as something pushes it out, it backs out first.
            if (here && _st == St.Dock && !Attached && PushOut())
            {
                GiveUp(c + ", odlatuje");
                if (_time - _stT < 180) return;
            }
            _why = here ? c + Fetch : c;
            // With no thrust to one side Doomed is the wait for rescue: also with somebody aboard, or she would drift for good.
            Enter(Attached ? St.Docked : here && c != NoSide ? St.Idle : St.Doomed);
        }

        // Has it thrust away from the port its connector looks at?
        bool PushOut()
        {
            for (int k = 0; k < 6; k++) if (_force[k] > 0 && Vector3D.Dot(_dir[k], _n) < -0.7) return true;
            return false;
        }

        // ---------- states ----------

        void Enter(St s)
        {
            // The one door to every state: in manual the script flies nowhere, and it is never Doomed.
            if (_hold || s == St.Idle) s = Attached ? St.Docked : St.Idle;
            if (s == St.Home) _ordered = false;
            if (!Flying) _flyT = _time;
            _rush = _tail = _blind = _seen = _own = _free = false; _silT = 0; _clearT = -9; _seekT = _time; _fired = null; _lock = null; _lockId = 0; _miss = 0; _qT = -9; NoGuess(); _los = Vector3D.Zero;
            if (_st == St.Dock || _st == St.Leave) _hp = Hp();     // what it lost touching the port is not a hit: measured from here on
            if (s == St.Idle) _foeT = -1;
            if (s == St.Fight) { _leash = 0; Leash(); }
            _st = s; _stT = _time; _back = false; _missT = 0; _magT = -1; _stallT = 0; _offT = 0; _bestD = 1e9; _lined = false; _nearPort = false; _cantT = -1;
            if (s != St.Docked) _wantOut = false;
            if (s != St.Leave && s != St.Dock) { _pin = 0; DockRadioKeep(0); }
            Release(s != St.Docked, s == St.Idle && FixOn);
            Ai(s == St.Fight);
            if (_rc != null) _rc.SetAutoPilotEnabled(false);       // a course somebody set by hand would fly against the script
            // The script flies with the dampeners off; the AI blocks and a parked drone want them on.
            var helm = Helm;
            if (helm != null) helm.DampenersOverride = s == St.Idle || s == St.Docked || s == St.Fight;
            Charging();
            if (s == St.Fight) _calmT = _time;
            if (s == St.Docked)
            {
                _tries = 0; _foeT = -1;
                NoteDock();
                // How it stands here: the next time it comes in turned the same way.
                var o = _con.OtherConnector;
                if (o != null) { _seatPort = o.EntityId; _seatUp = Vector3D.TransformNormal(Perp(_g, o.WorldMatrix.Forward), MatrixD.Transpose(o.WorldMatrix)); }
            }
            Save();
        }

        // In the port the fullest battery stays on Auto: with all on Recharge and no uranium the ship
        // would be dark the moment it is unlocked, and this script with it, so nothing would switch them back.
        void Charging()
        {
            IMyBatteryBlock k = null;
            foreach (var b in _bats) if (Ok(b) && b.Enabled && (k == null || b.CurrentStoredPower > k.CurrentStoredPower)) k = b;
            foreach (var b in _bats) if (Ok(b)) b.ChargeMode = _st == St.Docked && b != k ? ChargeMode.Recharge : ChargeMode.Auto;
            // The base fills the tanks; in flight one on Stockpile would give the thrusters nothing.
            foreach (var t in _tanks) if (Ok(t) && !Ignored(t) && Hydrogen(t)) { t.Enabled = true; t.Stockpile = _st == St.Docked; }
        }

        // Overrides off. on: the drone flies or hangs in space; otherwise it is parked in the port,
        // where running thrusters and gyros would push the base.
        // dark: a thruster that is off for the drone in its nozzle stays so, FixFlame switches it on.
        void Release(bool on, bool dark = false)
        {
            _thrT = 0; _set.Clear(); _gx = float.NaN;
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) 
                {
                    _thr[i].ThrustOverridePercentage = 0;
                    if (dark && _thr[i].CustomData.Contains(FlameMark)) continue;
                    Relight(_thr[i]); _thr[i].Enabled = on;
                }
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed)
                {
                    var g = _gyros[i];
                    g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false; g.Enabled = on;
                }
        }

        // ServiceGuest.cs switched it off for the drone in its flame: from here on it is switched by the state of the ship, and not on again by a mark that is left.
        static void Relight(IMyThrust t)
        {
            string d = t.CustomData;
            if (d.Contains(FlameMark)) { t.CustomData = d.Replace(FlameMark, ""); t.Enabled = true; }
        }

        void Step()
        {
            switch (_st)
            {
                case St.Idle:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    // Standing in space it attacks what it sees just the same, with what it has: no port to get ready in.
                    if (_hold) break;
                    if (_foe) { if (_foeT < 0) _foeT = _time; }
                    else { _foeT = -1; if (_why.StartsWith("wrog")) _why = ""; }
                    if (AutoLaunch && _foe && _time - _foeT >= LaunchSec)
                    {
                        string no = NotReady(HomeCharge);
                        if (no != null) { if (!_why.EndsWith(Fetch)) _why = "wrog, ale: " + no; break; }
                        _why = ""; _ordered = false;
                        Enter(St.Fight);
                    }
                    break;

                case St.Docked:
                    if (!Attached) { _why = _hold ? "" : "odpiety recznie"; Enter(St.Idle); break; }
                    if (_hold) break;
                    if (_foe) { if (_foeT < 0) _foeT = _time; }
                    else { _foeT = -1; if (_why.StartsWith("wrog")) _why = ""; }
                    if (!_wantOut && AutoLaunch && _foe && _time - _foeT >= LaunchSec)
                    {
                        // Shot at in the port it does not wait for the battery: out with what it has, above HomeCharge.
                        bool hit = _time - _hitT < HitSec;
                        string no = NotReady(hit ? HomeCharge : ReadyCharge);
                        if (no != null) { _why = "wrog, ale: " + no; break; }
                        _wantOut = true; _ordered = false; _wantT = _time; _rush = hit;
                    }
                    if (!_wantOut) { if (_why.StartsWith("czekam")) _why = ""; break; }
                    // Under attack the base may fly or turn and never give its consent: then out without it.
                    bool go = DockGo && _dpPort == Mate() && _dpMsg.Item3.Length() < 0.005;
                    if (!go && _time - _wantT < (Deaf && DockAge > 5 ? 0 : ConsentSec)) { _why = DockHasPort ? "czekam na zgode bazy" : "czekam na sygnal bazy"; break; }
                    string bad = NotReady(_rush ? HomeCharge : ReadyCharge);
                    if (bad != null) { _why = bad; _wantOut = false; break; }
                    var oc = _con.OtherConnector;
                    if (oc == null) break;     // in a moment the game tells it
                    _why = go ? "" : "wylot bez zgody bazy";
                    _upLocal = _seatUp;        // out the way it stands: the connector is not in the middle of the drone
                    // The port it really stands in, as it is now and moving as the drone moves with it: enough to get out without the radio.
                    _pin = oc.EntityId; _pm = FaceOf(oc); _pT = _time; _pBar = new Vector3D(0, -1, 0);
                    NoteDock();
                    // Locked to her the drone turns as the base turns.
                    _pw = Helm != null ? Helm.GetShipVelocities().AngularVelocity : Vector3D.Zero;
                    _pv = _v + _pw.Cross(_pm.Translation - _p);
                    DockRadioKeep(_pin);
                    Enter(St.Leave);
                    break;

                case St.Leave:
                    if (Attached) { _con.Disconnect(); _con.Enabled = false; break; }
                    if (Corridor(true)) Enter(St.Fight);
                    break;

                case St.Fight:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    if (_foe) { _calmT = _time; _ordered = false; }
                    // A fight begun beyond the leash (it stood out there and saw an enemy) is fought there; the leash holds again once it has been inside.
                    Leash();
                    string dry = NoGuns(), home = _charge < HomeCharge ? "malo pradu" : dry != null ? dry
                        : Lame ? "uszkodzony naped" : Thirsty(HomeH2) ? Dry
                        : BallSure && _leash == 2 && Vector3D.Distance(_p, BallNow()) > LeashM ? "za daleko od bazy"
                        : _time - _calmT > (_ordered ? AttackSec : CalmSec) ? Calm : null;
                    if (home != null) { _homeWhy = home; _why = ""; Enter(St.Home); }
                    else if (OwnOrbit) Battle();
                    break;

                case St.Home:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }      // docked by hand
                    // Only when nothing else sent it home.
                    if (_foe && _homeWhy == Calm && Cant() == null && _charge > HomeCharge && !Thirsty(HomeH2)) { _why = ""; Enter(St.Fight); break; }
                    if (DockAge <= 5) { _silT = 0; _seen = false; }
                    if (!DockHasPort)
                    {
                        if (_dokOk && (Deaf || _silT > DeafSec)) { ByMemory(); break; }
                        // Far away the base cannot be heard: back to where it was.
                        // Silence: asks as one that wants in, then the radio forgets the old base after 10 s and any base may answer.
                        _nearPort = DockAge > 5;
                        Vector3D ball = BallNow();
                        double way = Vector3D.Distance(_p, ball), stop = _ballR + _hull + 120;
                        if (_ballKnown && way > stop + 20) { _why = "wracam w zasieg bazy"; GoTo(ball + (_p - ball) * (stop / way), Vector3D.Zero); _tail = false; Aim((ball - _p) / way, Vector3D.Zero, true); break; }
                        // A base that answers without a free port is found already.
                        if (_nearPort) _silT += _dt;
                        Hold(); _why = DockAge <= 5 ? "czekam na wolny port" : "czekam na sygnal portu";
                        break;
                    }
                    MatrixD port = DockPortNow();
                    Vector3D f = port.Forward, q = port.Translation + f * StandDist(port), qv = DockSpeed + _dpMsg.Item3.Cross(q - port.Translation);
                    GoTo(q, qv);
                    // A long way it flies nose first, as the Remote Control faces: its side thrusters are the weak ones. Near the port it turns the connector to it.
                    // TurnSec before the end: at the speed it has, and at least as far as the braking takes that long. Once begun it keeps to it, whatever the speed does (_tail).
                    double far = Vector3D.Distance(_p, q);
                    if (far <= _hull + Math.Max((_v - qv).Length(), Plan * TurnSec) * TurnSec / 2) _tail = true;
                    if (_tail) Aim(-f, Vector3D.Zero); else Aim((q - _p) / far, Vector3D.Zero, true);
                    _nearPort = Vector3D.Distance(_p, q) < 150;
                    if (!Ok(_con)) { _why = "connector uszkodzony, zabierz mnie"; break; }
                    if (_tries >= MaxTries) { _why = "nie moge zadokowac, zabierz mnie"; break; }
                    if (_why.StartsWith("czekam") || _why.StartsWith("wracam w")) _why = "";        // said again below when it is still so
                    if (Vector3D.Distance(_p, q) > 1.5 || (_v - qv).Length() > 0.3 || Vector3D.Dot(_n, f) > -0.998) break;
                    if (!DockGo || _dpMsg.Item3.Length() >= 0.005) { _why = !_dpMsg.Item6.Item2 ? "czekam: port zajety albo bez pradu" : "czekam na zgode bazy"; break; }
                    // Where it has stood it fits turned the same way; in a new port square to the blocks of the base, the nearest of the four ways.
                    _upLocal = Vector3D.TransformNormal(Perp(_g, f), MatrixD.Transpose(port));
                    if (_dpPort == _seatPort) _upLocal = _seatUp;
                    else _upLocal = Math.Abs(_upLocal.X) > Math.Abs(_upLocal.Y) ? new Vector3D(Math.Sign(_upLocal.X), 0, 0) : new Vector3D(0, _upLocal.Y < 0 ? -1 : 1, 0);
                    _pin = _dpPort; _pT = -1e9; PinTake(); DockRadioKeep(_pin);
                    Enter(St.Dock);
                    break;

                case St.Dock:
                    // From memory: the port stands still, and whatever connector is there is the right one.
                    // The base is heard again: with her consent for this same port it goes on by the radio, else out.
                    if (_blind && !_back && DockAge <= 5)
                    {
                        if (DockGo && Vector3D.Distance(_dpMsg.Item1.Translation, _dok.Translation) < 1 && Vector3D.Dot(_dpMsg.Item1.Forward, _dok.Forward) > 0.998)
                        {
                            _blind = false; _pin = _dpPort; _pT = -1e9; PinTake(); DockRadioKeep(_pin);
                            _upLocal = Vector3D.TransformNormal(_dok.Up, MatrixD.Transpose(_pm));
                        }
                        else GiveUp("baza nie daje zgody, odlatuje");
                    }
                    if (_blind) { _pT = _time; if (Ok(_con) && _con.OtherConnector != null) _pin = _con.OtherConnector.EntityId; }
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
                        if (_magT < 0) _magT = _time;
                        _con.Connect();
                        if (Attached && Mate() == _pin) { _why = ""; Enter(St.Docked); break; }
                        // In the magnet and it does not lock: out, the lane is not held for good.
                        if (_time - _magT > 3) GiveUp("port nie zapina, poprawiam podejscie nr " + (_tries + 2));
                    }
                    if (Corridor(_back) && _back) { if (_ordered) { _why = ""; Enter(St.Fight); } else Enter(St.Home); }
                    break;

                case St.Doomed:
                    if (Attached) { Enter(St.Docked); break; }
                    Drive(-_v);
                    string cant = Cant();
                    if (cant == null)
                    {
                        // It works again: home after 3 s of that.
                        if (_cantT < 0) _cantT = _time;
                        if (_time - _cantT > 3) { _homeWhy = "po awarii"; _why = ""; Enter(St.Home); }
                        break;
                    }
                    _cantT = -1;
                    // Nothing pushes against the way any more: it turns its stronger end there, or it would drift for good and no drone could work on it. Not round a drone at work.
                    if (_weak)
                    {
                        double fast = _v.Length();
                        if (fast > (_nhWho != 0 ? 1 : 0.1)) Aim(-_v / fast, Vector3D.Zero, _force[5] > _force[4]); else Aim(_n, Vector3D.Zero);
                    }
                    // It waits for rescue: a drone may weld it, or somebody takes the seat.
                    _why = (cant == NoSide && _h2 >= 0 && Thirsty(0.01) ? "koniec wodoru" : cant) + Fetch;
                    if (cant != NoSide && Seated()) Enter(St.Idle);
                    break;
            }
        }

        // A connector pulls again 4 s after it let go. Switched off it does not: off while the drone flies out of the port.
        void Magnet()
        {
            // The switch is the pilot's, but what the script has switched off comes back.
            if (!Ok(_con) || Attached || _hold && !_magOff) return;
            bool on = !(_st == St.Leave || _st == St.Dock && _back);
            if (!on) { MatrixD m = PinNow(); on = Vector3D.Dot(_con.GetPosition() + _n * _face - m.Translation, m.Forward) > 6; }
            if (_con.Enabled != on) _con.Enabled = on;
            _magOff = !on;
        }
        bool _magOff;

        // Out of the corridor again; every approach counts once.
        void GiveUp(string why)
        {
            if (_back) return;
            _back = true; _stT = _time; _tries++;
            _why = why;
        }

        // No port to fly to: stands still, beside the base as she moves.
        void Hold()
        {
            Drive((DockAge < 30 ? DockSpeed : Vector3D.Zero) - _v);
            Aim(_n, Vector3D.Zero);
        }

        // Velocity of a point that moves with the port of this manoeuvre.
        Vector3D PointV(MatrixD port, Vector3D p) { return _pv + _pw.Cross(p - port.Translation); }

        // On the axis of the port, outside the sphere around the base.
        double StandDist(MatrixD port)
        {
            // At least the ship itself and the way it needs to stop from CorridorSpeed.
            double least = _hull + CorridorSpeed * CorridorSpeed / (2 * LaneBrake);
            if (!_ballKnown) return least;
            Vector3D o = port.Translation - BallNow();
            double r = _ballR + Clearance + _hull + 7, b = Vector3D.Dot(o, port.Forward), s = b * b - o.LengthSquared() + r * r;
            return Math.Max(least, s > 0 ? -b + Math.Sqrt(s) : 0);
        }

        // m/s2 it brakes with: far away, and in front of the port. Parts of what the weakest side of the ship gives, so it holds however the ship is turned.
        double Plan { get { return 0.55 * _acc; } }
        double LaneBrake { get { return Math.Max(0.02, Math.Min(0.4, 0.25 * _acc)); } }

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
                Drive(f * Math.Min(want, 0.6 + _acc * (_time - _stT)) + side - u);
                return Vector3D.Dot(_p - port.Translation, f) > StandDist(port) - 1;
            }
            Aim(-f, up);
            // Gentle braking on the last 6 m: real speed runs about a second behind the wanted one, and it has to be centred by then.
            want = -Math.Min(CorridorSpeed, Math.Sqrt(TouchSpeed * TouchSpeed + 2 * Math.Min(0.15, 0.2 * _acc) * Math.Max(0, Math.Min(d, 6) - 1.5) + 2 * LaneBrake * Math.Max(0, d - 6)));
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
            if (_missT > 5 || _stallT > 15 || _time - _stT > 180) GiveUp("poprawiam podejscie nr " + (_tries + 2));
            return false;
        }

        // ---------- the fight ----------

        // AI Offensive finds the enemy and tells only an id; a ray of a camera tells where he is and how fast. With him in sight AI Flight goes off: while it
        // works the game takes no override of a thruster, and its circle is 24 points, before each of which it may brake. AI Offensive fires no fixed gun then.
        Vector3D _axis, _los, _q, _qv;         // the axis of the circle; how the line to the enemy turns, rad/s; the guess from AI Flight, its speed
        double _qT, _shotT = -1e9, _feelT, _wide, _foeD;     // when; last shot; next look ahead; m the aim may be off; m to the enemy
        int _miss;                             // rays in a row that did not hit him
        MyDetectedEntityInfo _ping;            // what the last ray of Ray() hit
        readonly Dictionary<long, double> _shot = new Dictionary<long, double>();      // railgun: its last shot

        // One ray, by the first camera that can: true when it hit something.
        bool Ray(Vector3D at)
        {
            if (_rayRun == _run) return false;
            for (int i = 0; i < _cams.Count; i++)
            {
                var c = _cams[i];
                if (!Ok(c) || !c.IsWorking || !c.EnableRaycast || !c.CanScan(at)) continue;
                _rayRun = _run; _ping = c.Raycast(at);
                See(_ping, ByRay); Clear(_ping);
                return !_ping.IsEmpty();
            }
            return false;
        }

        // What a ray hit: the enemy, and the line to him is free; anything else, or he is no enemy any more, and no shot until a ray gets through to him again.
        void Clear(MyDetectedEntityInfo e)
        {
            if (e.IsEmpty()) return;
            _clearT = e.EntityId == _lockId && e.Relationship == Enemy ? _time : -9;
            if (_clearT > 0) _eyeT = _seekT = _time;
        }

        // No enemy, or another one: the cameras get their time before AI Flight may fire the railguns.
        void Anew() { _seekT = _time; if (_free) { _free = false; Ai(true); } }

        // Ahead, in a slow spiral of up to 4 degrees: a ship the nose points at comes onto the scanner, enemy or not. Never in a fight: the rays are for the enemy.
        void Peek()
        {
            if (PeekM <= 0 || !_scanOn || _own || _rayRun == _run || _time < _peekT) return;
            _peekT = _time + 1;
            double a = _run * 2.4, w = _run % 37 / 37.0 * 0.07;
            Ray(_p + (_dir[5] + (_dir[0] * Math.Cos(a) + _dir[2] * Math.Sin(a)) * w) * PeekM);
        }
        double _peekT, _clearT, _eyeT, _seekT; // ...; when a ray reached the enemy, -9 = something is in between; when one did at all; since when no camera has the enemy of AI Offensive
        bool _free;                            // no camera gets him: AI Flight may fire the railguns
        IMyUserControllableGun _fired;         // ordered to fire, and not yet known whether it did

        // At an enemy. The middle of a ship may be empty: the misses go round outwards and begin again in the middle. Through the place and 50 m on.
        bool Ping(Vector3D at, double spread)
        {
            double far = _miss / 2 % 6 * spread / 6, a = _miss * 2.4;
            at += (_dir[0] * Math.Cos(a) + _dir[2] * Math.Sin(a)) * far;
            long was = _rayRun;
            bool hit = Ray(at + Vector3D.Normalize(at - _p) * 50) && _ping.Relationship == Enemy && (_ping.Type == BigGrid || _ping.Type == Boat);
            if (hit) { _miss = 0; _wide = MathHelper.Clamp(_ping.BoundingBox.Size.Min() * 0.3, 3, 15); } else if (_rayRun != was) _miss++;
            return hit;
        }

        void Battle()
        {
            var c = _lock;
            // A wreck is nobody's enemy. Out of sight or out of reach, or AI Offensive sees nobody with a weapon any more: back to AI Flight, which looks for the next one.
            if (c != null && (c.Rel != Enemy || _time - _eyeT > LostSec || Far(c) > RailRange * 1.3 || _time - _calmT > SearchSec + 2)) { _q = Where(c); _qT = _time; _lock = c = null; _lockId = 0; _miss = 0; }
            if (c == null)
            {
                if (!_foe) Anew();
                if (!_free && _time - _seekT > BlindSec) { _free = true; Ai(true); }
                if (_own)
                {
                    _own = false; _los = Vector3D.Zero;
                    Release(true); Ai(true);
                    if (Helm != null) Helm.DampenersOverride = true;
                }
                Seek();
                return;
            }
            Vector3D t = Where(c), q = _p - t, u;
            double R = Math.Max(1, q.Length());
            u = q / R; _foeD = R;
            if (!_own)
            {
                _own = true; _free = false;
                Ai(true);
                if (Helm != null) Helm.DampenersOverride = false;
                // Round him the way it flies already.
                _axis = u.Cross(_v - c.Vel);
                if (_axis.Length() < 5) _axis = _dir[2];
            }
            _axis = Perp(_axis, u);
            Vector3D way = _axis.Cross(u);
            // Something in the way: the circle turns by a right angle, over it or under it.
            if (_time >= _feelT)
            {
                _feelT = _time + 1;
                if (_v.Length() > 20 && Ray(_p + _v * FeelSec) && _ping.EntityId != c.Id) { _axis = u.Cross(_axis); way = _axis.Cross(u); _feelT = _time + 6; }
            }
            Ping(t, 24);

            // As fast as the thrust to the front holds the circle, counted in the world: the limit of the game is, too.
            double push = 0.75 * MaxPush * _force[5] / _mass, lean = MathHelper.Clamp((R - OrbitM) / 600, -0.8, 0.8), v = Math.Min(OrbitSpeed, Math.Sqrt(push * OrbitM));
            Vector3D d = way * Math.Sqrt(1 - lean * lean) - u * lean;
            double k = Vector3D.Dot(c.Vel, d), s = Math.Max(0, Math.Sqrt(Math.Max(0, k * k + v * v - c.Vel.LengthSquared())) - k);
            Vector3D want = c.Vel + d * s;
            if (_ballKnown) want = Round(want, 800, BallNow(), _ballR + Clearance + _hull, BallVel());
            Drive(want - _v - u * ((1 - lean * lean) * s * s / R * _tau));

            // The railgun whose turn it is: loaded, and longest without a shot.
            IMyUserControllableGun g = null;
            double old = 1e18;
            bool ready = false;
            for (int i = 0; i < _guns.Count; i++)
            {
                if (!_big[i] || !Ok(_guns[i]) || !_guns[i].IsWorking) continue;
                double at; _shot.TryGetValue(_guns[i].EntityId, out at);
                bool full = !Loads(_guns[i]);
                // One without a magazine may still have a round in it: after the others.
                at += !full ? 1e9 : _guns[i].GetInventory().ItemCount == 0 ? 5e8 : 0;
                if (at < old) { old = at; g = _guns[i]; ready = full; }
            }
            // A shot is followed by charging. None seen for 3.5 s on a gun that works: that was no shot, and the next gun need not wait.
            if (_fired != null)
            {
                bool over = _time - _shotT > 3.5;
                if (over && !Loads(_fired) && Ok(_fired) && _fired.IsWorking) _shotT = -1e9;
                if (over || Loads(_fired)) _fired = null;
            }
            if (g == null) { Aim(-u, _axis, true); return; }
            // The shell flies with the speed of the ship: only the difference counts.
            Vector3D r = t - g.GetPosition(), rv = c.Vel - _v, a = r + rv * (r.Length() / RailSpeed);
            a = r + rv * (a.Length() / RailSpeed);
            double far = a.Length();
            a /= far;
            _los = r.Cross(rv) / r.LengthSquared();
            // The sides of the ship to where it flies: a camera on a side looks ahead then.
            Aim(a, Vector3D.Dot(_axis, _dir[2]) < 0 ? -_axis : _axis, true);
            // The shell leaves 2 s after the order, and the aim is kept until then. Only when a ray has just got through to him.
            if (ready && _time - _shotT >= RailGap && far < RailRange - 50 && _time - _clearT < 1 && (a - _dir[5]).Length() * far < _wide)
            {
                g.ShootOnce();
                _shotT = _shot[g.EntityId] = _time; _fired = g;
            }
        }

        // A railgun that charges takes megawatts, a loaded one next to nothing.
        static bool Loads(IMyTerminalBlock b)
        {
            Sandbox.Game.EntityComponents.MyResourceSinkComponent s;
            if (b.Components == null || !b.Components.TryGet(out s)) return false;
            foreach (var t in s.AcceptedResources) if (t.SubtypeName == "Electricity") return s.CurrentInputByType(t) > 1;
            return false;
        }

        // AI Flight looks where a shell would have to go: ahead of the enemy by his speed less the ship's. Two such points tell his speed, and with it his place.
        // Out of reach of the guns the game does not lead: every other ray goes straight to the point.
        void Seek()
        {
            for (int i = 0; i < _moves.Count; i++)
            {
                if (!Ok(_moves[i]) || !_moves[i].LookAtPosition.HasValue) continue;
                Vector3D look = _moves[i].LookAtPosition.Value;
                double t = Vector3D.Distance(look, _p) / RailSpeed, dt = _time - _qT;
                Vector3D q = look + _v * t;
                // Its id says nothing: it is a block, and the next one of the same ship when that is gone. A jump of the place is another ship.
                if (_qT > 0 && (q - _q).Length() > 300) Anew();
                if (dt > 0.4) { _qv = dt < 2 ? (q - _q) / dt : Vector3D.Zero; if (_qv.Length() > 150) _qv = Vector3D.Zero; _q = q; _qT = _time; }
                // Until a camera has him the scanner shows where AI Flight looks.
                if (_foe) See(new MyDetectedEntityInfo(Guess, "AI", BigGrid, null, MatrixD.Identity, (Vector3)_qv, Enemy, new BoundingBoxD(q - _qv * t, q - _qv * t), 0), ByRay);
                if (Ping(_miss % 2 == 0 ? q - _qv * t : look, 120)) Choose();
                return;
            }
            // No AI Flight that tells it, or it is shot off: the nearest enemy ship on the scanner; one that no ray gets to lets the others have 2 s. Only then: that may be a wreck beside the one who shoots.
            NoGuess();
            Contact n = null;
            foreach (var k in _contacts)
                if (k.Rel == Enemy && (k.Type == BigGrid || k.Type == Boat) && k.TriedT <= _time && Far(k) < (n != null ? Far(n) : RailRange * 1.3)) n = k;
            if (!_foe || n == null) return;
            _miss = n.Miss;        // each goes through its own pattern of rays, from the middle outwards
            if (Ping(Where(n), 24)) Choose(); else { n.TriedT = _time + 2; n.Miss = _miss; }
        }

        // The one the last ray hit is the enemy to circle.
        void Choose() { NoGuess(); _lockId = _ping.EntityId; See(_ping, ByRay); if (_lock != null) _lock.Miss = 0; Clear(_ping); }

        const long Guess = -1;                 // the id of that contact
        void NoGuess() { _contacts.RemoveAll(x => x.Id == Guess); }

        // ---------- the port from memory ----------

        bool _blind, _seen;                    // docks by _dok, without the radio; a camera has seen that the port is there and free
        double _silT;                          // s beside a base that says nothing
        bool Deaf { get { return !_ants.Exists(a => Ok(a) && a.IsWorking); } }

        // Home with nobody to ask: to the axis of the port in Custom Data, nose to it, a look with a camera, then round and in as with the radio.
        void ByMemory()
        {
            Vector3D f = _dok.Forward, q = _dok.Translation + f * StandDist(_dok);
            double far = Vector3D.Distance(_p, q);
            GoTo(q, Vector3D.Zero);
            _nearPort = false;
            if (far < 150) _tail = true;
            if (_seen) Aim(-f, Vector3D.Zero); else Aim(_tail ? -f : (q - _p) / far, Vector3D.Zero, true);
            if (!Ok(_con)) { _why = "connector uszkodzony, zabierz mnie"; return; }
            if (_tries >= MaxTries) { _why = "nie moge zadokowac, zabierz mnie"; return; }
            if (!_why.StartsWith("czekam")) _why = "wracam do portu z pamieci";
            if (far > 1.5 || _v.Length() > 0.3 || Vector3D.Dot(_seen ? _n : _dir[5], -f) < 0.998) return;
            if (!_seen)
            {
                // No camera: the port is taken to be as it was.
                if (!_cams.Exists(c => Ok(c) && c.IsWorking)) { _seen = true; return; }
                if (_time < _feelT) return;
                _feelT = _time + 2;
                bool hit = Ray(_dok.Translation - f * 3);
                if (_rayRun != _run) return;
                double gap = hit && _ping.HitPosition.HasValue ? Vector3D.Dot(_ping.HitPosition.Value - _dok.Translation, f) : -9;
                _seen = Math.Abs(gap) < 2;
                _why = _seen ? "" : gap > 0 ? "czekam: port zajety" : "czekam: portu nie ma na miejscu";
                return;
            }
            _pin = -1; _pm = _dok; _pv = _pw = Vector3D.Zero; _pT = _time; _pGo = _pWorks = true; _pBar = new Vector3D(0, -1, 0);
            _upLocal = Vector3D.Up;
            Enter(St.Dock);
            _blind = true;
        }

        // On the scanner: a blue diamond where the port is, on the rim when it is farther than the picture reaches, with the way to it in m.
        void DrawDock(MySpriteDrawFrame f, Vector2 mid, float rx, MatrixD to)
        {
            if (!_dokOk || Attached) return;
            Vector3D v = Vector3D.TransformNormal(_dok.Translation - _p, to);
            v.Z = -v.Z;
            Vector2 foot, tip;
            Project(v, _scanRange, mid, rx, ScannerMirror, out foot, out tip);
            float a = rx * 0.07f;
            Box(f, Square, (foot + tip) / 2, a / 5, Math.Abs(foot.Y - tip.Y), CBlue);
            Box(f, Square, tip, a, a, CBlue, 0.785);
            Word(f, "DOK " + Num(v.Length()) + " m", tip.X, tip.Y + a * 0.8f, a, TextAlignment.CENTER, CBlue);
        }

        // ---------- flying ----------

        // To a point that moves with velocity pv, round the base.
        void GoTo(Vector3D q, Vector3D pv)
        {
            Vector3D e = q - _p;
            double d = e.Length(), a = Plan, lag = 1.5;
            double sp = Math.Min(Cruise, Math.Sqrt(a * a * lag * lag + 2 * a * d) - a * lag);
            Vector3D want = d > 0.01 ? e / d * sp : Vector3D.Zero;
            // Round the base also when she is silent: by the last she said.
            Vector3D go = want + pv;
            Drive((DockHasPort ? Round(go, d, DockBall, DockBallR + Clearance + _hull, DockSpeed) : _ballKnown ? Round(go, d, BallNow(), _ballR + Clearance + _hull, BallVel()) : go) - _v);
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
            double slow = dist < 3 * R ? Math.Min(s, Math.Max(3, Math.Sqrt(Plan * R))) : s;
            return bv + (m * sin - qn * cos) * slow;
        }

        // Thrust that works off the velocity error dv.
        void Drive(Vector3D dv)
        {
            _wish = dv + _v;
            Vector3D a = dv / _tau;
            // The game holds a ship that stands still against a weak push: a short stronger one gets it going.
            double wish = _wish.Length();
            if (_v.Length() < 0.01 && wish > 0.01 && _time >= _kickT) _kickT = _time + 0.15;
            if (_time < _kickT && a.Length() < Kick && wish > 0.01) a = Vector3D.Normalize(_wish) * Kick;
            for (int k = 0; k < 6; k++)
            {
                double need = Vector3D.Dot(a, _dir[k]) * _mass;
                _push[k] = need > 0 && _force[k] > 0 ? Math.Min(MaxPush, need / _force[k]) : 0;
            }
            if (_set.Count != _thr.Count) Thrusters();       // looked up anew in this run
            // No thruster is left without an override: the game gives those to the keys of whoever is seated and to the dampeners,
            // with full thrust against the script. (ControlThrusters of the cockpit is no way: switched off it stops the overrides as well.)
            for (int i = 0; i < _thr.Count; i++)
            {
                float o = (float)_push[_side6[i]], was = _set[i];
                if (o < 0.002f) o = Grip;
                // Every change goes over the network: skip the tiny ones, but none from zero.
                if (Math.Abs(was - o) <= 0.004f && was > 0 || !Ok(_thr[i])) continue;
                _thr[i].ThrustOverridePercentage = o; _set[i] = o;
            }
        }

        // Turns the connector to dir and, when given, the top of the drone to up.
        // nose: not the connector but the front of the Remote Control. _los: the turn that dir itself makes, or a target flying by would always be a step ahead.
        void Aim(Vector3D dir, Vector3D up, bool nose = false)
        {
            Vector3D n = nose ? _dir[5] : _n, top = nose ? _dir[2] : _g;
            Vector3D x = n.Cross(dir); double s = x.Length(), c = Vector3D.Dot(n, dir), ang = Math.Atan2(s, c);
            Vector3D w = s > 1e-6 ? x / s * Rate(ang) : c < 0 ? top * Rate(Math.PI) : Vector3D.Zero;
            if (up != Vector3D.Zero && ang < 0.8)
            {
                Vector3D p = Perp(up, n);
                w += n * Rate(Math.Atan2(Vector3D.Dot(top.Cross(p), n), Vector3D.Dot(top, p)));
            }
            w += _los;
            // Never quite zero. The game puts a slow ship to sleep unless a gyro override turns it, and thrusters do not move a sleeping one.
            // To and fro, less than 0.1 degree.
            if (w.Length() < 0.001) w = _n * ((long)_time % 2 == 0 ? 0.001 : -0.001);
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

        string Now { get { return Names[(int)_st]; } }

        void Tell()
        {
            _sb.Clear();
            _sb.Append(_hold ? "PILOT: " : "DRON: ").Append(Now).Append('\n');
            if (_st == St.Home && _homeWhy.Length > 0) _sb.Append("Powod: ").Append(_homeWhy).Append('\n');
            if (_why.Length > 0) _sb.Append(_why).Append('\n');
            _sb.Append("Bateria ").Append((_charge * 100).ToString("0")).Append("%  Amunicja ").Append(_ammo).Append(", w tym dziala ").Append(_shots).Append('\n');
            _sb.Append("Wodor ").Append(Pct(_h2)).Append("  Uran ").Append(Num(_uran)).Append(" kg\n");
            string got = Got();
            if (got.Length > 0) _sb.Append("Zapas: ").Append(got).Append('\n');
            _sb.Append("Wrog: ").Append(_foe ? "TAK" : "nie").Append('\n');
            _sb.Append(DockRadioText()).Append('\n');
            if (_dokOk && !Attached) _sb.Append("Dok w pamieci: ").Append(Num(Vector3D.Distance(_p, _dok.Translation))).Append(" m\n");
            if (_st == St.Fight && OwnOrbit) _sb.Append(_own ? "Orbita PB: " + Num(_v.Length()) + " m/s, cel " + Num(_foeD) + " m, strzal za " + Num(Math.Max(0, RailGap - _time + _shotT)) + " s" : "Leci AI Flight, kamera szuka celu").Append('\n');
            if (_st == St.Dock && _dbg.Length > 0) _sb.Append(_dbg).Append('\n');
            string miss = (_rc == null ? "Remote Control, " : "") + (_con == null ? "connector, " : "") + (_offs.Count == 0 ? "AI Offensive, " : "") + (_moves.Count == 0 ? "AI Flight, " : "")
                + (_guns.Count == 0 ? "dziala, " : "") + (_ants.Count == 0 ? "antena, " : "");
            if (_aiBad) _sb.Append("Wlacz recznie AI Behavior w blokach AI\n");
            if (miss.Length > 0) _sb.Append("Brak: ").Append(miss.TrimEnd(',', ' ')).Append('\n');
            if (_hurt > 0) _sb.Append("Uszkodzone (").Append(_hurt).Append("): ").Append(_hurtTxt).Append(_hurt > 4 ? ", ..." : "").Append('\n');
            string fix = FixText();
            if (fix.Length > 0) _sb.Append(fix).Append('\n');
            string t = _sb.ToString();
            if (t == _panel) return;
            _panel = t;
            if (_scr != null) _scr.WriteText(t);
        }

        // ---------- the icon screens of the cockpit ----------

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45), CBlue = new Color(70, 190, 255),
            CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125), CDark = new Color(35, 40, 45);
        const string Item = "MyObjectBuilder_", Hydro = "IconHydrogen";
        readonly int[] _hudNo = { ScrFlight, ScrEnergy, ScrGas };
        readonly List<KeyValuePair<int, IMyTextSurface>> _huds = new List<KeyValuePair<int, IMyTextSurface>>();     // those that are there: place in _hudNo, screen
        int _hudAt;                            // screens drawn so far: whose turn it is
        double _hudT = -1e9;                   // when the last one was drawn
        int _hudLeft;                          // screens that still show more than DRON
        // The one being drawn, its visible part, and the height of a title.
        IMyTextSurface _s;
        MySpriteDrawFrame _f;
        float _sx, _sy, _sw, _sh, _top;

        // One screen, the next in turn, two a second while somebody is seated: more would leave the rays of the cameras no run.
        // When he has got up, each once more with nothing but DRON; with nobody seated there is nothing to draw. false: none is due.
        bool Screen()
        {
            int n = _huds.Count;
            if (n == 0 || !Ok(_cab)) _hudLeft = 0; else if (_sits) _hudLeft = n;
            // The last question: not in the run in which the command skaner has drawn (Frame).
            if (_hudLeft == 0 || _time - _hudT < 0.49 || _drawT > _time + 0.48) return false;
            if (!_sits) _hudLeft--;
            _hudT = _time;
            Hud(_hudAt++ % n);
            return true;
        }

        void Hud(int i)
        {
            _s = _huds[i].Value;
            Prepare(_s);
            Vector2 at = (_s.TextureSize - _s.SurfaceSize) / 2, size = _s.SurfaceSize;
            _sx = at.X; _sy = at.Y; _sw = size.X; _sh = size.Y; _top = _sh * 0.18f;
            _f = _s.DrawFrame();
            if (_hudAt / _huds.Count % 2 == 1) _f.Add(new MySprite());      // see ScanDraw
            if (!_sits) Title("DRON", CGray);
            else if (_huds[i].Key == 0) HudFlight(); else if (_huds[i].Key == 1) HudEnergy(); else HudGas();
            _f.Dispose();
        }

        void HudFlight()
        {
            var foe = Nearest();
            if (foe != null && _time - foe.SeenT > ContactKeep) foe = null;       // an old place on the scanner is no alarm
            Title((_hold ? "PILOT: " : "AUTO: ") + Now, foe != null ? CRed : CGreen);
            Line(0, "", "predkosc", CWhite, _v.Length().ToString("0.0") + " m/s");
            // The dampeners brake each way by itself, with the thrusters against it (_dir: pairs of opposites).
            double way = 0;
            for (int k = 0; k < 6; k++)
            {
                double v = Vector3D.Dot(_v, _dir[k]);
                if (v > 0.1) way += Math.Pow(_force[k ^ 1] > 0 ? v * v * _mass / 2 / _force[k ^ 1] : 1e9, 2);
            }
            way = Math.Sqrt(way);
            Line(1, "", "hamowanie", way < 1e9 ? CGreen : CRed, way < 1e9 ? Num(way) + " m" : "NIEMOZLIWE");
            Line(2, "", "wrog", foe != null ? CRed : CGray, (foe != null ? Num(Far(foe)) + " m" : "brak") + ", kontakty " + _contacts.Count);
            Line(3, Item + "AmmoMagazine/LargeRailgunAmmo", "dziala", Level(_shots, LowShots), _shots.ToString());
        }

        void HudEnergy()
        {
            Title("ENERGIA", CBlue);
            Line(0, "IconEnergy", "", Level(_charge, HomeCharge), Pct(_charge), _charge);
            Line(1, Item + "Component/Reactor", "reaktory", _reacOn ? CGreen : CGray, _reacOn ? "wl" : _reacUp ? "czeka" : _reacs.Count > 0 ? "wyl" : "-");
            Line(2, Item + "Ingot/Uranium", "uran", Level(_uran, LowUran), Num(_uran) + " kg");
            Line(3, Hydro, "wodor", Level(_h2, LowGas), Pct(_h2));
        }

        void HudGas()
        {
            Title(Attached ? "ZADOKOWANY" : DockHasPort ? "PORT: " + Num(Vector3D.Distance(_p, _dpMsg.Item1.Translation)) + " m" : _dokOk ? "DOK: " + Num(Vector3D.Distance(_p, _dok.Translation)) + " m" : "PORT: -", CBlue);
            Tile(0, Hydro, Level(_h2, LowGas), Pct(_h2), _h2);
            Tile(1, "IconOxygen", Level(_o2, LowGas), Pct(_o2), _o2);
            Tile(2, Item + "Ore/Ice", _ice >= IceMin ? CWhite : CYellow, Num(_ice) + " kg");
            Tile(3, "Danger", _hurt == 0 ? CGreen : Lame ? CRed : CYellow, _hurt.ToString());
            Tile(4, Item + "PhysicalGunObject/WelderItem", _nhWho != 0 ? CBlue : _nhWant ? CYellow : CGray, _nhWho != 0 ? _time - _fxWorkT < 10 ? "spawa" : "leci" : _nhWant ? "wzywa" : "-");
        }

        void Title(string t, Color c)
        {
            Pic(Square, _sx + _sw / 2, _sy + _top / 2, _sw * 0.98f, _top * 0.9f, c);
            Txt(t, _sx + _sw / 2, _sy + _top / 2, _sw * 0.92f, _top * 0.8f, Color.Black);
        }

        // Row 0..3 under the title: icon, label, value; with a ratio a bar in the middle.
        void Line(int row, string icon, string label, Color c, string text, double ratio = -1)
        {
            float h = (_sh - _top) / 4, y = _sy + _top + h * (row + 0.5f), pad = _sw * 0.03f, x = _sx + pad, end = _sx + _sw - pad, ic = h * 0.75f;
            if (icon != "") { Pic(icon, x + ic / 2, y, ic, ic, CWhite); x += ic + pad; }
            if (label != "") x += Txt(label, x, y, _sw * 0.33f, h * 0.5f, CGray, TextAlignment.LEFT) + pad;
            float w = ratio < 0 ? end - x : _sw * 0.3f, bar = end - w - pad - x, on = bar * (float)ratio;
            Txt(text, end, y, w, h * 0.68f, c, TextAlignment.RIGHT);
            if (ratio < 0) return;
            Pic(Square, x + bar / 2, y, bar, h * 0.42f, CDark);
            Pic(Square, x + on / 2, y, on, h * 0.42f, c);
        }

        // Tile 0..5 under the title, 3 in a row: icon over value; a ratio fills it like a tank.
        void Tile(int n, string icon, Color c, string text, double ratio = 0)
        {
            float w = _sw / 3, h = (_sh - _top) / 2, x = _sx + w * (n % 3 + 0.5f), y = _sy + _top + h * (n / 3), full = h * 0.95f, on = full * (float)Math.Max(0, ratio), ic = Math.Min(h * 0.5f, w * 0.6f);
            Pic(Square, x, y + h / 2, w * 0.95f, full, CDark);
            Pic(Square, x, y + (h + full - on) / 2, w * 0.95f, on, new Color(c.R / 3, c.G / 3, c.B / 3));
            Pic(icon, x, y + h * 0.32f, ic, ic, CWhite);
            Txt(text, x, y + h * 0.76f, w * 0.9f, h * 0.38f, c);
        }

        void Pic(string sprite, float x, float y, float w, float h, Color c) { Box(_f, sprite, new Vector2(x, y), w, h, c); }

        // Fitted into w x h, its middle at the height y; returns its width.
        float Txt(string t, float x, float y, float w, float h, Color c, TextAlignment a = TextAlignment.CENTER)
        {
            Vector2 one = _s.MeasureStringInPixels(_sb.Clear().Append(t), "White", 1);
            float k = Math.Min(w / Math.Max(1, one.X), h / Math.Max(1, one.Y));
            _f.Add(new MySprite(SpriteType.TEXT, t, new Vector2(x, y - one.Y * k / 2), null, c, "White", a, k));
            return one.X * k;
        }

        // Red below low, yellow below twice as much; below 0: there is no such thing aboard.
        static Color Level(double x, double low) { return x < 0 ? CGray : x < low ? CRed : x < low * 2 ? CYellow : CGreen; }
        static string Num(double x) { return x.ToString("0"); }
        static string Pct(double x) { return x < 0 ? "-" : Num(x * 100) + "%"; }

        //Copy to here
    }
}
