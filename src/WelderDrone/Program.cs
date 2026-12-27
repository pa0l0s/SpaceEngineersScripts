using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    // Space welder drone with thrust in all six directions. Stage 1: leaves the port of the
    // mother ship (StartShip broadcasts it), waits outside and docks tail first by itself.
    public class Program : MyGridProgram
    {
        /// Copy code from here
        // ------- CONFIG -------
        const string Channel = "PaoloWelder";  // the same text in all scripts of the drone; change it on a public server

        const float AntennaRange = 2000;       // m, set on every start and recompile
        const float BeaconRange = 1000;        // m, set on every start and recompile; 0 = beacon off

        const double Cruise = 20;              // m/s, relative to the mother ship
        const double CorridorSpeed = 3;        // m/s, in front of the port
        const double DockSpeed = 0.3;          // m/s at contact
        const double StandOff = 30;            // m in front of the port, at least; always outside the sphere around the ship
        const double Clearance = 8;            // m kept from the sphere around the mother ship
        const double HomeCharge = 0.35;        // battery level that sends it home
        const double SosCharge = 0.12;         // battery level at which it stops looking for the port and calls for help
        const int MaxTries = 5;                // failed approaches before it calls for help
        const double ReadyCharge = 0.50;       // battery level needed to leave the port
        const double MaxPush = 0.9;            // share of the thrust and of the battery power it uses
        const double AttitudeSign = -1;        // SE gyro override polarity; 1 if the drone turns away
        const double ConnectorFace = 0.5;      // m from the centre of the drone's connector to its face
        // ----------------------

        enum St { Idle, Docked, Undock, Wait, Home, Dock, Dead }
        static readonly string[] Names = { "STOI", "W PORCIE", "ODLATUJE", "CZEKA OBOK", "WRACA", "DOKUJE", "AWARIA" };
        const double WattPerNewton = 13.9;     // ion thruster: 200 kW / 14.4 kN
        const double Tau = 0.8;                // s, how fast a velocity error is worked off

        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        readonly List<IMyShipWelder> _welders = new List<IMyShipWelder>();
        IMyRemoteControl _rc;
        IMyShipConnector _con;
        readonly IMyBroadcastListener _inPort;

        St _st = St.Idle, _toldSt = St.Dead;
        bool _wantOut;                         // told to leave, waits until the mother ship stops turning
        string _why = "", _missing = "", _panel = "";
        double _dt, _t, _stT, _scanT = -99, _slowT = -99, _askT = -99;
        int _tries, _thrAtStart;

        // Ship state, refreshed every run
        Vector3D _p, _v, _n, _g;               // centre of mass, velocity, where the connector looks, up
        double _mass = 6000, _solo = 6000;     // kg; _solo = not docked, remembered for the time without a Remote Control
        double _acc, _charge, _power, _net;    // m/s2 of the weakest direction, 0-1, MW, MW going into the batteries
        readonly Vector3D[] _dir = new Vector3D[6];
        readonly double[] _force = new double[6], _push = new double[6];
        int _thrOk, _gyroOk;
        bool _weak;                            // no thrust left in some direction

        // Port, from the mother ship
        MatrixD _port;                         // face of the connector, Forward = out
        Vector3D _portV, _portW, _hull, _upLocal, _off;
        double _hullR, _portT = -99;
        bool _hasPort, _held, _works, _new;
        long _been;                            // the last port where it has stood
        readonly Dictionary<long, Vector3D> _seats = new Dictionary<long, Vector3D>();   // all such ports and how it was turned there
        int _tellSeat;
        double _oddT = -1, _oddL;              // in the corridor, but the base speaks of another port: since when, last time
        bool _seat = true;                     // docked anew: how it is turned is not noted yet
        bool _look, _lane;                     // on the way home: it may start in the corridor; it was there for sure
        double _b0 = 1e9, _b1 = -1e9;          // something stands in the way out of the port: from, to, m from the port
        long _portId, _guest, _pair;           // connector of the port, the connector docked to it, the programmable block of the base this drone belongs to

        string _hint = "";                     // why the port is not heard
        double _hintT = -99;
        bool _lined;                           // in line with the port, close enough to go on
        double _homeT = -99, _magT = -1, _missT, _flyT, _stallT, _massT; // _massT > 0: until then the measured mass is not to be trusted
        bool _was, _halt;                      // docked in the last run; waiting for something now
        bool _back, _brake, _in;               // _in = on the last metres it has been moving to the port

        public Program()
        {
            _inPort = IGC.RegisterBroadcastListener(Channel + ".port");
            Scan();
            int s;
            var a = (Storage ?? "").Split('|');
            int.TryParse(a[0], out s);
            // In front of the port the connector stays off: it would pull the drone back in.
            Setup(!Attached && (s == (int)St.Undock || s == (int)St.Dock));
            if (a.Length > 1) long.TryParse(a[1], out _pair);
            double kg;
            if (a.Length > 2 && double.TryParse(a[2], out kg) && kg > 1000) _mass = _solo = kg;
            for (int i = 3; i + 3 < a.Length; i += i == 3 ? 5 : 4)      // the last one first, then the port, then the other ones
            {
                long id; double x, y, z;
                if (!long.TryParse(a[i], out id) || id == 0 || !double.TryParse(a[i + 1], out x) || !double.TryParse(a[i + 2], out y) || !double.TryParse(a[i + 3], out z)) continue;
                var up = new Vector3D(x, y, z) / 1e4;
                if (up.LengthSquared() < 0.5) continue;
                _seats[id] = up;
                if (i == 3) _been = id;
            }
            if (a.Length > 7) long.TryParse(a[7], out _portId);
            if (_con != null && _con.Status == MyShipConnectorStatus.Connected) Enter(St.Docked);
            else if (s == (int)St.Undock || s == (int)St.Wait || s == (int)St.Home || s == (int)St.Dock) { _why = "po rekompilacji"; _lane = _portId != 0 && (s == (int)St.Undock || s == (int)St.Dock); Enter(St.Home); }
            else if (s == (int)St.Dead && !Ok(_rc)) { _why = "brak Remote Control, zabierz mnie"; Enter(St.Dead); }   // goes on braking
            else Enter(St.Idle);
            _was = Attached;
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        public void Save()
        {
            Storage = (int)(_lane ? St.Dock : _st) + "|" + _pair + "|" + Math.Round(_solo) + "|" + Seat(_been) + "|" + _portId;
            foreach (var k in _seats.Keys) if (k != _been) Storage += "|" + Seat(k);
        }

        long SeatNo(int n)
        {
            foreach (var k in _seats.Keys) if (n-- == 0) return k;
            return 0;
        }

        string Seat(long id)
        {
            Vector3D u;
            _seats.TryGetValue(id, out u);
            return id + "|" + Math.Round(u.X * 1e4) + "|" + Math.Round(u.Y * 1e4) + "|" + Math.Round(u.Z * 1e4);
        }

        // Runs on every start and recompile: sets the blocks up, whatever the blueprint or the player left in them.
        void Setup(bool lane)
        {
            for (int i = 0; i < _ants.Count; i++) { _ants[i].Enabled = true; _ants[i].EnableBroadcasting = true; _ants[i].Radius = AntennaRange; }
            for (int i = 0; i < _beacons.Count; i++)
            {
                _beacons[i].Enabled = BeaconRange > 0;
                if (BeaconRange > 0) _beacons[i].Radius = BeaconRange;
            }
            _scr = Me.SurfaceCount > 0 ? Me.GetSurface(0) : null;
            if (_scr != null) { _scr.ContentType = ContentType.SCRIPT; _scr.Script = ""; _scr.ScriptBackgroundColor = Color.Black; }
            for (int i = 0; i < _gyros.Count; i++) _gyros[i].GyroPower = 1;   // another script may have left it low
            for (int i = 0; i < _welders.Count; i++) _welders[i].Enabled = false;
            if (_con != null) { _con.Enabled = !lane; _con.ThrowOut = false; _con.CollectAll = false; }
        }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            // An error stops the script: it must not leave thrusters and gyros overridden.
            try { Run(argument); }
            catch (Exception) { Release(true); throw; }
        }

        void Run(string argument)
        {
            _dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _t += _dt;
            Listen();
            if (_t - _scanT > 10) Scan();
            // Just let go of the port, by hand or by itself: the measured mass is still that of both ships.
            bool held = Attached;
            if (_was && !held) { _mass = _solo; _massT = _t + 0.2; }
            _was = held;
            bool weigh = _massT > 0 && _t >= _massT;
            if (weigh) _massT = 0;
            bool sec = weigh || _t - _slowT >= 1;
            if (sec) { _slowT = _t; Slow(); }
            Measure();
            Seat(held);
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower());
            if (Flying) Watch();
            Step();
            Magnet();
            // The mother ship stops turning while it hears this.
            // Without asking it only says that it is here: the base finds out where it is docked and keeps a connector for it.
            bool way = _st == St.Undock || _st == St.Dock || _lane, ask = _wantOut || way || _st == St.Home;
            if (_con != null && (_st != _toldSt || _t - _askT >= (ask ? 1 : 4)))
            {
                _askT = _t; _toldSt = _st;
                long here = Mate(), port = here != 0 ? here : _portId != 0 ? _portId : _been;      // after a reload it knows only the old one
                IGC.SendBroadcastMessage(Channel + ".dron", new MyTuple<long, long, long, int>(_con.EntityId,
                    here != 0 && here != _portId ? -1 : Lone ? 0 : _pair, port, (ask ? 1 : 0) + (way ? 2 : 0) + (here == 0 && port != 0 && _seats.ContainsKey(port) ? 4 : 0)));
                // One by one the ports where it has stood: the base may give it any of them.
                if (_seats.Count > 0 && !way && (here == 0 || here == _portId))
                    IGC.SendBroadcastMessage(Channel + ".dron", new MyTuple<long, long, long, int>(_con.EntityId, _pair, SeatNo(_tellSeat++ % _seats.Count), 8));
            }
            if (sec) Tell();
            Echo(_panel);                // every run: the game clears the panel before each one
            // By the port it runs every tick: the position of a moving port comes by radio and must not be old.
            Runtime.UpdateFrequency = _st == St.Docked && !_wantOut ? UpdateFrequency.Update100
                : _st == St.Dock || _st == St.Undock ? UpdateFrequency.Update1 : UpdateFrequency.Update10;
        }

        bool Flying { get { return _st == St.Undock || _st == St.Wait || _st == St.Home || _st == St.Dock; } }

        static bool Ok(IMyTerminalBlock b) { return b != null && !b.Closed && b.IsFunctional; }

        void Enter(St s)
        {
            if (!Flying) _flyT = _t;
            _look = s == St.Home;
            _lane = _look && (_lane || _st == St.Undock || _st == St.Dock);      // until a message tells where it really is
            _oddT = -1;
            _st = s; _stT = _t; _back = false; _missT = 0; _magT = -1; _stallT = 0; _in = _lined = false;
            if (s != St.Docked) _wantOut = false;
            Release(s != St.Docked);
            if (Flying && Ok(_rc)) { _rc.SetAutoPilotEnabled(false); _rc.DampenersOverride = false; }
            if (s == St.Docked) _tries = 0;
            Save();
        }

        // Overrides off. on: the drone flies or hangs in space by itself; otherwise it is parked in the port,
        // where running thrusters and gyros would push the mother ship.
        void Release(bool on)
        {
            // Damaged ones too: they may be repaired in the port.
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) { _thr[i].ThrustOverridePercentage = 0; _thr[i].Enabled = on; }
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed)
                {
                    var g = _gyros[i];
                    g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false; g.Enabled = on;
                }
            for (int i = 0; i < _welders.Count; i++) if (Ok(_welders[i])) _welders[i].Enabled = false;
            if (on) for (int i = 0; i < _bats.Count; i++) if (Ok(_bats[i])) _bats[i].ChargeMode = ChargeMode.Auto;
            if (Ok(_rc)) _rc.DampenersOverride = true;
        }

        void Command(string c)
        {
            if (c == "wylot")
            {
                if (_st != St.Docked) { _why = "wylot dziala tylko z portu"; return; }
                string no = NotReady();
                if (no != null) { _why = no; return; }
                _wantOut = true;
            }
            else if (c == "dock")
            {
                _wantOut = false;
                // The connector decides, not the state: that may be a run behind.
                if (Attached) { if (_st != St.Docked) { _why = ""; Enter(St.Docked); } return; }
                _why = "rozkaz"; _tries = 0; _homeT = _t;
                Enter(St.Home);
            }
            else if (c == "stop")
            {
                _wantOut = false; _why = "stop";
                if (Attached) { if (_st != St.Docked) Enter(St.Docked); }
                else if (Ok(_rc)) Enter(St.Idle);
                else { _why = "hamuje bez Remote Control, zabierz mnie"; if (_st != St.Dead) Enter(St.Dead); }   // nothing else would stop it
            }
            else _why = "nie znam: " + c;
        }

        // Why it must not leave the port, null = ready.
        string NotReady()
        {
            return _missing.Length > 0 ? "brakuje: " + _missing : !Ok(_rc) ? "Remote Control uszkodzony" : _power <= 0 ? "baterie wylaczone" : _gyroOk == 0 ? "gyro uszkodzone" : _thrOk < _thrAtStart || _weak ? "uszkodzony silnik"
                : _charge < ReadyCharge ? "bateria sie laduje" : null;
        }

        // ---------- port ----------

        // It has no base yet, or its base is silent while it wants to dock (its programmable block may be a new one): the first base that answers will do.
        // Only PBs of the same owner or faction can answer: the game delivers no radio of strangers.
        bool Lone { get { return !Attached && (_pair == 0 && !_lane && _st != St.Dock && _st != St.Undock || _st == St.Home && !_lane && _t - _portT > 10 && _t - _homeT > 10); } }

        void Listen()
        {
            // In the port only the ship it is docked to counts, and the drone remembers that base.
            // Away from it only the remembered one; it may give another connector when a ship took the old one.
            long here = Flying ? 0 : Mate();      // docking by itself must not change the base it belongs to
            while (_inPort.HasPendingMessage)
            {
                var m = _inPort.AcceptMessage();
                if (!(m.Data is MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)) { _hint = "odebrane dane sa w innym formacie, skrypt nadawcy jest z innej wersji"; _hintT = _t; continue; }
                var d = (MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)m.Data;
                long id = d.Item6.Item3;
                if (here != 0 ? id != here : d.Item6.Item5 != _pair && !Lone)
                {
                    _hint = here != 0 ? "slysze baze, czekam, az wybierze ten connector" : "slysze inna baze niz moja, dock poprosi ja o port";
                    _hintT = _t;
                    continue;
                }
                // In the corridor the axis must not jump to another connector.
                if ((_st == St.Dock || _st == St.Undock || _lane) && _portId != 0 && id != _portId)
                {
                    // The base goes back to the port the drone stands at. If it does not, that port is gone.
                    if (_oddT < 0 || _t - _oddL > 3) _oddT = _t;
                    _oddL = _t;
                    _held = _works = false;       // until the base speaks of this port again: no approach
                    continue;
                }
                if (id == 0) continue;            // its port is gone and there is no other; matters only in the corridor
                _oddT = -1;
                if (_pair != d.Item6.Item5) { _pair = d.Item6.Item5; Save(); }
                _port = d.Item1; _portV = d.Item2; _portW = d.Item3; _hull = d.Item4; _hullR = d.Item5;
                _held = d.Item6.Item1; _works = d.Item6.Item2; _portId = id; _guest = d.Item6.Item4;
                _b0 = d.Item6.Item6.X; _b1 = d.Item6.Item6.Y;
                _portT = _t; _hasPort = true; _new = true; _hintT = -99;
            }
            if (_oddT >= 0 && _t - _oddT > 15 && _t - _oddL < 3 && _t - _portT > LostAfter && !Attached && (_st == St.Dock || _st == St.Undock || _lane)) { _oddT = -1; _why = "moj port zniknal, zabierz mnie"; Enter(St.Dead); }
            // Between messages the port moves on with its last known motion, but not turning for long:
            // after LostAfter seconds of silence nothing flies by this guess any more.
            if (_hasPort && !_new && _dt > 0)
            {
                if (!Fresh) _portW = Vector3D.Zero;
                Vector3D step = PointV(_hull) * _dt, p = _port.Translation;
                double w = _portW.Length();
                if (w > 1e-6)
                {
                    MatrixD r = MatrixD.CreateFromAxisAngle(_portW / w, w * _dt);
                    _port = MatrixD.CreateWorld(p, Vector3D.TransformNormal(_port.Forward, r), Vector3D.TransformNormal(_port.Up, r));
                }
                _port.Translation = p + _portV * _dt;
                _hull += step;
            }
            _new = false;
        }

        // Docked anew to its base: remembers the connector and how it is turned there, both measured in this run.
        void Seat(bool held)
        {
            if (!held) { _seat = true; return; }
            if (!_seat || !Ok(_rc) || !Fresh || _portId == 0 || Mate() != _portId) return;
            _seat = false;
            MatrixD m = _con.OtherConnector.WorldMatrix;
            _been = _portId;
            if (_seats.Count > 9 && !_seats.ContainsKey(_been)) _seats.Remove(SeatNo(0));
            _seats[_been] = Vector3D.TransformNormal(Perp(_g, m.Forward), MatrixD.Transpose(m));
            Save();
        }

        // In front of the port, between it and the place where the approach starts.
        bool InLane()
        {
            double d = Out();
            return d > 0 && d < StandDist() - 1 && (_p - _port.Translation - _port.Forward * d).Length() < 2.5;
        }

        // The connector this drone is docked to, 0 = none.
        long Mate()
        {
            return Ok(_con) && _con.Status == MyShipConnectorStatus.Connected ? Other() : 0;
        }

        bool Attached { get { return _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected; } }

        // The connector in front of it or docked to it, 0 = not known.
        long Other() { var o = _con.OtherConnector; return o != null ? o.EntityId : 0; }

        const double LostAfter = 30;           // s

        bool Fresh { get { return _hasPort && _t - _portT < 3; } }

        // The mother ship promised not to turn and really stands still.
        bool Steady { get { return Fresh && _held && _portW.Length() < 0.005; } }

        // The port has power and no other ship is docked to it.
        bool Open { get { return _works && (_guest == 0 || _con != null && _guest == _con.EntityId); } }

        // Something stands in the way: the lane is not free from end to end.
        bool Barred { get { return _b1 > 0; } }
        // How far out of the port it is.
        double Out() { return Vector3D.Dot(_p - _port.Translation, _port.Forward); }

        // No signal: goes along with the mother ship at her last speed, she may be drifting towards it; later stops.
        void Lost()
        {
            Drive((_hasPort && _t - _portT < LostAfter ? _portV : Vector3D.Zero) - _v);
            Aim(_n, Vector3D.Zero);
        }

        // Velocity of a point that moves with the mother ship.
        Vector3D PointV(Vector3D p) { return _portV + _portW.Cross(p - _port.Translation); }

        // On the axis of the port, outside the sphere around the mother ship.
        double StandDist()
        {
            Vector3D o = _port.Translation - _hull;
            double r = _hullR + Clearance + 7, b = Vector3D.Dot(o, _port.Forward), s = b * b - o.LengthSquared() + r * r;
            return Math.Max(StandOff, s > 0 ? -b + Math.Sqrt(s) : 0);
        }

        // ---------- blocks and measurements ----------

        void Scan()
        {
            _scanT = _t;
            _thr.Clear(); _gyros.Clear(); _bats.Clear(); _ants.Clear(); _beacons.Clear(); _welders.Clear();
            _rc = null; _con = null;
            GridTerminalSystem.GetBlocks(_all);
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;      // skips the mother ship behind the connector
                if (b is IMyThrust) _thr.Add((IMyThrust)b);
                else if (b is IMyGyro) _gyros.Add((IMyGyro)b);
                else if (b is IMyBatteryBlock) _bats.Add((IMyBatteryBlock)b);
                else if (b is IMyRadioAntenna) _ants.Add((IMyRadioAntenna)b);
                else if (b is IMyBeacon) _beacons.Add((IMyBeacon)b);
                else if (b is IMyShipWelder) _welders.Add((IMyShipWelder)b);
                else if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                else if (b is IMyShipConnector) _con = (IMyShipConnector)b;
            }
            if (_thr.Count > _thrAtStart) _thrAtStart = _thr.Count;
            _missing = (_rc == null ? "Remote Control, " : "") + (_con == null ? "connector, " : "") + (_thr.Count == 0 ? "silniki, " : "")
                + (_gyros.Count == 0 ? "gyro, " : "") + (_bats.Count == 0 ? "bateria, " : "") + (_ants.Count == 0 ? "antena, " : "")
                + (_welders.Count == 0 ? "spawarka, " : "");
        }

        // Once a second: things that change slowly.
        void Slow()
        {
            double max = 0, now = 0; _power = _net = 0;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i]) && _bats[i].Enabled) { now += _bats[i].CurrentStoredPower; max += _bats[i].MaxStoredPower; _power += _bats[i].MaxOutput; double io = _bats[i].CurrentInput - _bats[i].CurrentOutput; _net += io > 0 ? io * 0.8 : io; }    // a battery stores 80% of what it takes
            _charge = max > 0 ? now / max : 0;
            if (Ok(_rc) && _massT <= 0) _mass = Math.Max(1, _rc.CalculateShipMass().PhysicalMass);
            if (Mate() == 0 && _massT <= 0) { if (Ok(_rc)) _solo = _mass; else _mass = _solo; }
            if (_st == St.Docked) Charge();
        }

        void Measure()
        {
            // Without the Remote Control the programmable block knows enough to brake.
            bool rc = Ok(_rc);
            MatrixD m = rc ? _rc.WorldMatrix : Me.WorldMatrix;
            _p = rc ? _rc.CenterOfMass : Me.GetPosition();
            _v = rc ? _rc.GetShipVelocities().LinearVelocity : (Vector3D)Me.CubeGrid.LinearVelocity;
            _n = Ok(_con) ? _con.WorldMatrix.Forward : m.Backward;
            _g = Perp(m.Up, _n);
            _dir[0] = m.Right; _dir[1] = m.Left; _dir[2] = m.Up; _dir[3] = m.Down; _dir[4] = m.Backward; _dir[5] = m.Forward;
            for (int k = 0; k < 6; k++) _force[k] = 0;
            _thrOk = 0; _gyroOk = 0;
            for (int i = 0; i < _thr.Count; i++)
                if (Usable(_thr[i])) { _thrOk++; _force[Side(_thr[i])] += _thr[i].MaxEffectiveThrust; }
            for (int i = 0; i < _gyros.Count; i++) if (Usable(_gyros[i])) _gyroOk++;
            double low = double.MaxValue;
            for (int k = 0; k < 6; k++) low = Math.Min(low, _force[k]);
            _weak = low < 1;
            _acc = low * MaxPush / _mass;
        }

        // In the port the blocks are switched off on purpose; in flight a second after the start they have to run.
        bool Usable(IMyTerminalBlock b) { return Ok(b) && (!Flying || _t - _flyT < 1 || b.IsWorking); }

        // Which of the six directions this thruster pushes the drone in.
        int Side(IMyThrust t)
        {
            Vector3D d = t.WorldMatrix.Backward;
            for (int k = 0; k < 5; k++) if (Vector3D.Dot(d, _dir[k]) > 0.7) return k;
            return 5;
        }

        // ---------- when to give up ----------

        void Watch()
        {
            if (!Ok(_rc) || _gyroOk == 0 || _weak)
            {
                if (Mate() != 0) { _why = "awaria przed odpieciem, zostaje"; Enter(St.Docked); return; }
                // It cannot steer or brake for sure: the dampeners stop it with what is left.
                _why = !Ok(_rc) ? "brak Remote Control, zabierz mnie" : _gyroOk == 0 ? "gyro zniszczone, zabierz mnie" : "brak ciagu w jedna strone, zabierz mnie";
                Enter(St.Dead);
                return;
            }
            Vector2 r = _rc.RotationIndicator;
            if (_rc.IsUnderControl && (_rc.MoveIndicator.LengthSquared() > 0.01f || r.LengthSquared() > 0.01f || Math.Abs(_rc.RollIndicator) > 0.01f))
            {
                _why = "przejales stery";
                Enter(St.Idle);
                return;
            }
            if ((_st == St.Home || _halt) && _charge < SosCharge) { _why = "malo pradu, zabierz mnie"; Enter(St.Dead); return; }
            if (_st != St.Wait) return;
            string home = _charge < HomeCharge ? "malo pradu" : _thrOk < _thrAtStart ? "uszkodzony silnik" : null;
            if (home != null) { _why = home; Enter(St.Home); }
        }

        // ---------- states ----------

        void Step()
        {
            _halt = _st == St.Wait;
            switch (_st)
            {
                case St.Idle:
                    if (Ok(_con) && _con.Status == MyShipConnectorStatus.Connected) { _why = ""; Enter(St.Docked); }
                    break;

                case St.Docked:
                    if (!Ok(_con) || _con.Status != MyShipConnectorStatus.Connected) { _why = "odpiety recznie"; Enter(St.Idle); break; }
                    if (!_wantOut) break;
                    string no = NotReady();
                    if (no != null) { _why = no; _wantOut = false; break; }
                    if (!Steady || _portId != Mate()) { _halt = true; _why = Fresh ? "czekam, az baza przestanie sie obracac" : "brak sygnalu bazy"; break; }
                    if (!Open || Barred) { _halt = true; _why = Open ? "czekam: wylot z portu zasloniety" : "czekam: port bez pradu"; break; }
                    _why = "";
                    KeepRoll();
                    Enter(St.Undock);
                    break;

                case St.Undock:
                    if (Attached)
                    {
                        if (!Steady || !Open || Barred) { Enter(St.Docked); _wantOut = true; break; }
                        // The last look before it lets go: the batteries may be off by now.
                        Slow(); Measure();
                        string bad = NotReady();
                        if (bad != null) { _why = bad; Enter(St.Docked); break; }
                        _con.Disconnect();
                        break;
                    }
                    if (Corridor(true)) { _off = _p - _hull; Enter(St.Wait); }
                    break;

                case St.Wait:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    // Beside the ship, not turning with it.
                    if (!Fresh) { Lost(); break; }
                    // A big ship docked to the base in the meantime: farther out.
                    double min = _hullR + Clearance + 7, now = _off.Length();
                    if (now > 1 && now < min) _off *= min / now;
                    GoTo(_hull + _off, PointV(_hull));
                    Aim(_n, Vector3D.Zero);
                    break;

                case St.Home:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }      // docked by hand
                    if (!Ok(_con)) { _why = "connector uszkodzony, nie zadokuje"; Enter(St.Idle); break; }
                    if (_tries >= MaxTries) { _why = "nie moge zadokowac, zabierz mnie"; Enter(St.Dead); break; }
                    if (!Fresh) { Lost(); _halt = true; _why = "czekam na sygnal portu"; break; }
                    if (_look)
                    {
                        _look = _lane = false;
                        Save();
                        // Already in the corridor: out along its axis, and only when that way is free.
                        if (InLane()) { KeepRoll(); Enter(St.Dock); _back = true; break; }
                    }
                    if (_why.StartsWith("czekam")) _why = "";        // said again below when it is still so
                    Vector3D f = _port.Forward, q = _port.Translation + f * StandDist(), qv = PointV(q);
                    GoTo(q, qv);
                    Aim(-f, Vector3D.Zero);
                    if (Vector3D.Distance(_p, q) > 1.5 || (_v - qv).Length() > 0.3 || Vector3D.Dot(_n, f) > -0.998) break;
                    if (!Open || Barred) { _halt = true; _why = Open ? "czekam: wylot z portu zasloniety" : "czekam: port zajety albo bez pradu"; break; }
                    if (!Steady) { _halt = true; _why = "czekam, az baza przestanie sie obracac"; break; }
                    KeepRoll();
                    if (_seats.ContainsKey(_portId)) _upLocal = _seats[_portId];      // there it fits for sure
                    // A new port: square to the blocks of the base, the nearest of the four ways.
                    else _upLocal = Math.Abs(_upLocal.X) > Math.Abs(_upLocal.Y) ? new Vector3D(Math.Sign(_upLocal.X), 0, 0) : new Vector3D(0, _upLocal.Y < 0 ? -1 : 1, 0);
                    Enter(St.Dock);
                    break;

                case St.Dead:
                    if (Mate() != 0) { _why = ""; Enter(St.Docked); break; }
                    if (!Ok(_rc)) { Drive(-_v); _brake = true; }                // no dampeners without a Remote Control
                    else if (_brake) { _brake = false; Release(true); }         // repaired: the dampeners take over
                    break;

                case St.Dock:
                    if (!Ok(_con)) GiveUp("connector uszkodzony, odlatuje");
                    else if (_con.Status == MyShipConnectorStatus.Connected)
                    {
                        if (Mate() == _portId) { _why = ""; Enter(St.Docked); break; }
                        _con.Disconnect();
                        GiveUp("to nie moj port, odlatuje");
                    }
                    if (!Fresh) GiveUp("zgubiony sygnal portu, odlatuje");
                    else if (!Open) GiveUp("port zajety albo bez pradu, odlatuje");
                    else if (_b0 < Out()) GiveUp("cos stoi przed portem, odlatuje");
                    else if (!Steady) GiveUp("baza sie rusza, odlatuje");
                    // Held by the magnet of the port: since when, without a break.
                    bool near = !_back && _con.Status == MyShipConnectorStatus.Connectable;
                    long o = near ? Other() : 0;
                    if (o != 0 && o != _portId) { GiveUp("to nie moj port, odlatuje"); near = false; }
                    if (!near) _magT = -1; else if (_magT < 0) _magT = _t;
                    if (Corridor(_back) && _back) { Enter(St.Home); _look = _lane = false; Save(); break; }
                    // Measured in this run: straight enough, or 3 s in the magnet, then it will not get any straighter.
                    if (near && !_back && (_lined || _t - _magT > 3)) _con.Connect();
                    break;
            }
        }

        // A connector pulls again 4 s after it let go. Switched off it does not: off while the drone flies out of the port.
        void Magnet()
        {
            if (!Ok(_con) || Attached) return;
            bool on = !(_st == St.Undock || _st == St.Dock && _back || _lane)
                || _hasPort && Vector3D.Dot(_con.GetPosition() + _n * ConnectorFace - _port.Translation, _port.Forward) > 6;
            if (_con.Enabled != on) _con.Enabled = on;
        }

        // Out of the corridor again; every approach counts once.
        void GiveUp(string why)
        {
            if (_back) return;
            _back = true; _stT = _t; _tries++;
            _why = why;
        }

        // Any roll fits the round connector: keep the one it has.
        void KeepRoll()
        {
            _upLocal = Vector3D.TransformNormal(Perp(_g, _port.Forward), MatrixD.Transpose(_port));
        }

        // Flies along the axis of the port, connector first to the port. True at the outer end.
        bool Corridor(bool leave)
        {
            Vector3D f = _port.Forward, up = Perp(Vector3D.TransformNormal(_upLocal, _port), f);
            // Where the centre of mass has to be for the two connectors to meet.
            Vector3D c = Ok(_con) ? _con.GetPosition() + _n * ConnectorFace - _p : _n * 2;
            Vector3D goal = _port.Translation + f * Vector3D.Dot(c, _n) - up * Vector3D.Dot(c, _g) + f.Cross(up) * Vector3D.Dot(c, _n.Cross(_g));
            Vector3D x = _p - goal, u = _v - PointV(goal);
            double d = Vector3D.Dot(x, f);
            Vector3D lat = x - f * d, side = lat * -0.4;
            double off = lat.Length(), l = side.Length(), lean = Vector3D.Dot(_n, -f), want;
            if (l > 1) side /= l;
            Aim(-f, up);
            if (leave)
            {
                if (_t - _portT > LostAfter)
                {
                    // Nobody knows any more where the port and the obstacle are.
                    _halt = true; _why = "czekam na sygnal portu";
                    Drive(-_v);
                    return false;
                }
                if (_b1 > Out())
                {
                    // The way out is barred: stands still beside the base until it is free.
                    _halt = true; _why = "czekam: droga od portu zaslonieta";
                    Drive(side - u);
                    return false;
                }
                if (_why.StartsWith("czekam")) _why = "";
                want = d < 3 ? 1.5 : CorridorSpeed;
                Drive(f * Math.Min(want, 0.6 + _acc * (_t - _stT)) + side - u);
                return Vector3D.Dot(_p - _port.Translation, f) > StandDist() - 1;
            }
            // Gentle braking: real speed runs about a second behind the wanted one.
            want = -Math.Min(CorridorSpeed, Math.Sqrt(DockSpeed * DockSpeed + 2 * Math.Min(0.15, 0.2 * _acc) * Math.Max(0, d - 1.5)));
            // Not in line yet: wait there. The room for error shrinks towards the port.
            // 2 m before the port it stops until it is centred: a block may stand right beside the last metres.
            double tol = d > 2.5 ? 0.15 + 0.05 * d : d > 1.5 ? 0.04 : 0.1;
            _lined = off < tol && lean > 0.998 && (d > 8 || Vector3D.Dot(_g, up) > 0.998);
            if (!_lined) { want = d < 2 ? 0.2 : 0; _in = false; }
            else
            {
                // Slows to nothing 10 cm behind the expected contact. Stopped by the port itself: no pushing, the magnet does the rest.
                want = Math.Max(want, -Math.Max(0, d + 0.1));
                double inward = -Vector3D.Dot(u, f);
                if (inward > 0.05) _in = true;
                if (d < 0.5 && inward < 0.03 && (_in || d < 0.05)) { _stallT += _dt; want = 0; }
                else if (_stallT < 0.7) _stallT = 0;
                if (_stallT >= 0.7) want = 0;    // stuck for sure: it does not try again until the next approach
            }
            Drive(f * want + side - u);
            _missT = d < 1 ? _missT + _dt : 0;
            if (_missT > 10 || _t - _stT > 180)
                GiveUp("poprawiam podejscie nr " + (_tries + 2));
            return false;
        }

        // ---------- flying ----------

        // To a point that moves with velocity pv, round the mother ship.
        void GoTo(Vector3D q, Vector3D pv)
        {
            Vector3D e = q - _p;
            double d = e.Length(), a = 0.4 * _acc, lag = 1.5;
            double sp = Math.Min(Cruise, Math.Sqrt(a * a * lag * lag + 2 * a * d) - a * lag);
            Vector3D want = d > 0.01 ? e / d * sp : Vector3D.Zero;
            Drive(Avoid(want + pv, d) - _v);
        }

        // Turns a wanted velocity aside when it leads through the mother ship.
        Vector3D Avoid(Vector3D vel, double ahead)
        {
            if (!_hasPort) return vel;
            Vector3D bv = PointV(_hull), w = vel - bv, q = _p - _hull;
            double R = _hullR + Clearance, dist = q.Length(), s = w.Length();
            if (dist < 1 || s < 0.01) return vel;
            Vector3D qn = q / dist, wn = w / s;
            if (dist < R - 4) return Vector3D.Dot(qn, wn) > 0.3 ? vel : bv + qn * 3;   // inside the sphere: straight out first
            double along = -Vector3D.Dot(q, wn);
            if (along <= 0 || along > ahead) return vel;
            Vector3D miss = q + wn * along;
            if (miss.Length() >= R) return vel;
            Vector3D m = miss.Length() > 0.5 ? miss : Vector3D.CalculatePerpendicularVector(qn);
            m = Perp(m, qn);
            double sin = Math.Min(1, R / dist), cos = Math.Sqrt(1 - sin * sin);
            double slow = dist < 3 * R ? Math.Min(s, Math.Max(3, Math.Sqrt(0.4 * _acc * R))) : s;
            return bv + (m * sin - qn * cos) * slow;
        }

        // Thrust that works off the velocity error dv.
        void Drive(Vector3D dv)
        {
            Vector3D a = dv / Tau;
            double mw = 0;
            for (int k = 0; k < 6; k++)
            {
                double need = Vector3D.Dot(a, _dir[k]) * _mass;
                _push[k] = need > 0 && _force[k] > 0 ? Math.Min(MaxPush, need / _force[k]) : 0;
                mw += _push[k] * _force[k] * WattPerNewton / 1e6;
            }
            double cut = mw > _power * MaxPush ? _power * MaxPush / mw : 1;
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (!Ok(t)) continue;
                float o = (float)(_push[Side(t)] * cut);
                if (o < 0.002f) o = 0;
                // Every change goes over the network: skip the tiny ones.
                if (Math.Abs(t.ThrustOverridePercentage - o) > 0.004f || (o == 0 && t.ThrustOverridePercentage != 0)) t.ThrustOverridePercentage = o;
            }
        }

        // Turns the connector to dir and, when given, the top of the drone to up.
        void Aim(Vector3D dir, Vector3D up)
        {
            Vector3D x = _n.Cross(dir); double s = x.Length(), c = Vector3D.Dot(_n, dir), ang = Math.Atan2(s, c);
            Vector3D w = s > 1e-6 ? x / s * Rate(ang) : c < 0 ? _g * Rate(Math.PI) : Vector3D.Zero;
            if (up != Vector3D.Zero && ang < 0.8)
            {
                Vector3D p = Perp(up, _n);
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

        static double Rate(double ang) { return MathHelper.Clamp(ang * 1.5, -0.7, 0.7); }

        // v without its part along unit, normalised.
        static Vector3D Perp(Vector3D v, Vector3D unit)
        {
            Vector3D r = v - unit * Vector3D.Dot(v, unit);
            return r.LengthSquared() > 1e-8 ? Vector3D.Normalize(r) : Vector3D.CalculatePerpendicularVector(unit);
        }

        // ---------- in the port ----------

        // All batteries charge except the fullest one: it keeps the script alive when the mother ship has no power.
        void Charge()
        {
            int full = -1;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i]) && _bats[i].Enabled && (full < 0 || Level(_bats[i]) > Level(_bats[full]) + (_bats[full].ChargeMode == ChargeMode.Auto ? 0.1 : 0))) full = i;
            for (int i = 0; i < _bats.Count; i++)
            {
                if (!Ok(_bats[i])) continue;
                var m = i != full && !_wantOut && Level(_bats[i]) < 0.99 ? ChargeMode.Recharge : ChargeMode.Auto;
                if (_bats[i].ChargeMode != m) _bats[i].ChargeMode = m;
            }
        }

        static double Level(IMyBatteryBlock b) { return b.MaxStoredPower > 0 ? b.CurrentStoredPower / b.MaxStoredPower : 0; }

        // ---------- status ----------

        void Tell()
        {
            string name = Names[(int)_st];
            var sb = new StringBuilder("WELDER DRONE\n");
            sb.Append(name);
            if (_why.Length > 0) sb.Append(" (").Append(_why).Append(')');
            sb.Append("\nBateria ").Append((_charge * 100).ToString("0")).Append("%  masa ").Append((_mass / 1000).ToString("0.0")).Append(" t");
            if (_hasPort) sb.Append("\nDo portu ").Append(Vector3D.Distance(_p, _port.Translation).ToString("0")).Append(" m");
            sb.Append(!Fresh ? "\nBRAK SYGNALU PORTU: " + (_t - _hintT < 15 ? _hint : "nic nie odbieram na " + Channel + ". Sprawdz linie Port drona na panelu PB bazy, " + (Attached ? "" : "antene bazy, ") + "wlasciciela obu PB") : !Open ? "\nPORT ZAJETY ALBO BEZ PRADU" : Barred ? "\nWYLOT Z PORTU ZASLONIETY" : "");
            if (_missing.Length > 0) sb.Append("\nBRAKUJE: ").Append(_missing);
            sb.Append("\n\nKomendy: wylot dock stop\nCzas ").Append(Runtime.LastRunTimeMs.ToString("0.00")).Append(" ms, instr. ").Append(Runtime.CurrentInstructionCount);
            _panel = sb.ToString();
            try { Draw(); } catch (Exception) { _scr = null; }      // a screen is not worth a crash in flight
            string hud = "Dron: " + name + (_st == St.Dead ? ": " + _why : "") + (_st != St.Docked && _charge < 0.1 ? " SOS MALO PRADU" : "");
            for (int i = 0; i < _ants.Count; i++) if (Ok(_ants[i]) && _ants[i].HudText != hud) _ants[i].HudText = hud;
        }

        // ---------- screen of the programmable block: tiny, so pictures and one number ----------

        IMyTextSurface _scr;
        string _shown = "";
        double _shownT = -99;
        bool _odd;
        static readonly Color Green = new Color(50, 220, 90), Blue = new Color(60, 160, 255), Yellow = new Color(255, 200, 30),
            Red = new Color(255, 50, 40), Gray = new Color(130, 130, 130), Dark = new Color(45, 45, 45);

        void Draw()
        {
            if (_scr == null) return;
            bool broken = _missing.Length > 0 || !Ok(_rc) || !Ok(_con) || _gyroOk == 0 || _weak || _thrOk < _thrAtStart;
            bool load = _st == St.Docked && _net > 0.0005, leave = _st == St.Undock || _st == St.Dock && _back;
            int sig = !Fresh ? 0 : Open && !Barred ? 2 : 1;
            string pct = (_charge * 100).ToString("0") + "%", now = _st + pct + broken + _halt + load + leave + sig;
            // Only when something changed, and every 10 s: a client in multiplayer loses pictures that never change.
            if (now == _shown && _t - _shownT < 10) return;
            _shown = now; _shownT = _t; _odd = !_odd;

            Vector2 size = _scr.SurfaceSize, o = (_scr.TextureSize - size) / 2;
            float w = size.X, h = size.Y;
            using (var f = _scr.DrawFrame())
            {
                if (_odd) f.Add(new MySprite());
                float cy = o.Y + h * 0.33f, u = Math.Min(h * 0.5f, w * 0.27f);     // u = size of the drone
                if (_st == St.Dead) Alarm(f, o.X + w * 0.38f, cy, h * 0.6f, Red);
                else
                {
                    Color c = broken ? Red : _st == St.Docked ? Green : _st == St.Idle ? Gray : _halt ? Yellow : Blue;
                    float x = o.X + w * (_st == St.Docked ? 0.13f : 0.38f) + u / 2, mid = o.X + w * 0.25f;
                    Box(f, "SquareSimple", o.X + w * 0.05f, cy, w * 0.07f, h * 0.6f, Gray);         // the mother ship
                    Box(f, "SquareSimple", o.X + w * 0.1f, cy, w * 0.04f, h * 0.2f, Gray);          // her connector
                    Box(f, "SquareSimple", x, cy, u, u, c);                                          // the drone
                    if (broken) Alarm(f, x, cy, u * 0.85f, Color.Black);
                    else if (_st == St.Docked)
                    {
                        Box(f, "SquareSimple", x - u * 0.17f, cy + u * 0.1f, u * 0.14f, u * 0.38f, Color.Black, -Math.PI / 4);
                        Box(f, "SquareSimple", x + u * 0.1f, cy, u * 0.14f, u * 0.68f, Color.Black, Math.PI / 4);
                    }
                    if (_st == St.Docked) { }
                    else if (_st == St.Idle) Box(f, "SquareSimple", mid, cy, u * 0.36f, u * 0.36f, c);
                    else if (_halt)
                    {
                        Box(f, "SquareSimple", mid - u * 0.14f, cy, u * 0.15f, u * 0.6f, c);
                        Box(f, "SquareSimple", mid + u * 0.14f, cy, u * 0.15f, u * 0.6f, c);
                    }
                    else Box(f, "Triangle", mid, cy, u * 0.8f, u * 0.55f, c, leave ? Math.PI / 2 : -Math.PI / 2);
                }

                // Radio: three bars, crossed out = the port is not heard, yellow = the port is taken or has no power.
                float bx = o.X + w * 0.85f, by = o.Y + h * 0.6f, b = w * 0.065f;
                for (int i = 0; i < 3; i++)
                {
                    float bh = h * (0.18f + 0.16f * i);
                    Box(f, "SquareSimple", bx + (i - 1) * b * 1.4f, by - bh / 2, b, bh, sig == 0 ? Gray : sig == 1 ? Yellow : Green);
                }
                if (sig == 0)
                {
                    Box(f, "SquareSimple", bx, by - h * 0.25f, b * 0.8f, h * 0.5f, Red, Math.PI / 4);
                    Box(f, "SquareSimple", bx, by - h * 0.25f, b * 0.8f, h * 0.5f, Red, -Math.PI / 4);
                }

                // Battery with the level in it, the number beside.
                float ty = o.Y + h * 0.83f, th = h * 0.28f, tw = w * 0.45f, tx = o.X + w * 0.03f, e = h * 0.025f;
                Color q = _charge >= ReadyCharge ? Green : _charge >= HomeCharge ? Yellow : Red;
                Box(f, "SquareSimple", tx + tw / 2, ty, tw, th, Gray);
                Box(f, "SquareSimple", tx + tw + w * 0.015f, ty, w * 0.03f, th * 0.45f, Gray);
                Box(f, "SquareSimple", tx + tw / 2, ty, tw - 2 * e, th - 2 * e, Dark);
                float fill = (tw - 4 * e) * (float)MathHelper.Clamp(_charge, 0, 1);
                if (fill > 1) Box(f, "SquareSimple", tx + 2 * e + fill / 2, ty, fill, th - 4 * e, q);
                if (load) Box(f, "IconEnergy", tx + tw / 2, ty, th * 0.95f, th * 0.95f, Color.White);
                Vector2 one = _scr.MeasureStringInPixels(new StringBuilder(pct), "White", 1f);
                if (one.X > 0 && one.Y > 0)
                {
                    float sc = Math.Min(w * 0.42f / one.X, h * 0.38f / one.Y);
                    f.Add(new MySprite(SpriteType.TEXT, pct, new Vector2(o.X + w * 0.98f, ty - one.Y * sc / 2), null, q, "White", TextAlignment.RIGHT, sc));
                }
            }
        }

        // Triangle with an exclamation mark.
        void Alarm(MySpriteDrawFrame f, float x, float y, float size, Color c)
        {
            Color ink = c == Color.Black ? Yellow : Color.Black;
            Box(f, "Triangle", x, y, size * 1.1f, size, c);
            Box(f, "SquareSimple", x, y + size * 0.05f, size * 0.12f, size * 0.32f, ink);
            Box(f, "SquareSimple", x, y + size * 0.37f, size * 0.12f, size * 0.12f, ink);
        }

        void Box(MySpriteDrawFrame f, string sprite, float x, float y, float w, float h, Color c, double rot = 0)
        {
            f.Add(new MySprite(SpriteType.TEXTURE, sprite, new Vector2(x, y), new Vector2(w, h), c, null, TextAlignment.CENTER, (float)rot));
        }

        //Copy to here
    }
}
