using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>The circle flown by the script, the port from memory, the scanner with its sources, and what the review of Codex found.</summary>
public class TestsBattle
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies, Nobody = MyRelationsBetweenPlayerAndBlock.NoOwnership;

    static MyDetectedEntityInfo Info(long id, Vector3D at, Vector3D vel, MyRelationsBetweenPlayerAndBlock who = Foe, Vector3D? hit = null)
    {
        return new MyDetectedEntityInfo(id, "x" + id, MyDetectedEntityType.LargeGrid, hit, MatrixD.Identity, (Vector3)vel, who, new BoundingBoxD(at - 15, at + 15), 1);
    }

    /// <summary>A ship of 30 m that flies straight on; the cameras hit it within 12 m of its middle, AI Flight looks at the point a shell has to go to.</summary>
    class Target
    {
        public Vector3D At, Vel; public bool Hidden;
        public Target(World w, Drone d, Vector3D at, Vector3D vel)
        {
            At = at; Vel = vel; d.Enemy(77); foreach (var g in d.Rails) Gun(w, d, g);
            w.Before = () => At += Vel * World.Dt;
            foreach (var c in d.Cams)
            {
                var cam = c;
                cam.F["Raycast"] = a =>
                {
                    Vector3D from = World.Matrix(cam).Translation, way = (Vector3D)a[0] - from, n = Vector3D.Normalize(way); double along = Vector3D.Dot(At - from, n);
                    return !Hidden && along > 0 && along < way.Length() + 12 && (from + n * along - At).Length() < 12 ? Info(500, At, Vel, Foe, At) : default(MyDetectedEntityInfo);
                };
            }
            d.Move.F["get_LookAtPosition"] = a => (Vector3D?)(At + (Vel - w.Vel) * (Vector3D.Distance(At, w.Pos) / 2000));
        }
    }

    /// <summary>Orders to fire of every railgun, and when its shot left.</summary>
    static readonly Dictionary<P, List<double>> Orders = new Dictionary<P, List<double>>();
    static void Gun(World w, Drone d, P g)
    {
        var o = Orders[g] = new List<double>(); g.F["ShootOnce"] = a => { o.Add(w.Time); return null; };
        d.Power(g, () => w.CargoOf(g).Items.Count > 0 && o.Count > 0 && w.Time > o[o.Count - 1] + 2 && w.Time < o[o.Count - 1] + 61 ? 200f : 0f);
    }
    static List<double> Shots(Drone d) { return d.Rails.SelectMany(g => Orders[g]).OrderBy(x => x).ToList(); }

    static void Circle(Vector3D vel, double least)
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(300, 100, -1900), vel);
        var shots = new List<KeyValuePair<double, P>>(); var miss = new List<double>(); var due = new List<KeyValuePair<double, P>>();
        foreach (var r in d.Rails) { var g = r; var tell = g.F["ShootOnce"]; g.F["ShootOnce"] = a => { tell(a); shots.Add(new KeyValuePair<double, P>(w.Time, g)); due.Add(new KeyValuePair<double, P>(w.Time + 2, g)); return null; }; }
        double slow = 1e9, near = 1e9, far = 0;
        d.Run(200, i =>
        {
            double R = Vector3D.Distance(w.Pos, t.At);
            if (w.Time > 90) { slow = Math.Min(slow, w.Vel.Length()); near = Math.Min(near, R); far = Math.Max(far, R); }
            foreach (var s in due.Where(x => w.Time >= x.Key - 1e-6).ToList())
            {
                due.Remove(s); var m = World.Matrix(s.Value); Vector3D v = m.Forward * 2000 + w.Vel - t.Vel, q = t.At - m.Translation; double k = Vector3D.Dot(q, v) / v.LengthSquared(); miss.Add((q - v * k).Length());
            }
        });
        string all = "slow " + slow + " near " + near + " far " + far + " shots " + string.Join(",", shots.Select(x => x.Key.ToString("0"))) + " miss " + string.Join(",", miss.Select(x => x.ToString("0.0")));
        Assert.True(d.F<bool>("_own"), all); Assert.False(d.Flies); Assert.True(d.Watches);
        Assert.True(slow > least && near > 1400 && far < 2000, all);
        Assert.True(shots.Count >= 5, all); for (int i = 1; i < shots.Count; i++) { Assert.True(shots[i].Key - shots[i - 1].Key >= 29.9, all); Assert.NotSame(shots[i].Value, shots[i - 1].Value); }
        Assert.True(miss.All(x => x < 15), all);
    }

    [Fact] public void Circle_round_one_that_stands() { Circle(Vector3D.Zero, 90); }
    [Fact] public void Circle_round_one_that_flies() { Circle(new Vector3D(30, 10, 20), 85); }

    [Fact]
    public void Out_of_sight_AI_Flight_takes_over_until_he_is_seen_again()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero); w.Sec(40); Assert.True(d.F<bool>("_own"));
        t.Hidden = true; w.Sec(7); Assert.False(d.F<bool>("_own")); Assert.True(d.Flies); Assert.True(w.Dampeners); Assert.All(d.Thrusters, x => Assert.Equal(0f, x.Get<float>("ThrustOverridePercentage"))); Assert.All(d.Gyros, x => Assert.False(x.Get<bool>("GyroOverride")));
        t.Hidden = false; w.Sec(40); Assert.True(d.F<bool>("_own"));
        d.Sit(); w.Tick("stop"); Assert.Equal("Idle", d.State); Assert.All(d.Thrusters, x => Assert.Equal(0f, x.Get<float>("ThrustOverridePercentage"))); Assert.True(w.Dampeners);
    }

    [Fact]
    public void It_fights_on_until_one_way_has_its_last_thruster()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Enemy(77); w.Sec(8); Assert.Equal("Fight", d.State);
        var left = d.Thrusters.Where(x => d.Name(x).Contains(" Left ")).ToList(); var front = d.Thrusters.Where(x => d.Name(x).Contains(" Front ")).ToList();
        w.Destroy(left[0]); w.Destroy(front[0]); w.Destroy(front[1]); w.Sec(4); Assert.Equal("Fight", d.State);
        w.Destroy(left[1]); w.Sec(3); Assert.Equal("Home", d.State); Assert.Contains("uszkodzony naped", d.Panel);
    }

    static Base Port(World w, out Drone d, bool antenna)
    {
        d = new Drone(w, antenna); var b = new Base(w, new Vector3D(1000, 0, 0)); b.Port.F["GetUserRelationToOwner"] = a => MyRelationsBetweenPlayerAndBlock.Owner; d.SitIn(b.Port); d.Boot(); w.Sec(3); return b;
    }

    [Fact]
    public void Without_a_radio_it_comes_home_by_the_line_in_Custom_Data()
    {
        var w = new World(); Drone d; var b = Port(w, out d, false); Assert.Contains("Dok=", d.Data(d.Pb)); Assert.Contains("Baza=", d.Data(d.Pb));
        // Let go by hand, far away, and nothing left in Storage.
        World.Lock(d.Con, null); b.Port.V["Near"] = null; b.Port.V["Locked"] = false; w.Pos = b.Face.Translation + new Vector3D(-900, 1500, 400); d.Boot(); w.Sec(2);
        bool free = false; int looks = 0;
        foreach (var c in d.Cams) c.F["Raycast"] = a => { Vector3D f = b.Face.Translation; if (Vector3D.Distance((Vector3D)a[0], f) > 5) return default(MyDetectedEntityInfo); looks++; return Info(900, f, Vector3D.Zero, MyRelationsBetweenPlayerAndBlock.Owner, free ? f : f + b.Face.Forward * 20); };
        w.Tick("wroc"); Action<int> magnet = i => d.Con.V["Near"] = Vector3D.Distance(d.Tip, b.Face.Translation) < 1 ? b.Port : null;
        d.Run(150, magnet); Assert.Equal("Home", d.State); Assert.True(looks > 0, d.Panel); Assert.Contains("port zajety", d.Panel);
        free = true; d.Run(150, magnet); Assert.Equal("Docked", d.State);
    }

    [Fact]
    public void The_port_is_on_the_scanner()
    {
        var w = new World(); Drone d; var b = Port(w, out d, true); World.Lock(d.Con, null); w.Pos += new Vector3D(500, 0, 0); d.Sit(); w.Sec(3);
        Assert.Contains(d.Lcd.Get<List<VRage.Game.GUI.TextPanel.MySprite>>("Sprites"), s => s.Data != null && s.Data.StartsWith("DOK "));
    }

    static void Tell(World w, Drone d, long from, string list)
    {
        w.Send(from, 0, "SWFNet", new VRage.MyTuple<long, long, string, string>(from, 0, "WIDZE", "lista=" + list + ";"));
    }
    static List<long> Ids(Drone d) { return ((System.Collections.IEnumerable)d.F<object>("_contacts")).Cast<object>().Select(c => (long)c.GetType().GetField("Id").GetValue(c)).ToList(); }

    [Fact]
    public void Ten_contacts_from_the_net_and_the_longest_silent_goes_first()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(2);
        for (int i = 1; i <= 10; i++) { Tell(w, d, 800, i + ",100,0,-" + i * 100 + ",0,0,0," + (int)(i == 1 ? Nobody : Foe) + "," + (int)MyDetectedEntityType.LargeGrid + ",s|"); w.Sec(1); }
        Assert.Equal(10, Ids(d).Count); w.Sec(120); Assert.Equal(10, Ids(d).Count);
        Tell(w, d, 800, "1,100,0,-100,0,0,0,0,3,s|"); w.Sec(1); Tell(w, d, 800, "11,100,0,-1100,0,0,0,4,3,s|"); w.Sec(1);
        var ids = Ids(d); Assert.Equal(10, ids.Count); Assert.Contains(1L, ids); Assert.Contains(11L, ids); Assert.DoesNotContain(2L, ids);
    }

    [Fact]
    public void It_tells_what_it_sees_but_not_what_it_heard()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(2); d.Gatlings[0].F["GetTargetedEntity"] = a => Info(600, new Vector3D(0, 0, -700), Vector3D.Zero, Nobody); Tell(w, d, 800, "42,1,2,3,0,0,0,4,3,s|"); w.Sec(5);
        Assert.Contains(600L, Ids(d)); Assert.Contains(42L, Ids(d));
        var told = d.SentOn("SWFNet").Select(s => ((VRage.MyTuple<long, long, string, string>)s.Data)).Where(m => m.Item3 == "WIDZE").Select(m => m.Item4).ToList();
        Assert.Contains(told, t => t.Contains("600,")); Assert.DoesNotContain(told, t => t.Contains("42,1,2,3"));
    }

    [Fact]
    public void A_ray_ahead_finds_a_neutral_ship()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); foreach (var c in d.Cams) c.F["Raycast"] = a => Info(321, new Vector3D(0, 0, -4000), Vector3D.Zero, Nobody); w.Sec(12); Assert.Contains(321L, Ids(d));
    }

    // ---- the review
    [Fact]
    public void Tanks_switched_off_do_not_count_and_are_switched_on_for_the_flight()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(2); foreach (var t in d.H2) t.V["Enabled"] = false; w.Sec(3); Assert.Contains("malo wodoru", d.Prog.TestNotReady());
        w.Tick("odswiez"); w.Sec(2); Assert.All(d.H2, t => Assert.True(t.Get<bool>("Enabled"))); Assert.Null(d.Prog.TestNotReady());
    }

    [Fact]
    public void Without_railguns_it_stays_home_and_their_line_still_counts()
    {
        var w = new World(); Drone d; var b = Port(w, out d, true); var box = d.Boxes.Single(x => d.Data(x).Contains("Ammo=1")); w.CargoOf(box).Add("AmmoMagazine", "LargeRailgunAmmo", 150);
        foreach (var r in d.Rails) w.Destroy(r); w.Tick("odswiez"); w.Sec(60); Assert.NotNull(d.Prog.TestNo()); Assert.Equal(150, w.CargoOf(box).Amount("LargeRailgunAmmo"));
        d.Enemy(77); w.Sec(25); Assert.Equal("Docked", d.State);
    }

    [Fact]
    public void Ignore_written_later_stops_the_taking_too()
    {
        var w = new World(); Drone d; var b = Port(w, out d, true); var r = d.Reactors[0]; r.V["CustomData"] = d.Data(r) + "\nIgnore=1"; w.Sec(15); b.Stock.Add("Ingot", "Uranium", 500); w.Sec(60);
        Assert.Equal(0, w.CargoOf(r).Amount("Uranium")); Assert.Equal(50, w.CargoOf(d.Reactors[1]).Amount("Uranium"), 2);
    }

    [Fact]
    public void Runs_left_out_make_an_answer_of_the_base_older()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.Boot(); w.Sec(3); b.Answer(d); w.Sec(2); double was = d.Prog.TestDockAge, t = w.Time;
        w.RuntimeOf(d.Pb).V["LastRunTimeMs"] = 30.0; w.Sec(10); Assert.Equal(w.Time - t, d.Prog.TestDockAge - was, 1);
    }

    // ---- the second review
    [Fact]
    public void No_shot_while_a_friend_is_in_between_and_back_to_AI_though_a_turret_sees_him()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(300, 100, -1900), Vector3D.Zero); w.Sec(15); Assert.NotEmpty(Shots(d));
        double since = w.Time; d.Gatlings[0].F["GetTargetedEntity"] = a => Info(500, t.At, t.Vel); d.Gatlings[0].V["HasTarget"] = true;
        foreach (var c in d.Cams) c.F["Raycast"] = a => Info(700, w.Pos + w.W.Forward * 400, Vector3D.Zero, MyRelationsBetweenPlayerAndBlock.Friends);
        w.Sec(6); Assert.False(d.F<bool>("_own")); Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled"))); w.Sec(60); Assert.DoesNotContain(Shots(d), x => x > since + 0.2);
        Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
    }

    [Theory]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Friends)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Owner)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Neutral)]
    public void No_shot_at_one_who_has_just_become_no_enemy(MyRelationsBetweenPlayerAndBlock who)
    {
        // The change comes in every one of the runs before the first shot would fall.
        var w0 = new World(); var d0 = new Drone(w0); d0.Boot(); new Target(w0, d0, new Vector3D(300, 100, -1900), Vector3D.Zero); w0.Sec(15); double shot = Shots(d0)[0];
        for (double at = shot - 0.3; at < shot + 0.01; at += World.Dt)
        {
            var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(300, 100, -1900), Vector3D.Zero); double when = at;
            foreach (var c in d.Cams) { var old = c.F["Raycast"]; c.F["Raycast"] = a => w.Time < when - 1e-6 ? old(a) : Info(500, t.At, t.Vel, who, t.At); }
            w.Sec(15); Assert.DoesNotContain(Shots(d), x => x >= when - 1e-6);
        }
    }

    [Fact]
    public void A_gun_that_fired_and_then_lost_its_power_keeps_the_gap()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero); bool dead = false; P hit = null;
        foreach (var g in d.Rails) { var gun = g; d.Power(g, () => gun != hit && Orders[gun].Count > 0 && w.Time > Orders[gun][0] + 2 && w.Time < Orders[gun][0] + 61 ? 200f : 0f); }
        d.Run(60, i => { var s = Shots(d); if (!dead && s.Count == 1 && w.Time > s[0] + 2.7) { dead = true; hit = d.Rails.Single(g => Orders[g].Count > 0); hit.V["IsWorking"] = false; } });
        var all = Shots(d); Assert.True(dead); Assert.Equal(2, all.Count); Assert.True(all[1] - all[0] >= 29.9, string.Join(",", all));
    }

    [Fact]
    public void A_new_enemy_has_his_own_time_before_AI_gets_the_railguns()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero) { Hidden = true }; w.Sec(32); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
        d.Enemy(null); w.Sec(8); Assert.Equal("Fight", d.State); Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled")));
        d.Enemy(78); w.Sec(10); Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled"))); w.Sec(15); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
    }

    [Fact]
    public void AI_Flight_gets_no_railgun_until_the_cameras_are_blind_for_long()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero) { Hidden = true }; d.Run(12); Assert.Equal("Fight", d.State); Assert.True(d.Flies);
        Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled"))); w.Sec(20); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
        t.Hidden = false; w.Sec(40); Assert.True(d.F<bool>("_own")); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
        t.Hidden = true; w.Sec(7); Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled")));
        w.Tick("wroc"); w.Sec(1); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));       // it charges on the way home
    }

    [Fact]
    public void An_empty_railgun_does_not_hold_up_the_loaded_one()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero); w.CargoOf(d.Rails[0]).Items.Clear(); w.Sec(25);
        Assert.NotEmpty(Orders[d.Rails[1]]); double first = Orders[d.Rails[1]][0]; Assert.True(Orders[d.Rails[0]].All(x => x > first)); w.Sec(70);
        Assert.Equal(2, Orders[d.Rails[1]].Count); Assert.True(Orders[d.Rails[1]][1] - first < 67, string.Join(",", Shots(d)));
    }

    [Fact]
    public void Recompile_does_not_mend_a_wreck()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(2); w.Destroy(d.Thrusters.First(x => d.Name(x).Contains(" Left "))); w.Destroy(d.Thrusters.First(x => d.Name(x).Contains(" Left ") && World.Working(x)));
        d.Boot(); w.Sec(3); Assert.NotNull(d.Prog.TestNotReady()); d.Enemy(77); w.Sec(10); Assert.NotEqual("Fight", d.State);
    }

    [Fact]
    public void Without_a_radio_the_leash_holds_at_a_base_that_stands()
    {
        var w = new World(); Drone d; var b = Port(w, out d, false); World.Lock(d.Con, null); b.Port.V["Near"] = null; w.Pos = b.Face.Translation + new Vector3D(0, 1000, 0); d.Boot(); w.Sec(1);
        d.Enemy(77); w.Sec(8); Assert.Equal("Fight", d.State); w.Pos += new Vector3D(0, 4000, 0); w.Sec(2); Assert.Equal("Home", d.State); Assert.Contains("za daleko", d.Panel);
    }

    [Fact]
    public void Ten_contacts_and_the_sender_in_one_message()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(2); string list = ""; for (int i = 1; i <= 11; i++) list += i + ",100,0,-" + i * 100 + ",0,0,0,4,3,s|";
        Tell(w, d, 800, list); w.Sec(1); var ids = Ids(d); Assert.Equal(10, ids.Count); Assert.Contains(11L, ids); Assert.DoesNotContain(1L, ids);
    }

    [Fact]
    public void One_queue_of_ten_for_all_without_timers_and_the_guess_of_AI_pushes_nobody_out()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(1); string list = ""; for (int i = 1; i <= 10; i++) list += i + ",9000,0," + i * 100 + ",0,0,0,3,3,s|";
        Tell(w, d, 800, list); w.Sec(1); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero) { Hidden = true }; w.Sec(10); var ids = Ids(d);
        Assert.Contains(-1L, ids); for (long i = 1; i <= 10; i++) Assert.Contains(i, ids);
        d.Gatlings[0].F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(99, "man", MyDetectedEntityType.CharacterHuman, null, MatrixD.Identity, Vector3.Zero, Foe, new BoundingBoxD(Vector3D.One * 300, Vector3D.One * 302), 1); w.Sec(2);
        d.Gatlings[0].F["GetTargetedEntity"] = a => default(MyDetectedEntityInfo); w.Sec(120); ids = Ids(d); Assert.Contains(99L, ids); Assert.DoesNotContain(1L, ids); Assert.Equal(10, ids.Count(x => x > 0));
    }

    [Fact]
    public void Another_ship_has_its_own_time_another_block_of_the_same_has_not()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero) { Hidden = true }; w.Sec(32); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
        d.Enemy(78); t.At += new Vector3D(40, 0, 0); w.Sec(3); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
        d.Enemy(79); t.At = w.Pos + w.W.Right * 1500; w.Sec(15); Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled"))); w.Sec(8); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
    }

    [Theory]
    [InlineData(3.0)]
    [InlineData(0.0)]
    public void Another_ship_after_a_gap_in_what_AI_tells(double gap)
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero) { Hidden = true }; w.Sec(32); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
        var look = d.Move.F["get_LookAtPosition"]; d.Move.F["get_LookAtPosition"] = a => (Vector3D?)null; w.Sec(gap); d.Enemy(78); t.At += new Vector3D(900, 0, 0); d.Move.F["get_LookAtPosition"] = look;
        w.Sec(15); Assert.All(d.Rails, g => Assert.False(g.Get<bool>("Enabled"))); w.Sec(8); Assert.All(d.Rails, g => Assert.True(g.Get<bool>("Enabled")));
    }

    [Fact]
    public void Another_ship_while_the_last_one_is_being_lost()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero); w.Sec(30); Assert.True(d.F<bool>("_own")); t.Hidden = true; w.Sec(3.5); d.Enemy(78); t.At += new Vector3D(900, 0, 0); double at = w.Time;
        while (!d.F<bool>("_free") && w.Time < 90) w.Tick(); Assert.InRange(w.Time - at, 20, 22);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_AI_Flight_it_takes_the_nearest_enemy_of_the_scanner_with_it_it_does_not(bool gone)
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1700), Vector3D.Zero); Vector3D real = t.At;
        d.Move.F["get_LookAtPosition"] = a => gone ? (Vector3D?)null : new Vector3D(0, 1500, 0);       // with it: somebody else, where no camera looks
        w.Sec(6); for (int i = 0; i < 10; i++) { Tell(w, d, 800, "500,0,0,-1700,0,0,0,4,3,s|"); w.Sec(1); }
        Assert.Equal(gone, d.F<bool>("_own"));
    }

    static double Tried(Drone d, long id) { foreach (object c in (System.Collections.IEnumerable)d.F<object>("_contacts")) if ((long)c.GetType().GetField("Id").GetValue(c) == id) return (double)c.GetType().GetField("TriedT").GetValue(c); return -1; }

    [Fact]
    public void A_hit_forgets_the_misses_before_it()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Enemy(77); bool seen = false; Vector3D? look = null; d.Move.F["get_LookAtPosition"] = a => look; w.Sec(6); Assert.Equal("Fight", d.State); var at = new Vector3D(0, 0, -1700);
        foreach (var c in d.Cams) { var cam = c; c.F["Raycast"] = a => { Vector3D from = World.Matrix(cam).Translation, way = (Vector3D)a[0] - from, n = Vector3D.Normalize(way); double along = Vector3D.Dot(at - from, n); return seen && way.Length() > along && (from + n * along - at).Length() < 3 ? Info(500, at, Vector3D.Zero, Foe, at) : default(MyDetectedEntityInfo); }; }
        Tell(w, d, 800, "500,0,0,-1700,0,0,0,4,3,s|"); for (int i = 0; i < 600 && Missed(d, 500) < 2; i++) w.Tick(); Assert.Equal(2, Missed(d, 500));
        look = at; seen = true; for (int i = 0; i < 1800 && !d.F<bool>("_own"); i++) w.Tick(); Assert.True(d.F<bool>("_own")); Assert.Equal(0, Missed(d, 500));
        look = null; seen = false; for (int i = 0; i < 600 && d.F<long>("_lockId") != 0; i++) w.Tick(); Assert.Equal(0L, d.F<long>("_lockId"));
        seen = true; w.Sec(5); Assert.Equal(500L, d.F<long>("_lockId")); Assert.True(d.F<bool>("_own"));
    }

    static int Missed(Drone d, long id) { foreach (object c in (System.Collections.IEnumerable)d.F<object>("_contacts")) if ((long)c.GetType().GetField("Id").GetValue(c) == id) return (int)c.GetType().GetField("Miss").GetValue(c); return -1; }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Every_contact_gets_a_ray_through_its_middle(int old)
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Enemy(77); d.Move.F["get_LookAtPosition"] = a => (Vector3D?)null; w.Sec(6); Assert.Equal("Fight", d.State); var at = new Vector3D(0, 0, -1700);
        foreach (var c in d.Cams) { var cam = c; c.F["Raycast"] = a => { Vector3D from = World.Matrix(cam).Translation, way = (Vector3D)a[0] - from, n = Vector3D.Normalize(way); double along = Vector3D.Dot(at - from, n); return way.Length() > along && (from + n * along - at).Length() < 3 ? Info(500, at, Vector3D.Zero, Foe, at) : default(MyDetectedEntityInfo); }; }
        string list = ""; for (int i = 1; i <= old; i++) list += 600 + i + "," + i * 100 + ",0,-800,0,0,0,4,3,s|"; Tell(w, d, 800, list + "500,0,0,-1700,0,0,0,4,3,s|");
        w.Sec(12); Assert.Equal(500L, d.F<long>("_lockId")); Assert.True(d.F<bool>("_own"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_AI_Flight_a_nearer_man_or_an_old_place_does_not_hold_it_up(bool man)
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1700), Vector3D.Zero); d.Move.F["get_LookAtPosition"] = a => (Vector3D?)null;
        if (man) d.Gatlings[0].F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(99, "man", MyDetectedEntityType.CharacterHuman, null, MatrixD.Identity, Vector3.Zero, Foe, new BoundingBoxD(new Vector3D(99, 0, -600), new Vector3D(101, 2, -598)), 1);
        t.Hidden = true; w.Sec(6); Assert.Equal("Fight", d.State); Tell(w, d, 800, (man ? "" : "600,100,0,-800,0,0,0,4,3,s|") + "500,0,0,-1700,0,0,0,4,3,s|"); w.Tick(); w.Tick(); var ids = Ids(d); Assert.Contains(500L, ids); Assert.Contains(man ? 99L : 600L, ids); Assert.False(d.F<bool>("_own"));
        if (!man) { for (int i = 0; i < 6 && Tried(d, 600) <= d.F<double>("_time"); i++) w.Tick(); Assert.True(Tried(d, 600) > d.F<double>("_time")); }
        t.Hidden = false; w.Sec(12); Assert.True(d.F<bool>("_own")); Assert.Equal(500L, d.F<long>("_lockId"));
    }

    [Fact]
    public void AI_gets_the_railguns_BlindSec_after_the_last_sight()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero); w.Sec(20); Assert.True(d.F<bool>("_own")); t.Hidden = true; w.Sec(1); double eye = d.F<double>("_eyeT");
        while (!d.F<bool>("_free") && w.Time < 90) w.Tick(); Assert.InRange(d.F<double>("_time") - eye, 20, 20.5);
    }

    [Fact]
    public void The_chosen_one_waits_its_turn_in_the_queue_too()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var t = new Target(w, d, new Vector3D(0, 0, -1800), Vector3D.Zero); w.Sec(20); Assert.True(d.F<bool>("_own")); t.Hidden = true; w.Sec(1); string list = "";
        for (int i = 1; i <= 10; i++) list += i + ",9000,0," + i * 100 + ",0,0,0,3,3,s|"; Tell(w, d, 800, list); w.Sec(1); var ids = Ids(d); for (long i = 1; i <= 10; i++) Assert.Contains(i, ids); Assert.DoesNotContain(500L, ids);
        t.Hidden = false; w.Sec(30); Assert.Contains(500L, Ids(d)); Assert.True(d.F<bool>("_own"));
    }

    static Base Silent(World w, out Drone d, Func<bool> barred)
    {
        var b = Port(w, out d, true); var me = d; World.Lock(d.Con, null); b.Port.V["Near"] = null; b.Port.V["Locked"] = false; w.Pos = b.Face.Translation + b.Face.Forward * 150; d.Boot(); w.Sec(1);
        foreach (var c in d.Cams) c.F["Raycast"] = a => { Vector3D f = b.Face.Translation; return Vector3D.Distance((Vector3D)a[0], f) > 5 ? default(MyDetectedEntityInfo) : Info(900, f, Vector3D.Zero, MyRelationsBetweenPlayerAndBlock.Owner, barred() ? f + b.Face.Forward * 20 : f); };
        w.Tick("wroc"); return b;
    }

    [Fact]
    public void After_an_answer_the_port_is_looked_at_anew()
    {
        var w = new World(); Drone d; bool barred = false; var b = Silent(w, out d, () => barred);
        for (int i = 0; i < 3000 && !d.F<bool>("_seen"); i++) w.Tick(); Assert.True(d.F<bool>("_seen")); Assert.Equal("Home", d.State);
        barred = true; d.Run(3, i => { if (i % 6 == 0) b.Answer(d, port: false); }); Assert.False(d.F<bool>("_seen"));
        w.Sec(90); Assert.Equal("Home", d.State); Assert.Contains("port zajety", d.Panel);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void The_base_is_heard_again_in_the_lane(bool consent, bool turned)
    {
        var w = new World(); Drone d; var b = Silent(w, out d, () => false);
        for (int i = 0; i < 4000 && d.State != "Dock"; i++) w.Tick(); Assert.Equal("Dock", d.State); w.Sec(8); Assert.Equal("Dock", d.State); bool back = false; double deep = Vector3D.Distance(d.Tip, b.Face.Translation), least = deep;
        d.Run(90, i =>
        {
            d.Con.V["Near"] = Vector3D.Distance(d.Tip, b.Face.Translation) < 1 ? b.Port : null; back |= d.F<bool>("_back");
            if (i % 6 == 0) { b.Answer(d, port: consent, turned: turned); if (turned && i >= 60) b.Mute = true; }
            least = Math.Min(least, Vector3D.Distance(d.Tip, b.Face.Translation));
        });
        if (turned) Assert.True(back); else if (consent) { Assert.False(back); Assert.Equal("Docked", d.State); } else { Assert.True(back); Assert.True(deep - least < 12, deep + " " + least); Assert.Equal("Home", d.State); }
    }

    [Fact]
    public void A_base_that_answers_again_stops_the_docking_from_memory()
    {
        var w = new World(); Drone d; var b = Port(w, out d, true); World.Lock(d.Con, null); b.Port.V["Near"] = null; b.Port.V["Locked"] = false; w.Pos = b.Face.Translation + b.Face.Forward * 150; d.Boot(); w.Sec(1);
        w.Tick("wroc"); w.Sec(36); Assert.True(d.F<double>("_silT") > 30, d.Panel); d.Run(20, i => { if (i % 6 == 0) b.Answer(d, port: false); });
        Assert.Equal(0.0, d.F<double>("_silT")); Assert.Equal("Home", d.State); Assert.Contains("czekam na wolny port", d.Panel);
    }
}
