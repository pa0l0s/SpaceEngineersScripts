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
        // Assault Drone: a small defence drone that lives in a port of PaoloStartShip (blueprint IonAssalutDrone_1).
        // In the port its AI Offensive block watches for enemies. When one shows up the drone leaves, the AI blocks fight
        // from a distance with the assault cannon, and this script brings it home and docks it by radio.
        // When it cannot come back (no power, no gyro, no thrust one way) it blows its warhead, never beside the base.
        // Commands: atak, wroc, stop, auto. See README.md.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool AutoLaunch = true;      // leaves the port by itself when its AI Offensive block sees an enemy
        const double LaunchSec = 3;                  // s the enemy has to be seen before it leaves
        const double ConsentSec = 10;                // s it waits for the consent of the base before it leaves without it
        const double CalmSec = 45;                   // s without an enemy until it goes home
        const double PatrolM = 5000;                 // m from the base: the circle it flies after the command patrol, until the battery is at HomeCharge
        const int PatrolPoints = 12;                 // points on that circle; it flies straight from one to the next
        const double PatrolSec = 180;                // the same after the command atak, when no enemy was seen yet
        const float FightMin = 1200, FightMax = 1350; // m, the range the AI keeps to the enemy. The API does not give the range of the cannon
        const double LeashM = 1800;                  // m from the base at most; the radio of the port reaches 2000 m
        const double HitSec = 60;                    // s after the drone was damaged in which it leaves the port for an enemy without a full battery
        const double ReadyCharge = 0.60;             // battery level needed to leave the port
        const double HomeCharge = 0.30;              // battery level that sends it home
        const double DoomCharge = 0.05;              // battery level at which it cannot come back any more
        static readonly bool SelfDestruct = true;    // blows the warhead when it cannot come back
        const double SafeM = 200;                    // m from the hull of the base: nearer the warhead never goes off. Nor when the drone
                                                     // has never heard the base; the longer she is silent, the farther it has to be
        const float BoomSec = 5;                     // s of countdown, shown on the HUD of whoever looks at the drone
        static readonly double DeadManSec = 0;       // s, 0 = off. Otherwise the warhead counts down all the time in flight and the script
                                                     // winds it back: it goes off when the programmable block is destroyed or switched off.
                                                     // Armed only so far from the base that she cannot get close in that time: SafeM + 2 x MaxSpeed x DeadManSec
        const double MaxSpeed = 100;                 // m/s, the speed limit of the server. The API does not give it
        static readonly bool RadarNeedsMove = false; // true when the AI Offensive block finds nothing in the port with the AI Flight block off
        static readonly bool NameBlocks = true;      // puts a short name of the drone in front of the name of every block
        const string NamePrefix = "";                // that short name; "" = capitals and digits of the name of the grid
        static readonly float BeaconRange = 0;       // m, 0 = beacon off
        const double Cruise = 100;                   // m/s on the way home, relative to the base; it slows by itself for the braking distance
        static readonly bool Resume = true;          // home for ammunition only: with full guns it flies back to where it last saw the enemy,
                                                     // waits there CalmSec and comes home when nobody shows up
        static readonly bool CallOthers = true;      // in a fight it tells the other drones by radio where it sees the enemy, and comes when one of them calls:
                                                     // flies there, fights what it finds, comes home after CalmSec without an enemy
        const string CallChannel = "PaoloDrone.foe"; // the same on all the drones that help each other
        const double CallSec = 5;                    // s at least between two calls
        static readonly bool LoudCall = false;       // true: far from the base it calls at a long range for 2 s. In the game a call seems to arrive only
                                                     // when both antennas reach each other, so it gives the drone away for nothing: off.
                                                     // Instead the drone tells of the enemy when it comes home, in reach of the base.
        const double CallRange = 5000;               // m: without LoudCall a call goes this far for 2 s, for the drones on patrol. 0 = at the range it has
        const int CallTimes = 3;                     // so often each enemy is told, CallSec apart: one call may get lost
        const double CallAgainM = 1000;              // m: the same enemy is told again only when the drone is that far from where it told last
        const double CallM = 10000;                  // m: a call from farther away than that is not answered
        const double CallReach = 500;                // m added to the distance to the base when it makes its antenna reach her
        const double KeepM = 20;                     // m it keeps from other small ships on the way home and while it waits before a port. Needs a
                                                     // sensor on the drone; without one nothing is kept. Not in the lane of a port
        const double KeepPush = 5;                   // m/s at most that it moves aside
        static readonly double NeutralSec = 300;     // s after the drone was damaged in which its AI block may attack neutral ships too: some
                                                     // neutral NPC drones shoot. The game does not say who did the damage, so any neutral in reach
                                                     // may be attacked in that time, also after a collision. 0 = the script leaves the setting alone
        static readonly bool Discreet = true;        // the script sets the range of the antenna: short in a fight and on the way home, as far as the base
                                                     // on patrol, and for a second as far as the base when it calls the others. false = the range stays as you set it
        const double HomeForget = 30;                // s without an answer, standing still or in a port, after which any base of the channel may be its base (it was moved)
        const double SeekWait = 120;                 // s of silence at the place where the base should be before it starts to look for her
        static readonly double[] SeekRanges = { 2000, 10000, 20000, 30000, 50000, 100000 };     // m: then it asks at these ranges one after
        const double SeekSec = 30;                   // the other, each for 3 s, SeekSec apart (the antenna gives what it can)
        static readonly bool LostBoom = true;        // no answer at the last range either: the warhead, as for a drone that cannot come home.
                                                     // Away from where the base last was first. A base whose script is off for that long loses her drones
        const double QuietRange = 500;               // m, the short range. Not less than the port needs: the drone asks the base from about 200 m off her hull
        const double TurnM = 300;                    // m from the place before the port: farther it flies nose first, nearer it turns the connector to the port
        const double CorridorSpeed = 4;              // m/s in front of the port
        const double TouchSpeed = 0.3;               // m/s at contact
        const double StandOff = 30;                  // m in front of the port, at least; always outside the sphere around the base
        const double Clearance = 10;                 // m kept from the sphere around the base
        const double PastFace = 1.5;                 // m behind the face of the port it goes on, slowly, looking for the magnet of the port; contact stops it earlier
        const string BaseKey = "Baza";               // the line of Custom Data where the drone keeps the place of the base: Baza=x;y;z;radius. Written
                                                     // whenever the base answers from a new place; you may write it yourself (metres, the centre of the base)
        const string ReportChannel = "PaoloDrone.lost";      // before the warhead goes off it tells the base: name, place, why
        const double ReportRange = 50000;            // m, for 3 s (the antenna gives what it can)
        static readonly bool StatusLights = true;    // interior lights show the state: red blinking = fight, orange blinking = broken or doomed,
                                                     // yellow blinking = warning (charging, no ammunition, waits), blue = patrol, green = fine
                                                     // (blinking slowly in flight). false = the script leaves the lights alone. "Ignore" in the name: not that light
        static readonly bool OrderAmmo = true;       // in the port: takes ammunition from the base, and when she has none it orders it in her assembler
        const string AmmoBlueprints = "MediumCalibreAmmo=Position0110_MediumCalibreAmmo";   // item=blueprint, more of them after commas. The API
                                                     // does not say which blueprint makes an item; without an entry the name of the item is tried
        const double AmmoSec = 10;                   // s between two looks for ammunition in the port
        const int MaxTries = 5;                      // failed approaches before it gives up and waits beside the base
        const double MaxPush = 0.9;                  // share of the thrust it uses
        const double AttitudeSign = -1;              // SE gyro override polarity; 1 if the drone turns away
        // ----------------------

        enum St { Idle, Docked, Leave, Fight, Home, Dock, Doomed, Back, Patrol }
        static readonly string[] Names = { "STOI", "W PORCIE", "ODLATUJE", "WALCZY", "WRACA", "DOKUJE", "AUTODESTRUKCJA", "WRACA DO WALKI", "PATROL" };
        const double Kick = 0.3;               // m/s2, enough to get a standing drone moving
        const double Tau = 0.8, LaneTau = 0.4; // s, how fast a velocity error is worked off; the same close to the port
        const string Calm = "spokoj", Order = "rozkaz";

        St _st = St.Idle;
        double _t, _dt, _stT, _slowT = -9, _thrT, _flyT, _tau = Tau, _kickT;
        string _why = "", _homeWhy = "", _panel = "", _hurtTxt = "", _dbg = "";
        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>(), _own = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        readonly List<IMyInteriorLight> _lights = new List<IMyInteriorLight>();
        static readonly Color[] Moods = { new Color(50, 220, 90), new Color(60, 160, 255), new Color(255, 200, 30), new Color(255, 110, 0), new Color(255, 30, 20) };
        readonly List<IMyWarhead> _heads = new List<IMyWarhead>();
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<IMyOffensiveCombatBlock> _offs = new List<IMyOffensiveCombatBlock>();
        readonly List<IMySensorBlock> _sens = new List<IMySensorBlock>();
        readonly List<MyDetectedEntityInfo> _seen = new List<MyDetectedEntityInfo>();
        int _near;         // small ships it keeps away from now
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<long> _ids = new List<long>();
        readonly List<MyItemType> _types = new List<MyItemType>();
        readonly List<HashSet<string>> _shells = new List<HashSet<string>>();   // of each gun: the ammunition it takes; empty = the game did not say
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly List<MyItemType> _shell = new List<MyItemType>();          // of each gun: the first kind it takes
        readonly List<IMyTerminalBlock> _stores = new List<IMyTerminalBlock>();
        readonly List<IMyAssembler> _asm = new List<IMyAssembler>();
        readonly List<MyProductionItem> _queue = new List<MyProductionItem>();
        readonly List<MyItemType> _needT = new List<MyItemType>();          // ammunition still missing, of each gun: the kind, how many, the gun
        readonly List<int> _needN = new List<int>();
        readonly List<IMyInventory> _needTo = new List<IMyInventory>();
        readonly List<int> _pool = new List<int>();                         // of each assembler: what its queue has of the kind, -1 = cannot make it
        readonly List<MyDefinitionId> _bps = new List<MyDefinitionId>();
        double _ammoT;
        string _ammoTxt = "";
        readonly List<int> _side6 = new List<int>();       // of each thruster: which way it pushes
        readonly List<float> _set = new List<float>();     // of each thruster: the override it has
        readonly Vector3D[] _dir = new Vector3D[6];
        readonly double[] _force = new double[6], _push = new double[6];
        readonly StringBuilder _sb = new StringBuilder();
        IMyRemoteControl _rc;
        IMyShipConnector _con;
        IMyTextSurface _scr;
        Vector3D _p, _v, _n, _g, _wish, _ball, _ballV, _upLocal = Vector3D.Up, _seatUp = Vector3D.Up;
        double _mass = 1000, _massT, _acc, _charge, _ballR, _face = 0.25, _foeT = -1, _calmT, _cantT = -1, _wantT, _magT = -1, _missT, _stallT, _ballT, _offT, _bestD = 1e9;
        float _gx = float.NaN, _gy, _gz;
        int _gyroOk, _thrOk, _thrAtStart, _gyroAtStart, _hurt, _ammo, _tries;
        long _seatPort;
        bool _weak, _foe, _wantOut, _manual, _hold, _ballKnown, _back, _lined, _was, _nearPort;
        IMyBroadcastListener _callL;
        double _callT;
        double _seekT, _lostT = -1;
        int _seekN;
        bool _lost;        // doomed because no base answers, not because it cannot fly
        readonly List<Vector3I> _cells = new List<Vector3I>();     // the blocks of the drone's grid, for the damage
        double _hitT = -1e9;       // when the drone was last damaged
        bool _rush;        // leaves the port under fire: with the battery it has
        double _blindT;    // until then what the AI block says it has found is not believed: its setting has just changed
        double _neutT;     // until then neutral ships are targets
        float _hp = -1;    // what the blocks of the drone had left a second ago
        string _callTxt = "";
        readonly HashSet<long> _foeIds = new HashSet<long>();      // the enemies its AI blocks have found, 0 = they do not say which
        readonly Dictionary<long, Vector3D> _told = new Dictionary<long, Vector3D>();      // the enemies the others were called to in this fight, and from where
        readonly Dictionary<long, Vector3D> _pend = new Dictionary<long, Vector3D>();      // seen and not told yet: where
        readonly Queue<long> _order = new Queue<long>();   // and in which order
        readonly Dictionary<long, int> _reps = new Dictionary<long, int>();        // how often each was told already
        int _heard;        // calls of other drones that came in since Recompile
        string _heardTxt = "";     // what became of the last one
        int _sent;         // calls sent in this fight
        int _relayN;       // how often it told the base of the fight on this way home
        double _loudT, _loudR;     // until then the antenna reaches that far: a call is going out
        bool _patrol;      // leaves the port to patrol
        Vector3D _pa, _pb; // the plane of the patrol circle
        int _wp;
        bool _quiet;       // the player has just called it back: the calls that wait are thrown away
        long _callFrom;    // the drone whose call it follows
        Vector3D _spotRef; // the place its way to _spot is measured against
        bool _alarm;       // it flies to _spot because another drone called: not only with full guns
        Vector3D _spot;    // where it last saw an enemy while fighting
        bool _spotOk, _resume;     // such a place is known; home only for ammunition, back there after
        int _leash;        // in a fight: 0 = not decided yet, 1 = begun beyond the leash, 2 = the leash holds

        public Program()
        {
            Scan();
            St saved = Load();
            ReadBase();
            Setup();
            Cells();
            Neutrals();        // before the AI may come on: with the time it had left
            DockRadioStart(_con, false);       // the antenna is the business of Antenna()
            if (CallOthers) _callL = IGC.RegisterBroadcastListener(CallChannel);
            Measure();
            // Pasted from a blueprint or let go by hand it does not fly off by itself.
            Enter(Attached ? St.Docked : saved == St.Fight ? St.Fight : saved == St.Idle || saved == St.Docked ? St.Idle : St.Home);
            if (_st == St.Home) _homeWhy = Order;
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // The state, what the radio of the port knows, the port it has stood in and how it was turned there.
        // The id at the end: a drone pasted from a blueprint is another one.
        public void Save()
        {
            // The antennas it has made reach farther, and what the player had set.
            string ant = "";       // a field of the version that kept the ranges of the antennas
            Storage = (int)_st + "|" + DockRadioSave() + "|" + _seatPort + "|" + Math.Round(_seatUp.X * 1e4) + "|" + Math.Round(_seatUp.Y * 1e4) + "|" + Math.Round(_seatUp.Z * 1e4)
                + "|" + (_hold ? 1 : 0) + "|" + (_resume ? 1 : 0) + "|" + (_spotOk ? 1 : 0) + "|" + Math.Round(_spot.X) + "|" + Math.Round(_spot.Y) + "|" + Math.Round(_spot.Z)
                + "|" + (_alarm ? 1 : 0) + "|" + _callFrom + "|" + ant
                + "|" + (_ballKnown ? Math.Round(BallNow().X) + "|" + Math.Round(BallNow().Y) + "|" + Math.Round(BallNow().Z) + "|" + Math.Round(_ballR) : "|||") + "|" + Math.Round(Math.Max(0, _neutT - _t)) + "@" + Me.EntityId;
        }

        Vector3D _noted;       // the place of the base as it stands in Custom Data
        bool _notedOk;
        double _noteT;
        int _reportN;
        double _reportT;

        // Custom Data knows the base: newer than Storage, which the game writes only when it saves.
        void ReadBase()
        {
            foreach (var line in Me.CustomData.Split('\n'))
            {
                var t = line.Trim();
                if (!t.StartsWith(BaseKey + "=")) continue;
                var f = t.Substring(BaseKey.Length + 1).Split(';');
                double x, y, z, r = 0;
                // A line that cannot be read: the next one may. Numbers with a point, whatever the language of the server.
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var any = System.Globalization.NumberStyles.Float;
                if (f.Length < 3 || !double.TryParse(f[0], any, inv, out x) || !double.TryParse(f[1], any, inv, out y) || !double.TryParse(f[2], any, inv, out z)) continue;
                if (f.Length > 3) double.TryParse(f[3], any, inv, out r);
                _noted = new Vector3D(x, y, z); _notedOk = true;
                _ball = _noted; _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
                if (r > 0) _ballR = r; else if (_ballR <= 0) _ballR = 100;
                return;
            }
        }

        // The base answered: her place into Custom Data, when it is new by 200 m and not more often than every 30 s.
        void NoteBase()
        {
            if (_t < _noteT || _notedOk && Vector3D.DistanceSquared(_ball, _noted) < 200 * 200) return;
            _noteT = _t + 30; _noted = _ball; _notedOk = true;
            string mine = BaseKey + "=" + Math.Round(_ball.X).ToString("0") + ";" + Math.Round(_ball.Y).ToString("0") + ";" + Math.Round(_ball.Z).ToString("0") + ";" + Math.Round(_ballR).ToString("0");
            var lines = new List<string>(Me.CustomData.Split('\n'));
            bool put = false;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].Trim().StartsWith(BaseKey + "=")) { lines[i] = mine; put = true; break; }
            if (!put) { if (lines.Count == 1 && lines[0].Trim().Length == 0) lines[0] = mine; else lines.Add(mine); }
            Me.CustomData = string.Join("\n", lines);
        }

        // Before the warhead: name, place and reason to whoever listens, twice, far.
        void Report(string why)
        {
            if (_reportN >= 2 || _t < _reportT) return;
            _reportN++; _reportT = _t + 2;
            _loudR = ReportRange; _loudT = _t + 3;
            Antenna();
            IGC.SendBroadcastMessage(ReportChannel, new MyTuple<string, Vector3D, string>(Me.CubeGrid.CustomName, _p, why));
        }

        St Load()
        {
            var s = (Storage ?? "").Split('@');
            long id; int st; double x, y, z;
            if (s.Length != 2 || !long.TryParse(s[1], out id) || id != Me.EntityId) return St.Idle;
            var f = s[0].Split('|');
            // 7 fields: written by the version without a place to fly back to. 12: without the calls of the other drones. 15: without the place of the base.
            if (f.Length != 7 && f.Length != 12 && f.Length != 15 && f.Length != 19 && f.Length != 20 || !int.TryParse(f[0], out st) || st < 0 || st > (int)St.Patrol) return St.Idle;
            DockRadioLoad(f[1]);
            if (long.TryParse(f[2], out _seatPort) && double.TryParse(f[3], out x) && double.TryParse(f[4], out y) && double.TryParse(f[5], out z) && x * x + y * y + z * z > 1)
                _seatUp = Vector3D.Normalize(new Vector3D(x, y, z));
            else _seatPort = 0;
            _hold = f[6] == "1";
            bool alarm = f.Length >= 15 && f[12] == "1";
            if (f.Length >= 12 && f[8] == "1" && double.TryParse(f[9], out x) && double.TryParse(f[10], out y) && double.TryParse(f[11], out z))
            {
                // Loaded on its way back to the fight it comes home first: it does not know yet where the base is to fly round her.
                _spot = _spotRef = new Vector3D(x, y, z); _spotOk = true; _resume = f[7] == "1" && (alarm ? CallOthers : Resume);
            }
            // 19 fields: without the time left for neutral targets.
            if (f.Length == 20 && double.TryParse(f[19], out x)) _neutT = Math.Min(x, NeutralSec);
            if (f.Length >= 19 && double.TryParse(f[15], out x) && double.TryParse(f[16], out y) && double.TryParse(f[17], out z) && double.TryParse(f[18], out _ballR))
            {
                // Where the base was: enough to fly back into her radio range. Old, so the warhead does not go by it.
                _ball = new Vector3D(x, y, z); _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
            }
            if (f.Length >= 15)
            {
                _alarm = _resume && alarm;
                long.TryParse(f[13], out _callFrom);
                // The antennas back as the player had them, at once: it calls anew when it still fights.
                foreach (var a in f[14].Split(';'))
                {
                    var kv = a.Split(':');
                    long aid; float r;
                    if (kv.Length != 2 || !long.TryParse(kv[0], out aid) || !float.TryParse(kv[1], out r)) continue;
                    for (int i = 0; i < _ants.Count; i++) if (_ants[i].EntityId == aid) _ants[i].Radius = r;
                }
            }
            return (St)st;
        }

        // ---------- blocks ----------

        void Scan()
        {
            _own.Clear(); _thr.Clear(); _gyros.Clear(); _bats.Clear(); _ants.Clear(); _beacons.Clear(); _heads.Clear(); _guns.Clear(); _offs.Clear(); _moves.Clear(); _sens.Clear(); _lights.Clear();
            _rc = null; _con = null; _thrT = 0;
            GridTerminalSystem.GetBlocks(_all);
            double kg = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;      // skips the base behind the connector
                _own.Add(b); kg += b.Mass;
                if (b is IMyThrust) _thr.Add((IMyThrust)b);
                else if (b is IMyGyro) _gyros.Add((IMyGyro)b);
                else if (b is IMyBatteryBlock) _bats.Add((IMyBatteryBlock)b);
                else if (b is IMyRadioAntenna) _ants.Add((IMyRadioAntenna)b);
                else if (b is IMyBeacon) _beacons.Add((IMyBeacon)b);
                else if (b is IMyInteriorLight) { if (!b.CustomName.Contains("Ignore")) _lights.Add((IMyInteriorLight)b); }
                else if (b is IMyWarhead) _heads.Add((IMyWarhead)b);
                else if (b is IMyUserControllableGun) _guns.Add((IMyUserControllableGun)b);
                else if (b is IMyOffensiveCombatBlock) _offs.Add((IMyOffensiveCombatBlock)b);
                else if (b is IMySensorBlock) _sens.Add((IMySensorBlock)b);
                else if (b is IMyFlightMovementBlock) _moves.Add((IMyFlightMovementBlock)b);
                else if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                else if (b is IMyShipConnector) _con = (IMyShipConnector)b;
            }
            _all.Clear();
            // Until it is weighed in flight: the blocks with a terminal, and a guess for the armour.
            _mass = Math.Max(100, kg * 1.2);
            _thrAtStart = _thr.Count; _gyroAtStart = _gyros.Count;
            if (_con != null)
            {
                _face = _con.CubeGrid.GridSize * (_con.Max - _con.Min + 1).AbsMax() / 2.0;
            }
            _shells.Clear(); _shell.Clear();
            for (int i = 0; i < _guns.Count; i++)
            {
                var set = new HashSet<string>();
                _types.Clear(); _guns[i].GetInventory().GetAcceptedItems(_types);
                _shell.Add(_types.Count > 0 ? _types[0] : new MyItemType());
                for (int k = 0; k < _types.Count; k++) set.Add(_types[k].SubtypeId);
                _shells.Add(set);
            }
        }

        // Runs on every start and recompile: names the blocks and sets them up, whatever the blueprint or the player left in them.
        void Setup()
        {
            string pre = NamePrefix.Length > 0 ? NamePrefix : Short(Me.CubeGrid.CustomName);
            for (int i = 0; i < _own.Count; i++)
            {
                var b = _own[i];
                b.ShowOnHUD = false;
                if (NameBlocks && pre.Length > 0 && !b.CustomName.StartsWith(pre + ".")) b.CustomName = pre + "." + b.CustomName;
                if (b is IMyReflectorLight) ((IMyReflectorLight)b).Enabled = false;
            }
            for (int i = 0; i < _bats.Count; i++) _bats[i].Enabled = true;
            // The sensor: other small ships all round, as far as it reaches.
            for (int i = 0; i < _sens.Count; i++)
            {
                var z = _sens[i];
                float r = z.MaxRange;
                z.LeftExtend = z.RightExtend = z.TopExtend = z.BottomExtend = z.FrontExtend = z.BackExtend = r;
                z.DetectSmallShips = z.DetectOwner = z.DetectFriendly = z.DetectNeutral = z.DetectEnemy = true;
                z.DetectLargeShips = z.DetectStations = z.DetectSubgrids = z.DetectPlayers = z.DetectFloatingObjects = z.DetectAsteroids = false;
                z.Enabled = true;
            }
            // Short and, in the port, silent before the block comes on: not a moment at the range it was left with.
            for (int i = 0; i < _ants.Count; i++)
            {
                if (Discreet) _ants[i].Radius = (float)QuietRange;
                _ants[i].EnableBroadcasting = !Attached;
                _ants[i].Enabled = true;
            }
            for (int i = 0; i < _beacons.Count; i++)
            {
                _beacons[i].Enabled = BeaconRange > 0;
                if (BeaconRange > 0) _beacons[i].Radius = BeaconRange;
            }
            for (int i = 0; i < _gyros.Count; i++) _gyros[i].GyroPower = 1;
            if (_rc != null) _rc.SetAutoPilotEnabled(false);
            if (_con != null) { _con.ThrowOut = false; _con.CollectAll = false; }
            for (int i = 0; i < _heads.Count; i++) { _heads[i].StopCountdown(); _heads[i].IsArmed = false; _heads[i].DetonationTime = BoomSec; }
            for (int i = 0; i < _moves.Count; i++) _moves[i].CollisionAvoidance = true;
            // The AI blocks are newer than the rest of the API: a server with another version must not stop the script here.
            try
            {
                for (int i = 0; i < _offs.Count; i++)
                {
                    var o = _offs[i];
                    o.Enabled = true;
                    o.TargetPriority = OffensiveCombatTargetPriority.Closest;
                    _ids.Clear(); o.GetAttackPatternIds(_ids);
                    for (int k = 0; k < _ids.Count; k++)
                    {
                        IMyAttackPatternComponent c;
                        if (!o.TryGetSelectedAttackPattern(_ids[k], out c)) continue;
                        var stay = c as IMyOffensiveCombatStayAtRange;
                        if (stay == null) continue;
                        o.SelectedAttackPattern = _ids[k];
                        stay.MinimalDistance = FightMin; stay.MaximalDistance = FightMax; stay.EvasiveManeuvers = true;
                    }
                }
            }
            catch (Exception e) { _why = "blok AI Offensive: ustaw recznie (" + e.Message + ")"; }
            _scr = Me.SurfaceCount > 0 ? Me.GetSurface(0) : null;
            if (_scr != null) { _scr.ContentType = ContentType.TEXT_AND_IMAGE; _scr.FontSize = 1.1f; _scr.Alignment = TextAlignment.LEFT; }
        }

        static string Short(string name)
        {
            string s = "";
            foreach (char c in name ?? "") if (char.IsUpper(c) || char.IsDigit(c)) s += c;
            return s;
        }

        static bool Ok(IMyTerminalBlock b) { return b != null && !b.Closed && b.IsFunctional; }

        bool Attached { get { return _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected; } }
        bool Flying { get { return _st == St.Leave || _st == St.Fight || _st == St.Home || _st == St.Dock || _st == St.Doomed || _st == St.Back || _st == St.Patrol; } }

        // The connector of the base it is locked to, 0 = none.
        long Mate() { return Attached && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0; }

        // In the port the blocks are switched off on purpose; in flight a second after the start they have to run.
        bool Usable(IMyTerminalBlock b) { return Ok(b) && (!Flying || _t - _flyT < 1 || b.IsWorking); }

        // The switch "AI Behavior" of an AI block: the API has no property for it.
        void Behave(IMyTerminalBlock b, bool on)
        {
            if (!Ok(b) || _aiBad) return;
            // A server with another version of the game must not stop the script here.
            try { if (b.GetProperty("ActivateBehavior") != null && b.GetValueBool("ActivateBehavior") != on) b.SetValueBool("ActivateBehavior", on); }
            catch (Exception) { _aiBad = true; }
        }

        bool _aiBad;       // the switch cannot be set from a script here: the player sets it

        // fly: the AI blocks fly the drone and shoot. Otherwise the AI Offensive block only watches.
        void Ai(bool fly)
        {
            bool move = fly || RadarNeedsMove && _st == St.Docked;
            for (int i = 0; i < _moves.Count; i++)
            {
                if (!Ok(_moves[i])) continue;
                if (!move) Behave(_moves[i], false);
                _moves[i].Enabled = move;
                if (move) Behave(_moves[i], true);
            }
            for (int i = 0; i < _offs.Count; i++) { if (Ok(_offs[i])) _offs[i].Enabled = true; Behave(_offs[i], true); }
            // Off outside a fight: in the port the cannon must not fire at all.
            for (int i = 0; i < _guns.Count; i++) if (Ok(_guns[i])) _guns[i].Enabled = fly;
        }

        bool Enemy()
        {
            _foeIds.Clear();
            bool any = false;
            for (int i = 0; i < _offs.Count; i++)
            {
                var o = _offs[i];
                if (!Ok(o) || !o.IsWorking) continue;
                var s = o.SearchEnemyComponent;
                if (s != null && s.FoundEnemyId.HasValue) { _foeIds.Add(s.FoundEnemyId.Value); continue; }
                IMyAttackPatternComponent c;
                if (o.TryGetSelectedAttackPattern(out c) && c != null && c.HasEnemy) any = true;
            }
            // 0: an enemy, and no block says which one.
            if (any && _foeIds.Count == 0) _foeIds.Add(0);
            return _foeIds.Count > 0;
        }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            // An error stops the script: it must not leave thrusters and gyros overridden.
            try { Run(argument); }
            catch (Exception) { Release(true); throw; }
        }

        void Run(string argument)
        {
            _dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _t += _dt;
            // Just let go of the port: the measured mass is still that of both ships.
            bool held = Attached;
            if (_was && !held) _massT = _t + 0.2;
            _was = held;
            bool sec = _t - _slowT >= 1 || _massT > 0 && _t >= _massT;
            if (sec) { _slowT = _t; Slow(); }
            Measure();
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower());
            // The radio first: what Step decides, the warhead too, rests on the newest place of the base. The flags are those of the run before.
            bool lane = _st == St.Dock || _st == St.Leave && !Attached;
            // Moved to another base (by hand, by a blueprint): the old one is remembered, and a base does not answer a ship that names another.
            // The radio forgets her only on the way into a port, so here too: silent that long while it stands or sits in a port.
            if (_dpHome != 0 && (_st == St.Idle || Attached) && Math.Min(DockAge, _t) > HomeForget) _dpHome = 0;
            DockRadioTick(_wantOut || lane || _st == St.Leave || _st == St.Home && _nearPort && _tries < MaxTries || _lost, lane, !Attached && _seatPort != 0 && _dpPort == _seatPort);
            // The time and the place of the answer itself: the same answer read again a second later is not newer.
            if (DockHasPort) { _ball = _dpMsg.Item4; _ballV = _dpMsg.Item2 + _dpMsg.Item3.Cross(_dpMsg.Item4 - _dpMsg.Item1.Translation); _ballR = _dpMsg.Item5; _ballT = _t - DockAge; _ballKnown = true; NoteBase(); }
            else if (Attached && Ok(_con) && _con.OtherConnector != null)
            {
                // In her port and her radio is silent: the ship it is locked to is the base, and it moves as she does.
                var hull = _con.OtherConnector.CubeGrid.WorldVolume;
                _ball = hull.Center; _ballV = _v; _ballR = hull.Radius; _ballT = _t; _ballKnown = true; NoteBase();
            }
            PinTake();
            Neutrals();        // every run: the time may have run out since the last second
            Calls();
            if (Flying) Watch();
            _tau = Tau;
            Step();
            Magnet();
            Antenna();     // after Step: locked in the port in this run it is silent in this run
            Lights();
            if (sec) { Fuse(); Tell(); }
            Echo(_panel + "\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount);
            // Close to the port the place of a moving port must not be old.
            Runtime.UpdateFrequency = _st == St.Dock || _st == St.Leave ? UpdateFrequency.Update1
                : (_st == St.Idle || _st == St.Docked && !_wantOut) && !_foe && _t >= _loudT ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }

        // Decided once, at the first fresh place of the base in this fight; an old place is good for flying only.
        void Leash()
        {
            if (!_ballKnown || _t - _ballT > 3) return;
            bool inside = Vector3D.Distance(_p, BallNow()) <= LeashM;
            if (_leash == 0) _leash = inside ? 2 : 1; else if (inside) _leash = 2;
        }

        const int CellsMax = 2500;         // cells of the box of the grid looked through at the start (the game limits the work of one run); a bigger ship is measured by its terminal blocks only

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

        // Neutral ships as targets of the AI block: only for a while after the drone was hit.
        void Neutrals()
        {
            if (NeutralSec <= 0) return;
            for (int i = 0; i < _offs.Count; i++)
            {
                if (!Ok(_offs[i])) continue;
                var c = _offs[i].SearchEnemyComponent;
                if (c == null) continue;
                var now = c.TargetingLockOptions;
                var want = _t < _neutT ? now | MyGridTargetingRelationFiltering.Neutral : now & ~MyGridTargetingRelationFiltering.Neutral;
                if (want == now) continue;
                c.TargetingLockOptions = want;
                // No longer a target: what the block found under the old setting does not count until it has looked again.
                if (_t >= _neutT) { _foe = false; _foeT = -1; _blindT = _t + 2; _pend.Clear(); _order.Clear(); _reps.Clear(); }
            }
        }

        // Seen by as few as the job allows: the range of the antenna by what the drone does.
        void Antenna()
        {
            // In the port it is silent: the messages go through the connector, and nobody has to find the base by her drone.
            double want = QuietRange;
            if (_t < _loudT) want = Math.Max(want, _loudR);
            else if (_st == St.Patrol && _ballKnown) want = Math.Max(want, Vector3D.Distance(_p, BallNow()) + _ballR + CallReach);
            for (int i = 0; i < _ants.Count; i++)
            {
                var a = _ants[i];
                if (!Ok(a)) continue;
                // The range first, then the broadcasting: never a moment of the old long range. Back to the short one exactly.
                if (Discreet && !Attached && Math.Abs(a.Radius - want) > (want > QuietRange ? 20 : 0.5)) a.Radius = (float)want;
                if (a.EnableBroadcasting == Attached) a.EnableBroadcasting = !Attached;
            }
        }

        // The enemies it sees now that the others have to hear of: into the queue, or their place in it brought up to date.
        void Note()
        {
            foreach (long id in _foeIds)
            {
                Vector3D at;
                if (_pend.ContainsKey(id)) { _pend[id] = _p; continue; }
                if (!_told.TryGetValue(id, out at) || Vector3D.Distance(_p, at) >= CallAgainM) { _pend[id] = _p; _order.Enqueue(id); }
            }
        }

        // The other drones: tells them where it sees the enemy, and hears them.
        void Calls()
        {
            if (!CallOthers) return;
            if (!_resume) _alarm = false;
            bool quiet = _quiet;
            _quiet = false;
            while (_callL.HasPendingMessage)
            {
                var m = _callL.AcceptMessage();
                // The place, and with it for how long the caller treats neutral ships as targets: the ones that come do the same.
                _heard++;
                if (quiet) { _heardTxt = "odwolane komenda"; continue; }
                if (!(m.Data is Vector3D) && !(m.Data is MyTuple<Vector3D, double>)) { _heardTxt = "inna wersja skryptu u nadawcy"; continue; }
                Vector3D at;
                double neut = 0;
                if (m.Data is Vector3D) at = (Vector3D)m.Data;
                else { var d = (MyTuple<Vector3D, double>)m.Data; at = d.Item1; neut = d.Item2; }
                if (!AutoLaunch || _hold) { _heardTxt = "nie lece: stop albo AutoLaunch wylaczone"; continue; }
                if (Vector3D.Distance(_p, at) > CallM) { _heardTxt = "za daleko: " + Vector3D.Distance(_p, at).ToString("0") + " m"; continue; }
                if (Ok(_rc) && _rc.IsUnderControl) { _heardTxt = "steruje mna gracz"; continue; }
                // On its way there already: the newest place of the same drone. Moved far: the way to it is measured anew.
                if (_alarm && (_st == St.Back || _st == St.Docked || _st == St.Leave))
                {
                    if (m.Source != _callFrom) { _heardTxt = "lece juz na wezwanie innej drony"; continue; }
                    if (NeutralSec > 0 && neut > 0) _neutT = Math.Max(_neutT, _t + Math.Min(neut, NeutralSec));
                    _spot = at; _heardTxt = "nowe miejsce od tej samej drony";
                    if (Vector3D.Distance(at, _spotRef) > 200) { _spotRef = at; _bestD = 1e9; _missT = 0; }
                    continue;
                }
                if (_st == St.Docked && Attached && (!_wantOut || _patrol) && !_foe)
                {
                    if (NotReady() != null) { _heardTxt = "nie gotowy: " + NotReady(); continue; }
                    _heardTxt = "przyjete, wylatuje";
                    _spot = _spotRef = at; _callFrom = m.Source; _spotOk = _resume = _alarm = true; _manual = false; _patrol = false;
                    _wantOut = true; _wantT = _t; _why = "wezwany przez drona";
                    if (NeutralSec > 0 && neut > 0) _neutT = Math.Max(_neutT, _t + Math.Min(neut, NeutralSec));
                }
                else if (_st == St.Idle && !Attached || _st == St.Patrol || _st == St.Home && _homeWhy == Calm)
                {
                    if (NotReady(HomeCharge) != null) { _heardTxt = "nie gotowy: " + NotReady(HomeCharge); continue; }
                    _heardTxt = "przyjete, lece";
                    _spot = _spotRef = at; _callFrom = m.Source; _spotOk = _resume = _alarm = true; _manual = false; _why = "";
                    if (NeutralSec > 0 && neut > 0) _neutT = Math.Max(_neutT, _t + Math.Min(neut, NeutralSec));
                    Enter(St.Back);
                }
                else _heardTxt = "zajety: " + Names[(int)_st];
            }
            Neutrals();        // a call may have brought the time
            // In the port it is silent.
            if (Attached) { _pend.Clear(); _order.Clear(); _reps.Clear(); return; }
            // Home from a fight that is not over, and the base answers: the drones in her ports hear it now. The place of the fight.
            if (_st == St.Home && _spotOk && _relayN < CallTimes && DockAge <= 5 && _t >= _callT)
            {
                double reach = 0;
                for (int i = 0; i < _ants.Count; i++) if (Ok(_ants[i]) && _ants[i].IsWorking && _ants[i].EnableBroadcasting) reach = Math.Max(reach, _ants[i].Radius);
                if (reach > 0)
                {
                    _callT = _t + CallSec; _relayN++;
                    IGC.SendBroadcastMessage(CallChannel, new MyTuple<Vector3D, double>(_spot, Math.Max(0, _neutT - _t)));
                    _callTxt = "Wezwanie: przekazane przy bazie " + _relayN + "x, na " + reach.ToString("0") + " m";
                }
                return;
            }
            if (_pend.Count == 0 || _t < _callT) return;
            // The oldest first.
            while (_order.Count > 0 && !_pend.ContainsKey(_order.Peek())) _order.Dequeue();
            if (_order.Count == 0) { _pend.Clear(); return; }
            _callT = _t + CallSec;
            long id = _order.Peek();
            // Where the drone is now while it still sees that one, else where it last saw it.
            Vector3D seen = _foe && _foeIds.Contains(id) ? _p : _pend[id];
            // Far from the base the antenna has to reach her, where the other drones stand: for a second, the game sends the call after this run.
            // A drone that never heard of a base calls as far as the others would still come from.
            double need = _ballKnown ? Vector3D.Distance(_p, BallNow()) + _ballR + CallReach : CallM;
            if (LoudCall) { _loudR = need; _loudT = _t + 2; Antenna(); }
            else if (CallRange > 0) { _loudR = CallRange; _loudT = _t + 2; Antenna(); }
            // How far it really goes: the longest of the antennas that work and broadcast. None: tried again after CallSec.
            double most = 0;
            for (int i = 0; i < _ants.Count; i++) if (Ok(_ants[i]) && _ants[i].IsWorking && _ants[i].EnableBroadcasting) most = Math.Max(most, _ants[i].Radius);
            if (most <= 0) { _callTxt = "Wezwanie: zadna antena nie nadaje"; return; }
            IGC.SendBroadcastMessage(CallChannel, new MyTuple<Vector3D, double>(seen, Math.Max(0, _neutT - _t)));
            // Told CallTimes times, then not again until the fight has moved.
            int n;
            _reps.TryGetValue(id, out n);
            _told[id] = seen; _sent++;
            if (n + 1 >= CallTimes) { _pend.Remove(id); _order.Dequeue(); _reps.Remove(id); }
            else { _reps[id] = n + 1; _order.Enqueue(_order.Dequeue()); }
            _callTxt = "Wezwanie: nadane " + _sent + "x, na " + most.ToString("0") + " m" + (LoudCall && most + 1 < need ? " (potrzeba " + need.ToString("0") + " m)" : "");
        }

        // One round trip: the circle round the base until the battery is low, then home and it stays there. An enemy ends the patrol: it fights.
        void StartPatrol()
        {
            _patrol = false;
            if (!_ballKnown) { _homeWhy = Order; _why = "patrol: nie wiem, gdzie jest baza"; Enter(St.Home); return; }
            // The circle goes through the point straight out from the base, in the plane of the drone's own up.
            _pa = _p - BallNow();
            _pa = _pa.LengthSquared() > 1 ? Vector3D.Normalize(_pa) : _dir[5];
            _pb = Perp(Math.Abs(Vector3D.Dot(_dir[2], _pa)) < 0.9 ? _dir[2] : _dir[0], _pa);
            _wp = 0;
            Enter(St.Patrol);
        }

        void Command(string c)
        {
            if (c == "atak")
            {
                _hold = false; _manual = true; _patrol = false; _why = "";
                if (Attached) { string no = NotReady(); if (no != null) _why = no; else { _wantOut = true; _wantT = _t; } }
                else if (Cant() != null) _why = Cant();
                else Enter(St.Fight);
            }
            else if (c == "wroc" || c == "dock")
            {
                _resume = false; _wantOut = false; _patrol = false; _quiet = true;
                if (Attached) { if (_st != St.Docked) Enter(St.Docked); return; }
                _homeWhy = Order; _why = ""; _tries = 0;
                Enter(St.Home);
            }
            else if (c == "stop")
            {
                _hold = true; _wantOut = false; _resume = false; _patrol = false; _quiet = true; _loudT = 0; _why = "stop: nie wylatuje sam, az dasz atak albo auto";
                if (Attached) { if (_st != St.Docked) Enter(St.Docked); }
                else Enter(St.Idle);
                Save();
            }
            else if (c == "patrol")
            {
                _hold = false; _resume = false; _why = "";
                if (Attached) { string no = NotReady(); if (no != null) _why = no; else { _wantOut = true; _wantT = _t; _patrol = true; _manual = true; } }
                else if (Cant() != null) _why = Cant();
                else if (!_ballKnown) _why = "patrol: nie wiem, gdzie jest baza, daj najpierw wroc";
                else StartPatrol();
            }
            else if (c == "auto") { _hold = false; _why = ""; Save(); }
            else _why = "nie znam: " + c;
        }

        string NotReady(double charge = ReadyCharge)
        {
            string c = Cant();
            if (c != null && c != NoPower) return c;
            if (_thrOk < _thrAtStart || _gyroOk < _gyroAtStart) return "uszkodzony naped";
            if (_charge < charge) return charge < ReadyCharge ? "malo pradu" : "bateria sie laduje";
            bool gun = false;
            for (int i = 0; i < _guns.Count; i++) if (Ok(_guns[i])) gun = true;
            return !gun ? "brak sprawnego dzialka" : _ammo == 0 ? "brak amunicji" : null;
        }

        const string NoPower = "koniec pradu";

        // Why it cannot fly home, null = it can.
        // The interior lights: colour 0 green, 1 blue, 2 yellow, 3 orange, 4 red, and how fast they blink.
        void Lights()
        {
            if (!StatusLights || _lights.Count == 0) return;
            int c; float blink;
            if (_st == St.Doomed || Cant() != null) { c = 3; blink = 0.5f; }
            else if (_st == St.Fight) { c = 4; blink = 0.5f; }
            else if (_st == St.Back) { c = 4; blink = 1.5f; }
            else if (_hurt > 0) { c = 3; blink = 1.5f; }
            else if (_st == St.Docked ? NotReady() != null : _st == St.Home && _homeWhy != Calm || _st != St.Patrol && _why.Length > 0) { c = 2; blink = 1.5f; }
            else if (_st == St.Patrol) { c = 1; blink = 0; }
            else { c = 0; blink = Flying ? 3 : 0; }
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

        string Cant() { return _gyroOk == 0 ? "gyro zniszczone" : _weak ? "brak ciagu w jedna strone" : _charge < DoomCharge ? NoPower : null; }

        // Once a second: things that change slowly.
        void Slow()
        {
            double max = 0, now = 0;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i]) && _bats[i].Enabled) { now += _bats[i].CurrentStoredPower; max += _bats[i].MaxStoredPower; }
            _charge = max > 0 ? now / max : 0;
            if (!Attached && Ok(_rc) && (_massT <= 0 || _t >= _massT)) { _mass = Math.Max(1, _rc.CalculateShipMass().PhysicalMass); _massT = 0; }
            Neutrals();
            _foe = _t >= _blindT && Enemy();
            // Each enemy is told to the others CallTimes times in a flight, again only when the drone is far from where it told of that one.
            if (_foe && !Attached) Note();     // whatever it is doing: on the way home too
            _ammo = 0; _hurt = 0; _hurtTxt = "";
            float hp = Hp();
            for (int i = 0; i < _own.Count; i++)
            {
                var b = _own[i];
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
                            if (!it.TypeId.EndsWith("AmmoMagazine")) continue;
                            // Only what a working gun takes and can get: in it already, or with a conveyor way to it.
                            bool can = false;
                            for (int g = 0; !can && g < _guns.Count; g++)
                                can = Ok(_guns[g]) && (_shells[g].Count == 0 || _shells[g].Contains(it.SubtypeId)) && (_guns[g] == b || inv.CanTransferItemTo(_guns[g].GetInventory(), it));
                            if (can) _ammo += (int)_items[j].Amount;
                        }
                    }
                    var s = b.CubeGrid.GetCubeBlock(b.Position);
                    if (s != null && s.MaxIntegrity > 0 && (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity >= 0.99f) continue;
                }
                if (++_hurt <= 4) _hurtTxt += (_hurt > 1 ? ", " : "") + (gone ? "BRAK " : "") + b.CustomName;
            }
            // Less than a second ago: hit. Not on the way in or out of a port, where it may only have touched her.
            if (_hp >= 0 && hp < _hp - 1 && _st != St.Dock && _st != St.Leave) { _hitT = _t; if (NeutralSec > 0) _neutT = _t + NeutralSec; }
            _hp = hp;
            Neutrals();
            Refill();
        }

        // In the port: fills the guns from the stores of the base, and orders what she does not have in her assembler.
        void Refill()
        {
            if (_st != St.Docked || !Attached) { _ammoTxt = ""; _ammoT = 0; return; }
            if (_t < _ammoT) return;
            // Only the ship it stands in: other ships docked to her keep their ammunition and their queues.
            var host = Ok(_con) ? _con.OtherConnector : null;
            if (host == null) return;
            _ammoT = _t + AmmoSec; _ammoTxt = "";
            bool listed = false;
            int got = 0;
            _needT.Clear(); _needN.Clear(); _needTo.Clear();
            for (int g = 0; g < _guns.Count; g++)
            {
                if (!Ok(_guns[g]) || _shells[g].Count == 0) continue;
                var gi = _guns[g].GetInventory();
                MyItemType ty = _shell[g];
                double vol = ty.GetItemInfo().Volume;
                if (vol <= 0) continue;
                int room = (int)Math.Floor(((double)gi.MaxVolume - (double)gi.CurrentVolume) / vol + 1e-6);
                if (room < 1 || !OrderAmmo) continue;
                if (!listed)
                {
                    // Not her guns: what is in them stays there.
                    _stores.Clear(); GridTerminalSystem.GetBlocksOfType(_stores, b => b.HasInventory && b.IsSameConstructAs(host) && !(b is IMyUserControllableGun));
                    _asm.Clear(); GridTerminalSystem.GetBlocksOfType(_asm, a => a.IsSameConstructAs(host) && a.IsFunctional && a.Enabled && a.Mode == MyAssemblerMode.Assembly);
                    listed = true;
                }
                for (int i = 0; i < _stores.Count && room > 0; i++)
                    for (int k = 0; k < _stores[i].InventoryCount && room > 0; k++)
                    {
                        var inv = _stores[i].GetInventory(k);
                        _items.Clear(); inv.GetItems(_items);
                        for (int j = 0; j < _items.Count && room > 0; j++)
                        {
                            if (_items[j].Type != ty || !inv.CanTransferItemTo(gi, ty)) continue;
                            int n = Math.Min(room, (int)_items[j].Amount);
                            if (n > 0 && inv.TransferItemTo(gi, _items[j], n)) { room -= n; got += n; }
                        }
                    }
                if (room < 1) continue;
                // What this gun still misses.
                _needT.Add(ty); _needN.Add(room); _needTo.Add(gi);
            }
            if (got > 0) _ammoTxt = "Amunicja: pobrano " + got + " z bazy";
            for (int t = 0; t < _needT.Count; t++)
            {
                MyItemType ty = _needT[t];
                bool first = true;
                for (int u = 0; u < t; u++) if (_needT[u] == ty) first = false;
                if (!first) continue;
                // What her assemblers have in their queues of this kind already: counted once, for all the guns that take it.
                _pool.Clear(); _bps.Clear();
                bool any = false;
                for (int i = 0; i < _asm.Count; i++)
                {
                    MyDefinitionId id;
                    int q = -1;
                    if (Blueprint(_asm[i], ty.SubtypeId, out id))
                    {
                        q = 0; any = true;
                        _queue.Clear(); _asm[i].GetQueue(_queue);
                        for (int j = 0; j < _queue.Count; j++) if (_queue[j].BlueprintId == id) q += (int)_queue[j].Amount;
                    }
                    _pool.Add(q); _bps.Add(id);
                }
                // First what the queues hold already goes to the guns they can reach, then every assembler that does not
                // work in a loop gets what its own guns still miss. _needN counts down.
                int wait = 0, ordered = 0, left = 0;
                string where = "";
                // The queues of the assemblers that reach the fewest guns are counted first: the others can serve the rest.
                for (int pass = 0; pass <= _needT.Count; pass++)
                    for (int i = 0; i < _asm.Count; i++)
                    {
                        bool order = pass == _needT.Count;
                        if (_pool[i] < 0 || order && _asm[i].Repeating) continue;
                        if (!order)
                        {
                            int reach = 0;
                            for (int u = t; u < _needT.Count; u++) if (_needT[u] == ty && _asm[i].OutputInventory.CanTransferItemTo(_needTo[u], ty)) reach++;
                            if (reach != pass + 1) continue;
                        }
                        int add = 0;
                        for (int u = t; u < _needT.Count; u++)
                        {
                            if (_needT[u] != ty || _needN[u] <= 0 || !_asm[i].OutputInventory.CanTransferItemTo(_needTo[u], ty)) continue;
                            int take = order ? _needN[u] : Math.Min(_pool[i], _needN[u]);
                            _needN[u] -= take;
                            if (order) add += take; else { _pool[i] -= take; wait += take; }
                        }
                        if (add > 0) { _asm[i].AddQueueItem(_bps[i], (double)add); ordered += add; where = _asm[i].CustomName; }
                    }
                for (int u = t; u < _needT.Count; u++) if (_needT[u] == ty) left += _needN[u];
                if (ordered > 0) _ammoTxt = "Amunicja: zamowiono " + ordered + " szt., " + where;
                else if (left > 0) _ammoTxt = any ? "Amunicja: assembler bazy bez drogi do dzialka albo w petli" : "Amunicja: baza nie ma zapasu ani assemblera, ktory ja zrobi";
                else _ammoTxt = "Amunicja: w kolejce " + wait + " szt., czekam";
            }
        }

        // Every working gun whose ammunition is known has no room for one more, and there is some.
        bool GunsFull()
        {
            for (int g = 0; g < _guns.Count; g++)
            {
                if (!Ok(_guns[g]) || _shells[g].Count == 0) continue;
                var gi = _guns[g].GetInventory();
                double vol = _shell[g].GetItemInfo().Volume;
                if (vol > 0 && ((double)gi.MaxVolume - (double)gi.CurrentVolume) / vol + 1e-6 >= 1) return false;
            }
            return _ammo > 0;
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

        // The dead man's switch: in flight the warhead counts down and is wound back here every second.
        void Fuse()
        {
            if (_st == St.Doomed) return;
            bool arm = DeadManSec > 0 && Flying && !NearBase(DeadManSec);
            for (int i = 0; i < _heads.Count; i++)
            {
                var w = _heads[i];
                if (!Ok(w)) continue;
                if (arm) { w.StopCountdown(); w.DetonationTime = (float)DeadManSec; w.IsArmed = true; w.StartCountdown(); }
            }
            if (!arm) Disarm();
        }

        void Disarm()
        {
            for (int i = 0; i < _heads.Count; i++) if (Ok(_heads[i]) && (_heads[i].IsCountingDown || _heads[i].IsArmed)) { _heads[i].StopCountdown(); _heads[i].IsArmed = false; }
        }

        const double BaseTrust = 2;        // s: the base answers every second; an older answer says nothing about where she is, for the warhead
        const double BaseJump = 20;        // m/s on top of both speeds: what she may have gained since the answer

        // Where the base is now, from her last answer. For flying; the warhead asks NearBase.
        Vector3D BallNow() { return _ball + _ballV * Math.Min(_t - _ballT, 60); }
        // Her speed to go with that place: none once the place is no longer moved on.
        Vector3D BallVel() { return _t - _ballT < 60 ? _ballV : Vector3D.Zero; }

        // True also when nobody knows for sure where the base is: the warhead needs a safe distance that is known.
        // Nothing is predicted: the base may have come closer by all her speed and all of the drone's since the answer.
        // lead: s in which nobody will look again (the dead man's switch goes off by itself): then both at the speed limit.
        bool NearBase(double lead = 0)
        {
            double age = _t - _ballT;
            if (Attached || !_ballKnown || age > BaseTrust) return true;
            return Vector3D.Distance(_p, _ball) < _ballR + SafeM + (age + 0.5) * (_v.Length() + _ballV.Length() + BaseJump) + lead * 2 * MaxSpeed;
        }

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
            for (int k = 0; k < 6; k++) _force[k] = 0;
            _thrOk = 0; _gyroOk = 0; _side6.Clear(); _set.Clear();
            for (int i = 0; i < _thr.Count; i++)
            {
                if (!Ok(_thr[i])) { _side6.Add(0); _set.Add(0); continue; }
                int side = Side(_thr[i]);
                _side6.Add(side); _set.Add(_thr[i].ThrustOverridePercentage);
                if (Usable(_thr[i])) { _thrOk++; _force[side] += _thr[i].MaxEffectiveThrust; }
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

        // ---------- when to give up ----------

        void Watch()
        {
            if (_st == St.Doomed) return;
            string c = Cant();
            if (c == null) _cantT = -1;
            else
            {
                // A few seconds: a block that was just switched on does not work yet.
                if (_cantT < 0) _cantT = _t;
                if (_t - _cantT > 3) { _why = c; if (Attached) Enter(St.Docked); else Enter(St.Doomed); return; }
            }
            if (Ok(_rc) && _rc.IsUnderControl && (_rc.MoveIndicator.LengthSquared() > 0.01f || _rc.RotationIndicator.LengthSquared() > 0.01f || Math.Abs(_rc.RollIndicator) > 0.01f))
            {
                _why = "przejales stery";
                Enter(St.Idle);
            }
        }

        // ---------- states ----------

        void Enter(St s)
        {
            if (!Flying) _flyT = _t;
            _rush = false;
            if (_st == St.Dock || _st == St.Leave) _hp = Hp();     // what it lost touching the port is not a hit: measured from here on
            if (s == St.Idle) _foeT = -1;
            if (s == St.Fight) { _leash = 0; Leash(); }
            // What brought it into the fight is told even when it is gone the next second.
            if (s == St.Fight && _st != St.Fight && _foe) Note();
            if (s == St.Fight) _relayN = 0;     // news again for the base
            // A new flight begins in the port: who was told of before may be told of again.
            if (s == St.Docked) { _callTxt = ""; _told.Clear(); _pend.Clear(); _order.Clear(); _reps.Clear(); _sent = 0; }
            if (s != St.Doomed) _lost = false;
            _reportN = 0; _reportT = 0;
            _lostT = -1; _seekN = 0;
            _st = s; _stT = _t; _back = false; _missT = 0; _magT = -1; _stallT = 0; _offT = 0; _bestD = 1e9; _lined = false; _nearPort = false; _cantT = -1;
            if (s != St.Docked) _wantOut = false;
            if (s != St.Leave && s != St.Dock) { _pin = 0; DockRadioKeep(0); }
            Release(s != St.Docked);
            Ai(s == St.Fight);
            // The script flies with the dampeners off; the AI blocks and a parked drone want them on.
            if (Ok(_rc)) _rc.DampenersOverride = s == St.Idle || s == St.Docked || s == St.Fight;
            for (int i = 0; i < _bats.Count; i++) if (Ok(_bats[i])) _bats[i].ChargeMode = s == St.Docked ? ChargeMode.Recharge : ChargeMode.Auto;
            Disarm();      // also on the way into Doomed: a countdown of the dead man's switch must not stand in for the real one
            if (s == St.Fight) _calmT = _t;
            if (s == St.Docked)
            {
                _tries = 0; _foeT = -1; _ammoT = 0;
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

        void Step()
        {
            switch (_st)
            {
                case St.Idle:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    // Standing in space it attacks what it sees just the same, with what it has: no port to get ready in.
                    // Never while somebody flies it by hand: the time is counted anew once the controls are let go.
                    if (Ok(_rc) && _rc.IsUnderControl) { _foeT = -1; break; }
                    if (_foe) { if (_foeT < 0) _foeT = _t; }
                    else { _foeT = -1; if (_why.StartsWith("wrog")) _why = ""; }
                    if (AutoLaunch && !_hold && _foe && _t - _foeT >= LaunchSec)
                    {
                        string no = NotReady(HomeCharge);
                        if (no != null) { _why = "wrog, ale: " + no; break; }
                        _why = ""; _manual = false;
                        Enter(St.Fight);
                    }
                    break;

                case St.Docked:
                    if (!Attached) { _why = "odpiety recznie"; Enter(St.Idle); break; }
                    if (_foe) { if (_foeT < 0) _foeT = _t; }
                    else { _foeT = -1; if (_why.StartsWith("wrog")) _why = ""; }
                    if (!_wantOut && AutoLaunch && !_hold && _foe && _t - _foeT >= LaunchSec)
                    {
                        // Shot at in the port it does not wait for the battery: out with what it has, above HomeCharge.
                        bool hit = _t - _hitT < HitSec;
                        string no = NotReady(hit ? HomeCharge : ReadyCharge);
                        if (no != null) { _why = "wrog, ale: " + no; break; }
                        _wantOut = true; _manual = false; _wantT = _t; _resume = false; _patrol = false; _rush = hit;     // the enemy is here: it fights here
                    }
                    if (!_resume && _why.StartsWith("do walki")) _why = "";
                    if (!_wantOut && _resume)
                    {
                        if (!(_alarm ? CallOthers : Resume) || !_spotOk || _hold) _resume = false;
                        else if (!_alarm && !GunsFull()) _why = "do walki: uzupelniam amunicje";
                        else
                        {
                            string no = NotReady();
                            if (no != null) _why = "do walki, ale: " + no;
                            else { _wantOut = true; _manual = false; _wantT = _t; }
                        }
                    }
                    if (!_wantOut) { if (_why.StartsWith("czekam")) _why = ""; break; }
                    // Under attack the base may fly or turn and never give its consent: then out without it.
                    bool go = DockGo && _dpPort == Mate() && _dpMsg.Item3.Length() < 0.005;
                    // A patrol needs the place of the base before it lets go.
                    // A fresh one, about the port it stands in: what it remembers from before may be where she was.
                    // An enemy seen while it waits to patrol: out to fight instead, as if it had left by itself.
                    if (_patrol && _foe && _t - _foeT >= LaunchSec) { _patrol = false; _manual = false; }
                    if (_patrol && !(DockHasPort && _dpPort == Mate()))
                    {
                        // Nor does it wait for ever.
                        if (_t - _wantT > 30) { _patrol = false; _wantOut = false; _why = "patrol: baza milczy, zostaje"; break; }
                        else { _why = "patrol: czekam na sygnal bazy"; break; }
                    }
                    if (!go && _t - _wantT < ConsentSec) { _why = DockHasPort ? "czekam na zgode bazy" : "czekam na sygnal bazy"; break; }
                    string bad = NotReady(_rush ? HomeCharge : ReadyCharge);
                    if (bad == null && _resume && !_alarm && !GunsFull()) bad = "do walki: uzupelniam amunicje";     // lost some while it waited for her consent
                    if (bad != null) { _why = bad; _wantOut = false; break; }
                    _why = go ? "" : "wylot bez zgody bazy";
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
                    if (Corridor(true)) { if (_patrol) StartPatrol(); else Enter(_resume && _spotOk ? St.Back : St.Fight); }
                    break;

                case St.Patrol:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    if (_foe) { _why = ""; _manual = false; Enter(St.Fight); break; }
                    if (_charge < HomeCharge || _thrOk < _thrAtStart || _gyroOk < _gyroAtStart || !_ballKnown)
                    {
                        _homeWhy = _charge < HomeCharge ? "malo pradu" : _ballKnown ? "uszkodzony naped" : "nie wiem, gdzie jest baza";
                        _why = ""; Enter(St.Home); break;
                    }
                    double turn = 2 * Math.PI * _wp / PatrolPoints;
                    Vector3D wp = BallNow() + (_pa * Math.Cos(turn) + _pb * Math.Sin(turn)) * (_ballR + PatrolM);
                    double toWp = Vector3D.Distance(_p, wp);
                    if (toWp < 300) { _wp = (_wp + 1) % PatrolPoints; break; }
                    GoTo(wp, BallVel());
                    Aim((wp - _p) / toWp, Vector3D.Zero, true);
                    _why = "punkt " + (_wp + 1) + "/" + PatrolPoints + ", " + toWp.ToString("0") + " m";
                    break;

                case St.Back:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    double left = Vector3D.Distance(_p, _spot);
                    // No nearer by 5 m in 20 s, or the base stands on that place now: this is as far as it gets.
                    if (left < _bestD - 5) { _bestD = left; _missT = 0; } else _missT += _dt;
                    bool there = left < 50 || _missT > 20 || _ballKnown && Vector3D.Distance(_spot, BallNow()) < _ballR + Clearance;
                    // There, or the enemy shows up on the way: the AI blocks take over. Nobody for CalmSec: home, as after any fight.
                    if (_foe || there) { _resume = false; _why = ""; Enter(St.Fight); break; }
                    if (_charge < HomeCharge || _thrOk < _thrAtStart || _gyroOk < _gyroAtStart) { _resume = false; _homeWhy = _charge < HomeCharge ? "malo pradu" : "uszkodzony naped"; _why = ""; Enter(St.Home); break; }
                    GoTo(_spot, Vector3D.Zero);
                    Aim((_spot - _p) / left, Vector3D.Zero, true);
                    _why = "do miejsca walki " + left.ToString("0") + " m";
                    break;

                case St.Fight:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    if (_foe) { _calmT = _t; _manual = false; _spot = _p; _spotOk = true; }
                    // A fight begun beyond the leash (it stood out there and saw an enemy) is fought there; the leash holds again once it has been inside.
                    Leash();
                    bool gun = false;
                    for (int i = 0; i < _guns.Count; i++) if (Ok(_guns[i])) gun = true;
                    string home = _charge < HomeCharge ? "malo pradu" : !gun ? "dzialko uszkodzone" : _ammo == 0 ? "brak amunicji"
                        : _thrOk < _thrAtStart || _gyroOk < _gyroAtStart ? "uszkodzony naped"
                        : _ballKnown && _leash == 2 && _t - _ballT <= 3 && Vector3D.Distance(_p, BallNow()) > LeashM ? "za daleko od bazy"
                        : _t - _calmT > (_manual ? PatrolSec : CalmSec) ? Calm : null;
                    if (home != null)
                    {
                        // Back to the fight only when ammunition was all that sent it home.
                        bool only = _thrOk >= _thrAtStart && _gyroOk >= _gyroAtStart
                            && !(_ballKnown && _leash == 2 && _t - _ballT <= 3 && Vector3D.Distance(_p, BallNow()) > LeashM);
                        _resume = Resume && _spotOk && only && home == "brak amunicji";
                        if (home == Calm) _spotOk = false;      // nobody there any more
                        _homeWhy = home; _why = ""; Enter(St.Home);
                    }
                    break;

                case St.Home:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }      // docked by hand
                    // Only when nothing else sent it home.
                    if (_foe && _homeWhy == Calm && Cant() == null && _charge > HomeCharge) { _why = ""; Enter(St.Fight); break; }
                    if (!DockHasPort)
                    {
                        // Far away the base cannot be heard: back to where it was.
                        // Silence: asks as one that wants in, then the radio forgets the old base after 10 s and any base may answer.
                        _nearPort = DockAge > 5;
                        Vector3D ball = BallNow();
                        double way = Vector3D.Distance(_p, ball), stop = _ballR + 150;
                        if (_ballKnown && way > stop + 20) { _why = "wracam w zasieg bazy"; GoTo(ball + (_p - ball) * (stop / way), Vector3D.Zero); Aim((ball - _p) / way, Vector3D.Zero, true); break; }
                        Hold(); _why = "czekam na sygnal portu";
                        // It never heard of a base and the short range does not reach one: now and then it asks loudly for 2 s.
                        // A base that answers without a free port is found already.
                        if (DockAge <= 5) { _why = "czekam na wolny port"; _lostT = -1; }
                        else
                        {
                            // Silence where she should be, or it never knew of one: after a while it asks farther and farther.
                            if (_lostT < 0) { _lostT = _t; _seekT = _t + SeekWait; _seekN = 0; }
                            _why = "szukam bazy: brak odpowiedzi" + (_seekN > 0 ? ", proba " + _seekN + "/" + SeekRanges.Length + " na " + SeekRanges[_seekN - 1].ToString("0") + " m" : "");
                            if (_t > _seekT)
                            {
                                if (_seekN < SeekRanges.Length) { _loudR = SeekRanges[_seekN++]; _loudT = _t + 3; _seekT = _t + SeekSec; }
                                else { _lost = true; _why = "nie znalazlem bazy"; Enter(St.Doomed); }
                            }
                        }
                        break;
                    }
                    MatrixD port = DockPortNow();
                    Vector3D f = port.Forward, q = port.Translation + f * StandDist(port), qv = DockSpeed + _dpMsg.Item3.Cross(q - port.Translation);
                    GoTo(q, qv);
                    // A long way it flies nose first, as the Remote Control faces: its side thrusters are the weak ones. Near the port it turns the connector to it.
                    double far = Vector3D.Distance(_p, q);
                    if (far > TurnM) Aim((q - _p) / far, Vector3D.Zero, true); else Aim(-f, Vector3D.Zero);
                    _nearPort = Vector3D.Distance(_p, q) < 150;
                    if (!Ok(_con)) { _why = "connector uszkodzony, zabierz mnie"; break; }
                    if (_tries >= MaxTries) { _why = "nie moge zadokowac, zabierz mnie"; break; }
                    if (_why.StartsWith("czekam") || _why.StartsWith("wracam w") || _why.StartsWith("szukam bazy")) _why = "";        // said again below when it is still so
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

                case St.Doomed:
                    if (Attached) { Enter(St.Docked); break; }
                    if (_lost)
                    {
                        // A base answers after all: home.
                        if (DockAge <= 5) { Disarm(); _homeWhy = "baza sie odezwala"; _why = ""; Enter(St.Home); break; }
                        bool boom = false;
                        for (int i = 0; i < _heads.Count; i++) if (Ok(_heads[i])) boom = true;
                        if (!SelfDestruct || !LostBoom || !boom) { Disarm(); Drive(-_v); _why = "nie znalazlem bazy, zabierz mnie"; _stT = _t; break; }
                        // First away from where she last was, should she still be there with her script off.
                        if (_ballKnown)
                        {
                            Vector3D c = BallNow();
                            double off = Vector3D.Distance(_p, c), safe = _ballR + SafeM + 150;
                            if (off < safe - 20)
                            {
                                Vector3D dir = off > 1 ? (_p - c) / off : _dir[5];
                                GoTo(c + dir * safe, Vector3D.Zero); Aim(dir, Vector3D.Zero, true);
                                Disarm(); _why = "nie znalazlem bazy, odlatuje od jej miejsca"; _stT = _t;
                                break;
                            }
                        }
                        Drive(-_v);
                        _why = "nie znalazlem bazy: autodestrukcja";
                        Report(_why);
                        for (int i = 0; i < _heads.Count; i++)
                        {
                            var w = _heads[i];
                            if (!Ok(w)) continue;
                            if (!w.IsCountingDown) { w.DetonationTime = BoomSec; w.IsArmed = true; w.StartCountdown(); }
                            if (_t - _stT > BoomSec + 1) w.Detonate();
                        }
                        break;
                    }
                    Drive(-_v);
                    if (Cant() == null)
                    {
                        // It works again: the countdown stops at once and starts from the beginning should it fail again.
                        Disarm(); _stT = _t;
                        if (_cantT < 0) _cantT = _t;
                        if (_t - _cantT > 3) { _homeWhy = "po awarii"; _why = ""; Enter(St.Home); }
                        break;
                    }
                    _cantT = -1;
                    bool head = false;
                    for (int i = 0; i < _heads.Count; i++) if (Ok(_heads[i])) head = true;
                    if (!SelfDestruct || !head || NearBase())
                    {
                        // Beside the base it only waits to be taken in.
                        Disarm();
                        if (!_why.EndsWith("zabierz mnie")) _why += ", zabierz mnie";
                        _stT = _t;
                        break;
                    }
                    Report(_why.Length > 0 ? _why : "nie moge wrocic");
                    for (int i = 0; i < _heads.Count; i++)
                    {
                        var w = _heads[i];
                        if (!Ok(w)) continue;
                        if (!w.IsCountingDown) { w.DetonationTime = BoomSec; w.IsArmed = true; w.StartCountdown(); }
                        if (_t - _stT > BoomSec + 1) w.Detonate();
                    }
                    break;
            }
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

        // To a point that moves with velocity pv, round the base.
        // Aside from the small ships the sensor sees. Of two drones the one with the lower number flies on and the other
        // gives way; from one that does not give way it keeps half the distance.
        readonly List<Vector3D> _cAway = new List<Vector3D>(), _cVel = new List<Vector3D>();   // the small ships near: the way from each, its speed
        readonly List<double> _cMay = new List<double>();                                    // and how fast it may come at each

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
                    if (_seen[k].Type != MyDetectedEntityType.SmallGrid) continue;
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

        void GoTo(Vector3D q, Vector3D pv)
        {
            Vector3D e = q - _p;
            double d = e.Length(), a = 0.55 * _acc, lag = 1.5;
            double sp = Math.Min(Cruise, Math.Sqrt(a * a * lag * lag + 2 * a * d) - a * lag);
            Vector3D want = d > 0.01 ? e / d * sp : Vector3D.Zero;
            // Round the base also when she is silent: by the last she said.
            // Aside first, then round the base: the way round her has the last word.
            Vector3D go = Avoid(want + pv);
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

        // Turns the connector to dir and, when given, the top of the drone to up.
        // nose: not the connector but the front of the Remote Control, for a long way (no up then).
        void Aim(Vector3D dir, Vector3D up, bool nose = false)
        {
            Vector3D n = nose ? _dir[5] : _n;
            Vector3D x = n.Cross(dir); double s = x.Length(), c = Vector3D.Dot(n, dir), ang = Math.Atan2(s, c);
            Vector3D w = s > 1e-6 ? x / s * Rate(ang) : c < 0 ? (nose ? _dir[2] : _g) * Rate(Math.PI) : Vector3D.Zero;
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
            _sb.Append("DRON OBRONNY: ").Append(Names[(int)_st]).Append('\n');
            if (_st == St.Home && _homeWhy.Length > 0) _sb.Append("Powod: ").Append(_homeWhy).Append('\n');
            if (_why.Length > 0) _sb.Append(_why).Append('\n');
            _sb.Append("Bateria ").Append((_charge * 100).ToString("0")).Append("%  Amunicja ").Append(_ammo).Append('\n');
            if (_ammoTxt.Length > 0) _sb.Append(_ammoTxt).Append('\n');
            _sb.Append("Wrog: ").Append(_foe ? "TAK" : "nie").Append(_hold ? "  (auto wylaczone)" : "").Append('\n');
            if (CallOthers) _sb.Append("Wezwania odebrane: ").Append(_heard).Append(_heard > 0 ? ", ostatnie: " + _heardTxt : "").Append('\n');
            if (_near > 0 && (_st == St.Home || _st == St.Back || _st == St.Patrol)) _sb.Append("Ustepuje: ").Append(_near).Append(" maly statek obok\n");
            if (!Attached && _callTxt.Length > 0) _sb.Append(_callTxt).Append('\n');
            if (_t < _neutT) _sb.Append("Neutralni tez celem: jeszcze ").Append((_neutT - _t).ToString("0")).Append(" s\n");
            _sb.Append(DockRadioText()).Append("  [kanal ").Append(_dpCh).Append("]\n");
            if (_st == St.Dock && _dbg.Length > 0) _sb.Append(_dbg).Append('\n');
            string miss = (_rc == null ? "Remote Control, " : "") + (_con == null ? "connector, " : "") + (_offs.Count == 0 ? "AI Offensive, " : "") + (_moves.Count == 0 ? "AI Flight, " : "")
                + (_guns.Count == 0 ? "dzialko, " : "") + (_heads.Count == 0 ? "warhead, " : "") + (_ants.Count == 0 ? "antena, " : "");
            if (_aiBad) _sb.Append("Wlacz recznie AI Behavior w blokach AI\n");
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
