using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 16: the turrets attack the one target that the owner chose with "cel", also a neutral one.</summary>
public partial class Chosen18
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies, Neutral = MyRelationsBetweenPlayerAndBlock.Neutral,
        Nobody = MyRelationsBetweenPlayerAndBlock.NoOwnership;
    const MyDetectedEntityType Large = MyDetectedEntityType.LargeGrid, Small = MyDetectedEntityType.SmallGrid;

    /// <summary>Something a ray can hit. It flies straight on.</summary>
    class Thing
    {
        public long Id;
        public string Name = "Handlarz";
        public Vector3D At, Vel;
        public MyRelationsBetweenPlayerAndBlock Who = Neutral;
        public MyDetectedEntityType Type = Large;
        public double Born;
        public bool Hidden;                                           // no ray reaches it
    }

    readonly World w = new World();
    readonly Ship ship;
    readonly List<Thing> things = new List<Thing>();
    readonly List<object> rays = new List<object>();                  // double: straight ahead, that far; Vector3D: at a place
    readonly Dictionary<P, List<KeyValuePair<Vector3D, Vector3>>> tracked = new Dictionary<P, List<KeyValuePair<Vector3D, Vector3>>>();
    Thing ahead;                                                      // what stands before the nose
    Program p;

    public Chosen18()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Pit.V["IsMainCockpit"] = true;
        ship.Def.V["FleeTrigger"] = FleeTrigger.Always;
        ship.Sensor.F["DetectedEntities"] = a => null;
        foreach (var cam in ship.Cameras)
        {
            cam.V["AvailableScanRange"] = 9000.0;
            cam.F["CanScan"] = a => true;
            cam.F["Raycast"] = a =>
            {
                rays.Add(a[0]);
                if (a[0] is double) return ahead == null || Vector3D.Distance(Now(ahead), Nose) > (double)a[0] ? default(MyDetectedEntityInfo) : Info(ahead);
                var hit = things.FirstOrDefault(t => !t.Hidden && Vector3D.Distance(Now(t), (Vector3D)a[0]) < 40);
                return hit == null ? default(MyDetectedEntityInfo) : Info(hit);
            };
        }
        foreach (var gun in ship.Turrets)
        {
            var log = tracked[gun] = new List<KeyValuePair<Vector3D, Vector3>>();
            gun.F["TrackTarget"] = a => { log.Add(new KeyValuePair<Vector3D, Vector3>((Vector3D)a[0], (Vector3)a[1])); return null; };
        }
    }

    Vector3D Nose { get { return World.Matrix(ship.Pit).Translation; } }
    Vector3D Now(Thing t) { return t.At + t.Vel * (w.Time - t.Born); }

    MyDetectedEntityInfo Info(Thing t)
    {
        var at = Now(t);
        return new MyDetectedEntityInfo(t.Id, t.Name, t.Type, at, MatrixD.Identity, (Vector3)t.Vel, t.Who, new BoundingBoxD(at - 10, at + 10), 1);
    }

    Thing Put(double far, double right = 0, long id = 500, MyRelationsBetweenPlayerAndBlock who = Neutral, MyDetectedEntityType type = Large)
    {
        var m = World.Matrix(ship.Pit);
        var t = new Thing { Id = id, At = m.Translation + m.Forward * far + m.Right * right, Who = who, Type = type, Born = w.Time };
        things.Add(t);
        return t;
    }

    void Start(double sec = 8) { p = w.Boot(ship.Pb); w.Sec(sec); }

    // A neutral ship 1200 m ahead, chosen.
    Thing Choose(MyDetectedEntityType type = Large)
    {
        Start();
        ahead = Put(1200, type: type);
        w.Tick("cel");
        Assert.Equal(500, Lock);
        return ahead;
    }

    static T Of<T>(object contact, string field) { return (T)contact.GetType().GetField(field).GetValue(contact); }
    long Lock { get { var c = World.Fld<object>(p, "_lock"); return c == null ? 0 : Of<long>(c, "Id"); } }
    List<object> Contacts { get { return ((System.Collections.IEnumerable)World.Fld<object>(p, "_contacts")).Cast<object>().ToList(); } }
    string Said { get { return w.Echo(ship.Pb); } }
    string Panel { get { return w.Screen(ship.Pb).Get<string>("Text"); } }
    static int Resets(P gun) { return gun.Count("ResetTargetingToDefault"); }
    int[] AllResets { get { return ship.Turrets.Select(Resets).ToArray(); } }
    int Tracks { get { return tracked.Values.Sum(l => l.Count); } }
    static int ShootWrites(P gun) { return gun.Log.Count(x => x == "Shoot"); }
    string Combat { get { return string.Join("|", w.Screen(ship.Pit, 2).Get<List<MySprite>>("Sprites").Where(s => s.Type == SpriteType.TEXT && s.Data != null).Select(s => s.Data)); } }

    // Nothing is tracked any more, and every turret was given back once.
    void AssertFree(int[] resets)
    {
        Assert.Equal(0, Lock);
        Assert.Equal(resets.Select(x => x + 1), AllResets);
        int n = Tracks;
        w.Sec(2);
        Assert.Equal(n, Tracks);
        Assert.Equal(resets.Select(x => x + 1), AllResets);
    }

    [Theory(DisplayName = "t18 cel: neutralny statek przed dziobem zostaje celem, komunikat z nazwa i odlegloscia")]
    [InlineData(Large, Neutral, "duzy statek, neutralny")]
    [InlineData(Small, Nobody, "maly statek, neutralny")]
    [InlineData(Large, Foe, "duzy statek, wrog")]
    [InlineData(MyDetectedEntityType.CharacterHuman, Neutral, "postac, neutralny")]
    public void Taken(MyDetectedEntityType type, MyRelationsBetweenPlayerAndBlock who, string kind)
    {
        Start();
        ahead = Put(1200, who: who, type: type);
        rays.Clear();
        w.Tick(" CEL ");
        Assert.Equal(2500.0, Assert.Single(rays));
        Assert.Equal(500, Lock);
        Assert.Contains("CEL: Handlarz 1200 m, " + kind, Said);
        w.Sec(2);
        Assert.Contains("CEL: Handlarz 1200 m", Panel);
        w.Sec(12);                                                    // the rays keep it, a neutral person too
        Assert.Equal(500, Lock);
        Assert.Contains("CEL: Handlarz 1200 m", Panel);
    }

    [Fact(DisplayName = "t18 cel: drugi cel zastepuje poprzedni")]
    public void Replaced()
    {
        Choose();
        ahead = Put(900, 100, 501);
        w.Tick("cel");
        w.Sec(1);
        Assert.Equal(501, Lock);
        Assert.All(tracked.Values, l => Assert.InRange(Vector3D.Distance(l.Last().Key, Now(ahead)), 0, 0.01));
    }

    [Fact(DisplayName = "t18 cel z tylnego kokpitu tez dziala")]
    public void RearCockpit()
    {
        ship.Pit.V["IsUnderControl"] = false;
        ship.RearPit.V["IsUnderControl"] = true;
        Choose();
        w.Sec(15);
        Assert.Equal(500, Lock);
        // The front cockpit shot off: the script measures from the rear one.
        w.Destroy(ship.Pit);
        w.Tick("pusc");
        w.Tick("cel");
        Assert.Equal(500, Lock);
    }

    [Fact(DisplayName = "t18 cel: tylko kamera patrzaca w przod, ta z najwiekszym zasiegiem; za malo zasiegu: komunikat")]
    public void WhichCamera()
    {
        Start();
        foreach (var c in ship.Cameras) c.V["AvailableScanRange"] = c.Get<string>("CustomName").Contains("Camera Front") ? 300.0 : 9000.0;
        ship.Cameras[3].V["AvailableScanRange"] = 1500.0;
        Assert.Contains("Camera Front", ship.Cameras[3].Get<string>("CustomName"));
        ahead = Put(1200);
        int was = ship.Cameras[3].Count("Raycast");
        rays.Clear();
        w.Tick("cel");
        Assert.Equal(1500.0, Assert.Single(rays));
        Assert.Equal(was + 1, ship.Cameras[3].Count("Raycast"));
        Assert.Contains("kamera siega 1500 m", Said);
        Assert.Equal(500, Lock);
        // None is ready, or the server allows no such ray, or there is none: said, and the target stays as it is.
        ahead = Put(200, 0, 501);
        foreach (var c in ship.Cameras) c.F["CanScan"] = a => !(a[0] is double);
        w.Tick("cel");
        Assert.Contains("zadna kamera", Said);
        foreach (var c in ship.Cameras) { c.F["CanScan"] = a => true; c.V["AvailableScanRange"] = 0.0; }
        w.Tick("cel");
        Assert.Contains("zadna kamera", Said);
        w.Sec(3);
        Assert.Equal(500, Lock);
        foreach (var c in ship.Cameras) w.Destroy(c);
        w.Tick("cel");
        Assert.Contains("zadna kamera", Said);
    }

    [Fact(DisplayName = "t18 cel: wlasny statek, sojusznik i asteroida odrzucone, wiezyczki nietkniete")]
    public void Refused()
    {
        Start();
        var resets = AllResets;
        var bad = new[]
        {
            Put(20, 0, w.Grid.Get<long>("EntityId")),
            Put(600, 0, 601, MyRelationsBetweenPlayerAndBlock.Owner), Put(600, 0, 602, MyRelationsBetweenPlayerAndBlock.FactionShare),
            Put(600, 0, 603, MyRelationsBetweenPlayerAndBlock.Friends), Put(600, 0, 604, Nobody, MyDetectedEntityType.Asteroid),
            Put(600, 0, 605, Nobody, MyDetectedEntityType.Planet), Put(600, 0, 606, Nobody, MyDetectedEntityType.FloatingObject),
        };
        foreach (var t in bad)
        {
            ahead = t;
            w.Tick("cel");
            Assert.Equal(0, Lock);
            Assert.Contains("CEL: odmowa", Said);
            w.Sec(1);
        }
        Assert.Equal(0, Tracks);
        Assert.Equal(resets, AllResets);
        // One that is chosen stays when the next is refused.
        things.Clear();
        ahead = Put(1200);
        w.Tick("cel");
        ahead = Put(600, 300, 603, MyRelationsBetweenPlayerAndBlock.Friends);
        w.Tick("cel");
        Assert.Contains("CEL: odmowa", Said);
        w.Sec(1);
        Assert.Equal(500, Lock);
        Assert.Equal(resets, AllResets);
    }

    [Theory(DisplayName = "t18 cel w pustke i komenda pusc: cel puszczony, ResetTargetingToDefault na kazdej wiezyczce")]
    [InlineData("cel")]
    [InlineData("pusc")]
    public void LetGo(string command)
    {
        Choose();
        w.Sec(2);
        var resets = AllResets;
        ahead = null;
        w.Tick(command);
        Assert.Contains("CEL: puszczony", Said);
        AssertFree(resets);
        w.Tick(command);                                              // nothing to let go
        Assert.Contains("CEL: ", Said);
        Assert.DoesNotContain("puszczony", Said);
        Assert.Equal(resets.Select(x => x + 1), AllResets);
    }

    [Fact(DisplayName = "t18 z celem: kazda wiezyczka dostaje TrackTarget co najmniej 3 razy na sekunde z przewidziana pozycja")]
    public void Tracking()
    {
        Start();
        ahead = Put(1200);
        ahead.Vel = new Vector3D(60, -40, 30);
        w.Tick("cel");
        w.Sec(3);
        foreach (var l in tracked.Values) l.Clear();
        for (int i = 0; i < 60; i++)
        {
            w.Tick();
            foreach (var l in tracked.Values.Where(l => l.Count > 0))
            {
                Assert.InRange(Vector3D.Distance(l.Last().Key, Now(ahead)), 0, 0.5);
                Assert.Equal((Vector3)ahead.Vel, l.Last().Value);
            }
        }
        Assert.Equal(18, tracked.Count);
        Assert.All(tracked.Values, l => Assert.InRange(l.Count, 30, 60));
    }

    [Fact(DisplayName = "t18 wiezyczka z Ignore i zniszczona: bez TrackTarget")]
    public void LeftAlone()
    {
        P mine = ship.Gatlings[0], gone = ship.Artillery[0], hurt = ship.Assault[0], dark = ship.Assault[1];
        mine.V["CustomName"] = "moja Ignore";
        Start();
        ahead = Put(1200);
        w.Destroy(gone);
        hurt.V["IsFunctional"] = false;
        dark.V["IsWorking"] = false;
        w.Tick("cel");
        w.Sec(3);
        foreach (var t in new[] { mine, gone, hurt, dark }) Assert.Empty(tracked[t]);
        Assert.Equal(14, tracked.Values.Count(l => l.Count > 0));
        w.Tick("pusc");
        w.Sec(1);
        Assert.Equal(0, Resets(mine));
        Assert.Equal(0, mine.Writes);
        // Damaged or dark while the target is let go: it must not wake up tracking.
        Assert.Equal(2, Resets(hurt));
        Assert.Equal(2, Resets(dark));
    }

    [Fact(DisplayName = "t18 TargetNeutrals zostaje false; inny neutralny w zasiegu nie jest celem")]
    public void OnlyThatOne()
    {
        foreach (var t in ship.Turrets) { t.V["TargetNeutrals"] = true; t.V["IsAimed"] = true; }
        Start();
        ahead = Put(1200);
        var other = Put(700, 400, 501);
        var gun = ship.Artillery[1];                                  // both are in its range
        gun.V["HasTarget"] = true;
        gun.F["GetTargetedEntity"] = a => Info(other);
        w.Tick("cel");
        w.Sec(5);
        Assert.Equal(500, Lock);
        Assert.False(gun.Get<bool>("Shoot"));
        Assert.True(ship.Artillery[0].Get<bool>("Shoot"));
        Assert.All(ship.Turrets, t => Assert.False(t.Get<bool>("TargetNeutrals")));
        Assert.Contains(Contacts, c => Of<long>(c, "Id") == 501);
        Assert.All(tracked.Values, l => Assert.All(l, x => Assert.InRange(Vector3D.Distance(x.Key, Now(ahead)), 0, 0.5)));
    }

    [Fact(DisplayName = "t18 cel nie widziany przez LockLost: puszczony, wiezyczki wracaja do zwyklego celowania")]
    public void LostSight()
    {
        var t = Choose();
        w.Sec(3);
        var resets = AllResets;
        t.Hidden = true;
        w.Sec(9);
        Assert.Equal(500, Lock);
        w.Sec(2);
        Assert.Contains("zgubiony", Said);
        AssertFree(resets);
    }

    [Fact(DisplayName = "t18 cel widziany tylko wiezyczka albo czujnikiem: zostaje")]
    public void SeenByOthers()
    {
        var t = Choose();
        t.Hidden = true;
        ship.Gatlings[0].V["HasTarget"] = true;
        ship.Gatlings[0].F["GetTargetedEntity"] = a => Info(t);
        w.Sec(20);
        Assert.Equal(500, Lock);
        ship.Gatlings[0].V["HasTarget"] = false;
        ship.Sensor.F["DetectedEntities"] = a => { ((List<MyDetectedEntityInfo>)a[0]).Add(Info(t)); return null; };
        w.Sec(20);
        Assert.Equal(500, Lock);
    }

    [Theory(DisplayName = "t18 cel, ktory stal sie sojusznikiem albo nasz: puszczony od razu, nasz znika ze skanera")]
    [InlineData(MyRelationsBetweenPlayerAndBlock.FactionShare)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Owner)]
    public void Peace(MyRelationsBetweenPlayerAndBlock who)
    {
        foreach (var gun in ship.Turrets) gun.V["IsAimed"] = true;
        var t = Choose();
        w.Sec(1);
        var resets = AllResets;
        t.Who = who;
        w.Sec(0.5);
        Assert.Equal(0, Lock);
        AssertFree(resets);
        Assert.All(ship.Turrets, x => Assert.False(x.Get<bool>("Shoot")));
        if (who == MyRelationsBetweenPlayerAndBlock.Owner) Assert.Empty(Contacts);
    }

    [Fact(DisplayName = "t18 siatka celu przylaczona do statku: puszczony")]
    public void Merged()
    {
        Choose();
        w.Sec(1);
        var resets = AllResets;
        World.Fld<HashSet<long>>(p, "_grids").Add(500);
        w.Tick();
        AssertFree(resets);
    }

    [Fact(DisplayName = "t18 wiezyczka nazwana Ignore w trakcie celu: raz oddana, Shoot zgaszony, potem nietknieta")]
    public void IgnoredOnTheWay()
    {
        P gun = ship.Artillery[0], left = ship.Artillery[1];
        foreach (var t in ship.Turrets) t.V["IsAimed"] = true;
        left.V["CustomName"] = "x Ignore";
        Choose();
        w.Sec(2);
        Assert.True(gun.Get<bool>("Shoot"));
        int resets = Resets(gun);
        gun.V["CustomName"] = "moja Ignore";
        w.Tick();
        Assert.False(gun.Get<bool>("Shoot"));
        Assert.Equal(resets + 1, Resets(gun));
        int writes = gun.Writes, tracks = tracked[gun].Count;
        gun.V["Shoot"] = true;                                        // now by hand
        w.Sec(5);
        w.Tick("pusc");
        w.Sec(2);
        Assert.Equal(writes, gun.Writes);
        Assert.Equal(tracks, tracked[gun].Count);
        Assert.Equal(resets + 1, Resets(gun));
        Assert.Equal(0, left.Writes + Resets(left) + tracked[left].Count);
        // Without Ignore again: the next target is for it too.
        gun.V["CustomName"] = "moja [Cel]";
        gun.V["Shoot"] = false;
        w.Tick("cel");
        w.Sec(2);
        Assert.True(gun.Get<bool>("Shoot"));
    }

    [Fact(DisplayName = "t18 wiezyczka uszkodzona nazwana Ignore, zanim cel puszczony: tez oddana")]
    public void IgnoredWhileDamaged()
    {
        P gun = ship.Artillery[0];
        gun.V["IsAimed"] = true;
        Choose();
        w.Sec(2);
        int resets = Resets(gun);
        gun.V["IsFunctional"] = false;
        gun.V["CustomName"] = "moja Ignore";
        w.Tick("pusc");
        Assert.False(gun.Get<bool>("Shoot"));
        Assert.Equal(resets + 1, Resets(gun));
    }

    // s until any (or no) turret has Shoot on.
    double UntilShoot(bool on)
    {
        double t = w.Time;
        while (ship.Turrets.Any(x => x.Get<bool>("Shoot")) != on && w.Time - t < 20) w.Tick();
        return w.Time - t;
    }

    [Fact(DisplayName = "t18 stary IsAimed: bez Shoot przez pierwsze 0,5 s celu; zamiana celu gasi Shoot od razu, ten sam cel nie")]
    public void NoShotBeforeTheTurn()
    {
        foreach (var t in ship.Turrets) t.V["IsAimed"] = true;        // from the last thing it aimed at
        Choose();
        double from = w.Time;
        Assert.InRange(UntilShoot(true), 0.45, 1);
        w.Tick("cel");
        Assert.Contains(ship.Turrets, x => x.Get<bool>("Shoot"));
        ahead = Put(900, 100, 501);
        w.Tick("cel");
        Assert.Equal(501, Lock);
        Assert.All(ship.Turrets, x => Assert.False(x.Get<bool>("Shoot")));
        Assert.InRange(UntilShoot(true), 0.45, 1);
    }

    [Fact(DisplayName = "t18 wiezyczka, ktora dolacza w trakcie celu: Shoot dopiero po 0,5 s")]
    public void NoShotOfALateTurret()
    {
        var gun = ship.Artillery[0];
        gun.V["IsAimed"] = true;
        gun.V["IsWorking"] = false;
        Choose();
        w.Sec(3);
        gun.V["IsWorking"] = true;
        w.Sec(0.4);
        Assert.False(gun.Get<bool>("Shoot"));
        w.Sec(1);
        Assert.True(gun.Get<bool>("Shoot"));
    }

    [Fact(DisplayName = "t18 cel niewidoczny: Shoot gasnie po LockBlind 1,5 s, sledzenie trwa do LockLost, widoczny znow: Shoot wraca")]
    public void NoBlindFire()
    {
        foreach (var t in ship.Turrets) t.V["IsAimed"] = true;
        var target = Choose();
        w.Sec(2);
        Assert.InRange(UntilShoot(true), 0, 0);
        target.Hidden = true;
        Assert.InRange(UntilShoot(false), 1.3, 2);
        int tracks = Tracks;
        w.Sec(3);
        Assert.Equal(500, Lock);
        Assert.True(Tracks > tracks);
        w.Sec(3);
        target.Hidden = false;
        Assert.InRange(UntilShoot(true), 0, 0.5);
        w.Sec(8);
        Assert.Contains(LogLines, l => l.Contains("; ogien wstrzymany: cel niewidoczny"));
    }

    [Theory(DisplayName = "t18 promien do celu trafia w co innego: inny statek albo postac gasi Shoot od razu, wlasny kadlub nie")]
    [InlineData(Large, true)]
    [InlineData(MyDetectedEntityType.CharacterHuman, true)]
    [InlineData(MyDetectedEntityType.CharacterOther, true)]
    [InlineData(MyDetectedEntityType.Asteroid, false)]
    [InlineData(null, false)]                                         // the own hull
    public void SomebodyInTheWay(MyDetectedEntityType? type, bool held)
    {
        foreach (var t in ship.Turrets) t.V["IsAimed"] = true;
        var target = Choose();
        // A turret sees it all the time.
        ship.Gatlings[0].V["HasTarget"] = true;
        ship.Gatlings[0].F["GetTargetedEntity"] = a => Info(target);
        w.Sec(2);
        target.Hidden = true;
        var other = Put(1190, 0, type == null ? w.Grid.Get<long>("EntityId") : 777, Neutral, type ?? Large);
        w.Tick();
        w.Tick();                                                     // every other ray is for the target
        Assert.Equal(!held, ship.Artillery[0].Get<bool>("Shoot"));
        for (int i = 0; i < 40; i++) { w.Tick(); Assert.Equal(!held, ship.Artillery[0].Get<bool>("Shoot")); }
        if (held) { w.Sec(5); Assert.Contains(LogLines, l => l.Contains("; ogien wstrzymany: cos zaslania cel")); }
        things.Remove(other);
        target.Hidden = false;
        w.Sec(0.6);
        Assert.True(ship.Artillery[0].Get<bool>("Shoot"));
        Assert.Equal(500, Lock);
    }

    [Fact(DisplayName = "t18 blad skryptu i blad wiezyczki: zyroskopy i tak puszczone")]
    public void CrashOfATurret()
    {
        Choose();
        w.Sec(1);
        ship.Turrets.First().F["ResetTargetingToDefault"] = a => { throw new InvalidOperationException("oddanie"); };
        ship.Turrets.First().F["TrackTarget"] = a =>
        {
            foreach (var g in ship.Gyros) g.V["GyroOverride"] = true;     // as if the ship were being levelled
            throw new InvalidOperationException("wiezyczka");
        };
        Assert.Throws<InvalidOperationException>(() => w.Sec(1));
        Assert.All(ship.Gyros, g => Assert.False(g.Get<bool>("GyroOverride")));
    }

    [Theory(DisplayName = "t18 TrackTarget: stojacy cel 3 razy na sekunde, szybki w kazdym przebiegu, nowy cel od razu")]
    [InlineData(0, 30, 31)]
    [InlineData(3, 30, 31)]                                           // 0,5 m a run: the time counts
    [InlineData(100, 60, 60)]                                         // 17 m a run
    public void TrackingIsRare(double speed, int least, int most)
    {
        Start();
        ahead = Put(1200);
        ahead.Vel = World.Matrix(ship.Pit).Right * speed;
        w.Tick("cel");
        Assert.All(tracked.Values, l => Assert.Single(l));
        w.Sec(2);
        foreach (var l in tracked.Values) l.Clear();
        w.Sec(10);
        Assert.All(tracked.Values, l => Assert.InRange(l.Count, least, most));
        ahead = Put(1200, 1, 501);
        foreach (int i in new[] { 0, 1 })                             // whichever run it comes in
        {
            foreach (var l in tracked.Values) l.Clear();
            ahead.Id += i;
            w.Tick("cel");
            Assert.All(tracked.Values, l => Assert.Single(l));
        }
    }

    [Fact(DisplayName = "t18 WALKA: powod odmowy i puszczenia widoczny, nazwa z przecinkiem bez zmian i z odlegloscia")]
    public void WordsOnTheCombatScreen()
    {
        Start();
        ahead = Put(1200);
        ahead.Name = "Handel, Spolka";
        w.Tick("cel");
        w.Sec(1.2);
        Assert.Contains("CEL: Handel, Spolka 1200 m", Combat);
        Assert.DoesNotContain("duzy statek", Combat);
        Assert.Contains("CEL: Handel, Spolka 1200 m, duzy statek, neutralny", Panel);
        w.Sec(7);
        Assert.Contains("CEL: Handel, Spolka 1200 m (wycelowane 0/18)", Combat);
        var friend = Put(600, 300, 603, MyRelationsBetweenPlayerAndBlock.Friends);
        ahead = friend;
        w.Tick("cel");
        w.Sec(1.2);
        Assert.Contains("CEL: odmowa, swoj", Combat);
        w.Tick("pusc");
        w.Sec(1.2);
        Assert.Contains("CEL: puszczony, brak celu", Combat);
        w.Sec(6);
        Assert.Contains(LogLines, l => l.Contains("; Handel, Spolka 1200 m; duzy statek; neutralny"));
    }

    [Fact(DisplayName = "t18 odpowiedz innej komendy nie zaslania linii CEL")]
    public void AnswerOfAnotherCommand()
    {
        Choose();
        w.Tick("skaner");
        Assert.Contains("Skaner wylaczony", Said);
        w.Sec(1.2);
        Assert.Contains("CEL: Handlarz 1200 m", Panel);
        Assert.Contains("CEL: Handlarz 1200 m", Combat);
        Assert.DoesNotContain("Skaner", Combat);
    }

    [Fact(DisplayName = "t18 pusc bez celu nie przyspiesza zapisu dziennika")]
    public void NothingToLetGo()
    {
        Choose();
        w.Sec(3);
        w.Tick("pusc");
        w.Sec(1);
        Assert.Contains("puszczony", LogLines.Last());
        int was = LogWrites;
        w.Tick("pusc");
        w.Sec(3);
        Assert.Equal(was, LogWrites);
    }

    [Theory(DisplayName = "t18 cel nie wypada z pelnej listy kontaktow i dostaje co najmniej co drugi promien")]
    [InlineData(true)]
    [InlineData(false)]
    public void Priority(bool scanner)
    {
        var t = Choose();
        var gun = ship.Gatlings[0];
        for (int i = 0; i < 40; i++)
        {
            var other = Put(2000, -2000 + i * 100, 1000 + i, Foe);
            other.Hidden = true;                                      // every ray at it misses: it waits for the next
            gun.V["HasTarget"] = true;
            gun.F["GetTargetedEntity"] = a => Info(other);
            World.Set(p, "_run", 600L + 6 * i + 5);                   // turrets are read in this run
            w.Tick();
        }
        gun.V["HasTarget"] = false;
        Assert.Equal(24, Contacts.Count);
        Assert.Equal(500, Lock);
        Assert.Contains(Contacts, c => Of<long>(c, "Id") == 500);
        if (!scanner) w.Tick("skaner");
        w.Sec(1);
        rays.Clear();
        w.Sec(10);
        bool[] at = rays.Select(r => Vector3D.Distance((Vector3D)r, Now(t)) < 1).ToArray();
        Assert.True(at.Count(x => x) >= 29);
        for (int i = 1; i < at.Length; i++) Assert.True(at[i] || at[i - 1]);
        if (scanner) Assert.Contains(false, at); else Assert.DoesNotContain(false, at);     // the scanner switched off: rays at the chosen one only
    }

    [Fact(DisplayName = "t18 nadal najwyzej jeden promien na przebieg")]
    public void OneRay()
    {
        Choose();
        var second = w.Boot(ship.Pb2);
        for (int i = 0; i < 6; i++)
        {
            var other = Put(2000, i * 200, 1000 + i, Foe);
            other.Hidden = true;
            var gun = ship.Turrets.ElementAt(i);
            gun.V["HasTarget"] = true;
            gun.F["GetTargetedEntity"] = a => Info(other);
        }
        w.Sec(2);
        foreach (var gun in ship.Turrets) gun.V["HasTarget"] = false;
        int most = 0;
        for (int i = 0; i < 120; i++)
        {
            rays.Clear();
            w.Tick(i % 5 == 0 ? "cel" : "");
            if (i % 5 == 0) Assert.IsType<double>(Assert.Single(rays));
            most = Math.Max(most, rays.Count);
        }
        Assert.Equal(1, most);
        // Two commands in one run: from the block that stands by, and its own.
        w.Tick("cel", ship.Pb2);
        rays.Clear();
        w.Tick("cel");
        Assert.Single(rays);
        Assert.False(World.Fld<bool>(second, "_main"));
    }

    [Theory(DisplayName = "t18 pilot wychodzi (away) albo zaczyna sie ucieczka: cel puszczony")]
    [InlineData(false)]
    [InlineData(true)]
    public void Leaving(bool flee)
    {
        // A Move block that the script must not touch flies the flee with the pilot aboard.
        if (flee) ship.Move.V["CustomName"] = "Move Ignore";
        ship.Move.V["Enabled"] = false;
        Choose();
        w.Sec(2);
        var resets = AllResets;
        if (flee)
        {
            ship.Move.V["Enabled"] = true;
            ship.Move.V["IsAutoPilotEnabled"] = true;
            ship.Move.V["CurrentWaypoint"] = new P(typeof(IMyAutopilotWaypoint)).O;
            w.Sec(2);
            Assert.Equal(500, Lock);                                  // a route set by hand is no flee
            ship.Def.V["IsFleeing"] = true;
            w.Tick();
        }
        else
        {
            ship.Pit.V["IsUnderControl"] = false;
            w.Sec(5);
            Assert.Equal(500, Lock);
            w.Sec(7);
        }
        AssertFree(resets);
        w.Tick("cel");
        Assert.Contains("CEL: ", Said);
        Assert.Equal(0, Lock);
    }

    [Theory(DisplayName = "t18 przejecie przez drugi blok: ResetTargetingToDefault na kazdej wiezyczce, cel zapomniany")]
    [InlineData(true)]
    [InlineData(false)]
    public void Takeover(bool chosen)
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        ahead = Put(1200);
        if (chosen) w.Tick("cel");
        w.Sec(2);
        var resets = AllResets;
        w.Destroy(ship.Pb);
        w.Sec(1);
        Assert.True(World.Fld<bool>(second, "_main"));
        p = second;
        AssertFree(resets);
    }

    [Fact(DisplayName = "t18 glowny blok wraca do czuwania: cel zapomniany, wiezyczki oddane")]
    public void StopsBeingMain()
    {
        var second = w.Boot(ship.Pb2);
        w.Sec(8);
        Assert.True(World.Fld<bool>(second, "_main"));
        ahead = Put(1200);
        w.Tick("cel");
        Assert.NotNull(World.Fld<object>(second, "_lock"));
        w.Sec(1);
        w.Boot(ship.Pb);
        w.Sec(2);
        Assert.False(World.Fld<bool>(second, "_main"));
        Assert.Null(World.Fld<object>(second, "_lock"));
        int n = Tracks;
        w.Sec(3);
        Assert.Equal(n, Tracks);
    }

    [Fact(DisplayName = "t18 cel i pusc dane czuwajacemu blokowi ida do glownego")]
    public void Forwarded()
    {
        Start();
        w.Boot(ship.Pb2);
        w.Sec(2);
        ahead = Put(1200);
        w.Tick("cel", ship.Pb2);
        w.Tick();
        Assert.Equal(500, Lock);
        w.Tick("Puść", ship.Pb2);
        w.Tick();
        Assert.Equal(0, Lock);
    }

    [Fact(DisplayName = "t18 start i Recompile: ResetTargetingToDefault raz na kazdej wiezyczce")]
    public void Restart()
    {
        p = w.Boot(ship.Pb);
        ahead = Put(1200);
        w.Tick("cel");                                                // the blocks are not set up yet
        Assert.Equal(0, Lock);
        Assert.Empty(rays);
        w.Sec(10);
        Assert.All(AllResets, n => Assert.Equal(1, n));
        w.Tick("cel");
        w.Sec(2);
        Start(10);
        Assert.All(AllResets, n => Assert.Equal(2, n));
        Assert.Equal(0, Lock);
        w.Tick("odswiez");                                            // no start: the target stays
        w.Tick("cel");
        w.Sec(5);
        Assert.Equal(500, Lock);
        Assert.All(AllResets, n => Assert.Equal(2, n));
    }

    [Fact(DisplayName = "t18 blad skryptu: wiezyczki nie zostaja w sledzeniu")]
    public void Crash()
    {
        Choose();
        w.Sec(1);
        var resets = AllResets;
        ship.Lcd.F["DrawFrame"] = a => { throw new InvalidOperationException("ekran"); };
        Assert.Throws<InvalidOperationException>(() => w.Sec(2));
        Assert.Equal(resets.Select(x => x + 1), AllResets);
    }

    // LockShoot is static readonly: a second copy of this assembly has its own, so that the other tests never see it off.
    [Fact(DisplayName = "t18 LockShoot = false: Shoot nigdy nie ruszony")]
    public void NeverShoots()
    {
        var type = Assembly.Load(File.ReadAllBytes(typeof(Chosen18).Assembly.Location)).GetType("Chosen18");
        type.GetMethod("ShootOff").Invoke(Activator.CreateInstance(type), null);
        Assert.True((bool)typeof(Program).GetField("LockShoot", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null));
    }

    // Run in the copy of the assembly only: no attribute, so it is no test.
    public void ShootOff()
    {
        typeof(Program).GetField("LockShoot", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
        foreach (var t in ship.Turrets) { t.V["IsAimed"] = true; t.V["Shoot"] = true; }
        Choose();
        w.Sec(5);
        Assert.All(tracked.Values, l => Assert.NotEmpty(l));
        w.Tick("pusc");
        w.Sec(2);
        Assert.All(ship.Turrets, t => Assert.Equal(0, ShootWrites(t)));
        Assert.All(ship.Turrets, t => Assert.True(t.Get<bool>("Shoot")));
    }

    [Theory(DisplayName = "t18 LockShoot: Shoot tylko gdy IsAimed i w zasiegu")]
    [InlineData(true, 1400, 1400, true)]
    [InlineData(true, 1401, 1400, false)]
    [InlineData(false, 100, 1400, false)]
    [InlineData(false, 1500, 1400, false)]
    public void MayShoot(bool aimed, double far, double range, bool shoot) { Assert.Equal(shoot, Program.TestMayShoot(aimed, far, range)); }

    [Fact(DisplayName = "t18 LockShoot = true: Shoot wlaczany tylko wycelowanym i w zasiegu, gaszony po starcie, puszczeniu i przejeciu")]
    public void Shoots()
    {
        P far = ship.Gatlings[0], near = ship.Artillery[0], turns = ship.Artillery[1], left = ship.Artillery[2], hit = ship.Assault[0], dark = ship.Assault[1];
        left.V["CustomName"] = "x Ignore";
        foreach (var t in ship.Turrets) { t.V["IsAimed"] = t != turns; t.V["Shoot"] = true; }
        Start();
        Assert.All(ship.Turrets, t => Assert.False(t.Get<bool>("Shoot")));       // the start clears what a dead block left on, with Ignore too
        left.V["Shoot"] = true;                                       // by hand
        ahead = Put(1200);
        w.Tick("cel");
        w.Sec(1);
        Assert.True(near.Get<bool>("Shoot") && hit.Get<bool>("Shoot") && dark.Get<bool>("Shoot"));
        Assert.False(far.Get<bool>("Shoot"));                         // 800 m
        Assert.False(turns.Get<bool>("Shoot"));
        int writes = near.Writes;
        dark.V["IsWorking"] = false;
        near.V["IsAimed"] = false;
        turns.V["IsAimed"] = true;
        w.Sec(1);
        Assert.False(near.Get<bool>("Shoot") || dark.Get<bool>("Shoot"));
        Assert.True(turns.Get<bool>("Shoot"));
        Assert.Equal(writes + 1, near.Writes);
        // Out of range.
        ahead.At += World.Matrix(ship.Pit).Forward * 500;             // 1400 m of the assault turrets, 2000 m of the artillery
        ahead.Id = 502;
        w.Tick("cel");
        w.Sec(1);
        Assert.False(hit.Get<bool>("Shoot"));
        Assert.True(turns.Get<bool>("Shoot"));
        w.Tick("pusc");
        foreach (var t in ship.Turrets) Assert.Equal(t == left, t.Get<bool>("Shoot"));
        // The main block dies while the turrets shoot.
        w.Tick("cel");
        w.Sec(1);
        Assert.True(turns.Get<bool>("Shoot"));
        w.Boot(ship.Pb2);
        w.Sec(1);
        w.Destroy(ship.Pb);
        w.Sec(1);
        Assert.All(ship.Turrets, t => Assert.False(t.Get<bool>("Shoot")));       // the one with Ignore too, once: who left it on is not known
        Assert.Equal(2, left.Writes);
    }

    [Theory(DisplayName = "t18 LockShoot = true: Shoot zgaszony, gdy cel puszczony w kazdy sposob")]
    [InlineData("cel")]
    [InlineData("pusc")]
    [InlineData("zgubiony")]
    [InlineData("away")]
    [InlineData("ucieczka")]
    [InlineData("czuwa")]
    [InlineData("blad")]
    public void ShootEnds(string how)
    {
        foreach (var t in ship.Turrets) t.V["IsAimed"] = true;
        if (how == "ucieczka") ship.Move.V["CustomName"] = "Move Ignore";
        Start();
        ahead = Put(700);
        w.Tick("cel");
        w.Sec(1);
        Assert.All(ship.Turrets, t => Assert.True(t.Get<bool>("Shoot")));
        Assert.All(ship.Turrets, t => Assert.Equal(1, ShootWrites(t)));
        if (how == "cel") { ahead = null; w.Tick("cel"); }
        else if (how == "pusc") w.Tick("pusc");
        else if (how == "zgubiony") { ahead.Hidden = true; w.Sec(11); }
        else if (how == "away") { ship.Pit.V["IsUnderControl"] = false; w.Sec(12); }
        else if (how == "ucieczka")
        {
            ship.Move.V["Enabled"] = true;
            ship.Move.V["IsAutoPilotEnabled"] = true;
            ship.Move.V["CurrentWaypoint"] = new P(typeof(IMyAutopilotWaypoint)).O;
            ship.Def.V["IsFleeing"] = true;
            w.Tick();
        }
        else if (how == "czuwa") { ship.Pb.V["CustomName"] = "PB Ignore"; w.Tick(); }
        else
        {
            ship.Lcd.F["DrawFrame"] = a => { throw new InvalidOperationException("ekran"); };
            Assert.Throws<InvalidOperationException>(() => w.Sec(2));
        }
        Assert.All(ship.Turrets, t => Assert.False(t.Get<bool>("Shoot")));
        w.Sec(2);
        Assert.All(ship.Turrets, t => Assert.Equal(2, ShootWrites(t)));
    }

    [Fact(DisplayName = "t18 linia CEL mowi, ile wiezyczek jest wycelowanych")]
    public void AimedCount()
    {
        foreach (var t in ship.Artillery) t.V["IsAimed"] = true;
        ship.Artillery[2].V["IsWorking"] = false;
        Choose();
        w.Sec(8);
        Assert.Contains("CEL: Handlarz 1200 m (wycelowane 2/18)", Panel);
        Assert.Contains("CEL: Handlarz 1200 m (wycelowane 2/18)", Combat);
    }

    [Fact(DisplayName = "t18 cel neutralny nie ustawia _foeT, nie wzywa dronow, nie zmienia swiatel")]
    public void NoFight()
    {
        var box = w.CargoOf(ship.Containers[0]);
        foreach (string kind in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm", "AntiPersonnelTurret_Mag" }) box.Add("AmmoMagazine", kind, 100);
        var t = Choose();
        w.Sec(2);
        double foe = World.Fld<double>(p, "_foeT");
        int lights = ship.Lights.Sum(l => l.Writes), calls = w.Sent.Count(s => s.Tag == "PaoloDrone.foe");
        ship.Gatlings[0].V["HasTarget"] = true;
        ship.Gatlings[0].F["GetTargetedEntity"] = a => Info(t);
        w.Sec(20);
        Assert.Equal(500, Lock);
        Assert.Equal(foe, World.Fld<double>(p, "_foeT"));
        Assert.True(foe < 0);
        Assert.False(p.TestFight);
        Assert.Equal(lights, ship.Lights.Sum(l => l.Writes));
        Assert.Equal(calls, w.Sent.Count(s => s.Tag == "PaoloDrone.foe"));
        Assert.All(ship.Antennas, a => Assert.Equal(1000f, a.Get<float>("Radius")));
        // It shoots back: the rule for a hit makes it a fight.
        w.Slim(ship.Gyros[1]).V["CurrentDamage"] = 100f;
        w.Sec(3);
        Assert.True(p.TestFight);
    }

    [Fact(DisplayName = "t18 skaner: wybrany cel ma znacznik; WALKA pokazuje CEL")]
    public void Marked()
    {
        Start();
        var other = Put(800, 500, 501);
        ship.Gatlings[0].V["HasTarget"] = true;
        ship.Gatlings[0].F["GetTargetedEntity"] = a => Info(other);
        w.Sec(2);
        Func<MySprite[]> rings = () => ship.Lcd.Get<List<MySprite>>("Sprites").Where(s => s.Data == "CircleHollow").Skip(2).ToArray();
        Assert.Empty(rings());                                        // the two of the grid
        Assert.DoesNotContain("CEL", Combat);
        Assert.DoesNotContain("CEL", Panel);
        ahead = Put(1200);
        w.Tick("cel");
        w.Sec(2);
        Assert.Equal(2, ship.Lcd.Get<List<MySprite>>("Sprites").Count(s => s.Data == "Circle"));
        var ring = Assert.Single(rings());
        Assert.Contains(ship.Lcd.Get<List<MySprite>>("Sprites"), s => s.Data == "Circle" && s.Position == ring.Position && s.Size.Value.X < ring.Size.Value.X);
        Assert.Contains("CEL: Handlarz 1200 m", Combat);
        w.Sec(10);
        Assert.Contains("CEL: Handlarz 1200 m", Combat);
        Assert.Contains("CEL: Handlarz 1200 m", Panel);
        w.Tick("pusc");
        w.Sec(2);
        Assert.Contains("CEL: puszczony", Combat);
        Assert.Empty(rings());
        w.Sec(6);
        Assert.DoesNotContain("CEL", Combat);
        Assert.DoesNotContain("CEL", Panel);
    }

    // ---------------------------------------------------------------- the log in the Custom Data of the scanner

    const string LogMark = "=== LF LOG CELU ===";
    string Data { get { return ship.Lcd.Get<string>("CustomData"); } }
    string[] LogLines { get { return Data.Substring(Data.IndexOf(LogMark) + LogMark.Length).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); } }
    int LogWrites { get { return ship.Lcd.Log.Count(x => x == "CustomData"); } }
    static string Rest(string line) { return line.Substring(line.IndexOf("; ") + 2); }      // without the time

    [Fact(DisplayName = "t18 log: start, cel, linie co 2 s z liczbami, rodzaje wiezyczek co 10 s, puszczenie")]
    public void LogNumbers()
    {
        var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
        try
        {
            ship.Lcd.V["CustomData"] = "moje\nnotatki";
            ship.Gatlings[0].V["Shoot"] = true;
            foreach (var t in ship.Artillery) { t.V["IsAimed"] = true; t.V["IsShooting"] = true; t.V["Azimuth"] = 0.5f; t.V["Elevation"] = -0.25f; }
            ship.Artillery[0].V["IsWorking"] = false;
            foreach (var t in ship.Turrets.Except(ship.Artillery)) t.V["Azimuth"] = 1f;
            Start();
            w.Sec(6);
            int all = ship.Turrets.Count(), guns = ship.Artillery.Count - 1;
            Assert.Equal("start; zwolnione " + all + "; Shoot bylo 1", Rest(Assert.Single(LogLines)));

            ahead = Put(1200);
            ahead.Vel = World.Matrix(ship.Pit).Right * 2.5;
            w.Tick("cel");
            Assert.Contains("log: ekran skanera", Said);
            w.Sec(13);
            var lines = LogLines.Select(Rest).ToList();
            Assert.StartsWith("moje\nnotatki\n" + LogMark + "\n", Data);
            string taken = Assert.Single(lines, l => l.Contains("; cel; "));
            foreach (string part in new[] { "Handlarz 1200 m; duzy statek; neutralny", "; cel; LargeGrid; Neutral; 1200.0 m; 2.5 m/s; kamera 2500.0 z 2500" }) Assert.Contains(part, taken);
            var states = lines.Where(l => l.Contains("; promienie ")).ToList();
            Assert.InRange(states.Count, 4, 7);
            string last = states.Last();
            Assert.StartsWith("120", last);
            Assert.Contains(" s temu, promien; promienie ", last);
            Assert.Contains("; sprawne " + (all - 1) + "; ", last);
            Assert.Contains("; HasTarget 0; IsAimed " + guns + "; Shoot " + guns + "; IsShooting " + guns, last);
            // Every ray at it hits: 6 in 2 s, half of the runs.
            var tries = last.Substring(last.IndexOf("promienie ") + 10).Split(';')[0].Split('/').Select(int.Parse).ToArray();
            Assert.InRange(tries[0], 5, 7);
            Assert.Equal(tries[0], tries[1]);
            var kinds = lines.Where(l => l.Contains("Azimuth")).ToList();
            Assert.Equal(ship.Turrets.Select(t => t.V["BlockDefinition"].ToString()).Distinct().Count() * 2, kinds.Count);
            string art = kinds.First(l => l.Contains("; sprawne " + guns + ";") && l.Contains("; IsAimed " + guns));
            Assert.Contains("; Range ", art);
            Assert.Contains("; IsShooting " + guns + "; Azimuth 28; Elevation -14", art);
            // In time order, one every 2 s.
            var at = LogLines.Where(l => l.Contains("; promienie ")).Select(l => double.Parse(l.Split(';')[0], System.Globalization.CultureInfo.InvariantCulture)).ToList();
            for (int i = 1; i < at.Count; i++) Assert.InRange(at[i] - at[i - 1], 1.9, 2.3);

            w.Tick("pusc");
            w.Sec(1);
            Assert.Equal("puszczony; brak celu; zwolnione " + all + "; Shoot bylo " + guns, Rest(LogLines.Last()));
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
    }

    [Fact(DisplayName = "t18 log: najwyzej LockLogMax linii, zapis najwyzej raz na 5 s i nie razem z promieniem")]
    public void LogBounds()
    {
        ship.Lcd.V["CustomData"] = "moje";
        Choose();
        double last = -100;
        int was = LogWrites, writes = 0;
        for (int i = 0; i < 6 * 150; i++)
        {
            rays.Clear();
            w.Tick();
            if (LogWrites == was) continue;
            Assert.Equal(was + 1, LogWrites);
            Assert.True(w.Time - last > 4.9, "zapis po " + (w.Time - last) + " s");
            Assert.Empty(rays);
            Assert.InRange(LogLines.Length, 1, 60);
            last = w.Time;
            was = LogWrites;
            writes++;
        }
        Assert.InRange(writes, 20, 31);
        Assert.Equal(60, LogLines.Length);
        Assert.StartsWith("moje\n" + LogMark + "\n", Data);
        Assert.DoesNotContain("start", Data);
        // The release is written soon, however short ago the last one was; then nothing more.
        while (LogWrites == was) w.Tick();
        w.Tick("pusc");
        w.Sec(1);
        Assert.Contains("puszczony", LogLines.Last());
        was = LogWrites;
        w.Sec(20);
        Assert.Equal(was, LogWrites);
    }

    [Theory(DisplayName = "t18 log: powod odmowy i puszczenia")]
    [InlineData("pusto", "nic przed dziobem; kamera 2500.0 z 2500")]
    [InlineData("swoj", "odmowa; swoj: Handlarz; LargeGrid; Friends; 700.0 m; 0.0 m/s; kamera 2500.0 z 2500")]
    [InlineData("skala", "odmowa; nie statek: Handlarz; Asteroid; NoOwnership; 700.0 m; 0.0 m/s; kamera 2500.0 z 2500")]
    [InlineData("kamera", "zadna kamera z przodu niegotowa; kamera 300.0 z 2500")]
    [InlineData("zgubiony", "puszczony; zgubiony")]
    [InlineData("away", "puszczony; brak pilota")]
    [InlineData("czuwa", "puszczony; czuwa")]
    public void LogReasons(string how, string line)
    {
        Start();
        ahead = Put(700);
        if (how == "pusto") ahead = null;
        if (how == "swoj") ahead.Who = MyRelationsBetweenPlayerAndBlock.Friends;
        if (how == "skala") { ahead.Type = MyDetectedEntityType.Asteroid; ahead.Who = Nobody; }
        if (how == "kamera") foreach (var c in ship.Cameras) { c.V["AvailableScanRange"] = 300.0; c.F["CanScan"] = a => false; }
        w.Tick("cel");
        if (how == "zgubiony") { ahead.Hidden = true; w.Sec(11); }
        if (how == "away") { ship.Pit.V["IsUnderControl"] = false; w.Sec(12); }
        if (how == "czuwa") { ship.Pb.V["CustomName"] = "PB Ignore"; w.Tick(); }
        w.Sec(6);
        Assert.Contains(LogLines, l => Rest(l).Contains(line));
    }

    [Fact(DisplayName = "t18 log: czuwajacy nie pisze, przejmujacy dopisuje do starego")]
    public void LogStandby()
    {
        Choose();
        var second = w.Boot(ship.Pb2);
        w.Sec(12);
        Assert.Empty(World.Fld<List<string>>(second, "_log"));
        Assert.Single(LogLines, l => l.Contains("zwolnione"));
        w.Destroy(ship.Pb);
        w.Sec(15);
        Assert.Contains(LogLines, l => l.Contains("; cel; "));
        Assert.Equal("przejecie; zwolnione " + ship.Turrets.Count() + "; Shoot bylo 0", Rest(LogLines.Last()));
    }

    [Fact(DisplayName = "t18 log: bez ekranu skanera nic sie nie psuje, linie sie nie zbieraja bez konca")]
    public void LogNoScreen()
    {
        w.Destroy(ship.Lcd);
        Choose();
        w.Sec(150);
        Assert.Equal(500, Lock);
        Assert.Equal("", Data);
        Assert.InRange(World.Fld<List<string>>(p, "_log").Count, 1, 60);
    }

    [Fact(DisplayName = "t18 LockLog = false: nic nie zapisane")]
    public void NoLog()
    {
        var type = Assembly.Load(File.ReadAllBytes(typeof(Chosen18).Assembly.Location)).GetType("Chosen18");
        type.GetMethod("LogOff").Invoke(Activator.CreateInstance(type), null);
    }

    // Run in the copy of the assembly only: no attribute, so it is no test.
    public void LogOff()
    {
        typeof(Program).GetField("LockLog", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
        Choose();
        Assert.DoesNotContain("log:", Said);
        w.Sec(12);
        w.Tick("pusc");
        w.Sec(6);
        Assert.Equal(0, LogWrites);
        Assert.Empty(World.Fld<List<string>>(p, "_log"));
    }
}
