using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 2: two programmable blocks with the same script, one works and one stands by.
/// ship.Pb has the lower EntityId, ship.Pb2 the higher. With BeatByData = true the channel test and the outage set "after the return" do not apply.</summary>
public partial class Roles2
{
    readonly World w = new World();
    readonly Ship ship;
    public Roles2() { ship = new Ship(w); }

    static bool Main(Program p) { return World.Fld<bool>(p, "_main"); }
    static long Id(P b) { return b.Get<long>("EntityId"); }
    string HeartTag { get { return "LF.hb." + w.Grid.Get<long>("EntityId"); } }

    void Both(out Program a, out Program b) { a = w.Boot(ship.Pb); b = w.Boot(ship.Pb2); }

    void Override() { foreach (var g in ship.Gyros) g.V["GyroOverride"] = true; }
    // The main block levels a ship too heavy to turn: it holds the gyroscopes in every run, and one that another block let go of is free at the end of that run.
    void InGravity() { w.Hover = true; w.InertiaPerKg *= 1e6; w.Grav = new VRageMath.Vector3D(0, -9.81, 0); }
    void Free() { Assert.All(ship.Gyros, g => Assert.False(g.Get<bool>("GyroOverride"))); }
    void Overridden() { Assert.All(ship.Gyros, g => Assert.True(g.Get<bool>("GyroOverride"))); }

    /// <summary>Ticks until the lower block gives its next sign of life, however it gives it.</summary>
    void ToNextBeat()
    {
        Func<string> seen = () => w.Sent.Count(s => s.Tag == HeartTag && s.From == Id(ship.Pb)) + "/" + ship.Pb.Get<string>("CustomData");
        string before = seen();
        for (int i = 0; i < 12 && seen() == before; i++) w.Tick();
        Assert.NotEqual(before, seen());
    }

    /// <summary>Seconds until p works as the main block; fails after 20 s.</summary>
    double UntilMain(Program p)
    {
        double from = w.Time;
        while (!Main(p)) { w.Tick(); Assert.True(w.Time - from < 20, "no takeover"); }
        return w.Time - from;
    }

    [Theory(DisplayName = "t2 nizszy EntityId jest glowny, wyzszy czuwa")]
    [InlineData(false)]
    [InlineData(true)]
    public void LowerIsMain(bool higherBootsFirst)
    {
        Program a, b;
        if (higherBootsFirst) { b = w.Boot(ship.Pb2); a = w.Boot(ship.Pb); }
        else Both(out a, out b);
        for (int i = 0; i < 20 * 6; i++)
        {
            w.Tick();
            Assert.True(Main(a));
            Assert.False(Main(b));
        }
        Assert.Contains("CZUWA", w.Echo(ship.Pb2));
        Assert.Contains("CZUWA", w.Screen(ship.Pb2).Get<string>("Text"));
        Assert.Contains("Znak zycia: 0 s", w.Echo(ship.Pb2));
        Assert.Contains("ms", w.Echo(ship.Pb2));
        Assert.DoesNotContain("CZUWA", w.Echo(ship.Pb));
        Assert.DoesNotContain("CZUWA", w.Screen(ship.Pb).Get<string>("Text"));
    }

    [Fact(DisplayName = "t2 czuwajacy nie zapisuje zadnej wlasciwosci bloku")]
    public void StandbyWritesNothing()
    {
        var b = w.Boot(ship.Pb2);
        Override();
        ship.Thrusters[0].V["ThrustOverridePercentage"] = 0.5f;
        for (int s = 0; s < 30; s++)
        {
            // The signs of life of a main block that is not simulated, so that only the standby block runs.
            w.Send(Id(ship.Pb), 0, HeartTag, Id(ship.Pb));
            ship.Pb.V["CustomData"] = s.ToString();
            if (s == 10) w.Tick("odswiez");
            w.Sec(1);
            Assert.False(Main(b));
        }
        Assert.Equal(0, w.Writes());
        Overridden();
    }

    [Fact(DisplayName = "t2 glowny zatrzymany: drugi przejmuje miedzy 5 a 7 s")]
    public void HaltedMain()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        ToNextBeat();
        w.Halt(ship.Pb);
        Assert.InRange(UntilMain(b), 4.999, 7);           // 5 s, less the rounding of the sum of the steps
    }

    [Fact(DisplayName = "t2 po przejeciu GyroOverride == false")]
    public void TakeoverFreesTheGyros()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        w.Halt(ship.Pb);
        Override();
        w.Sec(3);
        Overridden();
        w.Sec(5);
        Assert.True(Main(b));
        Free();
    }

    [Theory(DisplayName = "t2 glowny wraca: drugi czuwa po 2 s")]
    [InlineData(false)]
    [InlineData(true)]
    public void MainReturns(bool recompiled)
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        ship.Pb.V["Enabled"] = false;
        w.Sec(10);
        Assert.True(Main(b));
        Override();                                     // left behind by the second block
        ship.Pb.V["Enabled"] = true;
        if (recompiled) a = w.Boot(ship.Pb);
        w.Sec(2);
        Assert.True(Main(a));
        Assert.False(Main(b));
        Free();                                         // the block that came back took over again
        for (int i = 0; i < 20 * 6; i++) { w.Tick(); Assert.False(Main(b)); }
    }

    [Fact(DisplayName = "t2 wyzszy blok po przerwie w pracy znow czeka na znak zycia")]
    public void HigherReturns()
    {
        Program a, b;
        Both(out a, out b);
        ship.Pb.V["Enabled"] = false;
        w.Sec(10);
        Assert.True(Main(b));
        ship.Pb2.V["Enabled"] = false;
        ship.Pb.V["Enabled"] = true;
        w.Sec(10);
        ship.Pb2.V["Enabled"] = true;                   // it still thinks it is the main one
        w.Tick();
        Assert.False(Main(b));
        InGravity();                                    // the main block holds them: the second one lets go only once
        for (int i = 0; i < 10 * 6; i++) { w.Tick(); Assert.False(Main(b)); if (i > 12) Overridden(); }
    }

    /// <summary>An override as the script sets it.</summary>
    void SetByScript() { foreach (var g in ship.Gyros) ((IMyGyro)g.O).GyroOverride = true; }

    [Theory(DisplayName = "t2 przerwa glownego: nie zostaje zaden Override drugiego bloku")]
    [InlineData(2, false)]      // set while the main block was away
    [InlineData(8, false)]
    [InlineData(8, true)]       // set when it is back, before the second block has heard it (after 2 s it stands by at once)
    public void Outage(double seconds, bool afterTheReturn)
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        ship.Pb.V["Enabled"] = false;
        w.Sec(seconds);
        Assert.True(Main(b));
        if (!afterTheReturn) SetByScript();
        ship.Pb.V["Enabled"] = true;
        w.Tick();
        if (afterTheReturn) { Assert.True(Main(b)); SetByScript(); }
        w.Sec(2);
        Assert.True(Main(a));
        Assert.False(Main(b));
        Free();
    }

    [Fact(DisplayName = "t2 po przerwie 2 s glowny przejmuje statek od nowa")]
    public void ShortOutageTakesOverAgain()
    {
        var a = w.Boot(ship.Pb);
        w.Sec(3);
        ship.Pb.V["Enabled"] = false;
        w.Sec(2);
        SetByScript();                                  // nobody else is there to free it
        ship.Pb.V["Enabled"] = true;
        w.Tick();
        Assert.True(Main(a));
        Free();
    }

    [Fact(DisplayName = "t2 blok z Ignore we wlasnej nazwie czuwa i niczego nie zapisuje")]
    public void IgnoreBlockStandsBy()
    {
        ship.Pb.V["CustomName"] = "Programmable Block Ignore";
        Program a, b;
        Both(out a, out b);
        Override();
        for (int i = 0; i < 20 * 6; i++) { w.Tick(); Assert.False(Main(a)); }
        Assert.True(Main(b));
        Assert.Equal(0, ship.Pb.Writes);
        Assert.Contains("CZUWA", w.Echo(ship.Pb));

        var c = new World();
        var s = new Ship(c);
        s.Pb.V["CustomName"] = "Programmable Block Ignore";
        var alone = c.Boot(s.Pb);
        foreach (var g in s.Gyros) g.V["GyroOverride"] = true;
        c.Sec(20);
        Assert.False(Main(alone));
        Assert.Equal(0, c.Writes());
    }

    [Fact(DisplayName = "t2 glowny nazwany Ignore w locie puszcza zyroskopy i czuwa")]
    public void MainRenamedToIgnore()
    {
        var a = w.Boot(ship.Pb);
        w.Sec(3);
        SetByScript();
        ship.Pb.V["CustomName"] = "Programmable Block Ignore";
        w.Sec(1);
        Assert.False(Main(a));
        Free();
    }

    [Fact(DisplayName = "t2 glowny wylaczony (IsWorking false): przejecie bez czekania na znak zycia dluzej niz 5 s")]
    public void SwitchedOffMain()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        ToNextBeat();
        ship.Pb.V["IsWorking"] = false;
        Assert.InRange(UntilMain(b), 0, 1.2);
    }

    [Fact(DisplayName = "t2 blok z Ignore albo zniszczony nie jest rywalem")]
    public void IgnoredOrGoneRival()
    {
        ship.Pb.V["CustomName"] = "Programmable Block Ignore";
        var b = w.Boot(ship.Pb2);
        w.Tick();
        Assert.True(Main(b));

        var other = new World();
        var s = new Ship(other);
        var c = other.Boot(s.Pb2);
        other.Sec(1);
        Assert.False(Main(c));
        other.Destroy(s.Pb);
        other.Sec(1);
        Assert.True(Main(c));
    }

    string CmdTag { get { return "LF.cmd." + w.Grid.Get<long>("EntityId"); } }

    // A sender that is not a programmable block of this ship: nobody, a block of the ship that is none, or the one of a docked ship.
    long Stranger(string who)
    {
        if (who == "nobody") return 999;
        if (who == "gyro") return Id(ship.Gyros[0]);
        var other = w.NewGrid("Obcy", () => VRageMath.MatrixD.CreateTranslation(100, 0, 0));
        return Id(w.Add<IMyProgrammableBlock>("obcy", "CubeGrid", other.O));
    }

    static void Commands(Program p, bool on)
    {
        foreach (string f in new[] { "_fleeOn", "_levelOn", "_scanOn", "_callOn" }) Assert.Equal(on, World.Fld<bool>(p, f));
    }

    [Theory(DisplayName = "t2 obcy nadawca: znak zycia i stan komend pominiete")]
    [InlineData("nobody")]
    [InlineData("gyro")]
    [InlineData("docked")]
    public void StrangerIsNotHeard(string who)
    {
        var a = w.Boot(ship.Pb);
        w.Sec(10);
        long from = Stranger(who);
        for (int s = 0; s < 10; s++)
        {
            w.Send(from, 0, HeartTag, 1L);
            w.Send(from, 0, CmdTag, "stan=0000;9000000000000000000");
            w.Sec(1);
            Assert.True(Main(a));
            Commands(a, true);
        }
    }

    [Fact(DisplayName = "t2 drugi blok statku: jego znak zycia i stan komend sa sluchane")]
    public void OwnSecondBlockIsHeard()
    {
        var b = w.Boot(ship.Pb2);
        for (int s = 0; s < 10; s++)
        {
            w.Send(Id(ship.Pb), 0, HeartTag, Id(ship.Pb));
            w.Send(Id(ship.Pb), 0, CmdTag, "stan=0000");
            w.Sec(1);
            Assert.False(Main(b));
        }
        Commands(b, false);
    }

    [Fact(DisplayName = "t2 trzy odswiez w kolejce: jedno przeszukanie siatki")]
    public void QueuedRefreshOnce()
    {
        var a = w.Boot(ship.Pb);
        w.Sec(10);
        int before = w.Searches();
        w.Tick("odswiez");
        int one = w.Searches() - before;
        Assert.True(one > 0);
        w.Sec(5);
        before = w.Searches();
        for (int i = 0; i < 3; i++) w.Send(Id(ship.Pb2), 0, CmdTag, "odswiez");
        w.Tick(); w.Tick();
        Assert.Equal(one, w.Searches() - before);
        w.Sec(5);
        Assert.Equal(one, w.Searches() - before);
        Assert.True(Main(a));
    }

    // A programmable block welded in and started after the others: their lists do not know it.
    P Replacement(long id)
    {
        var pb = w.Add<IMyProgrammableBlock>("nowy", "EntityId", id);
        w.GiveScreens(pb, 2, new VRageMath.Vector2(512, 512), new VRageMath.Vector2(512, 320));
        return pb;
    }

    [Theory(DisplayName = "t2 nowy blok w miejsce zniszczonego, spoza listy: zawsze tylko jeden glowny")]
    [InlineData(5L)]                    // lower id than the survivor: the survivor stands by on hearing it
    [InlineData(999999999L)]            // higher id: the new one stands by
    public void ReplacedBlock(long id)
    {
        w.Boot(ship.Pb);
        var survivor = w.Boot(ship.Pb2);
        w.Sec(2);
        w.Destroy(ship.Pb);
        w.Sec(2);
        Assert.True(World.Fld<bool>(survivor, "_main"));

        var added = w.Boot(Replacement(id));
        w.Tick();
        foreach (var g in ship.Gyros) g.V["GyroOverride"] = true;          // as if the survivor had just set it
        w.Tick();
        bool newWins = id < ship.Pb2.Get<long>("EntityId");
        if (newWins) Assert.All(ship.Gyros, g => Assert.False(g.Get<bool>("GyroOverride")));
        for (int i = 0; i < 60; i++)
        {
            Assert.Equal(newWins, World.Fld<bool>(added, "_main"));
            Assert.Equal(!newWins, World.Fld<bool>(survivor, "_main"));
            w.Tick();
        }
    }

    [Fact(DisplayName = "t2 nowy nizszy blok znowu znika: ocalaly przejmuje po TakeOver od ostatniego znaku")]
    public void ReplacementGoneAgain()
    {
        w.Boot(ship.Pb);
        var survivor = w.Boot(ship.Pb2);
        w.Sec(2);
        w.Destroy(ship.Pb);
        w.Sec(2);
        var added = Replacement(5L);
        w.Boot(added);
        w.Sec(3);
        Assert.False(World.Fld<bool>(survivor, "_main"));
        w.Destroy(added);
        w.Sec(3.5);
        Assert.False(World.Fld<bool>(survivor, "_main"));
        w.Sec(3);
        Assert.True(World.Fld<bool>(survivor, "_main"));
    }

    [Fact(DisplayName = "t2 blok programowalny odlaczony od konstrukcji nie jest rywalem")]
    public void SeveredBlockIsNoRival()
    {
        w.Boot(ship.Pb);
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        ship.Pb.V["CubeGrid"] = w.NewGrid("Odlamek", () => VRageMath.MatrixD.CreateTranslation(100, 0, 0)).O;
        w.Sec(1.5);
        Assert.True(World.Fld<bool>(second, "_main"));
    }

    [Fact(DisplayName = "t2 komenda podana czuwajacemu wykonuje glowny")]
    public void CommandIsForwarded()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(1);
        w.Tick("Zr\u00F3b Kaw\u0119", ship.Pb2);
        w.Tick();
        Assert.Contains("zrob kawe", World.Fld<string>(a, "_msg"));
        Assert.Equal("", World.Fld<string>(b, "_msg"));
        var s = Assert.Single(w.Sent, x => x.Tag == "LF.cmd." + w.Grid.Get<long>("EntityId") && !((string)x.Data).StartsWith("stan="));
        Assert.Equal(Id(ship.Pb2), s.From);
        Assert.Equal(TransmissionDistance.CurrentConstruct, s.Distance);
    }

    [Fact(DisplayName = "t2 po Boot blok o wyzszym id nic nie robi przez 5 s")]
    public void WaitsAfterBoot()
    {
        var b = w.Boot(ship.Pb2);                       // the lower block is there and works, but says nothing
        Override();
        for (int i = 0; i < 29; i++) { w.Tick(); Assert.False(Main(b)); }
        Assert.Equal(0, w.Writes());
        w.Sec(1);
        Assert.True(Main(b));
        Free();
    }

    [Fact(DisplayName = "t2 po Recompile samego czuwajacego nic sie nie dzieje")]
    public void StandbyRecompiled()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        InGravity();
        w.Sec(1);
        b = w.Boot(ship.Pb2);
        for (int i = 0; i < 10 * 6; i++) { w.Tick(); Assert.False(Main(b)); Overridden(); }
    }

    [Fact(DisplayName = "t2 wyjatek w czuwajacym nie rusza zyroskopow")]
    public void ExceptionInStandby()
    {
        w.Boot(ship.Pb2);
        w.Tick();
        Override();
        ship.Pb.F["get_IsWorking"] = x => { throw new InvalidOperationException("atrapa"); };
        Assert.Throws<InvalidOperationException>(() => w.Tick());
        Overridden();
    }

    [Fact(DisplayName = "t2 znak zycia: kanal \"LF.hb.\" + id siatki, raz na sekunde")]
    public void Heartbeat()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        var beats = w.Sent.Where(s => s.Tag == HeartTag).ToList();
        Assert.InRange(beats.Count, 10, 11);
        Assert.All(beats, s =>
        {
            Assert.Equal(Id(ship.Pb), s.From);
            Assert.Equal(0, s.To);
            Assert.Equal(Id(ship.Pb), s.Data);
            Assert.Equal(TransmissionDistance.CurrentConstruct, s.Distance);
        });
        Assert.All(beats.Skip(1).Zip(beats, (next, last) => next.Time - last.Time), d => Assert.Equal(1, d, 6));
        Assert.Equal("", ship.Pb.Get<string>("CustomData"));
    }
}

/// <summary>Task 2: what the mocks of the simulator got to do the same as the game.</summary>
public class Simulator2
{
    readonly World w = new World();

    [Fact(DisplayName = "sim: ciag zadany obciety do 0..1 i 0..max")]
    public void ThrustIsClamped()
    {
        var t = (IMyThrust)new Ship(w).Thrusters[0].O;
        float max = t.MaxThrust;
        t.ThrustOverridePercentage = 2; Assert.Equal(1f, t.ThrustOverridePercentage);
        t.ThrustOverridePercentage = -1; Assert.Equal(0f, t.ThrustOverridePercentage);
        t.ThrustOverride = max * 3; Assert.Equal(max, t.ThrustOverride);
        t.ThrustOverride = -5; Assert.Equal(0f, t.ThrustOverride);
    }

    [Fact(DisplayName = "sim: skrypt z wyjatkiem w konstruktorze stoi")]
    public void ThrowingConstructorHalts()
    {
        var ship = new Ship(w);
        ship.Cameras[0].F["get_HasInventory"] = a => { throw new InvalidOperationException("atrapa"); };
        Assert.Throws<InvalidOperationException>(() => w.Boot(ship.Pb));
        ship.Cameras[0].F["get_HasInventory"] = a => false;
        w.Tick("x", ship.Pb);                           // a command would run Main of the half built script
        Assert.Equal("", w.Echo(ship.Pb));
    }
}
