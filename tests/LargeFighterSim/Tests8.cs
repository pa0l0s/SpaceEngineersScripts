using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 8: the tilt limit and the control law as plain functions. Axes of the cockpit: x right, y up, z back.</summary>
public class Unit8
{
    const double Deg = Math.PI / 180;

    [Theory(DisplayName = "t8 _tiltMax == acos(masa*g/ciag)*0.8")]
    // kg, m/s2, N -> degrees
    [InlineData(1480e3, 9.81, 16.2e6, 21.05)]
    [InlineData(1480e3, 9.81, 29.04e6, 48.0)]
    [InlineData(1000e3, 9.81, 9.9e6, 0)]            // less than 2% to spare
    [InlineData(1000e3, 9.81, 9.81e6, 0)]
    [InlineData(1480e3, 9.81, 7.2e6, 0)]            // a group of thrusters is gone: too weak
    [InlineData(1480e3, 9.81, 0, 0)]
    [InlineData(1480e3, 9.81, -1, 0)]
    [InlineData(1480e3, 0, 16.2e6, 72)]             // no gravity: nothing to hold
    [InlineData(1480e3, 0, 0, 0)]
    [InlineData(0, 9.81, 16.2e6, 72)]
    [InlineData(double.NaN, 9.81, 16.2e6, 0)]
    public void TiltMax(double mass, double g, double push, double degrees)
    {
        Assert.InRange(Program.TestTiltMax(mass, g, push) / Deg, degrees - 0.5, degrees + 0.5);
    }

    [Theory(DisplayName = "t8 prawo sterowania: znak na kazdej osi, nic wokol gory kokpitu")]
    // where the sky is in the axes of the cockpit -> sign of the turn around x and z
    [InlineData(0, 1, 0.2, 1, 0)]                   // the nose hangs: up with it, a positive turn around the right side
    [InlineData(0, 1, -0.2, -1, 0)]
    [InlineData(0.2, 1, 0, 0, -1)]                  // leans to the left: over to the right
    [InlineData(-0.2, 1, 0, 0, 1)]
    [InlineData(0, 1, 0, 0, 0)]
    [InlineData(0, -1, 0, 1, 0)]                    // upside down: any axis, but not none
    public void Signs(double x, double y, double z, int turnX, int turnZ)
    {
        var r = Program.TestRighting(Vector3D.Normalize(new Vector3D(x, y, z)), 0, 0.2);
        Assert.Equal(turnX, Math.Sign(r.X));
        Assert.Equal(0, r.Y);
        Assert.Equal(turnZ, Math.Sign(r.Z));
    }

    [Fact(DisplayName = "t8 prawo sterowania: obrot naprawde zbliza gore kokpitu do nieba")]
    public void TurnsTheRightWay()
    {
        for (int i = 0; i < 24; i++)
        {
            double a = i * 15 * Deg;
            var sky = new Vector3D(Math.Sin(0.5) * Math.Cos(a), Math.Cos(0.5), Math.Sin(0.5) * Math.Sin(a));
            var r = Program.TestRighting(sky, 0, 0.2);
            var up = Vector3D.TransformNormal(Vector3D.Up, MatrixD.CreateFromAxisAngle(Vector3D.Normalize(r), 0.1));
            Assert.Equal(Math.Cos(0.4), up.Dot(sky), 6);
        }
    }

    [Theory(DisplayName = "t8 predkosc prostowania: rosnie z katem, nasycona, zero ponizej celu")]
    // rad, rad/s2 -> rad/s
    [InlineData(-0.1, 0.2, 0)]
    [InlineData(0, 0.2, 0)]
    [InlineData(0.01, 0.2, 0.02)]                   // LevelGain
    [InlineData(0.5, 0.02, 0.1)]                    // a heavy ship: no faster than it can stop with half of its strength
    [InlineData(3.1, 5, 1)]                         // LevelRate
    public void Speed(double angle, double acc, double speed) { Assert.Equal(speed, Program.TestLevelSpeed(angle, acc), 6); }

    [Fact(DisplayName = "t8 nauka przyspieszenia obrotu: slaba probka przyjeta, gdy powtarza sie, krok w dol jak zwykle")]
    public void LearnSure() { Assert.Equal(0.17 * 0.85, Program.TestLearn(0.17, 0.001, true), 6); }

    [Theory(DisplayName = "t8 nauka przyspieszenia obrotu: dazy do widzianego, w granicach")]
    [InlineData(0.1, 0.1, 0.1, 0.1)]
    [InlineData(0.1, 0.3, 0.1001, 0.2999)]
    [InlineData(0.3, 0.1, 0.1001, 0.2999)]
    [InlineData(0.17, -5, 0.17, 0.17)]              // a hit against the turn: not from the gyroscopes
    [InlineData(0.17, 0, 0.17, 0.17)]               // no power
    [InlineData(0.17, 0.02, 0.17, 0.17)]            // many times off
    [InlineData(0.17, 0.05, 0.14, 0.16)]            // a much heavier ship: down, step by step
    [InlineData(0.17, 500, 0.18, 0.23)]             // a hit along the turn: one step up at most
    [InlineData(0.0101, 0.004, 0.01, 0.0101)]
    [InlineData(1.9, 500, 1.9, 2)]
    public void Learn(double acc, double seen, double from, double to) { Assert.InRange(Program.TestLearn(acc, seen), from - 1e-9, to + 1e-9); }
}

/// <summary>Task 8: the levelling assist on the rigid body of the simulator, 1 g, near the ground: the limit is about 24 degrees.</summary>
public class Level8
{
    const double Deg = Math.PI / 180;
    readonly World w = new World();
    readonly Ship ship;
    Program p;

    public Level8()
    {
        ship = new Ship(w);
        w.Hover = true;
        w.IonEff = 0.2;
        w.Altitude = 1000;
        w.Grav = new Vector3D(0, -9.81, 0);
        ship.Face(Vector3D.Forward, Vector3D.Up);
        ship.Def.V["FleeTrigger"] = FleeTrigger.Always;
        ship.Sensor.F["DetectedEntities"] = a => null;
        var box = w.CargoOf(ship.Containers[0]);
        foreach (string kind in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm", "AntiPersonnelTurret_Mag" }) box.Add("AmmoMagazine", kind, 100);
    }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    MatrixD Pit { get { return World.Matrix(ship.Pit); } }
    double Tilt { get { return Math.Acos(MathHelper.Clamp(Pit.Up.Dot(Vector3D.Up), -1, 1)) / Deg; } }
    double Limit { get { return World.Fld<double>(p, "_tiltMax") / Deg; } }
    string Text { get { return w.Screen(ship.Pb).Get<string>("Text"); } }
    bool Any { get { return ship.Gyros.Any(g => g.Get<bool>("GyroOverride")); } }
    void Free() { Assert.All(ship.Gyros, g => Assert.False(g.Get<bool>("GyroOverride"))); }
    void Held() { Assert.All(ship.Gyros, g => Assert.True(g.Get<bool>("GyroOverride"))); }
    void Mouse(float x, float y, float roll = 0) { ship.Pit.V["RotationIndicator"] = new Vector2(x, y); ship.Pit.V["RollIndicator"] = roll; }
    void Leave() { ship.Pit.V["IsUnderControl"] = false; }

    // Leans the level ship by degrees around an axis of the world: Right = the nose up, Forward = to the right.
    void Lean(Vector3D axis, double degrees)
    {
        var m = MatrixD.CreateFromAxisAngle(axis, degrees * Deg);
        ship.Face(Vector3D.TransformNormal(Vector3D.Forward, m), Vector3D.TransformNormal(Vector3D.Up, m));
        w.Omega = Vector3D.Zero;
    }

    void Fly(bool on)
    {
        ship.Move.V["Enabled"] = true;
        ship.Move.V["IsAutoPilotEnabled"] = on;
        ship.Move.V["CurrentWaypoint"] = on ? new P(typeof(IMyAutopilotWaypoint)).O : null;
    }

    void NoNaN()
    {
        foreach (var g in ship.Gyros)
            foreach (string n in new[] { "Pitch", "Yaw", "Roll" }) { float v = g.Get<float>(n); Assert.False(float.IsNaN(v) || float.IsInfinity(v)); }
    }

    [Fact(DisplayName = "t8 proznia: GyroOverride false przez 30 s")]
    public void Vacuum()
    {
        w.Grav = Vector3D.Zero;
        Start();
        Lean(Vector3D.Right, 40);
        for (int i = 0; i < 180; i++) { w.Tick(); Free(); }
        Assert.Contains("Poziom: brak grawitacji", Text);
        w.Grav = new Vector3D(0, -0.4, 0);                            // 0.04 g, below the threshold
        w.Sec(3); Free();
    }

    [Theory(DisplayName = "t8 1 g, przechyl 20 st., mysz puszczona: kat < 2 st. w 30 s i bez obrotu wokol pionu")]
    [MemberData(nameof(Leans))]
    public void Levels(int pitch, int roll, double inertia)
    {
        w.InertiaPerKg *= inertia;                                    // turns twice faster or slower than the estimate
        Start();
        var axis = Vector3D.Normalize(Vector3D.Right * pitch + Vector3D.Forward * roll);
        Lean(axis, 20);
        double turned = 0, over = 0, late = 0;
        for (int i = 0; i < 180; i++)
        {
            w.Tick();
            turned += w.Omega.Dot(Vector3D.Up) * World.Dt / Deg;
            over = Math.Max(over, Pit.Up.Dot(Vector3D.Cross(axis, Vector3D.Up)) * -1 / Deg);      // leaning to the other side
            if (i >= 90) late = Math.Max(late, Tilt);
            Assert.InRange(Tilt, 0, 21);
        }
        Assert.InRange(Tilt, 0, 0.5);
        Assert.InRange(late, 0, 2);                                   // from the 15th second on it stays level
        Assert.InRange(over, -99, 2);
        Assert.InRange(Math.Abs(turned), 0, 1);
        Free();
    }

    public static IEnumerable<object[]> Leans()
    {
        foreach (double inertia in new[] { 1, 0.5, 2 })
            foreach (var d in new[] { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 }, new[] { 1, 1 } })
                yield return new object[] { d[0], d[1], inertia };
    }

    [Fact(DisplayName = "t8 do gory nogami: tez wraca do poziomu")]
    public void UpsideDown()
    {
        Start();
        ship.Face(Vector3D.Forward, Vector3D.Down);
        w.Sec(60);
        Assert.InRange(Tilt, 0, 1);
        NoNaN();
    }

    [Fact(DisplayName = "t8 pilot rusza mysza, kat 10 st. przy limicie 25: Override false")]
    public void PilotInsideTheLimit()
    {
        Start();
        Lean(Vector3D.Right, 10);
        Mouse(0.1f, 0.05f);
        for (int i = 0; i < 6; i++) { w.Tick(); Free(); }
        Mouse(0, 0, 0.1f);
        for (int i = 0; i < 6; i++) { w.Tick(); Free(); }
        Mouse(0, 0);                                                  // let go: 0.5 s later the script takes over
        w.Tick(); Free();
        w.Tick(); Free();
        w.Tick(); Held();
    }

    [Fact(DisplayName = "t8 obrot wokol pionu nalezy do pilota")]
    public void PilotTurns()
    {
        Start();
        Mouse(0, 0.5f);
        for (int i = 0; i < 24; i++) { w.Tick(); Free(); }
        Assert.True(Pit.Forward.X > 0.3);                             // to the right
        Mouse(0, 0);
        w.Sec(10);
        var nose = Pit.Forward;
        w.Sec(10);
        Assert.True(nose.Dot(Pit.Forward) > 0.9999);
        Assert.InRange(Tilt, 0, 1);
    }

    [Theory(DisplayName = "t8 pilot pcha ponad limit: kat nie przekracza limitu o wiecej niz 3 st.")]
    [InlineData(1, 0, 1)]
    [InlineData(-1, 0, 1)]
    [InlineData(0, 1, 1)]
    [InlineData(0, -1, 1)]
    [InlineData(-1, 1, 1)]
    [InlineData(1, 0, 0.5)]
    [InlineData(1, 0, 2)]
    [InlineData(0, 1, 0.5)]
    [InlineData(0, 1, 2)]
    [InlineData(0.2, 0, 1)]
    public void PilotPushes(float pitch, float roll, double inertia)
    {
        w.InertiaPerKg *= inertia;
        Start();
        Assert.InRange(Limit, 22, 26);
        Mouse(pitch, 0, roll);
        double most = 0;
        bool held = false;
        for (int i = 0; i < 40 * 6; i++) { w.Tick(); most = Math.Max(most, Tilt); held |= Any; }
        Assert.True(held);
        Assert.InRange(most, Limit - 5, Limit + 3);                   // he does get close to it
        NoNaN();
        Mouse(0, 0);
        w.Sec(20);
        Assert.InRange(Tilt, 0, 1);
    }

    // Highest tilt in 40 s while the pilot keeps the mouse there; flip: that direction changes its sign in every run.
    double Highest(float x, float y, string flip = "")
    {
        double most = 0;
        bool held = false;
        for (int i = 0; i < 40 * 6; i++)
        {
            int s = i % 2 == 0 ? 1 : -1;
            Mouse(flip.Contains("x") ? x * s : x, flip.Contains("y") ? y * s : y);
            w.Tick();
            most = Math.Max(most, Tilt); held |= Any;
        }
        NoNaN();
        Assert.True(held || flip.Contains("x"));
        return most;
    }

    [Theory(DisplayName = "t8 pilot pcha ponad limit i obraca w bok: hamowanie przechylu ma pierwszenstwo, najwyzej 3 st. ponad limit")]
    [MemberData(nameof(Sideways))]
    public void PushesAndTurns(float x, float y, double inertia, string flip)
    {
        w.InertiaPerKg *= inertia;
        Start();
        Assert.InRange(Highest(x, y, flip), 0, Limit + 3);
    }

    public static IEnumerable<object[]> Sideways()
    {
        foreach (double inertia in new[] { 1.0, 2.0 })
            foreach (var m in new[] { new[] { 10f, 10 }, new[] { 10f, 5 }, new[] { 10f, 20 }, new[] { 1f, 0 }, new[] { 100f, 100 }, new[] { -10f, -10 } })
                yield return new object[] { m[0], m[1], inertia, "" };
        foreach (double inertia in new[] { 1.0, 2.0 })
            foreach (string flip in new[] { "x", "y", "xy" }) yield return new object[] { 10f, 20f, inertia, flip };
    }

    // s to level the ship from 20 degrees.
    double LevelTime()
    {
        Lean(Vector3D.Right, 20);
        double t = w.Time;
        while (Tilt > 1 && w.Time - t < 30) w.Tick();
        t = w.Time - t;
        w.Sec(5);
        return t;
    }

    [Theory(DisplayName = "t8 uderzenie w trakcie prostowania: nastepne prostowanie trwa tyle co zwykle")]
    [InlineData(0.1)]
    [InlineData(-0.1)]
    [InlineData(0.4)]
    public void Knock(double size)
    {
        Start();
        LevelTime(); LevelTime();
        double normal = LevelTime();
        for (int phase = 1; phase < 6; phase++)
        {
            Lean(Vector3D.Right, 20);
            for (int i = 0; i < phase; i++) w.Tick();
            w.Omega += new Vector3D(size, 0, 0);
            w.Sec(15);
            Assert.InRange(LevelTime(), 0, normal * 1.5);
        }
    }

    [Fact(DisplayName = "t8 zyroskopy 3 s bez pradu w trakcie prostowania: nastepne prostowanie trwa tyle co zwykle")]
    public void PowerLoss()
    {
        Start();
        LevelTime(); LevelTime();
        double normal = LevelTime();
        Lean(Vector3D.Right, 20);
        w.Tick(); w.Tick();
        foreach (var g in ship.Gyros) g.V["IsWorking"] = false;
        w.Omega = Vector3D.Zero;
        w.Sec(3);
        foreach (var g in ship.Gyros) g.V["IsWorking"] = true;
        w.Sec(15);
        Assert.InRange(LevelTime(), 0, normal * 1.5);
    }

    [Fact(DisplayName = "t8 nauczona sila z dna zakresu wraca sama")]
    public void LearnsFromTheFloor()
    {
        Start();
        LevelTime(); LevelTime();
        double normal = LevelTime();
        World.Set(p, "_turnAcc", 0.01);
        LevelTime();
        Assert.InRange(LevelTime(), 0, normal * 1.5);
    }

    [Fact(DisplayName = "t8 powolne celowanie, mysz widoczna w co trzecim przebiegu: skrypt nie prostuje")]
    public void SlowAiming()
    {
        Start();
        Lean(Vector3D.Right, 8);
        for (int i = 0; i < 120; i++) { Mouse(0, i % 3 == 0 ? 0.02f : 0); w.Tick(); Free(); }
    }

    [Fact(DisplayName = "t8 statek w poziomie i nieruchomy: Override wylaczony; dopiero wiekszy przechyl go wlacza")]
    public void LevelIsFree()
    {
        Start();
        Free();
        Lean(Vector3D.Right, 0.7);                                    // twice the band before it starts again
        for (int i = 0; i < 12; i++) { w.Tick(); Free(); }
        Lean(Vector3D.Right, 20);
        w.Tick(); Held();
        w.Sec(15); Free();
        Assert.InRange(Tilt, 0, 0.5);
        Assert.Contains("Poziom: 0 / ", Text);
    }

    [Fact(DisplayName = "t8 zwolniony zyroskop ma predkosci 0")]
    public void ReleasedWithoutRates()
    {
        Start();
        Lean(Vector3D.Normalize(new Vector3D(1, 0, 1)), 20);
        w.Sec(0.5); Held();
        Assert.Contains(ship.Gyros, g => Rates(g) > 0.01);
        w.Tick("poziom");
        Free();
        Assert.All(ship.Gyros, g => { Assert.Equal(0, Rates(g)); Assert.Equal("GyroOverride", g.Log.Last()); });   // the rates first: later the game ignores them
    }

    static double Rates(P g) { return new[] { "Pitch", "Yaw", "Roll" }.Sum(n => Math.Abs(g.Get<float>(n))); }

    [Theory(DisplayName = "t8 odlaczenie z portu z wlaczonymi dopiero wtedy silnikami: bez ZA CIEZKI i bez trzymania pilota")]
    [InlineData(true)]
    [InlineData(false)]
    public void Undocks(bool port)
    {
        Action<bool> hold = on => { if (port) ship.Connector.V["Status"] = on ? MyShipConnectorStatus.Connected : MyShipConnectorStatus.Unconnected; else ship.Gears[0].V["IsLocked"] = on; };
        hold(true);
        foreach (var t in ship.Thrusters) t.V["Enabled"] = false;
        Start();
        for (int phase = 0; phase < 6; phase++)
        {
            Lean(Vector3D.Right, 5);
            Mouse(0, 0.1f);
            hold(true);
            foreach (var t in ship.Thrusters) t.V["Enabled"] = false;
            w.Sec(3);
            for (int i = 0; i < phase; i++) w.Tick();
            foreach (var t in ship.Thrusters) t.V["Enabled"] = true;
            hold(false);
            for (int i = 0; i < 18; i++) { w.Tick(); Free(); Assert.DoesNotContain("ZA CIEZKI", Text); Assert.DoesNotContain("ZA CIEZKI", World.Fld<List<string>>(p, "_alarms")); }
        }
        foreach (var t in ship.Thrusters) t.V["Enabled"] = false;     // really too weak: told, once it is measured
        w.Sec(3);
        Assert.Contains("ZA CIEZKI", Text);
    }

    [Fact(DisplayName = "t8 mysz tylko z fotela, ktory steruje statkiem; glowny kokpit pierwszy")]
    public void Passenger()
    {
        ship.RearPit.V["IsUnderControl"] = true;
        ship.RearPit.V["CanControlShip"] = false;
        ship.RearPit.V["RotationIndicator"] = new Vector2(3, 3);
        Start();
        Lean(Vector3D.Right, 20);
        w.Tick(); Held();                                             // a passenger looks around
        ship.RearPit.V["CanControlShip"] = true;
        w.Tick(); Free();                                             // two that can steer: the one who moves the mouse
        ship.Pit.V["IsMainCockpit"] = true;
        w.Sec(1); Held();
        Mouse(0.1f, 0);
        Lean(Vector3D.Right, 5);
        w.Tick(); Free();
    }

    [Theory(DisplayName = "t8 utrata jednego z dwoch zyroskopow w locie poziomym: juz pierwsze pchniecie najwyzej 3 st. ponad limit")]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(1, false)]
    [InlineData(2, false)]             // damaged, and repaired later
    public void GyroLost(double inertia, bool destroyed)
    {
        w.InertiaPerKg *= inertia;
        Start();
        LevelTime(); LevelTime(); LevelTime();
        double before = World.Fld<double>(p, "_turnAcc");
        if (destroyed) w.Destroy(ship.Gyros[0]); else ship.Gyros[0].V["IsFunctional"] = false;
        w.Sec(1);
        Assert.Equal(before / 2, World.Fld<double>(p, "_turnAcc"), 6);
        Assert.InRange(Highest(1, 0), Limit - 5, Limit + 3);
        if (destroyed) return;
        Mouse(0, 0); w.Sec(20);
        double weak = World.Fld<double>(p, "_turnAcc");
        ship.Gyros[0].V["IsFunctional"] = true;
        w.Sec(1);
        Assert.Equal(weak * 2, World.Fld<double>(p, "_turnAcc"), 6);
        Assert.InRange(Highest(1, 0), Limit - 5, Limit + 3);
    }

    [Theory(DisplayName = "t8 trwaly spadek sily zyroskopow: od trzeciego pchniecia najwyzej 3 st. ponad limit, prostowanie bez przelotu za poziom")]
    [InlineData(0.18, 1)]
    [InlineData(0.1, 1)]
    [InlineData(0.18, 2)]
    [InlineData(0.1, 2)]
    public void LastingLoss(double part, double inertia)
    {
        w.InertiaPerKg *= inertia;
        Start();
        LevelTime(); LevelTime(); LevelTime();
        w.GyroTorque *= part;
        for (int push = 1; push <= 5; push++)
        {
            double most = Highest(1, 0);
            Mouse(0, 0);
            double over = 0;
            for (int i = 0; i < 90 * 6; i++) { w.Tick(); over = Math.Max(over, Pit.Forward.Y / Deg); }        // the nose was down
            if (push < 3) continue;
            Assert.InRange(most, 0, Limit + 3);
            Assert.InRange(over, -99, 2);
            Assert.InRange(Tilt, 0, 1);
        }
    }

    [Fact(DisplayName = "t8 za ciezki, trzymany, mysz w jednym polozeniu: przebieg za przebiegiem nic nie zapisuje")]
    public void HeldWithoutWrites()
    {
        w.Mass = 2000e3;
        Start();
        Lean(Vector3D.Right, 3);
        Mouse(0.2f, 5);
        w.Sec(30);
        foreach (var g in ship.Gyros) g.Log.Clear();
        for (int i = 0; i < 60; i++) { w.Tick(); Held(); }
        Assert.All(ship.Gyros, g => Assert.Empty(g.Log));
    }

    [Theory(DisplayName = "t8 trzymany na limicie, pilot pcha z powrotem: dostaje stery i sam wraca")]
    [InlineData(1)]
    [InlineData(2)]
    public void PushesBack(double inertia)
    {
        w.InertiaPerKg *= inertia;
        Start();
        for (int phase = 0; phase < 6; phase++)
        {
            Mouse(0.3f, 0);
            w.Sec(20);
            for (int i = 0; i < phase; i++) w.Tick();
            Mouse(-0.3f, 0);
            for (int i = 0; i < 18 && Tilt > 15; i++) w.Tick();
            for (int i = 0; i < 24 && Tilt > 15; i++) { w.Tick(); Free(); }
            Assert.InRange(Tilt, 0, 15);
            Mouse(0, 0);
            w.Sec(20);
        }
    }

    [Theory(DisplayName = "t8 ponad limitem: skrypt cofa do limitu - 2 st., obrot wokol pionu idzie za mysza")]
    [InlineData(1)]
    [InlineData(-1)]
    public void YawOverTheLimit(int side)
    {
        Start();
        Lean(Vector3D.Right, 60);
        Mouse(0, side);
        w.Tick(); Held();
        double turned = 0;
        // Until it lets go. Later the tilt may change a little: with the mouse in use the simulator does not stop the turn around the other axes.
        for (int i = 0; i < 90 && Any; i++) { w.Tick(); turned -= w.Omega.Dot(Vector3D.Up) * World.Dt / Deg; }
        Free();
        Assert.InRange(Tilt, Limit - 3, Limit);
        Assert.True(turned * side > 0.5);                             // little: the tilt goes first
    }

    [Theory(DisplayName = "t8 za ciezki, pilot trzymany w poziomie: obraca statek wokol pionu za mysza")]
    [InlineData(1, 1)]
    [InlineData(-1, 2)]
    public void TurnsWhileHeld(int side, double inertia)
    {
        w.Mass = 2000e3;
        w.InertiaPerKg *= inertia;
        Start();
        Lean(Vector3D.Right, 3);
        Mouse(0.2f, 5 * side);
        w.Sec(3);
        double turned = 0, most = 0;
        for (int i = 0; i < 90; i++) { w.Tick(); Held(); turned -= w.Omega.Dot(Vector3D.Up) * World.Dt / Deg; most = Math.Max(most, Tilt); }
        Assert.InRange(turned * side, 90, 450);                       // up to 0.5 rad/s
        Assert.InRange(most, 0, 3);
    }

    [Fact(DisplayName = "t8 zniszczone silniki: limit maleje; ciag wedlug tego, co zostalo")]
    public void ThrustersLost()
    {
        Start();
        double before = Limit;
        var up = ship.Thrusters.First(t => World.Matrix(t).Backward.Dot(Pit.Up) > 0.9 && t.Get<float>("MaxThrust") > 1e6);
        w.Destroy(up);
        w.Sec(2);
        double push = ship.Thrusters.Where(t => World.Working(t) && World.Matrix(t).Backward.Dot(Pit.Up) > 0.9).Sum(t => (double)((IMyThrust)t.O).MaxEffectiveThrust);
        Assert.InRange(Limit, 1, before - 1);
        Assert.InRange(Limit, Math.Acos(w.Mass * 9.81 / push) * 0.8 / Deg - 0.5, Math.Acos(w.Mass * 9.81 / push) * 0.8 / Deg + 0.5);
    }

    [Theory(DisplayName = "t8 ciag w gore 0 albo mniejszy od ciezaru: _tiltMax == 0, alarm ZA CIEZKI, zadna predkosc zyroskopu nie jest NaN")]
    [InlineData(true)]
    [InlineData(false)]
    public void TooHeavy(bool none)
    {
        if (none) foreach (var t in ship.Thrusters.Where(t => World.Matrix(t).Backward.Dot(Pit.Up) > 0.9)) w.Destroy(t);
        else w.Mass = 2000e3;
        Start();
        Assert.Equal(0, Limit);
        Assert.Contains("! ZA CIEZKI", Text);
        Assert.Contains("/ 0 st.", Text);
        if (!none) Assert.All(ship.Lights, l => Assert.Equal(new Color(255, 200, 0), l.Get<Color>("Color")));      // destroyed blocks: red
        Lean(Vector3D.Right, 20);
        for (int i = 0; i < 120; i++) { Mouse(i < 30 ? 1 : 0, 0); w.Tick(); NoNaN(); }
        Assert.InRange(Tilt, 0, 2);
        w.Mass = 0;                                                   // nothing measured
        for (int i = 0; i < 12; i++) { w.Tick(); NoNaN(); }
    }

    [Fact(DisplayName = "t8 predkosc 0,2 m/s i wysokosc 10 m: Override false")]
    public void OnTheGround()
    {
        w.Altitude = 10;
        w.Vel = new Vector3D(0.2, 0, 0);
        Lean(Vector3D.Forward, 15);
        Start();
        for (int i = 0; i < 60; i++) { w.Tick(); Free(); }
        Assert.Contains("Poziom: statek stoi na ziemi", Text);
        Assert.InRange(Tilt, 14.9, 15.1);
        w.Vel = new Vector3D(3, 0, 0);                                // low, but in flight
        w.Tick(); w.Tick(); Held();
        w.Vel = Vector3D.Zero;
        w.Tick(); Free();
        w.Altitude = 100;                                             // hangs in the air
        w.Tick(); Held();
    }

    [Theory(DisplayName = "t8 zadokowany, podwozie, Fleeing: Override false")]
    [InlineData("port", "konektor polaczony")]
    [InlineData("gear", "podwozie zaczepione")]
    [InlineData("flee", "leci blok Move")]
    public void HandsOff(string how, string why)
    {
        Start();
        Leave();
        for (int phase = 0; phase < 6; phase++)
        {
            Lean(Vector3D.Right, 20);
            w.Sec(1);
            for (int i = 0; i < phase; i++) w.Tick();
            Held();
            if (how == "port") ship.Connector.V["Status"] = MyShipConnectorStatus.Connected;
            if (how == "gear") ship.Gears[1].V["IsLocked"] = true;
            if (how == "flee") Fly(true);
            for (int i = 0; i < 12; i++) { w.Tick(); Free(); }
            Assert.Contains("Poziom: " + why, Text);
            ship.Connector.V["Status"] = MyShipConnectorStatus.Unconnected; ship.Gears[1].V["IsLocked"] = false; Fly(false);
        }
    }

    [Fact(DisplayName = "t8 komenda poziom wylacza: Override false")]
    public void Switch()
    {
        Start();
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        w.Tick("Poziom");
        Free();
        for (int i = 0; i < 60; i++) { w.Tick(); Free(); }
        Assert.Contains("Poziom: wylaczony komenda", Text);
        Assert.InRange(Tilt, 5, 25);
        w.Tick("poziom");
        w.Sec(20);
        Assert.InRange(Tilt, 0, 1);
    }

    [Theory(DisplayName = "t8 komenda poziom obowiazuje tez po przejeciu przez drugi blok, a ucieczka sie nie zmienia")]
    [InlineData(true)]
    [InlineData(false)]                // given to the one that stands by
    public void SwitchKnownToTheSecond(bool toMain)
    {
        Start();
        var s = w.Boot(ship.Pb2);
        w.Sec(2);
        w.Tick("poziom", toMain ? ship.Pb : ship.Pb2);
        w.Tick(); w.Tick();
        Assert.False(World.Fld<bool>(p, "_levelOn"));
        Assert.False(World.Fld<bool>(s, "_levelOn"));
        Assert.True(World.Fld<bool>(s, "_fleeOn"));
        w.Destroy(ship.Pb);
        Lean(Vector3D.Right, 20);
        for (int i = 0; i < 90; i++) { w.Tick(); Free(); }
        Assert.True(World.Fld<bool>(s, "_main"));
        w.Tick("ucieczka", ship.Pb2);
        Assert.False(World.Fld<bool>(s, "_levelOn"));
        w.Tick("poziom", ship.Pb2);
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
        w.Sec(1); Held();
    }

    [Fact(DisplayName = "t8 nikt w kokpicie, wisi w 1 g: trzyma poziom")]
    public void NobodyAboard()
    {
        Start();
        Leave();
        Lean(Vector3D.Forward, 20);
        w.Sec(20);
        Assert.InRange(Tilt, 0, 1);
        Assert.Contains("Poziom: 0 / ", Text);
        w.Omega = new Vector3D(0.1, 0, 0.1);                          // a push
        w.Sec(20);
        Assert.InRange(Tilt, 0, 1);
    }

    [Fact(DisplayName = "t8 przejscie z dzialania do bezczynnosci zwalnia zyroskop raz")]
    public void ReleasedOnce()
    {
        Start();
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        foreach (var g in ship.Gyros) g.Log.Clear();
        w.Grav = Vector3D.Zero;
        w.Sec(10);
        Assert.All(ship.Gyros, g => { Assert.Single(g.Log, "GyroOverride"); Assert.Equal("GyroOverride", g.Log.Last()); });
        Free();
    }

    [Fact(DisplayName = "t8 w poziomie i bez ruchu nic nie zapisuje; Override przed predkosciami")]
    public void Steady()
    {
        Start();
        Mouse(0.01f, 0); w.Sec(1); Free();
        Mouse(0, 0);
        foreach (var g in ship.Gyros) g.Log.Clear();
        Lean(Vector3D.Right, 20);
        w.Sec(1);
        Assert.All(ship.Gyros, g => Assert.Equal("GyroOverride", g.Log[0]));      // without it the game ignores the rates
        w.Sec(30);
        foreach (var g in ship.Gyros) g.Log.Clear();
        w.Sec(10);
        Assert.All(ship.Gyros, g => Assert.Empty(g.Log));
    }

    [Fact(DisplayName = "t8 zyroskop obrocony inaczej niz kokpit: statek nadal sie prostuje")]
    public void TurnedGyros()
    {
        ship.Gyros[0].V["Orientation"] = new MyBlockOrientation(Base6Directions.Direction.Up, Base6Directions.Direction.Right);
        ship.Gyros[1].V["Orientation"] = new MyBlockOrientation(Base6Directions.Direction.Backward, Base6Directions.Direction.Left);
        Start();
        Lean(Vector3D.Normalize(new Vector3D(1, 0, 0.5)), 20);
        w.Sec(20);
        Assert.InRange(Tilt, 0, 1);
    }

    [Fact(DisplayName = "t8 cos innego zwolnilo albo przestawilo zyroskop: w nastepnym przebiegu znow ustawiony")]
    public void Reasserted()
    {
        Start();
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        foreach (var g in ship.Gyros) g.V["GyroOverride"] = false;    // the other block stepped down
        w.Tick(); Held();
        ship.Gyros[0].V["Pitch"] = 3f; ship.Gyros[0].V["Yaw"] = 3f; ship.Gyros[0].V["Roll"] = 3f;
        w.Tick();
        Assert.InRange(Rates(ship.Gyros[0]), 0, 1);
    }

    [Fact(DisplayName = "t8 zyroskop z Ignore nietkniety, zniszczony i uszkodzony pominiety, reszta prostuje")]
    public void BadGyros()
    {
        var third = w.Add<IMyGyro>("Zyroskop Ignore", "GyroPower", 1f, "BlockDefinition", World.Def("Gyro", "LargeBlockGyro"));
        third.V["GyroPower"] = 0f;                                    // no torque of its own in the simulator
        Start();
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        w.Destroy(ship.Gyros[0]);
        int n = ship.Gyros[0].Writes;
        w.Sec(30);
        Assert.InRange(Tilt, 0, 1);
        Assert.Equal(n, ship.Gyros[0].Writes);
        Assert.Equal(0, third.Writes);
        ship.Gyros[1].V["IsFunctional"] = false;
        n = ship.Gyros[1].Writes;
        Lean(Vector3D.Right, 20);
        w.Sec(3);
        Assert.Equal(n, ship.Gyros[1].Writes);
        ship.Gyros[1].V["IsFunctional"] = true;
        w.Sec(30);
        Assert.InRange(Tilt, 0, 1);
    }

    [Fact(DisplayName = "t8 kokpity i Remote Control stracone w trakcie prostowania: Override false")]
    public void NoSeat()
    {
        Start();
        Leave();
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        foreach (var s in new[] { ship.Pit, ship.RearPit, ship.Remote }) w.Destroy(s);
        for (int i = 0; i < 12; i++) { w.Tick(); Free(); }
        Assert.Contains("Poziom: brak kokpitu", Text);
    }

    [Fact(DisplayName = "t8 odczyt grawitacji zepsuty: Override false")]
    public void BadGravity()
    {
        Start();
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        foreach (var s in new[] { ship.Pit, ship.RearPit, ship.Remote }) s.F["GetNaturalGravity"] = a => new Vector3D(double.NaN);
        for (int i = 0; i < 12; i++) { w.Tick(); Free(); }
        NoNaN();
    }

    // ---- the second programmable block

    [Theory(DisplayName = "t8 glowny zniszczony w trakcie prostowania: drugi przejmuje, statek konczy w poziomie")]
    [InlineData(true)]
    [InlineData(false)]                // it only goes silent
    public void Takeover(bool destroyed)
    {
        Start();
        var s = w.Boot(ship.Pb2);
        w.Sec(2);
        Lean(Vector3D.Right, 20);
        w.Tick(); w.Tick(); w.Tick(); w.Tick(); Held();
        if (destroyed) w.Destroy(ship.Pb); else w.Halt(ship.Pb);
        for (int i = 0; i < 60 && !World.Fld<bool>(s, "_main"); i++) w.Tick();
        Assert.True(World.Fld<bool>(s, "_main"));
        Free();                                                       // let go in its first run
        w.Sec(30);
        Assert.InRange(Tilt, 0, 1);
        Free();
        Assert.All(ship.Gyros, g => Assert.Equal(0, Rates(g)));
    }

    [Fact(DisplayName = "t8 glowny zniszczony, gdy pilot steruje: Override false")]
    public void TakeoverWhilePilotSteers()
    {
        Start();
        var s = w.Boot(ship.Pb2);
        w.Sec(2);
        Lean(Vector3D.Right, 20);
        w.Sec(1); Held();
        w.Destroy(ship.Pb);                                           // the gyroscopes keep what it set
        Lean(Vector3D.Right, 5);
        Mouse(0, 0.2f);
        for (int i = 0; i < 60 && !World.Fld<bool>(s, "_main"); i++) w.Tick();
        for (int i = 0; i < 30; i++) { w.Tick(); Free(); }
        Assert.True(World.Fld<bool>(s, "_setupDone"));
    }

    [Fact(DisplayName = "t8 przed koncem ustawiania blokow: tylko zwalnia, i to gdy pilot steruje")]
    public void BeforeTheSetup()
    {
        p = w.Boot(ship.Pb);
        Lean(Vector3D.Right, 20);
        w.Tick(); Free();
        Mouse(0.1f, 0);
        foreach (var g in ship.Gyros) g.V["GyroOverride"] = true;
        w.Tick();
        Free();
        for (int i = 0; i < 60 && !World.Fld<bool>(p, "_setupDone"); i++)
        {
            Mouse(0, 0);
            w.Tick();
            if (!World.Fld<bool>(p, "_setupDone")) Free();
        }
        w.Sec(1); Held();
    }

    [Fact(DisplayName = "t8 glowny wraca w trakcie prostowania przez drugi: jeden steruje, statek konczy w poziomie")]
    public void MainReturns()
    {
        Start();
        var s = w.Boot(ship.Pb2);
        w.Sec(2);
        ship.Pb.V["Enabled"] = false;
        w.Sec(5);
        Lean(Vector3D.Forward, 20);
        w.Sec(1); Held();
        ship.Pb.V["Enabled"] = true;
        w.Sec(30);
        Assert.True(World.Fld<bool>(p, "_main"));
        Assert.False(World.Fld<bool>(s, "_main"));
        Assert.InRange(Tilt, 0, 1);
        Free();
    }
}
