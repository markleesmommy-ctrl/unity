using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;

namespace NamoProject
{
    /// <summary>
    /// One diggable hole spot in Stage 1.
    /// Uses HoverTimer to step through multiple dig levels, then plays positioned
    /// seed-sowing and tree-growing videos via its own WorldVideoPlayer.
    /// </summary>
    public class DigHoleSpot : MonoBehaviour
    {
        [Header("Components")]
        [SerializeField] private Collider2D hoverZone;
        [SerializeField] private HoverTimer hoverTimer;
        [SerializeField] private SpriteRenderer holeRenderer;
        [SerializeField] private WorldVideoPlayer worldVideoPlayer;

        [Header("Dig Levels")]
        [Min(1)]
        [SerializeField] private int maxDigLevel = 3;
        [Tooltip("Optional sprites per dig level (index 0 = level 1, etc.). If fewer than maxDigLevel, last sprite is reused.")]
        [SerializeField] private Sprite[] levelSprites;
        [SerializeField] private float minHoleScale = 0.5f;
        [SerializeField] private float maxHoleScale = 1.0f;

        [Header("Audio (Optional)")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip[] digSfxClips;

        private bool pendingDigTrigger;

        public int CurrentLevel { get; private set; }
        public bool IsDug => CurrentLevel >= maxDigLevel;

        private void Awake()
        {
            if (hoverZone == null)
            {
                hoverZone = GetComponent<Collider2D>();
            }

            if (hoverTimer == null)
            {
                hoverTimer = GetComponent<HoverTimer>();
            }

            if (worldVideoPlayer == null)
            {
                worldVideoPlayer = GetComponentInChildren<WorldVideoPlayer>();
            }
        }

        private void OnEnable()
        {
            if (hoverTimer != null)
            {
                hoverTimer.OnTriggered += HandleHoverTriggered;
            }
        }

        private void OnDisable()
        {
            if (hoverTimer != null)
            {
                hoverTimer.OnTriggered -= HandleHoverTriggered;
            }
        }

        public void ResetSpot()
        {
            CurrentLevel = 0;
            pendingDigTrigger = false;
            hoverTimer?.ResetTimer();
            worldVideoPlayer?.StopAndHide();
            UpdateHoleVisual();
        }

        public void ResetHoverOnly()
        {
            pendingDigTrigger = false;
            hoverTimer?.ResetTimer();
        }

        public bool IsCursorOver(Vector2 cursorWorldPos)
        {
            return !IsDug && hoverZone != null && hoverZone.OverlapPoint(cursorWorldPos);
        }

        /// <summary>
        /// Ticks the hole's HoverTimer. Returns true if a dig step occurred on this frame.
        /// </summary>
        public bool TickDig(bool isHovered, float deltaTime, out bool reachedMaxLevel)
        {
            reachedMaxLevel = false;

            if (IsDug || hoverTimer == null)
            {
                return false;
            }

            pendingDigTrigger = false;
            hoverTimer.TickHover(isHovered, deltaTime);

            if (!pendingDigTrigger)
            {
                return false;
            }

            pendingDigTrigger = false;
            CurrentLevel = Mathf.Min(maxDigLevel, CurrentLevel + 1);
            UpdateHoleVisual();
            PlayDigSfx();

            reachedMaxLevel = IsDug;
            if (reachedMaxLevel)
            {
                hoverTimer.ResetTimer();
            }

            return true;
        }

        public UniTask PlaySeedSowingAsync(VideoClip seedClip, CancellationToken ct)
        {
            if (worldVideoPlayer == null || seedClip == null)
            {
                return UniTask.CompletedTask;
            }

            return worldVideoPlayer.PlayAsync(seedClip, ct, keepLastFrame: false);
        }

        public UniTask PrepareTreeAsync(VideoClip treeClip, CancellationToken ct)
        {
            if (worldVideoPlayer == null || treeClip == null)
            {
                return UniTask.CompletedTask;
            }

            return worldVideoPlayer.PrepareAsync(treeClip, ct);
        }

        public UniTask PlayPreparedTreeAsync(CancellationToken ct, bool keepLastFrame = true)
        {
            if (worldVideoPlayer == null)
            {
                return UniTask.CompletedTask;
            }

            return worldVideoPlayer.PlayPreparedAsync(ct, keepLastFrame);
        }

        public void StopVideos()
        {
            worldVideoPlayer?.StopAndHide();
        }

        private void HandleHoverTriggered()
        {
            pendingDigTrigger = true;
        }

        private void UpdateHoleVisual()
        {
            if (holeRenderer == null)
            {
                return;
            }

            if (CurrentLevel <= 0)
            {
                holeRenderer.enabled = false;
                return;
            }

            holeRenderer.enabled = true;

            if (levelSprites != null && levelSprites.Length > 0)
            {
                int spriteIndex = Mathf.Clamp(CurrentLevel - 1, 0, levelSprites.Length - 1);
                if (levelSprites[spriteIndex] != null)
                {
                    holeRenderer.sprite = levelSprites[spriteIndex];
                }
            }

            float t = maxDigLevel > 1 ? (float)(CurrentLevel - 1) / (maxDigLevel - 1) : 1f;
            float scale = Mathf.Lerp(minHoleScale, maxHoleScale, t);
            holeRenderer.transform.localScale = Vector3.one * scale;
        }

        private void PlayDigSfx()
        {
            if (sfxSource == null || digSfxClips == null || digSfxClips.Length == 0)
            {
                return;
            }

            AudioClip clip = digSfxClips[Random.Range(0, digSfxClips.Length)];
            if (clip != null)
            {
                sfxSource.PlayOneShot(clip);
            }
        }
    }
}
