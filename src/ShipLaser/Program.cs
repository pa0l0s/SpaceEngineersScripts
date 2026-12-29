using System;
using System.Collections.Generic;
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
        // Ship Laser: keeps a laser link between one ship and the base and tells the base of every enemy the ship sees.
        // The same script goes into a programmable block of the ship and into one of the base. A station is the base by itself;
        // a base that flies gets the word "baza" in the Custom Data of this programmable block. See README.md.
        // =====================================================================

        // ------- CONFIG -------
        const double RefreshSec = 15;              // s between two looks for new blocks
        static readonly bool ShowPanel = true;     // the state on the screen of the programmable block
        const string BaseWord = "baza";            // in the Custom Data of the programmable block: this grid is the base
        // ----------------------

        double _time, _refT = -1e9;
        int _seeAt;
        IMyShipController _pit;
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly List<IMyTerminalBlock> _eyes = new List<IMyTerminalBlock>();    // turrets, turret controllers, sensors
        readonly List<MyDetectedEntityInfo> _seen = new List<MyDetectedEntityInfo>();
        string _shown = "";

        public Program()
        {
            _netOn += LaserHear;
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        void Refresh()
        {
            _refT = _time;
            _eyes.Clear(); _pit = null;
            _llBase = Me.CubeGrid.IsStatic || Me.CustomData.ToLower().Contains(BaseWord);
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (b is IMyLargeTurretBase || b is IMyTurretControlBlock || b is IMySensorBlock) { if (!b.CustomName.Contains("Ignore")) _eyes.Add(b); }
                var c = b as IMyShipController;
                if (c != null && c.IsFunctional && c.CubeGrid == Me.CubeGrid && (_pit == null || c.IsMainCockpit)) _pit = c;
            }
            LaserSetup(_tmp);
        }

        // One block in a run: what it aims at or senses. Enemies only.
        void See()
        {
            if (_llBase || _eyes.Count == 0) return;
            _seeAt = (_seeAt + 1) % _eyes.Count;
            var b = _eyes[_seeAt];
            if (!b.IsWorking) return;
            _seen.Clear();
            if (b is IMyLargeTurretBase) _seen.Add(((IMyLargeTurretBase)b).GetTargetedEntity());
            else if (b is IMyTurretControlBlock) _seen.Add(((IMyTurretControlBlock)b).GetTargetedEntity());
            else ((IMySensorBlock)b).DetectedEntities(_seen);     // all of them: the last one can be a friend
            for (int i = 0; i < _seen.Count; i++)
            {
                var e = _seen[i];
                if (!e.IsEmpty() && e.Relationship == MyRelationsBetweenPlayerAndBlock.Enemies) LaserFoe(e.EntityId, e.Position, e.Velocity, e.Name);
            }
        }

        public void Main(string argument, UpdateType updateSource)
        {
            double dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _time += dt;
            if (_time - _refT > RefreshSec) Refresh();
            while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage());
            NetTick(dt);
            See();
            LaserTick(_pit != null ? (Vector3D)_pit.GetShipVelocities().LinearVelocity : Vector3D.Zero);
            string t = LaserText();
            if (ShowPanel && t != _shown && Me.SurfaceCount > 0)
            {
                _shown = t;
                var s = Me.GetSurface(0);
                s.ContentType = ContentType.TEXT_AND_IMAGE;
                s.WriteText(t);
            }
            Echo(t + "\n\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount);
        }

        //Copy to here
    }
}
