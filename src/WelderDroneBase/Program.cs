using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using VRage;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    // Station with the projector for the welder drone. Finds out which blocks of the projection
    // are missing, checks that against the projector and sends the drone the next block to weld.
    // The list of blocks comes from tools/bplist.py, in the Custom Data of this block.
    public class Program : MyGridProgram
    {
        /// Copy code from here
        // ------- CONFIG -------
        const string Channel = "PaoloWelder";  // the same text as in the script of the drone
        const float AntennaRange = 2000;       // m, set on every start and recompile
        const float BeaconRange = 1000;        // m, if the station has one; 0 = beacon off
        const int BlocksPerRun = 15;           // blocks checked in one run
        const int Clear = 1;                   // free cells on every side of the way of the drone, which is one cell wide
        // ----------------------

        class Kind { public string Type, Sub; public int[] Part, Count; public int Critical; }
        class Block
        {
            public Kind K;
            public Vector3I P, Lo, Hi;         // as in the list
            public Vector3I Pos, Min, Max;     // in the grid of the station
            public int[] Near;                 // blocks it can hang on
            public St S;
            public Vector3I Look, Front;       // where its front points: in the list, in the grid
            public Vector3I Head, Up;          // the same for its top
            public bool Start;                 // it stands at the station itself
            public int Turn = -1;              // its number in the plan of building, -1 = no plan
            public Vector3I PlanCell, PlanDir; // as in the list: where to weld it and from which side
            public Vector3I Cell, Dir;         // the same in the grid of the station
        }
        enum St { Missing, There, Unfinished, Done, Wrong }     // There = armour and conveyors: the game does not say whether they are welded up

        readonly List<Block> _blocks = new List<Block>();
        readonly List<Kind> _kinds = new List<Kind>();
        string[] _parts = new string[0];
        string _name = "", _listErr = "";
        bool _large;
        int _planned;                          // blocks in the plan of building

        readonly Dictionary<Vector3I, int> _cells = new Dictionary<Vector3I, int>();   // cell of the grid -> block of the list
        readonly List<IMyProjector> _projs = new List<IMyProjector>();
        IMyProjector _proj;
        IMyCubeGrid _grid;
        Vector3I _shipLo, _shipHi;             // the whole ship
        Vector3I _off, _rot, _at;              // the projector as it was when the cells were counted
        string _err = "";
        int _axis, _startLayer;                // built in layers along the longest side of the ship, away from the station

        int _scan = -1, _left0;                // next block to check, -1 = start again
        int _missing, _there, _unfinished, _wrong, _bad;
        bool _full;                            // the whole ship has been checked once
        bool _match, _none;                    // the list agrees with the projector; nothing of the ship stands yet
        readonly List<int> _todo = new List<int>();   // blocks that can be placed or finished now, best first
        readonly List<int> _soon = new List<int>();   // all missing blocks in the order of building: what the drone should take along
        int _try;                              // next one to look for a way to
        int _next = -1, _noWay, _nextNoWay, _canPlace;
        Vector3I _nextCell, _nextDir;
        string _noWayText = "", _noWayNew = "";

        static readonly Vector3I[] Dirs = { new Vector3I(1, 0, 0), new Vector3I(-1, 0, 0), new Vector3I(0, 1, 0), new Vector3I(0, -1, 0), new Vector3I(0, 0, 1), new Vector3I(0, 0, -1) };
        static readonly string[] DirNames = { "Right", "Left", "Up", "Down", "Backward", "Forward" };     // of Dirs, in the list

        // The drone and what it works on
        readonly IMyBroadcastListener _in;
        double _t, _heardT = -99, _sentT = -99, _weldT = -99;
        int _job = -1, _busy = -1;             // block given to the drone; the one it is at now
        int _serial;                           // last report of the drone that was counted
        long _who;                             // programmable block of the drone that builds, 0 = none: one at a time, the others wait in their ports
        double _whoT, _workT = -99;            // when it was heard; when it said that it is at work
        const double WhoKeeps = 60;            // s of silence after which another drone may take over
        Vector3I _jobCell, _jobDir;
        string _sent = "";
        readonly HashSet<int> _open = new HashSet<int>();     // armour begun by the drone and not reported as finished: the game does not tell
        readonly HashSet<int> _ban = new HashSet<int>();      // block * 6 + side: the drone failed there
        readonly Dictionary<string, int> _need = new Dictionary<string, int>();

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            _in = IGC.RegisterBroadcastListener(Channel + ".weld");
            _listErr = ReadList();
            // Marks of the drone, only for the same ship.
            var a = (Storage ?? "").Split('|');
            if ((a.Length == 4 || a.Length == 5) && a[0] == _name + _blocks.Count) { Marks(a[1], _open, 1); Marks(a[2], _ban, 6); int.TryParse(a[3], out _serial); if (a.Length > 4) long.TryParse(a[4], out _who); }
            GridTerminalSystem.GetBlocksOfType(_projs, b => b.CubeGrid == Me.CubeGrid);
        }

        void Marks(string s, HashSet<int> to, int per)
        {
            var f = s.Split(','); int k;
            for (int i = 0; i < f.Length; i++) if (int.TryParse(f[i], out k) && k >= 0 && k < _blocks.Count * per) to.Add(k);
        }

        public void Save() { Storage = _name + _blocks.Count + "|" + string.Join(",", _open) + "|" + string.Join(",", _ban) + "|" + _serial + "|" + _who; }

        public void Main(string argument, UpdateType updateSource)
        {
            _t += Runtime.TimeSinceLastRun.TotalSeconds;
            if (argument != null && argument.Trim().ToLower() == "reset") { _open.Clear(); _ban.Clear(); Save(); }
            Listen();
            _err = _listErr;
            if (_err.Length == 0) _err = FindProjector();
            if (_err.Length == 0)
            {
                if (_scan >= 0 && _scan < _blocks.Count) Scan();
                else if (_scan < 0) { _scan = 0; _missing = _there = _unfinished = _wrong = 0; _left0 = _proj.RemainingBlocks; }
                else if (_scan == _blocks.Count) { Compare(); _scan++; }
                else if (_scan == _blocks.Count + 1) { if (_match || _there == 0) Sort(); else _todo.Clear(); _scan++; }
                else Pick();
                Send();
            }
            else { _scan = -1; _full = _match = false; _bad = 0; _next = -1; }
            // The text once a second; in between the same again, the game clears the panel before each run.
            if (_t - _showT >= 1 || _err != _shownErr || !string.IsNullOrWhiteSpace(argument)) { _showT = _t; _shownErr = _err; Show(); }
            Echo(_panel);
            Echo("\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount);
            // Nobody works here: slowly. The drone says so once a second when it welds.
            Runtime.UpdateFrequency = _t - _heardT > 90 && (_full || _err.Length > 0) ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }
        double _showT = -99;
        string _panel = "", _shownErr = "";

        // ---------- list ----------

        // "" = read well.
        string ReadList()
        {
            if (string.IsNullOrWhiteSpace(Me.CustomData)) return "BRAK LISTY: wklej do Custom Data tego PB wynik tools/bplist.py i kliknij Recompile";
            int end = -1, count = 0;
            try
            {
                var lines = Me.CustomData.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    var f = lines[i].Trim().Split('|');
                    if (f[0] == "WDL1") { _name = f[1]; _large = f[2] == "Large"; count = int.Parse(f[3]); }
                    else if (f[0] == "C") _parts = f[1].Split(',');
                    else if (f[0] == "T")
                    {
                        var k = new Kind(); int cut = f[1].IndexOf('/');
                        k.Type = f[1].Substring(0, cut); k.Sub = f[1].Substring(cut + 1); k.Critical = int.Parse(f[3]);
                        var r = f[2].Split(',');
                        k.Part = new int[r.Length]; k.Count = new int[r.Length];
                        for (int j = 0; j < r.Length; j++) { var q = r[j].Split('*'); k.Part[j] = int.Parse(q[0]); k.Count[j] = int.Parse(q[1]); }
                        _kinds.Add(k);
                    }
                    else if (f[0] == "B")
                    {
                        var q = f[1].Split(';');
                        _blocks.Add(new Block { K = _kinds[int.Parse(q[0])], P = Vec(q[1]), Lo = Vec(q[2]), Hi = Vec(q[3]), Near = Ints(q[5]), Look = Way(q[4], 0), Head = Way(q[4], 1) });
                    }
                    else if (f[0] == "O")
                    {
                        var q = f[1].Split(';'); var b = _blocks[int.Parse(q[0])];
                        b.Turn = _planned++; b.PlanCell = Vec(q[1]);
                        int d = Array.IndexOf(DirNames, q[2]);
                        if (d < 0) return "LISTA USZKODZONA, wklej ja jeszcze raz";
                        b.PlanDir = Dirs[d];
                    }
                    else if (f[0] == "E") end = int.Parse(f[1]);
                }
            }
            catch (Exception e) { return "LISTA USZKODZONA, wklej ja jeszcze raz (" + e.Message + ")"; }
            if (count == 0) return "TO NIE JEST LISTA: wklej do Custom Data wynik tools/bplist.py";
            if (end != count || _blocks.Count != count) return "LISTA UCIETA: " + _blocks.Count + " z " + count + " blokow, wklej ja jeszcze raz";
            if (_planned != 0 && _planned != count) return "LISTA USZKODZONA, wklej ja jeszcze raz";
            for (int i = 0; i < _blocks.Count; i++)
                for (int j = 0; j < _blocks[i].Near.Length; j++) if (_blocks[i].Near[j] < 0 || _blocks[i].Near[j] >= count) return "LISTA USZKODZONA, wklej ja jeszcze raz";
            return "";
        }

        // "Forward Up": front and top of a block.
        Vector3I Way(string s, int i) { return Dirs[Math.Max(0, Array.IndexOf(DirNames, s.Split(' ')[i]))]; }

        Vector3I Vec(string s) { var a = Ints(s); return new Vector3I(a[0], a[1], a[2]); }

        int[] Ints(string s)
        {
            if (s.Length == 0) return new int[0];
            var f = s.Split(',');
            var a = new int[f.Length];
            for (int i = 0; i < a.Length; i++) a[i] = int.Parse(f[i]);
            return a;
        }

        // ---------- projector ----------

        string FindProjector()
        {
            if ((Me.CubeGrid.GridSizeEnum == VRage.Game.MyCubeSize.Large) != _large) return "lista jest dla " + (_large ? "duzej" : "malej") + " siatki, a stacja jest inna";
            IMyProjector p = null, any = null;
            for (int i = 0; i < _projs.Count; i++)
            {
                var q = _projs[i];
                if (q.Closed || !q.IsFunctional) continue;
                any = q;
                if (q.IsWorking && q.IsProjecting && q.TotalBlocks == _blocks.Count) { p = q; break; }
            }
            if (p == null)
            {
                _proj = null;
                return any == null ? "BRAK PROJEKTORA na tym gridzie (po dobudowaniu kliknij Recompile)" : !any.IsWorking ? "projektor wylaczony albo bez pradu" : !any.IsProjecting ? "projektor nic nie wyswietla, wczytaj " + _name
                    : "projektor ma " + any.TotalBlocks + " blokow, lista " + _blocks.Count + ": to nie ten sam blueprint";
            }
            if (p == _proj && p.ProjectionOffset == _off && p.ProjectionRotation == _rot && p.Position == _at) return "";
            bool first = p != _proj;
            _proj = p; _grid = p.CubeGrid; _off = p.ProjectionOffset; _rot = p.ProjectionRotation; _at = p.Position;
            _scan = -1; _full = _match = false; _bad = 0; _next = -1;
            Place();
            if (first) Configure();
            return "";
        }

        // Where the blocks of the list belong in the grid: turned by the projector, then moved by its offset, all in the axes of the projector.
        void Place()
        {
            var q = Quaternion.CreateFromYawPitchRoll(_rot.X * MathHelper.PiOver2, _rot.Y * MathHelper.PiOver2, _rot.Z * MathHelper.PiOver2);
            Vector3I x = Turn(q, new Vector3I(1, 0, 0)), y = Turn(q, new Vector3I(0, 1, 0)), z = Turn(q, new Vector3I(0, 0, 1)), zero = _at - Axes(_off);
            _cells.Clear();
            Vector3I lo = new Vector3I(int.MaxValue), hi = new Vector3I(int.MinValue);
            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                b.Pos = zero + x * b.P.X + y * b.P.Y + z * b.P.Z;
                Vector3I a = zero + x * b.Lo.X + y * b.Lo.Y + z * b.Lo.Z, c = zero + x * b.Hi.X + y * b.Hi.Y + z * b.Hi.Z;
                b.Min = Vector3I.Min(a, c); b.Max = Vector3I.Max(a, c);
                b.S = St.Missing; b.Start = false; b.Front = x * b.Look.X + y * b.Look.Y + z * b.Look.Z; b.Up = x * b.Head.X + y * b.Head.Y + z * b.Head.Z;
                b.Cell = zero + x * b.PlanCell.X + y * b.PlanCell.Y + z * b.PlanCell.Z; b.Dir = x * b.PlanDir.X + y * b.PlanDir.Y + z * b.PlanDir.Z;
                lo = Vector3I.Min(lo, b.Min); hi = Vector3I.Max(hi, b.Max);
                Vector3I v;
                for (v.X = b.Min.X; v.X <= b.Max.X; v.X++) for (v.Y = b.Min.Y; v.Y <= b.Max.Y; v.Y++) for (v.Z = b.Min.Z; v.Z <= b.Max.Z; v.Z++) _cells[v] = i;
            }
            _shipLo = lo; _shipHi = hi;
            Vector3I s = hi - lo;
            _axis = s.X >= s.Y && s.X >= s.Z ? 0 : s.Y >= s.Z ? 1 : 2;
            _startLayer = int.MinValue;
        }

        Vector3I Turn(Quaternion q, Vector3I v) { return Axes(Vector3I.Round(Vector3.Transform((Vector3)v, q))); }

        // From the axes of the projector block to those of the grid.
        Vector3I Axes(Vector3I v)
        {
            var o = _proj.Orientation;
            return -Base6Directions.GetIntVector(o.Left) * v.X + Base6Directions.GetIntVector(o.Up) * v.Y - Base6Directions.GetIntVector(o.Forward) * v.Z;
        }

        // Only the blocks of the station: the ship that grows on the same grid has antennas and batteries of its own.
        void Configure()
        {
            if (_proj.GetProperty("KeepProjection") != null) _proj.SetValueBool("KeepProjection", true);   // otherwise the projection is gone with the last block
            var all = new List<IMyTerminalBlock>();
            GridTerminalSystem.GetBlocksOfType(all, b => b.CubeGrid == _grid && !_cells.ContainsKey(b.Position));
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i] as IMyRadioAntenna; var c = all[i] as IMyBeacon; var t = all[i] as IMyBatteryBlock;
                if (a != null) { a.Enabled = true; a.EnableBroadcasting = true; a.Radius = AntennaRange; }
                if (c != null) { c.Enabled = BeaconRange > 0; if (BeaconRange > 0) c.Radius = BeaconRange; }
                if (t != null) { t.Enabled = true; t.ChargeMode = ChargeMode.Auto; }
            }
        }

        // ---------- what is there ----------

        void Scan()
        {
            for (int n = 0; n < BlocksPerRun && _scan < _blocks.Count; n++, _scan++)
            {
                var b = _blocks[_scan];
                St was = b.S;
                b.S = Look(b);
                // The welder reaches the neighbours too: armour that turned up while the drone welded may be a bare frame.
                if (_full && was == St.Missing && b.S == St.There && _t - _weldT < 10 && _open.Add(_scan)) Save();
                if (!_full) b.Start = AtStation(b);
                if (b.S == St.Missing) _missing++;
                else if (b.S == St.Wrong) { _missing++; _wrong++; }
                else { _there++; if (b.S == St.Unfinished) _unfinished++; }
            }
        }

        St Look(Block b)
        {
            if (!_grid.CubeExists(b.Pos))
            {
                Vector3I v;
                for (v.X = b.Min.X; v.X <= b.Max.X; v.X++) for (v.Y = b.Min.Y; v.Y <= b.Max.Y; v.Y++) for (v.Z = b.Min.Z; v.Z <= b.Max.Z; v.Z++) if (_grid.CubeExists(v)) return St.Wrong;
                return St.Missing;
            }
            var s = _grid.GetCubeBlock(b.Pos);         // only blocks with a terminal
            if (s == null) return St.There;
            // The same cells and the same kind. Not Position: which cell of a block of two is its centre, the list may see differently than the game.
            var fat = s.FatBlock;
            if (fat == null || fat.Min != b.Min || fat.Max != b.Max || s.BlockDefinition.TypeIdString != "MyObjectBuilder_" + b.K.Type || (s.BlockDefinition.SubtypeName ?? "") != b.K.Sub) return St.Wrong;
            return s.IsFullIntegrity ? St.Done : St.Unfinished;
        }

        // Next to a block of the station that is no machine: machines rarely have a mount point on every side.
        bool AtStation(Block b)
        {
            Vector3I v;
            for (v.X = b.Min.X; v.X <= b.Max.X; v.X++) for (v.Y = b.Min.Y; v.Y <= b.Max.Y; v.Y++) for (v.Z = b.Min.Z; v.Z <= b.Max.Z; v.Z++)
                for (int d = 0; d < 6; d++)
                {
                    Vector3I c = v + Dirs[d];
                    if (!_cells.ContainsKey(c) && _grid.CubeExists(c) && _grid.GetCubeBlock(c) == null) return true;
                }
            return false;
        }

        // The projector counts every now and then, not at once: only a number that stood still during the check counts, and an error only when it comes twice.
        void Compare()
        {
            _full = true; _none = _there == 0;
            if (_startLayer == int.MinValue)
                for (int i = 0; i < _blocks.Count; i++) if (_blocks[i].Start) { _startLayer = _blocks[i].Min[_axis]; break; }
            int left = _proj.RemainingBlocks;
            if (left != _left0) return;
            if (left == _missing) { _bad = 0; _match = _there > 0; }
            else if (++_bad > 2) _match = false;
        }

        // ---------- radio ----------

        // From the drone: block, what, number of the report. 1 = at work there, 2 = armour finished, 3 = cannot do it from this side, 9 = forget the marks, 10 = wants to build.
        void Listen()
        {
            while (_in.HasPendingMessage)
            {
                var m = _in.AcceptMessage();
                if (!(m.Data is MyTuple<int, int, int>)) continue;
                var d = (MyTuple<int, int, int>)m.Data;
                if (d.Item2 == 9) { _open.Clear(); _ban.Clear(); Save(); continue; }      // any drone may say it, it asks for no turn
                // The first one that asks builds until it is silent; one that is already at work comes first.
                if (m.Source != _who && (_who == 0 || _t - _whoT > WhoKeeps || d.Item2 == 1 && _t - _workT > 10)) { _who = m.Source; _busy = -1; Save(); }
                if (m.Source != _who) continue;
                _whoT = _t;
                if (d.Item2 == 10) continue;
                _heardT = _t;
                _busy = d.Item2 == 1 ? d.Item1 : -1;
                if (d.Item2 == 1) _weldT = _workT = _t;
                if (d.Item3 == _serial) continue;          // said again
                _serial = d.Item3;
                if (d.Item1 >= 0 && d.Item1 < _blocks.Count)
                {
                    if (d.Item2 == 1) _open.Add(d.Item1);
                    else if (d.Item2 == 2) _open.Remove(d.Item1);
                    else if (d.Item2 == 3 && d.Item1 == _job) for (int n = 0; n < 6; n++) if (Dirs[n] == _jobDir) _ban.Add(d.Item1 * 6 + n);
                }
                Save();
            }
        }

        bool Busy { get { return _job >= 0 && _busy == _job && _t - _heardT < 10; } }

        // World matrix of the grid and a text:
        // W1 | blocks missing | all | 1 = finished | why there is no job | cells taken now: min, max | the same with the whole ship
        // | block;cell;side;state;progress;name;components, and ;n = go n * 10 cm deeper once it stands | components of the next blocks, one after another
        // | the drone that may build
        void Send()
        {
            // The drone keeps its job as long as it works there.
            if (!Busy)
            {
                _job = _full && (_match || _none) ? _next : -1;
                _jobCell = _nextCell; _jobDir = _nextDir;
            }
            if (_t - _sentT < 0.3) return;
            if (_job >= 0) _blocks[_job].S = Look(_blocks[_job]);
            var sb = new StringBuilder("W1|");
            int left = 0; bool rest = false;
            for (int i = 0; i < _blocks.Count; i++) { var x = _blocks[i].S; if (x == St.Missing || x == St.Wrong) left++; else if (Undone(i)) rest = true; }
            sb.Append(left).Append('|').Append(_blocks.Count).Append('|').Append(_full && _match && left == 0 && !rest ? 1 : 0).Append('|');
            sb.Append(_bad > 2 ? "lista nie pasuje do projektora" : !_full || !_match && !_none ? "stacja sprawdza bloki" : _noWay > 0 ? "do zespawania recznie: " + _noWayText : "").Append('|');
            Vector3I lo = _grid.Min, hi = _grid.Max;
            Put(sb, lo).Append(','); Put(sb, hi).Append('|');
            Put(sb, Vector3I.Min(lo, _shipLo)).Append(','); Put(sb, Vector3I.Max(hi, _shipHi)).Append('|');
            if (_job >= 0)
            {
                var b = _blocks[_job];
                var slim = b.S == St.Unfinished ? _grid.GetCubeBlock(b.Pos) : null;
                sb.Append(_job).Append(';'); Put(sb, _jobCell).Append(';'); Put(sb, _jobDir).Append(';').Append((int)b.S).Append(';');
                sb.Append(slim != null ? (int)(slim.BuildLevelRatio * 1000) : 0).Append(';').Append(Name(b)).Append(';');
                if (slim == null) Recipe(sb, b);
                else
                {
                    _need.Clear(); slim.GetMissingComponents(_need);
                    bool first = true;
                    // In the order of the recipe: the drone may have room for a part of them only.
                    for (int i = 0; i < b.K.Part.Length; i++)
                    {
                        int n; string c = _parts[b.K.Part[i]];
                        if (!_need.TryGetValue(c, out n) || n <= 0) continue;
                        sb.Append(first ? "" : ",").Append(c).Append('*').Append(n); first = false; _need.Remove(c);
                    }
                }
                if (Deep(b) > 0) sb.Append(';').Append(Deep(b));
            }
            sb.Append('|');
            for (int i = 0, n = 0; i < _soon.Count && n < 40; i++)
                if (_soon[i] != _job && _blocks[_soon[i]].S == St.Missing) { if (n++ > 0) sb.Append(';'); Recipe(sb, _blocks[_soon[i]]); }
            sb.Append('|').Append(_who);
            string t = sb.ToString();
            if (t == _sent && _t - _sentT < 1) return;
            _sent = t; _sentT = _t;
            IGC.SendBroadcastMessage(Channel + ".job", new MyTuple<MatrixD, string>(_grid.WorldMatrix, t));
        }

        static StringBuilder Put(StringBuilder sb, Vector3I v) { return sb.Append(v.X).Append(',').Append(v.Y).Append(',').Append(v.Z); }

        void Recipe(StringBuilder sb, Block b)
        {
            for (int i = 0; i < b.K.Part.Length; i++) sb.Append(i == 0 ? "" : ",").Append(_parts[b.K.Part[i]]).Append('*').Append(b.K.Count[i]);
        }

        // It stands, but there is still something to weld.
        bool Undone(int i) { var s = _blocks[i].S; return s == St.Unfinished || s == St.There && _open.Contains(i); }

        // ---------- what comes next ----------

        // All the blocks that can be placed now, the layers next to the station first.
        void Sort()
        {
            _todo.Clear(); _soon.Clear(); _try = 0; _nextNoWay = 0; _noWayNew = ""; _canPlace = 0;
            for (int i = 0; i < _blocks.Count; i++)
            {
                var b = _blocks[i];
                if (b.S == St.Done && _open.Remove(i)) Save();
                if (Undone(i)) { _todo.Add(i); continue; }
                if (b.S != St.Missing) continue;
                _soon.Add(i);
                bool can = _there == 0 && b.Start;
                if (can || Hangs(b)) { _todo.Add(i); _canPlace++; }
            }
            _todo.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            _soon.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
        }

        // What has been begun comes first. Then by the plan; without one the layers next to the station first.
        double Rank(int i)
        {
            var b = _blocks[i];
            if (b.S != St.Missing) return i - 1e6;
            if (b.Turn >= 0) return b.Turn;
            int l = Math.Max(Math.Abs(b.Min[_axis] - _startLayer), Math.Abs(b.Max[_axis] - _startLayer));
            return l * 1000 + i * 0.001;
        }

        // One block a run: is there a side from which the drone can get to it?
        void Pick()
        {
            if (_try >= _todo.Count) { _next = -1; _noWay = _nextNoWay; _noWayText = _noWayNew; _scan = -1; return; }
            int i = _todo[_try++];
            Vector3I cell, dir;
            if (Way(i, out cell, out dir)) { _next = i; _nextCell = cell; _nextDir = dir; _noWay = 0; _noWayText = ""; _scan = -1; return; }
            _nextNoWay++;
            if (_nextNoWay < 4) _noWayNew += (_nextNoWay > 1 ? ", " : "") + Name(_blocks[i]);
        }

        // cell: the one to weld, dir: from it to the drone.
        // Best a side where the welder touches no other missing block, then one where no long block can grow right beside the drone.
        // Worst a hole one block deep: only the welder, narrower than a block, fits in.
        bool Way(int i, out Vector3I cell, out Vector3I dir) { return Way(i, 2, false, out cell, out dir) || Way(i, 1, false, out cell, out dir) || Way(i, 0, false, out cell, out dir) || Way(i, 2, true, out cell, out dir) || Way(i, 0, true, out cell, out dir); }

        bool Way(int i, int calm, bool hole, out Vector3I cell, out Vector3I dir)
        {
            var b = _blocks[i];
            // A camera is a small thing at the back of its cell: the welder reaches it only from the front, deep inside the cell.
            // A turret has nothing at the edges of its cells: only from above, down the middle.
            if (Deep(b) > 0)
            {
                dir = Flat(b) ? b.Front : b.Up; cell = Flat(b) ? b.Pos : (b.Min + b.Max) / 2 + dir;
                int n = Array.IndexOf(Dirs, dir);
                return !_ban.Contains(i * 6 + n) && Free(cell, n, hole);
            }
            if (b.Turn >= 0)
                for (int n = 0; n < 6; n++) if (Dirs[n] == b.Dir && !Hollow(b, b.Dir) && !_ban.Contains(i * 6 + n) && Free(b.Cell, n, hole) && (calm == 0 || Calm(b.Cell, n, calm))) { cell = b.Cell; dir = b.Dir; return true; }
            // Away from the station first: there is nothing there yet. Towards the station last.
            int sign = (b.Min[_axis] + b.Max[_axis]) / 2.0 >= _startLayer ? 0 : 1;
            for (int n = 0; n < 6; n++)
            {
                int d = n == 0 ? _axis * 2 + sign : n == 5 ? _axis * 2 + 1 - sign : (_axis * 2 + 1 + n) % 6;
                dir = Dirs[d];
                if (_ban.Contains(i * 6 + d) || Hollow(b, dir)) continue;
                Vector3I v;
                for (v.X = b.Min.X; v.X <= b.Max.X; v.X++) for (v.Y = b.Min.Y; v.Y <= b.Max.Y; v.Y++) for (v.Z = b.Min.Z; v.Z <= b.Max.Z; v.Z++)
                {
                    if (v[d / 2] != (d % 2 == 0 ? b.Max : b.Min)[d / 2]) continue;      // only the side towards the drone
                    if (Free(v, d, hole) && (calm == 0 || Calm(v, d, calm))) { cell = v; return true; }
                }
            }
            cell = dir = Vector3I.Zero;
            return false;
        }

        // The head of a drill is a separate part: from the front the welder finds 2.4 m of nothing.
        static bool Hollow(Block b, Vector3I d) { return b.K.Type == "Drill" && d == b.Front; }

        static bool Flat(Block b) { return b.K.Type == "CameraBlock"; }

        // How much deeper the drone has to go, in 10 cm, by the models of the game. It starts with the tip 0.5 m outside (WeldGap of the
        // drone), so 31 puts the tip 2.6 m into the block. While it is built, the gatling turret ends 3.5 m
        // below the top of its 3 x 3 x 3 cells, the missile turret 2.6 m, a camera 2.3 m from the front of its cell.
        static int Deep(Block b)
        {
            if (Flat(b)) return 21;
            if (b.Max - b.Min != new Vector3I(2)) return 0;
            return b.K.Type == "LargeGatlingTurret" ? b.K.Sub == "" ? 31 : 23 : b.K.Type == "LargeMissileTurret" && b.K.Sub == "" ? 23 : 0;
        }

        // The welder also places what it touches beside the block. calm 2: nothing there that is missing and has something to hang on;
        // 1: no missing block that is two cells or more along the drone.
        bool Calm(Vector3I c, int d, int calm)
        {
            int k;
            for (int n = 0; n < 6; n++)
                if (n / 2 != d / 2 && _cells.TryGetValue(c + Dirs[d] + Dirs[n], out k) && _blocks[k].S == St.Missing && (calm == 2 ? Hangs(_blocks[k]) : _blocks[k].Max[d / 2] > _blocks[k].Min[d / 2])) return false;
            return true;
        }

        bool Hangs(Block b)
        {
            for (int j = 0; j < b.Near.Length; j++) { var s = _blocks[b.Near[j]].S; if (s != St.Missing && s != St.Wrong) return true; }
            return false;
        }

        // Nothing in the way of the drone, from the block to the end of everything that stands here.
        bool Free(Vector3I c, int d, bool hole)
        {
            Vector3I f = Dirs[d], r = Dirs[(d + 2) % 6], u = Dirs[(d + 4) % 6], lo = _grid.Min - 1, hi = _grid.Max + 1;
            if (hole) { c += f; if (_grid.CubeExists(c)) return false; }
            for (c += f; c.IsInsideInclusiveEnd(lo, hi); c += f)
                for (int i = -Clear; i <= Clear; i++)
                    for (int j = -Clear; j <= Clear; j++) if (_grid.CubeExists(c + r * i + u * j)) return false;
            return true;
        }

        // ---------- screen ----------

        string Name(Block b) { return b.K.Sub.Length > 0 ? b.K.Sub : b.K.Type; }

        void Show()
        {
            var sb = new StringBuilder("STACJA BUDOWY");
            if (_name.Length > 0) sb.Append(": ").Append(_name);
            sb.Append('\n');
            if (_err.Length > 0) sb.Append(_err);
            else if (!_full) sb.Append("sprawdzam bloki...");
            else
            {
                int there = 0, un = 0, wrong = 0; string unText = "", wrongText = "";
                for (int i = 0; i < _blocks.Count; i++)
                {
                    var b = _blocks[i];
                    if (b.S == St.Wrong) { if (++wrong < 3) wrongText += (wrong > 1 ? ", " : "") + Name(b); }
                    else if (b.S != St.Missing) there++;
                    if (b.S == St.Unfinished && ++un < 3) unText += (un > 1 ? ", " : "") + Name(b);
                }
                sb.Append(_bad > 2 ? "LISTA NIE PASUJE, nie buduj" : there == 0 ? "lista wczytana, postaw pierwszy blok" : !_match ? "sprawdzam liste..." : there == _blocks.Count ? (un > 0 ? "WSZYSTKO STOI, sa niedospawane" : "GOTOWE") : "LISTA OK");
                sb.Append("\nStoi ").Append(there).Append(" z ").Append(_blocks.Count).Append(", projektor: brakuje ").Append(_proj.RemainingBlocks);
                if (un > 0) sb.Append("\nNiedospawane: ").Append(un).Append(" (").Append(unText).Append(')');
                if (wrong > 0) sb.Append("\nINNY BLOK W TYM MIEJSCU: ").Append(wrong).Append(" (").Append(wrongText).Append(')');
                if (_next >= 0 && _bad < 3)
                {
                    var b = _blocks[_next];
                    sb.Append("\nNastepny: ").Append(Name(b)).Append(", dojscie od ").Append(Side(_nextDir));
                    for (int i = 0; i < b.K.Part.Length; i++) sb.Append(i == 0 ? "\n  " : ", ").Append(_parts[b.K.Part[i]]).Append(' ').Append(b.K.Count[i]);
                }
                sb.Append("\nDron: ").Append(_t - _heardT > 10 ? "nie melduje pracy" : Busy ? "spawa " + Name(_blocks[_job]) : "leci");
                if (_noWay > 0) sb.Append("\nBEZ DOJSCIA DLA DRONA: ").Append(_noWay).Append(" (").Append(_noWayText).Append(')');
                if (there < _blocks.Count) sb.Append("\nDo postawienia teraz: ").Append(_canPlace).Append(" (projektor: ").Append(_proj.BuildableBlocksCount).Append(')');
            }
            string t = sb.ToString();
            _panel = t;
            Screen(t);
        }

        // Seen from the projector block.
        string Side(Vector3I d)
        {
            var o = _proj.Orientation;
            return d == Base6Directions.GetIntVector(o.Forward) ? "przodu projektora" : d == -Base6Directions.GetIntVector(o.Forward) ? "tylu projektora" : d == Base6Directions.GetIntVector(o.Up) ? "gory projektora"
                : d == -Base6Directions.GetIntVector(o.Up) ? "dolu projektora" : d == Base6Directions.GetIntVector(o.Left) ? "lewej projektora" : "prawej projektora";
        }

        string _shown = "";

        void Screen(string t)
        {
            if (t == _shown || Me.SurfaceCount == 0) return;
            _shown = t;
            var s = Me.GetSurface(0);
            s.ContentType = ContentType.TEXT_AND_IMAGE;
            s.Font = "Debug"; s.Alignment = TextAlignment.LEFT; s.TextPadding = 2;
            // Long lines are broken, so that the letters stay big.
            var sb = new StringBuilder(); int len = 0;
            var words = t.Replace("\n", " \n ").Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                if (words[i] == "\n") { sb.Append('\n'); len = 0; continue; }
                if (len > 0 && len + words[i].Length > 34) { sb.Append("\n  "); len = 2; }
                sb.Append(words[i]).Append(' '); len += words[i].Length + 1;
            }
            Vector2 m = s.MeasureStringInPixels(sb, "Debug", 1), v = s.SurfaceSize * 0.94f;
            s.FontSize = Math.Max(0.3f, Math.Min(2, Math.Min(v.X / Math.Max(1, m.X), v.Y / Math.Max(1, m.Y))));
            s.WriteText(sb);
        }
        //Copy to here
    }
}
