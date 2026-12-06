using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Shared lifecycle contract for all stage minigames.
    /// GameManager calls Initialize(...) behind the transition video, then awaits PlayAsync(ct)
    /// once the tutorial fades out.
    /// </summary>
    public abstract class MinigameBase : MonoBehaviour
    {
        [Header("Stage Progress UI (Inside Stage Prefab)")]
        [SerializeField] private TMP_Text progressText;

        public event Action<int, int> OnProgressChanged;

        protected StageConfig Config { get; private set; }
        protected CursorInputService Input { get; private set; }
        protected bool IsPlaying { get; private set; }

        public void Initialize(StageConfig config, CursorInputService input)
        {
            Config = config;
            Input = input;
            IsPlaying = false;
            OnInitialize();

            if (config != null)
            {
                UpdateStageProgressText(0, config.targetCount);
            }
        }

        public async UniTask PlayAsync(CancellationToken ct)
        {
            IsPlaying = true;
            try
            {
                await OnPlayAsync(ct);
            }
            finally
            {
                IsPlaying = false;
                OnStop();
            }
        }

        public void SetProgressVisible(bool visible)
        {
            if (progressText != null)
            {
                progressText.gameObject.SetActive(visible);
            }
        }

        protected abstract void OnInitialize();
        protected abstract UniTask OnPlayAsync(CancellationToken ct);
        protected virtual void OnStop() { }

        protected void ReportProgress(int current, int target)
        {
            UpdateStageProgressText(current, target);
            OnProgressChanged?.Invoke(current, target);
        }

        private void UpdateStageProgressText(int current, int target)
        {
            if (progressText == null)
            {
                return;
            }

            string format = Config != null && !string.IsNullOrEmpty(Config.progressFormat)
                ? Config.progressFormat
                : "{0} / {1}";

            progressText.text = string.Format(format, current, target);
        }
    }
}
