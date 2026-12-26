using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Mindsea
{
    /// <summary>A raw material. Every value but Mass is for the material itself, Mass is for one part of it.</summary>
    public sealed class Stuff
    {
        public string Name;
        public float Mass, Bulk = 1, Flow = 1, Edge = 1;
        /// <summary>Fire is +, cold is -. Thunder is +, decay is -.</summary>
        public float Heat, Thunder;
    }

    /// <summary>One step of the making. The first five multiply. Heat and Thunder are the direction a quenching pushes the nature in.</summary>
    public sealed class Work
    {
        public string Name;
        public float Mass = 1, Bulk = 1, Flow = 1, Edge = 1, Nature = 1;
        public float Heat, Thunder;
        public bool Quenches { get { return Heat != 0 || Thunder != 0; } }
    }

    /// <summary>What a maker writes down: materials and works, no other numbers. ToString gives the text that reads back as the same blueprint.</summary>
    public sealed class Blueprint
    {
        public readonly struct Part
        {
            public readonly Stuff Stuff;
            public readonly double Amount;
            public Part(Stuff stuff, double amount) { Stuff = stuff; Amount = amount; }
        }

        public readonly struct Step
        {
            public readonly Work Work;
            /// <summary>How far a quenching goes. Other works ignore it.</summary>
            public readonly double Amount;
            public Step(Work work, double amount) { Work = work; Amount = amount; }
        }

        public readonly string Name;
        public readonly Part[] Parts;
        public readonly Step[] Works;
        public Blueprint(string name, Part[] parts, Step[] works) { Name = name; Parts = parts; Works = works; }

        public override string ToString()
        {
            string text = "器 " + Name + "\n料";
            foreach (Part p in Parts) text += " " + p.Stuff.Name + " " + Crafting.Say(p.Amount);
            if (Works.Length > 0) text += "\n工";
            foreach (Step w in Works) text += " " + w.Work.Name + (w.Work.Quenches ? " " + Crafting.Say(w.Amount) : "");
            return text + "\n";
        }
    }

    /// <summary>Why a making failed: its nature blew the furnace up, or the piece is too light, too heavy, or takes more qi than its maker has.</summary>
    public enum Failure { None, Wild, Light, Heavy, Qi }

    /// <summary>What came out of the furnace.</summary>
    public sealed class Outcome
    {
        public Failure Failure;
        /// <summary>The failure in Chinese, or null.</summary>
        public string Why;
        /// <summary>The finished weapon, or null after a failure.</summary>
        public Material Material;
        /// <summary>The piece after the materials were joined and after each work. After a blown furnace the last one is where it happened.</summary>
        public readonly List<Material> Stages = new List<Material>();
        /// <summary>Qi the furnace took, and the share of flow lost because the materials fight each other.</summary>
        public float Qi, Clash;

        internal Outcome Fail(Failure failure, string why) { Failure = failure; Why = why; return this; }
    }

    /// <summary>
    /// How weapons come out of materials and works. A blueprint names only those two; every number follows from this table,
    /// so the same blueprint always gives the same weapon under the same laws.
    /// </summary>
    public sealed class Crafting
    {
        public Stuff[] Stuffs;
        public Work[] Works;
        public int MostStuffs = 3, MostWorks = 2;
        public float MostParts = 6;
        public float Quench = .2f, QuenchLeast = .05f, QuenchMost = .25f, QuenchFlow = .4f;     // how far a quenching goes, and the share of flow it costs per 1
        public float Wildest = .6f;                                                             // more nature than this blows the furnace up
        public float Lightest = .4f, Heaviest = 6;
        public float Radius = .12f;                                                             // of 1 kg of plain iron
        public float MeltQi = 200, WorkQi = 300;                                                // per kg

        /// <summary>The blueprints of the three weapons everybody has.</summary>
        public static readonly string Light = "器 轻剑\n料 精铁 1\n", Heavy = "器 重剑\n料 精铁 3\n", Stone = "器 石块\n料 青石 4\n";

        /// <summary>Reads a blueprint. Throws a FormatException that says in Chinese which line is wrong and why.</summary>
        public Blueprint Read(string text)
        {
            if (text == null || text.Length > 1024) throw new FormatException("图纸为空或太长");
            string name = null;
            var parts = new List<Blueprint.Part>();
            var works = new List<Blueprint.Step>();
            int line = 0;
            foreach (string raw in text.Split('\n'))
            {
                line++;
                string[] a = raw.Split('#')[0].Split(new[] { ' ', '\t', '\r', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
                if (a.Length == 0) continue;
                try
                {
                    if (a[0] == "器")
                    {
                        if (a.Length != 2 || a[1].Length > 12) throw new FormatException("器 后面写一个名字，最长 12 个字");
                        if (name != null) throw new FormatException("名字写了两次");
                        name = a[1];
                    }
                    else if (a[0] == "料") ReadStuffs(a, parts);
                    else if (a[0] == "工") ReadWorks(a, works);
                    else throw new FormatException("看不懂 " + a[0] + "，每行开头只能是 器、料、工");
                }
                catch (FormatException e) { throw new FormatException("第 " + line + " 行：" + e.Message); }
            }
            if (parts.Count == 0) throw new FormatException("缺少 料，写法是：料 精铁 1");
            return new Blueprint(name ?? "无名", parts.ToArray(), works.ToArray());
        }

        /// <summary>The weapon a blueprint gives. Throws a FormatException when it cannot be read or the making fails.</summary>
        public Material Make(string blueprint, float qi = float.PositiveInfinity)
        {
            Outcome made = Work(Read(blueprint), qi);
            if (made.Failure != Failure.None) throw new FormatException(made.Why);
            return made.Material;
        }

        void ReadStuffs(string[] a, List<Blueprint.Part> parts)
        {
            if (a.Length < 3 || a.Length % 2 != 1) throw new FormatException("料 要写成一对一对的名字和份数，比如：料 寒铁 1 精铁 0.5");
            for (int i = 1; i < a.Length; i += 2)
            {
                Stuff stuff = Stuffs.FirstOrDefault(s => s.Name == a[i]);
                if (stuff == null) throw new FormatException("没有叫 " + a[i] + " 的料，可用的有：" + string.Join(" ", Stuffs.Select(s => s.Name)));
                if (parts.Any(p => p.Stuff == stuff)) throw new FormatException(a[i] + " 写了两次，把份数加在一起写");
                double n = Number(a[i + 1]);
                if (!(n > 0 && n <= MostParts)) throw new FormatException(a[i] + " 的份数要大于 0，最多 " + Say(MostParts));
                parts.Add(new Blueprint.Part(stuff, n));
                if (parts.Count > MostStuffs) throw new FormatException("最多用 " + MostStuffs + " 种料");
            }
        }

        void ReadWorks(string[] a, List<Blueprint.Step> works)
        {
            for (int i = 1; i < a.Length; i++)
            {
                Work work = Works.FirstOrDefault(w => w.Name == a[i]);
                if (work == null) throw new FormatException("没有叫 " + a[i] + " 的工，可用的有：" + string.Join(" ", Works.Select(w => w.Name)));
                double amount = Quench;
                if (work.Quenches && i + 1 < a.Length && !double.IsNaN(Number(a[i + 1])))
                {
                    amount = Number(a[++i]);
                    if (!(amount >= QuenchLeast && amount <= QuenchMost)) throw new FormatException(work.Name + " 后面的数要在 " + Say(QuenchLeast) + " 到 " + Say(QuenchMost) + " 之间，不写就是 " + Say(Quench));
                }
                works.Add(new Blueprint.Step(work, amount));
                if (works.Count > MostWorks) throw new FormatException("最多做 " + MostWorks + " 道工");
            }
        }

        /// <summary>Follows a blueprint through the furnace of someone who can hold this much qi. The making stops where it fails.</summary>
        public Outcome Work(Blueprint print, float qi = float.PositiveInfinity)
        {
            double mass = 0, bulk = 0, flow = 0, edge = 0, heat = 0, thunder = 0, apart = 0;
            foreach (Blueprint.Part p in print.Parts)
            {
                Stuff s = p.Stuff;
                double m = p.Amount * s.Mass;
                mass += m; bulk += m * s.Bulk; flow += m * s.Flow; edge += m * s.Edge; heat += m * s.Heat; thunder += m * s.Thunder;
                apart += m * Math.Sqrt((double)s.Heat * s.Heat + (double)s.Thunder * s.Thunder);
            }
            bulk /= mass; flow /= mass; edge /= mass; heat /= mass; thunder /= mass;
            double clash = Math.Max(0, apart / mass - Math.Sqrt(heat * heat + thunder * thunder)), spent = MeltQi * mass;
            flow *= 1 - clash;
            var made = new Outcome { Clash = (float)clash };
            for (int i = 0; ; i++)
            {
                made.Stages.Add(new Material("craft", (float)mass, (float)(Radius * Math.Sqrt(mass * bulk)), (float)flow, (float)edge, (float)heat, (float)thunder));
                made.Qi = (float)spent;
                double wild = Math.Abs(heat) + Math.Abs(thunder);
                if (wild > Wildest + 1e-6)
                    return made.Fail(Failure.Wild, "炸炉：" + (i == 0 ? "合料" : print.Works[i - 1].Work.Name) + "以后性太烈，到了 " + Say(wild) + "，最多 " + Say(Wildest));
                if (i == print.Works.Length) break;
                Work k = print.Works[i].Work;
                double push = print.Works[i].Amount;
                spent += WorkQi * mass;
                mass *= k.Mass; bulk *= k.Bulk; flow *= k.Flow; edge *= k.Edge;
                heat = heat * k.Nature + k.Heat * push;
                thunder = thunder * k.Nature + k.Thunder * push;
                if (k.Quenches) flow *= 1 - QuenchFlow * push;
            }
            if (mass < Lightest) return made.Fail(Failure.Light, "废品：成品只有 " + Say(mass) + " kg，太轻，至少要 " + Say(Lightest));
            if (mass > Heaviest) return made.Fail(Failure.Heavy, "废品：成品有 " + Say(mass) + " kg，太重，最多 " + Say(Heaviest));
            if (spent > qi) return made.Fail(Failure.Qi, "废品：开炉要 " + Say(spent) + " 灵力，你最多有 " + Say(qi) + "。少放些料，或少做一道工");
            made.Material = print.Works.Length == 0 && print.Parts.Length == 1 && Common(print.Parts[0].Stuff.Name, print.Parts[0].Amount) is Material common
                ? common : made.Stages[made.Stages.Count - 1];
            return made;
        }

        /// <summary>The weapons everybody has keep their own numbers. By the formula a heavy sword would be 8 mm thicker.</summary>
        static Material Common(string stuff, double parts)
        {
            return stuff == "精铁" && parts == 1 ? Material.LightSword : stuff == "精铁" && parts == 3 ? Material.HeavySword : stuff == "青石" && parts == 4 ? Material.Stone : null;
        }

        static double Number(string s)
        {
            return Regex.IsMatch(s, @"\A[0-9]{1,4}(\.[0-9]{1,4})?\z") ? double.Parse(s, CultureInfo.InvariantCulture) : double.NaN;
        }

        internal static string Say(double x) { return x.ToString("0.####", CultureInfo.InvariantCulture); }

        public static Crafting Draft()
        {
            return new Crafting
            {
                Stuffs = new[]
                {
                    new Stuff { Name = "精铁", Mass = 1 },
                    new Stuff { Name = "青石", Mass = 1, Bulk = 1.5625f },
                    new Stuff { Name = "玄铁", Mass = 2, Bulk = .7f, Flow = .85f, Edge = 1.1f },
                    new Stuff { Name = "青竹", Mass = .4f, Bulk = 1.5f, Flow = 1.2f, Edge = .85f },
                    new Stuff { Name = "寒铁", Mass = 1.1f, Flow = .95f, Heat = -.4f },
                    new Stuff { Name = "赤铜", Mass = 1.1f, Flow = 1.05f, Edge = .95f, Heat = .4f },
                    new Stuff { Name = "雷击木", Mass = .7f, Bulk = 1.5f, Flow = 1.05f, Edge = .95f, Thunder = .4f },
                    new Stuff { Name = "蚀骨", Mass = .8f, Bulk = 1.3f, Edge = .95f, Thunder = -.4f },
                },
                Works = new[]
                {
                    new Work { Name = "提纯", Nature = 1.25f, Mass = .8f },
                    new Work { Name = "折锻", Edge = 1.12f, Bulk = .75f, Flow = .9f },
                    new Work { Name = "养灵", Flow = 1.12f, Edge = .88f, Nature = .6f },
                    new Work { Name = "淬寒泉", Heat = -1 },
                    new Work { Name = "淬地火", Heat = 1 },
                    new Work { Name = "淬雷池", Thunder = 1 },
                    new Work { Name = "淬蚀水", Thunder = -1 },
                },
            };
        }
    }
}
