using System;
using System.Collections.Generic;
using System.Text;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public class Program : MyGridProgram
    {
        /// Copy code from here

        // SunChaser - by Paolo
        // Keeps a solar atmospheric ship under the sun (Remote Control waypoint)
        // and lands it when the battery runs low. Ship setup, flight procedure,
        // config: see src/SunChaser/README.md. Paste-ready copy: tools/pbmin.py.
        // Arguments: start, stop, land, refresh.

        // ------- CONFIG -------
        const double LandBatPct = 0.30;        // land below this battery level (or lower if the descent needs more)
        const double WarnBatPct = 0.40;        // alarm in flight below this
        const double SunZenithDeg = 15;        // keep the sun this far from straight up, ahead of the ship
        const double SunDeadbandDeg = 3;       // no speed change while the sun is this close to SunZenithDeg
        const double SpeedGain = 0.1;          // m/s per degree of sun error, per second
        const double SpeedStep = 0.5;          // max speed change per second (gentle on the horizontal thrusters)
        const double MinSpeed = 3;             // slower than this: RC off, hover on dampeners
        const double MaxSpeed = 100;
        const double WaypointAhead = 5000;     // m, far enough that the RC never brakes for it
        const double HeadingDeadbandDeg = 2;   // move the waypoint only when the sun bearing changes more
        const double DescentSpeed = 5;         // m/s down while descending
        const double FlareAlt = 30;            // m above ground: slow down for touchdown
        const double FlareSpeed = 1;           // m/s down near the ground
        const double ChuteAlt = 300;           // open parachutes below this altitude ...
        const double ChuteSpeed = 20;          // ... when falling faster than this
        const double LandEnergyMargin = 1.5;   // battery kept for the descent = need x this
        const string Tag = "[Sun]";            // alarm lights + sound block
        const string ScreenTag = "[SunChaser]";
        static readonly Color AlarmColor = new Color(255, 90, 0);
        // ----------------------

        enum St { Off, Chase, Descend, Flare, Landed }

        class LightState { public Color C; public bool On; public float Interval, Length; }

        St _st = St.Off;
        IMyRemoteControl _rc;
        IMyShipController _pit;
        readonly List<IMySolarPanel> _panels = new List<IMySolarPanel>();
        readonly List<IMyThrust> _thr = new List<IMyThrust>();
        readonly List<IMyThrust> _lift = new List<IMyThrust>();
        readonly List<IMyThrust> _horiz = new List<IMyThrust>();
        readonly List<IMyBatteryBlock> _bats = new List<IMyBatteryBlock>();
        readonly List<IMyLightingBlock> _lights = new List<IMyLightingBlock>();
        readonly List<IMyParachute> _chutes = new List<IMyParachute>();
        readonly List<IMySensorBlock> _sensors = new List<IMySensorBlock>();
        readonly List<IMyLandingGear> _gears = new List<IMyLandingGear>();
        readonly List<IMyTextSurface> _screens = new List<IMyTextSurface>();
        readonly List<IMyTerminalBlock> _tmp = new List<IMyTerminalBlock>();
        readonly Dictionary<long, LightState> _saved = new Dictionary<long, LightState>();
        IMySoundBlock _sound;
        readonly StringBuilder _sb = new StringBuilder();
        string _missing = "", _status = "", _text = "";
        double _stillSince = -1, _time;

        // sun
        double _solarMW, _solarRatedMW, _zenithDeg;
        Vector3D _sunHoriz, _up;
        bool _sunOk, _hasGrav;
        // power / flight
        double _batPct, _batMax, _hoverMW, _liftMW, _horizMW, _altSurface, _vVert, _speed, _mass, _tiltDeg;
        // chase
        double _vCmd, _cruiseR;
        Vector3D _wpDir, _wp, _center;
        bool _alarm;
        int _run;

        public Program()
        {
            Runtime.UpdateFrequency = UpdateFrequency.Update10;
            Refresh();
            ReleaseAll();
            RestoreLights(Storage);   // alarm was on during a recompile / reload
            Storage = "";
        }

        public void Save()
        {
            // Alarm lights' own colors, so a recompile can put them back.
            _sb.Clear();
            foreach (var kv in _saved)
            {
                var l = kv.Value;
                _sb.Append(kv.Key).Append(',').Append(l.C.PackedValue).Append(',').Append(l.On ? 1 : 0)
                   .Append(',').Append(l.Interval).Append(',').Append(l.Length).Append(';');
            }
            Storage = _sb.ToString();
        }

        void RestoreLights(string data)
        {
            if (string.IsNullOrEmpty(data)) return;
            var items = data.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                var f = items[i].Split(',');
                long id; uint c; float iv, ln;
                if (f.Length < 5 || !long.TryParse(f[0], out id) || !uint.TryParse(f[1], out c)
                    || !float.TryParse(f[3], out iv) || !float.TryParse(f[4], out ln)) continue;
                var l = GridTerminalSystem.GetBlockWithId(id) as IMyLightingBlock;
                if (l == null) continue;
                l.Color = new Color(c); l.Enabled = f[2] == "1"; l.BlinkIntervalSeconds = iv; l.BlinkLength = ln;
            }
        }

        public void Main(string arg, UpdateType u)
        {
            arg = (arg ?? "").Trim().ToLowerInvariant();
            if (arg.Length > 0) Command(arg);
            _run++;
            _time += Runtime.TimeSinceLastRun.TotalSeconds;
            if (_run % 360 == 0) Refresh();

            if (_rc != null && !_rc.Closed)
            {
                Measure();
                if (_run % 6 == 0) { SolveSun(); if (_st == St.Chase) ChaseTick(); }
                if (_st == St.Descend || _st == St.Flare) LandTick();
                Chutes();
            }
            else if (_st != St.Off)
            {
                // RC destroyed or removed: hand control back at once.
                ReleaseAll(); _st = St.Off; _status = "brak RC - stop";
            }
            Alarm(_st == St.Descend || _st == St.Flare || (_st == St.Chase && _alarm));
            if (_run % 6 == 0) Show();
            Echo(_text);   // the PB clears Echo every run
            Echo("Runtime " + Runtime.LastRunTimeMs.ToString("0.000") + " ms, instr " + Runtime.CurrentInstructionCount);
        }

        void Command(string arg)
        {
            switch (arg)
            {
                case "refresh": Refresh(); _status = "odswiezono"; break;
                case "stop": ReleaseAll(); SetState(St.Off); _status = "stop"; break;
                case "land":
                    if (_rc == null || _rc.Closed) { _status = "brak RC"; break; }
                    SetState(St.Descend); _status = "laduje (reczne)"; break;
                case "start": Start(); break;
                default: _status = "nieznane: " + arg; break;
            }
        }

        void SetState(St s)
        {
            if (s == St.Descend && _st != St.Flare)
            {
                _rc.SetAutoPilotEnabled(false);
                Dampeners(true);
            }
            if (s == St.Landed || s == St.Off) ReleaseAll();
            _st = s;
        }

        // Hand everything back to the pilot: no override, RC off, dampeners on.
        void ReleaseAll()
        {
            for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].ThrustOverridePercentage = 0;
            if (_rc != null && !_rc.Closed) _rc.SetAutoPilotEnabled(false);
            Dampeners(true);
        }

        void Dampeners(bool on)
        {
            if (_rc != null && !_rc.Closed) _rc.DampenersOverride = on;
            if (_pit != null && !_pit.Closed) _pit.DampenersOverride = on;
        }

        // =====================================================================
        // Blocks
        // =====================================================================

        void Refresh()
        {
            _rc = null; _pit = null; _sound = null;
            _panels.Clear(); _thr.Clear(); _bats.Clear(); _lights.Clear(); _chutes.Clear();
            _sensors.Clear(); _gears.Clear(); _screens.Clear();
            _tmp.Clear();
            GridTerminalSystem.GetBlocksOfType(_tmp, b => b.IsSameConstructAs(Me));
            for (int i = 0; i < _tmp.Count; i++)
            {
                var b = _tmp[i];
                bool tagged = b.CustomName.Contains(Tag);
                var rc = b as IMyRemoteControl;
                if (rc != null) { if (_rc == null) _rc = rc; continue; }
                var sc = b as IMyShipController;
                if (sc != null && (_pit == null || sc.IsMainCockpit)) _pit = sc;
                if (b.CustomName.Contains(ScreenTag))
                {
                    var sp = b as IMyTextSurfaceProvider;
                    if (sp != null && sp.SurfaceCount > 0) _screens.Add(sp.GetSurface(0));
                }
                if (sc != null) continue;
                var pnl = b as IMySolarPanel; if (pnl != null) { _panels.Add(pnl); continue; }
                var t = b as IMyThrust; if (t != null) { _thr.Add(t); continue; }
                var bat = b as IMyBatteryBlock; if (bat != null) { _bats.Add(bat); continue; }
                var ch = b as IMyParachute; if (ch != null) { _chutes.Add(ch); continue; }
                var se = b as IMySensorBlock; if (se != null) { _sensors.Add(se); continue; }
                var g = b as IMyLandingGear; if (g != null) { _gears.Add(g); continue; }
                var l = b as IMyLightingBlock; if (l != null && tagged) { _lights.Add(l); continue; }
                var snd = b as IMySoundBlock; if (snd != null && tagged && _sound == null) { _sound = snd; continue; }
            }
            for (int i = 0; i < _screens.Count; i++)
            {
                _screens[i].ContentType = ContentType.TEXT_AND_IMAGE;
                _screens[i].Font = "Monospace";
            }
            _missing = "";
            if (_rc == null) _missing += "brak Remote Control\n";
            if (_panels.Count == 0) _missing += "brak paneli slonecznych\n";
            if (_bats.Count == 0) _missing += "brak baterii\n";
        }

        // =====================================================================
        // Measurements: gravity, altitude, mass, power
        // =====================================================================

        void Measure()
        {
            var g = _rc.GetNaturalGravity();
            _hasGrav = g.LengthSquared() > 0.01;
            if (!_hasGrav) return;
            _up = -Vector3D.Normalize(g);
            var vel = _rc.GetShipVelocities().LinearVelocity;
            _vVert = Vector3D.Dot(vel, _up);
            _speed = vel.Length();
            _rc.TryGetPlanetElevation(MyPlanetElevation.Surface, out _altSurface);
            _rc.TryGetPlanetPosition(out _center);
            _mass = _rc.CalculateShipMass().PhysicalMass;
            _tiltDeg = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(_rc.WorldMatrix.Up, _up), -1, 1)));

            // Lift = thrusters pushing up against gravity; horizontal = pushing sideways.
            _lift.Clear(); _horiz.Clear();
            double liftMax = 0, liftMWMax = 0;
            _liftMW = _horizMW = 0;
            for (int i = 0; i < _thr.Count; i++)
            {
                var t = _thr[i];
                if (t.Closed || !t.IsFunctional) continue;
                double d = Vector3D.Dot(t.WorldMatrix.Backward, _up);
                double mw = ThrMW(t);
                double load = t.MaxEffectiveThrust > 0 ? t.CurrentThrust / t.MaxEffectiveThrust : 0;
                if (d > 0.9)
                {
                    _lift.Add(t);
                    if (t.IsWorking) { liftMax += t.MaxEffectiveThrust; liftMWMax += mw; }
                    _liftMW += mw * load;
                }
                else if (Math.Abs(d) < 0.3) { _horiz.Add(t); _horizMW += mw * load; }
            }
            double weight = _mass * g.Length();
            _hoverMW = liftMax > 0 ? liftMWMax * weight / liftMax : 0;

            double stored = 0; _batMax = 0;
            for (int i = 0; i < _bats.Count; i++)
            {
                var b = _bats[i];
                if (b.Closed || !b.IsFunctional) continue;
                stored += b.CurrentStoredPower; _batMax += b.MaxStoredPower;
            }
            _batPct = _batMax > 0 ? stored / _batMax : 0;
        }

        // Max power of an atmospheric thruster from the game files (the API has no value).
        static double ThrMW(IMyThrust t)
        {
            string s = t.BlockDefinition.SubtypeId;
            if (!s.Contains("Atmospheric")) return 0;
            bool large = t.CubeGrid.GridSizeEnum == MyCubeSize.Large;
            bool big = s.Contains("LargeAtmospheric") || s.Contains("LargeFlatAtmospheric");
            bool flat = s.Contains("Flat");
            if (large) return big ? (flat ? 6.7 : 16.8) : (flat ? 0.8 : 2.4);
            return big ? (flat ? 1.0 : 2.4) : (flat ? 0.2 : 0.6);
        }

        double LandThresholdPct()
        {
            if (_batMax <= 0) return LandBatPct;
            double needMWh = Math.Max(_altSurface, 0) / DescentSpeed / 3600 * _hoverMW * LandEnergyMargin;
            return Math.Max(LandBatPct, needMWh / _batMax);
        }

        // =====================================================================
        // Sun direction from panel outputs
        // =====================================================================

        static double PanelRatedMW(IMySolarPanel p)
        {
            double mw = p.CubeGrid.GridSizeEnum == MyCubeSize.Large ? 0.16 : 0.04;
            return p.BlockDefinition.SubtypeId.Contains("Corner") ? mw / 2 : mw;
        }

        // Panels are two-sided: output = rated x |n.s| x unshaded part. A wall
        // panel flush on the hull only gets light on its outer face, so the sun
        // component along an axis is r(+side) - r(-side), where the side comes
        // from WHERE the panel sits (relative to the center of mass), not from
        // which way the block was rotated. Axes = the Remote Control's frame.
        void SolveSun()
        {
            _solarMW = _solarRatedMW = 0;
            _sunOk = false;
            if (!_hasGrav) return;
            var m = _rc.WorldMatrix;
            Vector3D[] axis = { m.Up, m.Down, m.Forward, m.Backward, m.Right, m.Left };
            double[] sum = new double[6];
            int[] cnt = new int[6];
            for (int i = 0; i < _panels.Count; i++)
            {
                var p = _panels[i];
                if (p.Closed || !p.IsFunctional) continue;
                double rated = PanelRatedMW(p);
                _solarRatedMW += rated;
                if (!p.IsWorking) continue;
                _solarMW += p.MaxOutput;
                if (p.BlockDefinition.SubtypeId.Contains("Corner")) continue;
                Vector3D n = p.WorldMatrix.Forward;
                Vector3D off = p.GetPosition() - _rc.CenterOfMass;
                for (int k = 0; k < 6; k += 2)
                {
                    if (Math.Abs(Vector3D.Dot(n, axis[k])) < 0.9) continue;
                    int side = Vector3D.Dot(off, axis[k]) >= 0 ? k : k + 1;
                    sum[side] += p.MaxOutput / rated; cnt[side]++;
                    break;
                }
            }
            double[] r = new double[6];
            for (int k = 0; k < 6; k++) r[k] = cnt[k] > 0 ? sum[k] / cnt[k] : 0;
            bool sides = cnt[2] > 0 && cnt[3] > 0 && cnt[4] > 0 && cnt[5] > 0;
            if (cnt[0] == 0 || !sides || r[0] < 0.02) return;

            Vector3D s = m.Up * (r[0] - r[1]) + m.Forward * (r[2] - r[3]) + m.Right * (r[4] - r[5]);
            if (s.LengthSquared() < 1e-6) return;
            s = Vector3D.Normalize(s);
            _zenithDeg = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(s, _up), -1, 1)));
            Vector3D h = s - _up * Vector3D.Dot(s, _up);
            if (h.Length() < 0.05) return;   // sun straight overhead: bearing unknown
            _sunHoriz = Vector3D.Normalize(h);
            _sunOk = true;
        }

        // =====================================================================
        // CHASE: move the RC waypoint, keep the speed gentle
        // =====================================================================

        void Start()
        {
            if (_rc == null || _rc.Closed) { _status = "brak RC"; return; }
            ReleaseAll();          // e.g. start during a descent: drop the lift override
            _st = St.Off;
            Measure(); SolveSun(); // fresh data, also in the first second after a recompile
            if (!_hasGrav) { _status = "brak grawitacji"; return; }
            if (_batPct < LandThresholdPct()) { SetState(St.Descend); _status = "za malo baterii - laduje"; return; }
            if (!_sunOk) { _status = "nie widze slonca"; return; }
            _cruiseR = Vector3D.Distance(_rc.GetPosition(), _center);
            _vCmd = _speed;
            _wpDir = _sunHoriz;
            _wp = Vector3D.Zero;
            _st = St.Chase;
            _status = "gonie slonce";
        }

        void ChaseTick()
        {
            _alarm = _batPct < WarnBatPct;
            if (_batPct < LandThresholdPct()) { SetState(St.Descend); _status = "bateria - laduje"; return; }
            if (!_sunOk) return;   // dusk / cloud: keep course and speed

            // Sun behind us (bearing turned around): count the angle as negative,
            // slow down instead of turning back.
            bool ahead = Vector3D.Dot(_sunHoriz, _wpDir) >= 0;
            double zs = ahead ? _zenithDeg : -_zenithDeg;
            double err = zs - SunZenithDeg;
            if (Math.Abs(err) > SunDeadbandDeg)
                _vCmd += MathHelper.Clamp(SpeedGain * err, -SpeedStep, SpeedStep);
            _vCmd = MathHelper.Clamp(_vCmd, 0, MaxSpeed);

            if (_vCmd < MinSpeed)
            {
                if (_rc.IsAutoPilotEnabled) { _rc.SetAutoPilotEnabled(false); Dampeners(true); }
                return;
            }

            double turn = MathHelper.ToDegrees(Math.Acos(MathHelper.Clamp(Vector3D.Dot(_sunHoriz, _wpDir), -1, 1)));
            bool newWp = _wp == Vector3D.Zero || !_rc.IsAutoPilotEnabled
                || Vector3D.Distance(_rc.GetPosition(), _wp) < WaypointAhead / 2;
            if (ahead && turn > HeadingDeadbandDeg) { _wpDir = _sunHoriz; newWp = true; }
            if (newWp)
            {
                Vector3D p = _rc.GetPosition() + _wpDir * WaypointAhead;
                _wp = _center + Vector3D.Normalize(p - _center) * _cruiseR;
                _rc.ClearWaypoints();
                _rc.AddWaypoint(_wp, "Slonce");
                _rc.FlightMode = FlightMode.OneWay;
                _rc.SetCollisionAvoidance(true);
                _rc.SetAutoPilotEnabled(true);
            }
            _rc.SpeedLimit = (float)_vCmd;
        }

        // =====================================================================
        // Landing: dampeners + override on the lift thrusters
        // =====================================================================

        void LandTick()
        {
            if (!_hasGrav) return;
            if (_st == St.Descend && (_altSurface < FlareAlt || GroundClose())) _st = St.Flare;
            bool locked = false;
            for (int i = 0; i < _gears.Count; i++) if (!_gears[i].Closed && _gears[i].IsLocked) locked = true;
            for (int i = 0; i < _gears.Count; i++)
                if (!_gears[i].Closed && _gears[i].LockMode == LandingGearMode.ReadyToLock) _gears[i].Lock();
            // Standing still in FLARE for 2 s counts as landed (gear may be low on the hull).
            bool still = _st == St.Flare && Math.Abs(_vVert) < 0.2 && _speed < 0.3;
            if (!still) _stillSince = -1; else if (_stillSince < 0) _stillSince = _time;
            if (locked || (still && _time - _stillSince > 2)) { SetState(St.Landed); _status = "wyladowal"; return; }

            double liftMax = 0;
            for (int i = 0; i < _lift.Count; i++) if (_lift[i].IsWorking) liftMax += _lift[i].MaxEffectiveThrust;
            if (liftMax <= 0)
            {
                // Tilted too far: no thruster counts as lift - drop the override.
                for (int i = 0; i < _thr.Count; i++) if (!_thr[i].Closed) _thr[i].ThrustOverridePercentage = 0;
                return;
            }
            double hover = _mass * _rc.GetNaturalGravity().Length() / liftMax;
            double target = _st == St.Flare ? -FlareSpeed : -DescentSpeed;
            // Brake the forward speed first (dampeners), then go down.
            double hSpeed = Math.Sqrt(Math.Max(0, _speed * _speed - _vVert * _vVert));
            if (_st == St.Descend && hSpeed > 5) target = 0;
            // 0 would mean "no override" in SE, so keep at least 1 %.
            float f = (float)MathHelper.Clamp(hover + 0.05 * (target - _vVert), 0.01, 1);
            for (int i = 0; i < _lift.Count; i++) _lift[i].ThrustOverridePercentage = f;
        }

        bool GroundClose()
        {
            for (int i = 0; i < _sensors.Count; i++) if (!_sensors[i].Closed && _sensors[i].IsActive) return true;
            return false;
        }

        void Chutes()
        {
            if (!_hasGrav || _vVert > -ChuteSpeed || _altSurface > ChuteAlt) return;
            for (int i = 0; i < _chutes.Count; i++) if (!_chutes[i].Closed) _chutes[i].OpenDoor();
        }

        // =====================================================================
        // Alarm: [Sun] lights orange + blinking, [Sun] sound block
        // =====================================================================

        bool _alarmOn;

        void Alarm(bool on)
        {
            if (on == _alarmOn) return;
            _alarmOn = on;
            for (int i = 0; i < _lights.Count; i++)
            {
                var l = _lights[i];
                if (l.Closed) continue;
                if (on)
                {
                    _saved[l.EntityId] = new LightState { C = l.Color, On = l.Enabled, Interval = l.BlinkIntervalSeconds, Length = l.BlinkLength };
                    l.Color = AlarmColor; l.BlinkIntervalSeconds = 1; l.BlinkLength = 50; l.Enabled = true;
                }
                else
                {
                    LightState s;
                    if (!_saved.TryGetValue(l.EntityId, out s)) continue;
                    l.Color = s.C; l.BlinkIntervalSeconds = s.Interval; l.BlinkLength = s.Length; l.Enabled = s.On;
                }
            }
            if (!on) _saved.Clear();
            if (_sound == null || _sound.Closed) return;
            if (on)
            {
                var names = new List<string>();
                _sound.GetSounds(names);
                string pick = null;
                for (int i = 0; i < names.Count && pick == null; i++) if (names[i].Contains("Alert")) pick = names[i];
                if (pick == null && names.Count > 0) pick = names[0];
                if (pick != null) _sound.SelectedSound = pick;
                _sound.LoopPeriod = 30;
                _sound.Play();
            }
            else _sound.Stop();
        }

        // =====================================================================
        // Status: Echo + [SunChaser] screens
        // =====================================================================

        static readonly string[] StName = { "WYLACZONY", "GONI SLONCE", "SCHODZI", "PRZYZIEMIA", "WYLADOWAL" };

        void Show()
        {
            _sb.Clear();
            _sb.Append("SunChaser: ").Append(StName[(int)_st]).Append('\n');
            if (_status.Length > 0) _sb.Append(_status).Append('\n');
            _sb.Append(_missing);
            if (_rc != null && _hasGrav)
            {
                _sb.Append("Slonce  ").Append(_solarMW.ToString("0.00")).Append(" / ").Append(_solarRatedMW.ToString("0.00")).Append(" MW\n");
                _sb.Append("Zawis   ").Append(_hoverMW.ToString("0.00")).Append(" MW\n");
                _sb.Append("Bateria ").Append((_batPct * 100).ToString("0")).Append("%  laduj <").Append((LandThresholdPct() * 100).ToString("0")).Append("%\n");
                if (_sunOk)
                {
                    double brg = MathHelper.ToDegrees(Math.Atan2(Vector3D.Dot(_sunHoriz, _rc.WorldMatrix.Right), Vector3D.Dot(_sunHoriz, _rc.WorldMatrix.Forward)));
                    _sb.Append("Kat od pionu ").Append(_zenithDeg.ToString("0")).Append("  kierunek ").Append(brg.ToString("0")).Append("\n");
                }
                else _sb.Append("Slonce: niepewne\n");
                _sb.Append("Predkosc ").Append(_speed.ToString("0")).Append(" / zadana ").Append(_vCmd.ToString("0")).Append(" m/s\n");
                _sb.Append("Wysokosc ").Append(_altSurface.ToString("0")).Append(" m  pion ").Append(_vVert.ToString("0.0")).Append(" m/s\n");
                _sb.Append("Moc: nosne ").Append(_liftMW.ToString("0.00")).Append(" poziome ").Append(_horizMW.ToString("0.00")).Append(" MW\n");
                _sb.Append("Przechyl ").Append(_tiltDeg.ToString("0")).Append(" st\n");
            }
            else if (_rc != null) _sb.Append("brak grawitacji\n");
            _text = _sb.ToString();
            for (int i = 0; i < _screens.Count; i++) _screens[i].WriteText(_text);
        }

        //Copy to here
    }
}
