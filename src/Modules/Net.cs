using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Net: the common radio channel of the faction. Every message has the same form: sender, addressee (0 = everybody),
        // kind, text "key=value;key=value". What the kinds mean: docs/net-protocol.md.
        // The host calls NetTick once in every run and adds what listens to _netOn.
        // =====================================================================

        // ------- CONFIG -------
        const string NetChannel = "SWFNet";        // the same text in all scripts of the faction
        // ----------------------

        class NetMsg
        {
            public long From; public bool All; public string Kind;
            public readonly Dictionary<string, string> F = new Dictionary<string, string>();
            public string Get(string key) { string v; return F.TryGetValue(key, out v) ? v : ""; }
            public double Num(string key, double other) { double v; return NetNum(Get(key), out v) ? v : other; }
            public bool Vec(string key, out Vector3D v)
            {
                v = Vector3D.Zero;
                var p = Get(key).Split(',');
                return p.Length == 3 && NetNum(p[0], out v.X) && NetNum(p[1], out v.Y) && NetNum(p[2], out v.Z);
            }
        }

        IMyBroadcastListener _netIn;
        Action<NetMsg> _netOn;
        double _netT;                              // s, the clock of the module

        void NetTick(double dt)
        {
            _netT += dt;
            if (_netIn == null) _netIn = IGC.RegisterBroadcastListener(NetChannel);
            for (int i = 0; i < 20 && _netIn.HasPendingMessage; i++) NetHear(_netIn.AcceptMessage());
        }

        // The host reads the unicast listener (the port uses it too) and passes the messages here. false = not of this channel.
        bool NetHear(MyIGCMessage m)
        {
            if (m.Tag != NetChannel) return false;
            if (!(m.Data is MyTuple<long, long, string, string>)) return true;
            var d = (MyTuple<long, long, string, string>)m.Data;
            // The game says who really sent it.
            if (d.Item1 != m.Source || d.Item1 == Me.EntityId || d.Item2 != 0 && d.Item2 != Me.EntityId || d.Item3 == null || _netOn == null) return true;
            var msg = new NetMsg { From = d.Item1, All = d.Item2 == 0, Kind = d.Item3 };
            foreach (var f in (d.Item4 ?? "").Split(';')) { int k = f.IndexOf('='); if (k > 0) msg.F[f.Substring(0, k)] = f.Substring(k + 1); }
            _netOn(msg);
            return true;
        }

        // to: 0 = everybody. false = out of range.
        bool NetSend(long to, string kind, string text = "")
        {
            var d = new MyTuple<long, long, string, string>(Me.EntityId, to, kind, text);
            if (to != 0) return IGC.SendUnicastMessage(to, NetChannel, d);
            IGC.SendBroadcastMessage(NetChannel, d);
            return true;
        }

        // Numbers look the same whatever language the server speaks.
        static string NetPut(string key, double v) { return key + "=" + v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ";"; }
        static string NetPut(string key, Vector3D v)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return key + "=" + v.X.ToString("0.#", c) + "," + v.Y.ToString("0.#", c) + "," + v.Z.ToString("0.#", c) + ";";
        }
        static bool NetNum(string s, out double v)
        {
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        //Copy to here
    }
}
