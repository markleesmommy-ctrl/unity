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
                videoPlayer.renderMode = VideoRenderMode.MaterialOverride;
                videoPlayer.targetMaterialRenderer = quadRenderer;
                videoPlayer.targetMaterialProperty = texturePropertyName;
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

            ConfigurePlayer();
            videoPlayer.Stop();
            videoPlayer.clip = clip;

            var preparedTcs = new UniTaskCompletionSource();
            void OnPrepared(VideoPlayer _) => preparedTcs.TrySetResult();
            void OnError(VideoPlayer _, string message)
            {
                Debug.LogError($"[WorldVideoPlayer] Video prepare error on '{name}': {message}");
                preparedTcs.TrySetResult();
            }

            videoPlayer.prepareCompleted += OnPrepared;
            videoPlayer.errorReceived += OnError;
            try
            {
                videoPlayer.Prepare();
                using (ct.Register(() => preparedTcs.TrySetCanceled(ct)))
                {
                    await preparedTcs.Task;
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

            var finishedTcs = new UniTaskCompletionSource();
            void OnLoopPointReached(VideoPlayer _) => finishedTcs.TrySetResult();
            void OnError(VideoPlayer _, string message)
            {
                Debug.LogError($"[WorldVideoPlayer] Video playback error on '{name}': {message}");
                finishedTcs.TrySetResult();
            }

            videoPlayer.loopPointReached += OnLoopPointReached;
            videoPlayer.errorReceived += OnError;
            try
            {
                videoPlayer.Play();
                using (ct.Register(() => finishedTcs.TrySetCanceled(ct)))
                {
                    await finishedTcs.Task;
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
