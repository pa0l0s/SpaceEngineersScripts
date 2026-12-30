using System;
using System.Collections.Generic;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>What is left after the features of the small drone were taken out: no search for a silent base, no patrol, no refilling, antennas left alone.</summary>
public class TestsCut
{
    static Drone Free(World w)
    {
        var d = new Drone(w);
        d.Boot(); d.Run(2);
        return d;
    }

    [Fact]
    public void A_silent_base_is_waited_for_and_never_the_warhead()
    {
        var w = new World(); var d = Free(w);
        w.Tick("wroc");
        var states = new HashSet<string>();
        d.Run(600, i => states.Add(d.State));
        Assert.Equal(new[] { "Home" }, states);
        Assert.Equal("czekam na sygnal portu", d.F<string>("_why"));
        Assert.Equal(3500f, d.Antenna.Get<float>("Radius"));
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        Assert.Equal(0, d.Warhead.Count("StartCountdown"));
        Assert.True(d.SentOn(Prog.TestDockChannel + ".ask").Count > 300, "it stopped asking for a port");
    }

    [Fact]
    public void A_base_that_answers_without_a_port_is_waited_for()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(4000, 0, 0));
        w.Tick("wroc");
        d.Run(10, i => { if (i % 6 == 0) b.Answer(d, port: false); });
        Assert.Equal("Home", d.State);
        Assert.Equal("czekam na wolny port", d.F<string>("_why"));
    }

    [Fact]
    public void Patrol_is_no_command_any_more()
    {
        var w = new World(); var d = Free(w);
        w.Tick("patrol");
        Assert.Equal("Idle", d.State);
        Assert.Equal("nie znam: patrol", d.F<string>("_why"));
    }

    [Fact]
    public void The_antenna_broadcasts_at_the_range_of_the_script()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Antenna.V["EnableBroadcasting"] = false; d.Antenna.V["Enabled"] = false;
        d.SitIn(b.Port);
        d.Boot(); d.Run(3);
        Assert.True(d.Antenna.Get<bool>("Enabled"));
        Assert.True(d.Antenna.Get<bool>("EnableBroadcasting"));
        d.Enemy(11);
        d.Run(Prog.TestConsentSec + 40);
        Assert.Equal("Fight", d.State);
        w.Tick("wroc");
        d.Run(20);
        Assert.Equal(new[] { "Radius" }, d.Antenna.Log.Where(x => x == "Radius"));       // set once, never touched again
        Assert.Equal(3500f, d.Antenna.Get<float>("Radius"));
        Assert.True(d.Antenna.Get<bool>("EnableBroadcasting"));
    }

    [Fact]
    public void A_sensor_with_Ignore_is_left_alone()
    {
        var w = new World(); var d = new Drone(w);
        d.Sensor.V["CustomName"] = "Sensor Ignore";
        d.Boot(); w.Tick("wroc"); d.Run(5);
        Assert.Empty(d.Sensor.Log.Except(new[] { "CustomName", "ShowOnHUD" }));
        Assert.Equal(0, d.Sensor.Count("DetectedEntities"));
    }

    [Fact]
    public void Home_for_ammunition_it_stays_docked_until_an_enemy_is_seen()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        w.Tick("atak");
        d.Enemy(11);
        d.Run(3);
        d.Rounds(0, d.BigGuns);
        d.Run(3);
        Assert.Equal("Home", d.State);
        Assert.Equal("brak amunicji", d.F<string>("_homeWhy"));
        d.Enemy(null);
        d.SitIn(b.Port);
        d.Run(3);
        Assert.Equal("Docked", d.State);
        // The script takes nothing from the stores of the base itself.
        b.Stock.Add("AmmoMagazine", "MediumCalibreAmmo", 50);
        d.Run(30);
        Assert.Equal(50, b.Stock.Amount("MediumCalibreAmmo"));
        Assert.Equal("Docked", d.State);
        // Filled up by the conveyors of the base: ready, and nobody to fight.
        d.Rounds(10, d.BigGuns);
        d.Run(60);
        Assert.Equal("Docked", d.State);
        Assert.Null(d.Prog.TestNotReady());
        Assert.False(d.F<bool>("_wantOut"));
        d.Enemy(12);
        d.Run(Prog.TestLaunchSec + 5, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.NotEqual("Docked", d.State);
        Assert.False(d.Prog.TestAttached);
    }

    [Fact]
    public void After_atak_without_an_enemy_it_goes_home_after_AttackSec()
    {
        var w = new World(); var d = Free(w);
        w.Tick("atak");
        d.Run(Prog.TestAttackSec - 5);
        Assert.Equal("Fight", d.State);
        d.Run(10);
        Assert.Equal("Home", d.State);
        Assert.Equal(Prog.TestCalm, d.F<string>("_homeWhy"));
    }

    [Theory]
    [InlineData("Fight")]
    [InlineData("Idle")]
    public void A_warhead_armed_by_somebody_else_is_disarmed(string state)
    {
        var w = new World(); var d = Free(w);
        if (state == "Fight") w.Tick("atak");
        d.Warhead.V["IsArmed"] = true; d.Warhead.V["IsCountingDown"] = true;
        d.Run(3);
        Assert.Equal(state, d.State);
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
    }
}
