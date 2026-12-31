using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>What the review of 2026-12-30 found.</summary>
public class TestsReview
{
    static Radio Near(World w, out Drone d, Vector3D at, Action<Drone> before = null)
    {
        d = new Drone(w); d.Sit();
        d.Pb.V["CustomData"] = FormattableString.Invariant($"Baza={at.X};{at.Y};{at.Z};100");
        if (before != null) before(d);
        var r = new Radio(w, d, new Base(w, at));
        d.Boot(); w.Sec(2);
        return r;
    }

    static List<P> Side(IEnumerable<P> thr, Vector3D push) { return thr.Where(t => Vector3D.Dot(World.Matrix(t).Backward, push) > 0.7).ToList(); }
    static void Break(IEnumerable<P> all) { foreach (var b in all) b.V["IsFunctional"] = false; }

    [Fact]
    public void Dok_without_thrust_to_one_side_does_not_let_go_of_the_ground()
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0));
        d.Gear.V["IsLocked"] = true; Break(Side(d.IonThr.Concat(d.H2Thr), Vector3D.Up)); w.Sec(2);
        w.Tick("dok");
        Assert.Equal("Idle", d.State); Assert.True(d.Gear.Get<bool>("IsLocked")); Assert.True(w.Dampeners);
        w.Sec(2); Assert.Contains("brak ciagu", d.Panel);
        Assert.All(d.H2Thr.Where(t => t.Get<bool>("IsFunctional")), t => Assert.True(t.Get<bool>("Enabled")));
    }

    [Fact]
    public void Ion_side_lost_and_no_hydrogen_is_refused_and_with_hydrogen_it_flies()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        var side = new[] { Vector3D.Right, Vector3D.Left, Vector3D.Up, Vector3D.Down, Vector3D.Forward, Vector3D.Backward }.First(x => Side(d.H2Thr, x).Count > 0);
        d.Gear.V["IsLocked"] = true; Break(Side(d.IonThr, side)); d.Fill(0); w.Sec(2);
        w.Tick("dok"); Assert.Equal("Idle", d.State); Assert.True(d.Gear.Get<bool>("IsLocked"));
        d.Fill(1); w.Sec(2); w.Tick("dok"); Assert.Equal("Home", d.State); Assert.True(d.F<bool>("_boost"));
    }

    [Fact]
    public void Ion_thrusters_switched_off_by_hand_are_no_reason_to_refuse()
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0));
        d.Gear.V["IsLocked"] = true; foreach (var t in d.IonThr) t.V["Enabled"] = false; w.Sec(2);
        w.Tick("dok"); Assert.Equal("Home", d.State); w.Sec(5); Assert.Equal("Home", d.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_cockpit_and_remote_it_stops_the_ship(bool stop)
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(15); Assert.True(w.Vel.Length() > 10);
        w.Destroy(d.Rc); w.Destroy(d.Pit);
        r.Fly(1); if (stop) w.Tick("stop");
        r.Fly(120);
        Assert.True(w.Vel.Length() < 0.5, "v " + w.Vel.Length() + "\n" + d.Panel);
        Assert.Equal("Idle", d.State); Assert.Contains("kokpit", d.Panel);
        Assert.All(d.IonThr, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
        w.Tick("dok"); Assert.Equal("Idle", d.State);
    }

    [Fact]
    public void A_cockpit_back_while_it_brakes_gets_the_controls()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(15);
        d.Rc.V["IsFunctional"] = d.Pit.V["IsFunctional"] = false; r.Fly(2); d.Pit.V["IsFunctional"] = true; r.Fly(2);
        Assert.Equal("Idle", d.State); Assert.True(w.Dampeners);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_move_block_switched_off_is_switched_on_again_while_nobody_is_aboard(bool refresh)
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(15); Assert.True(d.Runs);
        d.Move.V["Enabled"] = false; d.MoveSet["ActivateBehavior"] = false; d.Def.V["Enabled"] = false; d.DefSet["ActivateBehavior"] = false;
        if (refresh) w.Tick("odswiez");
        w.Sec(2.5);
        Assert.True(d.Runs); Assert.True(d.Def.Get<bool>("Enabled")); Assert.Equal(true, d.DefSet["ActivateBehavior"]);
    }

    [Fact]
    public void No_ai_behavior_switch_is_told()
    {
        var w = new World(); var d = new Drone(w); d.MoveSet.Remove("ActivateBehavior"); d.Def.F.Remove("get_IsFleeing");
        d.Boot(); w.Sec(3);
        Assert.Contains("AI Behavior", d.Panel);
    }

    [Fact]
    public void The_lower_connector_marked_lines_up_with_the_port()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-101.25, 0, 0), x => x.Low.V["CustomName"] = "Dol [Dok]");
        w.Pos = new Vector3D(400, 0, 0); Assert.Same(d.Low.O, d.F<object>("_con"));
        w.Tick("dok");
        double best = 1e9;
        r.Fly(300, () => { var m = World.Matrix(d.Low); if (d.State == "Dock") best = Math.Min(best, Vector3D.Distance(m.Translation + m.Forward * 1.25, r.B.Face.Translation)); });
        Assert.True(best < 0.6, "best " + best + "\n" + d.Panel);
    }

    [Fact]
    public void After_a_recompile_the_hydrogen_thrusters_still_help()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        var side = new[] { Vector3D.Right, Vector3D.Left, Vector3D.Up, Vector3D.Down, Vector3D.Forward, Vector3D.Backward }.First(x => Side(d.H2Thr, x).Count > 0);
        Break(Side(d.IonThr, side)); w.Sec(1);
        w.Tick("dok"); r.Fly(10); Assert.True(d.F<bool>("_boost"));
        d.Boot(d.Storage); r.Fly(10);
        Assert.Equal("Home", d.State); Assert.True(d.F<bool>("_boost"));
    }

    [Theory]
    [InlineData(0, 0.45, 0)]
    [InlineData(0, 0, -0.45)]
    [InlineData(0.45, 0, 0)]
    public void Weak_gravity_does_not_push_it_off_the_axis(double x, double y, double z)
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-101.25, 0, 0));
        w.Pos = new Vector3D(400, 0, 0); w.Grav = new Vector3D(x, y, z); w.Sec(1.5);
        int tries = 0; w.Tick("dok"); r.Fly(400, () => tries = Math.Max(tries, d.F<int>("_tries")));
        Assert.True(d.State == "Docked", d.Panel); Assert.Equal(0, tries);
    }

    [Fact]
    public void Ignore_keeps_what_the_player_has_set()
    {
        var w = new World(); var d = new Drone(w);
        foreach (var b in new[] { d.Jump, d.Move, d.H2[0], d.Pit }) { b.V["CustomName"] = "X Ignore"; b.V["ShowOnHUD"] = true; }
        d.Jump.V["Recharge"] = false; d.Jump.V["Enabled"] = false; d.H2[0].V["Enabled"] = false; d.H2[0].V["Stockpile"] = true; d.Move.V["CollisionAvoidance"] = false;
        d.Boot(); w.Sec(3); w.Tick("odswiez");
        Assert.True(d.Pit.Get<bool>("ShowOnHUD")); Assert.False(d.Jump.Get<bool>("Recharge")); Assert.False(d.Jump.Get<bool>("Enabled"));
        Assert.False(d.H2[0].Get<bool>("Enabled")); Assert.True(d.H2[0].Get<bool>("Stockpile")); Assert.False(d.Move.Get<bool>("CollisionAvoidance"));
        Assert.False(d.H2[1].Get<bool>("Stockpile"));
    }

    [Fact]
    public void Without_cockpit_and_remote_it_holds_in_gravity_until_one_is_back()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0)); w.Grav = new Vector3D(0, -0.45, 0); w.Sec(1.5);
        w.Tick("dok"); r.Fly(15);
        d.Rc.V["IsFunctional"] = d.Pit.V["IsFunctional"] = false;
        r.Fly(90); double most = 0; r.Fly(40, () => most = Math.Max(most, w.Vel.Length()));
        Assert.True(most < 0.5, "v " + most + "\n" + d.Panel);
        d.Pit.V["IsFunctional"] = true; r.Fly(2);
        Assert.Equal("Idle", d.State); Assert.True(w.Dampeners);
    }

    // At every moment between two looks at the gyros (0.5 s = 3 ticks).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Gyros_lost_just_before_dok_keep_it_on_the_ground(int ticks)
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0)); d.Gear.V["IsLocked"] = true; w.Sec(2);
        for (int i = 0; i < ticks; i++) w.Tick();
        Break(d.Gyros); w.Tick("dok");
        Assert.Equal("Idle", d.State); Assert.True(d.Gear.Get<bool>("IsLocked")); w.Sec(1.2); Assert.Contains("gyro zniszczone", d.Panel);
    }

    [Theory]
    [InlineData("ignored")]
    [InlineData("off")]
    [InlineData("emptied")]
    [InlineData("no power")]
    public void Hydrogen_that_no_tank_gives_does_not_count(string what)
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0), x => { if (what == "ignored") foreach (var t in x.H2) { t.V["CustomName"] = "T Ignore"; t.V["Stockpile"] = true; } });
        var side = new[] { Vector3D.Right, Vector3D.Left, Vector3D.Up, Vector3D.Down, Vector3D.Forward, Vector3D.Backward }.First(x => Side(d.H2Thr, x).Count > 0);
        d.Gear.V["IsLocked"] = true; Break(Side(d.IonThr, side)); w.Sec(2);
        if (what == "off") foreach (var t in d.H2) t.V["Enabled"] = false;
        if (what == "emptied") d.Fill(0);
        if (what == "no power") foreach (var t in d.H2) t.V["IsWorking"] = false;
        w.Tick("dok");
        Assert.Equal("Idle", d.State); Assert.True(d.Gear.Get<bool>("IsLocked"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_flee_that_cannot_be_confirmed_is_not_called_ready(bool move)
    {
        var w = new World(); var d = new Drone(w); d.Def.F["get_IsFleeing"] = a => false;
        (move ? d.MoveSet : d.DefSet).Remove("ActivateBehavior");
        d.Boot(); w.Sec(15); Assert.DoesNotContain("gotowa", d.Panel); Assert.Contains("AI Behavior", d.Panel);
        w.Tick("odswiez"); w.Sec(3); Assert.DoesNotContain("gotowa", d.Panel); Assert.Contains("AI Behavior", d.Panel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_hold_in_gravity_goes_on_after_a_recompile(bool onHydrogen)
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0)); w.Grav = new Vector3D(0, -0.45, 0);
        if (onHydrogen) { Break(Side(d.IonThr, Vector3D.Up)); d.Fill(0.26); }
        w.Sec(1.5); w.Tick("dok"); r.Fly(15); Assert.Equal("Home", d.State);
        d.Rc.V["IsFunctional"] = d.Pit.V["IsFunctional"] = false; r.Fly(90);
        if (onHydrogen) { d.Fill(0.24); r.Fly(2); }
        d.Prog.Save(); d.Boot(d.Storage);
        double most = 0; r.Fly(40, () => most = Math.Max(most, w.Vel.Length()));
        Assert.True(most < 0.5, "v " + most + "\n" + d.Panel); Assert.Equal("Home", d.State);
    }

    [Fact]
    public void Storage_of_the_version_before_is_still_read()
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0)); w.Tick("ucieczka");
        var f = d.Storage.Split('@'); var old = string.Join("|", f[0].Split('|').Take(12)) + "@" + f[1];
        d.Set("_fleeOn", true); d.Boot(old); Assert.False(d.F<bool>("_fleeOn"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Power_lost_just_before_dok_keeps_it_on_the_ground(int ticks)
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0)); d.Gear.V["IsLocked"] = true;
        foreach (var x in d.Reactors) { x.V["IsWorking"] = true; x.V["CurrentOutput"] = 2f; }
        d.Engine.V["IsFunctional"] = false; d.Charge(0.01); w.Sec(2);
        for (int i = 0; i < ticks; i++) w.Tick();
        Break(d.Reactors); w.Tick("dok");
        Assert.Equal("Idle", d.State); Assert.True(d.Gear.Get<bool>("IsLocked")); w.Sec(1.2); Assert.Contains("koniec pradu", d.Panel);
    }

    // ticks: between the loss of the cockpit and that of the ion thrusters; 360: it hangs still by then or brakes.
    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(1, 0.24)]
    [InlineData(4, 0.24)]
    [InlineData(360, 0.24)]
    public void Ions_and_the_cockpit_lost_together_the_hydrogen_ones_hold_it(int ticks, double gas)
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0)); w.Grav = new Vector3D(0, -0.45, 0); w.Sec(1.5);
        w.Tick("dok"); r.Fly(15); Assert.False(d.F<bool>("_boost"));
        d.Fill(gas); d.Rc.V["IsFunctional"] = d.Pit.V["IsFunctional"] = false;
        for (int i = 0; i < ticks; i++) w.Tick();
        Break(Side(d.IonThr, Vector3D.Up)); r.Fly(90);
        double most = 0; r.Fly(30, () => most = Math.Max(most, w.Vel.Length()));
        Assert.True(most < 0.5, "v " + most + "\n" + d.Panel);
    }

    static string[] Log(Drone d) { return d.Pit.Get<string>("CustomData").Split('\n'); }

    [Fact]
    public void Enemies_are_logged_as_gps_lines_in_the_cockpit()
    {
        var w = new World(); var d = new Drone(w); d.Sit();
        d.Pit.V["CustomData"] = "moje\nGPS:Baza (ostatnio):-548806:-778271:-374492:#FFF1C875:\n";
        d.Boot(); w.Sec(3); Assert.Equal(3, Log(d).Length);
        d.Target(new Vector3D(700.4, -20, 30), 987654242); w.Sec(3);
        var l = Log(d);
        Assert.Equal("moje", l[0]); Assert.Equal("GPS:Baza (ostatnio):-548806:-778271:-374492:#FFF1C875:", l[1]);
        // The expression of the game itself (Sandbox.Game.dll).
        var m = System.Text.RegularExpressions.Regex.Match(l[2], @"^GPS:([^:]{0,32}):([\d\.-]*):([\d\.-]*):([\d\.-]*):(#[A-Fa-f0-9]{6}(?:[A-Fa-f0-9]{2})?):$");
        Assert.True(m.Success, l[2]); Assert.StartsWith("Wrog duzy 987654242 ", m.Groups[1].Value);
        Assert.Equal("700 -20 30", m.Groups[2].Value + " " + m.Groups[3].Value + " " + m.Groups[4].Value);
        // It moves: the same line, not at once. Another one comes first.
        d.Target(new Vector3D(900, 0, 0), 987654242); w.Sec(3); Assert.Contains(":700:", Log(d)[2]);
        w.Sec(15); Assert.Contains(":900:0:0:", Log(d)[2]); Assert.Equal(4, Log(d).Length);
        d.Target(new Vector3D(0, 800, 0), 11); w.Sec(17);
        Assert.Contains("duzy 000000011 ", Log(d)[2]); Assert.Contains("duzy 987654242 ", Log(d)[3]); Assert.Equal(5, Log(d).Length);
        // Recompile: no second line of the same one.
        d.Boot(); w.Sec(3); Assert.Equal(5, Log(d).Length);
    }

    [Fact]
    public void The_enemy_log_drops_the_oldest_and_leaves_an_ignored_cockpit_alone()
    {
        var w = new World(); var d = new Drone(w); d.Sit();
        d.Pit.V["CustomData"] = string.Join("\n", Enumerable.Range(1, 20).Select(i => "GPS:Wrog maly " + i.ToString("000000000") + " 01.01 10.00:1:2:3:#FFFF0000:")) + "\nkoniec";
        d.Boot(); d.Target(new Vector3D(700, 0, 0)); w.Sec(3);
        var l = Log(d);
        Assert.Equal(21, l.Length); Assert.Contains("duzy 000004242 ", l[0]); Assert.Contains("maly 000000019 ", l[19]); Assert.Equal("koniec", l[20]);

        w = new World(); d = new Drone(w); d.Sit(); d.Pit.V["CustomName"] = "Fotel Ignore"; d.Pit.V["CustomData"] = "x";
        d.Boot(); d.Target(new Vector3D(700, 0, 0)); w.Sec(3);
        Assert.Equal("x", d.Pit.Get<string>("CustomData"));
    }

    static Drone Logs(World w, string data) { var d = new Drone(w); d.Sit(); d.Pit.V["CustomData"] = data; d.Boot(); return d; }

    [Fact]
    public void The_enemy_log_may_be_all_there_is_without_a_line_end()
    {
        var w = new World(); var d = Logs(w, ""); d.Target(new Vector3D(700, 0, 0), 11); w.Sec(3);
        d.Pit.V["CustomData"] = Log(d)[0]; d.Boot(); w.Sec(3);
        Assert.Single(Log(d)); Assert.Contains("duzy 000000011 ", Log(d)[0]);
    }

    [Fact]
    public void Gps_lines_of_the_pilot_are_not_taken_for_the_log()
    {
        string mine = "GPS:Wrog duzy 000000011 baza:1:2:3:#FFF1C875:\nGPS:Wrog duzy 00011 baza:1:2:3:#FFF1C875:"
            + "\nGPS:Wrog duzy 000000011 31.12 12.01:1:2:3:#FFF1C875:\nGPS:Wrog duzy 000000011 31.12 12.01: tu stal\nGPS:Wrog duzy 000000011 31.12 12.01:1:2:3:#FFFF0000: tu stal"
            + "\nGPS:Wrog duzy 0000000110 31.12 12.01:1:2:3:#FFFF0000:";
        for (int i = 0; i < 25; i++) mine += "\nGPS:Wrog baza " + i + ":1:2:3:#FFFF0000:";
        var w = new World(); var d = Logs(w, mine); d.Target(new Vector3D(700, 0, 0), 11); w.Sec(3);
        Assert.StartsWith(mine + "\nGPS:Wrog duzy 000000011 ", d.Pit.Get<string>("CustomData")); Assert.Equal(32, Log(d).Length);
    }

    [Fact]
    public void Enemies_with_the_same_end_of_the_number_have_lines_of_their_own()
    {
        var w = new World(); var d = Logs(w, ""); d.Target(new Vector3D(700, 0, 0), 11); w.Sec(3); d.Target(new Vector3D(800, 0, 0), 100011); w.Sec(17);
        Assert.Equal(2, Log(d).Count(x => x.StartsWith("GPS:Wrog duzy ")));
    }

    [Fact]
    public void The_one_seen_last_comes_first()
    {
        var w = new World(); var d = Logs(w, ""); d.Target(new Vector3D(700, 0, 0), 11); w.Sec(3);
        d.Target(new Vector3D(800, 0, 0), 22); w.Sec(4); d.Target(new Vector3D(700, 0, 0), 11); w.Sec(12);
        Assert.Contains("000000011 ", Log(d)[0]); Assert.Contains("000000022 ", Log(d)[1]);
    }
}

/// <summary>Neutrals that shoot, and what the ship takes in the port (2026-12-31).</summary>
public class TestsNeutral
{
    static readonly Vector3D Bad = new Vector3D(600, 0, 0);
    static void Blow(World w, P b) { var s = w.Slim(b); s.V["CurrentDamage"] = s.Get<float>("CurrentDamage") + 20f; }
    static bool On(Drone d) { var all = d.Gatlings.Concat(d.BigGuns).Select(t => t.Get<bool>("TargetNeutrals")).Distinct().ToList(); Assert.Single(all); return all[0]; }
    static Drone Start(World w) { var d = new Drone(w); d.Boot(); w.Sec(10); Assert.False(On(d)); return d; }
    static void Volley(World w, Drone d, int n = 3, double every = 4) { for (int i = 0; i < n; i++) { Blow(w, d.Gyros[0]); w.Sec(every); } }

    [Fact]
    public void Hit_again_and_again_without_an_enemy_the_turrets_take_neutrals_for_a_minute()
    {
        var w = new World(); var d = Start(w);
        Volley(w, d); Assert.True(On(d)); Assert.Contains("neutralni", d.Panel);
        w.Sec(50); Assert.True(On(d));
        w.Sec(12); Assert.False(On(d)); Assert.DoesNotContain("neutralni", d.Panel);
    }

    [Fact]
    public void One_blow_is_not_enough_nor_two_far_apart()
    {
        var w = new World(); var d = Start(w);
        foreach (var b in d.IonThr) Blow(w, b);
        w.Sec(1); foreach (var b in d.H2Thr) Blow(w, b);      // the rest of the same crash
        w.Sec(25); Assert.False(On(d));
        Blow(w, d.Gyros[0]); w.Sec(5); Assert.False(On(d));
    }

    [Fact]
    public void With_an_enemy_in_sight_the_hits_are_his()
    {
        var w = new World(); var d = Start(w);
        d.Target(Bad); w.Sec(2); Volley(w, d, 5); Assert.False(On(d));
        d.NoTarget(); w.Sec(40); Assert.False(On(d));
        Volley(w, d); Assert.True(On(d));
    }

    [Fact]
    public void Welding_elsewhere_hides_no_hit()
    {
        var w = new World(); var d = new Drone(w); w.Slim(d.Gear).V["CurrentDamage"] = 900f; d.Boot(); w.Sec(10);
        for (int i = 0; i < 24; i++) { var s = w.Slim(d.Gear); s.V["CurrentDamage"] = s.Get<float>("CurrentDamage") - 36f; if (i % 6 == 0) Blow(w, d.Gyros[0]); w.Sec(0.5); }
        Assert.True(On(d));
    }

    [Fact]
    public void Not_in_the_port_and_docking_ends_it()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port); d.Boot(); w.Sec(10);
        Volley(w, d, 5); Assert.False(On(d));
        w = new World(); d = new Drone(w); b = new Base(w, new Vector3D(1000, 0, 0)); d.Boot(); w.Sec(10);
        Volley(w, d); Assert.True(On(d));
        d.SitIn(b.Port); w.Sec(5); Assert.False(On(d));
    }

    [Fact]
    public void Refresh_keeps_it_and_recompile_ends_it_and_an_ignored_turret_stays_out()
    {
        var w = new World(); var d = new Drone(w); d.Gatlings[3].V["CustomName"] = "Moja Ignore"; d.Gatlings[3].V["TargetNeutrals"] = false; d.Boot(); w.Sec(10);
        Volley(w, d); Assert.True(d.Gatlings[0].Get<bool>("TargetNeutrals")); Assert.False(d.Gatlings[3].Get<bool>("TargetNeutrals"));
        w.Tick("odswiez"); w.Sec(2); Assert.True(d.Gatlings[0].Get<bool>("TargetNeutrals"));
        d.Boot(); w.Sec(3); Assert.False(d.Gatlings[0].Get<bool>("TargetNeutrals"));
    }

    [Fact]
    public void A_turret_that_fails_does_not_leave_the_others_on_neutrals()
    {
        var w = new World(); var d = Start(w); var bad = d.Gatlings[1];
        bad.F["set_TargetNeutrals"] = a => { throw new Exception("test"); };
        Volley(w, d); Assert.True(d.Gatlings[0].Get<bool>("TargetNeutrals")); Assert.True(d.BigGuns[0].Get<bool>("TargetNeutrals"));
        w.Sec(65); Assert.All(d.Gatlings.Concat(d.BigGuns).Where(t => t != bad), t => Assert.False(t.Get<bool>("TargetNeutrals")));
        // What failed is tried again.
        bad.F.Remove("set_TargetNeutrals"); Volley(w, d); Assert.True(On(d));
        bad.F["set_TargetNeutrals"] = a => { throw new Exception("test"); }; w.Sec(65); Assert.True(bad.Get<bool>("TargetNeutrals"));
        bad.F.Remove("set_TargetNeutrals"); w.Sec(2); Assert.False(On(d));
    }

    [Fact]
    public void Leaving_the_port_does_not_bring_it_back()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.Boot(); w.Sec(10);
        Volley(w, d); Assert.True(On(d));
        d.SitIn(b.Port); w.Sec(5); Assert.False(On(d));
        World.Lock(d.Con, null); w.Sec(5); Assert.False(On(d));
        Blow(w, d.Gyros[0]); w.Sec(3); Assert.False(On(d));                      // the first of a new series
    }

    [Fact]
    public void A_short_stop_in_the_port_ends_it_too()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); var b = new Base(w, new Vector3D(1000, 0, 0)); d.Boot(); w.Sec(10);
        for (int k = 0; k < 6; k++)                                              // at any moment between two looks
        {
            Volley(w, d); Assert.True(On(d));
            for (int i = 0; i < k; i++) w.Tick();
            d.SitIn(b.Port); w.Tick(); w.Sec(0.5); Assert.False(On(d));
            World.Lock(d.Con, null); w.Sec(4); Assert.False(On(d)); w.Sec(25);
        }
    }

    [Fact]
    public void The_autopilot_ends_it_in_the_run_that_locks_the_port()
    {
        var w = new World(); var d = new Drone(w); var at = new Vector3D(-101.25, 0, 0); d.Pb.V["CustomData"] = "Baza=-101.25;0;0;100";
        var r = new Radio(w, d, new Base(w, at)); w.Pos = new Vector3D(110, 0, 0); d.Boot(); w.Sec(2);
        w.Tick("dok"); bool before = false; bool? after = null;
        // Hit on and on until the port has it; nobody aboard: in the port the next run comes seconds later.
        r.Fly(400, () =>
        {
            if (after.HasValue) return;
            if (d.State != "Docked") { before = On(d); d.Set("_neutT", d.F<double>("_time")); }
            else { after = On(d); World.Lock(d.Con, null); }
        });
        Assert.True(before); Assert.True(after.HasValue, d.State + d.Panel); Assert.False(after.Value); Assert.False(On(d));
    }

    [Fact]
    public void Damage_from_the_end_of_the_stay_is_no_hit_in_flight()
    {
        for (int k = 0; k < 6; k++)
        {
            var w = new World(); var d = new Drone(w); d.Sit(); var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port); d.Boot(); w.Sec(10);
            for (int i = 0; i < k; i++) w.Tick();
            Blow(w, d.Gyros[0]); w.Sec(0.5); World.Lock(d.Con, null); w.Sec(5);
            Blow(w, d.Gyros[0]); w.Sec(3); Assert.False(On(d));
        }
    }

    [Fact]
    public void A_hit_by_an_enemy_or_in_the_port_does_not_begin_a_series()
    {
        var w = new World(); var d = Start(w);
        d.Target(Bad); w.Sec(2); Blow(w, d.Gyros[0]); w.Sec(1); d.NoTarget(); w.Sec(8);
        Blow(w, d.Gyros[0]); w.Sec(3); Assert.False(On(d));
        w = new World(); d = Start(w);
        Blow(w, d.Gyros[0]); w.Sec(1); d.Target(Bad); w.Sec(2); d.NoTarget(); w.Sec(8);      // an enemy between the two
        Blow(w, d.Gyros[0]); w.Sec(3); Assert.False(On(d));
        w = new World(); d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port); d.Boot(); w.Sec(10);
        Blow(w, d.Gyros[0]); w.Sec(2); World.Lock(d.Con, null); w.Sec(4); Blow(w, d.Gyros[0]); w.Sec(3); Assert.False(On(d));
    }

    [Fact]
    public void A_gun_without_a_conveyor_way_does_not_hold_up_the_others()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); w.CargoOf(d.Gatlings[0]).Linked = false; d.SitIn(b.Port); d.Boot(); w.Sec(120);
        Assert.Equal(5.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm"));
        Assert.All(d.Gatlings.Skip(1), g => Assert.Equal(20.0, w.CargoOf(g).Amount("NATO_25x184mm")));
        Assert.Equal(20.0, Box(w, d).Amount("NATO_25x184mm"));
        Assert.Contains("brak dostawy", d.Panel); Assert.DoesNotContain("w bazie", d.Panel);
    }

    static readonly string[] Shells = { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm" };
    static readonly string[] Parts = { "SteelPlate=600", "Construction=400", "InteriorPlate=100", "MetalGrid=100", "LargeTube=40", "SmallTube=100", "Motor=40", "Computer=60", "Thrust=80" };

    static Base Rich(World w)
    {
        var b = new Base(w, new Vector3D(1000, 0, 0));
        b.Stock.Add("Ingot", "Uranium", 1000); b.Stock.Add("Ore", "Ice", 100000);
        foreach (string k in Shells) b.Stock.Add("AmmoMagazine", k, 1000);
        foreach (string p in Parts) b.Stock.Add("Component", p.Split('=')[0], 5000);
        return b;
    }
    static Cargo Box(World w, Drone d) { return w.CargoOf(d.Boxes.Single(x => d.Name(x).Contains("[Ammo]"))); }

    [Fact]
    public void Port_fills_the_guns_and_the_box_with_magazines_and_parts()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(120);
        Assert.All(d.Gatlings, g => Assert.Equal(20.0, w.CargoOf(g).Amount("NATO_25x184mm")));
        // A gun of the simulator holds 1 m3: ten shells of the artillery (0.1 m3 each), and full is enough.
        Assert.All(d.BigGuns, g => Assert.Equal(w.CargoOf(g).Amount("LargeCalibreAmmo") > 0 ? 10.0 : 20.0, w.CargoOf(g).Items.Sum(x => (double)x.Amount)));
        Assert.DoesNotContain("brak miejsca", d.Panel);
        var box = Box(w, d);
        Assert.All(Shells, k => Assert.Equal(20.0, box.Amount(k)));
        Assert.All(Parts, p => Assert.Equal(double.Parse(p.Split('=')[1]), box.Amount(p.Split('=')[0])));
        Assert.Contains("czesci 1520/1520", d.Panel);
        // Shot away and used up: filled again.
        w.CargoOf(d.Gatlings[1]).Items.Clear(); w.CargoOf(d.Gatlings[1]).Add("AmmoMagazine", "NATO_25x184mm", 5); box.Items.RemoveAll(i => i.Type.SubtypeId == "SteelPlate"); box.Add("Component", "SteelPlate", 350); w.Sec(30);
        Assert.Equal(20.0, w.CargoOf(d.Gatlings[1]).Amount("NATO_25x184mm")); Assert.Equal(600.0, box.Amount("SteelPlate"));
    }

    [Fact]
    public void Lines_of_the_player_count_and_nothing_is_written_twice()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w);
        d.Boxes[0].V["CustomName"] = "Skrzynia [Ammo]"; d.Boxes[0].V["CustomData"] = "Zapas SteelPlate=50\nZapas Thrust=0"; d.Gatlings[0].V["CustomData"] = "Zapas NATO_25x184mm=8";
        d.SitIn(b.Port); d.Boot(); w.Sec(120); d.Boot(); w.Sec(20);
        Assert.Equal(50.0, w.CargoOf(d.Boxes[0]).Amount("SteelPlate")); Assert.Equal(0.0, w.CargoOf(d.Boxes[0]).Amount("Thrust")); Assert.Equal(8.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm"));
        Assert.Single(d.Boxes[0].Get<string>("CustomData").Split('\n'), l => l.StartsWith("Zapas SteelPlate"));
        Assert.Single(d.Boxes[0].Get<string>("CustomData").Split('\n'), l => l.StartsWith("Zapas Motor"));
    }

    [Fact]
    public void Parts_only_from_containers_of_the_owner()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); b.Store.V["OwnerId"] = 777L; d.SitIn(b.Port); d.Boot(); w.Sec(120);
        Assert.Equal(0.0, Box(w, d).Amount("SteelPlate")); Assert.Equal(20.0, Box(w, d).Amount("LargeCalibreAmmo"));
        Assert.Contains("czesci 0/1520 brak dostawy", d.Panel);
    }

    [Fact]
    public void A_full_gun_does_not_hold_up_the_others()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); w.CargoOf(d.Gatlings[0]).Room = 7; d.SitIn(b.Port); d.Boot(); w.Sec(120);
        Assert.Equal(7.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm")); Assert.Equal(600.0, Box(w, d).Amount("SteelPlate"));
    }
}
