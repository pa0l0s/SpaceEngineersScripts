using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Welder drones on DroneChannel: a port of their own that waits for them, and the way out of it.</summary>
public class DronePorts
{
    const string Port = Prog.TestDroneChannel + ".port", Fix = Prog.TestDroneChannel + ".fix";

    static void Meet(World w, params Ship[] ships)
    {
        foreach (var s in ships) if (s.Flags < 0) s.Flags = 0;
        Assert.True(w.Until(() => ships.All(s => s.Last != null && s.Last.Port != 0), 15), "no port for one that asked\n" + w.Panel);
    }

    [Fact]
    public void A_drone_is_answered_on_its_own_channel_and_the_screen_stops_missing_it()
    {
        var w = new World();
        w.Sec(3);
        Assert.Contains("Port drona: nie slysze drona na " + Prog.TestDroneChannel, w.Panel);
        var d = w.Drone("Spawacz");
        Meet(w, d);
        Assert.Equal(Port, d.Last.Tag);
        Assert.Equal(w.Id, d.Last.Base);
        Assert.DoesNotContain("nie slysze drona", w.Panel);
        Assert.Contains("Port dla drona: Port A", w.Panel);
        d.Flags = 1;
        Assert.True(w.Until(() => d.MayGo, 5), w.Panel);
    }

    [Fact]
    public void The_port_of_a_drone_that_is_away_is_kept_for_it()
    {
        var w = new World();
        Ship d = w.Drone("Spawacz"), d2 = w.Drone("Spawacz 2"), s = w.Ship("Koparka");
        Meet(w, d);
        long kept = d.Last.Port;
        // A second drone takes the other port, not the kept one.
        Meet(w, d2);
        Assert.NotEqual(kept, d2.Last.Port);
        // Now both are kept: a ship gets neither, however long it asks.
        s.Flags = 1;
        w.Sec(30);
        Assert.NotEmpty(s.Got);
        Assert.All(s.Got, a => { Assert.Equal(0, a.Port); Assert.False(a.Go); });
        Assert.Equal(kept, d.Last.Port);
        Assert.NotEqual(kept, d2.Last.Port);
    }

    [Fact]
    public void With_one_port_a_ship_gets_none_while_a_drone_is_heard_and_gets_it_after_60_s_of_its_silence()
    {
        var w = new World(ports: 1);
        Ship d = w.Drone("Spawacz"), s = w.Ship("Koparka");
        Meet(w, d);
        s.Flags = 1;
        w.Sec(20);
        Assert.NotNull(s.Last);
        Assert.All(s.Got, a => { Assert.Equal(0, a.Port); Assert.False(a.Go); });
        Assert.Contains("Port A trzymany dla innego drona", w.Panel);
        d.Flags = -1;
        double from = w.Time;
        w.Sec(55);
        Assert.All(s.Got, a => { Assert.Equal(0, a.Port); Assert.False(a.Go); });
        Assert.True(w.Until(() => s.MayGo, 20), "the port of a drone that fell silent stays kept\n" + w.Panel);
        Assert.InRange(w.Time - from, 59, 75);
        Assert.Equal(World.IdOf(w.PortA), s.Last.Port);
    }

    [Fact]
    public void A_second_drone_takes_a_kept_port_only_when_there_is_no_other()
    {
        var w = new World(ports: 1);
        Ship d = w.Drone("Spawacz"), d2 = w.Drone("Spawacz 2");
        Meet(w, d);
        Meet(w, d2);
        Assert.Equal(World.IdOf(w.PortA), d2.Last.Port);

        var w2 = new World();
        Ship e = w2.Drone("Spawacz"), e2 = w2.Drone("Spawacz 2");
        Meet(w2, e);
        Meet(w2, e2);
        Assert.NotEqual(e.Last.Port, e2.Last.Port);
    }

    [Fact]
    public void A_drone_gets_no_port_whose_way_out_is_blocked()
    {
        var w = new World();
        // Three blocks out from Port A, right on its axis.
        w.Base.Armour.Add(new Vector3I(8, 0, 0));
        var d = w.Drone("Spawacz");
        Meet(w, d);
        Assert.Equal(World.IdOf(w.PortB), d.Last.Port);
        Assert.True(d.Last.Blocked.Y < 0);
    }

    [Fact]
    public void With_only_a_blocked_port_the_drone_gets_none_and_the_screen_says_where_it_is_blocked()
    {
        var w = new World(ports: 1);
        w.Base.Armour.Add(new Vector3I(8, 0, 0));
        var d = w.Drone("Spawacz");
        d.Flags = 1;
        w.Sec(15);
        Assert.NotNull(d.Last);
        Assert.All(d.Got, a => { Assert.Equal(0, a.Port); Assert.False(a.Go); });
        Assert.Contains("Port A ma zasloniety wylot", w.Panel);
        // The block is gone: the port is found again by itself.
        w.Base.Armour.Clear();
        Assert.True(w.Until(() => d.MayGo, 20), w.Panel);
    }

    [Fact]
    public void A_drone_is_told_where_its_own_port_got_blocked()
    {
        var w = new World(ports: 1);
        var d = w.Drone("Spawacz");
        Meet(w, d);
        d.Flags = 1;
        Assert.True(w.Until(() => d.MayGo, 5));
        Assert.True(d.Last.Blocked.Y < 0);
        w.Base.Armour.Add(new Vector3I(8, 0, 0));
        Assert.True(w.Until(() => d.Last.Blocked.Y >= 0, 6), "the blocked way out is not told within two checks\n" + w.Panel);
        // The block fills 5 m to 7.5 m from the face of the port.
        Assert.InRange(d.Last.Blocked.X, 2.5, 5);
        Assert.InRange(d.Last.Blocked.Y, 7.5, 10);
        Assert.Contains("WYLOT ZASLONIETY", w.Panel);
        Assert.Equal(World.IdOf(w.PortA), d.Last.Port);
    }

    [Fact]
    public void A_ship_is_not_checked_for_its_way_out_as_long_as_the_setting_is_off()
    {
        Assert.False(Prog.TestClearance, "DockCheckClearance is on: this test is about the setting off");
        var w = new World(ports: 1);
        w.Base.Armour.Add(new Vector3I(8, 0, 0));
        var s = w.Ship("Koparka");
        Meet(w, s);
        s.Flags = 1;
        Assert.True(w.Until(() => s.MayGo, 5), w.Panel);
        Assert.True(s.Last.Blocked.Y < 0);
    }

    [Fact]
    public void A_drone_that_repairs_the_base_holds_the_turn_and_after_3_min_makes_way_for_a_ship()
    {
        var w = new World();
        Ship d = w.Drone("Spawacz"), s = w.Ship("Koparka");
        Meet(w, d, s);
        d.Flags = 16;
        Assert.True(w.Until(() => d.MayGo, 5), w.Panel);
        Assert.Contains("naprawia statek", w.Panel);
        s.Flags = 1;
        w.Sec(Prog.TestRepairWaitSec - 10);
        Assert.True(d.MayGo, "the drone lost its turn");
        Assert.All(s.Got, a => Assert.False(a.Go));
        Assert.Contains("inny statek dokuje", w.Panel);
        Assert.Equal("", Frame(w)[4]);
        // The frame for the drone now says why it must go: the real drone then leaves.
        w.Sec(15);
        Assert.Equal("przepuszczam statek do portu", Frame(w)[4]);
        d.Flags = 0;
        Assert.True(w.Until(() => s.MayGo, 10), "the ship did not get its turn\n" + w.Panel);
    }

    /// <summary>The fields of the last frame that the base sent to the welder drones.</summary>
    internal static string[] Frame(World w)
    {
        var all = w.Out(Fix);
        Assert.NotEmpty(all);
        return ((MyTuple<MatrixD, string>)all[all.Count - 1].Data).Item2.Split('|');
    }
}

/// <summary>What the script tells the ship script of its own grid on PaoloShip.hold, and how it finds new blocks.</summary>
public class HoldAndRefresh
{
    static List<Sent> Hold(World w, bool what) { return w.Out(Prog.TestHoldChannel).Where(m => m.Data is bool && (bool)m.Data == what).ToList(); }

    static Ship Known(World w, bool drone = false)
    {
        var s = drone ? w.Drone("Spawacz") : w.Ship("Koparka");
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port != 0, 15));
        return s;
    }

    [Fact]
    public void Nothing_is_said_while_nobody_docks()
    {
        var w = new World();
        var s = Known(w);
        w.Sec(60);
        Assert.Empty(w.Out(Prog.TestHoldChannel));
        Assert.NotNull(s);
    }

    [Theory]
    [InlineData(1, false)]      // wants to dock
    [InlineData(2, false)]      // is in the lane
    [InlineData(3, false)]
    [InlineData(16, true)]      // a drone repairs this ship
    public void While_somebody_docks_the_ship_is_told_every_second_not_to_turn(int flags, bool drone)
    {
        var w = new World();
        var s = Known(w, drone);
        var guest = w.Ship("Gosc");
        w.Dock(guest, w.PortB);
        s.Flags = flags;
        w.Sec(2);
        double from = w.Time;
        w.Sec(30);
        var said = Hold(w, true).Where(m => m.Time > from).ToList();
        Assert.InRange(said.Count, 25, 31);
        for (int i = 1; i < said.Count; i++) Assert.True(said[i].Time - said[i - 1].Time < 1.2, "a gap of " + (said[i].Time - said[i - 1].Time) + " s");
        // Only the programmable blocks of this ship hear it: no radio.
        Assert.All(w.Out(Prog.TestHoldChannel), m => { Assert.Equal(TransmissionDistance.CurrentConstruct, m.Distance); Assert.Equal(0, m.To); Assert.Empty(m.Heard); });
        // 5 s after its last word the ship is free again. The ship script holds for 3 s more.
        s.Flags = -1;
        w.Sec(6);
        from = w.Time;
        w.Sec(20);
        Assert.DoesNotContain(Hold(w, true), m => m.Time > from);
    }

    [Fact]
    public void A_ship_that_asks_but_has_no_port_holds_nothing_up()
    {
        var w = new World(ports: 1);
        w.PortA.V["Enabled"] = false;
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(30);
        Assert.NotEmpty(s.Got);
        Assert.Empty(Hold(w, true));
    }

    [Fact]
    public void A_new_block_is_told_once_after_the_next_look_and_not_at_the_start()
    {
        var w = new World();
        w.Sec(2 * Prog.TestRefreshSec + 5);
        Assert.Empty(w.Out(Prog.TestHoldChannel));
        w.Base.Add<IMyBatteryBlock>("Bateria nowa");
        w.Sec(Prog.TestRefreshSec + 2);
        var said = Hold(w, false);
        Assert.Single(said);
        Assert.Equal(TransmissionDistance.CurrentConstruct, said[0].Distance);
        w.Sec(3 * Prog.TestRefreshSec);
        Assert.Single(Hold(w, false));
    }

    [Fact]
    public void A_block_built_in_the_place_of_a_lost_one_counts_as_new()
    {
        var w = new World();
        P old = w.Base.Add<IMyBatteryBlock>("Bateria"), second = w.Base.Add<IMyBatteryBlock>("Bateria 2");
        w.Sec(5);
        w.Destroy(old);
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.Empty(Hold(w, false));           // a lost block alone is nothing new
        // Lost and built again between two looks: as many blocks as before, but one of them is new.
        w.Destroy(second);
        w.Base.Add<IMyBatteryBlock>("Bateria 2");
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.Single(Hold(w, false));
    }

    [Fact]
    public void A_ship_that_docks_is_no_new_block_of_the_base()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Hull.Add<IMyBatteryBlock>("Bateria koparki");
        w.Sec(5);
        w.Dock(s, w.PortA);
        w.Sec(2 * Prog.TestRefreshSec);
        Assert.Empty(Hold(w, false));
    }

    [Fact]
    public void The_argument_refresh_looks_for_blocks_at_once()
    {
        var w = new World(ports: 0);
        var s = w.Ship("Koparka");
        s.Flags = 0;
        w.Sec(3);
        var port = w.Base.Connector("Port nowy", new Vector3I(5, 0, 0), Base6Directions.Direction.Right);
        w.Tick(" Refresh ");
        Assert.Single(Hold(w, false));
        Assert.True(w.Until(() => s.Last != null && s.Last.Port == World.IdOf(port), 12), w.Panel);
    }

    [Fact]
    public void A_connector_built_later_is_found_without_a_recompile()
    {
        var w = new World(ports: 0);
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(10);
        Assert.All(s.Got, a => Assert.Equal(0, a.Port));
        var port = w.Base.Connector("Port nowy", new Vector3I(5, 0, 0), Base6Directions.Direction.Right);
        Assert.True(w.Until(() => s.MayGo, Prog.TestRefreshSec + 15), w.Panel);
        Assert.Equal(World.IdOf(port), s.Last.Port);
    }

    [Fact]
    public void A_connector_that_is_gone_is_not_named_any_more()
    {
        var w = new World();
        var s = Known(w);
        Assert.Equal(World.IdOf(w.PortA), s.Last.Port);
        w.Destroy(w.PortA);
        Assert.True(w.Until(() => s.Last.Port == World.IdOf(w.PortB), Prog.TestRefreshSec + 15), w.Panel);
    }
}

/// <summary>The radio antenna, the screen of the programmable block, and the warnings of defence drones.</summary>
public class RadioScreenAndLostDrones
{
    [Fact]
    public void The_antenna_is_switched_on_and_reaches_the_drone()
    {
        var w = new World();
        w.Antenna.V["Enabled"] = false;
        w.Tick();
        Assert.True(w.Antenna.Get<bool>("Enabled"));
        Assert.True(w.Antenna.Get<bool>("EnableBroadcasting"));
        Assert.Equal((float)Prog.TestRange, w.Antenna.Get<float>("Radius"));
        // Switched off by hand: on again with the next look for blocks.
        w.Antenna.V["Enabled"] = false;
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.True(w.Antenna.Get<bool>("Enabled"));
    }

    [Fact]
    public void A_longer_range_stays_and_an_antenna_with_Ignore_is_left_alone()
    {
        var w = new World();
        w.Antenna.V["Radius"] = 30000f;
        var own = w.Base.Add<IMyRadioAntenna>("Antena gracza " + Prog.TestIgnore, "Radius", 100f, "Enabled", false, "EnableBroadcasting", false);
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.Equal(30000f, w.Antenna.Get<float>("Radius"));
        Assert.Empty(own.Log);
    }

    [Fact]
    public void The_screen_of_its_own_block_is_written_only_when_the_text_changes()
    {
        var w = new World();
        w.Sec(60);
        Assert.StartsWith("KONTROLA LOTOW", w.Panel);
        Assert.Equal(1, w.PanelWrites);
        Assert.Contains("Runtime ", w.Echo);
        Assert.Contains(w.Panel, w.Echo);
        var s = w.Ship("Koparka");
        s.Flags = 0;
        w.Sec(5);
        Assert.Contains("Port dla statek: Port A", w.Panel);
        Assert.True(w.PanelWrites > 1);
    }

    [Fact]
    public void No_other_programmable_block_is_touched()
    {
        var w = new World();
        var other = w.Base.Add<IMyProgrammableBlock>("PB StartShip", "SurfaceCount", 2);
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(Prog.TestRefreshSec + 5);
        Assert.Empty(other.Log);
        Assert.Equal(0, other.Count("GetSurface"));
        Assert.Equal(0, other.Count("TryRun"));
    }

    static readonly Vector3D Far = new Vector3D(0, 0, 1234);

    static void Lost(World w, long drone, string name, string why, Vector3D? at = null)
    {
        w.Say(drone, Prog.TestLostChannel, new MyTuple<string, Vector3D, string>(name, at ?? w.Base.Matrix(w.Pb).Translation + Far, why));
    }

    [Fact]
    public void A_warning_of_a_defence_drone_is_shown_with_its_reason_distance_and_age()
    {
        var w = new World();
        w.Tick();
        Lost(w, 7001, "Obronca 1", "brak paliwa");
        w.Sec(1);
        Assert.Contains("Dron Obronca 1: brak paliwa, 1234 m, ", w.Panel);
        Assert.Contains(" s temu", w.Panel);
        w.Sec(125);
        Assert.Contains("Dron Obronca 1: brak paliwa, 1234 m, 2 min temu", w.Panel);
        // Nothing goes back to the drone.
        Assert.DoesNotContain(w.Sent, m => m.To == 7001 || m.Tag == Prog.TestLostChannel);
    }

    static void At(World w, double time) { while (w.Time < time - 1e-9) w.Tick(); }

    [Fact]
    public void The_second_word_of_the_same_drone_counts_once_within_the_time_from_its_first_word()
    {
        var w = new World();
        w.Tick();
        double t0 = w.Time, same = Prog.TestLostSameSec;
        // One more drone than the screen keeps, all at once: the first one is pushed off the screen.
        int n = Prog.TestLostKeep + 1;
        for (int i = 1; i <= n; i++) { Lost(w, 7000 + i, "Obronca " + i, "trafiony"); w.Tick(); }
        w.Sec(1);
        Assert.Equal(Prog.TestLostKeep, Lines(w).Count);
        Assert.DoesNotContain(Lines(w), l => l.StartsWith("Dron Obronca 1:"));
        // Its second word, and a third and a fourth: nothing, though it is not on the screen any more.
        foreach (double t in new[] { 0.4 * same, 0.8 * same, same - 0.5 })
        {
            At(w, t0 + t);
            Lost(w, 7001, "Obronca 1", "trafiony");
            w.Sec(0.4);
            Assert.DoesNotContain(Lines(w), l => l.StartsWith("Dron Obronca 1:"));
        }
        // The time runs from the first word, the later ones do not put it off: right after it the drone counts again.
        At(w, t0 + same + 0.5);
        Lost(w, 7001, "Obronca 1", "wrog blisko");
        w.Sec(0.5);
        Assert.StartsWith("Dron Obronca 1: wrog blisko", Lines(w)[0]);
        Assert.Equal(Prog.TestLostKeep, Lines(w).Count);
        // After a silence nothing of the senders is remembered.
        Assert.True(w.Prog.TestLostSeen > 0);
        w.Sec(same + 1);
        Assert.Equal(0, w.Prog.TestLostSeen);
        Assert.Equal(Prog.TestLostKeep, Lines(w).Count);
    }

    static List<string> Lines(World w) { return w.Panel.Split('\n').Where(l => l.StartsWith("Dron ")).ToList(); }

    [Fact]
    public void The_newest_warnings_are_shown_first_and_only_the_last_ones_are_kept()
    {
        var w = new World();
        w.Tick();
        int n = Prog.TestLostKeep + 2;
        for (int i = 1; i <= n; i++) { Lost(w, 7000 + i, "Obronca " + i, "trafiony"); w.Sec(2); }
        var lines = Lines(w);
        Assert.Equal(Prog.TestLostKeep, lines.Count);
        for (int i = 0; i < lines.Count; i++) Assert.StartsWith("Dron Obronca " + (n - i) + ":", lines[i]);
        // Two drones in the same step: both are kept.
        var w2 = new World();
        w2.Tick();
        Lost(w2, 7001, "Obronca 1", "trafiony");
        Lost(w2, 7002, "Obronca 2", "trafiony");
        w2.Sec(1);
        Assert.Equal(2, Lines(w2).Count);
    }

    [Fact]
    public void A_warning_leaves_the_screen_after_its_time()
    {
        var w = new World();
        w.Tick();
        Lost(w, 7001, "Obronca 1", "brak paliwa");
        w.Sec(Prog.TestLostShowSec - 30);
        Assert.Single(Lines(w));
        w.Sec(60);
        Assert.Empty(Lines(w));
    }

    [Fact]
    public void Long_or_broken_words_do_not_break_the_screen()
    {
        var w = new World();
        w.Tick();
        w.Say(7001, Prog.TestLostChannel, "bum");
        w.Say(7001, Prog.TestLostChannel, new MyTuple<string, Vector3D>("Obronca", Vector3D.Zero));
        Lost(w, 7002, null, null);
        Lost(w, 7003, new string('N', 80) + "\nX", new string('W', 200));
        w.Sec(1);
        var lines = Lines(w);
        Assert.Equal(2, lines.Count);
        Assert.StartsWith("Dron " + new string('N', 24) + ": " + new string('W', 60) + ", ", lines[0]);
        Assert.StartsWith("Dron : , ", lines[1]);
    }
}
