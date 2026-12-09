using System;
using UnityEngine;

namespace StringAsASword.Presentation
{
    /// <summary>
    /// The main menu's strings under the mouse, like a fingertip on a guitar. Crossing a string catches it: it is pulled out
    /// right under the mouse and follows it until the pull reaches <see cref="MaxBend"/>, then slips off and rings. A quick sweep
    /// plucks every string it crosses in travel order (a strum). Going back the way it came, or leaving the strings, lets a caught
    /// string go with whatever bend it has. Plain logic in the strings picture's uv (MainMenu_Strings.png, x right, y up),
    /// so it can be tested without a screen; <see cref="MenuStrings"/> feeds it the mouse and draws the result.
    /// </summary>
    public sealed class MenuStringPlucker
    {
        public const int Count = 6;
        /// <summary>uv.x of each string at the bottom edge of MainMenu_Strings.png (3840x2160), thickest first.</summary>
        public static readonly float[] Bottom = { 805.8f / 3840, 856.1f / 3840, 903.2f / 3840, 948.7f / 3840, 998.2f / 3840, 1044.9f / 3840 };
        /// <summary>How far right the strings lean per uv.y: they meet the top edge 382.6 px right of where they leave the bottom.</summary>
        public const float Lean = 382.6f / 3840;
        /// <summary>1920x1080 pixels across the art per uv.</summary>
        public const float ReferenceWidth = 1920;
        /// <summary>The largest pull allowed, in 1920x1080 pixels: beyond it a string would cross into its neighbour's room.</summary>
        public const float BendLimit = 12;

        public struct StringState
        {
            /// <summary>Caught by the mouse, and on which side of its rest line it is being pulled (+1 = right).</summary>
            public bool Hooked; public int Side;
            /// <summary>While caught: the pull in 1920x1080 pixels (+ = right) and the uv.y where the mouse holds it.</summary>
            public float Bend, BendAt;
            /// <summary>The last time it was let go: seconds since, the uv.y where, and the pull it was let go from (pixels).</summary>
            public float Age, At, Amplitude;
            // Transverse speed (reference px/s) and seconds from the first release in this step.
            public float PickSpeed, StrumDelay;
            // Bottom to top: bridge, middle, neck. Each pair has a light and a hard attack.
            public int Tone => (At < 1f / 3 ? 0 : At < 2f / 3 ? 2 : 4) + (PickSpeed >= 850 ? 1 : 0);
        }
        private readonly StringState[] strings = new StringState[Count];
        public StringState this[int index] => strings[index];
        /// <summary>A string was let go: its index (0 = thickest) and how hard, 0..1 of a full pull.</summary>
        public event Action<int, float> Plucked;
        /// <summary>How far, in 1920x1080 pixels, the mouse pulls a string before it slips off (ArtSet.mainMenuPluckBend).</summary>
        public float MaxBend = 8;

        public MenuStringPlucker()
        {
            for (int i = 0; i < Count; i++) strings[i].Age = 1000;
        }
        /// <summary>uv.x of a string at rest at height <paramref name="y"/>.</summary>
        public static float RestX(int index, float y) => Bottom[index] + Lean * y;
        // 1920x1080 pixels from the string's rest line to the point, + to the right.
        private static float Distance(int index, Vector2 point) => (point.x - RestX(index, point.y)) * ReferenceWidth;

        /// <summary>
        /// The mouse moved from <paramref name="from"/> to <paramref name="to"/> (strings uv) over <paramref name="deltaTime"/>
        /// seconds. With <paramref name="active"/> false (settings open, leaving the menu) nothing is caught and a caught string goes.
        /// </summary>
        public void Step(Vector2 from, Vector2 to, bool active, float deltaTime)
        {
            float max = Mathf.Clamp(MaxBend, .5f, BendLimit);
            bool onStrings = active && to.y >= 0 && to.y <= 1, cameFromStrings = active && from.y >= 0 && from.y <= 1;
            // Ignore motion parallel to the strings and visit them in the direction of the sweep.
            float travel = Distance(0, to) - Distance(0, from);
            float speed = Mathf.Abs(travel) / Mathf.Max(.001f, deltaTime);
            int first = -1;
            for (int n = 0; n < Count; n++)
            {
                int i = travel < 0 ? Count - 1 - n : n;
                ref var s = ref strings[i];
                s.Age += deltaTime;
                float now = Distance(i, to), before = Distance(i, from);
                int side = now > 0 ? 1 : now < 0 ? -1 : 0;
                if (s.Hooked)
                {
                    if (!onStrings || side == -s.Side) Release(i, ref s, max, speed, ref first); // and it may be caught again below, from this side
                    else
                    {
                        s.BendAt = to.y;
                        if (Mathf.Abs(now) >= max) { s.Bend = s.Side * max; Release(i, ref s, max, speed, ref first); }
                        else s.Bend = now;
                        continue;
                    }
                }
                if (!onStrings || !cameFromStrings || before * now >= 0) continue;
                // Crossed this frame: caught where the mouse's path met the string.
                s.Hooked = true; s.Side = side;
                if (Mathf.Abs(now) >= max)
                {
                    // Swept straight through: plucked at once, at the crossing.
                    s.BendAt = Mathf.Lerp(from.y, to.y, before / (before - now));
                    s.Bend = side * max;
                    Release(i, ref s, max, speed, ref first);
                }
                else { s.Bend = now; s.BendAt = to.y; }
            }
        }

        private void Release(int index, ref StringState s, float max, float speed, ref int first)
        {
            s.Hooked = false;
            s.Age = 0; s.At = s.BendAt; s.Amplitude = s.Bend;
            s.Bend = 0;
            if (first < 0) first = index;
            s.PickSpeed = speed;
            float distance = Mathf.Abs(Bottom[index] - Bottom[first]) * ReferenceWidth;
            int gaps = Mathf.Abs(index - first);
            s.StrumDelay = Mathf.Clamp(distance / Mathf.Max(1, speed), .004f * gaps, .014f * gaps);
            Plucked?.Invoke(index, Mathf.Clamp01(Mathf.Abs(s.Amplitude) / max));
        }
    }
}
