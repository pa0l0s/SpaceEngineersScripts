using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Avoid(want): the velocity it may ask for beside other small ships.</summary>
public class Tests6
{
    static Drone Free(World w)
    {
        var d = new Drone(w);
        d.Boot(); d.Run(2);
        Assert.True(d.F<double>("_acc") > 1, "the drone was not weighed");
        return d;
    }

    // m/s at most at a ship d metres away that it keeps keep metres from: what it can still brake before that distance.
    static double May(Drone d, double dist, double keep) { return dist > keep ? Math.Sqrt(2 * 0.55 * d.F<double>("_acc") * (dist - keep)) : 0; }

    public static IEnumerable<object[]> Cases()
    {
        foreach (double dist in new[] { 6.0, 12, 19, 21, 25, 40, 80, 150 })
            foreach (double speed in new[] { 0.0, 5, 30, 100 })
                foreach (bool lower in new[] { true, false })
                    foreach (double their in new[] { 0.0, -10, 10 })
                        yield return new object[] { dist, speed, lower, their };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Never_faster_at_a_small_ship_than_it_can_brake(double dist, double speed, bool lower, double their)
    {
        var w = new World(); var d = Free(w);
        // The other one straight ahead on +X, flying along X itself. A lower id: the drone gives way to it and keeps the whole distance.
        Vector3D ev = new Vector3D(their, 0, 0);
        d.See(d.GridId + (lower ? -1 : 1), new Vector3D(dist, 0, 0), ev);
        Vector3D res = d.Prog.TestAvoid(new Vector3D(speed, 0, 0));
        double closing = (res - ev).X, may = May(d, dist, lower ? Prog.TestKeepM : Prog.TestKeepM / 2);
        Assert.True(closing <= may + 1e-6, "closes at " + closing + " m/s, may " + may);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_same_while_it_already_flies_at_it(double dist, double speed, bool lower, double their)
    {
        var w = new World(); var d = Free(w);
        Vector3D ev = new Vector3D(their, 0, 0);
        w.Vel = new Vector3D(speed, 0, 0); d.Prog.TestMeasure();
        d.See(d.GridId + (lower ? -1 : 1), new Vector3D(dist, 0, 0), ev);
        Vector3D res = d.Prog.TestAvoid(new Vector3D(speed, 0, 0));
        double closing = (res - ev).X, may = May(d, dist, lower ? Prog.TestKeepM : Prog.TestKeepM / 2);
        Assert.True(closing <= may + 1e-6, "closes at " + closing + " m/s, may " + may);
    }

    [Fact]
    public void Two_ships_at_once_neither_is_closed_on_too_fast()
    {
        var w = new World(); var d = Free(w);
        d.See(d.GridId - 1, new Vector3D(40, 0, 0), Vector3D.Zero);
        d.See(d.GridId - 2, new Vector3D(0, 30, 0), Vector3D.Zero);
        Vector3D res = d.Prog.TestAvoid(new Vector3D(60, 60, 0));
        Assert.True(res.X <= May(d, 40, Prog.TestKeepM) + 1e-6, "X " + res.X);
        Assert.True(res.Y <= May(d, 30, Prog.TestKeepM) + 1e-6, "Y " + res.Y);
    }

    [Fact]
    public void Inside_the_distance_to_keep_it_moves_away()
    {
        var w = new World(); var d = Free(w);
        d.See(d.GridId - 1, new Vector3D(Prog.TestKeepM / 2, 0, 0), Vector3D.Zero);
        Vector3D res = d.Prog.TestAvoid(Vector3D.Zero);
        Assert.True(res.X < -0.5, "X " + res.X);
        Assert.Equal(1, d.F<int>("_near"));
    }

    [Fact]
    public void A_slow_approach_from_far_is_left_as_it_is()
    {
        var w = new World(); var d = Free(w);
        d.See(d.GridId - 1, new Vector3D(150, 0, 0), Vector3D.Zero);
        var want = new Vector3D(5, 1, -2);
        Assert.Equal(want, d.Prog.TestAvoid(want));
        Assert.Equal(0, d.F<int>("_near"));
    }

    [Fact]
    public void Flying_away_from_it_is_left_as_it_is()
    {
        var w = new World(); var d = Free(w);
        d.See(d.GridId - 1, new Vector3D(30, 0, 0), Vector3D.Zero);
        var want = new Vector3D(-80, 0, 0);
        Assert.Equal(want, d.Prog.TestAvoid(want));
    }

    [Fact]
    public void Nothing_seen_nothing_changed()
    {
        var w = new World(); var d = Free(w);
        var want = new Vector3D(100, 0, 0);
        Assert.Equal(want, d.Prog.TestAvoid(want));
    }

    [Fact]
    public void Only_small_grids_count()
    {
        var w = new World(); var d = Free(w);
        var at = new Vector3D(30, 0, 0);
        ((List<MyDetectedEntityInfo>)d.Sensor.V["Seen"]).Add(new MyDetectedEntityInfo(5, "base", MyDetectedEntityType.LargeGrid, null, MatrixD.CreateTranslation(at),
            Vector3.Zero, VRage.Game.MyRelationsBetweenPlayerAndBlock.Owner, new BoundingBoxD(at - 2, at + 2), 0));
        var want = new Vector3D(100, 0, 0);
        Assert.Equal(want, d.Prog.TestAvoid(want));
    }

    [Fact]
    public void Without_a_working_sensor_nothing_is_kept()
    {
        var w = new World(); var d = Free(w);
        d.See(d.GridId - 1, new Vector3D(30, 0, 0), Vector3D.Zero);
        d.Sensor.V["IsFunctional"] = false;
        var want = new Vector3D(100, 0, 0);
        Assert.Equal(want, d.Prog.TestAvoid(want));
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(0, 0, 1)]
    [InlineData(0, 1, 0)]       // along the axis the turn is taken by: another axis then
    [InlineData(1, 2, -3)]
    public void Two_drones_head_on_turn_opposite_ways(double x, double y, double z)
    {
        Vector3D axis = Vector3D.Normalize(new Vector3D(x, y, z)), pa = Vector3D.Zero, pb = axis * 60;
        var wa = new World(); var a = Free(wa);
        var wb = new World { Pos = pb }; var b = Free(wb);
        // Each sees the other; a has the lower number.
        a.See(a.GridId + 1, pb, -axis * 50);
        b.See(b.GridId - 1, pa, axis * 50);
        Vector3D ra = a.Prog.TestAvoid(axis * 50), rb = b.Prog.TestAvoid(-axis * 50);
        Vector3D sa = ra - axis * Vector3D.Dot(ra, axis), sb = rb - axis * Vector3D.Dot(rb, axis);
        Assert.True(sa.Length() > 0.5 && sb.Length() > 0.5, "aside " + sa.Length() + " and " + sb.Length() + " m/s");
        Assert.True(Vector3D.Dot(Vector3D.Normalize(sa), Vector3D.Normalize(sb)) < -0.99, "they turn the same way: " + sa + " and " + sb);
    }

    [Fact]
    public void Beside_the_base_giving_way_never_pushes_towards_her()
    {
        var w = new World(); var d = new Drone(w);
        // The base right behind the drone (-X), a ship close in front of it (+X).
        d.Pb.V["CustomData"] = Prog.TestBaseKey + "=-110;0;0;100";
        d.Boot(); d.Run(2);
        d.See(d.GridId - 1, new Vector3D(Prog.TestKeepM / 2, 0, 0), Vector3D.Zero);
        Vector3D res = d.Prog.TestAvoid(Vector3D.Zero);
        Assert.True(res.X >= -1e-6, "pushed at the base: X " + res.X);
    }
}
