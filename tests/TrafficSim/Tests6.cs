using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The load on the server: runs are left out after a dear one, and while nothing goes on the script works once in IdleSec.</summary>
public class LoadOnTheServer
{
    const double Cheap = 0.01;

    // Runs that many steps; a run that worked costs ms, one that was left out next to nothing. Returns how many worked.
    static int Run(World w, int steps, double ms, string arg = "")
    {
        int worked = 0;
        for (int i = 0; i < steps; i++)
        {
            w.Tick(arg);
            bool did = w.Prog.TestWorked;
            if (did) worked++;
            w.Runtime.V["LastRunTimeMs"] = did ? ms : Cheap;
        }
        return worked;
    }

    static World Quiet()
    {
        var w = new World();
        w.Sec(5);
        Assert.False(w.Prog.TestBusy, "a base alone is not idle\n" + w.Echo);
        return w;
    }

    [Fact]
    public void A_base_where_nothing_goes_on_works_once_in_IdleSec()
    {
        var w = Quiet();
        int runs = (int)Math.Round(20 / World.Dt), worked = Run(w, runs, Cheap);
        Assert.InRange(worked, 20 / Prog.TestIdleSec - 2, 20 / Prog.TestIdleSec + 2);
        Assert.Contains("czuwanie", w.Echo);
        Assert.Contains("Runtime ", w.Echo);
    }

    [Fact]
    public void A_ship_that_asks_wakes_it_at_once_and_keeps_it_awake()
    {
        var w = Quiet();
        var s = w.Ship("Koparka");
        w.Until(() => !w.Prog.TestWorked, 2);
        Assert.False(w.Prog.TestWorked);
        s.Ask(1);
        w.Tick();                       // what it said arrives in the step after
        if (!w.Prog.TestWorked) w.Tick();
        Assert.True(w.Prog.TestWorked, "the message did not wake it");
        // It goes on asking for its port: every run works.
        s.Flags = 1;
        Assert.True(w.Until(() => s.Last != null && s.Last.Port != 0, 15), "no port\n" + w.Panel);
        w.Sec(3);
        int runs = (int)Math.Round(5 / World.Dt);
        Assert.Equal(runs, Run(w, runs, Cheap));
        Assert.DoesNotContain("czuwanie", w.Echo);
    }

    [Fact]
    public void Dear_runs_are_followed_by_runs_left_out_until_the_average_is_under_the_limit()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(5);                       // busy: the idle mode does not count here
        int runs = 240, worked = Run(w, runs, Prog.TestCpuMs * 4);
        double avg = (worked * Prog.TestCpuMs * 4 + (runs - worked) * Cheap) / runs;
        Assert.InRange(avg, Prog.TestCpuMs * 0.7, Prog.TestCpuMs * 1.1);
        Assert.InRange(worked, runs / 5, runs / 3);
        // The ship still gets its answers, only less often.
        int got = s.Got.Count;
        Run(w, 60, Prog.TestCpuMs * 4);
        Assert.True(s.Got.Count > got + 5, "the port fell silent: " + (s.Got.Count - got));
    }

    [Fact]
    public void The_clocks_do_not_fall_behind_over_the_runs_left_out()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(5);
        double t0 = w.Prog.TestClock, n0 = w.Prog.TestNetClock, world = w.Time;
        Run(w, 240, Prog.TestCpuMs * 4);
        Assert.Equal(w.Time - world, w.Prog.TestClock - t0, 3);
        Assert.InRange(w.Prog.TestNetClock - n0, w.Time - world - 2, w.Time - world + 1e-6);
    }

    [Fact]
    public void One_very_dear_run_costs_CpuSkipMax_runs_at_most_and_a_command_runs_at_once()
    {
        var w = new World();
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(5);
        w.Runtime.V["LastRunTimeMs"] = 1000.0;
        int left = 0;
        for (int i = 0; i < 100; i++) { w.Tick(); w.Runtime.V["LastRunTimeMs"] = Cheap; if (w.Prog.TestWorked) break; left++; }
        Assert.InRange(left, Prog.TestCpuSkipMax - 2, Prog.TestCpuSkipMax + 1);
        w.Runtime.V["LastRunTimeMs"] = 1000.0;
        w.Tick("refresh");
        Assert.True(w.Prog.TestWorked, "the command was left out");
    }

    [Fact]
    public void CpuMs_in_Custom_Data_goes_before_the_setting_and_0_switches_the_limit_off()
    {
        var w = new World();
        w.Pb.V["CustomData"] = "CpuMs = 0";
        var s = w.Ship("Koparka");
        s.Flags = 1;
        w.Sec(5);
        Assert.Contains("limit brak", w.Echo);
        Assert.Equal(120, Run(w, 120, 50));
        // A limit four times the setting: runs that cost twice the setting are all right.
        w.Pb.V["CustomData"] = "CpuMs = " + (Prog.TestCpuMs * 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
        w.Tick("refresh");
        w.Runtime.V["LastRunTimeMs"] = Cheap;
        Assert.Contains("limit " + (Prog.TestCpuMs * 4).ToString("0.00"), w.Echo);
        Assert.Equal(120, Run(w, 120, Prog.TestCpuMs * 2));
        Assert.True(Run(w, 120, Prog.TestCpuMs * 8) < 80);
    }
}
