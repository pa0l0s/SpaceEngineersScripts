using System;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The place of the base in Custom Data: ReadBase() and NoteBase().</summary>
public class Tests2
{
    const string Key = Prog.TestBaseKey;

    static Drone With(string customData, string storage = "")
    {
        var w = new World(); var d = new Drone(w);
        d.Pb.V["CustomData"] = customData;
        d.Boot(storage.Length > 0 ? storage + "@" + d.Pb.Get<long>("EntityId") : "");
        return d;
    }

    static string Data(Drone d) { return d.Pb.Get<string>("CustomData"); }
    static int DataWrites(Drone d) { return d.Pb.Log.Count(x => x == "CustomData"); }

    [Fact]
    public void ReadBase_place_and_radius()
    {
        var d = With(Key + "=1000;2000;-3000;150");
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_ball"));
        Assert.Equal(150.0, d.F<double>("_ballR"));
        Assert.True(d.F<bool>("_notedOk"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_noted"));
    }

    [Fact]
    public void ReadBase_without_radius_takes_100_m()
    {
        var d = With(Key + "=1000;2000;-3000");
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1000, 2000, -3000), d.F<Vector3D>("_ball"));
        Assert.Equal(100.0, d.F<double>("_ballR"));
    }

    [Fact]
    public void ReadBase_among_other_lines()
    {
        var d = With("[inne]\r\nfoo=1\r\n  " + Key + "=1;2;3;50  \r\nbar=2\r\n");
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(1, 2, 3), d.F<Vector3D>("_ball"));
        Assert.Equal(50.0, d.F<double>("_ballR"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("foo=1\nbar=2")]
    [InlineData("Baza=abc;2;3")]
    [InlineData("Baza=1;2")]
    [InlineData("Baza=")]
    [InlineData("Baza")]
    [InlineData("Bazar=1;2;3")]
    [InlineData("xBaza=1;2;3")]
    public void ReadBase_ignores_a_malformed_or_missing_line(string data)
    {
        var d = With(data.Replace("Baza", data.StartsWith("x") || data.StartsWith("Bazar") ? "Baza" : Key));
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.False(d.F<bool>("_notedOk"));
    }

    [Fact]
    public void ReadBase_bad_radius_takes_100_m()
    {
        var d = With(Key + "=1;2;3;x");
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(100.0, d.F<double>("_ballR"));
    }

    [Fact]
    public void ReadBase_is_newer_than_Storage()
    {
        // Storage: the base at 1000;2000;-3000 with radius 120. Custom Data: another place, no radius: the place of Custom Data, the radius it had.
        var d = With(Key + "=5000;0;0", "4|9;8|555|0|0|10000|0|0|0|0|0|0|0|0||1000|2000|-3000|120|0");
        Assert.Equal(new Vector3D(5000, 0, 0), d.F<Vector3D>("_ball"));
        Assert.Equal(120.0, d.F<double>("_ballR"));
    }

    [Fact]
    public void NoteBase_writes_the_line_into_empty_Custom_Data()
    {
        var d = With("");
        d.Set("_ball", new Vector3D(1000.4, 2000.6, -3000)); d.Set("_ballR", 150.0); d.Set("_ballKnown", true);
        d.Prog.TestNoteBase();
        Assert.Equal(Key + "=1000;2001;-3000;150", Data(d));
    }

    [Fact]
    public void NoteBase_keeps_the_other_lines()
    {
        var d = With("a=1\nb=2");
        d.Set("_ball", new Vector3D(1000, 2000, -3000)); d.Set("_ballR", 150.0); d.Set("_ballKnown", true);
        d.Prog.TestNoteBase();
        Assert.Equal("a=1\nb=2\n" + Key + "=1000;2000;-3000;150", Data(d));
    }

    [Fact]
    public void NoteBase_replaces_the_old_line_where_it_stands()
    {
        var d = With("a=1\n" + Key + "=5;5;5;5\nb=2");
        d.Set("_ball", new Vector3D(1000, 2000, -3000)); d.Set("_ballR", 150.0);
        d.Prog.TestNoteBase();
        Assert.Equal("a=1\n" + Key + "=1000;2000;-3000;150\nb=2", Data(d));
    }

    [Fact]
    public void NoteBase_what_it_wrote_ReadBase_reads()
    {
        var d = With("a=1");
        d.Set("_ball", new Vector3D(-123456, 2000, 77)); d.Set("_ballR", 150.0); d.Set("_ballKnown", true);
        d.Prog.TestNoteBase();
        var again = With(Data(d));
        Assert.True(again.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(-123456, 2000, 77), again.F<Vector3D>("_ball"));
        Assert.Equal(150.0, again.F<double>("_ballR"));
    }

    [Fact]
    public void NoteBase_not_again_within_200_m()
    {
        var d = With("");
        d.Set("_ball", new Vector3D(1000, 0, 0)); d.Set("_ballR", 150.0); d.Set("_ballKnown", true);
        d.Prog.TestNoteBase();
        int writes = DataWrites(d);
        string was = Data(d);
        d.Set("_t", d.F<double>("_t") + 1000);                  // long after
        d.Set("_ball", new Vector3D(1190, 0, 0));
        d.Prog.TestNoteBase();
        Assert.Equal(was, Data(d));
        Assert.Equal(writes, DataWrites(d));
        d.Set("_ball", new Vector3D(1210, 0, 0));
        d.Prog.TestNoteBase();
        Assert.Equal(Key + "=1210;0;0;150", Data(d));
    }

    [Fact]
    public void NoteBase_not_again_within_30_s()
    {
        var d = With("");
        double t = d.F<double>("_t");
        d.Set("_ball", new Vector3D(1000, 0, 0)); d.Set("_ballR", 150.0); d.Set("_ballKnown", true);
        d.Prog.TestNoteBase();
        int writes = DataWrites(d);
        d.Set("_ball", new Vector3D(5000, 0, 0));               // a base that flies
        d.Set("_t", t + 29);
        d.Prog.TestNoteBase();
        Assert.Equal(Key + "=1000;0;0;150", Data(d));
        Assert.Equal(writes, DataWrites(d));
        d.Set("_t", t + 31);
        d.Prog.TestNoteBase();
        Assert.Equal(Key + "=5000;0;0;150", Data(d));
    }

    [Fact]
    public void An_answer_of_the_base_is_kept_for_the_next_recompile()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(3000, 400, -500)) { Radius = 140 };
        d.Pb.V["CustomData"] = "moje=1";
        d.Boot();
        Assert.False(d.F<bool>("_ballKnown"));
        b.Answer(d);
        d.Run(4);
        Assert.Equal("moje=1\n" + Key + "=3000;400;-500;140", Data(d));
        // The game did not save since: Storage is empty, Custom Data is all there is.
        d.Boot("");
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(new Vector3D(3000, 400, -500), d.F<Vector3D>("_ball"));
        Assert.Equal(140.0, d.F<double>("_ballR"));
    }

    [Fact]
    public void A_base_that_moved_is_noted_anew()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(3000, 0, 0));
        d.Boot();
        b.Answer(d);
        d.Run(4);
        Assert.Equal(Key + "=3000;0;0;100", Data(d));
        b.Centre = new Vector3D(3000, 1000, 0);
        d.Run(40, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal(Key + "=3000;1000;0;100", Data(d));
    }

    [Fact]
    public void An_answer_without_a_port_says_nothing_of_her_place()
    {
        // TrafficControl.NoPort() carries zeros for the place: they must not become the place of the base.
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(3000, 0, 0));
        d.Boot();
        b.Answer(d, port: false);
        d.Run(4);
        Assert.False(d.F<bool>("_ballKnown"));
        Assert.Equal("", Data(d));
    }

    [Fact]
    public void Docked_it_notes_the_base_it_stands_in()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(3000, 0, 0));
        d.SitIn(b.Port);
        d.Boot();
        d.Run(6, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal("Docked", d.State);
        Assert.Equal(Key + "=3000;0;0;100", Data(d));
    }
}
