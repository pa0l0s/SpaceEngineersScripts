using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;
using Rel = VRage.Game.MyRelationsBetweenPlayerAndBlock;

/// <summary>What the review of the whole script found: the warhead and the power, people aboard, errors in flight, the work of one run.</summary>
public class TestsFinal
{
    readonly World w = new World();
    readonly Drone d;

    public TestsFinal() { d = new Drone(w); }

    P Reactor(float now) { return w.Add<IMyReactor>("Small Reactor", "Position", new Vector3I(0, -2, -1), "MaxOutput", 15f, "CurrentOutput", now); }

    // On the way home to a base far away that answers.
    Base Homewards()
    {
        var b = new Base(w, new Vector3D(5000, 0, 0));
        d.Boot(); d.Run(2);
        w.Tick("wroc");
        Assert.Equal("Home", d.State);
        return b;
    }

    // ---- C1: power

    [Theory]
    [InlineData("low")]
    [InlineData("shot off")]
    [InlineData("switched off")]
    public void BatteriesGone_ReactorWorks_FliesOn(string how)
    {
        Reactor(10);
        var b = Homewards();
        if (how == "low") d.Charge(0.04);
        foreach (var x in d.Batteries) if (how == "shot off") w.Destroy(x); else if (how == "switched off") x.V["Enabled"] = false;
        d.Run(40, i => { if (i % 6 == 0) b.Answer(d); Assert.Equal("Home", d.State); });
        Assert.InRange(d.F<double>("_charge"), 0, 0.041);
        Assert.Equal(0, d.Warhead.Count("StartCountdown"));
    }

    P Engine(string name = "Hydrogen Engine", bool on = false)
    {
        return w.Add<IMyPowerProducer>(name, "Position", new Vector3I(0, -1, -1), "BlockDefinition", World.Def("HydrogenEngine", "LargeHydrogenEngine"), "Enabled", on, "MaxOutput", 5f, "CurrentOutput", 5f);
    }
    P Tank(double fill) { return w.Add<IMyGasTank>("Hydrogen Tank", "Position", new Vector3I(0, -3, -1), "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTankSmall"), "FilledRatio", fill); }

    // The game stops an engine (IsWorking) only when the fuel in the engine itself is used up: minutes after the tanks.
    [Fact]
    public void LowBattery_TanksEmpty_EngineStillWorks_FliesOn_UntilItStops()
    {
        var e = Engine(); var h2 = Tank(0.5);
        Reactor(0).V["IsWorking"] = false;
        var b = Homewards();
        d.Charge(0.04);
        d.Run(10, i => { if (i % 6 == 0) b.Answer(d); Assert.Equal("Home", d.State); });
        Assert.True(World.Working(e));
        h2.V["FilledRatio"] = 0.0;
        d.Run(20, i => { if (i % 6 == 0) b.Answer(d); Assert.Equal("Home", d.State); });
        Assert.True(d.F<bool>("_engDead"));                        // for the panel: nothing comes after what it has
        Assert.Equal(0, d.Warhead.Count("StartCountdown"));
        e.V["IsWorking"] = false;
        d.Run(8, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal("Doomed", d.State);
        Assert.Equal("koniec pradu", d.F<string>("_why"));
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
    }

    [Fact]
    public void LowBattery_IceButTheEngineStands_Doomed()
    {
        var e = Engine(); e.V["IsWorking"] = false; Tank(0);
        w.GiveCargo(w.Add<IMyCargoContainer>("Cargo", "Position", new Vector3I(0, -2, 0)), 15)[0].Add("Ore", "Ice", 500);
        var b = Homewards();
        d.Charge(0.04);
        d.Run(10, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.False(d.F<bool>("_engDead"));
        Assert.Equal("Doomed", d.State);
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
    }

    [Fact]
    public void LowBattery_AnIgnoredEngineWorks_FliesOn()
    {
        var e = Engine("Hydrogen Engine Ignore", true);
        var b = Homewards();
        d.Charge(0.04);
        d.Run(20, i => { if (i % 6 == 0) b.Answer(d); Assert.Equal("Home", d.State); });
        Assert.Equal(0, d.Warhead.Count("StartCountdown"));
        Assert.DoesNotContain("Enabled", e.Log);                   // it is still not switched
    }

    // ---- I1: somebody aboard a ship that drifts

    [Fact]
    public void IdleCoasting_SomebodyAboard_NeverFights()
    {
        d.Boot(); d.Run(2);
        w.Dampeners = false; w.Vel = new Vector3D(20, 0, 0);
        d.Beside(Rel.Owner); d.Enemy(11);
        d.Run(60, i => { w.Dampeners = false; w.Vel = new Vector3D(20, 0, 0); Assert.Equal("Idle", d.State); });
        Assert.True(d.F<bool>("_pilot"));
    }

    // ---- I2: an error in flight

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnError_InFlight_LetsGo_DampenersOn(bool gyroToo)
    {
        Homewards(); d.Run(3);
        Assert.False(w.Dampeners);
        d.Warhead.V["IsArmed"] = true;
        // The second error, in the clean up itself, must not keep the rest from being done.
        if (gyroToo) d.Gyros[0].F["set_Pitch"] = a => { throw new InvalidOperationException("gyro"); };
        d.Batteries[0].F["get_CurrentStoredPower"] = a => { throw new InvalidOperationException("battery"); };
        var e = Assert.Throws<InvalidOperationException>(() => d.Run(2));
        if (!gyroToo) Assert.Equal("battery", e.Message);
        Assert.True(w.Dampeners);
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        Assert.All(d.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
    }

    // ---- I4: 60 runs a second

    [Fact]
    public void Docking_At60Runs_SlowWorkTenTimesASecond_PilotNoticedIn01s()
    {
        var b = new Base(w, new Vector3D(-101.25, 0, 0));
        w.Pos = new Vector3D(100, 0, 0);
        d.Boot(); w.Tick("wroc");
        for (int i = 0; i < 3000 && d.State != "Dock"; i++) { if (i % 6 == 0) b.Answer(d); w.Tick(); }
        Assert.Equal("Dock", d.State);
        var run = w.RuntimeOf(d.Pb);
        Assert.Equal(UpdateFrequency.Update1, run.Get<UpdateFrequency>("UpdateFrequency"));
        run.V["TimeSinceLastRun"] = TimeSpan.FromSeconds(1 / 60.0);
        int lights = 0, heads = 0;
        d.Lights[0].F["get_BlinkLength"] = a => { lights++; return 50f; };
        d.Warhead.F["get_IsArmed"] = a => { heads++; return false; };
        double lag = d.F<double>("_netT") - d.F<double>("_time");
        for (int i = 0; i < 120; i++) d.Prog.Main("", UpdateType.Update1);
        Assert.InRange(lights, 18, 24);
        Assert.InRange(heads, 1, 60);
        Assert.Equal(lag, d.F<double>("_netT") - d.F<double>("_time"), 6);     // the clock of the radio does not fall behind
        Assert.Equal("Dock", d.State);
        // Somebody takes the controls.
        d.Sit();
        for (int i = 0; i < 6; i++) d.Prog.Main("", UpdateType.Update1);
        Assert.True(d.F<bool>("_pilot"));
        Assert.Contains("instr.", w.Echo(d.Pb));
    }

    // ---- I3: the run of the second

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HullWalk_NeverWithTheInventories_InAPortEvery3s(bool port)
    {
        if (port) d.SitIn(new Base(w, new Vector3D(5000, 0, 0)).Port);
        d.Boot(); d.Sit(); d.Run(5);                               // with a pilot: 6 runs a second
        int inv = 0, walks = 0, cells = d.F<List<Vector3I>>("_cells").Count, blocks = d.F<List<IMyTerminalBlock>>("_tmp").Count;
        var was = d.Beacon.F.ContainsKey("get_InventoryCount") ? d.Beacon.F["get_InventoryCount"] : null;
        d.Beacon.F["get_InventoryCount"] = a => { inv++; return was != null ? was(a) : 0; };
        for (int i = 0; i < 180; i++)
        {
            inv = 0; int n = w.Grid.Count("GetCubeBlock");
            w.Tick();
            n = w.Grid.Count("GetCubeBlock") - n;
            if (inv > 0) Assert.True(n <= blocks, n + " questions in the run of the inventories"); else if (n >= cells) walks++;
        }
        if (port) Assert.InRange(walks, 8, 11); else Assert.InRange(walks, 25, 31);
    }

    [Fact]
    public void AtRestInAPort_AHitIsStillNoticed()
    {
        d.SitIn(new Base(w, new Vector3D(5000, 0, 0)).Port);
        d.Boot(); d.Run(10);
        w.Slim(d.Beacon).V["CurrentDamage"] = 300f; d.Run(8);
        Assert.InRange(d.F<double>("_time") - d.F<double>("_hitT"), 0, 9);
    }

    // ---- the minors

    [Fact]
    public void LockedToAFriendsShip_TheBaseIsNotForgotten()
    {
        var home = new Base(w, new Vector3D(5000, 0, 0));
        d.Boot(); w.Tick("wroc"); d.Run(1); home.Answer(d); d.Run(1);
        w.Tick("stop");
        string line = d.Pb.Get<string>("CustomData");
        Assert.Contains("Baza=5000;0;0", line);
        d.Run(40);
        d.SitIn(new Base(w, new Vector3D(0, 9000, 0)).Port); d.Run(60);
        Assert.Equal("Docked", d.State);
        Assert.Equal(line, d.Pb.Get<string>("CustomData"));
        Assert.True(Vector3D.Distance(d.F<Vector3D>("_ball"), home.Centre) < 1);
    }

    [Fact]
    public void LockedToAFriendsShip_AfterTheBaseWasSilent_TheBaseIsNotForgotten()
    {
        var home = Homewards();
        home.Answer(d); d.Run(1);
        string line = d.Pb.Get<string>("CustomData");
        Assert.Contains("Baza=5000;0;0", line);
        d.Run(25);
        Assert.Equal(0L, d.F<long>("_dpHome"));                    // the radio has let go of her by itself
        d.SitIn(new Base(w, new Vector3D(0, 9000, 0)).Port); d.Run(35);
        Assert.Equal("Docked", d.State);
        Assert.Equal(line, d.Pb.Get<string>("CustomData"));
    }

    [Fact]
    public void Launch_ConnectorTellsNoOther_WaitsWithoutAnError()
    {
        var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port); d.Boot(); d.Run(3);
        var other = d.Con.F["get_OtherConnector"];
        d.Con.F["get_OtherConnector"] = a => null;
        w.Tick("atak"); d.Run(15);
        Assert.Equal("Docked", d.State);
        d.Con.F["get_OtherConnector"] = other; d.Run(15);
        Assert.NotEqual("Docked", d.State);
    }

    [Fact]
    public void Connector_SwitchedOffByThePilot_StaysOff_AndTheScriptUndoesOnlyItsOwn()
    {
        d.Boot(); d.Sit(); d.Run(2);
        d.Con.V["Enabled"] = false; d.Run(3);
        Assert.False(d.Con.Get<bool>("Enabled"));
        w.Tick("wroc"); d.Run(2);                                  // the script docks: it needs it
        Assert.True(d.Con.Get<bool>("Enabled"));
        w.Tick("stop"); d.Run(1);
        // He takes over while the ship leaves a port: the script has switched it off and gives it back.
        d.Sit(false); d.Set("_pilot", false);
        d.SitIn(new Base(w, new Vector3D(1000, 0, 0)).Port); d.Run(3);
        w.Tick("atak");
        for (int i = 0; i < 200 && d.State != "Leave"; i++) w.Tick();
        d.Run(1);
        Assert.False(d.Con.Get<bool>("Enabled"));
        d.Sit(); d.Run(1);
        Assert.Equal("Idle", d.State);
        w.Pos += new Vector3D(50, 50, 0); d.Run(1);
        Assert.True(d.Con.Get<bool>("Enabled"));
    }

    [Fact]
    public void GridRenamed_ThePrefixIsChanged_NotAdded()
    {
        w.Grid.V["CustomName"] = "Fite Brite Drone_7";
        d.Boot();
        Assert.Equal("FBD7.Beacon", d.Beacon.Get<string>("CustomName"));
        d.Lights[0].V["CustomName"] = "O2.Lampa";                  // looks like a prefix and is none
        w.Grid.V["CustomName"] = "Fite Brite Drone_8";
        d.Boot();
        Assert.Equal("FBD8.Beacon", d.Beacon.Get<string>("CustomName"));
        Assert.Equal("FBD8.Programmable Block", d.Pb.Get<string>("CustomName"));
        Assert.Equal("FBD8.O2.Lampa", d.Lights[0].Get<string>("CustomName"));
        d.Boot();
        Assert.Equal("FBD8.Beacon", d.Beacon.Get<string>("CustomName"));
    }
}
