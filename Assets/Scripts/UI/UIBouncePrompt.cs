using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Gives a UI prompt a subtle periodic bounce (scale pop + small vertical hop) every few seconds using PrimeTween.
    /// Automatically starts when enabled and cleans up when disabled/destroyed.
    /// </summary>
    public class UIBouncePrompt : MonoBehaviour
    {
        [Header("Timing")]
        [SerializeField] private float initialDelay = 0.8f;
        [SerializeField] private float intervalSeconds = 2.5f;

        [Header("Bounce Feel")]
        [SerializeField] private float scaleMultiplier = 1.08f;
        [SerializeField] private float hopPixelsY = 14f;
        [SerializeField] private float upDuration = 0.18f;
        [SerializeField] private float downDuration = 0.28f;

        private RectTransform rectTransform;
        private Vector3 baseScale;
        private Vector2 baseAnchoredPos;
        private bool hasCapturedBase;
        private CancellationTokenSource loopCts;
        private Sequence activeBounce;

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            CaptureBaseTransform();
        }

        private void OnEnable()
        {
            CaptureBaseTransform();
            ResetTransform();
            StartBounceLoop();
        }

        private void OnDisable()
        {
            StopBounceLoop();
            ResetTransform();
        }

        private void OnDestroy()
        {
            StopBounceLoop();
        }

        private void CaptureBaseTransform()
        {
            if (hasCapturedBase)
            {
                return;
            }

            baseScale = transform.localScale;
            if (rectTransform != null)
            {
                baseAnchoredPos = rectTransform.anchoredPosition;
            }

            hasCapturedBase = true;
        }

        private void StartBounceLoop()
        {
            StopBounceLoop();
            loopCts = new CancellationTokenSource();
            BounceLoopAsync(loopCts.Token).Forget();
        }

        private void StopBounceLoop()
        {
            if (activeBounce.isAlive)
            {
                activeBounce.Stop();
            }

            if (loopCts != null)
            {
                loopCts.Cancel();
                loopCts.Dispose();
                loopCts = null;
            }
        }

        private void ResetTransform()
        {
            if (!hasCapturedBase)
            {
                return;
            }

            transform.localScale = baseScale;
            if (rectTransform != null)
            {
                rectTransform.anchoredPosition = baseAnchoredPos;
            }
        }

        private async UniTaskVoid BounceLoopAsync(CancellationToken ct)
        {
            try
            {
                if (initialDelay > 0f)
                {
                    await UniTask.Delay((int)(initialDelay * 1000f), ignoreTimeScale: true, cancellationToken: ct);
                }

                while (!ct.IsCancellationRequested)
                {
                    await PlaySingleBounceAsync(ct);

                    if (intervalSeconds > 0f)
                    {
                        await UniTask.Delay((int)(intervalSeconds * 1000f), ignoreTimeScale: true, cancellationToken: ct);
                    }
                    else
                    {
                        await UniTask.Yield(PlayerLoopTiming.Update, ct);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected when disabled or destroyed
            }
        }

        private async UniTask PlaySingleBounceAsync(CancellationToken ct)
        {
            if (activeBounce.isAlive)
            {
                activeBounce.Stop();
            }

            Vector3 peakScale = baseScale * scaleMultiplier;

            if (rectTransform != null)
            {
                activeBounce = Sequence.Create(useUnscaledTime: true)
                    .Group(Tween.Scale(transform, baseScale, peakScale, upDuration, Ease.OutQuad, useUnscaledTime: true))
                    .Group(Tween.UIAnchoredPositionY(rectTransform, baseAnchoredPos.y, baseAnchoredPos.y + hopPixelsY, upDuration, Ease.OutQuad, useUnscaledTime: true))
                    .Chain(Tween.Scale(transform, peakScale, baseScale, downDuration, Ease.OutBack, useUnscaledTime: true))
                    .Group(Tween.UIAnchoredPositionY(rectTransform, baseAnchoredPos.y + hopPixelsY, baseAnchoredPos.y, downDuration, Ease.OutBack, useUnscaledTime: true));
            }
            else
            {
                activeBounce = Sequence.Create(useUnscaledTime: true)
                    .Chain(Tween.Scale(transform, baseScale, peakScale, upDuration, Ease.OutQuad, useUnscaledTime: true))
                    .Chain(Tween.Scale(transform, peakScale, baseScale, downDuration, Ease.OutBack, useUnscaledTime: true));
            }

            using (ct.Register(() =>
            {
                if (activeBounce.isAlive)
                {
                    activeBounce.Stop();
                }
            }))
            {
                await activeBounce;
            }
        }
    }
}
