using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The icon screens in the cockpit, the text of the programmable block and the lights of pilot mode.</summary>
public class TestsScreens
{
    const int Flight = 0, Energy = 1, Gas = 2, White = 5;
    readonly World w = new World();
    readonly Drone d;

    public TestsScreens() { d = new Drone(w); }

    P Scr(int i) { return w.Screen(d.Pit, i); }
    int Drawn(int i) { return Scr(i).Count("DrawFrame"); }
    int All { get { return Enumerable.Range(0, 6).Sum(i => Drawn(i)); } }
    static bool Text(MySprite s) { return s.Type == SpriteType.TEXT; }
    List<MySprite> Sprites(int i) { return Scr(i).Get<List<MySprite>>("Sprites"); }
    string Words(int i) { return string.Join("|", Sprites(i).Where(Text).Select(s => s.Data)); }
    Color? Ink(int i, string text) { return Sprites(i).First(s => Text(s) && s.Data == text).Color; }
    void Piloted() { d.Boot(); d.Sit(); w.Tick("stop"); d.Run(6); }

    // ---- the icon screens

    [Fact]
    public void ThreeScreens_GetSprites_WithPilot()
    {
        w.CargoOf(d.Gatlings[0]);
        Piloted();
        foreach (int i in new[] { Flight, Energy, Gas })
        {
            Assert.Equal(ContentType.SCRIPT, Scr(i).Get<ContentType>("ContentType"));
            Assert.Contains(Sprites(i), s => Text(s));
            Assert.Contains(Sprites(i), s => !Text(s) && s.Data != "SquareSimple");      // an icon
        }
        Assert.Equal(0, Drawn(3) + Drawn(4) + Drawn(5));
        Assert.Contains("PILOT: STOI", Words(Flight));
        Assert.Contains("ENERGIA|100%", Words(Energy));
        Assert.Contains("wyl", Words(Energy));
    }

    [Fact]
    public void EverythingIsInsideTheVisiblePart()
    {
        w.GiveScreens(d.Pit, new Vector2(256, 256), new Vector2(256, 177), new Vector2(256, 192), new Vector2(256, 192));
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe();
        Piloted();
        for (int i = 0; i < 3; i++)
        {
            Vector2 size = Scr(i).Get<Vector2>("SurfaceSize"), lo = (new Vector2(256, 256) - size) / 2 - 0.5f, hi = lo + size + 1;
            foreach (var s in Sprites(i))
            {
                if (s.Position == null) continue;                  // the empty one
                Vector2 at = s.Position.Value, half, mid;
                if (Text(s))
                {
                    half = new Vector2(s.Data.Length * 19.5f, 28.8f) * s.RotationOrScale / 2;
                    mid = at + new Vector2(s.Alignment == TextAlignment.LEFT ? half.X : s.Alignment == TextAlignment.RIGHT ? -half.X : 0, half.Y);
                }
                else { half = s.Size.Value / 2; mid = at; }
                Assert.True(mid.X - half.X >= lo.X && mid.X + half.X <= hi.X && mid.Y - half.Y >= lo.Y && mid.Y + half.Y <= hi.Y, i + ": " + s.Data + " " + mid + " " + half);
            }
        }
    }

    static MyDetectedEntityInfo Foe()
    {
        return new MyDetectedEntityInfo(55, "Zly", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, MyRelationsBetweenPlayerAndBlock.Enemies,
            new BoundingBoxD(new Vector3D(0, 700, 0) - 5, new Vector3D(0, 700, 0) + 5), 0);
    }

    [Fact]
    public void Flight_ShowsEnemyBrakingAndRounds()
    {
        Piloted();
        Assert.Contains("brak, kontakty 0", Words(Flight));
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe();
        d.Rounds(1, d.BigGuns);
        w.Vel = new Vector3D(0, -50, 0);                          // forward: the 4 thrusters that push back stop it
        d.Run(5, i => w.Vel = new Vector3D(0, -50, 0));
        string t = Words(Flight);
        Assert.Contains("50.0 m/s", t.Replace(',', '.'));
        Assert.Matches(@"\|\d+ m, kontakty 1", t);
        Assert.Equal(Ink(Flight, "3"), Ink(Flight, Sprites(Flight).First(s => Text(s) && s.Data.Contains("kontakty")).Data));      // 3 rounds: as red as an enemy
        // v2 / 2a by the thrust of the four.
        double a4 = 4 * d.Thrusters[0].Get<float>("MaxThrust") / 272000.0;
        Assert.Contains("|" + (2500 / 2 / a4).ToString("0") + " m|", t);
    }

    [Fact]
    public void Flight_NoThrustAgainstTheWay_SaysSo()
    {
        Piloted();
        foreach (var t in d.Thrusters) if (World.Matrix(t).Backward.Y > 0.9) t.V["IsFunctional"] = false;
        d.Run(5, i => w.Vel = new Vector3D(0, -50, 0));
        Assert.Contains("NIEMOZLIWE", Words(Flight));
    }

    [Fact]
    public void Gas_ShowsRepairLaserAndPort()
    {
        Piloted();
        Assert.Contains("PORT: -", Words(Gas));
        d.Set("_nhWho", 77L); d.Prog.TestHud(Gas);
        Assert.Contains("leci", Words(Gas));
        d.Set("_nhWho", 0L);
        d.SitIn(new Base(w, new Vector3D(5000, 0, 0)).Port); d.Run(5);
        Assert.Contains("ZADOKOWANY", Words(Gas));
        Assert.Contains("wolny", Words(Gas));
    }

    [Fact]
    public void Seated_Auto_ScreensDrawn_TitleAuto()
    {
        d.Boot(); d.Sit(); d.Run(6);
        foreach (int i in new[] { Flight, Energy, Gas }) Assert.True(Drawn(i) > 1);
        Assert.Contains("AUTO: STOI", Words(Flight));
        int n = d.Lcd.Count("DrawFrame"); Assert.True(n > 5);      // the scanner too
        w.Tick("atak"); d.Run(3);
        Assert.Contains("AUTO: WALCZY", Words(Flight));
        w.Tick("stop"); d.Run(3);
        Assert.Contains("PILOT: STOI", Words(Flight));
    }

    [Fact]
    public void NobodySeated_NothingDrawn()
    {
        // Neither beside the ship nor in manual.
        d.Boot(); d.Beside(MyRelationsBetweenPlayerAndBlock.Owner); d.Run(20);
        w.Tick("stop"); d.Run(20);
        Assert.Equal(0, All);
        Assert.Equal(0, d.Lcd.Count("DrawFrame"));
    }

    [Fact]
    public void Drone_DrawsNothing()
    {
        d.Boot(); d.Run(70);
        Assert.Equal(0, All);
    }

    [Fact]
    public void PilotGone_EachScreenOnceMore_OnlyDron()
    {
        foreach (bool port in new[] { false, true })
        {
            var w = new World(); var d = new Drone(w);
            if (port) d.SitIn(new Base(w, new Vector3D(5000, 0, 0)).Port);
            Func<int, int> n = i => w.Screen(d.Pit, i).Count("DrawFrame");
            d.Boot(); d.Sit(); d.Run(6); d.Sit(false);
            for (int i = 0; i < 600 && d.F<bool>("_sits"); i++) w.Tick();
            Assert.False(d.F<bool>("_sits"));
            int a = n(0), b = n(1), c = n(2), was = a + b + c;
            d.Run(8, i => { int all = n(0) + n(1) + n(2); Assert.InRange(all - was, 0, 1); was = all; });
            Assert.Equal(new[] { 1, 1, 1 }, new[] { n(0) - a, n(1) - b, n(2) - c });
            for (int i = 0; i < 3; i++) Assert.Equal("DRON", string.Join("|", w.Screen(d.Pit, i).Get<List<MySprite>>("Sprites").Where(Text).Select(s => s.Data)));
            was = n(0) + n(1) + n(2); d.Run(60);
            Assert.Equal(was, n(0) + n(1) + n(2));
            Assert.Equal(UpdateFrequency.Update100, w.RuntimeOf(d.Pb).Get<UpdateFrequency>("UpdateFrequency"));
        }
    }

    [Fact]
    public void PilotGone_CockpitBroken_TheScriptStillSlowsDown()
    {
        Piloted(); d.Sit(false); d.Pit.V["IsFunctional"] = false; d.Run(Prog.TestPilotGoneSec + 15);
        Assert.False(d.F<bool>("_hold"));
        Assert.Equal(UpdateFrequency.Update100, w.RuntimeOf(d.Pb).Get<UpdateFrequency>("UpdateFrequency"));
    }

    [Fact]
    public void Energy_Reactors_NoneIdleWorkingBroken()
    {
        Piloted();
        Assert.Contains("|reaktory|-|", Words(Energy));
        var r = w.Add<IMyReactor>("Reactor"); r.V["MaxOutput"] = 15f; r.V["CurrentOutput"] = 0f;
        w.Tick("odswiez"); d.Run(6);
        Assert.Contains("|reaktory|czeka|", Words(Energy));
        r.V["CurrentOutput"] = 3f; d.Run(6);
        Assert.Contains("|reaktory|wl|", Words(Energy));
        r.V["Enabled"] = false; d.Run(6);
        Assert.Contains("|reaktory|wyl|", Words(Energy));
    }

    [Fact]
    public void Gas_DamageIsRedOnlyWhenTheDriveIsHit()
    {
        Piloted();
        w.Slim(d.Beacon).V["BuildIntegrity"] = 500f; d.Charge(0.01); d.Run(6);
        Assert.Equal(d.F<Color>("CYellow"), Ink(Gas, "1"));
        d.Charge(1); d.Thrusters[0].V["IsFunctional"] = false; d.Run(6);
        Assert.Equal(d.F<Color>("CRed"), Ink(Gas, d.F<int>("_hurt").ToString()));
    }

    [Fact]
    public void NeverTwoScreensInOneRun()
    {
        Piloted();
        int first = All, was = first;
        d.Run(30, i => { Assert.InRange(All - was, 0, 1); was = All; });
        Assert.InRange(All - first, 45, 61);
        // Also at 60 runs a second: by the clock.
        var run = w.RuntimeOf(d.Pb); first = was = All;
        for (int i = 0; i < 600; i++)
        {
            run.V["TimeSinceLastRun"] = TimeSpan.FromSeconds(1 / 60.0); d.Prog.Main("", UpdateType.Update1);
            Assert.InRange(All - was, 0, 1); was = All;
        }
        Assert.InRange(All - first, 17, 21);
    }

    [Fact]
    public void NeverWithScannerFrame()
    {
        int looks = 0, rays = 0, screens = 0;
        foreach (var c in d.Cams) c.F["Raycast"] = a => { rays++; return Foe(); };
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe();
        Piloted();
        d.Gatlings[0].F["get_HasTarget"] = a => { looks++; return false; };
        int sent = 0;
        for (int i = 0; i < 240; i++)
        {
            looks = rays = 0; int f = d.Lcd.Count("DrawFrame"), s = All;
            w.Tick(i % 7 == 0 ? "skaner" : "");                    // the command draws at once
            sent += rays;
            if (All == s) continue;
            screens++;
            Assert.Equal(0, looks + rays + d.Lcd.Count("DrawFrame") - f);
        }
        Assert.InRange(screens, 50, 81);
        Assert.True(sent > 5, "rays " + sent);                     // the screens leave the cameras their turn
    }

    [Fact]
    public void ScreenMinusOne_IsLeftAlone()
    {
        d.Boot();
        Scr(Energy).V["ContentType"] = ContentType.TEXT_AND_IMAGE;
        d.F<int[]>("_hudNo")[1] = -1;
        d.Run(1); w.Tick("odswiez"); d.Sit(); d.Run(10);
        Assert.Equal(0, Drawn(Energy));
        Assert.DoesNotContain("ContentType", Scr(Energy).Log);
        Assert.True(Drawn(Flight) > 3 && Drawn(Gas) > 3);          // the others take its turn
    }

    [Fact]
    public void CockpitWithFewerScreens_IgnoredOrBroken_NoError()
    {
        w.GiveScreens(d.Pit, 1, new Vector2(256, 256), new Vector2(256, 192));
        Piloted();
        Assert.True(Drawn2(0) > 3);
        d.Pit.V["IsFunctional"] = false; int n = Drawn2(0); d.Run(5);
        Assert.Equal(n, Drawn2(0));
        d.Pit.V["IsFunctional"] = true; d.Pit.V["CustomName"] = "Cockpit Ignore"; w.Tick("odswiez"); n = Drawn2(0); d.Run(5);
        Assert.Equal(n, Drawn2(0));
        w.Destroy(d.Pit); w.Tick("odswiez"); d.Run(5);
    }
    int Drawn2(int i) { return Scr(i).Count("DrawFrame"); }

    // ---- the lights

    void Shows(int mood, bool blinks)
    {
        foreach (var l in d.Lights)
        {
            Assert.Equal(Prog.TestMood(mood), l.Get<Color>("Color"));
            Assert.Equal(blinks, l.Get<float>("BlinkIntervalSeconds") > 0);
        }
    }

    [Fact]
    public void Manual_PilotTable()
    {
        Piloted();
        Shows(White, false);
        // A drone comes because something is broken: blue goes before the orange of the damage.
        w.Slim(d.Beacon).V["BuildIntegrity"] = 500f; d.Run(3);
        Shows(3, true);
        d.Set("_nhWho", 77L); d.Prog.TestLights();
        Shows(1, false);
        d.Prog.TestEnter("Idle"); d.Set("_hold", false); d.Prog.TestEnter("Fight"); d.Prog.TestLights();
        Shows(4, true);
    }

    [Fact]
    public void Auto_Seated_DroneTable()
    {
        d.Boot(); d.Sit(); d.Run(6);
        Shows(0, false);
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe(); d.Run(2);
        Shows(0, false);                                           // red is for the fight
        d.Charge(0.01); d.Run(3);
        Shows(3, true);
        d.Charge(1); w.Tick("atak"); d.Run(2);
        Shows(4, true);
    }

    [Fact]
    public void Lights_PilotMode_NeverTheOrangeOfCannotReturn()
    {
        Piloted(); d.Charge(0.01); d.Run(5);
        Assert.NotNull(d.Prog.TestCant());
        Shows(2, true);
        d.Charge(1); d.Run(3);
        Shows(White, false);
    }

    [Fact]
    public void Lights_PilotMode_EnemySeen_Red_UntilItIsGone()
    {
        Piloted();
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe(); d.Run(2);
        Assert.NotEqual("Fight", d.State);
        Shows(4, true);
        w.Slim(d.Beacon).V["BuildIntegrity"] = 500f; d.Run(3);     // as in a fight: before the damage
        Shows(4, true);
        w.Slim(d.Beacon).V["BuildIntegrity"] = 1000f;
        d.Gatlings[0].F["GetTargetedEntity"] = a => default(MyDetectedEntityInfo); d.Run(3);
        Shows(White, false);
    }

    [Fact]
    public void Lights_PilotMode_DeadEngineOrNoRounds_Yellow()
    {
        Piloted();
        d.Set("_engDead", true); d.Prog.TestLights();
        Shows(2, true);
        d.Set("_engDead", false); d.Prog.TestLights();
        Shows(White, false);
        d.Rounds(0, d.BigGuns); d.Run(2);
        Shows(2, true);
    }

    // ---- the text

    [Fact]
    public void PanelText_ShowsModeEngineLaserRepair()
    {
        d.Boot(); d.Run(2);
        Assert.StartsWith("DRON", d.Panel);
        d.Sit(); w.Tick("stop"); w.Slim(d.Beacon).V["BuildIntegrity"] = 500f; d.Run(70);
        Assert.StartsWith("PILOT", d.Panel);
        Assert.Contains("\nSilnik H2: wyl", d.Panel);
        Assert.Contains("\nLASER: ", d.Panel);
        Assert.Contains("\nNaprawa: do zespawania 1", d.Panel);
        Assert.Equal(d.Panel, w.Screen(d.Pb).Get<string>("Text"));
    }

    [Fact]
    public void RadioRange_ReachesOverTheLeash()
    {
        d.Boot(); d.Run(2);
        Assert.Contains("Radio: 3500 m", d.Panel);
    }
}
