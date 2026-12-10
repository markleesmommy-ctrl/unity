using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NamoProject
{
    /// <summary>
    /// Reads mouse/pointer and gamepad stick movement via Unity's New Input System (no clicks/buttons required)
    /// and exposes world position, velocity, and async gesture waiters.
    /// </summary>
    public class CursorInputService : MonoBehaviour
    {
        public static CursorInputService Instance { get; private set; }

        [Header("References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float worldZPlane = 0f;

        [Header("Gamepad Stick Cursor")]
        [Tooltip("Virtual cursor speed in Screen.width per second when either gamepad stick is pushed fully.")]
        [SerializeField, Min(0.1f)] private float gamepadCursorSpeed = 1.1f;
        [Tooltip("Radial deadzone (0..1) below which stick input is ignored.")]
        [SerializeField, Range(0f, 0.5f)] private float gamepadStickDeadzone = 0.15f;
        [Tooltip("Minimum mouse movement (pixels) required to take control back from the gamepad stick.")]
        [SerializeField, Min(0f)] private float mouseTakeoverThresholdPx = 1.5f;
        [Tooltip("Horizontal stick deflection (0..1) required to count as holding toward a swipe direction.")]
        [SerializeField, Range(0.1f, 1f)] private float stickSwipeThreshold = 0.7f;
        [Tooltip("Seconds the stick must be held past stickSwipeThreshold in the swipe direction to trigger.")]
        [SerializeField, Min(0.05f)] private float stickSwipeHoldSeconds = 2f;

        [Header("Swipe Left Settings")]
        [Tooltip("Minimum leftward travel as a fraction of Screen.width to register a swipe left.")]
        [SerializeField, Range(0.05f, 0.5f)] private float swipeMinScreenWidthFraction = 0.15f;
        [Tooltip("Minimum leftward speed as a fraction of Screen.width per second.")]
        [SerializeField, Range(0.1f, 3f)] private float swipeMinSpeedScreenWidthPerSec = 0.45f;
        [Tooltip("Maximum pause (seconds) before leftward swipe accumulation resets.")]
        [SerializeField] private float swipeResetIdleSeconds = 0.15f;

        private InputAction pointerPositionAction;
        private InputAction leftStickAction;
        private InputAction rightStickAction;
        private Vector2 virtualScreenPos;
        private Vector2 lastRawPointerPos;
        private Vector2 previousScreenPos;
        private bool hasInitialSample;
        private bool usingGamepad;

        public Vector2 ScreenPosition { get; private set; }
        public Vector2 ScreenDelta { get; private set; }
        public Vector2 ScreenVelocity { get; private set; }
        public Vector2 WorldPosition { get; private set; }
        public Vector2 CurrentStickInput { get; private set; }

        private void Awake()
        {
            Instance = this;

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            pointerPositionAction = new InputAction(
                name: "PointerPosition",
                type: InputActionType.PassThrough,
                binding: "<Pointer>/position"
            );

            leftStickAction = new InputAction(
                name: "GamepadLeftStick",
                type: InputActionType.PassThrough,
                binding: "<Gamepad>/leftStick"
            );

            rightStickAction = new InputAction(
                name: "GamepadRightStick",
                type: InputActionType.PassThrough,
                binding: "<Gamepad>/rightStick"
            );
        }

        private void OnEnable()
        {
            hasInitialSample = false;
            usingGamepad = false;
            pointerPositionAction?.Enable();
            leftStickAction?.Enable();
            rightStickAction?.Enable();
        }

        private void OnDisable()
        {
            pointerPositionAction?.Disable();
            leftStickAction?.Disable();
            rightStickAction?.Disable();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            pointerPositionAction?.Dispose();
            leftStickAction?.Dispose();
            rightStickAction?.Dispose();
        }

        private void Update()
        {
            if (pointerPositionAction == null)
            {
                return;
            }

            Vector2 rawPointerPos = pointerPositionAction.ReadValue<Vector2>();
            Vector2 stickInput = ReadCombinedGamepadStick();
            CurrentStickInput = stickInput;

            if (!hasInitialSample)
            {
                virtualScreenPos = rawPointerPos.sqrMagnitude > 0.01f
                    ? ClampToScreen(rawPointerPos)
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                lastRawPointerPos = rawPointerPos;
                previousScreenPos = virtualScreenPos;
                hasInitialSample = true;
            }

            if (usingGamepad)
            {
                float thresholdSq = mouseTakeoverThresholdPx * mouseTakeoverThresholdPx;
                if ((rawPointerPos - lastRawPointerPos).sqrMagnitude >= thresholdSq)
                {
                    usingGamepad = false;
                    virtualScreenPos = rawPointerPos;
                    lastRawPointerPos = rawPointerPos;
                }
                else if (stickInput.sqrMagnitude > 0f)
                {
                    float speedPx = Mathf.Max(1f, Screen.width) * gamepadCursorSpeed;
                    virtualScreenPos = ClampToScreen(virtualScreenPos + stickInput * (speedPx * Time.unscaledDeltaTime));
                }
            }
            else
            {
                if (stickInput.sqrMagnitude > 0f)
                {
                    usingGamepad = true;
                    lastRawPointerPos = rawPointerPos;
                    float speedPx = Mathf.Max(1f, Screen.width) * gamepadCursorSpeed;
                    virtualScreenPos = ClampToScreen(virtualScreenPos + stickInput * (speedPx * Time.unscaledDeltaTime));
                }
                else
                {
                    virtualScreenPos = rawPointerPos;
                    lastRawPointerPos = rawPointerPos;
                }
            }

            Vector2 currentScreenPos = virtualScreenPos;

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

        private Vector2 ReadCombinedGamepadStick()
        {
            Vector2 left = leftStickAction != null ? ApplyRadialDeadzone(leftStickAction.ReadValue<Vector2>()) : Vector2.zero;
            Vector2 right = rightStickAction != null ? ApplyRadialDeadzone(rightStickAction.ReadValue<Vector2>()) : Vector2.zero;
            return Vector2.ClampMagnitude(left + right, 1f);
        }

        private Vector2 ApplyRadialDeadzone(Vector2 raw)
        {
            float magnitude = raw.magnitude;
            if (magnitude <= gamepadStickDeadzone)
            {
                return Vector2.zero;
            }

            float rescaled = Mathf.Clamp01((magnitude - gamepadStickDeadzone) / Mathf.Max(0.0001f, 1f - gamepadStickDeadzone));
            return (raw / magnitude) * rescaled;
        }

        private static Vector2 ClampToScreen(Vector2 pos)
        {
            return new Vector2(
                Mathf.Clamp(pos.x, 0f, Mathf.Max(0f, Screen.width)),
                Mathf.Clamp(pos.y, 0f, Mathf.Max(0f, Screen.height))
            );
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
            float stickHoldTimer = 0f;

            while (!ct.IsCancellationRequested)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, ct);

                float signedStickX = CurrentStickInput.x * direction;
                if (signedStickX >= stickSwipeThreshold)
                {
                    stickHoldTimer += Time.unscaledDeltaTime;
                    if (stickHoldTimer >= stickSwipeHoldSeconds)
                    {
                        return;
                    }
                }
                else
                {
                    stickHoldTimer = 0f;
                }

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
