using System;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The channel of the base from Custom Data: a line DockChannel=name goes before the one in the script.</summary>
public class Tests9
{
    const string Def = Prog.TestDockChannel;

    static Drone Homing(World w, string customData)
    {
        var d = new Drone(w);
        d.Pb.V["CustomData"] = customData;
        d.Boot();
        d.Run(2);
        w.Tick("wroc");
        Assert.Equal("Home", d.State);
        d.Run(6);
        return d;
    }

    [Fact]
    public void Without_the_line_it_asks_on_the_channel_of_the_script()
    {
        var w = new World(); var d = Homing(w, "");
        Assert.NotEmpty(d.SentOn(Def + ".ask"));
    }

    [Theory]
    [InlineData("DockChannel=Zbig")]
    [InlineData("cos=1\n  dockchannel = Zbig  \r\nBaza=0;0;-2000;100")]
    public void With_the_line_it_asks_on_that_channel_only(string data)
    {
        var w = new World(); var d = Homing(w, data);
        Assert.NotEmpty(d.SentOn("Zbig.ask"));
        Assert.Empty(d.SentOn(Def + ".ask"));
    }

    [Theory]
    [InlineData("DockChannel=")]
    [InlineData("DockChannel=   ")]
    [InlineData("DockChannelX=Zbig")]
    public void An_empty_or_other_line_leaves_the_channel_of_the_script(string data)
    {
        var w = new World(); var d = Homing(w, data);
        Assert.NotEmpty(d.SentOn(Def + ".ask"));
        Assert.Empty(d.SentOn("Zbig.ask"));
    }

    [Fact]
    public void It_hears_the_base_on_its_channel_and_not_on_the_other()
    {
        var w = new World(); var d = Homing(w, "DockChannel=Zbig"); var b = new Base(w, new Vector3D(1000, 0, 0));
        b.Answer(d);                        // a base on the channel of the script: not ours
        d.Run(1);
        Assert.True(d.Prog.TestDockAge > 5, "it took the answer of a base on another channel");
        b.Answer(d, channel: "Zbig");
        d.Run(1);
        Assert.True(d.Prog.TestDockAge < 2, "it did not hear its own base: " + d.Prog.TestDockAge);
    }

    [Fact]
    public void The_place_of_the_base_written_to_Custom_Data_keeps_the_line()
    {
        var w = new World(); var d = Homing(w, "DockChannel=Zbig"); var b = new Base(w, new Vector3D(1000, 0, 0));
        for (int i = 0; i < 5; i++) { b.Answer(d, channel: "Zbig"); d.Run(1); }
        string data = d.Pb.Get<string>("CustomData");
        Assert.Contains(Prog.TestBaseKey + "=", data);
        Assert.Contains("DockChannel=Zbig", data);
        // After a Recompile with what it wrote itself: the same channel.
        var w2 = new World(); var d2 = Homing(w2, data);
        Assert.NotEmpty(d2.SentOn("Zbig.ask"));
    }

    [Theory]
    [InlineData("", Def)]
    [InlineData("DockChannel=Zbig", "Zbig")]
    public void The_screen_shows_the_channel_in_use(string data, string channel)
    {
        var w = new World(); var d = Homing(w, data);
        Assert.Contains("[kanal " + channel + "]", d.Panel);
    }
}
