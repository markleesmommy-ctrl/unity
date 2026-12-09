using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Video;

namespace NamoProject
{
    /// <summary>
    /// World-space positioned video player (e.g., per-hole seed-sowing and tree-growing animations).
    /// Uses VideoRenderMode.MaterialOverride on its own MeshRenderer so multiple instances can play
    /// simultaneously at different positions without sharing or colliding on a RenderTexture.
    /// </summary>
    [RequireComponent(typeof(VideoPlayer))]
    public class WorldVideoPlayer : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private VideoPlayer videoPlayer;
        [SerializeField] private MeshRenderer quadRenderer;

        [Header("Material & 2D Sorting")]
        [SerializeField] private string texturePropertyName = "_BaseMap";
        [SerializeField] private string sortingLayerName = "Default";
        [SerializeField] private int sortingOrder = 10;

        [Header("Playback Safety")]
        [SerializeField] private float prepareTimeoutSeconds = 5f;
        [SerializeField] private float endGraceTimeoutSeconds = 1.0f;

        private void Reset()
        {
            videoPlayer = GetComponent<VideoPlayer>();
            quadRenderer = GetComponentInChildren<MeshRenderer>();
        }

        private void Awake()
        {
            if (videoPlayer == null)
            {
                videoPlayer = GetComponent<VideoPlayer>();
            }

            if (quadRenderer == null)
            {
                quadRenderer = GetComponentInChildren<MeshRenderer>();
            }

            ConfigurePlayer();
            HideVisual();
        }

        private void ConfigurePlayer()
        {
            if (videoPlayer != null)
            {
                videoPlayer.playOnAwake = false;
                videoPlayer.isLooping = false;
                videoPlayer.skipOnDrop = false;
                videoPlayer.waitForFirstFrame = true;
                videoPlayer.playbackSpeed = 1f;
                videoPlayer.renderMode = VideoRenderMode.MaterialOverride;
                videoPlayer.targetMaterialRenderer = quadRenderer;
                videoPlayer.targetMaterialProperty = texturePropertyName;

                bool hasAudio = videoPlayer.clip != null && videoPlayer.clip.audioTrackCount > 0;
                videoPlayer.audioOutputMode = hasAudio ? VideoAudioOutputMode.Direct : VideoAudioOutputMode.None;
            }

            if (quadRenderer != null)
            {
                quadRenderer.sortingLayerName = sortingLayerName;
                quadRenderer.sortingOrder = sortingOrder;
            }
        }

        /// <summary>
        /// Phase 1: Buffers the first frame so multiple WorldVideoPlayers can start in tight sync.
        /// </summary>
        public async UniTask PrepareAsync(VideoClip clip, CancellationToken ct)
        {
            if (clip == null || videoPlayer == null)
            {
                return;
            }

            videoPlayer.Stop();
            videoPlayer.clip = clip;
            ConfigurePlayer();

            bool isDone = false;
            void OnPrepared(VideoPlayer _) => isDone = true;
            void OnError(VideoPlayer _, string message)
            {
                Debug.LogError($"[WorldVideoPlayer] Video prepare error on '{name}': {message}");
                isDone = true;
            }

            videoPlayer.prepareCompleted += OnPrepared;
            videoPlayer.errorReceived += OnError;
            try
            {
                videoPlayer.Prepare();
                float elapsed = 0f;
                while (!isDone && !videoPlayer.isPrepared && !ct.IsCancellationRequested)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                    elapsed += Time.unscaledDeltaTime;
                    if (prepareTimeoutSeconds > 0f && elapsed >= prepareTimeoutSeconds)
                    {
                        Debug.LogWarning($"[WorldVideoPlayer] Video prepare timed out on '{name}' after {prepareTimeoutSeconds:F1}s.");
                        break;
                    }
                }
            }
            finally
            {
                videoPlayer.prepareCompleted -= OnPrepared;
                videoPlayer.errorReceived -= OnError;
            }
        }

        /// <summary>
        /// Phase 2: Plays an already-prepared clip and awaits completion.
        /// Guards against Unity WebM/VP8 VideoPlayers that occasionally stop at EOF without firing loopPointReached.
        /// </summary>
        public async UniTask PlayPreparedAsync(CancellationToken ct, bool keepLastFrame = false)
        {
            if (videoPlayer == null || videoPlayer.clip == null || !videoPlayer.isPrepared)
            {
                return;
            }

            if (quadRenderer != null)
            {
                quadRenderer.enabled = true;
            }

            bool isFinished = false;
            void OnLoopPointReached(VideoPlayer _) => isFinished = true;
            void OnError(VideoPlayer _, string message)
            {
                Debug.LogError($"[WorldVideoPlayer] Video playback error on '{name}': {message}");
                isFinished = true;
            }

            videoPlayer.loopPointReached += OnLoopPointReached;
            videoPlayer.errorReceived += OnError;
            try
            {
                double clipLength = videoPlayer.length > 0.0
                    ? videoPlayer.length
                    : (videoPlayer.clip != null ? videoPlayer.clip.length : 0.0);
                ulong totalFrames = videoPlayer.frameCount > 0
                    ? videoPlayer.frameCount
                    : (videoPlayer.clip != null ? videoPlayer.clip.frameCount : 0UL);

                videoPlayer.Play();

                bool hasStartedPlaying = false;
                float elapsed = 0f;
                long lastFrame = -1;
                float stalledNearEndTime = 0f;

                while (!isFinished && !ct.IsCancellationRequested)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                    float dt = Time.unscaledDeltaTime;
                    elapsed += dt;

                    if (videoPlayer.isPlaying)
                    {
                        hasStartedPlaying = true;
                    }

                    // Fallback 1: Player stopped on its own after starting (EOF without loopPointReached)
                    if (hasStartedPlaying && !videoPlayer.isPlaying)
                    {
                        break;
                    }

                    // Fallback 2: Reached final frame of the clip
                    if (hasStartedPlaying && totalFrames > 0 && videoPlayer.frame >= (long)totalFrames - 1 && elapsed > 0.25f)
                    {
                        await UniTask.Yield(PlayerLoopTiming.Update, ct);
                        break;
                    }

                    // Fallback 3: Frame stopped advancing near the end of clip duration
                    if (clipLength > 0.0 && videoPlayer.time >= clipLength - 0.1)
                    {
                        if (videoPlayer.frame == lastFrame)
                        {
                            stalledNearEndTime += dt;
                            if (stalledNearEndTime >= 0.35f)
                            {
                                break;
                            }
                        }
                        else
                        {
                            stalledNearEndTime = 0f;
                        }
                    }

                    lastFrame = videoPlayer.frame;

                    // Fallback 4: Hard safety timeout past clip length
                    if (clipLength > 0.0 && elapsed >= clipLength + endGraceTimeoutSeconds)
                    {
                        break;
                    }
                }
            }
            finally
            {
                videoPlayer.loopPointReached -= OnLoopPointReached;
                videoPlayer.errorReceived -= OnError;

                if (keepLastFrame && !ct.IsCancellationRequested)
                {
                    videoPlayer.Pause();
                }
                else
                {
                    StopAndHide();
                }
            }
        }

        /// <summary>
        /// Convenience method: prepares and immediately plays the given clip.
        /// </summary>
        public async UniTask PlayAsync(VideoClip clip, CancellationToken ct, bool keepLastFrame = false)
        {
            if (clip == null)
            {
                return;
            }

            await PrepareAsync(clip, ct);
            await PlayPreparedAsync(ct, keepLastFrame);
        }

        public void StopAndHide()
        {
            if (videoPlayer != null)
            {
                videoPlayer.Stop();
            }

            HideVisual();
        }

        private void HideVisual()
        {
            if (quadRenderer != null)
            {
                quadRenderer.enabled = false;
            }
        }
    }
}
