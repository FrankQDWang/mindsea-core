using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mindsea;
using V = System.Numerics.Vector3;

// duel <loadout dir> <loadout dir>: two agents fight under the draft laws from several distances.
static class DuelCommand
{
    static Loadout Load(string dir)
    {
        return Loadout.FromFiles(Path.GetFileName(dir.TrimEnd('/')), Directory.GetFiles(dir)
            .Select(f => new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f))));
    }

    public static void Run(string dirA, string dirB)
    {
        foreach (float distance in new[] { 8f, 12f, 16f })
            foreach (int seat in new[] { 0, 1 })
            {
                Loadout a = Load(dirA), b = Load(dirB);
                var w = seat == 0 ? new Arena(Laws.Draft02, a, b) : new Arena(Laws.Draft02, b, a);
                Spawn.Place(w, distance);
                var hits = new List<string>();
                while (!w.Finished)
                {
                    w.Step(Agent(w, 0), Agent(w, 1));
                    for (int i = 0; i < w.ImpactCount; i++)
                        if (w.Impacts[i].Damage > 0)
                            hits.Add((w.Tick / 60f).ToString("F1") + "s " + (w.Impacts[i].Body == seat ? a.Name : b.Name) + " -" + w.Impacts[i].Damage.ToString("F0"));
                }
                Console.WriteLine($"{distance,2} m seat {seat}: {a.Name} {w.HP[seat]:F0} HP, {b.Name} {w.HP[1 - seat]:F0} HP, {w.Tick / 60f:F1} s, sense {w.SenseUsed(seat)}/{w.SenseUsed(1 - seat)}, clashes {w.CrossContacts}, saturated {w.SaturatedTicks}");
                Console.WriteLine("     " + string.Join(", ", hits.Take(14)) + (hits.Count > 14 ? " … " + hits.Count + " hits" : ""));
            }
    }

    static InputFrame Agent(Arena w, int side)
    {
        return new InputFrame { Aim = V.Normalize(w.B[1 - side].P - w.B[side].P), Held = true };
    }
}
