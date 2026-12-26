using System;
using V = System.Numerics.Vector3;

namespace Mindsea
{
    public struct InputFrame
    {
        public V Aim, Move;
        public bool Held, Alt;
        /// <summary>0 sends the keys to every weapon. n sends them only to weapon slot n.</summary>
        public int Focus;
        /// <summary>Condenses the spell on the step this turns true, and feeds a charged one for as long as it stays true.</summary>
        public bool Cast;
        /// <summary>The shield's own key. Only its script sees it, as held.</summary>
        public bool Shield;
    }

    public sealed class Body
    {
        public V P, Velocity;
        public readonly float Mass, Radius, HalfHeight;
        public readonly Material Material;
        public Body(V p, float mass, float radius, float halfHeight = 0, Material material = null)
        {
            P = p; Mass = mass; Radius = radius; HalfHeight = halfHeight; Material = material;
        }
    }

    /// <summary>One contact, for presentation. Other is -1 for walls and pillars.</summary>
    public struct Impact
    {
        public int Body, Other;
        public V Point, Normal;
        /// <summary>Damage is the life lost at once. Blocked is what the shield took.</summary>
        public float Speed, Damage, Blocked;
        /// <summary>What the weapon's nature made of the rest: life that will burn away, seconds of cold, seconds without control, qi lost.</summary>
        public float Burn, Chill, Daze, Decay;
    }

    public enum EventKind { Cast, Burst, Talisman, Field, Release }

    /// <summary>
    /// Something that happened this step, for presentation. Index is the talisman's position, else 0.
    /// Direction is unit length or zero. Strength is the speed change in m/s, at the center for a burst.
    /// Release is a spell leaving its caster. Its strength is how far it was fed, 0 to 1.
    /// </summary>
    public struct WorldEvent
    {
        public EventKind Kind;
        public int Side, Body, Index;
        public V Point, Direction;
        public float Strength;
    }

    /// <summary>
    /// The only authority on what happens in a battle. Fixed step, no allocation while stepping.
    /// Bodies are indexed owner + 2 * slot: 0 and 1 are the pilots, then weapon slot 1, and so on.
    /// An entry is null when that side has no weapon in the slot. If anyone brought a spell, the last
    /// slot holds the spells, each null except while condensed.
    /// </summary>
    public sealed class Arena
    {
        public const float Dt = 1f / 60;

        public readonly Laws Laws;
        public readonly Body[] B;
        public readonly float[] Qi, HP;
        public int Tick;
        public readonly Impact[] Impacts = new Impact[32];
        public int ImpactCount;
        public readonly WorldEvent[] Events = new WorldEvent[8];
        public int EventCount;
        /// <summary>The first tick at which each side may cast again.</summary>
        public readonly int[] SpellReadyAt = new int[2];
        /// <summary>Steps each side has spent as the only pilot inside the vein. Laws.VeinTicks of them win.</summary>
        public readonly int[] VeinHeld = new int[2];

        // Diagnostics. Techniques cannot read any of these.
        public readonly Sample[] Echo = new Sample[2];
        public readonly bool[] Mute = new bool[2];
        public readonly bool[] BodySensorOff = new bool[2];
        public readonly float[] SelfDamage = new float[2];
        public readonly int[] Hits = new int[2];
        public readonly int[] ReadSteps = new int[2];
        public readonly int[] BodyReads = new int[2];
        public readonly V[] MoveCommand = new V[2];
        public readonly float[] LastScale = new float[2];
        /// <summary>The force each side's techniques asked for in the last step, against the most there is. Far above 1 most of the time means the weapon is too heavy for its technique.</summary>
        public readonly float[] Strain = new float[2];
        public int CrossContacts;
        /// <summary>Steps in which something was caught between others and had to be settled.</summary>
        public int JammedTicks;
        /// <summary>Steps that lost time because their contacts never ended. Should stay 0.</summary>
        public int SaturatedTicks;

        /// <summary>What the nature of weapons left on each pilot: life still to burn away, and seconds of cold and of lost control.</summary>
        public readonly float[] Burn = new float[2], Chill = new float[2], Daze = new float[2];
        readonly float[] cold = new float[2];       // how cold the weapon was that chilled, 0 when nothing is left of it
        readonly float[] warm = new float[2], calm = new float[2];      // seconds until cold and thunder can take hold again

        readonly Mind[] minds;
        readonly float[] steer;         // most a technique can turn this weapon at speed, or 0 when it is free
        readonly float[] pull;          // most a technique can change its velocity in any direction, or 0 when it is free
        readonly float[] bite;          // how much deeper a weapon wounds because it is heavy and compact
        readonly float[] strength;      // a technique pushes a weapon of another mass this much harder than it was written to
        readonly V[] request, impulse;

        sealed class Charm
        {
            public Mind Mind;
            public int Side, Index, Target, Uses, ReadyAt;
            public bool Pending;
            public V Push;
        }
        readonly Charm[] charms;
        readonly int spells;                    // index of side 0's spell, or B.Length when nobody has one
        readonly Body[] spellBody = new Body[2];
        readonly int[] spellEnds = new int[2];
        readonly bool[] castHeld = new bool[2];
        readonly bool[] charged = new bool[2], feeding = new bool[2];
        /// <summary>How far each side's last spell was fed, 0 to 1.</summary>
        public readonly float[] SpellCharge = new float[2];

        readonly Mind[] shields = new Mind[2];
        readonly V[] shieldWish = new V[2];
        /// <summary>How hard each side's shield is, 0 to 1, and where its qi is gathered: zero is evenly around, a unit vector is all on that side.</summary>
        public readonly float[] ShieldHard = new float[2];
        public readonly V[] ShieldAt = new V[2];
        /// <summary>For how many seconds each shield has been held gathered on one side, less the time it rested.</summary>
        public readonly float[] ShieldTired = new float[2];
        /// <summary>Points of life each side's shield has saved, the qi it has used, and the tick it first saved something, or -1.</summary>
        public readonly float[] ShieldSaved = new float[2], ShieldSpent = new float[2];
        public readonly int[] ShieldFirst = { -1, -1 };

        // One copy of the script for every body, so that r0 and r1 belong to the body being pushed.
        readonly Mind[][] fields = new Mind[2][];
        readonly bool[] fieldOnSelf = new bool[2];
        readonly V[] fieldAim = new V[2];
        readonly V[,] fieldPush;
        /// <summary>The middle of the last field each side raised, the ticks it holds from and until, and what is left of its budget.</summary>
        public readonly V[] FieldAt = new V[2];
        public readonly int[] FieldStart = new int[2], FieldEnd = new int[2];
        public readonly float[] FieldLeft = new float[2];
        /// <summary>First tick at which each side may raise a field.</summary>
        public readonly int[] FieldReadyAt = new int[2];

        public Arena(Laws laws, Loadout first, Loadout second)
        {
            Laws = laws;
            Qi = new[] { laws.Qi, laws.Qi };
            HP = new[] { laws.Life, laws.Life };
            spells = 2 + 2 * Math.Max(first.Weapons.Length, second.Weapons.Length);
            int size = spells + (first.Spell != null || second.Spell != null ? 2 : 0);
            B = new Body[size];
            minds = new Mind[size];
            strength = new float[size];
            steer = new float[size];
            pull = new float[size];
            bite = new float[size];
            request = new V[size];
            impulse = new V[size];
            fieldPush = new V[2, size];
            charms = new Charm[first.Talismans.Length + second.Talismans.Length];
            Equip(0, first);
            Equip(1, second);
        }

        /// <summary>The 0.1c layout: one light sword and one stone each, ten metres apart.</summary>
        public Arena(string a, string b, string stoneA = null, string stoneB = null, string bodyA = null, string bodyB = null)
            : this(Laws.V01c, Classic(a, stoneA, bodyA), Classic(b, stoneB, bodyB))
        {
            for (int i = 0; i < 2; i++)
            {
                B[i].P = new V(0, 0, i * 10);
                B[i + 2].P = new V(0, 0, i == 0 ? 1 : 9);
                B[i + 4].P = new V(i == 0 ? -3 : 3, 0, i * 10);
            }
        }

        static Loadout Classic(string blade, string stone, string body)
        {
            return new Loadout("", new[] { new Weapon(Material.LightSword, blade), new Weapon(Material.Stone, stone) }, body);
        }

        void Equip(int side, Loadout loadout)
        {
            var problems = loadout.Problems(Laws);
            if (problems.Count > 0) throw new FormatException(string.Join("\n", problems));
            B[side] = new Body(V.Zero, Laws.PilotMass, Laws.PilotRadius, Laws.PilotHalfHeight);
            if (loadout.Body != null) minds[side] = Mind.Compile(loadout.Body);
            for (int slot = 0; slot < loadout.Weapons.Length; slot++)
            {
                int k = side + 2 + 2 * slot;
                Weapon w = loadout.Weapons[slot];
                Material made = w.Blueprint == null ? w.Material : Laws.Crafting.Make(w.Blueprint, Laws.Qi);
                B[k] = new Body(V.Zero, made.Mass, made.Radius, 0, made);
                strength[k] = made.Mass / w.Material.Mass;
                float ease = Math.Max(1, Laws.HeavyMass / made.Mass);
                if (ease == 1 || Laws.Crafting != null) steer[k] = (float)((float)(Laws.SteerMost * ease) * ease) * ease;
                pull[k] = (float)((float)(Laws.HeavyPull * ease) * ease) * ease;
                float bulk = (float)((float)(made.Radius * made.Radius) / (float)((float)(Material.LightSword.Radius * Material.LightSword.Radius) * made.Mass));
                bite[k] = 1 + (float)((float)((float)(Laws.HeavyHit - 1) / (float)((float)(ease * ease) * ease)) * Math.Max(0, Math.Min(1, (float)(1.5f - bulk) * 2)));
                // Nothing of this touches a flying sword of 1 kg or less. A limit above what it can be pushed at all is none.
                if (made.Mass <= 1) { steer[k] = pull[k] = 0; bite[k] = 1; }
                if ((float)(steer[k] * made.Mass) >= Laws.Force) steer[k] = 0;
                if ((float)(pull[k] * made.Mass) >= Laws.Force) pull[k] = 0;
                if (w.Technique != null) minds[k] = Mind.Compile(w.Technique);
            }
            if (loadout.Spell != null)
            {
                minds[spells + side] = Mind.Compile(loadout.Spell);
                spellBody[side] = new Body(V.Zero, Laws.SpellMass, Laws.SpellRadius);
            }
            if (loadout.Field != null)
            {
                fields[side] = new Mind[B.Length];
                for (int i = 0; i < B.Length; i++) fields[side][i] = Mind.Compile(loadout.Field);
                fieldOnSelf[side] = loadout.FieldOnSelf;
            }
            if (loadout.Shield != null) shields[side] = Mind.Compile(loadout.Shield);
            charged[side] = loadout.Charged;
            for (int i = 0; i < loadout.Talismans.Length; i++)
            {
                Talisman t = loadout.Talismans[i];
                int target = t.Target == Talisman.Spell ? spells + side : side + 2 * t.Target;
                int place = Array.IndexOf(charms, null);
                charms[place] = new Charm { Mind = Mind.Compile(t.Script), Side = side, Index = i, Target = target, Uses = Laws.TalismanUses };
            }
        }

        /// <summary>Weapon slots per side, the larger of the two loadouts.</summary>
        public int WeaponSlots { get { return spells / 2 - 1; } }

        /// <summary>Where this side's spell appears in B, or -1 if it brought none.</summary>
        public int SpellIndex(int side) { return spellBody[side] == null ? -1 : spells + side; }

        /// <summary>Whether this side brought a field, and whether it is pushing now. A field that is still forming is not open.</summary>
        public bool HasField(int side) { return fields[side] != null; }
        public bool FieldOnSelf(int side) { return fieldOnSelf[side]; }
        public bool FieldOpen(int side) { return Tick >= FieldStart[side] && Tick < FieldEnd[side]; }

        public bool HasShield(int side) { return shields[side] != null; }
        /// <summary>Whether this side's spell waits overhead and is fed while its key is held.</summary>
        public bool Charged(int side) { return charged[side]; }

        /// <summary>Whether this side is holding its spell overhead and feeding it. Until it leaves, its technique does nothing.</summary>
        public bool Feeding(int side) { return feeding[side]; }

        public int SenseUsed(int side)
        {
            int cost = 0;
            for (int k = side; k < minds.Length; k += 2) if (minds[k] != null) cost += minds[k].Cost;
            foreach (Charm c in charms) if (c != null && c.Side == side) cost += c.Mind.Cost;
            if (fields[side] != null) cost += fields[side][0].Cost;
            if (shields[side] != null) cost += shields[side].Cost;
            return cost;
        }

        public bool Finished { get { return Tick >= Laws.MatchTicks || HP[0] <= 0 || HP[1] <= 0 || HoldsVein(0) || HoldsVein(1); } }

        /// <summary>The side that wins if the battle ends now, or -1 for a draw. A fallen pilot loses, then a held vein wins, then more life.</summary>
        public int Winner
        {
            get
            {
                if (HP[0] > 0 && HP[1] > 0)
                    for (int side = 0; side < 2; side++) if (HoldsVein(side)) return side;
                float lead = (float)(HP[0] - HP[1]);
                return Math.Abs(lead) <= .01f ? -1 : lead > 0 ? 0 : 1;
            }
        }

        bool HoldsVein(int side) { return Laws.VeinTicks > 0 && VeinHeld[side] >= Laws.VeinTicks; }

        /// <summary>The side alone in the vein now, or -1 when it is empty or both are inside.</summary>
        public int VeinHolder { get { return InVein(0) == InVein(1) ? -1 : InVein(0) ? 0 : 1; } }

        /// <summary>Whether this pilot's center is inside the vein.</summary>
        public bool InVein(int side) { return Laws.VeinTicks > 0 && Exact.LengthSquared(B[side].P - Laws.Vein) <= (float)(Laws.VeinRadius * Laws.VeinRadius); }

        public void Step(InputFrame a, InputFrame b)
        {
            ImpactCount = 0;
            EventCount = 0;
            Condense(0, a);
            Condense(1, b);
            Read(0, a);
            Read(1, b);
            Guard(0, a);
            Guard(1, b);
            if (Tick % 2 == 0) UseCharms(a, b);
            Act(0, a);
            Act(1, b);
            PushFields();
            Linger();
            Sweep();
            int holder = VeinHolder;
            if (holder >= 0) VeinHeld[holder]++;
            Tick++;
        }

        // Sensing and techniques ----------------------------------------------------------

        public Sample Scan(int side)
        {
            var result = default(Sample);
            float best = (float)(Laws.ScanRange * Laws.ScanRange);
            var pilot = B[side];
            for (int k = 3 - side; k < B.Length; k += 2)
            {
                if (B[k] == null) continue;
                V p = B[k].P - pilot.P, v = B[k].Velocity - pilot.Velocity;
                float d = Exact.LengthSquared(p);
                if (d > best || (result.Valid && d == best) || Exact.Dot(p, v) >= 0) continue;
                result = new Sample { Valid = true, Offset = p, Relative = v, Radius = B[k].Radius };
                best = d;
            }
            return result;
        }

        void Read(int side, InputFrame frame)
        {
            Body me = B[side], other = B[1 - side];
            if (Tick % 6 == 0) Echo[side] = Mute[side] ? default(Sample) : Scan(side);
            if (Echo[side].Valid) Echo[side].Age = (Tick % 6) * Dt;
            bool see = Exact.LengthSquared(me.P - other.P) <= (float)(Laws.SightRange * Laws.SightRange);
            for (int k = side; k < B.Length; k += 2)
            {
                Mind mind = minds[k];
                if (mind == null) continue;
                Body carrier = B[k];
                if (carrier == null) continue;      // a spell that is not condensed
                if (k >= 2 && (k >= spells && feeding[side] || Daze[side] > 0 || Exact.LengthSquared(me.P - carrier.P) > (float)(Laws.LinkRange * Laws.LinkRange) || Qi[side] <= 0))
                {
                    mind.Reset();
                    request[k] = V.Zero;
                    continue;
                }
                if (Tick % 2 != 0) continue;
                Sample sample = k < 2 && BodySensorOff[side] ? default(Sample) : Echo[side];
                if (sample.Valid && mind.SensesIncoming)
                {
                    ReadSteps[side]++;
                    if (k < 2) BodyReads[side]++;
                }
                request[k] = mind.Step(Look(side, k, frame, see, sample));
                if (k >= 2 && k < spells) request[k] *= strength[k];
            }
        }

        /// <summary>
        /// What the technique of B[body] would answer in the coming Step to this frame, with nothing changed by asking.
        /// Zero when there is no technique, or when the body is out of its pilot's control. A spell that
        /// condenses or bursts in that Step is not counted. Techniques answer on even ticks only; on an odd tick this is the answer they would give now.
        /// </summary>
        public V Ask(int body, InputFrame frame)
        {
            int side = body & 1;
            if (minds[body] == null || B[body] == null || body >= spells && feeding[side] || body >= 2 && Daze[side] > 0) return V.Zero;
            V reach = B[side].P - B[body].P;
            if (body >= 2 && (Exact.LengthSquared(reach) > (float)(Laws.LinkRange * Laws.LinkRange) || Qi[side] <= 0)) return V.Zero;
            Sample sample = Echo[side];
            if (Tick % 6 == 0) sample = Mute[side] ? default(Sample) : Scan(side);
            if (sample.Valid) sample.Age = (Tick % 6) * Dt;
            if (body < 2 && BodySensorOff[side]) sample = default(Sample);
            bool see = Exact.LengthSquared(B[side].P - B[1 - side].P) <= (float)(Laws.SightRange * Laws.SightRange);
            V answer = minds[body].Ask(Look(side, body, frame, see, sample));
            return body >= 2 && body < spells ? answer * strength[body] : answer;
        }

        View Look(int side, int k, InputFrame frame, bool see, Sample sample)
        {
            Body me = B[side], other = B[1 - side], carrier = B[k];
            bool focused = k < 2 || k >= spells || frame.Focus == 0 || frame.Focus == k / 2;
            return new View
            {
                Echo = sample, Home = me.P - carrier.P, Vel = carrier.Velocity, Pilot = me.Velocity,
                Aim = Direction(frame.Aim), Foe = other.P - carrier.P, Drift = other.Velocity, Visible = see,
                Held = frame.Held && focused, Alt = frame.Alt && focused, Time = Tick * Dt,
                Stick = Cap(frame.Move, 1), Qi = Qi[side] / Laws.Qi,
                Vein = Laws.Vein - carrier.P,
            };
        }

        static V Direction(V v) { return Exact.LengthSquared(v) < 1e-8f ? V.Zero : Exact.Normalize(v); }

        // Spells and talismans ------------------------------------------------------------

        void Condense(int side, InputFrame frame)
        {
            int k = spells + side;
            bool pressed = frame.Cast && !castHeld[side];
            castHeld[side] = frame.Cast;
            if (pressed && fields[side] != null) RaiseField(side, Direction(frame.Aim));
            Body ball = spellBody[side];
            if (ball == null) return;
            if (B[k] != null)
            {
                if (feeding[side]) Feed(side, frame.Cast);
                else if (Tick >= spellEnds[side]) Burst(k);
                return;
            }
            V aim = Direction(frame.Aim);
            if (!pressed || aim == V.Zero || Tick < SpellReadyAt[side] || Qi[side] < Laws.SpellCost) return;
            Qi[side] -= Laws.SpellCost;
            V room = Laws.Half - new V(ball.Radius);
            ball.P = V.Clamp(B[side].P + aim, Laws.Center - room, Laws.Center + room);
            ball.Velocity = B[side].Velocity;
            B[k] = ball;
            minds[k].Reset();
            request[k] = V.Zero;
            SpellReadyAt[side] = Tick + (int)(float)((float)(Laws.SpellGap / Dt) + .5f);
            spellEnds[side] = Tick + (int)(float)((float)(Laws.SpellLife / Dt) + .5f);
            SpellCharge[side] = 0;
            Tell(EventKind.Cast, side, k, 0, ball.P, aim, 0);
            if (!charged[side]) return;
            feeding[side] = true;
            Carry(side);
        }

        /// <summary>One more step of feeding the ball overhead, or its release when the key goes up.</summary>
        void Feed(int side, bool held)
        {
            int k = spells + side;
            if (!held || Tick >= spellEnds[side] - (int)(float)((float)((float)(Laws.SpellLife - Laws.ChargeHold) / Dt) + .5f))
            {
                feeding[side] = false;
                spellEnds[side] = Tick + (int)(float)((float)(Laws.SpellLife / Dt) + .5f);
                Tell(EventKind.Release, side, k, 0, B[k].P, V.Zero, SpellCharge[side]);
                return;
            }
            float more = Math.Min(Dt / Laws.ChargeTime, 1 - SpellCharge[side]);
            if (more > 0 && Qi[side] > (float)(more * Laws.ChargeCost))
            {
                Qi[side] -= (float)(more * Laws.ChargeCost);
                int gap = (int)(float)((float)(Fed(side, Laws.SpellGap, Laws.ChargeGap) / Dt) + .5f);
                SpellCharge[side] += more;
                SpellReadyAt[side] += (int)(float)((float)(Fed(side, Laws.SpellGap, Laws.ChargeGap) / Dt) + .5f) - gap;
            }
            Carry(side);
        }

        void Carry(int side)
        {
            Body ball = B[spells + side], me = B[side];
            V room = Laws.Half - new V(ball.Radius);
            ball.P = V.Clamp(me.P + new V(0, (float)(me.HalfHeight + me.Radius) + (float)(2 * ball.Radius), 0), Laws.Center - room, Laws.Center + room);
            ball.Velocity = me.Velocity;
        }

        /// <summary>A value of this side's spell, between that of a plain ball and that of a full one.</summary>
        float Fed(int side, float plain, float full) { return plain + (float)((float)(full - plain) * SpellCharge[side]); }

        /// <summary>How far the burst of this side's last spell reaches.</summary>
        public float BurstRange(int side) { return Fed(side, Laws.BurstRange, Laws.ChargeRange); }

        /// <summary>The fastest this body can fly.</summary>
        float Top(int i) { return i < 2 ? Laws.PilotSpeed : i < spells ? Laws.CarrierSpeed : Fed(i & 1, Laws.CarrierSpeed, Laws.ChargeTop); }

        void RaiseField(int side, V aim)
        {
            if (aim == V.Zero || Tick < FieldReadyAt[side] || Qi[side] < Laws.FieldCost) return;
            V me = B[side].P, foe = B[1 - side].P - me;
            float far = Exact.LengthSquared(foe) > (float)(Laws.SightRange * Laws.SightRange) ? Laws.FieldBlind
                : Math.Max(Laws.FieldNear, Math.Min(Laws.FieldFar, Exact.Dot(foe, aim)));
            FieldAt[side] = V.Clamp(fieldOnSelf[side] ? me : me + aim * far, Laws.Center - Laws.Half, Laws.Center + Laws.Half);
            fieldAim[side] = aim;
            Qi[side] -= Laws.FieldCost;
            FieldStart[side] = Tick + (int)(float)((float)(Laws.FieldForm / Dt) + .5f);
            FieldEnd[side] = FieldStart[side] + (int)(float)((float)(Laws.FieldLife / Dt) + .5f);
            FieldReadyAt[side] = Tick + (int)(float)((float)(Laws.FieldGap / Dt) + .5f);
            FieldLeft[side] = Laws.FieldBudget;
            foreach (Mind mind in fields[side]) mind.Reset();
            Tell(EventKind.Field, side, side, 0, FieldAt[side], aim, Laws.FieldRadius);
        }

        /// <summary>
        /// Asks each open field about every body inside it, then pushes. Everything is read before anything is pushed,
        /// and a field that cannot pay for all its pushes weakens them alike, so no side gains by its place in B.
        /// </summary>
        void PushFields()
        {
            for (int side = 0; side < 2; side++)
            {
                if (!FieldOpen(side)) continue;
                float price = 0;
                for (int i = 0; i < B.Length; i++)
                {
                    fieldPush[side, i] = V.Zero;
                    Body b = B[i];
                    if (b == null) continue;
                    V home = FieldAt[side] - b.P;
                    if (Exact.LengthSquared(home) > (float)(Laws.FieldRadius * Laws.FieldRadius)) continue;
                    V answer = fields[side][i].Step(new View
                    {
                        Home = home, Vel = b.Velocity, Aim = fieldAim[side], Vein = Laws.Vein - b.P,
                        Time = (Tick - FieldStart[side]) * Dt, Qi = FieldLeft[side] / Laws.FieldBudget,
                    });
                    fieldPush[side, i] = Cap(answer, i < 2 ? Laws.FieldPilotPush : Laws.FieldForce) * Dt;
                    if (i >= 2) price = (float)(price + (float)((float)(2 * Exact.Length(fieldPush[side, i])) + Work(b, fieldPush[side, i])));
                }
                if (price < FieldLeft[side]) { FieldLeft[side] -= price; continue; }
                // Work grows faster than the push, so this share is always covered by what is left.
                float share = price > 0 ? (float)(FieldLeft[side] / price) : 1;
                for (int i = 2; i < B.Length; i++) fieldPush[side, i] *= share;
                FieldLeft[side] = 0;
            }
            for (int side = 0; side < 2; side++)
            {
                if (!FieldOpen(side)) continue;
                for (int i = 0; i < B.Length; i++)
                    if (B[i] != null && fieldPush[side, i] != V.Zero)
                        B[i].Velocity = Cap(B[i].Velocity + (i < 2 ? fieldPush[side, i] : fieldPush[side, i] / B[i].Mass), Top(i));
                if (FieldLeft[side] <= 0) FieldEnd[side] = Tick + 1;
            }
        }

        /// <summary>Pushes everything in range outwards, the caster's own things included.</summary>
        void Burst(int k)
        {
            V center = B[k].P;
            int side = k & 1;
            float range = BurstRange(side), speed = Fed(side, Laws.BurstSpeed, Laws.ChargeSpeed);
            B[k] = null;
            feeding[side] = false;
            request[k] = V.Zero;
            Tell(EventKind.Burst, side, k, 0, center, V.Zero, speed);
            for (int i = 0; i < B.Length; i++)
            {
                Body b = B[i];
                if (b == null) continue;
                V away = FromAxis(b.P - center, b.HalfHeight);
                float distance = Exact.Length(away);
                float strength = (float)(1 - (float)(Math.Max(0, distance - b.Radius) / range));
                if (strength <= 0) continue;
                V direction = distance < 1e-4f ? V.UnitY : away / distance;
                b.Velocity = Cap(b.Velocity + direction * (float)(speed * strength), Top(i));
                if (i >= 2) continue;
                float whole = (float)(Fed(side, Laws.BurstDamage, Laws.ChargeDamage) * strength), damage = Shielded(i, side, Exact.Negate(direction), whole);
                Hurt(i, side, damage);
                Report(i, k, center + direction * Math.Max(0, distance - b.Radius), Exact.Negate(direction), 0, damage, whole - damage);
            }
        }

        /// <summary>All conditions are read before any push lands, so neither side acts first.</summary>
        void UseCharms(InputFrame a, InputFrame b)
        {
            bool see = Exact.LengthSquared(B[0].P - B[1].P) <= (float)(Laws.SightRange * Laws.SightRange);
            foreach (Charm c in charms)
            {
                c.Pending = false;
                if (B[c.Target] == null || c.Target >= spells && feeding[c.Side]) { c.Mind.Reset(); continue; }
                V push = c.Mind.Step(Look(c.Side, c.Target, c.Side == 0 ? a : b, see, Echo[c.Side]));
                c.Push = Cap(push, c.Target < 2 ? Laws.TalismanPilotPush : Laws.TalismanCarrierPush);
                c.Pending = c.Mind.Fired && c.Uses > 0 && Tick >= c.ReadyAt && push != V.Zero;
            }
            foreach (Charm c in charms)
            {
                if (!c.Pending) continue;
                Body body = B[c.Target];
                body.Velocity = Cap(body.Velocity + c.Push, Top(c.Target));
                c.Uses--;
                c.ReadyAt = Tick + (int)(float)((float)(Laws.TalismanGap / Dt) + .5f);
                Tell(EventKind.Talisman, c.Side, c.Target, c.Index, body.P, Direction(c.Push), Exact.Length(c.Push));
            }
        }

        void Tell(EventKind kind, int side, int body, int index, V point, V direction, float strength)
        {
            if (EventCount == Events.Length) return;
            Events[EventCount++] = new WorldEvent { Kind = kind, Side = side, Body = body, Index = index, Point = point, Direction = direction, Strength = strength };
        }

        // Shield --------------------------------------------------------------------------

        /// <summary>Hardens or softens the shield and moves its qi as its script says. Both take time, and holding it costs qi.</summary>
        void Guard(int side, InputFrame frame)
        {
            Mind mind = shields[side];
            if (mind == null) return;
            if (Tick % 2 == 0)
            {
                frame.Held = frame.Shield;
                frame.Focus = 0;
                bool see = Exact.LengthSquared(B[0].P - B[1].P) <= (float)(Laws.SightRange * Laws.SightRange);
                shieldWish[side] = Cap(mind.Step(Look(side, side, frame, see, Echo[side])), 1);
            }
            float step = (float)(Dt / Laws.ShieldHarden);
            float hard = Math.Max(0, Math.Min(1, ShieldHard[side] + (mind.Fired ? step : -step)));
            ShieldAt[side] = ShieldHard[side] <= 0 ? shieldWish[side] : ShieldAt[side] + Cap(shieldWish[side] - ShieldAt[side], step);
            float gathered = Exact.Length(ShieldAt[side]);
            float upkeep = (float)((float)(hard * (float)(Laws.ShieldEvenUpkeep + (float)((float)((float)(Laws.ShieldSideUpkeep + (float)(Laws.ShieldTiring * ShieldTired[side])) - Laws.ShieldEvenUpkeep) * gathered))) * Dt);
            ShieldTired[side] = Math.Max(0, ShieldTired[side] + (float)((float)((float)((float)(2 * hard) * gathered) - 1) * Dt));
            if (upkeep > Qi[side]) hard = upkeep = 0;
            ShieldHard[side] = hard;
            Spend(side, upkeep);
        }

        void Spend(int side, float qi) { Qi[side] -= qi; ShieldSpent[side] += qi; }

        /// <summary>What is left of a wound that comes from this direction, seen from the pilot. A shield does not help against one's own things.</summary>
        float Shielded(int pilot, int source, V from, float damage)
        {
            if (ShieldHard[pilot] <= 0 || pilot == source || damage <= 0) return damage;
            V at = ShieldAt[pilot];
            float share = (float)(ShieldHard[pilot] * (float)((float)(Laws.ShieldEven * (float)(1 - Exact.Length(at))) + (float)(Laws.ShieldSide * Math.Max(0, Exact.Dot(at, from)))));
            float price = shields[pilot].SensesIncoming ? Laws.ShieldSensePrice : Laws.ShieldPrice;
            float saved = Math.Min(Math.Min(damage * share, Laws.ShieldBite), Qi[pilot] / price);
            Spend(pilot, saved * price);
            ShieldSaved[pilot] += saved;
            if (ShieldFirst[pilot] < 0) ShieldFirst[pilot] = Tick;
            return damage - saved;
        }

        void Hurt(int pilot, int source, float damage)
        {
            if (damage <= 0) return;
            if (pilot == source) SelfDamage[pilot] += Math.Min(damage, HP[pilot]);
            HP[pilot] = Math.Max(0, HP[pilot] - damage);
            Hits[pilot]++;
        }

        /// <summary>Turns the part of a wound that belongs to the weapon's nature into its effect, and returns what is left to wound directly.
        /// A shield does not hold the fire back.</summary>
        float Turn(int pilot, Material weapon, float whole, float damage, ref Impact note)
        {
            float heat = (float)(damage * Math.Abs(weapon.Heat)), thunder = (float)(damage * Math.Abs(weapon.Thunder));
            if (weapon.Heat < 0) heat = warm[pilot] > 0 ? 0 : Math.Min(heat, Laws.ChillMost / Laws.ChillWorth);
            if (weapon.Thunder > 0) thunder = calm[pilot] > 0 ? 0 : Math.Min(thunder, Laws.DazeMost / Laws.DazeWorth);
            if (weapon.Heat > 0) Burn[pilot] += note.Burn = (float)((float)(whole * weapon.Heat) * Laws.BurnWorth);
            else if (heat > 0)
            {
                Chill[pilot] = note.Chill = (float)(heat * Laws.ChillWorth);
                warm[pilot] = note.Chill + Laws.ChillRest;
                cold[pilot] = -weapon.Heat;
            }
            if (weapon.Thunder < 0) Qi[pilot] -= note.Decay = Math.Min(Qi[pilot], thunder * Laws.DecayWorth);
            else if (thunder > 0)
            {
                Daze[pilot] = note.Daze = (float)(thunder * Laws.DazeWorth);
                calm[pilot] = note.Daze + Laws.DazeRest;
            }
            return (float)(damage - heat) - thunder;
        }

        void Linger()
        {
            for (int side = 0; side < 2; side++)
            {
                float burnt = Math.Min(Burn[side], Laws.BurnRate * Dt);
                Burn[side] -= burnt;
                HP[side] = Math.Max(0, HP[side] - burnt);
                Chill[side] = Math.Max(0, Chill[side] - Dt);
                if (Chill[side] <= 0) cold[side] = 0;
                Daze[side] = Math.Max(0, Daze[side] - Dt);
                warm[side] = Math.Max(0, warm[side] - Dt);
                calm[side] = Math.Max(0, calm[side] - Dt);
            }
        }

        // Force and qi --------------------------------------------------------------------

        static V Cap(V v, float c) { return Exact.LengthSquared(v) > (float)(c * c) ? Exact.Normalize(v) * c : v; }

        static float Work(Body b, V j)
        {
            return Math.Max(0, Exact.Dot(b.Velocity, j) + (float)(Exact.LengthSquared(j) / (float)(2 * b.Mass)));
        }

        float Flow(int k) { return k < spells ? B[k].Material.Flow : 1; }

        /// <summary>Qi needed to give every weapon its impulse, scaled by s, including the pilot's recoil.</summary>
        float Price(int side, float s)
        {
            float length = 0;
            V recoil = V.Zero;
            for (int k = side + 2; k < B.Length; k += 2)
            {
                if (B[k] == null) continue;
                V j = impulse[k] * s;
                length = (float)(length + (float)(Exact.Length(j) / Flow(k)));
                recoil -= j;
            }
            // Summed in the 0.1c order. Another order rounds differently and changes recorded matches.
            float price = (float)(2 * length);
            for (int k = side + 2; k < B.Length; k += 2)
                if (B[k] != null) price = (float)(price + (float)(Work(B[k], impulse[k] * s) / Flow(k)));
            return price + Work(B[side], recoil);
        }

        /// <summary>What is left of a push on something that is too heavy, or a spell too full, to be steered freely at its speed.</summary>
        V Steer(int k, V j)
        {
            Body b = B[k];
            if (b != null && pull[k] > 0) j = Cap(j, (float)(pull[k] * b.Mass) * Dt);
            if (b == null || (k < spells ? steer[k] <= 0 : SpellCharge[k & 1] <= 0)) return j;
            float most = k < spells ? steer[k] : (float)(Laws.ChargeSteer / SpellCharge[k & 1]);
            float speed = Exact.Length(b.Velocity);
            if (speed <= Laws.SteerFrom) return j;
            V ahead = b.Velocity / speed, along = ahead * Exact.Dot(j, ahead);
            return along + Cap(j - along, (float)(most * b.Mass) * Dt);
        }

        void Act(int side, InputFrame frame)
        {
            float wanted = 0;
            for (int k = side + 2; k < B.Length; k += 2) wanted = (float)(wanted + Exact.Length(request[k]));
            Strain[side] = wanted / Laws.Force;
            float share = (float)(Laws.Force / Math.Max(Laws.Force, wanted));
            for (int k = side + 2; k < B.Length; k += 2) impulse[k] = Steer(k, request[k] * (float)(Dt * share));

            float flow = (float)(Laws.QiRate * Dt);
            float budget = Math.Min(Qi[side], flow);
            float s = 1;
            if (Price(side, 1) > budget)
            {
                float hi = 1;
                s = 0;
                for (int z = 0; z < 12; z++)
                {
                    float mid = (float)((float)(hi + s) * .5f);
                    if (Price(side, mid) <= budget) s = mid; else hi = mid;
                }
            }
            LastScale[side] = s * share;
            bool drained = s < 1 && Qi[side] <= flow;   // drop the last unusable remainder
            Qi[side] = drained ? 0 : Math.Max(0, Qi[side] - Price(side, s));
            Qi[side] = Math.Min(Laws.Qi, Qi[side] + (float)((float)(Laws.QiRegen * (float)(1 - (float)(Laws.ChillRegen * cold[side]))) * Dt));

            V total = V.Zero;
            for (int k = side + 2; k < B.Length; k += 2)
            {
                if (B[k] == null) continue;
                V j = impulse[k] * s;
                total += j;
                B[k].Velocity = Cap(B[k].Velocity + j / B[k].Mass, Top(k));
            }
            Body me = B[side];
            // A body technique replaces the stick. Recoil and limits still apply.
            MoveCommand[side] = Cap(minds[side] == null ? frame.Move : request[side], 1);
            V velocity = me.Velocity - total / me.Mass + MoveCommand[side] * (float)((float)(Laws.PilotAcceleration * (float)(1 - (float)(Laws.ChillPace * cold[side]))) * Dt);
            if (Laws.PilotDrag > 0) velocity -= me.Velocity * (float)(Laws.PilotDrag * Dt);
            me.Velocity = Cap(velocity, Laws.PilotSpeed);
        }

        // Motion and contact ---------------------------------------------------------------

        /// <summary>
        /// Time until a point at p moving with v touches the sphere of radius r at the origin.
        /// </summary>
        public static float Contact(V p, V v, float r)
        {
            float u = Exact.Dot(p, v), w = Exact.Dot(v, v), c = (float)(Exact.LengthSquared(p) - (float)(r * r));
            if (u >= 0 || w < 1e-10f) return float.PositiveInfinity;
            if (c <= 0) return 0;
            float d = (float)((float)(u * u) - (float)(w * c));
            return d < 0 ? float.PositiveInfinity : (float)(c / (float)(-u + (float)Math.Sqrt(d)));
        }

        /// <summary>The same for an upright capsule whose straight part reaches h above and below the origin.</summary>
        public static float Contact(V p, V v, float r, float h)
        {
            if (h <= 0) return Contact(p, v, r);
            float side = Contact(new V(p.X, 0, p.Z), new V(v.X, 0, v.Z), r);
            if (Math.Abs(p.Y + (float)(v.Y * side)) <= h) return side;
            V cap = new V(0, h, 0);
            return Math.Min(Contact(p - cap, v, r), Contact(p + cap, v, r));
        }

        /// <summary>From the nearest point on the capsule's axis to p.</summary>
        static V FromAxis(V p, float h)
        {
            if (h > 0) p.Y -= Math.Max(-h, Math.Min(h, p.Y));
            return p;
        }

        static V PillarCenter(Pillar c) { return c.Foot + new V(0, c.Height * .5f, 0); }
        static float PillarHalf(Pillar c) { return Math.Max(0, (float)(c.Height * .5f) - c.Radius); }

        /// <summary>One pair that touched during this step. Y is -1 for walls and pillars.</summary>
        struct Touch
        {
            public int X, Y, Pillar, Count;
            public V Normal;    // from X towards the other
            public float Push;
        }
        readonly Touch[] touches = new Touch[MostContacts];
        int touchCount;

        // The first 12 contacts of a step all bounce. A pair that is still at it after that is jammed: something is caught
        // between two others and would bounce ever faster without the step ever ending. Those pairs are settled instead.
        const int FreeContacts = 12, MostContacts = 64;

        void Sweep()
        {
            float left = Dt;
            bool jammed = false;
            touchCount = 0;
            for (int iteration = 0; iteration < MostContacts && left > 0; iteration++)
            {
                float first = left;
                int x = -1, y = -1, pillar = -1;
                V wall = V.Zero;
                for (int i = 0; i < B.Length; i++)
                {
                    Body a = B[i];
                    if (a == null) continue;
                    for (int j = i + 1; j < B.Length; j++)
                    {
                        Body b = B[j];
                        if (b == null) continue;
                        if (j >= spells && (i & 1) == (j & 1)) continue;    // a spell passes through its owner's things
                        float t = Contact(b.P - a.P, b.Velocity - a.Velocity, a.Radius + b.Radius, a.HalfHeight + b.HalfHeight);
                        if (t < first) { first = t; x = i; y = j; pillar = -1; }
                    }
                    if (i >= spells && feeding[i & 1]) continue;    // held close, it slides along walls with its caster
                    V rel = a.P - Laws.Center;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        V n = axis == 0 ? V.UnitX : axis == 1 ? V.UnitY : V.UnitZ;
                        float v = Exact.Dot(a.Velocity, n);
                        if (Math.Abs(v) < 1e-6f) continue;
                        float room = (float)((float)(Exact.Dot(Laws.Half, n) - a.Radius) - (axis == 1 ? a.HalfHeight : 0));
                        if (v < 0) n = Exact.Negate(n);
                        float t = Math.Max(0, (float)(room - Exact.Dot(rel, n)) / Math.Abs(v));
                        if (t < first) { first = t; x = i; y = -1; pillar = -1; wall = n; }
                    }
                    for (int c = 0; c < Laws.Pillars.Length; c++)
                    {
                        Pillar column = Laws.Pillars[c];
                        V gap = a.P - PillarCenter(column);
                        float reach = (float)(a.HalfHeight + PillarHalf(column));
                        // A pilot sliding along a pillar keeps a rounding error of inward speed. Taking it for
                        // a new contact would use up every iteration and freeze the whole step.
                        V outward = FromAxis(gap, reach);
                        if (Exact.Dot(outward, a.Velocity) > (float)(-1e-4f * Exact.Length(outward))) continue;
                        float t = Contact(gap, a.Velocity, a.Radius + column.Radius, reach);
                        if (t < first) { first = t; x = i; y = -1; pillar = c; }
                    }
                }
                foreach (Body b in B) if (b != null) b.P += b.Velocity * first;
                left = (float)(left - first);
                if (x < 0) return;

                if (x >= spells || y >= spells)
                {
                    int otherSpell = x >= spells && y >= spells ? y : -1;
                    Burst(x >= spells ? x : y);
                    if (otherSpell >= 0) Burst(otherSpell);
                }
                else if (y < 0)
                {
                    if (pillar >= 0)
                    {
                        Pillar column = Laws.Pillars[pillar];
                        V away = FromAxis(B[x].P - PillarCenter(column), B[x].HalfHeight + PillarHalf(column));
                        if (Exact.LengthSquared(away) < 1e-10f) { SaturatedTicks++; return; }
                        wall = Exact.Negate(Exact.Normalize(away));
                    }
                    if (Touched(x, -1, pillar, wall) > 2 && iteration >= FreeContacts) { if (!jammed) JammedTicks++; jammed = true; Settle(); }
                    else HitStatic(x, wall);
                }
                else
                {
                    V d = FromAxis(B[y].P - B[x].P, B[x].HalfHeight + B[y].HalfHeight);
                    if (Exact.LengthSquared(d) < 1e-10f) { SaturatedTicks++; return; }
                    V normal = Exact.Normalize(d);
                    if (Touched(x, y, -1, normal) > 2 && iteration >= FreeContacts) { if (!jammed) JammedTicks++; jammed = true; Settle(); }
                    else HitBody(x, y, normal);
                }
            }
            if (left > 0) SaturatedTicks++;
        }

        /// <summary>Notes a contact and returns how often this pair has touched in this step.</summary>
        int Touched(int x, int y, int pillar, V normal)
        {
            for (int i = 0; i < touchCount; i++)
            {
                if (touches[i].X != x || touches[i].Y != y || touches[i].Pillar != pillar) continue;
                if (y < 0 && pillar < 0 && Exact.Dot(touches[i].Normal, normal) < .5f) continue;    // another wall
                touches[i].Normal = normal;
                return ++touches[i].Count;
            }
            touches[touchCount++] = new Touch { X = x, Y = y, Pillar = pillar, Normal = normal, Count = 1 };
            return 1;
        }

        /// <summary>
        /// Lets every pair that touched repeatedly part at 1 cm/s, by the smallest pushes along their normals that do so.
        /// Sliding is kept, momentum is kept, and nothing is wounded.
        /// </summary>
        void Settle()
        {
            const float part = .01f;
            for (int i = 0; i < touchCount; i++) touches[i].Push = 0;
            for (int round = 0; round < 500; round++)
            {
                float worst = 0;
                for (int i = 0; i < touchCount; i++)
                {
                    Touch t = touches[i];
                    if (t.Count < 2) continue;
                    Body a = B[t.X], b = t.Y < 0 ? null : B[t.Y];
                    float closing = (float)(Exact.Dot(t.Normal, b == null ? a.Velocity : a.Velocity - b.Velocity) + part);
                    float ease = (float)((float)(1 / a.Mass) + (b == null ? 0 : (float)(1 / b.Mass)));
                    float push = Math.Max(0, t.Push + (float)(closing / ease));
                    float change = (float)(push - t.Push);
                    touches[i].Push = push;
                    a.Velocity -= t.Normal * (float)(change / a.Mass);
                    if (b != null) b.Velocity += t.Normal * (float)(change / b.Mass);
                    worst = Math.Max(worst, Math.Abs(change) * ease);
                }
                if (worst < 1e-4f) break;
            }
            for (int i = 0; i < B.Length; i++)
                if (B[i] != null) B[i].Velocity = Cap(B[i].Velocity, Top(i));
        }

        void HitStatic(int x, V wall)
        {
            Body p = B[x];
            float speed = Exact.Dot(wall, p.Velocity);
            p.Velocity -= (float)((x < 2 ? Laws.PilotWallBounce : Laws.WallBounce) * speed) * wall;
            Report(x, -1, p.P + wall * p.Radius, Exact.Negate(wall), speed, 0);
        }

        void HitBody(int x, int y, V normal)
        {
            Body p = B[x], q = B[y];
            float closing = Exact.Dot(normal, p.Velocity - q.Velocity);
            float mu = (float)((float)(p.Mass * q.Mass) / (float)(p.Mass + q.Mass));
            if (x >= 2 && (x & 1) != (y & 1)) CrossContacts++;
            float whole = 0, through = 0, damage = 0;
            var turned = default(Impact);
            if (x < 2 && y >= 2)
            {
                whole = (float)((float)((float)(Math.Max(0, (float)((float)((float)(.5f * mu) * closing) * closing) - Laws.DamageThreshold) * Laws.DamageScale) * q.Material.Edge) * bite[y]);
                through = Shielded(x, y & 1, normal, whole);
                damage = (x & 1) == (y & 1) ? through : Turn(x, q.Material, whole, through, ref turned);
                Hurt(x, y & 1, damage);
            }
            V push = normal * (float)((float)(Laws.HitBounce * closing) * mu);
            p.Velocity = Cap(p.Velocity - push / p.Mass, Top(x));
            q.Velocity = Cap(q.Velocity + push / q.Mass, Top(y));
            Report(x, y, q.P - normal * q.Radius, normal, closing, damage, whole - through, turned);
        }

        void Report(int body, int other, V point, V normal, float speed, float damage, float blocked = 0, Impact note = default)
        {
            if (ImpactCount == Impacts.Length) return;
            note.Body = body; note.Other = other; note.Point = point; note.Normal = normal; note.Speed = speed; note.Damage = damage; note.Blocked = blocked;
            Impacts[ImpactCount++] = note;
        }
    }
}
