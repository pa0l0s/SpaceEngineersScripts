using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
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
        // Needs Net.cs, NetHelp.cs, Lane.cs. Host: _time, _tmp (the terminal blocks of the ship), _pit, _cons, _mech, Refresh, Ours, IgnoreTag, Locked, and
        // FixOn, FixMail (unicast messages to NetHear), FixInbox (reports of the drone to FixHear), FixPost (sends the frame),
        // FixIsDrone (is this docked grid the drone that repairs?), FixBusy (why it must not come now, "" = it may),
        // FixNozzle (may it weld a thruster from the side of the flame?), FixWait (text while no drone comes),
        // FixAltWait (the same for a block that not every drone may do), FixDocked (puts the docked ships to look after into _fxShips).
        // A ship that has nothing of it: ServiceGuest.cs.
        // The game shows a script only blocks with a terminal: damaged armour that still stands it cannot see.
        // Blocks that are gone come back with a projector on this ship: its blueprint loaded there, and the list of it
        // (tools/bplist.py) in the Custom Data of this programmable block. The script moves the projection into place itself.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool RepairAsk = true;     // asks the drone to repair this ship; Ignore in the name keeps a block out
        static readonly bool Rebuild = true;       // puts back destroyed blocks, when there is a projector and the list
        const double RepairBelow = 0.99;           // share of the integrity below which a block needs repair
        const double RepairScanSec = 30;           // s between two checks of the ship while nothing is repaired; more often costs the server time
        const double RepairPartsSec = 300;         // s until a block for which there were no parts is tried again
        const int RepairPerRun = 15;               // blocks checked in one run
        // ----------------------

        // A block to weld. B: a damaged one; or I: number in the list of the ship, for one that is gone or just put back.
        class Hurt
        {
            public IMyTerminalBlock B; public int I = -1, Rank; public double Left;
            public IMyCubeGrid G;              // the docked ship it belongs to, null = this ship
            public Vector3I Min, Max, Pos, Front, Up;
            public string Type, Sub, Name;
            public long Id { get { return B != null ? B.EntityId : I; } }
        }

        // A block of the list. Its cells are those of the ship once _fxZero is added.
        class Made { public string Type, Sub, Recipe; public Vector3I Pos, Min, Max, Front, Up; public int[] Near; public int S; public long Owner, Id; }     // S: see FixLook; Id: of the block that stood there finished at the last look

        static readonly Vector3I[] FixDirs = { new Vector3I(1, 0, 0), new Vector3I(-1, 0, 0), new Vector3I(0, 1, 0), new Vector3I(0, -1, 0), new Vector3I(0, 0, 1), new Vector3I(0, 0, -1) };

        bool _fxOn;
        List<Hurt> _fxNew = new List<Hurt>(), _fxList = new List<Hurt>();      // damaged blocks: being collected; of the last check, most important first
        readonly Dictionary<long, int> _fxBan = new Dictionary<long, int>();   // block -> bits of the sides where the drone failed
        readonly Dictionary<long, double> _fxLater = new Dictionary<long, double>();   // block without parts -> when to try it again
        readonly Dictionary<string, int> _fxNeed = new Dictionary<string, int>();
        readonly HashSet<IMyCubeGrid> _fxOther = new HashSet<IMyCubeGrid>();   // everything beside the main grid that the drone could hit
        readonly HashSet<IMyCubeGrid> _fxShips = new HashSet<IMyCubeGrid>();   // docked ships that are looked after: the grid with the connector, large ones only
        readonly List<IMyTerminalBlock> _fxTheirs = new List<IMyTerminalBlock>();      // their blocks, as far as this programmable block has access
        int _fxAt = -1, _fxTry = -1, _fxSide;  // next block to check, -1 = none; next one to find a way to, and from which side
        double _fxScanT = -1e9, _fxBanT, _fxWayT, _fxDoneT = -1;
        Hurt _fxJob;                           // given to the drone
        readonly List<Made> _fxMade = new List<Made>();
        readonly HashSet<int> _fxOpen = new HashSet<int>();    // armour begun and not reported as finished: the game does not tell
        Vector3I _fxZero;                      // cell of the ship where the list begins
        bool _fxRead, _fxFits, _fxSeen, _fxGrown;              // list read; it matches the ship; checked once; a new block works that Refresh has not seen
        int _fxAtMade = -1, _fxGone, _fxGoneNew;               // next one to check; how many are gone
        IMyProjector _fxProj;
        bool _fxHold = false;                  // set by the host: the projectors are the player's, nothing is written to them
        // The game does not show a script what the projector projects, only how many blocks it misses: that has to be as many as the
        // script finds missing. Another blueprint with the same number of blocks does not agree.
        const string Checks = "sprawdzam projekcje";
        string _fxOdd = Checks;                // "" = they agree
        int _fxLeft;                           // missing for the projector when the check began
        double _fxSameT;                       // when they agreed last
        int _fxWrong;                          // another block stands there: missing for the projector too
        string _fxErr = "", _fxNoBuild = "";   // the list is bad; why nothing is put back
        Vector3I _fxCell, _fxAside, _fxStep;   // the cell to weld; to which side of it the drone keeps away from a wall, and the same of the last way found
        int _fxDir;                            // of FixDirs, from the block to the drone
        long _fxWho { get { return _nhComes ? _nhWho : 0; } }  // programmable block of the drone that repairs, 0 = none
        long _fxWas;
        double _fxJobT = -1e9, _fxWorkT = -1e9, _fxSentT = -1e9;
        int _fxSerial;
        // A damaged block goes to a drone of its owner, when there is one on duty; otherwise to the first that is free.
        Hurt _fxAlt; int _fxAltDir;       // has a way (from this side, as in FixPick), but its drone cannot come now
        int _fxHit;                            // why there is no way: 1 = the drone failed there, 2 = only a docked ship or a moving part stands in it
        string _fxHand = "", _fxHandNew = "";  // no way for the drone
        int _fxHands, _fxHandsNew;
        List<IMyTerminalBlock> _fxHandB = new List<IMyTerminalBlock>(), _fxHandBNew = new List<IMyTerminalBlock>();   // all of them that still stand, for the host to show

        void ServiceTick()
        {
            if (!FixOn) return;
            FixListen();
            // The cockpit is gone (Refresh may find that out at any time): nothing to measure the ship by. It begins anew with the next one.
            if (_pit == null || _pit.Closed) { _fxJob = _fxAlt = null; _fxAt = _fxAtMade = _fxTry = -1; _fxSeekT = -1e9; return; }
            FixDocked();
            FixJob();
            if (_fxAt >= 0) FixScan();
            else if (_fxAtMade >= 0) FixMade();
            else if (_fxTry >= 0) FixPick();
            else if (_time - _fxScanT > RepairScanSec) { _fxAt = 0; _fxNew.Clear(); _fxScanT = _time; _fxTheirs.Clear(); if (_fxShips.Count > 0) GridTerminalSystem.GetBlocksOfType(_fxTheirs, b => _fxShips.Contains(b.CubeGrid)); }
            FixSend();
        }

        // From the drone: the ship it means, block, what, number of the report. What as in WelderDroneBase.Listen:
        // 1 = at work there, 2 = finished, 3 = cannot do it from this side, 4 = the ship has no parts for it, 9 = forget the marks.
        // Which drone comes is agreed on the common channel (NetHelp.cs).
        void FixListen()
        {
            if (!_fxOn) { _fxOn = true; _netOn += HelpHear; _nhFits = d => _fxJob != null && FixMay(_fxJob, d); }
            FixMail();
            NetTick(Runtime.TimeSinceLastRun.TotalSeconds);
            // What is left is for another drone: this one may go.
            if (_fxJob != null) _fxJobT = _time; else if (!FixSeeks && _time - _fxJobT > 20 && _netT > HelpWake) HelpEnd("nie ma bloku dla tego drona");
            HelpTick(_fxAlt != null || _time - _fxJobT < 20 || FixSeeks, Me.CubeGrid.WorldVolume.Center, Me.CubeGrid.WorldVolume.Radius, _fxList.Count, (_fxJob ?? _fxAlt) != null ? FixOwner(_fxJob ?? _fxAlt, true) : 0);
            if (_fxWas != _fxWho) { _fxWas = _fxWho; _fxWayT = -1e9; }
            FixInbox();
        }

        // What a drone says. block, nr: see FixListen.
        void FixHear(long from, int block, int what, int nr)
        {
            if (what == 9) { _fxBan.Clear(); _fxLater.Clear(); return; }
            if (what == 1) HelpKeep(from);             // at work already: after a recompile of the ship it stays
            if (from != _fxWho) return;
            if (what == 1) _fxWorkT = _time;
            if (nr == _fxSerial) return;               // said again
            _fxSerial = nr;
            if (_fxJob == null || block != FixId(_fxJob)) return;
            if (_fxJob.I >= 0) { if (what == 1) _fxOpen.Add(_fxJob.I); else if (what == 2) _fxOpen.Remove(_fxJob.I); }
            if (what == 3) FixBan();
            else if (what == 4) { _fxLater[_fxJob.Id] = _time + RepairPartsSec; FixDrop(); }
            else if (what == 2) FixDrop();
        }

        // Whose drone has to repair it, 0 = any. told: for the drones; until one of them has answered the ship names the owner, who may have one on duty. The game makes a new block the property of the drone that welds it.
        long FixOwner(Hurt h, bool told = false)
        {
            long o = h.B != null ? h.B.OwnerId : h.Type.EndsWith("_CubeBlock") ? 0 : _fxMade[h.I].Owner != 0 ? _fxMade[h.I].Owner : Me.OwnerId;
            foreach (var c in _nhOffer.Values) if (_netT - c.T < 60) { if (c.Owner == o) return o; told = false; }
            return told ? o : 0;
        }

        // drone 0: is there one that could come now?
        bool FixMay(Hurt h, long drone)
        {
            long o = FixOwner(h);
            if (o == 0 && h.G == null) return true;
            // On a docked ship only one that says it can: an older script would mix up the two grids on its way out.
            foreach (var c in _nhOffer) if ((o == 0 || c.Value.Owner == o) && (h.G == null || c.Value.Docked) && (drone == 0 ? c.Value.Ready && _netT - c.Value.T < 60 && _netT >= c.Value.Skip : c.Key == drone)) return true;
            return false;
        }

        IMyCubeGrid FixGrid(Hurt h) { return h.G ?? _pit.CubeGrid; }

        static int FixId(Hurt h) { return (int)(h.Id & 0x7fffffff); }

        void FixBan()
        {
            int was;
            _fxBan.TryGetValue(_fxJob.Id, out was);
            _fxBan[_fxJob.Id] = was | 1 << _fxDir;
            FixDrop();
        }

        // The next job comes from a fresh check.
        void FixDrop() { if (_fxJob != null) _fxSeekT = _time; _fxJob = null; _fxDoneT = -1; _fxTry = _fxAt = _fxAtMade = -1; _fxScanT = -1e9; }

        // The next block is being looked for: the drone that has the job stays. On a big ship, or above the limit of the load, that takes longer than its 20 s.
        bool FixSeeks { get { return _nhWho != 0 && !_nhQuiet && _time - _fxSeekT < FixSeekSec; } }
        const double FixSeekSec = 120;         // the same as SeekSec in WelderDrone
        double _fxSeekT = -1e9;

        // null = gone, or armour.
        IMySlimBlock FixSlim(Hurt h)
        {
            if (h.B == null) return _pit == null || _pit.Closed ? null : _pit.CubeGrid.GetCubeBlock(h.Pos);
            if (h.B.Closed || h.B.CubeGrid == null || (h.G != null ? h.B.CubeGrid != h.G || !_fxShips.Contains(h.G) : !Ours(h.B))) return null;
            return h.B.CubeGrid.GetCubeBlock(h.B.Position);
        }

        // Of the drone, as in WelderDroneBase: 0 = gone, 1 = armour, 2 = unfinished, 3 = finished; 4 = something else is there.
        int FixState(Hurt h)
        {
            if (h.I >= 0) return FixLook(_fxMade[h.I]);
            var s = FixSlim(h);
            return s == null ? 4 : s.IsFullIntegrity ? 3 : 2;
        }

        // Watches the block that is being repaired.
        void FixJob()
        {
            if (_fxJob == null) return;
            int s = FixState(_fxJob);
            // Reported as welded up, or nothing to hang on any more.
            if (s == 4 || s == 1 && !_fxOpen.Contains(_fxJob.I) && _time - _fxWorkT > 10 || s == 0 && (_fxNoBuild.Length > 0 || !FixHangs(_fxMade[_fxJob.I]))) { FixDrop(); return; }
            if (s == 3)
            {
                // The drone sees it in the frames and says so; it may also be gone.
                if (_fxDoneT < 0) _fxDoneT = _time;
                if (_time - _fxDoneT > 5) FixDrop();
                return;
            }
            _fxDoneT = -1;
            // A ship may have docked beside it in the meantime. The drone that is in there has its own way back.
            if (_time - _fxWorkT < 10 || _time - _fxWayT < 5) return;
            // Given before the ship knew whose drones there are.
            if (!FixMay(_fxJob, _fxWho)) { FixDrop(); return; }
            _fxWayT = _time;
            Vector3I c;
            if (!FixWay(_fxJob, _fxDir, true, out c)) FixDrop(); else { _fxCell = c; _fxAside = _fxStep; }
        }

        void FixScan()
        {
            int own = _tmp.Count, all = own + _fxTheirs.Count;
            for (int n = 0; n < RepairPerRun && _fxAt < all; n++, _fxAt++)
            {
                bool guest = _fxAt >= own;
                var b = guest ? _fxTheirs[_fxAt - own] : _tmp[_fxAt];
                if (b.Closed || b.CubeGrid == null || (guest ? !_fxShips.Contains(b.CubeGrid) : !Ours(b)) || b.CustomName.Contains(IgnoreTag)) continue;
                var s = b.CubeGrid.GetCubeBlock(b.Position);
                if (s == null || s.MaxIntegrity <= 0) continue;
                double left = (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity;
                if (left >= RepairBelow) continue;
                var o = b.Orientation; string type = b.BlockDefinition.TypeIdString;
                // This ship first, then the docked ones.
                _fxNew.Add(new Hurt { B = b, G = guest ? b.CubeGrid : null, Left = left, Rank = FixRank(type) * 2 + (guest ? 20 : 0), Min = b.Min, Max = b.Max, Pos = b.Position, Front = Base6Directions.GetIntVector(o.Forward), Up = Base6Directions.GetIntVector(o.Up), Type = type, Sub = b.BlockDefinition.SubtypeId ?? "", Name = guest ? b.CustomName + " (" + b.CubeGrid.CustomName + ")" : b.CustomName });
            }
            if (_fxAt < all) return;
            _fxAt = -1;
            FixPlan();
            if (_fxFits) { _fxAtMade = _fxGoneNew = _fxWrong = 0; } else FixSorted();
        }

        static int FixRank(string type)
        {
            return type.EndsWith("_BatteryBlock") || type.EndsWith("Panel") && type.Contains("Solar") || type.EndsWith("_Reactor") || type.EndsWith("Engine") || type.EndsWith("Turbine") ? 0
                : type.EndsWith("_Thrust") || type.EndsWith("_Gyro") ? 1 : type.EndsWith("_ShipConnector") ? 2 : type.EndsWith("_RadioAntenna") ? 3 : type.EndsWith("_CubeBlock") ? 5 : 4;
        }

        void FixSorted()
        {
            var was = _fxList; _fxList = _fxNew; _fxNew = was;
            _fxList.Sort((x, y) => x.Rank != y.Rank ? x.Rank.CompareTo(y.Rank) : x.Left.CompareTo(y.Left));
            // What failed may work later: something in the way is gone.
            if (_fxList.Count == 0 || _time - _fxBanT > 1800) { _fxBan.Clear(); _fxBanT = _time; }
            _fxAlt = null; _fxTry = 0; _fxSide = 0; _fxHandNew = ""; _fxHandsNew = 0; _fxHandBNew.Clear();
            // The rest of the script gets to know the new blocks.
            if (_fxGrown) { _fxGrown = false; Refresh(); }
        }

        // ---------- blocks that are gone ----------

        // The list, the projector and the place of the projection. Says in _fxNoBuild why nothing can be put back.
        void FixPlan()
        {
            _fxFits = false; _fxGone = Rebuild && _fxSeen ? _fxGone : 0;
            if (!Rebuild || _pit == null || _pit.Closed) return;
            if (!_fxRead) { _fxRead = true; try { FixRead(); } catch (Exception) { _fxErr = "lista w Custom Data uszkodzona, wklej ja jeszcze raz"; } }
            if (_fxErr.Length > 0) _fxMade.Clear();
            if (_fxMade.Count == 0) return;
            var g = _pit.CubeGrid;
            if (!_fxSeen && !FixZero(g)) { _fxErr = "lista w Custom Data jest innego statku"; return; }
            var was = _fxProj;
            _fxFits = true; _fxProj = null;
            IMyProjector any = null;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var p = _tmp[i] as IMyProjector;
                if (p == null || !Ours(p) || p.CubeGrid != g || p.CustomName.Contains(IgnoreTag)) continue;
                any = p;
                if (!p.Enabled && !_fxHold) p.Enabled = true;
                if (p.IsWorking && p.IsProjecting && p.TotalBlocks == _fxMade.Count) { _fxProj = p; break; }
            }
            if (_fxProj != was) _fxOdd = Checks;
            _fxNoBuild = _fxProj != null ? _fxOdd : any == null ? "brak projektora na statku" : !any.IsWorking ? "projektor nie dziala" : !any.IsProjecting ? "wczytaj blueprint statku do projektora"
                : "projektor ma " + any.TotalBlocks + " blokow, lista " + _fxMade.Count + ": to nie ten sam blueprint";
            if (_fxProj != null) FixAlign();
            if (_fxProj != null) _fxLeft = _fxProj.RemainingBlocks;
        }

        void FixRead()
        {
            var lines = (Me.CustomData ?? "").Split('\n');
            string[] parts = null; var kinds = new List<string[]>(); int count = -1, end = -2;
            for (int i = 0; i < lines.Length; i++)
            {
                var f = lines[i].Trim().Split('|');
                if (f[0] == "WDL1") { count = int.Parse(f[3]); if (f[2] != "Large") count = -3; }
                else if (count == -1) continue;            // other text before it
                else if (f[0] == "C") parts = f[1].Split(',');
                else if (f[0] == "T")
                {
                    var q = f[2].Split(','); string t = "";
                    for (int j = 0; j < q.Length; j++) { var c = q[j].Split('*'); t += (j > 0 ? "," : "") + parts[int.Parse(c[0])] + "*" + c[1]; }
                    int cut = f[1].IndexOf('/');
                    kinds.Add(new[] { "MyObjectBuilder_" + f[1].Substring(0, cut), f[1].Substring(cut + 1), t });
                }
                else if (f[0] == "B")
                {
                    var q = f[1].Split(';'); var k = kinds[int.Parse(q[0])]; var w = q[4].Split(' ');
                    var n = q[5].Length > 0 ? q[5].Split(',') : new string[0]; var near = new int[n.Length];
                    for (int j = 0; j < n.Length; j++) near[j] = int.Parse(n[j]);
                    _fxMade.Add(new Made { Type = k[0], Sub = k[1], Recipe = k[2], Pos = FixVec(q[1]), Min = FixVec(q[2]), Max = FixVec(q[3]), Front = FixWord(w[0]), Up = FixWord(w[1]), Near = near, S = 3 });
                }
                else if (f[0] == "E") end = int.Parse(f[1]);
            }
            if (count == -1) return;                       // no list, nothing to put back
            for (int i = 0; i < _fxMade.Count; i++) for (int j = 0; j < _fxMade[i].Near.Length; j++) if (_fxMade[i].Near[j] >= _fxMade.Count) count = -3;
            if (count != end || count != _fxMade.Count) _fxErr = "lista w Custom Data ucieta albo zla, wklej ja jeszcze raz";
        }

        static Vector3I FixVec(string s) { var a = s.Split(','); return new Vector3I(int.Parse(a[0]), int.Parse(a[1]), int.Parse(a[2])); }
        static Vector3I FixWord(string s) { return Base6Directions.GetIntVector((Base6Directions.Direction)Enum.Parse(typeof(Base6Directions.Direction), s)); }

        // A blueprint keeps the axes of the ship, only the beginning is another: the one on which most blocks agree.
        bool FixZero(IMyCubeGrid g)
        {
            var votes = new Dictionary<Vector3I, int>();
            int best = 0, all = 0;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (!Ours(b) || b.CubeGrid != g) continue;
                all++;
                string type = b.BlockDefinition.TypeIdString, sub = b.BlockDefinition.SubtypeId ?? "";
                Vector3I front = Base6Directions.GetIntVector(b.Orientation.Forward);
                for (int j = 0; j < _fxMade.Count; j++)
                {
                    var m = _fxMade[j];
                    if (m.Sub != sub || m.Type != type || m.Front != front || m.Max - m.Min != b.Max - b.Min) continue;
                    int n; Vector3I z = b.Min - m.Min;
                    votes.TryGetValue(z, out n); votes[z] = ++n;
                    if (n > best) { best = n; _fxZero = z; }
                }
            }
            return best >= 3 && best * 2 > all;
        }

        // The projection goes exactly over the ship. One that does not and may not be moved is no use: _fxProj = null.
        void FixAlign()
        {
            var o = _fxProj.Orientation;
            Vector3I x = -Base6Directions.GetIntVector(o.Left), y = Base6Directions.GetIntVector(o.Up), z = -Base6Directions.GetIntVector(o.Forward), v = _fxProj.Position - _fxZero;
            Vector3I off = new Vector3I(FixDot(v, x), FixDot(v, y), FixDot(v, z)), rot = Vector3I.Zero;
            // Turned back by the way the projector stands: the axes of the ship as the projector sees them.
            bool found = false;
            for (int k = 0; k < 64 && !found; k++)
            {
                rot = new Vector3I(k % 4 - 1, k / 4 % 4 - 1, k / 16 - 1);
                var q = Quaternion.CreateFromYawPitchRoll(rot.X * MathHelper.PiOver2, rot.Y * MathHelper.PiOver2, rot.Z * MathHelper.PiOver2);
                found = true;
                for (int a = 0; a < 6 && found; a += 2)
                    found = Vector3I.Round(Vector3.Transform((Vector3)FixDirs[a], q)) == new Vector3I(FixDot(FixDirs[a], x), FixDot(FixDirs[a], y), FixDot(FixDirs[a], z));
            }
            if (!found || off == _fxProj.ProjectionOffset && rot == _fxProj.ProjectionRotation) return;
            if (_fxHold) { _fxProj = null; _fxNoBuild = _fxOdd = "projekcja nie lezy na statku, ustaw ja recznie"; return; }
            if (_fxProj.GetProperty("KeepProjection") != null) _fxProj.SetValueBool("KeepProjection", true);     // otherwise it is gone with the last block
            _fxProj.ProjectionOffset = off; _fxProj.ProjectionRotation = rot; _fxProj.UpdateOffsetAndRotation();
            _fxNoBuild = _fxOdd = Checks;
        }

        static int FixDot(Vector3I a, Vector3I b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }

        int FixLook(Made m)
        {
            var g = _pit.CubeGrid;
            if (!g.CubeExists(m.Pos + _fxZero))
            {
                Vector3I v;
                for (v.X = m.Min.X; v.X <= m.Max.X; v.X++) for (v.Y = m.Min.Y; v.Y <= m.Max.Y; v.Y++) for (v.Z = m.Min.Z; v.Z <= m.Max.Z; v.Z++) if (g.CubeExists(v + _fxZero)) return 4;
                return 0;
            }
            var s = g.GetCubeBlock(m.Pos + _fxZero);
            if (s == null) return 1;
            var b = s.FatBlock;
            if (b == null || b.Min != m.Min + _fxZero || b.Max != m.Max + _fxZero || s.BlockDefinition.TypeIdString != m.Type || (s.BlockDefinition.SubtypeName ?? "") != m.Sub) return 4;
            return s.IsFullIntegrity ? 3 : 2;
        }

        bool FixHangs(Made m)
        {
            for (int j = 0; j < m.Near.Length; j++) { int s = _fxMade[m.Near[j]].S; if (s > 0 && s < 4) return true; }
            return false;
        }

        void FixMade()
        {
            for (int n = 0; n < RepairPerRun && _fxAtMade < _fxMade.Count; n++, _fxAtMade++)
            {
                var m = _fxMade[_fxAtMade];
                int was = m.S;
                m.S = FixLook(m);
                if (m.S == 0) _fxGoneNew++; else if (m.S == 4) _fxWrong++;
                // The welder reaches the neighbours too: armour that turned up may be a bare frame.
                if (_fxSeen && was == 0 && m.S == 1) _fxOpen.Add(_fxAtMade);
                if (m.S != 1) _fxOpen.Remove(_fxAtMade);
                if (m.S != 2 && m.S != 3) continue;
                var fat = _pit.CubeGrid.GetCubeBlock(m.Pos + _fxZero).FatBlock;
                if (m.S == 3)
                {
                    // Finished as before, but maybe another block: destroyed and welded up again between two looks, or before the first one.
                    bool same = was == 3 && m.Id == fat.EntityId;
                    if (was != 3 && m.Owner == 0) m.Owner = fat.OwnerId;
                    m.Id = fat.EntityId;
                    if (same) continue;
                }
                bool known = _tmp.IndexOf(fat as IMyTerminalBlock) >= 0;
                if (m.S == 3) { if (!known) _fxGrown = true; }
                else if (!known) FixAdd(_fxAtMade, -1);
            }
            if (_fxAtMade < _fxMade.Count) return;
            _fxAtMade = -1; _fxSeen = true; _fxGone = _fxGoneNew;
            // The projector counts every now and then, not at once: only a number that stood still counts, and an error only when it stays.
            if (_fxProj != null && !_fxProj.Closed && _fxProj.RemainingBlocks == _fxLeft)
            {
                if (_fxLeft == _fxGone + _fxWrong) { _fxOdd = ""; _fxSameT = _time; }
                else if (_time - _fxSameT > 25) _fxOdd = "projektorowi brakuje " + _fxLeft + " blokow, skryptowi " + (_fxGone + _fxWrong) + ": w projektorze i na liscie musi byc ten sam blueprint";
                _fxNoBuild = _fxOdd;
            }
            foreach (int i in _fxOpen) FixAdd(i, -1);
            if (_fxNoBuild.Length == 0) for (int i = 0; i < _fxMade.Count; i++) if (_fxMade[i].S == 0 && FixHangs(_fxMade[i])) FixAdd(i, FixRank(_fxMade[i].Type) * 2 + 1);
            FixSorted();
        }

        // Rank -1: what is begun is finished first.
        void FixAdd(int i, int rank)
        {
            var m = _fxMade[i];
            _fxNew.Add(new Hurt { I = i, Rank = rank, Left = i, Min = m.Min + _fxZero, Max = m.Max + _fxZero, Pos = m.Pos + _fxZero, Front = m.Front, Up = m.Up, Type = m.Type, Sub = m.Sub, Name = m.Sub.Length > 0 ? m.Sub : m.Type.Substring(16) });
        }

        // ---------- the way ----------

        // One side of one block a run. Two rounds: the sides where the drone has room, then holes one block deep, where only the welder fits in.
        void FixPick()
        {
            if (_fxTry >= _fxList.Count)
            {
                // The drone that works now has no more blocks of its own: now one for another drone.
                if (_fxJob == null && _fxAlt != null && FixMay(_fxAlt, 0)) { if (FixGive(_fxAlt, _fxAltDir)) HelpEnd("nastepny blok jest dla innego drona"); else _fxAlt = null; }
                _fxTry = -1; _fxSeekT = -1e9; _fxHand = _fxHandNew; _fxHands = _fxHandsNew;
                var was = _fxHandB; _fxHandB = _fxHandBNew; _fxHandBNew = was;
                return;
            }
            var b = _fxList[_fxTry];
            Vector3I c;
            double until;
            if (_fxLater.TryGetValue(b.Id, out until) && _time < until) { FixHand(b, " (brak czesci)"); return; }
            if (_fxSide == 0) _fxHit = 0;
            bool mine = _fxJob != null && b.Id == _fxJob.Id;                // it has its way
            if (!mine && FixWay(b, _fxSide % 6, _fxSide > 5, out c))
            {
                if (_fxJob == null)
                {
                    if (FixMay(b, _fxWho)) FixGive(b, _fxSide);
                    else if (_fxAlt == null || !FixMay(_fxAlt, 0)) { _fxAlt = b; _fxAltDir = _fxSide; }
                }
                mine = true;
            }
            if (!mine && ++_fxSide < 12) return;
            if (!mine) { FixHand(b, _fxHit == 0 ? " (zabudowany)" : (_fxHit > 1 ? " (zaslania statek w porcie albo czesc ruchoma)" : "") + (_fxHit % 2 > 0 ? " (dron nie dal rady)" : "")); return; }
            _fxSide = 0; _fxTry++;
        }

        // side as in FixPick: 0 - 5, 6 - 11 = also through a hole. false: the way is gone, a ship may have docked there since it was found.
        bool FixGive(Hurt b, int side)
        {
            Vector3I c;
            if (!FixWay(b, side % 6, side > 5, out c)) return false;
            _fxCell = c; _fxAside = _fxStep; _fxJob = b; _fxDir = side % 6; _fxWayT = _time; _fxDoneT = -1;
            return true;
        }

        void FixHand(Hurt b, string why)
        {
            if (++_fxHandsNew < 5) _fxHandNew += (_fxHandsNew > 1 ? ", " : "") + b.Name + why;
            if (b.B != null) _fxHandBNew.Add(b.B);
            _fxSide = 0; _fxTry++;
        }

        // Is there a free way for the drone from this side? cell: the one to weld.
        bool FixWay(Hurt b, int d, bool hole, out Vector3I cell)
        {
            cell = Vector3I.Zero;
            if (_pit == null || _pit.Closed) return false;
            var g = FixGrid(b);
            if (b.B != null && (b.B.Closed || b.B.CubeGrid != g || (b.G != null ? !_fxShips.Contains(g) : !Ours(b.B))) || g.GridSizeEnum != VRage.Game.MyCubeSize.Large) return false;
            int ban;
            if (_fxBan.TryGetValue(b.Id, out ban) && (ban >> d & 1) != 0) { _fxHit |= 1; return false; }
            Vector3I dir = FixDirs[d];
            string type = b.Type;
            // The head of a drill is a separate part. Into the nozzle of a thruster only when there is no other side, and the ship switches it off for that.
            if (dir == b.Front && (type.EndsWith("_Drill") || type.EndsWith("_Thrust") && !(hole && FixNozzle))) return false;
            int deep = FixDeep(b);
            if (deep > 0)
            {
                bool cam = type.EndsWith("_CameraBlock");
                if (dir != (cam ? b.Front : b.Up)) return false;
                cell = cam ? b.Pos : (b.Min + b.Max) / 2 + dir;
                return FixFree(g, cell, d, hole) && _fxStep == Vector3I.Zero;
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
        static int FixDeep(Hurt b)
        {
            string type = b.Type, sub = b.Sub;
            if (type.EndsWith("_CameraBlock")) return 21;
            if (b.Max - b.Min != new Vector3I(2)) return 0;
            return type.EndsWith("_LargeGatlingTurret") ? sub == "" ? 31 : 23 : type.EndsWith("_LargeMissileTurret") && sub == "" ? 23 : 0;
        }

        const double AsideM = 0.8;             // m, the same as in WelderDrone

        // Nothing in the way of the drone, from the block to the end of the ship and of everything on it.
        bool FixFree(IMyCubeGrid g, Vector3I c, int d, bool hole)
        {
            Vector3I f = FixDirs[d], r = FixDirs[(d + 2) % 6], u = FixDirs[(d + 4) % 6], lo = g.Min - 1, hi = g.Max + 1, k = c;
            // The nine columns of cells over the block and round it: near = something stands in the first layer, high = above that.
            int near = 0, high = 0, n = 0;
            for (k += f; k.IsInsideInclusiveEnd(lo, hi); k += f, n++)
                for (int i = 0; i < 9; i++)
                    if (g.CubeExists(k + r * (i % 3 - 1) + u * (i / 3 - 1))) { if (n == 0) near |= 1 << i; else high |= 1 << i; }
            if ((near >> 4 & 1) != 0) return false;
            // Straight above it with room on every side; in a hole one block deep only the welder is between the walls.
            // Otherwise two by two columns are enough: there the drone keeps AsideM away from the wall.
            for (n = 0; n < (hole ? 9 : 1); n++)
            {
                int a = n % 3 == 2 ? -1 : n % 3, b = n / 3 == 2 ? -1 : n / 3, need = 0;
                for (int i = 0; i < 9; i++) if ((i % 3 - 1) * a >= 0 && (i / 3 - 1) * b >= 0) need |= 1 << i;
                _fxStep = r * a + u * b;
                if ((need & (hole && n == 0 ? high : near | high)) == 0) break;
            }
            if (n == (hole ? 9 : 1)) return false;
            // Parts on rotors and pistons and the docked ships: their whole boxes.
            FixOthers(g);
            if (_fxOther.Count == 0) return true;
            Vector3D fw = Vector3D.TransformNormal((Vector3D)f, g.WorldMatrix), uw = Vector3D.TransformNormal((Vector3D)u, g.WorldMatrix);
            MatrixD m = MatrixD.CreateWorld(g.GridIntegerToWorld(c) + fw * 1.25 + Vector3D.TransformNormal((Vector3D)_fxStep, g.WorldMatrix) * AsideM, fw, uw);
            double b0 = 1e9, b1 = -1e9;
            // Of a docked ship only its blocks count, of one with small blocks its box: they are smaller than the steps of DroneLane. A part of this ship may turn: its whole box.
            foreach (var o in _fxOther)
            {
                DroneLane(o, m, 1000, o != _pit.CubeGrid && (_drGrids.Contains(o) || o.GridSizeEnum != g.GridSizeEnum), false, ref b0, ref b1, false, 1.25, 5.5, g != _pit.CubeGrid);
                if (b1 >= 0) break;
            }
            if (b1 >= 0) _fxHit |= 2;
            return b1 < 0;
        }

        // Not the drone that repairs: it leaves its port for that. As long as nobody asked, any docked drone may be the one.
        void FixOthers(IMyCubeGrid g)
        {
            DroneParts(); DroneGuests();
            _fxOther.Clear();
            foreach (var o in _drGrids) if (o != g && !o.Closed) _fxOther.Add(o);
            if (g != _pit.CubeGrid) _fxOther.Add(_pit.CubeGrid);
            foreach (var o in _drGuests)
            {
                if (o != g && !o.Closed && !FixIsDrone(o)) _fxOther.Add(o);
            }
        }

        // Why the drone must not come now, "" = it may. Turning is not here: the ship stops turning to the sun only when
        // the drone asks. The drone gets the speed of the turn with its port and does not go in, or leaves, on its own.
        string FixNo()
        {
            if (_pit == null || _pit.Closed || !_pit.IsFunctional) return "brak sprawnego kokpitu";
            string no = FixBusy();
            return no.Length == 0 && _pit.GetShipSpeed() > 0.5 ? "statek sie rusza" : no;
        }

        // The text is that of WelderDroneBase.Send, with this programmable block, the owner of the block and the grid at the end: the cells may be those
        // of a docked ship, and the drone has to notice when they change. The block has one more field after the depth:
        // towards which neighbour of the cell the drone keeps AsideM away from a wall. An older drone does not know it and would scrape.
        void FixSend()
        {
            if (_pit == null || _pit.Closed || _time - _fxSentT < (_fxJob != null ? 0.3 : 2)) return;
            _fxSentT = _time;
            var g = _fxJob != null ? FixGrid(_fxJob) : _pit.CubeGrid;
            string no = FixNo();
            var sb = new StringBuilder("W1|");
            sb.Append(Math.Max(_fxList.Count, _fxGone)).Append('|').Append(_tmp.Count).Append("|0|").Append(no).Append('|');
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
            int st = _fxJob != null && no.Length == 0 ? FixState(_fxJob) : 4;
            if (st < 4)
            {
                sb.Append(FixId(_fxJob)).Append(';'); FixPut(sb, _fxCell).Append(';'); FixPut(sb, FixDirs[_fxDir]).Append(';').Append(st).Append(';');
                var s = st > 1 ? FixSlim(_fxJob) : null;
                sb.Append(s != null ? (int)((s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity * 1000) : 0).Append(';').Append(_fxJob.Name.Replace('|', ' ').Replace(';', ' ')).Append(';');
                FixParts(sb, s, _fxJob);
                int deep = FixDeep(_fxJob);
                if (deep > 0 || _fxAside != Vector3I.Zero) FixPut(sb.Append(';').Append(deep).Append(';'), _fxAside);
            }
            sb.Append('|');
            // Parts for the next blocks.
            for (int i = 0, n = 0; i < _fxList.Count && n < 25; i++)
            {
                if (_fxJob != null && _fxList[i].Id == _fxJob.Id) continue;
                var t = FixSlim(_fxList[i]);
                if (t != null || _fxList[i].I >= 0) { if (n++ > 0) sb.Append(';'); FixParts(sb, t, _fxList[i]); }
            }
            sb.Append('|').Append(_fxWho).Append('|').Append(Me.EntityId).Append('|').Append(_fxJob != null ? FixOwner(_fxJob, true) : 0).Append('|').Append(g.EntityId);
            FixPost(g, sb.ToString());
        }

        static StringBuilder FixPut(StringBuilder sb, Vector3I v) { return sb.Append(v.X).Append(',').Append(v.Y).Append(',').Append(v.Z); }

        void FixParts(StringBuilder sb, IMySlimBlock s, Hurt h)
        {
            if (s == null) { if (h.I >= 0) sb.Append(_fxMade[h.I].Recipe); return; }
            _fxNeed.Clear(); s.GetMissingComponents(_fxNeed);
            bool first = true;
            foreach (var k in _fxNeed) if (k.Value > 0) { sb.Append(first ? "" : ",").Append(k.Key).Append('*').Append(k.Value); first = false; }
        }

        bool FixTurns() { return _pit != null && !_pit.Closed && _pit.GetShipVelocities().AngularVelocity.Length() > 0.02; }

        // For the PB panel.
        string FixText()
        {
            if (!FixOn) return "";
            string t = _fxList.Count == 0 ? "" : "Naprawa: do zespawania " + _fxList.Count, no = FixNo();
            if (_fxJob != null) t += "\n  " + _fxJob.Name + (_time - _fxWorkT < 10 ? ", dron spawa" : no.Length > 0 ? ", czeka: " + no : FixTurns() ? ", statek sie obraca" : _fxWho != 0 ? ", dron w drodze albo laduje czesci" : ", " + FixWait);
            else if (_fxAlt != null && _fxList.Count > 0) t += "\n  " + _fxAlt.Name + ", " + FixAltWait;
            if (Rebuild && _fxErr.Length > 0) t += "\nOdbudowa: " + _fxErr;
            else if (_fxGone > 0 || _fxNoBuild.Length > 0 && _fxNoBuild == _fxOdd && _fxOdd != Checks) t += "\nZniszczone: " + _fxGone + (_fxNoBuild.Length > 0 ? ", " + _fxNoBuild : _fxJob == null && _fxSeen && _fxHands == 0 && _fxList.Count == 0 ? ", nie maja sie na czym trzymac" : "");
            if (_fxHands > 0) t += "\nDo naprawy recznie: " + _fxHand + (_fxHands > 4 ? " i " + (_fxHands - 4) + " wiecej" : "");
            return t.TrimStart('\n');
        }

        //Copy to here
    }
}
