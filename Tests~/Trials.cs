using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Mindsea;
using V = System.Numerics.Vector3;

// Command line tools for trying loadouts out. Agents fly both sides under the draft laws.
static class Trials
{
    static readonly Laws Laws = Laws.Draft02;
    static float hold = 1;      // how much of the time the first loadout holds its main key
    static string trace;        // where to write the first fight, one row every 0.1 s
    static readonly JsonSerializerOptions Json = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static int Run(string[] args)
    {
        try
        {
            var dirs = new List<string>();
            bool json = false, walk = false;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--json") json = true;
                else if (args[i] == "--walk") walk = true;
                else if (args[i] == "--trace" && i + 1 < args.Length) trace = args[++i];
                else if (args[i] == "--hold" && i + 1 < args.Length && float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out hold)) i++;
                else dirs.Add(args[i]);
            }
            if (args[0] == "check" && dirs.Count == 1) return Check(dirs[0]);
            if (args[0] == "duel" && dirs.Count == 2) return Duel(dirs[0], dirs[1], json);
            if (args[0] == "league" && dirs.Count >= 2) return League(dirs);
            if (args[0] == "skill" && dirs.Count >= 2) return Skill.Run(dirs.Select(Load).ToList(), 96, walk);
        }
        catch (Exception e) when (e is FormatException || e is IOException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        Console.Error.WriteLine("check <配置>\nduel <配置> <配置> [--json] [--trace 文件.csv] [--hold 0.6]\nleague <配置> <配置> ...\nskill <配置> <配置> ... [--walk]");
        return 2;
    }

    public static Loadout Load(string dir)
    {
        return Loadout.FromFiles(Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), Directory.GetFiles(dir)
            .Select(f => new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f))));
    }

    static int Check(string dir)
    {
        var costs = new List<KeyValuePair<string, int>>();
        var problems = Load(dir).Problems(Laws, costs);
        foreach (string p in problems) Console.WriteLine(p);
        foreach (var c in costs) Console.WriteLine(c.Key + " 神识 " + c.Value);
        Console.WriteLine("合计 " + costs.Sum(c => c.Value) + "，上限 " + Laws.Sense + (problems.Count == 0 ? "，可以上场" : "，还不能上场"));
        return problems.Count == 0 ? 0 : 1;
    }

    // One fight ------------------------------------------------------------------------

    sealed class Hit { public float Time { get; set; } public string By { get; set; } public float Damage { get; set; } }

    sealed class WeaponReport
    {
        public string File { get; set; }
        public int Hits { get; set; }
        public float Damage { get; set; }
        /// <summary>Times it flew past within 2 m of the foe, faster than 3 m/s, without wounding.</summary>
        public int NearMisses { get; set; }
        public float ClosestMiss { get; set; } = float.NaN;
        public float AverageSpeedNearFoe { get; set; }
        /// <summary>Share of the fight spent beyond link range or without qi, when it cannot be controlled.</summary>
        public float OutOfControl { get; set; }
    }

    sealed class BurstReport { public float Time { get; set; } public List<string> Reached { get; set; } }

    sealed class SideReport
    {
        public string Name { get; set; }
        public float Life { get; set; }
        public float SelfDamage { get; set; }
        public List<Hit> Wounds { get; } = new List<Hit>();
        public List<WeaponReport> Weapons { get; } = new List<WeaponReport>();
        public int Casts { get; set; }
        public float SpellDamage { get; set; }
        /// <summary>Life the shield saved, and the qi it used.</summary>
        public float ShieldSaved { get; set; }
        public float ShieldSpent { get; set; }
        public List<BurstReport> Bursts { get; } = new List<BurstReport>();
        /// <summary>When each talisman went off, one list per talisman.</summary>
        public List<float>[] Talismans { get; set; }
        /// <summary>Seconds spent as the only pilot in the vein.</summary>
        public float VeinHeld { get; set; }
        public float AverageQi { get; set; }
        /// <summary>Share of the fight with less than 5% qi.</summary>
        public float OutOfQi { get; set; }
        /// <summary>Share of the fight in which the techniques asked for more than one and a half times the force there is.</summary>
        public float OutOfForce { get; set; }
    }

    sealed class FightReport
    {
        public float Distance { get; set; }
        public int Seat { get; set; }
        public string Winner { get; set; }
        /// <summary>False when time ran out.</summary>
        public bool Finished { get; set; }
        /// <summary>"knockout", "vein" or "time".</summary>
        public string End { get; set; }
        public float Seconds { get; set; }
        public float AverageDistance { get; set; }
        public float InSight { get; set; }
        public SideReport[] Sides { get; set; }
    }

    static FightReport Fight(Loadout a, Loadout b, float distance, int seat, TextWriter log = null)
    {
        var w = seat == 0 ? new Arena(Laws, a, b) : new Arena(Laws, b, a);
        Spawn.Place(w, distance);
        Loadout[] by = seat == 0 ? new[] { a, b } : new[] { b, a };
        var sides = by.Select(l => new SideReport { Name = l.Name, Talismans = l.Talismans.Select(t => new List<float>()).ToArray() }).ToArray();
        for (int s = 0; s < 2; s++)
            for (int slot = 0; slot < by[s].Weapons.Length; slot++)
                sides[s].Weapons.Add(new WeaponReport { File = slot + 1 + "." + by[s].Weapons[slot].Material.Id + ".mind" });

        int weapons = 2 + 2 * w.WeaponSlots, sight = 0;
        double apart = 0;
        var last = new float[weapons];
        var near = new float[weapons];      // closest approach of the pass under way, NaN when there is none
        var speeds = new double[weapons];
        var passes = new int[weapons];
        Array.Fill(near, float.NaN);
        var life = new[] { w.HP[0], w.HP[1] };
        while (!w.Finished)
        {
            if (log != null && w.Tick % 6 == 0) Row(log, w, seat, by);
            w.Step(AgentPilot.Read(w, 0, seat == 0 ? hold : 1), AgentPilot.Read(w, 1, seat == 1 ? hold : 1));
            float time = MathF.Round(w.Tick / 60f, 1);
            for (int i = 0; i < w.ImpactCount; i++)
            {
                Impact hit = w.Impacts[i];
                if (hit.Damage <= 0) continue;
                float damage = Math.Min(hit.Damage, life[hit.Body]);
                life[hit.Body] -= damage;
                int source = hit.Other & 1;
                bool spell = hit.Other >= weapons;
                SideReport attacker = sides[source];
                string file = spell ? w.Charged(source) ? "spell.charge.mind" : "spell.mind" : attacker.Weapons[hit.Other / 2 - 1].File;
                sides[hit.Body].Wounds.Add(new Hit { Time = time, By = attacker.Name + "/" + file, Damage = MathF.Round(damage, 1) });
                if (source == hit.Body) { attacker.SelfDamage += damage; continue; }
                if (spell) { attacker.SpellDamage += damage; continue; }
                WeaponReport weapon = attacker.Weapons[hit.Other / 2 - 1];
                weapon.Hits++;
                weapon.Damage += damage;
                near[hit.Other] = float.NaN;
                last[hit.Other] = 0;        // leaving after a hit is not a miss
            }
            for (int i = 0; i < w.EventCount; i++)
            {
                if (w.Events[i].Kind == EventKind.Cast) sides[w.Events[i].Side].Casts++;
                if (w.Events[i].Kind == EventKind.Talisman) sides[w.Events[i].Side].Talismans[w.Events[i].Index].Add(time);
                if (w.Events[i].Kind == EventKind.Burst) sides[w.Events[i].Side].Bursts.Add(new BurstReport { Time = time, Reached = Reached(w, w.Events[i], weapons) });
            }
            for (int k = 2; k < weapons; k++)
            {
                if (w.B[k] == null) continue;
                WeaponReport weapon = sides[k & 1].Weapons[k / 2 - 1];
                Body foe = w.B[1 - (k & 1)];
                float d = (w.B[k].P - foe.P).Length();
                if (d < last[k]) near[k] = d;
                else if (near[k] < 2 && (w.B[k].Velocity - foe.Velocity).Length() > 3)
                {
                    weapon.NearMisses++;
                    if (!(weapon.ClosestMiss <= near[k])) weapon.ClosestMiss = near[k];
                    speeds[k] += (w.B[k].Velocity - foe.Velocity).Length();
                    passes[k]++;
                    near[k] = float.NaN;
                }
                else near[k] = float.NaN;
                last[k] = d;
                if ((w.B[k].P - w.B[k & 1].P).Length() > Laws.LinkRange || w.Qi[k & 1] <= 0) weapon.OutOfControl++;
            }
            for (int s = 0; s < 2; s++)
            {
                sides[s].AverageQi += w.Qi[s] / Laws.Qi;
                if (w.Qi[s] < .05f * Laws.Qi) sides[s].OutOfQi++;
                if (w.Strain[s] > 1.5f) sides[s].OutOfForce++;
            }
            float gap = (w.B[0].P - w.B[1].P).Length();
            apart += gap;
            if (gap <= Laws.SightRange) sight++;
        }
        for (int s = 0; s < 2; s++)
        {
            SideReport side = sides[s];
            side.Life = MathF.Round(w.HP[s], 1);
            side.VeinHeld = MathF.Round(w.VeinHeld[s] / 60f, 1);
            side.SelfDamage = MathF.Round(side.SelfDamage, 1);
            side.SpellDamage = MathF.Round(side.SpellDamage, 1);
            side.ShieldSaved = MathF.Round(w.ShieldSaved[s], 1);
            side.ShieldSpent = MathF.Round(w.ShieldSpent[s]);
            side.AverageQi = MathF.Round(side.AverageQi / w.Tick, 2);
            side.OutOfQi = MathF.Round(side.OutOfQi / w.Tick, 2);
            side.OutOfForce = MathF.Round(side.OutOfForce / w.Tick, 2);
            for (int slot = 0; slot < side.Weapons.Count; slot++)
            {
                WeaponReport weapon = side.Weapons[slot];
                int k = s + 2 + 2 * slot;
                weapon.Damage = MathF.Round(weapon.Damage, 1);
                weapon.OutOfControl = MathF.Round(weapon.OutOfControl / w.Tick, 2);
                weapon.AverageSpeedNearFoe = passes[k] == 0 ? 0 : MathF.Round((float)(speeds[k] / passes[k]), 1);
                weapon.ClosestMiss = float.IsNaN(weapon.ClosestMiss) ? -1 : MathF.Round(weapon.ClosestMiss, 2);
            }
        }
        bool fell = w.HP[0] <= 0 || w.HP[1] <= 0, vein = w.VeinHeld.Max() >= Laws.VeinTicks;
        return new FightReport
        {
            Distance = distance, Seat = seat, Seconds = MathF.Round(w.Tick / 60f, 1),
            Winner = w.Winner < 0 ? "" : w.Winner == seat ? a.Name : b.Name,
            Finished = fell || vein, End = fell ? "knockout" : vein ? "vein" : "time",
            AverageDistance = MathF.Round((float)(apart / w.Tick), 1), InSight = MathF.Round((float)sight / w.Tick, 2),
            Sides = new[] { sides[seat], sides[1 - seat] },
        };
    }

    static List<string> Reached(Arena w, WorldEvent burst, int weapons)
    {
        var reached = new SortedSet<string>();
        for (int k = 0; k < w.B.Length; k++)
        {
            Body b = w.B[k];
            if (b == null) continue;
            V d = b.P - burst.Point;
            d.Y -= Math.Clamp(d.Y, -b.HalfHeight, b.HalfHeight);
            if (d.Length() - b.Radius < w.BurstRange(burst.Side))
                reached.Add(((k & 1) == burst.Side ? "own " : "foe ") + (k < 2 ? "pilot" : k < weapons ? "weapon" : "spell"));
        }
        return reached.ToList();
    }

    // Side a is always the first loadout, whichever seat it has.
    static void Row(TextWriter log, Arena w, int seat, Loadout[] by)
    {
        var names = new List<string> { "t" };
        var row = new List<string> { Text(w.Tick / 60f) };
        void Add(string name, params (string, float)[] values)
        {
            foreach (var (part, value) in values) { names.Add(name + "." + part); row.Add(float.IsNaN(value) ? "" : Text(value)); }
        }
        for (int n = 0; n < 2; n++)
        {
            int side = n == 0 ? seat : 1 - seat;
            string who = n == 0 ? "a" : "b";
            Add(who, ("hp", w.HP[side]), ("qi", w.Qi[side]), ("vein", w.VeinHeld[side] / 60f), ("incoming", w.Echo[side].Valid ? 1 : 0));
            for (int k = side; k < w.B.Length; k += 2)
            {
                bool weapon = k >= 2 && k < 2 + 2 * w.WeaponSlots;
                if (weapon && k / 2 > by[side].Weapons.Length || k >= 2 && !weapon && w.SpellIndex(side) < 0) continue;
                Body b = w.B[k];
                V p = b?.P ?? new V(float.NaN), v = b?.Velocity ?? new V(float.NaN);
                Add(who + "." + (k < 2 ? "pilot" : weapon ? k / 2 + "." + b.Material.Id : "spell"),
                    ("x", p.X), ("y", p.Y), ("z", p.Z), ("vx", v.X), ("vy", v.Y), ("vz", v.Z));
            }
        }
        if (w.Tick == 0) log.WriteLine(string.Join(",", names));
        log.WriteLine(string.Join(",", row));
    }

    static string Text(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);

    static List<FightReport> Series(Loadout a, Loadout b)
    {
        var fights = new List<FightReport>();
        foreach (float distance in new[] { 8f, 12f, 16f })
            foreach (int seat in new[] { 0, 1 }) fights.Add(Fight(a, b, distance, seat));
        return fights;
    }

    // Commands -------------------------------------------------------------------------

    static int Duel(string dirA, string dirB, bool json)
    {
        Loadout a = Load(dirA), b = Load(dirB);
        if (trace != null) using (var log = new StreamWriter(trace)) Fight(a, b, 8, 0, log);
        var fights = Series(a, b);
        if (json) { Console.WriteLine(JsonSerializer.Serialize(fights, Json)); return 0; }
        foreach (FightReport f in fights)
        {
            Console.WriteLine($"{f.Distance} m，换位 {f.Seat}：{(f.Winner == "" ? "平手" : f.Winner + " 胜")}，{f.Seconds} 秒{(f.End == "time" ? "（时间到）" : f.End == "vein" ? "（占满灵脉）" : "")}，平均相距 {f.AverageDistance} m，互相可见 {f.InSight:P0}");
            foreach (SideReport s in f.Sides)
            {
                Console.WriteLine($"  {s.Name}：剩 {s.Life} 血，独占灵脉 {s.VeinHeld} 秒，灵力平均 {s.AverageQi:P0}、见底 {s.OutOfQi:P0}，推力不够 {s.OutOfForce:P0}，法术 {s.Casts} 次伤 {s.SpellDamage}，{(s.ShieldSpent > 0 ? $"灵盾挡下 {s.ShieldSaved}、花灵力 {s.ShieldSpent}，" : "")}符咒触发 {string.Join("/", s.Talismans.Select(t => t.Count))}，误伤自己 {s.SelfDamage}");
                foreach (WeaponReport w in s.Weapons)
                    Console.WriteLine($"    {w.File}：命中 {w.Hits} 次伤 {w.Damage}，擦过 {w.NearMisses} 次{(w.ClosestMiss < 0 ? "" : $"（最近 {w.ClosestMiss} m，平均速度 {w.AverageSpeedNearFoe} m/s）")}，失控 {w.OutOfControl:P0}");
                if (s.Wounds.Count > 0)
                    Console.WriteLine("    受伤：" + string.Join("，", s.Wounds.Take(12).Select(h => $"{h.Time}s {h.By} {h.Damage}")) + (s.Wounds.Count > 12 ? $" 等 {s.Wounds.Count} 次" : ""));
            }
        }
        return 0;
    }

    static int League(List<string> dirs)
    {
        Loadout[] all = dirs.Select(Load).ToArray();
        var wins = new double[all.Length];
        for (int i = 0; i < all.Length; i++)
            for (int j = i; j < all.Length; j++)
            {
                var fights = Series(all[i], all[j]);
                double won = fights.Average(f => f.Winner == "" || i == j ? .5 : f.Winner == all[i].Name ? 1 : 0);
                if (i != j) { wins[i] += won; wins[j] += 1 - won; }
                var sides = fights.SelectMany(f => f.Sides).ToArray();
                float spell = sides.Sum(s => s.SpellDamage), sword = sides.Sum(s => s.Weapons.Sum(w => w.Damage)), own = sides.Sum(s => s.SelfDamage);
                float total = Math.Max(1, spell + sword + own);
                float biggest = sides.SelectMany(s => s.Wounds).Select(h => h.Damage).DefaultIfEmpty().Max();
                Console.WriteLine($"{all[i].Name} 对 {all[j].Name}：{(i == j ? "同套" : $"胜率 {won:P0}")}，{fights.Min(f => f.Seconds):F0}-{fights.Max(f => f.Seconds):F0} 秒，拖满 {fights.Count(f => !f.Finished)}/{fights.Count}，占灵脉取胜 {fights.Count(f => f.End == "vein")}/{fights.Count}，伤害来自兵器 {sword / total:P0}、法术 {spell / total:P0}、误伤 {own / total:P0}，最重一击 {biggest:F0}");
            }
        Console.WriteLine("总胜率：" + string.Join("，", all.Select((l, i) => new { l.Name, Rate = wins[i] / (all.Length - 1) }).OrderByDescending(x => x.Rate).Select(x => $"{x.Name} {x.Rate:P0}")));
        return 0;
    }
}
