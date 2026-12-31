using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;
using Rel = VRage.Game.MyRelationsBetweenPlayerAndBlock;

/// <summary>Automatic and manual: a plain drone whoever sits in it, until the command stop hands it to the pilot. Only the warhead asks for people.</summary>
public class TestsPilot
{
    static Drone InPort(World w, out Base b)
    {
        var d = new Drone(w); b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot(); d.Run(3);
        Assert.Equal("Docked", d.State);
        return d;
    }

    static Drone Free(World w)
    {
        var d = new Drone(w);
        d.Boot(); d.Run(2);
        return d;
    }

    static Drone Fighting(World w)
    {
        var d = Free(w);
        w.Tick("atak"); d.Enemy(11); d.Run(3);
        Assert.Equal("Fight", d.State);
        return d;
    }

    // Nothing of the script holds the ship any more.
    static void Released(World w, Drone d)
    {
        foreach (var g in d.Gyros) Assert.False(g.Get<bool>("GyroOverride"));
        foreach (var t in d.Thrusters) { Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")); Assert.True(t.Get<bool>("Enabled")); }
        Assert.Equal(0f, d.H2Thruster.Get<float>("ThrustOverridePercentage"));
        Assert.True(w.Dampeners);
        Assert.False(d.Move.Get<bool>("Enabled"));
        Assert.False(d.Off.Get<bool>("Enabled"));
    }

    static void Quiet(Drone d)
    {
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
        Assert.Equal(0, d.Warhead.Count("Detonate"));
    }

    // The pilot in his seat has taken over.
    static void Take(World w, Drone d) { d.Sit(); w.Tick("stop"); Assert.True(d.F<bool>("_hold")); }

    // ---- automatic, whoever is there

    [Fact]
    public void Seated_Auto_EnemySeen_LaunchesAndFights()
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        d.Sit(); d.Enemy(11);
        d.Run(30, Hears(b, d));
        Assert.Equal("Fight", d.State);
        Assert.False(d.F<bool>("_hold"));
        Assert.True(d.Move.Get<bool>("Enabled"));
        Assert.True(d.Off.Get<bool>("Enabled"));
        // In space the same, and it goes on fighting.
        w = new World(); d = Free(w);
        d.Sit(); d.Enemy(11); d.Run(Prog.TestLaunchSec + 3);
        d.Run(60, i => Assert.Equal("Fight", d.State));
    }

    [Theory]
    [InlineData(Rel.Owner)]
    [InlineData(Rel.FactionShare)]
    public void SensorSeesOwner_Auto_StillLaunches(Rel who)
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        d.Beside(who); d.Enemy(11);
        d.Run(30, Hears(b, d));
        Assert.True(d.Prog.TestAnybody());
        Assert.Equal("Fight", d.State);
    }

    [Theory]
    [InlineData("Home")]
    [InlineData("Fight")]
    [InlineData("Leave")]
    [InlineData("Idle")]
    [InlineData("Docked")]
    public void Auto_PilotSitsDown_NothingChanges(string state)
    {
        Base b; var w = new World(); var d = state == "Docked" ? InPort(w, out b) : Free(w);
        b = new Base(w, new Vector3D(20000, 0, 0));
        if (state != "Idle" && state != "Docked") d.Prog.TestEnter(state);
        d.Run(2);
        Assert.Equal(state, d.State);
        d.Sit();
        d.Run(5, i => Assert.Equal(state, d.State));
        d.Sit(false);
        if (state != "Leave") d.Run(20, i => Assert.Equal(state, d.State));
        Assert.False(d.F<bool>("_hold"));
        Assert.False(d.Gun.Get<bool>("Enabled") && state != "Fight");
    }

    [Fact]
    public void Seated_Atak_Works()
    {
        foreach (bool port in new[] { true, false }) foreach (bool stopped in new[] { true, false })
        {
            Base b; var w = new World(); var d = InPort(w, out b);
            if (!port) { w = new World(); d = Free(w); b = new Base(w, new Vector3D(5000, 0, 0)); }
            d.Sit(); d.Run(2);
            if (stopped) w.Tick("stop");
            d.H2Thruster.V["Enabled"] = true;
            w.Tick("atak");
            d.Run(40, Hears(b, d));
            Assert.Equal("Fight", d.State);
            Assert.False(d.F<bool>("_hold"));
            Assert.True(d.Move.Get<bool>("Enabled"));
            Assert.False(d.H2Thruster.Get<bool>("Enabled"));
        }
    }

    [Fact]
    public void Seated_Atak_NotReady_SaysWhy()
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        d.Sit(); d.Charge(Prog.TestHomeCharge); d.Run(3);
        w.Tick("atak"); d.Run(20);
        Assert.Equal("Docked", d.State);
        Assert.Equal("bateria sie laduje", d.F<string>("_why"));
    }

    [Fact]
    public void Seated_Auto_InDocking_ItGoesOn_AlsoAfterAnotherWroc()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
        b.Solid(); w.Pos = new Vector3D(400, 0, 0);
        d.Boot(); w.Tick("wroc");
        bool sat = false; var states = new List<string>();
        Tests8.Fly(w, d, b, 200, 4000, i =>
        {
            if (states.Count == 0 || states.Last() != d.State) states.Add(d.State);
            if (!sat && d.State == "Dock" && d.Tip.X < 15) { sat = true; d.Sit(); w.Tick("wroc"); }
        });
        Assert.True(sat);
        Assert.Equal(new[] { "Home", "Dock", "Docked" }, states);
    }

    // ---- stop: manual, and how it ends

    [Fact]
    public void Stop_InFight_HandsOverAtOnce_ControlsFree_DampenersOn()
    {
        var w = new World(); var d = Fighting(w);
        d.Sit(); w.Dampeners = false;
        w.Tick("stop");
        Assert.Equal("Idle", d.State);
        Released(w, d);
        Assert.True(d.Gun.Get<bool>("Enabled"));
        // The enemy is still there: no fight and no way home, however long.
        d.Run(120, i => Assert.Equal("Idle", d.State));
        Released(w, d);
        Assert.StartsWith("PILOT: STOI", d.Panel);
    }

    [Fact]
    public void Stop_InDocking_HandsOver_NoCrash()
    {
        foreach (double from in new[] { 1000.0, 20, 6, 2, 0.6 })
        {
            var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
            b.Solid(); w.Pos = new Vector3D(400, 0, 0);
            d.Sit(); d.Boot(); w.Tick("wroc");
            bool told = false;
            Action<int> each = i =>
            {
                Assert.False(TestsShip.Overlaps(w, b) && !d.Prog.TestAttached, from + ": it touches the base at " + w.Pos);
                if (told || d.State != "Dock" || d.Tip.X > from) return;
                told = true;
                w.Tick("stop");
                Assert.Equal("Idle", d.State);
                Released(w, d);
            };
            Tests8.Fly(w, d, b, 200, 4000, each);
            Assert.True(told, "it never came into the lane");
            Vector3D at = w.Pos;
            d.Run(30, each);
            Assert.Equal("Idle", d.State);
            Assert.False(d.Prog.TestAttached);
            Assert.True(w.Vel.Length() < 0.1 && Vector3D.Distance(at, w.Pos) < 0.5, "it moves");
            Released(w, d);
            Quiet(d);
        }
    }

    [Fact]
    public void Stop_WhileItWaitsForConsent_StaysInThePort()
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        d.Enemy(11); d.Run(6);
        Assert.True(d.F<bool>("_wantOut"));
        w.Tick("stop");
        d.Run(30, Hears(b, d, i => Assert.Equal("Docked", d.State)));
        Assert.False(d.F<bool>("_wantOut"));
        Assert.False(d.Off.Get<bool>("Enabled"));
        Assert.True(d.Prog.TestAttached);
    }

    [Fact]
    public void Stop_NobodyEverSeated_StaysManual_ForAnHour()
    {
        var w = new World(); var d = Free(w);
        d.Beside(Rel.Owner);
        w.Tick("stop"); d.Enemy(11);
        d.Run(1800); d.Beside(null); d.Run(1800);
        Assert.True(d.F<bool>("_hold"));
        Assert.Equal("Idle", d.State);
        // Then somebody sits down and leaves again: now it ends.
        d.Sit(); d.Run(5); d.Sit(false); d.Run(Prog.TestPilotGoneSec + 3);
        Assert.False(d.F<bool>("_hold"));
    }

    [Fact]
    public void Manual_PilotLeaves_AfterPilotGoneSec_AutomaticAgain()
    {
        // Whatever the moment within the second of the script he leaves in. That the sensor still sees him does not count.
        for (int lag = 0; lag < 8; lag++)
        {
            var w = new World(); var d = Free(w);
            Take(w, d); d.Run(5 + lag * World.Dt);
            d.Sit(false); d.Beside(Rel.Owner); d.Enemy(11);
            d.Run(Prog.TestPilotGoneSec - 2, i => Assert.Equal("Idle", d.State));
            Assert.True(d.F<bool>("_hold"));
            d.Run(4);
            Assert.False(d.F<bool>("_hold"));
            Assert.True(d.Off.Get<bool>("Enabled"));
            d.Run(Prog.TestLaunchSec + 3);
            Assert.Equal("Fight", d.State);
        }
    }

    [Fact]
    public void Manual_PilotLeaves_BackWithinPilotGoneSec_StillManual()
    {
        var w = new World(); var d = Free(w);
        Take(w, d); d.Run(3);
        d.Sit(false); d.Run(Prog.TestPilotGoneSec - 10);
        d.Sit(); d.Run(2);
        d.Sit(false); d.Run(Prog.TestPilotGoneSec - 10);
        Assert.True(d.F<bool>("_hold"));
        // Through a turret or the Remote Control he is there as well: the game takes the cockpit from him meanwhile.
        foreach (var p in new[] { d.Gatlings[0], d.Rc })
        {
            p.V["IsUnderControl"] = true; d.Run(Prog.TestPilotGoneSec + 20);
            Assert.True(d.F<bool>("_hold"));
            p.V["IsUnderControl"] = false; d.Run(30);
        }
        Assert.True(d.F<bool>("_hold"));
    }

    [Fact]
    public void Manual_PilotLeaves_Recompile_CountsAnew()
    {
        var w = new World(); var d = Free(w);
        Take(w, d); d.Run(3);
        d.Sit(false); d.Run(Prog.TestPilotGoneSec - 10);
        d.Boot(d.Storage); d.Run(Prog.TestPilotGoneSec - 10);
        Assert.True(d.F<bool>("_hold"));
        d.Run(15);
        Assert.False(d.F<bool>("_hold"));
        // And a stop from outside is still one after it.
        w.Tick("stop"); d.Boot(d.Storage); d.Run(2 * Prog.TestPilotGoneSec);
        Assert.True(d.F<bool>("_hold"));
    }

    [Theory]
    [InlineData("Home")]
    [InlineData("Fight")]
    [InlineData("Dock")]
    [InlineData("Doomed")]
    public void Manual_SurvivesRecompile(string saved)
    {
        // Whatever the state says next to it: it flies nowhere.
        var w = new World(); var d = new Drone(w);
        d.Sit(); d.Enemy(11);
        d.Boot(Prog.TestStNo(saved) + "|9;8|555|0|0|10000|1|1000|2000|-3000|120@" + d.Pb.Get<long>("EntityId"));
        Assert.True(d.F<bool>("_hold"));
        Assert.Equal("Idle", d.State);
        Released(w, d);
        d.Run(10);
        d.Boot(d.Storage); d.Run(10);
        Assert.True(d.F<bool>("_hold"));
        Assert.Equal("Idle", d.State);
    }

    [Theory]
    [InlineData("Home", "Home")]
    [InlineData("Fight", "Fight")]
    [InlineData("Dock", "Home")]
    [InlineData("Idle", "Idle")]
    public void Auto_SurvivesRecompile_Seated(string saved, string then)
    {
        var w = new World(); var d = new Drone(w);
        d.Sit(); d.Beside(Rel.Owner);
        d.Boot(Prog.TestStNo(saved) + "|9;8|555|0|0|10000|0|20000|0|0|120@" + d.Pb.Get<long>("EntityId"));
        Assert.Equal(then, d.State);
        d.Run(5);
        Assert.Equal(then, d.State);
        Assert.False(d.F<bool>("_hold"));
    }

    [Fact]
    public void Auto_Then_Stop_Then_Auto_ResumesDrone()
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        d.Sit(); w.Tick("auto"); d.Run(2);
        w.Tick("stop"); d.Enemy(11);
        d.Run(30, Hears(b, d, i => Assert.Equal("Docked", d.State)));
        d.H2Thruster.V["Enabled"] = true;
        w.Tick("auto");
        Assert.False(d.Gun.Get<bool>("Enabled"));
        Assert.False(d.H2Thruster.Get<bool>("Enabled"));
        Assert.True(d.Off.Get<bool>("Enabled"));
        d.Run(30, Hears(b, d));
        Assert.Equal("Fight", d.State);
        w.Tick("auto");                             // in flight it disturbs nothing
        Assert.Equal("Fight", d.State);
    }

    [Theory]
    [InlineData(Rel.Enemies)]
    [InlineData(Rel.Neutral)]
    public void AStrangerByTheShip_IsNobody(Rel who)
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        d.Beside(who); d.Enemy(11);
        d.Run(30, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.False(d.Prog.TestAnybody());
        Assert.Equal("Fight", d.State);
        // Nor is a ship of the owner.
        d.Sensor.V["Seen"] = new List<MyDetectedEntityInfo> { World.Seen(new Vector3D(30, 0, 0), Rel.Owner, MyDetectedEntityType.LargeGrid) };
        Assert.False(d.Prog.TestAnybody());
    }

    [Fact]
    public void Recompile_SetsUpTheSensor()
    {
        var w = new World(); var d = new Drone(w);
        d.Sensor.V["MaxRange"] = 37f; d.Sensor.V["Enabled"] = false;
        d.Sensor.V["DetectAsteroids"] = d.Sensor.V["DetectFloatingObjects"] = true;
        d.Boot();
        foreach (var side in new[] { "Left", "Right", "Top", "Bottom", "Front", "Back" }) Assert.Equal(37f, d.Sensor.Get<float>(side + "Extend"));
        foreach (var on in new[] { "Enabled", "DetectPlayers", "DetectOwner", "DetectFriendly", "DetectEnemy" }) Assert.True(d.Sensor.Get<bool>(on), on);
        foreach (var off in new[] { "DetectAsteroids", "DetectFloatingObjects" }) Assert.False(d.Sensor.Get<bool>(off), off);
    }

    [Theory]
    [InlineData("Home")]
    [InlineData("Leave")]
    [InlineData("Idle")]
    [InlineData("Doomed")]
    public void Stop_InAnotherState_ReleasesControls(string state)
    {
        var w = new World(); var d = Free(w);
        w.Vel = new Vector3D(20, 5, 0);
        if (state != "Idle") d.Prog.TestEnter(state);
        d.Sit(); w.Tick("stop");
        Assert.Equal("Idle", d.State);
        Released(w, d);
        d.Run(15);
        Assert.True(w.Vel.Length() < 0.1, "it does not stand: " + w.Vel.Length());
        Quiet(d);
    }

    // ---- manual, and wroc with him aboard

    [Fact]
    public void Pilot_LowBattery_NoTakeoverNoWarhead()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(5000, 0, 0));
        Take(w, d); d.Enemy(11); d.Run(2);
        d.Charge(Prog.TestDoomCharge / 2);
        d.Warhead.V["IsArmed"] = true; d.Warhead.V["IsCountingDown"] = true;       // armed by hand
        d.Run(60, i =>
        {
            if (i % 6 == 0) b.Answer(d);
            Assert.NotEqual("Home", d.State);
            Assert.NotEqual("Doomed", d.State);
            if (i > 8) Quiet(d);
        });
        Released(w, d);
    }

    [Fact]
    public void PilotArrives_DuringTheCountdown_StopsItAtOnce()
    {
        foreach (bool seated in new[] { true, false })
        {
            var w = new World(); var d = Fighting(w); var b = new Base(w, new Vector3D(5000, 0, 0));
            d.GyrosWork(false);
            bool counted = false; double t = 0;
            d.Run(40, i =>
            {
                if (i % 6 == 0) b.Answer(d);
                if (!counted && d.Warhead.Get<bool>("IsCountingDown")) { counted = true; t = w.Time; if (seated) d.Sit(); else d.Beside(Rel.FactionShare); }
                if (counted && w.Time > t + 0.4) Quiet(d);
            });
            Assert.True(counted);
            Assert.Equal("Idle", d.State);
        }
    }

    [Fact]
    public void Ride_WithDeadGyros_LetsGoInsteadOfTheWarhead()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(5000, 0, 0));
        d.Sit(); w.Tick("wroc"); d.Run(5, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal("Home", d.State);
        d.GyrosWork(false);
        d.Run(30, i => { if (i % 6 == 0) b.Answer(d); Assert.NotEqual("Doomed", d.State); });
        Assert.Equal("Idle", d.State);
        Assert.Contains("gyro", d.F<string>("_why"));
        Quiet(d);
    }

    [Fact]
    public void Ride_WithAnEmptyBattery_GoesOn()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(5000, 0, 0));
        d.Sit(); w.Tick("wroc");
        d.Charge(Prog.TestDoomCharge / 2);
        d.Run(20, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal("Home", d.State);
        Quiet(d);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, -1)]         // keys held all the way: right and forward
    [InlineData(0, -1, 1)]         // down and back, towards the port
    public void Seated_Wroc_DocksWithHimAboard(float x, float y, float z)
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
        b.Solid();
        w.Pos = new Vector3D(800, 300, 0);
        d.Boot();
        Take(w, d); d.Run(2);
        d.H2Thruster.V["Enabled"] = true;           // his choice, while it was his
        w.Tick("wroc");
        d.Pit.V["MoveIndicator"] = new Vector3(x, y, z);
        d.Pit.V["RotationIndicator"] = new Vector2(x, z) * 5;
        Tests8.Fly(w, d, b, 300, 4000, i =>
        {
            Assert.False(TestsShip.Overlaps(w, b) && !d.Prog.TestAttached, "it touches the base at " + w.Pos);
            if (i % 50 == 0) w.Dampeners = true;    // and Z now and then
        });
        Assert.True(d.Prog.TestAttached, d.State + ", " + d.F<string>("_why") + ", " + w.Pos);
        Assert.Equal("Docked", d.State);
        Assert.False(d.H2Thruster.Get<bool>("Enabled"));
        Assert.False(d.F<bool>("_hold"));
        Quiet(d);
    }

    [Theory]
    [InlineData("Home")]
    [InlineData("Dock")]
    public void Wroc_WithPilot_StopReleases(string state)
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
        b.Solid();
        w.Pos = new Vector3D(600, 0, 0);
        d.Sit(); d.Boot(); d.H2Thruster.V["Enabled"] = true; d.Run(2);
        w.Tick("wroc");
        bool told = false; int there = 0;
        Tests8.Fly(w, d, b, 200, 4000, i =>
        {
            if (told || d.State != state || ++there < 30) return;
            // The keys are the script's: every thruster has an override, however small, and the hydrogen one is off.
            Assert.False(d.H2Thruster.Get<bool>("Enabled"));
            foreach (var t in d.Thrusters) Assert.True(t.Get<float>("ThrustOverridePercentage") > 0);
            foreach (var g in d.Gyros) Assert.True(g.Get<bool>("GyroOverride"));
            told = true;
            w.Tick("stop");
            Assert.Equal("Idle", d.State);
            Released(w, d);
        });
        Assert.True(told);
        Assert.Equal("Idle", d.State);
        Released(w, d);
        Assert.True(w.Vel.Length() < 0.1);
    }

    [Fact]
    public void Wroc_AndThePilotGetsOut_TheShipComesHomeAllTheSame()
    {
        // Ordered from beside her: she flies off, out of the reach of the sensor.
        var w = new World(); var d = Free(w);
        d.Beside(Rel.Owner); d.Run(2);
        d.H2Thruster.V["Enabled"] = true;
        w.Tick("wroc"); d.Run(3);
        d.Beside(null); d.Run(Prog.TestPilotGoneSec + 3);
        Assert.Equal("Home", d.State);
        Assert.False(d.H2Thruster.Get<bool>("Enabled"));
    }

    [Fact]
    public void H2Thruster_OffInAutomatic_UntouchedInManual()
    {
        var w = new World(); var d = Free(w);
        Assert.False(d.H2Thruster.Get<bool>("Enabled"));
        Take(w, d);
        d.H2Thruster.V["Enabled"] = true;
        d.H2Thruster.V["ThrustOverridePercentage"] = 0.5f;
        int writes = d.H2Thruster.Log.Count(x => x == "Enabled");
        d.Run(5); w.Tick("stop"); d.Run(5);
        // A recompile does not touch it either.
        d.Boot(d.Storage); d.Run(2);
        Assert.Equal(writes, d.H2Thruster.Log.Count(x => x == "Enabled"));
        Assert.True(d.H2Thruster.Get<bool>("Enabled"));
        Assert.Equal(0.5f, d.H2Thruster.Get<float>("ThrustOverridePercentage"));
        w.Tick("auto");
        Assert.False(d.H2Thruster.Get<bool>("Enabled"));
    }

    [Fact]
    public void Pilot_FixedGunsUntouched()
    {
        // On once, at the stop; then they are his.
        foreach (string from in new[] { "Docked", "Idle", "Fight" }) foreach (bool on in new[] { true, false })
        {
            Base b; var w = new World(); var d = from == "Docked" ? InPort(w, out b) : from == "Idle" ? Free(w) : Fighting(w);
            b = new Base(w, new Vector3D(5000, 0, 0));
            Assert.Equal(from == "Fight", d.Gun.Get<bool>("Enabled"));
            Take(w, d); d.Run(2);
            Assert.True(d.Gun.Get<bool>("Enabled"), from);
            d.Gun.V["Enabled"] = on;
            int writes = d.Gun.Log.Count(x => x == "Enabled");
            w.Tick("stop"); d.Run(5);
            if (from != "Docked") { d.SitIn(b.Port); d.Run(3); }
            Assert.Equal("Docked", d.State);
            d.Boot(d.Storage); d.Run(3);            // a recompile with him aboard is no new takeover
            w.Tick("odswiez"); d.Run(3);
            Assert.Equal(on, d.Gun.Get<bool>("Enabled"));
            // (a stop in manual is no new takeover either)
            Assert.Equal(writes, d.Gun.Log.Count(x => x == "Enabled"));
            foreach (var t in d.Assault.Concat(d.Gatlings).Concat(d.Interior)) Assert.True(t.Get<bool>("Enabled"));
            // He is gone: a drone in the port, and its cannon is off.
            d.Sit(false); d.Run(Prog.TestPilotGoneSec + 2);
            Assert.False(d.Gun.Get<bool>("Enabled"));
        }
    }

    // ---- somebody near, nobody seated

    [Fact]
    public void NearOnly_InFlightHome_KeepsFlyingAndDocks()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
        b.Solid();
        w.Pos = new Vector3D(500, 200, 0);
        d.Boot(); w.Tick("wroc");
        d.Beside(Rel.FactionShare);                 // seen all the way
        var states = new List<string>();
        Tests8.Fly(w, d, b, 200, 4000, i =>
        {
            if (states.Count == 0 || states.Last() != d.State) states.Add(d.State);
        });
        Assert.Equal(new[] { "Home", "Dock", "Docked" }, states);
    }

    // ---- the warhead and anybody aboard

    // Counts every time the script arms the warhead, also when it lets go in the same run.
    static int[] Arms(Drone d)
    {
        var n = new int[1];
        d.Warhead.F["set_IsArmed"] = a => { d.Warhead.V["IsArmed"] = a[0]; if ((bool)a[0]) n[0]++; return null; };
        return n;
    }

    static Action<int> Hears(Base b, Drone d, Action<int> then = null) { return i => { if (i % 6 == 0) b.Answer(d); if (then != null) then(i); }; }

    static P Cryo(World w) { return w.Add<IMyCryoChamber>("Cryo Chamber", "Position", new Vector3I(0, -4, -2)); }

    [Fact]
    public void Warhead_NeverArms_WithCryoOccupant()
    {
        foreach (bool bySensor in new[] { false, true })
        {
            var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(20000, 0, 0)); var cryo = Cryo(w);
            if (!bySensor) { cryo.V["IsUnderControl"] = true; w.Destroy(d.Sensor); }
            d.Boot(); w.Tick("wroc");
            var arms = Arms(d);
            Action<int> lies = i => { if (bySensor) d.Sensor.V["Seen"] = new List<MyDetectedEntityInfo> { World.Seen(World.Matrix(cryo).Translation, Rel.Owner) }; };
            d.Run(5, Hears(b, d, lies));
            Assert.Equal("Home", d.State);          // she flies as a drone with him
            d.GyrosWork(false);
            d.Run(30, Hears(b, d, lies));
            Assert.Equal(0, arms[0]);
            Assert.Equal("Idle", d.State);
            Assert.Contains("gyro", d.F<string>("_why"));
            Quiet(d);
        }
    }

    [Fact]
    public void CryoOccupant_AndAnEmptyBattery_ItFliesOn()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(20000, 0, 0));
        Cryo(w).V["IsUnderControl"] = true;
        d.Boot(); w.Tick("wroc"); d.Charge(Prog.TestDoomCharge / 2);
        var arms = Arms(d);
        d.Run(60, Hears(b, d));
        Assert.Equal("Home", d.State);
        Assert.Equal(0, arms[0]);
    }

    [Fact]
    public void SomebodyLiesDownInTheCryo_DuringTheCountdown_ItStops()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(5000, 0, 0)); var cryo = Cryo(w);
        d.Boot(); w.Tick("wroc"); d.GyrosWork(false);
        bool counted = false; int after = 0;
        d.Run(40, Hears(b, d, i =>
        {
            if (counted && ++after > 0) Quiet(d);   // from the very next run
            if (!counted && d.Warhead.Get<bool>("IsCountingDown")) { counted = true; cryo.V["IsUnderControl"] = true; w.Tick(); }
        }));
        Assert.True(counted);
        Assert.Equal("Idle", d.State);
    }

    [Fact]
    public void Warhead_NeverArms_SomebodyNear_OnEntryRun()
    {
        foreach (string state in new[] { "Home", "Fight" })
            for (int lag = 0; lag < 6; lag++)
            {
                var w = new World(); var d = state == "Home" ? Free(w) : Fighting(w); var b = new Base(w, new Vector3D(20000, 0, 0));
                if (state == "Home") w.Tick("wroc");
                d.Beside(Rel.FactionShare);
                d.Run(3 + lag * World.Dt, Hears(b, d));
                Assert.Equal(state, d.State);
                var arms = Arms(d);
                d.GyrosWork(false);
                d.Run(15, Hears(b, d));
                Assert.Equal(0, arms[0]);
                Assert.Equal("Idle", d.State);
            }
    }

    [Fact]
    public void Warhead_NeverArms_SeatedOnEntryRun()
    {
        // He sits down before each of the steps around the failure: whatever is armed after that is wrong.
        int before = 0;
        for (int lag = 0; lag < 30; lag++)
        {
            var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(20000, 0, 0));
            w.Tick("wroc"); d.Run(5, Hears(b, d));
            var arms = Arms(d);
            d.GyrosWork(false);
            int then = 0;
            d.Run(8, Hears(b, d, i => { if (i == lag) { d.Sit(); then = arms[0]; before += then; } }));
            Assert.Equal(then, arms[0]);
            Assert.Equal("Idle", d.State);
            Quiet(d);
        }
        Assert.True(before > 0, "it never came to arming at all: the steps miss the moment");
    }

    // Automatic all the way, far from a base that is heard: only the person holds it back.
    static void CannotReturn(Action<World, Drone> who, bool arms)
    {
        foreach (string state in new[] { "Home", "Fight" }) foreach (bool power in new[] { true, false })
        {
            var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(20000, 0, 0));
            d.Boot(); d.Run(2);
            if (state == "Home") w.Tick("wroc"); else { w.Tick("atak"); d.Enemy(11); }
            d.Run(3, Hears(b, d));
            Assert.Equal(state, d.State);
            Action<int> there = i => { if (who != null) who(w, d); };
            d.Run(3, Hears(b, d, there));
            Assert.Equal(state, d.State);           // people change nothing of the flight
            var n = Arms(d);
            if (power) d.Charge(Prog.TestDoomCharge / 2); else d.GyrosWork(false);
            d.Run(60, Hears(b, d, there));
            Assert.Equal(arms, n[0] > 0);
            Assert.Equal(arms, d.Warhead.Count("Detonate") > 0);
            if (!arms && !power) { Assert.Equal("Idle", d.State); Assert.Equal("gyro zniszczone, zabierz mnie", d.F<string>("_why")); }
            Assert.False(d.F<bool>("_hold"));
        }
    }

    [Fact] public void Seated_Auto_CannotReturn_NeverArms() { CannotReturn((w, d) => d.Sit(), false); }
    [Fact] public void SensorSeesSomebody_CannotReturn_NeverArms() { CannotReturn((w, d) => d.Beside(Rel.FactionShare), false); }
    [Fact] public void Cryo_Occupied_NeverArms() { CannotReturn((w, d) => { if (!w.Blocks.Any(x => x.O is IMyCryoChamber)) { Cryo(w); w.Tick("odswiez"); } w.Blocks.First(x => x.O is IMyCryoChamber).V["IsUnderControl"] = true; }, false); }
    [Fact] public void NobodyAnywhere_CannotReturn_Arms() { CannotReturn(null, true); }

    // The pilot orders wroc with 2 % of battery, and leaves the seat.
    static void LowRide(string mode, bool recompile = false, bool stopped = false)
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(20000, 0, 0)); var cryo = Cryo(w);
        if (mode == "no sensor") w.Destroy(d.Sensor);
        d.Boot(); d.Run(2); d.Sit(); if (stopped) w.Tick("stop"); d.Run(2); d.Charge(0.02);
        w.Tick("wroc");
        d.Run(10, Hears(b, d));
        var arms = Arms(d);
        d.Sit(false);
        Action<int> sees = i =>
        {
            if (mode == "seen") d.Beside(Rel.Owner);
            if (mode == "cryo") d.Sensor.V["Seen"] = new List<MyDetectedEntityInfo> { World.Seen(World.Matrix(cryo).Translation, Rel.Owner) };
            Assert.Equal("Home", d.State);
        };
        d.Run(100, Hears(b, d, sees));
        if (recompile) { d.Boot(d.Storage); d.Run(20, Hears(b, d, sees)); }
        Assert.Equal(0, arms[0]);
        // Without power the gyros stop too: still the battery, and still no reason to blow up.
        foreach (var g in d.Gyros) g.V["IsWorking"] = false;
        d.Run(20, Hears(b, d));
        Assert.Equal(0, arms[0]);
    }

    [Fact] public void RideLowBattery_PilotLeavesTheSeat_NoSensor() { LowRide("no sensor"); }
    [Fact] public void RideLowBattery_PilotLiesDownInTheCryo() { LowRide("cryo"); }
    [Fact] public void RideLowBattery_PilotSeenByTheSensor() { LowRide("seen"); }
    [Fact] public void RideLowBattery_PilotGone_AndARecompile() { LowRide("no sensor", true); }

    [Fact] public void RideLowBattery_FromManual() { LowRide("no sensor", false, true); }

    [Fact]
    public void Ride_LowBattery_GyrosBrownOutForAMoment_ItGoesOn()
    {
        var w = new World(); var d = Free(w); var b = new Base(w, new Vector3D(20000, 0, 0));
        d.Sit(); d.Charge(0.02); w.Tick("wroc"); d.Run(20, Hears(b, d));
        foreach (var g in d.Gyros) g.V["IsWorking"] = false;
        d.Run(1.5, Hears(b, d));
        foreach (var g in d.Gyros) g.V["IsWorking"] = true;
        d.Run(5, Hears(b, d));
        Assert.Equal("Home", d.State);
    }

    [Fact]
    public void GyrosDie_InTheLane_WithPilot_ItBacksOutBeforeItLetsGo()
    {
        foreach (bool early in new[] { false, true })
        {
            var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
            b.Solid();
            w.Pos = new Vector3D(400, 0, 0);
            if (early) d.Sit();
            d.Boot(); w.Tick("wroc");
            bool died = false;
            Tests8.Fly(w, d, b, 200, 4000, i =>
            {
                if (!died && d.State == "Dock" && d.Tip.X < 15) { died = true; d.Sit(); d.GyrosWork(false); }
                Assert.False(TestsShip.Overlaps(w, b));
                if (d.State == "Idle") Assert.True(d.Tip.X > 20, "let go " + d.Tip.X.ToString("0.0") + " m before the port");
            });
            Assert.True(died);
            Assert.Equal("Idle", d.State);
            Assert.True(w.Vel.Length() < 0.1);
            Quiet(d);
        }
    }

    // ---- seen at once, and only this ship

    [Fact]
    public void SeatsOfTheBase_AreNotOfThisShip()
    {
        Base b; var w = new World(); var d = new Drone(w); b = new Base(w, new Vector3D(1000, 0, 0));
        w.Add<IMyCockpit>("Base Cockpit", "CubeGrid", b.Grid.O, "IsUnderControl", true);
        w.Add<IMyCryoChamber>("Base Cryo", "CubeGrid", b.Grid.O, "IsUnderControl", true);
        w.Add<IMyLargeGatlingTurret>("Base Turret", "CubeGrid", b.Grid.O, "IsUnderControl", true);
        d.SitIn(b.Port); d.Boot(); d.Run(3);
        Assert.False(d.Prog.TestSeated());
        Assert.False(d.Prog.TestAnybody());
        d.Enemy(11); d.Run(30, Hears(b, d));
        Assert.Equal("Fight", d.State);
    }

    [Fact]
    public void ASensorShotOff_SaysNothingOfThisShip()
    {
        var w = new World(); var d = Free(w);
        d.Beside(Rel.Owner);
        Assert.True(d.Prog.TestAnybody());
        d.Sensor.V["CubeGrid"] = w.NewGrid("Wreck", () => MatrixD.Identity, true).O;
        Assert.False(d.Prog.TestAnybody());
    }

    // ---- odswiez

    [Theory]
    [InlineData("odswiez")]
    [InlineData(" Odśwież ")]
    public void Odswiez_FindsANewSensor_KeepsState(string command)
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(5000, 0, 0));
        w.Destroy(d.Sensor);
        d.Boot();
        w.Tick("wroc"); d.Run(20, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal("Home", d.State);
        double mass = d.F<double>("_mass"); var ball = d.F<Vector3D>("_ball"); string why = d.F<string>("_homeWhy");
        var z = w.Add<IMySensorBlock>("New Sensor", "Position", new Vector3I(-1, 0, 1));
        double v = w.Vel.Length(); var nose = w.W.Down;
        w.Tick(command);
        Assert.Equal("Bloki odswiezone", d.F<string>("_why"));
        Assert.Equal("Home", d.State);
        Assert.Equal(why, d.F<string>("_homeWhy"));
        Assert.Equal(mass, d.F<double>("_mass"));
        Assert.Equal(ball, d.F<Vector3D>("_ball"));
        Assert.True(d.F<bool>("_ballKnown"));
        Assert.Equal(50f, z.Get<float>("FrontExtend"));
        foreach (var t in d.Gyros) Assert.True(t.Get<bool>("GyroOverride"));
        Assert.True(d.Thrusters.Any(t => t.Get<float>("ThrustOverridePercentage") > 0));
        d.Run(3, i => { if (i % 6 == 0) b.Answer(d); });
        Assert.Equal("Home", d.State);
        Assert.True(Math.Abs(w.Vel.Length() - v) < 40 && Vector3D.Dot(nose, w.W.Down) > 0.99, "the flight broke off");
        Assert.InRange(d.F<double>("_hitT"), -1e10, -1e8);              // new blocks are no damage
        // It is asked from now on.
        Assert.False(d.Prog.TestAnybody());
        z.V["Seen"] = new List<MyDetectedEntityInfo> { World.Seen(w.Pos + 10, Rel.Owner) };
        Assert.True(d.Prog.TestAnybody());
    }

    [Fact]
    public void InThePort_TheFullestBatteryStaysOnAuto()
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        var c = w.Add<IMyBatteryBlock>("Full Battery", "Position", new Vector3I(0, 1, 2), "MaxStoredPower", 3f, "CurrentStoredPower", 3f);
        d.Charge(0.5);
        w.Tick("odswiez"); d.Run(2);
        Assert.Equal("Docked", d.State);
        Assert.Equal(ChargeMode.Auto, c.Get<ChargeMode>("ChargeMode"));
        int auto = 0;
        foreach (var x in d.Batteries) if (x.Get<ChargeMode>("ChargeMode") == ChargeMode.Auto) auto++;
        Assert.Equal(0, auto);
    }

    [Fact]
    public void Odswiez_InThePort_NewBlocksArePutToRest()
    {
        Base b; var w = new World(); var d = InPort(w, out b);
        var t = w.Add<IMyThrust>("New Thruster", "Position", new Vector3I(0, 2, 2), "MaxThrust", Drone.Ion, "BlockDefinition", World.Def("Thrust", "LargeBlockSmallModularThruster"));
        var c = w.Add<IMyBatteryBlock>("New Battery", "Position", new Vector3I(0, 1, 2), "MaxStoredPower", 3f, "CurrentStoredPower", 3f);
        w.Tick("odswiez"); d.Run(2);
        Assert.Equal("Docked", d.State);
        Assert.True(d.Prog.TestAttached);
        Assert.False(t.Get<bool>("Enabled"));
        Assert.Equal(ChargeMode.Recharge, c.Get<ChargeMode>("ChargeMode"));
        Assert.Equal(b.PortId, d.F<long>("_seatPort"));
        Assert.Null(d.Prog.TestNotReady());
    }

    [Fact]
    public void Odswiez_WithPilotFlying_TouchesNoControls()
    {
        var w = new World(); var d = Free(w);
        Take(w, d); d.Run(3);
        d.Thrusters[0].V["ThrustOverridePercentage"] = 0.5f; d.H2Thruster.V["Enabled"] = true; w.Dampeners = false;
        int autopilot = d.Rc.Count("SetAutoPilotEnabled");
        w.Tick("odswiez"); d.Run(3);
        Assert.Equal("Idle", d.State);
        Assert.Equal(0.5f, d.Thrusters[0].Get<float>("ThrustOverridePercentage"));
        Assert.True(d.H2Thruster.Get<bool>("Enabled"));
        Assert.False(w.Dampeners);
        Assert.Equal(autopilot, d.Rc.Count("SetAutoPilotEnabled"));
    }

    [Fact]
    public void PilotGone_InSpace_AttacksWhatItSees_ButDoesNotGoHome()
    {
        var w = new World(); var d = Free(w);
        Take(w, d); d.Run(3);
        w.Vel = new Vector3D(30, 0, 0); w.Dampeners = false;      // he jumped out of a drifting ship
        d.Sit(false);
        d.Run(Prog.TestPilotGoneSec + 60);
        Assert.Equal("Idle", d.State);
        Assert.True(w.Vel.Length() < 0.1);
        Assert.True(d.Off.Get<bool>("Enabled"));
        d.Enemy(11); d.Run(Prog.TestLaunchSec + 3);
        Assert.Equal("Fight", d.State);
    }

    [Fact]
    public void Docked_WithPilot_ComingAndGoingByHand()
    {
        // He undocks and docks by hand: the script lets the ship go and takes her in, nothing else.
        Base b; var w = new World(); var d = InPort(w, out b);
        Take(w, d); d.Run(2);
        ((IMyShipConnector)d.Con.O).Disconnect();
        d.Run(1);
        Assert.Equal("Idle", d.State);
        Released(w, d);
        d.SitIn(b.Port); d.Run(1);
        Assert.Equal("Docked", d.State);
    }
}
