using System;
using System.Collections.Generic;

namespace Mindsea
{
    public readonly struct Weapon
    {
        public readonly Material Material;
        public readonly string Technique;
        /// <summary>When there is one, the weapon is made from it, and Material is only what the technique was written for.</summary>
        public readonly string Blueprint;
        public Weapon(Material material, string technique, string blueprint = null) { Material = material; Technique = technique; Blueprint = blueprint; }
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
        public readonly string Body, Spell, Field, Shield;
        /// <summary>Whether the field stands where its caster was, or further along the aim.</summary>
        public readonly bool FieldOnSelf;
        /// <summary>Whether the spell waits overhead and is fed while its key is held.</summary>
        public readonly bool Charged;
        public readonly Talisman[] Talismans;

        public Loadout(string name, Weapon[] weapons, string body = null, string spell = null, Talisman[] talismans = null, string field = null, bool fieldOnSelf = true,
            string shield = null, bool charged = false)
        {
            Name = name;
            Weapons = weapons;
            Body = string.IsNullOrWhiteSpace(body) ? null : body;
            Spell = string.IsNullOrWhiteSpace(spell) ? null : spell;
            Talismans = talismans ?? new Talisman[0];
            Field = string.IsNullOrWhiteSpace(field) ? null : field;
            FieldOnSelf = fieldOnSelf;
            Shield = string.IsNullOrWhiteSpace(shield) ? null : shield;
            Charged = charged && Spell != null;
        }

        /// <summary>
        /// Builds a loadout from files named "1.light.mind", "2.heavy.mind" and "body.mind".
        /// The number is the weapon slot and the middle part is the material.
        /// Also "spell.mind", and "talisman1.self.mind" where the middle part is self, spell or a weapon slot.
        /// "field.self.mind" or "field.aim.mind" takes the place of a spell.
        /// "spell.charge.mind" is a spell that can be fed before it flies, and "shield.self.mind" is the shield.
        /// "1.craft" is the blueprint of the weapon in slot 1. Without it the weapon is the common one its technique names.
        /// </summary>
        public static Loadout FromFiles(string name, IEnumerable<KeyValuePair<string, string>> files)
        {
            var slots = new SortedDictionary<int, Weapon>();
            string body = null, spell = null, field = null, shield = null;
            bool onSelf = true, charged = false;
            var talismans = new SortedDictionary<int, Talisman>();
            var blueprints = new Dictionary<int, string>();
            foreach (var file in files)
            {
                string[] parts = file.Key.Split('.');
                if (parts[parts.Length - 1] == "craft")
                {
                    int place;
                    if (parts.Length != 2 || !int.TryParse(parts[0], out place) || place < 1) throw new FormatException(file.Key + "：图纸的文件名要写成 1.craft，数字是兵器槽位");
                    blueprints.Add(place, file.Value);
                    continue;
                }
                if (parts[parts.Length - 1] != "mind") continue;
                if (file.Key == "body.mind") { body = file.Value; continue; }
                if (file.Key == "spell.mind" || file.Key == "spell.charge.mind")
                {
                    if (spell != null) throw new FormatException(file.Key + "：一套只能带一个法术，spell.mind 和 spell.charge.mind 留一个");
                    spell = file.Value;
                    charged = file.Key == "spell.charge.mind";
                    continue;
                }
                if (file.Key == "field.self.mind" || file.Key == "field.aim.mind")
                {
                    if (field != null) throw new FormatException(file.Key + "：一套只能带一个场，field.self.mind 和 field.aim.mind 留一个");
                    field = file.Value;
                    onSelf = file.Key == "field.self.mind";
                    continue;
                }
                if (file.Key == "shield.self.mind") { shield = file.Value; continue; }
                int slot;
                if (parts.Length == 3 && (parts[0] == "talisman1" || parts[0] == "talisman2"))
                {
                    int target;
                    if (parts[1] == "self") target = Talisman.Self;
                    else if (parts[1] == "spell") target = Talisman.Spell;
                    else if (!int.TryParse(parts[1], out target) || target < 1)
                        throw new FormatException(file.Key + "：符咒的目标要写 self、spell 或兵器槽位数字");
                    int number = parts[0][8] - '0';
                    if (talismans.ContainsKey(number)) throw new FormatException(file.Key + "：第 " + number + " 张符写了两份");
                    talismans.Add(number, new Talisman(target, file.Value));
                    continue;
                }
                if (parts.Length != 3 || !int.TryParse(parts[0], out slot) || slot < 1)
                    throw new FormatException(file.Key + "：看不懂这个文件名，兵器写成 1.light.mind 或 2.heavy.mind");
                if (slots.ContainsKey(slot)) throw new FormatException(file.Key + "：兵器槽位 " + slot + " 用了两次");
                slots.Add(slot, new Weapon(Material.Find(parts[1]), file.Value));
            }
            int next = 1;
            foreach (int used in slots.Keys)
                if (used != next++) throw new FormatException("兵器槽位要从 1 开始连续编号");
            var weapons = new Weapon[slots.Count];
            slots.Values.CopyTo(weapons, 0);
            foreach (var b in blueprints)
            {
                if (b.Key > weapons.Length) throw new FormatException(b.Key + ".craft：槽位 " + b.Key + " 没有兵器的功法，要配一份 " + b.Key + ".light.mind 之类的文件");
                weapons[b.Key - 1] = new Weapon(weapons[b.Key - 1].Material, weapons[b.Key - 1].Technique, b.Value);
            }
            var bound = new Talisman[talismans.Count];
            talismans.Values.CopyTo(bound, 0);
            return new Loadout(name, weapons, body, spell, bound, field, onSelf, shield, charged);
        }

        /// <summary>
        /// Every rule this loadout breaks, one line each, naming the file. Empty when it may fight.
        /// Costs lists the sense each valid file needs, in the same order as the files.
        /// </summary>
        public List<string> Problems(Laws laws, List<KeyValuePair<string, int>> costs = null)
        {
            var problems = new List<string>();
            int total = 0;
            void Check(string file, string script, bool talisman, bool isField = false)
            {
                if (script == null) return;
                try
                {
                    Mind mind = Mind.Compile(script);
                    if (talisman && !mind.IsTalisman) problems.Add(file + (file == "shield.self.mind" ? "：灵盾" : "：符咒") + "第一行要写 mindsea/3");
                    if (!talisman && mind.IsTalisman) problems.Add(file + "：mindsea/3 只能用在符咒和灵盾里，这里写 mindsea/2");
                    if (isField && mind.NotForFields != null) problems.Add(file + "：场里没有 " + mind.NotForFields + "，能用的有 home vel aim up zero time r0 r1 qi vein");
                    total += mind.Cost;
                    if (costs != null) costs.Add(new KeyValuePair<string, int>(file, mind.Cost));
                }
                catch (FormatException e) { problems.Add(file + "：" + e.Message); }
            }
            for (int i = 0; i < Weapons.Length; i++) Check(i + 1 + "." + Weapons[i].Material.Id + ".mind", Weapons[i].Technique, false);
            for (int i = 0; i < Weapons.Length; i++)
            {
                if (Weapons[i].Blueprint == null) continue;
                try
                {
                    if (laws.Crafting == null) throw new FormatException("规则 " + laws.Version + " 里还没有炼器");
                    laws.Crafting.Make(Weapons[i].Blueprint, laws.Qi);
                }
                catch (FormatException e) { problems.Add(i + 1 + ".craft：" + e.Message); }
            }
            Check("body.mind", Body, false);
            Check(SpellFile, Spell, false);
            Check(FieldOnSelf ? "field.self.mind" : "field.aim.mind", Field, false, true);
            Check("shield.self.mind", Shield, true);
            if (Field != null && Spell != null) problems.Add(SpellFile + " 和 " + (FieldOnSelf ? "field.self.mind" : "field.aim.mind") + "：灵团和场共用施法键，只能带一样");
            for (int i = 0; i < Talismans.Length; i++)
            {
                int target = Talismans[i].Target;
                string file = TalismanFile(i);
                if (target == Talisman.Spell ? Spell == null : target < 0 || target > Weapons.Length)
                    problems.Add(file + "：这套配置里没有它要贴的" + (target == Talisman.Spell ? "法术" : "兵器"));
                for (int k = 0; k < i && laws.OneTalismanPerWeapon; k++)
                    if (target >= 1 && Talismans[k].Target == target)
                        problems.Add(TalismanFile(k) + " 和 " + file + "：两张符贴在了同一件兵器上。一件兵器只能贴一张，把其中一张改贴自己（self）、法术（spell）或另一件兵器，或者去掉");
                Check(file, Talismans[i].Script, true);
            }
            if (total > laws.Sense) problems.Add("神识超出上限：用了 " + total + "，上限 " + laws.Sense + "，要减少 " + (float)(total - laws.Sense));
            return problems;
        }

        string SpellFile { get { return Charged ? "spell.charge.mind" : "spell.mind"; } }

        string TalismanFile(int i)
        {
            int target = Talismans[i].Target;
            return "talisman" + (i + 1) + "." + (target == Talisman.Self ? "self" : target == Talisman.Spell ? "spell" : target.ToString()) + ".mind";
        }
    }
}
