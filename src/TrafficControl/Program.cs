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

        // Traffic Control - by Paolo
        // Everything a large grid, station or ship, does by radio and laser, in a programmable block of its own:
        // ports for the welder drone and for other ships, the flight control screens, calling the welder drone for repairs,
        // the laser link to one scout and the call for the combat drones when it sees an enemy.
        // The ship script (StartShip, StartShipBase) keeps the ship itself. Manual: src/TrafficControl/README.md.
        // Argument: refresh.

        // ------- CONFIG -------
        static readonly bool DronePort = true; // welder drone: gets a free connector; Ignore in the name keeps a connector out
        const string DroneChannel = "PaoloWelder";   // the same text as Channel in the script of the drone
        static readonly bool RepairDocked = true; // the drone repairs damaged blocks of large ships docked here too; Ignore in the name of the ship's connector keeps the ship out
        static readonly bool DockPort = true;  // other ships: each one that asks on DockChannel gets a free connector too (docs/dock-protocol.md)
        const string DockChannel = "PaoloDock"; // a line DockChannel=name in Custom Data of this block goes before it: each base its own channel,
                                               // and a new version of the script does not change it. The ships get the same line
        static readonly bool DockCheckClearance = false; // true: other ships get no port whose way out is blocked. The check is rough and refused good ports
        const float DroneRange = 2000;         // m, the antenna gets at least this range when there is a port for the drone
        static readonly bool LaserBase = true; // laser antennas on this grid: it is the base end of the laser link to one scout (docs/laser-protocol.md)
        static readonly bool PbScreen = true;  // the state on the screen of this programmable block; no other screen of a programmable block is touched
        const double RefreshSec = 30;          // s between two looks for new blocks
        const string HoldChannel = "PaoloShip.hold"; // to the ship script of this grid: do not turn, somebody docks (true), or look for new
                                               // blocks, there are more of them now (false). The same text as there
        const string IgnoreTag = "Ignore";     // blocks with this in the name are left alone
        const string SmallGridTag = "[SMALL]"; // a connector with this in the name is given to small grid ships only (a port in a niche where no large
                                               // grid fits); a ship says what it is itself, with the current DockRadio.cs. "" = no such ports
        const double RoomWide = 20, RoomDeep = 40; // m to the side and ahead of a port that the script looks at for the free room. A ship gets the tightest port
                                               // it fits in, so the roomy ones stay free for the big ships. Only the order depends on it: no port is refused
        const double RoomSec = 600;            // s between two looks at the room in front of the same port
        const int RoomProbes = 100;            // cells of the grid looked at in one run for that
        const string LostChannel = "PaoloDrone.lost"; // a defence drone says here why it blows itself up (ReportChannel of src/AssaultDrone), "" = do not listen
        const int LostKeep = 4;                // that many of the last lost drones are shown
        const double LostShowSec = 3600;       // s a lost drone stays on the screen
        const double LostSameSec = 10;         // s: the drone says it twice; the same sender within this time counts once
        const double CpuMs = 0.15;             // ms that one run may take on the average. After a dear run the next ones are left out until the average
                                               // is back under it: the script answers later, and the server does not switch the block off for its load.
                                               // A line CpuMs=0.3 in Custom Data of this block goes before it; 0 = no limit. What the server allows
                                               // only its admin knows, the game does not tell a script
        const int CpuSkipMax = 12;             // runs left out in a row at most, however dear the one before was
        const double IdleSec = 1;              // s between two runs that work while nothing goes on (nobody docks, no repair, no laser link, no order
                                               // of a ship); a message wakes the script at once. 0 = it works in every run
        // ----------------------

        IMyShipController _pit;
        readonly List<IMyShipController> _ctrl = new List<IMyShipController>();
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<IMyDefensiveCombatBlock> _defs = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly StringBuilder _hb = new StringBuilder();
        double _time, _lookT = -1e9;
        int _phase;
        // The load: _cpuDebt is what the runs took above CpuMs and the runs left out have not paid back yet.
        double _cpuMs = CpuMs, _cpuDebt, _cpuAvg, _cpuTop, _cpuOut, _lag, _fullT = -1e9;
        int _cpuRuns;
        bool _busy = true;
        string _echo = "";
        double _holdT = -1e9;
        readonly HashSet<long> _ids = new HashSet<long>();
        bool _idsSet;
        bool _near;                            // somebody asks for a port or stands in front of one
        string _shown = "";
        const MyShipConnectorStatus Locked = MyShipConnectorStatus.Connected;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            _nhQuiet = false;   // set here only so that the game's compiler does not warn that nothing sets it
            if (LaserBase) { _netOn += LaserHear; _llBase = true; }
            if (StockOn) _netOn += StockHear;
            Refresh();
            if (DronePort || DockPort) DroneRadio();
        }

        // A line "key=value" in Custom Data of this block; none or an empty one = def. Any other text there is left alone.
        string Setting(string key, string def)
        {
            foreach (var l in (Me.CustomData ?? "").Split('\n'))
            {
                string t = l.Trim(); int i = t.IndexOf('=');
                if (i <= 0 || !string.Equals(t.Substring(0, i).Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
                t = t.Substring(i + 1).Trim();
                if (t.Length > 0) return t;
            }
            return def;
        }

        string _dkCh = DockChannel;            // the channel of the ports now
        // The ports of the welder drones: the same line counts, on a channel of their own. Repairs (.fix, .fixed) stay on DroneChannel for all.
        string DronePortCh { get { return _dkCh == DockChannel ? DroneChannel : DroneChannel + "." + _dkCh; } }

        void Refresh()
        {
            _lookT = _time; _pit = null;
            double ms;
            _cpuMs = NetNum(Setting("CpuMs", ""), out ms) && ms >= 0 ? ms : CpuMs;
            string ch = Setting("DockChannel", DockChannel);
            if (ch != _dkCh)
            {
                _dkCh = ch;
                if (_dkIn != null) { IGC.DisableBroadcastListener(_dkIn); _dkIn = null; }
                if (_drIn != null) { IGC.DisableBroadcastListener(_drIn); _drIn = null; }
            }
            _ctrl.Clear(); _cons.Clear(); _moves.Clear(); _defs.Clear(); _mech.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            int best = -1;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                var mb = b as IMyMechanicalConnectionBlock; if (mb != null) { _mech.Add(mb); continue; }
                var con = b as IMyShipConnector; if (con != null) { _cons.Add(con); continue; }
                var mv = b as IMyFlightMovementBlock; if (mv != null) { _moves.Add(mv); continue; }
                var df = b as IMyDefensiveCombatBlock; if (df != null) { _defs.Add(df); continue; }
                var c = b as IMyShipController;
                if (c == null) continue;
                _ctrl.Add(c);
                // The one that flies the ship: the main cockpit, then any on the grid of this programmable block.
                int n = (c.IsMainCockpit ? 100 : 0) + (c.CubeGrid == Me.CubeGrid ? 10 : 0) + (c.IsFunctional ? 1 : 0);
                if (n > best) { best = n; _pit = c; }
            }
            if (LaserBase) LaserSetup(_tmp);
            // A block that was not there before (the drone built it, or the player did): the ship script looks for it too.
            // By the id, not the number: a block built anew in the place of a lost one is a new one.
            bool grown = false;
            for (int i = 0; i < _tmp.Count && !grown; i++) grown = !_ids.Contains(_tmp[i].EntityId);
            if (grown && _idsSet) IGC.SendBroadcastMessage(HoldChannel, false, TransmissionDistance.CurrentConstruct);
            if (grown || _ids.Count != _tmp.Count) { _ids.Clear(); for (int i = 0; i < _tmp.Count; i++) _ids.Add(_tmp[i].EntityId); }
            _idsSet = true;
        }

        // ---------- defence drones that begin to blow themselves up: a warning, the drone may still call it off; nothing is answered ----------
        class Lost { public long From; public string Name, Why; public Vector3D At; public double T; }
        readonly List<Lost> _lost = new List<Lost>();
        IMyBroadcastListener _lostIn;
        readonly Dictionary<long, double> _lostSeen = new Dictionary<long, double>();   // sender: when its first word came; kept for LostSameSec, whatever is shown
        readonly List<long> _lostOld = new List<long>();

        void LostTick()
        {
            if (_lostIn == null) _lostIn = IGC.RegisterBroadcastListener(LostChannel);
            while (_lostIn.HasPendingMessage)
            {
                var m = _lostIn.AcceptMessage();
                if (!(m.Data is MyTuple<string, Vector3D, string>)) continue;
                var d = (MyTuple<string, Vector3D, string>)m.Data;
                // The second word of the same drone changes nothing: the list stays in the order of the first words.
                double seen;
                if (_lostSeen.TryGetValue(m.Source, out seen) && _time - seen < LostSameSec) continue;
                _lostSeen[m.Source] = _time;
                _lost.Add(new Lost { From = m.Source, Name = Short(d.Item1, 24), Why = Short(d.Item3, 60), At = d.Item2, T = _time });
            }
            if (_lostSeen.Count > 0)
            {
                _lostOld.Clear();
                foreach (var p in _lostSeen) if (_time - p.Value >= LostSameSec) _lostOld.Add(p.Key);
                for (int i = 0; i < _lostOld.Count; i++) _lostSeen.Remove(_lostOld[i]);
            }
            while (_lost.Count > 0 && (_lost.Count > LostKeep || _time - _lost[0].T > LostShowSec)) _lost.RemoveAt(0);
        }

        static string Short(string s, int n) { s = (s ?? "").Replace('\n', ' ').Replace('\r', ' '); return s.Length > n ? s.Substring(0, n) : s; }

        // The newest one first. The distance is from this programmable block to where the drone was.
        string LostText()
        {
            string t = "";
            for (int i = _lost.Count - 1; i >= 0; i--)
            {
                var l = _lost[i];
                double ago = _time - l.T;
                t += (t.Length > 0 ? "\n" : "") + "Dron " + l.Name + ": " + l.Why + ", " + Vector3D.Distance(l.At, Me.GetPosition()).ToString("0") + " m, "
                    + (ago < 60 ? ago.ToString("0") + " s" : (ago / 60).ToString("0") + " min") + " temu";
            }
            return t;
        }

        public void Main(string arg, UpdateType u)
        {
            double dt = Runtime.TimeSinceLastRun.TotalSeconds, last = Runtime.LastRunTimeMs;
            _time += dt;
            // The first run tells what the compiling took.
            if (++_cpuRuns > 2) { _cpuAvg += (last - _cpuAvg) * 0.02; if (last > _cpuTop) _cpuTop = last; }
            _cpuDebt = Math.Min(Math.Max(0, _cpuDebt + last - _cpuMs), _cpuMs * CpuSkipMax);
            // Left out: the load is paid back first; or nothing goes on and nobody has said anything. A command always runs.
            bool skip = (arg ?? "").Trim().Length == 0 && (_cpuDebt > 0 || !_busy && _time - _fullT < IdleSec && !Mail());
            _cpuOut += ((skip ? 1 : 0) - _cpuOut) * 0.02;
            if (skip) { _lag += dt; Echo(_echo); return; }
            double lag = _lag;
            _lag = 0; _fullT = _time;
            if (FixOn) _netT += lag;                // Service.cs runs the clock of Net.cs by the time of one run
            bool look = (arg ?? "").Trim().ToLowerInvariant() == "refresh" || _time - _lookT > RefreshSec && _fxAt < 0;
            if (look) { Refresh(); if (DronePort || DockPort) DroneRadio(); }
            _phase = (int)(_time / 8);
            _near = DroneStays();
            // The ship script on this grid (StartShip) must not turn the ship now.
            if (_near && _time - _holdT >= 1) { _holdT = _time; IGC.SendBroadcastMessage(HoldChannel, true, TransmissionDistance.CurrentConstruct); }
            if (DronePort || DockPort) DockTick();
            ServiceTick();                          // src/Modules/Service.cs
            // Without repairs nobody else reads the messages and runs the clock of Net.cs: the laser needs both.
            if (!FixOn && (LaserBase || StockOn)) { FixMail(); NetTick(dt + lag); }
            if (LaserBase) LaserTick(_pit != null && !_pit.Closed ? (Vector3D)_pit.GetShipVelocities().LinearVelocity : Vector3D.Zero);
            string t = "KONTROLA LOTOW";
            if (DockPort || DronePort) t += "\nKanal: " + _dkCh + (_dkCh != DockChannel ? " (Custom Data)" : " (ze skryptu)");
            // One dear thing in a run: looking for blocks, drawing the screens, counting the stock.
            if (DronePort || DockPort) { string d = DockText(); if (d.Length > 0) t += "\n" + d; if (!look) AtcTick(); }
            if (!look && _atcDraw != _time) StockTick(_time);     // src/Modules/Stock.cs
            string fix = FixText(); if (fix.Length > 0) t += "\n" + fix;
            if (LaserBase && _llAnt.Count > 0) t += "\n" + LaserText();
            string st = StockText(); if (st.Length > 0) t += "\n" + st;
            if (LostChannel.Length > 0) { LostTick(); string lo = LostText(); if (lo.Length > 0) t += "\n" + lo; }
            if (PbScreen && t != _shown && Me.SurfaceCount > 0)
            {
                _shown = t;
                var s = Me.GetSurface(0);
                s.ContentType = ContentType.TEXT_AND_IMAGE;
                s.WriteText(t);
            }
            _busy = _near || _fxJob != null || _fxAlt != null || _fxWho != 0 || _fxList.Count > 0 || _llPeer != 0 || _skWish.Count > 0;
            _echo = t + (_rmText.Length > 0 ? "\nMiejsce przed portami, szer. x gleb. w m, od najciasniejszego: " + _rmText : "") + "\nCPU: srednio " + _cpuAvg.ToString("0.00") + " ms na cykl, limit " + (_cpuMs > 0 ? _cpuMs.ToString("0.00") : "brak") + ", szczyt " + _cpuTop.ToString("0.00")
                + " ms, pominiete " + (_cpuOut * 100).ToString("0") + " % cykli" + (_busy ? "" : ", czuwanie")
                + "\nRuntime " + last.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount;
            Echo(_echo);
        }

        // Somebody has said something that waits to be read.
        bool Mail() { return IGC.UnicastListener.HasPendingMessage || Pends(_dkIn) || Pends(_drIn) || Pends(_fxIn) || Pends(_netIn) || Pends(_lostIn); }
        static bool Pends(IMyBroadcastListener l) { return l != null && l.HasPendingMessage; }

        // =====================================================================
        // Ports for other ships: welder drones (src/WelderDrone, on DroneChannel) and any other ones
        // (DockChannel, the protocol for their scripts is in docs/dock-protocol.md). Each gets a connector
        // of its own, and the answer goes to its programmable block only: all of them can use one channel.
        // =====================================================================

        // The ship must not turn: somebody asks, or is in front of a port, even one that is gone.
        bool DroneStays()
        {
            for (int i = 0; i < _docks.Count; i++) if (DockAsks(_docks[i]) || DockWay(_docks[i]) || DockFix(_docks[i])) return true;
            return false;
        }

        // Port 0: there is no free one.
        MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>> NoPort()
        {
            return new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(MatrixD.Identity, Vector3D.Zero, Vector3D.Zero, Vector3D.Zero, 0,
                new MyTuple<bool, bool, long, long, long, Vector3D>(false, false, 0, 0, Me.EntityId, new Vector3D(1e9, -1e9, 0)));
        }

        // Why no ship may dock now, "" = it may. A station never moves; a ship needs a cockpit that tells how it moves.
        string BaseNo(IMyShipConnector port)
        {
            if (port.CubeGrid.IsStatic) return "";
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
            var oc = port.Status == Locked ? port.OtherConnector : null;
            return new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>(m, v, w, hull.Center, hull.Radius,
                new MyTuple<bool, bool, long, long, long, Vector3D>(held, works, port.EntityId, oc != null ? oc.EntityId : 0, Me.EntityId, shut ? new Vector3D(b0, b1, 0) : new Vector3D(1e9, -1e9, 0)));
        }

        IMyShipConnector DroneHost(long con)
        {
            for (int i = 0; i < _cons.Count; i++)
            {
                var c = _cons[i];
                if (c.Closed || c.Status != Locked) continue;
                var o = c.OtherConnector;
                if (o != null && o.EntityId == con && Ours(c)) return c;
            }
            return null;
        }

        // Full size connector on the main grid, switched on, without Ignore in the name.
        bool DroneFits(IMyShipConnector c) { return DroneBad(c) == ""; }

        // What is wrong with the connector, "" = nothing, null = it is not for the drone at all.
        bool _sm, _sg;                         // the ship that is looked at now has a small connector (Dock.Sm), is a small grid (Dock.Sg)
        bool SmallOnly(IMyShipConnector c) { return SmallGridTag.Length > 0 && c.CustomName.IndexOf(SmallGridTag, StringComparison.OrdinalIgnoreCase) >= 0; }
        string DroneBad(IMyShipConnector c)
        {
            if (c.Closed || !Ours(c) || c.CustomName.Contains(IgnoreTag)) return null;
            if (c.CubeGrid.GridSizeEnum != MyCubeSize.Large || c.BlockDefinition.SubtypeId.EndsWith("Small") != _sm || !_sg && SmallOnly(c)) return null;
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

        // For Service.cs. Its drones talk on DroneChannel, for all of them at once.
        const double RepairWaitSec = 180;          // s that another ship waits for its port until the drone makes way
        IMyBroadcastListener _fxIn;
        bool FixOn { get { return RepairAsk && DronePort; } }
        void FixMail() { while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage()); }
        void FixInbox()
        {
            if (_fxIn == null) _fxIn = IGC.RegisterBroadcastListener(DroneChannel + ".fixed");
            while (_fxIn.HasPendingMessage)
            {
                var m = _fxIn.AcceptMessage();
                if (!(m.Data is MyTuple<long, int, int, int>)) continue;
                var d = (MyTuple<long, int, int, int>)m.Data;
                if (d.Item1 == Me.EntityId) FixHear(m.Source, d.Item2, d.Item3, d.Item4);
            }
        }
        void FixPost(IMyCubeGrid g, string text) { IGC.SendBroadcastMessage(DroneChannel + ".fix", new MyTuple<MatrixD, string>(g.WorldMatrix, text)); }
        bool FixIsDrone(IMyCubeGrid o)
        {
            for (int i = 0; i < _docks.Count; i++) if (_docks[i].Drone && (_fxWho == 0 || _docks[i].Src == _fxWho) && IsPart(o, DockGrid(_docks[i].Con))) return true;
            return false;
        }
        // A welder drone may leave its port at any time.
        bool FixAlien(IMyCubeGrid o)
        {
            for (int i = 0; i < _docks.Count; i++) if (_docks[i].Drone && IsPart(o, DockGrid(_docks[i].Con))) return true;
            return false;
        }
        // Is there a drone that can work on a docked ship?
        bool FixAble() { foreach (var c in _nhOffer.Values) if (c.Docked && _netT - c.T < 60) return true; return false; }

        string FixAltWait { get { return _fxAlt.G != null && !FixAble() ? "czeka na drona z nowym skryptem" : "czeka na drona wlasciciela"; } }

        // The ships docked here now. Not a station, not a drone, not one with Ignore in the name of its connector, and not one that looks after itself.
        bool _fxHears; double _fxShipsT = -1e9;
        void FixDocked()
        {
            if (!_fxHears) { _fxHears = true; if (RepairDocked) _netOn += FixCalls; }
            if (!RepairDocked || _time - _fxShipsT < 0.5) return;
            _fxShipsT = _time; _fxShips.Clear();
            for (int i = 0; i < _cons.Count; i++)
            {
                var o = _cons[i].Closed || _cons[i].Status != Locked ? null : _cons[i].OtherConnector;
                if (o == null || o.IsSameConstructAs(Me) || o.CubeGrid.IsStatic || o.CubeGrid.GridSizeEnum != VRage.Game.MyCubeSize.Large || o.CustomName.Contains(IgnoreTag) || FixAlien(o.CubeGrid)) continue;
                bool self = false;
                foreach (var c in _fxCalls)
                {
                    if (_time - c.Value.Last > 45 || c.Value.Has < _time - 90 && _time - c.Value.First > 45) continue;
                    var b = GridTerminalSystem.GetBlockWithId(c.Key);
                    if (b != null && b.CubeGrid != null && b.CubeGrid.IsSameConstructAs(o.CubeGrid)) self = true;
                }
                if (!self) _fxShips.Add(o.CubeGrid);
            }
        }

        // A docked ship may have a drone of its own (its calls say so, half a minute after the first one): two drones at one block would collide.
        class FxCall { public double First, Last, Has = -1e9; }
        readonly Dictionary<long, FxCall> _fxCalls = new Dictionary<long, FxCall>();
        void FixCalls(NetMsg m)
        {
            if (!m.All || m.Kind != "NAPRAWA") return;
            FxCall c;
            if (!_fxCalls.TryGetValue(m.From, out c)) { if (_fxCalls.Count > 20) _fxCalls.Clear(); _fxCalls[m.From] = c = new FxCall { First = _time, Last = _time }; }
            if (_time - c.Last > 45) c.First = _time;
            c.Last = _time;
            if (m.Get("ma") == "1") c.Has = _time;
        }

        const string FixWait = "czeka na drona (komenda start w dronie)";
        bool FixNozzle { get { return false; } }   // switching thrusters off for the drone is in ServiceGuest.cs only
        string FixBusy() { return PilotInput() ? "sterujesz statkiem" : Fleeing() ? "leci blok AI" : FixGuest() ? "przepuszczam statek do portu" : ""; }

        // The drone holds the turn of the port while it repairs. After 3 min another ship may dock or leave first; the one it works on may leave at once.
        bool FixGuest()
        {
            for (int i = 0; i < _docks.Count; i++)
            {
                var s = _docks[i];
                if (!s.Drone && DockAsks(s) && (s.No == OtherDocks && (_time - s.Since > RepairWaitSec || _fxJob != null && _fxJob.G != null && IsPart(_fxJob.G, DockGrid(s.Con))) || _turn == s.Con)) return true;
            }
            return false;
        }

        // For Lane.cs: how many ships it talks to; somebody docked or left; the connector of one that has just let go.
        int LaneShips() { return _docks.Count; }
        void LaneNew() { for (int i = 0; i < _docks.Count; i++) _docks[i].Check = -1e9; }       // every way out is checked anew
        bool LaneLeft(IMyShipConnector c)
        {
            for (int k = 0; k < _docks.Count; k++) if (c.EntityId == _docks[k].Con && DroneHost(c.EntityId) == null) return true;
            return false;
        }

        // Nothing of this ship and of the ships docked to it stands between the connector and the place where the drone lines up.
        // Otherwise b0..b1 say where.
        bool DroneClear(IMyShipConnector c, out double b0, out double b1, Dock s)
        {
            b0 = 1e9; b1 = -1e9;
            if (!DockCheckClearance && !s.Drone) return true;
            var self = DockGrid(s.Con);
            double half = s.Half, len = s.Len;
            MatrixD m = DroneFace(c);
            DroneGuests();
            var hull = DroneHull(c.CubeGrid, self);
            Vector3D x = m.Translation - hull.Center;
            double b = x.Dot(m.Forward), q = b * b - x.LengthSquared() + Math.Pow(hull.Radius + 15, 2);
            double end = Math.Max(30, q > 0 ? Math.Sqrt(q) - b : 0) + len;    // StandDist of the drone, plus its tail
            DroneLane(c.CubeGrid, m, end, false, s.Been.Contains(c.EntityId), ref b0, ref b1, half < 1.3, half, len + 0.5);
            foreach (var g in _drGrids) if (g != c.CubeGrid) DroneLane(g, m, end, g.GridSizeEnum == MyCubeSize.Small, false, ref b0, ref b1, false, half);
            foreach (var g in _drGuests) if (!IsPart(g, self)) DroneLane(g, m, end, true, false, ref b0, ref b1, false, half);
            return b1 < 0;
        }

        class Dock
        {
            public long Con, Src;              // its connector and its PB
            public string Name = "statek";
            public bool Drone;                 // a welder drone: talks on DroneChannel
            public bool Sg;                    // a small grid: may get the ports with SmallGridTag
            public bool Sm;                    // has a small connector: gets only the small ports, the others never get one
            public double Half, Len;           // m: half of the width across the connector, length behind it
            public IMyShipConnector P;         // given to it
            public double Heard, Since, Ask = -1e9, Way = -1e9, Fix = -1e9, Sent = -1e9, Check = -1e9, ScanT = -1e9;
            public int Scan = -1;
            public bool Shut;
            public IMyShipConnector Spare;     // free, but kept for a drone that is away
            public double B0, B1;
            public string No = "", Why = "", WhyNew = "";
            public HashSet<long> Been = new HashSet<long>();
            public List<IMyShipConnector> Ord = new List<IMyShipConnector>();   // the ports in the order it is offered them
        }

        IMyBroadcastListener _dkIn, _drIn;
        readonly List<Dock> _docks = new List<Dock>();
        long _turn, _turnLast;                 // the ship that may fly now: one at a time
        double _turnT = -1e9, _turn0, _turnEnd = -1e9;
        bool _dkWork;                          // one check of a way out per run

        const string OtherDocks = "inny statek dokuje";
        bool DockAsks(Dock s) { return s.P != null && _time - s.Ask < 5; }
        bool DockWay(Dock s) { return _time - s.Way < 5; }
        bool DockFix(Dock s) { return _time - s.Fix < 5; }     // a drone that flies close to this ship to repair it

        void DockTick()
        {
            if (DockPort && _dkIn == null) _dkIn = IGC.RegisterBroadcastListener(_dkCh + ".ask");
            if (DronePort && _drIn == null) _drIn = IGC.RegisterBroadcastListener(DronePortCh + ".dron");
            while (_dkIn != null && _dkIn.HasPendingMessage)
            {
                // Its connector, its base (0 = unknown), the port it knows, flags, half width, length.
                var q = _dkIn.AcceptMessage();
                if (!(q.Data is MyTuple<long, long, long, int, double, double>)) continue;
                var d = (MyTuple<long, long, long, int, double, double>)q.Data;
                DockHear(false, q.Source, d.Item1, d.Item2, d.Item3, d.Item4, d.Item5 > 1.25 ? Math.Min(d.Item5, 20) : 1.25, d.Item6 > 2.5 ? Math.Min(d.Item6, 100) : 2.5);
            }
            while (_drIn != null && _drIn.HasPendingMessage)
            {
                // The same without the size: 2.5 m wide, 5 m long.
                var q = _drIn.AcceptMessage();
                if (!(q.Data is MyTuple<long, long, long, int>)) continue;
                var d = (MyTuple<long, long, long, int>)q.Data;
                DockHear(true, q.Source, d.Item1, d.Item2, d.Item3, d.Item4, 1.25, 5);
            }
            if (_docks.Count > 0) DroneGuests();
            _dkWork = false;
            for (int i = 0; i < _docks.Count; i++)
            {
                var s = _docks[i];
                if (_time - s.Heard > 60) continue;
                _sm = s.Sm; _sg = s.Sg;
                DockPick(s);
                if (_time - s.Sent < (DockAsks(s) || DockWay(s) ? 0.1 : 1)) continue;
                s.Sent = _time;
                if (s.P == null || s.P.Closed) { AtcTransmit(s.Con, IGC.SendUnicastMessage(s.Src, (s.Drone ? DronePortCh : _dkCh) + ".port", NoPort()), null, false, false, "brak portu" + s.Why); continue; }
                bool docked = DroneHost(s.Con) != null, works = s.P.IsWorking && (docked || DroneFits(s.P) && !DockTaken(s.P, s)), ok = false;
                s.No = !DockAsks(s) ? "" : BaseNo(s.P);
                if (DockFix(s))
                {
                    // It holds the turn all the time: nobody docks while it is beside the ship.
                    s.No = BaseNo(s.P);
                    if (s.No.Length == 0) { DockTurn(s.Con, true); if (_turn == s.Con) ok = true; else s.No = OtherDocks; }
                }
                else if (DockAsks(s) && s.No.Length == 0)
                {
                    // In front of the port it needs the consent also to back out: B0..B1 tell it where it is blocked.
                    if (!works) s.No = "port nie nadaje sie";
                    else if (!DockWay(s) && (s.Shut && !s.Drone || s.Check < 0)) s.No = s.Shut ? "wylot zasloniety" : "sprawdzam wylot";
                    else if (!DockTurn(s.Con, DockWay(s))) s.No = OtherDocks;
                    else ok = true;
                }
                bool sent = IGC.SendUnicastMessage(s.Src, (s.Drone ? DronePortCh : _dkCh) + ".port", PortMsg(s.P, DroneHull(s.P.CubeGrid, DockGrid(s.Con)), ok, works, s.Shut, s.B0, s.B1));
                AtcTransmit(s.Con, sent, s.P, ok, works, s.No);
            }
            _sm = _sg = false;
            if (!_dkWork) RoomTick();
        }

        // f: 1 = wants to dock or leave, 2 = is in front of the port, 4 = has stood there, 16 = repairs this ship, 32 = its connector is a small one, 64 = it is a small grid; 8 alone = known is one of the ports where it has stood.
        void DockHear(bool drone, long src, long con, long home, long known, int f, double half, double len)
        {
            bool mine = home == Me.EntityId;
            var host = DroneHost(con);
            if (con == 0 || !mine && home != 0 && host == null) return;     // it has another base
            Dock s = null;
            for (int i = 0; i < _docks.Count; i++) if (_docks[i].Con == con) s = _docks[i];
            if (f == 8) { if (mine && s != null) s.Been.Add(known); return; }
            if (s == null)
            {
                for (int i = _docks.Count - 1; i >= 0; i--) if (_time - _docks[i].Heard > 600) _docks.RemoveAt(i);
                if (_docks.Count > 11) return;
                s = new Dock { Con = con, Drone = drone };
                if (drone) s.Name = "drona";
                _docks.Add(s);
            }
            if (half != s.Half || len != s.Len) { s.Half = half; s.Len = len; s.Check = -1e9; }
            s.Src = src; s.Heard = _time;
            s.Sm = _sm = !drone && (f & 32) != 0;
            s.Sg = _sg = (f & 64) != 0;
            if (s.P == null || mine && (f & 2) != 0)                         // after a recompile, or it is in front of that one
                for (int i = 0; i < _cons.Count; i++)
                    if (_cons[i].EntityId == known && Ours(_cons[i]) && DroneBad(_cons[i]) != null && ((f & 2) != 0 || DroneFits(_cons[i]) && !DockTaken(_cons[i], s) && !DockKept(_cons[i], s))) DockGive(s, _cons[i]);
            if ((f & 4) != 0) s.Been.Add(known);
            // It does not know any more how it was turned there: then the blocks beside the lane count again.
            else if ((f & 1) != 0 && host == null && s.Been.Remove(known)) s.Check = -1e9;
            s.Way = mine && (f & 2) != 0 ? _time : -1e9;
            s.Fix = mine && (f & 16) != 0 ? _time : -1e9;
            if (mine && (f & 1) != 0 && s.P != null && s.P.EntityId == known) { if (_time - s.Ask > 5) s.Since = _time; s.Ask = _time; }
            else s.Ask = -1e9;
            AtcReceive(con, f, mine);
            _sm = _sg = false;
        }

        // Where it stands; otherwise the one it had, as long as no other ship took it; otherwise another free one.
        void DockPick(Dock s)
        {
            var host = DroneHost(s.Con);
            if (host != null) { DockGive(s, host); s.Been.Add(host.EntityId); var g = DockGrid(s.Con); if (g != null) s.Name = g.CustomName; }
            bool alive = s.P != null && !s.P.Closed, fly = DockAsks(s) || DockWay(s);
            bool bad = !alive || host == null && (!DroneFits(s.P) || DockTaken(s.P, s) || !s.Drone && !fly && DockKept(s.P, s));
            if (alive && !_dkWork && _time - s.Check > (fly ? 3 : s.Drone ? 1e8 : 15)) { _dkWork = true; s.Shut = !DroneClear(s.P, out s.B0, out s.B1, s); s.Check = _time; }
            if (host != null || alive && _time - s.Way < 20 || !bad && !(s.Shut && (fly || !s.Drone))) { s.Scan = -1; s.Why = ""; return; }
            if (_dkWork) return;
            if (s.Scan < 0) { if (_time - s.ScanT < 5) return; s.Scan = 0; s.WhyNew = ""; s.Spare = null; RoomSort(s); }
            if (s.Scan >= s.Ord.Count)
            {
                s.Scan = -1; s.ScanT = _time;
                if (s.Spare != null && !DockTaken(s.Spare, s)) { DockGive(s, s.Spare); return; }     // the way out is checked before the consent
                // A drone goes on hearing of its old port: it waits for it near the base.
                s.Why = s.WhyNew; if (bad && !s.Drone) s.P = null; return;
            }
            var c = s.Ord[s.Scan++];
            string no = DroneBad(c);
            if (no == null)
            {
                // Good for a small grid only: the screen says why this ship does not get it.
                if (!_sg && SmallOnly(c)) { _sg = true; if (DroneBad(c) != null) s.WhyNew += ", " + c.CustomName + " tylko dla small grid"; _sg = false; }
                return;
            }
            double b0 = 0, b1;
            if (no.Length == 0 && DockTaken(c, s)) no = " zajety";
            if (no.Length == 0) { _dkWork = true; if (!DroneClear(c, out b0, out b1, s)) no = " ma zasloniety wylot " + Math.Max(0, b0).ToString("0") + " m od portu"; }
            if (no.Length == 0 && DockKept(c, s)) { if (s.Drone) s.Spare = c; no = " trzymany dla innego drona"; }
            if (no.Length > 0) { s.WhyNew += ", " + c.CustomName + no; return; }
            DockGive(s, c); s.Shut = false; s.Check = _time; s.Scan = -1; s.Why = "";
        }

        // ---------- the free room in front of each port, and the order in which a ship is offered the ports ----------
        // Free[k]: m free ahead of the face in the ring of cells k cells away from the axis of the port (0 = the axis), 1e9 = nothing within RoomDeep.
        // Only the grid of the port counts, not what stands on rotors and pistons nor the ships docked beside it.
        class Room { public double[] Free; public double Key, At; public string Text; }
        readonly Dictionary<long, Room> _rooms = new Dictionary<long, Room>();
        readonly Dictionary<IMyShipConnector, double> _rmRank = new Dictionary<IMyShipConnector, double>();
        readonly List<Room> _rmList = new List<Room>();
        IMyShipConnector _rmC;                 // the port that is measured now
        int _rmCon = -1, _rmK, _rmT, _rmP, _rmLim, _rmN, _rmD;
        int[] _rmNew;
        Vector3I _rmAt, _rmF, _rmR, _rmU;
        double _rmNext;
        string _rmText = "";

        // A small grid: the ports marked for small grids first. Then the ports it fits in, the tightest first; at last the others, the roomiest first.
        // A port that is not measured yet counts as a roomy one.
        void RoomSort(Dock s)
        {
            s.Ord.Clear(); s.Ord.AddRange(_cons);
            _rmRank.Clear();
            for (int i = 0; i < _cons.Count; i++) _rmRank[_cons[i]] = RoomRank(s, _cons[i]) + i * 1e-3;
            s.Ord.Sort((a, b) => _rmRank[a].CompareTo(_rmRank[b]));
        }

        double RoomRank(Dock s, IMyShipConnector c)
        {
            if (DroneBad(c) == null) return 3e6;
            Room r;
            double key = _rooms.TryGetValue(c.EntityId, out r) ? r.Key : 9e4;
            if (_sg && SmallOnly(c)) return key;
            bool fits = true;
            if (r != null)
            {
                double gs = c.CubeGrid.GridSize;
                for (int k = 0; k < r.Free.Length; k++) if ((k == 0 || k * gs - gs / 2 < s.Half) && r.Free[k] < s.Len) fits = false;
            }
            return fits ? 1e6 + key : 2e6 + 1e5 - key;
        }

        static int RoomDot(Vector3I a, Vector3I b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }

        // RoomProbes cells in a run: ring after ring round the axis of the port, each one as far ahead as the ring inside it is free.
        void RoomTick()
        {
            if (_rmC == null)
            {
                if (_time < _rmNext) return;
                for (int n = 0; n < _cons.Count && _rmC == null; n++)
                {
                    _rmCon = (_rmCon + 1) % _cons.Count;
                    var c = _cons[_rmCon];
                    Room r;
                    if (Ours(c) && (!_rooms.TryGetValue(c.EntityId, out r) || _time - r.At > RoomSec)) _rmC = c;
                }
                if (_rmC == null) { _rmNext = _time + 10; return; }
                var o = _rmC.Orientation;
                _rmF = Base6Directions.GetIntVector(o.Forward); _rmU = Base6Directions.GetIntVector(o.Up); _rmR = Base6Directions.GetIntVector(o.Left);
                Vector3I a = _rmC.Position;
                _rmAt = a + _rmF * (Math.Max(RoomDot(_rmC.Max, _rmF), RoomDot(_rmC.Min, _rmF)) - RoomDot(a, _rmF) + 1);
                double gs = _rmC.CubeGrid.GridSize;
                _rmN = (int)Math.Ceiling(RoomWide / gs); _rmD = (int)Math.Ceiling(RoomDeep / gs);
                _rmNew = new int[_rmN + 1];
                _rmK = _rmT = _rmP = 0; _rmLim = _rmD;
            }
            if (_rmC.Closed) { _rmC = null; return; }
            var g = _rmC.CubeGrid;
            for (int n = 0; n < RoomProbes; n++)
            {
                if (_rmT >= _rmLim)
                {
                    _rmNew[_rmK++] = _rmLim; _rmT = _rmP = 0;
                    if (_rmK > _rmN || _rmLim == 0) { for (; _rmK <= _rmN; _rmK++) _rmNew[_rmK] = _rmLim; RoomDone(); return; }
                    continue;
                }
                int i = 0, j = 0, k = _rmK;
                if (k > 0)
                {
                    int side = _rmP / (2 * k), q = _rmP % (2 * k) - k;
                    i = side == 0 ? q : side == 1 ? k : side == 2 ? -q : -k;
                    j = side == 0 ? -k : side == 1 ? q : side == 2 ? k : -q;
                }
                if (g.CubeExists(_rmAt + _rmF * _rmT + _rmR * i + _rmU * j)) { _rmLim = _rmT; continue; }
                if (++_rmP >= Math.Max(1, 8 * k)) { _rmP = 0; _rmT++; }
            }
        }

        void RoomDone()
        {
            double gs = _rmC.CubeGrid.GridSize;
            var r = new Room { At = _time, Free = new double[_rmN + 1] };
            int wide = 0;
            for (int k = 0; k <= _rmN; k++)
            {
                r.Free[k] = _rmNew[k] >= _rmD ? 1e9 : _rmNew[k] * gs;
                r.Key += _rmNew[k] * gs;
                if (_rmNew[k] > 0) wide = k;
            }
            r.Text = _rmC.CustomName + " " + (_rmNew[0] == 0 ? "zasloniety" : ((2 * wide + 1) * gs).ToString("0.#") + "x" + (_rmNew[0] >= _rmD ? RoomDeep.ToString("0") + "+" : (_rmNew[0] * gs).ToString("0.#")));
            _rooms[_rmC.EntityId] = r;
            _rmC = null;
            _rmList.Clear();
            for (int i = 0; i < _cons.Count; i++) { Room o; if (Ours(_cons[i]) && _rooms.TryGetValue(_cons[i].EntityId, out o)) _rmList.Add(o); }
            _rmList.Sort((a, b) => a.Key.CompareTo(b.Key));
            _rmText = "";
            for (int i = 0; i < _rmList.Count; i++) _rmText += (i > 0 ? ", " : "") + _rmList[i].Text;
        }

        void DockGive(Dock s, IMyShipConnector c)
        {
            if (c == s.P) return;
            s.P = c; s.Ask = s.Sent = s.Check = -1e9; s.Shut = false;            // it has to ask for the new one
        }

        // Another ship stands there, or one that asks was first.
        bool DockTaken(IMyShipConnector c, Dock s)
        {
            if (c.Status == Locked) { var o = c.OtherConnector; return o == null || o.EntityId != s.Con; }
            bool asks = DockAsks(s);
            for (int i = 0; i < _docks.Count; i++)
            {
                var o = _docks[i];
                if (o == s || o.P != c) continue;
                if (DockWay(o) || DockAsks(o) && (!asks || s.P != c || o.Since < s.Since || o.Since == s.Since && i < _docks.IndexOf(s))) return true;
            }
            return false;
        }

        // A drone that is away and is heard comes back to it. Another drone takes it only when there is no other one.
        bool DockKept(IMyShipConnector c, Dock s)
        {
            for (int i = 0; i < _docks.Count; i++)
            {
                var o = _docks[i];
                if (o != s && o.Drone && o.P == c && _time - o.Heard < 60 && c.Status != Locked) return true;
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
            bool drone = false;
            for (int i = 0; i < _docks.Count; i++)
            {
                var s = _docks[i];
                drone |= s.Drone;
                t += (i > 0 ? "\n" : "") + "Port dla " + s.Name + ": ";
                if (_time - s.Heard > 60) t += "milczy od " + ((_time - s.Heard) / 60).ToString("0") + " min";
                else if (s.P == null || s.P.Closed) t += "brak wolnego" + s.Why;
                else t += s.P.CustomName + (DroneHost(s.Con) != null ? ", w porcie" : s.Shut ? ", WYLOT ZASLONIETY" + s.Why : "") + (DockFix(s) ? s.No.Length > 0 ? ", naprawa czeka: " + s.No : ", naprawia statek" : !DockAsks(s) ? "" : s.No.Length > 0 ? ", czeka: " + s.No : ", ma zgode");
            }
            if (DronePort && !drone) t += (t.Length > 0 ? "\n" : "") + "Port drona: nie slysze drona na " + DronePortCh + ": sprawdz, czy ma te sama linie DockChannel w Custom Data, nowy skrypt, dziala, ma antene i tego samego wlasciciela";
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

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45),
            CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125),
            CBarBg = new Color(35, 40, 45), CSun = new Color(255, 180, 30);

        MySpriteDrawFrame Open(IMyTextSurface s, out RectangleF view)
        {
            view = new RectangleF((s.TextureSize - s.SurfaceSize) / 2f, s.SurfaceSize);
            var f = s.DrawFrame();
            // SE bug: in multiplayer the client loses sprites that do not change. An empty sprite
            // every other 5 s (slow screens: every other drawing) shifts the list and makes the game send the whole screen again.
            if (_phase % 2 == 1) f.Add(new MySprite());
            return f;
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

        //Copy to here
    }
}
