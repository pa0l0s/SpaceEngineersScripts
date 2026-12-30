using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // ServiceGuest: any ship of the faction asks for a repair by the welder drone of another ship. Joins Service.cs to a script
        // without ports of its own (the port ship has its own hooks). Needs Net.cs, NetHelp.cs, Lane.cs, Service.cs.
        // Host: _time, _tmp, _pit, _cons, Refresh (see Service.cs); every unicast message goes to NetHear first;
        // GuestTick once in every run, FixText for the panel. What it sends: docs/net-protocol.md.
        // =====================================================================

        const string IgnoreTag = "Ignore";         // a block with it in the name is not repaired
        const MyShipConnectorStatus Locked = MyShipConnectorStatus.Connected;
        // ------- CONFIG -------
        const float HelpRange = 2000;              // m, range of the antennas while the ship needs a drone; afterwards as before. Everybody within it sees the ship.
        // ----------------------

        const string GsMark = "SWFNet zasieg ";    // in the Custom Data of the antenna: the range to put back, also after a recompile
        string _gsNo = "";
        double _gsMechT = -1e9;
        bool _gsQuiet = false;                     // set by the host: it looks after the range of the antennas itself, the module leaves them alone

        // no: why the drone must not come now, for example "wierci"; "" = it may.
        void GuestTick(string no)
        {
            if (!FixOn) return;
            if (!_fxOn) _netOn += GuestHear;
            _gsNo = no;
            if (_time - _gsMechT > 5)
            {
                _gsMechT = _time; _mech.Clear();
                for (int i = 0; i < _tmp.Count; i++) { var m = _tmp[i] as IMyMechanicalConnectionBlock; if (m != null && Ours(m)) _mech.Add(m); }
            }
            ServiceTick();
            FixFlame();
            if (!_gsQuiet && _time - _gsAntT > 2) { _gsAntT = _time; GuestRadio(_nhWant || _nhWho != 0); }
        }
        double _gsAntT;

        void GuestRadio(bool far)
        {
            for (int i = 0; i < _tmp.Count; i++)
            {
                var a = _tmp[i] as IMyRadioAntenna;
                if (a == null || !Ours(a) || a.CustomName.Contains(IgnoreTag)) continue;
                string d = a.CustomData ?? "";
                int k = d.IndexOf(GsMark);
                if (far)
                {
                    if (k < 0) a.CustomData = d + (d.Length > 0 ? "\n" : "") + GsMark + (a.Enabled && a.EnableBroadcasting ? (int)a.Radius : 0);
                    if (!a.Enabled) a.Enabled = true;
                    if (!a.EnableBroadcasting) a.EnableBroadcasting = true;
                    if (a.Radius < HelpRange) a.Radius = HelpRange;
                }
                else if (k >= 0)
                {
                    int e = d.IndexOf('\n', k), was;
                    if (e < 0) e = d.Length;
                    if (int.TryParse(d.Substring(k + GsMark.Length, e - k - GsMark.Length), out was)) { if (was > 0) a.Radius = was; else a.EnableBroadcasting = false; }
                    a.CustomData = (d.Substring(0, k) + d.Substring(Math.Min(d.Length, e + 1))).TrimEnd('\n');
                }
            }
        }

        void GuestHear(NetMsg m)
        {
            if (!m.All && m.Kind == "NIE") { _gsWhy = m.Get("powod") ?? ""; _gsWhyT = _time; }
            if (!m.All && m.Kind == "SPAW") FixHear(m.From, (int)m.Id("blok"), (int)m.Id("co"), (int)m.Id("nr"));
        }

        // The drone welds a thruster from the side of its flame: that one and those beside it that blow the same way are off until it has left.
        // The mark in the Custom Data switches them on again after a recompile too. One that was off stays off.
        void FixFlame()
        {
            // Without a cockpit nothing is switched off any more, but what is off comes back.
            bool on = _pit != null && !_pit.Closed && _fxJob != null && _fxWho != 0 && _fxJob.Type.EndsWith("_Thrust") && FixDirs[_fxDir] == _fxJob.Front;
            if (on) { _fxFireT = _time; _fxDark = true; }
            if (!_fxDark || _time - _fxDarkT < 1) return;
            _fxDarkT = _time;
            bool end = _time - _fxFireT > FlameSec;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var t = _tmp[i] as IMyThrust;
                if (t == null || !Ours(t)) continue;
                string was = t.CustomData;
                if (end) { if (was.Contains(FlameMark)) { t.CustomData = was.Replace(FlameMark, ""); t.Enabled = true; } continue; }
                if (!on || !t.Enabled || t.CustomName.Contains(IgnoreTag) || t.CubeGrid != _pit.CubeGrid || Base6Directions.GetIntVector(t.Orientation.Forward) != _fxJob.Front) continue;
                var q = t.Position - _fxJob.Pos; q[_fxDir / 2] = 0;
                if (q.AbsMax() > 2) continue;
                if (!was.Contains(FlameMark)) t.CustomData = was + FlameMark;
                t.Enabled = false;
            }
            if (end) _fxDark = false;
        }
        const double FlameSec = 20;            // s after the last such job: by then the drone is away from there
        const string FlameMark = "[SWFNet off]";
        bool _fxDark = true;                   // some may be off
        double _fxFireT, _fxDarkT;

        // ---------- for Service.cs and Lane.cs ----------

        // A drone has answered that it cannot come, and why; it says so again at every call (every 10 s).
        string FixWait { get { return _gsWhy.Length > 0 && _time - _gsWhyT < 25 ? _gsWhy : "czeka na drona (komenda start w dronie)"; } }
        string _gsWhy = "";
        double _gsWhyT = -1e9;

        // Never where the thruster may hold the ship against gravity.
        bool FixNozzle { get { return _pit.GetNaturalGravity().LengthSquared() < 0.01; } }
        bool FixOn { get { return RepairAsk; } }
        void FixMail() { }
        void FixInbox() { }
        bool FixIsDrone(IMyCubeGrid o) { return false; }
        void FixDocked() { }                   // only the base looks after the ships docked to it
        const string FixAltWait = "czeka na drona wlasciciela";
        int LaneShips() { return 0; }
        bool LaneLeft(IMyShipConnector c) { return false; }
        void LaneNew() { }
        bool Ours(IMyTerminalBlock b) { return !b.Closed && b.IsSameConstructAs(Me); }

        string FixBusy()
        {
            if (_gsNo.Length > 0) return _gsNo;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var c = _tmp[i] as IMyShipController;
                if (c != null && !c.Closed && c.IsUnderControl && (c.MoveIndicator.LengthSquared() > 0.01f || c.RotationIndicator.LengthSquared() > 0.01f || Math.Abs(c.RollIndicator) > 0.1f)) return "sterujesz statkiem";
            }
            return "";
        }

        // Only to the drone that was agreed on.
        void FixPost(IMyCubeGrid g, string text)
        {
            if (_fxWho == 0) return;
            var hull = DroneHull(g, null);
            var v = _pit.GetShipVelocities();
            Vector3D at = v.LinearVelocity + Vector3D.Cross(v.AngularVelocity, hull.Center - _pit.CenterOfMass);
            bool held = FixNo().Length == 0 && !FixTurns();
            IGC.SendUnicastMessage(_fxWho, NetChannel + ".praca", new MyTuple<MatrixD, string, MyTuple<Vector3D, double, Vector3D, Vector3D, bool>>(
                g.WorldMatrix, text, new MyTuple<Vector3D, double, Vector3D, Vector3D, bool>(hull.Center, hull.Radius, at, v.AngularVelocity, held)));
        }

        //Copy to here
    }
}
