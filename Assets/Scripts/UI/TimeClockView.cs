using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Controls the pocket-watch clock prefab shown on Title and Stage Cleared screens.
    /// Rotates smoothly to each stage's configured target Z angle via PrimeTween before the portal transition.
    /// </summary>
    public class TimeClockView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private RectTransform clockRotator;
        [SerializeField] private RectTransform clockArmHinge;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Canvas clockCanvas;

        [Header("Layering")]
        [SerializeField] private int travelSortingOrder = 111;

        [Header("PrimeTween Timings")]
        [SerializeField] private float rotateDuration = 0.85f;
        [SerializeField] private Ease rotateEase = Ease.OutBounce;
        [SerializeField] private float fadeDuration = 0.35f;

        public float RotateDuration => rotateDuration;

        [Header("PrimeTween Travel Shake")]
        [SerializeField] private Vector3 travelShakeStrength = new Vector3(14f, 14f, 0f);
        [SerializeField] private float travelShakeFrequency = 22f;
        [SerializeField] private float travelShakeCycleDuration = 10f;

        [Header("Travel Arm Spin")]
        [Tooltip("Degrees per second during time travel. Negative = clockwise, positive = counter-clockwise.")]
        [SerializeField] private float armSpinSpeed = -720f;
        [Tooltip("Seconds to ramp spin speed up/down when time travel starts or ends.")]
        [SerializeField] private float armSpinRampDuration = 0.25f;

        private float currentAngleZ;
        private int defaultSortingOrder = 103;
        private Vector2 clockRestAnchoredPosition;
        private bool isShaking;
        private Tween travelShakeTween;
        private bool isArmSpinning;
        private float currentArmSpinSpeed;

        private void Awake()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            if (clockCanvas == null)
            {
                clockCanvas = GetComponent<Canvas>();
            }

            if (clockCanvas != null)
            {
                defaultSortingOrder = clockCanvas.sortingOrder;
            }
        }

        private void Update()
        {
            if (clockArmHinge == null)
            {
                return;
            }

            float targetSpeed = isArmSpinning ? armSpinSpeed : 0f;
            if (!Mathf.Approximately(currentArmSpinSpeed, targetSpeed))
            {
                float maxDelta = armSpinRampDuration > 0f
                    ? Mathf.Abs(armSpinSpeed) / armSpinRampDuration * Time.unscaledDeltaTime
                    : float.MaxValue;
                currentArmSpinSpeed = Mathf.MoveTowards(currentArmSpinSpeed, targetSpeed, maxDelta);
            }

            if (!Mathf.Approximately(currentArmSpinSpeed, 0f))
            {
                clockArmHinge.Rotate(0f, 0f, currentArmSpinSpeed * Time.unscaledDeltaTime, Space.Self);
            }
        }

        private void OnDisable()
        {
            StopTravelShake();
            StopArmSpin(immediate: true);
        }

        private void OnDestroy()
        {
            StopTravelShake();
            StopArmSpin(immediate: true);
        }

        public void SetAboveTransition(bool above)
        {
            if (clockCanvas == null)
            {
                clockCanvas = GetComponent<Canvas>();
            }

            if (clockCanvas != null)
            {
                clockCanvas.overrideSorting = true;
                clockCanvas.sortingOrder = above ? travelSortingOrder : defaultSortingOrder;
            }
        }

        public void StartTravelShake()
        {
            StartArmSpin();

            if (clockRotator == null)
            {
                return;
            }

            StopShakeOnly();
            clockRestAnchoredPosition = clockRotator.anchoredPosition;
            isShaking = true;

            travelShakeTween = Tween.ShakeLocalPosition(
                clockRotator,
                strength: travelShakeStrength,
                duration: travelShakeCycleDuration,
                frequency: travelShakeFrequency,
                enableFalloff: false,
                cycles: -1,
                useUnscaledTime: true
            );
        }

        public void StopTravelShake()
        {
            StopShakeOnly();
            StopArmSpin(immediate: false);
        }

        public void StartArmSpin()
        {
            isArmSpinning = true;
        }

        public void StopArmSpin(bool immediate = false)
        {
            isArmSpinning = false;
            if (immediate)
            {
                currentArmSpinSpeed = 0f;
            }
        }

        private void StopShakeOnly()
        {
            if (travelShakeTween.isAlive)
            {
                travelShakeTween.Stop();
            }

            if (isShaking)
            {
                isShaking = false;
                if (clockRotator != null)
                {
                    clockRotator.anchoredPosition = clockRestAnchoredPosition;
                }
            }
        }

        public void SetAngleImmediate(float angleZ)
        {
            currentAngleZ = angleZ;
            if (clockRotator != null)
            {
                clockRotator.localEulerAngles = new Vector3(0f, 0f, angleZ);
            }
        }

        public void ShowImmediate(float angleZ)
        {
            SetAngleImmediate(angleZ);
            gameObject.SetActive(true);
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
            }
        }

        public async UniTask ShowAsync(CancellationToken ct)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }

            gameObject.SetActive(true);

            if (canvasGroup != null)
            {
                await Tween.Alpha(canvasGroup, 0f, 1f, fadeDuration, Ease.OutCubic, useUnscaledTime: true)
                    .SetCancellationToken(ct);
            }
        }

        public async UniTask ShowAtAngleAsync(float angleZ, CancellationToken ct)
        {
            SetAngleImmediate(angleZ);
            await ShowAsync(ct);
        }

        /// <summary>
        /// Smoothly rotates the clock dial/crown to the target Z angle using PrimeTween.
        /// </summary>
        public async UniTask RotateToAngleAsync(float targetAngleZ, CancellationToken ct)
        {
            if (clockRotator == null)
            {
                currentAngleZ = targetAngleZ;
                return;
            }

            Vector3 startEuler = new Vector3(0f, 0f, currentAngleZ);
            Vector3 endEuler = new Vector3(0f, 0f, targetAngleZ);
            currentAngleZ = targetAngleZ;

            await Tween.LocalEulerAngles(clockRotator, startEuler, endEuler, rotateDuration, rotateEase, useUnscaledTime: true)
                .SetCancellationToken(ct);
        }

        public void HideImmediate()
        {
            StopTravelShake();
            StopArmSpin(immediate: true);
            SetAboveTransition(false);

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }

            gameObject.SetActive(false);
        }

        public UniTask HideAsync(CancellationToken ct)
        {
            return HideAsync(fadeDuration, Ease.InCubic, ct);
        }

        public async UniTask HideAsync(float duration, Ease ease, CancellationToken ct)
        {
            if (canvasGroup != null && gameObject.activeSelf)
            {
                await Tween.Alpha(canvasGroup, canvasGroup.alpha, 0f, duration, ease, useUnscaledTime: true)
                    .SetCancellationToken(ct);
            }

            gameObject.SetActive(false);
        }
    }
}
