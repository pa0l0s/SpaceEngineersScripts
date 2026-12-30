using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>The simulator itself: the script starts on the mock drone and runs.</summary>
public class Tests0
{
    [Fact]
    public void Boots_free_in_space_and_stands()
    {
        var w = new World(); var d = new Drone(w);
        d.Boot();
        Assert.Equal("Idle", d.State);
        d.Run(5);
        Assert.Equal("Idle", d.State);
        Assert.Contains("DRON OBRONNY", w.Echo(d.Pb));
        Assert.DoesNotContain("Brak:", d.Panel);     // every kind of block was found
    }

    [Fact]
    public void Boots_in_a_port_as_docked()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Boot();
        Assert.Equal("Docked", d.State);
        d.Run(5);
        Assert.Equal("Docked", d.State);
        Assert.Equal(b.PortId, d.F<long>("_seatPort"));
    }
}
