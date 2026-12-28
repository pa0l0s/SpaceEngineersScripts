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
            public long Id(string key) { long v; return long.TryParse(Get(key), out v) ? v : 0; }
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
        static readonly System.Globalization.CultureInfo NetAny = System.Globalization.CultureInfo.InvariantCulture;
        static string NetPut(string key, double v) { return key + "=" + v.ToString("0.##", NetAny) + ";"; }
        static string NetPut(string key, Vector3D v)
        {
            return key + "=" + v.X.ToString("0.#", NetAny) + "," + v.Y.ToString("0.#", NetAny) + "," + v.Z.ToString("0.#", NetAny) + ";";
        }
        static bool NetNum(string s, out double v)
        {
            return double.TryParse(s, System.Globalization.NumberStyles.Float, NetAny, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        //Copy to here
    }
}
