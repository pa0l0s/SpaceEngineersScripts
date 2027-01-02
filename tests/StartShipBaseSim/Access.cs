using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game;

namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.</summary>
    public partial class Program
    {
        // ---- CONFIG as the script has it now: the tests follow a changed setting
        public const string TestLogTag = MatLogTag;
        public static string TestLogEnd { get { return LogEnd; } }
        public static string TestLogTop { get { return LogTop; } }
        public const string TestIgnore = IgnoreTag;
        public const int TestLogDays = MatLogDays;
        public static bool TestMatLog { get { return MatLog; } }

        public const double TestGenOn = GenOnPct, TestGenOff = GenOffPct, TestGenMinBat = GenMinBat, TestO2Alarm = O2Alarm;
        public static bool TestGenControl { get { return GenControl; } }
        /// <summary>The generator decision on these readings: tank fill 0..1 (-1 = no such tank), ice kg, battery 0..1.</summary>
        public string TestGen(double h2, double o2, double iceKg, double battery) { _h2 = h2; _o2 = o2; _iceKg = iceKg; _batPct = battery; GenTick(); return _genWhy; }

        public string TestStorage { get { return Storage ?? ""; } }
        /// <summary>The whole log in memory: component and pieces, all days together.</summary>
        public SortedDictionary<string, double> TestLogAll()
        {
            var all = new SortedDictionary<string, double>();
            foreach (var d in _logCnt) foreach (var e in d) { double n; all.TryGetValue(e.Key, out n); all[e.Key] = n + e.Value; }
            return all;
        }

        public void TestClock(Func<DateTime> clock) { _clock = clock; }
        /// <summary>An order of the script, as Plan notes it.</summary>
        public void TestOrder(string component, double pieces) { LogAdd(component, pieces); }
        /// <summary>The materials measurement that runs every 10 s; it also keeps the log.</summary>
        public void TestMatTick() { MatTick(); }
        public double TestNeed(string ingot) { return Get(_matNeed, ingot); }
        public int TestAsms { get { return _asms.Count; } }
        public int TestLogDaysKept { get { return _logDay.Count; } }
        /// <summary>Pieces of a component in the log, all days together.</summary>
        public double TestLogged(string component) { double n = 0; foreach (var d in _logCnt) n += Get(d, component); return n; }

        /// <summary>Kg of an ingot in one piece of a component, by the recipes of the script.</summary>
        public double TestKg(string component, string ingot)
        {
            if (_recipes.Count == 0) ReadRecipes();
            foreach (var c in _recipes) if (c.Name == component) for (int k = 0; k < c.Ing.Length; k++) if (c.Ing[k] == ingot) return c.Kg[k];
            return 0;
        }

        /// <summary>The component of a blueprint, "" when the script has no recipe for it.</summary>
        public string TestName(MyDefinitionId blueprint) { if (_recipes.Count == 0) ReadRecipes(); var c = Find(blueprint); return c != null ? c.Name : ""; }

        /// <summary>Plenty of every ingot, nothing in stock: then the script orders for an assembler with an empty queue.</summary>
        public void TestPlan(IMyAssembler a, double sets, double ingotsKg)
        {
            if (_recipes.Count == 0) ReadRecipes();
            _have.Clear(); _ingots.Clear();
            foreach (var c in _recipes) foreach (var i in c.Ing) _ingots[i] = ingotsKg;
            foreach (var c in _recipes) c.Tried = false;
            Plan(a, sets);
        }
    }
}
