using VRageMath;

namespace ScriptingClass
{
    /// <summary>The test side of the partial class: opens private members of the script to the tests. The game never sees this file.</summary>
    public partial class Program
    {
        public const string TestDockChannel = DockRadioChannel, TestCallChannel = CallChannel;
        public string TestState { get { return _st.ToString(); } }
        public bool TestAttached { get { return Attached; } }
        public static Color TestMood(int i) { return Moods[i]; }
        public void TestHud(int kind) { Hud(kind); }
    }
}
