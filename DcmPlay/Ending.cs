using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DcmPlay
{
    // Notices that a song's clock has run and now stands still
    public sealed class Standstill
    {
        float last = -1, still;
        bool ran;

        public bool Moving { get { return still == 0; } }

        public void Reset() { last = -1; still = 0; ran = false; }

        // Tells once more if the clock does not go on
        public void Again() { still = 0; }

        // Long frames count as a tenth of a second, so that one hitch is not taken for the end
        public bool Step(float time, float passed)
        {
            if (time != last)
            {
                if (last >= 0 && time > last)
                    ran = true;
                last = time;
                still = 0;
                return false;
            }
            still += Math.Min(passed, 0.1f);
            return ran && still >= 1;
        }
    }

    // DCM darkens the last seconds of a song (fadeOutTime in its Setting.xml) while the maids still dance. That is left out here;
    // the short black screen while the next song is loaded stays.
    // DCM can also hang at the end, or leave the screen black, which takes the mouse away too:
    // - It ends a song when it sees the clock in the last half second. A hitch there and the music is over, its clock is back
    //   at the start, and the song never ends.
    // - Black asked for by a dance's own file stays after going back or pausing.
    // Only a black screen made by DCM is touched here, never the game's own.
    public static partial class Dcm
    {
        const float PrepareAtMost = 20;
        static readonly Standstill clock = new Standstill();
        static FieldInfo look, fadeOut;
        static bool over, mine, told;
        static float dark, preparing;
        static int level;

        static void InstallEnding(Harmony harmony, Type camera)
        {
            look = Field("myGui");
            fadeOut = look.FieldType.GetField("fadeOutTime", All);
            if (fadeOut == null)
                throw new MissingFieldException(look.FieldType.FullName, "fadeOutTime");
            harmony.Patch(time, postfix: new HarmonyMethod(typeof(Dcm), "AfterTime"));
            harmony.Patch(Method(camera, "Fade", typeof(float), typeof(bool)), prefix: new HarmonyMethod(typeof(Dcm), "BeforeFade"));
            harmony.Patch(Method(camera, "Fade", typeof(float), typeof(bool), typeof(Color)), prefix: new HarmonyMethod(typeof(Dcm), "NoteFade"));
        }

        // Lets DCM end, repeat or go on to the next song in its own way
        static void AfterTime(ref float __result) { if (over) __result = Math.Max(__result, End + 0.01f); }

        // DCM only takes time for black at the end of a song. While it loads one, black comes at once.
        static bool BeforeFade(float __0, bool __1) { return __1 || __0 <= 0; }

        static void NoteFade(bool __1)
        {
            CameraMain c = Camera;
            if (!__1 && c != null && c.GetFadeState() == CameraMain.FadeState.Non)
            { mine = true; level = UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex; }
        }

        static CameraMain Camera { get { return GameMain.Instance == null ? null : GameMain.Instance.MainCamera; } }

        static void WatchEnd()
        {
            over = false;
            float passed = Math.Min(UnityEngine.Time.unscaledDeltaTime, 0.1f);
            CameraMain c = Camera;
            CameraMain.FadeState state = c == null ? CameraMain.FadeState.Non : c.GetFadeState();
            if (state == CameraMain.FadeState.Non || level != UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex)
                mine = false;
            bool black = mine && state != CameraMain.FadeState.ProcIn;

            bool on = Playing, busy = Busy;
            preparing = on && busy && black ? preparing + passed : 0;
            if (preparing > PrepareAtMost)
            { warn("DCM did not get the maids ready for " + Label + ", stopped."); preparing = 0; Stop(); return; }

            if (!on || busy || Paused)
            { clock.Reset(); told = false; }
            else if (clock.Step(Time, passed))
            {
                if (told)
                { info("DCM does not end songs by itself (its setting), stopped."); clock.Reset(); told = false; Stop(); return; }
                over = told = true;
                clock.Again();
                return;
            }
            else if (clock.Moving)
                told = false;

            bool wrong = black && !busy && (!on || Paused || clock.Moving && Time < End - (float)fadeOut.GetValue(look.GetValue(target)) - 0.2f);
            dark = wrong ? dark + passed : 0;
            if (dark > (on ? 0.25f : 1))
            { dark = 0; c.FadeIn(0.4f); }
        }
    }
}
