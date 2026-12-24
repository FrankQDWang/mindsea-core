using V = System.Numerics.Vector3;

namespace Mindsea
{
    /// <summary>
    /// The keys an agent presses during a battle. It faces the opponent, holds the main key and casts
    /// while it has qi to spare. All finer judgement lives in the techniques.
    /// </summary>
    public static class AgentPilot
    {
        const float SpareQi = .3f;

        /// <param name="hold">Share of the time the main key is down, in two-second cycles. Lower is an easier opponent.</param>
        public static InputFrame Read(Arena w, int side, float hold = 1)
        {
            V foe = w.B[1 - side].P - w.B[side].P;
            int spell = w.SpellIndex(side);
            return new InputFrame
            {
                Aim = foe.LengthSquared() < 1e-8f ? V.UnitZ : V.Normalize(foe),
                Held = (w.Tick + 37 * side) % 120 < hold * 120,
                Cast = spell >= 0 && w.B[spell] == null && w.Tick >= w.SpellReadyAt[side] && w.Qi[side] >= w.Laws.SpellCost + SpareQi * w.Laws.Qi
                    && foe.LengthSquared() <= w.Laws.SightRange * w.Laws.SightRange,
            };
        }
    }
}
