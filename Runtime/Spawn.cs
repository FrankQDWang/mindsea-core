using V = System.Numerics.Vector3;

namespace Mindsea
{
    public static class Spawn
    {
        /// <summary>Puts both sides on the z axis facing each other, weapons at their right and left hand.</summary>
        public static void Place(Arena w, float distance)
        {
            float stand = (float)(w.Laws.PilotRadius + w.Laws.PilotHalfHeight);
            V floor = new V(w.Laws.Center.X, (float)(w.Laws.Center.Y - w.Laws.Half.Y) + stand, w.Laws.Center.Z);
            for (int side = 0; side < 2; side++)
            {
                float forward = side == 0 ? 1 : -1;
                V pilot = floor - V.UnitZ * (float)((float)(forward * distance) / 2);
                w.B[side].P = pilot;
                for (int k = side + 2; k < w.B.Length; k += 2)
                {
                    if (w.B[k] == null) continue;
                    int slot = k / 2 - 1;
                    float hand = (float)((slot % 2 == 0 ? 1 : -1) * (float)(.9f + (float)(.5f * (slot / 2))));
                    w.B[k].P = pilot + new V(hand * forward, .4f, 0);
                }
            }
        }
    }
}
