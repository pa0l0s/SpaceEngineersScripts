using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Ports for other ships (docs/dock-protocol.md): who gets which connector, who may fly, what the answer says.</summary>
public class Ports
{
    const string Ask = Prog.TestDockChannel + ".ask", Port = Prog.TestDockChannel + ".port";

    // The ship has heard of a port.
    static void Meet(World w, params Ship[] ships)
    {
        foreach (var s in ships) if (s.Flags < 0) s.Flags = 0;
        Assert.True(w.Until(() => ships.All(s => s.Last != null && s.Last.Port != 0), 15), "no port for a ship that asked\n" + w.Panel);
    }

    [Fact]
    public void The_first_question_is_answered_with_a_free_port_and_the_base()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null, 3), "no answer");
        Meet(w, s);
        Assert.Equal(Port, s.Last.Tag);
        Assert.Equal(w.Id, s.Last.Base);
        Assert.Equal(World.IdOf(w.PortA), s.Last.Port);
        Assert.True(s.Last.Works);
        Assert.False(s.Last.Go, "consent without a request");
        Assert.Equal(0, s.Last.Other);
        // Only to its programmable block.
        Assert.All(w.Out(Port), m => Assert.Equal(s.Pb, m.To));
    }

    [Fact]
    public void One_single_question_is_enough_for_an_answer()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        w.Sec(1);
        s.Ask(0);
        w.Sec(2);
        Assert.NotEmpty(s.Got);
        Assert.Equal(w.Id, s.Last.Base);
        // And the very first run after a recompile does not lose one either: the script listens from its first run on.
        var w2 = new World();
        var s2 = w2.Ship("Koparka");
        w2.Tick();
        s2.Ask(0);
        w2.Sec(2);
        Assert.NotEmpty(s2.Got);
    }

    [Fact]
    public void The_answer_gives_the_face_of_the_port_looking_out_and_a_ball_round_the_base()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        var a = s.Last;
        // Port A fills the cell (5, 0, 0) and looks to +X: the middle of its face is 1.25 m from the middle of the cell.
        Assert.True(Vector3D.Distance(new Vector3D(13.75, 0, 0), a.Face.Translation) < 1e-6, "face at " + a.Face.Translation);
        Assert.True(Vector3D.Distance(Vector3D.Right, a.Face.Forward) < 1e-6);
        foreach (var port in new[] { w.PortA, w.PortB })
            Assert.True(Vector3D.Distance(a.Ball, w.Base.Matrix(port).Translation) < a.BallR, "a port sticks out of the ball");
        Assert.Equal(Vector3D.Zero, a.Vel);
        Assert.True(a.Blocked.Y < 0, "a free lane is told as blocked");
    }

    [Fact]
    public void A_ship_that_asks_for_its_port_gets_the_consent_and_loses_it_5_s_after_its_last_request()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        s.Flags = 1;
        Assert.True(w.Until(() => s.MayGo, 3), "no consent\n" + w.Panel);
        Assert.Contains("ma zgode", w.Panel);
        // Silence, as when the radio breaks off: the consent holds for 5 s.
        s.Flags = -1;
        w.Sec(4);
        Assert.True(s.MayGo, "the consent went at once");
        w.Sec(2.5);
        Assert.False(s.Last.Go, "the consent stays without a request");
        Assert.DoesNotContain("ma zgode", w.Panel);
    }

    [Fact]
    public void A_ship_that_says_it_wants_nothing_more_loses_the_consent_at_once()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        s.Flags = 1;
        Assert.True(w.Until(() => s.MayGo, 3));
        s.Flags = 0;
        w.Sec(3);       // its next word within 1 s, the next answer within 1 s more
        Assert.False(s.Last.Go);
    }

    [Fact]
    public void No_consent_before_the_ship_names_this_base_and_its_port()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Fixed = true;
        // Asks to dock, but knows neither: the answers only tell it.
        s.Flags = 1;
        w.Sec(10);
        Assert.NotNull(s.Last);
        Assert.All(s.Got, a => Assert.False(a.Go));
        // The port, but not the base.
        long port = s.Last.Port;
        s.Port = port;
        w.Sec(10);
        Assert.All(s.Got, a => Assert.False(a.Go));
        // The base, but another port of it than the one it was given.
        s.Home = w.Id;
        s.Port = World.IdOf(port == World.IdOf(w.PortA) ? w.PortB : w.PortA);
        w.Sec(10);
        Assert.All(s.Got, a => Assert.False(a.Go));
        s.Port = port;
        Assert.True(w.Until(() => s.MayGo, 3));
    }

    [Fact]
    public void Two_ships_that_want_to_dock_get_two_ports()
    {
        var w = new World();
        Ship a = w.Ship("Koparka"), b = w.Ship("Cysterna");
        // As long as they only talk, both may hear of the same free port: nobody has taken it.
        Meet(w, a, b);
        a.Flags = b.Flags = 1;
        b.AskT = w.Time - 0.5;      // they do not ask in step
        for (int i = 0; i < 20 * 6; i++)
        {
            w.Tick();
            // The one that came second to the port has to move; never may both fly, least of all into one port.
            Assert.False(a.MayGo && b.MayGo, "both may fly after " + i / 6.0 + " s, ports " + a.Last.Port + " and " + b.Last.Port);
        }
        Assert.NotEqual(0, a.Last.Port);
        Assert.NotEqual(0, b.Last.Port);
        Assert.NotEqual(a.Last.Port, b.Last.Port);
        Assert.Equal(2, w.Prog.TestDocks);
        Assert.True(a.MayGo || b.MayGo, "nobody may fly\n" + w.Panel);
    }

    [Fact]
    public void Only_one_ship_flies_at_a_time_and_the_next_one_follows_when_the_first_is_done()
    {
        var w = new World();
        Ship a = w.Ship("Koparka"), b = w.Ship("Cysterna");
        Meet(w, a, b);
        a.Flags = 1;
        Assert.True(w.Until(() => a.MayGo, 3));
        b.Flags = 1;
        b.AskT = w.Time - 0.5;      // they do not ask in step
        for (int i = 0; i < 20 * 6; i++)
        {
            w.Tick();
            Assert.True(a.MayGo, "the first one lost its turn after " + i / 6.0 + " s");
            Assert.False(b.MayGo, "both may fly");
        }
        Assert.Contains("inny statek dokuje", w.Panel);
        a.Flags = 0;
        bool second = false;
        for (int i = 0; i < 10 * 6 && !second; i++)
        {
            w.Tick();
            Assert.False(a.MayGo && b.MayGo, "both may fly while the turn passes on");
            second = b.MayGo;
        }
        Assert.True(second, "the second one never got its turn\n" + w.Panel);
        Assert.False(a.MayGo);
    }

    [Fact]
    public void A_ship_that_only_holds_the_others_up_loses_its_turn_after_2_min()
    {
        var w = new World();
        Ship a = w.Ship("Koparka"), b = w.Ship("Cysterna");
        Meet(w, a, b);
        a.Flags = 1;
        Assert.True(w.Until(() => a.MayGo, 3));
        b.Flags = 1;
        b.AskT = w.Time - 0.5;
        double from = w.Time;
        bool second = false;
        while (w.Time - from < 135 && !second)
        {
            w.Tick();
            Assert.False(a.MayGo && b.MayGo, "both may fly after " + (w.Time - from) + " s");
            if (w.Time - from < 110) Assert.True(a.MayGo, "lost the turn too early, after " + (w.Time - from) + " s");
            second = b.MayGo;
        }
        Assert.True(second, "the turn never passed on\n" + w.Panel);
        Assert.InRange(w.Time - from, 115, 130);
    }

    [Fact]
    public void A_ship_in_the_lane_keeps_its_consent_however_long_it_takes()
    {
        var w = new World();
        Ship a = w.Ship("Koparka"), b = w.Ship("Cysterna");
        Meet(w, a, b);
        a.Flags = 1;
        Assert.True(w.Until(() => a.MayGo, 3));
        a.Flags = 3;
        b.Flags = 1;
        for (int i = 0; i < 150 * 6; i++)
        {
            w.Tick();
            Assert.True(a.MayGo, "lost its consent in the lane after " + i / 6.0 + " s");
            Assert.False(b.MayGo, "the other one may fly too");
        }
    }

    [Fact]
    public void With_one_port_the_second_ship_waits_until_the_first_has_left()
    {
        var w = new World(ports: 1);
        Ship a = w.Ship("Koparka"), b = w.Ship("Cysterna");
        Meet(w, a);
        a.Flags = 1;
        Assert.True(w.Until(() => a.MayGo, 3));
        b.Flags = 1;
        b.AskT = w.Time - 0.5;
        for (int i = 0; i < 15 * 6; i++) { w.Tick(); Assert.False(b.MayGo, "two ships sent into one port"); }
        Assert.NotNull(b.Last);
        // It stands in the port and wants nothing more.
        w.Dock(a, w.PortA);
        a.Flags = 0;
        w.Sec(15);
        Assert.Equal(0, b.Last.Port);
        Assert.Equal(w.Id, b.Last.Base);
        Assert.Contains("brak wolnego", w.Panel);
        Assert.Contains("Port A zajety", w.Panel);
        w.Undock(a);
        a.Flags = -1;
        a.Hull.Pos = new Vector3D(500, 0, 0);
        Assert.True(w.Until(() => b.MayGo, 20), "the free port was not given\n" + w.Panel);
        Assert.Equal(World.IdOf(w.PortA), b.Last.Port);
    }

    [Fact]
    public void A_docked_ship_is_told_the_port_where_it_stands_and_may_leave()
    {
        var w = new World();
        var s = w.Ship("Koparka Zbiga");
        w.Dock(s, w.PortB);
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port != 0, 5));
        Assert.Equal(World.IdOf(w.PortB), s.Last.Port);
        Assert.Equal(s.ConId, s.Last.Other);
        Assert.Contains("Port dla Koparka Zbiga: Port B, w porcie", w.Panel);
        s.Flags = 1;
        Assert.True(w.Until(() => s.MayGo, 3), "it may not leave\n" + w.Panel);
    }

    [Fact]
    public void A_ship_whose_port_is_destroyed_under_it_is_free_and_gets_another_one()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        w.Dock(s, w.PortA);
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port == World.IdOf(w.PortA), 5));
        w.Destroy(w.PortA);
        Assert.False(s.Docked);
        Assert.True(w.Until(() => s.Last.Port == World.IdOf(w.PortB), Prog.TestRefreshSec + 15), w.Panel);
        Assert.Equal(0, s.Last.Other);
    }

    [Fact]
    public void A_port_where_a_silent_ship_stands_is_not_given_away()
    {
        var w = new World();
        Ship stranger = w.Ship("Obcy"), s = w.Ship("Koparka");
        w.Dock(stranger, w.PortA);
        Meet(w, s);
        Assert.Equal(World.IdOf(w.PortB), s.Last.Port);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]     // a ship of another player: the base sees only the connector it holds
    public void The_ball_grows_round_a_ship_docked_to_the_base(bool shared)
    {
        var w = new World();
        Ship stranger = w.Ship("Obcy"), s = w.Ship("Koparka");
        stranger.Shared = shared;
        Meet(w, s);
        double alone = s.Last.BallR;
        w.Dock(stranger, w.PortA);
        w.Sec(3);
        Assert.True(s.Last.BallR > alone, "the ball did not grow");
        Assert.True(Vector3D.Distance(s.Last.Ball, stranger.Hull.Pos) < s.Last.BallR, "the docked ship sticks out of the ball");
    }

    [Theory]
    [InlineData("Port A " + Prog.TestIgnore, "")]
    [InlineData("Port A", "Enabled")]
    [InlineData("Port A", "IsFunctional")]
    [InlineData("Port A", "ThrowOut")]
    public void A_port_that_is_no_good_is_left_out(string name, string broken)
    {
        var w = new World();
        w.PortA.V["CustomName"] = name;
        if (broken.Length > 0) w.PortA.V[broken] = broken == "ThrowOut";
        var s = w.Ship("Koparka");
        Meet(w, s);
        Assert.Equal(World.IdOf(w.PortB), s.Last.Port);
    }

    [Fact]
    public void Without_a_good_port_the_answer_names_only_the_base_and_the_screen_says_why()
    {
        var w = new World(ports: 1);
        w.PortA.V["Enabled"] = false;
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(12);
        Assert.NotNull(s.Last);
        Assert.All(s.Got, a => { Assert.Equal(0, a.Port); Assert.Equal(w.Id, a.Base); Assert.False(a.Go); });
        Assert.Contains("brak wolnego", w.Panel);
        Assert.Contains("Port A wylaczony albo bez pradu", w.Panel);
        // Switched on again: found without a recompile.
        w.PortA.V["Enabled"] = true;
        Assert.True(w.Until(() => s.MayGo, 15), w.Panel);
    }

    [Fact]
    public void A_small_connector_gets_only_a_small_port()
    {
        var w = new World();
        var small = w.Base.Connector("Port maly", new Vector3I(0, 0, 5), Base6Directions.Direction.Backward, "ConnectorSmall");
        Ship fighter = w.Ship("Mysliwiec"), fighter2 = w.Ship("Mysliwiec 2"), control = w.Ship("Koparka");
        fighter.Flags = 32;
        Meet(w, fighter);
        Assert.Equal(World.IdOf(small), fighter.Last.Port);
        // The small port is taken, both large ones are free: a second small ship gets none of them...
        w.Dock(fighter, small);
        fighter2.Flags = 33;
        w.Sec(20);
        Assert.NotEmpty(fighter2.Got);
        Assert.All(fighter2.Got, a => Assert.Equal(0, a.Port));
        Assert.Contains("brak wolnego", w.Panel);
        // ...and they are there all the time, for a ship that fits them.
        control.Flags = 1;
        Assert.True(w.Until(() => control.MayGo, 15), w.Panel);
        Assert.NotEqual(World.IdOf(small), control.Last.Port);
        w.Sec(10);
        Assert.All(fighter2.Got, a => Assert.Equal(0, a.Port));
    }

    [Fact]
    public void A_large_connector_never_gets_a_small_port()
    {
        var w = new World();
        var small = w.Base.Connector("Port maly", new Vector3I(0, 0, 5), Base6Directions.Direction.Backward, "ConnectorSmall");
        Ship x = w.Ship("Obcy 1"), y = w.Ship("Obcy 2"), big = w.Ship("Koparka"), fighter = w.Ship("Mysliwiec");
        // Both large ports are taken, the small one is free.
        w.Dock(x, w.PortA);
        w.Dock(y, w.PortB);
        big.Flags = 1;
        w.Sec(20);
        Assert.NotEmpty(big.Got);
        Assert.All(big.Got, a => Assert.Equal(0, a.Port));
        fighter.Flags = 33;
        Assert.True(w.Until(() => fighter.MayGo, 15), "the free small port is not given to a small ship\n" + w.Panel);
        Assert.Equal(World.IdOf(small), fighter.Last.Port);
    }

    [Fact]
    public void A_ship_of_another_base_is_not_answered()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Fixed = true; s.Home = 424242; s.Port = World.IdOf(w.PortA);
        s.Flags = 1;
        w.Sec(10);
        Assert.Empty(s.Inbox);
        Assert.Equal(0, w.Prog.TestDocks);
        // Docked here it is answered all the same: it stands in one of these ports.
        // (Its script forgets a base that has been silent for 10 s and then takes any answer.)
        w.Dock(s, w.PortA);
        Assert.True(w.Until(() => s.Inbox.Count > 0, 5));
        s.Home = 0;
        Assert.True(w.Until(() => s.Last != null, 5));
        Assert.Equal(World.IdOf(w.PortA), s.Last.Port);
    }

    [Fact]
    public void Questions_that_are_no_questions_change_nothing()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        w.Tick();
        w.Say(s, Ask, new MyTuple<long, long, long, int, double, double>(0, 0, 0, 1, 2, 6));       // no connector
        w.Say(s, Ask, "PORT");
        w.Say(s, Ask, new MyTuple<long, long, long, int>(s.ConId, 0, 0, 1));                        // the form of a welder drone
        w.Say(s, Ask, new MyTuple<long, long, long, int, float, float>(s.ConId, 0, 0, 1, 2, 6));
        w.Say(s, Prog.TestDroneChannel + ".dron", new MyTuple<long, long, long, int, double, double>(s.ConId, 0, 0, 1, 2, 6));
        w.Sec(5);
        Assert.Empty(s.Inbox);
        Assert.Equal(0, w.Prog.TestDocks);
    }

    [Fact]
    public void Answers_come_every_second_and_several_times_a_second_to_a_ship_that_asks_to_fly()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        int n = s.Got.Count;
        w.Sec(10);
        Assert.InRange(s.Got.Count - n, 9, 11);
        s.Flags = 1;
        w.Sec(2);
        n = s.Got.Count;
        w.Sec(10);
        Assert.True(s.Got.Count - n >= 30, "only " + (s.Got.Count - n) + " answers in 10 s");
    }

    [Fact]
    public void After_60_s_of_silence_the_base_stops_answering_and_says_so()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        s.Flags = -1;
        w.Sec(55);
        Assert.True(w.Time - s.Last.Time < 2, "it stopped answering too early");
        w.Sec(10);
        int n = s.Got.Count;
        w.Sec(60);
        Assert.Equal(n, s.Got.Count);
        Assert.Contains("milczy od", w.Panel);
        // It talks again and is answered again, with the same port.
        long port = s.Last.Port;
        s.Flags = 0;
        Assert.True(w.Until(() => s.Got.Count > n, 3));
        Assert.Equal(port, s.Last.Port);
    }

    [Fact]
    public void Twelve_ships_at_most_and_room_again_after_10_min_of_silence()
    {
        var w = new World();
        var ships = Enumerable.Range(1, 13).Select(i => w.Ship("Statek " + i)).ToList();
        foreach (var s in ships) { s.Flags = 0; w.Tick(); }
        w.Sec(10);
        Assert.Equal(12, w.Prog.TestDocks);
        Assert.Empty(ships[12].Inbox);
        Assert.All(ships.Take(12), s => Assert.NotEmpty(s.Inbox));
        // The twelve fall silent; the thirteenth goes on asking all the time.
        foreach (var s in ships.Take(12)) s.Flags = -1;
        double from = w.Time;
        w.Sec(595);
        Assert.Empty(ships[12].Inbox);
        Assert.Equal(12, w.Prog.TestDocks);
        Assert.True(w.Until(() => ships[12].Last != null, 10), "no room after 10 min");
        Assert.InRange(w.Time - from, 599, 603);
        Assert.Equal(1, w.Prog.TestDocks);
    }

    [Fact]
    public void A_ship_that_the_base_hears_but_cannot_reach_gets_its_port_back_when_it_is_near_again()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        long port = s.Last.Port;
        // Its antenna reaches further than the one of the base: the base hears it, the answers do not arrive.
        s.Hull.Pos = new Vector3D(w.Range() + 500, 0, 0);
        s.Flags = 1;
        int n = s.Got.Count, heard = s.Inbox.Count;
        // Longer than the base goes on answering a ship it does not hear any more: it does hear this one.
        w.Sec(90);
        Assert.Equal(n, s.Got.Count);
        Assert.Equal(heard, s.Inbox.Count);
        Assert.Contains(w.Out(Port), m => !m.Reached && m.To == s.Pb && m.Time > w.Time - 2);
        Assert.DoesNotContain("milczy", w.Panel);
        s.Hull.Pos = new Vector3D(300, 0, 0);
        Assert.True(w.Until(() => s.MayGo, 5));
        Assert.Equal(port, s.Last.Port);
    }

    [Fact]
    public void A_ship_whose_radio_does_not_reach_the_base_is_not_known_to_it()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Radio = 200;      // it is 300 m away
        s.Flags = 1;
        w.Sec(10);
        Assert.Equal(0, w.Prog.TestDocks);
        Assert.Empty(s.Inbox);
    }
}

/// <summary>A base that is a ship: it may move and turn, so the consent depends on who flies it.</summary>
public class MovingBase
{
    static Ship Asking(World w)
    {
        var s = w.Ship("Koparka");
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port != 0, 15));
        s.Flags = 1;
        return s;
    }

    [Fact]
    public void A_ship_base_at_rest_gives_the_consent()
    {
        var w = new World(station: false);
        var s = Asking(w);
        Assert.True(w.Until(() => s.MayGo, 3), w.Panel);
    }

    [Fact]
    public void No_consent_while_the_pilot_steers()
    {
        var w = new World(station: false);
        var s = Asking(w);
        Assert.True(w.Until(() => s.MayGo, 3));
        w.Pit.V["IsUnderControl"] = true;
        w.Pit.V["MoveIndicator"] = new Vector3(0, 0, -1);
        w.Sec(1);
        Assert.False(s.Last.Go, "consent while the pilot flies");
        Assert.Contains("czeka: sterujesz statkiem", w.Panel);
        // In the seat, hands off: it may dock.
        w.Pit.V["MoveIndicator"] = Vector3.Zero;
        Assert.True(w.Until(() => s.MayGo, 3));
        w.Pit.V["RotationIndicator"] = new Vector2(0, 5);
        w.Sec(1);
        Assert.False(s.Last.Go);
        w.Pit.V["RotationIndicator"] = Vector2.Zero;
        w.Pit.V["RollIndicator"] = 1f;
        w.Sec(1);
        Assert.False(s.Last.Go);
    }

    [Fact]
    public void No_consent_without_a_working_cockpit()
    {
        var w = new World(station: false);
        w.Pit.V["IsFunctional"] = false;
        var s = Asking(w);
        w.Sec(5);
        Assert.All(s.Got, a => Assert.False(a.Go));
        Assert.Contains("czeka: brak sprawnego kokpitu", w.Panel);
    }

    [Fact]
    public void No_consent_while_an_AI_block_flies_the_base()
    {
        var w = new World(station: false);
        var ai = w.Base.Add<IMyFlightMovementBlock>("AI lot", "IsAutoPilotEnabled", true, "CurrentWaypoint", new P(typeof(IMyAutopilotWaypoint)).O);
        var s = Asking(w);
        w.Sec(5);
        Assert.All(s.Got, a => Assert.False(a.Go));
        Assert.Contains("czeka: leci blok AI", w.Panel);
        ai.V["IsAutoPilotEnabled"] = false;
        Assert.True(w.Until(() => s.MayGo, 3), w.Panel);
        // The defence block flees: only with a movement block that works.
        var def = w.Base.Add<IMyDefensiveCombatBlock>("AI obrona", "IsFleeing", true);
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.False(s.Last.Go, "consent while the base flees");
        ai.V["Enabled"] = false;
        Assert.True(w.Until(() => s.MayGo, 3), w.Panel);
        Assert.NotNull(def);
    }

    [Fact]
    public void The_station_gives_the_consent_whoever_sits_in_it()
    {
        var w = new World();
        w.Pit.V["IsUnderControl"] = true;
        w.Pit.V["MoveIndicator"] = new Vector3(0, 0, -1);
        w.Pit.V["IsFunctional"] = false;
        var s = Asking(w);
        Assert.True(w.Until(() => s.MayGo, 3), w.Panel);
    }

    [Fact]
    public void The_answer_tells_how_the_port_moves_with_a_base_that_drifts_and_turns()
    {
        var w = new World(station: false);
        w.Base.Vel = new Vector3D(2, 0, 1);
        w.Base.Omega = new Vector3D(0, 0.1, 0);
        var s = Asking(w);
        w.Sec(2);
        var a = s.Last;
        Vector3D face = w.Base.Matrix(w.PortA).Translation + w.Base.Matrix(w.PortA).Forward * 1.25;
        Assert.True(Vector3D.Distance(face, a.Face.Translation) < 1e-6, "the face does not follow the base");
        // Round the centre of mass: the port is 13.75 m to the side of it.
        Vector3D v = w.Base.Vel + w.Base.Omega.Cross(face - w.Base.Pos);
        Assert.True(Vector3D.Distance(v, a.Vel) < 1e-6, "speed of the port " + a.Vel + ", should be " + v);
        Assert.Equal(w.Base.Omega, a.Omega);
    }
}
