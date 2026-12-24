using System;
using System.Collections.Generic;

namespace Mindsea
{
    public readonly struct Weapon
    {
        public readonly Material Material;
        public readonly string Technique;
        public Weapon(Material material, string technique) { Material = material; Technique = technique; }
    }

    /// <summary>
    /// Everything one pilot brings into a battle. Body may be null, in which case the pilot moves
    /// exactly as the stick says.
    /// </summary>
    public sealed class Loadout
    {
        public readonly string Name;
        public readonly Weapon[] Weapons;
        public readonly string Body;

        public Loadout(string name, Weapon[] weapons, string body = null)
        {
            Name = name;
            Weapons = weapons;
            Body = string.IsNullOrWhiteSpace(body) ? null : body;
        }

        /// <summary>
        /// Builds a loadout from files named "1.light.mind", "2.heavy.mind" and "body.mind".
        /// The number is the weapon slot and the middle part is the material.
        /// </summary>
        public static Loadout FromFiles(string name, IEnumerable<KeyValuePair<string, string>> files)
        {
            var slots = new SortedDictionary<int, Weapon>();
            string body = null;
            foreach (var file in files)
            {
                string[] parts = file.Key.Split('.');
                if (parts[parts.Length - 1] != "mind") continue;
                if (file.Key == "body.mind") { body = file.Value; continue; }
                int slot;
                if (parts.Length != 3 || !int.TryParse(parts[0], out slot) || slot < 1)
                    throw new FormatException("Expected <slot>.<material>.mind, got " + file.Key);
                if (slots.ContainsKey(slot)) throw new FormatException("Weapon slot " + slot + " is used twice");
                slots.Add(slot, new Weapon(Material.Find(parts[1]), file.Value));
            }
            var weapons = new Weapon[slots.Count];
            slots.Values.CopyTo(weapons, 0);
            return new Loadout(name, weapons, body);
        }
    }
}
