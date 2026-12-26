using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    // Space drone with thrust in ONE direction only. It turns with the gyro and pushes with
    // the tail thrusters, orbits the enemy while two rotor guns (Custom Turret Controllers)
    // fire, docks tail first at the port OrbitDroneBase broadcasts, and blows itself up
    // when it cannot come home.
    public class Program : MyGridProgram
    {
        /// Copy code from here
        // ------- CONFIG -------
        const string Channel = "PaoloOrbitDrone";  // the same text in both scripts; change it on a public server

        // Flight
        const double MaxPush = 0.9;            // share of full thrust (the batteries just cover 100%)
        const double Cruise = 60;              // m/s, transit speed relative to the mother ship
        const double StandOff = 60;            // m in front of the port where docking starts (at least 55)
        const double DockSpeed = 0.3;          // m/s at contact
        const double AttitudeSign = -1;        // SE gyro override polarity; 1 if the drone turns away

        // Fight
        const double OrbitR = 450;             // m from the target; the turret controllers see 600 m
        const double OrbitWobble = 60;         // m, random change of the orbit radius
        const double OrbitPull = 0.6;          // share of the thrust spent on the circle; the rest is for corrections
        const double GunError = 1.5;           // deg, the turret controllers fire within this angle
        const float GunRpm = 20;               // rpm, how fast the guns may follow the target
        const double BulletSpeed = 800;        // m/s
        const double ForgetAfter = 10;         // s without seeing the target = it is gone
        const double SearchTime = 60;          // s of waiting for an enemy after "attack"
        static readonly bool ShootStations = false;  // also attack enemy stations
        const string AmmoType = "NATO_25x184mm";

        // Going home
        const double HomeCharge = 0.25;        // battery level that ends the fight
        const double ReadyCharge = 0.80;       // battery level needed to start again by itself
        const double Leash = 2000;             // m from the port: further away it turns back
        const double LeashBoom = 3000;         // m from the port: self destruct
        const double LostAfter = 20;           // s without the port's radio signal: it stops fighting and comes back
        const double GuessTime = 60;           // s without the signal: after this the port is taken as standing still

        // Self destruct
        const double SafeRange = 50;           // m from the port: closer than this it never explodes
        const float SensorRange = 50;          // m; the sensor looks for own and friendly grids and players - near them it never explodes
        const double DeadMan = 30;             // s; the warhead goes off when the script is silent this long
        const double WattPerNewton = 13.9;     // small ion thruster: 200 kW / 14.4 kN
        const double IdlePower = 0.03;         // MW used by everything except the thrusters
        // ----------------------

        enum St { Idle, Docked, Undock, Out, Attack, Home, Dock, Dead }

        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyTurretControlBlock> _ctcs = new List<IMyTurretControlBlock>();
        readonly List<IMyMotorStator> _rotors = new List<IMyMotorStator>();
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<IMyWarhead> _heads = new List<IMyWarhead>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMySensorBlock> _sens = new List<IMySensorBlock>();
        readonly List<IMyTerminalBlock> _stores = new List<IMyTerminalBlock>();
        IMyRemoteControl _rc;
        IMyShipConnector _con;
        IMyBroadcastListener _inPort, _inCmd;
        readonly MyItemType _ammo = MyItemType.MakeAmmo(AmmoType);
        readonly Random _rnd = new Random();

        // Settings that survive a recompile.
        St _st = St.Idle;
        bool _auto = true, _safe;
        Vector3D _upLocal = new Vector3D(0, 1, 0);   // drone's rotor axis when docked, in the port's frame

        // Time and messages
        double _dt, _t, _stT, _scanT = -99, _slowT = -99, _tellT = -99;
        string _why = "", _missing = "";
        int _thrAtStart, _gunsAtStart, _batsAtStart, _tries;

        // Ship state, refreshed every run
        Vector3D _p, _v, _n, _g;                     // centre of mass, velocity, nose, rotor axis
        double _mass, _force, _amax;                 // kg, N at 100%, m/s2 allowed
        double _charge, _stored, _ammoMags;          // 0-1, MWh, magazines
        int _thrOk, _gyroOk, _gunsOk;
        double _badT;
        bool _burn;

        // Port from the mother ship
        MatrixD _port;
        Vector3D _portV, _portW, _hull;
        double _hullR, _portT = -99;
        bool _hasPort;

        // Target
        long _tid;
        Vector3D _tp, _tv;
        double _tT = -99;
        string _tName = "";
        Vector3D _orbN;
        double _orbR = OrbitR, _orbK = 1, _wobT;

        public Program()
        {
            Load();
            _inPort = IGC.RegisterBroadcastListener(Channel + ".port");
            _inCmd = IGC.RegisterBroadcastListener(Channel + ".cmd");
            Scan();
            Setup();
            _thrAtStart = _thr.Count; _gunsAtStart = _guns.Count; _batsAtStart = _bats.Count;
            if (_con != null && _con.Status == MyShipConnectorStatus.Connected) Enter(St.Docked);
            else if (_st == St.Docked) Enter(St.Idle);
            else if (_st != St.Idle && _st != St.Dead) Enter(St.Home);   // recompiled in flight
            else Enter(_st);
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // Runs on every recompile: sets the blocks up, whatever the blueprint or the player left in them.
        void Setup()
        {
            for (int i = 0; i < _sens.Count; i++)
            {
                var s = _sens[i];
                s.Enabled = true;
                s.LeftExtend = s.RightExtend = s.TopExtend = s.BottomExtend = s.FrontExtend = s.BackExtend = Math.Min(SensorRange, s.MaxRange);
                s.DetectOwner = true; s.DetectFriendly = true; s.DetectNeutral = false; s.DetectEnemy = false;
                s.DetectPlayers = true; s.DetectSmallShips = true; s.DetectLargeShips = true; s.DetectStations = true;
                s.DetectSubgrids = false;          // its own gun arms are subgrids
                s.DetectAsteroids = false; s.DetectFloatingObjects = false;
                s.PlayProximitySound = false;
            }
            for (int i = 0; i < _heads.Count; i++)
            {
                var h = _heads[i];
                if (h.IsCountingDown) h.StopCountdown();
                h.IsArmed = false;                 // WarheadTick arms it again when the drone is in flight
                h.DetonationTime = (float)DeadMan;
            }
            for (int i = 0; i < _ants.Count; i++)
            {
                var a = _ants[i];
                a.Enabled = true; a.EnableBroadcasting = true;
                if (a.Radius < LeashBoom + 500) a.Radius = (float)(LeashBoom + 500);
            }
            for (int i = 0; i < _ctcs.Count; i++) { _ctcs[i].Enabled = true; Tune(_ctcs[i]); }
        }

        void Tune(IMyTurretControlBlock c)
        {
            c.TargetSmallGrids = true; c.TargetLargeGrids = true; c.TargetCharacters = true;
            c.TargetStations = ShootStations; c.TargetNeutrals = false; c.TargetFriends = false;
            c.TargetMeteors = false; c.TargetMissiles = false;
            c.Range = 600; c.AngleDeviation = (float)GunError;
        }

        // ---------- saved state ----------

        public void Save()
        {
            Storage = (int)_st + "|" + (_auto ? 1 : 0) + "|" + (_safe ? 1 : 0) + "|" + _upLocal.ToString()
                + "|" + (_hasPort ? _port.Translation + "|" + _port.Forward + "|" + _port.Up : "");
        }

        void Load()
        {
            try
            {
                var a = (Storage ?? "").Split('|');
                if (a.Length < 4) return;
                _st = (St)int.Parse(a[0]);
                _auto = a[1] == "1"; _safe = a[2] == "1";
                Vector3D u, p, f;
                if (Vector3D.TryParse(a[3], out u) && u.LengthSquared() > 0.5) _upLocal = u;
                if (a.Length >= 7 && Vector3D.TryParse(a[4], out p) && Vector3D.TryParse(a[5], out f) && Vector3D.TryParse(a[6], out u))
                {
                    _port = MatrixD.CreateWorld(p, f, u);
                    _hull = p - f * 25; _hullR = 30;
                    _hasPort = true;
                }
            }
            catch { _st = St.Idle; }
        }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            _dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _t += _dt;
            // Commands and the "too close" checks need today's position, also when the Remote Control is gone.
            _p = Ok(_rc) ? _rc.CenterOfMass : Me.CubeGrid.GetPosition();
            Listen();
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument);

            // In flight the block lists are only pruned: a lost block has to stay lost.
            if (!Flying && _t - _scanT > 10) Scan();
            if (_t - _slowT > 1) { _slowT = _t; Slow(); }

            if (_rc == null || _rc.Closed || !_rc.IsFunctional || _con == null || _thr.Count == 0)
            {
                Cut();
                if (Flying) Boom("brak Remote Control");
            }
            else
            {
                Measure();
                See();
                if (Flying) Watch();
                Step();
            }
            // Broke down next to friends and drifted away since. Does not need the Remote Control.
            if (_st == St.Dead && !_safe && _hasPort && !TooClose) Boom(_why);
            WarheadTick();
            if (_t - _tellT > 1) { _tellT = _t; Tell(); }
            Runtime.UpdateFrequency = Flying ? UpdateFrequency.Update1 : _st == St.Dead ? UpdateFrequency.Update10 : UpdateFrequency.Update100;
        }

        bool Flying { get { return _st != St.Idle && _st != St.Docked && _st != St.Dead; } }

        void Enter(St s)
        {
            _st = s; _stT = _t; _burn = false;
            if (s == St.Idle || s == St.Docked || s == St.Dead) Rest();
            if (s == St.Docked) { _tries = 0; _tid = 0; }
            if (Flying)
            {
                for (int i = 0; i < _bats.Count; i++) if (Ok(_bats[i])) _bats[i].ChargeMode = ChargeMode.Auto;
                for (int i = 0; i < _thr.Count; i++) if (Ok(_thr[i])) _thr[i].Enabled = true;
                for (int i = 0; i < _gyros.Count; i++) if (Ok(_gyros[i])) _gyros[i].Enabled = true;
                if (_rc != null && !_rc.Closed) { _rc.DampenersOverride = false; _rc.SetAutoPilotEnabled(false); }
            }
            Guns(s == St.Docked || s == St.Out || s == St.Attack || s == St.Home, s != St.Docked);
        }

        static bool Ok(IMyTerminalBlock b) { return b != null && !b.Closed && b.IsFunctional; }

        void Command(string arg)
        {
            string c = arg.Trim().ToLower();
            if (c == "attack" || c == "atak")
            {
                if (_st == St.Docked) TryLaunch("rozkaz");
                else if (!_hasPort) _why = "nie znam portu - wlacz skrypt bazy";
                else if (_st != St.Undock) { _why = "rozkaz"; Enter(St.Out); }
            }
            else if (c == "dock" || c == "port")
            {
                if (_st == St.Docked) return;
                if (!Fresh) { _why = "brak sygnalu portu - wlacz skrypt bazy i anteny"; return; }
                _why = "rozkaz"; _tries = 0;
                Enter(St.Home);
            }
            else if (c == "stop") { if (_st != St.Docked) { _why = "stop"; Enter(St.Idle); } }
            else if (c == "auto") { _auto = !_auto; _why = _auto ? "sam startuje" : "startuje tylko na rozkaz"; }
            else if (c == "safe") { _safe = !_safe; _why = _safe ? "samozniszczenie WYLACZONE" : "samozniszczenie wlaczone"; }
            else if (c == "boom")
            {
                // Refused outright: a pending order would go off the moment safe is switched back.
                if (_safe) _why = "boom odrzucony: safe wlaczone";
                else Boom("rozkaz");
            }
            else _why = "nie znam: " + c;
            Save();
        }

        void Listen()
        {
            while (_inPort.HasPendingMessage)
            {
                var m = _inPort.AcceptMessage();
                if (!(m.Data is MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double>)) continue;
                var d = (MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double>)m.Data;
                _port = d.Item1; _portV = d.Item2; _portW = d.Item3; _hull = d.Item4; _hullR = d.Item5;
                _portT = _t; _hasPort = true;
                _moved = true;
            }
            while (_inCmd.HasPendingMessage)
            {
                var s = _inCmd.AcceptMessage().Data as string;
                if (s != null) Command(s);
            }
            // Between messages the port moves on with its last known motion - for a while.
            // A long guess is worse than a fixed point: the ship may have braked.
            if (_hasPort && !_moved && _t - _portT > GuessTime) { _portV = Vector3D.Zero; _portW = Vector3D.Zero; }
            if (_hasPort && !_moved && _dt > 0)
            {
                Vector3D p = _port.Translation;
                Vector3D step = PointV(_hull) * _dt;
                double w = _portW.Length();
                if (w > 1e-5)
                {
                    MatrixD r = MatrixD.CreateFromAxisAngle(_portW / w, w * _dt);
                    _port = MatrixD.CreateWorld(p, Vector3D.TransformNormal(_port.Forward, r), Vector3D.TransformNormal(_port.Up, r));
                }
                _port.Translation = p + _portV * _dt;
                _hull += step;
            }
            _moved = false;
        }
        bool _moved;

        bool Fresh { get { return _hasPort && _t - _portT < 5; } }

        // Velocity of a point that moves with the mother ship.
        Vector3D PointV(Vector3D p) { return _portV + _portW.Cross(p - _port.Translation); }

        // ---------- blocks and measurements ----------

        void Scan()
        {
            _scanT = _t;
            _thr.Clear(); _gyros.Clear(); _bats.Clear(); _ctcs.Clear(); _rotors.Clear();
            _guns.Clear(); _heads.Clear(); _ants.Clear(); _sens.Clear(); _stores.Clear();
            _rc = null; _con = null;
            GridTerminalSystem.GetBlocks(_all);
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;      // skips the mother ship behind the connector
                if (b is IMyThrust) _thr.Add((IMyThrust)b);
                else if (b is IMyGyro) _gyros.Add((IMyGyro)b);
                else if (b is IMyBatteryBlock) _bats.Add((IMyBatteryBlock)b);
                else if (b is IMyTurretControlBlock) _ctcs.Add((IMyTurretControlBlock)b);
                else if (b is IMyMotorStator) _rotors.Add((IMyMotorStator)b);
                else if (b is IMyWarhead) _heads.Add((IMyWarhead)b);
                else if (b is IMyRadioAntenna) _ants.Add((IMyRadioAntenna)b);
                else if (b is IMySensorBlock) _sens.Add((IMySensorBlock)b);
                else if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                else if (b is IMyShipConnector) _con = (IMyShipConnector)b;
                else if (b is IMyUserControllableGun) { _guns.Add((IMyUserControllableGun)b); _stores.Add(b); }
                else if (b is IMyCargoContainer) _stores.Add(b);
            }
            if (_thr.Count > _thrAtStart) _thrAtStart = _thr.Count;      // repaired in the port
            if (_guns.Count > _gunsAtStart) _gunsAtStart = _guns.Count;
            if (_bats.Count > _batsAtStart) _batsAtStart = _bats.Count;
            _missing = (_rc == null ? "Remote Control, " : "") + (_con == null ? "connector, " : "") + (_thr.Count == 0 ? "silniki, " : "")
                + (_gyros.Count == 0 ? "gyro, " : "") + (_bats.Count == 0 ? "bateria, " : "") + (_ctcs.Count == 0 ? "CTC, " : "")
                + (_heads.Count == 0 ? "glowica, " : "") + (_ants.Count == 0 ? "antena, " : "");
        }

        // Once a second: things that change slowly.
        void Slow()
        {
            double max = 0; _stored = 0;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i])) { _stored += _bats[i].CurrentStoredPower; max += _bats[i].MaxStoredPower; }
            _charge = max > 0 ? _stored / max : 0;
            _ammoMags = 0; _gunsOk = 0;
            for (int i = 0; i < _guns.Count; i++) if (Ok(_guns[i])) _gunsOk++;
            for (int i = 0; i < _stores.Count; i++)
                if (Ok(_stores[i]) && _stores[i].HasInventory) _ammoMags += (double)_stores[i].GetInventory(0).GetItemAmount(_ammo);
            if (_rc != null && !_rc.Closed) _mass = _rc.CalculateShipMass().PhysicalMass;
            if (_st == St.Docked) Charge();
        }

        void Measure()
        {
            _p = _rc.CenterOfMass;
            _v = _rc.GetShipVelocities().LinearVelocity;
            _force = 0; _thrOk = 0; _gyroOk = 0;
            for (int i = 0; i < _thr.Count; i++)
                if (Ok(_thr[i])) { _thrOk++; _force += _thr[i].MaxEffectiveThrust; _n = _thr[i].WorldMatrix.Backward; }
            for (int i = 0; i < _gyros.Count; i++) if (Ok(_gyros[i])) _gyroOk++;
            _g = _rc.WorldMatrix.Up;
            for (int i = 0; i < _rotors.Count; i++) if (Ok(_rotors[i])) { _g = _rotors[i].WorldMatrix.Up; break; }
            int bats = 0;
            for (int i = 0; i < _bats.Count; i++) if (Ok(_bats[i])) bats++;
            // A lost battery takes its share of the power with it; one thruster of two needs only half.
            double power = _batsAtStart > 0 ? (double)bats / _batsAtStart : 1, need = _thrAtStart > 0 ? (double)_thrOk / _thrAtStart : 1;
            _cap = MaxPush * Math.Min(1, need > 0 ? power / need : 1);
            _amax = _mass > 0 ? _force * _cap / _mass : 0;
        }
        double _cap;

        void See()
        {
            MyDetectedEntityInfo best = new MyDetectedEntityInfo();
            bool any = false;
            for (int i = 0; i < _ctcs.Count; i++)
            {
                if (!Ok(_ctcs[i]) || !_ctcs[i].AIEnabled || !_ctcs[i].HasTarget) continue;
                var e = _ctcs[i].GetTargetedEntity();
                if (e.IsEmpty()) continue;
                if (!any || e.EntityId == _tid) best = e;
                any = true;
            }
            if (any)
            {
                _tid = best.EntityId; _tp = best.Position; _tv = best.Velocity; _tT = _t; _tName = best.Name;
            }
            else if (_tid != 0)
            {
                _tp += _tv * _dt;
                if (_t - _tT > ForgetAfter) _tid = 0;
            }
        }

        // ---------- when to give up ----------

        // The sensor sees an own or friendly grid or player. It does not need the radio.
        bool FriendNear
        {
            get
            {
                for (int i = 0; i < _sens.Count; i++) if (Ok(_sens[i]) && _sens[i].IsActive) return true;
                return false;
            }
        }

        // Too close to the mother ship or to friends to explode.
        bool TooClose { get { return (_hasPort && PortDist < SafeRange + 5) || FriendNear; } }

        double PortDist { get { return _hasPort ? Vector3D.Distance(_p, _port.Translation) : 0; } }

        // MWh needed to stop, fly back and dock.
        double HomeEnergy()
        {
            double d = PortDist, u = (_v - _portV).Length();
            double dv = u + 2 * Math.Min(Cruise, 10 + d * 0.2) + 20;
            double sec = d / Cruise * 1.3 + 120;
            return (dv * _mass * WattPerNewton / 1e6 + IdlePower * sec) / 3600;
        }

        void Watch()
        {
            string bad = null;
            if (_gyroOk == 0) bad = "gyro zniszczone";
            else if (_thrOk == 0) bad = "silniki zniszczone";
            else if (!Ok(_con)) bad = "connector zniszczony";
            else if (_stored < HomeEnergy() * 1.2) bad = "za malo pradu na powrot";
            else if (Fresh && PortDist > LeashBoom) bad = "za daleko od portu";   // only against a port it really hears
            if (bad == null) { _badT = 0; }
            else
            {
                _badT += _dt;
                if (_badT > 1) { Boom(bad); return; }
            }
            if (_st != St.Out && _st != St.Attack) return;
            string home = null;
            if (_charge < HomeCharge || _stored < HomeEnergy() * 2) home = "malo pradu";
            else if (_ammoMags < 1) home = "brak amunicji";
            else if (_thrOk < _thrAtStart) home = "uszkodzony silnik";
            else if (_gunsOk == 0) home = "brak dzialek";
            else if (_hasPort && PortDist > Leash) home = "za daleko";
            else if (_t - _portT > LostAfter) home = "brak sygnalu portu";
            if (home != null) { _why = home; Enter(St.Home); }
        }

        void Boom(string why)
        {
            _why = why;
            if (_safe || TooClose || (!_hasPort && why != "rozkaz") || _st == St.Docked)
            {
                // Too close to the mother ship or to friends: go quiet and wait. Drifting away re-triggers it (see Step).
                if (_st != St.Dead && _st != St.Docked) Enter(St.Dead);
                return;
            }
            if (_st != St.Dead) Enter(St.Dead);
            for (int i = 0; i < _heads.Count; i++)
                if (Ok(_heads[i])) { _heads[i].IsArmed = true; _heads[i].Detonate(); }
        }

        // Dead man's switch: the warhead counts down all the time in flight and the script keeps
        // pushing the time back. No script, no power = it goes off by itself.
        double _headT = -99;
        void WarheadTick()
        {
            bool on = Flying && !_safe && _hasPort && !TooClose;
            if (on && _t - _headT < 1) return;
            _headT = _t;
            for (int i = 0; i < _heads.Count; i++)
            {
                var h = _heads[i];
                if (!Ok(h)) continue;
                if (on)
                {
                    h.DetonationTime = (float)DeadMan;
                    if (!h.IsArmed) h.IsArmed = true;
                    if (!h.IsCountingDown) h.StartCountdown();
                }
                else
                {
                    if (h.IsCountingDown) h.StopCountdown();
                    if (h.IsArmed) h.IsArmed = false;
                }
            }
        }

        // ---------- states ----------

        void Step()
        {
            double age = _t - _stT;
            switch (_st)
            {
                case St.Idle:
                    if (_con.Status == MyShipConnectorStatus.Connected) Enter(St.Docked);
                    break;

                case St.Docked:
                    if (_con.Status != MyShipConnectorStatus.Connected) { _why = "odpiety recznie"; Enter(St.Idle); break; }
                    if (_auto && _tid != 0 && _charge >= ReadyCharge) TryLaunch("wrog: " + _tName);
                    break;

                case St.Undock:
                    if (_con.Status == MyShipConnectorStatus.Connected) { _con.Disconnect(); break; }
                    // Straight out, gently: the flames point at the port.
                    Aim(_port.Forward, Vector3D.Zero);
                    Push(Along() < 3 ? _port.Forward * 0.4 : _port.Forward * 1.5);
                    if (Along() > 25) Enter(St.Out);
                    break;

                case St.Out:
                    if (_tid != 0 && Vector3D.Distance(_p, _hull) > _hullR + 20) { NewOrbit(); Enter(St.Attack); break; }
                    GoTo(StandPoint());
                    if (age > SearchTime && _tid == 0) { _why = "brak celu"; Enter(St.Home); }
                    break;

                case St.Attack:
                    if (_tid == 0) { _why = "cel zniknal"; Enter(St.Out); break; }
                    Orbit();
                    break;

                case St.Home:
                    // Lost its target earlier but is still fit: a new one is worth turning round for.
                    if (_tid != 0 && (_why == "brak celu") && _charge > HomeCharge + 0.1 && _ammoMags >= 1) { NewOrbit(); Enter(St.Attack); break; }
                    Guns(PortDist > SafeRange * 2, true);
                    Vector3D q = StandPoint();
                    GoTo(q);
                    if (Vector3D.Distance(_p, q) < 4 && (_v - PointV(q)).Length() < 0.7)
                    {
                        if (Fresh) { PickRoll(); Enter(St.Dock); }
                        else _why = "czekam na sygnal portu";
                    }
                    break;

                case St.Dock:
                    DockStep();
                    break;

                case St.Dead:
                    break;
            }
        }

        void TryLaunch(string why)
        {
            if (_missing.Length > 0) { _why = "brakuje: " + _missing; return; }
            if (!Fresh) { _why = "brak sygnalu portu"; return; }
            if (_ammoMags < 1) { _why = "brak amunicji"; return; }
            // Would turn back at once and start again, over and over.
            if (_thrOk < _thrAtStart) { _why = "uszkodzony silnik: napraw albo Recompile"; return; }
            if (_gunsOk == 0) { _why = "brak dzialek"; return; }
            if (_charge < HomeCharge + 0.15) { _why = "bateria sie laduje"; return; }
            _why = why;
            PickRoll();
            Enter(St.Undock);
        }

        // Metres in front of the port.
        double Along() { return Vector3D.Dot(_p - _port.Translation, _port.Forward); }

        // Far enough in front of the port to be clear of the hull's sphere.
        Vector3D StandPoint()
        {
            Vector3D f = _port.Forward, o = _port.Translation - _hull;
            double r = _hullR + 25, b = Vector3D.Dot(o, f), c = o.LengthSquared() - r * r, s = b * b - c;
            double d = s > 0 ? -b + Math.Sqrt(s) : 0;
            return _port.Translation + f * Math.Max(StandOff, d);
        }

        // Any roll fits the round connector: take the one closest to the current attitude.
        void PickRoll()
        {
            Vector3D u = Perp(_g, _port.Forward);
            _upLocal = Vector3D.TransformNormal(u, MatrixD.Transpose(_port));
        }

        void DockStep()
        {
            if (_con.Status == MyShipConnectorStatus.Connected) { _why = "w porcie"; Enter(St.Docked); Save(); return; }
            if (_con.Status == MyShipConnectorStatus.Connectable) { Cut(); _con.Connect(); return; }
            if (_t - _portT > 3) { _why = "zgubiony sygnal portu"; Enter(St.Home); return; }

            Vector3D f = _port.Forward, up = Perp(Vector3D.TransformNormal(_upLocal, _port), f);
            // Where the centre of mass has to be for the two connectors to meet.
            Vector3D c = _con.GetPosition() + _con.WorldMatrix.Forward * 0.335 - _p, side = _n.Cross(_g);
            Vector3D goal = _port.Translation
                - (f * Vector3D.Dot(c, _n) + up * Vector3D.Dot(c, _g) + f.Cross(up) * Vector3D.Dot(c, side));
            Vector3D x = _p - goal, u = _v - PointV(goal);
            double d = Vector3D.Dot(x, f), uf = Vector3D.Dot(u, f);
            Vector3D lat = x - f * d, ul = u - f * uf;

            if (_back)
            {
                Aim(f, up);
                Push(uf < 3 ? f * 0.6 : Vector3D.Zero);
                if (d > 25) { _back = false; Enter(St.Home); }
                return;
            }

            const double brake = 0.08;       // m/s2, planned slow-down
            double want = Math.Min(5, Math.Sqrt(DockSpeed * DockSpeed + 2 * brake * Math.Max(0, d - 0.5)));

            if (d > 18)
            {
                // Far out there is room to turn and push in any direction.
                Vector3D vs = lat * -0.25; double vl = vs.Length();
                if (vl > 1) vs /= vl;
                Fly(-f * want + vs - u, Vector3D.Zero, f, up, 0.15, 0.02, 0.8);
            }
            else
            {
                // Close in the tail stays towards the port. Every push also brakes,
                // so sideways corrections are paid for with the approach speed.
                Vector3D al = (lat * -0.3 - ul) / 0.8;
                double af = Math.Max(0, (-want - uf) / 0.7 + brake), l = al.Length();
                if (-uf < 0.25) { af = 0; al = Vector3D.Zero; }
                else if (l > 0.01)
                {
                    af = Math.Max(af, Math.Min(l / Tilt, 0.4));
                    if (l > af * Tilt) al *= af * Tilt / l;
                }
                Vector3D a = f * af + al;
                bool cut = d < 1;                      // coast the last metre with cold thrusters
                Aim(cut || a.Length() < 0.01 ? f : Vector3D.Normalize(a), up);
                Push(cut ? Vector3D.Zero : a);
                double off = lat.Length();
                bool miss = off > 0.35 + 0.05 * d || uf > -0.1 || d < -0.4 || _t - _stT > 180;
                _missT = miss ? _missT + _dt : 0;
                if (_missT > (d < 1 ? 5 : 1))
                {
                    _missT = 0; _back = true; _tries++;
                    _why = "poprawiam podejscie nr " + (_tries + 1);
                }
            }
        }
        const double Tilt = 0.45;      // tan of the largest lean close to the port
        double _missT;
        bool _back;

        void NewOrbit()
        {
            Vector3D r = _p - _tp, u = _v - _tv;
            _orbN = r.Cross(u);
            _orbN = Perp(_orbN.Length() > 1 ? Vector3D.Normalize(_orbN) : _g, Vector3D.Normalize(r));
            _wobT = 0;
        }

        void Orbit()
        {
            Vector3D r = _p - _tp; double R = r.Length();
            if (R < 1) return;
            r /= R;
            _wobT -= _dt;
            if (_wobT <= 0)
            {
                // An even circle is easy to lead: change radius, speed and plane at random.
                _wobT = 4 + _rnd.NextDouble() * 4;
                _orbR = OrbitR + (_rnd.NextDouble() * 2 - 1) * OrbitWobble;
                _orbK = 0.8 + _rnd.NextDouble() * 0.3;
                _orbN = Vector3D.TransformNormal(_orbN, MatrixD.CreateFromAxisAngle(r, (_rnd.NextDouble() - 0.5) * 0.7));
            }
            _orbN = Perp(_orbN, r);
            double speed = Math.Sqrt(OrbitPull * _amax * OrbitR) * _orbK;
            Vector3D rel = _orbN.Cross(r) * speed - r * MathHelper.Clamp((R - _orbR) * 0.2, -25, 25);
            Vector3D want = _tv + rel;
            Vector3D dodge = Avoid(want, want.Length() * 12);
            Vector3D a = (dodge - _v) / 1.5 - r * (speed * speed / R);
            if (R > 2 * OrbitR) a = (dodge - _v) / 1.5;
            _burn = true;
            Vector3D nose, axis;
            GunFrame(a, out nose, out axis);
            Aim(nose, axis);
            Push(a);
        }

        // The guns swing in one plane only (across the rotor axis), so the drone rolls until
        // the aim point lies in that plane. Returns the nose direction and the rotor axis.
        void GunFrame(Vector3D a, out Vector3D nose, out Vector3D axis)
        {
            nose = a.LengthSquared() > 1e-6 ? Vector3D.Normalize(a) : _n;
            axis = Vector3D.Zero;
            if (_tid == 0) return;
            Vector3D r = _tp - _p, rv = _tv - _v;
            Vector3D aim = Vector3D.Normalize(r + rv * (r.Length() / BulletSpeed));
            Vector3D x = nose.Cross(aim);
            if (x.Length() > 0.14)
            {
                axis = Vector3D.Normalize(x);
                if (Vector3D.Dot(axis, _g) < 0) axis = -axis;
            }
            else
            {
                axis = Perp(_g, aim);
                nose = Perp(nose, axis);
            }
        }

        // ---------- flying ----------

        void GoTo(Vector3D p)
        {
            Vector3D e = p - _p, base_ = PointV(p), u = _v - base_;
            double d = e.Length(), a = 0.5 * _amax;
            const double lag = 2.5;       // s to turn round before braking
            double sp = Math.Min(Cruise, -a * lag + Math.Sqrt(a * a * lag * lag + 2 * a * d));
            Vector3D want = d > 0.01 ? e / d * sp : Vector3D.Zero;
            want = Avoid(want + base_, d) - base_;
            // Coasting towards the goal: be ready to brake.
            Vector3D rest = u.Length() > 3 && u.Length() > sp * 0.7 ? -Vector3D.Normalize(u) : _n;
            double hi = 0.2 + 0.03 * u.Length();
            Fly(want - u, Vector3D.Zero, rest, Vector3D.Zero, hi, hi * 0.15, 0.6);
        }

        // Turns a wanted velocity aside when it leads through the mother ship.
        Vector3D Avoid(Vector3D vel, double ahead)
        {
            if (!_hasPort) return vel;
            Vector3D bv = PointV(_hull), w = vel - bv, q = _p - _hull;
            double R = _hullR + 20, dist = q.Length(), s = w.Length();
            if (dist < 1 || s < 0.01) return vel;
            Vector3D qn = q / dist, wn = w / s;
            if (dist < R - 5)
            {
                // Inside the sphere (built or docked next to the hull): straight out first,
                // unless the way is already outwards.
                return Vector3D.Dot(qn, wn) > 0.3 ? vel : bv + qn * 8;
            }
            double along = -Vector3D.Dot(q, wn);
            if (along <= 0 || along > ahead) return vel;
            Vector3D miss = q + wn * along;
            if (miss.Length() >= R) return vel;
            Vector3D m = miss.Length() > 0.5 ? miss : Vector3D.CalculatePerpendicularVector(qn);
            m = Perp(m, qn);
            double sin = Math.Min(1, R / dist), cos = Math.Sqrt(1 - sin * sin);
            Vector3D t = m * sin - qn * cos;
            double slow = dist < 3 * R ? Math.Min(s, Math.Max(8, Math.Sqrt(0.5 * _amax * R))) : s;
            return bv + t * slow;
        }

        // Works off a velocity error with separate burns; coasts with the nose at rest between them.
        void Fly(Vector3D dv, Vector3D extra, Vector3D rest, Vector3D axis, double hi, double lo, double tau)
        {
            double e = dv.Length();
            if (e > hi) _burn = true; else if (e < lo) _burn = false;
            Vector3D a = _burn ? dv / tau + extra : Vector3D.Zero, nose = _burn ? Vector3D.Normalize(a) : rest;
            if (axis == Vector3D.Zero && _tid != 0) GunFrame(nose, out nose, out axis);   // keep shooting on the way
            Aim(nose, axis);
            Push(a);
        }

        // Thrust for acceleration a. Pushes only when the nose already points that way.
        void Push(Vector3D a)
        {
            double l = a.Length(), o = 0;
            if (l > 1e-4 && _force > 0)
            {
                double cos = Vector3D.Dot(a / l, _n);
                // A small burn has to point well, a big one may start while still turning.
                if (cos > (l > 1 ? 0.94 : 0.985)) o = MathHelper.Clamp(l * _mass / _force * cos, 0, _cap);
            }
            for (int i = 0; i < _thr.Count; i++) if (Ok(_thr[i])) _thr[i].ThrustOverridePercentage = (float)o;
        }

        // Turns the nose to dir and, when given, the rotor axis to axis.
        void Aim(Vector3D dir, Vector3D axis)
        {
            Vector3D x = _n.Cross(dir); double s = x.Length(), c = Vector3D.Dot(_n, dir);
            double ang = Math.Atan2(s, c);
            Vector3D w = s > 1e-6 ? x / s * Rate(ang) : c < 0 ? _g * Rate(Math.PI) : Vector3D.Zero;
            if (axis != Vector3D.Zero && ang < 0.8)
            {
                Vector3D p = Perp(axis, _n);
                w += _n * Rate(Math.Atan2(Vector3D.Dot(_g.Cross(p), _n), Vector3D.Dot(_g, p)));
            }
            w *= AttitudeSign;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ok(g)) continue;
                Vector3D l = Vector3D.TransformNormal(w, MatrixD.Transpose(g.WorldMatrix));
                g.Pitch = (float)l.X; g.Yaw = (float)l.Y; g.Roll = (float)l.Z;
                g.GyroOverride = true;
            }
        }

        static double Rate(double ang) { return MathHelper.Clamp(ang * 4, -2, 2); }

        // v without its part along unit, normalised.
        static Vector3D Perp(Vector3D v, Vector3D unit)
        {
            Vector3D r = v - unit * Vector3D.Dot(v, unit);
            return r.LengthSquared() > 1e-8 ? Vector3D.Normalize(r) : Vector3D.CalculatePerpendicularVector(unit);
        }

        void Cut() { for (int i = 0; i < _thr.Count; i++) if (Ok(_thr[i])) _thr[i].ThrustOverridePercentage = 0; }

        // Everything off and free: parked, waiting or broken.
        void Rest()
        {
            Cut();
            _back = false; _missT = 0;
            for (int i = 0; i < _thr.Count; i++) if (Ok(_thr[i])) _thr[i].Enabled = false;
            for (int i = 0; i < _gyros.Count; i++)
                if (Ok(_gyros[i]))
                {
                    var g = _gyros[i];
                    g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false;
                    g.Enabled = _st != St.Docked;      // a docked gyro would steer the mother ship
                }
        }

        // ---------- guns and batteries ----------

        // look: the turret controllers search for enemies. swing: they may turn the guns and fire.
        void Guns(bool look, bool swing)
        {
            for (int i = 0; i < _ctcs.Count; i++)
            {
                var c = _ctcs[i];
                if (!Ok(c)) continue;
                if (look && !c.AIEnabled) Tune(c);
                float rpm = swing ? GunRpm : 0;
                if (Math.Abs(c.VelocityMultiplierAzimuthRpm - rpm) > 0.01f) c.VelocityMultiplierAzimuthRpm = rpm;
                if (c.AIEnabled != look) c.AIEnabled = look;
            }
            bool fire = look && swing;
            for (int i = 0; i < _guns.Count; i++) if (Ok(_guns[i]) && _guns[i].Enabled != fire) _guns[i].Enabled = fire;
            if (look) return;
            // Barrels forward: turned back they would stick out behind the connector.
            for (int i = 0; i < _rotors.Count; i++)
                if (Ok(_rotors[i])) _rotors[i].TargetVelocityRad = MathHelper.Clamp(-MathHelper.WrapAngle(_rotors[i].Angle) * 2, -1.5f, 1.5f);
        }

        // One battery at a time on Recharge: the other keeps the drone alive when the ship has no power.
        void Charge()
        {
            int low = -1;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i]) && (low < 0 || Level(_bats[i]) < Level(_bats[low]) - (_bats[low].ChargeMode == ChargeMode.Recharge ? 0.05 : 0))) low = i;
            for (int i = 0; i < _bats.Count; i++)
            {
                if (!Ok(_bats[i])) continue;
                var m = i == low && _bats.Count > 1 && Level(_bats[i]) < 0.99 ? ChargeMode.Recharge : ChargeMode.Auto;
                if (_bats[i].ChargeMode != m) _bats[i].ChargeMode = m;
            }
        }

        static double Level(IMyBatteryBlock b) { return b.MaxStoredPower > 0 ? b.CurrentStoredPower / b.MaxStoredPower : 0; }

        // ---------- status ----------

        static readonly string[] Names = { "CZEKA", "W PORCIE", "ODPINA", "SZUKA", "WALKA", "WRACA", "DOKUJE", "AWARIA" };

        void Tell()
        {
            if (_st == St.Dock || _st == St.Undock) Guns(false, true);
            var sb = new StringBuilder();
            sb.Append(Names[(int)_st]);
            if (_why.Length > 0) sb.Append(" (").Append(_why).Append(')');
            sb.Append("\nBateria ").Append((_charge * 100).ToString("0")).Append("%  amunicja ").Append(_ammoMags.ToString("0"));
            if (_hasPort && _rc != null) sb.Append("\nDo portu ").Append(PortDist.ToString("0")).Append(" m").Append(Fresh ? "" : "  BRAK SYGNALU");
            if (_tid != 0) sb.Append("\nCel ").Append(_tName).Append(' ').Append(Vector3D.Distance(_p, _tp).ToString("0")).Append(" m");
            sb.Append("\nStart sam: ").Append(_auto ? "tak" : "nie").Append("  Samozniszczenie: ").Append(_safe ? "NIE" : "tak");
            if (_missing.Length > 0) sb.Append("\nBRAKUJE: ").Append(_missing);
            if (_sens.Count == 0) sb.Append("\nBez czujnika: przy swoich chroni tylko odleglosc od portu");
            else if (Flying && FriendNear) sb.Append("\nSwoi w poblizu: nie wybuchnie");
            string s = sb.ToString();
            IGC.SendBroadcastMessage(Channel + ".stan", (Flying ? "1" : "0") + s);
            for (int i = 0; i < _ants.Count; i++) if (Ok(_ants[i])) _ants[i].HudText = Names[(int)_st] + (_st == St.Dead ? ": " + _why : "");
            Echo("ORBIT DRONE\n" + s);
            Echo("\nKomendy: dock attack stop auto safe boom");
            Echo("Czas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount);
        }
        //Copy to here
    }
}
