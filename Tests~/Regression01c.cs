using System;
using System.Globalization;
using System.IO;
using Mindsea;

// Replays every recorded 0.1c match and compares it with the published results.
// The records were produced by Mono on x64. HP may differ in the last float digits on
// other platforms, so HP uses a tolerance while the match outcome must be identical.
static class Regression01c
{
    const float HpTolerance = 0.01f;
    static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Fixtures", "0.1c");

    public static void Check()
    {
        foreach (string name in new[] { "round1", "round2", "round3", "round4", "matrix" }) CheckFile(name);
    }

    static void CheckFile(string name)
    {
        string[] lines = File.ReadAllLines(Path.Combine(Root, "Results", name + ".csv"));
        int failures = 0;
        float worst = 0;
        string firstFailure = "";
        for (int i = 1; i < lines.Length; i++)
        {
            string[] c = lines[i].Split(',');
            int seat = int.Parse(c[2]);
            int mute = int.Parse(c[5]);
            var duel = new Duel(Load("A", c[0]), Load("B", c[1]), seat, Number(c[3]), int.Parse(c[4]));
            duel.World.Mute[seat] = (mute & 1) != 0;
            duel.World.Mute[1 - seat] = (mute & 2) != 0;
            while (!duel.Finished) duel.Step();

            float hpA = duel.World.HP[seat], hpB = duel.World.HP[1 - seat];
            float diff = hpA - hpB;
            int outcome = Math.Abs(diff) <= 0.01f ? 0 : Math.Sign(diff);
            float error = Math.Max(Math.Abs(hpA - Number(c[7])), Math.Abs(hpB - Number(c[8])));
            worst = Math.Max(worst, error);
            if (outcome != int.Parse(c[6]) || error > HpTolerance)
            {
                if (failures++ == 0) firstFailure = "line " + (i + 1) + ": got " + hpA + " / " + hpB + ", recorded " + lines[i];
            }
        }
        string summary = name + ": " + (lines.Length - 1) + " matches, largest HP difference " + worst.ToString("G3", CultureInfo.InvariantCulture);
        if (failures > 0) throw new Exception(summary + ", " + failures + " mismatched. First: " + firstFailure);
        Console.WriteLine("ok " + summary);
    }

    static Entry Load(string player, string version)
    {
        string dir = Path.Combine(Root, "Players", player, version);
        string Read(string file) => File.ReadAllText(Path.Combine(dir, file));
        return new Entry(Read("blade.mind"), Read("stone.mind"), Read("input.csv"), Read("body.mind"));
    }

    static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
}
