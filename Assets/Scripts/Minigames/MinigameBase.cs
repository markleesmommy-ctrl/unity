using System;
using System.Threading;
using Cysharp.Threading.Tasks;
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

        protected abstract void OnInitialize();
        protected abstract UniTask OnPlayAsync(CancellationToken ct);
        protected virtual void OnStop() { }

        protected void ReportProgress(int current, int target)
        {
            OnProgressChanged?.Invoke(current, target);
        }
    }
}
