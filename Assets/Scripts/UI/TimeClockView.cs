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
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("PrimeTween Timings")]
        [SerializeField] private float rotateDuration = 0.85f;
        [SerializeField] private Ease rotateEase = Ease.OutBounce;
        [SerializeField] private float fadeDuration = 0.35f;

        private float currentAngleZ;

        private void Awake()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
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
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }

            gameObject.SetActive(false);
        }

        public async UniTask HideAsync(CancellationToken ct)
        {
            if (canvasGroup != null && gameObject.activeSelf)
            {
                await Tween.Alpha(canvasGroup, canvasGroup.alpha, 0f, fadeDuration, Ease.InCubic, useUnscaledTime: true)
                    .SetCancellationToken(ct);
            }

            gameObject.SetActive(false);
        }
    }
}
