using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The link itself: who is the base, the first link by radio, the range, turning, flying away, losing and finding it again.</summary>
public class Tests1
{
    internal const double Radio = 2000;

    /// <summary>A base at the origin and a ship, both with the radio on, the scripts started.</summary>
    internal static World Pair(out Side b, out Side s, Vector3D ship, int shipAnts = 2)
    {
        var w = new World();
        b = w.Base("Baza", Vector3D.Zero);
        s = w.Ship("Skaut", ship, shipAnts);
        b.Radio = s.Radio = Radio;
        w.BootAll();
        return w;
    }

    // As LaserReach counts it: the farthest antenna of the other side, a part more and some metres more.
    static double Want(double far) { return far * (1 + Prog.TestSpare) + Prog.TestPad; }

    static int Aims(Side s) { return s.Ants.Sum(a => a.Count("SetTargetCoords")); }
    static int Connects(Side s) { return s.Ants.Sum(a => a.Count("Connect")); }
    static void Hide(bool on, params Side[] sides) { foreach (var x in sides) foreach (var a in x.Ants) a.V["Hidden"] = on; }

    // Every step: the two are linked. The radio is off, so a gap would also be a gap for a player who flies the ship from the base.
    static void LinkedAllTheTime(World w, Side b, Side s, double sec)
    {
        for (int i = 0, n = (int)Math.Round(sec / World.Dt); i < n; i++)
        {
            w.Tick();
            Assert.True(w.Linked(b, s), "no link at " + w.Time.ToString("0.0") + " s: " + s.Panel);
        }
    }

    [Fact]
    public void A_station_is_the_base_a_ship_is_not()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        w.Sec(1);
        Assert.True(b.F<bool>("_llBase"));
        Assert.False(s.F<bool>("_llBase"));
    }

    [Fact]
    public void A_base_that_flies_says_so_in_custom_data()
    {
        var w = new World();
        var b = w.Base("Baza latajaca", Vector3D.Zero, false);
        b.Pb.V["CustomData"] = "cos\n" + Prog.TestBaseWord.ToUpper();
        w.BootAll();
        w.Sec(1);
        Assert.True(b.F<bool>("_llBase"));
    }

    [Fact]
    public void Links_near_the_base_by_radio()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30), s.Panel);
        w.Sec(2);
        Assert.Equal(b.Id, s.F<long>("_llPeer"));
        Assert.Equal(s.Id, b.F<long>("_llPeer"));
        Assert.Contains("lacze 1/2", s.Panel);
        Assert.Contains("lacze 1/2", b.Panel);
    }

    [Fact]
    public void Only_the_ship_aims()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30), s.Panel);
        Assert.True(Aims(s) > 0 && Connects(s) > 0);
        Assert.Equal(0, Aims(b) + Connects(b));
    }

    [Fact]
    public void The_range_follows_the_distance()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        w.Sec(10);
        // 100 m: far less than the block could.
        foreach (var a in s.Ants.Concat(b.Ants)) Assert.InRange(a.Get<float>("Range"), Want(75) * 0.9, Want(125) * 1.1);

        s.Vel = new Vector3D(0, 100, 0);
        w.Sec(49);
        s.Vel = Vector3D.Zero;
        w.Sec(15);
        double far = Vector3D.Distance(s.Pos, b.Pos);
        Assert.InRange(far, 4900, 5100);
        foreach (var a in s.Ants.Concat(b.Ants)) Assert.InRange(a.Get<float>("Range"), Want(far - 25) * 0.9, Want(far + 25) * 1.1);
    }

    [Fact]
    public void Holds_without_radio_all_the_way_to_5_km()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        b.Radio = s.Radio = 0;
        s.Vel = new Vector3D(0, 100, 0);
        LinkedAllTheTime(w, b, s, 49);
        s.Vel = Vector3D.Zero;
        LinkedAllTheTime(w, b, s, 20);
        Assert.Equal(0, w.Breaks);
        // The two still hear each other: nobody tells of silence.
        Assert.DoesNotContain("cisza", s.Panel);
        Assert.DoesNotContain("cisza", b.Panel);
        Assert.Contains("dystans 5.0 km", s.Panel);
    }

    [Fact]
    public void A_turn_by_180_degrees_takes_the_other_antenna()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 1000, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        P first = s.Ants.First(a => a.Get<MyLaserAntennaStatus>("Status") == MyLaserAntennaStatus.Connected);
        s.Turn(MatrixD.CreateRotationX(Math.PI));
        w.Sec(World.CutSec);
        Assert.Equal(0, s.Links);                       // the hull is in the way now
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10), s.Panel);
        Assert.NotSame(first, s.Ants.First(a => a.Get<MyLaserAntennaStatus>("Status") == MyLaserAntennaStatus.Connected));
    }

    [Fact]
    public void Both_pairs_link_when_both_are_in_sight()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(1000, 0, 0));    // from the side: every antenna sees every one
        bool two = w.Until(() => s.Links == 2, 4 * Prog.TestTry + 30);
        w.Sec(2);
        if (Prog.TestTwo) { Assert.True(two, s.Panel); Assert.Contains("lacze 2/2", s.Panel); }
        else Assert.Equal(1, s.Links);
    }

    [Fact]
    public void With_two_pairs_a_turn_leaves_no_gap()
    {
        if (!Prog.TestTwo) return;
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(1000, 0, 0));
        Assert.True(w.Until(() => s.Links == 2, 4 * Prog.TestTry + 30), s.Panel);
        b.Radio = s.Radio = 0;
        // A quarter turn: one antenna looks at the base now, the hull hides the other one.
        s.Turn(MatrixD.CreateRotationZ(Math.PI / 2));
        LinkedAllTheTime(w, b, s, 2 * Prog.TestTry);
        Assert.Equal(1, s.Links);
        Assert.Equal(1, w.Breaks);
        Assert.DoesNotContain("cisza", b.Panel);
    }

    // Two antennas of one grid so near to each other that the game could take the wrong one: the second pair is never tried.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Antennas_too_near_to_each_other_keep_one_link(bool onShip)
    {
        if (!Prog.TestTwo) return;
        double near = Prog.TestApart - 1;
        var w = new World();
        var b = w.Base("Baza", Vector3D.Zero, true, onShip ? 2 : 0);
        var s = w.Ship("Skaut", new Vector3D(1000, 0, 0), onShip ? 0 : 2);
        var few = onShip ? s : b;
        few.AddAnt("Laser 1", new Vector3D(0, near / 2, 0), Vector3D.Up);
        few.AddAnt("Laser 2", new Vector3D(0, -near / 2, 0), Vector3D.Down);
        b.Radio = s.Radio = Radio;
        w.BootAll();
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10), s.Panel);
        int tries = Connects(s);
        LinkedAllTheTime(w, b, s, 4 * Prog.TestTry);
        Assert.Equal(tries, Connects(s));
        Assert.Equal(1, s.Links);
        Assert.Equal(0, w.Breaks);
    }

    [Fact]
    public void Antennas_just_far_enough_from_each_other_link_twice()
    {
        if (!Prog.TestTwo) return;
        double apart = Prog.TestApart;
        var w = new World();
        var b = w.Base("Baza", Vector3D.Zero);
        var s = w.Ship("Skaut", new Vector3D(1000, 0, 0), 0);
        s.AddAnt("Laser 1", new Vector3D(0, apart / 2, 0), Vector3D.Up);
        s.AddAnt("Laser 2", new Vector3D(0, -apart / 2, 0), Vector3D.Down);
        b.Radio = s.Radio = Radio;
        w.BootAll();
        Assert.True(w.Until(() => s.Links == 2, 4 * Prog.TestTry + 30), s.Panel);
    }

    [Fact]
    public void A_hidden_antenna_of_the_base_does_not_stop_the_other_one()
    {
        Side b, s;
        // One antenna on the ship: it must try the second antenna of the base after the nearest one gave no link.
        var w = Pair(out b, out s, new Vector3D(1000, 0, 0), 1);
        P near = b.Ants.OrderBy(a => Vector3D.Distance(w.At(a), w.At(s.Ants[0]))).First();
        near.V["Hidden"] = true;
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10), s.Panel);
        Assert.NotEqual(MyLaserAntennaStatus.Connected, near.Get<MyLaserAntennaStatus>("Status"));
    }

    [Fact]
    public void Finds_the_base_again_after_the_link_broke_out_of_radio_reach()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        b.Radio = s.Radio = 0;
        s.Vel = new Vector3D(0, 100, 0);
        w.Sec(29);
        s.Vel = Vector3D.Zero;
        w.Sec(5);
        Hide(true, b, s);                               // something flies through the beam
        w.Sec(30);
        Assert.Equal(0, s.Links);
        Assert.Contains("BRAK LACZA", s.Panel);
        Hide(false, b, s);
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10), s.Panel);
        w.Sec(2 * Prog.TestSay + 1);
        Assert.DoesNotContain("cisza", b.Panel);
        Assert.DoesNotContain("cisza", s.Panel);
    }

    // The base flies on while the link is down: the ship aims at where the base is now, not at where it was.
    [Fact]
    public void Finds_a_base_that_flew_on_while_the_link_was_down()
    {
        var w = new World();
        var b = w.Base("Baza latajaca", Vector3D.Zero, false);
        b.Pb.V["CustomData"] = Prog.TestBaseWord;
        var s = w.Ship("Skaut", new Vector3D(0, 3000, 0));
        b.Radio = s.Radio = 2 * Radio;
        w.BootAll();
        Assert.True(w.Until(() => s.Links > 0, 30), s.Panel);
        b.Radio = s.Radio = 0;
        b.Vel = new Vector3D(20, 0, 0);                 // across the line to the ship, which stands: only the velocity of the base helps
        LinkedAllTheTime(w, b, s, 10);
        Vector3D was = b.Pos;
        Hide(true, b, s);
        w.Sec(30);
        Assert.Equal(0, s.Links);
        Assert.True(Vector3D.Distance(was, b.Pos) > 50 * World.AimPlay);
        Hide(false, b, s);
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10), s.Panel);
        w.Sec(2 * Prog.TestSay + 1);
        Assert.DoesNotContain("cisza", b.Panel);
        Assert.DoesNotContain("cisza", s.Panel);
    }

    // The ship flies off while the link is down, farther than the range the base had: the range of the base grows in the silence.
    [Fact]
    public void A_ship_that_flew_off_while_the_link_was_down_is_still_in_the_range_of_the_base()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        b.Radio = s.Radio = 0;
        s.Vel = new Vector3D(0, 100, 0);
        w.Sec(29);
        s.Vel = Vector3D.Zero;
        w.Sec(10);
        double had = b.Ants.Max(a => a.Get<float>("Range"));
        Hide(true, b, s);
        w.Sec(World.CutSec);
        s.Vel = new Vector3D(0, Prog.TestDrift * 0.9, 0);       // not faster than the range grows
        w.Sec(25);
        s.Vel = Vector3D.Zero;
        Assert.True(Vector3D.Distance(s.Pos, b.Pos) > had, "the test must leave the old range");
        Hide(false, b, s);
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10), s.Panel + "\n" + b.Panel);
        w.Sec(2 * Prog.TestSay + 1);
        Assert.DoesNotContain("cisza", b.Panel);
        Assert.DoesNotContain("cisza", s.Panel);
    }

    [Fact]
    public void A_ship_without_laser_antennas_does_not_take_the_base()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0), 0);
        w.Sec(20);
        Assert.Equal(0, b.F<long>("_llPeer"));
        Assert.Contains("brak anten", s.Panel);

        var s2 = w.Ship("Skaut 2", new Vector3D(0, -100, 0));
        s2.Radio = Radio;
        w.BootAll();
        Assert.True(w.Until(() => s2.Links > 0, 30), s2.Panel);
        Assert.Equal(s2.Id, b.F<long>("_llPeer"));
    }

    // Whatever a ship says: the base gives its place only to one that has a laser antenna.
    [Fact]
    public void The_base_does_not_pair_with_a_ship_that_tells_of_no_antenna()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0), 0);
        w.Sec(2);
        for (int i = 0; i < 5; i++)
        {
            w.Inject(s, b, "SWFNet", new VRage.MyTuple<long, long, string, string>(s.Id, b.Id, "LASER", "n=0;on=0;v=0,0,0;"));
            w.Sec(1);
            Assert.Equal(0, b.F<long>("_llPeer"));
        }
        Assert.Contains("wolna", b.Panel);
    }

    [Fact]
    public void The_base_keeps_one_ship_and_tells_the_second_that_it_is_busy()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        var s2 = w.Ship("Skaut 2", new Vector3D(0, -100, 0));
        s2.Radio = Radio;
        w.BootAll();
        w.Sec(20);
        Assert.Equal(s.Id, b.F<long>("_llPeer"));
        Assert.Equal(0, s2.Links);
        Assert.Contains("baza zajeta", s2.Panel);
    }

    [Fact]
    public void The_base_keeps_a_silent_ship_for_LaserLose_and_only_then_takes_another()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        var s2 = w.Ship("Skaut 2", new Vector3D(0, -100, 0));
        s2.Radio = Radio;
        w.BootAll();
        w.Sec(Prog.TestSay + 1);
        s.Off = true;                                   // its programmable block is gone
        foreach (var a in s.Ants) a.V["Enabled"] = false;
        // By the clock of the base, from the last word of the first ship that reached it.
        Func<double> silent = () => b.F<double>("_netT") - b.F<double>("_llGot");
        // Until the time is over the place stays with the first ship, and the second one is refused.
        for (int i = 0; silent() <= Prog.TestLose; i++)
        {
            Assert.True(b.F<long>("_llPeer") == s.Id, "given up after " + silent().ToString("0.0") + " s");
            Assert.Equal(0, s2.Links);
            Assert.True(i < 2 * Prog.TestLose / World.Dt, "the clock of the base stands");
            w.Tick();
        }
        Assert.Contains("baza zajeta", s2.Panel);
        // Then the place is free within one look of the base (1 s), and the next question of the second ship is answered.
        Assert.True(w.Until(() => b.F<long>("_llPeer") != s.Id, 1 + 2 * World.Dt), "kept for " + silent().ToString("0.0") + " s");
        Assert.True(w.Until(() => b.F<long>("_llPeer") == s2.Id, Prog.TestAsk + 2 * World.Dt), b.Panel);
        Assert.True(w.Until(() => s2.Links > 0, Prog.TestTry + 10), s2.Panel);
    }

    [Fact]
    public void A_ship_that_gives_the_link_up_frees_the_base_at_once_and_only_its_own_ship_can()
    {
        Side b, s;
        var w = Pair(out b, out s, new Vector3D(0, 100, 0));
        Assert.True(w.Until(() => s.Links > 0, 30));
        var s2 = w.Ship("Skaut 2", new Vector3D(0, -100, 0));
        s2.Radio = Radio;
        w.BootAll();
        w.Sec(Prog.TestSay + 1);
        // From a ship the base does not keep: nothing.
        w.Inject(s2, b, "SWFNet", new VRage.MyTuple<long, long, string, string>(s2.Id, b.Id, "LASER", "koniec=1;"));
        w.Sec(1);
        Assert.Equal(s.Id, b.F<long>("_llPeer"));
        // From its own ship, which then is silent and lets its antennas go.
        s.Off = true;
        foreach (var a in s.Ants) a.V["Enabled"] = false;
        w.Inject(s, b, "SWFNet", new VRage.MyTuple<long, long, string, string>(s.Id, b.Id, "LASER", "koniec=1;"));
        w.Sec(2 * World.Dt);
        Assert.NotEqual(s.Id, b.F<long>("_llPeer"));
        Assert.True(w.Until(() => b.F<long>("_llPeer") == s2.Id, Prog.TestAsk + 1), b.Panel);
        Assert.True(w.Until(() => s2.Links > 0, Prog.TestTry + 10), s2.Panel);
    }
}
