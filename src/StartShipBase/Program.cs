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
    public partial class Program : MyGridProgram
    {
        /// Copy code from here

        // StartShipBase - by Paolo
        // PaoloStartShip rebuilt into a station. Ports, repairs by the welder drone and all radio are in the Traffic Control
        // script (src/TrafficControl) in a programmable block of its own. This one runs the O2/H2 generator, the reactor, the assemblers and the cabin oxygen,
        // watches the safe zone chips, saves power when nobody is aboard. Never turns or moves the grid.
        // Manual: src/StartShipBase/README.md. Paste-ready copy: tools/pbmin.py. Argument: refresh.

        // ------- CONFIG -------
        static readonly bool GenControl = true; // O2/H2 generator: on when a tank type is below GenOnPct and there is ice, off when full
        const double GenOnPct = 0.95, GenOffPct = 0.98;   // the station refuels ships: the tanks stay full as long as there is ice
        const double GenMinBat = 0.15;         // battery below this: generator off, unless O2 is below O2Alarm
        static readonly bool ReactorControl = true; // reactors: on when the solar panels are not enough and the batteries are below ReactorOn, off at ReactorOff or when the panels are enough
        const double ReactorOn = 0.40, ReactorOff = 0.70;
        const double H2Alarm = 0.15, O2Alarm = 0.15, BatAlarm = 0.20;
        static readonly bool CabinControl = true; // pilot sits down: doors close, then air vents fill the cabin; stands up: vents pump the oxygen out
        const double CabinDelay = 2;           // s after standing up before the oxygen is pumped out
        static readonly bool BottleControl = true; // H2 / O2 bottles from the containers go to the tanks and wait there full
        static readonly bool AwayControl = true; // nobody in the seats and in the sensor: lights, ore detectors, LCD panels and the kitchen off
        const double AwayDelay = 30;           // s without anybody before that
        const double EcoOff = 0.20, EcoOn = 0.40; // nobody aboard and no uranium in the reactor: refineries and assemblers stop at this battery level, start again at EcoOn
        const double SensorMargin = 2.5;       // m: people this close to the base count as aboard; Recompile and refresh set the range of the sensor to the base + this
        const double ZoneChipHours = 1;        // h of safe zone that one zone chip pays for: a server setting the script cannot read (1 in the game files)
        const double ZoneAlarmH = 12;          // alarm when the chips in the safe zone block pay for less than this
        const double ZoneStartS = 120;         // s from the switch to a working zone: from the game files, the script cannot read it
        // Words in the info of the Safe Zone block (bottom right of the terminal), English game. Another language: put its words here.
        const string ZoneTxtOn = "Enabled", ZoneTxtStart = "Initializing", ZoneTxtOff = "Disabled", ZoneTxtIdle = "Inactive", ZoneTxtHit = "collision";
        static readonly bool StockControl = true; // assemblers with nothing to do share the queue of the others, then make what is missing most
        // One set of components (2.4 m3, 4.5 t). The base keeps as many sets as fit into StockShare of its cargo containers, StockSets at most. 0 = not made.
        const string StockList = "SteelPlate=100, InteriorPlate=40, Construction=60, SmallTube=20, LargeTube=10, MetalGrid=20, Motor=15, Computer=30, Display=5, BulletproofGlass=10, Girder=10, PowerCell=10, SolarCell=8, Detector=2, RadioCommunication=2, Thrust=0, Medical=0, Superconductor=0, Reactor=20, GravityGenerator=0, Explosives=0";
        static readonly bool UnloadControl = true; // products of refineries and assemblers, and ingots of survival kits, go to the containers: once a minute, from half full every 10 s
        const double StockSets = 5, StockShare = 0.10;
        static readonly bool MatScreen = true; // LCD panels with MatTag in the name: which ingots for the components run low, the worst first
        const string MatTag = "[SUROWCE]";
        // Ingots (kg) to build this base once more: python tools/bpcost.py "<blueprint>" prints the line. The PB cannot read what a block costs.
        // The tool counts every ion and hydrogen thruster in both versions: the base supplies ships with the other kind too.
        // The base wants MatBases times that, on top of the ingots for the components of StockList it still has to make. Empty = MatSpare sets instead.
        const string BaseCost = "Iron=317265, Cobalt=12158, Silicon=10743, Nickel=8885, Stone=2060, Gold=1026, Silver=685, Platinum=307";
        const double MatBases = 1;
        // Ingots (kg) wanted on top of that, for things that are no components. Magnesium is for ammunition: 3 kg in a gatling box, 2 kg in an autocannon clip (game files).
        const string MatExtra = "Magnesium=300";
        // Ice has a row too: what fills the empty part of the tanks, plus IceSpare kg. L of gas from 1 kg of ice: game files, the PB cannot read them.
        const double IceSpare = 20000, IceO2 = 10, IceH2 = 20;
        const double MatSpare = 2;             // sets of StockList the base wants ingots for, on top of the components it still has to make
        static readonly bool MatLog = true;    // what this script orders in the assemblers is written to the Custom Data of one of them, a line a day
        const int MatLogDays = 7;              // days kept; the ingots those orders took are wanted on top of BaseCost
        const string MatLogTag = "[ZLECENIA]"; // first line of the log in the Custom Data; the text above it is left alone
        static readonly bool MatRadio = true;  // the list goes out by radio to the miners of the faction, kind SUROWCE on NetChannel (docs/net-protocol.md)
        const double MatRadioSec = 30;         // how often; it needs a working antenna on the base
        const string NetChannel = "SWFNet";    // the same text in all scripts of the faction
        const int MatRows = 10;                // rows of that screen; more materials than that make the rows thinner
        const double MatLow = 0.30;            // a material is to be mined below this share of the wanted ingots; the ore on the base counts as its ingots
        // Ore, blueprint, ingot, kg of ingot from 1 kg of ore: game files, the PB cannot read them. ScrapIngot is the scrap metal ingot.
        const string OreYield = "Iron IronOreToIngot Iron 0.7|Nickel NickelOreToIngot Nickel 0.4|Cobalt CobaltOreToIngot Cobalt 0.3|Silicon SiliconOreToIngot Silicon 0.7|Silver SilverOreToIngot Silver 0.1|Gold GoldOreToIngot Gold 0.01"
            + "|Platinum PlatinumOreToIngot Platinum 0.005|Magnesium MagnesiumOreToIngot Magnesium 0.007|Stone StoneOreToIngot Stone 0.014|Stone StoneOreToIngot Iron 0.03|Stone StoneOreToIngot Nickel 0.0024|Stone StoneOreToIngot Silicon 0.004"
            + "|Scrap ScrapToIronIngot Iron 0.8|ScrapIngot ScrapIngotToIronIngot Iron 0.8";
        // Refineries that give more or less than that (block subtype = factor): game files too. The yield modules the script reads itself.
        const string RefYield = "Blast Furnace=0.7, LargePrototechRefinery=2, SmallPrototechRefinery=1.25";
        // Cockpit screen for each view, -1 = none (OpenCockpitLarge: 0 middle, 1 top left, 2 top right, 3 bottom left, 4 bottom right)
        const int ScrWork = 0, ScrEnergy = 1, ScrSun = 2, ScrGas = 4, ScrFarm = 3;
        // Slow screens, drawn once per SlowSec; a new alarm shows at once. The cockpit too while nobody sits in it.
        static readonly bool PbScreen = true;      // big screen of this programmable block: state of the base and its damaged blocks
        static readonly bool KitchenScreen = true; // food processor: the pantry
        static readonly bool KitScreen = true;     // survival kit: supplies of the base
        const int SlowSec = 30;
        const string IgnoreTag = "Ignore";     // blocks with this in the name are left alone, also the bottles of such containers
        const string HoldChannel = "PaoloShip.hold"; // the Traffic Control script of this grid says here that there are new blocks to look for
        // ----------------------

        IMyShipController _pit;
        readonly List<IMyShipController> _ctrl = new List<IMyShipController>();
        readonly List<IMySolarPanel> _panels = new List<IMySolarPanel>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyPowerProducer> _prod = new List<IMyPowerProducer>();   // every producer but batteries
        readonly List<IMyReactor> _reacs = new List<IMyReactor>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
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
        readonly List<IMyTerminalBlock> _zones = new List<IMyTerminalBlock>();   // safe zone blocks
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
            // Blocks switched off by the script must come back on even after a restart.
            var p = (Storage ?? "").Split(';');
            string ids = "";
            if (p.Length >= 4 && p[0] == "B1") { _away = p[1] == "1"; _poor = p[2] == "1"; ids = p[3]; if (p.Length >= 6) _logStore = p[5]; if (p.Length >= 5) foreach (var s in p[4].Split(',')) { long id; if (s.Length > 2 && long.TryParse(s, out id)) _zoneIds.Add(id); } }
            else if (p.Length >= 13)   // left in this block by the StartShip script
            {
                _away = p[10] == "1"; ids = p[12]; _poor = p.Length >= 15 && p[14] == "1";
                // AI Move blocks that StartShip switched on for its escape: it would have switched them off again.
                if (p.Length >= 14) foreach (var s in p[13].Split(','))
                {
                    long id; var m = long.TryParse(s, out id) ? GridTerminalSystem.GetBlockWithId(id) as IMyFlightMovementBlock : null;
                    if (m != null && Ours(m) && !m.CustomName.Contains(IgnoreTag)) m.Enabled = false;
                }
            }
            foreach (var s in ids.Split(',')) { long id; if (long.TryParse(s, out id)) _offIds.Add(id); }
            _zoneIds.RemoveAll(x => { var b = GridTerminalSystem.GetBlockWithId(x); return b != null && b.CustomName.Contains(IgnoreTag); });   // Refresh ran before the list was read
        }

        public void Save()
        {
            Storage = "B1;" + (_away ? "1" : "0") + ";" + (_poor ? "1" : "0") + ";" + string.Join(",", _offIds) + ";" + string.Join(",", _zoneIds) + ";" + LogStore();
        }

        public void Main(string arg, UpdateType u)
        {
            _run++;
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            arg = (arg ?? "").Trim().ToLowerInvariant();
            if (arg.Length > 0) Command(arg);
            // The Traffic Control script of this grid says false here when the grid has new blocks (true is for ships: somebody docks).
            if (_holdIn == null) _holdIn = IGC.RegisterBroadcastListener(HoldChannel);
            bool look = false;
            while (_holdIn.HasPendingMessage) { var m = _holdIn.AcceptMessage(); if (m.Data is bool && !(bool)m.Data && IGC.IsEndpointReachable(m.Source, TransmissionDistance.CurrentConstruct)) look = true; }
            if (look) { Refresh(); AutoRefill(); SensorSetup(); }
            // A lost cockpit / panel: look for a new one every 30 s, not every run.
            if (_missing.Length == 0 && (_run % 12 == 0) && KeyBlockGone()) Refresh();
            else if (_missing.Length > 0 && _time - _lookT > 30) Refresh();

            bool slow = _run % 6 == 0 || _text.Length == 0;
            if (slow) AwayTick();
            if (CabinControl) CabinTick();

            if (slow) { AlgaeTick(); Measure(); ReactorTick(); EcoTick(); GenTick(); WorkTick(); ZoneTick(); Alarms(); Draw(); BuildText(); }
            else if (arg.Length > 0) BuildText();   // answer at once
            Echo(_text);
            Echo("Runtime " + Runtime.LastRunTimeMs.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount);
        }

        IMyBroadcastListener _holdIn;
        string _cmd = "";   // last command, shown in the PB panel: tells whether it arrived

        void Command(string arg)
        {
            _cmd = arg;
            if (arg == "refresh") { Refresh(); AutoRefill(); SensorSetup(); }
            else if (arg == "zlecenia-kasuj") LogReset();
            else if (arg == "strefa") { ZoneTick(); _zoneIds.RemoveAll(x => !_zoneOn.Contains(x)); ZoneTick(); Alarms(); }   // the zones that are off were switched off on purpose
            else _cmd += " - nie znam";
        }

        bool KeyBlockGone()
        {
            if (_pit == null || _pit.Closed) return true;
            for (int i = 0; i < _panels.Count; i++) if (_panels[i].Closed) return true;
            return false;
        }

        void Refresh()
        {
            _lookT = _time; _missing = ""; _pit = null; _iceT = -1e9;
            _ctrl.Clear(); _panels.Clear(); _bats.Clear(); _prod.Clear(); _reacs.Clear(); _tanks.Clear(); _gens.Clear();
            _doors.Clear(); _vents.Clear(); _farms.Clear(); _algae.Clear(); _algaeB.Clear(); _algLeft.Clear(); _algFrom.Clear(); _sens.Clear(); _idle.Clear(); _kits.Clear(); _kitchens.Clear(); _matLcd.Clear(); _redraw = true; _zones.Clear(); _asms.Clear(); _refs.Clear(); _grids.Clear(); _grids.Add(Me.CubeGrid); _inv.Clear(); _tmp.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            int best = -1;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                bool mine = !b.CustomName.Contains(IgnoreTag);
                if (b.CubeGrid != null) _grids.Add(b.CubeGrid);
                var mb = b as IMyMechanicalConnectionBlock; if (mb != null && mb.TopGrid != null) _grids.Add(mb.TopGrid);   // may have no block with a terminal
                if (b.HasInventory) _inv.Add(b);
                var se = b as IMySensorBlock; if (se != null) { if (mine) _sens.Add(se); continue; }
                if (b is IMySafeZoneBlock) { if (mine) _zones.Add(b); else _zoneIds.Remove(b.EntityId); continue; }
                if ((b.BlockDefinition.TypeIdString + b.BlockDefinition.SubtypeId).Contains("SurvivalKit")) { if (mine) _kits.Add(b); continue; }   // an assembler too, but never switched off
                if (b is IMyAssembler || b is IMyRefinery || b is IMyLightingBlock || b is IMyOreDetector || b is IMyTextPanel)
                {
                    _idle.Add((IMyFunctionalBlock)b);
                    var rf = b as IMyRefinery; if (rf != null) _refs.Add(rf);
                    if (b is IMyTextPanel && mine && b.CustomName.Contains(MatTag)) _matLcd.Add(b);
                    var am = b as IMyAssembler;
                    if (b.BlockDefinition.SubtypeId.Contains("FoodProcessor")) _kitchens.Add(b); else if (am != null) _asms.Add(am);
                    continue;
                }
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
                var tk = b as IMyGasTank; if (tk != null) { _tanks.Add(tk); continue; }
                var gn = b as IMyGasGenerator; if (gn != null) { if (mine) _gens.Add(gn); continue; }
                if (b is IMyShipConnector) continue;
                var dr = b as IMyDoor; if (dr != null) { if (mine) _doors.Add(dr); continue; }
                var av = b as IMyAirVent; if (av != null) { if (mine) _vents.Add(av); continue; }
                var of = b as IMyOxygenFarm; if (of != null) { _farms.Add(of); continue; }
                IMySolarFoodGenerator fg;
                if (b is IMyFunctionalBlock && b.Components != null && b.Components.TryGet<IMySolarFoodGenerator>(out fg) && fg != null) { _algae.Add(fg); _algaeB.Add(b); }
            }
            _toShut.RemoveAll(d => !_doors.Contains(d));   // renamed to Ignore, or gone
            if (_pit == null) _missing += "brak kokpitu\n";
            if (_panels.Count == 0) _missing += "brak paneli\n";
        }

        // =====================================================================
        // Solar panels: only measured, the base does not turn.
        // =====================================================================

        // What all the panels can give now, relative to their rated power.
        double Light()
        {
            double r = 0, all = 0;
            for (int i = 0; i < _panels.Count; i++)
            {
                var p = _panels[i];
                if (!Ours(p)) continue;
                r += p.MaxOutput; all += RatedMW(p);
            }
            return all > 0 ? r / all : 0;
        }

        static double RatedMW(IMySolarPanel p)
        {
            double mw = p.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 0.16 : 0.04;
            return p.BlockDefinition.SubtypeId.Contains("Corner") ? mw / 2 : mw;
        }

        // =====================================================================
        // Power, supplies, stopping distance
        // =====================================================================

        double _batPct = -1, _batMWh, _batMax, _batNet, _solarMW, _useMW, _light;
        double _o2 = -1, _h2 = -1, _iceKg, _algaeN, _iceT = -1e9;
        double _foodN, _food;   // things to eat: pieces, how much they fill (1 = a whole empty stomach)
        double _o2Cap, _o2Free;   // L, working O2 tanks only: where the cabin oxygen can go
        double _h2All, _o2All;   // L in all the tanks
        int _batSt, _h2St, _o2St;   // the worst block of each kind: 0 fine, 1 stockpiling, 2 not working
        long _batSet;   // which batteries were counted
        readonly Queue<double> _eT = new Queue<double>(), _eE = new Queue<double>();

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
            _light = Light();

            double co = 0, fo = 0, ch = 0, fh = 0; _o2Cap = _o2Free = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (t.Closed || !Ours(t)) continue;
                bool hy = t.BlockDefinition.SubtypeId.Contains("Hydrogen");
                int st = !t.IsWorking ? 2 : t.Stockpile ? 1 : 0;
                if (hy) _h2St = Math.Max(_h2St, st); else _o2St = Math.Max(_o2St, st);
                if (!t.IsFunctional) continue;
                if (hy) { ch += t.Capacity; fh += t.Capacity * t.FilledRatio; }
                else { co += t.Capacity; fo += t.Capacity * t.FilledRatio; if (t.IsWorking) { _o2Cap += t.Capacity; _o2Free += t.Capacity * (1 - t.FilledRatio); } }
            }
            _o2 = co > 0 ? fo / co : -1; _h2 = ch > 0 ? fh / ch : -1; _o2All = fo; _h2All = fh;
            _gasIce = Math.Max(0, ch - fh) / IceH2 + Math.Max(0, co - fo) / IceO2;   // the generator takes ice for each gas apart
            if (_time - _iceT >= 10) { _iceT = _time; UnloadTick(); CountItems(true); CargoTick(); StockTick(); MatTick(); MatSend(); }   // in this order: what was moved counts at once
            else if (_algNew) CountItems(false);
            _algNew = false;
        }

        void CountItems(bool moveBottles)
        {
            _iceKg = _algaeN = _foodN = _food = _botIn = _botOut = _oreKg = _chipsAll = 0;
            _have.Clear(); _ingots.Clear(); _ores.Clear();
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
                        else if (s == "ZoneChip") { if (!(b is IMySafeZoneBlock)) _chipsAll += (double)_items[j].Amount; }
                        else if (s == "HydrogenBottle" || s == "OxygenBottle")
                        {
                            double n = (double)_items[j].Amount;
                            if (b is IMyGasTank) { _botIn += n; continue; }
                            _botOut += n;
                            if (moveBottles && BottleControl && b is IMyCargoContainer && !b.CustomName.Contains(IgnoreTag)) { _botInv.Add(b.GetInventory(k)); _bots.Add(_items[j]); }
                        }
                        else if (_items[j].Type.TypeId.EndsWith("_Ore")) { _oreKg += (double)_items[j].Amount; Add(_ores, s, (double)_items[j].Amount); }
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
        // so the ingots are shared out fairly. A queue filled by hand always goes first: idle assemblers take half of it (Share).
        // Nothing else is ever removed from a queue.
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
            if (_recipes.Count == 0) ReadRecipes();
            if (!StockControl || _asms.Count == 0 || _setM3 <= 0) { Queued(); return; }
            double sets = Math.Min(StockSets, _cargoMax * StockShare / _setM3);
            string why = _cargoUsed >= _cargoMax * 0.9 ? "ladownie pelne" : _batPct >= 0 && _batPct < BatAlarm ? "slaba bateria" : "";
            for (int i = 0; i < _recipes.Count; i++) _recipes[i].Tried = false;
            for (int i = 0; i < _asms.Count; i++) if (Runs(_asms[i]) && _asms[i].IsQueueEmpty) Share(_asms[i]);   // before the queues take their ingots
            Queued();
            bool idle = false, works = false;
            for (int i = 0; i < _asms.Count; i++)
            {
                var a = _asms[i];
                if (!Runs(a)) { _asmWas.Remove(a.EntityId); continue; }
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

        // What is already queued counts as made, and its ingots as taken.
        void Queued()
        {
            _queueOdd = false;
            for (int i = 0; i < _asms.Count; i++)
            {
                if (!Ours(_asms[i])) continue;
                _queue.Clear(); _asms[i].GetQueue(_queue);
                for (int q = 0; q < _queue.Count && _asms[i].Mode == MyAssemblerMode.Assembly; q++)
                {
                    var c = Find(_queue[q].BlueprintId);
                    if (c == null) { _queueOdd = true; continue; }
                    Add(_have, c.Name, (double)_queue[q].Amount);
                    for (int k = 0; k < c.Ing.Length; k++) Add(_ingots, c.Ing[k], -c.Kg[k] * (double)_queue[q].Amount);
                }
            }
        }

        bool Runs(IMyAssembler a) { return Ours(a) && a.IsWorking && !a.CustomName.Contains(IgnoreTag) && a.Mode == MyAssemblerMode.Assembly && !a.Repeating; }

        // Half of each item from the first assembler that has something to give. The Cooperative Mode of the game picks its
        // source at random, also the kitchen and the survival kit, so it works only now and then.
        // Never more than the ingots allow, or both would stand still. Without a recipe here: only what is being made right now.
        void Share(IMyAssembler a)
        {
            for (int i = 0; i < _asms.Count && a.IsQueueEmpty; i++)
            {
                var m = _asms[i];
                if (m == a || !Runs(m)) continue;
                _queue.Clear(); m.GetQueue(_queue);
                for (int q = _queue.Count - 1; q >= 0; q--)
                {
                    var id = _queue[q].BlueprintId;
                    var c = Find(id);
                    double n = (double)_queue[q].Amount / 2;
                    if (q > 0) n = Math.Ceiling(n);   // a single piece that waits goes whole
                    if (c == null && (q > 0 || !m.IsProducing) || !a.CanUseBlueprint(id)) continue;
                    for (int k = 0; c != null && k < c.Ing.Length; k++) n = Math.Min(n, Get(_ingots, c.Ing[k]) / 2 / c.Kg[k]);
                    n = Math.Floor(n);
                    if (n < 1) continue;
                    m.RemoveQueueItem(q, n);
                    a.InsertQueueItem(0, id, n);
                }
            }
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
                LogAdd(c.Name, n);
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
        int _nSens, _nSeat;       // people in the sensors / in the seats
        readonly List<long> _offIds = new List<long>();   // blocks switched off by the script, only these come back on
        readonly HashSet<long> _ids = new HashSet<long>();        // people seen by the sensors, each one once
        readonly List<MyDetectedEntityInfo> _seen = new List<MyDetectedEntityInfo>();

        void SensorSetup()
        {
            _aboard.Clear();
            for (int i = 0; AwayControl && i < _sens.Count; i++)
            {
                var s = _sens[i]; var m = s.WorldMatrix;
                s.DetectPlayers = s.DetectOwner = s.DetectFriendly = true;
                _aboard[s.EntityId] = new BoundingBoxD(-new Vector3D(Reach(s, m.Left), Reach(s, m.Down), Reach(s, m.Forward)), new Vector3D(Reach(s, m.Right), Reach(s, m.Up), Reach(s, m.Backward)));
                double w = SensorMargin;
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

        bool Aboard(IMySensorBlock s, Vector3D p)
        {
            BoundingBoxD b;   // not set up by the script: the whole range counts
            return !_aboard.TryGetValue(s.EntityId, out b) || b.Contains(Vector3D.TransformNormal(p - s.GetPosition(), MatrixD.Transpose(s.WorldMatrix))) != ContainmentType.Disjoint;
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
                }
            }
            _nSens = _ids.Count;
            // No sensor to trust = nobody knows: never switch off. A sensor without power leaves things as they are:
            // waking everything then would only drain the battery again.
            if (!AwayControl || _nSens + _nSeat > 0 || !_eye && !(_away && dark)) { _seenT = _time; if (_away) Wake(); }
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
        }

        // Ports, repairs by the welder drone and all radio: the Traffic Control script (src/TrafficControl) in a programmable block of its own.

        bool Ours(IMyTerminalBlock b) { return !b.Closed && b.IsSameConstructAs(Me); }   // not on a part undocked since Refresh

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

        void Alarms()
        {
            _alarms.Clear();
            if (_o2 >= 0 && _o2 < O2Alarm) _alarms.Add("MALO O2");
            if (_batPct >= 0 && _batPct < BatAlarm) _alarms.Add("SLABA BATERIA");
            if (_h2 >= 0 && _h2 < H2Alarm) _alarms.Add("MALO H2");
            if (_zoneSt == 2) _alarms.Add("STREFA NIE DZIALA");
            if (_zoneOn.Count > 0 && ZoneH < ZoneAlarmH) _alarms.Add("MALO CHIPOW");
        }

        void BuildText()
        {
            _sb.Clear();
            _sb.Append("StartShipBase\n").Append(_missing);
            for (int i = 0; i < _alarms.Count; i++) _sb.Append("! ").Append(_alarms[i]).Append('\n');
            if (_cmd.Length > 0) _sb.Append("Polecenie: ").Append(_cmd).Append('\n');
            _sb.Append("Bateria ").Append(Pct(_batPct)).Append("  ").Append(Pw(_batNet, true)).Append("  ").Append(BatTime()).Append('\n');
            _sb.Append("Panele ").Append(Pw(_solarMW)).Append(" (").Append(Pct(_light)).Append("), pobor ").Append(Pw(_useMW)).Append('\n');
            if (_reWhy.Length > 0) _sb.Append("Reaktor: ").Append(_reOn ? "wl, " : "wyl, ").Append(_reWhy).Append(", ").Append(Pw(_reMW)).Append(", uran ").Append(Uran()).Append('\n');
            _sb.Append("O2 ").Append(Pct(_o2)).Append(", H2 ").Append(Pct(_h2)).Append(", lod ").Append(Kg(_iceKg)).Append('\n');
            _sb.Append("Jedzenie ").Append(_foodN.ToString("0")).Append(" szt., sytosc ").Append(Pct(_food)).Append(", algi ").Append(_algaeN.ToString("0")).Append('\n');
            Color cc; string few; double lv;
            if (_zoneSt >= 0) _sb.Append("Strefa: ").Append(Zone(out cc)).Append(", chipy w bloku ").Append(_chips.ToString("0")).Append(", poza ").Append(_chipsAll.ToString("0")).Append('\n');
            if (_zoneRaw != "") _sb.Append("Strefa niepotwierdzona, blok podaje:\n").Append(_zoneRaw).Append('\n');
            _sb.Append("Rafinerie: pracuje ").Append(_refOn).Append(" z ").Append(_refAll).Append(", ruda ").Append(Kg(_oreKg)).Append('\n');
            _sb.Append("Assemblery: pracuje ").Append(_asmOn).Append(" z ").Append(_asmAll).Append('\n');
            if (_matOrder.Count > 0) _sb.Append("Surowce do wydobycia: ").Append(_matLow.Length > 0 ? _matLow : "brak").Append('\n');
            if (_logAsm != null && _logDay.Count > 0) _sb.Append("Dziennik zlecen: ").Append(_logAsm.CustomName).Append(", dni: ").Append(_logDay.Count).Append('\n');
            if (_stockMsg.Length > 0) _sb.Append("Produkcja: ").Append(_stockMsg).Append('\n');
            if (_jam.Length > 0) _sb.Append("Zapchane: ").Append(_jam).Append('\n');
            if (_lack.Length > 0) _sb.Append("Brakuje: ").Append(_lack).Append('\n');
            if (_botIn + _botOut > 0) _sb.Append("Butle: ").Append(_botIn.ToString("0")).Append(" w zbiornikach, ").Append(_botOut.ToString("0")).Append(" poza\n");
            if (_sens.Count > 0) _sb.Append("Ludzie: sensor ").Append(_nSens).Append(", fotele ").Append(_nSeat).Append(_away ? ", oszczedzanie, wylaczone " + _offIds.Count + (_poor ? ", brak energii na rafinerie" : "") : "").Append('\n');
            _sb.Append("Generator: ").Append(_genOn ? "wl, " : "wyl, ").Append(_genWhy).Append('\n');
            _sb.Append("Kabina: ").Append(Cabin(out cc, out few, out lv)).Append('\n');
            _text = _sb.ToString();
        }

        // =====================================================================
        // Safe zone: read only, the script never switches it. The PB sees the on / off switch and the chips in the
        // block. The hours are those of the whole chips: the time left to the next chip is on purpose not read from the info text.
        // =====================================================================

        int _zoneSt = -1;           // -1 no safe zone block, 0 the zone is off, 1 on, 2 a zone that was on is gone or does not protect, 3 starting
        readonly List<long> _zoneIds = new List<long>();   // blocks seen with their zone on: off after that is an alarm, until it is back or the command "strefa"
        readonly List<long> _zoneOn = new List<long>();
        readonly Dictionary<long, double> _zoneT0 = new Dictionary<long, double>();   // when the script saw the switch go on
        bool _zoneRan, _zoneGuess;  // _zoneGuess: the info text of the block was not understood, the state is that of the switch only
        string _zoneRaw = "";
        double _chips, _chipsAll;   // zone chips: fewest in a block with the zone on / outside the safe zone blocks (counted by CountItems)
        double ZoneH { get { return _chips * ZoneChipHours; } }

        void ZoneTick()
        {
            int rank = -1; double least = -1, sum = 0;
            _zoneOn.Clear(); _zoneGuess = false; _zoneRaw = "";
            for (int i = 0; i < _zones.Count; i++)
            {
                var b = _zones[i];
                if (b.Closed || !Ours(b)) continue;
                long id = b.EntityId;
                double n = 0;
                _items.Clear(); b.GetInventory(0).GetItems(_items);
                for (int j = 0; j < _items.Count; j++) if (_items[j].Type.SubtypeId == "ZoneChip") n += (double)_items[j].Amount;
                sum += n;
                var p = b.GetProperty("SafeZoneCreate");   // the switch of the terminal; a game without it: a working block counts as on
                bool on = (p != null && p.TypeName == "Boolean" ? p.AsBool().GetValue(b) : true) && b.IsWorking;
                // The switch alone is no proof: the game keeps it on while it counts down, and when a collision or a missing chip stops the zone.
                string d = b.DetailedInfo ?? "";
                int k = d.Contains(ZoneTxtStart) ? 3 : d.Contains(ZoneTxtOff) || d.Contains(ZoneTxtIdle) || d.Contains(ZoneTxtHit) ? 0 : d.Contains(ZoneTxtOn) ? 1 : -1;
                int me;
                if (!on) { me = 0; _zoneT0.Remove(id); }
                else if (k >= 0) me = k == 0 ? 2 : k;
                else
                {
                    _zoneGuess = true; _zoneRaw = d;
                    if (!_zoneT0.ContainsKey(id)) _zoneT0[id] = _zoneRan ? _time : -1e9;
                    me = _time - _zoneT0[id] < ZoneStartS ? 3 : 1;
                }
                if (me % 2 == 1)
                {
                    if (!_zoneIds.Contains(id)) _zoneIds.Add(id);
                    _zoneOn.Add(id);
                    if (least < 0 || n < least) least = n;   // every zone pays from its own block
                }
                rank = Math.Max(rank, me == 2 ? 3 : me == 3 ? 2 : me);
            }
            _zoneRan = true;
            _chips = least < 0 ? sum : least;
            if (_zoneIds.Count > _zoneOn.Count) rank = 3;   // a zone that was on is off, or its block is gone
            _zoneSt = rank == 3 ? 2 : rank == 2 ? 3 : rank;
        }

        string Zone(out Color c)
        {
            c = CGray;
            if (_zoneSt < 0) return "brak";
            if (_zoneSt == 0) return "wyl";
            if (_zoneSt == 2) { c = CRed; return "NIE DZIALA"; }
            if (_zoneSt == 3) { c = CYellow; return _zoneGuess ? "startuje?" : "startuje"; }
            c = Level(ZoneH, ZoneAlarmH);
            return (_zoneGuess ? "wl?, " : "wl, ") + Dur(ZoneH * 60);
        }

        // =====================================================================
        // Refineries and assemblers: what works now. The ore is counted by CountItems.
        // =====================================================================

        int _refOn, _refAll, _asmOn, _asmAll;
        double _oreKg;   // ore on the whole base, without the ice

        void WorkTick()
        {
            _refOn = _refAll = _asmOn = _asmAll = 0;
            for (int i = 0; i < _refs.Count; i++) if (Ours(_refs[i])) { _refAll++; if (_refs[i].IsProducing) _refOn++; }
            for (int i = 0; i < _asms.Count; i++) if (Ours(_asms[i])) { _asmAll++; if (_asms[i].IsProducing) _asmOn++; }
        }

        // The stock message without its second part.
        string Prod()
        {
            string pr = _stockMsg.Length > 0 ? _stockMsg : "wyl";
            int cut = pr.IndexOf(", ");
            return cut > 0 && !pr.StartsWith("stoi") ? pr.Substring(0, cut) : pr;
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
        readonly int[] _slow = new int[5];   // drawings of each slow screen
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
                s = Screen(_pit, ScrWork); if (s != null) HudWork(s);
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
            if (MatScreen && (all || turn == 4))
            {
                _phase = ++_slow[4];
                for (int i = 0; i < _matLcd.Count; i++) if (MayDraw(_matLcd[i])) { s = Screen(_matLcd[i], 0); if (s != null) HudMat(s); }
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
            var f = Frame(s, al ? string.Join(", ", _alarms) : "STAN BAZY", al ? CRed : CCyan, 12, out v, out h);
            Color zc; string zn = Zone(out zc);
            Line(f, s, v, h, 0, "SUN", "", -1, CWhite, Pw(_solarMW) + ", " + Pct(_light));
            Line(f, s, v, h, 1, "IconHydrogen", "generator", -1, _genOn ? CGreen : CWhite, _genWhy);
            Line(f, s, v, h, 2, "", "ludzie", -1, CWhite, (_nSens + _nSeat > 0 ? "sensor " + _nSens + ", fotel " + _nSeat : "nikogo") + (_away ? " / ECO" : ""));
            Line(f, s, v, h, 3, "", "strefa", -1, zc, zn);
            Line(f, s, v, h, 4, "", "produkcja", -1, CWhite, Prod());
            if (_jam.Length > 0) Line(f, s, v, h, 5, "", "zapchane", -1, CRed, _jam);
            else Line(f, s, v, h, 5, "", "brakuje", -1, _lack.Length > 0 ? CYellow : CGray, _lack.Length > 0 ? _lack : "-");
            Box(f, "SquareSimple", v.Center.X, v.Y + h * 6, v.Width * 0.94f, 2, CGray);
            Line(f, s, v, h, 6, "", "uszkodzone", -1, _hurt.Count > 0 ? CYellow : CGreen, _hurt.Count > 0 ? _hurt.Count.ToString() : "nic");
            for (int i = 0; i < 5 && i < _hurt.Count; i++)
            {
                var b = _hurt[i].Value;
                Color c = b.IsFunctional ? CYellow : CRed;   // red = does not work
                float cy = v.Y + h * (7.5f + i);
                Txt(f, s, b.CustomName, v.X + v.Width * 0.03f, cy, v.Width * 0.72f, h * 0.62f, c, AtLeft);
                Txt(f, s, Pct(_hurt[i].Key), v.Right - v.Width * 0.03f, cy, v.Width * 0.18f, h * 0.62f, c, AtRight);
            }
            f.Dispose();
        }

        // Survival kit: supplies to read while standing at it. Idea and layout by a friend of Paolo (SEAI).
        // =====================================================================
        // Materials: which ingots for the components run low. What "low" means comes from the recipes: the ingots for the
        // components of StockList that are still to be made, plus MatSpare sets on top. So iron is wanted by the ton and
        // gold by the kilogram, and a change of StockList changes the limits. Ore on the base counts as the ingots it gives.
        // =====================================================================

        readonly List<IMyTerminalBlock> _matLcd = new List<IMyTerminalBlock>();
        readonly Dictionary<string, double> _ores = new Dictionary<string, double>(), _matNeed = new Dictionary<string, double>(), _matOre = new Dictionary<string, double>(), _matIng = new Dictionary<string, double>();
        readonly List<IMyRefinery> _refU = new List<IMyRefinery>();   // refineries that can work, and what each gives relative to OreYield
        readonly List<double> _refK = new List<double>();
        readonly List<string> _matOrder = new List<string>();   // the worst first
        readonly Dictionary<string, float> _up = new Dictionary<string, float>();
        string _matLow = "";   // ingots below MatLow, the worst first: for the screen now, for the miners later
        double _matSets;
        double _gasIce;   // kg of ice that fills the empty part of the tanks
        bool _queueOdd;   // a queue holds something that is not in Recipes: its ingots are not taken off
        bool _matAny;     // StockList wants something

        double MatRatio(string n) { return (Get(_matIng, n) + Get(_matOre, n)) / _matNeed[n]; }

        // Right after StockTick.
        void MatTick()
        {
            if (_recipes.Count == 0) ReadRecipes();
            double sets = _setM3 > 0 ? Math.Min(StockSets, _cargoMax * StockShare / _setM3) : 0;
            _matSets = sets + MatSpare;
            _matNeed.Clear(); _matOre.Clear(); _matIng.Clear(); _matOrder.Clear(); _refU.Clear(); _refK.Clear(); _matAny = false;
            for (int i = 0; i < _recipes.Count; i++)
            {
                var c = _recipes[i];
                if (c.Set <= 0) continue;
                _matAny = true;
                double n = Math.Max(0, Math.Floor(c.Set * sets) - Get(_have, c.Name)) + (BaseCost.Length > 0 ? 0 : c.Set * MatSpare);
                for (int k = 0; k < c.Ing.Length; k++) Add(_matNeed, c.Ing[k], c.Kg[k] * n);
            }
            foreach (var t in MatExtra.Split(',')) { var q = t.Split('='); if (q.Length == 2 && Num(q[1]) > 0) { Add(_matNeed, q[0].Trim(), Num(q[1])); _matAny = true; } }
            foreach (var t in BaseCost.Split(',')) { var q = t.Split('='); if (q.Length == 2 && Num(q[1]) * MatBases > 0) { Add(_matNeed, q[0].Trim(), Num(q[1]) * MatBases); _matAny = true; } }
            // What the orders of the last days took is used up in such a time again.
            LogTick();
            string today = DayStr(0);
            for (int i = 0; i < _logCnt.Count; i++)
                foreach (var e in _logCnt[i])
                    if (string.CompareOrdinal(_logDay[i], today) <= 0)   // a day ahead of the clock (the clock was put back) waits for its turn
                    for (int j = 0; j < _recipes.Count; j++)
                        for (int k = 0; _recipes[j].Name == e.Key && k < _recipes[j].Ing.Length; k++) { Add(_matNeed, _recipes[j].Ing[k], _recipes[j].Kg[k] * e.Value); _matAny = true; }
            for (int i = 0; i < _refs.Count; i++)
            {
                var r = _refs[i];
                if (!Ours(r) || !r.IsFunctional) continue;
                double k = 1; float e;
                foreach (var t in RefYield.Split(',')) { var q = t.Split('='); if (q.Length == 2 && q[0].Trim() == r.BlockDefinition.SubtypeId) k = Num(q[1]); }
                var u = r as IMyUpgradableBlock;
                if (u != null) { _up.Clear(); u.FillUpgradesDictionary(_up); if (_up.TryGetValue("Effectiveness", out e) && e > 0) k *= e; }
                _refU.Add(r); _refK.Add(k);
            }
            // Each ore goes by the best refinery that can melt it; no such refinery: the ore gives nothing.
            foreach (var line in OreYield.Split('|'))
            {
                var q = line.Split(' ');
                double kg = q[0] == "ScrapIngot" ? Math.Max(0, Get(_ingots, "Scrap")) : Get(_ores, q[0]), best = 0;
                MyDefinitionId id;
                if (kg <= 0 || !MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + q[1], out id)) continue;
                for (int i = 0; i < _refU.Count; i++) if (_refK[i] > best && _refU[i].CanUseBlueprint(id)) best = _refK[i];
                Add(_matOre, q[2], kg * Num(q[3]) * best);
            }
            // A measurement of its own: the screen is drawn later, when the ingots may have been counted again.
            // Ingots below zero are owed to the queues: that is wanted too, also of a material nothing else needs.
            foreach (var e in _ingots) { double debt = Math.Round(-e.Value, 6); if (debt > 0) Add(_matNeed, e.Key, debt); }   // the game counts to 6 places, less is a rounding error
            foreach (var e in _matNeed)
            {
                if (e.Value <= 0) continue;
                _matIng[e.Key] = Math.Max(0, Get(_ingots, e.Key));
                _matOrder.Add(e.Key);
            }
            // Ice is no ingot: it is what it is, no ore behind it.
            _matNeed["Ice"] = _gasIce + IceSpare; _matIng["Ice"] = _iceKg; _matOre.Remove("Ice");
            if (_matNeed["Ice"] > 0) _matOrder.Add("Ice");
            _matOrder.Sort((a, b) => MatRatio(a).CompareTo(MatRatio(b)));
            _matLow = "";
            for (int i = 0; i < _matOrder.Count; i++) if (MatRatio(_matOrder[i]) < MatLow) _matLow += (_matLow.Length > 0 ? "," : "") + _matOrder[i];
        }

        // The log of orders: a day and the pieces of each component ordered on it. It lives in memory and in Storage.
        // The Custom Data of one assembler only shows it: the script writes that text and never takes the log from it.
        readonly List<string> _logDay = new List<string>();
        readonly List<Dictionary<string, double>> _logCnt = new List<Dictionary<string, double>>();
        IMyAssembler _logAsm;
        bool _logDirty, _logRead;
        string _logStore = "";  // as it came from Storage: the rows, with | between
        string _logHead = "", _logTail = "";   // the owner's text above the log and below it
        readonly List<string> _logRows = new List<string>();
        static readonly string LogEnd = MatLogTag.Insert(1, "/"), LogTop = MatLogTag + " zlecenia skryptu bazy";
        static readonly char[] LogBad = { ';', '|', ',' };

        // A row of the log: a day, then component=pieces (whole, 1 or more) and nothing else. A note that begins with a date is no row.
        static bool LogRow(string line)
        {
            var q = line.Split(' ');
            DateTime day; long n;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (q.Length < 2 || !DateTime.TryParseExact(q[0], "yyyy-MM-dd", inv, System.Globalization.DateTimeStyles.None, out day)) return false;
            for (int i = 1; i < q.Length; i++)
            {
                var p = q[i].Split('=');
                if (p.Length != 2 || p[0].Length == 0 || p[0].IndexOfAny(LogBad) >= 0 || !long.TryParse(p[1], System.Globalization.NumberStyles.None, inv, out n) || n < 1) return false;
            }
            return true;
        }

        string LogLine(int i)
        {
            string r = _logDay[i];
            foreach (var e in _logCnt[i]) r += " " + e.Key + "=" + e.Value.ToString("0");
            return r;
        }

        // For Storage. Before the log was read: as it came, a Save at the wrong moment must not lose it.
        string LogStore()
        {
            if (!_logRead) return _logStore;
            string r = "";
            for (int i = 0; i < _logDay.Count; i++) r += (i > 0 ? "|" : "") + LogLine(i);
            return r;
        }

        // The log block in a Custom Data: from the line of the script (LogTop) to the end line, whatever stands between them.
        // Without an end line (deleted by hand): that line and the rows right below it. A line of the owner that only begins
        // with the tag is no block. All the rest is the owner's and goes to _logHead and _logTail. Tells whether there is a block.
        bool LogSplit(string d)
        {
            _logRows.Clear(); _logHead = d; _logTail = "";
            int at = 0;
            while (at >= 0 && string.CompareOrdinal(d, at, LogTop, 0, LogTop.Length) != 0) { at = d.IndexOf('\n', at); if (at >= 0) at++; }
            if (at >= 0)
            {
                _logHead = d.Substring(0, at);
                int end = d.IndexOf('\n', at);
                int pos = end < 0 ? d.Length : end + 1, stop = -1;
                for (int p = pos; p < d.Length && stop < 0; )   // the end line, if there is one before another line with the tag
                {
                    end = d.IndexOf('\n', p);
                    if (end < 0) end = d.Length;
                    string line = d.Substring(p, end - p).Trim();
                    if (line.StartsWith(MatLogTag)) break;   // the owner's section, indented or not: its end line is not ours
                    if (line == LogEnd) stop = Math.Min(d.Length, end + 1);
                    p = end + 1;
                }
                if (stop < 0) _logRows.Add("");   // no end line: the text is not what the script writes
                while (pos < d.Length && pos != stop)
                {
                    end = d.IndexOf('\n', pos);
                    if (end < 0) end = d.Length;
                    string line = d.Substring(pos, end - pos).Trim();
                    bool row = LogRow(line);
                    if (!row && stop < 0) break;
                    if (row) _logRows.Add(line); else if (line != LogEnd) _logRows.Add("");   // a spoiled row: the text is not what the log says
                    pos = Math.Min(d.Length, end + 1);
                }
                _logTail = d.Substring(pos);
            }
            if (_logHead.Length > 0 && !_logHead.EndsWith("\n")) _logHead += "\n";
            return at >= 0;
        }

        Func<DateTime> _clock = () => DateTime.Now;   // the clock of the server; the tests put their own here

        string DayStr(int back) { return _clock().AddDays(-back).ToString("yyyy-MM-dd"); }

        bool LogCan(IMyAssembler a) { return Ours(a) && !a.CustomName.Contains(IgnoreTag); }

        // The first time: the log comes from Storage. Then the assembler that shows it: the one that has the block already,
        // else the first of ours. A block on any other assembler of ours is an old picture of the same log and goes;
        // the owner's text around it stays.
        void LogFind()
        {
            if (!_logRead)
            {
                _logRead = true;
                _logDay.Clear(); _logCnt.Clear();
                foreach (var row in _logStore.Split('|'))
                {
                    if (!LogRow(row)) continue;
                    var q = row.Split(' ');
                    int day = _logDay.IndexOf(q[0]);   // the same day twice: one line
                    if (day < 0) { day = _logDay.Count; _logDay.Add(q[0]); _logCnt.Add(new Dictionary<string, double>()); }
                    for (int i = 1; i < q.Length; i++) { var p = q[i].Split('='); Add(_logCnt[day], p[0], Num(p[1])); }
                }
            }
            if (_logAsm != null && LogCan(_logAsm)) return;
            _logAsm = null;
            IMyAssembler first = null;
            for (int i = 0; i < _asms.Count; i++)
            {
                if (!LogCan(_asms[i])) continue;
                if (first == null) first = _asms[i];
                if (!LogSplit(_asms[i].CustomData)) continue;
                if (_logAsm == null) _logAsm = _asms[i]; else _asms[i].CustomData = _logHead + _logTail;
            }
            if (_logAsm == null) _logAsm = first;
            if (_logAsm == null) return;
            // Written only when the text there says something else than the log.
            LogSplit(_logAsm.CustomData);
            bool same = _logRows.Count == _logDay.Count;
            for (int i = 0; same && i < _logDay.Count; i++) same = _logRows[i] == LogLine(i);
            if (!same) _logDirty = true;
        }

        void LogAdd(string name, double n)
        {
            if (!MatLog) return;
            LogFind();
            string day = DayStr(0); int i = _logDay.IndexOf(day);
            if (i < 0) { i = _logDay.Count; _logDay.Add(day); _logCnt.Add(new Dictionary<string, double>()); }
            Add(_logCnt[i], name, n); _logDirty = true;
        }

        // Argument zlecenia-kasuj: the log starts from nothing, at once in Storage and in the text.
        void LogReset()
        {
            if (!MatLog) return;
            LogFind();
            _logDay.Clear(); _logCnt.Clear(); _logDirty = true;
            LogTick();
        }

        // Old days go; Storage and the text are written only when something changed.
        void LogTick()
        {
            if (!MatLog) return;
            LogFind();
            string old = DayStr(MatLogDays - 1);
            for (int i = _logDay.Count - 1; i >= 0; i--) if (string.CompareOrdinal(_logDay[i], old) < 0) { _logDay.RemoveAt(i); _logCnt.RemoveAt(i); _logDirty = true; }
            if (!_logDirty) return;
            _logDirty = false;
            Save();
            if (_logAsm == null) return;
            bool has = LogSplit(_logAsm.CustomData);          // read again: the owner may have written there since
            if (_logDay.Count == 0 && !has) return;           // no empty log into a Custom Data that has none
            _hb.Clear(); _hb.Append(_logHead).Append(LogTop).Append(", sztuki na dzien; nie edytuj\n");
            for (int i = 0; i < _logDay.Count; i++) _hb.Append(LogLine(i)).Append('\n');
            _logAsm.CustomData = _hb.Append(LogEnd).Append('\n').Append(_logTail).ToString();
        }

        double _matSent = -1e9;

        // To everybody of the faction: every row, the worst first, as name:share of what is wanted. Names are those of the ores, Ice too.
        void MatSend()
        {
            if (!MatRadio || _matOrder.Count == 0 || _time - _matSent < MatRadioSec) return;
            _matSent = _time;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            _hb.Clear(); _hb.Append("prog=").Append(MatLow.ToString("0.##", inv)).Append(";lista=");
            for (int i = 0; i < _matOrder.Count; i++) _hb.Append(i > 0 ? "," : "").Append(_matOrder[i]).Append(':').Append(Math.Min(99, MatRatio(_matOrder[i])).ToString("0.##", inv));
            IGC.SendBroadcastMessage(NetChannel, new MyTuple<long, long, string, string>(Me.EntityId, 0, "SUROWCE", _hb.ToString()));
        }

        static string MatSym(string n)
        {
            return n == "Iron" ? "Fe" : n == "Nickel" ? "Ni" : n == "Cobalt" ? "Co" : n == "Silicon" ? "Si" : n == "Silver" ? "Ag" : n == "Gold" ? "Au" : n == "Platinum" ? "Pt" : n == "Magnesium" ? "Mg" : n == "Stone" ? "zwir" : n == "Ice" ? "lod" : n;
        }

        static string Amt(double kg) { return kg >= 1000 ? (kg / 1000).ToString("0.0") + " t" : kg >= 10 ? kg.ToString("0") + " kg" : kg.ToString("0.0") + " kg"; }

        // Symbol | bar: ingots in color, then the ore as its ingots in gray | percent | ingots / wanted | to mine, or the ore.
        void HudMat(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Open(s, out v);
            float hh = v.Height * 0.1f;   // a thin title, the rows are what matters here
            Box(f, "SquareSimple", v.Center.X, v.Y + hh / 2, v.Width * 0.98f, hh * 0.9f, _matLow.Length > 0 ? CRed : CCyan);
            Txt(f, s, (_queueOdd ? "SUROWCE*  na " : "SUROWCE  na ") + (BaseCost.Length > 0 ? MatBases.ToString("0.#") + " x baza" : _matSets.ToString("0.#") + " zest.") + (_logDay.Count > 0 ? " + " + MatLogDays + " dni" : "") + (_matLow.Length > 0 ? "  KOP!" : ""), v.X + v.Width * 0.04f, v.Y + hh / 2, v.Width * 0.92f, hh * 0.8f, Color.Black, AtLeft);
            v = new RectangleF(v.X, v.Y + hh, v.Width, v.Height - hh);
            h = v.Height / Math.Max(MatRows, _matOrder.Count);
            if (_matOrder.Count == 0) Txt(f, s, _matAny ? "niczego nie potrzeba" : "StockList jest pusta", v.Center.X, v.Y + h, v.Width * 0.9f, h * 0.6f, CGray);
            for (int i = 0; i < _matOrder.Count; i++)
            {
                string n = _matOrder[i];
                double need = _matNeed[n], ing = Get(_matIng, n), ore = Get(_matOre, n), r = (ing + ore) / need;
                Color c = Level(r, MatLow);
                float cy = v.Y + h * (i + 0.5f), w = v.Width, x = v.X + w * 0.14f, bw = w * 0.28f, bh = h * 0.6f;
                Txt(f, s, MatSym(n), v.X + w * 0.03f, cy, w * 0.1f, h * 0.85f, CWhite, AtLeft);
                Box(f, "SquareSimple", x + bw / 2, cy, bw, bh, CBarBg);
                float all = (float)Math.Min(1, r) * bw, own = (float)Math.Min(1, ing / need) * bw;
                if (all > 0.5f) Box(f, "SquareSimple", x + all / 2, cy, all, bh, CGray);
                if (own > 0.5f) Box(f, "SquareSimple", x + own / 2, cy, own, bh, c);
                Txt(f, s, Pct(r), v.X + w * 0.54f, cy, w * 0.1f, h * 0.85f, c, AtRight);
                Txt(f, s, Amt(ing) + " / " + Amt(need), v.X + w * 0.57f, cy, w * 0.24f, h * 0.75f, CWhite, AtLeft);
                if (r < MatLow) Txt(f, s, "KOP", v.Right - w * 0.03f, cy, w * 0.13f, h * 0.85f, CRed, AtRight);
                else if (ore > 0) Txt(f, s, "+ruda " + Amt(ore), v.Right - w * 0.03f, cy, w * 0.14f, h * 0.7f, CGray, AtRight);
            }
            f.Dispose();
        }

        void HudKit(IMyTextSurface s)
        {
            RectangleF v;
            var f = Open(s, out v);
            Color line = new Color(40, 78, 93);
            Txt(f, s, "ZAPASY BAZY", v.Center.X, v.Y + v.Height * 0.065f, v.Width * 0.93f, v.Height * 0.075f, CWhite);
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
            Txt(f, s, name, x, y, w, h * 0.068f, state > 0 ? CYellow : CWhite);
            Txt(f, s, value, x, y + h * 0.13f, w, h * 0.18f, c);
            Txt(f, s, note, x, y + h * 0.265f, w, h * 0.073f, CGray);
        }

        void HudWork(IMyTextSurface s)
        {
            RectangleF v; float h;
            bool al = _alarms.Count > 0;
            var f = Frame(s, al ? Alarm() : "PRODUKCJA", al ? CRed : CCyan, 4, out v, out h);
            Line(f, s, v, h, 0, "", "rafinerie", -1, _refOn > 0 ? CGreen : _oreKg > 0 && _refAll > 0 ? CYellow : CGray, _refAll == 0 ? "brak" : _refOn + "/" + _refAll + ", ruda " + Kg(_oreKg));
            Line(f, s, v, h, 1, "", "assemblery", -1, _asmOn > 0 ? CGreen : _poor ? CYellow : CGray, _asmAll == 0 ? "brak" : _asmOn + "/" + _asmAll + (_poor ? ", brak energii" : ""));
            if (_jam.Length > 0) Line(f, s, v, h, 2, "", "zapchane", -1, CRed, _jam);
            else if (_lack.Length > 0) Line(f, s, v, h, 2, "", "brakuje", -1, CYellow, _lack);
            else Line(f, s, v, h, 2, "", "zapas", -1, CWhite, Prod());
            Color c; string z = Zone(out c);
            Line(f, s, v, h, 3, "", "strefa", -1, c, z);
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

        // How much of their rated power the panels give now, and how many of them work.
        void HudSun(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "SLONCE", CSun, 4, out v, out h);
            int n = 0, all = 0;
            for (int i = 0; i < _panels.Count; i++) if (Ours(_panels[i])) { all++; if (_panels[i].IsWorking) n++; }
            double r = _light;
            SunIcon(f, v.X + v.Width * 0.25f, v.Y + h * 1.5f, Math.Min(v.Height * 0.6f, v.Width * 0.4f), r > 0.02 ? CSun : CGray);
            float x = v.X + v.Width * 0.52f, w = v.Width * 0.46f;
            Txt(f, s, Pct(r), x, v.Y + h * 0.8f, w, h * 1.3f, r > 0.9 ? CGreen : r > 0.5 ? CYellow : CRed, AtLeft);
            Txt(f, s, Pw(_solarMW), x, v.Y + h * 2.1f, w, h * 0.8f, CWhite, AtLeft);
            Txt(f, s, "panele " + n + "/" + all, v.Center.X, v.Y + h * 3.5f, v.Width * 0.94f, h * 0.75f, n < all ? CYellow : CGray);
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
            Color zc; string zn = Zone(out zc);
            Tile(f, s, v, 6, 4, "MyObjectBuilder_Component/ZoneChip", -1, zc, _zoneSt == 1 ? Dur(ZoneH * 60) + (_zoneGuess ? "?" : "") : _zoneSt == 2 ? "awaria" : zn);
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
            Txt(f, s, text, cx, y + h * 0.75f, iw * 0.94f, h * 0.42f, c);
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
            Txt(f, s, title, view.X + view.Width * 0.04f, view.Y + hh / 2, view.Width * 0.92f, hh * 0.8f, Color.Black, AtLeft);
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
            if (label.Length > 0) x += Txt(f, s, label, x, cy, v.Width * 0.33f, h * 0.5f, CGray, AtLeft) + pad;
            float vw = ratio >= 0 ? v.Width * 0.32f : end - x;
            Txt(f, s, text, end, cy, vw, h * 0.68f, c, AtRight);
            float bw = end - vw - pad - x;
            if (ratio < 0 || bw < 8) return;
            Box(f, "SquareSimple", x + bw / 2, cy, bw, h * 0.42f, CBarBg);
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            if (fill > 0.5f) Box(f, "SquareSimple", x + fill / 2, cy, fill, h * 0.42f, c);
        }

        // Text fitted into maxW x maxH, vertically centered on cy; returns its width.
        const TextAlignment AtLeft = TextAlignment.LEFT, AtRight = TextAlignment.RIGHT;
        float Txt(MySpriteDrawFrame f, IMyTextSurface s, string t, float x, float cy, float maxW, float maxH, Color c, TextAlignment a = TextAlignment.CENTER)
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
        static string Dur(double min) { return min >= 6000 ? ">99 h" : min >= 120 ? (min / 60).ToString("0.0") + " h" : Math.Max(0, min).ToString("0") + " min"; }
        static string Pw(double mw, bool sign = false)
        {
            return Math.Abs(mw) >= 0.9995 ? mw.ToString(sign ? "+0.0;-0.0" : "0.0") + " MW" : (mw * 1000).ToString(sign ? "+0;-0;0" : "0") + " kW";
        }

        //Copy to here
    }
}
