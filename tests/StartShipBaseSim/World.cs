using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Serialization;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRage.ObjectBuilders;

/// <summary>A station with a programmable block and whatever a test adds. Boot is Recompile: a new script on the same blocks.</summary>
public class Station
{
    public readonly P Grid, Pb;
    public readonly List<P> Blocks = new List<P>();
    /// <summary>The clock of the server, as the script sees it.</summary>
    public DateTime Now = new DateTime(2026, 12, 30, 12, 0, 0);
    public ScriptingClass.Program Prog;
    public string Echo = "";
    /// <summary>The Storage of the programmable block: Boot hands it to the new script as the old one left it.</summary>
    public string Storage = "";
    /// <summary>What the script put into the queues: assembler, blueprint, pieces.</summary>
    public readonly List<Tuple<P, MyDefinitionId, double>> Orders = new List<Tuple<P, MyDefinitionId, double>>();
    long _nextId = 100001;

    static Station()
    {
        // The game runs scripts with a culture that writes 6.5, whatever Windows is set to: so do the tests.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        // BlockDefinition looks its type names up in this registry. Once in the process.
        var builders = Assembly.Load("SpaceEngineers.ObjectBuilders");
        foreach (var a in new[] { builders, typeof(MyObjectBuilderType).Assembly, typeof(MyDefinitionId).Assembly, typeof(MyGridProgram).Assembly }.Distinct())
            MyObjectBuilderType.RegisterFromAssembly(a, true);
    }

    public Station()
    {
        Grid = new P(typeof(IMyCubeGrid));
        Grid.V["EntityId"] = _nextId++; Grid.V["CustomName"] = "Baza"; Grid.V["IsStatic"] = true;
        Pb = Block(typeof(IMyProgrammableBlock), "PB", "MyProgrammableBlock", "LargeProgrammableBlock");
    }

    public P Block(Type type, string name, string defType, string subtype)
    {
        var b = new P(type);
        b.V["EntityId"] = _nextId++; b.V["CustomName"] = name; b.V["CustomData"] = ""; b.V["DetailedInfo"] = "";
        b.V["CubeGrid"] = Grid.O;
        b.V["BlockDefinition"] = new SerializableDefinitionId(MyObjectBuilderType.Parse("MyObjectBuilder_" + defType), subtype);
        b.V["IsWorking"] = true; b.V["IsFunctional"] = true; b.V["Enabled"] = true; b.V["Closed"] = false;
        b.F["IsSameConstructAs"] = a => !b.Get<bool>("Closed");
        Blocks.Add(b);
        return b;
    }

    /// <summary>An assembler with an empty queue that can make everything; its orders go to Orders.</summary>
    public P Asm(string name)
    {
        var a = Block(typeof(IMyAssembler), name, "Assembler", "LargeAssembler");
        a.V["Mode"] = MyAssemblerMode.Assembly; a.V["IsQueueEmpty"] = true;
        a.F["CanUseBlueprint"] = x => true;
        a.F["AddQueueItem"] = x => { Orders.Add(Tuple.Create(a, (MyDefinitionId)x[0], Convert.ToDouble(x[1], CultureInfo.InvariantCulture))); return null; };
        return a;
    }

    /// <summary>An O2/H2 generator, switched off.</summary>
    public P Gen(string name)
    {
        var g = Block(typeof(IMyGasGenerator), name, "OxygenGenerator", "");
        g.V["Enabled"] = false;
        return g;
    }

    /// <summary>The programmable block is built anew: nothing in its Storage. Boot after it.</summary>
    public void NewPb() { Prog = null; Storage = ""; }

    /// <summary>The block is ground down: the script holds a closed block until its next look around.</summary>
    public void Remove(P b) { b.V["Closed"] = true; Blocks.Remove(b); }
    /// <summary>A block that was away (a part undocked, then docked again) is back, as the first one the script finds.</summary>
    public void Return(P b) { b.V["Closed"] = false; Blocks.Insert(0, b); }

    /// <summary>Puts the script into the programmable block and compiles it, like Recompile in the game.</summary>
    public ScriptingClass.Program Boot()
    {
        if (Prog != null) Storage = Prog.TestStorage;
        var runtime = new P(typeof(IMyGridProgramRuntimeInfo));
        runtime.V["MaxInstructionCount"] = 50000; runtime.V["LastRunTimeMs"] = 0.1; runtime.V["TimeSinceLastRun"] = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 6);
        Prog = (ScriptingClass.Program)FormatterServices.GetUninitializedObject(typeof(ScriptingClass.Program));
        var terminal = new P(typeof(IMyGridTerminalSystem));
        terminal.F["GetBlocksOfType"] = a => { Collect((IList)a[0], (Delegate)a[1]); return null; };
        terminal.F["GetBlocks"] = a => { Collect((IList)a[0], null); return null; };
        terminal.F["GetBlockWithId"] = a => Blocks.Select(b => b.O).Cast<IMyTerminalBlock>().FirstOrDefault(b => b.EntityId == (long)a[0]);
        var igc = new P(typeof(IMyIntergridCommunicationSystem));
        var ear = new P(typeof(IMyBroadcastListener));      // nobody talks to the script
        igc.F["RegisterBroadcastListener"] = x => ear.O;
        // The game fills these before the constructor of the script runs: so do we.
        var parts = new Dictionary<Type, object>
        {
            { typeof(IMyGridTerminalSystem), terminal.O },
            { typeof(IMyProgrammableBlock), Pb.O },
            { typeof(IMyGridProgramRuntimeInfo), runtime.O },
            { typeof(IMyGridProgramWorldInfo), new P(typeof(IMyGridProgramWorldInfo)).O },
            { typeof(Action<string>), (Action<string>)(t => Echo += t + "\n") },
            { typeof(Func<IMyIntergridCommunicationSystem>), (Func<IMyIntergridCommunicationSystem>)(() => (IMyIntergridCommunicationSystem)igc.O) },
            { typeof(string), Storage },
        };
        foreach (var f in typeof(MyGridProgram).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            object part;
            if (parts.TryGetValue(f.FieldType, out part)) f.SetValue(Prog, part);
        }
        try { typeof(ScriptingClass.Program).GetConstructor(Type.EmptyTypes).Invoke(Prog, null); }
        catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
        Prog.TestClock(() => Now);
        return Prog;
    }

    /// <summary>The owner runs the block with an argument.</summary>
    public void Command(string arg)
    {
        try { Prog.Main(arg, UpdateType.Terminal); }
        catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
    }

    /// <summary>Storage as a script left it that had these rows in its log.</summary>
    public void Seed(params string[] rows) { Prog = null; Storage = "B1;0;0;;;" + string.Join("|", rows); }

    // Fills a List<T> of the script with what is a T and passes the filter.
    void Collect(IList list, Delegate filter)
    {
        if (list == null) return;
        Type type = list.GetType().GetGenericArguments()[0];
        list.Clear();
        foreach (object o in Blocks.Select(b => b.O).ToList())
        {
            if (!type.IsInstanceOfType(o)) continue;
            try { if (filter != null && !(bool)filter.DynamicInvoke(o)) continue; }
            catch (TargetInvocationException e) { ExceptionDispatchInfo.Capture(e.InnerException).Throw(); }
            list.Add(o);
        }
    }
}
