using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Mindsea;
using V = System.Numerics.Vector3;

// The same fights must come out the same to the last bit wherever the engine runs. This file is compiled twice:
// into the command line tests and into the small Unity project of Tools~/same.sh. Each writes what it got, one line
// a fight, and the lines must equal Fixtures/same.txt. Nothing here may depend on the runtime: no System.Random, no Linq.
public static class Same
{
    const int Fights = 160;
    static readonly string[] Blueprints = { null, "料 寒铁 1 精铁 0.5\n工 淬寒泉 0.1 养灵", "料 赤铜 0.9", "料 雷击木 1.4\n工 养灵", "料 精铁 2\n工 折锻", "料 蚀骨 1.25", "料 玄铁 3" };

    /// <summary>What every fight ended with, and a print of every step on the way.</summary>
    public static List<string> Lines(string kits)
    {
        var lines = new List<string> { Numbers() };
        var all = Load(kits);
        for (int n = 0; n < Fights; n++) lines.Add(Fight(all, n, -1, null));
        return lines;
    }

    /// <summary>Every number of one fight in the steps up to a given one, as bits, to find where two runs part.</summary>
    public static string Trace(string kits, int fight, int last)
    {
        var text = new StringBuilder();
        Fight(Load(kits), fight, last, text);
        return text.ToString();
    }

    // Techniques bring their numbers as text, so reading text has to agree too.
    static string Numbers()
    {
        ulong hash = 14695981039346656037;
        seed = 11;
        for (int n = 0; n < 20000; n++)
        {
            var digits = new StringBuilder(Next(2) == 0 ? "-" : "").Append(Next(1024)).Append('.');
            for (int k = Next(n % 10 == 0 ? 24 : 9); k >= 0; k--) digits.Append((char)('0' + Next(10)));
            Mind mind = Mind.Compile("mindsea/2\na num " + digits + "\nf scale up a\npush f");
            Add(ref hash, mind.Step(default).Y);
        }
        return "数字 " + hash.ToString("x16");
    }

    static List<KeyValuePair<string, string>[]> Load(string kits)
    {
        var dirs = new List<string>(Directory.GetDirectories(Path.Combine(kits, "Loadouts")));
        dirs.AddRange(Directory.GetDirectories(Path.Combine(kits, "Strong")));
        dirs.Sort((a, b) => string.CompareOrdinal(Path.GetFileName(a), Path.GetFileName(b)));
        var all = new List<KeyValuePair<string, string>[]>();
        foreach (string dir in dirs)
        {
            string[] files = Directory.GetFiles(dir);
            Array.Sort(files, StringComparer.Ordinal);
            var kit = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("name", Path.GetFileName(dir).Normalize()) };
            foreach (string file in files) kit.Add(new KeyValuePair<string, string>(Path.GetFileName(file), File.ReadAllText(file)));
            all.Add(kit.ToArray());
        }
        return all;
    }

    static uint seed;
    static int Next(int below) { seed = seed * 1664525 + 1013904223; return (int)((seed >> 16) % (uint)below); }
    static float Part() { return Next(1025) / 512f - 1; }      // -1 to 1, exact in binary

    static string Fight(List<KeyValuePair<string, string>[]> all, int n, int last, StringBuilder text)
    {
        seed = (uint)(n * 7919 + 17);
        int i = n % all.Count, j = (i + 1 + n / all.Count * 7 + n % 5) % all.Count;
        string print = n % 3 == 0 ? Blueprints[n / 3 % Blueprints.Length] : null;
        var w = new Arena(Laws.Draft02, Kit(all[i], print), Kit(all[j], null));
        Spawn.Place(w, 8 + n % 9);
        ulong hash = 14695981039346656037;
        for (int k = 2; k < w.B.Length; k++)
            if (w.B[k] != null) foreach (float f in new[] { w.B[k].Mass, w.B[k].Radius, w.B[k].Material.Flow, w.B[k].Material.Edge, w.B[k].Material.Heat, w.B[k].Material.Thunder }) Add(ref hash, f);
        InputFrame x = default, y = default;
        var late = new[] { new AgentPilot.Reaction(), new AgentPilot.Reaction() };
        while (!w.Finished)
        {
            if (w.Tick % 15 == 0)
            {
                x = Keys(w, 0, n, late[0], x);
                y = Keys(w, 1, n, late[1], y);
            }
            w.Step(x, y);
            Print(w, ref hash, w.Tick <= last ? text : null);
        }
        return n + " " + all[i][0].Value + (print == null ? "" : "*") + " " + all[j][0].Value + " 步 " + w.Tick + " 胜 " + w.Winner + " " + hash.ToString("x16");
    }

    static Loadout Kit(KeyValuePair<string, string>[] files, string print)
    {
        var use = new List<KeyValuePair<string, string>>();
        for (int k = 1; k < files.Length; k++) use.Add(files[k]);
        if (print != null) use.Add(new KeyValuePair<string, string>("1.craft", print));
        return Loadout.FromFiles(files[0].Value, use);
    }

    // The agent's own keys, and in most fights a hand that walks, lets go and looks a little aside.
    static InputFrame Keys(Arena w, int side, int n, AgentPilot.Reaction late, InputFrame before)
    {
        InputFrame f = AgentPilot.Read(w, side, 1, n % 2 == 0 ? null : late);
        if (n % 4 == 0) return f;
        f.Held = Next(4) > 0;
        f.Alt = Next(3) == 0;
        f.Shield |= Next(3) == 0;
        f.Move = Next(2) == 0 ? new V(Part(), Part() / 2, Part()) : before.Move;
        if (Next(4) == 0) f.Aim = Exact.Normalize(f.Aim + new V(Part(), Part(), Part()) * .25f);
        return f;
    }

    static void Print(Arena w, ref ulong hash, StringBuilder text)
    {
        if (text != null) text.Append(w.Tick);
        for (int k = 0; k < w.B.Length; k++)
        {
            if (w.B[k] == null) { Add(ref hash, k, text); continue; }
            Add(ref hash, w.B[k].P, text);
            Add(ref hash, w.B[k].Velocity, text);
        }
        for (int s = 0; s < 2; s++)
        {
            Add(ref hash, w.HP[s], text); Add(ref hash, w.Qi[s], text); Add(ref hash, w.Strain[s], text); Add(ref hash, w.LastScale[s], text);
            Add(ref hash, w.Burn[s], text); Add(ref hash, w.Chill[s], text); Add(ref hash, w.Daze[s], text); Add(ref hash, w.SpellCharge[s], text);
            Add(ref hash, w.ShieldHard[s], text); Add(ref hash, w.ShieldAt[s], text); Add(ref hash, w.ShieldTired[s], text); Add(ref hash, w.ShieldSpent[s], text);
            Add(ref hash, w.FieldAt[s], text); Add(ref hash, w.FieldLeft[s], text); Add(ref hash, w.MoveCommand[s], text);
            Add(ref hash, w.VeinHeld[s] + 4f * w.Hits[s], text);
        }
        for (int k = 0; k < w.ImpactCount; k++) { Add(ref hash, w.Impacts[k].Point, text); Add(ref hash, w.Impacts[k].Normal, text); Add(ref hash, w.Impacts[k].Speed, text); Add(ref hash, w.Impacts[k].Damage, text); }
        for (int k = 0; k < w.EventCount; k++) { Add(ref hash, w.Events[k].Point, text); Add(ref hash, w.Events[k].Direction, text); Add(ref hash, w.Events[k].Strength, text); }
        if (text != null) text.Append('\n');
    }

    static void Add(ref ulong hash, V v, StringBuilder text) { Add(ref hash, v.X, text); Add(ref hash, v.Y, text); Add(ref hash, v.Z, text); }

    static void Add(ref ulong hash, float f, StringBuilder text = null)
    {
        int bits = BitConverter.SingleToInt32Bits(f);
        for (int shift = 0; shift < 32; shift += 8) hash = (hash ^ (byte)(bits >> shift)) * 1099511628211;
        if (text != null) text.Append(' ').Append(bits.ToString("x8"));
    }
}
