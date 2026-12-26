using System;
using System.Collections.Generic;
using UnityEngine;

namespace YellowBotMenu
{
    /// <summary>
    /// Smooth Catmull-Rom spline desktop camera controller for recording showcases &amp; thumbnails
    /// without disturbing the player's VR headset view.
    /// </summary>
    public sealed class CinematicCameraController : IDisposable
    {
        public static readonly string[] SpeedLabels = { "Slow (4.0s/seg)", "Medium (2.5s/seg)", "Fast (1.4s/seg)" };
        public static readonly float[] SpeedSeconds = { 4.0f, 2.5f, 1.4f };

        private struct Keyframe
        {
            public Vector3 Pos;
            public Quaternion Rot;
        }

        private readonly List<Keyframe> keyframes = new List<Keyframe>(8);
        private GameObject camObj;
        private Camera cam;
        private float elapsed;

        public int KeyframeCount => keyframes.Count;
        public bool IsPlaying { get; private set; }
        public bool Loop { get; set; } = true;
        public int SpeedIndex { get; set; } = 1;

        public string StatusLabel => IsPlaying
            ? $"Playing ({keyframes.Count} kf · {SpeedLabels[Mathf.Clamp(SpeedIndex, 0, SpeedLabels.Length - 1)]})"
            : $"{keyframes.Count}/8 keyframes";

        public bool AddKeyframe()
        {
            if (keyframes.Count >= 8) return false;
            Transform src = (GorillaTagger.Instance != null && GorillaTagger.Instance.headCollider != null)
                ? GorillaTagger.Instance.headCollider.transform
                : (Camera.main != null ? Camera.main.transform : null);
            if (src == null) return false;
            keyframes.Add(new Keyframe { Pos = src.position, Rot = src.rotation });
            return true;
        }

        public void ClearKeyframes()
        {
            StopPlayback();
            keyframes.Clear();
        }

        public void TogglePlayback()
        {
            if (IsPlaying) StopPlayback();
            else StartPlayback();
        }

        public bool StartPlayback()
        {
            if (keyframes.Count < 2) return false;
            if (camObj == null)
            {
                camObj = new GameObject("YellowBotMenu_CinematicCam");
                UnityEngine.Object.DontDestroyOnLoad(camObj);
                cam = camObj.AddComponent<Camera>();
                cam.depth = 20f;
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                cam.fieldOfView = 70f;
                cam.nearClipPlane = 0.08f;
                cam.farClipPlane = 240f;
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            elapsed = 0f;
            IsPlaying = true;
            cam.enabled = true;
            return true;
        }

        public void StopPlayback()
        {
            IsPlaying = false;
            if (cam != null) cam.enabled = false;
        }

        public void Tick()
        {
            if (!IsPlaying || cam == null || keyframes.Count < 2) return;
            float segDur = SpeedSeconds[Mathf.Clamp(SpeedIndex, 0, SpeedSeconds.Length - 1)];
            int segCount = Loop ? keyframes.Count : keyframes.Count - 1;
            float totalDur = segDur * segCount;
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (elapsed >= totalDur)
            {
                if (Loop) elapsed = Mathf.Repeat(elapsed, totalDur);
                else
                {
                    StopPlayback();
                    return;
                }
            }

            float f = elapsed / segDur;
            int idx = Mathf.FloorToInt(f) % segCount;
            float t = f - Mathf.Floor(f);

            int n = keyframes.Count;
            int i0 = Loop ? (idx - 1 + n) % n : Mathf.Max(0, idx - 1);
            int i1 = idx % n;
            int i2 = Loop ? (idx + 1) % n : Mathf.Min(n - 1, idx + 1);
            int i3 = Loop ? (idx + 2) % n : Mathf.Min(n - 1, idx + 2);

            camObj.transform.position = EvaluateCatmullRom(keyframes[i0].Pos, keyframes[i1].Pos, keyframes[i2].Pos, keyframes[i3].Pos, t);
            camObj.transform.rotation = Quaternion.Slerp(keyframes[i1].Rot, keyframes[i2].Rot, t * t * (3f - 2f * t));
        }

        private static Vector3 EvaluateCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        public void Dispose()
        {
            StopPlayback();
            if (camObj != null)
            {
                UnityEngine.Object.Destroy(camObj);
                camObj = null;
                cam = null;
            }
        }
    }
}
