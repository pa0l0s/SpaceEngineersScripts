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

        // MoonRover - by Paolo
        // Cockpit HUD (sprites) for "Moon Rover 1 / V2" + O2/H2 generator and hydrogen
        // engine control, block setup at start, suspension strength that follows the
        // load, needless blocks off while nobody sits inside. See src/MoonRover/README.md.
        // Paste-ready copy: tools/pbmin.py.
        // Arguments: h2 (engine by hand), gen (generator by hand), setup (block settings again), refresh.

        // ------- CONFIG -------
        static readonly bool GenControl = true; // O2/H2 generator: on when a tank type drops below GenOnPct, off when all are full
        const double GenOnPct = 0.30, GenOffPct = 0.98;
        static readonly bool H2Engine = true;   // hydrogen engine = backup: on below H2OnPct when the sun does not cover use,
        const double H2OnPct = 0.30, H2OffPct = 0.40;   // off at H2OffPct or when the sun does; argument "h2" = on by hand
        const double EngSunSec = 60;            // ... the sun has to cover the use this long (a short stop does not switch the engine off)
        const double IceReserveKg = 300;        // less ice than this is kept for oxygen: no more H2 is made from it ...
        const double EmergencyPct = 0.10;       // ... unless the battery is below this
        const double WarnBatPct = 0.30, LowBatPct = 0.15;   // battery yellow / red
        const double WarnO2Pct = 0.20;          // oxygen below this = red
        const double TiltWarnDeg = 25, TiltMaxDeg = 35;     // roll / slope yellow / red
        // Cockpit screen numbers (-1 = leave that screen alone). Fighter cockpit: 0 top center, 1 top left, 2 top right, 3 keyboard.
        const int ScrDrive = 0, ScrEnergy = 1, ScrGas = 2, ScrSun = 3;
        const string IgnoreTag = "Ignore";      // a generator / engine with this in its name is not switched
        static readonly bool Setup = true;      // at start and on "setup": switch the basic blocks on and write the settings below
        const float AntennaRange = 2500;        // m
        const float WheelHeight = -0.28f;       // m, height offset of every suspension (lower = the rover stands higher)
        const float WheelPower = 100;           // %
        const float FrictionFront = 40, FrictionRear = 50;  // %, rear = the last axle only
        const float SteerDeg = 16;              // front axle steers this far, the others do not steer
        static readonly bool FrontBrake = false;            // false = the front axle does not brake (the nose does not dive)
        static readonly bool AutoStrength = true;           // suspension strength follows the load of each axle
        const double SagTarget = 0.04;          // m, how far the load should press the wheels in: more = softer
        const float StrengthMin = 15, StrengthMax = 100;    // %
        static readonly bool ParkOff = true;    // nobody in a seat: gyros, lights, ore detector, air vents and projectors off
        const double ParkSec = 5;               // ... after this time; back on when someone sits down
        static readonly bool ParkBrake = true;  // nobody in a seat: hand brake on at once; the driver releases it (P)
        // Game values for the "engine minutes" estimate (change if the server changes them).
        const double IceToH2 = 20;              // L of H2 from 1 kg of ice
        const double EngLitersPerMJ = 100;      // L of H2 per MW and second (small engine: 0.5 MW = 50 L/s)
        const double SunHalfMin = 4;            // sun direction: measurements lose half their weight in this time (the sun moves)
        const double SunHoldMin = 10;           // ... and the last direction stays on the screen (gray) this long
        // ----------------------

        IMyShipController _pit;
        IMyTextSurface _sDrive, _sEnergy, _sGas, _sSun;
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyPowerProducer> _prod = new List<IMyPowerProducer>();   // every producer but batteries
        readonly List<IMySolarPanel> _panels = new List<IMySolarPanel>();
        readonly List<IMyPowerProducer> _h2e = new List<IMyPowerProducer>();
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyTerminalBlock> _inv = new List<IMyTerminalBlock>();
        readonly List<IMyMotorSuspension> _wheels = new List<IMyMotorSuspension>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly StringBuilder _sb = new StringBuilder(), _hb = new StringBuilder();
        readonly Queue<double> _eT = new Queue<double>(), _eE = new Queue<double>();
        string _missing = "", _text = "", _engWhy = "", _genWhy = "";
        int _run = -1;
        double _time;
        long _batSet;   // which batteries the energy history belongs to
        // power, MW / MWh
        double _batPct, _batMax, _batNet, _solarMW, _useMW, _engMW, _engMaxMW;
        bool _engOn, _engKnown, _engForce, _engLit, _engIgn;   // _engOn: what the script wants, _engLit: some engine is really switched on, _engIgn: only one with the Ignore tag
        double _sunSince = -1;   // since when the sun covers the use
        // gas
        double _o2Fill = -1, _h2Fill = -1, _h2Liters, _iceKg, _cargoPct = -1;
        bool _genOn, _genLit, _genIgn, _genAny, _genKnown, _save, _emerg;   // _save: ice is kept for oxygen, _emerg: battery almost empty
        // sun: normal equations of "panel normal * sun = output / rated output", world axes
        double _xx, _xy, _xz, _yy, _yz, _zz, _bx, _by, _bz;
        Vector3D _sun, _up0, _up1, _upUsed, _fw0, _fw1, _fwUsed;   // _sun: last sure direction
        bool _sideways, _sunNew;   // _sideways: some panel is not flat, so a turn on the spot matters too; _sunNew: measured in this step
        Vector3D _refA, _refB; double _refT = -1e9;   // such a pair from before the turn
        Vector3D _sunA, _sunB; double _altT = -1e9;   // roof + side panels only: the sun is at A (ahead) or at B (behind)
        readonly List<Vector3D> _dark = new List<Vector3D>();   // normals of the wall panels without light
        double _sunT = -1e9, _sunUsedT = -1e9, _sunLit, _sunEl;   // _sunEl: height (rad) from the roof panel alone
        double _msAvg;
        // chassis and parking
        readonly List<List<IMyMotorSuspension>> _axles = new List<List<IMyMotorSuspension>>();   // front to rear
        readonly List<double> _sag = new List<double>();   // m, per axle: sum of the samples
        readonly List<IMyShipController> _seats = new List<IMyShipController>();
        readonly List<IMyShipConnector> _conns = new List<IMyShipConnector>();
        readonly List<IMyFunctionalBlock> _idle = new List<IMyFunctionalBlock>();   // can be off while nobody drives
        readonly List<long> _offIds = new List<long>();   // switched off by ParkTick, kept in Storage
        bool _frontIgn;   // the steering axle in front has the Ignore tag: none of the others is the front one
        bool _used;       // someone sat inside at the last look
        bool _parked, _over;   // _over: full strength and still pressed in deep
        int _sagN; double _rideMass, _leftT = -1; string _ride = "";

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            Refresh();
            LoadParked();
            _used = Used();   // the brake reacts to someone leaving, not to a restart of an empty rover
            Configure();
        }

        // One small step per run; the whole cycle takes 6 runs = 1 second.
        public void Main(string arg, UpdateType u)
        {
            arg = (arg ?? "").Trim().ToLowerInvariant();
            if (arg == "refresh") Refresh();
            else if (arg == "setup") { Refresh(); Configure(); }
            else if (arg == "h2") { _engForce = !_engForce; _engKnown = true; if (!_engForce) _engOn = false; }   // off: auto decides again
            else if (arg == "gen") { _genOn = !_genOn; _genKnown = true; }
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            _msAvg = _msAvg * 0.95 + Runtime.LastRunTimeMs * 0.05;
            if ((u & UpdateType.Update10) != 0)
            {
                _run++;
                ParkTick();   // every run: getting in and out again within a second must not be missed
                switch (_run % 6)
                {
                    case 0:
                        if (_run > 0 && _run % (_missing.Length > 0 ? 30 : 360) == 0) Refresh();   // rebuilt rover: found without Recompile
                        Power();
                        break;
                    case 1:
                        if (_run % 60 == 1) CountItems();
                        GenTick();
                        break;
                    case 2: EngineTick(); BuildText(); break;
                    case 3: RideTick(); if (_sEnergy != null) HudEnergy(_sEnergy); break;
                    case 4: if (_sGas != null) HudGas(_sGas); break;
                    case 5: SunTick(); if (_sSun != null) HudSun(_sSun); break;
                }
                // Every sprite change goes to all players nearby: faster only while someone drives.
                bool driving = _pit != null && !_pit.Closed && _pit.IsUnderControl;
                if (_sDrive != null && _run % (driving ? 2 : 6) == 0) HudDrive(_sDrive);
            }
            Echo(_text);
            Echo("Runtime " + Runtime.LastRunTimeMs.ToString("0.000") + " ms, sr. " + _msAvg.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount);
        }

        // =====================================================================
        // Blocks
        // =====================================================================

        void Refresh()
        {
            _pit = null; _sDrive = _sEnergy = _sGas = _sSun = null;
            _bats.Clear(); _prod.Clear(); _panels.Clear(); _h2e.Clear(); _gens.Clear(); _tanks.Clear(); _inv.Clear(); _wheels.Clear();
            _seats.Clear(); _conns.Clear(); _idle.Clear();
            _tmp.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (b.HasInventory) _inv.Add(b);
                var seat = b as IMyShipController; if (seat != null) _seats.Add(seat);
                var c = b as IMyCockpit;
                if (c != null) { if (c.SurfaceCount > 0 && (_pit == null || c.IsMainCockpit)) _pit = c; continue; }
                var bat = b as IMyBatteryBlock; if (bat != null) { _bats.Add(bat); continue; }
                var pp = b as IMyPowerProducer;
                if (pp != null)
                {
                    _prod.Add(pp);
                    var pnl = b as IMySolarPanel; if (pnl != null) _panels.Add(pnl);
                    if (b.BlockDefinition.TypeIdString.Contains("HydrogenEngine")) _h2e.Add(pp);
                    continue;
                }
                var gen = b as IMyGasGenerator; if (gen != null) { _gens.Add(gen); continue; }
                var tank = b as IMyGasTank; if (tank != null) { _tanks.Add(tank); continue; }
                var w = b as IMyMotorSuspension; if (w != null) { _wheels.Add(w); continue; }
                var con = b as IMyShipConnector; if (con != null) { _conns.Add(con); continue; }
                if (b is IMyGyro || b is IMyLightingBlock || b is IMyOreDetector || b is IMyAirVent || b is IMyProjector) _idle.Add((IMyFunctionalBlock)b);
            }
            _missing = "";
            if (_pit == null) _missing += "brak kokpitu z ekranami\n";
            if (_bats.Count == 0) _missing += "brak baterii\n";
            var sp = _pit as IMyTextSurfaceProvider;
            _sDrive = Screen(sp, ScrDrive); _sEnergy = Screen(sp, ScrEnergy);
            _sGas = Screen(sp, ScrGas); _sSun = Screen(sp, ScrSun);
            BuildAxles();
            CountItems();
        }

        static IMyTextSurface Screen(IMyTextSurfaceProvider p, int i)
        {
            if (p == null || i < 0 || i >= p.SurfaceCount) return null;
            var s = p.GetSurface(i);
            if (s.ContentType != ContentType.SCRIPT) s.ContentType = ContentType.SCRIPT;
            if (!string.IsNullOrEmpty(s.Script)) s.Script = "";
            if (s.ScriptBackgroundColor != Color.Black) s.ScriptBackgroundColor = Color.Black;
            return s;
        }

        static bool Managed(IMyTerminalBlock b) { return !b.Closed && !b.CustomName.Contains(IgnoreTag); }

        // =====================================================================
        // Measurements
        // =====================================================================

        void Power()
        {
            double stored = 0, bin = 0, bout = 0; _batMax = 0; long set = 0;
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (b.Closed || !b.IsFunctional) continue;
                set = set * 31 + b.EntityId + 1;
                stored += b.CurrentStoredPower; _batMax += b.MaxStoredPower;
                bin += b.CurrentInput; bout += b.CurrentOutput;
            }
            _batPct = _batMax > 0 ? stored / _batMax : 0;
            // Real balance = change of stored energy over the last 30 s; until enough samples: input x 0.8 - output.
            _batNet = bin * 0.8 - bout;
            if (set != _batSet) { _batSet = set; _eT.Clear(); _eE.Clear(); }   // battery lost / added: not a real change of energy
            _eT.Enqueue(_time); _eE.Enqueue(stored);
            while (_eT.Count > 31) { _eT.Dequeue(); _eE.Dequeue(); }
            if (_eT.Count >= 6 && _time - _eT.Peek() > 4) _batNet = (stored - _eE.Peek()) * 3600 / (_time - _eT.Peek());

            // Whole-rover use = what every producer gives + battery out - battery in.
            _useMW = bout - bin;
            for (int i = 0; i < _prod.Count; i++) if (!_prod[i].Closed) _useMW += _prod[i].CurrentOutput;
            if (_useMW < 0) _useMW = 0;
            _solarMW = 0;
            for (int i = 0; i < _panels.Count; i++) if (!_panels[i].Closed) _solarMW += _panels[i].MaxOutput;   // what the sun offers now
        }

        // Ice in every inventory; fill of the cargo containers. Every 10 s.
        void CountItems()
        {
            double kg = 0, vol = 0, max = 0;
            for (int i = 0; i < _inv.Count; i++)
            {
                var b = _inv[i];
                if (b.Closed) continue;
                bool box = b is IMyCargoContainer;
                for (int k = 0; k < b.InventoryCount; k++)
                {
                    var inv = b.GetInventory(k);
                    if (box) { vol += (double)inv.CurrentVolume; max += (double)inv.MaxVolume; }
                    _items.Clear();
                    inv.GetItems(_items, it => it.Type.TypeId == "MyObjectBuilder_Ore" && it.Type.SubtypeId == "Ice");
                    for (int j = 0; j < _items.Count; j++) kg += (double)_items[j].Amount;
                }
            }
            _iceKg = kg; _cargoPct = max > 0 ? vol / max : -1;
        }

        // =====================================================================
        // O2/H2 generator and hydrogen engine
        // =====================================================================

        void GenTick()
        {
            _genAny = false;   // a working generator the script can start: only then ice counts as H2
            for (int i = 0; i < _gens.Count; i++) if (!_gens[i].Closed && _gens[i].IsFunctional && GenControl && Managed(_gens[i])) _genAny = true;
            GenCtl();
            _genLit = false; bool mine = false;
            for (int i = 0; i < _gens.Count; i++)
                if (!_gens[i].Closed && _gens[i].IsFunctional && _gens[i].Enabled) { _genLit = true; if (!GenControl || Managed(_gens[i])) mine = true; }
            _genIgn = _genLit && !mine;
        }

        void GenCtl()
        {
            double c2 = 0, f2 = 0, ch = 0, fh = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (t.Closed || !t.IsFunctional) continue;
                if (t.BlockDefinition.SubtypeId.Contains("Hydrogen")) { ch += t.Capacity; fh += t.Capacity * t.FilledRatio; }
                else { c2 += t.Capacity; f2 += t.Capacity * t.FilledRatio; }
            }
            _o2Fill = c2 > 0 ? f2 / c2 : -1; _h2Fill = ch > 0 ? fh / ch : -1; _h2Liters = fh;
            if (_gens.Count == 0) { _genOn = false; _genWhy = "brak generatora"; return; }
            if (!_genKnown || !GenControl)
            {
                _genKnown = true; _genOn = false;
                for (int i = 0; i < _gens.Count; i++) if (_gens[i].Enabled && (!GenControl || Managed(_gens[i]))) _genOn = true;
            }
            if (!GenControl) { _genWhy = "bez sterowania"; return; }
            if (!_genAny) { _genOn = false; _genWhy = "Ignore / uszkodzony"; return; }
            if (c2 <= 0 && ch <= 0) { _genWhy = "brak zbiornikow"; return; }
            // Little ice left: run for oxygen only. An empty battery overrides that until it is 5 % up again.
            _emerg = _batPct < EmergencyPct + (_emerg ? 0.05 : 0);
            _save = _o2Fill >= 0 && _iceKg < IceReserveKg && !_emerg;
            bool lowO = _o2Fill >= 0 && _o2Fill < GenOnPct, lowH = !_save && _h2Fill >= 0 && _h2Fill < GenOnPct;
            bool fullO = _o2Fill < 0 || _o2Fill >= GenOffPct, fullH = _save || _h2Fill < 0 || _h2Fill >= GenOffPct;
            if (lowO || lowH) _genOn = true; else if (fullO && fullH) _genOn = false;
            _genWhy = _iceKg <= 0 ? "brak lodu" : _genOn ? "robi " + (fullO ? "H2" : fullH ? "O2" : "O2 i H2")
                : _save ? "lod dla O2" : fullO && fullH ? "pelne" : "czeka <" + (GenOnPct * 100).ToString("0") + "%";
            for (int i = 0; i < _gens.Count; i++)   // also undoes a generator switched by hand or by an Event Controller
                if (Managed(_gens[i]) && _gens[i].Enabled != _genOn) _gens[i].Enabled = _genOn;
        }

        // Backup power. At full power the small engine burns 50 L of H2 = 2.5 kg of ice a second, so it
        // only covers what the sun cannot. The generator keeps the last ice for oxygen.
        void EngineTick()
        {
            EngineCtl();
            _engLit = false; bool mine = false;
            for (int i = 0; i < _h2e.Count; i++)
                if (!_h2e[i].Closed && _h2e[i].IsFunctional && _h2e[i].Enabled) { _engLit = true; if (!H2Engine || Managed(_h2e[i])) mine = true; }
            _engIgn = _engLit && !mine;
        }

        void EngineCtl()
        {
            _engMW = _engMaxMW = 0; double mine = 0;   // mine: output of the engines this script switches
            for (int i = 0; i < _h2e.Count; i++)
            {
                var e = _h2e[i];
                if (e.Closed || !e.IsFunctional) continue;
                _engMW += e.CurrentOutput;
                if (H2Engine && !Managed(e)) continue;
                mine += e.CurrentOutput; _engMaxMW += e.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 5 : 0.5;
            }
            if (_h2e.Count == 0) { _engOn = false; _engWhy = "brak silnika"; return; }
            if (!H2Engine)
            {
                _engOn = false; _engWhy = "bez sterowania";
                for (int i = 0; i < _h2e.Count; i++) if (_h2e[i].Enabled) _engOn = true;
                return;
            }
            if (_engMaxMW <= 0) { _engWhy = "Ignore / uszkodzony"; return; }
            if (_batMax <= 0) { _engWhy = "brak baterii"; return; }

            if (!_engKnown)   // after a restart: an engine that was charging goes on
            {
                _engKnown = true;
                for (int i = 0; i < _h2e.Count; i++) if (Managed(_h2e[i]) && _h2e[i].Enabled) _engOn = true;
            }
            if (_solarMW <= _useMW * 1.1) _sunSince = -1; else if (_sunSince < 0) _sunSince = _time;
            bool sunny = _sunSince >= 0 && _time - _sunSince >= EngSunSec;

            if (_batPct >= H2OffPct) { _engOn = _engForce = false; _engWhy = "bateria >" + (H2OffPct * 100).ToString("0") + "%"; }
            else if (_engForce) { _engOn = true; _engWhy = "recznie (h2)"; }
            else if (_engOn && sunny) { _engOn = false; _engWhy = "slonce wystarcza"; }
            else if (!_engOn && _batPct < H2OnPct && _solarMW < _useMW) _engOn = true;
            else if (!_engOn) _engWhy = _batPct < H2OnPct ? "slonce wystarcza" : "czeka <" + (H2OnPct * 100).ToString("0") + "%";
            if (_engOn && !_engForce) _engWhy = "laduje do " + (H2OffPct * 100).ToString("0") + "%";
            // Out of H2: stays switched on (an empty engine costs nothing) and starts by itself when H2 is back.
            if (_engOn && NoH2 && mine < 0.001) _engWhy = "brak H2";
            for (int i = 0; i < _h2e.Count; i++)   // also undoes an engine switched by hand
                if (Managed(_h2e[i]) && _h2e[i].Enabled != _engOn) _h2e[i].Enabled = _engOn;
        }

        bool NoH2 { get { return _h2Fill >= 0 && _h2Fill < 0.01; } }

        // Minutes at full engine power from the H2 in the tanks + the ice above the reserve.
        double EngineMin { get { return _engMaxMW > 0 ? (_h2Liters + (_genAny ? Math.Max(0, _iceKg - (_o2Fill >= 0 ? IceReserveKg : 0)) * IceToH2 : 0)) / (_engMaxMW * EngLitersPerMJ) / 60 : 0; } }

        // =====================================================================
        // Block setup, chassis, parking
        // =====================================================================

        // Wheels at the same place along the rover = one axle. Suspensions with the Ignore tag are left out.
        void BuildAxles()
        {
            _axles.Clear(); _sag.Clear(); _sagN = 0; _frontIgn = false;
            if (_pit == null) return;
            var at = new List<double>(); double ign = double.MinValue;
            for (int i = 0; i < _wheels.Count; i++)
            {
                double x = Vector3D.Dot(_wheels[i].GetPosition() - _pit.GetPosition(), _pit.WorldMatrix.Forward);
                if (!Managed(_wheels[i])) { if (_wheels[i].Steering) ign = Math.Max(ign, x); continue; }
                int k = 0;
                while (k < at.Count && at[k] > x + 0.3) k++;
                if (k == at.Count || at[k] < x - 0.3) { at.Insert(k, x); _axles.Insert(k, new List<IMyMotorSuspension>()); _sag.Add(0); }
                _axles[k].Add(_wheels[i]);
            }
            _frontIgn = at.Count > 0 && ign > at[0] + 0.3;
        }

        // Every value is written only when it differs: each write goes to all players.
        void Configure()
        {
            if (!Setup) return;
            for (int i = 0; i < _tmp.Count; i++)
            {
                if (!Managed(_tmp[i])) continue;
                var ant = _tmp[i] as IMyRadioAntenna;
                if (ant != null)
                {
                    On(ant);
                    if (Math.Abs(ant.Radius - AntennaRange) > 1) ant.Radius = AntennaRange;
                    if (!ant.EnableBroadcasting) ant.EnableBroadcasting = true;
                }
                var bat = _tmp[i] as IMyBatteryBlock;
                if (bat != null) { On(bat); if (bat.ChargeMode != ChargeMode.Auto) bat.ChargeMode = ChargeMode.Auto; }
                var tank = _tmp[i] as IMyGasTank;
                if (tank != null) { On(tank); if (tank.Stockpile) tank.Stockpile = false; }
                if (_tmp[i] is IMySolarPanel || _tmp[i] is IMyShipConnector || _tmp[i] is IMyMotorSuspension || _tmp[i].BlockDefinition.TypeIdString.Contains("SurvivalKit")) On(_tmp[i] as IMyFunctionalBlock);
                if (!_parked && (_tmp[i] is IMyGyro || _tmp[i] is IMyOreDetector || _tmp[i] is IMyAirVent)) On(_tmp[i] as IMyFunctionalBlock);
            }
            for (int a = 0; a < _axles.Count; a++)
            {
                bool front = a == 0 && !_frontIgn; float fric = !front && a == _axles.Count - 1 ? FrictionRear : FrictionFront;
                for (int i = 0; i < _axles[a].Count; i++)
                {
                    var w = _axles[a][i];
                    if (!Managed(w)) continue;
                    if (Math.Abs(w.Height - WheelHeight) > 0.002) w.Height = WheelHeight;
                    if (Math.Abs(w.Power - WheelPower) > 0.5) w.Power = WheelPower;
                    if (Math.Abs(w.Friction - fric) > 0.5) w.Friction = fric;
                    if (front && Math.Abs(w.MaxSteerAngle - MathHelper.ToRadians(SteerDeg)) > 0.005) w.MaxSteerAngle = MathHelper.ToRadians(SteerDeg);
                    if (w.Steering != front) w.Steering = front;
                    if (w.Brake != (!front || FrontBrake)) w.Brake = !front || FrontBrake;
                    if (!w.Propulsion) w.Propulsion = true;
                    if (!w.AirShockEnabled) w.AirShockEnabled = true;
                    if (!w.IsParkingEnabled) w.IsParkingEnabled = true;
                }
            }
        }

        static void On(IMyFunctionalBlock b) { if (b != null && !b.Enabled) b.Enabled = true; }

        // The game does not tell how much force a % of strength gives, so the script measures how far
        // the wheels are pressed in and moves the strength until that is SagTarget, for every axle.
        void RideTick()
        {
            if (!AutoStrength) { _ride = "bez regulacji"; return; }
            if (_pit == null || _pit.Closed || _axles.Count == 0) { _ride = "brak kol"; return; }
            Vector3D g = _pit.GetNaturalGravity();
            bool docked = false;
            for (int i = 0; i < _conns.Count; i++) if (!_conns[i].Closed && _conns[i].Status == MyShipConnectorStatus.Connected) docked = true;
            // Fast: air shock moves the wheels. Steep: the load is on one side. Docked: the connector carries it.
            _ride = docked ? "zadokowany" : g.LengthSquared() < 0.01 ? "brak grawitacji" : _pit.GetShipSpeed() > 10 ? "za szybko" :
                Vector3D.Dot(_pit.WorldMatrix.Up, -Vector3D.Normalize(g)) < 0.94 ? "za stromo" : "";
            if (_ride.Length > 0) { _ride = "czeka: " + _ride; ClearSag(); return; }
            for (int a = 0; a < _axles.Count; a++) { _sag[a] += Sag(_axles[a]); }
            if (++_sagN < 4) return;

            double mass = _pit.CalculateShipMass().PhysicalMass, load = _rideMass > 0 && mass > 0 ? mass / _rideMass : 1;
            bool jump = Math.Abs(load - 1) > 0.05;   // cargo loaded / unloaded: first straight by mass, then by measuring
            if (jump || _rideMass <= 0) _rideMass = mass;
            _over = false;
            for (int a = 0; a < _axles.Count; a++)
            {
                double x = _sag[a] / _sagN, s = 0; int n = 0;
                for (int i = 0; i < _axles[a].Count; i++) if (Rolls(_axles[a][i])) { s += _axles[a][i].Strength; n++; }
                if (n == 0 || double.IsNaN(x)) continue;   // no wheel to measure
                s /= n;
                if (s >= StrengthMax - 0.5 && x > SagTarget * 4) _over = true;
                double k = jump ? load : Math.Abs(x - SagTarget) < SagTarget * 0.35 ? 1 : MathHelper.Clamp(Math.Sqrt(Math.Max(0, x / SagTarget)), 0.85, 1.2);
                float to = (float)MathHelper.Clamp(s * k, StrengthMin, StrengthMax);
                for (int i = 0; i < _axles[a].Count; i++)
                    if (Rolls(_axles[a][i]) && Math.Abs(_axles[a][i].Strength - to) >= 0.5) _axles[a][i].Strength = to;
            }
            ClearSag();
        }

        void ClearSag() { for (int a = 0; a < _sag.Count; a++) _sag[a] = 0; _sagN = 0; }

        // A working suspension with a wheel on it.
        static bool Rolls(IMyMotorSuspension w) { return Managed(w) && w.IsFunctional && w.IsAttached && w.Top != null; }

        // Mean way (m) the wheels of an axle are pressed in from their free position. NaN: no wheel to measure.
        static double Sag(List<IMyMotorSuspension> axle)
        {
            double sum = 0; int n = 0;
            for (int i = 0; i < axle.Count; i++)
            {
                var w = axle[i];
                if (!Rolls(w)) continue;
                sum += Vector3D.Dot(w.Top.GetPosition() - w.GetPosition(), w.WorldMatrix.Forward) - w.Height; n++;
            }
            return n > 0 ? sum / n : double.NaN;
        }

        // Once when the last person leaves: what is on goes off. Once when someone sits down: the same blocks back on.
        // In between nothing is touched, so a light switched on by hand outside stays on.
        void ParkTick()
        {
            bool used = Used();
            if (_used && !used && ParkBrake && _pit != null && Managed(_pit) && _wheels.Count > 0 && !_pit.HandBrake) _pit.HandBrake = true;
            _used = used;
            if (used) _leftT = -1; else if (_leftT < 0) _leftT = _time;
            if (used || !ParkOff)
            {
                if (!_parked) return;
                for (int i = 0; i < _idle.Count; i++) if (_offIds.Contains(_idle[i].EntityId) && Managed(_idle[i])) On(_idle[i]);
                _offIds.Clear(); _parked = false; Storage = "";
                return;
            }
            if (_parked) return;
            if (_time - _leftT < ParkSec) return;
            _offIds.Clear();
            for (int i = 0; i < _idle.Count; i++)
                if (Managed(_idle[i]) && _idle[i].Enabled) { _offIds.Add(_idle[i].EntityId); _idle[i].Enabled = false; }
            _parked = true; Storage = "P" + string.Join(",", _offIds);
        }

        bool Used()
        {
            for (int i = 0; i < _seats.Count; i++) if (!_seats[i].Closed && _seats[i].IsUnderControl) return true;
            return false;
        }

        void LoadParked()   // Recompile or a loaded world while the rover stands empty
        {
            string t = Storage ?? "";
            if (!t.StartsWith("P")) return;
            _parked = true;
            var ids = t.Substring(1).Split(',');
            for (int i = 0; i < ids.Length; i++) { long id; if (long.TryParse(ids[i], out id)) _offIds.Add(id); }
        }

        // =====================================================================
        // Sun direction
        // =====================================================================

        // One panel only gives the angle between it and the sun. Every slope turns the panel another
        // way, so least squares over the last minutes gives the direction. Extra panels on the walls
        // add their own equations and make it work at once, also on flat ground.
        void SunTick()
        {
            if (_pit == null || _pit.Closed) return;
            var m = _pit.WorldMatrix;
            Vector3D up = m.Up, fw = m.Forward;
            _sideways = false;
            for (int i = 0; i < _panels.Count; i++)
                if (!_panels[i].Closed && _panels[i].IsWorking && Math.Abs(Vector3D.Dot(_panels[i].WorldMatrix.Forward, up)) < 0.99) _sideways = true;
            // MaxOutput is up to 2 s old: measure only when no panel turned meanwhile.
            bool still = Same(up, _up1) && Same(up, _up0) && (!_sideways || Same(fw, _fw1) && Same(fw, _fw0));
            _up0 = _up1; _up1 = up; _fw0 = _fw1; _fw1 = fw;
            double k = Math.Pow(0.5, 1 / (SunHalfMin * 60));
            _xx *= k; _xy *= k; _xz *= k; _yy *= k; _yz *= k; _zz *= k; _bx *= k; _by *= k; _bz *= k;
            // The same position again adds nothing new: only every 10 s.
            bool use = still && (!Same(up, _upUsed) || _sideways && !Same(fw, _fwUsed) || _time - _sunUsedT >= 10);
            _sunLit = 0; _sunEl = 0; _dark.Clear(); _sunNew = false;
            double flat = 0.9, flatR = 0, roofR = -1, rightR = -1, leftR = -1, frontR = -1, backR = -1; bool odd = false;
            Vector3D rt = m.Right;
            for (int i = 0; i < _panels.Count; i++)
            {
                var p = _panels[i];
                if (p.Closed || !p.IsWorking) continue;
                double r = Math.Min(1, p.MaxOutput / (p.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 0.16 : 0.04) * (p.BlockDefinition.SubtypeId.Contains("Corner") ? 2 : 1));
                _sunLit = Math.Max(_sunLit, r);
                // Panels are two-sided: take the outer side (roof: up, wall: away from the middle).
                Vector3D n = p.WorldMatrix.Forward;
                double nu = Vector3D.Dot(n, up);
                bool roof = Math.Abs(nu) > 0.5;
                if ((roof ? nu : Vector3D.Dot(n, p.GetPosition() - _pit.CenterOfMass)) < 0) n = -n;
                // The flattest roof panel; of equally flat ones the brightest (the other is in a shadow).
                if (Math.Abs(nu) > flat + 0.001) { flat = Math.Abs(nu); flatR = r; }
                else if (Math.Abs(nu) > flat - 0.001) flatR = Math.Max(flatR, r);
                _sunEl = Math.Asin(flatR);
                if (!use) continue;
                double nr = Vector3D.Dot(n, rt), nf = Vector3D.Dot(n, fw);
                if (nu * nu > 0.9) roofR = Math.Max(roofR, r);
                else if (nr > 0.95) rightR = Math.Max(rightR, r);
                else if (nr < -0.95) leftR = Math.Max(leftR, r);
                else if (nf > 0.95) frontR = Math.Max(frontR, r);
                else if (nf < -0.95) backR = Math.Max(backR, r);
                else odd = true;   // slanted
                if (r >= 0.05) AddSun(n, r); else if (!roof) _dark.Add(n);
            }
            // Dark panels on two opposite walls: the sun is on neither side, only ahead / behind.
            if (use && _sunLit >= 0.05)
                for (int i = 0; i < _dark.Count; i++)
                    for (int j = 0; j < _dark.Count; j++) if (Vector3D.Dot(_dark[i], _dark[j]) < -0.9) { AddSun(_dark[i], 0); break; }
            if (!_sunNew || _sunLit < 0.05) return;   // nothing new: the last direction gets older
            // Solve A s = b. The trace of the inverse grows when some direction was hardly measured:
            // a single roof panel on flat ground must not pass, whatever its output is.
            double a = _xx + SunRidge, d = _yy + SunRidge, f = _zz + SunRidge;
            double c0 = d * f - _yz * _yz, c1 = _xz * _yz - _xy * f, c2 = _xy * _yz - _xz * d;
            double e1 = a * f - _xz * _xz, e2 = _xy * _xz - a * _yz, g2 = a * d - _xy * _xy;
            double det = a * c0 + _xy * c1 + _xz * c2;
            bool sure = (c0 + e1 + g2) / det <= SunMaxTrace;
            Vector3D s = new Vector3D(c0 * _bx + c1 * _by + c2 * _bz, c1 * _bx + e1 * _by + e2 * _bz, c2 * _bx + e2 * _by + g2 * _bz) / det;
            double len = s.Length();   // 1 when the measurements agree; less in a partial shadow
            bool ok = sure && len > 0.9 && len < 1.1;
            sure = sure && len > 0.7 && len < 1.1;   // good enough to tell ahead from behind
            if (len > 0) s /= len;
            if (!odd && roofR >= 0 && rightR >= 0 && leftR >= 0)
            {
                // Roof and both sides give two components, the third one only up to its sign.
                double x = (rightR < 0.05 ? 0 : rightR) - (leftR < 0.05 ? 0 : leftR), z = Math.Sqrt(Math.Max(0, 1 - x * x - roofR * roofR));
                Vector3D q = up * roofR + rt * x;
                _sunA = Vector3D.Normalize(q + fw * z); _sunB = Vector3D.Normalize(q - fw * z);
                bool fr = frontR > 0.001, bk = backR > 0.001, wide = Apart(_sunA, _sunB);
                double da, db;
                if (fr != bk || !fr && (frontR >= 0) != (backR >= 0))
                {
                    // A front or back panel tells it at once: a lit one (even weakly) is on the sun's side, a dark one is not.
                    q = fr || !bk && backR >= 0 ? _sunA : _sunB;
                    double w = fr ? frontR : backR;
                    if ((fr || bk) && w < 0.3) s = Vector3D.Normalize(up * roofR + rt * x + fw * (fr ? w : -w));   // small: measured is more exact than z
                    else if (!ok || Vector3D.Dot(s, q) < 0.93) s = q;
                    ok = true;
                }
                else if (!fr)
                {
                    // Which one: the one that fits the measurements after a turn, else the last known direction,
                    // else the one that did not move with the rover since the last pair.
                    Vector3D last = sure ? s : _sun;
                    da = Vector3D.Dot(last, _sunA); db = Vector3D.Dot(last, _sunB);
                    bool pick = (sure || _time - _sunT < SunHoldMin * 60) && Math.Max(da, db) > 0.93 && Math.Abs(da - db) > 0.02;
                    if (!pick && _time - _refT < 120)
                    {
                        da = Math.Max(Vector3D.Dot(_sunA, _refA), Vector3D.Dot(_sunA, _refB));
                        db = Math.Max(Vector3D.Dot(_sunB, _refA), Vector3D.Dot(_sunB, _refB));
                        pick = Math.Max(da, db) > 0.985 && Math.Abs(da - db) > 0.03;
                    }
                    // Do not drop the one below the horizon: roof panels are two-sided, so on a slope the light may come from under them.
                    if (pick) { s = da > db ? _sunA : _sunB; ok = true; }
                    else if (!wide) { if (!ok) s = Vector3D.Normalize(q); ok = true; }   // both are nearly the same: straight to the side or overhead
                    else if (!ok)
                    {
                        _altT = _time;
                        if (_time - _refT > 60) { _refA = _sunA; _refB = _sunB; _refT = _time; }
                    }
                }
            }
            if (ok) _refT = -1e9;
            if (ok) { _sun = s; _sunT = _time; }
        }

        const double SunRidge = 0.003, SunMaxTrace = 60;

        void AddSun(Vector3D n, double r)
        {
            _xx += n.X * n.X; _xy += n.X * n.Y; _xz += n.X * n.Z; _yy += n.Y * n.Y; _yz += n.Y * n.Z; _zz += n.Z * n.Z;
            _bx += n.X * r; _by += n.Y * r; _bz += n.Z * r;
            _upUsed = _up1; _fwUsed = _fw1; _sunUsedT = _time; _sunNew = true;
        }

        // Do two directions differ by more than 20 deg in height or 30 deg on the compass (and are not both overhead)?
        bool Apart(Vector3D a, Vector3D b)
        {
            Vector3D g = -_pit.GetNaturalGravity();
            g = g.LengthSquared() < 0.0001 ? _pit.WorldMatrix.Up : Vector3D.Normalize(g);
            double ha = Vector3D.Dot(a, g), hb = Vector3D.Dot(b, g);
            if (ha > 0.97 && hb > 0.97) return false;
            if (Math.Abs(Elev(ha) - Elev(hb)) > 0.35) return true;
            a -= g * ha; b -= g * hb;
            double l = a.Length() * b.Length();
            return l > 0.0001 && Vector3D.Dot(a, b) / l < 0.866;
        }

        static double Elev(double h) { return Math.Asin(MathHelper.Clamp(h, -1, 1)); }

        static bool Same(Vector3D a, Vector3D b) { return Vector3D.Dot(a, b) > 0.9986; }   // within 3 deg

        void BuildText()
        {
            _sb.Clear();
            _sb.Append("MoonRover\n").Append(_missing);
            _sb.Append("Bateria ").Append(Pct(_batPct)).Append("  ").Append(Pw(_batNet, true)).Append('\n');
            _sb.Append("Slonce ").Append(Pw(_solarMW)).Append(", pobor ").Append(Pw(_useMW)).Append('\n');
            _sb.Append("Generator: ").Append(_genIgn ? "wl (tylko Ignore), automat: " : _genLit ? "wl, " : "wyl, ").Append(_genWhy).Append('\n');
            _sb.Append("O2 ").Append(Pct(_o2Fill)).Append(", H2 ").Append(Pct(_h2Fill)).Append(", lod ").Append(Kg(_iceKg)).Append('\n');
            _sb.Append("Silnik H2: ").Append(_engLit ? "wl " + Pw(_engMW) : "wyl").Append(_engIgn ? " (tylko Ignore), automat: " : ", ").Append(_engWhy).Append(", zapas ").Append(Dur(EngineMin)).Append('\n');
            _sb.Append("Zawieszenie:");
            for (int a = 0; a < _axles.Count; a++)
            {
                IMyMotorSuspension w = null;
                for (int i = 0; i < _axles[a].Count && w == null; i++) if (Rolls(_axles[a][i])) w = _axles[a][i];
                _sb.Append(a > 0 ? " / " : " ").Append(w != null ? w.Strength.ToString("0") + "%" : "brak kol");
            }
            _sb.Append(_over ? "  PRZECIAZONE" : "").Append(_ride.Length > 0 ? "  " + _ride : "").Append('\n');
            if (_parked) _sb.Append("Postoj: wylaczone bloki: ").Append(_offIds.Count).Append('\n');
            _text = _sb.ToString();
        }

        // =====================================================================
        // Cockpit HUD (sprites, no text screens)
        // =====================================================================

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40),
            CRed = new Color(255, 60, 45), CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235),
            CGray = new Color(110, 120, 125), CSteel = new Color(90, 130, 175), CBarBg = new Color(35, 40, 45), CSun = new Color(255, 180, 30);

        // Speed, roll (seen from behind), slope (seen from the right side), wheels, cargo.
        void HudDrive(IMyTextSurface s)
        {
            bool ok = _pit != null && !_pit.Closed;
            double roll = 0, pitch = 0, v = 0; bool grav = false, brake = false;
            if (ok)
            {
                v = _pit.GetShipSpeed(); brake = _pit.HandBrake;
                Vector3D g = _pit.GetNaturalGravity();
                grav = g.LengthSquared() > 0.0001;
                if (grav)
                {
                    Vector3D up = -Vector3D.Normalize(g); var m = _pit.WorldMatrix;
                    double r = Vector3D.Dot(m.Right, up), u = Vector3D.Dot(m.Up, up);
                    roll = MathHelper.ToDegrees(Math.Atan2(-r, u));    // + = leaning right
                    pitch = MathHelper.ToDegrees(Math.Asin(MathHelper.Clamp(Vector3D.Dot(m.Forward, up), -1, 1)));   // + = nose up
                }
            }
            int on = 0;
            for (int i = 0; i < _wheels.Count; i++) if (!_wheels[i].Closed && _wheels[i].IsAttached && _wheels[i].IsFunctional) on++;
            bool danger = Math.Abs(roll) > TiltMaxDeg || Math.Abs(pitch) > TiltMaxDeg;
            RectangleF w;
            var f = Frame(s, danger ? "PRZECHYL!" : brake ? "HAMULEC" : "JAZDA", danger ? CRed : brake ? CYellow : CGreen, out w);
            float h = w.Height, cw = w.Width / 2;
            Txt(f, s, (v * 3.6).ToString("0"), w.X + w.Width * 0.6f, w.Y + h * 0.18f, w.Width * 0.55f, h * 0.36f, CWhite, TextAlignment.RIGHT);
            Txt(f, s, "km/h", w.X + w.Width * 0.64f, w.Y + h * 0.23f, w.Width * 0.3f, h * 0.15f, CGray, TextAlignment.LEFT);
            if (grav)
            {
                float y = w.Y + h * 0.53f, z = Math.Min(cw * 0.62f, h * 0.36f);
                Color rc = TiltColor(roll), pc = TiltColor(pitch);
                RoverIcon(f, w.X + cw / 2, y, z, MathHelper.ToRadians(roll), rc, false);
                RoverIcon(f, w.X + cw * 1.5f, y, z, MathHelper.ToRadians(-pitch), pc, true);
                Txt(f, s, Math.Abs(roll).ToString("0") + "\u00b0", w.X + cw / 2, w.Y + h * 0.77f, cw * 0.8f, h * 0.14f, rc, TextAlignment.CENTER);
                Txt(f, s, pitch.ToString("+0;-0;0") + "\u00b0", w.X + cw * 1.5f, w.Y + h * 0.77f, cw * 0.8f, h * 0.14f, pc, TextAlignment.CENTER);
            }
            else Txt(f, s, "brak grawitacji", w.Center.X, w.Y + h * 0.6f, w.Width * 0.8f, h * 0.14f, CGray, TextAlignment.CENTER);
            Txt(f, s, "kola " + on + "/" + _wheels.Count, w.X + w.Width * 0.03f, w.Y + h * 0.92f, cw * 0.9f, h * 0.13f, on < _wheels.Count ? CRed : CWhite, TextAlignment.LEFT);
            if (_over || _cargoPct >= 0)
                Txt(f, s, _over ? "za ciezki!" : "lad. " + Pct(_cargoPct), w.Right - w.Width * 0.03f, w.Y + h * 0.92f, cw * 0.9f, h * 0.13f, _over ? CRed : _cargoPct > 0.95 ? CYellow : CWhite, TextAlignment.RIGHT);
            f.Dispose();
        }

        static Color TiltColor(double d)
        {
            d = Math.Abs(d);
            return d > TiltMaxDeg ? CRed : d > TiltWarnDeg ? CYellow : CGreen;
        }

        // Small rover, turned by rot (clockwise): from behind, or from the side with the nose to the right.
        void RoverIcon(MySpriteDrawFrame f, float cx, float cy, float z, double rot, Color c, bool side)
        {
            Part(f, "SquareSimple", cx, cy, 0, 0, z, z * 0.22f, rot, c);
            Part(f, "SquareSimple", cx, cy, side ? z * 0.12f : 0, -z * 0.2f, z * 0.45f, z * 0.2f, rot, c);
            for (int i = -1; i <= 1; i++)
                if (side) Part(f, "Circle", cx, cy, i * z * 0.36f, z * 0.2f, z * 0.28f, z * 0.28f, rot, CWhite);
                else if (i != 0) Part(f, "SquareSimple", cx, cy, i * z * 0.42f, z * 0.16f, z * 0.16f, z * 0.32f, rot, CWhite);
        }

        void Part(MySpriteDrawFrame f, string sprite, float cx, float cy, float ox, float oy, float w, float h, double rot, Color c)
        {
            float sn = (float)Math.Sin(rot), cs = (float)Math.Cos(rot);
            Box(f, sprite, cx + ox * cs - oy * sn, cy + ox * sn + oy * cs, w, h, c, rot);
        }

        void HudEnergy(IMyTextSurface s)
        {
            RectangleF v;
            bool low = _bats.Count == 0 || _batPct < LowBatPct;
            var f = Frame(s, _missing.Length > 0 ? _missing.Split('\n')[0] : low ? "MALO PRADU" : "ENERGIA", low ? CRed : CSun, out v);
            float pad = v.Width * 0.03f, h = v.Height / 4.6f, h1 = h * 1.6f;
            float ic = h * 1.4f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x;
            BatRow(f, s, ix, ic, x, w, v.Y + h1 / 2, h1);
            // Sun, engine and use on one scale.
            double sc = Math.Max(Math.Max(_solarMW, _useMW), Math.Max(_engMW, 0.05));
            float y = v.Y + h1 + h / 2;
            SunIcon(f, ix, y, h * 0.85f, CSun);
            IconBar(f, s, x, y, w, h, _solarMW / sc, CSun, Pw(_solarMW));
            y += h;
            Color ec = _engLit ? CCyan : CGray;
            Box(f, "IconHydrogen", ix, y, h * 0.8f, h * 0.8f, ec);
            IconBar(f, s, x, y, w, h, _engMW / sc, ec, _engLit ? Pw(_engMW) : "wyl");
            y += h;
            double made = _solarMW + _engMW;
            Color pc = _useMW <= made ? CGreen : _batPct > WarnBatPct ? CYellow : CRed;
            Box(f, "IconEnergy", ix, y, h * 0.8f, h * 0.8f, pc);
            IconBar(f, s, x, y, w, h, _useMW / sc, pc, Pw(_useMW));
            f.Dispose();
        }

        // Battery: icon fills up; arrow up = charging, down = draining; power and time on the right.
        void BatRow(MySpriteDrawFrame f, IMyTextSurface s, float ix, float ic, float x, float w, float y, float h1)
        {
            double net = _batNet;
            Color bc = _batPct > WarnBatPct ? CGreen : _batPct > LowBatPct ? CYellow : CRed;
            float bw = ic * 0.88f, bh = h1 * 0.55f, t = Math.Max(2f, bh * 0.1f), bx = ix - ic * 0.04f;
            Box(f, "SquareSimple", bx, y, bw, bh, CWhite);
            Box(f, "SquareSimple", bx + bw / 2 + t, y, t * 2, bh * 0.45f, CWhite);
            Box(f, "SquareSimple", bx, y, bw - 2 * t, bh - 2 * t, Color.Black);
            float fw = (bw - 4 * t) * (float)MathHelper.Clamp(_batPct, 0, 1);
            if (fw > 0.5f) Box(f, "SquareSimple", bx - bw / 2 + 2 * t + fw / 2, y, fw, bh - 4 * t, bc);
            Txt(f, s, Pct(_batPct), x, y, w * 0.32f, h1 * 0.6f, bc, TextAlignment.LEFT);
            bool idle = Math.Abs(net) < 0.0005;
            Color nc = idle ? CGray : net > 0 ? CGreen : _batPct > WarnBatPct ? CYellow : CRed;
            float al = Math.Min(h1 * 0.75f, w * 0.2f);
            if (idle) Box(f, "SquareSimple", x + w * 0.44f, y, al * 0.6f, al * 0.15f, nc);
            else Arrow(f, x + w * 0.44f, y, al, nc, net > 0 ? 0 : Math.PI);
            Txt(f, s, Pw(net, true), x + w, y - h1 * 0.2f, w * 0.42f, h1 * 0.38f, nc, TextAlignment.RIGHT);
            if (!idle)
                Txt(f, s, net > 0 ? "pelna " + Dur((1 - _batPct) * _batMax / net * 60) : "zostalo " + Dur(_batPct * _batMax / -net * 60),
                    x + w, y + h1 * 0.2f, w * 0.42f, h1 * 0.34f, CWhite, TextAlignment.RIGHT);
        }

        void HudGas(IMyTextSurface s)
        {
            RectangleF v;
            bool lowO2 = _o2Fill >= 0 && _o2Fill < WarnO2Pct, noIce = _iceKg <= 0 && _gens.Count > 0;
            var f = Frame(s, lowO2 ? "MALO TLENU" : noIce ? "BRAK LODU" : "GAZ", lowO2 ? CRed : noIce ? CYellow : CCyan, out v);
            float pad = v.Width * 0.03f, h = v.Height / 4, ic = h * 0.8f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x;
            float y = v.Y + h / 2;
            Color gc = noIce ? CRed : _genLit ? CCyan : CGray;
            GenIcon(f, ix, y, ic, gc);
            Txt(f, s, _genIgn ? "WL: tylko Ignore" : (_genLit ? "WL: " : "WYL: ") + _genWhy, x, y, w, h * 0.65f, gc == CGray ? CWhite : gc, TextAlignment.LEFT);
            y += h;
            Box(f, "IconOxygen", ix, y, ic, ic, CWhite);
            IconBar(f, s, x, y, w, h, _o2Fill, lowO2 ? CRed : _o2Fill < GenOnPct ? CYellow : CWhite, Pct(_o2Fill));
            y += h;
            Box(f, "IconHydrogen", ix, y, ic, ic, CWhite);
            IconBar(f, s, x, y, w, h, _h2Fill, NoH2 ? CRed : _h2Fill < GenOnPct ? CYellow : CCyan, Pct(_h2Fill));
            y += h;
            Color lc = noIce ? CRed : _iceKg < IceReserveKg ? CYellow : CWhite;
            Box(f, "MyObjectBuilder_Ore/Ice", ix, y, ic, ic, CWhite);
            Txt(f, s, Kg(_iceKg), x, y, w * 0.34f, h * 0.65f, lc, TextAlignment.LEFT);
            // Hydrogen engine: lit = on, red = on without H2; how long it can run at full power.
            if (_h2e.Count > 0)
            {
                bool dry = _engLit && NoH2 && _engMW < 0.001;
                Color ec = dry ? CRed : _engLit ? CGreen : CGray;
                float ex = x + w * 0.5f;
                EngIcon(f, ex, y, ic, ec, _engLit);
                Txt(f, s, dry ? "brak H2" : _engIgn ? "Ignore" : _engMaxMW <= 0 ? (_engLit ? "wl" : "wyl") : Dur(EngineMin), ex + ic * 0.65f, y, v.Right - pad - ex - ic * 0.65f, h * 0.65f, dry ? CRed : _engLit ? CGreen : CWhite, TextAlignment.LEFT);
            }
            f.Dispose();
        }

        // Left: compass from above, up = the rover's nose, the sun sits on the ring.
        // Middle: which way to turn. Right: how high the sun is.
        void HudSun(IMyTextSurface s)
        {
            RectangleF v;
            double age = _time - _sunT;
            bool dark = _sunLit < 0.05, both = _pit != null && !_pit.Closed && !(_sunLit < 0.05) && _altT > _sunT && _time - _altT < 60, known = !both && _pit != null && !_pit.Closed && age < SunHoldMin * 60, old = dark || age > 60;
            var f = Frame(s, _panels.Count == 0 ? "BRAK PANELU" : dark ? "CIEN / NOC" : "SLONCE", dark ? CGray : CSun, out v);
            float h = v.Height, d = Math.Min(h * 0.76f, v.Width * 0.3f), cy = v.Center.Y, cx = v.X + v.Width * 0.19f, mx = v.Center.X, rx = v.X + v.Width * 0.82f;
            Vector3D up = Vector3D.Zero;
            if (_pit != null && !_pit.Closed)
            {
                up = -_pit.GetNaturalGravity();
                if (up.LengthSquared() < 0.0001) up = _pit.WorldMatrix.Up;
                up = Vector3D.Normalize(up);
            }
            double sy = known ? MathHelper.Clamp(Vector3D.Dot(_sun, up), -1, 1) : Math.Sin(_sunEl), brg = 0;
            bool top = known && sy > 0.97;   // almost overhead: the side does not matter
            Color c = old ? CGray : CSun, hc = dark || known && old ? CGray : CSun;
            Box(f, "CircleHollow", cx, cy, d, d, CSteel);
            Box(f, "Triangle", cx, cy, d * 0.24f, d * 0.36f, CWhite);
            if (known && !top)
            {
                var m = _pit.WorldMatrix;
                Vector3D fw = m.Forward - up * Vector3D.Dot(m.Forward, up), rt = Vector3D.Cross(fw, up);
                brg = Math.Atan2(Vector3D.Dot(_sun, rt), Vector3D.Dot(_sun, fw));   // + = to the right
                SunIcon(f, cx + (float)Math.Sin(brg) * d / 2, cy - (float)Math.Cos(brg) * d / 2, d * 0.34f, c);
                double deg = MathHelper.ToDegrees(brg);
                Color ac = old ? CGray : Math.Abs(deg) <= 15 ? CGreen : CSun;
                Arrow(f, mx, cy - h * 0.14f, h * 0.42f, ac, brg);
                Txt(f, s, Math.Abs(deg).ToString("0") + "\u00b0", mx, cy + h * 0.3f, v.Width * 0.24f, h * 0.24f, ac, TextAlignment.CENTER);
            }
            else if (top) { SunIcon(f, mx, cy - h * 0.14f, h * 0.42f, c); Txt(f, s, "zenit", mx, cy + h * 0.3f, v.Width * 0.24f, h * 0.24f, c, TextAlignment.CENTER); }
            else if (both)
            {
                // Ahead or behind: both places, the first turn tells which one.
                var m = _pit.WorldMatrix;
                Vector3D fw = m.Forward - up * Vector3D.Dot(m.Forward, up), rt = Vector3D.Cross(fw, up);
                for (int i = 0; i < 2; i++)
                {
                    Vector3D a = i == 0 ? _sunA : _sunB;
                    double b = Math.Atan2(Vector3D.Dot(a, rt), Vector3D.Dot(a, fw));
                    SunIcon(f, cx + (float)Math.Sin(b) * d / 2, cy - (float)Math.Cos(b) * d / 2, d * 0.28f, CSun);
                }
                Txt(f, s, "?", mx, cy - h * 0.12f, v.Width * 0.24f, h * 0.45f, CSun, TextAlignment.CENTER);
                Txt(f, s, "skrec", mx, cy + h * 0.3f, v.Width * 0.24f, h * 0.24f, CWhite, TextAlignment.CENTER);
            }
            else Txt(f, s, "?", mx, cy, v.Width * 0.24f, h * 0.55f, CGray, TextAlignment.CENTER);   // needs slopes or wall panels
            // Height above the horizon: the sun on a quarter circle.
            double el = Math.Asin(Math.Max(0, sy)), el2 = el;
            if (both) { el = Elev(Vector3D.Dot(_sunA, up)); el2 = Elev(Vector3D.Dot(_sunB, up)); if (el < el2) { double t = el; el = el2; el2 = t; } }   // el: the higher one
            bool two = el - el2 > (el2 < 0 && el >= 0 ? 0.035 : 0.17);   // on a slope the two places differ in height too
            float q = Math.Min(h * 0.5f, v.Width * 0.22f), qx = rx - q / 2, qy = cy + h * 0.13f;
            Box(f, "SquareSimple", rx, qy, q * 1.25f, Math.Max(2f, h * 0.025f), CSteel);
            for (int i = 1; i <= 5; i++) { double a = Math.PI / 12 * i; Box(f, "Circle", qx + (float)Math.Cos(a) * q, qy - (float)Math.Sin(a) * q, h * 0.03f, h * 0.03f, CSteel); }
            if (!dark || known)
            {
                if (el >= 0) SunIcon(f, qx + (float)Math.Cos(el) * q, qy - (float)Math.Sin(el) * q, h * 0.24f, hc);
                if (two && el2 >= 0) SunIcon(f, qx + (float)Math.Cos(el2) * q, qy - (float)Math.Sin(el2) * q, h * 0.24f, hc);
                Txt(f, s, two ? MathHelper.ToDegrees(el2).ToString("0") + "/" + MathHelper.ToDegrees(el).ToString("0") + "\u00b0" : MathHelper.ToDegrees((el + el2) / 2).ToString("0") + "\u00b0", rx, cy + h * 0.3f, v.Width * 0.24f, h * 0.24f, hc, TextAlignment.CENTER);
            }
            f.Dispose();
        }

        // ---- drawing helpers ----

        // Title strip on the top 20 %; view = the rest of the visible screen.
        MySpriteDrawFrame Frame(IMyTextSurface s, string title, Color bg, out RectangleF view)
        {
            view = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = s.DrawFrame();
            // SE bug: clients can lose sprites until the list changes. An extra empty sprite every
            // other 3 s shifts every index, so the game resends the whole frame.
            if (_run / 18 % 2 == 1) f.Add(new MySprite());
            float hh = view.Height * 0.2f;
            Box(f, "SquareSimple", view.Center.X, view.Y + hh / 2, view.Width * 0.98f, hh * 0.9f, bg);
            Txt(f, s, title, view.X + view.Width * 0.04f, view.Y + hh / 2, view.Width * 0.9f, hh * 0.75f, Color.Black, TextAlignment.LEFT);
            view = new RectangleF(view.X, view.Y + hh, view.Width, view.Height - hh);
            return f;
        }

        // Text fitted into maxW x maxH, vertically centered on cy.
        void Txt(MySpriteDrawFrame f, IMyTextSurface s, string t, float x, float cy, float maxW, float maxH, Color c, TextAlignment a)
        {
            _hb.Clear(); _hb.Append(t);
            Vector2 one = s.MeasureStringInPixels(_hb, "White", 1f);
            if (one.X <= 0 || one.Y <= 0 || maxW <= 0) return;
            float sc = Math.Min(maxW / one.X, maxH / one.Y);
            f.Add(new MySprite(SpriteType.TEXT, t, new Vector2(x, cy - one.Y * sc / 2), null, c, "White", a, sc));
        }

        void Box(MySpriteDrawFrame f, string sprite, float cx, float cy, float w, float h, Color c, double rot = 0)
        {
            f.Add(new MySprite(SpriteType.TEXTURE, sprite, new Vector2(cx, cy), new Vector2(w, h), c, null, TextAlignment.CENTER, (float)rot));
        }

        // Bar with the value on the right.
        void IconBar(MySpriteDrawFrame f, IMyTextSurface s, float x, float cy, float w, float h, double ratio, Color c, string text)
        {
            float bw = w * 0.56f, bh = h * 0.5f, r = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            Box(f, "SquareSimple", x + bw / 2, cy, bw, bh, CBarBg);
            if (r > 0.5f) Box(f, "SquareSimple", x + r / 2, cy, r, bh, c);
            Txt(f, s, text, x + w, cy, w * 0.41f, h * 0.7f, c, TextAlignment.RIGHT);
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

        // Gas generator: box with bubbles and a pipe; color = on / off / no ice.
        void GenIcon(MySpriteDrawFrame f, float cx, float cy, float sz, Color c)
        {
            Box(f, "SquareSimple", cx, cy + sz * 0.1f, sz * 0.8f, sz * 0.7f, c);
            Box(f, "SquareSimple", cx, cy + sz * 0.1f, sz * 0.64f, sz * 0.54f, Color.Black);
            Box(f, "Circle", cx - sz * 0.13f, cy + sz * 0.2f, sz * 0.2f, sz * 0.2f, c);
            Box(f, "Circle", cx + sz * 0.12f, cy + sz * 0.05f, sz * 0.14f, sz * 0.14f, c);
            Box(f, "SquareSimple", cx + sz * 0.2f, cy - sz * 0.3f, sz * 0.12f, sz * 0.2f, c);
        }

        // Hydrogen engine: block with a lightning bolt; filled when it runs.
        void EngIcon(MySpriteDrawFrame f, float cx, float cy, float sz, Color c, bool on)
        {
            Box(f, "SquareSimple", cx, cy, sz * 0.9f, sz * 0.8f, c);
            if (!on) Box(f, "SquareSimple", cx, cy, sz * 0.76f, sz * 0.66f, Color.Black);
            Box(f, "IconEnergy", cx, cy, sz * 0.62f, sz * 0.62f, on ? Color.Black : c);
        }

        static string Pct(double r) { return r < 0 ? "-" : (r * 100).ToString("0") + "%"; }

        static string Kg(double kg) { return kg >= 1000 ? (kg / 1000).ToString("0.0") + " t" : kg.ToString("0") + " kg"; }

        // Power as text: below 1000 kW in kW, from there in MW.
        static string Pw(double mw, bool sign = false)
        {
            return Math.Abs(mw) >= 0.9995 ? mw.ToString(sign ? "+0.0;-0.0" : "0.0") + " MW" : (mw * 1000).ToString(sign ? "+0;-0;0" : "0") + " kW";
        }

        static string Dur(double min) { return min >= 6000 ? ">99h" : min >= 120 ? (min / 60).ToString("0.0") + "h" : Math.Max(0, min).ToString("0") + "min"; }

        //Copy to here
    }
}
