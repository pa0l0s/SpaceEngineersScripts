using System;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>A drone moved to another base: it remembers the old one, and has to let her go by itself.</summary>
public class Tests10
{
    const long Old = 777;

    [Fact]
    public void Standing_still_it_forgets_a_base_that_is_silent_and_takes_the_new_one()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Boot(); d.Run(1);
        d.Set("_dpHome", Old);
        Assert.Equal("Idle", d.State);
        // The new base answers at once, and the drone does not take it: she is not the one it remembers.
        b.Answer(d); d.Run(4);
        Assert.Equal(Old, d.F<long>("_dpHome"));     // 4 s: a standing drone runs every 100 ticks
        Assert.True(d.Prog.TestDockAge > 5);
        d.Run(Prog.TestHomeForget + 2);
        Assert.Equal(0, d.F<long>("_dpHome"));
        b.Answer(d); d.Run(4);
        Assert.Equal(b.Id, d.F<long>("_dpHome"));
        Assert.True(d.Prog.TestDockAge < 5);
    }

    [Fact]
    public void A_base_that_answers_is_kept()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Boot(); d.Run(1);
        b.Answer(d); d.Run(4);
        Assert.Equal(b.Id, d.F<long>("_dpHome"));
        var other = new Base(w, new Vector3D(-1000, 0, 0)); other.Id = Old;
        for (int i = 0; i < Prog.TestHomeForget * 2; i++) { other.Answer(d); b.Answer(d); d.Run(1); }
        Assert.Equal(b.Id, d.F<long>("_dpHome"));
    }

    [Fact]
    public void Put_into_a_port_of_another_base_by_hand_it_forgets_the_old_one()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot(); d.Run(1);
        d.Set("_dpHome", Old);
        d.Run(Prog.TestHomeForget + 2);
        Assert.Equal("Docked", d.State);
        Assert.Equal(0, d.F<long>("_dpHome"));
        b.Answer(d); d.Run(4);
        Assert.Equal(b.Id, d.F<long>("_dpHome"));
    }

    [Fact]
    public void In_a_fight_far_away_the_base_is_not_forgotten()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(1);
        w.Tick("atak");
        Assert.Equal("Fight", d.State);
        d.Set("_dpHome", Old);
        d.Run(Prog.TestHomeForget * 2);
        if (d.State == "Fight") Assert.Equal(Old, d.F<long>("_dpHome"));
    }
}
