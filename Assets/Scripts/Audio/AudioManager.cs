using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Central audio playback manager backed by a single AudioLibrary asset.
    /// Any script plays audio by SoundId enum without holding AudioClip references.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Header("Library")]
        [SerializeField] private AudioLibrary library;

        [Header("Channels (Auto-created if left empty)")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioSource ambienceSource;
        [SerializeField] private AudioSource loopSfxSource;
        [SerializeField] private AudioSource transitionSfxSource;

        private SoundId currentAmbienceId = SoundId.None;
        private SoundId currentLoopSfxId = SoundId.None;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsureSources();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void PlaySfx(SoundId id)
        {
            if (library == null || !library.TryGetEntry(id, out SoundEntry entry))
            {
                return;
            }

            AudioClip clip = entry.GetRandomClip();
            if (clip == null)
            {
                return;
            }

            EnsureSources();
            sfxSource.pitch = entry.GetRandomPitch();
            sfxSource.PlayOneShot(clip, entry.volume);
        }

        public void PlayAmbience(SoundId id)
        {
            if (id == SoundId.None)
            {
                StopAmbience();
                return;
            }

            if (library == null || !library.TryGetEntry(id, out SoundEntry entry))
            {
                StopAmbience();
                return;
            }

            AudioClip clip = entry.GetRandomClip();
            if (clip == null)
            {
                StopAmbience();
                return;
            }

            EnsureSources();
            if (currentAmbienceId == id && ambienceSource.clip == clip && ambienceSource.isPlaying)
            {
                return;
            }

            currentAmbienceId = id;
            ambienceSource.clip = clip;
            ambienceSource.volume = entry.volume;
            ambienceSource.pitch = entry.GetRandomPitch();
            ambienceSource.loop = true;
            ambienceSource.Play();
        }

        public void StopAmbience()
        {
            currentAmbienceId = SoundId.None;
            if (ambienceSource != null)
            {
                ambienceSource.Stop();
                ambienceSource.clip = null;
            }
        }

        /// <summary>
        /// Starts or pauses a continuous gameplay loop SFX (e.g., Stage 3 grill sizzle).
        /// </summary>
        public void SetLoopSfx(SoundId id, bool active)
        {
            if (!active || id == SoundId.None)
            {
                if (loopSfxSource != null && loopSfxSource.isPlaying && (id == SoundId.None || currentLoopSfxId == id))
                {
                    loopSfxSource.Pause();
                }

                return;
            }

            if (library == null || !library.TryGetEntry(id, out SoundEntry entry))
            {
                return;
            }

            AudioClip clip = entry.GetRandomClip();
            if (clip == null)
            {
                return;
            }

            EnsureSources();
            if (currentLoopSfxId != id || loopSfxSource.clip != clip)
            {
                currentLoopSfxId = id;
                loopSfxSource.clip = clip;
                loopSfxSource.volume = entry.volume;
                loopSfxSource.pitch = entry.GetRandomPitch();
                loopSfxSource.loop = true;
            }

            if (!loopSfxSource.isPlaying)
            {
                loopSfxSource.Play();
            }
        }

        public void StopLoopSfx()
        {
            currentLoopSfxId = SoundId.None;
            if (loopSfxSource != null)
            {
                loopSfxSource.Stop();
                loopSfxSource.clip = null;
            }
        }

        /// <summary>
        /// Plays a transition/travel SFX on a dedicated channel so it can be cancelled immediately
        /// when the travel animation finishes.
        /// </summary>
        public void PlayTransitionSfx(SoundId id)
        {
            StopTransitionSfx();

            if (id == SoundId.None || library == null || !library.TryGetEntry(id, out SoundEntry entry))
            {
                return;
            }

            AudioClip clip = entry.GetRandomClip();
            if (clip == null)
            {
                return;
            }

            EnsureSources();
            transitionSfxSource.clip = clip;
            transitionSfxSource.volume = entry.volume;
            transitionSfxSource.pitch = entry.GetRandomPitch();
            transitionSfxSource.loop = entry.loop;
            transitionSfxSource.Play();
        }

        public void StopTransitionSfx()
        {
            if (transitionSfxSource != null)
            {
                transitionSfxSource.Stop();
                transitionSfxSource.clip = null;
            }
        }

        private void EnsureSources()
        {
            if (sfxSource == null)
            {
                sfxSource = CreateChildSource("SFX_Source", loop: false);
            }

            if (ambienceSource == null)
            {
                ambienceSource = CreateChildSource("Ambience_Source", loop: true);
            }

            if (loopSfxSource == null)
            {
                loopSfxSource = CreateChildSource("LoopSFX_Source", loop: true);
            }

            if (transitionSfxSource == null)
            {
                transitionSfxSource = CreateChildSource("TransitionSFX_Source", loop: false);
            }
        }

        private AudioSource CreateChildSource(string sourceName, bool loop)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            return src;
        }
    }
}
