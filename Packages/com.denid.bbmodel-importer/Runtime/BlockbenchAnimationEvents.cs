using System;
using UnityEngine;
using UnityEngine.Events;

namespace Denid.BBModel
{
    // Receives AnimationEvents generated from Blockbench "effects" keyframes
    // (sound / particle / timeline channels). Hook the UnityEvents in the
    // inspector or subscribe to the static C# events from code.
    public class BlockbenchAnimationEvents : MonoBehaviour
    {
        public UnityEvent<string> onSound = new UnityEvent<string>();
        public UnityEvent<string> onParticle = new UnityEvent<string>();
        public UnityEvent<string> onTimeline = new UnityEvent<string>();

        // (gameObject, parameter)
        public static event Action<GameObject, string> Sound;
        public static event Action<GameObject, string> Particle;
        public static event Action<GameObject, string> Timeline;

        public void OnBlockbenchSound(string effect)
        {
            onSound.Invoke(effect);
            Sound?.Invoke(gameObject, effect);
        }

        public void OnBlockbenchParticle(string effect)
        {
            onParticle.Invoke(effect);
            Particle?.Invoke(gameObject, effect);
        }

        public void OnBlockbenchTimeline(string script)
        {
            onTimeline.Invoke(script);
            Timeline?.Invoke(gameObject, script);
        }
    }
}
