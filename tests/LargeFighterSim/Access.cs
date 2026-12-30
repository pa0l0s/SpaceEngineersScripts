namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private static functions of the script to the unit tests. The game never sees this file.
    /// One line per function: public static double TestX(double a) { return X(a); }</summary>
    public partial class Program
    {
        public static string TestPlain(string s) { return Plain(s); }
        public bool TestOk(Sandbox.ModAPI.Ingame.IMyTerminalBlock b) { return Ok(b); }
        public static string TestShort(string s) { return Short(s); }
        public static string TestSideOf(VRageMath.Vector3D dir, VRageMath.MatrixD axes) { return SideOf(dir, axes); }
        public static string TestBaseName(string type, string subtype, string side, double off, string name) { return BaseName(type, subtype, side, off, name); }
        public static void TestNumber(System.Collections.Generic.List<Sandbox.ModAPI.Ingame.IMyTerminalBlock> group, string name, bool always,
            System.Collections.Generic.HashSet<string> taken)
        {
            var names = new System.Collections.Generic.Queue<System.Collections.Generic.KeyValuePair<Sandbox.ModAPI.Ingame.IMyTerminalBlock, string>>();
            Number(group, name, always, taken, names);
            foreach (var n in names) n.Key.CustomName = n.Value;
        }
        public void TestSetup() { Setup(); }
        public static double TestStopDist(VRageMath.Vector3D v, VRageMath.Vector3D g, double[] push, double mass) { double sec; return StopDist(v, g, push, mass, out sec); }
        public static string TestBar(string label, double part) { return Bar(label, part); }
        public string TestHeld() { return Held(); }
        public bool TestFight { get { return Fight; } }
        public static bool TestAwayNow(bool was, bool somebody, bool eye, bool flying, double alone) { return AwayNow(was, somebody, eye, flying, alone); }
        public static string TestFleeName(bool flying, bool on, bool away, bool eye, string held, bool def, bool never, bool move)
        {
            return FleeName(flying, on, away, eye, held, def, never, move);
        }
        public static int TestLightState(bool flee, bool hit, bool foe, bool low, bool repair, bool docked) { return LightState(flee, hit, foe, low, repair, docked); }
        public bool TestFleeing() { return Fleeing(); }
        public static bool TestEngineWanted(bool on, double bat, double h2) { return EngineWanted(on, bat, h2); }
        public static bool TestLow(double value, double at, double back, bool was) { return Low(value, at, back, was); }
        public static double TestTiltMax(double mass, double g, double push) { return TiltMax(mass, g, push); }
        public static VRageMath.Vector3D TestRighting(VRageMath.Vector3D sky, double target, double acc) { return Righting(sky, target, acc); }
        public static double TestLevelSpeed(double angle, double acc) { return LevelSpeed(angle, acc); }
        public static double TestLearn(double acc, double seen, bool sure = false) { return Learn(acc, seen, sure); }
        public static void TestProject(VRageMath.Vector3D v, double range, VRageMath.Vector2 mid, float rx, bool mirror, out VRageMath.Vector2 foot, out VRageMath.Vector2 tip)
        {
            Project(v, range, mid, rx, mirror, out foot, out tip);
        }
        public static double TestScanRange(double far, double was = 0) { return ScanRange(far, was); }
        public static VRageMath.Color TestTint(Sandbox.ModAPI.Ingame.MyDetectedEntityType type, VRage.Game.MyRelationsBetweenPlayerAndBlock who, double gunAge, double age)
        {
            return Tint(type, who, gunAge, age);
        }
        public static bool TestStartsOff(Sandbox.ModAPI.Ingame.IMyTerminalBlock b, bool welders, bool projs) { return StartsOff(b, welders, projs); }
        public static bool TestMayShoot(bool aimed, double far, double range) { return MayShoot(aimed, far, range); }
        public static bool TestFlag(string data, int i, bool was) { return Flag(data, i, was); }
        public object TestNearest() { return Nearest(); }
        public void TestReadStock(string list) { ReadStock(list); }
        public string TestRepairNo() { return RepairNo(); }
        public static int TestListSample(int list, int blocks) { return ListSample(list, blocks); }
        public static bool TestDue(bool on, bool sits, bool all, int second, int mine) { return Due(on, sits, all, second, mine); }
        public static int TestMarkAt(string data, string mark) { return MarkAt(data, mark); }
        public string TestFleeState() { return FleeState(); }
        public string TestSide(VRage.Game.ModAPI.Ingame.IMyCubeBlock b) { return Side(b); }
    }
}
