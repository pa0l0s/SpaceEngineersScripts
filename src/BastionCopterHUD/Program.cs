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
        ///   pwr     - battery charge (green)
        ///   h2      - hydrogen tanks (cyan)
        ///   ice     - ice in all inventories; icon color = O2/H2 generator:
        ///             green producing, cyan on but idle, gray off, red broken
        ///   lamps   - 2 rows of status lamps: D dampeners, P landing gear,
        ///             C connector, A autopilot/AI, T turrets; H2 engine (green
        ///             making power, cyan idle, yellow no fuel, red broken),
        ///             O2/H2 generator (green producing, cyan idle), then alert groups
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
        /// Arguments: "mute", "refresh", "reset" (hull baseline), "test" (sound).
        /// Server-friendly: Update10, flight check every tick, everything else one
        /// small task per run.
        /// </summary>

        // ------- CONFIG -------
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
        static readonly Color CWhite = new Color(220, 230, 235);
        static readonly Color CGray = new Color(110, 120, 125);
        static readonly Color CBarBg = new Color(35, 40, 45);
        static readonly Color CBg = new Color(0, 0, 0);
        // ----------------------

        enum W { Alert, Lamps, Ice, Pwr, H2, Load, Alt, Spd, Lift, Thr, Hull, Ammo, Enemy, Enemies }

        class Display
        {
            public IMyTextSurface Surface;
            public readonly List<W> Widgets = new List<W>();
            public RectangleF View;
            public float LineH;   // text height in px at scale 1
            public bool Toggle;
        }

        class Alert
        {
            public string Text, Short, Sound; public double Repeat;
            public bool Active, Muted;
            public Alert(string text, string shortText, string sound, double repeat)
            { Text = text; Short = shortText; Sound = sound; Repeat = repeat; }
        }

        const int AGround = 0, AHit = 1, AThreat = 2, AOverweight = 3, AOverload = 4,
                  APowerLow = 5, ARecharge = 6, AEnemy = 7, AAmmo = 8, ABroken = 9;
        readonly Alert[] _alerts =
        {
            new Alert("ZIEMIA - HAMUJ", "ZIEMIA", "Alert1", 1.5),
            new Alert("TRAFIENIE", "TRAF", "Alert2", 3),
            new Alert("ZAGROZENIE", "ZAGR", "EnemyDetected", 5),
            new Alert("MASA > UDZWIG", "MASA", "Alert3", 10),
            new Alert("PRZECIAZENIE", "PRZEC", "Alert3", 10),
            new Alert("MALO ENERGII", "ENERG", "Alert3", 30),
            new Alert("BAT RECHARGE", "RECH", "Alert3", 0),
            new Alert("WROG", "WROG", "EnemyDetected", 0),
            new Alert("MALO AMMO", "AMMO", "Alert2", 0),
            new Alert("USZKODZENIA", "USZK", "Alert2", 0),
        };

        class Enemy
        {
            public string Name; public bool Hostile, HasPos;
            public double Dist, Closing, LastSeen;
        }

        class HullEntry { public IMyCubeGrid Grid; public IMySlimBlock Slim; }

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
        int _batRecharge;
        bool _docked;

        // ---- ammo (per ammo subtype) ----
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
        }

        public void Save() { }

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
            }

            try
            {
                if (_refreshRequested || _cockpit == null || _cockpit.Closed) DoRefresh();
                FlightTick();
                if (_jobs.Count == 0) BuildRound();
                if (_jobs.Count > 0) _jobs.Dequeue().Run();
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

            _thrusters.Clear(); _reactors.Clear(); _batteries.Clear(); _otherProducers.Clear();
            _h2Tanks.Clear(); _h2Engines.Clear(); _generators.Clear(); _autopilots.Clear(); _guns.Clear(); _turrets.Clear(); _inventoryBlocks.Clear();
            _turretControls.Clear(); _sensors.Clear(); _aiDefensive.Clear(); _aiOffensive.Clear();
            _gears.Clear(); _connectors.Clear(); _displays.Clear(); _grids.Clear();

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
                    var d = new Display { Surface = s };
                    ParseWidgets(_screenConfig[i], d.Widgets);
                    string cfg = _screenConfig[i];
                    if (cfg.StartsWith("tss:", StringComparison.OrdinalIgnoreCase))
                    {
                        // Built-in game app (e.g. horizon); also wipes stale text
                        // another script may have left on this screen.
                        string app = cfg.Substring(4).Trim();
                        if (s.ContentType != ContentType.SCRIPT || s.Script != app)
                        {
                            s.WriteText("");
                            s.ContentType = ContentType.SCRIPT;
                            s.Script = app;
                        }
                        continue;
                    }
                    if (d.Widgets.Count == 0) continue;   // "off": leave it alone
                    SetupSurface(d);
                    _displays.Add(d);
                }
            }

            _status = _cockpit == null ? "Brak kokpitu!" : "OK";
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
            string[] keys = { "Alert1", "Alert2", "Alert3", "EnemyDetected" };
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
                if (t.Closed || !t.IsWorking) continue;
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
            _h2Fill = h2Cap > 0 ? h2Have / h2Cap : -1;

            for (int i = 0; i < _batteries.Count; i++)
            {
                var b = _batteries[i];
                if (b.Closed || !b.IsFunctional) continue;
                _batStored += b.CurrentStoredPower;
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
                if (_h2Fill > 0.001) fuelSource = true;
            }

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

        string TopAlertText()
        {
            int t = TopAlert(true);
            return t < 0 ? "-" : _alerts[t].Text;
        }

        void UpdateSound()
        {
            if (_sound == null || _sound.Closed) return;
            int top = TopAlert(false);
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
            _sound.SelectedSound = name;
            _sound.LoopPeriod = 2f;
            _sound.Play();
            _lastPlay = _now;
        }

        // =====================================================================
        // Sprite rendering: rows of [icon][bar][number]
        // =====================================================================

        int RowsOf(W w)
        {
            if (w == W.Ammo) return Math.Max(1, _ammoTypes.Count);
            if (w == W.Enemies) return EnemyRows;
            if (w == W.Lamps) return 2;
            return 1;
        }

        void Render(Display d)
        {
            var s = d.Surface;
            if (s.ContentType != ContentType.SCRIPT) SetupSurface(d);
            _renderCount++;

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
                    Row(f, d, r, "IconEnergy", "E", ec == CBarBg ? CGray : ec, pct, pct < _batWarnPct / 100 ? CRed : CGreen, Pct(pct));
                    break;
                }
                case W.H2:
                {
                    double h = Math.Max(0, _h2Fill);
                    Row(f, d, r, "IconHydrogen", "H", CCyan, _h2Fill < 0 ? -1 : h, h < 0.1 ? CRed : CCyan, _h2Fill < 0 ? "-" : Pct(h));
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
                    Color c = ratio > 0.95 ? CRed : (ratio > 0.8 ? CYellow : CGreen);
                    Row(f, d, r, "Triangle", "M", c, _hasGravity ? ratio : -1, c, (_mass / 1000).ToString("0.0") + "t");
                    break;
                }
                case W.Thr:
                {
                    int all = _thrusters.Count;
                    double ratio = all > 0 ? (double)_thrOk / all : 0;
                    Color c = ratio < 0.999 ? (ratio < 0.8 ? CRed : CYellow) : CGreen;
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
            if (engaging) cT = CRed; else if (broken > 0) cT = CYellow; else if (working > 0) cT = CGreen;
            // alert groups
            Color cL = (_alerts[AGround].Active || _alerts[AOverweight].Active) ? CRed : dark;
            Color cE = (_alerts[AOverload].Active || _alerts[APowerLow].Active) ? CRed : (_alerts[ARecharge].Active ? CYellow : dark);
            Color cW = (_alerts[AHit].Active || _alerts[AThreat].Active) ? CRed
                     : ((_alerts[AEnemy].Active || _alerts[AAmmo].Active || _alerts[ABroken].Active) ? CYellow : dark);

            Color cG = GeneratorColor();
            if (cG == CGray) cG = dark;
            Color cH = EngineColor();

            string[] labels, icons; Color[] colors;
            if (row == 0)
            {
                labels = new[] { "D", "P", "C", "A", "T" };
                icons = new string[] { null, null, null, null, null };
                colors = new[] { cD, cP, cC, cA, cT };
            }
            else
            {
                labels = new[] { "H", "G", "L", "E", "W" };
                icons = new[] { "IconHydrogen", "MyObjectBuilder_Ore/Ice", "Arrow", "IconEnergy", "AH_BoreSight" };
                colors = new[] { cH, cG, cL, cE, cW };
            }
            float gap = r.Height * 0.08f;
            float w = (r.Width - gap * (labels.Length + 1)) / labels.Length;
            float h = r.Height * 0.84f;
            float x = r.X + gap;
            for (int i = 0; i < labels.Length; i++)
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
            f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", c, r.Size * 0.96f, on ? CRed : CYellow));
            var a = _alerts[top];
            string txt = a.Text;
            float scale = FitText(d, txt, r.Width * 0.92f, r.Height * 0.7f);
            if (scale * d.LineH < r.Height * 0.4f) { txt = a.Short; scale = FitText(d, txt, r.Width * 0.92f, r.Height * 0.7f); }
            Text(f, txt, new Vector2(c.X, c.Y - scale * d.LineH / 2), scale, CBg, TextAlignment.CENTER);
        }

        // One row: icon at left, optional bar, number right-aligned.
        void Row(MySpriteDrawFrame f, Display d, RectangleF r, string icon, string fallback, Color iconColor,
                 double ratio, Color barColor, string text, float iconRot = 0f)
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
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * barW;
            if (fill > 0.5f)
                f.Add(new MySprite(SpriteType.TEXTURE, "SquareSimple", new Vector2(left + fill / 2, r.Center.Y), new Vector2(fill, barH), barColor));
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
