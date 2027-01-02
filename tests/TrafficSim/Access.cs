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
        public const double TestStockKeep = StockKeep, TestStockEvery = StockEvery, TestStockSaySec = StockSaySec, TestStockMost = StockMost;
        public static bool TestStockOn { get { return StockOn; } }

        public const double TestCpuMs = CpuMs, TestIdleSec = IdleSec;
        public const int TestCpuSkipMax = CpuSkipMax;
        public const double TestRoomWide = RoomWide, TestRoomDeep = RoomDeep;
        public const int TestRoomProbes = RoomProbes;
        /// <summary>The last run did its work: it was not left out for the load or because nothing goes on.</summary>
        public bool TestWorked { get { return _fullT == _time; } }
        public bool TestBusy { get { return _busy; } }
        public double TestClock { get { return _time; } }
        public double TestNetClock { get { return _netT; } }

        public int TestDocks { get { return _docks.Count; } }
        /// <summary>How many senders of warnings the script still remembers, to count their second word once.</summary>
        public int TestLostSeen { get { return _lostSeen.Count; } }
    }
}
