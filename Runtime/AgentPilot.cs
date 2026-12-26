using V = System.Numerics.Vector3;

namespace Mindsea
{
    /// <summary>
    /// The keys an agent presses during a battle. It faces the opponent, holds the main key and casts
    /// while it has qi to spare. All finer judgement lives in the techniques.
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
            int since = -1;

            public bool Press(bool reason, int tick)
            {
                if (!reason) since = -1;
                else if (since < 0 || since > tick) since = tick;
                return reason && tick - since >= (int)(Delay / Arena.Dt + .5f);
            }
        }

        /// <param name="hold">Share of the time the main key is down, in two-second cycles. Lower is an easier opponent.</param>
        /// <param name="reaction">Delays the spell key. Null casts in the very step it becomes possible.</param>
        public static InputFrame Read(Arena w, int side, float hold = 1, Reaction reaction = null)
        {
            V foe = w.B[1 - side].P - w.B[side].P;
            bool cast = WantsSpell(w, side, foe) || WantsField(w, side, foe);
            return new InputFrame
            {
                Aim = foe.LengthSquared() < 1e-8f ? V.UnitZ : V.Normalize(foe),
                Held = (w.Tick + 37 * side) % 120 < hold * 120,
                Cast = reaction == null ? cast : reaction.Press(cast, w.Tick),
            };
        }

        static bool WantsSpell(Arena w, int side, V foe)
        {
            int spell = w.SpellIndex(side);
            return spell >= 0 && w.B[spell] == null && w.Tick >= w.SpellReadyAt[side] && w.Qi[side] >= w.Laws.SpellCost + SpareQi * w.Laws.Qi
                && foe.LengthSquared() <= w.Laws.SightRange * w.Laws.SightRange;
        }

        /// <summary>A field around the agent goes up when something comes at it. A field further out goes up whenever the opponent is in reach.</summary>
        static bool WantsField(Arena w, int side, V foe)
        {
            if (!w.HasField(side) || w.Tick < w.FieldReadyAt[side] || w.Qi[side] < w.Laws.FieldCost) return false;
            if (!w.FieldOnSelf(side)) return foe.LengthSquared() <= w.Laws.FieldFar * w.Laws.FieldFar;
            for (int k = 3 - side; k < w.B.Length; k += 2)
            {
                if (w.B[k] == null) continue;
                V way = w.B[side].P - w.B[k].P;
                float far = way.Length();
                if (far < DangerRange && V.Dot(w.B[k].Velocity - w.B[side].Velocity, way) > DangerSpeed * far) return true;
            }
            return false;
        }
    }
}
