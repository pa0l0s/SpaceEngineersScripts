using VRageMath;

namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.
    /// Private fields are read with World.Fld / Drone.F by name; here only what needs the private types of the script.</summary>
    public partial class Program
    {
        // ---- CONFIG as the script has it now: the tests follow a changed setting
        public const string TestDockChannel = DockRadioChannel, TestBaseKey = BaseKey, TestCalm = Calm, TestOrder = Order;
        public const double TestReadyCharge = ReadyCharge, TestHomeCharge = HomeCharge, TestDoomCharge = DoomCharge, TestSafeM = 200, TestConsentSec = ConsentSec,
            TestLaunchSec = LaunchSec, TestBoomSec = 5, TestCalmSec = CalmSec, TestAttackSec = AttackSec;
        public static bool TestSelfDestruct { get { return false; } }
        public static bool TestStatusLights { get { return StatusLights; } }
        public static bool TestAutoLaunch { get { return AutoLaunch; } }
        /// <summary>The colours of the lights: 0 green, 1 blue (free), 2 yellow, 3 orange, 4 red, 5 white.</summary>
        public static Color TestMood(int i) { return Moods[i]; }

        // ---- the state, by the name of St: "Idle", "Docked", "Leave", "Fight", "Home", "Dock", "Doomed"
        public string TestState { get { return _st.ToString(); } }
        public void TestEnter(string state) { Enter((St)System.Enum.Parse(typeof(St), state)); }
        public static int TestStNo(string state) { return (int)(St)System.Enum.Parse(typeof(St), state); }
        public static string TestStName(int no) { return ((St)no).ToString(); }

        // ---- private methods
        public string TestLoad() { return Load().ToString(); }
        public void TestReadBase() { ReadBase(); }
        public void TestNoteBase() { NoteBase(); }
        public void TestLights() { Lights(); }
        public void TestHud(int kind) { Hud(kind); }
        public void TestSlow() { Slow(); }
        public void TestMeasure() { Measure(); }
        public void TestStep() { Step(); }
        public string TestNotReady() { return NotReady(); }
        public string TestCant() { return Cant(); }
        public bool TestAttached { get { return Attached; } }
        public bool TestNearBase() { return true; }
        public double TestDockAge { get { return DockAge; } }
        public double TestStandDist(MatrixD port) { return StandDist(port); }
        public void TestH2Thrusters(bool on) { }      // all thrusters fly here; for the tests of FiteBriteDrone
        public const int TestCellsMax = CellsMax;
        public const double TestPilotGoneSec = PilotGoneSec;
        public bool TestSeated() { return Seated(); }
        public bool TestAnybody() { return Seated(); }
        public string TestNo() { return NoGuns(); }
        public static string TestShort(string name) { return Short(name); }
    }
}
