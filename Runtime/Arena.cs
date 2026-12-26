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
        /// <summary>Condenses the spell on the step this turns true.</summary>
        public bool Cast;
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
        public float Speed, Damage;
    }

    public enum EventKind { Cast, Burst, Talisman, Field }

    /// <summary>
    /// Something that happened this step, for presentation. Index is the talisman's position, else 0.
    /// Direction is unit length or zero. Strength is the speed change in m/s, at the center for a burst.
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
        public int CrossContacts;
        /// <summary>Steps in which something was caught between others and had to be settled.</summary>
        public int JammedTicks;
        /// <summary>Steps that lost time because their contacts never ended. Should stay 0.</summary>
        public int SaturatedTicks;

        readonly Mind[] minds;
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
                B[k] = new Body(V.Zero, w.Material.Mass, w.Material.Radius, 0, w.Material);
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

        public int SenseUsed(int side)
        {
            int cost = 0;
            for (int k = side; k < minds.Length; k += 2) if (minds[k] != null) cost += minds[k].Cost;
            foreach (Charm c in charms) if (c != null && c.Side == side) cost += c.Mind.Cost;
            if (fields[side] != null) cost += fields[side][0].Cost;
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
                float lead = HP[0] - HP[1];
                return Math.Abs(lead) <= .01f ? -1 : lead > 0 ? 0 : 1;
            }
        }

        bool HoldsVein(int side) { return Laws.VeinTicks > 0 && VeinHeld[side] >= Laws.VeinTicks; }

        /// <summary>The side alone in the vein now, or -1 when it is empty or both are inside.</summary>
        public int VeinHolder { get { return InVein(0) == InVein(1) ? -1 : InVein(0) ? 0 : 1; } }

        /// <summary>Whether this pilot's center is inside the vein.</summary>
        public bool InVein(int side) { return Laws.VeinTicks > 0 && (B[side].P - Laws.Vein).LengthSquared() <= Laws.VeinRadius * Laws.VeinRadius; }

        public void Step(InputFrame a, InputFrame b)
        {
            ImpactCount = 0;
            EventCount = 0;
            Condense(0, a);
            Condense(1, b);
            Read(0, a);
            Read(1, b);
            if (Tick % 2 == 0) UseCharms(a, b);
            Act(0, a);
            Act(1, b);
            PushFields();
            Sweep();
            int holder = VeinHolder;
            if (holder >= 0) VeinHeld[holder]++;
            Tick++;
        }

        // Sensing and techniques ----------------------------------------------------------

        public Sample Scan(int side)
        {
            var result = default(Sample);
            float best = Laws.ScanRange * Laws.ScanRange;
            var pilot = B[side];
            for (int k = 3 - side; k < B.Length; k += 2)
            {
                if (B[k] == null) continue;
                V p = B[k].P - pilot.P, v = B[k].Velocity - pilot.Velocity;
                float d = p.LengthSquared();
                if (d > best || (result.Valid && d == best) || V.Dot(p, v) >= 0) continue;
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
            bool see = (me.P - other.P).LengthSquared() <= Laws.SightRange * Laws.SightRange;
            for (int k = side; k < B.Length; k += 2)
            {
                Mind mind = minds[k];
                if (mind == null) continue;
                Body carrier = B[k];
                if (carrier == null) continue;      // a spell that is not condensed
                if (k >= 2 && ((me.P - carrier.P).LengthSquared() > Laws.LinkRange * Laws.LinkRange || Qi[side] <= 0))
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
            if (minds[body] == null || B[body] == null) return V.Zero;
            V reach = B[side].P - B[body].P;
            if (body >= 2 && (reach.LengthSquared() > Laws.LinkRange * Laws.LinkRange || Qi[side] <= 0)) return V.Zero;
            Sample sample = Echo[side];
            if (Tick % 6 == 0) sample = Mute[side] ? default(Sample) : Scan(side);
            if (sample.Valid) sample.Age = (Tick % 6) * Dt;
            if (body < 2 && BodySensorOff[side]) sample = default(Sample);
            bool see = (B[side].P - B[1 - side].P).LengthSquared() <= Laws.SightRange * Laws.SightRange;
            return minds[body].Ask(Look(side, body, frame, see, sample));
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

        static V Direction(V v) { return v.LengthSquared() < 1e-8f ? V.Zero : V.Normalize(v); }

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
                if (Tick >= spellEnds[side]) Burst(k);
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
            SpellReadyAt[side] = Tick + (int)(Laws.SpellGap / Dt + .5f);
            spellEnds[side] = Tick + (int)(Laws.SpellLife / Dt + .5f);
            Tell(EventKind.Cast, side, k, 0, ball.P, aim, 0);
        }

        void RaiseField(int side, V aim)
        {
            if (aim == V.Zero || Tick < FieldReadyAt[side] || Qi[side] < Laws.FieldCost) return;
            V me = B[side].P, foe = B[1 - side].P - me;
            float far = foe.LengthSquared() > Laws.SightRange * Laws.SightRange ? Laws.FieldBlind
                : Math.Max(Laws.FieldNear, Math.Min(Laws.FieldFar, V.Dot(foe, aim)));
            FieldAt[side] = V.Clamp(fieldOnSelf[side] ? me : me + aim * far, Laws.Center - Laws.Half, Laws.Center + Laws.Half);
            fieldAim[side] = aim;
            Qi[side] -= Laws.FieldCost;
            FieldStart[side] = Tick + (int)(Laws.FieldForm / Dt + .5f);
            FieldEnd[side] = FieldStart[side] + (int)(Laws.FieldLife / Dt + .5f);
            FieldReadyAt[side] = Tick + (int)(Laws.FieldGap / Dt + .5f);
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
                    if (home.LengthSquared() > Laws.FieldRadius * Laws.FieldRadius) continue;
                    V answer = fields[side][i].Step(new View
                    {
                        Home = home, Vel = b.Velocity, Aim = fieldAim[side], Vein = Laws.Vein - b.P,
                        Time = (Tick - FieldStart[side]) * Dt, Qi = FieldLeft[side] / Laws.FieldBudget,
                    });
                    fieldPush[side, i] = Cap(answer, i < 2 ? Laws.FieldPilotPush : Laws.FieldForce) * Dt;
                    if (i >= 2) price += 2 * fieldPush[side, i].Length() + Work(b, fieldPush[side, i]);
                }
                if (price < FieldLeft[side]) { FieldLeft[side] -= price; continue; }
                // Work grows faster than the push, so this share is always covered by what is left.
                float share = price > 0 ? FieldLeft[side] / price : 1;
                for (int i = 2; i < B.Length; i++) fieldPush[side, i] *= share;
                FieldLeft[side] = 0;
            }
            for (int side = 0; side < 2; side++)
            {
                if (!FieldOpen(side)) continue;
                for (int i = 0; i < B.Length; i++)
                    if (B[i] != null && fieldPush[side, i] != V.Zero)
                        B[i].Velocity = i < 2 ? Cap(B[i].Velocity + fieldPush[side, i], Laws.PilotSpeed)
                            : Cap(B[i].Velocity + fieldPush[side, i] / B[i].Mass, Laws.CarrierSpeed);
                if (FieldLeft[side] <= 0) FieldEnd[side] = Tick + 1;
            }
        }

        /// <summary>Pushes everything in range outwards, the caster's own things included.</summary>
        void Burst(int k)
        {
            V center = B[k].P;
            B[k] = null;
            request[k] = V.Zero;
            Tell(EventKind.Burst, k & 1, k, 0, center, V.Zero, Laws.BurstSpeed);
            for (int i = 0; i < B.Length; i++)
            {
                Body b = B[i];
                if (b == null) continue;
                V away = FromAxis(b.P - center, b.HalfHeight);
                float distance = away.Length();
                float strength = 1 - Math.Max(0, distance - b.Radius) / Laws.BurstRange;
                if (strength <= 0) continue;
                V direction = distance < 1e-4f ? V.UnitY : away / distance;
                b.Velocity = Cap(b.Velocity + direction * (Laws.BurstSpeed * strength), i < 2 ? Laws.PilotSpeed : Laws.CarrierSpeed);
                if (i >= 2) continue;
                float damage = Laws.BurstDamage * strength;
                Hurt(i, k & 1, damage);
                Report(i, k, center + direction * Math.Max(0, distance - b.Radius), -direction, 0, damage);
            }
        }

        /// <summary>All conditions are read before any push lands, so neither side acts first.</summary>
        void UseCharms(InputFrame a, InputFrame b)
        {
            bool see = (B[0].P - B[1].P).LengthSquared() <= Laws.SightRange * Laws.SightRange;
            foreach (Charm c in charms)
            {
                c.Pending = false;
                if (B[c.Target] == null) { c.Mind.Reset(); continue; }
                V push = c.Mind.Step(Look(c.Side, c.Target, c.Side == 0 ? a : b, see, Echo[c.Side]));
                c.Push = Cap(push, c.Target < 2 ? Laws.TalismanPilotPush : Laws.TalismanCarrierPush);
                c.Pending = c.Mind.Fired && c.Uses > 0 && Tick >= c.ReadyAt && push != V.Zero;
            }
            foreach (Charm c in charms)
            {
                if (!c.Pending) continue;
                Body body = B[c.Target];
                body.Velocity = Cap(body.Velocity + c.Push, c.Target < 2 ? Laws.PilotSpeed : Laws.CarrierSpeed);
                c.Uses--;
                c.ReadyAt = Tick + (int)(Laws.TalismanGap / Dt + .5f);
                Tell(EventKind.Talisman, c.Side, c.Target, c.Index, body.P, Direction(c.Push), c.Push.Length());
            }
        }

        void Tell(EventKind kind, int side, int body, int index, V point, V direction, float strength)
        {
            if (EventCount == Events.Length) return;
            Events[EventCount++] = new WorldEvent { Kind = kind, Side = side, Body = body, Index = index, Point = point, Direction = direction, Strength = strength };
        }

        void Hurt(int pilot, int source, float damage)
        {
            if (damage <= 0) return;
            if (pilot == source) SelfDamage[pilot] += Math.Min(damage, HP[pilot]);
            HP[pilot] = Math.Max(0, HP[pilot] - damage);
            Hits[pilot]++;
        }

        // Force and qi --------------------------------------------------------------------

        static V Cap(V v, float c) { return v.LengthSquared() > c * c ? V.Normalize(v) * c : v; }

        static float Work(Body b, V j)
        {
            return Math.Max(0, V.Dot(b.Velocity, j) + j.LengthSquared() / (2 * b.Mass));
        }

        /// <summary>Qi needed to give every weapon its impulse, scaled by s, including the pilot's recoil.</summary>
        float Price(int side, float s)
        {
            float length = 0;
            V recoil = V.Zero;
            for (int k = side + 2; k < B.Length; k += 2)
            {
                if (B[k] == null) continue;
                V j = impulse[k] * s;
                length += j.Length();
                recoil -= j;
            }
            // Summed in the 0.1c order. Another order rounds differently and changes recorded matches.
            float price = 2 * length;
            for (int k = side + 2; k < B.Length; k += 2)
                if (B[k] != null) price += Work(B[k], impulse[k] * s);
            return price + Work(B[side], recoil);
        }

        /// <summary>What is left of a push on a weapon that is too heavy and too fast to be steered freely.</summary>
        V Steer(Body b, V j)
        {
            if (Laws.SteerMost <= 0 || b == null || b.Material == null || b.Mass < Laws.HeavyMass) return j;
            float speed = b.Velocity.Length();
            if (speed <= Laws.SteerFrom) return j;
            V ahead = b.Velocity / speed, along = ahead * V.Dot(j, ahead);
            return along + Cap(j - along, Laws.SteerMost * b.Mass * Dt);
        }

        void Act(int side, InputFrame frame)
        {
            float wanted = 0;
            for (int k = side + 2; k < B.Length; k += 2) wanted += request[k].Length();
            float share = Laws.Force / Math.Max(Laws.Force, wanted);
            for (int k = side + 2; k < B.Length; k += 2) impulse[k] = Steer(B[k], request[k] * (Dt * share));

            float flow = Laws.QiRate * Dt;
            float budget = Math.Min(Qi[side], flow);
            float s = 1;
            if (Price(side, 1) > budget)
            {
                float hi = 1;
                s = 0;
                for (int z = 0; z < 12; z++)
                {
                    float mid = (hi + s) * .5f;
                    if (Price(side, mid) <= budget) s = mid; else hi = mid;
                }
            }
            LastScale[side] = s * share;
            bool drained = s < 1 && Qi[side] <= flow;   // drop the last unusable remainder
            Qi[side] = drained ? 0 : Math.Max(0, Qi[side] - Price(side, s));
            Qi[side] = Math.Min(Laws.Qi, Qi[side] + Laws.QiRegen * Dt);

            V total = V.Zero;
            for (int k = side + 2; k < B.Length; k += 2)
            {
                if (B[k] == null) continue;
                V j = impulse[k] * s;
                total += j;
                B[k].Velocity = Cap(B[k].Velocity + j / B[k].Mass, Laws.CarrierSpeed);
            }
            Body me = B[side];
            // A body technique replaces the stick. Recoil and limits still apply.
            MoveCommand[side] = Cap(minds[side] == null ? frame.Move : request[side], 1);
            V velocity = me.Velocity - total / me.Mass + MoveCommand[side] * (Laws.PilotAcceleration * Dt);
            if (Laws.PilotDrag > 0) velocity -= me.Velocity * (Laws.PilotDrag * Dt);
            me.Velocity = Cap(velocity, Laws.PilotSpeed);
        }

        // Motion and contact ---------------------------------------------------------------

        /// <summary>
        /// Time until a point at p moving with v touches the sphere of radius r at the origin.
        /// </summary>
        public static float Contact(V p, V v, float r)
        {
            float u = V.Dot(p, v), w = V.Dot(v, v), c = p.LengthSquared() - r * r;
            if (u >= 0 || w < 1e-10f) return float.PositiveInfinity;
            if (c <= 0) return 0;
            float d = u * u - w * c;
            return d < 0 ? float.PositiveInfinity : c / (-u + (float)Math.Sqrt(d));
        }

        /// <summary>The same for an upright capsule whose straight part reaches h above and below the origin.</summary>
        public static float Contact(V p, V v, float r, float h)
        {
            if (h <= 0) return Contact(p, v, r);
            float side = Contact(new V(p.X, 0, p.Z), new V(v.X, 0, v.Z), r);
            if (Math.Abs(p.Y + v.Y * side) <= h) return side;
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
        static float PillarHalf(Pillar c) { return Math.Max(0, c.Height * .5f - c.Radius); }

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
                    V rel = a.P - Laws.Center;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        V n = axis == 0 ? V.UnitX : axis == 1 ? V.UnitY : V.UnitZ;
                        float v = V.Dot(a.Velocity, n);
                        if (Math.Abs(v) < 1e-6f) continue;
                        float room = V.Dot(Laws.Half, n) - a.Radius - (axis == 1 ? a.HalfHeight : 0);
                        if (v < 0) n = -n;
                        float t = Math.Max(0, (room - V.Dot(rel, n)) / Math.Abs(v));
                        if (t < first) { first = t; x = i; y = -1; pillar = -1; wall = n; }
                    }
                    for (int c = 0; c < Laws.Pillars.Length; c++)
                    {
                        Pillar column = Laws.Pillars[c];
                        V gap = a.P - PillarCenter(column);
                        float reach = a.HalfHeight + PillarHalf(column);
                        // A pilot sliding along a pillar keeps a rounding error of inward speed. Taking it for
                        // a new contact would use up every iteration and freeze the whole step.
                        V outward = FromAxis(gap, reach);
                        if (V.Dot(outward, a.Velocity) > -1e-4f * outward.Length()) continue;
                        float t = Contact(gap, a.Velocity, a.Radius + column.Radius, reach);
                        if (t < first) { first = t; x = i; y = -1; pillar = c; }
                    }
                }
                foreach (Body b in B) if (b != null) b.P += b.Velocity * first;
                left -= first;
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
                        if (away.LengthSquared() < 1e-10f) { SaturatedTicks++; return; }
                        wall = -V.Normalize(away);
                    }
                    if (Touched(x, -1, pillar, wall) > 2 && iteration >= FreeContacts) { if (!jammed) JammedTicks++; jammed = true; Settle(); }
                    else HitStatic(x, wall);
                }
                else
                {
                    V d = FromAxis(B[y].P - B[x].P, B[x].HalfHeight + B[y].HalfHeight);
                    if (d.LengthSquared() < 1e-10f) { SaturatedTicks++; return; }
                    V normal = V.Normalize(d);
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
                if (y < 0 && pillar < 0 && V.Dot(touches[i].Normal, normal) < .5f) continue;    // another wall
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
                    float closing = V.Dot(t.Normal, b == null ? a.Velocity : a.Velocity - b.Velocity) + part;
                    float ease = 1 / a.Mass + (b == null ? 0 : 1 / b.Mass);
                    float push = Math.Max(0, t.Push + closing / ease);
                    float change = push - t.Push;
                    touches[i].Push = push;
                    a.Velocity -= t.Normal * (change / a.Mass);
                    if (b != null) b.Velocity += t.Normal * (change / b.Mass);
                    worst = Math.Max(worst, Math.Abs(change) * ease);
                }
                if (worst < 1e-4f) break;
            }
            for (int i = 0; i < B.Length; i++)
                if (B[i] != null) B[i].Velocity = Cap(B[i].Velocity, i < 2 ? Laws.PilotSpeed : Laws.CarrierSpeed);
        }

        void HitStatic(int x, V wall)
        {
            Body p = B[x];
            float speed = V.Dot(wall, p.Velocity);
            p.Velocity -= (x < 2 ? Laws.PilotWallBounce : Laws.WallBounce) * speed * wall;
            Report(x, -1, p.P + wall * p.Radius, -wall, speed, 0);
        }

        void HitBody(int x, int y, V normal)
        {
            Body p = B[x], q = B[y];
            float closing = V.Dot(normal, p.Velocity - q.Velocity);
            float mu = p.Mass * q.Mass / (p.Mass + q.Mass);
            if (x >= 2 && (x & 1) != (y & 1)) CrossContacts++;
            float damage = 0;
            if (x < 2 && y >= 2)
            {
                damage = Math.Max(0, .5f * mu * closing * closing - Laws.DamageThreshold) * Laws.DamageScale;
                Hurt(x, y & 1, damage);
            }
            V push = normal * (Laws.HitBounce * closing * mu);
            p.Velocity = Cap(p.Velocity - push / p.Mass, x < 2 ? Laws.PilotSpeed : Laws.CarrierSpeed);
            q.Velocity = Cap(q.Velocity + push / q.Mass, y < 2 ? Laws.PilotSpeed : Laws.CarrierSpeed);
            Report(x, y, q.P - normal * q.Radius, normal, closing, damage);
        }

        void Report(int body, int other, V point, V normal, float speed, float damage)
        {
            if (ImpactCount == Impacts.Length) return;
            Impacts[ImpactCount++] = new Impact { Body = body, Other = other, Point = point, Normal = normal, Speed = speed, Damage = damage };
        }
    }
}
