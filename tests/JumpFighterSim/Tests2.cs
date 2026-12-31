using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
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

    static readonly string[] Shells = { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm" };
    static readonly string[] Parts = { "SteelPlate=150", "Construction=120", "InteriorPlate=30", "MetalGrid=30", "LargeTube=12", "SmallTube=30", "Motor=12", "Computer=20", "Thrust=25" };
    // A gun of the simulator holds 1 m3: fewer magazines than its line says, and full is enough.
    static readonly Dictionary<string, double> Fits = new Dictionary<string, double> { { "LargeCalibreAmmo", 10 }, { "MediumCalibreAmmo", 33 }, { "NATO_25x184mm", 62 } };

    static Base Rich(World w)
    {
        var b = new Base(w, new Vector3D(1000, 0, 0));
        b.Stock.Add("Ingot", "Uranium", 1000); b.Stock.Add("Ore", "Ice", 100000);
        foreach (string k in Shells) b.Stock.Add("AmmoMagazine", k, 1000);
        foreach (string p in Parts) b.Stock.Add("Component", p.Split('=')[0], 9000);
        return b;
    }
    static List<P> Tagged(Drone d, string tag) { return d.Boxes.Where(x => Role(x, tag)).ToList(); }
    static bool Role(P x, string tag) { return (x.Get<string>("CustomData") ?? "").Split('\n').Contains(tag.Trim('[', ']') + "=1"); }
    static string Kind(World w, P gun) { return w.CargoOf(gun).Accepts[0].SubtypeId; }
    static IEnumerable<P> Guns(Drone d) { return d.Gatlings.Concat(d.BigGuns); }
    // The container that touches the gun, looked for another way than the script does.
    static P Below(Drone d, P gun)
    {
        Vector3I lo = gun.Get<Vector3I>("Min"), hi = gun.Get<Vector3I>("Max");
        return d.Boxes.Single(x => { var p = x.Get<Vector3I>("Position"); var c = Vector3I.Clamp(p, lo, hi); return (p - c).RectangularLength() == 1; });
    }

    /// <summary>The volumes of the game with the inventory multiplier 10 of the server: every turret full.</summary>
    [Fact]
    public void Turrets_are_filled_up_with_the_volumes_of_the_server()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); b.Stock.Add("AmmoMagazine", "NATO_25x184mm", 2000);
        var m3 = new Dictionary<string, double> { { "NATO_25x184mm", 3.84 }, { "MediumCalibreAmmo", 1.8 }, { "LargeCalibreAmmo", 6 } };
        var full = new Dictionary<string, double> { { "NATO_25x184mm", 240 }, { "MediumCalibreAmmo", 60 }, { "LargeCalibreAmmo", 60 } };
        foreach (var g in Guns(d)) w.CargoOf(g).Inv.V["MaxVolume"] = (VRage.MyFixedPoint)m3[Kind(w, g)];
        d.SitIn(b.Port); d.Boot(); w.Sec(200);
        Assert.All(Guns(d), g => Assert.Equal(full[Kind(w, g)], w.CargoOf(g).Amount(Kind(w, g))));
        Assert.DoesNotContain("brak", d.Panel);
    }

    [Fact]
    public void Port_fills_guns_the_boxes_below_them_and_magazines_and_parts_apart()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(200);
        Assert.All(Guns(d), g => Assert.Equal(Fits[Kind(w, g)], w.CargoOf(g).Amount(Kind(w, g))));
        var below = Guns(d).Select(g => Below(d, g)).ToList();
        Assert.Equal(7, below.Distinct().Count()); Assert.Equal(7, Tagged(d, "[Dzialko]").Count);
        Assert.All(Guns(d), g => { var c = w.CargoOf(Below(d, g)); Assert.True(Role(Below(d, g), "[Dzialko]")); Assert.Equal(70.0, c.Amount(Kind(w, g))); Assert.Single(c.Items); });      // only what the gun takes
        Assert.Equal(2, Tagged(d, "[Ammo]").Count); Assert.Equal(3, Tagged(d, "[Czesci]").Count);
        Assert.All(Tagged(d, "[Ammo]"), x => { Assert.Equal(3, w.CargoOf(x).Items.Count); Assert.All(Shells, k => Assert.Equal(50.0, w.CargoOf(x).Amount(k))); });
        Assert.All(Tagged(d, "[Czesci]"), x => { Assert.Equal(9, w.CargoOf(x).Items.Count); Assert.All(Parts, p => Assert.Equal(double.Parse(p.Split('=')[1]), w.CargoOf(x).Amount(p.Split('=')[0]))); });
        Assert.All(d.Boxes, x => Assert.True(new[] { "[Dzialko]", "[Ammo]", "[Czesci]" }.Count(t => Role(x, t)) < 2));
        Assert.Contains("czesci 1287/1287", d.Panel); Assert.DoesNotContain("brak miejsca", d.Panel); Assert.DoesNotContain("brak dostawy", d.Panel);
        // Shot away and used up: filled again.
        var gun = d.Gatlings[1]; var box = w.CargoOf(Tagged(d, "[Czesci]")[0]);
        w.CargoOf(gun).Items.Clear(); w.CargoOf(gun).Add("AmmoMagazine", "NATO_25x184mm", 5); box.Items.RemoveAll(i => i.Type.SubtypeId == "SteelPlate"); box.Add("Component", "SteelPlate", 35); w.Sec(30);
        Assert.Equal(62.0, w.CargoOf(gun).Amount("NATO_25x184mm")); Assert.Equal(150.0, box.Amount("SteelPlate"));
        // Recompile and odswiez: the same containers.
        var names = d.Boxes.Select(d.Name).ToList(); d.Boot(); w.Sec(3); w.Tick("odswiez"); w.Sec(3); Assert.Equal(names, d.Boxes.Select(d.Name));
    }

    [Fact]
    public void The_version_before_is_taken_over()
    {
        var w = new World(); var d = new Drone(w); var old = d.Boxes[1];
        old.V["CustomName"] = "JFS.Small Cargo Container 2 [Ammo]"; old.V["CustomData"] = "moje\nZapas NATO_25x184mm=20\nZapas LargeCalibreAmmo=20\r\nZapas SteelPlate=600\nZapas Thrust=80";
        d.Gens[1].V["CustomData"] = "Uran=12\nZapas Wlasny=inne\nLod=500"; d.Boxes[3].V["CustomData"] = "Lod=7\nZapas Wlasny=1";      // not written by the script there
        d.Reactors[0].V["CustomData"] = "Uran=20"; d.Gens[0].V["CustomData"] = "Lod=500\nnotatka"; d.Gatlings[0].V["CustomData"] = "Zapas NATO_25x184mm=20";
        d.Boxes[2].V["CustomName"] = "X Ignore"; d.Boxes[2].V["CustomData"] = "Zapas SteelPlate=1";
        d.Boot(); w.Sec(3);
        Assert.Equal("Uran=12\nZapas Wlasny=inne\nLod kg=2500", d.Gens[1].Get<string>("CustomData")); Assert.StartsWith("Lod=7\nZapas Wlasny=1", d.Boxes[3].Get<string>("CustomData"));
        foreach (var b in d.All.Where(b => b != d.Boxes[2] && b != d.Gens[1] && b != d.Boxes[3] && b.V.ContainsKey("CustomData"))) Assert.DoesNotMatch(@"(?m)^(Uran|Lod|Zapas \w+)=", b.Get<string>("CustomData"));
        Assert.StartsWith("moje\nAmmo=1\nAmunicja ", old.Get<string>("CustomData")); Assert.Equal("JFS.Small Cargo Container 2", d.Name(old)); Assert.DoesNotContain("SteelPlate", old.Get<string>("CustomData")); 
        Assert.Equal("Uran kg=100", d.Reactors[0].Get<string>("CustomData")); Assert.Equal("notatka\nLod kg=2500", d.Gens[0].Get<string>("CustomData").Replace("\r", ""));
        Assert.Equal("Amunicja NATO_25x184mm=1000", d.Gatlings[0].Get<string>("CustomData"));
        Assert.Equal("Zapas SteelPlate=1", d.Boxes[2].Get<string>("CustomData")); Assert.Equal("JFS.X Ignore", d.Name(d.Boxes[2]));
        Assert.Equal(2, Tagged(d, "[Ammo]").Count);
    }

    /// <summary>The version that carried 110 t of parts wrote its amounts into the blocks: the new ones replace them once, later changes of the player stay.</summary>
    [Fact]
    public void New_amounts_replace_those_of_the_version_before_once()
    {
        var w = new World(); var d = new Drone(w); d.Pb.V["CustomData"] = "Baza=1;2;3;100"; var x = Below(d, d.Gatlings[0]); var p = d.Boxes.First(b => !Guns(d).Any(g => Below(d, g) == b));
        x.V["CustomName"] = "JFS.A [Dzialko]"; x.V["CustomData"] = "Amunicja NATO_25x184mm=50"; p.V["CustomName"] = "JFS.B [Czesci]"; p.V["CustomData"] = "Czesci SteelPlate=1000\nCzesci Thrust=140\nCzesci Wlasne=1";
        d.Boot(); w.Sec(3);
        Assert.Equal("Dzialko=1\nAmunicja NATO_25x184mm=70", x.Get<string>("CustomData")); Assert.StartsWith("Czesci Wlasne=1\nCzesci=1\nCzesci SteelPlate=150\n", p.Get<string>("CustomData")); Assert.DoesNotContain("=1000", p.Get<string>("CustomData"));
        Assert.Contains("Baza=1;2;3;100", d.Pb.Get<string>("CustomData")); Assert.Contains("Ilosci=4", d.Pb.Get<string>("CustomData"));
        x.V["CustomData"] = "Dzialko=1\nAmunicja NATO_25x184mm=50"; w.Tick("odswiez"); w.Sec(3); d.Boot(); w.Sec(3); Assert.Equal("Dzialko=1\nAmunicja NATO_25x184mm=50", x.Get<string>("CustomData"));
        Assert.Single(d.Pb.Get<string>("CustomData").Split('\n'), l => l.StartsWith("Ilosci="));
    }

    /// <summary>The amounts are read with spaces and any letter case, so the old lines go the same way; the line that counts the renewals too, or every odswiez would do it again.</summary>
    [Fact]
    public void Old_lines_go_however_they_are_written_and_only_those_of_the_block()
    {
        var w = new World(); var d = new Drone(w); d.Pb.V["CustomData"] = "Baza=1;2;3;100\n ilosci = 2"; var x = Below(d, d.Gatlings[0]); var p = d.Boxes.First(b => !Guns(d).Any(g => Below(d, g) == b));
        p.V["CustomName"] = "JFS.B [Czesci]"; p.V["CustomData"] = "czesci SteelPlate = 1000\r\nCzesci NATO_25x184mm=5\nAmunicja SteelPlate=6\nnotatka";
        string his = "Czesci SteelPlate=123\nZapas Thrust=4\nZapas LargeCalibreAmmo=12"; d.Gatlings[0].V["CustomData"] = his + "\nzapas NATO_25x184mm = 20";
        d.Boot(); w.Sec(3);
        Assert.StartsWith("Czesci NATO_25x184mm=5\nAmunicja SteelPlate=6\nnotatka\nCzesci=1\nCzesci SteelPlate=150\n", p.Get<string>("CustomData"));
        Assert.Equal(his + "\nAmunicja NATO_25x184mm=1000", d.Gatlings[0].Get<string>("CustomData"));
        Assert.Equal("Baza=1;2;3;100\nIlosci=4", d.Pb.Get<string>("CustomData"));
        x.V["CustomData"] = "Amunicja NATO_25x184mm=7"; w.Tick("odswiez"); w.Sec(3); Assert.Equal("Amunicja NATO_25x184mm=7\nDzialko=1", x.Get<string>("CustomData"));
    }

    /// <summary>An empty battery that is on gives nothing: the charged one that is off is switched on.</summary>
    [Fact]
    public void In_the_port_a_charged_battery_goes_before_an_empty_one_that_is_on()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        foreach (var x in d.Batteries) x.V["CurrentStoredPower"] = 0f;
        d.Batteries[1].V["CurrentStoredPower"] = 1.6f; d.SitIn(b.Port); d.Boot(); w.Sec(5);
        d.Batteries[1].V["Enabled"] = false; w.Sec(3);
        Assert.Equal(ChargeMode.Auto, d.Batteries[1].Get<ChargeMode>("ChargeMode")); Assert.True(d.Batteries[1].Get<bool>("Enabled"));
        Assert.Single(d.Batteries, x => x.Get<ChargeMode>("ChargeMode") == ChargeMode.Auto);
        // Another one that is on has power: the one he switched off stays off.
        d.Batteries[0].V["CurrentStoredPower"] = 1f; d.Batteries[1].V["Enabled"] = false; w.Sec(3);
        Assert.Equal(ChargeMode.Auto, d.Batteries[0].Get<ChargeMode>("ChargeMode")); Assert.False(d.Batteries[1].Get<bool>("Enabled"));
    }

    /// <summary>The battery remembered from before does not count at the arrival: the fullest of now.</summary>
    [Fact]
    public void At_the_arrival_the_fullest_battery_is_chosen_anew()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Batteries[0].V["CurrentStoredPower"] = 3f; for (int i = 1; i < d.Batteries.Count; i++) d.Batteries[i].V["CurrentStoredPower"] = 2f;
        d.SitIn(b.Port); d.Boot(); w.Sec(3); Assert.Equal(ChargeMode.Auto, d.Batteries[0].Get<ChargeMode>("ChargeMode"));
        World.Lock(d.Con, null); w.Sec(3); Assert.NotEqual("Docked", d.State);
        d.Batteries[0].V["CurrentStoredPower"] = 1.6f; for (int i = 1; i < d.Batteries.Count; i++) d.Batteries[i].V["CurrentStoredPower"] = 3f;
        World.Lock(d.Con, b.Port); w.Sec(3); Assert.Equal("Docked", d.State);
        Assert.Equal(ChargeMode.Recharge, d.Batteries[0].Get<ChargeMode>("ChargeMode")); Assert.Single(d.Batteries, x => x.Get<ChargeMode>("ChargeMode") == ChargeMode.Auto);
    }

    static MyDetectedEntityInfo Ship(long id, MyRelationsBetweenPlayerAndBlock who, Vector3D at, MyDetectedEntityType type = MyDetectedEntityType.LargeGrid)
    {
        return new MyDetectedEntityInfo(id, "Statek", type, at, MatrixD.Identity, Vector3.Zero, who, new BoundingBoxD(at - 5, at + 5), 0);
    }
    static string Picture(Drone d) { return string.Join("|", d.Lcd.Get<List<MySprite>>("Sprites").Select(s => s.Data)); }
    static int Dots(Drone d) { return d.Lcd.Get<List<MySprite>>("Sprites").Count(s => s.Data == "Circle"); }

    /// <summary>One ray along the nose finds whom no turret sees, a neutral too; then the scanner follows it. The turrets are not told.</summary>
    [Theory]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Neutral)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.NoOwnership)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Enemies)]
    public void Namierz_puts_the_ship_ahead_on_the_scanner(MyRelationsBetweenPlayerAndBlock who)
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(3);
        Vector3D nose = World.Matrix(d.Pit).Forward, at = d.F<Vector3D>("_p") + nose * 2500; int asked = 0, ahead = 0;
        foreach (var c in d.Cams)
        {
            var cam = c; c.V["AvailableScanRange"] = 9000.0; c.V["RaycastDistanceLimit"] = -1.0;
            c.F["Raycast"] = a => { if (a[0] is double) { asked++; if (Vector3D.Dot(World.Matrix(cam).Forward, nose) > 0.99 && (double)a[0] == 4000) ahead++; } return Ship(77, who, at); };
        }
        w.Sec(3); Assert.Equal(0, Dots(d));                                          // the cameras alone look for nobody
        w.Tick("namierz"); Assert.Equal(1, asked); Assert.Equal(1, ahead); Assert.Contains("2.5 km", d.F<string>("_msg").Replace(',', '.'));
        w.Sec(30); Assert.Equal(1, asked); Assert.Equal(1, Dots(d));                 // followed by rays at its place
        Assert.All(d.Gatlings, t => Assert.False(t.Get<bool>("TargetNeutrals")));
    }

    [Fact]
    public void Namierz_says_why_it_found_nobody()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(3); var hit = new MyDetectedEntityInfo();
        foreach (var c in d.Cams) { c.V["AvailableScanRange"] = 0.0; c.V["RaycastDistanceLimit"] = -1.0; c.F["Raycast"] = a => hit; }
        w.Tick("namierz"); Assert.Contains("niegotowa", d.F<string>("_msg"));
        foreach (var c in d.Cams) { c.V["AvailableScanRange"] = 9000.0; c.V["RaycastDistanceLimit"] = 1500.0; }
        w.Sec(1); w.Tick("namierz"); Assert.Equal("nic przed dziobem, zasieg 1500 m", d.F<string>("_msg"));
        hit = Ship(5, MyRelationsBetweenPlayerAndBlock.NoOwnership, d.F<Vector3D>("_p"), MyDetectedEntityType.Asteroid);
        w.Sec(1); w.Tick("namierz"); Assert.StartsWith("nic przed dziobem", d.F<string>("_msg"));
        hit = Ship(d.Pit.Get<IMyCubeGrid>("CubeGrid").EntityId, MyRelationsBetweenPlayerAndBlock.Owner, d.F<Vector3D>("_p"));
        w.Sec(1); w.Tick("namierz"); Assert.StartsWith("nic przed dziobem", d.F<string>("_msg")); Assert.Equal(0, Dots(d));
        foreach (var c in d.Cams) c.V["IsFunctional"] = false;
        w.Sec(1); w.Tick("namierz"); Assert.Contains("niegotowa", d.F<string>("_msg"));
    }

    static string BaseLine(Drone d) { return d.Pb.Get<string>("CustomData").Split('\n').Single(l => l.StartsWith("Baza=")); }

    /// <summary>In the port, without a word by radio: the place of this base, not of the one that stood there, and of her laser antennas. Compiled anew far away, out of reach of the
    /// radio, the laser finds her by that line, and dok flies there.</summary>
    [Fact]
    public void The_port_tells_where_the_base_and_her_laser_antennas_are()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); var r = new Radio(w, d, b) { Deaf = true };
        d.Pb.V["CustomData"] = "Baza=90000;0;0;100;1,2,3\nmoje"; d.Sit(); d.SitIn(b.Port); d.Boot(); w.Sec(8); Assert.Equal("Docked", d.State);
        var f = BaseLine(d).Substring(5).Split(';'); var mid = ((IMyCubeGrid)b.Grid.O).WorldVolume.Center;
        Assert.True(Vector3D.Distance(new Vector3D(double.Parse(f[0]), double.Parse(f[1]), double.Parse(f[2])), mid) < 2, BaseLine(d));
        Assert.Equal(4 + r.Ants.Count, f.Length); Assert.Contains("moje", d.Pb.Get<string>("CustomData"));
        foreach (var a in r.Ants) Assert.Contains(f.Skip(4), x => { var q = x.Split(',').Select(double.Parse).ToArray(); return Vector3D.Distance(new Vector3D(q[0], q[1], q[2]), World.Matrix(a).Translation) < 2; });
        string line = BaseLine(d);

        World.Lock(d.Con, null); w.Pos = new Vector3D(-8000, 500, 0); r.Deaf = false; d.Boot("");
        for (int i = 0; i < 60 && !r.Linked; i++) w.Sec(1);
        Assert.True(r.Linked, d.Panel); w.Sec(10); Assert.Contains("LASER: lacze", d.Panel);
        Assert.Equal(line, BaseLine(d));
    }

    static Vector3D[] Noted(Drone d) { return BaseLine(d).Substring(5).Split(';').Skip(4).Select(x => { var q = x.Split(',').Select(double.Parse).ToArray(); return new Vector3D(q[0], q[1], q[2]); }).ToArray(); }

    /// <summary>The port that answers all the time does not keep the script from reading the antennas; those with Ignore are not hers to link.</summary>
    [Fact]
    public void A_port_that_answers_has_its_antennas_noted_too()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); var r = new Radio(w, d, b) { Everywhere = true };
        for (int i = 0; i < 4; i++) w.Add<IMyLaserAntenna>("Antenna Ignore", "CubeGrid", b.Grid.O, "Position", new Vector3I(0, 0, 3 + i));
        d.Pb.V["CustomData"] = "Baza=1000;0;0;100;1,2,3"; d.Sit(); d.SitIn(b.Port); d.Boot();
        for (int i = 0; i < 10; i++) { b.Answer(d); w.Sec(1); } Assert.NotEqual(0, d.F<long>("_dpPort"));
        Assert.Equal(r.Ants.Count, Noted(d).Length); foreach (var a in r.Ants) Assert.Contains(Noted(d), x => Vector3D.Distance(x, World.Matrix(a).Translation) < 2);
    }

    [Fact]
    public void The_middle_of_a_base_that_has_moved_a_little_is_taken_from_her_hull()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); new Radio(w, d, b) { Deaf = true };
        var mid = ((IMyCubeGrid)b.Grid.O).WorldVolume.Center; d.Pb.V["CustomData"] = "Baza=" + (mid.X - 40) + ";0;0;100"; d.Sit(); d.SitIn(b.Port); d.Boot(); w.Sec(5);
        Assert.True(Math.Abs(double.Parse(BaseLine(d).Substring(5).Split(';')[0]) - mid.X) < 2, BaseLine(d));
    }

    /// <summary>Another base answers by radio: her place without the antennas of the old one, and with her own as soon as they are known.</summary>
    [Fact]
    public void Another_base_does_not_get_the_antennas_of_the_old_one()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Pb.V["CustomData"] = "Baza=15000;0;0;100;15001,2,3"; d.Sit(); d.Boot(); w.Sec(2); w.Tick("dok"); b.Answer(d); w.Sec(1.5);
        Assert.StartsWith("Baza=1000;0;0;", BaseLine(d)); Assert.Empty(Noted(d)); Assert.Empty(d.F<List<Vector3D>>("_llAt"));
        w.Tick("stop"); var r = new Radio(w, d, b) { Everywhere = true }; for (int i = 0; i < 45; i++) { b.Answer(d); w.Sec(1); }
        Assert.Equal(r.Ants.Count, Noted(d).Length);
    }

    static List<P> Free(Drone d) { return d.Boxes.Where(x => !new[] { "Dzialko", "Ammo", "Czesci" }.Any(t => Role(x, t))).ToList(); }

    /// <summary>The settings of a block stand in its Custom Data: Ignore, the roles of the containers, the connector and the panel. 0 = not this one.</summary>
    [Fact]
    public void Custom_Data_says_what_a_block_is()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.Boot(); w.Sec(2); var ammo = Tagged(d, "Ammo"); var free = Free(d);
        ammo[0].V["CustomData"] = "Ammo=0"; free[0].V["CustomData"] = " ammo = 1"; ammo[1].V["CustomData"] = "Ignore=1"; free[1].V["CustomData"] = "notatka\r\nignore\r\n"; d.Low.V["CustomData"] = "Dok=1"; d.Lcd.V["CustomData"] = "Skaner=0";
        foreach (var x in ammo.Concat(free.Take(2))) { Hold(w, x).Items.Clear(); Hold(w, x).Add("Component", "Superconductor", 9); }
        d.SitIn(b.Port); d.Boot(); w.Sec(200);
        Assert.Equal("Ignore=1", ammo[1].Get<string>("CustomData")); Assert.Equal("notatka\r\nignore\r\n", free[1].Get<string>("CustomData")); Assert.False(Role(ammo[0], "Ammo")); Assert.False(Role(ammo[0], "Czesci"));
        Assert.Equal(9.0, Hold(w, ammo[1]).Amount("Superconductor")); Assert.Equal(9.0, Hold(w, free[1]).Amount("Superconductor")); Assert.Equal(0.0, Hold(w, ammo[0]).Amount("Superconductor"));
        Assert.Equal(50.0, Hold(w, free[0]).Amount("LargeCalibreAmmo")); Assert.Equal("Skaner=0", d.Lcd.Get<string>("CustomData")); Assert.Same(d.Low.O, d.F<object>("_dock"));
        // Set while the ship stands in the port: at once.
        free[0].V["CustomData"] = "Ignore=1"; Hold(w, free[0]).Add("Component", "Superconductor", 5); w.Sec(60); Assert.Equal(5.0, Hold(w, free[0]).Amount("Superconductor"));
    }

    [Fact]
    public void Open_doors_are_closed_now_and_then_but_not_those_with_Ignore()
    {
        var w = new World(); var d = new Drone(w); var doors = d.All.Where(b => b.O is IMyDoor && d.Name(b).Contains("Door")).ToList(); Assert.Equal(2, doors.Count);
        doors[1].V["CustomData"] = "Ignore=1"; d.Boot(); w.Sec(2);
        for (int i = 0; i < 2; i++)
        {
            foreach (var x in doors) ((IMyDoor)x.O).OpenDoor();
            w.Sec(11); Assert.Equal(DoorStatus.Closed, ((IMyDoor)doors[0].O).Status); Assert.Equal(DoorStatus.Open, ((IMyDoor)doors[1].O).Status);
        }
        doors[0].F["IsSameConstructAs"] = a => false; ((IMyDoor)doors[0].O).OpenDoor(); w.Sec(11); Assert.Equal(DoorStatus.Open, ((IMyDoor)doors[0].O).Status);      // on a part that broke off
    }

    [Fact]
    public void The_box_of_a_lost_gun_keeps_its_ammunition()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); var box = Below(d, d.Gatlings[0]); d.SitIn(b.Port); d.Boot(); w.Sec(200); Assert.Equal(70.0, Hold(w, box).Amount("NATO_25x184mm"));
        w.Destroy(d.Gatlings[0]); Hold(w, box).Add("AmmoMagazine", "NATO_25x184mm", 20); w.Tick("odswiez"); w.Sec(120); Assert.Equal(70.0, Hold(w, box).Amount("NATO_25x184mm"));
    }

    [Fact]
    public void A_container_that_is_no_longer_of_the_base_takes_nothing()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(200); var open = Free(d)[0]; var box = Tagged(d, "Ammo")[0]; double had = b.Stock.Amount("LargeCalibreAmmo");
        b.Store.F["IsSameConstructAs"] = a => false; Hold(w, open).Add("Component", "Loot", 3); Hold(w, box).Items.Clear();
        w.Sec(60); Assert.Equal(3.0, Hold(w, open).Amount("Loot")); Assert.Equal(had, b.Stock.Amount("LargeCalibreAmmo"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Dok_0_is_not_the_connector_of_the_autopilot(bool both)
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.Con.V["CustomData"] = "Dok=0"; if (both) d.Low.V["CustomData"] = "Dok=0"; d.Boot(); w.Sec(3);
        if (both) Assert.Null(d.F<object>("_dock")); else Assert.Same(d.Low.O, d.F<object>("_dock"));
        w.Tick("dok"); w.Sec(3); d.SitIn(b.Port); w.Sec(5); Assert.Contains("W PORCIE", d.Panel);       // flown in by hand
        World.Lock(d.Con, null); w.Sec(5); Assert.DoesNotContain("W PORCIE", d.Panel);
    }

    [Fact]
    public void An_old_name_does_not_switch_on_what_Custom_Data_switches_off_and_notes_of_the_player_stay()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(1); var box = Free(d)[0]; d.Pb.V["CustomData"] = "";
        d.Lcd.V["CustomName"] = "JFS.LCD [Skaner]"; d.Lcd.V["CustomData"] = "Skaner=0"; box.V["CustomName"] = "JFS.Box [Ammo]"; box.V["CustomData"] = "Czesci SteelPlate\nAmmo=0"; d.Reactors[0].V["CustomData"] = "Uran\nUran=20";
        d.Boot(); w.Sec(2); Assert.Equal("Skaner=0", d.Lcd.Get<string>("CustomData")); Assert.Equal("JFS.LCD", d.Name(d.Lcd)); Assert.Equal("Czesci SteelPlate\nAmmo=0", box.Get<string>("CustomData")); Assert.Equal("JFS.Box", d.Name(box));
        Assert.Equal("Uran\nUran kg=100", d.Reactors[0].Get<string>("CustomData"));
    }

    /// <summary>Linked once, then silent for long: another base that answers by radio takes the aim of the laser too.</summary>
    [Fact]
    public void Antennas_of_a_base_long_silent_are_not_aimed_at_from_another_one()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.Sit(); d.Boot(); w.Sec(2); w.Tick("dok");
        d.Set("_llPeer", 77L); d.Set("_llGot", d.F<double>("_netT") - 60); var at = d.F<List<Vector3D>>("_llAt"); at.Clear(); at.Add(new Vector3D(15000, 0, 0));
        b.Answer(d); w.Sec(1.5); Assert.Single(at);
        d.Set("_llGot", d.F<double>("_netT") - 130); b.Answer(d); w.Sec(1.5); Assert.Empty(at);
    }

    /// <summary>A stack that no container of the base takes does not keep others of its kind, nor the containers behind it, aboard.</summary>
    [Fact]
    public void Loot_that_is_stuck_does_not_hold_up_the_rest()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(3); var free = Free(d); P first = free[0], last = free[free.Count - 1];
        Hold(w, first).Linked = false; for (int i = 0; i < 80; i++) Hold(w, first).Add("Component", "Loot" + i, 1); Hold(w, last).Add("Component", "Loot0", 3); Hold(w, last).Add("Component", "Inny", 4);
        w.Sec(400); Assert.Empty(Hold(w, last).Items); Assert.Equal(80, Hold(w, first).Items.Count); Assert.Contains("loot zostaje", d.Panel);
    }

    [Fact]
    public void A_container_of_the_base_with_Ignore_set_in_the_port_takes_nothing_more()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(200); var open = Free(d)[0];
        Hold(w, open).Add("Component", "Loot", 3); b.Store.V["CustomName"] = "Skarbiec Ignore"; w.Sec(60); Assert.Equal(3.0, Hold(w, open).Amount("Loot"));
    }

    static Cargo Hold(World w, P b) { return w.CargoOf(b); }

    /// <summary>In the port what was picked up goes to the containers of the base: all that no line asks for, and what is over the amount of a line. A container with Ignore keeps its own.</summary>
    [Fact]
    public void Loot_goes_to_the_base_and_the_store_of_the_ship_stays()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(3);
        P gun = Below(d, d.Gatlings[0]), part = Tagged(d, "[Czesci]")[0]; var free = Free(d); P open = free[0], mine = free[1];
        mine.V["CustomName"] = "Moje Ignore"; Hold(w, mine).Add("Component", "Superconductor", 7);
        Hold(w, open).Add("Component", "Superconductor", 40); Hold(w, open).Add("Ore", "Gold", 12.5); Hold(w, gun).Add("Component", "Reactor", 5); Hold(w, gun).Add("AmmoMagazine", "NATO_25x184mm", 100); Hold(w, part).Add("Component", "SteelPlate", 500);
        w.Sec(260);
        Assert.Empty(Hold(w, open).Items); Assert.Equal(70.0, Hold(w, gun).Amount("NATO_25x184mm")); Assert.Single(Hold(w, gun).Items); Assert.Equal(150.0, Hold(w, part).Amount("SteelPlate"));
        Assert.Equal(40.0, b.Stock.Amount("Superconductor")); Assert.Equal(12.5, b.Stock.Amount("Gold")); Assert.Equal(5.0, b.Stock.Amount("Reactor")); Assert.Equal(7.0, Hold(w, mine).Amount("Superconductor"));
        Assert.Contains("czesci 1287/1287", d.Panel); Assert.DoesNotContain("loot", d.Panel);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Loot_stays_when_the_base_is_an_allys_or_full_and_the_ship_is_filled_all_the_same(bool ally)
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); d.SitIn(b.Port); d.Boot(); w.Sec(3);
        if (ally) b.Store.V["OwnerId"] = 777L; else b.Stock.Room = 0;
        var open = Free(d)[0]; for (int i = 0; i < 6; i++) Hold(w, open).Add("Component", "Loot" + i, 3);
        w.Sec(200); Assert.Equal(6, Hold(w, open).Items.Count); Assert.Contains("loot zostaje", d.Panel);
        Assert.All(Tagged(d, "[Ammo]"), x => Assert.Equal(50.0, w.CargoOf(x).Amount("LargeCalibreAmmo")));
        if (!ally) { b.Stock.Room = 1e9; w.Sec(120); Assert.Empty(Hold(w, open).Items); Assert.DoesNotContain("loot", d.Panel); }
    }

    [Fact]
    public void Dok_without_a_word_from_the_base_flies_to_the_place_noted_in_the_port()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); var r = new Radio(w, d, b) { Deaf = true }; r.Jam();
        d.Pb.V["CustomData"] = "Baza=9000;9000;0;100"; d.Sit(); d.SitIn(b.Port); d.Boot(); w.Sec(8);
        World.Lock(d.Con, null); w.Pos = new Vector3D(-3000, 0, 0); d.Boot(""); w.Sec(2);
        w.Tick("dok"); Assert.Equal("Home", d.State); string way = ""; for (int i = 0; i < 24 && !d.Panel.Contains("czekam na sygnal"); i++) { w.Sec(10); way += (int)Vector3D.Distance(d.F<Vector3D>("_p"), b.Centre) + "/" + (int)w.Vel.Length() + " "; } Assert.True(d.Panel.Contains("czekam na sygnal"), way); w.Sec(20); Assert.Equal("Home", d.State);
        Assert.True(Vector3D.Distance(d.F<Vector3D>("_p"), b.Centre) < 500, d.F<Vector3D>("_p").ToString()); Assert.Contains("czekam na sygnal portu", d.Panel);
    }

    // The front cameras in the order of the script, each with range and a ray that answers what see says of its number.
    static List<P> Eyes(Drone d, Func<int, MyDetectedEntityInfo> see)
    {
        var l = d.Cams.Where(c => Vector3D.Dot(World.Matrix(c).Forward, World.Matrix(d.Pit).Forward) > 0.99).ToList();
        foreach (var c in d.Cams) { c.V["AvailableScanRange"] = 9000.0; c.V["RaycastDistanceLimit"] = -1.0; int n = l.IndexOf(c); c.F["Raycast"] = a => see(n); }
        return l;
    }

    /// <summary>The game says CanScan for a camera that is off, and its ray then finds nothing.</summary>
    [Theory]
    [InlineData("IsWorking")]
    [InlineData("EnableRaycast")]
    public void Namierz_asks_no_camera_that_is_off(string what)
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(3); var at = d.F<Vector3D>("_p") + World.Matrix(d.Pit).Forward * 2000; List<P> eyes = null;
        eyes = Eyes(d, n => n >= 0 && !eyes[n].Get<bool>(what) ? new MyDetectedEntityInfo() : Ship(77, MyRelationsBetweenPlayerAndBlock.Neutral, at));
        for (int i = 0; i < eyes.Count - 1; i++) eyes[i].V[what] = false;
        w.Tick("namierz"); Assert.StartsWith("neutralny", d.F<string>("_msg"));
    }

    /// <summary>One camera looks at the own hull: the next command asks another one.</summary>
    [Fact]
    public void Namierz_takes_another_camera_each_time()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(3); var asked = new List<int>();
        var eyes = Eyes(d, n => { asked.Add(n); return new MyDetectedEntityInfo(); });
        for (int i = 0; i < eyes.Count; i++) { w.Tick("namierz"); w.Sec(1); }
        Assert.Equal(eyes.Count, asked.Distinct().Count());
    }

    /// <summary>A contact that has become ours: the ray says nothing new of it, so the old place is no answer.</summary>
    [Fact]
    public void Namierz_does_not_answer_with_an_old_contact()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(3); var p = d.F<Vector3D>("_p"); var nose = World.Matrix(d.Pit).Forward;
        var e = Ship(77, MyRelationsBetweenPlayerAndBlock.Neutral, p + nose * 2500); Eyes(d, n => e);
        w.Tick("namierz"); Assert.StartsWith("neutralny", d.F<string>("_msg"));
        e = Ship(77, MyRelationsBetweenPlayerAndBlock.Owner, p + nose * 1500);
        w.Sec(1); w.Tick("namierz"); Assert.StartsWith("nic przed dziobem", d.F<string>("_msg"));
    }

    [Fact]
    public void In_the_port_the_cameras_follow_while_somebody_is_seated()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port); d.Sit(); d.Boot(); w.Sec(3); int rays = 0;
        var at = d.F<Vector3D>("_p") + World.Matrix(d.Pit).Forward * 2000; Eyes(d, n => { rays++; return Ship(77, MyRelationsBetweenPlayerAndBlock.Neutral, at); });
        w.Tick("namierz"); w.Sec(25); Assert.True(rays > 5); Assert.Equal(1, Dots(d));
        d.Sit(false); w.Sec(3); rays = 0; w.Sec(10); Assert.Equal(0, rays);
    }

    /// <summary>filtr: all, enemies, neutrals, all. Only the picture: the count of enemies and the alarm stay.</summary>
    [Fact]
    public void Filtr_chooses_whom_the_scanner_shows()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(3);
        var who = new[] { MyRelationsBetweenPlayerAndBlock.Enemies, MyRelationsBetweenPlayerAndBlock.Neutral, MyRelationsBetweenPlayerAndBlock.NoOwnership, MyRelationsBetweenPlayerAndBlock.Friends };
        for (int i = 0; i < 4; i++) { var e = Ship(90 + i, who[i], d.F<Vector3D>("_p") + new Vector3D(i == 0 ? 4000 : 500, 0, 300 * i)); d.Gatlings[i].V["HasTarget"] = true; d.Gatlings[i].F["GetTargetedEntity"] = a => e; }
        w.Sec(3); Assert.Equal(4, Dots(d)); Assert.Contains("5 km|Wrogow: 1", Picture(d));
        w.Tick("filtr"); w.Sec(1); Assert.Equal(1, Dots(d)); Assert.Contains("5 km, wrogowie|Wrogow: 1", Picture(d)); Assert.Equal("Skaner: wrogowie", d.F<string>("_msg"));
        w.Tick("filtr"); w.Sec(1); Assert.Equal(2, Dots(d)); Assert.Contains("neutralni|Wrogow: 1", Picture(d)); Assert.Contains("1 km", Picture(d)); Assert.Contains("Wrog: TAK", d.Panel);
        // One that is found by hand is shown.
        foreach (var c in d.Cams) { c.V["AvailableScanRange"] = 9000.0; c.V["RaycastDistanceLimit"] = -1.0; c.F["Raycast"] = a => Ship(90, who[0], d.F<Vector3D>("_p") + new Vector3D(4000, 0, 0)); }
        w.Tick("namierz"); w.Sec(1); Assert.Contains("5 km|Wrogow: 1", Picture(d)); Assert.Equal(4, Dots(d));
        w.Tick("filtr"); w.Tick("filtr"); w.Tick("filtr"); w.Sec(1); Assert.Equal(4, Dots(d));
    }

    [Fact]
    public void A_box_has_one_role_and_the_gun_above_it_goes_first()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); var x = Below(d, d.Gatlings[0]); var y = Below(d, d.Gatlings[1]);
        x.V["CustomName"] = "JFS.Skrzynia [Ammo] 5"; y.V["CustomName"] = "JFS.Druga [czesci]";
        d.SitIn(b.Port); d.Boot(); w.Sec(200);
        foreach (var k in new[] { x, y }) { Assert.Single(w.CargoOf(k).Items); Assert.Equal(70.0, w.CargoOf(k).Amount("NATO_25x184mm")); }
        Assert.Equal("JFS.Skrzynia 5", d.Name(x)); Assert.Equal("JFS.Druga", d.Name(y)); foreach (var k in new[] { x, y }) Assert.True(Role(k, "[Dzialko]") && !Role(k, "[Ammo]") && !Role(k, "[Czesci]"));
        Assert.Equal(2, Tagged(d, "[Ammo]").Count); Assert.Equal(3, Tagged(d, "[Czesci]").Count);
        // The gun is lost: its box does not become a store for something else.
        var ammo = Tagged(d, "[Ammo]"); w.Destroy(d.Gatlings[0]); foreach (var k in ammo) w.Destroy(k);
        w.Tick("odswiez"); w.Sec(3); Assert.True(Role(x, "[Dzialko]") && !Role(x, "[Ammo]"));
    }

    [Fact]
    public void Lines_and_tags_of_the_player_count_and_nothing_is_written_twice()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); var far = d.Boxes.Where(x => !Guns(d).Any(g => Below(d, g) == x)).Take(4).ToList();
        foreach (var x in far) x.V["CustomName"] = "Moja [czesci]";
        d.Pb.V["CustomData"] = "Ilosci=4";                                          // these lines are his, not of an older version
        far[0].V["CustomData"] = "Czesci SteelPlate=50\nCzesci Thrust=0"; d.Gatlings[0].V["CustomData"] = "Amunicja NATO_25x184mm=8";
        d.SitIn(b.Port); d.Boot(); w.Sec(200); d.Boot(); w.Sec(20);
        Assert.Equal(far.Count, Tagged(d, "[Czesci]").Count); Assert.All(far, x => Assert.True(Role(x, "[Czesci]")));                                        // four with the tag: no other one gets it
        Assert.All(far, x => Assert.Equal(120.0, w.CargoOf(x).Amount("Construction")));
        Assert.Equal(50.0, w.CargoOf(far[0]).Amount("SteelPlate")); Assert.Equal(0.0, w.CargoOf(far[0]).Amount("Thrust")); Assert.Equal(8.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm"));
        Assert.Single(far[0].Get<string>("CustomData").Split('\n'), l => l.StartsWith("Czesci SteelPlate"));
        Assert.Single(far[0].Get<string>("CustomData").Split('\n'), l => l.StartsWith("Czesci Motor"));
    }

    /// <summary>Without uranium the batteries are all the power there is. All on Recharge, the ship is dark the moment it leaves the port, and so is the script that would switch them back.</summary>
    [Fact]
    public void In_the_port_one_battery_always_gives_power()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        Func<P> auto = () => d.Batteries.Single(x => x.Get<ChargeMode>("ChargeMode") == ChargeMode.Auto);
        for (int i = 0; i < d.Batteries.Count; i++) d.Batteries[i].V["CurrentStoredPower"] = i == 2 ? 1.5f : 0.3f;
        d.SitIn(b.Port); d.Boot(); w.Sec(5); Assert.Same(d.Batteries[2], auto());        // the fullest
        d.Batteries[0].V["CurrentStoredPower"] = 2.9f; w.Sec(5); Assert.Same(d.Batteries[2], auto());      // no change for little
        d.Batteries[2].V["CurrentStoredPower"] = 1.4f; w.Sec(5); Assert.Same(d.Batteries[0], auto());      // the base draws it empty
        d.Batteries[0].V["IsFunctional"] = false; w.Sec(5); Assert.Equal(ChargeMode.Auto, d.Batteries[2].Get<ChargeMode>("ChargeMode"));
        d.Batteries[0].V["IsFunctional"] = true; w.Sec(3); Assert.Same(d.Batteries[0], auto());            // repaired, the fullest again: not two of them
        // Whatever a player switches in the terminal: one that is on gives power.
        auto().V["Enabled"] = false; w.Sec(3); Assert.True(auto().Get<bool>("Enabled"));
        auto().V["ChargeMode"] = ChargeMode.Recharge; w.Sec(3); Assert.True(auto().Get<bool>("Enabled"));
        foreach (var x in d.Batteries) x.V["Enabled"] = false; w.Sec(3); Assert.True(auto().Get<bool>("Enabled"));
        World.Lock(d.Con, null); w.Sec(3);
        Assert.All(d.Batteries, x => Assert.Equal(ChargeMode.Auto, x.Get<ChargeMode>("ChargeMode"))); Assert.All(d.IonThr, t => Assert.True(t.Get<bool>("Enabled")));
    }

    [Fact]
    public void Parts_only_from_containers_of_the_owner()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); b.Store.V["OwnerId"] = 777L; d.SitIn(b.Port); d.Boot(); w.Sec(120);
        Assert.All(Tagged(d, "[Czesci]"), x => Assert.Empty(w.CargoOf(x).Items)); Assert.All(Tagged(d, "[Ammo]"), x => Assert.Equal(50.0, w.CargoOf(x).Amount("LargeCalibreAmmo")));
        Assert.Contains("czesci 0/1287 brak dostawy", d.Panel);
    }

    [Fact]
    public void A_full_gun_does_not_hold_up_the_others()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); w.CargoOf(d.Gatlings[0]).Room = 7; d.SitIn(b.Port); d.Boot(); w.Sec(200);
        Assert.Equal(7.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm")); Assert.All(Tagged(d, "[Czesci]"), x => Assert.Equal(150.0, w.CargoOf(x).Amount("SteelPlate")));
    }

    [Fact]
    public void A_gun_without_a_conveyor_way_does_not_hold_up_the_others()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); w.CargoOf(d.Gatlings[0]).Linked = false; d.SitIn(b.Port); d.Boot(); w.Sec(200);
        Assert.Equal(5.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm"));
        Assert.All(d.Gatlings.Skip(1), g => Assert.Equal(62.0, w.CargoOf(g).Amount("NATO_25x184mm")));
        Assert.All(Tagged(d, "[Ammo]"), x => Assert.Equal(50.0, w.CargoOf(x).Amount("NATO_25x184mm")));
        Assert.Contains("brak dostawy", d.Panel); Assert.DoesNotContain("w bazie", d.Panel);
    }

    [Fact]
    public void A_gun_on_something_else_and_a_ship_with_few_boxes_do_not_throw()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w); var gone = Below(d, d.Gatlings[0]);
        foreach (var x in d.Boxes) if (x == gone || !Guns(d).Any(g => Below(d, g) == x)) w.Destroy(x);
        d.SitIn(b.Port); d.Boot(); w.Sec(120); w.Tick("odswiez"); w.Sec(5);
        Assert.Equal(6, Tagged(d, "[Dzialko]").Count(x => x != gone)); Assert.Empty(Tagged(d, "[Ammo]")); Assert.Equal(62.0, w.CargoOf(d.Gatlings[0]).Amount("NATO_25x184mm"));
    }
}
