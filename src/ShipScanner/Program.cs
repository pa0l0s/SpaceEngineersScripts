using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program : MyGridProgram
    {
        /// Copy code from here

        // =====================================================================
        // Ship Scanner: the scanner of LargeFighter for any ship. Who is around, on a panel with [Skaner] in its name.
        // Paste it into a programmable block of the ship and recompile. After rebuilding the ship: the command "odswiez". See README.md.
        // With a radio antenna it also tells the other scanners of the faction what it sees and where it is, and shows what they see (Share.cs). In a base it needs
        // neither a panel nor a cockpit for that.
        // It renames nothing and changes no settings but those of that panel, and it lets the cameras send rays, which no terminal can switch.
        // =====================================================================

        // ------- CONFIG -------
        const string IgnoreTag = "Ignore";         // a block with it in the name is left alone and not asked
        const int ScanKept = 10;                   // grids it remembers. None is forgotten by time: a new one pushes out the one without a signal for longest
        // ----------------------

        double _time;                              // s since the start
        long _run;                                 // runs since the start, 6 in a second
        Vector3D _pos;                             // m, where the ship is
        IMyShipController _pit;                    // the axes of the ship, null: none works
        string _msg = "";                          // answer to the last command
        readonly StringBuilder _sb = new StringBuilder();
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<IMyShipController> _seats = new List<IMyShipController>();

        public Program()
        {
            _scanKeep = 1e9; _scanMax = ScanKept;
            _netOn += ShareHear;
            Refresh();
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // At the start and on "odswiez" only.
        void Refresh()
        {
            _seats.Clear();
            ScanClear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (ScanTake(b)) continue;
                if (_scan == null && b is IMyTextPanel && b.CustomName.Contains(ScanTag) && !b.CustomName.Contains(IgnoreTag)) _scan = (IMyTextPanel)b;
                // A cryo chamber is a cockpit for the game, but nobody flies from it.
                var c = b as IMyShipController;
                if (c != null && !(c is IMyCryoChamber)) _seats.Add(c);
            }
            // Off in every new camera.
            for (int i = 0; i < _cams.Count; i++)
                if (Ok(_cams[i]) && !_cams[i].EnableRaycast) _cams[i].EnableRaycast = true;
            PickPit();
        }

        // Only one that steers the ship: a passenger seat, a toilet and a bed are cockpits too. The main cockpit first, a cockpit before Remote Control. From the list again when the one in use is lost.
        void PickPit()
        {
            _pit = null;
            int best = -1;
            for (int i = 0; i < _seats.Count; i++)
            {
                var c = _seats[i];
                int rank = (c.IsMainCockpit ? 2 : 0) + (c is IMyCockpit ? 1 : 0);
                if (rank > best && c.CanControlShip && c.CubeGrid == Me.CubeGrid && Ok(c)) { best = rank; _pit = c; }
            }
        }

        bool Ok(IMyTerminalBlock b) { return b != null && !b.Closed && b.IsSameConstructAs(Me) && b.IsFunctional && !b.CustomName.Contains(IgnoreTag); }

        public void Main(string argument, UpdateType updateSource)
        {
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            _run++;
            NetTick(Runtime.TimeSinceLastRun.TotalSeconds);
            // Typed with Polish letters too.
            string cmd = (argument ?? "").Trim().ToLowerInvariant().Replace('\u015b', 's').Replace('\u017c', 'z');
            if (cmd == "odswiez") { Refresh(); _msg = "Bloki odswiezone"; }
            else if (cmd == "skaner") _msg = ScanSwitch();
            else
            {
                if (cmd.Length > 0) _msg = "Nieznana komenda: " + cmd;
                Step();
            }
            Report();
        }

        // One small task in each run: the look at turrets and sensors, a frame of the picture, or a ray.
        void Step()
        {
            if (!Ok(_pit)) PickPit();
            var lcd = _scan as IMyTerminalBlock;
            bool shown = Ok(lcd) && lcd.IsWorking;
            // Without a panel it looks all the same: for the others. Switched off it forgets.
            if (!_scanOn) _contacts.Clear();
            else
            {
                _pos = (_pit as IMyTerminalBlock ?? Me).GetPosition();
                if (_run % 6 == 0) { ScanLook(); ShareTick(_pit != null ? _pit.GetShipVelocities().LinearVelocity : Vector3D.Zero); }
                else if (_run % 3 != 2) RayTick();
            }
            if (shown && _run % 3 == 2) ScanDraw();
        }

        void Report()
        {
            _sb.Clear().Append("SKANER: ").Append(_scanOn ? "wlaczony" : "wylaczony");
            var lcd = _scan as IMyTerminalBlock;
            if (!Ok(lcd)) _sb.Append("\nBrak ekranu: dopisz ").Append(ScanTag).Append(" do nazwy panelu LCD i wydaj komende odswiez");
            else if (!lcd.IsWorking) _sb.Append("\nEkran nie dziala: wylaczony albo bez pradu");
            if (_pit == null) _sb.Append("\nBrak kokpitu albo Remote Control");
            if (_turrets.Count + _sens.Count == 0) _sb.Append("\nBrak wiezyczek i czujnika: same kamery nikogo nie znajda");
            _sb.Append("\nWiezyczki ").Append(_turrets.Count).Append(", czujniki ").Append(_sens.Count).Append(", kamery ").Append(_cams.Count);
            _sb.Append("\nKontakty: ").Append(_contacts.Count);
            var foe = Nearest();
            if (foe != null) _sb.Append("\nNajblizszy wrog: ").Append(Far(foe).ToString("0")).Append(" m");
            if (_msg.Length > 0) _sb.Append('\n').Append(_msg);
            _sb.Append("\n\nCzas ").Append(Runtime.LastRunTimeMs.ToString("0.00")).Append(" ms, instr. ").Append(Runtime.CurrentInstructionCount);
            Echo(_sb.ToString());
        }

        //Copy to here
    }
}
