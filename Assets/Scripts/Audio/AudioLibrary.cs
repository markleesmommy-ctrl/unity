using System;
using System.Collections.Generic;
using UnityEngine;

namespace NamoProject
{
    [Serializable]
    public class SoundEntry
    {
        public SoundId id = SoundId.None;
        [Tooltip("Assign 1 clip for a single sound, or multiple clips for random variation.")]
        public AudioClip[] clips;
        [Range(0f, 1f)]
        public float volume = 1f;
        [Range(0.5f, 2f)]
        public float pitchMin = 1f;
        [Range(0.5f, 2f)]
        public float pitchMax = 1f;
        public bool loop = false;

        public AudioClip GetRandomClip()
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            if (clips.Length == 1)
            {
                return clips[0];
            }

            return clips[UnityEngine.Random.Range(0, clips.Length)];
        }

        public float GetRandomPitch()
        {
            return Mathf.Approximately(pitchMin, pitchMax)
                ? pitchMin
                : UnityEngine.Random.Range(pitchMin, pitchMax);
        }
    }

    /// <summary>
    /// Single ScriptableObject holding every AudioClip, volume, and pitch setting in the project.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioLibrary", menuName = "NamoProject/Audio Library")]
    public class AudioLibrary : ScriptableObject
    {
        [SerializeField] private List<SoundEntry> sounds = new List<SoundEntry>();

        private Dictionary<SoundId, SoundEntry> lookup;

        private void OnEnable()
        {
            RebuildLookup();
        }

        public bool TryGetEntry(SoundId id, out SoundEntry entry)
        {
            if (id == SoundId.None)
            {
                entry = null;
                return false;
            }

            if (lookup == null)
            {
                RebuildLookup();
            }

            return lookup.TryGetValue(id, out entry) && entry != null;
        }

        private void RebuildLookup()
        {
            lookup = new Dictionary<SoundId, SoundEntry>();
            if (sounds == null)
            {
                return;
            }

            for (int i = 0; i < sounds.Count; i++)
            {
                SoundEntry entry = sounds[i];
                if (entry != null && entry.id != SoundId.None)
                {
                    lookup[entry.id] = entry;
                }
            }
        }
    }
}
