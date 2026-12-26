using V = System.Numerics.Vector3;

namespace Mindsea
{
    /// <summary>An upright stone column. Immovable, and blocks everything.</summary>
    public readonly struct Pillar
    {
        public readonly V Foot;
        public readonly float Radius, Height;
        public Pillar(V foot, float radius, float height) { Foot = foot; Radius = radius; Height = height; }
    }

    /// <summary>What a weapon is, whoever made it. Its behaviour comes from the technique written on it.</summary>
    public sealed class Material
    {
        /// <summary>"light", "heavy" or "stone" for the weapons everybody has, "craft" for one made from a blueprint.</summary>
        public readonly string Id;
        public readonly float Mass, Radius;
        /// <summary>Flow divides the qi it takes to push the weapon. Edge multiplies its wounds.</summary>
        public readonly float Flow, Edge;
        /// <summary>The share of a wound that turns into something else. Fire is + and cold is -, thunder is + and decay is -.</summary>
        public readonly float Heat, Thunder;
        internal Material(string id, float mass, float radius, float flow = 1, float edge = 1, float heat = 0, float thunder = 0)
        {
            Id = id; Mass = mass; Radius = radius; Flow = flow; Edge = edge; Heat = heat; Thunder = thunder;
        }

        public static readonly Material LightSword = new Material("light", 1, .12f);
        public static readonly Material HeavySword = new Material("heavy", 3, .20f);
        public static readonly Material Stone = new Material("stone", 4, .30f);

        public static Material Find(string id)
        {
            foreach (var m in new[] { LightSword, HeavySword, Stone }) if (m.Id == id) return m;
            throw new System.FormatException("没有叫 " + id + " 的兵器材质，可用的有 light（轻剑）、heavy（重剑）、stone（石块）");
        }
    }

    /// <summary>
    /// Every number the world runs on. A battle is reproducible only together with its laws, so
    /// change a published set by adding a new one with a new Version.
    /// </summary>
    public sealed class Laws
    {
        public string Version;

        public V Center, Half;              // the arena is a closed box
        public Pillar[] Pillars = new Pillar[0];
        public int MatchTicks;

        public float PilotRadius, PilotHalfHeight;  // half height of the capsule's straight part
        public float PilotDrag;             // 1/s
        public float PilotWallBounce;       // 1 + restitution
        public float QiRegen;               // per second
        public float QiRate;                // most qi that can be moved in one second

        public float PilotMass = 80, PilotSpeed = 8, PilotAcceleration = 18;
        public float Life = 100, Qi = 900, Sense = 72;
        public float Force = 100, CarrierSpeed = 40;
        public float LinkRange = 24, SightRange = 20, ScanRange = 6;
        public float WallBounce = 1.6f, HitBounce = 1.55f;
        // A weapon of HeavyMass or more is hard to steer once it is faster than SteerFrom: its technique can then change
        // its velocity sideways by SteerMost m/s2 at most. Speeding up and braking stay free. 0 means no limit.
        // For lighter weapons the limit rises with the cube of the mass ratio. At 1 kg it is out of reach.
        public float SteerMost, HeavyMass = 3, SteerFrom = 4;
        // Such a weapon also gathers speed slowly: its technique can change its velocity by HeavyPull m/s2 at most, in any direction.
        // The limit rises for lighter weapons in the same way. 0 means no limit.
        public float HeavyPull;
        // In return it wounds HeavyHit times as deep. Lighter ones get less of that, and so do bulky ones: a stone spreads its force and gets nothing.
        public float HeavyHit = 1;
        public float DamageThreshold = 24, DamageScale = .12f;
        // How weapons are made, or null when only the three common ones exist, and what one point of a wound turns into.
        public Crafting Crafting;
        public float BurnWorth = 1.1f, BurnRate = 2;                               // points of life, lost at this rate per second
        // Cold and thunder take no more of a wound than they need for their longest effect, and rest afterwards. What they do not take wounds directly.
        public float ChillWorth = 3, ChillMost = 2, ChillRest = 2, ChillPace = 1.25f, ChillRegen = 1;       // seconds, in which the pilot's push and qi recovery lose this much times the weapon's cold
        public float DazeWorth = 2, DazeMost = 1, DazeRest = 2;               // seconds without control over weapons and spell, at most, and safe afterwards
        public float DecayWorth = 110;                                          // qi

        // Spell: a ball of condensed qi that bursts. The burst fades to nothing at BurstRange.
        public float SpellCost = 500, SpellGap = 8, SpellLife = 4, SpellMass = .5f, SpellRadius = .25f;
        public float BurstRange = 3, BurstSpeed = 9, BurstDamage = 7;
        // A spell from spell.charge.mind stays overhead while its key is held and is fed. These are its values after a full
        // ChargeTime seconds; in between they change evenly. The fuller the ball, the slower it flies and the worse it turns.
        public float ChargeTime = 1.2f, ChargeCost = 1000, ChargeGap = 12, ChargeHold = 4;      // ChargeHold is the longest it can be held
        public float ChargeRange = 4, ChargeSpeed = 12, ChargeDamage = 28, ChargeTop = 12, ChargeSteer = 4;
        // Shield: qi around the pilot that takes part of the wounds the other side deals. Its script says when it is up and where
        // the qi gathers: zero spreads it evenly, a unit vector gathers all of it on that side.
        public float ShieldHarden = .5f;                                // seconds to full hardness, or to move all the qi from one side to none
        public float ShieldEven = .25f, ShieldSide = .85f;               // share of a wound taken at full hardness, spread evenly or all on the side it comes from
        public float ShieldBite = float.PositiveInfinity;               // most points of life saved from one wound
        public float ShieldEvenUpkeep = 20, ShieldSideUpkeep = 20;      // qi per second at full hardness, spread evenly or gathered on one side
        public float ShieldTiring = 20;                                 // the gathered part costs this much more qi per second for every second it has been held; it takes as long to rest
        public float ShieldPrice = 60, ShieldSensePrice = 90;          // qi per point of life saved; the second when its script senses attacks by itself
        // Talisman: one free push each time its condition holds. Speeds are the largest change per push.
        public int TalismanUses = 3;
        public bool OneTalismanPerWeapon;   // two on the same weapon made every fight a six-second rush
        public float TalismanGap = 3, TalismanPilotPush = 8, TalismanCarrierPush = 11;
        // Field: a ball of space that pushes everything inside it as its script says, both sides alike. It stays where it was raised.
        public float FieldCost = 150, FieldGap = 8, FieldForm = .4f, FieldLife = 4, FieldRadius = 3.5f;
        public float FieldNear = 1, FieldFar = 12, FieldBlind = 6;      // how far along the aim it may stand, and where it stands when the foe is out of sight
        public float FieldPilotPush = 8, FieldForce = 40;               // most it does to a pilot in m/s2, and to anything else in N
        public float FieldBudget = 400;                                 // what it can spend on pushing weapons and spells before it fades
        // Spirit vein: a ball of space. Being the only pilot inside it for VeinTicks steps in total wins. 0 means there is none.
        public V Vein;
        public float VeinRadius;
        public int VeinTicks;

        /// <summary>The published 0.1c experiment. Kept so that its recorded matches can be replayed.</summary>
        public static readonly Laws V01c = new Laws
        {
            Version = "0.1c",
            Center = new V(0, 0, 5), Half = new V(18),
            MatchTicks = 300,
            PilotRadius = .46f, PilotHalfHeight = 0, PilotWallBounce = 1.6f,
            QiRate = float.PositiveInfinity,
        };

        /// <summary>
        /// Draft laws for the playable arena, still under discussion. The floor is y = 0.
        /// Drag makes 13 m/s² settle at 7.5 m/s, so a pilot stops when the player lets go.
        /// Qi refills in 15 s. The numbers were searched so that the different styles in Tests~/Loadouts can all win.
        /// </summary>
        public static readonly Laws Draft02 = Draft(16);

        /// <summary>The laws a recorded battle was fought under, or null when this engine no longer has them.</summary>
        public static Laws Find(string version)
        {
            if (version == Draft02.Version) return Draft02;
            for (int number = 10; number < 16; number++)
                if (version == "0.2-draft." + number) return Draft(number);
            return version == V01c.Version ? V01c : null;
        }

        // 11 added fields, 12 the limit on turning, 13 shields and spells that can be fed, 14 crafting, in 15 a gathered shield tires, and in 16 heavy weapons need a run-up.
        static Laws Draft(int number)
        {
            return new Laws
            {
                Version = "0.2-draft." + number,
                Center = new V(0, 9, 0), Half = new V(18, 9, 18),
                Pillars = Ring(8, 16.9f, .6f, 6.4f, 2.6f, 2, 5),
                MatchTicks = 180 * 60,
                PilotRadius = .32f, PilotHalfHeight = .58f, PilotWallBounce = 1,
                PilotSpeed = 7.5f, PilotAcceleration = 13, PilotDrag = 13 / 7.5f,
                Qi = 3000, QiRegen = 200, QiRate = 1000,
                Force = 150, CarrierSpeed = 28, ScanRange = 4.2f, DamageThreshold = 10, DamageScale = .02f, OneTalismanPerWeapon = true,
                Sense = 120, SteerMost = number < 12 ? 0 : number < 16 ? 8 : 5, HeavyPull = number < 16 ? 0 : 12, HeavyHit = number < 16 ? 1 : 1.5f, Crafting = number < 14 ? null : Crafting.Draft(),
                ShieldSideUpkeep = number < 15 ? 120 : 20, ShieldTiring = number < 15 ? 0 : 20,
                Vein = new V(0, 2.5f, 0), VeinRadius = 4, VeinTicks = 90 * 60,
            };
        }

        // Matches the stage model: pillars stand half a step off the axes, and some are broken.
        static Pillar[] Ring(int count, float distance, float radius, float height, float brokenHeight, params int[] broken)
        {
            var pillars = new Pillar[count];
            for (int i = 0; i < count; i++)
            {
                double a = 2 * System.Math.PI * (i + .5) / count;
                var foot = new V(-distance * (float)System.Math.Cos(a), 0, -distance * (float)System.Math.Sin(a));
                pillars[i] = new Pillar(foot, radius, System.Array.IndexOf(broken, i) >= 0 ? brokenHeight : height);
            }
            return pillars;
        }
    }
}
