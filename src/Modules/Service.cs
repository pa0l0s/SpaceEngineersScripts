using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Service: finds the damaged blocks of this ship and asks a welder drone (src/WelderDrone) to repair them.
        // Joined to the script of the ship by tools/pbmin.py. The drone gets the same frames as from the
        // building station (src/WelderDroneBase), on another channel.
        // The game shows a script only blocks with a terminal: damaged armour and blocks that are gone it cannot see.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool RepairAsk = true;     // asks the drone to repair this ship; Ignore in the name keeps a block out
        const double RepairBelow = 0.99;           // share of the integrity below which a block needs repair
        const double RepairScanSec = 10;           // s between two checks of the ship
        const double RepairPartsSec = 300;         // s until a block for which there were no parts is tried again
        const int RepairPerRun = 15;               // blocks checked in one run
        // ----------------------

        class Hurt { public IMyTerminalBlock B; public int Rank; public double Left; }

        static readonly Vector3I[] FixDirs = { new Vector3I(1, 0, 0), new Vector3I(-1, 0, 0), new Vector3I(0, 1, 0), new Vector3I(0, -1, 0), new Vector3I(0, 0, 1), new Vector3I(0, 0, -1) };

        IMyBroadcastListener _fxIn;
        List<Hurt> _fxNew = new List<Hurt>(), _fxList = new List<Hurt>();      // damaged blocks: being collected; of the last check, most important first
        readonly Dictionary<long, int> _fxBan = new Dictionary<long, int>();   // block -> bits of the sides where the drone failed
        readonly Dictionary<long, double> _fxLater = new Dictionary<long, double>();   // block without parts -> when to try it again
        readonly Dictionary<string, int> _fxNeed = new Dictionary<string, int>();
        readonly HashSet<IMyCubeGrid> _fxOther = new HashSet<IMyCubeGrid>();   // everything beside the main grid that the drone could hit
        int _fxAt = -1, _fxTry = -1, _fxSide;  // next block to check, -1 = none; next one to find a way to, and from which side
        double _fxScanT = -1e9, _fxBanT, _fxWayT, _fxDoneT = -1;
        IMyTerminalBlock _fxJob;               // given to the drone
        Vector3I _fxCell;
        int _fxDir;                            // of FixDirs, from the block to the drone
        long _fxWho;                           // programmable block of the drone that repairs, 0 = none
        double _fxWhoT, _fxWorkT = -1e9, _fxSentT = -1e9;
        int _fxSerial;
        string _fxHand = "", _fxHandNew = "";  // no way for the drone
        int _fxHands, _fxHandsNew;

        void ServiceTick()
        {
            if (!RepairAsk || !DronePort) return;
            FixListen();
            FixJob();
            if (_fxAt >= 0) FixScan();
            else if (_fxTry >= 0) FixPick();
            else if (_time - _fxScanT > RepairScanSec) { _fxAt = 0; _fxNew.Clear(); _fxScanT = _time; }
            FixSend();
        }

        // From the drone: the ship it means, block, what, number of the report. What as in WelderDroneBase.Listen:
        // 1 = at work there, 2 = finished, 3 = cannot do it from this side, 4 = the ship has no parts for it, 9 = forget the marks, 10 = wants to work.
        void FixListen()
        {
            if (_fxIn == null) _fxIn = IGC.RegisterBroadcastListener(DroneChannel + ".fixed");
            if (_fxWho != 0 && _time - _fxWhoT > 60) _fxWho = 0;      // silent: the others may ask
            while (_fxIn.HasPendingMessage)
            {
                var m = _fxIn.AcceptMessage();
                if (!(m.Data is MyTuple<long, int, int, int>)) continue;
                var d = (MyTuple<long, int, int, int>)m.Data;
                if (d.Item1 != Me.EntityId) continue;
                if (d.Item3 == 9) { _fxBan.Clear(); _fxLater.Clear(); continue; }
                // One drone at a time: the first that asks, until it is silent. One that is already at work comes first.
                if (m.Source != _fxWho && (_fxWho == 0 || _time - _fxWhoT > 60 || d.Item3 == 1 && _time - _fxWorkT > 10)) { _fxWho = m.Source; _fxWayT = -1e9; }
                if (m.Source != _fxWho) continue;
                _fxWhoT = _time;
                if (d.Item3 == 10) continue;
                if (d.Item3 == 1) _fxWorkT = _time;
                if (d.Item4 == _fxSerial) continue;        // said again
                _fxSerial = d.Item4;
                if (_fxJob == null || d.Item2 != FixId(_fxJob)) continue;
                if (d.Item3 == 3) FixBan();
                else if (d.Item3 == 4) { _fxLater[_fxJob.EntityId] = _time + RepairPartsSec; FixDrop(); }
                else if (d.Item3 == 2) FixDrop();
            }
        }

        static int FixId(IMyTerminalBlock b) { return (int)(b.EntityId & 0x7fffffff); }

        void FixBan()
        {
            int was;
            _fxBan.TryGetValue(_fxJob.EntityId, out was);
            _fxBan[_fxJob.EntityId] = was | 1 << _fxDir;
            FixDrop();
        }

        // The next job comes from a fresh check.
        void FixDrop() { _fxJob = null; _fxDoneT = -1; _fxTry = _fxAt = -1; _fxScanT = -1e9; }

        IMySlimBlock FixSlim(IMyTerminalBlock b)
        {
            if (!Ours(b) || b.CubeGrid == null) return null;
            return b.CubeGrid.GetCubeBlock(b.Position);
        }

        // Watches the block that is being repaired.
        void FixJob()
        {
            if (_fxJob == null) return;
            var s = FixSlim(_fxJob);
            if (s == null) { FixDrop(); return; }
            if (s.IsFullIntegrity)
            {
                // The drone sees it in the frames and says so; it may also be gone.
                if (_fxDoneT < 0) _fxDoneT = _time;
                if (_time - _fxDoneT > 5) FixDrop();
                return;
            }
            _fxDoneT = -1;
            // A ship may have docked beside it in the meantime. The drone that is in there has its own way back.
            if (_time - _fxWorkT < 10 || _time - _fxWayT < 5) return;
            _fxWayT = _time;
            Vector3I c;
            if (!FixWay(_fxJob, _fxDir, true, out c)) FixDrop(); else _fxCell = c;
        }

        void FixScan()
        {
            for (int n = 0; n < RepairPerRun && _fxAt < _tmp.Count; n++, _fxAt++)
            {
                var b = _tmp[_fxAt];
                if (!Ours(b) || b.CubeGrid == null || b.CustomName.Contains(IgnoreTag)) continue;
                var s = b.CubeGrid.GetCubeBlock(b.Position);
                if (s == null || s.MaxIntegrity <= 0) continue;
                double left = (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity;
                if (left >= RepairBelow) continue;
                _fxNew.Add(new Hurt { B = b, Left = left, Rank = b is IMyPowerProducer ? 0 : b is IMyThrust || b is IMyGyro ? 1 : b is IMyShipConnector ? 2 : b is IMyRadioAntenna ? 3 : 4 });
            }
            if (_fxAt < _tmp.Count) return;
            _fxAt = -1;
            var was = _fxList; _fxList = _fxNew; _fxNew = was;
            _fxList.Sort((x, y) => x.Rank != y.Rank ? x.Rank.CompareTo(y.Rank) : x.Left.CompareTo(y.Left));
            // What failed may work later: something in the way is gone.
            if (_fxList.Count == 0 || _time - _fxBanT > 1800) { _fxBan.Clear(); _fxBanT = _time; }
            _fxTry = 0; _fxSide = 0; _fxHandNew = ""; _fxHandsNew = 0;
        }

        // One side of one block a run. Two rounds: the sides where the drone has room, then holes one block deep, where only the welder fits in.
        void FixPick()
        {
            if (_fxTry >= _fxList.Count) { _fxTry = -1; _fxHand = _fxHandNew; _fxHands = _fxHandsNew; return; }
            var b = _fxList[_fxTry].B;
            Vector3I c;
            double until;
            if (b != _fxJob && _fxLater.TryGetValue(b.EntityId, out until) && _time < until) { FixHand(b, " (brak czesci)"); return; }
            bool mine = b == _fxJob;                // it has its way
            if (!mine && FixWay(b, _fxSide % 6, _fxSide > 5, out c))
            {
                if (_fxJob == null) { _fxJob = b; _fxDir = _fxSide % 6; _fxCell = c; _fxWayT = _time; _fxDoneT = -1; }
                mine = true;
            }
            if (!mine && ++_fxSide < 12) return;
            if (!mine) { FixHand(b, ""); return; }
            _fxSide = 0; _fxTry++;
        }

        void FixHand(IMyTerminalBlock b, string why)
        {
            if (++_fxHandsNew < 5) _fxHandNew += (_fxHandsNew > 1 ? ", " : "") + b.CustomName + why;
            _fxSide = 0; _fxTry++;
        }

        // Is there a free way for the drone from this side? cell: the one to weld.
        bool FixWay(IMyTerminalBlock b, int d, bool hole, out Vector3I cell)
        {
            cell = Vector3I.Zero;
            var g = b.Closed ? null : b.CubeGrid;
            if (g == null || !Ours(b) || _pit == null || _pit.Closed || g != _pit.CubeGrid || g.GridSizeEnum != VRage.Game.MyCubeSize.Large) return false;
            int ban;
            if (_fxBan.TryGetValue(b.EntityId, out ban) && (ban >> d & 1) != 0) return false;
            Vector3I dir = FixDirs[d], front = Base6Directions.GetIntVector(b.Orientation.Forward);
            string type = b.BlockDefinition.TypeIdString;
            // Not into the flame of a thruster; the head of a drill is a separate part.
            if (dir == front && (b is IMyThrust || type.EndsWith("_Drill"))) return false;
            int deep = FixDeep(b);
            if (deep > 0)
            {
                bool cam = type.EndsWith("_CameraBlock");
                if (dir != (cam ? front : Base6Directions.GetIntVector(b.Orientation.Up))) return false;
                cell = cam ? b.Position : (b.Min + b.Max) / 2 + dir;
                return FixFree(g, cell, d, hole);
            }
            // The middle of the side first, the corners last.
            cell = (b.Min + b.Max) / 2; cell[d / 2] = (d % 2 == 0 ? b.Max : b.Min)[d / 2];
            if (FixFree(g, cell, d, hole)) return true;
            Vector3I v;
            for (v.X = b.Min.X; v.X <= b.Max.X; v.X++) for (v.Y = b.Min.Y; v.Y <= b.Max.Y; v.Y++) for (v.Z = b.Min.Z; v.Z <= b.Max.Z; v.Z++)
                if (v[d / 2] == cell[d / 2] && FixFree(g, v, d, hole)) { cell = v; return true; }
            return false;
        }

        // How much deeper the drone has to go, in 10 cm: the same as in WelderDroneBase.Deep.
        static int FixDeep(IMyTerminalBlock b)
        {
            string type = b.BlockDefinition.TypeIdString, sub = b.BlockDefinition.SubtypeId ?? "";
            if (type.EndsWith("_CameraBlock")) return 21;
            if (b.Max - b.Min != new Vector3I(2)) return 0;
            return type.EndsWith("_LargeGatlingTurret") ? sub == "" ? 31 : 23 : type.EndsWith("_LargeMissileTurret") && sub == "" ? 23 : 0;
        }

        // Nothing in the way of the drone, from the block to the end of the ship and of everything on it.
        bool FixFree(IMyCubeGrid g, Vector3I c, int d, bool hole)
        {
            Vector3I f = FixDirs[d], r = FixDirs[(d + 2) % 6], u = FixDirs[(d + 4) % 6], lo = g.Min - 1, hi = g.Max + 1, k = c;
            if (hole) { k += f; if (g.CubeExists(k)) return false; }
            for (k += f; k.IsInsideInclusiveEnd(lo, hi); k += f)
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++) if (g.CubeExists(k + r * i + u * j)) return false;
            // Parts on rotors and pistons and the docked ships: their whole boxes.
            FixOthers(g);
            if (_fxOther.Count == 0) return true;
            Vector3D fw = Vector3D.TransformNormal((Vector3D)f, g.WorldMatrix), uw = Vector3D.TransformNormal((Vector3D)u, g.WorldMatrix);
            MatrixD m = MatrixD.CreateWorld(g.GridIntegerToWorld(c) + fw * 1.25, fw, uw);
            double b0 = 1e9, b1 = -1e9;
            foreach (var o in _fxOther) DroneLane(o, m, 1000, true, false, ref b0, ref b1);
            return b1 < 0;
        }

        // Not the drone that repairs: it leaves its port for that. As long as nobody asked, any docked drone may be the one.
        void FixOthers(IMyCubeGrid g)
        {
            DroneParts(); DroneGuests();
            _fxOther.Clear();
            foreach (var o in _drGrids) if (o != g && !o.Closed) _fxOther.Add(o);
            foreach (var o in _drGuests)
            {
                bool drone = o.Closed;
                for (int i = 0; i < _docks.Count && !drone; i++)
                    drone = _docks[i].Drone && (_fxWho == 0 || _docks[i].Src == _fxWho) && IsPart(o, DockGrid(_docks[i].Con));
                if (!drone) _fxOther.Add(o);
            }
        }

        // Why the drone must not come now, "" = it may. Turning is not here: the ship stops turning to the sun only when
        // the drone asks. The drone gets the speed of the turn with its port and does not go in, or leaves, on its own.
        string FixNo()
        {
            if (_pit == null || _pit.Closed || !_pit.IsFunctional) return "brak sprawnego kokpitu";
            return PilotInput() ? "sterujesz statkiem" : Fleeing() ? "leci blok AI" : _pit.GetShipSpeed() > 0.5 ? "statek sie rusza" : "";
        }

        // The text is that of WelderDroneBase.Send, with this programmable block at the end.
        void FixSend()
        {
            if (_pit == null || _pit.Closed || _time - _fxSentT < (_fxJob != null ? 0.3 : 2)) return;
            _fxSentT = _time;
            var g = _pit.CubeGrid;
            string no = FixNo();
            var sb = new StringBuilder("W1|");
            sb.Append(_fxList.Count).Append('|').Append(_tmp.Count).Append("|0|").Append(no).Append('|');
            Vector3I lo = g.Min, hi = g.Max;
            if (_fxJob != null)
            {
                // Above all of this the drone flies sideways.
                FixOthers(g);
                MatrixD inv = MatrixD.Invert(g.WorldMatrix);
                foreach (var o in _fxOther)
                {
                    var box = o.WorldAABB.TransformFast(inv);
                    lo = Vector3I.Min(lo, Vector3I.Floor(box.Min / g.GridSize + 0.5)); hi = Vector3I.Max(hi, Vector3I.Ceiling(box.Max / g.GridSize - 0.5));
                }
            }
            FixPut(sb, lo).Append(','); FixPut(sb, hi).Append('|');
            FixPut(sb, lo).Append(','); FixPut(sb, hi).Append('|');
            var s = _fxJob != null && no.Length == 0 ? FixSlim(_fxJob) : null;
            if (s != null)
            {
                sb.Append(FixId(_fxJob)).Append(';'); FixPut(sb, _fxCell).Append(';'); FixPut(sb, FixDirs[_fxDir]).Append(';').Append(s.IsFullIntegrity ? 3 : 2).Append(';');
                sb.Append((int)((s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity * 1000)).Append(';').Append(_fxJob.CustomName.Replace('|', ' ').Replace(';', ' ')).Append(';');
                FixParts(sb, s);
                int deep = FixDeep(_fxJob);
                if (deep > 0) sb.Append(';').Append(deep);
            }
            sb.Append('|');
            // Parts for the next blocks.
            for (int i = 0, n = 0; i < _fxList.Count && n < 10; i++)
            {
                if (_fxList[i].B == _fxJob) continue;
                var t = FixSlim(_fxList[i].B);
                if (t != null) { if (n++ > 0) sb.Append(';'); FixParts(sb, t); }
            }
            sb.Append('|').Append(_fxWho).Append('|').Append(Me.EntityId);
            IGC.SendBroadcastMessage(DroneChannel + ".fix", new MyTuple<MatrixD, string>(g.WorldMatrix, sb.ToString()));
        }

        static StringBuilder FixPut(StringBuilder sb, Vector3I v) { return sb.Append(v.X).Append(',').Append(v.Y).Append(',').Append(v.Z); }

        void FixParts(StringBuilder sb, IMySlimBlock s)
        {
            _fxNeed.Clear(); s.GetMissingComponents(_fxNeed);
            bool first = true;
            foreach (var k in _fxNeed) if (k.Value > 0) { sb.Append(first ? "" : ",").Append(k.Key).Append('*').Append(k.Value); first = false; }
        }

        bool FixTurns() { return _pit != null && !_pit.Closed && _pit.GetShipVelocities().AngularVelocity.Length() > 0.02; }

        // For the PB panel.
        string FixText()
        {
            if (!RepairAsk || !DronePort) return "";
            string t = _fxList.Count == 0 ? "" : "Naprawa: uszkodzone " + _fxList.Count, no = FixNo();
            if (_fxJob != null) t += "\n  " + (_fxJob.Closed ? "?" : _fxJob.CustomName) + (_time - _fxWorkT < 10 ? ", dron spawa" : no.Length > 0 ? ", czeka: " + no : FixTurns() ? ", statek sie obraca" : _fxWho != 0 && _time - _fxWhoT < 60 ? ", dron w drodze albo laduje czesci" : ", czeka na drona (komenda start w dronie)");
            if (_fxHands > 0) t += "\nDo naprawy recznie: " + _fxHand + (_fxHands > 4 ? " i " + (_fxHands - 4) + " wiecej" : "");
            return t.TrimStart('\n');
        }

        //Copy to here
    }
}
