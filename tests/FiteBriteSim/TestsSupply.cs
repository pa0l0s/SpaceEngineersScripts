using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>Uranium, ice and spare ammunition taken from the base in the port, up to the amounts in Custom Data.</summary>
public class TestsSupply
{
    static readonly string[] Kinds = { "LargeCalibreAmmo", "MediumCalibreAmmo", "NATO_25x184mm", "AntiPersonnelTurret_Mag" };

    // The ship with two reactors, a generator and three containers; the middle one is nearest to the centre. The base has plenty of all.
    class Rig
    {
        public readonly World W = new World();
        public readonly Drone D;
        public readonly Base B;
        public readonly P[] Reac = new P[2], Box = new P[3];
        public readonly P Gen, H2;
        public readonly List<string> Moves = new List<string>();

        public Rig(bool docked = true, bool stocked = true)
        {
            D = new Drone(W);
            for (int i = 0; i < 2; i++)
            {
                Reac[i] = W.Add<IMyReactor>("Small Reactor " + (i + 1), "Position", new Vector3I(i, -2, 0), "MaxOutput", 15f, "UseConveyorSystem", true);
                W.GiveCargo(Reac[i]);
            }
            Gen = W.Add<IMyGasGenerator>("O2/H2 Generator", "Position", new Vector3I(0, -1, 0), "UseConveyorSystem", true);
            W.GiveCargo(Gen);
            H2 = W.Add<IMyGasTank>("Hydrogen Tank", "Position", new Vector3I(0, -3, -1), "BlockDefinition", World.Def("OxygenTank", "LargeHydrogenTankSmall"), "FilledRatio", 0.5);
            int[] y = { 5, -1, -7 };
            for (int i = 0; i < 3; i++) { Box[i] = W.Add<IMyCargoContainer>("Cargo " + i, "Position", new Vector3I(0, y[i], 1)); W.GiveCargo(Box[i], 15); }
            B = new Base(W, new Vector3D(1000, 0, 0));
            if (stocked)
            {
                B.Stock.Add("Ingot", "Uranium", 1000); B.Stock.Add("Ore", "Ice", 100000);
                foreach (string k in Kinds) B.Stock.Add("AmmoMagazine", k, 1000);
            }
            if (docked) D.SitIn(B.Port);
        }

        public double Uran(int i) { return W.CargoOf(Reac[i]).Amount("Uranium"); }
        public double Ice { get { return W.CargoOf(Gen).Amount("Ice"); } }
        public double Ammo(int box, string kind) { return W.CargoOf(Box[box]).Amount(kind); }
        public string Data(P b) { return b.Get<string>("CustomData"); }
        /// <summary>Transfers asked for so far, out of any inventory.</summary>
        public int Sent { get { return W.Blocks.Where(b => ((IMyTerminalBlock)b.O).HasInventory).Sum(b => W.CargoOf(b).Inv.Count("TransferItemTo")); } }
        public int Looked { get { return B.Stock.Inv.Count("FindItem"); } }
        public string Line { get { return D.Panel.Split('\n').FirstOrDefault(l => l.StartsWith("Zapas")) ?? ""; } }
        public void AllZero(params P[] but)
        {
            foreach (var r in Reac) if (!but.Contains(r)) r.V["CustomData"] = "Uran=0";
            if (!but.Contains(Gen)) Gen.V["CustomData"] = "Lod=0";
            if (!but.Contains(Box[1])) Box[1].V["CustomData"] = string.Join("\n", Kinds.Select(k => "Zapas " + k + "=0"));
        }
    }

    [Fact]
    public void Refresh_WritesDefaults_OnlyWhereMissing()
    {
        var r = new Rig(false);
        r.Reac[1].V["CustomData"] = "Uran=5";
        r.Box[1].V["CustomData"] = "Zapas LargeCalibreAmmo=0";
        r.D.Boot();
        Assert.Equal("Uran=20", r.Data(r.Reac[0]));
        Assert.Equal("Uran=5", r.Data(r.Reac[1]));
        Assert.Equal("Lod=500", r.Data(r.Gen));
        var lines = r.Data(r.Box[1]).Split('\n');
        Assert.Equal("Zapas LargeCalibreAmmo=0", lines[0]);
        Assert.Equal(Kinds.Skip(1).Select(k => "Zapas " + k + "=20").OrderBy(x => x), lines.Skip(1).OrderBy(x => x));
        // Again, by odswiez and by Recompile: nothing is written twice.
        string was = r.Data(r.Box[1]);
        r.W.Tick("odswiez"); r.D.Boot(r.D.Storage);
        Assert.Equal(was, r.Data(r.Box[1]));
        Assert.Equal("Uran=20", r.Data(r.Reac[0]));
        // A block built later gets its line by odswiez.
        r.Reac[0].V["CustomData"] = "";
        r.W.Tick("odswiez");
        Assert.Equal("Uran=20", r.Data(r.Reac[0]));
    }

    [Fact]
    public void Refresh_KeepsOtherCustomData()
    {
        var r = new Rig(false);
        r.D.Pb.V["CustomData"] = "Baza=1000;0;0;100";
        r.Reac[0].V["CustomData"] = "moje\nuran = 7 ";       // as a person writes it
        r.Gen.V["CustomData"] = "moje";
        r.Box[1].V["CustomData"] = "moje\n";
        r.D.Boot();
        Assert.Equal("Baza=1000;0;0;100", r.Data(r.D.Pb));
        Assert.Equal("moje\nuran = 7 ", r.Data(r.Reac[0]));
        Assert.Equal("moje\nLod=500", r.Data(r.Gen));
        Assert.StartsWith("moje\nZapas ", r.Data(r.Box[1]));
        Assert.DoesNotContain("Zapas", r.Data(r.Box[0]) + r.Data(r.Box[2]));
    }

    [Fact]
    public void Refresh_PicksContainerNearestCentre_TagsIt_WritesDefaults()
    {
        var r = new Rig(false);
        r.D.Boot();
        Assert.EndsWith("Cargo 1 [Ammo]", r.Box[1].Get<string>("CustomName"));
        Assert.DoesNotContain("[Ammo]", r.Box[0].Get<string>("CustomName") + r.Box[2].Get<string>("CustomName"));
        foreach (string k in Kinds) Assert.Contains("Zapas " + k + "=20", r.Data(r.Box[1]));
        r.W.Tick("odswiez");
        Assert.EndsWith("Cargo 1 [Ammo]", r.Box[1].Get<string>("CustomName"));
    }

    [Fact]
    public void Refresh_IgnoredContainer_IsNotPicked()
    {
        var r = new Rig(false);
        r.Box[1].V["CustomName"] = "Cargo 1 Ignore";
        r.D.Boot();
        Assert.DoesNotContain("[Ammo]", r.Box[1].Get<string>("CustomName"));
        Assert.Equal(1, r.Box.Count(b => b.Get<string>("CustomName").Contains("[Ammo]")));
    }

    [Fact]
    public void Refresh_TaggedContainerWins()
    {
        var r = new Rig(false);
        r.Box[2].V["CustomName"] = "Skrzynia [ammo]";
        r.D.Boot();
        Assert.Contains("Zapas LargeCalibreAmmo=20", r.Data(r.Box[2]));
        Assert.Equal("", r.Data(r.Box[1]));
        Assert.DoesNotContain("[Ammo]", string.Concat(r.Box.Select(b => b.Get<string>("CustomName"))));
    }

    [Fact]
    public void Refresh_TagStaysAfterTheNearestIsDestroyed_NoSecondTag()
    {
        var r = new Rig(false);
        r.D.Boot();
        r.W.Tick("odswiez");
        Assert.Equal(1, r.Box.Count(b => b.Get<string>("CustomName").Contains("[Ammo]")));
        r.W.Destroy(r.Box[1]);
        r.W.Tick("odswiez"); r.W.Tick("odswiez");
        var tagged = r.Box.Where(b => !b.Get<bool>("Closed") && b.Get<string>("CustomName").Contains("[Ammo]")).ToList();
        Assert.Single(tagged);
        Assert.Contains("Zapas LargeCalibreAmmo=20", r.Data(tagged[0]));
        // The old one is welded back without a tag: the choice stays.
        r.Box[1].V["Closed"] = false; r.Box[1].V["IsFunctional"] = true; r.Box[1].V["CustomName"] = "Cargo 1"; r.Box[1].V["CustomData"] = "";
        r.W.Tick("odswiez");
        Assert.DoesNotContain("[Ammo]", r.Box[1].Get<string>("CustomName"));
        Assert.Equal("", r.Data(r.Box[1]));
    }

    // In a domain of its own, see TestsRadio: a static readonly is a constant to code that is compiled already.
    public class NameBlocksOff : MarshalByRefObject
    {
        public string[] Run()
        {
            typeof(ScriptingClass.Program).GetField("NameBlocks", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
            var r = new Rig(false);
            r.D.Boot();
            return new[] { string.Join(",", r.Box.Select(b => b.Get<string>("CustomName"))), r.Data(r.Box[0]) + r.Data(r.Box[2]), r.Data(r.Box[1]) };
        }
    }

    [Fact]
    public void Refresh_NameBlocksOff_UsesNearest_NoRename()
    {
        var here = AppDomain.CurrentDomain;
        var other = AppDomain.CreateDomain("noNames", null, here.SetupInformation);
        try
        {
            var got = ((NameBlocksOff)other.CreateInstanceFromAndUnwrap(typeof(NameBlocksOff).Assembly.Location, typeof(NameBlocksOff).FullName)).Run();
            Assert.Equal("Cargo 0,Cargo 1,Cargo 2", got[0]);
            Assert.Equal("", got[1]);
            Assert.Contains("Zapas LargeCalibreAmmo=20", got[2]);
        }
        finally { AppDomain.Unload(other); }
    }

    [Fact]
    public void Docked_ReactorBelowTarget_FilledToTarget_NotAbove()
    {
        var r = new Rig();
        r.W.CargoOf(r.Reac[0]).Add("Ingot", "Uranium", 3.5);
        r.AllZero(r.Reac[0]);
        r.D.Boot(); r.D.Run(30);
        Assert.Equal("Docked", r.D.State);
        Assert.Equal(20, r.Uran(0), 3);
        Assert.Equal(1000 - 16.5, r.B.Stock.Amount("Uranium"), 3);
        Assert.Equal("Zapas: uran 20/20", r.Line);
    }

    [Fact]
    public void Docked_MoreThanTheTarget_StaysAboard()
    {
        var r = new Rig();
        r.W.CargoOf(r.Reac[0]).Add("Ingot", "Uranium", 90);
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(90, r.Uran(0), 3);
        Assert.Contains("uran 40/40", r.Line);
    }

    [Fact]
    public void Docked_TwoReactors_EachToItsOwnTarget()
    {
        var r = new Rig();
        r.Reac[1].V["CustomData"] = "Uran=7,5";
        r.D.Boot(); r.D.Run(40);
        Assert.Equal(20, r.Uran(0), 3);
        Assert.Equal(7.5, r.Uran(1), 3);
    }

    [Fact]
    public void Docked_GeneratorIce_FilledToTarget()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(40);
        Assert.Equal(500, r.Ice, 3);
        Assert.Contains("lod 500/500", r.Line);
        Assert.True(r.Gen.Get<bool>("Enabled"));                 // the tank is half empty: it works in the port as before
    }

    [Fact]
    public void Docked_IceIsBurnt_FilledAgain_NotForEveryCrumb()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(60);
        int sent = r.Sent;
        r.W.CargoOf(r.Gen).Add("Ore", "Ice", -10); r.D.Run(20);
        Assert.Equal(sent, r.Sent);
        r.W.CargoOf(r.Gen).Add("Ore", "Ice", -90); r.D.Run(20);
        Assert.Equal(500, r.Ice, 3);
        Assert.Equal(sent + 1, r.Sent);
    }

    [Fact]
    public void Docked_SpareAmmo_IntoTheAmmoContainerOnly()
    {
        var r = new Rig();
        r.W.CargoOf(r.Box[0]).Add("AmmoMagazine", "LargeCalibreAmmo", 50);      // elsewhere aboard: does not count
        r.D.Boot(); r.D.Run(60);
        foreach (string k in Kinds) Assert.Equal(20, r.Ammo(1, k));
        Assert.Equal(50, r.Ammo(0, "LargeCalibreAmmo"));
        foreach (string k in Kinds) Assert.Equal(0, r.Ammo(2, k));
        Assert.Equal(5, r.W.CargoOf(r.D.Gun).Amount("LargeCalibreAmmo"));
        Assert.Contains("amunicja 80/80", r.Line);
        // One magazine short: that one is taken.
        r.W.CargoOf(r.Box[1]).Add(MyItemType.MakeAmmo("LargeCalibreAmmo"), -1); r.D.Run(5);
        Assert.Equal(20, r.Ammo(1, "LargeCalibreAmmo"));
    }

    [Fact]
    public void Docked_TargetZero_NothingMoved()
    {
        var r = new Rig();
        r.AllZero();
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(0, r.Sent);
        Assert.Equal("", r.Line);
        Assert.True(r.Reac[0].Get<bool>("UseConveyorSystem"));   // 0: hands off
        Assert.True(r.Gen.Get<bool>("UseConveyorSystem"));
    }

    [Fact]
    public void Docked_ALineChangedByThePlayer_CountsWithoutACommand()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(60);
        r.Reac[0].V["CustomData"] = "Uran=33"; r.D.Run(30);
        Assert.Equal(33, r.Uran(0), 3);
    }

    [Fact]
    public void Docked_BaseHasNone_NoHammering_PanelSaysBrakWBazie()
    {
        var r = new Rig(true, false);
        r.B.Stock.Add("Ore", "Ice", 5000);
        r.D.Boot(); r.D.Run(15);
        Assert.Equal(500, r.Ice, 3);                             // what is missing does not hold up what is there
        Assert.Contains("uran 0/40 brak w bazie", r.Line);
        Assert.Contains("amunicja 0/80 brak w bazie", r.Line);
        Assert.DoesNotContain("500/500 brak", r.Line);
        int sent = r.Sent, looked = r.Looked, searches = r.W.Searches();
        r.D.Run(60);
        Assert.Equal(sent, r.Sent);
        Assert.InRange(r.Looked - looked, 5, 5 * 7);             // five kinds, each every 10 s
        Assert.InRange(r.W.Searches() - searches, 2, 2 * 7);      // containers and assemblers, at most every 10 s
        // It comes to the base, in a container that was not there: found.
        r.W.GiveCargo(r.W.Add<IMyCargoContainer>("New", "CubeGrid", r.B.Grid.O, "Position", new Vector3I(3, 3, 3)), 100)[0].Add("Ingot", "Uranium", 100);
        r.D.Run(40);
        Assert.Equal(40, r.Uran(0) + r.Uran(1), 3);
        Assert.Contains("uran 40/40,", r.Line);
    }

    [Fact]
    public void Docked_NoConveyorWay_IsNone()
    {
        var r = new Rig();
        r.B.Stock.Linked = false;
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(0, r.Sent);
        Assert.Contains("uran 0/40 brak w bazie", r.Line);
    }

    [Fact]
    public void Docked_AllMet_NoTransferCalls()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(60);
        int sent = r.Sent, looked = r.Looked, searches = r.W.Searches();
        r.D.Run(120);
        Assert.Equal(sent, r.Sent);
        Assert.Equal(looked, r.Looked);
        Assert.Equal(searches, r.W.Searches());
        Assert.Equal("Zapas: uran 40/40, lod 500/500, amunicja 80/80", r.Line);
    }

    [Fact]
    public void NotDocked_NothingMoved()
    {
        var r = new Rig(false);
        r.D.Boot(); r.D.Run(60);
        Assert.Equal("Idle", r.D.State);
        Assert.Equal(0, r.Sent + r.Looked);
        Assert.Equal("", r.Line);
    }

    [Fact]
    public void Undocked_StopsAtOnce_OtherBaseIsLearntAnew()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(60);
        World.Lock(r.D.Con, null); r.B.Port.V["Locked"] = false; r.B.Port.V["Near"] = null;
        r.W.Mass = r.W.BaseMass; r.D.Run(5);
        int sent = r.Sent;
        r.W.CargoOf(r.Reac[0]).Add("Ingot", "Uranium", -20); r.D.Run(30);
        Assert.Equal(0, r.Uran(0), 3);
        Assert.Equal(sent, r.Sent);
        var b2 = new Base(r.W, new Vector3D(-3000, 0, 0));
        b2.Stock.Add("Ingot", "Uranium", 100);
        double first = r.B.Stock.Amount("Uranium");
        r.D.SitIn(b2.Port); r.D.Run(30);
        Assert.Equal(20, r.Uran(0), 3);
        Assert.Equal(80, b2.Stock.Amount("Uranium"), 3);
        Assert.Equal(first, r.B.Stock.Amount("Uranium"), 3);
    }

    [Fact]
    public void OneTransferPerRun_AtMost()
    {
        var r = new Rig();
        r.D.Boot();
        int was = r.Sent, runs = 0;
        r.D.Run(60, i => { int now = r.Sent; Assert.InRange(now - was, 0, 1); runs += now - was; was = now; });
        Assert.Equal(7, runs);
    }

    [Fact]
    public void Reactor_UseConveyorOff_WhenTargetSet()
    {
        var r = new Rig();
        r.Reac[1].V["CustomData"] = "Uran=0";
        r.D.Boot(); r.D.Run(3);
        Assert.False(r.Reac[0].Get<bool>("UseConveyorSystem"));
        Assert.True(r.Reac[1].Get<bool>("UseConveyorSystem"));
    }

    [Fact]
    public void Reactor_InFlight_ConveyorOn_ReachesTheHold()
    {
        var r = new Rig(false);
        r.D.Boot(); r.D.Run(3);
        Assert.True(r.Reac[0].Get<bool>("UseConveyorSystem"));
        // Off already on the way in, off in the port, on again outside.
        r.D.Prog.TestEnter("Dock"); r.D.Run(2.5);
        Assert.Equal("Dock", r.D.State);
        Assert.False(r.Reac[0].Get<bool>("UseConveyorSystem"));
        r.D.SitIn(r.B.Port); r.D.Prog.TestEnter("Idle"); r.D.Run(5);        // locked: that is Docked
        Assert.Equal("Docked", r.D.State);
        Assert.False(r.Reac[0].Get<bool>("UseConveyorSystem"));
        World.Lock(r.D.Con, null); r.B.Port.V["Locked"] = false; r.B.Port.V["Near"] = null;
        r.D.Run(3);
        Assert.True(r.Reac[0].Get<bool>("UseConveyorSystem"));
    }

    // The tank is far from full: the generator burns ice in every step and is short again at once.
    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(300)]                      // less room than the number asks for: never full, always short
    public void Docked_GeneratorBurnsIce_TheOthersGetTheirTurn(double room)
    {
        var r = new Rig();
        var ice = r.W.CargoOf(r.Gen); ice.Room = room;
        r.H2.V["FilledRatio"] = 0.1;
        r.W.Before = () => { double n = Math.Min(ice.Amount("Ice"), 50 * World.Dt); if (r.Gen.Get<bool>("Enabled") && n > 0) ice.Add("Ore", "Ice", -n); };
        r.D.Boot(); r.D.Run(60);
        foreach (string k in Kinds) Assert.Equal(20, r.Ammo(1, k));
        Assert.Equal(40, r.Uran(0) + r.Uran(1), 3);
        Assert.True(r.B.Stock.Amount("Ice") < 100000 - 1000);    // and it is fed all the same
        if (room > 1000) { int sent = r.Sent; r.D.Run(60); Assert.InRange(r.Sent - sent, 4, 7); }     // once in SupplySec
    }

    [Fact]
    public void Generator_ConveyorOffInThePort_OnInFlight_ForTheIceInTheHold()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(3);
        Assert.False(r.Gen.Get<bool>("UseConveyorSystem"));
        World.Lock(r.D.Con, null); r.B.Port.V["Locked"] = false; r.B.Port.V["Near"] = null;
        r.D.Run(3);
        Assert.True(r.Gen.Get<bool>("UseConveyorSystem"));
        // Off already on the way in: the generator must not fill itself from the base in the first second.
        r.D.Prog.TestEnter("Dock"); r.D.Run(2.5);
        Assert.Equal("Dock", r.D.State);
        Assert.False(r.Gen.Get<bool>("UseConveyorSystem"));
    }

    [Fact]
    public void NeverTakesFromTheShipItself_NeverGivesToTheBase()
    {
        var r = new Rig(true, false);
        r.W.CargoOf(r.Box[0]).Add("Ingot", "Uranium", 100); r.W.CargoOf(r.Box[2]).Add("Ore", "Ice", 1000);
        r.W.CargoOf(r.Box[2]).Add("AmmoMagazine", "LargeCalibreAmmo", 100);
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(0, r.Sent);
        Assert.Empty(r.B.Stock.Items);
        Assert.Equal(100, r.W.CargoOf(r.Box[0]).Amount("Uranium"));
    }

    [Fact]
    public void OnlyTheContainersOfTheBase_NotHerReactors_NotAnotherShipInTheNextPort()
    {
        var r = new Rig(true, false);
        var reactor = r.W.Add<IMyReactor>("Base Reactor", "CubeGrid", r.B.Grid.O, "Position", new Vector3I(2, 0, 0));
        r.W.GiveCargo(reactor)[0].Add("Ingot", "Uranium", 100);
        var grid = r.W.NewGrid("Other", () => MatrixD.CreateTranslation(new Vector3D(1000, 200, 0)));
        var ammo = r.W.Add<IMyCargoContainer>("Cargo [Ammo]", "CubeGrid", grid.O, "Position", new Vector3I(0, 0, 0));
        r.W.GiveCargo(ammo)[0].Add("AmmoMagazine", "LargeCalibreAmmo", 20);
        var ignored = r.W.Add<IMyCargoContainer>("Cargo Ignore", "CubeGrid", r.B.Grid.O, "Position", new Vector3I(4, 0, 0));
        r.W.GiveCargo(ignored)[0].Add("Ore", "Ice", 1000);
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(0, r.Sent);
    }

    [Fact]
    public void PartialMove_ContinuesNextSecond()
    {
        var r = new Rig(true, false);
        r.AllZero(r.Reac[0]);
        r.B.Stock.Add("Ingot", "Uranium", 6);
        r.W.GiveCargo(r.W.Add<IMyCargoContainer>("Second", "CubeGrid", r.B.Grid.O, "Position", new Vector3I(3, 3, 3)), 100)[0].Add("Ingot", "Uranium", 100);
        r.D.Boot(); r.D.Run(8);
        Assert.Equal(20, r.Uran(0), 3);
        Assert.Equal(2, r.Sent);
    }

    [Fact]
    public void Docked_NoRoom_FillsWhatFits_NoHammering_SaysSo()
    {
        var r = new Rig();
        r.AllZero(r.Gen);
        r.W.CargoOf(r.Gen).Room = 300;
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(300, r.Ice, 3);
        Assert.Equal("Zapas: lod 300/500 brak miejsca", r.Line);
        Assert.InRange(r.Sent, 2, 8);
    }

    [Fact]
    public void Manual_InThePort_IsFilledToo()
    {
        var r = new Rig();
        r.D.Boot(); r.W.Tick("stop"); r.D.Run(60);
        Assert.Equal(20, r.Uran(0), 3);
    }

    [Fact]
    public void BrokenReactor_IsLeftOut()
    {
        var r = new Rig();
        r.Reac[1].V["IsFunctional"] = false;
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(0, r.Uran(1), 3);
        Assert.Contains("uran 20/20,", r.Line);
    }

    [Fact]
    public void NoContainer_NoGenerator_TheRestIsFilled()
    {
        var r = new Rig();
        foreach (var b in r.Box) r.W.Destroy(b);
        r.W.Destroy(r.Gen);
        r.D.Boot(); r.D.Run(30);
        Assert.Equal("Zapas: uran 40/40", r.Line);
    }

    [Fact]
    public void Loaded_IsWeighed_WhenItLeaves()
    {
        var r = new Rig(false);
        r.B.Centre = new Vector3D(-101.25, 0, 0); r.B.Solid(); r.D.SitIn(r.B.Port);
        r.D.Boot(); r.D.Run(60);
        r.W.Mass = r.W.BaseMass + 30000;                         // what it has taken aboard
        double inPort = r.D.F<double>("_mass");
        r.W.Tick("atak");
        for (int i = 0; i < 3000 && r.D.State != "Fight" && ((IMyShipConnector)r.D.Con.O).Status == MyShipConnectorStatus.Connected; i++) { if (i % 6 == 0) r.B.Answer(r.D); r.W.Tick(); }
        r.D.Run(0.5);
        Assert.NotEqual(inPort, r.D.F<double>("_mass"));
        Assert.Equal(r.W.BaseMass + 30000, r.D.F<double>("_mass"), 0);
    }

    // ---- the assembler of the base

    // The blueprints of Kinds as Content/Data/Blueprints.sbc names them.
    static readonly string[] Prints = { "Position0120_LargeCalibreAmmo", "Position0110_MediumCalibreAmmo", "Position0080_NATO_25x184mmMagazine", "Position0075_AntiPersonnelTurretMagazine" };

    static P Asm(Rig r, object grid = null, params string[] makes)
    {
        var a = r.W.Add<IMyAssembler>("Assembler", "CubeGrid", grid ?? r.B.Grid.O, "Position", new Vector3I(1, 1, 1));
        a.V["Makes"] = new HashSet<string>(makes.Length > 0 ? makes : Prints);
        return a;
    }

    static double Queued(Rig r, P asm, string print) { return r.W.Queue(asm).Where(q => q.Key.SubtypeName == print).Sum(q => q.Value); }

    // Everything but ammunition is in the base.
    static Rig NoAmmo() { var r = new Rig(true, false); r.B.Stock.Add("Ingot", "Uranium", 1000); r.B.Stock.Add("Ore", "Ice", 100000); return r; }

    [Fact]
    public void NoAmmoInBase_OrdersTheMissingAmount()
    {
        var r = NoAmmo(); var a = Asm(r);
        r.W.CargoOf(r.Box[1]).Add(MyItemType.MakeAmmo("LargeCalibreAmmo"), 7);
        int was = 0;
        r.D.Boot(); r.D.Run(100, i => { int now = a.Count("AddQueueItem"); Assert.InRange(now - was, 0, 1); was = now; });
        Assert.Equal(13, Queued(r, a, Prints[0]));
        for (int i = 1; i < 4; i++) Assert.Equal(20, Queued(r, a, Prints[i]));
        Assert.Equal(4, r.W.Queue(a).Count);
    }

    [Fact]
    public void Blueprint_WithoutANumber_IsFoundToo()
    {
        var r = NoAmmo(); var a = Asm(r, null, "LargeCalibreAmmo", "NATO_25x184mmMagazine");
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(20, Queued(r, a, "LargeCalibreAmmo"));
        Assert.Equal(20, Queued(r, a, "NATO_25x184mmMagazine"));
    }

    [Fact]
    public void AmmoInBase_NoOrder()
    {
        var r = new Rig(); var a = Asm(r);
        r.D.Boot(); r.D.Run(100);
        Assert.Empty(r.W.Queue(a));
        Assert.Equal(20, r.Ammo(1, "LargeCalibreAmmo"));
    }

    [Fact]
    public void OrderStands_NoSecondOrder()
    {
        var r = NoAmmo(); var a = Asm(r);
        r.D.Boot(); r.D.Run(400);
        for (int i = 0; i < 4; i++) Assert.Equal(20, Queued(r, a, Prints[i]));
        Assert.Equal(4, a.Count("AddQueueItem"));
    }

    // Finished, and gone where the ship does not get at it (a turret, a container without a way): not made again and again.
    [Fact]
    public void MadeButNeverArrived_NotOrderedForEver()
    {
        var r = NoAmmo(); var a = Asm(r);
        r.D.Boot(); r.D.Run(60, i => r.W.Queue(a).Clear());
        r.D.Run(300, i => r.W.Queue(a).Clear());
        Assert.Equal(4, a.Count("AddQueueItem"));
        Assert.Contains("amunicja 0/80 brak w bazie", r.Line);
    }

    // It does not come to a container: the game leaves it in the output of the assembler.
    [Fact]
    public void MadeAndStillInTheAssembler_Counts()
    {
        var r = NoAmmo(); var a = Asm(r);
        var made = r.W.CargoOf(a, 1);
        made.Add(MyItemType.MakeAmmo("LargeCalibreAmmo"), 15);
        r.D.Boot(); r.D.Run(100);
        Assert.Equal(15, r.Ammo(1, "LargeCalibreAmmo"));
        Assert.Equal(0, made.Amount("LargeCalibreAmmo"));
        Assert.Equal(5, Queued(r, a, Prints[0]));
    }

    [Fact]
    public void MadePieceByPiece_IsTakenFromTheAssembler_NothingOrderedTwice()
    {
        var r = NoAmmo(); var a = Asm(r);
        var made = r.W.CargoOf(a, 1); var q = r.W.Queue(a);
        r.D.Boot();
        r.D.Run(400, i =>
        {
            if (i % 12 != 0 || q.Count == 0) return;             // one piece in two seconds
            int kind = Array.IndexOf(Prints, q[0].Key.SubtypeName);
            made.Add(MyItemType.MakeAmmo(Kinds[kind]), 1);
            if (q[0].Value > 1) q[0] = new KeyValuePair<VRage.Game.MyDefinitionId, double>(q[0].Key, q[0].Value - 1); else q.RemoveAt(0);
        });
        foreach (string k in Kinds) Assert.Equal(20, r.Ammo(1, k));
        Assert.Empty(q); Assert.Empty(made.Items);
        Assert.Equal(4, a.Count("AddQueueItem"));
        Assert.EndsWith("amunicja 80/80", r.Line);
    }

    [Fact]
    public void TheInputOfAnAssembler_IsNotTaken()
    {
        var r = new Rig(true, false); var a = Asm(r);
        var input = r.W.CargoOf(a, 0);
        input.Add("Ingot", "Uranium", 100); input.Add("Ore", "Ice", 1000);
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(100, input.Amount("Uranium")); Assert.Equal(1000, input.Amount("Ice"));
        Assert.Contains("uran 0/40 brak w bazie", r.Line);
    }

    [Theory]
    [InlineData("Ignore")]
    [InlineData("another ship")]
    public void TheOutputOfAnotherAssembler_IsNotTaken(string how)
    {
        var r = NoAmmo();
        var a = Asm(r, how == "Ignore" ? null : r.W.NewGrid("Other", () => MatrixD.CreateTranslation(new Vector3D(1000, 200, 0))).O);
        if (how == "Ignore") a.V["CustomName"] = "Assembler Ignore";
        r.W.CargoOf(a, 1).Add(MyItemType.MakeAmmo("LargeCalibreAmmo"), 15);
        r.D.Boot(); r.D.Run(60);
        Assert.Equal(0, r.Ammo(1, "LargeCalibreAmmo"));
    }

    [Fact]
    public void PartlyQueued_OrdersOnlyTheDifference()
    {
        var r = NoAmmo(); var a = Asm(r); var second = Asm(r);
        VRage.Game.MyDefinitionId id;
        Assert.True(VRage.Game.MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + Prints[0], out id));
        r.W.Queue(second).Add(new KeyValuePair<VRage.Game.MyDefinitionId, double>(id, 8));
        r.D.Boot(); r.D.Run(100);
        Assert.Equal(20, Queued(r, a, Prints[0]) + Queued(r, second, Prints[0]));
        Assert.Equal(8, Queued(r, second, Prints[0]));
    }

    [Fact]
    public void AssemblerCannotMake_NoOrder_BrakWBazie()
    {
        var r = NoAmmo(); var a = Asm(r, null, "SteelPlate");
        r.D.Boot(); r.D.Run(200);
        Assert.Empty(r.W.Queue(a));
        Assert.Contains("amunicja 0/80 brak w bazie", r.Line);
        Assert.DoesNotContain("zlecono", r.Line);
        int asked = a.Count("CanUseBlueprint");
        r.D.Run(60);
        Assert.Equal(asked, a.Count("CanUseBlueprint"));         // the names are tried once
    }

    [Theory]
    [InlineData("off")]
    [InlineData("disassembly")]
    [InlineData("loop")]
    [InlineData("broken")]
    [InlineData("Ignore")]
    [InlineData("no conveyor")]
    public void AssemblerOff_Or_Disassembly_NoOrder(string how)
    {
        var r = NoAmmo(); var a = Asm(r);
        if (how == "off") a.V["Enabled"] = false;
        else if (how == "disassembly") a.V["Mode"] = MyAssemblerMode.Disassembly;
        else if (how == "loop") a.V["Repeating"] = true;
        else if (how == "broken") a.V["IsFunctional"] = false;
        else if (how == "Ignore") a.V["CustomName"] = "Assembler Ignore";
        else r.W.CargoOf(a, 1).Linked = false;
        r.D.Boot(); r.D.Run(100);
        Assert.Empty(r.W.Queue(a));
        Assert.Contains("amunicja 0/80 brak w bazie", r.Line);
        if (how != "off") return;
        a.V["Enabled"] = true; r.D.Run(60);                      // switched on later
        Assert.Equal(20, Queued(r, a, Prints[0]));
    }

    [Fact]
    public void AssemblerOfAnotherDockedShip_NotUsed()
    {
        var r = NoAmmo();
        var grid = r.W.NewGrid("Other", () => MatrixD.CreateTranslation(new Vector3D(1000, 200, 0)));
        var other = Asm(r, grid.O); var own = Asm(r, r.W.Grid.O);
        r.D.Boot(); r.D.Run(100);
        Assert.Empty(r.W.Queue(other)); Assert.Empty(r.W.Queue(own));
        Assert.Contains("brak w bazie", r.Line);
    }

    [Fact]
    public void NotDocked_NoOrder()
    {
        var r = new Rig(false, false); var a = Asm(r);
        r.D.Boot(); r.D.Run(100);
        Assert.Empty(r.W.Queue(a));
        Assert.Equal(0, a.Count("CanUseBlueprint"));
    }

    [Fact]
    public void Target0_NoOrder()
    {
        var r = NoAmmo(); var a = Asm(r);
        r.Box[1].V["CustomData"] = "Zapas LargeCalibreAmmo=0";
        r.D.Boot(); r.D.Run(100);
        Assert.Equal(0, Queued(r, a, Prints[0]));
        Assert.Equal(20, Queued(r, a, Prints[1]));
    }

    [Fact]
    public void UraniumAndIce_NeverOrdered()
    {
        var r = new Rig(true, false); r.AllZero(r.Reac[0], r.Reac[1], r.Gen);
        var a = Asm(r, null, "Uranium", "Ice", "UraniumMagazine", "IceMagazine");
        r.D.Boot(); r.D.Run(100);
        Assert.Empty(r.W.Queue(a));
        Assert.Equal(0, a.Count("CanUseBlueprint"));
    }

    [Fact]
    public void MadeItemsArrive_AreTaken()
    {
        var r = NoAmmo(); var a = Asm(r);
        r.D.Boot(); r.D.Run(100);
        r.W.Queue(a).Clear();
        foreach (string k in Kinds) r.B.Stock.Add(MyItemType.MakeAmmo(k), 20);
        r.D.Run(60);
        foreach (string k in Kinds) Assert.Equal(20, r.Ammo(1, k));
        Assert.Empty(r.W.Queue(a));
        Assert.EndsWith("amunicja 80/80", r.Line);
        // Used up in the same port: ordered anew.
        r.W.CargoOf(r.Box[1]).Add(MyItemType.MakeAmmo("LargeCalibreAmmo"), -12);
        r.D.Run(60);
        Assert.Equal(12, Queued(r, a, Prints[0]));
    }

    [Fact]
    public void Panel_Zlecono()
    {
        var r = NoAmmo(); var a = Asm(r);
        r.D.Boot(); r.D.Run(100);
        Assert.EndsWith("amunicja 0/80 zlecono", r.Line);
        // Only a part of it can be made here.
        var r2 = NoAmmo(); Asm(r2, null, Prints[0]);
        r2.D.Boot(); r2.D.Run(100);
        Assert.EndsWith("amunicja 0/80 zlecono, reszty brak w bazie", r2.Line);
    }

    [Fact]
    public void Terminal_ShowsTheChannel()
    {
        var r = new Rig();
        r.D.Boot(); r.D.Run(2);
        Assert.Contains("\nKanal: PaoloDock\n", r.W.Echo(r.D.Pb));
        r.D.Pb.V["CustomData"] = "Baza=1000;0;0;100\nDockChannel=Paolo";
        r.W.Tick("odswiez"); r.D.Run(4);
        Assert.Contains("\nKanal: Paolo\n", r.W.Echo(r.D.Pb));
        r.D.Boot(r.D.Storage); r.D.Run(4);
        Assert.Contains("\nKanal: Paolo\n", r.W.Echo(r.D.Pb));
    }
}
