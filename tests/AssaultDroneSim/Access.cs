using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRageMath;

namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.
    /// Private fields are read with World.Fld / Drone.F by name; here only what needs the private types of the script.</summary>
    public partial class Program
    {
        // ---- CONFIG as the script has it now: the tests follow a changed setting
        public const string TestDockChannel = DockRadioChannel, TestCallChannel = CallChannel, TestReportChannel = ReportChannel, TestBaseKey = BaseKey,
            TestAmmoBlueprints = AmmoBlueprints, TestCalm = Calm, TestOrder = Order;
        public const int TestCallTimes = CallTimes;
        public const double TestCallSec = CallSec, TestCallAgainM = CallAgainM, TestCallM = CallM, TestSeekWait = SeekWait, TestSeekSec = SeekSec, TestKeepM = KeepM,
            TestReadyCharge = ReadyCharge, TestHomeCharge = HomeCharge, TestDoomCharge = DoomCharge, TestSafeM = SafeM, TestQuietRange = QuietRange, TestConsentSec = ConsentSec,
            TestLaunchSec = LaunchSec, TestBoomSec = BoomSec, TestCalmSec = CalmSec;
        public static double[] TestSeekRanges { get { return SeekRanges; } }
        public static double TestNeutralSec { get { return NeutralSec; } }
        public static bool TestResume { get { return Resume; } }
        public static bool TestCallOthers { get { return CallOthers; } }
        public static bool TestSelfDestruct { get { return SelfDestruct && LostBoom; } }
        public static bool TestStatusLights { get { return StatusLights; } }
        public static bool TestOrderAmmo { get { return OrderAmmo; } }
        public static bool TestDiscreet { get { return Discreet; } }
        public static bool TestAutoLaunch { get { return AutoLaunch; } }
        /// <summary>The colours of the lights: 0 green, 1 blue, 2 yellow, 3 orange, 4 red.</summary>
        public static Color TestMood(int i) { return Moods[i]; }

        // ---- the state, by the name of St: "Idle", "Docked", "Leave", "Fight", "Home", "Dock", "Doomed", "Back", "Patrol"
        public string TestState { get { return _st.ToString(); } }
        public void TestEnter(string state) { Enter((St)System.Enum.Parse(typeof(St), state)); }
        public static int TestStNo(string state) { return (int)(St)System.Enum.Parse(typeof(St), state); }
        public static string TestStName(int no) { return ((St)no).ToString(); }

        // ---- private methods
        public string TestLoad() { return Load().ToString(); }
        public void TestReadBase() { ReadBase(); }
        public void TestNoteBase() { NoteBase(); }
        public void TestReport(string why) { Report(why); }
        public void TestNote() { Note(); }
        public void TestCalls() { Calls(); }
        public void TestLights() { Lights(); }
        public void TestSlow() { Slow(); }
        public void TestMeasure() { Measure(); }
        public void TestStep() { Step(); }
        public Vector3D TestAvoid(Vector3D want) { return Avoid(want); }
        public bool TestBlueprint(IMyAssembler a, string item, out MyDefinitionId id) { return Blueprint(a, item, out id); }
        public string TestNotReady() { return NotReady(); }
        public string TestCant() { return Cant(); }
        public bool TestAttached { get { return Attached; } }
        public bool TestNearBase() { return NearBase(); }
        public double TestDockAge { get { return DockAge; } }
        public const double TestHomeForget = HomeForget;
        public static string TestShort(string name) { return Short(name); }
    }
}
