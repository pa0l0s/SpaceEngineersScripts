using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 10: the scale of the scanner as plain logic.</summary>
public class Unit10
{
    [Theory(DisplayName = "t10 skala: w gore na granicy, w dol dopiero ponizej 85% mniejszego stopnia")]
    [InlineData(1000, 1000, 1000)]
    [InlineData(1001, 1000, 2000)]
    [InlineData(999, 2000, 2000)]       // hovering at the step: stays
    [InlineData(851, 2000, 2000)]
    [InlineData(850, 2000, 1000)]
    [InlineData(4999, 10000, 10000)]
    [InlineData(4250, 10000, 5000)]
    [InlineData(1699, 10000, 2000)]     // two steps down at once
    [InlineData(1701, 10000, 5000)]
    [InlineData(0, 10000, 1000)]
    [InlineData(6000, 1000, 10000)]     // up at once, as far as needed
    [InlineData(30000, 5000, 10000)]
    public void Range(double far, double was, double range) { Assert.Equal(range, Program.TestScanRange(far, was)); }
}

/// <summary>Task 10: the call to the combat drones on the mock ship, and what the review of task 9 left.</summary>
public partial class Call10
{
    const string Channel = "PaoloDrone.foe";
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies, Neutral = MyRelationsBetweenPlayerAndBlock.Neutral;

    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Call10() { ship = new Ship(w); ship.Pit.V["IsMainCockpit"] = true; }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    double Time { get { return World.Fld<double>(p, "_time"); } }

    static MyDetectedEntityInfo Info(long id, Vector3D at, MyRelationsBetweenPlayerAndBlock who, Vector3D vel = default(Vector3D))
    {
        return new MyDetectedEntityInfo(id, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, (Vector3)vel, who, new BoundingBoxD(at - 10, at + 10), 1);
    }

    static void Target(P turret, Func<MyDetectedEntityInfo> what)
    {
        turret.V["HasTarget"] = true;
        turret.F["GetTargetedEntity"] = a => what();
    }

    Vector3D At(double right, double up, double forward)
    {
        var m = World.Matrix(ship.Pit);
        return m.Translation + m.Right * right + m.Up * up + m.Forward * forward;
    }

    void Seen(Vector3D at, MyRelationsBetweenPlayerAndBlock who = Foe) { Target(ship.Gatlings[0], () => Info(7, at, who)); }
    void Fight() { Seen(At(0, 0, 900)); }
    void Lose() { ship.Gatlings[0].V["HasTarget"] = false; }

    List<Sent> Calls { get { return w.Sent.Where(s => s.Tag == Channel).ToList(); } }
    static MyTuple<Vector3D, double> Body(Sent s) { return Assert.IsType<MyTuple<Vector3D, double>>(s.Data); }

    static float Radius(P a) { return a.Get<float>("Radius"); }
    static bool Casts(P a) { return a.Get<bool>("EnableBroadcasting"); }
    static string Data(P a) { return a.Get<string>("CustomData"); }
    void AssertLoud() { Assert.All(ship.Antennas, a => { Assert.Equal(5000f, Radius(a)); Assert.True(Casts(a)); Assert.True(a.Get<bool>("Enabled")); }); }
    void AssertQuiet() { Assert.All(ship.Antennas, a => { Assert.Equal(1000f, Radius(a)); Assert.True(Casts(a)); Assert.Equal("", Data(a)); }); }

    // ---------------------------------------------------------------- the message

    [Fact(DisplayName = "t10 wrog z pozycja: broadcast na \"PaoloDrone.foe\" z MyTuple<Vector3D,double>(pozycja wroga, 0)")]
    public void Message()
    {
        Start();
        Assert.Empty(Calls);
        var at = At(300, 40, 900);
        Seen(at);
        w.Sec(2.2);
        var s = Assert.Single(Calls);
        Assert.Equal(0, s.To);
        Assert.Equal(TransmissionDistance.AntennaRelay, s.Distance);
        Assert.InRange(Vector3D.Distance(at, Body(s).Item1), 0, 0.01);
        Assert.Equal(0, Body(s).Item2);
    }

    [Fact(DisplayName = "t10 miejsce wroga to to, gdzie jest teraz, nie tam, gdzie go widziano")]
    public void MessageHasThePresentPlace()
    {
        Start();
        var search = new P(typeof(IMySearchEnemyComponent));
        ship.Def.F["get_SearchEnemyComponent"] = a => search.O;
        Vector3D at = At(0, 0, 900), vel = new Vector3D(100, 0, 0);
        Target(ship.Gatlings[0], () => Info(7, at, Foe, vel));
        w.Sec(2);
        double seen = Time;
        Lose();
        search.V["FoundEnemyId"] = 7L;                   // still an enemy, but nothing tells its place any more
        w.Sec(12);
        var last = Calls.Last();
        double age = last.Time - (w.Time - Time) - seen;          // s on the clock of the script, at least
        Assert.True(age > 5);
        Assert.InRange(Vector3D.Distance(Body(last).Item1, at), vel.X * age - 1, vel.X * (age + 1.2));
    }

    [Fact(DisplayName = "t10 tylko FoundEnemyId: pozycja wlasna")]
    public void OwnPlace()
    {
        Start();
        var search = new P(typeof(IMySearchEnemyComponent));
        ship.Def.F["get_SearchEnemyComponent"] = a => search.O;
        search.V["FoundEnemyId"] = 5L;
        w.Sec(2.2);
        Assert.InRange(Vector3D.Distance(Body(Assert.Single(Calls)).Item1, World.Matrix(ship.Pit).Translation), 0, 0.01);
        AssertLoud();
    }

    [Fact(DisplayName = "t10 powtorka co 10 s, nie czesciej")]
    public void Repeats()
    {
        Start();
        Fight();
        w.Sec(45);
        var times = Calls.Select(s => s.Time).ToList();
        Assert.InRange(times.Count, 5, 5);
        for (int i = 1; i < times.Count; i++) Assert.InRange(times[i] - times[i - 1], 9.9, 10.5);
        Lose();
        w.Sec(25);                                       // still within CallKeep, but nobody to tell about
        Assert.Equal(times.Count, Calls.Count);
    }

    [Fact(DisplayName = "t10 wrog znika i wraca: nie czesciej niz co 10 s")]
    public void Flicker()
    {
        Start();
        for (int i = 0; i < 10; i++) { Fight(); w.Sec(2); Lose(); w.Sec(2); }
        var times = Calls.Select(s => s.Time).ToList();
        Assert.InRange(times.Count, 3, 5);
        for (int i = 1; i < times.Count; i++) Assert.True(times[i] - times[i - 1] >= 9.9);
    }

    [Fact(DisplayName = "t10 neutralny albo sojusznik: brak wolania")]
    public void NoFoe()
    {
        Start();
        Seen(At(0, 0, 900), Neutral);
        w.Sec(12);
        Assert.Empty(Calls);
        AssertQuiet();
    }

    [Fact(DisplayName = "t10 wrog, ktorego sledza tylko kamery: wolanie konczy sie po 30 s")]
    public void CamerasDoNotKeepTheCall()
    {
        Start();
        var at = At(0, 0, 3000);
        Seen(at);
        foreach (var c in ship.Cameras) { c.F["CanScan"] = a => true; c.F["Raycast"] = a => Info(7, at, Foe); }
        w.Sec(3);
        Lose();
        w.Sec(32);
        AssertQuiet();
        int sent = Calls.Count;
        w.Sec(30);
        Assert.Equal(sent, Calls.Count);
        Assert.NotNull(p.TestNearest());                 // the contact is still there
    }

    // ---------------------------------------------------------------- the antennas

    [Fact(DisplayName = "t10 antena 5000 m i nadawanie w trakcie; 30 s po wrogu 1000 m")]
    public void Antennas()
    {
        Start();
        AssertQuiet();
        Fight();
        w.Sec(2.2);
        AssertLoud();
        Assert.All(ship.Antennas, a => Assert.Equal("LF zasieg 1000 11", Data(a)));
        Lose();
        double lost = World.Fld<double>(p, "_foeT");
        while (Time < lost + 29) w.Tick();
        AssertLoud();
        while (Time < lost + 32) w.Tick();
        AssertQuiet();
        int writes = ship.Antennas.Sum(a => a.Writes);
        w.Sec(10);
        Assert.Equal(writes, ship.Antennas.Sum(a => a.Writes));
    }

    [Fact(DisplayName = "t10 w trakcie wolania zapisy tylko przy roznicy; zmieniony zasieg wraca na 5000 w ciagu 1 s")]
    public void Reasserted()
    {
        Start();
        Fight();
        w.Sec(3);
        int writes = ship.Antennas.Sum(a => a.Writes);
        w.Sec(20);
        Assert.Equal(writes, ship.Antennas.Sum(a => a.Writes));
        ship.Antennas[0].V["Radius"] = 100f;
        ship.Antennas[1].V["EnableBroadcasting"] = false;
        w.Sec(1.2);
        AssertLoud();
        Assert.All(ship.Antennas, a => Assert.Equal("LF zasieg 1000 11", Data(a)));
    }

    [Fact(DisplayName = "t10 antena z wylaczonym nadawaniem wraca do wylaczonego")]
    public void SilentStaysSilent()
    {
        Start();
        var a = ship.Antennas[0];
        a.V["EnableBroadcasting"] = false;
        a.V["Radius"] = 700f;
        ship.Antennas[1].V["Enabled"] = false;
        a.V["CustomData"] = "moje\nnotatki";
        Fight();
        w.Sec(2.2);
        AssertLoud();
        Lose();
        w.Sec(35);
        Assert.False(Casts(a));
        Assert.Equal(700f, Radius(a));
        Assert.True(a.Get<bool>("Enabled"));
        Assert.Equal("moje\nnotatki", Data(a));
        Assert.False(ship.Antennas[1].Get<bool>("Enabled"));
        Assert.Equal(1000f, Radius(ship.Antennas[1]));
    }

    [Fact(DisplayName = "t10 antena ustawiona dalej niz 5000 m nie jest skracana")]
    public void FartherStays()
    {
        Start();
        ship.Antennas[0].V["Radius"] = 20000f;
        Fight();
        w.Sec(2.2);
        Assert.Equal(20000f, Radius(ship.Antennas[0]));
        Lose();
        w.Sec(35);
        Assert.Equal(20000f, Radius(ship.Antennas[0]));
    }

    [Fact(DisplayName = "t10 antena z Ignore nietknieta, zniszczona pominieta")]
    public void IgnoredAndDestroyed()
    {
        Start();
        var a = ship.Antennas[0];
        a.V["CustomName"] = "Ignore antena";
        a.V["CustomData"] = "LF zasieg 3000 11";          // not ours to read either
        int writes = a.Writes;
        Fight();
        w.Sec(3);
        Assert.Equal(5000f, Radius(ship.Antennas[1]));
        w.Destroy(ship.Antennas[1]);
        int gone = ship.Antennas[1].Writes;
        Lose();
        w.Sec(35);
        Assert.Equal(writes, a.Writes);
        Assert.Equal(gone, ship.Antennas[1].Writes);
    }

    [Fact(DisplayName = "t10 brak anten: brak wyjatku")]
    public void NoAntennas()
    {
        foreach (var a in ship.Antennas) w.Destroy(a);
        Start();
        Fight();
        w.Sec(12);
        Assert.NotEmpty(Calls);
        Lose();
        w.Sec(40);
        w.Tick("drony");
        w.Sec(2);
    }

    [Fact(DisplayName = "t10 nic przed koncem Setup: antena i kanal")]
    public void NothingBeforeSetup()
    {
        Fight();
        p = w.Boot(ship.Pb);
        while (!World.Fld<bool>(p, "_setupDone"))
        {
            Assert.Empty(Calls);
            Assert.All(ship.Antennas, a => Assert.Equal("", Data(a)));
            w.Tick();
        }
        w.Sec(1.2);
        Assert.NotEmpty(Calls);
    }

    // ---------------------------------------------------------------- recompile, odswiez, the second block

    [Theory(DisplayName = "t10 nowy Program w trakcie wolania (Recompile): po walce zasieg i tak wraca do zapisanego")]
    [InlineData(true)]
    [InlineData(false)]
    public void Recompile(bool casts)
    {
        Start();
        foreach (var a in ship.Antennas) { a.V["EnableBroadcasting"] = casts; a.V["Radius"] = 700f; }
        Fight();
        w.Sec(2.2);
        p = w.Boot(ship.Pb);
        Lose();
        w.Sec(25);
        AssertLoud();                                    // left as found, the setup included
        w.Sec(8);
        Assert.All(ship.Antennas, a => { Assert.Equal(700f, Radius(a)); Assert.Equal(casts, Casts(a)); Assert.Equal("", Data(a)); });
    }

    [Fact(DisplayName = "t10 Recompile z wrogiem w zasiegu: wolanie trwa, pamieta te same wartosci")]
    public void RecompileWithTheFoe()
    {
        Start();
        Fight();
        w.Sec(2.2);
        p = w.Boot(ship.Pb);
        int sent = Calls.Count;
        w.Sec(5);
        Assert.True(Calls.Count > sent);
        AssertLoud();
        Assert.All(ship.Antennas, a => Assert.Equal("LF zasieg 1000 11", Data(a)));
        Lose();
        w.Sec(35);
        AssertQuiet();
    }

    [Fact(DisplayName = "t10 znacznik bez wroga (stary): skrypt sam nie podnosi zasiegu, po 30 s przywraca zapisany")]
    public void StaleMark()
    {
        ship.Antennas[0].V["CustomData"] = "moje\nLF zasieg 3000 11";
        ship.Antennas[0].V["Radius"] = 800f;
        Start();
        w.Sec(10);
        Assert.Equal(800f, Radius(ship.Antennas[0]));
        w.Sec(20);
        Assert.Equal(3000f, Radius(ship.Antennas[0]));
        Assert.Equal("moje", Data(ship.Antennas[0]));
        Assert.Empty(Calls);
    }

    [Fact(DisplayName = "t10 zepsuty znacznik: antena wraca do cichego zasiegu")]
    public void BrokenMark()
    {
        ship.Antennas[0].V["CustomData"] = "LF zasieg x";
        Start();
        ship.Antennas[0].V["Radius"] = 5000f;
        w.Sec(32);
        Assert.Equal(1000f, Radius(ship.Antennas[0]));
        Assert.Equal("", Data(ship.Antennas[0]));
    }

    [Fact(DisplayName = "t10 odswiez w trakcie wolania: antena i zapamietane wartosci zostaja")]
    public void RefreshDuringTheCall()
    {
        Start();
        Fight();
        w.Sec(2.2);
        w.Tick("odswiez");
        for (int i = 0; i < 20; i++) { AssertLoud(); w.Tick(); }
        Assert.All(ship.Antennas, a => Assert.Equal("LF zasieg 1000 11", Data(a)));
        Lose();
        w.Sec(35);
        AssertQuiet();
    }

    [Fact(DisplayName = "t10 przejecie w trakcie wolania, wrog dalej jest: drugi blok wola dalej i konczy")]
    public void TakeoverWithTheFoe()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Fight();
        w.Sec(2.2);
        w.Destroy(ship.Pb);
        int sent = Calls.Count;
        for (int i = 0; i < 60; i++) { w.Tick(); AssertLoud(); }
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.Contains(Calls.Skip(sent), s => s.From == ship.Pb2.Get<long>("EntityId"));
        Assert.All(ship.Antennas, a => Assert.Equal("LF zasieg 1000 11", Data(a)));
        Lose();
        w.Sec(35);
        AssertQuiet();
    }

    [Theory(DisplayName = "t10 przejecie w trakcie wolania, wrog zniknal w przerwie: po 30 s drugi blok przywraca")]
    [InlineData(2)]
    [InlineData(45)]          // the main one stands still for longer than CallKeep
    public void TakeoverWithoutTheFoe(double gap)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Fight();
        w.Sec(2.2);
        Lose();
        ship.Pb.V["Enabled"] = false;
        if (gap > 5) { w.Halt(ship.Pb2); w.Sec(gap); w.Halt(ship.Pb2, false); }
        w.Sec(gap > 5 ? 8 : gap);
        Assert.True(World.Fld<bool>(second, "_main"));
        int sent = Calls.Count;
        w.Sec(15);
        AssertLoud();
        w.Sec(20);
        AssertQuiet();
        Assert.Equal(sent, Calls.Count);
    }

    // ---------------------------------------------------------------- the command

    [Fact(DisplayName = "t10 komenda drony: zero broadcastow, antena nietknieta")]
    public void Off()
    {
        Start();
        w.Tick("drony");
        Assert.False(World.Fld<bool>(p, "_callOn"));
        int writes = ship.Antennas.Sum(a => a.Writes);
        Fight();
        w.Sec(25);
        Assert.Empty(Calls);
        Assert.Equal(writes, ship.Antennas.Sum(a => a.Writes));
        w.Tick("Drony");
        w.Sec(1.2);
        Assert.NotEmpty(Calls);
        AssertLoud();
    }

    [Fact(DisplayName = "t10 drony w trakcie wolania: anteny wracaja od razu")]
    public void OffDuringTheCall()
    {
        Start();
        Fight();
        w.Sec(2.2);
        int sent = Calls.Count;
        w.Tick("drony");
        AssertQuiet();
        w.Sec(20);
        Assert.Equal(sent, Calls.Count);
        AssertQuiet();
    }

    [Fact(DisplayName = "t10 czuwajacy zna stan komendy drony i po przejeciu przywraca antene, nie wola")]
    public void StandbyKnows()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Fight();
        w.Sec(2.2);
        w.Tick("drony", ship.Pb2);                       // passed on to the main one
        w.Sec(1.2);
        Assert.False(World.Fld<bool>(p, "_callOn"));
        Assert.False(World.Fld<bool>(second, "_callOn"));
        AssertQuiet();
        int sent = Calls.Count;
        w.Destroy(ship.Pb);
        w.Sec(12);
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.Equal(sent, Calls.Count);
        AssertQuiet();
    }

    // ---------------------------------------------------------------- left by the review of task 9

    [Fact(DisplayName = "t10 czujnik: Setup wlacza wykrywanie wrogow, zapis tylko przy roznicy")]
    public void SensorSeesFoes()
    {
        Start();
        Assert.True(ship.Sensor.Get<bool>("DetectEnemy"));
        int writes = ship.Sensor.Writes;
        w.Tick("odswiez");
        w.Sec(3);
        Assert.Equal(writes, ship.Sensor.Writes);
    }

    string Caption { get { return ship.Lcd.Get<List<VRage.Game.GUI.TextPanel.MySprite>>("Sprites").First(s => s.Data != null && s.Data.EndsWith(" km")).Data; } }

    [Fact(DisplayName = "t10 skaner: skale wybieraja wrogowie, daleki neutralny jej nie powieksza; bez wroga wszyscy")]
    public void FoesChooseTheScale()
    {
        Start();
        var far = At(8000, 0, 0);
        Target(ship.Gatlings[1], () => Info(8, far, Neutral));
        w.Sec(2);
        Assert.Equal("10 km", Caption);
        Seen(At(0, 0, 800));                             // below 85% of the smallest step
        w.Sec(2);
        Assert.Equal("1 km", Caption);
    }

    [Fact(DisplayName = "t10 skaner: wrog przy granicy skali nie przelacza jej tam i z powrotem")]
    public void ScaleDoesNotJump()
    {
        Start();
        var at = At(0, 0, 1100);
        Target(ship.Gatlings[0], () => Info(7, at, Foe));
        w.Sec(2);
        Assert.Equal("2 km", Caption);
        at = At(0, 0, 950);
        w.Sec(2);
        Assert.Equal("2 km", Caption);
        at = At(0, 0, 800);
        w.Sec(2);
        Assert.Equal("1 km", Caption);
    }

    [Fact(DisplayName = "t10 zniszczony LCD skanera: ten sam komunikat co przy braku")]
    public void DeadScanner()
    {
        Start();
        Assert.DoesNotContain("Brak ekranu skanera", w.Echo(ship.Pb));
        w.Destroy(ship.Lcd);
        w.Tick();
        Assert.Contains("Brak ekranu skanera", w.Echo(ship.Pb));
    }
}
