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
        /// CopterHUD - by Paolo
        ///
        /// Flight / power / combat status for a small atmospheric copter
        /// (MicroBarrleCopter), shown on the cockpit screens, with sound alerts.
        ///
        /// SCREENS (cockpit, configurable in PB CustomData):
        ///   flight - altitude, vertical speed, speed, mass, max liftable mass from
        ///            WORKING thrusters only, spare payload, thrusters ok/total, TWR
        ///   power  - reactor output + uranium + time left, battery %, in/out,
        ///            time to empty, total load vs capacity
        ///   combat - ammo per gun + cargo, hull integrity, damaged/destroyed
        ///            blocks, enemies (distance, closing speed), turret/AI state
        ///   cycle  - rotates through all three; off - leave the screen alone
        /// The top line of every screen shows the most important active alert.
        ///
        /// SOUND ALERTS (Sound Block, highest priority plays):
        ///   ZIEMIA     descending too fast for the room left to brake
        ///              (uses current lift of working thrusters vs gravity)
        ///   TRAFIENIE  hull integrity just dropped / a block was destroyed
        ///   ZAGROZENIE enemy inside ThreatRange and closing in. The PB API can
        ///              not see an enemy lock-on, so this is the closest proxy.
        ///   PRZECIAZONY mass > what working thrusters can hover with
        ///   ZASILANIE  power overload (load >= capacity) / low energy /
        ///              battery left in Recharge while undocked
        ///   WROG       new enemy seen by turret controllers / sensors / AI block
        ///   AMUNICJA   low ammo; USZKODZENIA a functional block is broken
        ///
        /// Arguments: "mute"    - silence the alerts active now (new ones still sound)
        ///            "refresh" - re-scan blocks + re-read CustomData
        ///            "reset"   - forget hull baseline (after repairs / rebuild)
        ///            "test"    - play the alert sound once
        ///
        /// Server-friendly: Update10, the flight check (cheap) runs every tick,
        /// everything else is ONE small task per run from a round-robin queue.
        /// </summary>

        // ------- CONFIG -------
        const int ScreenCols = 20;            // font auto-fit: this many chars...
        const int ScreenRows = 9;             // ...and lines per screen
        const float DefaultFontScale = 1.9f;  // auto-fit comes out ~2x small in game
        const int InventoriesPerTick = 8;
        const int CellsPerTick = 300;         // hull discovery: grid cells per run
        const int SlimsPerTick = 40;          // hull measure: blocks per run
        const int RefreshEveryRounds = 30;    // block re-scan (~1 min)
        const int RediscoverEveryRounds = 15; // pick up new / rebuilt armor
        const int CycleEveryRounds = 3;
        const double ReactionSec = 1.0;       // pilot reaction time for ZIEMIA
        const double BrakeSafety = 1.3;       // stopping distance multiplier
        const double MinDescentAlert = 2.0;   // m/s, below that never ZIEMIA
        const double ImpactWarnSec = 3.0;     // always warn when impact < this
        const double HitAlertSec = 5.0;       // TRAFIENIE stays this long
        const double NewEnemyAlertSec = 6.0;
        const double EnemyForgetSec = 15.0;
        const double ThreatClosing = 5.0;     // m/s toward us = threat
        const double UraniumWarnKg = 0.5;
        const char BarFill = '█';
        const char BarEmpty = '░';
        static readonly Color NormalColor = new Color(80, 230, 160);
        static readonly Color AlertColor = new Color(255, 70, 50);
        static readonly Color AlertColor2 = new Color(255, 200, 40);
        static readonly Color BgColor = new Color(0, 0, 0);
        // ----------------------

        enum Screen { Off, Flight, Power, Combat, Cycle }

        class Display { public IMyTextSurface Surface; public Screen Kind; }

        class Alert
        {
            public string Text; public string Sound; public double Repeat;
            public bool Active, Muted;
            public Alert(string text, string sound, double repeat) { Text = text; Sound = sound; Repeat = repeat; }
        }

        // Array order = priority (0 = most important).
        const int AGround = 0, AHit = 1, AThreat = 2, AOverweight = 3, AOverload = 4,
                  APowerLow = 5, ARecharge = 6, AEnemy = 7, AAmmo = 8, ABroken = 9;
        readonly Alert[] _alerts =
        {
            new Alert("!! ZIEMIA - HAMUJ !!", "Alert1", 1.5),
            new Alert("!! TRAFIENIE !!", "Alert2", 3),
            new Alert("!! ZAGROZENIE !!", "EnemyDetected", 5),
            new Alert("PRZECIAZONY - MASA", "Alert3", 10),
            new Alert("PRZECIAZENIE ZASIL.", "Alert3", 10),
            new Alert("MALO ENERGII", "Alert3", 30),
            new Alert("BAT: TRYB RECHARGE", "Alert3", 0),
            new Alert("WROG WYKRYTY", "EnemyDetected", 0),
            new Alert("MALO AMUNICJI", "Alert2", 0),
            new Alert("USZKODZENIA", "Alert2", 0),
        };

        class Enemy
        {
            public string Name; public bool Hostile; public bool HasPos;
            public double Dist, Closing, LastSeen;
        }

        class HullEntry { public IMyCubeGrid Grid; public IMySlimBlock Slim; }

        class Job
        {
            public readonly Action Run;
            public Job(Action run) { Run = run; }
        }

        // ---- scheduling ----
        readonly Queue<Job> _tasks = new Queue<Job>();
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
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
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

        // ---- flight (every tick) ----
        bool _hasGravity, _hasElevation, _parked;
        double _g, _elevation, _vDown, _speed, _mass, _liftLevelN, _liftAllN, _liftVertN, _timeToImpact;
        int _thrOk, _thrBroken, _thrOff;

        // ---- power ----
        double _reactorOut, _reactorMax, _uranium, _uraniumHours = -1;
        double _batStored, _batMax, _batIn, _batOut;
        double _load, _capacity;
        int _batRecharge;
        bool _docked;
        double _uWindowStart = -1, _uWindowAmount;

        // ---- ammo ----
        readonly List<string> _gunAmmo = new List<string>();
        int _ammoGuns, _ammoCargo;
        bool _gunEmpty;
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        int _scanAmmoCargo;

        // ---- hull ----
        readonly Dictionary<string, HullEntry> _hullIndex = new Dictionary<string, HullEntry>();
        readonly List<HullEntry> _hull = new List<HullEntry>();
        int _discGrid; Vector3I _discPos; bool _discActive = true, _discStarted;
        double _mCur, _mMax; int _mDamaged, _mDestroyed;
        readonly List<KeyValuePair<double, string>> _mWorst = new List<KeyValuePair<double, string>>();
        double _hullPct = 100; int _hullDamaged, _hullDestroyed;
        double _lastHullCur = -1; int _lastDestroyed = -1;
        double _lastHit = -1000;
        readonly List<string> _hullWorst = new List<string>();
        readonly List<string> _brokenNames = new List<string>();

        // ---- enemies ----
        readonly Dictionary<long, Enemy> _enemies = new Dictionary<long, Enemy>();
        readonly List<MyDetectedEntityInfo> _detected = new List<MyDetectedEntityInfo>();
        readonly List<long> _scratchIds = new List<long>();
        double _lastNewEnemy = -1000, _lastAnyEnemy = -1000;
        string _aiState = "-", _tcState = "-";

        // ---- sound ----
        int _playingAlert = -1;
        double _lastPlay;

        // ---- config ----
        readonly MyIni _ini = new MyIni();
        string _cockpitName = "", _soundName = "";
        float _fontScale = DefaultFontScale;
        double _threatRange = 800, _groundMargin = 5, _batWarnPct = 15;
        int _ammoWarn = 3;
        readonly string[] _screenConfig = { "flight", "power", "combat" };

        readonly StringBuilder _sb = new StringBuilder(512);
        readonly StringBuilder _measureSb = new StringBuilder("W");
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

                if (_tasks.Count == 0) BuildRound();
                if (_tasks.Count > 0) _tasks.Dequeue().Run();

                UpdateAlerts();
                UpdateSound();
            }
            catch (Exception ex)
            {
                _status = "ERR: " + ex.Message;
                _refreshRequested = true;
            }

            Echo("CopterHUD | round " + _round);
            Echo("Cockpit: " + (_cockpit != null ? _cockpit.CustomName : "BRAK"));
            Echo("Sound: " + (_sound != null ? _sound.CustomName : "BRAK"));
            Echo("Thr " + _thrusters.Count + " | Guns " + _guns.Count + " | TC " + _turretControls.Count + " | Hull " + _hull.Count);
            Echo("Alert: " + TopAlertText());
            Echo(_status);
            Echo($"Last run: {Runtime.LastRunTimeMs:0.000} ms | Instr: {Runtime.CurrentInstructionCount}/{Runtime.MaxInstructionCount}");
        }

        // =====================================================================
        // Round = list of small tasks, one per run.
        // =====================================================================

        void BuildRound()
        {
            _round++;
            if (_round % RefreshEveryRounds == 0) _refreshRequested = true;

            _tasks.Enqueue(new Job(ScanPower));

            _tasks.Enqueue(new Job(BeginAmmoScan));
            int count = _inventoryBlocks.Count;
            for (int start = 0; start < count; start += InventoriesPerTick)
            {
                int s = start, e = Math.Min(start + InventoriesPerTick, count);
                _tasks.Enqueue(new Job(() => ScanAmmoChunk(s, e)));
            }
            _tasks.Enqueue(new Job(FinishAmmoScan));

            _tasks.Enqueue(new Job(ScanEnemies));
            _tasks.Enqueue(new Job(ScanBroken));

            if (_round % RediscoverEveryRounds == 0 && !_discActive) StartDiscovery();
            if (_discActive)
            {
                for (int i = 0; i < 3; i++) _tasks.Enqueue(new Job(DiscoverStep));
            }
            else
            {
                _tasks.Enqueue(new Job(BeginMeasure));
                for (int start = 0; start < _hull.Count; start += SlimsPerTick)
                {
                    int s = start, e = Math.Min(start + SlimsPerTick, _hull.Count);
                    _tasks.Enqueue(new Job(() => MeasureChunk(s, e)));
                }
                _tasks.Enqueue(new Job(FinishMeasure));
            }

            _tasks.Enqueue(new Job(ScanEnemies)); // twice a round: faster reaction
            var snapshot = new List<Display>(_displays);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var d = snapshot[i];
                if (d.Kind != Screen.Off) _tasks.Enqueue(new Job(() => Render(d)));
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
            _guns.Clear(); _inventoryBlocks.Clear(); _turretControls.Clear(); _sensors.Clear();
            _aiDefensive.Clear(); _aiOffensive.Clear(); _gears.Clear(); _connectors.Clear();
            _displays.Clear(); _grids.Clear();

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
                if (prod != null) { _otherProducers.Add(prod); continue; }
                var gun = b as IMyUserControllableGun;
                if (gun != null) { _guns.Add(gun); continue; }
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
                int n = provider.SurfaceCount;
                for (int i = 0; i < n; i++)
                {
                    Screen kind = ParseScreen(i < _screenConfig.Length ? _screenConfig[i] : "off");
                    if (n < 3 && i == n - 1 && kind != Screen.Off) kind = Screen.Cycle;
                    var s = provider.GetSurface(i);
                    if (s == null) continue;
                    _displays.Add(new Display { Surface = s, Kind = kind });
                    if (kind != Screen.Off) FitFont(s);
                }
            }

            _status = _cockpit == null ? "Brak kokpitu!" : (_sound == null ? "Brak Sound Block - tylko ekrany" : "OK");
        }

        void ReadConfig()
        {
            MyIniParseResult result;
            if (!_ini.TryParse(Me.CustomData, out result))
            {
                _status = "CustomData to nie INI - domyslne ustawienia";
                return;
            }
            const string S = "CopterHUD";
            bool fresh = !_ini.ContainsSection(S);
            bool dirty = false;
            _cockpitName = IniStr(S, "Cockpit", "", ref dirty);
            _soundName = IniStr(S, "SoundBlock", "", ref dirty);
            _fontScale = (float)MathHelper.Clamp(IniNum(S, "FontScale", DefaultFontScale, ref dirty), 0.2, 10.0);
            for (int i = 0; i < _screenConfig.Length; i++)
                _screenConfig[i] = IniStr(S, "Screen" + i, _screenConfig[i], ref dirty).ToLowerInvariant();
            _threatRange = IniNum(S, "ThreatRange", 800, ref dirty);
            _groundMargin = IniNum(S, "GroundMargin", 5, ref dirty);
            _batWarnPct = IniNum(S, "BatteryWarnPct", 15, ref dirty);
            _ammoWarn = (int)IniNum(S, "AmmoWarn", 3, ref dirty);
            if (fresh)
                _ini.SetSectionComment(S, " Screen0..2: flight, power, combat, cycle, off\n Puste Cockpit/SoundBlock = automatycznie");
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

        static Screen ParseScreen(string v)
        {
            switch (v)
            {
                case "flight": return Screen.Flight;
                case "power": return Screen.Power;
                case "combat": return Screen.Combat;
                case "cycle": return Screen.Cycle;
                default: return Screen.Off;
            }
        }

        void FitFont(IMyTextSurface s)
        {
            s.ContentType = ContentType.TEXT_AND_IMAGE;
            s.Font = "Monospace";
            s.Alignment = TextAlignment.LEFT;
            s.TextPadding = 2f;
            s.BackgroundColor = BgColor;
            Vector2 one = s.MeasureStringInPixels(_measureSb, "Monospace", 1f);
            Vector2 area = s.SurfaceSize * 0.96f;
            if (one.X <= 0 || one.Y <= 0) return;
            float size = Math.Min(area.X / (ScreenCols * one.X), area.Y / (ScreenRows * one.Y));
            s.FontSize = MathHelper.Clamp(size * _fontScale, 0.3f, 10f);
        }

        // Map logical sound keys to whatever this game version calls them
        // (e.g. "SoundBlockAlert1", "ArcSoundBlockAlert1").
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
        // Flight - every tick (cheap: ~20 thrusters + a few controller calls)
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

            _liftLevelN = _liftAllN = _liftVertN = 0;
            _thrOk = _thrBroken = _thrOff = 0;
            for (int i = 0; i < _thrusters.Count; i++)
            {
                var t = _thrusters[i];
                if (t.Closed) { _thrBroken++; continue; }
                // Thrust pushes the ship toward the block's Backward.
                Vector3D dir = t.WorldMatrix.Backward;
                double f = t.MaxEffectiveThrust;
                double levelShare = Math.Max(0, Vector3D.Dot(dir, up));
                _liftAllN += f * levelShare;
                if (!t.IsFunctional) { _thrBroken++; continue; }
                if (!t.IsWorking) { _thrOff++; continue; }
                _thrOk++;
                _liftLevelN += f * levelShare;
                if (_hasGravity) _liftVertN += f * Math.Max(0, -Vector3D.Dot(dir, gravDir));
            }

            _parked = false;
            for (int i = 0; i < _gears.Count; i++) if (!_gears[i].Closed && _gears[i].IsLocked) _parked = true;
            for (int i = 0; i < _connectors.Count; i++)
                if (!_connectors[i].Closed && _connectors[i].Status == MyShipConnectorStatus.Connected) _parked = true;
            _docked = _parked;

            _hasElevation = _hasGravity && _cockpit.TryGetPlanetElevation(MyPlanetElevation.Surface, out _elevation);

            bool ground = false;
            _timeToImpact = -1;
            if (_hasElevation && !_parked && _vDown > MinDescentAlert && _mass > 0)
            {
                _timeToImpact = _elevation / _vDown;
                double aUp = _liftVertN / _mass - _g;  // net braking acceleration
                double stop = aUp > 0.2 ? _vDown * _vDown / (2 * aUp) : double.MaxValue;
                double need = (stop == double.MaxValue ? stop : stop * BrakeSafety + _vDown * ReactionSec + _groundMargin);
                ground = (_elevation < need && _timeToImpact < 20) || _timeToImpact < ImpactWarnSec;
            }
            SetAlert(AGround, ground);
            SetAlert(AOverweight, _hasGravity && !_parked && _mass * _g > _liftLevelN);
        }

        // =====================================================================
        // Power
        // =====================================================================

        void ScanPower()
        {
            _reactorOut = _reactorMax = _uranium = 0;
            _batStored = _batMax = _batIn = _batOut = 0;
            _load = _capacity = 0;
            _batRecharge = 0;
            bool reactorUsable = false;

            for (int i = 0; i < _reactors.Count; i++)
            {
                var r = _reactors[i];
                if (r.Closed || !r.IsFunctional) continue;
                _reactorOut += r.CurrentOutput;
                _reactorMax += r.MaxOutput;
                _load += r.CurrentOutput;
                _items.Clear();
                r.GetInventory(0).GetItems(_items);
                double u = 0;
                for (int k = 0; k < _items.Count; k++)
                    if (_items[k].Type.SubtypeId == "Uranium") u += (double)_items[k].Amount;
                _uranium += u;
                if (r.IsWorking && u > 0) { reactorUsable = true; _capacity += r.MaxOutput; }
            }

            for (int i = 0; i < _batteries.Count; i++)
            {
                var b = _batteries[i];
                if (b.Closed || !b.IsFunctional) continue;
                _batStored += b.CurrentStoredPower;
                _batMax += b.MaxStoredPower;
                _batIn += b.CurrentInput;
                _batOut += b.CurrentOutput;
                _load += b.CurrentOutput;
                if (b.ChargeMode == ChargeMode.Recharge) _batRecharge++;
                else if (b.IsWorking && b.HasCapacityRemaining) _capacity += b.MaxOutput;
            }

            for (int i = 0; i < _otherProducers.Count; i++)
            {
                var p = _otherProducers[i];
                if (p.Closed || !p.IsWorking) continue;
                _load += p.CurrentOutput;
                _capacity += p.MaxOutput;
            }

            // Uranium burn rate measured over >= 30 s windows.
            if (_uWindowStart < 0 || _uranium > _uWindowAmount + 0.001) { _uWindowStart = _now; _uWindowAmount = _uranium; }
            else if (_now - _uWindowStart >= 30)
            {
                double used = _uWindowAmount - _uranium;
                double perHour = used / (_now - _uWindowStart) * 3600;
                _uraniumHours = perHour > 1e-6 ? _uranium / perHour : -1;
                _uWindowStart = _now; _uWindowAmount = _uranium;
            }

            double batPct = _batMax > 0 ? _batStored / _batMax * 100 : 0;
            bool noPower = _capacity <= 0.0001;
            bool lowBat = _batteries.Count > 0 && batPct < _batWarnPct;
            bool lowU = _reactors.Count > 0 && _uranium < UraniumWarnKg;
            SetAlert(AOverload, !noPower && _load >= _capacity * 0.97);
            SetAlert(APowerLow, noPower || (lowBat && !reactorUsable) || (lowU && (_batteries.Count == 0 || batPct < 50)));
            SetAlert(ARecharge, _batRecharge > 0 && !_docked);
        }

        // =====================================================================
        // Ammo
        // =====================================================================

        void BeginAmmoScan() { _scanAmmoCargo = 0; }

        void ScanAmmoChunk(int start, int end)
        {
            for (int i = start; i < end && i < _inventoryBlocks.Count; i++)
            {
                var b = _inventoryBlocks[i];
                if (b.Closed || b is IMyUserControllableGun) continue;
                for (int inv = 0; inv < b.InventoryCount; inv++)
                    _scanAmmoCargo += CountAmmo(b.GetInventory(inv));
            }
        }

        void FinishAmmoScan()
        {
            _gunAmmo.Clear();
            _ammoGuns = 0;
            _gunEmpty = false;
            for (int i = 0; i < _guns.Count; i++)
            {
                var g = _guns[i];
                string label = GunLabel(g, i);
                if (g.Closed || !g.IsFunctional) { _gunAmmo.Add(label + "x"); continue; }
                int n = CountAmmo(g.GetInventory(0));
                _ammoGuns += n;
                if (n == 0) _gunEmpty = true;
                _gunAmmo.Add(label + n);
            }
            _ammoCargo = _scanAmmoCargo;
            int total = _ammoGuns + _ammoCargo;
            SetAlert(AAmmo, _guns.Count > 0 && (total < _ammoWarn || (_gunEmpty && _ammoCargo == 0)));
        }

        int CountAmmo(IMyInventory inv)
        {
            if (inv == null) return 0;
            _items.Clear();
            inv.GetItems(_items);
            int n = 0;
            for (int k = 0; k < _items.Count; k++)
                if (_items[k].Type.TypeId == "MyObjectBuilder_AmmoMagazine") n += _items[k].Amount.ToIntSafe();
            return n;
        }

        static string GunLabel(IMyTerminalBlock g, int index)
        {
            string n = g.CustomName;
            if (n.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0) return "L";
            if (n.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0) return "R";
            return "G" + (index + 1);
        }

        // =====================================================================
        // Broken functional blocks
        // =====================================================================

        void ScanBroken()
        {
            _brokenNames.Clear();
            for (int i = 0; i < _allBlocks.Count; i++)
            {
                var b = _allBlocks[i];
                if (b.Closed || !b.IsFunctional) _brokenNames.Add(b.Closed ? b.CustomName + "(X)" : b.CustomName);
            }
            SetAlert(ABroken, _brokenNames.Count > 0);
        }

        // =====================================================================
        // Hull: discover every block (armor too) cell by cell, then measure
        // integrity in chunks. Destroyed blocks keep counting as lost.
        // =====================================================================

        void ResetHull()
        {
            _hull.Clear(); _hullIndex.Clear();
            _lastHullCur = -1; _lastDestroyed = -1;
            _hullPct = 100; _hullDamaged = _hullDestroyed = 0;
            _hullWorst.Clear();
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

                // advance x -> y -> z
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

        void BeginMeasure()
        {
            _mCur = _mMax = 0; _mDamaged = _mDestroyed = 0;
            _mWorst.Clear();
        }

        void MeasureChunk(int start, int end)
        {
            for (int i = start; i < end && i < _hull.Count; i++)
            {
                var e = _hull[i];
                var s = e.Slim;
                double max = s.MaxIntegrity;
                _mMax += max;
                if (e.Grid.Closed || s.IsDestroyed) { _mDestroyed++; continue; }
                double cur = Math.Max(0, s.BuildIntegrity - s.CurrentDamage);
                _mCur += cur;
                if (cur < max * 0.999)
                {
                    _mDamaged++;
                    if (s.FatBlock != null)
                        _mWorst.Add(new KeyValuePair<double, string>(cur / max, s.FatBlock.DisplayNameText));
                }
            }
        }

        void FinishMeasure()
        {
            if (_mMax <= 0) return;
            _hullPct = _mCur / _mMax * 100;
            _hullDamaged = _mDamaged;
            _hullDestroyed = _mDestroyed;
            _mWorst.Sort((a, b) => a.Key.CompareTo(b.Key));
            _hullWorst.Clear();
            for (int i = 0; i < _mWorst.Count && i < 3; i++)
                _hullWorst.Add(((int)(_mWorst[i].Key * 100)) + "% " + _mWorst[i].Value);

            // A drop since the last pass = we are being hit.
            if (_lastHullCur >= 0 && (_mCur < _lastHullCur - _mMax * 0.002 || _mDestroyed > _lastDestroyed))
                _lastHit = _now;
            _lastHullCur = _mCur;
            _lastDestroyed = _mDestroyed;
        }

        // =====================================================================
        // Enemies: turret controllers, sensors, AI combat blocks
        // =====================================================================

        void ScanEnemies()
        {
            if (_cockpit == null) return;
            Vector3D myPos = _cockpit.GetPosition();
            Vector3D myVel = _cockpit.GetShipVelocities().LinearVelocity;

            _sb.Clear();
            for (int i = 0; i < _turretControls.Count; i++)
            {
                var tc = _turretControls[i];
                string label = GunLabel(tc, i);
                if (tc.Closed || !tc.IsFunctional) { _sb.Append(label).Append(":x "); continue; }
                bool has = tc.HasTarget;
                _sb.Append(label).Append(has ? ":CEL " : (tc.AIEnabled ? ":AI " : ":- "));
                if (has) Upsert(tc.GetTargetedEntity(), myPos, myVel);
            }
            _tcState = _sb.Length > 0 ? _sb.ToString() : "-";

            for (int i = 0; i < _sensors.Count; i++)
            {
                var s = _sensors[i];
                if (s.Closed || !s.IsWorking) continue;
                _detected.Clear();
                s.DetectedEntities(_detected);
                for (int k = 0; k < _detected.Count; k++) Upsert(_detected[k], myPos, myVel);
            }

            _aiState = "-";
            for (int i = 0; i < _aiDefensive.Count; i++)
            {
                var ai = _aiDefensive[i];
                if (ai.Closed || !ai.IsFunctional) { _aiState = "AI uszkodzone"; continue; }
                if (ai.IsFleeing) _aiState = "AI UCIEKA";
                else _aiState = ai.Enabled ? "AI czuwa" : "AI wyl";
                AiEnemy(ai.SearchEnemyComponent);
            }
            for (int i = 0; i < _aiOffensive.Count; i++)
            {
                var ai = _aiOffensive[i];
                if (ai.Closed || !ai.IsFunctional) continue;
                AiEnemy(ai.SearchEnemyComponent);
            }

            // Forget stale contacts, find the threat.
            bool threat = false;
            _scratchIds.Clear();
            foreach (var kv in _enemies)
            {
                var e = kv.Value;
                if (_now - e.LastSeen > EnemyForgetSec) { _scratchIds.Add(kv.Key); continue; }
                if (!e.Hostile) continue;
                if (e.HasPos && e.Dist < _threatRange && (e.Closing > ThreatClosing || e.Dist < _threatRange * 0.3))
                    threat = true;
            }
            for (int i = 0; i < _scratchIds.Count; i++) _enemies.Remove(_scratchIds[i]);

            SetAlert(AThreat, threat);
        }

        void AiEnemy(IMySearchEnemyComponent search)
        {
            if (search == null || !search.FoundEnemyId.HasValue) return;
            long id = search.FoundEnemyId.Value;
            Enemy e;
            if (!_enemies.TryGetValue(id, out e))
            {
                e = new Enemy { Name = "cel AI", Hostile = true };
                _enemies[id] = e;
                NewEnemy();
            }
            e.LastSeen = _now;
            if (_aiState != "AI UCIEKA") _aiState = "AI: WROG";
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
            // Only a "new" alert when nothing hostile was around for a while.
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
            bool anyHostile = false;
            foreach (var kv in _enemies) if (kv.Value.Hostile) { anyHostile = true; break; }
            if (anyHostile) _lastAnyEnemy = _now;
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
            bool changed = top != _playingAlert;
            bool repeat = a.Repeat > 0 && _now - _lastPlay >= a.Repeat;
            if (changed || repeat)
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
        // Rendering
        // =====================================================================

        void Render(Display d)
        {
            var s = d.Surface;
            if (s.ContentType != ContentType.TEXT_AND_IMAGE || s.Font != "Monospace") FitFont(s);
            _renderCount++;

            Screen kind = d.Kind;
            if (kind == Screen.Cycle)
            {
                int phase = (_round / CycleEveryRounds) % 3;
                kind = phase == 0 ? Screen.Flight : (phase == 1 ? Screen.Power : Screen.Combat);
            }

            _sb.Clear();
            int top = TopAlert(true);
            if (top >= 0)
            {
                _sb.Append(_alerts[top].Text).Append('\n');
                s.FontColor = (_renderCount / 3) % 2 == 0 ? AlertColor : AlertColor2;
            }
            else
            {
                _sb.Append(kind == Screen.Flight ? "== LOT ==" : (kind == Screen.Power ? "== ZASILANIE ==" : "== WALKA ==")).Append('\n');
                s.FontColor = NormalColor;
            }

            if (kind == Screen.Flight) BuildFlight();
            else if (kind == Screen.Power) BuildPower();
            else BuildCombat();

            s.WriteText(_sb);
        }

        void BuildFlight()
        {
            if (_hasElevation) _sb.Append("WYS ").Append(_elevation.ToString("0")).Append("m");
            else _sb.Append("WYS --");
            if (_hasGravity) _sb.Append(" V").Append((-_vDown).ToString("+0.0;-0.0"));
            _sb.Append('\n');
            _sb.Append("SPD ").Append(_speed.ToString("0.0")).Append(" m/s");
            if (_timeToImpact > 0 && _timeToImpact < 30) _sb.Append(" T").Append(_timeToImpact.ToString("0")).Append("s");
            _sb.Append('\n');

            _sb.Append("MASA ").Append(Tons(_mass)).Append('\n');
            if (_hasGravity)
            {
                double maxMass = _liftLevelN / _g;
                double pct = maxMass > 0 ? _mass / maxMass * 100 : 999;
                _sb.Append("MAX  ").Append(Tons(maxMass)).Append(' ').Append(Math.Min(pct, 999).ToString("0")).Append("%\n");
                _sb.Append("ZAPAS ").Append(Tons(maxMass - _mass)).Append('\n');
                double twr = _mass > 0 ? _liftLevelN / (_mass * _g) : 0;
                _sb.Append("TWR ").Append(twr.ToString("0.00")).Append(" G ").Append((_g / 9.81).ToString("0.00")).Append('\n');
            }
            else
            {
                double acc = _mass > 0 ? _liftLevelN / _mass : 0;
                _sb.Append("BRAK GRAWITACJI\n");
                _sb.Append("ACC UP ").Append(acc.ToString("0.0")).Append("m/s2\n\n");
            }

            _sb.Append("SILN ").Append(_thrOk).Append('/').Append(_thrusters.Count);
            if (_liftAllN > 0 && _liftLevelN < _liftAllN * 0.995)
                _sb.Append(" -").Append(((1 - _liftLevelN / _liftAllN) * 100).ToString("0")).Append('%');
            _sb.Append('\n');
            if (_thrBroken > 0 || _thrOff > 0)
                _sb.Append("uszk ").Append(_thrBroken).Append(" wyl ").Append(_thrOff).Append('\n');
        }

        void BuildPower()
        {
            if (_reactors.Count > 0)
            {
                _sb.Append("REAK ").Append(_reactorOut.ToString("0.00")).Append('/').Append(_reactorMax.ToString("0.00")).Append("MW\n");
                _sb.Append(" U ").Append(_uranium.ToString(_uranium < 10 ? "0.00" : "0.0")).Append("kg");
                if (_uraniumHours > 0) _sb.Append(" ~").Append(Hours(_uraniumHours));
                _sb.Append('\n');
            }
            if (_batteries.Count > 0)
            {
                double pct = _batMax > 0 ? _batStored / _batMax : 0;
                _sb.Append("BAT ");
                Bar(pct, 10);
                _sb.Append(' ').Append((pct * 100).ToString("0")).Append("%\n");
                _sb.Append(" +").Append(_batIn.ToString("0.00")).Append(" -").Append(_batOut.ToString("0.00")).Append("MW\n");
                double drain = _batOut - _batIn;
                if (drain > 0.0001) _sb.Append(" pusta za ").Append(Hours(_batStored / drain)).Append('\n');
                else if (drain < -0.0001) _sb.Append(" laduje sie\n");
                if (_batRecharge > 0) _sb.Append(" tryb RECHARGE x").Append(_batRecharge).Append('\n');
            }
            double load = _capacity > 0 ? _load / _capacity : 1;
            _sb.Append("POBOR ");
            Bar(load, 8);
            _sb.Append(' ').Append((load * 100).ToString("0")).Append("%\n");
            _sb.Append(" ").Append(_load.ToString("0.00")).Append('/').Append(_capacity.ToString("0.00")).Append("MW\n");
        }

        void BuildCombat()
        {
            _sb.Append("AMMO ");
            for (int i = 0; i < _gunAmmo.Count; i++) _sb.Append(_gunAmmo[i]).Append(' ');
            _sb.Append("C").Append(_ammoCargo).Append('\n');

            _sb.Append("KADLUB ");
            Bar(_hullPct / 100, 8);
            _sb.Append(' ').Append(_hullPct.ToString("0")).Append("%\n");
            _sb.Append("USZK ").Append(_hullDamaged).Append(" ZNISZ ").Append(_hullDestroyed).Append('\n');
            if (_brokenNames.Count > 0) _sb.Append("!").Append(Cut(_brokenNames[0], 19)).Append('\n');
            else if (_hullWorst.Count > 0) _sb.Append(Cut(_hullWorst[0], 20)).Append('\n');

            int hostile = 0;
            Enemy nearest = null;
            foreach (var kv in _enemies)
            {
                var e = kv.Value;
                if (e.Hostile) hostile++;
                if (e.HasPos && (nearest == null || e.Dist < nearest.Dist)) nearest = e;
            }
            _sb.Append("WROGOW ").Append(hostile).Append(" / ").Append(_enemies.Count).Append('\n');
            if (nearest != null)
            {
                _sb.Append(nearest.Hostile ? ">" : "?").Append(Cut(nearest.Name, 8)).Append(' ')
                   .Append(Dist(nearest.Dist)).Append(' ').Append(nearest.Closing.ToString("+0;-0")).Append('\n');
            }
            _sb.Append("TC ").Append(_tcState).Append('\n');
            _sb.Append(_aiState).Append('\n');
        }

        void Bar(double ratio, int width)
        {
            int n = (int)Math.Round(MathHelper.Clamp(ratio, 0, 1) * width);
            for (int i = 0; i < width; i++) _sb.Append(i < n ? BarFill : BarEmpty);
        }

        static string Tons(double kg) { return (kg / 1000).ToString("0.00") + " t"; }
        static string Dist(double m) { return m >= 1000 ? (m / 1000).ToString("0.0") + "km" : m.ToString("0") + "m"; }
        static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }
        static string Hours(double h)
        {
            if (h >= 99) return ">99h";
            if (h >= 1) return h.ToString("0.0") + "h";
            return (h * 60).ToString("0") + "min";
        }

        //Copy to here
    }
}
