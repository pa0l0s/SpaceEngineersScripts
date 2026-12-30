using System;
using System.Collections.Generic;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // NetHelp: a ship asks everybody for a repair and takes one drone: the nearest that can come and that _nhFits lets in. Needs Net.cs.
        // Host: _netOn += HelpHear once, HelpTick in every run. The drone that comes: _nhWho, 0 = none.
        // =====================================================================

        const double HelpEvery = 10, HelpAgain = 30;   // s between two calls; while a drone works: to know the others
        const double HelpChoose = 3;               // s for the answers
        const double HelpSilent = 60, HelpSkip = 60;   // s without a word: another drone; s in which a drone that did not come is not asked again
        const double HelpWake = 30;                // s after a recompile: the ship does not know its damage yet, a drone that is on its way stays
        class NetOffer { public double Far, T, Skip; public long Owner; public bool Ready, Docked; }       // Docked: it can also repair a ship that is docked to its base
        readonly Dictionary<long, NetOffer> _nhOffer = new Dictionary<long, NetOffer>();       // the drones on duty
        Func<long, bool> _nhFits;                  // may this drone come? null = any
        bool _nhWant, _nhComes, _nhQuiet;          // needs a drone; the one that has the job has said that it comes; set by the host: no calls now, a drone is sent away
        long _nhWho;                               // the drone that has the job
        double _nhHeard, _nhCall = -1e9, _nhSent;

        // owner: only a drone of his can do what is left now, 0 = any.
        void HelpTick(bool want, Vector3D at, double radius, int blocks, long owner)
        {
            if (_nhQuiet) { HelpEnd("walka"); want = false; }
            _nhWant = want;
            if (!want) { if (_nhWho != 0 && _netT > HelpWake) HelpEnd("naprawione"); _nhCall = -1e9; return; }
            if (_nhWho != 0)
            {
                if (_netT - _nhHeard > (_nhComes ? HelpSilent : 10)) { HelpLose(!_nhComes); return; }
                if (!_nhComes && _netT - _nhSent > 2) HelpTake();
            }
            else if (_nhCall >= 0 && _netT - _nhCall > HelpChoose)
            {
                double near = double.MaxValue;
                foreach (var o in _nhOffer)
                    if (o.Value.Ready && _netT - o.Value.T < 15 && _netT >= o.Value.Skip && o.Value.Far < near && (_nhFits == null || _nhFits(o.Key))) { near = o.Value.Far; _nhWho = o.Key; }
                if (_nhWho != 0) { _nhComes = false; _nhHeard = _netT; HelpTake(); return; }
            }
            if (_netT - _nhCall < (_nhWho != 0 ? HelpAgain : HelpEvery)) return;
            _nhCall = _netT;
            NetSend(0, "NAPRAWA", NetPut("poz", at) + NetPut("promien", radius) + NetPut("bloki", blocks) + "dla=" + owner + (_nhWho != 0 ? ";ma=1" : ""));
        }

        void HelpTake() { _nhSent = _netT; NetSend(_nhWho, "BIERZ"); }

        void HelpEnd(string why) { if (_nhWho == 0) return; NetSend(_nhWho, "KONIEC", "powod=" + why); _nhWho = 0; _nhComes = false; _nhCall = -1e9; }

        // It is silent or does not want to: the next call goes out at once. skip: to the others. One that came and fell silent may answer again, after a recompile.
        void HelpLose(bool skip) { NetOffer o; if (skip && _nhOffer.TryGetValue(_nhWho, out o)) o.Skip = _netT + HelpSkip; _nhWho = 0; _nhComes = false; _nhCall = -1e9; }

        // After a recompile of the ship the drone that is already on its way stays.
        void HelpKeep(long drone) { if (_nhWho == 0 && (_nhWant || _netT < HelpWake)) { _nhWho = drone; _nhComes = true; _nhHeard = _netT; } }

        void HelpHear(NetMsg m)
        {
            if (m.All) return;
            if (m.Kind == "MOGE")
            {
                NetOffer o;
                if (!_nhOffer.TryGetValue(m.From, out o)) { if (_nhOffer.Count > 20) _nhOffer.Clear(); _nhOffer[m.From] = o = new NetOffer(); }
                o.Far = m.Num("daleko", 1e9); o.Owner = m.Id("wlasciciel"); o.Ready = m.Get("gotowy") != "0"; o.Docked = m.Get("port") == "1"; o.T = _netT;
            }
            else if (m.Kind == "LECE")
            {
                // In the quiet nothing is confirmed, the only answer is the one that sends it away.
                if (_nhQuiet) { if (m.From == _nhWho) HelpEnd("walka"); else NetSend(m.From, "KONIEC", "powod=walka"); return; }
                HelpKeep(m.From);
                if (m.From != _nhWho) { NetSend(m.From, "KONIEC", "powod=juz niepotrzebny"); return; }
                _nhComes = true; _nhHeard = _netT;
                HelpTake();                        // says that the ship still counts on it
            }
            else if (m.Kind == "KONIEC" && m.From == _nhWho) HelpLose(true);
        }

        //Copy to here
    }
}
