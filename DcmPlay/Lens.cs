using System.Collections.Generic;
using UnityEngine;

namespace DcmPlay
{
    // The game's camera, which turns around a point ahead of it
    sealed class Lens
    {
        Vector3 position, rotation, offset, point;
        float distance, angle;

        public static CameraMain Main { get { return GameMain.Instance == null ? null : GameMain.Instance.MainCamera; } }
        public static UltimateOrbitCamera Orbit { get { return Main.GetComponent<UltimateOrbitCamera>(); } }

        // How it stands now
        public Lens()
        {
            UltimateOrbitCamera orbit = Orbit;
            position = orbit.transform.position;
            rotation = orbit.transform.eulerAngles;
            offset = orbit.offsetTarget;
            point = Main.GetTargetPos();
            distance = Main.GetDistance();
            angle = Main.camera.fieldOfView;
        }

        public Vector3 Position { get { return position; } }
        public Vector3 Rotation { get { return rotation; } }

        // Back as it was, for the mouse too
        public void Restore()
        {
            UltimateOrbitCamera orbit = Orbit;
            orbit.SetOffset(offset, false);
            orbit.SetDistance(distance);
            orbit.SetTargetPos(point);
            orbit.transform.position = position;
            orbit.transform.eulerAngles = rotation;
            Main.camera.fieldOfView = angle;
        }

        public void RestoreOffset() { Orbit.SetOffset(offset, false); }

        // Gives the mouse the picture as it is. The point it turns around is put beside the maid: nothing jumps, and she stays in it.
        public static void Release(List<Maid> maids)
        {
            UltimateOrbitCamera orbit = Orbit;
            Transform eye = orbit.transform;
            float away = Mathf.Clamp(Ahead(eye, maids), Mathf.Max(orbit.minDistance, 0.3f), orbit.maxDistance);
            orbit.SetOffset(Vector3.zero, false);
            orbit.SetDistance(away);
            orbit.SetTargetPos(eye.position + eye.forward * away);
        }

        // How far in front of the camera the maid nearest to the middle of the picture is
        static float Ahead(Transform eye, List<Maid> maids)
        {
            float best = float.MaxValue, away = 2;
            foreach (Maid m in maids)
            {
                Vector3 to = m.body0.Pelvis.position - eye.position;
                float depth = Vector3.Dot(to, eye.forward);
                float aside = Vector3.Cross(eye.forward, to).magnitude / Mathf.Max(depth, 0.01f);
                if (depth > 0 && aside < best)
                { best = aside; away = depth; }
            }
            return away;
        }
    }
}
