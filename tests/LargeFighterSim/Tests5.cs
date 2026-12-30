using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 5: who is aboard and what the screen says, as plain logic.</summary>
public class Unit5
{
    [Theory(DisplayName = "t5 AwayNow: nieobecnosc z foteli, czujnika i czasu")]
    // was, somebody, eye (a sensor works), flying, s alone -> away
    [InlineData(false, false, true, false, 9.9, false)]
    [InlineData(false, false, true, false, 10, true)]
    [InlineData(false, true, true, false, 99, false)]
    [InlineData(true, true, true, true, 99, false)]            // somebody is back, also during the flight
    [InlineData(true, false, true, false, 0, true)]            // away stays away, no delay again
    [InlineData(false, false, false, false, 99, false)]        // no sensor: nobody knows
    [InlineData(false, false, false, true, 99, false)]
    [InlineData(true, false, false, false, 99, false)]         // the sensor is gone or dark and the ship does not flee
    [InlineData(true, false, false, true, 0, true)]            // shot off or dark during the flight
    [InlineData(true, true, false, true, 0, false)]
    public void AwayNow(bool was, bool somebody, bool eye, bool flying, double alone, bool away)
    {
        Assert.Equal(away, Program.TestAwayNow(was, somebody, eye, flying, alone));
    }

    [Theory(DisplayName = "t5 FleeName: stan ucieczki na ekran")]
    // flying, on, away, eye, held, def, never, move
    [InlineData(true, true, true, true, "", true, false, true, "LECI")]
    [InlineData(false, false, true, true, "", true, false, true, "nie, wylaczona komenda")]
    [InlineData(false, true, false, false, "", true, false, true, "nie, brak dzialajacego sensora")]
    [InlineData(false, true, true, true, "konektor polaczony", true, false, true, "nie, konektor polaczony")]
    [InlineData(false, true, true, true, "", false, false, true, "nie, blok Defensive nie dziala")]
    [InlineData(false, true, true, true, "", true, true, true, "nie, Flee trigger = Never")]
    [InlineData(false, true, true, true, "", true, false, false, "nie, blok Move nie dziala")]
    [InlineData(false, true, true, true, "", true, false, true, "gotowa")]
    [InlineData(false, true, true, false, "", true, false, true, "nie, brak dzialajacego sensora")]
    [InlineData(true, true, true, false, "", true, false, true, "LECI")]
    [InlineData(false, true, false, true, "", true, false, true, "czeka, az nikogo nie bedzie")]
    public void FleeName(bool flying, bool on, bool away, bool eye, string held, bool def, bool never, bool move, string text)
    {
        Assert.Equal(text, Program.TestFleeName(flying, on, away, eye, held, def, never, move));
    }
}

/// <summary>Task 5: presence and the flee on the mock ship. The AI blocks of the simulator do nothing by themselves: Fly() sets what they would show.</summary>
public partial class Flee5
{
    readonly World w = new World();
    readonly Ship ship;
    readonly List<MyDetectedEntityInfo> seen = new List<MyDetectedEntityInfo>();      // what the sensor detects
    Program p;

    public Flee5()
    {
        ship = new Ship(w);
        w.Hover = true;
        ship.Def.V["FleeTrigger"] = FleeTrigger.Always;
        ship.Sensor.F["DetectedEntities"] = a => { ((List<MyDetectedEntityInfo>)a[0]).AddRange(seen); return null; };
    }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    void Leave() { ship.Pit.V["IsUnderControl"] = false; }
    void Sit(P seat = null) { (seat ?? ship.Pit).V["IsUnderControl"] = true; }

    // Nobody aboard for so long that Move is on.
    void Gone() { Start(); Leave(); w.Sec(12); Assert.True(On); }

    // The Defensive block has sent the Move block away, or has stopped.
    void Fly(bool on)
    {
        ship.Move.V["IsAutoPilotEnabled"] = on;
        ship.Move.V["CurrentWaypoint"] = on ? new P(typeof(IMyAutopilotWaypoint)).O : null;
        ship.Def.V["IsFleeing"] = on;
    }

    // The Move block flies a route set by hand, not a flee.
    void Route()
    {
        ship.Move.V["Enabled"] = true;
        Fly(true);
        ship.Def.V["IsFleeing"] = false;
    }

    void See(MyRelationsBetweenPlayerAndBlock who, Vector3D place)
    {
        seen.Clear();
        seen.Add(new MyDetectedEntityInfo(77, "x", MyDetectedEntityType.CharacterHuman, null, MatrixD.Identity, Vector3.Zero, who,
            new BoundingBoxD(place - 0.5, place + 0.5), 1));
    }

    bool On { get { return ship.Move.Get<bool>("Enabled"); } }
    int Switched { get { return ship.Move.Log.Count(x => x == "Enabled"); } }
    static Vector3D At(P b) { return World.Matrix(b).Translation; }
    string Screen { get { return w.Screen(ship.Pb).Get<string>("Text"); } }

    // s until Move is on (or off), looked at after every run.
    double Until(bool on, double max)
    {
        double t = w.Time;
        while (On != on && w.Time - t < max) w.Tick();
        return w.Time - t;
    }

    [Fact(DisplayName = "t5 pilot w kokpicie: Move wylaczony po 60 s")]
    public void PilotAboard()
    {
        Start();
        w.Sec(60);
        Assert.False(On);
        Assert.False(World.Fld<bool>(p, "_away"));
        Assert.Contains("Ucieczka: czeka, az nikogo nie bedzie", Screen);
    }

    [Fact(DisplayName = "t5 nikt: Move wlaczony miedzy 10 a 12 s")]
    public void Nobody()
    {
        Start();
        Leave();
        Assert.InRange(Until(true, 30), 9.9, 12);
        Assert.True(World.Fld<bool>(p, "_away"));
        w.Sec(1.2);
        Assert.Contains("Ucieczka: gotowa", Screen);
        Fly(true);
        w.Sec(1.2);
        Assert.True(p.TestFleeing());
        Assert.Contains("Ucieczka: LECI", Screen);
    }

    [Fact(DisplayName = "t5 start bez nikogo: tez dopiero po 10 s")]
    public void NobodyAtTheStart()
    {
        Leave();
        ship.Move.V["Enabled"] = true;                               // left on in the blueprint
        p = w.Boot(ship.Pb);
        w.Sec(5);
        Assert.False(On);
        Assert.InRange(5 + Until(true, 30), 9.9, 13);
    }

    [Fact(DisplayName = "t5 gracz tylko w kriokomorze: jak nikt")]
    public void Cryo()
    {
        Start();
        Leave();
        Sit(ship.Cryo);
        Assert.InRange(Until(true, 30), 9.9, 12);
    }

    [Fact(DisplayName = "t5 czujnik widzi postac w obrebie kriokomory: jak nikt")]
    public void CryoSeen()
    {
        w.Pos = new Vector3D(5000, -300, 70);                        // the box is in the axes of the world
        Start();
        Leave();
        See(MyRelationsBetweenPlayerAndBlock.Owner, At(ship.Cryo));
        Assert.InRange(Until(true, 30), 9.9, 12);
    }

    [Theory(DisplayName = "t5 czujnik widzi postac na pokladzie: obecny, Move wylaczony")]
    [InlineData(MyRelationsBetweenPlayerAndBlock.Owner)]
    [InlineData(MyRelationsBetweenPlayerAndBlock.FactionShare)]
    public void Seen(MyRelationsBetweenPlayerAndBlock who)
    {
        Start();
        See(who, At(ship.Doors[0]));
        Leave();
        w.Sec(30);
        Assert.False(On);

        seen.Clear();                                                // off board, and back during the flight
        Assert.InRange(Until(true, 30), 9.9, 12);
        Fly(true);
        See(who, At(ship.Doors[0]));
        Assert.InRange(Until(false, 30), 0, 2);
    }

    [Fact(DisplayName = "t5 czujnik widzi wroga-postac: nie liczy sie jako obecny")]
    public void EnemySeen()
    {
        Start();
        See(MyRelationsBetweenPlayerAndBlock.Enemies, At(ship.Doors[0]));
        Leave();
        Assert.InRange(Until(true, 30), 9.9, 12);
    }

    [Theory(DisplayName = "t5 zadokowany albo podwozie: Move wylaczony, FleeState zaczyna sie od \"nie\"")]
    [InlineData(true)]
    [InlineData(false)]
    public void HeldShip(bool port)
    {
        if (port) ship.Connector.V["Status"] = MyShipConnectorStatus.Connected; else ship.Gears[0].V["IsLocked"] = true;
        Start();
        Leave();
        w.Sec(30);
        Assert.False(On);
        Assert.StartsWith("nie, ", p.TestFleeState());

        ship.Connector.V["Status"] = MyShipConnectorStatus.Unconnected; ship.Gears[0].V["IsLocked"] = false;
        Assert.InRange(Until(true, 30), 0, 2);                       // nobody aboard for long already
        if (port) ship.Connector.V["Status"] = MyShipConnectorStatus.Connected; else ship.Gears[0].V["IsLocked"] = true;
        Assert.InRange(Until(false, 30), 0, 2);
    }

    [Fact(DisplayName = "t5 brak dzialajacego czujnika: Move wylaczony, FleeState \"nie, brak dzialajacego sensora\"")]
    public void NoSensor()
    {
        Start();
        ship.Sensor.V["IsFunctional"] = false;
        Leave();
        w.Sec(30);
        Assert.False(On);
        Assert.Equal("nie, brak dzialajacego sensora", p.TestFleeState());
        ship.Sensor.V["IsFunctional"] = true;                        // repaired: the 10 s start now
        Assert.InRange(Until(true, 30), 9, 12);
    }

    [Theory(DisplayName = "t5 pilot siada w trakcie: Move wylaczony w 2 s")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void PilotBack(int seat)
    {
        Gone();
        Fly(true);
        w.Sec(5);
        Sit(seat == 0 ? ship.Pit : seat == 1 ? ship.RearPit : ship.Remote);
        w.Tick();
        Assert.False(On);                                            // at once, not only once a second
        Assert.False(World.Fld<bool>(p, "_away"));
        Assert.All(ship.Gyros, g => Assert.False(g.Get<bool>("GyroOverride")));
        Assert.All(ship.Thrusters, t => Assert.Equal(0f, t.Get<float>("ThrustOverridePercentage")));
        int n = Switched;
        w.Sec(30);
        Assert.False(On);
        Assert.Equal(n, Switched);
    }

    [Fact(DisplayName = "t5 pilot w uszkodzonym albo nazwanym Ignore kokpicie tez jest obecny")]
    public void PilotInADamagedSeat()
    {
        Start();
        ship.Pit.V["IsFunctional"] = false;
        w.Sec(20);
        Assert.False(On);
        ship.Pit.V["IsFunctional"] = true;
        ship.Pit.V["CustomName"] = "Seat Ignore";
        w.Sec(20);
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 czujnik zniszczony, gdy IsFleeing: Move zostaje")]
    public void SensorLost()
    {
        Gone();
        Fly(true);
        w.Sec(2);
        w.Destroy(ship.Sensor);
        w.Sec(30);
        Assert.True(On);
        Fly(false);                                                  // arrived: nobody knows who is aboard any more
        Assert.InRange(Until(false, 30), 0, 2);
    }

    [Fact(DisplayName = "t5 czujnik bez pradu, statek nie ucieka: Move wylaczony, ekran podaje powod")]
    public void SensorDark()
    {
        Gone();
        ship.Sensor.V["IsWorking"] = false;
        w.Sec(3);
        Assert.False(On);
        Assert.Contains("Ucieczka: nie, brak dzialajacego sensora", Screen);
        ship.Sensor.V["IsWorking"] = true;                           // power again: the 10 s start now
        Assert.InRange(Until(true, 30), 9, 12);
    }

    [Theory(DisplayName = "t5 grawitacja 1 g: AlignToPGravity == true przed wlaczeniem")]
    [InlineData(9.81, true)]
    [InlineData(0, false)]
    public void Align(double g, bool align)
    {
        w.Grav = new Vector3D(0, -g, 0);
        Start();
        ship.Move.V["AlignToPGravity"] = !align;
        ship.Move.Log.Clear();
        Leave();
        w.Sec(12);
        Assert.True(On);
        Assert.Equal(align, ship.Move.Get<bool>("AlignToPGravity"));
        Assert.Equal(new[] { "AlignToPGravity", "Enabled" }, ship.Move.Log);

        w.Tick("odswiez");                                           // Setup writes its own value: it is put right again
        w.Sec(6);
        Assert.Equal(align, ship.Move.Get<bool>("AlignToPGravity"));
        Assert.True(On);
    }

    [Fact(DisplayName = "t5 Move z Ignore: nietkniety")]
    public void MoveIgnored()
    {
        ship.Move.V["CustomName"] = "Move Ignore";
        ship.Move.V["Enabled"] = false;
        Start();
        Leave();
        w.Sec(30);
        Assert.Equal(0, ship.Move.Writes);
        Assert.Equal("nie, blok Move nie dziala", p.TestFleeState());
    }

    [Fact(DisplayName = "t5 Move nazwany Ignore w trakcie: zostaje, jak jest")]
    public void MoveIgnoredLater()
    {
        Gone();
        ship.Move.V["CustomName"] = "Move Ignore";
        w.Sec(3);
        int n = ship.Move.Writes;
        Sit();
        w.Sec(5);
        Assert.True(On);
        Assert.Equal(n, ship.Move.Writes);
    }

    [Fact(DisplayName = "t5 Move wlaczony recznie przez pilota: zostaje")]
    public void MoveByHand()
    {
        Start();
        Route();
        int n = ship.Move.Writes;
        w.Sec(20);
        Assert.True(On);
        Assert.Equal(n, ship.Move.Writes);
    }

    [Fact(DisplayName = "t5 Move wlaczony recznie, pilot siedzi, Defensive ucieka: Move wylaczony w 2 przebiegach")]
    public void MoveByHandAndAFlee()
    {
        Start();
        for (int phase = 0; phase < 6; phase++)                      // whenever in the second it starts
        {
            Route();
            w.Sec(2);
            for (int i = 0; i < phase; i++) w.Tick();
            Assert.True(On);
            Fly(true);
            w.Tick(); w.Tick();
            Assert.False(On);
        }
    }

    [Fact(DisplayName = "t5 Move zostawiony wlaczony recznie, ucieczka, pilot wraca: Move wylaczony w 2 przebiegach")]
    public void MoveLeftOnByHand()
    {
        Start();
        Route();
        Leave();
        w.Sec(15);
        Fly(true);
        w.Sec(3);
        Assert.True(On);
        Sit();
        w.Tick(); w.Tick();
        Assert.False(On);
    }

    [Theory(DisplayName = "t5 Move zostawiony wlaczony recznie, uzyty do ucieczki, Defensive juz nie ucieka: pilot siada albo ucieczka wylaczona, Move wylaczony")]
    [InlineData(true)]
    [InlineData(false)]
    public void MoveLeftOnFliesOnAfterTheFlee(bool sits)
    {
        Start();
        Route();
        Leave();
        w.Sec(15);
        Fly(true);
        w.Sec(3);
        ship.Def.V["IsFleeing"] = false;                             // shot off or done; Move still flies to its point
        w.Sec(2);
        Assert.True(On);
        if (sits) Sit(); else w.Tick("ucieczka");
        w.Tick(); w.Tick();
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 Move zostawiony wlaczony recznie, bez ucieczki: pilot wraca, trasa trwa")]
    public void RouteSurvivesAnAbsence()
    {
        Start();
        Route();
        Leave();
        w.Sec(15);
        Sit();
        w.Sec(5);
        Assert.True(On);
    }

    [Fact(DisplayName = "t5 Move wlaczony recznie, ktos stoi na pokladzie, Defensive ucieka: Move wylaczony")]
    public void MoveByHandSomebodyStanding()
    {
        Start();
        Route();
        See(MyRelationsBetweenPlayerAndBlock.Owner, At(ship.Doors[0]));
        Leave();
        w.Sec(15);
        Assert.True(On);
        Fly(true);
        Assert.InRange(Until(false, 30), 0, 2);
    }

    [Theory(DisplayName = "t5 uszkodzony albo nazwany Ignore konektor lub podwozie trzyma statek: Move wylaczony, takze wlaczony recznie")]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void HeldByABadBlock(bool port, bool damaged)
    {
        P b = port ? ship.Connector : ship.Gears[0];
        if (port) b.V["Status"] = MyShipConnectorStatus.Connected; else b.V["IsLocked"] = true;
        if (damaged) b.V["IsFunctional"] = false; else b.V["CustomName"] = "Port Ignore";
        Start();
        Leave();
        for (int i = 0; i < 30 * 6; i++) { w.Tick(); Assert.False(On); }
        Assert.StartsWith("nie, " + (port ? "konektor" : "podwozie"), p.TestFleeState());
        ship.Move.V["Enabled"] = true;
        Fly(true);
        w.Tick(); w.Tick();
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 statek zaczepiony w trakcie nieobecnosci: Move wylaczony od razu")]
    public void LockedOnTheWay()
    {
        Gone();
        Fly(true);
        for (int phase = 0; phase < 6; phase++)
        {
            w.Sec(2);
            for (int i = 0; i < phase; i++) w.Tick();
            Assert.True(On);
            ship.Gears[1].V["IsLocked"] = true;
            w.Tick(); w.Tick();
            Assert.False(On);
            ship.Gears[1].V["IsLocked"] = false;
        }
    }

    [Fact(DisplayName = "t5 obrocony statek: kto stoi obok kriokomory, jest na pokladzie; kto w niej lezy, nie")]
    public void BesideTheCryo()
    {
        ship.Face(Vector3D.Normalize(new Vector3D(1, 0, 1)), Vector3D.Up);
        w.Pos = new Vector3D(5000, -300, 70);
        Start();
        Leave();
        See(MyRelationsBetweenPlayerAndBlock.Owner, At(ship.Cryo) + World.Matrix(ship.Cryo).Right * 1.7);
        w.Sec(20);
        Assert.False(On);
        See(MyRelationsBetweenPlayerAndBlock.Owner, At(ship.Cryo) + World.Matrix(ship.Cryo).Right * 1.2);
        Assert.InRange(Until(true, 30), 9, 12);
    }

    [Fact(DisplayName = "t5 Move uszkodzony, gdy pilot wraca: po naprawie jest wylaczony")]
    public void MoveDamaged()
    {
        Gone();
        ship.Move.V["IsFunctional"] = false;
        w.Sec(3);
        Assert.Equal("nie, blok Move nie dziala", p.TestFleeState());
        Sit();
        w.Sec(3);
        ship.Move.V["IsFunctional"] = true;
        w.Sec(3);
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 Move wylaczony w trakcie nieobecnosci: wlaczony znowu")]
    public void SwitchedOffOnTheWay()
    {
        Gone();
        ship.Move.V["Enabled"] = false;
        Assert.InRange(Until(true, 30), 0, 2);
    }

    [Fact(DisplayName = "t5 komenda ucieczka wylacza i wlacza")]
    public void Switch()
    {
        Gone();
        w.Tick("Ucieczka");
        w.Sec(1.2);
        Assert.False(On);
        Assert.False(World.Fld<bool>(p, "_fleeOn"));
        Assert.StartsWith("nie", p.TestFleeState());
        w.Sec(20);
        Assert.False(On);
        w.Tick("ucieczka");
        w.Sec(1.2);
        Assert.True(On);
        Assert.True(World.Fld<bool>(p, "_fleeOn"));
    }

    // ---- the second programmable block

    Program Second() { var s = w.Boot(ship.Pb2); w.Sec(2); Assert.False(World.Fld<bool>(s, "_main")); return s; }

    // The other block works the ship and has made up its mind.
    void Taken(Program s)
    {
        w.Sec(5);
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.True(World.Fld<bool>(s, "_setupDone"));
    }

    [Theory(DisplayName = "t5 drugi blok przejmuje w trakcie nieobecnosci: Move zostaje wlaczony; z pilotem: wylaczony")]
    [InlineData(true, false)]
    [InlineData(false, false)]        // on, but no enemy yet
    [InlineData(true, true)]          // the sensor is gone as well
    public void Takeover(bool flying, bool blind)
    {
        Gone();
        var s = Second();
        Fly(flying);
        w.Sec(2);
        if (blind) w.Destroy(ship.Sensor);
        w.Sec(2);
        int n = Switched;
        w.Destroy(ship.Pb);
        for (int i = 0; i < 20 * 6; i++) { w.Tick(); Assert.True(On); }
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.True(World.Fld<bool>(s, "_away"));
        Assert.Equal(n, Switched);                                   // not even off and on in one run
        Assert.Equal(flying ? "LECI" : "gotowa", s.TestFleeState());
        Sit();
        w.Sec(1);
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 pilot siada, zanim drugi blok przejmie ucieczke: Move wylaczony")]
    public void PilotBackInTheGap()
    {
        Gone();
        var s = Second();
        Fly(true);
        w.Destroy(ship.Pb);
        Sit();
        Taken(s);
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 pilot siada, zanim drugi blok przejmie; wrog pojawia sie pozniej: Move wylaczony, gdy tylko ucieczka rusza")]
    public void PilotBackInTheGapNoEnemyYet()
    {
        Gone();
        var s = Second();
        w.Destroy(ship.Pb);
        Sit();
        Taken(s);
        Fly(true);
        Assert.InRange(Until(false, 30), 0, 2);
    }

    [Fact(DisplayName = "t5 drugi blok przejmuje, gdy pilot jest: Move zostaje wylaczony")]
    public void TakeoverWithPilot()
    {
        Start();
        var s = Second();
        w.Destroy(ship.Pb);
        ship.Move.V["Enabled"] = true;                               // the pilot is in the seat all the time
        Fly(true);
        Assert.InRange(Until(false, 30), 0, 2);
        int n = Switched;
        w.Sec(20);
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.False(On);
        Assert.Equal(n, Switched);
    }

    // Runs until the other block works the ship; it has not been through the blocks yet.
    void Takes(Program s)
    {
        for (int i = 0; i < 60 && !World.Fld<bool>(s, "_main"); i++) w.Tick();
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.False(World.Fld<bool>(s, "_setupDone"));
    }

    [Fact(DisplayName = "t5 pilot siedzi, gdy drugi blok przejmuje ucieczke: Move wylaczony, zanim bloki sa ustawione")]
    public void NoWaitForTheSetup()
    {
        Gone();
        var s = Second();
        Fly(true);
        w.Destroy(ship.Pb);
        Sit();
        Takes(s);
        w.Tick();
        Assert.False(On);
        Assert.False(World.Fld<bool>(s, "_setupDone"));
    }

    [Fact(DisplayName = "t5 Move uszkodzony w chwili przejecia, naprawiony, pilot siada: Move wylaczony")]
    public void MoveDamagedAtTheTakeover()
    {
        Gone();
        var s = Second();
        ship.Move.V["IsFunctional"] = false;
        w.Sec(1);
        w.Destroy(ship.Pb);
        Taken(s);
        ship.Move.V["IsFunctional"] = true;
        w.Sec(2);
        Assert.True(On);
        Sit();
        w.Tick(); w.Tick();
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 pilot siada, zanim drugi blok przejmie, i wylacza ucieczke komenda; potem wrog: Move wylaczony")]
    public void GapThenSwitchedOff()
    {
        Gone();
        var s = Second();
        w.Destroy(ship.Pb);
        Sit();
        Taken(s);
        w.Tick("ucieczka", ship.Pb2);
        w.Sec(2);
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
        ship.Move.V["Enabled"] = true;
        Fly(true);
        w.Tick(); w.Tick();
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 komenda ucieczka zaraz po przejeciu, nikogo na pokladzie: Move wylaczony")]
    public void SwitchedOffRightAfterTheTakeover()
    {
        Gone();
        var s = Second();
        w.Destroy(ship.Pb);
        Takes(s);
        w.Tick("ucieczka", ship.Pb2);
        w.Sec(5);
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 glowny milknie (blad skryptu) w trakcie ucieczki: drugi przejmuje po 5 s, Move caly czas wlaczony")]
    public void MainSilent()
    {
        Gone();
        var s = Second();
        Fly(true);
        int n = Switched;
        w.Halt(ship.Pb);
        for (int i = 0; i < 4 * 6; i++) w.Tick();
        Assert.False(World.Fld<bool>(s, "_main"));
        for (int i = 0; i < 20 * 6; i++) { w.Tick(); Assert.True(On); }
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.True(World.Fld<bool>(s, "_away"));
        Assert.Equal(n, Switched);
        Sit();
        w.Tick(); w.Tick();
        Assert.False(On);
    }

    [Theory(DisplayName = "t5 komenda ucieczka obowiazuje tez po przejeciu przez drugi blok")]
    [InlineData(true)]
    [InlineData(false)]                // given to the one that stands by
    public void SwitchKnownToTheSecond(bool toMain)
    {
        Start();
        var s = Second();
        w.Tick("ucieczka", toMain ? ship.Pb : ship.Pb2);
        w.Sec(2);
        Assert.False(World.Fld<bool>(p, "_fleeOn"));
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
        s = Second();                                                // recompiled: it learns it again
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
        w.Destroy(ship.Pb);
        Leave();
        w.Sec(30);
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.False(On);
        w.Tick("ucieczka", ship.Pb2);
        w.Sec(2);
        Assert.True(On);
    }

    [Theory(DisplayName = "t5 komenda ucieczka, glowny zniszczony w tej samej sekundzie: przejmujacy zna nowy stan")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void SwitchThenLost(int phase)
    {
        Start();
        var s = Second();
        for (int i = 0; i < phase; i++) w.Tick();
        w.Tick("ucieczka", ship.Pb);
        w.Destroy(ship.Pb);
        w.Sec(3);
        Assert.True(World.Fld<bool>(s, "_main"));
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
    }

    [Fact(DisplayName = "t5 komenda ucieczka podana pod nieobecnosc glownego: glowny po powrocie ja zna")]
    public void SwitchKnownToTheReturningMain()
    {
        Start();
        var s = Second();
        ship.Pb.V["Enabled"] = false;
        w.Sec(5);
        w.Tick("ucieczka", ship.Pb2);
        w.Sec(2);
        ship.Pb.V["Enabled"] = true;
        w.Sec(3);
        Assert.False(World.Fld<bool>(s, "_main"));
        Assert.False(World.Fld<bool>(p, "_fleeOn"));
        Assert.False(World.Fld<bool>(s, "_fleeOn"));
    }

    [Fact(DisplayName = "t5 glowny wraca po utracie pradu w trakcie ucieczki: Move caly czas wlaczony")]
    public void MainReturns()
    {
        Gone();
        var s = Second();
        Fly(true);
        int n = Switched;
        ship.Pb.V["Enabled"] = false;
        for (int i = 0; i < 20 * 6; i++) { w.Tick(); Assert.True(On); }
        Assert.True(World.Fld<bool>(s, "_main"));
        ship.Pb.V["Enabled"] = true;
        for (int i = 0; i < 20 * 6; i++) { w.Tick(); Assert.True(On); }
        Assert.False(World.Fld<bool>(s, "_main"));
        Assert.Equal(n, Switched);
        Sit();
        w.Sec(1);
        Assert.False(On);
    }

    [Fact(DisplayName = "t5 ucieczka nie szuka blokow po siatce")]
    public void NoSearch()
    {
        Start();
        int n = w.Searches();
        Leave();
        w.Sec(12);
        Fly(true);
        w.Sec(5);
        Sit();
        w.Sec(3);
        Assert.Equal(n, w.Searches());
    }
}
