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

    /// <summary>A mindsea/3 script bound to one body. It pushes that body when its condition holds.</summary>
    public readonly struct Talisman
    {
        public const int Self = 0, Spell = -1;
        /// <summary>Self, Spell, or a weapon slot counted from 1.</summary>
        public readonly int Target;
        public readonly string Script;
        public Talisman(int target, string script) { Target = target; Script = script; }
    }

    /// <summary>
    /// Everything one pilot brings into a battle. Body may be null, in which case the pilot moves
    /// exactly as the stick says.
    /// </summary>
    public sealed class Loadout
    {
        public readonly string Name;
        public readonly Weapon[] Weapons;
        public readonly string Body, Spell;
        public readonly Talisman[] Talismans;

        public Loadout(string name, Weapon[] weapons, string body = null, string spell = null, Talisman[] talismans = null)
        {
            Name = name;
            Weapons = weapons;
            Body = string.IsNullOrWhiteSpace(body) ? null : body;
            Spell = string.IsNullOrWhiteSpace(spell) ? null : spell;
            Talismans = talismans ?? new Talisman[0];
        }

        /// <summary>
        /// Builds a loadout from files named "1.light.mind", "2.heavy.mind" and "body.mind".
        /// The number is the weapon slot and the middle part is the material.
        /// Also "spell.mind", and "talisman1.self.mind" where the middle part is self, spell or a weapon slot.
        /// </summary>
        public static Loadout FromFiles(string name, IEnumerable<KeyValuePair<string, string>> files)
        {
            var slots = new SortedDictionary<int, Weapon>();
            string body = null, spell = null;
            var talismans = new SortedDictionary<int, Talisman>();
            foreach (var file in files)
            {
                string[] parts = file.Key.Split('.');
                if (parts[parts.Length - 1] != "mind") continue;
                if (file.Key == "body.mind") { body = file.Value; continue; }
                if (file.Key == "spell.mind") { spell = file.Value; continue; }
                int slot;
                if (parts.Length == 3 && (parts[0] == "talisman1" || parts[0] == "talisman2"))
                {
                    int target;
                    if (parts[1] == "self") target = Talisman.Self;
                    else if (parts[1] == "spell") target = Talisman.Spell;
                    else if (!int.TryParse(parts[1], out target) || target < 1)
                        throw new FormatException("Expected self, spell or a weapon slot, got " + file.Key);
                    int number = parts[0][8] - '0';
                    if (talismans.ContainsKey(number)) throw new FormatException("Talisman " + number + " is used twice");
                    talismans.Add(number, new Talisman(target, file.Value));
                    continue;
                }
                if (parts.Length != 3 || !int.TryParse(parts[0], out slot) || slot < 1)
                    throw new FormatException("Expected <slot>.<material>.mind, got " + file.Key);
                if (slots.ContainsKey(slot)) throw new FormatException("Weapon slot " + slot + " is used twice");
                slots.Add(slot, new Weapon(Material.Find(parts[1]), file.Value));
            }
            int next = 1;
            foreach (int used in slots.Keys)
                if (used != next++) throw new FormatException("Weapon slots must count up from 1 without gaps");
            var weapons = new Weapon[slots.Count];
            slots.Values.CopyTo(weapons, 0);
            var bound = new Talisman[talismans.Count];
            talismans.Values.CopyTo(bound, 0);
            return new Loadout(name, weapons, body, spell, bound);
        }
    }
}
