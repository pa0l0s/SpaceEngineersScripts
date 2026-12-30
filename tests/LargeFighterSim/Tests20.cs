using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

// Task 18: the findings of the second outside review. Each test stands beside those of the task it belongs to and uses their helpers.

public partial class Chosen18
{
    static bool Fires(P gun) { return gun.Get<bool>("Shoot"); }
    void AllAimed() { foreach (var t in ship.Turrets) t.V["IsAimed"] = true; }
    void Quiet() { Assert.All(ship.Turrets, t => Assert.False(Fires(t))); }

    // A neutral 700 m ahead, all 18 turrets shoot at it.
    Thing Firing(MyDetectedEntityType type = Large)
    {
        AllAimed();
        if (p == null) Start();
        ahead = Put(700, type: type);
        w.Tick("cel");
        w.Sec(1);
        Assert.All(ship.Turrets, t => Assert.True(Fires(t)));
        return ahead;
    }

    [Theory(DisplayName = "t20 cel stal sie sojusznikiem, komenda cel na niego: puszczony i Shoot zgaszony w tym samym przebiegu")]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Friends)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.FactionShare)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Owner)]
    public void ChosenAgainAsAFriend(MyRelationsBetweenPlayerAndBlock who)
    {
        var t = Firing();
        var resets = AllResets;
        t.Who = who;
        w.Tick("cel");
        Quiet();
        Assert.Contains("CEL: puszczony, sojusznik", Said);
        AssertFree(resets);
    }

    [Theory(DisplayName = "t20 cel-postac staje sie sojusznikiem, widzi to tylko czujnik albo wiezyczka: puszczony przy najblizszym odczycie")]
    [InlineData(true)]
    [InlineData(false)]
    public void AFriendInTheSensor(bool sensor)
    {
        var t = Firing(MyDetectedEntityType.CharacterHuman);
        if (sensor) ship.Sensor.F["DetectedEntities"] = a => { ((List<MyDetectedEntityInfo>)a[0]).Add(Info(t)); return null; };
        else { ship.Gatlings[0].V["HasTarget"] = true; ship.Gatlings[0].F["GetTargetedEntity"] = a => Info(t); }
        w.Sec(2);
        t.Hidden = true;
        w.Sec(3);
        Assert.Equal(500, Lock);
        t.Who = MyRelationsBetweenPlayerAndBlock.Friends;
        w.Sec(1);
        Assert.Equal(0, Lock);
        Quiet();
    }

    [Fact(DisplayName = "t20 wiezyczka celuje w inny statek: Shoot gasnie od razu, sledzenie zadane znowu, ogien 0,5 s po zgodnym celu")]
    public void AnotherTargetInTheGun()
    {
        var t = Firing();
        var other = Put(600, 400, 501, Foe);
        P gun = ship.Artillery[0];
        var seen = other;
        gun.F["GetTargetedEntity"] = a => Info(seen);
        gun.V["HasTarget"] = true;
        int tracks = tracked[gun].Count;
        w.Tick();
        Assert.False(Fires(gun));
        Assert.Equal(tracks + 1, tracked[gun].Count);
        Assert.InRange(Vector3D.Distance(tracked[gun].Last().Key, Now(t)), 0, 0.5);
        for (int i = 0; i < 18; i++)
        {
            w.Tick();
            Assert.All(ship.Turrets, x => Assert.Equal(x != gun, Fires(x)));
        }
        Assert.InRange(tracked[gun].Count - tracks, 9, 12);          // no more messages than for the others: 3 a second
        seen = t;
        w.Tick();                                                     // the first look without the other one: from here on it counts
        double from = w.Time;
        while (!Fires(gun) && w.Time - from < 5) w.Tick();
        Assert.InRange(w.Time - from, 0.499, 0.7);
        Assert.Equal(500, Lock);
    }

    // As the one in the ship, put in after the start of the scripts.
    P NewGun()
    {
        P like = ship.Artillery[0], gun = w.Add<IMyLargeMissileTurret>("Artillery Turret 9 [Cel]", "Position", new Vector3I(0, 12, 0), "Range", 800f, "MaxRange", 2000f, "IsAimed", true,
            "BlockDefinition", like.V["BlockDefinition"], "DefinitionDisplayNameText", "Artillery Turret");
        gun.F["TrackTarget"] = a => null;
        return gun;
    }

    [Fact(DisplayName = "t20 wiezyczka dobudowana po starcie drugiego bloku: przejecie czyta liste raz i ja zwalnia")]
    public void TheNewGunIsKnownAtTheTakeover()
    {
        int searches = w.Searches();
        Start();
        var second = w.Boot(ship.Pb2);
        Assert.Equal(searches + 3, w.Searches());                     // in each constructor, and in the first run of the main block
        var gun = NewGun();
        w.Tick("odswiez");
        w.Sec(8);
        Firing();
        Assert.True(Fires(gun));
        int resets = Resets(gun);
        searches = w.Searches();
        w.Destroy(ship.Pb);
        w.Sec(6);
        Assert.True(World.Fld<bool>(second, "_main"));
        Quiet();
        Assert.False(Fires(gun));
        Assert.Equal(resets + 1, Resets(gun));
        w.Sec(30);
        Assert.Equal(searches + 1, w.Searches());
    }

    [Fact(DisplayName = "t20 Ignore dopisane strzelajacej wiezyczce i utrata glownego: drugi raz gasi Shoot, nic wiecej")]
    public void IgnoredAtTheTakeover()
    {
        P gun = ship.Artillery[0], calm = ship.Artillery[1];
        calm.V["CustomName"] = "x Ignore";
        calm.V["IsAimed"] = true;
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        gun.V["IsAimed"] = true;
        ahead = Put(700);
        w.Tick("cel");
        w.Sec(1);
        Assert.True(Fires(gun));
        int resets = Resets(gun), writes = gun.Writes;
        gun.V["CustomName"] = "moja Ignore";
        w.Destroy(ship.Pb);
        w.Sec(6);
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.False(Fires(gun));
        Assert.Equal(resets, Resets(gun));
        Assert.Equal(writes + 1, gun.Writes);
        Assert.Equal(0, calm.Writes + Resets(calm));
        gun.V["Shoot"] = true;                                        // by hand: once was enough
        w.Sec(10);
        Assert.True(Fires(gun));
        Assert.Equal(writes + 1, gun.Writes);
    }

    [Theory(DisplayName = "t20 pusc, a pierwsza wiezyczka rzuca wyjatek: reszta zwolniona, skrypt dziala, ta jedna zwolniona pozniej")]
    [InlineData("ResetTargetingToDefault")]
    [InlineData("set_Shoot")]
    public void OneGunFails(string call)
    {
        Firing();
        P bad = ship.Turrets.First();
        var rest = ship.Turrets.Skip(1).ToArray();
        int[] resets = rest.Select(Resets).ToArray();
        bad.F[call] = a => { throw new InvalidOperationException("wiezyczka"); };
        w.Tick("pusc");
        Assert.All(rest, t => Assert.False(Fires(t)));
        Assert.Equal(call == "set_Shoot", Fires(bad));
        Assert.Equal(resets.Select(x => x + 1), rest.Select(Resets));
        w.Sec(3);
        bad.F.Remove(call);
        int was = Resets(bad);
        w.Sec(3);
        Assert.False(Fires(bad));
        Assert.Equal(was + 1, Resets(bad));
        Assert.Equal(resets.Select(x => x + 1), rest.Select(Resets));
    }

    [Theory(DisplayName = "t20 jedna wiezyczka przez jeden przebieg widzi cel jako sojusznika, kamera dalej jako neutralnego: puszczony od razu")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void OneFriendlyLook(int phase)
    {
        var t = Firing();
        var friend = new Thing { Id = 500, At = t.At, Born = t.Born, Who = MyRelationsBetweenPlayerAndBlock.Friends };
        var said = t;
        P gun = ship.Artillery[0];
        gun.F["GetTargetedEntity"] = a => Info(said);
        gun.V["HasTarget"] = true;
        while (World.Fld<long>(p, "_run") % 6 != phase) w.Tick();
        Assert.Equal(500, Lock);
        said = friend;
        w.Tick();
        said = t;
        Assert.Equal(0, Lock);
        Quiet();
        Assert.Contains("CEL: puszczony, sojusznik", Said);
        w.Sec(2);
        Assert.Equal(0, Lock);
        Quiet();
    }

    [Fact(DisplayName = "t20 drugi blok wylaczony od swojego startu, wlaczony po stracie glownego: nowa wiezyczka i ta z Ignore zgaszone")]
    public void TheFirstRunIsATakeover()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        ship.Pb2.V["Enabled"] = false;
        P gun = NewGun(), left = ship.Artillery[1];
        w.Tick("odswiez");
        w.Sec(8);
        Firing();
        Assert.True(Fires(gun));
        left.V["CustomName"] = "x Ignore";
        int resets = Resets(gun), others = Resets(left);
        w.Destroy(ship.Pb);
        ship.Pb2.V["Enabled"] = true;
        w.Tick();
        Assert.True(World.Fld<bool>(second, "_main"));
        Quiet();
        Assert.False(Fires(gun));
        w.Sec(6);
        Assert.Equal(resets + 1, Resets(gun));
        Assert.Equal(others, Resets(left));
    }

    [Fact(DisplayName = "t20 pusc, a nazwa pierwszej wiezyczki rzuca wyjatek: wszystkie zgaszone")]
    public void TheNameFails()
    {
        Firing();
        var resets = AllResets;
        ship.Turrets.First().F["get_CustomName"] = a => { throw new InvalidOperationException("nazwa"); };
        Record.Exception(() => { w.Tick("pusc"); w.Sec(1); });
        Quiet();
        Assert.All(AllResets.Zip(resets, (a, b) => a - b), n => Assert.InRange(n, 1, 2));
    }

    [Theory(DisplayName = "t20 przejecie, dwie strzelajace z Ignore: blad Shoot pierwszej albo listy blokow nie zostawia drugiej strzelajacej")]
    [InlineData(false)]
    [InlineData(true)]
    public void IgnoredAndAnError(bool list)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Firing();
        P bad = ship.Artillery[0], other = ship.Artillery[1];
        bad.V["CustomName"] = "a Ignore";
        other.V["CustomName"] = "b Ignore";
        int resets = Resets(bad) + Resets(other);
        if (list) BadList(); else bad.F["set_Shoot"] = a => { throw new InvalidOperationException("Shoot"); };
        w.Destroy(ship.Pb);
        var error = Record.Exception(() => w.Sec(6));
        Assert.Equal(list, error != null);
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.All(ship.Turrets, t => Assert.Equal(t == bad && !list, Fires(t)));
        Assert.Equal(resets, Resets(bad) + Resets(other));
    }

    [Fact(DisplayName = "t20 wiezyczka nieoddana po pusc: alarm na ekranie, a blad skryptu zaraz potem daje jej jeszcze jedna probe")]
    public void TheLastTry()
    {
        Firing();
        P bad = ship.Turrets.First();
        bad.F["ResetTargetingToDefault"] = a => { throw new InvalidOperationException("wiezyczka"); };
        w.Tick("pusc");
        w.Sec(2);
        Assert.Contains("WIEZYCZKA NIE ZWOLNIONA", Panel);
        while (World.Fld<long>(p, "_run") % 6 != 1) w.Tick();
        bad.F.Remove("ResetTargetingToDefault");
        int resets = Resets(bad);
        ship.Gyros[0].F["get_GyroOverride"] = a => { throw new InvalidOperationException("zyroskop"); };
        Assert.Throws<InvalidOperationException>(() => w.Tick());
        Assert.Equal(resets + 1, Resets(bad));
    }

    [Theory(DisplayName = "t20 przejecie, Shoot wiezyczki z Ignore nie daje sie zgasic: alarm i dalsze proby bez resetu, po udanej jest gracza")]
    [InlineData(1)]
    [InlineData(20)]
    public void IgnoredAndTriedAgain(int errors)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Firing();
        P bad = ship.Artillery[0];
        bad.V["CustomName"] = "a Ignore";
        int resets = Resets(bad), left = errors;
        bad.F["set_Shoot"] = a =>
        {
            if (left > 0) { left--; throw new InvalidOperationException("Shoot"); }
            bad.V["Shoot"] = a[0];
            return null;
        };
        w.Destroy(ship.Pb);
        w.Sec(7);
        Assert.True(World.Fld<bool>(second, "_main"));
        Func<bool> alarm = () => w.Screen(ship.Pb2).Get<string>("Text").Contains("WIEZYCZKA NIE ZWOLNIONA");
        Assert.Equal(errors > 1, alarm());
        Assert.Equal(errors > 1, Fires(bad));
        w.Sec(20);
        Assert.False(Fires(bad));
        Assert.False(alarm());
        Assert.Equal(resets, Resets(bad));
        bad.V["Shoot"] = true;                                        // by hand
        w.Sec(5);
        Assert.True(Fires(bad));
    }

    // An artillery turret that shoots, renamed with Ignore, whose Shoot fails while the main block is lost: the second block takes over.
    Program StuckAtTheTakeover(Func<bool> fails, out P gun)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(3);
        Firing();
        P bad = gun = ship.Artillery[0];
        bad.V["CustomName"] = "a Ignore";
        bad.F["set_Shoot"] = a =>
        {
            if (fails()) throw new InvalidOperationException("Shoot");
            bad.V["Shoot"] = a[0];
            return null;
        };
        w.Destroy(ship.Pb);
        return second;
    }

    [Fact(DisplayName = "t20 wiezyczka z Ignore czeka na zgaszenie, skrypt staje na innym bledzie: ostatnia proba, reszta bez resetu")]
    public void TheLastTryOfAnIgnoredOne()
    {
        bool stuck = true;
        P gun;
        StuckAtTheTakeover(() => stuck, out gun);
        w.Sec(7);
        Assert.Contains("WIEZYCZKA NIE ZWOLNIONA", w.Screen(ship.Pb2).Get<string>("Text"));
        Assert.True(Fires(gun));
        stuck = false;
        var resets = AllResets;
        ship.Gyros[0].F["get_GyroOverride"] = a => { throw new InvalidOperationException("zyroskop"); };
        Assert.Throws<InvalidOperationException>(() => w.Tick());
        Assert.False(Fires(gun));
        Assert.Equal(resets, AllResets);
    }

    [Fact(DisplayName = "t20 wiezyczka z Ignore czeka na zgaszenie, odswiez co 5 przebiegow: proba po sekundzie, nie po ustawianiu")]
    public void TriedAgainDuringTheSetup()
    {
        int left = 1;
        P gun;
        var second = StuckAtTheTakeover(() => left-- > 0, out gun);
        w.Tick();
        Assert.True(Fires(gun));
        int resets = Resets(gun);
        for (int i = 1; i <= 7; i++) w.Tick(i % 5 == 0 ? "odswiez" : "", ship.Pb2);
        Assert.False(Fires(gun));
        Assert.False(World.Fld<bool>(second, "_setupDone"));
        Assert.Equal(resets, Resets(gun));
    }

    [Theory(DisplayName = "t20 jedyny blok wraca po przerwie, wiezyczka z Ignore czeka na reset: dokonczony, alarm az do skutku")]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheOwedReset(bool longer, bool renamedInThePause)
    {
        Start();
        w.Boot(ship.Pb2);
        w.Sec(2);
        w.Destroy(ship.Pb2);
        Firing();
        P gun = ship.Artillery[0];
        bool stuck = !renamedInThePause;
        int done = 0;
        gun.F["ResetTargetingToDefault"] = a => { if (stuck) throw new InvalidOperationException("reset"); done++; return null; };
        if (!renamedInThePause)
        {
            gun.V["CustomName"] = "a Ignore";
            w.Tick("pusc");
            w.Sec(2);
            Assert.Contains("WIEZYCZKA NIE ZWOLNIONA", Panel);
        }
        ship.Pb.V["Enabled"] = false;
        w.Sec(8);
        gun.V["CustomName"] = "a Ignore";
        if (!longer) stuck = false;
        ship.Pb.V["Enabled"] = true;
        w.Sec(6);
        if (longer)
        {
            Assert.Contains("WIEZYCZKA NIE ZWOLNIONA", Panel);
            stuck = false;
            w.Sec(2);
        }
        Assert.Equal(1, done);
        Assert.False(Fires(gun));
        w.Sec(3);
        Assert.Equal(1, done);
        Assert.DoesNotContain("WIEZYCZKA NIE ZWOLNIONA", Panel);
    }

    [Fact(DisplayName = "t20 blad pierwszego TrackTarget po cel: wszystkie wiezyczki zgaszone")]
    public void TheFirstTrackFails()
    {
        Firing();
        w.Tick("pusc");
        w.Sec(2);
        foreach (var t in ship.Turrets) { t.V["Shoot"] = true; t.F["TrackTarget"] = a => { throw new InvalidOperationException("TrackTarget"); }; }
        Assert.Equal("TrackTarget", Assert.Throws<InvalidOperationException>(() => { w.Tick("cel"); w.Sec(1); }).Message);
        Assert.Equal(500, Lock);
        Quiet();
    }

    [Fact(DisplayName = "t20 glowny wraca po przerwie: wiezyczka z Ignore, ktora oddal juz drugi blok, bez drugiego resetu")]
    public void ComesBackToAnIgnoredOne()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Firing();
        ship.Pb.V["Enabled"] = false;
        w.Sec(7);
        Assert.True(World.Fld<bool>(second, "_main"));
        w.Tick("cel", ship.Pb2);
        w.Sec(2);
        P gun = ship.Artillery[0];
        Assert.True(Fires(gun));
        int resets = Resets(gun);
        gun.V["CustomName"] = "a Ignore";
        w.Sec(1);
        Assert.Equal(resets + 1, Resets(gun));
        w.Tick("pusc", ship.Pb2);
        ship.Pb.V["Enabled"] = true;
        w.Sec(3);
        Assert.True(World.Fld<bool>(p, "_main"));
        Assert.Equal(resets + 1, Resets(gun));
        Quiet();
    }

    void BadList() { w.CargoOf(ship.Gatlings[0]).Inv.F["GetAcceptedItems"] = a => { throw new InvalidOperationException("lista"); }; }

    [Fact(DisplayName = "t20 wyjatek w odswiez, gdy listy sa puste: wszystkie wiezyczki zwolnione")]
    public void TheListFails()
    {
        Firing();
        var resets = AllResets;
        BadList();
        Assert.Equal("lista", Assert.Throws<InvalidOperationException>(() => w.Tick("odswiez")).Message);
        Quiet();
        Assert.Equal(resets.Select(x => x + 1), AllResets);
    }

    [Fact(DisplayName = "t20 wyjatek w odswiez przy przejeciu: wiezyczki po poprzednim bloku i tak zwolnione")]
    public void TheListFailsAtTheTakeover()
    {
        Start();
        w.Boot(ship.Pb2);
        w.Sec(2);
        Firing();
        BadList();
        w.Destroy(ship.Pb);
        Assert.Throws<InvalidOperationException>(() => w.Sec(6));
        Quiet();
    }

    [Fact(DisplayName = "t20 zyroskop rzuca wyjatek takze przy zwalnianiu po bledzie: wiezyczki zwolnione, blad ten pierwszy")]
    public void TheGyroFailsTwice()
    {
        Firing();
        int n = 0;
        ship.Gyros[0].F["get_GyroOverride"] = a => { throw new InvalidOperationException("zyroskop " + ++n); };
        Assert.Equal("zyroskop 1", Assert.Throws<InvalidOperationException>(() => w.Sec(1)).Message);
        Quiet();
    }

    [Fact(DisplayName = "t20 pilot wyszedl, czujnik bez pradu: po 10 s cel puszczony, nowy odmowiony, Move nietkniety; pilot wraca: znow wolno")]
    public void NobodyKnownAboard()
    {
        Firing();
        int moves = ship.Move.Writes;
        ship.Pit.V["IsUnderControl"] = false;
        ship.Sensor.V["IsWorking"] = false;
        w.Sec(8);
        Assert.Equal(500, Lock);
        w.Sec(4);
        Assert.Contains("CEL: puszczony, brak pilota", Said);
        Assert.Equal(0, Lock);
        Quiet();
        w.Tick("cel");
        Assert.Contains("CEL: nie teraz", Said);
        Assert.Equal(0, Lock);
        Assert.Equal(moves, ship.Move.Writes);
        ship.Pit.V["IsUnderControl"] = true;
        w.Tick();
        w.Tick("cel");
        Assert.Equal(500, Lock);
        w.Sec(15);
        Assert.Equal(500, Lock);
    }
}

public partial class Flee5
{
    [Theory(DisplayName = "t20 odpiecie w tym samym kroku, w ktorym gasnie czujnik albo ktos wchodzi: Move ani razu nie wlaczony, ucieczka nie rusza")]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    public void UndockedInThatMoment(int step, bool dark)
    {
        ship.Connector.V["Status"] = MyShipConnectorStatus.Connected;
        Start();
        Leave();
        w.Sec(20);
        for (int i = 0; i < step; i++) w.Tick();                      // the sensor is asked once a second: any run of it
        Assert.True(World.Fld<bool>(p, "_away"));
        if (dark) ship.Sensor.V["IsWorking"] = false; else See(MyRelationsBetweenPlayerAndBlock.Owner, At(ship.Pit));
        ship.Connector.V["Status"] = MyShipConnectorStatus.Unconnected;
        int n = Switched;
        w.Tick();
        Assert.False(On);
        Fly(true);
        w.Sec(4);
        Assert.False(On);
        Assert.Equal(n, Switched);
        Assert.DoesNotContain("LECI", Screen);
    }
}

public partial class Flee5
{
    [Theory(DisplayName = "t20 Move czeka (gotowa), czujnik gasnie, zaraz potem Defensive ucieka: Move wylaczony, nic nie leci")]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 1)]
    [InlineData(1, 3)]
    public void DarkWhileItWaits(int step, int later)
    {
        Gone();
        w.Sec(8);
        for (int i = 0; i < step; i++) w.Tick();
        ship.Sensor.V["IsWorking"] = false;
        for (int i = 0; i < later; i++) { w.Tick(); Assert.False(On); }
        Fly(true);
        w.Tick();
        Assert.False(On);
        w.Sec(4);
        Assert.False(On);
        Assert.DoesNotContain("LECI", Screen);
    }

    [Theory(DisplayName = "t20 Move czeka, czujnik gasnie i glowny blok ginie, potem Defensive ucieka: Move wylaczony od pierwszego przebiegu drugiego")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(6)]
    public void DarkAtTheTakeover(int later)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        Leave();
        w.Sec(20);
        Assert.True(On);
        ship.Sensor.V["IsWorking"] = false;
        w.Destroy(ship.Pb);
        w.Tick();
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.False(On);
        for (int i = 0; i < later; i++) w.Tick();
        Fly(true);
        for (int i = 0; i < 24; i++) { w.Tick(); Assert.False(On); }
        Assert.DoesNotContain("LECI", w.Screen(ship.Pb2).Get<string>("Text"));
    }

    [Theory(DisplayName = "t20 pilot siada, gdy drugi blok jeszcze ustawia bloki: trasa reczna trwa; ucieczka i czekajacy Move wylaczone")]
    [InlineData(1, 0)]
    [InlineData(3, 0)]
    [InlineData(1, 1)]                                                // Defensive begins to flee before the pilot is back, and stops
    [InlineData(1, 2)]                                                // ... when the pilot is back
    [InlineData(1, 3)]                                                // Move only waits
    public void ThePilotIsBackDuringTheSetup(int runs, int what)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        if (what < 3) Route();
        Leave();
        w.Sec(15);
        Assert.True(On);
        w.Destroy(ship.Pb);
        for (int i = 0; i < runs; i++) w.Tick();
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.False(World.Fld<bool>(second, "_setupDone"));
        if (what == 1) { ship.Def.V["IsFleeing"] = true; w.Tick(); ship.Def.V["IsFleeing"] = false; }
        Sit();
        w.Tick();
        if (what == 2) { Assert.True(On); ship.Def.V["IsFleeing"] = true; w.Tick(); }
        Assert.Equal(what == 0, On);
        w.Sec(8);
        Assert.Equal(what == 0, On);
    }

    [Fact(DisplayName = "t20 Move czeka, czujnik dziala, glowny blok ginie: Move czeka dalej bez przerwy")]
    public void WaitsThroughATakeover()
    {
        Start();
        w.Boot(ship.Pb2);
        Leave();
        w.Sec(20);
        w.Destroy(ship.Pb);
        for (int i = 0; i < 40; i++) { w.Tick(); Assert.True(On); }
    }

    [Fact(DisplayName = "t20 lot trwa bez czujnika, przejmuje drugi blok: lot trwa dalej, po nim Move wylaczony")]
    public void DarkFlightAndATakeover()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        Leave();
        w.Sec(12);
        Fly(true);
        w.Sec(2);
        ship.Sensor.V["IsWorking"] = false;
        w.Sec(2);
        w.Destroy(ship.Pb);
        for (int i = 0; i < 60; i++) { w.Tick(); Assert.True(On); }
        Assert.True(World.Fld<bool>(second, "_main"));
        Fly(false);
        w.Sec(1);
        Assert.False(On);
    }
}

public partial class Call10
{
    // Right after a run in which turrets and Defensive were asked.
    void ToLook() { do w.Tick(); while (World.Fld<long>(p, "_run") % 6 != 0); }

    [Fact(DisplayName = "t20 drony wlaczone zaraz po odczycie, w ktorym zostal tylko Defensive z 8: wlasna pozycja, nie miejsce 7")]
    public void TheLookCountsNotTheTime()
    {
        Start();
        w.Tick("drony");
        Seen(At(0, 0, 900));
        ToLook();
        ToLook();
        Lose();
        Defensive(8);
        ToLook();
        Assert.Empty(Calls);
        w.Tick("drony");
        Assert.InRange(Vector3D.Distance(Own, Body(Assert.Single(Calls)).Item1), 0, 0.01);
    }

    [Fact(DisplayName = "t20 drony wlaczone zaraz po odczycie, w ktorym wiezyczka widzi 7: miejsce 7")]
    public void ThePlaceOfTheLastLook()
    {
        Start();
        w.Tick("drony");
        var at = At(0, 0, 900);
        Seen(at);
        ToLook();
        for (int i = 0; i < 4; i++) w.Tick();
        w.Tick("drony");
        Assert.InRange(Vector3D.Distance(at, Body(Assert.Single(Calls)).Item1), 0, 0.01);
    }
}

public partial class Roles2
{
    static void Later() { System.Threading.Thread.Sleep(40); }        // the version is the time of the computer

    [Fact(DisplayName = "t20 bloki nigdy nie pracuja razem: wygrywa pozniejsza komenda, nie ten, kto dostal ich wiecej")]
    public void TheLaterCommandWins()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        Power(ship.Pb2, false);
        w.IgcDead = true;                               // nothing waits for the one that is off
        foreach (string s in new[] { "poziom", "poziom", "skaner" }) { w.Tick(s, ship.Pb); w.Sec(1); }
        Power(ship.Pb, false);
        w.Tick();
        w.IgcDead = false;
        Power(ship.Pb2, true);
        w.Sec(10);
        Assert.True(Main(b));
        Later();
        w.Tick("drony", ship.Pb2);
        w.Sec(2);
        Power(ship.Pb, true);
        w.Sec(5);
        Assert.True(Main(a));
        Assert.Equal(AllBut(3), State(a));
        Assert.Equal(AllBut(3), State(b));
    }

    [Fact(DisplayName = "t20 Recompile glownego i jedna komenda: starszy stan drugiego jej nie cofa")]
    public void TheLaterCommandAfterARecompile()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        Power(ship.Pb, false);
        w.Sec(10);
        foreach (string s in new[] { "poziom", "poziom", "skaner" }) { w.Tick(s, ship.Pb2); w.Sec(1); }
        Power(ship.Pb2, false);
        Power(ship.Pb, true);
        a = w.Boot(ship.Pb);
        w.Sec(10);
        Later();
        w.Tick("drony", ship.Pb);
        w.Sec(1);
        Power(ship.Pb2, true);
        w.Sec(5);
        Assert.True(Main(a));
        Assert.Equal(AllBut(3), State(a));
        Assert.Equal(AllBut(3), State(b));
    }

    [Fact(DisplayName = "t20 glowny zniszczony zaraz po komendzie: jego ostatnie slowa dochodza mimo nowej listy blokow")]
    public void TheLastWords()
    {
        Program a, b;
        Both(out a, out b);
        w.Sec(10);
        w.Tick("drony", ship.Pb);
        w.Destroy(ship.Pb);
        w.Sec(2);
        Assert.True(Main(b));
        Assert.Equal(AllBut(3), State(b));
    }
}
