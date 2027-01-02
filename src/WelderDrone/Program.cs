using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    // Space welder drone with thrust in all six directions. Leaves the port of the mother ship
    // (StartShip broadcasts it), welds the blocks that the station with the projector
    // (WelderDroneBase) gives it, fetches components and docks tail first by itself.
    public partial class Program : MyGridProgram
    {
        /// Copy code from here
        // ------- CONFIG -------
        const string Channel = "PaoloWelder";  // the same text in all scripts of the drone; change it on a public server
        const string DockChannel = "PaoloDock"; // the same text as in the script of the base. A line DockChannel=name in Custom Data of this block goes
                                               // before it: the drone then docks only at the base with that line. Repairs and building do not look at it

        // Everybody within these ranges sees the drone. All of it is set on every start and recompile.
        const float AntennaRange = 2000;       // m, at most: it sends only as far as it has to, in the port not at all
        const float AntennaSpare = 200;        // m added to the distance to the one it talks to
        static readonly float BeaconRange = 0;           // m, 0 = beacon off
        static readonly bool StatusLights = true;    // interior lights show the state; false = dark
        static readonly bool HudStatus = false;      // state in the name of the antenna signal; in trouble always

        const double Cruise = 20;              // m/s, relative to the mother ship
        const double CorridorSpeed = 6;        // m/s, in front of the port
        const double DockSpeed = 0.3;          // m/s at contact
        const double PastFace = 1.5;           // m behind the face of the port it goes on, slowly, looking for the magnet of the port; contact stops it earlier
        const double StandOff = 30;            // m in front of the port, at least; always outside the sphere around the ship
        const double Clearance = 8;            // m kept from the sphere around the mother ship
        const double HomeCharge = 0.35;        // battery level that sends it home
        const double SosCharge = 0.12;         // battery level at which it no longer waits for the signal of the port: it docks where the port was last. Without such a place it calls for help
        const double LastCharge = 0.03;        // battery level at which it gives that up too, stops and calls for help
        const int MaxTries = 5;                // failed approaches before it calls for help
        const double ReadyCharge = 0.50;       // battery level needed to leave the port
        const double MaxPush = 0.9;            // share of the thrust and of the battery power it uses
        const double AttitudeSign = -1;        // SE gyro override polarity; 1 if the drone turns away
        const double ConnectorFace = 0.5;      // m from the centre of the drone's connector to its face

        const double MaxCargoKg = 10000;       // kg of components taken along, as the thrusters feel them: with an inventory multiplier of 3 on the server that is 30 t
        static readonly bool ScrapToBase = true; // scrap from repairs goes to the mother ship, out into space only when she has no room; false = always out
        static readonly bool UseSensor = true; // flies round everything its sensor sees; the script sets the sensor. "Ignore" in its name = left alone
        const double SensorGap = 2;            // m kept free around it, on top of the size of the drone
        static readonly bool HelpOthers = true; // repairs other ships of the faction too, within WorkRange of its base; the base comes first
        const double WorkRange = 10000;        // m from its base: ships farther away are not helped. A call from there comes only when the antenna of that ship reaches the base
        const double FarCharge = 0.90;         // battery level needed to go to a ship beyond the reach of its own antenna
        static readonly bool OrderParts = true; // orders missing components from the assemblers of the mother ship
        const double WorkCharge = 0.60;        // battery level needed to go to work
        const double WeldGap = 0.5;            // m between the tip of the welder and the block
        const double WeldSettle = 2.5, PlateTime = 0.1;   // s without a component used until armour is finished: at least, and more for each plate
        // ----------------------

        enum St { Idle, Docked, Undock, Wait, Home, Dock, Dead, Build }
        static readonly string[] Names = { "STOI", "W PORCIE", "ODLATUJE", "CZEKA OBOK", "WRACA", "DOKUJE", "AWARIA", "BUDUJE" };
        const double WattPerNewton = 13.9;     // ion thruster: 200 kW / 14.4 kN
        const double Kick = 0.3;               // m/s2, enough to get a standing drone moving
        const double KickMax = 1.5;            // m/s2, the most when that is not enough
        const double LaneTau = 0.4;            // the same beside the blocks it builds
        const double Tau = 0.8;                // s, how fast a velocity error is worked off

        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        readonly List<IMyInteriorLight> _lights = new List<IMyInteriorLight>();
        readonly List<IMyShipWelder> _welders = new List<IMyShipWelder>();
        IMyRemoteControl _rc;
        IMyShipConnector _con;
        readonly IMyMessageProvider _inPort;   // the base answers this programmable block only: many drones, one channel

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

        string _memo = "";                     // place of the port from before a reload, used only when the batteries run out
        double _blindT = -99, _wordT = -99, _askedS;   // last run in which it docked without the signal of the port; last word of its base, also "no port"; s it waits in the corridor for her consent
        bool _stood, _free;                    // when the port was heard last: the base neither moved nor turned; nothing stood in the port or in front of it
        long _homeGrid, _relPort;              // grid of the base and the port, when it was docked there last
        MatrixD _portOn, _sawM;                // that port as seen from the middle of that grid; the grid at the last look of the sensor
        Vector3D _hullOn;                      // the same for the middle of the whole base
        Vector3D _halfOn;                      // half sizes of that grid
        double _sawT = -99;
        double _cellOn;                        // size of its cells
        MatrixD _learnM, _learnP;              // the base and its new port, seen and heard at _learnT
        double _learnT;
        readonly Dictionary<long, string> _places = new Dictionary<long, string>();      // all this for every port it knows, as it is saved
        bool _unsure, _rebuilt, _strayed;      // seen only once in another place; her size is not what it was; and she is metres away from there

        // In front of the port one more look of the sensor tells whether she stands.
        bool Looking { get { return _st == St.Dock && _unsure && !_back && _t - _sawT < 1; } }

        // By the sensor the port is not where the drone took it to be, and it is out of the corridor: round the base and from the start.
        bool Astray { get { return NoWord && _t - _sawT < 1 && (Off() > 3 || _strayed); } }
        const string AskWhy = "czekam na zgode bazy";
        const string ByMemory = "malo pradu, dokuje z pamieci";
        string _hint = "";                     // why the port is not heard
        double _hintT = -99;
        bool _lined;                           // in line with the port, close enough to go on
        double _homeT = -99, _magT = -1, _magL, _missT, _flyT, _stallT, _massT, _offT, _bestD; // _massT > 0: until then the measured mass is not to be trusted
        bool _was, _halt;                      // docked in the last run; waiting for something now
        bool _back, _brake;
        string _dbg = "";                      // the approach in numbers, for the panel

        public Program()
        {
            _inPort = IGC.UnicastListener;
            _netOn += WorkHear;
            Scan();
            int s;
            // Built from a blueprint, it brings the memory of another drone: that base and those ports are not here.
            string old = Storage ?? "";
            int own = old.LastIndexOf('@');
            bool alien = own >= 0 && old.Substring(own + 1) != Me.EntityId.ToString();
            old = alien ? "" : own >= 0 ? old.Substring(0, own) : old;
            int hash = old.IndexOf('#');
            string other = hash >= 0 ? old.Substring(hash + 1) : "";
            if (hash >= 0) old = old.Substring(0, hash);
            hash = old.IndexOf('%');
            if (hash >= 0) { foreach (var t in old.Substring(hash + 1).Split('%')) if (ReadPlace(t)) _places[_relPort] = t; old = old.Substring(0, hash); }
            hash = old.IndexOf('$');
            if (hash >= 0) { _memo = old.Substring(hash + 1); old = old.Substring(0, hash); }
            var a = old.Split('|');
            int.TryParse(a[0], out s);
            LoadRead(Me.CustomData);
            string dock = "";
            foreach (var l in (Me.CustomData ?? "").Split('\n'))
            {
                string t = l.Trim(); int e = t.IndexOf('=');
                if (e > 0 && string.Equals(t.Substring(0, e).Trim(), "DockChannel", StringComparison.OrdinalIgnoreCase)) dock = t.Substring(e + 1).Trim();
                if (dock.Length > 0) break;
            }
            if (dock.Length > 0 && dock != DockChannel) _portCh = Channel + "." + dock;
            _inJob = IGC.RegisterBroadcastListener(Channel + ".job");
            _inFix = IGC.RegisterBroadcastListener(Channel + ".fix");
            _serial = (int)(DateTime.Now.Ticks % 1000000007);      // not the number of a report from before the reload
            _auto = s / 100 % 2 == 1; bool above = s / 200 % 2 == 1; _deepIn = s / 400 % 2 == 1; _away = s / 800 % 2 == 1; _fix = _deepIn || _away; s %= 100;
            _went = _away; Recall(other);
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
            else if (s == (int)St.Build)
            {
                Enter(St.Build);
                // Between the blocks: straight back first. On the way from one to the next its tail may point at the ship: it waits for the station.
                if (!above) { _ph = Ph.Out; _blind = true; }
            }
            else if (s == (int)St.Undock || s == (int)St.Wait || s == (int)St.Home || s == (int)St.Dock) { _why = "po rekompilacji"; _lane = _portId != 0 && (s == (int)St.Undock || s == (int)St.Dock); Enter(St.Home); }
            else if (s == (int)St.Dead && !Ok(_rc)) { _why = "brak Remote Control, zabierz mnie"; Enter(St.Dead); }   // goes on braking
            else Enter(St.Idle);
            _was = Attached;
            Recall();
            OpenLog();
            Log("--- start skryptu, zapisany stan " + a[0] + (alien ? "pominiety, jest z innego drona (blueprint)" : "") + ", port na " + _portCh);
            if (alien) Save();
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        public void Save()
        {
            Storage = ((int)(_lane ? St.Dock : _st) + (_auto ? 100 : 0) + (_st == St.Build && _ph == Ph.Go ? 200 : 0) + (_fix && !_away && _st == St.Build || _deepIn ? 400 : 0) + (_away && _st == St.Build ? 800 : 0)) + "|" + _pair + "|" + Math.Round(_solo) + "|" + Seat(_been) + "|" + _portId;
            foreach (var k in _seats.Keys) if (k != _been) Storage += "|" + Seat(k);
            Storage += "$" + (_hasPort ? Frame(_port, _hull) + "|" + (long)Math.Round(_hullR * 100) + "|" + (_stood ? 1 : 0) + "|" + (_free ? 1 : 0) : _memo);
            foreach (var t in _places.Values) Storage += "%" + t;
            if (Near) Storage += "#" + NetPut("poz", _other.Hull) + NetPut("promien", _other.R);
            Storage += "@" + Me.EntityId;
        }

        // Place of a port and of the base in whole cm, directions in 1/10000: no decimal point, that one depends on the server.
        static string Frame(MatrixD m, Vector3D c)
        {
            var v = new[] { m.Translation * 100, m.Forward * 1e4, m.Up * 1e4, c * 100 };
            string t = "";
            for (int i = 0; i < 4; i++) t += (i > 0 ? "|" : "") + (long)Math.Round(v[i].X) + "|" + (long)Math.Round(v[i].Y) + "|" + (long)Math.Round(v[i].Z);
            return t;
        }

        // The numbers of Frame and those after it.
        static bool ReadFrame(string t, int count, out MatrixD m, out Vector3D c, out long[] n)
        {
            var f = t.Split('|'); n = new long[count]; m = MatrixD.Identity; c = Vector3D.Zero;
            if (f.Length != count) return false;
            for (int i = 0; i < count; i++) if (!long.TryParse(f[i], out n[i])) return false;
            Vector3D a = new Vector3D(n[3], n[4], n[5]) / 1e4, b = new Vector3D(n[6], n[7], n[8]) / 1e4;
            if (a.LengthSquared() < 0.5 || b.LengthSquared() < 0.5) return false;
            m = MatrixD.CreateWorld(new Vector3D(n[0], n[1], n[2]) / 100, a, b); c = new Vector3D(n[9], n[10], n[11]) / 100;
            return true;
        }

        // Keeps where the port is on the grid of the base.
        void Place()
        {
            if (_places.Count > 9 && !_places.ContainsKey(_relPort)) foreach (var k in _places.Keys) { _places.Remove(k); break; }
            _places[_relPort] = Frame(_portOn, _hullOn) + "|" + _homeGrid + "|" + _relPort + "|" + (long)Math.Round(_halfOn.X * 100) + "|" + (long)Math.Round(_halfOn.Y * 100) + "|" + (long)Math.Round(_halfOn.Z * 100) + "|" + (long)Math.Round(_cellOn * 100);
        }

        // The sensor sees the base, this run.
        void Base(MyDetectedEntityInfo e)
        {
            if (_relPort == _portId) { if (NoWord) Follow(e); return; }
            Thing x = _things[e.EntityId];
            if (NoWord)
            {
                // It has never stood in this port: nobody can tell whether the port is still there.
                _stood = false; _rebuilt = _strayed = true; _sawT = _t; _hull = x.C; _hullR = Math.Max(_hullR, x.H.Length());
            }
            else if (_t - _portT < 0.2 && _stood && x.Sized && e.Velocity.Length() < 0.1)
            {
                // Another port than before, and the base stands and is heard. The word may be older than what the sensor sees:
                // two of them, a second apart, must say the same of a base that has not moved in between.
                MatrixD m = e.Orientation; m.Translation = x.C;
                bool same = Alike(m, _learnM) && Alike(_port, _learnP);
                if (!same) { _learnM = m; _learnP = _port; _learnT = _portT; }
                if (!same || _portT - _learnT < 1) return;
                m = MatrixD.Invert(m);
                _portOn = _port * m; _hullOn = Vector3D.Transform(_hull, m); _halfOn = x.H; _relPort = _portId;
                Place();
            }
        }

        static bool Alike(MatrixD a, MatrixD b) { return Vector3D.Distance(a.Translation, b.Translation) < 0.05 && Vector3D.Distance(a.Forward, b.Forward) + Vector3D.Distance(a.Up, b.Up) < 0.001; }

        // What it knows of the port it has now.
        void Recall()
        {
            string t;
            if (_relPort != _portId && _places.TryGetValue(_portId, out t)) ReadPlace(t);
        }

        bool ReadPlace(string t)
        {
            long[] n;
            bool ok = ReadFrame(t, 18, out _portOn, out _hullOn, out n);
            if (ok) { _homeGrid = n[12]; _relPort = n[13]; _halfOn = new Vector3D(n[14], n[15], n[16]) / 100; _cellOn = n[17] / 100.0; }
            return ok;
        }

        // The base is silent, but the sensor sees her: from that the drone knows where the port is now, also when she has turned or moved.
        void Follow(MyDetectedEntityInfo e)
        {
            MatrixD m = e.Orientation; m.Translation = e.BoundingBox.Center;
            double dt = _t - _sawT;
            bool first = dt >= 1;                // before the second look it is not known whether she turns
            bool moves = e.Velocity.Length() >= 0.1 || !first && (Vector3D.Distance(m.Forward, _sawM.Forward) + Vector3D.Distance(m.Up, _sawM.Up)) / dt >= 0.005;
            _sawT = _t; _sawM = m; _unsure = _strayed = false;
            MatrixD port = _portOn * m;
            // Blocks added or lost at her edge since the drone was docked move the middle: then only how she is turned is sure.
            Vector3D more = (e.BoundingBox.Max - e.BoundingBox.Min) / 2 - Vector3D.Abs(m.Right) * _halfOn.X - Vector3D.Abs(m.Up) * _halfOn.Y - Vector3D.Abs(m.Forward) * _halfOn.Z;
            double off = Vector3D.Distance(port.Translation, _port.Translation), turn = Vector3D.Distance(port.Forward, _port.Forward) + Vector3D.Distance(port.Up, _port.Up);
            Thing x = _things[e.EntityId];
            Vector3D s = Vector3D.TransformNormal(port.Translation - _port.Translation, MatrixD.Transpose(m));
            // Turned by 45 degrees her sizes cannot be told from the box: what is longer one way and shorter the other looks the same.
            // Then a middle that moved by whole half cells can be either that or a base that has moved.
            _rebuilt = more.Length() > 0.2 || !x.Sized && off > 0.3 && turn <= 0.01 && Halves(s);
            if (_rebuilt)
            {
                // Still where she was, as far as can be seen: the remembered place holds, only the way round her is longer.
                if (!moves && turn <= 0.01 && Grown(x, s)) { _hullR = Math.Max(_hullR, Vector3D.Distance(_hull, x.C) + x.H.Length()); return; }
                // Not there any more: round her as she is seen now, until she is heard.
                _stood = false; _strayed = turn > 0.1 || off > more.Length() + 3;
                _hull = x.C; _hullR = Math.Max(_hullR, x.H.Length());
                return;
            }
            if (moves) _stood = false;
            else if (!first) _stood = true;
            else if (turn > 0.01 || off > 0.3) { _stood = false; _unsure = true; }
            _port = port; _hull = Vector3D.Transform(_hullOn, m); _portV = _stood ? Vector3D.Zero : (Vector3D)e.Velocity; _portW = Vector3D.Zero;
        }

        bool Halves(Vector3D s)
        {
            for (int i = 0; i < 3; i++) if (Math.Abs(s.GetDim(i)) > _halfOn.GetDim(i) || Math.Abs(Math.IEEERemainder(s.GetDim(i), _cellOn / 2)) > 0.15) return false;
            return true;
        }

        // Did only blocks at her edges move the middle of the grid by s (along her own axes)? n cells more on an axis move it
        // by n, n - 2 .. -n half cells. Anything else is a base that has moved, or nobody can tell.
        bool Grown(Thing x, Vector3D s)
        {
            if (!x.Sized || _cellOn <= 0) return false;
            for (int i = 0; i < 3; i++)
            {
                double half = _cellOn / 2, g = (x.H.GetDim(i) - _halfOn.GetDim(i)) / half, n = Math.Round(g), k = s.GetDim(i) / half, r = n + 2 * Math.Round((k - n) / 2);
                if (Math.Abs(g - n) * half > 0.1 || Math.Abs(r) > Math.Abs(n) || Math.Abs(k - r) * half > 0.15) return false;
            }
            return true;
        }

        // The port as it was before the reload, when nothing newer is known.
        void Remember()
        {
            if (_hasPort || _memo.Length == 0) return;
            string t = _memo; _memo = "";
            MatrixD m; Vector3D c; long[] n;
            if (!ReadFrame(t, 15, out m, out c, out n) || n[12] <= 0) return;
            _port = m; _hull = c; _hullR = n[12] / 100.0; _portV = _portW = Vector3D.Zero;
            _stood = n[13] == 1; _free = n[14] == 1;
            _portT = -99; _hasPort = true;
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
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;
                b.ShowOnHUD = false;
                if (b is IMyReflectorLight) ((IMyReflectorLight)b).Enabled = false;
                else if (b is IMyBatteryBlock || b is IMyReactor) ((IMyFunctionalBlock)b).Enabled = true;
            }
            for (int i = 0; i < _ants.Count; i++) { _ants[i].Enabled = true; _ants[i].EnableBroadcasting = !Attached; _ants[i].Radius = AntennaRange; }
            // The block may allow less than the setting.
            _reach = 0;
            for (int i = 0; i < _ants.Count; i++) _reach = Math.Max(_reach, _ants[i].Radius);
            if (_reach < 100) _reach = AntennaRange;
            if (Ok(_rc)) _rc.SetAutoPilotEnabled(false);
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
            catch (Exception e) { Release(true); Light(Mood.Broken); Log("BLAD SKRYPTU: " + e); WriteLog(); throw; }
        }

        void Run(string argument)
        {
            _wait += Runtime.TimeSinceLastRun.TotalSeconds;
            // Right in front of the port 20 times a second is enough: the other ticks cost next to nothing.
            // But the place of a port that flies along is read at once, 2 ticks later it is already wrong.
            LoadMeter();
            bool rest = _close && ++_tick % 3 != 0 && !_inPort.HasPendingMessage;
            // Above the limit it works less often. In flight it still has to steer: 3 times a second, in front of a moving port 10 times and at every word of the base.
            if (string.IsNullOrWhiteSpace(argument) && (rest || !(_close && _inPort.HasPendingMessage) && LoadRest(_close ? 6 : Flying ? 20 : LoadIdle))) { Echo(_panel); return; }
            _dt = _wait; _wait = 0;
            _t += _dt;
            // Seen in the game: a server lets a grid far from all players stand still, 54 min in the middle of a flight. Afterwards the batteries
            // pay for all that time at once, and what waits in the radio is as old.
            if (_dt > 10)
            {
                Log("PRZERWA: serwer nie uruchamial skryptu przez " + _dt.ToString("0") + " s");
                while (_inPort.HasPendingMessage) _inPort.AcceptMessage();
            }
            Listen();
            ListenJob();
            // Close to the ship it repairs, inside the sphere the drone otherwise flies round: out only straight away from her.
            if (_hasPort) _deepIn = !Attached && (_deepIn || _fix && !_away && _st == St.Build) && Vector3D.Distance(_p, _hull) < _hullR + Clearance - 4;
            Remind();
            AskTurn();
            if (_t - _scanT > 10) Scan();
            // Just let go of the port, by hand or by itself: the measured mass is still that of both ships.
            bool held = Attached;
            if (_was && !held) { _mass = _solo; _massT = _t + 0.2; }
            _was = held;
            bool weigh = _massT > 0 && _t >= _massT;
            if (weigh) _massT = 0;
            bool sec = weigh || _t - _slowT >= 1;
            if (sec) { _slowT = _t; Slow(); }
            // Standing still it needs no forces, only now and then the numbers for the panel.
            if (sec || _wantOut || held && _seat && Fresh || _st != St.Docked && _st != St.Idle) Measure();      // Seat() needs how it is turned now
            Seat(held);
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower());
            if (Flying) Watch();
            See();
            Step();
            Magnet();
            if (sec || _st != _radioSt) Radio();
            Note(argument);
            // The mother ship stops turning while it hears this.
            // Without asking it only says that it is here: the base finds out where it is docked and keeps a connector for it.
            bool way = _st == St.Undock || _st == St.Dock || _lane, fixing = _fix && !_away && (_st == St.Build || _st == St.Wait) || _deepIn && _st == St.Home, ask = _wantOut || way || fixing || _st == St.Home;
            if (_con != null && (_st != _toldSt || _t - _askT >= (ask ? 1 : 4)))
            {
                _askT = _t; _toldSt = _st;
                long here = Mate(), port = here != 0 ? here : _portId != 0 ? _portId : _been;      // after a reload it knows only the old one
                IGC.SendBroadcastMessage(_portCh + ".dron", new MyTuple<long, long, long, int>(_con.EntityId,
                    here != 0 && here != _portId ? -1 : Lone ? 0 : _pair, port, (ask ? 1 : 0) + (way ? 2 : 0) + (fixing ? 16 : 0) + (here == 0 && port != 0 && _seats.ContainsKey(port) ? 4 : 0)));
                // One by one the ports where it has stood: the base may give it any of them.
                if (_seats.Count > 0 && !way && (here == 0 || here == _portId))
                    IGC.SendBroadcastMessage(_portCh + ".dron", new MyTuple<long, long, long, int>(_con.EntityId, _pair, SeatNo(_tellSeat++ % _seats.Count), 8));
            }
            if (sec) { Tell(); Light(Feel()); }
            Echo(_panel);                // every run: the game clears the panel before each one
            // Near a port that moves it runs often: the position comes by radio and must not be old. At a base that stands still 6 times a second will do.
            _close = (_st == St.Dock || _st == St.Undock) && (!_hasPort || Out() < 15 && (PointV(_p).Length() > 0.05 || _portW.Length() > 0.001));
            Runtime.UpdateFrequency = _close ? UpdateFrequency.Update1
                : _st == St.Idle || _st == St.Docked && !_wantOut && (!_auto || !_turn || _why.StartsWith("dyzur")) ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }

        // The antenna sends as far as the farthest one that has to hear the drone. In the port the messages go through the connector.
        void Radio()
        {
            _radioSt = _st;
            // Somebody asks for help, or it works for him: he has to hear the answer.
            double call = _st != St.Dead ? Farthest() : 0;
            bool on = _st != St.Docked || _wantOut || call > 0;
            double r = AntennaRange;
            if (_st != St.Dead && _hasPort && _t - _portT < 10)
            {
                r = Vector3D.Distance(_p, _hull) + _hullR;
                if (!_fix && (_st == St.Build || _st == St.Wait && _auto)) r = _hasJob && _t - _jobT < 10 ? Math.Max(r, Vector3D.Distance(_p, _site) + _siteR) : AntennaRange;
                r = Math.Min(AntennaRange, Math.Ceiling((Math.Max(r, call) + AntennaSpare) / 100) * 100);
            }
            for (int i = 0; i < _ants.Count; i++)
            {
                var a = _ants[i];
                if (!Ok(a)) continue;
                if (a.EnableBroadcasting != on) a.EnableBroadcasting = on;
                // Farther at once, nearer now and then: every change goes over the network.
                if (!on || r <= a.Radius + 1 && (r >= a.Radius - 1 || _t - _rangeT < 5)) continue;
                a.Radius = (float)r; _rangeT = _t;
            }
        }
        St _radioSt = St.Idle;
        double _rangeT = -99;

        bool _close;
        int _tick;
        double _wait;                          // time since the last run that did something

        bool Flying { get { return _st == St.Undock || _st == St.Wait || _st == St.Home || _st == St.Dock || _st == St.Build; } }

        static bool Ok(IMyTerminalBlock b) { return b != null && !b.Closed && b.IsFunctional; }

        void Enter(St s)
        {
            if (!Flying) _flyT = _t;
            _look = s == St.Home;
            _lane = _look && (_lane || _st == St.Undock || _st == St.Dock);      // until a message tells where it really is
            _oddT = -1; _tripT = 0;
            if (s == St.Undock) _did = false;
            _st = s; _stT = _t; _back = false; _missT = 0; _magT = -1; _stallT = _offT = 0; _bestD = 99; _lined = false; _dbg = ""; _askedS = 0;
            if (s != St.Docked) _wantOut = false;
            if (Ok(_con) && _con.ThrowOut) _con.ThrowOut = false;
            Release(s != St.Docked);
            if (s == St.Build) { _went = true; _ph = Ph.Go; _phT = _idleT = _t; _at = -1; _creep = 0; _blind = false; _outD = 0; _heldT = _t; }
            if (s == St.Docked) { _loadT = _t; _invT = -99; _loadNext = 0; _clean = false; }
            if (Flying && Ok(_rc)) { _rc.SetAutoPilotEnabled(false); _rc.DampenersOverride = false; }
            if (s == St.Docked) _tries = 0;
            Save();
        }

        // Overrides off. on: the drone flies or hangs in space by itself; otherwise it is parked in the port,
        // where running thrusters and gyros would push the mother ship.
        void Release(bool on)
        {
            _thrT = 0; _set.Clear(); _gx = float.NaN;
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
            if (c == "start")
            {
                if (_st != St.Docked && _st != St.Wait && _st != St.Build) { _why = "start dziala z portu albo obok bazy"; return; }
                _auto = true; _home = ""; _why = ""; _idleT = _t; Save();
            }
            else if (c == "reset") { _serial++; Say(false, -1, 9); Say(true, -1, 9); _why = "stacja i baza zapomnialy zgloszone bloki"; }
            else if (c == "wylot")
            {
                _auto = false;
                if (_st != St.Docked) { _why = "wylot dziala tylko z portu"; return; }
                string no = NotReady();
                if (no != null) { _why = no; return; }
                _wantOut = true;
            }
            else if (c == "dock")
            {
                _wantOut = _auto = false;
                if (_st == St.Build) { _home = "rozkaz"; Save(); return; }        // out from between the blocks first
                // The connector decides, not the state: that may be a run behind.
                if (Attached) { if (_st != St.Docked) { _why = ""; Enter(St.Docked); } return; }
                _why = "rozkaz"; _tries = 0; _homeT = _t;
                Enter(St.Home);
            }
            else if (c == "stop")
            {
                _wantOut = _auto = false; _why = "stop";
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
                : _charge < ReadyCharge ? Charging : null;
        }
        const string Charging = "bateria sie laduje";

        // ---------- port ----------

        // It has no base yet, or its base is silent while it wants to dock (its programmable block may be a new one): the first base that answers will do.
        // Only PBs of the same owner or faction can answer: the game delivers no radio of strangers.
        bool Lone { get { return !Attached && (_pair == 0 && !_lane && _st != St.Dock && _st != St.Undock || _st == St.Home && !_lane && !_went && _t - _portT > 10 && _t - _homeT > 10); } }

        string _portCh = Channel;              // the channel of the port: with a line DockChannel its name is added

        void Listen()
        {
            // In the port only the ship it is docked to counts, and the drone remembers that base.
            // Away from it only the remembered one; it may give another connector when a ship took the old one.
            long here = Flying ? 0 : Mate();      // docking by itself must not change the base it belongs to
            while (_inPort.HasPendingMessage)
            {
                var m = _inPort.AcceptMessage();
                if (NetHear(m) || TakeOther(m) || m.Tag != _portCh + ".port") continue;
                if (!(m.Data is MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)) { _hint = "odebrane dane sa w innym formacie, skrypt nadawcy jest z innej wersji"; _hintT = _t; continue; }
                var d = (MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)m.Data;
                long id = d.Item6.Item3;
                if (here != 0 ? id != here : d.Item6.Item5 != _pair && !Lone)
                {
                    _hint = here != 0 ? "slysze baze, czekam, az wybierze ten connector" : "slysze inna baze niz moja, dock poprosi ja o port";
                    _hintT = _t;
                    continue;
                }
                _wordT = _t;
                // In the corridor the axis must not jump to another connector.
                if ((_st == St.Dock || _st == St.Undock || _lane) && _portId != 0 && id != _portId)
                {
                    // The base goes back to the port the drone stands at. If it does not, that port is gone.
                    if (_oddT < 0 || _t - _oddL > 3) _oddT = _t;
                    _oddL = _t;
                    _held = _works = false;       // until the base speaks of this port again: no approach
                    continue;
                }
                if (id == 0) { _held = _works = false; continue; }      // its port is gone and there is no other: what was agreed before does not count
                _oddT = -1;
                bool moved = _pair != d.Item6.Item5;      // another base: nothing of the old one stays
                if (moved) { _pair = d.Item6.Item5; _homeGrid = _relPort = 0; _places.Clear(); _memo = ""; _seat = true; }      // docked there: Seat() notes her grid again
                _port = d.Item1; _portV = d.Item2; _portW = d.Item3; _hull = d.Item4; _hullR = d.Item5;
                _held = d.Item6.Item1; _works = d.Item6.Item2; _portId = id; _guest = d.Item6.Item4;
                Recall();
                _b0 = d.Item6.Item6.X; _b1 = d.Item6.Item6.Y;
                _portT = _t; _hasPort = true; _new = true; _hintT = -99; _rebuilt = _strayed = _unsure = false;
                _stood = _portV.Length() < 0.1 && _portW.Length() < 0.005; _free = Open && !Barred;
                if (moved) Save();
            }
            // On its way out by the old axis it goes on: a new port it takes after that.
            if (_oddT >= 0 && !(_st == St.Dock && _back && NoWord) && _t - _oddT > 15 && _t - _oddL < 3 && _t - _portT > LostAfter && !Attached && (_st == St.Dock || _st == St.Undock || _lane)) { _oddT = -1; _why = "moj port zniknal, zabierz mnie"; Enter(St.Dead); }
            // Between messages the port moves on with its last known motion, but not turning for long:
            // after LostAfter seconds of silence nothing flies by this guess any more.
            if (_hasPort && !_new && _dt > 0)
            {
                if (!Fresh)
                {
                    _portW = Vector3D.Zero;
                    if (_stood) _portV = Vector3D.Zero;      // a trace of speed would add up to metres
                }
                // Not farther than LostAfter seconds, also when the server left out a whole hour: then the place stays where it is.
                double dt = MathHelper.Clamp(LostAfter - (_t - _dt - _portT), 0, _dt);
                Vector3D step = PointV(_hull) * dt, p = _port.Translation;
                double w = _portW.Length();
                if (w > 1e-6)
                {
                    MatrixD r = MatrixD.CreateFromAxisAngle(_portW / w, w * dt);
                    _port = MatrixD.CreateWorld(p, Vector3D.TransformNormal(_port.Forward, r), Vector3D.TransformNormal(_port.Up, r));
                }
                _port.Translation = p + _portV * dt;
                _hull += step;
                if (_t - _portT > LostAfter) _portV = Vector3D.Zero;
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
            _been = _relPort = _portId;
            var grid = _con.OtherConnector.CubeGrid;
            MatrixD at = grid.WorldMatrix.GetOrientation(); at.Translation = grid.WorldAABB.Center;
            // The port as it is now, as the base works it out; what came by radio is older. Only how far the middle of the base is from it comes from there.
            var c = _con.OtherConnector; MatrixD face = m;
            Vector3I f = Base6Directions.GetIntVector(c.Orientation.Forward), size = c.Max - c.Min + Vector3I.One;
            face.Translation += m.Forward * (Math.Abs(f.X * size.X + f.Y * size.Y + f.Z * size.Z) * grid.GridSize * 0.5);
            _homeGrid = grid.EntityId; _portOn = face * MatrixD.Invert(at); _hullOn = Vector3D.Transform(Vector3D.Transform(_hull, MatrixD.Invert(_port)), _portOn);
            _cellOn = grid.GridSize;
            _halfOn = (Vector3D)(grid.Max - grid.Min + Vector3I.One) * grid.GridSize / 2;
            Place();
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

        // m from the axis of the port; far off when it is behind the port or beyond the outer end.
        double Off()
        {
            double d = Out();
            return d < -1 || d > StandDist() + 5 ? 1e9 : (_p - _port.Translation - _port.Forward * d).Length();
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

        // Hardly any power and no signal of this port: it may move by what it remembers.
        bool NoWord { get { return !Fresh && Flying && _charge < SosCharge && _hasPort && _portId != 0; } }

        // The base is silent too: waiting is over, it docks where the port was last. While she speaks, but not of this port, it must not.
        bool Blind { get { return NoWord && _t - _wordT > 3; } }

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
            _scanT = _t; _thrT = 0; _set.Clear();
            _thr.Clear(); _gyros.Clear(); _bats.Clear(); _ants.Clear(); _beacons.Clear(); _welders.Clear(); _lights.Clear(); _sens.Clear();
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
                else if (b is IMyInteriorLight) { if (!b.CustomName.Contains("Ignore")) _lights.Add((IMyInteriorLight)b); }
                else if (b is IMySensorBlock) { if (UseSensor && !b.CustomName.Contains("Ignore")) { _sens.Add((IMySensorBlock)b); SetSensor((IMySensorBlock)b); } }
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
            if (!Flying || _outC <= 0) { _outT = _t; _outC = _charge; }
            if (Ok(_rc) && _massT <= 0) _mass = Math.Max(1, _rc.CalculateShipMass().PhysicalMass);
            if (Mate() == 0 && _massT <= 0) { if (Ok(_rc)) _solo = _mass; else _mass = _solo; }
            if (_st == St.Docked) Charge();
            // After a recompile, and when the settings of the server have changed.
            if (_holds.Count == 0) Inventories(); else Times();
            string room = Room.ToString("0.0") + " m3, " + (MaxKg / 1000).ToString("0.0") + " t";
            if (room != _roomTxt && _holds.Count > 0) { _roomTxt = room; Log("LADOWNOSC " + room); }
        }
        string _roomTxt = "";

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
            if (_t >= _thrT) Thrusters();
            double low = double.MaxValue;
            for (int k = 0; k < 6; k++) low = Math.Min(low, _force[k]);
            _weak = low < 1;
            _acc = low * MaxPush / _mass;
        }

        double _thrT;                          // next look at the thrusters and gyros
        readonly List<int> _side6 = new List<int>();       // of each thruster: which way it pushes
        readonly List<float> _set = new List<float>();     // of each thruster: the override it has
        float _gx = float.NaN, _gy, _gz;                   // turning told to the gyros, NaN = tell them again

        // Every question to a block costs the server time: asked twice a second, remembered in between.
        void Thrusters()
        {
            _thrT = _t + 0.5; _gx = float.NaN;
            for (int k = 0; k < 6; k++) _force[k] = 0;
            _thrOk = 0; _gyroOk = 0; _side6.Clear(); _set.Clear();
            for (int i = 0; i < _thr.Count; i++)
            {
                if (!Ok(_thr[i])) { _side6.Add(0); _set.Add(0); continue; }
                int side = Side(_thr[i]);
                _side6.Add(side); _set.Add(_thr[i].ThrustOverridePercentage);
                if (Usable(_thr[i])) { _thrOk++; _force[side] += _thr[i].MaxEffectiveThrust; }
            }
            for (int i = 0; i < _gyros.Count; i++) if (Usable(_gyros[i])) _gyroOk++;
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
                _why = "przejales stery"; _auto = false;
                Enter(St.Idle);
                return;
            }
            if (_charge < SosCharge) Remember();
            if ((_st == St.Home || _halt && !(_st == St.Dock && _why == AskWhy)) && _charge < (_hasPort && _portId != 0 ? LastCharge : SosCharge)) { _why = "malo pradu, zabierz mnie"; Enter(St.Dead); return; }
            if (_st == St.Undock && _halt && Blind && !Attached) { _why = ByMemory; Enter(St.Home); return; }
            if (_st != St.Wait && _st != St.Build) return;
            bool weak = _charge < HomeCharge || _charge - BackCharge < SosCharge + 0.1;
            // Not one block done there: the way is too long for these batteries, it does not try that again.
            if (weak && _fix && _away && !_did && _home.Length == 0 && Vector3D.Distance(_other.Hull, _hull) > _reach)
            {
                _noFar = Math.Min(_noFar, 0.95 * Vector3D.Distance(_other.Hull, _hull));
                Log("ZA DALEKO na baterie: " + Km(_noFar)); WorkEnd("za daleko na baterie drona");
            }
            string home = weak ? "malo pradu" : _thrOk < _thrAtStart ? "uszkodzony silnik" : null;
            if (home == null && _st == St.Build) home = !Welder() ? "uszkodzona spawarka" : _t - Math.Max(_jobT, 0) > 20 && !Cruising ? _fix ? "nie slysze statku do naprawy" : "nie slysze stacji budowy" : null;
            if (home != null) { if (_st == St.Build) { if (_home.Length == 0) _home = home; } else { _why = home; Enter(St.Home); } }
        }

        // ---------- states ----------

        void Step()
        {
            _halt = _st == St.Wait; _tau = Tau;
            switch (_st)
            {
                case St.Build:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    Build();
                    break;

                case St.Idle:
                    if (Ok(_con) && _con.Status == MyShipConnectorStatus.Connected) { _why = ""; Enter(St.Docked); }
                    break;

                case St.Docked:
                    if (!Ok(_con) || _con.Status != MyShipConnectorStatus.Connected) { _why = "odpiety recznie"; Enter(St.Idle); break; }
                    if (!_clean) { if (_t >= _scrapT) { _scrapT = _t + 0.5; _clean = !Scrap(); } if (!_clean) break; }
                    // One kind after another without a break; with nothing to load a look once a second.
                    if (_auto && !_wantOut && _t >= _loadNext) { _moved = false; Load(); _loadNext = _moved ? 0 : _t + 0.9; }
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
                        _thrT = 0; Slow(); Measure();
                        string bad = NotReady();
                        if (bad != null) { _why = bad; Enter(St.Docked); break; }
                        _con.Disconnect();
                        break;
                    }
                    if (Astray) { _why = ByMemory; Enter(St.Home); _look = _lane = false; Save(); break; }
                    if (Corridor(true)) { _off = _p - _hull; Enter(St.Wait); }
                    break;

                case St.Wait:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    if (_junk && Dump()) break;
                    if (_auto && _t - _stT > 0.1)
                    {
                        string bad2 = Blocked();
                        if (bad2 == null && _fix && !ShipSteady && !Cruising) bad2 = "czekam, az statek stanie";
                        if (bad2 == null) { _why = _home = ""; Enter(St.Build); break; }
                        _why = bad2;
                        if (_t - _stT > 30) { Enter(St.Home); break; }
                    }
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
                    bool blind = Blind;
                    // Reloaded in the corridor, and the base speaks only of other ports: out along the old axis first, then any port will do.
                    if (_look && _lane && NoWord && !blind)
                    {
                        _look = _lane = false; Save();
                        if (InLane()) { KeepRoll(); Enter(St.Dock); _back = true; break; }
                    }
                    if (!Fresh && !blind)
                    {
                        // Far away the base cannot be heard: back to where it was.
                        double way = Vector3D.Distance(_p, _hull), stop = _hullR + 150;
                        if (_went && _hasPort && way > stop + 20) { _why = "wracam w zasieg bazy"; GoTo(_hull + (_p - _hull) * (stop / way), Vector3D.Zero); Aim(_n, Vector3D.Zero); break; }
                        _went = false;
                        Lost(); _halt = true; _why = "czekam na sygnal portu"; break;
                    }
                    if (!blind) _went = false;
                    if (_look)
                    {
                        _look = _lane = false;
                        Save();
                        // Already in the corridor: out along its axis, and only when that way is free.
                        if (InLane()) { KeepRoll(); Enter(St.Dock); _back = true; if (blind) _blindT = _t; break; }
                    }
                    if (_why.StartsWith("czekam") || _why.StartsWith("wracam w") || _why == ByMemory) _why = "";        // said again below when it is still so
                    if (blind) _why = ByMemory;
                    // The remembered place may be inside her by now.
                    if (blind && _rebuilt && !_stood)
                    {
                        _halt = true; _why = _relPort == _portId ? "czekam na sygnal, baza przebudowana" : "czekam na sygnal, nie znam tego portu";
                        Vector3D from = _p - _hull; double far = from.Length(), keep = _hullR + Clearance + 7;
                        GoTo(far > 1 && far < keep ? _hull + from * (keep / far) : _p, Vector3D.Zero); Aim(_n, Vector3D.Zero);
                        break;
                    }
                    Vector3D f = _port.Forward, q = _port.Translation + f * StandDist(), qv = PointV(q);
                    GoTo(q, qv);
                    Aim(-f, Vector3D.Zero);
                    if (Vector3D.Distance(_p, q) > 1.5 || (_v - qv).Length() > 0.3 || Vector3D.Dot(_n, f) > -0.998) break;
                    // By its last speed a moving base is soon metres from where the drone thinks: it goes along beside her and waits.
                    if (blind && !_stood) { _halt = true; _why = "czekam na sygnal, baza byla w ruchu"; break; }
                    // Something stood in the port: only the sensor can tell that it is gone.
                    if (blind && !_free && _eyes <= 0) { _halt = true; _why = "czekam na sygnal, port byl zajety"; break; }
                    if (!blind && (!Open || Barred)) { _halt = true; _why = Open ? "czekam: wylot z portu zasloniety" : "czekam: port zajety albo bez pradu"; break; }
                    if (!blind && !Steady) { _halt = true; _why = "czekam, az baza przestanie sie obracac"; break; }
                    KeepRoll();
                    if (_seats.ContainsKey(_portId)) _upLocal = _seats[_portId];      // there it fits for sure
                    // A new port: square to the blocks of the base, the nearest of the four ways.
                    else _upLocal = Math.Abs(_upLocal.X) > Math.Abs(_upLocal.Y) ? new Vector3D(Math.Sign(_upLocal.X), 0, 0) : new Vector3D(0, _upLocal.Y < 0 ? -1 : 1, 0);
                    Enter(St.Dock);
                    if (blind) _blindT = _t;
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
                    if (Astray) { Enter(St.Home); _look = _lane = false; Save(); break; }
                    bool deaf = Blind;
                    if (deaf && Looking) { Drive(-_v); Aim(_n, Vector3D.Zero); break; }
                    if (deaf && _stood) { _blindT = _t; if (!_back && !_why.EndsWith(" przed portem")) _why = ByMemory; }
                    else if (!Fresh) GiveUp("zgubiony sygnal portu, odlatuje");
                    // Heard again, and the port is not where it was: from the start.
                    else if (_t - _blindT < 5 && Off() > 3) { Enter(St.Home); _look = _lane = false; Save(); break; }
                    else if (!Open) GiveUp("port zajety albo bez pradu, odlatuje");
                    else if (_b0 < Out()) GiveUp("cos stoi przed portem, odlatuje");
                    // Heard again a moment ago: the base needs its time to promise that it does not turn.
                    else if (Steady) { _askedS = 0; if (_why == ByMemory || _why == AskWhy) _why = ""; }
                    else if (_t - _blindT > 8 || _portW.Length() >= 0.005 || _askedS > 5) GiveUp("baza sie rusza, odlatuje");
                    else if (!_back)
                    {
                        _askedS += _dt; _halt = true; _why = AskWhy;
                        Drive(PointV(_p) - _v); Aim(_n, Vector3D.Zero);
                        break;
                    }
                    // Held by the magnet of the port: since when. A contact that comes and goes counts as one.
                    bool near = !_back && _con.Status == MyShipConnectorStatus.Connectable;
                    long o = near ? Other() : 0;
                    if (o != 0 && o != _portId) { GiveUp("to nie moj port, odlatuje"); near = false; }
                    if (near) { _magL = _t; if (_magT < 0) _magT = _t; } else if (_t - _magL > 1) _magT = -1;
                    if (Corridor(_back) && _back) { Enter(St.Home); _look = _lane = false; Save(); break; }
                    // Measured in this run: straight enough, or 3 s in the magnet, then it will not get any straighter.
                    if (near && !_back && (_lined || _t - _magT > 3)) _con.Connect();
                    if (_magT >= 0 && _t - _magT > 8 && !Attached) GiveUp("port nie zapina, poprawiam podejscie nr " + (_tries + 2));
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
            // The last metres as brisk as beside the blocks: a few cm off, a weak push hardly moves it.
            bool near = !leave && d < 6;
            if (near) _tau = LaneTau;
            Vector3D lat = x - f * d, side = lat * (near ? -0.8 : -0.4);
            double off = lat.Length(), l = side.Length(), lean = Vector3D.Dot(_n, -f), want;
            if (l > 1) side /= l;
            Aim(-f, up);
            if (leave)
            {
                if (_t - _portT > LostAfter && !NoWord)
                {
                    // Nobody knows any more where the port and the obstacle are.
                    _halt = true; _why = "czekam na sygnal portu";
                    Drive(-_v);
                    return false;
                }
                if (_b1 > Out() && !NoWord)
                {
                    // The way out is barred: stands still beside the base until it is free.
                    _halt = true; _why = "czekam: droga od portu zaslonieta";
                    Drive(side - u);
                    return false;
                }
                if (_why.StartsWith("czekam")) _why = "";
                want = d < 3 ? 1.5 : CorridorSpeed;
                if (Barrier(f, MathHelper.Clamp(StandDist() - Out(), 1, 20), u)) { _halt = true; _why = "czekam: " + _inWay + " przed portem"; want = d < 2 && _flee < 0 ? 0 : _flee * 3; }
                Drive(f * Math.Min(want, 0.6 + _acc * (_t - _stT)) + side - u);
                return Vector3D.Dot(_p - _port.Translation, f) > StandDist() - 1;
            }
            // Gentle braking on the last 6 m: real speed runs about a second behind the wanted one, and it has to be centred by then.
            want = -Math.Min(CorridorSpeed, Math.Sqrt(DockSpeed * DockSpeed + 2 * Math.Min(0.15, 0.2 * _acc) * Math.Max(0, Math.Min(d, 6) - 1.5) + 2 * Math.Min(0.4, 0.25 * _acc) * Math.Max(0, d - 6)));
            // Not in line yet: wait there. The room for error shrinks towards the port.
            // 2 m before the port it stops until it is centred: a block may stand right beside the last metres.
            double tol = d > 2.5 ? 0.15 + 0.05 * d : d > 1.5 ? 0.04 : 0.1, roll = Vector3D.Dot(_g, up);
            bool held = Ok(_con) && _con.Status == MyShipConnectorStatus.Connectable;
            _lined = off < tol && lean > 0.998 && (d > 8 || roll > 0.998);
            // Seen in the game: it hung there for good, a few cm off. Nearly in line for 4 s: on it goes all the same, the magnet forgives that much.
            _offT = !_lined && off < 0.3 && lean > 0.98 && roll > 0.98 ? _offT + _dt : 0;
            bool go = _lined || _offT > 4;
            _dbg = "Podejscie: " + d.ToString("0.00") + " m do portu, bok " + off.ToString("0.00") + " m, kat " + (Math.Acos(Math.Min(1, lean)) * 57.3).ToString("0.0")
                + ", obrot " + (Math.Acos(MathHelper.Clamp(roll, -1, 1)) * 57.3).ToString("0.0") + (held ? ", MAGNES" : go ? ", w osi" : ", ustawia sie");
            if (held) { Drive(side - u); return false; }        // the magnet has it: Step locks the connector
            if (!go) want = 0;
            else
            {
                if (!_lined) want = Math.Max(want, -0.1);
                // From the face on slowly until the magnet catches: where that is, is not known for sure.
                if (d < 0.5) want = Math.Max(want, -0.15);
                if (d < -PastFace) want = 0;
            }
            // On the last 6 m: time without getting 3 cm closer while it wants to go on. Under a metre: time of waiting.
            if (d > 3 && Barrier(-f, d, u)) { _halt = true; _why = "czekam: " + _inWay + " przed portem"; want = -_flee * 3; }
            else if (_why.EndsWith(" przed portem")) _why = "";
            bool moving = want < 0;
            if (d >= 6) { _missT = 0; _bestD = d; }
            else if (moving)
            {
                if (d < _bestD - 0.03) { _bestD = d; _missT = 0; } else _missT += _dt;
                if (_missT > 2 && d < 0.5) want = 0;            // stopped by the port itself: no pushing, out and again
            }
            _stallT = d < 1 && !moving ? _stallT + _dt : 0;
            Drive(f * want + side - u);
            if (_missT > 5 || _stallT > 15 || _t - _stT > 180)
                GiveUp("poprawiam podejscie nr " + (_tries + 2));
            return false;
        }

        // ---------- flying ----------

        // To a point that moves with velocity pv, round the mother ship.
        void GoTo(Vector3D q, Vector3D pv)
        {
            Vector3D e = q - _p;
            double d = e.Length(), a = 0.55 * _acc, lag = 1.5;
            double sp = Math.Min(TopSpeed, Math.Sqrt(a * a * lag * lag + 2 * a * d) - a * lag);
            Vector3D want = d > 0.01 ? e / d * sp : Vector3D.Zero;
            Drive(Dodge(Clear(want + pv, d), d) - _v);
        }

        // Round the ships it knows.
        Vector3D Clear(Vector3D vel, double ahead) { return AvoidOther(AvoidSite(Avoid(vel, ahead), ahead), ahead); }

        Vector3D Avoid(Vector3D vel, double ahead) { return _hasPort ? Round(vel, ahead, _hull, _hullR + Clearance, PointV(_hull), _deepIn || _fix && !_away && _st == St.Build) : vel; }

        // The other ship it has repaired, as long as it is known where she is.
        Vector3D AvoidOther(Vector3D vel, double ahead) { return Near ? Round(vel, ahead, _other.Hull, _other.R + Clearance, _other.V, true) : vel; }

        // The station with everything built there stands still.
        Vector3D AvoidSite(Vector3D vel, double ahead) { return _hasStn ? Round(vel, ahead, _stn, _stnR, Vector3D.Zero, true) : vel; }

        // Turns a wanted velocity aside when it leads through a sphere at c that moves with velocity bv.
        // strict: inside it only straight away from its centre.
        Vector3D Round(Vector3D vel, double ahead, Vector3D c, double R, Vector3D bv, bool strict)
        {
            Vector3D w = vel - bv, q = _p - c;
            double dist = q.Length(), s = w.Length();
            if (dist < 1 || s < 0.01) return vel;
            Vector3D qn = q / dist, wn = w / s;
            if (dist < R - 4) return !strict && Vector3D.Dot(qn, wn) > 0.3 ? vel : bv + qn * 3;   // inside the sphere: straight out first
            double along = -Vector3D.Dot(q, wn);
            if (along <= 0 || along > ahead) return vel;
            Vector3D miss = q + wn * along;
            if (miss.Length() >= R) return vel;
            Vector3D m = miss.Length() > 0.5 ? miss : Vector3D.CalculatePerpendicularVector(qn);
            m = Perp(m, qn);
            double sin = Math.Min(1, R / dist), cos = Math.Sqrt(1 - sin * sin);
            double slow = dist < 3 * R ? Math.Min(s, Math.Max(3, Math.Sqrt(0.55 * _acc * R))) : s;
            return bv + (m * sin - qn * cos) * slow;
        }

        // ---------- what the sensor sees ----------

        class Thing { public Vector3D C, V, H; public MatrixD M; public bool Sized; public double T; public string Name; }   // a box: centre, velocity, half sizes, its axes
        readonly List<IMySensorBlock> _sens = new List<IMySensorBlock>();
        readonly List<MyDetectedEntityInfo> _seen = new List<MyDetectedEntityInfo>();
        readonly Dictionary<long, Thing> _things = new Dictionary<long, Thing>();
        readonly List<long> _gone = new List<long>();
        double _eyes, _seeT = -99, _rockT = -99, _wayT = -99, _barT, _size = 5;    // range of the sensor, 0 = none; last look; rock near; something in the way: last time, for how long; radius of the drone with SensorGap
        string _inWay = "";

        void SetSensor(IMySensorBlock s)
        {
            float r = s.MaxRange;
            if (s.LeftExtend != r) s.LeftExtend = r;
            if (s.RightExtend != r) s.RightExtend = r;
            if (s.TopExtend != r) s.TopExtend = r;
            if (s.BottomExtend != r) s.BottomExtend = r;
            if (s.FrontExtend != r) s.FrontExtend = r;
            if (s.BackExtend != r) s.BackExtend = r;
            if (!s.DetectSmallShips) s.DetectSmallShips = true;
            if (!s.DetectLargeShips) s.DetectLargeShips = true;
            if (!s.DetectStations) s.DetectStations = true;
            if (!s.DetectAsteroids) s.DetectAsteroids = true;
            if (!s.DetectPlayers) s.DetectPlayers = true;
            if (s.DetectFloatingObjects) s.DetectFloatingObjects = false;
            if (s.DetectSubgrids) s.DetectSubgrids = false;
            if (!s.DetectOwner) s.DetectOwner = true;
            if (!s.DetectFriendly) s.DetectFriendly = true;
            if (!s.DetectNeutral) s.DetectNeutral = true;
            if (!s.DetectEnemy) s.DetectEnemy = true;
            if (s.PlayProximitySound) s.PlayProximitySound = false;
        }

        // The sensor looks 6 times a second. In the port it is off.
        void See()
        {
            for (int i = 0; i < _sens.Count; i++) if (Ok(_sens[i]) && _sens[i].Enabled != Flying) _sens[i].Enabled = Flying;
            if (!Flying) { _things.Clear(); _eyes = 0; _barT = 0; return; }
            _barT = _t - _wayT < 0.5 ? _barT + _dt : 0;
            if (_t - _seeT < 0.15) return;
            _seeT = _t; _eyes = 0;
            for (int i = 0; i < _sens.Count; i++)
            {
                var s = _sens[i];
                if (!Ok(s) || !s.IsWorking) continue;
                _eyes = Math.Max(_eyes, s.MaxRange);
                _seen.Clear(); s.DetectedEntities(_seen);
                for (int k = 0; k < _seen.Count; k++)
                {
                    Keep(_seen[k]);
                    if (_seen[k].EntityId == _homeGrid && _portId != 0 && _hasPort && _sawT != _t) Base(_seen[k]);
                }
            }
            var own = Me.CubeGrid.WorldVolume;
            _size = own.Radius + Vector3D.Distance(own.Center, _p) + SensorGap;
            // Behind it, or out of sight for a moment on the way round it.
            _gone.Clear();
            foreach (var x in _things) if (_t - x.Value.T > 20) _gone.Add(x.Key);
            for (int i = 0; i < _gone.Count; i++) _things.Remove(_gone[i]);
        }

        void Keep(MyDetectedEntityInfo e)
        {
            // The game tells neither where the rock begins nor on which side it is.
            if (e.Type == MyDetectedEntityType.Asteroid || e.Type == MyDetectedEntityType.Planet) { _rockT = _t; return; }
            Thing x;
            if (!_things.TryGetValue(e.EntityId, out x)) _things[e.EntityId] = x = new Thing();
            x.C = e.BoundingBox.Center; x.V = e.Velocity; x.T = _t; x.Name = e.Name ?? "";
            x.H = (e.BoundingBox.Max - e.BoundingBox.Min) / 2; x.M = MatrixD.Identity; x.Sized = false;
            // The box lies along the axes of the world and is too big when the ship does not: back to the box of the ship itself.
            // World sizes = sizes of the ship * absolute values of its axes; near 45 degrees that cannot be turned round.
            Vector3D a = Vector3D.Abs(e.Orientation.Right), b = Vector3D.Abs(e.Orientation.Up), c = Vector3D.Abs(e.Orientation.Backward);
            double det = Vector3D.Dot(a, b.Cross(c));
            if (Math.Abs(det) < 0.1) return;
            var h = new Vector3D(Vector3D.Dot(x.H, b.Cross(c)), Vector3D.Dot(x.H, c.Cross(a)), Vector3D.Dot(x.H, a.Cross(b))) / det;
            if (h.X < 0.1 || h.Y < 0.1 || h.Z < 0.1) return;
            x.H = h; x.M = e.Orientation; x.Sized = true;
        }

        // The base, the station and the ship under repair, with all that is docked there: the drone knows their places and has work right beside them.
        bool Known(Thing x, Vector3D c)
        {
            return _hasPort && Vector3D.Distance(c, _hull) < _hullR && (x.V - PointV(c)).Length() < 1
                || _hasStn && Vector3D.Distance(c, _stn) < _stnR && x.V.Length() < 1
                || Near && Vector3D.Distance(c, _other.Hull) < _other.R && (x.V - _other.V).Length() < 1.5;
        }

        // Way along the unit vector d from o (both seen from the centre of the box, in its axes) until it meets the box; 1e9 = never.
        static double Meet(Vector3D o, Vector3D d, Vector3D h)
        {
            double near = 0, far = 1e9;
            for (int i = 0; i < 3; i++)
            {
                double s = o.GetDim(i), v = d.GetDim(i), m = h.GetDim(i);
                if (Math.Abs(v) < 1e-6) { if (Math.Abs(s) > m) return 1e9; continue; }
                double p = (-m - s) / v, q = (m - s) / v;
                near = Math.Max(near, Math.Min(p, q)); far = Math.Min(far, Math.Max(p, q));
            }
            return near <= far ? near : 1e9;
        }

        // It has to be able to stop within the range of the sensor. Rock near: slower still, where it is nobody knows.
        double TopSpeed
        {
            get
            {
                double s = _eyes > 0 ? Math.Min(Cruise, Math.Sqrt(1.6 * _acc * Math.Max(5, _eyes - _size))) : Cruise;
                return _eyes > 0 && _t - _rockT < 3 ? Math.Min(s, 8) : s;
            }
        }

        // The wanted velocity turned round everything the sensor sees and the drone does not know; stops before it when there is no way round.
        // Twice: the way round one of them may lead into another one, there it only stops.
        Vector3D Dodge(Vector3D vel, double ahead) { return _things.Count == 0 ? vel : Dodge(Dodge(vel, ahead, true), ahead, false); }

        Vector3D Dodge(Vector3D vel, double ahead, bool round)
        {
            foreach (var t in _things)
            {
                var x = t.Value;
                Vector3D c = x.C + x.V * (_t - x.T), w = vel - x.V, rel = _p - c;
                double s = w.Length(), dist = rel.Length();
                if (Known(x, c) || dist < 0.1) continue;
                MatrixD back = MatrixD.Transpose(x.M);
                Vector3D o = Vector3D.TransformNormal(rel, back), h = x.H + _size;
                Vector3D deep = h - Vector3D.Abs(o);
                if (deep.X > 0 && deep.Y > 0 && deep.Z > 0)
                {
                    // Too near already: out by the nearest side, along it is allowed.
                    int k = deep.X < deep.Y ? deep.X < deep.Z ? 0 : 2 : deep.Y < deep.Z ? 1 : 2;
                    Vector3D n = (k == 0 ? x.M.Right : k == 1 ? x.M.Up : x.M.Backward) * (o.GetDim(k) < 0 ? -1 : 1);
                    double a = Vector3D.Dot(w, n), least = Math.Min(2, deep.GetDim(k));
                    if (a < least) { vel += n * (least - a); InWay(x); }
                    continue;
                }
                if (s < 0.05) continue;
                Vector3D wn = w / s;
                double hit = Meet(o, Vector3D.TransformNormal(wn, back), h);
                // Something that comes at it is met even when the drone itself stands.
                if (hit > Math.Max(ahead, x.V.Length() * 8)) continue;
                InWay(x);
                // The goal itself is in there: only up to it.
                Vector3D g = Vector3D.TransformNormal(rel + (vel.Length() > 0.05 ? Vector3D.Normalize(vel) * ahead : Vector3D.Zero), back);
                bool there = Math.Abs(g.X) < h.X && Math.Abs(g.Y) < h.Y && Math.Abs(g.Z) < h.Z;
                if (round && !there)
                {
                    double R = h.Length();
                    Vector3D qn = rel / dist, miss = rel - wn * Vector3D.Dot(rel, wn);
                    Vector3D m = Perp(miss.Length() > 0.5 ? miss : Vector3D.CalculatePerpendicularVector(qn), qn);
                    // Not into the base or the station on that side: then the other way.
                    Vector3D side = x.V + m * 5;
                    if ((Clear(side, 40) - side).Length() > 0.1) { side = x.V - m * 5; if ((Clear(side, 40) - side).Length() <= 0.1) m = -m; }
                    double sin = Math.Min(1, R / dist), sp = Math.Min(Math.Max(s, 3), Math.Max(3, Math.Sqrt(0.55 * _acc * R)));
                    w = dist > R ? (m * sin - qn * Math.Sqrt(1 - sin * sin)) * sp : (m * 0.8 + qn * 0.6) * Math.Min(sp, 5);
                    s = w.Length(); wn = w / s;
                    hit = Meet(o, Vector3D.TransformNormal(wn, back), h);
                }
                double most = hit > 1e8 ? s : Math.Sqrt(_acc * Math.Max(0, hit - 0.5));
                vel = x.V + wn * Math.Min(s, most);
            }
            return vel;
        }

        void InWay(Thing x) { _wayT = _t; _inWay = x.Name; }

        // In the lanes there is no way round. Is something there within len metres along d, now or in the next 4 s? u: velocity of the lane.
        // _flee: it comes right at the drone, which has to go on (1) or back (-1) along d; 0 = waiting is enough.
        double _flee;
        Vector3D _barC, _slip;                          // centre of what bars the lane; way out from under it, zero = straight
        bool Barrier(Vector3D d, double len, Vector3D u, double nearer = 0)
        {
            _flee = 0;
            foreach (var t in _things)
            {
                var x = t.Value;
                Vector3D c0 = x.C + x.V * (_t - x.T), dv = x.V - u, h = x.H + (_size - nearer);
                if (Known(x, c0))
                {
                    // In the corridor by memory nobody has told it that the way is free: a ship on the axis counts, one docked beside it does not.
                    // Which of them is the base it knows from the time when it was docked there.
                    if (_st != St.Dock && _st != St.Undock || t.Key == _homeGrid || !NoWord) continue;
                    h = x.H + 1.5;
                }
                MatrixD back = MatrixD.Transpose(x.M);
                Vector3D ld = Vector3D.TransformNormal(d, back);
                for (int k = 0; k < 3; k++)
                {
                    Vector3D rel = _p - c0 - dv * (2 * k);
                    // On the way away from it anyhow.
                    if (Vector3D.Dot(rel, d) > 0 && dv.Length() < 0.5) break;
                    double way = Meet(Vector3D.TransformNormal(rel, back), ld, h);
                    if (way > len) continue;
                    if (way <= 0 && dv.Length() >= 0.5) _flee = Vector3D.Dot(rel, d) > 0 ? 1 : -1;
                    _barC = c0; InWay(x); return true;
                }
            }
            return false;
        }

        // Thrust that works off the velocity error dv.
        void Drive(Vector3D dv)
        {
            _wish = dv + _v;
            Vector3D a = dv / _tau;
            // The game holds a ship that stands still against a weak push (seen: 4% of the thrust does nothing, 7% moves it):
            // short stronger ones until it gets there.
            double wish = _wish.Length(), push = Kick;
            if (_v.Length() < 0.01 && wish > 0.01 && _t >= _kickT) _kickT = _t + 0.15;
            // At a block even 0.35 m/s2 did not move it (seen at the algae farm and the magnetic plate, 2 m of free space ahead): more and more until it goes.
            if (_st != St.Build || wish < 0.03 || Vector3D.Dot(_v, _wish) > 0.2 * wish * wish) _goesT = _t;
            else if (_t - _goesT > 0.4) { push = Math.Min(KickMax, Kick + 1.2 * (_t - _goesT - 0.4)); _kickT = _t + 0.15; }
            if (_t < _kickT && a.Length() < push && wish > 0.01) a = Vector3D.Normalize(_wish) * push;
            double mw = 0;
            for (int k = 0; k < 6; k++)
            {
                double need = Vector3D.Dot(a, _dir[k]) * _mass;
                _push[k] = need > 0 && _force[k] > 0 ? Math.Min(MaxPush, need / _force[k]) : 0;
                mw += _push[k] * _force[k] * WattPerNewton / 1e6;
            }
            double cut = mw > _power * MaxPush ? _power * MaxPush / mw : 1;
            if (_set.Count != _thr.Count) Thrusters();       // looked up anew in this run
            for (int i = 0; i < _thr.Count; i++)
            {
                float o = (float)(_push[_side6[i]] * cut), was = _set[i];
                if (o < 0.002f) o = 0;
                // Every change goes over the network: skip the tiny ones.
                if (Math.Abs(was - o) <= 0.004f && (o != 0 || was == 0) || !Ok(_thr[i])) continue;
                _thr[i].ThrustOverridePercentage = o; _set[i] = o;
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
            // Never quite zero. The game puts a slow ship to sleep unless a gyro override turns it, and thrusters do not move a sleeping one.
            // To and fro, less than 0.1 degree.
            if (w.Length() < 0.001) w = _n * ((long)_t % 2 == 0 ? 0.001 : -0.001);
            w *= AttitudeSign;
            // The same as before: nothing to tell. In the axes of the drone, they turn with it.
            float gx = (float)Vector3D.Dot(w, _dir[0]), gy = (float)Vector3D.Dot(w, _dir[2]), gz = (float)Vector3D.Dot(w, _dir[4]);
            if (Math.Abs(gx - _gx) < 0.0005f && Math.Abs(gy - _gy) < 0.0005f && Math.Abs(gz - _gz) < 0.0005f) return;
            _gx = gx; _gy = gy; _gz = gz;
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

        // ---------- building ----------

        enum Ph { Go, In, Work, Out }
        const double BallIn = 0.171, BallR = 1.3;       // m: the centre of the working sphere of the small welder lies that deep behind its tip; its radius
        const double WelderHalf = 1.5;                  // m from the centre of the welder to its tip
        const double Lift = 3;                          // m above everything built: here it flies sideways to the next block

        class Need { public string Part; public int Count; }
        IMyBroadcastListener _inJob, _inFix;            // from the building station; from the ship that wants to be repaired (src/Modules/Service.cs)

        // The last frame of each of the two.
        class Feed { public MatrixD Grid; public string[] F; public double T = -99; public bool New, Shift, Mine, Free, Job;
            public long From; public Vector3D Hull, V, W; public double R; public bool Held; }      // only of another ship: who, the sphere around it, how it moves, that it stands still for the drone
        readonly Feed _build = new Feed(), _repair = new Feed(), _other = new Feed();    // station, base, another ship
        bool _fix;                                      // works for the ship, not for the station
        bool _away, _went;                              // that ship is not its base; it was at work and has not heard the base since: maybe only the antenna of the station passed her words on
        bool _deepIn;                                   // beside the hull of the ship, inside her sphere
        bool _hasStn;                                   // the station has been heard: where she is
        Vector3D _stn;
        int _lackB = -1; double _lack0;                 // block to repair that waits for parts, since when
        double _stnR, _fixT, _heldT;                    // last time the ship had a job for this drone; last time she stood still for it
        bool _auto, _hasJob;                            // told to build; the station has been heard
        bool _blind, _full;                             // reloaded at work: straight back; no more fits in
        string _home = "", _siteWhy = "", _jobName = "";
        double _jobT = -99, _idleT, _siteR;
        const double SeekSec = 120;                     // s, the same as FixSeekSec in src/Modules/Service.cs
        MatrixD _grid, _rel;                            // of what it works on: the station, the ship or a ship docked to it; from the one of the last frame to it
        long _gridId, _relId = -1;                      // 0 = not told (the station, an older script)
        bool _swap;                                     // the frames speak of another grid now, but the drone is still in the lane of the old one
        Vector3D _site;                                 // what it works on: sphere around the station and the whole ship to be built, or around the ship to be repaired
        Vector3I _lo, _hi, _cell, _side;                // cells taken now; the block to weld and the side it is reached from
        int _left, _count, _block = -1, _state, _level;   // _state as in WelderDroneBase: 0 missing, 1 armour that stands, 2 unfinished, 3 done
        const double FlatDeep = WeldGap + BallIn + 1.2;         // m in from the usual place: the middle of the cell
        double _flatT, _holdT;
        // Before it gives a block up: pressed on it a little, then slowly back, the welder on all the time.
        const double PressIn = 0.3, PressSec = 3, BackTo = 1.1, BackSpeed = 0.25;   // m further in; s; m from the tip to the block at the end; m/s
        int _press; double _pressT;                     // 0 = not yet, 1 = presses, 2 = backs off
        double _deep, _atDeep;                          // m further in once it stands: the model of a camera or a turret begins far behind the edge of its cells
        bool _ready;                                    // the ship is finished
        bool _shift, _turn = true;                      // the station lets one drone build at a time; it is this one
        double _shiftT = -99, _freeT;
        readonly List<Need> _need = new List<Need>(), _next = new List<Need>();
        Ph _ph;
        int _at = -1, _serial;                          // block it flies to or works on
        int _lastDone = -1, _lastWhat;                  // block it has left from _lastSide, and what it said about it
        Vector3I _lastSide;
        Vector3I _atCell, _atSide, _aside, _atAside;    // aside: over which neighbour of the cell the drone keeps away from a wall
        const double AsideM = 0.8;                      // m, the same as in src/Modules/Service.cs
        Vector3D _up;
        double _phT, _workT, _moveT, _standT, _creep, _toldT = -99, _outD;
        int _stock, _oldLevel, _oldNeed;

        bool HasJob { get { return _hasJob && !_swap && _turn && _block >= 0 && !Left && _t - _jobT < 5; } }

        // The station still speaks of the block the drone has just left.
        bool Left { get { return _block == _lastDone && _side == _lastSide; } }

        void ListenJob()
        {
            Take(_inJob, _build, false); Take(_inFix, _repair, true);
            Trip();
            Choose();
            if (_t > _other.T && _t - _other.T < LostAfter) _other.Hull += _other.V * _dt;
            var j = Job();
            if (j.New) Apply(j);
            if (_fix) { _site = ShipAt; _siteR = ShipR + Clearance; if (_hasJob && _t > _jobT) _grid.Translation += ShipV(_grid.Translation) * _dt; }
        }

        Feed Job() { return !_fix ? _build : _away ? _other : _repair; }

        // The ship that is being repaired: the base, known from its port, or another one, known from its frames.
        Vector3D ShipAt { get { return _away ? _other.Hull : _hull; } }
        double ShipR { get { return _away ? _other.R : _hullR; } }
        bool ShipFresh { get { return _away ? _t - _other.T < 3 : Fresh; } }
        bool ShipHeld { get { return _away ? _other.Held : _held; } }
        double ShipTurn { get { return (_away ? _other.W : _portW).Length(); } }
        bool ShipSteady { get { return ShipFresh && ShipHeld && ShipTurn < 0.005; } }
        Vector3D ShipV(Vector3D p) { return !_away ? PointV(p) : ShipFresh ? _other.V + _other.W.Cross(p - _other.Hull) : _t - _other.T < LostAfter ? _other.V : Vector3D.Zero; }

        // Still known well enough to keep away from her.
        bool Near { get { return _other.R > 0 && (_t - _other.T < 120 || Guest); } }

        // ---------- a ship beyond the reach of the antenna ----------

        double _reach, _farT = -99, _tripT, _outT, _outC, _noFar = 1e9;  // m the antenna reaches; last run in which the ship was too far to be heard; end of such a flight; time and charge at the port; from here on too far
        double _farAsk = -99;                           // last call of a far ship for which the batteries were too low
        bool _did;                                      // has welded something since it left the port

        // Another ship, agreed, and it has told where it is.
        bool Guest { get { return _nwFor != 0 && _nwFor != _pair && (_other.From == _nwFor || _nwOld != 0 && _other.From == _nwOld) && _other.R > 0; } }

        // On the way to a ship that cannot be heard yet. From the edge of the reach on its silence counts, as long as anywhere else.
        bool Cruising { get { return Flying && Guest && _t - _other.T > 3 && _farT > _other.T && _t - _farT < WorkSilent; } }

        // No flight without an end: half as long again as the way should take, and a minute.
        void Trip()
        {
            // Its calls may still come when the answers do not reach it.
            NetCall c;
            if (Guest && _t - _other.T > 3 && _nwCalls.TryGetValue(_nwFor, out c) && _netT - c.Heard < 1) { _other.Hull = c.At; _other.V = Vector3D.Zero; }
            double d = Guest ? Vector3D.Distance(_p, _other.Hull) : 0;
            if (!Flying || d <= _reach) return;
            if (_t - _other.T <= 3) _tripT = 0;
            else if (_tripT == 0) { _tripT = _t + 60 + 1.5 * Math.Max(d, Vector3D.Distance(_p, _hull)) / Math.Max(1, TopSpeed); Log("PRZELOT poza zasiegiem, do statku " + Km(d)); }
            if (_tripT == 0 || _t < _tripT) { _farT = _t; return; }
            Log("PRZELOT za dlugi, wracam"); WorkEnd("nie dolecialem na czas");
        }

        static string Km(double m) { return (m / 1000).ToString("0.0") + " km"; }

        // What the way back will take from the batteries, by what this flight has taken so far.
        double BackCharge
        {
            get { return _outC <= 0 || _t - _outT < 60 ? 0 : Math.Max(0, _outC - _charge) / (_t - _outT) * 1.2 * Vector3D.Distance(_p, _hull) / Math.Max(1, TopSpeed); }
        }

        string Refuse(Vector3D p, double r)
        {
            double d = Vector3D.Distance(p, _hull);
            if (d < _hullR) return "zadokowany, naprawi go baza";
            if (d >= _noFar) return "za daleko na baterie drona, podlec " + (int)(d - _noFar + 100) + " m";
            // In the port it takes the job and charges for it first; building waits meanwhile.
            if (d > _reach && _charge < FarCharge) { _farAsk = _t; if (_st != St.Docked || _wantOut) return "daleko, dron najpierw doladuje baterie"; }
            return Short(p, r);
        }

        // Remembered from before a reload.
        void Recall(string s)
        {
            Vector3D at = Vector3D.Zero; double r = 0;
            foreach (var x in s.Split(';'))
            {
                if (x.StartsWith("poz=")) WorkVec(x.Substring(4), out at);
                else if (x.StartsWith("promien=")) NetNum(x.Substring(8), out r);
            }
            if (r > 0) { _other.Hull = at; _other.R = r; _other.T = -30; }
        }

        // Room for the drone between the ship at p and the base, the station too.
        bool Apart(Vector3D p, double r) { return Short(p, r).Length == 0; }

        const double BetweenShips = 4;                  // m between the spheres around the two ships, on top of Clearance to each

        // Why there is not enough, "" = there is.
        string Short(Vector3D p, double r)
        {
            double a = r + _hullR + 2 * Clearance + BetweenShips - Vector3D.Distance(p, _hull), b = _hasStn ? r + Clearance + _stnR + 15 - Vector3D.Distance(p, _stn) : -1;
            return a >= 0 ? "za blisko bazy drona, odlec " + (int)(a + 1) + " m" : b >= 0 ? "za blisko stacji budowy, odlec " + (int)(b + 1) + " m" : "";
        }

        // A frame of another ship, for this drone only. See docs/net-protocol.md.
        bool TakeOther(MyIGCMessage m)
        {
            if (m.Tag != NetChannel + ".praca") return false;
            if (!(m.Data is MyTuple<MatrixD, string, MyTuple<Vector3D, double, Vector3D, Vector3D, bool>>)) return true;
            var d = (MyTuple<MatrixD, string, MyTuple<Vector3D, double, Vector3D, Vector3D, bool>>)m.Data;
            var f = (d.Item2 ?? "").Split('|'); var s = d.Item3;
            if (!HelpOthers || m.Source == _pair || f.Length < 12 || f[0] != "W1" || f[10] != m.Source.ToString() || f[9] != Me.EntityId.ToString()) return true;
            if (!(s.Item2 > 0 && s.Item2 < 2000) || !s.Item1.IsValid() || !s.Item3.IsValid() || !s.Item4.IsValid() || !d.Item1.IsValid() || !Sane(f)) return true;
            // Reloaded in the meantime: that ship still counts on it.
            if (_nwFor == 0 && _t < 15 && _auto && _pair != 0) { _nwFor = m.Source; _nwHeard = _netT; }
            if (m.Source != _nwFor) return true;
            var j = _other;
            j.From = m.Source; j.Grid = d.Item1; j.F = f; j.T = _t; j.New = j.Shift = j.Mine = true; j.Job = f[7].Split(';').Length > 6;
            j.Hull = s.Item1; j.R = s.Item2; j.V = s.Item3; j.W = s.Item4; j.Held = s.Item5;
            return true;
        }

        // Can Apply read it? A broken frame of somebody else must not stop the drone in flight.
        static bool Sane(string[] f)
        {
            try
            {
                int.Parse(f[1]); int.Parse(f[2]);
                var b = f[5].Split(','); Cell(b, 0); Cell(b, 3);
                b = f[7].Split(';');
                var n = new List<Need>();
                if (b.Length > 6) { int.Parse(b[0]); Cell(b[1].Split(','), 0); Cell(b[2].Split(','), 0); int.Parse(b[3]); int.Parse(b[4]); Parts(b[6], n); if (b.Length > 7) int.Parse(b[7]); if (b.Length > 8) Cell(b[8].Split(','), 0); }
                foreach (var x in f[8].Split(';')) Parts(x, n);
                return true;
            }
            catch (Exception) { return false; }
        }

        // The farthest one that waits for an answer, or for which it works.
        double Farthest()
        {
            double r = 0;
            foreach (var c in _nwCalls) if (c.Key != _nwBase && (_netT - c.Value.Heard < WorkFresh || c.Key == _nwFor)) r = Math.Max(r, Vector3D.Distance(_p, c.Value.At) + c.Value.R);
            return _nwFor != 0 && _nwFor == _other.From && Near ? Math.Max(r, Vector3D.Distance(_p, _other.Hull) + _other.R) : r;
        }

        void Take(IMyBroadcastListener from, Feed j, bool ship)
        {
            while (from.HasPendingMessage)
            {
                var m = from.AcceptMessage();
                if (!(m.Data is MyTuple<MatrixD, string>)) continue;
                var d = (MyTuple<MatrixD, string>)m.Data;
                var f = d.Item2.Split('|');
                if (f.Length < (ship ? 11 : 9) || f[0] != "W1" || ship && f[10] != _pair.ToString()) continue;      // only its own base
                j.Grid = d.Item1; j.F = f; j.T = _t; j.New = true;
                j.Shift = f.Length > 9; j.Mine = !j.Shift || f[9] == Me.EntityId.ToString(); j.Job = f[7].Split(';').Length > 6;
                // The ship wants a drone of the owner of the block.
                j.Free = j.Shift && f[9] == "0" && j.Job && (f.Length < 12 || f[11] == "0" || f[11] == Me.OwnerId.ToString());
                if (ship) continue;
                var b = f[6].Split(',');
                Vector3D lo = Vector3D.Transform((Vector3D)Cell(b, 0) * 2.5, j.Grid), hi = Vector3D.Transform((Vector3D)Cell(b, 3) * 2.5, j.Grid);
                _stn = (lo + hi) / 2; _stnR = Vector3D.Distance(lo, hi) / 2 + 2.2 + Lift + 6; _hasStn = true;
            }
        }

        // Repairs come before building, but a block that is begun is finished first.
        void Choose()
        {
            bool heard = _t - _repair.T < 5;
            // Also while it flies in, welds and flies out: the time for the search counts from the end of the job, not from its start.
            if (_fix && (_away ? Guest && _t - _other.T < 5 && _other.Job : heard && _repair.Job && _repair.Mine)) _fixT = _idleT = _t;
            if (_st == St.Build && (_ph != Ph.Go || _blind)) return;
            // A drone that builds goes on until the ship takes it.
            bool want = heard && _repair.Job && (_repair.Mine || _repair.Free && (_st != St.Build || _fix && !_away));
            // Another ship it has agreed with. Its own base comes first, and a ship that came too near to it is left alone.
            if (_nwFor != 0 && _nwFor != _pair)
            {
                if (_nwBaseAsks) WorkEnd("moja baza wzywa");
                else if (_other.From == _nwFor && _t - _other.T < 5 && !Apart(_other.Hull, _other.R)) WorkEnd("za blisko mojej bazy");
            }
            bool guest = Guest, now = guest && (_t - _other.T < 5 || Cruising) && _other.Job;
            if (guest ? now : want) _fixT = _t;
            // The ship still keeps this drone and has damaged blocks: it is looking for the next one.
            double hold = _fix && _left > 0 && (guest ? _away && _t - _other.T < 5 : heard && _repair.Mine) ? SeekSec : 10;
            bool away = _auto && guest && (now || _away && _t - _fixT < hold);
            bool fix = away || _auto && !guest && (want || _fix && !_away && _t - _fixT < hold && (!heard || _repair.Mine || _repair.Free));
            if (fix == _fix && away == _away) return;
            _fix = fix; _away = away; _went |= away; Save();
            Log(away ? "NAPRAWA innego statku" : fix ? "NAPRAWA statku" : "koniec naprawy");
            _at = _lastDone = _block = -1; _need.Clear(); _next.Clear(); _idleT = _heldT = _t;
            var j = Job();
            _hasJob = j.F != null; _jobT = j.T;
            if (_hasJob) Apply(j);
            if (!fix) { _site = _stn; _siteR = _stnR; }
            if (!fix && _st == St.Build && _home.Length == 0 && _t - _build.T > 5) _home = "naprawione";
        }

        void Apply(Feed j)
        {
            var f = j.F;
            j.New = false; _jobT = j.T; _hasJob = true;
            _shift = j.Shift; _turn = j.Mine;
            _left = int.Parse(f[1]); _count = int.Parse(f[2]); _ready = f[3] == "1"; _siteWhy = f[4];
            var b = f[5].Split(',');
            long id = 0;
            if (f.Length > 12) long.TryParse(f[12], out id);
            _swap = _st == St.Build && _ph != Ph.Go && !_blind && _gridId != 0 && id != 0 && id != _gridId;
            if (_swap)
            {
                // Out along the old axes, which move with the ship.
                if (_relId != id) { _relId = id; _rel = _grid * MatrixD.Invert(j.Grid); }
                _grid = _rel * j.Grid;
            }
            else { _grid = j.Grid; _gridId = id; _relId = -1; _lo = Cell(b, 0); _hi = Cell(b, 3); }
            if (!_fix) { _site = _stn; _siteR = _stnR; }
            b = f[7].Split(';');
            int was = _block;
            _need.Clear();
            if (b.Length < 7) _block = -1;
            else
            {
                _block = int.Parse(b[0]); _cell = Cell(b[1].Split(','), 0); _side = Cell(b[2].Split(','), 0);
                _state = int.Parse(b[3]); _level = int.Parse(b[4]); _jobName = b[5];
                Parts(b[6], _need); _deep = b.Length > 7 ? int.Parse(b[7]) / 10.0 : 0;
                _aside = b.Length > 8 ? Cell(b[8].Split(','), 0) : Vector3I.Zero;
            }
            if (_block != was) _lastDone = -1;
            _next.Clear();
            b = f[8].Split(';');
            for (int i = 0; i < b.Length; i++) Parts(b[i], _next);
        }

        static Vector3I Cell(string[] f, int i) { return new Vector3I(int.Parse(f[i]), int.Parse(f[i + 1]), int.Parse(f[i + 2])); }

        static void Parts(string s, List<Need> to)
        {
            var f = s.Split(',');
            for (int i = 0; i < f.Length; i++) { int k = f[i].IndexOf('*'); if (k > 0) to.Add(new Need { Part = f[i].Substring(0, k), Count = int.Parse(f[i].Substring(k + 1)) }); }
        }

        // Centre of a cell of the station in the world.
        Vector3D At(Vector3I c) { return Vector3D.Transform((Vector3D)c * 2.5, _grid); }

        bool Welder()
        {
            for (int i = 0; i < _welders.Count; i++) if (Ok(_welders[i])) return true;
            return false;
        }

        const string OtherBuilds = "buduje inny dron, czekam na kolej", OtherFixes = "czekam na kolej do naprawy";

        // Asks the station for its turn. Not while it charges: then another drone may build. With the ship it agrees on the common channel (NetWork.cs).
        void AskTurn()
        {
            _nwGuests = HelpOthers; if (_nwNo == null) _nwNo = Refuse;
            NetTick(_dt);
            string no = NotReady();
            bool free = no == null && _st != St.Home && _st != St.Dock && (_st != St.Docked || _charge >= WorkCharge);
            if (free) _freeT = _t;
            bool duty = _auto && _pair != 0 && _st != St.Idle && _st != St.Dead && Welder() && (no == null || no == Charging || _nwFor != 0 && _st != St.Docked);
            // The drone was reloaded, the ship was not: she still counts on it.
            if (_nwFor == 0 && duty && _t < 15 && _t - _repair.T < 2 && _repair.Mine) { _nwFor = _pair; _nwHeard = _netT; }
            // A long charge or a long way home: another drone may come.
            if (_st != St.Build && _t - _freeT > 60) WorkEnd("laduje baterie");
            _nwBusy = _st == St.Build ? 1000 : 0;
            WorkTick(duty, free, _pair, _p, _hull, _farT == _t);
            if (!_shift || !_auto || _ready || _fix || !free || _t - _shiftT < 5) return;
            _shiftT = _t;
            Say(false, -1, 10);
        }

        // Why it cannot build now, null = it can.
        string Blocked()
        {
            if (_fix)
                return Cruising ? null : !_hasJob || _t - _jobT > 10 ? "nie slysze statku do naprawy" : _siteWhy.Length > 0 ? "naprawa czeka: " + _siteWhy : !_turn ? OtherFixes : !HasJob ? "statek nie daje bloku" : null;
            // On duty: the base may ask for a repair at any time.
            bool duty = _t - _repair.T < 30;
            string none = _netT - _nwWhyT < 25 ? "statek wzywa, ale stoi " + _nwWhy : "nie ma nic do naprawy";
            if (duty && !_hasStn) return "dyzur, " + none;
            // Silent: finished or not, the drone is there for repairs until the station speaks again.
            if (!_hasJob || _t - _jobT > 10) return (duty ? "dyzur, " + none + ", " : "") + "nie slysze stacji budowy";
            if (_ready && duty) return "dyzur: BUDOWA GOTOWA, " + none;
            if (_ready) { _auto = false; Save(); return "BUDOWA GOTOWA"; }
            if (!_turn) return OtherBuilds;
            if (!HasJob) return "stacja nie daje bloku" + (_siteWhy.Length > 0 ? ": " + _siteWhy : "");
            double d = Vector3D.Distance(_site, _hull), min = _siteR + _hullR + Clearance + 15;
            if (d < min) return "stacja za blisko bazy: " + d.ToString("0") + " m, trzeba " + min.ToString("0") + " m";
            return null;
        }

        void Phase(Ph p) { _ph = p; _phT = _t; _slip = Vector3D.Zero; if (p != Ph.Work) Weld(false); Save(); }

        void Weld(bool on) { for (int i = 0; i < _welders.Count; i++) if (Ok(_welders[i]) && _welders[i].Enabled != on) _welders[i].Enabled = on; }

        // what: see WelderDroneBase.Listen
        void Report(int block, int what, bool again = false)
        {
            if (again && _t - _toldT < 1) return;
            if (!again) _serial++;
            _toldT = _t;
            Say(_fix, block, what);
        }

        void Say(bool ship, int block, int what)
        {
            if (ship && _away) NetSend(_other.From, "SPAW", "blok=" + block + ";co=" + what + ";nr=" + _serial);
            else if (ship) IGC.SendBroadcastMessage(Channel + ".fixed", new MyTuple<long, int, int, int>(_pair, block, what, _serial));
            else IGC.SendBroadcastMessage(Channel + ".weld", new MyTuple<int, int, int>(block, what, _serial));
        }

        // Where the centre of mass has to be for the working sphere to be at t, with the welder looking along -f.
        Vector3D MassFor(Vector3D t, Vector3D f, Vector3D up)
        {
            Vector3D c = Vector3D.Zero;
            for (int i = 0; i < _welders.Count; i++) if (Ok(_welders[i])) { c = _welders[i].GetPosition() + _welders[i].WorldMatrix.Forward * (WelderHalf - BallIn) - _p; break; }
            return t - f * Vector3D.Dot(c, _n) - up * Vector3D.Dot(c, _g) - f.Cross(up) * Vector3D.Dot(c, _n.Cross(_g));
        }

        const string CruiseWhy = "lece do statku poza zasiegiem, ";

        void Build()
        {
            Vector3D sv = _fix ? ShipV(_p) : Vector3D.Zero;       // the ship may drift, the station stands
            if (_blind)
            {
                // Which way it came in is forgotten, but its tail points there.
                if (_outD == 0) { _up = _n; _outD = 1; _site0 = _p; }
                Aim(_up, Vector3D.Zero); _tau = LaneTau;
                Vector3D gone = _p - _site0, drift = gone - _up * Vector3D.Dot(gone, _up);
                Drive(_up * Math.Min(2, 0.3 + 0.2 * (_t - _phT)) - drift * 0.8 + sv - _v);
                if (gone.Length() > 60 || _hasJob && Vector3D.Distance(_p, _site) > _siteR) { _blind = false; _outD = 0; if (!_auto && _home.Length == 0) _home = "po rekompilacji"; Phase(Ph.Go); }
                return;
            }
            if (!_hasJob) { _halt = true; Aim(_n, Vector3D.Zero); Drive(sv - _v); if (_home.Length > 0) { _why = _home; Enter(St.Home); } return; }

            if (_own.Count == 0 || _t - _invT > 20) { _invT = _t; Inventories(); }
            if (_home.Length == 0 && !_turn && !(_fix && Job().Free) && _t - _jobT < 5) _home = _fix ? OtherFixes : OtherBuilds;
            if (_fix && _ph == Ph.Go && _home.Length == 0 && Cruising)
            {
                // To where the ship was when it was heard last, and there it waits a little.
                Vector3D from = _p - _other.Hull;
                double way = from.Length(), stop = _other.R + Clearance + 30;
                _why = CruiseWhy + Km(way); _heldT = _idleT = _t;
                Aim(_n, Vector3D.Zero);
                if (way > stop + 5) GoTo(_other.Hull + from * (stop / way), Vector3D.Zero); else { _halt = true; Drive(-_v); }
                return;
            }
            if (_why.StartsWith(CruiseWhy)) { _why = ""; if (_t - _other.T < 5) Log("SLYSZE STATEK"); }
            if (_fix)
            {
                // The ship moves, is silent or the pilot takes over: straight back and home. Still away from her it waits.
                bool close = Vector3D.Distance(_p, _site) < _siteR;
                // It goes in only when the ship stands still; in there a slight sway does not chase it away.
                bool ok = close ? ShipFresh && ShipHeld && ShipTurn < 0.02 : ShipSteady;
                if (ok) _heldT = _t;
                if (_home.Length == 0)
                {
                    if (_block < 0 && _siteWhy.Length > 0) _home = "naprawa czeka: " + _siteWhy;
                    else if (!ShipFresh || _t - _jobT > 5) { if (close || _t - _jobT > 20) _home = "nie slysze statku do naprawy"; }
                    else if (_t - _heldT > (close ? 3 : 90)) _home = "statek nie stoi dla drona";
                }
                if (_ph == Ph.Go && !ok && !close && _home.Length == 0) { _halt = true; Aim(_n, Vector3D.Zero); Drive(sv - _v); return; }
            }
            // The job is taken over only between two blocks.
            if (_ph == Ph.Go)
            {
                if (_home.Length == 0 && _ready) _home = "BUDOWA GOTOWA";
                if (_home.Length == 0 && !_auto) _home = "po rekompilacji";       // told to dock before it
                if (HasJob) _idleT = _t;
                // A ship that still has damaged blocks and keeps this drone is looking for the next one.
                else if (_home.Length == 0 && _t - _idleT > (_fix && _left > 0 && _nwFor != 0 ? SeekSec : 20)) _home = (_fix ? "naprawione" : "stacja nie daje bloku") + (_siteWhy.Length > 0 ? ": " + _siteWhy : "");
                if (_home.Length == 0 && HasJob && !Enough()) _home = "po komponenty";
                if (_home.Length > 0) { _why = _home; _home = ""; Enter(St.Home); return; }
                if (!HasJob) { _halt = true; Aim(_n, Vector3D.Zero); Drive(sv - _v); return; }
                if (_block != _at || _cell != _atCell || _side != _atSide || _aside != _atAside)
                {
                    _at = _block; _atDeep = _deep; _atCell = _cell; _atSide = _side; _atAside = _aside; _phT = _t;
                    // Square to the blocks, the nearest of the four ways.
                    Vector3D f0 = Vector3D.TransformNormal((Vector3D)_atSide, _grid), best = Vector3D.Zero;
                    double most = -9;
                    for (int k = 0; k < 6; k++)
                    {
                        Vector3D a = k < 2 ? _grid.Right : k < 4 ? _grid.Up : _grid.Forward;
                        if (k % 2 == 1) a = -a;
                        if (Math.Abs(Vector3D.Dot(a, f0)) > 0.5) continue;
                        double z = Vector3D.Dot(a, _g);
                        if (z > most) { most = z; best = a; }
                    }
                    _up = best;
                }
            }

            Vector3D f = Vector3D.TransformNormal((Vector3D)_atSide, _grid);            // out, away from the block
            Vector3D face = At(_atCell) + f * 1.25 + Vector3D.TransformNormal((Vector3D)_atAside, _grid) * AsideM;
            Vector3D goal = MassFor(face + f * (WeldGap + BallIn - _creep), f, _up);
            // Height of the highest cell in this direction above the face of the block.
            Vector3D far = (Vector3D)_atSide;
            Vector3I end = far.X + far.Y + far.Z > 0 ? _hi : _lo;
            double top = Vector3D.Dot((Vector3D)(end - _atCell), far) * 2.5;
            Vector3D x = _p - goal;
            double d = Vector3D.Dot(x, f);
            Vector3D lat = x - f * d, side = lat * -0.8;       // twice as brisk as in front of the port, with half the Tau
            double off = lat.Length(), l = side.Length();
            if (l > 1.5) side *= 1.5 / l;
            bool straight = Vector3D.Dot(_n, f) > 0.998 && Vector3D.Dot(_g, _up) > 0.998;
            _miss = Vector3D.TransformNormal(x, MatrixD.Transpose(_grid)); _missD = d; _missOff = off; _missF = f;

            // Nothing built stands higher than the face of the block: nothing to scrape along.
            bool open = top <= 0 && _atDeep == 0;
            if (_ph != Ph.Go) _tau = LaneTau;

            switch (_ph)
            {
                case Ph.Go:
                    _creep = 0;
                    if (Vector3D.Dot(_n, f) > 0.99 && d > top + 1.5 && Vector3D.Distance(_p, _site) < _siteR + 6)
                    {
                        // Beside the building site and above everything on this side: straight across to the lane of the next block.
                        _tau = LaneTau;
                        Aim(f, _up);
                        double h = top + Lift - d;
                        // Far away first towards it, the last metres exactly.
                        double v0 = Math.Min(6, Math.Sqrt(2 * 0.35 * _acc * off));
                        if (off > 1) side = lat * (-v0 / off);
                        Drive(Dodge(side + f * MathHelper.Clamp(h * 0.4, -3, 1.5) + sv, off) - _v);
                        if (_barT > 60) { Obstacle(); break; }
                        if (off < 0.3 && straight && d < top + Lift + 40) Phase(Ph.In);
                        break;
                    }
                    // From another side: round the sphere to the outer end of the lane.
                    Vector3D o = goal - _site;
                    double b = Vector3D.Dot(o, f), R = _siteR + 4, q = b * b - o.LengthSquared() + R * R;
                    Vector3D start = goal + f * Math.Max(top + Lift, q > 0 ? -b + Math.Sqrt(q) : 0);
                    GoTo(start, sv);
                    Aim(f, _up);
                    if (_barT > 60 && Vector3D.Distance(_p, start) < 60) { Obstacle(); break; }
                    if (Vector3D.Distance(_p, start) < 1.5 && (_v - sv).Length() < 0.5 && straight) Phase(Ph.In);
                    break;

                case Ph.In:
                    if (_home.Length > 0 || _swap || HasJob && (_block != _at || _side != _atSide || _cell != _atCell || _aside != _atAside)) { Phase(Ph.Out); break; }
                    if (_t - _phT > 150) { _why = "nie moge podejsc do bloku"; Leave(3); break; }
                    Aim(f, _up);
                    bool lined = straight && off < (open ? 0.3 : 0.05 + 0.05 * Math.Max(0, d - 2));
                    double want = lined ? -Math.Min(CorridorSpeed, Math.Sqrt(2 * Math.Min(0.8, 0.3 * _acc) * Math.Max(0, d - 0.5)) + Math.Max(0, Math.Min(0.25, d * 0.8))) : 0;
                    if (d < 0) want = -d * 0.5;
                    if (_barT > 60) { Obstacle(); break; }
                    if (d > 1 && Barrier(-f, d, sv)) want = -_flee * 3;
                    Drive(f * want + side + sv - _v);
                    if (d > -0.08 && d < 0.12 && off < (open ? 0.1 : 0.05) && straight && (_v - sv).Length() < 0.15)
                    {
                        Phase(Ph.Work);
                        _workT = _moveT = _t; _standT = -1; _press = 0; _stock = Stock(); _oldLevel = _level; _oldNeed = Sum(_need);
                        Report(_at, 1);
                        Weld(true);
                    }
                    break;

                case Ph.Work:
                    Aim(f, _up);
                    Drive(f * (_atDeep > 0 || _creep > WeldGap || _press > 0 ? MathHelper.Clamp(-d, -0.4, 0.4) : MathHelper.Clamp(-d * 0.6, -0.15, 0.15)) + side + sv - _v);
                    Weld(true);
                    Report(_at, 1, true);
                    if (_home.Length > 0 || _swap) { Phase(Ph.Out); break; }
                    Work();
                    break;

                case Ph.Out:
                    // While the last report may still be on its way.
                    Aim(f, _up);
                    // Slowly at first: blocks may have grown right beside it.
                    // Only as far as it goes: a ship beyond the end of the lane is no trouble.
                    bool shut = Barrier(f, Math.Max(1, top + Lift - d), sv);
                    double push = Math.Max(0, _flee * 3);
                    if (_slip != Vector3D.Zero) side = Vector3D.Zero;       // not back under it
                    if (shut)
                    {
                        _halt = true;
                        if (_barT > 5 && push == 0)
                        {
                            // It stays there. Up to it slowly, nearer than otherwise, and above everything on this side out from under it.
                            if (d - _creep > top + 0.25)
                            {
                                if (_slip == Vector3D.Zero)
                                {
                                    _slip = Perp(_p - _barC, f);
                                    Log("WYJSCIE bokiem, zastawia: " + _inWay);
                                }
                                if (Barrier(_slip, 2, sv, SensorGap)) _slip = f.Cross(_slip); else side = _slip;
                            }
                            else if (!Barrier(f, 0.5, sv, SensorGap)) push = 0.5;
                        }
                    }
                    Drive(f * (shut ? push : Math.Min(d < 4 ? 1.5 : CorridorSpeed, 0.3 + 0.7 * (_t - _phT))) + side + sv - _v);
                    if (d - _creep > top + Lift - 0.5) { _creep = 0; _at = -1; _idleT = _t; Phase(Ph.Go); }
                    break;
            }
        }
        Vector3D _site0;

        // Watches the block it welds: finished, out of components, or it does not work from here.
        void Work()
        {
            int have = Stock(), need = Sum(_need);
            bool same = HasJob && _block == _at;
            if (have != _stock || same && (_level != _oldLevel || need != _oldNeed)) { _stock = have; if (same) { _oldLevel = _level; _oldNeed = need; } _moveT = _t; _did = true; }
            // It welds from here: stay until that stops too.
            if (_press == 2 && _moveT >= _t) _creep -= _missD;
            if (!same)
            {
                // The station has given it another block: this one is finished or gone.
                if (_block >= 0 && _t - _workT > 5) Phase(Ph.Out);
                return;
            }
            if (_state == 3) { Leave(2); return; }
            if (_state == 0)
            {
                if (_t - _workT > 12) Leave(3);
                return;
            }
            if (_standT < 0) { _standT = _t; if (_moveT < _t) _moveT = _t; }
            // Only when it stands: the game does not place a block where the drone is.
            if (_state == 2 && _press == 0 && _creep < _atDeep) { _creep = Math.Min(_atDeep, _creep + 0.4 * _dt); _moveT = _t; }
            double idle = _t - _moveT;
            if (_state == 1)
            {
                if (idle < WeldSettle + PlateTime * need) return;
                // Nothing more goes in although there is some of everything: finished.
                for (int i = 0; i < _need.Count; i++) if (Have(_need[i].Part) == 0) { _home = "po komponenty"; return; }
                Leave(2);
                return;
            }
            if (idle < 5) return;
            bool some = _need.Count == 0;
            for (int i = 0; i < _need.Count && !some; i++) some = Have(_need[i].Part) > 0;
            if (!some) { _home = "po komponenty"; return; }
            if (_press > 0) { Press(); return; }
            // Its model may fill only a part of the cell (a magnetic plate, a screen, a lamp at the far side): slowly in, until the middle
            // of the cell is the middle of the working sphere, which then reaches all of it. A model in the way of the drone
            // is welded long before the drone touches it, and then this stops.
            // Beside a wall only up to the face of the block: behind it the welder would run into its neighbour.
            double deepest = Deepest;
            if (_atDeep == 0 && _creep < deepest)
            {
                if (_creep > WeldGap - 0.1 && _missOff > 0.05 && idle < 40) return;      // straight above the hole first
                _flatT = _t;
                // Something holds it up: the block is there, but cannot be welded.
                if (_missD < 0.35) { _creep = Math.Min(deepest, _creep + 0.2 * _dt); _holdT = _t; }
                else if (_t - _holdT > 2) Press();
                return;
            }
            if (idle > 12 && _t - _flatT > 4) Press();
        }

        double Deepest { get { return _atAside == Vector3I.Zero ? FlatDeep : WeldGap - 0.1; } }

        void Press()
        {
            if (_press == 0) { _press = 1; _pressT = _t; _creep = Math.Min(_creep, _atDeep > 0 ? _atDeep : Deepest) + PressIn; return; }
            if (_press == 1)
            {
                if (_t - _pressT < PressSec) return;
                // From where it really is: the block may have held it up.
                _press = 2; _creep -= _missD;
            }
            _creep -= BackSpeed * _dt;
            if (_creep > WeldGap - BackTo) return;
            // Something went in since then: once more from the beginning.
            if (_moveT > _pressT) { _press = 0; _creep = 0; _flatT = _holdT = _t; } else Leave(3);
        }

        // The station still gives the block that is behind it: it may have missed the last report. Said again wherever the drone is, also in the port.
        void Remind()
        {
            if (_lastDone < 0 || !Left || _t - _jobT > 3) { _leftT = 0; return; }
            Report(_lastDone, _lastWhat, true);
            _leftT += _dt;
            if (_leftT > 15) _lastDone = -1;       // the station means it: once more
        }
        double _leftT;

        // 2 = finished, 3 = it does not work from this side.
        // A ship stands where it has to work: this side does not go, on to the next one.
        void Obstacle() { Log("PRZESZKODA przy bloku: " + _inWay); _barT = 0; Leave(3); }

        void Leave(int what) { if (what == 2) _did = true; Report(_at, what); _lastDone = _at; _lastSide = _atSide; _lastWhat = what; Phase(Ph.Out); }

        // ---------- components ----------

        readonly List<IMyInventory> _own = new List<IMyInventory>(), _base = new List<IMyInventory>();
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly Dictionary<string, int> _want = new Dictionary<string, int>();
        IMyInventory _hold;                             // the biggest container
        readonly List<IMyInventory> _holds = new List<IMyInventory>();      // what parts are carried in: the containers, then the connectors
        double _times = 1;                              // inventory multiplier of the world: the game divides the weight of the cargo by it
        double _invT = -99, _loadT, _loadS = -99, _loadB;      // last part taken, last look, first look of this stop
        string _short = "";

        static MyItemType Item(string part) { return MyItemType.MakeComponent(part); }

        int Have(string part)
        {
            int n = 0;
            for (int i = 0; i < _own.Count; i++) n += (int)_own[i].GetItemAmount(Item(part));
            return n;
        }

        int Stock()
        {
            int n = 0;
            for (int i = 0; i < _own.Count; i++)
            {
                _items.Clear(); _own[i].GetItems(_items);
                for (int j = 0; j < _items.Count; j++) if (_items[j].Type.TypeId.EndsWith("_Component")) n += (int)_items[j].Amount;
            }
            return n;
        }

        static int Sum(List<Need> a) { int n = 0; for (int i = 0; i < a.Count; i++) n += a[i].Count; return n; }

        // Components for the block it is given: all of them, or as much as one flight can take.
        bool Enough()
        {
            if (_need.Count == 0) return true;
            if (Have(_need[0].Part) == 0) return false;
            double kg = 0, m3 = 0; bool all = true;
            _want.Clear();
            for (int i = 0; i < _need.Count; i++)
            {
                Add(_need[i], _need[i].Count, ref kg, ref m3);
                if (Have(_need[i].Part) < _want[_need[i].Part]) all = false;
            }
            return all || Cargo() > 0.85 && (kg > MaxKg || m3 > Room);
        }

        void Add(Need n, int count, ref double kg, ref double m3)
        {
            int w; _want.TryGetValue(n.Part, out w); _want[n.Part] = w + count;
            var f = Item(n.Part).GetItemInfo();
            kg += count * f.Mass; m3 += count * f.Volume;
        }

        // Read from the game every time: the settings of the server count, whatever they are now.
        double Room { get { double m = 0; for (int i = 0; i < _holds.Count; i++) m += (double)_holds[i].MaxVolume; return m * 0.98; } }
        double MaxKg { get { return MaxCargoKg * _times; } }

        // How full it is, by weight or by volume.
        double Cargo()
        {
            double kg = 0, m3 = 0, room = Room;
            for (int i = 0; i < _own.Count; i++) kg += (double)_own[i].CurrentMass;
            for (int i = 0; i < _holds.Count; i++) m3 += (double)_holds[i].CurrentVolume;
            return Math.Max(kg / MaxKg, room > 0 ? m3 / room : 1);
        }

        // The multiplier: what the cargo weighs by the scales against what the ship feels of it. In the port the cargo of the base counts too.
        void Times()
        {
            if (!Ok(_rc)) return;
            var m = _rc.CalculateShipMass();
            double felt = m.PhysicalMass - m.BaseMass, all = m.TotalMass - m.BaseMass;
            if (felt > 50 && all > 50) _times = MathHelper.Clamp(all / felt, 0.1, 100);
        }

        void Inventories()
        {
            _own.Clear(); _base.Clear(); _store.Clear(); _makers.Clear(); _holds.Clear(); _hold = null;
            Times();
            var other = Attached ? _con.OtherConnector : null;
            GridTerminalSystem.GetBlocks(_tmp);
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (!Ok(b) || b.InventoryCount == 0) continue;
                if (b.IsSameConstructAs(Me))
                {
                    if (!(b is IMyCargoContainer || b is IMyShipWelder || b is IMyShipConnector)) continue;
                    var v = b.GetInventory(0);
                    _own.Add(v);
                    if (b is IMyCargoContainer && (_hold == null || v.MaxVolume > _hold.MaxVolume)) _hold = v;
                    if (b is IMyCargoContainer) _holds.Insert(0, v); else if (b is IMyShipConnector) _holds.Add(v);
                }
                // Only the mother ship itself, not other ships docked to it.
                else if (other != null && b.IsSameConstructAs(other))
                {
                    if (b is IMyCargoContainer) _store.Add(b.GetInventory(0));
                    // Containers first: what the drone gives back must not fill the connectors.
                    if (b is IMyCargoContainer) _base.Insert(0, b.GetInventory(0));
                    else if (b is IMyShipConnector) _base.Add(b.GetInventory(0));
                    else if (b is IMyAssembler) { _base.Add(((IMyAssembler)b).OutputInventory); _makers.Add((IMyAssembler)b); }
                }
            }
        }

        // In the port: one kind of component each run. Leaves when it has enough.
        // ---------- scrap ----------

        // Welding a damaged block leaves scrap in the welder.
        bool _junk, _clean, _noDump;                    // some is on board; looked at in this port; it cannot be thrown out
        double _scrapT;
        readonly List<IMyInventory> _store = new List<IMyInventory>();      // containers of the mother ship

        static bool Junk(MyInventoryItem it) { return it.Type.SubtypeId == "Scrap"; }

        // In the port: one lot of scrap to the mother ship. False = nothing more to do.
        bool Scrap()
        {
            if (_t - _invT > 20) { _invT = _t; Inventories(); }
            _junk = false;
            for (int i = 0; i < _own.Count; i++)
            {
                _items.Clear(); _own[i].GetItems(_items);
                for (int k = 0; k < _items.Count; k++)
                {
                    if (!Junk(_items[k])) continue;
                    for (int j = 0; j < _store.Count && ScrapToBase; j++)
                        if (_store[j].CanItemsBeAdded(_items[k].Amount, _items[k].Type) && _own[i].CanTransferItemTo(_store[j], _items[k].Type) && _own[i].TransferItemTo(_store[j], _items[k])) return true;
                    _junk = true;
                }
            }
            if (_junk) Log(ScrapToBase ? "ZLOM: baza nie ma miejsca, wyrzuce w locie" : "ZLOM: wyrzuce w locie");
            return false;
        }

        // Away from the port: flies 50 m clear of the mother ship and the station (it knows of no others), turns the connector outwards and throws the scrap out. False = done.
        bool Dump()
        {
            if (_noDump || !Ok(_con) || _hold == null) { _junk = false; return false; }
            if (_t - _stT > 120) { _noDump = true; _junk = false; _con.ThrowOut = false; _stT = _t; Log("ZLOM: nie moge wyrzucic, oproznij spawarke recznie"); return false; }
            _halt = true; _why = "wyrzuca zlom";
            if (!Fresh) { if (_con.ThrowOut) _con.ThrowOut = false; Lost(); return true; }
            double far = _hullR + 55;
            Vector3D u = Vector3D.Normalize(_off), s = _stn - _hull;
            if (_hasStn && s.Length() > 1)
            {
                double d = s.Length(); s /= d;
                // Beside the line to the station, or behind the mother ship when that is too near.
                u = Math.Sqrt(d * d + far * far) - _stnR > 55 ? Perp(u, s) : -s;
            }
            else if (Near) u = Perp(u, Vector3D.Normalize(_other.Hull - _hull));
            Vector3D q = _hull + u * far, qv = PointV(_hull);
            GoTo(q, qv);
            Aim(u, Vector3D.Zero);
            bool there = Vector3D.Distance(_p, q) < 3 && Vector3D.Dot(_n, u) > 0.99 && (_v - qv).Length() < 0.5;
            if (!there) { if (_con.ThrowOut) _con.ThrowOut = false; return true; }
            if (_t < _scrapT) return true;
            _scrapT = _t + 0.5;
            // The connector throws out all it holds: only scrap may be in it.
            var c = _con.GetInventory(0); bool any = false, good = true;
            _items.Clear(); c.GetItems(_items);
            for (int i = 0; i < _items.Count; i++) if (Junk(_items[i])) any = true; else if (!c.TransferItemTo(_hold, _items[i])) good = false;
            for (int i = 0; i < _own.Count; i++)
            {
                if (_own[i] == c) continue;
                _items.Clear(); _own[i].GetItems(_items);
                for (int k = 0; k < _items.Count; k++) if (Junk(_items[k])) { any = true; _own[i].TransferItemTo(c, _items[k]); }
            }
            if (_con.ThrowOut != (any && good)) _con.ThrowOut = any && good;
            if (any) return true;
            _junk = false; _why = ""; _stT = _t; Log("ZLOM wyrzucony");
            return false;
        }

        bool _moved;
        double _loadNext;

        void Load()
        {
            if (_t - _invT > 20 || _holds.Count == 0) { _invT = _t; Inventories(); }
            if (_home.Length > 0) _home = "";
            string no = Blocked();
            if (no != null) { _why = no; _loadT = _t; return; }
            if (_holds.Count == 0) { _why = "brak kontenera i konektora"; return; }
            if (!Welder()) { _why = "uszkodzona spawarka"; return; }

            // The block that is next, then the following ones, as much as it can carry.
            double kg = 0, m3 = 0; _want.Clear(); _full = false;
            Fill(_need, ref kg, ref m3);
            var must = new List<Need>();
            foreach (var w in _want) must.Add(new Need { Part = w.Key, Count = w.Value });
            if (!_full) Fill(_next, ref kg, ref m3);

            // What is not needed goes back.
            foreach (var h in _holds)
            {
                _items.Clear(); h.GetItems(_items);
                for (int i = 0; i < _items.Count; i++)
                {
                    var it = _items[i]; int w = 0;
                    if (Junk(it)) continue;             // Scrap() has seen to it
                    bool part = it.Type.TypeId.EndsWith("_Component");
                    if (part) _want.TryGetValue(it.Type.SubtypeId, out w);
                    // All of this kind on board counts, it may lie in several places.
                    int more = part ? Math.Min((int)it.Amount, Have(it.Type.SubtypeId) - w) : (int)Math.Ceiling((double)it.Amount);
                    if (more <= 0) continue;
                    for (int j = 0; j < _base.Count; j++)
                        if (_base[j].CanItemsBeAdded(more, it.Type) && h.CanTransferItemTo(_base[j], it.Type) && h.TransferItemTo(_base[j], it, more)) { _moved = true; return; }
                }
            }
            bool ok = true;
            for (int i = 0; i < must.Count; i++) if (Have(must[i].Part) < must[i].Count) ok = false;
            if (_t - _loadS > 2) _loadB = _t;
            _loadS = _t;
            // One missing kind a run. Parts that come one by one from the assemblers do not keep it here.
            bool path = true, late = ok && _t - _loadB > 12, order = OrderParts && _t - _orderT > 3;
            if (order) _made = "";
            _short = "";
            foreach (var w in _want)
            {
                int lack = w.Value - Have(w.Key);
                if (late || lack <= 0) continue;
                var type = Item(w.Key);
                int stock = 0;
                for (int j = 0; j < _base.Count; j++)
                {
                    int there = (int)_base[j].GetItemAmount(type);
                    if (there <= 0) continue;
                    stock += there;
                    var item = _base[j].FindItem(type);
                    bool way = false;
                    foreach (var h in _holds)
                    {
                        if (!_base[j].CanTransferItemTo(h, type)) continue;
                        way = true;
                        int fit = (int)(((double)h.MaxVolume - (double)h.CurrentVolume) / type.GetItemInfo().Volume + 0.001);
                        if (fit > 0 && item.HasValue && _base[j].TransferItemTo(h, item.Value, Math.Min(fit, Math.Min(lack, (int)item.Value.Amount)))) { _moved = true; _loadT = _t; _why = "laduje komponenty"; return; }
                    }
                    if (!way) path = false;
                }
                if (order && lack > stock) Order(w.Key, lack - stock);
            }
            if (order) _orderT = _t;
            for (int i = 0; i < must.Count; i++)
            {
                int lack = must[i].Count - Have(must[i].Part);
                if (lack > 0) { _short += (_short.Length > 0 ? ", " : "") + must[i].Part + " " + lack + (lack < must[i].Count ? " z " + must[i].Count : ""); }
            }
            // The building goes on meanwhile; the ship gives this block again later.
            if (ok || !_fix || _block != _lackB) { _lackB = _block; _lack0 = _t; }
            else if (_t - _lack0 > (_made.Length > 0 ? 300 : 60)) { _lack0 = _t; _serial++; Say(true, _block, 4); Log("NAPRAWA odlozona, brakuje: " + _short); }
            if (!ok) { _lackT = _t; _why = (path ? "baza nie ma: " : "przenosnik nie przepuszcza: ") + _short + (path ? _made : ""); return; }
            // The rest may come in a moment from the assemblers, but nobody waits long for it.
            if (!late && _t - _loadT < 2) { _why = "laduje komponenty"; return; }
            string bad = NotReady();
            if (bad == null && _charge < (_t - _farAsk < 40 || _fix && _away && Vector3D.Distance(_other.Hull, _hull) > _reach ? FarCharge : WorkCharge)) bad = "bateria sie laduje";
            if (bad != null) { _why = bad; return; }
            _why = ""; _wantOut = true;
        }

        readonly List<IMyAssembler> _makers = new List<IMyAssembler>();
        readonly List<MyProductionItem> _queue = new List<MyProductionItem>();
        double _orderT = -99;
        string _made = "";                              // what the assemblers do about the missing parts

        // Orders only what is not in any queue yet, whoever put it there.
        void Order(string part, int count)
        {
            IMyAssembler best = null; MyDefinitionId id = new MyDefinitionId(); int least = 0; bool busy = false;
            // The recipe has the name of the part, for some of them with "Component" behind it.
            for (int k = 0; k < 2 && best == null; k++)
            {
                if (!MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + part + (k == 1 ? "Component" : ""), out id)) continue;
                for (int i = 0; i < _makers.Count; i++)
                {
                    var a = _makers[i];
                    if (!Ok(a) || a.Mode != MyAssemblerMode.Assembly || !a.CanUseBlueprint(id)) continue;
                    a.GetQueue(_queue);
                    for (int j = 0; j < _queue.Count; j++) if (_queue[j].BlueprintId == id) { count -= (int)Math.Ceiling((double)_queue[j].Amount); busy |= a.IsProducing; }
                    // One that repeats its queue would make them for ever, one that only helps gets its work from another one. The survival kit is there for the stone only.
                    if (!a.IsWorking || a.Repeating || a.CooperativeMode || a.CustomName.Contains("Ignore") || a.BlockDefinition.TypeIdString.Contains("SurvivalKit")) continue;
                    if (best == null || _queue.Count < least) { best = a; least = _queue.Count; }
                }
            }
            if (count > 0 && best != null)
            {
                best.AddQueueItem(id, (MyFixedPoint)count);
                Log("ZLECAM " + part + " " + count + " w " + best.CustomName);
                busy = true;
            }
            string s = count > 0 && best == null ? ", nie ma wolnej montowni do " + part : busy ? ", zlecone montowni" : ", montownia stoi (brak sztabek albo pradu?)";
            if (_made.Length == 0 || _made == ", zlecone montowni") _made = s;
        }

        void Fill(List<Need> list, ref double kg, ref double m3)
        {
            for (int i = 0; i < list.Count && !_full; i++)
            {
                var f = Item(list[i].Part).GetItemInfo();
                int n = list[i].Count;
                int fit = (int)Math.Min(n, Math.Min((MaxKg - kg) / f.Mass, (Room - m3) / f.Volume));
                if (fit < n) _full = true;
                if (fit > 0) Add(list[i], fit, ref kg, ref m3);
            }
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

        // ---------- log in Custom Data ----------

        const string LogHead = "=== DZIENNIK DRONA ===";
        const int LogLines = 80;
        readonly List<string> _log = new List<string>();
        string _above = "", _noted = "";                // text of the player above the log
        bool _logNew;
        double _logT = -99, _slowSince = -1, _stuckT;
        Vector3D _miss, _missF, _wish;                  // from the goal in the axes of the station; out of the block; the wanted velocity
        double _missD, _missOff, _kickT, _goesT, _tau = Tau;

        void OpenLog() { ReadOwn(true); }

        // Custom Data is also the place for the settings of the player: it is read again before every write, so what was typed while the script
        // runs stays. Under the head only lines with a time are the log; any other line there is the player's and moves above the head.
        void ReadOwn(bool open)
        {
            string t = Me.CustomData ?? "";
            int i = t.IndexOf(LogHead);
            _above = (i < 0 ? t : t.Substring(0, i)).TrimEnd();
            if (i < 0) return;
            var f = t.Substring(i + LogHead.Length).Split('\n');
            for (int k = 0; k < f.Length; k++)
            {
                string l = f[k].TrimEnd(), c = l.Trim();
                if (c.Length == 0 || c == LogHead) continue;
                // "at ...": the rest of an error in a log of an older version, which had it in many lines.
                bool time = l.Length > 8 && char.IsDigit(l[0]) && char.IsDigit(l[1]) && char.IsDigit(l[3]) && char.IsDigit(l[4]) && char.IsDigit(l[6]) && char.IsDigit(l[7]) && l[8] == ' ';
                if (!time && !(l[0] == ' ' && c.StartsWith("at "))) _above += (_above.Length > 0 ? "\n" : "") + l;
                else if (open) _log.Add(l);
            }
        }

        void Log(string s)
        {
            _log.Add(DateTime.Now.ToString("HH:mm:ss ") + s.Replace("\r", "").Replace('\n', ' '));
            if (_log.Count > LogLines) _log.RemoveRange(0, _log.Count - LogLines);
            _logNew = true;
        }

        void WriteLog()
        {
            _logT = _t; _logNew = false;
            ReadOwn(false);
            Me.CustomData = (_above.Length > 0 ? _above + "\n\n" : "") + LogHead + "\n" + string.Join("\n", _log);
        }

        // Every change of what it does, and what holds it when it stands still in flight.
        void Note(string argument)
        {
            if (!string.IsNullOrWhiteSpace(argument)) Log("KOMENDA " + argument.Trim());
            // Numbers in the reason change all the time: they alone are not news.
            if (_wayT > _wayL + 10) Log("OMIJAM " + _inWay);
            _wayL = Math.Max(_wayL, _wayT);
            string key = _st + (_st == St.Build ? " " + _ph + _at : "") + " ";
            for (int i = 0; i < _why.Length; i++) if (!char.IsDigit(_why[i])) key += _why[i];
            // Loading and waiting for the assembler take turns every second.
            if (_st == St.Docked && _why == "laduje komponenty" && _noted.StartsWith("Docked")) key = _noted;
            if (key != _noted) { _noted = key; Log(Where()); _slowSince = -1; }
            bool still = Flying && _st != St.Wait && !(_st == St.Build && _ph == Ph.Work) && _v.Length() < 0.15;
            if (!still) _slowSince = -1;
            else if (_slowSince < 0) { _slowSince = _t; _stuckT = _t + 10; }
            else if (_t > _stuckT) { _stuckT = _t + 30; Log("STOI od " + (_t - _slowSince).ToString("0") + " s: " + Where()); }
            // Custom Data goes over the network.
            if (_logNew && _t - _logT > 5) WriteLog();
        }

        double _wayL = -99;                             // last run in which something was in the way

        string Where()
        {
            string s = _st + (_why.Length > 0 ? " (" + _why + ")" : "") + (_halt ? " czeka" : "");
            double push = 0;
            for (int k = 0; k < 6; k++) push = Math.Max(push, _push[k]);
            if (_st == St.Build)
            {
                s += " " + _ph + " blok " + _at + " " + (_at == _block ? _jobName : "") + " komorka " + _atCell.X + "," + _atCell.Y + "," + _atCell.Z + " strona " + _atSide.X + "," + _atSide.Y + "," + _atSide.Z;
                if (_at >= 0) s += " | do celu " + F(_missD) + " w bok " + F(_missOff) + " m (osie stacji " + F(_miss.X) + " " + F(_miss.Y) + " " + F(_miss.Z) + ") kat " + Deg(_n, _missF) + " obrot " + Deg(_g, _up);
                s += " | sygnal stacji " + (_t - _jobT).ToString("0") + " s temu";
            }
            if (_st == St.Dock && _dbg.Length > 0) s += " | " + _dbg;
            if (Flying) s += " | v " + F(_v.Length()) + " chce " + F(_wish.Length()) + " m/s ciag " + (push * 100).ToString("0") + "% masa " + (_mass / 1000).ToString("0.0") + " t acc " + F(_acc) + " silniki " + _thrOk + "/" + _thrAtStart + " gyro " + _gyroOk + " bateria " + (_charge * 100).ToString("0") + "%" + (_hasPort ? " do portu " + Vector3D.Distance(_p, _port.Translation).ToString("0") + " m" : "");
            return s;
        }

        static string F(double x) { return x.ToString("0.00"); }

        static string Deg(Vector3D a, Vector3D b) { return (Math.Acos(MathHelper.Clamp(Vector3D.Dot(a, b), -1, 1)) * 180 / Math.PI).ToString("0.0"); }

        // ---------- status ----------

        void Tell()
        {
            string name = _fix && _st == St.Build ? "NAPRAWIA" : Names[(int)_st];
            var sb = new StringBuilder("WELDER DRONE\n");
            sb.Append(name);
            if (_why.Length > 0) sb.Append(" (").Append(_why).Append(')');
            sb.Append("\nBateria ").Append((_charge * 100).ToString("0")).Append("%  masa ").Append((_mass / 1000).ToString("0.0")).Append(" t");
            if (Flying && _t - _wayT < 3) sb.Append("\nPRZESZKODA: ").Append(_inWay);
            else if (Flying && _t - _rockT < 3) sb.Append("\nSkala w poblizu, lece wolniej");
            else if (UseSensor && _sens.Count == 0) sb.Append("\nBez sensora: nie widzi przeszkod");
            if (_hasPort) sb.Append("\nDo portu ").Append(Vector3D.Distance(_p, _port.Translation).ToString("0")).Append(" m");
            sb.Append(!Fresh ? "\nBRAK SYGNALU PORTU: " + (_t - _hintT < 15 ? _hint : (_st == St.Idle && _pair != 0 && !Attached ? "moja baza milczy. Jesli to inna baza niz ostatnio albo ma nowy PB, daj mi dock. " : "") + "Nic nie odbieram na " + _portCh + ". Sprawdz linie DockChannel w Custom Data obu PB, linie Port drona na panelu PB bazy, " + (Attached ? "" : "antene bazy, ") + "wlasciciela obu PB") : !Open ? "\nPORT ZAJETY ALBO BEZ PRADU" : Barred ? "\nWYLOT Z PORTU ZASLONIETY" : "");
            if (_st == St.Build && _halt) sb.Append("\nczeka na blok od stacji");
            if (_missing.Length > 0) sb.Append("\nBRAKUJE: ").Append(_missing);
            if (_st == St.Dock && _dbg.Length > 0) sb.Append("\n").Append(_dbg);
            if (_auto || _st == St.Build)
            {
                if (_fix) sb.Append(_away ? "\nNaprawa innego statku, uszkodzone bloki: " : "\nNaprawa bazy, uszkodzone bloki: ").Append(_left);
                else if (_hasJob) sb.Append("\nBudowa: stoi ").Append(_count - _left).Append(" z ").Append(_count);
                if (_st == St.Build) sb.Append("\n").Append(_ph == Ph.Go ? "leci do: " : _ph == Ph.In ? "podchodzi do: " : _ph == Ph.Work ? "spawa: " : "odsuwa sie, ").Append(_jobName);
                sb.Append("\nLadunek ").Append((Cargo() * 100).ToString("0")).Append("% z ").Append(_roomTxt);
            }
            sb.Append("\n\nKomendy: start wylot dock stop reset\n").Append(LoadText());
            _panel = sb.ToString();
            try { Draw(); } catch (Exception) { _scr = null; }      // a screen is not worth a crash in flight
            string hud = !HudStatus && _st != St.Dead ? "" : "Dron: " + name + (_st == St.Dead ? ": " + _why : "") + (_st != St.Docked && _charge < 0.1 ? " SOS MALO PRADU" : "");
            for (int i = 0; i < _ants.Count; i++) if (Ok(_ants[i]) && _ants[i].HudText != hud) _ants[i].HudText = hud;
        }

        // ---------- interior lights ----------

        // Green: works. Green, slowly on and off: the ship is finished. Blue: in the port or resting.
        // Yellow, on and off: waits for something and goes on by itself when it comes. Red, fast: somebody has to help.
        enum Mood { None, Work, Ready, Rest, Wait, Broken }
        Mood _mood;
        int _lit;
        double _lackT = -99, _easyT, _hardT = -99;       // parts missing in the base; last time without and with something to wait for

        bool Broken { get { return _missing.Length > 0 || !Ok(_rc) || !Ok(_con) || _gyroOk == 0 || _weak || _thrOk < _thrAtStart; } }

        Mood Feel()
        {
            if (_st == St.Dead || Broken || !Welder()) return Mood.Broken;
            bool wait;
            if (_st == St.Docked)
            {
                // Loading and charging are no trouble, unless the base gives no power.
                bool easy = _why.Length == 0 || _why == OtherBuilds || _why == OtherFixes || _why.StartsWith("dyzur") || _why == "laduje komponenty" || _why == "bateria sie laduje" && _net > 0.0005;
                wait = _t - _lackT < 4 || (_auto || _wantOut) && !easy;
            }
            else wait = Flying && (_st == St.Wait ? _why.Length > 0 : _halt || _back || _charge < HomeCharge);
            // A few seconds of waiting are normal, and the light must not jump to and fro.
            if (wait) _hardT = _t; else _easyT = _t;
            if (_t - _easyT > 5 || _mood == Mood.Wait && _t - _hardT < 4) return Mood.Wait;
            return Flying ? Mood.Work : _st == St.Docked && _ready ? Mood.Ready : Mood.Rest;
        }

        // Only when something changed: every setting goes over the network.
        void Light(Mood m)
        {
            if (m == _mood && _lights.Count == _lit) return;
            _mood = m; _lit = _lights.Count;
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                if (!Ok(l)) continue;
                l.Enabled = StatusLights;
                if (!StatusLights) continue;
                l.Color = m == Mood.Broken ? Red : m == Mood.Wait ? Yellow : m == Mood.Rest ? Blue : Green;
                l.BlinkIntervalSeconds = m == Mood.Broken ? 0.5f : m == Mood.Wait ? 1.5f : m == Mood.Ready ? 3 : 0;
                l.BlinkLength = 50;
            }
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
            bool broken = Broken;
            bool load = _st == St.Docked && _net > 0.0005, leave = _st == St.Undock || _st == St.Dock && _back;
            int sig = !Fresh ? 0 : Open && !Barred ? 2 : 1;
            float built = _st == St.Build && _count > 0 ? (_count - _left) / (float)_count : 0;
            string pct = (_charge * 100).ToString("0") + "%", now = _st + pct + broken + _halt + load + leave + sig + (_st == St.Build ? built.ToString("0.00") + (_ph == Ph.Work) : "");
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
                    else if (_st == St.Build)
                    {
                        // The ship to be built, filled up to where it is.
                        float k = u * 0.6f, done = k * built;
                        Box(f, "SquareSimple", mid, cy, k, k, Gray);
                        if (done > 1) Box(f, "SquareSimple", mid, cy + (k - done) / 2, k, done, _ph == Ph.Work ? Yellow : Green);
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
