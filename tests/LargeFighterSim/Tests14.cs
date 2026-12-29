using Sandbox.ModAPI.Ingame;
using Xunit;

/// <summary>After the final review: the Echo line keeps the heaviest run.</summary>
public class Peak14
{
    readonly World w = new World();

    [Fact(DisplayName = "t14 Echo: instr. pokazuje ostatni przebieg i najwyzszy od startu (max)")]
    public void PeakIsKept()
    {
        var pb = w.Add<IMyProgrammableBlock>("pb");
        w.Boot(pb);
        w.RuntimeOf(pb).V["CurrentInstructionCount"] = 1234;
        w.Sec(1);
        Assert.Contains("instr. 1234 (max 1234)", w.Echo(pb));
        w.RuntimeOf(pb).V["CurrentInstructionCount"] = 10;
        w.Sec(1);
        Assert.Contains("instr. 10 (max 1234)", w.Echo(pb));
    }
}
