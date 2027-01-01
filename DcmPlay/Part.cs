using System;
using System.Collections.Generic;
using UnityEngine;

namespace DcmPlay
{
    // One maid in one song: her dance, her face, and how she was before
    sealed class Part
    {
        const string Tag = "dcmplay_dance";
        // Newer faces have their own eyelids for each shape of the eyes
        static readonly string[] shapes = { "_normal", "_tare", "_tsuri" };
        public readonly Maid Maid;
        readonly float delay;   // seconds, the dance begins later when positive
        readonly Face face;
        readonly Dictionary<string, float> values = new Dictionary<string, float>();
        readonly Vector3 position;
        readonly Quaternion rotation;
        readonly string motion, look;
        readonly bool blinks, eyes, head, avoids;
        AnimationState state;

        public Part(Maid maid, byte[] dance, float delay, Face face, Vector3 at, float turn)
        {
            Maid = maid;
            this.delay = delay;
            this.face = face;
            TBody body = maid.body0;
            position = maid.transform.localPosition;
            rotation = maid.transform.localRotation;
            motion = body.LastAnimeFN;
            look = maid.ActiveFace;
            blinks = maid.boMabataki;
            eyes = body.boEyeToCam;
            head = body.boHeadToCam;
            avoids = body.boEyeSorashi;
            maid.SetPos(at);
            maid.SetRot(new Vector3(0, turn, 0));
            maid.StopKuchipakuPattern();
            body.CrossFade(Tag, dance, false, false, false, 0);
            maid.EyeToCamera(Maid.EyeMoveType.目だけ向ける, 1);   // the head belongs to the dance
            if (face != null)
                maid.boMabataki = false;
            Pose(0);
        }

        // Undressed of her body, sent away or gone
        public bool Lost { get { return Maid == null || !Maid.Visible || Maid.body0 == null || !Maid.body0.isLoadedBody; } }

        // Before the game moves the bones of this picture
        public void Pose(float time)
        {
            Animation all = Maid.body0.GetAnimation();
            if (all == null || all.GetClip(Tag) == null)
                return;   // her body is just being made anew
            state = all[Tag];
            if (!all.IsPlaying(Tag))
                all.Play(Tag);
            state.wrapMode = WrapMode.ClampForever;   // else it ends itself at the last pose
            state.speed = 0;
            state.time = Mathf.Clamp(time - delay, 0, state.length);
        }

        // After the game has made her own expression and before it moves the skin
        public void Express(double frame)
        {
            if (face == null || Lost || Maid.body0.Face == null)
                return;
            TMorph morph = Maid.body0.Face.morph;
            if (morph == null || morph.bodyskin == null)
                return;
            face.At(frame, values);
            bool newer = morph.bodyskin.PartsVersion >= 120;
            string shape = newer ? shapes[Math.Min((int)morph.GetFaceTypeGP01FB(), 2)] : null;
            foreach (KeyValuePair<string, float> v in values)
            {
                string name = v.Key;
                float strength = v.Value;
                if (newer && name.StartsWith("eyeclose"))
                {
                    if (name == "eyeclose3")
                        strength = Mathf.Min(1, strength * 3);   // half closed is a weaker morph there
                    name = (name == "eyeclose" ? "eyeclose1" : name) + shape;
                }
                object at = morph.hash[name];
                if (at != null)
                    morph.SetBlendValues((int)at, strength);
            }
            morph.EyeMabataki = 0;
            morph.FixBlendValues_Face();
        }

        public void End()
        {
            if (Maid == null || Maid.body0 == null || !Maid.body0.isLoadedBody)
                return;
            TBody body = Maid.body0;
            Animation all = body.GetAnimation();
            bool known = !string.IsNullOrEmpty(motion) && motion != Tag && GameUty.FileSystem.IsExistentFile(motion);
            Maid.CrossFade(known ? motion : "maid_stand01.anm", false, true, false, 0);
            AnimationClip dance = all == null ? null : all.GetClip(Tag);
            if (dance != null)
            {
                all.RemoveClip(Tag);
                UnityEngine.Object.Destroy(dance);   // some 20 MB, the game keeps every motion ever played
            }
            Maid.transform.localPosition = position;
            Maid.transform.localRotation = rotation;
            Maid.boMabataki = blinks;
            body.boEyeToCam = eyes;
            body.boHeadToCam = head;
            body.boEyeSorashi = avoids;
            if (face != null)
                Maid.FaceAnime(string.IsNullOrEmpty(look) ? "通常" : look, 0.5f);
        }
    }
}
