using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    // Mother ship side of OrbitDrone: broadcasts where the docking port is, passes
    // commands on to the drone and shows what the drone reports.
    public class Program : MyGridProgram
    {
        /// Copy code from here
        // ------- CONFIG -------
        const string Channel = "PaoloOrbitDrone";  // the same text in both scripts; change it on a public server
        const string PortTag = "[Dron]";           // in the port connector's name; not needed with a single small connector
        const string LcdTag = "[DronLCD]";         // optional LCD for the drone's status
        // ----------------------

        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>();
        readonly List<IMyTextSurface> _lcds = new List<IMyTextSurface>();
        IMyShipConnector _port;
        IMyShipController _ctl;
        IMyBroadcastListener _in;
        int _ports, _runs;
        bool _antenna;
        double _t, _scanT = -99, _heardT = -99, _fastT = -99, _prevT;
        string _status = "";
        MatrixD _prev;
        bool _hasPrev;

        public Program()
        {
            _in = IGC.RegisterBroadcastListener(Channel + ".stan");
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        public void Main(string argument, UpdateType updateSource)
        {
            _t += Runtime.TimeSinceLastRun.TotalSeconds;
            string cmd = (argument ?? "").Trim().ToLower();
            if (cmd.Length > 0 && (updateSource & UpdateType.IGC) == 0)
            {
                IGC.SendBroadcastMessage(Channel + ".cmd", cmd);
                _fastT = _t;
            }
            if (_t - _scanT > 15 || _port == null || _port.Closed) { if (_t - _scanT > 2) Scan(); }

            while (_in.HasPendingMessage)
            {
                var m = _in.AcceptMessage();
                var s = m.Data as string;
                if (s == null || s.Length < 2) continue;
                _heardT = _t;
                if (s[0] == '1') _fastT = _t;      // the drone is flying: it needs the port often
                _status = s.Substring(1);
            }

            SendPort();
            bool fast = _t - _fastT < 20;
            Runtime.UpdateFrequency = fast ? UpdateFrequency.Update10 : UpdateFrequency.Update100;
            if (!fast || _runs++ % 6 == 0) Show();
        }

        void Scan()
        {
            _scanT = _t;
            _port = null; _ctl = null; _ports = 0; _antenna = false;
            _lcds.Clear();
            IMyShipConnector tagged = null, small = null;
            GridTerminalSystem.GetBlocks(_all);
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;     // a docked drone is not the mother ship
                var c = b as IMyShipConnector;
                if (c != null)
                {
                    if (c.CustomName.Contains(PortTag)) tagged = c;
                    if (IsSmall(c)) { small = c; _ports++; }
                    continue;
                }
                var sc = b as IMyShipController;
                if (sc != null && sc.CubeGrid == Me.CubeGrid) _ctl = sc;
                var a = b as IMyRadioAntenna;
                if (a != null && a.IsWorking && a.EnableBroadcasting) _antenna = true;
                if (b.CustomName.Contains(LcdTag))
                {
                    var p = b as IMyTextSurfaceProvider;
                    if (p != null && p.SurfaceCount > 0) _lcds.Add(p.GetSurface(0));
                }
            }
            _port = tagged != null ? (IsSmall(tagged) ? tagged : null) : _ports == 1 ? small : null;
        }

        static bool IsSmall(IMyShipConnector c)
        {
            string s = c.BlockDefinition.SubtypeId;
            return s == "LargeBlockInsetConnectorSmall" || s == "SmallBlockInsetConnector" || s == "ConnectorSmall";
        }

        // From the block's centre to the point where the magnet holds, m (read from the game's models).
        static double Reach(IMyShipConnector c)
        {
            return c.BlockDefinition.SubtypeId == "LargeBlockInsetConnectorSmall" ? 1.291 : 0.335;
        }

        void SendPort()
        {
            if (_port == null || _port.Closed || !_port.IsFunctional) { _hasPrev = false; return; }
            MatrixD m = _port.WorldMatrix;
            m.Translation = _port.GetPosition() + m.Forward * Reach(_port);
            Vector3D w = Vector3D.Zero, v = _port.CubeGrid.LinearVelocity;
            if (_ctl != null && !_ctl.Closed && _ctl.CubeGrid == _port.CubeGrid)
            {
                var sv = _ctl.GetShipVelocities();
                w = sv.AngularVelocity;
                v = sv.LinearVelocity + w.Cross(m.Translation - _ctl.CenterOfMass);
            }
            else if (_hasPrev && _t > _prevT)
            {
                w = (_prev.Forward.Cross(m.Forward) + _prev.Up.Cross(m.Up) + _prev.Right.Cross(m.Right)) * (0.5 / (_t - _prevT));
                v = (m.Translation - _prev.Translation) / (_t - _prevT);
            }
            _prev = m; _prevT = _t; _hasPrev = true;
            var hull = _port.CubeGrid.WorldVolume;
            IGC.SendBroadcastMessage(Channel + ".port",
                new MyTuple<MatrixD, Vector3D, Vector3D, Vector3D, double>(m, v, w, hull.Center, hull.Radius));
        }

        void Show()
        {
            var sb = new StringBuilder();
            sb.Append("ORBIT DRONE - BAZA\n");
            if (_port == null)
                sb.Append(_ports > 1 ? "Kilka malych connectorow: dopisz " + PortTag + " do nazwy portu\n"
                                     : "BRAK PORTU: potrzebny Small Inset Connector\n");
            else
            {
                sb.Append("Port: ").Append(_port.CustomName).Append('\n');
                if (!_port.IsWorking) sb.Append("PORT WYLACZONY / BEZ PRADU\n");
            }
            if (!_antenna) sb.Append("BRAK ANTENY z nadawaniem\n");
            sb.Append('\n');
            if (_heardT < 0) sb.Append("Dron: cisza\n");
            else
            {
                if (_t - _heardT > 15) sb.Append("Dron: CISZA od ").Append((int)(_t - _heardT)).Append(" s\n");
                sb.Append(_status).Append('\n');
            }
            string s = sb.ToString();
            for (int i = 0; i < _lcds.Count; i++) { _lcds[i].ContentType = VRage.Game.GUI.TextPanel.ContentType.TEXT_AND_IMAGE; _lcds[i].WriteText(s); }
            Echo(s);
            Echo("Komendy: dock attack stop auto safe boom");
            Echo("Czas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount);
        }
        //Copy to here
    }
}
