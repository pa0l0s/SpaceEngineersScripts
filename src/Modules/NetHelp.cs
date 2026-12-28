using System;
using System.Collections.Generic;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // NetHelp: a ship asks everybody for a repair and takes one drone, the nearest of those that answer. Needs Net.cs.
        // Host: _netOn += HelpHear once, HelpTick in every run. The drone that comes: _nhWho, 0 = none.
        // =====================================================================

        const double HelpEvery = 10, HelpChoose = 3;   // s between two calls; s for the answers
        const double HelpSilent = 60, HelpSkip = 60;   // s without a word: another drone; s in which a drone that did not come is not asked again
        const double HelpWake = 30;                // s after a recompile: the ship does not know its damage yet, a drone that is on its way stays
        bool _nhWant;
        long _nhWho;                               // the drone that has the job
        bool _nhComes;                             // and has said so
        double _nhHeard, _nhCall = -1e9, _nhPick = -1, _nhSent;
        readonly Dictionary<long, double> _nhOffer = new Dictionary<long, double>(), _nhSkip = new Dictionary<long, double>();   // drone -> how far; until when

        void HelpTick(bool want, Vector3D at, double radius, int blocks)
        {
            _nhWant = want;
            if (!want) { if (_nhWho != 0 && _netT > HelpWake) HelpEnd("naprawione"); _nhPick = -1; _nhCall = -1e9; return; }
            if (_nhWho != 0)
            {
                if (_netT - _nhHeard > (_nhComes ? HelpSilent : 10)) HelpLose(!_nhComes);
                else if (!_nhComes && _netT - _nhSent > 2) HelpTake();
                return;
            }
            if (_nhPick >= 0 && _netT >= _nhPick)
            {
                _nhPick = -1;
                double near = double.MaxValue;
                foreach (var o in _nhOffer) if (o.Value < near) { near = o.Value; _nhWho = o.Key; }
                if (_nhWho != 0) { _nhComes = false; _nhHeard = _netT; HelpTake(); return; }
            }
            if (_nhPick >= 0 || _netT - _nhCall < HelpEvery) return;
            _nhCall = _netT; _nhOffer.Clear();
            NetSend(0, "NAPRAWA", NetPut("poz", at) + NetPut("promien", radius) + NetPut("bloki", blocks));
        }

        void HelpTake() { _nhSent = _netT; NetSend(_nhWho, "BIERZ"); }

        void HelpEnd(string why) { NetSend(_nhWho, "KONIEC", "powod=" + why); _nhWho = 0; _nhCall = -1e9; }

        // It is silent or does not want to: the next call goes out at once. skip: to the others. One that came and fell silent may answer again, after a recompile.
        void HelpLose(bool skip) { if (skip) _nhSkip[_nhWho] = _netT + HelpSkip; _nhWho = 0; _nhCall = -1e9; }

        void HelpHear(NetMsg m)
        {
            if (m.All) return;
            if (m.Kind == "MOGE")
            {
                double until;
                if (_nhWho != 0 || _nhCall < 0 || _nhSkip.TryGetValue(m.From, out until) && _netT < until) return;
                if (_nhPick < 0) _nhPick = _netT + HelpChoose;
                _nhOffer[m.From] = m.Num("daleko", 1e9);
            }
            else if (m.Kind == "LECE")
            {
                // After a recompile of the ship the drone that is already on its way stays.
                if (_nhWho == 0 && (_nhWant || _netT < HelpWake)) { _nhWho = m.From; _nhPick = -1; }
                if (m.From != _nhWho) { NetSend(m.From, "KONIEC", "powod=juz niepotrzebny"); return; }
                _nhComes = true; _nhHeard = _netT;
                HelpTake();                        // says that the ship still counts on it
            }
            else if (m.Kind == "KONIEC" && m.From == _nhWho) HelpLose(true);
        }

        //Copy to here
    }
}
