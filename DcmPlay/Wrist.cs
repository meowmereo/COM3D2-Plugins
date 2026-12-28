using System;
using HarmonyLib;
using UnityEngine;

namespace DcmPlay
{
    // The game spreads the turn of the hand over the forearm. It reads that turn from where the hand's own Y axis points.
    // With the hand bent at a right angle this axis lies along the forearm and points nowhere, so the forearm jumps by up
    // to half a turn between two frames. Here the turn around the forearm is taken out of the whole rotation instead.
    // With a normal wrist both give the same.
    public static class Wrist
    {
        public static bool On;

        public static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(TBody), "AutoTwist"), postfix: new HarmonyMethod(typeof(Wrist), "Twist"));
        }

        static void Twist(bool ___boAutoTwistWristL, bool ___boAutoTwistWristR,
            Transform ___HandL, Transform ___HandL_MR, Transform ___Foretwist_L, Transform ___Foretwist_L_MR, Transform ___Foretwist1_L, Transform ___Foretwist1_L_MR,
            Transform ___HandR, Transform ___HandR_MR, Transform ___Foretwist_R, Transform ___Foretwist_R_MR, Transform ___Foretwist1_R, Transform ___Foretwist1_R_MR)
        {
            if (!On)
                return;
            if (___boAutoTwistWristL && ___Foretwist_L != null)
                Side(___HandL, ___HandL_MR, ___Foretwist_L, ___Foretwist_L_MR, ___Foretwist1_L, ___Foretwist1_L_MR);
            if (___boAutoTwistWristR && ___Foretwist_R != null)
                Side(___HandR, ___HandR_MR, ___Foretwist_R, ___Foretwist_R_MR, ___Foretwist1_R, ___Foretwist1_R_MR);
        }

        // The rest as the game does it: all of the turn at the wrist, half of it in the middle of the forearm
        static void Side(Transform hand, Transform handRest, Transform end, Transform endRest, Transform middle, Transform middleRest)
        {
            float a = -Turn(handRest.localRotation, hand.localRotation);
            Set(end, endRest, a);
            Set(middle, middleRest, a * 0.5f);
        }

        static void Set(Transform bone, Transform rest, float angle)
        {
            Quaternion r = rest.localRotation;
            bone.localRotation = Quaternion.AngleAxis(angle, r * Vector3.left) * r;
        }

        // Degrees around the forearm (X) from the rest pose, -180 to 180
        public static float Turn(Quaternion rest, Quaternion now)
        {
            Quaternion q = now * new Quaternion(-rest.x, -rest.y, -rest.z, rest.w);
            double a = 2 * Math.Atan2(q.x, q.w) * 180 / Math.PI;
            return (float)(a > 180 ? a - 360 : a < -180 ? a + 360 : a);
        }
    }
}
