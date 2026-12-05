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

    /// <summary>
    /// Stage 3: Single-side bread toasting (15-20s).
    /// Swaps the bread sprite across 3 horizontal zones (Left / Center / Right) based on cursor X.
    /// When done, yeets the finished stick off-screen and flies a new stick in using PrimeTween.
    /// </summary>
    public class ToastBreadMinigame : MinigameBase
    {
        [Header("References")]
        [SerializeField] private Transform stickTransform;
        [SerializeField] private SpriteRenderer breadRenderer;
        [SerializeField] private HoverTimer toastTimer;
        [Tooltip("Optional grill collider. If left empty, toasting ticks whenever the stage is active.")]
        [SerializeField] private Collider2D grillZoneCollider;

        [Header("Toasting Timing")]
        [SerializeField, Range(1f, 30f)] private float toastDuration = 16f;

        [Header("3 Horizontal Areas (World X)")]
        [SerializeField] private float leftThresholdX = -1.2f;
        [SerializeField] private float rightThresholdX = 1.2f;
        [Tooltip("Sprites for Left zone ordered from raw -> toasted (supports 1 or multiple browning stages).")]
        [SerializeField] private Sprite[] leftZoneSprites;
        [Tooltip("Sprites for Center zone ordered from raw -> toasted.")]
        [SerializeField] private Sprite[] centerZoneSprites;
        [Tooltip("Sprites for Right zone ordered from raw -> toasted.")]
        [SerializeField] private Sprite[] rightZoneSprites;

        [Header("PrimeTween Yeet & Fly-In")]
        [SerializeField] private Vector3 grillRestLocalPos = Vector3.zero;
        [SerializeField] private Vector3 yeetEndLocalPos = new Vector3(10f, 8f, 0f);
        [SerializeField] private Vector3 yeetSpinEuler = new Vector3(0f, 0f, -540f);
        [SerializeField] private float yeetDuration = 0.55f;
        [SerializeField] private Vector3 flyInStartLocalPos = new Vector3(-10f, 3f, 0f);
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

                // Toast current stick until HoverTimer triggers
                while (!toastCompletedFlag && !ct.IsCancellationRequested)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);

                    if (isInputLocked || Input == null)
                    {
                        continue;
                    }

                    Vector2 cursorWorldPos = Input.WorldPosition;
                    bool isOverGrill = grillZoneCollider == null || grillZoneCollider.OverlapPoint(cursorWorldPos);

                    toastTimer?.TickHover(isOverGrill, Time.deltaTime);

                    activeZone = GetHorizontalZone(cursorWorldPos.x);
                    float progress = toastTimer != null ? toastTimer.NormalizedProgress : 0f;
                    UpdateBreadVisual(activeZone, progress);
                }

                // Stick finished -> lock input, yeet it, fly new stick in
                isInputLocked = true;
                completedSticks++;
                ReportProgress(completedSticks, targetSticks);

                bool hasNextStick = completedSticks < targetSticks;
                await YeetAndFlyInAsync(hasNextStick, ct);
            }
        }

        protected override void OnStop()
        {
            isInputLocked = true;
            toastTimer?.ResetTimer();
        }

        private void HandleToastCompleted()
        {
            toastCompletedFlag = true;
        }

        private BreadHorizontalZone GetHorizontalZone(float cursorWorldX)
        {
            if (cursorWorldX < leftThresholdX)
            {
                return BreadHorizontalZone.Left;
            }

            if (cursorWorldX > rightThresholdX)
            {
                return BreadHorizontalZone.Right;
            }

            return BreadHorizontalZone.Center;
        }

        private void UpdateBreadVisual(BreadHorizontalZone zone, float toastProgress)
        {
            if (breadRenderer == null)
            {
                return;
            }

            Sprite[] zoneSprites = zone switch
            {
                BreadHorizontalZone.Left => leftZoneSprites,
                BreadHorizontalZone.Right => rightZoneSprites,
                _ => centerZoneSprites
            };

            if (zoneSprites == null || zoneSprites.Length == 0)
            {
                return;
            }

            int stageIndex = Mathf.Clamp(
                Mathf.FloorToInt(toastProgress * zoneSprites.Length),
                0,
                zoneSprites.Length - 1
            );

            if (zoneSprites[stageIndex] != null)
            {
                breadRenderer.sprite = zoneSprites[stageIndex];
            }
        }

        private async UniTask YeetAndFlyInAsync(bool flyNewStickIn, CancellationToken ct)
        {
            if (stickTransform == null)
            {
                return;
            }

            // 1. Yeet finished stick off-screen with spin
            await UniTask.WhenAll(
                Tween.LocalPosition(stickTransform, yeetEndLocalPos, yeetDuration, Ease.InBack)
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
