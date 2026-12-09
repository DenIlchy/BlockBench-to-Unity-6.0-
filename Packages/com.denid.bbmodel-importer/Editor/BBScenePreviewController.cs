using UnityEditor;
using UnityEngine;

namespace Denid.BBModel
{
    // Drives AnimationMode sampling on a scene GameObject. Wrapped by
    // BBAnimationPreviewWindow; usable directly from tests.
    public class BBScenePreviewController
    {
        public GameObject target;
        public readonly BBAnimationPlayback playback = new BBAnimationPlayback();

        bool started;

        public bool IsSampling => started;
        public bool BlockedByOtherDriver => !started && AnimationMode.InAnimationMode();

        public AnimationClip Clip
        {
            get => playback.clip;
            set => playback.clip = value;
        }

        // Enters AnimationMode on the target. Returns false if another driver
        // already owns AnimationMode (e.g. Unity's Animation window).
        public bool Start(GameObject go, AnimationClip clip)
        {
            Stop();
            target = go;
            playback.clip = clip;
            playback.ResetTime();
            if (go == null || clip == null) return false;
            if (AnimationMode.InAnimationMode()) return false;
            AnimationMode.StartAnimationMode();
            started = AnimationMode.InAnimationMode();
            return started;
        }

        public void SampleNow()
        {
            if (!started || target == null || playback.clip == null) return;
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(target, playback.clip, playback.time);
            AnimationMode.EndSampling();
            SceneView.RepaintAll();
        }

        public void SetTime(float t)
        {
            playback.SetTime(t);
            SampleNow();
        }

        public void Tick(double now)
        {
            if (playback.Tick(now)) SampleNow();
        }

        public void Stop()
        {
            if (started)
            {
                // An empty sampling pass reverts all previously sampled
                // properties (they are no longer being sampled).
                AnimationMode.BeginSampling();
                AnimationMode.EndSampling();
                AnimationMode.StopAnimationMode();
                started = false;
                SceneView.RepaintAll();
            }
        }
    }
}
