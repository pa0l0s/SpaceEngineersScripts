using System;
using System.Linq;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI.Ingame;
using VRage.Utils;
using VRageMath;
using Xunit;

/// <summary>ShipReport on a ship whose numbers are worked out by hand in the comments.</summary>
public class ShipReport
{
    static MyDefinitionId El { get { return MyDefinitionId.Parse("MyObjectBuilder_GasProperties/Electricity"); } }      // World has to register the types first
    static readonly Base6Directions.Direction F = Base6Directions.Direction.Forward, B = Base6Directions.Direction.Backward, U = Base6Directions.Direction.Up, D = Base6Directions.Direction.Down;
    readonly World w = new World();
    readonly P pb, pit;

    public ShipReport()
    {
        pb = w.Add<IMyProgrammableBlock>("PB", "BlockDefinition", World.Def("MyProgrammableBlock", "LargeProgrammableBlock"));
        w.GiveScreens(pb, new Vector2(512, 512), new Vector2(512, 320));
        pit = w.Add<IMyCockpit>("Cockpit", "BlockDefinition", World.Def("Cockpit", "LargeBlockCockpit"));
        // 1000 t empty, 200 t of cargo, inventories x10: 1020 t in physics, 1200 t for a jump.
        pit.F["CalculateShipMass"] = a => new MyShipMass(1000e3f, 1200e3f, 1020e3f);
    }

    static void Sink(P b, float most)
    {
        var s = new MyResourceSinkComponent();
        s.Init(MyStringHash.NullOrEmpty, new MyResourceSinkInfo { ResourceTypeId = El, MaxRequiredInput = most, RequiredInputFunc = () => 0 }, null);
        var c = new MyEntityComponentContainer(null); c.Add(s);
        b.V["Components"] = c;
    }

    P Thrust(Base6Directions.Direction push, string sub, float n, string need)
    {
        // The nozzle looks the other way than the push: WorldMatrix.Backward is the push.
        var nose = Base6Directions.GetFlippedDirection(push);
        return w.Add<IMyThrust>("T", "BlockDefinition", World.Def("Thrust", sub), "MaxThrust", n, "DetailedInfo", "Typ: Silnik\nMaks. pobor: " + need + "\n",
            "Orientation", new MyBlockOrientation(nose, push == U || push == D ? F : U));
    }

    ScriptingClass.Program prog;
    string Run() { prog = w.Boot(pb); w.Tick("licz"); return w.Echo(pb); }
    void Later(int runs) { for (int i = 0; i < runs; i++) prog.Main("", UpdateType.Update100); }
    static string Line(string report, string start) { return report.Split('\n').First(l => l.StartsWith(start)); }
    static string[] Cells(string line) { return line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }

    [Fact(DisplayName = "przyspieszenie w kazda strone: jon w kosmosie i przy ziemi, atmosferyczny tylko przy ziemi")]
    public void Accelerates()
    {
        Thrust(F, "LargeBlockLargeThrust", 4320000, "33.60 MW");
        Thrust(U, "LargeBlockLargeHydrogenThrust", 7200000, "4.8 m\u00b3");
        Thrust(U, "LargeBlockLargeAtmosphericThrust", 6480000, "16.80 MW");
        string r = Run();
        Assert.Equal(new[] { "przod", "4.32", "4.24", "4.24", "4.32" }, Cells(Line(r, "przod ")));     // 4.32 MN / 1000 t, / 1020 t
        Assert.Equal("7.2", Cells(Line(r, "gora"))[1]);
        string air = r.Substring(r.IndexOf("PRZY ZIEMI"));
        Assert.Equal("0.86", Cells(Line(air, "przod"))[1]);                                          // ion: a fifth
        Assert.Equal("13.7", Cells(Line(air, "gora"))[1]);                                           // 7.2 + 6.48 = 13.68
        Assert.Contains("brak ciagu: tyl", r);
        Assert.Contains("pusty 1.39x", Line(r, "Ziemia"));                                           // 13.68 MN / 9.81 / 1000 t
        Assert.Contains("NIE WZLECI", Run2Heavy());
    }

    string Run2Heavy()
    {
        pit.F["CalculateShipMass"] = a => new MyShipMass(2000e3f, 2000e3f, 2000e3f);
        return Line(Run(), "Ziemia");
    }

    [Fact(DisplayName = "prad: reaktor starcza na bloki, z ciagiem tylko z bateria, uran z poboru")]
    public void Power()
    {
        Thrust(F, "LargeBlockLargeThrust", 4320000, "33.60 MW");
        w.Add<IMyReactor>("R", "BlockDefinition", World.Def("Reactor", "LargeBlockSmallGenerator"), "MaxOutput", 15f);
        w.Add<IMyBatteryBlock>("Bat", "BlockDefinition", World.Def("BatteryBlock", "LargeBlockBatteryBlock"), "MaxOutput", 24f, "MaxStoredPower", 3f);
        Sink(w.Add<IMyGyro>("G", "BlockDefinition", World.Def("Gyro", "LargeBlockGyro")), 1f);
        string r = Run();
        Assert.Contains("max 1 MW", r);
        Assert.EndsWith(" OK", Line(r, "bloki max:"));
        Assert.EndsWith("OK z bat. 9 min 11 s", Line(r, "+ ciag przod:"));                            // 3 MWh / (34.6 - 15) MW = 551 s
        Assert.Contains("15 kg/h, 30 min = 7.5 kg", r);                                               // the reactor gives all it has
        Assert.Contains("reaktory bez uranu", r);
    }

    [Fact(DisplayName = "railgun: 38 MW na sztuke, strzal co 61 s, brak pradu i braku amunicji nie przemilcza")]
    public void Railguns()
    {
        w.Add<IMyReactor>("R", "BlockDefinition", World.Def("Reactor", "LargeBlockLargeGenerator"), "MaxOutput", 50f);
        for (int i = 0; i < 2; i++)
            w.Add<IMySmallMissileLauncherReload>("Rail", "BlockDefinition", World.Def("SmallMissileLauncherReload", "LargeRailgun"));
        var c = w.GiveCargo(w.Add<IMyCargoContainer>("C", "BlockDefinition", World.Def("CargoContainer", "LargeBlockSmallContainer")), 156.25);
        c[0].Add("AmmoMagazine", "LargeRailgunAmmo", 20);
        string r = Run();
        Assert.Contains("ladowanie 76 MW, strzal co 61.2 s", r);                                      // 2 s of delay + 0.5 MWh / 38 MW / 0.8
        string fire = r.Substring(r.IndexOf("OGIEN CIAGLY"));
        Assert.Contains("BRAK 26 MW", fire);
        Assert.Contains("bez baterii strzal co ok. 1 min 32 s", fire);                               // 59.2 x 76 / 50 + 2: the delay does not stretch
        Assert.Contains("salwa 1.25 MWh = 1.25 kg uranu", fire);
        Assert.Contains("1634/s", r);                                                                // 2 x 50000 / 61.2 s
        Assert.Contains("10 min 14 s", Line(r, "Railgun duzy"));                                      // the 11th salvo: 2 + 10 x 61.2 s
        Assert.DoesNotContain("brak amunicji", r);
    }

    [Fact(DisplayName = "wodor, cargo i skok: mnoznik ekwipunku liczy sie do skoku, nie do lotu")]
    public void HydrogenCargoJump()
    {
        Thrust(F, "LargeBlockLargeHydrogenThrust", 7200000, "4.8 m\u00b3");
        Thrust(B, "LargeBlockLargeHydrogenThrust", 7200000, "4.8 m\u00b3");
        w.Add<IMyGasTank>("H", "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTank"), "Capacity", 4800000f, "FilledRatio", 0.5);
        w.GiveCargo(w.Add<IMyCargoContainer>("C", "BlockDefinition", World.Def("CargoContainer", "LargeBlockSmallContainer")), 1000);
        Sink(w.Add<IMyJumpDrive>("J", "BlockDefinition", World.Def("JumpDrive", "LargeJumpDrive"), "MaxStoredPower", 3f), 32f);
        string r = Run();
        Assert.Contains("16 min 40 s", Line(r, "pelne: ciag przod"));                                 // 4.8M L / 4800 L/s = 1000 s
        Assert.Contains("694 m, 13.9 s", r);                                                          // 100^2 / 2 / 7.2
        Assert.Contains("delta-v 7200 m/s, 0-100-0 x36", r);
        Assert.Contains("mnoznik x10", r);
        Assert.Contains("pelny 1290 t (do lotu)", r);                                                 // 1000 + (200 + 2700) / 10
        string jump = r.Substring(r.IndexOf("SKOK"));
        Assert.Equal("pusty 2000 km", Line(jump, "pusty"));                                           // 1250 t carried, no further than 2000
        Assert.Equal("pelny 641 km", Line(jump, "pelny"));                                            // 2000 * 1250 / 3900
        Assert.Contains("ladowanie 7 min 2 s", jump);                                                   // 3 / (32 * 0.8) h = 421.9 s
    }

    [Fact(DisplayName = "ekran PB: strony mieszcza sie, przewijaja same, numer zatrzymuje, nic poza PB nie jest zmieniane")]
    public void Screen()
    {
        var t = Thrust(F, "LargeBlockLargeThrust", 4320000, "33.60 MW");
        Run();
        var s = P.Of(((IMyProgrammableBlock)pb.O).GetSurface(0));
        string first = s.Get<string>("Text");
        Assert.StartsWith("[1/", first);
        float size = s.Get<float>("FontSize");
        var room = s.Get<Vector2>("SurfaceSize");
        Assert.True(first.Split('\n').Length * 28.8f * size <= room.Y);
        Later(5);
        Assert.StartsWith("[2/", s.Get<string>("Text"));
        prog.Main("1", UpdateType.Terminal);
        Later(20);
        Assert.StartsWith("[1/", s.Get<string>("Text"));
        Assert.Equal(0, t.Writes);
        Assert.Equal(0, pit.Writes);
        Assert.Contains("Uran=100", pb.Get<string>("CustomData"));
    }

    [Fact(DisplayName = "stacja bez masy: raport mowi co wpisac, z Masa= liczy")]
    public void Station()
    {
        w.Grid.V["IsStatic"] = true;
        pit.F["CalculateShipMass"] = a => new MyShipMass(0, 0, 0);
        Thrust(F, "LargeBlockLargeThrust", 4320000, "33.60 MW");
        string r = Run();
        Assert.Contains("wpisz Masa=", r);
        Assert.DoesNotContain("NaN", r);
        Assert.DoesNotContain("Infinity", r);
        pb.V["CustomData"] = "Masa=500";
        Assert.Equal("8.64", Cells(Line(Run(), "przod "))[1]);
    }

    [Fact(DisplayName = "goly statek: sam PB, zadnego wyjatku")]
    public void Bare()
    {
        pit.V["Closed"] = true; w.Blocks.Remove(pit);
        string r = Run();
        Assert.Contains("brak zrodla pradu", r);
        Assert.DoesNotContain("NaN", r);
    }

    [Fact(DisplayName = "zapas na 30 min: uran, wodor z silnikami H2, lod i magazynki; Ciag= zmniejsza")]
    public void Supplies()
    {
        Thrust(F, "LargeBlockLargeHydrogenThrust", 7200000, "4.8 m\u00b3");
        Thrust(F, "LargeBlockLargeThrust", 4320000, "33.60 MW");
        w.Add<IMyReactor>("R", "BlockDefinition", World.Def("Reactor", "LargeBlockSmallGenerator"), "MaxOutput", 60f);
        w.Add<IMyPowerProducer>("E", "BlockDefinition", World.Def("HydrogenEngine", "LargeHydrogenEngine"), "MaxOutput", 20f);
        w.Add<IMyGasTank>("H", "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTank"), "Capacity", 5000000f, "FilledRatio", 0.5);
        w.Add<IMySmallMissileLauncherReload>("Rail", "BlockDefinition", World.Def("SmallMissileLauncherReload", "LargeRailgun"));
        w.Add<IMyLargeGatlingTurret>("Gat", "BlockDefinition", World.Def("LargeGatlingTurret", ""));
        var c = w.GiveCargo(w.Add<IMyCargoContainer>("C", "BlockDefinition", World.Def("CargoContainer", "LargeBlockSmallContainer")), 156.25);
        c[0].Add("AmmoMagazine", "LargeRailgunAmmo", 20); c[0].Add("AmmoMagazine", "NATO_25x184mm", 200); c[0].Add("Ingot", "Uranium", 10); c[0].Add("Ore", "Ice", 50000);
        string s = Run(); s = s.Substring(s.IndexOf("ZAPAS"));
        Assert.Equal(new[] { "Uran", "kg", "30", "10", "20" }, Cells(Line(s, "Uran")));                 // 70.4 MW asked, 60 from the reactor: 30 MWh
        // 30 shots x 2 s of delay: for 1740 s the railgun loads and the engines give 11.6 MW = 1160 L/s. 4800 x 1800 + 1160 x 1740
        Assert.Equal(new[] { "Wodor", "tys.", "L", "10658", "2500", "8159" }, Cells(Line(s, "Wodor")));
        Assert.Contains("dobierz 358 t lodu", s);                                                     // (8004.5 - 1000) / 20
        Assert.Equal(new[] { "Railgun", "duzy", "mag", "30", "20", "10" }, Cells(Line(s, "Railgun")));  // 1800 / 61.21 = 29.4
        Assert.Equal(new[] { "Gatling", "mag", "114", "200", "-" }, Cells(Line(s, "Gatling")));         // a magazine in 11.9 + 4 s: 113.1
        pb.V["CustomData"] = "Ciag=0";
        s = Run(); s = s.Substring(s.IndexOf("ZAPAS"));
        Assert.Equal(new[] { "Uran", "kg", "19", "10", "9" }, Cells(Line(s, "Uran")));                  // 36.8 MW for the railgun only
        Assert.DoesNotContain("Wodor", s);
    }

    [Fact(DisplayName = "przeladowanie zastepuje odstep po ostatnim strzale: torpeda co 30 s, rakiety 4 na 5.6 s")]
    public void Reloading()
    {
        w.Add<IMySmallMissileLauncher>("Torp", "BlockDefinition", World.Def("SmallMissileLauncher", "LargeBlockTorpedoLauncher"));
        w.Add<IMySmallMissileLauncher>("Rak", "BlockDefinition", World.Def("SmallMissileLauncher", ""));
        string s = Run(); s = s.Substring(s.IndexOf("ZAPAS"));
        Assert.Equal(new[] { "Torpedy", "mag", "60", "0", "60" }, Cells(Line(s, "Torpedy")));
        Assert.Equal(new[] { "Rakiety", "mag", "1286", "0", "1286" }, Cells(Line(s, "Rakiety")));       // 3 x 1.2 + 2 s: 1800 / 5.6 x 4
    }

    [Fact(DisplayName = "magazynki: cale strzaly kazdej sztuki, nie suma srednich")]
    public void WholeShots()
    {
        pb.V["CustomData"] = "Minuty=1.5";
        for (int i = 0; i < 2; i++)
        {
            w.Add<IMySmallMissileLauncherReload>("Rail", "BlockDefinition", World.Def("SmallMissileLauncherReload", "LargeRailgun"));
            w.Add<IMyLargeGatlingTurret>("Gat", "BlockDefinition", World.Def("LargeGatlingTurret", ""));
        }
        string s = Run(); s = s.Substring(s.IndexOf("ZAPAS"));
        Assert.Equal("4", Cells(Line(s, "Railgun"))[3]);                                              // each at 2 and at 63 s
        Assert.Equal("12", Cells(Line(s, "Gatling"))[2]);                                             // 90 / 15.9 s: 5 magazines and a part of the 6th in each
    }

    [Fact(DisplayName = "czas amunicji: do pierwszego strzalu, na ktory brakuje pocisku")]
    public void FirstMissingShot()
    {
        for (int i = 0; i < 2; i++) w.Add<IMySmallMissileLauncherReload>("Rail", "BlockDefinition", World.Def("SmallMissileLauncherReload", "LargeRailgun"));
        var c = w.GiveCargo(w.Add<IMyCargoContainer>("C", "BlockDefinition", World.Def("CargoContainer", "LargeBlockSmallContainer")), 156.25);
        c[0].Add("AmmoMagazine", "LargeRailgunAmmo", 3);
        Assert.EndsWith("szt. 63.2 s", Line(Run().Split(new[] { "AMUNICJA" }, StringSplitOptions.None)[1], "Railgun"));
    }

    [Fact(DisplayName = "krotki ogien: ladowanie liczone do konca czasu, nie z calych cykli")]
    public void ShortFire()
    {
        pb.V["CustomData"] = "Minuty=1.5";
        w.Add<IMyPowerProducer>("E", "BlockDefinition", World.Def("HydrogenEngine", "LargeHydrogenEngine"), "MaxOutput", 40f);
        w.Add<IMySmallMissileLauncherReload>("Rail", "BlockDefinition", World.Def("SmallMissileLauncherReload", "LargeRailgun"));
        string s = Run(); s = s.Substring(s.IndexOf("ZAPAS"));
        Assert.Equal("327", Cells(Line(s, "Wodor"))[3]);                                              // 90 - 2 x 2 s, 3800 L/s
    }

    [Fact(DisplayName = "Ciag=50: paliwo liczone osobno dla ciagu i bez ciagu")]
    public void HalfPush()
    {
        pb.V["CustomData"] = "Ciag=50";
        Thrust(F, "LargeBlockLargeThrust", 4320000, "12.00 MW");
        w.Add<IMyReactor>("R", "BlockDefinition", World.Def("Reactor", "LargeBlockSmallGenerator"), "MaxOutput", 10f);
        w.Add<IMyPowerProducer>("E", "BlockDefinition", World.Def("HydrogenEngine", "LargeHydrogenEngine"), "MaxOutput", 5f);
        string s = Run(); s = s.Substring(s.IndexOf("ZAPAS"));
        Assert.Equal("180", Cells(Line(s, "Wodor"))[3]);                                              // 2 MW x 100 L/s x 900 s
        Assert.Equal("3", Cells(Line(s, "Uran"))[2]);                                                 // 10 MW x 0.25 h = 2.5
    }

    [Fact(DisplayName = "bateria prototech: laduje sie moca wejscia i z wlasna sprawnoscia")]
    public void ProtoBattery()
    {
        w.Add<IMyReactor>("R", "BlockDefinition", World.Def("Reactor", "LargeBlockLargeGenerator"), "MaxOutput", 48f);
        Sink(w.Add<IMyBatteryBlock>("Bat", "BlockDefinition", World.Def("BatteryBlock", "LargeBlockPrototechBattery"), "MaxOutput", 48f, "MaxStoredPower", 18f), 24f);
        Assert.Contains("ladowanie baterii 50 min 0 s", Run());
    }

    [Fact(DisplayName = "bez ciagu do tylu nie ma cykli 0-100-0")]
    public void NoBrakes()
    {
        Thrust(F, "LargeBlockLargeHydrogenThrust", 7200000, "4.8 m\u00b3");
        w.Add<IMyGasTank>("H", "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTank"), "Capacity", 4800000f, "FilledRatio", 1.0);
        string r = Run();
        Assert.Contains("delta-v 7200 m/s, bez hamowania", r);
        Assert.DoesNotContain("-0 x", r);
    }

    [Fact(DisplayName = "Run zostawia zatrzymana strone; numer spoza raportu wraca do przewijania")]
    public void HeldPage()
    {
        Thrust(F, "LargeBlockLargeThrust", 4320000, "33.60 MW");
        Run();
        var s = P.Of(((IMyProgrammableBlock)pb.O).GetSurface(0));
        prog.Main("2", UpdateType.Terminal);
        prog.Main("", UpdateType.Terminal);
        Later(20);
        Assert.StartsWith("[2/", s.Get<string>("Text"));
        prog.Main("99", UpdateType.Terminal);
        Assert.StartsWith("[1/", s.Get<string>("Text"));
        Later(5);
        Assert.StartsWith("[2/", s.Get<string>("Text"));
    }

    [Fact(DisplayName = "statek ze wszystkim: kazda linia miesci sie na ekranie (SHOW=plik zapisuje raport)")]
    public void Wide()
    {
        foreach (var d in new[] { F, B, U, D, Base6Directions.Direction.Left, Base6Directions.Direction.Right })
        {
            Thrust(d, "LargeBlockLargeThrust", 4320000 * 3, "100.80 MW");
            Thrust(d, "LargeBlockLargeHydrogenThrust", 7200000, "4.8 m\u00b3");
        }
        Thrust(U, "LargeBlockLargeAtmosphericThrust", 6480000, "16.80 MW");
        w.Add<IMyReactor>("R", "BlockDefinition", World.Def("Reactor", "LargeBlockLargeGenerator"), "MaxOutput", 300f);
        w.Add<IMyPowerProducer>("E", "BlockDefinition", World.Def("HydrogenEngine", "LargeHydrogenEngine"), "MaxOutput", 5f);
        w.Add<IMyBatteryBlock>("Bat", "BlockDefinition", World.Def("BatteryBlock", "LargeBlockBatteryBlock"), "MaxOutput", 48f, "MaxStoredPower", 12f);
        w.Add<IMyGasTank>("H", "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTank"), "Capacity", 15000000f, "FilledRatio", 0.5);
        var c = w.GiveCargo(w.Add<IMyCargoContainer>("C", "BlockDefinition", World.Def("CargoContainer", "LargeBlockSmallContainer")), 4218.75);
        c[0].Add("AmmoMagazine", "LargeRailgunAmmo", 48); c[0].Add("AmmoMagazine", "LargeCalibreAmmo", 300); c[0].Add("Ingot", "Uranium", 42); c[0].Add("Ore", "Ice", 50000);
        for (int i = 0; i < 4; i++) w.Add<IMySmallMissileLauncherReload>("Rail", "BlockDefinition", World.Def("SmallMissileLauncherReload", "LargeRailgun"));
        for (int i = 0; i < 3; i++) w.Add<IMyLargeMissileTurret>("Arta", "BlockDefinition", World.Def("LargeMissileTurret", "LargeCalibreTurret"));
        w.Add<IMyLargeGatlingTurret>("Gat", "BlockDefinition", World.Def("LargeGatlingTurret", ""));
        Sink(w.Add<IMyGyro>("G", "BlockDefinition", World.Def("Gyro", "LargeBlockGyro")), 12.5f);
        Sink(w.Add<IMyJumpDrive>("J", "BlockDefinition", World.Def("JumpDrive", "LargeJumpDrive"), "MaxStoredPower", 3f), 32f);
        string r = Run(), file = Environment.GetEnvironmentVariable("SHOW");
        if (!string.IsNullOrEmpty(file)) System.IO.File.WriteAllText(file, r);
        string report = r.Substring(0, r.IndexOf("\n\nRun ="));
        Assert.Empty(report.Split('\n').Where(l => l.Length > 44));
        Assert.Contains("brak amunicji: Gatling", r);
    }
}
