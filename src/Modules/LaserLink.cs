using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // LaserLink: one ship and the base keep a laser link, whichever way the ship turns. Needs Net.cs. See docs/laser-protocol.md.
        // The radio is needed once, near the base: there the two tell each other where their laser antennas are. After that
        // they say it over the laser, so a broken link is aimed anew at where the other side is now.
        // Only the ship aims; the antenna of the base turns by itself. With two antennas on each side and both pairs in sight
        // there are two links, so a turn of the ship leaves no gap for a player who flies it from the base.
        // Host: _llBase = true on the base, _netOn += LaserHear once, LaserSetup(blocks) after every look for blocks,
        // LaserTick(velocity) in every run. The ship tells of an enemy with LaserFoe. The state: _llUp, LaserText().
        // =====================================================================

        // ------- CONFIG -------
        const double LaserSay = 3;                 // s between two reports of the own place
        const double LaserAsk = 5;                 // s between two calls of a ship that has no base yet (radio)
        const double LaserTry = 20;                // s for one try of an antenna; then it is aimed again
        const double LaserLose = 120;              // s without a word from its ship: the base takes another one
        const double LaserFace = -0.2;             // an antenna tries only when the other side is higher than this over its floor
                                                   // (sine of the angle; the game does not tell the limits of the head)
        static readonly bool LaserTwo = true;      // the second pair of antennas links too when it can: no gap when the ship turns.
                                                   // It costs the power of a second laser, also while it only searches
        const double LaserApart = 12;              // m: two antennas of one grid nearer than that: one link only. The game takes
                                                   // any antenna within 10 m of the point it is aimed at (not in the API)
        const double LaserSpare = 0.2, LaserPad = 500; // the range of every antenna follows the distance: this part more and these m more.
                                                   // A long range costs much power
        const double LaserDrift = 100;             // m/s: without a word from the other side the range grows this fast, so a ship
                                                   // that flew on is still in it when it aims again
        const double LaserMax = 0;                 // m: the range never goes over this, 0 = as far as the block can
        const double LaserFoeSec = 5;              // s at least between two reports of the same enemy
        const double LaserFoeOld = 120;            // s: an enemy seen without a link is told when the link is back, if not older
        const string LaserFoeChannel = "PaoloDrone.foe";   // the base passes the enemy on to its drones (CallChannel of AssaultDrone), "" = no
        // ----------------------

        class LlAnt { public IMyLaserAntenna B; public double T = -1e9, Score; public int N; }   // N: tries without a link, picks the antenna of the base
        readonly List<LlAnt> _llAnt = new List<LlAnt>();
        readonly List<Vector3D> _llAt = new List<Vector3D>();      // the antennas of the other side, where they were at _llGot
        readonly Dictionary<long, double> _llTold = new Dictionary<long, double>();
        readonly Dictionary<long, string> _llWait = new Dictionary<long, string>();     // enemies seen while there was no way to tell, newest report of each
        readonly Dictionary<long, double> _llWaitT = new Dictionary<long, double>();
        readonly List<int> _llPick = new List<int>();
        readonly List<long> _llIds = new List<long>();
        bool _llBase, _llUp;                       // this is the base; a laser is connected
        long _llPeer;                              // the other side, 0 = none
        int _llOn, _llMine, _llFoeN;               // connected antennas of the other side and of this one, one bit each
        Vector3D _llVel, _llFoeAt;
        double _llGot = -1e9, _llRunT, _llSayT = -1e9, _llTryT = -1e9, _llUpT, _llBusyT = -1e9, _llFoeT = -1e9;
        string _llFoeName = "", _llNote = "";
        Action<Vector3D, Vector3D, string> _llOnFoe = null;   // on the base: place, velocity and name of an enemy a ship has seen

        void LaserSetup(List<IMyTerminalBlock> blocks)
        {
            var old = new List<LlAnt>(_llAnt);
            _llAnt.Clear();
            for (int i = 0; i < blocks.Count && _llAnt.Count < 4; i++)
            {
                var a = blocks[i] as IMyLaserAntenna;
                if (a == null || !a.IsSameConstructAs(Me) || a.CustomName.Contains("Ignore")) continue;
                var e = old.Find(o => o.B == a);
                _llAnt.Add(e ?? new LlAnt { B = a });
            }
        }

        void LaserTick(Vector3D vel)
        {
            if (_netT - _llRunT < 1) return;
            _llRunT = _netT;
            _llMine = 0;
            for (int i = 0; i < _llAnt.Count; i++)
                if (_llAnt[i].B.IsWorking && _llAnt[i].B.Status == MyLaserAntennaStatus.Connected) { _llMine |= 1 << i; _llAnt[i].N = 0; }
            _llUp = _llMine != 0;
            if (_llUp) _llUpT = _netT;
            // The base keeps the last place of a ship it gave up: the range goes on growing for it.
            if (_llBase && _llPeer != 0 && _netT - _llGot > LaserLose) _llPeer = 0;
            LaserReach();

            // Where this side is. The ship says it to its base; without a base, or out of reach, to everybody (radio).
            // A side without a laser antenna says nothing: it would only keep the place of a ship that has one.
            if (_llAnt.Count > 0 && _netT - _llSayT >= (_llPeer != 0 && _netT - _llGot < 3 * LaserSay ? LaserSay : LaserAsk) && (_llPeer != 0 || !_llBase))
            {
                _llSayT = _netT;
                string t = "n=" + _llAnt.Count + ";on=" + _llMine + ";" + NetPut("v", vel);
                for (int i = 0; i < _llAnt.Count; i++) t += NetPut("p" + i, _llAnt[i].B.GetPosition());
                if ((_llPeer == 0 || !NetSend(_llPeer, "LASER", t)) && !_llBase) NetSend(0, "LASER", t);
            }
            if (_llTold.Count > 50) LaserOld(_llTold, LaserFoeSec);
            // An enemy seen while there was no way to tell: one in a run.
            if (_llWait.Count > 0)
            {
                LaserOld(_llWaitT, LaserFoeOld);
                for (int i = 0; i < _llIds.Count; i++) _llWait.Remove(_llIds[i]);
                long id = 0;
                foreach (var k in _llWait.Keys) { id = k; break; }
                if (id != 0 && _llPeer != 0 && NetSend(_llPeer, "WROG", _llWait[id] + NetPut("wiek", _netT - _llWaitT[id]))) { _llWait.Remove(id); _llWaitT.Remove(id); }
            }

            if (!_llBase) LaserAim();
        }

        // Takes out what is older than that; _llIds tells which ones.
        void LaserOld(Dictionary<long, double> t, double sec)
        {
            _llIds.Clear();
            foreach (var p in t) if (_netT - p.Value > sec) _llIds.Add(p.Key);
            for (int i = 0; i < _llIds.Count; i++) t.Remove(_llIds[i]);
        }

        // As far as the other side is, and a bit more. 5 % of play: the game is not told a new range in every run.
        void LaserReach()
        {
            if (_llAt.Count == 0) return;
            double age = _netT - _llGot;
            for (int i = 0; i < _llAnt.Count; i++)
            {
                var b = _llAnt[i].B;
                double far = 0;
                for (int j = 0; j < _llAt.Count; j++) far = Math.Max(far, Vector3D.Distance(_llAt[j] + _llVel * age, b.GetPosition()));
                double want = far * (1 + LaserSpare) + LaserPad + (age > 3 * LaserSay ? LaserDrift * age : 0);
                want = Math.Min(want, LaserMax > 0 ? LaserMax : 1e9);
                if (Math.Abs(want - b.Range) > 0.05 * want || LaserMax > 0 && b.Range > LaserMax) b.Range = (float)want;
            }
        }

        // The ship: one antenna at a time is aimed at where an antenna of the base is now.
        void LaserAim()
        {
            _llNote = "";
            if (_llPeer == 0 || _llAt.Count == 0 || _netT - _llTryT < LaserTry) return;
            double age = _netT - _llGot;
            Vector3D mid = Vector3D.Zero;
            for (int j = 0; j < _llAt.Count; j++) mid += (_llAt[j] + _llVel * age) / _llAt.Count;
            // No link for long: every antenna gets its turn, whatever side it is on.
            bool any = !_llUp && _netT - _llUpT > 3 * LaserTry;
            LlAnt best = null;
            for (int i = 0; i < _llAnt.Count; i++)
            {
                var a = _llAnt[i];
                if (!a.B.IsWorking || (_llMine & 1 << i) != 0) continue;
                a.Score = Vector3D.Normalize(mid - a.B.GetPosition()).Dot(a.B.WorldMatrix.Up);
                if (a.Score < LaserFace && !any) continue;
                // The one that waited longest, then the one that faces the base best.
                if (best == null || a.T < best.T - 1 || a.T < best.T + 1 && a.Score > best.Score) best = a;
            }
            if (best == null) return;
            // The second pair: only an antenna of the base that is free. Not when the game could take the wrong one.
            if (_llUp && (!LaserTwo || age > 3 * LaserSay || _llOn == 0 || LaserNear())) return;
            _llPick.Clear();
            for (int j = 0; j < _llAt.Count; j++) if (!_llUp || (_llOn & 1 << j) == 0) _llPick.Add(j);
            if (_llPick.Count == 0) return;
            // The nearest one first; after a try that gave no link the next one, so a hidden antenna of the base does not stop the rest.
            Vector3D from = best.B.GetPosition();
            _llPick.Sort((x, y) => Vector3D.DistanceSquared(_llAt[x], from).CompareTo(Vector3D.DistanceSquared(_llAt[y], from)));
            int to = _llPick[best.N++ % _llPick.Count];
            Vector3D p = _llAt[to] + _llVel * age;
            double far = Vector3D.Distance(p, best.B.GetPosition());
            // The block or LaserMax does not let it reach that far.
            // Its turn is over all the same: the next run takes another antenna or another place.
            best.T = _netT;
            if (best.B.Range < far) { _llNote = "za daleko dla anteny " + best.B.CustomName + ": " + (far / 1000).ToString("0.0") + " km"; return; }
            _llTryT = _netT;
            // A permanent link is never found again by its place once it is lost.
            if (best.B.IsPermanent) best.B.IsPermanent = false;
            best.B.SetTargetCoords("GPS:LL:" + p.X.ToString("0.##", NetAny) + ":" + p.Y.ToString("0.##", NetAny) + ":" + p.Z.ToString("0.##", NetAny) + ":");
            best.B.Connect();
        }

        // Two antennas of one side so near to each other that the game could link the wrong one.
        bool LaserNear()
        {
            for (int i = 0; i < _llAt.Count; i++)
                for (int j = i + 1; j < _llAt.Count; j++) if (Vector3D.Distance(_llAt[i], _llAt[j]) < LaserApart) return true;
            for (int i = 0; i < _llAnt.Count; i++)
                for (int j = i + 1; j < _llAnt.Count; j++) if (Vector3D.Distance(_llAnt[i].B.GetPosition(), _llAnt[j].B.GetPosition()) < LaserApart) return true;
            return false;
        }

        void LaserHear(NetMsg m)
        {
            if (m.Kind == "WROG")
            {
                Vector3D at, v;
                if (!_llBase || !LaserVec(m.Get("poz"), out at)) return;
                LaserVec(m.Get("v"), out v);
                double age = Math.Max(0, m.Num("wiek", 0));
                _llFoeAt = at + v * age; _llFoeT = _netT - age; _llFoeName = m.Get("nazwa"); _llFoeN++;
                if (LaserFoeChannel.Length > 0) IGC.SendBroadcastMessage(LaserFoeChannel, new MyTuple<Vector3D, double>(_llFoeAt, 0));
                if (_llOnFoe != null) _llOnFoe(_llFoeAt, v, _llFoeName);
                return;
            }
            if (m.Kind != "LASER" || _llAnt.Count == 0) return;
            bool other = _llPeer != 0 && m.From != _llPeer;
            if (_llBase)
            {
                // The ship gives the link up (it has docked, or its pilot said so): the next one does not wait for LaserLose.
                if (m.Get("koniec") == "1") { if (!other) _llPeer = 0; return; }
                // One ship at a time.
                if (other && _netT - _llGot <= LaserLose) { NetSend(m.From, "LASER", "zajety=1"); return; }
            }
            else
            {
                // Ships do not answer each other. A base that has another ship: this one asks on.
                if (m.All) return;
                if (m.Get("zajety") == "1") { if (!other) { _llPeer = 0; _llAt.Clear(); _llBusyT = _netT; } return; }
                if (other && _netT - _llGot <= LaserLose) return;
            }
            int n = (int)m.Num("n", 0);
            if (n < 1 || n > 4) return;
            var at2 = new List<Vector3D>();
            for (int i = 0; i < n; i++) { Vector3D p; if (!LaserVec(m.Get("p" + i), out p)) return; at2.Add(p); }
            if (m.From != _llPeer) _llSayT = -1e9;     // the answer goes out at once
            _llPeer = m.From; _llGot = _netT; _llOn = (int)m.Num("on", 0);
            LaserVec(m.Get("v"), out _llVel);
            _llAt.Clear(); _llAt.AddRange(at2);
        }

        // The ship: an enemy it sees. The base hears of it over the laser, or by radio when it is in reach.
        void LaserFoe(long id, Vector3D at, Vector3D vel, string name)
        {
            double t;
            if (_llBase || _llTold.TryGetValue(id, out t) && _netT - t < LaserFoeSec) return;
            _llTold[id] = _netT; _llFoeN++; _llFoeT = _netT; _llFoeName = name ?? "";
            string text = "id=" + id + ";" + NetPut("poz", at) + NetPut("v", vel) + "nazwa=" + _llFoeName.Replace(';', ' ').Replace('=', ' ') + ";";
            if (_llPeer != 0 && NetSend(_llPeer, "WROG", text)) { _llWait.Remove(id); _llWaitT.Remove(id); return; }
            // Full: the oldest one makes room for a new enemy.
            if (_llWait.Count >= 50 && !_llWait.ContainsKey(id))
            {
                long drop = 0; double least = double.MaxValue;
                foreach (var p in _llWaitT) if (p.Value < least) { least = p.Value; drop = p.Key; }
                _llWait.Remove(drop); _llWaitT.Remove(drop);
            }
            _llWait[id] = text; _llWaitT[id] = _netT;
        }

        static bool LaserVec(string s, out Vector3D v)
        {
            v = Vector3D.Zero;
            var f = (s ?? "").Split(',');
            double x, y, z;
            if (f.Length != 3 || !NetNum(f[0], out x) || !NetNum(f[1], out y) || !NetNum(f[2], out z)) return false;
            v = new Vector3D(x, y, z);
            return true;
        }

        string LaserText()
        {
            int n = _llAnt.Count, up = 0;
            for (int i = 0; i < n; i++) if ((_llMine & 1 << i) != 0) up++;
            string t = "LASER " + (_llBase ? "baza" : "statek") + ": ";
            if (n == 0) return t + "brak anten laserowych";
            double age = _netT - _llGot;
            if (_llPeer == 0) t += _llBase ? "wolna, czekam na statek" : _netT - _llBusyT < 2 * LaserAsk ? "baza zajeta innym statkiem" : "szukam bazy przez radio";
            else
            {
                t += up > 0 ? "lacze " + up + "/" + n : "BRAK LACZA";
                if (_llAt.Count > 0 && n > 0) t += ", zasieg " + (_llAnt[0].B.Range / 1000).ToString("0.0") + " km";
                if (_llAt.Count > 0) t += ", dystans " + (Vector3D.Distance(_llAt[0] + _llVel * age, Me.GetPosition()) / 1000).ToString("0.0") + " km";
                if (age > 3 * LaserSay) t += ", cisza " + age.ToString("0") + " s";
                if (up == 0 && !_llBase) t += _netT - _llTryT < LaserTry ? "\ncelowanie w baze" : "\nczekam na antene od strony bazy";
            }
            if (_llNote.Length > 0) t += "\n" + _llNote;
            if (_llFoeN > 0)
            {
                t += "\nWrog: " + (_llFoeName.Length > 0 ? _llFoeName : "?") + ", " + (_netT - _llFoeT).ToString("0") + " s temu";
                t += _llBase ? ", przekazany dronom" : _llWait.Count > 0 ? ", czeka na lacze" : ", zgloszony";
            }
            return t;
        }

        //Copy to here
    }
}
