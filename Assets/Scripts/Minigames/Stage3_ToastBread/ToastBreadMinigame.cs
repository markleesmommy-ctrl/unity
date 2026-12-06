using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    public enum BreadHorizontalZone
    {
        Left,
        Center,
        Right
    }

    [Serializable]
    public struct BreadZoneSprites
    {
        public Sprite rawSprite;
        public Sprite toastedSprite;
    }

    /// <summary>
    /// Stage 3: Single-side bread toasting (15-20s).
    /// The bread stick follows the cursor (like the shovel in Stage 1) and swaps between
    /// Left / Center / Right sprites based on horizontal position, shifting from Raw -> Toasted
    /// as the toast timer progresses. When finished, yeets the stick off-screen and flies a new one in.
    /// </summary>
    public class ToastBreadMinigame : MinigameBase
    {
        [Header("References")]
        [SerializeField] private Transform stickTransform;
        [SerializeField] private SpriteRenderer breadRenderer;
        [Tooltip("Optional overlay renderer for smoothly blending the toasted sprite. Auto-created as a child of breadRenderer if left empty.")]
        [SerializeField] private SpriteRenderer toastedOverlayRenderer;
        [SerializeField] private HoverTimer toastTimer;
        [Tooltip("Optional grill collider. If left empty, toasting ticks whenever the stage is active.")]
        [SerializeField] private Collider2D grillZoneCollider;

        [Header("Cursor Follow")]
        [SerializeField] private Vector2 cursorOffset = Vector2.zero;
        [Tooltip("0 = snap immediately to cursor, > 0 = smooth follow speed.")]
        [SerializeField] private float followSpeed = 20f;

        [Header("Toasting Timing")]
        [SerializeField, Range(1f, 30f)] private float toastDuration = 16f;
        [Tooltip("Controls how the toasted sprite alpha blends from 0 -> 1 over the toast duration.")]
        [SerializeField] private AnimationCurve toastBlendCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Header("3 Horizontal Areas (World X)")]
        [SerializeField] private float leftThresholdX = -0.75f;
        [SerializeField] private float rightThresholdX = 0.75f;
        [SerializeField] private BreadZoneSprites leftZone;
        [SerializeField] private BreadZoneSprites centerZone;
        [SerializeField] private BreadZoneSprites rightZone;

        [Header("PrimeTween Yeet & Fly-In")]
        [SerializeField] private Vector3 grillRestLocalPos = Vector3.zero;
        [SerializeField] private Vector3 yeetEndOffset = new Vector3(7f, 6f, 0f);
        [SerializeField] private Vector3 yeetSpinEuler = new Vector3(0f, 0f, -540f);
        [SerializeField] private float yeetDuration = 0.55f;
        [SerializeField] private Vector3 flyInStartLocalPos = new Vector3(-7f, -2f, 0f);
        [SerializeField] private Vector3 flyInStartEuler = new Vector3(0f, 0f, 25f);
        [SerializeField] private float flyInDuration = 0.45f;

        private bool isInputLocked;
        private bool toastCompletedFlag;
        private BreadHorizontalZone activeZone = BreadHorizontalZone.Center;

        protected override void OnInitialize()
        {
            isInputLocked = true;
            toastCompletedFlag = false;

            if (toastTimer != null)
            {
                toastTimer.RequiredDuration = toastDuration;
                toastTimer.ResetTimer();
            }

            if (stickTransform != null)
            {
                stickTransform.localPosition = grillRestLocalPos;
                stickTransform.localEulerAngles = Vector3.zero;
            }

            EnsureToastedOverlay();
            UpdateBreadVisual(BreadHorizontalZone.Center, 0f);
        }

        private void OnEnable()
        {
            if (toastTimer != null)
            {
                toastTimer.OnTriggered += HandleToastCompleted;
            }
        }

        private void OnDisable()
        {
            if (toastTimer != null)
            {
                toastTimer.OnTriggered -= HandleToastCompleted;
            }
        }

        protected override async UniTask OnPlayAsync(CancellationToken ct)
        {
            int targetSticks = Config != null && Config.targetCount > 0 ? Config.targetCount : 5;
            int completedSticks = 0;
            ReportProgress(completedSticks, targetSticks);

            while (completedSticks < targetSticks && !ct.IsCancellationRequested)
            {
                isInputLocked = false;
                toastCompletedFlag = false;

                if (toastTimer != null)
                {
                    toastTimer.RequiredDuration = toastDuration;
                    toastTimer.ResetTimer();
                }

                // Follow cursor & toast current stick until HoverTimer triggers
                while (!toastCompletedFlag && !ct.IsCancellationRequested)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);

                    if (isInputLocked || Input == null)
                    {
                        continue;
                    }

                    Vector2 cursorWorldPos = Input.WorldPosition;
                    float dt = Time.deltaTime;

                    FollowCursor(cursorWorldPos, dt);

                    bool isOverGrill = grillZoneCollider == null || grillZoneCollider.OverlapPoint(cursorWorldPos);
                    toastTimer?.TickHover(isOverGrill, dt);
                    AudioManager.Instance?.SetLoopSfx(SoundId.Stage3_GrillLoop, isOverGrill);

                    float stickX = stickTransform != null ? stickTransform.position.x : cursorWorldPos.x;
                    activeZone = GetHorizontalZone(stickX);
                    float progress = toastTimer != null ? toastTimer.NormalizedProgress : 0f;
                    UpdateBreadVisual(activeZone, progress);
                }

                // Stick finished -> lock input, stop grill loop, play success SFX, yeet it, fly new stick in
                isInputLocked = true;
                AudioManager.Instance?.SetLoopSfx(SoundId.Stage3_GrillLoop, false);
                AudioManager.Instance?.PlaySfx(SoundId.Stage3_ItemSuccess);
                UpdateBreadVisual(activeZone, 1f);
                completedSticks++;
                ReportProgress(completedSticks, targetSticks);

                bool hasNextStick = completedSticks < targetSticks;
                await YeetAndFlyInAsync(hasNextStick, ct);
            }
        }

        protected override void OnStop()
        {
            isInputLocked = true;
            AudioManager.Instance?.StopLoopSfx();
            toastTimer?.ResetTimer();
        }

        private void FollowCursor(Vector2 cursorWorldPos, float deltaTime)
        {
            if (stickTransform == null)
            {
                return;
            }

            Vector3 target = new Vector3(
                cursorWorldPos.x + cursorOffset.x,
                cursorWorldPos.y + cursorOffset.y,
                stickTransform.position.z
            );

            if (followSpeed <= 0f)
            {
                stickTransform.position = target;
            }
            else
            {
                stickTransform.position = Vector3.Lerp(
                    stickTransform.position,
                    target,
                    1f - Mathf.Exp(-followSpeed * deltaTime)
                );
            }
        }

        private void HandleToastCompleted()
        {
            toastCompletedFlag = true;
        }

        private BreadHorizontalZone GetHorizontalZone(float worldX)
        {
            if (worldX < leftThresholdX)
            {
                return BreadHorizontalZone.Left;
            }

            if (worldX > rightThresholdX)
            {
                return BreadHorizontalZone.Right;
            }

            return BreadHorizontalZone.Center;
        }

        private void EnsureToastedOverlay()
        {
            if (toastedOverlayRenderer != null || breadRenderer == null)
            {
                return;
            }

            var overlayGo = new GameObject("ToastedOverlay");
            overlayGo.transform.SetParent(breadRenderer.transform, false);
            overlayGo.transform.localPosition = Vector3.zero;
            overlayGo.transform.localRotation = Quaternion.identity;
            overlayGo.transform.localScale = Vector3.one;

            toastedOverlayRenderer = overlayGo.AddComponent<SpriteRenderer>();
            toastedOverlayRenderer.sharedMaterial = breadRenderer.sharedMaterial;
            toastedOverlayRenderer.sortingLayerID = breadRenderer.sortingLayerID;
            toastedOverlayRenderer.sortingOrder = breadRenderer.sortingOrder + 1;
            toastedOverlayRenderer.flipX = breadRenderer.flipX;
            toastedOverlayRenderer.flipY = breadRenderer.flipY;
            toastedOverlayRenderer.color = new Color(1f, 1f, 1f, 0f);
        }

        private void UpdateBreadVisual(BreadHorizontalZone zone, float toastProgress)
        {
            if (breadRenderer == null)
            {
                return;
            }

            EnsureToastedOverlay();

            BreadZoneSprites zoneSprites = zone switch
            {
                BreadHorizontalZone.Left => leftZone,
                BreadHorizontalZone.Right => rightZone,
                _ => centerZone
            };

            if (zoneSprites.rawSprite != null)
            {
                breadRenderer.sprite = zoneSprites.rawSprite;
            }

            if (toastedOverlayRenderer != null)
            {
                if (zoneSprites.toastedSprite != null)
                {
                    toastedOverlayRenderer.sprite = zoneSprites.toastedSprite;
                }

                float clampedProgress = Mathf.Clamp01(toastProgress);
                float blendAlpha = toastBlendCurve != null
                    ? Mathf.Clamp01(toastBlendCurve.Evaluate(clampedProgress))
                    : clampedProgress;

                Color c = toastedOverlayRenderer.color;
                c.a = blendAlpha;
                toastedOverlayRenderer.color = c;
            }
        }

        private async UniTask YeetAndFlyInAsync(bool flyNewStickIn, CancellationToken ct)
        {
            if (stickTransform == null)
            {
                return;
            }

            Vector3 yeetTarget = stickTransform.localPosition + yeetEndOffset;

            // 1. Yeet finished stick off-screen with spin
            await UniTask.WhenAll(
                Tween.LocalPosition(stickTransform, yeetTarget, yeetDuration, Ease.InBack)
                    .SetCancellationToken(ct)
                    .ToUniTask(),
                Tween.LocalEulerAngles(stickTransform, stickTransform.localEulerAngles, yeetSpinEuler, yeetDuration, Ease.InQuad)
                    .SetCancellationToken(ct)
                    .ToUniTask()
            );

            if (!flyNewStickIn)
            {
                return;
            }

            // 2. Reset visual to raw & fly new stick in
            UpdateBreadVisual(BreadHorizontalZone.Center, 0f);
            stickTransform.localPosition = flyInStartLocalPos;
            stickTransform.localEulerAngles = flyInStartEuler;

            await UniTask.WhenAll(
                Tween.LocalPosition(stickTransform, grillRestLocalPos, flyInDuration, Ease.OutBack)
                    .SetCancellationToken(ct)
                    .ToUniTask(),
                Tween.LocalEulerAngles(stickTransform, flyInStartEuler, Vector3.zero, flyInDuration, Ease.OutCubic)
                    .SetCancellationToken(ct)
                    .ToUniTask()
            );
        }
    }
}
