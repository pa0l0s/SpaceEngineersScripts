using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>The scanner remembers the last 10 grids from every source, and shows the port that stands in Custom Data.</summary>
public class TestsQueue
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies, Neutral = MyRelationsBetweenPlayerAndBlock.Neutral;

    static World Start(out Drone d, string data = "")
    {
        var w = new World(); d = new Drone(w, "blocks5.txt"); d.Pb.V["CustomData"] = data; d.Sit(); d.Boot(); w.Sec(2);
        return w;
    }
    static void Heard(World w, long from, string list) { w.Send(from, 0, "SWFNet", new MyTuple<long, long, string, string>(from, 0, "WIDZE", "lista=" + list + ";")); }
    static string One(long id, int x, MyRelationsBetweenPlayerAndBlock who, MyDetectedEntityType type = MyDetectedEntityType.LargeGrid) { return id + "," + x + ",0,0,0,0,0," + (int)who + "," + (int)type + ",obcy|"; }
    static void Called(World w, long from, Vector3D at) { w.Send(from, 0, ScriptingClass.Program.TestCallChannel, new MyTuple<Vector3D, double>(at, 0)); }
    static void Turret(World w, Drone d, long id, double x) { d.Target(new Vector3D(x, 0, 0), id); d.Gatlings[0].V["HasTarget"] = true; w.Sec(1.2); d.NoTarget(); d.Gatlings[0].V["HasTarget"] = false; }
    static List<MySprite> Lcd(Drone d) { return d.Lcd.Get<List<MySprite>>("Sprites"); }
    static List<string> Told(Drone d) { return d.SentOn("SWFNet").Select(s => (MyTuple<long, long, string, string>)s.Data).Where(m => m.Item3 == "WIDZE").Select(m => m.Item4).ToList(); }

    [Fact]
    public void Ten_are_kept_without_a_timer_and_the_one_silent_for_longest_goes()
    {
        Drone d; var w = Start(out d);
        for (int i = 1; i <= 10; i++) Turret(w, d, i, 500 + 50 * i);
        Turret(w, d, 1, 500);                       // seen again: to the front
        w.Sec(60); Assert.Equal(Enumerable.Range(1, 10).Select(i => (long)i), d.Prog.TestIds().OrderBy(i => i));
        Turret(w, d, 11, 900);
        Assert.Equal(new long[] { 3, 4, 5, 6, 7, 8, 9, 10, 1, 11 }, d.Prog.TestIds());
    }

    [Fact]
    public void Kinds_from_the_radio_have_their_colours_and_are_not_passed_on()
    {
        Drone d; var w = Start(out d);
        Heard(w, 800, One(41, 600, Foe) + One(42, -600, Neutral) + One(43, 300, Foe, MyDetectedEntityType.SmallGrid)); w.Sec(1);
        Assert.Equal(3, d.Prog.TestIds().Count);
        Assert.Equal(3, Lcd(d).Where(s => s.Data == "Circle").Select(s => s.Color).Distinct().Count());
        w.Sec(5); Assert.NotEmpty(Told(d)); Assert.DoesNotContain(Told(d), t => t.Contains("obcy"));
        Assert.All(Told(d), t => Assert.Contains("HydroFighterS", t));
    }

    [Fact]
    public void What_it_sees_itself_it_tells_the_others()
    {
        Drone d; var w = Start(out d); d.Target(new Vector3D(500, 0, 0), 77); d.Gatlings[0].V["HasTarget"] = true; w.Sec(11);
        Assert.Contains(Told(d), t => t.StartsWith("lista=77,500,"));
    }

    [Fact]
    public void A_call_is_a_mark_until_somebody_sees_who_is_there()
    {
        Drone d; var w = Start(out d); Called(w, 801, new Vector3D(3000, 0, 0)); w.Sec(1.5);
        Assert.Equal(new long[] { 801 }, d.Prog.TestIds()); Assert.DoesNotContain("GPS:Wrog", d.Pit.Get<string>("CustomData") ?? "");
        w.Sec(40); Called(w, 801, new Vector3D(3500, 0, 0)); w.Sec(1.5); Assert.Equal(new long[] { 801 }, d.Prog.TestIds());
        Heard(w, 800, One(41, 3600, Foe)); w.Sec(1.5); Assert.Equal(new long[] { 41 }, d.Prog.TestIds());
        Called(w, 801, new Vector3D(3500, 0, 0)); w.Sec(1.5); Assert.Equal(new long[] { 41 }, d.Prog.TestIds());
    }

    /// <summary>A heard enemy is no reason to run, and no fight on the screen for ever.</summary>
    [Fact]
    public void A_remembered_enemy_is_no_fight()
    {
        Drone d; var w = Start(out d); Heard(w, 800, One(41, 600, Foe)); w.Sec(1); Assert.True(d.F<double>("_foeT") < 0);
        w.Sec(25); Assert.Single(d.Prog.TestIds());
        Assert.NotEqual(new Color(255, 60, 45), Help.Pic(w, d, 4).First(s => s.Type == SpriteType.TEXT).Color);
    }

    [Fact]
    public void The_AI_moves_a_known_enemy_to_the_front()
    {
        Drone d; var w = Start(out d); Turret(w, d, 1, 500); Turret(w, d, 2, 600); d.Enemy(1); w.Sec(1.5); Assert.Equal(new long[] { 2, 1 }, d.Prog.TestIds());
        d.Enemy(999); w.Sec(1.5); Assert.Equal(new long[] { 2, 1 }, d.Prog.TestIds());      // no place for an unknown one
    }

    static bool Dock(Drone d) { return Lcd(d).Any(s => (s.Data ?? "").StartsWith("DOK ")); }

    [Fact]
    public void The_port_is_noted_and_shown_after_it_has_left_and_after_a_recompile()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var b = new Base(w, new Vector3D(-2000, 0, 0)); d.Sit(); d.SitIn(b.Port); d.Pb.V["CustomData"] = "moja notatka"; d.Boot(); w.Sec(3);
        string data = d.Pb.Get<string>("CustomData"); Vector3D p = World.Matrix(b.Port).Translation;
        Assert.StartsWith("moja notatka\n", data); Assert.Contains("Baza=", data); Assert.Contains("\nDok=" + Math.Round(p.X) + ";" + Math.Round(p.Y) + ";" + Math.Round(p.Z), data);
        Assert.False(Dock(d));
        var w2 = new World(); var d2 = new Drone(w2, "blocks5.txt"); d2.Pb.V["CustomData"] = data; d2.Sit(); d2.Boot(); w2.Sec(3);
        Assert.True(Dock(d2)); Assert.Equal(data, d2.Pb.Get<string>("CustomData"));
    }

    [Fact]
    public void Without_the_line_Dok_the_base_is_shown_and_without_both_nothing()
    {
        Drone d; var w = Start(out d, "Baza=1000;0;0;100"); w.Sec(1); Assert.Contains(Lcd(d), s => s.Data == "DOK 1000 m");
        w = Start(out d); w.Sec(1); Assert.False(Dock(d));
        w = Start(out d, "Dok=1;zle\nBaza=1000;0;0;100"); w.Sec(1); Assert.True(Dock(d));
        w = Start(out d, "Baza=1000;0;0;100\nDok=0;0;-700"); w.Sec(1); Assert.Contains(Lcd(d), s => s.Data == "DOK 700 m");
    }

    /// <summary>The server allows 0.3 ms: ten that are lost or only heard of must not cost a ray each second, nor the radio a message every 2 s.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_full_queue_costs_few_rays_and_messages(bool heard)
    {
        Drone d; var w = Start(out d); int rays = 0;
        foreach (var c in d.Cams) { c.V["AvailableScanRange"] = 1e6; c.F["Raycast"] = a => { rays++; return default(MyDetectedEntityInfo); }; }
        string all = ""; for (int i = 1; i <= 10; i++) all += One(i, 500 + 50 * i, Foe);
        if (heard) Heard(w, 800, all); else for (int i = 1; i <= 10; i++) Turret(w, d, i, 500 + 50 * i);
        w.Sec(25); Assert.Equal(10, d.Prog.TestIds().Count);
        rays = 0; int told = Told(d).Count; w.Sec(60);
        Console.WriteLine("RAYS " + rays + " TOLD " + (Told(d).Count - told));
        Assert.InRange(rays, 20, 70); Assert.InRange(Told(d).Count - told, 5, 7);
    }

    /// <summary>HydroFighterS_7: a custom turret controller with a camera and no gun, as he has set it: neutrals and friends too.</summary>
    [Fact]
    public void The_turret_controller_is_an_eye_of_the_scanner()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var c = w.Add<SpaceEngineers.Game.ModAPI.Ingame.IMyTurretControlBlock>("CTC"); long id = 1; var who = Neutral;
        c.V["CustomData"] = ""; c.V["HasTarget"] = true;
        c.F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(id, "cel", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, who, new BoundingBoxD(new Vector3D(600, 0, 0), new Vector3D(600, 0, 0)), 0);
        d.Sit(); d.Boot(); w.Sec(3); Assert.Equal(new long[] { 1 }, d.Prog.TestIds()); Assert.True(d.F<double>("_foeT") < 0);
        id = 2; who = MyRelationsBetweenPlayerAndBlock.Friends; w.Sec(1.5); Assert.Equal(new long[] { 1, 2 }, d.Prog.TestIds()); Assert.True(d.F<double>("_foeT") < 0);
        id = 3; who = Foe; w.Sec(1.5); Assert.Equal(new long[] { 1, 2, 3 }, d.Prog.TestIds()); Assert.True(d.F<double>("_foeT") > 0);
        Assert.Contains(Lcd(d), s => s.Data == "Circle" && s.Color == new Color(0, 255, 0));
        id = w.Grid.Get<long>("EntityId"); w.Sec(1.5); Assert.Equal(3, d.Prog.TestIds().Count);
        c.V["CustomData"] = "Ignore=1"; id = 4; w.Tick("odswiez"); w.Sec(1.5); Assert.DoesNotContain(4L, d.Prog.TestIds());
    }

    /// <summary>The rotor, the hinge and the camera of HydroFighterS_7, turned as the game does: against the Up of the rotor, and stopped in every frame while the AI is on and has no target.</summary>
    class Gimbal
    {
        public P Ctc; public double Az, El; public Vector3D Up = Vector3D.Forward; P _a, _e, _eye;
        static Vector3D Turn(Vector3D v, Vector3D axis, double by) { return Vector3D.TransformNormal(v, MatrixD.CreateFromAxisAngle(axis, by)); }
        public Vector3D Side { get { return Turn(Vector3D.Right, Up, -Az); } }
        public Vector3D Look { get { return Turn(Up, Side, -El); } }
        static MatrixD Axis(Vector3D up) { return MatrixD.CreateWorld(Vector3D.Zero, Vector3D.CalculatePerpendicularVector(up), up); }
        public Gimbal(World w)
        {
            _a = w.Add<IMyMotorStator>("Rotor"); _e = w.Add<IMyMotorStator>("Zawias"); _eye = w.Add<IMyCameraBlock>("Oko"); Ctc = w.Add<SpaceEngineers.Game.ModAPI.Ingame.IMyTurretControlBlock>("CTC");
            _a.V["TargetVelocityRad"] = 0f; _e.V["TargetVelocityRad"] = 0f;
            _a.F["get_WorldMatrix"] = x => Axis(Up); _e.F["get_WorldMatrix"] = x => Axis(Side);
            _eye.F["get_WorldMatrix"] = x => MatrixD.CreateWorld(Vector3D.Zero, Look, Side); _eye.F["GetPosition"] = x => Vector3D.Zero; _eye.F["CanScan"] = x => false; _eye.F["Raycast"] = x => new MyDetectedEntityInfo();
            Ctc.V["AzimuthRotor"] = _a.O; Ctc.V["ElevationRotor"] = _e.O; Ctc.V["Camera"] = _eye.O; Ctc.V["AIEnabled"] = true; Ctc.V["Range"] = 800f; Ctc.V["HasTarget"] = false;
        }
        public void Run(World w, double s)
        {
            for (int i = 0, n = (int)(s / World.Dt); i < n; i++)
            {
                w.Tick();
                if (Ctc.Get<bool>("AIEnabled")) { _a.V["TargetVelocityRad"] = 0f; _e.V["TargetVelocityRad"] = 0f; }
                Az += _a.Get<float>("TargetVelocityRad") * World.Dt; El = Math.Max(-Math.PI / 2, Math.Min(Math.PI / 2, El + _e.Get<float>("TargetVelocityRad") * World.Dt));
            }
        }
        public void Sees(long id, Vector3D at, MyRelationsBetweenPlayerAndBlock who)
        {
            Ctc.V["HasTarget"] = true; Ctc.F["GetTargetedEntity"] = x => new MyDetectedEntityInfo(id, "cel" + id, MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, who, new BoundingBoxD(at, at), 0);
        }
    }

    [Theory]
    [InlineData(1500, 300, -2500)] [InlineData(-2500, -900, -700)] [InlineData(3000, 0, -50)] [InlineData(0, -3000, -50)] [InlineData(0, 0, -3000)]
    public void Without_a_target_the_controller_turns_its_camera_to_a_far_contact(double x, double y, double z)
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w); var at = new Vector3D(x, y, z);
        d.Sit(); d.Boot(); g.Sees(1, at, Neutral); g.Run(w, 3); g.Ctc.V["HasTarget"] = false;
        double off = 0, on = 0;
        for (int i = 0; i < 60; i++) { g.Run(w, 0.5); if (g.Ctc.Get<bool>("AIEnabled")) on++; if (i > 30) off = Math.Max(off, Vector3D.Angle(g.Look, Vector3D.Normalize(at))); }
        Assert.InRange(off, 0, 0.5);                     // well inside the 45 degrees of a ray
        Assert.InRange(on, 50, 60);                      // and it looks around by itself nearly all the time
    }

    [Fact]
    public void The_controller_is_left_alone_with_a_target_and_has_its_AI_on_when_there_is_nothing_far()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w);
        d.Sit(); d.Boot(); g.Run(w, 12); Assert.True(g.Ctc.Get<bool>("AIEnabled"));
        g.Sees(1, new Vector3D(0, 0, -600), Foe); g.Run(w, 12); Assert.True(g.Ctc.Get<bool>("AIEnabled")); Assert.Equal(1, d.F<long>("_lockId"));
        g.Sees(2, new Vector3D(0, 2000, 900), Foe); g.Run(w, 2); d.Prog.TestDrop(1); g.Ctc.V["HasTarget"] = false; g.Run(w, 12); Assert.True(g.Ctc.Get<bool>("AIEnabled"));       // behind the rotor
        Assert.Equal(0, g.Az); Assert.Equal(0, g.El);
    }

    [Fact]
    public void The_scale_follows_the_chosen_one_then_the_nearest_enemy()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w);
        d.Sit(); d.Boot(); g.Sees(1, new Vector3D(0, 0, -4000), Neutral); g.Run(w, 3); Assert.Equal(5000, d.F<double>("_scanRange"));
        g.Sees(2, new Vector3D(0, 0, -1500), Foe); g.Run(w, 3); Assert.Equal(2000, d.F<double>("_scanRange"));
        g.Sees(3, new Vector3D(0, 0, -200), Neutral); g.Run(w, 3); Assert.Equal(2000, d.F<double>("_scanRange"));       // an enemy counts more than a near neutral
        d.Prog.TestLock(3); g.Run(w, 1); Assert.Equal(250, d.F<double>("_scanRange"));
        d.Prog.TestLock(1); g.Run(w, 1); Assert.Equal(5000, d.F<double>("_scanRange"));
        Assert.Contains(Lcd(d), s => s.Data == "Circle" && s.Color.HasValue && s.Color.Value.R == s.Color.Value.G && s.Color.Value.G == s.Color.Value.B);      // a neutral is white
    }

    /// <summary>What the guns track is left to them, a friend comes last; "namierz" goes before all.</summary>
    [Fact]
    public void The_camera_follows_the_nearest_that_no_gun_tracks()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w);
        d.Sit(); d.Boot(); g.Sees(1, new Vector3D(0, 0, -900), MyRelationsBetweenPlayerAndBlock.Friends); g.Run(w, 1.5); g.Sees(2, new Vector3D(0, 0, -3000), Neutral); g.Run(w, 1.5);
        g.Sees(3, new Vector3D(0, 0, -1500), Foe); g.Run(w, 1.5); g.Ctc.V["HasTarget"] = false; g.Run(w, 4); Assert.Equal(3, d.F<long>("_lockId"));
        var gun = w.Blocks.First(b => b.O is IMyLargeTurretBase); gun.V["HasTarget"] = true; gun.F["GetTargetedEntity"] = g.Ctc.F["GetTargetedEntity"]; g.Run(w, 2); Assert.Equal(2, d.F<long>("_lockId"));
        gun.F.Remove("GetTargetedEntity"); g.Run(w, 4); Assert.Equal(3, d.F<long>("_lockId"));
        d.Prog.TestLock(1); g.Run(w, 4); Assert.Equal(1, d.F<long>("_lockId"));
    }

    static List<P> Artillery(World w) { return w.Blocks.Where(b => b.O is IMyLargeTurretBase && ((IMyTerminalBlock)b.O).BlockDefinition.SubtypeId == "LargeCalibreTurret").ToList(); }

    /// <summary>The shell as in the game: the velocity of the ship is added, then it is cut to 500 m/s. How near it comes to the target.</summary>
    static double Miss(Vector3D gun, Vector3D aim, Vector3D ship, Vector3D at, Vector3D vel)
    {
        Vector3D v = Vector3D.Normalize(aim - gun) * 500 + ship; if (v.Length() > 500) v = Vector3D.Normalize(v) * 500;
        double best = 1e9; for (double s = 0; s < 4; s += 0.005) best = Math.Min(best, Vector3D.Distance(gun + v * s, at + vel * s)); return best;
    }

    [Theory]
    [InlineData(0, 0, 0, 0)] [InlineData(90, 0, 0, 0)] [InlineData(-60, 40, 0, -90)] [InlineData(80, 20, 60, -80)]
    public void Salwa_leads_the_target_and_fires_the_artillery_alone(double tx, double ty, double sx, double sz)
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var arty = Artillery(w); Assert.Equal(4, arty.Count);
        d.Sit(); d.Boot(); w.Sec(3);
        Vector3D vel = new Vector3D(tx, ty, 0), ship = new Vector3D(sx, 0, sz), start = d.F<Vector3D>("_p") + new Vector3D(300, 100, -1300); double t0 = w.Time; Func<Vector3D> at = () => start + vel * (w.Time - t0);
        var eye = w.Blocks.First(b => b.O is IMyLargeTurretBase && !arty.Contains(b)); eye.V["HasTarget"] = true;
        eye.F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(7, "Obcy", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, (Vector3)vel, Neutral, new BoundingBoxD(at(), at()), 0);
        int reset = 0; var aims = new Dictionary<P, Vector3D>(); bool ready = false;
        foreach (var t in arty) { var k = t; k.V["Shoot"] = false; k.F["TrackTarget"] = a => { aims[k] = (Vector3D)a[0]; return null; }; k.F["get_IsAimed"] = a => ready; k.F["ResetTargetingToDefault"] = a => { reset++; return null; }; }
        w.Sec(2); d.Prog.TestLock(7); w.Vel = ship; w.Tick("salwa"); Assert.Contains("Obcy", d.F<string>("_msg"));
        for (int i = 0; i < 9; i++) { w.Vel = ship; w.Tick(); } Assert.All(arty, t => Assert.False(t.Get<bool>("Shoot"))); Assert.Equal(4, aims.Count);
        ready = true; w.Vel = ship; w.Tick(); Assert.All(arty, t => Assert.True(t.Get<bool>("Shoot"))); Assert.All(w.Blocks.Where(b => b.O is IMyLargeTurretBase && !arty.Contains(b)), t => Assert.False(t.V.ContainsKey("Shoot") && t.Get<bool>("Shoot")));
        foreach (var t in arty) Assert.InRange(Miss(((IMyTerminalBlock)t.O).GetPosition(), aims[t], w.Vel, at(), vel), 0, 12);
        w.Sec(3); Assert.All(arty, t => Assert.False(t.Get<bool>("Shoot"))); Assert.InRange(reset, 4, 8); Assert.Null(d.F<object>("_salvo"));
    }

    [Fact]
    public void Salwa_says_why_it_does_not_fire()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w); var arty = Artillery(w); foreach (var t in arty) { t.V["Shoot"] = false; t.F["TrackTarget"] = a => null; t.F["get_IsAimed"] = a => true; t.F["ResetTargetingToDefault"] = a => null; }
        d.Sit(); d.Boot(); w.Sec(2); w.Tick("salwa"); Assert.Equal("Salwa: brak celu", d.F<string>("_msg"));
        g.Sees(1, new Vector3D(0, 0, -600), MyRelationsBetweenPlayerAndBlock.Friends); g.Run(w, 2); w.Tick("salwa"); Assert.Equal("Salwa: to swoj", d.F<string>("_msg"));
        g.Sees(2, new Vector3D(0, 0, -2600), Foe); g.Run(w, 2); w.Tick("salwa"); Assert.Contains("za daleko", d.F<string>("_msg"));
        g.Sees(3, new Vector3D(0, 0, 900), Foe); g.Run(w, 2); w.Tick("salwa"); for (int i = 0; i < 60; i++) { w.Tick(); Assert.All(arty, t => Assert.False(t.Get<bool>("Shoot"))); } Assert.Contains("obroc dziob", d.F<string>("_msg"));
        g.Ctc.V["HasTarget"] = false; d.Prog.TestLock(3); g.Run(w, 6); w.Tick("salwa"); Assert.Contains("niewidoczny", d.F<string>("_msg"));
    }

    /// <summary>He flew away from the target of a salvo and the controller found nobody else: its AI was off most of the time. Now it is on nearly always, and the camera still follows.</summary>
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void After_a_salvo_the_controller_looks_for_others_again(bool byHand)
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w);
        foreach (var t in Artillery(w)) { t.V["Shoot"] = false; t.F["TrackTarget"] = a => null; t.F["get_IsAimed"] = a => true; t.F["ResetTargetingToDefault"] = a => null; }
        d.Sit(); d.Boot(); g.Sees(1, new Vector3D(500, 0, -700), Foe); g.Run(w, 3); if (byHand) d.Prog.TestLock(1);
        w.Tick("salwa"); g.Run(w, 6); Assert.Null(d.F<object>("_salvo")); g.Ctc.V["HasTarget"] = false;
        g.Run(w, 5); int on = 0; for (int i = 0; i < 120; i++) { g.Run(w, 0.5); if (g.Ctc.Get<bool>("AIEnabled")) on++; }
        Assert.InRange(on, 100, 120);
        Assert.InRange(Vector3D.Angle(g.Look, Vector3D.Normalize(new Vector3D(500, 0, -700))), 0, 0.5);
        g.Sees(2, new Vector3D(-300, 0, -500), Neutral); g.Run(w, 3); Assert.Equal(2, d.F<long>("_lockId")); Assert.Contains(2L, d.Prog.TestIds());
    }

    /// <summary>A target chosen by hand that is gone does not hold the camera for ever.</summary>
    [Fact]
    public void A_chosen_target_that_is_gone_is_let_go()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w);
        d.Sit(); d.Boot(); g.Sees(1, new Vector3D(0, 0, -900), Foe); g.Run(w, 2); g.Ctc.V["HasTarget"] = false; g.Run(w, 0.5); d.Prog.TestLock(1); g.Run(w, 10); Assert.Equal(2, d.F<int>("_scanNear"));
        g.Run(w, 14); Assert.Equal(1, d.F<int>("_scanNear"));
    }

    /// <summary>Ten minutes without a sighting and it is gone, also the one the camera of the controller was turned to; whoever is seen stays.</summary>
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void Forgotten_after_ten_minutes_unseen(bool controller)
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var g = new Gimbal(w);
        foreach (var c in d.Cams) c.F["CanScan"] = a => false;
        d.Sit(); d.Boot(); g.Sees(1, new Vector3D(300, 0, -2000), Neutral); w.Sec(2); g.Sees(2, new Vector3D(0, 0, -3000), Foe); w.Sec(2);
        g.Ctc.V["HasTarget"] = false; if (!controller) { g.Ctc.V["IsWorking"] = false; d.Prog.TestLock(2); }
        w.Sec(560); Assert.Equal(new long[] { 1, 2 }, d.Prog.TestIds());
        g.Ctc.V["IsWorking"] = true; g.Sees(1, new Vector3D(300, 0, -2000), Neutral); w.Sec(2); g.Ctc.V["HasTarget"] = false; if (!controller) g.Ctc.V["IsWorking"] = false;
        w.Sec(60); Assert.Equal(new long[] { 1 }, d.Prog.TestIds());
        w.Sec(560); Assert.Empty(d.Prog.TestIds());
    }
}
