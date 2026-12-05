using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Owns the full game state machine:
    /// Title -> (Transition -> Tutorial -> Playing -> StageCleared) x N -> EndScreen -> Title
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        [Header("Stage List (Ordered)")]
        [SerializeField] private StageConfig[] stages;
        [SerializeField] private Transform stageContainer;

        [Header("Core Services")]
        [SerializeField] private CursorInputService cursorInput;
        [SerializeField] private VideoOverlayService transitionVideo;
        [SerializeField] private AudioSource ambienceAudioSource;

        [Header("UI Views")]
        [SerializeField] private TitleScreenView titleScreen;
        [SerializeField] private GameHUDView gameHUD;
        [SerializeField] private TutorialPanelView tutorialPanel;
        [SerializeField] private EndScreenView endScreen;

        [Header("Navigation Timing")]
        [SerializeField] private float titleSwipeCooldown = 0.4f;
        [SerializeField] private float clearedSwipeCooldown = 0.8f;
        [SerializeField] private float endSwipeCooldown = 0.8f;

        [Header("Debug")]
        [Tooltip("-1 = start normally at Title. 0..N-1 = jump directly into that stage index on play.")]
        [SerializeField] private int debugStartStageIndex = -1;

        private MinigameBase activeMinigame;

        public GameState CurrentState { get; private set; } = GameState.Title;
        public int CurrentStageIndex { get; private set; } = -1;

        private void Start()
        {
            RunGameLoopAsync(this.GetCancellationTokenOnDestroy()).Forget();
        }

        private async UniTaskVoid RunGameLoopAsync(CancellationToken ct)
        {
            try
            {
                HideAllUI();

                // Optional quick-jump into a specific stage during development
                if (debugStartStageIndex >= 0 && stages != null && debugStartStageIndex < stages.Length)
                {
                    await RunStagesFromIndexAsync(debugStartStageIndex, ct);
                }

                while (!ct.IsCancellationRequested)
                {
                    // 1. Title Screen
                    await ShowTitleAndWaitStartAsync(ct);

                    // 2. All configured stages in sequence
                    await RunStagesFromIndexAsync(0, ct);

                    // 3. End Screen -> Swipe Left back to Title
                    await ShowEndScreenAndWaitRestartAsync(ct);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected when exiting Play Mode or destroying GameManager
            }
        }

        private async UniTask ShowTitleAndWaitStartAsync(CancellationToken ct)
        {
            CurrentState = GameState.Title;
            CurrentStageIndex = -1;
            ClearActiveStage();
            StopAmbience();

            gameHUD?.Hide();
            tutorialPanel?.HideImmediate();
            endScreen?.HideImmediate();

            if (titleScreen != null)
            {
                await titleScreen.ShowAsync(ct);
            }

            if (cursorInput != null)
            {
                await cursorInput.WaitForSwipeLeftAsync(ct, titleSwipeCooldown);
            }
        }

        private async UniTask RunStagesFromIndexAsync(int startIndex, CancellationToken ct)
        {
            if (stages == null || stages.Length == 0)
            {
                Debug.LogWarning("[GameManager] No StageConfig assets assigned!");
                return;
            }

            for (int i = startIndex; i < stages.Length; i++)
            {
                CurrentStageIndex = i;
                await RunSingleStageAsync(stages[i], ct);
            }
        }

        private async UniTask RunSingleStageAsync(StageConfig config, CancellationToken ct)
        {
            if (config == null)
            {
                Debug.LogWarning($"[GameManager] StageConfig at index {CurrentStageIndex} is null.");
                return;
            }

            // 1. Transition video covers screen while we swap stage prefab + UI behind it
            CurrentState = GameState.Transitioning;
            if (transitionVideo != null)
            {
                await transitionVideo.PlayAndSwapAsync(
                    config.introTransitionVideo,
                    onScreenCovered: () => SetupStageBehindTransition(config),
                    ct
                );
            }
            else
            {
                SetupStageBehindTransition(config);
            }

            // 2. Tutorial Panel -> wait for cursor movement to dismiss & fade out
            CurrentState = GameState.Tutorial;
            if (tutorialPanel != null)
            {
                await tutorialPanel.WaitDismissAndFadeAsync(cursorInput, ct);
            }

            // 3. Active Minigame
            CurrentState = GameState.Playing;
            if (activeMinigame != null)
            {
                await activeMinigame.PlayAsync(ct);
            }

            // 4. Stage Cleared Screen -> keep gameplay UI visible, fade Cleared UI in, wait for Swipe Left
            CurrentState = GameState.StageCleared;
            if (gameHUD != null)
            {
                await gameHUD.ShowClearedAsync(config, ct);
            }

            if (cursorInput != null)
            {
                await cursorInput.WaitForSwipeLeftAsync(ct, clearedSwipeCooldown);
            }
        }

        private void SetupStageBehindTransition(StageConfig config)
        {
            titleScreen?.HideImmediate();
            endScreen?.HideImmediate();
            ClearActiveStage();

            PlayAmbience(config.ambienceClip);

            if (config.stagePrefab != null)
            {
                activeMinigame = Instantiate(config.stagePrefab, stageContainer);
                activeMinigame.OnProgressChanged += HandleMinigameProgress;
                activeMinigame.Initialize(config, cursorInput);
            }
            else
            {
                Debug.LogWarning($"[GameManager] StageConfig '{config.name}' has no stagePrefab assigned.");
            }

            gameHUD?.ShowPlaying(config);
            tutorialPanel?.Show(config.tutorialSprite);
        }

        private async UniTask ShowEndScreenAndWaitRestartAsync(CancellationToken ct)
        {
            CurrentState = GameState.EndScreen;
            ClearActiveStage();
            StopAmbience();

            gameHUD?.Hide();
            tutorialPanel?.HideImmediate();

            if (endScreen != null)
            {
                await endScreen.ShowAsync(ct);
            }

            if (cursorInput != null)
            {
                await cursorInput.WaitForSwipeLeftAsync(ct, endSwipeCooldown);
            }

            if (endScreen != null)
            {
                await endScreen.HideAsync(ct);
            }
        }

        private void HandleMinigameProgress(int current, int target)
        {
            gameHUD?.UpdateProgress(current, target);
        }

        private void ClearActiveStage()
        {
            if (activeMinigame == null)
            {
                return;
            }

            activeMinigame.OnProgressChanged -= HandleMinigameProgress;
            Destroy(activeMinigame.gameObject);
            activeMinigame = null;
        }

        private void PlayAmbience(AudioClip clip)
        {
            if (ambienceAudioSource == null)
            {
                return;
            }

            if (clip == null)
            {
                ambienceAudioSource.Stop();
                ambienceAudioSource.clip = null;
                return;
            }

            if (ambienceAudioSource.clip != clip || !ambienceAudioSource.isPlaying)
            {
                ambienceAudioSource.clip = clip;
                ambienceAudioSource.loop = true;
                ambienceAudioSource.Play();
            }
        }

        private void StopAmbience()
        {
            if (ambienceAudioSource != null)
            {
                ambienceAudioSource.Stop();
                ambienceAudioSource.clip = null;
            }
        }

        private void HideAllUI()
        {
            titleScreen?.HideImmediate();
            gameHUD?.Hide();
            tutorialPanel?.HideImmediate();
            endScreen?.HideImmediate();
        }
    }
}
