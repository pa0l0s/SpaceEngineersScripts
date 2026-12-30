using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The script on this ship: 272 t, 22 ion thrusters, the connector on the tail, several kinds of guns.</summary>
public class TestsShip
{
    // What a flight home into the port looked like.
    class Trip
    {
        public double Sec = -1, Touch = -1, Past, Off, Peak;
        public bool Overlap;
        public double Facing;
        public int Tries;
        public string End = "";
    }

    internal static bool Overlaps(World w, Base b)
    {
        // 1 cm of room: in the port the two faces touch.
        var a = World.Hull(w.Grid); a.HalfExtent -= 0.01;
        var c = World.Hull(b.Grid);
        return a.Intersects(ref c);
    }

    // From start at speed vel, command wroc, to the lock. magnet: how near the two faces have to be for "Connectable".
    static Trip Home(Vector3D start, Vector3D vel, MatrixD turn, double kg = 272000, double magnet = 0.6)
    {
        var w = new World { Mass = kg }; var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));      // the face of the port in the origin, out along +X
        b.Solid();
        w.W = turn; w.Pos = start; w.Vel = vel;
        d.Boot();
        w.Tick("wroc");
        var t = new Trip();
        double t0 = w.Time;
        Tests8.Fly(w, d, b, 600, 4000, i =>
        {
            if (d.State == "Docked") { if (t.Sec < 0) t.Sec = w.Time - t0; return; }
            t.Overlap |= Overlaps(w, b);
            t.Peak = Math.Max(t.Peak, w.Vel.Length());
            t.Tries = Math.Max(t.Tries, d.F<int>("_tries"));
            // Fly puts the port in reach right after this call and the script locks at once: the last speed seen here is that of the moment of Connectable.
            if (d.State == "Dock") t.Touch = Math.Abs(w.Vel.X);
            if (d.State == "Home" && w.Pos.X > 0 && Math.Abs(w.Pos.Y) < 5 && Math.Abs(w.Pos.Z) < 5) t.Past = Math.Max(t.Past, StandPoint(d, b) - w.Pos.X);
            if (d.State == "Dock" && d.Tip.X < 6) t.Off = Math.Max(t.Off, Math.Sqrt(d.Tip.Y * d.Tip.Y + d.Tip.Z * d.Tip.Z));
        }, magnet);
        t.Facing = Vector3D.Dot(World.Matrix(d.Con).Forward, b.Face.Forward);
        t.End = d.State + ", " + d.F<string>("_why") + ", " + w.Pos;
        Console.WriteLine("home from " + start.ToString("0") + " at " + vel.Length().ToString("0") + " m/s, " + kg / 1000 + " t, magnet " + magnet + ": docked after " + t.Sec.ToString("0.0") + " s, touch " + t.Touch.ToString("0.000")
            + " m/s, past the stand-off point " + t.Past.ToString("0.00") + " m, off the axis on the last 6 m " + t.Off.ToString("0.00") + " m, top speed " + t.Peak.ToString("0") + " m/s, tries " + t.Tries + ", overlap " + t.Overlap + ", end " + t.End);
        return t;
    }

    // m on the axis of the port where the script waits before it goes in.
    static double StandPoint(Drone d, Base b) { return d.Prog.TestStandDist(b.Face); }

    static void Good(Trip t)
    {
        Assert.True(t.Sec > 0, "not docked after 600 s: " + t.End);
        Assert.InRange(t.Touch, 0, 0.3);
        Assert.False(t.Overlap, "it went through the hull of the base");
        Assert.Equal(0, t.Tries);
        Assert.InRange(t.Off, 0, 0.3);
        Assert.True(t.Facing < -0.99, "its connector does not face the port: " + t.Facing);
    }

    [Fact]
    public void DocksTailFirst_FromTwoKm()
    {
        // From in front of the port, from the side, and from behind the base, where it has to fly round her; the magnet catches early or late.
        Good(Home(new Vector3D(2000, 0, 0), Vector3D.Zero, MatrixD.Identity));
        Good(Home(new Vector3D(300, 1950, -300), Vector3D.Zero, MatrixD.Identity, magnet: 1.5));
        Good(Home(new Vector3D(-2000, 150, 60), Vector3D.Zero, MatrixD.CreateRotationZ(1)));
    }

    [Fact]
    public void Docks_WithAFullHold()
    {
        // 100 t of cargo on board.
        Good(Home(new Vector3D(-1200, 1500, 500), new Vector3D(20, -30, 0), MatrixD.CreateRotationX(2), 372000));
    }

    [Fact]
    public void BrakingFitsTheMass()
    {
        // 100 m/s straight at the port: nose first, and tail first as after a turn. From 1000 m it only stops because it turns its six main thrusters to the port.
        foreach (double from in new[] { 2000.0, 1000 }) foreach (bool nose in new[] { true, false })
        {
            var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
            b.Solid();
            // The front of the cockpit is Down of the grid.
            w.W = MatrixD.CreateWorld(Vector3D.Zero, Vector3D.Up, nose ? Vector3D.Right : Vector3D.Left);
            w.Pos = new Vector3D(from, 0, 0); w.Vel = new Vector3D(-100, 0, 0);
            d.Boot();
            w.Tick("wroc");
            double at = -1, last = 0;
            Tests8.Fly(w, d, b, 300, 4000, i =>
            {
                if (at < 0 && w.Pos.X <= StandPoint(d, b) + 1.5) at = w.Vel.Length();
                last = w.Pos.X;
            });
            Console.WriteLine("braking from 100 m/s at " + from + " m, nose first " + nose + ": " + at.ToString("0.00") + " m/s at the stand-off point");
            Assert.True(at >= 0, "it never came to the stand-off point: x " + last);
            Assert.True(at < 5, "it came to the stand-off point at " + at + " m/s");
        }
    }

    [Fact]
    public void StandOff_IsOutsideTheBallWithTheWholeShip()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
        b.Solid();
        w.Pos = new Vector3D(1000, 0, 0);
        d.Boot(); b.Answer(d); d.Run(2);
        // However it is turned there: the corner of its box farthest from its centre of mass.
        var h = World.Hull(w.Grid);
        var corners = new Vector3D[8]; h.GetCorners(corners, 0);
        double far = corners.Max(c => Vector3D.Distance(c, w.Pos));
        double clear = Vector3D.Distance(new Vector3D(StandPoint(d, b), 0, 0), b.Centre) - b.Radius - far;
        Assert.InRange(clear, 5, 40);
    }

    static Drone Fighting(World w)
    {
        var d = new Drone(w);
        d.Boot(); d.Run(2);
        w.Tick("atak");
        d.Enemy(11);
        d.Run(3);
        Assert.Equal("Fight", d.State);
        return d;
    }

    [Fact]
    public void ReturnsWhenBigGunsAreEmpty()
    {
        var w = new World(); var d = Fighting(w);
        d.Rounds(0, d.BigGuns);
        d.Run(3);
        Assert.Equal("Home", d.State);
        Assert.Contains("amunicji", d.F<string>("_homeWhy"));
    }

    [Fact]
    public void StaysWhenOnlyGatlingsAreEmpty()
    {
        var w = new World(); var d = Fighting(w);
        d.Rounds(0, d.Gatlings.Concat(d.Interior).ToArray());
        d.Run(10);
        Assert.Equal("Fight", d.State);
        // One big gun with rounds is enough.
        d.Rounds(0, d.Gun, d.Assault[0]);
        d.Run(10);
        Assert.Equal("Fight", d.State);
    }

    [Fact]
    public void AllKindsOfAmmunitionAreCounted()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(2);
        Assert.Equal(9 * 5, d.F<int>("_ammo"));
        d.Rounds(0, d.Interior[0]);
        d.Run(2);
        Assert.Equal(8 * 5, d.F<int>("_ammo"));
    }

    [Fact]
    public void ReturnsWhenBigGunsAreBroken()
    {
        var w = new World(); var d = Fighting(w);
        foreach (var g in d.BigGuns) g.V["IsFunctional"] = false;
        d.Run(3);
        Assert.Equal("Home", d.State);
        Assert.Contains("dziala", d.F<string>("_homeWhy"));
    }

    [Fact]
    public void AShipWithoutGuns_SaysSo()
    {
        var w = new World(); var d = new Drone(w);
        foreach (var g in d.BigGuns.Concat(d.Gatlings).Concat(d.Interior)) w.Destroy(g);
        d.Boot(); d.Run(2);
        Assert.Equal("brak dzial", d.Prog.TestNotReady());
    }

    [Fact]
    public void Turrets_StayOn_OnTheWayHome()
    {
        var w = new World(); var d = Fighting(w);
        var turrets = d.Assault.Concat(d.Gatlings).Concat(d.Interior).ToList();
        Assert.True(d.Gun.Get<bool>("Enabled"));
        w.Tick("wroc"); d.Run(3);
        Assert.Equal("Home", d.State);
        foreach (var t in turrets) Assert.True(t.Get<bool>("Enabled"));
        Assert.False(d.Gun.Get<bool>("Enabled"));
        foreach (var state in new[] { "Idle", "Doomed", "Fight" })
        {
            d.Prog.TestEnter(state);
            foreach (var t in turrets) Assert.True(t.Get<bool>("Enabled"), state);
            Assert.Equal(state == "Fight", d.Gun.Get<bool>("Enabled"));
        }
    }

    [Fact]
    public void EnteringADroneState_SwitchesTheHydrogenThrusterOff()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); d.Run(2);
        foreach (var state in new[] { "Fight", "Home", "Idle", "Doomed" })
        {
            d.H2Thruster.V["Enabled"] = true;
            d.Prog.TestEnter(state);
            Assert.False(d.H2Thruster.Get<bool>("Enabled"), state);
        }
    }

    [Fact]
    public void Home_OnceTurnedTailFirst_ItDoesNotTurnBack()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(-101.25, 0, 0));
        b.Solid();
        w.Pos = new Vector3D(2000, 0, 0);
        d.Boot(); w.Tick("wroc");
        Func<double> tail = () => Vector3D.Dot(World.Matrix(d.Con).Forward, Vector3D.Left);      // 1 = the connector looks at the port
        bool turned = false;
        // Turned while it was fast; then something stops it, and at that speed it would not have begun to turn yet.
        Tests8.Fly(w, d, b, 90, 4000, i =>
        {
            if (!turned && tail() > 0.98) { turned = true; w.Vel = Vector3D.Zero; w.Pos = new Vector3D(300, 0, 0); }
            if (turned && w.Pos.X > 100) Assert.True(tail() > 0.9, "it turned back at " + w.Pos.X.ToString("0") + " m: " + tail());
        });
        Assert.True(turned);
    }

    [Fact]
    public void AGunWithIgnoreIsLeftAlone()
    {
        var w = new World(); var d = new Drone(w);
        d.Interior[0].V["CustomName"] = "Interior Turret Ignore";
        d.Boot(); d.Run(2);
        w.Tick("atak"); d.Run(2);
        Assert.Equal(8, d.F<List<IMyUserControllableGun>>("_guns").Count);
        Assert.DoesNotContain("Enabled", d.Interior[0].Log);
    }

    [Fact]
    public void HydrogenThrusterNotPlanned()
    {
        var with = new Drone(new World()); var without = new Drone(new World(), false);
        with.Boot(); without.Boot();
        with.Run(2); without.Run(2);
        double[] a = with.F<double[]>("_force"), b = without.F<double[]>("_force");
        Assert.Equal(b, a);
        // Right, left, up, down, back, forward as the cockpit looks.
        Assert.Equal(new[] { 2, 2, 4, 4, 4, 6 }.Select(n => (double)n * Drone.Ion), a);
        Assert.Single(with.F<List<IMyThrust>>("_h2Thr"));
        Assert.Empty(without.F<List<IMyThrust>>("_h2Thr"));
        Assert.Equal(22, with.F<List<IMyThrust>>("_thr").Count);
        // Without a pilot it burns no hydrogen, in a fight neither.
        Assert.False(with.H2Thruster.Get<bool>("Enabled"));
        with.Prog.TestEnter("Fight");
        Assert.False(with.H2Thruster.Get<bool>("Enabled"));
        with.Prog.TestH2Thrusters(true);
        Assert.True(with.H2Thruster.Get<bool>("Enabled"));
    }

    [Fact]
    public void Setup_ClearsNeutralTargeting()
    {
        var w = new World(); var d = new Drone(w);
        w.Search(d.Off).V["TargetingLockOptions"] = MyGridTargetingRelationFiltering.Enemy | MyGridTargetingRelationFiltering.Neutral;
        d.Boot();
        Assert.Equal(MyGridTargetingRelationFiltering.Enemy, w.Search(d.Off).Get<MyGridTargetingRelationFiltering>("TargetingLockOptions"));
    }

    [Fact]
    public void AsksForAPortOfFullSize()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot(); w.Tick("wroc"); d.Run(3);
        var asks = d.SentOn(Prog.TestDockChannel + ".ask").Select(s => (MyTuple<long, long, long, int, double, double>)s.Data).ToList();
        Assert.NotEmpty(asks);
        foreach (var q in asks)
        {
            Assert.Equal(0, q.Item4 & 32);
            Assert.InRange(q.Item5, 17, 18.5);          // half of 27.5 x 22.5 m across the connector, corner to corner
            Assert.Equal(37.5, q.Item6, 1);             // 15 cells behind its face
        }
    }

    [Fact]
    public void AxesComeFromTheCockpitWhenTheRemoteControlIsGone()
    {
        var w = new World(); var d = new Drone(w);
        w.W = MatrixD.CreateRotationX(0.4) * MatrixD.CreateRotationY(1.1);
        d.Boot(); d.Run(2);
        Vector3D nose = w.W.Down;                       // the front of the cockpit is Down of the grid
        Action front = () => { d.Prog.TestMeasure(); Assert.Equal(1, Vector3D.Dot(d.F<Vector3D[]>("_dir")[5], nose), 6); };
        front();
        w.Destroy(d.Rc);
        front();
        Assert.Same(d.Pit.O, d.F<object>("_pit"));
        d.Run(2);
        // It still weighs itself and flies.
        Assert.Equal(272000, d.F<double>("_mass"), 0);
        w.Vel = nose * 20;
        d.Prog.TestEnter("Home");
        d.Run(30);
        Assert.True(w.Vel.Length() < 0.5, "it does not stop: " + w.Vel.Length());
    }

    [Fact]
    public void EveryCellOfTheHullIsLookedAt()
    {
        // 11 x 15 x 9 cells: under the limit, so armour counts too when damage is measured.
        var w = new World(); var d = new Drone(w);
        var g = (IMyCubeGrid)w.Grid.O; var n = g.Max - g.Min + 1;
        Assert.Equal(new Vector3I(11, 15, 9), n);
        // A block without a terminal, as armour is: the script finds it only by its cell.
        var cells = 0;
        d.Boot();
        foreach (var at in d.F<List<Vector3I>>("_cells")) { Assert.True(g.CubeExists(at)); cells++; }
        Assert.Equal(w.Blocks.Count, cells);
        Assert.True(n.X * n.Y * n.Z < Prog.TestCellsMax);
    }
}
