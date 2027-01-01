using System;
using System.Linq;
using Sandbox.ModAPI.Ingame;
using VRageMath;
using Xunit;

/// <summary>Task 23: the shells hit a chosen target that flies. The game does not lead a place that a script gives (it drops the velocity
/// of TrackTarget), so the script must. The shell here flies as in MyMissile and MyGunBase of the game.</summary>
public partial class Chosen18
{
    // m by which a shell misses: shot at the place aim half a run after it was told, own: m/s of the ship, vel: of the target.
    static double Miss(Vector3D gun, Vector3D aim, Vector3D own, Vector3D at, Vector3D vel, Vector3D grav, double speed, bool shell)
    {
        const double Dt = 1 / 600.0;
        gun += own / 12;
        at += vel / 12;
        var v = own + Vector3D.Normalize(aim - gun) * speed;
        if (shell && v.Length() > speed) v = Vector3D.Normalize(v) * speed;
        double best = double.MaxValue;
        for (int i = 0; i < 3600; i++)
        {
            best = Math.Min(best, Vector3D.Distance(gun, at));
            v += grav * Dt;
            gun += v * Dt;
            at += vel * Dt;
        }
        return best;
    }

    [Theory(DisplayName = "t23 pocisk trafia: cel leci w bok, ucieka, nadlatuje; statek stoi albo leci; grawitacja")]
    [InlineData(100, 0, 0, 0, 0)]
    [InlineData(0, 100, 0, 0, 0)]
    [InlineData(0, -100, 0, 0, 0)]
    [InlineData(60, 40, 0, 0, 0)]
    [InlineData(0, 0, 0, 100, 0)]
    [InlineData(100, 0, 0, 100, 0)]
    [InlineData(100, 0, -100, 0, 0)]
    [InlineData(-80, 50, 60, -70, 0)]
    [InlineData(100, 0, 0, 0, 9.81)]
    [InlineData(0, 0, 0, 0, 9.81)]
    public void ShellsHit(double right, double ahead_, double ownRight, double ownAhead, double g)
    {
        Start();
        var m = World.Matrix(ship.Pit);
        ahead = Put(1200);
        ahead.Vel = m.Right * right + m.Forward * ahead_;
        w.Vel = m.Right * ownRight + m.Forward * ownAhead;
        w.Grav = m.Down * g;
        w.Tick();
        int shots = 0;
        double worst = 0;
        foreach (var t in ship.Turrets)
        {
            P gun = t;
            bool gatling = ship.Gatlings.Contains(gun), interior = ship.InteriorTurrets.Contains(gun);
            gun.F["TrackTarget"] = a =>
            {
                shots++;
                worst = Math.Max(worst, Miss(World.Matrix(gun).Translation, (Vector3D)a[0], w.Vel, Now(ahead), ahead.Vel, w.Grav, gatling ? 800 : interior ? 600 : 500, !gatling && !interior));
                return null;
            };
        }
        w.Tick("cel");
        Assert.Equal(18, shots);
        Assert.InRange(worst, 0, 2);
    }

    [Theory(DisplayName = "t23 zasieg liczy sie do miejsca trafienia: do uciekajacego poza 2000 m lotu artyleria nie strzela, do nadlatujacego tak")]
    [InlineData(1850, 0, true)]
    [InlineData(1850, 100, false)]
    [InlineData(2150, -100, true)]
    public void RangeIsThatOfTheFlight(double far, double away, bool fires)
    {
        Start();
        ahead = Put(far);
        ahead.Vel = World.Matrix(ship.Pit).Forward * away;
        w.Tick("cel");
        foreach (var gun in ship.Artillery) gun.V["IsAimed"] = true;
        w.Sec(0.7);
        Assert.All(ship.Artillery, gun => Assert.Equal(fires, gun.Get<bool>("Shoot")));
    }
}
