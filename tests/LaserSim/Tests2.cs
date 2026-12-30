using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Enemies: the ship tells the base over the laser, the base passes the place on to its drones.</summary>
public class Tests2
{
    // Written out here, not taken from the script: the drones (CallChannel of src/AssaultDrone) and docs/net-protocol.md say these.
    const string DroneChannel = "PaoloDrone.foe", NetChannel = "SWFNet";

    // What the base sent to its drones: the places. Every call is a broadcast of (place, 0): 0 s of patience, an enemy for sure.
    static List<Vector3D> Calls(World w, Side b)
    {
        var all = w.Sent.Where(m => m.From == b.Id && m.Tag == DroneChannel).ToList();
        // By the antennas: a call for this grid only would never reach a drone.
        Assert.All(all, m => { Assert.Equal(0, m.To); Assert.Equal(TransmissionDistance.AntennaRelay, m.Distance); Assert.Equal(0.0, ((MyTuple<Vector3D, double>)m.Data).Item2); });
        return all.Select(m => ((MyTuple<Vector3D, double>)m.Data).Item1).ToList();
    }

    // The reports the ship sent to the base, to its programmable block only: when, and the text.
    static List<KeyValuePair<double, string>> Reports(World w, Side s, Side b)
    {
        var l = new List<KeyValuePair<double, string>>();
        foreach (var m in w.Sent.Where(m => m.From == s.Id && m.Tag == NetChannel && m.Data is MyTuple<long, long, string, string>))
        {
            var d = (MyTuple<long, long, string, string>)m.Data;
            if (d.Item3 != "WROG") continue;
            Assert.Equal(b.Id, m.To);
            Assert.Equal(b.Id, d.Item2);
            l.Add(new KeyValuePair<double, string>(m.Time, d.Item4));
        }
        return l;
    }

    static void Hide(bool on, params Side[] sides) { foreach (var x in sides) foreach (var a in x.Ants) a.V["Hidden"] = on; }

    // A linked pair 3 km apart with the radio off: whatever arrives came over the laser.
    static World Far(out Side b, out Side s, Action<Side> build = null)
    {
        var w = new World();
        Side bb = b = w.Base("Baza", Vector3D.Zero), ss = s = w.Ship("Skaut", new Vector3D(0, 100, 0));
        bb.Radio = ss.Radio = 2000;
        if (build != null) build(ss);
        w.BootAll();
        Assert.True(w.Until(() => ss.Links > 0, 30), ss.Panel);
        bb.Radio = ss.Radio = 0;
        ss.Vel = new Vector3D(0, 100, 0);
        w.Sec(29);
        ss.Vel = Vector3D.Zero;
        w.Sec(5);
        Assert.True(ss.Links > 0, ss.Panel);
        return w;
    }

    // Far, and then the beam is cut: nothing passes.
    static World Cut(out Side b, out Side s)
    {
        var w = Far(out b, out s);
        Hide(true, b, s);
        w.Sec(World.CutSec);
        Assert.Equal(0, s.Links);
        return w;
    }

    static Dictionary<long, string> Waiting(Side s) { return s.F<Dictionary<long, string>>("_llWait"); }

    [Fact]
    public void An_enemy_in_the_sights_of_a_turret_reaches_the_drones_of_the_base()
    {
        Side b, s;
        var at = new Vector3D(500, 4000, 0);
        bool there = false;
        var w = Far(out b, out s, x => World.Turret(x, () => there ? World.Seen(7, "Wrogi okret", at, Vector3D.Zero) : default(MyDetectedEntityInfo)));
        Assert.Empty(Calls(w, b));
        Assert.Empty(Reports(w, s, b));
        there = true;
        w.Sec(3);
        Assert.NotEmpty(Reports(w, s, b));
        var calls = Calls(w, b);
        Assert.NotEmpty(calls);
        Assert.True(Vector3D.Distance(calls[0], at) < 1, calls[0].ToString());
        Assert.Contains("Wrogi okret", b.Panel);
        Assert.Contains("przekazany dronom", b.Panel);
        Assert.Contains("zgloszony", s.Panel);
    }

    [Fact]
    public void The_same_enemy_is_not_told_more_often_than_LaserFoeSec()
    {
        Side b, s;
        var at = new Vector3D(500, 4000, 0);
        var w = Far(out b, out s, x => World.Turret(x, () => World.Seen(7, "Wrog", at, Vector3D.Zero)));
        // From here on only: a report that waited for the first link goes out when the link is there, whenever the last one went.
        double from = w.Time;
        w.Sec(5 * Prog.TestFoeSec);
        var times = Reports(w, s, b).Select(r => r.Key).Where(t => t > from).ToList();
        Assert.True(times.Count >= 4, times.Count + " reports");
        // Seen all the time: one report every LaserFoeSec, not sooner and not much later (one look of the turret, one run).
        for (int i = 1; i < times.Count; i++) Assert.InRange(times[i] - times[i - 1], Prog.TestFoeSec - 1e-6, Prog.TestFoeSec + 3 * World.Dt);
    }

    [Fact]
    public void A_friend_is_not_reported()
    {
        Side b, s;
        var w = Far(out b, out s, x => World.Turret(x, () => World.Seen(7, "Swoj", new Vector3D(0, 4000, 0), Vector3D.Zero, false)));
        w.Sec(10);
        Assert.Empty(Reports(w, s, b));
        Assert.Empty(Calls(w, b));
    }

    [Fact]
    public void A_sensor_reports_the_enemy_also_when_a_friend_was_detected_last()
    {
        Side b, s;
        Vector3D foe1 = new Vector3D(0, 3050, 0), foe2 = new Vector3D(300, 3050, 0), friend = new Vector3D(-300, 3050, 0);
        var w = Far(out b, out s, x => World.Sensor(x, World.Seen(7, "Wrog 1", foe1, Vector3D.Zero), World.Seen(9, "Wrog 2", foe2, Vector3D.Zero),
            World.Seen(8, "Swoj", friend, Vector3D.Zero, false)));
        w.Sec(3);
        // Every enemy in the field, and nobody else.
        var reports = Reports(w, s, b);
        Assert.Contains(reports, r => r.Value.Contains("id=7;"));
        Assert.Contains(reports, r => r.Value.Contains("id=9;"));
        Assert.DoesNotContain(reports, r => r.Value.Contains("id=8;"));
        var calls = Calls(w, b);
        Assert.Contains(calls, c => Vector3D.Distance(c, foe1) < 1);
        Assert.Contains(calls, c => Vector3D.Distance(c, foe2) < 1);
        Assert.All(calls, c => Assert.True(Vector3D.Distance(c, foe1) < 1 || Vector3D.Distance(c, foe2) < 1, c.ToString()));
    }

    [Fact]
    public void Enemies_seen_without_a_link_wait_each_on_its_own_and_are_told_when_it_is_back()
    {
        Side b, s;
        var w = Cut(out b, out s);
        Vector3D a1 = new Vector3D(100, 4000, 0), a2 = new Vector3D(-900, 5000, 0), v2 = new Vector3D(10, 0, 0);
        s.Prog.TestFoe(1, a1, Vector3D.Zero, "Pierwszy");
        s.Prog.TestFoe(2, a2, v2, "Drugi");
        double seen = w.Time;
        Assert.Equal(2, s.Prog.TestWaiting);
        w.Sec(10);
        Assert.Empty(Reports(w, s, b));
        Assert.Empty(Calls(w, b));
        Assert.Contains("czeka na lacze", s.Panel);

        Hide(false, b, s);
        Assert.True(w.Until(() => s.Prog.TestWaiting == 0, 3 * Prog.TestTry + 20), s.Panel);
        w.Sec(1);
        var calls = Calls(w, b);
        Assert.Equal(2, calls.Count);
        Assert.Contains(calls, c => Vector3D.Distance(c, a1) < 1);
        // The second one flew on while its report waited: the base gets where it is when the report leaves the ship.
        double sent = Reports(w, s, b).First(r => r.Value.Contains("id=2;")).Key;
        Vector3D now = a2 + v2 * (sent - seen);
        Vector3D got = calls.First(c => Vector3D.Distance(c, a1) >= 1);
        // The clock of the script runs a step behind the world, and the age travels as text with two decimals.
        Assert.True(Vector3D.Distance(got, now) < v2.Length() * (2 * World.Dt + 0.02), got + " instead of " + now);
        Assert.True(sent - seen > 10);
    }

    [Fact]
    public void A_newer_report_of_a_waiting_enemy_replaces_the_old_one()
    {
        Side b, s;
        var w = Cut(out b, out s);
        s.Prog.TestFoe(1, new Vector3D(100, 4000, 0), Vector3D.Zero, "Wrog");
        w.Sec(Prog.TestFoeSec + 1);
        var newer = new Vector3D(100, 6000, 0);
        s.Prog.TestFoe(1, newer, Vector3D.Zero, "Wrog");
        Assert.Equal(1, s.Prog.TestWaiting);
        Hide(false, b, s);
        Assert.True(w.Until(() => s.Prog.TestWaiting == 0, 3 * Prog.TestTry + 20), s.Panel);
        w.Sec(1);
        var calls = Calls(w, b);
        Assert.Single(calls);
        Assert.True(Vector3D.Distance(calls[0], newer) < 1);
    }

    [Fact]
    public void A_waiting_report_that_got_too_old_is_dropped_wherever_it_stands_in_the_list()
    {
        Side b, s;
        var w = Cut(out b, out s);
        double old = Prog.TestFoeOld;
        var newer = new Vector3D(100, 6000, 0);
        s.Prog.TestFoe(1, new Vector3D(100, 4000, 0), Vector3D.Zero, "Pierwszy");
        w.Sec(10);
        s.Prog.TestFoe(2, new Vector3D(100, 5000, 0), Vector3D.Zero, "Drugi");
        w.Sec(old / 2);
        s.Prog.TestFoe(1, newer, Vector3D.Zero, "Pierwszy");       // the first in the list is now the younger one
        Assert.Equal(2, s.Prog.TestWaiting);
        w.Sec(old / 2 + 3);
        // Only the second one is too old. It is not the first that the script looks at.
        Assert.Equal(new long[] { 1 }, Waiting(s).Keys.ToArray());
        Hide(false, b, s);
        Assert.True(w.Until(() => s.Prog.TestWaiting == 0, 30), s.Panel);
        w.Sec(1);
        var calls = Calls(w, b);
        Assert.Single(calls);
        Assert.True(Vector3D.Distance(calls[0], newer) < 1);
    }

    [Fact]
    public void A_report_that_nobody_could_be_told_in_time_is_never_sent()
    {
        Side b, s;
        var w = Cut(out b, out s);
        s.Prog.TestFoe(1, new Vector3D(100, 4000, 0), Vector3D.Zero, "Stary");
        w.Sec(Prog.TestFoeOld + 3);
        Assert.Equal(0, s.Prog.TestWaiting);
        Hide(false, b, s);
        Assert.True(w.Until(() => s.Links > 0, 3 * Prog.TestTry + 10));
        w.Sec(5);
        Assert.Empty(Reports(w, s, b));
        Assert.Empty(Calls(w, b));
    }

    [Fact]
    public void A_full_list_of_waiting_reports_drops_only_the_oldest_one_and_only_for_a_new_enemy()
    {
        Side b, s;
        var w = Cut(out b, out s);
        const int Full = 50;
        s.Prog.TestFoe(1, new Vector3D(0, 4000, 0), Vector3D.Zero, "Najstarszy");
        w.Sec(1);
        for (long id = 2; id <= Full; id++) s.Prog.TestFoe(id, new Vector3D(id, 4000, 0), Vector3D.Zero, "Wrog " + id);
        Assert.Equal(Full, s.Prog.TestWaiting);
        w.Sec(Prog.TestFoeSec + 1);
        // One that is in the list already: nothing is dropped for it.
        s.Prog.TestFoe(5, new Vector3D(5, 7000, 0), Vector3D.Zero, "Wrog 5");
        Assert.Equal(Full, s.Prog.TestWaiting);
        Assert.True(Waiting(s).ContainsKey(1));
        Assert.Contains("5,7000,0", Waiting(s)[5]);
        // A new one: the oldest goes, the rest stays.
        s.Prog.TestFoe(Full + 1, new Vector3D(51, 4000, 0), Vector3D.Zero, "Nowy");
        Assert.Equal(Full, s.Prog.TestWaiting);
        Assert.False(Waiting(s).ContainsKey(1));
        for (long id = 2; id <= Full + 1; id++) Assert.True(Waiting(s).ContainsKey(id), "lost " + id);
    }

    [Fact]
    public void The_base_reports_no_enemy_itself()
    {
        Side b, s;
        var w = Far(out b, out s);
        b.Prog.TestFoe(1, new Vector3D(100, 4000, 0), Vector3D.Zero, "Wrog");
        w.Sec(3);
        Assert.Empty(Calls(w, b));
        Assert.Equal(0, b.Prog.TestWaiting);
    }
}
