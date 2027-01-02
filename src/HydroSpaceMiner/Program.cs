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
        // HydroSpaceMiner - housekeeping of the space miner "Hydro Space Miner". The pilot flies and drills.
        // The script: sets the blocks up, runs the O2/H2 generators and the hydrogen engines, stops the drills
        // when the cargo is full, throws the stone out, and at a station unloads, refuels, recharges and rearms.
        // Docs: src/HydroSpaceMiner/README.md. Paste-ready copy: tools/pbmin.py.
        // Arguments: setup, kamien, rozladuj, stop, refresh, gps, usun <nr>, dok.

        // ------- CONFIG -------
        // Block setup. Done once after the script is pasted, again when a value below changes, and on "setup".
        // A world reload does not repeat it, so what you changed by hand stays.
        const string ShipName = "Hydro Space Miner";   // HUD text of the antenna and the beacon, "" = keep
        const float AntennaRange = 2000;        // m
        static readonly bool AntennaBroadcast = true;
        const float BeaconRange = 2000;         // m
        static readonly bool BeaconOn = true;
        const float OreRange = 150;             // m, ore detector (150 is the most on a large grid)
        static readonly bool OreShare = true;   // ore marks go out over the antenna
        const float TurretRange = 800;          // m
        static readonly bool TurretCharacters = true, TurretNeutrals = false, TurretMeteors = true, TurretIdleTurn = false;
        // O2/H2 generators: on when the hydrogen is below GenOnPct and there is ice, off at GenOffPct.
        // An early start on purpose: hydrogen weighs nothing and ice slows the ship, so little ice is carried about.
        // The 3 points between the two keep the generators from switching on and off all the time: after a stop
        // at 98% they wait until the hydrogen is below 95%.
        static readonly bool GenControl = true;
        const double GenOnPct = 0.95, GenOffPct = 0.98;
        // Hydrogen engines: on when the batteries are below EngOnPct, off at EngOffPct or when the hydrogen is down to EngMinH2.
        static readonly bool EngineControl = true;
        const double EngOnPct = 0.2, EngOffPct = 0.5, EngMinH2 = 0.1;
        const double MaxFill = 0.95;            // containers and drills this full: the drills are switched off
        // Stone: thrown out through the connector while not docked. Argument "kamien" switches it, the choice is kept.
        static readonly bool DumpStone = false;
        const double DumpMinKg = 200;           // starts with at least this much stone aboard
        // Docked: ore and ingots go to the containers of the other ship. Argument "rozladuj" switches it.
        static readonly bool AutoUnload = true;
        static readonly bool UnloadStone = true;
        const double IceKeepKg = 20000;         // ice that stays aboard as fuel
        // Docked: tanks on Stockpile until full, batteries on Recharge one at a time (the other keeps the ship alive).
        static readonly bool DockCharge = true;
        static readonly bool DockRearm = true;  // docked: ammunition from the other ship into the guns
        // Docked with nobody at the controls: thrusters and gyroscopes off, so they do not work against the ship
        // that carries the miner. They come back on when a pilot takes a seat or the connector lets go.
        // A block with Ignore in its name is left alone.
        static readonly bool DockQuiet = true;
        // Radio of the port of PaoloStartShip (src/Modules/DockRadio.cs): argument "dok" asks the base for a free
        // connector, or for leave to undock. The pilot flies; the cargo screen shows the way. It keeps the antenna on.
        static readonly bool RepairHud = true;      // damaged blocks get Show on HUD, also those the drone will weld; off again when repaired
        static readonly bool DockAsk = true;
        const double LowH2 = 0.2, LowBat = 0.2; // warnings on the screens
        // Deposit bookmarks: the place where an ore came into the cargo is kept (stone is not). Shown on the cargo
        // screen while not drilling. "gps" writes them to the Custom Data of this block, "usun 3" deletes number 3.
        static readonly bool DepositMarks = true;
        const double DepositMinKg = 100;        // less ore than this makes no bookmark
        const double DepositMergeM = 150;       // the same ore nearer than this is the same bookmark
        const int DepositMax = 60;
        static readonly bool DepositsToSeat = true;   // the list is kept in the Custom Data of the seat too, section [ZLOZA GPS]: easy to copy from
        // "lec 3" flies to bookmark 3 with the autopilot of a Remote Control block, "lec baza" to the place where the
        // base was heard last. "lec" or "stop" ends the flight. The pilot flies the last stretch.
        static readonly bool FlyTo = true;
        const double FlyStopM = 1000;           // m before the bookmark where it stops: the bookmark lies inside the asteroid.
                                                // A camera that looks ahead keeps the same distance from the rock it sees
        const double FlyLookM = 1500;           // m past that distance the camera looks: the room to brake in
        const double FlyBaseStopM = 500;        // m before the base
        const float FlySpeed = 95;              // m/s
        static readonly bool CockpitHud = true;
        // Seat screens: state, hydrogen, battery, keys, cargo, fuel (-1 = off). The number is the screen of the seat:
        // 0 top centre, 1 top left, 2 top right, 3 keyboard, 4 bottom left, 5 bottom right. Cargo with the deposits
        // and fuel have many lines and take the two upper side screens, the two bars the lower ones.
        static readonly int[] ScreenNo = { 0, 4, 5, 3, 1, 2 };
        // ----------------------

        IMyShipController _seat;                    // the seat of the pilot: its screens, its speed
        IMyShipController _pit;                     // for the repair module, which mends the grid of it: one that works, on the grid of this block
        IMyShipConnector _con;
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyShipController> _seats = new List<IMyShipController>();
        readonly List<IMyShipDrill> _drills = new List<IMyShipDrill>();
        readonly List<IMyCargoContainer> _boxes = new List<IMyCargoContainer>();
        readonly List<IMyCargoContainer> _dst = new List<IMyCargoContainer>();
        readonly List<IMyShipConnector> _myCons = new List<IMyShipConnector>();   // the ones this script runs
        readonly List<IMyShipDrill> _drillsAll = new List<IMyShipDrill>();        // also with Ignore: a drone does not come while any of them turns
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyGyro> _gyrosAll = new List<IMyGyro>();                 // also with Ignore: one of them turning the ship keeps a drone away
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();     // all of them, also with Ignore: for the repair modules, which must know what is docked
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();   // hydrogen only
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
        readonly List<IMyPowerProducer> _engs = new List<IMyPowerProducer>();
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<IMyTerminalBlock> _inv = new List<IMyTerminalBlock>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly IMyTextSurface[] _scr = new IMyTextSurface[6];
        readonly StringBuilder _sb = new StringBuilder(), _hb = new StringBuilder();

        int _run;
        readonly HashSet<long> _hud = new HashSet<long>();      // blocks this script switched Show on HUD on for; kept in Storage
        readonly List<long> _hudOff = new List<long>();
        readonly HashSet<long> _hudWant = new HashSet<long>();
        readonly Dictionary<long, int> _hudMiss = new Dictionary<long, int>();   // block out of reach -> seconds tried
        List<Hurt> _hudList;            // the list of the module as it was: a new one means it has looked the ship over
        bool _hudReady;
        IMyRemoteControl _rc, _flyRc;               // the autopilot of the game flies to a bookmark; _flyRc: the block of the flight that is on
        bool _fly;
        bool _dkInside;                             // the connector is in the lane of the known port now, with leave or without
        string _flyKey;                             // "lec" waits for this run to know the port
        Vector3D _flyAt, _flyTo;                    // where it stops; the bookmark itself
        bool _flyLook;                              // cameras look for the rock (to the base: for a hull too) on the way; false: an old flight to the base, its place not written down
        const string FlyBaseName = "baza";          // the name of the flight to the base, in Storage too
        double _flyLookT;
        string _flyMsg = "";                        // what the flight has to say, on a line of its own for 60 s
        double _flyMsgT, _flyGraceT, _flyRay1T, _flyAcc;   // until when a flight with no ray yet is not judged by its sight; time of its first ray (-1: none); last braking measured, m/s2
        const double FlyGraceS = 10;                // s: the turn to the bookmark and the first charge of the camera
        readonly List<double> _flyRayM = new List<double>(), _flyRayT = new List<double>();   // rays of the last 4 s: reach from the Remote Control, time
        bool _flyMsgEnd;                            // the message tells why the flight was ended: on the screen of the seat too
        readonly HashSet<long> _own = new HashSet<long>();   // the grids of this ship, read anew at every ray that hits a grid
        readonly List<IMyTerminalBlock> _ownB = new List<IMyTerminalBlock>();
        readonly Dictionary<long, double> _flyHid = new Dictionary<long, double>();   // camera: until when it is left out, its ray ended on this ship
        readonly Dictionary<long, double> _flyUsed = new Dictionary<long, double>();  // camera: time of its last ray
        const double FlyHidS = 30;
        // The cameras that could send the ray of this second: block, reach, end of the ray, time of its last ray.
        readonly List<IMyCameraBlock> _lkC = new List<IMyCameraBlock>();
        readonly List<double> _lkM = new List<double>(), _lkU = new List<double>();
        readonly List<Vector3D> _lkA = new List<Vector3D>();
        bool _flyShort;                             // told once: the raycast of the server is shorter than FlyStopM
        readonly List<IMyCameraBlock> _cams = new List<IMyCameraBlock>(), _camsOn = new List<IMyCameraBlock>();
        string _flyName = "";
        bool _refDue, _port;                        // _port: something is docked to a connector, also to one with Ignore
        double _time;
        string _status = "", _missing = "", _setupRep = "", _fixText = "";
        double _msSum, _msAvg; int _msN;

        double _h2 = -1, _h2L, _h2Cap, _batPct = -1, _batNet;
        double _mass, _speed, _stopM, _engMW;
        double _oreKg, _stoneKg, _ice, _iceGen, _fill;
        int _drillsOn, _gensOn;
        readonly List<string> _kind = new List<string>();   // cargo by item type, heaviest first
        readonly List<double> _kindKg = new List<double>();

        bool _dump = DumpStone, _auto = AutoUnload;
        bool _genOn, _engOn, _docked, _wasDocked, _quiet, _throw, _stock, _noGas, _noPow, _empty;
        double _dumpKg, _dumpT, _dumpHold = -1, _gasT, _gasLast, _powT;
        int _gunNo;
        IMyBatteryBlock _chg;
        string _dock = "";
        // Radio of the port. _dkIn: the ship holds the lane in front of the port, from the moment it enters with leave
        // (or lets go of the port) until its connector is out of the lane, whatever the radio says meanwhile.
        bool _dkWant, _dkLeave, _dkIn, _dkOff, _dkKey, _dkHas, _dkSeen, _dkLive, _dkGo, _dkMeasure, _dkWasDocked;
        long _dkPort, _dkCon;                       // the port of this manoeuvre and the connector of the ship in it; kept while it is in the lane
        MatrixD _dkP;                               // its face, as last heard
        Vector3D _dkLast, _dkMark; bool _dkLastOk;         // where a port of the base was heard last: kept over a reload, to find the way back
        double _dkLen = 30, _dkAlong, _dkSide, _dkHold;    // m: the lane, the connector along and off its axis

        class Dep { public string Ore; public Vector3D Pos; public double Kg; }
        readonly List<Dep> _deps = new List<Dep>();
        readonly Dictionary<string, double> _oreNow = new Dictionary<string, double>(), _orePrev = new Dictionary<string, double>();
        class Pend { public double Kg, T; public Vector3D Pos; }   // ore that came in, not yet enough for a bookmark
        readonly Dictionary<string, Pend> _gain = new Dictionary<string, Pend>();
        readonly HashSet<long> _invIds = new HashSet<long>();
        bool _oreBase, _depDirty;
        double _digT = -1e9;                        // last time ore came in
        readonly int[] _near = new int[4];          // the bookmarks of the page that is shown
        readonly List<int> _order = new List<int>();          // all of them, the nearest first
        readonly List<double> _orderM = new List<double>();   // m to each, by its number
        int _depPage;
        string _gpsMsg = "";                        // what "gps" did, shown for 30 s
        double _gpsMsgT;
        string _gpsErr = "";                        // what went wrong with the list in the seat, "" = nothing
        bool _gpsDue = true;
        double _gpsT;
        readonly double[] _nearM = new double[4];
        int _nearN;

        static string Sig
        {
            get
            {
                return ShipName + AntennaRange + AntennaBroadcast + BeaconRange + BeaconOn + OreRange + OreShare + TurretRange
                    + TurretCharacters + TurretNeutrals + TurretMeteors + TurretIdleTurn;
            }
        }

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            string[] a = (Storage ?? "").Split('\n');
            bool known = a.Length >= 2 && a[0] == Sig;
            if (a.Length >= 2 && a[1].Length >= 3) { _dump = a[1][0] == '1'; _auto = a[1][1] == '1'; _wasDocked = a[1][2] == '1'; }
            if (a.Length >= 2 && a[1].Length >= 5) { _genOn = a[1][3] == '1'; _engOn = a[1][4] == '1'; }
            if (a.Length >= 2 && a[1].Length >= 6) _quiet = a[1][5] == '1';
            long flyId = 0; bool flyOld = false;
            for (int i = 2; i < a.Length; i++)
            {
                string[] z = a[i].Split('|'); double x, y, w, kg;
                if (z.Length == 4 && z[0] == "B" && double.TryParse(z[1], out x) && double.TryParse(z[2], out y) && double.TryParse(z[3], out w)) { _dkLast = _dkMark = new Vector3D(x, y, w); _dkLastOk = true; }
                if ((z.Length == 6 || z.Length == 9) && z[0] == "F" && long.TryParse(z[1], out flyId) && double.TryParse(z[2], out x) && double.TryParse(z[3], out y) && double.TryParse(z[4], out w))
                {
                    _flyAt = new Vector3D(x, y, w); _flyName = z[5];
                    // The bookmark of the flight: with it the cameras go on looking after a reload.
                    _flyLook = z.Length == 9 && double.TryParse(z[6], out x) && double.TryParse(z[7], out y) && double.TryParse(z[8], out w);
                    if (_flyLook) _flyTo = new Vector3D(x, y, w);
                    flyOld = z.Length == 6 && z[5] != FlyBaseName;   // a flight to a bookmark of the version before the cameras
                }
                else if (z[0] == "F") flyId = 0;
                if (z[0] == "C") for (int j = 1; j < z.Length; j++)
                {
                    long id; IMyCameraBlock c = long.TryParse(z[j], out id) ? GridTerminalSystem.GetBlockWithId(id) as IMyCameraBlock : null;
                    if (c != null && !_camsOn.Contains(c)) _camsOn.Add(c);
                }
                if (z[0] == "H") for (int j = 1; j < z.Length; j++) { long id; if (long.TryParse(z[j], out id)) _hud.Add(id); }
                if (z.Length >= 2 && z[0] == "D")
                {
                    DockRadioLoad(z[1]); int bits;
                    if (z.Length == 5 && int.TryParse(z[2], out bits) && long.TryParse(z[3], out _dkPort) && long.TryParse(z[4], out _dkCon))
                    { _dkWant = (bits & 1) != 0; _dkLeave = (bits & 2) != 0; _dkIn = (bits & 4) != 0; _dkOff = (bits & 8) != 0; }
                }
                if (z.Length == 6 && z[0] == "Z" && z[1].Length > 0 && double.TryParse(z[2], out x) && double.TryParse(z[3], out y) && double.TryParse(z[4], out w)
                    && double.TryParse(z[5], out kg) && _deps.Count < DepositMax)
                    _deps.Add(new Dep { Ore = z[1], Pos = new Vector3D(x, y, w), Kg = kg });
            }
            Refresh();
            _dpOther = NetHear;   // the radio of the port leaves the faction channel its messages
            _dkWasDocked = _wasDocked;   // a request to leave was on: letting go before the first run still counts
            if (!DockAsk)
            {
                // The radio of the port was switched off in the script: nothing is asked, and a connector it had switched off comes back.
                if (_dkOff) for (int i = 0; i < _myCons.Count; i++) if (!_myCons[i].Closed && _myCons[i].EntityId == _dkCon) _myCons[i].Enabled = true;
                _dkWant = _dkLeave = _dkIn = _dkOff = false; _dkPort = _dkCon = 0;
            }
            ThrowOut(false);   // the game keeps Throw Out over a reload; an open connector would throw ore
            if (!known) { Setup(); Save(); }
            Measure(); CountCargo(); OreBase();
            // The repair module starts to listen here: a drone at work may speak before the first run reads the mail.
            // Also with FlyTo switched off since: a flight of this script must be found to be stopped.
            if (flyId != 0) { FlyResume(flyId); if (!FlyTo) FlyEnd(); if (_fly) Measure(); }   // in flight the Remote Control tells speed and mass
            // The old version stopped 150 m before the bookmark and did not write the bookmark down: not flown on.
            if (_fly && !flyOld && !_flyLook) FlySay("lec: lot do bazy sprzed aktualizacji, bez kamery; lec baza wlaczy ja");
            if (_fly && flyOld) { FlyEnd(); _status = "lec: przerwane po aktualizacji skryptu, podaj lec <nr> jeszcze raz"; }
            if (!_fly && _camsOn.Count > 0) { CamsOff(); Save(); }   // cameras of a flight that is over
            _nhQuiet = _fly;
            _hudList = _fxList;   // before the module looks the ship over for the first time
            GuestTick("start");
        }

        // The welder drone of a base in reach repairs the ship (src/Modules/ServiceGuest.cs). It comes only to a ship that
        // stands free and holds itself still, with nothing flying out of it. All of it as it is in this very run.
        void RepairTick()
        {
            bool dark = _fxDark;
            if (!RepairAsk) FixFlame();   // repairs switched off in CONFIG: thrusters the module left off still come back
            _nhQuiet = _fly;   // no drone is called or kept during the flight: it would switch thrusters off at a nozzle
            string no = _docked || _port ? "w porcie" : _fly ? "autopilot" : "";
            // What throws out or drills, whoever switched it on: the mouse does not show in Enabled, Ignore does not stop a drill.
            for (int i = 0; i < _cons.Count && no.Length == 0; i++) if (!_cons[i].Closed && _cons[i].ThrowOut) no = "wyrzuca kamien";
            for (int i = 0; i < _drillsAll.Count && no.Length == 0; i++) if (!_drillsAll[i].Closed && (_drillsAll[i].Enabled || _drillsAll[i].IsActivated)) no = "wierci";
            if (no.Length == 0) no = DriveNo();
            double ant = _gsAntT;
            GuestTick(no);
            // The module has just switched thrusters on again after a repair at a nozzle: in a port with nobody aboard they stay off.
            if (dark && !_fxDark && _docked && DockQuiet && _quiet) Drive(false);
            // The module has just put the antennas back as they were before a repair: the radio of the port wants them on.
            if (DockAsk && DockRadioRange > 0 && _gsAntT != ant && !_nhWant && _nhWho == 0)
                for (int i = 0; i < _ants.Count; i++)
                    if (!_ants[i].Closed && (!_ants[i].Enabled || !_ants[i].EnableBroadcasting || _ants[i].Radius < DockRadioRange)) _dkMeasure = true;
        }

        // Why the ship does not hold itself still, "" = it does. A drone comes only to a ship that keeps its place by itself.
        string DriveNo()
        {
            // The grid that is mended is that of _pit, and the dampeners are read there.
            if (_pit == null || _pit.Closed || !_pit.IsFunctional) return "brak sprawnego kokpitu";
            bool thr = false, gyro = false, turns = false;
            for (int i = 0; i < _thr.Count && !thr; i++) thr = !_thr[i].Closed && _thr[i].IsWorking;
            for (int i = 0; i < _gyrosAll.Count; i++)
            {
                var g = _gyrosAll[i];
                if (g.Closed || !g.IsWorking) continue;
                // On override with nothing set it holds the ship as well; with a turn set it turns her.
                if (g.GyroOverride && (g.Yaw != 0 || g.Pitch != 0 || g.Roll != 0)) turns = true; else gyro = true;
            }
            return !thr ? "silniki wylaczone" : turns ? "zyroskop na override obraca statek" : !gyro ? "zyroskopy wylaczone" : !_pit.DampenersOverride ? "tlumienie wylaczone" : "";
        }

        // Damaged blocks show on the HUD, so the pilot finds them: those for the drone and those it cannot reach. Only the ones this script
        // switched on go off again, so a mark the pilot set stays.
        void HudTick()
        {
            if (_hudList != _fxList || _time > 60) { _hudList = _fxList; _hudReady = true; }
            bool on = RepairHud && RepairAsk, ch = false;
            // What should show now. The integrity is read here: the module stops looking when the cockpit is lost,
            // and a block the pilot has welded must lose its mark all the same.
            _hudWant.Clear();
            for (int i = 0; on && i < _fxList.Count; i++)
            {
                var h = _fxList[i]; var b = h.B;
                // From the list of the rebuilding: gone, or put back and not finished yet. The second one stands and can be marked.
                if (b == null && h.I >= 0 && _pit != null && !_pit.Closed && FixState(h) == 2)
                {
                    var made = FixSlim(h);
                    if (made != null) b = made.FatBlock as IMyTerminalBlock;
                }
                if (b == null || b.Closed || !b.IsSameConstructAs(Me) || Ignored(b)) continue;
                var sl = b.CubeGrid.GetCubeBlock(b.Position);
                if (sl == null || (sl.BuildIntegrity - sl.CurrentDamage) / sl.MaxIntegrity >= RepairBelow) continue;
                _hudWant.Add(b.EntityId); _hudMiss.Remove(b.EntityId);
                if (!b.ShowOnHUD && !_hud.Contains(b.EntityId)) { b.ShowOnHUD = true; _hud.Add(b.EntityId); ch = true; }
            }
            if (_hud.Count > 0 && (!on || _hudReady))
            {
                _hudOff.Clear();
                foreach (long id in _hud) if (!_hudWant.Contains(id)) _hudOff.Add(id);
                for (int i = 0; i < _hudOff.Count; i++)
                {
                    long id = _hudOff[i]; int miss;
                    var b = GridTerminalSystem.GetBlockWithId(id);
                    if (b != null && b.IsSameConstructAs(Me)) b.ShowOnHUD = false;
                    else
                    {
                        // Out of reach: a part of the ship that came off for a while, or a block that is gone for good.
                        // Tried for 10 minutes, then forgotten.
                        _hudMiss.TryGetValue(id, out miss);
                        if (++miss < 600) { _hudMiss[id] = miss; continue; }
                    }
                    _hud.Remove(id); _hudMiss.Remove(id); ch = true;
                }
            }
            if (ch) Save();
        }

        // One queue for all the radio modules: the faction channel first, then the port.
        void Mail()
        {
            // After a change of connector the base goes on for a minute with answers meant for the old one, and they do not
            // say which one they are for: none is taken until then.
            bool hold = _time < _dkHold && !_docked;   // in a port the answers are told apart by the connector that stands in it
            while (IGC.UnicastListener.HasPendingMessage)
            {
                var m = IGC.UnicastListener.AcceptMessage();
                if (!NetHear(m) && DockAsk && !hold) DockRadioHear(m);
            }
        }

        public void Save()
        {
            var b = new StringBuilder();
            b.Append(Sig).Append('\n').Append(_dump ? '1' : '0').Append(_auto ? '1' : '0').Append(_docked ? '1' : '0').Append(_genOn ? '1' : '0').Append(_engOn ? '1' : '0').Append(_quiet ? '1' : '0');
            // Whole meters and kilograms: no decimal mark, so the language of the computer does not matter.
            for (int i = 0; i < _deps.Count; i++)
                b.Append("\nZ|").Append(_deps[i].Ore).Append('|').Append(Whole(_deps[i].Pos.X)).Append('|').Append(Whole(_deps[i].Pos.Y)).Append('|')
                    .Append(Whole(_deps[i].Pos.Z)).Append('|').Append(Whole(_deps[i].Kg));
            if (DockAsk) b.Append("\nD|").Append(DockRadioSave()).Append('|').Append(DkBits).Append('|').Append(_dkPort).Append('|').Append(_dkCon);
            if (_dkLastOk) { _dkMark = _dkLast; b.Append("\nB|").Append(Whole(_dkLast.X)).Append('|').Append(Whole(_dkLast.Y)).Append('|').Append(Whole(_dkLast.Z)); }
            if (_fly && _flyRc != null) b.Append("\nF|").Append(_flyRc.EntityId).Append('|').Append(Whole(_flyAt.X)).Append('|').Append(Whole(_flyAt.Y)).Append('|').Append(Whole(_flyAt.Z)).Append('|').Append(_flyName.Replace('|', ' '));
            if (_fly && _flyRc != null && _flyLook) b.Append('|').Append(Whole(_flyTo.X)).Append('|').Append(Whole(_flyTo.Y)).Append('|').Append(Whole(_flyTo.Z));
            if (_camsOn.Count > 0) { b.Append("\nC"); for (int i = 0; i < _camsOn.Count; i++) b.Append('|').Append(_camsOn[i].EntityId); }
            if (_hud.Count > 0) { b.Append("\nH"); foreach (long id in _hud) b.Append('|').Append(id); }
            Storage = b.ToString(); _depDirty = false;
        }

        public void Main(string arg, UpdateType u)
        {
            _run++;
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            if (!string.IsNullOrEmpty(arg)) Command(arg.Trim().ToLower());
            bool sec = _run % 6 == 0;
            // A rebuilt ship is picked up within a minute. Not while the repair module is going through the blocks.
            if (_run % 360 == 0) _refDue = true;
            if (_refDue && _fxAt < 0 && _fxAtMade < 0) { _refDue = false; Refresh(); if (_depDirty) Save(); }
            Dock();
            Mail();
            if (DockAsk) DockAskTick();
            if (sec) Measure();   // before the flight is judged by it
            if (_flyKey != null) { string key = _flyKey; _flyKey = null; Fly(key); }
            FlyTick();
            if (sec) { CountCargo(); DepositTick(); GenTick(); EngineTick(); DrillStop(); GpsSync(); }
            if (_docked) DockTick(sec);
            StoneTick(sec);
            RepairTick();
            if (sec) { HudTick(); Show(); }
            _msSum += Runtime.LastRunTimeMs; _msN++;
            if (_msN >= 60) { _msAvg = _msSum / _msN; _msSum = 0; _msN = 0; }
        }

        void Command(string arg)
        {
            if (arg == "setup") { Refresh(); Setup(); Drills(false); ThrowOut(false); Save(); _status = "setup zrobiony"; }
            else if (arg == "kamien") { _dump = !_dump; _dumpHold = -1; if (!_dump) ThrowOut(false); Save(); _status = _dump ? "kamien: wyrzucam" : "kamien: zabieram"; }
            else if (arg == "rozladuj") { _auto = !_auto; _empty = false; _refused.Clear(); _again = false; Save(); _status = _auto ? "rozladunek w porcie: tak" : "rozladunek w porcie: nie"; }
            else if (arg == "stop") { bool flew = _fly; FlyEnd(); Drills(false); ThrowOut(false); _dumpHold = _time + 60; _status = "stop: wiertla i wyrzut wylaczone" + (flew ? ", autopilot tez" : ""); }
            else if (arg == "lec" || arg.StartsWith("lec ")) _flyKey = arg.Substring(3).Trim();   // decided after Dock(), with the port as it is now
            else if (arg == "refresh") { Refresh(); _status = "bloki odswiezone"; }
            else if (arg == "gps") GpsOut();
            else if (arg == "zloza") { _depPage++; Nearest(); _status = _deps.Count == 0 ? "zloza: nie ma zakladek" : "zloza: strona " + (_depPage + 1) + "/" + DepPages; }
            else if (arg == "dok") { if (DockAsk) _dkKey = true; else _status = "dok: wylaczone (DockAsk)"; }   // docked or not is read first
            else if (arg.StartsWith("usun"))
            {
                int n;
                if (int.TryParse(arg.Substring(4).Trim(), out n) && n >= 1 && n <= _deps.Count)
                {
                    _status = "usunieta zakladka #" + n + ": " + _deps[n - 1].Ore;
                    _deps.RemoveAt(n - 1); Save(); Nearest(); _gpsDue = true;
                }
                else _status = _deps.Count == 0 ? "usun: nie ma zakladek" : "usun: podaj numer 1-" + _deps.Count;
            }
            else _status = "nieznany argument: " + arg;
        }

        // The autopilot of the game does the flying; the script gives it the place and watches for the end.
        // Called after Dock() and DockAskTick(): docked or in the lane of a port is as it is in this run.
        void Fly(string a)
        {
            if (!FlyTo) { _status = "lec: wylaczone (FlyTo)"; return; }
            if (a.Length == 0)
            {
                if (_fly) { FlyEnd(); _status = "lec: przerwane"; }
                else _status = "lec: podaj numer zloza" + (_deps.Count > 0 ? " 1-" + _deps.Count : "") + " albo baza";
                return;
            }
            Vector3D to; double keep; string name; int n;
            if (a == "baza")
            {
                if (!_dkLastOk) { _status = "lec: nie znam pozycji bazy"; return; }
                to = _dkLast; keep = FlyBaseStopM; name = FlyBaseName;
            }
            else if (int.TryParse(a, out n) && n >= 1 && n <= _deps.Count) { to = _deps[n - 1].Pos; keep = FlyStopM; name = _deps[n - 1].Ore + " #" + n; }
            else { _status = _deps.Count == 0 ? "lec: nie ma zakladek" : "lec: podaj numer 1-" + _deps.Count + " albo baza"; return; }
            // A new place is asked for: the old flight is over, whatever comes of the new one.
            FlyEnd();
            if (_rc == null || _rc.Closed || !_rc.IsFunctional) { _status = "lec: brak sprawnego Remote Control"; return; }
            if (_docked || _port) { _status = "lec: najpierw odepnij"; return; }
            if (_dkIn || _dkInside) { _status = "lec: najpierw wylec z korytarza portu po osi"; return; }
            if (_nhWho != 0) { _status = "lec: dron naprawia statek, poczekaj"; return; }
            // The repair module keeps the thrusters at a welded nozzle off for a while after the work: no braking yet.
            // All thrusters of the ship, also with Ignore: the module marks them all the same.
            for (int i = 0; i < _tmp.Count; i++) if (_tmp[i] is IMyThrust && Ours(_tmp[i]) && _tmp[i].CustomData.Contains(FlameMark)) { _status = "lec: silniki po naprawie jeszcze wylaczone, poczekaj 20 s"; return; }
            Vector3D from = _rc.GetPosition();
            double d = Vector3D.Distance(from, to);
            if (d <= keep + 20) { _status = "lec: " + name + " jest " + Whole(d) + " m stad, dalej lec sam"; return; }
            Drills(false);
            if (_quiet) Drive(true);
            // A gyroscope on override would not let the autopilot turn the ship.
            for (int i = 0; i < _gyros.Count; i++) if (!_gyros[i].Closed && _gyros[i].GyroOverride) _gyros[i].GyroOverride = false;
            // Whole meters: the same numbers go to Storage, and after a reload the route is known by them.
            _flyAt = Vector3D.Round(to + (from - to) / d * keep); _flyName = name; _flyRc = _rc;
            _flyTo = Vector3D.Round(to); _flyLook = true; _flyLookT = 0; _flyHid.Clear(); _flyUsed.Clear(); _flyShort = false; _flyRayM.Clear(); _flyRayT.Clear(); _flyGraceT = _time + FlyGraceS; _flyRay1T = -1; _flyAcc = 0;
            _rc.ClearWaypoints();
            _rc.AddWaypoint(_flyAt, "HSM " + name);
            _rc.FlightMode = FlightMode.OneWay;
            _rc.SpeedLimit = FlySpeed;
            _rc.SetCollisionAvoidance(true);
            _rc.SetDockingMode(false);
            // The nose of the ship is that of the seat, however the Remote Control was put on.
            _rc.Direction = _seat != null && !_seat.Closed && _seat != _rc
                ? Base6Directions.GetClosestDirection((Vector3)Vector3D.TransformNormal(_seat.WorldMatrix.Forward, MatrixD.Transpose(_rc.WorldMatrix)))
                : Base6Directions.Direction.Forward;
            _rc.DampenersOverride = true;
            _rc.SetAutoPilotEnabled(true);
            if (!_rc.IsAutoPilotEnabled) { _flyRc = null; _status = "lec: autopilot sie nie wlaczyl"; return; }
            _fly = true; _flyMsg = ""; _flyMsgEnd = false; Save();
            Measure();   // the drive may have been switched on a moment ago: the old measure knows no thrust
            _status = "lec: " + name + ", " + Whole(d - keep) + " m, stop " + Whole(keep) + " m przed celem" + (_flyLook && _cams.Count == 0 ? ", brak kamery" : "");
            // On its own line too, the status line may be taken over at once; said, so not said again in flight.
            if (_flyLook && _cams.Count == 0) { _flyShort = true; FlySay("lec: brak kamery, stop tylko wedlug zapisanej pozycji"); }
        }

        // Always on the block the flight was started with, whatever Refresh has chosen since.
        void FlyEnd()
        {
            if (!_fly) return;
            _fly = false;
            if (_flyRc != null && !_flyRc.Closed && _flyRc.IsAutoPilotEnabled) _flyRc.SetAutoPilotEnabled(false);
            _flyRc = null; CamsOff(); Save();
        }

        // Only the cameras this flight switched to raycast; their ids are in Storage, so a reload in flight does not lose them.
        // A camera that left the ship or got Ignore since is not touched.
        void CamsOff()
        {
            for (int i = 0; i < _camsOn.Count; i++) if (Ours(_camsOn[i]) && !Ignored(_camsOn[i])) _camsOn[i].EnableRaycast = false;
            _camsOn.Clear();
        }

        // The flight ends and the ship stops. The pilot may have switched the dampeners off in flight: without them it drifts on.
        void FlyBrake(string why)
        {
            var rc = _flyRc;
            FlyEnd();
            rc.DampenersOverride = true;
            FlySay(why); _flyMsgEnd = true; _status = why;   // the end of the flight: on the screen of the seat too
        }

        // On a line of its own for a minute: the status line is taken over by other things (stone, port).
        void FlySay(string what) { _flyMsg = what; _flyMsgT = _time; _flyMsgEnd = false; }

        // Is it a grid of this ship as it is now: a rotor head may have come off or on since the last Refresh.
        // A list of its own: _tmp belongs to Refresh and the repair module.
        bool OwnGrid(long id)
        {
            _own.Clear(); _ownB.Clear();
            GridTerminalSystem.GetBlocksOfType(_ownB, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _ownB.Count; i++)
            {
                _own.Add(_ownB[i].CubeGrid.EntityId);
                var mech = _ownB[i] as IMyMechanicalConnectionBlock;   // its top part may hold no terminal block
                if (mech != null && mech.TopGrid != null) _own.Add(mech.TopGrid.EntityId);
            }
            _ownB.Clear();
            return _own.Contains(id);
        }

        // A camera looks along the line from the Remote Control to the bookmark. Rock nearer than the bookmark says:
        // the stop point goes FlyStopM before the rock; when the ship is already nearer than that, it brakes at once.
        // One ray a second at most. All distances are counted from the Remote Control, wherever the camera sits.
        void FlyLook()
        {
            if (!_flyLook || _time < _flyLookT) return;
            // To the base: its hull or another ship on the line counts as the rock does, with the distance of the base.
            bool toBase = _flyName == FlyBaseName; double keep = toBase ? FlyBaseStopM : FlyStopM;
            // The way to brake from the speed limit, by the thrust measured against the present velocity (Measure).
            // Unknown while the ship stands: FlyLookM then.
            // The limit the flight began with, not one lowered below: the sight wanted stays the same.
            // While the ship stands for a moment the last measure of this flight holds.
            double acc = _stopM > 0 ? _speed * _speed / (2 * _stopM) : 0, top = FlySpeed;
            bool fresh = acc > 0;   // measured in this second: only then may the limit go up
            if (fresh) _flyAcc = acc; else acc = _flyAcc;
            double look = acc > 0 ? Math.Max(FlyLookM, top * top / (2 * acc) * 1.2 + top * 4) : FlyLookM;   // 4 s: charging and the gap between rays
            Vector3D from = _flyRc.GetPosition(), dir = _flyTo - from; double left = dir.Length();
            if (left < 1) return;
            dir /= left;
            double want = Math.Min(left, keep + look);   // how far ahead of the Remote Control the ray should end
            Vector3D end = from + dir * want;
            // The ray comes from the camera that reaches the farthest of those that have that point in the cone and are charged now.
            IMyCameraBlock cam = null; double reach = 0, hidM = 0, camU = 0, hidU = 0, far = 0;
            _lkC.Clear(); _lkM.Clear(); _lkA.Clear(); _lkU.Clear(); Vector3D aim = Vector3D.Zero, hidAim = Vector3D.Zero; IMyCameraBlock hid = null;
            for (int i = 0; i < _cams.Count; i++)
            {
                var c = _cams[i];
                if (!Ours(c) || Ignored(c) || !c.IsFunctional || !c.Enabled) continue;
                if (!c.EnableRaycast)
                {
                    c.EnableRaycast = true;
                    if (!_camsOn.Contains(c)) { _camsOn.Add(c); Save(); }   // another script may switch it off again and again
                }
                Vector3D cp = c.GetPosition(), cd = end - cp; double cl = cd.Length();
                if (cl < 1) continue;
                cd /= cl;
                if (Vector3D.Dot(c.WorldMatrix.Forward, cd) < Math.Cos(MathHelper.ToRadians(c.RaycastConeLimit))) continue;   // looks elsewhere
                double cm = c.RaycastDistanceLimit;   // the limit of the block on this server, below 0: none
                Vector3D ca = cm >= 0 && cl > cm ? cp + cd * cm : end;
                double cr = Vector3D.Distance(from, ca);
                if (!c.CanScan(ca)) continue;
                // A camera whose ray ended on this ship is left out for FlyHidS, then tried again; sooner only when
                // no other is ready, the one not used for the longest time first.
                // Of the others the farthest reach wins, and of those that reach the same the one not used for the longest time:
                // so every camera gets its try before one that was hidden gets its second.
                double ht, ut;
                if (!_flyUsed.TryGetValue(c.EntityId, out ut)) ut = -1;
                if (_flyHid.TryGetValue(c.EntityId, out ht) && _time < ht) { if (hid == null || ut < hidU) { hid = c; hidM = cr; hidAim = ca; hidU = ut; } }
                else { _lkC.Add(c); _lkM.Add(cr); _lkA.Add(ca); _lkU.Add(ut); if (cr > far) far = cr; }
            }
            for (int i = 0; i < _lkC.Count; i++)
                if (_lkM[i] >= far - 1 && (cam == null || _lkU[i] < camU)) { cam = _lkC[i]; reach = _lkM[i]; aim = _lkA[i]; camU = _lkU[i]; }
            _lkC.Clear();
            if (cam == null && hid != null) { cam = hid; reach = hidM; aim = hidAim; }
            // The ray first, the speed after it: the speed goes by what the cameras really reached in the last 4 s.
            bool got = false; MyDetectedEntityInfo hit = new MyDetectedEntityInfo();
            if (cam != null)
            {
                hit = cam.Raycast(aim);
                _flyLookT = _time + 1; _flyUsed[cam.EntityId] = _time;
                // A ray that ended on a grid of this ship (rotor and piston parts too) saw nothing: it is not counted.
                if (!hit.IsEmpty() && (hit.Type == MyDetectedEntityType.LargeGrid || hit.Type == MyDetectedEntityType.SmallGrid) && OwnGrid(hit.EntityId)) _flyHid[cam.EntityId] = _time + FlyHidS;
                else
                {
                    got = true;
                    _flyHid.Remove(cam.EntityId);
                    _flyRayM.Add(reach); _flyRayT.Add(_time);
                    if (_flyRay1T < 0) _flyRay1T = _time;
                }
            }
            double sight = 0;
            for (int i = _flyRayT.Count - 1; i >= 0; i--)
            {
                if (_time - _flyRayT[i] > 4) { _flyRayT.RemoveAt(i); _flyRayM.RemoveAt(i); }
                else if (_flyRayM[i] > sight) sight = _flyRayM[i];
            }
            // 4 s without a ray as long as wanted (charging, used by another script, the limit of the block, no camera
            // that looks there): the ship flies by the shorter sight it has. Judged from 4 s after the first ray of the
            // flight (a camera that reaches farther gets its time); with no ray at all from the end of the grace,
            // in which the ship turns to the bookmark and the cameras charge.
            if (_flyRay1T >= 0 ? _time >= _flyRay1T + 4 : _time >= _flyGraceT)
            {
                float sp = FlySpeed;
                if (sight < want - 5)
                {
                    if (sight <= keep)
                    {
                        // It cannot keep keep at all. Still no worse than no camera: rock in its sight brakes the ship.
                        sp = _flyRc.SpeedLimit;
                        if (!_flyShort)
                        {
                            _flyShort = true;
                            FlySay(sight > 0 ? "lec: kamera siega tylko " + Whole(sight) + " m, zahamuje dopiero tam" : "lec: kamera nie skanuje (brak, nie patrzy na cel, laduje sie albo jest zajeta), lot bez niej");
                        }
                    }
                    else if (acc > 0)
                    {
                        // Slower, so that braking (1.2 times) and 4 s of flight fit in what it sees past keep:
                        // 1.2 v^2 / (2 acc) + 4 v <= sight - keep.
                        double k = 0.6 / acc;
                        sp = (float)Math.Min(FlySpeed, (Math.Sqrt(16 + 4 * k * (sight - keep)) - 4) / (2 * k));
                    }
                    else sp = _flyRc.SpeedLimit;
                }
                // Down at once; up again (the far camera is back) by more than 1 m/s only. The limit in the block is the script's own.
                if (sp < _flyRc.SpeedLimit || fresh && sp > _flyRc.SpeedLimit + 1)
                {
                    _flyRc.SpeedLimit = sp;
                    if (_flyRc.SpeedLimit > sp + 0.01f) { FlyBrake("lec: kamera siega " + Whole(sight) + " m, za malo nawet przy najmniejszej predkosci (" + _flyName + ")"); return; }
                }
            }
            if (!got || hit.IsEmpty() || !hit.HitPosition.HasValue) return;
            bool grid = hit.Type == MyDetectedEntityType.LargeGrid || hit.Type == MyDetectedEntityType.SmallGrid;
            if (grid ? !toBase : hit.Type != MyDetectedEntityType.Asteroid && hit.Type != MyDetectedEntityType.Planet) return;
            string what = grid ? "statek albo baza" : "asteroida";
            double rock = Vector3D.Distance(from, hit.HitPosition.Value), room = rock - keep;
            if (room <= 0) { FlyBrake("lec: " + what + " " + Whole(rock) + " m przed dziobem, hamuje (" + _flyName + ")"); return; }
            // The stop point of now is as far from the rock or farther (2 m: whole meters of the point): nothing to change.
            if (room >= Vector3D.Distance(from, _flyAt) - 2) return;
            _flyAt = Vector3D.Round(from + dir * room);
            _flyRc.ClearWaypoints();
            _flyRc.AddWaypoint(_flyAt, "HSM " + _flyName);
            _flyRc.SetAutoPilotEnabled(true);
            Save();
            FlySay("lec: kamera widzi: " + what + ", stop " + Whole(keep) + " m przed");
        }

        // After a reload: the flight goes on by itself. It is taken back under watch when the block still flies to the same place.
        void FlyResume(long id)
        {
            var rc = GridTerminalSystem.GetBlockWithId(id) as IMyRemoteControl;
            if (rc == null || !rc.IsSameConstructAs(Me) || !rc.IsAutoPilotEnabled) return;
            var w = rc.CurrentWaypoint;
            if (w.IsEmpty() || Vector3D.Distance(w.Coords, _flyAt) > 2) return;
            _flyRc = rc; _fly = true; _flyGraceT = _time + FlyGraceS; _flyRay1T = -1; _flyAcc = 0;
        }

        // Every run: a port, its lane or a drone at the hull end the flight at once.
        void FlyTick()
        {
            if (!_fly) return;
            if (_flyRc == null || _flyRc.Closed || !_flyRc.IsFunctional) { _fly = false; _flyRc = null; CamsOff(); Save(); _status = "lec: Remote Control przestal dzialac"; return; }
            if (_docked || _port) { FlyEnd(); _status = "lec: przerwane, statek podlaczony"; }
            else if (_dkIn || _dkInside) { FlyEnd(); _status = "lec: przerwane, korytarz portu"; }
            else if (!_flyRc.IsAutoPilotEnabled)
            {
                double d = Vector3D.Distance(_flyRc.GetPosition(), _flyAt);
                bool there = d < 10 && _flyRc.GetShipSpeed() < 2;   // less than the shortest flight, so switching it off at the start is not an arrival
                _fly = false; _flyRc = null; CamsOff(); Save();
                _status = there ? "lec: u celu (" + _flyName + ")" : "lec: autopilot wylaczony " + Whole(d) + " m od punktu postoju";
            }
            // Moving with no thrust against the velocity: nothing would stop the ship. Above 5 m/s only:
            // a slow drift to a side the ship has no thrusters for is not that.
            else if (_stopM < 0 && _speed > 5) FlyBrake("lec: brak ciagu hamujacego, autopilot wylaczony (" + _flyName + ")");
            else FlyLook();
        }

        static bool Ignored(IMyTerminalBlock b) { return b.CustomName.Contains("Ignore"); }

        void Drills(bool on)
        {
            for (int i = 0; i < _drills.Count; i++) if (!_drills[i].Closed && _drills[i].Enabled != on) _drills[i].Enabled = on;
        }

        // =====================================================================
        // Blocks
        // =====================================================================

        void Refresh()
        {
            _tmp.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            if (_fxAt >= 0 || _fxAtMade >= 0) { _fxAt = 0; _fxAtMade = -1; _fxNew.Clear(); }   // the repair module was going through the old blocks: from the start
            _thr.Clear(); _gyros.Clear(); _seats.Clear(); _drills.Clear(); _boxes.Clear(); _myCons.Clear(); _cons.Clear(); _bats.Clear(); _tanks.Clear(); _gens.Clear(); _engs.Clear(); _guns.Clear(); _inv.Clear();
            _seat = _pit = null; _rc = null; int pitRank = 0; _cams.Clear(); _drillsAll.Clear(); _ants.Clear(); _gyrosAll.Clear();
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (b is IMyShipConnector) _cons.Add((IMyShipConnector)b);
                else if (b is IMyShipDrill) _drillsAll.Add((IMyShipDrill)b);
                else if (b is IMyRadioAntenna) _ants.Add((IMyRadioAntenna)b);
                else if (b is IMyGyro) _gyrosAll.Add((IMyGyro)b);
                var ctl = b as IMyShipController;
                if (ctl != null && ctl.CanControlShip && ctl.IsFunctional && ctl.CubeGrid == Me.CubeGrid && (_pit == null || ctl.IsMainCockpit)) _pit = ctl;
                if (Ignored(b)) continue;
                if (b is IMyCameraBlock) _cams.Add((IMyCameraBlock)b);
                var pit = b as IMyShipController;
                if (pit != null && pit.CanControlShip)
                {
                    _seats.Add(pit);
                    // One that works, on the grid of this block, the main one first.
                    // A Remote Control has no screens: a real seat goes before it.
                    int rank = (pit is IMyRemoteControl ? 0 : 8) + (pit.IsFunctional ? 4 : 0) + (pit.CubeGrid == Me.CubeGrid ? 2 : 0) + (pit.IsMainCockpit ? 1 : 0);
                    var rc = pit as IMyRemoteControl;
                    if (rc != null && rc.IsFunctional && rc.CubeGrid == Me.CubeGrid && _rc == null) _rc = rc;
                    if (_seat == null || rank > pitRank) { _seat = pit; pitRank = rank; }
                }
                if (b is IMyThrust) _thr.Add((IMyThrust)b);
                else if (b is IMyGyro) _gyros.Add((IMyGyro)b);
                else if (b is IMyShipDrill) _drills.Add((IMyShipDrill)b);
                else if (b is IMyCargoContainer) _boxes.Add((IMyCargoContainer)b);
                else if (b is IMyShipConnector) _myCons.Add((IMyShipConnector)b);
                else if (b is IMyBatteryBlock) _bats.Add((IMyBatteryBlock)b);
                else if (b is IMyGasTank) { if (b.BlockDefinition.SubtypeId.Contains("Hydrogen")) _tanks.Add((IMyGasTank)b); }
                else if (b is IMyGasGenerator) { if (!b.BlockDefinition.SubtypeId.Contains("Irrigation")) _gens.Add((IMyGasGenerator)b); }
                else if (b is IMyUserControllableGun) _guns.Add((IMyUserControllableGun)b);
                else if (b is IMyPowerProducer && b.BlockDefinition.TypeIdString.Contains("HydrogenEngine")) _engs.Add((IMyPowerProducer)b);
                if (b.HasInventory && !(b is IMyUserControllableGun) && !(b is IMyPowerProducer) && !(b is IMyGasTank)) _inv.Add(b);
            }
            _missing = "";
            if (_seat == null) _missing += "BRAK FOTELA\n";
            if (_myCons.Count == 0) _missing += "BRAK KONEKTORA\n";
            if (_tanks.Count == 0) _missing += "BRAK ZBIORNIKA H2\n";
            // Another set of inventories: its ore is not ore that was dug. The count starts again.
            bool same = _inv.Count == _invIds.Count;
            for (int i = 0; i < _inv.Count && same; i++) same = _invIds.Contains(_inv[i].EntityId);
            if (!same)
            {
                _invIds.Clear();
                for (int i = 0; i < _inv.Count; i++) _invIds.Add(_inv[i].EntityId);
                CountCargo(); OreBase();
            }
            _dkMeasure = true;   // the size of the ship goes to the base
            if (_docked && DockQuiet && !Manned()) Drive(false);   // a block built in the port
            Screens();
        }

        // Thrusters and gyroscopes, all at once: off in the port, on again when the ship is free.
        // _quiet is kept in Storage: what the script switched off it also switches on, whatever DockQuiet says by then.
        void Drive(bool on)
        {
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed && !Ignored(_thr[i]) && _thr[i].Enabled != on) _thr[i].Enabled = on;
            for (int i = 0; i < _gyros.Count; i++) if (!_gyros[i].Closed && !Ignored(_gyros[i]) && _gyros[i].Enabled != on) _gyros[i].Enabled = on;
            _quiet = !on;
        }

        // Somebody at the controls: a seat, a cockpit or a remote control in use.
        bool Manned()
        {
            for (int i = 0; i < _seats.Count; i++) if (!_seats[i].Closed && _seats[i].IsUnderControl) return true;
            return false;
        }

        bool Connected()
        {
            for (int i = 0; i < _myCons.Count; i++)
                if (!_myCons[i].Closed && _myCons[i].IsFunctional && _myCons[i].Status == MyShipConnectorStatus.Connected) return true;
            return false;
        }

        void Screens()
        {
            for (int i = 0; i < 6; i++) _scr[i] = null;
            var p = _seat as IMyTextSurfaceProvider;
            if (!CockpitHud || p == null) return;
            for (int i = 0; i < 6; i++)
            {
                if (ScreenNo[i] < 0 || ScreenNo[i] >= p.SurfaceCount) continue;
                var s = p.GetSurface(ScreenNo[i]);
                s.ContentType = ContentType.SCRIPT; s.Script = ""; s.ScriptBackgroundColor = Color.Black;
                _scr[i] = s;
            }
        }

        // What the blocks really took is read back: the game cuts a value that is out of range.
        void Setup()
        {
            bool port = DockQuiet && Connected() && !Manned();   // in the port, with nobody aboard, the thrusters and gyroscopes stay off
            if (port) _quiet = true;
            _sb.Clear();
            _sb.Append("Setup:\n");
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (Ignored(b)) continue;
                var ant = b as IMyRadioAntenna;
                if (ant != null)
                {
                    ant.Enabled = true; ant.Radius = AntennaRange; ant.EnableBroadcasting = AntennaBroadcast;
                    if (ShipName.Length > 0) ant.HudText = ShipName;
                    _sb.Append("antena ").Append(ant.Radius.ToString("0")).Append(ant.EnableBroadcasting ? " m\n" : " m, cicha\n");
                }
                var bea = b as IMyBeacon;
                if (bea != null)
                {
                    bea.Radius = BeaconRange; bea.Enabled = BeaconOn;
                    if (ShipName.Length > 0) bea.HudText = ShipName;
                    _sb.Append("beacon ").Append(bea.Enabled ? bea.Radius.ToString("0") + " m\n" : "wylaczony\n");
                }
                var ore = b as IMyOreDetector;
                if (ore != null)
                {
                    ore.Enabled = true; ore.BroadcastUsingAntennas = OreShare;
                    // No setter for the range in the PB API: it goes through the terminal slider.
                    if (ore.GetProperty("Range") != null) { ore.SetValueFloat("Range", OreRange); _sb.Append("detektor ").Append(ore.GetValueFloat("Range").ToString("0")).Append(" m\n"); }
                    else _sb.Append("detektor: brak suwaka zasiegu, ").Append(ore.Range.ToString("0")).Append(" m\n");
                }
                var tur = b as IMyLargeTurretBase;
                if (tur != null)
                {
                    tur.Enabled = true; tur.Range = TurretRange;
                    tur.TargetEnemies = true; tur.TargetCharacters = TurretCharacters; tur.TargetNeutrals = TurretNeutrals; tur.TargetMeteors = TurretMeteors;
                    tur.TargetMissiles = tur.TargetSmallGrids = tur.TargetLargeGrids = tur.TargetStations = true;
                    tur.EnableIdleRotation = TurretIdleTurn;
                    _sb.Append("wiezyczka ").Append(tur.Range.ToString("0")).Append(" m\n");
                }
                var bat = b as IMyBatteryBlock;
                if (bat != null) { bat.Enabled = true; if (!_docked) bat.ChargeMode = ChargeMode.Auto; }
                var tank = b as IMyGasTank;
                if (tank != null) { tank.Enabled = true; if (!_docked) tank.Stockpile = false; }
                var gen = b as IMyGasGenerator;
                if (gen != null) { gen.UseConveyorSystem = true; gen.AutoRefill = true; }
                var con = b as IMyShipConnector;
                if (con != null) { if (!_dkOff || con.EntityId != _dkCon) con.Enabled = true; con.ThrowOut = false; con.CollectAll = false; }   // not the one kept off on the way out of a port
                var dr = b as IMyShipDrill;
                if (dr != null) dr.UseConveyorSystem = true;
                var th = b as IMyThrust;
                if (th != null) { th.Enabled = !port; th.ThrustOverride = 0; }
                var gy = b as IMyGyro;
                if (gy != null) { gy.Enabled = !port; gy.GyroOverride = false; gy.GyroPower = 1; }
            }
            _throw = false; _dkMeasure = true;   // the radio of the port puts the antenna back
            _sb.Append("wiertla ").Append(_drills.Count).Append(", zbiorniki ").Append(_tanks.Count).Append(", generatory ").Append(_gens.Count)
                .Append(", silniki H2 ").Append(_engs.Count).Append(", baterie ").Append(_bats.Count).Append('\n');
            _setupRep = _sb.ToString();
        }

        // =====================================================================
        // Measurements, once a second
        // =====================================================================

        void Measure()
        {
            double cap = 0, gas = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (t.Closed || !t.IsFunctional) continue;
                cap += t.Capacity; gas += t.Capacity * t.FilledRatio;
            }
            _h2Cap = cap; _h2L = gas; _h2 = cap > 0 ? gas / cap : -1;

            double cur = 0, max = 0, net = 0;
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (b.Closed || !b.IsFunctional) continue;
                cur += b.CurrentStoredPower; max += b.MaxStoredPower; net += b.CurrentInput - b.CurrentOutput;
            }
            _batPct = max > 0 ? cur / max : -1; _batNet = net;

            _engMW = 0;
            for (int i = 0; i < _engs.Count; i++) if (!_engs[i].Closed) _engMW += _engs[i].CurrentOutput;
            _drillsOn = 0;
            for (int i = 0; i < _drills.Count; i++) if (!_drills[i].Closed && _drills[i].Enabled) _drillsOn++;
            _gensOn = 0;
            for (int i = 0; i < _gens.Count; i++) if (!_gens[i].Closed && _gens[i].Enabled && _gens[i].IsFunctional) _gensOn++;

            _mass = _speed = _stopM = 0;
            // In flight the Remote Control that flies tells it: the seat may be broken or on a part that came off.
            IMyShipController ctl = _fly && _flyRc != null ? _flyRc : _seat;
            if (ctl == null || ctl.Closed) return;
            _mass = ctl.CalculateShipMass().PhysicalMass;
            Vector3D vel = ctl.GetShipVelocities().LinearVelocity;
            _speed = vel.Length();
            if (_speed < 0.5 || _mass <= 0) return;
            // Thrust that can work against the present velocity: the way the ship needs to stop.
            Vector3D back = -vel / _speed; double force = 0;
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (!Ours(t) || !t.IsWorking) continue;   // not the thrusters of a part that came off
                double d = Vector3D.Dot(t.WorldMatrix.Backward, back);
                if (d > 0.1) force += t.MaxEffectiveThrust * d;
            }
            _stopM = force > 0 ? _speed * _speed / (2 * force / _mass) : -1;
        }

        static bool IsStone(MyInventoryItem it) { return it.Type.SubtypeId == "Stone" && it.Type.TypeId.EndsWith("_Ore"); }

        void CountCargo()
        {
            _kind.Clear(); _kindKg.Clear(); _oreNow.Clear(); _oreKg = _stoneKg = _ice = _iceGen = 0;
            for (int i = 0; i < _inv.Count; i++)
            {
                if (_inv[i].Closed) continue;
                bool gen = _inv[i] is IMyGasGenerator;
                for (int k = 0; k < _inv[i].InventoryCount; k++)
                {
                    _items.Clear(); _inv[i].GetInventory(k).GetItems(_items);
                    for (int j = 0; j < _items.Count; j++)
                    {
                        var it = _items[j]; double kg = (double)it.Amount;   // ore and ingots: 1 unit = 1 kg
                        string ty = it.Type.TypeId;
                        if (!ty.EndsWith("_Ore") && !ty.EndsWith("_Ingot")) continue;
                        if (ty.EndsWith("_Ore")) { double q; _oreNow.TryGetValue(it.Type.SubtypeId, out q); _oreNow[it.Type.SubtypeId] = q + kg; }
                        if (it.Type.SubtypeId == "Ice" && ty.EndsWith("_Ore")) { _ice += kg; if (gen) { _iceGen += kg; continue; } }
                        if (IsStone(it)) _stoneKg += kg;
                        _oreKg += kg;
                        string n = ty + "/" + it.Type.SubtypeId; int a = _kind.IndexOf(n);
                        if (a < 0) { _kind.Add(n); _kindKg.Add(kg); } else _kindKg[a] += kg;
                    }
                }
            }
            for (int i = 1; i < _kind.Count; i++)
                for (int j = i; j > 0 && _kindKg[j] > _kindKg[j - 1]; j--)
                {
                    double q = _kindKg[j]; _kindKg[j] = _kindKg[j - 1]; _kindKg[j - 1] = q;
                    string z = _kind[j]; _kind[j] = _kind[j - 1]; _kind[j - 1] = z;
                }
            double cur = 0, max = 0;
            for (int i = 0; i < _boxes.Count; i++)
                if (!_boxes[i].Closed) { var v = _boxes[i].GetInventory(0); cur += (double)v.CurrentVolume; max += (double)v.MaxVolume; }
            for (int i = 0; i < _drills.Count; i++)
                if (!_drills[i].Closed) { var v = _drills[i].GetInventory(0); cur += (double)v.CurrentVolume; max += (double)v.MaxVolume; }
            _fill = max > 0 ? cur / max : 0;
        }

        // =====================================================================
        // Deposit bookmarks. The block API cannot read the ore detector, so the cargo tells: ore that comes in
        // while the ship is not docked was dug here. (The idea is from Minerek by Zbig281, github.com/Zbig281/SEAI.)
        // =====================================================================

        static string Whole(double v) { return Math.Round(v).ToString("0"); }
        static string Far(double m) { return m < 1000 ? m.ToString("0") + " m" : m < 100000 ? (m / 1000).ToString("0.0") + " km" : (m / 1000).ToString("0") + " km"; }
        Vector3D Here { get { return Me.CubeGrid.WorldVolume.Center; } }
        bool DepScreen { get { return DepositMarks && _deps.Count > 0 && !_docked && _drillsOn == 0 && _time - _digT > 15; } }

        void DepositTick()
        {
            if (!DepositMarks) return;
            if (_oreBase && !_docked)
                foreach (var p in _oreNow)
                {
                    double was; _orePrev.TryGetValue(p.Key, out was);
                    if (p.Value < was + 0.5) continue;
                    _digT = _time;
                    if (p.Key != "Stone") Learn(p.Key, p.Value - was);
                }
            _orePrev.Clear();
            foreach (var p in _oreNow) _orePrev[p.Key] = p.Value;
            _oreBase = true;
            Nearest();
        }

        // What is aboard now is the starting point: nothing of it counts as dug.
        void OreBase()
        {
            _orePrev.Clear();
            foreach (var p in _oreNow) _orePrev[p.Key] = p.Value;
            _oreBase = true; _gain.Clear();
        }

        void Learn(string ore, double kg)
        {
            Vector3D pos = Here; Dep best = null; double bd = DepositMergeM;
            for (int i = 0; i < _deps.Count; i++)
            {
                if (_deps[i].Ore != ore) continue;
                double d = Vector3D.Distance(_deps[i].Pos, pos);
                if (d < bd) { bd = d; best = _deps[i]; }
            }
            if (best != null) { best.Kg += kg; _depDirty = true; return; }
            // Crumbs from different places or times do not add up to a deposit.
            Pend g; _gain.TryGetValue(ore, out g);
            if (g == null || _time - g.T > 60 || Vector3D.Distance(g.Pos, pos) >= DepositMergeM) { g = new Pend { Pos = pos }; _gain[ore] = g; }
            g.Kg += kg; g.T = _time;
            if (g.Kg < DepositMinKg) return;
            _gain.Remove(ore);
            if (_deps.Count >= DepositMax) { _status = "zakladki pelne (" + DepositMax + "): usun <nr>"; return; }
            _deps.Add(new Dep { Ore = ore, Pos = g.Pos, Kg = g.Kg }); _gpsDue = true;
            _status = "zakladka #" + _deps.Count + ": " + ore;
            Save();
        }

        // Four bookmarks of the page that is shown, the nearest first. "zloza" turns the page.
        void Nearest()
        {
            Vector3D me = Here;
            _order.Clear(); _orderM.Clear();
            for (int i = 0; i < _deps.Count; i++) { _order.Add(i); _orderM.Add(Vector3D.Distance(_deps[i].Pos, me)); }
            _order.Sort((a, b) => _orderM[a].CompareTo(_orderM[b]));   // the lambda in place: the game forbids Comparison<int> as a named type
            if (_depPage >= DepPages) _depPage = 0;
            for (_nearN = 0; _nearN < 4 && _depPage * 4 + _nearN < _order.Count; _nearN++)
            {
                int pick = _order[_depPage * 4 + _nearN];
                _near[_nearN] = pick; _nearM[_nearN] = _orderM[pick];
            }
        }

        int DepPages { get { return Math.Max(1, (_deps.Count + 3) / 4); } }

        // All the bookmarks as GPS lines, in a section of their own.
        string GpsText()
        {
            var b = new StringBuilder();
            b.Append(GpsB).Append('\n');
            if (_dkLastOk) b.Append("GPS:Baza (ostatnio):").Append(Whole(_dkLast.X)).Append(':').Append(Whole(_dkLast.Y)).Append(':').Append(Whole(_dkLast.Z)).Append(":#FFF1C875:\n");
            for (int i = 0; i < _deps.Count; i++)
                b.Append("GPS:").Append(_deps[i].Ore).Append(" #").Append(i + 1).Append(' ').Append(Whole(_deps[i].Kg / 1000)).Append("t:")
                    .Append(Whole(_deps[i].Pos.X)).Append(':').Append(Whole(_deps[i].Pos.Y)).Append(':').Append(Whole(_deps[i].Pos.Z)).Append(":#FF75C9F1:\n");
            return b.Append(GpsE).ToString();
        }

        const string GpsB = "[ZLOZA GPS]", GpsE = "[/ZLOZA GPS]";

        const string GpsNone = "brak danych";   // not an error: nothing to write and no section to empty

        // The section into the Custom Data of a block; the rest of it stays. "" = done, GpsNone, else what is wrong.
        // fresh = false: a block without the section gets none (nothing to write yet).
        string GpsPut(IMyTerminalBlock t, string body, bool fresh)
        {
            // The marks count only as whole lines, one pair of them. Anything else is left for the player to mend.
            string d = t.CustomData ?? "", res;
            string[] line = d.Split('\n');
            int x = -1, y = -1, nb = 0, ne = 0;
            for (int i = 0; i < line.Length; i++)
            {
                string l = line[i].Trim();
                if (l == GpsB) { nb++; x = i; } else if (l == GpsE) { ne++; y = i; }
            }
            if (nb == 0 && ne == 0) { if (!fresh) return GpsNone; res = d + (d.Length > 0 && !d.EndsWith("\n") ? "\n" : "") + body; }
            else if (nb == 1 && ne == 1 && y > x)
            {
                var r = new StringBuilder();
                for (int i = 0; i < x; i++) r.Append(line[i]).Append('\n');
                r.Append(body);
                for (int i = y + 1; i < line.Length; i++) r.Append('\n').Append(line[i]);
                res = r.ToString();
            }
            else return "popraw sekcje [ZLOZA GPS] w Custom Data";
            // The game cuts Custom Data at 64000 characters without a word.
            if (res.Length > 64000) return "Custom Data za pelne, nic nie zapisane";
            if (res != d) t.CustomData = res;
            return "";
        }

        // A real seat: a Remote Control that stands in for a lost one is not the place for the list.
        IMyTerminalBlock GpsSeat { get { return DepositsToSeat && _seat != null && Ours(_seat) && !Ignored(_seat) && !(_seat is IMyRemoteControl) ? _seat : null; } }   // as it is now, not as Refresh saw it

        // "gps": into this block and into the seat, each on its own: a section that is broken in one keeps only that one unwritten.
        void GpsOut()
        {
            string body = GpsText(), err = GpsPut(Me, body, true);
            // A line of its own on the panel: the common one may be overwritten before it is shown.
            _gpsMsg = "gps: " + _deps.Count + " zloz" + (_dkLastOk ? " i baza" : "") + ", PB: " + (err.Length > 0 ? err : "zapisane"); _gpsMsgT = _time;
            var seat = GpsSeat;
            if (seat == null) return;
            err = GpsPut(seat, body, _deps.Count > 0 || _dkLastOk); _gpsDue = false; _gpsT = _time;
            _gpsErr = err == GpsNone ? "" : err;
            // What is wrong with the seat has its own line too, and that one goes away when it is mended.
            if (_gpsErr.Length == 0) _gpsMsg += ", fotel: " + (err == GpsNone ? GpsNone : "zapisane");
        }

        // The seat always holds the list as it is: easier to copy from there. Looked at when the script starts, when a bookmark
        // comes or goes, and every 30 s; written only when the text there differs, so a section the pilot mended or deleted comes back.
        void GpsSync()
        {
            var seat = GpsSeat;
            if (seat == null) { _gpsErr = ""; return; }
            if (!_gpsDue && _time - _gpsT < 30) return;
            _gpsDue = false; _gpsT = _time;
            string err = GpsPut(seat, GpsText(), _deps.Count > 0 || _dkLastOk);
            _gpsErr = err == GpsNone ? "" : err;
        }


        // =====================================================================
        // Generators, hydrogen engines, drills
        // =====================================================================

        void GenTick()
        {
            if (!GenControl || _gens.Count == 0) return;
            if (_h2 < 0) _genOn = false;
            else if (_h2 < GenOnPct) _genOn = true;
            else if (_h2 >= GenOffPct) _genOn = false;
            // Docked, the station fills the tanks. Own ice only when it gives nothing.
            bool want = _genOn && _ice >= 1 && (!_docked || _noGas || !DockCharge);
            for (int i = 0; i < _gens.Count; i++)
                if (!_gens[i].Closed && _gens[i].Enabled != want) _gens[i].Enabled = want;
            if (want && _ice - _iceGen >= 1) IceFeed();
        }

        // One stack of ice from the cargo into a generator that has room. The rest next second.
        void IceFeed()
        {
            for (int i = 0; i < _gens.Count; i++)
            {
                var g = _gens[i];
                if (g.Closed || !g.IsFunctional || !g.HasInventory) continue;
                var to = g.GetInventory(0); double was = (double)to.CurrentVolume;
                if (was > (double)to.MaxVolume * 0.9) continue;
                for (int k = 0; k < _inv.Count; k++)
                {
                    if (_inv[k].Closed || _inv[k] is IMyGasGenerator) continue;
                    var from = _inv[k].GetInventory(0);
                    _items.Clear(); from.GetItems(_items);
                    for (int j = _items.Count - 1; j >= 0; j--)
                    {
                        if (_items[j].Type.SubtypeId != "Ice") continue;
                        from.TransferItemTo(to, _items[j], null);
                        if ((double)to.CurrentVolume > was) return;
                    }
                }
            }
        }

        void EngineTick()
        {
            if (!EngineControl || _engs.Count == 0) return;
            if (_batPct < 0 || _docked || _h2 <= EngMinH2) _engOn = false;
            else if (_batPct < EngOnPct && _h2 > EngMinH2 + 0.02) _engOn = true;
            else if (_batPct >= EngOffPct) _engOn = false;
            for (int i = 0; i < _engs.Count; i++)
                if (!_engs[i].Closed && _engs[i].Enabled != _engOn) _engs[i].Enabled = _engOn;
        }

        bool DumpNow { get { return _dump && !_docked && _con != null && _time >= _dumpHold && (_throw ? _stoneKg >= 1 : _stoneKg >= DumpMinKg); } }

        void DrillStop()
        {
            if (_drillsOn == 0 || _fill < MaxFill) return;
            Drills(false);
            _status = "ladownia pelna - wiertla wylaczone";
        }

        // =====================================================================
        // Stone out through the connector
        // =====================================================================

        void ThrowOut(bool on)
        {
            _throw = on;
            for (int i = 0; i < _myCons.Count; i++)
                if (!_myCons[i].Closed && _myCons[i].ThrowOut != (on && _myCons[i] == _con)) _myCons[i].ThrowOut = on && _myCons[i] == _con;
        }

        void StoneTick(bool sec)
        {
            if (!DumpNow)
            {
                if (_throw) { ThrowOut(false); if (_dump && !_docked && _time >= _dumpHold) _status = "kamien wyrzucony"; }
                _dumpKg = 1e18;
                return;
            }
            if (!_con.IsFunctional) { ThrowOut(false); _dumpHold = _time + 60; _status = "konektor uszkodzony - kamien zostaje"; return; }
            if (_con.CollectAll) { ThrowOut(false); _con.CollectAll = false; return; }   // it could pull ore in while open
            var ci = _con.GetInventory(0); bool pure = true, stuck = false;
            _items.Clear(); ci.GetItems(_items);
            // Anything but stone goes back first: an open connector throws all it holds.
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (IsStone(_items[i])) continue;
                pure = false;
                double was = (double)ci.CurrentVolume;
                for (int k = 0; k < _boxes.Count && (double)ci.CurrentVolume >= was; k++) if (!_boxes[k].Closed) ci.TransferItemTo(_boxes[k].GetInventory(0), _items[i], null);
                for (int k = 0; k < _drills.Count && (double)ci.CurrentVolume >= was; k++) if (!_drills[k].Closed) ci.TransferItemTo(_drills[k].GetInventory(0), _items[i], null);
                if ((double)ci.CurrentVolume >= was) stuck = true;
            }
            if (pure != _throw) ThrowOut(pure);
            if ((pure || stuck) && (double)ci.CurrentVolume < (double)ci.MaxVolume * (pure ? 0.8 : 0.99))
            {
                bool moved = false;
                for (int i = 0; i < _inv.Count && !moved; i++)
                {
                    if (_inv[i].Closed || _inv[i] is IMyShipConnector) continue;
                    var inv = _inv[i].GetInventory(0);
                    _items.Clear(); inv.GetItems(_items);
                    for (int j = 0; j < _items.Count && !moved; j++) if (IsStone(_items[j])) moved = inv.TransferItemTo(ci, _items[j], null);
                }
            }
            if (!sec) return;
            _status = "wyrzucam kamien";
            if (_stoneKg < _dumpKg - 1) { _dumpKg = _stoneKg; _dumpT = _time; }
            else if (_time - _dumpT > 20) { ThrowOut(false); _dumpHold = _time + 60; _status = "kamien nie wylatuje - przerwa 60 s"; }
        }

        // =====================================================================
        // Docked: unload, refuel, recharge, rearm
        // =====================================================================

        void Dock()
        {
            bool docked = false; _con = null; _port = false;
            for (int i = 0; i < _cons.Count && !_port; i++) _port = !_cons[i].Closed && _cons[i].Status == MyShipConnectorStatus.Connected;
            for (int i = 0; i < _myCons.Count; i++)
            {
                var c = _myCons[i];
                if (c.Closed || !c.IsFunctional) continue;
                if (_con == null) _con = c;
                if (c.Status == MyShipConnectorStatus.Connected) { _con = c; docked = true; break; }
            }
            if (docked && !_docked) { _docked = true; DockBegin(); }
            else if (!docked && (_docked || _wasDocked || _quiet)) { _docked = false; DockEnd(); }   // _quiet: setup in the port, let go before this ran
            _wasDocked = false;
            // The pilot takes a seat in the port: the drive is theirs. They leave: it goes quiet again.
            if (_docked && DockQuiet && Manned() == _quiet) { Drive(_quiet); Save(); }
        }

        int DkBits { get { return (_dkWant ? 1 : 0) + (_dkLeave ? 2 : 0) + (_dkIn ? 4 : 0) + (_dkOff ? 8 : 0); } }

        // The radio of the port. The pilot flies; this says what the ship wants and where it is.
        void DockAskTick()
        {
            // What the base said is read first, in Mail: leave that was taken back must not be acted on.
            bool hold = _time < _dkHold && !_docked;
            int was = DkBits; long wasPort = _dkPort, wasCon = _dkCon;
            // Let go of the port, as things stood before a command of this run: the ship is in its lane,
            // and that port stays the one of the manoeuvre.
            bool letGo = !_docked && _dkWasDocked && _dkWant && _dkLeave;
            // Another connector or another port than the one kept, with no run in between that saw the ship free: docked anew as well.
            long portNow = _docked && _con != null && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0;
            if (_docked && (!_dkWasDocked || _dkCon != 0 && _con != null && _con.EntityId != _dkCon || portNow != 0 && _dkPort != 0 && portNow != _dkPort && _dkLeave))
            {
                // Docked anew: what was left of a way out of a port is over, and the connector kept off for it comes back.
                if (_dkOff) for (int i = 0; i < _myCons.Count; i++) if (!_myCons[i].Closed && _myCons[i].EntityId == _dkCon) _myCons[i].Enabled = true;
                if (_dkLeave) _dkWant = _dkLeave = false;
                _dkOff = _dkIn = false;
            }
            // The connector the base has to know: the one that docks, and in the lane the one that entered it.
            // The ship is measured from it, and the antenna set.
            bool held = (_dkIn || _dkOff || letGo) && _dkCon != 0 && !_docked;
            IMyShipConnector pick = _con;
            if (held) { pick = null; for (int i = 0; i < _myCons.Count; i++) if (!_myCons[i].Closed && _myCons[i].EntityId == _dkCon) pick = _myCons[i]; }
            // A request on its way in: the connector it began with, as long as that one works.
            else if (_dkWant && _dkCon != 0 && !_docked) for (int i = 0; i < _myCons.Count; i++) if (!_myCons[i].Closed && _myCons[i].IsFunctional && _myCons[i].EntityId == _dkCon) pick = _myCons[i];
            if (pick != null && pick != _dpCon && (held || _docked || _dpCon == null || _dpCon.Closed || !_dpCon.IsFunctional))
            {
                // Another connector on the way in (after a reload: another than the one the request began with): the base knows
                // a ship by its connector, so what it said was for the old one. The request ends, a command of this run with it.
                long old = _dpCon != null ? _dpCon.EntityId : _dkWant ? _dkCon : 0;
                if (old != 0 && old != pick.EntityId) { _dpHeardT = -1e9; _dkHold = _time + 65; }   // the minute counts in a port too: the ship may let go soon
                if (old != 0 && old != pick.EntityId && !_docked)
                {
                    hold = true;
                    if (_dkWant && !_dkLeave) { _dkWant = false; _dkKey = false; _status = "dok: inny konektor, popros za minute"; }
                }
                DockRadioStart(pick); _dkMeasure = false;
            }
            else if (_dkMeasure && _dpCon != null && !_dpCon.Closed) { DockRadioStart(_dpCon); _dkMeasure = false; }
            bool con = _dpCon != null && !_dpCon.Closed && (!held || _dpCon.EntityId == _dkCon);
            long other = _docked && con && _dpCon.OtherConnector != null ? _dpCon.OtherConnector.EntityId : 0;
            if (_docked && con) _dkCon = _dpCon.EntityId;   // the one a way out starts from
            if (letGo) _dkIn = true;
            bool fresh = DockHasPort, mine = other == _dkPort || _dkPort == 0;
            if (_docked)
            {
                _dkIn = false;
                if (other != 0 && other != _dkPort) { _dkPort = other; _dkHas = false; }
            }
            else if (!_dkIn && fresh && _dpPort != _dkPort) { _dkPort = _dpPort; _dkHas = false; }
            // Only an answer about this very port counts: in the port the one the ship stands in, in the lane the one it entered.
            _dkLive = fresh && _dkPort != 0 && _dpPort == _dkPort;
            if (_dkLive)
            {
                _dkP = DockPortNow(); _dkHas = true;
                // Where the port was when the base said so, not where it is thought to be since. Written down with the next save
                // once it has moved 20 m, and at once the first time.
                _dkLast = _dpMsg.Item1.Translation;
                if (!_dkLastOk) wasPort = -1;
                if (!_dkLastOk || Vector3D.DistanceSquared(_dkLast, _dkMark) > 400) _depDirty = true;   // _dkMark: what the save holds
                _dkLastOk = true;
                // The lane ends 15 m outside the sphere round the base, and is 30 m at least.
                Vector3D c = _dkP.Translation - DockBall;
                double b = Vector3D.Dot(c, _dkP.Forward), q = b * b - c.LengthSquared() + DockBallR * DockBallR;
                _dkLen = Math.Max(30, (q > 0 ? Math.Sqrt(q) - b : 0) + 15);
            }
            _dkGo = _dkLive && DockGo && con && _dpCon.IsFunctional && (!_docked || _dpMsg.Item6.Item4 == _dpCon.EntityId);   // a broken connector does not ask any more: no leave. In a port: only an answer that names this connector as the one standing there
            bool inside = false;
            _dkSeen = _dkHas && con;   // where the connector is against the port is known
            if (_dkSeen)
            {
                Vector3D d = _dpCon.GetPosition() - _dkP.Translation;
                _dkAlong = Vector3D.Dot(d, _dkP.Forward); _dkSide = (d - _dkP.Forward * _dkAlong).Length();
                inside = _dkAlong > -3 && _dkAlong < _dkLen && _dkSide < 10;
            }
            // A new entry counts only with fresh news of the port: a base that flew away leaves no lane behind.
            _dkInside = inside && (_dkLive || _dkInside);
            // Enters with leave: as things stood before a command of this run.
            if (!_docked && _dkWant && !_dkLeave && _dkGo && inside) _dkIn = true;
            if (_dkKey && hold && !_dkWant && !_dkIn) { _dkKey = false; _status = "dok: zmiana konektora, popros za " + (_dkHold - _time).ToString("0") + " s"; }
            if (_dkKey)
            {
                _dkKey = false;
                // In the lane, and where it ends cannot be measured (no word about its port since a reload, the connector is gone):
                // the pilot says he is out.
                if (_dkIn && !_docked && !letGo && !_dkSeen) { _dkIn = _dkWant = _dkLeave = false; _status = "dok: port zwolniony"; }
                else
                {
                    _dkWant = !_dkWant; _dkLeave = _dkWant && _docked;
                    _status = !_dkWant ? "dok: odwolane" : _dkLeave ? "dok: prosze o zgode na odlot" : "dok: prosze o port";
                }
            }
            // Standing in a port: nothing to ask for. Asking on would hold up the others.
            if (_docked && _dkWant && !_dkLeave) { _dkWant = false; _status = mine ? "dok: w porcie" : "dok: w innym porcie niz przydzielony"; }
            if (!_docked)
            {
                // Free only when the connector is seen out of the lane. Silence alone does not free it: the base may still hear the ship.
                if (_dkIn && !letGo && _dkSeen && !inside) _dkIn = false;
                if (_dkWant && _dkLeave && !_dkIn) { _dkWant = _dkLeave = false; _status = "dok: port wolny"; }
            }
            if ((_dkIn || _dkWant) && con && !held) _dkCon = _dpCon.EntityId;   // from the start of a request: a reload must find the same one
            // Leaving: the connector of the game pulls back after 4 s, so it is off for the first 6 m.
            // Calling the leave off does not switch it on again: the ship is still at the port.
            bool off = letGo || _dkOff && _dkIn && !_docked && (!_dkSeen || _dkAlong < 6);
            if (off != _dkOff) { if (con) _dpCon.Enabled = !off; _dkOff = off; }
            if (!_dkIn && !_dkOff && !_docked && !_dkWant) _dkCon = 0;
            _dkWasDocked = _docked;
            // In the lane the base hears of the port the ship is at, also when it has given another one meanwhile.
            long given = _dpPort;
            if (_dkIn && _dkPort != 0) _dpPort = _dkPort;
            DockRadioTick(_dkWant, _dkIn, false);
            _dpPort = given;
            if (DkBits != was || _dkPort != wasPort || _dkCon != wasCon) Save();
        }

        bool DockBusy { get { return _dkWant || _dkIn; } }
        // In the lane without leave (it was taken back, the radio is gone, the base gave another port, the pilot called it off).
        bool DockBack { get { return _dkIn && !_docked && !(_dkWant && (_dkLeave || _dkGo)); } }

        // One line of what the port says.
        string DockAskText
        {
            get
            {
                if (_docked) return DockAge > 3 ? "odlot: nie slysze bazy" : !_dkLive ? "odlot: czekam na odpowiedz o tym porcie" : _dkGo ? "ODLOT: ZGODA, odepnij" : "odlot: czekam na zgode";
                if (_dkIn && !_dkSeen) return "brak pomiaru portu: za korytarzem dok zwalnia port";
                if (DockBack) return "COFNIJ PO OSI";
                if (_dkLeave) return "odlot: po osi do wylotu";
                if (_dpCon == null || _dpCon.Closed || !_dpCon.IsFunctional) return "Dok: brak sprawnego konektora";
                if (DockAge <= 3) { string t = DockRadioText(); return _dkGo ? t : t.Replace(", ZGODA", ", czekam na zgode"); }   // leave only as this script counts it
                return _dkLastOk && _dpCon != null && !_dpCon.Closed ? "nie slysze bazy, ostatnio " + Far(Vector3D.Distance(_dpCon.GetPosition(), _dkLast)) : "Dok: nie slysze bazy";
            }
        }

        void DockBegin()
        {
            var o = _con.OtherConnector;
            _dst.Clear();
            if (o != null) GridTerminalSystem.GetBlocksOfType(_dst, b => b.IsSameConstructAs(o) && !Ignored(b));
            Drills(false); ThrowOut(false);
            if (DockQuiet) { if (!Manned()) Drive(false); } else if (_quiet) Drive(true);   // the switch was turned off in the port
            Measure(); CountCargo();
            _empty = _noGas = _noPow = false; _gunNo = 0; _chg = null;
            // A reload may have left one on Recharge: with a second one chosen now, nothing would power the ship.
            for (int i = 0; i < _bats.Count; i++) if (!_bats[i].Closed && _bats[i].ChargeMode != ChargeMode.Auto) _bats[i].ChargeMode = ChargeMode.Auto;
            _gasT = _powT = _time; _gasLast = _h2; _refused.Clear(); _again = false;
            // A reload in the port: refuelling that was going on is taken over.
            _stock = false;
            for (int i = 0; i < _tanks.Count; i++) if (!_tanks[i].Closed && _tanks[i].Stockpile) _stock = true;
            if (_stock) Stock(DockCharge && _h2 >= 0 && _h2 < 0.99);   // all the tanks the same way
            _gain.Clear();
            _dock = ""; _status = "podlaczony";
            Save();
        }

        // Also after a reload that found the ship undocked with the tanks still on Stockpile.
        void DockEnd()
        {
            Stock(false);
            if (_quiet) Drive(true);
            for (int i = 0; i < _bats.Count; i++) if (!_bats[i].Closed && _bats[i].ChargeMode != ChargeMode.Auto) _bats[i].ChargeMode = ChargeMode.Auto;
            _chg = null; _dock = ""; _status = "odlaczony";
            CountCargo(); OreBase();   // what the port gave in the last second is not ore that was dug
            Save();
        }

        readonly List<MyInventoryItem> _iceItems = new List<MyInventoryItem>();

        // Ice the port may take, counted this very moment: what is above the reserve. Ice in the generators counts
        // towards the reserve. The game lets the generators eat in batches (100 ticks at once), so one batch is held back.
        double IceSpare()
        {
            double all = 0, gen = 0;
            for (int i = 0; i < _inv.Count; i++)
            {
                if (_inv[i].Closed) continue;
                for (int k = 0; k < _inv[i].InventoryCount; k++)
                {
                    _iceItems.Clear(); _inv[i].GetInventory(k).GetItems(_iceItems);
                    for (int j = 0; j < _iceItems.Count; j++)
                    {
                        if (_iceItems[j].Type.SubtypeId != "Ice" || !_iceItems[j].Type.TypeId.EndsWith("_Ore")) continue;
                        double kg = (double)_iceItems[j].Amount;
                        all += kg; if (_inv[i] is IMyGasGenerator) gen += kg;
                    }
                }
            }
            return Math.Max(0, all - Math.Max(IceKeepKg + _gens.Count * 45, gen));
        }

        void Stock(bool on)
        {
            _stock = on;
            for (int i = 0; i < _tanks.Count; i++) if (!_tanks[i].Closed && _tanks[i].Stockpile != on) _tanks[i].Stockpile = on;
        }

        void DockTick(bool sec)
        {
            if (_auto && !_empty)
            {
                int r = MoveOne();
                if (r == 1) { _empty = true; _dock = "rozladowany"; }
                else if (r == 3) { _empty = true; _dock = "port nie przyjal: " + _left + " stosow"; }
            }
            if (!sec) return;
            if (DockRearm && _gunNo < _guns.Count)
            {
                var g = _guns[_gunNo];
                if (g.Closed || !g.HasInventory || !Feed(g.GetInventory(0))) _gunNo++;
            }
            if (!DockCharge) return;
            if (_h2 >= 0)
            {
                if (_stock)
                {
                    if (_h2 > _gasLast + 0.0005) { _gasLast = _h2; _gasT = _time; }
                    if (_h2 >= 0.99) Stock(false);
                    else if (_time - _gasT > 15) { Stock(false); _noGas = _h2 < 0.98; }
                }
                else if (!_noGas && _h2 < 0.98) { Stock(true); _gasLast = _h2; _gasT = _time; }
            }
            Charge();
        }

        // Another battery that can carry the ship: working, on Auto, not empty.
        bool Spare(IMyBatteryBlock not)
        {
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (b != not && !b.Closed && b.IsWorking && b.ChargeMode == ChargeMode.Auto && b.CurrentStoredPower > b.MaxStoredPower * 0.05) return true;
            }
            return false;
        }

        // One battery on Recharge, the weakest first; the others stay on Auto and keep the ship and this block alive.
        void Charge()
        {
            // Taken off Recharge by hand: let go of it, the choice is made again.
            if (_chg != null && !_chg.Closed && _chg.ChargeMode != ChargeMode.Recharge) { _chg = null; return; }
            if (_chg != null && (_noPow || _chg.Closed || !_chg.IsFunctional || !_chg.Enabled || _chg.CurrentStoredPower >= _chg.MaxStoredPower * 0.99 || !Spare(_chg)))
            {
                if (!_chg.Closed) _chg.ChargeMode = ChargeMode.Auto;
                _chg = null;
            }
            if (_noPow) return;
            if (_chg == null)
            {
                IMyBatteryBlock pick = null; double low = 0.98; bool other = false;
                for (int i = 0; i < _bats.Count; i++)
                {
                    var b = _bats[i];
                    if (b.Closed) continue;
                    // Never two on Recharge: one set by hand goes back to Auto first, the choice is made next second.
                    if (b.ChargeMode != ChargeMode.Auto) { b.ChargeMode = ChargeMode.Auto; other = true; }
                    // An empty battery is not "working" for the game, and it needs the charge most.
                    if (!b.IsFunctional || !b.Enabled || b.MaxStoredPower <= 0) continue;
                    double f = b.CurrentStoredPower / b.MaxStoredPower;
                    if (f < low) { low = f; pick = b; }
                }
                if (other || pick == null || !Spare(pick)) return;
                _chg = pick; _chg.ChargeMode = ChargeMode.Recharge; _powT = _time;
                return;
            }
            // The other batteries pay for it: the port gives no power, charging would only move it around.
            double others = 0;
            for (int i = 0; i < _bats.Count; i++) if (_bats[i] != _chg && !_bats[i].Closed) others += _bats[i].CurrentOutput - _bats[i].CurrentInput;
            if (_chg.CurrentInput < 0.05 || others < _chg.CurrentInput * 0.5) _powT = _time;
            else if (_time - _powT > 5) { _chg.ChargeMode = ChargeMode.Auto; _chg = null; _noPow = true; }
        }

        // Ammunition from the other ship into one gun. False = this gun takes no more.
        bool Feed(IMyInventory to)
        {
            double was = (double)to.CurrentVolume;
            for (int i = 0; i < _dst.Count; i++)
            {
                if (_dst[i].Closed) continue;
                var inv = _dst[i].GetInventory(0);
                _items.Clear(); inv.GetItems(_items);
                for (int j = 0; j < _items.Count; j++)
                {
                    // CanItemsBeAdded also tells whether this gun takes this ammunition.
                    if (!_items[j].Type.TypeId.EndsWith("_AmmoMagazine") || !to.CanItemsBeAdded(1, _items[j].Type)) continue;
                    inv.TransferItemTo(to, _items[j], null);
                    if ((double)to.CurrentVolume > was + 1e-6) return true;   // not moved: that container may be off the conveyors
                }
            }
            return false;
        }

        // Stacks the port refused, by block, inventory and item: the order of the cargo changes, these do not.
        readonly HashSet<string> _refused = new HashSet<string>();
        bool _again;   // the refused ones got their second try
        int _left;     // refused stacks still aboard

        // One stack of ore or ingots per run. 0 = moved, 1 = nothing left, 2 = that stack was refused, the next one
        // next run, 3 = only refused stacks are left.
        int MoveOne()
        {
            double spare = -1;   // ice above the reserve, counted when the first ice comes up
            _left = 0;
            for (int i = 0; i < _inv.Count; i++)
            {
                if (_inv[i].Closed || _inv[i] is IMyGasGenerator) continue;
                for (int k = 0; k < _inv[i].InventoryCount; k++)
                {
                    var inv = _inv[i].GetInventory(k);
                    _items.Clear(); inv.GetItems(_items);
                    for (int j = 0; j < _items.Count; j++)
                    {
                        var it = _items[j];
                        string ty = it.Type.TypeId;
                        if (!ty.EndsWith("_Ore") && !ty.EndsWith("_Ingot")) continue;
                        if (!UnloadStone && IsStone(it)) continue;
                        bool ice = it.Type.SubtypeId == "Ice" && ty.EndsWith("_Ore");
                        if (ice)
                        {
                            if (spare < 0) spare = IceSpare();
                            if (spare < 1) continue;
                        }
                        string key = _inv[i].EntityId + ":" + k + ":" + it.ItemId;
                        if (_refused.Contains(key)) { _left++; continue; }
                        for (int b = 0; b < _dst.Count; b++)
                        {
                            if (_dst[b].Closed) continue;
                            var to = _dst[b].GetInventory(0);
                            if ((double)to.CurrentVolume > (double)to.MaxVolume * 0.995) continue;
                            double was = (double)inv.CurrentVolume;
                            inv.TransferItemTo(to, it, ice ? (MyFixedPoint)Math.Min((double)it.Amount, spare) : (MyFixedPoint?)null);
                            if ((double)inv.CurrentVolume < was - 1e-6) return 0;
                        }
                        _refused.Add(key);
                        return 2;
                    }
                }
            }
            if (_left == 0) return 1;
            // Room may have come free meanwhile: one more round for the refused ones.
            if (!_again) { _again = true; _refused.Clear(); return 2; }
            return 3;
        }

        // =====================================================================
        // Screens
        // =====================================================================

        string Title
        {
            get
            {
                if (_docked) return _auto && !_empty ? "ROZLADOWUJE" : "PODLACZONY";
                return _throw ? "WYRZUCA KAMIEN" : _drillsOn > 0 ? "KOPIE" : _fly ? "AUTOPILOT" : _speed > 1 ? "LECI" : "STOI";
            }
        }

        string Warn
        {
            get
            {
                if (_missing.Length > 0) return _missing.Split('\n')[0];
                if (_h2 >= 0 && _h2 < LowH2) return "MALO H2";
                if (_batPct >= 0 && _batPct < LowBat) return "SLABA BATERIA";
                if (_fill >= MaxFill) return "LADOWNIA PELNA";
                if (_fixText.Length > 0) return _fxList.Count > 0 || _fxGone > 0 ? "USZKODZENIA" : "SPRAWDZ NAPRAWE";   // what and why: the panel of this block
                return "";
            }
        }

        string DockLine
        {
            get
            {
                string t = _dock.Length > 0 ? _dock + ", " : "";
                t += _noGas ? "port nie daje H2" : _stock ? "tankuje H2" : "H2 pelne";
                return t + (_noPow ? ", port nie daje pradu" : _chg != null ? ", laduje baterie" : "");
            }
        }

        void Show()
        {
            _fixText = FixText();
            // Without it the module can choose no block, and so would say nothing.
            if (RepairAsk && (_pit == null || _pit.Closed || !_pit.IsFunctional)) _fixText = "Naprawa: brak sprawnego kokpitu na siatce PB" + (_fixText.Length > 0 ? "\n" + _fixText : "");
            string warn = Warn;
            _sb.Clear();
            _sb.Append("HydroSpaceMiner: ").Append(Title).Append('\n');
            if (warn.Length > 0) _sb.Append(warn).Append('\n');
            if (_status.Length > 0) _sb.Append(_status).Append('\n');
            if (_gpsMsg.Length > 0 && _time - _gpsMsgT < 30) _sb.Append(_gpsMsg).Append('\n');
            if (_flyMsg.Length > 0 && _time - _flyMsgT < 60 && _flyMsg != _status) _sb.Append(_flyMsg).Append('\n');
            if (_gpsErr.Length > 0) _sb.Append("Zloza w fotelu: ").Append(_gpsErr).Append('\n');
            if (_fly && _flyRc != null && !_flyRc.Closed) _sb.Append("Autopilot: ").Append(_flyName).Append(", jeszcze ").Append(Whole(Vector3D.Distance(_flyRc.GetPosition(), _flyAt))).Append(" m (stop albo lec przerywa)\n");
            if (_fixText.Length > 0) _sb.Append(_fixText).Append('\n');   // near the top: the screen of the block cuts the end off
            if (_docked) _sb.Append(DockLine).Append('\n');
            if (DockBusy) _sb.Append(DockAskText).Append('\n');
            _sb.Append("H2 ").Append(Pct(_h2)).Append(" (").Append((_h2L / 1e6).ToString("0.0")).Append(" ML), bateria ").Append(Pct(_batPct)).Append('\n');
            _sb.Append("Ladownia ").Append(Pct(_fill)).Append(", ladunek ").Append(Tons(_oreKg)).Append(", kamien ").Append(Tons(_stoneKg)).Append(_dump ? ": wyrzucam\n" : ": zabieram\n");
            _sb.Append("Lod ").Append(Tons(_ice)).Append(", generatory ").Append(_gensOn).Append('/').Append(_gens.Count).Append(", silniki H2 ").Append(_engOn ? "wl " : "wyl ").Append(_engMW.ToString("0.0")).Append(" MW\n");
            _sb.Append("Masa ").Append(Tons(_mass)).Append(", ").Append(_speed.ToString("0")).Append(" m/s");
            if (_speed >= 0.5) _sb.Append(", stop ").Append(_stopM < 0 ? "-" : _stopM.ToString("0") + " m");
            _sb.Append('\n');
            if (_nearN > 0) _sb.Append("Zloza ").Append(_deps.Count).Append(DepPages > 1 ? ", strona " + (_depPage + 1) + "/" + DepPages + " (argument zloza)" : "").Append(":\n");
            for (int i = 0; i < _nearN; i++)
                _sb.Append(" #").Append(_near[i] + 1).Append(' ').Append(_deps[_near[i]].Ore).Append(' ').Append(Far(_nearM[i])).Append(", ").Append(Tons(_deps[_near[i]].Kg)).Append('\n');
            string text = _sb.ToString();
            var pb = Me.GetSurface(0);
            if (pb != null) { pb.ContentType = ContentType.TEXT_AND_IMAGE; pb.WriteText(text); }
            Echo(text + _setupRep + "Runtime sr. " + _msAvg.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount);
            if (_scr[0] != null) HudState(_scr[0], warn);
            if (_scr[1] != null) HudOne(_scr[1], "IconHydrogen", _h2, H2Color());
            if (_scr[2] != null) HudOne(_scr[2], "IconEnergy", _batPct, BatColor());
            if (_scr[3] != null) HudKeys(_scr[3]);
            if (_scr[4] != null) { if (DockScreen) HudDock(_scr[4]); else if (BaseScreen) HudBase(_scr[4]); else if (DepScreen) HudDeposits(_scr[4]); else HudCargo(_scr[4]); }
            if (_scr[5] != null) HudFuel(_scr[5]);
        }

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45),
            CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125),
            CSteel = new Color(90, 130, 175), CBarBg = new Color(35, 40, 45), CRock = new Color(150, 120, 90), COrange = new Color(255, 130, 20);

        static Color Lvl(double v, double yellow, double red) { return v <= red ? CRed : v <= yellow ? CYellow : CGreen; }
        static string Tons(double kg) { return Math.Abs(kg) < 9950 ? (kg / 1000).ToString("0.0") + " t" : (kg / 1000).ToString("0") + " t"; }
        static string Pct(double v) { return v < 0 ? "-" : (v * 100).ToString("0") + "%"; }
        Color H2Color() { return _h2 < 0 ? CGray : Lvl(_h2, LowH2 * 2, LowH2); }
        Color BatColor() { return _batPct < 0 ? CGray : Lvl(_batPct, LowBat * 2, LowBat); }

        Color ModeColor()
        {
            if (_docked) return CCyan;
            return _throw ? COrange : _drillsOn > 0 ? CGreen : _speed > 1 ? CYellow : CGray;
        }

        void HudState(IMyTextSurface s, string warn)
        {
            RectangleF v; float h;
            var f = Frame(s, Title, warn.Length > 0 ? CRed : ModeColor(), 3, out v, out h);
            float pad = v.Width * 0.04f, ic = h * 0.75f, y = v.Y + h / 2, half = v.Width / 2;
            string msg = DockBusy ? DockAskText : _flyMsgEnd && _time - _flyMsgT < 60 ? _flyMsg : warn.Length > 0 ? warn : _docked ? DockLine : _status;
            Txt(f, s, msg, v.Center.X, y, v.Width * 0.94f, h * 0.6f, DockBusy ? (DockBack ? CRed : _dkGo ? CGreen : CYellow) : warn.Length > 0 ? CRed : CWhite, TextAlignment.CENTER);
            y += h;
            CrateIcon(f, v.X + pad + ic / 2, y, ic);
            Txt(f, s, Pct(_fill), v.X + pad * 1.5f + ic, y, half - ic - pad * 2, h * 0.75f, Lvl(1 - _fill, 0.2, 1 - MaxFill), TextAlignment.LEFT);
            Box(f, "MyObjectBuilder_Ore/Stone", v.X + half + pad + ic / 2, y, ic, ic, Color.White);
            Txt(f, s, _dump ? "precz" : "biore", v.X + half + pad * 1.5f + ic, y, half - ic - pad * 2, h * 0.6f, _dump ? COrange : CGray, TextAlignment.LEFT);
            y += h;
            Txt(f, s, _speed.ToString("0") + " m/s", v.X + pad, y, half - pad * 2, h * 0.75f, CWhite, TextAlignment.LEFT);
            if (_speed >= 0.5)
                Txt(f, s, _stopM < 0 ? "stop -" : "stop " + (_stopM < 1000 ? _stopM.ToString("0") + " m" : (_stopM / 1000).ToString("0.0") + " km"),
                    v.Right - pad, y, half - pad, h * 0.75f, _stopM < 0 || _stopM > 2000 ? CRed : _stopM > 800 ? CYellow : CCyan, TextAlignment.RIGHT);
            f.Dispose();
        }

        // Small screen: icon, value, bar.
        void HudOne(IMyTextSurface s, string icon, double ratio, Color c)
        {
            var v = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = NewFrame(s);
            float ic = v.Height * 0.5f, pad = v.Width * 0.05f, y = v.Y + v.Height * 0.36f;
            Box(f, icon, v.X + pad + ic / 2, y, ic, ic, CWhite);
            Txt(f, s, Pct(ratio), v.Right - pad, y, v.Width - ic - pad * 3, v.Height * 0.5f, c, TextAlignment.RIGHT);
            float bw = v.Width - pad * 2, bh = v.Height * 0.16f, by = v.Y + v.Height * 0.82f, r = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            Box(f, "SquareSimple", v.Center.X, by, bw, bh, CBarBg);
            if (r > 0.5f) Box(f, "SquareSimple", v.X + pad + r / 2, by, r, bh, c);
            f.Dispose();
        }

        void HudCargo(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "LADUNEK " + Tons(_oreKg), CSteel, 5, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.85f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x, y = v.Y + h / 2;
            CrateIcon(f, ix, y, ic);
            IconBar(f, s, x, y, w, h, _fill, Lvl(1 - _fill, 0.2, 1 - MaxFill), Pct(_fill));
            for (int i = 0; i < 4; i++)
            {
                y += h;
                if (i >= _kind.Count) continue;
                bool stone = _kind[i].EndsWith("_Ore/Stone");
                Box(f, _kind[i], ix, y, ic, ic, Color.White);
                IconBar(f, s, x, y, w, h, _oreKg > 0 ? _kindKg[i] / _oreKg : 0, stone ? CRock : CCyan, Tons(_kindKg[i]));
            }
            f.Dispose();
        }

        // The four nearest bookmarks: ore, which way from the seat, number and distance, how much came out of it.
        void HudDeposits(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "ZLOZA " + _deps.Count + (DepPages > 1 ? " " + (_depPage + 1) + "/" + DepPages : ""), CSteel, 4, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.8f, x = v.X + pad + ic / 2, y = v.Y + h / 2, tx = v.X + pad * 3 + ic * 2, w = v.Right - pad - tx;
            Vector3D me = Here;
            for (int i = 0; i < _nearN; i++, y += h)
            {
                var d = _deps[_near[i]];
                Box(f, "MyObjectBuilder_Ore/" + d.Ore, x, y, ic, ic, Color.White);
                if (_seat != null && !_seat.Closed && _nearM[i] > 1)
                {
                    MatrixD m = _seat.WorldMatrix; Vector3D to = (d.Pos - me) / _nearM[i];
                    double fw = Vector3D.Dot(to, m.Forward);
                    // Straight ahead: a dot. Otherwise an arrow to turn towards, orange when the place is behind.
                    if (fw > 0.97) Box(f, "Circle", x + pad + ic, y, ic * 0.5f, ic * 0.5f, CGreen);
                    else Box(f, "Triangle", x + pad + ic, y, ic * 0.6f, ic * 0.7f, fw > 0 ? CCyan : COrange, Math.Atan2(Vector3D.Dot(to, m.Right), Vector3D.Dot(to, m.Up)));
                }
                Txt(f, s, "#" + (_near[i] + 1) + " " + Far(_nearM[i]), tx, y, w * 0.62f, h * 0.65f, CWhite, TextAlignment.LEFT);
                Txt(f, s, Tons(d.Kg), v.Right - pad, y, w * 0.35f, h * 0.6f, CGray, TextAlignment.RIGHT);
            }
            f.Dispose();
        }

        // In the lane the port it holds, as last heard, to get out by. Outside it only a port the base speaks of now.
        bool DockScreen { get { return DockBusy && !_docked && _dkSeen && (_dkIn || _dkLive && _dpCon.IsFunctional); } }

        // Asking, and nothing known of the port but where the base was heard last.
        bool BaseScreen { get { return _dkWant && !_docked && !DockScreen && !_dkIn && (_dkLastOk || DockAge < 3); } }

        // No port to fly to: out of reach of the radio, or the base has none free. The way to where the base was heard last; it may have moved since.
        void HudBase(IMyTextSurface s)
        {
            RectangleF v; float h;
            Vector3D at = Here, to = _dkLast - at;
            double far = to.Length();
            // What the base says now comes first; where it was is a separate matter.
            bool heard = DockAge < 3, full = heard && _dpPort == 0;   // it answers; it has no free port
            var f = Frame(s, full ? "BRAK WOLNEGO PORTU" : heard ? "BRAK KONEKTORA" : "BAZA: NIE SLYSZE", CYellow, 3, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.8f, x = v.X + pad + ic / 2, y = v.Y + h / 2, tx = v.X + pad * 2 + ic, w = v.Right - pad - tx;
            if (_dkLastOk)
            {
                if (_seat != null && !_seat.Closed && far > 1)
                {
                    MatrixD m = _seat.WorldMatrix; to /= far;
                    double fw = Vector3D.Dot(to, m.Forward);
                    if (fw > 0.97) Box(f, "Circle", x, y, ic * 0.5f, ic * 0.5f, CGreen);
                    else Box(f, "Triangle", x, y, ic * 0.6f, ic * 0.7f, fw > 0 ? CCyan : COrange, Math.Atan2(Vector3D.Dot(to, m.Right), Vector3D.Dot(to, m.Up)));
                }
                Txt(f, s, Far(far), tx, y, w, h * 0.7f, CWhite, TextAlignment.LEFT);
                Txt(f, s, heard && !full ? "do portu bazy" : "ostatnia znana pozycja bazy", v.X + pad, y + h, v.Width - pad * 2, h * 0.55f, CGray, TextAlignment.LEFT);
            }
            y += h * 2;
            Txt(f, s, full ? "czekam, baza poda port" : heard ? "port jest, statek bez sprawnego konektora" : far < 2000 ? "ponizej 2 km, baza mogla odleciec" : "radio siega 2 km",
                v.X + pad, y, v.Width - pad * 2, h * 0.55f, CGray, TextAlignment.LEFT);
            f.Dispose();
        }

        // The way to the port: where to fly (the mouth of the lane, the port once the ship has leave, the mouth again on the
        // way out), how far off the axis of the port the connector is, how far it is turned away, the speed against the port.
        void HudDock(IMyTextSurface s)
        {
            RectangleF v; float h;
            Vector3D at = _dpCon.GetPosition();
            bool back = DockBack, toPort = _dkIn && !back && !_dkLeave;
            Vector3D aim = toPort ? _dkP.Translation : _dkP.Translation + _dkP.Forward * _dkLen, to = aim - at;
            double far = to.Length();
            var f = Frame(s, back ? "COFNIJ PO OSI" : _dkLeave ? "ODLOT " + Far(far) : !_dkLive ? "NIE SLYSZE BAZY" : (_dkGo ? "PORT: ZGODA " : "PORT: CZEKAJ ") + Far(Vector3D.Distance(at, _dkP.Translation)),
                back ? CRed : _dkGo ? CGreen : CYellow, 3, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.8f, x = v.X + pad + ic / 2, y = v.Y + h / 2, tx = v.X + pad * 2 + ic, w = v.Right - pad - tx;
            if (_seat != null && !_seat.Closed && far > 1)
            {
                MatrixD m = _seat.WorldMatrix; to /= far;
                double fw = Vector3D.Dot(to, m.Forward);
                if (fw > 0.97) Box(f, "Circle", x, y, ic * 0.5f, ic * 0.5f, CGreen);
                else Box(f, "Triangle", x, y, ic * 0.6f, ic * 0.7f, fw > 0 ? CCyan : COrange, Math.Atan2(Vector3D.Dot(to, m.Right), Vector3D.Dot(to, m.Up)));
            }
            Txt(f, s, (toPort ? "port " : back || _dkLeave ? "wylot " : "wlot ") + Far(far), tx, y, w, h * 0.65f, CWhite, TextAlignment.LEFT);
            y += h;
            double turn = Math.Acos(MathHelper.Clamp(-Vector3D.Dot(_dpCon.WorldMatrix.Forward, _dkP.Forward), -1, 1)) * 180 / Math.PI;
            Txt(f, s, "os " + _dkSide.ToString("0.0") + " m", v.X + pad, y, v.Width * 0.5f - pad * 2, h * 0.65f, _dkSide < 1 ? CGreen : _dkSide < 5 ? CYellow : CWhite, TextAlignment.LEFT);
            Txt(f, s, "kat " + turn.ToString("0") + " st", v.Right - pad, y, v.Width * 0.5f - pad, h * 0.65f, turn < 5 ? CGreen : turn < 20 ? CYellow : CWhite, TextAlignment.RIGHT);
            y += h;
            double rel = _seat != null && !_seat.Closed ? (_seat.GetShipVelocities().LinearVelocity - DockSpeed).Length() : 0;
            bool fast = toPort && _dkAlong < 10 && rel > 0.5;
            Txt(f, s, rel.ToString("0.0") + " m/s" + (fast ? ": WOLNIEJ" : _dkOff ? ", konektor wyl. do 6 m" : " do portu"), v.X + pad, y, v.Width - pad * 2, h * 0.65f, fast ? CRed : CWhite, TextAlignment.LEFT);
            f.Dispose();
        }

        void HudFuel(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "PALIWO " + (_h2L / 1e6).ToString("0.0") + " ML", H2Color() == CRed ? CRed : CSteel, 4, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.75f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x, y = v.Y + h / 2;
            Box(f, "IconHydrogen", ix, y, ic, ic, CWhite);
            IconBar(f, s, x, y, w, h, _h2, H2Color(), Pct(_h2), GenControl ? GenOnPct : -1);   // tick = the generators start below it
            y += h;
            Box(f, "IconEnergy", ix, y, ic, ic, _batNet >= 0 ? CGreen : CYellow);
            IconBar(f, s, x, y, w, h, _batPct, BatColor(), Pct(_batPct), EngineControl ? EngOnPct : -1);
            y += h;
            Box(f, "MyObjectBuilder_Ore/Ice", ix, y, ic, ic, Color.White);
            Txt(f, s, Tons(_ice), x, y, w * 0.45f, h * 0.65f, _ice >= 1 ? CWhite : CGray, TextAlignment.LEFT);
            Txt(f, s, "GEN " + _gensOn + "/" + _gens.Count, v.Right - pad, y, w * 0.5f, h * 0.65f, _gensOn > 0 ? CCyan : CGray, TextAlignment.RIGHT);
            y += h;
            Txt(f, s, "SILNIK H2", v.X + pad, y, w * 0.55f, h * 0.6f, _engOn ? CYellow : CGray, TextAlignment.LEFT);
            Txt(f, s, _engOn ? _engMW.ToString("0.0") + " MW" : "wyl", v.Right - pad, y, w * 0.4f, h * 0.65f, _engOn ? CYellow : CGray, TextAlignment.RIGHT);
            f.Dispose();
        }

        static readonly string[] KeyWord = { "KAMIEN", "ROZLADUJ", "GEN", "SILNIK H2", "WIERTLA", "PORT" };

        // Six lamps: lit = on.
        void HudKeys(IMyTextSurface s)
        {
            var v = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = NewFrame(s);
            float cw = v.Width / 2, ch = v.Height / 3;
            for (int i = 0; i < 6; i++)
            {
                bool on = i == 0 ? _dump : i == 1 ? _auto : i == 2 ? _gensOn > 0 : i == 3 ? _engOn : i == 4 ? _drillsOn > 0 : _docked;
                float cx = v.X + cw * (i % 2 + 0.5f), cy = v.Y + ch * (i / 2 + 0.5f);
                Color c = i == 0 ? COrange : i == 1 ? CCyan : i == 2 ? CCyan : i == 3 ? CYellow : i == 4 ? CGreen : CWhite;
                if (on) Box(f, "SquareSimple", cx, cy, cw * 0.92f, ch * 0.84f, c);
                Txt(f, s, KeyWord[i], cx, cy, cw * 0.8f, ch * 0.55f, on ? Color.Black : new Color(c.R / 2, c.G / 2, c.B / 2), TextAlignment.CENTER);
            }
            f.Dispose();
        }

        // Header strip + n equal rows below it.
        MySpriteDrawFrame Frame(IMyTextSurface s, string title, Color bg, int rows, out RectangleF view, out float rowH)
        {
            view = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = NewFrame(s);
            float hh = view.Height * 0.2f;
            Box(f, "SquareSimple", view.Center.X, view.Y + hh / 2, view.Width * 0.98f, hh * 0.9f, bg);
            Txt(f, s, title, view.X + view.Width * 0.04f, view.Y + hh / 2, view.Width * 0.9f, hh * 0.75f, Color.Black, TextAlignment.LEFT);
            rowH = (view.Height - hh) / rows;
            view = new RectangleF(view.X, view.Y + hh, view.Width, view.Height - hh);
            return f;
        }

        // SE bug: a client can lose sprites and they stay gone while the list does not change.
        // An empty sprite first, every other 3 s, makes the game resend the whole frame.
        MySpriteDrawFrame NewFrame(IMyTextSurface s)
        {
            var f = s.DrawFrame();
            if (_run / 18 % 2 == 1) f.Add(new MySprite());
            return f;
        }

        // Text fitted into maxW x maxH, vertically centered on cy.
        void Txt(MySpriteDrawFrame f, IMyTextSurface s, string t, float x, float cy, float maxW, float maxH, Color c, TextAlignment a)
        {
            if (t.Length == 0) return;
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

        void CrateIcon(MySpriteDrawFrame f, float cx, float cy, float sz)
        {
            Box(f, "SquareSimple", cx, cy, sz * 0.8f, sz * 0.66f, CSteel);
            Box(f, "SquareSimple", cx, cy, sz * 0.66f, sz * 0.52f, Color.Black);
            Box(f, "SquareSimple", cx, cy, sz * 0.8f, sz * 0.1f, CSteel);
        }

        // Bar with the value on the right; mark >= 0 = white tick on the bar.
        void IconBar(MySpriteDrawFrame f, IMyTextSurface s, float x, float cy, float w, float h, double ratio, Color c, string text, double mark = -1)
        {
            float bw = w * 0.56f, bh = h * 0.5f, r = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            Box(f, "SquareSimple", x + bw / 2, cy, bw, bh, CBarBg);
            if (r > 0.5f) Box(f, "SquareSimple", x + r / 2, cy, r, bh, c);
            if (mark > 0) Box(f, "SquareSimple", x + (float)Math.Min(mark, 1) * bw, cy, Math.Max(2f, bw * 0.015f), bh * 1.4f, CWhite);
            Txt(f, s, text, x + w, cy, w * 0.41f, h * 0.75f, c, TextAlignment.RIGHT);
        }

        //Copy to here
    }
}
