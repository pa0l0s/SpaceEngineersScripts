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
        // DockRadio: the radio of a ship that docks to PaoloStartShip. Asks the base for a free connector and
        // keeps its answer. It does not fly: the script of the ship does. How to use it: docs/dock-protocol.md.
        // =====================================================================

        // ------- CONFIG -------
        const string DockRadioChannel = "PaoloDock";   // the same as DockChannel in the script of the base. A line DockChannel=name in Custom Data
                                                       // of this block goes before it: the ship then talks to the base with that line only
        const float DockRadioRange = 2000;             // m, set on the antennas at the start; 0 = leaves them alone
        // ----------------------

        IMyShipConnector _dpCon;
        double _dpT, _dpSentT = -1e9, _dpAskT = -1e9, _dpHeardT = -1e9;
        long _dpHome, _dpPort;                         // base and its connector, 0 = not known
        int _dpFlags = -1;
        string _dpCh = DockRadioChannel;               // the channel now
        bool _dpSmallGrid;                             // a small grid: the base may give it a port that no large grid fits into
        bool _dpSmall;                                 // a small connector: the base gives it only its small ports
        double _dpHalf, _dpLen;
        MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>> _dpMsg;

        // In Program(), and again when the ship was rebuilt. con: the connector it docks with.
        // antennas: false = the ship looks after the range and the broadcasting of its antennas itself.
        void DockRadioStart(IMyShipConnector con, bool antennas = true)
        {
            _dpCon = con;
            _dpHalf = _dpLen = 0;
            _dpCh = DockRadioChannel;
            foreach (var l in (Me.CustomData ?? "").Split('\n'))
            {
                string t = l.Trim(); int e = t.IndexOf('=');
                if (e > 0 && string.Equals(t.Substring(0, e).Trim(), "DockChannel", StringComparison.OrdinalIgnoreCase) && t.Substring(e + 1).Trim().Length > 0) { _dpCh = t.Substring(e + 1).Trim(); break; }
            }
            var all = new List<IMyTerminalBlock>();
            GridTerminalSystem.GetBlocksOfType(all, b => b.IsSameConstructAs(Me));
            var grids = new HashSet<IMyCubeGrid>();
            for (int i = 0; i < all.Count; i++)
            {
                grids.Add(all[i].CubeGrid);
                var a = all[i] as IMyRadioAntenna;
                if (a == null || DockRadioRange <= 0 || !antennas) continue;
                a.Enabled = true; a.EnableBroadcasting = true;
                if (a.Radius < DockRadioRange) a.Radius = DockRadioRange;
            }
            if (con == null) return;
            _dpSmallGrid = con.CubeGrid.GridSizeEnum == VRage.Game.MyCubeSize.Small;
            _dpSmall = con.BlockDefinition.SubtypeId.EndsWith("Small") || con.BlockDefinition.SubtypeId == "SmallBlockInsetConnector";     // the inset one of the small grid has the small magnet too
            // The box of the ship seen from the connector: width across its axis, length behind its face.
            Vector3D at = con.GetPosition(), f = con.WorldMatrix.Forward;
            double face = con.CubeGrid.GridSize * (con.Max - con.Min + 1).AbsMax() / 2.0;
            foreach (var g in grids)
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3D((i & 1) == 0 ? g.Min.X - 0.5 : g.Max.X + 0.5, (i & 2) == 0 ? g.Min.Y - 0.5 : g.Max.Y + 0.5, (i & 4) == 0 ? g.Min.Z - 0.5 : g.Max.Z + 0.5);
                    Vector3D d = Vector3D.Transform(c * g.GridSize, g.WorldMatrix) - at;
                    double along = Vector3D.Dot(d, f);
                    _dpHalf = Math.Max(_dpHalf, (d - f * along).Length()); _dpLen = Math.Max(_dpLen, face - along);
                }
        }

        // Another module that gets messages of its own (NetHear in Net.cs), asked first: true = it was for that one. null = there is none.
        Func<MyIGCMessage, bool> _dpOther = null;      // said outright: a script without such a module gets no compiler warning

        // Every run. want: it wants to dock or to leave. lane: it is on the axis in front of the port.
        // sameTurn: it has stood in this port and will stand there turned the same way.
        void DockRadioTick(bool want, bool lane, bool sameTurn)
        {
            _dpT += Runtime.TimeSinceLastRun.TotalSeconds;
            long was = _dpPort;
            while (IGC.UnicastListener.HasPendingMessage) { var m = IGC.UnicastListener.AcceptMessage(); if (_dpOther == null || !_dpOther(m)) DockRadioHear(m); }
            if (_dpPort != was) sameTurn = false;      // the caller meant the port it knew before these answers
            if (_dpCon == null || _dpCon.Closed || !_dpCon.IsFunctional) return;
            if (!want) _dpAskT = _dpT;
            bool docked = _dpCon.Status == MyShipConnectorStatus.Connected && _dpCon.OtherConnector != null;
            // The base got a new programmable block, or it is another one: whoever hears it may answer.
            if (want && !lane && _dpT - Math.Max(_dpHeardT, _dpAskT) > 10) _dpHome = 0;
            int flags = (want ? 1 : 0) + (lane ? 2 : 0) + (sameTurn ? 4 : 0) + (_dpSmall ? 32 : 0) + (_dpSmallGrid ? 64 : 0);
            if (flags == _dpFlags && _dpT - _dpSentT < (want || lane ? 1 : 4)) return;
            _dpFlags = flags; _dpSentT = _dpT;
            IGC.SendBroadcastMessage(_dpCh + ".ask", new MyTuple<long, long, long, int, double, double>(
                _dpCon.EntityId, _dpHome, docked ? _dpCon.OtherConnector.EntityId : _dpPort, flags, _dpHalf, _dpLen));
        }

        // A script that reads the unicast listener itself passes the messages here. false = not from the base.
        bool DockRadioHear(MyIGCMessage m)
        {
            if (m.Tag != _dpCh + ".port" || !(m.Data is MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)) return false;
            var d = (MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double, MyTuple<bool, bool, long, long, long, Vector3D>>)m.Data;
            if (_dpHome != 0 && d.Item6.Item5 != _dpHome) return true;
            if (_dpKeep != 0 && d.Item6.Item3 != _dpKeep) return true;
            _dpMsg = d; _dpHeardT = _dpT; _dpHome = d.Item6.Item5; _dpPort = d.Item6.Item3;
            return true;
        }

        // In the lane of a port, on the way in or out: the ship keeps asking about that one, and answers about another port or none do not count.
        // DockAge then is the time since the last answer about it. 0 = free again.
        long _dpKeep;
        void DockRadioKeep(long port)
        {
            _dpKeep = port;
            // What it has heard was about another port: that says nothing about this one.
            if (port != 0 && _dpPort != port) { _dpPort = port; _dpHeardT = -1e9; }
        }

        double DockAge { get { return _dpT - _dpHeardT; } }                                    // s since the last answer
        bool DockHasPort { get { return _dpPort != 0 && DockAge < 3; } }                       // only then the ones below mean anything
        bool DockGo { get { return DockHasPort && _dpMsg.Item6.Item1 && _dpMsg.Item6.Item2 && _dpMsg.Item6.Item6.Y < 0; } }   // may enter the lane or undock
        Vector3D DockSpeed { get { return _dpMsg.Item2; } }                                    // of the port, m/s
        Vector3D DockBall { get { return _dpMsg.Item4 + _dpMsg.Item2 * DockAge; } }            // sphere round the base, to fly round
        double DockBallR { get { return _dpMsg.Item5; } }

        // The port now: middle of its face, Forward = out of it. The base may drift and turn between two answers.
        MatrixD DockPortNow()
        {
            var m = _dpMsg.Item1;
            Vector3D at = m.Translation + _dpMsg.Item2 * DockAge, w = _dpMsg.Item3;
            double turn = w.Length();
            if (turn > 1e-6) m *= MatrixD.CreateFromAxisAngle(w / turn, turn * DockAge);
            m.Translation = at;
            return m;
        }

        // For the panel; enough for a ship flown by hand.
        string DockRadioText()
        {
            if (_dpCon == null || _dpCon.Closed) return "Dok: brak connectora";
            if (_dpCon.Status == MyShipConnectorStatus.Connected) return "Dok: zadokowany";
            if (_dpHeardT < 0 || DockAge > 10) return "Dok: nie slysze bazy";
            if (_dpPort == 0) return "Dok: brak wolnego portu, czekam";
            string t = "Dok: port " + Vector3D.Distance(_dpCon.GetPosition(), DockPortNow().Translation).ToString("0") + " m";
            if (!_dpMsg.Item6.Item2) return t + ", port zajety albo zepsuty";
            if (_dpMsg.Item6.Item6.Y >= 0) return t + ", wylot zasloniety";
            return t + (_dpMsg.Item6.Item1 ? ", ZGODA" : (_dpFlags & 1) != 0 ? ", czekam na zgode" : "");
        }

        string DockRadioSave() { return _dpHome + ";" + _dpPort; }

        void DockRadioLoad(string s)
        {
            var p = (s ?? "").Split(';');
            if (p.Length != 2 || !long.TryParse(p[0], out _dpHome) || !long.TryParse(p[1], out _dpPort)) _dpHome = _dpPort = 0;
        }

        //Copy to here
    }
}
