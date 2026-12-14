using UnityEngine;

namespace RollAndStain
{
    // Timings are in seconds so the detached drops follow a parabola in real time.
    internal static class GelMelt
    {
        internal const float Duration = .78f;
        const float Turn = 2f * Mathf.PI;

        internal static void Draw(GelSurface gel, float time, bool ball, float phase)
        {
            gel.Clear();
            float remaining = 1f - Mathf.Clamp01(time / .17f);
            float collapse = 1f - remaining * remaining;
            float spread = Ease(.01f, .32f, time);
            float recoil = Ease(.11f, .21f, time) * (1f - Ease(.21f, .41f, time));
            float radius = Mathf.Lerp(ball ? .46f : .5f, .66f, collapse) + .09f * spread;
            float height = Mathf.Lerp(ball ? .48f : .51f, .105f, collapse) + .096f * recoil;
            float box = ball ? 0f : 1f - Ease(0f, .14f, time);
            gel.Add(Vector3.up * (height * Mathf.Lerp(1f, .27f, collapse)),
                new Vector3(radius, height, radius), 1f - Ease(.31f, .66f, time), box);

            // Vary the tongue lengths and release times around the rim. A fixed
            // phase per impact keeps the silhouette coherent from frame to frame.
            for (int i = 0; i < 9; i++)
            {
                float size = Mathf.Repeat(i * .618034f + phase, 1f);
                float reach = Mathf.Repeat(i * .414214f + phase, 1f);
                float angle = (phase + i / 9f) * Turn + (size - .5f) * .53f;
                Vector3 direction = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float advance = Ease(.01f, .18f + .10f * size, time);
                float tongue = .38f + advance * (.16f + .42f * reach);
                float width = .19f + .13f * size;
                gel.Add(direction * tongue + Vector3.up * .04f,
                    new Vector3(width, .075f + .047f * size, width),
                    Ease(.015f, .11f, time) * (1f - Ease(.39f + size * .19f, .74f, time)));

                float launch = .035f + .045f * reach;
                float flight = .24f + .28f * size;
                float airTime = Mathf.Clamp(time - launch, 0f, flight);
                float rise = .5f * 26f * airTime * (flight - airTime);
                float landing = Ease(launch + flight - .03f, launch + flight + .055f, time);
                float bead = (.061f + .078f * reach) * (1f + landing * .44f);
                float range = Mathf.Lerp(.46f, .94f + .6f * reach, airTime / flight);
                Vector3 drop = direction * range + Vector3.up * (rise + .11f - .075f * landing);
                gel.Add(drop, new Vector3(bead, bead * (1.15f - .76f * landing), bead),
                    Ease(launch, launch + .045f, time) * (1f - Ease(launch + flight + .03f, .57f + size * .21f, time)));

                // A few taller jets pull a thinning neck out of the rim before
                // pinching off. Lower drops merge straight back into the pool.
                if (size > .46f && airTime > 0f && airTime < .14f)
                {
                    float pinch = Ease(.035f, .14f, airTime);
                    float neck = Mathf.Lerp(.135f, .04f, pinch);
                    gel.Add(direction * Mathf.Lerp(tongue, range, .68f) + Vector3.up * (.11f + .44f * rise),
                        new Vector3(neck, .07f + .5f * rise, neck), 1f - pinch);
                }
            }

            // Let holes open from different points inside the pool, leaving
            // curved, separately shrinking islands instead of fading the tint.
            for (int i = 0; i < 8; i++)
            {
                float delay = Mathf.Repeat(phase + i * .381966f, 1f);
                float growth = Ease(.16f + delay * .20f, .62f, time);
                float angle = i * 2.4f + phase * Turn;
                Vector3 hole = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (.11f + i * .085f);
                float width = .085f + .27f * growth;
                gel.Add(hole, new Vector3(width, .32f, width), -1.55f * growth);
            }
        }

        static float Ease(float from, float to, float time) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, time));
    }
}
