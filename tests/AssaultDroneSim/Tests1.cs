using System;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Storage: Save() and Load() of src/AssaultDrone.</summary>
public class Tests1
{
    // The Storage strings of the older versions, field by field as Save() wrote them.
    static string F7(int st) { return st + "|9;8|555|0|0|10000|1"; }                      // state, radio (base;port), port it stood in, its up there x3, hold
    static string F12(int st) { return F7(st) + "|1|1|100|-200|300"; }                     // + resume, a place of the fight is known, the place
    static string F15(int st) { return F12(st) + "|1|77|"; }                               // + called by another drone, by which, (antennas, unused)
    static string F19(int st) { return F15(st) + "|1000|2000|-3000|120"; }                 // + the place of the base and her radius
    static string F20(int st) { return F19(st) + "|100"; }                                 // + s left for neutral targets

    static Drone Loaded(string fields, bool docked = false, long idOffset = 0)
    {
        var w = new World(); var d = new Drone(w);
        if (docked) d.SitIn(new Base(w, new Vector3D(1000, 0, 0)).Port);
        d.Boot(fields + "@" + (d.Pb.Get<long>("EntityId") + idOffset));
        return d;
    }

    [Fact]
    public void Save_then_a_new_program_restores_the_state()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot();
        d.Set("_hold", true); d.Set("_resume", true); d.Set("_spotOk", true); d.Set("_spot", new Vector3D(100, -200, 300));
        d.Set("_alarm", true); d.Set("_callFrom", 77L);
        d.Set("_seatPort", 555L); d.Set("_seatUp", new Vector3D(0, 0, 1));
        d.Set("_ballKnown", true); d.Set("_ball", new Vector3D(1000, 2000, -3000)); d.Set("_ballV", Vector3D.Zero); d.Set("_ballR", 120.0);
        d.Set("_neutT", d.F<double>("_t") + 100);
        d.Set("_dpHome", 9L); d.Set("_dpPort", 8L);
        d.Prog.TestEnter("Fight");          // Enter() saves
        string saved = d.Storage;
        Assert.EndsWith("@" + d.Pb.Get<long>("EntityId"), saved);
        Assert.Equal(20, saved.Split('@')[0].Split('|').Length);

        d.Boot(saved);                      // Recompile
        Assert.Equal("Fight", d.State);
        Assert.True(d.F<bool>("_hold"));
        Assert.True(d.F<bool>("_spotOk"));
        Assert.Equal(new Vector3D(100, -200, 300), d.F<Vector3D>("_spot"));
        Assert.Equal(Prog.TestCallOthers, d.F<bool>("_resume"));       // called by a drone: back there only with CallOthers
        Assert.Equal(Prog.TestCallOthers, d.F<bool>("_alarm"));
        Assert.Equal(77L, d.F<long>("_callFrom"));
        Assert.Equal(555L, d.F<long>("_seatPort"));
        Assert.Equal(new Vector3D(0, 0, 1), d.F<Vector3D>("_seatUp"));
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_ball"));
        Assert.Equal(120.0, d.F<double>("_ballR"));
        Assert.Equal(Math.Min(100, Prog.TestNeutralSec), d.F<double>("_neutT"), 3);
        Assert.Equal(9L, d.F<long>("_dpHome"));
        Assert.Equal(8L, d.F<long>("_dpPort"));
        // And what it saves now is the same again.
        Assert.Equal(saved, d.Storage);
    }

    [Fact]
    public void Save_without_a_known_base_or_fight_restores_nothing_of_them()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot();
        w.Tick("wroc");
        Assert.Equal("Home", d.State);
        d.Boot(d.Storage);
        Assert.Equal("Home", d.State);
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.False(d.F<bool>("_spotOk"));
        Assert.False(d.F<bool>("_hold"));
    }

    [Fact]
    public void Load_7_fields()
    {
        var d = Loaded(F7(Prog.TestStNo("Home")));
        Assert.Equal("Home", d.State);
        Assert.True(d.F<bool>("_hold"));
        Assert.Equal(555L, d.F<long>("_seatPort"));
        Assert.Equal(new Vector3D(0, 0, 1), d.F<Vector3D>("_seatUp"));
        Assert.Equal(9L, d.F<long>("_dpHome"));
        Assert.Equal(8L, d.F<long>("_dpPort"));
        Assert.False(d.F<bool>("_spotOk"));
        Assert.False(d.F<bool>("_ballKnown"));
    }

    [Fact]
    public void Load_12_fields_has_the_place_of_the_fight()
    {
        var d = Loaded(F12(Prog.TestStNo("Home")));
        Assert.Equal("Home", d.State);
        Assert.True(d.F<bool>("_hold"));
        Assert.True(d.F<bool>("_spotOk"));
        Assert.Equal(new Vector3D(100, -200, 300), d.F<Vector3D>("_spot"));
        Assert.Equal(Prog.TestResume, d.F<bool>("_resume"));
        Assert.False(d.F<bool>("_alarm"));
        Assert.False(d.F<bool>("_ballKnown"));
    }

    [Fact]
    public void Load_15_fields_has_the_call_of_another_drone()
    {
        var d = Loaded(F15(Prog.TestStNo("Home")));
        Assert.Equal("Home", d.State);
        Assert.True(d.F<bool>("_spotOk"));
        Assert.Equal(Prog.TestCallOthers, d.F<bool>("_resume"));
        Assert.Equal(Prog.TestCallOthers, d.F<bool>("_alarm"));
        Assert.Equal(77L, d.F<long>("_callFrom"));
        Assert.False(d.F<bool>("_ballKnown"));
    }

    [Fact]
    public void Load_19_fields_has_the_place_of_the_base()
    {
        var d = Loaded(F19(Prog.TestStNo("Home")));
        Assert.Equal("Home", d.State);
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_ball"));
        Assert.Equal(120.0, d.F<double>("_ballR"));
        Assert.Equal(77L, d.F<long>("_callFrom"));
        Assert.Equal(0.0, d.F<double>("_neutT"));
    }

    [Fact]
    public void Load_20_fields_has_the_time_for_neutral_targets()
    {
        var d = Loaded(F20(Prog.TestStNo("Home")));
        Assert.Equal("Home", d.State);
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(Math.Min(100, Prog.TestNeutralSec), d.F<double>("_neutT"), 3);
    }

    [Fact]
    public void Load_19_fields_of_a_drone_that_knew_no_base()
    {
        var d = Loaded(F15(Prog.TestStNo("Home")) + "||||");
        Assert.Equal("Home", d.State);
        Assert.True(d.F<bool>("_spotOk"));
        Assert.False(d.F<bool>("_ballKnown"));
    }

    [Fact]
    public void Load_rejects_the_storage_of_another_block()
    {
        // A drone pasted from a blueprint has the Storage of the one it was copied from.
        var d = Loaded(F20(Prog.TestStNo("Fight")), false, 1);
        Assert.Equal("Idle", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.False(d.F<bool>("_spotOk"));
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.Equal(0L, d.F<long>("_seatPort"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("4|9;8|555|0|0|10000")]                         // 6 fields
    [InlineData("4|9;8|555|0|0|10000|1|1")]                     // 8
    [InlineData("4|9;8|555|0|0|10000|1|1|1|100|-200|300|1")]    // 13
    [InlineData("4|9;8|555|0|0|10000|1|1|1|100|-200|300|1|77||1|2|3|4|5|6")]   // 21
    [InlineData("9|9;8|555|0|0|10000|1")]                       // no such state
    [InlineData("-1|9;8|555|0|0|10000|1")]
    [InlineData("x|9;8|555|0|0|10000|1")]
    public void Load_rejects_garbage(string fields)
    {
        var d = Loaded(fields);
        Assert.Equal("Idle", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.Equal(0L, d.F<long>("_seatPort"));
        Assert.Equal(0L, d.F<long>("_dpPort"));
    }

    [Theory]
    [InlineData("4|9;8|555|0|0|10000|1")]                       // no @id
    [InlineData("4|9;8|555|0|0|10000|1@")]
    [InlineData("4|9;8|555|0|0|10000|1@abc")]
    [InlineData("4|9;8|555|0|0|10000|1@1@2")]
    public void Load_rejects_a_bad_id(string storage)
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(storage);
        Assert.Equal("Idle", d.State);
        Assert.False(d.F<bool>("_hold"));
    }

    [Fact]
    public void Load_survives_garbage_inside_the_fields()
    {
        // The right number of fields with nonsense in them: no exception, and what cannot be read is not known.
        var d = Loaded("4|x|y|a|b|c|z|?|1|q|w|e|?|u||r|t|y|u|i");
        Assert.Equal("Home", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.False(d.F<bool>("_spotOk"));
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.Equal(0L, d.F<long>("_seatPort"));
        Assert.Equal(0L, d.F<long>("_dpPort"));
    }

    // In space: a fight goes on, at rest it stays at rest, everything else comes home first (Back and Patrol too).
    [Theory]
    [InlineData("Idle", "Idle")]
    [InlineData("Docked", "Idle")]
    [InlineData("Leave", "Home")]
    [InlineData("Fight", "Fight")]
    [InlineData("Home", "Home")]
    [InlineData("Dock", "Home")]
    [InlineData("Doomed", "Home")]
    [InlineData("Back", "Home")]
    [InlineData("Patrol", "Home")]
    public void Loaded_state_in_space(string saved, string now)
    {
        var d = Loaded(F20(Prog.TestStNo(saved)));
        Assert.Equal(now, d.State);
        if (now == "Home") Assert.Equal(Prog.TestOrder, d.F<string>("_homeWhy"));
    }

    [Theory]
    [InlineData("Idle")]
    [InlineData("Fight")]
    [InlineData("Home")]
    [InlineData("Back")]
    [InlineData("Patrol")]
    [InlineData("Doomed")]
    public void Loaded_in_a_port_it_is_docked_whatever_was_saved(string saved)
    {
        var d = Loaded(F20(Prog.TestStNo(saved)), true);
        Assert.Equal("Docked", d.State);
    }
}
