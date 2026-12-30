using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program : MyGridProgram
    {
        /// Copy code from here

        // =====================================================================
        // Large Fighter: looks after the warship LargeFighterMK1 while the pilot is busy or away.
        // Paste the same script into both programmable blocks of the ship and recompile. See README.md.
        // =====================================================================

        // ------- CONFIG -------
        const double TakeOver = 5;                 // s without a sign of life before the second block takes over: four signs in a row may get lost
        static readonly bool BeatByData = false;   // true: the sign of life is a counter in CustomData, if messages between the two blocks do not arrive.
                                                   // Then a programmable block replaced after the start is not noticed: recompile both, or both may work the ship.

        // Names and settings.
        const int SetupPerRun = 40;                // blocks handled in one run, a precaution: the game stops a script at 50 000 instructions a run (some 230 blocks here)
        static readonly bool NameBlocks = true;    // false: the names stay as they are
        const string NamePrefix = "";              // in front of every name; "": capitals and digits of the grid name (LargeFighterMK1 gives LFMK1)
        static readonly bool SetAntennas = true;   // antennas and beacon. false: they stay as they are, only a repair call (HelpRange below) still raises the antennas
        static readonly bool SetTurrets = true;    // targets by the kind of the turret, range to the end of its slider
        static readonly bool SetSensor = true;     // the sensor covers the hull and sees people
        const float QuietRange = 1000;             // m, range of the antennas: who is farther does not see the ship
        static readonly float BeaconRange = 0;     // m, 0: the beacon is off
        const float SensorMargin = 1;              // m the sensor reaches beyond the hull: people at the outer doors count
        const double WingOff = 3;                  // cells sideways from the cockpit: a welder or decoy farther out is on a wing

        // Measurements, the status screen, the doors.
        const int ReadPerRun = 80;                 // thrusters or inventories read in one run: the 79 thrusters of this ship still fit in one
        const int ScanPerRun = 20;                 // blocks checked for damage in one run, some 230 blocks in 2 s
        const double FightKeep = 60;               // s a fight lasts after the last enemy or damage: long enough for an enemy to turn and come back
        static readonly double DoorSec = 30;       // s between two rounds that close every open door, 0: the doors are left alone
        const double LowH2 = 0.25;                 // share of the hydrogen below which the screen warns: enough left to get home
        const int LowAmmo = 50;                    // magazines or shells of a kind below which the screen warns (the game tells no rate of fire: no minutes)
        const double H2Back = 0.03;                // share above LowH2 (and above OxyOnPct for the oxygen) before that alarm goes: it must not flap
        const int AmmoBack = 10;                   // magazines or shells above LowAmmo before that alarm goes: a few loaded back and fired again

        // O2/H2 generators, all at once. On below GenOnPct of hydrogen or OxyOnPct of oxygen, off with both tanks full; ice is needed.
        static readonly bool GenControl = true;    // false: the generators are left alone
        const double GenOnPct = 0.90, GenOffPct = 0.99;    // share of the hydrogen: topped up soon, to full
        const double OxyOnPct = 0.50, OxyOffPct = 0.90;    // share of the oxygen: half is a long reserve for one pilot; below OxyOnPct without ice: alarm
        const double DockWait = 15;                // s in port without a rise of a low gas before the own ice is used: the base gives nothing
        const double FeedBelow = 0.9;              // share of a generator's volume above which no ice is carried to it: a stack would hardly fit

        // The hydrogen engine, the last resort: only when no reactor works, and never in port.
        static readonly bool EngineControl = true; // false: the engine is left alone
        const double EngOnPct = 0.20, EngOffPct = 0.50;    // share of the battery charge: starts, stops
        const double FlightH2Pct = 0.30;           // share of the hydrogen kept for the flight: below it the engine runs only to keep the power up
        const double FlightH2Back = 0.05;          // share above FlightH2Pct before the engine starts again: the generators must not switch it
        const double CriticalPct = 0.05, CriticalOffPct = 0.10;   // share of the battery charge, with the hydrogen kept: starts, stops

        // Nobody aboard: the AI Move block is switched on, so that the AI Defensive block can fly away from enemies.
        const double AwayDelay = 10;               // s without anybody before that: long enough to change the seat
        static readonly bool AwayFlee = true;      // false: not until the command "ucieczka"
        const double CryoMargin = 0.25;            // m around the cryo chamber that still count as inside: less than from its wall to a person beside it
        const double AlignG = 0.5;                 // m/s2 of natural gravity above which Move keeps the ship level: with less it does not fall fast enough to matter

        // Levelling in gravity. The ship hangs on the thrusters under it: tilted too far they do not hold it up any more. With the mouse let go the
        // ship levels itself, and the pilot cannot tilt it past the angle at which it still holds its height. The gains: to be checked in the game.
        const double LevelMinG = 0.05;             // g of natural gravity below which the gyroscopes are left alone: the ship hardly falls
        const double LevelDelay = 0.5;             // s without mouse and roll keys that count as let go, three runs: a slowly aimed mouse is still for one or two
        const double LevelFree = 0.5;              // degrees from the level at which a still ship is let go; held again from twice as much
        const double LevelBack = 2;                // degrees below the limit to which a ship tilted too far is brought back: the pilot must not flap at it
        const double LevelSafety = 0.8;            // share of the angle at which the thrust just holds the weight: the rest is for climbing and braking
        const double LevelMargin = 0.02;           // share of the thrust that must be left over the weight, with less the limit is 0 (alarm ZA CIEZKI)
        const double LevelRate = 1;                // rad/s, the fastest turn: more would be hard to stop
        const double LevelGain = 2;                // 1/s, rad/s for each rad of tilt: lower if the ship rocks around the level, higher if it levels slowly
        const double TurnStart = 0.1;              // rad/s2 the gyroscopes can give the ship, the first guess, rather too low. The game does not tell it:
                                                   // the script learns it from the turns it makes
        const double MouseYaw = 0.1;               // rad/s for one unit of the mouse, to the side, while the script holds the ship at the limit
        const double GroundSpeed = 0.5;            // m/s, slower than that and
        const double GroundAlt = 25;               // m, lower than that (from the middle of the ship, the hull is 22.5 m high) it stands on the ground

        // The lights show the state of the ship, the highest one that holds. In the order: flee, hit, enemy (as long as FightKeep),
        // something low, drone repair, docked, calm.
        static readonly bool LightControl = true;  // false: the lights are left alone
        const double HurtShow = 30;                // s the lights show a hit after the last damage: long enough to be noticed
        // One colour per state, in that order: red for flee and hit (told apart by the blinking), orange, yellow, blue, green, white. Pure colours
        // apart from each other, so that they stay different on the walls inside.
        static readonly Color[] LightColors = { new Color(255, 0, 0), new Color(255, 0, 0), new Color(255, 110, 0), new Color(255, 200, 0),
            new Color(0, 80, 255), new Color(0, 255, 0), new Color(255, 255, 255) };
        static readonly float[] LightBlinks = { 0.5f, 1.5f, 0, 1.5f, 0, 0, 0 };   // s from flash to flash, 0: steady. Fast and slow, told apart at a glance
        const float BlinkPart = 50;                // % of that time a blinking light is on: as long as it is off

        // Self-repair: the own welders and the projector in a fight, and in the port of the owner a stock of parts for them.
        static readonly bool WelderControl = true; // false: the welders are left alone
        static readonly bool ProjControl = true;   // false: the projector is left alone
        static readonly bool StockControl = true;  // false: no parts are taken from the base
        const double WelderKeep = 120;             // s the welders (and the projector) work after the last enemy or damage: time to weld up the rest
        // Parts for one repair: 2 decoys, the large hydrogen thruster, the large hydrogen tank, an assault and an artillery turret, and steel
        // plates for 20 blast door blocks. From the recipes in the files of the game: the API does not tell them.
        const string Stock = "SteelPlate:4040,Construction:920,MetalGrid:330,LargeTube:194,SmallTube:60,Motor:50,Computer:68,RadioCommunication:2";
        const int BasePerRun = 40;                 // containers of the base looked into in one run: a look is cheap, 200 of them take 5 s
        const double BaseAgain = 30;               // s before the base is gone through again for a part it did not have enough of

        // The scanner on the transparent LCD: who is around the ship, on a disc seen from above and behind.
        const double ContactKeep = 20;             // s a contact stays without being seen again: after that its place is only a guess
        const double TurretFresh = 2;              // s after a turret or the sensor saw a contact during which it has its full colour: they look once a second
        const double ContactStale = 5;             // s without being seen at all after which it is darkest: lost
        const double ScanDim = 0.55, ScanDark = 0.28;  // share of the colour: only the cameras follow it; nobody sees it
        const int ContactMax = 24;                 // contacts kept, more than the 18 turrets can aim at: it limits what a frame and the search for a ray cost
        const double RayEvery = 1;                 // s between two rays at the same contact, as often as the turrets are asked
        const string ScanTag = "[Skaner]";         // a panel with it in the name is the scanner; without one it is the first transparent LCD
        static readonly bool ScannerMirror = false;    // true: left and right change places, for a pilot who looks at the back of the screen
        static readonly double[] ScanRanges = { 1000, 2000, 5000, 10000 };     // m from the ship to the rim, the smallest that holds all contacts is shown
        // An enemy by kind: large grid or station, small grid, character. Then whoever is neutral or a friend.
        static readonly Color ScanFoe = new Color(255, 0, 0), ScanSmall = new Color(255, 130, 0), ScanMan = new Color(255, 80, 200),
            ScanNeutral = new Color(255, 220, 0), ScanFriend = new Color(0, 255, 0),
            ScanGrid = new Color(0, 110, 130), ScanText = new Color(200, 200, 200);    // the grid darker than the contacts: they must stand out
        const double ScanBack = 0.85;              // the scale goes down only below this share of the smaller range: an enemy at a step must not make it jump

        // The target of the command "cel", also a neutral one: all turrets attack it.
        const double LockRange = 2500;             // m, the ray that looks for it
        const double LockLost = 10;                // s unseen before it is let go
        const double LockBlind = 1.5;              // s unseen before Shoot goes off: only that one may be hit, and what is not seen may have another in front of it.
                                                   // Four rays go out in that time
        static readonly bool LockShoot = true;     // tried in the game 2026-12-30: TrackTarget alone only aims. false: only aim
        static readonly bool LockLog = true;       // log in Custom Data of the scanner, for the first tests; false when it works
        const int LockLogMax = 60;                 // lines kept

        // Icon screens of the cockpits and the survival kit. Ignore in the name: left alone.
        static readonly bool CockpitScreens = true, KitScreen = true;
        // Cockpit screen of each picture, -1: left alone. LargeBlockCockpitSeat has (pixels seen): 0 Top Center 256x177, 1 Top Left, 2 Top Right 256x192,
        // 3 Keyboard 256x146, 4 Bottom Left, 5 Bottom Right 256x199. The kit has one, 512x307.
        const int ScrFlight = 0, ScrEnergy = 1, ScrFight = 2, ScrRepair = 4, ScrGas = 5;
        const int SlowSec = 30;                    // s between drawings without a pilot, for the server; at least 11

        // The call to the combat drones (src/AssaultDrone): the place of an enemy while one is seen. The antennas are raised for that time and
        // put back after it. The command "drony" switches it.
        const string CallChannel = "PaoloDrone.foe";   // the drones listen on it
        const double CallEvery = 10;               // s between two calls: the drones get a fresh place, the channel is not flooded
        static readonly float CallRange = 5000;    // m of the antennas during a call: whoever is that near sees the ship. 0 or SetAntennas = false: not touched
        const double CallKeep = 30;                // s without an enemy before the antennas go back: one may be hidden for a while

        // Repair by the welder drones (src/WelderDrone), with the shared modules: their settings are below.
        const double RepairQuiet = 60;             // s without enemy and damage before a drone is called: in a fight it would be shot down and give the ship away.
                                                   // As long after every start, Recompile and takeover too: this block does not know what was before.
        const double FlameGrace = 3;               // s after a drone at a nozzle is sent away for a fight or a flee, until the thrusters switched off for it are on
                                                   // again: time for it to back away. 0: at once. In peace the module waits 20 s.
        // ----------------------

        const MyRelationsBetweenPlayerAndBlock Enemy = MyRelationsBetweenPlayerAndBlock.Enemies, Own = MyRelationsBetweenPlayerAndBlock.Owner;
        const MyDetectedEntityType Human = MyDetectedEntityType.CharacterHuman, Beast = MyDetectedEntityType.CharacterOther,
            BigGrid = MyDetectedEntityType.LargeGrid, Boat = MyDetectedEntityType.SmallGrid;
        const string StateWord = "stan=";          // from the main block to the other one: the commands "ucieczka", "poziom", "skaner", "drony", 1 or 0 each; then ";" and _ver
        const string LogMark = "=== LF LOG CELU ===";      // in the CustomData of the scanner: from here on it is the script's
        const string ByRay = "promien";
        const string CallMark = "LF zasieg ";      // line in the CustomData of an antenna during a call: range, broadcasting, switched on before it
        const string KeepMark = "LF przed ";       // the same during a repair call, for an antenna that was off or silent: the mark of ServiceGuest.cs has the range only
        const double LockWait = 0.5;               // s a turret aims at a new target before Shoot: until it has turned, IsAimed is that of the last one
        const double SeenNow = 1.5;                // s an enemy counts as seen: turrets, sensor and Defensive block are asked once a second
        const double AttitudeSign = -1;            // the override of a gyroscope turns the ship against the axes of the block (seen in the game); 1 if it turns away
        const double TurnLeast = 0.01;             // rad/s2, the least that the script learns: a tenth of what the slowest ship tested gives
        const int OddRuns = 6;                     // samples in a row that are much too weak before the script believes them: a hit is over in one, 1 s is no hit
        const double Lead = 0.25;                  // s from seeing the tilt to the gyroscopes at full strength: a run and a half
        const float DiscTilt = 0.4f, StalkPart = 0.5f;     // of the scanner, shares of the half width of the disc: its half height; a stalk as long as the range
        const double TakeLook = 5;                 // s after a takeover before welders and projector are switched off: turrets and damage are looked at first
        const double AskHold = 2;                  // s the antennas stay raised after the ship has stopped asking for a drone
        const int ListWork = 8000;                 // blocks of the list compared in one run to find its place: a third of what the game allows
        const double Pause = 0.5;                  // s between two runs that means the script stood still: three times the step of Update10
        static readonly string[] Sides = { "Front", "Back", "Left", "Right", "Up", "Down" };   // as SideOf names them, in the order of Base6Directions

        double _time;                              // s since the start
        long _ver;                                 // of the state of the four command switches: when the last command for them came (UTC, ticks), 0: none yet
        long _run;                                 // runs since the start, 6 in a second
        string _msg = "";                          // answer to the last command
        bool _reload;                              // "odswiez" came in this run
        readonly StringBuilder _sb = new StringBuilder();

        // The two programmable blocks. The working one with the lower EntityId is the main one, the other stands by.
        bool _main;                                // this block works the ship; false: it touches nothing
        bool _other;                               // another block has been the main one since this one was: only that one gives a sign of life
        bool _heard;                               // a sign of life of a lower block has come
        double _beatT;                             // time of the last one, or of the start of the wait for it
        double _newT = -1e9;                       // time of the last sign of life of a lower block that is not in _pbs
        int _beats;                                // BeatByData: the counter this block writes as the main one
        string _seen;                              // BeatByData: the counters of the lower blocks, as read last
        string _shown;                             // what is on the screen of this block
        readonly string _hbTag, _cmdTag;
        readonly IMyBroadcastListener _hbIn, _cmdIn;
        readonly List<IMyProgrammableBlock> _pbs = new List<IMyProgrammableBlock>();

        // Blocks, filled by Refresh: at the start, at a takeover and on the command "odswiez", never on a timer. The player recompiles after changing blocks.
        // A block lost since then stays in its list, as do those with Ignore: ask Ok() before touching one.
        IMyShipController _pit;                    // the axes of the ship come from it: cockpit or Remote Control
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();       // all of the construct
        readonly List<IMyTerminalBlock> _inv = new List<IMyTerminalBlock>();       // those with an inventory
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyReactor> _reacts = new List<IMyReactor>();
        readonly List<IMyPowerProducer> _engs = new List<IMyPowerProducer>();      // hydrogen engines
        readonly List<IMyLargeTurretBase> _turrets = new List<IMyLargeTurretBase>();
        readonly List<IMyCameraBlock> _cams = new List<IMyCameraBlock>();
        readonly List<IMySensorBlock> _sens = new List<IMySensorBlock>();
        readonly List<IMyShipController> _seats = new List<IMyShipController>();   // cockpits and Remote Control, no cryo chambers
        readonly List<IMyCryoChamber> _cryos = new List<IMyCryoChamber>();
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<IMyDefensiveCombatBlock> _defs = new List<IMyDefensiveCombatBlock>();
        readonly List<IMyLightingBlock> _lights = new List<IMyLightingBlock>();
        readonly List<IMyDoor> _doors = new List<IMyDoor>();
        readonly List<IMyShipWelder> _welders = new List<IMyShipWelder>();
        readonly List<IMyProjector> _projs = new List<IMyProjector>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        readonly List<IMyLandingGear> _gears = new List<IMyLandingGear>();
        readonly List<IMyTerminalBlock> _kits = new List<IMyTerminalBlock>();      // survival kits

        // The pass of Setup over the blocks, a slice in every run.
        bool _setupDone;                           // since this block took over, it has been through all blocks once
        bool _busy;                                // a pass is going on
        bool _init;                                // the pass also puts the start state: after a start or recompile only
        int _at;                                   // blocks of _todo looked at
        string _pre;                               // prefix of the pass
        IMyShipController _axes;                   // cockpit of the pass, null: no names
        readonly List<IMyTerminalBlock> _todo = new List<IMyTerminalBlock>();
        readonly HashSet<string> _taken = new HashSet<string>();           // names in use, the numbered ones also without their number
        readonly Dictionary<string, List<IMyTerminalBlock>> _groups = new Dictionary<string, List<IMyTerminalBlock>>();
        readonly List<string> _keys = new List<string>();                  // groups that have no numbers yet
        readonly Queue<KeyValuePair<IMyTerminalBlock, string>> _names = new Queue<KeyValuePair<IMyTerminalBlock, string>>();   // still to be written

        // Measurements of the main block, at most about 1 s old (the damage 2 s); where and how fast: of this run.
        Vector3D _pos, _vel, _grav, _spin;         // m, m/s, m/s2, rad/s, in the axes of the world
        double _speed, _g, _mass;                  // m/s, m/s2 of natural gravity, kg
        readonly double[] _push = new double[6], _pushSum = new double[6];         // N by Base6Directions.Direction of the cockpit; the pass going on
        double _h2 = -1, _o2 = -1, _batPct = -1;   // 0..1, -1: no tank or battery
        double _h2L, _o2L, _batMWh;                // the same in litres and MWh
        int _h2St, _o2St, _batSt;                  // for the kit: 1 a tank only fills (Stockpile), 2 one of the blocks is damaged, off or without power
        double _feedPct = -1;                      // the same of the batteries that can feed the ship: not switched off, not on Recharge
        double _ice, _uran, _iceSum, _uranSum;     // kg (the game counts ore and ingots in kg)
        // Pieces by kind, of the kinds that the guns of the ship take: 0 when there is none at all. A launcher that takes several
        // kinds would warn about each one that is missing; this ship has none.
        readonly Dictionary<string, int> _ammo = new Dictionary<string, int>();
        readonly HashSet<string> _takes = new HashSet<string>();                  // those kinds, from Refresh
        readonly List<MyItemType> _types = new List<MyItemType>();
        readonly Dictionary<string, int> _found = new Dictionary<string, int>();   // the pass going on
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        bool _docked, _geared;                     // a connector is locked, a landing gear is locked
        double _heldT = -1e9, _passT, _pushT = -1e9;       // time when one was seen last; start of the pass over the thrusters going on, of the one that _push comes from
        double _foeT = -1e9, _hitT = -1e9;         // time of the last sight of an enemy, of the last damage
        int _hurt, _lost;                          // blocks damaged, blocks of the lists that are gone
        float[] _was;                              // for each block of _tmp as looked at last: 0 not seen or gone, -1 there but not measured, else 1 + its damage
        int _there, _hurtNow;                      // blocks found and damaged in the pass going on
        int _thrAt, _invAt, _dmgAt;                // where the passes are
        double _doorT;                             // time of the next round of the doors
        readonly List<string> _alarms = new List<string>();                        // of this second, for the screen
        double _stopM = -1, _stopS;                // m and s to stop, -1: it does not, or nothing tells
        string _flee = "";                         // FleeState of this second
        int _state = 6;                            // LightState of this second
        bool _low;                                 // the screen warns of something that is not the fight
        bool _lightDue;                            // Panel has run: the lights follow in the next run
        int _lightWas = -1;                        // state the lights were given, -1: each one is to be compared

        // Gas and power. What is switched on is read from the blocks every time, so that a block that takes over goes on from there.
        bool _genOn, _engOn;                       // as the last GenTick and EngineTick left them
        bool _reactOn;                             // a reactor works
        bool _engNone;                             // the engine is wanted, but none can be switched on
        bool _supplied, _counted;                  // since the passes started again, gas and batteries, and the cargo, have been read
        bool _looked, _wasFree;                    // GenTick has run since then; the ship was not in port at its last run
        double _h2Was, _o2Was, _h2Rise, _o2Rise;   // levels of the last GenTick; time when each rose last, or the ship was free
        int _feedAt;                               // where IceFeed looks next
        bool _h2Low, _o2Low, _o2None;              // these alarms are up; _o2None: oxygen low and no ice
        readonly HashSet<string> _ammoLow = new HashSet<string>();

        // Self-repair.
        int _missing = -1;                         // blocks the projector still has to build, -1: not known
        class Part
        {
            public MyItemType Type;
            public string Name;
            public int Want, Have, Lack;           // pieces; Have: in all of the ship at the last pass over the cargo
            public int Wait;                       // _cargoPasses from which Have counts what was last taken from the base
            public double Vol;                     // m3 of one piece
            public double Next;                    // time from which the base is gone through for it again
        }
        readonly List<Part> _parts = new List<Part>();             // from Stock
        int _partAt;                               // part that StockTick looks at next
        int _cargoPasses;                          // passes over the cargo completed
        string _stockLack = "", _stockBad = "";    // for the screen: what the reserve lacks; entries of Stock that are not understood
        long _baseId;                              // connector of the base whose containers are in _store, 0: none
        readonly List<IMyTerminalBlock> _store = new List<IMyTerminalBlock>();
        Part _fetching;                            // part the containers of the base are being gone through for, null: none
        int _storeAt;                              // container of _store to look into next

        // Nobody aboard, and the flee.
        bool _away;                                // nobody is aboard, for AwayDelay at least
        bool _eye;                                 // a sensor that sees people works
        bool _flew;                                // a flee is on that was seen while _eye was true
        bool _fleeOn = AwayFlee;                   // the command "ucieczka" changes it; the main block tells the other one
        double _seenT;                             // time when somebody was seen last, or when it was not known
        double _manT;                              // time when somebody was seen last, or the takeover
        readonly List<long> _mine = new List<long>();      // Move blocks switched on by the script
        bool _took;                                // since this block took over: the setup still runs, nobody was seen and Defensive has not fled
        readonly List<MyDetectedEntityInfo> _sensed = new List<MyDetectedEntityInfo>();

        // Levelling. Whether a gyroscope is held is read from the block in every run, never from here.
        bool _levelOn = true;                      // the command "poziom" changes it; the main block tells the other one
        string _levelOff = "";                     // why the assist does nothing, "": it works
        double _tilt, _tiltMax;                    // rad from the level; rad the pilot may tilt the ship
        double _handT = -1e9;                      // time of the last move of the mouse or roll key
        bool _back;                                // tilted too far by the pilot, on the way back
        double _turnAcc = TurnStart;               // rad/s2, learned
        double _gyroSum;                           // GyroPower of the working gyroscopes, all together, that _turnAcc belongs to
        int _odd;                                  // samples in a row much weaker than _turnAcc
        bool _asked;                               // the script turned the ship in the last run,
        Vector3D _ask, _spinWas;                   // rad/s: to this speed, from this one, in the axes of the cockpit

        // Who is around. Only what the block itself has seen: after a takeover the list starts empty.
        class Contact
        {
            public long Id;
            public Vector3D Pos, Vel;              // m, m/s in the axes of the world, at SeenT
            public double SeenT, TriedT;           // time when it was seen last; when a ray at it was tried last
            public double GunT = -1e9;             // time when a turret or the sensor saw it last
            public int Look;                       // the last _look in which it counted as seen: by a turret, the sensor, Defensive, or chosen and confirmed
            public MyRelationsBetweenPlayerAndBlock Rel;
            public MyDetectedEntityType Type;
            public string Name;
        }
        readonly List<Contact> _contacts = new List<Contact>();
        int _look = 1;                             // number of the last ContactTick
        readonly HashSet<long> _grids = new HashSet<long>();       // of the ship, from Refresh
        Contact _lock;                             // the target of the command "cel", in _contacts too; null: none
        long _lockId;                              // its Id, known to See before the contact is there
        long _rayRun;                              // run in which the last ray went out
        int _aimed;                                // turrets that aim at it, for the screens
        double _pickT, _blockT;                    // time when it was chosen; when a ray at it hit another ship or person last
        double _sentT;                             // time of the last TrackTarget, a message to everybody on the server,
        Vector3D _sentAt;                          // and the place in it
        // Turrets that aim for the script, and since when; -1: does not work, or has another target. One stays here until it is given back: also one renamed with Ignore in the
        // meantime, or that Refresh has lost. By the block, not its id: after an error the lists may be empty.
        readonly Dictionary<IMyLargeTurretBase, double> _driven = new Dictionary<IMyLargeTurretBase, double>();
        readonly List<IMyLargeTurretBase> _hush = new List<IMyLargeTurretBase>();    // with Ignore, Shoot still to be switched off after a takeover
        const string GunStuck = "WIEZYCZKA NIE ZWOLNIONA";
        string _said = "", _brief = "";            // the last answer about it, whole and for the combat screen
        // The log of the target. Lines wait here for LogOut.
        readonly List<string> _log = new List<string>();
        double _logT = -1e9, _lineT, _kindT;       // time of the last write; of the next line about the target, and about the kinds of turrets
        string _by;                                // who saw it last
        int _tried, _hits, _freed, _hot;           // rays at it and hits since the last line; turrets given back, and how many had Shoot on
        double _sayT = -1e9;                       // time of the last answer about it
        int _camAt;                                // camera that is asked first for the next ray
        bool _scanOn = true;                       // the command "skaner" changes it; the main block tells the other one
        IMyTextSurface _scan;                      // from Refresh, null: no such screen
        bool _blank;                               // this block has wiped it, there is nothing to draw
        bool _shift;                               // the last frame began with an empty sprite
        double _scanRange;                         // m to the rim in that frame, 0: none yet

        // The call to the drones. That one is on is told by the mark on the antennas alone: a recompile and the other block see it too.
        bool _callOn = true;                       // the command "drony" changes it; the main block tells the other one
        double _callT = -1e9;                      // time of the last call
        double _weldT = -1e9;                      // time of a takeover that found welders on: what the other block saw is not known
        double _holdT;                             // time of the takeover: a call found then stays for CallKeep, the turrets may find the enemy again;
                                                   // welders and projector stay for TakeLook

        // Repair by the drones. The drone at work: _fxWho of Service.cs, 0: none.
        string _repairNo = "";                     // why none may come now, "": it may
        double _calmT;                             // last time without a fight or a flee, or the takeover: FlameGrace runs from here
        double _askT = -1e9;                       // time when the modules wanted a drone or had one last
        bool _fresh;                               // Refresh has run and no Setup after it

        public Program()
        {
            _hbTag = "LF.hb." + Me.CubeGrid.EntityId;
            _cmdTag = "LF.cmd." + Me.CubeGrid.EntityId;
            _hbIn = IGC.RegisterBroadcastListener(_hbTag);
            _cmdIn = IGC.RegisterBroadcastListener(_cmdTag);
            ReadStock(Stock);
            _fxHold = !ProjControl;
            Refresh();
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        public void Main(string argument, UpdateType updateSource)
        {
            // The game stops a script after an error: the gyroscopes must not keep turning the ship.
            // A block that stands by leaves them to the main one.
            try { Run(argument); }
            catch
            {
                if (_main)
                {
                    // Each on its own: what failed may fail here again.
                    try { FreeGyros(); } catch { }
                    // Also after a takeover that failed: the turrets still do what the other block told them. The list may be half filled.
                    if (_lock != null || _driven.Count > 0 || !_setupDone)
                    {
                        try { GridTerminalSystem.GetBlocksOfType(_turrets, Ours); } catch { }
                        FreeGuns(!_setupDone);
                    }
                    else Hush();
                }
                throw;
            }
        }

        void Run(string arg)
        {
            _time += Since();
            bool sec = _run % 6 == 0;              // once a second
            _run++;
            if (sec) _alarms.Clear();              // every tick of this second may raise one, the screen shows them in its last run
            RoleTick(sec);
            // Commands that the other block passed on. One that stands by throws them away: they must not wait for a takeover.
            while (_cmdIn.HasPendingMessage)
            {
                var m = _cmdIn.AcceptMessage();
                var data = m.Data as string;
                if (data == null || !FromMyShip(m.Source)) continue;
                if (data.StartsWith(StateWord))
                {
                    // The main block takes only what is newer than its own: a block that comes back tells its old state first. One that
                    // stands by takes everything: a recompiled main block begins at version 0 again.
                    long v;
                    long.TryParse(data.Substring(data.IndexOf(';') + 1), out v);        // without a version (an old script): 0
                    if (_main && v <= _ver) continue;
                    _ver = v;
                    _fleeOn = Flag(data, 0, _fleeOn); _levelOn = Flag(data, 1, _levelOn); _scanOn = Flag(data, 2, _scanOn); _callOn = Flag(data, 3, _callOn);
                }
                else if (_main) Command(data);
            }
            if (!_main) { Standby(arg); return; }
            if (!Ok(_pit)) PickPit();
            if (!string.IsNullOrWhiteSpace(arg)) Command(arg);
            // Not after the setup: "odswiez" begins it again each time.
            if (_hush.Count > 0 && _run % 6 == 0)
            {
                Hush();
                if (_hush.Count > 0) Alarm(GunStuck);
            }
            // Once a run, however many "odswiez" were waiting.
            if (_reload) { _reload = false; Refresh(); Setup(); }
            SetupStep();
            Measure();
            // Once a second, but a pilot who sits down gets the ship at once.
            // In every run while nobody is: Move must not be on without a working sensor, unless it flies already.
            if (_took || _run % 6 == 0 || _away || Alone() && Manned()) AwayTick();
            // Not even the setup is waited for when these only switch Move off and, with somebody in a seat, let go of the gyroscopes.
            bool ready = _setupDone || Manned();
            if (ready || !_away) FleeTick();
            if (ready) LevelTick();
            if (_setupDone)
            {
                DoorTick();
                RayTick();
                LockTick();
                LogOut();
                RepairTick();                      // before CallTick: a drone is sent away before the antennas are raised for the fight
                if (_run % 3 == 2) ScanDraw();     // every 0.5 s
                if (_lightDue) LightTick();
                if (_run % 6 == 3) { GenTick(); EngineTick(); StockTick(); }    // once a second, in the run that has just read gas and batteries
                // Once a second, in the run that has just asked for enemies: not with the many thrusters or inventories.
                if (_run % 6 == 0) { WeldTick(); ProjTick(); Panel(); Plan(); }
                if (_run % 6 == 4) CallTick();                     // once a second
                if (_run % 3 == 1 || _run % 6 == 3) DrawTick();    // not with the scanner (2, 5) and not with Panel (0)
            }

            _sb.Clear().Append("LARGE FIGHTER\nBloki: ").Append(_tmp.Count);
            if (_pit == null) _sb.Append("\nBrak kokpitu albo Remote Control");
            if (!Ok(_scan as IMyTerminalBlock)) _sb.Append("\nBrak ekranu skanera");
            if (!_setupDone) _sb.Append("\nUstawianie blokow...");
            if (_msg.Length > 0) _sb.Append('\n').Append(_msg);
            Report();
        }

        // s since the run before this one.
        double Since() { return Runtime.TimeSinceLastRun.TotalSeconds; }

        // Echo of _sb with the cost of the run under it.
        int _peak; // the highest instruction count of a run since the last Recompile

        void Report()
        {
            int n = Runtime.CurrentInstructionCount;
            if (n > _peak) _peak = n;
            _sb.Append("\n\nCzas ").Append(Runtime.LastRunTimeMs.ToString("0.00")).Append(" ms, instr. ").Append(n).Append(" (max ").Append(_peak).Append(")");
            Echo(_sb.ToString());
        }

        // ---------------------------------------------------------------- the two programmable blocks

        // Decides whether this block is the main one, and gives the sign of life when it is.
        void RoleTick(bool sec)
        {
            // Switched off or without power, even for a moment: the other block may have worked the ship meanwhile.
            bool pause = Since() > Pause;
            if (pause) _beatT = _time;
            // Long enough for the other one to have taken over: the ship may be anywhere by now, no start state any more.
            if (Since() >= TakeOver) _init = false;
            bool lower = false;                    // there is a block that goes before this one
            string counters = "";
            for (int i = 0; i < _pbs.Count; i++)
            {
                var p = _pbs[i];
                if (p.EntityId >= Me.EntityId || !Mine(p) || !p.IsWorking) continue;
                lower = true;
                if (BeatByData && sec) counters += p.CustomData.Split('\n')[0] + ";";
            }
            while (_hbIn.HasPendingMessage)
            {
                var m = _hbIn.AcceptMessage();
                var data = m.Data;
                if (BeatByData || !(data is long) || (long)data == Me.EntityId || !FromMyShip(m.Source)) continue;
                _other = true;
                if ((long)data > Me.EntityId) continue;
                Heard();
                // A lower block put in after the start is not in the list: only its signs of life tell of it, for TakeOver s each.
                // Those of the list are not timed here: one that is switched off or destroyed is replaced at once.
                if (!Listed((long)data)) _newT = _time;
            }
            if (BeatByData && sec && counters.Length > 0 && counters != _seen) { _seen = counters; Heard(); }
            if (_time - _newT < TakeOver) lower = true;

            // With Ignore in its own name a block never works the ship: the other one does not count it as a rival.
            bool main = !Skipped(Me) && (!lower || _time - _beatT >= TakeOver);
            bool took = false;
            if (main != _main || main && pause)
            {
                // A block that stops being the main one lets go of what it had set, once.
                if (!main) { ReleaseGyros(); _init = false; TellState(); RepairEnd(); if (_lock != null) { LetLock("czuwa"); LogOut(); } }     // the next one may have been off when the command came
                // Old words of a drone to this block, from when it was the main one before; every block has its own.
                if (main && !_main) while (IGC.UnicastListener.HasPendingMessage) IGC.UnicastListener.AcceptMessage();
                _main = main;
                if (main) { Takeover(); took = true; }
            }
            // At once after a takeover too: the other block must not go on for up to a second.
            if (_main && (sec || took)) Beat();
            if (_main) _other = false;
        }

        // Only a programmable block of this ship is listened to, not a friendly script that knows the tag.
        // One of the list that is not there any more was ours: its last words ("stan=") come after it is destroyed.
        bool FromMyShip(long id)
        {
            var p = GridTerminalSystem.GetBlockWithId(id) as IMyProgrammableBlock;
            return p != null ? p.IsSameConstructAs(Me) : Listed(id);
        }

        void Heard() { _heard = _other = true; _beatT = _time; }

        bool Listed(long id)
        {
            for (int i = 0; i < _pbs.Count; i++)
                if (_pbs[i].EntityId == id) return true;
            return false;
        }

        // To the other programmable block.
        void Tell<T>(string tag, T data) { IGC.SendBroadcastMessage(tag, data, TransmissionDistance.CurrentConstruct); }

        void TellState() { Tell(_cmdTag, StateWord + (_fleeOn ? "1" : "0") + (_levelOn ? "1" : "0") + (_scanOn ? "1" : "0") + (_callOn ? "1" : "0") + ";" + _ver); }

        // After a command that changed one of these switches. The later command counts, whichever block got it; + 1: two at the same moment,
        // or a clock that was set back.
        void Changed() { _ver = Math.Max(_ver + 1, DateTime.UtcNow.Ticks); TellState(); }

        // The state number i of such a message; was: what stays when the message does not have it.
        static bool Flag(string data, int i, bool was)
        {
            i += StateWord.Length;
            return i < data.Length ? data[i] == '1' : was;
        }

        void Beat()
        {
            TellState();
            if (!BeatByData) { Tell(_hbTag, Me.EntityId); return; }
            // The counter takes the first line, the rest of CustomData stays.
            string d = Me.CustomData;
            int end = d.IndexOf('\n');
            Me.CustomData = ++_beats + (end < 0 ? "" : d.Substring(end));
        }

        // This block is the main one, from now on or again after a pause: it takes the ship over as it finds it.
        void Takeover()
        {
            _setupDone = false;                    // first: after an error in here the turrets are given back
            // The list of this block may be older than the ship: the other one may have read it again since. In the first run too: this block
            // may have been off since its start.
            Refresh();
            FreeGuns(true);                        // the other block may have died with a target
            ReleaseGyros();
            _asked = _back = false;
            _heldT = _time;                        // the thrust read as the main block before, if ever, is old
            Restart();
            _redraw = true;                        // and what it left on the other screens
            _draw.Clear();
            _doorT = _time + DoorSec;              // the doors are left as found: the first round comes later
            // The start state only for the block that is main from its start on; later the ship may be fighting or fleeing.
            // Taken over again after a short pause, a pass that has not finished keeps it.
            if (_run == 1) _init = true;
            // A Move block that runs, also a damaged one: the other block may have switched it on for a flee. The ship counts as away until
            // AwayTick has looked, later in this run, so that a flee goes on without a break. Not at the start: there the start state switches Move off.
            _mine.Clear();
            for (int i = 0; i < _moves.Count && !_init; i++)
                if (Mine(_moves[i]) && _moves[i].Enabled) _mine.Add(_moves[i].EntityId);
            _away = _mine.Count > 0;
            _flew = _away && Fleeing();            // whether this flight began before the sensor went is not known: it may go on
            _took = true;
            _seenT = _manT = _time;
            _holdT = _time;
            // Welders found on are at work for a reason: they get their full time again. Not _hitT: lights, call and repair go by that.
            if (!_init && AnyOn(_welders)) _weldT = _time;
            _calmT = _time;
            _fxDark = true; _fxFireT = _time;      // thrusters that the other block switched off for a drone come back when it has left
            _contacts.Clear();                     // seen by this block before, if ever: old
            _lock = null; _lockId = 0;
            _blank = false;                        // what the other block left on the scanner is not known
            Setup();
            Screen("LARGE FIGHTER\nGlowny");
        }

        // A block that stands by writes to its own screen and nothing else; a command goes to the main one.
        void Standby(string arg)
        {
            if (!string.IsNullOrWhiteSpace(arg)) Tell(_cmdTag, arg);
            _sb.Clear().Append("LARGE FIGHTER\nCZUWA\nZnak zycia: ");
            if (_heard) _sb.Append((int)(_time - _beatT)).Append(" s temu");
            else _sb.Append("brak");
            Screen(_sb.ToString());
            Report();
        }

        // The screen of this programmable block, written only when the text changes. Font and size only when it is switched to text: what the
        // player sets later stays.
        void Screen(string text)
        {
            var s = Me.GetSurface(0);
            if (s == null || text == _shown) return;
            if (s.ContentType != ContentType.TEXT_AND_IMAGE)
            {
                s.ContentType = ContentType.TEXT_AND_IMAGE;
                s.Font = "Monospace";
                s.FontSize = 0.65f;
            }
            s.WriteText(text);
            _shown = text;
        }

        void Command(string arg)
        {
            string c = Plain(arg);
            switch (c)
            {
                case "odswiez": _msg = "Bloki odswiezone"; _reload = true; break;
                case "ucieczka": _fleeOn = !_fleeOn; _msg = _fleeOn ? "Ucieczka wlaczona" : "Ucieczka wylaczona"; Changed(); break;
                case "poziom": _levelOn = !_levelOn; _msg = _levelOn ? "Poziomowanie wlaczone" : "Poziomowanie wylaczone"; Changed(); break;
                case "skaner": _scanOn = !_scanOn; _msg = _scanOn ? "Skaner wlaczony" : "Skaner wylaczony"; Changed(); break;
                case "drony":
                    _callOn = !_callOn; _msg = _callOn ? "Wzywanie dronow wlaczone" : "Wzywanie dronow wylaczone"; Changed();
                    if (_setupDone) CallTick();             // switched off during a call: the antennas go back at once
                    break;
                case "cel": Pick(); break;
                case "pusc": LetLock("brak celu"); break;
                default: _msg = "Nieznana komenda: " + c; break;
            }
        }

        // Small letters without the Polish marks and without spaces at the ends: a command may be typed either way.
        static string Plain(string s)
        {
            const string From = "\u0105\u0107\u0119\u0142\u0144\u00f3\u015b\u017a\u017c", To = "acelnoszz";
            s = (s ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < From.Length; i++) s = s.Replace(From[i], To[i]);
            return s;
        }

        // ---------------------------------------------------------------- blocks

        // Service.cs calls it too, when a block that was gone is welded up again (_fresh: then it gets name and settings).
        void Refresh()
        {
            // The check for damage goes through _tmp by number: from the start with the new list.
            if (_fxAt >= 0) { _fxAt = -1; _fxScanT = -1e9; }
            _fresh = true;
            GridTerminalSystem.GetBlocksOfType(_tmp, Ours);
            _inv.Clear(); _cons.Clear(); _gyros.Clear(); _thr.Clear(); _tanks.Clear(); _gens.Clear(); _bats.Clear(); _reacts.Clear(); _engs.Clear();
            _turrets.Clear(); _cams.Clear(); _sens.Clear(); _seats.Clear(); _cryos.Clear(); _moves.Clear(); _defs.Clear(); _lights.Clear(); _doors.Clear();
            _welders.Clear(); _projs.Clear(); _ants.Clear(); _beacons.Clear(); _gears.Clear(); _kits.Clear();
            _pbs.RemoveAll(p => !p.Closed);        // one that is gone stays: FromMyShip still takes its last words
            _draw.Clear();                         // its numbers are places in the lists
            _redraw = true;
            Restart();
            _takes.Clear(); _grids.Clear();
            _scan = null;
            _blank = false;
            bool tagged = false;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (b.HasInventory) _inv.Add(b);
                _grids.Add(b.CubeGrid.EntityId);
                var panel = b as IMyTextPanel;
                if (panel != null)
                {
                    bool tag = b.CustomName.Contains(ScanTag);
                    if (!Skipped(b) && (tag ? !tagged : _scan == null && b.BlockDefinition.SubtypeId.Contains("Transparent"))) _scan = panel;
                    tagged |= tag && _scan == panel;
                    continue;
                }
                // What the guns take, so that magazines of hand weapons in cargo raise no alarm.
                if (b is IMyUserControllableGun && b.HasInventory && !Skipped(b))
                {
                    _types.Clear();
                    b.GetInventory(0).GetAcceptedItems(_types, IsAmmo);
                    for (int k = 0; k < _types.Count; k++) _takes.Add(_types[k].SubtypeId);
                }
                var c = b as IMyShipController;
                if (c != null)
                {
                    // A cryo chamber is a cockpit for the game, but nobody flies from it.
                    var cryo = c as IMyCryoChamber;
                    if (cryo != null) { _cryos.Add(cryo); continue; }
                    _seats.Add(c);
                    continue;
                }
                // A block is of one kind: stop at the first list that takes it.
                if (Take(b, _thr) || Take(b, _lights) || Take(b, _turrets) || Take(b, _cams) || Take(b, _doors) || Take(b, _bats) || Take(b, _reacts)
                    || Take(b, _gens) || Take(b, _tanks) || Take(b, _welders) || Take(b, _gyros) || Take(b, _cons) || Take(b, _ants) || Take(b, _gears)
                    || Take(b, _sens) || Take(b, _moves) || Take(b, _defs) || Take(b, _projs) || Take(b, _beacons) || Take(b, _pbs)) continue;
                // The API has no interface of its own for a hydrogen engine.
                if (Ends(b.BlockDefinition.TypeIdString, "HydrogenEngine")) Take(b, _engs);
                else if (Ends(b.BlockDefinition.TypeIdString, "SurvivalKit")) _kits.Add(b);
            }
            PickPit();
        }

        // _pit: the best seat of the list that works, the main cockpit first, a cockpit before Remote Control.
        // Picked again from the same list when the one in use is lost.
        void PickPit()
        {
            _pit = null;
            int best = -1;
            for (int i = 0; i < _seats.Count; i++)
            {
                var c = _seats[i];
                int rank = (c.IsMainCockpit ? 2 : 0) + (c is IMyCockpit ? 1 : 0);
                if (rank > best && c.CanControlShip && c.CubeGrid == Me.CubeGrid && Ok(c)) { best = rank; _pit = c; }
            }
        }

        static bool Take<T>(IMyTerminalBlock b, List<T> list) where T : class
        {
            var x = b as T;
            if (x != null) list.Add(x);
            return x != null;
        }

        // There, whole, ours and not left alone by the player. Switched off is fine: the script may be the one to switch it on.
        bool Ok(IMyTerminalBlock b) { return b != null && Mine(b) && b.IsFunctional; }

        // The player has told the script to leave it alone.
        static bool Skipped(IMyTerminalBlock b) { return b.CustomName.Contains(IgnoreTag); }

        // The same for a block that counts, or is set back, damaged too.
        bool Mine(IMyTerminalBlock b) { return Ours(b) && !Skipped(b); }

        // After an error: asks the game for the gyroscopes, an error in Refresh leaves the list half filled.
        void FreeGyros()
        {
            GridTerminalSystem.GetBlocksOfType(_gyros, Ours);
            ReleaseGyros();
        }

        // The speeds go to 0 as well, and first: without the override the game ignores them. Left in the block they would turn the ship
        // as soon as the player switches the override on by hand.
        void ReleaseGyros()
        {
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Mine(g) || !g.GyroOverride) continue;
                Speeds(g, 0, 0, 0);
                g.GyroOverride = false;
            }
        }

        static void Speeds(IMyGyro g, float x, float y, float z)
        {
            if (Math.Abs(g.Pitch - x) > 0.001f) g.Pitch = x;
            if (Math.Abs(g.Yaw - y) > 0.001f) g.Yaw = y;
            if (Math.Abs(g.Roll - z) > 0.001f) g.Roll = z;
        }

        // ---------------------------------------------------------------- names and settings

        // Starts a pass over the blocks that names them and sets them up. Only the main block does; only what differs is written.
        // A name that starts with the prefix and a dot stays: the player may rename any block and it is kept.
        void Setup()
        {
            if (!Ok(_pit)) PickPit();
            _pre = Prefix();
            if (NameBlocks && _pre.Length == 0) _msg = "Nazwa siatki bez wielkich liter i cyfr: bloki bez nazw (NamePrefix w CONFIG)";
            _axes = _pre.Length > 0 ? _pit : null;             // without a cockpit there are no directions: the names wait
            _todo.Clear(); _todo.AddRange(_tmp);               // "odswiez" during the pass starts it again
            _taken.Clear(); _groups.Clear(); _keys.Clear(); _names.Clear();
            _at = 0;
            _busy = true;
            _fresh = false;
        }

        // One slice of the pass: first every block is looked at, then group after group gets its numbers and names.
        void SetupStep()
        {
            if (!_busy) return;
            // Its cockpit is lost: the sides would be wrong. From the start, with the next one, or without names when there is none.
            if (_axes != null && !Ok(_axes)) Setup();
            for (int left = SetupPerRun; left > 0; left--)
            {
                if (_at < _todo.Count) { Look(_todo[_at++]); continue; }
                if (_names.Count == 0)
                {
                    if (_keys.Count == 0)
                    {
                        if (_freed > 0) Log((_init ? "start" : "przejecie") + Freed());
                        _busy = _init = false; _setupDone = true;
                        return;
                    }
                    string key = _keys[_keys.Count - 1];
                    _keys.RemoveAt(_keys.Count - 1);
                    Number(_groups[key], key, key == _pre + ".PB" || key == _pre + ".Welder Tank" || key == _pre + ".Decoy Tank", _taken, _names);
                }
                var n = _names.Dequeue();
                if (Ours(n.Key)) n.Key.CustomName = n.Value;     // lost since it was looked at
            }
        }

        // Settings of one block, and its place among those that wait for a name.
        void Look(IMyTerminalBlock b)
        {
            if (!Ours(b)) return;                              // closed, or split off the ship since the lists were built
            string now = b.CustomName;
            _taken.Add(now);
            int sp = now.LastIndexOf(' '), k;
            if (sp > 0 && int.TryParse(now.Substring(sp + 1), out k)) _taken.Add(now.Substring(0, sp));
            if (now.Contains(IgnoreTag)) return;
            Configure(b);
            if (_init) InitState(b);
            if (_axes == null || now.StartsWith(_pre + ".")) return;
            string full = _pre + "." + NewName(b);
            List<IMyTerminalBlock> g;
            if (!_groups.TryGetValue(full, out g)) { _groups[full] = g = new List<IMyTerminalBlock>(); _keys.Add(full); }
            g.Add(b);
        }

        string Prefix() { return !NameBlocks ? "" : NamePrefix.Length > 0 ? NamePrefix : Short(Me.CubeGrid.CustomName); }

        static string Short(string name)
        {
            string s = "";
            foreach (char c in name ?? "") if (char.IsUpper(c) || char.IsDigit(c)) s += c;
            return s;
        }

        // The side of the ship that a direction of the world points to; axes: those of the cockpit.
        static string SideOf(Vector3D dir, MatrixD axes)
        {
            double f = Vector3D.Dot(dir, axes.Forward), u = Vector3D.Dot(dir, axes.Up), r = Vector3D.Dot(dir, axes.Right);
            if (Math.Abs(f) >= Math.Abs(u) && Math.Abs(f) >= Math.Abs(r)) return f > 0 ? "Front" : "Back";
            if (Math.Abs(u) >= Math.Abs(r)) return u > 0 ? "Up" : "Down";
            return r > 0 ? "Right" : "Left";
        }

        // Where the block looks, seen from _pit. Works at any time, also before the first Setup and without names; "" without a cockpit.
        string Side(IMyCubeBlock b)
        {
            if (!Ok(_pit)) PickPit();
            return _pit == null ? "" : SideOf(b.WorldMatrix.Forward, _pit.WorldMatrix);
        }

        // The name of a block without prefix and number.
        string NewName(IMyTerminalBlock b)
        {
            string type = b.BlockDefinition.TypeIdString;
            // A thruster goes by the way it pushes the ship, against its flame; a turret by the side it stands on.
            string side = Ends(type, "_Thrust") ? SideOf(b.WorldMatrix.Backward, _axes.WorldMatrix)
                : SideOf(b is IMyLargeTurretBase ? b.WorldMatrix.Up : b.WorldMatrix.Forward, _axes.WorldMatrix);
            double off = Vector3D.Dot(b.GetPosition() - _axes.GetPosition(), _axes.WorldMatrix.Right) / _axes.CubeGrid.GridSize;
            // A name that the game gave loses its number: the numbers go by place.
            string now = b.CustomName, def = b.DefinitionDisplayNameText;
            int k;
            if (now.StartsWith(def + " ") && int.TryParse(now.Substring(def.Length + 1), out k)) now = def;
            return BaseName(type, b.BlockDefinition.SubtypeId, side, off, now);
        }

        // off: cells to the right of the cockpit, negative to the left. name: what the block is called now, kept by all other kinds.
        static string BaseName(string type, string subtype, string side, double off, string name)
        {
            if (Ends(type, "_CameraBlock")) return "Camera " + side;
            if (Ends(type, "_Thrust")) return (subtype.Contains("Hydrogen") ? "Thruster H2 " : "Thruster Ion ") + side;
            string turret = TurretKind(type, subtype);
            if (turret != null) return turret + " " + (side == "Up" ? "Top" : side == "Down" ? "Bottom" : side);
            if (Ends(type, "_ShipConnector")) return "Connector " + side;
            if (Ends(type, "_MyProgrammableBlock")) return "PB";
            bool welder = Ends(type, "_ShipWelder");
            if (welder || Ends(type, "_Decoy")) return (welder ? "Welder " : "Decoy ") + (off > WingOff ? "Wing Right" : off < -WingOff ? "Wing Left" : "Tank");
            return name;
        }

        // null: not one of the four turrets of this ship.
        static string TurretKind(string type, string subtype)
        {
            if (subtype == "LargeCalibreTurret") return "Artillery";
            if (subtype == "LargeBlockMediumCalibreTurret") return "Assault";
            if (Ends(type, "_LargeGatlingTurret")) return "Gatling";
            return Ends(type, "_InteriorTurret") ? "Interior" : null;
        }

        // Numbers a group by place: Min (X, then Y, then Z), which is a fixed corner of a block of several cells however it is turned,
        // unlike Position. The programmable blocks go by EntityId. Numbers in use are skipped; one block alone has none unless always.
        static void Number(List<IMyTerminalBlock> group, string name, bool always, HashSet<string> taken, Queue<KeyValuePair<IMyTerminalBlock, string>> names)
        {
            group.Sort((a, b) => a is IMyProgrammableBlock ? a.EntityId.CompareTo(b.EntityId) : a.Min.CompareTo(b.Min));
            bool number = always || group.Count > 1 || taken.Contains(name);
            int n = 1;
            for (int i = 0; i < group.Count; i++)
            {
                string full = name;
                if (number)
                {
                    while (taken.Contains(name + " " + n)) n++;
                    full = name + " " + n++;
                }
                names.Enqueue(new KeyValuePair<IMyTerminalBlock, string>(group[i], full));
            }
        }

        // The settings of one block: safe to write at any time, also in flight and in a fight.
        void Configure(IMyTerminalBlock b)
        {
            if (b.ShowOnHUD) b.ShowOnHUD = false;
            var ant = b as IMyRadioAntenna;
            if (ant != null) { if (SetAntennas) Antenna(ant); return; }
            var beacon = b as IMyBeacon;
            if (beacon != null)
            {
                if (!SetAntennas) return;
                if (BeaconRange > 0 && beacon.Radius != BeaconRange) beacon.Radius = BeaconRange;
                Power(beacon, BeaconRange > 0);
                return;
            }
            var turret = b as IMyLargeTurretBase;
            if (turret != null) { if (SetTurrets) Turret(turret); return; }
            var sensor = b as IMySensorBlock;
            if (sensor != null) { if (SetSensor) Sensor(sensor); return; }
            var cam = b as IMyCameraBlock;
            if (cam != null) { if (!cam.EnableRaycast) cam.EnableRaycast = true; return; }
            var gyro = b as IMyGyro;
            if (gyro != null) { if (gyro.GyroPower != 1) gyro.GyroPower = 1; return; }
            var move = b as IMyFlightMovementBlock;
            if (move != null)
            {
                if (!move.CollisionAvoidance) move.CollisionAvoidance = true;
                if (!move.AlignToPGravity) move.AlignToPGravity = true;
                return;
            }
        }

        // The state the ship starts in: once, after a start or recompile. Never later: a new block may be welded in during a fight,
        // and the second block may take over while the ship flees.
        void InitState(IMyTerminalBlock b)
        {
            var gyro = b as IMyGyro;
            if (gyro != null && gyro.GyroOverride) gyro.GyroOverride = false;
            var door = b as IMyDoor;
            if (door != null && door.Status != DoorStatus.Closed && door.Status != DoorStatus.Closing) door.CloseDoor();
            if (StartsOff(b, WelderControl, ProjControl)) Power((IMyFunctionalBlock)b, false);
            var ant = b as IMyRadioAntenna;
            if (ant != null && SetAntennas) DropMark(ant);
        }

        // welders, projs: may the script switch them?
        static bool StartsOff(IMyTerminalBlock b, bool welders, bool projs)
        {
            return b is IMyShipWelder && welders || b is IMyProjector && projs || b is IMyFlightMovementBlock;
        }

        static void Power(IMyFunctionalBlock b, bool on) { if (b.Enabled != on) b.Enabled = on; }

        // A call for help by the repair modules leaves a line with the range to put back. The line of the script's own call stays: CallTick ends it.
        static void DropMark(IMyRadioAntenna a)
        {
            string d = a.CustomData;
            if (d.Contains(GsMark) || d.Contains(KeepMark))
            {
                var lines = new List<string>(d.Split('\n'));
                lines.RemoveAll(l => l.StartsWith(GsMark) || l.StartsWith(KeepMark));
                string kept = string.Join("\n", lines);
                if (kept != d) a.CustomData = kept;
            }
        }

        void Antenna(IMyRadioAntenna a)
        {
            // In a call: CallTick or, for a repair, GuestRadio holds it, and what it had before is written on it. At the start the line of a repair call goes.
            if (MarkAt(a.CustomData, CallMark) >= 0 || !_init && a.CustomData.Contains(GsMark)) return;
            // The range first: not a moment at the one it was left with.
            if (a.Radius != QuietRange) a.Radius = QuietRange;
            if (!a.EnableBroadcasting) a.EnableBroadcasting = true;
            Power(a, true);
        }

        void Turret(IMyLargeTurretBase t)
        {
            string kind = TurretKind(t.BlockDefinition.TypeIdString, t.BlockDefinition.SubtypeId);
            // A server with another version of the game must not stop the script here.
            try
            {
                if (kind != null)
                {
                    bool art = kind == "Artillery", gatling = kind == "Gatling", large = art || kind == "Assault", close = gatling || kind == "Interior";
                    if (!t.TargetEnemies) t.TargetEnemies = true;
                    if (t.TargetNeutrals) t.TargetNeutrals = false;
                    if (t.TargetLargeGrids != large) t.TargetLargeGrids = large;
                    if (t.TargetStations != large) t.TargetStations = large;
                    if (!t.TargetSmallGrids) t.TargetSmallGrids = true;        // the artillery too: the turrets are how an enemy is found
                    if (t.TargetMissiles != close) t.TargetMissiles = close;
                    if (t.TargetCharacters != close) t.TargetCharacters = close;
                    if (t.TargetMeteors != gatling) t.TargetMeteors = gatling;
                }
                float far = t.GetProperty("Range").As<float>().GetMaximum(t);
                if (t.Range != far) t.Range = far;
            }
            catch (Exception e) { _msg = "Wiezyczki: zasieg i cele ustaw recznie (" + e.Message + ")"; }
        }

        // The whole hull and hardly more: whoever it sees is aboard.
        void Sensor(IMySensorBlock z)
        {
            Power(z, true);
            if (!z.DetectPlayers) z.DetectPlayers = true;
            if (!z.DetectOwner) z.DetectOwner = true;
            if (!z.DetectFriendly) z.DetectFriendly = true;
            if (!z.DetectEnemy) z.DetectEnemy = true;          // for the contacts; who is aboard counts no enemy
            float left = Reach(z, Base6Directions.Direction.Left), right = Reach(z, Base6Directions.Direction.Right),
                top = Reach(z, Base6Directions.Direction.Up), bottom = Reach(z, Base6Directions.Direction.Down),
                front = Reach(z, Base6Directions.Direction.Forward), back = Reach(z, Base6Directions.Direction.Backward);
            if (z.LeftExtend != left) z.LeftExtend = left;
            if (z.RightExtend != right) z.RightExtend = right;
            if (z.TopExtend != top) z.TopExtend = top;
            if (z.BottomExtend != bottom) z.BottomExtend = bottom;
            if (z.FrontExtend != front) z.FrontExtend = front;
            if (z.BackExtend != back) z.BackExtend = back;
        }

        // m from the sensor to the end of the grid on one side of it, with the margin.
        float Reach(IMySensorBlock z, Base6Directions.Direction side)
        {
            var d = Base6Directions.GetIntVector(z.Orientation.TransformDirection(side));
            var g = z.CubeGrid;
            var far = (d.X + d.Y + d.Z > 0 ? g.Max : g.Min) - z.Position;
            int cells = far.X * d.X + far.Y * d.Y + far.Z * d.Z;
            return Math.Min(z.MaxRange, (cells + 0.5f) * g.GridSize + SensorMargin);
        }

        // ---------------------------------------------------------------- measurements

        // The passes start again: new lists, or a takeover.
        void Restart()
        {
            _thrAt = _invAt = _dmgAt = _there = _hurtNow = 0;
            _was = new float[_tmp.Count];
            _missing = -1;
            _baseId = 0;
            _lightWas = -1;                        // a new light or a new main block: what they show is not known
            _lightDue = false;                     // and what is low is not known before the screen has looked
            _iceSum = _uranSum = 0;
            _supplied = _counted = _looked = false;
            _found.Clear();
            Array.Clear(_pushSum, 0, 6);
        }

        // Where the ship is and how it moves in every run; of the rest one group per run in turn, so that no run reads much.
        void Measure()
        {
            if (_pit != null)
            {
                _pos = _pit.GetPosition();
                var v = _pit.GetShipVelocities();
                _vel = v.LinearVelocity;
                _spin = v.AngularVelocity;
                _grav = _pit.GetNaturalGravity();
                _speed = _vel.Length();
                _g = _grav.Length();
            }
            Damage();
            switch ((int)(_run % 6))
            {
                case 1: case 4: Thrust(); break;          // twice a second
                case 2: case 5: CargoStep(); break;
                case 3: Supply(); break;
                case 0: Around(); break;
            }
        }

        void Thrust()
        {
            if (_pit == null) return;
            _mass = _pit.CalculateShipMass().PhysicalMass;
            MatrixD axes = _pit.WorldMatrix;
            if (_thrAt == 0) _passT = _time;
            for (int left = ReadPerRun; left > 0 && _thrAt < _thr.Count; left--)
            {
                var t = _thr[_thrAt++];
                // A thruster pushes the ship against its flame.
                if (Ok(t) && t.IsWorking) _pushSum[Array.IndexOf(Sides, SideOf(t.WorldMatrix.Backward, axes))] += t.MaxEffectiveThrust;
            }
            if (_thrAt < _thr.Count) return;
            Array.Copy(_pushSum, _push, 6);
            Array.Clear(_pushSum, 0, 6);
            _thrAt = 0;
            _pushT = _passT;
        }

        // Ice, uranium, ammunition and components in everything that holds items.
        void CargoStep()
        {
            for (int left = ReadPerRun; left > 0 && _invAt < _inv.Count; left--)
            {
                var b = _inv[_invAt++];
                if (!Ok(b)) continue;
                for (int k = 0; k < b.InventoryCount; k++)
                {
                    _items.Clear();
                    b.GetInventory(k).GetItems(_items);
                    for (int i = 0; i < _items.Count; i++)
                    {
                        var type = _items[i].Type;
                        double n = (double)_items[i].Amount;
                        if (IsAmmo(type) || Ends(type.TypeId, "_Component"))     // no kind of the one has a name of the other
                        {
                            int had;
                            _found.TryGetValue(type.SubtypeId, out had);
                            _found[type.SubtypeId] = had + (int)n;
                        }
                        else if (type.SubtypeId == "Ice" && Ends(type.TypeId, "_Ore")) _iceSum += n;
                        else if (type.SubtypeId == "Uranium" && Ends(type.TypeId, "_Ingot")) _uranSum += n;
                    }
                }
            }
            if (_invAt < _inv.Count) return;
            _ice = _iceSum; _uran = _uranSum;
            _counted = true;
            _cargoPasses++;
            for (int i = 0; i < _parts.Count; i++) _found.TryGetValue(_parts[i].Name, out _parts[i].Have);
            _ammo.Clear();
            foreach (var kind in _takes)
            {
                int n;
                _found.TryGetValue(kind, out n);
                _ammo[kind] = n;
            }
            _found.Clear();
            _iceSum = _uranSum = 0;
            _invAt = 0;
        }

        static bool Ends(string type, string end) { return type.EndsWith(end); }

        static bool IsAmmo(MyItemType type) { return Ends(type.TypeId, "_AmmoMagazine"); }

        // Gas and batteries.
        void Supply()
        {
            double h = 0, hMax = 0, o = 0, oMax = 0, e = 0, eMax = 0, f = 0, fMax = 0;
            _h2St = _o2St = _batSt = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (!Mine(t)) continue;
                bool hyd = t.BlockDefinition.SubtypeId.Contains("Hydrogen");
                int st = !t.IsWorking ? 2 : t.Stockpile ? 1 : 0;
                if (hyd) _h2St = Math.Max(_h2St, st); else _o2St = Math.Max(_o2St, st);
                if (!t.IsFunctional) continue;
                double cap = t.Capacity;
                if (hyd) { h += cap * t.FilledRatio; hMax += cap; }
                else { o += cap * t.FilledRatio; oMax += cap; }
            }
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (!Mine(b)) continue;
                if (!b.IsWorking) _batSt = 2;
                if (!b.IsFunctional) continue;
                e += b.CurrentStoredPower; eMax += b.MaxStoredPower;
                if (b.Enabled && b.ChargeMode != ChargeMode.Recharge) { f += b.CurrentStoredPower; fMax += b.MaxStoredPower; }
            }
            _h2L = h; _o2L = o; _batMWh = e;
            _h2 = Share(h, hMax);
            _o2 = Share(o, oMax);
            _batPct = Share(e, eMax);
            _feedPct = Share(f, fMax);
            _supplied = true;
        }

        static double Share(double part, double whole) { return whole > 0 ? part / whole : -1; }

        // Port, landing gear and who is around.
        void Around()
        {
            Port();
            ContactTick();
        }

        // Asked with Ours, not Ok: a damaged connector or gear, or one with Ignore, holds the ship as well.
        void Port()
        {
            _docked = _geared = false;
            for (int i = 0; i < _cons.Count; i++)
                if (Ours(_cons[i]) && _cons[i].Status == Locked) _docked = true;
            for (int i = 0; i < _gears.Count; i++)
                if (Ours(_gears[i]) && _gears[i].IsLocked) _geared = true;
            if (_docked || _geared) _heldT = _time;
            if (!_docked) _baseId = 0;             // the next time in port the stores are looked up again
        }

        // "" when the ship is free, otherwise what holds it.
        string Held() { return _docked ? "konektor polaczony" : _geared ? "podwozie zaczepione" : ""; }

        // What the terminal blocks miss, a slice in every run. A hit: a block that was there is gone, or one misses more than at the last
        // look. Block by block, so that welding elsewhere hides nothing, and a block that "Ignore" is put on or taken off is no hit.
        // Damaged blocks do not work, so not Ok() here.
        void Damage()
        {
            for (int left = ScanPerRun; left > 0 && _dmgAt < _tmp.Count; left--)
            {
                int i = _dmgAt++;
                var b = _tmp[i];
                float was = _was[i];
                if (!Ours(b))
                {
                    if (was != 0) _hitT = _time;
                    _was[i] = 0;
                    continue;
                }
                _there++;
                _was[i] = -1;
                if (Skipped(b)) continue;
                var s = b.CubeGrid.GetCubeBlock(b.Position);
                if (s == null) continue;
                float d = s.MaxIntegrity - s.BuildIntegrity + s.CurrentDamage;
                if (d > 0.5f) _hurtNow++;                              // hit points: less is rounding
                if (was > 0 && d + 1 > was + 0.5f) _hitT = _time;
                _was[i] = d + 1;
            }
            if (_dmgAt < _tmp.Count) return;
            _hurt = _hurtNow; _lost = _tmp.Count - _there;
            _dmgAt = _there = _hurtNow = 0;
        }

        bool Fight { get { return _time - Math.Max(_foeT, _hitT) < FightKeep; } }

        // ---------------------------------------------------------------- gas and power

        // A generator makes both gases at once: with the hydrogen full and the oxygen low it works on, the oxygen goes first.
        // Without a working oxygen tank (_o2 -1) they stay on: then the pilot breathes what they make.
        void GenTick()
        {
            if (!_supplied || !_counted) return;
            bool lit = AnyOn(_gens);
            if (!GenControl) { _genOn = lit; return; }
            Port();
            bool free = !_docked, arrived = !free && _looked && _wasFree;
            if (free || !_looked || _h2 > _h2Was) _h2Rise = _time;
            if (free || !_looked || _o2 > _o2Was) _o2Rise = _time;
            _h2Was = _h2; _o2Was = _o2;
            _wasFree = free; _looked = true;
            bool h2 = _h2 >= 0 && _h2 < GenOnPct, o2 = _o2 < OxyOnPct;
            // In port the base fills the tanks: the own ice only for a low gas that does not rise. Generators that run there go on to full.
            bool start = free ? h2 || o2 : h2 && _time - _h2Rise >= DockWait || o2 && _time - _o2Rise >= DockWait;
            bool full = (_h2 < 0 || _h2 >= GenOffPct) && _o2 >= OxyOffPct;
            _genOn = (start || lit && !arrived) && !full && _ice >= 1;
            Switch(_gens, _genOn);
            if (_genOn) IceFeed();
            _genOn = AnyOn(_gens);                 // for the screens: lost ones, or with Ignore, do not run for being wanted
        }

        // One stack of ice from the cargo into a generator that has room and takes it (its conveyor may be cut), the rest in the next
        // seconds. A stack that every generator refuses ends the search: the next source a second later. The conveyors do it too,
        // where the generators pull by themselves.
        void IceFeed()
        {
            bool room = false;
            for (int i = 0; i < _gens.Count && !room; i++) room = Hungry(_gens[i]);
            if (!room) return;
            for (int left = Math.Min(ReadPerRun, _inv.Count); left > 0; left--)
            {
                if (_feedAt >= _inv.Count) _feedAt = 0;
                var b = _inv[_feedAt++];
                if (!Ok(b) || b is IMyGasGenerator) continue;
                var from = b.GetInventory(0);
                _items.Clear();
                from.GetItems(_items);
                for (int i = 0; i < _items.Count; i++)
                {
                    if (_items[i].Type.SubtypeId != "Ice" || !Ends(_items[i].Type.TypeId, "_Ore")) continue;
                    for (int k = 0; k < _gens.Count; k++)
                        if (Hungry(_gens[k]) && from.TransferItemTo(_gens[k].GetInventory(0), _items[i], null)) return;
                    return;
                }
            }
        }

        bool Hungry(IMyGasGenerator g)
        {
            if (!Ok(g)) return false;
            var v = g.GetInventory(0);
            return (double)v.CurrentVolume <= (double)v.MaxVolume * FeedBelow;
        }

        void EngineTick()
        {
            if (!_supplied) return;
            bool lit = AnyOn(_engs);
            _reactOn = ReactorWorks();
            if (!EngineControl) { _engOn = lit; _engNone = false; return; }
            Port();
            bool want = !_docked && !_reactOn && EngineWanted(lit, _feedPct, _h2);
            Switch(_engs, want);
            // What the screen says comes from the blocks: a lost engine, or one with Ignore, does not run for being wanted.
            _engOn = AnyOn(_engs);
            _engNone = want && !_engOn;
        }

        // With no reactor and not in port. on: it runs now; bat: of the batteries that can feed the ship, h2: 0..1, -1: nothing to measure.
        // Without such a battery the engine is all that is left (-1 is below every threshold).
        static bool EngineWanted(bool on, double bat, double h2)
        {
            // The hydrogen kept for the flight: burnt only when the ship would lose its power.
            if (h2 >= 0 && h2 < FlightH2Pct) return bat < (on ? CriticalOffPct : CriticalPct);
            if (on) return bat < EngOffPct;
            return bat < CriticalPct || bat < EngOnPct && (h2 < 0 || h2 >= FlightH2Pct + FlightH2Back);
        }

        // Gives power, or has the fuel to when asked. Ours, not Ok: a reactor with Ignore powers the ship too.
        bool ReactorWorks()
        {
            for (int i = 0; i < _reacts.Count; i++)
            {
                var r = _reacts[i];
                if (Ours(r) && r.IsWorking && (r.CurrentOutput > 0 || r.GetInventory(0).ItemCount > 0)) return true;
            }
            return false;
        }

        bool AnyOn<T>(List<T> list) where T : class, IMyFunctionalBlock
        {
            for (int i = 0; i < list.Count; i++)
                if (Ok(list[i]) && list[i].Enabled) return true;
            return false;
        }

        void Switch<T>(List<T> list, bool on) where T : class, IMyFunctionalBlock
        {
            for (int i = 0; i < list.Count; i++)
                if (Ok(list[i])) Power(list[i], on);
        }

        // ---------------------------------------------------------------- self-repair

        // An enemy or damage within WelderKeep, or welders taken over at work.
        bool Threat() { return _time - Math.Max(Math.Max(_foeT, _hitT), _weldT) < WelderKeep; }

        // Once a second, from what the blocks show. Right after a takeover nothing is switched off: this block has not looked around yet.
        void WeldTick()
        {
            bool on = Threat();
            if (WelderControl && (on || _time - _holdT >= TakeLook)) Switch(_welders, on);
        }

        // Once a second. On as long as the welders are, whatever it counts: armour shot off shows nowhere else. While a drone works, on
        // as long as something is, or may be, missing.
        void ProjTick()
        {
            bool there = false, works = false, read = false;
            int left = 0;
            for (int i = 0; i < _projs.Count; i++)
            {
                var p = _projs[i];
                if (!Ok(p)) continue;
                there = true;
                if (!p.IsWorking) continue;
                works = true;
                if (p.IsProjecting) { left += p.RemainingBlocks; read = true; }
            }
            if (read) _missing = left;
            else if (works || !there) _missing = -1;       // without a projection nothing is known; switched off, the last count stays
            // With the list of the ship the module looks at the projection every RepairScanSec and switches it on for that: it stays on, whole ship
            // or not, while a drone may come. Nothing missing, nothing glows.
            bool on = Threat() || _fxWho != 0 && _missing != 0 || _fxMade.Count > 0 && _repairNo.Length == 0;
            if (ProjControl && (on || _time - _holdT >= TakeLook)) Switch(_projs, on);
        }

        // "Name:pieces,...". An entry that is not understood, or a part that the game does not know, is left out and named on the screen.
        void ReadStock(string list)
        {
            _parts.Clear();
            _stockBad = "";
            foreach (var entry in list.Split(','))
            {
                var words = entry.Split(':');
                var part = new Part { Name = words[0].Trim() };
                if (part.Name.Length == 0) continue;
                try
                {
                    part.Type = MyItemType.MakeComponent(part.Name);
                    part.Vol = part.Type.GetItemInfo().Volume;
                }
                catch { }
                if (words.Length == 2 && int.TryParse(words[1], out part.Want) && part.Vol > 0) _parts.Add(part);
                else _stockBad += " " + entry;
            }
        }

        // Once a second: what the ship lacks, and one part of it from the base.
        void StockTick()
        {
            if (!StockControl || !_counted) return;
            bool lack = false;
            _sb.Clear();
            int n = 0;
            for (int i = 0; i < _parts.Count; i++)
            {
                var part = _parts[i];
                // Just after a transfer the pass over the cargo that ends may have looked before it: the old number stays until the next one.
                if (_cargoPasses >= part.Wait) part.Lack = Math.Max(0, part.Want - part.Have);
                if (part.Lack <= 0) continue;
                lack = true;
                if (n > 0) _sb.Append(n % 3 == 0 ? ",\n " : ", ");
                _sb.Append(part.Name).Append(' ').Append(part.Lack);
                n++;
            }
            _stockLack = _sb.ToString();
            if (lack) Fetch();
        }

        // From the cargo containers of a base on a locked connector, of the same owner as this block. They are not known from the start:
        // looked up once for each time in port, and only when something lacks. A few of them in each run.
        void Fetch()
        {
            IMyShipConnector host = null;
            for (int i = 0; i < _cons.Count; i++)
            {
                var c = _cons[i];
                if (!Ok(c) || c.Status != Locked) continue;
                var other = c.OtherConnector;
                if (other != null && other.OwnerId == Me.OwnerId && !other.IsSameConstructAs(Me)) host = other;
            }
            if (host == null) return;
            Func<IMyTerminalBlock, bool> good = b => b is IMyCargoContainer && b.OwnerId == Me.OwnerId && b.IsSameConstructAs(host);
            if (host.EntityId != _baseId)
            {
                _baseId = host.EntityId;
                GridTerminalSystem.GetBlocksOfType(_store, good);
                _fetching = null;
                for (int i = 0; i < _parts.Count; i++) _parts[i].Next = 0;
            }
            for (int i = 0; i < _parts.Count && _fetching == null; i++)
            {
                var p = _parts[_partAt++ % _parts.Count];
                if (p.Lack > 0 && _time >= p.Next) { _fetching = p; _storeAt = 0; }
            }
            var part = _fetching;
            if (part == null) return;
            for (int left = BasePerRun; left > 0 && part.Lack > 0 && _storeAt < _store.Count; left--)
            {
                var box = _store[_storeAt++];
                if (box.Closed || Skipped(box) || !good(box)) continue;        // given away or split off while the ship is in port
                var from = box.GetInventory(0);
                var item = from.FindItem(part.Type);
                // No container takes it, full or no conveyor: the next source a second later.
                if (item.HasValue && !Stow(from, item.Value, part)) return;
            }
            if (part.Lack > 0 && _storeAt < _store.Count) return;
            if (part.Lack > 0) part.Next = _time + BaseAgain;
            _fetching = null;
        }

        // One stack into the cargo containers, as much as lacks and fits. false: nothing of it could be moved.
        bool Stow(IMyInventory from, MyInventoryItem item, Part part)
        {
            int left = (int)item.Amount, had = part.Lack;
            for (int i = 0; i < _inv.Count && left > 0 && part.Lack > 0; i++)
            {
                var box = _inv[i] as IMyCargoContainer;
                if (box == null || !Ok(box)) continue;
                var to = box.GetInventory(0);
                int n = Math.Min(Math.Min(left, part.Lack), (int)((double)(to.MaxVolume - to.CurrentVolume) / part.Vol));
                if (n <= 0 || !from.CanTransferItemTo(to, part.Type)) continue;
                if (!from.TransferItemTo(to, item, n)) break;
                left -= n;
                part.Lack -= n;
                part.Wait = _cargoPasses + 2;
            }
            return part.Lack < had;
        }

        // ---------------------------------------------------------------- nobody aboard: the flee

        // Somebody sits at the controls. Asked with Ours, not Ok: a pilot in a damaged seat or in one with Ignore is aboard too.
        bool Manned()
        {
            for (int i = 0; i < _seats.Count; i++)
                if (Ours(_seats[i]) && _seats[i].IsUnderControl) return true;
            return false;
        }

        // Is anybody aboard: in a seat, or seen by the sensor. Who lies in the cryo chamber is not.
        void AwayTick()
        {
            bool somebody = Manned(), first = _manT == _time;      // first: the run of the takeover
            _eye = false;
            for (int i = 0; i < _sens.Count; i++)
            {
                var z = _sens[i];
                if (!Ok(z) || !z.IsWorking) continue;
                _eye |= z.DetectPlayers && z.DetectOwner;
                _sensed.Clear();
                z.DetectedEntities(_sensed);
                for (int k = 0; k < _sensed.Count; k++)
                {
                    var e = _sensed[k];
                    if (e.Type == Human && e.Relationship != Enemy && !InCryo(e.Position)) somebody = true;
                }
            }
            // A route set by hand is no flee: Move flies it, but neither switched on by the script nor with Defensive fleeing.
            _flew = (_eye || _flew) && Fleeing() && (_mine.Count > 0 || DefFlees());
            _away = AwayNow(_away, somebody, _eye, _flew, _time - _seenT);
            if (somebody || !_away && !_eye) _seenT = _time;
            if (somebody) _manT = _time;
            // Somebody is aboard at the takeover: who switched Move on is not known, it may be a route set by hand. Who comes back while the
            // setup still runs keeps a route too, if Defensive has not begun to flee, but no Move that only waits.
            if (_took && somebody && (first || Fleeing())) _mine.Clear();
            if (somebody || _setupDone || DefFlees()) _took = false;
        }

        // Nobody is known to be aboard: enough to let a target go, also without a sensor. For a flee it is not, that is _away.
        bool Alone() { return _away || _time - _manT >= AwayDelay; }

        // In the axes of the grid: WorldAABB grows when the ship is turned and takes in people beside the chamber.
        bool InCryo(Vector3D place)
        {
            for (int i = 0; i < _cryos.Count; i++)
            {
                var c = _cryos[i];
                if (!Ours(c)) continue;
                Vector3D d = InAxes(place - c.GetPosition(), MatrixD.Transpose(c.CubeGrid.WorldMatrix));
                Vector3D half = (Vector3D)(c.Max - c.Min + Vector3I.One) * (c.CubeGrid.GridSize * 0.5) + CryoMargin;
                if (Math.Abs(d.X) <= half.X && Math.Abs(d.Y) <= half.Y && Math.Abs(d.Z) <= half.Z) return true;
            }
            return false;
        }

        // was: away so far; eye: a sensor to trust works; flying: the ship flies a flee that began with a working sensor; alone: s without anybody.
        // Without a working sensor nobody knows who is aboard, so the ship is not away and no flee begins. One that is shot off or without
        // power must not stop a flee that is under way: until that ends the ship stays away.
        static bool AwayNow(bool was, bool somebody, bool eye, bool flying, double alone)
        {
            return !somebody && (eye ? was || alone >= AwayDelay : was && flying);
        }

        // The AI Defensive block decides when to run and where, the AI Move block flies. The script only switches the Move block on for the
        // time nobody is aboard and the ship is free, and off again. In every run: one that flies a flee it must not, whoever switched it on,
        // is stopped at once. One switched on by hand that flies a route is left alone.
        void FleeTick()
        {
            if (_away) Port();                     // the ship may have been locked since Around looked
            bool want = _fleeOn && _away && Held().Length == 0;
            for (int i = 0; i < _moves.Count; i++)
            {
                var m = _moves[i];
                if (!Ours(m)) continue;
                long id = m.EntityId;
                if (Skipped(m)) { _mine.Remove(id); continue; }   // renamed on the way: stays as it is
                if (!want)
                {
                    // A damaged one too: it must not start flying when it is repaired.
                    if (m.Enabled && (_mine.Contains(id) || DefFlees())) m.Enabled = false;
                    continue;
                }
                if (!m.IsFunctional) continue;
                // A tilted ship falls. Without a seat nothing tells the gravity: then aligned. In every pass, as Setup writes it too.
                bool align = _pit == null || _g > AlignG;
                if (m.AlignToPGravity != align) m.AlignToPGravity = align;
                // Left on by hand and now used for a flee: from here on it is the script's, also when Defensive is shot off and Move flies on.
                if (m.Enabled && !DefFlees()) continue;
                Power(m, true);
                if (!_mine.Contains(id)) _mine.Add(id);
            }
            if (!want) _mine.Clear();
        }

        // A Move block flies the ship now: fleeing, or on a route set by hand. Also one with Ignore, so not Ok(): hands off the gyroscopes.
        bool Fleeing()
        {
            bool mover = false;
            for (int i = 0; i < _moves.Count; i++)
            {
                var m = _moves[i];
                if (!Ours(m) || !m.IsWorking) continue;
                mover = true;
                if (m.IsAutoPilotEnabled && m.CurrentWaypoint != null) return true;
            }
            return mover && DefFlees();
        }

        bool DefFlees()
        {
            for (int i = 0; i < _defs.Count; i++)
                if (Ours(_defs[i]) && _defs[i].IsWorking && _defs[i].IsFleeing) return true;
            return false;
        }

        string FleeState()
        {
            bool move = false, def = false, never = true;
            for (int i = 0; i < _moves.Count; i++)
                if (Ok(_moves[i]) && (_moves[i].IsWorking || !_away && !_moves[i].Enabled)) move = true;     // works, or will be switched on
            for (int i = 0; i < _defs.Count; i++)
                if (Ours(_defs[i]) && _defs[i].IsWorking) { def = true; if (_defs[i].FleeTrigger != FleeTrigger.Never) never = false; }
            return FleeName(Fleeing(), _fleeOn, _away, _eye, Held(), def, never, move);
        }

        static string FleeName(bool flying, bool on, bool away, bool eye, string held, bool def, bool never, bool move)
        {
            return flying ? "LECI" : !on ? "nie, wylaczona komenda" : !eye ? "nie, brak dzialajacego sensora" : held.Length > 0 ? "nie, " + held
                : !def ? "nie, blok Defensive nie dziala" : never ? "nie, Flee trigger = Never" : !move ? "nie, blok Move nie dziala"
                : away ? "gotowa" : "czeka, az nikogo nie bedzie";
        }

        // ---------------------------------------------------------------- levelling in gravity

        // rad the ship may be tilted and still hold its height; push: N of the thrusters that push it up. 0: too heavy, or something is not a number.
        static double TiltMax(double mass, double g, double push)
        {
            double x = push > 0 ? mass * g / push : 1;
            return x < 1 - LevelMargin ? Math.Acos(Math.Max(0, x)) * LevelSafety : 0;
        }

        // The axis, in those of the cockpit, around which the ship turns to the level, always across its up. sky: the unit vector against gravity.
        static Vector3D LevelAxis(Vector3D sky)
        {
            double s = Math.Sqrt(sky.X * sky.X + sky.Z * sky.Z);
            // Upside down any axis will do.
            return s > 1e-6 ? new Vector3D(sky.Z / s, 0, -sky.X / s) : sky.Y < 0 ? Vector3D.Right : Vector3D.Zero;
        }

        // A direction taken from the axes of m to the world; with the transposed m the other way.
        static Vector3D InAxes(Vector3D v, MatrixD m) { return Vector3D.TransformNormal(v, m); }

        static double TiltOf(Vector3D sky) { return Math.Acos(MathHelper.Clamp(sky.Y, -1, 1)); }

        // rad/s for a tilt of angle too much. Never faster than the ship can stop with half of its strength (acc, rad/s2): it must not swing over.
        static double LevelSpeed(double angle, double acc)
        {
            return angle > 0 ? Math.Min(LevelRate, Math.Min(LevelGain * angle, Math.Sqrt(acc * angle))) : 0;
        }

        // The turn, rad/s in the axes of the cockpit, that brings the tilt down to target.
        static Vector3D Righting(Vector3D sky, double target, double acc) { return LevelAxis(sky) * LevelSpeed(TiltOf(sky) - target, acc); }

        // The strength of the gyroscopes from what was just seen. Much less than known, or against the turn, is a hit or a moment without power
        // and tells nothing, unless it goes on (sure). The rest in small steps: a hit along the turn looks like strength.
        static double Learn(double acc, double seen, bool sure)
        {
            return seen < acc / 5 && !sure ? acc : MathHelper.Clamp(acc + (MathHelper.Clamp(seen, acc / 2, acc * 2) - acc) * 0.3, TurnLeast, 2);
        }

        // Standing on the ground, also with the landing gear not locked: on a slope the ship must not be twisted.
        bool OnGround()
        {
            double alt;
            return _speed < GroundSpeed && _pit.TryGetPlanetElevation(MyPlanetElevation.Surface, out alt) && alt < GroundAlt;
        }

        // In every run, after FleeTick. Holds the gyroscopes only while it turns the ship or keeps it level, in all other cases lets them go.
        void LevelTick()
        {
            // The mouse of the seat that steers the ship: the main cockpit, without a pilot in it the one that moves. Not that of a passenger.
            Vector2 mouse = Vector2.Zero;
            float roll = 0;
            for (int i = 0; i < _seats.Count; i++)
            {
                var c = _seats[i];
                if (!Ours(c) || !c.IsUnderControl || !c.CanControlShip) continue;
                bool chief = c.IsMainCockpit;
                if (!chief && (mouse != Vector2.Zero || roll != 0)) continue;
                mouse = c.RotationIndicator;
                roll = c.RollIndicator;
                if (chief) break;
            }
            if (mouse != Vector2.Zero || roll != 0) _handT = _time;
            bool hand = _time - _handT < LevelDelay - 0.01;        // the steps of the time do not add up exactly
            if (!_setupDone) { if (hand) ReleaseGyros(); return; }

            // A gyroscope lost, or back: the strength changes with it at once, not after the first turn that goes wrong. With none it is kept for later.
            double sum = 0;
            for (int i = 0; i < _gyros.Count; i++)
                if (Ok(_gyros[i]) && _gyros[i].IsWorking) sum += _gyros[i].GyroPower;
            if (Math.Abs(sum - _gyroSum) > 0.001)
            {
                if (sum > 0 && _gyroSum > 0) _turnAcc = MathHelper.Clamp(_turnAcc * sum / _gyroSum, TurnLeast, 2);
                if (sum > 0) _gyroSum = sum;
                _asked = false;                    // the last run was half with the old strength: nothing to learn from it
            }

            // Written so that a reading that is not a number counts as no gravity.
            bool air = _pit != null && _g >= LevelMinG * 9.81 && _mass > 0;
            if (air) Port();                       // the ship may have been locked since Around looked
            _tiltMax = air ? TiltMax(_mass, _g, _push[(int)Base6Directions.Direction.Up]) : 0;
            // In port the thrusters may be off: until they are read again after it, the limit is not known.
            bool known = _pushT > _heldT;
            if (air && _tiltMax <= 0 && known) Alarm("ZA CIEZKI");
            MatrixD to = air ? MatrixD.Transpose(_pit.WorldMatrix) : MatrixD.Identity;
            Vector3D sky = air ? InAxes(_grav, to) / -_g : Vector3D.Up;
            _tilt = TiltOf(sky);                   // for the screen also when the assist does nothing
            _levelOff = !_levelOn ? "wylaczony komenda" : _pit == null ? "brak kokpitu" : !air ? "brak grawitacji" : Held().Length > 0 ? Held()
                : Fleeing() ? "leci blok Move" : OnGround() ? "statek stoi na ziemi" : "";
            if (_levelOff.Length > 0) { _back = false; LetGo(); return; }

            Vector3D spin = InAxes(_spin, to);
            // The wanted change was at least twice what the gyroscopes are known to give in a run: then what they did is what they can do, or more
            // than was known. Relative, so that a value learned too low is left again.
            double dt = Since();
            Vector3D miss = _ask - _spinWas;
            double much = miss.Length();
            if (_asked && dt > 0 && dt < Pause && much > 2 * _turnAcc * dt)
            {
                double seen = Vector3D.Dot(spin - _spinWas, miss) / much / dt;
                _odd = seen < _turnAcc / 5 ? _odd + 1 : 0;
                _turnAcc = Learn(_turnAcc, seen, _odd > OddRuns);
            }

            double target = 0;
            Vector3D axis = LevelAxis(sky);
            if (hand)
            {
                // The tilt that the ship reaches when the script starts to brake now. Later it would swing past the limit.
                double off = Math.Max(0, -Vector3D.Dot(spin, axis)), ahead = _tilt + off * Lead + off * off / (1.6 * _turnAcc);
                double low = _tiltMax - MathHelper.ToRadians(LevelBack);
                if (ahead > _tiltMax) _back = true;
                else if (ahead < low) _back = false;
                if (!known) _back = false;
                if (!_back) { LetGo(); return; }
                target = Math.Max(0, low - 0.005);     // rad, a little past the point where the pilot gets the ship back: it must not stop short of it
            }
            else
            {
                _back = false;
                // Level and still: free, so that the shortest move of the mouse works at once.
                double free = MathHelper.ToRadians(LevelFree);
                if (_asked ? _tilt < free && spin.Length() < 0.01 : _tilt < 2 * free) { LetGo(); return; }
            }

            Vector3D rate = Righting(sky, target, _turnAcc);
            if (hand)
            {
                // Held at the limit the pilot still turns the ship around the vertical: mouse to the right, turn to the right. But the tilt goes
                // first: all other turning stays as it is and changes only by what the gyroscopes have left in this run, half of it for safety.
                double now = Vector3D.Dot(spin, axis);
                double left = Math.Max(0, _turnAcc * Math.Min(dt, Pause) - Math.Abs(Vector3D.Dot(rate, axis) - now)) / 2;
                Vector3D other = spin - axis * now, more = sky * -MathHelper.Clamp(mouse.Y * MouseYaw, -LevelRate, LevelRate) - other;
                double l = more.Length();
                rate += other + (l > left ? more * (left / l) : more);
            }
            Turn(rate);
            _asked = true; _ask = rate; _spinWas = spin;
        }

        void LetGo() { ReleaseGyros(); _asked = false; }

        // Has all gyroscopes turn the ship, rad/s in the axes of the cockpit. Compared with the blocks: the other programmable block may have let them go.
        void Turn(Vector3D rate)
        {
            Vector3D w = InAxes(rate * AttitudeSign, _pit.WorldMatrix);
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ok(g)) continue;
                Vector3D v = InAxes(w, MatrixD.Transpose(g.WorldMatrix));
                if (!g.GyroOverride) g.GyroOverride = true;    // first: without it the game ignores the three speeds
                Speeds(g, Step(v.X), Step(v.Y), Step(v.Z));
            }
        }

        // In steps of 0.005 rad/s: every write goes over the network, and a level ship gets exactly 0.
        static float Step(double v) { return (float)(Math.Round(v * 200) / 200); }

        // ---------------------------------------------------------------- contacts and the scanner

        // Once a second: what turrets and sensors see. The only place that sets _foeT. An enemy counts as seen when a turret aims at it, a sensor
        // finds it or the AI Defensive block has found it (that one tells no place: no contact). A ray does not count: the cameras can follow
        // a ship or a station for 10 km, and the fight would never be over. Only for the chosen target it does: the turrets report nothing then.
        void ContactTick()
        {
            bool foe = false;
            _look++;
            for (int i = 0; i < _turrets.Count; i++)
            {
                var t = _turrets[i];
                if (Ok(t) && t.IsWorking && t.HasTarget) foe |= See(t.GetTargetedEntity());
            }
            for (int i = 0; i < _sens.Count; i++)
            {
                if (!Ok(_sens[i]) || !_sens[i].IsWorking) continue;
                _sensed.Clear();
                _sens[i].DetectedEntities(_sensed);
                // It covers the hull: people in it who are no enemies are the crew.
                for (int k = 0; k < _sensed.Count; k++)
                    if (_sensed[k].Type != Human || _sensed[k].Relationship == Enemy || _sensed[k].EntityId == _lockId) foe |= See(_sensed[k], "czujnik");
            }
            for (int i = 0; i < _defs.Count; i++)
            {
                if (!Ok(_defs[i]) || !_defs[i].IsWorking) continue;
                var search = _defs[i].SearchEnemyComponent;
                if (search == null || !search.FoundEnemyId.HasValue) continue;
                foe = true;
                for (int k = 0; k < _contacts.Count; k++)
                    if (_contacts[k].Id == search.FoundEnemyId) _contacts[k].Look = _look;
            }
            if (_lock != null && _lock.Rel == Enemy && _time - _lock.SeenT < ContactStale) { foe = true; _lock.Look = _look; }
            if (foe) _foeT = _time;
            for (int i = _contacts.Count - 1; i >= 0; i--)
                if (_contacts[i] != _lock && _time - _contacts[i].SeenT > ContactKeep) _contacts.RemoveAt(i);
        }

        // Puts what was seen into the list, or brings it up to date there. gun: seen by a turret or the sensor, not by a ray. true: an enemy.
        bool See(MyDetectedEntityInfo e, string by = "wiezyczka")
        {
            if (e.IsEmpty() || Peace(e) || _grids.Contains(e.EntityId) || e.Relationship == Own) return false;
            bool foe = e.Relationship == Enemy;
            // Ships, stations and enemy people: the crew must never show. A missile is gone before the picture shows it, an asteroid is no news.
            if (e.Type != BigGrid && e.Type != Boat
                && (!foe && e.EntityId != _lockId || e.Type != Human && e.Type != Beast)) return foe;
            Contact c = null, old = null;
            for (int i = 0; i < _contacts.Count; i++)
            {
                var k = _contacts[i];
                if (k.Id == e.EntityId) c = k;
                if (k != _lock && (old == null || k.SeenT < old.SeenT)) old = k;
            }
            if (c == null)
            {
                if (_contacts.Count >= ContactMax)
                {
                    if (old == null || old.SeenT >= _time) return foe;     // all of them seen just now
                    _contacts.Remove(old);
                }
                c = new Contact { Id = e.EntityId };
                _contacts.Add(c);
            }
            c.Pos = e.Position;
            c.Vel = e.Velocity;
            c.SeenT = _time;
            if (by != ByRay) { c.GunT = _time; c.Look = _look; }
            c.Rel = e.Relationship;
            c.Type = e.Type;
            c.Name = e.Name;
            if (c.Id == _lockId) { _lock = c; _by = by; }
            return foe;
        }

        // The chosen one is ours by this look: let go at once, before another source says otherwise. true: it was let go.
        bool Peace(MyDetectedEntityInfo e)
        {
            if (_lockId == 0 || e.EntityId != _lockId || !Friend(e.Relationship) && !_grids.Contains(_lockId)) return false;
            _contacts.Remove(_lock);               // the scanner does not show what is ours; a friend comes back with the next look
            LetLock("sojusznik");
            return true;
        }

        // Where a contact is now, if it flies on as it was seen.
        Vector3D Where(Contact c) { return c.Pos + c.Vel * (_time - c.SeenT); }

        // m from the ship to it.
        double Far(Contact c) { return Vector3D.Distance(Where(c), _pos); }

        // The nearest enemy, or null. now: only of those that count as seen in the last look.
        Contact Nearest(bool now = false)
        {
            Contact best = null;
            double far = double.MaxValue;
            for (int i = 0; i < _contacts.Count; i++)
            {
                var c = _contacts[i];
                double d = Vector3D.DistanceSquared(Where(c), _pos);
                if (c.Rel == Enemy && d < far && (!now || c.Look == _look)) { far = d; best = c; }
            }
            return best;
        }

        // In every run at most one ray, at the contact that has waited longest: it keeps those that the turrets do not reach. One that no camera
        // can reach, or whose ray misses, waits its turn again, so that it does not hold up the others. Every other run belongs to the chosen
        // target, also with the scanner switched off: the turrets aim by it.
        void RayTick()
        {
            if (_rayRun == _run) return;
            Contact mine = _run % 2 == 0 ? _lock : null, c = mine;
            if (mine == null && !_scanOn) return;
            double due = _time - RayEvery;
            for (int i = 0; i < _contacts.Count && mine == null; i++)
            {
                double t = Math.Max(_contacts[i].SeenT, _contacts[i].TriedT);
                if (t < due) { due = t; c = _contacts[i]; }
            }
            if (c == null) return;
            c.TriedT = _time;
            Vector3D at = Where(c);
            // From the one after the last camera used: a wing in front of one camera must not block every ray.
            for (int i = 0; i < _cams.Count; i++)
            {
                int n = (_camAt + i) % _cams.Count;
                var cam = _cams[n];
                if (!Ok(cam) || !cam.IsWorking || !cam.EnableRaycast || !cam.CanScan(at)) continue;
                _camAt = n + 1;
                _rayRun = _run;
                var e = cam.Raycast(at);
                if (mine != null)
                {
                    _tried++;
                    if (e.EntityId == _lockId) { _hits++; _blockT = -1e9; }
                    // The own hull in front of a camera tells nothing about the turrets.
                    else if (!_grids.Contains(e.EntityId) && KindOf(e.Type) != "") _blockT = _time;
                }
                See(e, ByRay);
                return;
            }
        }

        // ---------------------------------------------------------------- the chosen target

        // The command "cel": a ray straight ahead. The API does not tell what the pilot has locked from the cockpit.
        void Pick()
        {
            if (_rayRun == _run) return;           // twice in one run: one ray is enough
            if (!_setupDone || Leaving()) { Say("nie teraz"); return; }
            // The camera with the most range, so that one whose view is blocked is not asked twice in a row.
            IMyCameraBlock eye = null;
            double far = 1, have = 0;
            for (int i = 0; i < _cams.Count; i++)
            {
                var cam = _cams[i];
                if (!Ok(cam) || Side(cam) != "Front") continue;
                double can = Math.Min(LockRange, cam.AvailableScanRange);
                have = Math.Max(have, can);
                // Without power or raycast it can do nothing; a server may allow no ray that long.
                if (can > far && cam.CanScan(can)) { far = can; eye = cam; }
            }
            string log = "; kamera " + Dot(have) + " z " + LockRange;
            if (eye == null) { Say("zadna kamera z przodu niegotowa", log); return; }
            _rayRun = _run;
            var e = eye.Raycast(far, 0, 0);
            string note = far < LockRange ? " (kamera siega " + Num(far) + " m)" : "";
            if (e.IsEmpty()) { LetLock("nic przed dziobem", log, note); return; }
            if (Peace(e)) return;
            log = "; " + e.Type + "; " + e.Relationship + "; " + Dot(Vector3D.Distance(e.Position, _pos)) + " m; " + Dot(e.Velocity.Length()) + " m/s" + log;
            string kind = KindOf(e.Type);
            bool own = _grids.Contains(e.EntityId) || Friend(e.Relationship);
            if (own || kind == "") { Say("odmowa, " + (own ? "swoj: " : "nie statek: "), log, e.Name, note); return; }
            if (_lockId != e.EntityId) _pickT = _time;             // the same one again: the turrets go on
            _lockId = e.EntityId;
            See(e, ByRay);
            _lineT = _kindT = _tried = _hits = 0;
            _blockT = _sentT = -1e9;
            Say("", "; cel" + log, LockName(), ", " + kind + (e.Relationship == Enemy ? ", wrog" : ", neutralny") + note);
        }

        // "": no ship and no person.
        static string KindOf(MyDetectedEntityType type)
        {
            return type == BigGrid ? "duzy statek" : type == Boat ? "maly statek" : type == Human || type == Beast ? "postac" : "";
        }

        // text and name on every screen, more not on the combat screen: the letters would be too small. log: what only the log tells.
        // There the commas of the script are semicolons, those of a name stay.
        void Say(string text, string log = "", string name = "", string more = "")
        {
            _brief = "CEL: " + text + name;
            _msg = _said = _brief + more + (LockLog ? ", log: ekran skanera" : "");
            _sayT = _time;
            Log(text.Replace(',', ';') + name + more.Replace(',', ';') + log);
        }

        void Log(string line)
        {
            if (!LockLog) return;
            if (_log.Count >= LockLogMax) _log.RemoveAt(0);        // no scanner takes them
            _log.Add(Dot(_time) + "; " + line);
        }

        string Freed()
        {
            string s = "; zwolnione " + _freed + "; Shoot bylo " + _hot;
            _freed = _hot = 0;
            return s;
        }

        // Adds the waiting lines to those in the CustomData of the scanner, once in 5 s, and not in a run with a ray unless it has waited long.
        void LogOut()
        {
            var b = _scan as IMyTerminalBlock;
            double t = _time - _logT;
            if (_log.Count == 0 || t < 5 || t < 7 && _rayRun == _run || !Ok(b)) return;
            _logT = _time;
            string d = b.CustomData;
            int k = d.IndexOf(LogMark);
            if (k < 0) { k = d.Length + 1; d += "\n" + LogMark; }
            // The first piece is what stands right behind the mark: nothing.
            var all = new List<string>(d.Substring(k + LogMark.Length).Split('\n'));
            all.AddRange(_log);
            while (all.Count > LockLogMax + 1) all.RemoveAt(1);
            b.CustomData = d.Substring(0, k) + LogMark + string.Join("\n", all);
            _log.Clear();
        }

        string LockName() { return _lock == null ? "" : _lock.Name + " " + Num(Far(_lock)) + " m"; }

        // For the screens: the last answer for 5 s, then the target. "": nothing to say.
        string LockText(string said) { return _time - _sayT < 5 ? said : _lock == null ? "" : "CEL: " + LockName() + " (wycelowane " + _aimed + ")"; }

        static bool Friend(MyRelationsBetweenPlayerAndBlock who)
        {
            return who == Own || who == MyRelationsBetweenPlayerAndBlock.Friends || who == MyRelationsBetweenPlayerAndBlock.FactionShare;
        }

        // Nobody aboard, or a flee: no time for a target of the pilot's. A Move block on a route set by hand is no flee.
        bool Leaving() { return Alone() || DefFlees() && Fleeing(); }

        // In every run: the turrets are told where the target is now, and which of them may shoot.
        void LockTick()
        {
            if (_lock == null)
            {
                // Those that could not be given back.
                if (_driven.Count > 0 && _run % 6 == 0)
                {
                    Release();
                    if (_driven.Count > 0) Alarm(GunStuck);
                }
                return;
            }
            bool ours = _grids.Contains(_lock.Id);     // welded or merged to the ship
            string why = ours ? "sojusznik" : _time - _lock.SeenT > LockLost ? "zgubiony" : Alone() ? "brak pilota" : Leaving() ? "ucieczka" : "";
            if (why.Length > 0)
            {
                if (ours) _contacts.Remove(_lock);
                LetLock(why);
                return;
            }
            Vector3D at = Where(_lock);
            // 3 times a second, more often only at a target that has moved more than 2 m.
            bool send = _time - _sentT > 0.3 || Vector3D.DistanceSquared(at, _sentAt) > 4;
            if (send) { _sentT = _time; _sentAt = at; }
            string hold = _time - _lock.SeenT > LockBlind ? "cel niewidoczny" : _time - _blockT < LockBlind ? "cos zaslania cel" : "";
            _aimed = 0;
            bool line = LockLog && _time >= _lineT;
            var all = line ? new int[6] : null;
            var kinds = line ? new Dictionary<string, int[]>() : null;     // the same counts, then azimuth and elevation of one turret of the kind, degrees
            for (int i = 0; i < _turrets.Count; i++)
            {
                var t = _turrets[i];
                double since;
                bool driven = _driven.TryGetValue(t, out since);
                if (!Mine(t)) { if (driven) Release(t); continue; }
                bool works = t.IsWorking, other = false;
                if (works && t.HasTarget)
                {
                    var e = t.GetTargetedEntity();
                    if (Peace(e)) return;
                    other = e.EntityId != 0 && e.EntityId != _lock.Id;
                }
                // New, or it did not work, or it had picked something else itself: silent until then, and waited for from now on.
                bool fresh = works && !other && (!driven || since < 0);
                // Told again at once, too, when it turns to something else while it shoots.
                if (works && (send || fresh || LockShoot && other && t.Shoot)) t.TrackTarget(at, _lock.Vel);
                if (fresh || (works ? other : driven)) _driven[t] = since = fresh ? _time : -1;
                bool aims = works && !other && t.IsAimed;
                if (aims) _aimed++;
                double d = Vector3D.Distance(at, t.GetPosition());
                bool fire = hold == "" && _time - Math.Max(since, _pickT) >= LockWait && MayShoot(aims, d, t.Range);
                if (LockShoot && t.Shoot != fire) t.Shoot = fire;
                if (!line || !works) continue;
                string kind = t.BlockDefinition + "; Range " + Dot(t.Range);     // the subtype alone is empty for some
                int[] n;
                if (!kinds.TryGetValue(kind, out n)) kinds[kind] = n = new int[8];
                var yes = new[] { true, d <= t.Range, t.HasTarget, aims, t.Shoot, t.IsShooting };
                for (int k = 0; k < 6; k++) if (yes[k]) { all[k]++; n[k]++; }
                n[6] = (int)MathHelper.ToDegrees(t.Azimuth);
                n[7] = (int)MathHelper.ToDegrees(t.Elevation);
            }
            if (!line) return;
            _lineT = _time + 2;
            Log(Dot(Far(_lock)) + " m; " + Dot(_time - _lock.SeenT) + " s temu, " + _by + "; promienie " + _tried + "/" + _hits + Counts(all) + (LockShoot && hold != "" ? "; ogien wstrzymany: " + hold : ""));
            _tried = _hits = 0;
            if (_time < _kindT) return;
            _kindT = _time + 10;
            foreach (var k in kinds) Log(k.Key + Counts(k.Value) + "; Azimuth " + k.Value[6] + "; Elevation " + k.Value[7]);
        }

        static string Counts(int[] n)
        {
            return "; sprawne " + n[0] + "; w zasiegu " + n[1] + "; HasTarget " + n[2] + "; IsAimed " + n[3] + "; Shoot " + n[4] + "; IsShooting " + n[5];
        }

        // far, range: m. With Shoot on a turret fires wherever it looks: only at the target, and only as far as it shoots.
        static bool MayShoot(bool aimed, double far, double range) { return aimed && far <= range; }

        void LetLock(string why, string log = "", string more = "")
        {
            if (_lock != null)
            {
                FreeGuns();
                why = "puszczony, " + why;
                log += Freed();
                _logT = Math.Min(_logT, _time - 6);    // written in the next run without a ray
            }
            _lock = null; _lockId = 0;
            Say(why, log, "", more);
        }

        // All of them back to finding their own targets. One with Ignore only when it aimed for the script: once, then it is the player's.
        // ignored, at a takeover: on all others with Ignore Shoot goes off, and nothing else: they may have got it just before the other block died,
        // or that one has given them back while this block paused. Without another block a reset that is still owed stays owed. Here, in Hush and in Release an error of one, also in its name, does not hold up the others.
        void FreeGuns(bool ignored = false)
        {
            foreach (var t in _turrets)
            {
                bool mine = _driven.ContainsKey(t);
                if (ignored && _other || !mine) try { mine = !Skipped(t); } catch { }
                if (mine) _driven[t] = 0;
                else if (ignored)
                {
                    _driven.Remove(t);
                    if (LockShoot && !_hush.Contains(t)) _hush.Add(t);
                }
            }
            Hush();
            Release();
        }

        // Shoot off, once for each of _hush: after that it is the player's. One that fails stays and LockTick tries again.
        void Hush()
        {
            for (int i = _hush.Count - 1; i >= 0; i--)
                try
                {
                    if (Ours(_hush[i]) && _hush[i].Shoot) _hush[i].Shoot = false;
                    _hush.RemoveAt(i);
                }
                catch { }
        }

        // Gives back one, or all of _driven. Also a damaged one, or one without power: it must not wake up aiming at an old place. First all are
        // silent, then they are reset. One that fails stays in _driven and LockTick tries again.
        void Release(IMyLargeTurretBase one = null)
        {
            var guns = new List<IMyLargeTurretBase>();
            if (one != null) guns.Add(one); else guns.AddRange(_driven.Keys);
            for (int k = 0; k < 2; k++)
                foreach (var t in guns)
                    try
                    {
                        if (Ours(t))
                        {
                            if (t.Shoot) { if (k == 0) _hot++; if (LockShoot) t.Shoot = false; }
                            if (k == 0) continue;
                            t.ResetTargetingToDefault();
                            _freed++;
                        }
                        _driven.Remove(t);
                    }
                    catch { }
        }

        // Where a contact stands on the disc. v: m from the ship in the axes of the cockpit (x right, y up, z FORWARD), range: m to the rim, mid: middle
        // of the disc on the screen, rx: half of its width. The foot lies in the plane of the ship, the tip above it for a contact over the ship.
        // Farther than range: on the rim in the same direction; the height ends at range as well.
        static void Project(Vector3D v, double range, Vector2 mid, float rx, bool mirror, out Vector2 foot, out Vector2 tip)
        {
            double flat = Math.Sqrt(v.X * v.X + v.Z * v.Z), k = rx / Math.Max(range, flat);
            foot = mid + new Vector2((float)(mirror ? -v.X * k : v.X * k), (float)(-v.Z * k * DiscTilt));
            tip = foot - new Vector2(0, (float)(MathHelper.Clamp(v.Y / range, -1, 1) * rx * StalkPart));
        }

        // The smallest range that holds far; was: the range shown now, a smaller one is taken only when far is well inside it.
        static double ScanRange(double far, double was)
        {
            int i = 0;
            while (i < ScanRanges.Length - 1 && far > ScanRanges[i] * (ScanRanges[i] < was ? ScanBack : 1)) i++;
            return ScanRanges[i];
        }

        // Colour of a contact: what it is, and in brightness who still tracks it. gun: s since a turret or the sensor saw it, age: since anyone did.
        static Color Tint(MyDetectedEntityType type, MyRelationsBetweenPlayerAndBlock who, double gun, double age)
        {
            Color c = who == Enemy ? type == Boat ? ScanSmall : type == BigGrid ? ScanFoe : ScanMan
                : Friend(who) ? ScanFriend : ScanNeutral;
            double k = gun <= TurretFresh ? 1 : age <= ContactStale ? ScanDim : ScanDark;
            return new Color((int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
        }

        // rot: rad, clockwise.
        static void Box(MySpriteDrawFrame f, string sprite, Vector2 at, float w, float h, Color c, double rot = 0)
        {
            f.Add(new MySprite(SpriteType.TEXTURE, sprite, at, new Vector2(w, h), c, null, TextAlignment.CENTER, (float)rot));
        }

        // The screen shows sprites of the script on black, nothing else.
        static void Prepare(IMyTextSurface s)
        {
            if (s.ContentType != ContentType.SCRIPT) s.ContentType = ContentType.SCRIPT;
            if (!string.IsNullOrEmpty(s.Script)) s.Script = "";
            if (s.ScriptBackgroundColor != Color.Black) s.ScriptBackgroundColor = Color.Black;
        }

        // Every 0.5 s. Black is transparent on this screen: only the lines are seen. Without a cockpit there are no directions: wiped, as when switched off.
        void ScanDraw()
        {
            var b = _scan as IMyTerminalBlock;
            bool on = _scanOn && _pit != null;
            if (!Ok(b) || !b.IsWorking || !on && _blank) return;
            Prepare(_scan);
            _blank = !on;
            var f = _scan.DrawFrame();
            // In multiplayer the game loses sprites that do not change: an empty one in every other frame shifts the list, and all are sent again.
            _shift = !_shift;
            if (_shift) f.Add(new MySprite());
            if (on) Disc(f, (_scan.TextureSize - _scan.SurfaceSize) / 2, _scan.SurfaceSize);
            f.Dispose();
        }

        // corner, size: the visible part of the screen. 7 sprites, up to 3 for each contact and a ring around the chosen one.
        void Disc(MySpriteDrawFrame f, Vector2 corner, Vector2 size)
        {
            Vector2 mid = corner + size / 2;
            // Upright a stalk from the rim reaches 0.9 of rx from the middle: with half of the height it stays on the screen, with the point.
            float rx = Math.Min(size.X * 0.46f, size.Y * 0.5f), line = Math.Max(1, rx / 120), dot = rx * 0.07f;
            Box(f, "CircleHollow", mid, rx * 2, rx * 2 * DiscTilt, ScanGrid);
            Box(f, "CircleHollow", mid, rx, rx * DiscTilt, ScanGrid);
            Box(f, Square, mid, rx * 2, line, ScanGrid);
            Box(f, Square, mid, line, rx * 2 * DiscTilt, ScanGrid);
            Box(f, "Triangle", mid, dot * 1.2f, dot * 1.2f, ScanText);

            // The enemies choose the range, others far away must not shrink the picture of a fight; without an enemy all of them.
            double far = 0, all = 0;
            int foes = 0;
            for (int i = 0; i < _contacts.Count; i++)
            {
                double d = Far(_contacts[i]);
                all = Math.Max(all, d);
                if (_contacts[i].Rel == Enemy) { foes++; far = Math.Max(far, d); }
            }
            double range = _scanRange = ScanRange(foes > 0 ? far : all, _scanRange);
            MatrixD to = MatrixD.Transpose(_pit.WorldMatrix);
            for (int i = 0; i < _contacts.Count; i++)
            {
                var c = _contacts[i];
                Vector3D v = InAxes(Where(c) - _pos, to);
                v.Z = -v.Z;                        // the cockpit looks along -z
                Vector2 foot, tip;
                Project(v, range, mid, rx, ScannerMirror, out foot, out tip);
                Color color = Tint(c.Type, c.Rel, _time - c.GunT, _time - c.SeenT);
                Box(f, Square, foot, dot, line, color);
                float stalk = Math.Abs(foot.Y - tip.Y);
                if (stalk > line) Box(f, Square, (foot + tip) / 2, line, stalk, color);
                Box(f, "Circle", tip, dot, dot, color);
                if (c == _lock) Box(f, "CircleHollow", tip, dot * 2.2f, dot * 2.2f, Color.White);
            }

            // A line of the font "White" is 28.8 high at scale 1.
            float high = Math.Min(size.X, size.Y) * 0.07f, y = corner.Y + size.Y - high * 1.2f, side = size.X * 0.03f;
            f.Add(new MySprite(SpriteType.TEXT, range / 1000 + " km", new Vector2(corner.X + side, y), null, ScanText, "White", TextAlignment.LEFT, high / 28.8f));
            f.Add(new MySprite(SpriteType.TEXT, "Wrogow: " + foes, new Vector2(corner.X + size.X - side, y), null, ScanText, "White", TextAlignment.RIGHT, high / 28.8f));
        }

        // ---------------------------------------------------------------- the call to the drones

        // Once a second. The antennas are raised while an enemy is seen and CallKeep longer; a call found after a recompile or a takeover is
        // left as it is for that time, and raised only when this block has seen an enemy itself.
        void CallTick()
        {
            bool seen = _callOn && _time - _foeT < SeenNow, raise = seen, keep = false;
            if (!seen && _callOn && Marked(CallMark))
            {
                raise = _time - _foeT < CallKeep;
                keep = _time - _holdT < CallKeep;
            }
            bool lift = SetAntennas && CallRange > 0;
            // Raised for a repair until now (its drone has just been sent away): back first, so that the mark tells the range from before both.
            if (raise && lift && Marked(GsMark)) Radio(false);
            for (int i = 0; i < _ants.Count; i++)
            {
                var a = _ants[i];
                if (!Mine(a)) continue;
                if (raise) { if (lift) Raise(a); }
                else if (!keep) PutBack(a, CallMark);
            }
            if (!seen || _time - _callT < CallEvery - 0.01) return;    // the steps of the time do not add up exactly
            _callT = _time;
            var c = Nearest(true);
            // Only the Defensive block knows of the enemy, it tells no place: our own. 0: the drones are not to shoot neutrals.
            Vector3D at = c != null ? Where(c) : _pit != null ? _pos : Me.GetPosition();
            IGC.SendBroadcastMessage(CallChannel, new MyTuple<Vector3D, double>(at, 0));
        }

        bool Marked(string mark)
        {
            for (int i = 0; i < _ants.Count; i++)
                if (Mine(_ants[i]) && MarkAt(_ants[i].CustomData, mark) >= 0) return true;
            return false;
        }

        // Where the line that starts with mark begins, -1: none. In the middle of a line it is a note of the player.
        static int MarkAt(string data, string mark) { return ("\n" + data).IndexOf("\n" + mark, StringComparison.Ordinal); }

        // The mark is written once, with what the antenna had before the call.
        static void Remember(IMyRadioAntenna a, string mark)
        {
            string d = a.CustomData;
            if (MarkAt(d, mark) < 0)
                a.CustomData = d + (d.Length > 0 ? "\n" : "") + mark + (int)a.Radius + " " + (a.EnableBroadcasting ? "1" : "0") + (a.Enabled ? "1" : "0");
        }

        static void Raise(IMyRadioAntenna a)
        {
            Remember(a, CallMark);
            if (a.Radius < CallRange) a.Radius = CallRange;
            if (!a.EnableBroadcasting) a.EnableBroadcasting = true;
            Power(a, true);
        }

        // What the mark tells, and the mark is gone. One that cannot be read: as Setup sets a quiet antenna.
        static void PutBack(IMyRadioAntenna a, string mark)
        {
            string d = a.CustomData;
            int k = MarkAt(d, mark);
            if (k < 0) return;
            int end = d.IndexOf('\n', k), range = 0;
            if (end < 0) end = d.Length;
            var was = d.Substring(k + mark.Length, end - k - mark.Length).Split(' ');
            bool good = was.Length == 2 && was[1].Length == 2 && int.TryParse(was[0], out range), cast = !good || was[1][0] == '1';
            float far = good ? range : QuietRange;
            if (a.Radius != far) a.Radius = far;
            if (a.EnableBroadcasting != cast) a.EnableBroadcasting = cast;
            Power(a, !good || was[1][1] == '1');
            a.CustomData = (d.Substring(0, k) + d.Substring(Math.Min(d.Length, end + 1))).TrimEnd('\n');
        }

        // ---------------------------------------------------------------- repair by the welder drones

        // Why no drone may come now, "": it may. Then the ship is silent too: it does not call and does not raise the antennas.
        // A call to the combat drones that is still marked on an antenna is a fight, also when this block has seen nothing of it.
        string RepairNo()
        {
            return _time - Math.Max(_foeT, _hitT) < RepairQuiet || Marked(CallMark) ? "walka" : Fleeing() ? "ucieczka" : _speed > 0.5 ? "statek leci"
                : _time - _holdT < RepairQuiet ? "start" : "";
        }

        // In every run. The modules look for damage, ask for a drone and guide it.
        void RepairTick()
        {
            _repairNo = RepairNo();
            _nhQuiet = _repairNo.Length > 0;
            // While no drone may come the ship is not checked for it: that costs time in a fight, and switches the projector on.
            // One second after that it is.
            if (!ListReady() || _nhQuiet) _fxScanT = _time - RepairScanSec + 1;
            while (IGC.UnicastListener.HasPendingMessage) NetHear(IGC.UnicastListener.AcceptMessage());
            // The ship comes before the drone: the module goes on as if its wait (FlameSec) were over, switches on what it had marked and drops the marks.
            if (_repairNo != "walka" && _repairNo != "ucieczka") _calmT = _time;
            else if (_time - _calmT >= FlameGrace) _fxFireT = _time - FlameSec - 1;
            _gsAntT = _time;                       // the module does not touch the antennas on its own, only here:
            GuestTick(_repairNo);
            // What waited for a drone may be repaired by the ship's own welders meanwhile: after the silence only a fresh check calls.
            if (_nhQuiet) { _fxAlt = null; if (_fxJob == null) _fxJobT = -1e9; }
            // With only a busy drone around the module wants none for a moment after every check, and calls right after it: lowered for that moment,
            // the antennas would lose the call. And the word that sends a drone away must still reach it.
            if (_nhWant || _nhWho != 0) _askT = _time;
            bool ask = _time - _askT < AskHold;
            if (_run % 12 == 5 && !(ask && _nhQuiet)) Radio(ask);
            if (_fresh) Setup();
        }

        // GuestRadio, and an antenna that was off or silent goes back to just that, with its range.
        void Radio(bool far)
        {
            for (int i = 0; i < _ants.Count && far; i++)
            {
                var a = _ants[i];
                if (Mine(a) && !(a.Enabled && a.EnableBroadcasting) && !a.CustomData.Contains(GsMark)) Remember(a, KeepMark);
            }
            GuestRadio(far);
            for (int i = 0; i < _ants.Count && !far; i++)
                if (Mine(_ants[i])) PutBack(_ants[i], KeepMark);
        }

        // This block stops being the main one: its drone is free for the other block, and nothing of the job is left for later.
        void RepairEnd()
        {
            HelpEnd("przejmuje drugi blok");
            _nhWant = false;
            _fxAlt = null;
            _fxJobT = -1e9;
            FixDrop();
        }

        // The list of the ship (tools/bplist.py) in CustomData, read and put over the ship in two runs before the module gets to it. The module
        // compares every block of the ship with the whole list in one run: 233 times 619 here, and the game stops a script at 50 000 instructions.
        // A few blocks from all over the ship tell the place as well. true: nothing left to do.
        bool ListReady()
        {
            if (!RepairAsk || !Rebuild || _fxSeen || _fxErr.Length > 0) return true;
            if (_pit == null) return false;
            if (!_fxRead)
            {
                _fxRead = true;
                try { FixRead(); } catch (Exception) { _fxErr = "lista w Custom Data uszkodzona, wklej ja jeszcze raz"; }
                return false;
            }
            if (_fxMade.Count == 0) return true;
            var all = new List<IMyTerminalBlock>(_tmp);
            int n = ListSample(_fxMade.Count, all.Count);
            _tmp.Clear();
            for (int i = 0; i < n; i++) _tmp.Add(all[i * all.Count / n]);
            _fxSeen = FixZero(_pit.CubeGrid);
            _tmp.Clear();
            _tmp.AddRange(all);
            if (!_fxSeen) _fxErr = "lista w Custom Data jest innego statku";
            return true;
        }

        // Blocks of the ship to compare with a list that long; FixZero wants 3 that agree and more than half of them.
        static int ListSample(int list, int blocks) { return Math.Min(blocks, Math.Max(5, ListWork / Math.Max(1, list))); }

        // ---------------------------------------------------------------- the status screen, the icon screens and the doors

        void Alarm(string text) { if (!_alarms.Contains(text)) _alarms.Add(text); }

        // value is below the threshold at; once it was, it has to pass at + back. -1: nothing to measure.
        static bool Low(double value, double at, double back, bool was) { return value >= 0 && value < (was ? at + back : at); }

        // m the ship needs to stop, and in how many s. v, g: velocity and gravity, push: thrust by direction, all in the axes of the cockpit
        // (x right, y up, z back). The dampeners brake every axis on its own, with the thrusters that push against the motion. -1: it does not stop.
        static double StopDist(Vector3D v, Vector3D g, double[] push, double mass, out double sec)
        {
            double sum = 0;
            sec = 0;
            for (int k = 0; k < 3; k++)
            {
                double s = v.GetDim(k), a = Math.Abs(s);
                if (a < 0.3) continue;                                  // m/s: drift not worth counting
                int q = k == 0 ? (s > 0 ? 2 : 3) : k == 1 ? (s > 0 ? 5 : 4) : (s > 0 ? 0 : 1);
                double dec = push[q] / mass - g.GetDim(k) * Math.Sign(s);
                if (dec < 0.05) return -1;                              // m/s2: as good as not braking
                double m = a * a / (2 * dec);
                sum += m * m;
                sec = Math.Max(sec, a / dec);
            }
            return Math.Sqrt(sum);
        }

        static string Bar(string label, double part)
        {
            if (part < 0) return label.PadRight(8) + "brak";
            int n = (int)Math.Round(Math.Min(1, part) * 10);
            return label.PadRight(8) + new string('\u2588', n) + new string('\u2591', 10 - n) + (part * 100).ToString("0").PadLeft(4) + "%";
        }

        // The status on the screen of this block, and the values that the icon screens show too.
        void Panel()
        {
            // Above the line that sets _low: the alarms that turn the lights yellow.
            _h2Low = Low(_h2, LowH2, H2Back, _h2Low);
            if (_h2Low) Alarm("Malo wodoru");
            foreach (var a in _ammo)
                if (Low(a.Value, LowAmmo, AmmoBack, _ammoLow.Contains(a.Key))) { _ammoLow.Add(a.Key); Alarm("Malo amunicji: " + a.Key + " " + a.Value); }
                else _ammoLow.Remove(a.Key);
            // Without a working oxygen tank nothing holds oxygen: without ice that is as bad as an empty one.
            // What is not measured yet (after "odswiez") changes neither.
            if (_supplied) _o2Low = _o2 < 0 || Low(_o2, OxyOnPct, H2Back, _o2Low);
            if (_supplied && _counted) _o2None = _o2Low && _ice < 1;
            if (_o2None) Alarm("MALO TLENU, BRAK LODU");
            _low = _alarms.Count > 0;
            _lightDue = true;
            // Below it: the screen only.
            if (_engOn) Alarm("SILNIK H2 PRACUJE");
            if (_engNone) Alarm("BRAK ZASILANIA: silnik H2 niedostepny");
            if (_counted && _reacts.Count > 0 && _uran <= 0 && !ReactorWorks()) Alarm("BRAK URANU");
            if (Fight) Alarm(_hitT > _foeT ? "WALKA: obrazenia" : "WALKA: wrog");

            _sb.Clear().Append("LARGE FIGHTER");
            for (int i = 0; i < _alarms.Count; i++) _sb.Append("\n! ").Append(_alarms[i]);
            // Without a seat nothing tells the motion: what was read last is not shown as if it were now.
            _stopM = -1;
            if (_pit == null) _sb.Append("\nPredkosc brak\nHamowanie brak");
            else
            {
                MatrixD to = MatrixD.Transpose(_pit.WorldMatrix);
                _stopM = StopDist(InAxes(_vel, to), InAxes(_grav, to), _push, _mass, out _stopS);
                _sb.Append("\nPredkosc ").Append(Num(_speed)).Append(" m/s\nHamowanie ");
                if (_stopM < 0) _sb.Append("NIEMOZLIWE");
                else _sb.Append(Num(_stopM)).Append(" m, ").Append(Num(_stopS)).Append(" s");
            }
            _flee = FleeState();
            _sb.Append("\nUcieczka: ").Append(_flee).Append("\nPoziom: ");
            if (_levelOff.Length > 0) _sb.Append(_levelOff);
            else _sb.Append(Deg(_tilt)).Append(" / ").Append(Deg(_tiltMax)).Append(" st.");
            string aim = LockText(_said);
            if (aim != "") _sb.Append('\n').Append(aim);
            _sb.Append('\n').Append(Bar("Wodor", _h2)).Append('\n').Append(Bar("Tlen", _o2)).Append('\n').Append(Bar("Baterie", _batPct));
            _sb.Append("\nLod ").Append(Num(_ice)).Append(" kg, uran ").Append(_uran.ToString("0.0")).Append(" kg");
            _sb.Append("\nAmunicja:");
            if (_ammo.Count == 0) _sb.Append(" brak");
            foreach (var a in _ammo) _sb.Append("\n ").Append(a.Key).Append(' ').Append(a.Value);
            _sb.Append("\nUszkodzone: ").Append(_hurt).Append(", stracone: ").Append(_lost);
            if (_missing > 0) _sb.Append("\nBrakuje blokow (projektor): ").Append(_missing);
            if (_stockLack.Length > 0) _sb.Append("\nBrak w zapasie: ").Append(_stockLack);
            if (_stockBad.Length > 0) _sb.Append("\nZapas, niezrozumiale:").Append(_stockBad);
            string fix = FixText();
            if (fix.Length > 0) _sb.Append('\n').Append(fix);
            if (RepairAsk && _repairNo.Length > 0 && _hurt + _lost > 0) _sb.Append("\nDron naprawczy nie teraz: ").Append(_repairNo);
            Screen(_sb.ToString());
        }

        static int LightState(bool flee, bool hit, bool foe, bool low, bool repair, bool docked)
        {
            return flee ? 0 : hit ? 1 : foe ? 2 : low ? 3 : repair ? 4 : docked ? 5 : 6;
        }

        // Once a second, the state for the icon screens too. Written when the state changes, and only what differs; Enabled is the player's.
        void LightTick()
        {
            _lightDue = false;
            // A Move block must really fly: the Defensive block says it flees as soon as it has a place to go, with Move off too.
            // Fleeing() alone is true for a route set by hand: with the pilot aboard that is no flee.
            int s = _state = LightState((DefFlees() || _away) && Fleeing(), _time - _hitT < HurtShow, _time - _foeT < FightKeep, _low, _fxWho != 0, _docked);
            if (!LightControl || s == _lightWas) return;
            _lightWas = s;
            Color color = LightColors[s];
            float blink = LightBlinks[s];
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                // Ours, not Ok: a damaged light would show the old state after its repair.
                if (!Mine(l)) continue;
                if (l.Color != color) l.Color = color;
                if (Math.Abs(l.BlinkIntervalSeconds - blink) > 0.01f) l.BlinkIntervalSeconds = blink;
                if (Math.Abs(l.BlinkLength - BlinkPart) > 0.5f) l.BlinkLength = BlinkPart;
            }
        }

        // The icon screens, after src/StartShip. Once a second Plan says which ones are due, DrawTick draws two at most in one run.

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45),
            CCyan = new Color(70, 190, 255), CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125), CBarBg = new Color(35, 40, 45);
        const TextAlignment AtLeft = TextAlignment.LEFT;
        const string Comp = "MyObjectBuilder_Component/", Ice = "MyObjectBuilder_Ore/Ice", Uran = "MyObjectBuilder_Ingot/Uranium", Square = "SquareSimple",
            Hydro = "IconHydrogen", Volt = "IconEnergy", AmmoLow = "Malo amunicji";

        readonly int[] _scr = { ScrFlight, ScrFight, ScrEnergy, ScrGas, ScrRepair };   // in the order in which they are drawn
        readonly List<int> _draw = new List<int>();        // due: seat * 5 + place in _scr; ~n for the kit n
        bool _redraw = true;                               // all of them
        readonly HashSet<int> _shifted = new HashSet<int>();       // slow screens whose last drawing began with the empty sprite, numbers as in _draw
        readonly List<string> _titles = new List<string>();        // alarms for the title of LOT
        string _title = "";                                // all of them in one line
        bool _came;                                        // one of them is new
        readonly List<KeyValuePair<string, int>> _guns = new List<KeyValuePair<string, int>>();    // _ammo, the lowest first

        // The screen that is drawn now.
        IMyTextSurface _s;
        MySpriteDrawFrame _f;
        RectangleF _v;                                     // what is visible of it, under the title when it has one
        float _h;                                          // height of a row

        // second: s since the start, mine: the second of SlowSec in which a screen without a pilot has its turn.
        static bool Due(bool on, bool sits, bool all, long second, int mine) { return on && (sits || all || second % SlowSec == mine % SlowSec); }

        // After Panel, in the only run of the second in which _alarms is complete.
        void Plan()
        {
            _titles.Clear();
            _came = false;
            for (int i = 0; i < _alarms.Count; i++)
            {
                // Without the number: it changes with every shot, and an alarm that changes is drawn at once.
                string t = _alarms[i];
                if (t.StartsWith(AmmoLow)) t = AmmoLow;
                if (_titles.Contains(t)) continue;
                _titles.Add(t);
                _came |= !(", " + _title + ", ").Contains(", " + t + ", ");
            }
            string all = string.Join(", ", _titles);
            bool news = all != _title;
            _title = all;

            for (int pass = 0; pass < 2; pass++)           // pilots first, then empty seats; with other alarms every LOT is put in front of all
                for (int i = 0; i < _seats.Count; i++)
                {
                    var c = _seats[i];
                    if (!(c is IMyCockpit) || !Ok(c)) continue;
                    bool sits = c.IsUnderControl;
                    for (int k = 0; k < 5 && sits == (pass == 0); k++)
                        if (Due(CockpitScreens, sits, _redraw, _run / 6, 1 + i * 5 + k)) Later(i * 5 + k);
                    if (pass > 0 && news && CockpitScreens) { _draw.Remove(i * 5); _draw.Insert(0, i * 5); }
                }
            for (int i = 0; i < _kits.Count; i++)
                if (Due(KitScreen, false, _redraw, _run / 6, 0)) Later(~i);
            _redraw = false;
        }

        // One that still waits keeps its place: with two pilots all ten take their turn, in 2 s.
        void Later(int n) { if (!_draw.Contains(n)) _draw.Add(n); }

        void DrawTick()
        {
            for (int left = 2; left > 0 && _draw.Count > 0; left--)
            {
                Show(_draw[0]);
                _draw.RemoveAt(0);
            }
        }

        // Draws nothing when there is no such screen, or it is to be left alone.
        void Show(int n)
        {
            var b = n < 0 ? _kits[~n] : _seats[n / 5];
            int i = n < 0 ? 0 : _scr[n % 5];
            var p = b as IMyTextSurfaceProvider;
            if (p == null || !Ok(b) || i < 0 || i >= p.SurfaceCount) return;
            _s = p.GetSurface(i);
            Prepare(_s);
            _v = new RectangleF((_s.TextureSize - _s.SurfaceSize) / 2, _s.SurfaceSize);
            _f = _s.DrawFrame();
            bool sits = n >= 0 && _seats[n / 5].IsUnderControl;
            // The empty sprite, see ScanDraw: every other 5 s, on a slow screen every other time that it is drawn.
            if (sits ? _run / 30 % 2 == 1 : _shifted.Add(n) || !_shifted.Remove(n)) _f.Add(new MySprite());
            switch (n < 0 ? 5 : n % 5)
            {
                case 0: HudFlight(sits); break;
                case 1: HudFight(); break;
                case 2: HudEnergy(); break;
                case 3: HudGas(); break;
                case 4: HudRepair(); break;
                default: HudKit(); break;
            }
            _f.Dispose();
        }

        void HudFlight(bool sits)
        {
            // All alarms when one has just come and for an empty seat (that screen stays as it is for a while), otherwise in turn, 2 s each.
            bool al = _titles.Count > 0;
            Frame(!al ? "LOT" : _came || !sits ? _title : _titles[(int)(_time / 2) % _titles.Count], al ? CRed : CCyan, 5);
            Line(0, "", "predkosc", CWhite, _pit == null ? "-" : _speed.ToString("0.0") + " m/s");
            Line(1, "", "hamowanie", _stopM < 0 ? CRed : CGreen, _pit == null ? "-" : _stopM < 0 ? "NIEMOZLIWE" : Num(_stopM) + " m  " + Num(_stopS) + " s");
            bool heavy = _alarms.Contains("ZA CIEZKI"), fall = _pit != null && _g >= LevelMinG * 9.81;
            Line(2, "", "przechyl", heavy ? CRed : !fall || _tiltMax <= 0 ? CGray : _tilt > _tiltMax ? CYellow : CGreen, heavy ? "ZA CIEZKI" : !fall ? "brak grawitacji"
                : Deg(_tilt) + " / " + (_tiltMax > 0 ? Deg(_tiltMax) : "?") + " st.");
            OnOff(3, "", "tlumiki", _pit != null && _pit.DampenersOverride);
            // Gray: switched on, but there is nothing to do now (no gravity, in port, on the ground...).
            Line(4, "", "poziomowanie", !_levelOn ? CYellow : _levelOff.Length > 0 ? CGray : CGreen, _levelOn ? "wl" : "WYL");
        }

        void HudEnergy()
        {
            Frame("ENERGIA", CGreen, 4);
            Line(0, Volt, "", Level(_batPct, EngOnPct), Pct(_batPct), _batPct);
            OnOff(1, Comp + "Reactor", "reaktory", _reactOn);
            Line(2, Uran, "uran", _uran > 0 ? CWhite : CRed, Some(_uran));
            Line(3, Hydro, "silnik H2", EngColor(), EngText());
        }

        string EngText() { return _engNone ? "NIEDOSTEPNY" : _engOn ? "PRACUJE" : "wyl"; }
        Color EngColor() { return _engNone ? CRed : _engOn ? CYellow : CGray; }

        void HudFight()
        {
            string aim = LockText(_brief);
            Frame(_state == 0 ? "UCIECZKA" : "WALKA: " + (_state == 1 ? "TRAFIENIE" : _state == 2 ? "WROG" : "spokoj"), _state < 2 ? CRed : _state == 2 ? CYellow : CGreen, aim != "" ? 6 : 5);
            var c = Nearest();
            Line(0, "", "wrog", c != null ? CRed : CGray, (c != null ? Num(Far(c)) + " m" : "brak") + ", kontakty " + _contacts.Count);
            _guns.Clear();
            _guns.AddRange(_ammo);
            _guns.Sort((x, y) => x.Value.CompareTo(y.Value));
            float w = _v.Width / Math.Max(1, _guns.Count), ic = Math.Min(_h, w * 0.8f);
            for (int i = 0; i < _guns.Count; i++)
            {
                float x = _v.X + w * (i + 0.5f);
                Pic("MyObjectBuilder_AmmoMagazine/" + _guns[i].Key, x, _v.Y + _h * 1.55f, ic, ic, CWhite);
                Txt(_guns[i].Value.ToString(), x, _v.Y + _h * 2.5f, w * 0.9f, _h * 0.75f, _ammoLow.Contains(_guns[i].Key) ? CRed : Level(_guns[i].Value, LowAmmo));
            }
            Line(3, "", "ucieczka", _flee == "LECI" ? CRed : _flee.StartsWith("nie") ? CYellow : CGreen, _flee.StartsWith("czeka") ? "uzbrojona" : _flee);
            OnOff(4, "", "drony", _callOn);
            if (aim != "") Txt(aim, _v.Center.X, _v.Y + _h * 5.5f, _v.Width * 0.94f, _h * 0.68f, CCyan);
        }

        void HudGas()
        {
            Tile(0, Hydro, Level(_h2, LowH2), Pct(_h2), _h2);
            Tile(1, "IconOxygen", OxyColor(), Pct(_o2), _o2);
            Tile(2, Ice, IceColor(), Some(_ice));
            Runs(3, Ice + ">" + Hydro, _genOn);
            Tile(4, Hydro + ">" + Volt, EngColor(), EngText());
            Tile(5, Uran, _uran > 0 ? CWhite : CRed, Some(_uran));
        }

        Color OxyColor() { return _o2None ? CRed : _o2Low ? CYellow : CGreen; }
        Color IceColor() { return _ice >= 1 ? CWhite : _o2Low ? CRed : CYellow; }

        void HudRepair()
        {
            Faults(0, "Danger", _hurt, CYellow);
            Faults(1, "Cross", _lost, CRed);
            Faults(2, "Construction", _missing, CYellow);
            Runs(3, "MyObjectBuilder_PhysicalGunObject/WelderItem", AnyOn(_welders));
            // The first part that lacks, by its picture.
            Part lack = null;
            for (int i = 0; i < _parts.Count && lack == null; i++) if (_parts[i].Lack > 0) lack = _parts[i];
            bool known = StockControl && _counted, bad = lack != null || _stockBad.Length > 0;
            Tile(4, Comp + (lack != null ? lack.Name : "SteelPlate"), !known ? CGray : bad ? CYellow : CGreen,
                !StockControl ? "wyl" : !known ? "-" : lack != null ? "-" + lack.Lack : bad ? "LISTA?" : "ok");
            bool need = RepairAsk && _hurt + _lost + _fxGone > 0, comes = _fxWho != 0;
            Tile(5, Comp + "RadioCommunication", comes ? CCyan : need ? CYellow : CGray, comes ? (_time - _fxWorkT < 10 ? "spawa" : "leci")
                : !need ? "-" : _repairNo.Length > 0 ? _repairNo : _nhWant ? "wzywa" : "czeka");
        }

        // A number of blocks that should be 0, -1: not known.
        void Faults(int n, string icon, int many, Color bad) { Tile(n, icon, many < 0 ? CGray : many > 0 ? bad : CGreen, many < 0 ? "-" : many.ToString()); }
        void Runs(int n, string icon, bool on) { Tile(n, icon, on ? CGreen : CGray, on ? "wl" : "wyl"); }

        // Survival kit: supplies to read while standing at it.
        void HudKit()
        {
            float x = _v.Center.X, y = _v.Y, w = _v.Width, h = _v.Height;
            Txt("ZAPASY STATKU", x, y + h * 0.065f, w * 0.93f, h * 0.075f, CWhite);
            Pic(Square, x, y + h * 0.13f, w * 0.92f, 2, ScanGrid);
            Pic(Square, x, y + h * 0.55f, w * 0.92f, 2, ScanGrid);
            Pic(Square, x, y + h * 0.56f, 2, h * 0.8f, ScanGrid);
            KitCell(0, "H2", " / WODOR", _h2St, Pct(_h2), Litres(_h2L), Level(_h2, LowH2));
            KitCell(1, "O2", " / TLEN", _o2St, Pct(_o2), Litres(_o2L), OxyColor());
            KitCell(2, "PRAD", " / BATERIE", _batSt, Pct(_batPct), _batMWh.ToString("0.00") + " MWh", Level(_batPct, EngOnPct));
            KitCell(3, "LOD", "", 0, Some(_ice), "generator " + (_genOn ? "wl" : "wyl"), IceColor());
        }

        // Cell n of 2 x 2: name (or what is wrong with the blocks), big value, note.
        void KitCell(int n, string name, string more, int state, string value, string note, Color c)
        {
            float x = _v.X + _v.Width * (n % 2 == 0 ? 0.26f : 0.74f), h = _v.Height, y = _v.Y + h * (n < 2 ? 0.2f : 0.62f), w = _v.Width * 0.43f;
            if (state > 0 && c != CRed) c = CYellow;
            if (value == "-") { c = CGray; note = "brak"; }        // no tank or battery that could be measured
            Txt(name + (state == 2 ? " / NIE DZIALA" : state == 1 ? " / STOCKPILE" : more), x, y, w, h * 0.068f, state > 0 ? CYellow : CWhite);
            Txt(value, x, y + h * 0.13f, w, h * 0.18f, c);
            Txt(note, x, y + h * 0.265f, w, h * 0.073f, CGray);
        }

        // Tile n of 6, for the small screens: 3 in a row. ratio >= 0 fills it like a tank. icon "a>b": a is made into b.
        void Tile(int n, string icon, Color c, string text, double ratio = -1)
        {
            float w = _v.Width / 3, h = _v.Height / 2, x = _v.X + w * (n % 3 + 0.5f), y = _v.Y + h * (n / 3), iw = w * 0.95f, ih = h * 0.95f;
            float ic = Math.Min(h * 0.48f, w * 0.6f), cy = y + h * 0.31f, fill = (float)MathHelper.Clamp(ratio, 0, 1) * ih;
            Pic(Square, x, y + h / 2, iw, ih, CBarBg);
            if (fill > 0.5f) Pic(Square, x, y + h / 2 + (ih - fill) / 2, iw, fill, new Color(c.R / 3, c.G / 3, c.B / 3));
            int to = icon.IndexOf('>');
            if (to < 0) Pic(icon, x, cy, ic, ic, CWhite);
            else
            {
                Pic(icon.Substring(0, to), x - ic * 0.42f, cy, ic * 0.7f, ic * 0.7f, CWhite);
                Pic("Triangle", x + ic * 0.02f, cy, ic * 0.24f, ic * 0.2f, c, Math.PI / 2);
                Pic(icon.Substring(to + 1), x + ic * 0.45f, cy, ic * 0.66f, ic * 0.66f, CWhite);
            }
            Txt(text, x, y + h * 0.75f, iw * 0.94f, h * 0.42f, c);
        }

        // Coloured title strip, below it room for that many rows.
        void Frame(string title, Color bg, int rows)
        {
            float hh = _v.Height * 0.18f;
            Pic(Square, _v.Center.X, _v.Y + hh / 2, _v.Width * 0.98f, hh * 0.9f, bg);
            Txt(title, _v.X + _v.Width * 0.04f, _v.Y + hh / 2, _v.Width * 0.92f, hh * 0.8f, Color.Black, AtLeft);
            _v = new RectangleF(_v.X, _v.Y + hh, _v.Width, _v.Height - hh);
            _h = _v.Height / rows;
        }

        // Icon and / or label | bar | value. ratio < 0: no bar.
        void Line(int row, string icon, string label, Color c, string text, double ratio = -1)
        {
            float cy = _v.Y + _h * (row + 0.5f), pad = _v.Width * 0.03f, x = _v.X + pad, ic = Math.Min(_h * 0.75f, _v.Width * 0.16f), end = _v.Right - pad;
            if (icon.Length > 0) { Pic(icon, x + ic / 2, cy, ic, ic, CWhite); x += ic + pad; }
            if (label.Length > 0) x += Txt(label, x, cy, _v.Width * 0.33f, _h * 0.5f, CGray, AtLeft) + pad;
            float vw = ratio >= 0 ? _v.Width * 0.32f : end - x, bw = end - vw - pad - x;
            Txt(text, end, cy, vw, _h * 0.68f, c, TextAlignment.RIGHT);
            if (ratio < 0) return;
            Pic(Square, x + bw / 2, cy, bw, _h * 0.42f, CBarBg);
            float fill = (float)MathHelper.Clamp(ratio, 0, 1) * bw;
            if (fill > 0.5f) Pic(Square, x + fill / 2, cy, fill, _h * 0.42f, c);
        }

        void OnOff(int row, string icon, string label, bool on) { Line(row, icon, label, on ? CGreen : CYellow, on ? "wl" : "WYL"); }

        // Text fitted into maxW x maxH, its middle at the height cy; returns its width.
        float Txt(string t, float x, float cy, float maxW, float maxH, Color c, TextAlignment a = TextAlignment.CENTER)
        {
            _sb.Clear().Append(t);
            Vector2 one = _s.MeasureStringInPixels(_sb, "White", 1);
            if (one.X <= 0) return 0;
            float sc = Math.Min(maxW / one.X, maxH / one.Y);
            _f.Add(new MySprite(SpriteType.TEXT, t, new Vector2(x, cy - one.Y * sc / 2), null, c, "White", a, sc));
            return one.X * sc;
        }

        void Pic(string sprite, float x, float y, float w, float h, Color c, double rot = 0) { Box(_f, sprite, new Vector2(x, y), w, h, c, rot); }

        // Red under the alarm, yellow under twice as much.
        static Color Level(double r, double alarm) { return r < alarm ? CRed : r < alarm * 2 ? CYellow : CGreen; }
        static string Dot(double x) { return x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
        static string Num(double x) { return x.ToString("0"); }
        static string Deg(double rad) { return Num(MathHelper.ToDegrees(rad)); }
        static string Pct(double r) { return r < 0 ? "-" : (r * 100).ToString("0") + "%"; }
        static string Some(double kg) { return kg <= 0 ? "brak" : kg >= 1000 ? (kg / 1000).ToString("0.0") + " t" : Num(kg) + " kg"; }
        static string Litres(double l) { return (l / 1000).ToString("0") + " kL"; }

        // Closes every open door now and then: no timer for each.
        void DoorTick()
        {
            if (DoorSec <= 0 || _time < _doorT) return;
            _doorT = _time + DoorSec;
            for (int i = 0; i < _doors.Count; i++)
                if (Ok(_doors[i]) && _doors[i].OpenRatio > 0) _doors[i].CloseDoor();
        }

        //Copy to here
    }
}
