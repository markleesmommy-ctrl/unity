using System;
using System.Threading;
using Cysharp.Threading.Tasks;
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

        private CancellationTokenSource dugResetCts;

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
        }

        public void SetVisible(bool visible)
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = visible;
            }
        }

        public void FollowCursor(Vector2 cursorWorldPos, float deltaTime)
        {
            Vector3 target = new Vector3(
                cursorWorldPos.x + cursorOffset.x,
                cursorWorldPos.y + cursorOffset.y,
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
        /// Enters the Dug state and starts a cancellable countdown back to Idle.
        /// </summary>
        public void TriggerDugState(CancellationToken parentCt)
        {
            CancelDugResetTimer();
            CurrentState = ShovelState.Dug;
            ApplyStateVisual(ShovelState.Dug);

            dugResetCts = CancellationTokenSource.CreateLinkedTokenSource(parentCt, this.GetCancellationTokenOnDestroy());
            ResetDugAfterDelayAsync(dugResetCts.Token).Forget();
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
