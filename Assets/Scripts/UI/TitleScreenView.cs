using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    public class TitleScreenView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private float fadeDuration = 0.3f;

        public void ShowImmediate()
        {
            gameObject.SetActive(true);
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.blocksRaycasts = true;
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
            gameObject.SetActive(true);
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.blocksRaycasts = true;
                await Tween.Alpha(canvasGroup, 1f, fadeDuration).SetCancellationToken(ct);
            }
        }

        public async UniTask HideAsync(CancellationToken ct)
        {
            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = false;
                await Tween.Alpha(canvasGroup, 0f, fadeDuration).SetCancellationToken(ct);
            }

            gameObject.SetActive(false);
        }
    }
}
