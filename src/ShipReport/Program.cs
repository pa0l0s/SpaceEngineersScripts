using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Sandbox.ModAPI.Ingame;
using SpaceEngineers.Game.ModAPI.Ingame;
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
        // ShipReport: what the ship can do. Run = count again. The report is on the screen of the programmable block and in the console (Echo).
        // It reads only, it changes no other block. Argument: a number = hold that page, auto = turn the pages again.
        // =====================================================================

        // ------- CONFIG -------
        // The same six can be changed in Custom Data of the programmable block; the script writes the lines there when it is empty.
        const double CfgUran = 100;      // Uran: kg of uranium assumed on the ship
        const double CfgMinuty = 30;     // Minuty: length of the long burn and of the long fire, minutes
        const double CfgCiag = 100;      // Ciag: % of that time with full thrust ahead, for the supplies; at top speed a ship needs none
        const double CfgPredkosc = 100;  // Predkosc: top speed in m/s; the game does not tell scripts the limit of the server
        const double CfgGestosc = 2.7;   // Gestosc: kg in one liter of cargo; 2.7 = ore
        const double CfgMasa = 0;        // Masa: t of the empty ship; only needed while it is joined to a station, which has no mass in the game. 0 = ask the game
        const int PageRuns = 5;          // a page stays for so many times 1.7 s
        const int Columns = 44;          // width of the report in letters
        // ----------------------

        // Values that the game does not give to scripts, from its own files (version of 2027-01-01). A server with mods may have others.
        const double H2PerIce = 20;          // L of hydrogen from 1 kg of ice
        const double UraniumMWh = 1;         // MWh from 1 kg of uranium
        const double EngineLitres = 100;     // L/s of hydrogen for 1 MW from a hydrogen engine
        const double ProtoLitres = 2.5;      // the same for the prototech one
        const double Charging = 0.8;         // part of the power that stays in a battery, a railgun or a jump drive
        const double ProtoCharging = 0.9;    // the same for prototech

        class Gun
        {
            public string Key, Name, Ammo;
            public double Damage, Rpm, Burst, Reload, Range, PerMag, Cap, Draw, Delay;   // damage of a shot; m; rounds in a magazine; MWh for a shot; MW while it charges; s from the trigger to the shot
            public int Count, Front, Turrets;
            // s. Reloading comes in place of the pause after the last shot. A railgun loses its charge when the shell leaves, after the delay.
            public double Load { get { return Cap > 0 ? Cap / Draw / Charging * 3600 : 0; } }      // s of loading at full power
            public double Cycle { get { return Cap > 0 ? Math.Max(Delay + Load, Reload) : Reload > 0 ? (Burst - 1) * 60 / Rpm + Reload : Burst * 60 / Rpm; } }
            // Part of so many seconds in which a railgun loads: the last cycle may be cut short.
            public double Loading(double seconds)
            {
                double whole = Math.Floor(seconds / Cycle + 1e-6);
                return (whole * Load + Math.Min(Load, Math.Max(0, seconds - whole * Cycle - Delay))) / seconds;
            }
            // Shots of one gun in so many seconds. It starts loaded; the last burst may be cut short.
            public double Shots(double seconds)
            {
                if (Cap > 0) return Math.Max(0, Math.Ceiling((seconds - Delay) / Cycle - 1e-6));
                double whole = Math.Floor(seconds / Cycle + 1e-6);
                return whole * Burst + Math.Min(Burst, Math.Max(0, Math.Ceiling((seconds - whole * Cycle) * Rpm / 60 - 1e-6)));
            }
            public double Rate { get { return Burst / Cycle; } }                      // shots a second, reloading counted in
        }

        // Key is looked for in "type/subtype", from the top. Damage: against blocks = damage of the bullet, or explosion + what the shell goes through.
        // Reload 0 = the block never reloads (gatling gun, autocannon, interior turret); a launcher without a time in the files has 2 s.
        Gun[] Guns()
        {
            return new[]
            {
                G("LargeRailgun", "Railgun duzy", "LargeRailgunAmmo", 50000, 20, 1, 4, 2000, 1, 0.5, 38, 2),
                G("SmallRailgun", "Railgun maly", "SmallRailgunAmmo", 8000, 20, 1, 4, 1400, 1, 0.016, 3.6, 0.5),
                G("TorpedoLauncher", "Torpedy", "Torpedo", 3000, 6, 1, 30, 2000, 1, 0, 0),
                G("LargeCalibreTurret", "Artyleria wiez.", "LargeCalibreAmmo", 17500, 80, 2, 12, 2000, 1, 0, 0),
                G("LargeCalibreGun", "Artyleria", "LargeCalibreAmmo", 17500, 80, 1, 12, 2000, 1, 0, 0),
                G("LargeBlockMediumCalibreTurret", "Assault wiez.", "MediumCalibreAmmo", 4200, 180, 2, 6, 1400, 1, 0, 0),
                G("SmallBlockMediumCalibreTurret", "Assault wiez.m", "MediumCalibreAmmo", 4200, 200, 1, 6, 1400, 1, 0, 0),
                G("MediumCalibreGun", "Assault", "MediumCalibreAmmo", 4200, 200, 1, 6, 1400, 1, 0, 0),
                G("AutoCannonTurret", "Autocannon wiez.", "AutocannonClip", 500, 150, 16, 4, 800, 16, 0, 0),
                G("Autocannon", "Autocannon", "AutocannonClip", 500, 150, 16, 0, 800, 16, 0, 0),
                G("InteriorTurret", "Wiez. wewn.", "AntiPersonnelTurret_Mag", 250, 600, 1, 0, 800, 200, 0, 0),
                G("SmallGatlingTurret", "Gatling wiez.m", "NATO_25x184mm", 90, 700, 140, 6, 800, 140, 0, 0),
                G("SmallMissileTurret", "Rakiety wiez.m", "Missile200mm", 500, 90, 2, 6, 800, 1, 0, 0),
                G("LargeMissileLauncher", "Rakiety 19", "Missile200mm", 500, 100, 19, 4, 800, 1, 0, 0),
                G("LargeGatlingTurret", "Gatling wiez.", "NATO_25x184mm", 90, 700, 140, 4, 800, 140, 0, 0),
                G("LargeMissileTurret", "Rakiety wiez.", "Missile200mm", 500, 90, 6, 4, 800, 1, 0, 0),
                G("SmallGatlingGun", "Gatling", "NATO_25x184mm", 90, 700, 140, 0, 800, 140, 0, 0),
                G("SmallMissileLauncher", "Rakiety", "Missile200mm", 500, 50, 4, 2, 800, 1, 0, 0),
            };
        }

        static Gun G(string key, string name, string ammo, double damage, double rpm, double burst, double reload, double range, double perMag, double cap, double draw, double delay = 0)
        {
            return new Gun { Key = key, Name = name, Ammo = ammo, Damage = damage, Rpm = rpm, Burst = burst, Reload = reload, Range = range, PerMag = perMag, Cap = cap, Draw = draw, Delay = delay };
        }

        static readonly string[] Ways = { "przod", "tyl", "lewo", "prawo", "gora", "dol" };

        readonly MyDefinitionId _elId = MyDefinitionId.Parse("MyObjectBuilder_GasProperties/Electricity");
        readonly List<List<string>> _parts = new List<List<string>>();     // the report, one list for a section
        readonly List<string> _pages = new List<string>();
        List<string> _part, _bad;
        string _all = "";
        int _page, _held = -1, _runs;
        bool _count = true;

        double _uran = CfgUran, _minutes = CfgMinuty, _push = CfgCiag, _speed = CfgPredkosc, _density = CfgGestosc, _ownMass = CfgMasa;
        double _reactors, _engines, _sun, _batOut, _batCap;                 // MW; MWh

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update100;            // turns the pages; the counting is done once
        }

        public void Main(string argument, UpdateType source)
        {
            if ((source & UpdateType.Update100) == 0)
            {
                string a = (argument ?? "").Trim().ToLowerInvariant(); int n;
                if (int.TryParse(a, out n)) { _held = n - 1; _page = _held; }
                else if (a == "auto") _held = -1;
                else { _count = true; if (_held < 0) _page = 0; }
                _runs = 0;
            }
            else if (_held < 0 && ++_runs >= PageRuns) { _runs = 0; _page++; }
            if (_count) { _count = false; Count(); Pages(); }
            Show();
        }

        // ------------------------------------------------------------ text

        static string F(double v, string format) { return v.ToString(format, System.Globalization.CultureInfo.InvariantCulture); }

        static string N(double v)
        {
            double a = Math.Abs(v);
            return F(v, a >= 100 || a == 0 ? "0" : a >= 10 ? "0.#" : a >= 0.1 ? "0.##" : "0.####");
        }

        static string Time(double s)
        {
            if (double.IsNaN(s) || double.IsInfinity(s)) return "bez konca";
            if (s < 90) return N(s) + " s";
            if (s < 5400) s = Math.Round(s);
            if (s < 5400) return F(Math.Floor(s / 60), "0") + " min " + F(Math.Floor(s % 60), "0") + " s";
            return s < 172800 ? F(s / 3600, "0.#") + " h" : F(s / 86400, "0.#") + " dni";
        }

        static string Litres(double l) { return l >= 1e6 ? F(l / 1e6, "0.##") + " mln L" : l >= 1e4 ? F(l / 1e3, "0") + " tys. L" : F(l, "0") + " L"; }

        void Part(string title) { _part = new List<string> { "== " + title }; _parts.Add(_part); }
        void Say(string text) { _part.Add(text); }

        void Pages()
        {
            IMyTextSurface s = Me.GetSurface(0);
            s.ContentType = ContentType.TEXT_AND_IMAGE;
            s.Font = "Monospace";
            s.TextPadding = 1;
            s.Alignment = TextAlignment.LEFT;
            Vector2 one = s.MeasureStringInPixels(new StringBuilder("X"), "Monospace", 1);
            Vector2 room = s.SurfaceSize * 0.97f;
            float size = one.X > 0 ? room.X / (one.X * Columns) : 0.5f;
            int rows = one.Y > 0 ? Math.Max(8, (int)(room.Y / (one.Y * size))) : 18;
            s.FontSize = size;

            // A section stays on one page when it fits on one.
            _pages.Clear();
            var page = new List<string>();
            foreach (var part in _parts)
            {
                if (page.Count > 0 && page.Count + part.Count > rows - 1) { _pages.Add(string.Join("\n", page)); page.Clear(); }
                foreach (string line in part)
                {
                    if (page.Count >= rows - 1) { _pages.Add(string.Join("\n", page)); page.Clear(); }
                    page.Add(line.Length > Columns ? line.Substring(0, Columns) : line);
                }
            }
            if (page.Count > 0) _pages.Add(string.Join("\n", page));
            _all = string.Join("\n", _parts.Select(x => string.Join("\n", x)));
        }

        void Show()
        {
            if (_page >= _pages.Count || _page < 0) { _page = 0; _held = -1; }      // no such page: turn them again
            Me.GetSurface(0).WriteText("[" + (_page + 1) + "/" + _pages.Count + "] " + Me.CubeGrid.CustomName + "\n" + _pages[_page]);
            Echo(_all + "\n\nRun = policz od nowa, numer = strona, auto\nCPU " + F(Runtime.LastRunTimeMs, "0.00") + " ms, instrukcje " + Runtime.CurrentInstructionCount);
        }

        // ------------------------------------------------------------ settings

        void Settings()
        {
            if (string.IsNullOrWhiteSpace(Me.CustomData))
                Me.CustomData = "Uran=" + N(CfgUran) + "\nMinuty=" + N(CfgMinuty) + "\nCiag=" + N(CfgCiag) + "\nPredkosc=" + N(CfgPredkosc) + "\nGestosc=" + N(CfgGestosc) + "\nMasa=" + N(CfgMasa);
            _uran = CfgUran; _minutes = CfgMinuty; _push = CfgCiag; _speed = CfgPredkosc; _density = CfgGestosc; _ownMass = CfgMasa;
            foreach (string line in Me.CustomData.Split('\n'))
            {
                int e = line.IndexOf('='); double v;
                if (e < 1 || !double.TryParse(line.Substring(e + 1).Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) || v < 0) continue;
                switch (line.Substring(0, e).Trim().ToLowerInvariant())
                {
                    case "uran": _uran = v; break;
                    case "minuty": if (v > 0) _minutes = v; break;
                    case "ciag": _push = Math.Min(100, v); break;
                    case "predkosc": if (v > 0) _speed = v; break;
                    case "gestosc": _density = v; break;
                    case "masa": _ownMass = v; break;
                }
            }
        }

        // ------------------------------------------------------------ reading blocks

        // MW that a block takes: at most, and now. The type is looked for first: a block without electricity has no answer.
        void Draw(IMyTerminalBlock b, out double most, out double now)
        {
            most = now = 0;
            Sandbox.Game.EntityComponents.MyResourceSinkComponent s;
            if (b.Components == null || !b.Components.TryGet(out s)) return;
            foreach (var t in s.AcceptedResources)
                if (t == _elId) { most = s.MaxRequiredInputByType(_elId); now = s.CurrentInputByType(_elId); return; }
        }

        // MW of a source as it is built in the game, also when it has no fuel or is not welded to the end.
        double Gives(IMyPowerProducer b)
        {
            Sandbox.Game.EntityComponents.MyResourceSourceComponent s;
            if (b.Components != null && b.Components.TryGet(out s))
                foreach (var t in s.ResourceTypes)
                    if (t == _elId) return s.DefinedOutputByType(_elId);
            return b.MaxOutput;
        }

        // What a thruster takes is only in the text that the terminal shows: "...: 33.60 MW" or "...: 4.8 m\u00b3" (hydrogen, for a second).
        static bool Need(string info, out double megawatts, out double litres)
        {
            megawatts = litres = 0;
            foreach (string line in (info ?? "").Split('\n'))
            {
                string[] w = line.Trim().Split(' '); double v;
                if (w.Length < 2 || !double.TryParse(w[w.Length - 2].Replace(",", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) continue;
                switch (w[w.Length - 1])
                {
                    case "W": megawatts = v / 1e6; return true;
                    case "kW": megawatts = v / 1e3; return true;
                    case "MW": megawatts = v; return true;
                    case "GW": megawatts = v * 1e3; return true;
                    case "mL": litres = v / 1e3; return true;
                    case "cL": litres = v / 100; return true;
                    case "dL": litres = v / 10; return true;
                    case "L": litres = v; return true;
                    case "hL": litres = v * 100; return true;
                    case "m\u00b3":                         // what the game writes
                    case "m3": litres = v * 1000; return true;
                }
            }
            return false;
        }

        static int Way(MatrixD ship, Vector3D dir)
        {
            double f = dir.Dot(ship.Forward), r = dir.Dot(ship.Right), u = dir.Dot(ship.Up);
            double af = Math.Abs(f), ar = Math.Abs(r), au = Math.Abs(u);
            return af >= ar && af >= au ? (f > 0 ? 0 : 1) : ar >= au ? (r > 0 ? 3 : 2) : (u > 0 ? 4 : 5);
        }

        static double Three(double[] v) { return Math.Max(v[0], v[1]) + Math.Max(v[2], v[3]) + Math.Max(v[4], v[5]); }

        // ------------------------------------------------------------ power

        double Steady { get { return _reactors + _engines + _sun; } }

        // Is there enough power for so many MW? The batteries are taken as full.
        string Enough(double need)
        {
            if (need <= Steady) return "OK";
            if (need <= Steady + _batOut) return "OK z bat. " + Time(_batCap / (need - Steady) * 3600);
            return "BRAK " + N(need - Steady - _batOut) + " MW";
        }

        // kg of uranium in an hour at so many MW: sun first, then reactors.
        double Uranium(double need) { return Math.Min(Math.Max(0, need - _sun), _reactors) / UraniumMWh; }

        // MW that hydrogen engines give when sun and reactors are not enough.
        double Engines(double need) { return Math.Min(Math.Max(0, need - _sun - _reactors), _engines); }

        // Mean of what(MW) over a long fire, on top of so many MW. Railguns of one kind load together and then take nothing for a moment;
        // the two kinds have different times, so each state of one goes with each state of the other.
        double InFire(Gun[] guns, double need, Func<double, double> what, int from = 0)
        {
            for (int i = from; i < guns.Length; i++)
            {
                Gun g = guns[i];
                if (g.Count == 0 || g.Cap <= 0) continue;
                double share = g.Loading(_minutes * 60);
                return share * InFire(guns, need + g.Count * g.Draw, what, i + 1) + (1 - share) * InFire(guns, need, what, i + 1);
            }
            return what(need);
        }

        void Count()
        {
            Settings();
            _parts.Clear();
            _bad = new List<string>();
            _reactors = _engines = _sun = _batOut = _batCap = 0;

            var all = new List<IMyTerminalBlock>();
            GridTerminalSystem.GetBlocksOfType(all, b => b.IsSameConstructAs(Me));

            // The front is that of the main cockpit, then of any cockpit, then of a remote control.
            IMyShipController pilot = null; int best = -1;
            foreach (var b in all)
            {
                var c = b as IMyShipController;
                if (c == null) continue;
                int rank = (c.IsMainCockpit ? 4 : 0) + (c is IMyCockpit ? 2 : 0) + (c.CubeGrid == Me.CubeGrid ? 1 : 0);
                if (rank > best) { best = rank; pilot = c; }
            }
            MatrixD ship = (pilot ?? (IMyTerminalBlock)Me).WorldMatrix;
            if (pilot == null) _bad.Add("brak kokpitu: przod wg bloku PB");

            var guns = Guns();
            var ammo = new Dictionary<string, double>();
            var half = new List<string>();
            var space = new double[6]; var air = new double[6]; var mw = new double[6]; var h2 = new double[6];      // N in space, N in air, MW, L/s
            int thrusters = 0, gyros = 0, unknown = 0, unread = 0, jumps = 0, tanks = 0, engineCount = 0, reactorCount = 0;
            bool airOnly = false, docked = false;
            double restMost = 0, restNow = 0, engineLitres = 0, tank = 0, inTank = 0;
            double boxMax = 0, boxUsed = 0, content = 0, times = 0, uranium = 0, ice = 0;
            double jumpSum = 0, jumpMass = 0, jumpDraw = 0, jumpTime = 0;
            double left = 0, broken = 0, batFill = 0, batTime = 0;
            var items = new List<MyInventoryItem>();

            foreach (var b in all)
            {
                string type = b.BlockDefinition.TypeIdString, sub = b.BlockDefinition.SubtypeId ?? "", name = type.Replace("MyObjectBuilder_", "") + "/" + sub;
                if (!b.IsFunctional) { broken++; half.Add(b.CustomName); }

                for (int i = 0; i < b.InventoryCount; i++)
                {
                    var inv = b.GetInventory(i);
                    content += (double)inv.CurrentMass;
                    items.Clear();
                    inv.GetItems(items);
                    foreach (var it in items)
                    {
                        string what = it.Type.SubtypeId; double n = (double)it.Amount;
                        if (it.Type.TypeId.EndsWith("_AmmoMagazine")) { double had; ammo.TryGetValue(what, out had); ammo[what] = had + n; }
                        else if (what == "Uranium" && it.Type.TypeId.EndsWith("_Ingot")) uranium += n;
                        else if (what == "Ice") ice += n;
                    }
                }

                var box = b as IMyCargoContainer;
                if (box != null)
                {
                    var inv = box.GetInventory(0);
                    double max = (double)inv.MaxVolume;
                    boxMax += max; boxUsed += (double)inv.CurrentVolume;
                    // In the unmodified game a container holds its own box: that tells the multiplier of the server.
                    if (sub.Contains("Container"))
                    {
                        Vector3I d = box.Max - box.Min + 1;
                        times = Math.Max(times, max / (d.X * d.Y * d.Z * Math.Pow(box.CubeGrid.GridSize, 3)));
                    }
                }

                var thrust = b as IMyThrust;
                if (thrust != null)
                {
                    thrusters++;
                    bool gas = sub.Contains("Hydrogen"), atmo = sub.Contains("Atmospheric");
                    int way = Way(ship, thrust.WorldMatrix.Backward);
                    airOnly |= atmo;
                    space[way] += atmo ? 0 : thrust.MaxThrust;
                    air[way] += thrust.MaxThrust * (gas || atmo ? 1 : sub.Contains("Prototech") ? 0.3 : 0.2);      // at the ground of a planet with air
                    double m, l;
                    if (!Need(thrust.DetailedInfo, out m, out l)) unread++;
                    mw[way] += m; h2[way] += l;
                    continue;
                }

                var bat = b as IMyBatteryBlock;
                if (bat != null)
                {
                    double most, now, full = bat.MaxStoredPower / (sub.Contains("Prototech") ? ProtoCharging : Charging);
                    Draw(b, out most, out now);
                    if (most <= 0) most = Gives(bat);
                    _batOut += Gives(bat); _batCap += bat.MaxStoredPower;
                    batFill += full;
                    if (most > 0) batTime = Math.Max(batTime, full / most * 3600);          // never faster than its own input
                    continue;
                }

                var jump = b as IMyJumpDrive;
                if (jump != null)
                {
                    jumps++;
                    bool proto = sub.Contains("Prototech"), small = sub.StartsWith("Small");
                    double far = proto ? (small ? 500e3 : 6000e3) : 2000e3;             // m, and the kg it takes that far: not in the API
                    jumpSum += far; jumpMass += far * (proto ? (small ? 120e3 : 2500e3) : 1250e3);
                    double most, now;
                    Draw(b, out most, out now);
                    jumpDraw += most;
                    if (most > 0) jumpTime = Math.Max(jumpTime, jump.MaxStoredPower / (most * (proto ? ProtoCharging : Charging)) * 3600);
                    continue;
                }

                var gun = b as IMyUserControllableGun;
                if (gun != null)
                {
                    if (sub.Contains("Flare") || sub.Contains("Searchlight")) { }
                    else
                    {
                        Gun g = guns.FirstOrDefault(x => name.Contains(x.Key));
                        if (g == null) unknown++;
                        else
                        {
                            g.Count++;
                            var turret = b as IMyLargeTurretBase;
                            if (turret != null) g.Turrets++;
                            else if (Way(ship, b.WorldMatrix.Forward) == 0) g.Front++;
                            if (g.Cap > 0) continue;            // its power is counted with the fire, not with the rest
                        }
                    }
                }

                var source = b as IMyPowerProducer;
                if (source != null)
                {
                    double gives = Gives(source);
                    if (b is IMyReactor) { _reactors += gives; reactorCount++; }
                    else if (type.EndsWith("HydrogenEngine")) { _engines += gives; engineCount++; engineLitres += gives * (sub.Contains("Prototech") ? ProtoLitres : EngineLitres); }
                    else _sun += source.MaxOutput;              // sun and wind: what they give here and now
                }

                var gasTank = b as IMyGasTank;
                if (gasTank != null && sub.Contains("Hydrogen")) { tanks++; tank += gasTank.Capacity; inTank += gasTank.Capacity * gasTank.FilledRatio; }

                if (b is IMyGyro) gyros++;
                var plug = b as IMyShipConnector;
                if (plug != null && plug.Status == MyShipConnectorStatus.Connected) docked = true;
                var gear = b as IMyLandingGear;
                if (gear != null && gear.IsLocked) docked = true;
                var projector = b as IMyProjector;
                if (projector != null && projector.IsProjecting) left = Math.Max(left, projector.RemainingBlocks);

                var works = b as IMyFunctionalBlock;
                if (works == null || works.Enabled)
                {
                    double most, now;
                    Draw(b, out most, out now);
                    restMost += most; restNow += now;
                }
            }

            // ---- mass: empty, now, full. In physics the cargo weighs less (the multiplier of inventories), for a jump it counts whole.
            if (times <= 0) times = 1;
            double empty = 0, load = content;
            bool station = Me.CubeGrid.IsStatic;
            if (_ownMass > 0) empty = _ownMass * 1000;
            else if (pilot != null && !station)
            {
                var m = pilot.CalculateShipMass();
                empty = m.BaseMass;
                load = Math.Max(0, m.TotalMass - m.BaseMass);
                if (m.PhysicalMass - m.BaseMass > 100) times = load / (m.PhysicalMass - m.BaseMass);
            }
            double room = Math.Max(0, boxMax - boxUsed) * 1000 * _density;      // kg that still go into the containers
            double[] kg = { empty, empty + load / times, empty + (load + room) / times };
            double[] jumpKg = { empty, empty + load, empty + load + room };
            bool weighed = empty > 0;

            Part("MASA");
            if (weighed)
            {
                Say("pusty " + N(kg[0] / 1000) + " t, teraz " + N(kg[1] / 1000) + " t");
                Say("pelny " + N(kg[2] / 1000) + " t (do lotu)");
                if (times > 1.05) Say("do skoku pelny " + N(jumpKg[2] / 1000) + " t");
            }
            else Say("nieznana: wpisz Masa= (t) w Custom Data");

            Part("PRZYSPIESZENIE m/s2, KOSMOS");
            Accelerations(space, kg, weighed);
            if (airOnly) { Part("PRZYSPIESZENIE m/s2, PRZY ZIEMI (bez g)"); Accelerations(air, kg, weighed); }

            if (weighed)
            {
                Part("HAMOWANIE Z " + N(_speed) + " m/s (kosmos)");
                if (space[1] > 0) for (int i = 0; i < 3; i += 2) Say((i == 0 ? "pusty " : "pelny ") + N(_speed * _speed * kg[i] / 2 / space[1]) + " m, " + Time(_speed * kg[i] / space[1]));
                else Say("brak ciagu do tylu");

                Part("UDZWIG (ciag do gory)");
                Lift("Ziemia ", air[4], 9.81, kg, times, load + room);
                Lift("Mars   ", air[4], 0.9 * 9.81, kg, times, load + room);
                Lift("Ksiezyc", space[4], 0.25 * 9.81, kg, times, load + room);
            }

            // ---- power
            double ahead = mw[0], three = Three(mw);
            Part("PRAD");
            Say("reaktory " + N(_reactors) + " MW, silniki H2 " + N(_engines) + " MW");
            Say("baterie " + N(_batOut) + " MW / " + N(_batCap) + " MWh" + (_sun > 0 ? ", slonce " + N(_sun) : ""));
            Say("bloki: teraz " + N(restNow) + " MW, max " + N(restMost) + " MW");
            Say("silniki: przod " + N(ahead) + ", 3 osie " + N(three) + " MW");
            Say("bloki max:       " + Enough(restMost));
            Say("+ ciag przod:    " + Enough(restMost + ahead));
            Say("+ ciag w 3 osie: " + Enough(restMost + three));
            if (_batCap > 0 && Steady > restNow)
                Say("ladowanie baterii " + Time(Math.Max(batTime, batFill / (Steady - restNow) * 3600)));

            if (reactorCount > 0)
            {
                Part("URAN");
                Say("na pokladzie " + N(uranium) + " kg, licze tez " + N(_uran) + " kg");
                UraniumLine("postoj (pobor teraz)", restNow, uranium);
                if (Three(h2) > 0) Say(" = lot na samym H2");
                if (ahead > 0) UraniumLine("ciag przod + bloki max", restMost + ahead, uranium);
                UraniumLine("reaktory na 100%", _sun + _reactors, uranium);
            }

            if (tank > 0 || Three(h2) > 0)
            {
                Part("WODOR");
                Say("zbiorniki " + Litres(tank) + ", jest " + N(tank > 0 ? inTank / tank * 100 : 0) + "%");
                if (ice > 0) Say("lod " + N(ice / 1000) + " t = jeszcze " + Litres(ice * H2PerIce));
                if (h2[0] > 0) Say("pelne: ciag przod  " + Time(tank / h2[0]));
                if (h2[4] > 0) Say("pelne: ciag gora   " + Time(tank / h2[4]));
                if (Three(h2) > 0) Say("pelne: ciag 3 osie " + Time(tank / Three(h2)));
                if (engineLitres > 0) Say("pelne: silniki H2 100% " + Time(tank / engineLitres));
                if (weighed && h2[0] > 0 && space[0] > 0)
                {
                    for (int i = 0; i < 3; i += 2)
                    {
                        double go = _speed * kg[i] / space[0] * h2[0], stop = _speed * kg[i] / space[1] * h2[1];
                        Say((i == 0 ? "pusty" : "pelny") + ": delta-v " + N(space[0] / kg[i] * tank / h2[0]) + " m/s, " + (space[1] > 0 ? "0-" + N(_speed) + "-0 x" + F(Math.Floor(tank / (go + stop)), "0") : "bez hamowania"));
                    }
                }
            }

            Part("CARGO");
            Say(N(boxMax) + " m3, zajete " + N(boxMax > 0 ? boxUsed / boxMax * 100 : 0) + "%, mnoznik x" + N(times));
            Say("pelne = " + N(boxMax * _density) + " t przy " + N(_density) + " kg/L");

            if (jumps > 0)
            {
                Part("SKOK: " + jumps + " naped(y)");
                if (weighed)
                    for (int i = 0; i < 3; i++) Say((i == 0 ? "pusty " : i == 1 ? "teraz " : "pelny ") + N(Math.Min(jumpSum, jumpMass / jumpKg[i]) / 1000) + " km");
                Say("ladowanie " + Time(jumpTime) + " przy " + N(jumpDraw) + " MW");
                Say("+ bloki max: " + Enough(restMost + jumpDraw));
            }

            Firepower(guns, ammo, restMost, ahead);
            Supplies(guns, ammo, restMost, ahead, uranium, h2[0], engineLitres, inTank, tank, ice);

            // ---- what is missing
            if (station) _bad.Add("statek jest czescia stacji");
            if (docked && !station) _bad.Add("dok/podwozie: masa moze byc z doczepionym");
            if (left > 0) _bad.Add("projekcja: brakuje " + N(left) + " blokow");
            if (broken > 0) _bad.Add("niedospawane/uszkodzone: " + N(broken));
            for (int i = 0; i < half.Count && i < 5; i++) _bad.Add("  " + half[i]);
            for (int i = 0; i < 6; i++) if (space[i] + air[i] <= 0) _bad.Add("brak ciagu: " + Ways[i]);
            if (gyros == 0) _bad.Add("brak zyroskopow");
            if (Three(h2) > 0 && tank <= 0) _bad.Add("silniki H2 bez zbiornika");
            if (reactorCount > 0 && uranium <= 0) _bad.Add("reaktory bez uranu");
            if (Steady + _batOut <= 0) _bad.Add("brak zrodla pradu");
            if (unread > 0) _bad.Add("nieznany pobor silnikow: " + unread);
            if (unknown > 0) _bad.Add("bron spoza tabelki: " + unknown);
            Part(_bad.Count == 0 ? "BRAKI: zadnych" : "BRAKI I UWAGI");
            foreach (string s in _bad) Say("- " + s);
            Say("silniki " + thrusters + ", zyro " + gyros + ", reaktory " + reactorCount + ", zb. H2 " + tanks);
        }

        void Accelerations(double[] force, double[] kg, bool weighed)
        {
            Say("        pusty  teraz  pelny     MN");
            for (int i = 0; i < 6; i++)
            {
                string line = Ways[i].PadRight(6);
                for (int k = 0; k < 3; k++) line += (weighed ? N(force[i] / kg[k]) : "-").PadLeft(7);
                Say(line + N(force[i] / 1e6).PadLeft(7));
            }
        }

        void Lift(string place, double force, double g, double[] kg, double times, double most)
        {
            double can = (force / g - kg[0]) * times;
            Say(place + " pusty " + N(force / g / kg[0]) + "x, " + (can <= 0 ? "NIE WZLECI" : can >= most ? "pelny OK " + N(force / g / kg[2]) + "x" : "max " + N(can / 1000) + " t ladunku"));
        }

        void UraniumLine(string what, double need, double aboard)
        {
            double hour = Uranium(need);
            Say(what + ": " + N(need) + " MW");
            Say(" " + N(hour) + " kg/h, " + N(_minutes) + " min = " + N(hour * _minutes / 60) + " kg");
            if (hour > 0) Say(" " + N(aboard) + " kg: " + Time(aboard / hour * 3600) + ", " + N(_uran) + " kg: " + Time(_uran / hour * 3600));
        }

        void Firepower(Gun[] guns, Dictionary<string, double> ammo, double rest, double ahead)
        {
            if (guns.All(g => g.Count == 0)) return;
            Part("BRON (obrazenia/s z przeladowaniem)");
            double front = 0, round = 0, side = 0, far = 0, draw = 0, shot = 0, slowest = 0;
            foreach (var g in guns)
            {
                if (g.Count == 0) continue;
                double one = g.Rate * g.Damage;
                front += one * g.Front; round += one * g.Turrets; side += one * (g.Count - g.Front - g.Turrets);
                far = Math.Max(far, g.Range);
                draw += g.Count * g.Draw; shot += g.Count * g.Cap / Charging;
                if (g.Cap > 0) slowest = Math.Max(slowest, g.Cycle);
                Say((g.Count + "x " + g.Name).PadRight(20) + N(one * g.Count).PadLeft(7) + "/s " + N(g.Range).PadLeft(5) + " m");
            }
            Say("przod " + N(front + round) + "/s (wiezyczki " + N(round) + ")");
            if (side > 0) Say("boki/tyl " + N(side) + "/s");
            Say("najdalej " + N(far) + " m");

            // Guns that take the same ammunition share it.
            Part("AMUNICJA (ogien ciagly)");
            foreach (var group in guns.Where(g => g.Count > 0).GroupBy(g => g.Ammo))
            {
                double rounds = Aboard(ammo, group.Key) * group.First().PerMag;
                string name = group.First().Name.Replace(" wiez.", "");
                if (rounds <= 0) _bad.Add("brak amunicji: " + name);
                Say(name.PadRight(15) + N(rounds).PadLeft(7) + " szt. " + Time(Lasts(group, Aboard(ammo, group.Key))));
            }

            if (draw <= 0) return;
            Part("OGIEN CIAGLY RAILGUN");
            Say("ladowanie " + N(draw) + " MW, strzal co " + Time(slowest));
            FireLine("dziala + bloki max", rest + draw, guns);
            FireLine("+ ciag przod", rest + draw + ahead, guns);
            Say("salwa " + N(shot) + " MWh" + (_reactors > 0 ? " = " + N(shot / UraniumMWh) + " kg uranu" : ""));
            if (_reactors > 0) Say(N(_minutes) + " min ognia: " + N(InFire(guns, rest, Uranium) * _minutes / 60) + " kg uranu");
        }

        // Magazines that these guns take in so many seconds.
        static double Magazines(IEnumerable<Gun> guns, double seconds) { return guns.Sum(g => g.Count * Math.Ceiling(g.Shots(seconds) / g.PerMag)); }

        // s until the first shot for which there is no magazine.
        static double Lasts(IEnumerable<Gun> guns, double magazines)
        {
            if (magazines <= 0) return 0;
            double low = 0, high = magazines * guns.First().PerMag / guns.Sum(g => g.Count * g.Rate) + 2 * guns.Max(g => g.Cycle);
            for (int i = 0; i < 40; i++)
            {
                double middle = (low + high) / 2;
                if (Magazines(guns, middle) > magazines) high = middle; else low = middle;
            }
            return low;
        }

        static double Aboard(Dictionary<string, double> ammo, string key) { return ammo.Where(a => a.Key.StartsWith(key)).Sum(a => a.Value); }

        // What the long flight with all guns firing takes, all blocks on. gas: L/s of the thrusters ahead.
        void Supplies(Gun[] guns, Dictionary<string, double> ammo, double rest, double ahead, double uranium, double gas, double engineLitres, double inTank, double tank, double ice)
        {
            // The time with thrust and the time without it are counted apart: what the reactors leave over in one does not help in the other.
            double seconds = _minutes * 60, push = _push / 100;
            double most = rest + guns.Sum(g => g.Count * g.Draw) + (push > 0 ? ahead : 0);
            Part("ZAPAS NA " + N(_minutes) + " min LOTU I OGNIA");
            Say("ciag przod " + N(_push) + "% czasu, bloki max, do " + N(most) + " MW");
            Say("                 trzeba     jest    brak");
            if (_reactors > 0) Row("Uran kg", Math.Ceiling((InFire(guns, rest + ahead, Uranium) * push + InFire(guns, rest, Uranium) * (1 - push)) * seconds / 3600), uranium);

            // Hydrogen engines give what sun and reactors do not.
            double engines = InFire(guns, rest + ahead, Engines) * push + InFire(guns, rest, Engines) * (1 - push);
            double litres = (gas * push + (_engines > 0 ? engineLitres * engines / _engines : 0)) * seconds;
            if (litres > 0)
            {
                Row("Wodor tys. L", litres / 1000, inTank / 1000);
                double missing = litres - inTank - ice * H2PerIce;
                if (ice > 0) Say(" lod na pokladzie da " + Litres(ice * H2PerIce));
                if (missing > 0) Say(" dobierz " + N(missing / H2PerIce / 1000) + " t lodu");
                if (litres > tank) Say(" pelne zbiorniki to " + N(tank / litres * 100) + "% potrzeby");
            }
            foreach (var group in guns.Where(g => g.Count > 0).GroupBy(g => g.Ammo))
                Row(group.First().Name.Replace(" wiez.", "") + " mag", Magazines(group, seconds), Aboard(ammo, group.Key));
            if (most > Steady) Say("prad: " + Enough(most));
        }

        void Row(string what, double need, double have)
        {
            Say(what.PadRight(15) + F(need, "0").PadLeft(8) + F(have, "0").PadLeft(9) + (need > have ? F(Math.Ceiling(need - have), "0") : "-").PadLeft(8));
        }

        // The part about slower loading is an estimate: everything is cut by the same share, the game has priorities.
        void FireLine(string what, double need, Gun[] guns)
        {
            Say(what + ": " + N(need) + " MW");
            Say(" " + Enough(need));
            if (need > Steady && Steady > 0) Say(" bez baterii strzal co ok. " + Time(guns.Where(g => g.Count > 0 && g.Cap > 0).Max(g => Math.Max(g.Delay + g.Load * need / Steady, g.Reload))));
        }

        //Copy to here
    }
}
