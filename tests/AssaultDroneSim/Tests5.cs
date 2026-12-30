using System;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Lights(): the interior lights show the state.</summary>
public class Tests5
{
    const int Green = 0, Blue = 1, Yellow = 2, Orange = 3, Red = 4;

    static Drone Free(World w)
    {
        Assert.True(Prog.TestStatusLights, "StatusLights is on in the script as it is tested");
        var d = new Drone(w);
        d.Boot(); d.Run(2);
        return d;
    }

    static Drone Docked(World w, double charge = 1)
    {
        Assert.True(Prog.TestStatusLights);
        var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Charge(charge);
        d.Boot(); d.Run(2);
        return d;
    }

    static float Blink(Drone d) { return d.Lights[0].Get<float>("BlinkIntervalSeconds"); }

    // Every light of the drone has this colour and is on; back comes the blink interval, the same on all.
    static float Shows(Drone d, int mood)
    {
        foreach (var l in d.Lights)
        {
            Assert.Equal(Prog.TestMood(mood), l.Get<Color>("Color"));
            Assert.True(l.Get<bool>("Enabled"));
            Assert.Equal(Blink(d), l.Get<float>("BlinkIntervalSeconds"));
        }
        return Blink(d);
    }

    [Fact]
    public void The_five_colours_differ()
    {
        Assert.Equal(5, Enumerable.Range(0, 5).Select(i => Prog.TestMood(i)).Distinct().Count());
    }

    [Fact]
    public void Fight_blinks_red()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight"); d.Prog.TestLights();
        Assert.True(Shows(d, Red) > 0);
    }

    [Fact]
    public void Back_to_the_fight_blinks_red_slower_than_a_fight()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight"); d.Prog.TestLights();
        float fight = Blink(d);
        d.Set("_spot", new Vector3D(3000, 0, 0)); d.Set("_spotOk", true);
        d.Prog.TestEnter("Back"); d.Prog.TestLights();
        Assert.True(Shows(d, Red) > fight);
    }

    [Fact]
    public void Doomed_blinks_orange()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Doomed"); d.Prog.TestLights();
        Assert.True(Shows(d, Orange) > 0);
    }

    [Fact]
    public void A_drone_that_cannot_fly_blinks_orange()
    {
        var w = new World(); var d = Free(w);
        d.Gyro.V["IsFunctional"] = false;
        d.Run(3);
        Assert.NotNull(d.Prog.TestCant());
        Assert.True(Shows(d, Orange) > 0);
    }

    [Fact]
    public void A_damaged_block_blinks_orange()
    {
        var w = new World(); var d = Free(w);
        Shows(d, Green);
        w.Slim(d.Beacon).V["BuildIntegrity"] = 500f;
        d.Run(3);
        Assert.Equal(1, d.F<int>("_hurt"));
        Assert.Null(d.Prog.TestCant());
        Assert.True(Shows(d, Orange) > 0);
    }

    [Fact]
    public void Docked_and_not_ready_blinks_yellow()
    {
        var w = new World(); var d = Docked(w, (Prog.TestHomeCharge + Prog.TestReadyCharge) / 2);
        Assert.Equal("Docked", d.State);
        Assert.NotNull(d.Prog.TestNotReady());
        Assert.True(Shows(d, Yellow) > 0);
    }

    [Fact]
    public void Docked_without_ammunition_blinks_yellow()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Magazine.Add(Drone.Ammo, -5);
        d.Boot(); d.Run(2);
        Assert.True(Shows(d, Yellow) > 0);
    }

    [Fact]
    public void Docked_and_ready_is_green_and_steady()
    {
        var w = new World(); var d = Docked(w);
        Assert.Equal("Docked", d.State);
        Assert.Null(d.Prog.TestNotReady());
        Assert.Equal(0f, Shows(d, Green));
    }

    [Fact]
    public void Patrol_is_blue_and_steady()
    {
        var w = new World(); var d = new Drone(w);
        d.Pb.V["CustomData"] = Prog.TestBaseKey + "=0;0;-2000;100";
        d.Boot(); d.Run(2);
        w.Tick("patrol");
        Assert.Equal("Patrol", d.State);
        d.Run(3);
        Assert.Equal("Patrol", d.State);
        Assert.Equal(0f, Shows(d, Blue));
    }

    [Fact]
    public void Standing_in_space_with_nothing_wrong_is_green_and_steady()
    {
        var w = new World(); var d = Free(w);
        Assert.Equal("Idle", d.State);
        Assert.Equal(0f, Shows(d, Green));
    }

    [Fact]
    public void Home_after_a_calm_fight_is_green_and_blinks()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Home"); d.Set("_homeWhy", Prog.TestCalm); d.Set("_why", "");
        d.Prog.TestLights();
        Assert.True(Shows(d, Green) > 0);
    }

    [Fact]
    public void Home_for_another_reason_blinks_yellow()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Home"); d.Set("_homeWhy", "malo pradu"); d.Set("_why", "");
        d.Prog.TestLights();
        Assert.True(Shows(d, Yellow) > 0);
    }

    [Fact]
    public void A_light_changed_by_hand_is_put_right()
    {
        var w = new World(); var d = Docked(w);
        Shows(d, Green);
        d.Lights[0].V["Color"] = Color.Purple;
        d.Lights[1].V["BlinkIntervalSeconds"] = 7f;
        d.Lights[1].V["Enabled"] = false;
        d.Run(3);
        Assert.Equal(0f, Shows(d, Green));
    }

    [Fact]
    public void A_light_changed_by_hand_in_the_same_state_is_put_right_by_Lights_itself()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight"); d.Prog.TestLights();
        float blink = Shows(d, Red);
        d.Lights[0].V["Color"] = Color.Purple;
        d.Lights[0].V["Enabled"] = false;
        d.Lights[1].V["BlinkIntervalSeconds"] = 0f;
        d.Prog.TestLights();
        Assert.Equal(blink, Shows(d, Red));
    }

    [Fact]
    public void Nothing_is_written_while_nothing_changes()
    {
        var w = new World(); var d = Docked(w);
        int writes = d.Lights.Sum(l => l.Writes);
        d.Run(20);
        Assert.Equal(writes, d.Lights.Sum(l => l.Writes));
    }

    [Fact]
    public void A_light_with_Ignore_in_its_name_is_left_alone()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight"); d.Prog.TestLights();
        d.Prog.TestEnter("Doomed"); d.Prog.TestLights();
        d.Run(5);
        Assert.Equal(Color.White, d.IgnoredLight.Get<Color>("Color"));
        Assert.Equal(0f, d.IgnoredLight.Get<float>("BlinkIntervalSeconds"));
        Assert.Equal(10f, d.IgnoredLight.Get<float>("BlinkLength"));
        Assert.DoesNotContain("Color", d.IgnoredLight.Log);
        Assert.DoesNotContain("BlinkIntervalSeconds", d.IgnoredLight.Log);
        Assert.DoesNotContain("Enabled", d.IgnoredLight.Log);
    }

    [Fact]
    public void A_broken_light_is_not_written_to()
    {
        var w = new World(); var d = Free(w);
        d.Lights[0].V["IsFunctional"] = false;
        int writes = d.Lights[0].Writes;
        d.Prog.TestEnter("Fight"); d.Prog.TestLights();
        Assert.Equal(writes, d.Lights[0].Writes);
        Assert.Equal(Prog.TestMood(Red), d.Lights[1].Get<Color>("Color"));
    }
}
