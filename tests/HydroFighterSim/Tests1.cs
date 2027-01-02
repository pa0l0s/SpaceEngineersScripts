using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>What is other in HydroFighter than in JumpFighter, on the blocks of HydroFighterS_2. What they share is tested by tests/JumpFighterSim:
/// its run.sh takes src/HydroFighter/Program.cs too (README says which of those tests must fail there).</summary>
public static class Help
{
    public static Radio Near(World w, out Drone d, Vector3D at, Action<Drone> before = null, string file = "blocks.txt")
    {
        d = new Drone(w, file); d.Sit();
        d.Pb.V["CustomData"] = FormattableString.Invariant($"Baza={at.X};{at.Y};{at.Z};100");
        if (before != null) before(d);
        var r = new Radio(w, d, new Base(w, at));
        d.Boot(); w.Sec(2);
        return r;
    }
    public static bool Role(P x, string tag) { return (x.Get<string>("CustomData") ?? "").Split('\n').Contains(tag + "=1"); }
    public static List<P> Tagged(Drone d, string tag) { return d.Boxes.Where(x => Role(x, tag)).ToList(); }
    /// <summary>The thrusters that push the ship to this side of the grid.</summary>
    public static List<P> Push(IEnumerable<P> l, Vector3D to) { return l.Where(t => Vector3D.Dot(World.Matrix(t).Backward, to) > 0.7).ToList(); }
    public static P At(Drone d, int x, int y, int z) { return d.Boxes.Single(b => b.Get<Vector3I>("Position") == new Vector3I(x, y, z)); }
    public static List<MySprite> Pic(World w, Drone d, int i) { return w.Screen(d.Pit, i).Get<List<MySprite>>("Sprites"); }
}

public class TestsShip
{
    [Fact]
    public void Start_sets_and_names_everything_without_the_player()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(3);
        Assert.Equal("", d.F<string>("_aiBad")); Assert.DoesNotContain("Brak:", d.Panel);
        Assert.Equal("HFS.PB", d.Name(d.Pb)); Assert.Equal("HFS.Connector Back", d.Name(d.Con));
        Assert.Equal(13, d.H2Thr.Count(t => d.Name(t).StartsWith("HFS.Thruster H2 Front "))); Assert.Equal(9, d.H2Thr.Count(t => d.Name(t).StartsWith("HFS.Thruster H2 Back ")));
        Assert.Equal(4, d.BigGuns.Count(t => d.Name(t).StartsWith("HFS.Artillery"))); Assert.Equal(3, d.Gatlings.Count);
        Assert.Equal(0L, d.DefSet["FleeMode"]); Assert.Equal(2500f, d.DefSet["FleeDistance"]);
        Assert.All(d.Cams, c => Assert.True(c.Get<bool>("EnableRaycast")));
        // The whole box of the grid is looked through: 13 x 12 x 17 cells.
        Assert.True(ScriptingClass.Program.TestCells >= 13 * 12 * 17);
        Assert.Equal(d.All.Count, d.F<List<Vector3I>>("_cells").Count);
    }

    [Fact]
    public void Offensive_block_never_flies_with_the_flee()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); Assert.Equal(false, d.OffSet["ActivateBehavior"]);
        d.Sit(); w.Sec(3); d.OffSet["ActivateBehavior"] = true; w.Sec(5); Assert.Equal(true, d.OffSet["ActivateBehavior"]);       // the pilot may
        d.Sit(false); w.Sec(15); Assert.True(d.Runs); Assert.Equal(false, d.OffSet["ActivateBehavior"]);
        d.Sit(); w.Sec(1); Assert.False(d.Runs);
    }

    [Fact]
    public void Offensive_block_repaired_during_the_flee_is_switched_off()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.OffSet["ActivateBehavior"] = true; d.Off.V["IsFunctional"] = false; w.Sec(15); Assert.True(d.Runs); Assert.Equal(true, d.OffSet["ActivateBehavior"]);
        d.Off.V["IsFunctional"] = true; w.Sec(3); Assert.True(d.Runs); Assert.Equal(false, d.OffSet["ActivateBehavior"]);
    }

    [Fact]
    public void A_new_grid_name_changes_the_prefix()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); var old = d.Boxes.Select(d.Name).ToList(); w.Grid.V["CustomName"] = "HydroFighterS_2"; w.Tick("odswiez");
        Assert.Equal("HFS2.PB", d.Name(d.Pb)); Assert.Equal(old.Select(n => "HFS2" + n.Substring(3)), d.Boxes.Select(d.Name));
    }

    [Fact]
    public void Ignore_leaves_the_offensive_block_alone()
    {
        var w = new World(); var d = new Drone(w); d.Off.V["CustomData"] = "Ignore=1"; d.Boot(); w.Sec(15); Assert.True(d.Runs); Assert.Equal(true, d.OffSet["ActivateBehavior"]);
    }

    [Fact]
    public void Scanner_is_on_the_middle_screen_of_the_cockpit()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(5);
        Assert.Equal(0, w.Screen(d.Pit, 0).Count("DrawFrame"));
        d.Sit(); w.Sec(3); Assert.Equal(0, Help.Pic(w, d, 0).Count(s => s.Data == "Circle"));
        d.Target(new Vector3D(500, 0, 0)); d.Gatlings[0].V["HasTarget"] = true; w.Sec(5);
        Assert.Equal(1, Help.Pic(w, d, 0).Count(s => s.Data == "Circle"));
        Assert.Contains(Help.Pic(w, d, 4), s => (s.Data ?? "").EndsWith("m/s")); foreach (int i in new[] { 1, 2 }) Assert.NotEmpty(Help.Pic(w, d, i));
        Assert.Equal(0, w.Screen(d.Pit, 3).Count("DrawFrame"));
        w.Tick("filtr"); w.Tick("filtr"); Assert.DoesNotContain(Help.Pic(w, d, 0), s => s.Data == "Circle"); w.Tick("filtr");
        w.Tick("skaner"); Assert.DoesNotContain(Help.Pic(w, d, 0), s => s.Data == "CircleHollow"); w.Sec(2); Assert.DoesNotContain(Help.Pic(w, d, 0), s => s.Data == "CircleHollow");
        w.Tick("skaner"); Assert.Contains(Help.Pic(w, d, 0), s => s.Data == "CircleHollow");
    }

    [Fact]
    public void Blocks_lost_one_after_another_do_not_throw()
    {
        for (int seed = 1; seed < 4; seed++)
        {
            var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(2); var rnd = new Random(seed);
            foreach (var b in d.All.Where(b => b != d.Pb).OrderBy(b => rnd.Next()).ToList()) { w.Destroy(b); w.Tick(); if (rnd.Next(20) == 0) w.Tick("odswiez"); }
            w.Sec(3);
        }
    }
}

/// <summary>HydroFighterS_5: he put an ordinary LCD aboard for the scanner.</summary>
public class TestsLcd
{
    static int Dots(P screen) { return screen.Get<List<MySprite>>("Sprites").Count(s => s.Data == "Circle"); }

    /// <summary>Nothing to see on the screen the scanner has in the cockpit: the script adds an empty sprite to every other frame.</summary>
    static bool Blank(World w, Drone d) { return Help.Pic(w, d, 0).All(s => string.IsNullOrEmpty(s.Data)); }

    [Fact]
    public void The_scanner_is_on_the_LCD_and_not_in_the_cockpit()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); d.Sit(); d.Boot(); w.Sec(3);
        Assert.Equal("", d.F<string>("_aiBad")); Assert.DoesNotContain("Brak:", d.Panel); Assert.Equal("Skaner=1", d.Lcd.Get<string>("CustomData")); Assert.StartsWith("HFS.", d.Name(d.Lcd));
        d.Target(new Vector3D(500, 0, 0)); d.Gatlings[0].V["HasTarget"] = true; w.Sec(5);
        Assert.Equal(1, Dots(d.Lcd)); Assert.Equal(1, w.Screen(d.Pit, 0).Count("DrawFrame")); Assert.True(Blank(w, d));
        foreach (int i in new[] { 4, 1, 2 }) Assert.NotEmpty(Help.Pic(w, d, i));
        Assert.All(d.Cams, c => Assert.True(c.Get<bool>("EnableRaycast")));
    }

    [Fact]
    public void An_LCD_put_up_later_takes_the_scanner_over_on_odswiez()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); d.Lcd.V["CustomData"] = "Skaner=0"; d.Sit(); d.Boot(); w.Sec(3);
        Assert.Equal("Skaner=0", d.Lcd.Get<string>("CustomData")); Assert.False(Blank(w, d));
        d.Lcd.V["CustomData"] = ""; w.Tick("odswiez"); w.Sec(3); Assert.True(Blank(w, d)); Assert.NotEmpty(d.Lcd.Get<List<MySprite>>("Sprites"));
    }

    [Fact]
    public void Without_a_working_LCD_the_scanner_is_in_the_cockpit()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); d.Lcd.V["Enabled"] = false; d.Lcd.V["IsWorking"] = false; d.Sit(); d.Boot(); w.Sec(3); Assert.False(Blank(w, d));
        d.Lcd.V["Enabled"] = true; d.Lcd.V["IsWorking"] = true; w.Sec(2); Assert.True(Blank(w, d)); Assert.NotEmpty(d.Lcd.Get<List<MySprite>>("Sprites"));
        w.Destroy(d.Lcd); w.Sec(2); Assert.False(Blank(w, d));
    }

    /// <summary>The screen is free for the player while the scanner is on the LCD.</summary>
    [Fact]
    public void Odswiez_does_not_wipe_the_screen_of_the_cockpit_again()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); d.Sit(); d.Boot(); w.Sec(3); int n = w.Screen(d.Pit, 0).Count("DrawFrame"); Assert.Equal(1, n);
        w.Tick("odswiez"); w.Sec(3); w.Tick("skaner"); w.Tick("skaner"); w.Sec(2); Assert.Equal(n, w.Screen(d.Pit, 0).Count("DrawFrame"));
    }

    [Theory]
    [InlineData("blocks.txt")]
    [InlineData("blocks5.txt")]
    public void With_the_scanner_off_the_screen_of_the_cockpit_is_the_players(string file)
    {
        var w = new World(); var d = new Drone(w, file); d.Sit(); d.Boot(); w.Sec(3); w.Tick("skaner"); w.Sec(2); Assert.True(Blank(w, d));
        var s = w.Screen(d.Pit, 0); int n = s.Count("DrawFrame"); s.V["Script"] = "TSS_Gravity";
        if (d.Lcd != null) { d.Lcd.V["Enabled"] = false; d.Lcd.V["IsWorking"] = false; }
        w.Sec(6); Assert.Equal(n, s.Count("DrawFrame")); Assert.Equal("TSS_Gravity", s.Get<string>("Script"));
        w.Tick("skaner"); w.Sec(2); Assert.False(Blank(w, d));
    }

    [Fact]
    public void A_transparent_LCD_goes_before_an_ordinary_one()
    {
        var w = new World(); var d = new Drone(w, "blocks5.txt"); var clear = w.Add<IMyTextPanel>("Transparent LCD"); clear.V["BlockDefinition"] = World.Def("TextPanel", "TransparentLCDLarge"); d.Sit(); d.Boot(); w.Sec(3);
        Assert.Equal("Skaner=1", clear.Get<string>("CustomData")); Assert.DoesNotContain("Skaner", d.Lcd.Get<string>("CustomData") ?? "");
    }

    [Fact]
    public void The_new_ship_docks_and_flees()
    {
        var w = new World(); Drone d; var r = Help.Near(w, out d, new Vector3D(-1500, 300, 0), null, "blocks5.txt"); w.Tick("dok"); r.Fly(400); Assert.True(d.State == "Docked", d.Panel);
        w = new World(); d = new Drone(w, "blocks5.txt"); d.Boot(); w.Sec(15); Assert.True(d.Runs); d.Sit(); w.Sec(1); Assert.False(d.Runs);
    }
}

public class TestsPort
{
    [Theory]
    [InlineData(-101.25, 0, 0, 600)]
    [InlineData(-3000, 800, 500, 0)]
    [InlineData(2500, -900, 0, 0)]
    public void Dok_ends_in_the_port_and_no_hydrogen_flame_looks_into_it(double x, double y, double z, double from)
    {
        var w = new World(); Drone d; var r = Help.Near(w, out d, new Vector3D(x, y, z)); w.Pos = new Vector3D(from, 0, 0);
        var hot = Help.Push(d.H2Thr, Vector3D.Forward); Assert.Equal(13, hot.Count);
        w.Tick("dok"); Assert.Equal("Home", d.State); Assert.True(d.F<bool>("_boost"));
        double burn = 0, far = 0, fast = 0; int n = 0;
        r.Fly(600, () =>
        {
            double o = hot.Max(t => t.Get<bool>("Enabled") ? 1 + (double)t.Get<float>("ThrustOverridePercentage") : 0);
            fast = Math.Max(fast, w.Vel.Length());
            if (d.State == "Dock") { n++; burn = Math.Max(burn, o); } else far = Math.Max(far, o);
        });
        Assert.True(d.State == "Docked", d.State + "\n" + d.Panel); Assert.Equal(0, d.F<int>("_tries"));
        Assert.True(n > 10); Assert.True(burn == 0, "in the lane: " + burn); Assert.True(far > 1.01); Assert.True(fast < 110);
        World.Lock(d.Con, null); w.Tick(); Assert.Equal("Idle", d.State); Assert.True(w.Dampeners);
        Assert.All(d.IonThr.Concat(d.H2Thr), t => { Assert.True(t.Get<bool>("Enabled")); Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")); });
    }

    /// <summary>The ion thrusters are lost while it brakes before the port: the hydrogen ones are on and counted after at most half a second (the next look) and one run.
    /// They are 20 times stronger, so it may begin to brake a little later than that.</summary>
    [Fact]
    public void Without_its_ions_it_brakes_with_hydrogen_in_the_lane_too()
    {
        var w = new World(); Drone d; var r = Help.Near(w, out d, new Vector3D(-101.25, 0, 0)); w.Pos = new Vector3D(600, 0, 0);
        List<P> hot = Help.Push(d.H2Thr, Vector3D.Forward), ion = Help.Push(d.IonThr, Vector3D.Forward);
        Func<List<P>, double> gives = l => l.Max(t => t.Get<bool>("Enabled") ? (double)t.Get<float>("ThrustOverridePercentage") : 0);
        w.Tick("dok"); double cut = -1, lit = -1, back = -1, most = 0, fast = 0;
        r.Fly(600, () =>
        {
            double off = Vector3D.Distance(d.Tip, r.B.Face.Translation);
            if (cut < 0 && d.State == "Dock" && off < 8 && gives(ion) > 0.05) { foreach (var t in ion) t.V["IsFunctional"] = false; cut = w.Time; }
            if (cut >= 0 && lit < 0 && hot.All(t => t.Get<bool>("Enabled"))) lit = w.Time;
            if (lit >= 0 && back < 0 && d.F<double[]>("_force")[5] > 1e6) back = w.Time;
            if (cut >= 0 && d.State == "Dock") { most = Math.Max(most, gives(hot)); fast = Math.Max(fast, w.Vel.Length()); }
        });
        Assert.True(cut > 0, "never braked"); Assert.True(back > 0 && back - cut < 0.7, "took over after " + (back - cut)); Assert.True(back - lit < 0.2, "counted after " + (back - lit)); Assert.True(most > 0.005, "braked with " + most); Assert.True(fast < 1.6, "m/s " + fast); Assert.True(d.State == "Docked", d.Panel);
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("odswiez")]
    public void Out_of_the_lane_all_thrusters_are_on_again(string say)
    {
        var w = new World(); Drone d; var r = Help.Near(w, out d, new Vector3D(-101.25, 0, 0)); w.Pos = new Vector3D(600, 0, 0); var hot = Help.Push(d.H2Thr, Vector3D.Forward);
        w.Tick("dok"); for (int i = 0; i < 300 && d.State != "Dock"; i++) r.Fly(1);
        r.Fly(2); Assert.All(hot, t => Assert.False(t.Get<bool>("Enabled")));
        w.Tick(say); if (say == "odswiez") { r.Fly(1); Assert.Equal("Dock", d.State); Assert.All(hot, t => Assert.False(t.Get<bool>("Enabled"))); w.Tick("stop"); }
        Assert.Equal("Idle", d.State); Assert.All(d.H2Thr, t => Assert.True(t.Get<bool>("Enabled")));
    }

    /// <summary>Up and down it has no ion thrusters: it needs hydrogen, and says so when there is too little.</summary>
    [Theory]
    [InlineData(0.20, true)]
    [InlineData(0.03, false)]
    public void Dok_with_little_hydrogen(double h2, bool flies)
    {
        var w = new World(); Drone d; var r = Help.Near(w, out d, new Vector3D(-1500, 0, 0)); d.Fill(h2); w.Sec(2);
        w.Tick("dok"); w.Sec(1.2);
        if (!flies) { Assert.Equal("Idle", d.State); Assert.Contains("za malo wodoru", d.Panel); return; }
        r.Fly(400); Assert.True(d.State == "Docked", d.Panel);
    }

    /// <summary>15 million litres in the big tank, 1 in each small one: litres count, not the mean of the three.</summary>
    [Theory]
    [InlineData(0.12, 0, 0.1059, true)]
    [InlineData(0, 0.18, 0.0106, false)]
    public void Hydrogen_is_counted_by_litres(double big, double small, double all, bool flies)
    {
        var w = new World(); Drone d; Help.Near(w, out d, new Vector3D(-1500, 0, 0)); d.Fill(0);
        d.H2.Single(t => t.Get<float>("Capacity") > 2e6).V["FilledRatio"] = big; d.H2.First(t => t.Get<float>("Capacity") < 2e6).V["FilledRatio"] = small; w.Sec(2);
        Assert.Equal(all, d.F<double>("_h2"), 3); Assert.Equal(all, d.F<double>("_h2Fly"), 3);
        w.Tick("dok"); Assert.Equal(flies ? "Home" : "Idle", d.State);
    }

    static bool Near(P gun, P box) { var p = box.Get<Vector3I>("Position"); return (p - Vector3I.Clamp(p, gun.Get<Vector3I>("Min"), gun.Get<Vector3I>("Max"))).RectangularLength() == 1; }

    static Base Rich(World w, double ice)
    {
        var b = new Base(w, new Vector3D(1000, 0, 0)); b.Stock.Add("Ingot", "Uranium", 1000); b.Stock.Add("Ore", "Ice", ice);
        foreach (string k in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm" }) b.Stock.Add("AmmoMagazine", k, 5000);
        foreach (string p in "SteelPlate,Construction,InteriorPlate,MetalGrid,LargeTube,SmallTube,Motor,Computer,Thrust".Split(',')) b.Stock.Add("Component", p, 9000);
        return b;
    }

    /// <summary>His ship as it is in the blueprint: 165 t of ice and 133 t of uranium in two containers.</summary>
    [Fact]
    public void Ice_and_uranium_stay_aboard_and_loot_goes()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w, 1e6);
        P ice = Help.At(d, -1, -3, -1), uran = Help.At(d, -2, -4, 1);
        w.CargoOf(ice).Add("Ore", "Ice", 164692); w.CargoOf(uran).Add("Ingot", "Uranium", 132553); w.CargoOf(uran).Add("Ore", "Iron", 700); w.CargoOf(uran).Add("Ore", "Ice", 50); var second = d.Boxes.First(x => x != ice && x != uran && !d.Gatlings.Concat(d.BigGuns).Any(g => Near(g, x))); w.CargoOf(second).Add("Ore", "Ice", 900);
        d.SitIn(b.Port); d.Boot(); w.Sec(300);
        Assert.True(Help.Role(ice, "Lod") && Help.Role(second, "Lod")); Assert.Equal(2, Help.Tagged(d, "Lod").Count); Assert.Equal(2, Help.Tagged(d, "Ammo").Count); Assert.Equal(3, Help.Tagged(d, "Czesci").Count);
        Assert.Equal(164692.0, w.CargoOf(ice).Amount("Ice")); Assert.Equal(150000.0, w.CargoOf(Help.Tagged(d, "Lod").Single(x => x != ice)).Amount("Ice"));
        Assert.Equal(132553.0, w.CargoOf(uran).Amount("Uranium")); Assert.Equal(50.0, w.CargoOf(uran).Amount("Ice")); Assert.Equal(0.0, w.CargoOf(uran).Amount("Iron")); Assert.Equal(700.0, b.Stock.Amount("Iron"));
        Assert.Equal(9, Help.Tagged(d, "Dzialko").Count);
        Assert.Contains("czesci 1287/1287", d.Panel); Assert.DoesNotContain("brak", d.Panel); Assert.DoesNotContain("loot zostaje", d.Panel);
        Assert.All(d.Boxes, x => Assert.True(new[] { "Dzialko", "Ammo", "Czesci", "Lod" }.Count(t => Help.Role(x, t)) < 2));
        Assert.All(d.Gatlings.Concat(d.BigGuns), g => Assert.True(w.CargoOf(g).Items.Sum(i => (double)i.Amount) > 5, d.Name(g)));
    }

    [Fact]
    public void A_base_with_little_ice_does_not_hold_up_the_rest()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w, 5000); d.SitIn(b.Port); d.Boot(); w.Sec(300);
        Assert.Contains("czesci 1287/1287", d.Panel); Assert.Contains("brak dostawy", d.Panel);
    }

    [Fact]
    public void Generators_draw_the_ice_of_the_ship_in_flight_only()
    {
        var w = new World(); var d = new Drone(w); var b = Rich(w, 1e6); d.SitIn(b.Port); d.Boot(); w.Sec(10);
        Assert.All(d.Gens, g => Assert.False(g.Get<bool>("UseConveyorSystem"))); World.Lock(d.Con, null); w.Sec(3); Assert.All(d.Gens, g => Assert.True(g.Get<bool>("UseConveyorSystem")));
    }
}

public class TestsLoad
{
    [Fact]
    public void Dear_runs_are_left_out_but_the_clock_goes_on_and_commands_work()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(2);
        long a = d.F<long>("_run"); w.Sec(20); long cheap = d.F<long>("_run") - a; Assert.InRange(cheap, 118, 122);
        w.RuntimeOf(d.Pb).V["LastRunTimeMs"] = 4.0; w.Sec(5);
        a = d.F<long>("_run"); double t = d.F<double>("_time"); w.Sec(20);
        Assert.InRange(d.F<long>("_run") - a, 38, 60); Assert.InRange(d.F<double>("_time") - t, 19.4, 20.6);
        w.Tick("ucieczka"); Assert.Contains("Ucieczka wylaczona", d.F<string>("_msg")); Assert.Contains("CPU", w.Echo(d.Pb));
    }

    /// <summary>A pilot who sits down in the port and lets go must not wait for the load.</summary>
    [Fact]
    public void Dear_it_sees_the_pilot_and_the_open_connector_at_once()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port); d.Boot(); w.Sec(10); Assert.Equal("Docked", d.State);
        w.RuntimeOf(d.Pb).V["LastRunTimeMs"] = 50.0; w.Sec(12);
        d.Sit(); w.Sec(2); Assert.All(d.H2Thr, t => Assert.True(t.Get<bool>("Enabled")));
        w.Sec(0.5); World.Lock(d.Con, null); w.Tick(); w.Tick(); Assert.Equal("Idle", d.State); Assert.All(d.H2, t => Assert.False(t.Get<bool>("Stockpile"))); Assert.All(d.H2Thr, t => Assert.True(t.Get<bool>("Enabled")));
    }

    /// <summary>One full run in 30 ticks, the others cheap: scanner, screens and cameras all get their turn.</summary>
    [Fact]
    public void Dear_every_screen_is_still_drawn()
    {
        var w = new World(); var d = new Drone(w); d.Sit(); d.Boot(); w.Sec(5); long was = d.F<long>("_run");
        w.Before = () => { long n = d.F<long>("_run"); w.RuntimeOf(d.Pb).V["LastRunTimeMs"] = n != was ? 30.0 : 0.02; was = n; };
        w.Sec(5); var n0 = new[] { 0, 4, 1, 2 }.Select(i => w.Screen(d.Pit, i).Count("DrawFrame")).ToList(); int slot = d.F<int>("_slot"); w.Sec(40);
        var n1 = new[] { 0, 4, 1, 2 }.Select(i => w.Screen(d.Pit, i).Count("DrawFrame")).ToList();
        Assert.InRange(d.F<int>("_slot") - slot, 10, 60);
        for (int i = 0; i < 4; i++) Assert.True(n1[i] - n0[i] >= 2, i + ": " + (n1[i] - n0[i]));
    }

    /// <summary>The mock tells the same ms for every run, also for the ones left out: dearer than in the game.</summary>
    [Fact]
    public void Dear_it_docks_all_the_same_and_no_run_in_the_lane_is_left_out()
    {
        var w = new World(); Drone d; var r = Help.Near(w, out d, new Vector3D(-1500, 300, 0)); w.RuntimeOf(d.Pb).V["LastRunTimeMs"] = 4.0;
        w.Tick("dok"); long was = -1; int left = 0;
        r.Fly(600, () => { long n = d.F<long>("_run"); if (d.State == "Dock" && n == was) left++; was = n; });
        Assert.True(d.State == "Docked", d.State + "\n" + d.Panel); Assert.Equal(0, left);
    }

    [Fact]
    public void Hit_again_and_again_the_turrets_take_neutrals()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(10);
        for (int i = 0; i < 3; i++) { var s = w.Slim(d.Gyros[0]); s.V["CurrentDamage"] = s.Get<float>("CurrentDamage") + 20f; w.Sec(4); }
        Assert.All(d.Gatlings.Concat(d.BigGuns), t => Assert.True(t.Get<bool>("TargetNeutrals")));
        w.Sec(65); Assert.All(d.Gatlings.Concat(d.BigGuns), t => Assert.False(t.Get<bool>("TargetNeutrals")));
    }
}
