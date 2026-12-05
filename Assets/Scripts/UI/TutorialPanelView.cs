using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;
using UnityEngine.UI;

namespace NamoProject
{
    /// <summary>
    /// Per-stage tutorial overlay that fades out once the player moves the cursor.
    /// </summary>
    public class TutorialPanelView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Image tutorialImage;

        [Header("Timing")]
        [SerializeField] private float dismissGraceDelay = 0.4f;
        [SerializeField] private float minMoveScreenFraction = 0.03f;
        [SerializeField] private float fadeOutDuration = 0.35f;

        public void Show(Sprite tutorialSprite)
        {
            if (tutorialImage != null && tutorialSprite != null)
            {
                tutorialImage.sprite = tutorialSprite;
            }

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

        public async UniTask WaitDismissAndFadeAsync(CursorInputService input, CancellationToken ct)
        {
            if (input != null)
            {
                await input.WaitForMovementAsync(ct, dismissGraceDelay, minMoveScreenFraction);
            }

            if (canvasGroup != null)
            {
                canvasGroup.blocksRaycasts = false;
                await Tween.Alpha(canvasGroup, 0f, fadeOutDuration).SetCancellationToken(ct);
            }

            gameObject.SetActive(false);
        }
    }
}
