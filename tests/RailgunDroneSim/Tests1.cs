using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>What is other in RailgunDrone than in FiteBriteDrone, on the blocks of RailgunDroneP_4. What they share is tested by tests/FiteBriteSim:
/// its run.sh takes src/RailgunDrone/Program.cs too (README says which of those tests must fail there).</summary>
public class TestsSetup
{
    [Fact]
    public void Start_names_every_block()
    {
        var w = new World(); var d = new Drone(w); d.Boot();
        Assert.All(d.All, b => Assert.StartsWith("RDP.", d.Name(b)));
        Assert.Equal(d.All.Count, d.All.Select(d.Name).Distinct().Count());
        Assert.Equal("RDP.PB", d.Name(d.Pb)); Assert.Equal("RDP.Connector Back", d.Name(d.Con)); Assert.Equal("RDP.LCD Skaner", d.Name(d.Lcd)); Assert.Equal("RDP.Cockpit", d.Name(d.Pit));
        Assert.Equal(new[] { "RDP.Railgun 1", "RDP.Railgun 2" }, d.Rails.Select(d.Name).OrderBy(x => x));
        Assert.Equal(new[] { "RDP.Gatling Down", "RDP.Gatling Up" }, d.Gatlings.Select(d.Name).OrderBy(x => x));
        foreach (var kv in new Dictionary<string, int> { { "Front", 4 }, { "Back", 2 }, { "Up", 3 }, { "Down", 3 }, { "Left", 3 }, { "Right", 3 } })
            Assert.Equal(kv.Value, d.Thrusters.Count(t => d.Name(t).StartsWith("RDP.Thruster H2 " + kv.Key + " ")));
        Assert.Equal("RDP.AI Offensive", d.Name(d.Off)); Assert.Equal("RDP.AI Defensive", d.Name(d.Def)); Assert.Equal("RDP.AI Flight", d.Name(d.Move));
        Assert.Single(d.Boxes, b => d.Name(b) == "RDP.Cargo Ammo");
    }

    [Fact]
    public void A_second_start_changes_no_name_and_his_own_name_stays()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Rails[0].V["CustomName"] = "RDP.Lewy"; var old = d.All.Select(d.Name).ToList();
        d.Boot(d.Storage); Assert.Equal(old, d.All.Select(d.Name));
        w.Grid.V["CustomName"] = "RailgunDroneP_3"; w.Tick("odswiez"); Assert.Equal(old.Select(n => "RDP3" + n.Substring(3)), d.All.Select(d.Name));
    }

    [Fact]
    public void Start_puts_the_remarks_into_the_blocks()
    {
        var w = new World(); var d = new Drone(w); d.Boot();
        Assert.Equal(2L, d.Off.Get<long>("SelectedAttackPattern")); Assert.Equal(1700f, d.Ring.Get<float>("CircleDistance")); Assert.Equal(0L, d.OffSet["OffensiveCombatCircleOrbit_FacingMode"]);
        Assert.Equal(5, d.Off.Get<int>("UpdateTargetInterval")); Assert.Equal(100f, d.Move.Get<float>("SpeedLimit")); Assert.True(d.Move.Get<bool>("CollisionAvoidance"));
        Assert.Equal(FleeTrigger.Never, d.Def.Get<FleeTrigger>("FleeTrigger")); Assert.False(Drone.On(d.DefSet)); Assert.True(d.Watches); Assert.False(d.Flies);
        Assert.False(d.Beacon.Get<bool>("Enabled")); Assert.Equal(5000f, d.Antenna.Get<float>("Radius")); Assert.All(d.Gyros, g => Assert.Equal(1f, g.Get<float>("GyroPower")));
        Assert.All(d.Reactors, r => Assert.Contains("Uran=50", d.Data(r)));
        var box = d.Boxes.Single(b => d.Data(b).Contains("Ammo=1")); Assert.Contains("Zapas LargeRailgunAmmo=150", d.Data(box)); Assert.Contains("Zapas NATO_25x184mm=200", d.Data(box));
        Assert.Equal("Skaner=1", d.Data(d.Lcd)); Assert.True(d.Cams[0].Get<bool>("EnableRaycast"));
        w.Sec(3); Assert.DoesNotContain("Brak:", d.Panel); Assert.DoesNotContain("recznie", d.Panel);
    }

    [Fact]
    public void Numbers_he_wrote_stay()
    {
        var w = new World(); var d = new Drone(w); d.Reactors[0].V["CustomData"] = "Uran=7"; d.Boxes[2].V["CustomData"] = "Ammo=1\nZapas LargeRailgunAmmo=40"; d.Lcd.V["CustomData"] = "Skaner=0"; d.Boot();
        Assert.Equal("Uran=7", d.Data(d.Reactors[0])); Assert.StartsWith("Ammo=1\nZapas LargeRailgunAmmo=40\nZapas NATO", d.Data(d.Boxes[2])); Assert.Equal("Skaner=0", d.Data(d.Lcd));
        Assert.Single(d.Boxes, b => d.Data(b).Contains("Ammo"));
    }

    [Fact]
    public void The_box_with_magazines_gets_the_mark()
    {
        var w = new World(); var d = new Drone(w); w.CargoOf(d.Boxes[6]).Add("AmmoMagazine", "LargeRailgunAmmo", 977); w.CargoOf(d.Boxes[3]).Add("AmmoMagazine", "LargeRailgunAmmo", 493); d.Boot();
        Assert.Contains("Ammo=1", d.Data(d.Boxes[6])); Assert.DoesNotContain("Ammo", d.Data(d.Boxes[3]));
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

public class TestsFly
{
    static Base At(World w, out Drone d, double h2 = 1)
    {
        d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port); d.Fill(h2); d.Boot(); w.Sec(3); return b;
    }

    [Fact]
    public void Sentry_in_space_attacks_and_the_pilot_gets_the_ship_back()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.Sec(3); Assert.Equal("Idle", d.State); Assert.True(d.Watches); Assert.False(d.Flies);
        d.Enemy(77); w.Sec(6); Assert.Equal("Fight", d.State); Assert.True(d.Flies); Assert.True(d.Watches); Assert.False(Drone.On(d.DefSet));
        Assert.All(d.Rails, r => Assert.False(r.Get<bool>("Enabled"))); Assert.All(d.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
        d.Sit(); w.Tick("stop"); Assert.Equal("Idle", d.State); Assert.All(d.Rails, r => Assert.True(r.Get<bool>("Enabled"))); Assert.False(d.Flies); Assert.False(d.Watches); Assert.All(d.Thrusters, t => Assert.True(t.Get<bool>("Enabled")));
        w.Sec(20); Assert.Equal("Idle", d.State);
        w.Tick("auto"); w.Sec(6); Assert.Equal("Fight", d.State);
    }

    [Fact]
    public void Enemy_lost_sends_it_home_with_AI_Flight_off()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Enemy(77); w.Sec(8); Assert.True(d.Flies);
        d.Enemy(null); w.Sec(50); Assert.Equal("Home", d.State); Assert.False(d.Flies); Assert.True(d.Watches);
    }

    [Fact]
    public void Little_hydrogen_sends_it_home_and_keeps_it_in_the_port()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Enemy(77); w.Sec(8); Assert.Equal("Fight", d.State);
        d.Fill(0.29); w.Sec(2); Assert.Equal("Home", d.State); Assert.Contains("malo wodoru", d.Panel); w.Sec(5); Assert.Equal("Home", d.State);
        w = new World(); At(w, out d, 0.4); d.Enemy(77); w.Sec(20); Assert.Equal("Docked", d.State); Assert.Contains("malo wodoru", d.Panel);
        d.Fill(0.6); w.Sec(25); Assert.NotEqual("Docked", d.State);
    }

    [Fact]
    public void A_recompile_in_a_fight_goes_on_fighting()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); d.Enemy(77); w.Sec(8); d.Prog.Save(); d.Boot(d.Storage); w.Sec(3); Assert.Equal("Fight", d.State); Assert.True(d.Flies);
    }

    [Fact]
    public void In_the_port_tanks_fill_railguns_charge_and_one_battery_gives_power()
    {
        var w = new World(); Drone d; At(w, out d); Assert.Equal("Docked", d.State);
        Assert.All(d.H2, t => Assert.True(t.Get<bool>("Stockpile"))); Assert.All(d.Rails, r => Assert.True(r.Get<bool>("Enabled"))); Assert.False(d.Flies);
        Assert.Equal(1, d.Batteries.Count(b => b.Get<ChargeMode>("ChargeMode") == ChargeMode.Auto)); Assert.All(d.Thrusters, t => Assert.False(t.Get<bool>("Enabled")));
        d.Enemy(77); w.Sec(16); Assert.Equal("Leave", d.State); Assert.All(d.H2, t => Assert.False(t.Get<bool>("Stockpile"))); Assert.All(d.Thrusters, t => Assert.True(t.Get<bool>("Enabled")));
    }

    [Fact]
    public void In_the_port_the_rest_goes_to_the_base_and_what_is_short_comes_aboard()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        var c = d.Boxes.Select(x => w.CargoOf(x)).ToList(); var r = d.Reactors.Select(x => w.CargoOf(x)).ToList();
        c[1].Add("AmmoMagazine", "LargeRailgunAmmo", 977); c[2].Add("AmmoMagazine", "LargeRailgunAmmo", 493); c[7].Add("AmmoMagazine", "NATO_25x184mm", 260); c[4].Add("Component", "SteelPlate", 50);
        r[0].Add("Ingot", "Uranium", 494); r[1].Add("Ingot", "Uranium", 100);
        d.SitIn(b.Port); d.Boot(); w.Sec(90);
        Assert.Equal(150, c[1].Amount("LargeRailgunAmmo")); Assert.Equal(200, c[1].Amount("NATO_25x184mm")); Assert.All(c.Where(x => x != c[1]), x => Assert.Empty(x.Items));
        Assert.All(r, x => Assert.Equal(50, x.Amount("Uranium"), 2)); Assert.All(d.Rails.Concat(d.Gatlings), g => Assert.Equal(7, (double)w.CargoOf(g).Items[0].Amount));
        Assert.Equal(594 - 4 * 50, b.Stock.Amount("Uranium"), 2); Assert.Equal(1320, b.Stock.Amount("LargeRailgunAmmo")); Assert.Equal(50, b.Stock.Amount("SteelPlate"));
    }

    [Fact]
    public void Nothing_goes_to_a_base_of_somebody_else_nor_from_a_block_with_Ignore()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0)); w.CargoOf(d.Boxes[4]).Add("Component", "SteelPlate", 50); b.Store.V["OwnerId"] = 999L;
        d.SitIn(b.Port); d.Boot(); w.Sec(40); Assert.Equal(50, w.CargoOf(d.Boxes[4]).Amount("SteelPlate"));
        b.Store.V["OwnerId"] = d.Pb.Get<long>("OwnerId"); d.Boxes[4].V["CustomData"] = "Ignore=1"; w.Sec(40); Assert.Equal(50, w.CargoOf(d.Boxes[4]).Amount("SteelPlate"));
        d.Boxes[4].V["CustomData"] = ""; w.Sec(40); Assert.Equal(0, w.CargoOf(d.Boxes[4]).Amount("SteelPlate"));
    }

    [Fact]
    public void It_flies_home_and_docks_on_hydrogen()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-3000, 400, 200)); b.Solid(); w.Reachable.Add(b.Id);
        d.Pb.V["CustomData"] = FormattableString.Invariant($"Baza={b.Centre.X};{b.Centre.Y};{b.Centre.Z};100"); d.Boot(); w.Tick("wroc");
        double touch = -1, gap = 1e9;
        for (int i = 0; i < 6 * 600 && d.State != "Docked"; i++)
        {
            if (Vector3D.Distance(w.Pos, b.Centre) < 4500 && i % 3 == 0) b.Answer(d);
            Vector3D off = d.Tip - b.Face.Translation;
            if (off.Length() < 0.5 && touch < 0) { touch = w.Vel.Length(); d.Con.V["Near"] = b.Port; b.Port.V["Near"] = d.Con; }
            gap = Math.Min(gap, off.Length());
            w.Tick();
        }
        Assert.True(d.State == "Docked", d.State + " " + gap + "\n" + d.Panel); Assert.InRange(touch, 0, 0.5); Assert.All(d.H2, t => Assert.True(t.Get<bool>("Stockpile")));
    }

    [Fact]
    public void A_script_too_dear_for_the_server_leaves_runs_out_but_not_in_the_lane()
    {
        var w = new World(); var d = new Drone(w); d.Boot(); w.RuntimeOf(d.Pb).V["LastRunTimeMs"] = 5.0; w.Sec(5); long a = d.F<long>("_run"); w.Sec(10); long n = d.F<long>("_run") - a;
        Assert.InRange(n, 5, 40); double t = d.F<double>("_time"); w.Sec(10); Assert.InRange(d.F<double>("_time") - t, 9, 11);
    }
}
