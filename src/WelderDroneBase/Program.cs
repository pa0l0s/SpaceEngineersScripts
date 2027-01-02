using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    // Station with the projector for the welder drone. Finds out which blocks of the projection
    // are missing, checks that against the projector and sends the drone the next block to weld.
    // The list of blocks comes from tools/bplist.py, in the Custom Data of this block.
    public partial class Program : MyGridProgram
    {
        /// Copy code from here
        // ------- CONFIG -------
        const string Channel = "PaoloWelder";  // the same text as in the script of the drone
        const float AntennaRange = 2000;       // m, set on every start and recompile
        const float BeaconRange = 1000;        // m, if the station has one; 0 = beacon off
        const int BlocksPerRun = 15;           // blocks checked in one run; a big ship more, so that the whole of it takes about 2 s
        const int StepsPerRun = 12000;         // work in one run while it looks for the next block, in instructions of the game (it allows 50000)
        const int LookAhead = 25;              // blocks it compares when each of them would wall something in
        // ----------------------

        class Kind { public string Type, Sub; public int[] Part, Count, Rank, Gap; }      // Rank, Gap: for the sides in the order of Dirs, see Sides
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
            public Road Road;                  // a way to it that is free now, null = none
            public bool Old = true;            // the way has to be looked for again
            public bool Ghost;                 // counted as if it stood already
            public double T = -99;             // when it was checked last
        }
        class Road
        {
            public Vector3I Cell, Aside;       // the cell to weld; over which of its neighbours the drone keeps away from a wall
            public int D, Touch;               // side the drone comes from, of Dirs; how many missing blocks the welder touches there
            public Vector3I Lo, Hi;            // cells that have to stay free, without the one next to the block
            public double Cost;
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
        int _axis, _startLayer;                // the longest side of the ship; the layer that stands at the station
        int _listAxis = -1;                    // the axis the ship is built around, from the list; -1 = an old list without it
        Vector3I _listMid, _mid;               // a cell on it: in the list, in the grid
        int[] _order;                          // the blocks in the order of building

        int _scan = -1, _left0;                // next block to check, -1 = start again
        int _missing, _there, _unfinished, _wrong, _bad;
        bool _full;                            // the whole ship has been checked once
        bool _match, _none;                    // the list agrees with the projector; nothing of the ship stands yet
        readonly List<int> _todo = new List<int>();   // blocks that can be placed or finished now, best first
        readonly List<int> _soon = new List<int>();   // all missing blocks in the order of building: what the drone should take along
        readonly List<int> _fresh = new List<int>();  // blocks that turned up since the ways were looked for
        int _try;                              // next one to look for a way to
        int _next = -1, _noWay, _nextNoWay, _canPlace;
        Vector3I _nextCell, _nextDir, _nextAside;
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
        Vector3I _jobCell, _jobDir, _jobAside;
        string _sent = "";
        readonly HashSet<int> _open = new HashSet<int>();     // armour begun by the drone and not reported as finished: the game does not tell
        readonly HashSet<int> _ban = new HashSet<int>();      // block * 6 + side: the drone failed there
        readonly Dictionary<string, int> _need = new Dictionary<string, int>();

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            LoadRead(Me.CustomData);
            _in = IGC.RegisterBroadcastListener(Channel + ".weld");
            if (string.IsNullOrWhiteSpace(Me.CustomData)) _listErr = "BRAK LISTY: wklej do Custom Data tego PB wynik tools/bplist.py i kliknij Recompile";
            else { _lines = Me.CustomData.Split('\n'); _listErr = "czytam liste..."; }
            GridTerminalSystem.GetBlocksOfType(_projs, b => b.CubeGrid == Me.CubeGrid);
        }

        // Marks of the drone, only for the same ship.
        void Recall()
        {
            var a = (Storage ?? "").Split('|');
            if (a.Length < 4 || a[0] != _name + _blocks.Count) return;
            Marks(a[1], _open, 1); Marks(a[2], _ban, 6); int.TryParse(a[3], out _serial);
            if (a.Length > 4) long.TryParse(a[4], out _who);
            if (a.Length > 6) { Marks(a[5], _offs, 2); _leaveOn = a[6] == "1"; }
        }

        void Marks(string s, HashSet<int> to, int per)
        {
            var f = s.Split(','); int k;
            for (int i = 0; i < f.Length; i++) if (int.TryParse(f[i], out k) && k >= 0 && k < _blocks.Count * per) to.Add(k);
        }

        public void Save()
        {
            if (_listErr.Length > 0) return;       // nothing read yet: keep what is there
            Storage = _name + _blocks.Count + "|" + string.Join(",", _open) + "|" + string.Join(",", _ban) + "|" + _serial + "|" + _who + "|" + string.Join(",", _offs) + "|" + (_leaveOn ? 1 : 0);
        }

        public void Main(string argument, UpdateType updateSource)
        {
            _t += Runtime.TimeSinceLastRun.TotalSeconds;
            LoadMeter();
            // Above the limit: less often, but once a second at least, the drone waits for the station.
            string say = (argument ?? "").Trim().ToLower();
            if (say.Length > 0) _says.Add(say);
            if (say.Length == 0 && LoadRest(_in.HasPendingMessage ? 60 : LoadIdle)) { Echo(_panel); return; }
            if (_lines != null) { _listErr = ReadList(); if (_listErr.Length == 0) Recall(); }
            else Listen();
            _err = _listErr;
            if (_err.Length == 0) _err = FindProjector();
            Obey();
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
            // Nobody works here: slowly. The drone says so once a second when it welds.
            Runtime.UpdateFrequency = _lines == null && _t - _heardT > 90 && (_full || _err.Length > 0) ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }
        // Commands wait until the list is read; "wlacz" also for the projector: only with it the script knows where the blocks are. "wylacz" takes it back.
        void Obey()
        {
            if (_lines != null) return;
            for (int i = 0; i < _says.Count && _listErr.Length == 0; i++)
            {
                if (_says[i] == "reset") Forget();
                else if (_says[i] == "wlacz") _giveBack = true;
                else if (_says[i] == "wylacz") { _giveBack = _leaveOn = false; Save(); }
            }
            _says.Clear();
            if (_giveBack && _err.Length == 0) { _giveBack = false; GiveBack(); Save(); }
        }
        bool _giveBack;
        readonly List<string> _says = new List<string>();
        double _showT = -99;
        string _panel = "", _shownErr = "";

        // ---------- list ----------

        string[] _lines;                       // of the list, null = read
        int _line, _end = -1, _count;

        // A part in every run: a big ship is too much for one. "" = read well.
        string ReadList()
        {
            try
            {
                for (int n = 0; n < 60 && _line < _lines.Length; n++, _line++)
                {
                    var f = _lines[_line].Trim().Split('|');
                    if (f[0] == "WDL1") { _name = f[1]; _large = f[2] == "Large"; _count = int.Parse(f[3]); }
                    else if (f[0] == "C") _parts = f[1].Split(',');
                    else if (f[0] == "T")
                    {
                        var k = new Kind(); int cut = f[1].IndexOf('/');
                        k.Type = f[1].Substring(0, cut); k.Sub = f[1].Substring(cut + 1);
                        Pairs(f[2], out k.Part, out k.Count);
                        if (f.Length > 4) Pairs(f[4], out k.Rank, out k.Gap); else Sides(k);
                        _kinds.Add(k);
                    }
                    else if (f[0] == "A") { _listAxis = int.Parse(f[1]); _listMid = Vec(f[2]); }
                    else if (f[0] == "B")
                    {
                        var q = f[1].Split(';');
                        _blocks.Add(new Block { K = _kinds[int.Parse(q[0])], P = Vec(q[1]), Lo = Vec(q[2]), Hi = Vec(q[3]), Near = Ints(q[5]), Look = Way(q[4], 0), Head = Way(q[4], 1) });
                    }
                    else if (f[0] == "O") _blocks[int.Parse(f[1].Substring(0, f[1].IndexOf(';')))].Turn = _planned++;     // the place and the side in it are for people: what really stands decides
                    else if (f[0] == "E") _end = int.Parse(f[1]);
                }
            }
            catch (Exception e) { _lines = null; return "LISTA USZKODZONA, wklej ja jeszcze raz (" + e.Message + ")"; }
            if (_line < _lines.Length) return "czytam liste...";
            _lines = null;
            if (_count == 0) return "TO NIE JEST LISTA: wklej do Custom Data wynik tools/bplist.py";
            if (_end != _count || _blocks.Count != _count) return "LISTA UCIETA: " + _blocks.Count + " z " + _count + " blokow, wklej ja jeszcze raz";
            bool good = _planned == 0 || _planned == _count;
            for (int i = 0; i < _kinds.Count; i++) if (_kinds[i].Rank.Length != 6) good = false;
            for (int i = 0; i < _blocks.Count; i++)
            {
                if (_planned > 0 && _blocks[i].Turn < 0) good = false;
                for (int j = 0; j < _blocks[i].Near.Length; j++) if (_blocks[i].Near[j] < 0 || _blocks[i].Near[j] >= _count) good = false;
            }
            return good ? "" : "LISTA USZKODZONA, wklej ja jeszcze raz";
        }

        // "3*25,0*2"
        void Pairs(string s, out int[] a, out int[] b)
        {
            var r = s.Split(',');
            a = new int[r.Length]; b = new int[r.Length];
            for (int j = 0; j < r.Length; j++) { var q = r[j].Split('*'); a[j] = int.Parse(q[0]); b[j] = int.Parse(q[1]); }
        }

        const int Never = 9, Far = 6;          // rank of a side that is no use; a gap in 10 cm that the welder still reaches from outside the cell

        // For a list made before bplist.py wrote the sides down. Rank 0 = the best side to weld the block from; Gap = how far behind
        // the edge of its cells the model of the block begins while it is built, in 10 cm.
        static void Sides(Kind k)
        {
            k.Rank = new[] { 1, 1, 1, 1, 1, 1 }; k.Gap = new int[6];
            int only = -1, gap = 0;
            // A camera is a small thing at the back of its cell, a turret has nothing at the edges of its cells: only from one side, down the middle.
            if (k.Type == "CameraBlock") { only = k.Sub.Contains("TopMounted") ? 2 : 5; gap = 24; }
            else if (k.Type == "LargeGatlingTurret") { only = 2; gap = k.Sub == "" ? 34 : 26; }
            else if (k.Type == "LargeMissileTurret" && k.Sub == "") { only = 2; gap = 26; }
            else if (k.Type == "Drill") k.Rank[5] = Never;        // its head is a separate part: from the front the welder finds 2.4 m of nothing
            else if (k.Type == "Thrust" || k.Type == "ShipConnector") k.Rank[5] = 0;
            if (only < 0) return;
            for (int n = 0; n < 6; n++) k.Rank[n] = n == only ? 0 : Never;
            k.Gap[only] = gap;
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
                b.Old = true; b.Ghost = false; b.Road = null;
                lo = Vector3I.Min(lo, b.Min); hi = Vector3I.Max(hi, b.Max);
                Vector3I v;
                for (v.X = b.Min.X; v.X <= b.Max.X; v.X++) for (v.Y = b.Min.Y; v.Y <= b.Max.Y; v.Y++) for (v.Z = b.Min.Z; v.Z <= b.Max.Z; v.Z++) _cells[v] = i;
            }
            _shipLo = lo; _shipHi = hi;
            Vector3I s = hi - lo;
            _axis = s.X >= s.Y && s.X >= s.Z ? 0 : s.Y >= s.Z ? 1 : 2;
            _mid = (lo + hi) / 2;
            if (_listAxis >= 0)
            {
                _mid = zero + x * _listMid.X + y * _listMid.Y + z * _listMid.Z;
                Vector3I a = _listAxis == 0 ? x : _listAxis == 1 ? y : z;
                _axis = a.X != 0 ? 0 : a.Y != 0 ? 1 : 2;
            }
            _order = null; _fresh.Clear(); _ghosts.Clear(); _ways.Clear(); _best = null; _wit = 0;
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
            for (int n = Math.Max(BlocksPerRun, _blocks.Count / 12); n > 0 && _scan < _blocks.Count; n--, _scan++)
            {
                var b = _blocks[_scan];
                St was = b.S;
                b.S = Look(b);
                // The welder reaches the neighbours too: armour that turned up while the drone welded may be a bare frame.
                if (_full && was == St.Missing && b.S == St.There && (_t - _weldT < 10 || _weldT >= b.T) && _open.Add(_scan)) Save();
                b.T = _t;
                if (!_full) b.Start = AtStation(b);
                else if (was == St.Missing && b.S != St.Missing) _fresh.Add(_scan);
                else if (was != St.Missing && b.S == St.Missing) NewWays();       // taken away: there may be ways again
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
            if (!_leaveOn) Quiet(b, fat);
            return s.IsFullIntegrity ? St.Done : St.Unfinished;
        }

        void NewWays() { for (int i = 0; i < _blocks.Count; i++) _blocks[i].Old = true; }

        void Forget() { _open.Clear(); _ban.Clear(); NewWays(); Save(); }

        // ---------- switched off while the ship is built ----------

        readonly HashSet<int> _offs = new HashSet<int>();     // block * 2 = switched off here, block * 2 + 1 = its AutoLock too
        bool _leaveOn;                         // the player wants them on: hands off

        // What could catch the drone, burn it or grind it: landing gear, magnetic plates, connectors, thrusters and tools.
        // Not a connector that holds a ship right now. A landing gear lets go: it can only hold the drone or a ship that is in the way.
        void Quiet(Block b, IMyCubeBlock fat)
        {
            var g = fat as IMyLandingGear; var c = fat as IMyShipConnector; var f = fat as IMyFunctionalBlock;
            if (f == null || g == null && c == null && !(fat is IMyThrust) && !(fat is IMyShipToolBase) && !(fat is IMyShipDrill)) return;
            bool auto = g != null && g.AutoLock;
            if (!f.Enabled && !auto || c != null && c.Status == MyShipConnectorStatus.Connected) return;
            int i = _cells[b.Pos];
            bool save = (f.Enabled && _offs.Add(i * 2)) | (auto && _offs.Add(i * 2 + 1));
            if (g != null) { g.AutoLock = false; if (g.IsLocked) g.Unlock(); }
            f.Enabled = false;
            if (save) Save();
        }

        // Command "wlacz": as they were, and no more switching off.
        void GiveBack()
        {
            var left = new List<int>();        // cannot be reached now: they wait for the next "wlacz"
            foreach (int k in _offs)
            {
                var b = _blocks[k / 2];
                var s = _grid != null && _grid.CubeExists(b.Pos) ? _grid.GetCubeBlock(b.Pos) : null;
                var f = s == null ? null : s.FatBlock as IMyFunctionalBlock; var g = f as IMyLandingGear;
                if (f == null || f.BlockDefinition.TypeIdString != "MyObjectBuilder_" + b.K.Type) { left.Add(k); continue; }
                if (k % 2 == 0) f.Enabled = true; else if (g != null) g.AutoLock = true;
            }
            _offs.Clear(); _leaveOn = true;
            for (int i = 0; i < left.Count; i++) _offs.Add(left[i]);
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
            if (_order == null) MakeOrder();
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
                if (d.Item2 == 9) { Forget(); continue; }      // any drone may say it, it asks for no turn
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
                    else if (d.Item2 == 3 && d.Item1 == _job) for (int n = 0; n < 6; n++) if (Dirs[n] == _jobDir) { _ban.Add(d.Item1 * 6 + n); _blocks[d.Item1].Old = true; }
                }
                Save();
            }
        }

        bool Busy { get { return _job >= 0 && _busy == _job && _t - _heardT < 10; } }

        // World matrix of the grid and a text:
        // W1 | blocks missing | all | 1 = finished | why there is no job | cells taken now: min, max | the same with the whole ship
        // | block;cell;side;state;progress;name;components, and ;n;x,y,z = go n * 10 cm deeper once it stands, and keep to that side of the cell | components of the next blocks, one after another
        // | the drone that may build
        void Send()
        {
            // The drone keeps its job as long as it works there.
            if (!Busy)
            {
                _job = _full && (_match || _none) ? _next : -1;
                _jobCell = _nextCell; _jobDir = _nextDir; _jobAside = _nextAside;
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
                if (slim == null) Recipe(sb, b); else Lacks(sb, b, slim);
                int deep = Deep(b, _jobDir);
                if (deep > 0 || _jobAside != Vector3I.Zero) Put(sb.Append(';').Append(deep).Append(';'), _jobAside);
            }
            sb.Append('|');
            int parts = 0;
            // What has been begun, first of all right beside the job: the welder feeds those blocks too, and with parts for the job alone
            // they take them away from it, trip after trip.
            for (int near = 1; near >= 0 && _job >= 0; near--)
                for (int i = 0; i < _todo.Count && parts < 8; i++)
                {
                    int k = _todo[i]; var b = _blocks[k];
                    if (k == _job || !Undone(k) || (near == 1) != (_jobCell + _jobDir).IsInsideInclusiveEnd(b.Min - 1, b.Max + 1)) continue;
                    var slim = b.S == St.Unfinished ? _grid.GetCubeBlock(b.Pos) : null;
                    if (parts++ > 0) sb.Append(';');
                    if (slim == null) Recipe(sb, b); else Lacks(sb, b, slim);
                }
            for (int i = 0; i < _soon.Count && parts < 40; i++)
                if (_soon[i] != _job && _blocks[_soon[i]].S == St.Missing) { if (parts++ > 0) sb.Append(';'); Recipe(sb, _blocks[_soon[i]]); }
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

        // What is missing in it, in the order of the recipe: the drone may have room for a part of them only.
        void Lacks(StringBuilder sb, Block b, IMySlimBlock slim)
        {
            _need.Clear(); slim.GetMissingComponents(_need);
            bool first = true;
            for (int i = 0; i < b.K.Part.Length; i++)
            {
                int n; string c = _parts[b.K.Part[i]];
                if (!_need.TryGetValue(c, out n) || n <= 0) continue;
                sb.Append(first ? "" : ",").Append(c).Append('*').Append(n); first = false; _need.Remove(c);
            }
        }

        // It stands, but there is still something to weld.
        bool Undone(int i) { var s = _blocks[i].S; return s == St.Unfinished || s == St.There && _open.Contains(i); }

        // ---------- what comes next ----------

        // The plan of the list; without one from the axis of the ship outwards; with an old list without the axis in layers from the station.
        // Blocks place themselves beside the one that is welded: far from the axis they are in nobody's way.
        void MakeOrder()
        {
            _startLayer = _shipLo[_axis];
            for (int i = 0; i < _blocks.Count; i++) if (_blocks[i].Start) { _startLayer = _blocks[i].Min[_axis]; break; }
            _order = new int[_blocks.Count];
            var key = new double[_blocks.Count];
            for (int i = 0; i < key.Length; i++)
            {
                var b = _blocks[i];
                int l = Math.Max(Math.Abs(b.Min[_axis] - _startLayer), Math.Abs(b.Max[_axis] - _startLayer)), off = 0;
                for (int k = 0; k < 3; k++) if (k != _axis) off = Math.Max(off, Math.Max(b.Min[k] - _mid[k], _mid[k] - b.Max[k]));
                _order[i] = i;
                key[i] = b.Turn >= 0 ? b.Turn : (_listAxis >= 0 ? off * 1000 : 0) + l + i * 0.0001;
            }
            Array.Sort(key, _order);
        }

        // All the blocks that can be placed now. What has been begun comes first.
        void Sort()
        {
            _todo.Clear(); _soon.Clear(); _try = 0; _nextNoWay = 0; _noWayNew = ""; _canPlace = 0;
            _ways.Clear(); _best = null; _wit = 0; _seen = 0; Ghosts(-1, null);
            for (int n = 0; n < _order.Length; n++) if (Undone(_order[n])) _todo.Add(_order[n]);
            for (int n = 0; n < _order.Length; n++)
            {
                int i = _order[n]; var b = _blocks[i];
                if (b.S == St.Done && _open.Remove(i)) Save();
                if (b.S != St.Missing) continue;
                _soon.Add(i);
                if (_there == 0 && b.Start || Hangs(b)) { _todo.Add(i); _canPlace++; }
            }
        }

        readonly List<Road> _ways = new List<Road>();         // to the block that is looked at, best first
        readonly List<int> _ghosts = new List<int>();         // it and the blocks the welder would place beside it
        int _wit, _seen, _way, _check, _harm;                 // next block to find a way to; blocks compared; way that is tried; next block to check; blocks it walls in
        Road _best; int _bestOf, _bestHarm;

        bool Tired { get { return Runtime.CurrentInstructionCount > StepsPerRun; } }

        // The guard of the ways: every block that is not finished has a way that is known to be free. The next block is the first one
        // that leaves a way to all of them, together with what the welder places beside it. When there is none, the one that walls in the fewest.
        void Pick()
        {
            // Ways that a new block went through.
            for (; _wit < _blocks.Count; _wit++)
            {
                if (Tired) return;
                var b = _blocks[_wit];
                if (!Wanted(_wit)) continue;
                for (int k = 0; k < _fresh.Count && !b.Old; k++) if (_fresh[k] != _wit && b.Road != null && Crosses(b.Road, _blocks[_fresh[k]])) b.Old = true;
                if (b.Old) { b.Road = FindWay(_wit); b.Old = false; }
            }
            _fresh.Clear();
            while (!Tired)
            {
                if (_ways.Count == 0)
                {
                    if (_try >= _todo.Count || _seen >= LookAhead || _best != null && _bestHarm == 0) { Picked(); return; }
                    FindWays(_todo[_try]);
                    if (_ways.Count == 0)
                    {
                        if (++_nextNoWay < 4) _noWayNew += (_nextNoWay > 1 ? ", " : "") + Name(_blocks[_todo[_try]]);
                        _try++;
                        continue;
                    }
                    _seen++; _way = 0; _check = 0; _harm = 0;
                    Ghosts(_todo[_try], _ways[0]);
                }
                // Would it still be possible to get to all the others?
                for (; _check < _blocks.Count && _ghosts.Count > 0 && (_best == null || _harm < _bestHarm); _check++)
                {
                    if (Tired) return;
                    var b = _blocks[_check];
                    if (b.Road == null || _check == _todo[_try] || !Wanted(_check)) continue;
                    bool hit = false;
                    for (int k = 0; k < _ghosts.Count && !hit; k++) hit = _ghosts[k] != _check && Crosses(b.Road, _blocks[_ghosts[k]]);
                    if (hit && FindWay(_check) == null) _harm++;
                }
                if (_best == null || _harm < _bestHarm) { _best = _ways[_way]; _bestOf = _todo[_try]; _bestHarm = _harm; }
                _check = 0; _harm = 0;
                if (_bestHarm > 0 && ++_way < Math.Min(4, _ways.Count)) Ghosts(_todo[_try], _ways[_way]);
                else { Ghosts(-1, null); _ways.Clear(); _try++; }
            }
        }

        void Picked()
        {
            _scan = -1;
            if (_best == null) { _next = -1; _noWay = _nextNoWay; _noWayText = _noWayNew; return; }
            _next = _bestOf; _nextCell = _best.Cell; _nextDir = Dirs[_best.D]; _nextAside = _best.Aside;
            _noWay = 0; _noWayText = "";
        }

        bool Wanted(int i) { return _blocks[i].S == St.Missing || Undone(i); }

        // Take these blocks as standing: the one that is welded and those the welder touches there. -1 = none.
        void Ghosts(int i, Road w)
        {
            for (int k = 0; k < _ghosts.Count; k++) _blocks[_ghosts[k]].Ghost = false;
            _ghosts.Clear();
            if (i < 0) return;
            if (_blocks[i].S == St.Missing) _ghosts.Add(i);
            Touched(i, w.Cell, w.D, true);
            for (int k = 0; k < _ghosts.Count; k++) _blocks[_ghosts[k]].Ghost = true;
        }

        // Missing blocks that have something to hang on, beside the welder and beside the cell it welds: they get placed too.
        int Touched(int i, Vector3I c, int d, bool keep)
        {
            int n = 0, k;
            for (int m = 0; m < 12; m++)
                if (m % 6 / 2 != d / 2 && _cells.TryGetValue((m < 6 ? c + Dirs[d] : c) + Dirs[m % 6], out k) && k != i && _blocks[k].S == St.Missing && Hangs(_blocks[k]))
                {
                    n++;
                    if (keep && !_ghosts.Contains(k)) _ghosts.Add(k);
                }
            return n;
        }

        static bool Crosses(Road w, Block b)
        {
            Vector3I c = w.Cell + Dirs[w.D];
            return c.IsInsideInclusiveEnd(b.Min, b.Max) || b.Min.X <= w.Hi.X && b.Max.X >= w.Lo.X && b.Min.Y <= w.Hi.Y && b.Max.Y >= w.Lo.Y && b.Min.Z <= w.Hi.Z && b.Max.Z >= w.Lo.Z;
        }

        Road FindWay(int i) { return Ways(i, null); }

        // Best a side where the welder touches no other missing block, then one with more room for the drone, then the better side of the block,
        // then away from the axis of the ship.
        void FindWays(int i) { _ways.Clear(); Ways(i, _ways); _ways.Sort((a, b) => a.Cost.CompareTo(b.Cost)); }

        // All the ways for the drone, or without a list to put them in just the first one.
        Road Ways(int i, List<Road> all)
        {
            var b = _blocks[i];
            Vector3I right = Cross(b.Front, b.Up), mid = Middle(b), size = b.Max - b.Min;
            bool strict = b.K.Type != "Drill" && Array.IndexOf(b.K.Rank, Never) >= 0;
            for (int rank = 0; rank < 4; rank++)
                for (int d = 0; d < 6; d++)
                {
                    int s = SideOf(b, right, Dirs[d]), x = d / 2, u = (x + 1) % 3, v = (x + 2) % 3;
                    if (b.K.Rank[s] != rank || _ban.Contains(i * 6 + d)) continue;
                    bool deep = strict || b.K.Gap[s] > Far;
                    Vector3I c = mid; c[x] = (d % 2 == 0 ? b.Max : b.Min)[x];
                    // The middle of a big nozzle is a deep hole.
                    bool nozzle = b.K.Type == "Thrust" && s == 5 && (size[u] + 1) * (size[v] + 1) > 4;
                    for (int far = 0; far < (deep ? 1 : 3); far++)          // the middle first, then round it
                        for (int m = 0; m < 9; m++)
                        {
                            int p = m % 3 - 1, q = m / 3 - 1;
                            if (Math.Abs(p) + Math.Abs(q) != far || far == 0 && nozzle) continue;
                            Vector3I e = c; e[u] += p; e[v] += q;
                            if (e[u] < b.Min[u] || e[u] > b.Max[u] || e[v] < b.Min[v] || e[v] > b.Max[v]) continue;
                            Vector3I aside;
                            int fit = Fit(e, d, deep, out aside);
                            if (fit == 0) continue;
                            var w = new Road { Cell = e, D = d, Aside = aside };
                            Lane(w, fit == 2);
                            if (all == null) return w;
                            double outward = 0;
                            for (int k = 0; k < 3; k++) if (k != _axis) outward += Dirs[d][k] * ((b.Min[k] + b.Max[k]) * 0.5 - _mid[k]);
                            w.Touch = Touched(i, e, d, false);
                            w.Cost = w.Touch * 1e6 + fit * 1e5 + rank * 1e4 - outward * 10 + far;
                            all.Add(w);
                        }
                }
            return null;
        }

        static Vector3I Cross(Vector3I a, Vector3I b) { Vector3I c; Vector3I.Cross(ref a, ref b, out c); return c; }

        // Half of a cell off in a block of even size: the lower one.
        static Vector3I Middle(Block b) { return b.Min + (b.Max - b.Min) / 2; }

        // Side of the block, in the order of Dirs, that looks this way.
        static int SideOf(Block b, Vector3I right, Vector3I way) { return way == b.Front ? 5 : way == -b.Front ? 4 : way == b.Up ? 2 : way == -b.Up ? 3 : way == right ? 0 : 1; }

        // How much deeper the drone has to go, in 10 cm. It starts with the tip of the welder 0.5 m outside (WeldGap of the drone), so 31 puts
        // the tip 2.6 m into the block and 0.8 m from a model that begins 3.4 m deep.
        static int Deep(Block b, Vector3I way)
        {
            int gap = b.K.Gap[SideOf(b, Cross(b.Front, b.Up), way)];
            return gap > Far ? gap - 3 : 0;
        }

        // Cells that have to stay free for this way, up to the end of the whole ship.
        void Lane(Road w, bool hole)
        {
            int x = w.D / 2, sign = w.D % 2 == 0 ? 1 : -1;
            Vector3I a = w.Cell, b = w.Cell;
            for (int k = 0; k < 3; k++) if (k != x) { if (w.Aside[k] <= 0) a[k]--; if (w.Aside[k] >= 0) b[k]++; }
            int from = w.Cell[x] + sign * (hole ? 2 : 1), to = (sign > 0 ? Vector3I.Max(_grid.Max, _shipHi) : Vector3I.Min(_grid.Min, _shipLo))[x] + sign * 2;
            a[x] = Math.Min(from, to); b[x] = Math.Max(from, to);
            w.Lo = a; w.Hi = b;
        }

        // The places round the way, bit 4 = the way itself, that the drone needs when it keeps to one side. The same as FixFree in src/Modules/Service.cs.
        static readonly int[] AsideNeeds = { 0x1B6, 0x0DB, 0x1F8, 0x03F, 0x1B0, 0x0D8, 0x036, 0x01B };
        static readonly int[] AsideR = { 1, -1, 0, 0, 1, -1, 1, -1 }, AsideU = { 0, 0, 1, -1, 1, 1, -1, -1 };

        // Can the drone get to this cell from this side? 0 = no, 1 = room on every side, 2 = the cell is a hole one block deep: only the welder,
        // narrower than a block, goes in; 3 = a wall on one or two sides, it keeps away from it.
        int Fit(Vector3I c, int d, bool deep, out Vector3I aside)
        {
            aside = Vector3I.Zero;
            Vector3I f = Dirs[d], r = Dirs[(d + 2) % 6], u = Dirs[(d + 4) % 6], lo = _grid.Min, hi = _grid.Max;
            if (_ghosts.Count > 0) { lo = Vector3I.Min(lo, _shipLo); hi = Vector3I.Max(hi, _shipHi); }
            lo -= 1; hi += 1;
            int near = 0, high = 0, n = 0;
            for (Vector3I k = c + f; k.IsInsideInclusiveEnd(lo, hi); k += f, n++)
            {
                if (Taken(k)) return 0;
                for (int i = 0; i < 9; i++)
                    if (i != 4 && (high >> i & 1) == 0 && Taken(k + r * (i % 3 - 1) + u * (i / 3 - 1))) { if (n == 0) near |= 1 << i; else high |= 1 << i; }
                // Nothing left to hope for.
                if (high != 0 && (deep || ((near | high) & 0x1B0) != 0 && ((near | high) & 0x0D8) != 0 && ((near | high) & 0x036) != 0 && ((near | high) & 0x01B) != 0)) return 0;
            }
            if ((near | high) == 0) return 1;
            if (high == 0) return 2;
            for (int i = 0; i < 8; i++) if (((near | high) & AsideNeeds[i]) == 0) { aside = r * AsideR[i] + u * AsideU[i]; return 3; }
            return 0;
        }

        bool Taken(Vector3I c)
        {
            int k;
            return _grid.CubeExists(c) || _ghosts.Count > 0 && _cells.TryGetValue(c, out k) && _blocks[k].Ghost;
        }

        bool Hangs(Block b)
        {
            for (int j = 0; j < b.Near.Length; j++) { var s = _blocks[b.Near[j]].S; if (s != St.Missing && s != St.Wrong) return true; }
            return false;
        }

        // ---------- screen ----------

        string Name(Block b) { return b.K.Sub.Length > 0 ? b.K.Sub : b.K.Type; }

        void Show()
        {
            var sb = new StringBuilder("STACJA BUDOWY");
            if (_name.Length > 0) sb.Append(": ").Append(_name);
            sb.Append('\n');
            if (_says.Count > 0) sb.Append("Komenda ").Append(_says[0]).Append(" czeka na koniec czytania listy\n");
            if (_giveBack) sb.Append("Komenda wlacz czeka na projektor\n");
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
                if (_offs.Count > 0)
                {
                    int off = 0; foreach (int k in _offs) if (k % 2 == 0) off++;
                    sb.Append("\nWylaczone na czas budowy: ").Append(off).Append(", komenda wlacz");
                }
                if (_noWay > 0) sb.Append("\nBEZ DOJSCIA DLA DRONA: ").Append(_noWay).Append(" (").Append(_noWayText).Append(')');
                if (there < _blocks.Count) sb.Append("\nDo postawienia teraz: ").Append(_canPlace).Append(" (projektor: ").Append(_proj.BuildableBlocksCount).Append(')');
            }
            string t = sb.ToString();
            _panel = t + "\n\n" + LoadText();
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
