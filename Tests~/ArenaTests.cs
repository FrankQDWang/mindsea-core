using System;
using System.Collections.Generic;
using Mindsea;
using V = System.Numerics.Vector3;

// Behaviour of the draft arena laws. Numbers come from Laws so that tuning does not break them.
static class ArenaTests
{
    static readonly Laws L = Laws.Draft02;
    const string Thrust = "mindsea/2\np num 100\nf scale aim p\nout select held f zero\npush out";
    const string Still = "mindsea/2\npush zero";

    static void Test(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("ok " + name);
    }

    static Arena World(string light = Still, string body = null)
    {
        var loadout = new Loadout("t", new[] { new Weapon(Material.LightSword, light), new Weapon(Material.HeavySword, Still) }, body);
        var w = new Arena(L, loadout, loadout);
        for (int i = 0; i < 2; i++)
        {
            float z = i == 0 ? -6 : 6;
            w.B[i].P = new V(0, 5, z);
            w.B[i + 2].P = new V(3, 5, z);
            w.B[i + 4].P = new V(-3, 5, z);
        }
        return w;
    }

    static void Run(Arena w, int ticks, InputFrame a, InputFrame b = default)
    {
        for (int i = 0; i < ticks; i++) w.Step(a, b);
    }

    static Arena Magic(string spell, params Talisman[] talismans)
    {
        var sword = new[] { new Weapon(Material.LightSword, Still) };
        var w = new Arena(L, new Loadout("a", sword, null, spell, talismans), new Loadout("b", sword));
        w.B[0].P = new V(0, 5, -6);
        w.B[1].P = new V(0, 5, 6);
        w.B[2].P = new V(3, 5, -6);
        w.B[3].P = new V(-3, 5, 6);
        return w;
    }

    static bool Happened(Arena w, EventKind kind)
    {
        for (int i = 0; i < w.EventCount; i++) if (w.Events[i].Kind == kind) return true;
        return false;
    }

    static void Spells()
    {
        var cast = new InputFrame { Aim = V.UnitZ, Cast = true };
        var w = Magic(Still);
        Test(w.B[4] == null, "no spell before casting");
        w.Step(cast, cast);
        Test(w.B[4] != null && w.B[5] == null && Happened(w, EventKind.Cast), "casting condenses only a spell that was brought");
        Test(w.Qi[0] <= L.Qi - L.SpellCost + L.QiRegen * Arena.Dt + .01f, "casting costs qi");
        Test(w.WeaponSlots == 1 && w.SpellIndex(0) == 4 && w.SpellIndex(1) == -1, "spells do not count as weapon slots");
        w.B[4].P = new V(0, 10, 0);
        Run(w, (int)(L.SpellLife * 60) - 1, cast);
        Test(w.B[4] != null, "holding the key does not recast");
        w.Step(cast, default);
        Test(w.B[4] == null && Happened(w, EventKind.Burst), "a spell bursts when its time is up");
        w.Step(default, default);
        w.Step(cast, default);
        Test(w.B[4] == null, "a second spell has to wait");
        while (w.Tick < w.SpellReadyAt[0]) w.Step(default, default);
        w.Step(cast, default);
        Test(w.B[4] != null, "a second spell can be cast after the gap");

        w = Magic(Still);
        w.Step(cast, default);
        w.B[4].P = w.B[1].P - V.UnitZ * 2;
        w.B[4].Velocity = V.UnitZ * 10;
        w.B[3].P = w.B[1].P + V.UnitX * 1.5f;
        Run(w, 15, default);
        Test(w.B[4] == null && w.HP[1] < L.Life && w.HP[0] == L.Life, "a burst hurts the pilot it hits");
        Test(w.B[3].Velocity.X > 1, "a burst pushes nearby weapons away");

        w = Magic(Still);
        w.Step(cast, default);
        w.B[4].P = w.B[2].P - V.UnitX;
        w.B[4].Velocity = V.UnitX * 5;
        Run(w, 30, default);
        Test(w.B[4] != null && w.B[2].Velocity == V.Zero, "a spell passes through its owner's weapon");

        w = Magic(Still);
        w.Qi[0] = L.SpellCost - 1;
        w.Step(cast, default);
        Test(w.B[4] == null, "a spell needs enough qi");
    }

    static Arena Fielded(string one, bool self = true, string two = null)
    {
        var sword = new[] { new Weapon(Material.LightSword, Still) };
        var w = new Arena(L, new Loadout("a", sword, field: one, fieldOnSelf: self), new Loadout("b", sword, field: two, fieldOnSelf: self));
        w.B[0].P = new V(0, 5, -4);
        w.B[1].P = new V(0, 5, 4);
        w.B[2].P = new V(12, 5, -4);
        w.B[3].P = new V(-12, 5, 4);
        return w;
    }

    static Arena Charging(string spell, bool charged = true, params Talisman[] talismans)
    {
        var sword = new[] { new Weapon(Material.LightSword, Still) };
        var w = new Arena(L, new Loadout("a", sword, null, spell, talismans, charged: charged), new Loadout("b", sword));
        w.B[0].P = new V(0, 5, -6);
        w.B[1].P = new V(0, 5, 6);
        w.B[2].P = new V(3, 5, -6);
        w.B[3].P = new V(-3, 5, 6);
        return w;
    }

    static void Charges()
    {
        const string Rush = "mindsea/2\np num 1000\nf scale aim p\npush f";
        int full = (int)Math.Ceiling(L.ChargeTime * 60) + 1;
        var hold = new InputFrame { Aim = V.UnitZ, Cast = true };
        var walk = new InputFrame { Aim = V.UnitZ, Cast = true, Move = V.UnitX };

        var w = Charging(Rush);
        w.Step(hold, default);
        Test(w.Charged(0) && !w.Charged(1) && w.Feeding(0) && Happened(w, EventKind.Cast), "a charged spell waits for its key");
        Run(w, full, walk);
        Test((w.B[4].P - w.B[0].P).Length() < 2 && w.B[4].P.Y > w.B[0].P.Y + 1 && w.Ask(4, walk) == V.Zero, "it stays above its caster and its technique rests");
        Test(w.SpellCharge[0] == 1 && Math.Abs(L.Qi - L.SpellCost - L.ChargeCost + L.QiRegen * Arena.Dt * w.Tick - w.Qi[0]) < 1, "a full ball has taken all its qi");
        Test(Math.Abs(w.SpellReadyAt[0] - L.ChargeGap * 60) <= 1, "a full ball makes the next one wait longer");
        w.Step(new InputFrame { Aim = V.UnitZ }, default);
        Test(!w.Feeding(0) && Happened(w, EventKind.Release), "it leaves when the key goes up");
        w.B[1].P = new V(12, 5, 12);
        Run(w, 40, new InputFrame { Aim = V.UnitZ });
        Test(Math.Abs(w.B[4].Velocity.Length() - L.ChargeTop) < .01f, "a full ball flies no faster than its limit");
        V Turn(int feed)
        {
            var a = Charging(Rush);
            Run(a, 1 + feed, hold);
            Run(a, 20, new InputFrame { Aim = V.UnitZ });
            Run(a, 6, new InputFrame { Aim = V.UnitX });
            return a.B[4].Velocity;
        }
        Test(Turn(full).X > 0 && Turn(full).X <= 6 * L.ChargeSteer * Arena.Dt + .01f && Turn(1).X > 10, "a full ball is hard to steer, an ordinary one is not");

        // How much a ball that meets the opponent hurts, after this many steps of feeding.
        float Wound(int steps, bool charged)
        {
            var a = Charging(Still, charged);
            Run(a, 1 + steps, hold);
            a.Step(default, default);
            a.B[4].P = a.B[1].P - V.UnitZ * 1.5f;
            a.B[4].Velocity = V.UnitZ * 10;
            Run(a, 15, default);
            return L.Life - a.HP[1];
        }
        // It bursts at the skin, its own radius away.
        float plain = L.BurstDamage * (1 - L.SpellRadius / L.BurstRange), most = L.ChargeDamage * (1 - L.SpellRadius / L.ChargeRange);
        Test(Math.Abs(Wound(0, false) - plain) < .01f && Math.Abs(Wound(0, true) - plain) < .01f, "a tap makes an ordinary ball");
        Test(Math.Abs(Wound(full, true) - most) < .01f, "a full ball hits hard");
        float half = Wound(full / 2, true);
        Test(half > plain + 5 && half < most - 5, "a ball fed for half the time lies in between");

        w = Charging(Rush);
        w.Step(hold, default);
        Run(w, (int)(L.ChargeHold * 60) + 1, hold);
        Test(!w.Feeding(0), "a ball cannot be held for ever");

        w = Charging(Rush);
        Run(w, full, hold);
        w.B[3].P = w.B[4].P + V.UnitX * 1;
        w.B[3].Velocity = -V.UnitX * 10;
        Run(w, 10, hold);
        Test(w.B[4] == null && w.HP[0] < L.Life && w.SelfDamage[0] > 0 && !w.Feeding(0), "an enemy sword sets a held ball off above its caster");

        w = Charging(Rush);
        w.B[0].P = new V(0, L.Center.Y + L.Half.Y - 1, L.Half.Z - 1);
        Run(w, full, new InputFrame { Aim = V.UnitZ, Cast = true, Move = V.Normalize(V.UnitY + V.UnitZ) });
        Test(w.Feeding(0) && w.HP[0] == L.Life, "a held ball does not go off against a wall");

        w = Charging(Rush);
        w.Qi[0] = L.SpellCost + 100;
        Run(w, full, hold);
        Test(w.B[4] != null && w.SpellCharge[0] > 0 && w.SpellCharge[0] < .6f, "a ball stops growing when the qi runs out");

        // An ordinary spell and a loadout without one do not notice any of this.
        w = Charging(Rush, false);
        Run(w, 10, hold);
        Test(!w.Feeding(0) && w.B[4].Velocity.Z > L.ChargeTop, "an ordinary spell still flies at once while the key is held");

        w = Charging(Rush);
        int longest = 0;
        for (int i = 0; i < 120; i++) { w.Step(AgentPilot.Read(w, 0), default); if (w.Feeding(0)) longest++; }
        Test(longest >= full - 2 && longest <= full + 2 && w.SpellCharge[0] == 1, "an agent feeds its ball until it is full");

        var files = new Dictionary<string, string> { { "1.light.mind", Still }, { "spell.charge.mind", Rush } };
        Test(Loadout.FromFiles("x", files).Charged, "a charged spell is read from its file");
        files.Add("spell.mind", Rush);
        bool refused = false;
        try { Loadout.FromFiles("x", files); } catch (FormatException) { refused = true; }
        Test(refused, "two spells cannot be brought together");
    }

    static Arena Shielded(string shield, string other = null)
    {
        var sword = new[] { new Weapon(Material.LightSword, Still) };
        var w = new Arena(L, new Loadout("a", sword, shield: shield), new Loadout("b", sword, shield: other));
        w.B[0].P = new V(0, 5, -4);
        w.B[1].P = new V(0, 5, 4);
        w.B[2].P = new V(12, 5, -4);
        w.B[3].P = new V(-12, 5, 4);
        return w;
    }

    static void Shields()
    {
        const string Always = "mindsea/3\na num 0\nb num 1\non lt a b\nwhen on\n", Even = Always + "push zero", Front = Always + "push aim",
            Hand = "mindsea/3\nwhen held\npush aim", Auto = "mindsea/3\nto unit offset\nwhen incoming\npush to";
        int up = (int)Math.Ceiling(L.ShieldHarden * 60) + 1;
        var look = new InputFrame { Aim = V.UnitZ };

        // What a sword that comes from this side takes from side 0 after the shield had time to harden, and what the shield took.
        float Wound(string shield, V from, out Arena w, InputFrame keys, int owner = 1)
        {
            w = Shielded(shield);
            keys.Aim = V.UnitZ;
            Run(w, up, keys);
            w.B[2 + owner].P = w.B[0].P + from * 4;
            w.B[2 + owner].Velocity = -from * 28;
            float before = w.HP[0];
            Run(w, 12, keys);
            return before - w.HP[0];
        }
        Arena a;
        float bare = Wound(null, V.UnitZ, out a, look);
        Test(bare > 3 && !a.HasShield(0) && a.ShieldFirst[0] == -1, "a sword wounds a pilot without a shield");
        foreach (V from in new[] { V.UnitZ, -V.UnitZ, V.UnitX })
            Test(Math.Abs(Wound(Even, from, out a, look) / bare - (1 - L.ShieldEven)) < .01f, "an even shield takes its share from every side");
        float saved = a.ShieldSaved[0];
        Test(Math.Abs(saved - bare * L.ShieldEven) < .05f && a.ShieldSpent[0] > saved * L.ShieldPrice && a.ShieldFirst[0] > 0, "a shield keeps account of what it did");
        Test(Math.Abs(Wound(Front, V.UnitZ, out a, look) / bare - (1 - L.ShieldSide)) < .01f && Math.Abs(Wound(Front, -V.UnitZ, out a, look) - bare) < .01f, "a gathered shield is strong in front and open behind");
        Test(Math.Abs(Wound(Hand, V.UnitZ, out a, look) - bare) < .01f, "a shield by hand is down without its key");
        Test(Math.Abs(Wound(Hand, V.UnitZ, out a, new InputFrame { Held = true, Alt = true, Cast = true }) - bare) < .01f, "no other key raises it");
        Test(Wound(Hand, V.UnitZ, out a, new InputFrame { Shield = true }) < .2f * bare, "its own key raises it");
        float reflex = Wound(Auto, -V.UnitZ, out a, look);
        Test(reflex < bare && reflex > Wound(Front, V.UnitZ, out a, look), "a shield that senses attacks is late but watches every side");
        // The pilot's own sword comes back at it.
        Test(Math.Abs(Wound(Front, V.UnitZ, out a, look, 0) - Wound(null, V.UnitZ, out a, look, 0)) < .001f, "a shield does not stop one's own sword");

        var w = Shielded(Hand);
        var raise = new InputFrame { Aim = V.UnitZ, Shield = true };
        w.Step(raise, default);
        Test(w.ShieldHard[0] > 0 && w.ShieldHard[0] < .1f && w.B[0].Velocity == V.Zero, "a shield hardens step by step and pushes nobody");
        Run(w, up, raise);
        Test(w.ShieldHard[0] == 1, "a shield is hard in time");
        float before = w.ShieldSpent[0];
        Run(w, 60, raise);
        float early = w.ShieldSpent[0] - before;
        Test(early > L.ShieldSideUpkeep && early < L.ShieldSideUpkeep + L.ShieldTiring * 1.2f, "holding a shield costs qi");
        Run(w, 60, raise);
        Test(Math.Abs(w.ShieldSpent[0] - before - 2 * early - L.ShieldTiring) < 1, "holding it gathered costs more every second");
        float tired = w.ShieldTired[0];
        Run(w, 240, new InputFrame { Aim = V.UnitZ });
        Test(tired > 2 && w.ShieldTired[0] == 0, "a shield rests while it is down");
        var level = Shielded(Even);
        Run(level, 300, default);
        Test(level.ShieldTired[0] == 0, "an even shield does not tire");
        var past = new Arena(Laws.Find("0.2-draft.14"), new Loadout("a", new[] { new Weapon(Material.LightSword, Still) }, shield: Front), new Loadout("b", new[] { new Weapon(Material.LightSword, Still) }));
        Run(past, 60, raise);
        before = past.ShieldSpent[0];
        Run(past, 60, raise);
        Test(Math.Abs(past.ShieldSpent[0] - before - 120) < 1, "under older laws a shield costs the same all the time");
        Run(w, up, raise);
        Run(w, 6, new InputFrame { Aim = -V.UnitZ, Shield = true });
        Test(w.ShieldAt[0].Z > 0, "turning a shield takes time");
        w.Qi[0] = 0;
        w.Step(raise, default);
        Test(w.ShieldHard[0] == 0 && w.Qi[0] >= 0, "a shield falls when the qi runs out");

        w = Shielded(Even);
        w.HP[0] = L.Life;
        Run(w, up, look);
        w.Qi[0] = 3;
        w.B[3].P = w.B[0].P + V.UnitZ * .6f;
        w.B[3].Velocity = -V.UnitZ * 28;
        w.Step(look, default);
        Test(w.HP[0] < L.Life && w.Qi[0] >= 0 && w.ShieldSaved[0] <= 10 / L.ShieldPrice, "a shield takes no more than its pilot can pay for");

        // Bursts count too, and presentation learns what was taken.
        var both = new Arena(L, new Loadout("a", new[] { new Weapon(Material.LightSword, Still) }, shield: Even), new Loadout("b", new[] { new Weapon(Material.LightSword, Still) }, null, Still));
        both.B[0].P = new V(0, 5, -4); both.B[1].P = new V(0, 5, 4); both.B[2].P = new V(12, 5, -4); both.B[3].P = new V(-12, 5, 4);
        Run(both, up, look);
        both.Step(look, new InputFrame { Aim = -V.UnitZ, Cast = true });
        both.B[5].P = both.B[0].P + V.UnitZ;
        both.B[5].Velocity = -V.UnitZ * 20;
        float blocked = 0;
        for (int i = 0; i < 10; i++) { both.Step(look, default); for (int k = 0; k < both.ImpactCount; k++) blocked += both.Impacts[k].Blocked; }
        Test(Math.Abs(L.Life - both.HP[0] - L.BurstDamage * (1 - L.SpellRadius / L.BurstRange) * (1 - L.ShieldEven)) < .05f && Math.Abs(blocked - both.ShieldSaved[0]) < .001f && blocked > 0, "a shield takes its share of a burst and reports it");

        var sword = new[] { new Weapon(Material.LightSword, Still) };
        var read = Loadout.FromFiles("x", new Dictionary<string, string> { { "1.light.mind", Still }, { "shield.self.mind", Auto } });
        Test(read.Shield == Auto && new Arena(L, read, read).SenseUsed(0) == Mind.Compile(Still).Cost + Mind.Compile(Auto).Cost, "a shield is read from its file and takes sense");
        var bad = new Loadout("x", sword, shield: "mindsea/2\npush aim").Problems(L);
        Test(bad.Count == 1 && bad[0].StartsWith("shield.self.mind：灵盾"), "a shield has to say when it is up");

        w = Shielded(Auto, Auto);
        bool even = true;
        for (int i = 0; i < 300; i++)
        {
            if (i % 60 == 0) for (int k = 0; k < 2; k++) { V way = k == 0 ? V.UnitX : -V.UnitX; w.B[3 - k].P = w.B[k].P + way * 5; w.B[3 - k].Velocity = -way * 20; }
            w.Step(new InputFrame { Aim = V.UnitZ, Shield = true }, new InputFrame { Aim = -V.UnitZ, Shield = true });
            even &= w.HP[0] == w.HP[1] && w.Qi[0] == w.Qi[1] && w.ShieldHard[0] == w.ShieldHard[1];
        }
        Test(even && w.ShieldSaved[0] > 0, "shields on both sides leave a mirrored fight mirrored");

        w = Shielded(Hand);
        Test(!AgentPilot.Read(w, 0).Shield, "an agent keeps its shield down while nothing comes");
        w.B[3].P = w.B[0].P + V.UnitZ * 6;
        w.B[3].Velocity = -V.UnitZ * 15;
        Test(AgentPilot.Read(w, 0).Shield && !AgentPilot.Read(w, 0, 1, new AgentPilot.Reaction()).Shield, "an agent raises it against a sword, as late as it is told to");
    }

    static void Makings()
    {
        Crafting c = L.Crafting;
        string Refusal(Action act) { try { act(); return ""; } catch (FormatException e) { return e.Message; } }
        Outcome Made(string text) { return c.Work(c.Read(text), L.Qi); }

        const string Frost = "器 寒锋\n料 寒铁 1 精铁 0.5   # 试\n工 淬寒泉 0.1 养灵\n";
        Blueprint print = c.Read(Frost);
        Test(print.Name == "寒锋" && print.Parts.Length == 2 && print.Works.Length == 2 && c.Read(print.ToString()).ToString() == print.ToString(), "a blueprint reads back from its own text");
        Material one = Made(Frost).Material, two = Made(print.ToString()).Material;
        Test(one.Mass == two.Mass && one.Radius == two.Radius && one.Flow == two.Flow && one.Edge == two.Edge && one.Heat == two.Heat && one.Thunder == two.Thunder, "the same blueprint gives the same weapon");
        Test(one.Id == "craft" && Math.Abs(one.Mass - 1.6f) < 1e-5f && one.Heat < 0 && one.Thunder == 0, "a blueprint adds its materials up");

        Test(Made(Crafting.Light).Material == Material.LightSword && Made(Crafting.Heavy).Material == Material.HeavySword && Made(Crafting.Stone).Material == Material.Stone, "the common weapons have blueprints");
        Test(Refusal(() => c.Read("器 甲\n料 秘银 1")).StartsWith("第 2 行：没有叫 秘银 的料"), "an unknown material is named with its line");
        Test(Refusal(() => c.Read("料 精铁 1\n工 折锻 折锻 养灵")).Contains("最多做"), "there is a limit to works");
        Test(Refusal(() => c.Read("料 精铁 0")).Contains("份数") && Refusal(() => c.Read("料 精铁 1e3")).Contains("份数") && Refusal(() => c.Read("料 精铁 1 精铁 1")).Contains("两次"), "odd amounts are refused");
        Test(Refusal(() => c.Read("料 寒铁 1\n工 淬寒泉 0.5")).Contains("0.25") && Refusal(() => c.Read("工 养灵")).Contains("缺少 料"), "a quenching has limits and materials are needed");

        Outcome wild = Made("料 赤铜 1\n工 淬地火 0.25 折锻");
        Test(wild.Failure == Failure.Wild && wild.Stages.Count == 2 && wild.Material == null && wild.Why.Contains("淬地火"), "too much nature blows the furnace up at that step");
        Test(Made("料 青竹 0.5").Failure == Failure.Light && Made("料 精铁 6 青石 1").Failure == Failure.Heavy && Made("料 精铁 5\n工 折锻 折锻").Failure == Failure.Qi, "each failure has its own kind");
        Outcome fight = Made("料 寒铁 1 赤铜 1");
        Test(Math.Abs(fight.Clash - .4f) < .01f && fight.Material.Flow < .65f && Math.Abs(fight.Material.Heat) < .01f, "materials that fight each other slow the qi");
        foreach (Work w in c.Works) Test(w.Quenches ? c.QuenchFlow > 0 : Math.Min(Math.Min(w.Mass, w.Flow), Math.Min(w.Edge, w.Nature)) < 1, w.Name + " costs something");

        // One sword at 20 m/s into the chest of side 0. The technique is written for a light sword.
        Arena Hit(string blueprint, string shield = null)
        {
            var w = new Arena(L, new Loadout("a", new[] { new Weapon(Material.LightSword, Thrust) }, shield: shield), new Loadout("b", new[] { new Weapon(Material.LightSword, Still, blueprint) }));
            w.B[0].P = new V(0, 5, -4); w.B[1].P = new V(0, 5, 4); w.B[2].P = new V(12, 5, -4); w.B[3].P = new V(-12, 5, 4);
            Run(w, 60, default);
            w.B[3].P = w.B[0].P + V.UnitX * 1.5f;
            w.B[3].Velocity = -V.UnitX * 25;
            for (int i = 0; i < 6; i++) { w.Step(default, default); for (int k = 0; k < w.ImpactCount; k++) if (w.Impacts[k].Body == 0 && w.Impacts[k].Speed > 1) return w; }
            throw new Exception("no hit");
        }
        Impact Blow(Arena w) { for (int k = 0; k < w.ImpactCount; k++) if (w.Impacts[k].Body == 0) return w.Impacts[k]; return default; }
        float plain = L.Life - Hit(null).HP[0];
        Test(plain > 1 && L.Life - Hit("料 精铁 1").HP[0] == plain, "a sword from the public blueprint hits like the common one");
        Arena f = Hit("料 赤铜 0.9091"), i0 = Hit("料 寒铁 0.9091"), t = Hit("料 雷击木 1.4286"), d = Hit("料 蚀骨 1.25");
        float taken = L.Life - f.HP[0], burn = Blow(f).Burn;
        Test(burn > .3f && f.Burn[0] > 0 && taken < plain, "a fire sword leaves part of its wound to burn");
        Run(f, 120, default);
        Test(f.Burn[0] == 0 && Math.Abs(L.Life - f.HP[0] - taken - burn) < .02f, "the fire burns out and takes what it promised");
        Test(Blow(i0).Chill > 0 && i0.Chill[0] > 0 && Blow(t).Daze > 0 && Blow(d).Decay > 0 && d.Qi[0] < i0.Qi[0], "cold, thunder and decay each leave their own mark");

        V Speed(Arena w, InputFrame keys, int body, int steps) { V v = w.B[body].Velocity; Run(w, steps, keys); return w.B[body].Velocity - v; }
        i0.B[0].Velocity = V.Zero;
        float slow = Speed(i0, new InputFrame { Move = V.UnitX }, 0, 1).X;
        while (i0.Chill[0] > 0) i0.Step(default, default);
        i0.B[0].Velocity = V.Zero;
        i0.Qi[0] = 100;
        float quick = Speed(i0, new InputFrame { Move = V.UnitX }, 0, 1).X;
        Test(i0.Chill[0] == 0 && Math.Abs(slow / quick - (1 - L.ChillPace * .4f)) < .01f, "cold slows the pilot until it wears off");
        i0 = Hit("料 寒铁 0.9091");
        i0.Qi[0] = 100;
        i0.Step(default, default);
        Test(Math.Abs(i0.Qi[0] - 100 - L.QiRegen * Arena.Dt * (1 - L.ChillRegen * .4f)) < .01f, "cold slows the recovery of qi");
        var thrust = new InputFrame { Aim = V.UnitZ, Held = true };
        t.Daze[0] = 1;
        Test(Speed(t, thrust, 2, 30).Length() < 1e-4f && t.Ask(2, thrust) == V.Zero, "thunder takes the weapons out of control");
        t.Daze[0] = 0;
        Test(Speed(t, thrust, 2, 30).Length() > 5, "control comes back");

        // The same technique moves a sword of twice the mass alike, and pays for it.
        Arena Push(string blueprint)
        {
            var w = new Arena(L, new Loadout("a", new[] { new Weapon(Material.LightSword, "mindsea/2\np num 20\nf scale aim p\npush f", blueprint) }), new Loadout("b", new[] { new Weapon(Material.LightSword, Still) }));
            Spawn.Place(w, 12);
            w.Qi[0] = 1000;
            Run(w, 20, new InputFrame { Aim = V.UnitY });
            return w;
        }
        Arena light = Push(null), twice = Push("料 精铁 2"), easy = Push("料 精铁 1\n工 养灵");
        Test(Math.Abs(light.B[2].Velocity.Y - twice.B[2].Velocity.Y) < .01f && twice.Qi[0] < light.Qi[0], "a technique drives a heavier sword at the same pace for more qi");
        Test(light.Strain[0] < 1 && Math.Abs(twice.Strain[0] / light.Strain[0] - 2) < .01f, "a heavier sword asks its technique for more force");
        Test(easy.Qi[0] > light.Qi[0], "qi flows better through a nourished sword");

        var files = new Dictionary<string, string> { { "1.light.mind", Still }, { "1.craft", Frost } };
        Loadout read = Loadout.FromFiles("x", files);
        Test(new Arena(L, read, read).B[2].Material.Heat < 0 && read.Problems(L).Count == 0, "a blueprint is read from its file");
        Test(read.Problems(Laws.Find("0.2-draft.13")).Count == 1, "older laws know no crafting");
        files["1.craft"] = "料 赤铜 1\n工 淬地火";
        Test(Loadout.FromFiles("x", files).Problems(L).Count == 0, "a hot sword at the limit still holds");
        files["1.craft"] = "料 赤铜 1\n工 淬地火 0.25";
        Test(Loadout.FromFiles("x", files).Problems(L)[0].StartsWith("1.craft：炸炉"), "a failed making is a problem of the loadout");
        files.Add("2.craft", Frost);
        Test(Refusal(() => Loadout.FromFiles("x", files)).Contains("2.craft"), "a blueprint needs a technique in its slot");
    }

    static void Steering()
    {
        const string Side = "mindsea/2\np num 1000\nf scale up p\npush f", Back = "mindsea/2\np num -1000\nf scale aim p\npush f";
        // One step of the technique on a weapon that flies along Z, and what it did to its velocity.
        V Change(Material material, string script, float speed, Laws laws)
        {
            var sword = new[] { new Weapon(material, script) };
            var w = new Arena(laws, new Loadout("a", sword), new Loadout("b", new[] { new Weapon(Material.LightSword, Still) }));
            w.B[0].P = new V(0, 5, -6);
            w.B[1].P = new V(0, 5, 6);
            w.B[2].P = new V(3, 5, -6);
            w.B[3].P = new V(-3, 5, 6);
            w.B[2].Velocity = V.UnitZ * speed;
            w.Step(new InputFrame { Aim = V.UnitZ }, default);
            return w.B[2].Velocity - V.UnitZ * speed;
        }
        float most = L.SteerMost * Arena.Dt;
        foreach (Material m in new[] { Material.HeavySword, Material.Stone })
        {
            Test(Math.Abs(Change(m, Side, 15, L).Y - most) < 1e-3f, "a rushing " + m.Id + " is hard to steer");
            Test(Change(m, Side, L.SteerFrom - .1f, L).Y > 1.5f * most, "a slow " + m.Id + " turns freely");
            Test(Change(m, Back, 15, L).Z < -1.5f * most, "a rushing " + m.Id + " can still brake");
        }
        Test(Change(Material.LightSword, Side, 15, L).Y > 4 * most, "a light sword turns at any speed");
        const string Go = "mindsea/2\np num 1000\nf scale aim p\npush f";
        float start = L.HeavyPull * Arena.Dt;
        foreach (Material m in new[] { Material.HeavySword, Material.Stone })
            Test(Math.Abs(Change(m, Go, 0, L).Z - start) < 1e-3f && Math.Abs(Change(m, Go, 10, L).Z - start) < 1e-3f, "a " + m.Id + " gathers speed slowly");
        Test(Math.Abs(Change(Material.LightSword, Go, 0, L).Z - L.Force * Arena.Dt) < 1e-3f, "a light sword is as quick as ever");
        Laws before = Laws.Find("0.2-draft.15");
        Test(Change(Material.HeavySword, Go, 0, before).Z > 3 * start && Math.Abs(Change(Material.HeavySword, Side, 15, before).Y - 8 * Arena.Dt) < 1e-3f, "heavy weapons needed no run-up before draft.16");

        // What a weapon does to a pilot at 15 m/s, against the same laws without the reward for being heavy.
        float Deeper(Material material, string blueprint)
        {
            float Wound(bool old)
            {
                Laws laws = old ? Laws.Find("0.2-draft.15") : L;
                var w = new Arena(laws, new Loadout("a", new[] { new Weapon(Material.LightSword, Still) }), new Loadout("b", new[] { new Weapon(material, Still, blueprint) }));
                w.B[0].P = new V(0, 5, 0);
                w.B[1].P = new V(0, 5, 12);
                w.B[2].P = new V(8, 5, 0);
                w.B[3].P = new V(0, 5, 1.5f);
                w.B[3].Velocity = -V.UnitZ * 15;
                for (int i = 0; i < 20; i++) w.Step(default, default);
                return laws.Life - w.HP[0];
            }
            return Wound(false) / Wound(true);
        }
        float two = Deeper(Material.LightSword, "料 精铁 2");
        Test(Math.Abs(Deeper(Material.HeavySword, null) - L.HeavyHit) < .01f && Math.Abs(Deeper(Material.LightSword, "料 精铁 3.5") - L.HeavyHit) < .01f, "a heavy sword wounds deeper");
        Test(Deeper(Material.Stone, null) == 1 && two > 1.1f && two < 1.2f && Deeper(Material.LightSword, null) == 1, "a stone and a light sword wound as before");
        Laws old = Laws.Find("0.2-draft.11");
        Test(old.SteerMost == 0 && Change(Material.HeavySword, Side, 15, old).Y > 1.5f * most && Laws.Find(L.Version) == L && Laws.Find("0.1b") == null, "a recorded battle finds the laws it was fought under");
    }

    static void Fields()
    {
        const string Slow = "mindsea/2\np num -20\nf scale vel p\npush f", Up = "mindsea/2\np num 500\nf scale up p\npush f";
        int form = (int)(L.FieldForm * 60 + .5f), life = (int)(L.FieldLife * 60 + .5f);
        var cast = new InputFrame { Aim = V.UnitZ, Cast = true };

        var w = Fielded(Up);
        w.Step(cast, cast);
        Test(w.HasField(0) && !w.HasField(1) && Happened(w, EventKind.Field), "only a field that was brought goes up");
        Test(w.FieldAt[0] == new V(0, 5, -4) && Math.Abs(L.Qi - L.FieldCost + L.QiRegen * Arena.Dt - w.Qi[0]) < .01f, "a field stands where its caster was and costs qi");
        Run(w, form - 1, cast);
        Test(w.B[0].Velocity == V.Zero && w.FieldOpen(0), "a field needs time to form");
        w.Step(cast, default);
        Test(Math.Abs(w.B[0].Velocity.Y - L.FieldPilotPush * Arena.Dt) < 1e-4f && w.B[1].Velocity == V.Zero, "a field pushes a pilot inside up to the limit, its caster too, and nobody outside");
        Run(w, life, cast);
        Test(!w.FieldOpen(0) && w.FieldLeft[0] == L.FieldBudget, "a field ends in time, and pushing pilots costs it nothing");
        w.Step(default, default);
        w.Step(cast, default);
        Test(w.FieldEnd[0] < w.Tick, "a second field has to wait");
        while (w.Tick < w.FieldReadyAt[0]) w.Step(default, default);
        w.Step(cast, default);
        Test(w.FieldEnd[0] > w.Tick, "a second field can be raised after the gap");

        w = Fielded(Up, false);
        w.Step(cast, default);
        Test((w.FieldAt[0] - w.B[1].P).Length() < .01f, "a field along the aim stands at the opponent's distance");
        w = Fielded(Up, false);
        w.B[1].P = new V(0, 5, 17);
        w.Step(cast, default);
        Test(Math.Abs(w.FieldAt[0].Z - w.B[0].P.Z - L.FieldBlind) < .01f, "a field along the aim stands closer when the opponent is out of sight");
        w = Fielded(Up);
        w.Qi[0] = L.FieldCost - 1;
        w.Step(cast, default);
        Test(w.FieldEnd[0] == 0, "a field needs enough qi");

        w = Fielded(Slow);
        w.Step(cast, default);
        Run(w, form, default);
        w.B[3].P = w.B[0].P + V.UnitX * 2;
        w.B[3].Velocity = V.UnitZ * 20;
        w.Step(default, default);
        float price = 2 * L.FieldForce * Arena.Dt;
        Test(Math.Abs(w.B[3].Velocity.Z - 20 + L.FieldForce * Arena.Dt) < .001f && Math.Abs(L.FieldBudget - price - w.FieldLeft[0]) < .01f, "a field brakes a sword and pays for it");
        w.FieldLeft[0] = price / 2;
        w.B[3].P = w.B[0].P + V.UnitX * 2;
        w.B[3].Velocity = V.UnitZ * 20;
        w.Step(default, default);
        Test(Math.Abs(w.B[3].Velocity.Z - 20 + L.FieldForce * Arena.Dt / 2) < .001f && !w.FieldOpen(0), "a field spends its last bit and fades");

        // Two swords in mirror places are pushed alike, also when there is too little left for both.
        w = Fielded(Up);
        w.Step(cast, default);
        Run(w, form, default);
        w.FieldLeft[0] = .5f;
        w.B[2].P = w.B[0].P + V.UnitX * 2;
        w.B[3].P = w.B[0].P - V.UnitX * 2;
        w.B[2].Velocity = w.B[3].Velocity = V.Zero;
        w.Step(default, default);
        Test(w.B[2].Velocity.Y > 0 && w.B[2].Velocity == w.B[3].Velocity, "a fading field favours no side");

        // r0 counts the steps each body has spent inside.
        w = Fielded("mindsea/2\nn add r0 up\nsave0 n\nk len n\none num 1.5\nfirst lt k one\nout select first up zero\npush out");
        w.Step(cast, default);
        Run(w, form, default);
        float once = Arena.Dt;
        Test(Math.Abs(w.B[0].Velocity.Y - once) < 1e-4f, "a field script starts afresh");
        w.B[3].P = w.B[0].P + V.UnitX * 2;
        w.B[3].Velocity = V.Zero;
        w.Step(default, default);
        Test(Math.Abs(w.B[3].Velocity.Y - once) < 1e-4f && w.B[0].Velocity.Y < once, "a field remembers each body apart");

        var sword = new[] { new Weapon(Material.LightSword, Still) };
        Test(new Loadout("x", sword, null, Still, null, Up).Problems(L).Count == 1, "a spell and a field cannot be brought together");
        var bad = new Loadout("x", sword, field: "mindsea/2\npush foe", fieldOnSelf: false).Problems(L);
        Test(bad.Count == 1 && bad[0].StartsWith("field.aim.mind") && bad[0].Contains("foe"), "a field script is told which inputs it lacks");
        var files = new Dictionary<string, string> { { "1.light.mind", Still }, { "field.aim.mind", Up } };
        var read = Loadout.FromFiles("x", files);
        Test(read.Field == Up && !read.FieldOnSelf && new Arena(L, read, read).SenseUsed(0) == Mind.Compile(Still).Cost + Mind.Compile(Up).Cost, "a field is read from its file and takes sense");

        // The same mirrored battle with fields on both sides stays mirrored.
        w = Fielded(Slow, true, Slow);
        bool even = true;
        for (int i = 0; i < 300; i++)
        {
            w.Step(new InputFrame { Aim = V.UnitZ, Cast = true, Move = V.UnitX }, new InputFrame { Aim = -V.UnitZ, Cast = true, Move = -V.UnitX });
            even &= w.B[0].P.X == -w.B[1].P.X && w.FieldLeft[0] == w.FieldLeft[1];
        }
        Test(even, "fields on both sides leave a mirrored fight mirrored");

        w = Fielded(Slow);
        var late = new AgentPilot.Reaction();
        Test(!AgentPilot.Read(w, 0).Cast, "an agent keeps its shield field until something comes");
        w.B[3].P = w.B[0].P + V.UnitZ * 6;
        w.B[3].Velocity = -V.UnitZ * 15;
        int seen = w.Tick, waited = 0;
        Test(AgentPilot.Read(w, 0).Cast, "an agent raises it against a sword");
        while (waited < 60 && !late.Press(true, seen + waited)) waited++;
        Test(waited == 15 && !late.Press(false, seen + 16) && !late.Press(true, seen + 17), "an agent can be made to react as late as a person");
    }

    static void Talismans()
    {
        const string always = "mindsea/3\none num 1\ntwo num 2\nyes lt one two\npower num 100\nout scale up power\nwhen yes\npush out";
        var w = Magic(null, new Talisman(1, always));
        w.Qi[0] = 0;
        w.Step(default, default);
        Test(Math.Abs(w.B[2].Velocity.Y - L.TalismanCarrierPush) < .01f && Happened(w, EventKind.Talisman), "a talisman pushes its weapon without qi, up to the limit");
        int fired = 1;
        for (int i = 0; i < 60 * 30; i++)
        {
            w.Step(default, default);
            if (Happened(w, EventKind.Talisman)) fired++;
        }
        Test(fired == L.TalismanUses, "a talisman runs out");
        w = Magic(null, new Talisman(Talisman.Self, "mindsea/3\nwhen held\npush aim"));
        w.Step(new InputFrame { Aim = V.UnitX }, default);
        Test(!Happened(w, EventKind.Talisman), "a talisman waits for its condition");
        bool rejected = false;
        try { Magic(null, new Talisman(Talisman.Spell, always)); } catch (FormatException) { rejected = true; }
        Test(rejected, "a talisman cannot be bound to a missing spell");
        rejected = false;
        try { Mind.Compile("mindsea/3\npush up"); } catch (FormatException) { rejected = true; }
        Test(rejected, "a talisman needs a condition");

        var pair = new[] { new Weapon(Material.HeavySword, Still), new Weapon(Material.LightSword, Still) };
        List<string> Bound(int first, int second) => new Loadout("t", pair, null, null, new[] { new Talisman(first, always), new Talisman(second, always) }).Problems(L);
        var clash = Bound(1, 1);
        Test(clash.Count == 1 && clash[0].Contains("talisman1.1.mind") && clash[0].Contains("talisman2.1.mind"), "two talismans on one weapon are refused, and both are named");
        Test(Bound(1, 2).Count == 0 && Bound(Talisman.Self, 1).Count == 0 && Bound(Talisman.Self, Talisman.Self).Count == 0, "talismans on different weapons or on the pilot are allowed");
    }

    static void Vein()
    {
        var w = World();
        w.B[0].P = L.Vein; w.B[1].P = L.Vein + V.UnitX * (L.VeinRadius + .5f);
        Test(w.InVein(0) && !w.InVein(1) && w.VeinHolder == 0, "the vein has an edge");
        Run(w, 60, default);
        Test(w.VeinHeld[0] == 60 && w.VeinHeld[1] == 0, "being alone in the vein counts");
        w.B[1].P = L.Vein + V.UnitX * 2;
        Test(w.InVein(1) && w.VeinHolder == -1, "nobody holds a shared vein");
        Run(w, 60, default);
        Test(w.VeinHeld[0] == 60 && w.VeinHeld[1] == 0, "a shared vein counts for nobody");
        w.B[0].P = L.Vein + V.UnitX * 10;
        Run(w, 60, default);
        Test(w.VeinHeld[0] == 60 && w.VeinHeld[1] == 60, "time in the vein is kept after leaving");

        w.VeinHeld[1] = L.VeinTicks - 1;
        w.HP[1] = 1;
        Test(!w.Finished && w.Winner == 0, "life decides until the vein is won");
        Run(w, 1, default);
        Test(w.Finished && w.Winner == 1, "holding the vein wins with less life");
        w.HP[1] = 0;
        Test(w.Winner == 0, "a fallen pilot cannot win by the vein");

        w = World(body: "mindsea/2\npush vein");
        Run(w, 2, default);
        Test(V.Dot(w.MoveCommand[0], L.Vein - w.B[0].P) > 0, "a technique can head for the vein");
        var old = new Arena(Still.Replace("/2", "/1"), Still.Replace("/2", "/1"), Still.Replace("/2", "/1"), Still.Replace("/2", "/1"));
        Test(!old.InVein(0) && !old.Finished, "0.1c has no vein");
    }

    // Whether body k starts free of the pillars and of the bodies before it.
    static bool Clear(Arena w, int k)
    {
        Body a = w.B[k];
        foreach (Pillar c in L.Pillars)
        {
            V d = a.P - c.Foot;
            if (new V(d.X, 0, d.Z).Length() < a.Radius + c.Radius + .01f) return false;
        }
        for (int j = 0; j < k; j++)
        {
            V d = a.P - w.B[j].P;
            float h = a.HalfHeight + w.B[j].HalfHeight;
            d.Y -= Math.Max(-h, Math.Min(h, d.Y));
            if (d.Length() < a.Radius + w.B[j].Radius + .01f) return false;
        }
        return true;
    }

    // Something caught between two others used to bounce until the step ran out of contacts, and the whole world stood still.
    static void Jams()
    {
        const string press = "mindsea/2\npush stick";
        var w = World(body: press);
        Pillar c = L.Pillars[0];
        V inward = V.Normalize(new V(-c.Foot.X, 0, -c.Foot.Z)), face = c.Foot + new V(0, 2, 0) + inward * c.Radius;
        float sword = w.B[2].Radius;
        w.B[2].P = face + inward * (sword + .01f);
        w.B[0].P = face + inward * (2 * sword + L.PilotRadius + .02f);
        w.B[3].P = new V(0, 9, 10);
        bool steady = true, apart = true;
        for (int i = 0; i < 300; i++)
        {
            w.B[3].Velocity = new V(0, 0, i / 30 % 2 == 0 ? -12 : 12);      // someone else's sword, far away
            float before = w.B[3].P.Z;
            w.Step(new InputFrame { Move = -inward }, default);
            steady &= Math.Abs(Math.Abs(w.B[3].P.Z - before) - 12 * Arena.Dt) < .001f;
            V gap = w.B[0].P - w.B[2].P;
            gap.Y -= Math.Max(-L.PilotHalfHeight, Math.Min(L.PilotHalfHeight, gap.Y));
            apart &= gap.Length() > sword + L.PilotRadius - .01f;
        }
        Test(w.JammedTicks > 0, "a sword can be caught between a pilot and a pillar");
        Test(steady && w.SaturatedTicks == 0, "a caught sword does not stop the rest of the world");
        Test(apart, "nothing is pressed into anything else");
        V place = w.B[0].P;
        Run(w, 30, new InputFrame { Move = V.Cross(V.UnitY, inward) });
        Test((w.B[0].P - place).Length() > .5f, "the pilot can walk away from a caught sword");

        w = World(body: press);
        w.B[0].P = new V(-.46f, 5, 0); w.B[1].P = new V(.46f, 5, 0); w.B[2].P = new V(0, 5, 0);
        for (int i = 0; i < 300; i++)
        {
            float life = w.HP[0] + w.HP[1];
            w.Step(new InputFrame { Move = V.UnitX }, new InputFrame { Move = -V.UnitX });
            for (int k = 0; k < w.ImpactCount; k++) steady &= w.Impacts[k].Speed >= 0;
        }
        Test(w.SaturatedTicks == 0 && Math.Abs(w.B[0].P.X + w.B[1].P.X) < .3f, "two pilots pressing on one sword hold each other");
        Test(steady, "only things that approach each other collide");

        // Crowds in a corner, thrown at each other from every side.
        var random = new Random(3);
        int jams = 0, stuck = 0;
        for (int round = 0; round < 400; round++)
        {
            w = World(body: press);
            V corner = round % 2 == 0 ? new V(17, 1, 17) : L.Pillars[round % 8].Foot + new V(0, 1.5f, 0);
            for (int k = 0; k < w.B.Length; k++)
            {
                do w.B[k].P = V.Clamp(corner + new V((float)random.NextDouble() - .5f, (float)random.NextDouble(), (float)random.NextDouble() - .5f) * 4, new V(-17, .95f, -17), new V(17, 16, 17));
                while (!Clear(w, k));
                w.B[k].Velocity = (corner - w.B[k].P) * 5;
            }
            for (int i = 0; i < 120; i++)
            {
                w.HP[0] = w.HP[1] = L.Life;
                w.Step(new InputFrame { Move = corner - w.B[0].P }, new InputFrame { Move = corner - w.B[1].P });
            }
            jams += w.JammedTicks;
            stuck += w.SaturatedTicks;
        }
        Console.WriteLine("   crowds: " + jams + " jams, " + stuck + " lost steps");
        Test(jams > 0 && stuck == 0, "no crowd can stop the world");
    }

    static string Folder([System.Runtime.CompilerServices.CallerFilePath] string file = "") { return System.IO.Path.GetDirectoryName(file); }

    // Asking what a technique would answer must be right, and must not disturb the fight.
    static void Asking()
    {
        string root = System.IO.Path.Combine(Folder(), "Loadouts"), strong = System.IO.Path.Combine(Folder(), "Strong");
        var kits = new List<string>(System.IO.Directory.GetDirectories(root));
        kits.AddRange(System.IO.Directory.GetDirectories(strong));
        kits.Sort(StringComparer.Ordinal);
        var field = typeof(Arena).GetField("request", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        bool same = true, right = true;
        int answers = 0, differ = 0;
        for (int n = 0; n < kits.Count; n++)
        {
            Loadout a = Trials.Load(kits[n]), b = Trials.Load(kits[(n * 5 + 3) % kits.Count]);
            Arena quiet = new Arena(L, a, b), asked = new Arena(L, a, b);
            Spawn.Place(quiet, 8 + n % 9);
            Spawn.Place(asked, 8 + n % 9);
            var request = (V[])field.GetValue(asked);
            var guess = new V[asked.B.Length];
            var random = new Random(n);
            InputFrame x = default, y = default;
            while (!quiet.Finished && quiet.Tick < 3600)
            {
                if (quiet.Tick % 20 == 0)
                {
                    x = AgentPilot.Read(quiet, 0);
                    y = AgentPilot.Read(quiet, 1);
                    x.Alt = random.Next(2) == 0; y.Alt = random.Next(2) == 0;
                    x.Held = random.Next(4) > 0; y.Held = random.Next(4) > 0;
                    if (random.Next(2) == 0) x.Move = new V((float)random.NextDouble() - .5f, 0, (float)random.NextDouble() - .5f);
                }
                bool due = asked.Tick % 2 == 0;
                for (int k = 0; k < guess.Length; k++)
                {
                    InputFrame frame = k % 2 == 0 ? x : y, other = frame;
                    other.Alt = !other.Alt;
                    guess[k] = asked.Ask(k, frame);
                    if (guess[k] != asked.Ask(k, other)) differ++;
                }
                quiet.Step(x, y);
                asked.Step(x, y);
                bool spell = Happened(asked, EventKind.Cast) || Happened(asked, EventKind.Burst);
                for (int k = 0; k < guess.Length; k++)
                {
                    same &= quiet.B[k] == null ? asked.B[k] == null : asked.B[k] != null && quiet.B[k].P == asked.B[k].P && quiet.B[k].Velocity == asked.B[k].Velocity;
                    if (!due || spell || k >= 2 && asked.B[k] == null) continue;
                    right &= guess[k] == request[k];
                    answers++;
                }
                same &= quiet.HP[0] == asked.HP[0] && quiet.HP[1] == asked.HP[1] && quiet.Qi[0] == asked.Qi[0] && quiet.Qi[1] == asked.Qi[1];
            }
            same &= quiet.Tick == asked.Tick && quiet.ReadSteps[0] == asked.ReadSteps[0] && quiet.ReadSteps[1] == asked.ReadSteps[1];
        }
        Console.WriteLine("   " + answers + " answers compared, the second key changed " + differ);
        Test(same, "asking a technique leaves the fight exactly as it was");
        Test(right && answers > 10000 && differ > 0, "the answer is the one the next step uses");
        Test(World().Ask(0, default) == V.Zero, "a pilot without a technique answers nothing");
    }

    public static void Check()
    {
        var w = World();
        Run(w, 240, new InputFrame { Move = V.UnitX });
        Test(Math.Abs(w.B[0].Velocity.Length() - L.PilotSpeed) < .3f || w.B[0].P.X > 15, "pilot reaches full speed");
        Run(w, 180, new InputFrame { Move = -V.UnitX });
        Run(w, (int)(5 / L.PilotDrag * 60), default);
        Test(w.B[0].Velocity.Length() < .01f * L.PilotSpeed, "pilot stops when the stick is released");

        w = World();
        Run(w, 300, new InputFrame { Move = -V.UnitY });
        Test(Math.Abs(w.B[0].P.Y - (L.PilotRadius + L.PilotHalfHeight)) < .01f, "pilot stands on the floor");

        w = World(Thrust);
        w.B[2].P = new V(5, 5, -6);
        float before = w.Qi[0];
        Run(w, 30, new InputFrame { Aim = V.UnitX, Held = true });
        float spent = before - w.Qi[0];
        Test(spent > 0 && spent <= (L.QiRate) * .5f + .01f, "qi flow is limited, spent " + spent);
        Test(w.B[2].Velocity.X > 5, "the sword still accelerates");
        float low = w.Qi[0];
        Run(w, 60, default);
        Test(w.Qi[0] > low && w.Qi[0] <= L.Qi, "qi recovers up to the limit");

        w = World();
        w.B[3].P = w.B[0].P + new V(2, .75f, 0);
        w.B[3].Velocity = new V(-20, 0, 0);
        Run(w, 15, default);
        Test(w.HP[0] < L.Life, "a sword at head height hits");
        w = World();
        w.B[3].P = w.B[0].P + new V(2, 1.2f, 0);
        w.B[3].Velocity = new V(-20, 0, 0);
        Run(w, 15, default);
        Test(w.HP[0] == L.Life, "a sword above the head misses");

        w = World();
        Pillar c = L.Pillars[0];
        V inward = V.Normalize(new V(-c.Foot.X, 0, -c.Foot.Z));
        w.B[2].P = c.Foot + inward * 4 + new V(0, 2, 0);
        w.B[2].Velocity = -inward * 30;
        Run(w, 20, default);
        Test(V.Dot(w.B[2].Velocity, inward) > 0, "a pillar bounces a sword back");
        w.B[2].P = c.Foot + inward * 4 + new V(0, c.Height + 1, 0);
        w.B[2].Velocity = -inward * 6;
        Run(w, 40, default);
        Test(V.Dot(w.B[2].Velocity, inward) < 0, "a sword passes over the pillar");

        w = World();
        w.B[0].P = c.Foot + inward * 2 + new V(0, 2, 0);
        V across = V.Cross(V.UnitY, inward);
        Run(w, 180, new InputFrame { Move = V.Normalize(across * .5f - inward) });
        Test(w.SaturatedTicks == 0, "a pilot pushing against a pillar does not freeze the world");
        Test(Math.Abs(V.Dot(w.B[0].P - c.Foot, across)) > L.PilotRadius, "a pilot slides around a pillar");

        w = World(Thrust);
        w.Step(new InputFrame { Aim = V.UnitX, Held = true, Focus = 2 }, default);
        Test(w.B[2].Velocity == V.Zero, "keys reach only the focused weapon");

        w = World(body: "mindsea/2\npush stick");
        w.Step(new InputFrame { Move = V.UnitX }, default);
        Test(w.MoveCommand[0] == V.UnitX, "a body technique can read the stick");
        Jams();
        Asking();
        Vein();
        Spells();
        Talismans();
        Fields();
        Steering();
        Charges();
        Shields();
        Makings();
        bool rejected = false;
        try { Mind.Compile("mindsea/1\npush stick"); } catch (FormatException) { rejected = true; }
        Test(rejected, "mindsea/1 does not know the stick");

        var broken = new Loadout("b", new[] { new Weapon(Material.LightSword, "mindsea/2\nspeed num 5\nx add foe speed\npush x") }, "mindsea/3\nwhen held\npush up", null, new[] { new Talisman(2, "mindsea/2\npush up") });
        var problems = broken.Problems(L);
        Test(problems.Count == 4 && problems[0].StartsWith("1.light.mind：第 3 行"), "every problem is listed with its file and line");
        Test(new Loadout("g", new[] { new Weapon(Material.LightSword, Still) }).Problems(L).Count == 0, "a sound loadout has no problems");

        w = World();
        int held = 0;
        for (int i = 0; i < 240; i++) { if (AgentPilot.Read(w, 0, .25f).Held) held++; w.Tick++; }
        Test(held == 60, "an agent can hold the key part of the time");
    }
}
