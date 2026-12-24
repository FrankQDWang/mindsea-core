using System;
using Mindsea;
using V = System.Numerics.Vector3;

// Behaviour of the draft arena laws. Numbers come from Laws so that tuning does not break them.
static class ArenaTests
{
    static readonly Laws L = Laws.Draft02;
    const string Thrust = "mindsea/2\np num 100\nf scale aim p\nout select held f zero\npush out";
    const string Still = "mindsea/2\npush zero";

    static void Test(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("ok " + name);
    }

    static Arena World(string light = Still, string body = null)
    {
        var loadout = new Loadout("t", new[] { new Weapon(Material.LightSword, light), new Weapon(Material.HeavySword, Still) }, body);
        var w = new Arena(L, loadout, loadout);
        for (int i = 0; i < 2; i++)
        {
            float z = i == 0 ? -6 : 6;
            w.B[i].P = new V(0, 5, z);
            w.B[i + 2].P = new V(3, 5, z);
            w.B[i + 4].P = new V(-3, 5, z);
        }
        return w;
    }

    static void Run(Arena w, int ticks, InputFrame a, InputFrame b = default)
    {
        for (int i = 0; i < ticks; i++) w.Step(a, b);
    }

    public static void Check()
    {
        var w = World();
        Run(w, 240, new InputFrame { Move = V.UnitX });
        Test(Math.Abs(w.B[0].Velocity.Length() - L.PilotSpeed) < .3f || w.B[0].P.X > 15, "pilot reaches full speed");
        Run(w, 180, new InputFrame { Move = -V.UnitX });
        Run(w, (int)(5 / L.PilotDrag * 60), default);
        Test(w.B[0].Velocity.Length() < .01f * L.PilotSpeed, "pilot stops when the stick is released");

        w = World();
        Run(w, 300, new InputFrame { Move = -V.UnitY });
        Test(Math.Abs(w.B[0].P.Y - (L.PilotRadius + L.PilotHalfHeight)) < .01f, "pilot stands on the floor");

        w = World(Thrust);
        w.B[2].P = new V(5, 5, -6);
        float before = w.Qi[0];
        Run(w, 30, new InputFrame { Aim = V.UnitX, Held = true });
        float spent = before - w.Qi[0];
        Test(spent > 0 && spent <= (L.QiRate) * .5f + .01f, "qi flow is limited, spent " + spent);
        Test(w.B[2].Velocity.X > 5, "the sword still accelerates");
        float low = w.Qi[0];
        Run(w, 60, default);
        Test(w.Qi[0] > low && w.Qi[0] <= L.Qi, "qi recovers up to the limit");

        w = World();
        w.B[3].P = w.B[0].P + new V(2, .75f, 0);
        w.B[3].Velocity = new V(-20, 0, 0);
        Run(w, 15, default);
        Test(w.HP[0] < L.Life, "a sword at head height hits");
        w = World();
        w.B[3].P = w.B[0].P + new V(2, 1.2f, 0);
        w.B[3].Velocity = new V(-20, 0, 0);
        Run(w, 15, default);
        Test(w.HP[0] == L.Life, "a sword above the head misses");

        w = World();
        Pillar c = L.Pillars[0];
        V inward = V.Normalize(new V(-c.Foot.X, 0, -c.Foot.Z));
        w.B[2].P = c.Foot + inward * 4 + new V(0, 2, 0);
        w.B[2].Velocity = -inward * 30;
        Run(w, 20, default);
        Test(V.Dot(w.B[2].Velocity, inward) > 0, "a pillar bounces a sword back");
        w.B[2].P = c.Foot + inward * 4 + new V(0, c.Height + 1, 0);
        w.B[2].Velocity = -inward * 6;
        Run(w, 40, default);
        Test(V.Dot(w.B[2].Velocity, inward) < 0, "a sword passes over the pillar");

        w = World();
        w.B[0].P = c.Foot + inward * 2 + new V(0, 2, 0);
        V across = V.Cross(V.UnitY, inward);
        Run(w, 180, new InputFrame { Move = V.Normalize(across * .5f - inward) });
        Test(w.SaturatedTicks == 0, "a pilot pushing against a pillar does not freeze the world");
        Test(Math.Abs(V.Dot(w.B[0].P - c.Foot, across)) > L.PilotRadius, "a pilot slides around a pillar");

        w = World(Thrust);
        w.Step(new InputFrame { Aim = V.UnitX, Held = true, Focus = 2 }, default);
        Test(w.B[2].Velocity == V.Zero, "keys reach only the focused weapon");

        w = World(body: "mindsea/2\npush stick");
        w.Step(new InputFrame { Move = V.UnitX }, default);
        Test(w.MoveCommand[0] == V.UnitX, "a body technique can read the stick");
        bool rejected = false;
        try { Mind.Compile("mindsea/1\npush stick"); } catch (FormatException) { rejected = true; }
        Test(rejected, "mindsea/1 does not know the stick");
    }
}
