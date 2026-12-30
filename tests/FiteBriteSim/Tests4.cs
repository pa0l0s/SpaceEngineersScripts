using System;
using System.Collections.Generic;
using System.Linq;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The base does not answer, and a drone that cannot fly: when the warhead goes off and when it stays quiet.</summary>
public class Tests4
{
    static Drone Homing(World w, string customData = "")
    {
        var d = new Drone(w);
        d.Pb.V["CustomData"] = customData;
        d.Boot();
        d.Run(2);
        w.Tick("wroc");
        Assert.Equal("Home", d.State);
        return d;
    }

    [Fact]
    public void With_the_place_from_Custom_Data_it_flies_back_into_reach_first()
    {
        var centre = new Vector3D(0, 0, -3000);
        var w = new World(); var d = Homing(w, Prog.TestBaseKey + "=0;0;-3000;100");
        d.Run(5);
        Assert.Equal("wracam w zasieg bazy", d.F<string>("_why"));
        double closest = double.MaxValue;
        d.Run(150, i => closest = Math.Min(closest, Vector3D.Distance(w.Pos, centre)));
        Assert.Equal("Home", d.State);
        double off = Vector3D.Distance(w.Pos, centre);
        Assert.InRange(off, 100 + 100, 100 + 150 + 30);    // beside the sphere round her, never in it
        Assert.True(closest > 100 + 50, "it flew to " + closest + " m of her middle");
        Assert.True(w.Vel.Length() < 1, "it does not stand: " + w.Vel.Length() + " m/s");
        Assert.Equal("czekam na sygnal portu", d.F<string>("_why"));
    }

    // ---- a drone that cannot fly

    static Drone Broken(World w, Base b, bool answers, out int booms)
    {
        var d = Homing(w);
        d.GyrosWork(false);
        d.Run(30, i => { if (answers && i % 6 == 0) b.Answer(d); });
        booms = d.Warhead.Count("Detonate");
        return d;
    }

    [Fact]
    public void Broken_far_from_a_base_that_answers_it_blows_up()
    {
        Assert.True(Prog.TestSelfDestruct);
        int booms;
        var w = new World(); var b = new Base(w, new Vector3D(5000, 0, 0));
        var d = Broken(w, b, true, out booms);
        Assert.Equal("Doomed", d.State);
        Assert.True(booms >= 1);
    }

    [Fact]
    public void Broken_beside_the_base_the_warhead_stays_quiet()
    {
        int booms;
        var w = new World(); var b = new Base(w, new Vector3D(100 + Prog.TestSafeM - 20, 0, 0));
        var d = Broken(w, b, true, out booms);
        Assert.Equal("Doomed", d.State);
        Assert.Equal(0, booms);
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
        Assert.EndsWith("zabierz mnie", d.F<string>("_why"));
    }

    [Fact]
    public void Broken_and_never_heard_a_base_the_warhead_stays_quiet()
    {
        int booms;
        var w = new World(); var b = new Base(w, new Vector3D(5000, 0, 0));
        var d = Broken(w, b, false, out booms);
        Assert.Equal("Doomed", d.State);
        Assert.Equal(0, booms);
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
    }

    [Fact]
    public void Warhead_BaseFallsSilentDuringCountdown_Disarms()
    {
        var w = new World(); var b = new Base(w, new Vector3D(5000, 0, 0));
        var d = Homing(w);
        d.GyrosWork(false);
        bool counted = false;
        d.Run(60, i =>
        {
            counted |= d.Warhead.Get<bool>("IsCountingDown");
            if (!counted && i % 6 == 0) b.Answer(d);        // not a word more once it counts
        });
        Assert.True(counted, "it never began to count down");
        Assert.Equal("Doomed", d.State);
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        Assert.Equal(0, d.Warhead.Count("Detonate"));
    }

    [Fact]
    public void Broken_and_repaired_it_comes_home()
    {
        int booms;
        var w = new World(); var b = new Base(w, new Vector3D(100 + Prog.TestSafeM - 20, 0, 0));
        var d = Broken(w, b, true, out booms);
        d.GyrosWork(true);
        d.Run(8, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.NotEqual("Doomed", d.State);
        Assert.Equal(0, d.Warhead.Count("Detonate"));
    }
}
