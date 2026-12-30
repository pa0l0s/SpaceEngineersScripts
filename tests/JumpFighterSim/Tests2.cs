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
}
