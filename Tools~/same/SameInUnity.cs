using System;
using System.IO;
using UnityEngine;

// Runs the fights of Tests~/Same.cs inside Unity and writes the lines to a file. Started by Tools~/same.sh.
public static class SameInUnity
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Player()
    {
        if (!Application.isEditor) Application.Quit(Run());
    }

    public static int Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        try
        {
            string fight = Arg("-fight");
            string text = fight == null ? string.Join("\n", Same.Lines(Arg("-kits"))) + "\n" : Same.Trace(Arg("-kits"), int.Parse(fight), int.Parse(Arg("-last")));
            File.WriteAllText(Arg("-out") + ".part", text);
            File.Delete(Arg("-out"));
            File.Move(Arg("-out") + ".part", Arg("-out"));
            return 0;
        }
        catch (Exception e) { Debug.LogException(e); return 1; }
    }
}
