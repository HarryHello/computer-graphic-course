using UnityEngine;

namespace RollAndStain
{
    public enum SoundCue { Flip, Jump, AirJump, Land, Shift, Fall, Checkpoint, Clear, Shutter }

    [RequireComponent(typeof(AudioSource))]
    public sealed class FeedbackAudio : MonoBehaviour
    {
        [SerializeField] AudioClip[] cues;
        AudioSource speaker;

        void Awake()
        {
            speaker = GetComponent<AudioSource>();
            if (cues == null || cues.Length != System.Enum.GetValues(typeof(SoundCue)).Length)
                throw new System.InvalidOperationException($"{name}: expected one audio clip per SoundCue.");
            for (int i = 0; i < cues.Length; i++)
                if (!cues[i])
                    throw new MissingReferenceException($"{name}: missing clip for {(SoundCue)i}.");
        }

        public void Play(SoundCue cue) => speaker.PlayOneShot(cues[(int)cue]);
    }
}
