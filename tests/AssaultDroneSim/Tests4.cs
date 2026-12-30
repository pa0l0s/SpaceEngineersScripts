using System;
using System.Collections.Generic;
using System.Linq;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The base does not answer: the search at longer and longer ranges, the last report and the warhead.</summary>
public class Tests4
{
    const string Lost = Prog.TestReportChannel, Ask = Prog.TestDockChannel + ".ask";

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

    // The search is over: the next run finds no range left to try.
    static void SearchedAll(Drone d)
    {
        d.Run(8);       // silence for more than 5 s: the search has begun
        Assert.True(d.F<double>("_lostT") >= 0, "the search did not begin: " + d.F<string>("_why"));
        d.Set("_seekN", Prog.TestSeekRanges.Length);
        d.Set("_seekT", 0.0);
    }

    [Fact]
    public void Silence_escalates_through_SeekRanges_and_ends_in_Doomed()
    {
        Assert.True(Prog.TestDiscreet, "the test reads the ranges from the antenna, which the script sets only with Discreet");
        var w = new World(); var d = Homing(w);
        double t0 = w.Time, doomedAt = -1, firstLoud = -1;
        var ranges = new List<double>();
        var at = new List<double>();
        float was = d.Antenna.Get<float>("Radius");
        double limit = Prog.TestSeekWait + (Prog.TestSeekRanges.Length + 2) * Prog.TestSeekSec;
        d.Run(limit, i =>
        {
            float r = d.Antenna.Get<float>("Radius");
            if (r != was && r > Prog.TestQuietRange + 1 && d.State == "Home") { ranges.Add(r); at.Add(w.Time - t0); if (firstLoud < 0) firstLoud = w.Time - t0; }
            was = r;
            if (doomedAt < 0 && d.State == "Doomed") doomedAt = w.Time - t0;
        });
        Assert.Equal(Prog.TestSeekRanges, ranges);
        Assert.True(firstLoud >= Prog.TestSeekWait - 1, "asked far after " + firstLoud + " s already");     // the clock of the test starts a step after the command
        Assert.True(firstLoud < Prog.TestSeekWait + 10, "asked far only after " + firstLoud + " s");
        for (int i = 1; i < at.Count; i++) Assert.Equal(Prog.TestSeekSec, at[i] - at[i - 1], 0);
        Assert.True(doomedAt > 0, "never gave up: " + d.State + ", " + d.F<string>("_why"));
        Assert.InRange(doomedAt - (Prog.TestSeekWait + Prog.TestSeekRanges.Length * Prog.TestSeekSec), -1, 10);
        // All that time it kept asking for a port.
        Assert.True(d.SentOn(Ask).Count > limit / 4);
    }

    [Fact]
    public void Between_two_tries_the_antenna_is_short_again()
    {
        Assert.True(Prog.TestDiscreet);
        var w = new World(); var d = Homing(w);
        d.Run(8);
        d.Set("_seekT", 0.0);
        d.Run(1);
        Assert.Equal((float)Prog.TestSeekRanges[0], d.Antenna.Get<float>("Radius"));
        d.Run(5);
        Assert.Equal((float)Prog.TestQuietRange, d.Antenna.Get<float>("Radius"));
        Assert.Equal("Home", d.State);
        Assert.Contains("szukam bazy", d.Panel);
    }

    [Fact]
    public void Lost_it_reports_twice_and_blows_the_warhead()
    {
        Assert.True(Prog.TestSelfDestruct, "SelfDestruct and LostBoom are on in the script as it is tested");
        var w = new World(); var d = Homing(w);
        SearchedAll(d);
        d.Run(1);
        Assert.Equal("Doomed", d.State);
        Assert.True(d.F<bool>("_lost"));
        Assert.Equal(0, d.Warhead.Count("Detonate"));
        d.Run(Prog.TestBoomSec + 4);
        var sent = d.SentOn(Lost);
        Assert.Equal(2, sent.Count);
        var m = (MyTuple<string, Vector3D, string>)sent[0].Data;
        Assert.Equal("AssaultDrone 1", m.Item1);
        Assert.True(Vector3D.Distance(w.Pos, m.Item2) < 5);
        Assert.Contains("nie znalazlem bazy", m.Item3);
        Assert.True(sent[1].Time - sent[0].Time >= 2 - 1e-6);
        Assert.True(d.Warhead.Get<bool>("IsArmed"));
        Assert.True(d.Warhead.Count("Detonate") >= 1);
    }

    [Fact]
    public void Lost_without_a_warhead_it_waits_to_be_taken()
    {
        var w = new World(); var d = new Drone(w);
        d.Warhead.V["IsFunctional"] = false;
        d.Boot(); d.Run(2);
        w.Tick("wroc");
        SearchedAll(d);
        d.Run(30);
        Assert.Equal("Doomed", d.State);
        Assert.Equal(0, d.Warhead.Count("Detonate"));
        Assert.Empty(d.SentOn(Lost));
        Assert.EndsWith("zabierz mnie", d.F<string>("_why"));
    }

    [Fact]
    public void An_answer_before_the_warhead_brings_it_home()
    {
        var w = new World(); var d = Homing(w); var b = new Base(w, new Vector3D(4000, 0, 0));
        SearchedAll(d);
        d.Run(2);
        Assert.Equal("Doomed", d.State);
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
        b.Answer(d);
        d.Run(1);
        Assert.Equal("Home", d.State);
        Assert.False(d.F<bool>("_lost"));
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        d.Run(30, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal(0, d.Warhead.Count("Detonate"));
        Assert.NotEqual("Doomed", d.State);
        Assert.True(Vector3D.Distance(w.Pos, b.Centre) < 3900, "it does not fly to the base that answered");
    }

    [Fact]
    public void An_answer_without_a_port_brings_it_home_too()
    {
        var w = new World(); var d = Homing(w); var b = new Base(w, new Vector3D(4000, 0, 0));
        SearchedAll(d);
        d.Run(2);
        Assert.Equal("Doomed", d.State);
        d.Run(30, i => { if (i % 6 == 0) b.Answer(d, port: false); });
        Assert.Equal("Home", d.State);
        Assert.Equal(0, d.Warhead.Count("Detonate"));
        Assert.Equal("czekam na wolny port", d.F<string>("_why"));
    }

    [Fact]
    public void An_answer_during_the_search_ends_it_and_silence_starts_it_from_the_beginning()
    {
        var w = new World(); var d = Homing(w); var b = new Base(w, new Vector3D(4000, 0, 0));
        d.Run(8);
        d.Set("_seekN", 2);
        b.Answer(d, port: false);
        d.Run(2);
        Assert.Equal("Home", d.State);
        Assert.Equal(-1.0, d.F<double>("_lostT"));
        Assert.Equal("czekam na wolny port", d.F<string>("_why"));
        d.Run(8);       // silent again
        Assert.True(d.F<double>("_lostT") >= 0);
        Assert.Equal(0, d.F<int>("_seekN"));
        Assert.True(d.F<double>("_seekT") > d.F<double>("_t") + Prog.TestSeekWait - 10);
    }

    [Fact]
    public void With_the_place_from_Custom_Data_it_flies_back_into_reach_first()
    {
        var centre = new Vector3D(0, 0, -3000);
        var w = new World(); var d = Homing(w, Prog.TestBaseKey + "=0;0;-3000;100");
        d.Run(5);
        Assert.Equal("wracam w zasieg bazy", d.F<string>("_why"));
        Assert.Equal(-1.0, d.F<double>("_lostT"));         // not searching yet: she cannot hear it from here
        double closest = double.MaxValue;
        d.Run(150, i => closest = Math.Min(closest, Vector3D.Distance(w.Pos, centre)));
        Assert.Equal("Home", d.State);
        double off = Vector3D.Distance(w.Pos, centre);
        Assert.InRange(off, 100 + 100, 100 + 150 + 30);    // beside the sphere round her, never in it
        Assert.True(closest > 100 + 50, "it flew to " + closest + " m of her middle");
        Assert.True(w.Vel.Length() < 1, "it does not stand: " + w.Vel.Length() + " m/s");
        Assert.StartsWith("szukam bazy", d.F<string>("_why"));
    }

    [Fact]
    public void Lost_where_the_base_was_it_flies_off_before_the_warhead()
    {
        Assert.True(Prog.TestSelfDestruct);
        var centre = new Vector3D(0, 0, -400);
        var w = new World(); var d = Homing(w, Prog.TestBaseKey + "=0;0;-400;100");
        d.Run(30);
        SearchedAll(d);
        double nearest = double.MaxValue, boomAt = -1;
        d.Run(90, i =>
        {
            double off = Vector3D.Distance(w.Pos, centre);
            if (d.Warhead.Get<bool>("IsCountingDown")) nearest = Math.Min(nearest, off);
            if (boomAt < 0 && d.Warhead.Count("Detonate") > 0) boomAt = off;
        });
        Assert.True(boomAt > 0, "no warhead: " + d.State + ", " + d.F<string>("_why"));
        Assert.True(boomAt >= 100 + Prog.TestSafeM, "went off " + boomAt + " m from her middle");
        Assert.True(nearest >= 100 + Prog.TestSafeM, "counted down " + nearest + " m from her middle");
        Assert.Equal(2, d.SentOn(Lost).Count);
    }

    // ---- Report()

    [Fact]
    public void Report_sends_two_messages_at_most()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(2);
        double t = d.F<double>("_t");
        for (int i = 0; i < 40; i++) { d.Set("_t", t + i * 0.5); d.Prog.TestReport("powod"); }
        var sent = d.SentOn(Lost);
        Assert.Equal(2, sent.Count);
        var m = (MyTuple<string, Vector3D, string>)sent[1].Data;
        Assert.Equal("AssaultDrone 1", m.Item1);
        Assert.Equal("powod", m.Item3);
        Assert.Equal(d.F<Vector3D>("_p"), m.Item2);
    }

    [Fact]
    public void Report_not_twice_in_two_seconds()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(2);
        double t = d.F<double>("_t");
        d.Prog.TestReport("a"); d.Prog.TestReport("a");
        d.Set("_t", t + 1.9); d.Prog.TestReport("a");
        Assert.Single(d.SentOn(Lost));
        d.Set("_t", t + 2.1); d.Prog.TestReport("a");
        Assert.Equal(2, d.SentOn(Lost).Count);
    }

    [Fact]
    public void Report_makes_the_antenna_reach_far()
    {
        Assert.True(Prog.TestDiscreet);
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(2);
        Assert.Equal((float)Prog.TestQuietRange, d.Antenna.Get<float>("Radius"));
        d.Prog.TestReport("a");
        Assert.True(d.Antenna.Get<float>("Radius") > Prog.TestQuietRange * 10);
        Assert.True(d.Antenna.Get<bool>("EnableBroadcasting"));
    }

    // ---- a drone that cannot fly

    static Drone Broken(World w, Base b, bool answers, out int booms)
    {
        var d = Homing(w);
        d.Gyro.V["IsFunctional"] = false;
        d.Run(30, i => { if (answers && i % 6 == 0) b.Answer(d); });
        booms = d.Warhead.Count("Detonate");
        return d;
    }

    [Fact]
    public void Broken_far_from_a_base_that_answers_it_reports_and_blows_up()
    {
        Assert.True(Prog.TestSelfDestruct);
        int booms;
        var w = new World(); var b = new Base(w, new Vector3D(5000, 0, 0));
        var d = Broken(w, b, true, out booms);
        Assert.Equal("Doomed", d.State);
        Assert.False(d.F<bool>("_lost"));
        Assert.True(booms >= 1);
        var sent = d.SentOn(Lost);
        Assert.Equal(2, sent.Count);
        Assert.Contains("gyro", ((MyTuple<string, Vector3D, string>)sent[0].Data).Item3);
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
        Assert.Empty(d.SentOn(Lost));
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
    public void Broken_and_repaired_it_comes_home()
    {
        int booms;
        var w = new World(); var b = new Base(w, new Vector3D(100 + Prog.TestSafeM - 20, 0, 0));
        var d = Broken(w, b, true, out booms);
        d.Gyro.V["IsFunctional"] = true;
        d.Run(8, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.NotEqual("Doomed", d.State);
        Assert.Equal(0, d.Warhead.Count("Detonate"));
    }
}
