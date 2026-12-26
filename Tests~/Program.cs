using System;
using System.Collections.Generic;
using System.IO;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "same") { foreach (string line in Same.Lines(args[1])) Console.WriteLine(line); return 0; }
        if (args.Length == 4 && args[0] == "same") { Console.Write(Same.Trace(args[1], int.Parse(args[2]), int.Parse(args[3]))); return 0; }
        if (args.Length == 2 && args[0] == "rounding") { var bad = Rounding.Problems(args[1]); foreach (string line in bad) Console.WriteLine(line); return bad.Count == 0 ? 0 : 1; }
        if (args.Length > 0) return Trials.Run(args);
        try
        {
            Sensors.Check();
            BodyTests.Check();
            Regression01c.Check();
            ArenaTests.Check();
            SameEverywhere();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
            return 1;
        }
        return 0;
    }

    static void SameEverywhere([System.Runtime.CompilerServices.CallerFilePath] string file = "")
    {
        string tests = Path.GetDirectoryName(file), known = Path.Combine(tests, "Fixtures", "same.txt");
        int missed = Rounding.Problems(new[] { new KeyValuePair<string, string>("a.cs", "using V = System.Numerics.Vector3; class A { float f; float B(float a, V v) { float x = a * f; x += a; f = (float)(a * a) + x; var w = -v; return V.Dot(v, w); } }") }).Count;
        if (missed != 4) throw new Exception("the source check sees " + missed + " of 4 unrounded sums");
        var loose = Rounding.Problems(Path.Combine(tests, "..", "Runtime"));
        if (loose.Count > 0) throw new Exception("these sums differ between Unity and .NET, see Tests~/Rounding.cs:\n" + string.Join("\n", loose));
        Console.WriteLine("ok every float operation in Runtime is rounded");
        var now = Same.Lines(tests);
        var then = File.ReadAllLines(known);
        int parted = 0;
        for (int i = 0; i < Math.Max(now.Count, then.Length); i++) if (i >= now.Count || i >= then.Length || now[i] != then[i]) parted++;
        if (parted > 0) throw new Exception(parted + " fights differ from Tests~/Fixtures/same.txt. If the laws or the kits were meant to change, write the file anew with Tools~/same.sh --write");
        Console.WriteLine("ok the same fights as recorded, to the last bit");
    }
}
