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
        // Host: _netOn += WorkHear once, WorkTick in every run. Its ship: _nwFor, 0 = none. WorkEnd when it is done or gives up.
        // =====================================================================

        const double WorkRange = 2000;             // m from the drone's base: farther ships are not helped; the base itself always
        const double WorkFresh = 25, WorkSilent = 60;  // s a call counts; s without a word from its ship until the drone is free again
        class NetCall { public Vector3D At; public double R, T, Mute; public int Blocks, Tries; }
        readonly Dictionary<long, NetCall> _nwCalls = new Dictionary<long, NetCall>();
        long _nwFor, _nwBase;
        bool _nwFree;                              // may take a job
        double _nwHeard, _nwSaid;
        Vector3D _nwAt, _nwHome;
        bool _nwBaseAsks { get { NetCall c; return _nwFor != 0 && _nwFor != _nwBase && _nwCalls.TryGetValue(_nwBase, out c) && _netT - c.T < WorkFresh; } }   // its own base comes first: finish the block, then WorkEnd

        // free: the drone may take a job. base0: programmable block of its base; at, home: where the drone and its base are.
        void WorkTick(bool free, long base0, Vector3D at, Vector3D home)
        {
            _nwFree = free; _nwBase = base0; _nwAt = at; _nwHome = home;
            if (_nwFor == 0) return;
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
                if (!m.Vec("poz", out at) || m.From != _nwBase && Vector3D.Distance(at, _nwHome) > WorkRange) return;
                if (c == null)
                {
                    if (_nwCalls.Count > 20) WorkForget();
                    if (_nwCalls.Count > 20) return;
                    _nwCalls[m.From] = c = new NetCall { Mute = -1e9 };
                }
                c.At = at; c.T = _netT; c.R = m.Num("promien", 50); c.Blocks = (int)m.Num("bloki", 0);
                if (_nwFor != 0 || !_nwFree || _netT < c.Mute) return;
                foreach (var o in _nwCalls)
                    if (o.Value != c && _netT - o.Value.T < WorkFresh && _netT >= o.Value.Mute && WorkRank(o.Key, o.Value) < WorkRank(m.From, c)) return;
                // It takes others: for a while that ship does not stand in the way of the rest.
                if (++c.Tries > 3) { c.Tries = 0; c.Mute = _netT + 60; return; }
                NetSend(m.From, "MOGE", NetPut("daleko", Vector3D.Distance(at, _nwAt)));
            }
            else if (m.All) return;
            else if (m.Kind == "BIERZ")
            {
                if (m.From == _nwFor) { _nwHeard = _netT; return; }
                if (_nwFor != 0 || !_nwFree || c == null) { NetSend(m.From, "KONIEC", "powod=zajety"); return; }
                _nwFor = m.From; _nwHeard = _netT; c.Tries = 0;
                WorkSay();
            }
            else if (m.Kind == "KONIEC" && m.From == _nwFor) { _nwCalls.Remove(_nwFor); _nwFor = 0; }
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
