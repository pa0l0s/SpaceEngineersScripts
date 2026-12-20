using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame.Utilities;
using VRageMath;

namespace ScriptingClass
{
    public class Program : MyGridProgram
    {
        /// Copy code from here

        /// <summary>
        /// BastionCopterHUD - by Paolo
        ///
        /// Compact sprite HUD for the Bastion Copter (fighter cockpit with six
        /// small screens): icon + colored bar + number per row, no labels.
        ///
        /// Every cockpit screen gets a comma-separated list of widgets in the PB
        /// CustomData ([BastionHUD] Screen0..Screen5). "off" leaves the screen
        /// alone; "tss:<name>" puts a built-in game app there (default for the
        /// top center: tss:TSS_ArtificialHorizon). Widgets (one row each):
        ///   alert   - flashing red box with the top alert, green dot when all OK
        ///   pwr     - battery charge; bar green = charging, orange = draining,
        ///             steel blue = steady, red = low; behind it (ShowFuelReserve)
        ///             blue = charge the H2 in tanks can add, dark blue = charge
        ///             the ice in cargo can add (gray: no generator running)
        ///   h2      - hydrogen tanks; bar green = filling, orange = emptying,
        ///             cyan = steady, red = low
        ///   reactor - uranium in reactors; icon = reactor state (green making
        ///             power, cyan idle, yellow no fuel, red broken)
        ///   ice     - ice in all inventories; icon color = O2/H2 generator:
        ///             green producing, cyan on but idle, gray off, red broken
        ///   lamps   - 2 rows of status lamps: D dampeners, P landing gear,
        ///             C connector, AI autopilot/AI, T turrets, Z eco; then only
        ///             the sources the ship has: R reactor, H2 engine (green
        ///             making power, cyan idle, yellow no fuel, red broken),
        ///             O2/H2 generator (green producing, cyan idle, steel blue
        ///             switched off by the script: H2 full), S solar
        ///             (green strong sun, yellow weak, dark night), then alert groups
        ///             as icons: arrow = flight (ground/mass), bolt = power,
        ///             crosshair = combat (hit/threat/enemy/ammo/damage)
        ///   load    - power load vs what sources can give (yellow -> red)
        ///   alt     - altitude + vertical speed, arrow up/down, red = ZIEMIA
        ///   spd     - speed
        ///   lift    - mass vs max mass working thrusters can hover (green->red)
        ///   thr     - working / all thrusters
        ///   hull    - hull integrity (armor too)
        ///   ammo    - one row per ammo type: item icon, bar, count
        ///   enemy   - hostile count + nearest distance
        ///   enemies - three rows: nearest contacts, distance, closing speed
        ///
        /// Alerts (screens flash; plus sound if a Sound Block is on the grid):
        ///   ZIEMIA (descending faster than you can brake), TRAFIENIE (hull hit),
        ///   ZAGROZENIE (enemy close and closing in - PB can not see a lock-on),
        ///   MASA (heavier than thrusters can hover), PRZECIAZENIE (power load),
        ///   ENERGIA (battery + H2 low), RECHARGE (battery in Recharge undocked),
        ///   WROG (new enemy), AMMO (low), USZKODZENIA (broken block).
        ///
        /// TARGET LOCK + INCOMING MISSILE (the PB API can not see either directly,
        /// an Event Controller passes them in as arguments):
        ///   Event Controller #1, event "Distance to Locked Target", block = the
        ///     cockpit, threshold e.g. 10000 m, condition "<=":
        ///     slot 1 = this PB Run "lock", slot 2 = this PB Run "unlock".
        ///   Event Controller #2, event "Incoming Missile", distance e.g. 3000 m:
        ///     slot 1 = PB Run "missile", slot 2 = PB Run "nomissile".
        /// While locked, screen TargetScreen shows the target instead of the
        /// horizon: name / relation, distance + closing speed, direction arrow,
        /// target speed, time to contact, size. Target data comes from turrets
        /// that have it as target, else a camera raycast along the cockpit nose.
        /// "lock"/"unlock" also work from a toolbar button without the controller.
        ///
        /// ECO (power save): landed + no pilot + no fight for EcoDelaySec ->
        ///   thrusters, gyros, lights, projectors off; H2 engine / reactor run
        ///   only to recharge the battery when fuel allows. Lamp Z, alert box
        ///   "ECO". Restored when a pilot sits in or the ship is unlocked.
        ///
        /// Arguments: "mute", "refresh", "reset" (hull baseline), "test" (sound),
        ///            "lock", "unlock", "missile", "nomissile", "eco on", "eco off".
        /// Server-friendly: Update10, flight check every tick, everything else one
        /// small task per run.
        /// </summary>

        // ------- CONFIG -------
        // Target lock + sound - change here:
        static readonly bool TargetScreenOnLock = true;  // false = horizon stays when locked
        const int TargetScreen = 0;            // cockpit screen for target details
        const double LockScanRange = 3000;     // camera raycast range, m
        const double TargetStaleSec = 3;       // older target data shown gray
        const double MissileForgetSec = 60;    // "missile" without "nomissile"
        static readonly bool SoundOn = true;             // false = screens only, no sound
        const float SoundVolume = 1f;
        static readonly bool SoundOnLock = true;         // short sound when a target is locked
        static readonly bool SoundOnMissile = true;      // alarm on incoming missile lock
        // ECO / power save: landed (gear locked or connector) + nobody in the
        // cockpit + no fight -> after EcoDelaySec thrusters, gyros, lights,
        // projectors go off; the H2 engine / reactor runs only to recharge the
        // battery (below EcoBatResume, until EcoBatFull) and only with fuel.
        // Everything is restored the moment a pilot sits in or the ship moves.
        static readonly bool EcoMode = true;
        const double EcoDelaySec = 30;
        const double EcoBatResume = 0.90;      // start charging below this
        const double EcoBatFull = 0.98;        // stop charging (save fuel) above
        const double EcoMinH2 = 0.20;          // keep this much H2 for flying
        const double EcoMinUraniumKg = 1.0;
        static readonly bool EcoLightsOff = true;
        static readonly bool EcoTurretsOff = false;      // true = turrets sleep too
        // O2/H2 generator control: the game keeps it at full 100 kW even with
        // the H2 tanks full (it still makes a trickle of O2 when there is no O2
        // tank). Off at GenH2Off, on again below GenH2On, when the cockpit's
        // O2 drops below GenO2On, or in a fight. Args "gen off" / "gen auto".
        static readonly bool GenControl = true;
        const double GenH2Off = 0.95;
        const double GenH2On = 0.50;
        const double GenO2On = 0.50;
        const double UTrendPerSec = 0.000001;  // uranium kg/s counted as burning
        // Fuel reserve on the battery bar (ice -> O2/H2 generator -> H2 ->
        // H2 engine -> battery): green = charge, blue = what the H2 in the
        // tanks can add, dark blue = what the ice in cargo can add. Ice is gray
        // when no generator is on. Battery capacity is read from the blocks;
        // what the PB API cannot read comes from the game files (checked with
        // BuildInfo in game) and is picked per block type in EngineMJPerLiter():
        //   small H2 engine 500 kW at 50 L/s, large 5 MW at 1000 L/s.
        // Only working blocks count: add, remove or break one and it follows.
        static readonly bool ShowFuelReserve = true;
        const double IceToH2LitersPerKg = 20;         // every O2/H2 generator
        const double BatteryChargeEfficiency = 0.8;   // battery "Charge Efficiency: 80%"
        // Battery / H2 bar color: green = rising, orange = falling,
        // base color = steady, red = below the warning level.
        const double BatTrendMW = 0.001;       // net MW counted as charging/draining
        const double H2TrendPerSec = 0.00002;  // tank fill change/s (0.002 %/s)
        const int InventoriesPerTick = 8;
        const int CellsPerTick = 300;
        const int SlimsPerTick = 40;
        const int RefreshEveryRounds = 30;
        const int RediscoverEveryRounds = 15;
        const double ReactionSec = 1.0;
        const double BrakeSafety = 1.3;
        const double MinDescentAlert = 2.0;
        const double ImpactWarnSec = 3.0;
        const double HitAlertSec = 5.0;
        const double NewEnemyAlertSec = 6.0;
        const double EnemyForgetSec = 15.0;
        const double ThreatClosing = 5.0;
        const double UraniumWarnKg = 0.5;
        const int EnemyRows = 3;
        static readonly Color CGreen = new Color(60, 220, 90);
        static readonly Color CCyan = new Color(70, 190, 255);
        static readonly Color CYellow = new Color(255, 200, 40);
        static readonly Color CRed = new Color(255, 60, 45);
        static readonly Color COrange = new Color(255, 130, 20);
        static readonly Color CSteelBlue = new Color(110, 150, 190);
        static readonly Color CH2Layer = new Color(40, 110, 200);
        static readonly Color CIceLayer = new Color(20, 45, 110);
        static readonly Color CIceOff = new Color(60, 60, 65);
        static readonly Color CWhite = new Color(220, 230, 235);
        static readonly Color CGray = new Color(110, 120, 125);
        static readonly Color CBarBg = new Color(35, 40, 45);
        static readonly Color CBg = new Color(0, 0, 0);
        // ----------------------

        enum W { Alert, Lamps, Ice, Reactor, Pwr, H2, Load, Alt, Spd, Lift, Thr, Hull, Ammo, Enemy, Enemies }

        class Display
        {
            public IMyTextSurface Surface;
            public readonly List<W> Widgets = new List<W>();
            public RectangleF View;
            public float LineH;   // text height in px at scale 1
            public bool Toggle;
            public int Index;
            public string App;        // built-in game app (tss:...) or null
            public bool ShowedTarget;
        }

        class Alert
        {
            public string Text, Short, Sound; public double Repeat;
            public bool Active, Muted;
            public Alert(string text, string shortText, string sound, double repeat)
            { Text = text; Short = shortText; Sound = sound; Repeat = repeat; }
        }

        const int AGround = 0, AMissile = 1, AHit = 2, AThreat = 3, AOverweight = 4, AOverload = 5,
                  APowerLow = 6, ARecharge = 7, AEnemy = 8, AAmmo = 9, ABroken = 10, ALock = 11;
        readonly Alert[] _alerts =
        {
            new Alert("ZIEMIA - HAMUJ", "ZIEMIA", "Alert1", 1.5),
            new Alert("RAKIETA - LOCK!", "RAKIETA", SoundOnMissile ? "Alert1" : null, 2),
            new Alert("TRAFIENIE", "TRAF", "Alert2", 3),
            new Alert("ZAGROZENIE", "ZAGR", "EnemyDetected", 5),
            new Alert("MASA > UDZWIG", "MASA", "Alert3", 10),
            new Alert("PRZECIAZENIE", "PRZEC", "Alert3", 10),
            new Alert("MALO ENERGII", "ENERG", "Alert3", 30),
            new Alert("BAT RECHARGE", "RECH", "Alert3", 0),
            new Alert("WROG", "WROG", "EnemyDetected", 0),
            new Alert("MALO AMMO", "AMMO", "Alert2", 0),
            new Alert("USZKODZENIA", "USZK", "Alert2", 0),
            new Alert("CEL ZALOCKOWANY", "CEL", SoundOnLock ? "ObjectiveComplete" : null, 0),
        };

        class Enemy
        {
            public string Name; public bool Hostile, HasPos;
            public double Dist, Closing, LastSeen;
        }

        class HullEntry { public IMyCubeGrid Grid; public IMySlimBlock Slim; }

        class Target
        {
            public long Id; public string Name; public MyDetectedEntityType Type;
            public MyRelationsBetweenPlayerAndBlock Rel;
            public Vector3D Pos, Vel; public double Size, Seen; public string Src;
        }

        bool _lockOn, _missile;
        double _lockSince, _missileSince;
        Target _tgt;
        int _scanIdx, _tick;
        readonly List<IMyCameraBlock> _cameras = new List<IMyCameraBlock>();
        static readonly float[] ScanPattern = { 0, 0, 1, 0, -1, 0, 0, 1, 0, -1, 2, 2, -2, 2, 2, -2, -2, -2 };

        class Job
        {
            public readonly Action Run;
            public Job(Action run) { Run = run; }
        }

        // ---- scheduling ----
        readonly Queue<Job> _jobs = new Queue<Job>();
        int _round;
        bool _refreshRequested = true;
        double _now;
        string _status = "start...";

        // ---- blocks ----
        IMyShipController _cockpit;
        IMySoundBlock _sound;
        readonly List<IMyTerminalBlock> _allBlocks = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thrusters = new List<IMyThrust>();
        readonly List<IMyReactor> _reactors = new List<IMyReactor>();
        readonly List<IMyBatteryBlock> _batteries = new List<IMyBatteryBlock>();
        readonly List<IMyPowerProducer> _otherProducers = new List<IMyPowerProducer>();
        readonly List<IMyGasTank> _h2Tanks = new List<IMyGasTank>();
        readonly List<IMyPowerProducer> _h2Engines = new List<IMyPowerProducer>();
        readonly List<IMySolarPanel> _solars = new List<IMySolarPanel>();
        readonly List<IMyGasGenerator> _generators = new List<IMyGasGenerator>();
        readonly List<IMyFlightMovementBlock> _autopilots = new List<IMyFlightMovementBlock>();
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<IMyLargeTurretBase> _turrets = new List<IMyLargeTurretBase>();
        readonly List<IMyTerminalBlock> _inventoryBlocks = new List<IMyTerminalBlock>();
        readonly List<IMyTurretControlBlock> _turretControls = new List<IMyTurretControlBlock>();
        readonly List<IMySensorBlock> _sensors = new List<IMySensorBlock>();
        readonly List<IMyDefensiveCombatBlock> _aiDefensive = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyOffensiveCombatBlock> _aiOffensive = new List<IMyOffensiveCombatBlock>();
        readonly List<IMyLandingGear> _gears = new List<IMyLandingGear>();
        readonly List<IMyShipConnector> _connectors = new List<IMyShipConnector>();
        readonly List<Display> _displays = new List<Display>();
        readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        readonly Dictionary<string, string> _soundNames = new Dictionary<string, string>();
        readonly HashSet<string> _spriteNames = new HashSet<string>();

        // ---- flight ----
        bool _hasGravity, _hasElevation, _parked;
        double _g, _elevation, _vDown, _speed, _mass, _liftLevelN, _liftVertN;
        int _thrOk;

        // ---- power ----
        double _batStored, _batMax, _h2Fill = -1, _load, _capacity, _uranium;
        bool _genAllowed = true, _genOn = true, _genKnown;
        double _genNext;
        double _batNet, _h2Liters, _solarNow, _solarRated, _h2MJPerLiter;
        int _solarBroken;                          // MW, + charging, - draining
        double _h2Rate, _h2LastFill = -1, _h2LastTime;  // fill ratio change per second
        int _batRecharge;
        bool _docked;

        // ---- ammo (per ammo subtype) ----
        // ---- ECO ----
        bool _eco, _ecoAllowed = true, _ecoCharging;
        double _ecoCandidate = -1, _ecoNextCharge;
        readonly List<IMyFunctionalBlock> _ecoOff = new List<IMyFunctionalBlock>();
        readonly List<IMyFunctionalBlock> _ecoSources = new List<IMyFunctionalBlock>();
        string _ecoPending;   // restored from Storage after a recompile
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyLightingBlock> _lights = new List<IMyLightingBlock>();
        readonly List<IMyProjector> _projectors = new List<IMyProjector>();
        double _uMax, _uRate, _uLast = -1, _uLastTime;

        readonly Dictionary<string, int> _ammo = new Dictionary<string, int>();
        readonly Dictionary<string, int> _ammoScan = new Dictionary<string, int>();
        readonly Dictionary<string, int> _ammoMax = new Dictionary<string, int>();
        readonly List<string> _ammoTypes = new List<string>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        double _ice, _iceScan, _iceMax;

        // ---- hull ----
        readonly Dictionary<string, HullEntry> _hullIndex = new Dictionary<string, HullEntry>();
        readonly List<HullEntry> _hull = new List<HullEntry>();
        int _discGrid; Vector3I _discPos; bool _discActive = true, _discStarted;
        double _mCur, _mMax; int _mDestroyed;
        double _hullPct = 100;
        double _lastHullCur = -1; int _lastDestroyed = -1;
        double _lastHit = -1000;
        int _brokenCount;

        // ---- enemies ----
        readonly Dictionary<long, Enemy> _enemies = new Dictionary<long, Enemy>();
        readonly List<Enemy> _nearest = new List<Enemy>();
        readonly List<MyDetectedEntityInfo> _detected = new List<MyDetectedEntityInfo>();
        readonly List<long> _scratchIds = new List<long>();
        double _lastNewEnemy = -1000, _lastAnyEnemy = -1000;

        // ---- sound ----
        int _playingAlert = -1;
        double _lastPlay;

        // ---- config ----
        readonly MyIni _ini = new MyIni();
        string _cockpitName = "", _soundName = "";
        double _threatRange = 800, _groundMargin = 5, _batWarnPct = 15;
        int _ammoWarn = 2;
        readonly string[] _screenConfig =
        {
            "tss:TSS_ArtificialHorizon",            // 0 top center: game horizon
            "pwr,h2,ice",                           // 1 top left
            "ammo,enemy",                           // 2 top right
            "lamps,alert",                          // 3 keyboard strip
            "alt,spd,lift,thr,hull,enemies",        // 4 bottom center
            "off",                                  // 5 numpad
        };

        readonly StringBuilder _sb = new StringBuilder(64);
        int _renderCount;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            if (Storage.StartsWith("ECO|")) _ecoPending = Storage;
        }

        // ECO state survives a recompile / world reload, so what ECO switched
        // off still gets switched back on.
        public void Save()
        {
            if (!_eco) { Storage = ""; return; }
            var sb = new StringBuilder("ECO|");
            for (int i = 0; i < _ecoOff.Count; i++) sb.Append(_ecoOff[i].EntityId).Append(',');
            sb.Append('|');
            for (int i = 0; i < _ecoSources.Count; i++) sb.Append(_ecoSources[i].EntityId).Append(',');
            Storage = sb.ToString();
        }

        public void Main(string argument, UpdateType updateSource)
        {
            _now += Runtime.TimeSinceLastRun.TotalSeconds;

            switch ((argument ?? "").Trim().ToLowerInvariant())
            {
                case "refresh": _refreshRequested = true; break;
                case "reset": ResetHull(); _status = "Hull baseline reset"; break;
                case "mute":
                    for (int i = 0; i < _alerts.Length; i++) if (_alerts[i].Active) _alerts[i].Muted = true;
                    if (_sound != null) _sound.Stop();
                    _playingAlert = -1;
                    _status = "Muted";
                    break;
                case "test": PlaySound("Alert1"); break;
                case "lock":
                    if (!_lockOn) { _lockOn = true; _lockSince = _now; _tgt = null; _scanIdx = 0; }
                    break;
                case "unlock":
                    _lockOn = false; _tgt = null;
                    for (int i = 0; i < _displays.Count; i++)
                        if (_displays[i].Index == TargetScreen) Render(_displays[i]);   // horizon back now
                    break;
                case "missile": _missile = true; _missileSince = _now; break;
                case "nomissile": _missile = false; break;
                case "eco off": _ecoAllowed = false; if (_eco) EcoExit(); _status = "ECO wylaczone"; break;
                case "eco on": _ecoAllowed = true; _status = "ECO wlaczone"; break;
                case "gen off": _genAllowed = false; GenSet(true); _status = "Generator: reczny"; break;
                case "gen auto": _genAllowed = true; _status = "Generator: auto"; break;
            }

            try
            {
                if (_refreshRequested || _cockpit == null || _cockpit.Closed) DoRefresh();
                FlightTick();
                _tick++;
                if (_lockOn)
                {
                    TrackTarget();
                    // Target screen refreshes ~3x/s, not once per round.
                    if (TargetScreenOnLock && _tick % 2 == 0)
                        for (int i = 0; i < _displays.Count; i++)
                            if (_displays[i].Index == TargetScreen) Render(_displays[i]);
                }
                if (_jobs.Count == 0) BuildRound();
                if (_jobs.Count > 0) _jobs.Dequeue().Run();
                EcoTick();
                if (_now >= _genNext) { _genNext = _now + 1; GenTick(); }
                UpdateAlerts();
                UpdateSound();
            }
            catch (Exception ex)
            {
                _status = "ERR: " + ex.Message;
                _refreshRequested = true;
            }

            Echo("BastionCopterHUD | round " + _round);
            Echo("Cockpit: " + (_cockpit != null ? _cockpit.CustomName : "BRAK"));
            Echo("Sound: " + (_sound != null ? _sound.CustomName : "brak (tylko ekrany)"));
            Echo("Thr " + _thrusters.Count + " | Guns " + _guns.Count + " | Hull " + _hull.Count + " | Screens " + _displays.Count);
            Echo("Alert: " + TopAlertText());
            Echo(_status);
            Echo($"Last run: {Runtime.LastRunTimeMs:0.000} ms | Instr: {Runtime.CurrentInstructionCount}/{Runtime.MaxInstructionCount}");
        }

        // =====================================================================
        // Round = list of small jobs, one per run.
        // =====================================================================

        void BuildRound()
        {
            _round++;
            if (_round % RefreshEveryRounds == 0) _refreshRequested = true;

            _jobs.Enqueue(new Job(ScanPower));

            _jobs.Enqueue(new Job(BeginAmmoScan));
            int count = _inventoryBlocks.Count;
            for (int start = 0; start < count; start += InventoriesPerTick)
            {
                int s = start, e = Math.Min(start + InventoriesPerTick, count);
                _jobs.Enqueue(new Job(() => ScanAmmoChunk(s, e)));
            }
            _jobs.Enqueue(new Job(FinishAmmoScan));

            _jobs.Enqueue(new Job(ScanEnemies));
            _jobs.Enqueue(new Job(ScanBroken));

            if (_round % RediscoverEveryRounds == 0 && !_discActive) StartDiscovery();
            if (_discActive)
            {
                for (int i = 0; i < 3; i++) _jobs.Enqueue(new Job(DiscoverStep));
            }
            else
            {
                _jobs.Enqueue(new Job(BeginMeasure));
                for (int start = 0; start < _hull.Count; start += SlimsPerTick)
                {
                    int s = start, e = Math.Min(start + SlimsPerTick, _hull.Count);
                    _jobs.Enqueue(new Job(() => MeasureChunk(s, e)));
                }
                _jobs.Enqueue(new Job(FinishMeasure));
            }

            _jobs.Enqueue(new Job(ScanEnemies));
            var snapshot = new List<Display>(_displays);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var d = snapshot[i];
                _jobs.Enqueue(new Job(() => Render(d)));
            }
        }

        // =====================================================================
        // Refresh
        // =====================================================================

        void DoRefresh()
        {
            _refreshRequested = false;
            ReadConfig();

            _allBlocks.Clear();
            GridTerminalSystem.GetBlocksOfType(_allBlocks, b => b.IsSameConstructAs(Me));

            _thrusters.Clear(); _reactors.Clear(); _batteries.Clear(); _otherProducers.Clear(); _solars.Clear();
            _h2Tanks.Clear(); _h2Engines.Clear(); _generators.Clear(); _autopilots.Clear(); _guns.Clear(); _turrets.Clear(); _inventoryBlocks.Clear();
            _turretControls.Clear(); _sensors.Clear(); _aiDefensive.Clear(); _aiOffensive.Clear();
            _gears.Clear(); _connectors.Clear(); _displays.Clear(); _grids.Clear(); _cameras.Clear();
            _gyros.Clear(); _lights.Clear(); _projectors.Clear();

            IMyShipController named = null, main = null, first = null, anyCtrl = null;
            IMySoundBlock namedSound = null, firstSound = null;

            for (int i = 0; i < _allBlocks.Count; i++)
            {
                var b = _allBlocks[i];
                if (b.CustomName.Contains("Ignore")) continue;
                if (!_grids.Contains(b.CubeGrid)) _grids.Add(b.CubeGrid);
                if (b.HasInventory) _inventoryBlocks.Add(b);

                var thr = b as IMyThrust;
                if (thr != null) { _thrusters.Add(thr); continue; }
                var reactor = b as IMyReactor;
                if (reactor != null) { _reactors.Add(reactor); continue; }
                var bat = b as IMyBatteryBlock;
                if (bat != null) { _batteries.Add(bat); continue; }
                var prod = b as IMyPowerProducer;
                if (prod != null)
                {
                    _otherProducers.Add(prod);
                    var sol = prod as IMySolarPanel;
                    if (sol != null) _solars.Add(sol);
                    if (prod.BlockDefinition.TypeIdString.Contains("HydrogenEngine")) _h2Engines.Add(prod);
                    continue;
                }
                var tank = b as IMyGasTank;
                if (tank != null)
                {
                    if (tank.BlockDefinition.SubtypeId.Contains("Hydrogen")) _h2Tanks.Add(tank);
                    continue;
                }
                var gen = b as IMyGasGenerator;
                if (gen != null) { _generators.Add(gen); continue; }
                var ap = b as IMyFlightMovementBlock;
                if (ap != null) { _autopilots.Add(ap); continue; }
                var gun = b as IMyUserControllableGun;
                if (gun != null)
                {
                    _guns.Add(gun);
                    var turret = b as IMyLargeTurretBase;
                    if (turret != null) _turrets.Add(turret);
                    continue;
                }
                var tc = b as IMyTurretControlBlock;
                if (tc != null) { _turretControls.Add(tc); continue; }
                var sensor = b as IMySensorBlock;
                if (sensor != null) { _sensors.Add(sensor); continue; }
                var aiD = b as IMyDefensiveCombatBlock;
                if (aiD != null) { _aiDefensive.Add(aiD); continue; }
                var aiO = b as IMyOffensiveCombatBlock;
                if (aiO != null) { _aiOffensive.Add(aiO); continue; }
                var gyro = b as IMyGyro;
                if (gyro != null) { _gyros.Add(gyro); continue; }
                var light = b as IMyLightingBlock;
                if (light != null) { _lights.Add(light); continue; }
                var proj = b as IMyProjector;
                if (proj != null) { _projectors.Add(proj); continue; }
                var cam = b as IMyCameraBlock;
                if (cam != null) { _cameras.Add(cam); cam.EnableRaycast = true; continue; }
                var gear = b as IMyLandingGear;
                if (gear != null) { _gears.Add(gear); continue; }
                var conn = b as IMyShipConnector;
                if (conn != null) { _connectors.Add(conn); continue; }
                var snd = b as IMySoundBlock;
                if (snd != null)
                {
                    if (_soundName.Length > 0 && snd.CustomName == _soundName) namedSound = snd;
                    if (firstSound == null) firstSound = snd;
                    continue;
                }
                var ctrl = b as IMyShipController;
                if (ctrl != null)
                {
                    if (anyCtrl == null) anyCtrl = ctrl;
                    var tsp = b as IMyTextSurfaceProvider;
                    if (tsp == null || tsp.SurfaceCount == 0) continue;
                    if (_cockpitName.Length > 0 && ctrl.CustomName == _cockpitName) named = ctrl;
                    if (ctrl.IsMainCockpit && main == null) main = ctrl;
                    if (first == null) first = ctrl;
                }
            }

            _cockpit = named ?? main ?? first ?? anyCtrl;
            _sound = namedSound ?? firstSound;
            ResolveSounds();

            var provider = _cockpit as IMyTextSurfaceProvider;
            if (provider != null)
            {
                for (int i = 0; i < provider.SurfaceCount; i++)
                {
                    var s = provider.GetSurface(i);
                    if (s == null || i >= _screenConfig.Length) continue;
                    var d = new Display { Surface = s, Index = i };
                    ParseWidgets(_screenConfig[i], d.Widgets);
                    string cfg = _screenConfig[i];
                    if (cfg.StartsWith("tss:", StringComparison.OrdinalIgnoreCase))
                    {
                        d.App = cfg.Substring(4).Trim();
                        ApplyApp(d);
                    }
                    else if (d.Widgets.Count == 0)
                    {
                        // "off": leave it alone (unless it is the target screen,
                        // which gets set up only while a target is locked).
                        if (!(TargetScreenOnLock && i == TargetScreen)) continue;
                    }
                    else SetupSurface(d);
                    _displays.Add(d);
                }
            }

            _status = _cockpit == null ? "Brak kokpitu!" : "OK";
            if (_ecoPending != null) EcoRestoreFromStorage();
        }

        void ReadConfig()
        {
            MyIniParseResult result;
            if (!_ini.TryParse(Me.CustomData, out result))
            {
                _status = "CustomData to nie INI - domyslne ustawienia";
                return;
            }
            const string S = "BastionHUD";
            bool fresh = !_ini.ContainsSection(S);
            bool dirty = false;
            _cockpitName = IniStr(S, "Cockpit", "", ref dirty);
            _soundName = IniStr(S, "SoundBlock", "", ref dirty);
            // v1 defaults -> v2 defaults (only if the user never changed them).
            if (_ini.Get(S, "Screen1").ToString() == "pwr,h2,load") { _ini.Set(S, "Screen1", "pwr,h2,ice"); dirty = true; }
            if (_ini.Get(S, "Screen0").ToString() == "off") { _ini.Set(S, "Screen0", "tss:TSS_ArtificialHorizon"); dirty = true; }
            if (_ini.Get(S, "Screen3").ToString() == "alert") { _ini.Set(S, "Screen3", "lamps,alert"); dirty = true; }
            for (int i = 0; i < _screenConfig.Length; i++)
                _screenConfig[i] = IniStr(S, "Screen" + i, _screenConfig[i], ref dirty).Trim();
            _threatRange = IniNum(S, "ThreatRange", 800, ref dirty);
            _groundMargin = IniNum(S, "GroundMargin", 5, ref dirty);
            _batWarnPct = IniNum(S, "BatteryWarnPct", 15, ref dirty);
            _ammoWarn = (int)IniNum(S, "AmmoWarn", 2, ref dirty);
            if (fresh)
                _ini.SetSectionComment(S, " ScreenN: lista widgetow po przecinku, off, albo tss:TSS_ArtificialHorizon\n alert,lamps,pwr,h2,ice,load,alt,spd,lift,thr,hull,ammo,enemy,enemies");
            if (dirty) Me.CustomData = _ini.ToString();
        }

        string IniStr(string s, string k, string def, ref bool dirty)
        {
            if (!_ini.ContainsKey(s, k)) { _ini.Set(s, k, def); dirty = true; return def; }
            return _ini.Get(s, k).ToString(def);
        }

        double IniNum(string s, string k, double def, ref bool dirty)
        {
            if (!_ini.ContainsKey(s, k)) { _ini.Set(s, k, def); dirty = true; return def; }
            return _ini.Get(s, k).ToDouble(def);
        }

        static void ParseWidgets(string cfg, List<W> into)
        {
            var parts = cfg.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                switch (parts[i].Trim().ToLowerInvariant())
                {
                    case "alert": into.Add(W.Alert); break;
                    case "lamps": into.Add(W.Lamps); break;
                    case "ice": into.Add(W.Ice); break;
                    case "reactor": into.Add(W.Reactor); break;
                    case "pwr": into.Add(W.Pwr); break;
                    case "h2": into.Add(W.H2); break;
                    case "load": into.Add(W.Load); break;
                    case "alt": into.Add(W.Alt); break;
                    case "spd": into.Add(W.Spd); break;
                    case "lift": into.Add(W.Lift); break;
                    case "thr": into.Add(W.Thr); break;
                    case "hull": into.Add(W.Hull); break;
                    case "ammo": into.Add(W.Ammo); break;
                    case "enemy": into.Add(W.Enemy); break;
                    case "enemies": into.Add(W.Enemies); break;
                }
            }
        }

        void SetupSurface(Display d)
        {
            var s = d.Surface;
            s.ContentType = ContentType.SCRIPT;
            s.Script = "";
            s.ScriptBackgroundColor = CBg;
            d.View = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            _sb.Clear(); _sb.Append("0");
            d.LineH = Math.Max(1f, s.MeasureStringInPixels(_sb, "White", 1f).Y);
            if (_spriteNames.Count == 0)
            {
                var names = new List<string>();
                s.GetSprites(names);
                for (int i = 0; i < names.Count; i++) _spriteNames.Add(names[i]);
            }
        }

        void ResolveSounds()
        {
            _soundNames.Clear();
            if (_sound == null) return;
            var names = new List<string>();
            _sound.GetSounds(names);
            string[] keys = { "Alert1", "Alert2", "Alert3", "EnemyDetected", "ObjectiveComplete" };
            for (int k = 0; k < keys.Length; k++)
            {
                string found = null;
                for (int i = 0; i < names.Count && found == null; i++)
                    if (names[i].IndexOf(keys[k], StringComparison.OrdinalIgnoreCase) >= 0) found = names[i];
                _soundNames[keys[k]] = found ?? ("SoundBlock" + keys[k]);
            }
        }

        // =====================================================================
        // Flight - every tick
        // =====================================================================

        void FlightTick()
        {
            if (_cockpit == null) return;

            Vector3D grav = _cockpit.GetNaturalGravity();
            _g = grav.Length();
            _hasGravity = _g > 0.05;
            Vector3D gravDir = _hasGravity ? grav / _g : Vector3D.Zero;
            Vector3D up = _cockpit.WorldMatrix.Up;

            Vector3D vel = _cockpit.GetShipVelocities().LinearVelocity;
            _speed = vel.Length();
            _vDown = _hasGravity ? Vector3D.Dot(vel, gravDir) : 0;
            _mass = _cockpit.CalculateShipMass().PhysicalMass;

            _liftLevelN = _liftVertN = 0;
            _thrOk = 0;
            for (int i = 0; i < _thrusters.Count; i++)
            {
                var t = _thrusters[i];
                if (t.Closed) continue;
                // Thrusters ECO switched off still count: they come back on take-off.
                bool ecoOff = _eco && t.IsFunctional && !t.Enabled && _ecoOff.Contains(t);
                if (!t.IsWorking && !ecoOff) continue;
                _thrOk++;
                // Thrust pushes the ship toward the block's Backward.
                Vector3D dir = t.WorldMatrix.Backward;
                double f = t.MaxEffectiveThrust;
                _liftLevelN += f * Math.Max(0, Vector3D.Dot(dir, up));
                if (_hasGravity) _liftVertN += f * Math.Max(0, -Vector3D.Dot(dir, gravDir));
            }

            _parked = false;
            for (int i = 0; i < _gears.Count; i++) if (!_gears[i].Closed && _gears[i].IsLocked) _parked = true;
            for (int i = 0; i < _connectors.Count; i++)
                if (!_connectors[i].Closed && _connectors[i].Status == MyShipConnectorStatus.Connected) _parked = true;
            _docked = _parked;

            _hasElevation = _hasGravity && _cockpit.TryGetPlanetElevation(MyPlanetElevation.Surface, out _elevation);

            bool ground = false;
            if (_hasElevation && !_parked && _vDown > MinDescentAlert && _mass > 0)
            {
                double tti = _elevation / _vDown;
                double aUp = _liftVertN / _mass - _g;  // net braking acceleration
                double need = aUp > 0.2
                    ? _vDown * _vDown / (2 * aUp) * BrakeSafety + _vDown * ReactionSec + _groundMargin
                    : double.MaxValue;
                ground = (_elevation < need && tti < 20) || tti < ImpactWarnSec;
            }
            SetAlert(AGround, ground);
            SetAlert(AOverweight, _hasGravity && !_parked && _mass * _g > _liftLevelN);
        }

        // =====================================================================
        // Power: batteries, H2 engines + tanks, reactors
        // =====================================================================

        void ScanPower()
        {
            _batStored = _batMax = _load = _capacity = _uranium = 0;
            _batNet = 0;
            _batRecharge = 0;
            bool fuelSource = false;

            for (int i = 0; i < _reactors.Count; i++)
            {
                var r = _reactors[i];
                if (r.Closed || !r.IsFunctional) continue;
                _load += r.CurrentOutput;
                _items.Clear();
                r.GetInventory(0).GetItems(_items);
                double u = 0;
                for (int k = 0; k < _items.Count; k++)
                    if (_items[k].Type.SubtypeId == "Uranium") u += (double)_items[k].Amount;
                _uranium += u;
                if (r.IsWorking && u > 0) { fuelSource = true; _capacity += r.MaxOutput; }
            }

            double h2Cap = 0, h2Have = 0;
            for (int i = 0; i < _h2Tanks.Count; i++)
            {
                var t = _h2Tanks[i];
                if (t.Closed || !t.IsFunctional) continue;
                h2Cap += t.Capacity;
                h2Have += t.Capacity * t.FilledRatio;
            }
            if (_uranium > _uMax) _uMax = _uranium;
            if (_reactors.Count > 0 && _uLast >= 0 && _now - _uLastTime > 0.1)
                _uRate = _uRate * 0.5 + (_uranium - _uLast) / (_now - _uLastTime) * 0.5;
            if (_reactors.Count > 0) { _uLast = _uranium; _uLastTime = _now; }
            _h2Liters = h2Have;
            _h2Fill = h2Cap > 0 ? h2Have / h2Cap : -1;
            if (_h2Fill >= 0 && _h2LastFill >= 0 && _now - _h2LastTime > 0.1)
            {
                double rate = (_h2Fill - _h2LastFill) / (_now - _h2LastTime);
                _h2Rate = _h2Rate * 0.5 + rate * 0.5;   // light smoothing
            }
            if (_h2Fill >= 0) { _h2LastFill = _h2Fill; _h2LastTime = _now; }

            for (int i = 0; i < _batteries.Count; i++)
            {
                var b = _batteries[i];
                if (b.Closed || !b.IsFunctional) continue;
                _batStored += b.CurrentStoredPower;
                _batNet += b.CurrentInput - b.CurrentOutput;
                _batMax += b.MaxStoredPower;
                _load += b.CurrentOutput;
                if (b.ChargeMode == ChargeMode.Recharge) _batRecharge++;
                else if (b.IsWorking && b.HasCapacityRemaining) _capacity += b.MaxOutput;
            }

            // H2 engines and anything else that makes power.
            for (int i = 0; i < _otherProducers.Count; i++)
            {
                var p = _otherProducers[i];
                if (p.Closed || !p.IsWorking) continue;
                _load += p.CurrentOutput;
                _capacity += p.MaxOutput;
                if (p is IMySolarPanel) { if (p.MaxOutput > 0.0001) fuelSource = true; }
                else if (_h2Fill > 0.001) fuelSource = true;
            }

            // Solar: MaxOutput is what the sun gives now; rated from the game files.
            _solarNow = _solarRated = 0; _solarBroken = 0;
            for (int i = 0; i < _solars.Count; i++)
            {
                var sp = _solars[i];
                if (sp.Closed || !sp.IsFunctional) { _solarBroken++; continue; }
                _solarRated += SolarRatedMW(sp.BlockDefinition.SubtypeId);
                if (sp.IsWorking) _solarNow += sp.MaxOutput;
            }

            // H2 engine energy per liter, averaged over working engines by size.
            double eW = 0, eSum = 0;
            for (int i = 0; i < _h2Engines.Count; i++)
            {
                var e = _h2Engines[i];
                if (e.Closed || !e.IsFunctional) continue;
                double rated, mj = EngineMJPerLiter(e.BlockDefinition.SubtypeId, out rated);
                eW += rated; eSum += mj * rated;
            }
            _h2MJPerLiter = eW > 0 ? eSum / eW : 0;

            double batPct = _batMax > 0 ? _batStored / _batMax * 100 : 0;
            bool noPower = _capacity <= 0.0001;
            bool lowBat = _batteries.Count > 0 && batPct < _batWarnPct;
            bool lowFuel = (_h2Fill >= 0 && _h2Fill < 0.1) || (_reactors.Count > 0 && _uranium < UraniumWarnKg);
            SetAlert(AOverload, !noPower && _load >= _capacity * 0.97);
            SetAlert(APowerLow, noPower || (lowBat && !fuelSource) || (lowFuel && (_batteries.Count == 0 || batPct < 50)));
            SetAlert(ARecharge, _batRecharge > 0 && !_docked);
        }

        // =====================================================================
        // Ammo, summed per ammo type over guns, turrets and cargo
        // =====================================================================

        void BeginAmmoScan() { _ammoScan.Clear(); _iceScan = 0; }

        void ScanAmmoChunk(int start, int end)
        {
            for (int i = start; i < end && i < _inventoryBlocks.Count; i++)
            {
                var b = _inventoryBlocks[i];
                if (b.Closed) continue;
                for (int inv = 0; inv < b.InventoryCount; inv++)
                {
                    _items.Clear();
                    b.GetInventory(inv).GetItems(_items);
                    for (int k = 0; k < _items.Count; k++)
                    {
                        var it = _items[k];
                        if (it.Type.TypeId == "MyObjectBuilder_Ore" && it.Type.SubtypeId == "Ice")
                        { _iceScan += (double)it.Amount; continue; }
                        if (it.Type.TypeId != "MyObjectBuilder_AmmoMagazine") continue;
                        int have;
                        _ammoScan.TryGetValue(it.Type.SubtypeId, out have);
                        _ammoScan[it.Type.SubtypeId] = have + it.Amount.ToIntSafe();
                    }
                }
            }
        }

        void FinishAmmoScan()
        {
            _ice = _iceScan;
            if (_ice > _iceMax) _iceMax = _ice;

            // Types seen once stay listed (shown as 0 when used up).
            foreach (var kv in _ammoScan)
                if (!_ammoTypes.Contains(kv.Key)) { _ammoTypes.Add(kv.Key); _ammoTypes.Sort(); }

            bool low = false;
            for (int i = 0; i < _ammoTypes.Count; i++)
            {
                string t = _ammoTypes[i];
                int n;
                _ammoScan.TryGetValue(t, out n);
                _ammo[t] = n;
                int max;
                _ammoMax.TryGetValue(t, out max);
                if (n > max) _ammoMax[t] = n;
                if (n < _ammoWarn) low = true;
            }
            SetAlert(AAmmo, _guns.Count > 0 && low);
        }

        // =====================================================================
        // Broken functional blocks
        // =====================================================================

        void ScanBroken()
        {
            _brokenCount = 0;
            for (int i = 0; i < _allBlocks.Count; i++)
                if (_allBlocks[i].Closed || !_allBlocks[i].IsFunctional) _brokenCount++;
            SetAlert(ABroken, _brokenCount > 0);
        }

        // =====================================================================
        // Hull: every block incl. armor, discovered cell by cell
        // =====================================================================

        void ResetHull()
        {
            _hull.Clear(); _hullIndex.Clear();
            _lastHullCur = -1; _lastDestroyed = -1;
            _hullPct = 100;
            StartDiscovery();
        }

        void StartDiscovery()
        {
            _discActive = true;
            _discStarted = false;
        }

        void DiscoverStep()
        {
            if (!_discActive) return;
            if (!_discStarted) { _discGrid = 0; _discStarted = true; if (_grids.Count > 0) _discPos = _grids[0].Min; }

            int budget = CellsPerTick;
            while (budget-- > 0)
            {
                if (_discGrid >= _grids.Count) { _discActive = false; return; }
                var g = _grids[_discGrid];
                if (g.Closed) { NextDiscGrid(); continue; }

                if (g.CubeExists(_discPos))
                {
                    var slim = g.GetCubeBlock(_discPos);
                    if (slim != null)
                    {
                        string key = g.EntityId + ":" + slim.Position;
                        HullEntry e;
                        if (!_hullIndex.TryGetValue(key, out e))
                        {
                            e = new HullEntry { Grid = g, Slim = slim };
                            _hullIndex[key] = e;
                            _hull.Add(e);
                        }
                        else if (e.Slim != slim) e.Slim = slim; // rebuilt in place
                    }
                }

                var max = g.Max;
                _discPos.X++;
                if (_discPos.X > max.X) { _discPos.X = g.Min.X; _discPos.Y++; }
                if (_discPos.Y > max.Y) { _discPos.Y = g.Min.Y; _discPos.Z++; }
                if (_discPos.Z > max.Z) NextDiscGrid();
            }
        }

        void NextDiscGrid()
        {
            _discGrid++;
            if (_discGrid < _grids.Count) _discPos = _grids[_discGrid].Min;
        }

        void BeginMeasure() { _mCur = _mMax = 0; _mDestroyed = 0; }

        void MeasureChunk(int start, int end)
        {
            for (int i = start; i < end && i < _hull.Count; i++)
            {
                var e = _hull[i];
                var s = e.Slim;
                _mMax += s.MaxIntegrity;
                if (e.Grid.Closed || s.IsDestroyed) { _mDestroyed++; continue; }
                _mCur += Math.Max(0, s.BuildIntegrity - s.CurrentDamage);
            }
        }

        void FinishMeasure()
        {
            if (_mMax <= 0) return;
            _hullPct = _mCur / _mMax * 100;
            if (_lastHullCur >= 0 && (_mCur < _lastHullCur - _mMax * 0.002 || _mDestroyed > _lastDestroyed))
                _lastHit = _now;
            _lastHullCur = _mCur;
            _lastDestroyed = _mDestroyed;
        }

        // =====================================================================
        // Enemies: turrets, turret controllers, sensors, AI combat blocks
        // =====================================================================

        void ScanEnemies()
        {
            if (_cockpit == null) return;
            Vector3D myPos = _cockpit.GetPosition();
            Vector3D myVel = _cockpit.GetShipVelocities().LinearVelocity;

            for (int i = 0; i < _turrets.Count; i++)
            {
                var t = _turrets[i];
                if (!t.Closed && t.IsWorking && t.HasTarget) Upsert(t.GetTargetedEntity(), myPos, myVel);
            }
            for (int i = 0; i < _turretControls.Count; i++)
            {
                var tc = _turretControls[i];
                if (!tc.Closed && tc.IsWorking && tc.HasTarget) Upsert(tc.GetTargetedEntity(), myPos, myVel);
            }
            for (int i = 0; i < _sensors.Count; i++)
            {
                var s = _sensors[i];
                if (s.Closed || !s.IsWorking) continue;
                _detected.Clear();
                s.DetectedEntities(_detected);
                for (int k = 0; k < _detected.Count; k++) Upsert(_detected[k], myPos, myVel);
            }
            for (int i = 0; i < _aiDefensive.Count; i++)
                if (!_aiDefensive[i].Closed && _aiDefensive[i].IsFunctional) AiEnemy(_aiDefensive[i].SearchEnemyComponent);
            for (int i = 0; i < _aiOffensive.Count; i++)
                if (!_aiOffensive[i].Closed && _aiOffensive[i].IsFunctional) AiEnemy(_aiOffensive[i].SearchEnemyComponent);

            bool threat = false;
            _scratchIds.Clear();
            _nearest.Clear();
            foreach (var kv in _enemies)
            {
                var e = kv.Value;
                if (_now - e.LastSeen > EnemyForgetSec) { _scratchIds.Add(kv.Key); continue; }
                _nearest.Add(e);
                if (e.Hostile && e.HasPos && e.Dist < _threatRange && (e.Closing > ThreatClosing || e.Dist < _threatRange * 0.3))
                    threat = true;
            }
            for (int i = 0; i < _scratchIds.Count; i++) _enemies.Remove(_scratchIds[i]);
            _nearest.Sort((a, b) => (a.HasPos ? a.Dist : 1e9).CompareTo(b.HasPos ? b.Dist : 1e9));

            SetAlert(AThreat, threat);
        }

        void AiEnemy(IMySearchEnemyComponent search)
        {
            if (search == null || !search.FoundEnemyId.HasValue) return;
            long id = search.FoundEnemyId.Value;
            Enemy e;
            if (!_enemies.TryGetValue(id, out e))
            {
                e = new Enemy { Name = "AI", Hostile = true };
                _enemies[id] = e;
                NewEnemy();
            }
            e.LastSeen = _now;
        }

        void Upsert(MyDetectedEntityInfo info, Vector3D myPos, Vector3D myVel)
        {
            if (info.IsEmpty()) return;
            var rel = info.Relationship;
            bool hostile = rel == MyRelationsBetweenPlayerAndBlock.Enemies;
            if (!hostile && rel != MyRelationsBetweenPlayerAndBlock.Neutral &&
                rel != MyRelationsBetweenPlayerAndBlock.NoOwnership) return;

            Enemy e;
            if (!_enemies.TryGetValue(info.EntityId, out e))
            {
                e = new Enemy();
                _enemies[info.EntityId] = e;
                if (hostile) NewEnemy();
            }
            e.Name = string.IsNullOrEmpty(info.Name) ? info.Type.ToString() : info.Name;
            e.Hostile = hostile;
            e.HasPos = true;
            Vector3D rel3 = info.Position - myPos;
            e.Dist = rel3.Length();
            Vector3D relVel = (Vector3D)info.Velocity - myVel;
            e.Closing = e.Dist > 1 ? -Vector3D.Dot(relVel, rel3 / e.Dist) : 0;
            e.LastSeen = _now;
        }

        void NewEnemy()
        {
            if (_now - _lastAnyEnemy > 30) _lastNewEnemy = _now;
            _lastAnyEnemy = _now;
        }

        // =====================================================================
        // Alerts + sound
        // =====================================================================

        void SetAlert(int id, bool active)
        {
            var a = _alerts[id];
            if (!active) a.Muted = false;
            a.Active = active;
        }

        void UpdateAlerts()
        {
            if (_missile && _now - _missileSince > MissileForgetSec) _missile = false;
            SetAlert(AMissile, _missile);
            SetAlert(ALock, _lockOn);
            SetAlert(AHit, _now - _lastHit < HitAlertSec);
            SetAlert(AEnemy, _now - _lastNewEnemy < NewEnemyAlertSec);
            foreach (var kv in _enemies) if (kv.Value.Hostile) { _lastAnyEnemy = _now; break; }
        }

        int TopAlert(bool includeMuted)
        {
            for (int i = 0; i < _alerts.Length; i++)
                if (_alerts[i].Active && (includeMuted || !_alerts[i].Muted)) return i;
            return -1;
        }

        // Highest active alert that has a sound and is not muted.
        int TopSoundAlert()
        {
            for (int i = 0; i < _alerts.Length; i++)
                if (_alerts[i].Active && !_alerts[i].Muted && _alerts[i].Sound != null) return i;
            return -1;
        }

        string TopAlertText()
        {
            int t = TopAlert(true);
            return t < 0 ? "-" : _alerts[t].Text;
        }

        void UpdateSound()
        {
            if (!SoundOn || _sound == null || _sound.Closed) return;
            int top = TopSoundAlert();
            if (top < 0)
            {
                if (_playingAlert >= 0) { _sound.Stop(); _playingAlert = -1; }
                return;
            }
            var a = _alerts[top];
            if (top != _playingAlert || (a.Repeat > 0 && _now - _lastPlay >= a.Repeat))
            {
                PlaySound(a.Sound);
                _playingAlert = top;
            }
        }

        void PlaySound(string key)
        {
            if (_sound == null || _sound.Closed) return;
            string name;
            if (!_soundNames.TryGetValue(key, out name)) name = "SoundBlock" + key;
            _sound.Stop();
            _sound.Volume = SoundVolume;
            _sound.SelectedSound = name;
            _sound.LoopPeriod = 2f;
            _sound.Play();
            _lastPlay = _now;
        }

        // =====================================================================
        // Sprite rendering: rows of [icon][bar][number]
        // =====================================================================

        // =====================================================================
        // Locked target: turrets first, camera raycast along the nose second
        // =====================================================================

        void TrackTarget()
        {
            if (_cockpit == null) return;
            Vector3D myPos = _cockpit.GetPosition();
            Vector3D fwd = _cockpit.WorldMatrix.Forward;

            // 1) turrets / turret controllers that have a target
            MyDetectedEntityInfo best = new MyDetectedEntityInfo();
            double bestAngle = 0.35;   // ~20 deg off the nose at most
            bool same = false;
            for (int i = 0; i < _turrets.Count + _turretControls.Count && !same; i++)
            {
                MyDetectedEntityInfo info;
                if (i < _turrets.Count)
                {
                    var t = _turrets[i];
                    if (t.Closed || !t.IsWorking || !t.HasTarget) continue;
                    info = t.GetTargetedEntity();
                }
                else
                {
                    var tc = _turretControls[i - _turrets.Count];
                    if (tc.Closed || !tc.IsWorking || !tc.HasTarget) continue;
                    info = tc.GetTargetedEntity();
                }
                if (info.IsEmpty()) continue;
                if (_tgt != null && info.EntityId == _tgt.Id) { best = info; same = true; break; }
                Vector3D dir = Vector3D.Normalize(info.Position - myPos);
                double ang = Math.Acos(MathHelper.Clamp(Vector3D.Dot(dir, fwd), -1, 1));
                if (_tgt == null && ang < bestAngle) { bestAngle = ang; best = info; }
            }
            if (!best.IsEmpty()) { SetTarget(best, "TUR"); return; }

            // 2) one camera raycast per tick
            if (_tgt != null && _now - _tgt.Seen < 0.5) return;
            for (int i = 0; i < _cameras.Count; i++)
            {
                var cam = _cameras[i];
                if (cam.Closed || !cam.IsWorking) continue;
                Vector3D camPos = cam.GetPosition();
                Vector3D aim;
                if (_tgt != null)
                {
                    Vector3D pred = _tgt.Pos + _tgt.Vel * (_now - _tgt.Seen);
                    Vector3D d = pred - camPos;
                    double len = d.Length();
                    if (len > LockScanRange * 1.5) continue;
                    aim = pred + d / Math.Max(len, 1) * 10;   // a bit past the center
                }
                else
                {
                    var m = _cockpit.WorldMatrix;
                    int k = (_scanIdx % (ScanPattern.Length / 2)) * 2;
                    double yaw = MathHelper.ToRadians(ScanPattern[k]), pitch = MathHelper.ToRadians(ScanPattern[k + 1]);
                    Vector3D dir = Vector3D.Normalize(m.Forward + m.Right * Math.Tan(yaw) + m.Up * Math.Tan(pitch));
                    aim = camPos + dir * LockScanRange;
                }
                if (!cam.CanScan(aim)) continue;
                var hit = cam.Raycast(aim);
                if (_tgt == null) _scanIdx++;
                if (hit.IsEmpty() || hit.Type == MyDetectedEntityType.Planet || hit.Type == MyDetectedEntityType.Asteroid) return;
                if (IsOwnGrid(hit.EntityId)) return;
                if (_tgt == null || hit.EntityId == _tgt.Id) SetTarget(hit, "CAM");
                return;
            }
        }

        bool IsOwnGrid(long id)
        {
            for (int i = 0; i < _grids.Count; i++) if (_grids[i].EntityId == id) return true;
            return false;
        }

        void SetTarget(MyDetectedEntityInfo info, string src)
        {
            if (_tgt == null || _tgt.Id != info.EntityId) _tgt = new Target { Id = info.EntityId };
            _tgt.Name = string.IsNullOrEmpty(info.Name) ? info.Type.ToString() : info.Name;
            _tgt.Type = info.Type;
            _tgt.Rel = info.Relationship;
            _tgt.Pos = info.Position;
            _tgt.Vel = info.Velocity;
            _tgt.Size = info.BoundingBox.Size.Max();
            _tgt.Seen = _now;
            _tgt.Src = src;
        }

        void DrawTarget(Display d)
        {
            var f = d.Surface.DrawFrame();
            if (d.Toggle) f.Add(new MySprite());
            d.Toggle = !d.Toggle;

            RectangleF v = d.View;
            float rowH = v.Height / 5;
            Func<int, RectangleF> row = i => new RectangleF(v.X, v.Y + rowH * i, v.Width, rowH);

            if (_tgt == null || _cockpit == null)
            {
                bool cam = false;
                for (int i = 0; i < _cameras.Count; i++) if (!_cameras[i].Closed && _cameras[i].IsWorking) cam = true;
                DrawHeader(f, d, row(0), "CEL ZALOCKOWANY", CCyan, "");
                Row(f, d, row(2), "AH_BoreSight", "X", CCyan, -1, CCyan, "szukam...");
                Row(f, d, row(3), "Circle", "C", cam ? CGreen : CRed, -1, CGray, cam ? "kamera + wiezyczki" : "brak kamery");
                f.Dispose();
                return;
            }

            var t = _tgt;
            Vector3D myPos = _cockpit.GetPosition();
            Vector3D myVel = _cockpit.GetShipVelocities().LinearVelocity;
            double age = _now - t.Seen;
            Vector3D pos = t.Pos + t.Vel * age;   // dead-reckoned
            Vector3D rel = pos - myPos;
            double dist = rel.Length();
            Vector3D dir = dist > 0.1 ? rel / dist : _cockpit.WorldMatrix.Forward;
            double closing = -Vector3D.Dot(t.Vel - myVel, dir);
            bool stale = age > TargetStaleSec;

            Color relC = t.Rel == MyRelationsBetweenPlayerAndBlock.Enemies ? CRed
                : (t.Rel == MyRelationsBetweenPlayerAndBlock.Owner || t.Rel == MyRelationsBetweenPlayerAndBlock.FactionShare || t.Rel == MyRelationsBetweenPlayerAndBlock.Friends) ? CGreen
                : CYellow;
            Color txt = stale ? CGray : CWhite;

            DrawHeader(f, d, row(0), Cut(t.Name, 16), relC, t.Src + (stale ? " " + age.ToString("0") + "s" : ""));
            Row(f, d, row(1), "AH_BoreSight", "X", relC, -1, stale ? CGray : relC,
                Dist(dist) + "  " + closing.ToString("+0;-0") + " m/s");

            // Direction: arrow on the cockpit's screen plane, angle off the nose.
            var m = _cockpit.WorldMatrix;
            double x = Vector3D.Dot(dir, m.Right), y = Vector3D.Dot(dir, m.Up), z = Vector3D.Dot(dir, m.Forward);
            double off = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(z, -1, 1)));
            float rot = (float)Math.Atan2(x, y);
            if (off < 3) Row(f, d, row(2), "Circle", "o", CGreen, -1, CGreen, "na wprost");
            else Row(f, d, row(2), "Arrow", "^", off > 90 ? CRed : CWhite, -1, txt, off.ToString("0") + " st", rot);

            string tti = closing > 1 ? "  T " + (dist / closing).ToString("0") + "s" : "";
            Row(f, d, row(3), "AH_VelocityVector", ">", txt, -1, txt, "V " + t.Vel.Length().ToString("0") + tti);
            Row(f, d, row(4), "SquareHollow", "#", txt, -1, txt, TypeShort(t.Type) + "  " + t.Size.ToString("0") + "m");
            f.Dispose();
        }

        void DrawHeader(MySpriteDrawFrame f, Display d, RectangleF r, string text, Color bg, string tag)
        {
            f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", r.Center, r.Size * 0.96f, bg));
            float pad = r.Height * 0.15f;
            float sc = FitText(d, text, r.Width * 0.72f, r.Height * 0.75f);
            Text(f, text, new Vector2(r.X + pad, r.Center.Y - sc * d.LineH / 2), sc, CBg, TextAlignment.LEFT);
            if (tag.Length == 0) return;
            float ts = FitText(d, tag, r.Width * 0.24f, r.Height * 0.6f);
            Text(f, tag, new Vector2(r.Right - pad, r.Center.Y - ts * d.LineH / 2), ts, CBg, TextAlignment.RIGHT);
        }

        static string TypeShort(MyDetectedEntityType t)
        {
            switch (t)
            {
                case MyDetectedEntityType.SmallGrid: return "maly grid";
                case MyDetectedEntityType.LargeGrid: return "duzy grid";
                case MyDetectedEntityType.CharacterHuman:
                case MyDetectedEntityType.CharacterOther: return "postac";
                case MyDetectedEntityType.Missile: return "rakieta";
                case MyDetectedEntityType.Meteor: return "meteor";
                default: return t.ToString();
            }
        }

        int RowsOf(W w)
        {
            if (w == W.Ammo) return Math.Max(1, _ammoTypes.Count);
            if (w == W.Enemies) return EnemyRows;
            if (w == W.Lamps) return 2;
            return 1;
        }

        // Built-in game app (e.g. horizon); also wipes stale text another
        // script may have left on this screen.
        void ApplyApp(Display d)
        {
            var s = d.Surface;
            if (s.ContentType == ContentType.SCRIPT && s.Script == d.App) return;
            s.WriteText("");
            s.ContentType = ContentType.SCRIPT;
            s.Script = d.App;
        }

        void Render(Display d)
        {
            var s = d.Surface;
            _renderCount++;

            if (TargetScreenOnLock && _lockOn && d.Index == TargetScreen)
            {
                if (s.ContentType != ContentType.SCRIPT || s.Script != "") SetupSurface(d);
                d.ShowedTarget = true;
                DrawTarget(d);
                return;
            }
            if (d.App != null) { d.ShowedTarget = false; ApplyApp(d); return; }
            if (d.Widgets.Count == 0)
            {
                // "off" screen that showed a target: blank it again.
                if (d.ShowedTarget) { d.ShowedTarget = false; s.ContentType = ContentType.TEXT_AND_IMAGE; s.WriteText(""); }
                return;
            }
            d.ShowedTarget = false;
            if (s.ContentType != ContentType.SCRIPT || s.Script != "") SetupSurface(d);

            int rows = 0;
            for (int i = 0; i < d.Widgets.Count; i++) rows += RowsOf(d.Widgets[i]);
            if (rows == 0) return;

            var frame = s.DrawFrame();
            // Alternating dummy sprite forces the screen to redraw (cache quirk).
            if (d.Toggle) frame.Add(new MySprite());
            d.Toggle = !d.Toggle;

            RectangleF v = d.View;
            float rowH = v.Height / rows;
            float y = v.Y;
            for (int i = 0; i < d.Widgets.Count; i++)
            {
                var w = d.Widgets[i];
                int n = RowsOf(w);
                for (int r = 0; r < n; r++)
                {
                    DrawWidget(frame, d, w, r, new RectangleF(v.X, y, v.Width, rowH));
                    y += rowH;
                }
            }
            frame.Dispose();
        }

        void DrawWidget(MySpriteDrawFrame f, Display d, W w, int sub, RectangleF r)
        {
            switch (w)
            {
                case W.Alert: DrawAlert(f, d, r); break;
                case W.Lamps: DrawLamps(f, d, r, sub); break;

                case W.Reactor:
                {
                    Color rc = ReactorColor();
                    double ratio = _uMax > 0 ? _uranium / _uMax : 0;
                    Color bc = _uranium < UraniumWarnKg ? CRed : TrendColor(_uRate, UTrendPerSec, CYellow);
                    string txt = _uranium < 10 ? _uranium.ToString("0.00") + "kg" : Mass(_uranium);
                    Row(f, d, r, "MyObjectBuilder_Ingot/Uranium", "U", rc == CBarBg ? CGray : rc, _reactors.Count > 0 ? ratio : -1, bc, txt);
                    break;
                }
                case W.Ice:
                {
                    Color gc = GeneratorColor();
                    double ratio = _iceMax > 0 ? _ice / _iceMax : 0;
                    Row(f, d, r, "MyObjectBuilder_Ore/Ice", "I", gc, ratio, _ice < 1 ? CRed : CWhite, Mass(_ice));
                    break;
                }

                case W.Pwr:
                {
                    double pct = _batMax > 0 ? _batStored / _batMax : 0;
                    Color ec = EngineColor();
                    Color bc = pct < _batWarnPct / 100 ? CRed : TrendColor(_batNet, BatTrendMW, CSteelBlue);
                    if (ShowFuelReserve && _h2MJPerLiter > 0 && _batMax > 0)
                    {
                        // What H2 in tanks and ice in cargo can still put into the battery.
                        double mwhPerL = _h2MJPerLiter / 3600 * BatteryChargeEfficiency;
                        double h2MWh = _h2Liters * mwhPerL;
                        bool genOn = false, genOk = false;
                        for (int i = 0; i < _generators.Count; i++)
                        {
                            var g = _generators[i];
                            if (g.Closed || !g.IsFunctional) continue;
                            genOk = true;
                            if (g.IsWorking) genOn = true;
                        }
                        double iceMWh = genOk ? _ice * IceToH2LitersPerKg * mwhPerL : 0;
                        double l2 = (_batStored + h2MWh) / _batMax;
                        double l3 = (_batStored + h2MWh + iceMWh) / _batMax;
                        Row(f, d, r, "IconEnergy", "E", ec == CBarBg ? CGray : ec, pct, bc, Pct(pct), 0f,
                            l2, CH2Layer, l3, genOn ? CIceLayer : CIceOff);
                    }
                    else Row(f, d, r, "IconEnergy", "E", ec == CBarBg ? CGray : ec, pct, bc, Pct(pct));
                    break;
                }
                case W.H2:
                {
                    double h = Math.Max(0, _h2Fill);
                    Color hc = h < 0.1 ? CRed : TrendColor(_h2Rate, H2TrendPerSec, CCyan);
                    Row(f, d, r, "IconHydrogen", "H", CCyan, _h2Fill < 0 ? -1 : h, hc, _h2Fill < 0 ? "-" : Pct(h));
                    break;
                }
                case W.Load:
                {
                    double load = _capacity > 0 ? _load / _capacity : 1;
                    Color c = load > 0.95 ? CRed : (load > 0.75 ? CYellow : CGreen);
                    Row(f, d, r, "IconEnergy", "L", CYellow, load, c, Pct(load));
                    break;
                }
                case W.Alt:
                {
                    bool ground = _alerts[AGround].Active;
                    Color c = ground ? CRed : (_vDown > 5 ? CYellow : CWhite);
                    string txt = (_hasElevation ? Dist(_elevation) : "--") + " " + (-_vDown).ToString("+0;-0");
                    float rot = _vDown > 0.5 ? MathHelper.Pi : 0f;
                    Row(f, d, r, "Arrow", "^", c, -1, c, txt, rot);
                    break;
                }
                case W.Spd:
                    Row(f, d, r, "AH_VelocityVector", ">", CWhite, -1, CWhite, _speed.ToString("0") + " m/s");
                    break;

                case W.Lift:
                {
                    double maxMass = _hasGravity ? _liftLevelN / _g : 0;
                    double ratio = maxMass > 0 ? _mass / maxMass : 1;
                    Color c = _eco ? CSteelBlue : (ratio > 0.95 ? CRed : (ratio > 0.8 ? CYellow : CGreen));
                    Row(f, d, r, "Triangle", "M", c, _hasGravity ? ratio : -1, c, (_mass / 1000).ToString("0.0") + "t");
                    break;
                }
                case W.Thr:
                {
                    int all = _thrusters.Count;
                    double ratio = all > 0 ? (double)_thrOk / all : 0;
                    Color c = _eco ? CSteelBlue : (ratio < 0.999 ? (ratio < 0.8 ? CRed : CYellow) : CGreen);
                    Row(f, d, r, "Circle", "T", c, ratio, c, _thrOk + "/" + all);
                    break;
                }
                case W.Hull:
                {
                    double h = _hullPct / 100;
                    Color c = h < 0.7 ? CRed : (h < 0.95 ? CYellow : CGreen);
                    Row(f, d, r, "Construction", "#", c, h, c, Pct(h) + (_brokenCount > 0 ? "!" : ""));
                    break;
                }
                case W.Ammo:
                {
                    if (_ammoTypes.Count == 0) { Row(f, d, r, "Cross", "A", CGray, -1, CGray, "-"); break; }
                    string t = _ammoTypes[sub];
                    int n, max;
                    _ammo.TryGetValue(t, out n);
                    _ammoMax.TryGetValue(t, out max);
                    Color c = n < _ammoWarn ? CRed : CWhite;
                    Row(f, d, r, "MyObjectBuilder_AmmoMagazine/" + t, t.Substring(0, 1), CWhite,
                        max > 0 ? (double)n / max : 0, n < _ammoWarn ? CRed : CYellow, n.ToString());
                    break;
                }
                case W.Enemy:
                {
                    int hostile = 0;
                    for (int i = 0; i < _nearest.Count; i++) if (_nearest[i].Hostile) hostile++;
                    Enemy near = _nearest.Count > 0 ? _nearest[0] : null;
                    Color c = hostile > 0 ? CRed : (near != null ? CYellow : CGray);
                    string txt = near == null ? "0" : hostile + " " + (near.HasPos ? Dist(near.Dist) : "?");
                    Row(f, d, r, "AH_BoreSight", "X", c, -1, c, txt);
                    break;
                }
                case W.Enemies:
                {
                    if (sub >= _nearest.Count) break;
                    var e = _nearest[sub];
                    Color c = e.Hostile ? CRed : CYellow;
                    string txt = (e.HasPos ? Dist(e.Dist) + " " + e.Closing.ToString("+0;-0") : "?");
                    Row(f, d, r, "AH_BoreSight", "X", c, -1, c, Cut(e.Name, 8) + " " + txt);
                    break;
                }
            }
        }

        static Color TrendColor(double rate, double threshold, Color steady)
        {
            if (rate > threshold) return CGreen;
            if (rate < -threshold) return COrange;
            return steady;
        }

        // Reactor: green making power, cyan on but idle, yellow on without
        // uranium, red broken, dark off / none.
        Color ReactorColor()
        {
            if (_reactors.Count == 0) return CBarBg;
            bool producing = false, idle = false, noFuel = false, broken = false;
            for (int i = 0; i < _reactors.Count; i++)
            {
                var r = _reactors[i];
                if (r.Closed || !r.IsFunctional) { broken = true; continue; }
                if (!r.Enabled) continue;
                if (!r.IsWorking || r.MaxOutput <= 0.0001) { noFuel = true; continue; }
                if (r.CurrentOutput > 0.0001) producing = true; else idle = true;
            }
            if (broken) return CRed;
            if (producing) return CGreen;
            if (noFuel) return CYellow;
            return idle ? CCyan : CBarBg;
        }

        // =====================================================================
        // ECO: power save while landed with no pilot
        // =====================================================================

        // Hysteresis on H2 fill; the cockpit O2 and a fight force it on.
        void GenTick()
        {
            if (!GenControl || !_genAllowed || _generators.Count == 0 || _h2Fill < 0) return;
            if (!_genKnown)
            {
                _genKnown = true; _genOn = false;
                for (int i = 0; i < _generators.Count; i++) if (_generators[i].Enabled) _genOn = true;
            }
            var pit = _cockpit as IMyCockpit;
            bool needO2 = pit != null && pit.OxygenCapacity > 0 && pit.OxygenFilledRatio < GenO2On;
            bool fight = _missile || _alerts[AHit].Active || _alerts[AThreat].Active;
            bool want = _genOn;
            if (_h2Fill >= GenH2Off) want = false;
            else if (_h2Fill < GenH2On) want = true;
            if (needO2 || (fight && _h2Fill < GenH2Off)) want = true;
            if (want != _genOn) { _genOn = want; GenSet(want); }
            else GenSet(want);   // also catches a generator turned on by hand
        }

        void GenSet(bool on)
        {
            for (int i = 0; i < _generators.Count; i++)
            {
                var g = _generators[i];
                if (!g.Closed && g.Enabled != on) g.Enabled = on;
            }
        }

        void EcoTick()
        {
            if (_cockpit == null) return;
            bool hostile = false;
            foreach (var kv in _enemies) if (kv.Value.Hostile) { hostile = true; break; }
            bool fight = hostile || _missile || _alerts[AHit].Active || _alerts[AThreat].Active;
            bool canSleep = EcoMode && _ecoAllowed && _parked && !_cockpit.IsUnderControl && !fight;

            if (!canSleep)
            {
                _ecoCandidate = -1;
                if (_eco) EcoExit();
                return;
            }
            if (_ecoCandidate < 0) _ecoCandidate = _now;
            if (!_eco && _now - _ecoCandidate >= EcoDelaySec) EcoEnter();
            if (_eco && _now >= _ecoNextCharge) { _ecoNextCharge = _now + 1; EcoCharge(); }
        }

        void EcoEnter()
        {
            _eco = true;
            _ecoCharging = false;
            _ecoOff.Clear(); _ecoSources.Clear();
            for (int i = 0; i < _thrusters.Count; i++) EcoSwitchOff(_thrusters[i]);
            for (int i = 0; i < _gyros.Count; i++) EcoSwitchOff(_gyros[i]);
            for (int i = 0; i < _projectors.Count; i++) EcoSwitchOff(_projectors[i]);
            if (EcoLightsOff) for (int i = 0; i < _lights.Count; i++) EcoSwitchOff(_lights[i]);
            if (EcoTurretsOff) for (int i = 0; i < _turrets.Count; i++) EcoSwitchOff(_turrets[i]);
            // Power sources that were on: ECO decides when they run.
            for (int i = 0; i < _h2Engines.Count; i++)
                if (!_h2Engines[i].Closed && _h2Engines[i].Enabled) _ecoSources.Add(_h2Engines[i]);
            for (int i = 0; i < _reactors.Count; i++)
                if (!_reactors[i].Closed && _reactors[i].Enabled) _ecoSources.Add(_reactors[i]);
            EcoCharge();
            _status = "ECO: oszczedzanie energii";
        }

        void EcoSwitchOff(IMyFunctionalBlock b)
        {
            if (b == null || b.Closed || !b.Enabled) return;
            b.Enabled = false;
            _ecoOff.Add(b);
        }

        void EcoExit()
        {
            for (int i = 0; i < _ecoOff.Count; i++) if (!_ecoOff[i].Closed) _ecoOff[i].Enabled = true;
            for (int i = 0; i < _ecoSources.Count; i++) if (!_ecoSources[i].Closed) _ecoSources[i].Enabled = true;
            _ecoOff.Clear(); _ecoSources.Clear();
            _eco = false;
            _ecoCharging = false;
            _status = "ECO: koniec, wszystko wlaczone";
        }

        // Run the H2 engine / reactor only to top the battery up, and only
        // while there is fuel to spare. Batteries stay in Auto: they charge
        // from any surplus by themselves.
        void EcoCharge()
        {
            if (_batMax <= 0 || _ecoSources.Count == 0) return;
            double pct = _batStored / _batMax;
            bool h2Ok = _h2Engines.Count == 0 || _h2Fill >= EcoMinH2;
            bool uOk = _reactors.Count == 0 || _uranium >= EcoMinUraniumKg;
            bool fuel = h2Ok && uOk;
            if (_ecoCharging) { if (pct >= EcoBatFull || !fuel) _ecoCharging = false; }
            else if (fuel && pct < EcoBatResume) _ecoCharging = true;
            for (int i = 0; i < _ecoSources.Count; i++)
                if (!_ecoSources[i].Closed && _ecoSources[i].Enabled != _ecoCharging) _ecoSources[i].Enabled = _ecoCharging;
        }

        void EcoRestoreFromStorage()
        {
            var parts = _ecoPending.Split('|');
            _ecoPending = null;
            if (parts.Length < 3) return;
            _ecoOff.Clear(); _ecoSources.Clear();
            EcoParseIds(parts[1], _ecoOff);
            EcoParseIds(parts[2], _ecoSources);
            _eco = true;   // EcoTick restores them as soon as the ship is in use
        }

        void EcoParseIds(string csv, List<IMyFunctionalBlock> into)
        {
            var ids = csv.Split(',');
            for (int i = 0; i < ids.Length; i++)
            {
                long id;
                if (!long.TryParse(ids[i], out id)) continue;
                var b = GridTerminalSystem.GetBlockWithId(id) as IMyFunctionalBlock;
                if (b != null) into.Add(b);
            }
        }

        // Game-file values the PB API does not expose.
        // H2 engine: MaxPowerOutput / (FuelCapacity * FuelProductionToCapacityMultiplier).
        static double EngineMJPerLiter(string subtype, out double ratedMW)
        {
            if (subtype.Contains("Prototech")) { ratedMW = 400; return 400.0 / (150000 * 0.4); }
            if (subtype.StartsWith("Large")) { ratedMW = 5; return 5.0 / 1000; }
            ratedMW = 0.5; return 0.5 / 50;
        }

        static double SolarRatedMW(string subtype)
        {
            bool large = subtype.StartsWith("Large");
            bool half = subtype.Contains("Corner");   // corner / slope panels give half
            return (large ? 0.16 : 0.04) * (half ? 0.5 : 1);
        }

        // S lamp: green strong sun, yellow weak sun, red one broken, dark night.
        Color SolarColor()
        {
            if (_solarBroken > 0) return CRed;
            if (_solarRated <= 0) return CBarBg;
            double k = _solarNow / _solarRated;
            if (k >= 0.5) return CGreen;
            return k > 0.05 ? CYellow : CBarBg;
        }

        Color GeneratorColor()
        {
            if (_generators.Count == 0) return CGray;
            bool producing = false, on = false, broken = false;
            for (int i = 0; i < _generators.Count; i++)
            {
                var g = _generators[i];
                if (g.Closed || !g.IsFunctional) { broken = true; continue; }
                if (g.IsWorking) on = true;
                if (g.IsWorking && g.IsProducing) producing = true;
            }
            if (producing) return CGreen;
            if (broken) return CRed;
            if (!on && GenControl && _genAllowed && !_genOn) return CSteelBlue;   // parked by script: tanks full
            return on ? CCyan : CGray;
        }

        // Status lamps: colored square, black letter when lit, gray when dark.
        // H2 engine: green making power, cyan on but idle, yellow no fuel,
        // red broken, dark off / none.
        Color EngineColor()
        {
            if (_h2Engines.Count == 0) return CBarBg;
            bool producing = false, idle = false, noFuel = false, broken = false;
            for (int i = 0; i < _h2Engines.Count; i++)
            {
                var e = _h2Engines[i];
                if (e.Closed || !e.IsFunctional) { broken = true; continue; }
                if (!e.Enabled) continue;
                if (e.MaxOutput <= 0.0001 || _h2Fill == 0) { noFuel = true; continue; }
                if (e.CurrentOutput > 0.0001) producing = true; else idle = true;
            }
            if (broken) return CRed;
            if (producing) return CGreen;
            if (noFuel) return CYellow;
            return idle ? CCyan : CBarBg;
        }

        void DrawLamps(MySpriteDrawFrame f, Display d, RectangleF r, int row)
        {
            Color dark = CBarBg;
            // D - dampeners
            Color cD = _cockpit == null ? dark : (_cockpit.DampenersOverride ? CGreen : CYellow);
            // P - landing gear
            Color cP = dark;
            for (int i = 0; i < _gears.Count; i++)
            {
                var g = _gears[i];
                if (g.Closed) continue;
                if (g.LockMode == LandingGearMode.Locked) { cP = CGreen; break; }
                if (g.LockMode == LandingGearMode.ReadyToLock) cP = CYellow;
            }
            // C - connector
            Color cC = dark;
            for (int i = 0; i < _connectors.Count; i++)
            {
                var c = _connectors[i];
                if (c.Closed) continue;
                if (c.Status == MyShipConnectorStatus.Connected) { cC = CGreen; break; }
                if (c.Status == MyShipConnectorStatus.Connectable) cC = CYellow;
            }
            // A - autopilot / AI combat
            Color cA = dark;
            for (int i = 0; i < _autopilots.Count; i++)
                if (!_autopilots[i].Closed && _autopilots[i].IsAutoPilotEnabled) cA = CGreen;
            for (int i = 0; i < _aiDefensive.Count; i++)
            {
                var ai = _aiDefensive[i];
                if (ai.Closed || !ai.IsFunctional) continue;
                if (ai.IsFleeing) { cA = CRed; break; }
                var se = ai.SearchEnemyComponent;
                if (se != null && se.FoundEnemyId.HasValue) cA = CYellow;
            }
            // T - turrets: red engaging, green ready, yellow some broken
            Color cT = dark;
            int working = 0, broken = 0; bool engaging = false;
            for (int i = 0; i < _turrets.Count; i++)
            {
                var t = _turrets[i];
                if (t.Closed || !t.IsFunctional) { broken++; continue; }
                if (!t.IsWorking) continue;
                working++;
                if (t.HasTarget) engaging = true;
            }
            for (int i = 0; i < _turretControls.Count; i++)
            {
                var t = _turretControls[i];
                if (t.Closed || !t.IsFunctional) { broken++; continue; }
                if (!t.IsWorking) continue;
                working++;
                if (t.HasTarget) engaging = true;
            }
            if (engaging) cT = CRed; else if (broken > 0) cT = CYellow; else if (working > 0) cT = CGreen;
            // Z - ECO: blue sleeping, cyan counting down to sleep
            Color cZ = _eco ? CSteelBlue : (_ecoCandidate >= 0 ? CCyan : dark);
            // alert groups
            Color cL = (_alerts[AGround].Active || _alerts[AOverweight].Active) ? CRed : dark;
            Color cE = (_alerts[AOverload].Active || _alerts[APowerLow].Active) ? CRed : (_alerts[ARecharge].Active ? CYellow : dark);
            Color cW = (_alerts[AHit].Active || _alerts[AThreat].Active || _alerts[AMissile].Active) ? CRed
                     : ((_alerts[AEnemy].Active || _alerts[AAmmo].Active || _alerts[ABroken].Active) ? CYellow : dark);

            var labels = new List<string>(); var icons = new List<string>(); var colors = new List<Color>();
            if (row == 0)
            {
                labels.AddRange(new[] { "D", "P", "C", "AI", "T", "Z" });
                icons.AddRange(new string[] { null, null, null, null, null, null });
                colors.AddRange(new[] { cD, cP, cC, cA, cT, cZ });
            }
            else
            {
                // Only the power sources this ship has, then the alert groups.
                if (_h2Engines.Count > 0) { labels.Add("H"); icons.Add(null); colors.Add(EngineColor()); }
                if (_generators.Count > 0)
                {
                    Color cG = GeneratorColor();
                    labels.Add("G"); icons.Add(null); colors.Add(cG == CGray ? dark : cG);
                }
                if (_reactors.Count > 0) { labels.Add("R"); icons.Add(null); colors.Add(ReactorColor()); }
                if (_solars.Count > 0) { labels.Add("S"); icons.Add(null); colors.Add(SolarColor()); }
                labels.AddRange(new[] { "L", "E", "W" });
                icons.AddRange(new[] { "Arrow", "IconEnergy", "AH_BoreSight" });
                colors.AddRange(new[] { cL, cE, cW });
            }
            float gap = r.Height * 0.08f;
            float w = (r.Width - gap * (labels.Count + 1)) / labels.Count;
            float h = r.Height * 0.84f;
            float x = r.X + gap;
            for (int i = 0; i < labels.Count; i++)
            {
                var center = new Vector2(x + w / 2, r.Center.Y);
                bool lit = colors[i] != dark;
                f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", center, new Vector2(w, h), colors[i]));
                Color fg = lit ? CBg : CGray;
                if (icons[i] != null && _spriteNames.Contains(icons[i]))
                {
                    float sz = Math.Min(w, h) * 0.8f;
                    f.Add(new MySprite(SpriteType.TEXTURE, icons[i], center, new Vector2(sz, sz), fg));
                }
                else
                {
                    float sc = FitText(d, labels[i], w * 0.85f, h * 0.8f);
                    Text(f, labels[i], new Vector2(center.X, center.Y - sc * d.LineH / 2), sc, fg, TextAlignment.CENTER);
                }
                x += w + gap;
            }
        }

        void DrawAlert(MySpriteDrawFrame f, Display d, RectangleF r)
        {
            int top = TopAlert(true);
            Vector2 c = r.Center;
            if (top < 0 && _eco)
            {
                f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", c, r.Size * 0.96f, CSteelBlue));
                string et = "ECO " + (_ecoCharging ? "laduje" : "sen");
                float es = FitText(d, et, r.Width * 0.9f, r.Height * 0.7f);
                Text(f, et, new Vector2(c.X, c.Y - es * d.LineH / 2), es, CBg, TextAlignment.CENTER);
                return;
            }
            if (top < 0)
            {
                float dot = r.Height * 0.35f;
                if (r.Width > r.Height * 3)
                {
                    f.Add(new MySprite(SpriteType.TEXTURE, "Circle", new Vector2(c.X - r.Height * 0.6f, c.Y), new Vector2(dot, dot), CGreen));
                    float sc = FitText(d, "OK", r.Width * 0.3f, r.Height * 0.6f);
                    Text(f, "OK", new Vector2(c.X + r.Height * 0.1f, c.Y - sc * d.LineH / 2), sc, CGreen, TextAlignment.LEFT);
                }
                else f.Add(new MySprite(SpriteType.TEXTURE, "Circle", c, new Vector2(dot, dot), CGreen));
                return;
            }
            bool on = (_renderCount / 2) % 2 == 0;
            var a = _alerts[top];
            string txt = a.Text;
            if (top == ALock)
            {
                f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", c, r.Size * 0.96f, CCyan));
                if (_tgt != null && _cockpit != null) txt = "CEL " + Dist(Vector3D.Distance(_tgt.Pos, _cockpit.GetPosition()));
            }
            else f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", c, r.Size * 0.96f, on ? CRed : CYellow));
            float scale = FitText(d, txt, r.Width * 0.92f, r.Height * 0.7f);
            if (scale * d.LineH < r.Height * 0.4f) { txt = a.Short; scale = FitText(d, txt, r.Width * 0.92f, r.Height * 0.7f); }
            Text(f, txt, new Vector2(c.X, c.Y - scale * d.LineH / 2), scale, CBg, TextAlignment.CENTER);
        }

        // One row: icon at left, optional bar, number right-aligned.
        void Row(MySpriteDrawFrame f, Display d, RectangleF r, string icon, string fallback, Color iconColor,
                 double ratio, Color barColor, string text, float iconRot = 0f,
                 double layer2 = -1, Color? layer2Color = null, double layer3 = -1, Color? layer3Color = null)
        {
            float pad = r.Height * 0.1f;
            float iconSize = Math.Min(r.Height * 0.8f, r.Width * 0.18f);
            var iconPos = new Vector2(r.X + pad + iconSize / 2, r.Center.Y);
            Icon(f, d, icon, fallback, iconPos, iconSize, iconColor, iconRot);

            float left = r.X + pad * 2 + iconSize;
            float right = r.Right - pad;
            float textMaxW = ratio >= 0 ? (right - left) * 0.45f : right - left;
            float scale = FitText(d, text, textMaxW, r.Height * 0.75f);
            Text(f, text, new Vector2(right, r.Center.Y - scale * d.LineH / 2), scale, barColor, TextAlignment.RIGHT);

            if (ratio < 0) return;
            _sb.Clear(); _sb.Append(text);
            float textW = d.Surface.MeasureStringInPixels(_sb, "White", scale).X;
            float barRight = right - textW - pad;
            float barW = barRight - left;
            if (barW < 4) return;
            float barH = r.Height * 0.45f;
            var bg = new Vector2(left + barW / 2, r.Center.Y);
            f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", bg, new Vector2(barW, barH), CBarBg));
            // Reserve layers behind the main fill, widest first.
            if (layer3 > 0 && layer3Color.HasValue) BarLayer(f, left, barW, barH, r.Center.Y, layer3, layer3Color.Value);
            if (layer2 > 0 && layer2Color.HasValue) BarLayer(f, left, barW, barH, r.Center.Y, layer2, layer2Color.Value);
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * barW;
            if (fill > 0.5f)
                f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(left + fill / 2, r.Center.Y), new Vector2(fill, barH), barColor));
        }

        static void BarLayer(MySpriteDrawFrame f, float left, float barW, float barH, float y, double ratio, Color c)
        {
            float w = (float)MathHelper.Clamp(ratio, 0, 1) * barW;
            if (w > 0.5f) f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(left + w / 2, y), new Vector2(w, barH), c));
        }

        void Icon(MySpriteDrawFrame f, Display d, string name, string fallback, Vector2 pos, float size, Color color, float rot)
        {
            if (_spriteNames.Contains(name))
            {
                f.Add(new MySprite(SpriteType.TEXTURE, name, pos, new Vector2(size, size), color, null, TextAlignment.CENTER, rot));
                return;
            }
            float scale = FitText(d, fallback, size, size);
            Text(f, fallback, new Vector2(pos.X, pos.Y - scale * d.LineH / 2), scale, color, TextAlignment.CENTER);
        }

        float FitText(Display d, string text, float maxW, float maxH)
        {
            _sb.Clear(); _sb.Append(text);
            Vector2 one = d.Surface.MeasureStringInPixels(_sb, "White", 1f);
            if (one.X <= 0 || one.Y <= 0) return 0.5f;
            return Math.Min(maxW / one.X, maxH / one.Y);
        }

        static void Text(MySpriteDrawFrame f, string text, Vector2 pos, float scale, Color color, TextAlignment align)
        {
            f.Add(new MySprite(SpriteType.TEXT, text, pos, null, color, "White", align, scale));
        }

        static string Mass(double kg) { return kg >= 1000 ? (kg / 1000).ToString("0.0") + "t" : kg.ToString("0") + "kg"; }
        static string Pct(double r) { return (MathHelper.Clamp(r, 0, 9.99) * 100).ToString("0") + "%"; }
        static string Dist(double m) { return m >= 1000 ? (m / 1000).ToString("0.0") + "k" : m.ToString("0") + "m"; }
        static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }

        //Copy to here
    }
}
