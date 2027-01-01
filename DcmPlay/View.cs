using System;
using System.Reflection;
using UnityEngine;

namespace DcmPlay
{
    // The camera while a song is paused. DCM puts it back to the song's place in every frame; its switch "free camera off"
    // lets go of it. That switch is only borrowed: it goes back before the song goes on or ends.
    public static partial class Dcm
    {
        static PropertyInfo released, automatic;
        static FieldInfo cameras, filmed;
        static MethodInfo place;
        static Lens shot;

        public static bool CameraFree { get; private set; }

        // Paused, and the song holds the camera or did so until it was let go
        public static bool CameraChoice
        {
            get
            {
                if (!Playing || !Paused || Busy || GameMain.Instance.VRMode)
                    return false;
                if (CameraFree)
                    return true;
                bool moves = (bool)filmed.GetValue(target) || (bool)automatic.GetValue(cameras.GetValue(target), null);
                return moves && !(bool)released.GetValue(null, null);
            }
        }

        static void InstallView(Type helper, Type camera)
        {
            released = Property(helper, "IsFreeMotionOff");
            automatic = Property(camera, "IsAutoCamera");
            cameras = Field("cameraMgr");
            filmed = Field("isFreeMotionOn");
            place = Method(camera, "SetMainCameraTransform", typeof(Vector3), typeof(Vector3));
        }

        public static void FreeCamera()
        {
            if (CameraFree || !CameraChoice)
                return;
            shot = new Lens();
            Lens.Release(Dancers());
            released.SetValue(null, true, null);
            CameraFree = true;
        }

        public static void HoldCamera()
        {
            if (!CameraFree)
                return;
            CameraFree = false;
            released.SetValue(null, false, null);
            shot.RestoreOffset();
            if (Playing)
                place.Invoke(cameras.GetValue(target), new object[] { shot.Position, shot.Rotation });
        }

        // DCM's own window can go on or stop as well
        static void WatchView()
        {
            if (CameraFree && (!Playing || !Paused))
                HoldCamera();
        }
    }
}
