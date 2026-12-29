using System;
using System.Collections;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRageMath;
using Xunit;
using Program = ScriptingClass.Program;

/// <summary>Task 1: functions of the script without a world.</summary>
public class Unit1
{
    [Theory(DisplayName = "t1 Plain: male litery, bez polskich znakow i odstepow na brzegach")]
    [InlineData("odswiez", "odswiez")]
    [InlineData("  OdSwiez ", "odswiez")]
    [InlineData("od\u015Bwie\u017C", "odswiez")]
    [InlineData("\u0104\u0106\u0118\u0141\u0143\u00D3\u015A\u0179\u017B", "acelnoszz")]
    [InlineData("\u0105\u0107\u0119\u0142\u0144\u00F3\u015B\u017A\u017C", "acelnoszz")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Plain(string typed, string expected) { Assert.Equal(expected, Program.TestPlain(typed)); }
}

/// <summary>Task 1: the main loop on mock blocks.</summary>
public class Loop1
{
    readonly World w = new World();

    static int Count(Program p, string list) { return World.Fld<ICollection>(p, list).Count; }

    [Fact(DisplayName = "t1 pusta siatka: Main nie rzuca, Echo ma \"ms\"")]
    public void EmptyGrid()
    {
        var pb = w.Add<IMyProgrammableBlock>("pb");
        var p = w.Boot(pb);
        w.Sec(20);
        Assert.Contains("ms", w.Echo(pb));
        Assert.Null(World.Fld<IMyShipController>(p, "_pit"));
        Assert.Equal(20, World.Fld<double>(p, "_time"), 0);
    }

    [Fact(DisplayName = "t1 pelny statek: listy")]
    public void Lists()
    {
        var p = w.Boot(new Ship(w).Pb);
        var expected = new (string, int)[]
        {
            ("_cams", 13), ("_turrets", 18), ("_thr", 79), ("_seats", 3), ("_cryos", 1), ("_doors", 7), ("_lights", 15), ("_welders", 4), ("_gyros", 2),
            ("_cons", 1), ("_tanks", 5), ("_gens", 6), ("_bats", 7), ("_reacts", 2), ("_engs", 1), ("_sens", 1), ("_moves", 1), ("_defs", 1), ("_projs", 1),
            ("_ants", 2), ("_beacons", 1), ("_gears", 2), ("_tmp", w.Blocks.Count), ("_inv", w.Blocks.Count(b => ((IMyTerminalBlock)b.O).HasInventory)),
        };
        Assert.Equal(expected, expected.Select(x => (x.Item1, Count(p, x.Item1))));
        w.Tick(); w.Tick("odswiez");
        Assert.Equal(expected, expected.Select(x => (x.Item1, Count(p, x.Item1))));      // Refresh does not add twice
    }

    [Fact(DisplayName = "t1 blok obcej konstrukcji nie trafia na listy")]
    public void OtherConstruct()
    {
        var ship = new Ship(w);
        var baseGrid = w.NewGrid("Baza", () => MatrixD.CreateTranslation(100, 0, 0));
        var gyro = w.Add<IMyGyro>("obcy", "CubeGrid", baseGrid.O);
        var p = w.Boot(ship.Pb);
        Assert.Equal(2, Count(p, "_gyros"));
        Assert.False(p.TestOk((IMyTerminalBlock)gyro.O));
    }

    [Fact(DisplayName = "t1 _pit to kokpit, nie kriokomora ani blok z Ignore")]
    public void PitIsACockpit()
    {
        var ship = new Ship(w);
        ship.Cryo.V["IsMainCockpit"] = true;
        ship.RearPit.V["IsMainCockpit"] = true;
        ship.RearPit.V["CustomName"] = "Control Seat Ignore";
        w.Blocks.Reverse();                                             // whatever the order in the terminal
        var p = w.Boot(ship.Pb);
        Assert.Same(ship.Pit.O, World.Fld<object>(p, "_pit"));

        ship.Pit.V["IsMainCockpit"] = true;                             // a passenger seat flies nothing
        ship.Pit.V["CanControlShip"] = false;
        ship.RearPit.V["IsMainCockpit"] = false;
        ship.RearPit.V["CustomName"] = "Control Seat";
        w.Tick("odswiez");
        Assert.Same(ship.RearPit.O, World.Fld<object>(p, "_pit"));
        ship.Pit.V["CanControlShip"] = true;
        ship.Pit.V["IsMainCockpit"] = false;
        ship.RearPit.V["IsMainCockpit"] = true;

        ship.RearPit.V["CustomName"] = "Control Seat";                  // the main one goes first
        w.Tick("odswiez");
        Assert.Same(ship.RearPit.O, World.Fld<object>(p, "_pit"));

        w.Destroy(ship.Pit); w.Destroy(ship.RearPit);                   // no cockpit left: Remote Control
        w.Tick("odswiez");
        Assert.Same(ship.Remote.O, World.Fld<object>(p, "_pit"));

        w.Destroy(ship.Remote);                                         // never the cryo chamber
        w.Tick("odswiez");
        Assert.Null(World.Fld<object>(p, "_pit"));
    }

    [Fact(DisplayName = "t1 blok z Ignore: Ok() == false")]
    public void IgnoredBlock()
    {
        var ship = new Ship(w);
        var p = w.Boot(ship.Pb);
        var cam = ship.Cameras[0];
        var o = (IMyTerminalBlock)cam.O;
        Assert.True(p.TestOk(o));
        cam.V["Enabled"] = false;                                       // switched off is still ours to use
        Assert.True(p.TestOk(o));
        cam.V["CustomName"] = "Camera Ignore";
        Assert.False(p.TestOk(o));
        cam.V["CustomName"] = "Camera"; cam.V["IsFunctional"] = false;
        Assert.False(p.TestOk(o));
        cam.V["IsFunctional"] = true; cam.V["Closed"] = true;
        Assert.False(p.TestOk(o));
        Assert.False(p.TestOk(null));
    }

    [Fact(DisplayName = "t1 nieznana komenda trafia do _msg")]
    public void UnknownCommand()
    {
        var ship = new Ship(w);
        var p = w.Boot(ship.Pb);
        w.Tick("Zr\u00F3b Kaw\u0119");
        Assert.Contains("zrob kawe", World.Fld<string>(p, "_msg"));
        Assert.Contains("zrob kawe", w.Echo(ship.Pb));
        w.Tick("Od\u015Bwie\u017C");
        Assert.DoesNotContain("zrob kawe", World.Fld<string>(p, "_msg"));
    }

    [Fact(DisplayName = "t1 wyjatek w Run: Main rzuca dalej, GyroOverride == false na obu zyroskopach")]
    public void ExceptionFreesTheGyros()
    {
        var ship = new Ship(w);
        w.Boot(ship.Pb);
        w.Tick();
        foreach (var g in ship.Gyros) g.V["GyroOverride"] = true;
        // At the first block of Refresh: the lists are already empty then.
        w.Blocks[0].F["get_HasInventory"] = a => { throw new InvalidOperationException("atrapa"); };
        var e = Assert.Throws<InvalidOperationException>(() => w.Tick("odswiez"));
        Assert.Equal("atrapa", e.Message);
        Assert.All(ship.Gyros, g => Assert.False(g.Get<bool>("GyroOverride")));
    }

    [Fact(DisplayName = "t1 listy blokow tylko przy starcie i na odswiez, nie co jakis czas")]
    public void ListsOnlyOnCommand()
    {
        var p = w.Boot(new Ship(w).Pb);
        w.Sec(1);
        w.Add<IMyCameraBlock>("nowa");
        w.Sec(60);
        Assert.Equal(13, Count(p, "_cams"));
        w.Tick("odswiez");
        Assert.Equal(14, Count(p, "_cams"));
    }

    [Fact(DisplayName = "t1 zwykla praca nie zapisuje niczego w blokach")]
    public void NoWrites()
    {
        w.Boot(new Ship(w).Pb);
        w.Sec(10);                                                      // names and settings, a slice in every run
        int writes = w.Writes();
        w.Sec(40);
        Assert.Equal(writes, w.Writes());
    }
}

/// <summary>The simulator itself: later tasks stand on it.</summary>
public class Simulator
{
    readonly World w = new World();
    readonly Ship ship;
    public Simulator() { ship = new Ship(w); }

    static void Near(Vector3D expected, Vector3D v, double by = 1e-6) { Assert.True(Vector3D.Distance(expected, v) < by, "expected " + expected + ", is " + v); }

    [Fact(DisplayName = "sim: kazdy blok ma wlasne miejsce, id i definicje; ciag jak w projekcie")]
    public void Blocks()
    {
        var all = w.Blocks.Select(b => (IMyTerminalBlock)b.O).ToList();
        Assert.Equal(all.Count, all.Select(b => b.Position).Distinct().Count());
        Assert.Equal(all.Count, all.Select(b => b.EntityId).Distinct().Count());
        Assert.All(all, b => Assert.StartsWith("MyObjectBuilder_", b.BlockDefinition.TypeIdString));
        Assert.EndsWith("HydrogenEngine", ((IMyTerminalBlock)ship.Engine.O).BlockDefinition.TypeIdString);
        var pit = (IMyShipController)ship.Pit.O;
        Near(Vector3D.Down, pit.WorldMatrix.Forward);
        Near(Vector3D.Backward, pit.WorldMatrix.Up);
        Func<Vector3D, double> push = d => ship.Thrusters.Select(t => (IMyThrust)t.O).Where(t => t.WorldMatrix.Backward.Dot(d) > 0.9).Sum(t => t.MaxEffectiveThrust) / 1e6;
        Assert.Equal(19.0, push(pit.WorldMatrix.Up), 1);
        Assert.Equal(16.4, push(pit.WorldMatrix.Forward), 1);
        Assert.Equal(9.6, push(pit.WorldMatrix.Backward), 1);
        Assert.Equal(6.4, push(pit.WorldMatrix.Down), 1);
    }

    [Fact(DisplayName = "sim: wielokomorkowe bloki maja Min, Max i Position jak w grze i nie zachodza na siebie")]
    public void Cells()
    {
        var cells = new System.Collections.Generic.List<Vector3I>();
        foreach (var b in w.Blocks.Select(x => (IMyTerminalBlock)x.O))
        {
            for (int x = b.Min.X; x <= b.Max.X; x++)
                for (int y = b.Min.Y; y <= b.Max.Y; y++)
                    for (int z = b.Min.Z; z <= b.Max.Z; z++) cells.Add(new Vector3I(x, y, z));
            Assert.True(Vector3I.Max(b.Position, b.Min) == b.Position && Vector3I.Min(b.Position, b.Max) == b.Position, b.CustomName);
        }
        Assert.Equal(cells.Count, cells.Distinct().Count());
        var turret = (IMyTerminalBlock)ship.Artillery[0].O;                 // Min -6,-9,1, 3 x 3 x 3
        Assert.Equal(new Vector3I(-4, -7, 3), turret.Max);
        Assert.Equal(new Vector3I(-5, -8, 2), turret.Position);
        Near((Vector3D)turret.Position * 2.5, turret.GetPosition());
        var thruster = (IMyTerminalBlock)ship.Thrusters[0].O;               // the large one, Up/Backward, Position near the nozzle end
        Assert.Equal(new Vector3I(1, 5, 1), thruster.Max);
        Assert.NotEqual(thruster.Min, thruster.Position);
    }

    [Fact(DisplayName = "sim: Face obraca statek kokpitem, bloki ida za siatka")]
    public void Face()
    {
        w.Pos = new Vector3D(10, 20, 30);
        ship.Face(Vector3D.Right, Vector3D.Up);
        var pit = (IMyShipController)ship.Pit.O;
        Near(Vector3D.Right, pit.WorldMatrix.Forward);
        Near(Vector3D.Up, pit.WorldMatrix.Up);
        Near(new Vector3D(10, 20, 30), w.Pos);
        Near(pit.CubeGrid.GridIntegerToWorld(pit.Position), pit.GetPosition());
    }

    [Fact(DisplayName = "sim: ciag i grawitacja poruszaja statkiem")]
    public void Thrust()
    {
        w.Grav = new Vector3D(0, -9.81, 0);
        ship.Face(Vector3D.Forward, Vector3D.Up);
        w.Sec(1);
        Near(w.Grav, w.Vel, 0.01);
        double lift = 0;
        foreach (var t in ship.Thrusters.Select(x => (IMyThrust)x.O).Where(x => x.WorldMatrix.Backward.Y > 0.9)) { t.ThrustOverridePercentage = 1; lift += t.MaxEffectiveThrust; }
        w.Vel = Vector3D.Zero;
        w.Sec(1);
        Near(new Vector3D(0, lift / w.Mass - 9.81, 0), w.Vel, 0.01);
        w.Hover = true;
        var v = w.Vel;
        w.Sec(1);
        Near(v, w.Vel);
    }

    [Fact(DisplayName = "sim: Override zyroskopow obraca statek, znak odwrotny do osi bloku; bez Override obrot staje")]
    public void GyroOverride()
    {
        var up = ((IMyShipController)ship.Pit.O).WorldMatrix.Up;
        var want = up * 0.2;                                            // rad/s, to the left around the top of the cockpit
        foreach (var g in ship.Gyros.Select(x => (IMyGyro)x.O))
        {
            var l = Vector3D.TransformNormal(-want, MatrixD.Transpose(g.WorldMatrix));
            g.Pitch = (float)l.X; g.Yaw = (float)l.Y; g.Roll = (float)l.Z; g.GyroOverride = true;
        }
        w.Sec(5);
        Near(want, w.Omega, 0.001);
        foreach (var g in ship.Gyros) g.V["GyroOverride"] = false;
        w.Sec(5);
        Near(Vector3D.Zero, w.Omega);
        Near(up, ((IMyShipController)ship.Pit.O).WorldMatrix.Up, 1e-4);
    }

    [Fact(DisplayName = "sim: mysz w prawo obraca kokpit w prawo")]
    public void Mouse()
    {
        var before = ((IMyShipController)ship.Pit.O).WorldMatrix;
        ship.Pit.V["RotationIndicator"] = new Vector2(0, 1);
        w.Sec(1);
        Assert.True(((IMyShipController)ship.Pit.O).WorldMatrix.Forward.Dot(before.Right) > 0.01);
    }

    [Fact(DisplayName = "sim: wysokosc nad planeta przez argument out")]
    public void Elevation()
    {
        double h;
        var pit = (IMyShipController)ship.Pit.O;
        Assert.False(pit.TryGetPlanetElevation(MyPlanetElevation.Surface, out h));
        w.Altitude = 12;
        Assert.True(pit.TryGetPlanetElevation(MyPlanetElevation.Surface, out h));
        Assert.Equal(12, h);
    }

    [Fact(DisplayName = "sim: IGC miedzy dwoma blokami programowalnymi, doreczenie w nastepnym kroku")]
    public void Messages()
    {
        var a = w.Boot(ship.Pb);
        var b = w.Boot(ship.Pb2);
        var heard = b.IGC.RegisterBroadcastListener("x");
        var own = a.IGC.RegisterBroadcastListener("x");
        a.IGC.SendBroadcastMessage("x", 7L, TransmissionDistance.CurrentConstruct);
        Assert.True(a.IGC.SendUnicastMessage(b.IGC.Me, "y", MyTuple.Create(new Vector3D(1, 2, 3), 0.0)));
        Assert.False(a.IGC.SendUnicastMessage(12345L, "y", 1));
        Assert.False(heard.HasPendingMessage);
        w.Tick();
        Assert.False(own.HasPendingMessage);
        var m = heard.AcceptMessage();
        Assert.Equal(7L, m.As<long>());
        Assert.Equal(a.IGC.Me, m.Source);
        Assert.Equal(new Vector3D(1, 2, 3), b.IGC.UnicastListener.AcceptMessage().As<MyTuple<Vector3D, double>>().Item1);
        Assert.Equal(new[] { "x", "y" }, w.Sent.Select(s => s.Tag).Where(t => !t.StartsWith("LF.")));      // LF.*: the script itself
        Assert.Equal(7L, w.Sent[0].Data);

        w.Send(12345, b.IGC.Me, "z", "dron");
        w.Tick();
        Assert.Equal("dron", b.IGC.UnicastListener.AcceptMessage().Data);
    }

    [Fact(DisplayName = "sim: dwa skrypty chodza obok siebie; niedzialajacy blok i zatrzymany skrypt stoja; komenda trafia do jednego")]
    public void TwoScripts()
    {
        var a = w.Boot(ship.Pb);
        var b = w.Boot(ship.Pb2);
        w.Sec(1);
        ship.Pb.V["IsWorking"] = false;
        w.Halt(ship.Pb2);
        w.Sec(1);
        Assert.Equal(6, World.Fld<long>(a, "_run"));
        Assert.Equal(6, World.Fld<long>(b, "_run"));
        ship.Pb.V["IsWorking"] = true;
        w.Halt(ship.Pb2, false);
        w.Tick("co", ship.Pb2);
        Assert.Equal(b.IGC.Me, Assert.Single(w.Sent, s => Equals(s.Data, "co")).From);      // the second block stands by and passes it on
        Assert.DoesNotContain("co", World.Fld<string>(a, "_msg"));
        Assert.Equal(7, World.Fld<long>(a, "_run"));
    }

    [Fact(DisplayName = "sim: ekwipunek, ekran, sprite'y, licznik zapisow")]
    public void CargoAndScreens()
    {
        var from = w.CargoOf(ship.Containers[0]);
        var to = w.CargoOf(ship.Containers[1]);
        from.Add("Component", "SteelPlate", 100);
        var inv = ((IMyTerminalBlock)ship.Containers[0].O).GetInventory(0);
        Assert.True(inv.TransferItemTo(((IMyTerminalBlock)ship.Containers[1].O).GetInventory(0), inv.GetItemAt(0).Value, (MyFixedPoint)30));
        Assert.Equal(70, from.Amount("SteelPlate"));
        Assert.Equal(30, to.Amount("SteelPlate"));
        Assert.Equal(1, from.Inv.Count("TransferItemTo"));

        var screen = ((IMyProgrammableBlock)ship.Pb.O).GetSurface(0);
        screen.WriteText("abc");
        screen.WriteText("d", true);
        Assert.Equal("abcd", w.Screen(ship.Pb).Get<string>("Text"));
        var lcd = (IMyTextPanel)ship.Lcd.O;
        using (var f = lcd.DrawFrame()) f.Add(new VRage.Game.GUI.TextPanel.MySprite(VRage.Game.GUI.TextPanel.SpriteType.TEXTURE, "Circle"));
        Assert.Equal("Circle", Assert.Single(ship.Lcd.Get<System.Collections.Generic.List<VRage.Game.GUI.TextPanel.MySprite>>("Sprites")).Data);

        ((IMyFunctionalBlock)ship.Welders[0].O).Enabled = false;
        Assert.Equal(1, w.Writes());
        Assert.Equal(new[] { "Enabled" }, ship.Welders[0].Log);
        Assert.False(((IMyTerminalBlock)ship.Welders[0].O).IsWorking);
    }
}
