using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Rel = VRage.Game.MyRelationsBetweenPlayerAndBlock;

public class Tests1
{
    const string Two = "GPS:A:20000:30000:0:#FF75C9F1:\nGPS:B:-10000:30000:5000:\nOkolica=0";

    static Scout Docked(string data = Two) { var s = new Scout(); s.Data(data); s.SitIn(); s.Boot(); s.Sec(12); return s; }
    static Scout Out(string data = Two)
    {
        var s = Docked(data); s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol" && s.F<bool>("_far") && s.ToBase > 6000, 400), s.Panel);
        s.Count0();
        return s;
    }

    [Fact]
    public void The_constructor_names_and_sets_the_blocks()
    {
        var s = new Scout().Boot();
        Assert.All(s.W.Blocks.Where(b => ReferenceEquals(b.V["CubeGrid"], s.W.Grid.O)), b => Assert.StartsWith("LSDS.", b.Get<string>("CustomName")));
        Assert.Equal("LSDS.Laser Up", s.Lasers[0].Get<string>("CustomName"));
        Assert.Equal("LSDS.Laser Down", s.Lasers[1].Get<string>("CustomName"));
        Assert.Equal(50f, s.Radio.Get<float>("Radius")); Assert.Equal(50f, s.Beacon.Get<float>("Radius"));
        Assert.Equal(FleeTrigger.Always, s.Def.Get<FleeTrigger>("FleeTrigger"));
        Assert.Equal(2500f, s.Def.Get<float>("FleeDistance"));
        Assert.Equal(MyGridTargetingRelationFiltering.Enemy, s.Search.Get<MyGridTargetingRelationFiltering>("TargetingLockOptions"));
        Assert.False(s.Move.Get<bool>("Enabled"));
        Assert.True(s.Eye.Get<bool>("EnableRaycast")); Assert.True(s.Ctc.Get<bool>("TargetNeutrals"));
        Assert.False(s.Turrets[0].Get<bool>("TargetNeutrals")); Assert.Equal(600f, s.Turrets[0].Get<float>("Range"));
        Assert.Equal("Uran=5", s.Reactors[0].Get<string>("CustomData")); Assert.Equal("Amunicja=30", s.Box.Get<string>("CustomData"));
        Assert.Contains("Promien=100", s.Pb.Get<string>("CustomData"));
        Assert.DoesNotContain("recznie", s.F<string>("_aiBad"));
        s.Step(); Assert.DoesNotContain("Brak:", s.Panel);
    }

    [Fact]
    public void It_does_not_leave_the_port_without_the_command()
    {
        var s = Docked(); s.Sec(300);
        Assert.Equal("Docked", s.State);
        Assert.Contains("Baza=20000;0;0;", s.Pb.Get<string>("CustomData"));
        Assert.Contains(";20000,50,0", s.Pb.Get<string>("CustomData"));
        Assert.Equal(30, s.W.CargoOf(s.Box).Amount("MediumCalibreAmmo"));
    }

    [Fact]
    public void A_whole_patrol_and_the_next_one()
    {
        var s = Out();
        Assert.Equal(0, s.F<int>("_wp"));
        Assert.True(s.Until(() => s.F<int>("_wp") == 1, 600), s.Panel);
        Assert.True(Vector3D.Distance(s.W.Pos, new Vector3D(20000, 30000, 0)) < 400);
        Assert.True(s.Until(() => s.F<int>("_wp") == 0, 600), s.Panel);          // from the first again, until it is called
        Assert.True(Vector3D.Distance(s.W.Pos, new Vector3D(-10000, 30000, 5000)) < 400);
        Assert.Equal(50, s.MaxRadio);                          // silent all the way
        Assert.Contains("LASER: polaczony", s.Panel); Assert.DoesNotContain("Skrypt bazy", s.Panel);
        Assert.True(s.Linked > 0.97 * s.Flown, "link " + s.Linked + " of " + s.Flown + " s");
        s.Battery.V["CurrentStoredPower"] = 0.25f;
        Assert.True(s.Until(() => s.State == "Docked", 900), s.State + "\n" + s.Panel);
        s.Battery.V["CurrentStoredPower"] = 1f; s.Sec(20); Assert.Equal(MyLaserAntennaStatus.Idle, s.Lasers[0].Get<MyLaserAntennaStatus>("Status"));
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);      // by itself again
    }

    [Fact]
    public void Random_places_lie_within_the_radius_and_survive_a_restart()
    {
        var s = Out("Promien=50\nPunkty=4");
        var r = s.F<System.Collections.Generic.List<Vector3D>>("_route").ToList();
        Assert.Equal(4, r.Count);
        Assert.All(r, q => Assert.InRange(Vector3D.Distance(q, s.Centre), 15000, 50001));
        s.Prog.Save(); s.Boot(s.Storage);
        Assert.Equal("Patrol", s.State);
        var again = s.F<System.Collections.Generic.List<Vector3D>>("_route");
        Assert.Equal(4, again.Count); Assert.True(Vector3D.Distance(r[3], again[3]) < 2);
        s.Sec(30); Assert.Equal(50f, s.Radio.Get<float>("Radius")); Assert.True(s.Linked1);
        // A copy from the blueprint is another block: it stays.
        string other = s.Storage.Split('@')[0] + "@5"; s.Boot(other); Assert.Equal("Idle", s.State);
    }

    [Fact]
    public void Turned_over_it_has_its_link_back_within_seconds()
    {
        var s = Out();
        Assert.True(s.Linked1);
        s.W.W = MatrixD.CreateRotationZ(Math.PI) * s.W.W;      // as a hit or the AI block would leave it
        s.Count0(); s.Sec(20);
        Assert.True(s.Linked1); Assert.True(s.Linked > 12, s.Linked + " s");
    }

    [Fact]
    public void It_runs_from_an_enemy_and_tells_the_base()
    {
        var s = Out();
        Vector3D at = s.W.Pos + new Vector3D(0, -500, 0);
        s.Search.V["FoundEnemyId"] = 77L; s.Turrets[0].V["Sees"] = Scout.Ship(77, at, Rel.Enemies);
        s.Sec(3);
        Assert.Equal("Flee", s.State);
        Assert.True(s.Move.Get<bool>("Enabled")); Assert.True(s.Move.Get<bool>("On")); Assert.False(s.F<bool>("_self"));
        Assert.All(s.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
        var told = s.Kind("WROG"); Assert.NotEmpty(told); Assert.Contains("id=77;", Scout.Text(told[0])); Assert.Contains("nazwa=Zly", Scout.Text(told[0]));
        Assert.Contains(s.Kind("WIDZE"), m => Scout.Text(m).Contains("Zly"));
        Assert.Equal(50, s.MaxRadio);
        s.Search.V["FoundEnemyId"] = null; s.Turrets[0].V.Remove("Sees");
        Assert.True(s.Until(() => s.State == "Patrol", 60), s.Panel);
        Assert.False(s.Move.Get<bool>("Enabled")); Assert.False(s.Rc.Get<bool>("DampenersOverride"));
    }

    [Fact]
    public void Without_the_AI_blocks_the_script_runs_itself()
    {
        var s = Out(); s.AiWorks = false;
        Vector3D at = s.W.Pos + new Vector3D(0, 5000, 0);      // ahead
        s.Search.V["FoundEnemyId"] = 77L; s.Turrets[0].V["Sees"] = Scout.Ship(77, at, Rel.Enemies);
        s.Sec(60);
        Assert.True(s.F<bool>("_self")); Assert.False(s.Move.Get<bool>("Enabled"));
        Assert.True(s.W.Vel.Y < -50, "" + s.W.Vel);
    }

    [Fact]
    public void Only_the_AI_block_knows_of_the_enemy_the_base_gets_the_place_of_the_drone()
    {
        var s = Out(); s.Search.V["FoundEnemyId"] = 78L; s.Sec(3);
        Assert.Contains("wrog w poblizu drona", Scout.Text(s.Kind("WROG")[0]));
    }

    [Fact]
    public void Seen_without_a_link_it_is_told_later()
    {
        var s = Out(); s.Hidden = s.W.Time + 40; s.Sec(3);
        Assert.False(s.Linked1);
        s.Search.V["FoundEnemyId"] = 79L; s.Sec(3); s.Search.V["FoundEnemyId"] = null; s.Sec(10);
        Assert.Empty(s.Kind("WROG"));
        Assert.True(s.Until(() => s.Kind("WROG").Count > 0, 80)); Assert.Contains("wiek=", Scout.Text(s.Kind("WROG")[0]));
    }

    [Fact]
    public void Shot_at_by_nobody_it_sees_the_turrets_take_neutrals_for_a_while()
    {
        var s = Out();
        s.Hurt(s.Box); s.Sec(10); Assert.False(s.Turrets[0].Get<bool>("TargetNeutrals"));       // one blow: a crash
        s.Hurt(s.Box); s.Sec(2); Assert.True(s.Turrets[0].Get<bool>("TargetNeutrals")); Assert.True(s.Turrets[1].Get<bool>("TargetNeutrals"));
        Assert.Equal("Patrol", s.State);
        s.Sec(65); Assert.False(s.Turrets[0].Get<bool>("TargetNeutrals"));
    }

    [Fact]
    public void Shot_at_by_an_enemy_it_sees_neutrals_stay_out_of_it()
    {
        var s = Out(); s.Search.V["FoundEnemyId"] = 77L; s.Sec(2);
        for (int i = 0; i < 5; i++) { s.Hurt(s.Box); s.Sec(2); }
        Assert.False(s.Turrets[0].Get<bool>("TargetNeutrals"));
    }

    [Theory] [InlineData(0)] [InlineData(150)]
    public void It_flies_round_an_asteroid(double aside)
    {
        var s = Out();
        s.Stones.Add(new BoundingSphereD(new Vector3D(20000 + aside, 18000, 0), 300));
        Assert.True(s.Until(() => s.F<int>("_wp") == 1, 900), s.Panel);
        Assert.True(s.NearestStone > 20, s.NearestStone + " m");
    }

    [Theory] [InlineData(60)] [InlineData(25)]
    public void It_flies_through_a_field_of_small_asteroids(double r)
    {
        var s = Out("GPS:A:20000:30000:0:"); var rnd = new Random(5);
        for (int i = 0; i < 60; i++) s.Stones.Add(new BoundingSphereD(new Vector3D(20000 + rnd.Next(-9000, 9000), rnd.Next(10000, 27000), rnd.Next(-9000, 9000)), r));
        // And some exactly on the way it flies now.
        for (int i = 1; i < 4; i++) s.Stones.Add(new BoundingSphereD(s.W.Pos + Vector3D.Normalize(s.W.Vel) * 4000 * i, r));
        Assert.True(s.Until(() => s.F<int>("_leg") > 1, 900), s.Panel);
        Assert.True(s.NearestStone > 10, s.NearestStone + " m");
    }

    [Fact]
    public void The_nose_looks_where_it_flies()
    {
        var s = Out("GPS:A:20000:25000:0:\nOkolica=5"); int fast = 0, ahead = 0;
        Action look = () => { double v = s.W.Vel.Length(); if (v < 30) return; fast++; if (Vector3D.Dot(World.Matrix(s.Rc).Forward, s.W.Vel / v) > 0.94) ahead++; };
        for (int i = 0; i < 700 * 6; i++) { s.Step(); look(); }
        Assert.True(s.F<int>("_leg") > 2, s.Panel); Assert.True(fast > 2000, "" + fast);
        Assert.True(ahead > 0.93 * fast, ahead + " of " + fast);
        // Also while it brakes because the link is gone, and on the way home.
        fast = ahead = 0; s.Hidden = s.W.Time + 100;
        for (int i = 0; i < 120 * 6; i++) { s.Step(); look(); }
        s.Step("wroc"); for (int i = 0; i < 150 * 6; i++) { s.Step(); look(); }
        Assert.True(ahead > 0.9 * fast, ahead + " of " + fast);
    }

    [Theory] [InlineData("malo pradu")] [InlineData("malo uranu")] [InlineData("brak amunicji")] [InlineData("uszkodzony naped")]
    public void It_goes_home(string why)
    {
        var s = Out();
        if (why == "malo pradu") s.Battery.V["CurrentStoredPower"] = 0.2f;
        if (why == "malo uranu") foreach (var r in s.Reactors) s.W.CargoOf(r).Add("Ingot", "Uranium", -4.8);
        if (why == "brak amunicji") { foreach (var t in s.Turrets) s.W.CargoOf(t).Add(Scout.Ammo, -3); s.W.CargoOf(s.Box).Add(Scout.Ammo, -30); foreach (var b in s.Small) s.W.CargoOf(b).Add(Scout.Ammo, -20); }
        if (why == "uszkodzony naped") foreach (var t in s.Thrusters.Take(3)) t.V["IsFunctional"] = false;
        s.Sec(3); Assert.Equal("Home", s.State); Assert.Contains(why, s.Panel);
        Assert.True(s.Until(() => s.State == "Docked", 900), s.Panel);
    }

    [Fact]
    public void Without_a_laser_in_the_base_it_stays_and_says_why()
    {
        var s = Docked(); s.BaseLaserOn = false; s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);
        double most = 0; Assert.True(s.Until(() => { most = Math.Max(most, s.ToBase); return s.State == "Docked"; }, 900), s.Panel);
        Assert.InRange(most, 2500, 2800); Assert.True(s.ToBase < 200); s.Sec(5); Assert.Contains("nie bylo lacza", s.Panel);
    }

    [Fact]
    public void Lost_for_long_the_link_is_looked_for_nearer_to_the_base()
    {
        var s = Out(); s.Until(() => s.ToBase > 15000, 300);
        s.Hidden = s.W.Time + 180; double far = s.ToBase;
        // First on with the patrol, then a minute aside, then back.
        s.Sec(40); Assert.Contains("punkt 1/2", s.Panel); Assert.Contains("bez lacza, szukam za ", s.Panel); Assert.True(s.ToBase > far + 2500, s.ToBase - far + " m");
        far = s.ToBase; s.Sec(50); Assert.False(s.F<bool>("_toBase")); Assert.InRange(s.ToBase, far - 2000, far + 2000); Assert.Contains("lece w bok", s.Panel);
        Assert.True(s.Until(() => s.F<bool>("_toBase"), 25), s.Panel);
        Assert.True(s.Until(() => s.State == "Patrol" && !s.F<bool>("_toBase") && s.Linked1, 200), s.Panel);
        Assert.Equal(50, s.MaxRadio);
    }

    [Fact]
    public void Home_from_afar_without_any_link()
    {
        var s = Out(); s.Until(() => s.ToBase > 12000, 300); s.BaseLaserOn = false; s.Step("wroc");
        Assert.True(s.Until(() => s.State == "Docked", 900), s.State + "\n" + s.Panel);
        s.Sec(200); Assert.Equal("Docked", s.State);           // wroc ends the patrols
    }

    [Fact]
    public void The_player_takes_the_controls_and_gives_them_back()
    {
        var s = Out(); s.Rc.V["IsUnderControl"] = true; s.Rc.V["MoveIndicator"] = new Vector3(0, 0, -1); s.Sec(2);
        Assert.Equal("Idle", s.State); Assert.True(s.Rc.Get<bool>("DampenersOverride"));
        s.Rc.V["IsUnderControl"] = false; s.Sec(170); Assert.Equal("Idle", s.State);
        s.Sec(15); Assert.Equal("Patrol", s.State);
        s.Step("stop"); s.Sec(300); Assert.Equal("Idle", s.State);
        Assert.All(s.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
    }

    [Fact]
    public void Another_ship_has_the_base_it_tries_again_later()
    {
        var s = Docked(); s.Busy = true; s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);
        Assert.True(s.Until(() => s.State == "Docked", 900), s.Panel);
        s.Busy = false;
        Assert.True(s.Until(() => s.State == "Patrol" && s.F<bool>("_far"), 500), s.Panel);
    }

    [Fact]
    public void An_enemy_near_the_base_sends_it_into_the_port()
    {
        var s = Docked(); s.BaseLaserOn = false; s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);
        s.Search.V["FoundEnemyId"] = 77L;
        Assert.True(s.Until(() => s.State == "Docked", 200), s.Panel);
        s.Sec(100); Assert.Equal("Docked", s.State); Assert.Contains("wrog przy bazie", s.Panel);
    }

    [Fact]
    public void An_error_or_a_lost_gyro_leaves_no_thruster_on()
    {
        var s = Out(); foreach (var g in s.Gyros) g.V["IsFunctional"] = false;
        s.Sec(60); Assert.Equal("Stuck", s.State); Assert.True(s.W.Vel.Length() < 1); Assert.Contains("zabierz mnie", s.Panel);
        // Silent but for 3 s in every 30.
        int loud = 0, all = 90 * 6;
        for (int i = 0; i < all; i++) { s.Step(); float r = s.Beacon.Get<float>("Radius"); if (r == 50000) loud++; else Assert.Equal(50, r); }
        Assert.InRange(loud / 6.0, 7, 11); Assert.Contains("zabierz mnie", s.Beacon.Get<string>("HudText"));
        s.Gyros[0].V["IsFunctional"] = true; s.Sec(10); Assert.Equal("Home", s.State);
        Assert.Equal(50, s.Beacon.Get<float>("Radius")); Assert.Equal("", s.Beacon.Get<string>("HudText"));
    }

    [Fact]
    public void Round_one_place_it_patrols_until_it_is_called_back()
    {
        var s = Out("GPS:A:20000:20000:0:"); var at = new Vector3D(20000, 20000, 0);
        Assert.True(s.Until(() => s.F<int>("_leg") > 1, 600), s.Panel);
        s.Count0(); double most = 0, least = 1e9;
        for (int i = 0; i < 2400 * 6; i++) { s.Step(); double d = Vector3D.Distance(s.W.Pos, at); most = Math.Max(most, d); least = Math.Min(least, d); }
        Assert.Equal("Patrol", s.State); Assert.Contains("okolica punktu 1/1", s.Panel);
        Assert.True(s.F<int>("_lap") >= 2, "laps " + s.F<int>("_lap")); Assert.InRange(most, 14000, 16500); Assert.True(least < 7800, "" + least);
        Assert.True(s.Linked > 0.95 * s.Flown, s.Linked + " of " + s.Flown); Assert.Equal(50, s.MaxRadio);
        int leg = s.F<int>("_leg"), lap = s.F<int>("_lap");
        s.Prog.Save(); s.Boot(s.Storage); s.Sec(1);
        Assert.Equal("Patrol", s.State); Assert.Equal(leg, s.F<int>("_leg")); Assert.Equal(lap, s.F<int>("_lap"));
        s.Step("wroc"); Assert.True(s.Until(() => s.State == "Docked", 900), s.Panel);
        s.Sec(200); Assert.Equal("Docked", s.State);
    }

    [Fact]
    public void One_lap_at_each_of_two_places_then_again()
    {
        var s = Out("GPS:A:20000:12000:0:\nGPS:B:20000:12000:8000:\nOkolica=2");
        Assert.True(s.Until(() => s.F<int>("_wp") == 0 && s.F<int>("_leg") == 8, 900), s.Panel);
        Assert.True(s.Until(() => s.F<int>("_wp") == 1 && s.F<int>("_leg") == 8, 900), s.Panel);
        Assert.True(s.Until(() => s.F<int>("_wp") == 0 && s.F<int>("_leg") == 3, 900), s.Panel);
    }

    [Theory] [InlineData("Okolica=0")] [InlineData("Okolica=5")]
    public void Nowhere_to_go_it_stands(string area)
    {
        var s = Out("GPS:A:20000:12000:0:\n" + area);
        if (area == "Okolica=5") typeof(ScriptingClass.Program).GetMethod("Bar", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(s.Prog, new object[] { -2L, new Vector3D(20000, 12000, 0), 7000.0, 200.0, false });
        Assert.True(s.Until(() => s.Panel.Contains(area == "Okolica=0" ? "pilnuje" : "czekam"), 400), s.Panel);
        s.Sec(60); Assert.True(s.W.Vel.Length() < 1, "" + s.W.Vel);
        if (area == "Okolica=5") { s.Sec(200); Assert.Contains("punktu 1/1", s.Panel); }
    }

    [Theory] [InlineData(400)] [InlineData(1300)] [InlineData(2300)]
    public void Hidden_by_the_hull_it_waits_farther_away(double clear)
    {
        var s = Docked(); s.Shadow = a => s.ToBase - Scout.Radius < clear; s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);
        Assert.True(s.Until(() => s.F<bool>("_far"), 500), s.Panel); Assert.True(s.ToBase > clear); Assert.Equal("Patrol", s.State);
    }

    [Theory] [InlineData(1)] [InlineData(-1)]
    public void It_goes_to_the_side_of_the_base_where_her_antenna_sees(int side)
    {
        var s = Docked(); s.Shadow = a => Vector3D.Normalize(s.W.Pos - s.Centre).Y * side < 0.7; s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);
        Assert.True(s.Until(() => s.F<bool>("_far"), 400), s.Panel);
    }

    [Fact]
    public void Waiting_it_turns_an_antenna_straight_to_the_base()
    {
        // The hull of the drone hides all that is not well above the antenna.
        var s = Docked(); s.Shadow = a => Vector3D.Dot(World.Matrix(a).Up, Vector3D.Normalize(World.Matrix(s.BaseLaser).Translation - World.Matrix(a).Translation)) < 0.9;
        s.Step("patrol");
        Assert.True(s.Until(() => s.State == "Patrol", 200), s.Panel);
        Assert.True(s.Until(() => s.F<bool>("_far"), 120), s.Panel);
    }

    [Fact]
    public void Straight_away_from_the_base_the_laser_goes_over_the_own_hull()
    {
        // The antenna sees only what is 20 deg over its floor: blocks of the drone stand round it.
        var s = Out("GPS:A:20000:40000:0:");
        s.Shadow = a => Vector3D.Dot(World.Matrix(a).Up, Vector3D.Normalize(World.Matrix(s.BaseLaser).Translation - World.Matrix(a).Translation)) < 0.34;
        s.Sec(15); s.Count0();
        Assert.True(s.Until(() => s.F<int>("_leg") > 0, 600), s.Panel);
        Assert.True(s.Linked > 0.97 * s.Flown, s.Linked + " of " + s.Flown);
    }

    [Fact]
    public void A_short_break_and_the_patrol_goes_on()
    {
        var s = Out(); s.Hidden = s.W.Time + 30; s.Sec(28); Assert.Equal(50f, s.Radio.Get<float>("Radius")); Assert.DoesNotContain("lece w bok", s.Panel); Assert.True(s.W.Vel.Length() > 50);
        Assert.True(s.Until(() => s.Linked1 && s.Panel.Contains("punkt 1/2"), 32), s.Panel);
        Assert.False(s.F<bool>("_toBase")); s.Sec(20); Assert.True(s.W.Vel.Length() > 50);
    }

    [Fact]
    public void Near_the_base_without_the_laser_the_radio_is_on_again()
    {
        var s = Docked(); s.Step("patrol");
        Assert.True(s.Until(() => s.F<bool>("_far") && s.State == "Patrol" && s.ToBase > 1200, 300), s.Panel);
        Assert.Equal(50f, s.Radio.Get<float>("Radius"));
        s.Hidden = s.W.Time + 30; s.Sec(5); Assert.True(s.Radio.Get<float>("Radius") > s.ToBase);
        Assert.True(s.Until(() => s.Linked1, 60), s.Panel); s.Sec(5); Assert.Equal(50f, s.Radio.Get<float>("Radius"));
    }

    [Fact]
    public void A_new_script_knows_the_base_from_Custom_Data()
    {
        var s = new Scout(); s.Data("GPS:A:20000:20000:0:"); s.SitIn(); s.Boot(); s.Sec(3);
        Assert.Contains("Baza=", s.Pb.Get<string>("CustomData")); Assert.Contains(";20000,50,0", s.Pb.Get<string>("CustomData"));       // at once after docking
        s.Sec(10); s.Step("patrol"); Assert.True(s.Until(() => s.ToBase > 15000, 400), s.Panel);
        // Another version, its memory empty, out of reach of the radio and the laser.
        s.BaseLaserOn = false; s.Boot(""); s.Sec(2);
        Assert.True(s.F<bool>("_ballKnown")); Assert.Equal("Idle", s.State);
        s.Step("wroc"); Assert.True(s.Until(() => s.State == "Docked", 600), s.Panel);
    }

    [Fact]
    public void Targets_and_asteroids_are_kept_as_GPS_lines()
    {
        var s = Out("GPS:A:20000:40000:0:"); s.Rc.V["CustomData"] = "moja notatka\nGPS:Moj punkt:1:2:3:#FF75C9F1:";
        s.Stones.Add(new BoundingSphereD(s.W.Pos + Vector3D.Normalize(s.W.Vel) * 3000, 400));      // it flies a bow: wide enough to lie on it
        s.Turrets[0].V["Sees"] = Scout.Ship(123456, new Vector3D(20100, 7000, 50), Rel.Neutral, "Kupiec: z dluga nazwa");
        s.Turrets[1].V["Sees"] = Scout.Ship(8, new Vector3D(1, 2, 3), Rel.Friends, "Swoj");
        s.Sec(20); s.Turrets[0].V["Sees"] = Scout.Ship(77, new Vector3D(20000, 8000, -50), Rel.Enemies); s.Sec(5);
        s.Turrets[0].V["Sees"] = Scout.Ship(77, new Vector3D(20000, 8500, -50), Rel.Enemies); s.Search.V["FoundEnemyId"] = 99L; s.Sec(40);
        Func<string[]> log = () => s.Rc.Get<string>("CustomData").Split('\n');
        Assert.Equal("moja notatka", log()[0]); Assert.Equal("GPS:Moj punkt:1:2:3:#FF75C9F1:", log()[1]);
        string w = Assert.Single(log(), x => x.StartsWith("GPS:W 0077 Zly ")); Assert.Contains(":20000:8500:-50:#FFFF3030:", w);
        string n = Assert.Single(log(), x => x.StartsWith("GPS:N 3456 Kupiec")); Assert.Equal(7, n.Split(':').Length); Assert.True(n.Split(':')[1].Length <= 32, n);
        Assert.Single(log(), x => x.StartsWith("GPS:A 7000 asteroida ")); Assert.Single(log(), x => x.StartsWith("GPS:? 0099 kolo drona "));
        Assert.DoesNotContain(log(), x => x.Contains("Swoj"));
        // The route is not touched, and a new script goes on with the same list.
        Assert.Single(s.F<System.Collections.Generic.List<Vector3D>>("_route")); int lines = log().Length;
        s.Prog.Save(); s.Boot(s.Storage); s.Sec(20); Assert.Equal(lines, log().Length);
    }

    [Fact]
    public void Only_the_newest_hundred_are_kept()
    {
        var s = Out("GPS:A:20000:40000:0:"); s.Rc.V["CustomData"] = string.Join("\n", Enumerable.Range(1, 120).Select(i => "GPS:N " + i.ToString("0000") + " Stary 01.01 10.00:1:2:3:#FFFFFFFF:"));
        s.Turrets[0].V["Sees"] = Scout.Ship(5555, new Vector3D(1, 2, 3), Rel.Neutral, "Nowy"); s.Sec(8);
        var l = s.Rc.Get<string>("CustomData").Split('\n'); Assert.Equal(100, l.Length); Assert.StartsWith("GPS:N 5555 Nowy", l[99]); Assert.StartsWith("GPS:N 0022", l[0]);
    }

    [Fact]
    public void In_the_port_guns_containers_and_reactors_are_filled()
    {
        var s = new Scout(); s.SitIn();
        foreach (var t in s.Turrets) s.W.CargoOf(t).Add(Scout.Ammo, -3);
        foreach (var r in s.Reactors) s.W.CargoOf(r).Add("Ingot", "Uranium", -4);
        // Things of the player, in a small container and in the large one.
        s.W.CargoOf(s.Small[0]).Add("Component", "SteelPlate", 100); s.W.CargoOf(s.Box).Add("Ore", "Gold", 50); s.W.CargoOf(s.Box).Add(Scout.Ammo, 33);
        s.Boot(); s.Sec(25);
        Assert.Equal("Amunicja=pelno", s.Small[0].Get<string>("CustomData")); Assert.Equal("Amunicja=30", s.Box.Get<string>("CustomData"));
        Assert.All(s.Turrets, t => Assert.Equal(3, s.W.CargoOf(t).Amount("MediumCalibreAmmo")));
        Assert.Equal(17, s.W.CargoOf(s.Small[0]).Amount("MediumCalibreAmmo"));                 // what fits beside his plates
        Assert.Equal(20, s.W.CargoOf(s.Small[1]).Amount("MediumCalibreAmmo"));
        Assert.All(s.Reactors, r => Assert.Equal(5, s.W.CargoOf(r).Amount("Uranium"), 3));
        Assert.Equal(100, s.W.CargoOf(s.Small[0]).Amount("SteelPlate")); Assert.Equal(50, s.W.CargoOf(s.Box).Amount("Gold"));
        Assert.Equal(33, s.W.CargoOf(s.Box).Amount("MediumCalibreAmmo"));                       // more than it asks for: not taken out either
        Assert.DoesNotContain("brakuje", s.Panel); Assert.Equal(100 - 6 - 37, s.Stock.Amount("MediumCalibreAmmo"));
    }

    [Fact]
    public void A_number_in_a_container_goes_before_full_and_a_blocked_way_is_told()
    {
        var s = new Scout(); s.SitIn(); s.Small[0].V["CustomData"] = "Amunicja=0"; s.Small[1].V["CustomData"] = "Amunicja=7"; s.Boot(); s.Sec(25);
        Assert.Equal(0, s.W.CargoOf(s.Small[0]).Amount("MediumCalibreAmmo")); Assert.Equal(7, s.W.CargoOf(s.Small[1]).Amount("MediumCalibreAmmo"));
        s.Small[1].V["CustomData"] = "Amunicja=9"; s.Stock.Inv.F["CanTransferItemTo"] = a => false; s.Sec(15);
        Assert.Contains("Nie dochodzi z bazy: LSDS.", s.Panel); Assert.DoesNotContain("brakuje", s.Panel);
    }

    [Fact]
    public void The_sensor_keeps_it_off_an_asteroid_the_cameras_do_not_see()
    {
        var s = Out("GPS:A:20000:40000:0:"); foreach (var e in s.Eyes.Concat(new[] { s.Eye })) e.V["IsFunctional"] = false;
        s.W.Vel = Vector3D.Zero; Vector3D to = Vector3D.Normalize(new Vector3D(20000, 40000, 0) - s.W.Pos), at = s.W.Pos;
        s.Stones.Add(new BoundingSphereD(at + to * 245, 200));
        Assert.True(s.Until(() => Vector3D.Dot(s.W.Pos - at, to) > 600, 300), s.Panel);
        Assert.True(s.NearestStone > 10, s.NearestStone + " m");
        s.Sec(35); Assert.Contains("GPS:A 7000 asteroida ", s.Rc.Get<string>("CustomData")); Assert.True(s.W.Vel.Length() > 60, "" + s.W.Vel);
    }

    [Fact]
    public void A_link_that_stands_counts_also_when_the_script_of_the_base_is_silent()
    {
        var s = Out("GPS:A:20000:40000:0:"); s.Mute = true; double at = s.ToBase; s.Sec(100);
        Assert.True(s.Linked1); Assert.Equal("Patrol", s.State); Assert.False(s.F<bool>("_toBase")); Assert.True(s.ToBase > at + 5000, s.Panel);
        Assert.Contains("LASER: polaczony\nSkrypt bazy milczy od", s.Panel); Assert.Equal(50f, s.Radio.Get<float>("Radius"));
        // The antenna does not tell where it is aimed: the game still says that the base is within reach.
        foreach (var l in s.Lasers) { l.V["TargetCoords"] = new Vector3D(-50000, 0, 0); l.F["SetTargetCoords"] = x => { l.V["Goal"] = x[0]; return null; }; }
        s.Sec(20); Assert.Contains("LASER: polaczony", s.Panel); Assert.False(s.F<bool>("_toBase"));
        // Really broken it is broken.
        s.BaseLaserOn = false; s.Sec(3); Assert.Contains("LASER: rozlaczony", s.Panel); Assert.Contains("Up: ", s.Panel); Assert.True(s.Until(() => s.F<bool>("_toBase"), 120), s.Panel);
    }

    [Theory] [InlineData(0)] [InlineData(1)]
    public void The_link_is_found_again_from_beside_what_hides_it(int before)
    {
        var s = Out("GPS:A:20000:40000:0:"); s.Until(() => s.ToBase > 10000, 200);
        typeof(ScriptingClass.Program).GetField("_sideN", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(s.Prog, before);      // to the one side, to the other
        // A shadow 1 km wide behind a rock, on the line on which it flies.
        Vector3D line = Vector3D.Normalize(s.W.Pos - s.Centre);
        s.Shadow = a => { Vector3D r = s.W.Pos - s.Centre; return r.Length() > 10500 && Vector3D.Cross(r, line).Length() < 1000; };
        Assert.True(s.Until(() => !s.Linked1, 60)); double from = s.ToBase;
        Assert.True(s.Until(() => s.Linked1, 115), s.Panel); Assert.False(s.F<bool>("_toBase")); Assert.True(s.ToBase > from - 1500);
        s.Sec(20); Assert.Equal("Patrol", s.State); Assert.Contains("punkt 1/1", s.Panel);
    }

    [Fact]
    public void What_the_script_sees_of_the_link_is_logged()
    {
        var s = Out("GPS:A:20000:40000:0:"); var first = s.F<System.Collections.Generic.List<Sandbox.ModAPI.Ingame.IMyLaserAntenna>>("_llAnt")[0];
        first.CustomData = "moja notatka"; string route = s.F<string>("_routeText");
        Func<string[]> log = () => first.CustomData.Split('\n');
        s.Sec(45); Assert.Equal("moja notatka", log()[0]); Assert.Contains(log(), x => x.Contains(" km LACZE | ") && x.Contains("| gra tak | baza mowi |") && x.Contains("| radio 50 m |"));
        s.Mute = true; s.Sec(30); Assert.Contains(log(), x => x.Contains(" km LACZE | ") && x.Contains("| gra tak | baza milczy |"));
        s.BaseLaserOn = false; s.Sec(30); Assert.Contains(log(), x => x.Contains(" km BRAK | ") && x.Contains("| gra nie |"));
        first.CustomData = "moja notatka\n" + string.Join("\n", Enumerable.Range(1, 300).Select(i => "LL stara " + i)); s.Sec(45);
        Assert.Equal(200, log().Count(x => x.StartsWith("LL "))); Assert.Equal("moja notatka", log()[0]); Assert.Equal(route, s.F<string>("_routeText"));
    }

    [Theory] [InlineData("")] [InlineData("stop")]
    public void Flown_by_hand_the_cameras_go_on_looking(string word)
    {
        var s = Out("GPS:A:20000:40000:0:"); foreach (var o in s.Eyes.Concat(new[] { s.Eye })) o.V["RaycastDistanceLimit"] = 9000.0;
        if (word.Length > 0) s.Step(word);
        s.Rc.V["IsUnderControl"] = true; s.Rc.V["MoveIndicator"] = new Vector3(0, 0, -1); s.Sec(2); Assert.Equal("Idle", s.State);
        // 30 degrees aside of the nose, on every side, and one straight ahead; it does not fly there.
        Vector3D nose = World.Matrix(s.Eye).Forward, a = Vector3D.CalculatePerpendicularVector(nose), b = nose.Cross(a);
        s.Stones.Clear(); s.Stones.Add(new BoundingSphereD(s.W.Pos + nose * 3800, 300));
        for (int i = 0; i < 8; i++) s.Stones.Add(new BoundingSphereD(s.W.Pos + nose * 3200 + (a * Math.Cos(i * Math.PI / 4) + b * Math.Sin(i * Math.PI / 4)) * 1850, 450));
        s.W.Vel = Vector3D.Zero; s.Sec(60);
        for (int i = 0; i < 9; i++) Assert.Contains("GPS:A 700" + i + " asteroida ", s.Rc.Get<string>("CustomData")); Assert.Equal("Idle", s.State);
        Assert.All(s.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
        // Let go of, without a word from the player, it waits: no rays for the log after stop.
        s.Rc.V["IsUnderControl"] = false; s.Sec(5);
        if (word.Length > 0) { s.Rc.V["CustomData"] = ""; s.Sec(40); Assert.Equal("", s.Rc.Get<string>("CustomData")); }
    }

    [Fact]
    public void Flying_by_the_cameras_find_what_lies_aside()
    {
        var s = Out("GPS:A:20000:40000:0:"); s.Until(() => s.ToBase > 6000, 200);
        Vector3D way = Vector3D.Normalize(s.W.Vel), a = Vector3D.CalculatePerpendicularVector(way), b = way.Cross(a), at = s.W.Pos;
        s.Stones.Clear(); foreach (var d in new[] { a, -a, b, -b }) s.Stones.Add(new BoundingSphereD(at + way * 6000 + d * 2500, 900));
        s.Sec(60); string log = s.Rc.Get<string>("CustomData");
        // It flies a bow for its laser, so the nose turns away from one side.
        Assert.InRange(Enumerable.Range(0, 4).Count(i => log.Contains("GPS:A 700" + i + " ")), 3, 4);
        // They are not in the way: it goes on as fast as before.
        Assert.Equal("Patrol", s.State); Assert.True(Vector3D.Dot(s.W.Pos - at, way) > 4500); Assert.True(s.NearestStone > 500);
    }

    [Fact]
    public void A_planet_on_the_way_is_left_again()
    {
        var s = Out(); var c = new Vector3D(20000, 22000, 0);
        s.Rc.F["GetNaturalGravity"] = a => { var d = c - s.W.Pos; double l = d.Length(); return l < 8000 ? d / l * 1.5 * (8000 - l) / 4000 : Vector3D.Zero; };
        s.Rc.F["TryGetPlanetPosition"] = a => { a[0] = c; return true; };
        double near = 1e9;
        for (int i = 0; i < 900 * 6 && s.F<int>("_wp") == 0; i++) { s.W.Grav = s.Rc.O is IMyRemoteControl ? ((IMyRemoteControl)s.Rc.O).GetNaturalGravity() : Vector3D.Zero; s.Step(); near = Math.Min(near, Vector3D.Distance(s.W.Pos, c)); }
        Assert.Equal(1, s.F<int>("_wp")); Assert.True(near > 4000, near + " m");
    }
}
