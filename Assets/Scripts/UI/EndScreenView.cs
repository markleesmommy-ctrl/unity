using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    public class EndScreenView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private float fadeInDuration = 0.6f;
        [SerializeField] private float fadeOutDuration = 0.4f;

        private void Awake()
        {
            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }
        }

        public void HideImmediate()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = false;
            }

            gameObject.SetActive(false);
        }

        public async UniTask ShowAsync(CancellationToken ct)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = true;
            }

            gameObject.SetActive(true);

            if (canvasGroup != null)
            {
                await Tween.Alpha(canvasGroup, 0f, 1f, fadeInDuration, Ease.OutCubic, useUnscaledTime: true)
                    .SetCancellationToken(ct);
            }
        }

        public async UniTask HideAsync(CancellationToken ct)
        {
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = false;
                await Tween.Alpha(canvasGroup, canvasGroup.alpha, 0f, fadeOutDuration, Ease.InCubic, useUnscaledTime: true)
                    .SetCancellationToken(ct);
            }

            gameObject.SetActive(false);
        }
    }
}
