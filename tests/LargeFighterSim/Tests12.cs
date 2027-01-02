using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 12: the plain logic.</summary>
public class Unit12
{
    [Theory(DisplayName = "t12 ListSample: tyle blokow, ze lista razy bloki miesci sie w jednym przebiegu, co najmniej 5, nie wiecej niz jest")]
    [InlineData(619, 233, 12)]
    [InlineData(100, 233, 80)]
    [InlineData(10, 233, 233)]
    [InlineData(4000, 233, 5)]
    [InlineData(619, 3, 3)]
    public void Sample(int list, int blocks, int n) { Assert.Equal(n, Program.TestListSample(list, blocks)); }

    [Theory(DisplayName = "t12 znacznik anteny liczy sie tylko na poczatku linii")]
    [InlineData("LF zasieg 1000 11", 0)]
    [InlineData("moje\nLF zasieg 1000 11", 5)]
    [InlineData("nie ruszac LF zasieg 1000 11", -1)]
    [InlineData("nie LF zasieg 1\nLF zasieg 2", 16)]
    [InlineData("", -1)]
    public void Mark(string data, int at) { Assert.Equal(at, Program.TestMarkAt(data, "LF zasieg ")); }
}

/// <summary>A welder drone on the common channel, after the rules of src/Modules/NetWork.cs: one job at a time, 60 s of silence end it. Hears only
/// what an antenna of the ship reaches.</summary>
public class FakeDrone
{
    public const long Id = 900;
    public readonly World W;
    public long For;                    // the programmable block it works for, 0: free
    public string Ended = "";           // the reason of the last KONIEC it got or gave itself
    public double Far = 1500;           // m from the ship
    public int Frames;                  // SWFNet.praca got
    double _heard, _said;
    int _read;

    public FakeDrone(World w) { W = w; w.Reachable.Add(Id); _read = w.Sent.Count; }

    public void Say(long to, string kind, string text = "") { W.Send(Id, to, "SWFNet", new MyTuple<long, long, string, string>(Id, to, kind, text)); }

    bool Reached { get { return W.Blocks.Any(b => b.O is IMyRadioAntenna && World.Working(b) && b.Get<bool>("EnableBroadcasting") && b.Get<float>("Radius") >= Far); } }

    public void Tick(string arg = "")
    {
        W.Tick(arg);
        for (; _read < W.Sent.Count; _read++)
        {
            var s = W.Sent[_read];
            if (s.To != 0 && s.To != Id || !Reached) continue;
            if (s.Tag == "SWFNet.praca") { Frames++; continue; }
            if (s.Tag != "SWFNet") continue;
            var m = (MyTuple<long, long, string, string>)s.Data;
            if (m.Item3 == "NAPRAWA") Say(s.From, "MOGE", "daleko=" + Far + ";wlasciciel=1;gotowy=" + (For == 0 ? 1 : 0));
            else if (m.Item3 == "BIERZ")
            {
                if (For != 0 && For != s.From) { Say(s.From, "KONIEC", "powod=zajety"); continue; }
                _heard = W.Time;
                if (For == 0) { For = s.From; Lece(); }
            }
            else if (m.Item3 == "KONIEC" && s.From == For) { For = 0; Ended = m.Item4; }
        }
        if (For == 0) return;
        if (W.Time - _heard > 60) { Ended = "cisza"; For = 0; }
        else if (W.Time - _said >= 5) Lece();
    }

    void Lece() { _said = W.Time; Say(For, "LECE"); }
    public void Sec(double s) { for (int i = 0, n = (int)Math.Round(s / World.Dt); i < n; i++) Tick(); }
}

/// <summary>Task 12: the repair modules in the script, on the mock ship.</summary>
public partial class Repair12
{
    const MyRelationsBetweenPlayerAndBlock Foe = MyRelationsBetweenPlayerAndBlock.Enemies;

    readonly World w = new World();
    readonly Ship ship;
    readonly FakeDrone drone;
    Program p;

    public Repair12() { ship = new Ship(w); ship.Pit.V["IsMainCockpit"] = true; drone = new FakeDrone(w); }

    void Start() { p = w.Boot(ship.Pb); w.Sec(8); }
    long Id(P pb) { return pb.Get<long>("EntityId"); }

    void Hurt(P b, float damage = 500f) { w.Slim(b).V["CurrentDamage"] = damage; }
    void Heal(P b) { w.Slim(b).V["CurrentDamage"] = 0f; }

    void Fight()
    {
        ship.Gatlings[0].V["HasTarget"] = true;
        var at = World.Matrix(ship.Pit).Translation + new Vector3D(0, 0, 900);
        ship.Gatlings[0].F["GetTargetedEntity"] = a => new MyDetectedEntityInfo(7, "x", MyDetectedEntityType.LargeGrid, null, MatrixD.Identity, Vector3.Zero, Foe, new BoundingBoxD(at - 10, at + 10), 1);
    }
    void Lose() { ship.Gatlings[0].V["HasTarget"] = false; }

    List<Sent> Net { get { return w.Sent.Where(s => s.Tag.StartsWith("SWFNet")).ToList(); } }
    static MyTuple<long, long, string, string> Body(Sent s) { return (MyTuple<long, long, string, string>)s.Data; }
    List<Sent> Kind(string kind) { return w.Sent.Where(s => s.Tag == "SWFNet" && Body(s).Item3 == kind).ToList(); }

    static float Radius(P a) { return a.Get<float>("Radius"); }
    static string Data(P a) { return a.Get<string>("CustomData"); }
    void AssertRadius(float r) { Assert.All(ship.Antennas, a => Assert.Equal(r, Radius(a))); }
    void AssertQuiet(float r = 1000)
    {
        Assert.All(ship.Antennas, a => { Assert.Equal(r, Radius(a)); Assert.True(a.Get<bool>("EnableBroadcasting")); Assert.True(a.Get<bool>("Enabled")); Assert.Equal("", Data(a)); });
    }
    void AssertMark(string mark) { Assert.All(ship.Antennas, a => Assert.Equal(mark, Data(a))); }
    int AntennaWrites { get { return ship.Antennas.Sum(a => a.Writes); } }
    string Panel { get { return w.Screen(ship.Pb).Get<string>("Text"); } }
    void Off(string command) { w.Tick(command); }

    // Damaged and calm, the antennas set by hand to range right after the setup.
    void StartWithRange(float range)
    {
        Hurt(ship.Decoys[0]);
        p = w.Boot(ship.Pb);
        while (!World.Fld<bool>(p, "_setupDone")) w.Tick();
        foreach (var a in ship.Antennas) { Assert.Equal("", Data(a)); a.V["Radius"] = range; }
    }

    // Damaged, calm, and the drone on its way.
    void Agreed()
    {
        Hurt(ship.Decoys[0]);
        Start();
        for (int i = 0; i < 660 && World.Fld<long>(p, "_nhWho") == 0; i++) drone.Tick();
        drone.Sec(2);
        Assert.Equal(Id(ship.Pb), drone.For);
        Assert.True(World.Fld<bool>(p, "_nhComes"));
        AssertRadius(2000);
    }

    // ---------------------------------------------------------------- when the ship calls

    [Fact(DisplayName = "t12 _nhQuiet domyslnie false")]
    public void QuietIsOffByDefault() { Assert.False(World.Fld<bool>(w.Boot(ship.Pb), "_nhQuiet")); }

    [Fact(DisplayName = "t12 nic nie jest uszkodzone: przez minute zero wiadomosci, zapisow i szukania po siatce")]
    public void Silence()
    {
        Start();
        w.Sec(56);
        int writes = w.Writes(), searches = w.Searches(), checks = 0, was = -1;
        for (int i = 0; i < 360; i++)
        {
            w.Tick();
            int at = World.Fld<int>(p, "_fxAt");
            if (at < 0 && was >= 0) checks++;            // the module has looked at every block
            was = at;
        }
        Assert.InRange(checks, 1, 3);             // RepairScanSec = 30
        Assert.Empty(Net);
        Assert.Equal(writes, w.Writes());
        Assert.Equal(searches, w.Searches());
        AssertQuiet();
    }

    [Fact(DisplayName = "t12 uszkodzony blok, wrog w ostatnich 60 s: zero wiadomosci NAPRAWA na SWFNet, zasieg anten bez zmian")]
    public void SilentAfterAFight()
    {
        Hurt(ship.Decoys[0]);
        Fight();
        Start();
        Off("drony");                                    // the call to the combat drones raises the antennas on its own
        int writes = AntennaWrites;
        w.Sec(3);
        Lose();
        double lost = World.Fld<double>(p, "_foeT");
        while (World.Fld<double>(p, "_time") < lost + 59) w.Tick();
        Assert.Empty(Net);
        Assert.Equal(writes, AntennaWrites);
        AssertQuiet();
        Assert.Contains("Dron naprawczy nie teraz: walka", Panel);
    }

    [Fact(DisplayName = "t12 uszkodzony blok, spokoj 61 s, statek stoi: NAPRAWA nadane")]
    public void CallsWhenCalm()
    {
        Start();
        Hurt(ship.Decoys[0]);                            // a hit: that is a fight as well
        w.Sec(3);
        double hit = World.Fld<double>(p, "_hitT");
        while (World.Fld<double>(p, "_time") < hit + 59.5) w.Tick();
        Assert.Empty(Net);
        w.Sec(10);
        var call = Kind("NAPRAWA").First();
        Assert.Equal(0, call.To);
        Assert.Contains("bloki=1;", Body(call).Item4);
        AssertRadius(2000);
        AssertMark("SWFNet zasieg 1000");
        Assert.Contains("Naprawa: do zespawania 1", Panel);
        Assert.DoesNotContain("nie teraz", Panel);
    }

    [Fact(DisplayName = "t12 statek leci 5 m/s: brak NAPRAWA")]
    public void SilentInFlight()
    {
        Hurt(ship.Decoys[0]);
        w.Vel = new Vector3D(5, 0, 0);
        Start();
        w.Sec(60);
        Assert.Equal("statek leci", p.TestRepairNo());
        Assert.Empty(Net);
        AssertQuiet();
        w.Vel = Vector3D.Zero;
        w.Sec(10);
        Assert.NotEmpty(Kind("NAPRAWA"));
    }

    [Fact(DisplayName = "t12 RepairNo: walka przed ucieczka, ucieczka przed lotem, cisza trwa 60 s")]
    public void Reasons()
    {
        Start();
        w.Sec(54);
        Assert.Equal("", p.TestRepairNo());
        World.Set(p, "_speed", 0.4);
        Assert.Equal("", p.TestRepairNo());
        World.Set(p, "_speed", 3.0);
        Assert.Equal("statek leci", p.TestRepairNo());
        ship.Move.V["Enabled"] = true;
        ship.Def.V["IsFleeing"] = true;
        Assert.Equal("ucieczka", p.TestRepairNo());
        double now = World.Fld<double>(p, "_time");
        World.Set(p, "_hitT", now - 59);
        Assert.Equal("walka", p.TestRepairNo());
        World.Set(p, "_hitT", now - 61);
        Assert.Equal("ucieczka", p.TestRepairNo());
        World.Set(p, "_foeT", now - 59);
        Assert.Equal("walka", p.TestRepairNo());
    }

    [Fact(DisplayName = "t12 nic przed koncem Setup: brak NAPRAWA i zapisow anten przez moduly")]
    public void NothingBeforeSetup()
    {
        Hurt(ship.Decoys[0]);
        foreach (var a in ship.Antennas) { a.V["Radius"] = 1000f; a.V["CustomData"] = "SWFNet zasieg 700"; }
        ship.Antennas[1].V["CustomName"] = "Antenna Ignore";    // neither the setup nor the modules may write to it
        ship.Pb.V["CustomName"] = "Programmable Block";
        p = w.Boot(ship.Pb);
        while (!World.Fld<bool>(p, "_setupDone"))
        {
            Assert.All(ship.Antennas, a => Assert.True(Radius(a) == 1000 && a.Get<bool>("Enabled") && a.Get<bool>("EnableBroadcasting")));
            Assert.Empty(Net);
            Assert.Equal(-1, World.Fld<int>(p, "_fxAt"));
            w.Tick();
        }
    }

    [Theory(DisplayName = "t12 Recompile albo przejecie 3 s po trafieniu, bez znacznika: 60 s ciszy i niskiej anteny, potem wolanie")]
    [InlineData(false)]
    [InlineData(true)]
    public void SilentAfterANewStart(bool takeover)
    {
        Start();
        var second = takeover ? w.Boot(ship.Pb2) : null;
        w.Sec(60);
        Hurt(ship.Decoys[0]);
        double hit = World.Fld<double>(p, "_hitT");
        for (int i = 0; i < 60 && World.Fld<double>(p, "_hitT") == hit; i++) w.Tick();
        Assert.NotEqual(hit, World.Fld<double>(p, "_hitT"));
        w.Sec(3);
        Assert.Empty(Net);
        double from = w.Time;
        if (takeover) { w.Destroy(ship.Pb); p = second; } else p = w.Boot(ship.Pb);
        while (w.Time < from + 59)
        {
            w.Tick();
            Assert.Empty(Net);
            AssertRadius(1000);
            AssertMark("");
        }
        Assert.True(World.Fld<bool>(p, "_main"));
        Assert.Equal("start", p.TestRepairNo());
        Assert.Contains("Dron naprawczy nie teraz: start", w.Screen(takeover ? ship.Pb2 : ship.Pb).Get<string>("Text"));
        w.Sec(16);
        Assert.NotEmpty(Kind("NAPRAWA"));
        AssertRadius(2000);
    }

    // The ship's own welders repair it during the silence.
    [Theory(DisplayName = "t12 naprawione w czasie ciszy: po niej brak NAPRAWA")]
    [InlineData(true)]           // no drone could come: the block waited for one
    [InlineData(false)]          // a drone was at work
    public void RepairedInTheSilence(bool busy)
    {
        if (busy)
        {
            drone.For = 1;
            Hurt(ship.Decoys[0]);
            Start();
            for (int i = 0; i < 900 && World.Fld<object>(p, "_fxAlt") == null; i++) { World.Set(drone, "For", 1L); drone.Tick(); }
            Assert.NotNull(World.Fld<object>(p, "_fxAlt"));
        }
        else { Agreed(); w.Sec(1); Assert.NotNull(World.Fld<object>(p, "_fxJob")); }
        w.Vel = new Vector3D(5, 0, 0);                   // a short silence
        w.Sec(3);
        Heal(ship.Decoys[0]);
        w.Sec(9);
        w.Vel = Vector3D.Zero;
        int calls = Kind("NAPRAWA").Count;
        w.Sec(30);
        Assert.Equal(calls, Kind("NAPRAWA").Count);
        AssertQuiet();
    }

    // ---------------------------------------------------------------- the drone and a fight

    [Theory(DisplayName = "t12 dron umowiony, pojawia sie wrog: KONIEC z powod=walka, w 5 s zasieg anten jak przed wolaniem")]
    [InlineData(1000)]
    [InlineData(700)]         // set by hand after the start
    public void SentAway(float range)
    {
        StartWithRange(range);
        drone.Tick("drony");
        for (int i = 0; i < 660 && drone.For == 0; i++) drone.Tick();
        drone.Sec(3);
        Assert.NotEqual(0, drone.For);
        Assert.True(drone.Frames > 0);
        AssertRadius(2000);
        Fight();
        drone.Sec(1.2);
        Assert.Equal("powod=walka", drone.Ended);        // and it was heard: the antennas were still up
        Assert.Equal(0, drone.For);
        drone.Sec(3.8);
        AssertQuiet(range);
        int sent = Net.Count;
        drone.Sec(30);
        Assert.Equal(sent, Net.Count);
        AssertQuiet(range);
    }

    [Fact(DisplayName = "t12 trafienie w trakcie naprawy: KONIEC dociera, zanim zasieg opadnie")]
    public void SentAwayByAHit()
    {
        Agreed();
        Hurt(ship.Cameras[0]);
        drone.Sec(7);                                    // the look for damage takes 2 s to get round the ship
        Assert.Equal("powod=walka", drone.Ended);
        AssertQuiet();
    }

    [Fact(DisplayName = "t12 LECE w ciszy: dron od razu dostaje KONIEC, antena nietknieta")]
    public void NoWelcomeInTheQuiet()
    {
        Fight();
        Start();
        Off("drony");
        w.Sec(1);
        foreach (int wait in new[] { 1, 40 })            // also in the first 30 s, when the module keeps a drone that is on its way
        {
            w.Sec(wait);
            int n = Kind("KONIEC").Count, taken = Kind("BIERZ").Count;
            drone.Say(Id(ship.Pb), "LECE");
            w.Sec(1);
            Assert.Equal(n + 1, Kind("KONIEC").Count);
            Assert.Equal("powod=walka", Body(Kind("KONIEC").Last()).Item4);
            Assert.Equal(taken, Kind("BIERZ").Count);
            Assert.Equal(0L, World.Fld<long>(p, "_nhWho"));
            AssertQuiet();
        }
    }

    [Fact(DisplayName = "t12 naprawione: KONIEC, anteny jak przed wolaniem")]
    public void Done()
    {
        Agreed();
        w.Sec(30);                                       // the module gives nobody up in its first 30 s
        Heal(ship.Decoys[0]);
        drone.Sec(40);
        Assert.Equal(0, drone.For);
        AssertQuiet();
        int sent = Net.Count;
        drone.Sec(30);
        Assert.Equal(sent, Net.Count);
    }

    // ---------------------------------------------------------------- the thrusters beside a drone at a nozzle

    static bool On(P t) { return t.Get<bool>("Enabled"); }
    List<P> Dark { get { return ship.Thrusters.Where(t => !On(t)).ToList(); } }
    List<P> Marks { get { return ship.Thrusters.Where(t => Data(t).Contains("[SWFNet off]")).ToList(); } }
    void AssertFlames() { Assert.Empty(Dark); Assert.Empty(Marks); }

    // A drone welds a thruster from the side of its flame.
    P AtTheNozzle()
    {
        var t = ship.Thrusters[11];
        Hurt(t);
        Start();
        for (int i = 0; i < 660 && drone.For == 0; i++) drone.Tick();
        drone.Sec(2);
        // It reports side after side that it cannot get at the block, until only the one of the flame is left.
        var dirs = World.Fld<Vector3I[]>(p, "FixDirs");
        for (int i = 1; i < 240; i++)
        {
            var job = World.Fld<object>(p, "_fxJob");
            if (job != null && dirs[World.Fld<int>(p, "_fxDir")] == World.Fld<Vector3I>(job, "Front")) break;
            if (job != null) drone.Say(Id(ship.Pb), "SPAW", "blok=" + (int)(Id(t) & 0x7fffffff) + ";co=3;nr=" + i);
            drone.Tick();
            drone.Tick();
        }
        drone.Sec(12);
        Assert.Contains(t, Dark);
        Assert.Equal(Dark, Marks);
        return t;
    }

    [Fact(DisplayName = "t12 dron spawa przy dyszy, pojawia sie wrog: silniki wlaczone w FlameGrace + 1 s, bez znacznikow")]
    public void FlamesInAFight()
    {
        AtTheNozzle();
        Fight();
        while (p.TestRepairNo() != "walka") drone.Tick();
        drone.Sec(1.5);
        Assert.NotEmpty(Dark);                           // the drone gets time to back away
        drone.Sec(2.6);
        AssertFlames();
        drone.Sec(20);
        AssertFlames();
    }

    [Fact(DisplayName = "t12 dron spawa przy dyszy, statek zaczyna ucieczke: silniki wlaczone w FlameGrace + 1 s, bez znacznikow")]
    public void FlamesInAFlee()
    {
        w.Hover = true;
        ship.Pit.V["IsUnderControl"] = false;            // nobody aboard: Move is on and waits for the Defensive block
        AtTheNozzle();
        Assert.True(On(ship.Move));
        ship.Def.V["IsFleeing"] = true;
        for (int i = 0; i < 30 && p.TestRepairNo() != "ucieczka"; i++) drone.Tick();
        Assert.Equal("ucieczka", p.TestRepairNo());
        drone.Sec(4.1);
        AssertFlames();
    }

    [Fact(DisplayName = "t12 przejecie w walce, gdy dron spawa przy dyszy: silniki wlaczone w FlameGrace + 1 s od przejecia")]
    public void FlamesAfterATakeover()
    {
        AtTheNozzle();
        var second = w.Boot(ship.Pb2);
        drone.Sec(2);
        Assert.NotEmpty(Dark);
        w.Destroy(ship.Pb);
        Fight();
        while (!World.Fld<bool>(second, "_main")) drone.Tick();
        drone.Sec(4.1);
        AssertFlames();
    }

    [Theory(DisplayName = "t12 dron spawa przy dyszy, spokojny koniec, lot albo przejecie: silniki wracaja po 20 s modulu")]
    [InlineData("koniec")]
    [InlineData("lot")]
    [InlineData("przejecie")]
    public void FlamesInPeace(string how)
    {
        var t = AtTheNozzle();
        if (how == "przejecie") { w.Boot(ship.Pb2); drone.Sec(2); w.Destroy(ship.Pb); }
        else if (how == "lot") w.Vel = new Vector3D(2, 0, 0);
        else Heal(t);
        drone.Sec(18);
        Assert.NotEmpty(Dark);
        drone.Sec(12);
        AssertFlames();
    }

    // ---------------------------------------------------------------- the two marks on the antennas

    [Theory(DisplayName = "t12 antena cicha albo wylaczona: naprawa, ewentualnie walka, na koncu jak przedtem i bez znacznikow")]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    public void AntennaLeftOff(bool cast, bool on, bool fight)
    {
        StartWithRange(700);
        foreach (var a in ship.Antennas) { a.V["EnableBroadcasting"] = cast; a.V["Enabled"] = on; a.V["CustomData"] = "moje"; }
        for (int i = 0; i < 660 && Radius(ship.Antennas[0]) < 2000; i++) w.Tick();
        AssertRadius(2000);
        Assert.All(ship.Antennas, a => Assert.True(a.Get<bool>("EnableBroadcasting") && On(a)));
        if (fight)
        {
            Fight();
            w.Sec(5);
            AssertRadius(5000);
        }
        Heal(ship.Decoys[0]);
        Lose();
        w.Sec(60);
        Assert.All(ship.Antennas, a => { Assert.Equal(700f, Radius(a)); Assert.Equal(cast, a.Get<bool>("EnableBroadcasting")); Assert.Equal(on, On(a)); Assert.Equal("moje", Data(a)); });
    }

    [Fact(DisplayName = "t12 Recompile w trakcie wolania o naprawe, antena byla wylaczona: jak po Setup, bez znacznikow")]
    public void RecompileWithAnAntennaLeftOff()
    {
        StartWithRange(700);
        foreach (var a in ship.Antennas) a.V["Enabled"] = false;
        for (int i = 0; i < 660 && Radius(ship.Antennas[0]) < 2000; i++) w.Tick();
        AssertRadius(2000);
        p = w.Boot(ship.Pb);
        w.Sec(20);
        AssertQuiet();
    }

    [Theory(DisplayName = "t12 wolanie o naprawe, potem wrog: LF zasieg pamieta wartosc wlasciciela, na koncu brak znacznikow")]
    [InlineData(1000)]
    [InlineData(700)]
    public void RepairThenFight(float range)
    {
        StartWithRange(range);
        for (int i = 0; i < 660 && Radius(ship.Antennas[0]) < 2000; i++) w.Tick();
        AssertMark("SWFNet zasieg " + range);
        Fight();
        for (int i = 0; i < 20; i++)
        {
            w.Tick();
            Assert.All(ship.Antennas, a => Assert.False(Data(a).Contains("SWFNet") && Data(a).Contains("LF ")));
        }
        AssertRadius(5000);
        AssertMark("LF zasieg " + range + " 11");
        Assert.Contains(w.Sent, s => s.Tag == "PaoloDrone.foe");
        Heal(ship.Decoys[0]);
        Lose();
        w.Sec(35);
        AssertQuiet(range);
        w.Sec(60);
        AssertQuiet(range);
    }

    [Fact(DisplayName = "t12 wezwanie dronow bojowych, potem naprawa: SWFNet zasieg pamieta wartosc wlasciciela, na koncu brak znacznikow")]
    public void FightThenRepair()
    {
        Start();
        Fight();
        w.Sec(2.2);
        Hurt(ship.Decoys[0]);
        w.Sec(5);
        AssertMark("LF zasieg 1000 11");
        Assert.Empty(Net);
        Lose();
        w.Sec(35);
        AssertQuiet();
        w.Sec(45);
        AssertRadius(2000);
        AssertMark("SWFNet zasieg 1000");
        Heal(ship.Decoys[0]);
        w.Sec(45);
        AssertQuiet();
    }

    [Theory(DisplayName = "t12 znacznik LF zasieg po Recompile albo przejeciu, wroga nie widac: naprawa czeka, az antena wroci")]
    [InlineData(false)]
    [InlineData(true)]
    public void MarkOfAFight(bool takeover)
    {
        Hurt(ship.Decoys[0]);
        Start();
        var second = takeover ? w.Boot(ship.Pb2) : null;
        w.Sec(2);
        Fight();
        w.Sec(2.2);
        Lose();
        int calls = Kind("NAPRAWA").Count;
        if (takeover) { w.Destroy(ship.Pb); p = second; } else p = w.Boot(ship.Pb);
        w.Sec(6);
        Assert.True(World.Fld<bool>(p, "_setupDone"));
        Assert.Equal("walka", p.TestRepairNo());
        w.Sec(16);
        AssertMark("LF zasieg 1000 11");
        Assert.Equal(calls, Kind("NAPRAWA").Count);
        w.Sec(60);
        AssertRadius(2000);
        AssertMark("SWFNet zasieg 1000");
    }

    [Fact(DisplayName = "t12 odswiez w trakcie wolania o naprawe: zasieg i znacznik zostaja")]
    public void RefreshDuringARepairCall()
    {
        Agreed();
        drone.Tick("odswiez");
        for (int i = 0; i < 30; i++) { AssertRadius(2000); AssertMark("SWFNet zasieg 1000"); drone.Tick(); }
        Assert.Equal(Id(ship.Pb), drone.For);
    }

    [Fact(DisplayName = "t12 zepsuty znacznik LF zasieg: zasieg, nadawanie i wlaczenie jak po Setup")]
    public void BrokenMark()
    {
        Start();
        foreach (var a in ship.Antennas) { a.V["CustomData"] = "moje\nLF zasieg 700 1"; a.V["Radius"] = 5000f; a.V["EnableBroadcasting"] = false; a.V["Enabled"] = false; }
        w.Sec(31);
        Assert.All(ship.Antennas, a => { Assert.Equal(1000f, Radius(a)); Assert.True(a.Get<bool>("EnableBroadcasting")); Assert.True(a.Get<bool>("Enabled")); Assert.Equal("moje", Data(a)); });
    }

    [Fact(DisplayName = "t12 LF zasieg w srodku linii to notatka gracza: zostaje, wezwanie dopisuje swoja linie")]
    public void NoteOfThePlayer()
    {
        const string note = "nie kasowac LF zasieg 9 11";
        foreach (var a in ship.Antennas) a.V["CustomData"] = note;
        Start();
        AssertRadius(1000);
        Fight();
        w.Sec(2.2);
        AssertMark(note + "\nLF zasieg 1000 11");
        Lose();
        w.Sec(35);
        AssertMark(note);
        AssertRadius(1000);
    }

    // ---------------------------------------------------------------- lights, projector, screen

    [Fact(DisplayName = "t12 dron umowiony: swiatla niebieskie, projektor wlaczony, poki czegos brakuje; po nim bialo i wylaczony")]
    public void LightsAndProjector()
    {
        ship.Projector.V["IsProjecting"] = true;
        ship.Projector.V["RemainingBlocks"] = 2;
        foreach (string kind in new[] { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm", "AntiPersonnelTurret_Mag" }) w.CargoOf(ship.Containers[0]).Add("AmmoMagazine", kind, 100);
        w.CargoOf(ship.Containers[0]).Add("Ore", "Ice", 1000);
        Hurt(ship.Decoys[0]);
        Start();
        Assert.False(ship.Projector.Get<bool>("Enabled"));
        Assert.Equal(Color.White, ship.Lights[0].Get<Color>("Color"));
        for (int i = 0; i < 660 && drone.For == 0; i++) drone.Tick();
        drone.Sec(3);
        Assert.Equal(new Color(0, 80, 255), ship.Lights[0].Get<Color>("Color"));
        Assert.True(ship.Projector.Get<bool>("Enabled"));
        ship.Projector.V["RemainingBlocks"] = 0;
        drone.Sec(3);
        Assert.False(ship.Projector.Get<bool>("Enabled"));
        drone.Sec(30);
        Heal(ship.Decoys[0]);
        drone.Sec(40);
        Assert.Equal(Color.White, ship.Lights[0].Get<Color>("Color"));
    }

    // ---------------------------------------------------------------- two programmable blocks

    [Fact(DisplayName = "t12 przejecie w trakcie umowionej naprawy: dron po 60 s ciszy jest wolny i drugi blok wzywa go od nowa")]
    public void TakeoverDuringARepair()
    {
        Agreed();
        p = w.Boot(ship.Pb2);
        drone.Sec(7);
        Assert.Equal(Id(ship.Pb), drone.For);
        w.Destroy(ship.Pb);
        drone.Sec(5);
        Assert.True(World.Fld<bool>(p, "_main"));
        drone.Sec(55);
        for (int i = 0; i < 180 && drone.For != Id(ship.Pb2); i++) drone.Tick();     // it calls every 10 s, looks for a job for the free drone as often
        Assert.Equal("cisza", drone.Ended);
        Assert.Equal(Id(ship.Pb2), drone.For);
        AssertRadius(2000);
        AssertMark("SWFNet zasieg 1000");
        w.Sec(5);
        Heal(ship.Decoys[0]);
        drone.Sec(40);
        Assert.Equal(0, drone.For);
        AssertQuiet();
    }

    [Fact(DisplayName = "t12 wraca blok o nizszym numerze: drugi odsyla swojego drona, pierwszy go wzywa")]
    public void LowerBlockComesBack()
    {
        Hurt(ship.Decoys[0]);
        ship.Pb.V["Enabled"] = false;
        var first = w.Boot(ship.Pb);
        p = w.Boot(ship.Pb2);
        for (int i = 0; i < 600 && drone.For == 0; i++) drone.Tick();
        Assert.Equal(Id(ship.Pb2), drone.For);
        ship.Pb.V["Enabled"] = true;
        drone.Sec(3);
        Assert.True(World.Fld<bool>(first, "_main"));
        Assert.False(World.Fld<bool>(p, "_main"));
        Assert.Contains("przejmuje drugi blok", drone.Ended);
        Assert.Equal(0L, World.Fld<long>(p, "_nhWho"));
        drone.Sec(100);
        Assert.Equal(Id(ship.Pb), drone.For);
    }

    [Fact(DisplayName = "t12 czuwajacy blok: zero wiadomosci na SWFNet, dronowi nie odpowiada, wiadomosci glownego do niego nie trafiaja")]
    public void StandbyIsSilent()
    {
        Hurt(ship.Decoys[0]);
        p = w.Boot(ship.Pb);
        w.Boot(ship.Pb2);
        drone.Sec(100);
        Assert.Equal(Id(ship.Pb), drone.For);            // the answers of the drone reached the main one
        for (int i = 0; i < 30; i++) { drone.Say(Id(ship.Pb2), "LECE"); drone.Tick(); }
        Assert.All(Net, s => Assert.Equal(Id(ship.Pb), s.From));
    }

    // ---------------------------------------------------------------- the list of the ship in CustomData

    // As tools/bplist.py writes it, of the blocks of the mock; the first cell of the blueprint is somewhere else.
    string List(Vector3I zero, IEnumerable<P> blocks)
    {
        Func<Vector3I, string> v = x => (x.X - zero.X) + "," + (x.Y - zero.Y) + "," + (x.Z - zero.Z);
        var kinds = new List<string>();
        var lines = new List<string>();
        foreach (var b in blocks)
        {
            var d = ((IMyTerminalBlock)b.O).BlockDefinition;
            string kind = d.TypeIdString.Substring(16) + "/" + d.SubtypeId;
            if (!kinds.Contains(kind)) kinds.Add(kind);
            var o = b.Get<MyBlockOrientation>("Orientation");
            int n = lines.Count;
            lines.Add("B|" + kinds.IndexOf(kind) + ";" + v(((IMyTerminalBlock)b.O).Position) + ";" + v(World.Min(b)) + ";" + v(World.Max(b)) + ";" + o.Forward + " " + o.Up + ";" + (n > 0 ? n - 1 : 1));
        }
        return "WDL1|x|Large|" + lines.Count + "\nC|SteelPlate\n" + string.Join("\n", kinds.Select(k => "T|" + k + "|0*5|0")) + "\n" + string.Join("\n", lines) + "\nE|" + lines.Count;
    }

    void WithList()
    {
        var blocks = w.Blocks.ToList();
        ship.Pb.V["CustomData"] = List(new Vector3I(3, -4, 5), blocks);
        ship.Projector.V["IsProjecting"] = true;
        ship.Projector.V["TotalBlocks"] = blocks.Count;
        ship.Projector.F["get_RemainingBlocks"] = a => blocks.Count(b => b.Get<bool>("Closed"));
    }

    [Fact(DisplayName = "t12 lista statku: przylozona z kilku blokow, nie wszystkich naraz; projektor wlaczony, poki dron moze przyleciec")]
    public void ListOnTheShip()
    {
        WithList();
        p = w.Boot(ship.Pb);
        for (int i = 0; i < 60 && !World.Fld<bool>(p, "_fxSeen"); i++) w.Tick();
        Assert.False(World.Fld<bool>(p, "_fxFits"));     // done before the module gets to it: that one would compare every block in one run
        Assert.Equal("", World.Fld<string>(p, "_fxErr"));
        Assert.True(World.Fld<bool>(p, "_fxSeen"));
        Assert.Equal(new Vector3I(3, -4, 5), World.Fld<Vector3I>(p, "_fxZero"));
        Assert.Equal(w.Blocks.Count, World.Fld<List<IMyTerminalBlock>>(p, "_tmp").Count);
        w.Sec(80);
        Assert.True(ship.Projector.Get<bool>("Enabled"));
        int writes = w.Writes(), searches = w.Searches();
        w.Sec(60);
        Assert.Equal(writes, w.Writes());                // the module and the script do not switch it to and fro
        Assert.Equal(searches, w.Searches());
        Assert.Empty(Net);
        w.Vel = new Vector3D(20, 0, 0);
        w.Sec(3);
        Assert.False(ship.Projector.Get<bool>("Enabled"));
        writes = w.Writes();
        w.Sec(30);
        Assert.Equal(writes, w.Writes());
    }

    [Theory(DisplayName = "t12 lista zepsuta albo innego statku: komunikat na ekranie, naprawa uszkodzonych dziala")]
    [InlineData(false, "lista w Custom Data uszkodzona")]
    [InlineData(true, "lista w Custom Data jest innego statku")]
    public void BadList(bool whole, string text)
    {
        ship.Pb.V["CustomData"] = whole ? List(Vector3I.Zero, w.Blocks.Take(1)).Replace("\nE|1", "\nB|0;9,9,9;9,9,9;9,9,9;Up Forward;0\nE|2").Replace("|Large|1", "|Large|2") : "WDL1|x|Large|1\nB|0;zle";
        Hurt(ship.Decoys[0]);
        Start();
        w.Sec(72);
        Assert.Contains(text, Panel);
        Assert.NotEmpty(Kind("NAPRAWA"));
    }

    [Fact(DisplayName = "t12 zniszczony blok z listy: dron wezwany; odbudowany jest znany po jednym szukaniu, dostaje nazwe i ustawienia")]
    public void Rebuilt()
    {
        WithList();
        Start();
        w.Sec(20);
        var cam = ship.Cameras[0];
        w.Destroy(cam);
        w.Sec(58);
        Assert.Empty(Net);
        for (int i = 0; i < 400 && drone.For == 0; i++) drone.Tick();
        Assert.NotEqual(0, drone.For);
        // Welded up again: a new block at the old place.
        int cams = World.Fld<System.Collections.ICollection>(p, "_cams").Count;
        var made = w.Add<IMyCameraBlock>("Camera 77", "DefinitionDisplayNameText", "Camera", "Orientation", cam.V["Orientation"], "Position", cam.V["Position"],
            "Min", World.Min(cam), "Max", World.Max(cam), "BlockDefinition", cam.V["BlockDefinition"]);
        drone.Sec(40);
        Assert.Equal(cams + 1 - 0, World.Fld<System.Collections.ICollection>(p, "_cams").Count + 1);     // the lost one went, the new one came
        Assert.Contains(made.O, World.Fld<List<IMyCameraBlock>>(p, "_cams"));
        Assert.StartsWith("LFMK1.Camera", made.Get<string>("CustomName"));
        Assert.True(made.Get<bool>("EnableRaycast"));
        int searches = w.Searches();
        drone.Sec(60);
        Assert.Equal(searches, w.Searches());
        Assert.Equal(0, drone.For);
        AssertQuiet();
    }

    [Fact(DisplayName = "t12 odswiez w trakcie przegladu uszkodzen: przeglad zaczyna sie od nowa z nowa lista")]
    public void RefreshDuringTheScan()
    {
        Start();
        for (int i = 0; i < 480 && World.Fld<int>(p, "_fxAt") < 30; i++) w.Tick();
        Assert.True(World.Fld<int>(p, "_fxAt") >= 30);
        w.Tick("odswiez");
        Assert.InRange(World.Fld<int>(p, "_fxAt"), -1, 15);
        Hurt(ship.Decoys[0]);
        w.Sec(70);
        Assert.NotEmpty(Kind("NAPRAWA"));
    }
}
