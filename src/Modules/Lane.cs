using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Lane: what this ship has on rotors and pistons, the ships docked to it, and what of it all stands in the way of a drone.
        // Host: _cons and _mech filled with the connectors and mechanical blocks of the ship, LaneShips, LaneLeft, LaneNew.
        // =====================================================================

        readonly List<IMyMechanicalConnectionBlock> _mech = new List<IMyMechanicalConnectionBlock>();   // from Refresh, like _cons
        readonly HashSet<IMyCubeGrid> _drGrids = new HashSet<IMyCubeGrid>();
        long _drSig;                           // who is docked where, to notice a change
        readonly HashSet<IMyCubeGrid> _drGuests = new HashSet<IMyCubeGrid>();   // grids of the ships docked here
        readonly List<IMyShipConnector> _drGCon = new List<IMyShipConnector>();                // and their connectors, rotors and pistons
        readonly List<IMyMechanicalConnectionBlock> _drGMech = new List<IMyMechanicalConnectionBlock>();

        readonly List<IMyShipConnector> _drGone = new List<IMyShipConnector>();                // of the known ships that are away

        // The sphere the drone flies round: with everything on pistons, rotors and hinges and with the ships docked here.
        // self: the ship that asks, it does not stand in its own way.
        BoundingSphereD DroneHull(IMyCubeGrid g, IMyCubeGrid self)
        {
            DroneParts();
            var hull = g.WorldVolume;
            foreach (var o in _drGrids) if (o.IsSameConstructAs(g)) { var b = o.WorldVolume; hull.Radius = Math.Max(hull.Radius, Vector3D.Distance(hull.Center, b.Center) + b.Radius); }
            foreach (var o in _drGuests) { if (IsPart(o, self)) continue; var b = o.WorldVolume; hull.Radius = Math.Max(hull.Radius, Vector3D.Distance(hull.Center, b.Center) + b.Radius); }
            return hull;
        }

        bool IsPart(IMyCubeGrid o, IMyCubeGrid ship) { return ship != null && (o == ship || o.IsSameConstructAs(ship)); }

        void DroneParts()
        {
            _drGrids.Clear();
            for (int i = 0; i < _mech.Count; i++)
            {
                if (_mech[i].Closed) continue;
                _drGrids.Add(_mech[i].CubeGrid);
                if (_mech[i].TopGrid != null) _drGrids.Add(_mech[i].TopGrid);
            }
        }

        // Who is docked to this ship and to the ships docked here. Only looks at the blocks it already knows.
        long DroneSig()
        {
            long sig = LaneShips();
            for (int k = 0; k < 2; k++)
            {
                var l = k == 0 ? _cons : _drGCon;
                for (int i = 0; i < l.Count; i++)
                {
                    if (l[i].Closed || l[i].Status != Locked) continue;
                    var o = l[i].OtherConnector;
                    sig = sig * 31 + i + (o != null ? o.EntityId : 1);
                }
                sig = sig * 31 + 7;
            }
            for (int i = 0; i < _drGMech.Count; i++)
                sig = sig * 31 + (_drGMech[i].Closed || _drGMech[i].TopGrid == null ? 1 : _drGMech[i].TopGrid.EntityId);
            return sig;
        }

        // Somebody docked or left: collects the grids of all the ships that hang on this one. True = it changed.
        bool DroneGuests()
        {
            if (DroneSig() == _drSig) return false;
            _drGuests.Clear();
            // Straight from the connectors: the blocks of a ship of another player are not on the list below.
            for (int i = 0; i < _cons.Count; i++)
            {
                if (_cons[i].Closed || _cons[i].Status != Locked) continue;
                var o = _cons[i].OtherConnector;
                if (o != null && !o.IsSameConstructAs(Me)) _drGuests.Add(o.CubeGrid);
            }
            // What the ships have on pistons and rotors, and the ships docked to them.
            var con = _drGCon;
            var mech = _drGMech;
            GridTerminalSystem.GetBlocksOfType(con, b => !b.IsSameConstructAs(Me));
            GridTerminalSystem.GetBlocksOfType(mech, b => !b.IsSameConstructAs(Me));
            // A ship that has just let go may still be on the lists: it must not stand in its own way.
            _drGone.Clear();
            for (int i = 0; i < con.Count; i++) if (LaneLeft(con[i])) _drGone.Add(con[i]);
            for (int i = 0; i < con.Count; i++)
            {
                if (DroneGone(con[i])) continue;
                _drGuests.Add(con[i].CubeGrid);
                var o = con[i].Status == Locked ? con[i].OtherConnector : null;
                if (o != null && !o.IsSameConstructAs(Me)) _drGuests.Add(o.CubeGrid);
            }
            for (int i = 0; i < mech.Count; i++) if (!DroneGone(mech[i])) { _drGuests.Add(mech[i].CubeGrid); if (mech[i].TopGrid != null) _drGuests.Add(mech[i].TopGrid); }
            _drSig = DroneSig();
            LaneNew();
            return true;
        }

        bool DroneGone(IMyTerminalBlock b)
        {
            for (int i = 0; i < _drGone.Count; i++) if (b.IsSameConstructAs(_drGone[i])) return true;
            return false;
        }

        // Where the grid stands in the lane of the ship (the drone: 2.5 m wide), with a margin. box: the whole box of the grid counts, not its single blocks.
        // been: the drone fits there, turned as it was, so the blocks beside the lane do not count over the length of the drone.
        // turned: a grid that stands askew is looked at more closely instead of taking its box, as long as the run has instructions left.
        // own: the grid of the connector. A block diagonally beside the connector is no obstacle: the drone is as wide as one block and comes in square to the grid.
        void DroneLane(IMyCubeGrid g, MatrixD m, double end, bool box, bool been, ref double b0, ref double b1, bool own = false, double half = 1.25, double len = 5.5, bool turned = false)
        {
            // The lane in the axes of the grid: between t0 and t1 it runs through the box of the grid.
            MatrixD inv = MatrixD.Transpose(g.WorldMatrix.GetOrientation());
            Vector3D a = Vector3D.TransformNormal(m.Translation - g.WorldMatrix.Translation, inv), d = Vector3D.TransformNormal(m.Forward, inv);
            Vector3D r = Vector3D.TransformNormal(m.Right, inv), w = Vector3D.TransformNormal(m.Up, inv);
            double s = g.GridSize, t0 = 0.2, t1 = end;
            Vector3D lo = ((Vector3D)g.Min - 0.5) * s - half - 0.75, hi = ((Vector3D)g.Max + 0.5) * s + half + 0.75;
            for (int k = 0; k < 3; k++)
            {
                double ak = a.GetDim(k), dk = d.GetDim(k), l = lo.GetDim(k), h = hi.GetDim(k);
                if (Math.Abs(dk) < 1e-6) { if (ak < l || ak > h) return; continue; }
                double u = (l - ak) / dk, v = (h - ak) / dk;
                t0 = Math.Max(t0, Math.Min(u, v)); t1 = Math.Min(t1, Math.Max(u, v));
            }
            if (t0 > t1) return;
            // A part turned on a rotor or hinge: its cells lie askew to the lane, so its box counts.
            bool skew = d.AbsMax() < 0.9999 || r.AbsMax() < 0.9999;
            if (box || skew && !turned) { b0 = Math.Min(b0, t0); b1 = Math.Max(b1, t1); return; }
            int n = (int)Math.Ceiling((half + 0.45) / 1.7 - 1e-6);     // half: half of the width of the ship
            if (skew) n *= 2;
            r *= (half + 0.45) / n; w *= (half + 0.45) / n;
            for (double t = t0; ; t = Math.Min(t + (skew ? 0.8 : 1.2), t1))          // the cells are 2.5 m: none slips through
            {
                if (skew && Runtime.CurrentInstructionCount > 25000) { b0 = Math.Min(b0, t); b1 = Math.Max(b1, t1); return; }
                for (int i = -n; i <= n; i++)
                    for (int j = -n; j <= n; j++)
                        if (!(been && t < len && (i != 0 || j != 0)) && !(own && t < 2.4 && i != 0 && j != 0) && g.CubeExists(Vector3I.Round((a + d * t + r * i + w * j) / s)))
                        {
                            b0 = Math.Min(b0, t - 1.2); b1 = Math.Max(b1, t + 1.2);
                        }
                if (t >= t1) return;
            }
        }

        //Copy to here
    }
}
