using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>Power: the hydrogen engine as the last source, the generator that fills the hydrogen tank from ice.</summary>
public class TestsPower
{
    // The ship with the power blocks of the blueprint: the engine, one reactor (the second changes nothing here), both tanks, the generator and a box.
    class Rig
    {
        public readonly World W = new World();
        public readonly Drone D;
        public readonly P Engine, Reactor, H2, O2, Gen, Box;
        public readonly Cargo Hold;

        public Rig(bool fitted = true)
        {
            D = new Drone(W);
            Box = W.Add<IMyCargoContainer>("Cargo", "Position", new Vector3I(0, -2, 0));
            Hold = W.GiveCargo(Box, 15)[0];
            if (!fitted) return;
            Engine = W.Add<IMyPowerProducer>("Hydrogen Engine", "Position", new Vector3I(0, -1, -1), "BlockDefinition", World.Def("HydrogenEngine", "LargeHydrogenEngine"), "Enabled", false);
            Reactor = W.Add<IMyReactor>("Small Reactor", "Position", new Vector3I(0, -2, -1), "MaxOutput", 15f, "CurrentOutput", 0f);
            H2 = W.Add<IMyGasTank>("Hydrogen Tank", "Position", new Vector3I(0, -3, -1), "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTankSmall"), "FilledRatio", 0.5);
            O2 = W.Add<IMyGasTank>("Oxygen Tank", "Position", new Vector3I(0, -3, 0), "BlockDefinition", World.Def("OxygenTank", ""), "FilledRatio", 0.25);
            Gen = W.Add<IMyGasGenerator>("O2/H2 Generator", "Position", new Vector3I(0, -1, 0), "Enabled", false);
        }

        public void Boot(double charge = 1) { D.Charge(charge); D.Boot(); D.Run(2); }
        public void At(double charge) { D.Charge(charge); D.Run(2); }
        /// <summary>No uranium: the game says such a reactor does not work.</summary>
        public void ReactorEmpty() { Reactor.V["IsWorking"] = false; }
        public bool On { get { return Engine.Get<bool>("Enabled"); } }
        public int Switched(P b) { return b.Log.Count(n => n == "Enabled"); }
    }

    [Fact]
    public void EngineStarts_Below20_ReactorsEmpty()
    {
        var r = new Rig();
        r.ReactorEmpty();
        r.Boot(0.5);
        Assert.False(r.On);
        r.At(0.19);
        Assert.True(r.On);
        Assert.True(r.D.F<bool>("_engOn"));
        Assert.False(r.D.F<bool>("_engDead"));
        Assert.False(r.D.F<bool>("_reacOn"));
        Assert.Contains("Silnik H2: PRACUJE", r.D.Panel);

        // Reactors that work but give all they have do not cover the draw either.
        var full = new Rig();
        full.Reactor.V["CurrentOutput"] = 15f;
        full.Boot(0.19);
        Assert.True(full.On);
        Assert.True(full.D.F<bool>("_reacOn"));
    }

    [Fact]
    public void EngineStaysOff_ReactorsCover()
    {
        var r = new Rig();
        r.Reactor.V["CurrentOutput"] = 5f;
        r.Engine.V["Enabled"] = true;              // as the blueprint left it
        r.Boot(0.1);
        Assert.False(r.On);
        Assert.False(r.D.F<bool>("_engOn"));
        Assert.True(r.D.F<bool>("_reacOn"));
        Assert.Contains("Silnik H2: wyl", r.D.Panel);

        // "Ignore": that engine is the player's.
        var own = new Rig();
        own.Engine.V["CustomName"] = "Hydrogen Engine Ignore";
        own.Engine.V["Enabled"] = true;
        own.Boot(0.9);
        Assert.True(own.On);
        Assert.Equal(0, own.Switched(own.Engine));
    }

    [Fact]
    public void EngineStops_Above40()
    {
        var r = new Rig();
        r.ReactorEmpty();
        r.Boot(0.1);
        Assert.True(r.On);
        r.At(0.39);
        Assert.True(r.On);
        r.At(0.42);
        Assert.False(r.On);
        Assert.False(r.D.F<bool>("_engOn"));
    }

    [Fact]
    public void Hysteresis_NoFlapBetween20And40()
    {
        var r = new Rig();
        r.ReactorEmpty();
        r.Boot(0.5);
        for (int i = 0; i < 10; i++) r.At(i % 2 == 0 ? 0.21 : 0.39);
        Assert.False(r.On);
        Assert.Equal(0, r.Switched(r.Engine));
        r.At(0.19);
        for (int i = 0; i < 10; i++) r.At(i % 2 == 0 ? 0.39 : 0.21);
        Assert.True(r.On);
        Assert.Equal(1, r.Switched(r.Engine));
    }

    [Fact]
    public void EngineDead_EmptyTankNoIce_OneAlarmNoFlap()
    {
        var r = new Rig();
        r.ReactorEmpty();
        r.H2.V["FilledRatio"] = 0.0;
        r.Boot(0.5);
        r.D.Charge(0.1);
        // Something else switches the engine off again and again.
        r.D.Run(60, i => r.Engine.V["Enabled"] = false);
        Assert.InRange(r.Switched(r.Engine), 1, 6);
        Assert.True(r.D.F<bool>("_engDead"));
        Assert.Contains("Silnik H2: NIEDOSTEPNY", r.D.Panel);
        Assert.Equal(2, r.D.Panel.Split(new[] { "BRAK ZASILANIA: silnik H2 niedostepny" }, System.StringSplitOptions.None).Length);

        // A broken engine is as good as none, whatever the tank holds.
        var broken = new Rig();
        broken.ReactorEmpty();
        broken.Engine.V["IsFunctional"] = false;
        broken.Boot(0.1);
        Assert.True(broken.D.F<bool>("_engDead"));
        Assert.Equal(0, broken.Switched(broken.Engine));

        // Ice is enough with an empty tank: the generator will fill it.
        var iced = new Rig();
        iced.ReactorEmpty();
        iced.H2.V["FilledRatio"] = 0.0;
        iced.Hold.Add("Ore", "Ice", 50);
        iced.Boot(0.1);
        Assert.True(iced.On);
        Assert.False(iced.D.F<bool>("_engDead"));
    }

    [Fact]
    public void Generator_RunsBelow90WithIce_StopsWithout()
    {
        var r = new Rig();
        r.Hold.Add("Ore", "Ice", 100);
        r.Hold.Add("Ingot", "Uranium", 3);
        r.Boot();
        Assert.True(r.Gen.Get<bool>("Enabled"));
        Assert.Equal(100, r.D.F<double>("_ice"), 3);
        Assert.Equal(3, r.D.F<double>("_uran"), 3);
        Assert.Equal(0.5, r.D.F<double>("_h2"), 3);
        Assert.Equal(0.25, r.D.F<double>("_o2"), 3);
        r.H2.V["FilledRatio"] = 0.95; r.D.Run(2);
        Assert.False(r.Gen.Get<bool>("Enabled"));
        r.H2.V["FilledRatio"] = 0.5; r.D.Run(2);
        Assert.True(r.Gen.Get<bool>("Enabled"));
        r.Hold.Items.RemoveAll(i => i.Type.SubtypeId == "Ice"); r.D.Run(10);
        Assert.False(r.Gen.Get<bool>("Enabled"));
        Assert.Equal(0, r.D.F<double>("_ice"), 3);
        Assert.Equal(4, r.Switched(r.Gen));        // written only when it has to change
    }

    [Fact]
    public void Docked_EngineNeverStarts()
    {
        var r = new Rig();
        var b = new Base(r.W, new Vector3D(-101.25, 0, 0));
        r.ReactorEmpty();
        r.Engine.V["Enabled"] = true;
        r.D.SitIn(b.Port);
        r.Boot(0.05);
        Assert.Equal("Docked", r.D.State);
        Assert.False(r.On);
        r.D.Run(20);
        Assert.False(r.On);
        Assert.False(r.D.F<bool>("_engOn"));
        Assert.False(r.D.F<bool>("_engDead"));
        Assert.Equal(1, r.Switched(r.Engine));
    }

    [Fact]
    public void NoEngineOnShip_NoException()
    {
        var r = new Rig(false);
        var wind = r.W.Add<IMyPowerProducer>("Wind Turbine", "Position", new Vector3I(0, -1, 0), "BlockDefinition", World.Def("WindTurbine", "LargeBlockWindTurbine"));
        r.Boot(0.1);
        r.D.Run(20);
        Assert.True(r.D.F<bool>("_engDead"));
        Assert.Equal(-1, r.D.F<double>("_h2"));
        Assert.Equal(-1, r.D.F<double>("_o2"));
        Assert.Equal(0, r.Switched(wind));
        Assert.Contains("BRAK ZASILANIA", r.D.Panel);
        r.At(0.9);
        Assert.False(r.D.F<bool>("_engDead"));
    }

    [Fact]
    public void Generator_AndEngineDead_IgnoreAGrainOfIce()
    {
        var r = new Rig();
        r.ReactorEmpty();
        r.H2.V["FilledRatio"] = 0.0;
        r.Hold.Add("Ore", "Ice", 0.5);
        r.Boot(0.1);
        Assert.False(r.Gen.Get<bool>("Enabled"));
        Assert.True(r.D.F<bool>("_engDead"));
        r.Hold.Add("Ore", "Ice", 1);
        r.D.Run(2);
        Assert.True(r.Gen.Get<bool>("Enabled"));
        Assert.False(r.D.F<bool>("_engDead"));
    }

    [Fact]
    public void Docked_GeneratorOn_BelowFill_WithoutIce()
    {
        var r = new Rig();
        var b = new Base(r.W, new Vector3D(-101.25, 0, 0));
        r.D.SitIn(b.Port);
        r.Boot();
        Assert.Equal("Docked", r.D.State);
        Assert.True(r.Gen.Get<bool>("Enabled"));          // draws ice through the port
        r.H2.V["FilledRatio"] = 0.95; r.D.Run(4);
        Assert.False(r.Gen.Get<bool>("Enabled"));
        r.H2.V["FilledRatio"] = 0.5; r.D.Run(4);
        Assert.True(r.Gen.Get<bool>("Enabled"));
        // Let go: without ice it stands again.
        World.Lock(r.D.Con, null);
        b.Port.V["Near"] = null; b.Port.V["Locked"] = false;
        r.D.Run(4);
        Assert.False(r.Gen.Get<bool>("Enabled"));
    }

    [Fact]
    public void Recompile_BetweenThresholds_RunningEngineStaysOn()
    {
        var r = new Rig();
        r.ReactorEmpty();
        r.Engine.V["Enabled"] = true;
        r.Boot(0.3);
        Assert.True(r.On);
        Assert.True(r.D.F<bool>("_engOn"));
        r.At(0.42);
        Assert.False(r.On);
        // Only at the first look: an engine somebody switches on later is not taken over.
        r.Engine.V["Enabled"] = true;
        r.At(0.3);
        Assert.False(r.On);

        // One that stood stays off.
        var still = new Rig();
        still.ReactorEmpty();
        still.Boot(0.3);
        Assert.False(still.On);
    }
}
