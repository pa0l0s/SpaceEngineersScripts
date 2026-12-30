using System;
using System.Collections.Generic;
using System.Linq;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The calls between drones: Note() and Calls().</summary>
public class Tests3
{
    const string Ch = Prog.TestCallChannel;
    const long Other = 424242;      // another drone

    static Drone Free(World w, string customData = "")
    {
        var d = new Drone(w);
        d.Pb.V["CustomData"] = customData;
        d.Boot();
        d.Run(2);       // weighed, battery read
        return d;
    }

    static Drone Docked(World w, out Base b)
    {
        var d = new Drone(w);
        b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot();
        d.Run(2);
        return d;
    }

    static void See(Drone d, params long[] ids) { var s = d.F<HashSet<long>>("_foeIds"); s.Clear(); foreach (long id in ids) s.Add(id); }
    static Vector3D Place(Sent s) { return s.Data is Vector3D ? (Vector3D)s.Data : ((MyTuple<Vector3D, double>)s.Data).Item1; }
    static void Call(World w, object data, long from = Other) { w.Send(from, 0, Ch, data); }
    static void Call(World w, Vector3D at, long from = Other) { w.Send(from, 0, Ch, new MyTuple<Vector3D, double>(at, 0)); }

    // Calls() every quarter of a second for sec seconds of the script's clock; back come the times at which it sent.
    static List<double> Drive(Drone d, double sec, Action each = null)
    {
        var at = new List<double>();
        double t0 = d.F<double>("_t");
        for (double t = 0; t <= sec; t += 0.25)
        {
            d.Set("_t", t0 + t);
            if (each != null) each();
            int n = d.SentOn(Ch).Count;
            d.Prog.TestCalls();
            if (d.SentOn(Ch).Count > n) at.Add(t);
        }
        return at;
    }

    [Fact]
    public void Each_enemy_is_told_CallTimes_times_CallSec_apart_oldest_first()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight");
        Vector3D a = new Vector3D(0, 0, 0), b = new Vector3D(300, 0, 0);
        See(d, 11); d.Prog.TestNote();
        w.Pos = b; d.Prog.TestMeasure();
        See(d, 22); d.Prog.TestNote();
        See(d); d.Set("_foe", false);       // both out of sight: told where each was seen
        var at = Drive(d, 20 * Prog.TestCallSec);
        var sent = d.SentOn(Ch);
        Assert.Equal(2 * Prog.TestCallTimes, sent.Count);
        for (int i = 0; i < sent.Count; i++) Assert.Equal(i % 2 == 0 ? a : b, Place(sent[i]));
        Assert.Equal(0, at[0]);
        for (int i = 1; i < at.Count; i++) Assert.Equal(Prog.TestCallSec, at[i] - at[i - 1], 6);
        Assert.Empty(d.F<Dictionary<long, Vector3D>>("_pend"));
        Assert.Equal(sent.Count, d.F<int>("_sent"));
    }

    [Fact]
    public void An_enemy_still_in_sight_is_told_where_the_drone_is_now()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight");
        See(d, 11); d.Set("_foe", true); d.Prog.TestNote();
        w.Pos = new Vector3D(50, 60, 70); d.Prog.TestMeasure();
        Drive(d, 0);
        Assert.Equal(new Vector3D(50, 60, 70), Place(d.SentOn(Ch).Single()));
    }

    [Fact]
    public void Not_told_again_until_the_drone_moved_CallAgainM()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight");
        See(d, 11); d.Set("_foe", true); d.Prog.TestNote();
        Drive(d, 10 * Prog.TestCallSec, () => d.Prog.TestNote());     // seen all the time
        Assert.Equal(Prog.TestCallTimes, d.SentOn(Ch).Count);
        // Nearly that far: still nothing.
        w.Pos = new Vector3D(Prog.TestCallAgainM - 5, 0, 0); d.Prog.TestMeasure();
        Drive(d, 10 * Prog.TestCallSec, () => d.Prog.TestNote());
        Assert.Equal(Prog.TestCallTimes, d.SentOn(Ch).Count);
        // Far enough: CallTimes more, from the new place.
        w.Pos = new Vector3D(Prog.TestCallAgainM + 5, 0, 0); d.Prog.TestMeasure();
        Drive(d, 10 * Prog.TestCallSec, () => d.Prog.TestNote());
        var sent = d.SentOn(Ch);
        Assert.Equal(2 * Prog.TestCallTimes, sent.Count);
        Assert.Equal(w.Pos, Place(sent.Last()));
    }

    [Fact]
    public void Another_enemy_is_told_though_the_first_was()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight");
        See(d, 11); d.Set("_foe", true);
        Drive(d, 10 * Prog.TestCallSec, () => d.Prog.TestNote());
        See(d, 11, 22);
        Drive(d, 10 * Prog.TestCallSec, () => d.Prog.TestNote());
        Assert.Equal(2 * Prog.TestCallTimes, d.SentOn(Ch).Count);
    }

    [Fact]
    public void No_antenna_that_broadcasts_nothing_sent_and_tried_again()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Fight");
        See(d, 11); d.Set("_foe", true); d.Prog.TestNote();
        d.Antenna.V["IsWorking"] = false;
        Drive(d, 3 * Prog.TestCallSec);
        Assert.Empty(d.SentOn(Ch));
        d.Antenna.V["IsWorking"] = true;
        Drive(d, 10 * Prog.TestCallSec);
        Assert.Equal(Prog.TestCallTimes, d.SentOn(Ch).Count);
    }

    [Fact]
    public void Entering_the_port_clears_the_history()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Prog.TestEnter("Fight");
        See(d, 11, 22); d.Set("_foe", true); d.Prog.TestNote();
        Drive(d, 2 * Prog.TestCallSec);
        Assert.NotEmpty(d.F<Dictionary<long, Vector3D>>("_told"));
        Assert.NotEmpty(d.F<Dictionary<long, Vector3D>>("_pend"));
        d.SitIn(b.Port);
        d.Prog.TestEnter("Docked");
        Assert.Empty(d.F<Dictionary<long, Vector3D>>("_told"));
        Assert.Empty(d.F<Dictionary<long, Vector3D>>("_pend"));
        Assert.Empty(d.F<Queue<long>>("_order"));
        Assert.Empty(d.F<Dictionary<long, int>>("_reps"));
        Assert.Equal(0, d.F<int>("_sent"));
    }

    [Fact]
    public void Nothing_is_sent_while_attached()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b);
        See(d, 11); d.Set("_foe", true); d.Prog.TestNote();
        Assert.NotEmpty(d.F<Dictionary<long, Vector3D>>("_pend"));
        Drive(d, 5 * Prog.TestCallSec);
        Assert.Empty(d.SentOn(Ch));
        Assert.Empty(d.F<Dictionary<long, Vector3D>>("_pend"));
    }

    [Fact]
    public void In_the_port_an_enemy_in_sight_is_not_called_out()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b);
        w.Tick("stop");                     // stays in the port
        d.Enemy(11);
        d.Run(4 * Prog.TestCallSec);
        Assert.Equal("Docked", d.State);
        Assert.True(d.F<bool>("_foe"));
        Assert.Empty(d.SentOn(Ch));
    }

    [Fact]
    public void In_a_fight_the_enemy_it_sees_is_called_out_CallTimes_times()
    {
        var w = new World(); var d = Free(w);
        w.Tick("atak");
        Assert.Equal("Fight", d.State);
        d.Enemy(11);
        d.Run(12 * Prog.TestCallSec);
        Assert.Equal("Fight", d.State);
        var sent = d.SentOn(Ch);
        Assert.Equal(Prog.TestCallTimes, sent.Count);
        for (int i = 1; i < sent.Count; i++) Assert.True(sent[i].Time - sent[i - 1].Time >= Prog.TestCallSec - 1e-6, "calls " + (sent[i].Time - sent[i - 1].Time) + " s apart");
        Assert.All(sent, s => Assert.IsType<MyTuple<Vector3D, double>>(s.Data));
        Assert.Contains("Wezwanie: nadane " + Prog.TestCallTimes + "x", d.Panel);
    }

    // ---- the relay beside the base

    [Fact]
    public void Home_in_reach_of_the_base_it_passes_the_place_of_the_fight_on_CallTimes_times()
    {
        var w = new World(); var d = Free(w);
        var spot = new Vector3D(7000, 100, -50);
        d.Prog.TestEnter("Home");
        d.Set("_spotOk", true); d.Set("_spot", spot);
        var at = Drive(d, 20 * Prog.TestCallSec, () => d.Set("_dpHeardT", d.F<double>("_dpT")));     // the base answers all the time
        var sent = d.SentOn(Ch);
        Assert.Equal(Prog.TestCallTimes, sent.Count);
        Assert.All(sent, s => Assert.Equal(spot, Place(s)));
        for (int i = 1; i < at.Count; i++) Assert.True(at[i] - at[i - 1] >= Prog.TestCallSec - 1e-6);
    }

    [Fact]
    public void No_relay_without_an_answer_of_the_base()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Home");
        d.Set("_spotOk", true); d.Set("_spot", new Vector3D(7000, 0, 0));
        d.Set("_dpHeardT", d.F<double>("_dpT") - 6);        // the last answer 6 s ago
        Drive(d, 5 * Prog.TestCallSec);
        Assert.Empty(d.SentOn(Ch));
    }

    [Fact]
    public void No_relay_without_a_place_of_a_fight()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Home");
        Drive(d, 5 * Prog.TestCallSec, () => d.Set("_dpHeardT", d.F<double>("_dpT")));
        Assert.Empty(d.SentOn(Ch));
    }

    [Fact]
    public void A_new_fight_is_news_for_the_base_again()
    {
        var w = new World(); var d = Free(w);
        d.Prog.TestEnter("Home");
        d.Set("_spotOk", true); d.Set("_spot", new Vector3D(7000, 0, 0));
        Drive(d, 10 * Prog.TestCallSec, () => d.Set("_dpHeardT", d.F<double>("_dpT")));
        d.Prog.TestEnter("Fight");
        d.Prog.TestEnter("Home");
        Drive(d, 10 * Prog.TestCallSec, () => d.Set("_dpHeardT", d.F<double>("_dpT")));
        Assert.Equal(2 * Prog.TestCallTimes, d.SentOn(Ch).Count);
    }

    [Fact]
    public void Flying_home_with_the_base_answering_it_relays_the_fight()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(6000, 0, 0));
        var spot = new Vector3D(-3000, 0, 0);
        w.Tick("wroc");
        d.Set("_spotOk", true); d.Set("_spot", spot);
        d.Run(6 * Prog.TestCallSec, i => { if (i % 6 == 0) b.Answer(d); });
        var sent = d.SentOn(Ch);
        Assert.Equal(Prog.TestCallTimes, sent.Count);
        Assert.All(sent, s => Assert.Equal(spot, Place(s)));
    }

    // ---- hearing a call

    [Fact]
    public void A_call_in_the_port_makes_it_leave_and_fly_there()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b);
        var at = new Vector3D(4000, 0, 0);
        Call(w, at);
        d.Run(3);
        Assert.Equal(1, d.F<int>("_heard"));
        Assert.Equal("przyjete, wylatuje", d.F<string>("_heardTxt"));
        Assert.True(d.F<bool>("_wantOut"));
        Assert.True(d.F<bool>("_alarm"));
        Assert.Equal(Other, d.F<long>("_callFrom"));
        Assert.Equal(at, d.F<Vector3D>("_spot"));
        // No consent of the base: out without it after ConsentSec.
        var states = new List<string>();
        d.Run(Prog.TestConsentSec + 60, i => { if (states.Count == 0 || states.Last() != d.State) states.Add(d.State); });
        Assert.Equal(new[] { "Docked", "Leave", "Back" }, states.Take(3));
        Assert.False(d.Prog.TestAttached);
    }

    [Fact]
    public void With_the_consent_of_the_base_it_leaves_at_once()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b);
        Call(w, new Vector3D(4000, 0, 0));
        d.Run(4, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.NotEqual("Docked", d.State);
        Assert.False(d.Prog.TestAttached);
    }

    [Fact]
    public void A_call_to_a_drone_standing_in_space_sends_it_there()
    {
        var w = new World(); var d = Free(w);
        var at = new Vector3D(0, 3000, 0);
        Call(w, at);
        d.Run(3);
        Assert.Equal("Back", d.State);
        Assert.Equal("przyjete, lece", d.F<string>("_heardTxt"));
        Assert.Equal(at, d.F<Vector3D>("_spot"));
        Assert.Equal(Other, d.F<long>("_callFrom"));
        // And it gets nearer.
        d.Run(20);
        Assert.True(Vector3D.Distance(w.Pos, at) < 2900, "still " + Vector3D.Distance(w.Pos, at) + " m away");
    }

    [Fact]
    public void A_call_of_the_old_version_with_the_place_only_counts_too()
    {
        var w = new World(); var d = Free(w);
        Call(w, (object)new Vector3D(0, 3000, 0));
        d.Run(3);
        Assert.Equal("Back", d.State);
    }

    [Fact]
    public void A_call_on_patrol_sends_it_there()
    {
        var w = new World(); var d = Free(w, Prog.TestBaseKey + "=0;0;-2000;100");
        w.Tick("patrol");
        Assert.Equal("Patrol", d.State);
        Call(w, new Vector3D(0, 3000, 0));
        d.Run(1);
        Assert.Equal("Back", d.State);
    }

    [Fact]
    public void A_call_from_too_far_is_refused()
    {
        var w = new World(); var d = Free(w);
        Call(w, new Vector3D(Prog.TestCallM + 500, 0, 0));
        d.Run(3);
        Assert.Equal("Idle", d.State);
        Assert.StartsWith("za daleko", d.F<string>("_heardTxt"));
        Assert.Equal(1, d.F<int>("_heard"));
        Assert.Contains("Wezwania odebrane: 1, ostatnie: za daleko", d.Panel);
    }

    [Fact]
    public void A_call_after_stop_is_refused()
    {
        var w = new World(); var d = Free(w);
        w.Tick("stop");
        d.Run(2);
        Call(w, new Vector3D(0, 3000, 0));
        d.Run(3);
        Assert.Equal("Idle", d.State);
        Assert.StartsWith("nie lece", d.F<string>("_heardTxt"));
    }

    [Fact]
    public void A_call_to_a_drone_in_space_with_a_low_battery_is_refused()
    {
        var w = new World(); var d = new Drone(w);
        d.Charge((Prog.TestHomeCharge + Prog.TestDoomCharge) / 2);
        d.Boot(); d.Run(2);
        Call(w, new Vector3D(0, 3000, 0));
        d.Run(3);
        Assert.Equal("Idle", d.State);
        Assert.StartsWith("nie gotowy: ", d.F<string>("_heardTxt"));
    }

    [Fact]
    public void A_call_in_the_port_with_a_battery_that_charges_is_refused()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Charge((Prog.TestHomeCharge + Prog.TestReadyCharge) / 2);
        d.Boot(); d.Run(2);
        Call(w, new Vector3D(4000, 0, 0));
        d.Run(Prog.TestConsentSec + 10);
        Assert.Equal("Docked", d.State);
        Assert.False(d.F<bool>("_wantOut"));
        Assert.StartsWith("nie gotowy: ", d.F<string>("_heardTxt"));
    }

    [Fact]
    public void A_call_in_the_port_without_ammunition_is_refused()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Magazine.Add(Drone.Ammo, -5);
        d.Boot(); d.Run(2);
        Call(w, new Vector3D(4000, 0, 0));
        d.Run(5);
        Assert.Equal("Docked", d.State);
        Assert.Equal("nie gotowy: brak amunicji", d.F<string>("_heardTxt"));
    }

    [Fact]
    public void A_call_in_a_fight_of_its_own_is_refused()
    {
        var w = new World(); var d = Free(w);
        w.Tick("atak");
        Call(w, new Vector3D(0, 3000, 0));
        d.Run(1);
        Assert.Equal("Fight", d.State);
        Assert.StartsWith("zajety", d.F<string>("_heardTxt"));
    }

    [Fact]
    public void A_call_with_other_data_is_refused()
    {
        var w = new World(); var d = Free(w);
        Call(w, (object)"gdzies tam");
        d.Run(3);
        Assert.Equal("Idle", d.State);
        Assert.Equal(1, d.F<int>("_heard"));
        Assert.Equal("inna wersja skryptu u nadawcy", d.F<string>("_heardTxt"));
    }

    [Fact]
    public void On_its_way_only_the_drone_that_called_may_move_the_place()
    {
        var w = new World(); var d = Free(w);
        Call(w, new Vector3D(0, 3000, 0));
        d.Run(3);
        Assert.Equal("Back", d.State);
        Call(w, new Vector3D(3000, 0, 0), Other + 1);
        d.Run(1);
        Assert.Equal(new Vector3D(0, 3000, 0), d.F<Vector3D>("_spot"));
        Call(w, new Vector3D(0, 3500, 0));
        d.Run(1);
        Assert.Equal(new Vector3D(0, 3500, 0), d.F<Vector3D>("_spot"));
        Assert.Equal(3, d.F<int>("_heard"));
    }
}
