using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game.GUI.TextPanel;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;
using Rel = VRage.Game.MyRelationsBetweenPlayerAndBlock;

/// <summary>What the review of the two modes found: somebody aboard whom nothing sees any more, the side that brakes lost, blocks that come back welded.</summary>
public class TestsAboard
{
    readonly World w = new World();
    readonly Drone d;
    int _arms;

    public TestsAboard()
    {
        d = new Drone(w);
        d.Warhead.F["set_IsArmed"] = a => { d.Warhead.V["IsArmed"] = a[0]; if ((bool)a[0]) _arms++; return null; };
    }

    static Action<int> Hears(Base b, Drone d, Action<int> then = null) { return i => { if (i % 6 == 0) b.Answer(d); if (then != null) then(i); }; }

    void Blind(string how)
    {
        if (how == "destroyed") w.Destroy(d.Sensor);
        else if (how == "damaged") d.Sensor.V["IsFunctional"] = false;
        else if (how == "off") d.Sensor.V["Enabled"] = false;
        else if (how == "no power") d.Sensor.V["IsWorking"] = false;
        else d.Sensor.V["CustomName"] = "Sensor Ignore";
    }

    void Fail(bool power) { if (power) d.Charge(Prog.TestDoomCharge / 2); else d.GyrosWork(false); }

    void Safe() { Assert.Equal(0, _arms); Assert.Equal(0, d.Warhead.Count("Detonate")); Assert.Equal(0, d.Warhead.Count("StartCountdown")); }

    // ---- C1: he stands up inside the hull and no sensor works

    public static IEnumerable<object[]> Cases()
    {
        foreach (string sensor in new[] { "destroyed", "damaged", "off", "Ignore", "no power" }) foreach (bool power in new[] { true, false }) foreach (bool wroc in new[] { true, false })
            yield return new object[] { sensor, power, wroc };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void StandsUp_NoSensor_NeverArms(string sensor, bool power, bool wroc)
    {
        var b = new Base(w, new Vector3D(20000, 0, 0));
        if (sensor == "Ignore") Blind(sensor);
        d.Boot(); d.Run(2, Hears(b, d)); d.Sit(); d.Run(2, Hears(b, d));
        if (wroc) w.Tick("wroc"); else d.Enemy(11);
        d.Run(10, Hears(b, d));
        Assert.Equal(wroc ? "Home" : "Fight", d.State);
        Blind(sensor);
        if (power) Fail(true);
        d.Run(20, Hears(b, d));
        d.Sit(false);
        d.Run(5, Hears(b, d));
        Assert.False(d.Prog.TestAnybody());
        if (!power) Fail(false);
        d.Run(40, Hears(b, d));
        Safe();
    }

    [Fact]
    public void StandsUp_WhenTheGyrosAreDeadAlready_NeverArms()
    {
        var b = new Base(w, new Vector3D(20000, 0, 0));
        d.Boot(); d.Sit(); w.Tick("wroc"); Blind("destroyed"); d.Run(10, Hears(b, d));
        Fail(false); d.Run(1.5, Hears(b, d));
        d.Sit(false); d.Run(40, Hears(b, d));
        Safe();
        Assert.Equal("Idle", d.State);
        Assert.Equal("gyro zniszczone, zabierz mnie", d.F<string>("_why"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StandsUp_BeforeTheFlight_NeverArms(bool stopped)
    {
        // He has been there while she stood in space: by the time she flies off nothing sees him.
        var b = new Base(w, new Vector3D(20000, 0, 0));
        Blind("destroyed");
        d.Boot(); d.Sit(); d.Run(3); if (stopped) w.Tick("stop"); d.Run(3); d.Sit(false);
        d.Run(stopped ? Prog.TestPilotGoneSec + 5 : 5, Hears(b, d));
        w.Tick("wroc"); d.Run(5, Hears(b, d));
        Assert.Equal("Home", d.State);
        Fail(false); d.Run(30, Hears(b, d));
        Safe();
    }

    [Fact]
    public void Manned_SurvivesRecompileInFlight()
    {
        foreach (bool power in new[] { true, false })
        {
            var t = new TestsAboard(); var b = new Base(t.w, new Vector3D(20000, 0, 0));
            t.Blind("destroyed");
            t.d.Boot(); t.d.Sit(); t.w.Tick("wroc"); t.d.Run(5, Hears(b, t.d)); t.d.Sit(false); t.d.Run(2, Hears(b, t.d));
            t.d.Boot(t.d.Storage); t.d.Run(5, Hears(b, t.d));
            Assert.Equal("Home", t.d.State);
            t.Fail(power); t.d.Run(30, Hears(b, t.d));
            t.Safe();
        }
    }

    [Fact]
    public void Manned_ClearedAfterDockingEmpty_NotWithSomebodyAboard()
    {
        foreach (bool empty in new[] { true, false })
        {
            var t = new TestsAboard(); var w = t.w; var d = t.d; var near = new Base(w, new Vector3D(1000, 0, 0));
            d.Boot(); d.Sit(); w.Tick("wroc"); d.Run(5);
            d.SitIn(near.Port); if (empty) d.Sit(false); d.Run(5);
            Assert.Equal("Docked", d.State);
            World.Lock(d.Con, null); d.Sit(false); t.Blind("destroyed"); w.Pos = new Vector3D(0, 0, 0);
            var b = new Base(w, new Vector3D(20000, 0, 0));
            d.Run(3, Hears(b, d)); w.Tick("wroc"); d.Run(5, Hears(b, d));
            Assert.Equal("Home", d.State);
            t.Fail(false); d.Run(30, Hears(b, d));
            Assert.Equal(empty, t._arms > 0);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NobodyEverAboard_NoSensor_StillArms(bool power)
    {
        var b = new Base(w, new Vector3D(20000, 0, 0));
        Blind("destroyed");
        d.Boot(); w.Tick("wroc"); d.Run(10, Hears(b, d));
        Fail(power); d.Run(30, Hears(b, d));
        Assert.True(_arms > 0);
        Assert.True(d.Warhead.Count("Detonate") > 0);
    }

    [Theory]
    [InlineData("destroyed")]
    [InlineData("damaged")]
    [InlineData("off")]
    [InlineData("no power")]
    [InlineData("Ignore")]
    public void SensorWarning_IsLive_OnThePanelAndInTheCockpit(string how)
    {
        Func<string> missing = () => d.Panel.Split('\n').FirstOrDefault(x => x.StartsWith("Brak: ")) ?? "";
        Func<List<MySprite>> energy = () => w.Screen(d.Pit, 1).Get<List<MySprite>>("Sprites");
        d.Boot(); d.Sit(); d.Run(5);
        Assert.DoesNotContain("sensor", missing());
        Assert.Contains(energy(), s => s.Data == "ENERGIA");
        Blind(how); d.Run(5);
        Assert.Contains("sensor", missing());
        Assert.Contains(energy(), s => s.Data == "BEZ CZUJNIKA");
        Assert.Contains(energy(), s => s.Data == "SquareSimple" && s.Color == d.F<Color>("CYellow"));
        if (how != "off") return;
        d.Sensor.V["Enabled"] = true; d.Run(5);
        Assert.DoesNotContain("sensor", missing());
    }

    // ---- I1: the side that brakes is lost

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LostBrakes_SomebodyAboard_SheStopsAndCallsForHelp(bool seated)
    {
        var b = new Base(w, new Vector3D(20000, 0, 0)); var r = new Radio(w, d, b) { Everywhere = true };
        d.Boot(); d.Run(62); d.Sit(seated); w.Tick("wroc"); d.Run(20, Hears(b, d));
        Assert.True(w.Vel.Length() > 50);
        foreach (var t in d.Thrusters.Where(t => Vector3D.Dot(World.Matrix(t).Backward, Vector3D.Normalize(-w.Vel)) > 0.7)) { t.V["IsFunctional"] = false; w.Slim(t).V["CurrentDamage"] = 5000f; }
        int calls = r.Said("NAPRAWA").Count;
        d.Run(180, Hears(b, d));
        Safe();
        Assert.True(w.Vel.Length() < 1, "it drifts: " + w.Vel.Length());
        Assert.Equal("Doomed", d.State);
        Assert.True(r.Said("NAPRAWA").Count > calls);
        Assert.Contains("CZEKA NA RATUNEK", d.Panel);
        if (!seated) return;
        Assert.Contains(w.Screen(d.Pit, 0).Get<List<MySprite>>("Sprites"), s => s.Data == "AUTO: CZEKA NA RATUNEK");
        // Then the gyros as well, and he has stood up where nothing sees him.
        Blind("destroyed"); d.Sit(false); d.Run(3, Hears(b, d));
        d.GyrosWork(false); d.Run(30, Hears(b, d));
        Safe();
    }

    // ---- I2: blocks broken when they are switched off

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BrokenAiBlock_Stop_ThenWelded_StaysOff(bool offensive)
    {
        d.Boot(); d.Run(2); d.Sit(); d.Enemy(11); d.Run(10);
        Assert.Equal("Fight", d.State);
        var p = offensive ? d.Off : d.Move;
        p.V["IsFunctional"] = false; w.Tick("stop"); d.Run(5);
        p.V["IsFunctional"] = true; d.Run(30);
        Assert.True(d.F<bool>("_hold"));
        Assert.False(p.Get<bool>("Enabled"));
    }

    [Fact]
    public void BrokenCannonAndWarhead_AreSwitchedOffToo()
    {
        d.Boot(); d.Run(2); d.Enemy(11); d.Run(10);
        Assert.True(d.Gun.Get<bool>("Enabled"));
        d.Gun.V["IsFunctional"] = false; d.Enemy(null); w.Tick("wroc"); d.Run(2);
        d.Gun.V["IsFunctional"] = true;
        Assert.False(d.Gun.Get<bool>("Enabled"));
        d.Warhead.V["IsArmed"] = d.Warhead.V["IsCountingDown"] = true; d.Warhead.V["IsFunctional"] = false;
        d.Run(2);
        Assert.False(d.Warhead.Get<bool>("IsArmed"));
        Assert.False(d.Warhead.Get<bool>("IsCountingDown"));
    }

    // ---- the minors

    [Fact]
    public void Atak_InDocking_BacksOutFirst()
    {
        var b = new Base(w, new Vector3D(-101.25, 0, 0)); b.Solid(); w.Pos = new Vector3D(400, 0, 0);
        d.Boot(); w.Tick("wroc");
        bool told = false; double from = 0;
        for (int i = 0; i < 8000 && d.State != "Fight"; i++)
        {
            if (i % 6 == 0) b.Answer(d);
            w.Tick();
            Assert.False(TestsShip.Overlaps(w, b));
            if (!told && d.State == "Dock" && d.Tip.X < 8) { told = true; w.Tick("atak"); Assert.Equal("Dock", d.State); }
            else if (told && d.State == "Dock") from = d.Tip.X;
        }
        Assert.True(told);
        Assert.Equal("Fight", d.State);
        Assert.True(from > 20, "it fights " + from + " m before the port");
        Assert.Equal("", d.F<string>("_why"));
        // Nobody to fight: it comes back and docks, the old order is over.
        Tests8.Fly(w, d, b, Prog.TestAttackSec + 300, 4000, i => { });
        Assert.Equal("Docked", d.State);
    }

    [Fact]
    public void Atak_ThenNoEnemy_AFailedApproach_DoesNotAttackAgain()
    {
        var b = new Base(w, new Vector3D(-101.25, 0, 0)); b.Solid(); w.Pos = new Vector3D(400, 0, 0);
        d.Boot(); w.Tick("atak");
        bool broke = false;
        for (int i = 0; i < 8000 && !(broke && d.State != "Dock"); i++)
        {
            if (d.State == "Dock" && d.Tip.X < 15) broke = true;
            if (i % 6 == 0) b.Answer(d, !broke);
            w.Tick();
        }
        Assert.True(broke);
        Assert.Equal("Home", d.State);
    }

    [Fact]
    public void Atak_WhileItLeaves_TheLaneIsFinishedFirst()
    {
        var b = new Base(w, new Vector3D(-101.25, 0, 0)); b.Solid(); d.SitIn(b.Port);
        d.Boot(); d.Run(3); w.Tick("atak");
        int n = 0;
        for (int i = 0; i < 4000 && d.State != "Fight"; i++)
        {
            if (i % 6 == 0) b.Answer(d);
            w.Tick();
            if (d.State == "Leave" && ++n == 40) { w.Tick("atak"); Assert.Equal("Leave", d.State); }
        }
        Assert.True(n > 40);
        Assert.Equal("Fight", d.State);
        Assert.True(d.Tip.X > 20);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Atak_Refused_StaysManual(bool port)
    {
        if (port) d.SitIn(new Base(w, new Vector3D(1000, 0, 0)).Port);
        d.Boot(); d.Run(3); d.Sit(); w.Tick("stop");
        if (port) d.Charge(Prog.TestHomeCharge); else d.GyrosWork(false);
        d.Run(3);
        w.Tick("atak");
        Assert.True(d.F<bool>("_hold"));
        Assert.Equal(port ? "bateria sie laduje" : "gyro zniszczone", d.F<string>("_why"));
        Assert.False(d.Off.Get<bool>("Enabled"));
        d.Charge(1); d.GyrosWork(true); d.Run(3); w.Tick("atak");
        Assert.False(d.F<bool>("_hold"));
    }

    [Fact]
    public void Stop_WhileItLeaves_StandsWhereItIs()
    {
        var b = new Base(w, new Vector3D(-101.25, 0, 0)); b.Solid(); d.SitIn(b.Port);
        d.Boot(); d.Run(3); d.Sit(); w.Tick("atak");
        int n = 0;
        for (int i = 0; i < 4000 && n < 40; i++) { if (i % 6 == 0) b.Answer(d); w.Tick(); if (d.State == "Leave") n++; }
        Assert.Equal("Leave", d.State);
        double at = d.Tip.X;
        w.Tick("stop"); d.Run(30, Hears(b, d));
        Assert.Equal("Idle", d.State);
        Assert.InRange(d.Tip.X, at - 0.5, at + 10);
        Assert.True(w.Vel.Length() < 0.1);
        Assert.All(d.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
        Assert.All(d.Gyros, g => Assert.False(g.Get<bool>("GyroOverride")));
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, true)]        // stop of the version before: manual, until somebody has been seated
    [InlineData(2, false, false)]
    [InlineData(3, true, false)]       // stop with a pilot there: manual, ends by itself
    [InlineData(4, false, false)]
    public void StorageOfTheVersionBefore(int bits, bool manual, bool later)
    {
        d.Boot(Prog.TestStNo("Home") + "|9;8|555|0|0|10000|" + bits + "|20000|0|0|120@" + d.Pb.Get<long>("EntityId"));
        d.Run(5);
        Assert.Equal(manual, d.F<bool>("_hold"));
        d.Run(Prog.TestPilotGoneSec + 10);
        Assert.Equal(later, d.F<bool>("_hold"));
    }

    // ---- fix round 2

    // Lands with him in the seat and the sensor gone, he stands up in the port, she launches at an enemy by herself and breaks far from the base.
    void Launch(string sensor, bool power, bool sat)
    {
        var b = new Base(w, new Vector3D(-101.25, 0, 0)); b.Solid(); d.SitIn(b.Port);
        d.Boot(); if (sat) d.Sit();
        d.Run(5, Hears(b, d));
        Blind(sensor); d.Run(2, Hears(b, d));
        d.Sit(false); d.Run(5, Hears(b, d));
        d.Enemy(11);
        for (int i = 0; i < 6000 && d.State != "Fight"; i++) { if (i % 6 == 0) b.Answer(d); w.Tick(); }
        Assert.Equal("Fight", d.State);
        w.Pos += new Vector3D(1500, 0, 0); d.Run(3, Hears(b, d));
        Fail(power); d.Run(30, Hears(b, d));
    }

    [Theory]
    [InlineData("destroyed", true)]
    [InlineData("destroyed", false)]
    [InlineData("no power", true)]
    [InlineData("no power", false)]
    public void StandsUp_InThePort_NoSensor_NeverArmsOnTheNextFlight(string sensor, bool power) { Launch(sensor, power, true); Safe(); }

    [Fact]
    public void NobodyEverAboard_NoSensor_LaunchedFromThePort_StillArms() { Launch("destroyed", false, false); Assert.True(_arms > 0); }

    [Fact]
    public void Manned_NoSensorInThePort_ClearedWhenItWorksAgain()
    {
        var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port);
        d.Boot(); d.Sit(); d.Run(3); Blind("damaged"); d.Sit(false); d.Run(20);
        Assert.True(d.F<bool>("_manned"));
        d.Sensor.V["IsFunctional"] = true; d.Run(3);
        Assert.False(d.F<bool>("_manned"));
    }

    // A new programmable block, or one welded back: nothing says who is aboard.
    [Theory]
    [InlineData("")]
    [InlineData("rubbish")]
    [InlineData("another block")]
    public void NoStorage_InFlight_NeverArms(string storage)
    {
        var b = new Base(w, new Vector3D(20000, 0, 0)); Blind("destroyed");
        if (storage == "another block") storage = Prog.TestStNo("Home") + "|9;8|555|0|0|10000|0|20000|0|0|120@77";
        d.Boot(storage); d.Run(3, Hears(b, d)); w.Tick("wroc"); d.Run(5, Hears(b, d));
        Assert.Equal("Home", d.State);
        Fail(false); d.Run(30, Hears(b, d));
        Safe();
    }

    [Fact]
    public void NoStorage_InThePort_IsNotManned()
    {
        var b = new Base(w, new Vector3D(1000, 0, 0)); d.SitIn(b.Port); Blind("destroyed");
        d.Boot(""); d.Run(3);
        Assert.False(d.F<bool>("_manned"));
    }

    [Fact]
    public void Manned_LostSide_LowBattery_Welded_WrocTakesHerHome()
    {
        var b = new Base(w, new Vector3D(20000, 0, 0));
        d.Boot(); d.Sit(); w.Tick("wroc"); d.Run(20, Hears(b, d));
        var lost = d.Thrusters.Where(t => Vector3D.Dot(World.Matrix(t).Backward, Vector3D.Normalize(-w.Vel)) > 0.7).ToList();
        foreach (var t in lost) t.V["IsFunctional"] = false;
        d.Run(60, Hears(b, d));
        Assert.Equal("Doomed", d.State);
        d.Charge(0.03); d.Run(5, Hears(b, d));
        foreach (var t in lost) t.V["IsFunctional"] = true;
        d.Run(10, Hears(b, d));
        Assert.Equal("Idle", d.State);
        Assert.Contains("koniec pradu, zabierz mnie", d.Panel);
        w.Tick("wroc"); d.Run(20, Hears(b, d));
        Assert.Equal("Home", d.State);
        Assert.True(w.Vel.X > 5);
        Safe();
    }
}
