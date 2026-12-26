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

        // HydroMiner - by Paolo
        // Drills a vertical shaft the ship itself sinks into, comes back up before the
        // cargo is too heavy or the hydrogen too low. Assist mode, icon screens.
        // Docs: src/HydroMiner/README.md. Paste-ready copy: tools/pbmin.py.
        // Arguments: asyst, kop, kamien, port, rozladuj, odlacz, stop, refresh.

        // ------- CONFIG -------
        const double DigSpeed = 0.2;           // m/s down while drilling, fastest
        const double DigYaw = 0.4;             // rad/s, the ship turns while drilling: cuts the rock left between the drills
        const double DigPerRad = 0.5;          // m down per radian turned, at most (no turning = no sinking)
        const double HurtMin = 0.05;           // a block that lost this share of its integrity since "kop" = damage: unload and land
        static readonly bool HurtHud = true;   // damaged blocks: "Show on HUD" on, off again once repaired
        const double MaxDepth = 100;           // m below the ground, drill tips
        const double MinLiftRatio = 1.25;      // stop digging when lift / weight falls to this
        const double MaxFill = 0.95;           // ... or the cargo containers are this full
        const double ReserveSec = 90;          // ... or H2 is down to: way out + this many s of hover, x ReserveFactor, + H2Land
        const double ReserveFactor = 1.3, ReserveMin = 0.25;
        const double H2Land = 0.15;            // hovering on its own with less H2 than this: lands
        static readonly bool DumpStone = false; // throw the stone out above ground and dig on; argument "kamien" switches it
        const double DumpShare = 0.05;         // only when stone is at least this share of the cargo
        const double DigOnShare = 0.2;         // back into the same shaft only when at least this share went out
        const double ApproachSpeed = 2;        // m/s down until the drills are 5 m above the ground
        const double UpSpeed = 2;              // m/s out of the shaft
        const double TopHeight = 15;           // m above the start point after digging
        const double IceToH2 = 20;             // L of H2 from 1 kg of ice
        const double IceSure = 0.8;            // this part of what the generators can make on the way counts as H2 for the return
        const double TipMax = 10;              // degrees of tilt after the thrusters went off: uneven ground, up and land elsewhere
        const double TipSec = 10;              // s of watching the tilt after landing
        const int TipTries = 4;                // other places tried, then it stands with the thrusters running
        const double SideDist = 15;            // m aside from the shaft to land / throw stone
        const double WaitSec = 60;             // hover this long after digging, then land beside the shaft
        // Port = connector of another ship, learned while connected to it by hand: the first one by itself, another with "port".
        static readonly bool AutoPort = true;
        static readonly bool AutoUnload = true;   // after digging fly to the port by itself, if one is saved
        // After unloading back to the site and down the next shaft beside the last, until something ends the cycle.
        static readonly bool AutoCycle = true;
        const double ShaftStep = 12;           // m between shaft axes (a shaft is about 10.8 m wide)
        const int MaxShafts = 20;
        const double H2Next = 0.7;             // tank level needed to go back for the next shaft
        const double MinOre = 100;             // kg of ore or ice (not stone) a shaft must give, or the cycle ends
        const double PortHeight = 100;         // m, flight height above the start and the port, whichever is higher
        const double PortBack = 40;            // m behind the port: down here, then straight in
        const double CrossSpeed = 30, PortRange = 5000;   // m/s; m, farther ports are refused
        const double AssistRate = 0.12, AssistDelay = 0.6;  // asyst: max rad/s back to level; s after the pilot lets go
        static readonly bool AssistAvoid = true;   // asyst: obstacle ahead along the flight path = climb over it
        const double AssistClearance = 60, AssistLookSec = 15, AssistMaxClimb = 20;   // m above it; s of flight ahead; m/s
        const double ScanRange = 2000;         // m, camera ray length
        static readonly bool Setup = true;     // set blocks up at start / refresh (skips blocks with "Ignore" in the name)
        const float RadioRange = 5000;         // m, antenna and beacon
        static readonly bool GyroByMass = true;   // gyro power follows the mass: 100% at the heaviest load, less when empty
        const double GyroMin = 0.25;           // never weaker than this
        const double AttitudeSign = -1;        // SE gyro override polarity; flip if the ship tips over
        static readonly bool CockpitHud = true;
        // Cockpit screens: state, cargo, flight, keyboard, fuel, shaft (-1 = off).
        static readonly int[] ScreenNo = { 0, 1, 2, 3, 4, 5 };
        // ----------------------

        // Down: sinking / drilling. Back: 2 m up after getting stuck. Exit: out of the shaft.
        // Side: moving aside. Dump: throwing stone out. Return: back over the shaft.
        enum St { Off, Down, Back, Exit, Side, Dump, Return, Wait, Land, Landed, Climb, Cross, Sink, Approach, Unload, BackOff }
        static readonly string[] StName = { "RECZNIE", "KOPIE", "COFA", "WYJEZDZA", "W BOK", "WYRZUCA KAMIEN", "WRACA NAD SZYB", "CZEKA", "LADUJE", "WYLADOWAL",
            "WZNOSI SIE", "LECI NA PORT", "SCHODZI ZA PORT", "PODCHODZI", "ROZLADOWUJE", "ODLATUJE" };

        St _st = St.Off;
        IMyShipController _pit;
        IMyCameraBlock _camF, _camD;
        IMyShipConnector _con;
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<IMyShipController> _ctrl = new List<IMyShipController>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyThrust>[] _grp = new List<IMyThrust>[6];   // by push direction: up, down, right, left, forward, backward
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyShipDrill> _drills = new List<IMyShipDrill>();
        readonly List<IMyCargoContainer> _boxes = new List<IMyCargoContainer>();
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();
        readonly List<IMyProductionBlock> _refs = new List<IMyProductionBlock>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();   // hydrogen only
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
        readonly List<IMyTerminalBlock> _inv = new List<IMyTerminalBlock>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly StringBuilder _sb = new StringBuilder(), _hb = new StringBuilder();

        int _run;
        double _time;
        string _status = "", _missing = "", _text = "", _reason = "";
        double _msSum, _msAvg; int _msN;

        // measurements
        bool _hasGrav, _docked;
        Vector3D _g, _up, _vel, _ang, _com, _p, _center;   // _p: middle of the drills = the shaft axis
        Vector3D _pLocal;                          // _p from the seat, in the seat's axes
        double _reach;                             // m from _p down to the drill tips
        double _mass, _speed, _vVert, _tiltDeg, _altSurface, _altSea, _yawRate;
        double _liftMax, _ratio;                   // N now; lift / weight
        double _h2 = -1, _h2Cap, _h2Flow;          // fill, L, L/s at a hover with the current mass
        double _batPct = -1, _batNet, _ice, _oreKg, _stoneKg, _fill;
        readonly List<string> _kind = new List<string>();   // cargo by item type, heaviest first
        readonly List<double> _kindKg = new List<double>();

        // shaft
        Vector3D _axP, _axU, _goal;
        double _s, _off;                           // height of _p along the axis from the start point; m off the axis
        double _gs, _minS, _progS, _progT, _backS, _stuckS, _arriveT;
        // cycle
        bool _cycle, _home, _okEnd;
        string _cycEnd = "";
        int _shafts, _place;
        double _pureKg, _found;                    // kg of ore + ice aboard; dug in this shaft
        Vector3D _siteP, _siteR, _next;            // first start point, direction of the row, next start point
        readonly List<Vector3D> _holes = new List<Vector3D>();
        bool _drilling, _resume, _landNext, _lost, _wiggle, _dump = DumpStone, _parked;
        int _tries, _stalls;
        double _landT, _digT, _kopT = -1, _landY, _clrT, _rockS, _downT, _stillT = -1, _dumpKg, _dumpT;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            for (int i = 0; i < 6; i++) _grp[i] = new List<IMyThrust>();
            if (!string.IsNullOrEmpty(Storage)) { _dump = Storage.StartsWith("1"); var a = Storage.Split('#'); LoadPort(a[0]); LoadMarks(a); }
            Refresh();
            Halt("");   // reloaded in the middle of digging: drills off, no overrides, dampeners on
        }

        public void Save()
        {
            var b = new StringBuilder(_dump ? "1" : "0");
            if (_hasPort)
            {
                MatrixD m = PortM;
                b.Append('|').Append(_portGrid).Append('|').Append(_portId);
                Put(b, m.Translation); Put(b, m.Forward); Put(b, m.Up); Put(b, _portL); Put(b, _portF); Put(b, _portBox);
                b.Append('|').Append((long)_ownKg).Append('|').Append((long)_ownCargo).Append('|').Append((long)(_cargoF * 1e6));
                Put(b, _gridF); Put(b, _gridU);
                if (!_oldLoad) b.Append("|2");
            }
            foreach (long id in _marked) b.Append('#').Append(id);
            Storage = b.ToString();
        }

        public void Main(string arg, UpdateType u)
        {
            arg = (arg ?? "").Trim().ToLowerInvariant();
            _run++;
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            _msSum += Runtime.LastRunTimeMs;
            if (++_msN >= 60) { _msAvg = _msSum / _msN; _msSum = 0; _msN = 0; }
            bool sec = _run % 6 == 0;
            if (sec && HurtHud) Marks();
            // Standing still with nothing to steer: work once a second only.
            if (!sec && arg.Length == 0 && !_assist && !_handDump && _kopT < 0 && (_st == St.Off || (_st == St.Landed && _watchT < 0 && !PilotKeys()))) { Echo(_text); return; }

            if (_pit == null || _pit.Closed)
            {
                if (_st != St.Off || _assist || _kopT >= 0 || arg == "stop") { AssistOff(); Halt("brak kokpitu - stop"); }
                if (arg == "refresh" || sec) Refresh();
            }
            if (_pit != null && !_pit.Closed)
            {
                Measure(sec || arg.Length > 0);
                // Docked by hand and no port known yet: this is the port.
                if (AutoPort && sec && !_hasPort && _st == St.Off && _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected) SavePort();
                if (arg.Length > 0) Command(arg);
                if (_kopT >= 0 && PilotKeys()) Halt("start anulowany - sterujesz ty");
                if (_kopT >= 0 && _time >= _kopT) { bool pt = _kopPort; _kopT = -1; _kopPort = false; Measure(true); if (pt) StartPort(); else StartDig(); if (_st == St.Off && _speed < 0.4) Park(); }
                if (_st != St.Off) AutoTick(sec);
                if (sec) IceTick();
                if (_left && sec) LeftTick();
                if (_handDump) { if (_docked || (_st != St.Off && _st != St.Landed)) HandEnd(""); else DumpTick(sec); }
                if (_assist) AssistTick();
            }
            if (sec) Show();
            Echo(_text);
        }

        void Command(string arg)
        {
            switch (arg)
            {
                case "refresh": AssistOff(); Halt("odswiezono"); Refresh(); break;
                case "stop": AssistOff(); Halt("stop - sterujesz ty"); break;
                case "kop": StartDig(); break;
                case "port": SavePort(); break;
                case "rozladuj": StartPort(); break;
                case "odlacz":
                    if (_st == St.Unload) { _undock = true; _dockLand = false; _status = "odlaczam"; }
                    else if (!_docked) _status = "nic nie jest podlaczone";
                    else
                    {
                        string bad = DockNo();
                        if (bad.Length > 0) _status = bad;
                        else { AssistOff(); BeginUnload(false); _undock = _empty = true; _status = "odlaczam"; }
                    }
                    break;
                case "kamien": _dump = !_dump; _status = _dump ? "kamien: wyrzucam nad ziemia" : "kamien: zabieram";
                    if (_handDump) HandEnd("kamien: zabieram");
                    // The pilot flies or the ship stands: out with it right here.
                    else if (_dump && (_st == St.Off || _st == St.Landed) && _kopT < 0 && !_docked && _stoneKg >= 1) { _handDump = true; _dumpKg = _stoneKg; _dumpT = _time; _status = "wyrzucam kamien tutaj"; }
                    if (!_dump && (_st == St.Dump || (_st == St.Side && !_landNext))) { ThrowOut(false); Refineries(true); _st = St.Wait; _arriveT = _time; }
                    break;
                case "asyst": case "assist":
                    if (_assist) AssistOff();
                    else if (_st != St.Off) _status = "asyst tylko gdy sterujesz ty (stop)";
                    else { _assist = true; _assistQuiet = _time; _status = "asyst: puszczasz - wraca do pionu"; }
                    break;
                default: _status = "nieznane: " + arg; break;
            }
        }

        // Everything back to the pilot: no override, drills off, thrusters and dampeners on.
        void Halt(string why)
        {
            _handDump = _hop = _hold = false; _watchT = -1; _st = St.Off; _kopT = -1; _toPort = _kopPort = _cycle = _home = false; Stock(false);
            Drills(false); ThrowOut(false); Refineries(true); Unpark();
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].ThrustOverridePercentage = 0;
            GyroFree();
            if (_pit != null && !_pit.Closed) _pit.DampenersOverride = true;
            if (why.Length > 0) _status = why;
        }

        void Unpark()
        {
            if (!_parked) return;
            _parked = false;
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].Enabled = true;
        }

        void Drills(bool on)
        {
            for (int i = 0; i < _drills.Count; i++) if (!_drills[i].Closed && _drills[i].Enabled != on) _drills[i].Enabled = on;
        }

        bool Pilot()
        {
            for (int i = 0; i < _ctrl.Count; i++) if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl) return true;
            return false;
        }

        // Movement or roll keys. The mouse does not count: looking around must not stop the drilling.
        bool PilotKeys()
        {
            for (int i = 0; i < _ctrl.Count; i++)
                if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl && (_ctrl[i].MoveIndicator.LengthSquared() > 0.01 || Math.Abs(_ctrl[i].RollIndicator) > 0.01)) return true;
            return false;
        }

        // =====================================================================
        // Blocks
        // =====================================================================

        void Refresh()
        {
            _pit = null; _camF = _camD = null; _con = null;
            _ctrl.Clear(); _thr.Clear(); _gyros.Clear(); _drills.Clear(); _boxes.Clear(); _cons.Clear(); _refs.Clear(); _guns.Clear();
            _bats.Clear(); _tanks.Clear(); _gens.Clear(); _genLps.Clear(); _genIce.Clear(); _inv.Clear(); _tmp.Clear();
            for (int i = 0; i < 6; i++) _grp[i].Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                var sc = b as IMyShipController;
                if (sc != null) { _ctrl.Add(sc); if (sc.CanControlShip && (_pit == null || sc.IsMainCockpit)) _pit = sc; continue; }
                var t = b as IMyThrust; if (t != null) { if (!Ignored(b)) _thr.Add(t); continue; }
                var gy = b as IMyGyro; if (gy != null) { if (!Ignored(b)) _gyros.Add(gy); continue; }
                var bat = b as IMyBatteryBlock; if (bat != null) { _bats.Add(bat); continue; }
                var tank = b as IMyGasTank; if (tank != null) { if (tank.BlockDefinition.SubtypeId.Contains("Hydrogen")) _tanks.Add(tank); continue; }
                var gen = b as IMyGasGenerator; if (gen != null) { _gens.Add(gen); _genLps.Add(GenRate(gen)); if (b.HasInventory) _inv.Add(b); continue; }
                if (Ignored(b)) continue;
                var dr = b as IMyShipDrill; if (dr != null) { _drills.Add(dr); _inv.Add(b); continue; }
                var box = b as IMyCargoContainer; if (box != null) { _boxes.Add(box); _inv.Add(b); continue; }
                var con = b as IMyShipConnector; if (con != null) { _cons.Add(con); _inv.Add(b); continue; }
                var rf = b as IMyRefinery; if (rf != null) { _refs.Add(rf); _inv.Add(b); continue; }
                var gun = b as IMyUserControllableGun; if (gun != null && b.HasInventory) _guns.Add(gun);
            }
            _missing = "";
            if (_pit == null) _missing += "brak kokpitu\n";
            if (_drills.Count == 0) _missing += "brak wiertel\n";
            if (_gyros.Count == 0) _missing += "brak zyroskopu\n";
            if (Setup) Configure();
            Screens();
            if (_pit == null) return;

            MatrixD m = _pit.WorldMatrix;
            Vector3D[] ax = { m.Up, m.Down, m.Right, m.Left, m.Forward, m.Backward };
            for (int i = 0; i < _thr.Count; i++)
                for (int k = 0; k < 6; k++) if (Vector3D.Dot(_thr[i].WorldMatrix.Backward, ax[k]) > 0.9) _grp[k].Add(_thr[i]);
            if (_grp[0].Count == 0) _missing += "brak silnikow w gore\n";
            for (int i = 0; i < _tmp.Count; i++)
            {
                var c = _tmp[i] as IMyCameraBlock;
                if (c == null || !c.IsFunctional || Ignored(c)) continue;
                if (_camF == null && Vector3D.Dot(c.WorldMatrix.Forward, m.Forward) > 0.9) { _camF = c; c.EnableRaycast = true; }
                else if (_camD == null && Vector3D.Dot(c.WorldMatrix.Forward, m.Down) > 0.9) { _camD = c; c.EnableRaycast = true; }
            }
            if (_camD == null) _missing += "brak kamery w dol\n";
            for (int i = 0; i < _cons.Count && _con == null; i++) if (Vector3D.Dot(_cons[i].WorldMatrix.Forward, m.Forward) > 0.9) _con = _cons[i];

            // Shaft axis = middle of the drills; how far below it the tips are.
            Vector3D mid = Vector3D.Zero;
            for (int i = 0; i < _drills.Count; i++) mid += _drills[i].GetPosition() / _drills.Count;
            _reach = 0;
            if (_drills.Count == 0) mid = _pit.GetPosition();
            _pLocal = Vector3D.TransformNormal(mid - _pit.GetPosition(), MatrixD.Transpose(m));
            for (int i = 0; i < _drills.Count; i++)
            {
                var d = _drills[i]; Vector3I n = d.Max - d.Min + Vector3I.One;
                _reach = Math.Max(_reach, Vector3D.Dot(d.GetPosition() - mid, m.Down) + Math.Max(n.X, Math.Max(n.Y, n.Z)) * d.CubeGrid.GridSize / 2.0);
            }
            Measure(true);
        }

        static bool Ignored(IMyTerminalBlock b) { return b.CustomName.Contains("Ignore"); }
        static void On(IMyFunctionalBlock b) { if (b != null && !b.Enabled) b.Enabled = true; }

        // Values are written only when they differ: every write goes to all players.
        void Configure()
        {
            string ship = Me.CubeGrid.CustomName;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (Ignored(b)) continue;
                var ant = b as IMyRadioAntenna;
                if (ant != null)
                {
                    On(ant);
                    if (Math.Abs(ant.Radius - RadioRange) > 1) ant.Radius = RadioRange;
                    if (!ant.EnableBroadcasting) ant.EnableBroadcasting = true;
                    if (!ant.ShowShipName) ant.ShowShipName = true;
                }
                var bea = b as IMyBeacon;
                if (bea != null)
                {
                    On(bea);
                    if (Math.Abs(bea.Radius - RadioRange) > 1) bea.Radius = RadioRange;
                    if (bea.HudText != ship) bea.HudText = ship;
                }
                var bat = b as IMyBatteryBlock;
                if (bat != null) { On(bat); if (bat.ChargeMode != ChargeMode.Auto) bat.ChargeMode = ChargeMode.Auto; }
                var tank = b as IMyGasTank;
                if (tank != null) { On(tank); if (tank.Stockpile && !Connected()) tank.Stockpile = false; }
                var gen = b as IMyGasGenerator;
                if (gen != null) { On(gen); if (!gen.UseConveyorSystem) gen.UseConveyorSystem = true; }
                var con = b as IMyShipConnector;
                if (con != null) { On(con); if (con.ThrowOut) con.ThrowOut = false; if (con.CollectAll) con.CollectAll = false; }
                var pr = b as IMyRefinery;
                if (pr != null) { On(pr); if (!pr.UseConveyorSystem) pr.UseConveyorSystem = true; }
                var dr = b as IMyShipDrill;
                if (dr != null) { if (dr.Enabled) dr.Enabled = false; if (!dr.UseConveyorSystem) dr.UseConveyorSystem = true; }
                if (b is IMyThrust || b is IMyGyro || b is IMyCameraBlock) On(b as IMyFunctionalBlock);
            }
        }

        bool Connected()
        {
            for (int i = 0; i < _cons.Count; i++) if (!_cons[i].Closed && _cons[i].Status == MyShipConnectorStatus.Connected) return true;
            return false;
        }

        // =====================================================================
        // Measurements
        // =====================================================================

        void Measure(bool full)
        {
            _g = _pit.GetNaturalGravity();
            _hasGrav = _g.LengthSquared() > 0.01;
            var v = _pit.GetShipVelocities();
            _vel = v.LinearVelocity; _ang = v.AngularVelocity; _speed = _vel.Length();
            _com = _pit.CenterOfMass;
            MatrixD m = _pit.WorldMatrix;
            _p = _pit.GetPosition() + Vector3D.TransformNormal(_pLocal, m);
            _docked = Connected();
            if (_hasGrav) _up = -Vector3D.Normalize(_g);
            _vVert = Vector3D.Dot(_vel, _up);
            _yawRate = Vector3D.Dot(_ang, _up);
            _tiltDeg = _hasGrav ? MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(m.Up, _up), -1, 1))) : 0;
            Vector3D d = _p - _axP;
            _s = Vector3D.Dot(d, _axU); _off = (d - _axU * _s).Length();
            if (!full) return;

            _pit.TryGetPlanetElevation(MyPlanetElevation.Surface, out _altSurface);
            _pit.TryGetPlanetElevation(MyPlanetElevation.Sealevel, out _altSea);
            _pit.TryGetPlanetPosition(out _center);
            CountCargo();
            var sm = _pit.CalculateShipMass();
            _mass = sm.PhysicalMass;
            if (!_docked)
            {
                _ownKg = _mass; _oldLoad = false; _ownCargo = Load();
                _cargoF = sm.TotalMass - sm.BaseMass > 1 ? (sm.PhysicalMass - sm.BaseMass) / (sm.TotalMass - sm.BaseMass) : 1;
            }
            else if (_ownKg > 0)
            {
                // Connected, the game adds the other ship.
                _mass = Math.Max(1, _ownKg - _cargoF * (_ownCargo - (_oldLoad ? _oreKg : Load())));
                if (_oldLoad) { _ownKg = _mass; _ownCargo = Load(); _oldLoad = false; }   // from here on counted the new way
            }
            if (_docked && _hasPort && _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected && _con.OtherConnector != null && _con.OtherConnector.EntityId == _portId)
            {
                _port = _con.OtherConnector; LearnPort();
            }
            double weight = _mass * _g.Length(), flow = 0;
            _liftMax = 0;
            for (int i = 0; i < _grp[0].Count; i++)
            {
                var t = _grp[0][i];
                if (t.Closed || !(t.IsWorking || (_parked && t.IsFunctional))) continue;   // the same ones Fly() can use
                _liftMax += t.MaxEffectiveThrust; flow += H2Flow(t);
            }
            _ratio = weight > 0 ? _liftMax / weight : 99;
            _h2Flow = _liftMax > 0 ? flow * weight / _liftMax : 0;
            if (GyroByMass) FitGyros();
            double have = 0; _h2Cap = 0;
            for (int i = 0; i < _tanks.Count; i++)
                if (!_tanks[i].Closed && _tanks[i].IsWorking && (_stock || !_tanks[i].Stockpile)) { _h2Cap += _tanks[i].Capacity; have += _tanks[i].Capacity * _tanks[i].FilledRatio; }
            _h2 = _h2Cap > 0 ? have / _h2Cap : flow > 0 ? 0 : -1;   // hydrogen thrusters without a usable tank = empty
            double st = 0, mx = 0; _batNet = 0;
            for (int i = 0; i < _bats.Count; i++)
                if (!_bats[i].Closed && _bats[i].IsFunctional) { st += _bats[i].CurrentStoredPower; mx += _bats[i].MaxStoredPower; _batNet += _bats[i].CurrentInput - _bats[i].CurrentOutput; }
            _batPct = mx > 0 ? st / mx : -1;
        }

        bool _oldLoad;   // _ownCargo read from an older save: ore and ingots only, converted at the first measurement

        // kg in all own inventories, ammo in the guns included: moving things around inside changes nothing.
        double Load()
        {
            double kg = 0;
            for (int i = 0; i < _inv.Count; i++)
                if (!_inv[i].Closed) for (int k = 0; k < _inv[i].InventoryCount; k++) kg += (double)_inv[i].GetInventory(k).CurrentMass;
            for (int i = 0; i < _guns.Count; i++) if (!_guns[i].Closed) kg += (double)_guns[i].GetInventory(0).CurrentMass;
            return kg;
        }

        // The same turning feel empty and full. Ignored gyros keep their setting.
        float _gyroPow = 1;
        void FitGyros()
        {
            double g = _g.Length(), full = g > 0.1 ? _liftMax / g / MinLiftRatio : 0;   // heaviest mass digging allows
            float p = full > 0 ? (float)MathHelper.Clamp(_mass / full, GyroMin, 1) : 1;
            if (Math.Abs(p - _gyroPow) >= 0.03f || p >= 1) _gyroPow = p;   // written rarely: every write goes to all players
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed && Math.Abs(_gyros[i].GyroPower - _gyroPow) > 0.005f) _gyros[i].GyroPower = _gyroPow;
        }

        // L/s at full thrust: power from the game files / energy of a liter of H2 (0.001556 MWh/L in the files).
        static double H2Flow(IMyThrust t)
        {
            string s = t.BlockDefinition.SubtypeId;
            if (!s.Contains("Hydrogen")) return 0;
            bool big = s.Contains("LargeHydrogen");
            return (t.CubeGrid.GridSizeEnum == MyCubeSize.Large ? (big ? 7.5 : 1.25) : (big ? 0.6 : 0.125)) / 0.001556;
        }

        static bool IsStone(MyInventoryItem it) { return it.Type.SubtypeId == "Stone" && it.Type.TypeId.EndsWith("_Ore"); }

        void CountCargo()
        {
            _kind.Clear(); _kindKg.Clear(); _oreKg = _stoneKg = _ice = 0; double pure = 0;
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
                        if (ty.EndsWith("_Ore") && !IsStone(it)) pure += kg;
                        if (it.Type.SubtypeId == "Ice") { _ice += kg; if (gen) continue; }
                        if (IsStone(it)) _stoneKg += kg;
                        _oreKg += kg;
                        string n = ty + "/" + it.Type.SubtypeId; int a = _kind.IndexOf(n);
                        if (a < 0) { _kind.Add(n); _kindKg.Add(kg); } else _kindKg[a] += kg;
                    }
                }
            }
            if (pure > _pureKg) _found += pure - _pureKg;   // what the refinery eats does not count back
            _pureKg = pure;
            CountIce();
            for (int i = 1; i < _kind.Count; i++)
                for (int j = i; j > 0 && _kindKg[j] > _kindKg[j - 1]; j--)
                {
                    double q = _kindKg[j]; _kindKg[j] = _kindKg[j - 1]; _kindKg[j - 1] = q;
                    string z = _kind[j]; _kind[j] = _kind[j - 1]; _kind[j - 1] = z;
                }
            double cur = 0, max = 0;
            for (int i = 0; i < _boxes.Count; i++)
                if (!_boxes[i].Closed) { var v = _boxes[i].GetInventory(0); cur += (double)v.CurrentVolume; max += (double)v.MaxVolume; }
            _fill = max > 0 ? cur / max : 0;
        }

        // Share of the tank that must be left when digging ends.
        double ReserveFrac()
        {
            if (_h2 < 0 || _h2Flow <= 0) return 0;
            if (_h2Cap <= 0) return 1;
            return ReserveFrom(_st == St.Off || _st == St.Landed ? TopHeight : _s);
        }

        // The same, for leaving from height s on the shaft axis.
        double ReserveFrom(double s)
        {
            double sec = Math.Max(0, TopHeight - s) / UpSpeed + ReserveSec;
            if (AutoUnload && _hasPort && PortDist < PortRange) sec += TripSec();
            return Math.Max(ReserveMin, Math.Max(0, _h2Flow * sec * ReserveFactor - Made(sec)) / _h2Cap + H2Land);
        }

        // ------- H2 from ice -------

        readonly List<double> _genLps = new List<double>(), _genIce = new List<double>();   // per generator: L/s of H2, kg of ice inside
        double _iceGen;

        // L/s of H2 at full work, from the game's block definitions.
        static double GenRate(IMyGasGenerator g)
        {
            string id = g.BlockDefinition.SubtypeId;
            if (id.Contains("Irrigation")) return 0;
            return id.Contains("Prototech") ? 5000 : id.Contains("Small") ? 100 : 500;
        }

        void CountIce()
        {
            _genIce.Clear(); _iceGen = 0;
            for (int i = 0; i < _gens.Count; i++)
            {
                double kg = 0;
                if (!_gens[i].Closed && _gens[i].HasInventory && _genLps[i] > 0)
                {
                    _items.Clear(); _gens[i].GetInventory(0).GetItems(_items);
                    for (int j = 0; j < _items.Count; j++) if (_items[j].Type.SubtypeId == "Ice") kg += (double)_items[j].Amount;
                }
                _genIce.Add(kg); _iceGen += kg;
            }
        }

        // L of H2 the generators surely make in this many seconds from the ice they hold: they are slower than
        // the thrusters burn, so a full load of ice does not count at once.
        double Made(double sec)
        {
            double l = 0;
            for (int i = 0; i < _gens.Count && i < _genIce.Count; i++)
            {
                var g = _gens[i];
                // A switched off one is started together with the digging or the flight.
                if (g.Closed || !(g.IsWorking || (!g.Enabled && g.IsFunctional && !Ignored(g)))) continue;
                l += Math.Min(_genIce[i] * IceToH2, _genLps[i] * Math.Max(0, sec));
            }
            return l * IceSure;
        }

        // Once a second: generators on while the script works, ice from the cargo into them until they are full.
        void IceTick()
        {
            if (_st != St.Off && _st != St.Landed)
                for (int i = 0; i < _gens.Count && i < _genIce.Count; i++)
                    if (!_gens[i].Closed && !_gens[i].Enabled && _genIce[i] > 0 && !Ignored(_gens[i])) _gens[i].Enabled = true;
            if (_ice - _iceGen < 1) return;
            for (int i = 0; i < _gens.Count; i++)
            {
                var g = _gens[i];
                if (g.Closed || !g.IsFunctional || !g.HasInventory || _genLps[i] <= 0 || Ignored(g)) continue;
                var to = g.GetInventory(0); double was = (double)to.CurrentVolume;
                if (was > (double)to.MaxVolume * 0.98) continue;
                for (int k = 0; k < _inv.Count; k++)
                {
                    if (_inv[k].Closed || _inv[k] is IMyGasGenerator || _inv[k] is IMyRefinery) continue;
                    var from = _inv[k].GetInventory(0);
                    _items.Clear(); from.GetItems(_items);
                    for (int j = _items.Count - 1; j >= 0; j--)
                    {
                        if (_items[j].Type.SubtypeId != "Ice") continue;
                        from.TransferItemTo(to, _items[j], null);
                        if ((double)to.CurrentVolume > was) return;   // the rest next time
                    }
                }
            }
        }

        double Depth { get { return Math.Max(0, _gs - _s); } }

        // =====================================================================
        // Flight: velocity by thrust overrides, attitude by gyros
        // =====================================================================

        // Every thruster gets an override (at least a trace), so the dampeners never fight it -
        // and they stay on, ready to catch the ship should the script stop.
        void Fly(Vector3D want)
        {
            Vector3D arm = _p - _com, v = _vel + _ang.Cross(arm);
            arm -= _up * Vector3D.Dot(arm, _up);
            Vector3D a = (want - v) * 1.5 + arm * _yawRate * _yawRate;   // turning about the axis, not about the center of mass
            Vector3D f = (a - _g) * _mass;
            MatrixD m = _pit.WorldMatrix;
            for (int k = 0; k < 6; k++)
            {
                var l = _grp[k]; double cap = 0;
                for (int i = 0; i < l.Count; i++) if (!l[i].Closed && l[i].IsWorking) cap += l[i].MaxEffectiveThrust;
                if (cap <= 0) continue;
                Vector3D dir = k == 0 ? m.Up : k == 1 ? m.Down : k == 2 ? m.Right : k == 3 ? m.Left : k == 4 ? m.Forward : m.Backward;
                double need = Vector3D.Dot(f, dir) / cap;
                float o = (float)MathHelper.Clamp(need, 0.002, 1);
                // Nothing left to push the other way: even a trace would carry the ship off. 0 = the dampeners' job.
                if (k > 1 && need < 0.002 && !Pushes(k ^ 1)) o = 0;
                if (k > 1 && _coast) o = 0.002f;
                for (int i = 0; i < l.Count; i++) if (!l[i].Closed) l[i].ThrustOverridePercentage = o;
            }
        }

        void FlyTo(Vector3D p, double max)
        {
            Vector3D e = p - _p; double d = e.Length();
            Fly(d < 0.01 ? Vector3D.Zero : e / d * Math.Min(max, d * 0.5));
        }

        // Along the shaft axis at vz m/s, pulled back onto the axis.
        void FlyAxis(double vz)
        {
            Vector3D e = _p - _axP; e -= _axU * Vector3D.Dot(e, _axU);
            Vector3D side = e * -0.8; double n = side.Length();
            if (n > 1) side /= n;
            Fly(_axU * vz + side);
        }

        // Level (up axis along up) and turning about it at yaw rad/s.
        void Spin(Vector3D up, double yaw, double maxRate = 0.3)
        {
            Vector3D w = _pit.WorldMatrix.Up.Cross(up);
            if (w.Length() > maxRate) w = Vector3D.Normalize(w) * maxRate;
            Gyro(w + up * yaw);
        }

        void Gyro(Vector3D w)
        {
            w *= AttitudeSign;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (g.Closed) continue;
                Vector3D l = Vector3D.TransformNormal(w, MatrixD.Transpose(g.WorldMatrix));
                g.Pitch = (float)l.X; g.Yaw = (float)l.Y; g.Roll = (float)l.Z; g.GyroOverride = true;
            }
        }

        void GyroFree()
        {
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed) { _gyros[i].GyroOverride = false; _gyros[i].Pitch = _gyros[i].Yaw = _gyros[i].Roll = 0; }
        }

        static bool Rock(MyDetectedEntityInfo h) { return h.Type == MyDetectedEntityType.Planet || h.Type == MyDetectedEntityType.Asteroid; }

        // m from the drill tips to the ground below; -1 = unknown.
        bool _built;   // the last look down hit a ship, a base or somebody, not rock
        double Clearance()
        {
            _built = false;
            if (_camD == null || _camD.Closed || !_camD.IsWorking) return -1;
            MyDetectedEntityInfo h;
            if (_resume && _st == St.Down)
            {
                // In the shaft the camera hangs next to the wall: look at the middle of the bottom.
                Vector3D to = _axP + _axU * (_minS - _reach - 3);
                if (!_camD.CanScan(to)) return -1;
                h = _camD.Raycast(to);
            }
            else
            {
                double r = MathHelper.Clamp(_camD.AvailableScanRange, 0, 500);
                if (r < 30) return -1;
                h = _camD.Raycast(r, 0, 0);
            }
            if (h.IsEmpty() || !h.HitPosition.HasValue || h.EntityId == Me.CubeGrid.EntityId) return -1;
            _built = !Rock(h) && h.Type != MyDetectedEntityType.FloatingObject;
            return Vector3D.Dot(_p - h.HitPosition.Value, _up) - _reach;
        }

        // =====================================================================
        // Digging
        // =====================================================================

        void StartDig()
        {
            if (_st != St.Off && _st != St.Landed) { _status = "juz pracuje: " + StName[(int)_st]; return; }
            if (_st == St.Landed) { Halt("wlaczam silniki"); _kopT = _time + 1; return; }   // they need a moment to run
            _kopT = -1; _toPort = false;
            string no = !_hasGrav ? "brak grawitacji" : _drills.Count == 0 ? "brak wiertel" : _gyros.Count == 0 ? "brak zyroskopu" : Working(false) < _drills.Count ? "uszkodzone wiertlo" : _docked ? "najpierw odlacz konektor" : "";
            if (no.Length == 0) { _axP = _p; _axU = _up; _s = 0; no = StopReason(); }
            if (no.Length > 0) { _status = "nie kopie: " + no; return; }
            if (_handDump) HandEnd("");
            AssistOff();
            _found = 0; _cycEnd = "";
            if (!_cycle)
            {
                Watch();
                _cycle = AutoCycle && AutoUnload && _hasPort; _shafts = _place = 0;
                _siteP = _p; _siteR = Flat(_pit.WorldMatrix.Right);
            }
            _shafts++; _home = false;
            _resume = _lost = _drilling = _landNext = _wiggle = false; _tries = 0; _gs = 0; _minS = 0; _reason = "";
            _digT = _time; _stuckS = double.MaxValue; _left = true; _calm = 0;
            GoDown(); _status = _cycle ? "szyb " + _shafts + " - schodze i wierce" : "schodze i wierce";
        }

        void GoDown()
        {
            _st = St.Down; _progS = _s; _progT = _digT = _time;
            Drills(true);
        }

        int Working(bool running)
        {
            int n = 0;
            for (int i = 0; i < _drills.Count; i++) if (!_drills[i].Closed && (running ? _drills[i].IsWorking : _drills[i].IsFunctional)) n++;
            return n;
        }

        // Why digging must end now; "" = dig on.
        bool _heavy;
        string StopReason()
        {
            _heavy = _okEnd = true;
            if (_ratio <= MinLiftRatio) return "ladunek na granicy udzwigu";
            if (_fill >= MaxFill) return "pelne ladownie";
            _heavy = false;   // low H2 does not end the cycle either: the port fills it up
            if (_h2 >= 0 && _h2 <= ReserveFrac()) return "malo H2 (rezerwa " + (ReserveFrac() * 100).ToString("0") + "%)";
            _okEnd = false;
            if (_st == St.Off || _st == St.Landed) return "";
            if (Working(false) < _drills.Count) return "uszkodzone wiertlo";
            if (_time - _digT > 3 && Working(true) < _drills.Count) return "wiertlo nie pracuje (prad?)";
            _okEnd = Depth >= MaxDepth;
            if (_okEnd) return "glebokosc " + MaxDepth.ToString("0") + " m";
            if (_off > 1.5 && (_drilling || (_resume && _s < _gs))) return "zjechal z osi szybu";
            return "";
        }

        void Leave(string why)
        {
            if (_cycle && !_okEnd) EndCycle(why);
            _reason = why; _status = why; _st = St.Exit; _wiggle = false;
            _progS = _s; _progT = _time; _stalls = 0;
            Drills(false);
        }

        void AutoTick(bool sec)
        {
            _coast = false;
            if (_st == St.Landed) { if (PilotKeys()) Halt("silniki wlaczone - sterujesz ty"); else TipWatch(); return; }
            if (PilotKeys()) { Halt("przejales stery - stop"); return; }
            if (!_hasGrav || (_docked && _st < St.Approach)) { Halt(_docked ? "konektor podlaczony - stop" : "brak grawitacji - stop"); return; }
            if (GyrosDead()) { Halt("brak zyroskopu - stop"); return; }
            // Hovering burns H2: land while there is still some.
            if (sec && _h2 >= 0 && _h2 < H2Land && (_st == St.Dump || _st == St.Return || _st == St.Wait || (_st == St.Side && !_landNext))
                || sec && _st == St.Wait && Spare() < 30)
            {
                ThrowOut(false); Refineries(true); _status = "malo H2 - laduje"; Aside(true);
            }
            if (sec && !_hurt && _st != St.Land)
            {
                string bad = Damage();
                if (bad.Length > 0) { Hurt(bad); if (_st != St.Exit) return; }
            }
            if (sec && (_st == St.Down || _st == St.Back))
            {
                string why = StopReason();
                if (why.Length > 0) Leave(why);
            }
            switch (_st)
            {
                case St.Down: DownTick(); break;
                case St.Back:
                    Spin(_axU, DigYaw / 2); FlyAxis(0.5);
                    if (_s > _backS || _time - _progT > 8) GoDown();
                    break;
                case St.Exit: ExitTick(); break;
                case St.Side:
                    // Flying back to a point without a brake only builds up swing: kill the speed first.
                    if (_noWay && Drift().Length() > 0.3) _goal = _p;
                    double by = BrakeYaw();
                    if (by != 0)
                    {
                        // Chasing a point without a brake only builds up swing: stop first, then on along the new heading.
                        if (_off > 8) { LandHere(); break; }
                        Spin(_up, by); Fly(Vector3D.Zero);
                        if (_pair >= 0) _goal = _p + SideDir(_sideTry - 1) * SideDist;
                        _progS = 1e9; _progT = _time;
                        if (Spare() <= 0) LandHere(true);
                        break;
                    }
                    Spin(_up, 0); FlyTo(_goal, 5);
                    if (_pair >= 0 && !PairOk(_pair))
                    {
                        if (_off > 8) LandHere(); else { _landNext = true; SideGoal(); }   // the brake is gone
                        break;
                    }
                    double spare = Spare();
                    if (_noWay || Stalled((_goal - _p).Length(), MathHelper.Clamp(spare / (5 - _sideTry), 5, 15)))
                    {
                        // Cannot get aside. Away from the shaft: land here. Above it: try the other ways as long
                        // as the H2 for the way down allows, then down into the shaft, which beats falling into it.
                        if (_off > 8 || spare <= 0) LandHere(true);
                        else if (_noWay) _status = "NIE MOGE ODLECIEC ZNAD SZYBU - przejmij stery";
                        else { _landNext = true; SideGoal(); }
                        break;
                    }
                    if ((_goal - _p).Length() < 1 && _speed < 0.5)
                    {
                        if (_landNext) LandHere();
                        else { _st = St.Dump; _dumpKg = _stoneKg; _dumpT = _time; }
                    }
                    break;
                case St.Dump:
                    if (!PairOk(0) || !PairOk(1)) { ThrowOut(false); Refineries(true); _status = _reason = "silnik boczny nie dziala"; if (_off > 8) LandHere(); else Aside(true); break; }
                    Spin(_up, 0); FlyTo(_goal, 2); DumpTick(sec); break;
                case St.Return:
                    if (_cycEnd.Length > 0) { LandHere(); _status = _reason = "koniec cyklu: " + _cycEnd; break; }   // only stone here: not down again
                    if (!PairOk(0) || !PairOk(1)) { _status = _reason = "silnik boczny nie dziala"; if (_off > 8) LandHere(); else Aside(true); break; }
                    Spin(_up, 0); FlyTo(_axP + _axU * TopHeight, 5);
                    if (Stalled((_axP + _axU * TopHeight - _p).Length())) { _status = _reason = "nie wraca nad szyb"; Aside(true); break; }
                    if (_off < 0.3 && _speed < 0.3) { _resume = true; _drilling = _lost = false; _rockS = -1e9; _clrT = _time; _status = "wracam do szybu"; GoDown(); }
                    break;
                case St.Wait:
                    Spin(_up, 0); FlyTo(_axP + _axU * TopHeight, 2);
                    for (int i = 0; i < _ctrl.Count; i++)
                        if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl && _ctrl[i].RotationIndicator.LengthSquared() > 1e-4) _arriveT = _time;
                    if (_time - _arriveT > WaitSec || !PairOk(0) || !PairOk(1)) Aside(true);
                    break;
                case St.Land: LandTick(sec); break;
                default: PortTick(sec); break;
            }
        }

        // shaft = down into the shaft below: only when there is no way aside.
        bool _landIn;
        void LandHere(bool shaft = false)
        {
            _landIn = shaft; _hop = _hold = false; _tips = 0;
            _goal = Beside ? FreeSpot(_p) : _axP;
            _st = St.Land; _stillT = -1; _landY = double.NaN; _landT = _time;
        }

        bool Beside { get { return _off > 8 || (!_landIn && PairOk(0) && PairOk(1)); } }

        // Seconds of hovering left over after going down to the bottom of the shaft (see LandTick for the speeds).
        double Spare()
        {
            if (_h2 < 0 || _h2Flow <= 0) return 999;
            double below = _gs == 0 ? Math.Max(0, _altSurface) : Math.Max(0, _minS - _gs);   // not flown through yet: slowly
            return _h2 * _h2Cap / _h2Flow - (15 + Math.Max(0, _s - _minS) / 2 + below / 0.5) * ReserveFactor;
        }

        // Horizontal speed of the drill axis: while turning, the center of mass circles around it.
        Vector3D Drift()
        {
            Vector3D v = _vel + _ang.Cross(_p - _com);
            return v - _up * Vector3D.Dot(v, _up);
        }

        // Drifting with nothing to push against it: turn until a working side thruster can brake.
        bool _coast;
        double BrakeYaw()
        {
            _coast = false;
            Vector3D h = Drift(); double n = h.Length();
            if (n < 0.3 || (PairOk(0) && PairOk(1))) return 0;
            // Side thrust while turning would only bend the path into a circle: coast, then brake.
            MatrixD m = _pit.WorldMatrix; double best = -2; Vector3D bd = Vector3D.Zero;
            for (int k = 2; k < 6; k++)
            {
                if (!Pushes(k)) continue;
                Vector3D d = k == 2 ? m.Right : k == 3 ? m.Left : k == 4 ? m.Forward : m.Backward;
                double x = -Vector3D.Dot(d, h) / n;
                if (x > best) { best = x; bd = d; }
            }
            if (best < -1.5 || best > 0.9) return 0;
            _coast = true;
            return Vector3D.Dot(_up, Vector3D.Cross(bd, -h)) >= 0 ? 0.4 : -0.4;
        }

        // No closer for this many seconds.
        bool Stalled(double dist, double sec = 15)
        {
            if (dist < _progS - 0.5) { _progS = dist; _progT = _time; }
            return _time - _progT > sec;
        }

        bool GyrosDead()
        {
            for (int i = 0; i < _gyros.Count; i++) if (!_gyros[i].Closed && _gyros[i].IsWorking) return false;
            return true;
        }

        void DownTick()
        {
            if (!_drilling)
            {
                // Above the ground, or in the shaft dug before: faster, until 5 m before the rock.
                double left, c = _run % 3 == 0 ? Clearance() : -1;
                // A place the script chose by itself: the first shaft is where the pilot wanted it.
                if (_run % 3 == 0 && _built && _cycle && _shafts > 1) { Leave("konstrukcja pod wiertlami"); return; }
                if (_resume)
                {
                    // The shaft dug before; stone may have fallen back in, so the camera has the last word.
                    if (c >= 0) { _rockS = Math.Max(_rockS, _s - c); _clrT = _time; } else if (_time - _clrT > 1.5) _lost = true;
                    left = _s - Math.Max(_minS, _rockS);
                }
                else
                {
                    if (c >= 0) { _gs = _s - c; if (_gs == 0) _gs = -1e-6; _clrT = _time; _lost = false; }
                    else if (_run % 3 == 0 && (_gs == 0 || _time - _clrT > 1.5)) _lost = true;   // no fresh reading: slowly, as in rock
                    left = _gs == 0 ? 99 : _s - _gs;
                }
                if (!_resume && (_tiltDeg > 5 || (_vel - _up * _vVert).Length() > 1))
                {
                    // Started tilted or moving: level and stop first, the shaft goes down from there.
                    Spin(_axU, 0); Fly(Vector3D.Zero);
                    _axP = _p; _gs = _minS = 0; _progT = _time; return;
                }
                if (_tiltDeg > 5 || (_gs == 0 && !_lost && !_resume)) { Spin(_axU, 0); FlyAxis(0); _progT = _time; return; }
                if (left > 5 && !_lost)
                {
                    Spin(_axU, _resume ? DigYaw : 0);
                    bool ready = !_resume || (_rockS > -1e8 && _off < 0.5 && Math.Abs(_yawRate) > DigYaw * 0.5);   // back in the shaft: bottom seen, on the axis and turning
                    FlyAxis(ready ? -MathHelper.Clamp(Math.Sqrt(left - 5), 0.3, ApproachSpeed) : 0);
                    Stuck();
                    return;
                }
                _drilling = true; AddHole();
                if (_gs == 0) _gs = _s;   // no ground reading: depth counts from here
            }
            Spin(_axU, DigYaw);
            FlyAxis(-Math.Min(DigSpeed, DigPerRad * Math.Abs(_yawRate)));
            _minS = Math.Min(_minS, _s);
            Stuck();
        }

        // No way down for 10 s: 2 m up and again, the third time is the end.
        void Stuck()
        {
            if (_s < _progS - 0.3) { _progS = _s; _progT = _time; }
            if (_s < _stuckS - 3) _tries = 0;
            if (_time - _progT > 10)
            {
                _tries++; _stuckS = _s;
                if (_tries >= 3) { Leave("utknal w skale"); return; }
                _st = St.Back; _backS = _s + 2; _progT = _time; _status = "utknal - cofam i ponawiam (" + _tries + "/3)";
            }
        }

        void ExitTick()
        {
            double left = TopHeight - _s;
            // Caught on the wall: turn slowly while climbing.
            if (_s > _progS + 0.5) { _progS = _s; _progT = _time; if (_s > _stuckS + 3) _stalls = 0; }
            else if (_time - _progT > 10)
            {
                if (++_stalls > 3) { Halt("ZAKLINOWANY W SZYBIE - stery twoje"); return; }
                _wiggle = !_wiggle; _stuckS = _s; _downT = _time + 3; _progT = _time + 3; _progS = _s;
                _status = "zaczepil o sciane - probuje (" + _stalls + "/3)";
            }
            Spin(_axU, _wiggle ? 0.3 : 0);
            FlyAxis(_time < _downT ? -0.5 : MathHelper.Clamp(left * 0.5, -1, UpSpeed));   // caught: a bit down first
            if (left > 0.7 || _speed > 0.5) return;
            if (_cycle && _found < MinOre) EndCycle("w szybie sam kamien");
            if (_dump && !_hurt && _stoneKg >= (NoPort ? 1 : 500))
            {
                string keep = KeepStone();
                if (keep.Length == 0)
                {
                    _digOn = _heavy && _stoneKg / _oreKg >= DigOnShare;
                    _status = "wyrzucam kamien"; Aside(false); return;
                }
                _reason = "kamien zostaje: " + keep;
            }
            _st = St.Wait; _arriveT = _time;
            ToPort();
        }

        // ------- damaged blocks on the HUD -------

        readonly HashSet<long> _marked = new HashSet<long>();   // switched on by this script: only these are switched off

        void LoadMarks(string[] a)
        {
            long id;
            for (int i = 1; i < a.Length; i++) if (long.TryParse(a[i], out id)) _marked.Add(id);
        }

        int _broken;
        void Marks()
        {
            bool change = false; _broken = 0;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (b.Closed || Ignored(b)) continue;
                bool bad = !b.IsFunctional || Worn(b) > 0.01, mine = _marked.Contains(b.EntityId);
                if (bad) _broken++;
                if (bad && !b.ShowOnHUD) { b.ShowOnHUD = true; _marked.Add(b.EntityId); change = true; }
                else if (!bad && mine) { b.ShowOnHUD = false; _marked.Remove(b.EntityId); change = true; }
            }
            if (change) Save();
        }

        // ------- damage since "kop": no more digging, unload, land -------

        readonly List<IMyTerminalBlock> _watch = new List<IMyTerminalBlock>();
        readonly List<double> _watchD = new List<double>();
        int _cells;
        bool _hurt = true;      // nothing to compare with before the first "kop"
        string _hurtMsg = "";

        void Watch()
        {
            _watch.Clear(); _watchD.Clear(); _hurt = false; _hurtMsg = "";
            for (int i = 0; i < _tmp.Count; i++)
                if (!_tmp[i].Closed && _tmp[i].IsFunctional) { _watch.Add(_tmp[i]); _watchD.Add(Worn(_tmp[i])); }
            _cells = Cells();
        }

        // Share of the integrity lost to damage.
        static double Worn(IMyTerminalBlock b)
        {
            var c = b.CubeGrid.GetCubeBlock(b.Position);
            return c == null || c.MaxIntegrity <= 0 ? 0 : c.CurrentDamage / c.MaxIntegrity;
        }

        // Cells taken on the own grid: the only way to see armor and conveyors go. Too big a grid: not counted.
        int Cells()
        {
            var g = Me.CubeGrid; Vector3I a = g.Min, b = g.Max, n = b - a + Vector3I.One;
            if (n.X * n.Y * n.Z > 4000) return 0;
            int c = 0;
            for (int x = a.X; x <= b.X; x++)
                for (int y = a.Y; y <= b.Y; y++)
                    for (int z = a.Z; z <= b.Z; z++) if (g.CubeExists(new Vector3I(x, y, z))) c++;
            return c;
        }

        string Damage()
        {
            for (int i = 0; i < _watch.Count; i++)
            {
                var b = _watch[i];
                if (b.Closed || !b.IsSameConstructAs(Me)) return "stracony blok";
                if (!b.IsFunctional || Worn(b) > _watchD[i] + HurtMin) return b.CustomName;
            }
            return Cells() < _cells ? "stracony blok" : "";
        }

        void Hurt(string what)
        {
            _hurt = true; _hurtMsg = "USZKODZENIE: " + what;
            EndCycle(_hurtMsg);
            bool go = AutoUnload && _hasPort;
            if (_st == St.Down || _st == St.Back) { _toPort = go; Leave(_hurtMsg); return; }
            _status = _reason = _hurtMsg;
            if (_st == St.Exit) { _toPort = go; return; }
            if (_home)
            {
                _home = false;
                if (PortNo().Length == 0) { BeginPort(); _reason = _hurtMsg; }
                else if (_off < 8 && _s > -1) Aside(true); else LandHere();
                return;
            }
            if (_st >= St.Climb || (_st == St.Side && _landNext)) return;   // already on the way to unload or land
            ThrowOut(false); Refineries(true);
            _toPort = go;
            if (!ToPort()) { if (_off > 8) LandHere(); else Aside(true); }
        }

        bool _digOn;   // back to the same shaft after throwing the stone out

        // Why the stone stays aboard; "" = throw it out.
        string KeepStone()
        {
            if (!PairOk(0) || !PairOk(1)) return "silnik boczny nie dziala";
            if (_con == null || _con.Closed || !_con.IsFunctional) return "konektor uszkodzony";
            if (_oreKg <= 0 || (!NoPort && _stoneKg / _oreKg < DumpShare)) return "jest go malo";
            if (_h2 < 0) return "";
            // Aside and throwing with the present mass, then the way to the port that much lighter.
            double light = _mass > 0 ? 1 - _cargoF * _stoneKg / _mass : 1;
            double sec = 60 + light * (AutoUnload && _hasPort ? TripSec() * (1 + ReserveFactor) / 2 + TrySec * ReserveFactor : 30);
            double cap = Math.Max(_h2Cap, 1);
            if (_h2 >= H2Land + Math.Max(0, _h2Flow * sec - Made(sec / ReserveFactor)) / cap) return "";
            // The port is out of reach with all of it anyway: lighter it may still get there, or at least lands lighter.
            if (AutoUnload && _hasPort && PortNo(true).Length > 0 && _h2 >= H2Land + _h2Flow * 90 / cap) return "";
            return "za malo H2 na wyrzucanie";
        }

        // Done here: off to the port with the cargo, if there is one and the H2 is enough.
        bool ToPort()
        {
            if (!_toPort && !(AutoUnload && _hasPort && _oreKg > (_cycle ? 1 : 1000))) { EndCycle("nic do wyladowania"); return false; }
            string no = PortNo(true), was = _reason;
            if (no.Length == 0) { BeginPort(); _reason = was; return true; }
            _toPort = false; _status = "nie lece na port: " + no; EndCycle(no);
            return false;
        }

        // SideDist away from the shaft along the nose, so the connector throws away from it.
        void Aside(bool land)
        {
            _landNext = land; _st = St.Side; _resume = false; Drills(false);
            _sideTry = 0; SideGoal();
        }

        // Next way aside: nose, tail, right, left - only where thrusters can both go and brake.
        int _sideTry;
        bool _noWay;   // none left
        int _pair = -1;   // thrusters the flight aside depends on: 0 nose/tail, 1 right/left

        void SideGoal()
        {
            _progS = 1e9; _progT = _time; _noWay = false; _pair = -1;
            _goal = _p;
            if (_off > SideDist * 0.8) return;   // already aside
            while (_sideTry < 4 && !PairOk(_sideTry / 2)) _sideTry++;
            if (_sideTry >= 4) { _noWay = true; return; }
            _pair = _sideTry / 2;
            Vector3D top = _axP + _axU * Math.Max(TopHeight, _s), dir = SideDir(_sideTry);
            _goal = top + dir * SideDist;
            _sideTry++;
            // Not over another shaft. Turned away at most 90 degrees, so stone is not thrown back over this one.
            if (PairOk(0) && PairOk(1))
                for (int i = 1; i <= 12 && HoleNear(_goal); i++)
                    _goal = top + Vector3D.TransformNormal(dir, MatrixD.CreateFromAxisAngle(_up, (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * Math.PI / 12)) * SideDist;
            else if (HoleNear(_goal)) SideGoal();
        }

        Vector3D SideDir(int n)
        {
            MatrixD m = _pit.WorldMatrix;
            Vector3D f = n == 0 ? m.Forward : n == 1 ? m.Backward : n == 2 ? m.Right : m.Left;
            return Vector3D.Normalize(f - _up * Vector3D.Dot(f, _up));
        }

        bool PairOk(int pair) { return pair == 0 ? Pushes(4) && Pushes(5) : Pushes(2) && Pushes(3); }

        bool Pushes(int k)
        {
            for (int i = 0; i < _grp[k].Count; i++) if (!_grp[k][i].Closed && _grp[k][i].IsWorking) return true;
            return false;
        }

        double _watchT = -1;   // tilt watched since; -1 = no more
        double _hopY, _hopT;
        int _tips;             // places the ship began to tip over on
        bool _hop, _hold;      // getting up to land elsewhere; standing with the thrusters running

        // Thrusters off after landing: on a bump or over a pit the ship slowly tips over. Caught early enough,
        // thrusters and gyros put it upright again.
        void TipWatch()
        {
            if (_handDump) _watchT = _time;   // the weight changes
            if (_watchT < 0) return;
            if (_tiltDeg <= TipMax)
            {
                if (_ang.Length() > 0.03) _watchT = Math.Max(_watchT, _time - TipSec + 3);   // still moving
                if (_time - _watchT > TipSec) _watchT = -1;
                return;
            }
            int tips = _tips + 1;
            Halt(""); _landIn = false; _st = St.Land; _tips = tips; _stillT = -1;
            if (_holes.Count >= 60) _holes.RemoveAt(0);
            _holes.Add(_p);                  // not here again
            _hopY = Vector3D.Dot(_p, _up); _hopT = _time;
            bool fuel = _h2 < 0 || _h2Flow <= 0 || _h2 * _h2Cap / _h2Flow > 60;
            // A lift thruster lost: no getting up with next to nothing to spare.
            _hop = tips <= TipTries && fuel && _ratio > 1.1 && PairOk(0) && PairOk(1);
            _hold = !_hop;
            _status = _hop ? "nierowno - laduje obok (" + tips + "/" + TipTries + ")" : "NIEROWNO - silniki trzymaja, przejmij stery";
        }

        void LandTick(bool sec)
        {
            if (_hold)
            {
                // Upright, touching the ground, the weight on the thrusters until the pilot comes or the H2 is gone.
                Spin(_up, 0); Fly(_up * -0.2);
                if (_h2 >= 0 && _h2 < 0.02) { Park(); _status = "NIEROWNO, koniec H2 - silniki wylaczone"; }
                return;
            }
            if (_hop)
            {
                double h = Vector3D.Dot(_p, _up) - _hopY;
                Spin(_up, 0);
                if (_time - _hopT > 30) { _hop = false; _hold = true; _status = "NIEROWNO - silniki trzymaja, przejmij stery"; return; }
                if (h < 6 || _tiltDeg > 5) { Fly(_up * (h < 6 ? 1.5 : 0)); return; }
                _hop = false; _goal = FreeSpot(_p); _landY = double.NaN; _landT = _time;
            }
            Spin(_up, BrakeYaw());
            if (_run % 3 == 0) { double c = Clearance(); if (c >= 0) _landY = Vector3D.Dot(_p, _up) - c; }
            double left = double.IsNaN(_landY) ? 0 : Vector3D.Dot(_p, _up) - _landY;
            bool beside = Beside, shaft = _off < 1 && !beside;
            if (shaft) left = Math.Max(left, _s - _minS);   // flown through before, so free even without the camera
            double v = left > 3 ? Math.Min(shaft ? 2 : 3, 0.5 + 0.2 * left) : 0.5;
            if (beside && Drift().Length() > (PairOk(0) && PairOk(1) ? 1.3 : 0.3))
            {
                _goal = _p;                              // stop first, land where it stops
                if (_time - _landT < 20) v = 0;
            }
            else if (beside && PairOk(0) && PairOk(1) && HoleNear(_goal)) _goal = FreeSpot(_p);
            Vector3D e = _goal - _p; e -= _up * Vector3D.Dot(e, _up);
            double n = e.Length();
            if (n > 2 && beside && PairOk(0) && PairOk(1) && HoleNear(_p) && _time - _landT < 45 && (_h2 < 0 || _h2 > 0.05)) v = 0;   // aside of the old shaft first
            Fly((n > 1 ? e / n : e * 0.5) - _up * v);
            // Standing still counts as landed only while it is told to go down.
            if (v <= 0 || Math.Abs(_vVert) > 0.15 || _speed > 0.4) { _stillT = -1; return; }
            if (_stillT < 0) _stillT = _time;
            if (_time - _stillT < 2) return;
            // On the ground dampeners would keep burning H2 against gravity: thrusters off.
            Park(); _watchT = _time;
            _status = "wyladowal - ruch klawiszem wlacza silniki";
        }

        void Park()
        {
            Halt(""); _st = St.Landed; _parked = true;
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].Enabled = false;
        }

        // =====================================================================
        // Stone out through the connector
        // =====================================================================

        void ThrowOut(bool on)
        {
            if (_con != null && !_con.Closed && _con.ThrowOut != on) _con.ThrowOut = on;
        }

        bool _handDump;   // argument "kamien" outside the digging: thrown out where the ship is

        bool _left;   // stone from the last digging may still be aboard
        int _calm;    // s of hovering in place

        bool NoPort { get { return !AutoUnload || !_hasPort; } }

        // Digging over, stone still aboard (the pilot took over, or landed on low H2): out with it once the ship
        // stands or hovers still, away from the shaft and from the port.
        void LeftTick()
        {
            if (_st != St.Off && _st != St.Landed) { _calm = 0; return; }
            if (_docked || _hurt) { _left = false; return; }
            bool near = _con != null && !_con.Closed && _con.Status != MyShipConnectorStatus.Unconnected || _hasPort && PortDist < 50;
            _calm = !_dump || _watchT >= 0 || _handDump || near || _kopT >= 0 || _speed > 0.4 || PilotKeys() || _off < SideDist * 0.8 ? 0 : _calm + 1;
            if (_calm < 3) return;
            if (_stoneKg < 1) { _left = false; return; }
            _handDump = true; _dumpKg = _stoneKg; _dumpT = _time; _status = "wyrzucam kamien tutaj";
        }

        void HandEnd(string why)
        {
            _handDump = _left = false; ThrowOut(false); Refineries(true);
            if (why.Length > 0) _status = why;
        }

        // The connector throws out whatever is inside: it opens only with nothing but stone in it,
        // and the refineries stand still so that none of them pushes ingots there.
        void DumpTick(bool sec)
        {
            if (_con == null || _con.Closed || !_con.IsFunctional) { DumpEnd("konektor uszkodzony"); return; }
            Refineries(false);
            if (_con.CollectAll) { ThrowOut(false); _con.CollectAll = false; return; }   // it could pull ore in while open
            var ci = _con.GetInventory(0); bool pure = true, stuck = false;
            _items.Clear(); ci.GetItems(_items);
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (IsStone(_items[i])) continue;
                pure = false;
                double was = (double)ci.CurrentVolume;
                for (int k = 0; k < _boxes.Count && (double)ci.CurrentVolume >= was; k++) if (!_boxes[k].Closed) ci.TransferItemTo(_boxes[k].GetInventory(0), _items[i], null);
                for (int k = 0; k < _drills.Count && (double)ci.CurrentVolume >= was; k++) if (!_drills[k].Closed) ci.TransferItemTo(_drills[k].GetInventory(0), _items[i], null);
                if ((double)ci.CurrentVolume >= was) stuck = true;
            }
            ThrowOut(pure);
            // No room for the ore from the connector: stone taken out of the containers makes some.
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
            if (_stoneKg < _dumpKg - 1) { _dumpKg = _stoneKg; _dumpT = _time; }
            if (_stoneKg < 1) DumpEnd("");
            else if (_time - _dumpT > 20) DumpEnd("kamien nie wylatuje");
        }

        void DumpEnd(string bad)
        {
            if (_handDump) { HandEnd(bad.Length > 0 ? bad : "kamien wyrzucony"); return; }
            ThrowOut(false); Refineries(true);
            if (bad.Length > 0) { _status = _reason = bad; if (!ToPort()) Aside(true); }
            else if (_cycEnd.Length > 0) { _status = _reason = "koniec cyklu: " + _cycEnd; if (!ToPort()) Aside(true); }
            else if (!_digOn) { _status = "kamien wyrzucony"; if (!ToPort()) Aside(true); }
            else if (_h2 >= 0 && _h2 < ReserveFrom(_minS) + _h2Flow * (30 + (TopHeight - _minS) / ApproachSpeed) / _h2Cap + 0.05)
            {
                _status = _reason = "kamien wyrzucony, za malo H2 na dalsze kopanie"; if (!ToPort()) Aside(true);   // not worth going down again
            }
            else { _st = St.Return; _progS = 1e9; _progT = _time; _status = "kamien wyrzucony - wracam kopac"; }
        }

        // Only the refineries this script stopped are started again.
        readonly List<IMyProductionBlock> _refOff = new List<IMyProductionBlock>();

        void Refineries(bool on)
        {
            if (on)
            {
                for (int i = 0; i < _refOff.Count; i++) if (!_refOff[i].Closed) _refOff[i].Enabled = true;
                _refOff.Clear(); return;
            }
            for (int i = 0; i < _refs.Count; i++) if (!_refs[i].Closed && _refs[i].Enabled) { _refs[i].Enabled = false; _refOff.Add(_refs[i]); }
        }

        // =====================================================================
        // Port: a connector of another ship, learned while connected to it ("port"). No radio.
        // The block reference outlives the disconnection, so its position stays live, also after
        // that ship has moved. After a reload the reference is gone: the saved place is used, and
        // the front camera must find the same ship standing exactly there.
        // =====================================================================

        IMyShipConnector _port;                    // live reference, null after a reload
        bool _hasPort, _seen, _undock, _dockLand, _noGas, _full, _wantGas, _again, _stock, _empty, _toPort, _kopPort;
        MatrixD _portM;                            // last known
        Vector3D _gridF, _gridU, _backP;
        Vector3D _portL, _portF, _portBox;         // own connector: place and facing in the port's axes; middle of that grid's box
        long _portGrid, _portId;
        double _ownKg = -1, _ownCargo, _cargoF = 1;   // own mass when last flying free, cargo then, real kg per kg of cargo
        double _cruise, _portT, _portBest, _seenT, _moveT, _gasT, _gasLast, _undockT, _holdT;
        int _portTry;
        Vector3D _portWas; double _portWasT;
        readonly List<IMyCargoContainer> _dst = new List<IMyCargoContainer>();
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        int _gunNo;            // next gun to fill; past the last = done
        bool _noPipe;          // there is ammo, but it does not get to this gun
        int _cut;              // guns like that
        string _ammo = "";

        bool PortLive { get { return _port != null && !_port.Closed; } }
        MatrixD PortM { get { if (PortLive) ReadPort(); return _portM; } }

        void SavePort()
        {
            if (_con == null || _con.Closed || _con.Status != MyShipConnectorStatus.Connected || _con.OtherConnector == null)
            { _status = "port: najpierw podlacz przedni konektor"; return; }
            var o = _con.OtherConnector;
            if (_hasGrav && Math.Abs(Vector3D.Dot(o.WorldMatrix.Forward, _up)) > 0.18) { _status = "port: konektor przechylony ponad 10 stopni"; return; }
            _port = o; _portId = o.EntityId; _hasPort = true;
            LearnPort();
            _status = "port zapisany: " + o.CubeGrid.CustomName + " / " + o.CustomName;
            if (_ownKg <= 0) _status = "port zapisany, ale " + DockNo();
            Save();
        }

        // The port and the grid it sits on, always read together: after a reload one is checked against the other.
        void ReadPort()
        {
            var g = _port.CubeGrid; MatrixD o = g.WorldMatrix;
            _portM = _port.WorldMatrix; _portGrid = g.EntityId; _portBox = g.WorldAABB.Center;
            _gridF = o.Forward; _gridU = o.Up;
        }

        void LearnPort()
        {
            ReadPort();
            MatrixD t = MatrixD.Transpose(_portM);
            _portL = Vector3D.TransformNormal(_con.GetPosition() - _portM.Translation, t);
            _portF = Vector3D.TransformNormal(_con.WorldMatrix.Forward, t);
        }

        // Numbers as whole micrometers: no trouble with decimal commas.
        static void Put(StringBuilder b, Vector3D v) { b.Append('|').Append((long)(v.X * 1e6)).Append('|').Append((long)(v.Y * 1e6)).Append('|').Append((long)(v.Z * 1e6)); }
        static Vector3D Get(string[] a, int i) { return new Vector3D(long.Parse(a[i]) / 1e6, long.Parse(a[i + 1]) / 1e6, long.Parse(a[i + 2]) / 1e6); }

        void LoadPort(string s)
        {
            var a = s.Split('|');
            if (a.Length != 30 && a.Length != 31) return;
            _oldLoad = a.Length == 30;
            try
            {
                _portGrid = long.Parse(a[1]); _portId = long.Parse(a[2]);
                _portM = MatrixD.CreateWorld(Get(a, 3), Get(a, 6), Get(a, 9));
                _portL = Get(a, 12); _portF = Get(a, 15); _portBox = Get(a, 18);
                _ownKg = long.Parse(a[21]); _ownCargo = long.Parse(a[22]); _cargoF = long.Parse(a[23]) / 1e6;
                _gridF = Get(a, 24); _gridU = Get(a, 27);
                _hasPort = true;
            }
            catch (Exception) { _hasPort = false; }
        }

        Vector3D Flat(Vector3D v) { v -= _up * Vector3D.Dot(v, _up); return v.LengthSquared() > 1e-6 ? Vector3D.Normalize(v) : Vector3D.Zero; }

        // Where _p has to be for the own connector to stand "back" m behind its docked place.
        Vector3D PortPoint(double back)
        {
            MatrixD m = PortM;
            return m.Translation + Vector3D.TransformNormal(_portL, m) + Flat(m.Forward) * back + (_p - _con.GetPosition());
        }

        // Turn the nose the way it pointed while docked; returns degrees still to go.
        double Face()
        {
            Vector3D want = Flat(Vector3D.TransformNormal(_portF, PortM)), cur = Flat(_con.WorldMatrix.Forward);
            double a = Math.Atan2(Vector3D.Dot(_up, Vector3D.Cross(cur, want)), Vector3D.Dot(cur, want));
            Spin(_up, MathHelper.Clamp(a * 0.8, -0.4, 0.4));
            return Math.Abs(MathHelper.ToDegrees(a));
        }

        const double TrySec = 55;   // s for one approach and the way back out of it
        double PortDist { get { return (PortM.Translation - _p).Length(); } }

        // s of flight to the port, without the final approach (ReserveSec covers that).
        double TripSec()
        {
            Vector3D e = PortM.Translation - _p;
            double a = (_p - _center).Length(), b = (_portM.Translation - _center).Length(), top = Math.Max(a, b) + PortHeight;
            return (top - a) / 6 + (e - _up * Vector3D.Dot(e, _up)).Length() / (CrossSpeed * 0.7) + 15 + (top - b) / 4 + 10;
        }

        // dug = straight from the shaft: the reserve kept while digging has already paid for the way out.
        string PortNo(bool dug = false)
        {
            if (!_hasPort) return "podlacz raz recznie i daj port";
            if (_con == null || _con.Closed || !_con.IsFunctional) return "konektor uszkodzony";
            if (!_hasGrav || _gyros.Count == 0 || GyrosDead()) return "brak grawitacji lub zyroskopu";
            if (!PairOk(0) || !PairOk(1)) return "silnik boczny nie dziala";
            if (_ratio < 1.1) return "za ciezki";
            if (PortDist > PortRange) return "port dalej niz " + (PortRange / 1000).ToString("0") + " km";
            if (Math.Abs(Vector3D.Dot(PortM.Forward, _up)) > 0.18) return "port przechylony";
            if (PortLive && _port.Status == MyShipConnectorStatus.Connected) return "port zajety";
            if (_h2 >= 0 && _h2 < H2Land + Math.Max(0, _h2Flow * (dug ? TripSec() * (1 + ReserveFactor) / 2 + TrySec * ReserveFactor : (TripSec() + ReserveSec) * ReserveFactor) - Made(TripSec())) / Math.Max(_h2Cap, 1)) return "za malo H2 na dolot";
            return "";
        }

        void StartPort()
        {
            if (_docked)
            {
                if (_st == St.Unload)
                {
                    if (_noGas) { _noGas = _full = false; _reason = ""; TopUp(); _status = "probuje tankowac"; } else _status = "juz rozladowuje";
                    return;
                }
                string bad = DockNo();
                if (bad.Length > 0) { _status = bad; return; }
                _cycle = false; _hurtMsg = ""; AssistOff(); BeginUnload(true); return;
            }
            if (!_hasPort) { _status = "nie lece: podlacz raz recznie i daj port"; return; }
            if (_st == St.Landed) { Halt("wlaczam silniki"); _kopT = _time + 1; _kopPort = true; return; }   // checked once they run
            string no = PortNo();
            if (no.Length > 0) { _status = "nie lece: " + no; return; }
            if (_st >= St.Climb && !_home) { _status = "juz pracuje: " + StName[(int)_st]; return; }
            _cycle = false; _hurtMsg = "";   // asked for by hand: unload once and stay
            if (_st == St.Down || _st == St.Back) { _toPort = true; Leave("rozladunek"); return; }
            if (_st == St.Exit) { _toPort = true; _status = "po wyjezdzie lece rozladowac"; return; }
            if (_st == St.Dump || _st == St.Side) { ThrowOut(false); Refineries(true); }
            AssistOff();
            BeginPort();
        }

        // Unloading only into the learned port, and only with the own mass known: it sets the thrust while connected.
        string DockNo()
        {
            var o = _con == null || _con.Closed || _con.Status != MyShipConnectorStatus.Connected ? null : _con.OtherConnector;
            if (o == null) return "rozladunek tylko przez przedni konektor";
            if (!_hasPort || o.EntityId != _portId) return "to nie jest zapisany port - daj port";
            if (_ownKg <= 0) return "nie znam masy statku - odlacz raz recznie i zawisnij";
            return "";
        }

        void BeginPort()
        {
            _toPort = _home = false; _portTry = 0; _reason = "";
            _cruise = Math.Max((_p - _center).Length(), (PortM.Translation - _center).Length()) + PortHeight;
            _goal = _p; _st = St.Climb; _portT = _time; _portWas = PortM.Translation; _portWasT = _time;
            _status = PortLive ? "lece na port" : "lece na zapisane miejsce portu";
        }

        // Give up on the port: away from it, then down.
        void DropPort(string why)
        {
            _status = _reason = why; EndCycle(why);
            if (_st == St.Approach) { _dockLand = true; StartBack(); }
            else if (_off < 8 && _s > -1) Aside(true);   // still above the shaft
            else LandHere();
        }

        // Straight back to a point fixed now: the port may be flying away.
        void StartBack()
        {
            _backP = PortPoint(PortBack); _st = St.BackOff; _portT = _time; _again = false;
        }

        void PortTick(bool sec)
        {
            if (_st == St.Unload) { UnloadTick(sec); return; }
            if (_docked)
            {
                // Connected: nothing below may push any more.
                string bad = DockNo();
                if (_st == St.BackOff) { Halt("konektor podlaczony - sterujesz ty"); return; }
                if (bad.Length == 0) { BeginUnload(true); return; }
                // The wrong one: nothing is handed over; let go only when the ship can fly on its own.
                string no = sec ? UndockNo() : "sprawdzam";   // once a second, right after a full measurement
                if (no.Length == 0) { _con.Disconnect(); DropPort(bad); return; }
                GyroFree();
                for (int k = 1; k < 6; k++)
                    for (int i = 0; i < _grp[k].Count; i++) if (!_grp[k][i].Closed && _grp[k][i].ThrustOverridePercentage != 0) _grp[k][i].ThrustOverridePercentage = 0;
                Carry();
                if (sec) _status = _reason = "zly konektor, nie odlaczam: " + no;
                return;
            }
            if (_home) { HomeTick(); return; }
            if (_st != St.BackOff)
            {
                if (!PairOk(0) || !PairOk(1)) { DropPort("silnik boczny nie dziala"); return; }
                if (_con == null || _con.Closed || !_con.IsFunctional) { DropPort("konektor uszkodzony"); return; }
                if (_h2 >= 0 && _h2 < H2Land) { DropPort("malo H2 - laduje"); return; }
                if (PortLive && _port.Status == MyShipConnectorStatus.Connected) { DropPort("port zajety"); return; }
                if (sec && PortLive)
                {
                    Vector3D now = PortM.Translation; double dt = _time - _portWasT;
                    bool moves = dt > 0.1 && (now - _portWas).Length() / dt > 0.3;
                    _portWas = now; _portWasT = _time;
                    if (moves) { DropPort("port sie rusza"); return; }
                }
            }
            if (_st == St.BackOff) { BackTick(); return; }
            double turn = Face(), acc = SideAcc();
            double alt = (_p - _center).Length();
            switch (_st)
            {
                case St.Climb:
                {
                    Vector3D e = _goal - _p; e -= _up * Vector3D.Dot(e, _up);
                    Fly(e * 0.5 + _up * MathHelper.Clamp((_cruise - alt) * 0.4, 0, 8));
                    if (_cruise - alt < 5) { _st = St.Cross; _portT = _time; }
                    break;
                }
                case St.Cross:
                {
                    Vector3D e = PortPoint(PortBack) - _p; e -= _up * Vector3D.Dot(e, _up);
                    double d = e.Length(), v = Math.Min(CrossSpeed, Math.Min(Math.Sqrt(0.8 * acc * d), d * 0.4));
                    Fly((d > 0.01 ? e / d * v : Vector3D.Zero) + _up * MathHelper.Clamp((_cruise - alt) * 0.4, -3, 5));
                    if (d < 1 && Drift().Length() < 0.5) { _st = St.Sink; _portT = _seenT = _time; _seen = false; }
                    break;
                }
                case St.Sink:
                {
                    // Down (or back, after a missed approach) to the point behind the port.
                    Vector3D e = PortPoint(PortBack) - _p; double dz = Vector3D.Dot(e, _up);
                    Vector3D eh = e - _up * dz; double d = eh.Length();
                    double down = Math.Min(5, Math.Sqrt(0.8 * Math.Max(0.5, (_ratio - 1) * 9.8) * Math.Abs(dz)));
                    down = Math.Min(down, Math.Abs(dz) * 0.4);
                    double c = _run % 3 == 0 ? Clearance() : -1;
                    if (c >= 0 && c < 1 && dz < -0.5) { DropPort("teren za portem za wysoko"); return; }
                    Fly((d > 0.01 ? eh / d * Math.Min(2, d * 0.5) : Vector3D.Zero) + _up * (dz < 0 ? -down : down));
                    if (e.Length() > 0.5 || _speed > 0.3 || turn > 1) { _seenT = _time; break; }
                    if (!_seen && !PortLive) { LookForPort(); break; }
                    if (_h2 >= 0 && _h2 < H2Land + _h2Flow * TrySec * ReserveFactor / Math.Max(_h2Cap, 1)) { DropPort("za malo H2 na podejscie"); return; }
                    _st = St.Approach; _portT = _seenT = _time; _portBest = 1e9; _status = "podchodze do portu";
                    break;
                }
                case St.Approach:
                {
                    if (_con.Status == MyShipConnectorStatus.Connectable && _time - _portT <= 20) { Fly(Vector3D.Zero); _con.Connect(); return; }
                    Vector3D f = Flat(PortM.Forward), e = _p - PortPoint(0);
                    double d = Vector3D.Dot(e, f); Vector3D lat = e - f * d; double ln = lat.Length();
                    if (_run % 6 == 0)
                    {
                        int seen = ScanPort();
                        if (seen == -2) { DropPort("cos stoi przed portem"); return; }   // at any distance
                        if (seen > 0 || PortLive) _seenT = _time;
                        else if (seen < 0) { DropPort("port sie ruszyl"); return; }
                        // The last metres the camera may look past it; until then it has to see the port.
                        else if (d > 8 && _time - _seenT > 4) { DropPort("kamera zgubila port"); return; }
                    }
                    if (d < _portBest - 0.3) { _portBest = d; _portT = _time; }
                    if ((ln > 0.8 && d < 10) || _time - _portT > 20)
                    {
                        if (++_portTry >= 3) { DropPort("nie trafia w port"); return; }
                        _status = "poprawiam podejscie (" + (_portTry + 1) + "/3)"; StartBack(); _again = true; return;
                    }
                    double v = d > 10 ? Math.Min(2, 0.5 + (d - 10) * 0.3) : d > -0.3 ? 0.5 : 0;
                    if (ln > 0.3 || turn > 2) v = 0;
                    Vector3D side = lat * -0.8; if (side.Length() > 1) side = Vector3D.Normalize(side);
                    Fly(f * -v + side);
                    break;
                }
            }
        }

        void BackTick()
        {
            double left = (_backP - _p).Length(), by = BrakeYaw();
            bool clear = left < PortBack - 12, broken = !PairOk(0) || !PairOk(1);
            if (clear && (broken || (_h2 >= 0 && _h2 < H2Land))) { LandHere(); return; }
            // Never down right beside the other ship: hover and call the pilot.
            if (!clear && (broken || _time - _portT > 60)) { Halt("NIE ODSUNAL SIE OD PORTU - przejmij stery"); _reason = _status; return; }
            Spin(_up, by);
            if (by != 0) Fly(Vector3D.Zero); else FlyTo(_backP, 2);
            if (left > 1 && _time - _portT < 60) return;
            if (_again && left <= 1)
            {
                _again = false; _st = St.Sink; _seenT = _portWasT = _time; _seen = false; _portWas = PortM.Translation;
                if ((PortPoint(PortBack) - _p).Length() > 3) DropPort("port sie ruszyl");
                return;
            }
            if (_again) _dockLand = true;
            if (!_dockLand) { Halt("odlaczony - sterujesz ty"); return; }
            if (_cycle)
            {
                string no = HomeNo();
                if (no.Length == 0) { StartHome(); return; }
                EndCycle(no);
            }
            LandHere();
            if (_hurtMsg.Length > 0) _status = _reason = _hurtMsg;
            else if (_cycEnd.Length > 0) _status = _reason = "koniec cyklu: " + _cycEnd;
        }

        // ------- cycle: back to the site, next shaft -------

        void EndCycle(string why)
        {
            if (!_cycle) return;
            _cycle = false; _cycEnd = why;
        }

        void AddHole()
        {
            if (HoleNear(_axP, 1)) return;
            if (_holes.Count >= 60) _holes.RemoveAt(0);
            _holes.Add(_axP);
        }

        // Closer than half a shaft + half the ship to the axis of a dug shaft.
        bool HoleNear(Vector3D p, double r = 11)
        {
            for (int i = 0; i < _holes.Count; i++)
            {
                Vector3D d = p - _holes[i]; d -= _up * Vector3D.Dot(d, _up);
                if (d.LengthSquared() < r * r) return true;
            }
            return false;
        }

        // The nearest place to land beside the shafts.
        Vector3D FreeSpot(Vector3D p)
        {
            if (!HoleNear(p) || !PairOk(0) || !PairOk(1)) return p;   // a side thruster lost: where it stops
            Vector3D f = Flat(_pit.WorldMatrix.Backward);   // the nose may point at the port
            for (int k = 1; k <= 8; k++)
                for (int a = 0; a < 12; a++)
                {
                    Vector3D q = p + Vector3D.TransformNormal(f, MatrixD.CreateFromAxisAngle(_up, a * Math.PI / 6)) * (k * 3);
                    if (!HoleNear(q, 11.5)) return q;
                }
            return p;
        }

        // Places in the row: 1 right, 1 left, 2 right, 2 left...
        Vector3D Place(int n) { return _siteP + _siteR * ((n % 2 == 1 ? 1 : -1) * ((n + 1) / 2) * ShaftStep); }

        string HomeNo()
        {
            if (_oreKg >= 1) return "nie wszystko wyladowane";
            if (_shafts >= MaxShafts) return "wykopane " + MaxShafts + " szybow";
            if (_batPct >= 0 && _batPct < 0.3) return "slaba bateria";
            if (Working(false) < _drills.Count) return "uszkodzone wiertlo";
            if (_camD == null || _camD.Closed || !_camD.IsWorking) return "brak kamery w dol";
            // There, dig a little, and back again with the usual reserve.
            double d = (_siteP - _p).Length(), sec = 2 * (PortHeight / 6 + d / (CrossSpeed * 0.7) + 25 + (PortHeight + Math.Abs((_siteP - _center).Length() - (_p - _center).Length())) / 4) + ReserveSec;
            if (_h2 >= 0 && _h2 < H2Next || _h2 >= 0 && _h2 < H2Land + 0.1 + Math.Max(0, _h2Flow * sec * ReserveFactor - Made(sec)) / Math.Max(_h2Cap, 1)) return "za malo H2 na nastepny szyb";
            return "";
        }

        void StartHome()
        {
            _home = true; _giveUp = false; _skips = 0; _reason = "";
            _cruise = Math.Max((_p - _center).Length(), (_siteP - _center).Length()) + PortHeight;
            NextPlace();
            _status = "wracam kopac szyb " + (_shafts + 1);
        }

        void NextPlace()
        {
            do _place++; while (HoleNear(Place(_place)) && _place < 60);
            _next = Place(_place); _goal = _p; _st = St.Climb; _seenT = _time;
        }

        // The drills must never start above a ship or a base: rays check what lies under them.
        int _spot, _spotBad, _skips;
        bool _giveUp;       // no place left: only landing beside the first shaft

        // Points to look at, fixed in the world: middle, under every drill, two rings the drills and the hull sweep.
        readonly List<Vector3D> _spots = new List<Vector3D>();
        void Spots()
        {
            _spots.Clear(); _spots.Add(Vector3D.Zero); _spot = _spotBad = 0;
            for (int i = 0; i < _drills.Count; i++)
            {
                if (_drills[i].Closed) continue;
                Vector3D d = _drills[i].GetPosition() - _p; _spots.Add(d - _up * Vector3D.Dot(d, _up));
            }
            Vector3D f = Flat(_pit.WorldMatrix.Forward);
            for (int i = 0; i < 16; i++) _spots.Add(Vector3D.TransformNormal(f, MatrixD.CreateFromAxisAngle(_up, i * Math.PI / 4)) * (i < 8 ? 3.5 : 7));
        }

        // 1 = rock there, -1 = something built, 0 = not seen: nothing, the own hull or a loose item in the way.
        int Ground(int i, double clear)
        {
            Vector3D cam = _camD.GetPosition(), to = _p - _up * (clear + _reach) + _spots[i];
            to = cam + (to - cam) * 1.5;
            if (!_camD.CanScan(to)) return 0;
            var h = _camD.Raycast(to);
            if (h.IsEmpty() || h.EntityId == Me.CubeGrid.EntityId || h.Type == MyDetectedEntityType.FloatingObject) return 0;
            return Rock(h) ? 1 : -1;
        }

        void SkipPlace(string why)
        {
            NextPlace();
            if (++_skips <= 4) { _status = why + " - nastepne miejsce"; return; }
            EndCycle(why); _giveUp = true; _next = FreeSpot(_siteP);
            _status = _reason = "koniec cyklu: " + why;
        }

        void HomeTick()
        {
            if (!PairOk(0) || !PairOk(1)) { DropPort("silnik boczny nie dziala"); return; }
            if (_h2 >= 0 && _h2 < H2Land) { DropPort("malo H2 - laduje"); return; }
            Spin(_up, 0);
            double alt = (_p - _center).Length();
            if (_st == St.Climb)
            {
                Vector3D c = _goal - _p; c -= _up * Vector3D.Dot(c, _up);
                Fly(c * 0.5 + _up * MathHelper.Clamp((_cruise - alt) * 0.4, 0, 8));
                if (_cruise - alt < 5) _st = St.Cross;
                return;
            }
            Vector3D e = _next - _p; e -= _up * Vector3D.Dot(e, _up);
            double d = e.Length();
            if (_st == St.Cross)
            {
                double v = Math.Min(CrossSpeed, Math.Min(Math.Sqrt(0.8 * SideAcc() * d), d * 0.4));
                Fly((d > 0.01 ? e / d * v : Vector3D.Zero) + _up * MathHelper.Clamp((_cruise - alt) * 0.4, -3, 5));
                if (d < 0.5 && Drift().Length() < 0.3) { _st = St.Sink; _seenT = _time; _landY = double.NaN; Spots(); }
                return;
            }
            if (_giveUp) { string was = _reason; _home = false; LandHere(); _status = _reason = was; return; }
            // Down to the height the first shaft was started from, but never closer than 8 m to the ground.
            if (_run % 3 == 0) { double c = Clearance(); if (c >= 0) { _landY = alt - c; _seenT = _time; } if (_built) { SkipPlace("konstrukcja w miejscu szybu"); return; } }
            double down = alt - (_next - _center).Length();
            if (!double.IsNaN(_landY)) down = Math.Min(down, alt - _landY - 8);
            bool blind = _time - _seenT > 3;
            if (_spot < _spots.Count)
            {
                if (_spotBad > 0) Spin(_up, 0.3);   // something in the way: look from another side
                double clear = alt - _landY;   // NaN until the ground is seen
                if (_time - _seenT > 5) { _home = false; EndCycle("kamera nie widzi gruntu"); LandHere(); _status = _reason = "koniec cyklu: kamera nie widzi gruntu"; return; }
                if (_run % 3 != 0 && (clear <= 35 || down <= 1) && !double.IsNaN(clear))
                {
                    int r = Ground(_spot, clear);
                    if (r > 0) { _spot++; _spotBad = 0; }
                    else if (r < 0) { SkipPlace("konstrukcja w miejscu szybu"); return; }
                    else if (++_spotBad > 40) { SkipPlace("nie widac gruntu pod wiertlami"); return; }
                }
                if (!double.IsNaN(clear)) down = Math.Min(down, clear - 30);   // wait up here
            }
            if (blind) down = Math.Min(down, 0);   // no camera: from here at drilling speed
            Fly((d > 0.01 ? e / d * Math.Min(1, d * 0.5) : Vector3D.Zero) - _up * MathHelper.Clamp(down * 0.4, 0, Math.Min(5, 1 + (_ratio - 1) * 4)));
            if (_spot < _spots.Count || down > 1 || _speed > 0.3) return;
            _st = St.Off;
            StartDig();
            if (_st == St.Off) { string no = _status; EndCycle(no); LandHere(); _status = _reason = "koniec cyklu: " + no; }
        }

        // m/s2 the weakest side thruster gives.
        double SideAcc()
        {
            double w = 1e12;
            for (int k = 2; k < 6; k++)
            {
                double c = 0;
                for (int i = 0; i < _grp[k].Count; i++) if (!_grp[k][i].Closed && _grp[k][i].IsWorking) c += _grp[k][i].MaxEffectiveThrust;
                w = Math.Min(w, c);
            }
            return _mass > 0 ? w / _mass : 0;
        }

        // Only the saved place is known: the same ship must stand there, not moved by more than 0.3 m.
        void LookForPort()
        {
            _status = "szukam portu kamera";
            if (_time - _seenT > 10) { DropPort("portu nie ma na miejscu - podlacz recznie i daj port"); return; }
            if (_run % 3 == 0 && ScanPort() > 0) _seen = true;
        }

        // 1 = the port is where it was saved, -1 = its grid was seen, but moved, -2 = something else stands before it, 0 = not seen.
        int ScanPort()
        {
            if (_camF == null || _camF.Closed || !_camF.IsWorking) return 0;
            Vector3D to = _portM.Translation; to += (to - _camF.GetPosition()) * 0.1;
            MyDetectedEntityInfo h;
            if (_camF.CanScan(to)) h = _camF.Raycast(to);
            else if (_camF.CanScan(60)) h = _camF.Raycast(60, 0, 0);   // too close to look down at it: any part of that grid will do
            else return 0;
            if (h.IsEmpty()) return 0;
            if (h.EntityId != _portGrid)
            {
                if (h.EntityId == Me.CubeGrid.EntityId || h.Type == MyDetectedEntityType.FloatingObject || !h.HitPosition.HasValue) return 0;
                // Only what is in the way: near the line the own connector flies along (level, also when the port is tilted).
                Vector3D f = Flat(_portM.Forward), o = h.HitPosition.Value - _portM.Translation - Vector3D.TransformNormal(_portL, _portM);
                double ahead = Vector3D.Dot(o, f);
                return ahead > -1.5 && (o - f * ahead).Length() < 6 ? -2 : 0;
            }
            if (h.Velocity.Length() > 0.2) return -1;
            // Where the port is now, worked out from the seen grid; a small turn moves a far end a lot.
            MatrixD t = MatrixD.Transpose(MatrixD.CreateWorld(Vector3D.Zero, _gridF, _gridU)), now = h.Orientation;
            Vector3D at = h.BoundingBox.Center + Vector3D.TransformNormal(Vector3D.TransformNormal(_portM.Translation - _portBox, t), now);
            Vector3D fw = Vector3D.TransformNormal(Vector3D.TransformNormal(_portM.Forward, t), now);
            return (at - _portM.Translation).Length() < 0.3 && Vector3D.Dot(fw, _portM.Forward) > 0.9995 ? 1 : -1;
        }

        // ------- connected -------

        void BeginUnload(bool land)
        {
            string bad = DockNo();
            if (bad.Length > 0) { Halt(bad); return; }
            var o = _con.OtherConnector;
            _dst.Clear();
            GridTerminalSystem.GetBlocksOfType(_dst, b => b.IsSameConstructAs(o) && !Ignored(b));
            _port = o;
            bool cyc = _cycle;
            Halt(""); _cycle = cyc && land;
            _st = St.Unload; _dockLand = land; _undock = _empty = _noGas = _full = _wantGas = false; _undockT = -1; _holdT = 0;
            _moveT = _gasT = _time; _gasLast = _h2; _reason = _ammo = ""; _gunNo = _cut = 0;
            Refineries(false);   // they would pull the ore back
            Stock(_h2 >= 0 && _h2 < 0.99);
            _status = "rozladowuje i tankuje";
            Measure(true); Carry();
        }

        void Stock(bool on)
        {
            _stock = on;   // off is written whatever we remember: a reload may have left the tank stockpiling
            for (int i = 0; i < _tanks.Count; i++) if (!_tanks[i].Closed && !Ignored(_tanks[i]) && _tanks[i].Stockpile != on) _tanks[i].Stockpile = on;
        }

        void UnloadTick(bool sec)
        {
            if (!_docked)
            {
                Stock(false); Refineries(true);
                if (_undockT < 0) { Halt("konektor sie rozlaczyl - sterujesz ty"); return; }
                StartBack(); _status = "odlatuje";
                return;
            }
            if (_gunNo <= _guns.Count) Rearm();   // ammo first: a few runs, no waiting for it
            else if (!_empty && _undockT < 0 && MoveOne()) { _moveT = _time; Measure(true); }
            Carry();
            if (_undockT >= 0)
            {
                if (_time < _undockT) return;
                Measure(true);
                bool gas = OwnGas();
                string no = UndockNo();
                if (no.Length == 0) { _con.Disconnect(); return; }
                _status = _reason = "nie odlaczam: " + no;
                _undockT = -1; _holdT = _time + 10; _wantGas = !gas;
                // Known to give nothing: no more Stockpile, it would only cut the thrusters off.
                if (!gas && !_noGas) TopUp();
                return;
            }
            if (_h2 < 0 || _h2 >= 0.99) _full = true;
            if (sec && _stock)
            {
                if (_h2 > _gasLast + 0.0005) { _gasLast = _h2; _gasT = _time; }
                if (_h2 >= 0.99) Stock(false);
                // A tank on Stockpile gives nothing to the own thrusters: at the first sign of trouble it is switched back.
                else if (!Lifts() || _time - _gasT > 5) { Stock(false); _noGas = true; _reason = "port nie daje H2"; }
            }
            // Hovering while the rest is unloaded drinks from the tank: top up again.
            else if (sec && !_noGas && _h2 >= 0 && _h2 < 0.9) TopUp();
            if (!_empty)
            {
                if (_oreKg < 1) { _empty = true; _status = "rozladowany"; }
                else if (_time - _moveT > 30) { _empty = true; _status = _reason = "port nie przyjmuje ladunku"; }
            }
            bool low = _noGas && _h2 >= 0 && _h2 < 0.25, dark = _batPct >= 0 && _batPct < 0.25;
            if (_wantGas && !OwnGas()) return;
            if (_gunNo <= _guns.Count) return;
            if (_time < _holdT || (!_undock && !low && !dark && !(_empty && (_full || _noGas)))) return;
            if (low) _status = _reason = "malo H2 - odlatuje"; else if (dark) _status = _reason = "slaba bateria - odlatuje";
            // Tank back to the thrusters first, a second for it to work, then let go.
            Stock(false); _undockT = _time + 1;
        }

        void TopUp() { Stock(true); _gasLast = _h2; _gasT = _time; }

        // Why the ship must not let go yet: from then on only the own tank and thrusters count.
        string UndockNo()
        {
            if (_ratio < 1.1 || !Lifts()) return "silniki nie uniosa statku";
            if (!PairOk(0) || !PairOk(1)) return "silnik boczny nie dziala";
            return OwnGas() ? "" : _noGas ? "za malo H2, dolej w porcie i daj rozladuj" : "za malo wlasnego H2";
        }

        // Own hydrogen for the way back and the landing.
        bool OwnGas() { return _h2 < 0 || (_h2Cap > 0 && _h2Flow > 0 && _h2 > 0.02 && _h2 * _h2Cap >= _h2Flow * 70 * ReserveFactor); }

        bool Lifts()
        {
            for (int i = 0; i < _grp[0].Count; i++) if (!_grp[0][i].Closed && _grp[0][i].Enabled && !_grp[0][i].IsWorking) return false;
            return true;
        }

        // The miner keeps carrying its own weight, or it would tip the ship it hangs on.
        void Carry()
        {
            float o = _ownKg > 0 && _liftMax > 0 ? (float)MathHelper.Clamp(_mass * _g.Length() / _liftMax, 0.002, 1) : 0;
            for (int i = 0; i < _grp[0].Count; i++)
                if (!_grp[0][i].Closed && Math.Abs(_grp[0][i].ThrustOverridePercentage - o) > 0.003) _grp[0][i].ThrustOverridePercentage = o;
        }

        // Guns filled up from the containers of the other ship, then from the own ones: one transfer per run.
        void Rearm()
        {
            if (_gunNo == _guns.Count)
            {
                _gunNo++;
                double n = 0; int none = 0;
                for (int i = 0; i < _guns.Count; i++)
                {
                    if (_guns[i].Closed) continue;
                    _items.Clear(); _guns[i].GetInventory(0).GetItems(_items);
                    if (_items.Count == 0) none++;
                    for (int j = 0; j < _items.Count; j++) n += (double)_items[j].Amount;
                }
                _ammo = _guns.Count == 0 ? "" : n < 1 && _cut == 0 ? "BRAK AMUNICJI W PORCIE" : "amunicja " + n.ToString("0") + " mag." + (_cut > 0 ? ", bez przenosnika: " + _cut : none > 0 ? ", puste dzialka: " + none : "");
                return;
            }
            var g = _guns[_gunNo];
            _noPipe = false;
            if (!g.Closed && (Feed(_dst, g.GetInventory(0)) || Feed(_boxes, g.GetInventory(0)))) return;
            if (_noPipe) _cut++;
            _gunNo++;
        }

        bool Feed(List<IMyCargoContainer> from, IMyInventory to)
        {
            double was = (double)to.CurrentVolume;
            for (int i = 0; i < from.Count; i++)
            {
                if (from[i].Closed) continue;
                var inv = from[i].GetInventory(0);
                _items.Clear(); inv.GetItems(_items);
                for (int j = 0; j < _items.Count; j++)
                {
                    // CanItemsBeAdded also tells whether this gun takes this ammo.
                    if (!_items[j].Type.TypeId.EndsWith("_AmmoMagazine") || !to.CanItemsBeAdded(1, _items[j].Type)) continue;
                    inv.TransferItemTo(to, _items[j], null);
                    if ((double)to.CurrentVolume > was + 1e-6) return true;
                    _noPipe = true;
                }
            }
            return false;
        }

        // One stack of ore or ingots per run.
        bool MoveOne()
        {
            for (int i = 0; i < _inv.Count; i++)
            {
                if (_inv[i].Closed || _inv[i] is IMyGasGenerator) continue;
                for (int k = 0; k < _inv[i].InventoryCount; k++)
                {
                    var inv = _inv[i].GetInventory(k);
                    _items.Clear(); inv.GetItems(_items);
                    for (int j = 0; j < _items.Count; j++)
                    {
                        string ty = _items[j].Type.TypeId;
                        if (!ty.EndsWith("_Ore") && !ty.EndsWith("_Ingot")) continue;
                        for (int b = 0; b < _dst.Count; b++)
                        {
                            if (_dst[b].Closed) continue;
                            var to = _dst[b].GetInventory(0);
                            if ((double)to.CurrentVolume > (double)to.MaxVolume * 0.995) continue;
                            if (inv.TransferItemTo(to, _items[j], null)) return true;
                        }
                    }
                }
            }
            return false;
        }

        // =====================================================================
        // Asyst (as in SunChaser): the pilot flies; when the stick is let go, the gyros slowly
        // bring the ship back level. Any mouse / roll input hands them back.
        // =====================================================================

        bool _assist, _assistHold, _avoid;
        double _assistQuiet, _avoidT;
        int _scanStep;
        Vector3D _course;
        readonly List<Vector3D> _hits = new List<Vector3D>();
        readonly List<double> _hitT = new List<double>();
        // Ray angles below (+) / above (-) the horizon: rays above find peaks higher than the ship.
        static readonly double[] ScanDeg = { 3, -4, 7, 0, 12, -10, 18, 2, 25, -18, 34, 5 };

        void AssistTick()
        {
            IMyShipController c = null;
            for (int i = 0; i < _ctrl.Count && c == null; i++) if (!_ctrl[i].Closed && _ctrl[i].IsUnderControl) c = _ctrl[i];
            bool input = c != null && (c.RotationIndicator.LengthSquared() > 1e-4 || Math.Abs(c.RollIndicator) > 0.01);
            if (AssistAvoid && !_docked && _hasGrav) Avoid(); else if (_avoid) AvoidFree();
            if (input || _docked || !_hasGrav) _assistQuiet = _time;
            if (_time - _assistQuiet < AssistDelay) { if (_assistHold) { _assistHold = false; GyroFree(); } return; }
            Spin(_up, 0, AssistRate);
            _assistHold = true;
        }

        void AssistOff()
        {
            if (!_assist) return;
            AvoidFree();
            if (_assistHold) { _assistHold = false; GyroFree(); }
            _assist = false; _status = "asyst wylaczony";
        }

        // Obstacle ahead along the flight path: climb over it, hold the height 2 s, hand the thrusters back.
        void Avoid()
        {
            Vector3D h = _vel - _up * _vVert;
            double hs = h.Length(), need = 0;
            if (hs > 10)
            {
                _course = h / hs;
                Scan();
                double rShip = Vector3D.Distance(_com, _center);
                for (int i = 0; i < _hits.Count; i++)
                {
                    Vector3D o = _hits[i] - _com;
                    double d = Vector3D.Dot(o, _course);
                    if (d <= 0 || d > hs * AssistLookSec) continue;
                    o -= _course * d + _up * Vector3D.Dot(o, _up);
                    if (o.LengthSquared() > 150 * 150) continue;   // seen before a turn: off the flight path now
                    double up = Vector3D.Distance(_hits[i], _center) + AssistClearance - rShip;
                    if (up > 0) need = Math.Max(need, up * hs / Math.Max(d, hs));
                }
            }
            if (need > 0)
            {
                if (!_avoid) _status = "asyst: teren z przodu - wznosi";
                _avoid = true; _avoidT = _time;
                LiftHold(Math.Min(need * 1.3 + 1, AssistMaxClimb));
            }
            else if (_avoid && _time - _avoidT > 2) { AvoidFree(); _status = "asyst: teren czysty"; }
            else if (_avoid) LiftHold(0);
        }

        void AvoidFree()
        {
            if (!_avoid) return;
            _avoid = false;
            for (int i = 0; i < _grp[0].Count; i++) if (!_grp[0][i].Closed) _grp[0][i].ThrustOverridePercentage = 0;
        }

        void LiftHold(double target)
        {
            if (_liftMax <= 0) return;
            double cos = Math.Max(0.7, Math.Cos(MathHelper.ToRadians(_tiltDeg)));
            float f = (float)MathHelper.Clamp(_mass * _g.Length() / _liftMax / cos + 0.05 * (target - _vVert), 0.01, 1);
            for (int i = 0; i < _grp[0].Count; i++) if (!_grp[0][i].Closed) _grp[0][i].ThrustOverridePercentage = f;
        }

        void Scan()
        {
            for (int i = _hits.Count - 1; i >= 0; i--)
                if (_time - _hitT[i] > 20 || Vector3D.Dot(_hits[i] - _com, _course) < 0) { _hits.RemoveAt(i); _hitT.RemoveAt(i); }
            if (_camF == null || _camF.Closed || !_camF.IsWorking) return;
            double a = MathHelper.ToRadians(ScanDeg[_scanStep % ScanDeg.Length]);
            Vector3D to = _camF.GetPosition() + (_course * Math.Cos(a) - _up * Math.Sin(a)) * MathHelper.Clamp(_speed * 30, 800, ScanRange);
            if (!_camF.CanScan(to)) return;
            _scanStep++;
            var hit = _camF.Raycast(to);
            if (!hit.IsEmpty() && hit.HitPosition.HasValue && hit.EntityId != Me.CubeGrid.EntityId) { _hits.Add(hit.HitPosition.Value); _hitT.Add(_time); }
        }

        // =====================================================================
        // Status text and cockpit screens
        // =====================================================================

        readonly IMyTextSurface[] _scr = new IMyTextSurface[6];

        void Screens()
        {
            for (int i = 0; i < 6; i++) _scr[i] = null;
            var p = _pit as IMyTextSurfaceProvider;
            if (!CockpitHud || p == null || Ignored(_pit)) return;
            for (int i = 0; i < 6; i++)
            {
                if (ScreenNo[i] < 0 || ScreenNo[i] >= p.SurfaceCount) continue;
                var s = p.GetSurface(ScreenNo[i]);
                s.ContentType = ContentType.SCRIPT; s.Script = ""; s.ScriptBackgroundColor = Color.Black;
                _scr[i] = s;
            }
        }

        string Title { get { return _docked && _st != St.Unload ? "PODLACZONY" : _assist && _st == St.Off ? "ASYSTA" : _home && _st == St.Cross ? "WRACA KOPAC" : _home && _st == St.Sink ? "SCHODZI NA SZYB" : StName[(int)_st]; } }

        // kg the ship may still take before digging stops
        double SpareKg { get { double g = _g.Length(); return g > 0.1 ? _liftMax / MinLiftRatio / g - _mass : 0; } }
        double HoverMin { get { return _h2 >= 0 && _h2Flow > 0 ? _h2 * _h2Cap / _h2Flow / 60 : 0; } }

        void Show()
        {
            _sb.Clear();
            _sb.Append("HydroMiner: ").Append(Title).Append('\n');
            if (_status.Length > 0) _sb.Append(_status).Append('\n');
            _sb.Append(_missing);
            _sb.Append("Masa ").Append((_mass / 1000).ToString("0")).Append(" t, udzwig x").Append(_ratio.ToString("0.00")).Append(" (stop x").Append(MinLiftRatio.ToString("0.00")).Append(")\n");
            _sb.Append("Ladownie ").Append((_fill * 100).ToString("0")).Append("%, kamien ").Append((_stoneKg / 1000).ToString("0.0")).Append(" t: ").Append(_dump ? "wyrzucam\n" : "zabieram\n");
            if (_h2 >= 0) _sb.Append("H2 ").Append((_h2 * 100).ToString("0")).Append("%, zawis ").Append(HoverMin.ToString("0.0")).Append(" min, rezerwa ").Append((ReserveFrac() * 100).ToString("0")).Append("%\n");
            if (_iceGen >= 1) _sb.Append("Lod w generatorach ").Append((_iceGen / 1000).ToString("0.0")).Append(" t = ").Append(_h2Cap > 0 ? (_iceGen * IceToH2 / _h2Cap * 100).ToString("0") : "-").Append("% zbiornika\n");
            if (_broken > 0) _sb.Append("Uszkodzone bloki: ").Append(_broken).Append(" (widac na HUD)\n");
            if (GyroByMass) _sb.Append("Zyroskopy ").Append((_gyroPow * 100).ToString("0")).Append("%, dzialka: ").Append(_guns.Count).Append('\n');
            if (_st != St.Off) _sb.Append("Szyb ").Append(Depth.ToString("0.0")).Append(" m, od osi ").Append(_off.ToString("0.00")).Append(" m\n");
            if (_docked && _ammo.Length > 0) _sb.Append(_ammo).Append('\n');
            _sb.Append("Runtime sr. ").Append(_msAvg.ToString("0.000")).Append(" ms, instr ").Append(Runtime.CurrentInstructionCount);
            _text = _sb.ToString();
            if (_scr[0] != null) HudState(_scr[0]);
            if (_scr[1] != null) HudCargo(_scr[1]);
            if (_scr[2] != null) HudFlight(_scr[2]);
            if (_scr[3] != null) HudKeys(_scr[3]);
            if (_scr[4] != null) HudFuel(_scr[4]);
            if (_scr[5] != null) HudShaft(_scr[5]);
        }

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45),
            CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125),
            CSteel = new Color(90, 130, 175), CBarBg = new Color(35, 40, 45), CRock = new Color(95, 75, 55), COrange = new Color(255, 130, 20);

        Color ModeColor()
        {
            if (_docked) return CCyan;
            switch (_st)
            {
                case St.Off: return _assist ? new Color(200, 255, 0) : CGray;
                case St.Down: return CGreen;
                case St.Landed: return CCyan;
                case St.Back: case St.Land: return COrange;
                default: return CYellow;
            }
        }

        static Color Lvl(double v, double yellow, double red) { return v <= red ? CRed : v <= yellow ? CYellow : CGreen; }
        static string Tons(double kg) { return Math.Abs(kg) < 9950 ? (kg / 1000).ToString("0.0") + " t" : (kg / 1000).ToString("0") + " t"; }

        void HudState(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, Title, ModeColor(), 3, out v, out h);
            float pad = v.Width * 0.04f, ic = h * 0.75f, y = v.Y + h / 2;
            bool bad = _missing.Length > 0;
            string msg = bad ? _missing.Split('\n')[0] : _status;
            Txt(f, s, msg, v.Center.X, y, v.Width * 0.94f, h * 0.6f, bad ? CRed : CWhite, TextAlignment.CENTER);
            // Tonnes it may still take | minutes of hover left
            y += h; float half = v.Width / 2;
            OreIcon(f, "MyObjectBuilder_Ore/Iron", v.X + pad + ic / 2, y, ic);
            Txt(f, s, SpareKg > 0 ? "+" + Tons(SpareKg) : "PELNY", v.X + pad * 1.5f + ic, y, half - ic - pad * 2, h * 0.75f, Lvl(_ratio, MinLiftRatio * 1.15, MinLiftRatio), TextAlignment.LEFT);
            Box(f, "IconHydrogen", v.X + half + pad + ic / 2, y, ic, ic, CWhite);
            Txt(f, s, _h2 < 0 ? "-" : HoverMin.ToString(HoverMin < 10 ? "0.0" : "0") + " min", v.X + half + pad * 1.5f + ic, y, half - ic - pad * 2, h * 0.75f, H2Color(), TextAlignment.LEFT);
            y += h;
            DrillIcon(f, v.X + pad + ic / 2, y, ic, _st == St.Down ? CGreen : CGray);
            Txt(f, s, _st == St.Off || _st == St.Landed ? "-" : Depth.ToString("0") + " m", v.X + pad * 1.5f + ic, y, half - ic - pad * 2, h * 0.75f, CCyan, TextAlignment.LEFT);
            OreIcon(f, "MyObjectBuilder_Ore/Stone", v.X + half + pad + ic / 2, y, ic);
            if (_dump) { Arrow(f, v.X + half + pad * 2 + ic * 1.4f, y, ic * 0.8f, COrange, Math.PI / 2); }
            else Box(f, "SquareSimple", v.X + half + pad * 2 + ic * 1.4f, y, ic * 0.5f, ic * 0.5f, CSteel);
            Txt(f, s, _dump ? "precz" : "biore", v.Right - pad, y, half - ic * 2 - pad * 3, h * 0.55f, _dump ? COrange : CGray, TextAlignment.RIGHT);
            f.Dispose();
        }

        Color H2Color() { double r = ReserveFrac(); return _h2 < 0 ? CGray : Lvl(_h2, r + 0.1, r); }

        void HudCargo(IMyTextSurface s)
        {
            RectangleF v; float h;
            double full = _liftMax / MinLiftRatio / Math.Max(_g.Length(), 0.1), load = full > 0 ? _mass / full : 0;
            var f = Frame(s, "LADUNEK " + Tons(_oreKg), CSteel, 5, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.85f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x, y = v.Y + h / 2;
            Arrow(f, ix, y, ic, CWhite, 0);   // weight against the lift
            IconBar(f, s, x, y, w, h, load, Lvl(_ratio, MinLiftRatio * 1.15, MinLiftRatio), "x" + _ratio.ToString("0.00"));
            y += h;
            CrateIcon(f, ix, y, ic);
            IconBar(f, s, x, y, w, h, _fill, Lvl(1 - _fill, 0.2, 1 - MaxFill), (_fill * 100).ToString("0") + "%");
            for (int i = 0; i < 3; i++)
            {
                y += h;
                if (i >= _kind.Count) continue;
                bool stone = _kind[i].EndsWith("_Ore/Stone");
                OreIcon(f, _kind[i], ix, y, ic);
                double sh = _oreKg > 0 ? _kindKg[i] / _oreKg : 0;
                IconBar(f, s, x, y, w, h, sh, stone ? CRock * 1.6f : CCyan, Tons(_kindKg[i]));
            }
            f.Dispose();
        }

        void HudFlight(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "LOT", CCyan, 4, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.9f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x, y = v.Y + h / 2, th = h * 0.75f;
            Arrow(f, ix, y, ic * 0.8f, CWhite, Math.PI / 2);
            Txt(f, s, _speed.ToString(_speed < 10 ? "0.0" : "0") + " m/s", x, y, w, th, CWhite, TextAlignment.LEFT);
            y += h;
            bool level = Math.Abs(_vVert) < 0.05;
            Color vc = level ? CGray : _vVert > 0 ? CGreen : _vVert < -10 ? CRed : CYellow;
            if (level) Box(f, "SquareSimple", ix, y, ic * 0.6f, ic * 0.15f, vc); else Arrow(f, ix, y, ic * 0.8f, vc, _vVert > 0 ? 0 : Math.PI);
            Txt(f, s, Math.Abs(_vVert).ToString("0.0") + " m/s", x, y, w, th, vc, TextAlignment.LEFT);
            y += h;
            Color tc = _tiltDeg > 20 ? CRed : _tiltDeg > 5 ? CYellow : CGreen;
            Box(f, "SquareSimple", ix, y, ic * 0.9f, ic * 0.14f, tc, MathHelper.ToRadians(Math.Min(_tiltDeg, 60)));
            Box(f, "Triangle", ix, y + ic * 0.25f, ic * 0.3f, ic * 0.25f, CGray);
            IconBar(f, s, x, y, w, h, _tiltDeg / 30, tc, _tiltDeg.ToString("0") + "\u00b0");
            y += h;
            Box(f, "Triangle", ix - ic * 0.18f, y, ic * 0.7f, ic * 0.6f, CCyan);
            Box(f, "Triangle", ix + ic * 0.25f, y + ic * 0.1f, ic * 0.5f, ic * 0.4f, CCyan);
            Txt(f, s, _altSurface.ToString("0") + " m", x, y, w * 0.5f, th, CCyan, TextAlignment.LEFT);
            Txt(f, s, "npm " + _altSea.ToString("0"), x + w, y, w * 0.45f, th * 0.7f, CGray, TextAlignment.RIGHT);
            f.Dispose();
        }

        void HudFuel(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "PALIWO", H2Color() == CRed ? CRed : CSteel, 3, out v, out h);
            float pad = v.Width * 0.03f, ic = h * 0.75f, ix = v.X + pad + ic / 2, x = v.X + pad * 2 + ic, w = v.Right - pad - x, y = v.Y + h / 2;
            Box(f, "IconHydrogen", ix, y, ic, ic, CWhite);
            IconBar(f, s, x, y, w, h, _h2, H2Color(), _h2 < 0 ? "-" : (_h2 * 100).ToString("0") + "%", ReserveFrac());   // tick = reserve
            y += h;
            Box(f, "IconEnergy", ix, y, ic, ic, _batNet >= 0 ? CGreen : CYellow);
            IconBar(f, s, x, y, w, h, _batPct, Lvl(_batPct, 0.4, 0.2), _batPct < 0 ? "-" : (_batPct * 100).ToString("0") + "%");
            y += h;
            bool make = false;
            for (int i = 0; i < _gens.Count; i++) if (!_gens[i].Closed && _gens[i].IsProducing) make = true;
            OreIcon(f, "MyObjectBuilder_Ore/Ice", ix, y, ic);
            Txt(f, s, Tons(_ice), x, y, w * 0.55f, h * 0.65f, _ice > 0 ? CWhite : CGray, TextAlignment.LEFT);
            if (_gens.Count > 0)
            {
                float gx = v.Right - pad - ic / 2;
                Box(f, "SquareSimple", gx, y, ic * 0.8f, ic * 0.7f, make ? CCyan : CGray);
                Box(f, "SquareSimple", gx, y, ic * 0.64f, ic * 0.54f, Color.Black);
                Box(f, "Circle", gx - ic * 0.12f, y + ic * 0.08f, ic * 0.2f, ic * 0.2f, make ? CCyan : CGray);
                Box(f, "Circle", gx + ic * 0.13f, y - ic * 0.08f, ic * 0.14f, ic * 0.14f, make ? CCyan : CGray);
            }
            f.Dispose();
        }

        // Side view of the shaft: ground, hole, the ship in it; numbers on the right.
        void HudShaft(IMyTextSurface s)
        {
            if ((_st >= St.Climb && !_home) || _docked) { HudPort(s); return; }
            RectangleF v; float h;
            var f = Frame(s, "SZYB", _st == St.Down ? CGreen : CSteel, 4, out v, out h);
            float cx = v.X + v.Width * 0.27f, hw = v.Width * 0.09f, gy = v.Y + v.Height * 0.3f, bot = v.Bottom - v.Height * 0.05f;
            Box(f, "SquareSimple", v.X + v.Width * 0.27f, (gy + v.Bottom) / 2, v.Width * 0.5f, v.Bottom - gy, CRock);
            bool on = _st != St.Off && _st != St.Landed;
            double deep = on ? Math.Max(0, _gs - _minS) : 0, scale = Math.Max(20, Math.Min(MaxDepth, Math.Max(deep * 1.4, 20)));
            float hole = (float)(deep / scale) * (bot - gy);
            if (hole > 1) Box(f, "SquareSimple", cx, gy + hole / 2, hw * 2, hole, Color.Black);
            double tip = on ? _gs - _s : 0;
            float sh = v.Height * 0.2f, ty = on ? Math.Max(v.Y + sh * 1.05f, gy + (float)(tip / scale) * (bot - gy)) : gy;
            Box(f, "SquareSimple", cx, ty - sh * 0.65f, hw * 1.5f, sh * 0.7f, CWhite);
            DrillIcon(f, cx, ty - sh * 0.16f, sh * 0.34f, _st == St.Down ? CGreen : CGray);
            float x = v.X + v.Width * 0.56f, w = v.Right - v.Width * 0.03f - x, y = v.Y + h / 2;
            Txt(f, s, on ? Depth.ToString("0.0") + " m" : "-", x, y, w, h * 0.8f, CCyan, TextAlignment.LEFT); y += h;
            Txt(f, s, _cycle ? "szyb " + _shafts : "max " + MaxDepth.ToString("0") + " m", x, y, w, h * 0.55f, CGray, TextAlignment.LEFT); y += h;
            Txt(f, s, "os " + (on ? _off.ToString("0.0") + " m" : "-"), x, y, w, h * 0.6f, !on ? CGray : _off > 1 ? CRed : _off > 0.4 ? CYellow : CGreen, TextAlignment.LEFT); y += h;
            Txt(f, s, _reason.Length > 0 ? _reason : on ? "obrot " + (Math.Abs(_yawRate) * 9.55).ToString("0") + "/min" : "kop = start", x, y, w, h * 0.6f, _reason.Length > 0 ? CYellow : CWhite, TextAlignment.LEFT);
            f.Dispose();
        }

        // Side view of the approach: the port on the left, the miner coming from the right; numbers below.
        void HudPort(IMyTextSurface s)
        {
            RectangleF v; float h;
            var f = Frame(s, "PORT", _docked ? CGreen : CYellow, 4, out v, out h);
            float bw = v.Width * 0.16f, y = v.Y + h, pad = v.Width * 0.04f;
            double d = _hasPort && _con != null && !_con.Closed && _hasGrav ? (_p - PortPoint(0)).Length() : 0;
            float gap = _docked ? 0 : (float)Math.Min(1, d / PortBack) * (v.Width - bw * 2 - pad * 2);
            Box(f, "SquareSimple", v.X + pad + bw / 2, y, bw, h * 1.1f, CSteel);
            Box(f, "SquareSimple", v.X + pad + bw * 1.5f + gap, y, bw, h * 0.7f, CWhite);
            y = v.Y + h * 2.5f;
            float ic = h * 0.75f, x = v.X + pad * 2 + ic, w = v.Right - pad - x;
            if (_docked)
            {
                CrateIcon(f, v.X + pad + ic / 2, y, ic);
                Txt(f, s, Tons(_oreKg), x, y, w * 0.5f, h * 0.75f, _oreKg < 1 ? CGreen : CWhite, TextAlignment.LEFT);
                if (_st == St.Unload && _oreKg >= 1) Arrow(f, v.Right - pad - ic / 2, y, ic * 0.8f, COrange, -Math.PI / 2);
            }
            else Txt(f, s, d < 1000 ? d.ToString(d < 100 ? "0.0" : "0") + " m" : (d / 1000).ToString("0.0") + " km", v.X + pad, y, v.Width * 0.9f, h * 0.8f, CCyan, TextAlignment.LEFT);
            Txt(f, s, _reason.Length > 0 ? _reason : _docked && !_hasPort ? "port = zapamietaj" : _docked && _ammo.Length > 0 ? _ammo : PortLive || !_hasPort ? "" : "pozycja zapisana", v.X + pad, y + h, v.Width * 0.92f, h * 0.55f, CYellow, TextAlignment.LEFT);
            f.Dispose();
        }

        static readonly string[] KeyWord = { "ASYST", "KOP", "KAMIEN", "ROZLADUJ", "PORT", "STOP" };

        void HudKeys(IMyTextSurface s)
        {
            var v = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = NewFrame(s);
            float cw = v.Width / 2, ch = v.Height / 3;
            for (int i = 0; i < 6; i++)
            {
                bool on = i == 0 ? _assist : i == 1 ? _st != St.Off && _st < St.Landed : i == 2 ? _dump : i == 3 ? _st >= St.Climb : i == 4 ? _hasPort : _st == St.Off && !_assist;
                float cx = v.X + cw * (i % 2 + 0.5f), cy = v.Y + ch * (i / 2 + 0.5f);
                Color c = i == 0 ? new Color(200, 255, 0) : i == 1 ? CGreen : i == 2 ? COrange : i == 3 ? CYellow : i == 4 ? CCyan : CWhite;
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

        // Item icons are drawn in their own colors.
        void OreIcon(MySpriteDrawFrame f, string item, float cx, float cy, float sz) { Box(f, item, cx, cy, sz, sz, Color.White); }

        // Arrow of length len around (cx, cy); rot 0 = up, clockwise.
        void Arrow(MySpriteDrawFrame f, float cx, float cy, float len, Color c, double rot)
        {
            float dx = (float)Math.Sin(rot), dy = -(float)Math.Cos(rot);
            Box(f, "SquareSimple", cx - dx * len * 0.2f, cy - dy * len * 0.2f, len * 0.26f, len * 0.6f, c, rot);
            Box(f, "Triangle", cx + dx * len * 0.25f, cy + dy * len * 0.25f, len * 0.75f, len * 0.5f, c, rot);
        }

        void DrillIcon(MySpriteDrawFrame f, float cx, float cy, float sz, Color c)
        {
            Box(f, "SquareSimple", cx, cy - sz * 0.3f, sz * 0.7f, sz * 0.3f, c);
            Box(f, "Triangle", cx, cy + sz * 0.17f, sz * 0.7f, sz * 0.6f, c, Math.PI);
            Box(f, "SquareSimple", cx, cy + sz * 0.08f, sz * 0.5f, sz * 0.07f, Color.Black, 0.35);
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
