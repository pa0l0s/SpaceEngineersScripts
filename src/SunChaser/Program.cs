using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public class Program : MyGridProgram
    {
        /// Copy code from here

        // SunChaser - by Paolo
        // Keeps a solar atmospheric ship under the sun (Remote Control waypoint)
        // and lands it when the battery runs low. Ship setup, flight procedure,
        // config: see src/SunChaser/README.md. Paste-ready copy: tools/pbmin.py.
        // Arguments: start, stop, land, refresh.

        // ------- CONFIG -------
        const double LandBatPct = 0.30;        // land below this battery level (or lower if the descent needs more)
        const double WarnBatPct = 0.40;        // alarm in flight below this
        const double SunZenithDeg = 15;        // keep the sun this far from straight up, ahead of the ship
        const double SunDeadbandDeg = 3;
        const double SunMaxZenithDeg = 70;     // lower sun: light gets under the roof onto the walls' inner faces, bearing unreliable
        const double SpeedGain = 0.1;          // m/s per degree of sun error, per second
        const double SpeedStep = 0.5;          // max speed change per second (gentle on the horizontal thrusters)
        const double MinSpeed = 3;             // slower than this: RC off, hover on dampeners
        const double MaxSpeed = 100;
        static readonly bool TerrainFollow = true; // hold Clearance above the ground instead of the start altitude
        static readonly bool StartHigh = true;     // altitude mode at start: true = "wysoko", false = "nisko"
        const double TargetAtmEff = 0.5;       // "wysoko": climb / sink until the lift thrusters give this share of their thrust
        const double Clearance = 150;          // m above the ground / obstacles ahead
        const double ScanRange = 2000;         // m, camera ray length (a camera recharges 2000 m per second)
        const double ObstacleMemorySec = 20;   // forget an obstacle seen this long ago
        const double MaxClimbAhead = 2000;     // m, highest the waypoint goes above the ship
        const double WaypointAhead = 5000;
        // ECO mode (argument "eco"): no RC autopilot. Brake thrusters off, speed by
        // tilting the nose (lift thrusters push forward), then coast level.
        const double EcoMaxPitchDeg = 6;       // most nose-down (accelerate) / nose-up (slow down)
        const double EcoPitchGain = 0.5;       // degrees of pitch per m/s of speed error
        const double EcoSpeedDeadband = 2;     // m/s: closer than this = fly level and coast
        const double EcoPitchRate = 2;         // deg/s, how fast the pitch command may change
        const double EcoMaxClimb = 15, EcoMaxSink = 5;   // m/s vertical for terrain / altitude
        const double EcoMaxSpeed = 100;        // ECO top speed
        const double EcoSafeClimb = 8;         // obstacle needs a faster climb than this: brakes on, nose up, full climb
        const double GyroGain = 1.0, GyroMaxRate = 0.3;  // rad/s per rad of error, max rad/s
        const double AssistRate = 0.12, AssistDelay = 0.6;  // asyst: max rad/s back to level; s after the pilot lets go
        static readonly bool AssistAvoid = true;   // asyst: obstacle ahead along the flight path = lift thrusters climb over it
        const double AssistClearance = 60;     // m above obstacles ahead
        const double AssistLookSec = 15;       // obstacles closer than this many seconds of flight count
        const double AssistMaxClimb = 20;      // m/s, fastest climb it commands
        const double EcoTurnRate = 3;          // deg/s the ECO heading may turn (gentle, no swinging)
        const double AttitudeSign = -1;        // SE gyro override polarity; flip if the ship turns away     // m, far enough that the RC never brakes for it
        const double HeadingDeadbandDeg = 2;   // move the waypoint only when the sun bearing changes more
        const double DescentSpeed = 5;         // m/s down while descending, slowest (near the ground)
        const double DescentMaxSpeed = 25;     // m/s down while high up
        const double DescentBrakeShare = 0.3;  // share of the spare lift used to plan the braking before FlareAlt
        const double FlareAlt = 30;            // m above ground: slow down for touchdown
        const double FlareSpeed = 1;           // m/s down near the ground
        const double ChuteAlt = 300;           // open parachutes below this altitude ...
        const double ChuteSpeed = 20;          // ... when falling faster than this
        const double LandEnergyMargin = 1.5;   // battery kept for the descent = need x this
        static readonly bool GenControl = true; // O2/H2 generator: on when a tank type drops below GenOnPct, off when all are full
        const double GenOnPct = 0.30, GenOffPct = 0.98;
        static readonly bool H2Engine = true;   // hydrogen engine = backup: on below H2OnPct when the sun does not cover use (shade, night,
        const double H2OnPct = 0.30, H2OffPct = 0.60;   // emergency), off at H2OffPct or when the sun does; argument "h2" = on by hand
        static readonly bool ExtraScreens = true;   // cockpit screens left after HUD + keyboard: 1st = turret target, 2nd = hydrogen engine
        const string Tag = "[Sun]";            // alarm lights + sound block
        const double EnemyHoldSec = 5;         // enemy alarm stays this long after the last turret target
        static readonly bool Flee = true;       // in flight: enemy seen = fly high, away from it, keep it FleeNear-FleeFar m behind
        const double FleeNear = 1000, FleeFar = 1400, FleeHoldSec = 30;   // m, m; s after the last sighting before the sun again
        const double FleePitchDeg = 35, FleePitchRate = 10, FleeTurnRate = 15;   // flee flies ECO-style: nose down up to this (lift thrusters
                                                                              // push forward too; less if they could not hold the height), deg/s
        const string ScreenTag = "[SunChaser]";
        // Alarm lights per reason: color, blink interval s, blink length %. Sound block: sound name part, loop s.
        static readonly Color ColLand = new Color(255, 90, 0), ColAmmo = new Color(255, 210, 0), ColLowBat = new Color(255, 0, 0), ColEnemy = new Color(170, 0, 255);
        // [Sun] lights without an alarm show the mode, steady: stop / auto low / auto high / ECO low / ECO high.
        static readonly Color ColStop = new Color(255, 255, 255), ColAutoLow = new Color(0, 255, 40), ColAutoHigh = new Color(0, 90, 255),
            ColEcoLow = new Color(0, 255, 220), ColEcoHigh = new Color(255, 80, 160), ColAssist = new Color(200, 255, 0);
        static readonly bool CockpitHud = true; // graphic HUD on the main cockpit's screens 1-3 (industrial: the 3 top ones)
        static readonly bool KeyLegend = true;   // cockpit keyboard screen: what each [Sun] light color means
        static readonly bool DockCharge = true;  // docked and nobody at the controls = batteries on Recharge, else Auto
        const double CloudMemorySec = 600;      // storm: fly by the remembered sun at most this long
        const int HudFirstSurface = 0;          // first of the 3 cockpit screens used
        // ----------------------

        enum St { Off, Chase, Descend, Flare, Landed }


        St _st = St.Off;
        IMyRemoteControl _rc;
        IMyShipController _pit;
        readonly List<IMySolarPanel> _panels = new List<IMySolarPanel>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<double> _thrMW = new List<double>(), _pRated = new List<double>();   // per block, from Refresh
        readonly List<int> _pAxis = new List<int>();   // panel normal along RC axis 0 up, 2 forward, 4 right; -1 none
        bool _gone;   // a key block was destroyed / removed: Recompile
        double _msSum, _msAvg, _msFull; int _msN; bool _fullPrev; string _load = "";
        readonly List<IMyThrust> _lift = new List<IMyThrust>();
        readonly List<IMyThrust> _horiz = new List<IMyThrust>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyLightingBlock> _lights = new List<IMyLightingBlock>();
        readonly List<IMyParachute> _chutes = new List<IMyParachute>();
        readonly List<IMyLargeTurretBase> _turrets = new List<IMyLargeTurretBase>();   // optional: enemy alarm
        readonly List<IMySensorBlock> _sensors = new List<IMySensorBlock>();
        readonly List<IMyLandingGear> _gears = new List<IMyLandingGear>();
        readonly List<IMyTextSurface> _screens = new List<IMyTextSurface>();
        readonly List<IMyTextSurface> _hud = new List<IMyTextSurface>();
        IMyTextSurface _keys;   // cockpit keyboard screen: light color legend
        readonly List<IMyTextSurface> _extra = new List<IMyTextSurface>();   // spare cockpit screens: target, hydrogen engine
        readonly List<IMyPowerProducer> _h2e = new List<IMyPowerProducer>();
        bool _engOn, _engKnown, _engForce;
        double _engMW, _engMaxMW;
        string _engWhy = "";
        readonly StringBuilder _hb = new StringBuilder();
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        IMySoundBlock _sound;
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();
        readonly List<IMyShipController> _ctrl = new List<IMyShipController>();
        bool _docked, _dockFull;
        int _undockRun = -1;   // run in which `undock` lets go
        string _dockMsg = "";
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyThrust> _ecoOff = new List<IMyThrust>();   // brake thrusters ECO switched off
        bool _eco, _high = StartHigh;
        Vector3D _ecoDir;   // ECO heading flown now, turns toward _wpDir at EcoTurnRate
        double _ecoPitch, _ecoVz;   // deg nose-down, m/s vertical target
        IMyCameraBlock _camF, _camD;   // forward (terrain ahead), down (ground below)
        readonly List<IMyCameraBlock> _cams = new List<IMyCameraBlock>();
        readonly List<Vector3D> _hits = new List<Vector3D>();
        readonly List<double> _hitT = new List<double>();
        // Ray angles below (+) / above (-) the horizon: rays above find peaks higher than the ship.
        static readonly double[] ScanDeg = { 3, -4, 7, 0, 12, -10, 18, 2, 25, -18, 34, 5 };
        readonly List<IMyThrust> _ecoBrakes = new List<IMyThrust>();
        bool _danger;
        int _scanStep;
        double _groundCam = -1, _wpAbove;
        readonly StringBuilder _sb = new StringBuilder();
        string _missing = "", _status = "", _text = "";
        double _stillSince = -1, _time, _sinkCmd;

        // sun
        double _solarMW, _solarRatedMW, _zenithDeg;
        Vector3D _sunHoriz, _up;
        // Storm / cloud: sun directions (world) and wall light of the last minute.
        readonly Queue<Vector3D> _sunHist = new Queue<Vector3D>();
        readonly Queue<double> _wallHist = new Queue<double>(), _sunHistT = new Queue<double>();
        Vector3D _sunMem;
        double _cloudT;
        bool _cloud;
        bool _sunOk, _sunLow, _sunDir, _hasGrav;   // _sunDir: _sunHoriz valid (also for a low sun, less reliable)
        // power / flight
        readonly List<IMyPowerProducer> _prod = new List<IMyPowerProducer>();   // every producer but batteries
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyTerminalBlock> _inv = new List<IMyTerminalBlock>();   // blocks with an inventory
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        double _iceKg;
        double _useMW, _o2Fill = -1, _h2Fill = -1;   // whole-ship consumption; tank fill (-1 = no tank)
        bool _genOn, _genKnown;
        double _invMult = 1;   // server inventory multiplier: kg of items per kg the ship feels
        double _cargo, _weight, _liftRated;   // kg, N, N (lift thrusters' thrust in dense air)
        double _altSea, _atmEff;   // m above sea level; lift thrusters' effective / rated thrust (air density)
        double _batNet;   // MW into storage (+ = charging), measured from the stored energy
        readonly Queue<double> _eT = new Queue<double>(), _eE = new Queue<double>();
        double _batPct, _batMax, _hoverMW, _liftMW, _horizMW, _altSurface, _vVert, _speed, _mass, _tiltDeg;
        // chase
        double _vCmd, _cruiseR;
        Vector3D _wpDir, _wp, _center;
        bool _alarm;
        int _run;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            Refresh();
            ReleaseAll();
            ThrustersOn();   // recompile / reload mid-ECO: brakes back on for sure
            var parts = (Storage ?? "").Split('\n');
            if (parts.Length > 1)      // ECO was on: switch its brake thrusters back on
                foreach (var id in parts[1].Split(','))
                {
                    long v; if (!long.TryParse(id, out v)) continue;
                    var t = GridTerminalSystem.GetBlockWithId(v) as IMyThrust;
                    if (t != null) t.Enabled = true;
                }
            Storage = "";
        }

        public void Save()
        {
            _sb.Clear();
            _sb.Append('\n');   // first line was the old light backup, kept so the format stays the same
            for (int i = 0; i < _ecoOff.Count; i++) _sb.Append(_ecoOff[i].EntityId).Append(',');
            Storage = _sb.ToString();
        }

        public void Main(string arg, UpdateType u)
        {
            arg = (arg ?? "").Trim().ToLowerInvariant();
            if (arg.Length > 0) Command(arg);
            _run++;
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            // Blocks are looked up only at compile (or "refresh"): a rebuilt ship needs Recompile.
            if (!_gone && _run % 12 == 0 && KeyBlockGone()) { _gone = true; _missing = "zmiana statku - Recompile\n" + _missing; }
            // Load meter: LastRunTimeMs is the previous run. Average over 60 runs (10 s) =
            // what the server pays; a full tick = what every run cost before the parked mode.
            double ms = Runtime.LastRunTimeMs;
            _msSum += ms; if (++_msN >= 60) { _msAvg = _msSum / _msN; _msSum = 0; _msN = 0; }
            if (_fullPrev) _msFull = _msFull <= 0 ? ms : _msFull * 0.8 + ms * 0.2;
            _fullPrev = false;
            bool sec = _run % 6 == 0;
            // Parked (stop / landed / docked, no assist, standing still): the whole tick once a
            // second - less load on the server; commands still act at once.
            // Not with an enemy / pending sound, nor docked with a pilot in the seat (batteries must leave Recharge at once).
            if (!sec && arg.Length == 0 && _undockRun < 0 && (_st == St.Off || _st == St.Landed) && !_assist && (_docked || _speed < 2)
                && !_enemy && _tgtN == 0 && !_soundPending && !(_docked && Pilot()))
            {
                Echo(_text); Echo(_load);
                return;
            }
            _fullPrev = true;

            if (sec || _undockRun >= 0 || _docked) DockTick();
            if (_run % (_enemy ? 2 : 6) == 0) EnemyTick();   // before ChaseTick: flee starts in the same tick; no enemy = once a second
            if (_rc != null && !_rc.Closed)
            {
                Measure(sec);
                if (_run % 6 == 0) { SolveSun(); if (_st == St.Chase) ChaseTick(); }
                if (_st == St.Descend || _st == St.Flare) LandTick();
                if ((_st == St.Chase && TerrainFollow) || _st == St.Descend || _st == St.Flare) ScanTerrain();   // down camera = real ground while landing   // every run, limited by the camera's charge
                if (_st == St.Chase && _eco) EcoFly();
                if (_assist) AssistTick();
                if (_avoid && !_assist) AvoidFree();
                Chutes();
            }
            else if (_st != St.Off || _assist)
            {
                // RC destroyed or removed: hand control back at once.
                AssistOff(); ReleaseAll(); _st = St.Off; _status = "brak RC - stop";
            }
            Alarm(_enemy ? AEnemy : _st == St.Chase && _alarm ? ALowBat : _noAmmo ? AAmmo : _st == St.Descend || _st == St.Flare ? ALand : 0);
            if (_run % 6 == 0) { GenTick(); EngineTick(); Show(); }
            // Every sprite change is sent to each player nearby: 3x a second only with an enemy.
            int hz = _enemy || _tgtN > 0 ? 2 : 6;
            if (_keys != null && _run % hz == 0) KeyLegendDraw(_keys);   // the active word pulses
            if (_extra.Count > 0 && _run % hz == 0) HudTarget(_extra[0]);
            Echo(_text);   // the PB clears Echo every run
            if (sec) _load = "Runtime sr. " + _msAvg.ToString("0.000") + " ms, pelny cykl " + _msFull.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount;
            Echo(_load);
        }

        void Command(string arg)
        {
            switch (arg)
            {
                case "refresh": Refresh(); _status = "odswiezono"; break;
                case "stop": AssistOff(); ReleaseAll(); ThrustersOn(); SetState(St.Off); _status = "stop - sterujesz ty"; break;
                case "land":
                    if (_rc == null || _rc.Closed) { _status = "brak RC"; break; }
                    SetState(St.Descend); _status = "laduje (reczne)"; break;
                case "undock": Undock(); break;
                case "h2": _engForce = !_engForce; _status = _engForce ? "silnik H2: recznie do " + (H2OffPct * 100).ToString("0") + "%" : "silnik H2: auto"; break;
                case "asyst": case "assist":
                    if (_assist) AssistOff(); else if (_st != St.Off && _st != St.Landed) _status = "asyst tylko gdy sterujesz ty (stop)";
                    else { _assist = true; _assistQuiet = _time; _status = "asyst: puszczasz - wraca do pionu"; }
                    break;
                case "start": Start(false); break;
                case "eco": case "start eco": Start(true); break;
                case "wysoko": case "high": _high = true; _wp = Vector3D.Zero; _status = "tryb: wysoko (" + (TargetAtmEff * 100).ToString("0") + "% ciagu)"; break;
                case "nisko": case "low": _high = false; _wp = Vector3D.Zero; _status = "tryb: nisko (" + Clearance.ToString("0") + " m nad gruntem)"; break;
                default: _status = "nieznane: " + arg; break;
            }
        }

        void SetState(St s)
        {
            if (s != St.Off && s != St.Landed) AssistOff();   // its overrides must not reset the autopilot's
            if (s == St.Descend && _st != St.Flare)
            {
                EcoOff();   // brakes back on: dampeners must stop the forward speed
                _rc.SetAutoPilotEnabled(false);
                Dampeners(true);
            }
            if (s == St.Landed || s == St.Off) ReleaseAll();
            _st = s;
        }

        // Hand everything back to the pilot: no override, RC off, dampeners on.
        void ReleaseAll()
        {
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].ThrustOverridePercentage = 0;
            if (_rc != null && !_rc.Closed) _rc.SetAutoPilotEnabled(false);
            EcoOff();
            Dampeners(true);
        }

        // Every thruster that ECO may switch off (pushing backward or down) back on,
        // whether or not this run of the script switched it off.
        void ThrustersOn()
        {
            IMyTerminalBlock r = _rc != null && !_rc.Closed ? (IMyTerminalBlock)_rc : _pit;
            if (r == null || r.Closed) return;
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (t.Closed || t.Enabled) continue;
                Vector3D push = t.WorldMatrix.Backward;
                if (Vector3D.Dot(push, r.WorldMatrix.Forward) < -0.9 || Vector3D.Dot(push, r.WorldMatrix.Up) < -0.9) t.Enabled = true;
            }
        }

        void EcoOff()
        {
            for (int i = 0; i < _ecoOff.Count; i++) if (!_ecoOff[i].Closed) _ecoOff[i].Enabled = true;
            _ecoOff.Clear(); _ecoBrakes.Clear(); _danger = false;
            ThrustersOn();   // also brakes the list missed (switched off before a reload, when the grid was not loaded yet)
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed) { _gyros[i].GyroOverride = false; _gyros[i].Pitch = _gyros[i].Yaw = _gyros[i].Roll = 0; }
            _eco = false;
        }

        void Dampeners(bool on)
        {
            if (_rc != null && !_rc.Closed) _rc.DampenersOverride = on;
            if (_pit != null && !_pit.Closed) _pit.DampenersOverride = on;
        }

        // =====================================================================
        // Blocks
        // =====================================================================

        // =====================================================================
        // Docking: charge from the station, never leave with a dead battery
        // =====================================================================

        bool Docked()
        {
            for (int i = 0; i < _cons.Count; i++)
            {
                var c = _cons[i];
                if (c.Closed || c.Status != MyShipConnectorStatus.Connected) continue;
                if (c.OtherConnector != null && c.OtherConnector.CubeGrid != c.CubeGrid) return true;
            }
            return false;
        }

        static void Charge(IMyBatteryBlock b, ChargeMode m)
        {
            if (!b.Closed && b.ChargeMode != m) b.ChargeMode = m;
        }

        // A battery on Recharge gives no power: undocked like that the thrusters take what
        // the sun gives, the PB dies and cannot switch it back. So Recharge only while
        // nobody sits at the controls - whoever flies off sits down first.
        void DockTick()
        {
            if (_undockRun >= 0)   // `undock`: batteries already on Auto, let go one run later
            {
                for (int i = 0; i < _bats.Count; i++) Charge(_bats[i], ChargeMode.Auto);
                if (_run == _undockRun) for (int i = 0; i < _cons.Count; i++) if (!_cons[i].Closed) _cons[i].Disconnect();
                if (_run >= _undockRun + 2) _undockRun = -1;
                return;
            }
            if (!DockCharge) return;
            bool was = _docked;
            _docked = Docked();
            if (!_docked)
            {
                // Also after a recompile or a blackout: flying on Recharge is never right.
                for (int i = 0; i < _bats.Count; i++)
                    if (!_bats[i].Closed && _bats[i].ChargeMode == ChargeMode.Recharge) _bats[i].ChargeMode = ChargeMode.Auto;
                _dockFull = false; _dockMsg = "";
                return;
            }
            if (_st != St.Off) SetState(St.Off);
            if (!was) _status = "";

            double stored = 0, max = 0;
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (b.Closed || !b.IsFunctional) continue;
                stored += b.CurrentStoredPower; max += b.MaxStoredPower;
            }
            double pct = max > 0 ? stored / max : 1;
            _dockFull = pct > (_dockFull ? 0.95 : 0.99);
            bool pilot = false;
            for (int i = 0; i < _ctrl.Count; i++) if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl) pilot = true;
            bool charge = !_dockFull && !pilot;
            for (int i = 0; i < _bats.Count; i++) Charge(_bats[i], charge ? ChargeMode.Recharge : ChargeMode.Auto);
            _dockMsg = _dockFull ? "bateria pelna" : charge ? "laduje baterie" : "wstan z fotela - naladuje";
        }

        // Safe undocking: batteries on Auto first, then let go.
        void Undock()
        {
            _undockRun = _run + 2;   // Main adds 1 before DockTick
            _status = "odlaczono";
        }

        // A seat, RC, camera or screen was removed (rebuild): look for the new one soon.
        bool KeyBlockGone()
        {
            for (int i = 0; i < _cons.Count; i++) if (_cons[i].Closed) return true;
            return _rc == null || _rc.Closed || _pit == null || _pit.Closed || (CockpitHud && _hud.Count == 0)
                || (TerrainFollow && (_camF == null || _camF.Closed)) || (_camD != null && _camD.Closed);
        }

        void Refresh()
        {
            _gone = false; _litN = -1;
            _rc = null; _pit = null; _sound = null; _cons.Clear(); _ctrl.Clear();
            _panels.Clear(); _thr.Clear(); _bats.Clear(); _lights.Clear(); _chutes.Clear(); _turrets.Clear();
            _sensors.Clear(); _gears.Clear(); _screens.Clear(); _cams.Clear(); _gyros.Clear(); _prod.Clear(); _gens.Clear(); _tanks.Clear(); _inv.Clear(); _genKnown = false; _h2e.Clear(); _engKnown = false;
            _tmp.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                bool tagged = b.CustomName.Contains(Tag);
                if (b.HasInventory) _inv.Add(b);
                var ct = b as IMyShipController; if (ct != null) _ctrl.Add(ct);
                var rc = b as IMyRemoteControl;
                if (rc != null) { if (_rc == null) _rc = rc; continue; }
                var sc = b as IMyShipController;
                if (sc != null && (_pit == null || sc.IsMainCockpit)) _pit = sc;
                if (b.CustomName.Contains(ScreenTag))
                {
                    var sp = b as IMyTextSurfaceProvider;
                    if (sp != null && sp.SurfaceCount > 0) _screens.Add(sp.GetSurface(0));
                }
                if (sc != null) continue;
                var con = b as IMyShipConnector; if (con != null) { _cons.Add(con); continue; }
                var cam = b as IMyCameraBlock; if (cam != null) { _cams.Add(cam); continue; }
                var gy = b as IMyGyro; if (gy != null) { _gyros.Add(gy); continue; }
                var pp = b as IMyPowerProducer; if (pp != null && !(b is IMyBatteryBlock)) _prod.Add(pp);
                if (pp != null && b.BlockDefinition.TypeIdString.Contains("HydrogenEngine")) _h2e.Add(pp);
                var gen = b as IMyGasGenerator; if (gen != null) { _gens.Add(gen); continue; }
                var tank = b as IMyGasTank; if (tank != null) { _tanks.Add(tank); continue; }
                var pnl = b as IMySolarPanel; if (pnl != null) { _panels.Add(pnl); continue; }
                var t = b as IMyThrust; if (t != null) { _thr.Add(t); continue; }
                var bat = b as IMyBatteryBlock; if (bat != null) { _bats.Add(bat); continue; }
                var ch = b as IMyParachute; if (ch != null) { _chutes.Add(ch); continue; }
                var tu = b as IMyLargeTurretBase; if (tu != null) { _turrets.Add(tu); continue; }
                var se = b as IMySensorBlock; if (se != null) { _sensors.Add(se); continue; }
                var g = b as IMyLandingGear; if (g != null) { _gears.Add(g); continue; }
                var l = b as IMyLightingBlock; if (l != null && tagged) { _lights.Add(l); continue; }
                var snd = b as IMySoundBlock; if (snd != null && tagged && _sound == null) { _sound = snd; continue; }
            }
            _hud.Clear(); _keys = null;
            var hp = _pit as IMyTextSurfaceProvider;
            // 3 screens = full HUD; a seat with 1-2 screens gets one view with icons.
            int nHud = !CockpitHud || hp == null ? 0 : hp.SurfaceCount >= HudFirstSurface + 3 ? 3 : Math.Min(hp.SurfaceCount, 1);
            if (nHud > 0)
                for (int k = 0; k < nHud; k++)
                {
                    var hs = hp.GetSurface(nHud == 3 ? HudFirstSurface + k : 0);
                    hs.ContentType = ContentType.SCRIPT; hs.Script = ""; hs.ScriptBackgroundColor = Color.Black;
                    _hud.Add(hs);
                    _screens.Remove(hs);
                }
            // Keyboard screen (found by its name; a 4-screen seat: the 4th) = color legend.
            if (KeyLegend && nHud == 3)
            {
                for (int k = 0; k < hp.SurfaceCount && _keys == null; k++)
                {
                    string dn = hp.GetSurface(k).DisplayName.ToLowerInvariant();
                    if (dn.Contains("keyboard") || dn.Contains("klawiat")) _keys = hp.GetSurface(k);
                }
                if (_keys == null && hp.SurfaceCount == HudFirstSurface + 4) _keys = hp.GetSurface(HudFirstSurface + 3);
                if (_keys != null && _hud.Contains(_keys)) _keys = null;
                if (_keys != null) { _keys.ContentType = ContentType.SCRIPT; _keys.Script = ""; _keys.ScriptBackgroundColor = Color.Black; _screens.Remove(_keys); }
            }
            // Screens still free (large cockpit: the 2 bottom ones) = target, hydrogen engine.
            _extra.Clear();
            if (ExtraScreens && nHud == 3)
                for (int k = HudFirstSurface + 3; k < hp.SurfaceCount && _extra.Count < 2; k++)
                {
                    var es = hp.GetSurface(k);
                    string dn = es.DisplayName.ToLowerInvariant();
                    if (es == _keys || dn.Contains("keyboard") || dn.Contains("klawiat")) continue;
                    es.ContentType = ContentType.SCRIPT; es.Script = ""; es.ScriptBackgroundColor = Color.Black;
                    _extra.Add(es); _screens.Remove(es);
                }
            for (int i = 0; i < _screens.Count; i++)
            {
                _screens[i].ContentType = ContentType.TEXT_AND_IMAGE;
                _screens[i].Font = "Monospace";
            }
            // Cameras by direction: along the RC's forward = terrain ahead, along its down = ground.
            _camF = _camD = null;
            for (int i = 0; _rc != null && i < _cams.Count; i++)
            {
                var c = _cams[i]; Vector3D d = c.WorldMatrix.Forward;
                if (!c.IsFunctional) continue;   // not welded up yet
                if (_camF == null && Vector3D.Dot(d, _rc.WorldMatrix.Forward) > 0.9) { _camF = c; c.EnableRaycast = true; }
                else if (_camD == null && Vector3D.Dot(d, _rc.WorldMatrix.Down) > 0.9) { _camD = c; c.EnableRaycast = true; }
            }
            _thrMW.Clear();
            for (int i = 0; i < _thr.Count; i++) _thrMW.Add(ThrMW(_thr[i]));
            _pRated.Clear(); _pAxis.Clear();
            for (int i = 0; i < _panels.Count; i++)
            {
                var p = _panels[i];
                _pRated.Add(PanelRatedMW(p));
                int ax = -1;
                if (_rc != null && p.CubeGrid != _rc.CubeGrid) ax = -2;   // on a rotor / hinge: axis each time
                else if (_rc != null)
                {
                    var m = _rc.WorldMatrix; Vector3D n = p.WorldMatrix.Forward;
                    if (Math.Abs(Vector3D.Dot(n, m.Up)) > 0.9) ax = 0;
                    else if (Math.Abs(Vector3D.Dot(n, m.Forward)) > 0.9) ax = 2;
                    else if (Math.Abs(Vector3D.Dot(n, m.Right)) > 0.9) ax = 4;
                }
                _pAxis.Add(ax);
            }
            _missing = "";
            if (_rc == null) _missing += "brak Remote Control\n";
            else if (TerrainFollow && _camF == null) _missing += "brak kamery do przodu\n";
            CountIce();
            if (_panels.Count == 0) _missing += "brak paneli slonecznych\n";
            if (_bats.Count == 0) _missing += "brak baterii\n";
        }

        // =====================================================================
        // Measurements: gravity, altitude, mass, power
        // =====================================================================

        // full = also mass, batteries, consumption (once a second is enough for those).
        void Measure(bool full = true)
        {
            var g = _rc.GetNaturalGravity();
            _hasGrav = g.LengthSquared() > 0.01;
            if (!_hasGrav) return;
            _up = -Vector3D.Normalize(g);
            var vel = _rc.GetShipVelocities().LinearVelocity;
            _vVert = Vector3D.Dot(vel, _up);
            _speed = vel.Length();
            _rc.TryGetPlanetElevation(MyPlanetElevation.Surface, out _altSurface);
            _rc.TryGetPlanetElevation(MyPlanetElevation.Sealevel, out _altSea);
            _rc.TryGetPlanetPosition(out _center);
            if (full || _mass <= 0)
            {
                var sm = _rc.CalculateShipMass();
                _mass = sm.PhysicalMass;
                double felt = sm.PhysicalMass - sm.BaseMass;
                if (felt > 5) _invMult = MathHelper.Clamp((sm.TotalMass - sm.BaseMass) / felt, 1, 100);   // empty ship: keep the last one
                _cargo = Math.Max(0, sm.TotalMass - sm.BaseMass);   // kg of items, as the inventory shows
            }
            _tiltDeg = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(_rc.WorldMatrix.Up, _up), -1, 1)));

            // Lift = thrusters pushing up against gravity; horizontal = pushing sideways.
            _lift.Clear(); _horiz.Clear();
            double liftMax = 0, liftMWMax = 0, liftRated = 0;
            _liftMW = _horizMW = 0;
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (t.Closed || !t.IsFunctional) continue;
                double d = Vector3D.Dot(t.WorldMatrix.Backward, _up);
                double mw = _thrMW[i];
                // Measured in game: an atmospheric thruster's power follows the thrust it
                // actually gives (kN), not its % of the thinned-air maximum - so thin air
                // cuts the reserve, not the efficiency.
                double load = t.MaxThrust > 0 ? t.CurrentThrust / t.MaxThrust : 0;
                if (d > 0.9)
                {
                    _lift.Add(t);
                    if (t.IsWorking) { liftMax += t.MaxEffectiveThrust; liftMWMax += mw; liftRated += t.MaxThrust; }
                    _liftMW += mw * load;
                }
                else if (Math.Abs(d) < 0.3) { _horiz.Add(t); _horizMW += mw * load; }
            }
            _atmEff = liftRated > 0 ? liftMax / liftRated : 0;
            double weight = _mass * g.Length();
            _weight = weight; _liftRated = liftRated;
            _hoverMW = liftMax > 0 && liftRated > 0 ? liftMWMax * weight / liftRated : 0;
            if (!full) return;

            double stored = 0, bin = 0, bout = 0; _batMax = 0;
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (b.Closed || !b.IsFunctional) continue;
                stored += b.CurrentStoredPower; _batMax += b.MaxStoredPower;
                bin += b.CurrentInput; bout += b.CurrentOutput;
            }
            // Real balance = change of stored energy over the last 30 s (covers every
            // consumer and the charging loss). Until enough samples: input x 0.8 - output.
            _batNet = bin * 0.8 - bout;
            _eT.Enqueue(_time); _eE.Enqueue(stored);
            while (_eT.Count > 31) { _eT.Dequeue(); _eE.Dequeue(); }
            if (_eT.Count >= 6 && _time - _eT.Peek() > 4)
                _batNet = (stored - _eE.Peek()) * 3600 / (_time - _eT.Peek());
            _batPct = _batMax > 0 ? stored / _batMax : 0;

            // Whole-ship consumption = what every producer gives + battery out - battery in.
            // Counts any block, also ones added later (survival kit, generator, spotlight...).
            _useMW = bout - bin;
            for (int i = 0; i < _prod.Count; i++) if (!_prod[i].Closed) _useMW += _prod[i].CurrentOutput;
            if (_useMW < 0) _useMW = 0;
        }

        // Max power of an atmospheric thruster from the game files (the API has no value).
        static double ThrMW(IMyThrust t)
        {
            string s = t.BlockDefinition.SubtypeId;
            if (!s.Contains("Atmospheric")) return 0;
            bool large = t.CubeGrid.GridSizeEnum == MyCubeSize.Large;
            bool big = s.Contains("LargeAtmospheric") || s.Contains("LargeFlatAtmospheric");
            bool flat = s.Contains("Flat");
            if (large) return big ? (flat ? 6.7 : 16.8) : (flat ? 0.8 : 2.4);
            return big ? (flat ? 1.0 : 2.4) : (flat ? 0.2 : 0.6);
        }

        double LandThresholdPct()
        {
            if (_batMax <= 0) return LandBatPct;
            double sec = Math.Max(_altSurface, 0) / (DescentMaxSpeed * 0.5) + FlareAlt / FlareSpeed + 30;
            double needMWh = sec / 3600 * _hoverMW * LandEnergyMargin;
            return Math.Max(LandBatPct, needMWh / _batMax);
        }

        // =====================================================================
        // Sun direction from panel outputs
        // =====================================================================

        static double PanelRatedMW(IMySolarPanel p)
        {
            double mw = p.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 0.16 : 0.04;
            return p.BlockDefinition.SubtypeId.Contains("Corner") ? mw / 2 : mw;
        }

        // Panels are two-sided: output = rated x |n.s| x unshaded part. A wall
        // panel flush on the hull only gets light on its outer face, so the sun
        // component along an axis is r(+side) - r(-side), where the side comes
        // from WHERE the panel sits (relative to the center of mass), not from
        // which way the block was rotated. Axes = the Remote Control's frame.
        void SolveSun()
        {
            _solarMW = _solarRatedMW = 0;
            _sunOk = false; _sunLow = false; _sunDir = false;
            if (!_hasGrav) return;
            var m = _rc.WorldMatrix;
            Vector3D[] axis = { m.Up, m.Down, m.Forward, m.Backward, m.Right, m.Left };
            double[] sum = new double[6];
            int[] cnt = new int[6];
            double top = 0;   // best roof panel = the one nothing shades
            Vector3D com = _rc.CenterOfMass;
            for (int i = 0; i < _panels.Count; i++)
            {
                var p = _panels[i];
                if (p.Closed || !p.IsFunctional) continue;
                double rated = _pRated[i];
                _solarRatedMW += rated;
                if (!p.IsWorking) continue;
                double outMW = p.MaxOutput;
                _solarMW += outMW;
                int k = _pAxis[i];
                if (k == -2)
                {
                    Vector3D n = p.WorldMatrix.Forward;
                    for (int a = 0; a < 6 && k < 0; a += 2) if (Math.Abs(Vector3D.Dot(n, axis[a])) > 0.9) k = a;
                }
                if (k < 0) continue;
                int side = Vector3D.Dot(p.GetPosition() - com, axis[k]) >= 0 ? k : k + 1;
                sum[side] += outMW / rated; cnt[side]++;
                if (side == 0) top = Math.Max(top, outMW / rated);
            }
            double[] r = new double[6];
            for (int k = 0; k < 6; k++) r[k] = cnt[k] > 0 ? sum[k] / cnt[k] : 0;
            bool sides = cnt[2] > 0 && cnt[4] > 0 && cnt[5] > 0;   // the back wall is optional
            if (cnt[0] == 0 || !sides || (r[0] < 0.02 && !_cloud)) return;

            double sy = r[0] - r[1], sz = r[2] - r[3], sx = r[4] - r[5];
            bool sure = true;
            double wall = Math.Sqrt(sx * sx + sz * sz);
            top = Math.Min(top, 1);
            if (cnt[3] == 0) sure = NoBackWall(top, r[2], ref sx, out sy, out sz);
            Vector3D s = m.Up * sy + m.Forward * sz + m.Right * sx;
            if (s.LengthSquared() < 1e-6) return;
            s = Vector3D.Normalize(s);
            if (cnt[3] == 0) s = CloudFilter(s, m.Up, top, wall, sure);
            _zenithDeg = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(s, _up), -1, 1)));
            Vector3D h = s - _up * Vector3D.Dot(s, _up);
            if (h.Length() < 0.05) return;   // sun straight overhead: bearing unknown
            _sunHoriz = Vector3D.Normalize(h);
            _sunDir = true;
            if (_zenithDeg > SunMaxZenithDeg) { _sunLow = true; return; }
            _sunOk = true;
        }

        // Ship without a back wall, walls hanging under the roof edge (MicroSolarChaser):
        // the roof shades every wall that faces away from the sun. The angle from
        // vertical comes from the roof, the walls only give the bearing.
        // Returns false when the bearing is only a guess.
        static bool NoBackWall(double top, double front, ref double sx, out double sy, out double sz)
        {
            const double lit = 0.01;
            sy = top;
            double h = Math.Sqrt(1 - top * top);
            if (front > lit)
            {
                double len = Math.Sqrt(sx * sx + front * front);
                sz = h * front / len; sx = h * sx / len;
                return true;
            }
            else if (Math.Abs(sx) > lit)
            {
                // Beside or behind, exact bearing unknown: 110 deg to the lit side.
                // Enough to turn the right way until the front wall gets light.
                sz = -0.34 * h; sx = Math.Sign(sx) * 0.94 * h;
                return false;
            }
            // All walls dark: almost overhead (< 12 deg, the side does not matter) or behind.
            sz = h < 0.21 ? h : -h; sx = 0;
            return h < 0.21;
        }

        // A storm dims every panel at once, which looks like a low sun to the roof.
        // A really sinking sun is slow and lights the walls more; if the roof drops
        // while the walls do not brighten, keep the direction from before the storm.
        Vector3D CloudFilter(Vector3D s, Vector3D roof, double top, double wall, bool sure)
        {
            while (_sunHist.Count > 0 && _time - _sunHistT.Peek() > 60) { _sunHist.Dequeue(); _wallHist.Dequeue(); _sunHistT.Dequeue(); }
            if (_cloud)
            {
                if (top < 0.88 * Vector3D.Dot(roof, _sunMem) && _time - _cloudT < CloudMemorySec) return _sunMem;
                _cloud = false;
                _sunHist.Clear(); _wallHist.Clear(); _sunHistT.Clear();
            }
            else if (_sunHist.Count >= 5 && top < Vector3D.Dot(roof, _sunHist.Peek()) - 0.12 && wall < _wallHist.Peek() + 0.05)
            {
                _cloud = true; _cloudT = _time; _sunMem = _sunHist.Peek();
                return _sunMem;
            }
            if (sure) { _sunHist.Enqueue(s); _wallHist.Enqueue(wall); _sunHistT.Enqueue(_time); }
            return s;
        }

        // =====================================================================
        // CHASE: move the RC waypoint, keep the speed gentle
        // =====================================================================

        void Start(bool eco)
        {
            AssistOff();
            _fleeing = _fleeEco = false;
            if (_rc == null || _rc.Closed) { _status = "brak RC"; return; }
            if (Docked()) { _status = "najpierw odlacz konektor (undock)"; return; }
            ReleaseAll();          // e.g. start during a descent: drop the lift override
            _st = St.Off;
            Measure(); SolveSun(); // fresh data, also in the first second after a recompile
            if (!_hasGrav) { _status = "brak grawitacji"; return; }
            if (_batPct < LandThresholdPct()) { SetState(St.Descend); _status = "za malo baterii - laduje"; return; }
            if (!_sunOk) { _status = _sunLow ? "slonce za nisko - lec pod nie" : "nie widze slonca"; return; }
            _cruiseR = Vector3D.Distance(_rc.GetPosition(), _center);
            _vCmd = _speed;
            _wpDir = _sunHoriz;
            _wp = Vector3D.Zero;
            if (eco)
            {
                if (_gyros.Count == 0) { _status = "ECO: brak zyroskopu"; return; }
                EcoOn();
            }
            _st = St.Chase;
            _status = eco ? "ECO: gonie slonce" : "gonie slonce";
        }

        void EcoOn()
        {
            // Off: thrusters that push backward (brakes - the dampeners would eat the speed)
            // and down (the dampeners would fight every climb).
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (t.Closed || !t.Enabled) continue;
                Vector3D push = t.WorldMatrix.Backward;
                bool brake = Vector3D.Dot(push, _rc.WorldMatrix.Forward) < -0.9;
                if (brake || Vector3D.Dot(push, _up) < -0.9) { t.Enabled = false; _ecoOff.Add(t); }
                if (brake) _ecoBrakes.Add(t);
                }
                _eco = true; _ecoPitch = 0; _ecoVz = 0;
                // Start from where the nose points now and turn toward the sun slowly.
                Vector3D nf = _rc.WorldMatrix.Forward - _up * Vector3D.Dot(_rc.WorldMatrix.Forward, _up);
                _ecoDir = nf.LengthSquared() > 0.01 ? Vector3D.Normalize(nf) : _wpDir;
        }

        // Flee: high, the enemy straight behind; full speed when it is nearer than FleeNear,
        // slower when it falls back past FleeFar (the turret reaches it there). The last
        // known position is used while the turret has lost it.
        void FleeTick()
        {
            if (!_fleeing)
            {
                _fleeing = true; _fleeHighWas = _high; _high = true; _wp = Vector3D.Zero;
                _fleeEco = !_eco && _gyros.Count > 0;   // auto mode: fly ECO-style (tilt) for the escape
                if (_fleeEco) { _rc.SetAutoPilotEnabled(false); _rc.ClearWaypoints(); EcoOn(); }
            }
            Vector3D away = _rc.GetPosition() - _enemyPos;
            away -= _up * Vector3D.Dot(away, _up);
            if (away.LengthSquared() > 1) _wpDir = Vector3D.Normalize(away);
            double vmax = _eco ? EcoMaxSpeed : MaxSpeed;
            if (_enemyDist < FleeNear) _vCmd = vmax;
            else if (_enemyDist > FleeFar) _vCmd = Math.Max(MinSpeed + 1, _vCmd - SpeedStep * 4);
            _status = "UCIECZKA: wrog " + _enemyDist.ToString("0") + " m za nami";
            if (_eco) { EcoAltitude(); EcoTick(false); return; }
            // no gyro: the RC autopilot flies it
            double turn = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(_rc.WorldMatrix.Forward, _wpDir), -1, 1)));
            AutoFly(_wp == Vector3D.Zero || !_rc.IsAutoPilotEnabled || turn > 20 || Vector3D.Distance(_rc.GetPosition(), _wp) < WaypointAhead / 2);
        }

        void FleeEnd()
        {
            _fleeing = false; _high = _fleeHighWas; _wp = Vector3D.Zero;
            if (_fleeEco) { _fleeEco = false; EcoOff(); }   // back to the autopilot
            _status = "wrog zgubiony - wracam do slonca";
        }

        void ChaseTick()
        {
            _alarm = _batPct < WarnBatPct;
            if (_batPct < LandThresholdPct()) { SetState(St.Descend); _status = "bateria - laduje"; return; }
            if (Flee && _turrets.Count > 0 && _time - _enemySeen < FleeHoldSec) { FleeTick(); return; }
            if (_fleeing) FleeEnd();
            if (_eco) EcoAltitude();
            if (!_sunOk) return;   // dusk / cloud: keep course and speed

            // Sun behind us (bearing turned around): count the angle as negative,
            // slow down instead of turning back.
            bool ahead = Vector3D.Dot(_sunHoriz, _wpDir) >= 0;
            // Sun behind but still far from overhead: not an overshoot - the course is wrong, turn.
            if (!ahead && _zenithDeg > SunZenithDeg + 15) { _wpDir = _sunHoriz; _wp = Vector3D.Zero; ahead = true; }
            double zs = ahead ? _zenithDeg : -_zenithDeg;
            double err = zs - SunZenithDeg;
            if (Math.Abs(err) > SunDeadbandDeg)
                _vCmd += MathHelper.Clamp(SpeedGain * err, -SpeedStep, SpeedStep);
            _vCmd = MathHelper.Clamp(_vCmd, 0, _eco ? EcoMaxSpeed : MaxSpeed);
            if (_eco) { EcoTick(ahead); return; }

            if (_vCmd < MinSpeed)
            {
                if (_rc.IsAutoPilotEnabled) { _rc.SetAutoPilotEnabled(false); Dampeners(true); }
                return;
            }

            double turn = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(_sunHoriz, _wpDir), -1, 1)));
            bool newWp = _wp == Vector3D.Zero || !_rc.IsAutoPilotEnabled
                || Vector3D.Distance(_rc.GetPosition(), _wp) < WaypointAhead / 2;
            if (ahead && turn > HeadingDeadbandDeg) { _wpDir = _sunHoriz; newWp = true; }
            AutoFly(newWp);
        }

        // RC autopilot: a waypoint far ahead along _wpDir at the cruise altitude, speed _vCmd.
        void AutoFly(bool newWp)
        {
            if (TerrainFollow || _high)
            {
                double rT = AltRadius();
                if (_wp == Vector3D.Zero || Math.Abs(rT - Vector3D.Distance(_wp, _center)) > 20) newWp = true;
                if (newWp) _cruiseR = rT;
            }
            if (newWp)
            {
                Vector3D p = _rc.GetPosition() + _wpDir * WaypointAhead;
                _wp = _center + Vector3D.Normalize(p - _center) * _cruiseR;
                _rc.ClearWaypoints();
                _rc.AddWaypoint(_wp, "Slonce");
                _rc.FlightMode = FlightMode.OneWay;
                _rc.SetCollisionAvoidance(true);
                _rc.SetAutoPilotEnabled(true);
            }
            _rc.SpeedLimit = (float)_vCmd;
        }

        // =====================================================================
        // O2/H2 generator: fill the tanks, then off (it draws power even with full tanks)
        // =====================================================================

        // Ice in every inventory of the ship (cargo, generator, survival kit, cockpit...), every 10 s.
        void CountIce()
        {
            double kg = 0;
            for (int i = 0; i < _inv.Count; i++)
            {
                var b = _inv[i];
                if (b.Closed) continue;
                for (int k = 0; k < b.InventoryCount; k++)
                {
                    _items.Clear();
                    b.GetInventory(k).GetItems(_items, it => it.Type.TypeId == "MyObjectBuilder_Ore" && it.Type.SubtypeId == "Ice");
                    for (int j = 0; j < _items.Count; j++) kg += (double)_items[j].Amount;
                }
            }
            _iceKg = kg;
        }

        void GenTick()
        {
            double c2 = 0, f2 = 0, ch = 0, fh = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (t.Closed || !t.IsFunctional) continue;
                if (t.BlockDefinition.SubtypeId.Contains("Hydrogen")) { ch += t.Capacity; fh += t.Capacity * t.FilledRatio; }
                else { c2 += t.Capacity; f2 += t.Capacity * t.FilledRatio; }
            }
            _o2Fill = c2 > 0 ? f2 / c2 : -1; _h2Fill = ch > 0 ? fh / ch : -1;
            if (_run % 60 == 0) CountIce();
            if (!GenControl || _gens.Count == 0 || (c2 <= 0 && ch <= 0)) return;
            if (!_genKnown)
            {
                _genKnown = true; _genOn = false;
                for (int i = 0; i < _gens.Count; i++) if (_gens[i].Enabled) _genOn = true;
            }
            bool low = (_o2Fill >= 0 && _o2Fill < GenOnPct) || (_h2Fill >= 0 && _h2Fill < GenOnPct);
            bool full = (_o2Fill < 0 || _o2Fill >= GenOffPct) && (_h2Fill < 0 || _h2Fill >= GenOffPct);
            if (low) _genOn = true; else if (full) _genOn = false;
            for (int i = 0; i < _gens.Count; i++)   // also undoes a generator switched by hand
                if (!_gens[i].Closed && _gens[i].Enabled != _genOn) _gens[i].Enabled = _genOn;
        }

        // Hydrogen engine: charges the battery where the sun cannot (shade, night, storm) and saves
        // a ship whose battery runs low. Off when the sun covers the use again or the battery is full enough.
        void EngineTick()
        {
            _engMW = _engMaxMW = 0;
            for (int i = 0; i < _h2e.Count; i++)
            {
                var e = _h2e[i];
                if (e.Closed || !e.IsFunctional) continue;
                _engMW += e.CurrentOutput; _engMaxMW += e.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 5 : 0.5;
            }
            if (!H2Engine || _h2e.Count == 0 || _batMax <= 0) { _engWhy = ""; return; }
            if (!_engKnown)
            {
                _engKnown = true; _engOn = false;
                for (int i = 0; i < _h2e.Count; i++) if (_h2e[i].Enabled) _engOn = true;
            }
            double on = Math.Max(H2OnPct, LandThresholdPct() + 0.05);
            if (_h2Fill >= 0 && _h2Fill < 0.01) { _engOn = _engForce = false; _engWhy = "brak H2"; }
            else if (_docked) { _engOn = false; _engWhy = "zadokowany"; }
            else if (_batPct >= H2OffPct) { _engOn = _engForce = false; _engWhy = "bateria >" + (H2OffPct * 100).ToString("0") + "%"; }
            else if (_engForce) { _engOn = true; _engWhy = "recznie (h2)"; }
            else if (!_engOn && _batPct < on && _solarMW < _useMW) { _engOn = true; _engWhy = "slonca za malo"; }
            else if (_engOn && _solarMW > _useMW * 1.1) { _engOn = false; _engWhy = "slonce wystarcza"; }
            else if (!_engOn) _engWhy = "czeka <" + (on * 100).ToString("0") + "%";
            for (int i = 0; i < _h2e.Count; i++)   // also undoes an engine switched by hand
            {
                var e = _h2e[i];
                if (!e.Closed && e.Enabled != _engOn) e.Enabled = _engOn;
            }
        }

        // =====================================================================
        // ECO: once a second set heading, pitch and vertical target; EcoFly
        // applies them every run (gyros + lift thrust override).
        // =====================================================================

        void EcoTick(bool ahead)
        {
            if (ahead && Vector3D.Dot(_sunHoriz, _wpDir) < Math.Cos(MathHelper.ToRadians(HeadingDeadbandDeg))) _wpDir = _sunHoriz;
            Vector3D vel = _rc.GetShipVelocities().LinearVelocity;
            double vf = Vector3D.Dot(vel, _ecoDir);
            double err = _vCmd - vf;
            double max = EcoMaxPitchDeg, rate = EcoPitchRate;
            if (_fleeing)
            {
                // Tilt only as far as the lift thrusters still hold the weight (10% spare).
                double lift = _liftRated * _atmEff * 0.9;
                max = lift > _weight ? Math.Min(FleePitchDeg, MathHelper.ToDegrees(Math.Acos(_weight / lift))) : EcoMaxPitchDeg;
                rate = FleePitchRate;
            }
            double want = Math.Abs(err) < EcoSpeedDeadband ? 0 : MathHelper.Clamp(err * EcoPitchGain, -max, max);
            _ecoPitch += MathHelper.Clamp(want - _ecoPitch, -rate, rate);
        }

        // ECO vertical target, every second - also while the sun is unsure, so an old
        // climb command never keeps lifting the ship. Too high = sink slowly: denser air
        // lower down gives the lift thrusters more reserve.
        void EcoAltitude()
        {
            double vf = Vector3D.Dot(_rc.GetShipVelocities().LinearVelocity, _wpDir);
            double rShip = Vector3D.Distance(_rc.GetPosition(), _center);
            double rT = AltRadius();
            double diff = rT - rShip;
            // Climb rate that follows the line to a point WaypointAhead away at rT.
            double vz = diff * Math.Max(vf, 10) / WaypointAhead;
            if (diff < 0) vz = Math.Min(vz, diff * 0.01);   // also when slow / hovering: 1 % of the excess per second
            _ecoVz = MathHelper.Clamp(vz, -EcoMaxSink, EcoMaxClimb);
        }

        void EcoFly()
        {
            // Turn the flown heading toward the wanted one, at most EcoTurnRate per second.
            Vector3D cur = _ecoDir - _up * Vector3D.Dot(_ecoDir, _up);
            cur = cur.LengthSquared() > 1e-6 ? Vector3D.Normalize(cur) : _wpDir;
            double ang = Math.Acos(MathHelper.Clamp(Vector3D.Dot(cur, _wpDir), -1, 1));
            double step = MathHelper.ToRadians(_fleeing ? FleeTurnRate : EcoTurnRate) * Runtime.TimeSinceLastRun.TotalSeconds;
            if (ang <= step) _ecoDir = _wpDir;
            else
            {
                Vector3D side = _wpDir - cur * Vector3D.Dot(_wpDir, cur);
                side = side.LengthSquared() > 1e-6 ? Vector3D.Normalize(side) : Vector3D.Normalize(_up.Cross(cur));
                _ecoDir = Vector3D.Normalize(cur * Math.Cos(step) + side * Math.Sin(step));
            }
            // Obstacle ahead that needs a faster climb than EcoSafeClimb at this speed:
            // brakes on, nose up, full climb; speed command cut to what the climb allows.
            Vector3D pos = _rc.GetPosition();
            double rShip = Vector3D.Distance(pos, _center), vf = Math.Max(Vector3D.Dot(_rc.GetShipVelocities().LinearVelocity, _wpDir), 1);
            double need = 0, safeV = EcoMaxSpeed;
            for (int i = 0; i < _hits.Count; i++)
            {
                double d = Vector3D.Dot(_hits[i] - pos, _wpDir);
                // Emergency may eat half the clearance: small bumps are the terrain follower's job,
                // otherwise near rays over rough ground cut the speed for nothing.
                double h = Vector3D.Distance(_hits[i], _center) + Clearance * 0.5 - rShip;
                if (d <= 0 || h <= 0) continue;
                need = Math.Max(need, h * vf / d);
                safeV = Math.Min(safeV, d * EcoSafeClimb / h);
            }
            bool danger = need > EcoSafeClimb || (_danger && need > EcoSafeClimb * 0.5);
            if (danger != _danger)
            {
                for (int i = 0; i < _ecoBrakes.Count; i++) if (!_ecoBrakes[i].Closed) _ecoBrakes[i].Enabled = danger;
                _danger = danger;
                _status = danger ? "ECO: GORA! hamuje i wznosi" : "ECO: gonie slonce";
            }
            if (danger)
            {
                _vCmd = Math.Min(_vCmd, Math.Max(0, safeV * 0.7));
                _ecoPitch = -EcoMaxPitchDeg;
                Attitude(_ecoDir, _ecoPitch);
                LiftHold(EcoMaxClimb);
                return;
            }
            Attitude(_ecoDir, _ecoPitch);
            LiftHold(_ecoVz);
        }

        // Gyros: nose along the horizontal direction dir, pitched pitchDeg down, wings level.
        void Attitude(Vector3D dir, double pitchDeg, double maxRate = GyroMaxRate)
        {
            double p = MathHelper.ToRadians(pitchDeg);
            Vector3D fwd = dir * Math.Cos(p) - _up * Math.Sin(p);
            Vector3D up = _up * Math.Cos(p) + dir * Math.Sin(p);
            MatrixD wm = _rc.WorldMatrix;
            Vector3D err = (wm.Up.Cross(up) + wm.Forward.Cross(fwd)) * (AttitudeSign * GyroGain);
            if (err.Length() > maxRate) err = Vector3D.Normalize(err) * maxRate;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (g.Closed) continue;
                Vector3D l = Vector3D.TransformNormal(err, MatrixD.Transpose(g.WorldMatrix));
                g.Pitch = (float)l.X; g.Yaw = (float)l.Y; g.Roll = (float)l.Z; g.GyroOverride = true;
            }
        }

        // =====================================================================
        // Asyst: the pilot flies; when the stick is let go, the gyros slowly bring the
        // ship back level, keeping the heading. Any mouse / roll input hands them back.
        // =====================================================================

        bool _assist, _assistHold;
        double _assistQuiet;

        void AssistTick()
        {
            if (_st != St.Off && _st != St.Landed) { AssistOff(); return; }   // autopilot / landing took over
            IMyShipController c = null;
            for (int i = 0; i < _ctrl.Count && c == null; i++) if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl) c = _ctrl[i];
            bool locked = _docked;
            for (int i = 0; i < _gears.Count; i++) if (!_gears[i].Closed && _gears[i].IsLocked) locked = true;
            bool input = c != null && (c.RotationIndicator.LengthSquared() > 1e-4 || Math.Abs(c.RollIndicator) > 0.01);
            if (AssistAvoid && !locked && _hasGrav) Avoid(); else if (_avoid) AvoidFree();
            if (input || locked || !_hasGrav) _assistQuiet = _time;
            if (_time - _assistQuiet < AssistDelay) { AssistFree(); return; }
            Vector3D f = _rc.WorldMatrix.Forward - _up * Vector3D.Dot(_rc.WorldMatrix.Forward, _up);
            if (f.LengthSquared() < 0.01) f = _rc.WorldMatrix.Up - _up * Vector3D.Dot(_rc.WorldMatrix.Up, _up);   // nose straight up/down
            Attitude(Vector3D.Normalize(f), 0, AssistRate);
            _assistHold = true;
        }

        bool Pilot()
        {
            for (int i = 0; i < _ctrl.Count; i++) if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl) return true;
            return false;
        }

        void AssistFree()
        {
            if (!_assistHold) return;
            _assistHold = false;
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed) { _gyros[i].GyroOverride = false; _gyros[i].Pitch = _gyros[i].Yaw = _gyros[i].Roll = 0; }
        }

        // Obstacle ahead along the flight path (forward camera, same rays as the autopilot):
        // the lift thrusters climb fast enough to pass AssistClearance over it, then hold
        // the height 2 s and hand the thrusters back. The pilot keeps steering.
        bool _avoid; double _avoidT;

        void Avoid()
        {
            var v = _rc.GetShipVelocities().LinearVelocity;
            Vector3D h = v - _up * Vector3D.Dot(v, _up);
            double hs = h.Length(), need = 0;
            if (hs > 10)
            {
                _wpDir = h / hs;
                ScanTerrain();
                Vector3D pos = _rc.GetPosition();
                double rShip = Vector3D.Distance(pos, _center);
                for (int i = 0; i < _hits.Count; i++)
                {
                    Vector3D o = _hits[i] - pos;
                    double d = Vector3D.Dot(o, _wpDir);
                    if (d <= 0 || d > hs * AssistLookSec) continue;
                    o -= _wpDir * d + _up * Vector3D.Dot(o, _up);
                    if (o.LengthSquared() > 150 * 150) continue;   // seen before a turn: off the flight path now
                    double up = Vector3D.Distance(_hits[i], _center) + AssistClearance - rShip;
                    if (up > 0) need = Math.Max(need, up * hs / Math.Max(d, hs));   // m/s to be over it in time
                }
            }
            if (need > 0)
            {
                if (!_avoid) _status = "asyst: teren z przodu - wznosi";
                _avoid = true; _avoidT = _time;
                LiftHold(Math.Min(need * 1.3 + 1, AssistMaxClimb));
            }
            else if (_avoid && _time - _avoidT > 2) { AvoidFree(); _status = "asyst: teren czysty"; }
            else if (_avoid) LiftHold(0);   // hold the height
        }

        void AvoidFree()
        {
            if (!_avoid) return;
            _avoid = false;
            // All of them: a thruster may have left _lift (tilt, damage) still holding the override.
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].ThrustOverridePercentage = 0;
        }

        void AssistOff()
        {
            if (!_assist) return;
            AvoidFree();
            AssistFree();
            _assist = false;
            _status = "asyst wylaczony";
        }

        // Lift thrusters' override for a vertical speed target; false if none can lift.
        bool LiftHold(double target)
        {
            double liftMax = 0;
            for (int i = 0; i < _lift.Count; i++) if (_lift[i].IsWorking) liftMax += _lift[i].MaxEffectiveThrust;
            if (liftMax <= 0)
            {
                // Tilted too far: no thruster counts as lift - drop the override.
                for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].ThrustOverridePercentage = 0;
                return false;
            }
            double cosT = Math.Max(0.7, Math.Cos(MathHelper.ToRadians(_tiltDeg)));
            double hover = _mass * _rc.GetNaturalGravity().Length() / liftMax / cosT;
            // 0 would mean "no override" in SE, so keep at least 1 %.
            float f = (float)MathHelper.Clamp(hover + 0.05 * (target - _vVert), 0.01, 1);
            for (int i = 0; i < _lift.Count; i++) _lift[i].ThrustOverridePercentage = f;
            return true;
        }

        // =====================================================================
        // TERRAIN: forward camera sweeps rays below the horizon along the course,
        // down camera measures the ground. The waypoint is raised so the straight
        // line to it passes Clearance above every obstacle seen.
        // =====================================================================

        void ScanTerrain()
        {
            Vector3D pos = _rc.GetPosition();
            for (int i = _hits.Count - 1; i >= 0; i--)
                if (_time - _hitT[i] > ObstacleMemorySec || Vector3D.Dot(_hits[i] - pos, _wpDir) < 0) { _hits.RemoveAt(i); _hitT.RemoveAt(i); }
            if (_camF != null && !_camF.Closed && _camF.IsWorking)
            {
                double a = MathHelper.ToRadians(ScanDeg[_scanStep % ScanDeg.Length]);
                double range = MathHelper.Clamp(_speed * 30, 800, ScanRange);   // shorter rays = more of them
                Vector3D target = _camF.GetPosition() + (_wpDir * Math.Cos(a) - _up * Math.Sin(a)) * range;
                if (_camF.CanScan(target))
                {
                    _scanStep++;
                    var hit = _camF.Raycast(target);
                    if (!hit.IsEmpty() && hit.HitPosition.HasValue && hit.EntityId != Me.CubeGrid.EntityId) { _hits.Add(hit.HitPosition.Value); _hitT.Add(_time); }
                }
            }
            if (_camD == null || _camD.Closed || !_camD.IsWorking) { _groundCam = -1; return; }
            if (_run % 6 != 0) return;   // ground below: once a second is enough
            double dr = Math.Min(ScanRange, _altSurface * 1.5 + 50);
            if (_camD.CanScan(dr))
            {
                var h = _camD.Raycast(dr, 0, 0);
                _groundCam = !h.IsEmpty() && h.HitPosition.HasValue && h.EntityId != Me.CubeGrid.EntityId ? Vector3D.Distance(_camD.GetPosition(), h.HitPosition.Value) : -1;
            }
        }

        // Target distance from the planet center for the altitude mode.
        // "nisko": Clearance over the terrain. "wysoko": where the air leaves the lift
        // thrusters TargetAtmEff of their thrust (no mountains up there, same power per kN),
        // but always over whatever the terrain needs.
        double AltRadius()
        {
            double rShip = Vector3D.Distance(_rc.GetPosition(), _center);
            double r = TerrainFollow ? TargetRadius() : _cruiseR;
            if (_high && _atmEff > 0)
            {
                // Heavier ship (cargo) needs denser air: keep 1.4x the weight in reserve.
                double want = _liftRated > 0 ? Math.Min(0.95, Math.Max(TargetAtmEff, _weight / _liftRated * 1.4)) : TargetAtmEff;
                double e = _atmEff - want;
                double rEff = Math.Abs(e) < 0.02 ? rShip : rShip + MathHelper.Clamp(e * 4000, -1000, 1000);
                r = TerrainFollow ? Math.Max(rEff, r) : rEff;
            }
            _wpAbove = r - rShip;
            return r;
        }

        // Waypoint distance from the planet center: Clearance over the ground and
        // over every obstacle seen ahead.
        double TargetRadius()
        {
            Vector3D pos = _rc.GetPosition();
            double rShip = Vector3D.Distance(pos, _center);
            double ground = _groundCam >= 0 ? _groundCam : _altSurface;
            double rWp = rShip - ground + Clearance;
            for (int i = 0; i < _hits.Count; i++)
            {
                double d = Math.Max(Vector3D.Dot(_hits[i] - pos, _wpDir), 100);
                double rNeed = Vector3D.Distance(_hits[i], _center) + Clearance;
                rWp = Math.Max(rWp, rShip + (rNeed - rShip) * WaypointAhead / d);
            }
            rWp = Math.Min(rWp, rShip + MaxClimbAhead);
            _wpAbove = rWp - rShip;
            return rWp;
        }

        // =====================================================================
        // Landing: dampeners + override on the lift thrusters
        // =====================================================================

        // Descent speed: fast up high, slowing down on a curve the lift thrusters can
        // brake (DescentBrakeShare of their spare thrust) so FlareAlt is reached slow.
        double SinkSpeed()
        {
            double liftMax = 0;
            for (int i = 0; i < _lift.Count; i++) if (_lift[i].IsWorking) liftMax += _lift[i].MaxEffectiveThrust;
            double g = _rc.GetNaturalGravity().Length();
            double a = Math.Max(0.3, DescentBrakeShare * (liftMax / Math.Max(_mass, 1) - g));
            double ground = _groundCam >= 0 ? Math.Min(_groundCam, _altSurface) : _altSurface;
            double v = Math.Sqrt(2 * a * Math.Max(0, ground - FlareAlt - 10));
            _sinkCmd = MathHelper.Clamp(v, DescentSpeed, DescentMaxSpeed);
            return _sinkCmd;
        }

        void LandTick()
        {
            if (!_hasGrav) return;
            if (_st == St.Descend && (_altSurface < FlareAlt || GroundClose())) _st = St.Flare;
            bool locked = false;
            for (int i = 0; i < _gears.Count; i++) if (!_gears[i].Closed && _gears[i].IsLocked) locked = true;
            for (int i = 0; i < _gears.Count; i++)
                if (!_gears[i].Closed && _gears[i].LockMode == LandingGearMode.ReadyToLock) _gears[i].Lock();
            // Standing still in FLARE for 2 s counts as landed (gear may be low on the hull).
            bool still = _st == St.Flare && Math.Abs(_vVert) < 0.2 && _speed < 0.3;
            if (!still) _stillSince = -1; else if (_stillSince < 0) _stillSince = _time;
            if (locked || (still && _time - _stillSince > 2)) { SetState(St.Landed); _status = "wyladowal"; return; }

            double target = _st == St.Flare ? -FlareSpeed : -SinkSpeed();
            // Brake the forward speed first (dampeners), then go down.
            double hSpeed = Math.Sqrt(Math.Max(0, _speed * _speed - _vVert * _vVert));
            if (_st == St.Descend && hSpeed > 5) target = 0;
            // Level the ship (e.g. still pitched from ECO), keep the nose where it points.
            Vector3D h = _rc.WorldMatrix.Forward - _up * Vector3D.Dot(_rc.WorldMatrix.Forward, _up);
            if (_gyros.Count > 0 && h.LengthSquared() > 0.01) Attitude(Vector3D.Normalize(h), 0);
            LiftHold(target);
        }

        bool GroundClose()
        {
            for (int i = 0; i < _sensors.Count; i++) if (!_sensors[i].Closed && _sensors[i].IsActive) return true;
            return false;
        }

        void Chutes()
        {
            // During a controlled descent only a fall well past the commanded speed counts.
            double lim = Math.Max(ChuteSpeed, _st == St.Descend ? _sinkCmd + 8 : 0);
            if (!_hasGrav || _vVert > -lim || _altSurface > ChuteAlt) return;
            for (int i = 0; i < _chutes.Count; i++) if (!_chutes[i].Closed) _chutes[i].OpenDoor();
        }

        // =====================================================================
        // Enemy alarm: any turret on the ship that has a target. No turret = no alarm.
        // =====================================================================

        bool _enemy, _noAmmo;   // _noAmmo: a turret's magazine slot is empty (the loaded round may still fire)
        double _enemyDist, _enemySeen = -100;
        Vector3D _enemyPos;
        bool _fleeing, _fleeHighWas, _fleeEco;

        MyDetectedEntityInfo _tgt;   // nearest target of any turret
        int _tgtN;                   // turrets locked on something now

        void EnemyTick()
        {
            double d = double.MaxValue;
            _tgtN = 0;
            for (int i = 0; i < _turrets.Count; i++)
            {
                var t = _turrets[i];
                if (t.Closed || !t.IsFunctional || !t.HasTarget) continue;
                var e = t.GetTargetedEntity();
                if (e.IsEmpty()) continue;
                _tgtN++;
                double dd = Vector3D.Distance(e.Position, t.GetPosition());
                if (dd < d) { d = dd; _enemyPos = e.Position; _tgt = e; }
            }
            _noAmmo = false;
            for (int i = 0; i < _turrets.Count; i++)
            {
                var t = _turrets[i];
                if (!t.Closed && t.IsFunctional && t.HasInventory && t.GetInventory(0).ItemCount == 0) _noAmmo = true;
            }
            if (d < double.MaxValue) { _enemySeen = _time; _enemyDist = d; }
            _enemy = _time - _enemySeen < EnemyHoldSec;   // the turret loses the lock for a moment while turning
        }

        // =====================================================================
        // Alarm: [Sun] lights orange + blinking, [Sun] sound block
        // =====================================================================

        const int ALand = 1, AAmmo = 2, ALowBat = 3, AEnemy = 4;   // higher wins
        static readonly string[] AName = { "", "ladowanie", "brak amunicji", "malo pradu", "WROG" };
        int _alarmKind;
        bool _soundPending;

        // Lights: an alarm's own color and blink, otherwise the mode's color, steady.
        // Applied only when it changes, and again after a block rescan (new lights).
        uint _litKey; int _litN = -1;

        void Lights(int k)
        {
            Color c; float iv = 0, len = 50;
            if (k != 0)
            {
                c = k == AEnemy ? ColEnemy : k == ALowBat ? ColLowBat : k == AAmmo ? ColAmmo : ColLand;
                iv = k == AEnemy ? 0.4f : k == ALowBat ? 0.8f : k == AAmmo ? 2f : 1.2f;
                if (k == AAmmo) len = 15;
            }
            else if (_st == St.Chase) c = _eco ? (_high ? ColEcoHigh : ColEcoLow) : (_high ? ColAutoHigh : ColAutoLow);
            else c = _assist ? ColAssist : ColStop;
            uint key = c.PackedValue ^ (uint)(iv * 10) << 24 ^ (uint)len;
            if (key == _litKey && _lights.Count == _litN) return;
            _litKey = key; _litN = _lights.Count;
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                if (l.Closed) continue;
                l.Color = c; l.BlinkIntervalSeconds = iv; l.BlinkLength = len; l.Enabled = true;
            }
        }

        // Sound: the new sound is picked now and played on the NEXT run - a sound block
        // ignores Play() in the same run its SelectedSound changed.
        void Alarm(int k)
        {
            Lights(k);
            if (k == _alarmKind)
            {
                if (_soundPending && _sound != null && !_sound.Closed) { _sound.Play(); _soundPending = false; }
                return;
            }
            _alarmKind = k;
            _soundPending = false;
            if (_sound == null || _sound.Closed) return;
            _sound.Stop();
            if (k == 0) return;
            var names = new List<string>();
            _sound.GetSounds(names);
            string want = k == AEnemy ? "Enemy" : k == ALowBat ? "Alert2" : k == AAmmo ? "Alert3" : "Alert1";
            string pick = null;
            for (int i = 0; i < names.Count && pick == null; i++) if (names[i].Contains(want)) pick = names[i];
            for (int i = 0; i < names.Count && pick == null; i++) if (names[i].Contains("Alert")) pick = names[i];
            if (pick == null) return;
            _sound.SelectedSound = pick;
            _sound.LoopPeriod = k == AEnemy || k == ALowBat ? 1800 : 6;   // enemy / low power: until it ends; else ~once
            _soundPending = true;
        }

        // =====================================================================
        // Status: Echo + [SunChaser] screens
        // =====================================================================

        static readonly string[] StName = { "WYLACZONY", "GONI SLONCE", "SCHODZI", "PRZYZIEMIA", "WYLADOWAL" };

        void Show()
        {
            _sb.Clear();
            _sb.Append("SunChaser: ").Append(StName[(int)_st]).Append(_assist ? " + ASYSTA" : "").Append('\n');
            if (_status.Length > 0) _sb.Append(_status).Append('\n');
            if (_docked) _sb.Append("Zadokowany: ").Append(_dockMsg).Append('\n');
            if (_enemy) _sb.Append("WROG ").Append(_enemyDist.ToString("0")).Append(" m\n");
            if (_noAmmo) _sb.Append("BRAK AMUNICJI w wiezyczce\n");
            if (_h2e.Count > 0) _sb.Append("Silnik H2: ").Append(_engOn ? "wl " + Pw(_engMW) : "wyl").Append(", ").Append(_engWhy).Append('\n');
            _sb.Append("Alarm: ").Append(_alarmKind > 0 ? AName[_alarmKind] : "-").Append(", lamp ").Append(_lights.Count)
               .Append(", glosnik ").Append(_sound == null ? "brak (Sound Block z " + Tag + ")" : _sound.SelectedSound + " " + (_sound.Volume * 100).ToString("0") + "%").Append('\n');
            _sb.Append(_missing);
            if (_rc != null && _hasGrav)
            {
                _sb.Append("Slonce  ").Append(_solarMW.ToString("0.00")).Append(" / ").Append(_solarRatedMW.ToString("0.00")).Append(" MW\n");
                _sb.Append("Zawis   ").Append(_hoverMW.ToString("0.00")).Append(" MW\n");
                _sb.Append("Bateria ").Append((_batPct * 100).ToString("0")).Append("%  laduj <").Append((LandThresholdPct() * 100).ToString("0")).Append("%\n");
                if (_sunOk)
                {
                    double brg = MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(_sunHoriz, _rc.WorldMatrix.Right), Vector3D.Dot(_sunHoriz, _rc.WorldMatrix.Forward)));
                    _sb.Append("Kat od pionu ").Append(_zenithDeg.ToString("0")).Append("  kierunek ").Append(brg.ToString("0")).Append("\n");
                }
                else _sb.Append("Slonce: niepewne\n");
                if (_cloud) _sb.Append("Chmura/burza - kierunek z pamieci\n");
                _sb.Append("Predkosc ").Append(_speed.ToString("0")).Append(" / zadana ").Append(_vCmd.ToString("0")).Append(" m/s\n");
                _sb.Append("Wysokosc ").Append(_altSurface.ToString("0")).Append(" m  pion ").Append(_vVert.ToString("0.0")).Append(" m/s\n");
                _sb.Append("Moc: nosne ").Append(_liftMW.ToString("0.00")).Append(" poziome ").Append(_horizMW.ToString("0.00")).Append(" MW\n");
                _sb.Append("Przechyl ").Append(_tiltDeg.ToString("0")).Append(" st\n");
            }
            else if (_rc != null) _sb.Append("brak grawitacji\n");
            _text = _sb.ToString();
            for (int i = 0; i < _screens.Count; i++) _screens[i].WriteText(_text);
            if (_hud.Count == 3) { HudEnergy(_hud[0]); HudState(_hud[1]); HudFlight(_hud[2]); }
            else if (_hud.Count == 1) HudOne(_hud[0]);
            if (_extra.Count > 1) HudEngine(_extra[1]);
        }

        static string TgtType(MyDetectedEntityType t)
        {
            switch (t)
            {
                case MyDetectedEntityType.LargeGrid: return "duzy statek";
                case MyDetectedEntityType.SmallGrid: return "maly statek";
                case MyDetectedEntityType.CharacterHuman: case MyDetectedEntityType.CharacterOther: return "postac";
                case MyDetectedEntityType.Missile: return "rakieta";
                case MyDetectedEntityType.Meteor: return "meteor";
                default: return "cel";
            }
        }

        // Spare screen 1: what the turrets lock on. Top view: up = nose, the dot = target.
        void HudTarget(IMyTextSurface s)
        {
            RectangleF v; float rh;
            bool on = _enemy && _rc != null && !_rc.Closed;
            var f = Frame(s, on ? (_tgtN > 0 ? "CEL" : "CEL zgubiony") : "CEL", on ? ColEnemy : CGray, 5, out v, out rh);
            float pad = v.Width * 0.03f;
            string tur = _turrets.Count == 0 ? "brak wiezyczek" : "wieze " + _tgtN + "/" + _turrets.Count + (_noAmmo ? "  BRAK AMUNICJI" : "  amunicja OK");
            Txt(f, s, tur, v.X + pad, v.Bottom - rh * 0.5f, v.Width - pad * 2, rh * 0.7f, _noAmmo ? CYellow : CGray, TextAlignment.LEFT);
            if (!on)
            {
                Txt(f, s, "brak celu", v.Center.X, v.Y + rh * 2, v.Width * 0.8f, rh * 1.2f, CGray, TextAlignment.CENTER);
                f.Dispose(); return;
            }
            Vector3D me = _rc.GetPosition(), dir = _enemyPos - me;
            var m = _rc.WorldMatrix;
            double dist = dir.Length(), up = _hasGrav ? Vector3D.Dot(dir, _up) : 0;
            Vector3D hz = _hasGrav ? dir - _up * up : dir;
            double rad = Math.Atan2(Vector3D.Dot(hz, m.Right), Vector3D.Dot(hz, m.Forward));
            Color c = dist < FleeNear ? CRed : dist < FleeFar ? ColEnemy : CYellow;
            if (_tgtN == 0) c = CGray;
            float d = Math.Min(rh * 3.6f, v.Width * 0.36f), cx = v.X + pad + d / 2, cy = v.Y + rh * 1.9f;
            Box(f, "CircleHollow", cx, cy, d, d, CSteel);
            Box(f, "Triangle", cx, cy, d * 0.14f, d * 0.2f, CWhite);
            Box(f, "Circle", cx + (float)Math.Sin(rad) * d * 0.42f, cy - (float)Math.Cos(rad) * d * 0.42f, d * 0.2f, d * 0.2f, c);
            float x = cx + d / 2 + pad * 2, w = v.Right - pad - x;
            Txt(f, s, dist.ToString("0") + " m", x, v.Y + rh * 0.6f, w, rh * 1.1f, c, TextAlignment.LEFT);
            Txt(f, s, TgtType(_tgt.Type) + (up >= 0 ? "  +" : "  ") + up.ToString("0") + " m", x, v.Y + rh * 1.6f, w, rh * 0.7f, CWhite, TextAlignment.LEFT);
            string nm = _tgt.Name ?? "";
            if (nm.Length > 16) nm = nm.Substring(0, 16);
            if (nm.Length > 0) Txt(f, s, nm, x, v.Y + rh * 2.4f, w, rh * 0.6f, CGray, TextAlignment.LEFT);
            if (dist > 1)
            {
                Vector3D rel = (Vector3D)_tgt.Velocity - _rc.GetShipVelocities().LinearVelocity;
                double close = -Vector3D.Dot(rel, dir / dist);
                Txt(f, s, (close >= 0 ? "zbliza " : "oddala ") + Math.Abs(close).ToString("0") + " m/s", x, v.Y + rh * 3.25f, w, rh * 0.7f,
                    close > 2 ? CRed : close < -2 ? CGreen : CWhite, TextAlignment.LEFT);
            }
            f.Dispose();
        }

        // Spare screen 2: hydrogen engine - state and why, H2 left, power given.
        void HudEngine(IMyTextSurface s)
        {
            RectangleF v; float rh;
            bool noH2 = _h2Fill >= 0 && _h2Fill < 0.01;
            var f = Frame(s, "SILNIK H2", _engOn ? CCyan : noH2 ? CRed : CGray, 4, out v, out rh);
            float pad = v.Width * 0.03f;
            if (_h2e.Count == 0)
            {
                Txt(f, s, "brak silnika H2", v.Center.X, v.Center.Y, v.Width * 0.8f, rh, CGray, TextAlignment.CENTER);
                f.Dispose(); return;
            }
            float ic = rh * 0.75f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x;
            float y = v.Y + rh / 2;
            Box(f, "IconHydrogen", ix, y, ic, ic, CWhite);
            IconBar(f, s, x, y, w, rh, Math.Max(_h2Fill, 0), 0, noH2 ? CRed : _h2Fill < 0.2 ? CYellow : CCyan, _h2Fill >= 0 ? (_h2Fill * 100).ToString("0") + "%" : "-");
            y += rh;
            Box(f, "IconEnergy", ix, y, ic, ic, _engOn ? CGreen : CGray);
            IconBar(f, s, x, y, w, rh, _engMaxMW > 0 ? _engMW / _engMaxMW : 0, 0, _engOn ? CGreen : CGray,
                Pw(_engMW));
            y += rh;
            Txt(f, s, (_engOn ? "WL: " : "WYL: ") + (H2Engine ? _engWhy : "bez sterowania"), v.X + pad, y, v.Width - pad * 2, rh * 0.7f,
                _engOn ? CCyan : noH2 ? CRed : CWhite, TextAlignment.LEFT);
            y += rh;
            Txt(f, s, _engForce ? "h2 = wraca do auto" : "auto <" + (H2OnPct * 100).ToString("0") + "% / >" + (H2OffPct * 100).ToString("0") + "%, h2 = recznie",
                v.X + pad, y, v.Width - pad * 2, rh * 0.55f, CGray, TextAlignment.LEFT);
            f.Dispose();
        }

        // =====================================================================
        // Cockpit HUD (sprites): left = energy, center = state, right = flight
        // =====================================================================

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40),
            CRed = new Color(255, 60, 45), CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235),
            CGray = new Color(110, 120, 125), CSteel = new Color(90, 130, 175), CBarBg = new Color(35, 40, 45), CSun = new Color(255, 180, 30);
        static readonly Color[] StColor = { new Color(110, 120, 125), new Color(60, 220, 90), new Color(255, 130, 20), new Color(255, 130, 20), new Color(70, 190, 255) };

        bool Live { get { return _rc != null && !_rc.Closed && _hasGrav; } }

        double SunBearing()
        {
            return MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(_sunHoriz, _rc.WorldMatrix.Right), Vector3D.Dot(_sunHoriz, _rc.WorldMatrix.Forward)));
        }

        // Header strip + n equal rows below it; returns the row rectangles' top and height.
        MySpriteDrawFrame Frame(IMyTextSurface s, string title, Color bg, int rows, out RectangleF view, out float rowH)
        {
            view = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = NewFrame(s);
            float hh = view.Height * 0.2f;
            f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(view.Center.X, view.Y + hh / 2), new Vector2(view.Width * 0.98f, hh * 0.9f), bg));
            Txt(f, s, title, view.X + view.Width * 0.04f, view.Y + hh / 2, view.Width * 0.9f, hh * 0.75f, Color.Black, TextAlignment.LEFT);
            rowH = (view.Height - hh) / rows;
            view = new RectangleF(view.X, view.Y + hh, view.Width, view.Height - hh);
            return f;
        }

        // SE bug: the client's sprite cache can drop sprites (multiplayer), and they stay gone while
        // the list does not change. An empty sprite first, every other 3 s, shifts every index and
        // makes the game resend the whole frame, so lost sprites come back within 3 s.
        MySpriteDrawFrame NewFrame(IMyTextSurface s)
        {
            var f = s.DrawFrame();
            if (_run / 30 % 2 == 1) f.Add(new MySprite());
            return f;
        }

        RectangleF RowRect(RectangleF v, float rowH, int i) { return new RectangleF(v.X, v.Y + rowH * i, v.Width, rowH); }

        // Label | bar | value. ratio < 0 = no bar; mark >= 0 = white tick on the bar.
        void Row(MySpriteDrawFrame f, IMyTextSurface s, RectangleF r, string label, double ratio, Color c, string text, double mark = -1, double layer = -1, Color? layerColor = null)
        {
            float pad = r.Height * 0.12f, lw = r.Width * 0.2f;
            Txt(f, s, label, r.X + pad, r.Center.Y, lw - pad, r.Height * 0.55f, CGray, TextAlignment.LEFT);
            float left = r.X + lw + pad, right = r.Right - pad;
            float tw = Txt(f, s, text, right, r.Center.Y, ratio >= 0 ? (right - left) * 0.45f : right - left, r.Height * 0.55f, c, TextAlignment.RIGHT);
            if (ratio < 0) return;
            float barW = right - tw - pad - left, barH = r.Height * 0.45f;
            if (barW < 4) return;
            f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(left + barW / 2, r.Center.Y), new Vector2(barW, barH), CBarBg));
            if (layer > 0 && layerColor.HasValue)   // wider layer behind the main fill
            {
                float lwid = (float)MathHelper.Clamp(layer, 0, 1) * barW;
                if (lwid > 0.5f) f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(left + lwid / 2, r.Center.Y), new Vector2(lwid, barH), layerColor.Value));
            }
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * barW;
            if (fill > 0.5f) f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(left + fill / 2, r.Center.Y), new Vector2(fill, barH), c));
            if (mark >= 0)
            {
                float mx = left + (float)MathHelper.Clamp(mark, 0, 1) * barW;
                f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(mx, r.Center.Y), new Vector2(Math.Max(2f, barW * 0.015f), barH * 1.4f), CWhite));
            }
        }

        // Text fitted into maxW x maxH, vertically centered on cy; returns its width.
        float Txt(MySpriteDrawFrame f, IMyTextSurface s, string t, float x, float cy, float maxW, float maxH, Color c, TextAlignment a)
        {
            _hb.Clear(); _hb.Append(t);
            Vector2 one = s.MeasureStringInPixels(_hb, "White", 1f);
            if (one.X <= 0 || one.Y <= 0 || maxW <= 0) return 0;
            float sc = Math.Min(maxW / one.X, maxH / one.Y);
            f.Add(new MySprite(SpriteType.TEXT, t, new Vector2(x, cy - one.Y * sc / 2), null, c, "White", a, sc));
            return one.X * sc;
        }

        void HudEnergy(IMyTextSurface s)
        {
            RectangleF v; float rh;
            var f = Frame(s, "ENERGIA", CSun, 6, out v, out rh);
            if (!Live)
            {
                Txt(f, s, "brak danych", v.Center.X, v.Center.Y, v.Width * 0.8f, rh, CGray, TextAlignment.CENTER);
                f.Dispose(); return;
            }
            float pad = v.Width * 0.02f, h = v.Height / 5.6f, h1 = h * 1.6f;
            float ic = h * 1.4f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x;
            float y = v.Y + h1 / 2;
            double net = _batNet;
            BatRow(f, s, ix, ic, x, w, y, h1);

            // Sun power, then use (thrusters / whole ship) on the same scale.
            y = v.Y + h1 + h / 2;
            SunIcon(f, ix, y, h * 0.85f, CSun);
            double thr = _liftMW + _horizMW, sun = Math.Max(_solarMW, 0.01), hr = _useMW / sun;
            double sc = Math.Max(Math.Max(sun, _useMW), _solarRatedMW * 0.5);
            IconBar(f, s, x, y, w, h, _solarMW / sc, 0, CSun, Pw(_solarMW));
            y += h;
            Color pc = hr < 0.9 ? CGreen : hr < 1 ? CYellow : CRed;
            Box(f, "IconEnergy", ix, y, h * 0.8f, h * 0.8f, pc);
            IconBar(f, s, x, y, w, h, thr / sc, _useMW / sc, pc, Pw(_useMW));

            // Cargo: bar = mass vs what the lift thruster holds; items as the inventory shows (x multiplier ignored) and the spare, same units.
            y += h;
            double perT = _mass > 0 ? _hoverMW / (_mass / 1000) : 0;
            double moreT = perT > 0 ? (net > 0 ? net / 0.8 : net) / perT * _invMult : 0;
            double g = _rc.GetNaturalGravity().Length(), maxKg = g > 0 ? _liftRated * _atmEff / g : 0;
            Color cc = moreT >= 0 ? CGreen : CRed;
            Box(f, "SquareSimple", ix, y, h * 0.75f, h * 0.6f, CSteel);
            Box(f, "SquareSimple", ix, y, h * 0.61f, h * 0.46f, Color.Black);
            Box(f, "SquareSimple", ix, y, h * 0.75f, h * 0.1f, CSteel);
            IconBar(f, s, x, y, w, h, maxKg > 0 ? _mass / maxKg : 0, 0, cc,
                (_cargo / 1000).ToString("0.0") + "t " + moreT.ToString("+0.0;-0.0;0.0") + "t");

            // Gas: generator lights up when on, O2 / H2 fill, ice left.
            if (_tanks.Count > 0 || _gens.Count > 0)
            {
                y += h;
                Color gc = _iceKg <= 0 && _gens.Count > 0 ? CRed : _genOn ? CCyan : new Color(70, 70, 70);
                if (_gens.Count > 0) GenIcon(f, ix, y, h * 0.8f, gc);
                float cw = w / 3, ih = h * 0.7f;
                GasCell(f, s, x, y, cw, ih, "IconOxygen", _o2Fill >= 0 ? (_o2Fill * 100).ToString("0") + "%" : "-", CWhite);
                GasCell(f, s, x + cw, y, cw, ih, "IconHydrogen", _h2Fill >= 0 ? (_h2Fill * 100).ToString("0") + "%" : "-", CWhite);
                GasCell(f, s, x + cw * 2, y, cw, ih, "MyObjectBuilder_Ore/Ice",
                    _iceKg >= 1000 ? (_iceKg / 1000).ToString("0.0") + "t" : _iceKg.ToString("0") + "kg", _iceKg <= 0 ? CRed : CWhite);
            }
            f.Dispose();
        }

        void GasCell(MySpriteDrawFrame f, IMyTextSurface s, float x, float cy, float w, float ih, string icon, string text, Color c)
        {
            Box(f, icon, x + ih / 2, cy, ih, ih, CWhite);
            Txt(f, s, text, x + ih * 1.15f, cy, w - ih * 1.3f, ih * 0.95f, c, TextAlignment.LEFT);
        }

        // Gas generator: box with bubbles and a pipe; color = on / off / no ice.
        void GenIcon(MySpriteDrawFrame f, float cx, float cy, float sz, Color c)
        {
            Box(f, "SquareSimple", cx, cy + sz * 0.1f, sz * 0.8f, sz * 0.7f, c);
            Box(f, "SquareSimple", cx, cy + sz * 0.1f, sz * 0.64f, sz * 0.54f, Color.Black);
            Box(f, "Circle", cx - sz * 0.13f, cy + sz * 0.2f, sz * 0.2f, sz * 0.2f, c);
            Box(f, "Circle", cx + sz * 0.12f, cy + sz * 0.05f, sz * 0.14f, sz * 0.14f, c);
            Box(f, "SquareSimple", cx + sz * 0.2f, cy - sz * 0.3f, sz * 0.12f, sz * 0.2f, c);
        }

        // Battery: icon fills up; arrow up = charging, down = draining; kW and time on the right.
        void BatRow(MySpriteDrawFrame f, IMyTextSurface s, float ix, float ic, float x, float w, float y, float h1)
        {
            double land = LandThresholdPct(), net = _batNet;
            Color bc = _batPct > WarnBatPct ? CGreen : _batPct > land ? CYellow : CRed;
            float bw = ic * 0.88f, bh = h1 * 0.55f, t = Math.Max(2f, bh * 0.1f), bx = ix - ic * 0.04f;
            Box(f, "SquareSimple", bx, y, bw, bh, CWhite);
            Box(f, "SquareSimple", bx + bw / 2 + t, y, t * 2, bh * 0.45f, CWhite);
            Box(f, "SquareSimple", bx, y, bw - 2 * t, bh - 2 * t, Color.Black);
            float fw = (bw - 4 * t) * (float)MathHelper.Clamp(_batPct, 0, 1);
            if (fw > 0.5f) Box(f, "SquareSimple", bx - bw / 2 + 2 * t + fw / 2, y, fw, bh - 4 * t, bc);
            Txt(f, s, (_batPct * 100).ToString("0") + "%", x, y, w * 0.32f, h1 * 0.6f, bc, TextAlignment.LEFT);
            double k = MathHelper.Clamp(net / Math.Max(_hoverMW * 0.3, 0.02), -1, 1);
            Color nc = k >= 0 ? Color.Lerp(CYellow, CGreen, (float)Math.Min(1, k * 2)) : Color.Lerp(CYellow, CRed, (float)Math.Min(1, -k * 2));
            float al = Math.Min(h1 * 0.75f, w * 0.2f);
            Arrow(f, x + w * 0.44f, y, al, nc, k >= 0 ? 0 : Math.PI);
            Txt(f, s, Pw(net, true), x + w, y - h1 * 0.2f, w * 0.42f, h1 * 0.38f, nc, TextAlignment.RIGHT);
            if (Math.Abs(net) > 0.002)
                Txt(f, s, net > 0 ? "pelna " + Dur((1 - _batPct) * _batMax / net * 60) : "zostalo " + Dur((_batPct - land) * _batMax / -net * 60),
                    x + w, y + h1 * 0.2f, w * 0.42f, h1 * 0.34f, CWhite, TextAlignment.RIGHT);
        }

        void HudState(IMyTextSurface s)
        {
            RectangleF v; float rh;
            bool alarm = _st == St.Descend || _st == St.Flare || (_st == St.Chase && _alarm);
            var f = Frame(s, _enemy ? "WROG " + _enemyDist.ToString("0") + " m" : _docked ? "ZADOKOWANY" : _st == St.Chase && _eco ? "GONI SLONCE ECO" : _assist && _st == St.Off ? "ASYSTA" : StName[(int)_st], (alarm || _enemy) && _run % 12 < 6 ? CRed : _docked ? CCyan : StColor[(int)_st], 3, out v, out rh);
            string msg = _missing.Length > 0 ? _missing.Split('\n')[0] : _noAmmo ? "BRAK AMUNICJI" : _status.Length > 0 ? _status : _dockMsg;
            if (msg.Length > 0) Txt(f, s, msg, v.Center.X, RowRect(v, rh, 0).Center.Y, v.Width * 0.92f, rh * 0.6f, _missing.Length > 0 ? CRed : _noAmmo ? CYellow : CWhite, TextAlignment.CENTER);
            if (Live)
            {
                float y1 = RowRect(v, rh, 1).Center.Y;
                if (_st != St.Chase && _sunDir)
                {
                    // Turn hint for the pilot: where to point the nose.
                    double b = SunBearing();
                    string t = Math.Abs(b) <= 10 ? "PROSTO ^" : Math.Abs(b) >= 170 ? "ZAWROC " + Math.Abs(b).ToString("0") + "\u00b0"
                        : b < 0 ? "<< LEWO " + (-b).ToString("0") + "\u00b0" : "PRAWO " + b.ToString("0") + "\u00b0 >>";
                    Txt(f, s, t, v.Center.X, y1, v.Width * 0.92f, rh * 0.8f, _sunLow ? CYellow : Math.Abs(b) <= 10 ? CGreen : CSun, TextAlignment.CENTER);
                }
                else Txt(f, s, _speed.ToString("0") + " / " + _vCmd.ToString("0") + " m/s", v.Center.X, y1, v.Width * 0.9f, rh * 0.8f, CWhite, TextAlignment.CENTER);
                string alt = (_groundCam >= 0 ? _groundCam : _altSurface).ToString("0") + " m";
                if (_st == St.Chase) alt += _high ? " W" : " N";
                if (_st == St.Chase && (TerrainFollow || _high)) alt += _wpAbove >= 0 ? "  cel +" + _wpAbove.ToString("0") : "  cel " + _wpAbove.ToString("0");
                Txt(f, s, alt, v.Center.X, RowRect(v, rh, 2).Center.Y, v.Width * 0.9f, rh * 0.8f, CCyan, TextAlignment.CENTER);
            }
            f.Dispose();
        }

        void Box(MySpriteDrawFrame f, string sprite, float cx, float cy, float w, float h, Color c, double rot = 0)
        {
            f.Add(new MySprite(SpriteType.TEXTURE, sprite, new Vector2(cx, cy), new Vector2(w, h), c, null, TextAlignment.CENTER, (float)rot));
        }

        // Arrow of length len around (cx, cy); rot 0 = up, clockwise.
        void Arrow(MySpriteDrawFrame f, float cx, float cy, float len, Color c, double rot)
        {
            float dx = (float)Math.Sin(rot), dy = -(float)Math.Cos(rot);
            Box(f, "SquareSimple", cx - dx * len * 0.2f, cy - dy * len * 0.2f, len * 0.26f, len * 0.6f, c, rot);
            Box(f, "Triangle", cx + dx * len * 0.25f, cy + dy * len * 0.25f, len * 0.75f, len * 0.5f, c, rot);
        }

        void SunIcon(MySpriteDrawFrame f, float cx, float cy, float size, Color c)
        {
            for (int i = 0; i < 4; i++) Box(f, "SquareSimple", cx, cy, size * 0.1f, size, c, Math.PI / 4 * i);
            Box(f, "Circle", cx, cy, size * 0.72f, size * 0.72f, Color.Black);
            Box(f, "Circle", cx, cy, size * 0.56f, size * 0.56f, c);
        }

        // Power as text: below 1000 kW in kW, from there in MW (each value on its own).
        static string Pw(double mw, bool sign = false)
        {
            return Math.Abs(mw) >= 0.9995 ? mw.ToString(sign ? "+0.0;-0.0" : "0.0") + " MW" : (mw * 1000).ToString(sign ? "+0;-0;0" : "0") + " kW";
        }

        static string Dur(double min) { return min >= 120 ? (min / 60).ToString("0.0") + "h" : Math.Max(0, min).ToString("0") + "min"; }

        // Bar with an optional darker layer behind, value on the right.
        void IconBar(MySpriteDrawFrame f, IMyTextSurface s, float x, float cy, float w, float h, double ratio, double layer, Color c, string text)
        {
            float bw = w * 0.56f, bh = h * 0.5f;
            Box(f, "SquareSimple", x + bw / 2, cy, bw, bh, CBarBg);
            float l = (float)MathHelper.Clamp(layer, 0, 1) * bw, r = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            if (l > 0.5f) Box(f, "SquareSimple", x + l / 2, cy, l, bh, new Color(c.R / 2, c.G / 2, c.B / 2));
            if (r > 0.5f) Box(f, "SquareSimple", x + r / 2, cy, r, bh, c);
            Txt(f, s, text, x + w, cy, w * 0.41f, h * 0.8f, c, TextAlignment.RIGHT);
        }

        // Everything on one screen: energy with icons on the left, sun compass on the right.
        void HudOne(IMyTextSurface s)
        {
            RectangleF v; float rh;
            bool alarm = _st == St.Descend || _st == St.Flare || (_st == St.Chase && _alarm);
            string title = _docked ? "ZADOKOWANY" : _assist && _st == St.Off ? "ASYSTA" : StName[(int)_st];
            if (_st == St.Chase) title += (_eco ? " ECO" : "") + (_high ? " W" : " N");   // W = wysoko, N = nisko
            if (_enemy) { title = "WROG " + _enemyDist.ToString("0") + " m"; alarm = true; }
            var f = Frame(s, title, alarm && _run % 12 < 6 ? CRed : _docked ? CCyan : StColor[(int)_st], 6, out v, out rh);
            float pad = v.Width * 0.02f, my = v.Bottom - rh / 2;
            string msg = _missing.Length > 0 ? _missing.Split('\n')[0] : _noAmmo ? "BRAK AMUNICJI" : _status.Length > 0 ? _status : _dockMsg;
            if (msg.Length > 0) Txt(f, s, msg, v.X + pad, my, v.Width * 0.64f, rh * 0.75f, _missing.Length > 0 ? CRed : _noAmmo ? CYellow : CWhite, TextAlignment.LEFT);
            if (!Live)
            {
                Txt(f, s, "brak danych", v.Center.X, v.Center.Y, v.Width * 0.8f, rh, CGray, TextAlignment.CENTER);
                f.Dispose(); return;
            }
            float h = (v.Height - rh) / 4.6f, h1 = h * 1.6f;            // battery row is taller
            float ic = h * 1.4f, ix = v.X + pad + ic / 2;               // icon column
            float x = v.X + pad * 2 + ic, w = v.X + v.Width * 0.6f - x; // values
            float y = v.Y + h1 / 2;

            double land = LandThresholdPct(), net = _batNet;
            BatRow(f, s, ix, ic, x, w, y, h1);

            // Sun power, then use (thrusters / whole ship) on the same scale.
            y = v.Y + h1 + h / 2;
            SunIcon(f, ix, y, h * 0.85f, CSun);
            double thr = _liftMW + _horizMW, sun = Math.Max(_solarMW, 0.01), hr = _useMW / sun;
            double sc = Math.Max(Math.Max(sun, _useMW), _solarRatedMW * 0.5);
            IconBar(f, s, x, y, w, h, _solarMW / sc, 0, CSun, Pw(_solarMW));
            y += h;
            Color pc = hr < 0.9 ? CGreen : hr < 1 ? CYellow : CRed;
            Box(f, "IconEnergy", ix, y, h * 0.8f, h * 0.8f, pc);
            IconBar(f, s, x, y, w, h, thr / sc, _useMW / sc, pc, Pw(_useMW));

            // Sea-level altitude, climb / sink, speed.
            y += h;
            Box(f, "Triangle", ix - h * 0.18f, y, h * 0.7f, h * 0.6f, CCyan);
            Box(f, "Triangle", ix + h * 0.25f, y + h * 0.1f, h * 0.5f, h * 0.4f, CCyan);
            Txt(f, s, _altSea.ToString("0") + "m", x, y, w * 0.3f, h * 0.68f, CCyan, TextAlignment.LEFT);
            bool level = Math.Abs(_vVert) < 0.3;
            Color vc = level ? CGray : _vVert > 0 ? CGreen : _vVert < -DescentSpeed * 1.5 ? CRed : CYellow;
            if (level) Box(f, "SquareSimple", x + w * 0.39f, y, h * 0.45f, h * 0.12f, vc);
            else Arrow(f, x + w * 0.39f, y, h * 0.7f, vc, _vVert > 0 ? 0 : Math.PI);
            Txt(f, s, Math.Abs(_vVert).ToString(level ? "0" : "0.0"), x + w * 0.47f, y, w * 0.15f, h * 0.6f, vc, TextAlignment.LEFT);
            Txt(f, s, _speed.ToString("0") + (_st == St.Chase ? "/" + _vCmd.ToString("0") : "") + " m/s", x + w, y, w * 0.35f, h * 0.68f, CWhite, TextAlignment.RIGHT);

            // Tonnes of items the sun alone can still carry (- = the battery pays).
            double perT = _mass > 0 ? _hoverMW / (_mass / 1000) : 0;
            double moreT = perT > 0 ? (net > 0 ? net / 0.8 : net) / perT * _invMult : 0;
            Txt(f, s, "zapas " + moreT.ToString("+0.0;-0.0;0.0") + "t", v.Right - pad, my, v.Width * 0.3f, rh * 0.75f, moreT >= 0 ? CGreen : CRed, TextAlignment.RIGHT);

            // Compass seen from above: up = ship's nose, the sun sits on the ring.
            float cx = v.X + v.Width * 0.81f, ch = v.Height - rh, th = ch * 0.17f;
            float d = Math.Min(v.Width * 0.34f, ch - 2 * th) * 0.84f, cy = v.Y + (ch - 2 * th) / 2;
            Box(f, "CircleHollow", cx, cy, d, d, CSteel);
            string dir = "slonce ?"; Color dc = CGray;
            if (_sunDir)
            {
                double b = SunBearing(), ab = Math.Abs(b), rad = MathHelper.ToRadians(b);
                dc = _sunLow ? CRed : ab <= 10 ? CGreen : CSun;
                Arrow(f, cx, cy, d * 0.55f, dc, rad);
                SunIcon(f, cx + (float)Math.Sin(rad) * d / 2, cy - (float)Math.Cos(rad) * d / 2, d * 0.24f, _cloud ? CGray : CSun);
                dir = ab <= 10 ? "PROSTO" : ab >= 170 ? "ZAWROC" : (b < 0 ? "LEWO " : "PRAWO ") + ab.ToString("0") + "\u00b0";
            }
            else Box(f, "Triangle", cx, cy, d * 0.25f, d * 0.35f, CGray);
            Txt(f, s, dir, cx, v.Y + ch - th * 1.5f, v.Width * 0.36f, th * 0.95f, dc, TextAlignment.CENTER);
            if (_sunDir || _sunLow)
                Txt(f, s, _zenithDeg.ToString("0") + "\u00b0 " + (_cloud ? "chmura" : _sunLow ? "za nisko" : "od pionu"), cx, v.Y + ch - th * 0.5f, v.Width * 0.36f, th * 0.8f,
                    _sunLow ? CRed : Math.Abs(_zenithDeg - SunZenithDeg) <= SunDeadbandDeg ? CGreen : CYellow, TextAlignment.CENTER);
            f.Dispose();
        }

        // 4 x 3 words in the light colors; the one shown now is framed and pulses.
        static readonly string[] KeyWord = { "STOP", "ASYST", "AUTO N", "AUTO W", "ECO N", "ECO W", "WROG", "PRAD", "AMUN", "LAD" };

        void KeyLegendDraw(IMyTextSurface s)
        {
            var v = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            Color[] col = { ColStop, ColAssist, ColAutoLow, ColAutoHigh, ColEcoLow, ColEcoHigh, ColEnemy, ColLowBat, ColAmmo, ColLand };
            int now = _alarmKind == AEnemy ? 6 : _alarmKind == ALowBat ? 7 : _alarmKind == AAmmo ? 8 : _alarmKind == ALand ? 9
                : _st != St.Chase ? (_assist ? 1 : 0) : (_eco ? 4 : 2) + (_high ? 1 : 0);
            var f = NewFrame(s);
            float cw = v.Width / 4, ch = v.Height / 3;
            for (int i = 0; i < 10; i++)
            {
                float cx = v.X + cw * (i % 4 + 0.5f), cy = v.Y + ch * (i / 4 + 0.5f);
                Color c = col[i];
                if (i == now)
                {
                    float k = 0.35f + 0.65f * (float)(0.5 + 0.5 * Math.Sin(_time * Math.PI * 1.6));   // ~0.8 pulse a second
                    c = new Color((int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
                    Box(f, "SquareHollow", cx, cy, cw * 0.94f, ch * 0.86f, c); Box(f, "SquareHollow", cx, cy, cw * 0.9f, ch * 0.78f, c);
                }
                else c = new Color(c.R * 2 / 5, c.G * 2 / 5, c.B * 2 / 5);
                Txt(f, s, KeyWord[i], cx, cy, cw * 0.8f, ch * 0.6f, c, TextAlignment.CENTER);
            }
            f.Dispose();
        }

        void HudFlight(IMyTextSurface s)
        {
            RectangleF v; float rh;
            var f = Frame(s, "LOT", CCyan, 4, out v, out rh);
            if (!Live)
            {
                Txt(f, s, "brak danych", v.Center.X, v.Center.Y, v.Width * 0.8f, rh, CGray, TextAlignment.CENTER);
                f.Dispose(); return;
            }
            float pad = v.Width * 0.02f, h = rh, ic = h * 1.1f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x;
            float th = h * 0.8f, y = v.Y + h / 2;

            // Speed / target and climb / sink in one line.
            Arrow(f, ix, y, h * 0.75f, CWhite, Math.PI / 2);
            Txt(f, s, _speed.ToString("0") + (_st == St.Chase ? "/" + _vCmd.ToString("0") : ""), x, y, w * 0.45f, th, CWhite, TextAlignment.LEFT);
            bool level = Math.Abs(_vVert) < 0.3;
            Color vc = level ? CGray : _vVert > 0 ? CGreen : _vVert < -DescentSpeed * 1.5 ? CRed : CYellow;
            if (level) Box(f, "SquareSimple", x + w * 0.58f, y, h * 0.5f, h * 0.13f, vc);
            else Arrow(f, x + w * 0.58f, y, h * 0.75f, vc, _vVert > 0 ? 0 : Math.PI);
            Txt(f, s, Math.Abs(_vVert).ToString("0.0"), x + w, y, w * 0.34f, th, vc, TextAlignment.RIGHT);

            // Sun: small compass (up = nose), hint and angle from vertical.
            y += h;
            Box(f, "CircleHollow", ix, y, h * 0.85f, h * 0.85f, CSteel);
            if (_sunDir)
            {
                double b = SunBearing(), ab = Math.Abs(b), rad = MathHelper.ToRadians(b);
                Color dc = _sunLow ? CRed : ab <= 10 ? CGreen : CSun;
                Arrow(f, ix, y, h * 0.5f, dc, rad);
                SunIcon(f, ix + (float)Math.Sin(rad) * h * 0.42f, y - (float)Math.Cos(rad) * h * 0.42f, h * 0.3f, _cloud ? CGray : CSun);
                Txt(f, s, ab <= 10 ? "PROSTO" : ab >= 170 ? "ZAWROC" : (b < 0 ? "LEWO " : "PRAWO ") + ab.ToString("0") + "\u00b0", x, y, w * 0.55f, th, dc, TextAlignment.LEFT);
            }
            else Txt(f, s, "slonce ?", x, y, w * 0.55f, th, CGray, TextAlignment.LEFT);
            if (_sunDir || _sunLow)
                Txt(f, s, _zenithDeg.ToString("0") + "\u00b0", x + w, y, w * 0.4f, th,
                    _sunLow ? CRed : Math.Abs(_zenithDeg - SunZenithDeg) <= SunDeadbandDeg ? CGreen : CYellow, TextAlignment.RIGHT);

            // Tilt: the bar leans like the ship.
            y += h;
            Color tc = _tiltDeg > 20 ? CRed : _tiltDeg > 10 ? CYellow : CGreen;
            Box(f, "SquareSimple", ix, y, h * 0.9f, h * 0.14f, tc, MathHelper.ToRadians(Math.Min(_tiltDeg, 60)));
            Box(f, "Triangle", ix, y + h * 0.2f, h * 0.3f, h * 0.25f, CGray);
            IconBar(f, s, x, y, w, h, _tiltDeg / 30, 0, tc, _tiltDeg.ToString("0") + "\u00b0");

            // Sea-level altitude + air: thin air cuts the lift thrusters' maximum.
            y += h;
            Box(f, "Triangle", ix - h * 0.18f, y, h * 0.7f, h * 0.6f, CCyan);
            Box(f, "Triangle", ix + h * 0.25f, y + h * 0.1f, h * 0.5f, h * 0.4f, CCyan);
            Color ac = _atmEff > 0.8 ? CGreen : _atmEff > 0.6 ? CYellow : CRed;
            Txt(f, s, _altSea.ToString("0") + "m", x, y, w * 0.42f, th, CCyan, TextAlignment.LEFT);
            Txt(f, s, "pow " + (_atmEff * 100).ToString("0") + "%", x + w, y, w * 0.5f, th, ac, TextAlignment.RIGHT);
            f.Dispose();
        }

        //Copy to here
    }
}
