using System;
using UnityEngine;

namespace Wilds
{
    /// <summary>What a survivor's voice does. The order is the priority: a cue never cuts a higher one. Hush fades out what is sounding.</summary>
    public enum VoiceCue : byte { Chop, Tired, Fear, Drink, Fall, Hurt, Hush }

    [Serializable]
    public class VoiceSet { public AudioClip chop, tired, fear, fall, hurt; }

    /// <summary>
    /// The voice of one survivor: a single 3D source at the head that follows the body, one thing at a time. GameAudio adds it to
    /// every survivor (the scene's own one in Solo, each NetworkPlayer in a room) and tells it what to say; it knows nothing of the network.
    /// </summary>
    [DisallowMultipleComponent]
    public class SurvivorVoice : MonoBehaviour
    {
        [Tooltip("Uses the woman's recordings.")] public bool woman;

        AudioSource src;
        VoiceCue now;
        float level, fade;                                         // fade: seconds left of a Hush, 0 = not fading
        const float HushSeconds = 0.6f;

        public bool Speaking => src != null && src.isPlaying;
        public bool Doing(VoiceCue cue) => Speaking && now == cue;

        void Awake()
        {
            var go = new GameObject("Voice"); go.transform.SetParent(transform, false); go.transform.localPosition = Vector3.up * 1.6f;
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.dopplerLevel = 0f; src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 5f; src.maxDistance = 30f;
        }

        /// <summary>Returns false when it stays quiet: no recording, or something more important is sounding. inHead: no distance, for what this device's own survivor does to itself.</summary>
        public bool Say(VoiceCue cue, AudioClip clip, float volume, float gain, bool inHead = false)
        {
            if (cue == VoiceCue.Hush)
            {
                if (!Speaking || fade > 0f) return false;
                fade = HushSeconds; return true;
            }
            if (src == null || clip == null || gain <= 0f || (Speaking && fade <= 0f && (cue < now || (cue == now && cue != VoiceCue.Hurt)))) return false;
            now = cue; level = volume * gain; fade = 0f;
            src.clip = clip; src.volume = level; src.spatialBlend = inHead ? 0f : 1f; src.pitch = UnityEngine.Random.Range(0.97f, 1.03f); src.Play();
            return true;
        }

        void Update()
        {
            if (src == null || fade <= 0f) return;
            fade -= Time.deltaTime;
            if (fade > 0f) src.volume = level * (fade / HushSeconds);
            else { fade = 0f; src.Stop(); }
        }
    }
}
