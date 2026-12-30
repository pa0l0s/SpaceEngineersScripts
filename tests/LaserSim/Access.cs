using VRageMath;

namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.
    /// Private fields are read with Side.F by name.</summary>
    public partial class Program
    {
        // ---- CONFIG as the script has it now: the tests follow a changed setting
        public const double TestSay = LaserSay, TestTry = LaserTry, TestLose = LaserLose, TestSpare = LaserSpare, TestPad = LaserPad, TestApart = LaserApart,
            TestAsk = LaserAsk, TestDrift = LaserDrift, TestFoeSec = LaserFoeSec, TestFoeOld = LaserFoeOld, TestRefreshSec = RefreshSec;
        public const string TestBaseWord = BaseWord;
        public static bool TestTwo { get { return LaserTwo; } }

        public void TestFoe(long id, Vector3D at, Vector3D vel, string name) { LaserFoe(id, at, vel, name); }
        public string TestText { get { return LaserText(); } }
        public int TestWaiting { get { return _llWait.Count; } }
    }
}
