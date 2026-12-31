using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Prog = ScriptingClass.Program;

/// <summary>An inventory of the game: what is in it, whether a conveyor leads out of it and whether there is room.</summary>
public class Store
{
    public readonly Dictionary<MyItemType, double> Has = new Dictionary<MyItemType, double>();
    public bool Linked = true, Room = true;
    public readonly P Mock = new P(typeof(IMyInventory));
    public IMyInventory O { get { return (IMyInventory)Mock.O; } }
    public double Of(MyItemType t) { double n; Has.TryGetValue(t, out n); return n; }

    public Store()
    {
        Mock.F["GetItemAmount"] = a => (MyFixedPoint)Of((MyItemType)a[0]);
        Mock.F["FindItem"] = a => Of((MyItemType)a[0]) > 0 ? (object)new MyInventoryItem((MyItemType)a[0], 1, (MyFixedPoint)Of((MyItemType)a[0])) : null;
        Mock.F["CanTransferItemTo"] = a => Linked;
        Mock.F["CanItemsBeAdded"] = a => Room;
        Mock.F["TransferItemTo"] = a =>
        {
            var to = Stores[(IMyInventory)a[0]];
            var it = (MyInventoryItem)a[1];
            if (!Linked || !to.Room) return false;
            to.Has[it.Type] = to.Of(it.Type) + Of(it.Type);
            Has.Remove(it.Type);
            return true;
        };
        Stores[O] = this;
    }
    static readonly Dictionary<IMyInventory, Store> Stores = new Dictionary<IMyInventory, Store>();
}

/// <summary>An assembler: the blueprints it knows by name, its queue and what it has made.</summary>
public class Maker
{
    public readonly P Block;
    public readonly Store Made = new Store();
    public readonly List<KeyValuePair<string, double>> Queue = new List<KeyValuePair<string, double>>();
    public readonly HashSet<string> Knows = new HashSet<string>();
    public double Queued(string print) { return Queue.Where(q => q.Key == print).Sum(q => q.Value); }

    public Maker(Hull on, string name, params string[] knows)
    {
        Block = on.Add<IMyAssembler>(name, "Mode", MyAssemblerMode.Assembly);
        foreach (var k in knows) Knows.Add(k);
        Block.F["get_OutputInventory"] = a => Made.O;
        Block.F["GetInventory"] = a => Made.O;
        Block.F["CanUseBlueprint"] = a => Knows.Contains(((MyDefinitionId)a[0]).SubtypeName);
        Block.F["AddQueueItem"] = a =>
        {
            string print = ((MyDefinitionId)a[0]).SubtypeName;
            if (!Knows.Contains(print)) throw new InvalidOperationException("the game throws for a blueprint it does not know: " + print);
            Queue.Add(new KeyValuePair<string, double>(print, a[1] is MyFixedPoint ? (double)(MyFixedPoint)a[1] : Convert.ToDouble(a[1])));
            return null;
        };
        Block.F["GetQueue"] = a =>
        {
            var l = (List<MyProductionItem>)a[0];
            l.Clear();
            uint n = 0;
            foreach (var q in Queue) l.Add(new MyProductionItem(n++, MyDefinitionId.Parse("MyObjectBuilder_BlueprintDefinition/" + q.Key), (MyFixedPoint)q.Value));
            return null;
        };
    }
}

/// <summary>Ships say what they will take (ZAPAS): the assemblers of the base make what is short, once.</summary>
public class StockForShips
{
    const string Net = Prog.TestNetChannel;
    static readonly MyItemType Shell, Plate;
    static StockForShips()
    {
        // The types of the game are known once World has filled the registry.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(World).TypeHandle);
        Shell = new MyItemType("MyObjectBuilder_AmmoMagazine", "LargeCalibreAmmo"); Plate = MyItemType.MakeComponent("SteelPlate");
    }
    const string ShellPrint = "Position0120_LargeCalibreAmmo";

    static Store Box(Hull on, string name = "Kontener")
    {
        var s = new Store();
        on.Add<IMyCargoContainer>(name).F["GetInventory"] = a => s.O;
        return s;
    }

    static void Wish(World w, Ship s, string list, bool toAll = false)
    {
        var d = new MyTuple<long, long, string, string>(s.Pb, toAll ? 0 : w.Id, "ZAPAS", "lista=" + list + ";");
        if (toAll) w.Say(s, Net, d); else w.Tell(s, Net, d);
    }
    /// <summary>The ship says it every 10 s, as the protocol asks.</summary>
    static void Keep(World w, double sec, params KeyValuePair<Ship, string>[] wishes)
    {
        for (double t = 0; t < sec; t += 10) { foreach (var p in wishes) Wish(w, p.Key, p.Value); w.Sec(Math.Min(10, sec - t)); }
    }
    static KeyValuePair<Ship, string> By(Ship s, string list) { return new KeyValuePair<Ship, string>(s, list); }

    static List<string> Answers(World w, Ship to)
    {
        return w.Out(Net).Where(m => m.To == to.Pb && m.Data is MyTuple<long, long, string, string> && ((MyTuple<long, long, string, string>)m.Data).Item3 == "ZAPAS")
            .Select(m => ((MyTuple<long, long, string, string>)m.Data).Item4).ToList();
    }

    [Fact]
    public void What_is_short_is_ordered_once_however_often_the_ship_says_it()
    {
        var w = new World();
        var box = Box(w.Base); box.Has[Shell] = 30;
        var asm = new Maker(w.Base, "Montownia", ShellPrint);
        var s = w.Ship("Mysliwiec");
        Keep(w, 60, By(s, "AmmoMagazine/LargeCalibreAmmo:100"));
        Assert.Equal(70, asm.Queued(ShellPrint));
        Assert.Single(asm.Queue);
        Assert.Contains("ZAPAS dla statkow: LargeCalibreAmmo 30/100 +70 w kolejce", w.Panel);
        Assert.Empty(Answers(w, s));
    }

    [Fact]
    public void A_wish_said_to_everybody_counts_too_and_the_full_name_of_the_type_is_read()
    {
        var w = new World();
        Box(w.Base);
        var asm = new Maker(w.Base, "Montownia", ShellPrint);
        var s = w.Ship("Mysliwiec");
        w.Sec(1);                                             // the script listens on the channel from its first run on
        Wish(w, s, "MyObjectBuilder_AmmoMagazine/LargeCalibreAmmo:12", true);
        w.Sec(8);
        Assert.Equal(12, asm.Queued(ShellPrint));
    }

    [Fact]
    public void Parts_have_blueprints_with_and_without_Component_and_no_type_means_a_part()
    {
        var w = new World();
        Box(w.Base);
        var asm = new Maker(w.Base, "Montownia", "SteelPlate", "ConstructionComponent", "Position0080_NATO_25x184mmMagazine");
        var s = w.Drone("Spawacz");
        Wish(w, s, "SteelPlate:300,Component/Construction:40,AmmoMagazine/NATO_25x184mm:5");
        w.Sec(10);
        Assert.Equal(300, asm.Queued("SteelPlate"));
        Assert.Equal(40, asm.Queued("ConstructionComponent"));
        Assert.Equal(5, asm.Queued("Position0080_NATO_25x184mmMagazine"));
    }

    [Fact]
    public void The_wishes_of_two_ships_add_up_and_a_new_list_of_one_ship_takes_the_place_of_its_old_one()
    {
        var w = new World();
        var box = Box(w.Base); box.Has[Plate] = 100;
        var asm = new Maker(w.Base, "Montownia", "SteelPlate");
        Ship a = w.Drone("Spawacz 1"), b = w.Ship("Koparka");
        Keep(w, 20, By(a, "SteelPlate:200"), By(b, "Component/SteelPlate:150"));
        Assert.Equal(250, asm.Queued("SteelPlate"));
        // The first one has taken its part: it asks for less, and nothing more is ordered. An empty list ends its wish.
        Keep(w, 20, By(a, "SteelPlate:50"), By(b, "Component/SteelPlate:150"));
        Assert.Equal(250, asm.Queued("SteelPlate"));
        Keep(w, 20, By(a, ""), By(b, "Component/SteelPlate:150"));
        Assert.Contains("SteelPlate 100/150", w.Panel);
    }

    [Fact]
    public void What_is_in_a_queue_already_whoever_put_it_there_and_on_the_output_is_not_ordered_again()
    {
        var w = new World();
        Box(w.Base).Linked = false;
        Maker one = new Maker(w.Base, "Montownia 1", "SteelPlate"), two = new Maker(w.Base, "Montownia 2", "SteelPlate");
        one.Queue.Add(new KeyValuePair<string, double>("SteelPlate", 50));       // the welder drone ordered them itself
        two.Made.Linked = false; two.Made.Has[Plate] = 20;                       // made, and no way to a container
        var s = w.Drone("Spawacz");
        Keep(w, 30, By(s, "SteelPlate:100"));
        Assert.Equal(80, one.Queued("SteelPlate") + two.Queued("SteelPlate"));
        Assert.Equal(20, two.Made.Of(Plate));
    }

    [Fact]
    public void What_an_assembler_made_goes_to_a_container_with_room()
    {
        var w = new World();
        Store full = Box(w.Base, "Kontener pelny"), free = Box(w.Base, "Kontener wolny"), not = Box(w.Base, "Kontener " + Prog.TestIgnore);
        full.Room = false;
        var asm = new Maker(w.Base, "Montownia", ShellPrint);
        asm.Made.Has[Shell] = 40; asm.Made.Has[Plate] = 7;
        var s = w.Ship("Mysliwiec");
        Keep(w, 20, By(s, "AmmoMagazine/LargeCalibreAmmo:40"));
        Assert.Equal(40, free.Of(Shell));
        Assert.Equal(0, asm.Made.Of(Shell) + full.Of(Shell) + not.Of(Shell));
        Assert.Equal(7, asm.Made.Of(Plate));                 // nobody asked for it: it stays where the game left it
        Assert.Empty(asm.Queue);
    }

    [Fact]
    public void The_least_busy_assembler_gets_the_order_and_those_that_must_not_take_one_never_do()
    {
        var w = new World();
        Box(w.Base);
        var loop = new Maker(w.Base, "Montownia petla", "SteelPlate"); loop.Block.V["Repeating"] = true;
        var help = new Maker(w.Base, "Montownia pomoc", "SteelPlate"); help.Block.V["CooperativeMode"] = true;
        var undo = new Maker(w.Base, "Montownia rozbiorka", "SteelPlate"); undo.Block.V["Mode"] = MyAssemblerMode.Disassembly;
        var off = new Maker(w.Base, "Montownia wylaczona", "SteelPlate"); off.Block.V["Enabled"] = false;
        var not = new Maker(w.Base, "Montownia " + Prog.TestIgnore, "SteelPlate");
        var kit = new Maker(w.Base, "Zestaw", "SteelPlate"); kit.Block.V["BlockDefinition"] = World.Def("SurvivalKit", "SurvivalKitLarge");
        var busy = new Maker(w.Base, "Montownia zajeta", "SteelPlate");
        busy.Queue.Add(new KeyValuePair<string, double>("Girder", 5)); busy.Queue.Add(new KeyValuePair<string, double>("Motor", 5));
        var idle = new Maker(w.Base, "Montownia wolna", "SteelPlate");
        var s = w.Drone("Spawacz");
        Keep(w, 20, By(s, "SteelPlate:10"));
        Assert.Equal(10, idle.Queued("SteelPlate"));
        foreach (var m in new[] { loop, help, undo, off, not, kit, busy }) Assert.Equal(0, m.Queued("SteelPlate"));
        Assert.Empty(Answers(w, s));
    }

    [Fact]
    public void The_ship_is_told_what_will_not_be_made_here_and_not_too_often()
    {
        var w = new World();
        Box(w.Base);
        var loop = new Maker(w.Base, "Montownia petla", "SteelPlate"); loop.Block.V["Repeating"] = true;
        var asm = new Maker(w.Base, "Montownia", "Girder");
        var s = w.Drone("Spawacz");
        Keep(w, 30, By(s, "SteelPlate:10,Component/Girder:4,Component/Zmyslone:2"));
        Assert.Equal(4, asm.Queued("Girder"));
        Assert.Empty(loop.Queue);
        var said = Answers(w, s);
        Assert.InRange(said.Count, 1, (int)(30 / Prog.TestStockSaySec) + 1);
        // The assembler in a loop knows the plates: that may pass, so the ship is not told that there are none.
        Assert.Equal("brak=Component/Zmyslone;", said.Last());
        Assert.Contains("SteelPlate 0/10 montownie nie biora zlecen", w.Panel);
        Assert.Contains("Zmyslone 0/2 nie zrobie", w.Panel);
    }

    [Fact]
    public void A_wish_that_is_not_said_again_ends_and_what_is_in_the_queue_stays()
    {
        var w = new World();
        var box = Box(w.Base);
        var asm = new Maker(w.Base, "Montownia", ShellPrint);
        var s = w.Ship("Mysliwiec");
        Wish(w, s, "AmmoMagazine/LargeCalibreAmmo:10");
        w.Sec(10);
        Assert.Equal(10, asm.Queued(ShellPrint));
        w.Sec(Prog.TestStockKeep + Prog.TestStockEvery + 2);
        Assert.Equal(10, asm.Queued(ShellPrint));
        Assert.DoesNotContain("ZAPAS dla statkow", w.Panel);
        asm.Queue.Clear();                                    // made and taken by somebody else: nobody asks any more
        w.Sec(3 * Prog.TestStockEvery);
        Assert.Empty(asm.Queue);
    }

    [Fact]
    public void Stores_and_assemblers_of_a_docked_ship_are_not_those_of_the_base()
    {
        var w = new World();
        Box(w.Base);
        var asm = new Maker(w.Base, "Montownia", ShellPrint);
        var guest = w.Ship("Transportowiec");
        var hold = Box(guest.Hull, "Ladownia"); hold.Has[Shell] = 500;
        var theirs = new Maker(guest.Hull, "Montownia statku", ShellPrint);
        w.Dock(guest, w.PortA);
        var s = w.Ship("Mysliwiec");
        Keep(w, 20, By(s, "AmmoMagazine/LargeCalibreAmmo:10"));
        Assert.Equal(10, asm.Queued(ShellPrint));
        Assert.Empty(theirs.Queue);
        Assert.Equal(500, hold.Of(Shell));
    }

    [Fact]
    public void What_no_conveyor_brings_to_a_port_does_not_count_as_stock()
    {
        var w = new World();
        Store far = Box(w.Base, "Kontener bez rury"), near = Box(w.Base, "Kontener przy porcie");
        far.Linked = false; far.Has[Plate] = 500; near.Has[Plate] = 20;
        var port = new Store();
        w.PortA.F["GetInventory"] = a => port.O;
        var asm = new Maker(w.Base, "Montownia", "SteelPlate");
        var s = w.Drone("Spawacz");
        Keep(w, 20, By(s, "SteelPlate:100"));
        Assert.Equal(80, asm.Queued("SteelPlate"));
        Assert.Contains("SteelPlate 20/100", w.Panel);
    }

    [Fact]
    public void What_an_assembler_made_is_not_moved_to_a_container_without_a_way_to_a_port()
    {
        var w = new World();
        Store far = Box(w.Base, "Kontener bez rury"), near = Box(w.Base, "Kontener przy porcie");
        far.Linked = false;
        var port = new Store();
        w.PortA.F["GetInventory"] = a => port.O;
        var asm = new Maker(w.Base, "Montownia", "SteelPlate");
        asm.Made.Has[Plate] = 30;
        var s = w.Drone("Spawacz");
        Keep(w, 20, By(s, "SteelPlate:30"));
        Assert.Equal(0, far.Of(Plate));
        Assert.Equal(30, near.Of(Plate));
        Assert.Empty(asm.Queue);
    }

    [Fact]
    public void One_ship_cannot_ask_for_more_than_the_limit_of_one_thing()
    {
        var w = new World();
        Box(w.Base);
        var asm = new Maker(w.Base, "Montownia", "SteelPlate");
        var s = w.Drone("Spawacz");
        Keep(w, 20, By(s, "SteelPlate:200000"));
        Assert.Equal(Prog.TestStockMost, asm.Queued("SteelPlate"));
    }

    [Fact]
    public void Rubbish_in_a_list_is_passed_over()
    {
        var w = new World();
        Box(w.Base);
        var asm = new Maker(w.Base, "Montownia", "SteelPlate");
        var s = w.Drone("Spawacz");
        Wish(w, s, ",:5,SteelPlate,SteelPlate:x,SteelPlate:-3,Nie Ma Takiego Typu/X:5,SteelPlate:7.9,Component/Girder:NaN");
        w.Sec(10);
        Assert.Equal(7, asm.Queued("SteelPlate"));
        Assert.Single(asm.Queue);
    }
}
