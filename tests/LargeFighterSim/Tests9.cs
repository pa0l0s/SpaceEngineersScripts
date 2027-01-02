using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 9: the picture of the scanner as plain logic. Screen: middle (256, 200), radii 200 x 80; y grows downward.</summary>
public class Unit9
{
    static readonly Vector2 Mid = new Vector2(256, 200);
    const float Rx = 200;

    // x right, y up, z forward, m.
    static Vector2[] Put(double x, double y, double z, double range = 2000, bool mirror = false)
    {
        Vector2 foot, tip;
        Program.TestProject(new Vector3D(x, y, z), range, Mid, Rx, mirror, out foot, out tip);
        return new[] { foot, tip };
    }

    static void Near(double x, double y, Vector2 at) { Assert.Equal(x, at.X, 1); Assert.Equal(y, at.Y, 1); }

    [Theory(DisplayName = "t9 rzut: stopa i punkt")]
    [InlineData(0, 0, 1000, 256, 160, 160)]          // ahead: above the middle
    [InlineData(0, 0, -1000, 256, 240, 240)]
    [InlineData(1000, 0, 0, 356, 200, 200)]          // to the right
    [InlineData(-1000, 0, 0, 156, 200, 200)]
    [InlineData(0, 1000, 0, 256, 200, 150)]          // over the ship: the point above the foot
    [InlineData(0, -1000, 0, 256, 200, 250)]
    [InlineData(500, 400, 1000, 306, 160, 140)]
    public void Projection(double x, double y, double z, double footX, double footY, double tipY)
    {
        var p = Put(x, y, z);
        Near(footX, footY, p[0]);
        Near(footX, tipY, p[1]);
    }

    [Fact(DisplayName = "t9 rzut: ScannerMirror odwraca lewo-prawo i nic wiecej")]
    public void Mirror()
    {
        var p = Put(500, 400, 1000, 2000, true);
        Near(206, 160, p[0]);
        Near(206, 140, p[1]);
    }

    [Theory(DisplayName = "t9 rzut: dalej niz zasieg na brzegu elipsy, w tym samym kierunku")]
    [InlineData(0, 0, 15000, 256, 120, 120)]
    [InlineData(15000, 0, 0, 456, 200, 200)]
    [InlineData(-30000, 0, 0, 56, 200, 200)]
    [InlineData(9000, 0, 12000, 376, 136, 136)]      // 3-4-5
    [InlineData(0, 15000, 0, 256, 200, 100)]         // straight up: the stalk ends at its full length
    [InlineData(0, -15000, 20000, 256, 120, 220)]
    public void Rim(double x, double y, double z, double footX, double footY, double tipY)
    {
        var p = Put(x, y, z, 10000);
        Near(footX, footY, p[0]);
        Near(footX, tipY, p[1]);
    }

    [Theory(DisplayName = "t9 skala: najmniejsza, ktora miesci najdalszy kontakt")]
    [InlineData(0, 1000)]
    [InlineData(1000, 1000)]
    [InlineData(1001, 2000)]
    [InlineData(1500, 2000)]
    [InlineData(4000, 5000)]
    [InlineData(6000, 10000)]
    [InlineData(15000, 10000)]
    public void Range(double far, double range) { Assert.Equal(range, Program.TestScanRange(far)); }

    [Theory(DisplayName = "t9 stan=: brak znaku zostawia to, co bylo")]
    [InlineData("stan=110", 2, true, false)]
    [InlineData("stan=001", 2, false, true)]
    [InlineData("stan=101", 1, true, false)]
    [InlineData("stan=11", 2, false, false)]
    [InlineData("stan=11", 2, true, true)]
    public void Flags(string data, int i, bool was, bool now) { Assert.Equal(now, Program.TestFlag(data, i, was)); }
}

/// <summary>Task 9: contacts, raycasts and the scanner on the mock ship.</summary>
public class Scanner9
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies, Neutral = MyRelationsBetweenPlayerAndBlock.Neutral;
    static readonly Vector2 Mid = new Vector2(256, 256);              // of the transparent LCD, 512 x 512

    readonly World w = new World();
    readonly Ship ship;
    readonly List<Vector3D> rays = new List<Vector3D>();
    Program p;

    public Scanner9() { ship = new Ship(w); ship.Pit.V["IsMainCockpit"] = true; }     // the script measures from this cockpit

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    T F<T>(string field) { return World.Fld<T>(p, field); }
    double Time { get { return F<double>("_time"); } }

    // The class Contact is private: its fields by reflection.
    List<object> Contacts { get { return ((System.Collections.IEnumerable)F<object>("_contacts")).Cast<object>().ToList(); } }
    static T Of<T>(object contact, string field) { return (T)contact.GetType().GetField(field).GetValue(contact); }
    long[] Ids { get { return Contacts.Select(c => Of<long>(c, "Id")).OrderBy(x => x).ToArray(); } }

    static MyDetectedEntityInfo Info(long id, Vector3D at, MyRelationsBetweenPlayerAndBlock who, Vector3D vel = default(Vector3D),
        MyDetectedEntityType type = MyDetectedEntityType.LargeGrid)
    {
        return new MyDetectedEntityInfo(id, "x", type, null, MatrixD.Identity, (Vector3)vel, who, new BoundingBoxD(at - 10, at + 10), 1);
    }

    static void Target(P turret, Func<MyDetectedEntityInfo> what)
    {
        turret.V["HasTarget"] = true;
        turret.F["GetTargetedEntity"] = a => what();
    }
    static void Lose(P turret) { turret.V["HasTarget"] = false; }

    // m from the cockpit: to the right, up, forward.
    Vector3D At(double right, double up, double forward)
    {
        var m = World.Matrix(ship.Pit);
        return m.Translation + m.Right * right + m.Up * up + m.Forward * forward;
    }

    void Seen(double right, double up, double forward, MyRelationsBetweenPlayerAndBlock who = Foe, int turret = 0, long id = 7)
    {
        var at = At(right, up, forward);
        Target(ship.Turrets.ElementAt(turret), () => Info(id + turret, at, who));
    }

    // Every ray is noted; the cameras for which can says so are able to scan.
    void Cameras(Func<int, bool> can, Func<Vector3D, MyDetectedEntityInfo> hit = null)
    {
        for (int i = 0; i < ship.Cameras.Count; i++)
        {
            int n = i;
            ship.Cameras[i].F["CanScan"] = a => can(n);
            ship.Cameras[i].F["Raycast"] = a =>
            {
                rays.Add((Vector3D)a[0]);
                return hit == null ? default(MyDetectedEntityInfo) : hit((Vector3D)a[0]);
            };
        }
    }

    List<MySprite> Sprites { get { return ship.Lcd.Get<List<MySprite>>("Sprites"); } }
    List<MySprite> Points { get { return Sprites.Where(s => s.Data == "Circle").ToList(); } }
    // The foot of a contact is the flat dash in its colour.
    Vector2 Foot(Color c) { return Assert.Single(Sprites, s => s.Data == "SquareSimple" && s.Color == c && s.Size.Value.X > s.Size.Value.Y).Position.Value; }
    string[] Texts { get { return Sprites.Where(s => s.Type == SpriteType.TEXT).Select(s => s.Data).ToArray(); } }

    // ---------------------------------------------------------------- contacts

    [Fact(DisplayName = "t9 wiezyczka z celem: kontakt o tym Id, pozycji i relacji")]
    public void FromTurret()
    {
        Start();
        var at = At(300, 0, 900);
        Target(ship.Gatlings[2], () => Info(77, at, Foe, new Vector3D(1, 2, 3), MyDetectedEntityType.SmallGrid));
        w.Sec(1.2);
        var c = Assert.Single(Contacts);
        Assert.Equal(77, Of<long>(c, "Id"));
        Assert.True(Vector3D.Distance(at, Of<Vector3D>(c, "Pos")) < 0.01);
        Assert.Equal(new Vector3D(1, 2, 3), Of<Vector3D>(c, "Vel"));
        Assert.Equal(Foe, Of<MyRelationsBetweenPlayerAndBlock>(c, "Rel"));
        Assert.Equal(MyDetectedEntityType.SmallGrid, Of<MyDetectedEntityType>(c, "Type"));
        Assert.InRange(Of<double>(c, "SeenT"), Time - 1.01, Time);
    }

    [Fact(DisplayName = "t9 dwie wiezyczki, ten sam cel: jeden kontakt")]
    public void SameTarget()
    {
        Start();
        var at = At(0, 0, 900);
        Target(ship.Gatlings[0], () => Info(77, at, Foe));
        Target(ship.Artillery[0], () => Info(77, at, Foe));
        w.Sec(3);
        Assert.Single(Contacts);
    }

    [Fact(DisplayName = "t9 wlasna konstrukcja i relacja Owner: brak kontaktu")]
    public void OwnIsNoContact()
    {
        var arm = w.NewGrid("arm", () => w.W);                        // on a rotor of the ship
        var light = w.Add<IMyInteriorLight>("On the arm", "CubeGrid", arm.O);
        light.F["IsSameConstructAs"] = a => true;
        Start();
        var at = At(0, 0, 900);
        Target(ship.Gatlings[0], () => Info(w.Grid.Get<long>("EntityId"), at, Foe));
        Target(ship.Gatlings[1], () => Info(arm.Get<long>("EntityId"), at, Foe));
        Target(ship.Gatlings[2], () => Info(77, at, MyRelationsBetweenPlayerAndBlock.Owner));
        w.Sec(3);
        Assert.Empty(Contacts);
        Assert.True(F<double>("_foeT") < 0);
    }

    [Fact(DisplayName = "t9 czujnik: wrog na pokladzie jest kontaktem i wrogiem, zaloga nie")]
    public void FromSensor()
    {
        Start();
        var who = MyRelationsBetweenPlayerAndBlock.FactionShare;
        ship.Sensor.F["DetectedEntities"] = a => { ((List<MyDetectedEntityInfo>)a[0]).Add(Info(5, At(0, 0, 5), who, default(Vector3D), MyDetectedEntityType.CharacterHuman)); return null; };
        w.Sec(2);
        Assert.Empty(Contacts);
        who = Foe;
        w.Sec(2);
        Assert.Equal(new long[] { 5 }, Ids);
        Assert.True(p.TestFight);
    }

    [Fact(DisplayName = "t9 rakieta: wrog, ale nie kontakt; asteroida: nic")]
    public void OnlyShipsAndPeople()
    {
        Start();
        Target(ship.Gatlings[0], () => Info(9, At(0, 0, 900), MyRelationsBetweenPlayerAndBlock.NoOwnership, default(Vector3D), MyDetectedEntityType.Asteroid));
        w.Sec(2);
        Assert.False(p.TestFight);
        Target(ship.Gatlings[0], () => Info(8, At(0, 0, 900), Foe, default(Vector3D), MyDetectedEntityType.Missile));
        w.Sec(2);
        Assert.True(p.TestFight);
        Assert.Empty(Contacts);
    }

    [Fact(DisplayName = "t9 kontakt bez potwierdzenia znika miedzy 20 a 22 s")]
    public void Forgotten()
    {
        Start();
        Seen(0, 0, 900);
        w.Sec(3);
        Lose(ship.Turrets.First());
        double seen = Of<double>(Contacts[0], "SeenT");
        while (Contacts.Count > 0 && Time < seen + 30) w.Tick();
        Assert.InRange(Time - seen, 20, 22);
    }

    [Fact(DisplayName = "t9 wrog ustawia _foeT, neutralny nie")]
    public void OnlyFoesAreFights()
    {
        Start();
        Seen(0, 0, 900, Neutral);
        w.Sec(3);
        Assert.Single(Contacts);
        Assert.True(F<double>("_foeT") < 0);
        Seen(0, 0, 900, Foe);
        w.Sec(1.2);
        Assert.InRange(F<double>("_foeT"), Time - 1.2, Time);
    }

    [Fact(DisplayName = "t9 pelna lista: wypada najdawniej potwierdzony, lista nie rosnie")]
    public void Bounded()
    {
        Start();
        long id = 100;
        var gun = ship.Gatlings[0];
        Target(gun, () => Info(id, At(0, 0, 900), Foe));
        for (int i = 0; i < 40; i++) { id = 100 + i; World.Set(p, "_run", 6L * i + 5); w.Tick(); }      // turrets are read in every run
        Assert.Equal(24, Contacts.Count);
        Assert.Equal(Enumerable.Range(116, 24).Select(x => (long)x), Ids);
    }

    [Fact(DisplayName = "t9 Nearest: najblizszy wrog, neutralny sie nie liczy; bez wroga null")]
    public void NearestFoe()
    {
        Start();
        Assert.Null(p.TestNearest());
        Seen(0, 0, 300, Neutral, 0);
        w.Sec(2);
        Assert.Null(p.TestNearest());
        Seen(0, 0, 1500, Foe, 1);
        Seen(900, 0, 0, Foe, 2);
        w.Sec(2);
        Assert.Equal(9, Of<long>(p.TestNearest(), "Id"));
    }

    // ---------------------------------------------------------------- raycasts

    [Fact(DisplayName = "t9 RayTick: Raycast wolany w Pos + Vel*dt z dokladnoscia 1 m, tylko na kamerze z CanScan == true")]
    public void RayAtThePrediction()
    {
        Start();
        Vector3D from = At(100, 50, 3000), vel = new Vector3D(80, -30, 55), last = from;
        double t0 = w.Time, seen = 0;                                 // where and when (clock of the script) the turret saw it last
        Target(ship.Gatlings[0], () => { last = from + vel * (w.Time - t0); seen = Time; return Info(7, last, Foe, vel); });
        Cameras(n => n == 4);
        w.Sec(3);
        Assert.Empty(rays);                                           // the turret confirms it
        Lose(ship.Gatlings[0]);
        int cast = 0;
        for (int i = 0; i < 60; i++)
        {
            rays.Clear();
            w.Tick();
            foreach (var r in rays) { cast++; Assert.InRange(Vector3D.Distance(r, last + vel * (Time - seen)), 0, 1); }
        }
        Assert.InRange(cast, 5, 10);                                  // once a second
        Assert.Equal(cast, ship.Cameras.Sum(c => c.Count("Raycast")));
        Assert.Equal(cast, ship.Cameras[4].Count("Raycast"));
    }

    [Fact(DisplayName = "t9 najwyzej jeden Raycast na przebieg")]
    public void OneRay()
    {
        Start();
        for (int i = 0; i < 6; i++) Seen(i * 100, 0, 3000, Foe, i);
        Cameras(n => true);
        w.Sec(2);
        foreach (var t in ship.Turrets) Lose(t);
        var aims = new HashSet<double>();
        for (int i = 0; i < 90; i++)
        {
            rays.Clear();
            w.Tick();
            Assert.True(rays.Count <= 1);
            foreach (var r in rays) aims.Add(Math.Round(Vector3D.Dot(r - At(0, 0, 0), World.Matrix(ship.Pit).Right)));
        }
        Assert.Equal(6, aims.Count);                                  // none starves while the others miss
    }

    [Fact(DisplayName = "t9 zadna kamera nie siega: brak Raycast, brak wyjatku")]
    public void NoCamera()
    {
        Start();
        Seen(0, 0, 900);
        Cameras(n => false);
        w.Sec(2);
        Lose(ship.Turrets.First());
        w.Sec(5);
        foreach (var c in ship.Cameras) w.Destroy(c);
        w.Sec(5);
        Assert.Empty(rays);
        Assert.Single(Contacts);
    }

    [Fact(DisplayName = "t9 kamera z wylaczonym raycastem jest pomijana i skrypt jej nie wlacza")]
    public void RaycastSwitchedOff()
    {
        Start();
        Seen(0, 0, 900);
        Cameras(n => true);
        foreach (var c in ship.Cameras) c.V["EnableRaycast"] = false;
        w.Sec(2);
        Lose(ship.Turrets.First());
        int writes = ship.Cameras.Sum(c => c.Writes);
        w.Sec(5);
        Assert.Empty(rays);
        Assert.Equal(writes, ship.Cameras.Sum(c => c.Writes));
    }

    [Fact(DisplayName = "t9 trafienie w cel odswieza SeenT; _foeT zostaje przy tym, co widza wiezyczki")]
    public void HitConfirms()
    {
        Start();
        Seen(0, 0, 3000);
        Cameras(n => true, at => Info(7, at, Foe));
        w.Sec(2);
        Lose(ship.Turrets.First());
        double foe = F<double>("_foeT");
        w.Sec(40);
        Assert.InRange(Of<double>(Assert.Single(Contacts), "SeenT"), Time - 1.5, Time);
        Assert.InRange(F<double>("_foeT"), foe, foe + 1.1);
    }

    [Fact(DisplayName = "t9 trafienie w cos innego dodaje nowy kontakt, nie odswieza celu")]
    public void HitAnother()
    {
        Start();
        Seen(0, 0, 3000);
        Cameras(n => true, at => Info(50, at, Neutral));
        w.Sec(2);
        Lose(ship.Turrets.First());
        w.Sec(5);
        Assert.Equal(new long[] { 7, 50 }, Ids);
        Assert.True(Time - Contacts.Where(c => Of<long>(c, "Id") == 7).Select(c => Of<double>(c, "SeenT")).Single() > 4);
    }

    // ---------------------------------------------------------------- the picture

    [Fact(DisplayName = "t9 rzut: wrog 1 km z przodu ma stope nad srodkiem ekranu; z prawej na prawo; nad statkiem punkt nad stopa")]
    public void Picture()
    {
        ship.Face(new Vector3D(1, 2, 3), Vector3D.CalculatePerpendicularVector(Vector3D.Normalize(new Vector3D(1, 2, 3))));
        Start();
        Seen(0, 0, 999);
        w.Sec(2);
        Assert.Equal(Mid, Assert.Single(Sprites, s => s.Data == "Triangle").Position.Value);
        Assert.InRange(Foot(Color.Red).Y, 100, Mid.Y - 50);
        Assert.InRange(Foot(Color.Red).X, Mid.X - 1, Mid.X + 1);
        Seen(999, 0, 0);
        w.Sec(2);
        Assert.InRange(Foot(Color.Red).X, Mid.X + 100, 512);
        Assert.InRange(Foot(Color.Red).Y, Mid.Y - 1, Mid.Y + 1);
        Seen(0, 999, 0);
        w.Sec(2);
        Assert.InRange(Foot(Color.Red).Y, Mid.Y - 1, Mid.Y + 1);
        Assert.InRange(Assert.Single(Points).Position.Value.Y, 100, Mid.Y - 50);
        Assert.Equal(new[] { "1 km", "Wrogow: 1" }, Texts);
    }

    [Theory(DisplayName = "t9 skala: najdalszy 1500 m daje 2000; 6000 m daje 10000; 15000 m rysowany na brzegu")]
    [InlineData(1500, "2 km")]
    [InlineData(6000, "10 km")]
    [InlineData(15000, "10 km")]
    public void Scale(double far, string text)
    {
        Start();
        Seen(0, 0, 200, Foe, 1);
        Seen(far, 0, 0);
        w.Sec(2);
        Assert.Equal(new[] { text, "Wrogow: 2" }, Texts);
        var rim = Sprites.Where(s => s.Data == "CircleHollow").Max(s => s.Position.Value.X + s.Size.Value.X / 2);
        if (far > 10000) Assert.Equal(rim, Points.Max(s => s.Position.Value.X), 1);
        else Assert.InRange(Points.Max(s => s.Position.Value.X), Mid.X + 50, rim - 1);
    }

    [Fact(DisplayName = "t9 kolory: wrog czerwony, neutralny bialy, sojusznik zielony; liczy sie tylko wrog")]
    public void Colours()
    {
        Start();
        Seen(0, 100, 900, Foe, 0); Seen(300, 100, 0, Neutral, 1); Seen(600, 100, 0, MyRelationsBetweenPlayerAndBlock.Friends, 2);
        w.Sec(2);
        Assert.Equal(new Color?[] { new Color(255, 0, 0), new Color(255, 255, 255), new Color(0, 255, 0) }, Points.Select(s => s.Color));
        Assert.Contains("Wrogow: 1", Texts);
    }

    [Fact(DisplayName = "t9 uklad miesci sie w widocznej czesci ekranu, takze szerokiego")]
    public void InsideTheScreen()
    {
        ship.Lcd.V["TextureSize"] = new Vector2(1024, 1024);
        ship.Lcd.V["SurfaceSize"] = new Vector2(1024, 512);
        Start();
        Seen(0, 15000, 15000, Foe, 0); Seen(0, -15000, -15000, Foe, 1); Seen(15000, 0, 0, Foe, 2); Seen(-15000, 0, 0, Foe, 3);
        w.Sec(2);
        Assert.Equal(new Vector2(512, 512), Assert.Single(Sprites, s => s.Data == "Triangle").Position.Value);
        foreach (var s in Sprites.Where(s => s.Size.HasValue && s.Position.HasValue))
        {
            Assert.InRange(s.Position.Value.X - s.Size.Value.X / 2, 0, 1024);
            Assert.InRange(s.Position.Value.X + s.Size.Value.X / 2, 0, 1024);
            Assert.InRange(s.Position.Value.Y - s.Size.Value.Y / 2, 256, 768);
            Assert.InRange(s.Position.Value.Y + s.Size.Value.Y / 2, 256, 768);
        }
    }

    [Fact(DisplayName = "t9 rysowanie co 0,5 s, pusty sprite co druga klatke, ekran przejety raz")]
    public void Frames()
    {
        Start();
        Assert.Equal(ContentType.SCRIPT, ship.Lcd.Get<ContentType>("ContentType"));
        Assert.Equal(Color.Black, ship.Lcd.Get<Color>("ScriptBackgroundColor"));
        int writes = ship.Lcd.Writes, frames = ship.Lcd.Count("DrawFrame");
        var counts = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            int was = ship.Lcd.Count("DrawFrame");
            w.Tick();
            if (ship.Lcd.Count("DrawFrame") > was) counts.Add(Sprites.Count);
        }
        Assert.Equal(20, counts.Count);
        Assert.Equal(writes, ship.Lcd.Writes);
        for (int i = 1; i < counts.Count; i++) Assert.Equal(1, Math.Abs(counts[i] - counts[i - 1]));
    }

    [Fact(DisplayName = "t9 pelna lista: najwyzej 80 sprite'ow")]
    public void Cost()
    {
        Start();
        long id = 100;
        Target(ship.Gatlings[0], () => Info(id, At(id, 400, 900), Foe));
        for (int i = 0; i < 40; i++) { id = 100 + i; World.Set(p, "_run", 6L * i + 5); w.Tick(); }
        w.Sec(0.6);
        Assert.Equal(24, Points.Count);
        Assert.InRange(Sprites.Count, 24 * 3, 80);
    }

    // ---------------------------------------------------------------- the screen and the command

    [Fact(DisplayName = "t9 ekran: panel z [Skaner] przed przezroczystym; Ignore zostaje w spokoju")]
    public void WhichScreen()
    {
        var tagged = w.Add<IMyTextPanel>("Moj [Skaner]");
        var ignored = w.Add<IMyTextPanel>("Ignore [Skaner]");
        Start();
        Assert.Same(tagged.O, F<object>("_scan"));
        Assert.NotEmpty(tagged.Get<List<MySprite>>("Sprites"));
        Assert.Empty(Sprites);
        Assert.Equal(0, ignored.Writes + ignored.Count("DrawFrame"));
    }

    [Fact(DisplayName = "t9 brak LCD: nic nie rzuca")]
    public void NoScreen()
    {
        ship.Lcd.V["CustomName"] = "Ignore LCD";
        Start();
        Seen(0, 0, 900);
        w.Sec(3);
        Assert.Single(Contacts);
        Assert.Equal(0, ship.Lcd.Writes + ship.Lcd.Count("DrawFrame"));
        Assert.Contains("Brak ekranu skanera", w.Echo(ship.Pb));
    }

    [Fact(DisplayName = "t9 LCD zniszczony w trakcie, kokpity tez: nic nie rzuca")]
    public void Lost()
    {
        Start();
        Seen(0, 0, 900);
        w.Sec(2);
        w.Destroy(ship.Pit); w.Destroy(ship.RearPit); w.Destroy(ship.Remote);
        w.Sec(2);
        Assert.DoesNotContain(Sprites, s => s.Data == "Circle");      // without a cockpit there are no directions: an empty screen, not an old one
        w.Destroy(ship.Lcd);
        int frames = ship.Lcd.Count("DrawFrame");
        w.Sec(2);
        Assert.Equal(frames, ship.Lcd.Count("DrawFrame"));
    }

    [Fact(DisplayName = "t9 komenda skaner wylacza rysowanie i Raycast, wrogowie licza sie dalej")]
    public void Command()
    {
        Start();
        Seen(0, 0, 900);
        Cameras(n => true);
        w.Sec(2);
        w.Tick("skaner");
        Assert.False(F<bool>("_scanOn"));
        w.Sec(1);
        Assert.DoesNotContain(Sprites, s => s.Data != null);          // wiped
        int frames = ship.Lcd.Count("DrawFrame");
        Assert.InRange(F<double>("_foeT"), Time - 1.2, Time);
        Lose(ship.Turrets.First());
        w.Sec(5);
        Assert.Equal(frames, ship.Lcd.Count("DrawFrame"));
        Assert.Empty(rays);
        w.Tick("Skaner");
        w.Sec(2);
        Assert.NotEmpty(Points);
        Assert.NotEmpty(rays);
    }

    [Theory(DisplayName = "t9 skaner wylaczony: obcy obraz znika po przerwie w pracy i po odswiez")]
    [InlineData(true)]
    [InlineData(false)]
    public void WipedAgain(bool pause)
    {
        Start();
        w.Tick("skaner");
        w.Sec(1);
        ship.Lcd.V["Sprites"] = new List<MySprite> { new MySprite(SpriteType.TEXTURE, "Circle") };        // the other block has drawn meanwhile
        w.Sec(1);
        Assert.Single(Points);
        if (pause) { ship.Pb.V["Enabled"] = false; w.Sec(1); ship.Pb.V["Enabled"] = true; }
        else w.Tick("odswiez");
        w.Sec(3);
        Assert.Empty(Points);
    }

    [Fact(DisplayName = "t9 czuwajacy zna stan komendy, nie rysuje; po przejeciu wymazuje ekran albo rysuje dalej")]
    public void Takeover()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(2);
        Seen(0, 0, 900);
        w.Sec(2);
        Assert.Empty((System.Collections.IEnumerable)World.Fld<object>(second, "_contacts"));
        w.Tick("skaner");
        w.Tick();
        Assert.False(World.Fld<bool>(second, "_scanOn"));
        w.Destroy(ship.Pb);                                           // before or after its last frame: the old picture must not stay
        w.Sec(8);
        Assert.True(World.Fld<bool>(second, "_main"));
        Assert.DoesNotContain(Sprites, s => s.Data != null);
        w.Tick("skaner", ship.Pb2);
        w.Sec(2);
        Assert.Single(Points);
    }
}
