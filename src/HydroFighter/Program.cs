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
        // HydroFighter: the helper of a large hydrogen ship that a pilot flies and fights with himself (blueprint HydroFighterS_2).
        // Made from src/JumpFighter. Other here: ice is fuel and is kept aboard, the scanner is on a screen of the cockpit, the AI Offensive block
        // is kept from flying, no hydrogen flame into the port on the way in, and the script limits its own load (Load.cs).
        // On the command dok it flies to a free port of the base and docks; stop gives the controls back at once.
        // With nobody aboard it switches the AI Move block on, and the AI Defensive block runs away from enemies.
        // It names the blocks and sets them up at every start, looks after gas and power, shows a scanner and icons, calls the combat drones
        // to an enemy and the welder drone after the fight, and keeps a laser link to the base, with the radio short meanwhile.
        // In the port it takes uranium, ice, ammunition and parts from the containers of the base.
        // Commands: dok (wroc), stop, drony, ucieczka, laser, skaner, filtr, namierz, odswiez.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool AutoFlee = true;
        const double AwaySec = 10;                   // s with nobody aboard before the flee
        const float FleeAway = 2500;
        // Hit again and again, no enemy seen: the turrets take ALL neutrals
        static readonly bool NeutralOnHit = true;
        const double NeutralKeep = 60;               // s after the last hit
        const double DockMaxKm = 20;                 // km: farther away dok is refused
        const double Cruise = 100;                   // m/s
        const double BoostAcc = 0.3;                 // m/s2: below, the hydrogen thrusters help
        const double AttitudeSign = -1;              // 1 if the ship turns away
        static readonly int FoeLog = 20;             // enemies in the log
        static readonly bool AutoCall = true;
        const double ShellSpeed = 500, ShellFar = 2000; // m/s, m of artillery: from the game files, the API does not tell
        const double AimRange = 4000;                // m, command namierz
        static readonly bool Stealth = true;
        const float RadioRange = 3500;               // m without laser
        static readonly float BeaconRange = 0;       // m, 0 = off
        // Taken in the port. Copied into Custom Data of the blocks once; then those lines count
        const double UranDefault = 100;              // kg, each reactor
        const double IceDefault = 2500;              // kg, each O2/H2 generator
        const double IceStock = 150000;              // kg, each container with Lod=1
        const double GunDefault = 1000;              // magazines in each gun, or full
        const double BoxDefault = 70;                // container under each gun
        const double AmmoDefault = 50;               // of every kind, each with Ammo=1
        const string Parts = "SteelPlate=150,Construction=120,InteriorPlate=30,MetalGrid=30,LargeTube=12,SmallTube=30,Motor=12,Computer=20,Thrust=25"; // each with Czesci=1
        static readonly bool UnloadLoot = true;      // all else goes to the base, never ice and uranium
        const int IceBoxes = 2, AmmoBoxes = 2, PartBoxes = 3;
        static readonly bool NameBlocks = true;
        const string NamePrefix = "";                // "" = capitals and digits of the grid name
        static readonly bool SetTurrets = true;
        const double DoorSec = 10;                   // s, 0 = never
        static readonly bool StatusLights = true;
        static readonly bool CockpitScreens = true;
        const int ScrScan = 0, ScrFlight = 4, ScrEnergy = 1, ScrGas = 2; // -1 none, 0 top centre, 1 top left, 2 top right, 3 keyboard, 4, 5 bottom
        const int ScanKept = 10;                     // grids on the scanner
        const double ForgetMin = 10; // min unseen
        const double TellSec = 10;                   // s between reports to others
        const double CpuMs = 0.15;                   // ms per game tick, 0 = no limit
        // ----------------------
        const string BaseKey = "Baza", CallChannel = "PaoloDrone.foe";      // out of CONFIG: shorter in the clipboard
        // Not for the player: outside CONFIG tools/pbmin.py leaves the comments out and shortens the names.
        const double TurnSec = 15;                   // s before the port: there it turns connector first
        const double CorridorSpeed = 4;              // m/s in front of the port
        const double TouchSpeed = 0.2;               // m/s at contact
        const double Clearance = 10;                 // m between the sphere around the base and the hull
        const double H2Fill = 0.90, O2Fill = 0.90;   // the generators run below this
        const double CallEvery = 5, CallKeep = 30;   // s between two calls; s the range stays up
        const double EngOnPct = 0.20, EngOffPct = 0.40; // battery: hydrogen engine on below, off above
        const int MaxTries = 5;                      // failed approaches
        const double MaxPush = 0.9;                  // share of the thrust it uses
        const float CallRange = 5000;                // m, the radio during a call. All in range see the ship
        const double LaserFarM = 20000;              // m from the base: farther away no link
        const double RepairQuiet = 60;               // s without a fight before it calls the welder drone
        const float SensorMargin = 1;                // m beyond the hull: whoever it sees is aboard
        const double LowCharge = 0.30;               // red below, yellow below twice as much
        const double LowGas = 0.25, LeastGas = 0.05, LowUran = 1;     // share of the tanks, and below which the autopilot does not fly on hydrogen; kg
        const int LowShots = 5;                      // rounds of the big guns
        const float QuietRange = 200;                // m with it
        // Lines of Custom Data that say what a block is: Ammo=1. 0 = not this one.
        const string DockTag = "Dok", ScanKey = "Skaner", GunTag = "Dzialko", AmmoTag = "Ammo", IceTag = "Lod", PartTag = "Czesci";
        const double NeutralWait = 5;                // s without an enemy before a hit counts
        const double NeutralGap = 20;                // s between two hits at most
        const double PastFace = 1.5;                 // m past the face of the port, for its magnet
        const double QuietAfter = 3;                 // s of link before that
        const double QuietGiveUp = 10;               // s without an answer: radio back
        const double IceMin = 1;                     // kg that count as "there is ice"
        const double SupplySec = 10;                 // s until it asks again

        enum St { Idle, Docked, Home, Dock }
        static readonly string[] Names = { "PILOT", "W PORCIE", "LECI DO PORTU", "DOKUJE" };
        const double Kick = 0.3;               // m/s2, enough to get a standing ship moving
        const double Tau = 0.8, LaneTau = 0.4; // s, how fast a velocity error is worked off; the same close to the port
        const double NoPowerAt = 0.02;         // battery level that counts as empty
        const double FlyG = 0.5;               // m/s2 of gravity above which the autopilot does not fly
        const float Grip = 0.001f;             // the smallest override, see Drive

        St _st = St.Idle;
        double _time, _dt, _stT, _slowT = -9, _thrT, _flyT, _tau = Tau, _kickT;
        string _why = "", _panel = "", _hurtTxt = "", _dbg = "";       // _why: why the autopilot waits or has given up
        string _msg = "";                      // the answer to the last command, for MsgSec
        double _msgT;
        const double MsgSec = 15;
        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>(), _tmp = new List<IMyTerminalBlock>();     // _tmp: the blocks of this ship; the modules read it too
        readonly List<IMyThrust> _ion = new List<IMyThrust>(), _h2Thr = new List<IMyThrust>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();     // those that count now: all in the hands of the pilot; for the autopilot the ion ones, with _boost the hydrogen ones too
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyReactor> _reacs = new List<IMyReactor>();
        readonly List<IMyPowerProducer> _engs = new List<IMyPowerProducer>();   // hydrogen engines, without "Ignore"
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();     // without "Ignore"
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyJumpDrive> _jumps = new List<IMyJumpDrive>();
        readonly List<IMyLandingGear> _gears = new List<IMyLandingGear>();
        readonly List<IMyDoor> _doors = new List<IMyDoor>();
        double _doorT;
        readonly List<IMyInteriorLight> _lights = new List<IMyInteriorLight>();
        static readonly Color[] Moods = { new Color(50, 220, 90), new Color(60, 160, 255), new Color(255, 200, 30), new Color(255, 110, 0), new Color(255, 30, 20), Color.White };
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<bool> _big = new List<bool>();      // of each gun
        readonly List<IMyDefensiveCombatBlock> _defs = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyOffensiveCombatBlock> _offs = new List<IMyOffensiveCombatBlock>();
        readonly List<IMyTurretControlBlock> _ctcs = new List<IMyTurretControlBlock>();     // custom turret controllers: eyes of the scanner, set by the player
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<IMyShipController> _seats = new List<IMyShipController>();       // cockpits, seats and the Remote Control
        readonly List<IMyCryoChamber> _cryos = new List<IMyCryoChamber>();
        readonly List<MyItemType> _types = new List<MyItemType>();
        readonly List<HashSet<string>> _shells = new List<HashSet<string>>();   // of each gun: the ammunition it takes; empty = the game did not say
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly List<int> _side6 = new List<int>();       // of each thruster of _thr: which way it pushes
        readonly List<float> _set = new List<float>();     // of each thruster of _thr: the override it has
        readonly Vector3D[] _dir = new Vector3D[6];
        readonly double[] _force = new double[6], _push = new double[7];      // _push[6] is always 0: the thrusters that are to rest
        readonly StringBuilder _sb = new StringBuilder();
        IMyRemoteControl _rc;
        IMyShipController _pit;                // the cockpit; without one, or while it is broken, the Remote Control. The modules measure the ship by it
        IMyShipController _cab;                // the cockpit itself, null = the ship has none
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();     // all of them, for the modules
        IMyShipConnector _con;                 // the one that counts now: locked to a port, otherwise _dock
        IMyShipConnector _dock;                // the one the autopilot docks with
        IMyTextSurface _scr;
        Vector3D _p, _v, _n, _g, _fall, _wish, _ball, _ballV, _upLocal = Vector3D.Up, _seatUp = Vector3D.Up;
        double _mass = 1000, _massT, _acc, _charge, _ballR, _hull, _face = 1.25, _magT = -1, _missT, _stallT, _ballT, _offT, _cantT = -1, _bestD = 1e9, _grav, _jump = -1;
        float _gx = float.NaN, _gy, _gz;
        int _gyroOk, _broke, _hurt, _ammo, _shots, _tries;       // _broke: thrusters and gyros that do not work any more; _shots: the part of _ammo that the big guns take
        long _seatPort;
        bool _weak, _boost, _ballKnown, _back, _lined, _was, _nearPort;
        readonly List<Vector3I> _cells = new List<Vector3I>();     // the blocks of the grid, for the damage
        bool _cellsDue = true;
        double _hitT = -1e9;       // when the ship was last damaged
        double _foeT = -1e9;       // when an enemy was last seen
        readonly List<float> _had = new List<float>();     // what each of _cells had left at the last look
        int _hullNo, _hit0;          // looks so far; the one at which the blow before began
        double _neutT = -1e9;      // when it was last hit again and again with no enemy in sight
        double _blowT = -1e9;      // the last hit of that series; an enemy in sight or a port ends it
        bool _neut, _neutDue;      // the turrets take neutrals; not all of them have been told
        double _h2Fly, _h2 = -1, _o2 = -1;       // mean fill 0..1 of the working hydrogen and oxygen tanks, -1 = no such tank
        double _ice, _uran;              // kg in all inventories of the ship
        bool _engOn, _engDead;           // the script wants the hydrogen engine; it wants one, and none can run or no fuel is left for it
        bool _engRun;                    // one works
        bool _sensOk;                    // a sensor that works, looked at once a second
        bool _reacOn;                    // a reactor gives power
        double _engT;                    // when a dead engine may be switched again
        bool _engSeen;                   // the engines have been looked at once since the script started
        bool _sits;                      // somebody is seated, looked at once a second
        bool _tail;                      // on the way to the port it has begun to turn the connector to it

        public Program()
        {
            // The queue of messages to this block is one for all: DockRadioTick reads it and asks Net.cs first.
            // HelpHear is not added here: Service.cs does it, and twice would answer the drone twice.
            _dpOther = NetHear;
            _netOn += LaserHear; _netOn += ShareHear;
            _callL = IGC.RegisterBroadcastListener(CallChannel);
            _scanKeep = ForgetMin * 60; _scanMax = ScanKept; _scanMore = DrawDock; ScanRanges = new double[] { 250, 500, 1000, 2000, 5000, 10000 };
            _gsQuiet = true;                   // the range of the antennas is set by Radio() alone
            _ldMax = CpuMs; LoadRead(Me.CustomData);
            Find();
            St saved = Load();
            ReadBase();
            Setup();
            DockRadioStart(_con, false);       // the antennas are the business of Radio()
            Measure();
            Enter(Attached ? St.Docked : saved == St.Home || saved == St.Dock ? St.Home : St.Idle);
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // The state, what the radio of the port knows, the port it has stood in and how it was turned there, the switches (laser off 1, flee off 2),
        // the place of the base, who holds the other end of the laser, gravity and mass (Halt has nobody to ask for them). The id at the end: a ship pasted from a blueprint is another one.
        public void Save()
        {
            Vector3D b = BallNow();
            Storage = (int)_st + "|" + DockRadioSave() + "|" + _seatPort + "|" + Math.Round(_seatUp.X * 1e4) + "|" + Math.Round(_seatUp.Y * 1e4) + "|" + Math.Round(_seatUp.Z * 1e4) + "|" + ((_laserOff ? 1 : 0) + (_fleeOn ? 0 : 2))
                + "|" + (_ballKnown ? Math.Round(b.X) + "|" + Math.Round(b.Y) + "|" + Math.Round(b.Z) + "|" + Math.Round(_ballR) : "|||") + "|" + _llPeer
                + "|" + Math.Round(_fall.X * 1e4) + "|" + Math.Round(_fall.Y * 1e4) + "|" + Math.Round(_fall.Z * 1e4) + "|" + Math.Round(_mass) + "@" + Me.EntityId;
        }

        Vector3D _noted;       // the place of the base as it stands in Custom Data
        bool _notedOk;
        Vector3D _dok;         // the port it stood in last, the line Dok=x;y;z of Custom Data
        bool _dokOk;
        double _noteT;

        // Custom Data knows the base: newer than Storage, which the game writes only when it saves.
        void ReadBase()
        {
            foreach (var line in Me.CustomData.Split('\n'))
            {
                var t = line.Trim();
                double r = 0;
                Vector3D at;
                if (t.StartsWith(DockTag + "=") && LaserVec(t.Substring(DockTag.Length + 1).Replace(';', ','), out at)) { _dok = at; _dokOk = true; }
                if (_notedOk || !t.StartsWith(BaseKey + "=")) continue;
                var f = t.Substring(BaseKey.Length + 1).Split(';');
                // A line that cannot be read: the next one may.
                if (f.Length < 3 || !LaserVec(f[0] + "," + f[1] + "," + f[2], out at)) continue;
                if (f.Length > 3) NetNum(f[3], out r);
                _noted = at; _notedOk = true;
                _ball = _noted; _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
                if (r > 0) _ballR = r; else if (_ballR <= 0) _ballR = 100;
                // Her laser antennas: aimed at before she is heard.
                for (int i = 4; i < f.Length && _llAt.Count < 4; i++) if (LaserVec(f[i], out at)) _llAt.Add(at);
                _llAt.RemoveAll(Far);
                _antsNoted = Ants();
            }
        }

        // The base answered: her place into Custom Data, when it is new by 200 m and not more often than every 30 s.
        string _antsNoted = "";                // as in that line
        // The antennas of the base for the line. Not those of another base, or of a place she has left.
        string Ants()
        {
            string t = "";
            foreach (var a in _llAt) if (!Far(a)) t += ";" + Math.Round(a.X) + "," + Math.Round(a.Y) + "," + Math.Round(a.Z);
            return t;
        }
        bool Far(Vector3D a) { return Vector3D.Distance(a, _ball) > _ballR + 50; }
        void NoteBase(bool now = false)
        {
            // Not aimed at any more; what a base has told over the laser channel herself stays.
            if (_llPeer == 0 || _netT - _llGot > LaserLose) _llAt.RemoveAll(Far);
            string ants = Ants();
            if (!now && (_time < _noteT || _notedOk && Vector3D.DistanceSquared(_ball, _noted) < 200 * 200 && ants == _antsNoted)) return;
            _antsNoted = ants;
            _noteT = _time + 30; _noted = _ball; _notedOk = true;
            Note(BaseKey, Three(_ball) + ";" + Math.Round(_ballR).ToString("0") + ants);
        }

        static string Three(Vector3D v) { return Math.Round(v.X).ToString("0") + ";" + Math.Round(v.Y).ToString("0") + ";" + Math.Round(v.Z).ToString("0"); }

        // The line key=text of the Custom Data of this block; the other lines stay.
        void Note(string key, string text)
        {
            key += "="; text = key + text;
            var lines = new List<string>(Me.CustomData.Split('\n'));
            int i = lines.FindIndex(x => x.Trim().StartsWith(key));
            if (i < 0 && lines.Count == 1 && lines[0].Trim().Length == 0) i = 0;
            if (i < 0) lines.Add(text); else lines[i] = text;
            text = string.Join("\n", lines);
            if (text != Me.CustomData) Me.CustomData = text;
        }

        double _moorT;
        // Once a minute in the port: where this base is, whatever was known before, and her laser antennas (the game links only within 10 m of one). For dok and the laser, when she is not heard.
        void Moor()
        {
            var port = _con.OtherConnector;
            if (port == null) return;
            _moorT = _time + 60;
            var hull = port.CubeGrid.WorldVolume;
            // What this port tells of the base just now is better.
            if (!DockHasPort || _dpPort != Mate()) { _ball = hull.Center; _ballR = hull.Radius; _ballV = _v; _ballT = _time; _ballKnown = true; }
            var l = new List<IMyLaserAntenna>();
            GridTerminalSystem.GetBlocksOfType(l, a => a.IsSameConstructAs(port) && !Ignored(a));
            _llAt.Clear(); _llVel = Vector3D.Zero;
            foreach (var a in l) if (_llAt.Count < 4) _llAt.Add(a.GetPosition());
            NoteBase(true);
            _dok = port.GetPosition(); _dokOk = true;
            Note(DockTag, Three(_dok));
        }

        St Load()
        {
            var s = (Storage ?? "").Split('@');
            long id; int st, bits; double x, y, z;
            if (s.Length != 2 || !long.TryParse(s[1], out id) || id != Me.EntityId) return St.Idle;
            var f = s[0].Split('|');
            if (f.Length != 16 || !int.TryParse(f[0], out st) || st < 0 || st > (int)St.Dock) return St.Idle;
            DockRadioLoad(f[1]);
            // Compiled anew in the port, maybe before the base heard that the link is free: told again.
            if (Attached) long.TryParse(f[11], out _llPeer);
            if (long.TryParse(f[2], out _seatPort) && double.TryParse(f[3], out x) && double.TryParse(f[4], out y) && double.TryParse(f[5], out z) && x * x + y * y + z * z > 1)
                _seatUp = Vector3D.Normalize(new Vector3D(x, y, z));
            else _seatPort = 0;
            if (int.TryParse(f[6], out bits)) { _laserOff = (bits & 1) != 0; _fleeOn = (bits & 2) == 0; }
            if (double.TryParse(f[7], out x) && double.TryParse(f[8], out y) && double.TryParse(f[9], out z) && double.TryParse(f[10], out _ballR))
            {
                // Where the base was: enough to fly back into her radio range.
                _ball = new Vector3D(x, y, z); _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
            }
            double kg;
            if (double.TryParse(f[12], out x) && double.TryParse(f[13], out y) && double.TryParse(f[14], out z) && double.TryParse(f[15], out kg) && kg > 1)
            {
                _fall = new Vector3D(x, y, z) / 1e4; _grav = _fall.Length(); _mass = kg;
            }
            return (St)st;
        }

        // ---------- blocks ----------

        void Find()
        {
            _tmp.Clear(); _cons.Clear(); _ion.Clear(); _h2Thr.Clear(); _gyros.Clear(); _bats.Clear(); _ants.Clear(); _guns.Clear(); _defs.Clear(); _offs.Clear(); _ctcs.Clear(); _moves.Clear(); _lights.Clear(); _big.Clear(); _doors.Clear();
            _reacs.Clear(); _engs.Clear(); _gens.Clear(); _tanks.Clear(); _jumps.Clear(); _gears.Clear();
            _seats.Clear(); _cryos.Clear(); ScanClear();
            _rc = null; _pit = null; _con = _dock = null; _thrT = 0;
            GridTerminalSystem.GetBlocks(_all);
            double kg = 0;
            foreach (var b in _all)
            {
                if (!b.IsSameConstructAs(Me)) continue;      // skips the base behind the connector
                _tmp.Add(b); kg += b.Mass;
                bool ignore = Ignored(b);
                // A cryo chamber is a cockpit for the game, but who lies in it is absent.
                if (b is IMyCryoChamber) _cryos.Add((IMyCryoChamber)b);
                else if (b is IMyShipController) _seats.Add((IMyShipController)b);
                ScanTake(b);
                if (_scan == null && b is IMyTextPanel && !ignore && Flag(b, ScanKey) > 0) _scan = (IMyTextPanel)b;
                if (b is IMyThrust) (Hydrogen(b) ? _h2Thr : _ion).Add((IMyThrust)b);
                else if (b is IMyPowerProducer && b.BlockDefinition.TypeIdString.Contains("HydrogenEngine")) { if (!ignore) _engs.Add((IMyPowerProducer)b); }
                else if (b is IMyUserControllableGun) { if (!ignore) _guns.Add((IMyUserControllableGun)b); }
                else if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                else if (b is IMyCockpit) { if (_pit == null && ((IMyCockpit)b).CanControlShip) _pit = (IMyCockpit)b; }
                else if (Take(b, _gyros) || Take(b, _bats) || Take(b, _reacs) || Take(b, _tanks) || Take(b, _jumps) || Take(b, _gears) || Take(b, _cons) || Take(b, _defs) || Take(b, _offs) || Take(b, _moves)) { }
                else if (!ignore && (Take(b, _gens) || Take(b, _ctcs) || Take(b, _ants) || Take(b, _lights) || Take(b, _doors))) { }
            }
            _cab = _pit;
            if (_pit == null) _pit = _rc;
            // The connector of the autopilot: marked, or the one that looks back most.
            double most = -9;
            foreach (var x in _cons)
            {
                int own = Flag(x, DockTag);
                if (own == 0) continue;
                double back = own > 0 ? 9 : _pit != null ? Vector3D.Dot(x.WorldMatrix.Forward, _pit.WorldMatrix.Backward) : 0;
                if (back > most) { most = back; _dock = x; }
            }
            _con = _dock;
            foreach (var q in _cons) if (Joined(q)) _con = q;
            Face();
            _huds.Clear(); _scanCab = null;
            var p = _cab as IMyTextSurfaceProvider;
            if (CockpitScreens && p != null && !Ignored(_cab) && ScrScan >= 0 && ScrScan < p.SurfaceCount) _scanCab = p.GetSurface(ScrScan);
            for (int k = 0; CockpitScreens && p != null && !Ignored(_cab) && k < 3; k++)
                if (_hudNo[k] >= 0 && _hudNo[k] < p.SurfaceCount) _huds.Add(new KeyValuePair<int, IMyTextSurface>(k, p.GetSurface(_hudNo[k])));
            LaserSetup(_tmp.FindAll(b => !Ignored(b)));
            _storeOld = true; _storeT = 0;
            _all.Clear();
            // Until it is weighed in flight: the blocks with a terminal, and a guess for the armour.
            _mass = Math.Max(100, kg * 1.2);
            Pick(true);
            _shells.Clear();
            foreach (var z in _guns)
            {
                var set = new HashSet<string>();
                _types.Clear(); z.GetInventory().GetAcceptedItems(_types);
                foreach (var y in _types) set.Add(y.SubtypeId);
                _shells.Add(set);
                _big.Add(!(z is IMyLargeGatlingTurret || z is IMyLargeInteriorTurret || z is IMySmallGatlingGun));
            }
            if (!_big.Contains(true)) for (int i = 0; i < _big.Count; i++) _big[i] = true;
        }

        static bool Hydrogen(IMyTerminalBlock b) { return b.BlockDefinition.SubtypeId.Contains("Hydrogen"); }

        // The thrusters that count from here on.
        void Pick(bool all)
        {
            _boost = all;
            _thr.Clear(); _thr.AddRange(_ion); if (all) _thr.AddRange(_h2Thr);
            _thrT = 0; _set.Clear();
        }

        // For the autopilot: the ion ones, and the hydrogen ones when those are too weak. Without a Helm (Halt) down to the last of the gas.
        void Choose()
        {
            Pick(false); Measure(); Gas();
            if ((_weak || _acc < BoostAcc) && _h2Thr.Count > 0 && _h2Fly > (Helm == null ? 0 : _weak ? LeastGas : LowGas)) { Pick(true); Measure(); }
        }

        void Face() { if (_con != null) _face = _con.CubeGrid.GridSize * (_con.Max - _con.Min + 1).AbsMax() / 2.0; }

        // Locked to a port by hand with another connector: that one counts, until it lets go.
        void Swap()
        {
            if (Attached) return;
            var c = _dock;
            foreach (var x in _cons) if (Joined(x)) c = x;
            if (c == _con) return;
            _con = c; Face();
            DockRadioStart(_con, false);
        }

        // Runs on every start and on the command odswiez: names the blocks and sets them up, whatever the blueprint or the player left in them.
        // start = false: somebody may be flying with his lights on and a course set.
        void Setup(bool start = true)
        {
            _aiBad = "";
            // No panel is marked as the scanner: a transparent LCD is, or else any other.
            for (int i = 0; _scan == null && i < _tmp.Count * 2; i++)
            {
                var b = _tmp[i % _tmp.Count];
                if (b is IMyTextPanel && (i >= _tmp.Count || b.BlockDefinition.SubtypeId.Contains("TransparentLCD")) && !Ignored(b) && Flag(b, ScanKey) < 0) { Mark(b, ScanKey); _scan = (IMyTextPanel)b; }
            }
            Rename();
            foreach (var b in _tmp)
            {
                if (Ignored(b)) continue;
                if (b.ShowOnHUD) b.ShowOnHUD = false;
                var beacon = b as IMyBeacon;
                if (beacon != null) { beacon.Enabled = BeaconRange > 0; if (BeaconRange > 0) beacon.Radius = BeaconRange; }
                if (SetTurrets && b is IMyLargeTurretBase) Turret((IMyLargeTurretBase)b);
                if (b is IMySensorBlock) Sensor((IMySensorBlock)b);
                // Off in every new camera, and it costs power: only for a scanner that is there.
                if ((_scan != null || _scanCab != null) && b is IMyCameraBlock) ((IMyCameraBlock)b).EnableRaycast = true;
                if (start && b is IMyReflectorLight) ((IMyReflectorLight)b).Enabled = false;
            }
            foreach (var x in _bats) x.Enabled = true;
            foreach (var t in _tanks) if (!Ignored(t)) t.Enabled = true;
            foreach (var j in _jumps) if (!Ignored(j)) j.Enabled = j.Recharge = true;
            foreach (var q in _gyros) q.GyroPower = 1;
            foreach (var z in _cons) { z.Enabled = true; z.ThrowOut = z.CollectAll = false; }
            Radio();
            if (start && _rc != null) _rc.SetAutoPilotEnabled(false);
            foreach (var y in _defs) Defence(y);
            foreach (var u in _moves)
                if (!Ignored(u)) { u.CollisionAvoidance = true; if (u.GetProperty(BehaviorId) == null) Bad(NoBehavior); }
            if (start) Move(false); else Calm();
            Wants();
            _scr = Me.SurfaceCount > 0 ? Me.GetSurface(0) : null;
            if (_scr != null) { _scr.ContentType = ContentType.TEXT_AND_IMAGE; _scr.FontSize = 1.1f; _scr.Alignment = TextAlignment.LEFT; }
        }

        // Runs away from the enemy it sees, by itself, as soon as the AI Move block is on. It is on always: it also locks enemies far beyond the reach of the turrets.
        // The mode and the distance are only in the terminal, not in the API. A server with another version of the game must not stop the script here.
        void Defence(IMyDefensiveCombatBlock d)
        {
            if (Ignored(d)) return;
            d.Enabled = true;
            // Each by itself: one that this version of the game does not know must not keep the others from being set.
            foreach (var set in new Action[]
            {
                () => d.FleeTrigger = FleeTrigger.Always,
                () => d.LockTarget = true,
                () => d.SetValue<long>("FleeMode", 0),           // 0 = away from the target, 1 = to a GPS or a beacon
                () => d.SetValueFloat("FleeDistance", FleeAway),
                () => d.SetValueBool("EvasiveManeuvers", true),
                () =>
                {
                    // Neutral ships are no enemies: it would run from every trader.
                    var q = d.SearchEnemyComponent;
                    if (q != null && (q.TargetingLockOptions & MyGridTargetingRelationFiltering.Neutral) != 0) q.TargetingLockOptions &= ~MyGridTargetingRelationFiltering.Neutral;
                }
            })
                try { set(); } catch (Exception e) { Bad("AI Defensive: ustaw recznie ucieczke (" + e.Message + ")"); }
            Behave(d, true);
        }
        const string BehaviorId = "ActivateBehavior", NoBehavior = "Wlacz recznie AI Behavior w blokach AI";
        void Bad(string t) { if (!_aiBad.Contains(t)) _aiBad += (_aiBad.Length > 0 ? "\n" : "") + t; }
        string _aiBad = "";                    // what the player has to set by himself

        // The switch "AI Behavior" of an AI block: the API has no property for it.
        void Behave(IMyTerminalBlock b, bool on)
        {
            try { if (b.GetValueBool(BehaviorId) != on) b.SetValueBool(BehaviorId, on); }
            catch (Exception) { Bad(NoBehavior); }
        }

        void Turret(IMyLargeTurretBase t)
        {
            // Artillery and assault turrets for ships, the small ones for what comes near.
            bool big = !(t is IMyLargeGatlingTurret || t is IMyLargeInteriorTurret);
            try
            {
                t.Enabled = t.TargetEnemies = t.TargetSmallGrids = true;       // small grids for all: the turrets are how an enemy is found
                t.TargetNeutrals = _neut; t.Shoot = false;       // a salvo may have been cut off by a recompile
                t.TargetLargeGrids = t.TargetStations = big;
                t.TargetMissiles = t.TargetCharacters = !big;
                t.TargetMeteors = t is IMyLargeGatlingTurret;
                t.Range = t.GetProperty("Range").As<float>().GetMaximum(t);
            }
            catch (Exception e) { Bad("Wiezyczki: ustaw recznie zasieg i cele (" + e.Message + ")"); }
        }

        // The whole hull and hardly more: whoever it sees is aboard.
        void Sensor(IMySensorBlock z)
        {
            z.Enabled = z.DetectPlayers = z.DetectOwner = z.DetectFriendly = z.DetectEnemy = true;
            z.DetectAsteroids = z.DetectFloatingObjects = false;
            z.FrontExtend = Reach(z, 0); z.BackExtend = Reach(z, 1); z.LeftExtend = Reach(z, 2); z.RightExtend = Reach(z, 3); z.TopExtend = Reach(z, 4); z.BottomExtend = Reach(z, 5);
        }

        // m from the sensor to the end of the grid on one side of it, with the margin.
        // side: the number of a Base6Directions.Direction.
        float Reach(IMySensorBlock z, int side)
        {
            var d = Base6Directions.GetIntVector(z.Orientation.TransformDirection((Base6Directions.Direction)side));
            var g = z.CubeGrid;
            var far = (d.X + d.Y + d.Z > 0 ? g.Max : g.Min) - z.Position;
            return Math.Min(z.MaxRange, (far.X * d.X + far.Y * d.Y + far.Z * d.Z + 0.5f) * g.GridSize + SensorMargin);
        }

        // ---------- names ----------

        // prefix.what side number. A name that starts with the prefix stays: the player may rename any block and it is kept. Marks and "Ignore" stay too.
        void Rename()
        {
            string pre = NamePrefix.Length > 0 ? NamePrefix : Short(Me.CubeGrid.CustomName);
            if (!NameBlocks || _pit == null) return;
            if (pre.Length == 0) { Bad("Nazwa siatki bez wielkich liter i cyfr: bloki bez nazw"); return; }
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
            if (b is IMyThrust) now = (Hydrogen(b) ? "Thruster H2 " : "Thruster Ion ") + SideOf(m.Backward);     // the way it pushes the ship
            else if (b is IMyLargeTurretBase) now = (b is IMyLargeGatlingTurret ? "Gatling " : b is IMyLargeInteriorTurret ? "Interior " : b.BlockDefinition.SubtypeId.Contains("MediumCalibre") ? "Assault " : b.BlockDefinition.SubtypeId.Contains("LargeCalibre") ? "Artillery " : "Turret ") + SideOf(m.Up);
            else if (b is IMyCameraBlock) now = "Camera " + way;
            else if (b is IMyShipConnector) now = "Connector " + way;
            else if (b == Me) now = "PB";
            return now + mark;
        }

        // The side of the ship a direction of the world points to, seen from the cockpit.
        string SideOf(Vector3D d)
        {
            var m = _pit.WorldMatrix;
            double f = Vector3D.Dot(d, m.Forward), u = Vector3D.Dot(d, m.Up);
            return Math.Abs(f) > 0.7 ? f > 0 ? "Front" : "Back" : Math.Abs(u) > 0.7 ? u > 0 ? "Up" : "Down" : Vector3D.Dot(d, m.Right) > 0 ? "Right" : "Left";
        }

        // The new blocks, set as the state wants them. State, place of the base and the measured mass stay. The command odswiez, and Service.cs
        // when the drone has put a lost block back: on no clock.
        void Refresh()
        {
            double mass = _mass;
            bool all = _boost;
            Find();
            _mass = mass;
            Pick(all);
            Setup(false);
            _cellsDue = true;                  // blocks more or less are no hit
            DockRadioStart(_con, false);
            Charging();
            if (_st == St.Docked) Park();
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

        // Locked to a port: a station, or a ship at least as big as this one. Something small that hangs on a connector is cargo: the ship flies with it.
        bool Joined(IMyShipConnector c)
        {
            if (c == null || !Ours(c) || c.Status != Locked) return false;
            var o = c.OtherConnector;
            return o == null || o.CubeGrid.IsStatic || o.CubeGrid.WorldVolume.Radius >= Me.CubeGrid.WorldVolume.Radius;
        }

        bool Attached { get { return Joined(_con); } }
        bool Flying { get { return _st == St.Home || _st == St.Dock; } }       // the autopilot has the controls

        // The connector of the base it is locked to, 0 = none.
        long Mate() { return Attached && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0; }

        // In the port the blocks are switched off on purpose; in flight a second after the start they have to run.
        bool Usable(IMyTerminalBlock b) { return Ok(b) && (_st == St.Docked || _time - _flyT < 1 || b.IsWorking); }

        // Where the ship's axes, speed and mass come from, null = both are gone.
        IMyShipController Helm { get { return Ok(_rc) ? _rc : Ok(_pit) ? _pit : null; } }

        void Say(string t) { _msg = t; _msgT = _time; }

        // ---------- nobody aboard: the flee ----------

        bool _fleeOn = AutoFlee, _moveOn, _fled;       // _moveOn: the script has switched the Move block on; _fled: it flew a flee at the last look
        double _seenT;                         // when somebody was last known to be aboard, or nobody could tell

        // Somebody controls a cockpit. Asked of damaged ones too. Turrets and the Remote Control as well: the game takes the cockpit
        // from a pilot while he looks through one of them, and he is aboard all the same.
        bool Seated()
        {
            foreach (var x in _seats) if (Ours(x) && x.IsUnderControl) return true;
            foreach (var q in _turrets) if (Ours(q) && q.IsUnderControl) return true;
            return false;
        }

        // Once a second. Without a working sensor nobody knows who is aboard, so no flee begins. One that is shot off does not stop a flee that is under way.
        void Aboard()
        {
            bool here = Seated(), other = here != _sits;
            _sits = here;
            if (other && _st == St.Docked) Park();
            _sensOk = false;
            foreach (var z in _sens)
            {
                if (!Ok(z) || !z.IsWorking) continue;
                _sensOk |= z.DetectPlayers && z.DetectOwner;
                _sensed.Clear(); z.DetectedEntities(_sensed);
                foreach (var x in _sensed)
                    if (x.Type == Human && x.Relationship != Enemy && !InCryo(x.Position)) here = true;
            }
            _fled = _moveOn && Fleeing() && (_sensOk || _fled);
            if (here || !_sensOk && !_fled) _seenT = _time;
        }

        // In the axes of the block: its cells and half a metre.
        bool InCryo(Vector3D at)
        {
            foreach (var c in _cryos)
            {
                if (!Ours(c)) continue;
                var g = c.CubeGrid;
                Vector3D d = Vector3D.TransformNormal(at - c.GetPosition(), MatrixD.Transpose(g.WorldMatrix)), half = (Vector3D)(c.Max - c.Min + Vector3I.One) * (g.GridSize * 0.5) + 0.5;
                if (Math.Abs(d.X) <= half.X && Math.Abs(d.Y) <= half.Y && Math.Abs(d.Z) <= half.Z) return true;
            }
            return false;
        }

        // What holds the ship, "" = it is free. Anything on a connector counts here.
        string Held()
        {
            foreach (var x in _cons) if (Ours(x) && x.Status == Locked) return "konektor polaczony";
            foreach (var q in _gears) if (Ours(q) && q.IsLocked) return "podwozie zaczepione";
            return "";
        }

        // In every run: whoever sits down has the controls in the next one.
        void Flee()
        {
            bool want = _fleeOn && _st == St.Idle && _time - _seenT >= AwaySec && !Seated() && Held().Length == 0;
            if (want != _moveOn) { Move(want); return; }
            // Switched off by somebody or by the server while it waits: on again.
            if (want && _time >= _aiT)
            {
                _aiT = _time + 1;
                Calm();                        // one that was broken when the flee began
                foreach (var x in _defs) if (Idle(x)) { x.Enabled = true; Behave(x, true); }
                foreach (var q in _moves) if (Idle(q)) { Move(true); break; }
            }
            // One switched on by hand for a route is left alone, until the Defensive block uses it to run with the pilot aboard.
            if (!want && DefFlees()) foreach (var z in _moves) if (Ours(z) && z.Enabled && !Ignored(z)) { Move(false); return; }
        }

        double _aiT;
        // An AI block of the script that is off, or its behavior is.
        bool Idle(IMyFunctionalBlock b)
        {
            if (!Ok(b) || Ignored(b)) return false;
            return !b.Enabled || b.GetProperty(BehaviorId) != null && !b.GetValueBool(BehaviorId);
        }

        // It works and its behavior is known to be on.
        bool Acts(IMyTerminalBlock b) { return Ok(b) && b.IsWorking && b.GetProperty(BehaviorId) != null && b.GetValueBool(BehaviorId); }

        // The AI Offensive block would fly at the enemy with the same Move block the flee needs. The pilot may switch its behavior on by hand until the next flee.
        void Calm() { foreach (var o in _offs) if (Ok(o) && !Ignored(o)) Behave(o, false); }

        void Move(bool on)
        {
            _moveOn = on;
            Calm();
            foreach (var m in _moves)
            {
                if (!Ours(m) || Ignored(m)) continue;
                if (on) m.AlignToPGravity = _grav > FlyG;      // a tilted ship falls
                else Behave(m, false);
                m.Enabled = on;
                if (on) Behave(m, true);
            }
            var h = Helm;
            if (h != null) h.DampenersOverride = true;
        }

        bool DefFlees()
        {
            foreach (var x in _defs) if (Ours(x) && x.IsWorking && x.IsFleeing) return true;
            return false;
        }

        // A Move block flies the ship now.
        bool Fleeing()
        {
            foreach (var x in _moves) if (Ours(x) && x.IsWorking && (x.IsAutoPilotEnabled && x.CurrentWaypoint != null || DefFlees())) return true;
            return false;
        }

        string FleeText()
        {
            string held = Held();
            return Fleeing() ? "LECI" : !_fleeOn ? "wylaczona komenda" : !_defs.Exists(d => Acts(d)) ? "nie, blok Defensive nie dziala" : !_moves.Exists(m => Ok(m)) ? "nie, blok Move nie dziala"
                : !_sensOk ? "nie, brak dzialajacego sensora" : held.Length > 0 ? "nie, " + held : _moveOn ? _moves.Exists(m => Acts(m)) ? "gotowa" : "nie, blok Move nie pracuje" : "czeka, az nikogo nie bedzie";
        }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            // An error stops the script: it must not leave thrusters and gyros overridden, nor a Move block that flies.
            try { Run(argument); }
            catch (Exception)
            {
                // Each by itself: the block that caused it may do it again. Without the dampeners she would fly on for good.
                foreach (var a in new Action[] { () => Release(true), () => Move(false), () => Helm.DampenersOverride = true }) try { a(); } catch (Exception) { }
                throw;
            }
        }

        double _tickT = -1, _hullT = -9;       // when Lights and Talk ran last; the walk over the hull
        bool _hullDue, _fresh = true;
        int _slot;                             // whose turn it is: scanner, screen, ray
        string _echo = "";

        void Run(string argument)
        {
            LoadMeter();
            _dt += Runtime.TimeSinceLastRun.TotalSeconds;
            // Too dear for the server: this run is left out, its time goes to the next one. Never on the way into a port, with a command, or when the ship was let go or somebody sat down or got up.
            if (_st != St.Dock && _salvo == null && Attached == _was && Seated() == _sits && string.IsNullOrWhiteSpace(argument) && LoadRest(Flying ? 20 : _st == St.Docked && !_sits ? LoadIdle : 30)) { Echo(_echo); return; }
            _time += _dt; _run++;
            Swap();
            // Just let go of the port: the measured mass is still that of both ships.
            bool held = Attached;
            // And what it lost in the port is no hit in flight: measured from here on.
            if (_was != held) { _massT = held ? 0 : _time + 0.2; _had.Clear(); }
            _was = held;
            Neutrals();
            bool sec = _time - _slowT >= 1 || _massT > 0 && _time >= _massT;
            if (sec) { _slowT = _time; Slow(); if (_st != St.Docked || _time - _hullT > 2.5) _hullDue = true; }
            // The walk over the hull not in the run of the inventories, unless every run is that one.
            if (_hullDue && (!sec || Runtime.UpdateFrequency == UpdateFrequency.Update100)) { _hullDue = false; _hullT = _time; Hull(); }
            // In the lane of a port there are 60 runs a second: what needs no more than ten waits for its turn. Never the flying.
            bool tick = sec || _time - _tickT > 0.09;
            Measure();
            if (sec) Aboard();
            if (DoorSec > 0 && _time >= _doorT)
            {
                _doorT = _time + DoorSec;
                foreach (var x in _doors) if (Ours(x) && x.Status == DoorStatus.Open) x.CloseDoor();
            }
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower().Replace('\u00f3', 'o').Replace('\u015b', 's').Replace('\u017c', 'z').Replace('\u0107', 'c'));     // typed with Polish letters
            bool lane = _st == St.Dock;
            DockRadioTick(lane || _st == St.Home && _nearPort, lane, !Attached && _seatPort != 0 && _dpPort == _seatPort);
            // The time and the place of the answer itself: the same answer read again a second later is not newer.
            // In a port only that one: another base may answer too.
            if (DockHasPort && (!Attached || _dpPort == Mate())) { _ball = _dpMsg.Item4; _ballV = _dpMsg.Item2 + _dpMsg.Item3.Cross(_dpMsg.Item4 - _dpMsg.Item1.Translation); _ballR = _dpMsg.Item5; _ballT = _time - DockAge; _ballKnown = true; NoteBase(); }
            if (sec && Attached && _time >= _moorT) Moor();
            PinTake();
            _tau = Tau;
            if (Flying && (_halt || Helm == null)) Halt();
            else { if (Flying) Watch(); Step(); }
            Flee();
            Magnet();
            tick |= _st != St.Dock;
            if (tick) { _tickT = _time; Lights(); Point(); Salvo(); Talk(sec); }     // after Step: by the state it is in now
            else _netT += _dt;                     // the clock of Net.cs, which Talk moves on
            // In a run that does not look around (Foes) one of three: a frame of the scanner, a screen of the cockpit, a ray. Nobody seated: no picture.
            if (!sec)
            {
                // By turns: with runs left out there may be one such run in a second, and the first would take them all.
                _slot++;
                for (int i = 0; i < 3; i++)
                {
                    int k = (_slot + i) % 3;
                    if (k == 0 && _sits && _time >= _drawT) Frame(); else if (k == 2 && (_sits || !Attached)) RayTick(); else if (k != 1 || !Screen()) continue;
                    break;
                }
            }
            if (sec)
            {
                Power();
                Supply();
                Tell();
                // Compiled anew on the way: only now gas and mass are known, so the thrusters are chosen again.
                if (_fresh) { _fresh = false; if (_st == St.Home && !_halt) Enter(St.Home); }
            }
            // In every run: the game wipes what the last one wrote.
            if (tick) _echo = _panel + "\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount + "\n" + LoadText();
            Echo(_echo);
            _dt = 0;
            // Close to the port the place of a moving port must not be old. At rest slowly, but not with a drone at work (it gets a frame every 0.3 s), nor while a way to
            // a damaged block is looked for, nor free in space: a flee must stop at once, and a broken laser link has to be seen.
            bool busy = _nhWho != 0 || _hudLeft > 0 || _fxTry >= 0 && _fxList.Count > 0;
            Runtime.UpdateFrequency = _st == St.Dock ? UpdateFrequency.Update1 : _st == St.Docked && !_sits && !busy && !Seen ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }

        const int CellsMax = 3000;         // cells of the box of the grid looked through once, at the start (the game limits the work of one run); HydroFighterS_2 has 13 x 12 x 17 = 2652.
                                           // A bigger one is measured by its terminal blocks only

        // Where the grid has blocks, each block once, and every cell of its armour.
        void Cells()
        {
            _cells.Clear();
            var g = Me.CubeGrid;
            Vector3I lo = g.Min, hi = g.Max, n = hi - lo + Vector3I.One;
            if ((long)n.X * n.Y * n.Z > CellsMax)
            {
                foreach (var q in _tmp) if (q.CubeGrid == g) _cells.Add(q.Position);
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

        // What each block of the grid has left, against the last look: one by one, so that welding elsewhere hides no hit. Armour the game does not
        // show to a script: it counts while it is there, so only a piece shot away is noticed, not one that is dented.
        void Hull()
        {
            if (_cellsDue) { _cellsDue = false; _had.Clear(); Cells(); return; }
            bool first = _had.Count == 0, hit = false;
            var g = Me.CubeGrid;
            for (int i = 0; i < _cells.Count; i++)
            {
                var c = g.GetCubeBlock(_cells[i]);
                float hp = c != null ? c.BuildIntegrity - c.CurrentDamage : g.CubeExists(_cells[i]) ? 2 : 0;
                if (first) { _had.Add(hp); continue; }
                hit |= hp < _had[i] - 1;
                _had[i] = hp;
            }
            _hullNo++;
            // Not on the way into a port, where it may only have touched her.
            if (!hit || _st == St.Dock) return;
            // One blow, a crash too, shows in two looks at most. A hit in a later one is another blow: somebody shoots. With an enemy in sight the hits are his.
            _hitT = _time;
            if (_time - _foeT < NeutralWait || Attached) return;
            if (_time - _blowT > NeutralGap) _hit0 = _hullNo; else if (_hullNo > _hit0 + 1) _neutT = _time;
            _blowT = _time;
        }

        // In every run: a port ends it at once, however short the stay. The turrets only when it changes. One that fails: again in the next run.
        void Neutrals()
        {
            if (Attached) _neutT = _blowT = -1e9;
            bool on = NeutralOnHit && SetTurrets && _time - _neutT < NeutralKeep;
            if (on == _neut && !_neutDue) return;
            _neut = on; _neutDue = false;
            foreach (var b in _guns)
            {
                var t = b as IMyLargeTurretBase;
                try { if (t != null && Ours(t)) t.TargetNeutrals = on; } catch (Exception) { _neutDue = true; }
            }
        }

        void Command(string c)
        {
            if (c == "stop")
            {
                _why = "";
                // Without a cockpit and a Remote Control nothing else would brake it: Halt goes on.
                if (Flying && Helm != null) { Enter(St.Idle); Say("Stery oddane"); }
            }
            else if (c == "dok" || c == "dock" || c == "wroc") GoDock();
            else if (c == "drony") { _pings = 3; _pingT = -1e9; Say("Wzywam drony"); }
            else if (c == "ucieczka") { _fleeOn = !_fleeOn; Say(_fleeOn ? "Ucieczka wlaczona" : "Ucieczka wylaczona"); Save(); }
            else if (c == "laser") { _laserOff = !_laserOff; Say(_laserOff ? "Laser zwolniony" : "Laser wlaczony"); Save(); }
            else if (c == "skaner") { Say(ScanSwitch()); Frame(); }      // at once: with nobody there no other frame would wipe it
            else if (c == "filtr") { _scanWho = (_scanWho + 1) % 3; Say("Skaner: " + ScanWho[_scanWho]); Frame(); }
            else if (c == "namierz") Aim();
            else if (c == "salwa") Order();
            else if (c == "odswiez") { Say("Bloki odswiezone"); Refresh(); }
            else Say("nie znam: " + c);
        }

        // The command "namierz": one ray along the nose, for whom no turret sees. What it hit is the chosen one of the scanner: ring, scale, camera of the turret controller. With nothing there the last one is let go. The turrets are not told.
        void Aim()
        {
            // The camera with the most range; of equal ones the first after the last that was used: the view of one may be blocked.
            IMyCameraBlock eye = null;
            double far = 1;
            for (int i = 0, n = _cams.Count, at = _camAt; i < n; i++)
            {
                var k = _cams[(at + i) % n];
                if (!Ok(k) || !k.IsWorking || !k.EnableRaycast || _pit == null || k.WorldMatrix.Forward.Dot(_pit.WorldMatrix.Forward) < 0.9) continue;
                double can = Math.Min(AimRange, k.AvailableScanRange), most = k.RaycastDistanceLimit;
                if (most >= 0) can = Math.Min(can, most);
                if (can > far && k.CanScan(can)) { far = can; eye = k; _camAt = (at + i) % n + 1; }
            }
            if (eye == null) { Say("przednia kamera niegotowa"); return; }
            _rayRun = _run;
            var e = eye.Raycast(far, 0, 0);
            bool foe = See(e, ByRay);
            var c = _contacts.Find(x => x.Id == e.EntityId);
            // Not brought up to date by this ray: nothing there, or it is ours.
            if (c == null || c.SeenT < _time) { _lock = null; _lockId = 0; Say("nic przed dziobem, zasieg " + far.ToString("0") + " m"); return; }
            _scanOn = true;
            if (!Shown(c)) _scanWho = 0;
            _lock = c; _lockId = c.Id; _scanNear = 2;
            Say((foe ? "wrog " : Friend(c.Rel) ? "swoj " : "neutralny ") + c.Name + " " + (Far(c) / 1000).ToString("0.0") + " km");
            Frame();
        }

        void GoDock()
        {
            if (Flying) return;                // it goes on
            double km = _ballKnown ? Vector3D.Distance(_p, BallNow()) / 1000 : 0;
            string no = Helm == null ? NoHelm : Attached ? "juz w porcie" : !Ok(_dock) ? "connector uszkodzony" : _dock.Status == Locked ? "connector zajety"
                : km > DockMaxKm ? "baza za daleko, " + km.ToString("0") + " km"
                : !_ballKnown && !DockHasPort ? "nie znam bazy, podlec blizej" : null;
            if (no != null) { Say("Nie dokuje: " + no); return; }
            // Before it lets go of the ground: with the thrusters it would fly with, also those that somebody has switched off.
            _flyT = _time;
            Choose();
            Source();
            no = Cant();
            if (no != null) { Pick(true); Say("Nie dokuje: " + no); return; }
            foreach (var x in _gears) if (Ours(x) && x.IsLocked) x.Unlock();
            _why = ""; _tries = 0;
            Enter(St.Home);
        }

        const string NoHelm = "brak kokpitu i Remote Control", NoSide = "brak ciagu w jedna strone";
        bool Lame { get { return _broke > 0; } }       // it has lost thrusters or gyros
        bool Seen { get { return _time - _foeT < 2.5; } }      // an enemy, at one of the last two looks

        // Why the autopilot cannot fly, null = it can. Empty batteries, or none, are no reason while a reactor gives power or a hydrogen engine works.
        string Cant() { return _gyroOk == 0 ? "gyro zniszczone" : _grav > FlyG ? "grawitacja, dokuj recznie" : _weak ? _h2Thr.Count > 0 && _h2Fly <= LeastGas ? "za malo wodoru" : NoSide : _charge < NoPowerAt && !_reacOn && !_engRun ? "koniec pradu" : null; }

        // The interior lights: colour 0 green, 1 blue, 2 yellow, 3 orange, 4 red, 5 white, and how fast they blink.
        void Lights()
        {
            if (!StatusLights || _lights.Count == 0) return;
            int c; float blink = 0;
            if (Seen || _neut || _moveOn && Fleeing()) { c = 4; blink = 0.5f; }
            else if (_nhWho != 0) c = 1;           // before the damage: that is what it comes for
            else if (_hurt > 0) { c = 3; blink = 1.5f; }
            else if (_why.Length > 0 || _engDead || !Attached && (_shots == 0 && _guns.Count > 0 || _charge < LowCharge || _h2 >= 0 && _h2 < LowGas)) { c = 2; blink = 1.5f; }
            else if (Flying) { c = 0; blink = 3; }
            else c = Attached ? 0 : 5;
            // Read every run, written only where a light differs: also one that a player changed by hand.
            foreach (var l in _lights)
            {
                if (!Ok(l)) continue;
                if (!l.Enabled) l.Enabled = true;
                if (l.Color != Moods[c]) l.Color = Moods[c];
                if (Math.Abs(l.BlinkIntervalSeconds - blink) > 0.01f) l.BlinkIntervalSeconds = blink;
                if (Math.Abs(l.BlinkLength - 50) > 0.5f) l.BlinkLength = 50;
            }
        }

        // Once a second: things that change slowly.
        void Slow()
        {
            Source();
            double max = 0, now = 0;
            foreach (var x in _jumps) if (Ok(x)) { now += x.CurrentStoredPower; max += x.MaxStoredPower; }
            _jump = max > 0 ? now / max : -1;
            // The modules know the ship by _pit alone: while the cockpit is shot away or broken, the Remote Control does.
            if (Ok(_cab)) _pit = _cab; else if (Ok(_rc)) _pit = _rc;
            var helm = Helm;
            if (helm != null) { _fall = helm.GetNaturalGravity(); _grav = _fall.Length(); }
            if (!Attached && helm != null && (_massT <= 0 || _time >= _massT)) { _mass = Math.Max(1, helm.CalculateShipMass().PhysicalMass); _massT = 0; }
            _ammo = _shots = 0; _hurt = 0; _hurtTxt = ""; _ice = _uran = 0;
            foreach (var b in _tmp)
            {
                bool gone = b.Closed || !b.IsSameConstructAs(Me);
                if (!gone)
                {
                    for (int k = 0; k < b.InventoryCount; k++)
                    {
                        var inv = b.GetInventory(k);
                        _items.Clear(); inv.GetItems(_items);
                        foreach (var q in _items)
                        {
                            var it = q.Type;
                            if (it == Ice) _ice += (double)q.Amount;
                            if (it == Uranium) _uran += (double)q.Amount;
                            if (!it.TypeId.EndsWith("AmmoMagazine")) continue;
                            // Only what a working gun takes and can get: in it already, or with a conveyor way to it.
                            bool can = false, big = false;
                            for (int g = 0; !big && g < _guns.Count; g++)
                                if ((!can || _big[g]) && Ok(_guns[g]) && (_shells[g].Count == 0 || _shells[g].Contains(it.SubtypeId)) && (_guns[g] == b || inv.CanTransferItemTo(_guns[g].GetInventory(), it)))
                                { can = true; big = _big[g]; }
                            if (can) _ammo += (int)q.Amount;
                            if (big) _shots += (int)q.Amount;
                        }
                    }
                    var s = b.CubeGrid.GetCubeBlock(b.Position);
                    if (s != null && s.MaxIntegrity > 0 && (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity >= 0.99f) continue;
                }
                if (++_hurt <= 4) _hurtTxt += (_hurt > 1 ? ", " : "") + (gone ? "BRAK " : "") + b.CustomName;
            }
        }
        // ---------- radio, laser, repairs: the modules ----------

        const double StartSec = 60;            // s after a recompile without a call for the welder drone
        double _linkT;                         // since when everything goes over the laser without a break
        double _portT, _helpT;                 // since when it waits for an answer of the port, of a drone
        bool _laserOff;                        // the command laser: no link in any state until it is given again
        bool _loudPort, _loudHelp;             // it got none over the laser: loud until that need is over
        double _muteT;                         // no radio silence before that
        float _range;                          // what Radio() has set last
        bool _wasUp;                           // it was so (Hush) at the last look
        double _pingT = -1e9, _loudT = -1e9;   // the last call for the combat drones; until when the range stays up for them
        int _pings;                            // calls that the command drony has still to make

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
            if (!FixOn) NetTick(_dt);
            // In the port the next ship may have the link: the connector carries the messages.
            LaserFree(_laserOff || _st == St.Docked || LaserFar());
            LaserTick(_v);
            if (sec) { Foes(); Call(); }
            Need();
            if (sec || Hush != _wasUp) Radio();
        }

        // Has it jumped, or flown, too far from the base for a laser?
        bool LaserFar()
        {
            return (_ballKnown || _llAt.Count > 0) && Vector3D.Distance(_p, _llAt.Count > 0 && _llGot > _ballT ? _llAt[0] : _ball) > LaserFarM;
        }

        // Why no welder drone may come, "" = it may. Then the ship does not call either.
        string Away()
        {
            return Math.Min(_time - _foeT, _time - _hitT) < RepairQuiet ? "walka" : Fleeing() ? "ucieczka" : Flying ? "leci" : Keys() || _v.Length() > 1 ? "pilot leci" : _time < StartSec ? JustOn : "";
        }
        const string JustOn = "start";

        // Somebody at the controls wants to move: before the ship does.
        bool Keys()
        {
            foreach (var x in _seats) if (Ok(x) && x.IsUnderControl && x.MoveIndicator != Vector3.Zero) return true;
            return false;
        }

        // Whether the laser carries what the ship asks for, nobody has seen in the game: an answer that does not come ends the radio silence.
        void Need()
        {
            // The laser still connected and the base silent: maybe a link to somebody else. Without this the radio would go short and long again every few seconds.
            if (_wasUp && _llUp && _netT - _llGot >= 3 * LaserSay) _muteT = _time + LaserLose;
            // The way in goes by the answers of the port.
            if (!Flying) { _loudPort = false; _portT = _time; }
            else if (Math.Min(_time - _portT, DockAge) > QuietGiveUp) _loudPort = true;
            // A drone: counts from the first call nobody answered. While it works the radio stays as it was when it came, or the drone would lose the ship again.
            if (!_nhWant && _nhWho == 0) { _loudHelp = false; _helpT = _time; return; }
            // A drone that says no (NIE) has answered too; ServiceGuest.cs notes that by the clock of the script.
            double heard = Math.Max(_nhHeard, _netT - (_time - _gsWhyT));
            foreach (var o in _nhOffer.Values) heard = Math.Max(heard, o.T);
            if (_nhComes || heard >= _nhCall) _helpT = _time;
            else if (_time - _helpT > QuietGiveUp) _loudHelp = true;
        }

        // May everything go over the laser?
        bool Hush { get { return LaserOn && !_loudPort && !_loudHelp && _time >= _muteT; } }

        // The range of the radio antennas: short while everything goes over the laser.
        void Radio()
        {
            bool hush = Hush;
            if (!hush || !_wasUp) _linkT = _time;      // from the run that sees the link: the one before may be 1.7 s ago
            _wasUp = hush;
            bool quiet = Stealth && hush && _time - _linkT >= QuietAfter;
            _range = quiet ? QuietRange : _time < _loudT ? CallRange : RadioRange;
            foreach (var a in _ants)
            {
                if (!Ok(a)) continue;
                // It cannot find the base without its radio.
                if (!quiet && !a.Enabled) a.Enabled = true;
                if (!quiet && !a.EnableBroadcasting) a.EnableBroadcasting = true;
                if (a.Radius != _range) a.Radius = _range;
            }
        }

        // For Scanner.cs: runs since the start, and where the ship is.
        long _run;
        Vector3D _pos { get { return _p; } }
        double _drawT;                         // when the next frame of the scanner is due
        IMyTextSurface _scanCab;               // the screen of the cockpit for it, when no panel is the scanner or that one does not work
        bool _cabOn = true;                    // a picture may be on it: wiped once when the panel takes over or the scanner is off
        void Frame()
        {
            _drawT = _time + 0.49;
            var b = _scan as IMyTerminalBlock;
            bool lcd = Ok(b) && b.IsWorking;
            if (lcd) ScanDraw();
            bool draw = _scanOn && !lcd;
            if (!draw && !_cabOn || _scanCab == null || !Ok(_cab)) return;
            _cabOn = draw;
            Prepare(_scanCab);
            var f = _scanCab.DrawFrame();
            _shift = !_shift;
            if (_shift) f.Add(new MySprite());      // see ScanDraw
            if (draw) Disc(f, (_scanCab.TextureSize - _scanCab.SurfaceSize) / 2, _scanCab.SurfaceSize);
            f.Dispose();
        }

        Contact _salvo;                        // whom the artillery aims at now; null: no salvo
        double _salvoT, _fireT;                // when it was ordered; when the first shell went out, 0: not yet

        // The chosen one (_lock) is the target of the custom turret controller. Without one of its own: the nearest that no gun tracks; friends, and who was not seen for long, after the others.
        // The controller then turns its camera there, and RayTick has one more camera that sees it. Chosen with "namierz" (_scanNear 2) it stays until a salvo or 20 s out of sight.
        // With its AI on a controller without a target stops its rotors in every frame, and with it off it finds nobody. So the AI goes off only to turn the camera back when it is more than
        // 25 degrees off (a ray reaches 45), and never for 3 s of every 10: a target below the hinge would keep it off for ever. Seen in the game 2027-01-01: on for 2 s of 10 it found nobody new.
        // Built as on HydroFighterS_7: a rotor on the hull, on it a hinge (or rotor), on that the camera. Only what is above the rotor: the hinge does not reach below.
        void Point()
        {
            if (_lock == null || _time - _lock.SeenT > 20) { _scanNear = 1; _lock = null; }
            foreach (var t in _ctcs)
            {
                IMyMotorStator a = t.AzimuthRotor, e = t.ElevationRotor;
                var eye = t.Camera;
                if (!Ok(t) || !t.IsWorking || a == null || e == null || eye == null) continue;
                Vector3D at = eye.GetPosition(), up = a.WorldMatrix.Up, side = e.WorldMatrix.Up, h = side.Cross(up);
                if (_scanNear < 2 && _salvo == null)
                {
                    _lock = null;
                    double near = 1e9;
                    if (t.HasTarget) { long id = t.GetTargetedEntity().EntityId; _lock = _contacts.Find(c => c.Id == id); }
                    else foreach (var c in _contacts)
                    {
                        Vector3D d = Where(c) - at;
                        double age = _time - c.SeenT, far = d.Length() + (Friend(c.Rel) ? 1e7 : 0) + (age > ContactKeep ? 2e7 : 0);
                        // ScanLook never forgets the chosen one: one that is due must not be it.
                        if (far < near && age < _scanKeep - 2 && _time - c.GunT > TurretFresh && d.Dot(up) > 0) { near = far; _lock = c; }
                    }
                    _lockId = _lock != null ? _lock.Id : 0;
                }
                Vector3D to = _lock != null ? Vector3D.Normalize(Where(_lock) - at) : -up;
                bool ai = Attached || _st == St.Dock || t.HasTarget || t.IsUnderControl || _time % 10 < 3 || to.Dot(up) < 0 || to.Dot(eye.WorldMatrix.Forward) > (t.AIEnabled ? 0.9 : 0.995);
                if (t.AIEnabled != ai) t.AIEnabled = ai;
                if (ai) continue;
                // A rotor turns against its Up. The hinge bends to both sides, so the first rotor only brings the target into its plane, the shorter way.
                a.TargetVelocityRad = (float)(h.Cross(to).Dot(up) * (h.Dot(to) < 0 ? 2 : -2));
                e.TargetVelocityRad = (float)(-2 * eye.WorldMatrix.Forward.Cross(to).Dot(side));
            }
        }

        // The command "salwa": the artillery turrets, and no other gun, at the chosen one.
        void Order()
        {
            string no = _lock == null ? "brak celu" : Friend(_lock.Rel) ? "to swoj" : _time - _lock.SeenT > 3 ? "niewidoczny" : Attached ? "w porcie" : Far(_lock) > ShellFar ? "za daleko" : "";
            if (no == "") { _salvo = _lock; _salvoT = _time; _fireT = 0; no = _salvo.Name; }
            Say("Salwa: " + no);
        }

        // In every run of a salvo: all aim ahead of the target and fire together, after 4 s those that are ready. 1.5 s of fire are the two shells of each.
        void Salvo()
        {
            var c = _salvo;
            if (c == null) return;
            double since = _time - _salvoT;
            bool all = since > 0.5, end = Attached || _pit == null || _time - c.SeenT > 3 || (_fireT > 0 ? _time - _fireT > 1.5 : since > 8);
            int n = 0;
            // First round: who is ready; second: fire, or the end.
            for (int k = 0; k < 2; k++)
                foreach (var t in _turrets)
                {
                    if (!Ok(t) || !t.IsWorking || t.BlockDefinition.SubtypeId != "LargeCalibreTurret") continue;
                    if (end) { t.Shoot = false; t.ResetTargetingToDefault(); continue; }
                    // The game does not lead a place given by a script. A shell takes over the velocity of the ship, but never flies faster than ShellSpeed. 0.08: the middle of the time to the next run.
                    Vector3D p = t.GetPosition() + _v * 0.08, at = Where(c) + c.Vel * 0.08, aim = at;
                    double s = 0, way = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        double v = (_v + Vector3D.Normalize(aim - p) * ShellSpeed).Length();
                        aim = at + c.Vel * s;
                        way = Vector3D.Distance(aim, p);
                        aim -= _v * (way / v);
                        s = way / Math.Min(v, ShellSpeed);
                    }
                    // Not backwards, over the own hull.
                    bool can = way < ShellFar && Vector3D.Dot(aim - p, _pit.WorldMatrix.Forward) > 0;
                    if (k == 0) { t.TrackTarget(aim, Vector3.Zero); if (can) { if (t.IsAimed) n++; else all = false; } }
                    else t.Shoot = can && t.IsAimed && (_fireT > 0 || n > 0 && (all || since > 4));
                    if (t.Shoot && _fireT == 0) { _fireT = _time; Say("Salwa: dzial " + n); }
                }
            if (!end) return;
            if (_fireT == 0) Say("Salwa: obroc dziob");
            _salvo = null; _scanNear = 1;
        }

        // Looks around, and tells the base and the other scanners of what the ship sees: not of those it only guesses at or has heard of.
        void Foes()
        {
            bool foe = ScanLook();
            // One with a camera and no gun will do. It sees one target, the nearest of those the player has ticked.
            foreach (var t in _ctcs) if (Ok(t) && t.IsWorking && t.HasTarget) foe |= See(t.GetTargetedEntity(), "kontroler");
            foreach (var c in _contacts) if (c.Rel == Enemy && c.By != ByNet && _time - c.SeenT < TurretFresh) LaserFoe(c.Id, Where(c), c.Vel, c.Name);
            // Not every ShareSec of the module: each message costs this block and all that hear it.
            if (_time >= _shareT) { ShareTick(_v); _shareT = _time + TellSec; }
            Calls();
            // The AI Defensive block sees farther than the turrets, but tells no place: only the id. One that is known already goes to the front.
            foreach (var d in _defs)
            {
                var s = Ok(d) && d.IsWorking ? d.SearchEnemyComponent : null;
                if (s == null || !s.FoundEnemyId.HasValue) continue;
                foe = true;
                var c = _contacts.Find(k => k.Id == s.FoundEnemyId);
                if (c != null) { _contacts.Remove(c); _contacts.Add(c); }
            }
            if (foe) { _foeT = _time; _blowT = -1e9; }
            // Nobody is forgotten, and a ray is dear: who is lost or only heard of gets one every 10 s, not every second. RayTick goes by TriedT.
            int n = (int)_time % 10;
            foreach (var c in _contacts) if (n-- != 0 && (c.By == ByNet || _time - c.SeenT > ContactKeep)) c.TriedT = _time;
            LogFoes();
        }

        IMyBroadcastListener _callL;
        const string CallName = "wezwanie";
        // A ship calls for help and says only where: a mark of an enemy there, under the id of the caller, until somebody sees who it is.
        void Calls()
        {
            while (_callL.HasPendingMessage)
            {
                var m = _callL.AcceptMessage();
                if (!(m.Data is MyTuple<Vector3D, double>)) continue;
                var at = ((MyTuple<Vector3D, double>)m.Data).Item1;
                if (Known(at)) continue;
                See(new MyDetectedEntityInfo(m.Source, CallName, BigGrid, null, MatrixD.Identity, Vector3.Zero, Enemy, new BoundingBoxD(at, at), 0), ByRay);
                foreach (var c in _contacts) if (c.Id == m.Source) c.By = ByNet;
            }
            _contacts.RemoveAll(c => c.Name == CallName && Known(c.Pos));
        }

        // Somebody that was really seen is within 500 m of it: also the caller himself, when he does not know where the enemy is.
        bool Known(Vector3D at) { return _contacts.Exists(k => k.Name != CallName && Vector3D.Distance(Where(k), at) < 500); }

        // For Scanner.cs: the port of Custom Data on the disc; without one the middle of the base.
        void DrawDock(MySpriteDrawFrame f, Vector2 mid, float rx, MatrixD to)
        {
            if (!_dokOk && !_ballKnown || Attached) return;
            Vector3D v = Vector3D.TransformNormal((_dokOk ? _dok : _ball) - _p, to);
            v.Z = -v.Z;
            Vector2 foot, tip;
            Project(v, _scanRange, mid, rx, ScannerMirror, out foot, out tip);
            float a = rx * 0.07f;
            Box(f, Square, (foot + tip) / 2, a / 5, Math.Abs(foot.Y - tip.Y), CBlue);
            Box(f, Square, tip, a, a, CBlue, 0.785);
            Word(f, "DOK " + Num(v.Length()) + " m", tip.X, tip.Y + a * 0.8f, a, TextAlignment.CENTER, CBlue);
        }

        double _logT, _logged = -1;            // when it may write again; when it wrote last
        // A line of the log, not one the pilot wrote: the whole of it as LogFoes writes it.
        static bool Logged(string x) { return System.Text.RegularExpressions.Regex.IsMatch(x, @"^GPS:Wrog (duzy|maly|osoba) \d{9} \d\d\.\d\d \d\d\.\d\d:(-?\d+:){3}#FFFF0000:\r?$"); }
        // Where every enemy was seen last. The number is the end of its id: the game tells no name of an enemy, and by it the line is found again after a Recompile.
        // Nine digits: the game takes at most 32 characters of a name, and with "osoba" these are 32.
        // Everybody near gets the Custom Data anew with each write: not more often than every 15 s, sooner than ScanLook forgets a person.
        void LogFoes()
        {
            if (FoeLog <= 0 || _time < _logT || !Ok(_cab) || Ignored(_cab)) return;
            var all = _contacts.FindAll(c => c.Rel == Enemy && c.Type != Beast && c.Name != CallName && c.SeenT > _logged);
            if (all.Count == 0) return;
            all.Sort((a, b) => a.SeenT.CompareTo(b.SeenT));        // each goes to the top: the one seen last ends there
            var l = new List<string>(_cab.CustomData.Split('\n'));
            foreach (var c in all)
            {
                string key = "GPS:Wrog " + (c.Type == BigGrid ? "duzy " : c.Type == Boat ? "maly " : "osoba ") + Math.Abs(c.Id % 1000000000).ToString("000000000");
                // The place first, then the old line goes: with no line of the log there is always another one.
                int at = l.FindIndex(Logged);
                if (at < 0) at = l[l.Count - 1].Length == 0 ? l.Count - 1 : l.Count;
                l.RemoveAll(x => Logged(x) && x.StartsWith(key));
                l.Insert(at, key + DateTime.Now.AddSeconds(c.SeenT - _time).ToString(" dd.MM HH.mm") + ":" + Math.Round(c.Pos.X).ToString("0") + ":" + Math.Round(c.Pos.Y).ToString("0") + ":" + Math.Round(c.Pos.Z).ToString("0") + ":#FFFF0000:");
            }
            int n = 0;
            l.RemoveAll(x => Logged(x) && ++n > FoeLog);
            _cab.CustomData = string.Join("\n", l);
            _logged = _time; _logT = _time + 15;
        }

        // Once a second: the combat drones, to the nearest enemy, or to this ship when nobody has told where he is. On the command drony three times: single calls get lost.
        // Not from the port: the base has eyes of her own.
        void Call()
        {
            bool auto = AutoCall && Seen && !Attached;
            if (!auto && _pings == 0 || _time - _pingT < CallEvery - 0.01) return;
            // Raised for the first time: the range counts from the next run on, so the call goes out a second later.
            bool up = _time < _loudT || Hush;
            _loudT = _time + CallKeep;
            Radio();
            if (!up) return;
            _pingT = _time;
            if (_pings > 0) _pings--;
            var c = Nearest(true);
            // 0: the drones are not to shoot neutrals.
            IGC.SendBroadcastMessage(CallChannel, new MyTuple<Vector3D, double>(c != null ? Where(c) : _p, 0));
        }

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

        // What is in the tanks. _h2Fly: of all the hydrogen tanks can hold, what the thrusters get in flight. A tank that is off or has no power gives nothing, nor one on Stockpile
        // that Charging leaves alone.
        void Gas()
        {
            double h = 0, o = 0, fly = 0, hn = 0; int on = 0;
            foreach (var t in _tanks)
            {
                if (!Ok(t)) continue;
                if (!Hydrogen(t)) { o += t.FilledRatio; on++; continue; }
                // By litres: the tanks are of different sizes.
                double l = t.FilledRatio * t.Capacity;
                h += l; hn += t.Capacity;
                if (t.IsWorking && !(t.Stockpile && Ignored(t))) fly += l;
            }
            _h2 = hn > 0 ? h / hn : -1; _o2 = on > 0 ? o / on : -1; _h2Fly = hn > 0 ? fly / hn : 0;
        }

        // What gives power now.
        void Source()
        {
            double max = 0, now = 0;
            foreach (var b in _bats) if (Ok(b) && b.Enabled) { now += b.CurrentStoredPower; max += b.MaxStoredPower; }
            _charge = max > 0 ? now / max : 0;
            max = now = 0;
            // A reactor without uranium does not work.
            foreach (var r in _reacs) if (Ok(r) && r.IsWorking) { max += r.MaxOutput; now += r.CurrentOutput; }
            _reacOn = now > 0; _reacFull = now >= 0.99 * max;
            _engRun = _engs.Exists(e => Ok(e) && e.IsWorking);
        }
        bool _reacFull;                        // the reactors give all they can, or there are none

        // Once a second: the hydrogen engine is the last source of power, the generators fill the tanks from ice. In the port the base charges the batteries.
        void Power()
        {
            Gas();
            if (_st == St.Docked) Batteries();
            // Just compiled between the two levels: an engine that is running was started for a reason and goes on.
            if (!_engSeen && _charge <= EngOffPct && _charge >= EngOnPct)
                foreach (var x in _engs) if (Ok(x) && x.Enabled) _engOn = true;
            _engSeen = true;
            if (Attached || _charge > EngOffPct) _engOn = false;
            else if (_charge < EngOnPct && _reacFull) _engOn = true;
            bool can = _engs.Exists(e => Ok(e));
            bool ice = _ice >= IceMin;
            _engDead = _engOn && (!can || _h2 < 0.001 && !ice);
            // It stays switched on while dead, so it starts by itself when gas comes. Whatever else switches it then: not fought more often than every 10 s.
            if (!_engDead || _time >= _engT)
                foreach (var e in _engs)
                {
                    if (!Ok(e) || e.Enabled == _engOn) continue;
                    e.Enabled = _engOn; _engT = _time + 10;
                }
            bool make = (_h2 < H2Fill || _o2 >= 0 && _o2 < O2Fill) && (ice || Attached);
            foreach (var q in _gens) if (Ok(q) && q.Enabled != make) q.Enabled = make;
        }

        // ---------- supplies from the base ----------

        // What one block is to hold of one thing: the line Key=Aim in its Custom Data. Kind: 0 uranium, 1 ice, 2 ammunition, 3 parts.
        class Want
        {
            public IMyTerminalBlock Block; public IMyInventory Inv; public MyItemType Type; public string Key; public int Kind;
            public double Aim, Have, T, Max;   // T: not asked for before that; Max: more does not fit
            public bool None, Full;            // the base had none; there was no room
            public bool Low { get { return Aim - Have >= (Kind > 1 ? 1 : Math.Max(0.001, Aim * 0.05)); } }     // what burns all the time is not taken by the crumb
        }
        static readonly MyItemType Ice = MyItemType.MakeOre("Ice"), Uranium = MyItemType.MakeIngot("Uranium");
        readonly List<Want> _wants = new List<Want>();
        readonly List<IMyCargoContainer> _store = new List<IMyCargoContainer>();      // of the base in whose port it stands
        static readonly string[] Goods = { "uran", "lod", "amunicja", "czesci" };
        long _storeOf;                         // the port they were looked for from
        bool _storeOld;                        // something was not in them: look again
        double _storeT, _aimT;

        static readonly string[] Roles = { DockTag, ScanKey, GunTag, AmmoTag, IceTag, PartTag };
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
        // In the name too: the modules and the other ships look there.
        static bool Ignored(IMyTerminalBlock b) { return b.CustomName.Contains(IgnoreTag) || Flag(b, IgnoreTag) > 0; }
        static void Mark(IMyTerminalBlock b, string key) { if (Flag(b, key) < 1) { Cut(b, key); Put(b, key + "=1"); } }
        static void Put(IMyTerminalBlock b, string line) { string d = b.CustomData; b.CustomData = d + (d.Length == 0 || d.EndsWith("\n") ? "" : "\n") + line; }

        // Who is to be filled with what, and the lines that are missing. When the blocks were looked for.
        void Wants()
        {
            _wants.Clear();
            foreach (var x in _reacs) if (!Ignored(x)) Wish(x, 0, "Uran kg", Uranium, UranDefault);
            foreach (var q in _gens) Wish(q, 1, "Lod kg", Ice, IceDefault);
            // Each gun and the container it stands on. A gun that takes several kinds gets the first.
            var used = new HashSet<IMyTerminalBlock>();
            var kinds = new HashSet<string>();
            for (int i = 0; i < _guns.Count; i++)
                foreach (string k in _shells[i])
                {
                    kinds.Add(k);
                    Shells(_guns[i], k, GunDefault);
                    var box = Under(_guns[i]);
                    if (box != null)
                    {
                        used.Add(box);
                        // One role for each container: the gun goes first.
                        Cut(box, AmmoTag, IceTag, PartTag);
                        Mark(box, GunTag);
                        Shells(box, k, BoxDefault);
                    }
                    break;
                }
            foreach (var box in Boxes(IceTag, IceBoxes, used)) Wish(box, 1, "Lod kg", Ice, IceStock);
            foreach (var box in Boxes(AmmoTag, AmmoBoxes, used)) foreach (string k in kinds) Shells(box, k, AmmoDefault);
            foreach (var box in Boxes(PartTag, PartBoxes, used))
                foreach (string part in Parts.Split(','))
                {
                    string name = part.Split('=')[0].Trim();
                    Wish(box, 3, "Czesci " + name, MyItemType.MakeComponent(name), Math.Max(0, Line(part, name)));
                }
            Aims();
        }

        // The lines with these keys go, each key read as Line reads it. A word alone is a role, or a note of the player.
        static void Cut(IMyTerminalBlock b, params string[] keys)
        {
            var gone = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            var l = new List<string>(b.CustomData.Split('\n'));
            if (l.RemoveAll(x => gone.Contains(x.Split('=')[0].Trim()) && (x.IndexOf('=') >= 0 || Array.Exists(Roles, gone.Contains))) > 0) b.CustomData = string.Join("\n", l);
        }

        void Shells(IMyTerminalBlock b, string kind, double most) { Wish(b, 2, "Amunicja " + kind, MyItemType.MakeAmmo(kind), most); }

        // The container a gun stands on: the first block below its middle that is not the gun. null = something else is there.
        IMyTerminalBlock Under(IMyTerminalBlock gun)
        {
            for (int k = 1; k < 4; k++)
            {
                var s = gun.CubeGrid.GetCubeBlock(gun.Position - Base6Directions.GetIntVector(gun.Orientation.Up) * k);
                var b = s != null ? s.FatBlock as IMyTerminalBlock : null;
                if (b != gun) return b is IMyCargoContainer && !Ignored(b) ? b : null;
            }
            return null;
        }

        // All containers with the tag that have no other role yet. Fewer than n: the free ones nearest to the middle of the ship get it.
        List<IMyTerminalBlock> Boxes(string tag, int n, HashSet<IMyTerminalBlock> used)
        {
            var free = _tmp.FindAll(b => b is IMyCargoContainer && !Ignored(b) && !used.Contains(b));
            var l = free.FindAll(b => Flag(b, tag) > 0);
            free.RemoveAll(b => Flag(b, GunTag) > 0 || Flag(b, AmmoTag) > 0 || Flag(b, IceTag) > 0 || Flag(b, PartTag) > 0 || Flag(b, tag) == 0);
            Vector3D mid = Me.CubeGrid.WorldVolume.Center;
            // For ice first the one that has most of it.
            Func<IMyTerminalBlock, double> far = b => Vector3D.DistanceSquared(b.GetPosition(), mid) - (tag == IceTag ? 1e4 * (double)b.GetInventory().GetItemAmount(Ice) : 0);
            free.Sort((a, b) => far(a).CompareTo(far(b)));
            foreach (var b in free)
            {
                if (l.Count >= n) break;
                Mark(b, tag);
                l.Add(b);
            }
            used.UnionWith(l);
            return l;
        }

        void Wish(IMyTerminalBlock b, int kind, string key, MyItemType type, double most)
        {
            var inv = b.GetInventory();
            if (inv == null) return;
            if (Line(b.CustomData, key) < 0) Put(b, key + "=" + most);
            // A small gun holds fewer than the line says: full is enough.
            double max = 1e9;
            if (b is IMyUserControllableGun || kind == 1) try { max = Math.Floor((double)inv.MaxVolume / type.GetItemInfo().Volume + 0.01); } catch (Exception) { }
            _wants.Add(new Want { Block = b, Inv = inv, Type = type, Key = key, Kind = kind, Max = max });
        }

        // The number behind key=, -1 = no such line. One that cannot be read is 0: nothing is taken for it.
        static double Line(string data, string key)
        {
            foreach (var line in data.Split('\n'))
            {
                var f = line.Split('=');
                double v;
                if (f.Length > 1 && f[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    return NetNum(f[1].Trim().Replace(',', '.'), out v) && v > 0 ? v : 0;
            }
            return -1;
        }

        void Aims()
        {
            _aimT = _time + SupplySec;
            foreach (var w in _wants) w.Aim = Math.Max(0, Math.Min(w.Max, Line(w.Block.CustomData, w.Key)));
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
                _storeOf = port; _store.Clear(); _storeOld = true; _storeT = _aimT = 0; _lootB = _lootI = 0; _lootBad = _lootStay = false;
                foreach (var w in _wants) { w.T = 0; w.None = w.Full = false; }
            }
            if (port == 0) return;
            if (_time >= _aimT) Aims();
            Want next = null;
            foreach (var w in _wants)
            {
                if (w.Block.Closed) continue;
                w.Have = (double)w.Inv.GetItemAmount(w.Type);
                if (!w.Low) w.None = w.Full = false;
                else if (_time >= w.T && Ok(w.Block) && !Ignored(w.Block) && (next == null || w.T < next.T)) next = w;     // who has waited longest
            }
            // By turns: a base that has nothing to give must not keep the loot aboard, nor a full one the ship empty.
            _turn = !_turn;
            if (UnloadLoot && (_turn || next == null) && Unload()) return;
            if (next != null) Take(next);
        }

        void Stores()
        {
            if (!_storeOld || _time < _storeT) return;
            _storeOld = false; _storeT = _time + SupplySec;
            GridTerminalSystem.GetBlocksOfType(_store, Hers);
        }
        bool Hers(IMyTerminalBlock c) { return !c.Closed && c.IsSameConstructAs(_con.OtherConnector) && !Ignored(c); }

        bool _turn;
        int _lootB, _lootI;                    // the block and the stack to look at next: what is stuck does not hold up those behind it
        bool _lootBad, _lootStay;              // something was not taken in this round, in the last one
        // What was picked up: one stack from a container or connector of the ship into a container of the base with the same owner. All that no line of the block asks for, and what is over it.
        // false = nothing moved: the ship may take something in this run.
        bool Unload()
        {
            Stores();
            for (; _lootB < _tmp.Count; _lootB++, _lootI = 0)
            {
                var b = _tmp[_lootB];
                if (!(b is IMyCargoContainer || b is IMyShipConnector) || !Ok(b) || Ignored(b)) continue;
                var inv = b.GetInventory();
                for (; _lootI < inv.ItemCount; _lootI++)
                {
                    var it = inv.GetItemAt(_lootI);
                    if (!it.HasValue) continue;
                    var type = it.Value.Type;
                    // The fuel stays aboard, in whatever container it is.
                    if (type == Ice || type == Uranium) continue;
                    var w = _wants.Find(x => x.Block == b && x.Type == type);
                    double had = (double)inv.GetItemAmount(type), over = had - (w != null ? w.Aim : Flag(b, GunTag) > 0 ? Math.Max(0, Line(b.CustomData, "Amunicja " + type.SubtypeId)) : 0);     // the gun may be lost
                    if (over < 0.001) continue;
                    foreach (var s in _store)
                    {
                        if (!Hers(s) || s.OwnerId != Me.OwnerId || !inv.CanTransferItemTo(s.GetInventory(), type)) continue;
                        inv.TransferItemTo(s.GetInventory(), it.Value, (MyFixedPoint)Math.Min(over, (double)it.Value.Amount));
                        if ((double)inv.GetItemAmount(type) < had) return true;
                    }
                    _lootI++; _lootBad = _storeOld = true;
                    return false;
                }
            }
            _lootB = _lootI = 0; _lootStay = _lootBad; _lootBad = false;
            return false;
        }

        // From the first container of the base that has it and a conveyor way here. Never from her other blocks, nor from another ship in her ports.
        void Take(Want w)
        {
            Stores();
            bool there = false;
            foreach (var q in _store)
            {
                if (!Hers(q) || w.Kind == 3 && q.OwnerId != Me.OwnerId) continue;      // the parts of an ally are his
                var from = q.GetInventory();
                var it = from.FindItem(w.Type);
                if (!it.HasValue) continue;
                there = true;
                if (!from.CanTransferItemTo(w.Inv, w.Type)) continue;
                double had = w.Have, n = Math.Min(w.Aim - had, (double)it.Value.Amount);
                from.TransferItemTo(w.Inv, it.Value, (MyFixedPoint)(w.Kind > 1 ? Math.Floor(n) : n));
                // The answer of the game does not say whether anything fitted.
                w.Have = (double)w.Inv.GetItemAmount(w.Type);
                w.None = false; w.Full = w.Have <= had;
                // A generator at work is short again at once: what is filled rests, and what is not goes behind the others.
                w.T = _time + (w.Full || !w.Low ? SupplySec : 0);
                return;
            }
            _storeOld = true;
            // There, but no way to this block: the others may have one.
            foreach (var x in _wants) if (x == w || !there && x.Type == w.Type) { x.None = true; x.T = _time + SupplySec; }
        }

        // For the panel, in the port: how much of what it is to have it has.
        string Got()
        {
            string t = "";
            for (int k = 0; _st == St.Docked && k < 4; k++)
            {
                double aim = 0, have = 0;
                bool none = false, full = false;
                foreach (var w in _wants)
                    if (w.Kind == k && w.Aim > 0 && Ok(w.Block)) { aim += w.Aim; have += Math.Min(w.Aim, w.Have); none |= w.None; full |= w.Full; }
                if (aim > 0) t += (t.Length > 0 ? ", " : "") + Goods[k] + " " + Math.Round(have) + "/" + Math.Round(aim) + (none ? " brak dostawy" : full ? " brak miejsca" : "");
            }
            if (_st == St.Docked && _lootStay) t += ", loot zostaje";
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
            if (h != _helm) { _helm = h; _thrT = 0; }      // it may be turned another way: the sides of the thrusters anew
            MatrixD m = h != null ? h.WorldMatrix : Me.WorldMatrix;
            _p = h != null ? h.CenterOfMass : Me.GetPosition();
            _v = h != null ? h.GetShipVelocities().LinearVelocity : (Vector3D)Me.CubeGrid.LinearVelocity;
            _n = Ok(_con) ? _con.WorldMatrix.Forward : m.Backward;
            _g = Perp(Math.Abs(Vector3D.Dot(m.Up, _n)) > 0.9 ? m.Forward : m.Up, _n);      // a connector that looks up or down: its roll is seen by the nose
            _dir[0] = m.Right; _dir[1] = m.Left; _dir[2] = m.Up; _dir[3] = m.Down; _dir[4] = m.Backward; _dir[5] = m.Forward;
            if (_time >= _thrT) Thrusters();
            double low = double.MaxValue;
            for (int k = 0; k < 6; k++) low = Math.Min(low, _force[k]);
            // What the weakest side has left when it holds the ship up as well.
            _acc = low * MaxPush / _mass - _grav;
            _weak = low < 1 || _acc <= 0;
            _acc = Math.Max(0.01, _acc);
        }

        // Every question to a block costs the server time: asked twice a second, remembered in between.
        void Thrusters()
        {
            _thrT = _time + 0.5; _gx = float.NaN;
            for (int k = 0; k < 6; k++) _force[k] = 0;
            _broke = _gyroOk = 0; _side6.Clear(); _set.Clear();
            foreach (var x in _thr)
            {
                if (!Ok(x)) { _broke++; _side6.Add(0); _set.Add(0); continue; }
                int side = Side(x);
                _side6.Add(side); _set.Add(x.ThrustOverridePercentage);
                if (Usable(x)) _force[side] += x.MaxEffectiveThrust;
            }
            // In the lane the flames of the thrusters that push away from the port burn it: there the hydrogen ones rest while the ion ones of that side are enough.
            for (int k = 0; _st == St.Dock && k < 6; k++)
            {
                if (Vector3D.Dot(_dir[k], _n) > -0.7) continue;
                double ion = 0;
                foreach (var t in _ion) if (Usable(t) && Side(t) == k) ion += t.MaxEffectiveThrust;
                if (ion * MaxPush / _mass - _grav < BoostAcc) continue;
                _force[k] = ion;
                for (int i = 0; i < _thr.Count; i++) if (_side6[i] == k && Hydrogen(_thr[i])) _side6[i] = 6;
            }
            // Off, not only without thrust: the smallest override burns too, and so do the keys. Back on when the ion ones are lost; out of the lane Release does it.
            for (int i = 0; _st == St.Dock && i < _thr.Count; i++) if (Ok(_thr[i]) && _thr[i].Enabled == (_side6[i] > 5)) { _thr[i].Enabled = _side6[i] < 6; _thrT = 0; }     // what they give counts from the next run on
            foreach (var q in _gyros) if (!Ok(q)) _broke++; else if (Usable(q)) _gyroOk++;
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

        // The autopilot cannot go on: a few seconds of the same reason, a block that was just switched on does not work yet.
        void Watch()
        {
            string c = Cant();
            if (c == null) { _cantT = -1; return; }
            if (_cantT < 0) _cantT = _time;
            if (_time - _cantT <= 3) return;
            // Not in the lane of a port: as long as something pushes it out, it backs out first.
            if (_st == St.Dock && !Attached && PushOut())
            {
                GiveUp(c + ", odlatuje");
                if (_time - _stT < 180) return;
            }
            Quit(c);
        }

        // Cockpit and Remote Control are lost on the way: no centre of mass and no dampeners any more. It brakes by the speed of the grid, until it stands (in gravity it is held there)
        // or nothing slows it for 10 s. When one of them is back, its dampeners do the rest.
        void Halt()
        {
            double v = _v.Length();
            if (Attached) { Enter(St.Docked); return; }
            // The thrusters are chosen at the start, and again when those it has are shot away meanwhile.
            if (!_halt || !_boost && (_weak || _acc < BoostAcc) && _h2Thr.Count > 0 && _h2Fly > 0) { _halt = true; _haltV = 1e9; Choose(); Release(true); }
            // Where something pulls at it, it is held for as long as it takes.
            bool stands = v < 0.5;
            if (v < _haltV - 0.05 || stands) { _haltV = v; _haltT = _time; }
            if (Helm != null || v < 0.1 && _grav < 0.001 || _time - _haltT > 10) { Quit(NoHelm); return; }
            _why = NoHelm + (stands ? ", trzymam w miejscu" : ", hamuje");
            Drive(-_v);
            Aim(_n, Vector3D.Zero);
        }
        bool _halt;
        double _haltV, _haltT;                 // the lowest speed so far, and since when
        IMyShipController _helm;               // the one Measure has asked last

        // The controls go back to the pilot, with the reason on the screens.
        void Quit(string why) { Enter(St.Idle); _why = why + ", przejmij stery"; }

        // Has it thrust away from the port its connector looks at?
        bool PushOut()
        {
            for (int k = 0; k < 6; k++) if (_force[k] > 0 && Vector3D.Dot(_dir[k], _n) < -0.7) return true;
            return false;
        }

        // ---------- states ----------

        void Enter(St s)
        {
            if (s == St.Idle && Attached) s = St.Docked;
            if (!Flying) _flyT = _time;
            if (_st == St.Dock) _had.Clear();     // what it lost touching the port is not a hit: measured from here on
            bool on = s == St.Home || s == St.Dock;
            if (on && _moveOn) Move(false);
            _st = s; _stT = _moorT = _time; _halt = _back = _tail = _lined = _nearPort = false; _missT = 0; _magT = -1; _stallT = 0; _offT = 0; _bestD = 1e9; _cantT = -1;
            if (s != St.Dock) { _pin = 0; DockRadioKeep(0); }
            if (s == St.Home) Choose(); else if (s != St.Dock) Pick(true);
            if (s == St.Docked) Park(); else Release(true, s == St.Idle && FixOn);
            if (_rc != null) _rc.SetAutoPilotEnabled(false);       // a course somebody set by hand would fly against the script
            // The script flies with the dampeners off; a pilot and a parked ship want them on.
            var helm = Helm;
            if (helm != null) helm.DampenersOverride = !on;
            if (s == St.Docked) _keep = null;      // the fullest of now, not the one of the last port
            Charging();
            if (s == St.Docked)
            {
                _tries = 0; _why = "";
                Neutrals();                    // in the run that locks the port: the next one may come seconds later
                // How it stands here: the next time it comes in turned the same way.
                var o = _con.OtherConnector;
                if (o != null && _con == _dock) { _seatPort = o.EntityId; _seatUp = Vector3D.TransformNormal(Perp(_g, o.WorldMatrix.Forward), MatrixD.Transpose(o.WorldMatrix)); }
            }
            Save();
        }

        // In the port the base fills batteries and hydrogen tanks. In flight a tank on Stockpile would give nothing to the thrusters.
        void Charging()
        {
            Batteries();
            foreach (var x in _tanks) if (Ok(x) && !Ignored(x)) x.Stockpile = _st == St.Docked && Hydrogen(x);
        }

        IMyBatteryBlock _keep;                 // the battery that gives power in the port
        // One battery always gives power: with all on Recharge and no uranium the ship would be dark the moment it leaves, and this script with it.
        // In the port once a second, whatever somebody switches. Another one only when it is off or broken, or the base has drawn it half empty.
        void Batteries()
        {
            IMyBatteryBlock best = null;
            // One that is on goes first, unless it is as good as empty.
            foreach (var b in _bats) if (Ok(b) && (best == null || (Gives(b) == Gives(best) ? b.CurrentStoredPower > best.CurrentStoredPower : Gives(b)))) best = b;
            if (best != null && (!Ok(_keep) || !_keep.Enabled || _keep.CurrentStoredPower < best.CurrentStoredPower / 2)) _keep = best;
            foreach (var b in _bats)
            {
                if (!Ok(b)) continue;
                if (b == _keep && !b.Enabled) b.Enabled = true;
                var mode = _st == St.Docked && b != _keep ? ChargeMode.Recharge : ChargeMode.Auto;
                if (b.ChargeMode != mode) b.ChargeMode = mode;
            }
        }

        static bool Gives(IMyBatteryBlock b) { return b.Enabled && b.CurrentStoredPower > b.MaxStoredPower * 0.05; }

        // In the port: thrusters and gyros off, but on while somebody is seated, so that he can leave at once.
        void Park() { Release(_sits, _sits && FixOn); }

        // Overrides off. on: the ship flies or hangs in space, or a pilot is seated; otherwise it is parked in the port, where running thrusters and gyros would push the base.
        // On the way to the port without _boost the hydrogen thrusters are off: the dampeners and the keys would use them against the script.
        // dark: a thruster that is off for the drone in its nozzle stays so, FixFlame switches it on.
        void Release(bool on, bool dark = false)
        {
            _thrT = 0; _set.Clear(); _gx = float.NaN;
            foreach (var list in new[] { _ion, _h2Thr })
                foreach (var t in list)
                {
                    if (t.Closed) continue;
                    t.ThrustOverridePercentage = 0;
                    if (dark && t.CustomData.Contains(FlameMark)) continue;
                    Relight(t); t.Enabled = on && (list == _ion || _boost);
                }
            foreach (var g in _gyros)
                if (!g.Closed) { g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false; g.Enabled = on; }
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
                    if (Attached) Enter(St.Docked);
                    break;

                case St.Docked:
                    if (!Attached) Enter(St.Idle);
                    break;

                case St.Home:
                    if (Attached) { Enter(St.Docked); break; }      // docked by hand
                    if (!Ok(_con)) { Quit("connector uszkodzony"); break; }
                    if (!DockHasPort)
                    {
                        // Far away the base cannot be heard: back to where it was.
                        // Silence: asks as one that wants in, then the radio forgets the old base after 10 s and any base may answer.
                        _nearPort = DockAge > 5;
                        Vector3D ball = BallNow();
                        double way = Vector3D.Distance(_p, ball), stop = _ballR + _hull + 120;
                        if (_ballKnown && way > stop + 20) { _why = "wracam w zasieg bazy"; GoTo(ball + (_p - ball) * (stop / way), Vector3D.Zero); _tail = false; Aim((ball - _p) / way, Vector3D.Zero, true); break; }
                        // A base that answers without a free port is found already.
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
                    if (_why.StartsWith("czekam") || _why.StartsWith("wracam w")) _why = "";        // said again below when it is still so
                    if (Vector3D.Distance(_p, q) > 1.5 || (_v - qv).Length() > 0.3 || Vector3D.Dot(_n, f) > -0.998) break;
                    if (!DockGo || _dpMsg.Item3.Length() >= 0.005) { _why = !_dpMsg.Item6.Item2 ? "czekam: port zajety albo bez pradu" : "czekam na zgode bazy"; break; }
                    // Where it has stood it fits turned the same way; in a new port square to the blocks of the base, the nearest of the four ways.
                    _upLocal = Vector3D.TransformNormal(Perp(_g, f), MatrixD.Transpose(port));
                    if (_dpPort == _seatPort) _upLocal = _seatUp;
                    else _upLocal = Math.Abs(_upLocal.X) > Math.Abs(_upLocal.Y) ? new Vector3D(Math.Sign(_upLocal.X), 0, 0) : new Vector3D(0, _upLocal.Y < 0 ? -1 : 1, 0);
                    _pin = _dpPort; _pT = -1e9; PinTake(); DockRadioKeep(_pin);
                    Enter(St.Dock);
                    Measure();                     // in this run: Enter has switched on what must not burn in the lane
                    break;

                case St.Dock:
                    if (!Ok(_con)) GiveUp("connector uszkodzony, odlatuje");
                    else if (Attached)
                    {
                        if (Mate() == _pin) { Enter(St.Docked); break; }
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
                        if (Attached && Mate() == _pin) { Enter(St.Docked); break; }
                        // In the magnet and it does not lock: out, the lane is not held for good.
                        if (_time - _magT > 3) GiveUp("port nie zapina, poprawiam podejscie nr " + (_tries + 2));
                    }
                    if (Corridor(_back) && _back) { if (_tries >= MaxTries) Quit("nie moge zadokowac"); else Enter(St.Home); }
                    break;
            }
        }

        // A connector pulls again 4 s after it let go. Switched off it does not: off while the ship backs out of the port.
        void Magnet()
        {
            bool off = _st == St.Dock && _back;
            if (!Ok(_con) || Attached || !off && !_magOff) return;
            if (off) { MatrixD m = PinNow(); off = Vector3D.Dot(_con.GetPosition() + _n * _face - m.Translation, m.Forward) <= 6; }
            if (_con.Enabled == off) _con.Enabled = !off;
            _magOff = off;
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
            _dbg = "Podejscie: " + d.ToString("0.0") + " m, bok " + off.ToString("0.00") + " m" + (held ? ", MAGNES" : go ? ", w osi" : ", ustawiam sie");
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
            a -= _fall;                        // the dampeners are off: nothing else holds the ship up
            for (int k = 0; k < 6; k++)
            {
                double need = Vector3D.Dot(a, _dir[k]) * _mass;
                _push[k] = need > 0 && _force[k] > 0 ? Math.Min(MaxPush, need / _force[k]) : 0;
            }
            if (_set.Count != _thr.Count) Thrusters();       // looked up anew in this run
            // No thruster is left without an override: the game gives those to the keys of whoever is seated and to the dampeners,
            // with full thrust against the script. (ControlThrusters of the cockpit is no way: switched off it stops the overrides as well.) The hydrogen ones are off.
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
            if (w.Length() < 0.001) w = _n * ((long)_time % 2 == 0 ? 0.001 : -0.001);
            w *= AttitudeSign;
            // The same as before: nothing to tell.
            float gx = (float)Vector3D.Dot(w, _dir[0]), gy = (float)Vector3D.Dot(w, _dir[2]), gz = (float)Vector3D.Dot(w, _dir[4]);
            if (Math.Abs(gx - _gx) < 0.0005f && Math.Abs(gy - _gy) < 0.0005f && Math.Abs(gz - _gz) < 0.0005f) return;
            _gx = gx; _gy = gy; _gz = gz;
            foreach (var g in _gyros)
            {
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

        string Now { get { return _st == St.Idle && Fleeing() ? "UCIECZKA" : _st == St.Idle && !_sits ? "STOI" : Names[(int)_st]; } }

        void Tell()
        {
            _sb.Clear();
            _sb.Append(Now + "\n");
            if (_why.Length > 0) _sb.Append(_why + "\n");
            if (_msg.Length > 0 && _time - _msgT < MsgSec) _sb.Append(_msg + "\n");
            _sb.Append("Bateria " + Pct(_charge) + "  H2 " + Pct(_h2) + "  O2 " + Pct(_o2) + "  Skok " + Pct(_jump) + "\n");
            _sb.Append("Amunicja " + _ammo + ", w tym dziala " + _shots + "  Lod " + Num(_ice) + "  Uran " + Num(_uran) + "\n");
            _sb.Append("Silnik H2: " + EngText() + "\n");
            string got = Got();
            if (got.Length > 0) _sb.Append("Zapas: " + got + "\n");
            _sb.Append("Wrog: " + (Seen ? "TAK" : _neut ? "neutralni strzelaja" : "nie") + (_time < _loudT ? ", wzywam drony\n" : "\n"));
            _sb.Append("Ucieczka: " + FleeText() + "\n");
            _sb.Append(DockRadioText() + "\n" + LaserText() + "\nRadio: " + (_range == QuietRange ? "cisza (laser)\n" : _range + " m\n"));
            if (_st == St.Dock && _dbg.Length > 0) _sb.Append(_dbg + "\n");
            string miss = (_rc == null ? "Remote Control, " : "") + (_dock == null ? "connector, " : "") + (_defs.Count == 0 ? "AI Defensive, " : "") + (_moves.Count == 0 ? "AI Move, " : "")
                + (_ants.Count == 0 ? "antena, " : "") + (_sensOk ? "" : "sensor, ");
            if (_aiBad.Length > 0) _sb.Append(_aiBad + "\n");
            if (miss.Length > 0) _sb.Append("Brak: " + miss.TrimEnd(',', ' ') + "\n");
            if (_hurt > 0) _sb.Append("Uszkodzone (" + _hurt + "): " + _hurtTxt + (_hurt > 4 ? ", ...\n" : "\n"));
            string fix = FixText();
            if (fix.Length > 0) _sb.Append(fix + "\n");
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
            if (!_sits) Title(Now, CGray);
            else if (_huds[i].Key == 0) HudFlight(); else if (_huds[i].Key == 1) HudEnergy(); else HudGas();
            _f.Dispose();
        }

        void HudFlight()
        {
            var foe = Nearest();
            // The scanner forgets nobody: only who was seen a moment ago is a fight.
            bool hot = _contacts.Exists(c => c.Rel == Enemy && _time - c.SeenT < ContactKeep);
            Title(_why.Length > 0 && Flying ? _why : _neut ? "WALKA: NEUTRALNI" : Now, hot || Seen || _neut ? CRed : CGreen);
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
            Line(2, "", "wrog", hot ? CRed : CGray, (foe != null ? Num(Far(foe)) + " m" : "brak") + ", kontakty " + _contacts.Count);
            Line(3, Item + "AmmoMagazine/LargeCalibreAmmo", "dziala", Level(_shots, LowShots), _shots.ToString());
        }

        void HudEnergy()
        {
            Title(_sensOk ? "ENERGIA" : "BEZ CZUJNIKA", _sensOk ? CBlue : CYellow);      // without it no flee
            Line(0, "IconEnergy", "", Level(_charge, LowCharge), Pct(_charge), _charge);
            Line(1, Item + "Ingot/Uranium", _reacOn ? "praca" : "uran", Level(_uran, LowUran), Num(_uran) + " kg");
            Line(2, Hydro, "silnik", _engDead ? CRed : _engOn ? CYellow : CGray, EngText());
            Line(3, "", "skok", _jump >= 0.999 ? CGreen : CYellow, _jump >= 0.999 ? "GOTOWY" : Pct(_jump));
        }

        string EngText() { return _engDead ? "NIEDOSTEPNY" : _engOn ? "PRACUJE" : "wyl"; }

        void HudGas()
        {
            Title(Attached ? "ZADOKOWANY" : DockHasPort ? "PORT: " + Num(Vector3D.Distance(_p, _dpMsg.Item1.Translation)) + " m" : _dokOk ? "DOK: " + Num(Vector3D.Distance(_p, _dok)) + " m" : "PORT: -", CBlue);
            Tile(0, Hydro, Level(_h2, LowGas), Pct(_h2), _h2);
            Tile(1, "IconOxygen", Level(_o2, LowGas), Pct(_o2), _o2);
            Tile(2, Item + "Ore/Ice", _ice >= IceMin ? CWhite : CYellow, Num(_ice) + " kg");
            Tile(3, "Danger", _hurt == 0 ? CGreen : Lame ? CRed : CYellow, _hurt.ToString());
            Tile(4, Item + "PhysicalGunObject/WelderItem", _nhWho != 0 ? CBlue : _nhWant ? CYellow : CGray, _nhWho != 0 ? _time - _fxWorkT < 10 ? "spawa" : "leci" : _nhWant ? "wzywa" : "-");
            Tile(5, Item + "Component/RadioCommunication", LaserOn ? CGreen : _llFree ? CGray : CYellow, LaserOn ? "laser" : _llFree ? "wolny" : "brak");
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
