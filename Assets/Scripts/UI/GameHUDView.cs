using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamoProject
{
    /// <summary>
    /// Displays the two HUD versions per stage:
    /// 1) Playing (current level, objective) — stays visible even after stage clears
    /// 2) Cleared (stage lore/info + swipe-left prompt, fades in over the gameplay UI)
    /// </summary>
    public class GameHUDView : MonoBehaviour
    {
        [Header("Playing Version")]
        [SerializeField] private GameObject playingRoot;
        [SerializeField] private Image playingSpriteImage;
        [SerializeField] private TMP_Text levelTitleText;
        [SerializeField] private TMP_Text objectiveText;
        [SerializeField] private TMP_Text progressText;

        [Header("Cleared Version")]
        [SerializeField] private GameObject clearedRoot;
        [SerializeField] private CanvasGroup clearedCanvasGroup;
        [SerializeField] private Image clearedSpriteImage;
        [SerializeField] private Image clearedPromptImage;
        [SerializeField] private float clearedFadeInDuration = 0.4f;

        private StageConfig activeConfig;

        public void ShowPlaying(StageConfig config)
        {
            activeConfig = config;
            gameObject.SetActive(true);

            if (playingRoot != null)
            {
                playingRoot.SetActive(true);
            }

            if (clearedRoot != null)
            {
                clearedRoot.SetActive(false);
            }

            if (clearedCanvasGroup != null)
            {
                clearedCanvasGroup.alpha = 1f;
            }

            if (config == null)
            {
                return;
            }

            if (playingSpriteImage != null && config.playingUISprite != null)
            {
                playingSpriteImage.sprite = config.playingUISprite;
            }

            if (levelTitleText != null)
            {
                levelTitleText.text = config.eraTitle;
            }

            if (objectiveText != null)
            {
                objectiveText.text = config.objectiveText;
            }

            UpdateProgress(0, config.targetCount);
        }

        public void UpdateProgress(int current, int target)
        {
            if (progressText == null)
            {
                return;
            }

            string format = activeConfig != null && !string.IsNullOrEmpty(activeConfig.progressFormat)
                ? activeConfig.progressFormat
                : "{0} / {1}";

            progressText.text = string.Format(format, current, target);
        }

        public async UniTask ShowClearedAsync(StageConfig config, CancellationToken ct)
        {
            activeConfig = config;
            gameObject.SetActive(true);

            if (clearedSpriteImage != null && config != null && config.clearedUISprite != null)
            {
                clearedSpriteImage.sprite = config.clearedUISprite;
            }

            if (clearedPromptImage != null && config != null && config.clearedPromptSprite != null)
            {
                clearedPromptImage.sprite = config.clearedPromptSprite;
            }

            if (clearedRoot != null)
            {
                clearedRoot.SetActive(true);
            }

            if (clearedCanvasGroup != null)
            {
                clearedCanvasGroup.alpha = 0f;
                await Tween.Alpha(clearedCanvasGroup, 1f, clearedFadeInDuration).SetCancellationToken(ct);
            }
        }

        public async UniTask FadeOutClearedAndHideAsync(float duration, CancellationToken ct)
        {
            if (playingRoot != null)
            {
                playingRoot.SetActive(false);
            }

            if (clearedCanvasGroup != null && clearedRoot != null && clearedRoot.activeSelf)
            {
                await Tween.Alpha(clearedCanvasGroup, clearedCanvasGroup.alpha, 0f, duration, Ease.InOutCubic, useUnscaledTime: true)
                    .SetCancellationToken(ct);
            }

            Hide();
        }

        public void Hide()
        {
            if (playingRoot != null)
            {
                playingRoot.SetActive(false);
            }

            if (clearedRoot != null)
            {
                clearedRoot.SetActive(false);
            }

            gameObject.SetActive(false);
        }
    }
}
