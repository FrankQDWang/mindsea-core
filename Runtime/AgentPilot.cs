using V = System.Numerics.Vector3;

namespace Mindsea
{
    /// <summary>
    /// The keys an agent presses during a battle. It faces the opponent, holds the main key and casts
    /// while it has qi to spare. It feeds a charged spell until it is full, and holds the shield key while something comes at it. All finer judgement lives in the techniques.
    /// </summary>
    public static class AgentPilot
    {
        const float SpareQi = .3f, DangerRange = 10, DangerSpeed = 5;

        /// <summary>
        /// Remembers since when a key was worth pressing, so that an agent presses it as late as a person would.
        /// One for each side; without it an agent reacts at once.
        /// </summary>
        public sealed class Reaction
        {
            /// <summary>Seconds between the moment a person could see the reason and the key going down.</summary>
            public float Delay = .25f;
            readonly int[] since = { -1, -1 };

            /// <param name="key">0 for the spell key, 1 for the shield key.</param>
            public bool Press(bool reason, int tick, int key = 0)
            {
                if (!reason) since[key] = -1;
                else if (since[key] < 0 || since[key] > tick) since[key] = tick;
                return reason && tick - since[key] >= (int)(float)((float)(Delay / Arena.Dt) + .5f);
            }
        }

        /// <param name="hold">Share of the time the main key is down, in two-second cycles. Lower is an easier opponent.</param>
        /// <param name="reaction">Delays the spell and shield keys. Null presses in the very step there is a reason.</param>
        public static InputFrame Read(Arena w, int side, float hold = 1, Reaction reaction = null)
        {
            V foe = w.B[1 - side].P - w.B[side].P;
            bool cast = WantsSpell(w, side, foe) || WantsField(w, side, foe), guard = w.HasShield(side) && Attacked(w, side);
            return new InputFrame
            {
                Aim = Exact.LengthSquared(foe) < 1e-8f ? V.UnitZ : Exact.Normalize(foe),
                Held = (w.Tick + 37 * side) % 120 < (float)(hold * 120),
                Cast = w.Feeding(side) ? w.SpellCharge[side] < 1 : reaction == null ? cast : reaction.Press(cast, w.Tick),
                Shield = reaction == null ? guard : reaction.Press(guard, w.Tick, 1),
            };
        }

        static bool WantsSpell(Arena w, int side, V foe)
        {
            int spell = w.SpellIndex(side);
            return spell >= 0 && w.B[spell] == null && w.Tick >= w.SpellReadyAt[side] && w.Qi[side] >= (float)((float)(w.Laws.SpellCost + (w.Charged(side) ? w.Laws.ChargeCost : 0)) + (float)(SpareQi * w.Laws.Qi))
                && Exact.LengthSquared(foe) <= (float)(w.Laws.SightRange * w.Laws.SightRange);
        }

        /// <summary>A field around the agent goes up when something comes at it. A field further out goes up whenever the opponent is in reach.</summary>
        static bool WantsField(Arena w, int side, V foe)
        {
            if (!w.HasField(side) || w.Tick < w.FieldReadyAt[side] || w.Qi[side] < w.Laws.FieldCost) return false;
            if (!w.FieldOnSelf(side)) return Exact.LengthSquared(foe) <= (float)(w.Laws.FieldFar * w.Laws.FieldFar);
            return Attacked(w, side);
        }

        /// <summary>Whether something of the opponent's is coming at this pilot from close by.</summary>
        static bool Attacked(Arena w, int side)
        {
            for (int k = 3 - side; k < w.B.Length; k += 2)
            {
                if (w.B[k] == null) continue;
                V way = w.B[side].P - w.B[k].P;
                float far = Exact.Length(way);
                if (far < DangerRange && Exact.Dot(w.B[k].Velocity - w.B[side].Velocity, way) > (float)(DangerSpeed * far)) return true;
            }
            return false;
        }
    }
}
