using System;
using System.Collections.Generic;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // NetWork: a drone answers ships that ask for a repair and works for one of them at a time. Needs Net.cs.
        // Host: WorkRange (m from the drone's base, farther ships are not helped), _netOn += WorkHear once, WorkTick in every run. Its ship: _nwFor, 0 = none. WorkEnd when it is done or gives up.
        // =====================================================================

        const double WorkFresh = 25, WorkSilent = 60;  // s a call counts; s without a word from its ship until the drone is free again
        class NetCall { public Vector3D At; public double R, T, Heard, Mute; public int Blocks, Tries; }
        readonly Dictionary<long, NetCall> _nwCalls = new Dictionary<long, NetCall>();
        long _nwFor, _nwBase, _nwOld;              // _nwOld: the block that spoke for the same ship before
        bool _nwDuty, _nwFree;                     // on duty; could come now
        bool _nwGuests = false;                            // helps other ships too, not only its base
        Func<Vector3D, double, string> _nwNo;      // why it cannot go to a ship of this radius there, "" = it can; null = anywhere
        string _nwWhy = ""; double _nwWhyT = -1e9; // what it answered last to a ship it cannot go to
        double _nwBusy;                            // m added to its distance: one with nothing to do is better
        double _nwHeard, _nwSaid;
        Vector3D _nwAt, _nwHome;
        bool _nwBaseAsks { get { NetCall c; return _nwFor != 0 && _nwFor != _nwBase && _nwCalls.TryGetValue(_nwBase, out c) && _netT - c.T < WorkFresh; } }   // its own base comes first: finish the block, then WorkEnd

        // duty: it works for ships; free: it could come now. base0: programmable block of its base; at, home: where the drone and its base are.
        // far: its ship cannot be heard yet, the silence does not count.
        void WorkTick(bool duty, bool free, long base0, Vector3D at, Vector3D home, bool far = false)
        {
            _nwDuty = duty; _nwFree = free; _nwBase = base0; _nwAt = at; _nwHome = home;
            if (_nwFor == 0) return;
            if (!duty) { WorkEnd("koniec dyzuru"); return; }
            if (far) _nwHeard = _netT;
            if (_netT - _nwHeard > WorkSilent) { WorkEnd("nie slysze statku"); return; }
            if (_netT - _nwSaid >= 5) WorkSay();
        }

        void WorkSay() { _nwSaid = _netT; NetSend(_nwFor, "LECE"); }

        void WorkEnd(string why)
        {
            if (_nwFor == 0) return;
            NetSend(_nwFor, "KONIEC", "powod=" + why);
            _nwCalls.Remove(_nwFor); _nwFor = 0;
        }

        // The base first, then the nearest one.
        double WorkRank(long id, NetCall c) { return id == _nwBase ? -1 : Vector3D.Distance(c.At, _nwAt); }

        void WorkHear(NetMsg m)
        {
            NetCall c;
            _nwCalls.TryGetValue(m.From, out c);
            if (m.Kind == "NAPRAWA")
            {
                Vector3D at;
                if (!_nwDuty || !_nwGuests && m.From != _nwBase || !WorkVec(m.Get("poz"), out at)) return;
                // The ship is told why, otherwise it would wait for nothing.
                double far = Vector3D.Distance(at, _nwHome);
                // On its way to that ship already: the question does not come up again.
                bool heir = WorkHeir(m.From, at);
                string no = m.From == _nwBase || m.From == _nwFor || heir ? "" : far > WorkRange ? "za daleko od bazy drona, podlec " + Math.Ceiling(far - WorkRange) + " m" : _nwNo != null ? _nwNo(at, m.Num("promien", 50)) : "";
                if (no.Length > 0) { _nwWhy = no; _nwWhyT = _netT; NetSend(m.From, "NIE", "powod=" + no); return; }
                if (c == null)
                {
                    if (_nwCalls.Count > 20) WorkForget();
                    if (_nwCalls.Count > 20) return;
                    _nwCalls[m.From] = c = new NetCall { Mute = -1e9 };
                }
                // It has a drone and only wants to know the others, or has only blocks for the drone of another owner: that does not count as a ship that waits.
                long whose = m.Id("dla");
                bool has = m.Get("ma") == "1" || whose != 0 && whose != Me.OwnerId;
                c.At = at; c.Heard = _netT; c.T = has ? -1e9 : _netT; c.R = m.Num("promien", 50); c.Blocks = (int)m.Num("bloki", 0);
                bool ready = _nwFor == 0 && _nwFree || heir && !has;
                foreach (var o in _nwCalls)
                    if (o.Value != c && _netT - o.Value.T < WorkFresh && _netT >= o.Value.Mute && WorkRank(o.Key, o.Value) < WorkRank(m.From, c)) ready = false;
                // It takes others: for a while that ship does not stand in the way of the rest.
                if (ready && !has && _netT >= c.Mute && ++c.Tries > 3) { c.Tries = 0; c.Mute = _netT + 60; }
                // Whose it is: a ship gives its blocks to the drone of their owner.
                NetSend(m.From, "MOGE", NetPut("daleko", Vector3D.Distance(at, _nwAt) + _nwBusy) + "wlasciciel=" + Me.OwnerId + ";gotowy=" + (ready ? 1 : 0) + ";port=1");
            }
            else if (m.All) return;
            else if (m.Kind == "BIERZ")
            {
                if (m.From == _nwFor) { _nwHeard = _netT; return; }
                if (c == null || !(_nwFor == 0 && _nwFree || WorkHeir(m.From, c.At))) { NetSend(m.From, "KONIEC", "powod=zajety"); return; }
                _nwOld = _nwFor; _nwCalls.Remove(_nwFor);
                _nwFor = m.From; _nwHeard = _netT; c.Tries = 0;
                WorkSay();
            }
            else if (m.Kind == "KONIEC" && m.From == _nwFor) { _nwCalls.Remove(_nwFor); _nwFor = 0; }
        }

        // The ship it works for is silent and another programmable block calls from the same place: that ship has lost the first one.
        bool WorkHeir(long id, Vector3D at)
        {
            NetCall mine;
            return _nwFor != 0 && _nwFor != _nwBase && id != _nwFor && _netT - _nwHeard > 10 && _nwCalls.TryGetValue(_nwFor, out mine) && Vector3D.Distance(at, mine.At) < mine.R;
        }

        static bool WorkVec(string s, out Vector3D v)
        {
            v = Vector3D.Zero;
            var p = s.Split(',');
            return p.Length == 3 && NetNum(p[0], out v.X) && NetNum(p[1], out v.Y) && NetNum(p[2], out v.Z);
        }

        void WorkForget()
        {
            var old = new List<long>();
            foreach (var o in _nwCalls) if (_netT - o.Value.T > WorkFresh && _netT >= o.Value.Mute) old.Add(o.Key);
            for (int i = 0; i < old.Count; i++) _nwCalls.Remove(old[i]);
        }

        //Copy to here
    }
}
