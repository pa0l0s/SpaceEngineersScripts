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
        // FiteBriteDrone: a large ship that lives in a port of the base and defends her by itself.
        // In the port its AI Offensive block watches for enemies. When one shows up the ship leaves, the AI blocks fight
        // from a distance, and this script brings it home and docks it by radio.
        // When it cannot come back (no power, no gyro, no thrust one way) it blows its warhead, never beside the base.
        // It does all that whoever sits in it. The command stop hands it to the pilot at once, and the script only helps him; auto, atak and wroc take it back,
        // and so does PilotGoneSec after he has left the seat. The warhead alone asks for people: with anybody aboard, or seen by the sensor, it is never armed.
        // With modules: she calls the welder drone when she is damaged and stands still, and keeps a laser link to the base, with the radio short meanwhile.
        // While somebody is seated the screens of the cockpit show flight, power, gas and repairs with icons.
        // The scanner shows on the transparent LCD who is around, for whoever is seated; the base hears of every enemy it sees.
        // In the port it takes uranium, ice and spare magazines from the containers of the base, up to the amounts in the Custom Data of the blocks they go into; magazines she has not got it orders from her assembler.
        // Commands: atak, wroc (dock), stop, auto, odswiez (looks for new blocks), laser (gives the laser link back, and again: takes it), skaner (the picture off, on).
        // =====================================================================

        // ------- CONFIG -------
        static readonly bool AutoLaunch = true;      // leaves the port by itself when its AI Offensive block sees an enemy
        const double LaunchSec = 3;                  // s the enemy has to be seen before it leaves
        const double ConsentSec = 10;                // s it waits for the consent of the base before it leaves without it
        const double CalmSec = 45;                   // s without an enemy until it goes home
        const double AttackSec = 180;                // the same after the command atak, when no enemy was seen yet
        const float FightMin = 1700, FightMax = 1900; // m, the range the AI keeps to the enemy. The API does not give the range of the artillery
        const double LeashM = 3000;                  // m from the base at most. Works only while the base is heard: her antenna has to reach that far
        const double HitSec = 60;                    // s after the drone was damaged in which it leaves the port for an enemy without a full battery
        const double ReadyCharge = 0.60;             // battery level needed to leave the port
        const double HomeCharge = 0.30;              // battery level that sends it home
        const double DoomCharge = 0.05;              // battery level at which it cannot come back any more, when no reactor gives power and no hydrogen engine works
        const double EngOnPct = 0.20, EngOffPct = 0.40; // battery levels between which the hydrogen engine is started (below, when the reactors do not
                                                     // cover the draw) and stopped (above)
        const double H2Fill = 0.90;                  // the generator runs while the hydrogen tank is below this and there is ice;
                                                     // in the port also without, so that it draws ice through the connector
        const double IceMin = 1;                     // kg of ice aboard that counts as "there is ice": the game may leave a grain in an inventory
        static readonly bool SelfDestruct = true;    // blows the warhead when no gyroscope or no power is left. With no thrust to one side it waits for rescue, whatever is set here
        const double SafeM = 200;                    // m from the hull of the base: nearer the warhead never goes off. Nor when the drone
                                                     // has never heard the base; the longer she is silent, the farther it has to be
        const float BoomSec = 5;                     // s of countdown, shown on the HUD of whoever looks at the drone
        const double PilotGoneSec = 180;             // s after the pilot has left the seat until stop is over and it is a drone again. A stop given with nobody seated holds until somebody has sat there
        static readonly bool SensorSetup = true;     // sets the sensor, which holds the warhead back: people, at its full range. false = as you set it. "Ignore" in the name: that sensor is neither set nor asked
        static readonly bool RadarNeedsMove = false; // true when the AI Offensive block finds nothing in the port with the AI Flight block off
        static readonly bool NameBlocks = true;      // puts a short name of the drone in front of the name of every block
        const string NamePrefix = "";                // that short name; "" = capitals and digits of the name of the grid
        static readonly float BeaconRange = 1500;    // m, 0 = beacon off. Everybody in this range sees the ship, enemies too
        const double Cruise = 100;                   // m/s on the way home, relative to the base; it slows by itself for the braking distance
        const double TurnSec = 15;                   // s of flight before the place in front of the port at which it turns from nose first to connector first. Half a turn
                                                     // takes about 6 s; the API does not give the strength of the gyros
        const double CorridorSpeed = 4;              // m/s in front of the port
        const double TouchSpeed = 0.2;               // m/s at contact; the real speed runs up to 0.06 over it where the magnet of the port begins
        const double Clearance = 10;                 // m between the sphere around the base and the hull of the ship, however it is turned
        const double PastFace = 1.5;                 // m behind the face of the port it goes on, slowly, looking for the magnet of the port; contact stops it earlier
        const string BaseKey = "Baza";               // the line of Custom Data where the drone keeps the place of the base: Baza=x;y;z;radius. Written
                                                     // whenever the base answers from a new place; you may write it yourself (metres, the centre of the base)
        static readonly bool Stealth = true;         // while the laser link to the base is up the radio is short: messages go over the laser, and nobody finds the ship by her antennas
        const float RadioRange = 3500;               // m, the radio antennas without a laser link. More than LeashM: the base has to hear the ship at the edge of her leash.
                                                     // "Ignore" in the name: that antenna is left alone
        const float QuietRange = 200;                // m, the radio antennas while the laser link is up. The API gives no lowest value
        const double QuietAfter = 3;                 // s of unbroken link before the radio goes short; a broken link brings it back at once
        const double QuietGiveUp = 10;               // s without an answer it needs, of the port or of a welder drone: then the laser does not carry it, and the radio is back until that is over
        static readonly bool StatusLights = true;    // interior lights show the state: red blinking = fight, after stop: an enemy is seen; orange blinking = broken or doomed,
                                                     // yellow blinking = warning (charging, no ammunition, waits), blue = the welder drone comes or works,
                                                     // white = after stop, all calm, green = fine (blinking slowly in flight). false = the script leaves the lights alone. "Ignore" in the name: not that light
        static readonly bool CockpitScreens = true;  // pictures on the screens of the cockpit, while somebody is seated. "Ignore" in the name of the cockpit: they are left alone
        const int ScrFlight = 0, ScrEnergy = 1, ScrGas = 2; // which screen of the cockpit shows what, -1 = none. LargeBlockCockpitSeat: 0 top centre, 1 top left,
                                                     // 2 top right, 3 keyboard, 4 bottom left, 5 bottom right
        const double LowGas = 0.25, LowUran = 1;     // hydrogen and oxygen (share of the tanks) and kg of uranium: red on the screens below this, yellow below twice as much
        const int LowShots = 5;                      // the same for the rounds of the big guns. The battery goes by HomeCharge
        const double UranDefault = 20;               // uranium ingots in every reactor, ice in every O2/H2 generator, spare magazines of every kind the guns take: what the script writes
        const double IceDefault = 500;               // into the Custom Data of the block (Uran=20, Lod=500, Zapas LargeCalibreAmmo=20) where such a line is missing. The lines count,
        const double AmmoDefault = 20;               // not these numbers: in the port the ship takes up to so much from the containers of the base. 0 = it takes none
        const string AmmoTag = "[Ammo]";             // in the name of the container for the spare magazines. None has it: the one nearest to the middle of the ship, and it gets it (NameBlocks)
        const double SupplySec = 10;                 // s until it asks again for what the base did not have, and reads the lines again
        const int MaxTries = 5;                      // failed approaches before it gives up and waits beside the base
        const double MaxPush = 0.9;                  // share of the thrust it uses
        const double AttitudeSign = -1;              // SE gyro override polarity; 1 if the drone turns away
        // ----------------------

        enum St { Idle, Docked, Leave, Fight, Home, Dock, Doomed }
        static readonly string[] Names = { "STOI", "W PORCIE", "ODLATUJE", "WALCZY", "WRACA", "DOKUJE", "AUTODESTRUKCJA" };
        const double Kick = 0.3;               // m/s2, enough to get a standing drone moving
        const double Tau = 0.8, LaneTau = 0.4; // s, how fast a velocity error is worked off; the same close to the port
        const string Calm = "spokoj", Order = "rozkaz", Fresh = "Bloki odswiezone", LaserGone = "Laser zwolniony", LaserBack = "Laser wlaczony", Fetch = ", zabierz mnie";
        const float Grip = 0.001f;             // the smallest override, see Drive

        St _st = St.Idle;
        double _time, _dt, _stT, _slowT = -9, _thrT, _flyT, _tau = Tau, _kickT;
        string _why = "", _homeWhy = "", _panel = "", _hurtTxt = "", _dbg = "";
        readonly List<IMyTerminalBlock> _all = new List<IMyTerminalBlock>(), _tmp = new List<IMyTerminalBlock>();     // _tmp: the blocks of this ship; the modules read it too
        readonly List<IMyThrust> _thr = new List<IMyThrust>();     // what it flies with
        readonly List<IMyThrust> _h2Thr = new List<IMyThrust>();   // hydrogen: never counted on, it burns what the engine needs
        readonly List<IMyGyro> _gyros = new List<IMyGyro>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyRadioAntenna> _ants = new List<IMyRadioAntenna>();
        readonly List<IMyBeacon> _beacons = new List<IMyBeacon>();
        readonly List<IMyReactor> _reacs = new List<IMyReactor>();
        readonly List<IMyPowerProducer> _engs = new List<IMyPowerProducer>();   // hydrogen engines, without "Ignore"
        readonly List<IMyPowerProducer> _engAll = new List<IMyPowerProducer>(); // all of them: one that works is power, whoever switched it on
        readonly List<IMyGasGenerator> _gens = new List<IMyGasGenerator>();     // without "Ignore"
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<IMyInteriorLight> _lights = new List<IMyInteriorLight>();
        static readonly Color[] Moods = { new Color(50, 220, 90), new Color(60, 160, 255), new Color(255, 200, 30), new Color(255, 110, 0), new Color(255, 30, 20), Color.White };
        readonly List<IMyWarhead> _heads = new List<IMyWarhead>();
        readonly List<IMyUserControllableGun> _guns = new List<IMyUserControllableGun>();
        readonly List<bool> _big = new List<bool>();      // of each gun: it decides whether the ship can fight
        readonly List<IMyOffensiveCombatBlock> _offs = new List<IMyOffensiveCombatBlock>();
        readonly List<IMyFlightMovementBlock> _moves = new List<IMyFlightMovementBlock>();
        readonly List<IMyShipController> _seats = new List<IMyShipController>();       // cockpits, seats and the Remote Control
        readonly List<IMyCryoChamber> _cryos = new List<IMyCryoChamber>();
        readonly List<long> _ids = new List<long>();
        readonly List<MyItemType> _types = new List<MyItemType>();
        readonly List<HashSet<string>> _shells = new List<HashSet<string>>();   // of each gun: the ammunition it takes; empty = the game did not say
        readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
        readonly List<int> _side6 = new List<int>();       // of each thruster: which way it pushes
        readonly List<float> _set = new List<float>();     // of each thruster: the override it has
        readonly Vector3D[] _dir = new Vector3D[6];
        readonly double[] _force = new double[6], _push = new double[6];
        readonly StringBuilder _sb = new StringBuilder();
        IMyRemoteControl _rc;
        IMyShipController _pit;                // the cockpit; without one, or while it is broken, the Remote Control. The modules measure the ship by it
        IMyShipController _cab;                // the cockpit itself, null = the ship has none
        readonly List<IMyShipConnector> _cons = new List<IMyShipConnector>();     // all of them, for the modules; _con is the one it docks with
        IMyShipConnector _con;
        IMyTextSurface _scr;
        Vector3D _p, _v, _n, _g, _wish, _ball, _ballV, _upLocal = Vector3D.Up, _seatUp = Vector3D.Up;
        double _mass = 1000, _massT, _acc, _charge, _ballR, _hull, _face = 1.25, _foeT = -1, _calmT, _cantT = -1, _wantT, _magT = -1, _missT, _stallT, _ballT, _offT, _bestD = 1e9;
        float _gx = float.NaN, _gy, _gz;
        int _gyroOk, _thrOk, _thrAtStart, _gyroAtStart, _hurt, _ammo, _shots, _tries;       // _shots: the part of _ammo that the big guns take
        long _seatPort;
        bool _weak, _foe, _wantOut, _ballKnown, _back, _lined, _was, _nearPort;
        readonly List<Vector3I> _cells = new List<Vector3I>();     // the blocks of the drone's grid, for the damage
        double _hitT = -1e9;       // when the drone was last damaged
        bool _rush;        // leaves the port under fire: with the battery it has
        float _hp = -1;    // what the blocks of the drone had left a second ago
        double _h2 = -1, _o2 = -1;       // mean fill 0..1 of the working hydrogen and oxygen tanks, -1 = no such tank
        double _ice, _uran;              // kg in all inventories of the ship
        bool _engOn, _engDead;           // the script wants the hydrogen engine; it wants one, and none can run or no fuel is left for it (for the panel and the lights)
        bool _engRun;                    // one works. It has fuel of its own, for minutes after the tanks are empty
        bool _sensOk;                    // a sensor that works, looked at once a second
        bool _reacOn, _reacUp;           // a reactor gives power; one could
        double _engT;                    // when a dead engine may be switched again
        bool _engSeen;                   // the engines have been looked at once since the script started
        bool _hold;        // manual: after stop the pilot flies and the script only helps him. Until auto, atak, wroc, or PilotGoneSec after he left
        bool _had;         // somebody has been seated since the stop
        bool _sits;        // somebody is seated, looked at once a second
        bool _manned;      // somebody was aboard or seen since it last stood in a port empty: he may be aboard still where nothing sees him, so no warhead
        string _cantWhy;   // what _cantT counts for
        double _sitT;      // when somebody was last seated, in manual
        bool _ordered;     // this fight was ordered by atak: it looks for an enemy longer
        bool _tail;        // on the way home it has begun to turn the connector to the port
        int _leash;        // in a fight: 0 = not decided yet, 1 = begun beyond the leash, 2 = the leash holds

        public Program()
        {
            // The queue of messages to this block is one for all: DockRadioTick reads it and asks Net.cs first.
            // HelpHear is not added here: Service.cs does it, and twice would answer the drone twice.
            _dpOther = NetHear;
            _netOn += LaserHear;
            _gsQuiet = true;                   // the range of the antennas is set by Radio() alone, with Stealth and without
            Find();
            // Nothing saved by this block, in flight: nobody knows who is aboard.
            _manned = !Attached;
            St saved = Load();
            ReadBase();
            Setup();
            Cells();
            DockRadioStart(_con, false);       // the antennas are the business of Radio()
            Measure();
            // Pasted from a blueprint or let go by hand it does not fly off by itself.
            Enter(Attached ? St.Docked : saved == St.Fight ? St.Fight : saved == St.Idle || saved == St.Docked ? St.Idle : St.Home);
            if (_st == St.Home) _homeWhy = Order;
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
        }

        // The state, what the radio of the port knows, the port it has stood in and how it was turned there, manual (1), _had (2), _manned (4) and the laser off by command (8), the place of the base, who holds the other end of the laser.
        // The id at the end: a ship pasted from a blueprint is another one.
        public void Save()
        {
            Vector3D b = BallNow();
            Storage = (int)_st + "|" + DockRadioSave() + "|" + _seatPort + "|" + Math.Round(_seatUp.X * 1e4) + "|" + Math.Round(_seatUp.Y * 1e4) + "|" + Math.Round(_seatUp.Z * 1e4) + "|" + ((_hold ? 1 : 0) + (_had ? 2 : 0) + (_manned ? 4 : 0) + (_laserOff ? 8 : 0))
                + "|" + (_ballKnown ? Math.Round(b.X) + "|" + Math.Round(b.Y) + "|" + Math.Round(b.Z) + "|" + Math.Round(_ballR) : "|||") + "|" + _llPeer + "@" + Me.EntityId;
        }

        Vector3D _noted;       // the place of the base as it stands in Custom Data
        bool _notedOk;
        double _noteT;

        // Custom Data knows the base: newer than Storage, which the game writes only when it saves.
        void ReadBase()
        {
            foreach (var line in Me.CustomData.Split('\n'))
            {
                var t = line.Trim();
                if (!t.StartsWith(BaseKey + "=")) continue;
                var f = t.Substring(BaseKey.Length + 1).Split(';');
                double x, y, z, r = 0;
                // A line that cannot be read: the next one may. Numbers with a point, whatever the language of the server.
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var any = System.Globalization.NumberStyles.Float;
                if (f.Length < 3 || !double.TryParse(f[0], any, inv, out x) || !double.TryParse(f[1], any, inv, out y) || !double.TryParse(f[2], any, inv, out z)) continue;
                if (f.Length > 3) double.TryParse(f[3], any, inv, out r);
                _noted = new Vector3D(x, y, z); _notedOk = true;
                _ball = _noted; _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
                if (r > 0) _ballR = r; else if (_ballR <= 0) _ballR = 100;
                return;
            }
        }

        // The base answered: her place into Custom Data, when it is new by 200 m and not more often than every 30 s.
        void NoteBase()
        {
            if (_time < _noteT || _notedOk && Vector3D.DistanceSquared(_ball, _noted) < 200 * 200) return;
            _noteT = _time + 30; _noted = _ball; _notedOk = true;
            string mine = BaseKey + "=" + Math.Round(_ball.X).ToString("0") + ";" + Math.Round(_ball.Y).ToString("0") + ";" + Math.Round(_ball.Z).ToString("0") + ";" + Math.Round(_ballR).ToString("0");
            var lines = new List<string>(Me.CustomData.Split('\n'));
            bool put = false;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].Trim().StartsWith(BaseKey + "=")) { lines[i] = mine; put = true; break; }
            if (!put) { if (lines.Count == 1 && lines[0].Trim().Length == 0) lines[0] = mine; else lines.Add(mine); }
            Me.CustomData = string.Join("\n", lines);
        }

        St Load()
        {
            var s = (Storage ?? "").Split('@');
            long id; int st; double x, y, z;
            if (s.Length != 2 || !long.TryParse(s[1], out id) || id != Me.EntityId) return St.Idle;
            var f = s[0].Split('|');
            if (f.Length < 11 || f.Length > 12 || !int.TryParse(f[0], out st) || st < 0 || st > (int)St.Doomed) return St.Idle;
            DockRadioLoad(f[1]);
            // Compiled anew in the port, maybe before the base heard that the link is free: told again.
            if (Attached && f.Length > 11) long.TryParse(f[11], out _llPeer);
            if (long.TryParse(f[2], out _seatPort) && double.TryParse(f[3], out x) && double.TryParse(f[4], out y) && double.TryParse(f[5], out z) && x * x + y * y + z * z > 1)
                _seatUp = Vector3D.Normalize(new Vector3D(x, y, z));
            else _seatPort = 0;
            int bits;
            int.TryParse(f[6], out bits);
            _hold = (bits & 1) != 0;
            _had = (bits & 2) != 0;            // PilotGoneSec counts from here
            _manned = (bits & 4) != 0;
            _laserOff = (bits & 8) != 0;
            if (double.TryParse(f[7], out x) && double.TryParse(f[8], out y) && double.TryParse(f[9], out z) && double.TryParse(f[10], out _ballR))
            {
                // Where the base was: enough to fly back into her radio range. Old, so the warhead does not go by it.
                _ball = new Vector3D(x, y, z); _ballV = Vector3D.Zero; _ballT = -1e9; _ballKnown = true;
            }
            return (St)st;
        }

        // ---------- blocks ----------

        void Find()
        {
            _tmp.Clear(); _cons.Clear(); _thr.Clear(); _gyros.Clear(); _bats.Clear(); _ants.Clear(); _beacons.Clear(); _heads.Clear(); _guns.Clear(); _offs.Clear(); _moves.Clear(); _lights.Clear(); _h2Thr.Clear(); _big.Clear();
            _reacs.Clear(); _engs.Clear(); _engAll.Clear(); _gens.Clear(); _tanks.Clear();
            _seats.Clear(); _cryos.Clear(); ScanClear();
            _rc = null; _pit = null; _con = null; _thrT = 0;
            GridTerminalSystem.GetBlocks(_all);
            double kg = 0;
            for (int i = 0; i < _all.Count; i++)
            {
                var b = _all[i];
                if (!b.IsSameConstructAs(Me)) continue;      // skips the base behind the connector
                _tmp.Add(b); kg += b.Mass;
                // A cryo chamber is a cockpit for the game, but who lies in it is absent.
                if (b is IMyCryoChamber) _cryos.Add((IMyCryoChamber)b);
                else if (b is IMyShipController) _seats.Add((IMyShipController)b);
                ScanTake(b);
                if (_scan == null && b is IMyTextPanel && b.CustomName.Contains(ScanTag) && !b.CustomName.Contains(IgnoreTag)) _scan = (IMyTextPanel)b;
                if (b is IMyThrust) (b.BlockDefinition.SubtypeId.Contains("Hydrogen") ? _h2Thr : _thr).Add((IMyThrust)b);
                else if (b is IMyGyro) _gyros.Add((IMyGyro)b);
                else if (b is IMyBatteryBlock) _bats.Add((IMyBatteryBlock)b);
                else if (b is IMyReactor) _reacs.Add((IMyReactor)b);
                else if (b is IMyPowerProducer) { if (b.BlockDefinition.TypeIdString.Contains("HydrogenEngine")) { _engAll.Add((IMyPowerProducer)b); if (!b.CustomName.Contains(IgnoreTag)) _engs.Add((IMyPowerProducer)b); } }
                else if (b is IMyGasGenerator) { if (!b.CustomName.Contains(IgnoreTag)) _gens.Add((IMyGasGenerator)b); }
                else if (b is IMyGasTank) _tanks.Add((IMyGasTank)b);
                else if (b is IMyRadioAntenna) { if (!b.CustomName.Contains(IgnoreTag)) _ants.Add((IMyRadioAntenna)b); }
                else if (b is IMyBeacon) _beacons.Add((IMyBeacon)b);
                else if (b is IMyInteriorLight) { if (!b.CustomName.Contains(IgnoreTag)) _lights.Add((IMyInteriorLight)b); }
                else if (b is IMyWarhead) _heads.Add((IMyWarhead)b);
                else if (b is IMyUserControllableGun) { if (!b.CustomName.Contains(IgnoreTag)) _guns.Add((IMyUserControllableGun)b); }
                else if (b is IMyOffensiveCombatBlock) _offs.Add((IMyOffensiveCombatBlock)b);
                else if (b is IMyFlightMovementBlock) _moves.Add((IMyFlightMovementBlock)b);
                else if (b is IMyRemoteControl) _rc = (IMyRemoteControl)b;
                else if (b is IMyCockpit) { if (_pit == null && ((IMyCockpit)b).CanControlShip) _pit = (IMyCockpit)b; }
                else if (b is IMyShipConnector) { _con = (IMyShipConnector)b; _cons.Add(_con); }
            }
            _cab = _pit;
            if (_pit == null) _pit = _rc;
            _huds.Clear();
            var p = _cab as IMyTextSurfaceProvider;
            for (int k = 0; CockpitScreens && p != null && !_cab.CustomName.Contains(IgnoreTag) && k < 3; k++)
                if (_hudNo[k] >= 0 && _hudNo[k] < p.SurfaceCount) _huds.Add(new KeyValuePair<int, IMyTextSurface>(k, p.GetSurface(_hudNo[k])));
            LaserSetup(_tmp);
            _all.Clear();
            // Until it is weighed in flight: the blocks with a terminal, and a guess for the armour.
            _mass = Math.Max(100, kg * 1.2);
            _thrAtStart = _thr.Count; _gyroAtStart = _gyros.Count;
            if (_con != null)
            {
                _face = _con.CubeGrid.GridSize * (_con.Max - _con.Min + 1).AbsMax() / 2.0;
            }
            _shells.Clear();
            for (int i = 0; i < _guns.Count; i++)
            {
                var set = new HashSet<string>();
                _types.Clear(); _guns[i].GetInventory().GetAcceptedItems(_types);
                for (int k = 0; k < _types.Count; k++) set.Add(_types[k].SubtypeId);
                _shells.Add(set);
                // Artillery and assault cannons fight at the range the AI keeps; the small ones only guard. A ship with nothing but small ones goes by those.
                _big.Add(!(_guns[i] is IMyLargeGatlingTurret || _guns[i] is IMyLargeInteriorTurret || _guns[i] is IMySmallGatlingGun));
            }
            if (!_big.Contains(true)) for (int i = 0; i < _big.Count; i++) _big[i] = true;
        }

        // Runs on every start and recompile: names the blocks and sets them up, whatever the blueprint or the player left in them.
        // start = false: only new blocks are looked for, and somebody may be flying with his lights on and a course set.
        void Setup(bool start = true)
        {
            string pre = NamePrefix.Length > 0 ? NamePrefix : Short(Me.CubeGrid.CustomName);
            // The grid has another name now: the old prefix goes. Which one it was stands before the name of this block.
            string old = Me.CustomName.Split('.')[0];
            if (Short(old) != old || old == Me.CustomName) old = "";
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                b.ShowOnHUD = false;
                if (NameBlocks && pre.Length > 0 && !b.CustomName.StartsWith(pre + "."))
                    b.CustomName = pre + "." + (old != "" && b.CustomName.StartsWith(old + ".") ? b.CustomName.Substring(old.Length + 1) : b.CustomName);
                // No panel is marked as the scanner: the transparent LCD in front of the cockpit is.
                if (NameBlocks && _scan == null && b is IMyTextPanel && b.BlockDefinition.SubtypeId.Contains("TransparentLCD") && !b.CustomName.Contains(IgnoreTag)) { b.CustomName += " " + ScanTag; _scan = (IMyTextPanel)b; }
                if (start && b is IMyReflectorLight) ((IMyReflectorLight)b).Enabled = false;
            }
            for (int i = 0; i < _bats.Count; i++) _bats[i].Enabled = true;
            Radio();
            for (int i = 0; i < _beacons.Count; i++)
            {
                _beacons[i].Enabled = BeaconRange > 0;
                if (BeaconRange > 0) _beacons[i].Radius = BeaconRange;
            }
            for (int i = 0; i < _gyros.Count; i++) _gyros[i].GyroPower = 1;
            if (start && _rc != null) _rc.SetAutoPilotEnabled(false);
            if (_con != null) { _con.ThrowOut = false; _con.CollectAll = false; }
            for (int i = 0; i < _heads.Count; i++) { _heads[i].StopCountdown(); _heads[i].IsArmed = false; _heads[i].DetonationTime = BoomSec; }
            for (int i = 0; i < _moves.Count; i++) _moves[i].CollisionAvoidance = true;
            for (int i = 0; SensorSetup && i < _sens.Count; i++)
            {
                var z = _sens[i];
                if (z.CustomName.Contains(IgnoreTag)) continue;
                z.Enabled = z.DetectPlayers = z.DetectOwner = z.DetectFriendly = z.DetectEnemy = true;
                z.DetectAsteroids = z.DetectFloatingObjects = false;
                z.LeftExtend = z.RightExtend = z.TopExtend = z.BottomExtend = z.FrontExtend = z.BackExtend = z.MaxRange;
            }
            // Off in every new camera, and it costs power: only for a scanner that is there.
            for (int i = 0; _scan != null && i < _cams.Count; i++) if (!_cams[i].CustomName.Contains(IgnoreTag)) _cams[i].EnableRaycast = true;
            // The AI blocks are newer than the rest of the API: a server with another version must not stop the script here.
            try
            {
                for (int i = 0; i < _offs.Count; i++)
                {
                    var o = _offs[i];
                    o.Enabled = true;
                    // Neutral ships are no enemies: with them on, the ship would leave the port for every trader.
                    var q = o.SearchEnemyComponent;
                    if (q != null && (q.TargetingLockOptions & MyGridTargetingRelationFiltering.Neutral) != 0) q.TargetingLockOptions &= ~MyGridTargetingRelationFiltering.Neutral;
                    o.TargetPriority = OffensiveCombatTargetPriority.Closest;
                    _ids.Clear(); o.GetAttackPatternIds(_ids);
                    for (int k = 0; k < _ids.Count; k++)
                    {
                        IMyAttackPatternComponent c;
                        if (!o.TryGetSelectedAttackPattern(_ids[k], out c)) continue;
                        var stay = c as IMyOffensiveCombatStayAtRange;
                        if (stay == null) continue;
                        o.SelectedAttackPattern = _ids[k];
                        stay.MinimalDistance = FightMin; stay.MaximalDistance = FightMax; stay.EvasiveManeuvers = true;
                    }
                }
            }
            catch (Exception e) { _why = "blok AI Offensive: ustaw recznie (" + e.Message + ")"; }
            if (!_hold) H2Thrusters(false);
            Wants();
            _scr = Me.SurfaceCount > 0 ? Me.GetSurface(0) : null;
            if (_scr != null) { _scr.ContentType = ContentType.TEXT_AND_IMAGE; _scr.FontSize = 1.1f; _scr.Alignment = TextAlignment.LEFT; }
        }

        // The new blocks, set as the state wants them. State, order, place of the base and the measured mass stay. The command odswiez, and Service.cs
        // when the drone has put a lost block back: on no clock.
        void Refresh()
        {
            double mass = _mass;
            Find();
            _mass = mass;
            Setup(false);
            Cells(); _hp = Hp();               // blocks more or less are no hit
            DockRadioStart(_con, false);
            Ai(_st == St.Fight);
            Charging();
            if (_st == St.Docked) Release(false);
            Measure();                         // the thrusters of the new list
        }

        static string Short(string name)
        {
            string s = "";
            foreach (char c in name ?? "") if (char.IsUpper(c) || char.IsDigit(c)) s += c;
            return s;
        }

        // There, whole and of this ship. "Ignore" counts only for what looks around: a gyro or a thruster with it is flown with all the same.
        bool Ok(IMyTerminalBlock b)
        {
            return b != null && Ours(b) && b.IsFunctional && !((b is IMyLargeTurretBase || b is IMySensorBlock || b is IMyCameraBlock) && b.CustomName.Contains(IgnoreTag));
        }

        bool Attached { get { return _con != null && !_con.Closed && _con.Status == MyShipConnectorStatus.Connected; } }
        bool Flying { get { return _st == St.Leave || _st == St.Fight || _st == St.Home || _st == St.Dock || _st == St.Doomed; } }

        // The connector of the base it is locked to, 0 = none.
        long Mate() { return Attached && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0; }

        // In the port the blocks are switched off on purpose; in flight a second after the start they have to run.
        bool Usable(IMyTerminalBlock b) { return Ok(b) && (!Flying || _time - _flyT < 1 || b.IsWorking); }

        // The switch "AI Behavior" of an AI block: the API has no property for it.
        void Behave(IMyTerminalBlock b, bool on)
        {
            if (!Ours(b) || _aiBad) return;
            // A server with another version of the game must not stop the script here.
            try { if (b.GetProperty("ActivateBehavior") != null && b.GetValueBool("ActivateBehavior") != on) b.SetValueBool("ActivateBehavior", on); }
            catch (Exception) { _aiBad = true; }
        }

        bool _aiBad;       // the switch cannot be set from a script here: the player sets it

        // fly: the AI blocks fly the drone and shoot. Otherwise the AI Offensive block only watches; in manual it is off too.
        // Broken ones as well: they would come back switched on when they are welded.
        void Ai(bool fly)
        {
            bool move = fly || RadarNeedsMove && !_hold && _st == St.Docked;
            for (int i = 0; i < _moves.Count; i++)
            {
                if (!Ours(_moves[i])) continue;
                if (!move) Behave(_moves[i], false);
                _moves[i].Enabled = move;
                if (move) Behave(_moves[i], true);
            }
            for (int i = 0; i < _offs.Count; i++) { if (Ours(_offs[i])) _offs[i].Enabled = !_hold; Behave(_offs[i], !_hold); }
            // Turrets guard the ship always. A gun that looks straight ahead is off outside a fight: in the port the cannon must not fire at all. In manual it is the pilot's.
            for (int i = 0; i < _guns.Count; i++)
            {
                bool aims = _guns[i] is IMyLargeTurretBase;
                if (Ours(_guns[i]) && (aims || !_hold)) _guns[i].Enabled = aims || fly;
            }
        }

        // Once, when he takes over: the drone left the guns that look straight ahead off, and he must be able to shoot.
        void GunsOn()
        {
            for (int i = 0; i < _guns.Count; i++) if (Ours(_guns[i]) && !(_guns[i] is IMyLargeTurretBase)) _guns[i].Enabled = true;
        }

        void H2Thrusters(bool on)
        {
            for (int i = 0; i < _h2Thr.Count; i++) if (Ours(_h2Thr[i]) && _h2Thr[i].Enabled != on) _h2Thr[i].Enabled = on;
        }

        // Where the ship's axes, speed and mass come from, null = both are gone. Never the grid: the cockpit of this ship looks to Down of its grid.
        IMyShipController Helm { get { return Ok(_rc) ? _rc : Ok(_pit) ? _pit : null; } }

        // Why it cannot fight, null = it can: one whole big gun and one magazine for the big guns are enough.
        string NoGuns()
        {
            bool gun = false;
            for (int i = 0; i < _guns.Count; i++) if (_big[i] && Ok(_guns[i])) gun = true;
            return _guns.Count == 0 ? "brak dzial" : !gun ? "dziala uszkodzone" : _shots == 0 ? "brak amunicji" : null;
        }

        bool Hunted()
        {
            for (int i = 0; i < _offs.Count; i++)
            {
                var o = _offs[i];
                if (!Ok(o) || !o.IsWorking) continue;
                var s = o.SearchEnemyComponent;
                if (s != null && s.FoundEnemyId.HasValue) return true;
                IMyAttackPatternComponent c;
                if (o.TryGetSelectedAttackPattern(out c) && c != null && c.HasEnemy) return true;
            }
            return false;
        }

        // ---------- somebody there ----------

        // Somebody controls a cockpit. Asked of damaged ones too. Turrets and the Remote Control as well: the game takes the cockpit
        // from a pilot while he looks through one of them, and he is aboard all the same.
        bool Seated()
        {
            for (int i = 0; i < _seats.Count; i++) if (Ours(_seats[i]) && _seats[i].IsUnderControl) return true;
            for (int i = 0; i < _turrets.Count; i++) if (Ours(_turrets[i]) && _turrets[i].IsUnderControl) return true;
            return false;
        }

        // For the warhead alone, which asks it, with _manned, before the countdown and again right before it is armed: anybody aboard, also in a cryo chamber, or the owner
        // or somebody of the faction seen by the sensor. The API shows nobody whose player is not in the game: such a one only the sensor may see.
        bool Anybody()
        {
            for (int i = 0; i < _cryos.Count; i++) if (Ours(_cryos[i]) && _cryos[i].IsUnderControl) return true;
            for (int i = 0; i < _sens.Count; i++)
            {
                if (!Ok(_sens[i]) || !_sens[i].IsWorking) continue;
                _sensed.Clear(); _sens[i].DetectedEntities(_sensed);
                for (int k = 0; k < _sensed.Count; k++)
                {
                    var e = _sensed[k];
                    if (e.Type == Human && (e.Relationship == Own || e.Relationship == MyRelationsBetweenPlayerAndBlock.FactionShare)) return true;
                }
            }
            return Seated();
        }

        // Once a second. Nobody becomes the pilot by sitting down, but who has been one and left the seat is gone after PilotGoneSec.
        void Seats()
        {
            _sits = Seated();
            _sensOk = _sens.Exists(z => Ok(z) && z.IsWorking);
            bool on = Anybody() || _manned && (_st != St.Docked || !_sensOk);      // who stands up in the port where no sensor works is aboard still
            if (on != _manned) { _manned = on; Save(); }
            if (!_hold) return;
            if (_sits) { _sitT = _time; if (!_had) { _had = true; Save(); } }
            else if (_had && _time - _sitT >= PilotGoneSec) Auto();
        }

        // From the pilot back to the script.
        void Auto()
        {
            _why = "";
            if (!_hold) return;
            _hold = _had = false;
            _manned = true;                    // whoever gave the stop may be aboard
            Enter(St.Idle);
        }

        // ---------- main loop ----------

        public void Main(string argument, UpdateType updateSource)
        {
            // An error stops the script: it must not leave thrusters and gyros overridden, nor a warhead that counts down with nobody to stop it.
            try { Run(argument); }
            catch (Exception)
            {
                // Each by itself: the block that caused it may do it again. Without the dampeners she would fly on for good.
                foreach (var a in new Action[] { Disarm, () => Release(true), () => Helm.DampenersOverride = true }) try { a(); } catch (Exception) { }
                throw;
            }
        }

        double _tickT = -1, _hullT = -9;       // when Lights and Talk ran last; the walk over the hull
        bool _hullDue;
        string _echo = "";

        void Run(string argument)
        {
            _dt = Runtime.TimeSinceLastRun.TotalSeconds;
            _time += _dt; _run++;
            // Just let go of the port: the measured mass is still that of both ships.
            bool held = Attached;
            if (_was != held) _massT = held ? 0 : _time + 0.2;
            _was = held;
            bool sec = _time - _slowT >= 1 || _massT > 0 && _time >= _massT;
            if (sec) { _slowT = _time; Slow(); if (_st != St.Docked || _time - _hullT > 2.5) _hullDue = true; }
            // The walk over the hull not in the run of the inventories, unless every run is that one.
            if (_hullDue && (!sec || Runtime.UpdateFrequency == UpdateFrequency.Update100)) { _hullDue = false; _hullT = _time; Hull(); }
            // In the lane of a port there are 60 runs a second: what needs no more than ten waits for its turn. Never the flying.
            bool tick = sec || _time - _tickT > 0.09;
            Measure();
            if (sec) Seats();
            if (!string.IsNullOrWhiteSpace(argument)) Command(argument.Trim().ToLower().Replace('\u00f3', 'o').Replace('\u0107', 'c').Replace('\u015b', 's').Replace('\u017c', 'z'));     // typed with Polish letters
            // The radio first: what Step decides, the warhead too, rests on the newest place of the base. The flags are those of the run before.
            bool lane = _st == St.Dock || _st == St.Leave && !Attached;
            DockRadioTick(_wantOut || lane || _st == St.Leave || _st == St.Home && _nearPort && _tries < MaxTries, lane, !Attached && _seatPort != 0 && _dpPort == _seatPort);
            // The time and the place of the answer itself: the same answer read again a second later is not newer.
            if (DockHasPort) { _ball = _dpMsg.Item4; _ballV = _dpMsg.Item2 + _dpMsg.Item3.Cross(_dpMsg.Item4 - _dpMsg.Item1.Translation); _ballR = _dpMsg.Item5; _ballT = _time - DockAge; _ballKnown = true; NoteBase(); }
            else if (!_ballKnown && Attached && Ok(_con) && _con.OtherConnector != null)
            {
                // Nobody has told where the base is: the ship it is locked to is taken for her. With a place known it may be somebody else's.
                var hull = _con.OtherConnector.CubeGrid.WorldVolume;
                _ball = hull.Center; _ballV = _v; _ballR = hull.Radius; _ballT = _time; _ballKnown = true; NoteBase();
            }
            PinTake();
            if (Flying) Watch();
            _tau = Tau;
            Step();
            Magnet();
            tick |= _st != St.Dock && _st != St.Leave;
            if (tick) { _tickT = _time; Lights(); Talk(sec); }     // after Step: by the state it is in now
            else _netT += _dt;                     // the clock of Net.cs, which Talk moves on
            // In a run that does not look around (Foes) one of three: a frame of the scanner, a screen of the cockpit, a ray. By the clock: beside a port there are 60 runs a second. Nobody seated: no picture.
            if (!sec)
            {
                if (_sits && _time >= _drawT) Frame();
                else if (!Screen() && !Attached) RayTick();
            }
            if (sec)
            {
                if (_st != St.Doomed) Disarm();        // whoever armed it
                Power();
                Supply();
                Tell();
            }
            // In every run: the game wipes what the last one wrote.
            if (tick) _echo = _panel + "\nKanal: " + _dpCh + "\nCzas " + Runtime.LastRunTimeMs.ToString("0.00") + " ms, instr. " + Runtime.CurrentInstructionCount;
            Echo(_echo);
            // Close to the port the place of a moving port must not be old.
            // At rest slowly, but not with a drone at work (it gets a frame every 0.3 s), nor while a way to a damaged block is looked for, nor free in space
            // with a laser link: a broken one has to be seen at once. In the port the connector carries the messages as well.
            // Nor before the screens of the cockpit say that nobody is seated: a few seconds.
            bool busy = _nhWho != 0 || _hudLeft > 0 || _fxTry >= 0 && _fxList.Count > 0 || LaserOn && _st == St.Idle;
            Runtime.UpdateFrequency = _st == St.Dock || _st == St.Leave ? UpdateFrequency.Update1
                : (_st == St.Idle || _st == St.Docked && !_wantOut) && !_foe && !_sits && !busy ? UpdateFrequency.Update100 : UpdateFrequency.Update10;
        }

        // Decided once, at the first fresh place of the base in this fight; an old place is good for flying only.
        void Leash()
        {
            if (!_ballKnown || _time - _ballT > 3) return;
            bool inside = Vector3D.Distance(_p, BallNow()) <= LeashM;
            if (_leash == 0) _leash = inside ? 2 : 1; else if (inside) _leash = 2;
        }

        const int CellsMax = 2500;         // cells of the box of the grid looked through once, at the start (the game limits the work of one run); this ship has 11 x 15 x 9 = 1485.
                                           // A bigger one is measured by its terminal blocks only

        // Where the grid of the drone has blocks, each block once, and every cell of its armour.
        void Cells()
        {
            _cells.Clear();
            var g = Me.CubeGrid;
            Vector3I lo = g.Min, hi = g.Max, n = hi - lo + Vector3I.One;
            if ((long)n.X * n.Y * n.Z > CellsMax)
            {
                for (int i = 0; i < _tmp.Count; i++) if (_tmp[i].CubeGrid == g) _cells.Add(_tmp[i].Position);
                return;
            }
            for (int x = lo.X; x <= hi.X; x++)
                for (int y = lo.Y; y <= hi.Y; y++)
                    for (int z = lo.Z; z <= hi.Z; z++)
                    {
                        var at = new Vector3I(x, y, z);
                        var b = g.GetCubeBlock(at);
                        if (b != null ? b.Position == at : g.CubeExists(at)) _cells.Add(at);
                    }
        }

        // What the blocks of the grid have left. Armour the game does not show to a script: it counts while it is there,
        // so only a piece shot away is noticed, not one that is dented.
        float Hp()
        {
            float hp = 0;
            var g = Me.CubeGrid;
            for (int i = 0; i < _cells.Count; i++)
            {
                var c = g.GetCubeBlock(_cells[i]);
                if (c != null) hp += c.BuildIntegrity - c.CurrentDamage;
                else if (g.CubeExists(_cells[i])) hp += 2;
            }
            return hp;
        }

        void Command(string c)
        {
            if (c == "stop")
            {
                bool his = _hold;
                _hold = true; _had = Seated(); _sitT = _time; _why = ""; _wantOut = false;
                Enter(St.Idle);
                if (!his) GunsOn();
            }
            else if (c == "auto") Auto();
            else if (c == "atak")
            {
                string no = Attached ? NotReady() : Cant();
                if (no != null) { _why = no; return; }     // refused: whose the ship is stays as it was
                Auto();
                _why = "";
                // Not beside the port: out of the lane first.
                if (_st == St.Dock && !Attached) { GiveUp("atak, odlatuje"); _tries = 0; }
                else if (Attached) { _wantOut = true; _wantT = _time; }
                else if (_st != St.Leave) Enter(St.Fight);
                _ordered = true;
            }
            else if (c == "wroc" || c == "dock")
            {
                Auto();
                _why = ""; _wantOut = _ordered = false;
                if (Attached) { if (_st != St.Docked) Enter(St.Docked); return; }
                _homeWhy = Order; _tries = 0;
                if (_st != St.Dock) Enter(St.Home);        // docking already: it goes on
            }
            else if (c == "laser") { _laserOff = !_laserOff; _why = _laserOff ? LaserGone : LaserBack; Save(); }
            else if (c == "skaner") { _why = ScanSwitch(); Frame(); }      // at once: with nobody there no other frame would wipe it
            else if (c == "odswiez") { _why = Fresh; Refresh(); }
            else _why = "nie znam: " + c;
        }

        string NotReady(double charge = ReadyCharge)
        {
            string c = Cant();
            if (c != null && c != NoPower) return c;
            if (Lame) return "uszkodzony naped";
            if (_charge < charge) return charge < ReadyCharge ? "malo pradu" : "bateria sie laduje";
            return NoGuns();
        }

        const string NoPower = "koniec pradu", NoSide = "brak ciagu w jedna strone";
        bool Lame { get { return _thrOk < _thrAtStart || _gyroOk < _gyroAtStart; } }       // it has lost thrusters or gyros

        // The interior lights: colour 0 green, 1 blue, 2 yellow, 3 orange, 4 red, 5 white, and how fast they blink.
        void Lights()
        {
            if (!StatusLights || _lights.Count == 0) return;
            int c; float blink;
            if (_st == St.Doomed || !_hold && Cant() != null) { c = 3; blink = 0.5f; }
            // In manual the AI Offensive block is off (_foe says nothing) and there is no St.Fight: what the turrets and the sensor see now.
            else if (_st == St.Fight || _hold && Nearest(true) != null) { c = 4; blink = 0.5f; }
            else if (_nhWho != 0) { c = 1; blink = 0; }        // before the damage: that is what it comes for
            else if (_hurt > 0) { c = 3; blink = 1.5f; }
            else if (_st == St.Docked ? NotReady() != null : _st == St.Home && _homeWhy != Calm || _why.Length > 0 && _why != Fresh && _why != LaserGone && _why != LaserBack && !_why.StartsWith("Skaner")
                || _hold && (_engDead || _shots == 0 || Cant() != null)) { c = 2; blink = 1.5f; }
            else { c = _hold ? 5 : 0; blink = Flying ? 3 : 0; }
            // Read every run, written only where a light differs: also one that a player changed by hand.
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                if (!Ok(l)) continue;
                if (!l.Enabled) l.Enabled = true;
                if (l.Color != Moods[c]) l.Color = Moods[c];
                if (Math.Abs(l.BlinkIntervalSeconds - blink) > 0.01f) l.BlinkIntervalSeconds = blink;
                if (Math.Abs(l.BlinkLength - 50) > 0.5f) l.BlinkLength = 50;
            }
        }

        // Why it cannot fly home, null = it can. Empty batteries, or none, are no reason while a reactor gives power or a hydrogen engine works.
        string Cant() { return _gyroOk == 0 ? "gyro zniszczone" : _weak ? NoSide : _charge < DoomCharge && !_reacOn && !_engRun ? NoPower : null; }

        // Once a second: things that change slowly.
        void Slow()
        {
            double max = 0, now = 0;
            for (int i = 0; i < _bats.Count; i++)
                if (Ok(_bats[i]) && _bats[i].Enabled) { now += _bats[i].CurrentStoredPower; max += _bats[i].MaxStoredPower; }
            _charge = max > 0 ? now / max : 0;
            // The modules know the ship by _pit alone: while the cockpit is shot away or broken, the Remote Control does.
            if (Ok(_cab)) _pit = _cab; else if (Ok(_rc)) _pit = _rc;
            var helm = Helm;
            if (!Attached && helm != null && (_massT <= 0 || _time >= _massT)) { _mass = Math.Max(1, helm.CalculateShipMass().PhysicalMass); _massT = 0; }
            _foe = Hunted();
            _ammo = _shots = 0; _hurt = 0; _hurtTxt = ""; _ice = _uran = 0;
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                bool gone = b.Closed || !b.IsSameConstructAs(Me);
                if (!gone)
                {
                    for (int k = 0; k < b.InventoryCount; k++)
                    {
                        var inv = b.GetInventory(k);
                        _items.Clear(); inv.GetItems(_items);
                        for (int j = 0; j < _items.Count; j++)
                        {
                            var it = _items[j].Type;
                            if (it.SubtypeId == "Ice" && it.TypeId.EndsWith("Ore")) _ice += (double)_items[j].Amount;
                            if (it.SubtypeId == "Uranium" && it.TypeId.EndsWith("Ingot")) _uran += (double)_items[j].Amount;
                            if (!it.TypeId.EndsWith("AmmoMagazine")) continue;
                            // Only what a working gun takes and can get: in it already, or with a conveyor way to it.
                            bool can = false, big = false;
                            for (int g = 0; !big && g < _guns.Count; g++)
                                if ((!can || _big[g]) && Ok(_guns[g]) && (_shells[g].Count == 0 || _shells[g].Contains(it.SubtypeId)) && (_guns[g] == b || inv.CanTransferItemTo(_guns[g].GetInventory(), it)))
                                { can = true; big = _big[g]; }
                            if (can) _ammo += (int)_items[j].Amount;
                            if (big) _shots += (int)_items[j].Amount;
                        }
                    }
                    var s = b.CubeGrid.GetCubeBlock(b.Position);
                    if (s != null && s.MaxIntegrity > 0 && (s.BuildIntegrity - s.CurrentDamage) / s.MaxIntegrity >= 0.99f) continue;
                }
                if (++_hurt <= 4) _hurtTxt += (_hurt > 1 ? ", " : "") + (gone ? "BRAK " : "") + b.CustomName;
            }
        }

        void Hull()
        {
            float hp = Hp();
            // Since the last look: hit. Not on the way in or out of a port, where it may only have touched her.
            if (_hp >= 0 && hp < _hp - 1 && _st != St.Dock && _st != St.Leave) _hitT = _time;
            _hp = hp;
        }

        // ---------- radio, laser, repairs: the modules ----------

        const double StartSec = 60;            // s after a recompile without a call for the drone
        double _linkT;                         // since when everything goes over the laser without a break
        double _portT, _helpT;                 // since when it waits for an answer of the port, of a drone
        bool _laserOff;                        // the command laser: no link in any state until it is given again
        bool _loudPort, _loudHelp;             // it got none over the laser: loud until that need is over
        double _muteT;                         // no radio silence before that
        float _range;                          // what Radio() has set last
        bool _wasUp;                           // it was so (Hush) at the last look

        // Every run.
        void Talk(bool sec)
        {
            string no = Away();
            _nhQuiet = no.Length > 0;
            // The job goes with the drone: the module would go on measuring ways and sending frames for nobody. After the silence only a fresh check calls.
            if (_nhQuiet) { if (_fxJob != null || _fxAlt != null) { FixDrop(); _fxAlt = null; } _fxJobT = -1e9; }
            // While no drone may come the ship is not checked for it: that costs time in a fight, and switches the projector on. A second after that it is.
            if (!ListReady() || _nhQuiet) _fxScanT = _time - RepairScanSec + 1;
            // The ship comes before the drone: what was dark for it burns again at once, not after FlameSec. Only after a start there is time:
            // the drone may still be in the nozzle.
            if (_nhQuiet && no != JustOn) _fxFireT = _fxDarkT = -1e9;
            GuestTick(no);                         // with the clock of Net.cs in it
            if (!FixOn) NetTick(_dt);
            // In the port the next ship may have the link: the connector carries the messages.
            LaserFree(_laserOff || _st == St.Docked);
            LaserTick(_v);
            if (sec) Foes();
            Need();
            if (sec || Hush != _wasUp) Radio();
        }

        // Why no welder drone may come, "" = it may. Then the ship does not call either.
        string Away()
        {
            return _st == St.Fight ? "walka" : Ticking() ? "wybuch" : _st == St.Leave || _st == St.Home || _st == St.Dock ? "leci" : Keys() ? "pilot leci"
                : _v.Length() > 1 ? (_hold ? "pilot leci" : "leci") : _time < StartSec ? JustOn : "";
        }
        const string JustOn = "start";

        // The warhead of the ship itself.
        bool Ticking()
        {
            for (int i = 0; i < _heads.Count; i++) if (Ok(_heads[i]) && (_heads[i].IsCountingDown || _heads[i].IsArmed)) return true;
            return false;
        }

        // Somebody at the controls wants to move: before the ship does.
        bool Keys()
        {
            for (int i = 0; i < _seats.Count; i++) if (Ok(_seats[i]) && _seats[i].IsUnderControl && _seats[i].MoveIndicator != Vector3.Zero) return true;
            return false;
        }

        // Whether the laser carries what the ship asks for, nobody has seen in the game: an answer that does not come ends the radio silence.
        void Need()
        {
            // The laser still connected and the base silent: maybe a link to somebody else. Without this the radio would go short and long again every few seconds.
            if (_wasUp && _llUp && _netT - _llGot >= 3 * LaserSay) _muteT = _time + LaserLose;
            // Every flight goes by the answers of the port: the way in, the leash of a fight, and the warhead, which has no 10 s to wait. Loud until the flight is over.
            // Docked, also while it waits for the consent to leave, the laser link is given back and the radio long anyway.
            if (!Flying) { _loudPort = false; _portT = _time; }
            else if (_st == St.Doomed || Math.Min(_time - _portT, DockAge) > QuietGiveUp) _loudPort = true;
            // A drone: counts from the first call nobody answered. While it works the radio stays as it was when it came, or the drone would lose the ship again.
            if (!_nhWant && _nhWho == 0) { _loudHelp = false; _helpT = _time; return; }
            // A drone that says no (NIE) has answered too; ServiceGuest.cs notes that by the clock of the script.
            double heard = Math.Max(_nhHeard, _netT - (_time - _gsWhyT));
            foreach (var o in _nhOffer.Values) heard = Math.Max(heard, o.T);
            if (_nhComes || heard >= _nhCall) _helpT = _time;
            else if (_time - _helpT > QuietGiveUp) _loudHelp = true;
        }

        // May everything go over the laser?
        bool Hush { get { return LaserOn && !_loudPort && !_loudHelp && _time >= _muteT; } }

        // The range of the radio antennas: short while everything goes over the laser.
        void Radio()
        {
            bool hush = Hush;
            if (!hush || !_wasUp) _linkT = _time;      // from the run that sees the link: the one before may be 1.7 s ago
            _wasUp = hush;
            bool quiet = Stealth && hush && _time - _linkT >= QuietAfter;
            _range = quiet ? QuietRange : RadioRange;
            for (int i = 0; i < _ants.Count; i++)
            {
                var a = _ants[i];
                if (!Ok(a)) continue;
                // It cannot find the base without its radio.
                if (!quiet && !a.Enabled) a.Enabled = true;
                if (!quiet && !a.EnableBroadcasting) a.EnableBroadcasting = true;
                if (a.Radius != _range) a.Radius = _range;
            }
        }

        // For Scanner.cs: runs since the start, and where the ship is.
        long _run;
        Vector3D _pos { get { return _p; } }
        double _drawT;                         // when the next frame of the scanner is due
        void Frame() { _drawT = _time + 0.49; ScanDraw(); }

        // Looks around, and tells the base of the enemies the ship sees: not of those it only guesses at.
        void Foes()
        {
            ScanLook();
            foreach (var c in _contacts) if (c.Rel == Enemy && _time - c.SeenT < TurretFresh) LaserFoe(c.Id, Where(c), c.Vel, c.Name);
            // The AI Offensive block tells only the id: of one the scanner has too LaserFoe was told just now, and stays silent. In a fight the AI Flight block looks at the enemy, a little ahead of it: near enough to call the drones there.
            if (_st != St.Fight) return;
            for (int i = 0; i < _offs.Count; i++)
            {
                var s = Ok(_offs[i]) ? _offs[i].SearchEnemyComponent : null;
                if (s == null || !s.FoundEnemyId.HasValue) continue;
                for (int k = 0; k < _moves.Count; k++)
                    if (Ok(_moves[k]) && _moves[k].LookAtPosition.HasValue) { LaserFoe(s.FoundEnemyId.Value, _moves[k].LookAtPosition.Value, Vector3D.Zero, "wrog"); return; }
            }
        }

        const int ListWork = 8000;             // blocks of the list compared in one run, about a third of the work the game allows

        // The list of lost blocks (tools/bplist.py) in Custom Data is read in one run and put over the ship in the next, by a sample of her blocks. Service.cs does both in
        // one run with every block: 79 times 256 here, too near to the 50,000 instructions at which the game stops a script. As in src/LargeFighter. true: done.
        bool ListReady()
        {
            if (!RepairAsk || !Rebuild || _fxSeen || _fxErr.Length > 0) return true;
            if (_pit == null || _pit.Closed) return false;
            if (!_fxRead)
            {
                _fxRead = true;
                try { FixRead(); } catch (Exception) { _fxErr = "lista w Custom Data uszkodzona, wklej ja jeszcze raz"; }
                return false;
            }
            if (_fxMade.Count == 0) return true;
            var all = new List<IMyTerminalBlock>(_tmp);
            int n = Math.Min(all.Count, Math.Max(5, ListWork / _fxMade.Count));
            _tmp.Clear();
            for (int i = 0; i < n; i++) _tmp.Add(all[i * all.Count / n]);
            _fxSeen = FixZero(_pit.CubeGrid);
            _tmp.Clear(); _tmp.AddRange(all);
            if (!_fxSeen) _fxErr = "lista w Custom Data jest innego statku";
            return true;
        }

        // ---------- power ----------

        // Once a second: the hydrogen engine is the last source of power, the generator fills its tank from ice. In the port the base charges the batteries.
        void Power()
        {
            double h = 0, o = 0; int hn = 0, on = 0;
            for (int i = 0; i < _tanks.Count; i++)
            {
                var t = _tanks[i];
                if (!Ok(t)) continue;
                if (t.BlockDefinition.SubtypeId.Contains("Hydrogen")) { h += t.FilledRatio; hn++; }
                else { o += t.FilledRatio; on++; }
            }
            _h2 = hn > 0 ? h / hn : -1; _o2 = on > 0 ? o / on : -1;
            // A reactor without uranium does not work.
            double max = 0, now = 0;
            for (int i = 0; i < _reacs.Count; i++)
            {
                var r = _reacs[i];
                if (Ok(r) && r.IsWorking) { max += r.MaxOutput; now += r.CurrentOutput; }
            }
            _reacOn = now > 0; _reacUp = max > 0;
            // Just compiled between the two levels: an engine that is running was started for a reason and goes on.
            if (!_engSeen && _charge <= EngOffPct && _charge >= EngOnPct)
                for (int i = 0; i < _engs.Count; i++) if (Ok(_engs[i]) && _engs[i].Enabled) _engOn = true;
            _engSeen = true;
            if (_st == St.Docked || Attached || _charge > EngOffPct) _engOn = false;
            else if (_charge < EngOnPct && now >= 0.99 * max) _engOn = true;
            _engRun = false;
            for (int i = 0; i < _engAll.Count; i++) if (Ok(_engAll[i]) && _engAll[i].IsWorking) _engRun = true;
            bool can = false;
            for (int i = 0; i < _engs.Count; i++) if (Ok(_engs[i])) can = true;
            bool ice = _ice >= IceMin;
            _engDead = _engOn && (!can || _h2 < 0.001 && !ice);
            // It stays switched on while dead, so it starts by itself when gas comes. Whatever else switches it then: not fought more often than every 10 s.
            if (!_engDead || _time >= _engT)
                for (int i = 0; i < _engs.Count; i++)
                {
                    var e = _engs[i];
                    if (!Ok(e) || e.Enabled == _engOn) continue;
                    e.Enabled = _engOn; _engT = _time + 10;
                }
            bool make = _h2 < H2Fill && (ice || Attached);
            for (int i = 0; i < _gens.Count; i++) if (Ok(_gens[i]) && _gens[i].Enabled != make) _gens[i].Enabled = make;
        }

        // ---------- supplies from the base ----------

        // What one block is to hold of one thing: the line Key=Aim in its Custom Data. Kind: 0 uranium, 1 ice, 2 ammunition.
        class Want
        {
            public IMyTerminalBlock Block; public IMyInventory Inv; public MyItemType Type; public string Key; public int Kind;
            public double Aim, Have, T;        // T: not asked for before that
            public bool None, Full;            // the base had none; there was no room
            public int Try;                    // ammunition: the next number to look for its blueprint under
            public MyDefinitionId Print; public bool Known, Asked;     // the blueprint; an assembler has it to do
            public double Sent;                // ordered in this port and not come aboard yet
            public bool Low { get { return Aim - Have >= (Kind == 2 ? 1 : Math.Max(0.001, Aim * 0.05)); } }     // what burns all the time is not taken by the crumb
        }
        readonly List<Want> _wants = new List<Want>();
        readonly List<IMyTerminalBlock> _store = new List<IMyTerminalBlock>();      // of the base in whose port it stands: what it takes from, containers and assemblers
        readonly List<IMyAssembler> _asm = new List<IMyAssembler>();      // her assemblers
        readonly List<MyProductionItem> _queue = new List<MyProductionItem>();
        static readonly string[] Goods = { "uran", "lod", "amunicja" };
        long _storeOf;                         // the port they were looked for from
        bool _storeOld;                        // something was not in them: look again
        double _storeT, _aimT;

        // Who is to be filled with what, and the lines that are missing. When the blocks were looked for.
        void Wants()
        {
            _wants.Clear();
            for (int i = 0; i < _reacs.Count; i++) if (!_reacs[i].CustomName.Contains(IgnoreTag)) Wish(_reacs[i], 0, "Uran", MyItemType.MakeIngot("Uranium"), UranDefault);
            for (int i = 0; i < _gens.Count; i++) Wish(_gens[i], 1, "Lod", MyItemType.MakeOre("Ice"), IceDefault);
            IMyTerminalBlock box = null;
            bool tag = false;
            double near = 0;
            Vector3D mid = Me.CubeGrid.WorldVolume.Center;
            for (int i = 0; !tag && i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                if (!(b is IMyCargoContainer) || b.CustomName.Contains(IgnoreTag)) continue;
                tag = b.CustomName.IndexOf(AmmoTag, StringComparison.OrdinalIgnoreCase) >= 0;
                double d = Vector3D.DistanceSquared(b.GetPosition(), mid);
                if (tag || box == null || d < near) { box = b; near = d; }
            }
            if (box != null)
            {
                if (!tag && NameBlocks) box.CustomName += " " + AmmoTag;
                var kinds = new HashSet<string>();
                foreach (var gun in _shells) foreach (string k in gun) if (kinds.Add(k)) Wish(box, 2, "Zapas " + k, MyItemType.MakeAmmo(k), AmmoDefault);
            }
            Aims();
        }

        void Wish(IMyTerminalBlock b, int kind, string key, MyItemType type, double most)
        {
            var inv = b.GetInventory();
            if (inv == null) return;
            string d = b.CustomData;
            if (Line(d, key) < 0) b.CustomData = d + (d.Length == 0 || d.EndsWith("\n") ? "" : "\n") + key + "=" + most;
            _wants.Add(new Want { Block = b, Inv = inv, Type = type, Key = key, Kind = kind });
        }

        // The number behind key=, -1 = no such line. One that cannot be read is 0: nothing is taken for it.
        static double Line(string data, string key)
        {
            foreach (var line in data.Split('\n'))
            {
                var f = line.Split('=');
                double v;
                if (f.Length > 1 && f[0].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    return double.TryParse(f[1].Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0 ? v : 0;
            }
            return -1;
        }

        void Aims()
        {
            _aimT = _time + SupplySec;
            foreach (var w in _wants) w.Aim = Math.Max(0, Line(w.Block.CustomData, w.Key));
        }

        // Once a second, after Power(). At most one transfer, or one look for a thing that is short.
        void Supply()
        {
            // A reactor or a generator on the conveyor would fill itself from the base, past the amount: off in the port, and before contact. In flight on: it draws what the ship has in her hold.
            bool alone = !Attached && _st != St.Dock;
            foreach (var w in _wants)
            {
                var g = w.Block as IMyGasGenerator;
                if (g != null && w.Aim > 0 && Ok(g) && g.UseConveyorSystem != alone) g.UseConveyorSystem = alone;
                var r = w.Block as IMyReactor;
                if (r != null && w.Aim > 0 && Ok(r) && r.UseConveyorSystem != alone) r.UseConveyorSystem = alone;
            }
            long port = _st == St.Docked ? Mate() : 0;
            if (port != _storeOf)
            {
                _storeOf = port; _store.Clear(); _storeOld = true; _storeT = 0; _aimT = 0;
                foreach (var w in _wants) { w.T = w.Sent = w.Try = 0; w.None = w.Full = false; }
            }
            if (port == 0) return;
            if (_time >= _aimT) Aims();
            Want next = null;
            foreach (var w in _wants)
            {
                if (w.Block.Closed) continue;
                w.Have = (double)w.Inv.GetItemAmount(w.Type);
                if (!w.Low) w.None = w.Full = false;
                else if (_time >= w.T && Ok(w.Block) && (next == null || w.T < next.T)) next = w;     // who has waited longest
            }
            if (next != null) Take(next);
        }

        // From the first container of the base, or output of an assembler, that has it and a conveyor way here. Never from her other blocks, nor from another ship in her ports.
        void Take(Want w)
        {
            if (_storeOld && _time >= _storeT)
            {
                _storeOld = false; _storeT = _time + SupplySec;
                var port = _con.OtherConnector;
                Func<IMyTerminalBlock, bool> hers = c => c.IsSameConstructAs(port) && !c.CustomName.Contains(IgnoreTag);
                GridTerminalSystem.GetBlocksOfType(_asm, hers);
                GridTerminalSystem.GetBlocksOfType(_store, c => (c is IMyCargoContainer || c is IMyAssembler) && hers(c));
            }
            for (int i = 0; i < _store.Count; i++)
            {
                if (_store[i].Closed) continue;
                var from = _store[i].GetInventory(_store[i].InventoryCount - 1);       // the last one: of an assembler the output, where the game leaves what it made
                var it = from.FindItem(w.Type);
                if (!it.HasValue || !from.CanTransferItemTo(w.Inv, w.Type)) continue;
                double had = w.Have, n = Math.Min(w.Aim - had, (double)it.Value.Amount);
                from.TransferItemTo(w.Inv, it.Value, (MyFixedPoint)(w.Kind == 2 ? Math.Floor(n) : n));
                // The answer of the game does not say whether anything fitted.
                w.Have = (double)w.Inv.GetItemAmount(w.Type);
                w.None = false; w.Full = w.Have <= had;
                w.Sent = Math.Max(0, w.Sent - w.Have + had);
                // A generator at work is short again at once: what is filled rests, and what is not goes behind the others.
                w.T = _time + (w.Full || !w.Low ? SupplySec : 0);
                return;
            }
            _storeOld = true;
            bool more = w.Kind == 2 && Ask(w);
            foreach (var x in _wants) if (x.Type == w.Type) { x.None = true; x.T = _time + (more ? 0 : SupplySec); }
        }

        const int PrintMax = 300;              // the numbers in the names of the blueprints of ammunition end at 230

        // The base has none of this ammunition: an assembler of hers is to make what is short. true = the blueprint is still looked for, go on in the next run.
        // The API does not say which blueprint makes a thing. The names of the game: LargeCalibreAmmo is Position0120_LargeCalibreAmmo, some end in Magazine, some have no number.
        bool Ask(Want w)
        {
            w.Asked = false;
            if (_asm.Count == 0) return false;
            string k = w.Type.SubtypeId;
            for (int end = w.Try + 20; !w.Known && w.Try < end; w.Try++)
            {
                if (w.Try > PrintMax) return false;
                for (int n = 0; !w.Known && n < 3; n++)
                    if (MyDefinitionId.TryParse("MyObjectBuilder_BlueprintDefinition/" + (w.Try > 0 ? "Position" + w.Try.ToString("0000") + "_" : "") + (n == 0 ? k : n == 1 ? k + "Magazine" : k.Replace("_Mag", "Magazine")), out w.Print))
                        w.Known = _asm.Exists(a => a.CanUseBlueprint(w.Print));
            }
            if (!w.Known) return true;
            double has = 0;
            IMyAssembler by = null;
            foreach (var a in _asm)
            {
                if (a.Closed || a.Mode != MyAssemblerMode.Assembly) continue;
                a.GetQueue(_queue);
                foreach (var q in _queue) if (q.BlueprintId == w.Print) has += (double)q.Amount;
                has += (double)a.OutputInventory.GetItemAmount(w.Type);
                // One that works in a loop would make it for ever.
                if (by == null && a.IsWorking && !a.Repeating && a.CanUseBlueprint(w.Print) && a.OutputInventory.CanTransferItemTo(w.Inv, w.Type)) by = a;
            }
            // What was ordered and went elsewhere is not ordered again in this port: a full assembler puts its goods into any container, another ship may take them, and the base would work for nothing without end.
            double miss = Math.Floor(w.Aim - w.Have - Math.Max(has, w.Sent));
            if (by != null && miss > 0) { by.AddQueueItem(w.Print, (MyFixedPoint)miss); w.Sent += miss; has += miss; }
            w.Asked = has > 0;
            return false;
        }

        // For the panel, in the port: how much of what it is to have it has.
        string Got()
        {
            string t = "";
            for (int k = 0; _st == St.Docked && k < 3; k++)
            {
                double aim = 0, have = 0;
                bool none = false, full = false, asked = false;
                foreach (var w in _wants)
                    if (w.Kind == k && w.Aim > 0 && Ok(w.Block)) { aim += w.Aim; have += Math.Min(w.Aim, w.Have); full |= w.Full; if (w.None) { if (w.Asked) asked = true; else none = true; } }
                if (aim > 0) t += (t.Length > 0 ? ", " : "") + Goods[k] + " " + Math.Round(have) + "/" + Math.Round(aim) + (asked ? " zlecono" + (none ? ", reszty brak w bazie" : "") : none ? " brak w bazie" : full ? " brak miejsca" : "");
            }
            return t;
        }

        void Disarm()
        {
            for (int i = 0; i < _heads.Count; i++) if (Ours(_heads[i]) && (_heads[i].IsCountingDown || _heads[i].IsArmed)) { _heads[i].StopCountdown(); _heads[i].IsArmed = false; }
        }

        const double BaseTrust = 2;        // s: the base answers every second; an older answer says nothing about where she is, for the warhead
        const double BaseJump = 20;        // m/s on top of both speeds: what she may have gained since the answer

        // Where the base is now, from her last answer. For flying; the warhead asks NearBase.
        Vector3D BallNow() { return _ball + _ballV * Math.Min(_time - _ballT, 60); }
        // Her speed to go with that place: none once the place is no longer moved on.
        Vector3D BallVel() { return _time - _ballT < 60 ? _ballV : Vector3D.Zero; }

        // True also when nobody knows for sure where the base is: the warhead needs a safe distance that is known.
        // Nothing is predicted: the base may have come closer by all her speed and all of the drone's since the answer.
        bool NearBase()
        {
            double age = _time - _ballT;
            if (Attached || !_ballKnown || age > BaseTrust) return true;
            return Vector3D.Distance(_p, _ball) < _ballR + SafeM + (age + 0.5) * (_v.Length() + _ballV.Length() + BaseJump);
        }

        // ---------- the port of this manoeuvre ----------

        // Beside the hull only the answers about this one port count: another port in an answer must not move the axis.
        // Without answers the drone goes on with the last one, moved on at the speed the port had.
        long _pin;
        MatrixD _pm = MatrixD.Identity;
        Vector3D _pv, _pw, _pBar = new Vector3D(0, -1, 0);
        bool _pGo, _pWorks;
        double _pT = -1e9;

        void PinTake()
        {
            // Never an answer older than what it has: the port measured at the moment of letting go is newer.
            if (_pin == 0 || !DockHasPort || _dpPort != _pin || _time - DockAge <= _pT) return;
            _pm = _dpMsg.Item1; _pv = _dpMsg.Item2; _pw = _dpMsg.Item3; _pT = _time - DockAge;
            _pGo = _dpMsg.Item6.Item1; _pWorks = _dpMsg.Item6.Item2; _pBar = _dpMsg.Item6.Item6;
        }

        double PinAge { get { return _time - _pT; } }

        MatrixD PinNow()
        {
            var m = _pm;
            double age = Math.Min(PinAge, 60), turn = _pw.Length();
            Vector3D at = m.Translation + _pv * age;
            if (turn > 1e-6) m *= MatrixD.CreateFromAxisAngle(_pw / turn, turn * Math.Min(age, 3));
            m.Translation = at;
            return m;
        }

        void Measure()
        {
            // Without a Remote Control and a cockpit the programmable block knows enough to brake.
            var h = Helm;
            MatrixD m = h != null ? h.WorldMatrix : Me.WorldMatrix;
            _p = h != null ? h.CenterOfMass : Me.GetPosition();
            _v = h != null ? h.GetShipVelocities().LinearVelocity : (Vector3D)Me.CubeGrid.LinearVelocity;
            _n = Ok(_con) ? _con.WorldMatrix.Forward : m.Backward;
            _g = Perp(m.Up, _n);
            _dir[0] = m.Right; _dir[1] = m.Left; _dir[2] = m.Up; _dir[3] = m.Down; _dir[4] = m.Backward; _dir[5] = m.Forward;
            if (_time >= _thrT) Thrusters();
            double low = double.MaxValue;
            for (int k = 0; k < 6; k++) low = Math.Min(low, _force[k]);
            _weak = low < 1;
            _acc = low * MaxPush / _mass;
        }

        // Every question to a block costs the server time: asked twice a second, remembered in between.
        void Thrusters()
        {
            _thrT = _time + 0.5; _gx = float.NaN;
            for (int k = 0; k < 6; k++) _force[k] = 0;
            _thrOk = 0; _gyroOk = 0; _side6.Clear(); _set.Clear();
            for (int i = 0; i < _thr.Count; i++)
            {
                if (!Ok(_thr[i])) { _side6.Add(0); _set.Add(0); continue; }
                int side = Side(_thr[i]);
                _side6.Add(side); _set.Add(_thr[i].ThrustOverridePercentage);
                if (Usable(_thr[i])) { _thrOk++; _force[side] += _thr[i].MaxEffectiveThrust; }
            }
            for (int i = 0; i < _gyros.Count; i++) if (Usable(_gyros[i])) _gyroOk++;
            // m from the centre of mass that no block sticks out of, however the ship turns. The centre of mass is inside its own ball (docked it is that of both ships).
            var ball = Me.CubeGrid.WorldVolume;
            _hull = ball.Radius + Math.Min(ball.Radius, Vector3D.Distance(ball.Center, _p));
        }

        // Which of the six directions this thruster pushes the drone in.
        int Side(IMyThrust t)
        {
            Vector3D d = t.WorldMatrix.Backward;
            for (int k = 0; k < 5; k++) if (Vector3D.Dot(d, _dir[k]) > 0.7) return k;
            return 5;
        }

        // ---------- when to give up ----------

        void Watch()
        {
            if (_st == St.Doomed) return;
            string c = Cant();
            if (c == null) { _cantT = -1; return; }
            // A few seconds of the same reason: a block that was just switched on does not work yet.
            if (_cantT < 0 || c != _cantWhy) { _cantT = _time; _cantWhy = c; }
            if (_time - _cantT <= 3) return;
            // Somebody aboard, or he has been: let go. An empty battery is no reason for that: letting go does not help it.
            bool here = _manned || Anybody();
            if (here && c == NoPower) return;
            // Not in the lane of a port: as long as something pushes it out, it backs out first.
            if (here && _st == St.Dock && !Attached && PushOut())
            {
                GiveUp(c + ", odlatuje");
                if (_time - _stT < 180) return;
            }
            _why = here ? c + Fetch : c;
            // With no thrust to one side Doomed is the wait for rescue, never the warhead: also with somebody aboard, or she would drift for good.
            Enter(Attached ? St.Docked : here && c != NoSide ? St.Idle : St.Doomed);
        }

        // Has it thrust away from the port its connector looks at?
        bool PushOut()
        {
            for (int k = 0; k < 6; k++) if (_force[k] > 0 && Vector3D.Dot(_dir[k], _n) < -0.7) return true;
            return false;
        }

        // ---------- states ----------

        void Enter(St s)
        {
            // The one door to every state: in manual the script flies nowhere, and it is never Doomed.
            if (_hold || s == St.Idle) s = Attached ? St.Docked : St.Idle;
            if (s == St.Home) _ordered = false;
            if (!Flying) _flyT = _time;
            _rush = _tail = false;
            if (_st == St.Dock || _st == St.Leave) _hp = Hp();     // what it lost touching the port is not a hit: measured from here on
            if (s == St.Idle) _foeT = -1;
            if (s == St.Fight) { _leash = 0; Leash(); }
            _st = s; _stT = _time; _back = false; _missT = 0; _magT = -1; _stallT = 0; _offT = 0; _bestD = 1e9; _lined = false; _nearPort = false; _cantT = -1;
            if (s != St.Docked) _wantOut = false;
            if (s != St.Leave && s != St.Dock) { _pin = 0; DockRadioKeep(0); }
            Release(s != St.Docked, s == St.Idle && FixOn);
            Ai(s == St.Fight);
            if (_rc != null) _rc.SetAutoPilotEnabled(false);       // a course somebody set by hand would fly against the script
            // The script flies with the dampeners off; the AI blocks and a parked drone want them on.
            var helm = Helm;
            if (helm != null) helm.DampenersOverride = s == St.Idle || s == St.Docked || s == St.Fight;
            Charging();
            Disarm();
            if (!_hold) H2Thrusters(false);
            if (s == St.Fight) _calmT = _time;
            if (s == St.Docked)
            {
                _tries = 0; _foeT = -1;
                // How it stands here: the next time it comes in turned the same way.
                var o = _con.OtherConnector;
                if (o != null) { _seatPort = o.EntityId; _seatUp = Vector3D.TransformNormal(Perp(_g, o.WorldMatrix.Forward), MatrixD.Transpose(o.WorldMatrix)); }
            }
            Save();
        }

        void Charging()
        {
            for (int i = 0; i < _bats.Count; i++) if (Ok(_bats[i])) _bats[i].ChargeMode = _st == St.Docked ? ChargeMode.Recharge : ChargeMode.Auto;
        }

        // Overrides off. on: the drone flies or hangs in space; otherwise it is parked in the port,
        // where running thrusters and gyros would push the base.
        // dark: a thruster that is off for the drone in its nozzle stays so, FixFlame switches it on.
        void Release(bool on, bool dark = false)
        {
            _thrT = 0; _set.Clear(); _gx = float.NaN;
            for (int i = 0; i < _h2Thr.Count; i++) if (!dark && !_h2Thr[i].Closed) Relight(_h2Thr[i]);
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) 
                {
                    _thr[i].ThrustOverridePercentage = 0;
                    if (dark && _thr[i].CustomData.Contains(FlameMark)) continue;
                    Relight(_thr[i]); _thr[i].Enabled = on;
                }
            for (int i = 0; i < _gyros.Count; i++)
                if (!_gyros[i].Closed)
                {
                    var g = _gyros[i];
                    g.Pitch = g.Yaw = g.Roll = 0; g.GyroOverride = false; g.Enabled = on;
                }
        }

        // ServiceGuest.cs switched it off for the drone in its flame: from here on it is switched by the state of the ship, and not on again by a mark that is left.
        static void Relight(IMyThrust t)
        {
            string d = t.CustomData;
            if (d.Contains(FlameMark)) { t.CustomData = d.Replace(FlameMark, ""); t.Enabled = true; }
        }

        void Step()
        {
            switch (_st)
            {
                case St.Idle:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    // Standing in space it attacks what it sees just the same, with what it has: no port to get ready in.
                    if (_hold) break;
                    if (_foe) { if (_foeT < 0) _foeT = _time; }
                    else { _foeT = -1; if (_why.StartsWith("wrog")) _why = ""; }
                    if (AutoLaunch && _foe && _time - _foeT >= LaunchSec)
                    {
                        string no = NotReady(HomeCharge);
                        if (no != null) { if (!_why.EndsWith(Fetch)) _why = "wrog, ale: " + no; break; }
                        _why = ""; _ordered = false;
                        Enter(St.Fight);
                    }
                    break;

                case St.Docked:
                    if (!Attached) { _why = _hold ? "" : "odpiety recznie"; Enter(St.Idle); break; }
                    if (_hold) break;
                    if (_foe) { if (_foeT < 0) _foeT = _time; }
                    else { _foeT = -1; if (_why.StartsWith("wrog")) _why = ""; }
                    if (!_wantOut && AutoLaunch && _foe && _time - _foeT >= LaunchSec)
                    {
                        // Shot at in the port it does not wait for the battery: out with what it has, above HomeCharge.
                        bool hit = _time - _hitT < HitSec;
                        string no = NotReady(hit ? HomeCharge : ReadyCharge);
                        if (no != null) { _why = "wrog, ale: " + no; break; }
                        _wantOut = true; _ordered = false; _wantT = _time; _rush = hit;
                    }
                    if (!_wantOut) { if (_why.StartsWith("czekam")) _why = ""; break; }
                    // Under attack the base may fly or turn and never give its consent: then out without it.
                    bool go = DockGo && _dpPort == Mate() && _dpMsg.Item3.Length() < 0.005;
                    if (!go && _time - _wantT < ConsentSec) { _why = DockHasPort ? "czekam na zgode bazy" : "czekam na sygnal bazy"; break; }
                    string bad = NotReady(_rush ? HomeCharge : ReadyCharge);
                    if (bad != null) { _why = bad; _wantOut = false; break; }
                    var oc = _con.OtherConnector;
                    if (oc == null) break;     // in a moment the game tells it
                    _why = go ? "" : "wylot bez zgody bazy";
                    _upLocal = _seatUp;        // out the way it stands: the connector is not in the middle of the drone
                    // The port it really stands in, as it is now and moving as the drone moves with it: enough to get out without the radio.
                    Vector3I of = Base6Directions.GetIntVector(oc.Orientation.Forward), os = oc.Max - oc.Min + Vector3I.One;
                    _pin = oc.EntityId; _pm = oc.WorldMatrix; _pT = _time; _pBar = new Vector3D(0, -1, 0);
                    _pm.Translation += _pm.Forward * (Math.Abs(of.X * os.X + of.Y * os.Y + of.Z * os.Z) * oc.CubeGrid.GridSize * 0.5);
                    // Locked to her the drone turns as the base turns.
                    _pw = Helm != null ? Helm.GetShipVelocities().AngularVelocity : Vector3D.Zero;
                    _pv = _v + _pw.Cross(_pm.Translation - _p);
                    DockRadioKeep(_pin);
                    Enter(St.Leave);
                    break;

                case St.Leave:
                    if (Attached) { _con.Disconnect(); _con.Enabled = false; break; }
                    if (Corridor(true)) Enter(St.Fight);
                    break;

                case St.Fight:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }
                    if (_foe) { _calmT = _time; _ordered = false; }
                    // A fight begun beyond the leash (it stood out there and saw an enemy) is fought there; the leash holds again once it has been inside.
                    Leash();
                    string dry = NoGuns(), home = _charge < HomeCharge ? "malo pradu" : dry != null ? dry
                        : _thrOk < _thrAtStart || _gyroOk < _gyroAtStart ? "uszkodzony naped"
                        : _ballKnown && _leash == 2 && _time - _ballT <= 3 && Vector3D.Distance(_p, BallNow()) > LeashM ? "za daleko od bazy"
                        : _time - _calmT > (_ordered ? AttackSec : CalmSec) ? Calm : null;
                    if (home != null) { _homeWhy = home; _why = ""; Enter(St.Home); }
                    break;

                case St.Home:
                    if (Attached) { _why = ""; Enter(St.Docked); break; }      // docked by hand
                    // Only when nothing else sent it home.
                    if (_foe && _homeWhy == Calm && Cant() == null && _charge > HomeCharge) { _why = ""; Enter(St.Fight); break; }
                    if (!DockHasPort)
                    {
                        // Far away the base cannot be heard: back to where it was.
                        // Silence: asks as one that wants in, then the radio forgets the old base after 10 s and any base may answer.
                        _nearPort = DockAge > 5;
                        Vector3D ball = BallNow();
                        double way = Vector3D.Distance(_p, ball), stop = _ballR + _hull + 120;
                        if (_ballKnown && way > stop + 20) { _why = "wracam w zasieg bazy"; GoTo(ball + (_p - ball) * (stop / way), Vector3D.Zero); _tail = false; Aim((ball - _p) / way, Vector3D.Zero, true); break; }
                        // A base that answers without a free port is found already.
                        Hold(); _why = DockAge <= 5 ? "czekam na wolny port" : "czekam na sygnal portu";
                        break;
                    }
                    MatrixD port = DockPortNow();
                    Vector3D f = port.Forward, q = port.Translation + f * StandDist(port), qv = DockSpeed + _dpMsg.Item3.Cross(q - port.Translation);
                    GoTo(q, qv);
                    // A long way it flies nose first, as the Remote Control faces: its side thrusters are the weak ones. Near the port it turns the connector to it.
                    // TurnSec before the end: at the speed it has, and at least as far as the braking takes that long. Once begun it keeps to it, whatever the speed does (_tail).
                    double far = Vector3D.Distance(_p, q);
                    if (far <= _hull + Math.Max((_v - qv).Length(), Plan * TurnSec) * TurnSec / 2) _tail = true;
                    if (_tail) Aim(-f, Vector3D.Zero); else Aim((q - _p) / far, Vector3D.Zero, true);
                    _nearPort = Vector3D.Distance(_p, q) < 150;
                    if (!Ok(_con)) { _why = "connector uszkodzony, zabierz mnie"; break; }
                    if (_tries >= MaxTries) { _why = "nie moge zadokowac, zabierz mnie"; break; }
                    if (_why.StartsWith("czekam") || _why.StartsWith("wracam w")) _why = "";        // said again below when it is still so
                    if (Vector3D.Distance(_p, q) > 1.5 || (_v - qv).Length() > 0.3 || Vector3D.Dot(_n, f) > -0.998) break;
                    if (!DockGo || _dpMsg.Item3.Length() >= 0.005) { _why = !_dpMsg.Item6.Item2 ? "czekam: port zajety albo bez pradu" : "czekam na zgode bazy"; break; }
                    // Where it has stood it fits turned the same way; in a new port square to the blocks of the base, the nearest of the four ways.
                    _upLocal = Vector3D.TransformNormal(Perp(_g, f), MatrixD.Transpose(port));
                    if (_dpPort == _seatPort) _upLocal = _seatUp;
                    else _upLocal = Math.Abs(_upLocal.X) > Math.Abs(_upLocal.Y) ? new Vector3D(Math.Sign(_upLocal.X), 0, 0) : new Vector3D(0, _upLocal.Y < 0 ? -1 : 1, 0);
                    _pin = _dpPort; _pT = -1e9; PinTake(); DockRadioKeep(_pin);
                    Enter(St.Dock);
                    break;

                case St.Dock:
                    if (!Ok(_con)) GiveUp("connector uszkodzony, odlatuje");
                    else if (Attached)
                    {
                        if (Mate() == _pin) { _why = ""; Enter(St.Docked); break; }
                        _con.Disconnect();
                        GiveUp("to nie moj port, odlatuje");
                    }
                    // No answer about this port, or the base gives another one or none: out along the last axis, then it asks anew.
                    // It stays on that axis, moved on at the last speed of the port, until it is out of the lane: no turn to another port in there.
                    MatrixD pt = PinNow();
                    double outD = Vector3D.Dot(_p - pt.Translation, pt.Forward);
                    if (PinAge > 3) GiveUp("zgubiony sygnal portu, odlatuje");
                    else if (!_pWorks) GiveUp("port zajety albo bez pradu, odlatuje");
                    else if (!_pGo || _pw.Length() >= 0.005) GiveUp("baza cofnela zgode, odlatuje");
                    else if (_pBar.Y >= 0 && _pBar.X < outD) GiveUp("cos stoi przed portem, odlatuje");
                    // Held by the magnet of the port: since when, without a break.
                    bool near = !_back && Ok(_con) && _con.Status == MyShipConnectorStatus.Connectable;
                    long other = near && _con.OtherConnector != null ? _con.OtherConnector.EntityId : 0;
                    if (other != 0 && other != _pin) { GiveUp("to nie moj port, odlatuje"); near = false; }
                    // Its own port, with her consent, in reach of the magnet: locked at once, before anything can call the approach off.
                    if (!near) _magT = -1;
                    else
                    {
                        if (_magT < 0) _magT = _time;
                        _con.Connect();
                        if (Attached && Mate() == _pin) { _why = ""; Enter(St.Docked); break; }
                        // In the magnet and it does not lock: out, the lane is not held for good.
                        if (_time - _magT > 3) GiveUp("port nie zapina, poprawiam podejscie nr " + (_tries + 2));
                    }
                    if (Corridor(_back) && _back) { if (_ordered) { _why = ""; Enter(St.Fight); } else Enter(St.Home); }
                    break;

                case St.Doomed:
                    if (Attached) { Enter(St.Docked); break; }
                    Drive(-_v);
                    string cant = Cant();
                    if (cant == null)
                    {
                        // It works again: the countdown stops at once and starts from the beginning should it fail again.
                        Disarm(); _stT = _time;
                        if (_cantT < 0) _cantT = _time;
                        if (_time - _cantT > 3) { _homeWhy = "po awarii"; _why = ""; Enter(St.Home); }
                        break;
                    }
                    _cantT = -1;
                    bool head = false;
                    for (int i = 0; i < _heads.Count; i++) if (Ok(_heads[i])) head = true;
                    // Nothing pushes against the way any more: it turns its stronger end there, or it would drift for good and no drone could work on it. Not round a drone at work.
                    if (_weak)
                    {
                        double fast = _v.Length();
                        if (fast > (_nhWho != 0 ? 1 : 0.1)) Aim(-_v / fast, Vector3D.Zero, _force[5] > _force[4]); else Aim(_n, Vector3D.Zero);
                    }
                    // The reason may have changed since: the text and the warhead go by the one that is true now.
                    if (!SelfDestruct || cant == NoSide || !head || NearBase())
                    {
                        // Beside the base it only waits to be taken in. With no thrust to one side it waits for rescue anywhere: a drone may weld the thrusters.
                        Disarm();
                        _why = cant + Fetch;
                        _stT = _time;
                        break;
                    }
                    if (_manned || Anybody()) { _why = cant + Fetch; Enter(St.Idle); break; }          // disarms and lets go
                    _why = cant;                                       // nobody is asked to come to a warhead that counts
                    for (int i = 0; i < _heads.Count; i++)
                    {
                        var w = _heads[i];
                        if (!Ok(w)) continue;
                        if (!w.IsCountingDown) { w.DetonationTime = BoomSec; w.IsArmed = true; w.StartCountdown(); }
                        if (_time - _stT > BoomSec + 1) w.Detonate();
                    }
                    break;
            }
        }

        // A connector pulls again 4 s after it let go. Switched off it does not: off while the drone flies out of the port.
        void Magnet()
        {
            // The switch is the pilot's, but what the script has switched off comes back.
            if (!Ok(_con) || Attached || _hold && !_magOff) return;
            bool on = !(_st == St.Leave || _st == St.Dock && _back);
            if (!on) { MatrixD m = PinNow(); on = Vector3D.Dot(_con.GetPosition() + _n * _face - m.Translation, m.Forward) > 6; }
            if (_con.Enabled != on) _con.Enabled = on;
            _magOff = !on;
        }
        bool _magOff;

        // Out of the corridor again; every approach counts once.
        void GiveUp(string why)
        {
            if (_back) return;
            _back = true; _stT = _time; _tries++;
            _why = why;
        }

        // No port to fly to: stands still, beside the base as she moves.
        void Hold()
        {
            Drive((DockAge < 30 ? DockSpeed : Vector3D.Zero) - _v);
            Aim(_n, Vector3D.Zero);
        }

        // Velocity of a point that moves with the port of this manoeuvre.
        Vector3D PointV(MatrixD port, Vector3D p) { return _pv + _pw.Cross(p - port.Translation); }

        // On the axis of the port, outside the sphere around the base.
        double StandDist(MatrixD port)
        {
            // At least the ship itself and the way it needs to stop from CorridorSpeed.
            double least = _hull + CorridorSpeed * CorridorSpeed / (2 * LaneBrake);
            if (!_ballKnown) return least;
            Vector3D o = port.Translation - BallNow();
            double r = _ballR + Clearance + _hull + 7, b = Vector3D.Dot(o, port.Forward), s = b * b - o.LengthSquared() + r * r;
            return Math.Max(least, s > 0 ? -b + Math.Sqrt(s) : 0);
        }

        // m/s2 it brakes with: far away, and in front of the port. Parts of what the weakest side of the ship gives, so it holds however the ship is turned.
        double Plan { get { return 0.55 * _acc; } }
        double LaneBrake { get { return Math.Max(0.02, Math.Min(0.4, 0.25 * _acc)); } }

        // Flies along the axis of the port, connector first to the port. True at the outer end.
        bool Corridor(bool leave)
        {
            MatrixD port = PinNow();
            Vector3D f = port.Forward, up = Perp(Vector3D.TransformNormal(_upLocal, port), f);
            // Where the centre of mass has to be for the two connectors to meet.
            Vector3D c = Ok(_con) ? _con.GetPosition() + _n * _face - _p : _n * 2;
            Vector3D goal = port.Translation + f * Vector3D.Dot(c, _n) - up * Vector3D.Dot(c, _g) + f.Cross(up) * Vector3D.Dot(c, _n.Cross(_g));
            Vector3D x = _p - goal, u = _v - PointV(port, goal);
            double d = Vector3D.Dot(x, f);
            // The last metres brisker: a few cm off, a weak push hardly moves it.
            bool near = !leave && d < 6;
            if (near) _tau = LaneTau;
            Vector3D lat = x - f * d, side = lat * (near ? -0.8 : -0.4);
            double off = lat.Length(), l = side.Length(), lean = Vector3D.Dot(_n, -f), want;
            if (l > 1) side /= l;
            _dbg = "";
            if (leave)
            {
                // Out it keeps the turn it has: turning inside the port would hit its walls.
                Aim(d < 3 ? _n : -f, d < 3 ? Vector3D.Zero : up);
                if (PinAge < 3 && _pBar.Y > Vector3D.Dot(_p - port.Translation, f))
                {
                    // The way out is barred: stands still beside the base until it is free.
                    _why = "czekam: droga od portu zaslonieta";
                    Drive(side - u);
                    return false;
                }
                if (_why.StartsWith("czekam")) _why = "";
                want = d < 3 ? 1.5 : CorridorSpeed;
                Drive(f * Math.Min(want, 0.6 + _acc * (_time - _stT)) + side - u);
                return Vector3D.Dot(_p - port.Translation, f) > StandDist(port) - 1;
            }
            Aim(-f, up);
            // Gentle braking on the last 6 m: real speed runs about a second behind the wanted one, and it has to be centred by then.
            want = -Math.Min(CorridorSpeed, Math.Sqrt(TouchSpeed * TouchSpeed + 2 * Math.Min(0.15, 0.2 * _acc) * Math.Max(0, Math.Min(d, 6) - 1.5) + 2 * LaneBrake * Math.Max(0, d - 6)));
            // Not in line yet: wait there. The room for error shrinks towards the port.
            // 2 m before the port it stops until it is centred: a block may stand right beside the last metres.
            double tol = d > 2.5 ? 0.15 + 0.05 * d : 0.12, roll = Vector3D.Dot(_g, up);
            bool held = Ok(_con) && _con.Status == MyShipConnectorStatus.Connectable;
            _lined = off < tol && lean > 0.995 && (d > 8 || roll > 0.99);
            // Nearly in line, without a break: after 4 s of that on it goes all the same, the magnet forgives that much.
            _offT = !_lined && off < 0.3 && lean > 0.98 && roll > 0.98 ? _offT + _dt : 0;
            bool go = _lined || _offT > 4;
            _dbg = "Podejscie: " + d.ToString("0.00") + " m do czola, bok " + off.ToString("0.00") + " m, kat " + (Math.Acos(Math.Min(1, lean)) * 57.3).ToString("0.0")
                + ", obrot " + (Math.Acos(MathHelper.Clamp(roll, -1, 1)) * 57.3).ToString("0.0") + (held ? ", MAGNES" : go ? ", w osi" : ", ustawiam sie");
            if (held) { Drive(side - u); return false; }     // the magnet of the port has it: Step locks it, nothing calls it off
            // Not in line: it waits there, never backs away. Seen in the game: with a tighter limit it hung 2 m before the port for good.
            if (!go) want = 0;
            else
            {
                if (!_lined) want = -0.1;
                // From the face on slowly, until the connector says that the port is near: where the magnet of an inset port
                // catches is not known for sure.
                if (d < 0.5) want = Math.Max(want, -0.15);
                if (d < -PastFace) want = 0;
            }
            // On the last 6 m: time without getting 3 cm closer while it wants to go on. Under a metre: time of waiting.
            bool moving = want < 0;
            if (d >= 6) { _missT = 0; _bestD = d; }
            else if (moving)
            {
                if (d < _bestD - 0.03) { _bestD = d; _missT = 0; } else _missT += _dt;
                if (_missT > 2 && d < 0.5) want = 0;         // stopped by the port itself: no pushing, out and again
            }
            _stallT = d < 1 && !moving ? _stallT + _dt : 0;
            Drive(f * want + side - u);
            if (_missT > 5 || _stallT > 15 || _time - _stT > 180) GiveUp("poprawiam podejscie nr " + (_tries + 2));
            return false;
        }

        // ---------- flying ----------

        // To a point that moves with velocity pv, round the base.
        void GoTo(Vector3D q, Vector3D pv)
        {
            Vector3D e = q - _p;
            double d = e.Length(), a = Plan, lag = 1.5;
            double sp = Math.Min(Cruise, Math.Sqrt(a * a * lag * lag + 2 * a * d) - a * lag);
            Vector3D want = d > 0.01 ? e / d * sp : Vector3D.Zero;
            // Round the base also when she is silent: by the last she said.
            Vector3D go = want + pv;
            Drive((DockHasPort ? Round(go, d, DockBall, DockBallR + Clearance + _hull, DockSpeed) : _ballKnown ? Round(go, d, BallNow(), _ballR + Clearance + _hull, BallVel()) : go) - _v);
        }

        // Turns a wanted velocity aside when it leads through a sphere at c that moves with velocity bv.
        Vector3D Round(Vector3D vel, double ahead, Vector3D c, double R, Vector3D bv)
        {
            Vector3D w = vel - bv, q = _p - c;
            double dist = q.Length(), s = w.Length();
            if (dist < 1 || s < 0.01) return vel;
            Vector3D qn = q / dist, wn = w / s;
            if (dist < R - 4) return Vector3D.Dot(qn, wn) > 0.3 ? vel : bv + qn * 3;   // inside the sphere: straight out first
            double along = -Vector3D.Dot(q, wn);
            if (along <= 0 || along > ahead) return vel;
            Vector3D miss = q + wn * along;
            if (miss.Length() >= R) return vel;
            Vector3D m = miss.Length() > 0.5 ? miss : Vector3D.CalculatePerpendicularVector(qn);
            m = Perp(m, qn);
            double sin = Math.Min(1, R / dist), cos = Math.Sqrt(1 - sin * sin);
            double slow = dist < 3 * R ? Math.Min(s, Math.Max(3, Math.Sqrt(Plan * R))) : s;
            return bv + (m * sin - qn * cos) * slow;
        }

        // Thrust that works off the velocity error dv.
        void Drive(Vector3D dv)
        {
            _wish = dv + _v;
            Vector3D a = dv / _tau;
            // The game holds a ship that stands still against a weak push: a short stronger one gets it going.
            double wish = _wish.Length();
            if (_v.Length() < 0.01 && wish > 0.01 && _time >= _kickT) _kickT = _time + 0.15;
            if (_time < _kickT && a.Length() < Kick && wish > 0.01) a = Vector3D.Normalize(_wish) * Kick;
            for (int k = 0; k < 6; k++)
            {
                double need = Vector3D.Dot(a, _dir[k]) * _mass;
                _push[k] = need > 0 && _force[k] > 0 ? Math.Min(MaxPush, need / _force[k]) : 0;
            }
            if (_set.Count != _thr.Count) Thrusters();       // looked up anew in this run
            // No thruster is left without an override: the game gives those to the keys of whoever is seated and to the dampeners,
            // with full thrust against the script. (ControlThrusters of the cockpit is no way: switched off it stops the overrides as well.) The hydrogen ones are off.
            for (int i = 0; i < _thr.Count; i++)
            {
                float o = (float)_push[_side6[i]], was = _set[i];
                if (o < 0.002f) o = Grip;
                // Every change goes over the network: skip the tiny ones, but none from zero.
                if (Math.Abs(was - o) <= 0.004f && was > 0 || !Ok(_thr[i])) continue;
                _thr[i].ThrustOverridePercentage = o; _set[i] = o;
            }
        }

        // Turns the connector to dir and, when given, the top of the drone to up.
        // nose: not the connector but the front of the Remote Control, for a long way (no up then).
        void Aim(Vector3D dir, Vector3D up, bool nose = false)
        {
            Vector3D n = nose ? _dir[5] : _n;
            Vector3D x = n.Cross(dir); double s = x.Length(), c = Vector3D.Dot(n, dir), ang = Math.Atan2(s, c);
            Vector3D w = s > 1e-6 ? x / s * Rate(ang) : c < 0 ? (nose ? _dir[2] : _g) * Rate(Math.PI) : Vector3D.Zero;
            if (!nose && up != Vector3D.Zero && ang < 0.8)
            {
                Vector3D p = Perp(up, _n);
                w += _n * Rate(Math.Atan2(Vector3D.Dot(_g.Cross(p), _n), Vector3D.Dot(_g, p)));
            }
            // Never quite zero. The game puts a slow ship to sleep unless a gyro override turns it, and thrusters do not move a sleeping one.
            // To and fro, less than 0.1 degree.
            if (w.Length() < 0.001) w = _n * ((long)_time % 2 == 0 ? 0.001 : -0.001);
            w *= AttitudeSign;
            // The same as before: nothing to tell.
            float gx = (float)Vector3D.Dot(w, _dir[0]), gy = (float)Vector3D.Dot(w, _dir[2]), gz = (float)Vector3D.Dot(w, _dir[4]);
            if (Math.Abs(gx - _gx) < 0.0005f && Math.Abs(gy - _gy) < 0.0005f && Math.Abs(gz - _gz) < 0.0005f) return;
            _gx = gx; _gy = gy; _gz = gz;
            for (int i = 0; i < _gyros.Count; i++)
            {
                var g = _gyros[i];
                if (!Ok(g)) continue;
                Vector3D l = Vector3D.TransformNormal(w, MatrixD.Transpose(g.WorldMatrix));
                g.Pitch = (float)l.X; g.Yaw = (float)l.Y; g.Roll = (float)l.Z;
                g.GyroOverride = true;
            }
        }

        static double Rate(double ang) { return MathHelper.Clamp(ang * 1.5, -0.7, 0.7); }

        // v without its part along unit, normalised.
        static Vector3D Perp(Vector3D v, Vector3D unit)
        {
            Vector3D r = v - unit * Vector3D.Dot(v, unit);
            return r.LengthSquared() > 1e-8 ? Vector3D.Normalize(r) : Vector3D.CalculatePerpendicularVector(unit);
        }

        // ---------- panel ----------

        string Now { get { return _st == St.Doomed && Cant() == NoSide ? "CZEKA NA RATUNEK" : Names[(int)_st]; } }

        void Tell()
        {
            _sb.Clear();
            _sb.Append(_hold ? "PILOT: " : "DRON OBRONNY: ").Append(Now).Append('\n');
            if (_st == St.Home && _homeWhy.Length > 0) _sb.Append("Powod: ").Append(_homeWhy).Append('\n');
            if (_why.Length > 0) _sb.Append(_why).Append('\n');
            _sb.Append("Bateria ").Append((_charge * 100).ToString("0")).Append("%  Amunicja ").Append(_ammo).Append(", w tym dziala ").Append(_shots).Append('\n');
            _sb.Append("Silnik H2: ").Append(EngText()).Append('\n');
            string got = Got();
            if (got.Length > 0) _sb.Append("Zapas: ").Append(got).Append('\n');
            if (_engDead) _sb.Append("BRAK ZASILANIA: silnik H2 niedostepny\n");
            _sb.Append("Wrog: ").Append(_foe ? "TAK" : "nie").Append('\n');
            _sb.Append(DockRadioText()).Append('\n').Append(LaserText()).Append("\nRadio: ").Append(_range == QuietRange ? "cisza (laser)" : _range + " m").Append('\n');
            if (_st == St.Dock && _dbg.Length > 0) _sb.Append(_dbg).Append('\n');
            string miss = (_rc == null ? "Remote Control, " : "") + (_con == null ? "connector, " : "") + (_offs.Count == 0 ? "AI Offensive, " : "") + (_moves.Count == 0 ? "AI Flight, " : "")
                + (_guns.Count == 0 ? "dziala, " : "") + (_heads.Count == 0 ? "warhead, " : "") + (_ants.Count == 0 ? "antena, " : "") + (_sensOk ? "" : "sensor, ");
            if (_aiBad) _sb.Append("Wlacz recznie AI Behavior w blokach AI\n");
            if (miss.Length > 0) _sb.Append("Brak: ").Append(miss.TrimEnd(',', ' ')).Append('\n');
            if (_hurt > 0) _sb.Append("Uszkodzone (").Append(_hurt).Append("): ").Append(_hurtTxt).Append(_hurt > 4 ? ", ..." : "").Append('\n');
            string fix = FixText();
            if (fix.Length > 0) _sb.Append(fix).Append('\n');
            string t = _sb.ToString();
            if (t == _panel) return;
            _panel = t;
            if (_scr != null) _scr.WriteText(t);
        }

        // ---------- the icon screens of the cockpit ----------

        static readonly Color CGreen = new Color(60, 220, 90), CYellow = new Color(255, 200, 40), CRed = new Color(255, 60, 45), CBlue = new Color(70, 190, 255),
            CWhite = new Color(220, 230, 235), CGray = new Color(110, 120, 125), CDark = new Color(35, 40, 45);
        const string Item = "MyObjectBuilder_", Hydro = "IconHydrogen";
        readonly int[] _hudNo = { ScrFlight, ScrEnergy, ScrGas };
        readonly List<KeyValuePair<int, IMyTextSurface>> _huds = new List<KeyValuePair<int, IMyTextSurface>>();     // those that are there: place in _hudNo, screen
        int _hudAt;                            // screens drawn so far: whose turn it is
        double _hudT = -1e9;                   // when the last one was drawn
        int _hudLeft;                          // screens that still show more than DRON
        // The one being drawn, its visible part, and the height of a title.
        IMyTextSurface _s;
        MySpriteDrawFrame _f;
        float _sx, _sy, _sw, _sh, _top;

        // One screen, the next in turn, two a second while somebody is seated: more would leave the rays of the cameras no run.
        // When he has got up, each once more with nothing but DRON; with nobody seated there is nothing to draw. false: none is due.
        bool Screen()
        {
            int n = _huds.Count;
            if (n == 0 || !Ok(_cab)) _hudLeft = 0; else if (_sits) _hudLeft = n;
            // The last question: not in the run in which the command skaner has drawn (Frame).
            if (_hudLeft == 0 || _time - _hudT < 0.49 || _drawT > _time + 0.48) return false;
            if (!_sits) _hudLeft--;
            _hudT = _time;
            Hud(_hudAt++ % n);
            return true;
        }

        void Hud(int i)
        {
            _s = _huds[i].Value;
            Prepare(_s);
            Vector2 at = (_s.TextureSize - _s.SurfaceSize) / 2, size = _s.SurfaceSize;
            _sx = at.X; _sy = at.Y; _sw = size.X; _sh = size.Y; _top = _sh * 0.18f;
            _f = _s.DrawFrame();
            if (_hudAt / _huds.Count % 2 == 1) _f.Add(new MySprite());      // see ScanDraw
            if (!_sits) Title("DRON", CGray);
            else if (_huds[i].Key == 0) HudFlight(); else if (_huds[i].Key == 1) HudEnergy(); else HudGas();
            _f.Dispose();
        }

        void HudFlight()
        {
            var foe = Nearest();
            Title((_hold ? "PILOT: " : "AUTO: ") + Now, foe != null ? CRed : CGreen);
            Line(0, "", "predkosc", CWhite, _v.Length().ToString("0.0") + " m/s");
            // The dampeners brake each way by itself, with the thrusters against it (_dir: pairs of opposites).
            double way = 0;
            for (int k = 0; k < 6; k++)
            {
                double v = Vector3D.Dot(_v, _dir[k]);
                if (v > 0.1) way += Math.Pow(_force[k ^ 1] > 0 ? v * v * _mass / 2 / _force[k ^ 1] : 1e9, 2);
            }
            way = Math.Sqrt(way);
            Line(1, "", "hamowanie", way < 1e9 ? CGreen : CRed, way < 1e9 ? Num(way) + " m" : "NIEMOZLIWE");
            Line(2, "", "wrog", foe != null ? CRed : CGray, (foe != null ? Num(Far(foe)) + " m" : "brak") + ", kontakty " + _contacts.Count);
            Line(3, Item + "AmmoMagazine/LargeCalibreAmmo", "dziala", Level(_shots, LowShots), _shots.ToString());
        }

        void HudEnergy()
        {
            Title(_sensOk ? "ENERGIA" : "BEZ CZUJNIKA", _sensOk ? CBlue : CYellow);      // nobody but who sits is seen
            Line(0, "IconEnergy", "", Level(_charge, HomeCharge), Pct(_charge), _charge);
            Line(1, Item + "Component/Reactor", "reaktory", _reacOn ? CGreen : CGray, _reacOn ? "wl" : _reacUp ? "czeka" : _reacs.Count > 0 ? "wyl" : "-");
            Line(2, Item + "Ingot/Uranium", "uran", Level(_uran, LowUran), Num(_uran) + " kg");
            Line(3, Hydro, "silnik", _engDead ? CRed : _engOn ? CYellow : CGray, EngText());
        }

        string EngText() { return _engDead ? "NIEDOSTEPNY" : _engOn ? "PRACUJE" : "wyl"; }

        void HudGas()
        {
            Title(Attached ? "ZADOKOWANY" : DockHasPort ? "PORT: " + Num(Vector3D.Distance(_p, _dpMsg.Item1.Translation)) + " m" : "PORT: -", CBlue);
            Tile(0, Hydro, Level(_h2, LowGas), Pct(_h2), _h2);
            Tile(1, "IconOxygen", Level(_o2, LowGas), Pct(_o2), _o2);
            Tile(2, Item + "Ore/Ice", _ice >= IceMin ? CWhite : CYellow, Num(_ice) + " kg");
            Tile(3, "Danger", _hurt == 0 ? CGreen : Lame ? CRed : CYellow, _hurt.ToString());
            Tile(4, Item + "PhysicalGunObject/WelderItem", _nhWho != 0 ? CBlue : _nhWant ? CYellow : CGray, _nhWho != 0 ? _time - _fxWorkT < 10 ? "spawa" : "leci" : _nhWant ? "wzywa" : "-");
            Tile(5, Item + "Component/RadioCommunication", LaserOn ? CGreen : _llFree ? CGray : CYellow, LaserOn ? "laser" : _llFree ? "wolny" : "brak");
        }

        void Title(string t, Color c)
        {
            Pic(Square, _sx + _sw / 2, _sy + _top / 2, _sw * 0.98f, _top * 0.9f, c);
            Txt(t, _sx + _sw / 2, _sy + _top / 2, _sw * 0.92f, _top * 0.8f, Color.Black);
        }

        // Row 0..3 under the title: icon, label, value; with a ratio a bar in the middle.
        void Line(int row, string icon, string label, Color c, string text, double ratio = -1)
        {
            float h = (_sh - _top) / 4, y = _sy + _top + h * (row + 0.5f), pad = _sw * 0.03f, x = _sx + pad, end = _sx + _sw - pad, ic = h * 0.75f;
            if (icon != "") { Pic(icon, x + ic / 2, y, ic, ic, CWhite); x += ic + pad; }
            if (label != "") x += Txt(label, x, y, _sw * 0.33f, h * 0.5f, CGray, TextAlignment.LEFT) + pad;
            float w = ratio < 0 ? end - x : _sw * 0.3f, bar = end - w - pad - x, on = bar * (float)ratio;
            Txt(text, end, y, w, h * 0.68f, c, TextAlignment.RIGHT);
            if (ratio < 0) return;
            Pic(Square, x + bar / 2, y, bar, h * 0.42f, CDark);
            Pic(Square, x + on / 2, y, on, h * 0.42f, c);
        }

        // Tile 0..5 under the title, 3 in a row: icon over value; a ratio fills it like a tank.
        void Tile(int n, string icon, Color c, string text, double ratio = 0)
        {
            float w = _sw / 3, h = (_sh - _top) / 2, x = _sx + w * (n % 3 + 0.5f), y = _sy + _top + h * (n / 3), full = h * 0.95f, on = full * (float)Math.Max(0, ratio), ic = Math.Min(h * 0.5f, w * 0.6f);
            Pic(Square, x, y + h / 2, w * 0.95f, full, CDark);
            Pic(Square, x, y + (h + full - on) / 2, w * 0.95f, on, new Color(c.R / 3, c.G / 3, c.B / 3));
            Pic(icon, x, y + h * 0.32f, ic, ic, CWhite);
            Txt(text, x, y + h * 0.76f, w * 0.9f, h * 0.38f, c);
        }

        void Pic(string sprite, float x, float y, float w, float h, Color c) { Box(_f, sprite, new Vector2(x, y), w, h, c); }

        // Fitted into w x h, its middle at the height y; returns its width.
        float Txt(string t, float x, float y, float w, float h, Color c, TextAlignment a = TextAlignment.CENTER)
        {
            Vector2 one = _s.MeasureStringInPixels(_sb.Clear().Append(t), "White", 1);
            float k = Math.Min(w / Math.Max(1, one.X), h / Math.Max(1, one.Y));
            _f.Add(new MySprite(SpriteType.TEXT, t, new Vector2(x, y - one.Y * k / 2), null, c, "White", a, k));
            return one.X * k;
        }

        // Red below low, yellow below twice as much; below 0: there is no such thing aboard.
        static Color Level(double x, double low) { return x < 0 ? CGray : x < low ? CRed : x < low * 2 ? CYellow : CGreen; }
        static string Num(double x) { return x.ToString("0"); }
        static string Pct(double x) { return x < 0 ? "-" : Num(x * 100) + "%"; }

        //Copy to here
    }
}
