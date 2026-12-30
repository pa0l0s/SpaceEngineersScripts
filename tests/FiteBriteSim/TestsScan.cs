using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>Scanner.cs in this script: the panel, who looks and when, and the enemies it tells the base.</summary>
public class TestsScan
{
    const string Tag = "[Skaner]";
    static readonly Vector3D Place = new Vector3D(0, 700, 0);
    readonly World w = new World();
    readonly Drone d;

    public TestsScan() { d = new Drone(w); }

    static MyDetectedEntityInfo Info(long id, Vector3D at, MyDetectedEntityType type = MyDetectedEntityType.LargeGrid)
    {
        return new MyDetectedEntityInfo(id, "Zly", type, null, MatrixD.Identity, Vector3.Zero, MyRelationsBetweenPlayerAndBlock.Enemies, new BoundingBoxD(at - 5, at + 5), 0);
    }

    static void Aim(P turret, long id = 55) { turret.F["GetTargetedEntity"] = a => Info(id, Place); }
    int Dots { get { return d.Lcd.Get<List<MySprite>>("Sprites").Count(s => s.Data == "Circle"); } }
    int Frames { get { return d.Lcd.Count("DrawFrame"); } }
    int Contacts { get { return d.F<System.Collections.ICollection>("_contacts").Count; } }
    static string Name(P b) { return b.Get<string>("CustomName"); }

    // Linked to a base over the laser, the link at rest.
    Radio Linked()
    {
        var r = new Radio(w, d, new Base(w, new Vector3D(5000, 0, 0))) { Everywhere = true };
        d.Boot();
        for (int i = 0; i < 200 && !r.Linked; i++) w.Tick();
        Assert.True(r.Linked);
        d.Run(6);
        return r;
    }

    // ---- the panel

    [Fact]
    public void TransparentLcd_GetsTheTag_OnNaming()
    {
        d.Boot();
        Assert.EndsWith("Transparent LCD " + Tag, Name(d.Lcd));
        Assert.Same(d.Lcd.O, d.F<IMyTextSurface>("_scan"));
        Assert.All(d.Cams, c => Assert.True(c.Get<bool>("EnableRaycast")));
        string name = Name(d.Lcd);
        d.Boot(); w.Tick("odswiez");
        Assert.Equal(name, Name(d.Lcd));                // once
    }

    [Fact]
    public void PanelWithTheTag_ComesBeforeTheTransparentOne()
    {
        var own = w.Add<IMyTextPanel>("LCD " + Tag);
        d.Boot();
        Assert.Same(own.O, d.F<IMyTextSurface>("_scan"));
        Assert.DoesNotContain(Tag, Name(d.Lcd));
    }

    [Fact]
    public void IgnoredTransparentLcd_IsLeftAlone()
    {
        d.Lcd.V["CustomName"] = "LCD Ignore";
        d.Boot(); d.Sit(); d.Run(3);
        Assert.Null(d.F<IMyTextSurface>("_scan"));
        Assert.Equal(0, Frames);
    }

    [Fact]
    public void NoPanel_NoRaycast()
    {
        w.Destroy(d.Lcd);
        d.Boot(); d.Sit(); d.Run(3);
        Assert.Null(d.F<IMyTextSurface>("_scan"));
        Assert.All(d.Cams, c => Assert.DoesNotContain("EnableRaycast", c.Log));
    }

    // ---- who looks

    [Fact]
    public void Contact_FromTurret_IsDrawn_WithPilot()
    {
        d.Boot(); d.Sit(); d.Run(3);
        Assert.NotEmpty(d.Lcd.Get<List<MySprite>>("Sprites"));
        Assert.Equal(0, Dots);
        Aim(d.Gatlings[0]);
        d.Run(3);
        Assert.Equal(1, Dots);
    }

    [Fact]
    public void NoPilot_NoDrawing_ButFoeGoesToLaser()
    {
        var r = Linked();
        Aim(d.Gatlings[0]);
        d.Sensor.V["Seen"] = new List<MyDetectedEntityInfo> { Info(56, new Vector3D(0, 40, 0), MyDetectedEntityType.SmallGrid) };
        d.Run(3);
        Assert.Equal(0, Frames);
        Assert.Equal(new[] { "id=55;poz=0,700,0;", "id=56;poz=0,40,0;" }, r.Said("WROG").Select(s => Radio.Text(s).Split('v')[0]).OrderBy(s => s));
    }

    [Fact]
    public void Foe_LostFromSight_IsNotTold()
    {
        var r = Linked();
        Aim(d.Gatlings[0]);
        d.Run(3);
        d.Gatlings[0].F["GetTargetedEntity"] = a => default(MyDetectedEntityInfo);
        d.Run(12);
        Assert.Equal(1, Contacts);                      // the scanner still guesses
        Assert.Single(r.Said("WROG"));
    }

    [Fact]
    public void Foe_SeenByTurretsAndAiBlock_IsToldOnceIn5s()
    {
        var r = Linked();
        d.Move.V["LookAtPosition"] = new Vector3D(0, 1800, 0);
        d.Enemy(55); Aim(d.Gatlings[0]); Aim(d.Assault[0]);
        w.Tick("atak"); d.Run(4);
        Assert.Equal("Fight", d.State);
        Assert.Single(r.Said("WROG"));
        Assert.Contains("poz=0,700,0;", Radio.Text(r.Said("WROG")[0]));     // the place the turret sees, not the one the ship looks at
    }

    [Fact]
    public void Skaner_Command_Toggles()
    {
        d.Boot(); d.Sit(); Aim(d.Gatlings[0]); d.Run(3);
        w.Tick("skaner");
        Assert.Contains("Skaner wylaczony", d.F<string>("_why"));
        d.Run(1);
        Assert.Equal(0, Dots);
        int n = Frames;
        d.Run(3);
        Assert.Equal(n, Frames);                        // wiped once
        w.Tick("Skaner"); d.Run(2);
        Assert.Contains("Skaner wlaczony", d.F<string>("_why"));
        Assert.Equal(1, Dots);
        d.Gatlings[0].F["GetTargetedEntity"] = x => default(MyDetectedEntityInfo); d.Run(2);      // an enemy in sight is red
        Assert.Contains("Skaner wlaczony", d.F<string>("_why"));
        if (ScriptingClass.Program.TestStatusLights) Assert.Equal(ScriptingClass.Program.TestMood(5), d.Lights[0].Get<Color>("Color"));   // no warning
    }

    // ---- how often

    [Fact]
    public void PerSecond_OneLook_TwoFrames_AlsoAt60Runs()
    {
        d.Boot(); d.Sit(); d.Run(3);
        int looks = 0;
        d.Gatlings[0].F["get_HasTarget"] = a => { looks++; return false; };
        int n = Frames;
        var run = w.RuntimeOf(d.Pb);
        for (int i = 0; i < 600; i++) { run.V["TimeSinceLastRun"] = TimeSpan.FromSeconds(1 / 60.0); d.Prog.Main("", UpdateType.Update1); }
        Assert.InRange(looks, 9, 11);
        Assert.InRange(Frames - n, 17, 21);
        n = Frames;
        d.Run(10);
        Assert.InRange(Frames - n, 14, 21);
    }

    [Fact]
    public void Rays_KeepALostContact_OneInARun_NeverInAPort()
    {
        int rays = 0;
        foreach (var c in d.Cams) c.F["Raycast"] = a => { rays++; return Info(55, Place); };
        d.Boot(); d.Sit(); Aim(d.Gatlings[0]); d.Run(3);
        d.Gatlings[0].F["GetTargetedEntity"] = a => default(MyDetectedEntityInfo);
        rays = 0;
        int was = 0;
        d.Run(30, i => { Assert.True(rays - was <= 1); was = rays; });
        Assert.InRange(rays, 20, 31);
        Assert.Equal(1, Contacts);
        d.SitIn(new Base(w, new Vector3D(5000, 0, 0)).Port);
        d.Run(1); rays = 0; d.Run(10);
        Assert.Equal("Docked", d.State);
        Assert.Equal(0, rays);
    }

    [Fact]
    public void AtRest_TheScriptStaysSlow()
    {
        d.Boot(); d.Run(5);
        Assert.Equal(UpdateFrequency.Update100, w.RuntimeOf(d.Pb).Get<UpdateFrequency>("UpdateFrequency"));
    }

    // ---- one Ok for the ship and the module

    [Fact]
    public void Ignore_KeepsATurretOutOfTheScanner_AndAGyroInTheShip()
    {
        d.Gatlings[0].V["CustomName"] = "Gatling Ignore"; Aim(d.Gatlings[0]);
        d.Gyros[0].V["CustomName"] = "Gyroscope Ignore";
        d.Boot(); d.Sit(); d.Run(3);
        Assert.Equal(0, Contacts);
        Assert.Equal(2, d.F<int>("_gyroOk"));
        // Who looks through that turret is aboard all the same.
        d.Sit(false); d.Gatlings[0].V["IsUnderControl"] = true;
        Assert.True(d.Prog.TestSeated());
    }

    [Fact]
    public void SensorSeesTheOwner_HeIsNear_AndNoContact()
    {
        d.Boot();
        d.Beside(MyRelationsBetweenPlayerAndBlock.Owner);
        d.Run(4);
        Assert.True(d.Prog.TestNear());
        Assert.True(d.F<bool>("_pilot"));
        Assert.Equal(0, Contacts);
        Assert.True(Frames > 0);
    }

    // ---- fix round 1

    [Fact]
    public void Released_StillReportsEnemy_ByRadio()
    {
        var r = new Radio(w, d, new Base(w, new Vector3D(1000, 0, 0)));
        d.Boot();
        for (int i = 0; i < 200 && !r.Linked; i++) w.Tick();
        w.Tick("laser"); d.Run(12);
        Assert.False(r.Linked);
        int calls = r.Said("LASER").Count;
        Aim(d.Gatlings[0]); d.Run(3);
        Assert.Single(r.Said("WROG"));
        Assert.Equal(1, r.F<int>("_llFoeN"));           // the base has heard it
        Assert.Equal(calls, r.Said("LASER").Count);     // and no place of the ship went out
    }

    [Fact]
    public void OnlySensorIgnored_ThePanelSaysNoSensor()
    {
        d.Sensor.V["CustomName"] = "Sensor Ignore";
        d.Boot(); d.Run(3);
        Assert.Contains("sensor", d.Panel.Split('\n').Single(l => l.StartsWith("Brak: ")));
    }

    [Fact]
    public void DamagedCamera_IsSetForRaysToo_AnIgnoredOneIsNot()
    {
        d.Cams[0].V["IsFunctional"] = false;
        d.Cams[1].V["CustomName"] = "Camera Ignore";
        d.Boot();
        Assert.True(d.Cams[0].Get<bool>("EnableRaycast"));
        Assert.DoesNotContain("EnableRaycast", d.Cams[1].Log);
    }

    [Fact]
    public void LockedAgainAtOnce_LooksStayOnceASecond()
    {
        var port = new Base(w, new Vector3D(5000, 0, 0)).Port;
        d.SitIn(port); d.Boot(); d.Sit(); d.Run(3);
        World.Lock(d.Con, null); w.Tick(); d.SitIn(port); d.Run(1);
        Assert.Equal("Docked", d.State);
        int looks = 0, n = Frames;
        d.Gatlings[0].F["get_HasTarget"] = a => { looks++; return false; };
        d.Run(10);
        Assert.InRange(looks, 8, 11);
        Assert.InRange(Frames - n, 14, 21);
    }

    [Fact]
    public void Skaner_On_DrawsOnceInThatRun()
    {
        d.Boot(); d.Sit(); d.Run(3);
        w.Tick("skaner"); d.Run(3);
        for (int i = 0; i < 6; i++)                     // whatever the run is due for
        {
            int n = Frames;
            w.Tick("skaner");
            Assert.InRange(Frames - n, 0, 1);
            d.Run(1 + i / 6.0);
        }
    }

    [Fact]
    public void ARunThatLooks_NeitherDrawsNorSendsARay()
    {
        int looks = 0, rays = 0, both = 0, all = 0, sent = 0;
        foreach (var c in d.Cams) c.F["Raycast"] = a => { rays++; return Info(55, Place); };
        d.Boot(); d.Sit(); Aim(d.Gatlings[0]); d.Run(3);
        d.Gatlings[0].F["get_HasTarget"] = a => { looks++; return false; };     // from here on only rays keep it
        for (int i = 0; i < 240; i++)
        {
            looks = rays = 0; int n = Frames;
            w.Tick();
            if (looks > 0) { all++; if (rays > 0 || Frames > n) both++; }
            sent += rays;
        }
        Assert.InRange(all, 30, 41);
        Assert.InRange(sent, 20, 41);
        Assert.Equal(0, both);
    }
}
