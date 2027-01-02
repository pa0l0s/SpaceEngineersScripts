using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;

namespace ScriptingClass
{
    public partial class Program : MyGridProgram
    {
        /// Copy code from here

        // =====================================================================
        // Ship Service: a ship of the faction without a script of its own asks the welder drone (src/WelderDrone) for repairs.
        // Paste it into a programmable block of the ship and recompile. Nothing to set up; after rebuilding the ship recompile again.
        // The ship has to stand still: thrusters and dampeners on, nobody steering. See README.md.
        // =====================================================================

        // ------- CONFIG -------
        const double RefreshSec = 60;              // s between two looks for new blocks
        static readonly bool ShowPanel = true;     // the state on the screen of the programmable block
        // ----------------------

        double _time, _refT, _lag;
        IMyShipController _pit;
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();
        string _shown = "", _echo = "";

        public Program()
        {
            LoadRead(Me.CustomData);
            Refresh();
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        void Refresh()
        {
            _refT = _time;
            _cons.Clear(); _pit = null;
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var con = _tmp[i] as IMyShipConnector;
                if (con != null) _cons.Add(con);
                var c = _tmp[i] as IMyShipController;
                // On the grid of this programmable block: that is the one that gets repaired.
                if (c != null && c.IsFunctional && c.CubeGrid == Me.CubeGrid && (_pit == null || c.IsMainCockpit)) _pit = c;
            }
        }

        public void Main(string argument, UpdateType updateSource)
        {
            double dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _time += dt;
            LoadMeter();
            if (LoadRest(LoadIdle)) { _lag += dt; Echo(_echo); return; }
            _netT += _lag; _lag = 0;               // Service.cs runs the clock of Net.cs by the time of one run
            // Service checks the blocks of _tmp a few at a time: not in the middle of that.
            if (_time - _refT > RefreshSec && _fxAt < 0) Refresh();
            while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage());
            GuestTick("");
            string t = FixText();
            t = "NAPRAWA STATKU\n" + (_pit == null ? "Brak kokpitu albo Remote Control" : t.Length > 0 ? t : "nic nie jest uszkodzone");
            if (ShowPanel && t != _shown && Me.SurfaceCount > 0)
            {
                _shown = t;
                var s = Me.GetSurface(0);
                s.ContentType = ContentType.TEXT_AND_IMAGE;
                s.WriteText(t);
            }
            _echo = t + "\n\n" + LoadText();
            Echo(_echo);
            // Only a drone that is on its way or at work needs quick answers. Checking the ship and calling can be slow.
            Runtime.UpdateFrequency = _nhWho != 0 ? UpdateFrequency.Update10 : UpdateFrequency.Update100;
        }

        //Copy to here
    }
}
