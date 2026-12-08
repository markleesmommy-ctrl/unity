using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NamoProject
{
    /// <summary>
    /// Reads mouse/pointer movement via Unity's New Input System (no clicks required)
    /// and exposes world position, velocity, and async gesture waiters.
    /// </summary>
    public class CursorInputService : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float worldZPlane = 0f;

        [Header("Swipe Left Settings")]
        [Tooltip("Minimum leftward travel as a fraction of Screen.width to register a swipe left.")]
        [SerializeField, Range(0.05f, 0.5f)] private float swipeMinScreenWidthFraction = 0.15f;
        [Tooltip("Minimum leftward speed as a fraction of Screen.width per second.")]
        [SerializeField, Range(0.1f, 3f)] private float swipeMinSpeedScreenWidthPerSec = 0.45f;
        [Tooltip("Maximum pause (seconds) before leftward swipe accumulation resets.")]
        [SerializeField] private float swipeResetIdleSeconds = 0.15f;

        private InputAction pointerPositionAction;
        private Vector2 previousScreenPos;
        private bool hasInitialSample;

        public Vector2 ScreenPosition { get; private set; }
        public Vector2 ScreenDelta { get; private set; }
        public Vector2 ScreenVelocity { get; private set; }
        public Vector2 WorldPosition { get; private set; }

        private void Awake()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            pointerPositionAction = new InputAction(
                name: "PointerPosition",
                type: InputActionType.PassThrough,
                binding: "<Pointer>/position"
            );
        }

        private void OnEnable()
        {
            hasInitialSample = false;
            pointerPositionAction?.Enable();
        }

        private void OnDisable()
        {
            pointerPositionAction?.Disable();
        }

        private void OnDestroy()
        {
            pointerPositionAction?.Dispose();
        }

        private void Update()
        {
            if (pointerPositionAction == null)
            {
                return;
            }

            Vector2 currentScreenPos = pointerPositionAction.ReadValue<Vector2>();

            if (!hasInitialSample)
            {
                previousScreenPos = currentScreenPos;
                hasInitialSample = true;
            }

            ScreenPosition = currentScreenPos;
            ScreenDelta = currentScreenPos - previousScreenPos;
            ScreenVelocity = Time.unscaledDeltaTime > 0f
                ? ScreenDelta / Time.unscaledDeltaTime
                : Vector2.zero;
            previousScreenPos = currentScreenPos;

            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam != null)
            {
                float depth = Mathf.Abs(cam.transform.position.z - worldZPlane);
                Vector3 screenPoint = new Vector3(currentScreenPos.x, currentScreenPos.y, depth);
                Vector3 worldPoint = cam.ScreenToWorldPoint(screenPoint);
                worldPoint.z = worldZPlane;
                WorldPosition = worldPoint;
            }
        }

        /// <summary>
        /// Awaits a deliberate leftward cursor swipe (no click needed).
        /// </summary>
        public UniTask WaitForSwipeLeftAsync(CancellationToken ct, float cooldownSeconds = 0.5f)
        {
            return WaitForHorizontalSwipeAsync(direction: -1, ct, cooldownSeconds);
        }

        /// <summary>
        /// Awaits a deliberate rightward cursor swipe (no click needed).
        /// </summary>
        public UniTask WaitForSwipeRightAsync(CancellationToken ct, float cooldownSeconds = 0.5f)
        {
            return WaitForHorizontalSwipeAsync(direction: 1, ct, cooldownSeconds);
        }

        private async UniTask WaitForHorizontalSwipeAsync(int direction, CancellationToken ct, float cooldownSeconds)
        {
            if (cooldownSeconds > 0f)
            {
                await UniTask.Delay((int)(cooldownSeconds * 1000f), ignoreTimeScale: true, cancellationToken: ct);
            }

            float accumulatedPx = 0f;
            float idleTimer = 0f;

            while (!ct.IsCancellationRequested)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, ct);

                float screenWidth = Mathf.Max(1f, Screen.width);
                float minDistancePx = screenWidth * swipeMinScreenWidthFraction;
                float minSpeedPx = screenWidth * swipeMinSpeedScreenWidthPerSec;

                float signedDelta = ScreenDelta.x * direction;
                float signedVelocity = ScreenVelocity.x * direction;

                if (signedDelta > 0.5f)
                {
                    accumulatedPx += signedDelta;
                    idleTimer = 0f;

                    if (accumulatedPx >= minDistancePx && signedVelocity >= minSpeedPx)
                    {
                        return;
                    }
                }
                else if (signedDelta < -1f)
                {
                    accumulatedPx = 0f;
                    idleTimer = 0f;
                }
                else
                {
                    idleTimer += Time.unscaledDeltaTime;
                    if (idleTimer >= swipeResetIdleSeconds)
                    {
                        accumulatedPx = 0f;
                    }
                }
            }
        }

        /// <summary>
        /// Awaits any deliberate cursor movement past a small screen-width threshold.
        /// Used to dismiss tutorial overlays in a mouse-movement-only game.
        /// </summary>
        public async UniTask WaitForMovementAsync(
            CancellationToken ct,
            float graceDelaySeconds = 0.4f,
            float minScreenWidthFraction = 0.03f)
        {
            if (graceDelaySeconds > 0f)
            {
                await UniTask.Delay((int)(graceDelaySeconds * 1000f), ignoreTimeScale: true, cancellationToken: ct);
            }

            Vector2 origin = ScreenPosition;
            float thresholdPx = Mathf.Max(1f, Screen.width) * minScreenWidthFraction;

            while (!ct.IsCancellationRequested)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, ct);

                if (Vector2.Distance(ScreenPosition, origin) >= thresholdPx)
                {
                    return;
                }
            }
        }
    }
}
