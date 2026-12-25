using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mindsea;
using V = System.Numerics.Vector3;

// How much a loadout gains from pressing the keys at the right moment, and whether its right button earns its place.
// A practised player looks at incoming things, distance and qi, and reacts 0.2 s late. For each loadout the best habits
// are searched on some starts and scored on others. Opponents always hold the main key, as in the league.
static class Skill
{
    static readonly Laws Laws = Laws.Draft02;
    enum Key : byte { None, Left, Right, Both }
    static bool walk;       // the measured side walks around its opponent with the stick instead of letting go of it

    /// <summary>What to press in each of eight situations: something incoming (4), opponent near (2), qi to spare (1).</summary>
    sealed class Habit
    {
        public Key[] Press = new Key[8];
        public float Threat = 5, Near = 6, Rich = .35f;
        public Habit Copy() { return new Habit { Press = (Key[])Press.Clone(), Threat = Threat, Near = Near, Rich = Rich }; }
        public static Habit Always(Key key) { return new Habit { Press = Enumerable.Repeat(key, 8).ToArray() }; }
    }

    /// <summary>Presses keys during one fight. Without a habit it mashes: a random key for 0.3 to 1.5 seconds, then another.</summary>
    sealed class Player
    {
        readonly Habit habit;
        readonly int lag;
        readonly Random random;
        readonly Key[] seen = new Key[64];
        Key now;
        int until;
        public readonly int[] Time = new int[4];

        public Player(Habit habit, int lag, int seed) { this.habit = habit; this.lag = lag; random = new Random(seed); }

        public InputFrame Read(Arena w, int side)
        {
            InputFrame frame = AgentPilot.Read(w, side);
            if (habit == null)
            {
                if (w.Tick >= until) { now = (Key)random.Next(4); until = w.Tick + random.Next(18, 90); }
            }
            else
            {
                seen[w.Tick % 64] = habit.Press[Situation(w, side)];
                Key want = w.Tick < lag ? Key.None : seen[(w.Tick - lag) % 64];
                if (want != now && w.Tick >= until) { now = want; until = w.Tick + 9; }   // nobody taps faster than this
            }
            Time[(int)now]++;
            frame.Held = now == Key.Left || now == Key.Both;
            frame.Alt = now == Key.Right || now == Key.Both;
            return frame;
        }

        int Situation(Arena w, int side)
        {
            V me = w.B[side].P;
            bool threat = false;
            for (int k = 3 - side; k < w.B.Length; k += 2)
            {
                if (w.B[k] == null) continue;
                V p = w.B[k].P - me;
                if (p.LengthSquared() < habit.Threat * habit.Threat && V.Dot(p, w.B[k].Velocity - w.B[side].Velocity) < 0) threat = true;
            }
            bool near = (w.B[1 - side].P - me).LengthSquared() < habit.Near * habit.Near;
            return (threat ? 4 : 0) + (near ? 2 : 0) + (w.Qi[side] > habit.Rich * w.Laws.Qi ? 1 : 0);
        }
    }

    // Loadouts without a body technique are walked around the opponent at about 8 m.
    static V Walk(Arena w, int side)
    {
        V to = w.B[1 - side].P - w.B[side].P;
        float d = to.Length();
        if (d < .01f) return V.UnitX;
        V go = V.Cross(V.UnitY, to / d) + to / d * ((d - 8) * .3f);
        return go.LengthSquared() > 1 ? V.Normalize(go) : go;
    }

    static double Fight(Loadout a, Player p, Loadout b, Player q, V start, int seat, int[] keys = null)
    {
        var w = seat == 0 ? new Arena(Laws, a, b) : new Arena(Laws, b, a);
        Spawn.Place(w, start.X);
        for (int k = 0; k < w.B.Length; k += 2) if (w.B[k] != null) w.B[k].P += new V(start.Z, start.Y, 0);
        while (!w.Finished)
        {
            InputFrame mine = p.Read(w, seat), other = q == null ? AgentPilot.Read(w, 1 - seat) : q.Read(w, 1 - seat);
            if (a.Body == null || walk) mine.Move = Walk(w, seat);
            if (b.Body == null) other.Move = Walk(w, 1 - seat);
            if (seat == 0) w.Step(mine, other); else w.Step(other, mine);
        }
        if (keys != null) lock (keys) for (int i = 0; i < 4; i++) keys[i] += p.Time[i];
        return w.Winner < 0 ? .5 : w.Winner == seat ? 1 : 0;
    }

    static V[] Starts(int n, int seed)
    {
        var r = new Random(seed);
        return Enumerable.Range(0, n).Select(i => new V(8 + 8f * (i + .5f) / n, (float)r.NextDouble() * 4, (float)r.NextDouble() * 6 - 3)).ToArray();
    }

    static double[] Row(Loadout a, Habit habit, int lag, Loadout[] field, V[] starts, bool parallel = false, int[] keys = null)
    {
        var row = new double[field.Length];
        void One(int j)
        {
            for (int s = 0; s < starts.Length; s++)
                row[j] += Fight(a, new Player(habit, lag, 1000 * j + s), field[j], null, starts[s], (s + j) & 1, keys) / starts.Length;
        }
        if (parallel) Parallel.For(0, field.Length, One); else for (int j = 0; j < field.Length; j++) One(j);
        return row;
    }

    const int Lag = 12;
    static readonly float[] Threats = { 3, 5, 8, 12 }, Nears = { 3, 4.5f, 6, 8, 11 }, Riches = { .15f, .25f, .35f, .5f, .7f };

    static Habit Change(Habit h, Random r, int keys, int times)
    {
        h = h.Copy();
        for (int i = 0; i < times; i++)
        {
            int what = r.Next(11);
            if (what < 8) h.Press[what] = (Key)r.Next(keys);
            else if (what == 8) h.Threat = Threats[r.Next(Threats.Length)];
            else if (what == 9) h.Near = Nears[r.Next(Nears.Length)];
            else h.Rich = Riches[r.Next(Riches.Length)];
        }
        return h;
    }

    static Habit Practise(Loadout a, Loadout[] field, int keys, int size, int seed, Habit known = null)
    {
        var r = new Random(seed);
        var starts = Starts(6, seed + 500);
        var tries = new List<Habit>();
        for (int k = 0; k < keys; k++) tries.Add(Habit.Always((Key)k));
        if (known != null) tries.Add(known);
        while (tries.Count < size) tries.Add(Change(tries[r.Next(Math.Min(tries.Count, keys + 1))], r, keys, 11));
        var best = new List<(double Score, Habit Habit)>();
        for (int round = 0; round < 5; round++)
        {
            var scores = new double[tries.Count];
            Parallel.For(0, tries.Count, i => scores[i] = Row(a, tries[i], Lag, field, starts).Average());
            best = best.Concat(tries.Select((h, i) => (scores[i], h))).OrderByDescending(x => x.Item1).Take(8).ToList();
            tries = best.SelectMany(b => Enumerable.Range(0, size / 16).Select(_ => Change(b.Habit, r, keys, 1 + r.Next(3)))).ToList();
        }
        // Six starts are easy to fit by luck, so the finalists and the plain habits meet again on eighteen others.
        var last = best.Select(b => b.Habit).Concat(Enumerable.Range(0, keys).Select(k => Habit.Always((Key)k))).ToList();
        if (known != null) last.Add(known);
        var check = Starts(18, 300);
        var final = new double[last.Count];
        Parallel.For(0, last.Count, i => final[i] = Row(a, last[i], Lag, field, check).Average());
        return last[Array.IndexOf(final, final.Max())];
    }

    static string Name(Habit h)
    {
        string[] key = { "松", "左", "右", "双" };
        string Part(int i) => string.Concat(h.Press.Skip(i).Take(4).Select(k => key[(int)k]));
        return $"平时{Part(0)} 来袭{Part(4)}（来袭{h.Threat}米 近{h.Near}米 灵力{h.Rich:P0}）";
    }

    public static int Run(List<Loadout> all, int size, bool walking)
    {
        walk = walking;
        var test = Starts(24, 99).Concat(Starts(24, 7)).ToArray();
        var good = new Habit[all.Count];
        Console.WriteLine("招式\t乱按\t不按\t只按左\t只按右\t左右都按\t会按但慢半拍\t会按\t不许用右键\t右键带来\t变好/变差的对手\t按键时间 松/左/右/双\t习惯（每组四格：远灵力少、远灵力足、近灵力少、近灵力足）");
        for (int n = 0; n < all.Count; n++)
        {
            Loadout a = all[n];
            var field = all.Where((x, i) => i != n).ToArray();
            double[] R(Habit h, int lag = Lag, int[] keys = null) => Row(a, h, lag, field, test, true, keys);
            // The same amount of practise with and without the right button, so that the gain is the button's.
            bool button = Reads(a, "alt");
            if (!button && !Reads(a, "held"))
            {
                good[n] = Habit.Always(Key.Left);
                Console.WriteLine(a.Name + "\t不看按键，胜率 " + P(R(good[n])));
                continue;
            }
            Habit first = Practise(a, field, 2, size, 1), two = Practise(a, field, 2, size, 2, first);
            Habit three = button ? Practise(a, field, 4, size, 2, first) : two;
            good[n] = three;
            var time = new int[4];
            double[] with = R(three, Lag, time), without = R(two);
            int better = with.Zip(without, (x, y) => x - y > .1).Count(x => x), worse = with.Zip(without, (x, y) => y - x > .1).Count(x => x);
            Console.WriteLine(string.Join("\t", a.Name, P(R(null)), P(R(Habit.Always(Key.None))), P(R(Habit.Always(Key.Left))), button ? P(R(Habit.Always(Key.Right))) : "", button ? P(R(Habit.Always(Key.Both))) : "",
                P(R(three, 36)), P(with), P(without), button ? $"{(with.Average() - without.Average()) * 100:+0;-0;0}" : "没有右键", button ? better + "/" + worse : "",
                string.Join("/", time.Select(t => $"{100.0 * t / time.Sum():F0}")), Name(three)));
        }

        if (walk) return 0;
        // Everybody practised: the league again, with both sides using their best habits.
        var wins = new double[all.Count];
        var gate = new object();
        Parallel.For(0, all.Count * all.Count, c =>
        {
            int i = c / all.Count, j = c % all.Count;
            if (i >= j) return;
            double won = 0;
            for (int s = 0; s < test.Length; s++)
                won += Fight(all[i], new Player(good[i], Lag, 0), all[j], new Player(good[j], Lag, 0), test[s], (s + i + j) & 1) / test.Length;
            lock (gate) { wins[i] += won; wins[j] += 1 - won; }
        });
        Console.WriteLine("双方都会按：" + string.Join("，", all.Select((l, i) => (l.Name, Rate: wins[i] / (all.Count - 1))).OrderByDescending(x => x.Rate).Select(x => $"{x.Name} {x.Rate:P0}")));
        return 0;
    }

    static bool Reads(Loadout l, string input)
    {
        return Scripts(l).Any(t => t.Split('\n').Any(line => !line.StartsWith("#") && line.Split(' ').Contains(input)));
    }

    static IEnumerable<string> Scripts(Loadout l)
    {
        return l.Weapons.Select(w => w.Technique).Append(l.Spell).Append(l.Body).Concat(l.Talismans.Select(t => t.Script)).Where(t => t != null);
    }

    static string P(double[] row) { return $"{row.Average() * 100:F0}%"; }
}
