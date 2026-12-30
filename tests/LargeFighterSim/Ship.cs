using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

/// <summary>The survival kit: an assembler with a screen.</summary>
public interface IKit : IMyAssembler, IMyTextSurfaceProvider { }

/// <summary>The terminal blocks of the blueprint LargeFighterMK1_7 (2026-12-29) on the grid of a World. Places are the Min corner of the block
/// in the grid ("x,y,z Forward/Up"), as in the blueprint; Max and Position follow from the size of the block in the game's definitions. It starts in flight in vacuum: pilot in the front cockpit,
/// tanks and batteries full, inventories empty.</summary>
public class Ship
{
    readonly World _w;

    // Blocks bigger than one cell: size x, y, z and the cell that is their Position, in the axes of the block (x right, y up, z back).
    // From Content/Data/CubeBlocks/*.sbc: Size and Center (without one: the middle).
    static readonly Dictionary<string, int[]> Sizes = new Dictionary<string, int[]>
    {
        { "LargeHydrogenEngine", new[] { 1, 1, 2 } },
        { "LargeBlockLandingGearReskin", new[] { 1, 1, 2, 0, 0, 1 } },
        { "LargeGatlingTurret", new[] { 3, 3, 3 } },
        { "LargeBlockMediumCalibreTurret", new[] { 3, 2, 3 } },
        { "LargeCalibreTurret", new[] { 3, 3, 3 } },
        { "OxygenGenerator", new[] { 1, 2, 1 } },
        { "OxygenTank", new[] { 1, 2, 1 } },
        { "LargeHydrogenTank", new[] { 3, 3, 3 } },
        { "LargeHydrogenTankSmall", new[] { 1, 2, 1 } },
        { "LargeBlockCompactRadioAntennaReskin", new[] { 3, 1, 1 } },
        { "LargeBlockBeacon", new[] { 1, 2, 1 } },
        { "LargeShipWelder", new[] { 1, 1, 2, 0, 0, 1 } },
        { "LargeBlockLargeHydrogenThrust", new[] { 3, 3, 3, 1, 1, 2 } },
        { "LargeBlockSmallModularThruster", new[] { 1, 1, 2, 0, 0, 1 } },
        { "LargeJumpDrive", new[] { 3, 3, 2 } },
    };

    /// <summary>The front cockpit (the pilot sits here), the rear one.</summary>
    public readonly P Pit, RearPit;
    public readonly P Cryo, Remote, Sensor, Move, Def, Beacon, Lcd, Projector, Connector, Engine, SurvivalKit, JumpDrive;
    /// <summary>Two programmable blocks, no script in them yet: World.Boot(ship.Pb). Pb has the lower EntityId.</summary>
    public P Pb { get { return Pbs[0]; } }
    public P Pb2 { get { return Pbs[1]; } }
    public readonly List<P> Pbs, Gyros, Generators, Batteries, Reactors, OxygenTanks, Artillery, Assault, Gatlings, InteriorTurrets, Decoys, Cameras, Antennas,
        Welders, Gears, Containers;
    public readonly List<P> Thrusters = new List<P>(), HydrogenTanks = new List<P>(), Lights = new List<P>(), Doors = new List<P>();
    public IEnumerable<P> Turrets { get { return Artillery.Concat(Assault).Concat(Gatlings).Concat(InteriorTurrets); } }

    public Ship(World w)
    {
        _w = w;

        // Cockpits: forward is Down of the grid, up is Backward of the grid.
        var seats = Put<IMyCockpit>("Cockpit", "LargeBlockCockpitSeat", "Control Seat",
            "0,2,1 Down/Backward; 0,-7,1 Down/Backward");
        var cryo = Put<IMyCryoChamber>("CryoChamber", "LargeBlockCryoRoom", "Cryo Chamber",
            "2,-1,1 Down/Backward");
        var remote = Put<IMyRemoteControl>("RemoteControl", "LargeBlockRemoteControl", "Remote Control",
            "0,2,-1 Down/Backward");
        Pbs = Put<IMyProgrammableBlock>("MyProgrammableBlock", "LargeProgrammableBlockReskin", "Programmable Block",
            "-2,-3,1 Down/Backward; 2,-3,1 Right/Backward");

        // Flight. MaxThrust in N, from the block definitions of the game.
        Gyros = Put<IMyGyro>("Gyro", "LargeBlockGyro", "Gyroscope",
            "-1,-7,-1 Left/Forward; 1,-7,-1 Right/Forward", "GyroPower", 1f);
        Thrusters.AddRange(Put<IMyThrust>("Thrust", "LargeBlockLargeHydrogenThrust", "Large Hydrogen Thruster",
            "-1,3,-1 Up/Backward", "MaxThrust", 7200000f));
        Thrusters.AddRange(Put<IMyThrust>("Thrust", "LargeBlockSmallHydrogenThrust", "Hydrogen Thruster",
            "-3,0,0 Left/Backward; 3,0,0 Right/Backward; 3,-3,0 Down/Forward; -3,-3,0 Down/Forward; -1,-8,-2 Forward/Up; " +
            "3,-6,-1 Right/Down; -3,-6,-1 Left/Down; -3,-9,0 Down/Backward; -2,-9,0 Down/Backward; 3,2,0 Right/Backward; " +
            "2,5,0 Up/Backward; -3,5,0 Up/Backward; 3,-9,0 Down/Backward; 2,-9,0 Down/Backward; -3,2,0 Left/Backward; -2,5,0 Up/Backward; " +
            "3,5,0 Up/Backward; -3,-7,0 Up/Backward; 3,-7,0 Up/Backward; -2,3,-2 Forward/Up; 2,3,-2 Forward/Up; -2,0,-2 Forward/Up; " +
            "2,0,-2 Forward/Up; -1,-2,-2 Forward/Up; 1,-2,-2 Forward/Up; 2,0,2 Backward/Down; -2,0,2 Backward/Down; 1,-8,-2 Forward/Up; " +
            "0,-8,-2 Forward/Down; 3,2,-1 Right/Down; 2,3,2 Backward/Down; -2,3,2 Backward/Down; -2,1,-2 Forward/Down; " +
            "2,1,-2 Forward/Down; -2,2,-2 Forward/Down; 2,2,-2 Forward/Down; 3,1,-1 Right/Down; -3,1,-1 Left/Down; -3,2,-1 Left/Down; " +
            "-2,-2,-2 Forward/Down; 2,-2,-2 Forward/Down; 0,-9,-1 Down/Backward", "MaxThrust", 1080000f));
        Thrusters.AddRange(Put<IMyThrust>("Thrust", "LargeBlockSmallModularThruster", "Ion Thruster",
            "1,2,1 Backward/Down; 1,-2,1 Backward/Down; -1,2,1 Backward/Down; -1,-2,1 Backward/Down; 1,-6,1 Backward/Down; " +
            "-1,-6,1 Backward/Down; 2,2,1 Right/Backward; 2,1,1 Right/Backward; 2,-4,1 Right/Backward; -3,-9,1 Down/Right; " +
            "-3,2,1 Left/Backward; -3,1,1 Left/Backward; -3,-4,1 Left/Backward; 3,-9,1 Down/Left; 2,-9,-1 Down/Forward; " +
            "-2,-9,-1 Down/Forward; 2,-5,-2 Forward/Right; -2,-3,-2 Forward/Left; 2,-4,-1 Right/Backward; -2,-1,-2 Forward/Left; " +
            "-3,-9,-1 Down/Right; -2,-5,-2 Forward/Left; 2,-3,-2 Forward/Right; -3,-4,-1 Left/Backward; 2,-1,-2 Forward/Right; " +
            "3,-9,-1 Down/Left; -2,4,1 Up/Backward; 2,4,1 Up/Backward; 2,4,-1 Up/Backward; -2,4,-1 Up/Backward; -2,-7,-2 Forward/Right; " +
            "2,-7,-2 Forward/Left; 1,4,2 Up/Backward; -1,4,2 Up/Backward; 1,4,-2 Up/Backward; -1,4,-2 Up/Backward", "MaxThrust", 345600f));

        // Gas and power.
        OxygenTanks = Put<IMyGasTank>("OxygenTank", "", "Oxygen Tank",
            "2,-4,0 Forward/Up", "Capacity", 100000f, "FilledRatio", 1.0);
        HydrogenTanks.AddRange(Put<IMyGasTank>("OxygenTank", "LargeHydrogenTank", "Large Hydrogen Tank",
            "-1,-1,-1 Forward/Up", "Capacity", 15000000f, "FilledRatio", 1.0));
        HydrogenTanks.AddRange(Put<IMyGasTank>("OxygenTank", "LargeHydrogenTankSmall", "Hydrogen Tank",
            "-2,-4,0 Forward/Up; 1,-6,-1 Forward/Left; -2,-6,-1 Forward/Right", "Capacity", 1000000f, "FilledRatio", 1.0));
        Generators = Put<IMyGasGenerator>("OxygenGenerator", "", "O2/H2 Generator",
            "-2,1,0 Left/Down; 2,1,0 Left/Down; -2,-2,0 Right/Up; 2,-2,0 Right/Up; -2,-6,0 Right/Up; 2,-6,0 Right/Up");
        Batteries = Put<IMyBatteryBlock>("BatteryBlock", "LargeBlockBatteryBlock", "Battery",
            "0,-6,0 Forward/Up; -1,-3,-2 Forward/Up; 1,-3,-2 Forward/Up; 2,4,2 Forward/Up; -2,4,2 Forward/Up; 2,-4,-2 Forward/Up; " +
            "-2,-4,-2 Forward/Up", "MaxStoredPower", 3f, "CurrentStoredPower", 3f, "MaxOutput", 12f);
        Reactors = Put<IMyReactor>("Reactor", "LargeBlockSmallGenerator", "Small Reactor",
            "1,-6,0 Left/Down; -1,-6,0 Right/Down", "MaxOutput", 15f);
        var engine = Put<IMyPowerProducer>("HydrogenEngine", "LargeHydrogenEngine", "Hydrogen Engine",
            "0,-4,2 Up/Forward", "MaxOutput", 5f);

        // Weapons. A missile turret with the calibre in its subtype is an artillery or assault turret.
        Artillery = Put<IMyLargeMissileTurret>("LargeMissileTurret", "LargeCalibreTurret", "Artillery Turret",
            "-6,-9,1 Down/Backward; 4,-9,1 Down/Backward; -1,-7,-5 Down/Forward", "Range", 800f);
        Assault = Put<IMyLargeMissileTurret>("LargeMissileTurret", "LargeBlockMediumCalibreTurret", "Assault Cannon Turret",
            "-6,-9,-2 Down/Forward; 4,-9,-2 Down/Forward; -1,-5,3 Down/Backward; -1,2,3 Up/Backward; -1,2,-4 Up/Forward", "Range", 800f);
        Gatlings = Put<IMyLargeGatlingTurret>("LargeGatlingTurret", "", "Gatling Turret",
            "-6,-3,-1 Up/Left; -6,3,-1 Up/Left; 4,3,-1 Up/Right; 4,-3,-1 Up/Right; -1,-1,3 Up/Backward; -1,-1,-5 Up/Forward", "Range", 800f);
        InteriorTurrets = Put<IMyLargeInteriorTurret>("InteriorTurret", "LargeInteriorTurret", "Interior Turret",
            "1,-4,1 Down/Left; -1,-4,1 Down/Right; 1,-12,1 Down/Left; -1,-12,1 Down/Right", "Range", 800f);
        Decoys = Put<IMyDecoy>("Decoy", "LargeDecoy", "Decoy",
            "-7,-8,0 Forward/Up; 7,-8,0 Forward/Up");

        // Eyes and AI.
        Cameras = Put<IMyCameraBlock>("CameraBlock", "LargeCameraBlock", "Camera",
            "4,1,0 Right/Backward; -4,1,0 Left/Backward; 0,-11,0 Down/Backward; 1,-11,0 Down/Backward; -1,-11,0 Down/Backward; " +
            "0,-11,-2 Down/Backward; 0,-11,2 Down/Backward; 2,-11,2 Down/Backward; -2,-11,2 Down/Backward; 0,6,-3 Up/Backward; " +
            "0,6,3 Up/Backward; 0,-8,3 Backward/Up; 0,-2,-3 Forward/Down", "RaycastConeLimit", 45f);
        var sensor = Put<IMySensorBlock>("SensorBlock", "LargeBlockSensor", "Sensor",
            "-2,-1,1 Down/Forward", "MaxRange", 50f);
        var move = Put<IMyFlightMovementBlock>("FlightMovementBlock", "LargeFlightMovement", "AI Flight (Move)",
            "-2,-6,1 Down/Backward");
        var def = Put<IMyDefensiveCombatBlock>("DefensiveCombatBlock", "LargeDefensiveCombat", "AI Defensive (Combat)",
            "2,-6,1 Forward/Up");

        // Radio.
        Antennas = Put<IMyRadioAntenna>("RadioAntenna", "LargeBlockCompactRadioAntennaReskin", "Compact Antenna",
            "-2,4,-2 Right/Backward; 2,4,-2 Left/Backward", "Radius", 5000f, "EnableBroadcasting", true);
        var beacon = Put<IMyBeacon>("Beacon", "LargeBlockBeacon", "Beacon",
            "0,4,-2 Forward/Up", "Radius", 5000f);

        // Lights, doors, screens.
        Lights.AddRange(Put<IMyInteriorLight>("InteriorLight", "LargeBlockLight_1corner", "Corner Light",
            "-1,-3,1 Forward/Down; 1,-3,1 Forward/Down; -1,-5,1 Up/Forward; 1,-5,1 Up/Forward", "Color", Color.White));
        Lights.AddRange(Put<IMyInteriorLight>("InteriorLight", "PassageSciFiLight", "Passage Light",
            "0,-6,1 Down/Backward", "Color", Color.White));
        Lights.AddRange(Put<IMyInteriorLight>("InteriorLight", "SmallLight", "Interior Light",
            "1,7,1 Up/Right; -1,7,1 Up/Right; 1,7,-1 Up/Right; -1,7,-1 Up/Right; 7,-6,0 Up/Right; -7,-6,0 Up/Right; " +
            "2,-10,3 Backward/Left; -2,-10,3 Backward/Left; 2,-10,-3 Forward/Left; -2,-10,-3 Forward/Left", "Color", Color.White));
        Doors.AddRange(Put<IMyAirtightSlideDoor>("AirtightSlideDoor", "LargeBlockSlideDoor", "Sliding Door",
            "-2,-5,1 Right/Backward; 2,-5,1 Left/Backward; 2,-2,1 Down/Backward; -2,-2,1 Down/Backward"));
        Doors.AddRange(Put<IMyDoor>("Door", "LargeBlockOffsetDoor", "Offset Door",
            "-3,-5,1 Left/Backward; 3,-5,1 Right/Backward; 0,2,2 Backward/Up"));
        var lcd = Put<IMyTextPanel>("TextPanel", "TransparentLCDLarge", "Transparent LCD",
            "0,-8,1 Down/Backward");

        // Repairs, port, cargo.
        Welders = Put<IMyShipWelder>("ShipWelder", "LargeShipWelder", "Welder",
            "5,-8,0 Right/Down; -6,-8,0 Left/Up; -1,2,-1 Forward/Up; 1,2,-1 Forward/Up");
        var projector = Put<IMyProjector>("Projector", "LargeProjector", "Projector",
            "0,-4,-2 Down/Backward");
        var connector = Put<IMyShipConnector>("ShipConnector", "Connector", "Connector",
            "0,-3,-4 Forward/Up", "Status", MyShipConnectorStatus.Unconnected);
        Gears = Put<IMyLandingGear>("LandingGear", "LargeBlockLandingGearReskin", "Landing Gear",
            "-1,-4,-4 Down/Backward; 1,-4,-4 Down/Backward");
        Containers = Put<IMyCargoContainer>("CargoContainer", "LargeBlockSmallContainer", "Small Cargo Container",
            "2,0,0 Forward/Up; -2,0,0 Forward/Up; 0,2,0 Forward/Up; 2,3,0 Forward/Up; -2,3,0 Forward/Up; -2,4,0 Forward/Up; " +
            "2,4,0 Forward/Up; 0,3,2 Forward/Up; 0,3,-2 Forward/Up; 0,0,2 Forward/Up; 0,0,-2 Forward/Up; 0,-2,0 Forward/Up; " +
            "-1,-2,0 Forward/Up; 1,-2,0 Forward/Up; -3,-2,0 Forward/Up; 3,-2,0 Forward/Up; 0,-7,0 Forward/Up; 1,-7,0 Forward/Up; " +
            "-1,-7,0 Forward/Up; -2,3,-1 Forward/Up; 2,3,-1 Forward/Up; -2,3,1 Forward/Up; 2,3,1 Forward/Up; -2,0,1 Forward/Up; " +
            "2,0,1 Forward/Up; -2,0,-1 Forward/Up; 2,0,-1 Forward/Up; -1,-2,-1 Forward/Up; 1,-2,-1 Forward/Up; 0,-2,-1 Forward/Up; " +
            "0,-2,2 Forward/Up; -1,-8,-1 Forward/Up; 1,-8,-1 Forward/Up; 0,-8,-1 Forward/Up; -2,2,-1 Forward/Up; -2,1,-1 Forward/Up; " +
            "2,2,-1 Forward/Up; 2,1,-1 Forward/Up; 0,-8,0 Forward/Up; 3,-8,0 Forward/Up; 1,-8,0 Forward/Up; 2,-8,0 Forward/Up; " +
            "-3,4,0 Forward/Up; -3,-8,0 Forward/Up; -2,-8,0 Forward/Up; -1,-8,0 Forward/Up; 3,4,0 Forward/Up; 0,-7,-1 Forward/Up; " +
            "0,-6,-1 Forward/Up; 0,-6,-2 Forward/Up; 4,-8,0 Forward/Up; -4,-8,0 Forward/Up");
        var kit = Put<IKit>("SurvivalKit", "SurvivalKitLargeReskin", "Survival Kit",
            "0,-2,1 Up/Backward");
        var jump = Put<IMyJumpDrive>("JumpDrive", "LargeJumpDrive", "Jump Drive",
            "-1,-5,-1 Backward/Down");

        RearPit = seats[0]; Pit = seats[1];
        Cryo = cryo[0]; Remote = remote[0]; Engine = engine[0]; Sensor = sensor[0]; Move = move[0]; Def = def[0]; Beacon = beacon[0]; Lcd = lcd[0];
        Projector = projector[0]; Connector = connector[0]; SurvivalKit = kit[0]; JumpDrive = jump[0];

        Pit.V["IsUnderControl"] = true;
        // m, the end of the range slider: what Pawel saw in the game for artillery and assault turrets.
        // All marked for the target of "cel": the tests of it are about every kind. Tests21 takes the mark away.
        foreach (var p in Turrets) p.V["CustomName"] = p.Get<string>("CustomName") + " [Cel]";
        foreach (var p in Artillery) p.V["MaxRange"] = 2000f;
        foreach (var p in Assault) p.V["MaxRange"] = 1400f;
        // The screens in the files of the game (ScreenAreas, TextureResolution, ScreenWidth : ScreenHeight): Top Center 13:9, Top Left and Top Right 4:3,
        // Keyboard 7:4, Bottom Left and Bottom Right 9:7, all 256; the kit has one, 5:3 of 512. The wider side fills the texture.
        foreach (var p in seats)
            w.GiveScreens(p, new Vector2(256, 256), new Vector2(256, 256 * 9 / 13f), new Vector2(256, 192), new Vector2(256, 192),
                new Vector2(256, 256 * 4 / 7f), new Vector2(256, 256 * 7 / 9f), new Vector2(256, 256 * 7 / 9f));
        w.GiveScreens(kit[0], 1, new Vector2(512, 512), new Vector2(512, 307.2f));
        foreach (var p in Pbs) w.GiveScreens(p, 2, new Vector2(512, 512), new Vector2(512, 320));

        // m3. Only the container (15.625 m3) and the 10x of the server are real; a test that needs another size gives it.
        foreach (var p in Containers) w.GiveCargo(p, 156.25);
        foreach (var p in Generators.Concat(Reactors).Concat(OxygenTanks).Concat(HydrogenTanks).Concat(Turrets).Concat(Welders).Concat(seats).Concat(connector)) w.GiveCargo(p, 10);
        w.GiveCargo(SurvivalKit, 10, 2);
        // The magazine of each kind of turret (Content/Data/Weapons.sbc).
        Takes(Artillery, "LargeCalibreAmmo"); Takes(Assault, "MediumCalibreAmmo");
        Takes(Gatlings, "NATO_25x184mm"); Takes(InteriorTurrets, "AntiPersonnelTurret_Mag");
    }

    void Takes(List<P> guns, string magazine)
    {
        foreach (var p in guns) _w.CargoOf(p).Accepts.Add(new MyItemType("MyObjectBuilder_AmmoMagazine", magazine));
    }

    /// <summary>Turns the ship so that the cockpit looks along forward with its top to up (world axes). Place and speed stay.</summary>
    public void Face(Vector3D forward, Vector3D up)
    {
        Vector3D at = _w.Pos;
        var want = MatrixD.CreateWorld(Vector3D.Zero, forward, up);
        var pit = World.Matrix(Pit); pit.Translation = Vector3D.Zero;
        var grid = _w.W; grid.Translation = Vector3D.Zero;
        _w.W = grid * MatrixD.Transpose(pit) * want;
        _w.Pos = at;
    }

    // One block for every "x,y,z Forward/Up" in where; named like a fresh block in the game: "Camera", "Camera 2"...
    List<P> Put<T>(string type, string subtype, string name, string where, params object[] kv) where T : IMyTerminalBlock
    {
        var made = new List<P>();
        foreach (string s in where.Split(';'))
        {
            string[] a = s.Trim().Split(' '), xyz = a[0].Split(','), dir = a[1].Split('/');
            var p = _w.Add<T>(made.Count == 0 ? name : name + " " + (made.Count + 1), kv);
            var min = new Vector3I(int.Parse(xyz[0]), int.Parse(xyz[1]), int.Parse(xyz[2]));
            var o = new MyBlockOrientation(Direction(dir[0]), Direction(dir[1]));
            Place(p, subtype.Length > 0 ? subtype : type, min, o);
            p.V["Orientation"] = o;
            p.V["DefinitionDisplayNameText"] = name;
            p.V["BlockDefinition"] = World.Def(type, subtype);
            made.Add(p);
        }
        return made;
    }

    static void Place(P p, string block, Vector3I min, MyBlockOrientation o)
    {
        int[] s;
        if (!Sizes.TryGetValue(block, out s)) s = new[] { 1, 1, 1 };
        Vector3I far = Turned(o, s[0] - 1, s[1] - 1, s[2] - 1);
        Vector3I centre = s.Length > 3 ? Turned(o, s[3], s[4], s[5]) : Turned(o, (s[0] - 1) / 2, (s[1] - 1) / 2, (s[2] - 1) / 2);
        p.V["Min"] = min;
        p.V["Max"] = min + Vector3I.Abs(far);
        p.V["Position"] = min + centre - Vector3I.Min(far, Vector3I.Zero);
    }

    // x right, y up, z back of a block turned by o, in the axes of the grid.
    static Vector3I Turned(MyBlockOrientation o, int x, int y, int z)
    {
        return Base6Directions.GetIntVector(o.TransformDirection(Base6Directions.Direction.Right)) * x
            + Base6Directions.GetIntVector(o.TransformDirection(Base6Directions.Direction.Up)) * y
            + Base6Directions.GetIntVector(o.TransformDirection(Base6Directions.Direction.Backward)) * z;
    }

    static Base6Directions.Direction Direction(string s) { return (Base6Directions.Direction)Enum.Parse(typeof(Base6Directions.Direction), s); }
}
