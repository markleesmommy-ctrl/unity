using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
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
        [SerializeField] private SpriteRenderer hintRenderer;
        [SerializeField] private WorldVideoPlayer worldVideoPlayer;

        [Header("Dig Levels")]
        [Min(1)]
        [SerializeField] private int maxDigLevel = 3;
        [Tooltip("Optional sprites per dig level (index 0 = level 1, etc.). If fewer than maxDigLevel, last sprite is reused.")]
        [SerializeField] private Sprite[] levelSprites;
        [SerializeField] private float minHoleScale = 0.5f;
        [SerializeField] private float maxHoleScale = 1.0f;

        [Header("Dig Hint Animation")]
        [Tooltip("Peak scale multiplier relative to the hint circle's initial localScale.")]
        [Min(0.1f)]
        [SerializeField] private float hintPulseScaleMultiplier = 1.18f;
        [Range(0f, 1f)]
        [SerializeField] private float hintMinAlpha = 0.3f;
        [Range(0f, 1f)]
        [SerializeField] private float hintMaxAlpha = 0.85f;
        [Min(0.05f)]
        [SerializeField] private float hintPulseDuration = 0.85f;
        [Tooltip("Fade-out duration when the hole is dug to level 1 (0 = hide immediately).")]
        [Min(0f)]
        [SerializeField] private float hintHideDuration = 0.15f;

        private bool pendingDigTrigger;
        private Vector3 hintBaseScale = Vector3.one;
        private Color hintBaseColor = Color.white;
        private bool isHintVisible;
        private Tween hintScaleTween;
        private Tween hintAlphaTween;

        public int CurrentLevel { get; private set; }
        public bool IsDug => CurrentLevel >= maxDigLevel;
        public float HoverProgress => hoverTimer != null ? hoverTimer.NormalizedProgress : 0f;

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

            if (hintRenderer != null)
            {
                hintBaseScale = hintRenderer.transform.localScale;
                hintBaseColor = hintRenderer.color;
            }
        }

        private void OnEnable()
        {
            if (hoverTimer != null)
            {
                hoverTimer.OnTriggered += HandleHoverTriggered;
            }

            if (CurrentLevel <= 0)
            {
                ShowHint();
            }
        }

        private void OnDisable()
        {
            if (hoverTimer != null)
            {
                hoverTimer.OnTriggered -= HandleHoverTriggered;
            }

            StopHintTweens();
        }

        private void OnDestroy()
        {
            StopHintTweens();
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
            if (CurrentLevel <= 0)
            {
                if (holeRenderer != null)
                {
                    holeRenderer.enabled = false;
                }

                ShowHint();
                return;
            }

            HideHint(immediate: false);

            if (holeRenderer == null)
            {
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

        private void ShowHint()
        {
            if (hintRenderer == null)
            {
                return;
            }

            StopHintTweens();

            isHintVisible = true;
            hintRenderer.transform.localScale = hintBaseScale;

            Color c = hintBaseColor;
            c.a = hintMaxAlpha;
            hintRenderer.color = c;
            hintRenderer.enabled = true;

            if (!isActiveAndEnabled)
            {
                return;
            }

            Vector3 peakScale = new Vector3(
                hintBaseScale.x * hintPulseScaleMultiplier,
                hintBaseScale.y * hintPulseScaleMultiplier,
                hintBaseScale.z);

            hintScaleTween = Tween.Scale(
                hintRenderer.transform,
                hintBaseScale,
                peakScale,
                hintPulseDuration,
                Ease.InOutSine,
                cycles: -1,
                cycleMode: CycleMode.Yoyo);

            hintAlphaTween = Tween.Alpha(
                hintRenderer,
                hintMaxAlpha,
                hintMinAlpha,
                hintPulseDuration,
                Ease.InOutSine,
                cycles: -1,
                cycleMode: CycleMode.Yoyo);
        }

        private void HideHint(bool immediate)
        {
            if (!isHintVisible && (hintRenderer == null || !hintRenderer.enabled))
            {
                return;
            }

            isHintVisible = false;
            StopHintTweens();

            if (hintRenderer == null)
            {
                return;
            }

            if (immediate || hintHideDuration <= 0f || !isActiveAndEnabled)
            {
                hintRenderer.enabled = false;
                return;
            }

            hintAlphaTween = Tween.Alpha(
                    hintRenderer,
                    hintRenderer.color.a,
                    0f,
                    hintHideDuration,
                    Ease.OutQuad)
                .OnComplete(hintRenderer, static r =>
                {
                    if (r != null)
                    {
                        r.enabled = false;
                    }
                });
        }

        private void StopHintTweens()
        {
            if (hintScaleTween.isAlive)
            {
                hintScaleTween.Stop();
            }

            if (hintAlphaTween.isAlive)
            {
                hintAlphaTween.Stop();
            }
        }

        private void PlayDigSfx()
        {
            AudioManager.Instance?.PlaySfx(SoundId.Stage1_Dig);
        }
    }
}
