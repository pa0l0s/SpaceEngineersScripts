using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Share: the scanners of one faction tell each other what they see. Needs Net.cs and Scanner.cs.
        // Every ship and base sends what it has seen itself, and where it is; what it only heard is not passed on, so nothing goes in circles.
        // Host: _netOn += ShareHear once; ShareTick once a second, after ScanLook. Needs a radio antenna, or a connector between the two.
        // Message WIDZE, field lista: one entry for each grid, separated by |: id,x,y,z,vx,vy,vz,relation,type,name (docs/net-protocol.md).
        // =====================================================================

        // ------- CONFIG -------
        const double ShareSec = 2;                 // s between two messages about what this ship sees, 0 = tells nobody
        // ----------------------

        const string ByNet = "siec";
        double _shareT;

        void ShareTick(Vector3D vel)
        {
            if (ShareSec <= 0 || _time < _shareT) return;
            _shareT = _time + ShareSec;
            string t = "";
            foreach (var c in _contacts)
                if (c.By != ByNet && c.Id > 0 && _time - c.SeenT < 3) t += ShareOne(c.Id, Where(c), c.Vel, (int)c.Rel, (int)c.Type, c.Name);
            NetSend(0, "WIDZE", "lista=" + t + ShareOne(Me.CubeGrid.EntityId, Me.CubeGrid.WorldVolume.Center, vel, (int)MyRelationsBetweenPlayerAndBlock.Friends,
                (int)(Me.CubeGrid.GridSizeEnum == MyCubeSize.Large ? BigGrid : Boat), Me.CubeGrid.CustomName) + ";");
        }

        static string ShareOne(long id, Vector3D p, Vector3D v, int rel, int type, string name)
        {
            string t = id + ",";
            foreach (double d in new[] { p.X, p.Y, p.Z, v.X, v.Y, v.Z }) t += d.ToString("0.#", NetAny) + ",";
            return t + rel + "," + type + "," + (name ?? "").Replace(',', ' ').Replace('|', ' ').Replace(';', ' ').Replace('=', ' ') + "|";
        }

        void ShareHear(NetMsg m)
        {
            if (m.Kind != "WIDZE") return;
            foreach (var one in m.Get("lista").Split('|'))
            {
                var f = one.Split(',');
                long id; int rel, type;
                var n = new double[6];
                bool ok = f.Length == 10 && long.TryParse(f[0], out id);
                for (int i = 0; ok && i < 6; i++) ok = NetNum(f[i + 1], out n[i]);
                if (!ok || !long.TryParse(f[0], out id) || !int.TryParse(f[7], out rel) || !int.TryParse(f[8], out type)) continue;
                // The own eyes are better: what this ship has seen a moment ago, or is shooting at, stays.
                if (id == _lockId || _contacts.Exists(c => c.Id == id && c.By != ByNet && _time - c.SeenT < 3)) continue;
                See(new MyDetectedEntityInfo(id, f[9], (MyDetectedEntityType)type, null, MatrixD.Identity, new Vector3((float)n[3], (float)n[4], (float)n[5]),
                    (MyRelationsBetweenPlayerAndBlock)rel, new BoundingBoxD(new Vector3D(n[0], n[1], n[2]), new Vector3D(n[0], n[1], n[2])), 0), ByRay);
                var had = _contacts.Find(c => c.Id == id);
                if (had != null) had.By = ByNet;
            }
        }

        //Copy to here
    }
}
