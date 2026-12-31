using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Stock: ships say by radio what they will take from this base (ammunition, parts), also on their way home.
        // The assemblers of this grid make what is short, and what they made is moved to the containers.
        // Needs Net.cs. The message ZAPAS: docs/net-protocol.md.
        // Host: _netOn += StockHear once, StockTick(time) in every run, StockText() for the screen. The host runs NetTick and
        // passes the unicast messages to NetHear, and gives Ours(block) and IgnoreTag.
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool StockOn = true;       // ships ask for ammunition and parts (ZAPAS): the assemblers of this grid make what is short
        const double StockKeep = 60;               // s: a wish that is not said again counts this long. What is in a queue by then stays there
        const double StockEvery = 5;               // s between two looks at the stores and the queues
        const double StockSaySec = 10;             // s at least between two answers to one ship about what cannot be made
        const double StockMost = 5000;             // pieces of one thing for one ship at most: a slip of the pen in a wish must not eat all the ingots
        const int StockPrints = 300;               // the names of the blueprints of ammunition begin with a number (Position0120_...): the highest
                                                   // one that is tried. The game ends at 230; the API does not say which blueprint makes a thing
        // ----------------------

        class StockWish { public double T, SaidT = -1e9; public readonly Dictionary<MyItemType, double> N = new Dictionary<MyItemType, double>(); }
        class StockItem
        {
            public MyItemType Type; public MyDefinitionId Print;
            public bool Known, None, Shut;         // the blueprint is found; nothing here can make it; those that can take no orders now
            public int Try; public double AgainT;  // the next number to try; when to look for the blueprint once more
            public double Want, Have, Queued;
        }
        readonly Dictionary<long, StockWish> _skWish = new Dictionary<long, StockWish>();
        readonly Dictionary<MyItemType, StockItem> _skItem = new Dictionary<MyItemType, StockItem>();
        readonly List<StockItem> _skNow = new List<StockItem>();      // those somebody wants now
        readonly List<IMyAssembler> _skAsm = new List<IMyAssembler>();
        readonly List<IMyCargoContainer> _skBox = new List<IMyCargoContainer>();
        readonly List<MyProductionItem> _skQueue = new List<MyProductionItem>();
        readonly List<int> _skLoad = new List<int>();                 // of each assembler: how long its queue is, -1 = it takes no orders
        readonly List<long> _skOld = new List<long>();
        double _skT = -1e9, _skLookT = -1e9, _skTime;

        // "lista=AmmoMagazine/LargeCalibreAmmo:100,Component/SteelPlate:300": how many of each are to lie here for this ship.
        // A new list takes the place of the one before. The full name of the type (MyObjectBuilder_...) is read too; no type = a part.
        void StockHear(NetMsg m)
        {
            if (!StockOn || m.Kind != "ZAPAS" || !m.F.ContainsKey("lista")) return;
            StockWish w;
            if (!_skWish.TryGetValue(m.From, out w)) { if (_skWish.Count >= 20) return; _skWish[m.From] = w = new StockWish(); }
            w.T = _skTime; w.N.Clear();
            foreach (var f in m.Get("lista").Split(','))
            {
                int k = f.LastIndexOf(':');
                double n;
                if (k <= 0 || w.N.Count >= 40 || !NetNum(f.Substring(k + 1), out n) || n < 1) continue;
                string t = f.Substring(0, k).Trim();
                if (t.StartsWith("MyObjectBuilder_")) t = t.Substring(16);
                if (t.IndexOf('/') < 0) t = "Component/" + t;
                MyDefinitionId id;
                if (!MyDefinitionId.TryParse("MyObjectBuilder_" + t, out id)) continue;
                w.N[id] = Math.Min(Math.Floor(n), StockMost);
            }
            _skT = -1e9;                            // looked at in this run
        }

        void StockTick(double time)
        {
            _skTime = time;
            if (!StockOn || _skWish.Count == 0) return;
            if (time - _skT < StockEvery)
            {
                // The blueprint of one thing, a few names in a run.
                for (int i = 0; i < _skNow.Count; i++) if (!_skNow[i].Known && _skNow[i].Try <= StockPrints) { StockFind(_skNow[i]); return; }
                return;
            }
            _skT = time;
            _skOld.Clear();
            foreach (var p in _skWish) if (time - p.Value.T > StockKeep || p.Value.N.Count == 0) _skOld.Add(p.Key);
            for (int i = 0; i < _skOld.Count; i++) _skWish.Remove(_skOld[i]);
            if (time - _skLookT > 30)
            {
                _skLookT = time;
                GridTerminalSystem.GetBlocksOfType(_skAsm, a => Ours(a) && !a.CustomName.Contains(IgnoreTag));
                GridTerminalSystem.GetBlocksOfType(_skBox, c => Ours(c) && !c.CustomName.Contains(IgnoreTag));
            }
            foreach (var it in _skNow) it.Want = 0;
            _skNow.Clear();
            foreach (var w in _skWish.Values)
                foreach (var n in w.N)
                {
                    StockItem it;
                    if (!_skItem.TryGetValue(n.Key, out it)) { if (_skItem.Count >= 80) continue; _skItem[n.Key] = it = new StockItem { Type = n.Key }; }
                    if (it.Want == 0) { _skNow.Add(it); it.Have = it.Queued = 0; }
                    it.Want += n.Value;
                }
            if (_skNow.Count == 0) return;

            // What lies where no conveyor leads to a port is of no use to a ship: it does not count. Without a port everything does.
            _skPort.Clear();
            GridTerminalSystem.GetBlocksOfType(_skCon, c => Ours(c) && c.IsFunctional && !c.CustomName.Contains(IgnoreTag));
            for (int i = 0; i < _skCon.Count; i++) { var inv = _skCon[i].GetInventory(); if (inv != null) _skPort.Add(inv); }
            _skLoad.Clear();
            for (int i = 0; i < _skAsm.Count; i++)
            {
                var a = _skAsm[i];
                _skLoad.Add(-1);
                if (!Ours(a)) continue;
                var made = a.OutputInventory;
                bool moved = false;
                foreach (var it in _skNow)
                {
                    var have = made.FindItem(it.Type);
                    if (!have.HasValue) continue;
                    // The game leaves what an assembler made in it until it is nearly full: into a container, where every ship finds it.
                    for (int b = 0; !moved && b < _skBox.Count; b++)
                    {
                        var to = Ours(_skBox[b]) ? _skBox[b].GetInventory() : null;
                        if (to == null || !made.CanTransferItemTo(to, it.Type) || !to.CanItemsBeAdded(have.Value.Amount, it.Type) || !StockNear(to, it.Type)) continue;
                        moved = made.TransferItemTo(to, have.Value);
                    }
                    if (StockNear(made, it.Type)) it.Have += (double)made.GetItemAmount(it.Type);
                }
                if (a.Mode != MyAssemblerMode.Assembly) continue;
                a.GetQueue(_skQueue);
                foreach (var q in _skQueue) foreach (var it in _skNow) if (it.Known && q.BlueprintId == it.Print) it.Queued += (double)q.Amount;
                // One that repeats its queue would make it for ever; one that only helps gets its work from another one. The survival kit is slow.
                if (a.IsWorking && !a.Repeating && !a.CooperativeMode && !a.BlockDefinition.TypeIdString.Contains("SurvivalKit")) _skLoad[i] = _skQueue.Count;
            }
            for (int b = 0; b < _skBox.Count; b++)
            {
                var inv = Ours(_skBox[b]) ? _skBox[b].GetInventory() : null;
                if (inv != null) foreach (var it in _skNow) if (StockNear(inv, it.Type)) it.Have += (double)inv.GetItemAmount(it.Type);
            }

            foreach (var it in _skNow)
            {
                if (!it.Known && it.Try > StockPrints && time >= it.AgainT) it.Try = 0;      // an assembler may have been built since
                it.None = !it.Known && it.Try > StockPrints; it.Shut = false;
                double miss = Math.Ceiling(it.Want - it.Have - it.Queued);
                if (!it.Known || miss <= 0) continue;
                int best = -1;
                for (int i = 0; i < _skAsm.Count; i++)
                    if (_skLoad[i] >= 0 && (best < 0 || _skLoad[i] < _skLoad[best]) && _skAsm[i].CanUseBlueprint(it.Print)) best = i;
                if (best < 0) { it.Shut = true; continue; }       // one of them knows the blueprint: switched off, in a loop, helping. That may pass
                _skAsm[best].AddQueueItem(it.Print, (MyFixedPoint)miss);
                it.Queued += miss; _skLoad[best]++;
            }

            // Told only what will never be made here: no assembler knows a blueprint for it. Whether the ingots are there nobody knows.
            foreach (var w in _skWish)
            {
                string t = "";
                foreach (var n in w.Value.N) { StockItem it; if (_skItem.TryGetValue(n.Key, out it) && it.None) t += (t.Length > 0 ? "," : "") + StockName(it.Type); }
                if (t.Length > 0 && time - w.Value.SaidT >= StockSaySec && NetSend(w.Key, "ZAPAS", "brak=" + t + ";")) w.Value.SaidT = time;
            }
        }

        readonly List<IMyShipConnector> _skCon = new List<IMyShipConnector>();
        readonly List<IMyInventory> _skPort = new List<IMyInventory>();
        bool StockNear(IMyInventory from, MyItemType t)
        {
            for (int i = 0; i < _skPort.Count; i++) if (from.CanTransferItemTo(_skPort[i], t)) return true;
            return _skPort.Count == 0;
        }

        static string StockName(MyItemType t) { return t.TypeId.Substring(t.TypeId.IndexOf('_') + 1) + "/" + t.SubtypeId; }

        // The names of the game: SteelPlate, ConstructionComponent, Position0120_LargeCalibreAmmo, Position0080_NATO_25x184mmMagazine.
        void StockFind(StockItem it)
        {
            string k = it.Type.SubtypeId;
            for (int end = it.Try + 20; !it.Known && it.Try < end && it.Try <= StockPrints; it.Try++)
                for (int n = 0; !it.Known && n < 4; n++)
                {
                    string name = n == 0 ? k : n == 1 ? k + "Component" : n == 2 ? k + "Magazine" : k.Replace("_Mag", "Magazine");
                    if (n == 3 && name == k || !MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + (it.Try > 0 ? "Position" + it.Try.ToString("0000") + "_" : "") + name, out it.Print)) continue;
                    for (int i = 0; !it.Known && i < _skAsm.Count; i++) it.Known = Ours(_skAsm[i]) && _skAsm[i].CanUseBlueprint(it.Print);
                }
            if (it.Known || it.Try > StockPrints) { it.AgainT = _skTime + 60; _skT = -1e9; }
        }

        // For the screen: what the ships wait for.
        string StockText()
        {
            string t = "";
            int more = 0;
            foreach (var it in _skNow)
            {
                if (it.Want <= 0) continue;
                if (t.Length > 90) { more++; continue; }
                t += (t.Length > 0 ? ", " : "") + it.Type.SubtypeId + " " + Math.Min(it.Have, it.Want).ToString("0") + "/" + it.Want.ToString("0")
                    + (it.None ? " nie zrobie" : it.Shut ? " montownie nie biora zlecen" : !it.Known ? " szukam receptury" : it.Queued > 0 ? " +" + it.Queued.ToString("0") + " w kolejce" : "");
            }
            return t.Length == 0 ? "" : "ZAPAS dla statkow: " + t + (more > 0 ? " i " + more + " innych" : "");
        }

        //Copy to here
    }
}
