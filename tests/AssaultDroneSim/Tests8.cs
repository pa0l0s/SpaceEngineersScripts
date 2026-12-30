using System;
using System.Collections.Generic;
using System.Linq;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Whole flights: out of the port for an enemy, a fight far away, home and into the port again.</summary>
public class Tests8
{
    // The magnet of the port: in reach once the face of the drone's connector is this near the face of the port.
    const double MagnetM = 0.6;

    // Steps with a base that answers within radio m, and whose port catches the connector of the drone.
    static void Fly(World w, Drone d, Base b, double sec, double radio = 2000, Action<int> each = null)
    {
        d.Run(sec, i =>
        {
            if (each != null) each(i);
            if (i % 6 == 0 && Vector3D.Distance(w.Pos, b.Centre) < radio) b.Answer(d);
            if (d.Prog.TestAttached) return;
            var c = World.Matrix(d.Con);
            bool near = Vector3D.Distance(c.Translation + c.Forward * 0.25, b.Face.Translation) < MagnetM && d.State == "Dock";
            d.Con.V["Near"] = near ? b.Port : null;
            b.Port.V["Near"] = near ? d.Con : null;
        });
    }

    [Fact]
    public void Out_for_an_enemy_far_away_and_home_into_the_port_again()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot();
        Fly(w, d, b, 5);
        Assert.Equal("Docked", d.State);
        Vector3D seat = w.Pos;

        // An enemy: out with the consent of the base, and the AI blocks fight.
        d.Enemy(11);
        var states = new List<string>();
        Fly(w, d, b, 40, 2000, i => { if (states.Count == 0 || states.Last() != d.State) states.Add(d.State); });
        Assert.Equal(new[] { "Docked", "Leave", "Fight" }, states);
        Assert.False(d.Prog.TestAttached);

        // The fight took it 6 km off, out of the reach of the base; the enemy is gone.
        w.Pos = b.Centre + new Vector3D(3000, 5000, 1000); w.Vel = Vector3D.Zero;
        d.Enemy(null);
        Fly(w, d, b, Prog.TestCalmSec + 5);
        Assert.Equal("Home", d.State);       // too far from the base, or nobody there any more: either sends it home

        // Home: back into her reach by what it remembers, then by her answers, and into the port it left.
        Fly(w, d, b, 400, 2000, i => { if (states.Last() != d.State) states.Add(d.State); });
        Assert.True(d.State == "Docked", "not docked after 400 s: " + d.State + ", " + d.F<string>("_why") + ", " + Vector3D.Distance(w.Pos, seat).ToString("0.0") + " m from its place, tries " + d.F<int>("_tries")
            + ", states " + string.Join(">", states));
        Assert.True(Vector3D.Distance(w.Pos, seat) < 1, "it stands " + Vector3D.Distance(w.Pos, seat) + " m from where it stood");
        Assert.Equal(0, d.Warhead.Count("Detonate"));
        Assert.Contains(Prog.TestBaseKey + "=1000;0;0;100", d.Pb.Get<string>("CustomData"));
    }

    [Fact]
    public void Recompiled_far_away_with_only_Custom_Data_it_finds_the_port()
    {
        // What is asked of the place in Custom Data: lost in space, no Storage, the base out of radio reach.
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        w.Pos = new Vector3D(-4000, 3000, 0);
        d.Pb.V["CustomData"] = Prog.TestBaseKey + "=1000;0;0;100";
        d.Boot("");
        w.Tick("wroc");
        Fly(w, d, b, 500);
        Assert.True(d.State == "Docked", "not docked after 500 s: " + d.State + ", " + d.F<string>("_why") + ", tries " + d.F<int>("_tries"));
        var c = World.Matrix(d.Con);
        Assert.True(Vector3D.Distance(c.Translation + c.Forward * 0.25, b.Face.Translation) < 1, "its connector is not at the port");
        Assert.True(Vector3D.Dot(c.Forward, b.Face.Forward) < -0.99, "its connector does not face the port");
        Assert.Equal(0, d.Warhead.Count("Detonate"));
    }


    [Fact]
    public void Docked_to_a_base_whose_radio_is_silent_it_still_learns_where_she_is()
    {
        // In the port the drone holds her connector: her place is known without any radio (OtherConnector, its grid).
        // Without it a drone that leaves a base whose TrafficControl does not run has nowhere to come back to.
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot();
        d.Run(10);
        Assert.True(d.F<bool>("_ballKnown"), "docked for 10 s and it does not know where the base is");
        Assert.True(Vector3D.Distance(d.F<Vector3D>("_ball"), b.Centre) < 300, "the place it has: " + d.F<Vector3D>("_ball"));
        Assert.Contains(Prog.TestBaseKey + "=", d.Pb.Get<string>("CustomData"));
    }

    [Fact]
    public void Left_a_silent_base_for_a_fight_it_comes_back_to_her()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot();
        d.Run(5);
        d.Enemy(11);
        d.Run(Prog.TestConsentSec + 40);            // no consent: out without it
        Assert.Equal("Fight", d.State);
        w.Pos = b.Centre + new Vector3D(3000, 0, 0); w.Vel = Vector3D.Zero;
        d.Enemy(null);
        d.Run(Prog.TestCalmSec + 5);
        Assert.Equal("Home", d.State);
        d.Run(100);
        Assert.True(Vector3D.Distance(w.Pos, b.Centre) < 500, "it waits " + Vector3D.Distance(w.Pos, b.Centre).ToString("0") + " m from the base: " + d.F<string>("_why"));
    }
}
