using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>What the start sets: blocks, names, the flee of the Defensive block.</summary>
public class TestsSetup
{
    static Drone Booted(World w, Action<Drone> before = null) { var d = new Drone(w); if (before != null) before(d); d.Boot(); return d; }

    [Fact]
    public void Defensive_is_set_without_the_player()
    {
        var d = Booted(new World());
        Assert.Equal(FleeTrigger.Always, d.Def.Get<FleeTrigger>("FleeTrigger"));
        Assert.Equal(0L, d.DefSet["FleeMode"]);
        Assert.Equal(2500f, d.DefSet["FleeDistance"]);
        Assert.Equal(true, d.DefSet["EvasiveManeuvers"]);
        Assert.Equal(true, d.DefSet["ActivateBehavior"]);
        Assert.True(d.Def.Get<bool>("LockTarget"));
        Assert.Equal(MyGridTargetingRelationFiltering.Enemy, d.Search.Get<MyGridTargetingRelationFiltering>("TargetingLockOptions"));
        Assert.False(d.Runs);
        Assert.Equal("", d.F<string>("_aiBad"));
    }

    [Fact]
    public void A_missing_property_does_not_keep_the_others_from_being_set()
    {
        var w = new World();
        var d = Booted(w, x => x.DefSet.Remove("FleeMode"));
        Assert.Equal(2500f, d.DefSet["FleeDistance"]);
        Assert.Equal(FleeTrigger.Always, d.Def.Get<FleeTrigger>("FleeTrigger"));
        w.Sec(3);
        Assert.Contains("ustaw recznie ucieczke", d.Panel);
    }

    [Fact]
    public void Odswiez_repairs_what_somebody_changed()
    {
        var w = new World(); var d = Booted(w);
        d.DefSet["FleeMode"] = 1L; d.DefSet["FleeDistance"] = 10f; d.Def.V["FleeTrigger"] = FleeTrigger.Never;
        w.Tick("odswiez");
        Assert.Equal(0L, d.DefSet["FleeMode"]); Assert.Equal(2500f, d.DefSet["FleeDistance"]);
        Assert.Equal(FleeTrigger.Always, d.Def.Get<FleeTrigger>("FleeTrigger"));
    }

    [Fact]
    public void Blocks_get_names_by_side_and_keep_them()
    {
        var w = new World(); var d = Booted(w);
        Assert.Equal("JFS.PB", d.Name(d.Pb));
        Assert.Equal("JFS.Connector Back", d.Name(d.Con));
        Assert.Equal("JFS.Connector Down", d.Name(d.Low));
        Assert.Equal(8, d.IonThr.Count(t => d.Name(t).StartsWith("JFS.Thruster Ion Front ")));
        Assert.Equal(4, d.IonThr.Count(t => d.Name(t).StartsWith("JFS.Thruster Ion Back ")));
        Assert.Equal(5, d.H2Thr.Count(t => d.Name(t).StartsWith("JFS.Thruster H2 Front ")));
        Assert.Equal("Skaner=1", d.Lcd.Get<string>("CustomData")); Assert.All(d.All, b => Assert.DoesNotContain("[", d.Name(b)));
        Assert.Contains(d.BigGuns, g => d.Name(g).StartsWith("JFS.Artillery"));
        Assert.Equal(2, d.BigGuns.Count(g => d.Name(g).StartsWith("JFS.Assault")));
        var names = d.All.Where(b => b.O is IMyTerminalBlock).Select(d.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        w.Tick("odswiez"); d.Boot(d.Storage);
        Assert.Equal(names, d.All.Select(d.Name).ToList());
        w.Grid.V["CustomName"] = "Moj Skoczek 2"; w.Tick("odswiez");
        Assert.Equal("MS2.PB", d.Name(d.Pb)); Assert.Equal("MS2.Connector Back", d.Name(d.Con));
    }

    [Fact]
    public void Start_sets_the_other_blocks()
    {
        var d = Booted(new World());
        Assert.False(d.Beacon.Get<bool>("Enabled"));
        Assert.All(d.Gyros, g => Assert.Equal(1f, g.Get<float>("GyroPower")));
        Assert.All(d.Cams, c => Assert.True(c.Get<bool>("EnableRaycast")));
        Assert.All(d.Batteries, b => Assert.Equal(ChargeMode.Auto, b.Get<ChargeMode>("ChargeMode")));
        Assert.All(d.H2, t => Assert.False(t.Get<bool>("Stockpile")));
        Assert.All(d.IonThr.Concat(d.H2Thr), t => Assert.True(t.Get<bool>("Enabled")));
        Assert.True(d.Jump.Get<bool>("Recharge"));
        Assert.All(d.BigGuns, t => { Assert.Equal(1400f, t.Get<float>("Range")); Assert.True(t.Get<bool>("TargetLargeGrids")); Assert.False(t.Get<bool>("TargetNeutrals")); });
        Assert.All(d.Gatlings, t => { Assert.Equal(800f, t.Get<float>("Range")); Assert.True(t.Get<bool>("TargetMissiles")); });
        foreach (string s in new[] { "Left", "Right", "Top", "Bottom", "Front", "Back" }) Assert.InRange(d.Sensor.Get<float>(s + "Extend"), 1f, 50f);
        Assert.Contains("Uran kg=100", d.Reactors[0].Get<string>("CustomData"));
        Assert.Contains("Lod kg=2500", d.Gens[0].Get<string>("CustomData"));
        Assert.Contains(d.Boxes, b => b.Get<string>("CustomData").Contains("Amunicja LargeCalibreAmmo=50") && b.Get<string>("CustomData").Contains("Ammo=1"));
    }

    [Fact]
    public void No_block_searches_on_a_timer()
    {
        var w = new World(); var d = Booted(w);
        int n = w.Searches(); w.Sec(120);
        Assert.Equal(n, w.Searches());
        Assert.Equal("Idle", d.State);
    }
}

/// <summary>Nobody aboard: the Move block, and with it the flee.</summary>
public class TestsFlee
{
    static readonly MyRelationsBetweenPlayerAndBlock Me = MyRelationsBetweenPlayerAndBlock.Owner, Foe = MyRelationsBetweenPlayerAndBlock.Enemies;
    static Drone Ready(World w, bool seated = true) { var d = new Drone(w); d.Sit(seated); d.Boot(); w.Sec(3); return d; }

    [Fact]
    public void Runs_ten_seconds_after_the_pilot_left_and_stops_when_he_sits_down()
    {
        var w = new World(); var d = Ready(w);
        w.Sec(20); Assert.False(d.Runs);
        d.Enemy(5); w.Sec(5); Assert.False(d.Runs);
        d.Sit(false);
        w.Sec(8); Assert.False(d.Runs);
        w.Sec(4); Assert.True(d.Runs);
        Assert.Contains("UCIECZKA", d.Panel);
        d.Sit(); w.Tick();
        Assert.False(d.Runs); Assert.True(w.Dampeners); Assert.False(d.Move.Get<bool>("Enabled"));
    }

    [Fact]
    public void Somebody_walking_aboard_holds_it_but_not_in_the_cryo()
    {
        var w = new World(); var d = Ready(w, false);
        d.People(Me, World.Matrix(d.Pb).Translation);
        w.Sec(30); Assert.False(d.Runs);
        d.People(Me, World.Matrix(d.Cryos[0]).Translation);
        w.Sec(12); Assert.True(d.Runs);
        d.People(Me, World.Matrix(d.Pb).Translation); w.Sec(1.2);
        Assert.False(d.Runs);
        d.People(Foe, World.Matrix(d.Pb).Translation); w.Sec(12);
        Assert.True(d.Runs);
    }

    [Fact]
    public void No_sensor_no_flee_but_one_that_is_shot_off_does_not_stop_it()
    {
        var w = new World(); var d = Ready(w, false);
        d.Sensor.V["IsFunctional"] = false; w.Sec(30); Assert.False(d.Runs);
        Assert.Contains("brak dzialajacego sensora", d.Panel);
        d.Sensor.V["IsFunctional"] = true; d.Enemy(5); w.Sec(14); Assert.True(d.Runs);
        d.Sensor.V["IsFunctional"] = false; w.Sec(30); Assert.True(d.Runs);
    }

    [Fact]
    public void Held_or_switched_off_it_stays()
    {
        var w = new World(); var d = Ready(w, false);
        d.Gear.V["IsLocked"] = true; w.Sec(20); Assert.False(d.Runs);
        d.Gear.V["IsLocked"] = false; w.Sec(2); Assert.True(d.Runs);
        w.Tick("ucieczka"); Assert.False(d.Runs);
        d.Boot(d.Storage); w.Sec(20); Assert.False(d.Runs);       // remembered
        w.Tick("ucieczka"); w.Sec(1); Assert.True(d.Runs);
    }

    [Fact]
    public void Never_in_the_port()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port); d.Boot(); d.Enemy(5); w.Sec(40);
        Assert.Equal("Docked", d.State); Assert.False(d.Runs);
    }

    [Fact]
    public void A_seat_taken_on_a_flight_home_and_dok_switch_it_off()
    {
        var w = new World(); var d = new Drone(w);
        new Radio(w, d, new Base(w, new Vector3D(-3000, 0, 0)));
        d.Pb.V["CustomData"] = "Baza=-3000;0;0;100";
        d.Boot(); w.Sec(14); Assert.True(d.Runs);
        w.Tick("dok"); Assert.Equal("Home", d.State); Assert.False(d.Runs);
        w.Sec(30); Assert.False(d.Runs);
    }

    [Fact]
    public void An_error_leaves_nothing_running()
    {
        var w = new World(); var d = Ready(w, false); w.Sec(12); Assert.True(d.Runs);
        d.Batteries[0].F["get_CurrentStoredPower"] = a => { throw new InvalidOperationException("x"); };
        Assert.ThrowsAny<Exception>(() => w.Sec(3));
        Assert.False(d.Runs); Assert.True(w.Dampeners);
    }
}

/// <summary>The flight to the port.</summary>
public class TestsDock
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

    [Theory]
    [InlineData(-101.25, 0, 0, 600)]
    [InlineData(-3000, 800, 500, 0)]
    [InlineData(2500, -900, 0, 0)]
    public void Dok_ends_in_the_port(double x, double y, double z, double from)
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(x, y, z));
        w.Pos = new Vector3D(from, 0, 0);
        w.Tick("dok"); Assert.Equal("Home", d.State);
        double fast = 0, near = 1e9;
        r.Fly(600, () => { fast = Math.Max(fast, w.Vel.Length()); if (!d.Prog.TestAttached) near = Math.Min(near, Vector3D.Distance(w.Pos, r.B.Centre)); });
        Assert.True(d.State == "Docked", d.State + "\n" + d.Panel);
        Assert.True(fast < 110, "too fast: " + fast);
        // Somebody is seated: ready to fly. Nobody: off.
        Assert.All(d.IonThr.Concat(d.H2Thr), t => { Assert.True(t.Get<bool>("Enabled")); Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")); });
        Assert.All(d.Gyros, g => { Assert.True(g.Get<bool>("Enabled")); Assert.False(g.Get<bool>("GyroOverride")); });
        d.Sit(false); w.Sec(3); Assert.All(d.IonThr.Concat(d.H2Thr).Concat(d.Gyros), t => Assert.False(t.Get<bool>("Enabled")));
        w.Tick("odswiez"); w.Sec(3); Assert.All(d.IonThr.Concat(d.H2Thr).Concat(d.Gyros), t => Assert.False(t.Get<bool>("Enabled")));
        d.Sit(); w.Sec(3); Assert.All(d.IonThr.Concat(d.H2Thr).Concat(d.Gyros), t => Assert.True(t.Get<bool>("Enabled")));
        w.Tick("odswiez"); w.Sec(3); Assert.All(d.IonThr.Concat(d.H2Thr).Concat(d.Gyros), t => Assert.True(t.Get<bool>("Enabled")));
        Assert.Single(d.Batteries, b => b.Get<ChargeMode>("ChargeMode") == ChargeMode.Auto); Assert.Equal(d.Batteries.Count - 1, d.Batteries.Count(b => b.Get<ChargeMode>("ChargeMode") == ChargeMode.Recharge));
        Assert.All(d.H2, t => Assert.True(t.Get<bool>("Stockpile")));
        Assert.False(d.O2.Get<bool>("Stockpile"));
        // The pilot lets go: everything burns again in the next run.
        World.Lock(d.Con, null); w.Tick();
        Assert.Equal("Idle", d.State);
        Assert.All(d.IonThr.Concat(d.H2Thr), t => Assert.True(t.Get<bool>("Enabled")));
        Assert.All(d.H2, t => Assert.False(t.Get<bool>("Stockpile")));
        Assert.True(w.Dampeners);
    }

    [Fact]
    public void Stop_gives_the_controls_back_at_once()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(20); Assert.False(w.Dampeners); Assert.True(w.Vel.Length() > 5);
        w.Tick("stop");
        Assert.Equal("Idle", d.State); Assert.True(w.Dampeners);
        Assert.All(d.IonThr.Concat(d.H2Thr), t => { Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")); Assert.True(t.Get<bool>("Enabled")); });
        Assert.All(d.Gyros, g => Assert.False(g.Get<bool>("GyroOverride")));
    }

    [Fact]
    public void Stop_in_the_lane_too_and_dok_again_docks()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-101.25, 0, 0)); w.Pos = new Vector3D(400, 0, 0);
        w.Tick("dok");
        for (int i = 0; i < 300 && d.State != "Dock"; i++) r.Fly(1);
        Assert.Equal("Dock", d.State); r.Fly(3);
        w.Tick("stop"); Assert.Equal("Idle", d.State); Assert.True(w.Dampeners); Assert.True(d.Con.Get<bool>("Enabled"));
        r.Fly(5); w.Tick("dok"); r.Fly(400);
        Assert.Equal("Docked", d.State);
    }

    [Fact]
    public void Light_it_flies_on_ions_heavy_with_hydrogen()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(5);
        Assert.False(d.F<bool>("_boost"));
        Assert.All(d.H2Thr, t => Assert.False(t.Get<bool>("Enabled")));
        w = new World(); r = Near(w, out d, new Vector3D(-3000, 0, 0), x => { }); w.Mass = 4e6; w.Sec(2);
        w.Tick("dok"); r.Fly(5);
        Assert.True(d.F<bool>("_boost"));
        r.Fly(800); Assert.True(d.State == "Docked", d.Panel);
    }

    [Theory]
    [InlineData("far", "za daleko")]
    [InlineData("grav", "grawitacja")]
    [InlineData("gyro", "gyro zniszczone")]
    [InlineData("con", "connector uszkodzony")]
    [InlineData("unknown", "nie znam bazy")]
    public void Dok_refuses_with_a_reason(string what, string says)
    {
        var w = new World(); Drone d; Near(w, out d, new Vector3D(-3000, 0, 0), x => { if (what == "unknown") x.Pb.V["CustomData"] = ""; });
        if (what == "unknown") d.Set("_ballKnown", false);
        if (what == "unknown") d.Set("_dpHeardT", -1e9);
        if (what == "far") w.Pos = new Vector3D(40000, 0, 0);
        if (what == "grav") { w.Grav = new Vector3D(0, -9.81, 0); w.Hover = true; }
        if (what == "gyro") foreach (var g in d.Gyros) g.V["IsFunctional"] = false;
        if (what == "con") d.Con.V["IsFunctional"] = false;
        w.Sec(1.5); w.Tick("dok"); w.Sec(1.2);
        Assert.Equal("Idle", d.State); Assert.Contains(says, d.Panel); Assert.True(w.Dampeners);
    }

    [Fact]
    public void Broken_on_the_way_it_gives_the_controls_back()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(10);
        foreach (var g in d.Gyros) g.V["IsFunctional"] = false;
        r.Fly(5);
        Assert.Equal("Idle", d.State); Assert.True(w.Dampeners); Assert.Contains("przejmij stery", d.Panel);
    }

    [Fact]
    public void A_flight_goes_on_after_a_recompile()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(15); d.Boot(d.Storage);
        Assert.Equal("Home", d.State); r.Fly(400); Assert.Equal("Docked", d.State);
    }

    [Fact]
    public void A_port_that_never_locks_ends_with_the_pilot()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-101.25, 0, 0)); w.Pos = new Vector3D(300, 0, 0);
        w.Tick("dok");
        for (int i = 0; i < 12000 && d.State != "Idle"; i++) { if (i % 6 == 0) r.B.Answer(d); w.Tick(); }
        Assert.Equal("Idle", d.State); Assert.True(w.Dampeners); Assert.Contains("nie moge zadokowac", d.F<string>("_why"));
        Assert.True(Vector3D.Distance(w.Pos, r.B.Centre) > r.B.Radius);
        Assert.True(d.Con.Get<bool>("Enabled"));
    }

    [Fact]
    public void Docked_with_the_lower_connector_counts_and_then_the_rear_one_again()
    {
        var w = new World(); Drone d; var r = Near(w, out d, new Vector3D(-3000, 0, 0));
        World.Lock(d.Low, r.B.Port); w.Tick();
        Assert.Equal("Docked", d.State); Assert.Same(d.Low.O, d.F<object>("_con"));
        World.Lock(d.Low, null); w.Tick(); w.Tick();
        Assert.Equal("Idle", d.State); Assert.Same(d.Con.O, d.F<object>("_con"));
        w.Tick("dok"); r.Fly(400); Assert.Equal("Docked", d.State); Assert.Same(d.Con.O, d.F<object>("_con"));
    }

    [Fact]
    public void Small_craft_on_the_lower_connector_does_not_park_the_ship()
    {
        var w = new World(); var d = new Drone(w); d.Boot();
        var g = w.NewGrid("Maly", () => MatrixD.CreateTranslation(0, -30, 0));
        var c = w.Add<IMyShipConnector>("C", "CubeGrid", g.O, "Position", Vector3I.Zero);
        World.Lock(d.Low, c); w.Sec(20);
        Assert.Equal("Idle", d.State);
        Assert.All(d.IonThr, t => Assert.True(t.Get<bool>("Enabled")));
        Assert.False(d.Runs);       // but the ship does not run away with it
    }
}

/// <summary>Drones, radio, laser, repairs.</summary>
public class TestsCalls
{
    static readonly Vector3D Bad = new Vector3D(600, 50, 0);

    [Fact]
    public void Drones_are_called_to_an_enemy_every_five_seconds()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(5);
        Assert.Empty(d.SentOn("PaoloDrone.foe"));
        d.Target(Bad); w.Sec(21);
        var s = d.SentOn("PaoloDrone.foe");
        Assert.InRange(s.Count, 4, 5);
        var m = (MyTuple<Vector3D, double>)s[0].Data;
        Assert.True(Vector3D.Distance(m.Item1, Bad) < 1); Assert.Equal(0.0, m.Item2);
        Assert.Equal(0, s[0].To); Assert.Equal(TransmissionDistance.AntennaRelay, s[0].Distance);
        Assert.Equal(5000f, d.Antennas[0].Get<float>("Radius"));
        d.NoTarget(); int n = s.Count; w.Sec(60);
        Assert.InRange(d.SentOn("PaoloDrone.foe").Count, n, n + 1);
        Assert.Equal(3500f, d.Antennas[0].Get<float>("Radius"));
    }

    [Fact]
    public void Drony_calls_three_times_to_the_ship_itself()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(5); w.Pos = new Vector3D(70, 0, 0); w.Sec(1);
        w.Tick("drony"); w.Sec(40);
        var s = d.SentOn("PaoloDrone.foe"); Assert.Equal(3, s.Count);
        Assert.True(Vector3D.Distance(((MyTuple<Vector3D, double>)s[0].Data).Item1, w.Pos) < 5);
    }

    [Fact]
    public void What_only_the_defensive_block_sees_counts_as_an_enemy()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); d.Enemy(9); w.Sec(4);
        Assert.Contains("Wrog: TAK", d.Panel); Assert.NotEmpty(d.SentOn("PaoloDrone.foe"));
        Assert.Equal(Prog.TestMood(4), d.Lights[0].Get<Color>("Color"));
    }

    static Radio Linked(World w, out Drone d, Vector3D at)
    {
        d = new Drone(w); d.Sit(); d.Pb.V["CustomData"] = FormattableString.Invariant($"Baza={at.X};{at.Y};{at.Z};100");
        var r = new Radio(w, d, new Base(w, at)); r.Everywhere = true; d.Boot();
        for (int i = 0; i < 300 && !r.Linked; i++) w.Tick();
        Assert.True(r.Linked, d.Panel); r.Everywhere = false; w.Sec(8);
        return r;
    }

    [Fact]
    public void Laser_makes_the_radio_short_and_a_call_long_again()
    {
        var w = new World(); Drone d; var r = Linked(w, out d, new Vector3D(-3000, 0, 0));
        Assert.Equal(200f, d.Antennas[0].Get<float>("Radius"));
        w.Tick("laser"); w.Sec(3);
        Assert.False(r.Linked); Assert.Equal(3500f, d.Antennas[0].Get<float>("Radius"));
        w.Tick("laser"); r.Everywhere = true; w.Sec(40); Assert.True(r.Linked);
    }

    [Fact]
    public void Jumped_away_the_laser_is_released_and_back_it_links_again()
    {
        var w = new World(); Drone d; var r = Linked(w, out d, new Vector3D(-3000, 0, 0));
        w.Pos = new Vector3D(90000, 0, 0); w.Sec(4);
        Assert.False(r.Linked); int n = r.Shots.Count; w.Sec(60); Assert.Equal(n, r.Shots.Count);
        Assert.Equal(3500f, d.Antennas[0].Get<float>("Radius"));
        w.Pos = Vector3D.Zero; r.Everywhere = true; w.Sec(60); Assert.True(r.Linked, d.Panel);
    }

    [Fact]
    public void Docks_over_the_laser_and_releases_it_in_the_port()
    {
        var w = new World(); Drone d; var r = Linked(w, out d, new Vector3D(-3000, 0, 0));
        w.Tick("dok"); r.Fly(400);
        Assert.True(d.State == "Docked", d.Panel); w.Sec(5); Assert.False(r.Linked);
    }

    static void Hurt(World w, P b) { w.Slim(b).V["CurrentDamage"] = 500f; }

    [Fact]
    public void Welder_is_called_after_a_minute_of_calm()
    {
        var w = new World(); Drone d; var b = new Base(w, new Vector3D(0, 0, 1000));      // not beside the turret: the terminal of this simulator shows the base as if it was docked
        d = new Drone(w); d.Sit(); var r = new Radio(w, d, b); d.Boot(); w.Sec(65);
        Hurt(w, d.Gatlings[0]); d.Target(Bad); w.Sec(30);
        Assert.Empty(r.Said("NAPRAWA"));
        d.NoTarget(); w.Sec(50); Assert.Empty(r.Said("NAPRAWA"));
        w.Sec(50); Assert.True(r.Said("NAPRAWA").Count > 0, d.Panel);
    }

    [Fact]
    public void Welder_is_not_called_while_the_ship_flies()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); var r = new Radio(w, d, new Base(w, new Vector3D(-1000, 0, 0))); d.Boot();
        d.Pit.V["MoveIndicator"] = new Vector3(0, 0, -1); w.Sec(65); Hurt(w, d.Gatlings[0]); w.Sec(40);
        Assert.Empty(r.Said("NAPRAWA"));
    }
}

/// <summary>Gas, power, supplies, screens.</summary>
public class TestsHouse
{
    [Theory]
    [InlineData(1, 1, 500, false)]
    [InlineData(0.5, 1, 500, true)]
    [InlineData(1, 0.5, 500, true)]
    [InlineData(0.5, 0.5, 0, false)]
    public void Generators_run_for_gas_with_ice(double h2, double o2, double ice, bool on)
    {
        var w = new World(); var d = new Drone(w); d.Fill(h2, o2); if (ice > 0) w.CargoOf(d.Boxes[0]).Add("Ore", "Ice", ice);
        d.Boot(); w.Sec(3);
        Assert.All(d.Gens, g => Assert.Equal(on, g.Get<bool>("Enabled")));
    }

    [Fact]
    public void Engine_is_the_last_source()
    {
        var w = new World(); var d = new Drone(w); foreach (var r in d.Reactors) { r.V["IsWorking"] = false; r.V["CurrentOutput"] = 0f; }
        d.Charge(0.5); d.Boot(); w.Sec(3); Assert.False(d.Engine.Get<bool>("Enabled"));
        d.Charge(0.19); w.Sec(3); Assert.True(d.Engine.Get<bool>("Enabled"));
        d.Charge(0.35); w.Sec(3); Assert.True(d.Engine.Get<bool>("Enabled"));
        d.Charge(0.41); w.Sec(3); Assert.False(d.Engine.Get<bool>("Enabled"));
        foreach (var r in d.Reactors) { r.V["IsWorking"] = true; r.V["CurrentOutput"] = 2f; }
        d.Charge(0.15); w.Sec(3); Assert.False(d.Engine.Get<bool>("Enabled"));
    }

    [Fact]
    public void Port_gives_uranium_ice_and_ammunition()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        b.Stock.Add("Ingot", "Uranium", 1000); b.Stock.Add("Ore", "Ice", 100000);
        foreach (string k in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm" }) b.Stock.Add("AmmoMagazine", k, 1000);
        d.SitIn(b.Port); d.Boot(); w.Sec(240);
        Assert.All(d.Reactors, r => Assert.Equal(100.0, w.CargoOf(r).Amount("Uranium"), 1));
        Assert.All(d.Gens, g => Assert.True(w.CargoOf(g).Amount("Ice") >= 2499));
        Assert.All(d.Boxes.Where(x => (x.Get<string>("CustomData") ?? "").Contains("Ammo=1")), x => Assert.Equal(50.0, w.CargoOf(x).Amount("LargeCalibreAmmo"), 1));
    }

    [Fact]
    public void Screens_draw_only_with_a_pilot_and_the_scanner_shows_the_enemy()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(10);
        d.Sit(); w.Sec(5); d.Target(new Vector3D(500, 0, 0)); w.Sec(5);
        var disc = w.Screen(d.Pit, 0);
        for (int i = 0; i < 3; i++) Assert.NotEmpty(w.Screen(d.Pit, i).Get<List<MySprite>>("Sprites"));
        Assert.True(d.Lcd.Get<List<MySprite>>("Sprites").Count > 7);
        var text = string.Join("|", w.Screen(d.Pit, 1).Get<List<MySprite>>("Sprites").Select(s => s.Data));
        Assert.Contains("GOTOWY", text);
        Assert.Equal(0, w.Screen(d.Pit, 3).Count("DrawFrame"));
    }

    [Fact]
    public void A_ship_with_only_a_cockpit_does_not_throw()
    {
        var w = new World(); var d = new Drone(w);
        foreach (var b in d.All) if (b != d.Pb && b != d.Pit) w.Destroy(b);
        d.Boot(); d.Sit(); w.Sec(20);
        foreach (string c in new[] { "dok", "drony", "ucieczka", "laser", "skaner", "odswiez", "stop", "xyz" }) { w.Tick(c); w.Sec(2); }
        Assert.Contains("Brak:", d.Panel);
    }

    [Fact]
    public void Blocks_lost_one_after_another_do_not_throw()
    {
        var w = new World(); var d = new Drone(w); new Radio(w, d, new Base(w, new Vector3D(-1500, 0, 0))); d.Pb.V["CustomData"] = "Baza=-1500;0;0;100";
        d.Boot(); w.Tick("dok");
        foreach (var b in d.All) if (b != d.Pb) { w.Destroy(b); w.Sec(0.5); }
        w.Sec(5);
    }
}
