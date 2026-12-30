using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>Ammunition in the port: Blueprint() and the order in the assembler of the base.</summary>
public class Tests7
{
    const string Item = "MediumCalibreAmmo";

    // item=blueprint pairs of AmmoBlueprints in the script.
    static string[][] Pairs() { return Prog.TestAmmoBlueprints.Split(',').Select(p => p.Split('=').Select(x => x.Trim()).ToArray()).Where(p => p.Length == 2).ToArray(); }
    static string BlueprintOf(string item) { var p = Pairs().FirstOrDefault(x => x[0] == item); return p == null ? item : p[1]; }

    static Drone Docked(World w, out Base b, int magazines)
    {
        Assert.True(Prog.TestOrderAmmo, "OrderAmmo is on in the script as it is tested");
        var d = new Drone(w);
        b = new Base(w, new Vector3D(1000, 0, 0));
        d.SitIn(b.Port);
        d.Magazine.Add(Drone.Ammo, magazines - 5);
        d.Boot();
        return d;
    }

    [Fact]
    public void Blueprint_maps_every_item_of_AmmoBlueprints()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Boot();
        Assert.NotEmpty(Pairs());
        foreach (var p in Pairs())
        {
            ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(p[1]);
            MyDefinitionId id;
            Assert.True(d.Prog.TestBlueprint((IMyAssembler)b.Assembler.O, p[0], out id));
            Assert.Equal(p[1], id.SubtypeName);
            Assert.Equal("MyObjectBuilder_BlueprintDefinition", id.TypeId.ToString());
        }
    }

    [Fact]
    public void Blueprint_of_the_assault_cannon_shell()
    {
        // The pair the script ships with: the game calls the blueprint of this magazine Position0110_MediumCalibreAmmo (Blueprints.sbc).
        Assert.Equal("Position0110_MediumCalibreAmmo", BlueprintOf(Item));
    }

    [Fact]
    public void Blueprint_without_an_entry_tries_the_name_of_the_item()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Boot();
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add("Missile200mm");
        MyDefinitionId id;
        Assert.True(d.Prog.TestBlueprint((IMyAssembler)b.Assembler.O, "Missile200mm", out id));
        Assert.Equal("Missile200mm", id.SubtypeName);
    }

    [Fact]
    public void Blueprint_false_when_the_assembler_cannot_make_it()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Boot();
        MyDefinitionId id;
        Assert.False(d.Prog.TestBlueprint((IMyAssembler)b.Assembler.O, Item, out id));
    }

    [Fact]
    public void Blueprint_false_when_the_assembler_throws()
    {
        // The game throws for a blueprint it does not know.
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        d.Boot();
        b.Assembler.F["CanUseBlueprint"] = a => { throw new InvalidOperationException("no such blueprint"); };
        MyDefinitionId id;
        Assert.False(d.Prog.TestBlueprint((IMyAssembler)b.Assembler.O, Item, out id));
    }

    [Fact]
    public void In_the_port_it_orders_the_missing_ammunition_once()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b, 4);       // room for 10
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        d.Run(5);
        var q = w.Ordered(b.Assembler);
        Assert.Single(q);
        Assert.Equal(BlueprintOf(Item), q[0].Key.SubtypeName);
        Assert.Equal(6, q[0].Value);
        Assert.Contains("Amunicja: zamowiono 6", d.Panel);
        // While that is in her queue it does not order again.
        d.Run(60);
        Assert.Single(w.Ordered(b.Assembler));
        Assert.Contains("Amunicja: w kolejce 6", d.Panel);
    }

    [Fact]
    public void In_the_port_it_takes_what_the_base_has_and_orders_nothing()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b, 4);
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        b.Stock.Add(Drone.Ammo, 50);
        d.Run(5);
        Assert.Equal(10, d.Magazine.Amount(Item));
        Assert.Equal(44, b.Stock.Amount(Item));
        Assert.Empty(w.Ordered(b.Assembler));
        Assert.Contains("Amunicja: pobrano 6", d.Panel);
    }

    [Fact]
    public void The_base_has_some_it_takes_them_and_orders_the_rest()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b, 4);
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        b.Stock.Add(Drone.Ammo, 2);
        d.Run(5);
        Assert.Equal(6, d.Magazine.Amount(Item));
        Assert.Equal(4, w.Ordered(b.Assembler).Single().Value);
    }

    [Fact]
    public void An_empty_drone_orders_too()
    {
        // No ammunition at all: "not ready", and all the more a reason to order.
        Base b;
        var w = new World(); var d = Docked(w, out b, 0);
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        d.Run(5);
        Assert.Equal("brak amunicji", d.Prog.TestNotReady());
        Assert.Equal(10, w.Ordered(b.Assembler).Single().Value);
    }

    [Fact]
    public void No_assembler_that_makes_it_is_said_on_the_panel()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b, 4);
        d.Run(5);
        Assert.Empty(w.Ordered(b.Assembler));
        Assert.Contains("Amunicja: baza nie ma zapasu ani assemblera", d.Panel);
    }

    [Fact]
    public void An_assembler_switched_off_gets_no_order()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b, 4);
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        b.Assembler.V["Enabled"] = false;
        d.Run(5);
        Assert.Empty(w.Ordered(b.Assembler));
    }

    [Fact]
    public void Full_guns_order_nothing()
    {
        Base b;
        var w = new World(); var d = Docked(w, out b, 10);
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        b.Stock.Add(Drone.Ammo, 50);
        d.Run(15);
        Assert.Empty(w.Ordered(b.Assembler));
        Assert.Equal(50, b.Stock.Amount(Item));
    }

    [Fact]
    public void In_space_it_orders_nothing()
    {
        var w = new World(); var d = new Drone(w); var b = new Base(w, new Vector3D(1000, 0, 0));
        ((System.Collections.Generic.HashSet<string>)b.Assembler.V["Makes"]).Add(BlueprintOf(Item));
        d.Magazine.Add(Drone.Ammo, -3);
        d.Boot(); d.Run(15);
        Assert.Empty(w.Ordered(b.Assembler));
    }
}
