using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

// Task 17: the findings of the outside review. Each test stands beside those of the task it belongs to and uses their helpers.

public partial class Flee5
{
    [Fact(DisplayName = "t19 w doku, nikogo, czujnik bez pradu, potem odpiecie: Move zostaje wylaczony, ekran podaje powod")]
    public void UndockedInTheDark()
    {
        ship.Connector.V["Status"] = MyShipConnectorStatus.Connected;
        Start();
        Leave();
        w.Sec(20);
        Assert.True(World.Fld<bool>(p, "_away"));
        ship.Sensor.V["IsWorking"] = false;
        int n = Switched;
        ship.Connector.V["Status"] = MyShipConnectorStatus.Unconnected;      // in the same step: no time for the look at the sensor
        for (int i = 0; i < 30 * 6; i++) { w.Tick(); Assert.False(On); }
        Assert.Equal(n, Switched);
        Assert.Contains("Ucieczka: nie, brak dzialajacego sensora", Screen);
    }

    [Theory(DisplayName = "t19 czujnik traci prad w trakcie ucieczki: lot trwa, takze bez bloku Defensive; po nim Move wylaczony")]
    [InlineData(false)]
    [InlineData(true)]
    public void DarkOnTheWay(bool shot)
    {
        Gone();
        Fly(true);
        w.Sec(2);
        ship.Sensor.V["IsWorking"] = false;
        if (shot) { ship.Def.V["IsFleeing"] = false; w.Destroy(ship.Def); }
        w.Sec(30);
        Assert.True(On);
        Assert.Contains("Ucieczka: LECI", Screen);
        Fly(false);
        Assert.InRange(Until(false, 30), 0, 2);
        w.Sec(20);
        Assert.False(On);
        Assert.Contains("Ucieczka: nie, brak dzialajacego sensora", Screen);
    }

    [Fact(DisplayName = "t19 trasa ustawiona recznie to nie ucieczka: bez czujnika nie zmienia sie w ucieczke")]
    public void RouteInTheDark()
    {
        Start();
        Route();
        Leave();
        w.Sec(20);
        Assert.True(World.Fld<bool>(p, "_away"));
        ship.Sensor.V["IsWorking"] = false;
        w.Sec(5);
        Assert.True(On);                                             // the route goes on
        Assert.False(World.Fld<bool>(p, "_away"));
        ship.Def.V["IsFleeing"] = true;
        w.Sec(2);
        Assert.False(On);
    }
}

public partial class Roles2
{
    static readonly string[] Switches = { "ucieczka", "poziom", "skaner", "drony" };
    static readonly string[] Fields = { "_fleeOn", "_levelOn", "_scanOn", "_callOn" };
    static bool[] State(Program p) { return Fields.Select(f => World.Fld<bool>(p, f)).ToArray(); }
    static bool[] AllBut(int i) { return Fields.Select((f, k) => k != i).ToArray(); }

    void Power(P pb, bool on) { pb.V["Enabled"] = on; }

    [Theory(DisplayName = "t19 drugi blok wraca ze starym stanem: nowsza komenda pierwszego zostaje")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OldStateIsNotTaken(int i)
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        Power(ship.Pb, false);
        w.Sec(10);
        Assert.True(Main(b));
        Power(ship.Pb2, false);
        Power(ship.Pb, true);
        w.Sec(10);
        Assert.True(Main(a));
        w.Tick(Switches[i], ship.Pb);
        w.Sec(2);
        Power(ship.Pb2, true);
        w.Sec(5);
        Assert.True(Main(a));
        Assert.False(Main(b));
        Assert.Equal(AllBut(i), State(a));
        Assert.Equal(AllBut(i), State(b));
    }

    [Theory(DisplayName = "t19 pierwszy blok wraca: przejmuje komende podana drugiemu")]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void NewerStateIsTaken(int i, bool recompiled)
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        w.Tick("poziom", ship.Pb);                      // both have a version already
        w.Tick("poziom", ship.Pb);
        w.Sec(2);
        Power(ship.Pb, false);
        w.Sec(10);
        w.Tick(Switches[i], ship.Pb2);
        w.Sec(2);
        Power(ship.Pb, true);
        if (recompiled) a = w.Boot(ship.Pb);
        w.Sec(5);
        Assert.True(Main(a));
        Assert.Equal(AllBut(i), State(a));
        Assert.Equal(AllBut(i), State(b));
    }

    [Fact(DisplayName = "t19 Recompile glownego: czuwajacy idzie za jego stanem poczatkowym")]
    public void StandbyFollowsARecompiledMain()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        w.Tick("drony", ship.Pb);
        w.Sec(2);
        Assert.Equal(AllBut(3), State(b));
        a = w.Boot(ship.Pb);
        w.Sec(3);
        Assert.Equal(AllBut(-1), State(a));
        Assert.Equal(AllBut(-1), State(b));
        w.Tick("skaner", ship.Pb);
        w.Sec(2);
        Assert.Equal(AllBut(2), State(b));
    }

    [Theory(DisplayName = "t19 glowny przyjmuje tylko stan z wyzsza wersja; bez wersji liczy sie jako 0")]
    [InlineData("stan=0000", false)]
    [InlineData("stan=0000;0", false)]
    [InlineData("stan=0000;1", false)]
    [InlineData("stan=0000;12", false)]
    [InlineData("stan=0000;9000000000000000000", true)]
    public void OnlyAHigherVersion(string text, bool taken)
    {
        var a = w.Boot(ship.Pb);
        w.Sec(10);
        w.Tick("drony", ship.Pb);                       // its version: the time now
        w.Send(Id(ship.Pb2), 0, "LF.cmd." + w.Grid.Get<long>("EntityId"), text);
        w.Sec(1);
        Assert.True(Main(a));
        Assert.Equal(taken ? new bool[4] : AllBut(3), State(a));
    }
}

public partial class Repair12
{
    // Welded up again: a new block at the old place.
    P Again(P b, string name)
    {
        return w.Add<IMyCameraBlock>(name, "DefinitionDisplayNameText", "Camera", "Orientation", b.V["Orientation"], "Position", b.V["Position"],
            "Min", World.Min(b), "Max", World.Max(b), "BlockDefinition", b.V["BlockDefinition"]);
    }

    List<IMyCameraBlock> Cams { get { return World.Fld<List<IMyCameraBlock>>(p, "_cams"); } }

    [Theory(DisplayName = "t19 blok zniszczony i odbudowany miedzy dwoma przegladami: poznany po jednym szukaniu")]
    [InlineData(90)]
    [InlineData(10)]             // before the first look
    public void RebuiltBetweenTwoLooks(int after)
    {
        WithList();
        Start();
        w.Sec(after);
        var cam = ship.Cameras[0];
        int searches = w.Searches();
        w.Destroy(cam);
        w.Sec(5);
        var made = Again(cam, "Camera 77");
        w.Sec(100);
        Assert.Contains(made.O, Cams);
        Assert.Equal(0, World.Fld<int>(p, "_lost"));
        Assert.StartsWith("LFMK1.Camera", made.Get<string>("CustomName"));
        Assert.Equal(searches + 1, w.Searches());
        w.Sec(60);
        Assert.Equal(searches + 1, w.Searches());
        Assert.Empty(Net);
    }

    [Theory(DisplayName = "t19 statek z lista bez zmian: zadnego szukania; blok, ktorego nie ma w _tmp, najwyzej jedno")]
    [InlineData(false)]
    [InlineData(true)]
    public void NoSearchWithoutAChange(bool strange)
    {
        if (strange) ship.Cameras[0].F["IsSameConstructAs"] = a => false;
        WithList();
        Start();
        int searches = w.Searches();
        w.Sec(240);
        Assert.InRange(w.Searches() - searches, 0, strange ? 1 : 0);
    }

    [Fact(DisplayName = "t19 dron melduje LECE w chwili, gdy zaczyna sie walka: samo KONIEC, zlecenie przepada")]
    public void TheDroneAtWorkIsSentAway()
    {
        Agreed();
        int taken = Kind("BIERZ").Count, n = Kind("KONIEC").Count;
        Fight();
        for (int i = 0; i < 12; i++) { drone.Say(Id(ship.Pb), "LECE"); w.Tick(); if (p.TestRepairNo() == "walka") break; taken = Kind("BIERZ").Count; }
        w.Sec(1);
        Assert.Equal("walka", p.TestRepairNo());
        Assert.Equal(0L, World.Fld<long>(p, "_nhWho"));
        Assert.Equal(taken, Kind("BIERZ").Count);
        Assert.InRange(Kind("KONIEC").Count - n, 1, 2);          // one for each LECE at most
        Assert.All(Kind("KONIEC").Skip(n), s => Assert.Equal("powod=walka", Body(s).Item4));
    }

    [Fact(DisplayName = "t19 silnik z Ignore obok drona przy dyszy: pali sie dalej, bez znacznika")]
    public void AnIgnoredFlameBurns()
    {
        AtTheNozzle();
        var beside = Dark.First(t => t != ship.Thrusters[11]);
        foreach (var t in Dark) { t.V["Enabled"] = true; t.V["CustomData"] = ""; }
        beside.V["CustomName"] = "Engine Ignore";
        int writes = beside.Writes;
        drone.Sec(4);
        Assert.Contains(ship.Thrusters[11], Dark);
        Assert.True(On(beside));
        Assert.Equal("", Data(beside));
        Assert.Equal(writes, beside.Writes);
    }

    [Fact(DisplayName = "t19 silnik wylaczony dla drona, ktory dostal potem Ignore: wlaczony z powrotem, znacznik zdjety")]
    public void AMarkedFlameComesBack()
    {
        var t = AtTheNozzle();
        var beside = Dark.First(x => x != t);
        beside.V["CustomName"] = "Engine Ignore";
        drone.Sec(3);
        Assert.False(On(beside));
        Heal(t);
        drone.Sec(35);
        AssertFlames();
    }

    // The switches are static readonly: a second copy of this assembly has its own, so that the other tests never see them off (as in Tests18).
    [Theory(DisplayName = "t19 WelderControl = false i ProjControl = false: spawarki i projektor nietkniete")]
    [InlineData("LeftAlone")]
    [InlineData("LeftOff")]
    [InlineData("WrongPlace")]
    public void SwitchesOff(string test)
    {
        var type = Assembly.Load(File.ReadAllBytes(typeof(Repair12).Assembly.Location)).GetType("Repair12");
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try { type.GetMethod(test, flags).Invoke(Activator.CreateInstance(type), null); }
        catch (TargetInvocationException e) { throw new Exception(e.InnerException.ToString()); }
        foreach (string s in new[] { "WelderControl", "ProjControl" })
            Assert.True((bool)typeof(Program).GetField(s, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null));
    }

    [Theory(DisplayName = "t19 StartsOff: spawarki, projektor i Move wylaczane na starcie, dwa pierwsze tylko gdy wolno")]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, false, false)]
    public void StartsOff(bool welders, bool projs, bool welder, bool projector)
    {
        Func<P, bool> off = b => Program.TestStartsOff((IMyTerminalBlock)b.O, welders, projs);
        Assert.Equal(welder, off(ship.Welders[0]));
        Assert.Equal(projector, off(ship.Projector));
        Assert.True(off(ship.Move));
        Assert.False(off(ship.Gyros[0]));
    }

    static void Hands_off()
    {
        foreach (string s in new[] { "WelderControl", "ProjControl" })
            typeof(Program).GetField(s, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
    }

    static readonly string[] Moves = { "Enabled", "ProjectionOffset", "ProjectionRotation" };
    void AssertProjectorUntouched()
    {
        Assert.Empty(ship.Projector.Log.Where(x => Moves.Contains(x)));
        Assert.Equal(0, ship.Projector.Count("UpdateOffsetAndRotation"));
        Assert.Equal(0, ship.Projector.Count("GetProperty"));        // of KeepProjection
    }

    void LeftAlone()
    {
        Hands_off();
        Start();
        Fight();
        w.Sec(5);
        Lose();
        w.Sec(130);
        AssertProjectorUntouched();
        Assert.True(ship.Projector.Get<bool>("Enabled"));
        Assert.All(ship.Welders, x => { Assert.DoesNotContain("Enabled", x.Log); Assert.True(x.Get<bool>("Enabled")); });
        Assert.False(On(ship.Move));                     // the rest of the start state stays
    }

    void LeftOff()
    {
        Hands_off();
        WithList();
        ship.Projector.V["Enabled"] = false;
        Start();
        w.Sec(20);
        w.Destroy(ship.Cameras[0]);
        w.Sec(90);
        AssertProjectorUntouched();
        Assert.Equal("projektor nie dziala", World.Fld<string>(p, "_fxNoBuild"));
        Assert.Contains("projektor nie dziala", Panel);
    }

    void WrongPlace()
    {
        Hands_off();
        WithList();
        ship.Projector.V["ProjectionOffset"] = new Vector3I(50, 0, 0);
        ship.Projector.V["ProjectionRotation"] = Vector3I.Zero;
        Start();
        w.Sec(20);
        w.Destroy(ship.Cameras[0]);                      // the projector counts as many as the script finds missing
        w.Sec(120);
        AssertProjectorUntouched();
        Assert.Contains("projekcja", World.Fld<string>(p, "_fxNoBuild"));
        Assert.Contains("projekcja", Panel);
        Assert.Null(World.Fld<object>(p, "_fxJob"));
        // Put into place by the owner: then the camera may be rebuilt.
        World.Set(p, "_fxHold", false);
        for (int i = 0; i < 120 && !ship.Projector.Log.Contains("ProjectionOffset"); i++) w.Tick();
        World.Set(p, "_fxHold", true);
        ship.Projector.Log.Clear();
        w.Sec(30);
        Assert.Empty(ship.Projector.Log);
        Assert.Equal("", World.Fld<string>(p, "_fxNoBuild"));
        Assert.True(World.Fld<bool>(p, "_nhWant"));
    }
}

public partial class Call10
{
    P Defensive(long id)
    {
        var search = new P(typeof(IMySearchEnemyComponent));
        ship.Def.F["get_SearchEnemyComponent"] = a => search.O;
        search.V["FoundEnemyId"] = id;
        return search;
    }

    Vector3D Own { get { return World.Matrix(ship.Pit).Translation; } }

    [Fact(DisplayName = "t19 wiezyczka zgubila 7, Defensive ma tylko 8: wezwanie z wlasna pozycja")]
    public void NotAnOldContact()
    {
        Start();
        var at = At(0, 0, 900);
        Seen(at);
        w.Sec(2);
        Assert.InRange(Vector3D.Distance(at, Body(Calls.Last()).Item1), 0, 0.01);
        Lose();
        Defensive(8);
        w.Sec(12);
        Assert.Equal(2, Calls.Count);
        Assert.InRange(Vector3D.Distance(Own, Body(Calls.Last()).Item1), 0, 0.01);
        ship.Def.F.Remove("get_SearchEnemyComponent");
        Defensive(7);                                    // the same one again: its place, as long as the list has it
        Seen(at);
        w.Sec(1);
        Lose();
        w.Sec(10);
        Assert.InRange(Vector3D.Distance(at, Body(Calls.Last()).Item1), 0, 0.01);
    }

    [Fact(DisplayName = "t19 blizszy wrog zgubiony, dalszy widziany: wezwanie z pozycja dalszego")]
    public void TheOneSeenNow()
    {
        Start();
        Vector3D far = At(0, 0, 1300);
        Seen(At(0, 0, 500));
        w.Sec(2);
        Lose();
        Target(ship.Gatlings[1], () => Info(9, far, Foe));
        w.Sec(10);
        Assert.Equal(2, Calls.Count);
        Assert.InRange(Vector3D.Distance(far, Body(Calls.Last()).Item1), 0, 0.01);
    }
}

public partial class Repair11
{
    [Theory(DisplayName = "t19 kontener bazy oddany innemu albo odlaczony w trakcie postoju: nic z niego nie brane")]
    [InlineData(false)]
    [InlineData(true)]
    public void TheContainerIsGivenAway(bool split)
    {
        Base();
        Start();
        Dock();
        w.Sec(20);
        Assert.Equal("", F<string>("_stockLack"));
        var box = w.Blocks.Single(b => b.Get<string>("CustomName") == "Base Cargo");
        if (split) box.V["CubeGrid"] = w.NewGrid("Part", () => MatrixD.Identity).O; else box.V["OwnerId"] = 2L;
        foreach (var c in ship.Containers) w.CargoOf(c).Add("Component", "Motor", -(double)w.CargoOf(c).Amount("Motor"));
        int taken = Taken();
        w.Sec(40);
        Assert.Equal(taken, Taken());
        Assert.Contains("Motor 50", F<string>("_stockLack"));
        if (split) return;
        box.V["OwnerId"] = 1L;                           // his again: the container is still known
        w.Sec(40);
        Assert.Equal(50, Have("Motor"), 3);
    }
}

public partial class Chosen18
{
    List<Sent> Calls { get { return w.Sent.Where(s => s.Tag == "PaoloDrone.foe").ToList(); } }
    static Vector3D Place(Sent s) { return ((VRage.MyTuple<Vector3D, double>)s.Data).Item1; }

    [Fact(DisplayName = "t19 wybrany wrog, widza go tylko kamery: walka trwa, wezwania z jego pozycja; niewidziany nie liczy sie")]
    public void AChosenEnemyIsAFight()
    {
        Start();
        ahead = Put(1200, who: Foe);
        ahead.Vel = new Vector3D(20, 0, 0);
        w.Tick("cel");
        w.Sec(90);
        Assert.Equal(500, Lock);
        Assert.True(p.TestFight);
        Assert.Equal("walka", p.TestRepairNo());
        Assert.InRange(World.Fld<double>(p, "_time") - World.Fld<double>(p, "_foeT"), 0, 1.2);
        Assert.InRange(Calls.Count, 8, 10);
        Assert.InRange(Vector3D.Distance(Place(Calls.Last()), ahead.At + ahead.Vel * (Calls.Last().Time - ahead.Born)), 0, 10);
        Assert.All(ship.Welders, x => Assert.True(x.Get<bool>("Enabled")));

        ahead.Hidden = true;
        w.Sec(9);
        Assert.Equal(500, Lock);                         // still followed by its course
        double seen = World.Fld<double>(p, "_foeT");
        Assert.InRange(World.Fld<double>(p, "_time") - seen, 2.5, 6.5);
        w.Sec(55);
        Assert.Equal(seen, World.Fld<double>(p, "_foeT"));
        w.Sec(3);
        Assert.False(p.TestFight);
    }

    [Fact(DisplayName = "t19 wybrany neutralny nie trafia do wezwania, gdy Defensive ma wroga")]
    public void AChosenNeutralIsNotCalledFor()
    {
        Choose();
        var search = new P(typeof(IMySearchEnemyComponent));
        ship.Def.F["get_SearchEnemyComponent"] = a => search.O;
        search.V["FoundEnemyId"] = 8L;
        w.Sec(12);
        Assert.Equal(500, Lock);
        Assert.NotEmpty(Calls);
        Assert.All(Calls, s => Assert.InRange(Vector3D.Distance(Place(s), Nose), 0, 0.01));
    }
}
