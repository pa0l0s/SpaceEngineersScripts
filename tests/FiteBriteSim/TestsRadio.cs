using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The radio modules in this script: the port, the calls for the welder drone, the laser link to a base that runs the real LaserLink.cs, and radio silence.</summary>
public class TestsRadio
{
    const float Far = 3500, Short = 200;        // RadioRange, QuietRange
    const string Mark = "[SWFNet off]";         // FlameMark of ServiceGuest.cs

    // The ship free in space, the base at that place.
    static Radio Near(World w, out Drone d, Vector3D at, bool known = false)
    {
        d = new Drone(w);
        if (known) d.Pb.V["CustomData"] = Place(at);
        var r = new Radio(w, d, new Base(w, at));
        d.Boot();
        return r;
    }

    // The line of Custom Data that says where the base is.
    static string Place(Vector3D at) { return FormattableString.Invariant($"Baza={at.X};{at.Y};{at.Z};100"); }

    static void Until(World w, Func<bool> done, double sec, string what, Action each = null)
    {
        for (int i = 0, n = (int)Math.Round(sec / World.Dt); i < n && !done(); i++) { if (each != null) each(); w.Tick(); }
        Assert.True(done(), "not within " + sec + " s: " + what);
    }

    // Linked by a short word over the radio, wherever the base is; and the radio went short.
    static Radio Silent(World w, out Drone d, Vector3D at, bool known = false)
    {
        var r = Near(w, out d, at, known);
        r.Everywhere = true;
        Until(w, () => r.Linked, 30, "a laser link");
        r.Everywhere = false;
        d.Run(6);
        Assert.True(r.Linked);
        Radii(d, Short);
        return r;
    }

    static void Radii(Drone d, float m) { foreach (var a in d.Antennas) Assert.Equal(m, a.Get<float>("Radius")); }

    // Damages a gatling turret, reachable from outside.
    static void Hurt(World w, Drone d)
    {
        var g = d.Gatlings[0];
        g.V["BlockDefinition"] = World.Def("LargeGatlingTurret", "");
        w.Slim(g).V["CurrentDamage"] = 500f;
    }

    static MyDetectedEntityInfo Foe(long id, Vector3D at, Vector3D v, MyRelationsBetweenPlayerAndBlock who = MyRelationsBetweenPlayerAndBlock.Enemies)
    {
        return new MyDetectedEntityInfo(id, "Zly; statek=1", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, (Vector3)v, who, new BoundingBoxD(at - 5, at + 5), 0);
    }

    // ---- one queue for all

    [Fact]
    public void DockAnswer_StillReachesDockRadio()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(-101.25, 0, 0));
        w.Pos = new Vector3D(400, 0, 0);
        w.Tick("wroc");
        // Words of the common channel in between.
        r.Fly(200, () => r.Tell(Radio.Welder, "MOGE", "daleko=50;wlasciciel=1;gotowy=1"));
        Assert.Equal("Docked", d.State);
        Assert.NotNull(d.F<object>("_dpOther"));
    }

    [Fact]
    public void NetMessage_NotEatenByDockRadio()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        d.Run(4);
        r.Tell(Radio.Welder, "MOGE", "daleko=50;wlasciciel=1;gotowy=1");
        d.Run(4);
        Assert.Equal(1, ((System.Collections.ICollection)d.F<object>("_nhOffer")).Count);
    }

    // ---- repairs

    [Fact]
    public void Damaged_Standing_AsksForWelder()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        Hurt(w, d);
        d.Run(55);
        Assert.Empty(r.Said("NAPRAWA"));                // the first minute after the start it is silent
        d.Run(45);
        Assert.NotEmpty(r.Said("NAPRAWA"));
        string t = Radio.Text(r.Said("NAPRAWA")[0]);
        Assert.Contains("poz=", t); Assert.Contains("promien=", t); Assert.Contains("bloki=1", t);
        Assert.Contains("Naprawa: do zespawania 1", d.Panel);
        Assert.Equal("Idle", d.State);
    }

    [Fact]
    public void Damaged_Fighting_IsSilent()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        d.Run(62);
        w.Tick("atak"); d.Enemy(11); d.Run(2);
        Hurt(w, d);
        d.Run(40);
        Assert.Equal("Fight", d.State);
        Assert.Empty(r.Said("NAPRAWA"));
        Assert.True(d.F<bool>("_nhQuiet"));
        Assert.Equal("walka", d.F<string>("_gsNo"));
    }

    [Fact]
    public void Damaged_Flying_IsSilent()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(20000, 0, 0));
        d.Pb.V["CustomData"] = "Baza=20000;0;0;100"; d.Boot();
        d.Run(62);
        w.Tick("wroc");
        Hurt(w, d);
        d.Run(40);
        Assert.Equal("Home", d.State);
        Assert.Empty(r.Said("NAPRAWA"));
        Assert.Equal("leci", d.F<string>("_gsNo"));
    }

    [Fact]
    public void Damaged_PilotFlies_IsSilent_AndAsksWhenHeStops()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        d.Sit(); w.Tick("stop"); d.Run(62);
        Hurt(w, d);
        w.Hover = true; w.Vel = new Vector3D(0, 3, 0);
        d.Run(30);
        Assert.Empty(r.Said("NAPRAWA"));
        Assert.Equal("pilot leci", d.F<string>("_gsNo"));
        w.Vel = Vector3D.Zero;
        d.Run(30);
        Assert.NotEmpty(r.Said("NAPRAWA"));
    }

    [Fact]
    public void Repair_TheDroneGetsItsFrames_AndIsSentAwayWhenTheFightBegins()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        Hurt(w, d);
        Until(w, () => d.F<bool>("_nhComes"), 130, "a drone that comes", r.Work);
        int n = d.SentOn("SWFNet.praca").Count;
        d.Run(10, i => r.Work());
        Assert.InRange(d.SentOn("SWFNet.praca").Count - n, 20, 40);     // every 0.3 s: the script runs often enough while a drone is here
        Assert.Empty(r.Said("KONIEC"));
        // One answer to one word of the drone: nothing listens twice.
        int take = r.Said("BIERZ").Count;
        r.Tell(Radio.Welder, "LECE", ""); d.Run(0.5);
        Assert.Equal(take + 1, r.Said("BIERZ").Count);
        w.Tick("atak"); d.Enemy(11);
        d.Run(1);
        Assert.NotEmpty(r.Said("KONIEC"));
        Assert.Equal(0, d.F<long>("_nhWho"));
    }

    // As tools/bplist.py writes it, of the blocks of the mock; the first cell of the blueprint is somewhere else.
    static string List(World w, Vector3I zero)
    {
        Func<Vector3I, string> v = x => (x.X - zero.X) + "," + (x.Y - zero.Y) + "," + (x.Z - zero.Z);
        var kinds = new List<string>();
        var lines = new List<string>();
        foreach (var b in w.Blocks.Where(x => ReferenceEquals(x.V["CubeGrid"], w.Grid.O)))
        {
            var d = ((IMyTerminalBlock)b.O).BlockDefinition;
            string kind = d.TypeIdString.Substring(16) + "/" + d.SubtypeId;
            if (!kinds.Contains(kind)) kinds.Add(kind);
            var o = b.Get<MyBlockOrientation>("Orientation");
            int n = lines.Count;
            lines.Add("B|" + kinds.IndexOf(kind) + ";" + v(b.Get<Vector3I>("Position")) + ";" + v(((IMyTerminalBlock)b.O).Min) + ";" + v(((IMyTerminalBlock)b.O).Max) + ";" + o.Forward + " " + o.Up + ";" + (n > 0 ? n - 1 : 1));
        }
        return "WDL1|x|Large|" + lines.Count + "\nC|SteelPlate\n" + string.Join("\n", kinds.Select(k => "T|" + k + "|0*5|0")) + "\n" + string.Join("\n", lines) + "\nE|" + lines.Count;
    }

    static void Defs(World w)
    {
        foreach (var b in w.Blocks) if (!b.V.ContainsKey("BlockDefinition")) b.V["BlockDefinition"] = World.Def("Thrust", "Kind" + b.O.GetType().GetInterfaces()[0].Name);
    }

    [Fact]
    public void ListOfTheShip_IsPutOverHer_AndALostBlockCounts()
    {
        var w = new World(); var d = new Drone(w);
        Defs(w);
        d.Pb.V["CustomData"] = "Baza=1000;0;0;100\n" + List(w, new Vector3I(3, -2, 7));
        d.Boot(); d.Run(5);
        Assert.True(d.F<bool>("_fxSeen"));
        w.Destroy(d.Gatlings[0]);
        d.Run(100);
        Assert.Equal("", d.F<string>("_fxErr"));
        Assert.Equal(new Vector3I(3, -2, 7), d.F<Vector3I>("_fxZero"));
        Assert.Equal(1, d.F<int>("_fxGone"));
        Assert.Contains("Zniszczone: 1", d.Panel);
    }

    [Fact]
    public void ListOfAnotherShip_IsRefused_ABrokenOneToo()
    {
        foreach (bool broken in new[] { false, true })
        {
            var w = new World(); var d = new Drone(w);
            Defs(w);
            d.Pb.V["CustomData"] = broken ? "WDL1|x|Large|1\nB|0;zle" : List(w, Vector3I.Zero).Replace("|0*5|0", "x|0*5|0");
            d.Boot(); d.Run(90);
            Assert.False(d.F<bool>("_fxSeen"));
            Assert.Contains(broken ? "lista w Custom Data uszkodzona" : "lista w Custom Data jest innego statku", d.Panel);
        }
    }

    [Fact]
    public void Repair_WithoutACockpit_GoesByTheRemoteControl()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        Hurt(w, d);
        w.Destroy(d.Pit);
        d.Run(100);
        Assert.NotEmpty(r.Said("NAPRAWA"));
        Assert.Same(d.Rc.O, d.F<object>("_pit"));
    }

    [Fact]
    public void ThrustersDarkForTheDrone_BurnAgainAtOnceInAFight()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(62);
        // As FixFlame of ServiceGuest.cs leaves one while the drone is in its flame.
        var t = d.Thrusters[0];
        t.V["Enabled"] = false; t.V["CustomData"] = Mark;
        w.Tick("atak"); d.Enemy(11); d.Run(1);
        Assert.Equal("Fight", d.State);
        Assert.True(t.Get<bool>("Enabled"));
        Assert.DoesNotContain(Mark, t.Get<string>("CustomData"));
    }

    [Fact]
    public void ThrustersDarkForTheDrone_StayOffInThePort()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        var t = d.Thrusters[0];
        t.V["Enabled"] = false; t.V["CustomData"] = Mark;
        d.Boot(); d.Run(90);
        Assert.Equal("Docked", d.State);
        Assert.False(t.Get<bool>("Enabled"));
        Assert.DoesNotContain(Mark, t.Get<string>("CustomData"));
    }

    // ---- the laser link

    [Fact]
    public void Laser_AimsAtBase_AfterRadioHandshake()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        Until(w, () => r.Shots.Count > 0, 15, "an antenna that aims");
        Assert.True(r.F<bool>("_llBase"));
        Assert.Contains(r.Shots[0].Ant, d.Lasers);
        Assert.True(r.Shots[0].Off < 0.1, "aimed " + r.Shots[0].Off + " m beside the antenna of the base");
        d.Run(5);
        Assert.True(r.Linked);
        Assert.True(d.F<bool>("_llUp"));
        Assert.Contains("LASER: lacze", d.Panel);
        Assert.Equal(d.Pb.Get<long>("EntityId"), r.F<long>("_llPeer"));
        Assert.False(r.Shots[0].Ant.Get<bool>("IsPermanent"));
        // The second pair a while later, and then there is nothing left to aim.
        d.Run(60);
        Assert.Equal(2, r.Shots.Count);
        Assert.Equal(2, r.Links);
    }

    [Fact]
    public void Laser_ReportsFoe()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(5000, 0, 0));
        var at = new Vector3D(0, 700, 0);
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe(55, at, new Vector3D(10, 0, 0));
        d.Gatlings[1].F["GetTargetedEntity"] = a => Foe(56, at, Vector3D.Zero, MyRelationsBetweenPlayerAndBlock.FactionShare);
        d.Run(3);
        var said = r.Said("WROG");
        Assert.Single(said);                            // the enemy only, and once in 5 s
        Assert.Equal(r.BaseId, said[0].To);
        Assert.StartsWith("id=55;poz=0,700,0;v=10,0,0;", Radio.Text(said[0]));
        Assert.Equal("Zly  statek 1", r.F<string>("_llFoeName"));
        Assert.True(Vector3D.Distance(at, r.F<Vector3D>("_llFoeAt")) < 1);
        d.Run(10);
        Assert.InRange(r.Said("WROG").Count, 2, 4);
    }

    [Fact]
    public void Laser_ReportsTheFoeOfTheAiBlock_InAFight()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(5000, 0, 0));
        // Beyond the range of the turrets: the AI Offensive block has only an id, the AI Flight block the place it turns to.
        d.Enemy(77);
        d.Move.V["LookAtPosition"] = new Vector3D(0, 1800, 0);
        w.Tick("atak"); d.Run(3);
        Assert.Equal("Fight", d.State);
        Assert.NotEmpty(r.Said("WROG"));
        Assert.StartsWith("id=77;poz=0,1800,0;", Radio.Text(r.Said("WROG")[0]));
    }

    [Fact]
    public void Laser_FoeWithoutAWay_IsNotToldLater()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(5000, 0, 0));
        r.Jam(); d.Run(2);
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe(55, Vector3D.Zero, Vector3D.Zero);
        d.Run(5);
        d.Gatlings[0].F["GetTargetedEntity"] = a => default(MyDetectedEntityInfo);
        r.Jam(false);
        Until(w, () => r.Linked, 60, "the link again");
        d.Run(10);
        Assert.Empty(r.Said("WROG"));
        Assert.Equal(0, r.F<int>("_llFoeN"));
    }

    [Fact]
    public void Laser_BrokenLink_AimsAgainWhereTheBaseIsNow()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(3000, 0, 0));
        r.Vel = new Vector3D(0, 20, 0); r.Everywhere = true;
        Until(w, () => r.Linked, 30, "a link");
        r.Everywhere = false; r.Deaf = true;
        d.Run(25);
        int n = r.Shots.Count;
        r.Jam(); d.Run(30);
        r.Jam(false);
        int m = r.Shots.Count;
        Assert.True(m > n, "it did not aim while the link was down");
        Until(w, () => r.Shots.Count > m, 25, "another try");
        foreach (var s in r.Shots.Skip(n)) Assert.True(s.Off < 10, "aimed " + s.Off + " m beside the antenna of the base");
        d.Run(3);
        Assert.True(r.Linked);
    }

    [Fact]
    public void Laser_NextAntennaTakesItsTurn()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        d.Lasers[0].V["Hidden"] = true;
        Until(w, () => r.Shots.Count > 0, 15, "the first try");
        d.Run(18);
        Assert.Single(r.Shots);
        Assert.Same(d.Lasers[0], r.Shots[0].Ant);
        d.Run(6);
        Assert.Same(d.Lasers[1], r.Shots[1].Ant);
        Assert.True(r.Linked);
    }

    [Fact]
    public void Laser_AHiddenAntennaOfTheBase_IsLeftForTheOther()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        r.Ants[0].V["Hidden"] = true;
        Until(w, () => d.F<bool>("_llUp"), 80, "a link to the other antenna");
        Assert.True(r.Linked);
    }

    [Fact]
    public void Laser_BaseAnswersWithOneAntenna_ThenAnother_AimsAtTheNewOne()
    {
        // As a base would answer that gives each ship one of her antennas: her script is still, the test speaks for it.
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        w.Halt(r.Pb);
        Vector3D one = Radio.At(r.Ants[0]), two = Radio.At(r.Ants[1]);
        Func<Vector3D, string> says = p => "n=1;on=0;v=0,0,0;p0=" + p.X.ToString("0") + "," + p.Y.ToString("0") + "," + p.Z.ToString("0") + ";";
        r.Ants[0].V["Hidden"] = true;
        d.Run(50, i => { if (i % 18 == 0) r.Tell(r.BaseId, "LASER", says(one)); });
        Assert.True(r.Shots.Count >= 2);
        foreach (var s in r.Shots) Assert.True(Vector3D.Distance(s.At, one) < 1, "aimed at " + s.At);
        int n = r.Shots.Count;
        d.Run(65, i => { if (i % 18 == 0) r.Tell(r.BaseId, "LASER", says(two)); });
        Assert.True(r.Shots.Count > n);
        foreach (var s in r.Shots.Skip(n)) Assert.True(Vector3D.Distance(s.At, two) < 1, "aimed at " + s.At + ", which the base no longer lists");
        Assert.True(r.Linked);
    }

    [Fact]
    public void Laser_TwoPairs_TwoLinks()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        Until(w, () => r.Links == 1, 15, "a link");
        d.Run(3);
        Assert.Contains("LASER: lacze 1/2", d.Panel);
        Until(w, () => r.Links == 2, 25, "the second link");
        Assert.NotSame(r.Shots[0].Ant, r.Shots[1].Ant);
        Assert.True(Vector3D.Distance(r.Shots[0].At, r.Shots[1].At) > 12);
        d.Run(3);
        Assert.Contains("LASER: lacze 2/2", d.Panel);
    }

    [Fact]
    public void Laser_OneLinkBlocked_OtherKeepsIt_NoRadio()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(5000, 0, 0));
        Until(w, () => r.Links == 2, 25, "the second link");
        foreach (var hidden in d.Lasers.Concat(r.Ants).ToList())
        {
            hidden.V["Hidden"] = true;
            d.Run(60, i => { Radii(d, Short); Assert.True(d.F<bool>("_llUp")); });
            Assert.Equal(1, r.Links);
            hidden.V["Hidden"] = false;
            Until(w, () => r.Links == 2, 65, "the second link again", () => Radii(d, Short));
        }
    }

    [Fact]
    public void Laser_AntennasCloserThan12m_OneLinkOnly()
    {
        var w = new World(); var d = new Drone(w);
        // Beside the first one: 5 m.
        foreach (var v in new[] { "Position", "Min" }) d.Lasers[1].V[v] = new Vector3I(6, 3, -1);
        d.Lasers[1].V["Max"] = new Vector3I(7, 3, -1);
        Assert.InRange(Vector3D.Distance(Radio.At(d.Lasers[0]), Radio.At(d.Lasers[1])), 1, 11.9);
        var r = new Radio(w, d, new Base(w, new Vector3D(1000, 0, 0)));
        d.Boot(); d.Run(90);
        Assert.Equal(1, r.Links);
        Assert.Single(r.Shots);
        Assert.Contains("LASER: lacze 1/2", d.Panel);
    }

    [Fact]
    public void Laser_BaseListsOneAntenna_OneLink()
    {
        var w = new World(); var d = new Drone(w);
        var r = new Radio(w, d, new Base(w, new Vector3D(1000, 0, 0)), false);
        d.Boot(); d.Run(90);
        Assert.Equal(1, r.Links);
        Assert.Single(r.Shots);
        Assert.Contains("LASER: lacze 1/2", d.Panel);
    }

    [Fact]
    public void Laser_Two_Off_OneLinkOnly()
    {
        Apart("LaserTwo", () =>
        {
            var w = new World(); Drone d;
            var r = Near(w, out d, new Vector3D(1000, 0, 0));
            d.Run(90);
            Assert.Equal(1, r.Links);
            Assert.Single(r.Shots);
        });
    }

    [Fact]
    public void Laser_RangeFollowsDistance()
    {
        var w = new World(); Drone d;
        Silent(w, out d, new Vector3D(5000, 0, 0));
        foreach (var a in d.Lasers) Assert.InRange(a.Get<float>("Range"), 6500 * 0.95f, 6500 * 1.05f);
    }

    [Fact]
    public void Laser_BaseBusy_AsksOn()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        // She keeps one ship on all her antennas: another one has her, and a third asks too.
        Action hold = () => { foreach (long other in new long[] { 800001, 800002 }) r.Tell(other, "LASER", "n=1;on=1;v=0,0,0;p0=900,0,0;", r.BaseId); };
        w.Reachable.Add(800001); w.Reachable.Add(800002);
        hold();
        d.Run(30, i => { if (i % 12 == 0) hold(); });
        Assert.Contains(w.Sent, s => s.From == r.BaseId && s.To == d.Pb.Get<long>("EntityId") && Radio.Text(s) == "zajety=1");
        Assert.Equal(0, d.F<long>("_llPeer"));
        Assert.Contains("LASER: szukam bazy", d.Panel);
        Assert.InRange(r.Said("LASER").Count(s => s.To == 0), 4, 8);
        Assert.Empty(r.Shots);
        // The others are gone: she is free 120 s later, and the next call links.
        Until(w, () => d.F<bool>("_llUp"), 135, "a link to the free base");
    }

    [Fact]
    public void Laser_NoAntennas_NoException_TextSaysSo()
    {
        var w = new World(); var d = new Drone(w);
        foreach (var a in d.Lasers) w.Destroy(a);
        var r = new Radio(w, d, new Base(w, new Vector3D(1000, 0, 0)));
        d.Boot();
        d.Gatlings[0].F["GetTargetedEntity"] = a => Foe(55, Vector3D.Zero, Vector3D.Zero);
        d.Run(20);
        Assert.Contains("LASER: brak anten", d.Panel);
        Assert.Empty(r.Said("LASER"));
        Radii(d, Far);
    }

    // ---- radio silence

    [Fact]
    public void Stealth_LinkUp3s_AntennasShort()
    {
        var w = new World(); Drone d;
        Near(w, out d, new Vector3D(1000, 0, 0));
        Until(w, () => d.F<bool>("_llUp"), 30, "a link");
        d.Run(2);
        Radii(d, Far);
        Assert.Contains("Radio: 3500 m", d.Panel);
        d.Run(2);
        Radii(d, Short);
        d.Run(1);
        Assert.Contains("Radio: cisza (laser)", d.Panel);
    }

    [Fact]
    public void Stealth_LinkLost_RadioBackAtOnce()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        foreach (var a in d.Antennas) a.V["EnableBroadcasting"] = false;
        d.Antennas[1].V["Enabled"] = false;
        r.Jam();
        d.Run(1.2);
        Radii(d, Far);
        foreach (var a in d.Antennas) { Assert.True(a.Get<bool>("EnableBroadcasting")); Assert.True(a.Get<bool>("Enabled")); }
    }

    [Fact]
    public void Stealth_DamagedWithLink_AsksOverLaser_RangeStaysShort()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(5000, 0, 0));
        d.Run(60);
        Hurt(w, d);
        bool comes = false;
        d.Run(30, i => { r.Work(); foreach (var a in d.Antennas) Assert.True(a.Get<float>("Radius") <= Short); comes |= d.F<bool>("_nhComes"); });
        Assert.NotEmpty(r.Said("NAPRAWA"));
        Assert.True(comes, "the drone beside the base did not hear it over the laser");
        foreach (var a in d.Antennas) Assert.DoesNotContain("SWFNet zasieg", a.Get<string>("CustomData"));
    }

    [Fact]
    public void Stealth_DockingOverLaser()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(-3101.25, 0, 0));
        w.Tick("wroc");
        float most = 0;
        r.Fly(250, () => { if (d.State != "Docked") most = Math.Max(most, d.Antennas.Max(a => a.Get<float>("Radius"))); });      // docked it gives the link back
        Assert.True(d.State == "Docked", d.State + ", " + d.F<string>("_why") + ", " + w.Pos);
        Assert.Equal(Short, most);
    }

    [Fact]
    public void Stealth_Off_AlwaysRadioRange()
    {
        Apart("Stealth", () =>
        {
            var w = new World(); Drone d;
            var r = Near(w, out d, new Vector3D(1000, 0, 0));
            Until(w, () => d.F<bool>("_llUp"), 30, "a link");
            d.Run(62); Hurt(w, d);
            d.Run(30, i => Radii(d, Far));
            Assert.NotEmpty(r.Said("NAPRAWA"));
            Assert.Contains("Radio: 3500 m", d.Panel);
        });
    }

    // With this switch of CONFIG off. test: without anything from outside it.
    // In a domain of its own: a static readonly is a constant to code that is compiled already, and the other tests have compiled it with true.
    static void Apart(string flag, Action test)
    {
        var dom = AppDomain.CreateDomain(flag, null, new AppDomainSetup
        {
            ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
            ConfigurationFile = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile
        });
        try
        {
            string bad = ((Off)dom.CreateInstanceAndUnwrap(typeof(Off).Assembly.FullName, "TestsRadio+Off")).Run(flag, test.Method);
            Assert.True(bad == "", bad);
        }
        finally { AppDomain.Unload(dom); }
    }

    public class Off : MarshalByRefObject
    {
        /// <summary>What went wrong, "" = nothing.</summary>
        public string Run(string flag, System.Reflection.MethodInfo test)
        {
            try
            {
                typeof(Prog).GetField(flag, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, false);
                test.Invoke(Activator.CreateInstance(test.DeclaringType, true), null);
                return "";
            }
            catch (Exception e) { return e.ToString(); }
        }
    }

    [Fact]
    public void Stealth_IgnoredAntenna_Untouched()
    {
        var w = new World(); var d = new Drone(w);
        d.Antennas[1].V["CustomName"] = "Antenna Ignore"; d.Antennas[1].V["EnableBroadcasting"] = false;
        var r = new Radio(w, d, new Base(w, new Vector3D(1000, 0, 0)));
        d.Boot();
        Until(w, () => d.F<bool>("_llUp"), 30, "a link");
        d.Run(6);
        Assert.Equal(Short, d.Antennas[0].Get<float>("Radius"));
        r.Jam(); d.Run(3);
        Assert.Equal(Far, d.Antennas[0].Get<float>("Radius"));
        foreach (var p in new[] { "Radius", "Enabled", "EnableBroadcasting" }) Assert.DoesNotContain(p, d.Antennas[1].Log);
    }

    [Fact]
    public void Stealth_NoWritesWhenNothingChanges()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        Until(w, () => d.F<bool>("_llUp"), 30, "a link");
        foreach (var a in d.Antennas) a.Log.Clear();
        d.Run(30);
        foreach (var a in d.Antennas) Assert.Equal(new[] { "Radius" }, a.Log);
        foreach (var a in d.Lasers) a.Log.Clear();
        d.Run(30);
        foreach (var a in d.Lasers) Assert.Empty(a.Log);
        Assert.True(r.Linked);
    }

    // ---- a laser link is not always a way to the base

    [Fact]
    public void Stealth_LinkToSomebodyElse_IsNoLinkToTheBase()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        r.Jam(); Radio.Elsewhere(d.Lasers[0]);
        d.Run(60, i => Radii(d, Far));
        Assert.DoesNotContain("LASER: lacze", d.Panel);
        // The other antenna finds the base; the link the player made is left alone.
        r.Jam(false);
        Until(w, () => r.Linked, 60, "a link beside the one of the player");
        d.Run(9);                                       // her next word says that she is connected, then QuietAfter
        Assert.DoesNotContain(r.Shots, s => s.Ant == d.Lasers[0]);
        Assert.Equal(MyLaserAntennaStatus.Connected, d.Lasers[0].Get<MyLaserAntennaStatus>("Status"));
        Radii(d, Short);
    }

    [Fact]
    public void Stealth_LinkToSomebodyElse_ItStillDocks()
    {
        var w = new World(); Drone d;
        var at = new Vector3D(-3101.25, 0, 0);
        var r = Near(w, out d, at, true);
        r.Jam(); Radio.Elsewhere(d.Lasers[0]);
        w.Tick("wroc");
        r.Fly(300);
        Assert.True(d.State == "Docked", d.State + ", " + d.F<string>("_why") + ", " + w.Pos);
    }

    [Fact]
    public void Stealth_BaseScriptHalted_RadioComesBack()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        w.Halt(r.Pb);
        d.Run(12);
        Assert.True(r.Linked);
        Radii(d, Far);
        int n = r.Shots.Count;
        d.Run(60);
        Assert.True(r.Linked);
        Assert.Equal(n, r.Shots.Count);                 // what is connected is not cut, and a second link is not aimed by old news
        Radii(d, Far);
    }

    [Fact]
    public void Stealth_PortSilentOverLaser_RadioComesBack_AndItDocks()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(-3101.25, 0, 0), true);
        r.Relay = false;
        w.Tick("wroc");
        r.Fly(9);
        Radii(d, Short);
        r.Fly(4);
        Radii(d, Far);
        // It stays loud all the way, also when the port has answered.
        r.Fly(300, () => { if (d.State != "Docked") Radii(d, Far); });
        Assert.True(d.State == "Docked", d.State + ", " + d.F<string>("_why") + ", " + w.Pos);
    }

    // Seconds of flight with a port that answers once a second whenever it and the ship hear each other.
    static void Port(Drone d, Radio r, double sec, Action each = null)
    {
        d.Run(sec, i => { if (each != null) each(); if (i % 6 == 0 && r.PortHears) r.B.Answer(d); });
    }

    [Fact]
    public void Stealth_Doomed_PortSilentOverLaser_LoudAtOnce_WarheadCountsOn()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(-1800, 0, 0), true);
        r.Relay = false;
        w.Tick("wroc"); Port(d, r, 5);
        Radii(d, Short);                                // 10 s are not over: the state itself makes it loud
        d.GyrosWork(false);
        for (int i = 0; i < 60 && d.State != "Doomed"; i++) Port(d, r, World.Dt);
        Assert.Equal("Doomed", d.State);
        Radii(d, Far);
        Port(d, r, 6);
        Port(d, r, 60, () => { Radii(d, Far); Assert.True(d.Warhead.Get<bool>("IsCountingDown"), d.F<string>("_why")); });
    }

    [Fact]
    public void Doomed_ArmsAfterRadioReturns_NoComeAndGetMe()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(-1800, 0, 0), true);
        r.Relay = false;
        w.Tick("wroc"); Port(d, r, 5);
        d.GyrosWork(false);
        bool asked = false;
        for (int i = 0; i < 120 && !d.Warhead.Get<bool>("IsCountingDown"); i++) { Port(d, r, World.Dt); asked |= d.F<string>("_why").EndsWith("zabierz mnie"); }
        Assert.True(asked, "it never waited beside a base it does not hear");
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
        d.Run(1);
        Assert.Equal("gyro zniszczone", d.F<string>("_why"));
        Assert.DoesNotContain("zabierz", d.Panel);
    }

    [Fact]
    public void Stealth_Home_ThenDoomed_KeepsTheLatch()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(-1800, 0, 0), true);
        r.Relay = false;
        w.Tick("wroc"); Port(d, r, 13);
        Radii(d, Far);
        d.GyrosWork(false);
        Port(d, r, 30, () => Radii(d, Far));
        Assert.Equal("Doomed", d.State);
        d.GyrosWork(true);
        Port(d, r, 6, () => Radii(d, Far));
        Assert.Equal("Home", d.State);
    }

    [Fact]
    public void Stealth_Fight_PortSilentOverLaser_RadioComesBack_LeashHolds()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        r.Relay = false;
        d.Enemy(11); w.Tick("atak");
        Port(d, r, 9);
        Radii(d, Short);
        Port(d, r, 4);
        Radii(d, Far);
        Port(d, r, 60, () => Radii(d, Far));            // also when the port answers again
        Assert.Equal("Fight", d.State);
        Assert.Equal(2, d.F<int>("_leash"));
        Assert.InRange(d.F<double>("_time") - d.F<double>("_ballT"), 0, 3);
        // RadioRange reaches farther than LeashM: out there the base still hears the ship.
        w.Pos = new Vector3D(-2100, 0, 0);
        Port(d, r, 2);
        Assert.Equal("Home", d.State);
        Assert.Equal("za daleko od bazy", d.F<string>("_homeWhy"));
    }

    [Fact]
    public void Stealth_BothLinkedElsewhere_NoFlapping()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        r.Jam(); Radio.Elsewhere(d.Lasers[0]); Radio.Elsewhere(r.Ants[0]);
        int shorts = 0; float was = Far;
        d.Run(130, i =>
        {
            float m = d.Antennas[0].Get<float>("Radius");
            if (m == Short && was != Short) shorts++;
            was = m;
        });
        Assert.Equal(1, shorts);
        Radii(d, Far);
    }

    [Fact]
    public void Stealth_AntennaShotOffStillLinked_IsNoLink()
    {
        var w = new World(); var d = new Drone(w);
        var r = new Radio(w, d, new Base(w, new Vector3D(1000, 0, 0)), false);
        d.Boot();
        Until(w, () => r.Linked, 30, "a link");
        d.Run(6);
        Radii(d, Short);
        var wreck = w.NewGrid("Wreck", () => ((IMyCubeGrid)w.Grid.O).WorldMatrix, true);
        r.Shots[0].Ant.V["CubeGrid"] = wreck.O;
        d.Run(2);
        d.Run(40, i => Radii(d, Far));
        Assert.True(r.Linked);
        Assert.False(d.F<bool>("_llUp"));
    }

    // ---- the link given back

    // Linked in space, then locked to the port of the base.
    static Radio Berthed(World w, out Drone d)
    {
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        d.SitIn(r.B.Port); d.Run(4);
        Assert.Equal("Docked", d.State);
        return r;
    }

    static List<Sent> Ends(Radio r) { return r.Said("LASER").Where(s => Radio.Text(s).Contains("koniec=1")).ToList(); }

    [Fact]
    public void Laser_Docked_LinkReleased_BaseToldOnce()
    {
        var w = new World(); Drone d;
        var r = Berthed(w, out d);
        Assert.False(r.Linked);
        foreach (var a in d.Lasers) Assert.Equal(MyLaserAntennaStatus.Idle, a.Get<MyLaserAntennaStatus>("Status"));
        Assert.False(d.F<bool>("_llUp"));
        int said = r.Said("LASER").Count, shots = r.Shots.Count;
        d.Run(60);
        Assert.Equal("koniec=1", Radio.Text(Assert.Single(Ends(r))));
        Assert.Equal(r.BaseId, Ends(r)[0].To);
        Assert.Equal(0L, r.F<long>("_llPeer"));         // she is free at once
        Assert.Equal(said, r.Said("LASER").Count);      // one word with places in it would take her again
        Assert.Equal(shots, r.Shots.Count);
        Assert.Contains("LASER: zwolniony", d.Panel);
    }

    [Fact]
    public void Laser_RecompiledInPort_StillFreesTheBase()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        d.SitIn(r.B.Port);
        // Docked and saved in this run; compiled anew before the word to the base is out.
        w.Tick(); string saved = d.Storage;
        World.Set(r.Prog, "_llPeer", d.Pb.Get<long>("EntityId"));
        int ends = Ends(r).Count;
        d.Boot(saved); d.Run(3);
        Assert.Equal("Docked", d.State);
        Assert.Equal(ends + 1, Ends(r).Count);
        Assert.Equal(0L, r.F<long>("_llPeer"));
    }

    [Fact]
    public void Laser_BaseSilentForLong_RangeStopsGrowing()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        w.Halt(r.Pb); foreach (var a in r.Ants) a.V["IsFunctional"] = false;
        d.Run(150);
        float m = d.Lasers[0].Get<float>("Range");
        d.Run(300);
        Assert.InRange(d.Lasers[0].Get<float>("Range"), m * 0.9f, m * 1.1f);
        Assert.InRange(m, 5000, 20000);                // still wide enough for a base that went on flying
    }

    [Fact]
    public void Laser_MovingBaseSilentForLong_RangeStopsGrowing()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        r.Vel = new Vector3D(50, 0, 0); d.Run(7);
        Assert.Equal(50, d.F<Vector3D>("_llVel").X, 1);
        w.Halt(r.Pb); foreach (var a in r.Ants) a.V["IsFunctional"] = false;
        d.Run(150);
        float m = d.Lasers[0].Get<float>("Range");
        d.Run(300);
        Assert.InRange(d.Lasers[0].Get<float>("Range"), m * 0.9f, m * 1.1f);
    }

    [Fact]
    public void Laser_BlockTakesLess_IsNotToldEverySecond()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        foreach (var a in d.Lasers) { var b = a; b.F["set_Range"] = x => { b.V["Range"] = Math.Min((float)x[0], 3000f); return null; }; }
        w.Halt(r.Pb); foreach (var a in r.Ants) a.V["IsFunctional"] = false;
        d.Run(40);
        int n = d.Lasers[0].Log.Count(x => x == "Range");
        d.Run(60);
        Assert.Equal(3000f, d.Lasers[0].Get<float>("Range"));
        Assert.Equal(n, d.Lasers[0].Log.Count(x => x == "Range"));
        // Changed by hand: put right.
        d.Lasers[0].V["Range"] = 100f; d.Run(3);
        Assert.Equal(3000f, d.Lasers[0].Get<float>("Range"));
    }

    [Fact]
    public void Laser_LeavesPort_LinksAgain()
    {
        var w = new World(); Drone d;
        var r = Berthed(w, out d);
        w.Tick("atak");
        r.Fly(60);
        Assert.Equal("Fight", d.State);
        Assert.True(r.Linked);
        Assert.True(d.F<bool>("_llUp"));
        Assert.True(r.Shots.Last().Off < 1, "aimed " + r.Shots.Last().Off + " m beside");
    }

    [Fact]
    public void Laser_Command_ReleasesAndHolds_ThenReturns()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        w.Tick("Laser");
        d.Run(3);
        Assert.Equal("Laser zwolniony", d.F<string>("_why"));
        Assert.False(r.Linked);
        int said = r.Said("LASER").Count;
        w.Tick("atak"); d.Enemy(11);                    // in every state
        d.Run(60);
        Assert.Equal("Fight", d.State);
        Assert.False(r.Linked);
        Assert.Equal(said, r.Said("LASER").Count);
        w.Tick("laser");
        Assert.Equal("Laser wlaczony", d.F<string>("_why"));
        d.Run(1.2);
        Assert.True(r.Said("LASER").Count > said, "it does not ask at once");
        Until(w, () => r.Linked, 10, "the link again");
        Assert.Single(Ends(r));
    }

    [Fact]
    public void Laser_ManualRelease_SurvivesRecompile()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        w.Tick("laser"); d.Run(3);
        d.Boot(d.Storage); d.Run(40);
        Assert.False(r.Linked);
        Assert.Contains("LASER: zwolniony", d.Panel);
        w.Tick("laser"); d.Run(1);
        d.Boot(d.Storage); d.Run(20);
        Assert.True(r.Linked);
    }

    [Fact]
    public void Laser_Released_RadioAtFullRange()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        w.Tick("laser");
        d.Run(1.2);
        d.Run(30, i => Radii(d, Far));
        // And in the port.
        w = new World();
        Berthed(w, out d);
        d.Run(30, i => Radii(d, Far));
    }

    [Fact]
    public void Laser_Released_BaseTakesAnotherShipAtOnce()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        const long other = 800001;
        w.Reachable.Add(other);
        Action ask = () => r.Tell(other, "LASER", "n=1;on=0;v=0,0,0;p0=900,0,0;", r.BaseId);
        Func<List<string>> told = () => w.Sent.Where(s => s.From == r.BaseId && s.To == other).Select(Radio.Text).ToList();
        ask(); d.Run(4);
        Assert.All(told(), t => Assert.Equal("zajety=1", t));
        Assert.NotEmpty(told());
        w.Tick("laser"); d.Run(1);
        int n = told().Count;
        ask(); d.Run(6);
        Assert.StartsWith("n=2;", told()[n]);
        Assert.Equal(other, r.F<long>("_llPeer"));
    }

    [Fact]
    public void Stealth_NoDroneAnswersOverLaser_RadioComesBack()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        r.Relay = false;
        d.Run(60); Hurt(w, d);
        Until(w, () => r.Said("NAPRAWA").Count > 0, 60, "a call", r.Work);
        Radii(d, Short);
        d.Run(8, i => { r.Work(); Radii(d, Short); });
        d.Run(4, i => r.Work());
        Radii(d, Far);
        Until(w, () => d.F<bool>("_nhComes"), 30, "a drone that comes", r.Work);
        // It is reached only by radio: silence would lose it again.
        d.Run(20, i => { r.Work(); Radii(d, Far); });
        Assert.True(d.F<bool>("_nhComes"));
        w.Slim(d.Gatlings[0]).V["CurrentDamage"] = 0f;
        Until(w, () => d.F<long>("_nhWho") == 0, 90, "the end of the work", r.Work);
        d.Run(6);
        Radii(d, Short);
    }

    [Fact]
    public void Stealth_ABusyDroneThatAnswers_IsAnAnswer()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        d.Run(60); Hurt(w, d);
        int seen = 0;
        d.Run(100, i =>
        {
            int n = r.Said("NAPRAWA").Count;
            if (n > seen) { seen = n; r.Tell(Radio.Welder, "MOGE", "daleko=50;wlasciciel=1;gotowy=0"); }
            Radii(d, Short);
        });
        Assert.True(seen > 4);
    }

    [Fact]
    public void Stealth_ADroneThatSaysNo_IsAnAnswer()
    {
        var w = new World(); Drone d;
        var r = Silent(w, out d, new Vector3D(1000, 0, 0));
        d.Run(60); Hurt(w, d);
        int seen = 0;
        d.Run(100, i =>
        {
            int n = r.Said("NAPRAWA").Count;
            if (n > seen) { seen = n; r.Tell(Radio.Welder, "NIE", "powod=za daleko"); }
            Radii(d, Short);
        });
        Assert.True(seen > 4);
    }

    // ---- the drone in the nozzle of a thruster

    [Fact]
    public void Nozzle_RepairAskOff_AMarkedThrusterBurnsAgain()
    {
        Apart("RepairAsk", () =>
        {
            var w = new World(); var d = new Drone(w);
            var t = d.Thrusters[0];
            t.V["CustomData"] = Mark; t.V["Enabled"] = false;
            d.Boot(); d.Run(2);
            Assert.True(t.Get<bool>("Enabled"));
            Assert.DoesNotContain(Mark, t.Get<string>("CustomData"));
        });
    }

    // Thruster 1 damaged, and the drone has failed from every side but that of its flame. Until it is dark for the drone.
    static P Nozzle(World w, Drone d, Radio r)
    {
        var t = d.Thrusters[0];
        d.Run(62);
        w.Slim(t).V["CurrentDamage"] = 500f;
        var dirs = d.F<Vector3I[]>("FixDirs");
        var front = Base6Directions.GetIntVector(t.Get<MyBlockOrientation>("Orientation").Forward);
        int all = 0;
        for (int i = 0; i < 6; i++) if (dirs[i] != front) all |= 1 << i;
        long id = t.Get<long>("EntityId");
        Until(w, () => !t.Get<bool>("Enabled"), 90, "a thruster dark for the drone", () => { d.F<Dictionary<long, int>>("_fxBan")[id] = all; r.Work(); });
        Assert.Contains(Mark, t.Get<string>("CustomData"));
        Assert.Equal("Idle", d.State);
        return t;
    }

    [Fact]
    public void Nozzle_AfterARecompile_TheThrusterStaysDark20s()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        var t = Nozzle(w, d, r);
        d.Boot();
        Assert.False(t.Get<bool>("Enabled"));
        d.Run(18, i => Assert.False(t.Get<bool>("Enabled")));
        d.Run(5);
        Assert.True(t.Get<bool>("Enabled"));
        Assert.DoesNotContain(Mark, t.Get<string>("CustomData"));
    }

    [Fact]
    public void Nozzle_ThePilotMovesTheStick_TheThrusterBurnsAtOnce()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        d.Sit(); w.Tick("stop");
        var t = Nozzle(w, d, r);
        d.Run(5, i => r.Work());
        Assert.False(t.Get<bool>("Enabled"));           // he only sits there
        w.Hover = true;                                  // the ship stands still all the same
        d.Pit.V["MoveIndicator"] = new Vector3(0, 0, -1);
        d.Run(0.5);
        Assert.True(t.Get<bool>("Enabled"));
        Assert.Equal("pilot leci", d.F<string>("_gsNo"));
        Assert.NotEmpty(r.Said("KONIEC"));
    }

    [Fact]
    public void Nozzle_AFightBegins_TheThrusterBurnsAndTheJobIsGone()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(1000, 0, 0));
        var t = Nozzle(w, d, r);
        w.Tick("atak"); d.Enemy(11); d.Run(1);
        Assert.Equal("Fight", d.State);
        Assert.True(t.Get<bool>("Enabled"));
        Assert.Null(d.F<object>("_fxJob"));
        Assert.Null(d.F<object>("_fxAlt"));
        int n = d.SentOn("SWFNet.praca").Count;
        d.Run(10);
        Assert.InRange(d.SentOn("SWFNet.praca").Count - n, 0, 6);       // no frames of a job every 0.3 s for nobody
    }

    [Fact]
    public void Damaged_WithTheWarheadCounting_IsSilent()
    {
        var w = new World(); Drone d;
        var r = Near(w, out d, new Vector3D(5000, 0, 0), true);
        r.Everywhere = true;
        d.Run(62); Hurt(w, d);
        d.Prog.TestEnter("Doomed");
        d.Charge(0);
        // The base is heard and far away: the warhead counts.
        d.Run(6, i => { if (i % 6 == 0) r.B.Answer(d); });
        Assert.Equal("Doomed", d.State);
        Assert.True(d.Warhead.Get<bool>("IsCountingDown"));
        Assert.Equal("wybuch", d.F<string>("_gsNo"));
        Assert.True(d.F<bool>("_nhQuiet"));
    }

    [Fact]
    public void CockpitRepaired_IsTakenBack()
    {
        var w = new World(); Drone d;
        Near(w, out d, new Vector3D(1000, 0, 0));
        d.Pit.V["IsFunctional"] = false; d.Run(4);
        Assert.Same(d.Rc.O, d.F<object>("_pit"));
        d.Pit.V["IsFunctional"] = true; d.Run(4);
        Assert.Same(d.Pit.O, d.F<object>("_pit"));
        w.Destroy(d.Rc); d.Run(4);
        Assert.Same(d.Pit.O, d.F<object>("_pit"));
    }

    // ---- how often it runs

    static UpdateFrequency Often(World w, Drone d) { return w.RuntimeOf(d.Pb).Get<UpdateFrequency>("UpdateFrequency"); }

    [Fact]
    public void Cadence_SlowAtRest_FastWithALink_SlowInThePort()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(70);
        Assert.Equal(UpdateFrequency.Update100, Often(w, d));
        // Free in space with a link: a link that breaks has to be seen at once.
        w = new World();
        Silent(w, out d, new Vector3D(1000, 0, 0));
        Assert.Equal(UpdateFrequency.Update10, Often(w, d));
        w = new World(); d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        var r = new Radio(w, d, b);
        d.SitIn(b.Port); d.Boot(); d.Run(60);
        Assert.Equal("Docked", d.State);
        Assert.Equal(UpdateFrequency.Update100, Often(w, d));
    }
}
