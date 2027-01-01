using System;
using Sandbox.ModAPI.Ingame;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Load: keeps the script below the limit of a server that damages programmable blocks for using too much time ("Your PB ... has
        // overheated due to excessive usage"). That message is from the server plugin HaE PBLimiter. It adds up the ms of all runs and takes
        // the average for one tick of the game (60 a second) over about 200 ticks, so what counts is the work done in a second, not the length of one run.
        // Host: LoadRead(Me.CustomData) at the start, LoadMeter() first thing in every run, then LoadRest(...): true = leave this run out.
        // Its clocks must count the time of the runs left out.
        // =====================================================================

        // ------- CONFIG -------
        const double CpuTick = 0.05;               // ms for one tick of the game that this script may take on the average; 0 = no limit.
                                                   // A line CpuTick=0.1 in Custom Data goes before it. The game does not tell what the server allows;
                                                   // the plugin comes with 0.5, for each block or for all the blocks of a player together. The chat command
                                                   // !pblimiter status shows what it has measured
        // ----------------------

        const double LoadShare = 0.005;            // of one tick in the average, as in the plugin
        double _ldMax = CpuTick, _ldAvg, _ldTop, _ldDebt, _ldGap;     // limit; average for a tick; dearest run; ms above the limit that are not paid back yet; ticks since the last run that worked
        int _ldRuns;

        void LoadRead(string text)
        {
            var f = (text ?? "").Split('\n');
            for (int i = 0; i < f.Length; i++)
            {
                int e = f[i].IndexOf('='); double v;
                if (e > 0 && f[i].Substring(0, e).Trim().ToLowerInvariant() == "cputick"
                    && double.TryParse(f[i].Substring(e + 1).Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= 0 && v < 1000) _ldMax = v;
            }
        }

        void LoadMeter()
        {
            double ticks = Runtime.TimeSinceLastRun.TotalSeconds * 60, last = Runtime.LastRunTimeMs;
            _ldGap += ticks;
            if (++_ldRuns < 3) return;             // what the compiling took does not count
            _ldAvg = _ldAvg * Math.Pow(1 - LoadShare, ticks) + LoadShare * last;
            _ldTop = Math.Max(_ldTop, last);
            // One very dear run is not paid back for longer than the server remembers it.
            _ldDebt = Math.Min(Math.Max(0, _ldDebt + last - _ldMax * ticks), _ldMax / LoadShare);
        }

        // For a host with nothing urgent: when it runs only every 100 ticks, up to two of three runs may be left out.
        double LoadIdle { get { return Runtime.UpdateFrequency == UpdateFrequency.Update100 ? 300 : 60; } }

        // most: ticks after which it has to work again, however dear that is.
        bool LoadRest(double most)
        {
            if (_ldDebt > 0 && _ldGap < most - 0.5) return true;
            _ldGap = 0;
            return false;
        }

        string LoadText() { return "CPU " + _ldAvg.ToString("0.000") + " ms na tick, limit " + (_ldMax > 0 ? _ldMax.ToString("0.###") : "brak") + ", najdluzszy cykl " + _ldTop.ToString("0.0") + " ms"; }

        //Copy to here
    }
}
