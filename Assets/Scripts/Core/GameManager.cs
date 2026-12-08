using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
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
        [SerializeField] private GameObject titleBackgroundPrefab;

        [Header("Core Services")]
        [SerializeField] private CursorInputService cursorInput;
        [SerializeField] private VideoOverlayService transitionVideo;
        [SerializeField] private AudioManager audioManager;

        [Header("UI Views")]
        [SerializeField] private Transform uiCanvasRoot;
        [SerializeField] private TitleScreenView titleScreen;
        [SerializeField] private GameHUDView gameHUD;
        [SerializeField] private TutorialPanelView tutorialPanel;
        [SerializeField] private EndScreenView endScreen;
        [SerializeField] private TimeClockView timeClockPrefab;
        [SerializeField] private float titleClockAngleZ = 0f;

        [Header("Navigation Timing")]
        [SerializeField] private float titleSwipeCooldown = 0.4f;
        [SerializeField] private float clearedSwipeCooldown = 0.8f;
        [SerializeField] private float endSwipeCooldown = 0.8f;
        [SerializeField] private float levelEnteredDelayAfterArrive = 2.5f;
        [Tooltip("Normalized delay (0..1) into the clock rotation before starting the travel animation. 0 = instant on swipe, 1 = after clock finishes rotating.")]
        [Range(0f, 1f)]
        [SerializeField] private float travelStartNormalizedDelay = 0.5f;

        [Header("Debug")]
        [Tooltip("-1 = start normally at Title. 0..N-1 = jump directly into that stage index on play.")]
        [SerializeField] private int debugStartStageIndex = -1;

        private MinigameBase activeMinigame;
        private GameObject activeTitleBackground;
        private TimeClockView activeTimeClock;
        private AudioManager Audio => audioManager != null ? audioManager : AudioManager.Instance;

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
            SpawnTitleBackground();
            Audio?.StopLoopSfx();
            Audio?.StopTransitionSfx();
            Audio?.PlayAmbience(SoundId.MainMenuBGM);

            gameHUD?.Hide();
            tutorialPanel?.HideImmediate();
            endScreen?.HideImmediate();

            EnsureTimeClock();

            UniTask titleTask = titleScreen != null ? titleScreen.ShowAsync(ct) : UniTask.CompletedTask;
            UniTask clockTask = activeTimeClock != null ? activeTimeClock.ShowAtAngleAsync(titleClockAngleZ, ct) : UniTask.CompletedTask;
            await UniTask.WhenAll(titleTask, clockTask);

            if (cursorInput != null)
            {
                // Title screen uses Swipe Left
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

            // 1. Start rotating the pocket-watch clock to this stage's angle, then wait
            //    for travelStartNormalizedDelay (0 = instant, 1 = after rotation finishes) before starting travel anim.
            CurrentState = GameState.Transitioning;
            EnsureTimeClock();
            UniTask rotateTask = UniTask.CompletedTask;
            if (activeTimeClock != null && activeTimeClock.gameObject.activeSelf)
            {
                Audio?.PlaySfx(SoundId.ClockRotate);
                rotateTask = activeTimeClock.RotateToAngleAsync(config.clockTargetAngleZ, ct);

                if (travelStartNormalizedDelay >= 1f)
                {
                    await rotateTask;
                    rotateTask = UniTask.CompletedTask;
                }
                else if (travelStartNormalizedDelay > 0f)
                {
                    float delaySeconds = activeTimeClock.RotateDuration * travelStartNormalizedDelay;
                    if (delaySeconds > 0f)
                    {
                        await UniTask.Delay(TimeSpan.FromSeconds(delaySeconds), ignoreTimeScale: true, cancellationToken: ct);
                    }
                }
            }

            // 2. Transition video covers screen while we swap stage prefab + UI behind it.
            //    Clock stays visible ABOVE the travel animation and starts shaking as soon as the travel anim starts.
            bool arriveHandled = false;
            UniTask clockFadeOutTask = UniTask.CompletedTask;

            void HandleTravelStarted()
            {
                if (activeTimeClock != null)
                {
                    if (!activeTimeClock.gameObject.activeSelf)
                    {
                        activeTimeClock.ShowImmediate(config.clockTargetAngleZ);
                    }

                    activeTimeClock.SetAboveTransition(true);
                    activeTimeClock.StartTravelShake();
                }

                Audio?.PlayTransitionSfx(config.portalSound);
            }

            void HandleTravelFinished()
            {
                if (arriveHandled)
                {
                    return;
                }

                arriveHandled = true;
                Audio?.StopTransitionSfx();
                Audio?.PlaySfx(SoundId.PortalArrive);
                PlayDelayedSfxAsync(SoundId.LevelEntered, levelEnteredDelayAfterArrive, ct).Forget();

                if (activeTimeClock != null)
                {
                    activeTimeClock.StopTravelShake();
                    if (transitionVideo != null)
                    {
                        clockFadeOutTask = activeTimeClock.HideAsync(
                            transitionVideo.FadeOutDuration,
                            transitionVideo.FadeOutEase,
                            ct
                        );
                    }
                    else
                    {
                        clockFadeOutTask = activeTimeClock.HideAsync(ct);
                    }
                }
            }

            try
            {
                if (transitionVideo != null)
                {
                    await transitionVideo.PlayAndSwapAsync(
                        config.introTransitionVideo,
                        onScreenCovered: () => SetupStageBehindTransition(config),
                        ct,
                        onVideoStarted: HandleTravelStarted,
                        onVideoFinished: HandleTravelFinished
                    );
                    await UniTask.WhenAll(clockFadeOutTask, rotateTask);
                }
                else
                {
                    HandleTravelStarted();
                    SetupStageBehindTransition(config);
                    HandleTravelFinished();
                    await UniTask.WhenAll(clockFadeOutTask, rotateTask);
                }
            }
            finally
            {
                Audio?.StopTransitionSfx();
                if (activeTimeClock != null)
                {
                    activeTimeClock.StopTravelShake();
                    activeTimeClock.SetAboveTransition(false);
                    if (activeTimeClock.gameObject.activeSelf)
                    {
                        activeTimeClock.HideImmediate();
                    }
                }
            }

            // 3. Tutorial Panel
            CurrentState = GameState.Tutorial;
            if (tutorialPanel != null)
            {
                await tutorialPanel.WaitDismissAndFadeAsync(cursorInput, ct);
            }

            // 4. Active Minigame
            CurrentState = GameState.Playing;
            if (activeMinigame != null)
            {
                await activeMinigame.PlayAsync(ct);
            }

            // 5. Stage Cleared Screen -> play cleared SFX, fade Cleared UI + bring Clock back, wait for Swipe Right
            CurrentState = GameState.StageCleared;
            Audio?.PlaySfx(SoundId.LevelCleared);

            UniTask hudClearedTask = gameHUD != null ? gameHUD.ShowClearedAsync(config, ct) : UniTask.CompletedTask;
            UniTask clockClearedTask = activeTimeClock != null ? activeTimeClock.ShowAtAngleAsync(config.clockTargetAngleZ, ct) : UniTask.CompletedTask;
            await UniTask.WhenAll(hudClearedTask, clockClearedTask);

            if (cursorInput != null)
            {
                // Stage Cleared uses Swipe Right
                await cursorInput.WaitForSwipeRightAsync(ct, clearedSwipeCooldown);
            }
        }

        private void SetupStageBehindTransition(StageConfig config)
        {
            titleScreen?.HideImmediate();
            endScreen?.HideImmediate();
            ClearTitleBackground();
            ClearActiveStage();

            Audio?.StopLoopSfx();
            Audio?.PlayAmbience(config.ambienceSound);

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
            Audio?.StopLoopSfx();
            Audio?.StopTransitionSfx();
            Audio?.PlayAmbience(SoundId.MainMenuBGM);

            // Keep Stage 3's background scene visible behind EndScreen, but disable the minigame & its progress text
            if (activeMinigame != null)
            {
                activeMinigame.SetProgressVisible(false);
                activeMinigame.enabled = false;
            }

            tutorialPanel?.HideImmediate();

            UniTask hideHudTask = gameHUD != null
                ? gameHUD.FadeOutClearedAndHideAsync(0.45f, ct)
                : UniTask.CompletedTask;

            UniTask hideClockTask = activeTimeClock != null
                ? activeTimeClock.HideAsync(ct)
                : UniTask.CompletedTask;

            UniTask showEndTask = endScreen != null
                ? endScreen.ShowAsync(ct)
                : UniTask.CompletedTask;

            await UniTask.WhenAll(hideHudTask, hideClockTask, showEndTask);

            if (cursorInput != null)
            {
                // End Screen uses Swipe Right
                await cursorInput.WaitForSwipeRightAsync(ct, endSwipeCooldown);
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

        private async UniTaskVoid PlayDelayedSfxAsync(SoundId id, float delaySeconds, CancellationToken ct)
        {
            try
            {
                if (delaySeconds > 0f)
                {
                    await UniTask.Delay((int)(delaySeconds * 1000f), ignoreTimeScale: true, cancellationToken: ct);
                }

                Audio?.PlaySfx(id);
            }
            catch (OperationCanceledException)
            {
                // Stage or game cancelled before delayed SFX fired
            }
        }

        private void EnsureTimeClock()
        {
            if (activeTimeClock != null || timeClockPrefab == null)
            {
                return;
            }

            activeTimeClock = Instantiate(timeClockPrefab, uiCanvasRoot);
            activeTimeClock.name = "TimeClock";
            activeTimeClock.HideImmediate();
        }

        private void SpawnTitleBackground()
        {
            ClearTitleBackground();
            if (titleBackgroundPrefab != null)
            {
                activeTitleBackground = Instantiate(titleBackgroundPrefab, stageContainer);
                activeTitleBackground.name = "TitleBackground";
            }
        }

        private void ClearTitleBackground()
        {
            if (activeTitleBackground != null)
            {
                Destroy(activeTitleBackground);
                activeTitleBackground = null;
            }
        }

        private void HideAllUI()
        {
            titleScreen?.HideImmediate();
            gameHUD?.Hide();
            tutorialPanel?.HideImmediate();
            endScreen?.HideImmediate();
            activeTimeClock?.HideImmediate();
        }
    }
}
