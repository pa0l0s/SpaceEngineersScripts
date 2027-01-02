using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>A ship with none of the names of LargeFighter: a cockpit, a panel, two turrets, a sensor and two cameras.</summary>
public class ShipScanner
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies;
    readonly World w = new World();
    readonly P pb, pit, lcd, sensor;
    readonly P[] turrets, cams;
    readonly List<Vector3D> rays = new List<Vector3D>();
    ScriptingClass.Program p;

    public ShipScanner()
    {
        pb = w.Add<IMyProgrammableBlock>("PB");
        pit = w.Add<IMyCockpit>("Cockpit");
        lcd = w.Add<IMyTextPanel>("LCD [Skaner]");
        turrets = new[] { w.Add<IMyLargeTurretBase>("Gun"), w.Add<IMyLargeTurretBase>("Gun 2") };
        sensor = w.Add<IMySensorBlock>("Sensor");
        cams = new[] { w.Add<IMyCameraBlock>("Camera"), w.Add<IMyCameraBlock>("Camera 2") };
        foreach (var c in cams)
        {
            c.F["CanScan"] = a => true;
            c.F["Raycast"] = a => { rays.Add((Vector3D)a[0]); return default(MyDetectedEntityInfo); };
        }
    }

    void Start() { p = w.Boot(pb); w.Sec(2); }
    int Contacts { get { return World.Fld<System.Collections.ICollection>(p, "_contacts").Count; } }
    int Drawn { get { return lcd.Get<List<MySprite>>("Sprites").Count(s => s.Data == "Circle"); } }
    static MyDetectedEntityInfo Info(Vector3D at)
    {
        return new MyDetectedEntityInfo(7, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, Foe, new BoundingBoxD(at - 10, at + 10), 1);
    }
    static readonly Vector3D Place = new Vector3D(100, 50, -900);
    void Aim(P turret) { turret.V["HasTarget"] = true; turret.F["GetTargetedEntity"] = a => Info(Place); }

    [Fact(DisplayName = "cel wiezyczki jest na liscie, na ekranie i w opisie")]
    public void FromTurret()
    {
        Start();
        Assert.Equal(0, Drawn);
        Aim(turrets[0]);
        w.Sec(2);
        Assert.Equal(1, Contacts);
        Assert.Equal(1, Drawn);
        Assert.Contains("Najblizszy wrog: ", w.Echo(pb));
        Assert.Contains("instr.", w.Echo(pb));
        Assert.Empty(rays);                                     // the turret still sees it
    }

    [Fact(DisplayName = "czujnik bez wiezyczek i kamer tez daje kontakt")]
    public void FromSensor()
    {
        foreach (var b in turrets.Concat(cams)) w.Destroy(b);
        sensor.F["DetectedEntities"] = a => { ((List<MyDetectedEntityInfo>)a[0]).Add(Info(Place)); return null; };
        Start();
        Assert.Equal(1, Contacts);
        Assert.Equal(1, Drawn);
    }

    [Fact(DisplayName = "po utracie wiezyczek i czujnika same kamery trzymaja kontakt, po jednym promieniu na przebieg")]
    public void CamerasKeepIt()
    {
        foreach (var c in cams) c.F["Raycast"] = a => { rays.Add((Vector3D)a[0]); return Info((Vector3D)a[0]); };
        Start();
        Aim(turrets[0]);
        w.Sec(2);
        foreach (var b in turrets) w.Destroy(b);
        w.Destroy(sensor);
        int sent = 0;
        for (int i = 0; i < 240; i++) { rays.Clear(); w.Tick(); Assert.True(rays.Count <= 1); sent += rays.Count; }
        Assert.InRange(sent, 20, 40);                           // once a second at most
        Assert.Equal(1, Contacts);                              // 40 s, twice ContactKeep
        Assert.Equal(1, Drawn);
        object kept = World.Fld<System.Collections.IEnumerable>(p, "_contacts").Cast<object>().Single();
        Assert.Equal(0, Vector3D.Distance(Place, (Vector3D)kept.GetType().GetField("Pos").GetValue(kept)), 1);
    }

    [Fact(DisplayName = "statek tylko z kamerami: dziala bez bledu, nikogo nie znajduje i mowi to w opisie")]
    public void OnlyCameras()
    {
        foreach (var b in turrets) w.Destroy(b);
        w.Destroy(sensor);
        Start();
        w.Sec(5);
        Assert.True(lcd.Get<List<MySprite>>("Sprites").Count > 5);      // the empty disc
        Assert.Empty(rays);
        Assert.Contains("same kamery nikogo nie znajda", w.Echo(pb));
    }

    // Without the tag, with Ignore, and without power.
    [Theory(DisplayName = "bez ekranu: nic nie rysuje, ale szuka dalej i mowi innym")]
    [InlineData("LCD", true)]
    [InlineData("LCD [Skaner] Ignore", true)]
    [InlineData("LCD [Skaner]", false)]
    public void NoScreen(string name, bool power)
    {
        lcd.V["CustomName"] = name;
        lcd.V["IsWorking"] = power;
        Aim(turrets[0]);
        Start();
        w.Sec(5);
        Assert.Equal(1, Contacts);
        Assert.Equal(0, lcd.Count("DrawFrame"));
        Assert.Contains(Told(), t => t.Contains("7,100,50,-900,"));
    }

    List<string> Told()
    {
        return w.Sent.Where(s => s.Tag == "SWFNet").Select(s => (VRage.MyTuple<long, long, string, string>)s.Data).Where(m => m.Item3 == "WIDZE").Select(m => m.Item4).ToList();
    }

    [Fact(DisplayName = "baza bez ekranu, kokpitu i kamer mowi, co widzi wiezyczka")]
    public void BaseTells()
    {
        w.Destroy(lcd); w.Destroy(pit); foreach (var c in cams) w.Destroy(c);
        Aim(turrets[0]);
        Start();
        w.Sec(5);
        Assert.Contains(Told(), t => t.Contains("7,100,50,-900,"));
    }

    [Fact(DisplayName = "pokazuje to, co uslyszal, nie podaje dalej i nie zapomina z czasem")]
    public void Hears()
    {
        Start();
        w.Send(800, 0, "SWFNet", new VRage.MyTuple<long, long, string, string>(800, 0, "WIDZE", "lista=42,1,2,-300,0,0,0,3,3,obcy|zle|43,1;"));
        w.Sec(120);
        Assert.Equal(1, Contacts);
        Assert.Equal(1, Drawn);
        Assert.DoesNotContain(Told(), t => t.Contains("42,1,2,"));
    }

    [Fact(DisplayName = "skaner wylaczony: ekran gasnie, bez promieni; drugi raz wlacza")]
    public void SwitchedOff()
    {
        Start();
        Aim(turrets[0]);
        w.Sec(2);
        w.Tick("SKANER ");
        turrets[0].V["HasTarget"] = false;
        w.Sec(1);
        Assert.Empty(lcd.Get<List<MySprite>>("Sprites").Where(s => s.Data != null));
        int frames = lcd.Count("DrawFrame");
        w.Sec(10);
        Assert.Equal(frames, lcd.Count("DrawFrame"));           // wiped once
        Assert.Empty(rays);
        Aim(turrets[0]);
        w.Tick("skaner");
        w.Sec(2);
        Assert.Equal(1, Drawn);
    }

    [Fact(DisplayName = "bez nowych nazw i ustawien: pisze tylko do ekranu i wlacza raycast kamer")]
    public void TouchesNothing()
    {
        cams[1].V["CustomName"] = "Camera Ignore";
        Start();
        Aim(turrets[0]);
        w.Sec(20);
        Assert.Equal(new[] { "EnableRaycast" }, cams[0].Log.Select(x => x.Replace("set_", "")));
        Assert.Equal(cams[0].Writes + lcd.Writes, w.Writes());
        Assert.InRange(lcd.Writes, 1, 3);                       // once, not in every frame
        turrets[0].V["HasTarget"] = false;
        w.Sec(5);
        Assert.Equal(0, cams[1].Count("Raycast"));
        Assert.True(cams[0].Count("Raycast") > 0);
    }

    [Fact(DisplayName = "bloki tylko przy starcie i po odswiez, takze z polskimi znakami")]
    public void SearchOnCommand()
    {
        lcd.V["CustomName"] = "LCD";
        Start();
        Assert.Contains("Brak ekranu", w.Echo(pb));
        int was = w.Searches();
        lcd.V["CustomName"] = "LCD [Skaner]";
        Aim(turrets[0]);
        w.Sec(60);
        Assert.Equal(was, w.Searches());
        w.Tick("od\u015bwie\u017c");
        Assert.Equal(was + 1, w.Searches());
        w.Sec(2);
        Assert.Equal(1, Drawn);
    }

    [Fact(DisplayName = "bez kokpitu ekran jest pusty, po utracie glownego bierze drugi")]
    public void Cockpits()
    {
        pit.V["IsMainCockpit"] = true;
        var spare = w.Add<IMyRemoteControl>("Remote");
        Aim(turrets[0]);
        Start();
        w.Destroy(pit);
        w.Sec(2);
        Assert.Equal(1, Drawn);
        w.Destroy(spare);
        w.Sec(2);
        Assert.Empty(lcd.Get<List<MySprite>>("Sprites").Where(s => s.Data != null));
        Assert.Contains("Brak kokpitu", w.Echo(pb));
    }

    // A passenger seat, a toilet and a bed are cockpits for the game too.
    [Theory(DisplayName = "kierunki z fotela, ktory steruje statkiem, nie z fotela pasazera")]
    [InlineData(true)]
    [InlineData(false)]
    public void NotAPassengerSeat(bool cockpit)
    {
        w.Destroy(pit);
        w.Add<IMyCockpit>("Passenger Seat").V["CanControlShip"] = false;
        var seat = cockpit ? w.Add<IMyCockpit>("Fighter Cockpit") : w.Add<IMyRemoteControl>("Remote");
        Start();
        Assert.Same(seat, P.Of(World.Fld<IMyShipController>(p, "_pit")));
    }

    [Fact(DisplayName = "sam fotel pasazera: brak kokpitu")]
    public void OnlyAPassengerSeat()
    {
        pit.V["CanControlShip"] = false;
        Start();
        Assert.Contains("Brak kokpitu", w.Echo(pb));
    }

    [Fact(DisplayName = "ekran wylaczony albo bez pradu: opis to mowi")]
    public void DeadScreen()
    {
        Start();
        Assert.DoesNotContain("Ekran nie dziala", w.Echo(pb));
        lcd.V["Enabled"] = false;
        w.Tick();
        Assert.Contains("Ekran nie dziala", w.Echo(pb));
    }

    [Fact(DisplayName = "wiezyczka i czujnik z Ignore nie daja kontaktow")]
    public void Ignored()
    {
        turrets[0].V["CustomName"] = "Gun Ignore";
        sensor.V["CustomName"] = "Sensor Ignore";
        sensor.F["DetectedEntities"] = a => { ((List<MyDetectedEntityInfo>)a[0]).Add(Info(Place)); return null; };
        Aim(turrets[0]);
        Start();
        Assert.Equal(0, Contacts);
    }
}
