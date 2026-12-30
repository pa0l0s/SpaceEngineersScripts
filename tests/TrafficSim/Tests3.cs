using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.GUI.TextPanel;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The screen of the ports on a panel with [SEAI] DOK in its name (src/Modules/DockLcd.cs).</summary>
public class PortScreen
{
    static P Panel(World w, string name = "LCD " + Prog.TestLcdTag) { return w.Base.Add<IMyTextPanel>(name); }

    // The three counts in the head: docked, coming, waiting. They stand right of the middle, above the first row.
    static int[] Counts(P panel)
    {
        return panel.Get<List<MySprite>>("Sprites").Where(x => x.Type == SpriteType.TEXT && x.Position.Value.X > 256 && x.Position.Value.Y < 40)
            .OrderBy(x => x.Position.Value.X).Select(x => int.Parse(x.Data)).ToArray();
    }

    // One row a ship: the age of its last word stands at the right end of it.
    static int Rows(P panel)
    {
        return panel.Get<List<MySprite>>("Sprites").Count(x => x.Type == SpriteType.TEXT && x.Data.StartsWith("RX ") && x.Alignment == TextAlignment.RIGHT);
    }

    static Ship Known(World w, string name)
    {
        var s = w.Ship(name);
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port != 0, 15));
        return s;
    }

    [Fact]
    public void An_empty_base_shows_the_head_and_that_it_waits()
    {
        var w = new World();
        var lcd = Panel(w);
        w.Sec(2);
        var t = World.Texts(lcd);
        Assert.Contains("KONTROLA DOKOW", t);
        Assert.Contains("MATKA / " + Prog.TestDockChannel, t);
        Assert.Contains("OCZEKIWANIE NA STATKI", t);
        Assert.Equal(new[] { 0, 0, 0 }, Counts(lcd));
        Assert.Equal(0, Rows(lcd));
        Assert.Equal(ContentType.SCRIPT, lcd.Get<ContentType>("ContentType"));
    }

    [Fact]
    public void Only_a_working_panel_with_the_tag_on_this_grid_is_drawn()
    {
        var w = new World();
        P tagged = Panel(w), lower = Panel(w, "ekran [seai] dok"), plain = Panel(w, "LCD"), ignored = Panel(w, "LCD " + Prog.TestLcdTag + " " + Prog.TestIgnore), off = Panel(w);
        off.V["Enabled"] = false;
        var guest = w.Ship("Koparka");
        var foreign = guest.Hull.Add<IMyTextPanel>("LCD " + Prog.TestLcdTag);
        w.Dock(guest, w.PortA);
        w.Sec(15);
        Assert.True(tagged.Get<int>("Frames") > 0);
        Assert.True(lower.Get<int>("Frames") > 0);
        foreach (var p in new[] { plain, ignored, off, foreign })
        {
            Assert.Equal(0, p.Get<int>("Frames"));
            Assert.Empty(p.Log);
        }
        // Once a second, not in every run.
        int n = tagged.Get<int>("Frames");
        w.Sec(10);
        Assert.InRange(tagged.Get<int>("Frames") - n, 9, 11);
    }

    [Fact]
    public void A_panel_built_later_is_found_within_10_s()
    {
        var w = new World();
        w.Sec(5);
        var lcd = Panel(w);
        Assert.True(w.Until(() => lcd.Get<int>("Frames") > 0, 11));
    }

    [Fact]
    public void A_panel_that_loses_the_tag_or_gets_Ignore_is_left_alone_at_once()
    {
        var w = new World();
        P renamed = Panel(w), kept = Panel(w), ignored = Panel(w);
        w.Sec(3);
        Assert.All(new[] { renamed, kept, ignored }, p => Assert.True(p.Get<int>("Frames") > 0));
        // The script looks for panels every 10 s; the names changed between two looks.
        renamed.V["CustomName"] = "LCD produkcja";
        ignored.V["CustomName"] = "LCD " + Prog.TestLcdTag + " " + Prog.TestIgnore;
        renamed.Log.Clear(); ignored.Log.Clear();
        int a = renamed.Get<int>("Frames"), b = ignored.Get<int>("Frames"), c = kept.Get<int>("Frames");
        w.Sec(2);
        Assert.Equal(a, renamed.Get<int>("Frames"));
        Assert.Equal(b, ignored.Get<int>("Frames"));
        Assert.Empty(renamed.Log);
        Assert.Empty(ignored.Log);
        Assert.True(kept.Get<int>("Frames") > c);
    }

    [Fact]
    public void The_rows_and_the_counts_follow_what_the_ships_do()
    {
        var w = new World();
        var lcd = Panel(w);
        Ship a = Known(w, "Koparka"), b = Known(w, "Cysterna"), c = w.Ship("Holownik");
        w.Sec(2);
        // Two that only talk: rows, but none of the counts.
        Assert.Equal(2, Rows(lcd));
        Assert.Equal(new[] { 0, 0, 0 }, Counts(lcd));
        Assert.Equal(2, World.Texts(lcd).Count(x => x == "LACZNOSC / POZYCJA"));
        // One comes, the other waits for its turn.
        a.Flags = 1;
        Assert.True(w.Until(() => a.MayGo, 3));
        b.Flags = 1;
        w.Sec(8);
        Assert.Equal(new[] { 0, 1, 1 }, Counts(lcd));
        var t = World.Texts(lcd);
        Assert.Contains("ZGODA NA PODEJSCIE", t);
        Assert.Contains("CZEKA NA ZGODE", t);
        Assert.Contains(t, x => x.Contains("inny statek dokuje"));
        a.Flags = 3;
        w.Sec(2);
        Assert.Contains("MANEWR W KORYTARZU", World.Texts(lcd));
        // It stands in the port; a third one stands in the other without a word.
        w.Dock(a, w.PortA);
        a.Flags = 0;
        w.Dock(c, w.PortB);
        w.Sec(3);
        t = World.Texts(lcd);
        Assert.Equal(2, t.Count(x => x == "ZADOKOWANY"));
        Assert.Contains(t, x => x.StartsWith("Koparka #"));
        Assert.Contains(t, x => x.StartsWith("Holownik #"));
        Assert.Contains("Port A", t);
        Assert.Equal(2, Counts(lcd)[0]);
        Assert.Contains(t, x => x.StartsWith("NIEPOLACZONE 0"));
        w.Undock(c);
        w.Sec(2);
        Assert.Equal(1, Counts(lcd)[0]);
        Assert.Contains(World.Texts(lcd), x => x.Contains("ODLACZONY / Holownik"));
    }

    [Fact]
    public void A_ship_that_fell_silent_is_shown_as_such_and_counts_nowhere()
    {
        var w = new World();
        var lcd = Panel(w);
        var a = Known(w, "Koparka");
        a.Flags = 1;
        Assert.True(w.Until(() => a.MayGo, 3));
        a.Flags = -1;
        w.Sec(8);
        Assert.Contains("BRAK SYGNALU", World.Texts(lcd));
        Assert.Equal(new[] { 0, 0, 0 }, Counts(lcd));
    }

    [Fact]
    public void A_ship_out_of_reach_of_the_answers_is_shown_as_such()
    {
        var w = new World();
        var lcd = Panel(w);
        var a = Known(w, "Koparka");
        // Its antenna reaches further than the one of the base.
        a.Hull.Pos = new Vector3D(w.Range() + 500, 0, 0);
        a.Flags = 1;
        w.Sec(5);
        var t = World.Texts(lcd);
        Assert.Contains("TX: BRAK ZASIEGU", t);
        Assert.Contains(t, x => x.Contains("BLAD ") && !x.Contains("BLAD 0"));
    }

    [Fact]
    public void One_page_holds_all_the_rows_it_has_room_for_and_more_ships_turn_the_pages()
    {
        var w = new World();
        var lcd = Panel(w);
        int rows = Prog.TestRows;
        var ships = Enumerable.Range(1, rows).Select(i => w.Ship("Statek " + i)).ToList();
        foreach (var s in ships) s.Flags = 0;
        w.Sec(20);
        Assert.Equal(rows, Rows(lcd));
        Assert.DoesNotContain(World.Texts(lcd), x => x.Contains("STR "));
        // Every row has its name, its state and the age of its last word, and no two rows share a line.
        var names = lcd.Get<List<MySprite>>("Sprites").Where(x => x.Type == SpriteType.TEXT && x.Data.StartsWith("STATEK #")).ToList();
        Assert.Equal(rows, names.Select(x => x.Position.Value.Y).Distinct().Count());
        Assert.True(names.Max(x => x.Position.Value.Y) < 512 * 0.84, "a row runs into the foot of the screen");
        // One more: two pages, shown in turn, and no ship is missing.
        var extra = w.Ship("Statek dodatkowy");
        extra.Flags = 0;
        w.Sec(3);
        var seen = new HashSet<string>();
        var shown = new HashSet<int>();
        for (int i = 0; i < 20 * 6; i++)
        {
            w.Tick();
            shown.Add(Rows(lcd));
            foreach (var x in World.Texts(lcd)) if (x.StartsWith("STATEK #")) seen.Add(x);
            Assert.Contains(World.Texts(lcd), x => x.Contains("STR 1/2") || x.Contains("STR 2/2"));
        }
        Assert.Equal(rows + 1, seen.Count);
        Assert.Equal(new[] { 1, rows }, shown.OrderBy(x => x).ToArray());
    }
}

/// <summary>The call for a welder drone when a block of the base is damaged (Service.cs, NetHelp.cs), as far as this script wires it up.</summary>
public class Repairs
{
    const string Net = Prog.TestNetChannel;

    static List<MyTuple<long, long, string, string>> Said(World w, string kind)
    {
        return w.Out(Net).Where(m => m.Data is MyTuple<long, long, string, string>).Select(m => (MyTuple<long, long, string, string>)m.Data).Where(d => d.Item3 == kind).ToList();
    }

    static List<Sent> Calls(World w)
    {
        return w.Out(Net).Where(m => m.Data is MyTuple<long, long, string, string> && ((MyTuple<long, long, string, string>)m.Data).Item3 == "NAPRAWA").ToList();
    }

    static int Takes(Ship d) { return d.Inbox.Count(m => m.Tag == Net && ((MyTuple<long, long, string, string>)m.Data).Item3 == "BIERZ"); }

    // A drone on duty answers a call that it heard.
    static void Offer(World w, Ship d, Sent call, double far)
    {
        Assert.Contains(d, call.Heard);
        w.Tell(d, Net, new MyTuple<long, long, string, string>(d.Pb, w.Id, "MOGE", "daleko=" + far + ";wlasciciel=1;gotowy=1"));
    }

    [Fact]
    public void A_whole_base_calls_nobody()
    {
        if (!Prog.TestRepairAsk) return;        // the build without repairs (run.sh): nothing of this class applies
        var w = new World();
        w.Sec(120);
        Assert.Empty(Said(w, "NAPRAWA"));
        Assert.DoesNotContain("Naprawa", w.Panel);
        // The frame for the drones goes out all the same: they see that the base is there and has nothing to do.
        var f = DronePorts.Frame(w);
        Assert.Equal("W1", f[0]);
        Assert.Equal("0", f[1]);
        Assert.Equal(w.Id.ToString(), f[10]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_damaged_block_brings_the_call_and_the_nearest_drone_that_answers_gets_the_job(bool nearAnswersFirst)
    {
        if (!Prog.TestRepairAsk) return;
        var w = new World();
        var bat = w.Base.Add<IMyBatteryBlock>("Bateria 1", "Position", new Vector3I(0, -4, 0));
        Ship far = w.Drone("Spawacz daleki", new Vector3D(0, 900, 0)), near = w.Drone("Spawacz bliski", new Vector3D(0, 200, 0)), deaf = w.Drone("Spawacz poza zasiegiem");
        w.Sec(5);
        deaf.Hull.Pos = new Vector3D(0, w.Range() + 500, 0);
        w.Hurt(bat, 0.5);
        Assert.True(w.Until(() => Calls(w).Count > 0, Prog.TestRepairScanSec + 25), "no call\n" + w.Panel);
        // To everybody, by radio: whoever is in range hears it.
        var call = Calls(w)[0];
        var d = (MyTuple<long, long, string, string>)call.Data;
        Assert.Equal(0, call.To);
        Assert.Equal(TransmissionDistance.AntennaRelay, call.Distance);
        Assert.Equal(w.Id, d.Item1);
        Assert.Equal(0, d.Item2);
        Assert.Contains("bloki=1;", d.Item4);
        Assert.Contains(near, call.Heard);
        Assert.DoesNotContain(deaf, call.Heard);
        Assert.Contains("Naprawa: do zespawania 1", w.Panel);
        Assert.Contains("Bateria 1, czeka na drona", w.Panel);
        // Nobody answered: the call comes again. Two drones answer this one, one run apart.
        int n = Calls(w).Count;
        Assert.True(w.Until(() => Calls(w).Count > n, Prog.TestHelpEvery + 2), "the call is not repeated");
        call = Calls(w)[n];
        if (nearAnswersFirst) { Offer(w, near, call, 200); w.Tick(); Offer(w, far, call, 900); }
        else { Offer(w, far, call, 900); w.Tick(); Offer(w, near, call, 200); }
        // The base waits for the answers before it takes one.
        while (w.Time < call.Time + Prog.TestHelpChoose - 0.4)
        {
            w.Tick();
            Assert.Equal(0, Takes(near) + Takes(far));
        }
        Assert.True(w.Until(() => Takes(near) > 0, 2), "the nearer drone was not taken\n" + w.Panel);
        Assert.Equal(0, Takes(far));
        w.Tell(near, Net, new MyTuple<long, long, string, string>(near.Pb, w.Id, "LECE", ""));
        w.Sec(3);
        Assert.Equal(0, Takes(far));
        Assert.Contains("Bateria 1, dron w drodze", w.Panel);
        // The frame names the drone, the block and the cell to weld.
        var f = DronePorts.Frame(w);
        Assert.Equal(near.Pb.ToString(), f[9]);
        Assert.StartsWith((World.IdOf(bat) & 0x7fffffff) + ";", f[7]);
        Assert.Contains(";Bateria 1;", f[7]);
        // Welded up: the drone is sent home, the call ends.
        w.Hurt(bat, 1);
        Func<bool> home = () => near.Inbox.Any(m => m.Tag == Net && ((MyTuple<long, long, string, string>)m.Data).Item3 == "KONIEC");
        Assert.True(w.Until(home, Prog.TestHelpWake + Prog.TestRepairScanSec + 30), "the drone was not sent home\n" + w.Panel);
        Assert.DoesNotContain("Naprawa", w.Panel);
        n = Calls(w).Count;
        w.Sec(3 * Prog.TestHelpEvery);
        Assert.Equal(n, Calls(w).Count);
    }

    [Fact]
    public void A_damaged_block_with_Ignore_in_its_name_brings_no_call()
    {
        var w = new World();
        var bat = w.Base.Add<IMyBatteryBlock>("Bateria " + Prog.TestIgnore, "Position", new Vector3I(0, -4, 0));
        w.Hurt(bat, 0.5);
        w.Sec(90);
        Assert.Empty(Said(w, "NAPRAWA"));
        // The same block without the word in its name is called for: the test above would pass for any other reason too.
        bat.V["CustomName"] = "Bateria";
        Assert.Equal(Prog.TestRepairAsk, w.Until(() => Said(w, "NAPRAWA").Count > 0, Prog.TestRepairScanSec + 25));
    }

    // A docked large ship with a damaged battery at its far side.
    static Ship Hurt(World w, out P bat)
    {
        var s = w.Ship("Koparka");
        bat = s.Hull.Add<IMyBatteryBlock>("Bateria koparki", "Position", new Vector3I(0, 0, 3));
        w.Hurt(bat, 0.5);
        w.Dock(s, w.PortA);
        return s;
    }

    static string[] Frame(World w) { return ((MyTuple<MatrixD, string>)w.Out(Prog.TestDroneChannel + ".fix").Last().Data).Item2.Split('|'); }

    static void Offer(World w, Ship d, bool docked) { w.Tell(d, Net, new MyTuple<long, long, string, string>(d.Pb, w.Id, "MOGE", "daleko=50;wlasciciel=1;gotowy=1" + (docked ? ";port=1" : ""))); }

    [Fact]
    public void A_damaged_block_of_a_docked_ship_goes_to_a_drone_that_can_do_it()
    {
        if (!Prog.TestRepairAsk) return;
        var w = new World();
        P bat;
        var s = Hurt(w, out bat);
        var d = w.Drone("Spawacz");
        Assert.True(w.Until(() => Calls(w).Count > 0, 40), "no call\n" + w.Panel);
        // An older script does not know that the grid of the frames may change: it does not get the job.
        for (int i = 0; i < 6; i++) { Offer(w, d, false); w.Sec(5); }
        Assert.Equal(0, Takes(d));
        Assert.Contains("nowym skryptem", w.Panel);
        Assert.True(w.Until(() => { Offer(w, d, true); return Takes(d) > 0; }, 60), "not taken\n" + w.Panel);
        w.Sec(3);
        var f = Frame(w);
        Assert.Equal(World.IdOf(s.Hull.Grid).ToString(), f[12]);
        Assert.Contains("Koparka", f[7]);
        // It leaves: its block is no job any more, and the frame speaks of the base again.
        w.Undock(s);
        w.Sec(5);
        Assert.Equal(World.IdOf(w.Base.Grid).ToString(), Frame(w)[12]);
        Assert.DoesNotContain("Koparka", Frame(w)[7]);
    }

    [Fact]
    public void Ignore_in_the_name_of_its_connector_keeps_a_docked_ship_out()
    {
        var w = new World();
        P bat;
        var s = Hurt(w, out bat);
        s.Con.V["CustomName"] = "Connector " + Prog.TestIgnore;
        w.Sec(90);
        Assert.Empty(Said(w, "NAPRAWA"));
    }

    [Fact]
    public void A_docked_ship_with_a_drone_of_its_own_is_left_alone()
    {
        if (!Prog.TestRepairAsk) return;
        var w = new World();
        P bat;
        var s = Hurt(w, out bat);
        w.Undock(s);
        var pb = s.Hull.Add<IMyProgrammableBlock>("PB koparki");
        long id = World.IdOf(pb);
        // Its calls say that it has one (ma=1): the base asks for nobody.
        for (int i = 0; i < 12; i++) { if (i == 1) w.Dock(s, w.PortA); w.Say(id, Net, new MyTuple<long, long, string, string>(id, 0, "NAPRAWA", "poz=0,0,0;promien=20;bloki=1;dla=0" + (i > 0 ? ";ma=1" : ""))); w.Sec(10); }
        Assert.Empty(Said(w, "NAPRAWA"));
        // It calls no more and is still damaged: now it is the business of the base.
        Assert.True(w.Until(() => Calls(w).Count > 0, 120), "no call\n" + w.Panel);
    }

    [Fact]
    public void A_block_of_the_base_comes_before_one_of_a_docked_ship()
    {
        if (!Prog.TestRepairAsk) return;
        var w = new World();
        P bat;
        Hurt(w, out bat);
        w.Hurt(w.Base.Add<IMyCargoContainer>("Skrzynia bazy", "Position", new Vector3I(0, -4, 0)), 0.9);
        w.Sec(5);
        Assert.True(w.Until(() => Frame(w)[7].Contains("Skrzynia bazy"), 60), w.Panel);
        Assert.Equal(World.IdOf(w.Base.Grid).ToString(), Frame(w)[12]);
    }
}

/// <summary>The base end of the laser link (LaserLink.cs), as far as this script wires it up: it hears the scout, answers it and passes an enemy on to the drones.</summary>
public class LaserBaseEnd
{
    const string Net = Prog.TestNetChannel;

    static World WithLasers()
    {
        var w = new World();
        w.Base.Add<IMyLaserAntenna>("Laser gora", "Position", new Vector3I(0, 8, 0));
        w.Base.Add<IMyLaserAntenna>("Laser dol", "Position", new Vector3I(0, -8, 0));
        return w;
    }

    static List<string> Laser(Ship s)
    {
        return s.Inbox.Where(m => m.Tag == Net && ((MyTuple<long, long, string, string>)m.Data).Item3 == "LASER").Select(m => ((MyTuple<long, long, string, string>)m.Data).Item4).ToList();
    }

    static void Hello(World w, Ship s)
    {
        w.Say(s, Net, new MyTuple<long, long, string, string>(s.Pb, 0, "LASER", "n=2;on=0;v=0,0,0;p0=3000,10,0;p1=3000,-10,0;"));
    }

    [Fact]
    public void Without_laser_antennas_the_base_shows_nothing_of_the_laser_and_answers_no_scout()
    {
        var w = new World();
        var s = w.Ship("Skaut");
        w.Sec(2);
        Hello(w, s);
        w.Sec(5);
        Assert.DoesNotContain("LASER", w.Panel);
        Assert.Empty(s.Inbox);
    }

    [Fact]
    public void A_base_with_laser_antennas_waits_and_answers_the_scout_that_calls_with_where_its_antennas_are()
    {
        var w = WithLasers();
        var s = w.Ship("Skaut");
        w.Sec(2);
        Assert.Contains("LASER baza: wolna, czekam na statek", w.Panel);
        Assert.Empty(w.Out(Net).Where(m => m.Data is MyTuple<long, long, string, string> && ((MyTuple<long, long, string, string>)m.Data).Item3 == "LASER"));
        Hello(w, s);
        Assert.True(w.Until(() => Laser(s).Count > 0, 5), "no answer to the scout\n" + w.Panel);
        Assert.StartsWith("n=2;", Laser(s)[0]);
        Assert.Contains("p0=0,20,0;", Laser(s)[0]);
        Assert.Contains("p1=0,-20,0;", Laser(s)[0]);
        Assert.Contains("dystans 3.0 km", w.Panel);
        // One scout at a time.
        var other = w.Ship("Skaut 2");
        Hello(w, other);
        w.Sec(3);
        Assert.Equal(new[] { "zajety=1" }, Laser(other).ToArray());
    }

    [Fact]
    public void An_enemy_that_the_scout_reports_is_passed_on_to_the_combat_drones_and_shown()
    {
        var w = WithLasers();
        var s = w.Ship("Skaut");
        w.Sec(2);
        Hello(w, s);
        w.Sec(2);
        w.Tell(s, Net, new MyTuple<long, long, string, string>(s.Pb, w.Id, "WROG", "id=5;poz=9000,100,-50;v=0,0,0;nazwa=Krazownik;"));
        w.Sec(2);
        var foe = w.Out(Prog.TestFoeChannel);
        Assert.Single(foe);
        // To every drone in radio range, with no age.
        Assert.Equal(0, foe[0].To);
        Assert.Equal(TransmissionDistance.AntennaRelay, foe[0].Distance);
        Assert.Contains(s, foe[0].Heard);
        Assert.Equal(new Vector3D(9000, 100, -50), ((MyTuple<Vector3D, double>)foe[0].Data).Item1);
        Assert.Equal(0, ((MyTuple<Vector3D, double>)foe[0].Data).Item2);
        Assert.Contains("Wrog: Krazownik", w.Panel);
        Assert.Contains("przekazany dronom", w.Panel);
    }

    [Fact]
    public void The_laser_works_on_a_base_without_a_cockpit_too()
    {
        var w = WithLasers();
        w.Destroy(w.Pit);
        var s = w.Ship("Skaut");
        w.Sec(2);
        Hello(w, s);
        Assert.True(w.Until(() => Laser(s).Count > 0, 5), "no answer to the scout\n" + w.Panel);
    }

    // run.sh runs this class a second time on the script built with RepairAsk off: then the script itself has to read
    // the messages and run the clock of Net.cs, which the repairs do otherwise.
    [Fact]
    public void Without_repairs_nothing_goes_to_the_welder_drones()
    {
        var w = WithLasers();
        w.Sec(30);
        Assert.Equal(Prog.TestRepairAsk, w.Out(Prog.TestDroneChannel + ".fix").Count > 0);
        Assert.DoesNotContain(w.Out(Net), m => m.Data is MyTuple<long, long, string, string> && ((MyTuple<long, long, string, string>)m.Data).Item3 == "NAPRAWA");
    }
}

/// <summary>DockChannel=name in Custom Data of the base counts for the ports of the welder drones too, not for the repairs.</summary>
public class DroneChannelFromCustomData
{
    static void Ask(World w, Ship d, string channel, double sec) { for (int i = 0; i < sec; i++) { w.Say(d, channel + ".dron", new MyTuple<long, long, long, int>(d.ConId, 0, 0, 1)); w.Sec(1); } }

    [Fact]
    public void Only_a_drone_with_the_same_line_gets_a_port()
    {
        var w = new World();
        w.Pb.V["CustomData"] = "DockChannel=Zbig";
        w.Sec(Prog.TestRefreshSec + 2);
        Ship mine = w.Drone("Spawacz Zbiga"), other = w.Drone("Spawacz obcy");
        Ask(w, other, Prog.TestDroneChannel, 5);
        Assert.DoesNotContain(other.Inbox, m => m.Tag.EndsWith(".port"));
        Assert.Contains("nie slysze drona na " + Prog.TestDroneChannel + ".Zbig", w.Panel);
        Ask(w, mine, Prog.TestDroneChannel + ".Zbig", 5);
        Assert.Contains(mine.Inbox, m => m.Tag == Prog.TestDroneChannel + ".Zbig.port");
        Assert.DoesNotContain(mine.Inbox, m => m.Tag == Prog.TestDroneChannel + ".port");
    }

    [Fact]
    public void The_default_name_written_out_is_the_same_as_no_line_and_a_change_is_seen_while_it_runs()
    {
        var w = new World();
        w.Pb.V["CustomData"] = "DockChannel=" + Prog.TestDockChannel;
        w.Sec(Prog.TestRefreshSec + 2);
        var d = w.Drone("Spawacz");
        Ask(w, d, Prog.TestDroneChannel, 3);
        Assert.Contains(d.Inbox, m => m.Tag == Prog.TestDroneChannel + ".port");
        w.Pb.V["CustomData"] = "DockChannel=Zbig";
        w.Sec(Prog.TestRefreshSec + 2);
        var e = w.Drone("Spawacz 2");
        Ask(w, e, Prog.TestDroneChannel, 3);
        Assert.DoesNotContain(e.Inbox, m => m.Tag.EndsWith(".port"));
        Ask(w, e, Prog.TestDroneChannel + ".Zbig", 3);
        Assert.Contains(e.Inbox, m => m.Tag == Prog.TestDroneChannel + ".Zbig.port");
    }

    [Fact]
    public void The_repairs_stay_on_the_common_channel()
    {
        var w = new World();
        w.Pb.V["CustomData"] = "DockChannel=Zbig";
        w.Sec(Prog.TestRefreshSec + 10);
        Assert.NotEmpty(w.Out(Prog.TestDroneChannel + ".fix"));
        Assert.Empty(w.Out(Prog.TestDroneChannel + ".Zbig.fix"));
    }
}
