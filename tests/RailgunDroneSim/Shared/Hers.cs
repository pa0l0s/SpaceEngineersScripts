using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;

namespace ScriptingClass
{
    public partial class Program
    {
        /// <summary>The big guns of FiteBriteDrone, in place of Rail(): all but the small ones.</summary>
        static bool Hers(IMyUserControllableGun g) { return !(g is IMyLargeGatlingTurret || g is IMyLargeInteriorTurret || g is IMySmallGatlingGun); }
    }
}
