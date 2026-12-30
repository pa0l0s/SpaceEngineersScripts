using System.Collections.Generic;
using System.Linq;
using Xunit;
using Program = ScriptingClass.Program;

// Task 21: only the turrets marked [Cel] serve the target of "cel", and they shoot as far as their shells fly, not as far as Range.

public partial class Chosen18
{
    static string NameOf(P gun) { return gun.Get<string>("CustomName"); }
    static void Unmark(P gun) { gun.V["CustomName"] = NameOf(gun).Replace(" [Cel]", ""); }

    // As in the game: the range slider of every turret ends at 800 m.
    void GameRanges() { foreach (var t in ship.Turrets) t.V["MaxRange"] = 800f; }

    [Theory(DisplayName = "t21 zasieg strzalu: artyleria 2000 m, assault 1400 m, mimo Range 800; inna oznaczona wiezyczka do swojego Range")]
    [InlineData(700, true, true, true)]
    [InlineData(900, true, true, false)]
    [InlineData(1370, true, true, false)]
    [InlineData(1450, true, false, false)]
    [InlineData(1990, true, false, false)]
    [InlineData(2050, false, false, false)]
    public void ShellRange(double far, bool art, bool assault, bool gatling)
    {
        GameRanges();
        AllAimed();
        Start();
        Assert.All(ship.Turrets, t => Assert.Equal(800f, t.Get<float>("Range")));
        ahead = Put(far);
        w.Tick("cel");
        Assert.Equal(500, Lock);
        w.Sec(2);
        // The turrets stand up to 12 cells from the cockpit: none of the distances is that near a limit.
        Assert.All(ship.Artillery, t => Assert.Equal(art, Fires(t)));
        Assert.All(ship.Assault, t => Assert.Equal(assault, Fires(t)));
        Assert.All(ship.Gatlings.Concat(ship.InteriorTurrets), t => Assert.Equal(gatling, Fires(t)));
    }

    [Fact(DisplayName = "t21 wiezyczka bez [Cel]: nie dostaje celu, nie strzela, Shoot wlaczony recznie zostaje, po puszczeniu nie jest zerowana")]
    public void OnlyTheMarked()
    {
        AllAimed();
        var marked = new[] { ship.Artillery[2], ship.Assault[0] };
        foreach (var t in ship.Turrets.Except(marked)) Unmark(t);
        Start();
        P byHand = ship.Gatlings[0];
        byHand.V["Shoot"] = true;
        var resets = AllResets;
        var writes = ship.Turrets.Select(ShootWrites).ToArray();
        foreach (var l in tracked.Values) l.Clear();
        ahead = Put(1200);
        w.Tick("cel");
        w.Sec(7);
        Assert.All(marked, t => Assert.True(Fires(t)));
        Assert.All(marked, t => Assert.NotEmpty(tracked[t]));
        Assert.All(ship.Turrets.Except(marked), t => Assert.Empty(tracked[t]));
        Assert.All(ship.Turrets.Except(marked).Except(new[] { byHand }), t => Assert.False(Fires(t)));
        Assert.True(Fires(byHand));
        Assert.Contains("(wycelowane 2/2)", Combat);
        w.Tick("pusc");
        w.Sec(2);
        Assert.True(Fires(byHand));
        var all = ship.Turrets.ToList();
        for (int i = 0; i < all.Count; i++)
        {
            bool mine = marked.Contains(all[i]);
            Assert.Equal(resets[i] + (mine ? 1 : 0), Resets(all[i]));
            if (!mine) Assert.Equal(writes[i], ShootWrites(all[i]));
            else Assert.False(Fires(all[i]));
        }
    }

    [Fact(DisplayName = "t21 zadna wiezyczka bez [Cel]: cel jest, nikt nie strzela, ekran mowi czego brak")]
    public void NoneMarked()
    {
        AllAimed();
        foreach (var t in ship.Turrets) Unmark(t);
        Choose();
        w.Sec(7);
        Quiet();
        Assert.Equal(0, Tracks);
        Assert.Contains("(BRAK WIEZYCZEK [Cel])", Combat);
    }

    [Fact(DisplayName = "t21 [Cel] zdjete w trakcie celu: wiezyczka oddana raz i cicha; dopisane w trakcie: dolacza")]
    public void MarkChangedOnTheWay()
    {
        AllAimed();
        P gun = ship.Artillery[0], late = ship.Artillery[1];
        Unmark(late);
        Choose();
        w.Sec(2);
        Assert.True(Fires(gun));
        Assert.False(Fires(late));
        int resets = Resets(gun);
        Unmark(gun);
        late.V["CustomName"] = NameOf(late) + " [Cel]";
        w.Sec(2);
        Assert.False(Fires(gun));
        Assert.Equal(resets + 1, Resets(gun));
        Assert.True(Fires(late));
        int n = tracked[gun].Count;
        w.Sec(2);
        Assert.Equal(n, tracked[gun].Count);
        Assert.Equal(resets + 1, Resets(gun));
    }

    [Fact(DisplayName = "t21 nazwy: [Cel] zostaje za nowa nazwa, numery sie nie powtarzaja, nazwana juz wiezyczka z dopisanym [Cel] nie zmienia nazwy")]
    public void TheMarkOutlivesTheName()
    {
        Unmark(ship.Assault[1]);
        Start();
        var names = ship.Turrets.Select(NameOf).ToList();
        Assert.Equal(names.Count, names.Select(n => n.Replace(" [Cel]", "")).Distinct().Count());
        Assert.Equal(17, names.Count(n => n.EndsWith(" [Cel]")));
        Assert.DoesNotContain(names, n => n.Contains("Turret"));
        Assert.False(NameOf(ship.Assault[1]).Contains("[Cel]"));
        ship.Assault[1].V["CustomName"] = NameOf(ship.Assault[1]) + " [Cel]";
        names = ship.Turrets.Select(NameOf).ToList();
        w.Tick("odswiez");
        w.Sec(8);
        Assert.Equal(names, ship.Turrets.Select(NameOf).ToList());
    }

    [Fact(DisplayName = "t21 znacznik w Custom Data albo malymi literami w nazwie: wiezyczka tez strzela; nazwa bez znacznika zostaje bez niego")]
    public void MarkedInCustomData()
    {
        AllAimed();
        P data = ship.Artillery[0], small = ship.Artillery[1], none = ship.Artillery[2];
        foreach (var t in ship.Turrets) Unmark(t);
        data.V["CustomData"] = "moje\n[cel]\n";
        small.V["CustomName"] = NameOf(small) + " [cel]";
        Choose();
        w.Sec(7);
        Assert.True(Fires(data));
        Assert.True(Fires(small));
        Assert.False(Fires(none));
        Assert.DoesNotContain("[", NameOf(data));
        Assert.Equal("moje\n[cel]\n", data.Get<string>("CustomData"));
        Assert.Contains("(wycelowane 2/2)", Combat);
    }
}
