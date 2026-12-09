using UnityEngine;

namespace Denid.BBModel
{
    // Shared playback state for the importer preview and the scene-view
    // scrubbing window. Drives a clip time from real elapsed time.
    public class BBAnimationPlayback
    {
        public AnimationClip clip;
        public float time;
        public bool playing;
        public bool loop = true;
        public float speed = 1f;

        double lastNow = -1;

        public float Length => clip != null ? clip.length : 0f;

        // Advance using real elapsed time. Returns true when time changed.
        public bool Tick(double now)
        {
            if (!playing || clip == null) { lastNow = now; return false; }
            if (lastNow < 0) { lastNow = now; return false; }
            float dt = (float)(now - lastNow) * speed;
            lastNow = now;
            if (dt == 0) return false;
            return SetTime(time + dt);
        }

        public bool SetTime(float t)
        {
            float len = Length;
            if (len <= 0) { time = 0; return false; }
            if (loop)
            {
                float wrapped = Mathf.Repeat(t, len);
                bool changed = !Mathf.Approximately(wrapped, time);
                time = wrapped;
                return changed;
            }
            float clamped = Mathf.Clamp(t, 0f, len);
            bool wasPlaying = playing;
            if (t >= len) playing = false;
            bool c = !Mathf.Approximately(clamped, time) || wasPlaying != playing;
            time = clamped;
            return c;
        }

        public void Step(int frames, float fps)
        {
            if (fps <= 0) fps = 60f;
            SetTime(time + frames / fps);
        }

        public void ResetTime()
        {
            playing = false;
            time = 0;
            lastNow = -1;
        }
    }
}
