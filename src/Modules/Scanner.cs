using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

namespace ScriptingClass
{
    public partial class Program
    {
        /// Copy code from here

        // =====================================================================
        // Scanner: who is around the ship, on a disc seen from above and behind. A turret or the sensor finds a contact, the cameras keep
        // it when they lose it: a ray only goes to where a known contact should be, the cameras alone find nobody.
        // Joined to the script of the ship by tools/pbmin.py. A ship that wants nothing else: src/ShipScanner.
        // The host has:
        //   _time (s since the start), _run (runs since the start), _pos (m, where the ship is), _pit (IMyShipController, the axes of the ship; null: the
        //   screen is wiped), Ok(block): there, whole, of this ship and without Ignore in the name;
        //   the search for blocks, at the start and on a command, never on a timer: ScanClear, then ScanTake for every block of the ship, then
        //   _scan = the screen, by its own rule (ScanTag). The module changes no settings of a block but those of _scan: a camera sends rays only
        //   when the host has set its EnableRaycast.
        // The host calls:
        //   ScanLook once a second (true: an enemy is seen), RayTick in every run or in fewer (one ray at most), ScanDraw every 0.5 s, ScanSwitch on "skaner".
        //   One that needs the contacts only for the picture calls none of the first three while the screen is not Ok or does not work (IsWorking).
        // The host may read and call:
        //   _contacts (class Contact), Where, Far, Nearest, _look, _lock;
        //   _turrets, _cams, _sens (all of the ship, also lost ones and those with Ignore: ask Ok first), _grids (ids of the grids of the ship);
        //   See(what a ray or a block of the host's own saw, by whom): puts it into _contacts; ByRay for a ray;
        //   Friend, the short names Enemy, Own, Human, Beast, BigGrid, Boat, ByRay, and the CONFIG below;
        //   Take (a block into the list of its kind), _sensed (a list for DetectedEntities, overwritten by every ScanLook);
        //   for screens of its own: Prepare (sprites on black), Box (one sprite), Square.
        // The host may write:
        //   _contacts: clear or remove from it, never while one of the calls above runs, except in _scanDrop. Look = _look on a contact that it knows
        //   to be seen in another way;
        //   _scanOn: the state of the switch, when it comes from elsewhere (another programmable block);
        //   _scanWho: whom the picture shows, 0 all, 1 enemies, 2 neutrals (also what belongs to nobody). Only the picture: the count of enemies stays;
        //   _blank = false: something else may have drawn on the screen. While switched off, ScanDraw then wipes it once more;
        //   _rayRun = _run: with every ray of its own, and no such ray while they are equal: RayTick sends none in that run then.
        // One contact may be the chosen one: the host sets _lockId, See finds _lock. It is never dropped, gets every second run for its ray, a ring
        // in the picture, and may be a person who is no enemy. To let it go: _lock = null, _lockId = 0. For that the host may set, in its constructor:
        //   _scanDrop: every sighting before it counts, true: it does not; _scanShot: what a ray at the chosen one hit, before _scanDrop.
        // =====================================================================

        // ------- CONFIG -------
        // The scanner: who is around the ship, on a disc seen from above and behind.
        const double ContactKeep = 20;             // s a contact stays without being seen again: after that its place is only a guess
        const double TurretFresh = 2;              // s after a turret or the sensor saw a contact during which it has its full colour: they look once a second
        const double ContactStale = 5;             // s without being seen at all after which it is darkest: lost
        const double ScanDim = 0.55, ScanDark = 0.28;  // share of the colour: only the cameras follow it; nobody sees it
        const int ContactMax = 24;                 // contacts kept, more than the turrets of a large warship aim at: it limits what a frame and the search for a ray cost
        const double RayEvery = 1;                 // s between two rays at the same contact, as often as the turrets are asked
        const string ScanTag = "[Skaner]";         // a panel with it in the name is the scanner (without one LargeFighter takes its first transparent LCD)
        static readonly bool ScannerMirror = false;    // true: left and right change places, for a pilot who looks at the back of the screen
        static readonly double[] ScanRanges = { 1000, 2000, 5000, 10000 };     // m from the ship to the rim, the smallest that holds all contacts is shown
        // An enemy by kind: large grid or station, small grid, character. Then whoever is neutral or a friend.
        static readonly Color ScanFoe = new Color(255, 0, 0), ScanSmall = new Color(255, 130, 0), ScanMan = new Color(255, 80, 200),
            ScanNeutral = new Color(255, 220, 0), ScanFriend = new Color(0, 255, 0),
            ScanGrid = new Color(0, 110, 130), ScanText = new Color(200, 200, 200);    // the grid darker than the contacts: they must stand out
        const double ScanBack = 0.85;              // the scale goes down only below this share of the smaller range: an enemy at a step must not make it jump
        // ----------------------

        const MyRelationsBetweenPlayerAndBlock Enemy = MyRelationsBetweenPlayerAndBlock.Enemies, Own = MyRelationsBetweenPlayerAndBlock.Owner;
        const MyDetectedEntityType Human = MyDetectedEntityType.CharacterHuman, Beast = MyDetectedEntityType.CharacterOther,
            BigGrid = MyDetectedEntityType.LargeGrid, Boat = MyDetectedEntityType.SmallGrid;
        const string ByRay = "promien";
        const float DiscTilt = 0.4f, StalkPart = 0.5f;     // shares of the half width of the disc: its half height; a stalk as long as the range
        const string Square = "SquareSimple";

        // Who is around. Only what this programmable block itself has seen.
        class Contact
        {
            public long Id;
            public Vector3D Pos, Vel;              // m, m/s in the axes of the world, at SeenT
            public double SeenT, TriedT;           // time when it was seen last; when a ray at it was tried last
            public double GunT = -1e9;             // time when a turret or the sensor saw it last
            public int Look;                       // the last _look in which it counted as seen: by a turret, the sensor, or as the host says
            public MyRelationsBetweenPlayerAndBlock Rel;
            public MyDetectedEntityType Type;
            public string Name, By;                // By: who saw it last: wiezyczka, czujnik or ByRay
        }
        readonly List<Contact> _contacts = new List<Contact>();
        int _look = 1;                             // number of the last ScanLook
        readonly HashSet<long> _grids = new HashSet<long>();       // of the ship, from ScanTake
        Contact _lock;                             // the chosen one, in _contacts too; null: none, or not seen yet
        long _lockId = 0;                          // its Id, from the host; 0: none
        long _rayRun;                              // run in which the last ray went out
        Func<MyDetectedEntityInfo, bool> _scanDrop = null;
        Action<MyDetectedEntityInfo> _scanShot = null;
        readonly List<IMyLargeTurretBase> _turrets = new List<IMyLargeTurretBase>();
        readonly List<IMyCameraBlock> _cams = new List<IMyCameraBlock>();
        readonly List<IMySensorBlock> _sens = new List<IMySensorBlock>();
        readonly List<MyDetectedEntityInfo> _sensed = new List<MyDetectedEntityInfo>();
        int _camAt;                                // camera that is asked first for the next ray
        bool _scanOn = true;                       // the command "skaner" changes it, see ScanSwitch
        int _scanWho = 0;                          // whom the picture shows, see ScanWho; the chosen one always
        static readonly string[] ScanWho = { "wszyscy", "wrogowie", "neutralni" };
        IMyTextSurface _scan;                      // from the host, null: no such screen
        bool _blank;                               // this block has wiped it, there is nothing to draw
        bool _shift;                               // the last frame began with an empty sprite
        double _scanRange;                         // m to the rim in that frame, 0: none yet

        void ScanClear()
        {
            _turrets.Clear(); _cams.Clear(); _sens.Clear(); _grids.Clear();
            _scan = null;
            _blank = false;
        }

        // true: a turret, a camera or a sensor.
        bool ScanTake(IMyTerminalBlock b)
        {
            _grids.Add(b.CubeGrid.EntityId);
            return Take(b, _turrets) || Take(b, _cams) || Take(b, _sens);
        }

        static bool Take<T>(IMyTerminalBlock b, List<T> list) where T : class
        {
            var x = b as T;
            if (x != null) list.Add(x);
            return x != null;
        }

        // The command "skaner"; returns the answer to it.
        string ScanSwitch() { _scanOn = !_scanOn; return _scanOn ? "Skaner wlaczony" : "Skaner wylaczony"; }

        // Once a second: what turrets and sensors see. true: an enemy. A ray does not count: the cameras can follow a ship or a station for 10 km.
        bool ScanLook()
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
            for (int i = _contacts.Count - 1; i >= 0; i--)
                if (_contacts[i] != _lock && _time - _contacts[i].SeenT > ContactKeep) _contacts.RemoveAt(i);
            return foe;
        }

        // Puts what was seen into the list, or brings it up to date there. by: ByRay does not count as seen by a turret or the sensor. true: an enemy.
        bool See(MyDetectedEntityInfo e, string by = "wiezyczka")
        {
            if (e.IsEmpty() || _scanDrop != null && _scanDrop(e) || _grids.Contains(e.EntityId) || e.Relationship == Own) return false;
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
            c.By = by;
            if (c.Id == _lockId) _lock = c;
            return foe;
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
        // one, also with the scanner switched off.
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
                if (mine != null && _scanShot != null) _scanShot(e);
                See(e, ByRay);
                return;
            }
        }

        bool Shown(Contact c) { return _scanWho == 0 || c == _lock || (_scanWho == 1 ? c.Rel == Enemy : c.Rel != Enemy && !Friend(c.Rel)); }

        static bool Friend(MyRelationsBetweenPlayerAndBlock who)
        {
            return who == Own || who == MyRelationsBetweenPlayerAndBlock.Friends || who == MyRelationsBetweenPlayerAndBlock.FactionShare;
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

        // Every 0.5 s. Black is transparent on a transparent LCD: only the lines are seen. Without a cockpit there are no directions: wiped, as when switched off.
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
                bool foe = _contacts[i].Rel == Enemy;
                if (foe) foes++;
                if (!Shown(_contacts[i])) continue;
                double d = Far(_contacts[i]);
                all = Math.Max(all, d);
                if (foe) far = Math.Max(far, d);
            }
            double range = _scanRange = ScanRange(far > 0 ? far : all, _scanRange);
            MatrixD to = MatrixD.Transpose(_pit.WorldMatrix);
            for (int i = 0; i < _contacts.Count; i++)
            {
                var c = _contacts[i];
                if (!Shown(c)) continue;
                Vector3D v = Vector3D.TransformNormal(Where(c) - _pos, to);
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
            f.Add(new MySprite(SpriteType.TEXT, range / 1000 + " km" + (_scanWho > 0 ? ", " + ScanWho[_scanWho] : ""), new Vector2(corner.X + side, y), null, ScanText, "White", TextAlignment.LEFT, high / 28.8f));
            f.Add(new MySprite(SpriteType.TEXT, "Wrogow: " + foes, new Vector2(corner.X + size.X - side, y), null, ScanText, "White", TextAlignment.RIGHT, high / 28.8f));
        }

        //Copy to here
    }
}
