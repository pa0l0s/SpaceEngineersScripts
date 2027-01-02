using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The order in which a ship is offered the ports: the tightest one it fits in first, so the roomy ones stay free for the big ships.
/// A small grid is offered the ports marked for small grids before all others.</summary>
public class PortsByRoom
{
    /// <summary>"Port A" looks right into the open. "Port wneka" looks left and stands in a niche: armour on its four sides, one cell ahead of its face.</summary>
    static World Niche(out P niche, string name = "Port wneka")
    {
        var w = new World(ports: 1);
        niche = w.Base.Connector(name, new Vector3I(-5, 0, 0), Base6Directions.Direction.Left);
        foreach (var c in new[] { new Vector3I(-6, 1, 0), new Vector3I(-6, -1, 0), new Vector3I(-6, 0, 1), new Vector3I(-6, 0, -1) }) w.Base.Armour.Add(c);
        return w;
    }

    /// <summary>The line of the console that lists the measured ports, "" while there is none.</summary>
    static string Rooms(World w)
    {
        var l = w.Echo.Split('\n').FirstOrDefault(x => x.StartsWith("Miejsce przed portami"));
        return l == null ? "" : l.Substring(l.IndexOf(':') + 1);
    }

    static void Measure(World w, params string[] ports)
    {
        Assert.True(w.Until(() => ports.All(p => Rooms(w).Contains(p + " ")), 600), w.Echo);
    }

    [Fact]
    public void The_console_lists_the_ports_from_the_tightest_with_the_room_in_front_of_each()
    {
        P niche;
        var w = Niche(out niche);
        Measure(w, "Port A", "Port wneka");
        // The niche is one block wide and open ahead; Port A has nothing around it as far as the script looks.
        string deep = Prog.TestRoomDeep.ToString("0") + "+";
        double wide = (2 * Math.Ceiling(Prog.TestRoomWide / 2.5) + 1) * 2.5;
        Assert.Equal(" Port wneka 2.5x" + deep + ", Port A " + wide.ToString("0.#") + "x" + deep, Rooms(w));
    }

    [Fact]
    public void A_narrow_ship_is_sent_to_the_niche_and_the_open_port_stays_free()
    {
        P niche;
        var w = Niche(out niche);
        Measure(w, "Port A", "Port wneka");
        var s = w.Ship("Mysliwiec");
        s.Half = 1.25; s.Len = 5; s.Flags = 1;
        Assert.True(w.Until(() => s.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(niche), s.Last.Port);
    }

    [Fact]
    public void A_wide_ship_is_sent_to_the_open_port_and_to_the_niche_only_when_nothing_else_is_free()
    {
        P niche;
        var w = Niche(out niche);
        Measure(w, "Port A", "Port wneka");
        Ship big = w.Ship("Koparka"), next = w.Ship("Transportowiec");
        big.Half = 4; big.Len = 12; big.Flags = 1;
        Assert.True(w.Until(() => big.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(w.PortA), big.Last.Port);
        w.Dock(big, w.PortA);
        // The measure is rough: the port is still offered, it is only the last choice.
        next.Half = 4; next.Len = 12; next.Flags = 1;
        Assert.True(w.Until(() => next.Last != null && next.Last.Port != 0, 15), w.Panel);
        Assert.Equal(World.IdOf(niche), next.Last.Port);
    }

    [Fact]
    public void A_long_ship_is_not_sent_first_to_a_port_with_a_wall_close_ahead()
    {
        var w = new World(ports: 1);
        var shallow = w.Base.Connector("Port plytki", new Vector3I(-5, 0, 0), Base6Directions.Direction.Left);
        w.Base.Armour.Add(new Vector3I(-9, 0, 0));          // three free cells ahead of the face: 7.5 m
        Measure(w, "Port A", "Port plytki");
        Assert.Contains("Port plytki", Rooms(w).Split(',')[0]);
        Assert.Contains("x7.5", Rooms(w).Split(',')[0]);
        Ship shortOne = w.Ship("Krotki"), longOne = w.Ship("Dlugi");
        longOne.Half = 1.25; longOne.Len = 10; longOne.Flags = 1;
        Assert.True(w.Until(() => longOne.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(w.PortA), longOne.Last.Port);
        longOne.Flags = -1;
        w.Sec(70);                                           // it is silent: its port is free again
        shortOne.Half = 1.25; shortOne.Len = 5; shortOne.Flags = 1;
        Assert.True(w.Until(() => shortOne.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(shallow), shortOne.Last.Port);
    }

    [Fact]
    public void A_small_grid_is_sent_to_the_marked_port_before_a_tighter_one_without_the_mark()
    {
        // The niche has no mark; the marked port looks up into the open.
        P niche;
        var w = Niche(out niche);
        var marked = w.Base.Connector("Port mysliwcow [SMALL]", new Vector3I(0, 5, 0), Base6Directions.Direction.Up);
        Measure(w, "Port A", "Port wneka", "Port mysliwcow [SMALL]");
        Ship a = w.Ship("Mysliwiec 1"), b = w.Ship("Mysliwiec 2");
        a.Half = 1.25; a.Len = 5; a.Flags = 64 + 1;
        Assert.True(w.Until(() => a.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(marked), a.Last.Port);
        w.Dock(a, marked); a.Flags = 0;
        // The marked one is taken: the next small grid gets the tightest of the others.
        b.Half = 1.25; b.Len = 5; b.Flags = 64 + 1;
        Assert.True(w.Until(() => b.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(niche), b.Last.Port);
    }

    [Fact]
    public void Before_the_ports_are_measured_they_are_offered_in_the_order_of_the_terminal()
    {
        P niche;
        var w = Niche(out niche);
        var s = w.Ship("Mysliwiec");
        s.Half = 1.25; s.Len = 5; s.Flags = 1;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port != 0, 3), w.Panel);
        Assert.Equal("", Rooms(w));
        Assert.Equal(World.IdOf(w.PortA), s.Last.Port);
    }

    [Fact]
    public void The_measuring_looks_at_no_more_cells_in_a_run_than_the_setting_allows()
    {
        P niche;
        var w = Niche(out niche);
        int calls = 0, most = 0;
        var real = w.Base.Grid.F["CubeExists"];
        w.Base.Grid.F["CubeExists"] = a => { calls++; return real(a); };
        for (int i = 0; i < 600; i++) { calls = 0; w.Tick(); most = Math.Max(most, calls); }
        Assert.InRange(most, 1, Prog.TestRoomProbes);
    }
}
