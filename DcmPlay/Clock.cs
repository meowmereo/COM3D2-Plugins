using System;

namespace DcmPlay
{
    // The song's time. The music tells it, but only in steps of some hundredths of a second; between them the pictures' own time
    // goes on, so that the movement is even.
    public sealed class Clock
    {
        const float Far = 0.08f;   // seconds apart: a hitch or a jump, not a step
        bool running;
        float begin;

        public float Time { get; private set; }

        public void Set(float time) { Time = begin = time; running = false; }

        // music: what the music says now. passed: since the last picture.
        public void Step(float music, float passed)
        {
            if (!running)
            {
                Time = music;   // it takes a moment until something is heard
                running = music > begin;
                return;
            }
            float guess = Time + passed, off = music - guess;
            Time = Math.Abs(off) > Far ? music : Math.Max(Time, guess + off * 0.1f);
        }
    }
}
