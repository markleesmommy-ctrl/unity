using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    public enum ShovelState
    {
        Idle,
        Digging,
        Dug
    }

    /// <summary>
    /// Follows the cursor in Stage 1 and swaps its sprite between Idle, Digging, and Dug.
    /// Pushes down along the hold timer progress and tweens up with PrimeTween on each dig.
    /// Automatically returns from Dug to Idle after dugResetDelay seconds unless interrupted.
    /// </summary>
    public class ShovelCursor : MonoBehaviour
    {
        [Header("Sprites")]
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite idleSprite;
        [SerializeField] private Sprite diggingSprite;
        [SerializeField] private Sprite dugSprite;

        [Header("Behavior")]
        [SerializeField] private Vector2 cursorOffset = Vector2.zero;
        [Tooltip("0 = snap immediately to cursor, > 0 = smooth follow speed.")]
        [SerializeField] private float followSpeed = 20f;
        [SerializeField] private float dugResetDelay = 2f;

        [Header("Dig Animation (PrimeTween)")]
        [Tooltip("How far down (world units) the shovel pushes as the hold timer fills from 0 -> 1.")]
        [SerializeField] private float digDownDistance = 0.4f;
        [Tooltip("How far up (world units) the shovel scoops when a dig triggers.")]
        [SerializeField] private float digScoopUpDistance = 0.25f;
        [SerializeField] private float scoopUpDuration = 0.14f;
        [SerializeField] private float settleDuration = 0.16f;
        [Tooltip("Subtle Z rotation (degrees) while pushing down into the dirt.")]
        [SerializeField] private float digTiltAngle = 8f;

        private CancellationTokenSource dugResetCts;
        private Sequence scoopSequence;
        private float holdOffsetY;
        private float scoopOffsetY;
        private float currentHoldProgress;

        public ShovelState CurrentState { get; private set; } = ShovelState.Idle;

        private void Awake()
        {
            if (spriteRenderer == null)
            {
                spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            ApplyStateVisual(ShovelState.Idle);
        }

        private void OnDestroy()
        {
            CancelDugResetTimer();
            StopScoopTween();
        }

        public void SetVisible(bool visible)
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = visible;
            }

            if (!visible)
            {
                ResetDigAnimation();
            }
        }

        /// <summary>
        /// Drives the downward press offset from the active hole's HoverTimer progress (0..1).
        /// </summary>
        public void SetDigProgress(float normalizedProgress)
        {
            currentHoldProgress = Mathf.Clamp01(normalizedProgress);
            holdOffsetY = -digDownDistance * currentHoldProgress;
        }

        public void ResetDigAnimation()
        {
            StopScoopTween();
            currentHoldProgress = 0f;
            holdOffsetY = 0f;
            scoopOffsetY = 0f;
            transform.localRotation = Quaternion.identity;
        }

        public void FollowCursor(Vector2 cursorWorldPos, float deltaTime)
        {
            float activeAnimOffsetY = scoopSequence.isAlive ? scoopOffsetY : holdOffsetY;

            Vector3 target = new Vector3(
                cursorWorldPos.x + cursorOffset.x,
                cursorWorldPos.y + cursorOffset.y + activeAnimOffsetY,
                transform.position.z
            );

            if (followSpeed <= 0f)
            {
                transform.position = target;
            }
            else
            {
                transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-followSpeed * deltaTime));
            }

            float targetTiltZ = scoopSequence.isAlive ? 0f : -digTiltAngle * currentHoldProgress;
            Quaternion targetRot = Quaternion.Euler(0f, 0f, targetTiltZ);
            transform.localRotation = Quaternion.Lerp(transform.localRotation, targetRot, 1f - Mathf.Exp(-18f * deltaTime));
        }

        public void SetState(ShovelState state)
        {
            if (state != ShovelState.Dug)
            {
                CancelDugResetTimer();
            }

            if (CurrentState == state)
            {
                return;
            }

            CurrentState = state;
            ApplyStateVisual(state);
        }

        /// <summary>
        /// Enters the Dug state, plays the upward scoop tween, and starts a 2s countdown back to Idle.
        /// </summary>
        public void TriggerDugState(CancellationToken parentCt)
        {
            CancelDugResetTimer();
            CurrentState = ShovelState.Dug;
            ApplyStateVisual(ShovelState.Dug);

            PlayScoopUpTween();

            dugResetCts = CancellationTokenSource.CreateLinkedTokenSource(parentCt, this.GetCancellationTokenOnDestroy());
            ResetDugAfterDelayAsync(dugResetCts.Token).Forget();
        }

        private void PlayScoopUpTween()
        {
            StopScoopTween();
            scoopOffsetY = -digDownDistance;

            scoopSequence = Sequence.Create()
                .Chain(Tween.Custom(this, -digDownDistance, digScoopUpDistance, scoopUpDuration,
                    (target, val) => target.scoopOffsetY = val, Ease.OutQuad))
                .Chain(Tween.Custom(this, digScoopUpDistance, 0f, settleDuration,
                    (target, val) => target.scoopOffsetY = val, Ease.OutBack));
        }

        private void StopScoopTween()
        {
            if (scoopSequence.isAlive)
            {
                scoopSequence.Stop();
            }
        }

        private async UniTaskVoid ResetDugAfterDelayAsync(CancellationToken ct)
        {
            try
            {
                await UniTask.Delay((int)(dugResetDelay * 1000f), cancellationToken: ct);
                if (CurrentState == ShovelState.Dug)
                {
                    CurrentState = ShovelState.Idle;
                    ApplyStateVisual(ShovelState.Idle);
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled because the player started digging again or stage ended
            }
        }

        private void CancelDugResetTimer()
        {
            if (dugResetCts == null)
            {
                return;
            }

            dugResetCts.Cancel();
            dugResetCts.Dispose();
            dugResetCts = null;
        }

        private void ApplyStateVisual(ShovelState state)
        {
            if (spriteRenderer == null)
            {
                return;
            }

            Sprite targetSprite = state switch
            {
                ShovelState.Digging => diggingSprite != null ? diggingSprite : idleSprite,
                ShovelState.Dug => dugSprite != null ? dugSprite : idleSprite,
                _ => idleSprite
            };

            if (targetSprite != null)
            {
                spriteRenderer.sprite = targetSprite;
            }
        }
    }
}
