using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The owner's decision: with no thrust to one side the ship waits for rescue, it never blows itself up. No gyroscope and no power still do.</summary>
public class TestsRescue
{
    readonly World w = new World();
    readonly Drone d;
    readonly Base b;
    readonly Radio r;

    // On the way home, 5 km from a base that answers all the time and hears everything: nothing but the reason holds the warhead back.
    public TestsRescue()
    {
        d = new Drone(w);
        b = new Base(w, new Vector3D(5000, 0, 0));
        r = new Radio(w, d, b) { Everywhere = true };
        d.Boot(); d.Run(62);                    // no welder drone is called in the first minute
        w.Tick("wroc");
        Fly(10);
        Assert.Equal("Home", d.State);
        Assert.True(w.Vel.Length() > 20, "it is not on its way");
    }

    void Fly(double sec, Action each = null) { d.Run(sec, i => { if (i % 6 == 0) b.Answer(d); if (each != null) each(); }); }

    // The thrusters that push this way of the world.
    P[] Pushing(Vector3D way) { return d.Thrusters.Where(t => Vector3D.Dot(World.Matrix(t).Backward, Vector3D.Normalize(way)) > 0.7).ToArray(); }

    // Shot off in flight: all that push against the way (brake), or all that push along it.
    P[] Lose(bool brake)
    {
        var gone = Pushing(brake ? -w.Vel : w.Vel);
        Assert.NotEmpty(gone);
        foreach (var t in gone) { t.V["IsFunctional"] = false; w.Slim(t).V["CurrentDamage"] = 5000f; }
        return gone;
    }

    void Quiet()
    {
        Assert.False(d.Warhead.Get<bool>("IsArmed"), "armed: " + d.F<string>("_why"));
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"), "counts: " + d.F<string>("_why"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Doomed_NoThrustOneSide_SelfDestructOn_NeverArms_WaitsForRescue(bool brake)
    {
        Assert.True(Prog.TestSelfDestruct);
        Lose(brake);
        Fly(5, Quiet);
        Fly(600, () =>
        {
            Quiet();
            Assert.Equal("Doomed", d.State);
            Assert.Equal("brak ciagu w jedna strone, zabierz mnie", d.F<string>("_why"));
        });
        Assert.Equal(0, d.Warhead.Count("StartCountdown"));
        Assert.Equal(0, d.Warhead.Count("Detonate"));
        Assert.True(Vector3D.Distance(w.Pos, b.Centre) > 100 + 2 * Prog.TestSafeM, "too near the base to prove anything");
        Assert.True(w.Vel.Length() < 1, "it does not stand: " + w.Vel.Length() + " m/s");
        Assert.Contains("zabierz mnie", d.Panel);
        Assert.DoesNotContain("AUTODESTRUKCJA", d.Panel);
        Assert.All(d.Antennas, a => Assert.Equal(3500f, a.Get<float>("Radius")));
    }

    [Fact]
    public void Doomed_NoThrustOneSide_BatteriesRunLow_StillWaits()
    {
        Lose(true);
        Fly(60, Quiet);
        d.Charge(0.02);
        Fly(60, Quiet);
        Assert.Equal("Doomed", d.State);
        Assert.EndsWith("zabierz mnie", d.F<string>("_why"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Doomed_NoThrustOneSide_CallsWelderDrone(bool brake)
    {
        Lose(brake);
        int calls = r.Said("NAPRAWA").Count;
        Fly(120, () => { Quiet(); Assert.NotEqual("wybuch", d.F<string>("_gsNo")); });
        Assert.Equal("Doomed", d.State);
        Assert.Equal("", d.F<string>("_gsNo"));
        Assert.True(r.Said("NAPRAWA").Count > calls, "no call for a drone");
        // And it goes on calling.
        calls = r.Said("NAPRAWA").Count;
        Fly(120);
        Assert.True(r.Said("NAPRAWA").Count > calls, "it called once and no more");
    }

    [Fact]
    public void Doomed_NoThrustOneSide_ThrustBack_LeavesTheState()
    {
        var gone = Lose(true);
        Fly(60, Quiet);
        Assert.Equal("Doomed", d.State);
        gone[0].V["IsFunctional"] = true;
        Fly(6, Quiet);
        Assert.Equal("Home", d.State);
        Assert.DoesNotContain("zabierz", d.F<string>("_why"));
        Assert.Equal(0, d.Warhead.Count("StartCountdown"));
    }

    [Theory]
    [InlineData("gyro zniszczone")]
    [InlineData("koniec pradu")]
    public void Doomed_GyroOrPower_StillArms(string why)
    {
        if (why == "koniec pradu") d.Charge(0.02); else d.GyrosWork(false);
        Fly(6);
        Assert.Equal("Doomed", d.State);
        Assert.Equal(why, d.F<string>("_why"));
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
        Assert.Contains("AUTODESTRUKCJA", d.Panel);
        Fly(8);
        Assert.True(d.Warhead.Count("Detonate") >= 1);
    }

    // The reason on the panel is the one that is true now.
    [Fact]
    public void Doomed_NoThrustOneSide_ThenNoGyro_ArmsAndSaysWhy()
    {
        Lose(true);
        Fly(30, Quiet);
        d.GyrosWork(false);
        Fly(3);
        Assert.Equal("gyro zniszczone", d.F<string>("_why"));
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
    }
}
