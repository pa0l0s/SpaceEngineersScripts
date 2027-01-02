using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The O2/H2 generator: the station refuels ships, so its tanks stay full as long as there is ice.</summary>
public class Generator
{
    const double On = Prog.TestGenOn, Off = Prog.TestGenOff;

    static bool Lit(P gen) { return gen.Get<bool>("Enabled"); }

    static Station Base(out P gen, out Prog p)
    {
        var s = new Station();
        gen = s.Gen("O2/H2 Generator");
        p = s.Boot();
        Assert.True(Prog.TestGenControl);
        return s;
    }

    [Fact]
    public void The_tanks_are_kept_nearly_full_not_refilled_from_a_third()
    {
        Assert.True(On >= 0.9, "GenOnPct " + On + ": a ship that comes to refuel would find tanks far from full");
        Assert.True(On < Off);
    }

    [Theory]
    [InlineData(0.80, 1.00)]    // a ship has just refuelled
    [InlineData(1.00, 0.80)]
    [InlineData(0.10, 0.10)]
    [InlineData(0.80, -1)]      // no oxygen tank at all
    public void A_tank_that_is_not_full_starts_the_generator_when_there_is_ice(double h2, double o2)
    {
        P gen; Prog p; Base(out gen, out p);
        p.TestGen(h2, o2, 1000, 1);
        Assert.True(Lit(gen));
    }

    [Fact]
    public void It_runs_until_both_are_full_then_stops()
    {
        P gen; Prog p; Base(out gen, out p);
        p.TestGen(0.80, 1, 1000, 1);
        Assert.True(Lit(gen));
        p.TestGen((On + Off) / 2, 1, 1000, 1);      // between the two limits: it goes on
        Assert.True(Lit(gen));
        p.TestGen(Off, (On + Off) / 2, 1000, 1);    // hydrogen is full, oxygen not yet
        Assert.True(Lit(gen));
        p.TestGen(Off, Off, 1000, 1);
        Assert.False(Lit(gen));
        p.TestGen((On + Off) / 2, Off, 1000, 1);    // a little taken: no start for every litre
        Assert.False(Lit(gen));
        p.TestGen(On - 0.01, Off, 1000, 1);
        Assert.True(Lit(gen));
    }

    [Fact]
    public void Without_ice_it_is_off_and_comes_back_with_the_ice()
    {
        P gen; Prog p; Base(out gen, out p);
        p.TestGen(0.5, 0.5, 1000, 1);
        Assert.True(Lit(gen));
        Assert.Equal("brak lodu", p.TestGen(0.5, 0.5, 0, 1));
        Assert.False(Lit(gen));
        p.TestGen(0.5, 0.5, 500, 1);
        Assert.True(Lit(gen));
    }

    [Fact]
    public void A_weak_battery_stops_it_and_it_starts_again_only_5_points_above_that()
    {
        P gen; Prog p; Base(out gen, out p);
        double min = Prog.TestGenMinBat, o2 = Prog.TestO2Alarm + 0.3;
        p.TestGen(0.5, o2, 1000, 1);
        Assert.True(Lit(gen));
        Assert.Equal("slaba bateria", p.TestGen(0.5, o2, 1000, min - 0.03));
        Assert.False(Lit(gen));
        p.TestGen(0.5, o2, 1000, min + 0.03);             // above the limit, below the way back
        Assert.False(Lit(gen));
        p.TestGen(0.5, o2, 1000, min + 0.05);
        Assert.True(Lit(gen));
    }

    [Fact]
    public void With_a_weak_battery_it_still_runs_when_the_oxygen_runs_out()
    {
        P gen; Prog p; Base(out gen, out p);
        double weak = Prog.TestGenMinBat / 2;
        p.TestGen(0.5, 0.5, 1000, weak);
        Assert.False(Lit(gen));
        p.TestGen(0.5, Prog.TestO2Alarm / 2, 1000, weak);
        Assert.True(Lit(gen));
    }

    [Fact]
    public void A_generator_switched_off_by_hand_is_switched_on_again()
    {
        P gen; Prog p; Base(out gen, out p);
        p.TestGen(0.5, 0.5, 1000, 1);
        gen.V["Enabled"] = false;
        p.TestGen(0.5, 0.5, 1000, 1);
        Assert.True(Lit(gen));
    }

    [Fact]
    public void A_generator_with_Ignore_in_its_name_is_left_alone()
    {
        var s = new Station();
        var gen = s.Gen("O2/H2 Generator Ignore");
        var p = s.Boot();
        p.TestGen(0.5, 0.5, 1000, 1);
        Assert.False(Lit(gen));
    }
}
