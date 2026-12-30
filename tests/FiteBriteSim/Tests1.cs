using System;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Storage: Save() and Load() of src/FiteBriteDrone.</summary>
public class Tests1
{
    // The Storage string field by field as Save() writes it: state, radio (base;port), port it stood in, its up there x3, hold, the place of the base and her radius.
    static string Head(int st) { return st + "|9;8|555|0|0|10000|1"; }
    static string Full(int st) { return Head(st) + "|1000|2000|-3000|120"; }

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
        d.Set("_manned", true); d.Set("_laserOff", true);
        d.Set("_seatPort", 555L); d.Set("_seatUp", new Vector3D(0, 0, 1));
        d.Set("_ballKnown", true); d.Set("_ball", new Vector3D(1000, 2000, -3000)); d.Set("_ballV", Vector3D.Zero); d.Set("_ballR", 120.0);
        d.Set("_dpHome", 9L); d.Set("_dpPort", 8L);
        d.Prog.TestEnter("Home");           // Enter() saves
        string saved = d.Storage;
        Assert.EndsWith("@" + d.Pb.Get<long>("EntityId"), saved);
        Assert.Equal(12, saved.Split('@')[0].Split('|').Length);

        d.Boot(saved);                      // Recompile
        Assert.Equal("Home", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.True(d.F<bool>("_manned") && d.F<bool>("_laserOff"));
        Assert.Equal(555L, d.F<long>("_seatPort"));
        Assert.Equal(new Vector3D(0, 0, 1), d.F<Vector3D>("_seatUp"));
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_ball"));
        Assert.Equal(120.0, d.F<double>("_ballR"));
        Assert.Equal(9L, d.F<long>("_dpHome"));
        Assert.Equal(8L, d.F<long>("_dpPort"));
        // And what it saves now is the same again.
        Assert.Equal(saved, d.Storage);
    }

    [Fact]
    public void Save_without_a_known_base_restores_none()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot();
        w.Tick("wroc");
        Assert.Equal("Home", d.State);
        d.Boot(d.Storage);
        Assert.Equal("Home", d.State);
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.False(d.F<bool>("_hold"));
    }

    [Fact]
    public void Load_reads_every_field()
    {
        var d = Loaded(Full(Prog.TestStNo("Home")));
        Assert.Equal("Idle", d.State);              // manual: it flies nowhere by itself
        Assert.True(d.F<bool>("_hold"));
        Assert.Equal(555L, d.F<long>("_seatPort"));
        Assert.Equal(new Vector3D(0, 0, 1), d.F<Vector3D>("_seatUp"));
        Assert.Equal(9L, d.F<long>("_dpHome"));
        Assert.Equal(8L, d.F<long>("_dpPort"));
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_ball"));
        Assert.Equal(120.0, d.F<double>("_ballR"));
    }

    [Fact]
    public void Load_of_a_drone_that_knew_no_base()
    {
        var d = Loaded(Head(Prog.TestStNo("Home")) + "||||");
        Assert.Equal("Idle", d.State);              // manual: it flies nowhere by itself
        Assert.True(d.F<bool>("_hold"));
        Assert.False(d.F<bool>("_ballKnown"));
    }

    [Fact]
    public void Load_rejects_the_storage_of_another_block()
    {
        // A drone pasted from a blueprint has the Storage of the one it was copied from.
        var d = Loaded(Full(Prog.TestStNo("Fight")), false, 1);
        Assert.Equal("Idle", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.Equal(0L, d.F<long>("_seatPort"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("4|9;8|555|0|0|10000|1|1000|2000|-3000")]          // 10 fields
    [InlineData("4|9;8|555|0|0|10000|1|1000|2000|-3000|120|1|1")]    // 13
    [InlineData("4|9;8|555|0|0|10000|1|1|1|100|-200|300|1|77||1000|2000|-3000|120|0")]     // 20: Storage of AssaultDrone
    [InlineData("7|9;8|555|0|0|10000|1|1000|2000|-3000|120")]      // no such state
    [InlineData("-1|9;8|555|0|0|10000|1|1000|2000|-3000|120")]
    [InlineData("x|9;8|555|0|0|10000|1|1000|2000|-3000|120")]
    public void Load_rejects_garbage(string fields)
    {
        var d = Loaded(fields);
        Assert.Equal("Idle", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.Equal(0L, d.F<long>("_seatPort"));
        Assert.Equal(0L, d.F<long>("_dpPort"));
    }

    [Theory]
    [InlineData("4|9;8|555|0|0|10000|1|1000|2000|-3000|120")]     // no @id
    [InlineData("4|9;8|555|0|0|10000|1|1000|2000|-3000|120@")]
    [InlineData("4|9;8|555|0|0|10000|1|1000|2000|-3000|120@abc")]
    [InlineData("4|9;8|555|0|0|10000|1|1000|2000|-3000|120@1@2")]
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
        var d = Loaded("4|x|y|a|b|c|z|r|t|y|u");
        Assert.Equal("Home", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.Equal(0L, d.F<long>("_seatPort"));
        Assert.Equal(0L, d.F<long>("_dpPort"));
    }

    // In space: a fight goes on, at rest it stays at rest, everything else comes home first.
    [Theory]
    [InlineData("Idle", "Idle")]
    [InlineData("Docked", "Idle")]
    [InlineData("Leave", "Home")]
    [InlineData("Fight", "Fight")]
    [InlineData("Home", "Home")]
    [InlineData("Dock", "Home")]
    [InlineData("Doomed", "Home")]
    public void Loaded_state_in_space(string saved, string now)
    {
        var d = Loaded(Full(Prog.TestStNo(saved)).Replace("|10000|1|", "|10000|0|"));       // automatic
        Assert.Equal(now, d.State);
        if (now == "Home") Assert.Equal(Prog.TestOrder, d.F<string>("_homeWhy"));
    }

    [Theory]
    [InlineData("Idle")]
    [InlineData("Fight")]
    [InlineData("Home")]
    [InlineData("Doomed")]
    public void Loaded_in_a_port_it_is_docked_whatever_was_saved(string saved)
    {
        var d = Loaded(Full(Prog.TestStNo(saved)), true);
        Assert.Equal("Docked", d.State);
    }
}
