using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>The log of orders: kept in Storage, shown in the Custom Data of an assembler, added to the wanted ingots.</summary>
public class OrderLog
{
    const string Tag = Prog.TestLogTag;
    static readonly string End = Prog.TestLogEnd, Top = Prog.TestLogTop;

    static string Data(P block) { return block.Get<string>("CustomData"); }
    static string[] Lines(P block) { return Data(block).Split('\n'); }
    /// <summary>The rows of the log block: what stands between the line of the tag and the end line.</summary>
    static string[] Rows(P block)
    {
        var l = Lines(block).ToList();
        int a = l.FindIndex(x => x.StartsWith(Top)), b = a < 0 ? -1 : l.IndexOf(End, a);
        Assert.True(a >= 0 && b > a, "no log between its tag and its end line:\n" + Data(block));
        return l.Skip(a + 1).Take(b - a - 1).ToArray();
    }
    static bool HasLog(P block) { return Lines(block).Any(l => l.StartsWith(Top)); }
    /// <summary>A log block as the script writes it.</summary>
    static string Block(params string[] rows) { return Top + ", x\n" + string.Concat(rows.Select(r => r + "\n")) + End + "\n"; }
    static string Day(Station s, int back = 0) { return s.Now.AddDays(-back).ToString("yyyy-MM-dd"); }
    static int Writes(P block) { return block.Log.Count(n => n == "CustomData"); }

    [Fact]
    public void The_script_finds_the_assemblers_of_the_station()
    {
        var s = new Station();
        s.Asm("Assembler 1"); s.Asm("Assembler 2");
        Assert.Equal(2, s.Boot().TestAsms);
    }

    // ------------------------------------------------------------ writing

    [Fact]
    public void An_order_becomes_a_row_of_today_between_the_tag_and_the_end_line()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 1200);
        p.TestMatTick();
        var l = Lines(a);
        Assert.Equal(4, l.Length);                       // tag, row, end, nothing after the last line break
        Assert.StartsWith(Tag + " ", l[0]);
        Assert.Equal(Day(s) + " SteelPlate=1200", l[1]);
        Assert.Equal(End, l[2]);
        Assert.Equal("", l[3]);
    }

    [Fact]
    public void Orders_of_one_day_add_up_and_each_component_has_its_own_number()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 1200); p.TestOrder("Motor", 80); p.TestOrder("SteelPlate", 300);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " SteelPlate=1500 Motor=80" }, Rows(a));
    }

    [Fact]
    public void Nothing_ordered_leaves_the_custom_data_alone()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        a.V["CustomData"] = "moje notatki";
        var p = s.Boot();
        p.TestMatTick(); p.TestMatTick();
        p.Save();
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal("moje notatki", Data(a));
        Assert.Equal(0, Writes(a));
    }

    [Fact]
    public void The_text_is_written_once_for_an_order_not_at_every_measurement()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 10);
        p.TestMatTick(); p.TestMatTick(); p.TestMatTick();
        Assert.Equal(1, Writes(a));
        p = s.Boot();                                     // and not again after Recompile, when it says the same
        p.TestMatTick(); p.TestMatTick();
        Assert.Equal(1, Writes(a));
    }

    // ------------------------------------------------------------ the owner's text

    [Theory]
    [InlineData("moje notatki")]
    [InlineData("moje notatki\n")]
    [InlineData("linia 1\nlinia 2\n")]
    public void The_owners_text_above_the_log_stays(string own)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        a.V["CustomData"] = own;
        var p = s.Boot();
        p.TestOrder("SteelPlate", 10);
        p.TestMatTick();
        p.TestOrder("SteelPlate", 5);
        p.TestMatTick();
        string head = own.EndsWith("\n") ? own : own + "\n";
        Assert.StartsWith(head + Tag + " ", Data(a));
        Assert.Equal(1, Lines(a).Count(l => l.StartsWith(Tag)));
        Assert.Equal(1, Lines(a).Count(l => l == End));
        Assert.EndsWith(Day(s) + " SteelPlate=15\n" + End + "\n", Data(a));
    }

    [Theory]
    [InlineData("bzdura")]
    [InlineData("")]
    [InlineData("2026-12-30 wymiana silnika")]          // a note that begins with a date
    [InlineData("2026-12-30 Motor=4")]                  // even one that looks like a row
    [InlineData("[Inne]")]
    public void The_owners_text_below_the_end_line_stays(string line)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 5);
        p.TestMatTick();
        string below = line + "\nx=1\n";
        a.V["CustomData"] = Data(a) + below;
        p.TestOrder("SteelPlate", 1);
        p.TestMatTick();
        Assert.EndsWith(Day(s) + " SteelPlate=6\n" + End + "\n" + below, Data(a));
        p = s.Boot();
        p.TestOrder("SteelPlate", 1);
        p.TestMatTick();
        Assert.EndsWith(Day(s) + " SteelPlate=7\n" + End + "\n" + below, Data(a));
        Assert.Equal(0, p.TestLogged("Motor"));
    }

    [Theory]
    [InlineData("opis [ZLECENIA] zachowaj mnie")]
    [InlineData(" [ZLECENIA] wciete")]
    public void The_tag_inside_a_line_of_the_owner_is_no_log(string note)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        Assert.Contains(Tag, note);
        string own = note + "\n" + Day(s) + " Motor=9\n";
        a.V["CustomData"] = own;
        var p = s.Boot();
        p.TestOrder("SteelPlate", 1);
        p.TestMatTick();
        Assert.StartsWith(own + Tag + " ", Data(a));
        Assert.Equal(new[] { Day(s) + " SteelPlate=1" }, Rows(a));
    }

    [Theory]
    [InlineData("wymiana silnika")]
    [InlineData("Motor=abc SteelPlate=5")]
    [InlineData("SteelPlate=5 =3")]
    [InlineData("SteelPlate=5 Girder")]
    [InlineData("SteelPlate=-5")]
    [InlineData("Motor=0.1")]
    [InlineData("Motor=0")]
    [InlineData("Motor=Infinity")]
    [InlineData("Motor=1e3")]
    public void In_a_block_without_its_end_line_a_dated_line_that_is_no_row_is_the_owners(string rest)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        string note = Day(s) + " " + rest + "\nreszta\n";
        a.V["CustomData"] = Top + "\n" + Day(s, 1) + " Motor=2\n" + note;       // the end line was deleted by hand
        var p = s.Boot();
        p.TestOrder("Girder", 1);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " Girder=1" }, Rows(a));                   // the old rows of the block are replaced
        Assert.EndsWith(End + "\n" + note, Data(a));
    }

    [Theory]
    [InlineData("[ZLECENIA] prywatna lista\nserwis\n")]
    [InlineData("[ZLECENIA]\n")]
    [InlineData("[ZLECENIA] prywatna lista\n2026-12-30 Motor=4\n[/ZLECENIA]\n")]
    public void A_line_of_the_owner_that_begins_with_the_tag_is_no_block_of_the_script(string own)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var b = s.Asm("Assembler 2");
        b.V["CustomData"] = own;
        var p = s.Boot();
        p.TestOrder("Motor", 1);
        p.TestMatTick();                                  // the log goes to the first one; the other is looked at and left alone
        Assert.Equal(own, Data(b));
        s.Remove(a);
        p.TestMatTick();                                  // now it goes to this one, below the owner's text
        Assert.StartsWith(own + Top, Data(b));
        Assert.Equal(new[] { Day(s) + " Motor=1" }, Rows(b));
        p = s.Boot();
        s.Command("");
        Assert.Equal(new[] { Day(s) + " Motor=1" }, Rows(b));
        s.Command("zlecenia-kasuj");
        Assert.Equal(own + Lines(b).First(l => l.StartsWith(Top)) + "\n" + End + "\n", Data(b));
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "")]
    [InlineData(true, " ")]
    [InlineData(false, " ")]
    [InlineData(true, "\t")]
    [InlineData(false, "   \t ")]
    public void A_block_that_lost_its_end_line_does_not_take_the_end_of_the_owners_section_below(bool sameRows, string indent)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("Motor", 4);
        p.TestMatTick();
        string top = Lines(a)[0], own = indent + "[ZLECENIA] prywatna lista\nserwis\n" + indent + "[/ZLECENIA]\nkoniec\n";
        a.V["CustomData"] = top + "\n" + Day(s) + (sameRows ? " Motor=4" : " Motor=9") + "\n" + own;    // the end line of the log is gone
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(top + "\n" + Day(s) + " Motor=4\n" + End + "\n" + own, Data(a));
        s.Command("zlecenia-kasuj");
        Assert.Equal(top + "\n" + End + "\n" + own, Data(a));
    }

    [Theory]
    [InlineData("Motor=abc")]
    [InlineData("bzdura")]
    [InlineData("")]
    public void A_row_spoiled_by_hand_inside_the_block_is_put_right_and_leaves_nothing_behind(string bad)
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("Motor", 4);
        p.TestMatTick();
        s.Now = s.Now.AddDays(1);
        p.TestOrder("Girder", 1);
        p.TestMatTick();
        string good = Data(a);
        a.V["CustomData"] = "nad\n" + good.Replace(Day(s, 1) + " Motor=4", bad == "" ? "" : Day(s, 1) + " " + bad) + "pod\n";
        Assert.NotEqual("nad\n" + good + "pod\n", Data(a));
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal("nad\n" + good + "pod\n", Data(a));
        s.Command("zlecenia-kasuj");
        Assert.Equal("nad\n" + Lines(a)[1] + "\n" + End + "\npod\n", Data(a));
    }

    [Fact]
    public void Text_written_into_the_custom_data_while_the_script_runs_stays()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 10);
        p.TestMatTick();
        a.V["CustomData"] = "[Gora]\na=1\n" + Data(a) + "2026-12-30 wymiana silnika\n[Dol]\nb=2\n";
        p.TestOrder("SteelPlate", 5);
        p.TestMatTick();
        Assert.StartsWith("[Gora]\na=1\n" + Tag + " ", Data(a));
        Assert.EndsWith(Day(s) + " SteelPlate=15\n" + End + "\n2026-12-30 wymiana silnika\n[Dol]\nb=2\n", Data(a));
        a.V["CustomData"] = Data(a).Replace("a=1", "a=7").Replace("b=2", "b=8");
        s.Now = s.Now.AddDays(1);
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        Assert.StartsWith("[Gora]\na=7\n" + Tag + " ", Data(a));
        Assert.EndsWith(Day(s) + " Motor=1\n" + End + "\n2026-12-30 wymiana silnika\n[Dol]\nb=8\n", Data(a));
    }

    // ------------------------------------------------------------ the text only shows the log

    [Fact]
    public void Rows_changed_by_hand_in_the_text_do_not_change_the_log()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("Motor", 3);
        p.TestMatTick();
        a.V["CustomData"] = Block(Day(s) + " Motor=999 Girder=5");
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(new SortedDictionary<string, double> { { "Motor", 3 } }, p.TestLogAll());
        Assert.Equal(new[] { Day(s) + " Motor=3" }, Rows(a));                    // and the text is put right
    }

    [Fact]
    public void A_block_on_an_assembler_built_into_a_base_without_a_log_is_not_taken_over()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        a.V["CustomData"] = "moje\n" + Block(Day(s) + " Motor=50");              // came with a blueprint or from another base
        var p = s.Boot();
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
        Assert.StartsWith("moje\n" + Top, Data(a));
        Assert.Empty(Rows(a));
    }

    [Fact]
    public void A_log_wiped_by_hand_comes_back_with_the_next_order_or_at_recompile()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 10);
        p.TestMatTick();
        a.V["CustomData"] = "moje\n";
        p.TestOrder("SteelPlate", 5);
        p.TestMatTick();
        Assert.StartsWith("moje\n" + Tag + " ", Data(a));
        Assert.Equal(new[] { Day(s) + " SteelPlate=15" }, Rows(a));
        a.V["CustomData"] = "";
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " SteelPlate=15" }, Rows(a));
    }

    // ------------------------------------------------------------ Storage

    [Fact]
    public void After_recompile_the_log_goes_on()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("SteelPlate", 100); p.TestOrder("Motor", 7);
        p.TestMatTick();
        s.Now = s.Now.AddDays(1);
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(new SortedDictionary<string, double> { { "Motor", 7 }, { "SteelPlate", 100 } }, p.TestLogAll());
        p.TestOrder("SteelPlate", 50);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s, 1) + " SteelPlate=100 Motor=7", Day(s) + " SteelPlate=50" }, Rows(a));
        p = s.Boot();                                     // the same day goes on in its row
        p.TestOrder("SteelPlate", 1);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s, 1) + " SteelPlate=100 Motor=7", Day(s) + " SteelPlate=51" }, Rows(a));
    }

    [Fact]
    public void Recompile_right_after_an_order_before_any_measurement_loses_it_only_then()
    {
        var s = new Station();
        s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("Motor", 3);
        p.TestMatTick();                                  // written
        p.TestOrder("Motor", 2);
        p.Save();                                         // the game saves before it stops the script
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(5, p.TestLogged("Motor"));
    }

    [Fact]
    public void A_save_before_the_log_was_read_keeps_it()
    {
        var s = new Station();
        s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("Motor", 3);
        p.TestMatTick();
        p = s.Boot();
        p.Save();                                         // the game saves right after the start
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(3, p.TestLogged("Motor"));
    }

    [Fact]
    public void A_new_programmable_block_starts_an_empty_log()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestOrder("Motor", 3);
        p.TestMatTick();
        s.NewPb();
        p = s.Boot();
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
        Assert.Empty(Rows(a));
    }

    [Fact]
    public void The_same_day_twice_in_storage_becomes_one_row()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        s.Seed(Day(s) + " Motor=4", Day(s) + " Motor=1 Girder=2");
        var p = s.Boot();
        p.TestOrder("Girder", 1);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " Motor=5 Girder=3" }, Rows(a));
    }

    [Theory]
    [InlineData("bzdura")]
    [InlineData("")]
    [InlineData("7")]
    [InlineData("abcd-12-30 Motor=9")]
    [InlineData("2026-13-45 Motor=9")]
    [InlineData("2026-12-30x Motor=9")]
    [InlineData("2026-12-30")]
    [InlineData("2026-12-30 Motor=0.1")]
    [InlineData("2026-12-30 Motor=Infinity")]
    [InlineData("2026-12-30 Motor=NaN")]
    [InlineData("2026-12-30 Motor=-3")]
    [InlineData("2026-12-30 Motor=3 Girder")]
    public void A_broken_row_in_storage_is_left_out_and_the_rows_around_it_are_kept(string row)
    {
        var s = new Station { Now = new DateTime(2026, 12, 30, 12, 0, 0) };
        s.Asm("Assembler 1");
        s.Seed(Day(s, 1) + " SteelPlate=5", row, Day(s) + " Girder=2");
        var p = s.Boot();
        p.TestMatTick();
        Assert.Equal(new SortedDictionary<string, double> { { "Girder", 2 }, { "SteelPlate", 5 } }, p.TestLogAll());
        Assert.False(double.IsInfinity(p.TestNeed("Iron")) || double.IsNaN(p.TestNeed("Iron")));
    }

    [Fact]
    public void Storage_of_the_version_before_the_log_is_read_as_before()
    {
        var s = new Station();
        s.Asm("Assembler 1");
        s.Storage = "B1;1;0;;";
        var p = s.Boot();
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        Assert.StartsWith("B1;1;0;;;", p.TestStorage);
        Assert.EndsWith(";" + Day(s) + " Motor=1", p.TestStorage);
    }

    // ------------------------------------------------------------ the days

    [Fact]
    public void A_day_older_than_the_window_goes_the_last_day_of_it_stays()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        DateTime start = s.Now;
        p.TestOrder("SteelPlate", 1);
        p.TestMatTick();
        s.Now = start.AddDays(1);
        p.TestOrder("Motor", 2);
        p.TestMatTick();
        s.Now = start.AddDays(Prog.TestLogDays - 1);      // the first day is the last one of the window
        p.TestMatTick();
        Assert.Equal(2, p.TestLogDaysKept);
        Assert.Equal(1, p.TestLogged("SteelPlate"));
        s.Now = start.AddDays(Prog.TestLogDays);          // now it is out
        p.TestMatTick();
        Assert.Equal(1, p.TestLogDaysKept);
        Assert.Equal(0, p.TestLogged("SteelPlate"));
        Assert.Equal(new[] { start.AddDays(1).ToString("yyyy-MM-dd") + " Motor=2" }, Rows(a));
        Assert.DoesNotContain("SteelPlate", p.TestStorage);
    }

    [Fact]
    public void Old_days_in_storage_are_dropped_at_recompile_too()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        s.Seed(Day(s, Prog.TestLogDays + 3) + " SteelPlate=999", Day(s, 1) + " Motor=4");
        var p = s.Boot();
        p.TestMatTick();
        Assert.Equal(new[] { Day(s, 1) + " Motor=4" }, Rows(a));
    }

    [Fact]
    public void A_day_ahead_of_the_clock_is_not_counted_until_the_clock_gets_there()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestMatTick();
        double nickel = p.TestNeed("Nickel"), kg = p.TestKg("Motor", "Nickel");
        Assert.True(kg > 0);
        p.TestOrder("Motor", 1000);
        p.TestMatTick();
        Assert.Equal(nickel + 1000 * kg, p.TestNeed("Nickel"), 6);
        s.Now = s.Now.AddDays(-21);                       // the clock of the server was put back
        p.TestMatTick();
        Assert.Equal(nickel, p.TestNeed("Nickel"), 6);
        Assert.Contains("Motor=1000", Data(a));           // kept: it counts again when its day comes
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(nickel, p.TestNeed("Nickel"), 6);
        s.Now = s.Now.AddDays(21);
        p.TestMatTick();
        Assert.Equal(nickel + 1000 * kg, p.TestNeed("Nickel"), 6);
    }

    // ------------------------------------------------------------ which assembler shows it

    [Fact]
    public void The_log_stays_on_the_assembler_that_shows_it_not_on_the_first_one()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        s.Seed(Day(s) + " Motor=4");
        second.V["CustomData"] = Block(Day(s) + " Motor=4");
        var p = s.Boot();
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        Assert.Equal("", Data(first));
        Assert.Equal(new[] { Day(s) + " Motor=5" }, Rows(second));
    }

    [Fact]
    public void An_assembler_with_Ignore_in_its_name_never_gets_the_log()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1 " + Prog.TestIgnore);
        var second = s.Asm("Assembler 2");
        var p = s.Boot();
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        Assert.Equal("", Data(first));
        Assert.Equal(0, Writes(first));
        Assert.Equal(new[] { Day(s) + " Motor=1" }, Rows(second));
    }

    [Fact]
    public void Ignore_written_into_the_name_later_moves_the_log_and_that_block_is_left_as_it_is()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        var p = s.Boot();
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        string was = Data(first);
        first.V["CustomName"] = "Assembler 1 " + Prog.TestIgnore;
        p.TestOrder("Motor", 2);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " Motor=3" }, Rows(second));
        p = s.Boot();
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        Assert.Equal(was, Data(first));
        Assert.Equal(new[] { Day(s) + " Motor=4" }, Rows(second));
    }

    [Fact]
    public void When_its_assembler_is_gone_the_log_moves_to_the_next_one()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        second.V["CustomData"] = "notatka\n";
        var p = s.Boot();
        p.TestOrder("SteelPlate", 100);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " SteelPlate=100" }, Rows(first));
        s.Remove(first);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " SteelPlate=100" }, Rows(second));
        Assert.StartsWith("notatka\n" + Tag + " ", Data(second));
        p.TestOrder("SteelPlate", 1);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " SteelPlate=101" }, Rows(second));
    }

    [Fact]
    public void Recompile_while_the_assembler_with_the_log_is_away_loses_nothing()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        var p = s.Boot();
        p.TestOrder("Motor", 5);
        p.TestMatTick();
        s.Remove(first);
        p = s.Boot();                                     // the script starts without it
        p.TestMatTick();
        Assert.Equal(5, p.TestLogged("Motor"));
        p.TestOrder("SteelPlate", 7);
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " Motor=5 SteelPlate=7" }, Rows(second));
    }

    [Fact]
    public void An_old_picture_of_the_log_on_an_assembler_that_comes_back_never_wins()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        first.V["CustomData"] = "moje\n";
        var p = s.Boot();
        p.TestOrder("Motor", 4);
        p.TestMatTick();
        s.Remove(first);                                  // undocked with the picture on it
        p.TestOrder("SteelPlate", 7);
        p.TestMatTick();
        s.Return(first);                                  // back, and the first one the script finds
        Assert.Contains("Motor=4", Data(first));
        s.Remove(second);                                 // while the script runs: the picture there is simply replaced
        p.TestMatTick();
        Assert.Equal(new[] { Day(s) + " Motor=4 SteelPlate=7" }, Rows(first));
        s.Return(second);
        p = s.Boot();                                     // two pictures now: one stays, the owner's text of both too
        p.TestMatTick();
        Assert.Equal(new SortedDictionary<string, double> { { "Motor", 4 }, { "SteelPlate", 7 } }, p.TestLogAll());
        Assert.Equal(1, new[] { first, second }.Count(HasLog));
        Assert.StartsWith("moje\n", Data(first));
    }

    [Fact]
    public void An_emptied_log_stays_empty_whatever_old_picture_turns_up()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        var p = s.Boot();
        p.TestOrder("Motor", 4);
        p.TestMatTick();
        s.Remove(first);
        p.TestMatTick();                                  // the log is shown on the second one now
        s.Command("zlecenia-kasuj");
        Assert.Empty(Rows(second));
        s.Return(first);
        s.Remove(second);
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
        Assert.Empty(Rows(first));
        p = s.Boot();
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
    }

    [Fact]
    public void No_empty_log_is_written_into_a_custom_data_that_has_none()
    {
        var s = new Station();
        var first = s.Asm("Assembler 1");
        var second = s.Asm("Assembler 2");
        second.V["CustomData"] = "notatka";
        var p = s.Boot();
        p.TestMatTick();
        s.Remove(first);
        p.TestMatTick();
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal("notatka", Data(second));
        Assert.Equal(0, Writes(second));
    }

    [Fact]
    public void No_assembler_at_all_does_not_break_the_measurement_and_the_log_is_kept()
    {
        var s = new Station();
        var p = s.Boot();
        p.TestMatTick();
        p.TestOrder("Motor", 1);
        p.TestMatTick();
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(1, p.TestLogged("Motor"));
    }

    // ------------------------------------------------------------ the argument

    [Fact]
    public void The_argument_empties_the_log_at_once_in_storage_and_in_the_text()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestMatTick();
        double iron = p.TestNeed("Iron");
        p.TestOrder("SteelPlate", 100);
        p.TestMatTick();
        s.Command("");                                    // the first run measures everything: the argument must not need that
        int writes = Writes(a);
        s.Command("zlecenia-kasuj");
        Assert.Equal(writes + 1, Writes(a));
        Assert.Empty(Rows(a));
        Assert.DoesNotContain("SteelPlate", p.TestStorage);
        p = s.Boot();                                     // no measurement in between
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
        Assert.Empty(Rows(a));
        Assert.Equal(iron, p.TestNeed("Iron"), 6);
    }

    [Fact]
    public void The_argument_right_after_the_start_empties_what_storage_had()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        s.Seed(Day(s) + " Motor=4");
        a.V["CustomData"] = Block(Day(s) + " Motor=4");
        s.Boot();
        s.Command("zlecenia-kasuj");
        var p = s.Boot();
        p.TestMatTick();
        Assert.Empty(p.TestLogAll());
        Assert.Empty(Rows(a));
    }

    // ------------------------------------------------------------ the wanted ingots

    [Fact]
    public void The_ingots_of_the_logged_orders_are_wanted_on_top()
    {
        var s = new Station();
        s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestMatTick();
        double iron = p.TestNeed("Iron"), nickel = p.TestNeed("Nickel"), cobalt = p.TestNeed("Cobalt");
        double fe = p.TestKg("SteelPlate", "Iron"), mFe = p.TestKg("Motor", "Iron"), mNi = p.TestKg("Motor", "Nickel");
        Assert.True(fe > 0 && mFe > 0 && mNi > 0, "the recipes of the script have changed");
        p.TestOrder("SteelPlate", 1000); p.TestOrder("Motor", 10);
        p.TestMatTick();
        Assert.Equal(iron + 1000 * fe + 10 * mFe, p.TestNeed("Iron"), 6);
        Assert.Equal(nickel + 10 * mNi, p.TestNeed("Nickel"), 6);
        Assert.Equal(cobalt, p.TestNeed("Cobalt"), 6);
    }

    [Fact]
    public void Orders_that_left_the_window_are_no_longer_wanted()
    {
        var s = new Station();
        s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestMatTick();
        double iron = p.TestNeed("Iron");
        p.TestOrder("SteelPlate", 1000);
        p.TestMatTick();
        Assert.True(p.TestNeed("Iron") > iron);
        s.Now = s.Now.AddDays(Prog.TestLogDays);
        p.TestMatTick();
        Assert.Equal(iron, p.TestNeed("Iron"), 6);
    }

    [Fact]
    public void A_component_the_script_has_no_recipe_for_is_kept_and_wants_nothing()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestMatTick();
        double iron = p.TestNeed("Iron");
        p.TestOrder("Cos", 5);
        p.TestMatTick();
        Assert.Equal(iron, p.TestNeed("Iron"), 6);
        Assert.Equal(new[] { Day(s) + " Cos=5" }, Rows(a));
    }

    [Fact]
    public void What_the_script_puts_into_a_queue_is_what_the_text_and_storage_say()
    {
        var s = new Station();
        var a = s.Asm("Assembler 1");
        var p = s.Boot();
        p.TestPlan((IMyAssembler)a.O, 1, 1e9);
        Assert.NotEmpty(s.Orders);
        p.TestMatTick();
        // The queue, by component.
        var queued = new SortedDictionary<string, double>();
        foreach (var o in s.Orders)
        {
            string name = p.TestName(o.Item2);
            Assert.NotEqual("", name);
            double n; queued.TryGetValue(name, out n); queued[name] = n + o.Item3;
        }
        Assert.Equal(queued, p.TestLogAll());
        // The text, read by the test itself: one row of today and nothing else.
        var rows = Rows(a);
        Assert.Single(rows);
        var parts = rows[0].Split(' ');
        Assert.Equal(Day(s), parts[0]);
        var written = new SortedDictionary<string, double>();
        foreach (var t in parts.Skip(1)) written.Add(t.Split('=')[0], double.Parse(t.Split('=')[1]));
        Assert.Equal(queued, written);
        // And a new script reads the same from Storage, nothing more and nothing less.
        a.V["CustomData"] = "";
        p = s.Boot();
        p.TestMatTick();
        Assert.Equal(queued, p.TestLogAll());
    }
}
