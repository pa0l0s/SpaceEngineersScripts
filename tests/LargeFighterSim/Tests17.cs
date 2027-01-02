using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 15: the colour of a contact on the scanner says what it is, the brightness who still tracks it; artillery targets small grids.</summary>
public class Scanner17
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies;
    const MyDetectedEntityType Large = MyDetectedEntityType.LargeGrid, Small = MyDetectedEntityType.SmallGrid,
        Man = MyDetectedEntityType.CharacterHuman, Beast = MyDetectedEntityType.CharacterOther;
    static readonly Color Red = new Color(255, 0, 0), Orange = new Color(255, 130, 0), Pink = new Color(255, 80, 200);

    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Scanner17()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Pit.V["IsMainCockpit"] = true;
    }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }

    // 1200 m ahead and 300 m up, so that it has a stalk.
    MyDetectedEntityInfo Info(MyDetectedEntityType type, MyRelationsBetweenPlayerAndBlock who = Foe, long id = 7)
    {
        var m = World.Matrix(ship.Pit);
        var at = m.Translation + m.Forward * 1200 + m.Up * 300;
        return new MyDetectedEntityInfo(id, "x", type, null, MatrixD.Identity, Vector3.Zero, who, new BoundingBoxD(at - 10, at + 10), 1);
    }

    static void Aim(P turret, MyDetectedEntityInfo what)
    {
        turret.V["HasTarget"] = true;
        turret.F["GetTargetedEntity"] = a => what;
    }
    static void Lose(P turret) { turret.V["HasTarget"] = false; }

    // What a ray of any camera hits.
    void Rays(Func<MyDetectedEntityInfo> hit)
    {
        foreach (var c in ship.Cameras)
        {
            c.F["CanScan"] = a => true;
            c.F["Raycast"] = a => hit();
        }
    }

    int Contacts { get { return ((System.Collections.ICollection)World.Fld<object>(p, "_contacts")).Count; } }

    // The foot, the stalk and the point: all that is on the disc beside the grid of 5 sprites.
    Color[] Drawn()
    {
        return ship.Lcd.Get<List<MySprite>>("Sprites").Where(s => s.Type == SpriteType.TEXTURE && s.Data != null).Skip(5).Select(s => s.Color.Value).ToArray();
    }

    void Is(Color colour) { Assert.Equal(new[] { colour, colour, colour }, Drawn()); }

    static Color Share(Color c, double part) { return new Color((int)(c.R * part), (int)(c.G * part), (int)(c.B * part)); }

    void Sees(MyDetectedEntityType type)
    {
        Start();
        Aim(ship.Artillery[0], Info(type));
        w.Sec(2);
    }

    [Fact(DisplayName = "t17 wrog large grid widziany przez wiezyczke: czerwony pelny")]
    public void LargeGrid() { Sees(Large); Is(Red); }

    [Fact(DisplayName = "t17 wrog small grid widziany przez wiezyczke: pomaranczowy pelny")]
    public void SmallGrid() { Sees(Small); Is(Orange); }

    [Fact(DisplayName = "t17 wroga postac: trzeci kolor; wlasna i neutralna postac nie sa rysowane")]
    public void Characters()
    {
        Start();
        var others = new[] { MyRelationsBetweenPlayerAndBlock.Owner, MyRelationsBetweenPlayerAndBlock.FactionShare,
            MyRelationsBetweenPlayerAndBlock.Friends, MyRelationsBetweenPlayerAndBlock.Neutral, MyRelationsBetweenPlayerAndBlock.NoOwnership };
        int n = 0;
        foreach (var who in others)
        {
            var type = n++ % 2 == 0 ? Man : Beast;
            // From a turret and from the sensor, and as what a ray at another contact hits.
            Aim(ship.Gatlings[0], Info(type, who, 20));
            ship.Sensor.F["DetectedEntities"] = a =>
            {
                ((List<MyDetectedEntityInfo>)a[0]).Add(Info(Man, who, 21));
                ((List<MyDetectedEntityInfo>)a[0]).Add(Info(Beast, who, 22));
                return null;
            };
            w.Sec(1.6);
            Assert.Equal(0, Contacts);
            Assert.Empty(Drawn());
        }
        ship.Sensor.F["DetectedEntities"] = a => null;
        foreach (var type in new[] { Man, Beast })
        {
            Aim(ship.Gatlings[0], Info(type));
            w.Sec(1.6);
            Is(Pink);
        }
        Assert.True(p.TestFight);                                     // an enemy character was an enemy for the fight before this task too
        Lose(ship.Gatlings[0]);
        Rays(() => Info(Man, MyRelationsBetweenPlayerAndBlock.FactionShare, 30));
        w.Sec(5);
        Assert.Equal(1, Contacts);
    }

    [Theory(DisplayName = "t17 wiezyczka przestala widziec, kamera potwierdza: ten sam kolor ciemniejszy")]
    [InlineData(Large)]
    [InlineData(Small)]
    public void CameraOnly(MyDetectedEntityType type)
    {
        Sees(type);
        Rays(() => Info(type));
        Lose(ship.Artillery[0]);
        w.Sec(4);
        Is(Share(type == Large ? Red : Orange, 0.55));
        w.Sec(30);                                                    // the cameras go on for as long as they reach it
        Is(Share(type == Large ? Red : Orange, 0.55));
    }

    [Fact(DisplayName = "t17 kamera tez zgubila (ponad ContactStale): najciemniejszy")]
    public void Nobody()
    {
        Sees(Small);
        Rays(() => default(MyDetectedEntityInfo));
        Lose(ship.Artillery[0]);
        w.Sec(3);
        Is(Share(Orange, 0.55));                                      // seen less than ContactStale ago
        w.Sec(4);
        Is(Share(Orange, 0.28));
    }

    [Fact(DisplayName = "t17 po ContactKeep kontakt znika")]
    public void Gone()
    {
        Sees(Large);
        Lose(ship.Artillery[0]);
        w.Sec(18);
        Is(Share(Red, 0.28));
        w.Sec(5);
        Assert.Empty(Drawn());
    }

    [Fact(DisplayName = "t17 wiezyczka widzi znowu: wraca pelny kolor")]
    public void Again()
    {
        Sees(Large);
        Lose(ship.Artillery[0]);
        w.Sec(8);
        Is(Share(Red, 0.28));
        Aim(ship.Artillery[0], Info(Large));
        w.Sec(1.6);                                                   // asked once a second, drawn every half
        Is(Red);
    }

    [Fact(DisplayName = "t17 trzy poziomy tego samego rodzaju roznia sie jasnoscia, rodzaje roznia sie barwa")]
    public void Levels()
    {
        var kinds = new[] { Large, Small, Man };
        var colours = new[] { Red, Orange, Pink };
        for (int i = 0; i < 3; i++)
        {
            // Full while a turret or the sensor saw it within TurretFresh, then dim up to ContactStale after any sight, then dark.
            Assert.Equal(colours[i], Program.TestTint(kinds[i], Foe, 0, 0));
            Assert.Equal(colours[i], Program.TestTint(kinds[i], Foe, 2, 0));
            Assert.Equal(Share(colours[i], 0.55), Program.TestTint(kinds[i], Foe, 2.1, 0));
            Assert.Equal(Share(colours[i], 0.55), Program.TestTint(kinds[i], Foe, 5, 5));
            Assert.Equal(Share(colours[i], 0.55), Program.TestTint(kinds[i], Foe, 1e9, 1));         // a camera only, from the start
            Assert.Equal(Share(colours[i], 0.28), Program.TestTint(kinds[i], Foe, 5.1, 5.1));
            Assert.Equal(Share(colours[i], 0.28), Program.TestTint(kinds[i], Foe, 20, 20));
        }
        Assert.Equal(Pink, Program.TestTint(Beast, Foe, 0, 0));
        // Who is no enemy has its colour of the relation, whatever it is, at the same three levels.
        foreach (var type in new[] { Large, Small })
        {
            Assert.Equal(new Color(255, 255, 255), Program.TestTint(type, MyRelationsBetweenPlayerAndBlock.Neutral, 0, 0));
            Assert.Equal(new Color(255, 255, 255), Program.TestTint(type, MyRelationsBetweenPlayerAndBlock.NoOwnership, 0, 0));
            Assert.Equal(new Color(0, 255, 0), Program.TestTint(type, MyRelationsBetweenPlayerAndBlock.Friends, 0, 0));
            Assert.Equal(new Color(0, 255, 0), Program.TestTint(type, MyRelationsBetweenPlayerAndBlock.FactionShare, 0, 0));
            Assert.Equal(Share(new Color(255, 255, 255), 0.28), Program.TestTint(type, MyRelationsBetweenPlayerAndBlock.Neutral, 6, 6));
        }
    }

    [Fact(DisplayName = "t17 Setup: artyleria celuje tez w small grid; wiezyczka z Ignore nietknieta; SetTurrets = false nic nie ustawia")]
    public void TurretSetup()
    {
        var left = ship.Artillery[0];
        left.V["CustomName"] = "x Ignore";
        Start();
        w.Sec(10);
        Assert.Equal(0, left.Writes);
        Assert.All(ship.Artillery.Skip(1), t => Assert.True(t.Get<bool>("TargetSmallGrids") && t.Get<bool>("TargetLargeGrids")));
        Assert.All(ship.Assault, t => Assert.True(t.Get<bool>("TargetSmallGrids") && t.Get<bool>("TargetLargeGrids")));

        // SetTurrets is static readonly: a second copy of this assembly has its own, so that the other tests never see it off.
        var copy = Assembly.Load(File.ReadAllBytes(typeof(Scanner17).Assembly.Location));
        copy.GetType("Scanner17").GetMethod("SetTurretsOff", BindingFlags.Static | BindingFlags.Public).Invoke(null, null);
        Assert.True((bool)typeof(Program).GetField("SetTurrets", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null));
    }

    // Run in the copy of the assembly only.
    public static void SetTurretsOff()
    {
        typeof(Program).GetField("SetTurrets", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
        var w = new World();
        var ship = new Ship(w);
        foreach (var t in ship.Turrets) t.V["TargetNeutrals"] = true;
        w.Boot(ship.Pb);
        w.Sec(10);
        foreach (var t in ship.Turrets)
        {
            Assert.DoesNotContain(t.Log, x => x.StartsWith("Target") || x == "Range");
            Assert.True(t.Get<bool>("TargetNeutrals"));
        }
    }
}
