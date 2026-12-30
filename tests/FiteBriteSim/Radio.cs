extern alias baseside;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRageMath;

/// <summary>Who hears whom, and the laser antennas: as in tests/LaserSim, on the world of the drone. A base with the real LaserLink.cs in its programmable
/// block and two laser antennas, one ship, and a welder drone beside the base that a test speaks for.
/// Radio: each in the range of the other. A laser link carries every message, and the base passes it on by her radio (docs/laser-protocol.md; the relay was never seen in the game).
/// The antennas see each other from every side; a test hides one with V["Hidden"].</summary>
public class Radio
{
    public const double AimPlay = 10;       // m: the game takes an antenna this near to the place aimed at
    public const long Welder = 700001;      // the programmable block of a welder drone, WelderAt from the middle of the base

    /// <summary>One order to aim: which antenna, when, at what, and how far that was from the nearest antenna of the base at that moment.</summary>
    public class Shot { public P Ant; public double Time, Off; public Vector3D At; }

    readonly World _w;
    readonly Drone _d;
    public readonly Base B;
    public readonly P Pb;
    public readonly List<P> Ants = new List<P>();
    public readonly List<Shot> Shots = new List<Shot>();
    public MyGridProgram Prog;
    public Vector3D Vel;                                // m/s, of the base
    /// <summary>m, the radio of the base. Everywhere: the radio of the ship reaches any distance. Deaf: no radio at all.</summary>
    public double Range = 50000;
    public bool Everywhere, Deaf;
    /// <summary>false: the laser link carries only what is between the ship and the programmable block of the base; the port and the drones do not hear the ship over it.</summary>
    public bool Relay = true;
    public Vector3D WelderAt = new Vector3D(0, 200, 0);
    readonly List<P[]> _links = new List<P[]>();
    readonly long _me, _base;

    /// <summary>two = false: the base has one laser antenna.</summary>
    public Radio(World w, Drone d, Base b, bool two = true)
    {
        _w = w; _d = d; B = b;
        Pb = w.Add<IMyProgrammableBlock>("Laser PB", "CubeGrid", b.Grid.O, "Position", new Vector3I(1, 0, 0));
        w.GiveScreens(Pb, 1, new Vector2(512, 512), new Vector2(512, 320));
        var pit = w.Add<IMyRemoteControl>("Base RC", "CubeGrid", b.Grid.O, "Position", new Vector3I(2, 0, 0));
        pit.F["GetShipVelocities"] = a => new MyShipVelocities(Vel, Vector3D.Zero);
        foreach (int y in two ? new[] { 6, -6 } : new[] { 6 }) Ants.Add(w.Add<IMyLaserAntenna>("Base Laser", "CubeGrid", b.Grid.O, "Position", new Vector3I(0, y, 0)));
        foreach (var a in Ants.Concat(d.Lasers)) Laser(a);
        _me = d.Pb.Get<long>("EntityId"); _base = Pb.Get<long>("EntityId");
        w.Reachable.Add(Welder); w.Reachable.Add(b.Id);
        w.Hears = Hears;
        w.Before = Step;
        Prog = w.Boot(Pb, typeof(baseside::ScriptingClass.Program));
    }

    /// <summary>The ship is linked to the base.</summary>
    public bool Linked { get { return _links.Count > 0; } }
    public int Links { get { return _links.Count; } }
    public T F<T>(string field) { return World.Fld<T>(Prog, field); }
    public long BaseId { get { return _base; } }

    /// <summary>All laser links are broken and none comes back, or they may again.</summary>
    public void Jam(bool on = true) { foreach (var a in Ants) a.V["Hidden"] = on; }

    /// <summary>The player has linked this antenna of the ship to some other station.</summary>
    public static void Elsewhere(P a) { a.V["Status"] = MyLaserAntennaStatus.Connected; }

    // Of the radio antennas of the ship, as the script has set them.
    double ShipRange()
    {
        if (Everywhere) return 1e9;
        return _d.Antennas.Where(a => World.Working(a) && a.Get<bool>("EnableBroadcasting")).Select(a => (double)a.Get<float>("Radius")).DefaultIfEmpty(0).Max();
    }

    bool Hears(long from, long to)
    {
        if (from != _me && to != _me) return true;                     // the base and what is beside her
        if (Linked && (Relay || from == _base || to == _base)) return true;    // over the laser, and on by the radio of the base
        if (Deaf) return false;
        long other = from == _me ? to : from;
        double far = Vector3D.Distance(_w.Pos, other == _base || other == B.Id ? B.Centre : B.Centre + WelderAt);
        return ShipRange() >= far && (Everywhere || Range >= far);
    }

    /// <summary>Does the port of the base hear the ship, and she the port?</summary>
    public bool PortHears { get { return Hears(_me, B.Id); } }

    void Step()
    {
        B.Centre += Vel * World.Dt;
        foreach (var l in _links.ToList()) if (!Sees(l[0], l[1])) Cut(l[0]);
        foreach (var a in _d.Lasers) if (a.Get<MyLaserAntennaStatus>("Status") == MyLaserAntennaStatus.Connecting) Try(a);
    }

    void Laser(P a)
    {
        a.V["Range"] = 200000f; a.V["Status"] = MyLaserAntennaStatus.Idle; a.V["IsPermanent"] = _d.Lasers.Contains(a);
        a.F["SetTargetCoords"] = x =>
        {
            Cut(a); a.V["Status"] = MyLaserAntennaStatus.Idle;
            var f = ((string)x[0]).Split(':');
            var at = new Vector3D(double.Parse(f[2], CultureInfo.InvariantCulture), double.Parse(f[3], CultureInfo.InvariantCulture), double.Parse(f[4], CultureInfo.InvariantCulture));
            a.V["Aim"] = at;
            Shots.Add(new Shot { Ant = a, Time = _w.Time, At = at, Off = Ants.Min(b => Vector3D.Distance(At(b), at)) });
            return null;
        };
        // The button Idle of the terminal: the API has no other way to end a link.
        var idle = new P(typeof(Sandbox.ModAPI.Interfaces.ITerminalAction));
        idle.F["Apply"] = x => { Cut(a); a.V["Status"] = MyLaserAntennaStatus.Idle; return null; };
        a.F["GetActionWithName"] = x => (string)x[0] == "Idle" ? idle.O : null;
        a.F["Connect"] = x => { if (a.V.ContainsKey("Aim") && !Busy(a)) { a.V["Status"] = MyLaserAntennaStatus.Connecting; Try(a); } return null; };
    }

    /// <summary>Where a laser antenna is now.</summary>
    public static Vector3D At(P b) { return World.Matrix(b).Translation; }
    bool Busy(P a) { return _links.Any(l => l[0] == a || l[1] == a); }

    void Try(P a)
    {
        Vector3D aim = a.Get<Vector3D>("Aim");
        P to = Ants.Where(b => !Busy(b) && Vector3D.Distance(At(b), aim) <= AimPlay).OrderBy(b => Vector3D.Distance(At(b), aim)).FirstOrDefault();
        if (to == null || a.Get<bool>("IsPermanent") || !Sees(a, to)) return;
        _links.Add(new[] { a, to });
        a.V["Status"] = to.V["Status"] = MyLaserAntennaStatus.Connected;
    }

    static bool Sees(P a, P b)
    {
        double far = Vector3D.Distance(At(a), At(b));
        return World.Working(a) && World.Working(b) && !a.Get<bool>("Hidden") && !b.Get<bool>("Hidden") && far <= a.Get<float>("Range") && far <= b.Get<float>("Range");
    }

    void Cut(P a)
    {
        foreach (var l in _links.Where(x => x[0] == a || x[1] == a).ToList()) { _links.Remove(l); l[0].V["Status"] = l[1].V["Status"] = MyLaserAntennaStatus.Idle; }
    }

    // ---- the common channel of the faction (docs/net-protocol.md)

    /// <summary>What the ship sent on SWFNet of this kind so far.</summary>
    public List<Sent> Said(string kind) { return _d.SentOn("SWFNet").Where(s => Kind(s) == kind).ToList(); }
    static string Kind(Sent s) { return ((MyTuple<long, long, string, string>)s.Data).Item3; }
    public static string Text(Sent s) { return s.Tag == "SWFNet" ? ((MyTuple<long, long, string, string>)s.Data).Item4 : ""; }

    /// <summary>A message on SWFNet to the ship, or with to to somebody else.</summary>
    public void Tell(long from, string kind, string text, long to = 0) { if (to == 0) to = _me; _w.Send(from, to, "SWFNet", new MyTuple<long, long, string, string>(from, to, kind, text)); }

    int _read;
    /// <summary>The welder drone answers what it hears, as NetWork.cs does. Call it before every step.</summary>
    public void Work()
    {
        for (; _read < _w.Sent.Count; _read++)
        {
            var s = _w.Sent[_read];
            if (s.From != _me || s.Tag != "SWFNet" || s.To != 0 && s.To != Welder || !Hears(_me, Welder)) continue;
            if (Kind(s) == "NAPRAWA") Tell(Welder, "MOGE", "daleko=50;wlasciciel=1;gotowy=1;port=1");
            if (Kind(s) == "BIERZ") Tell(Welder, "LECE", "");
        }
    }

    /// <summary>Steps with a port of the base that answers only what she hears: a question on PaoloDock.ask not older than 2 s; and catches the connector.</summary>
    public void Fly(double sec, Action each = null)
    {
        _d.Run(sec, i =>
        {
            if (each != null) each();
            var ask = i % 6 == 0 ? _w.Sent.LastOrDefault(s => s.From == _me && s.Tag == "PaoloDock.ask") : null;
            if (ask != null && _w.Time - ask.Time < 2 && Hears(_me, B.Id)) B.Answer(_d);
            if (_d.Prog.TestAttached) return;
            bool near = Vector3D.Distance(_d.Tip, B.Face.Translation) < 0.6 && _d.State == "Dock";
            _d.Con.V["Near"] = near ? B.Port : null;
            B.Port.V["Near"] = near ? _d.Con : null;
        });
    }
}
