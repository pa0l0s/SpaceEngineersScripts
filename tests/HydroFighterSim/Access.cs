using VRageMath;

namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.</summary>
    public partial class Program
    {
        public const string TestDockChannel = DockRadioChannel, TestCallChannel = CallChannel;
        public string TestState { get { return _st.ToString(); } }
        public const int TestCells = CellsMax;
        public bool TestAttached { get { return Attached; } }
        public static Color TestMood(int i) { return Moods[i]; }
        public void TestLock(long id) { _lockId = id; _scanNear = 2; _lock = _contacts.Find(c => c.Id == id); }
        public void TestDrop(long id) { _contacts.RemoveAll(c => c.Id == id); }
        public System.Collections.Generic.List<long> TestIds() { return _contacts.ConvertAll(c => c.Id); }
        public void TestHud(int kind) { Hud(kind); }
    }
}
