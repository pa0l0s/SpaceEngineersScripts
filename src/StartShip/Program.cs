using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public class Program : MyGridProgram
    {
        /// Copy code from here

        // StartShip - by Paolo
        // Space ship helper: turns the solar panels to the sun with the gyro, shows the stopping
        // distance and supplies on the cockpit screens, runs the O2/H2 generator,
        // fills the cabin with oxygen when the pilot sits down and empties it when they stand up.
        // Never touches the thrusters. Manual: src/StartShip/README.md. Paste-ready copy: tools/pbmin.py.
        // Arguments: slonce (on / off), gora (on / off, always the top of the ship to the sun), odwroc (the sun is under the belly: turn over), stop, refresh.

        // ------- CONFIG -------
        const double SunDelay = 5;             // s after the pilot's last input before the ship turns to the sun
        const double TurnRate = 0.25;          // rad/s, fastest turn to the sun
        static readonly double GyroAccel = 0.6; // rad/s2: gyro power follows the mass so that the ship speeds up its turns this hard, by hand too; more = sharper, 0 = the power is left alone
        const double ProbeDeg = 25;            // tilt of the test turns that find the sun
        const double SunRetrySec = 120;        // in a shadow: try again after this long (then 2x, up to 10 min)
        static readonly bool GyroControl = true; // switches the gyros on when the ship is free or somebody sits at the controls, and takes off Override set by hand; Ignore in the name keeps a gyro out
        const double AttitudeSign = -1;        // SE gyro override polarity; 1 if the ship turns away
        const double GravityLimit = 0.05;      // m/s2: in more natural gravity than this the ship is never turned
        static readonly bool GenControl = true; // O2/H2 generator: on when a tank type is below GenOnPct and there is ice, off when full
        const double GenOnPct = 0.30, GenOffPct = 0.98;
        const double GenMinBat = 0.15;         // battery below this: generator off, unless O2 is below O2Alarm
        static readonly bool ReactorControl = true; // reactors: on when the solar panels give less than the ship uses and the batteries are below ReactorOn, off at ReactorOff or when the panels are enough again
        const double ReactorOn = 0.40, ReactorOff = 0.70;
        const double H2Alarm = 0.15, O2Alarm = 0.15, BatAlarm = 0.20;
        const double StopReserve = 1.5;        // alarm when H2 is below the need for a full stop x this
        static readonly bool CabinControl = true; // pilot sits down: doors close, then air vents fill the cabin; stands up: vents pump the oxygen out
        const double CabinDelay = 2;           // s after standing up before the oxygen is pumped out
        static readonly bool BottleControl = true; // H2 / O2 bottles from the containers go to the tanks and wait there full; Recompile and refresh turn on Auto-Refill in the tanks
        static readonly bool AwayControl = true; // nobody in the seats and in the sensor: lights, ore detectors, LCD panels and the kitchen off, top to the sun; undone when somebody comes back
        const double AwayDelay = 30;           // s without anybody before that
        const double EcoOff = 0.20, EcoOn = 0.40; // nobody aboard: refineries and assemblers work on; without uranium in the reactor they stop at this battery level and start again at EcoOn
        static readonly bool AwayFlee = true;  // nobody aboard: AI Move blocks on, so that the AI Defensive block can fly the ship away from enemies; off when somebody comes back
        const double SensorMargin = 2.5;       // m: people this close to the ship count as aboard
        static readonly bool NearControl = true; // no turning to the sun while a small ship flies near (a miner that wants to dock)
        const double NearMargin = 20;          // m around the ship; Recompile and refresh set the range of the sensor to this
        const double NearSec = 120;            // s without a move: that ship is parked, turn again
        static readonly bool DronePort = true; // welder drone: gives it a free connector by itself and does not turn the ship while it docks; Ignore in the name keeps a connector out
        const string DroneChannel = "PaoloWelder";   // the same text as Channel in the script of the drone
        static readonly bool DockPort = true;  // other ships: each one that asks on DockChannel gets a free connector too (docs/dock-protocol.md)
        const string DockChannel = "PaoloDock";
        const float DroneRange = 2000;         // m, the antenna gets at least this range when there is a port for the drone
        static readonly bool StockControl = true; // assemblers with an empty queue make the components that are missing most, as far as the ingots go
        // One set of components. The ship keeps as many sets as fit into StockShare of its cargo containers, StockSets at most (one set = 2.4 m3, 4.5 t, so 22 t at most). 0 or removed = not made.
        const string StockList = "SteelPlate=100, InteriorPlate=40, Construction=60, SmallTube=20, LargeTube=10, MetalGrid=20, Motor=15, Computer=30, Display=5, BulletproofGlass=10, Girder=10, PowerCell=10, SolarCell=8, Detector=2, RadioCommunication=2, Thrust=0, Medical=0, Superconductor=0, Reactor=20, GravityGenerator=0, Explosives=0";
        static readonly bool UnloadControl = true; // products of refineries and assemblers, and ingots made by survival kits, go to the containers, so that they never fill up: once a minute, from half full every 10 s
        const double StockSets = 5, StockShare = 0.10;
        // Cockpit screen for each view, -1 = none (OpenCockpitLarge: 0 middle, 1 top left, 2 top right, 3 bottom left, 4 bottom right)
        const int ScrFlight = 0, ScrEnergy = 1, ScrSun = 2, ScrGas = 4, ScrFarm = 3;
        // Slow screens, drawn once per SlowSec to spare the server; a new alarm shows at once. The cockpit is slow too while nobody sits in it.
        static readonly bool PbScreen = true;      // big screen of this programmable block: state of the ship and its damaged blocks
        static readonly bool KitchenScreen = true; // food processor: the pantry
        static readonly bool KitScreen = true;     // survival kit: supplies of the ship
        const int SlowSec = 30;
        const string IgnoreTag = "Ignore";     // generators, reactors, gyros, doors, air vents, tanks, sensors, machines, lights, AI Move blocks, survival kit screens and the bottles of containers with this in the name are left alone
        // ----------------------

        enum Sm { Resume, Probe, Go, Hold, Wait }

        IMyShipController _pit;
        readonly List<IMyShipController> _ctrl = new List<IMyShipController>();
        readonly List<IMySolarPanel> _panels = new List<IMySolarPanel>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyPowerProducer> _prod = new List<IMyPowerProducer>();   // every producer but batteries
        readonly List<IMyReactor> _reacs = new List<IMyReactor>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
        readonly List<IMyLandingGear> _gears = new List<IMyLandingGear>();
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();
        readonly List<IMyDoor> _doors = new List<IMyDoor>();
        readonly List<IMyAirVent> _vents = new List<IMyAirVent>();
        readonly List<IMyOxygenFarm> _farms = new List<IMyOxygenFarm>();
        readonly List<IMySolarFoodGenerator> _algae = new List<IMySolarFoodGenerator>();
        readonly List<IMyTerminalBlock> _algaeB = new List<IMyTerminalBlock>();
        readonly HashSet<IMyCubeGrid> _grids = new HashSet<IMyCubeGrid>();   // the ship with everything on its pistons, rotors and hinges
        readonly List<IMySensorBlock> _sens = new List<IMySensorBlock>();
        readonly List<IMyFunctionalBlock> _idle = new List<IMyFunctionalBlock>();   // not needed when nobody is aboard
        readonly List<IMyAssembler> _asms = new List<IMyAssembler>();   // without the survival kit and the food processor
        readonly List<IMyRefinery> _refs = new List<IMyRefinery>();
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<IMyDefensiveCombatBlock> _defs = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyTerminalBlock> _kitchens = new List<IMyTerminalBlock>();
        readonly List<IMyTerminalBlock> _kits = new List<IMyTerminalBlock>();
        readonly List<IMyTerminalBlock> _inv = new List<IMyTerminalBlock>();
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly List<string> _alarms = new List<string>();
        readonly StringBuilder _sb = new StringBuilder(), _hb = new StringBuilder();
        string _missing = "", _text = "";
        int _run;
        double _time, _lookT;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            Refresh(); AutoRefill(); SensorSetup();
            _hold = true; FreeGyros();   // recompiled in the middle of a turn: hand the gyro back for sure
            var p = (Storage ?? "").Split(';');
            double x, y, z, a;
            if (p.Length >= 5 && double.TryParse(p[1], out x) && double.TryParse(p[2], out y) && double.TryParse(p[3], out z) && double.TryParse(p[4], out a))
            {
                _on = p[0] == "1";
                Vector3D s = new Vector3D(x, y, z);
                if (s.LengthSquared() > 0.5 && a > 0) { _sun = Vector3D.Normalize(s); _full = a; _known = true; }
                if (p.Length >= 6 && double.TryParse(p[5], out a) && a > 0) _max = a;
                if (p.Length >= 10 && double.TryParse(p[7], out x) && double.TryParse(p[8], out y) && double.TryParse(p[9], out z)) { _top = p[6] == "1"; _side = new Vector3D(x, y, z); }
            }
            if (p.Length >= 13)   // blocks switched off by the script must come back on even after a restart
            {
                _away = p[10] == "1"; _sunWas = p[11];
                foreach (var s in p[12].Split(',')) { long id; if (long.TryParse(s, out id)) _offIds.Add(id); }
            }
            if (p.Length >= 14) foreach (var s in p[13].Split(',')) { long id; if (long.TryParse(s, out id)) _moveIds.Add(id); }
            _poor = p.Length >= 15 && p[14] == "1";
        }

        public void Save()
        {
            Storage = (_on ? "1" : "0") + ";" + _sun.X + ";" + _sun.Y + ";" + _sun.Z + ";" + _full + ";" + _max
                + ";" + (_top ? "1" : "0") + ";" + _side.X + ";" + _side.Y + ";" + _side.Z
                + ";" + (_away ? "1" : "0") + ";" + _sunWas + ";" + string.Join(",", _offIds) + ";" + string.Join(",", _moveIds) + ";" + (_poor ? "1" : "0");
        }

        public void Main(string arg, UpdateType u)
        {
            // An error stops the PB: it must not leave the gyro overridden, the pilot could not steer.
            try { Run(arg); }
            catch (Exception) { FreeGyros(); throw; }
        }

        void Run(string arg)
        {
            _run++;
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            arg = (arg ?? "").Trim().ToLowerInvariant();
            if (arg.Length > 0) Command(arg);
            // A lost cockpit / panel / gyro: look for a new one every 30 s, not every run.
            if (_missing.Length == 0 && (_run % 12 == 0) && KeyBlockGone()) { FreeGyros(); Refresh(); }
            else if (_missing.Length > 0 && _time - _lookT > 30) Refresh();

            bool slow = _run % 6 == 0 || _text.Length == 0;
            if (slow) { AwayTick(); FleeTick(); }   // before AimTick: it may change the sun mode
            DroneTick();
            if (_on) AimTick();
            if (CabinControl) CabinTick();

            if (slow) { AlgaeTick(); Measure(); ReactorTick(); EcoTick(); GyroCheck(); GyroTick(); GenTick(); Alarms(); Draw(); BuildText(); }
            else if (arg.Length > 0) BuildText();   // answer at once: a second "gora" would switch it off again
            Echo(_text);
            if (DronePort) Echo("Port drona: " + DroneText());
            if (DockPort && _docks.Count > 0) Echo(DockText());
            Echo("Runtime " + Runtime.LastRunTimeMs.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount);
        }

        string _cmd = "";   // last command, shown in the PB panel: tells whether it arrived

        void Command(string arg)
        {
            arg = arg.Replace('\u00f3', 'o').Replace('\u0142', 'l').Replace('\u0144', 'n').Replace('\u00f1', 'n').Replace('\u0107', 'c');   // typed with Polish letters
            _cmd = arg;
            bool top = arg == "gora", flip = arg == "odwroc";
            if (top || flip || arg == "slonce" || arg == "stop") _sunWas = "";   // the pilot's choice stays when somebody comes back
            if (flip && _pit != null && !_pit.Closed) _side = -_pit.WorldMatrix.Up;   // the pilot sees it: the sun is under the belly now. Only the half of the sky counts, so it works before the sun is found too
            if (flip || (top || arg == "slonce") && !(_on && _top == top)) { _on = true; _top = top || flip; _quiet = -1e9; FreeGyros(); NewSearch(); }
            else if (top || arg == "slonce" || arg == "stop") { _on = false; _hold = true; FreeGyros(); _sunMsg = ""; }
            else if (arg == "refresh") { FreeGyros(); Refresh(); AutoRefill(); SensorSetup(); NewSearch(); }
            else _cmd += " - nie znam";
        }

        bool KeyBlockGone()
        {
            if (_pit == null || _pit.Closed) return true;
            for (int i = 0; i < _panels.Count; i++) if (_panels[i].Closed) return true;
            for (int i = 0; i < _gyros.Count; i++) if (_gyros[i].Closed) return true;
            return false;
        }

        void Refresh()
        {
            _lookT = _time; _dockT = -1e9; _missing = ""; _pit = null; _iceT = -1e9;
            _ctrl.Clear(); _panels.Clear(); _gyros.Clear(); _thr.Clear(); _bats.Clear(); _prod.Clear(); _reacs.Clear(); _tanks.Clear(); _gens.Clear();
            _gears.Clear(); _cons.Clear(); _doors.Clear(); _vents.Clear(); _farms.Clear(); _algae.Clear(); _algaeB.Clear(); _algLeft.Clear(); _algFrom.Clear(); _sens.Clear(); _idle.Clear(); _kits.Clear(); _kitchens.Clear(); _redraw = true; _moves.Clear(); _defs.Clear(); _asms.Clear(); _refs.Clear(); _grids.Clear(); _mech.Clear(); _grids.Add(Me.CubeGrid); _inv.Clear(); _tmp.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            int best = -1;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                bool mine = !b.CustomName.Contains(IgnoreTag);
                if (b.CubeGrid != null) _grids.Add(b.CubeGrid);
                var mb = b as IMyMechanicalConnectionBlock; if (mb != null) _mech.Add(mb); if (mb != null && mb.TopGrid != null) _grids.Add(mb.TopGrid);   // may have no block with a terminal
                if (b.HasInventory) _inv.Add(b);
                var se = b as IMySensorBlock; if (se != null) { if (mine) _sens.Add(se); continue; }
                if ((b.BlockDefinition.TypeIdString + b.BlockDefinition.SubtypeId).Contains("SurvivalKit")) { if (mine) _kits.Add(b); continue; }   // an assembler too, but never switched off
                if (b is IMyAssembler || b is IMyRefinery || b is IMyLightingBlock || b is IMyOreDetector || b is IMyTextPanel)
                {
                    _idle.Add((IMyFunctionalBlock)b);
                    var rf = b as IMyRefinery; if (rf != null) _refs.Add(rf);
                    var am = b as IMyAssembler;
                    if (b.BlockDefinition.SubtypeId.Contains("FoodProcessor")) _kitchens.Add(b); else if (am != null) _asms.Add(am);
                    continue;
                }
                var mv = b as IMyFlightMovementBlock; if (mv != null) { _moves.Add(mv); continue; }
                var df = b as IMyDefensiveCombatBlock; if (df != null) { _defs.Add(df); continue; }
                var c = b as IMyShipController;
                if (c != null)
                {
                    _ctrl.Add(c);
                    var sp = b as IMyTextSurfaceProvider;   // the seat with the most screens
                    int n = (sp != null ? sp.SurfaceCount : 0) + (c.IsMainCockpit ? 100 : 0);
                    if (n > best) { best = n; _pit = c; }
                    continue;
                }
                var pn = b as IMySolarPanel; if (pn != null) _panels.Add(pn);
                var bat = b as IMyBatteryBlock; if (bat != null) { _bats.Add(bat); continue; }
                var pr = b as IMyPowerProducer; if (pr != null) { _prod.Add(pr); var re = b as IMyReactor; if (re != null) _reacs.Add(re); continue; }
                var gy = b as IMyGyro; if (gy != null) { if (mine) _gyros.Add(gy); continue; }
                var th = b as IMyThrust; if (th != null) { _thr.Add(th); continue; }
                var tk = b as IMyGasTank; if (tk != null) { _tanks.Add(tk); continue; }
                var gn = b as IMyGasGenerator; if (gn != null) { if (mine) _gens.Add(gn); continue; }
                var lg = b as IMyLandingGear; if (lg != null) { _gears.Add(lg); continue; }
                var cn = b as IMyShipConnector; if (cn != null) { _cons.Add(cn); continue; }
                var dr = b as IMyDoor; if (dr != null) { if (mine) _doors.Add(dr); continue; }
                var av = b as IMyAirVent; if (av != null) { if (mine) _vents.Add(av); continue; }
                var of = b as IMyOxygenFarm; if (of != null) { _farms.Add(of); continue; }
                IMySolarFoodGenerator fg;
                if (b is IMyFunctionalBlock && b.Components != null && b.Components.TryGet<IMySolarFoodGenerator>(out fg) && fg != null) { _algae.Add(fg); _algaeB.Add(b); }
            }
            _toShut.RemoveAll(d => !_doors.Contains(d));   // renamed to Ignore, or gone
            if (DronePort || DockPort) DroneRadio();      // at once: with a weak antenna it would never hear the first ship
            if (_pit == null) _missing += "brak kokpitu\n";
            if (_panels.Count == 0) _missing += "brak paneli\n";
            if (_gyros.Count == 0) _missing += "brak zyroskopu\n";
        }

        // =====================================================================
        // Sun: all panels look the same way, so they only tell the ANGLE to the sun. Four test
        // attitudes give the direction (least squares), then one turn puts the panels at it.
        // Panels are two-sided: the sun may be on either side, the nearer one is used.
        // =====================================================================

        bool _on, _hold, _known;
        bool _top;           // the top of the ship, not just the nearer side, goes to the sun
        Vector3D _side;      // roughly the true direction to the sun (picks s or -s); zero = not known yet. The panels cannot tell it from the opposite one
        Sm _st;
        Vector3D _sun, _tgt, _stillN;
        double _full = 1;          // panel output / rated when they look straight at the sun (server settings may change it)
        double _quiet = -1e9, _stillT, _goT, _waitT, _waitSec = SunRetrySec, _lowT = -1;
        double _max = 1, _bestR;   // most light a search ended with; best of the current search
        Vector3D _bestN;
        bool _back;   // returning to the brightest attitude of the search
        int _step, _fails, _extra;
        string _sunMsg = "";
        readonly Vector3D[] _pn = new Vector3D[4];   // test attitudes, then measured normals
        readonly double[] _pr = new double[4];

        IMySolarPanel Panel()
        {
            for (int i = 0; i < _panels.Count; i++) if (Ours(_panels[i]) && _panels[i].IsFunctional) return _panels[i];
            return null;
        }

        // Output of the brightest panel looking along n, relative to its rated power.
        double Light(Vector3D n)
        {
            double r = 0;
            for (int i = 0; i < _panels.Count; i++)
            {
                var p = _panels[i];
                if (!Ours(p) || !p.IsFunctional || Math.Abs(Vector3D.Dot(p.WorldMatrix.Forward, n)) < 0.99) continue;
                r = Math.Max(r, p.MaxOutput / RatedMW(p));
            }
            return r;
        }

        static double RatedMW(IMySolarPanel p)
        {
            double mw = p.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 0.16 : 0.04;
            return p.BlockDefinition.SubtypeId.Contains("Corner") ? mw / 2 : mw;
        }

        // Why the ship must not be turned now; "" = it may.
        string Blocked()
        {
            if (_pit == null || _pit.Closed) return "brak kokpitu";
            if (Panel() == null) return "brak paneli";
            bool gyro = false;
            for (int i = 0; i < _gyros.Count; i++) if (Ours(_gyros[i]) && _gyros[i].IsWorking) gyro = true;
            if (!gyro) return "brak zyroskopu";
            if (_pit.GetNaturalGravity().Length() > GravityLimit) return "grawitacja";
            if (Fleeing()) return "leci blok AI";
            string h = Held();
            return h.Length > 0 || !_near && !DroneStays() ? h : "podlatuje maly statek";
        }

        // What holds the ship in place, "" = it is free.
        string Held()
        {
            for (int i = 0; i < _gears.Count; i++) if (Ours(_gears[i]) && _gears[i].IsLocked) return "podwozie trzyma";
            return Docked();
        }

        readonly List<IMyShipConnector> _ocons = new List<IMyShipConnector>();   // on the docked ships
        readonly List<IMyLandingGear> _ogears = new List<IMyLandingGear>();
        double _dockT = -1e9;

        // A small ship docked to this large one (a miner) turns along with it, unless something else holds that ship.
        // A station, another large ship or a ship the script cannot look into: no turning.
        string Docked()
        {
            bool any = false;
            for (int i = 0; i < _cons.Count; i++) if (Ours(_cons[i]) && _cons[i].Status == MyShipConnectorStatus.Connected) any = true;
            if (!any) { _dockT = -1e9; return ""; }
            if (_time - _dockT > 5)
            {
                _dockT = _time;
                GridTerminalSystem.GetBlocksOfType(_ocons, b => !b.IsSameConstructAs(Me));
                GridTerminalSystem.GetBlocksOfType(_ogears, b => !b.IsSameConstructAs(Me));
            }
            for (int i = 0; i < _cons.Count; i++)
            {
                if (!Ours(_cons[i]) || _cons[i].Status != MyShipConnectorStatus.Connected) continue;
                var o = _cons[i].OtherConnector;
                if (!Small(o) || !_ocons.Contains(o)) return "zadokowany";
            }
            for (int i = 0; i < _ocons.Count; i++)
            {
                var c = _ocons[i];
                if (c.Closed || c.Status != MyShipConnectorStatus.Connected) continue;
                var o = c.OtherConnector;
                if (!Small(c) || o == null || !o.IsSameConstructAs(Me)) return "maly statek tez zadokowany";
            }
            for (int i = 0; i < _ogears.Count; i++) if (!_ogears[i].Closed && _ogears[i].IsLocked) return "podwozie malego statku trzyma";
            return "";
        }

        bool Small(IMyShipConnector o)
        {
            return o != null && !o.CubeGrid.IsStatic && o.CubeGrid.GridSizeEnum == MyCubeSize.Small && Me.CubeGrid.GridSizeEnum == MyCubeSize.Large;
        }

        bool PilotInput()
        {
            for (int i = 0; i < _ctrl.Count; i++)
            {
                var c = _ctrl[i];
                if (c.Closed || !c.IsUnderControl) continue;
                if (c.RotationIndicator.LengthSquared() > 1e-4 || Math.Abs(c.RollIndicator) > 0.01 || c.MoveIndicator.LengthSquared() > 1e-4) return true;
            }
            return false;
        }

        // Forget the unfinished search (not the known sun direction).
        void NewSearch()
        {
            _st = Sm.Resume; _fails = _extra = 0; _bestR = 0; _back = false; _waitSec = SunRetrySec; _stillT = _time;
        }

        void AimTick()
        {
            string why = Blocked();
            bool input = why.Length == 0 && PilotInput();
            if (why.Length > 0 || input) { _quiet = _time; NewSearch(); }
            if (why.Length > 0 || input || _time - _quiet < SunDelay)
            {
                FreeGyros();
                _sunMsg = why.Length > 0 ? why : "sterujesz Ty";
                return;
            }
            Vector3D n = Panel().WorldMatrix.Forward;
            if (_stillN == Vector3D.Zero || Angle(n, _stillN) > 0.01) { _stillN = n; _stillT = _time; }
            // The game updates a panel every 1.7 s: measure only after the ship stood still longer than that.
            bool still = _time - _stillT > 2.5;

            switch (_st)
            {
                case Sm.Resume:
                    _sunMsg = "start";
                    if (_known) Go(_sun, n); else StartProbe(n);
                    break;
                case Sm.Probe:
                    _sunMsg = "szukam " + (_step + 1) + "/4";
                    if (TooLong()) break;
                    if (Turn(n, _pn[_step]) > 0.03 || !still) break;
                    _pn[_step] = n; _pr[_step] = Light(n);
                    _goT = _time;
                    if (++_step >= 4) Solve(n);
                    break;
                case Sm.Go:
                    _sunMsg = "obracam";
                    if (TooLong()) break;
                    if (Turn(n, _tgt) > 0.03 || !still) break;
                    Arrived(n);
                    break;
                case Sm.Hold:
                    // Override off: the gyros brake any rotation by themselves and the pilot can steer at once.
                    _sunMsg = _top ? "gora do slonca" : "na sloncu";
                    if (Angle(n, _tgt) > 0.05) { Go(_tgt, n); break; }
                    if (Light(n) >= _full * 0.92) _lowT = -1;
                    else if (_lowT < 0) _lowT = _time;
                    else if (_time - _lowT > 5) StartProbe(n);   // the sun moved, or something throws a shadow
                    break;
                case Sm.Wait:
                    _sunMsg = _waitWhy + ", proba za " + Math.Max(0, _waitT - _time).ToString("0") + " s";
                    if (_time >= _waitT) { _fails = _extra = 0; _bestR = 0; _back = false; _st = Sm.Resume; }
                    break;
            }
        }

        // The panels look where the sun should be: does the output agree?
        void Arrived(Vector3D n)
        {
            double r = Light(n);
            if (_back) { Settle(n, r); return; }
            bool exact = Math.Abs(r - _full) <= _full * 0.015;
            if (!exact && (_fails < 2 || r < _full * 0.9)) { Retry(n, n); return; }   // measure again from here, closer to the sun
            // Much less than these panels can give: the direction may be a trick of a shadow.
            // Search from two other sides too, then keep the brightest one.
            if (r > _bestR) { _bestR = r; _bestN = n; }
            if (_bestR < _max * 0.8 && _extra < 2)
            {
                _extra++; _fails = 0;
                Vector3D a = Vector3D.CalculatePerpendicularVector(n);
                StartProbe(_extra == 1 ? a : Vector3D.Cross(n, a));
                return;
            }
            if (r < _bestR * 0.95) { Back(n); return; }   // once, then take what there is
            Settle(n, r);
        }

        void Back(Vector3D n) { _back = true; _sun = _bestN; _full = _bestR; _fails = 2; Go(_sun, n); }

        // No sun found. When an earlier try of this search did find some, return there and measure again.
        void Dark(Vector3D n) { if (_bestR > 0 && !_back) Back(n); else WaitFor("cien"); }

        void Settle(Vector3D n, double r)
        {
            if (r < 0.02) { WaitFor("cien"); return; }
            // First time: assume the lit side is the top one (odwroc corrects it). Then follow the sun; a dim spot may be a false direction.
            Vector3D up = _pit.WorldMatrix.Up;
            if (_side == Vector3D.Zero) { if (_top) _side = Vector3D.Dot(n, up) < 0 ? -n : n; }
            else if (r >= _max * 0.8) _side = Vector3D.Dot(n, _side) < 0 ? -n : n;
            _max = Math.Max(_bestR, r); _full = r; _sun = n; _bestR = 0; _extra = 0; _back = false;
            _st = Sm.Hold; _fails = 0; _waitSec = SunRetrySec; _lowT = -1; FreeGyros();
        }

        // s or -s: where the panels should look. The nearer one, or the one that puts the top of the ship to the sun.
        Vector3D Want(Vector3D s, Vector3D n)
        {
            double d = _top && _side != Vector3D.Zero ? Vector3D.Dot(s, _side) * Vector3D.Dot(n, _pit.WorldMatrix.Up) : Vector3D.Dot(s, n);
            return d < 0 ? -s : s;
        }

        void Go(Vector3D s, Vector3D n)
        {
            _tgt = Want(s, n);
            _goT = _time; _st = Sm.Go;
        }

        void StartProbe(Vector3D n)
        {
            Vector3D a = Vector3D.CalculatePerpendicularVector(n), b = Vector3D.Cross(n, a);
            double c = Math.Cos(MathHelper.ToRadians(ProbeDeg)), s = Math.Sin(MathHelper.ToRadians(ProbeDeg));
            _pn[0] = n;
            for (int i = 0; i < 3; i++)   // three tilts, 120 deg apart
            {
                double w = Math.PI * 2 / 3 * i;
                _pn[i + 1] = n * c + (a * Math.Cos(w) + b * Math.Sin(w)) * s;
            }
            _step = 0; _goT = _time; _st = Sm.Probe;
        }

        bool TooLong()
        {
            if (_time - _goT < 60) return false;
            WaitFor("statek sie nie obraca");
            return true;
        }

        void WaitFor(string why)
        {
            FreeGyros();
            _waitWhy = why; _st = Sm.Wait; _waitT = _time + _waitSec;
            _waitSec = Math.Min(600, _waitSec * 2);
        }
        string _waitWhy = "";

        // n = where the panels look now, from = where the next search starts.
        void Retry(Vector3D n, Vector3D from)
        {
            if (++_fails >= 3) Dark(n); else StartProbe(from);
        }

        // Output = |normal . sun| x full. The sign is lost when a tilt crosses the panel's edge-on
        // position, so every combination of signs is tried and the best fitting one wins.
        void Solve(Vector3D n)
        {
            double top = 0, xx = 1e-9, xy = 0, xz = 0, yy = 1e-9, yz = 0, zz = 1e-9;
            for (int i = 0; i < 4; i++)
            {
                var p = _pn[i]; top = Math.Max(top, _pr[i]);
                xx += p.X * p.X; xy += p.X * p.Y; xz += p.X * p.Z; yy += p.Y * p.Y; yz += p.Y * p.Z; zz += p.Z * p.Z;
            }
            if (top < 0.02) { Dark(n); return; }
            double c0 = yy * zz - yz * yz, c1 = xz * yz - xy * zz, c2 = xy * yz - xz * yy;
            double e1 = xx * zz - xz * xz, e2 = xy * xz - xx * yz, g2 = xx * yy - xy * xy;
            double det = xx * c0 + xy * c1 + xz * c2, best = double.MaxValue;
            Vector3D sun = Vector3D.Zero;
            for (int m = 0; m < 8 && det > 1e-6; m++)
            {
                Vector3D q = Vector3D.Zero;
                for (int i = 0; i < 4; i++) q += _pn[i] * (i > 0 && (m >> (i - 1) & 1) == 1 ? -_pr[i] : _pr[i]);
                Vector3D s = new Vector3D(c0 * q.X + c1 * q.Y + c2 * q.Z, c1 * q.X + e1 * q.Y + e2 * q.Z, c2 * q.X + e2 * q.Y + g2 * q.Z) / det;
                double err = 0;
                for (int i = 0; i < 4; i++) { double d = Math.Abs(Vector3D.Dot(_pn[i], s)) - _pr[i]; err += d * d; }
                if (err < best) { best = err; sun = s; }
            }
            double len = sun.Length();
            if (len < top * 0.97 || Math.Sqrt(best / 4) > 0.02 * len)
            {
                // Does not fit: a partial shadow. Start again from the brightest attitude.
                int k = 0;
                for (int i = 1; i < 4; i++) if (_pr[i] > _pr[k]) k = i;
                Retry(n, _pn[k]);
                return;
            }
            _sun = sun / len; _full = len; _known = true;
            Go(_sun, n);
        }

        static double Angle(Vector3D a, Vector3D b) { return Math.Atan2(Vector3D.Cross(a, b).Length(), Vector3D.Dot(a, b)); }

        // One step of the turn that brings n to t; returns the angle left (rad). Rotation around the
        // panel normal does not matter for the light, so the nose turns as little as possible.
        double Turn(Vector3D n, Vector3D t)
        {
            Vector3D ax = Vector3D.Cross(n, t);
            double ang = Angle(n, t), l = ax.Length();
            if (l < 0.05 && ang > 1)   // almost straight behind: any axis will do, so roll and keep the nose where it is
            {
                Vector3D f = _pit.WorldMatrix.Forward;
                if (Math.Abs(Vector3D.Dot(f, n)) > 0.9) f = _pit.WorldMatrix.Right;
                ax = f - n * Vector3D.Dot(f, n); l = ax.Length();
            }
            Vector3D w = l > 1e-6 ? ax / l * (Math.Min(TurnRate, ang) * AttitudeSign) : Vector3D.Zero;
            _hold = true;   // before the first write, so an error half way still frees them
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ours(g)) { if (_turned.Remove(g) && !g.Closed) Free(g); continue; }   // came off in the middle of the turn
                _turned.Add(g);
                Vector3D v = Vector3D.TransformNormal(w, MatrixD.Transpose(g.WorldMatrix));
                if (!g.GyroOverride) g.GyroOverride = true;   // first: without it the game ignores the three values
                g.Pitch = (float)v.X; g.Yaw = (float)v.Y; g.Roll = (float)v.Z;
            }
            return ang;
        }

        double _gyroPct = -1;   // power the gyros really have, -1 = not controlled

        // Heavier ship = more gyro power, so it always turns alike. Inertia: about mass x length^2 / 28
        // (computed from the blueprint of PaoloStartShip, loaded and empty). Torque: from the game files.
        void GyroTick()
        {
            _gyroPct = -1;
            if (GyroAccel <= 0 || _mass <= 0 || _pit == null || _pit.Closed) return;
            double nm = 0;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ours(g) || !g.IsWorking) continue;
                bool pro = g.BlockDefinition.SubtypeId.Contains("Prototech");
                nm += g.CubeGrid.GridSizeEnum == MyCubeSize.Large ? (pro ? 201.6e6 : 33.6e6) : (pro ? 4.48e6 : 0.448e6);
            }
            if (nm <= 0) return;
            var cg = Me.CubeGrid;
            double len = ((cg.Max - cg.Min).AbsMax() + 1) * cg.GridSize;
            double want = MathHelper.Clamp(GyroAccel * _mass * len * len / 28 / nm, 0.01, 1);
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ours(g)) continue;
                if (Math.Abs(g.GyroPower - want) > want * 0.05) g.GyroPower = (float)want;   // small changes are skipped: every write goes over the network
                if (g.IsWorking) _gyroPct = g.GyroPower;
            }
        }

        readonly HashSet<IMyGyro> _turned = new HashSet<IMyGyro>();   // Override set by the script: taken off even when the gyro is not on this ship any more

        void FreeGyros()
        {
            if (!_hold) return;
            _hold = false;
            for (int i = 0; i < _gyros.Count; i++)
                if (Ours(_gyros[i]) || _turned.Contains(_gyros[i]) && !_gyros[i].Closed) Free(_gyros[i]);
            _turned.Clear();
        }

        void Free(IMyGyro g) { g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false; }   // in this order: without Override the game ignores the values

        // A gyro that is off does not turn the ship, does not brake its spin and the pilot cannot steer. One with Override
        // set by hand spins it for ever. Held in place with nobody at the controls: a gyro that is off may stay off.
        // After AimTick: _hold = the script itself is turning the ship now.
        void GyroCheck()
        {
            if (!GyroControl) return;
            bool need = _nSeat > 0 || Held().Length == 0;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ours(g) || g.CustomName.Contains(IgnoreTag)) continue;
                if (need && !g.Enabled) g.Enabled = true;
                if (!_hold && g.GyroOverride) Free(g);
            }
        }

        // =====================================================================
        // Power, supplies, stopping distance
        // =====================================================================

        double _batPct = -1, _batMWh, _batMax, _batNet, _solarMW, _useMW, _light;
        double _o2 = -1, _h2 = -1, _h2L /* L the thrusters can draw: no stockpiling tanks */, _iceKg, _algaeN, _iceT = -1e9;
        double _foodN, _food;   // things to eat: pieces, how much they fill (1 = a whole empty stomach)
        double _o2Cap, _o2Free;   // L, working O2 tanks only: where the cabin oxygen can go
        double _mass, _speed, _stopM, _stopS, _stopH2, _trips = -1;
        bool _noBrake, _damp;
        double _h2All, _o2All;   // L in all the tanks
        int _batSt, _h2St, _o2St;   // the worst block of each kind: 0 fine, 1 stockpiling, 2 not working
        long _batSet;   // which batteries were counted
        readonly Queue<double> _eT = new Queue<double>(), _eE = new Queue<double>();
        readonly double[] _force = new double[6], _flow = new double[6];   // N, L/s: thrust to the right, left, up, down, back, forward

        // L/s at full thrust: power from the game files / energy of a liter of H2.
        static double H2Flow(IMyThrust t)
        {
            string s = t.BlockDefinition.SubtypeId;
            if (!s.Contains("Hydrogen")) return 0;
            bool big = s.Contains("LargeHydrogen");
            return (t.CubeGrid.GridSizeEnum == MyCubeSize.Large ? (big ? 7.5 : 1.25) : (big ? 0.6 : 0.125)) / 0.001556;
        }

        void Measure()
        {
            double stored = 0, bin = 0, bout = 0; long set = 0; _batMax = 0; _batSt = _h2St = _o2St = 0;
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (!Ours(b)) continue;
                if (!b.IsWorking) _batSt = 2;
                if (!b.IsFunctional) continue;
                set = set * 31 + b.EntityId;
                stored += b.CurrentStoredPower; _batMax += b.MaxStoredPower; bin += b.CurrentInput; bout += b.CurrentOutput;
            }
            // Real balance = change of the stored energy over the last 30 s; until then input x 0.8 - output.
            _batNet = bin * 0.8 - bout;
            if (set != _batSet) { _batSet = set; _eT.Clear(); _eE.Clear(); }   // a battery came or went: its energy was not used up
            _eT.Enqueue(_time); _eE.Enqueue(stored);
            while (_eT.Count > 31) { _eT.Dequeue(); _eE.Dequeue(); }
            if (_eT.Count >= 6 && _time - _eT.Peek() > 4) _batNet = (stored - _eE.Peek()) * 3600 / (_time - _eT.Peek());
            _batMWh = stored; _batPct = _batMax > 0 ? stored / _batMax : -1;
            _useMW = bout - bin;
            for (int i = 0; i < _prod.Count; i++) if (Ours(_prod[i])) _useMW += _prod[i].CurrentOutput;
            _useMW = Math.Max(0, _useMW);
            _solarMW = 0;
            for (int i = 0; i < _panels.Count; i++) if (Ours(_panels[i])) _solarMW += _panels[i].MaxOutput;
            var pn = Panel();
            _light = pn != null ? Light(pn.WorldMatrix.Forward) : 0;

            double co = 0, fo = 0, ch = 0, fh = 0; _h2L = _o2Cap = _o2Free = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (t.Closed) continue;
                bool hy = t.BlockDefinition.SubtypeId.Contains("Hydrogen");
                int st = !t.IsWorking ? 2 : t.Stockpile ? 1 : 0;
                if (hy) _h2St = Math.Max(_h2St, st); else _o2St = Math.Max(_o2St, st);
                if (!t.IsFunctional) continue;
                if (hy) { ch += t.Capacity; fh += t.Capacity * t.FilledRatio; if (!t.Stockpile && t.IsWorking) _h2L += t.Capacity * t.FilledRatio; }
                else { co += t.Capacity; fo += t.Capacity * t.FilledRatio; if (t.IsWorking) { _o2Cap += t.Capacity; _o2Free += t.Capacity * (1 - t.FilledRatio); } }
            }
            _o2 = co > 0 ? fo / co : -1; _h2 = ch > 0 ? fh / ch : -1; _o2All = fo; _h2All = fh;
            if (_time - _iceT >= 10) { _iceT = _time; UnloadTick(); CountItems(true); CargoTick(); StockTick(); }   // in this order: what was moved counts at once
            else if (_algNew) CountItems(false);
            _algNew = false;
            StopTick();
        }

        void CountItems(bool moveBottles)
        {
            _iceKg = _algaeN = _foodN = _food = _botIn = _botOut = 0;
            _have.Clear(); _ingots.Clear();
            for (int i = 0; i < _inv.Count; i++)
            {
                var b = _inv[i];
                if (!Ours(b)) continue;
                bool asm = b is IMyAssembler, feeds = !asm || _asms.Contains((IMyAssembler)b);   // ingots in the survival kit are not counted: the assemblers may not reach them. UnloadTick takes them out
                for (int k = 0; k < b.InventoryCount; k++)
                {
                    _items.Clear();
                    b.GetInventory(k).GetItems(_items);
                    for (int j = 0; j < _items.Count; j++)
                    {
                        string s = _items[j].Type.SubtypeId;
                        if (s == "Ice") _iceKg += (double)_items[j].Amount;
                        else if (s == "Algae") _algaeN += (double)_items[j].Amount;
                        else if (s == "HydrogenBottle" || s == "OxygenBottle")
                        {
                            double n = (double)_items[j].Amount;
                            if (b is IMyGasTank) { _botIn += n; continue; }
                            _botOut += n;
                            if (moveBottles && BottleControl && b is IMyCargoContainer && !b.CustomName.Contains(IgnoreTag)) { _botInv.Add(b.GetInventory(k)); _bots.Add(_items[j]); }
                        }
                        else if (_items[j].Type.TypeId.EndsWith("_Component")) Add(_have, s, (double)_items[j].Amount);
                        else if (_items[j].Type.TypeId.EndsWith("_Ingot")) { if (feeds) Add(_ingots, s, (double)_items[j].Amount); }
                        else if (_items[j].Type.TypeId.EndsWith("ConsumableItem"))   // a seed pack has the same subtype as its fruit
                        {
                            double fd = Food(s);
                            if (fd > 0) { _foodN += (double)_items[j].Amount; _food += fd * (double)_items[j].Amount; }
                        }
                    }
                }
            }
            for (int i = 0; i < _bots.Count; i++)   // after the count: a moved bottle must not be counted in the tank again
                if (ToTank(_botInv[i], _bots[i])) { double n = (double)_bots[i].Amount; _botOut -= n; _botIn += n; }
            _bots.Clear(); _botInv.Clear();
        }

        double _botIn, _botOut;   // bottles in the tanks / still elsewhere on the ship
        readonly List<IMyInventory> _botInv = new List<IMyInventory>();   // bottles found in the containers, to be moved
        readonly List<MyInventoryItem> _bots = new List<MyInventoryItem>();

        void AutoRefill()
        {
            for (int i = 0; BottleControl && i < _tanks.Count; i++)
                if (!_tanks[i].Closed && !_tanks[i].CustomName.Contains(IgnoreTag)) _tanks[i].AutoRefillBottles = true;
        }

        // Moves a bottle through the conveyors to a working tank of its gas with Auto-Refill on, the fullest one that takes it. It stays there:
        // the PB cannot read how full a bottle is, and a tank keeps it full.
        bool ToTank(IMyInventory from, MyInventoryItem it)
        {
            bool h = it.Type.SubtypeId == "HydrogenBottle";
            IMyInventory to = null; double most = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (t.Closed || !t.IsWorking || !t.AutoRefillBottles || t.FilledRatio <= most || t.CustomName.Contains(IgnoreTag) || t.BlockDefinition.SubtypeId.Contains("Hydrogen") != h) continue;
                var v = t.GetInventory(0);
                if (v == null || !v.CanItemsBeAdded(it.Amount, it.Type) || !from.CanTransferItemTo(v, it.Type)) continue;
                to = v; most = t.FilledRatio;
            }
            return to != null && from.TransferItemTo(to, it);
        }

        // =====================================================================
        // Components: an assembler with nothing to do gets small batches of what is missing most,
        // so the ingots are shared out fairly. Its queue filled by hand always goes first; nothing is ever removed from a queue.
        // =====================================================================

        class Recipe { public string Name; public MyDefinitionId Bp; public double Set; public string[] Ing; public double[] Kg; public bool Tried; }

        // Name, blueprint, volume of a piece (L), ingots (kg): game files. The PB cannot read recipes.
        // A server with a better assembler efficiency needs fewer ingots, then this is on the safe side.
        const string Recipes = "SteelPlate SteelPlate 3 Iron 21|InteriorPlate InteriorPlate 5 Iron 3|Construction ConstructionComponent 2 Iron 8|SmallTube SmallTube 2 Iron 5|LargeTube LargeTube 38 Iron 30"
            + "|MetalGrid MetalGrid 15 Iron 12 Nickel 5 Cobalt 3|Motor MotorComponent 8 Iron 20 Nickel 5|Computer ComputerComponent 1 Iron 0.5 Silicon 0.2|Display Display 6 Iron 1 Silicon 5|BulletproofGlass BulletproofGlass 8 Silicon 15"
            + "|Girder GirderComponent 2 Iron 6|PowerCell PowerCell 40 Iron 10 Silicon 1 Nickel 2|SolarCell SolarCell 12 Nickel 3 Silicon 6|Detector DetectorComponent 6 Iron 5 Nickel 15|RadioCommunication RadioCommunicationComponent 70 Iron 8 Silicon 1"
            + "|Thrust ThrustComponent 10 Iron 30 Cobalt 10 Gold 1 Platinum 0.4|Medical MedicalComponent 160 Iron 60 Nickel 70 Silver 20|Superconductor Superconductor 8 Iron 10 Gold 2|Reactor ReactorComponent 8 Stone 20 Iron 15 Silver 5"
            + "|GravityGenerator GravityGeneratorComponent 200 Iron 600 Cobalt 220 Silver 5 Gold 10|Explosives ExplosivesComponent 1 Silicon 0.5 Magnesium 2";

        readonly List<Recipe> _recipes = new List<Recipe>();
        double _setM3;
        double _cargoMax, _cargoUsed;   // m3, cargo containers only
        readonly Dictionary<string, double> _have = new Dictionary<string, double>(), _ingots = new Dictionary<string, double>();
        readonly List<MyProductionItem> _queue = new List<MyProductionItem>();
        readonly Dictionary<long, string> _asmWas = new Dictionary<long, string>();   // to notice an assembler that stands still
        readonly Dictionary<long, double> _asmT = new Dictionary<long, double>();
        string _stockMsg = "", _lack = "";

        static void Add(Dictionary<string, double> d, string k, double v) { double o; d.TryGetValue(k, out o); d[k] = o + v; }
        static double Get(Dictionary<string, double> d, string k) { double o; d.TryGetValue(k, out o); return o; }
        static double Num(string s) { double v; double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v); return v; }

        void ReadRecipes()
        {
            var want = new Dictionary<string, double>();
            foreach (var e in StockList.Split(',')) { var q = e.Split('='); if (q.Length == 2) want[q[0].Trim()] = Num(q[1]); }
            foreach (var line in Recipes.Split('|'))
            {
                var q = line.Split(' ');
                MyDefinitionId id;
                if (!MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + q[1], out id)) continue;
                int n = (q.Length - 3) / 2;
                var c = new Recipe { Name = q[0], Bp = id, Set = Math.Max(0, Get(want, q[0])), Ing = new string[n], Kg = new double[n] };
                for (int i = 0; i < n; i++) { c.Ing[i] = q[3 + i * 2]; c.Kg[i] = Num(q[4 + i * 2]); }
                _recipes.Add(c);
                _setM3 += c.Set * Num(q[2]) / 1000;
            }
        }

        // Right after CountItems.
        void StockTick()
        {
            _stockMsg = _lack = "";
            if (!StockControl || _asms.Count == 0) return;
            if (_recipes.Count == 0) ReadRecipes();
            if (_setM3 <= 0) return;
            double sets = Math.Min(StockSets, _cargoMax * StockShare / _setM3);
            string why = _cargoUsed >= _cargoMax * 0.9 ? "ladownie pelne" : _batPct >= 0 && _batPct < BatAlarm ? "slaba bateria" : "";
            for (int i = 0; i < _recipes.Count; i++) _recipes[i].Tried = false;
            for (int i = 0; i < _asms.Count; i++)   // what is already queued counts as made
            {
                if (!Ours(_asms[i])) continue;
                _queue.Clear(); _asms[i].GetQueue(_queue);
                for (int q = 0; q < _queue.Count && _asms[i].Mode == MyAssemblerMode.Assembly; q++)
                {
                    var c = Find(_queue[q].BlueprintId);
                    if (c == null) continue;
                    Add(_have, c.Name, (double)_queue[q].Amount);   // and its ingots are taken
                    for (int k = 0; k < c.Ing.Length; k++) Add(_ingots, c.Ing[k], -c.Kg[k] * (double)_queue[q].Amount);
                }
            }
            bool idle = false, works = false;
            for (int i = 0; i < _asms.Count; i++)
            {
                var a = _asms[i];
                bool on = Ours(a) && a.IsWorking && !a.CustomName.Contains(IgnoreTag) && a.Mode == MyAssemblerMode.Assembly;
                if (!on || a.Repeating || a.CooperativeMode) { _asmWas.Remove(a.EntityId); continue; }
                works = true;
                _queue.Clear(); a.GetQueue(_queue);
                if (_queue.Count == 0)
                {
                    _asmWas.Remove(a.EntityId);
                    if (why.Length > 0) { idle = true; continue; }
                    Plan(a, sets);
                    a.GetQueue(_queue);
                }
                if (_queue.Count > 0) Stuck(a);
                if (_queue.Count == 0) idle = true;
                else if (_stockMsg.Length == 0) { var c = Find(_queue[0].BlueprintId); _stockMsg = (c != null ? c.Name : _queue[0].BlueprintId.SubtypeName) + " x" + ((double)_queue[0].Amount).ToString("0"); }
            }
            double low = 1; string first = "";
            for (int i = 0; i < _recipes.Count; i++)
            {
                double f = Fill(_recipes[i], sets);
                if (f < low) { low = f; first = _recipes[i].Name; }
            }
            if (_stockMsg.Length == 0) _stockMsg = !works ? "assembler nie pracuje" : why.Length > 0 ? "stoi, " + why : idle && _lack.Length > 0 ? "stoi, brak surowca" : low >= Enough ? "zapas pelny" : "stoi, assembler nie umie zrobic reszty";
            if (first.Length > 0) _stockMsg += ", najmniej: " + first + " " + Pct(low);
        }

        const double Enough = 0.95;   // of the target: no batch for every single plate used

        Recipe Find(MyDefinitionId id)
        {
            for (int i = 0; i < _recipes.Count; i++) if (_recipes[i].Bp == id) return _recipes[i];
            return null;
        }

        double Fill(Recipe c, double sets) { double t = Math.Floor(c.Set * sets); return t < 1 ? 1 : Get(_have, c.Name) / t; }

        // Up to 3 batches, always of the component with the lowest stock. A batch: a quarter of the target, half of the ingots at most.
        void Plan(IMyAssembler a, double sets)
        {
            for (int k = 0; k < 3; )
            {
                Recipe c = null; double low = Enough;
                for (int i = 0; i < _recipes.Count; i++)
                {
                    var q = _recipes[i];
                    if (q.Tried) continue;
                    double f = Fill(q, sets);
                    if (f < low && a.CanUseBlueprint(q.Bp)) { low = f; c = q; }
                }
                if (c == null) return;
                c.Tried = true;
                double t = Math.Floor(c.Set * sets), n = Math.Min(Math.Ceiling(t / 4), Math.Ceiling(t - Get(_have, c.Name)));
                string lack = "";
                for (int i = 0; i < c.Ing.Length; i++)
                {
                    double can = Math.Floor(Get(_ingots, c.Ing[i]) / 2 / c.Kg[i]);
                    if (can < 1) lack = c.Ing[i];
                    n = Math.Min(n, can);
                }
                if (n < 1) { if (!_lack.Contains(lack)) _lack += (_lack.Length > 0 ? ", " : "") + lack + " (" + c.Name + ")"; continue; }
                a.AddQueueItem(c.Bp, n);
                Add(_have, c.Name, n);
                for (int i = 0; i < c.Ing.Length; i++) Add(_ingots, c.Ing[i], -c.Kg[i] * n);
                k++;
            }
        }

        // No progress for 2 minutes, e.g. ingots out of reach of the conveyors. Only reports it: the game merges equal
        // items, so the script cannot tell its own pieces from those the player added, and must not remove them.
        void Stuck(IMyAssembler a)
        {
            var q = _queue[0];
            string now = q.ItemId + " " + q.Amount + " " + a.CurrentProgress, was;
            if (!_asmWas.TryGetValue(a.EntityId, out was) || was != now) { _asmWas[a.EntityId] = now; _asmT[a.EntityId] = _time; return; }
            if (_time - _asmT[a.EntityId] < 120) return;
            var c = Find(q.BlueprintId);
            _stockMsg = "assembler stoi na " + (c != null ? c.Name : q.BlueprintId.SubtypeName) + ", sprawdz sztabki i kolejke";
        }

        // After the transfers.
        void CargoTick()
        {
            _cargoMax = _cargoUsed = 0;
            for (int i = 0; i < _inv.Count; i++)
            {
                var b = _inv[i] as IMyCargoContainer;
                if (b == null || !Ours(b)) continue;
                _cargoMax += (double)b.GetInventory(0).MaxVolume; _cargoUsed += (double)b.GetInventory(0).CurrentVolume;
            }
        }

        readonly HashSet<long> _jammed = new HashSet<long>();   // something was left at the last try
        readonly HashSet<IMyInventory> _tried = new HashSet<IMyInventory>();
        int _unloads;
        string _jam = "";   // names of those blocks: no room or no conveyor

        void UnloadTick()
        {
            _jam = "";
            if (!UnloadControl) return;
            bool minute = _unloads++ % 6 == 0;
            for (int i = 0; i < _refs.Count; i++) if (Ours(_refs[i])) Unload(_refs[i], _refs[i].OutputInventory, minute);
            for (int i = 0; i < _kits.Count; i++)
            {
                var a = _kits[i] as IMyAssembler;
                if (a != null && Ours(a) && a.Mode == MyAssemblerMode.Assembly) Unload(a, a.OutputInventory, minute, true);
            }
            for (int i = 0; i < _asms.Count; i++)   // when it takes things apart, they wait in the output
                if (Ours(_asms[i]) && _asms[i].Mode == MyAssemblerMode.Assembly) Unload(_asms[i], _asms[i].OutputInventory, minute);
        }

        // Only the ingots of a survival kit: things made in it by hand wait for the player.
        // To the container with the most room; one with "Component" / "Ingot" in the name goes first for its kind.
        void Unload(IMyTerminalBlock from, IMyInventory o, bool minute, bool ingots = false)
        {
            if (o == null || from.CustomName.Contains(IgnoreTag)) return;
            _items.Clear(); o.GetItems(_items);
            if (ingots) for (int j = _items.Count - 1; j >= 0; j--) if (!_items[j].Type.TypeId.EndsWith("_Ingot")) _items.RemoveAt(j);
            if (_items.Count == 0) { _jammed.Remove(from.EntityId); return; }
            if (minute || (double)o.CurrentVolume >= (double)o.MaxVolume * 0.5)
            {
                bool left = false;
                for (int j = _items.Count - 1; j >= 0; j--) if (!Move(o, _items[j])) left = true;
                if (left) _jammed.Add(from.EntityId); else _jammed.Remove(from.EntityId);
            }
            if (_jammed.Contains(from.EntityId)) _jam += (_jam.Length > 0 ? ", " : "") + from.CustomName;
        }

        // The game moves as much as fits, the rest goes to the next container. False = something stays.
        bool Move(IMyInventory o, MyInventoryItem it)
        {
            string kind = it.Type.TypeId.EndsWith("_Ingot") ? "Ingot" : "Component";
            _tried.Clear();
            while (true)
            {
                VRage.MyFixedPoint bit = (VRage.MyFixedPoint)Math.Min(kind == "Ingot" ? 0.01 : 1, (double)it.Amount);   // ingots can be split
                IMyInventory to = null; double most = 0;
                for (int i = 0; i < _inv.Count; i++)
                {
                    var b = _inv[i] as IMyCargoContainer;
                    if (b == null || !Ours(b) || b.CustomName.Contains(IgnoreTag)) continue;
                    var v = b.GetInventory(0);
                    double free = (double)(v.MaxVolume - v.CurrentVolume) + (b.CustomName.Contains(kind) ? 1e6 : 0);
                    if (free <= most || _tried.Contains(v) || !v.CanItemsBeAdded(bit, it.Type) || !o.CanTransferItemTo(v, it.Type)) continue;
                    to = v; most = free;
                }
                if (to == null) return false;
                _tried.Add(to);
                o.TransferItemTo(to, it);
                var rest = o.GetItemByID(it.ItemId);
                if (rest == null) return true;
                it = rest.Value;
            }
        }

        // How much of the stomach one piece fills (game files). 0 = not food, or it does harm: raw meat, expired slop.
        static double Food(string s)
        {
            switch (s)
            {
                case "Fruit": case "Mushrooms": return 0.06;
                case "Vegetables": return 0.051;
                case "MammalMeatCooked": return 0.18;
                case "InsectMeatCooked": return 0.141;
                case "MealPack_ExpiredSlop": return 0;
                case "MealPack_KelpCrisp": return 0.0801;
                case "MealPack_Hardtack": return 0.15;
                case "MealPack_FruitBar": return 0.18;
                case "MealPack_GardenSlaw": return 0.219;
                case "MealPack_RedPellets": return 0.231;
                case "MealPack_Chili": case "MealPack_FoodPaste": return 0.3;
                case "MealPack_Flatbread": return 0.339;
                case "MealPack_Ramen": return 0.36;
                case "MealPack_FruitPastry": return 0.399;
                case "MealPack_VeggieBurger": return 0.459;
                case "MealPack_GreenPellets": case "MealPack_Curry": return 0.48;
                case "MealPack_Dumplings": return 0.51;
                case "MealPack_SynthLoaf": return 0.54;
                case "MealPack_Spaghetti": return 0.711;
                case "MealPack_Lasagna": return 0.75;
                case "MealPack_Burrito": return 0.891;
                case "MealPack_FrontierStew": return 0.939;
                case "MealPack_SearedSabiroid": case "MealPack_SteakDinner": return 0.999;
            }
            return s.StartsWith("MealPack_") ? 1.005 : 0;   // the packs found in the world, and new unknown ones
        }

        // The dampeners brake every axis of the ship on its own, with the thrusters of that side only.
        void StopTick()
        {
            _stopM = _stopS = _stopH2 = 0; _noBrake = false; _speed = 0; _trips = -1; _damp = true;
            if (_pit == null || _pit.Closed) return;
            _mass = _pit.CalculateShipMass().PhysicalMass;
            _damp = _pit.DampenersOverride;
            MatrixD inv = MatrixD.Transpose(_pit.WorldMatrix);
            Vector3D vw = _pit.GetShipVelocities().LinearVelocity;
            Vector3D v = Vector3D.TransformNormal(vw, inv), g = Vector3D.TransformNormal(_pit.GetNaturalGravity(), inv);
            _speed = vw.Length();
            for (int i = 0; i < 6; i++) _force[i] = _flow[i] = 0;
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (t.Closed || !t.IsWorking) continue;   // a hydrogen thruster without fuel is not working either
                double fl = H2Flow(t);
                Vector3D d = Vector3D.TransformNormal(t.WorldMatrix.Backward, inv);
                for (int k = 0; k < 3; k++)
                {
                    double c = d.GetDim(k);
                    if (Math.Abs(c) < 0.9) continue;
                    int q = k * 2 + (c > 0 ? 0 : 1);
                    _force[q] += t.MaxEffectiveThrust; _flow[q] += fl;
                }
            }
            if (_mass <= 0) return;
            double m2 = 0;
            for (int k = 0; k < 3; k++)
            {
                double s = v.GetDim(k), a = Math.Abs(s);
                if (a < 0.3) continue;
                int q = k * 2 + (s > 0 ? 1 : 0);
                double dec = _force[q] / _mass - g.GetDim(k) * Math.Sign(s);
                if (_force[q] <= 0 || dec < 0.05) { _noBrake = true; continue; }
                double sec = a / dec, m = a * sec / 2;
                m2 += m * m; _stopS = Math.Max(_stopS, sec); _stopH2 += sec * _flow[q];
            }
            _stopM = Math.Sqrt(m2);
            // How many times the H2 is enough for 0 -> 100 m/s forward and a full stop.
            double need = 0;
            for (int q = 4; q < 6; q++) if (_force[q] > 0) need += 100 * _mass / _force[q] * _flow[q];
            if (_h2 >= 0 && _force[4] > 0 && _force[5] > 0 && need > 0) _trips = _h2L / need;
        }

        bool _genOn, _genKnown, _genSave;
        string _genWhy = "";

        bool _reOn, _reKnown;
        bool _fuel;    // a reactor that has uranium and may run
        double _lvl;   // charge of the batteries that can feed the ship
        double _reMW, _reU, _reT, _reSunT;   // output, kg of uranium inside, last time: without a reason to switch, the panels gave too little
        string _reWhy = "";

        // The batteries take the short dips, the reactor comes in when they run low. While on it feeds the ship and charges the
        // batteries too, so they stay on Auto: on Recharge an empty reactor would black out the ship, this block included.
        string Uran() { return _reU > 0 && _reU < 0.1 ? "<0.1 kg" : _reU.ToString("0.0") + " kg"; }

        void ReactorTick()
        {
            bool any = false, lit = false;
            _reMW = _reU = 0; _fuel = false;
            double st = 0, mx = 0;   // only the batteries that can feed the ship
            for (int i = 0; i < _bats.Count; i++)
                if (Ours(_bats[i]) && _bats[i].IsWorking && _bats[i].ChargeMode != ChargeMode.Recharge) { st += _bats[i].CurrentStoredPower; mx += _bats[i].MaxStoredPower; }
            _lvl = mx > 0 ? st / mx : 0;
            for (int i = 0; i < _reacs.Count; i++)
            {
                var r = _reacs[i];
                if (!Ours(r) || !r.IsFunctional || r.CustomName.Contains(IgnoreTag)) continue;
                any = true; if (r.Enabled) lit = true;
                _reMW += r.CurrentOutput;
                _items.Clear(); r.GetInventory(0).GetItems(_items);
                for (int j = 0; j < _items.Count; j++) if (_items[j].Type.SubtypeId == "Uranium") { _reU += (double)_items[j].Amount; if (ReactorControl || r.Enabled) _fuel = true; }
            }
            if (!any) { _reKnown = false; _reWhy = ""; return; }
            if (!ReactorControl) { _reOn = lit; _reWhy = "sterowanie reczne"; return; }
            if (!_reKnown) { _reKnown = true; _reOn = lit; _reT = _reSunT = _time; }
            double lvl = _lvl;
            bool few = _useMW > _solarMW;
            if (few) _reSunT = _time;
            if (_reOn ? lvl < ReactorOff : !few || lvl >= ReactorOn) _reT = _time;
            bool thin = st * 3600 <= _useMW * 15;   // energy for less than 15 s
            if (thin) { if (!_reOn) _reT = _reSunT = _time; _reOn = true; }   // nothing would hold the ship, this block included, in a sudden shadow; the panels still go first
            else if (_reOn) { if (_time - _reT >= 5 || _time - _reSunT >= 60) { _reOn = false; _reT = _time; } }
            else if (_time - _reT >= 5) { _reOn = true; _reT = _reSunT = _time; }
            _reWhy = _reU <= 0 ? "brak uranu" : lvl <= 0 ? "brak baterii" : thin ? "bateria prawie pusta" : _reOn ? "pracuje" : !few ? "panele starcza" : "czeka, bateria <" + Pct(ReactorOn);
            for (int i = 0; i < _reacs.Count; i++)   // also undoes a reactor switched by hand
                if (Ours(_reacs[i]) && !_reacs[i].CustomName.Contains(IgnoreTag) && _reacs[i].Enabled != _reOn) _reacs[i].Enabled = _reOn;
        }

        void GenTick()
        {
            bool any = false, lit = false;
            for (int i = 0; i < _gens.Count; i++)
                if (!_gens[i].Closed && _gens[i].IsFunctional) { any = true; if (_gens[i].Enabled) lit = true; }
            if (!any) { _genOn = false; _genWhy = "brak"; return; }
            if (!GenControl) { _genOn = lit; _genWhy = lit ? "wl" : "wyl"; return; }
            if (_o2 < 0 && _h2 < 0) { _genOn = lit; _genWhy = "brak zbiornikow"; return; }
            if (!_genKnown) { _genKnown = true; _genOn = lit; }
            bool low = _o2 >= 0 && _o2 < GenOnPct || _h2 >= 0 && _h2 < GenOnPct;
            bool full = (_o2 < 0 || _o2 >= GenOffPct) && (_h2 < 0 || _h2 >= GenOffPct);
            _genSave = _batPct >= 0 && _batPct < GenMinBat + (_genSave ? 0.05 : 0) && !(_o2 >= 0 && _o2 < O2Alarm);
            if (_iceKg <= 0) { _genOn = false; _genWhy = "brak lodu"; }
            else if (_genSave) { _genOn = false; _genWhy = "slaba bateria"; }
            else if (full) { _genOn = false; _genWhy = "pelne"; }
            else if (low) _genOn = true;
            if (_genOn) _genWhy = "pracuje";
            else if (_iceKg > 0 && !_genSave && !full) _genWhy = "czeka <" + (GenOnPct * 100).ToString("0") + "%";
            for (int i = 0; i < _gens.Count; i++)   // also undoes a generator switched by hand
                if (!_gens[i].Closed && _gens[i].Enabled != _genOn) _gens[i].Enabled = _genOn;
        }

        // =====================================================================
        // Nobody aboard: save power.
        // =====================================================================

        bool _away;
        double _seenT;            // when somebody was seen last
        string _sunWas = "";      // sun mode to go back to: "0" = off, "1" = slonce, "" = leave it as it is
        int _nSens, _nSeat;       // people in the sensors / in the seats
        readonly List<long> _offIds = new List<long>();   // blocks switched off by the script, only these come back on
        readonly HashSet<long> _ids = new HashSet<long>();        // people seen by the sensors, each one once
        readonly List<MyDetectedEntityInfo> _seen = new List<MyDetectedEntityInfo>();

        void SensorSetup()
        {
            _aboard.Clear();
            for (int i = 0; (AwayControl || NearControl) && i < _sens.Count; i++)
            {
                var s = _sens[i]; var m = s.WorldMatrix;
                s.DetectPlayers = s.DetectOwner = s.DetectFriendly = true;
                if (NearControl) { s.DetectSmallShips = true; s.DetectSubgrids = false; }   // a docked ship is a subgrid
                _aboard[s.EntityId] = new BoundingBoxD(-new Vector3D(Reach(s, m.Left), Reach(s, m.Down), Reach(s, m.Forward)), new Vector3D(Reach(s, m.Right), Reach(s, m.Up), Reach(s, m.Backward)));
                double w = NearControl ? Math.Max(NearMargin, SensorMargin) : SensorMargin;
                s.LeftExtend = Reach(s, m.Left, w); s.RightExtend = Reach(s, m.Right, w);
                s.TopExtend = Reach(s, m.Up, w); s.BottomExtend = Reach(s, m.Down, w);
                s.FrontExtend = Reach(s, m.Forward, w); s.BackExtend = Reach(s, m.Backward, w);
            }
        }

        // m from the sensor to the end of the ship in direction d, with the margin.
        float Reach(IMySensorBlock s, Vector3D d, double margin = SensorMargin)
        {
            double far = 0;
            foreach (var g in _grids)
            {
                var m = g.WorldMatrix;   // half a cell, for a grid turned any way
                double half = (Math.Abs(Vector3D.Dot(m.Right, d)) + Math.Abs(Vector3D.Dot(m.Up, d)) + Math.Abs(Vector3D.Dot(m.Forward, d))) * g.GridSize / 2;
                for (int k = 0; k < 8; k++)   // the corners of the box around the grid
                {
                    var c = new Vector3I((k & 1) == 0 ? g.Min.X : g.Max.X, (k & 2) == 0 ? g.Min.Y : g.Max.Y, (k & 4) == 0 ? g.Min.Z : g.Max.Z);
                    far = Math.Max(far, Vector3D.Dot(g.GridIntegerToWorld(c) - s.GetPosition(), d) + half);
                }
            }
            return (float)MathHelper.Clamp(far + margin, 1, s.MaxRange);
        }

        bool _eye;   // a sensor to trust works now
        readonly Dictionary<long, BoundingBoxD> _aboard = new Dictionary<long, BoundingBoxD>();   // the ship + SensorMargin, as each sensor sees it
        bool _near;               // a small ship flies near

        bool Aboard(IMySensorBlock s, Vector3D p)
        {
            BoundingBoxD b;   // not set up by the script: the whole range counts
            return !_aboard.TryGetValue(s.EntityId, out b) || b.Contains(Vector3D.TransformNormal(p - s.GetPosition(), MatrixD.Transpose(s.WorldMatrix))) != ContainmentType.Disjoint;
        }

        class Guest { public Vector3D Sky, Hull, Com; public double T; public int Run; }
        readonly Dictionary<long, Guest> _guests = new Dictionary<long, Guest>();   // small ships in the sensors
        readonly List<long> _gone = new List<long>();

        // New here, or 1 m away from where it stopped: it flies. Parked in space it keeps its place next to this ship,
        // held by a landing gear it turns along with it: neither is a move.
        void Guests(MyDetectedEntityInfo e)
        {
            if (_pit == null || _pit.Closed) return;
            MatrixD m = _pit.WorldMatrix, inv = MatrixD.Transpose(m);
            Vector3D at = _pit.GetPosition(), sky = e.Position - _pit.CenterOfMass, hull = Vector3D.TransformNormal(e.Position - at, inv), com = Vector3D.TransformNormal(_pit.CenterOfMass - at, inv);
            Guest g;
            bool known = _guests.TryGetValue(e.EntityId, out g);
            if (!known) _guests[e.EntityId] = g = new Guest();
            else g.Sky -= Vector3D.TransformNormal(com - g.Com, m);   // cargo moved the center of mass, not the ships
            g.Com = com;
            if (!known || Vector3D.Distance(sky, g.Sky) > 1 && Vector3D.Distance(hull, g.Hull) > 1) { g.Sky = sky; g.Hull = hull; g.T = _time; }
            g.Run = _run;
        }

        // Is one of them on the move? Forgets those that are gone.
        bool Flying()
        {
            bool fly = false; _gone.Clear();
            foreach (var g in _guests) if (g.Value.Run != _run) _gone.Add(g.Key); else if (_time - g.Value.T < NearSec) fly = true;
            for (int i = 0; i < _gone.Count; i++) _guests.Remove(_gone[i]);
            return fly;
        }

        void AwayTick()
        {
            _nSeat = 0; _ids.Clear();
            bool dark = false; _eye = false;
            for (int i = 0; i < _ctrl.Count; i++) if (Ours(_ctrl[i]) && _ctrl[i].IsUnderControl) _nSeat++;
            for (int i = 0; i < _sens.Count; i++)
            {
                var s = _sens[i];
                if (!Ours(s) || !s.IsFunctional || !s.Enabled || s.CustomName.Contains(IgnoreTag)) continue;
                if (!s.IsWorking) { if (s.DetectPlayers) dark = true; continue; }
                if (s.DetectPlayers) _eye = true;
                _seen.Clear(); s.DetectedEntities(_seen);
                for (int j = 0; j < _seen.Count; j++)
                {
                    var e = _seen[j];
                    if (e.Type == MyDetectedEntityType.CharacterHuman && e.Relationship != MyRelationsBetweenPlayerAndBlock.Enemies && Aboard(s, e.Position)) _ids.Add(e.EntityId);
                    else if (e.Type == MyDetectedEntityType.SmallGrid) Guests(e);
                }
            }
            _near = Flying() && NearControl || DroneStays();
            _nSens = _ids.Count;
            // No sensor to trust = nobody knows: never switch off. A sensor without power leaves things as they are:
            // waking everything then would only drain the battery again. A sensor shot off must not stop the escape.
            if (!AwayControl || _nSens + _nSeat > 0 || !_eye && !(_away && (dark || Fleeing()))) { _seenT = _time; if (_away) Wake(); }
            else if (_eye && !_away && _time - _seenT >= AwayDelay) Sleep();
        }

        void Sleep()
        {
            _away = true; _offIds.Clear();
            for (int i = 0; i < _idle.Count; i++)
            {
                var b = _idle[i];
                if (!Ours(b) || !b.Enabled || b.CustomName.Contains(IgnoreTag) || Machine(b)) continue;
                b.Enabled = false; _offIds.Add(b.EntityId);
            }
            _sunWas = "";
            if (_on && _top) return;
            _sunWas = _on ? "1" : "0";
            FreeGyros(); _on = _top = true; _quiet = -1e9; NewSearch();
        }

        bool _poor;   // no energy for the refineries and assemblers

        bool Machine(IMyFunctionalBlock b) { return b is IMyRefinery || b is IMyAssembler && _asms.Contains((IMyAssembler)b); }   // the kitchen is not one

        // Nobody aboard: the ore and the queues go on as long as there is energy or uranium in the reactor.
        void EcoTick()
        {
            if (!_away) { _poor = false; return; }
            _poor = !_fuel && _lvl < (_poor ? EcoOn : EcoOff);
            for (int i = 0; i < _idle.Count; i++)
            {
                var b = _idle[i];
                if (!Ours(b) || !Machine(b)) continue;
                if (!_poor) { if (_offIds.Remove(b.EntityId)) b.Enabled = true; }
                else if (b.Enabled && !b.CustomName.Contains(IgnoreTag)) { b.Enabled = false; _asmWas.Remove(b.EntityId); if (!_offIds.Contains(b.EntityId)) _offIds.Add(b.EntityId); }
            }
        }

        void Wake()
        {
            _away = false;
            for (int i = 0; i < _idle.Count; i++) if (!_idle[i].Closed && _offIds.Contains(_idle[i].EntityId)) _idle[i].Enabled = true;
            _offIds.Clear();
            if (_sunWas == "0") { _on = false; _hold = true; FreeGyros(); _sunMsg = ""; }
            else if (_sunWas == "1") { FreeGyros(); _top = false; NewSearch(); }
            _sunWas = "";
        }

        // The AI Defensive block decides when to run and where, the AI Move block flies. The script only switches the Move block
        // on for the time nobody is aboard and the ship is free, and keeps its hands off the gyro during the flight.
        readonly List<long> _moveIds = new List<long>();   // Move blocks switched on by the script

        void FleeTick()
        {
            bool want = AwayFlee && _away && Held().Length == 0;
            for (int i = 0; i < _moves.Count; i++)
            {
                var m = _moves[i];
                if (!Ours(m)) continue;
                if (m.CustomName.Contains(IgnoreTag)) { _moveIds.Remove(m.EntityId); continue; }   // renamed on the way: stays as it is
                if (!want) { if (_moveIds.Contains(m.EntityId)) m.Enabled = false; }
                else if (!m.Enabled)
                {
                    m.Enabled = true;
                    if (!_moveIds.Contains(m.EntityId)) _moveIds.Add(m.EntityId);
                }
            }
            if (!want) _moveIds.Clear();
        }

        // =====================================================================
        // Port for the welder drone (src/WelderDrone): tells it where the connector is and
        // stops turning the ship while the drone asks for it.
        // =====================================================================

        IMyBroadcastListener _drIn;
        IMyShipConnector _drPort;              // given to the drone
        readonly List<IMyMechanicalConnectionBlock> _mech = new List<IMyMechanicalConnectionBlock>();   // from Refresh, like _cons
        readonly HashSet<IMyCubeGrid> _drGrids = new HashSet<IMyCubeGrid>();
        readonly HashSet<long> _drBeen = new HashSet<long>();   // connectors where the drone has stood: the hull right beside them is no obstacle
        string _drWhy, _drWhyNew = "";            // why it cannot get another one, null = not looked yet
        long _drSig;                           // who is docked where, to notice a change
        long _drCon;                           // connector of the drone, 0 = no drone heard yet
        double _drHeard = -1e9, _drAsk = -1e9, _drWay = -1e9, _drSent = -1e9, _drCheck = -1e9, _drScanT = -1e9;
        int _drScan = -1;
        bool _drBusy;                          // as far as the base knows the drone is flying to or from the port
        bool _drShut;                          // something stands in front of the port
        double _drB0, _drB1;                   // where: from, to, m from the connector
        readonly HashSet<IMyCubeGrid> _drGuests = new HashSet<IMyCubeGrid>();   // grids of the other ships docked here
        readonly List<IMyShipConnector> _drGCon = new List<IMyShipConnector>();                // and their connectors, rotors and pistons
        readonly List<IMyMechanicalConnectionBlock> _drGMech = new List<IMyMechanicalConnectionBlock>();
        string _drNo = "";                     // why the drone may not dock now

        bool DroneAsks() { return DronePort && _drPort != null && _time - _drAsk < 5; }

        // The ship must not turn: the drone asks, or it is in front of a port, even one that is gone.
        bool DroneStays()
        {
            for (int i = 0; i < _docks.Count; i++) if (DockAsks(_docks[i]) || DockWay(_docks[i])) return true;
            return DroneAsks() || DronePort && _time - _drWay < 5;
        }

        void DroneTick()
        {
            if (DockPort) DockTick();
            if (!DronePort) return;
            if (_drIn == null) _drIn = IGC.RegisterBroadcastListener(DroneChannel + ".dron");
            while (_drIn.HasPendingMessage)
            {
                // Connector of the drone, the base it belongs to, the port it knows, 1 = wants to dock or leave + 2 = is in front of the port + 4 = has stood there.
                var q = _drIn.AcceptMessage();
                if (!(q.Data is MyTuple<long, long, long, int>)) continue;
                var d = (MyTuple<long, long, long, int>)q.Data;
                bool mine = d.Item2 == Me.EntityId;
                if (d.Item4 == 8) { if (mine && d.Item1 == _drCon) _drBeen.Add(d.Item3); continue; }      // one of the ports where it has stood
                if (!mine && d.Item2 != 0 && DroneHost(d.Item1) == null) continue;              // it has another base; 0 = it looks for one
                if (d.Item1 != _drCon && _drCon != 0 && _time - _drHeard < 30) continue;        // one drone at a time
                if (d.Item1 != _drCon) _drBeen.Clear();
                _drCon = d.Item1; _drHeard = _time;
                if (_drPort == null)                                                            // after a recompile: the port it had
                    for (int i = 0; i < _cons.Count; i++) if (_cons[i].EntityId == d.Item3 && DroneFits(_cons[i])) DroneGive(_cons[i]);
                if ((d.Item4 & 4) != 0) _drBeen.Add(d.Item3);
                // It does not know any more how it was turned there: then the blocks beside the lane count again.
                else if ((d.Item4 & 3) == 1 && DroneHost(d.Item1) == null && _drBeen.Remove(d.Item3)) _drCheck = -1e9;
                _drWay = mine && (d.Item4 & 2) != 0 ? _time : -1e9;
                _drBusy = mine && (d.Item4 & 3) != 0;
                // It stands in front of a port that was given up in the radio silence: it needs that one to back out, even a taken one.
                if (mine && (d.Item4 & 2) != 0)
                    for (int i = 0; i < _cons.Count; i++) if (_cons[i].EntityId == d.Item3 && !_cons[i].Closed && Ours(_cons[i])) DroneGive(_cons[i]);
                if (mine && (d.Item4 & 1) != 0 && _drPort != null && _drPort.EntityId == d.Item3) _drAsk = _time;
            }
            if (_drCon == 0 || _time - _drHeard > 60) return;
            DronePick();
            if (_drPort == null || _drPort.Closed)
            {
                // The drone stands in front of a port that is gone, and there is no other one: says so, as port 0.
                if (_time - _drWay > 5 && !_drBusy || _time - _drSent < 0.2) return;
                _drSent = _time;
                IGC.SendBroadcastMessage(DroneChannel + ".port", NoPort());
                return;
            }
            // A damaged one is still sent: the drone may be in front of it.
            if (!DroneAsks() && _time - _drSent < 1) return;
            _drSent = _time;
            _drNo = BaseNo(_drPort);
            bool works = _drPort.IsWorking && (DroneFits(_drPort) || DroneHost(_drCon) != null), ok = DroneAsks() && _drNo.Length == 0;
            if (ok && works && !DockTurn(_drCon, _time - _drWay < 5)) { ok = false; _drNo = "inny statek dokuje"; }
            DroneGuests();
            IGC.SendBroadcastMessage(DroneChannel + ".port", PortMsg(_drPort, DroneHull(_drPort.CubeGrid), ok, works, _drShut, _drB0, _drB1));
        }

        // Port 0: there is no free one.
        MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>> NoPort()
        {
            return new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(MatrixD.Identity, Vector3D.Zero, Vector3D.Zero, Vector3D.Zero, 0,
                new MyTuple<bool, bool, long, long, long, Vector3D>(false, false, 0, 0, Me.EntityId, new Vector3D(1e9, -1e9, 0)));
        }

        // Why no ship may dock now, "" = it may.
        string BaseNo(IMyShipConnector port)
        {
            bool pit = _pit != null && !_pit.Closed && _pit.IsFunctional;
            return !pit ? "brak sprawnego kokpitu" : port.CubeGrid != _pit.CubeGrid ? "connector i kokpit musza byc na tym samym gridzie" : PilotInput() ? "sterujesz statkiem"
                : Fleeing() ? "leci blok AI" : !_near ? "czekam na prosbe statku" : "";
        }

        MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>> PortMsg(IMyShipConnector port, BoundingSphereD hull, bool held, bool works, bool shut, double b0, double b1)
        {
            MatrixD m = DroneFace(port);
            Vector3D w = Vector3D.Zero, v = port.CubeGrid.LinearVelocity;
            // Without a cockpit on the same grid nobody knows how the ship turns: then no consent.
            if (_pit != null && !_pit.Closed && _pit.IsFunctional && port.CubeGrid == _pit.CubeGrid)
            {
                var sv = _pit.GetShipVelocities();
                w = sv.AngularVelocity;
                v = sv.LinearVelocity + w.Cross(m.Translation - _pit.CenterOfMass);
            }
            var oc = port.Status == MyShipConnectorStatus.Connected ? port.OtherConnector : null;
            return new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(m, v, w, hull.Center, hull.Radius,
                new MyTuple<bool, bool, long, long, long, Vector3D>(held, works, port.EntityId, oc != null ? oc.EntityId : 0, Me.EntityId, shut ? new Vector3D(b0, b1, 0) : new Vector3D(1e9, -1e9, 0)));
        }

        // The connector where the drone stands; otherwise the one it had, as long as no other ship took it; otherwise another free one.
        void DronePick()
        {
            var host = DroneHost(_drCon);
            if (host != null) { DroneGive(host); _drBeen.Add(host.EntityId); }
            bool bad = _drPort == null || host == null && (!DroneFits(_drPort) || DroneTaken(_drPort));
            // When a ship docks or leaves, also while the drone is silent: it may be flying out and still hear the base.
            // While it flies, every 3 s too: the known parts on rotors and pistons move.
            if (_drPort != null && !_drPort.Closed && (DroneGuests() || _drCheck < 0 || _drBusy && _time - _drCheck > 3))
            {
                _drCheck = _time; _drShut = !DroneClear(_drPort, out _drB0, out _drB1);
            }
            // In front of the port the drone needs that port, also to back out.
            if (host != null || _drPort != null && !_drPort.Closed && _time - _drWay < 20 || !bad && !(_drShut && DroneAsks())) { _drScan = -1; _drWhy = null; return; }
            // One connector a run.
            if (_drScan < 0) { if (_time - _drScanT < 5) return; _drScan = 0; _drWhyNew = ""; }
            if (_drScan >= _cons.Count) { _drScan = -1; _drScanT = _time; _drWhy = _drWhyNew; return; }
            var c = _cons[_drScan++];
            double b0, b1;
            string no = DroneBad(c);
            if (no == null || c == _drPort && (no.Length > 0 || DroneTaken(c))) return;
            if (no.Length > 0) _drWhyNew += ", " + c.CustomName + no;
            else if (DroneTaken(c)) _drWhyNew += ", " + c.CustomName + " zajety";
            else if (!DroneClear(c, out b0, out b1)) _drWhyNew += ", " + c.CustomName + " ma zasloniety wylot " + Math.Max(0, b0).ToString("0") + " m od portu";
            else { DroneGive(c); _drShut = false; _drScan = -1; _drCheck = _time; }
        }

        void DroneGive(IMyShipConnector c)
        {
            if (c == _drPort) return;
            _drShut = false;
            _drWhy = null;
            _drPort = c; _drAsk = _drSent = _drCheck = -1e9;   // it has to ask for the new one; the way out is checked before the first answer
        }

        IMyShipConnector DroneHost(long con)
        {
            for (int i = 0; i < _cons.Count; i++)
            {
                var c = _cons[i];
                if (c.Closed || c.Status != MyShipConnectorStatus.Connected) continue;
                var o = c.OtherConnector;
                if (o != null && o.EntityId == con && Ours(c)) return c;
            }
            return null;
        }

        bool DroneTaken(IMyShipConnector c)
        {
            for (int i = 0; i < _docks.Count; i++) if (_docks[i].P == c && (DockAsks(_docks[i]) || DockWay(_docks[i]))) return true;
            if (c.Status != MyShipConnectorStatus.Connected) return false;
            var o = c.OtherConnector;
            return o == null || o.EntityId != _drCon;
        }

        // Full size connector on the main grid, switched on, without Ignore in the name.
        bool DroneFits(IMyShipConnector c) { return DroneBad(c) == ""; }

        // What is wrong with the connector, "" = nothing, null = it is not for the drone at all.
        string DroneBad(IMyShipConnector c)
        {
            if (c.Closed || !Ours(c) || c.CustomName.Contains(IgnoreTag)) return null;
            if (c.CubeGrid.GridSizeEnum != MyCubeSize.Large || c.BlockDefinition.SubtypeId.EndsWith("Small")) return null;
            if (c.CubeGrid != (_pit != null && !_pit.Closed ? _pit.CubeGrid : Me.CubeGrid)) return " jest na innym gridzie niz kokpit";
            return !c.IsFunctional ? " uszkodzony" : !c.IsWorking ? " wylaczony albo bez pradu" : c.ThrowOut ? " wyrzuca przedmioty" : "";
        }

        // From the centre of the block to its face, Forward = out.
        MatrixD DroneFace(IMyShipConnector c)
        {
            MatrixD m = c.WorldMatrix;
            Vector3I f = Base6Directions.GetIntVector(c.Orientation.Forward), size = c.Max - c.Min + Vector3I.One;
            m.Translation += m.Forward * (Math.Abs(f.X * size.X + f.Y * size.Y + f.Z * size.Z) * c.CubeGrid.GridSize * 0.5);
            return m;
        }

        // The sphere the drone flies round: with everything on pistons, rotors and hinges and with the ships docked here.
        // self: the ship that asks, it does not stand in its own way. more: the docked drone, for the other ships.
        BoundingSphereD DroneHull(IMyCubeGrid g, IMyCubeGrid self = null, IMyCubeGrid more = null)
        {
            DroneParts();
            var hull = g.WorldVolume;
            foreach (var o in _drGrids) if (o.IsSameConstructAs(g)) { var b = o.WorldVolume; hull.Radius = Math.Max(hull.Radius, Vector3D.Distance(hull.Center, b.Center) + b.Radius); }
            if (more != null) { var b = more.WorldVolume; hull.Radius = Math.Max(hull.Radius, Vector3D.Distance(hull.Center, b.Center) + b.Radius); }
            foreach (var o in _drGuests) { if (IsPart(o, self)) continue; var b = o.WorldVolume; hull.Radius = Math.Max(hull.Radius, Vector3D.Distance(hull.Center, b.Center) + b.Radius); }
            return hull;
        }

        bool IsPart(IMyCubeGrid o, IMyCubeGrid ship) { return ship != null && (o == ship || o.IsSameConstructAs(ship)); }

        void DroneParts()
        {
            _drGrids.Clear();
            for (int i = 0; i < _mech.Count; i++)
            {
                if (_mech[i].Closed) continue;
                _drGrids.Add(_mech[i].CubeGrid);
                if (_mech[i].TopGrid != null) _drGrids.Add(_mech[i].TopGrid);
            }
        }

        // Who is docked to this ship and to the ships docked here. Only looks at the blocks it already knows.
        long DroneSig()
        {
            long sig = _drCon;
            for (int k = 0; k < 2; k++)
            {
                var l = k == 0 ? _cons : _drGCon;
                for (int i = 0; i < l.Count; i++)
                {
                    if (l[i].Closed || l[i].Status != MyShipConnectorStatus.Connected) continue;
                    var o = l[i].OtherConnector;
                    sig = sig * 31 + i + (o != null ? o.EntityId : 1);
                }
                sig = sig * 31 + 7;
            }
            for (int i = 0; i < _drGMech.Count; i++)
                sig = sig * 31 + (_drGMech[i].Closed || _drGMech[i].TopGrid == null ? 1 : _drGMech[i].TopGrid.EntityId);
            return sig;
        }

        // Somebody docked or left: collects the grids of all the ships that hang on this one, except the drone. True = it changed.
        bool DroneGuests()
        {
            if (DroneSig() == _drSig) return false;
            _drGuests.Clear();
            // Straight from the connectors: the blocks of a ship of another player are not on the list below.
            for (int i = 0; i < _cons.Count; i++)
            {
                if (_cons[i].Closed || _cons[i].Status != MyShipConnectorStatus.Connected) continue;
                var o = _cons[i].OtherConnector;
                if (o != null && o.EntityId != _drCon && !o.IsSameConstructAs(Me)) _drGuests.Add(o.CubeGrid);
            }
            // What the ships have on pistons and rotors, and the ships docked to them.
            var con = _drGCon;
            var mech = _drGMech;
            GridTerminalSystem.GetBlocksOfType(con, b => !b.IsSameConstructAs(Me));
            GridTerminalSystem.GetBlocksOfType(mech, b => !b.IsSameConstructAs(Me));
            IMyShipConnector drone = null;
            for (int i = 0; i < con.Count; i++) if (con[i].EntityId == _drCon) drone = con[i];
            for (int i = 0; i < con.Count; i++)
            {
                if (drone != null && con[i].IsSameConstructAs(drone)) continue;
                _drGuests.Add(con[i].CubeGrid);
                var o = con[i].Status == MyShipConnectorStatus.Connected ? con[i].OtherConnector : null;
                if (o != null && o.EntityId != _drCon && !o.IsSameConstructAs(Me) && (drone == null || !o.IsSameConstructAs(drone))) _drGuests.Add(o.CubeGrid);
            }
            for (int i = 0; i < mech.Count; i++)
                if (drone == null || !mech[i].IsSameConstructAs(drone)) { _drGuests.Add(mech[i].CubeGrid); if (mech[i].TopGrid != null) _drGuests.Add(mech[i].TopGrid); }
            _drSig = DroneSig();
            _drCheck = -1e9;                   // every way out is checked anew
            for (int i = 0; i < _docks.Count; i++) _docks[i].Check = -1e9;
            return true;
        }

        // Nothing of this ship and of the ships docked to it stands between the connector and the place where the drone lines up.
        // Otherwise b0..b1 say where.
        bool DroneClear(IMyShipConnector c, out double b0, out double b1, Dock s = null)
        {
            IMyCubeGrid self = s != null ? DockGrid(s.Con) : null, drone = s != null ? DockGrid(_drCon) : null;
            double half = s != null ? s.Half : 1.25, len = s != null ? s.Len : 5;
            MatrixD m = DroneFace(c);
            DroneGuests();
            var hull = DroneHull(c.CubeGrid, self, drone);
            Vector3D x = m.Translation - hull.Center;
            double b = x.Dot(m.Forward), q = b * b - x.LengthSquared() + Math.Pow(hull.Radius + 15, 2);
            double end = Math.Max(30, q > 0 ? Math.Sqrt(q) - b : 0) + len;    // StandDist of the drone, plus its tail
            b0 = 1e9; b1 = -1e9;
            DroneLane(c.CubeGrid, m, end, false, (s != null ? s.Been : _drBeen).Contains(c.EntityId), ref b0, ref b1, half < 1.3, half, len + 0.5);
            foreach (var g in _drGrids) if (g != c.CubeGrid) DroneLane(g, m, end, g.GridSizeEnum == MyCubeSize.Small, false, ref b0, ref b1, false, half);
            foreach (var g in _drGuests) if (!IsPart(g, self)) DroneLane(g, m, end, true, false, ref b0, ref b1, false, half);
            if (drone != null) DroneLane(drone, m, end, true, false, ref b0, ref b1, false, half);
            return b1 < 0;
        }

        // Where the grid stands in the lane of the ship (the drone: 2.5 m wide), with a margin. box: the whole box of the grid counts, not its single blocks.
        // been: the drone fits there, turned as it was, so the blocks beside the lane do not count over the length of the drone.
        // own: the grid of the connector. A block diagonally beside the connector is no obstacle: the drone is as wide as one block and comes in square to the grid.
        void DroneLane(IMyCubeGrid g, MatrixD m, double end, bool box, bool been, ref double b0, ref double b1, bool own = false, double half = 1.25, double len = 5.5)
        {
            // The lane in the axes of the grid: between t0 and t1 it runs through the box of the grid.
            MatrixD inv = MatrixD.Transpose(g.WorldMatrix.GetOrientation());
            Vector3D a = Vector3D.TransformNormal(m.Translation - g.WorldMatrix.Translation, inv), d = Vector3D.TransformNormal(m.Forward, inv);
            Vector3D r = Vector3D.TransformNormal(m.Right, inv), w = Vector3D.TransformNormal(m.Up, inv);
            double s = g.GridSize, t0 = 0.2, t1 = end;
            Vector3D lo = ((Vector3D)g.Min - 0.5) * s - half - 0.75, hi = ((Vector3D)g.Max + 0.5) * s + half + 0.75;
            for (int k = 0; k < 3; k++)
            {
                double ak = a.GetDim(k), dk = d.GetDim(k), l = lo.GetDim(k), h = hi.GetDim(k);
                if (Math.Abs(dk) < 1e-6) { if (ak < l || ak > h) return; continue; }
                double u = (l - ak) / dk, v = (h - ak) / dk;
                t0 = Math.Max(t0, Math.Min(u, v)); t1 = Math.Min(t1, Math.Max(u, v));
            }
            if (t0 > t1) return;
            // A part turned on a rotor or hinge: its cells lie askew to the lane, so its box counts.
            if (box || d.AbsMax() < 0.9999 || r.AbsMax() < 0.9999) { b0 = Math.Min(b0, t0); b1 = Math.Max(b1, t1); return; }
            int n = (int)Math.Ceiling((half + 0.45) / 1.7 - 1e-6);     // half: half of the width of the ship
            r *= (half + 0.45) / n; w *= (half + 0.45) / n;
            for (double t = t0; ; t = Math.Min(t + 1.2, t1))          // the cells are 2.5 m: none slips through
            {
                for (int i = -n; i <= n; i++)
                    for (int j = -n; j <= n; j++)
                        if (!(been && t < len && (i != 0 || j != 0)) && !(own && t < 2.4 && i != 0 && j != 0) && g.CubeExists(Vector3I.Round((a + d * t + r * i + w * j) / s)))
                        {
                            b0 = Math.Min(b0, t - 1.2); b1 = Math.Max(b1, t + 1.2);
                        }
                if (t >= t1) return;
            }
        }

        // For the PB panel.
        string DroneText()
        {
            if (_drCon == 0) return "nie slysze drona na " + DroneChannel + ": sprawdz, czy skrypt drona dziala, czy ma antene i tego samego wlasciciela";
            if (_drPort == null) return _drWhy == null ? "sprawdzam porty" : "brak wolnego connectora z wolnym wylotem" + _drWhy;
            string others = _drWhy == null ? ", sprawdzam inne" : ", nie ma innego wolnego" + _drWhy;
            if (_drPort.Closed) return "connector zniknal" + others;
            if (!_drPort.IsFunctional) return _drPort.CustomName + (_time - _drWay < 20 ? ", USZKODZONY, dron sie cofa" : ", USZKODZONY" + others);
            string t = _drPort.CustomName;
            if (_time - _drHeard > 60) return t + ", dron milczy od " + ((_time - _drHeard) / 60).ToString("0") + " min";
            if (DroneHost(_drCon) != null) t += _drShut && DroneAsks() ? ", dron w porcie, WYLOT ZASLONIETY" : ", dron w porcie";
            else if (DroneTaken(_drPort)) t += _time - _drWay < 20 ? ", ZAJETY, dron sie cofa" : ", ZAJETY" + others;
            else if (_drShut) t += ", WYLOT ZASLONIETY" + (DroneAsks() && _time - _drWay > 20 ? others : "");
            else if (!DroneFits(_drPort)) t += ", nie nadaje sie (wylaczony, Ignore, wyrzuca przedmioty albo inny grid)" + others;
            else t += ", wolny";
            return !DroneAsks() ? t : t + (_drNo.Length > 0 ? ", dron czeka: " + _drNo : ", statek stoi dla drona");
        }

        // ---------- other ships, on DockChannel; the protocol for their scripts is in docs/dock-protocol.md ----------

        class Dock
        {
            public long Con, Src;              // its connector and its PB
            public string Name = "statek";
            public double Half, Len;           // m: half of the width across the connector, length behind it
            public IMyShipConnector P;         // given to it
            public double Heard, Since, Ask = -1e9, Way = -1e9, Sent = -1e9, Check = -1e9, ScanT = -1e9;
            public int Scan = -1;
            public bool Shut;
            public double B0, B1;
            public string No = "", Why = "", WhyNew = "";
            public HashSet<long> Been = new HashSet<long>();
        }

        IMyBroadcastListener _dkIn;
        readonly List<Dock> _docks = new List<Dock>();
        long _turn, _turnLast;                 // the ship that may fly now: one at a time
        double _turnT = -1e9, _turn0, _turnEnd = -1e9;
        bool _dkWork;                          // one check of a way out per run

        bool DockAsks(Dock s) { return s.P != null && _time - s.Ask < 5; }
        bool DockWay(Dock s) { return _time - s.Way < 5; }

        void DockTick()
        {
            if (_dkIn == null) _dkIn = IGC.RegisterBroadcastListener(DockChannel + ".ask");
            while (_dkIn.HasPendingMessage)
            {
                // Its connector, its base (0 = unknown), the port it knows, flags like those of the drone, half width, length.
                var q = _dkIn.AcceptMessage();
                if (!(q.Data is MyTuple<long, long, long, int, double, double>)) continue;
                var d = (MyTuple<long, long, long, int, double, double>)q.Data;
                bool mine = d.Item2 == Me.EntityId;
                var host = DroneHost(d.Item1);
                if (d.Item1 == 0 || d.Item1 == _drCon || !mine && d.Item2 != 0 && host == null) continue;     // it has another base
                Dock s = null;
                for (int i = 0; i < _docks.Count; i++) if (_docks[i].Con == d.Item1) s = _docks[i];
                if (s == null)
                {
                    for (int i = _docks.Count - 1; i >= 0; i--) if (_time - _docks[i].Heard > 600) _docks.RemoveAt(i);
                    if (_docks.Count > 7) continue;
                    s = new Dock { Con = d.Item1 };
                    _docks.Add(s);
                }
                double half = d.Item5 > 1.25 ? Math.Min(d.Item5, 20) : 1.25, len = d.Item6 > 2.5 ? Math.Min(d.Item6, 100) : 2.5;
                if (half != s.Half || len != s.Len) { s.Half = half; s.Len = len; s.Check = -1e9; }
                s.Src = q.Source; s.Heard = _time;
                int f = d.Item4;
                if (s.P == null || mine && (f & 2) != 0)                         // after a recompile, or it is in front of that one
                    for (int i = 0; i < _cons.Count; i++)
                        if (_cons[i].EntityId == d.Item3 && Ours(_cons[i]) && ((f & 2) != 0 || DroneFits(_cons[i]) && !DockTaken(_cons[i], s))) DockGive(s, _cons[i]);
                if ((f & 4) != 0) s.Been.Add(d.Item3);
                else if ((f & 1) != 0 && host == null && s.Been.Remove(d.Item3)) s.Check = -1e9;
                s.Way = mine && (f & 2) != 0 ? _time : -1e9;
                if (mine && (f & 1) != 0 && s.P != null && s.P.EntityId == d.Item3) { if (_time - s.Ask > 5) s.Since = _time; s.Ask = _time; }
                else s.Ask = -1e9;
            }
            _dkWork = false;
            for (int i = 0; i < _docks.Count; i++)
            {
                var s = _docks[i];
                if (_time - s.Heard > 60) continue;
                DockPick(s);
                if (_time - s.Sent < (DockAsks(s) || DockWay(s) ? 0.1 : 1)) continue;
                s.Sent = _time;
                if (s.P == null || s.P.Closed) { IGC.SendUnicastMessage(s.Src, DockChannel + ".port", NoPort()); continue; }
                bool docked = DroneHost(s.Con) != null, works = s.P.IsWorking && (docked || DroneFits(s.P) && !DockTaken(s.P, s)), ok = false;
                s.No = !DockAsks(s) ? "" : BaseNo(s.P);
                if (DockAsks(s) && s.No.Length == 0)
                {
                    // In front of the port it needs the consent also to back out: B0..B1 tell it where it is blocked.
                    if (!works) s.No = "port nie nadaje sie";
                    else if (!DockWay(s) && (s.Shut || s.Check < 0)) s.No = s.Shut ? "wylot zasloniety" : "sprawdzam wylot";
                    else if (!DockTurn(s.Con, DockWay(s))) s.No = "inny statek dokuje";
                    else ok = true;
                }
                IGC.SendUnicastMessage(s.Src, DockChannel + ".port", PortMsg(s.P, DroneHull(s.P.CubeGrid, DockGrid(s.Con), DockGrid(_drCon)), ok, works, s.Shut, s.B0, s.B1));
            }
        }

        // The same rules as for the drone: where it stands, then the one it had, then another free one.
        void DockPick(Dock s)
        {
            var host = DroneHost(s.Con);
            if (host != null) { DockGive(s, host); s.Been.Add(host.EntityId); var g = DockGrid(s.Con); if (g != null) s.Name = g.CustomName; }
            bool alive = s.P != null && !s.P.Closed, fly = DockAsks(s) || DockWay(s);
            bool bad = !alive || host == null && (!DroneFits(s.P) || DockTaken(s.P, s));
            if (alive && !_dkWork && _time - s.Check > (fly ? 3 : 15)) { _dkWork = true; s.Shut = !DroneClear(s.P, out s.B0, out s.B1, s); s.Check = _time; }
            if (host != null || alive && _time - s.Way < 20 || !bad && !s.Shut) { s.Scan = -1; s.Why = ""; return; }
            if (_dkWork) return;
            if (s.Scan < 0) { if (_time - s.ScanT < 5) return; s.Scan = 0; s.WhyNew = ""; }
            if (s.Scan >= _cons.Count) { s.Scan = -1; s.ScanT = _time; s.Why = s.WhyNew; if (bad) s.P = null; return; }
            var c = _cons[s.Scan++];
            string no = DroneBad(c);
            if (no == null) return;
            double b0 = 0, b1;
            if (no.Length == 0 && DockTaken(c, s)) no = " zajety";
            if (no.Length == 0) { _dkWork = true; if (!DroneClear(c, out b0, out b1, s)) no = " ma zasloniety wylot " + Math.Max(0, b0).ToString("0") + " m od portu"; }
            if (no.Length > 0) { s.WhyNew += ", " + c.CustomName + no; return; }
            DockGive(s, c); s.Shut = false; s.Check = _time; s.Scan = -1; s.Why = "";
        }

        void DockGive(Dock s, IMyShipConnector c)
        {
            if (c == s.P) return;
            s.P = c; s.Ask = s.Sent = s.Check = -1e9; s.Shut = false;            // it has to ask for the new one
        }

        // Another ship stands there, or it is kept for one: for the drone while it is heard, for the others while they ask.
        bool DockTaken(IMyShipConnector c, Dock s)
        {
            if (c.Status == MyShipConnectorStatus.Connected) { var o = c.OtherConnector; return o == null || o.EntityId != s.Con; }
            bool asks = DockAsks(s);
            if (c == _drPort && DronePort && _drCon != 0 && _time - _drHeard < 60 && !(asks && s.P == c)) return true;
            for (int i = 0; i < _docks.Count; i++)
            {
                var o = _docks[i];
                if (o == s || o.P != c) continue;
                if (DockWay(o) || DockAsks(o) && (!asks || s.P != c || o.Since < s.Since || o.Since == s.Since && i < _docks.IndexOf(s))) return true;
            }
            return false;
        }

        // The grid of the ship while it is docked here.
        IMyCubeGrid DockGrid(long con)
        {
            var h = con != 0 ? DroneHost(con) : null;
            return h != null ? h.OtherConnector.CubeGrid : null;
        }

        // One ship flies at a time. The one in front of its port goes on in any case; the one that only holds the others up loses its turn after 2 min.
        bool DockTurn(long con, bool way)
        {
            if (_time - _turnT > 5) _turn = 0;
            if (_turn == con && !way && _time - _turn0 > 120) { _turn = 0; _turnLast = con; _turnEnd = _time; }
            if (_turn == 0 && !(con == _turnLast && _time - _turnEnd < 5)) { _turn = con; _turn0 = _time; }
            if (_turn == con) _turnT = _time;
            return _turn == con || way;
        }

        string DockText()
        {
            string t = "";
            for (int i = 0; i < _docks.Count; i++)
            {
                var s = _docks[i];
                t += (i > 0 ? "\n" : "") + "Port dla " + s.Name + ": ";
                if (_time - s.Heard > 60) t += "milczy od " + ((_time - s.Heard) / 60).ToString("0") + " min";
                else if (s.P == null || s.P.Closed) t += "brak wolnego" + s.Why;
                else t += s.P.CustomName + (DroneHost(s.Con) != null ? ", w porcie" : s.Shut ? ", WYLOT ZASLONIETY" + s.Why : "") + (!DockAsks(s) ? "" : s.No.Length > 0 ? ", czeka: " + s.No : ", ma zgode");
            }
            return t;
        }

        // The antenna has to reach the drone.
        void DroneRadio()
        {
            var ants = new List<IMyRadioAntenna>();
            GridTerminalSystem.GetBlocksOfType(ants, a => a.IsSameConstructAs(Me) && !a.CustomName.Contains(IgnoreTag));
            for (int i = 0; i < ants.Count; i++)
            {
                ants[i].Enabled = true; ants[i].EnableBroadcasting = true;
                if (ants[i].Radius < DroneRange) ants[i].Radius = DroneRange;
            }
        }

        bool Ours(IMyTerminalBlock b) { return !b.Closed && b.IsSameConstructAs(Me); }   // not on a part undocked since Refresh

        // A Move block flies the ship now: running away, or on a route set by hand.
        bool Fleeing()
        {
            bool mover = false;
            for (int i = 0; i < _moves.Count; i++)
            {
                var m = _moves[i];
                if (!Ours(m) || !m.IsWorking) continue;
                mover = true;
                if (m.IsAutoPilotEnabled && m.CurrentWaypoint != null) return true;
            }
            for (int i = 0; mover && i < _defs.Count; i++) if (Ours(_defs[i]) && _defs[i].IsWorking && _defs[i].IsFleeing) return true;
            return false;
        }

        string FleeState()
        {
            if (Fleeing()) return "LECI";
            bool move = false, def = false, never = true;
            for (int i = 0; i < _moves.Count; i++)
            {
                var m = _moves[i];   // works, or will be switched on
                if (Ours(m) && (m.IsWorking || !_away && !m.Enabled && m.IsFunctional && !m.CustomName.Contains(IgnoreTag))) move = true;
            }
            for (int i = 0; i < _defs.Count; i++) if (Ours(_defs[i]) && _defs[i].IsWorking) { def = true; if (_defs[i].FleeTrigger != FleeTrigger.Never) never = false; }
            if (!AwayControl) return "nie, AwayControl = false";
            if (!_away && !_eye) return "nie, brak dzialajacego sensora";
            string h = Held();
            if (h.Length > 0) return "nie, " + h;
            if (!def) return "nie, blok Defensive nie dziala";
            if (never) return "nie, Flee trigger = Never";
            if (!move) return "nie, blok Move nie dziala";
            return _away ? "gotowa" : "czeka, az nikogo nie bedzie";
        }

        // =====================================================================
        // Cabin: acts only when the pilot sits down or stands up, so the doors and vents
        // can still be switched by hand in between.
        // =====================================================================

        bool _seated, _fill;   // _fill: the oxygen waits for the doors
        readonly List<IMyDoor> _toShut = new List<IMyDoor>();   // open when the pilot sat down, not shut yet
        double _emptyT = -1;   // when to pump the oxygen out, -1 = not planned

        void CabinTick()
        {
            if (_pit == null || _pit.Closed) return;
            bool sits = _pit.IsUnderControl;
            if (sits && !_seated)
            {
                _emptyT = -1; _fill = true; _toShut.Clear();
                for (int i = 0; i < _doors.Count; i++) if (!_doors[i].Closed && _doors[i].Status != DoorStatus.Closed) _toShut.Add(_doors[i]);
                if (_toShut.Count > 0) Vents(false, false);   // off: no oxygen into an open cabin, none pumped out of a tight one
            }
            else if (!sits && _seated) { _emptyT = _time + CabinDelay; _fill = false; _toShut.Clear(); }
            _seated = sits;
            for (int i = _toShut.Count - 1; i >= 0; i--)   // repeat until each of them has really shut
            {
                var d = _toShut[i];
                if (d.Closed || d.Status == DoorStatus.Closed) _toShut.RemoveAt(i);
                else if (d.Status != DoorStatus.Closing) d.CloseDoor();
            }
            if (_fill && DoorsShut()) { _fill = false; Vents(false); }
            if (_emptyT >= 0 && _time >= _emptyT) { _emptyT = -1; Vents(true); }
        }

        void Vents(bool empty, bool on = true)
        {
            for (int i = 0; i < _vents.Count; i++)
            {
                var a = _vents[i];
                if (a.Closed) continue;
                if (on) a.Depressurize = empty;   // before switching it on
                a.Enabled = on;
            }
        }

        bool DoorsShut()
        {
            for (int i = 0; i < _doors.Count; i++) if (!_doors[i].Closed && _doors[i].Status != DoorStatus.Closed) return false;
            return true;
        }

        // What the first working vent sees in its room. few = the same for the small screen, o = oxygen level, -1 = not known.
        string Cabin(out Color c, out string few, out double o)
        {
            c = CGray; o = -1;
            for (int i = 0; i < _vents.Count; i++)
            {
                var a = _vents[i];
                if (a.Closed) continue;
                if (!DoorsShut()) { c = CYellow; few = "drzwi"; return _toShut.Count > 0 ? "zamyka drzwi" : "drzwi otwarte"; }
                if (!a.IsWorking) continue;
                if (!a.CanPressurize) { c = CRed; few = "dziura"; return "nieszczelna"; }
                o = a.GetOxygenLevel(); few = Pct(o);
                if (!a.Depressurize) { c = Level(o, 0.3); return "tlen " + few; }
                if (o < 0.01) return "bez tlenu";
                c = CYellow;
                if (_o2Cap <= 0) { few = "brak zb."; return "brak zbiornika"; }
                if (_o2Free < _o2Cap * 0.001) { few = "pelny zb."; return "zbiornik pelny"; }   // no room in the tanks: the oxygen stays
                return "odsysa " + few;
            }
            few = "brak";
            return "brak went.";
        }

        // Thrusters work, but no tank can feed them (a generator may, too slowly for full thrust): no promise.
        bool StopUnsure { get { return _h2L <= 0 && _stopH2 > 0; } }
        bool StopShort { get { return _h2L > 0 && _speed > 2 && _stopH2 * StopReserve > _h2L; } }

        void Alarms()
        {
            _alarms.Clear();
            if (_noBrake && _speed > 2) _alarms.Add("NIE WYHAMUJE");
            if (StopUnsure && _speed > 2) _alarms.Add("HAMOWANIE NIEPEWNE");
            if (StopShort) _alarms.Add("MALO H2 NA STOP");
            if (_o2 >= 0 && _o2 < O2Alarm) _alarms.Add("MALO O2");
            if (_batPct >= 0 && _batPct < BatAlarm) _alarms.Add("SLABA BATERIA");
            if (_h2 >= 0 && _h2 < H2Alarm) _alarms.Add("MALO H2");
        }

        void BuildText()
        {
            _sb.Clear();
            _sb.Append("StartShip\n").Append(_missing);
            for (int i = 0; i < _alarms.Count; i++) _sb.Append("! ").Append(_alarms[i]).Append('\n');
            _sb.Append("Slonce: ").Append(_on ? _sunMsg : "wyl (argument slonce albo gora)").Append(", moc ").Append(Pct(_light)).Append('\n');
            if (_cmd.Length > 0) _sb.Append("Polecenie: ").Append(_cmd).Append('\n');
            _sb.Append("Bateria ").Append(Pct(_batPct)).Append("  ").Append(Pw(_batNet, true)).Append("  ").Append(BatTime()).Append('\n');
            _sb.Append("Panele ").Append(Pw(_solarMW)).Append(", pobor ").Append(Pw(_useMW)).Append('\n');
            if (_reWhy.Length > 0) _sb.Append("Reaktor: ").Append(_reOn ? "wl, " : "wyl, ").Append(_reWhy).Append(", ").Append(Pw(_reMW)).Append(", uran ").Append(Uran()).Append('\n');
            _sb.Append("O2 ").Append(Pct(_o2)).Append(", H2 ").Append(Pct(_h2)).Append(", lod ").Append(Kg(_iceKg)).Append('\n');
            _sb.Append("Jedzenie ").Append(_foodN.ToString("0")).Append(" szt., sytosc ").Append(Pct(_food)).Append(", algi ").Append(_algaeN.ToString("0")).Append('\n');
            if (_stockMsg.Length > 0) _sb.Append("Produkcja: ").Append(_stockMsg).Append('\n');
            if (_jam.Length > 0) _sb.Append("Zapchane: ").Append(_jam).Append('\n');
            if (_lack.Length > 0) _sb.Append("Brakuje: ").Append(_lack).Append('\n');
            if (_botIn + _botOut > 0) _sb.Append("Butle: ").Append(_botIn.ToString("0")).Append(" w zbiornikach, ").Append(_botOut.ToString("0")).Append(" poza\n");
            if (_sens.Count > 0) _sb.Append("Ludzie: sensor ").Append(_nSens).Append(", fotele ").Append(_nSeat).Append(_away ? ", oszczedzanie, wylaczone " + _offIds.Count + (_poor ? ", brak energii na rafinerie" : "") : "").Append('\n');
            if (AwayFlee && _moves.Count > 0) _sb.Append("Ucieczka: ").Append(FleeState()).Append('\n');
            _sb.Append("Generator: ").Append(_genOn ? "wl, " : "wyl, ").Append(_genWhy).Append('\n');
            if (_gyroPct > 0) _sb.Append("Zyroskop: moc ").Append(Pct(_gyroPct)).Append('\n');
            Color cc; string few; double lv;
            _sb.Append("Kabina: ").Append(Cabin(out cc, out few, out lv)).Append('\n');
            _sb.Append("Stop: ").Append(_noBrake ? "nie wyhamuje" : (StopUnsure ? "niepewne, " : "") + Dist(_stopM) + ", " + _stopS.ToString("0.0") + " s").Append(", masa ").Append(Kg(_mass)).Append('\n');
            _text = _sb.ToString();
        }

        string BatTime()
        {
            if (_batMax <= 0 || Math.Abs(_batNet) < 0.0005) return "";
            return _batNet > 0 ? "pelna " + Dur((_batMax - _batMWh) / _batNet * 60) : "pusta " + Dur(_batMWh / -_batNet * 60);
        }

        // =====================================================================
        // Cockpit screens (sprites)
        // =====================================================================

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45),
            CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125),
            CBarBg = new Color(35, 40, 45), CSun = new Color(255, 180, 30);

        IMyTextSurface Screen(IMyTerminalBlock b, int i)
        {
            var p = b as IMyTextSurfaceProvider;
            if (p == null || b.Closed || i < 0 || i >= p.SurfaceCount) return null;
            var s = p.GetSurface(i);
            if (s.ContentType != ContentType.SCRIPT) s.ContentType = ContentType.SCRIPT;
            if (!string.IsNullOrEmpty(s.Script)) s.Script = "";
            if (s.ScriptBackgroundColor != Color.Black) s.ScriptBackgroundColor = Color.Black;
            return s;
        }

        int _tick;
        int _phase;   // odd = the empty sprite, see Open
        readonly int[] _slow = new int[4];   // drawings of each slow screen
        bool _redraw = true;   // all of them now
        string _alarmWas = "";

        readonly Dictionary<string, double> _shown = new Dictionary<string, double>();   // when each alarm was last on the screen
        string _cur = "";
        double _curT;
        bool _came;   // an alarm has just appeared

        // All of them when one has just appeared (it may be gone in a second) and when the seat is empty (the screen will not change
        // for a while). Otherwise one by one, 2 s each, next is always the one not seen for the longest time.
        string Alarm()
        {
            if (_came || !_pit.IsUnderControl) return string.Join(", ", _alarms);
            string next = ""; double seen = double.MaxValue;
            for (int i = 0; i < _alarms.Count; i++)
            {
                double t;
                if (!_shown.TryGetValue(_alarms[i], out t)) t = -1e9;
                if (_alarms[i] != _cur && t < seen) { seen = t; next = _alarms[i]; }
            }
            if (next.Length > 0 && (!_alarms.Contains(_cur) || _time - _curT > 1.9)) { _cur = next; _curT = _time; }
            _shown[_cur] = _time;
            return _cur;
        }

        // The slow screens take turns, one kind in a second.
        void Draw()
        {
            string al = string.Join(",", _alarms);
            bool all = _redraw, news = all || al != _alarmWas, sits = _pit != null && !_pit.Closed && _pit.IsUnderControl;
            _came = false;
            for (int i = 0; i < _alarms.Count; i++) if (!("," + _alarmWas + ",").Contains("," + _alarms[i] + ",")) _came = true;
            _redraw = false; _alarmWas = al;
            int turn = _tick++ % SlowSec;
            IMyTextSurface s;
            if (sits || news || turn == 0)
            {
                _phase = sits ? _run / 30 : ++_slow[0];
                s = Screen(_pit, ScrFlight); if (s != null) HudFlight(s);
                s = Screen(_pit, ScrEnergy); if (s != null) HudEnergy(s);
                s = Screen(_pit, ScrSun); if (s != null) HudSun(s);
                s = Screen(_pit, ScrGas); if (s != null) HudGas(s);
                s = Screen(_pit, ScrFarm); if (s != null) HudFarm(s);
            }
            // Screen 1 of these blocks is the keyboard.
            if (PbScreen && (news || turn == 1) && !Me.CustomName.Contains(IgnoreTag)) { _phase = ++_slow[1]; s = Screen(Me, 0); if (s != null) HudPb(s); }
            if (KitchenScreen && (all || turn == 2))
            {
                _phase = ++_slow[2];
                for (int i = 0; i < _kitchens.Count; i++) if (MayDraw(_kitchens[i])) { s = Screen(_kitchens[i], 0); if (s != null) HudKitchen(s); }
            }
            if (KitScreen && (all || turn == 3))
            {
                _phase = ++_slow[3];
                for (int i = 0; i < _kits.Count; i++) if (MayDraw(_kits[i])) { s = Screen(_kits[i], 0); if (s != null) HudKit(s); }
            }
        }

        bool MayDraw(IMyTerminalBlock b) { return Ours(b) && b.IsFunctional && !b.CustomName.Contains(IgnoreTag); }

        void HudKitchen(IMyTextSurface s)
        {
            RectangleF v;
            var f = Open(s, out v);
            Color c = _food < 0.5 ? CRed : _food < 1.5 ? CYellow : CGreen;
            Tile(f, s, v, 4, 0, "MyObjectBuilder_ConsumableItem/MealPack_SteakDinner", -1, c, _foodN.ToString("0") + " szt.");
            Tile(f, s, v, 4, 1, "MyObjectBuilder_ConsumableItem/MealPack_Burrito", _food / 3, c, Pct(_food));
            Tile(f, s, v, 4, 2, "MyObjectBuilder_PhysicalObject/Algae", _algPct, CWhite, _algaeN.ToString("0"), true);
            Tile(f, s, v, 4, 3, "MyObjectBuilder_Ore/Ice", -1, _iceKg > 0 ? CWhite : CRed, _iceKg > 0 ? Kg(_iceKg) : "brak");
            f.Dispose();
        }

        readonly List<KeyValuePair<double, IMyTerminalBlock>> _hurt = new List<KeyValuePair<double, IMyTerminalBlock>>();   // damaged or unfinished, worst first

        // Blocks with a terminal only: the PB cannot see armor.
        void Damage()
        {
            _hurt.Clear();
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (!Ours(b) || b.CubeGrid == null) continue;
                var sl = b.CubeGrid.GetCubeBlock(b.Position);
                if (sl == null || sl.MaxIntegrity <= 0) continue;
                double left = (sl.BuildIntegrity - sl.CurrentDamage) / sl.MaxIntegrity;
                if (left < 0.99) _hurt.Add(new KeyValuePair<double, IMyTerminalBlock>(left, b));
            }
            _hurt.Sort((x, y) => x.Key.CompareTo(y.Key));
        }

        void HudPb(IMyTextSurface s)
        {
            RectangleF v; float h;
            Damage();
            bool al = _alarms.Count > 0;
            var f = Frame(s, al ? string.Join(", ", _alarms) : "STAN STATKU", al ? CRed : CCyan, 12, out v, out h);
            string fl = _moves.Count > 0 && AwayFlee ? FleeState() : "brak AI Move", pr = _stockMsg.Length > 0 ? _stockMsg : "wyl";
            int cut = pr.IndexOf(", ");
            Line(f, s, v, h, 0, "SUN", "", -1, _on ? CWhite : CGray, _on ? _sunMsg : "wyl");
            Line(f, s, v, h, 1, "IconHydrogen", "generator", -1, _genOn ? CGreen : CWhite, _genWhy);
            Line(f, s, v, h, 2, "", "ludzie", -1, CWhite, (_nSens + _nSeat > 0 ? "sensor " + _nSens + ", fotel " + _nSeat : "nikogo") + (_away ? " / ECO" : ""));
            Line(f, s, v, h, 3, "", "ucieczka", -1, fl.StartsWith("nie") ? CYellow : fl == "LECI" ? CRed : CGreen, fl.StartsWith("czeka") ? "w eco" : fl);
            Line(f, s, v, h, 4, "", "produkcja", -1, CWhite, cut > 0 && !pr.StartsWith("stoi") ? pr.Substring(0, cut) : pr);
            if (_jam.Length > 0) Line(f, s, v, h, 5, "", "zapchane", -1, CRed, _jam);
            else Line(f, s, v, h, 5, "", "brakuje", -1, _lack.Length > 0 ? CYellow : CGray, _lack.Length > 0 ? _lack : "-");
            Box(f, "SquareSimple", v.Center.X, v.Y + h * 6, v.Width * 0.94f, 2, CGray);
            Line(f, s, v, h, 6, "", "uszkodzone", -1, _hurt.Count > 0 ? CYellow : CGreen, _hurt.Count > 0 ? _hurt.Count.ToString() : "nic");
            for (int i = 0; i < 5 && i < _hurt.Count; i++)
            {
                var b = _hurt[i].Value;
                Color c = b.IsFunctional ? CYellow : CRed;   // red = does not work
                float cy = v.Y + h * (7.5f + i);
                Txt(f, s, b.CustomName, v.X + v.Width * 0.03f, cy, v.Width * 0.72f, h * 0.62f, c, TextAlignment.LEFT);
                Txt(f, s, Pct(_hurt[i].Key), v.Right - v.Width * 0.03f, cy, v.Width * 0.18f, h * 0.62f, c, TextAlignment.RIGHT);
            }
            f.Dispose();
        }

        // Survival kit: supplies to read while standing at it. Idea and layout by a friend of Paolo (SEAI).
        void HudKit(IMyTextSurface s)
        {
            RectangleF v;
            var f = Open(s, out v);
            Color line = new Color(40, 78, 93);
            Txt(f, s, "ZAPASY STATKU", v.Center.X, v.Y + v.Height * 0.065f, v.Width * 0.93f, v.Height * 0.075f, CWhite, TextAlignment.CENTER);
            Box(f, "SquareSimple", v.Center.X, v.Y + v.Height * 0.13f, v.Width * 0.92f, 2, line);
            Box(f, "SquareSimple", v.Center.X, v.Y + v.Height * 0.55f, v.Width * 0.92f, 2, line);
            Box(f, "SquareSimple", v.Center.X, v.Y + v.Height * 0.56f, 2, v.Height * 0.8f, line);
            KitCell(f, s, v, 0, "H2 / WODOR", _h2St, Pct(_h2), _h2 < 0 ? (_h2St == 2 ? "uszkodzony" : "brak zbiornika") : Litres(_h2All), Level(_h2, H2Alarm));
            KitCell(f, s, v, 1, "O2 / TLEN", _o2St, Pct(_o2), _o2 < 0 ? (_o2St == 2 ? "uszkodzony" : "brak zbiornika") : Litres(_o2All), Level(_o2, O2Alarm));
            KitCell(f, s, v, 2, "PRAD / BATERIE", _batSt, Pct(_batPct), _batPct < 0 ? (_batSt == 2 ? "uszkodzona" : "brak baterii") : _batMWh >= 1 ? _batMWh.ToString("0.00") + " MWh" : (_batMWh * 1000).ToString("0") + " kWh", Level(_batPct, BatAlarm));
            KitCell(f, s, v, 3, "JEDZENIE", 0, _foodN.ToString("0") + " szt.", "algi: " + _algaeN.ToString("0"), _food < 0.5 ? CRed : _food < 1.5 ? CYellow : CGreen);
            f.Dispose();
        }

        // Cell n of 2 x 2: name (or what is wrong with the blocks), big value, note.
        void KitCell(MySpriteDrawFrame f, IMyTextSurface s, RectangleF v, int n, string name, int state, string value, string note, Color c)
        {
            float x = v.X + v.Width * (n % 2 == 0 ? 0.26f : 0.74f), y = v.Y + v.Height * (n < 2 ? 0.2f : 0.62f), w = v.Width * 0.43f, h = v.Height;
            if (state > 0) { name = name.Substring(0, name.IndexOf(' ')) + (state == 2 ? " / NIE DZIALA" : " / STOCKPILE"); if (c != CRed) c = CYellow; }
            if (value == "-") c = CGray;
            Txt(f, s, name, x, y, w, h * 0.068f, state > 0 ? CYellow : CWhite, TextAlignment.CENTER);
            Txt(f, s, value, x, y + h * 0.13f, w, h * 0.18f, c, TextAlignment.CENTER);
            Txt(f, s, note, x, y + h * 0.265f, w, h * 0.073f, CGray, TextAlignment.CENTER);
        }

        void HudFlight(IMyTextSurface s)
        {
            RectangleF v; float h;
            bool al = _alarms.Count > 0;
            var f = Frame(s, al ? Alarm() : "LOT", al ? CRed : CCyan, 4, out v, out h);
            Line(f, s, v, h, 0, "", "predkosc", -1, CWhite, _speed.ToString("0.0") + " m/s");
            Color c = _noBrake || StopShort ? CRed : StopUnsure ? CYellow : CGreen;
            Line(f, s, v, h, 1, "", "hamowanie", -1, c, _noBrake ? "BRAK CIAGU" : (StopUnsure ? "? " : "") + Dist(_stopM) + "  " + _stopS.ToString("0.0") + " s");
            double use = _h2L > 0 ? _stopH2 / _h2L : 0;
            Line(f, s, v, h, 2, "IconHydrogen", "na stop", _noBrake || StopUnsure ? -1 : use, c, _noBrake || StopUnsure ? "?" : (use * 100).ToString("0.0") + "%");
            Line(f, s, v, h, 3, "", "tlumiki", -1, _damp ? CGreen : CYellow, _damp ? "wl" : "WYL - dryf");
            f.Dispose();
        }

        void HudEnergy(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "ENERGIA", CGreen, _reWhy.Length > 0 ? 5 : 4, out v, out h);
            Line(f, s, v, h, 0, "IconEnergy", "", _batPct, Level(_batPct, BatAlarm), Pct(_batPct));
            double sc = Math.Max(Math.Max(_solarMW, _useMW), 0.001);
            Line(f, s, v, h, 1, "SUN", "", _solarMW / sc, CSun, Pw(_solarMW));
            Line(f, s, v, h, 2, "", "pobor", _useMW / sc, _useMW > _solarMW ? CYellow : CGreen, Pw(_useMW));
            Line(f, s, v, h, 3, "", _batNet >= 0 ? "laduje" : "spada", -1, _batNet >= 0 ? CGreen : CYellow, BatTime());
            if (_reWhy.Length > 0) Line(f, s, v, h, 4, "", "reaktor", -1, _reU <= 0 ? CRed : _reOn ? CYellow : CGray, _reU <= 0 ? "brak uranu" : _reOn ? Pw(_reMW) : "wyl, " + Uran());
            f.Dispose();
        }

        // Circle = the view along the panel normal: sun in the middle = panels straight at it, up = nose.
        void HudSun(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, _on && _top ? "SLONCE: GORA" : "SLONCE", _on ? CSun : CGray, 4, out v, out h);
            float d = Math.Min(v.Height * 0.68f, v.Width * 0.44f), cx = v.X + v.Width * 0.25f, cy = v.Y + h * 1.5f;
            Box(f, "CircleHollow", cx, cy, d, d, CGray);
            Box(f, "SquareSimple", cx, cy, d * 0.1f, 2, CGray);
            Box(f, "SquareSimple", cx, cy, 2, d * 0.1f, CGray);
            var p = Panel();
            double ang = -1;
            if (_known && p != null && _pit != null && !_pit.Closed)
            {
                Vector3D n = p.WorldMatrix.Forward, q = Want(_sun, n);
                ang = MathHelper.ToDegrees(Angle(n, q));
                if (_top && Vector3D.Dot(n, _pit.WorldMatrix.Up) < 0) q = -q;   // panels on the belly side: draw the sun, not its opposite
                Vector3D fw = _pit.WorldMatrix.Forward, rt = _pit.WorldMatrix.Right;
                SunIcon(f, cx + (float)Vector3D.Dot(q, rt) * d / 2, cy - (float)Vector3D.Dot(q, fw) * d / 2, d * 0.26f, ang > 90 ? CGray : CSun);   // gray: behind the panels
            }
            float x = v.X + v.Width * 0.52f, w = v.Width * 0.46f;
            double r = _light;
            Txt(f, s, Pct(r), x, v.Y + h * 0.8f, w, h * 1.3f, r > 0.9 ? CGreen : r > 0.5 ? CYellow : CRed, TextAlignment.LEFT);
            Txt(f, s, ang < 0 ? "kat ?" : "kat " + ang.ToString("0") + "\u00b0", x, v.Y + h * 2.1f, w, h * 0.8f, CWhite, TextAlignment.LEFT);
            Txt(f, s, _on ? _sunMsg : "wylaczone", v.Center.X, v.Y + h * 3.5f, v.Width * 0.94f, h * 0.75f, _on ? CWhite : CGray, TextAlignment.CENTER);
            f.Dispose();
        }

        // Small screens: no title, no labels, tiles with an icon and a big value.
        void HudGas(IMyTextSurface s)
        {
            RectangleF v;
            var f = Open(s, out v);
            bool low = _genWhy == "slaba bateria";
            Tile(f, s, v, 6, 0, "IconHydrogen", _h2, Level(_h2, H2Alarm), Pct(_h2));
            Tile(f, s, v, 6, 1, "IconOxygen", _o2, Level(_o2, O2Alarm), Pct(_o2));
            Tile(f, s, v, 6, 2, "MyObjectBuilder_Ore/Ice", -1, _iceKg > 0 ? CWhite : CRed, _iceKg > 0 ? Kg(_iceKg) : "brak");
            Tile(f, s, v, 6, 3, "GEN", -1, _genOn ? CGreen : low ? CYellow : CGray, _genOn ? "wl" : low ? "bateria" : _genWhy == "brak" ? "brak" : "wyl");
            Tile(f, s, v, 6, 4, "MyObjectBuilder_Component/Thrust", -1, _trips < 0 ? CGray : _trips < 1 ? CRed : _trips < 3 ? CYellow : CWhite, _trips < 0 ? "-" : "x" + Math.Floor(_trips).ToString("0"));
            Color c; string few; double o;
            Cabin(out c, out few, out o);
            Tile(f, s, v, 6, 5, "CABIN", o, c, few);
            f.Dispose();
        }

        // Tile n of 4 (2 x 2) or 6 (2 columns on an upright screen, 3 on a wide one). ratio >= 0 fills it like a tank, green = dark green whatever the text color.
        void Tile(MySpriteDrawFrame f, IMyTextSurface s, RectangleF v, int all, int n, string icon, double ratio, Color c, string text, bool green = false)
        {
            int cols = all == 4 || v.Height > v.Width ? 2 : 3;
            float w = v.Width / cols, h = v.Height / (all / cols), cx = v.X + w * (n % cols + 0.5f), y = v.Y + h * (n / cols);
            float iw = w * 0.95f, ih = h * 0.95f, bot = y + h / 2 + ih / 2, ic = Math.Min(h * 0.48f, w * 0.6f), cy = y + h * 0.31f;
            Box(f, "SquareSimple", cx, y + h / 2, iw, ih, CBarBg);
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * ih;
            if (fill > 0.5f) Box(f, "SquareSimple", cx, bot - fill / 2, iw, fill, green ? new Color(CGreen.R / 3, CGreen.G / 3, CGreen.B / 3) : new Color(c.R / 3, c.G / 3, c.B / 3));
            if (icon == "CABIN")   // a hut
            {
                Box(f, "Triangle", cx, cy - ic * 0.25f, ic, ic * 0.42f, c);
                Box(f, "SquareSimple", cx, cy + ic * 0.2f, ic * 0.74f, ic * 0.5f, c);
                Box(f, "SquareSimple", cx, cy + ic * 0.27f, ic * 0.2f, ic * 0.36f, CBarBg);
            }
            else if (icon == "GEN")   // ice -> gas
            {
                Box(f, "MyObjectBuilder_Ore/Ice", cx - ic * 0.42f, cy, ic * 0.7f, ic * 0.7f, CWhite);
                Box(f, "Triangle", cx + ic * 0.02f, cy, ic * 0.24f, ic * 0.2f, c, Math.PI / 2);
                Box(f, "IconHydrogen", cx + ic * 0.45f, cy, ic * 0.66f, ic * 0.66f, CWhite);
            }
            else if (icon[0] == '*')   // made by the sun
            {
                Box(f, icon.Substring(1), cx + ic * 0.12f, cy + ic * 0.08f, ic * 0.84f, ic * 0.84f, CWhite);
                SunIcon(f, cx - ic * 0.45f, cy - ic * 0.27f, ic * 0.46f, CSun);
            }
            else Box(f, icon, cx, cy, ic, ic, CWhite);
            Txt(f, s, text, cx, y + h * 0.75f, iw * 0.94f, h * 0.42f, c, TextAlignment.CENTER);
        }

        // Everything in parts of one farm cycle (1 = a whole piece), so the strength of the light does not matter.
        readonly List<double> _algLeft = new List<double>();   // each farm: what was left to do, -1 = not known yet
        readonly List<double> _algFrom = new List<double>();   // each farm: what was left when the last piece (of any farm) got ready
        double _algPct = -1;   // the bar: how much of the nearest piece is done, -1 = no farm
        bool _algNew;          // a piece got ready: count the stock

        void AlgaeTick()
        {
            while (_algLeft.Count < _algae.Count) { _algLeft.Add(-1); _algFrom.Add(1); }
            double next = -1; int near = -1; bool any = false, ready = false;
            for (int i = 0; i < _algae.Count; i++)
            {
                if (_algaeB[i].Closed || !_algaeB[i].IsWorking) { _algLeft[i] = -1; _algFrom[i] = 1; continue; }
                any = true;
                double rate = _algae[i].ItemsPerMinute, t = _algae[i].TimeRemainingUntilNextBatch;
                if (rate <= 0) continue;
                double l = MathHelper.Clamp(t * rate / 60, 0, 1);
                if (_algLeft[i] >= 0 && l > _algLeft[i] + 0.5) ready = true;   // jumped up: this farm began a new piece
                _algLeft[i] = l;
                if (next < 0 || t < next) { next = t; near = i; }
            }
            if (!any) { _algPct = -1; return; }
            for (int i = 0; i < _algae.Count; i++) if (_algLeft[i] >= 0 && (ready || _algLeft[i] > _algFrom[i])) _algFrom[i] = _algLeft[i];
            if (ready) _algNew = true;
            if (near >= 0) _algPct = _algFrom[near] > 0 ? 1 - _algLeft[near] / _algFrom[near] : 0;
            else if (_algPct < 0) _algPct = 0;   // no light: the bar waits
        }

        // Top: what the farms make now (icon with a sun). Bottom: what is in stock.
        void HudFarm(IMyTextSurface s)
        {
            RectangleF v;
            var f = Open(s, out v);
            double o = -1, rate = 0; int n = 0;
            for (int i = 0; i < _farms.Count; i++) if (!_farms[i].Closed) o = Math.Max(o, _farms[i].IsWorking ? _farms[i].GetOutput() : 0);
            for (int i = 0; i < _algae.Count; i++) if (!_algaeB[i].Closed && _algaeB[i].IsWorking) { n++; rate += _algae[i].ItemsPerMinute * 60; }
            Tile(f, s, v, 4, 0, "*IconOxygen", o, o < 0 ? CGray : Level(o, 0.3), o < 0 ? "brak" : Pct(o));
            Tile(f, s, v, 4, 1, "*MyObjectBuilder_PhysicalObject/Algae", -1, n == 0 ? CGray : rate > 0 ? CGreen : CRed, n == 0 ? "brak" : rate > 0 ? rate.ToString(rate < 10 ? "0.0" : "0") + "/h" : "stoi");
            Tile(f, s, v, 4, 2, "MyObjectBuilder_PhysicalObject/Algae", _algPct, CWhite, _algaeN.ToString("0"), true);
            Tile(f, s, v, 4, 3, "MyObjectBuilder_ConsumableItem/MealPack_SteakDinner", -1, _food < 0.5 ? CRed : _food < 1.5 ? CYellow : CGreen, _foodN.ToString("0"));
            f.Dispose();
        }

        static Color Level(double r, double alarm) { return r < alarm ? CRed : r < alarm * 2 ? CYellow : CGreen; }

        MySpriteDrawFrame Open(IMyTextSurface s, out RectangleF view)
        {
            view = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = s.DrawFrame();
            // SE bug: in multiplayer the client loses sprites that do not change. An empty sprite
            // every other 5 s (slow screens: every other drawing) shifts the list and makes the game send the whole screen again.
            if (_phase % 2 == 1) f.Add(new MySprite());
            return f;
        }

        // Colored title strip + n equal rows below it.
        MySpriteDrawFrame Frame(IMyTextSurface s, string title, Color bg, int rows, out RectangleF view, out float rowH)
        {
            var f = Open(s, out view);
            float hh = view.Height * 0.18f;
            Box(f, "SquareSimple", view.Center.X, view.Y + hh / 2, view.Width * 0.98f, hh * 0.9f, bg);
            Txt(f, s, title, view.X + view.Width * 0.04f, view.Y + hh / 2, view.Width * 0.92f, hh * 0.8f, Color.Black, TextAlignment.LEFT);
            view = new RectangleF(view.X, view.Y + hh, view.Width, view.Height - hh);
            rowH = view.Height / rows;
            return f;
        }

        // Icon and / or label | bar | value. ratio < 0 = no bar.
        void Line(MySpriteDrawFrame f, IMyTextSurface s, RectangleF v, float h, int row, string icon, string label, double ratio, Color c, string text)
        {
            float cy = v.Y + h * (row + 0.5f), pad = v.Width * 0.03f, x = v.X + pad, ic = Math.Min(h * 0.75f, v.Width * 0.16f), end = v.Right - pad;
            if (icon == "SUN") SunIcon(f, x + ic / 2, cy, ic, CSun);
            else if (icon.Length > 0) Box(f, icon, x + ic / 2, cy, ic, ic, CWhite);
            if (icon.Length > 0) x += ic + pad;
            if (label.Length > 0) x += Txt(f, s, label, x, cy, v.Width * 0.33f, h * 0.5f, CGray, TextAlignment.LEFT) + pad;
            float vw = ratio >= 0 ? v.Width * 0.32f : end - x;
            Txt(f, s, text, end, cy, vw, h * 0.68f, c, TextAlignment.RIGHT);
            float bw = end - vw - pad - x;
            if (ratio < 0 || bw < 8) return;
            Box(f, "SquareSimple", x + bw / 2, cy, bw, h * 0.42f, CBarBg);
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            if (fill > 0.5f) Box(f, "SquareSimple", x + fill / 2, cy, fill, h * 0.42f, c);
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

        void Box(MySpriteDrawFrame f, string sprite, float cx, float cy, float w, float h, Color c, double rot = 0)
        {
            f.Add(new MySprite(SpriteType.TEXTURE, sprite, new Vector2(cx, cy), new Vector2(w, h), c, null, TextAlignment.CENTER, (float)rot));
        }

        void SunIcon(MySpriteDrawFrame f, float cx, float cy, float size, Color c)
        {
            for (int i = 0; i < 4; i++) Box(f, "SquareSimple", cx, cy, size * 0.1f, size, c, Math.PI / 4 * i);
            Box(f, "Circle", cx, cy, size * 0.72f, size * 0.72f, Color.Black);
            Box(f, "Circle", cx, cy, size * 0.56f, size * 0.56f, c);
        }

        static string Pct(double r) { return r < 0 ? "-" : (r * 100).ToString("0") + "%"; }
        static string Kg(double kg) { return kg >= 1000 ? (kg / 1000).ToString("0.0") + " t" : kg.ToString("0") + " kg"; }
        static string Litres(double l) { return l >= 1e6 ? (l / 1e6).ToString("0.00") + " ML" : l >= 1e4 ? (l / 1000).ToString("0.0") + " kL" : l.ToString("0") + " L"; }
        static string Dist(double m) { return m >= 1000 ? (m / 1000).ToString("0.0") + " km" : m.ToString("0") + " m"; }
        static string Dur(double min) { return min >= 6000 ? ">99 h" : min >= 120 ? (min / 60).ToString("0.0") + " h" : Math.Max(0, min).ToString("0") + " min"; }
        static string Pw(double mw, bool sign = false)
        {
            return Math.Abs(mw) >= 0.9995 ? mw.ToString(sign ? "+0.0;-0.0" : "0.0") + " MW" : (mw * 1000).ToString(sign ? "+0;-0;0" : "0") + " kW";
        }

        //Copy to here
    }
}
