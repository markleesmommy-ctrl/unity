using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;

namespace NamoProject
{
    /// <summary>
    /// Stage 1: Dig 3 holes by hovering with the shovel cursor.
    /// - Each hole grows through multiple dig levels.
    /// - Reaching max level pauses player control and plays a positioned seed-sowing video at that hole.
    /// - Once all holes are dug, prepares and plays all 3 tree-growing videos simultaneously in sync.
    /// </summary>
    public class DiggingMinigame : MinigameBase
    {
        [Header("Stage 1 References")]
        [SerializeField] private DigHoleSpot[] holeSpots;
        [SerializeField] private ShovelCursor shovelCursor;
        [Tooltip("Optional parallax ground transform (e.g. 1 foreground_0). Holes attach to it on init so they move in sync with the ground.")]
        [SerializeField] private Transform holeParallaxParent;

        [Header("World-Space Videos")]
        [SerializeField] private VideoClip seedSowingVideo;
        [SerializeField] private VideoClip treeGrowingVideo;
        [SerializeField] private bool hideShovelDuringVideo = true;

        private bool isInputLocked;
        private bool treesGrown;

        protected override void OnInitialize()
        {
            isInputLocked = true;
            treesGrown = false;

            if (holeSpots != null)
            {
                for (int i = 0; i < holeSpots.Length; i++)
                {
                    if (holeSpots[i] == null)
                    {
                        continue;
                    }

                    if (holeParallaxParent != null && holeSpots[i].transform.parent != holeParallaxParent)
                    {
                        holeSpots[i].transform.SetParent(holeParallaxParent, worldPositionStays: true);
                    }

                    holeSpots[i].ResetSpot();
                }
            }

            if (shovelCursor != null)
            {
                shovelCursor.SetState(ShovelState.Idle);
                shovelCursor.SetVisible(false);
            }
        }

        protected override async UniTask OnPlayAsync(CancellationToken ct)
        {
            int targetHoles = Config != null && Config.targetCount > 0
                ? Config.targetCount
                : (holeSpots != null ? holeSpots.Length : 3);

            if (holeSpots != null && holeSpots.Length > 0)
            {
                targetHoles = Mathf.Min(targetHoles, holeSpots.Length);
            }

            int completedHoles = 0;
            ReportProgress(completedHoles, targetHoles);

            isInputLocked = false;
            if (shovelCursor != null)
            {
                shovelCursor.SetVisible(true);
                shovelCursor.SetState(ShovelState.Idle);
            }

            // Main digging loop
            while (completedHoles < targetHoles && !ct.IsCancellationRequested)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, ct);

                if (isInputLocked || Input == null)
                {
                    continue;
                }

                Vector2 cursorWorldPos = Input.WorldPosition;
                float dt = Time.deltaTime;

                bool hoveringAnyHole = false;
                bool dugThisFrame = false;
                float maxHoverProgress = 0f;
                DigHoleSpot newlyCompletedHole = null;

                if (holeSpots != null)
                {
                    for (int i = 0; i < holeSpots.Length; i++)
                    {
                        DigHoleSpot spot = holeSpots[i];
                        if (spot == null || spot.IsDug)
                        {
                            continue;
                        }

                        bool isOver = spot.IsCursorOver(cursorWorldPos);
                        if (isOver)
                        {
                            hoveringAnyHole = true;
                        }

                        if (spot.TickDig(isOver, dt, out bool reachedMax))
                        {
                            dugThisFrame = true;
                            if (reachedMax)
                            {
                                newlyCompletedHole = spot;
                            }
                        }

                        if (spot.HoverProgress > maxHoverProgress)
                        {
                            maxHoverProgress = spot.HoverProgress;
                        }
                    }
                }

                shovelCursor?.SetDigProgress(maxHoverProgress);
                shovelCursor?.FollowCursor(cursorWorldPos, dt);

                // Update shovel state
                if (dugThisFrame)
                {
                    shovelCursor?.TriggerDugState(ct);
                }
                else if (shovelCursor != null)
                {
                    if (hoveringAnyHole)
                    {
                        if (shovelCursor.CurrentState != ShovelState.Dug)
                        {
                            shovelCursor.SetState(ShovelState.Digging);
                        }
                    }
                    else if (shovelCursor.CurrentState == ShovelState.Digging)
                    {
                        shovelCursor.SetState(ShovelState.Idle);
                    }
                }

                // If a hole reached max dig level, pause player control & play seed-sowing video there
                if (newlyCompletedHole != null)
                {
                    isInputLocked = true;
                    ResetAllHoleHovers();

                    if (shovelCursor != null)
                    {
                        shovelCursor.SetState(ShovelState.Idle);
                        if (hideShovelDuringVideo)
                        {
                            shovelCursor.SetVisible(false);
                        }
                    }

                    AudioManager.Instance?.PlaySfx(SoundId.Stage1_SeedSowing);
                    await newlyCompletedHole.PlaySeedSowingAsync(seedSowingVideo, ct);

                    completedHoles++;
                    AudioManager.Instance?.PlaySfx(SoundId.Stage1_ItemSuccess);
                    ReportProgress(completedHoles, targetHoles);

                    if (completedHoles < targetHoles)
                    {
                        if (shovelCursor != null && hideShovelDuringVideo)
                        {
                            shovelCursor.SetVisible(true);
                        }

                        isInputLocked = false;
                    }
                }
            }

            // Finale: prepare all 3 tree-growing videos in parallel, then play all simultaneously
            isInputLocked = true;
            if (shovelCursor != null)
            {
                shovelCursor.SetState(ShovelState.Idle);
                shovelCursor.SetVisible(false);
            }

            await PlayAllTreesSynchronizedAsync(ct);
            treesGrown = true;
        }

        protected override void OnStop()
        {
            isInputLocked = true;
            ResetAllHoleHovers();

            if (!treesGrown && holeSpots != null)
            {
                for (int i = 0; i < holeSpots.Length; i++)
                {
                    holeSpots[i]?.StopVideos();
                }
            }

            if (shovelCursor != null)
            {
                shovelCursor.SetState(ShovelState.Idle);
                shovelCursor.SetVisible(false);
            }
        }

        private async UniTask PlayAllTreesSynchronizedAsync(CancellationToken ct)
        {
            if (holeSpots == null || holeSpots.Length == 0 || treeGrowingVideo == null)
            {
                return;
            }

            var prepareTasks = new UniTask[holeSpots.Length];
            for (int i = 0; i < holeSpots.Length; i++)
            {
                prepareTasks[i] = holeSpots[i] != null
                    ? holeSpots[i].PrepareTreeAsync(treeGrowingVideo, ct)
                    : UniTask.CompletedTask;
            }

            await UniTask.WhenAll(prepareTasks);

            AudioManager.Instance?.PlaySfx(SoundId.Stage1_TreeGrowing);

            var playTasks = new UniTask[holeSpots.Length];
            for (int i = 0; i < holeSpots.Length; i++)
            {
                playTasks[i] = holeSpots[i] != null
                    ? holeSpots[i].PlayPreparedTreeAsync(ct, keepLastFrame: true)
                    : UniTask.CompletedTask;
            }

            await UniTask.WhenAll(playTasks);
        }

        private void ResetAllHoleHovers()
        {
            if (holeSpots == null)
            {
                return;
            }

            for (int i = 0; i < holeSpots.Length; i++)
            {
                holeSpots[i]?.ResetHoverOnly();
            }
        }
    }
}
