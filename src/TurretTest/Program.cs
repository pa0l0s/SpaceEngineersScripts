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
    public class Program : MyGridProgram
    {
        /// Copy code from here

        // =====================================================================
        // TurretTest: shows what every Custom Turret Controller of this ship aims at, on an LCD, on the screen of the programmable block and in its terminal.
        // The LCD: every one with the line TurretTest=1 in its Custom Data; without such a line the first one that is empty, which gets the line.
        // It changes nothing but these LCDs and its own screen. Argument reset: forgets the last target and the farthest distance.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool Fast = false;         // true: 6 times a second instead of every 1.7 s, costs the server more
        const int FindEvery = 30;                  // runs between two looks for new controllers and LCDs
        const string LcdLine = "TurretTest=1";     // in the Custom Data of the LCD
        const float FontSize = 0.7f;
        // ----------------------

        // What one controller has seen so far.
        class Eye
        {
            public IMyTurretControlBlock Block;
            public MyDetectedEntityInfo Last;
            public double Time = -1, Far, LastFar;     // s when it had a target last, -1 = never; m, the farthest one; m to the last one
        }
        readonly List<Eye> _eyes = new List<Eye>();
        readonly List<IMyTurretControlBlock> _found = new List<IMyTurretControlBlock>();
        readonly List<IMyFunctionalBlock> _tools = new List<IMyFunctionalBlock>();
        readonly StringBuilder _sb = new StringBuilder();
        readonly List<IMyTextPanel> _lcds = new List<IMyTextPanel>();
        IMyTextSurface _scr;
        double _time;
        int _run;

        public Program()
        {
            _scr = Me.GetSurface(0);
            Prepare(_scr);
            Runtime.UpdateFrequency = Fast ? UpdateFrequency.Update10 : UpdateFrequency.Update100;
        }

        static void Prepare(IMyTextSurface s)
        {
            s.ContentType = ContentType.TEXT_AND_IMAGE;
            s.Font = "Monospace";
            s.FontSize = FontSize;
        }

        void FindLcd()
        {
            GridTerminalSystem.GetBlocksOfType(_lcds, b => b.IsSameConstructAs(Me) && b.CustomData.Contains(LcdLine));
            if (_lcds.Count == 0)
            {
                GridTerminalSystem.GetBlocksOfType(_lcds, b => b.IsSameConstructAs(Me) && b.CustomData.Trim().Length == 0 && b.ContentType != ContentType.SCRIPT && b.GetText().Trim().Length == 0);
                // Marked, so that it is found again when it is not empty any more.
                if (_lcds.Count > 0) { _lcds.RemoveRange(1, _lcds.Count - 1); _lcds[0].CustomData = LcdLine; }
            }
            foreach (var l in _lcds) Prepare(l);
        }

        public void Main(string argument, UpdateType updateSource)
        {
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            if (_run++ % FindEvery == 0) { Find(); FindLcd(); }
            if (argument.Trim().ToLower() == "reset") foreach (var e in _eyes) { e.Time = -1; e.Far = 0; }
            _sb.Clear().Append("TEST CUSTOM TURRET CONTROLLER\n");
            if (_eyes.Count == 0) _sb.Append("\nBrak kontrolera na tym statku\n");
            foreach (var e in _eyes) Show(e);
            _scr.WriteText(_sb);
            foreach (var l in _lcds) if (!l.Closed) l.WriteText(_sb);
            Echo(_sb + (_lcds.Count == 0 ? "\nBrak LCD: wpisz " + LcdLine + " w jego Custom Data" : "\nLCD: " + _lcds[0].CustomName) + "\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount);
        }

        // Only this ship, also behind its rotors and hinges; not what is docked to it. Who is known already keeps what it has seen.
        void Find()
        {
            GridTerminalSystem.GetBlocksOfType(_found, b => b.IsSameConstructAs(Me));
            _eyes.RemoveAll(e => !_found.Contains(e.Block));
            foreach (var b in _found) if (!_eyes.Exists(e => e.Block == b)) _eyes.Add(new Eye { Block = b });
        }

        void Show(Eye e)
        {
            var b = e.Block;
            _sb.Append("\n== ").Append(b.CustomName).Append(" ==\n");
            if (b.Closed || !b.IsWorking) { _sb.Append("NIE DZIALA: wylaczony, bez pradu albo uszkodzony\n"); return; }
            _tools.Clear();
            b.GetTools(_tools);
            _sb.Append("Kamera: ").Append(b.Camera != null ? "jest" : "BRAK").Append("  Rotory: ").Append((b.AzimuthRotor != null ? 1 : 0) + (b.ElevationRotor != null ? 1 : 0))
                .Append("  Narzedzia: ").Append(_tools.Count).Append('\n');
            _sb.Append("AI: ").Append(b.AIEnabled ? "wlaczone" : "WYLACZONE").Append("  Zasieg: ").Append(b.Range.ToString("0")).Append(" m\n");
            // Without these the game does not let it look for targets.
            if (b.AzimuthRotor == null && b.ElevationRotor == null) _sb.Append("! Ustaw rotor albo zawias\n");
            if (b.Camera == null && _tools.Count == 0) _sb.Append("! Ustaw kamere\n");
            if (b.IsUnderControl) _sb.Append("! Ktos nim steruje: AI nie szuka\n");

            var t = b.HasTarget ? b.GetTargetedEntity() : default(MyDetectedEntityInfo);
            if (!t.IsEmpty())
            {
                e.Last = t; e.Time = _time;
                e.LastFar = Vector3D.Distance(b.GetPosition(), t.Position);
                e.Far = Math.Max(e.Far, e.LastFar);
                _sb.Append("CEL: TAK").Append(b.IsAimed ? ", wycelowany" : "").Append('\n');
            }
            else if (e.Time < 0) { _sb.Append("CEL: brak, jeszcze zadnego\n"); return; }
            else _sb.Append("CEL: brak, ostatni ").Append((_time - e.Time).ToString("0")).Append(" s temu:\n");

            var p = e.Last.Position;
            _sb.Append(" Nazwa: ").Append(e.Last.Name).Append("\n Typ: ").Append(e.Last.Type).Append("\n Relacja: ").Append(e.Last.Relationship)
                .Append("\n Odleglosc: ").Append(e.LastFar.ToString("0")).Append(" m (najdalej ").Append(e.Far.ToString("0")).Append(" m)\n Predkosc: ")
                .Append(e.Last.Velocity.Length().ToString("0.0")).Append(" m/s\n Pozycja: ").Append(p.X.ToString("0")).Append(", ").Append(p.Y.ToString("0")).Append(", ").Append(p.Z.ToString("0"))
                .Append("\n Id: ").Append(e.Last.EntityId).Append('\n');
        }

        //Copy to here
    }
}
