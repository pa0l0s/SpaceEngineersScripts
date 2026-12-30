using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>What belongs to the base: its grids on rotors do, a ship held by a connector does not. And what stands in the lane of a port.</summary>
public class GridsAndGuests
{
    static void Meet(World w, params Ship[] ships)
    {
        foreach (var s in ships) if (s.Flags < 0) s.Flags = 0;
        Assert.True(w.Until(() => ships.All(s => s.Last != null && s.Last.Port != 0), 15), "no port for one that asked\n" + w.Panel);
    }

    [Fact]
    public void A_docked_ship_stands_face_to_face_with_its_port()
    {
        var w = new World();
        foreach (var port in new[] { w.PortA, w.PortB })
        {
            var s = w.Ship("Koparka");
            w.Dock(s, port);
            MatrixD mine = s.Hull.Matrix(s.Con), its = w.Base.Matrix(port);
            Assert.Equal(-1, mine.Forward.Dot(its.Forward), 9);
            Assert.True(Vector3D.Distance(mine.Translation + mine.Forward * 1.25, its.Translation + its.Forward * 1.25) < 1e-9, "the faces do not touch");
        }
    }

    [Fact]
    public void The_ball_holds_a_grid_on_a_rotor_of_the_base()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        Meet(w, s);
        double alone = s.Last.BallR;

        var w2 = new World();
        var arm = w2.Base.Part("Ramie", new Vector3D(0, 60, 0));
        var lamp = arm.Add<IMyBatteryBlock>("Bateria na ramieniu");
        var s2 = w2.Ship("Koparka");
        Meet(w2, s2);
        Assert.True(s2.Last.BallR > alone + 30, "the ball did not grow: " + s2.Last.BallR + " m, alone " + alone + " m");
        Assert.True(Vector3D.Distance(s2.Last.Ball, arm.Matrix(lamp).Translation) < s2.Last.BallR, "the arm sticks out of the ball");
    }

    [Fact]
    public void An_antenna_on_a_rotor_grid_is_looked_after_and_one_of_a_docked_ship_is_not()
    {
        var w = new World();
        var arm = w.Base.Part("Maszt", new Vector3D(0, 30, 0));
        var up = arm.Add<IMyRadioAntenna>("Antena na maszcie", "Radius", 100f, "Enabled", false, "EnableBroadcasting", false);
        var s = w.Ship("Koparka");
        var its = s.Hull.Add<IMyRadioAntenna>("Antena koparki", "Radius", 100f, "Enabled", false, "EnableBroadcasting", false);
        w.Dock(s, w.PortA);
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.True(up.Get<bool>("Enabled"));
        Assert.True(up.Get<bool>("EnableBroadcasting"));
        Assert.Equal((float)Prog.TestRange, up.Get<float>("Radius"));
        Assert.Empty(its.Log);
    }

    [Fact]
    public void A_block_built_on_a_rotor_grid_is_a_new_block_of_the_base()
    {
        var w = new World();
        var arm = w.Base.Part("Ramie", new Vector3D(0, 30, 0));
        w.Sec(5);
        arm.Add<IMyBatteryBlock>("Bateria na ramieniu");
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.Single(w.Out(Prog.TestHoldChannel), m => m.Data is bool && !(bool)m.Data);
    }

    [Fact]
    public void A_connector_on_another_grid_than_the_cockpit_is_not_given_and_the_screen_says_so()
    {
        var w = new World(ports: 0);
        var arm = w.Base.Part("Ramie", new Vector3D(0, 30, 0));
        arm.Connector("Port na ramieniu", Vector3I.Zero, Base6Directions.Direction.Up);
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(15);
        Assert.NotEmpty(s.Got);
        Assert.All(s.Got, a => Assert.Equal(0, a.Port));
        Assert.Contains("Port na ramieniu jest na innym gridzie niz kokpit", w.Panel);
    }

    // A ship docked to Port C, right beside Port A; with a boom that reaches across the lane of Port A when long is set.
    static Ship Beside(World w, bool boom, bool shared)
    {
        var portC = w.Base.Connector("Port C", new Vector3I(5, 0, 3), Base6Directions.Direction.Right);
        var guest = w.Ship("Holownik");
        guest.Shared = shared;
        w.Dock(guest, portC);
        if (boom)
        {
            // 3.75 m out from the face of Port A, on its axis: that cell of the guest, in its own axes.
            Vector3D at = w.Base.Matrix(w.PortA).Translation + Vector3D.Right * 5;
            var cell = Vector3I.Round(Vector3D.TransformNormal(at - guest.Hull.Pos, MatrixD.Transpose(guest.Hull.M.GetOrientation())) / guest.Hull.Cell);
            guest.Hull.Armour.Add(cell);
            Assert.True(Vector3D.Distance(at, Vector3D.Transform((Vector3D)cell * guest.Hull.Cell, guest.Hull.M)) < 1e-6);
        }
        return guest;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]     // a ship of another player
    public void A_drone_gets_no_port_whose_lane_a_docked_ship_reaches_into(bool shared)
    {
        // Beside the lane: nothing in the way, the drone gets Port A.
        var w = new World();
        Beside(w, false, shared);
        var d = w.Drone("Spawacz");
        Meet(w, d);
        Assert.Equal(World.IdOf(w.PortA), d.Last.Port);
        Assert.True(d.Last.Blocked.Y < 0);
        // Across the lane: the drone goes to the other side of the base.
        var w2 = new World();
        Beside(w2, true, shared);
        var d2 = w2.Drone("Spawacz");
        Meet(w2, d2);
        Assert.Equal(World.IdOf(w2.PortB), d2.Last.Port);
        Assert.All(d2.Got, a => Assert.NotEqual(World.IdOf(w2.PortA), a.Port));
    }

    [Fact]
    public void A_drone_does_not_stand_in_its_own_way_out()
    {
        var w = new World(ports: 1);
        var d = w.Drone("Spawacz");
        // Its hull lies in the lane of the port it stands in, by nature: 10 m of it behind its connector.
        for (int i = 1; i <= 4; i++) d.Hull.Armour.Add(new Vector3I(0, 0, i));
        w.Dock(d, w.PortA);
        d.Flags = 1;
        Assert.True(w.Until(() => d.MayGo, 10), "the drone may not leave\n" + w.Panel);
        Assert.True(d.Last.Blocked.Y < 0);
        // A ship that hangs on the drone is in the way... of nobody here; one beside the lane of another port is, see above.
        Assert.Equal(World.IdOf(w.PortA), d.Last.Port);
    }
}

/// <summary>A connector with [SMALL] in its name: for small grid ships only (flag 64 of the question).</summary>
public class SmallGridPorts
{
    static World Niche(out P niche)
    {
        var w = new World(ports: 1);
        niche = w.Base.Connector("Port wneka [small]", new Vector3I(-5, 0, 0), Base6Directions.Direction.Left);
        return w;
    }

    [Fact]
    public void A_large_grid_never_gets_the_marked_port_and_the_screen_says_why()
    {
        P niche;
        var w = Niche(out niche);
        Ship guest = w.Ship("Gosc"), big = w.Ship("Koparka"), drone = w.Drone("Spawacz");
        w.Dock(guest, w.PortA);         // the only other port is taken
        big.Flags = 1; drone.Flags = 1;
        w.Sec(30);
        Assert.NotEmpty(big.Got);
        Assert.All(big.Got, a => Assert.Equal(0, a.Port));
        Assert.All(drone.Got, a => Assert.Equal(0, a.Port));
        Assert.Contains("Port wneka [small] tylko dla small grid", w.Panel);
        // Even when it names that port itself, in front of it.
        big.Port = World.IdOf(niche); big.Home = w.Id; big.Flags = 3;
        w.Sec(10);
        Assert.All(big.Got, a => Assert.NotEqual(World.IdOf(niche), a.Port));
    }

    [Fact]
    public void A_small_grid_gets_the_marked_port_and_the_other_ports_too()
    {
        P niche;
        var w = Niche(out niche);
        Ship a = w.Ship("Mysliwiec 1"), b = w.Ship("Mysliwiec 2");
        a.Flags = 64 + 1;
        Assert.True(w.Until(() => a.MayGo, 15), w.Panel);
        b.Flags = 64 + 1; b.AskT = w.Time - 0.5;
        w.Sec(10);
        var ports = new[] { a.Last.Port, b.Last.Port }.OrderBy(x => x).ToArray();
        Assert.Equal(new[] { World.IdOf(w.PortA), World.IdOf(niche) }.OrderBy(x => x).ToArray(), ports);
    }

    [Fact]
    public void A_large_grid_takes_the_free_port_and_leaves_the_marked_one_to_the_small_grid()
    {
        P niche;
        var w = Niche(out niche);
        Ship big = w.Ship("Koparka"), small = w.Ship("Mysliwiec");
        big.Flags = 0;
        Assert.True(w.Until(() => big.Last != null && big.Last.Port != 0, 15));
        Assert.Equal(World.IdOf(w.PortA), big.Last.Port);
        w.Dock(big, w.PortA);
        small.Flags = 64 + 1;
        Assert.True(w.Until(() => small.MayGo, 15), w.Panel);
        Assert.Equal(World.IdOf(niche), small.Last.Port);
    }

    [Fact]
    public void A_large_grid_that_a_pilot_docked_in_the_marked_port_is_served_there()
    {
        P niche;
        var w = Niche(out niche);
        var big = w.Ship("Koparka");
        w.Dock(big, niche);
        big.Flags = 1;
        Assert.True(w.Until(() => big.MayGo, 10), w.Panel);
        Assert.Equal(World.IdOf(niche), big.Last.Port);
    }
}

/// <summary>DockChannel=name in Custom Data of the programmable block: the channel of this base.</summary>
public class ChannelFromCustomData
{
    static MyTuple<long, long, long, int, double, double> Q(Ship s) { return new MyTuple<long, long, long, int, double, double>(s.ConId, 0, 0, 0, 2, 6); }
    static void AskOn(World w, Ship s, string channel, double sec) { for (int i = 0; i < sec; i++) { w.Say(s, channel + ".ask", Q(s)); w.Sec(1); } }

    [Fact]
    public void The_base_listens_and_answers_on_the_channel_of_its_Custom_Data_only()
    {
        var w = new World();
        w.Pb.V["CustomData"] = "notatki gracza\n  dockchannel = Zbig \nx=1";
        w.Sec(Prog.TestRefreshSec + 2);
        Ship mine = w.Ship("Koparka Zbiga"), other = w.Ship("Koparka obca");
        AskOn(w, other, Prog.TestDockChannel, 5);
        Assert.Empty(other.Inbox);
        AskOn(w, mine, "Zbig", 5);
        Assert.NotEmpty(mine.Inbox);
        Assert.All(mine.Inbox, m => Assert.Equal("Zbig.port", m.Tag));
        Assert.Contains("\nKanal: Zbig (Custom Data)", w.Panel);
        w.Pb.V["CustomData"] = ""; w.Sec(Prog.TestRefreshSec + 2);
        Assert.Contains("\nKanal: " + Prog.TestDockChannel + " (ze skryptu)", w.Panel);
        w.Pb.V["CustomData"] = "notatki gracza\n  dockchannel = Zbig \nx=1";
        Assert.Equal("notatki gracza\n  dockchannel = Zbig \nx=1", w.Pb.Get<string>("CustomData"));
    }

    [Fact]
    public void Without_the_line_and_after_it_is_removed_the_channel_of_the_script_counts()
    {
        var w = new World();
        w.Pb.V["CustomData"] = "DockChannel=";
        var s = w.Ship("Koparka");
        s.Flags = 0;
        Assert.True(w.Until(() => s.Last != null, 5), "an empty line switched the default off");
        w.Pb.V["CustomData"] = "DockChannel=Zbig";
        w.Sec(Prog.TestRefreshSec + 2);
        // What the base still says to a ship it knew goes out on the new channel: the ship does not take it.
        int n = s.Got.Count;
        w.Sec(10);
        Assert.Equal(n, s.Got.Count);
        Assert.DoesNotContain(w.Sent, m => m.Time > w.Time - 9 && m.Tag == Prog.TestDockChannel + ".port");
        w.Pb.V["CustomData"] = "";
        w.Sec(Prog.TestRefreshSec + 2);
        Assert.True(s.Got.Count > n, "the default channel did not come back");
    }
}
