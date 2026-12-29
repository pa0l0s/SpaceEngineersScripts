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

/// <summary>Task 14: the icon screens of the cockpits and of the survival kit.</summary>
public class Screens15
{
    // The screens of the cockpit, as in CONFIG. Keyboard is nobody's.
    const int Flight = 0, Energy = 1, Combat = 2, Keyboard = 3, Repair = 4, Gas = 5;
    static readonly int[] Used = { Flight, Energy, Combat, Repair, Gas };
    static readonly Color Red = new Color(255, 60, 45), Yellow = new Color(255, 200, 40), Green = new Color(60, 220, 90);

    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Screens15()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Pit.V["IsMainCockpit"] = true;                          // the script measures from this cockpit
        ship.Def.V["FleeTrigger"] = FleeTrigger.Always;
        foreach (var gun in ship.Turrets) foreach (var kind in w.CargoOf(gun).Accepts) if (w.CargoOf(gun).Items.Count == 0) w.CargoOf(gun).Add("AmmoMagazine", kind.SubtypeId, 100);
        w.CargoOf(ship.Reactors[0]).Add("Ingot", "Uranium", 12);
        w.CargoOf(ship.Containers[0]).Add("Ore", "Ice", 1500);
    }

    void Start(double sec = 12) { p = w.Boot(ship.Pb); w.Sec(sec); }

    static List<MySprite> Sprites(P s) { return s.Get<List<MySprite>>("Sprites"); }
    static MySprite[] Texts(P s) { return Sprites(s).Where(x => x.Type == SpriteType.TEXT && x.Data != null).ToArray(); }
    static string All(P s) { return string.Join("|", Texts(s).Select(x => x.Data)); }
    static MySprite Text(P s, string data) { return Assert.Single(Texts(s), x => x.Data == data); }
    P Pit(int i) { return w.Screen(ship.Pit, i); }
    P Rear(int i) { return w.Screen(ship.RearPit, i); }
    P Kit { get { return w.Screen(ship.SurvivalKit); } }
    static int Frames(P s) { return s.Count("DrawFrame"); }
    IEnumerable<P> Every { get { return Enumerable.Range(0, 6).SelectMany(i => new[] { Pit(i), Rear(i) }).Concat(new[] { Kit, ship.Lcd }); } }
    static void Untouched(P s) { Assert.Equal(0, s.Writes + Frames(s) + s.Count("WriteText")); }

    // An enemy straight ahead, that many m away.
    void Foe(double far)
    {
        var m = World.Matrix(ship.Pit);
        var at = m.Translation + m.Forward * far;
        var gun = ship.Gatlings[0];
        gun.V["HasTarget"] = true;
        gun.F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(77, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero,
            MyRelationsBetweenPlayerAndBlock.Enemies, new BoundingBoxD(at - 10, at + 10), 1);
    }

    [Fact(DisplayName = "t15 pilot siedzi: w ciagu 2 s kazdy ekran kokpitu ma ramke, LOT ma predkosc")]
    public void Seated()
    {
        w.Vel = World.Matrix(ship.Pit).Forward * 50;
        Start();
        var was = Used.Select(i => Frames(Pit(i))).ToArray();
        w.Sec(2);
        for (int k = 0; k < Used.Length; k++) Assert.InRange(Frames(Pit(Used[k])) - was[k], 1, 3);
        foreach (int i in Used) Assert.NotEmpty(Sprites(Pit(i)));
        Text(Pit(Flight), "LOT");
        Text(Pit(Flight), "50.0 m/s".Replace(".", System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator));
        Text(Pit(Energy), "ENERGIA");
        Text(Pit(Combat), "WALKA: spokoj");
        Text(Pit(Combat), "uzbrojona");
        Untouched(Pit(Keyboard));
    }

    [Fact(DisplayName = "t15 pilot siedzi: raz na sekunde, takze dlugo")]
    public void OnceASecond()
    {
        Start(30);
        var was = Used.Select(i => Frames(Pit(i))).ToArray();
        w.Sec(60);
        for (int k = 0; k < Used.Length; k++) Assert.InRange(Frames(Pit(Used[k])) - was[k], 59, 61);
    }

    [Fact(DisplayName = "t15 pusty fotel: ekrany rysowane raz na SlowSec, nie czesciej")]
    public void EmptySeat()
    {
        Start(40);
        var all = Used.Select(Rear).Concat(new[] { Kit }).ToArray();
        var was = all.Select(Frames).ToArray();
        w.Sec(60);
        for (int k = 0; k < all.Length; k++) Assert.Equal(2, Frames(all[k]) - was[k]);
        // Every other drawing begins with an empty sprite: the game sends no unchanged frame again.
        int n = Sprites(Kit).Count;
        w.Sec(30);
        Assert.Equal(1, Math.Abs(Sprites(Kit).Count - n));
    }

    [Theory(DisplayName = "t15 zaden przebieg nie rysuje wiecej niz 2 ekranow")]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoAtMost(bool both)
    {
        ship.RearPit.V["IsUnderControl"] = both;
        p = w.Boot(ship.Pb);
        int most = 0;
        for (int i = 0; i < 80 * 6; i++)
        {
            if (i == 300) Foe(1200);                                 // a new alarm
            int was = Every.Sum(s => Frames(s)), scan = Frames(ship.Lcd);
            w.Tick();
            int now = Every.Sum(s => Frames(s)) - was;
            most = Math.Max(most, now);
            if (Frames(ship.Lcd) > scan) Assert.Equal(1, now);       // not on top of the scanner
        }
        Assert.Equal(2, most);
        // Two pilots share what may be drawn: neither waits longer than 2 s.
        if (!both) return;
        var before = Used.SelectMany(i => new[] { Pit(i), Rear(i) }).Select(Frames).ToArray();
        w.Sec(20);
        var after = Used.SelectMany(i => new[] { Pit(i), Rear(i) }).Select(Frames).ToArray();
        for (int i = 0; i < after.Length; i++) Assert.InRange(after[i] - before[i], 10, 21);
    }

    [Fact(DisplayName = "t15 alarm: tytul LOT zmienia sie w tekst alarmu, od razu")]
    public void AlarmTitle()
    {
        Start();
        Text(Pit(Flight), "LOT");
        Foe(1200);
        w.Sec(1.5);
        Assert.Equal(Red, Sprites(Pit(Flight)).First(s => s.Data == "SquareSimple").Color);
        Text(Pit(Flight), "WALKA: wrog");
        Text(Rear(Flight), "WALKA: wrog");                           // the empty seat too, not only after SlowSec
        // Two alarms: together when the second one comes, then in turn.
        foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.1;
        var titles = new HashSet<string>();
        for (int i = 0; i < 60; i++) { w.Tick(); titles.Add(Texts(Pit(Flight))[0].Data); }
        Assert.Contains("Malo wodoru, WALKA: wrog", titles);
        Assert.Contains("Malo wodoru", titles);
        Assert.Contains("WALKA: wrog", titles);
        Assert.Equal("Malo wodoru, WALKA: wrog", Texts(Rear(Flight))[0].Data);
        Assert.DoesNotContain("LOT", titles);
    }

    [Fact(DisplayName = "t15 strzelanie nie przerysowuje pustego kokpitu co sekunde")]
    public void AmmoAlarmIsOne()
    {
        w.CargoOf(ship.Gatlings[0]).Items.Clear();
        w.CargoOf(ship.Gatlings[0]).Add("AmmoMagazine", "NATO_25x184mm", 40);
        foreach (var g in ship.Gatlings.Skip(1)) w.CargoOf(g).Items.Clear();
        Start(20);
        Assert.Equal("Malo amunicji", Texts(Rear(Flight))[0].Data);
        int was = Frames(Rear(Flight));
        for (int i = 0; i < 20; i++) { w.CargoOf(ship.Gatlings[0]).Add("AmmoMagazine", "NATO_25x184mm", -1); w.Sec(1); }
        Assert.InRange(Frames(Rear(Flight)) - was, 0, 1);
    }

    [Fact(DisplayName = "t15 GAZ: kafelek H2 wypelniony w polowie przy 50%, tekst \"50%\"")]
    public void GasTile()
    {
        foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.5;
        Start();
        var s = Pit(Gas);
        Assert.Equal(Green, Text(s, "50%").Color.Value);             // yellow below twice LowH2, red below it
        var boxes = Sprites(s).Where(x => x.Data == "SquareSimple").Take(2).ToArray();      // the tile, what it is filled with
        Assert.Equal(boxes[0].Size.Value.Y / 2, boxes[1].Size.Value.Y, 1);
        Assert.Equal(boxes[0].Position.Value.Y + boxes[0].Size.Value.Y / 2, boxes[1].Position.Value.Y + boxes[1].Size.Value.Y / 2, 1);   // from the bottom
        Text(s, "100%");
        Assert.Contains("IconHydrogen", Sprites(s).Select(x => x.Data));
        Assert.Contains("IconOxygen", Sprites(s).Select(x => x.Data));
        Assert.Contains("1" + System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator + "5 t", All(s));
        Text(s, "12 kg");
    }

    [Fact(DisplayName = "t15 WALKA: amunicja ponizej LowAmmo na czerwono; wrog 1200 m: odleglosc na ekranie")]
    public void CombatScreen()
    {
        foreach (var g in ship.Artillery) w.CargoOf(g).Items.Clear();
        w.CargoOf(ship.Artillery[0]).Add("AmmoMagazine", "LargeCalibreAmmo", 30);
        Start();
        Foe(1200);
        w.Sec(3);
        var s = Pit(Combat);
        Assert.Equal(Red, Text(s, "30").Color.Value);
        Assert.Equal(Green, Text(s, "600").Color.Value);             // 6 Gatling turrets with 100 each
        Text(s, "WALKA: WROG");
        Text(s, "1200 m, kontakty 1");
        // The lowest first.
        var icons = Sprites(s).Where(x => x.Data != null && x.Data.StartsWith("MyObjectBuilder_AmmoMagazine/")).OrderBy(x => x.Position.Value.X).Select(x => x.Data.Split('/')[1]);
        Assert.Equal(new[] { "LargeCalibreAmmo", "AntiPersonnelTurret_Mag", "MediumCalibreAmmo", "NATO_25x184mm" }, icons);
    }

    [Fact(DisplayName = "t15 NAPRAWA: _missing 7 na ekranie; nieznane: \"-\"")]
    public void RepairScreen()
    {
        ship.Projector.V["IsProjecting"] = true;
        ship.Projector.V["RemainingBlocks"] = 7;
        Start();
        Assert.Equal(-1, World.Fld<int>(p, "_missing"));
        // Tile 2 of 6: the text of the third column, upper row.
        Func<string> tile = () => Texts(Pit(Repair)).OrderBy(t => t.Position.Value.Y).Take(3).OrderBy(t => t.Position.Value.X).Last().Data;
        Assert.Equal("-", tile());
        Foe(1200);                                                   // welders and projector go on
        w.Sec(4);
        Assert.Equal(7, World.Fld<int>(p, "_missing"));
        Assert.Equal("7", tile());
        Assert.Equal("wl", Texts(Pit(Repair)).Where(t => t.Data == "wl").Select(t => t.Data).Single());
        Text(Pit(Repair), "-4040");                                  // the first part of Stock that lacks, under its picture
        Assert.Contains("MyObjectBuilder_Component/SteelPlate", Sprites(Pit(Repair)).Select(x => x.Data));
        w.Slim(ship.Lcd).V["CurrentDamage"] = 100f;
        w.Destroy(ship.Beacon);
        w.Sec(4);
        Assert.Equal(new[] { "1", "1" }, Texts(Pit(Repair)).OrderBy(t => t.Position.Value.Y).Take(3).OrderBy(t => t.Position.Value.X).Take(2).Select(t => t.Data));
        Text(Pit(Repair), "walka");                                  // damaged, but no drone may come now
    }

    [Fact(DisplayName = "t15 survival kit: ZAPASY STATKU, H2 O2 baterie lod")]
    public void KitScreen()
    {
        foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.8;
        ship.HydrogenTanks[1].V["Stockpile"] = true;
        ship.Batteries[0].V["Enabled"] = false;
        Start();
        Text(Kit, "ZAPASY STATKU"); Text(Kit, "H2 / STOCKPILE"); Text(Kit, "80%"); Text(Kit, "O2 / TLEN"); Text(Kit, "PRAD / NIE DZIALA"); Text(Kit, "LOD");
        Assert.Contains(" t", All(Kit));
        foreach (var x in Sprites(Kit).Where(x => x.Position.HasValue)) Assert.InRange(x.Position.Value.Y, 102.4f, 409.6f);
    }

    [Fact(DisplayName = "t15 Scr = -1: ten ekran nietkniety (ContentType bez zmian)")]
    public void ScreenLeftAlone()
    {
        p = w.Boot(ship.Pb);
        World.Fld<int[]>(p, "_scr")[2] = -1;                         // ENERGIA
        w.Sec(40);
        Untouched(Pit(Energy)); Untouched(Rear(Energy));
        Assert.NotEmpty(Sprites(Pit(Gas)));
    }

    [Fact(DisplayName = "t15 kokpit i kit z Ignore nietkniete")]
    public void Ignored()
    {
        ship.Pit.V["CustomName"] = "Control Seat Ignore";
        ship.SurvivalKit.V["CustomName"] = "Survival Kit Ignore";
        Start(40);
        for (int i = 0; i < 6; i++) Untouched(Pit(i));
        Untouched(Kit);
        Assert.NotEmpty(Sprites(Rear(Flight)));
    }

    [Fact(DisplayName = "t15 blok czuwajacy nie rysuje; po przejeciu rysuje w ciagu 2 s")]
    public void SecondBlock()
    {
        Start();
        var second = w.Boot(ship.Pb2);
        w.Sec(10);
        w.Halt(ship.Pb);
        int was = Every.Sum(s => Frames(s));
        w.Sec(3);                                                    // no sign of life, but not long enough
        Assert.False(World.Fld<bool>(second, "_main"));
        Assert.Equal(was, Every.Sum(s => Frames(s)));
        // The player's picture meanwhile: the new main block sets the kind of the screen itself.
        Pit(Flight).V["ContentType"] = ContentType.TEXT_AND_IMAGE;
        for (int i = 0; i < 200 && !World.Fld<bool>(second, "_setupDone"); i++)
        {
            Assert.Equal(was, Every.Sum(s => Frames(s)));
            w.Tick();
        }
        var before = Used.Select(i => Frames(Pit(i))).ToArray();
        w.Sec(2);
        for (int k = 0; k < Used.Length; k++) Assert.True(Frames(Pit(Used[k])) > before[k]);
        Assert.Equal(ContentType.SCRIPT, Pit(Flight).Get<ContentType>("ContentType"));
    }

    [Theory(DisplayName = "t15 CockpitScreens = false / KitScreen = false")]
    [InlineData(false, true, true, 5, 5, false)]                     // switched off: never
    [InlineData(true, true, false, 7, 5, true)]                      // somebody sits there
    [InlineData(true, false, true, 7, 5, true)]                      // after a start or a takeover
    [InlineData(true, false, false, 5, 5, true)]                     // its second of SlowSec
    [InlineData(true, false, false, 35, 5, true)]
    [InlineData(true, false, false, 5, 35, true)]                    // more cockpits than seconds
    [InlineData(true, false, false, 6, 5, false)]
    public void Switches(bool on, bool sits, bool all, int second, int mine, bool draws) { Assert.Equal(draws, Program.TestDue(on, sits, all, second, mine)); }

    [Fact(DisplayName = "t15 zniszczony kokpit albo kit w locie: brak wyjatku")]
    public void Destroyed()
    {
        Start();
        w.Destroy(ship.Pit); w.Destroy(ship.SurvivalKit);
        ship.RearPit.V["IsUnderControl"] = true;
        int kit = Frames(Kit), pit = Frames(Pit(Flight));
        w.Sec(40);
        Assert.Equal(kit, Frames(Kit)); Assert.Equal(pit, Frames(Pit(Flight)));
        Text(Rear(Flight), "predkosc");
        w.Destroy(ship.RearPit); w.Destroy(ship.Remote);
        foreach (var t in ship.HydrogenTanks) w.Destroy(t);
        w.Sec(40);
        w.Tick("odswiez");
        w.Sec(10);
    }

    [Fact(DisplayName = "t15 ekran programowalnego bloku: tekst jak dotad")]
    public void OwnScreen()
    {
        Start();
        var own = w.Screen(ship.Pb);
        Assert.StartsWith("LARGE FIGHTER", own.Get<string>("Text"));
        Assert.Contains("Predkosc 0 m/s", own.Get<string>("Text"));
        Assert.Equal(ContentType.TEXT_AND_IMAGE, own.Get<ContentType>("ContentType"));
        Assert.Equal(0, Frames(own));
        foreach (int i in Used) Assert.Equal(0, Pit(i).Count("WriteText"));
    }

    [Fact(DisplayName = "t15 LOT: przechyl i limit w grawitacji, ZA CIEZKI, tlumiki, poziomowanie")]
    public void FlightRows()
    {
        w.Grav = -World.Matrix(ship.Pit).Up * 9.81;
        w.Mass = w.BaseMass = 1.5e6;
        Start();
        Assert.Contains(" st.", All(Pit(Flight)));
        ship.Pit.V["DampenersOverride"] = false;
        w.Tick("poziom");
        w.Sec(2);
        Assert.Equal(2, Texts(Pit(Flight)).Count(t => t.Data == "WYL" && t.Color == Yellow));     // dampeners and assist
        Assert.Contains(" st.", All(Pit(Flight)));                   // with the assist off the pilot needs the angle most
        w.Mass = 1e9;
        w.Sec(3);
        Assert.Equal(2, Texts(Pit(Flight)).Count(t => t.Data == "ZA CIEZKI"));     // title and row
    }

    [Theory(DisplayName = "t15 wszystko miesci sie na widocznej czesci ekranu")]
    [InlineData(false)]
    [InlineData(true)]
    public void Fits(bool alarms)
    {
        if (alarms) { Foe(1200); foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.1; foreach (var b in ship.Batteries) b.V["CurrentStoredPower"] = 0.1f; }
        Start(16);
        foreach (var s in Used.Select(Pit).Concat(new[] { Kit }))
        {
            Vector2 size = s.Get<Vector2>("SurfaceSize"), low = (s.Get<Vector2>("TextureSize") - size) / 2, high = low + size;
            foreach (var x in Sprites(s).Where(x => x.Position.HasValue))
            {
                Vector2 at = x.Position.Value, half = x.Size.HasValue ? x.Size.Value / 2 : Vector2.Zero;
                if (x.Type == SpriteType.TEXT)
                {
                    // As the mock measures: 19.5 x 28.8 a letter.
                    float wide = x.Data.Length * 19.5f * x.RotationOrScale, left = at.X - (x.Alignment == TextAlignment.LEFT ? 0 : x.Alignment == TextAlignment.RIGHT ? wide : wide / 2);
                    Assert.True(left >= low.X - 0.5f && left + wide <= high.X + 0.5f, x.Data);
                    Assert.True(at.Y >= low.Y - 0.5f && at.Y + 28.8f * x.RotationOrScale <= high.Y + 0.5f, x.Data);
                }
                else
                {
                    Assert.True(at.X - half.X >= low.X - 0.5f && at.X + half.X <= high.X + 0.5f, x.Data);
                    Assert.True(at.Y - half.Y >= low.Y - 0.5f && at.Y + half.Y <= high.Y + 0.5f, x.Data);
                }
            }
            Assert.InRange(Sprites(s).Count, 5, 40);
        }
    }
    [Fact(DisplayName = "t15 ile obrazkow ma kazdy ekran: koszt rysowania nie rosnie")]
    public void SpriteCounts()
    {
        Foe(1200);
        Start(16);
        // With the empty sprite of every other frame: the most each one may have.
        int[] most = { 13, 16, 17, 19, 25, 17 };                     // LOT, ENERGIA, WALKA, NAPRAWA, GAZ, kit
        var screens = Used.Select(Pit).Concat(new[] { Kit }).ToArray();
        for (int i = 0; i < screens.Length; i++) Assert.True(Sprites(screens[i]).Count <= most[i], i + ": " + Sprites(screens[i]).Count);
    }
    // ---- review of task 14

    // The text of tile n (0..5); a tile draws its text last.
    MySprite Tile(int screen, int n) { return Texts(Pit(screen))[n]; }

    [Theory(DisplayName = "t15 generatory zniszczone, uszkodzone albo z Ignore: wyl, nie zielone")]
    [InlineData("gone")]
    [InlineData("damaged")]
    [InlineData("Ignore")]
    [InlineData("")]
    public void NoGenerators(string what)
    {
        foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = 0.5;
        foreach (var g in ship.Generators)
        {
            if (what == "gone") w.Destroy(g);
            if (what == "damaged") g.V["IsFunctional"] = false;
            if (what == "Ignore") g.V["CustomName"] = "O2/H2 Generator Ignore";
        }
        Start(45);                                                   // the kit is drawn once more after the start
        bool works = what == "";
        Assert.Equal(works ? "wl" : "wyl", Tile(Gas, 3).Data);
        Assert.Equal(works, Tile(Gas, 3).Color.Value == Green);
        Text(Kit, works ? "generator wl" : "generator wyl");
        Assert.Equal(works, World.Fld<bool>(p, "_genOn"));
    }

    [Fact(DisplayName = "t15 LOT: poziomowanie wlaczone, ale bezczynne: szare; pracuje: zielone; wylaczone: zolte")]
    public void LevellingRow()
    {
        w.Grav = -World.Matrix(ship.Pit).Up * 9.81;
        w.Mass = w.BaseMass = 1.5e6;
        Start();
        Func<MySprite> row = () => Texts(Pit(Flight)).Last();
        Assert.Equal("wl", row().Data); Assert.Equal(Green, row().Color.Value);
        ship.Connector.V["Status"] = MyShipConnectorStatus.Connected;
        w.Sec(2);
        Assert.Equal("wl", row().Data); Assert.Equal(new Color(110, 120, 125), row().Color.Value);
        w.Tick("poziom");
        w.Sec(2);
        Assert.Equal("WYL", row().Data); Assert.Equal(Yellow, row().Color.Value);
    }

    [Fact(DisplayName = "t15 NAPRAWA: czesci \"-\" przed pierwszym liczeniem ladunku; zly wpis Stock: ostrzezenie, nie ok")]
    public void PartsTile()
    {
        for (int i = 0; i < 700; i++) w.GiveCargo(w.Add<IMyCargoContainer>("More " + i), 1);    // one pass takes some 5 s
        Start(20);
        Assert.Equal("-4040", Tile(Repair, 4).Data);
        p.TestReadStock("SteelPlate:0");
        w.Sec(2);
        Assert.Equal("ok", Tile(Repair, 4).Data); Assert.Equal(Green, Tile(Repair, 4).Color.Value);
        p.TestReadStock("SteelPlate:0,NieMaTakiej:5");
        w.Sec(2);
        Assert.Equal("LISTA?", Tile(Repair, 4).Data); Assert.Equal(Yellow, Tile(Repair, 4).Color.Value);
        w.Tick("odswiez");
        w.Sec(2);
        Assert.False(World.Fld<bool>(p, "_counted"));
        Assert.Equal("-", Tile(Repair, 4).Data); Assert.Equal(new Color(110, 120, 125), Tile(Repair, 4).Color.Value);
    }

    [Fact(DisplayName = "t15 pusty fotel: dwa rysowania w jednym okresie SlowSec roznia sie pustym obrazkiem")]
    public void EverySecondDrawing()
    {
        Start(20);
        var s = Rear(Flight);
        var empty = new List<bool>();
        int was = Frames(s);
        for (int i = 0; i < 9 * 6; i++)
        {
            if (i % 12 == 0) foreach (var t in ship.HydrogenTanks) t.V["FilledRatio"] = i % 24 == 0 ? 0.1 : 0.8;     // the alarm comes and goes
            w.Tick();
            if (Frames(s) == was) continue;
            was = Frames(s);
            empty.Add(Sprites(s)[0].Data == null);
        }
        Assert.InRange(empty.Count, 4, 6);
        for (int i = 1; i < empty.Count; i++) Assert.NotEqual(empty[i - 1], empty[i]);
    }

    [Fact(DisplayName = "t15 kokpit z mniejsza liczba ekranow niz Scr: brak wyjatku, reszta narysowana")]
    public void SmallCockpit()
    {
        w.GiveScreens(ship.Pit, 2, new Vector2(256, 256), new Vector2(256, 192));
        Start(20);
        Assert.NotEmpty(Sprites(Pit(Flight)));
        Assert.NotEmpty(Sprites(Pit(Energy)));
        foreach (int i in Used) Assert.NotEmpty(Sprites(Rear(i)));
    }
}
