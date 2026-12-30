namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.</summary>
    public partial class Program
    {
        // ---- CONFIG as the script has it now: the tests follow a changed setting
        public const string TestDockChannel = DockChannel, TestDroneChannel = DroneChannel, TestHoldChannel = HoldChannel, TestLostChannel = LostChannel,
            TestNetChannel = NetChannel, TestFoeChannel = LaserFoeChannel, TestIgnore = IgnoreTag, TestLcdTag = DockLcdTag;
        public const double TestRefreshSec = RefreshSec, TestLostShowSec = LostShowSec, TestLostSameSec = LostSameSec, TestRange = DroneRange,
            TestHelpChoose = HelpChoose, TestHelpWake = HelpWake, TestRepairScanSec = RepairScanSec, TestRepairWaitSec = RepairWaitSec;
        public const int TestLostKeep = LostKeep, TestRows = AtcRows;
        public static bool TestClearance { get { return DockCheckClearance; } }
        public static bool TestRepairAsk { get { return RepairAsk; } }
        public const double TestHelpEvery = HelpEvery;

        public int TestDocks { get { return _docks.Count; } }
        /// <summary>How many senders of warnings the script still remembers, to count their second word once.</summary>
        public int TestLostSeen { get { return _lostSeen.Count; } }
    }
}
