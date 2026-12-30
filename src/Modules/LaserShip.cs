using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // LaserShip: the ship end of the laser link to the base, and only that. Needs Net.cs. It speaks to a base with LaserLink.cs
        // (docs/laser-protocol.md) and gives the host the same names, so a ship swaps one file for the other. Never join both.
        // Two links when there are two antennas on each side: when one goes out of reach or is hidden, the other keeps the way open.
        // Simpler than LaserLink.cs: the antennas of the ship take turns, whichever way they face; an enemy seen while there is no
        // way to tell the base is not told later.
        // Host: _netOn += LaserHear once, LaserSetup(blocks) after every look for blocks, LaserTick(velocity) in every run,
        // LaserFoe for an enemy, LaserFree(true) to give the link back (docked), false = as before. The state: LaserOn (a link to a base that talks), LaserText(). _llUp alone says only that some
        // antenna is connected, maybe one the player has linked to another station.
        // =====================================================================

        // ------- CONFIG -------
        const double LaserSay = 3;                 // s between two reports of the own place
        const double LaserAsk = 5;                 // s between two calls while there is no base, or no word from her (radio)
        const double LaserTry = 20;                // s for one try of an antenna; then the next one
        const double LaserLose = 120;              // s without a word from the base: another one may answer
        static readonly bool LaserTwo = true;      // a second link, for when the first one breaks. It costs the power of a second laser, also while it only searches
        const double LaserApart = 12;              // m: two antennas of one grid nearer than that: one link only. The game takes any antenna within
                                                   // 10 m of the point it is aimed at (not in the API)
        const double LaserSpare = 0.2, LaserPad = 500; // the range of every antenna follows the distance: this part more and these m more.
                                                   // A long range costs much power
        const double LaserDrift = 100;             // m/s: without a word from the base the range grows this fast, for LaserLose at most
        const double LaserMax = 0;                 // m: the range never goes over this, 0 = as far as the block can
        const double LaserFoeSec = 5;              // s at least between two reports of the same enemy
        // ----------------------

        readonly List<IMyLaserAntenna> _llAnt = new List<IMyLaserAntenna>();
        readonly List<Vector3D> _llAt = new List<Vector3D>();      // the antennas of the base, where they were at _llGot
        readonly Dictionary<long, double> _llTold = new Dictionary<long, double>();
        bool _llUp;                                // a laser is connected, to whomever
        long _llPeer;                              // the base, 0 = none
        int _llOn;                                 // the antennas of the base that are connected, one bit each, by her last word during this link
        int _llTurn, _llLast, _llLinks;            // tries so far: tells the antenna, and which one of the base; the antenna linked last; how many are connected
        readonly float[] _llTook = new float[4];   // of each antenna: its range, when that is the most it takes; -1 = it took what it was told
        Vector3D _llVel;
        double _llGot = -1e9, _llRunT, _llSayT = -1e9, _llTryT = -1e9;

        bool _llNot;                               // the base says that none of her antennas is connected: the link here is to somebody else
        double _llUpT;                             // since when a laser is connected

        // Connected, and the base spoke a moment ago: only then messages go over the laser.
        bool LaserOn { get { return _llUp && !_llNot && _llPeer != 0 && _netT - _llGot < 3 * LaserSay; } }

        bool _llFree, _llBye;                      // released by the host; the base is still to be told
        double _llFreeT;

        // The base has room for one ship: who does not need the link gives it back. It may be called in every run.
        void LaserFree(bool on)
        {
            if (on == _llFree) return;
            _llFree = on; _llFreeT = _netT; _llRunT = -1e9;     // LaserTick acts on it in this run
            if (on) { _llBye = _llPeer != 0; _llUp = _llNot = false; _llOn = _llLinks = 0; return; }
            // Asks at once. Where the base was is old: 3 s for her answer before an antenna is aimed.
            _llSayT = -1e9; _llTryT = _netT - LaserTry + 3;
        }

        void LaserSetup(List<IMyTerminalBlock> blocks)
        {
            _llAnt.Clear();
            for (int i = 0; i < 4; i++) _llTook[i] = -1;
            for (int i = 0; i < blocks.Count && _llAnt.Count < 4; i++)
            {
                var a = blocks[i] as IMyLaserAntenna;
                if (a != null && a.IsSameConstructAs(Me) && !a.CustomName.Contains("Ignore")) _llAnt.Add(a);
            }
        }

        void LaserTick(Vector3D vel)
        {
            if (_netT - _llRunT < 1) return;
            _llRunT = _netT;
            if (_llFree)
            {
                // The word first, the links a run later: it may go over them. Not one with places in it, that would take the base again.
                if (_llBye) { _llBye = !NetSend(_llPeer, "LASER", "koniec=1"); if (_netT - _llFreeT < 5) return; }
                // The API cannot end a link: the button Idle of the terminal does. For a few seconds only, then the antennas are the player's.
                if (_netT - _llFreeT < 10)
                    for (int i = 0; i < _llAnt.Count; i++)
                    {
                        var idle = _llAnt[i].IsWorking && _llAnt[i].Status != MyLaserAntennaStatus.Idle ? _llAnt[i].GetActionWithName("Idle") : null;
                        if (idle != null) idle.Apply(_llAnt[i]);
                    }
                return;
            }
            // One on a piece shot off may still be linked to the base: that is no link of this ship.
            _llAnt.RemoveAll(x => x.Closed || !x.IsSameConstructAs(Me));
            double age = _netT - _llGot;
            int on = 0;
            bool good = LaserOn;
            _llLinks = 0;
            for (int i = 0; i < _llAnt.Count; i++)
            {
                var b = _llAnt[i];
                if (b.IsWorking && b.Status == MyLaserAntennaStatus.Connected) { on |= 1 << i; _llLinks++; if (good) _llLast = i; }
                if (_llAt.Count == 0) continue;
                // As far as the base is, and a bit more. 5 % of play: the game is not told a new range in every run.
                double want = 0;
                for (int j = 0; j < _llAt.Count; j++) want = Math.Max(want, Vector3D.Distance(_llAt[j] + _llVel * Math.Min(age, LaserLose), b.GetPosition()));
                want = Math.Min(want * (1 + LaserSpare) + LaserPad + (age > 3 * LaserSay ? LaserDrift * Math.Min(age, LaserLose) : 0), LaserMax > 0 ? LaserMax : 1e9);
                // A block that took less than it was told is not told more again.
                if (Math.Abs(want - b.Range) <= 0.05 * want || want > b.Range && b.Range == _llTook[i]) continue;
                b.Range = (float)want;
                _llTook[i] = b.Range < 0.95 * want ? b.Range : -1;
            }
            if (on != 0 && !_llUp) _llUpT = _netT;
            // After a break the one that had the link tries first, at the nearest antenna of the base.
            if (on == 0 && _llUp) _llTurn = _llLast;
            _llUp = on != 0;
            if (!_llUp) { _llNot = false; _llOn = 0; }
            if (_llAnt.Count == 0) return;

            // Where this ship is: to its base; without one, or out of reach, to everybody (radio).
            if (_netT - _llSayT >= (_llPeer != 0 && age < 3 * LaserSay ? LaserSay : LaserAsk))
            {
                _llSayT = _netT;
                string t = "n=" + _llAnt.Count + ";on=" + on + ";" + NetPut("v", vel);
                for (int i = 0; i < _llAnt.Count; i++) t += NetPut("p" + i, _llAnt[i].GetPosition());
                if (_llPeer == 0 || !NetSend(_llPeer, "LASER", t)) NetSend(0, "LASER", t);
            }

            // One antenna at a time is aimed at where the base is now. When all have had their turn, at her next antenna.
            if (_llAt.Count == 0 || _netT - _llTryT < LaserTry) return;
            // Linked to her already: the second link, only between free antennas, by fresh news, and not when the game could take the wrong one.
            // A link she does not know of is to somebody else: she is looked for as without one.
            if (_llOn != 0 && (!LaserTwo || age > 3 * LaserSay || LaserNear())) return;
            var free = new List<Vector3D>();
            for (int j = 0; j < _llAt.Count; j++) if ((_llOn >> j & 1) == 0) free.Add(_llAt[j]);
            if (free.Count == 0) return;
            int k = _llTurn % _llAnt.Count, to = _llTurn / _llAnt.Count % free.Count;
            _llTurn++;
            var a = _llAnt[k];
            // A connected one is never cut: it may be the player's link, or the base is only silent for a while. The next one in the next run.
            if (!a.IsWorking || (on >> k & 1) != 0) return;
            Vector3D move = _llVel * age, from = a.GetPosition() - move;
            free.Sort((x, y) => Vector3D.DistanceSquared(x, from).CompareTo(Vector3D.DistanceSquared(y, from)));
            Vector3D p = free[to] + move;
            // The block or LaserMax does not let it reach that far: the next one in the next run.
            if (a.Range < Vector3D.Distance(free[to], from)) return;
            _llTryT = _netT;
            // A permanent link is never found again by its place once it is lost.
            if (a.IsPermanent) a.IsPermanent = false;
            a.SetTargetCoords("GPS:LL:" + p.X.ToString("0.##", NetAny) + ":" + p.Y.ToString("0.##", NetAny) + ":" + p.Z.ToString("0.##", NetAny) + ":");
            a.Connect();
        }

        // Two antennas of one side so near to each other that the game could link the wrong one.
        bool LaserNear()
        {
            for (int i = 0; i < _llAt.Count; i++) for (int j = 0; j < i; j++) if (Vector3D.Distance(_llAt[i], _llAt[j]) < LaserApart) return true;
            for (int i = 0; i < _llAnt.Count; i++) for (int j = 0; j < i; j++) if (Vector3D.Distance(_llAnt[i].GetPosition(), _llAnt[j].GetPosition()) < LaserApart) return true;
            return false;
        }

        void LaserHear(NetMsg m)
        {
            // Ships do not answer each other: only the base says it to one.
            if (m.Kind != "LASER" || m.All || _llFree || _llAnt.Count == 0) return;
            bool other = _llPeer != 0 && m.From != _llPeer;
            // She has another ship: this one asks on.
            if (m.Get("zajety") == "1") { if (!other) { _llPeer = 0; _llAt.Clear(); } return; }
            if (other && _netT - _llGot <= LaserLose) return;
            int n = (int)m.Num("n", 0);
            if (n < 1 || n > 4) return;
            var at = new List<Vector3D>();
            for (int i = 0; i < n; i++) { Vector3D p; if (!LaserVec(m.Get("p" + i), out p)) return; at.Add(p); }
            if (m.From != _llPeer) _llSayT = -1e9;     // the answer goes out at once
            _llPeer = m.From; _llGot = _netT;
            // Her word may come by radio, beside a link the player has made to another station. In the first moment she does not know of the link yet.
            _llOn = (int)m.Num("on", 0);
            _llNot = _llUp && _netT - _llUpT > 2 && _llOn == 0;
            LaserVec(m.Get("v"), out _llVel);
            _llAt.Clear(); _llAt.AddRange(at);
        }

        // An enemy the ship sees. The base hears of it over the laser, or by radio when she is in reach; otherwise it is not told.
        void LaserFoe(long id, Vector3D at, Vector3D vel, string name)
        {
            double t;
            if (_llPeer == 0 || _llTold.TryGetValue(id, out t) && _netT - t < LaserFoeSec) return;
            if (_llTold.Count > 50) _llTold.Clear();
            if (NetSend(_llPeer, "WROG", "id=" + id + ";" + NetPut("poz", at) + NetPut("v", vel) + "nazwa=" + (name ?? "").Replace(';', ' ').Replace('=', ' ') + ";")) _llTold[id] = _netT;
        }

        static bool LaserVec(string s, out Vector3D v)
        {
            v = Vector3D.Zero;
            var f = s.Split(',');
            double x, y, z;
            if (f.Length != 3 || !NetNum(f[0], out x) || !NetNum(f[1], out y) || !NetNum(f[2], out z)) return false;
            v = new Vector3D(x, y, z);
            return true;
        }

        string LaserText() { return "LASER: " + (_llAnt.Count == 0 ? "brak anten" : _llFree ? "zwolniony" : LaserOn ? "lacze " + _llLinks + "/" + _llAnt.Count : _llPeer == 0 ? "szukam bazy" : "celuje"); }

        //Copy to here
    }
}
