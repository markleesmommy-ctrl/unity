using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace NamoProject
{
    /// <summary>
    /// Fullscreen transition video overlay. Fades in over the screen, invokes an onCovered
    /// callback to swap stages cleanly behind the video, awaits playback completion, then fades out.
    /// </summary>
    public class VideoOverlayService : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private VideoPlayer videoPlayer;
        [SerializeField] private RawImage videoDisplay;
        [SerializeField] private CanvasGroup overlayGroup;

        [Header("Settings")]
        [SerializeField] private float fadeInDuration = 0.25f;
        [SerializeField] private float fadeOutDuration = 0.35f;
        [SerializeField] private int fallbackWidth = 1080;
        [SerializeField] private int fallbackHeight = 1920;

        private RenderTexture runtimeTexture;

        private void Awake()
        {
            if (overlayGroup != null)
            {
                overlayGroup.alpha = 0f;
                overlayGroup.blocksRaycasts = false;
                overlayGroup.interactable = false;
            }

            if (videoPlayer != null)
            {
                videoPlayer.playOnAwake = false;
                videoPlayer.isLooping = false;
                videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            }
        }

        private void OnDestroy()
        {
            ReleaseRuntimeTexture();
        }

        public async UniTask PlayAndSwapAsync(VideoClip clip, Action onScreenCovered, CancellationToken ct)
        {
            if (overlayGroup != null)
            {
                overlayGroup.gameObject.SetActive(true);
                overlayGroup.blocksRaycasts = true;
            }

            // Fallback fade if no video clip is assigned yet
            if (clip == null || videoPlayer == null)
            {
                if (overlayGroup != null)
                {
                    await Tween.Alpha(overlayGroup, 1f, fadeInDuration).SetCancellationToken(ct);
                }

                onScreenCovered?.Invoke();

                if (overlayGroup != null)
                {
                    await Tween.Alpha(overlayGroup, 0f, fadeOutDuration).SetCancellationToken(ct);
                    overlayGroup.blocksRaycasts = false;
                }

                return;
            }

            EnsureRenderTexture(clip);
            videoPlayer.Stop();
            videoPlayer.clip = clip;

            var preparedTcs = new UniTaskCompletionSource();
            void OnPrepared(VideoPlayer _) => preparedTcs.TrySetResult();

            videoPlayer.prepareCompleted += OnPrepared;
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
            }

            var finishedTcs = new UniTaskCompletionSource();
            void OnLoopPointReached(VideoPlayer _) => finishedTcs.TrySetResult();

            videoPlayer.loopPointReached += OnLoopPointReached;
            try
            {
                videoPlayer.Play();

                if (overlayGroup != null)
                {
                    await Tween.Alpha(overlayGroup, 1f, fadeInDuration).SetCancellationToken(ct);
                }

                // Screen is now fully covered by the video: swap stage behind it
                onScreenCovered?.Invoke();

                using (ct.Register(() => finishedTcs.TrySetCanceled(ct)))
                {
                    await finishedTcs.Task;
                }

                if (overlayGroup != null)
                {
                    await Tween.Alpha(overlayGroup, 0f, fadeOutDuration).SetCancellationToken(ct);
                }
            }
            finally
            {
                videoPlayer.loopPointReached -= OnLoopPointReached;
                videoPlayer.Stop();

                if (overlayGroup != null)
                {
                    overlayGroup.alpha = 0f;
                    overlayGroup.blocksRaycasts = false;
                }
            }
        }

        private void EnsureRenderTexture(VideoClip clip)
        {
            int width = clip.width > 0 ? (int)clip.width : fallbackWidth;
            int height = clip.height > 0 ? (int)clip.height : fallbackHeight;

            if (runtimeTexture != null && runtimeTexture.width == width && runtimeTexture.height == height)
            {
                return;
            }

            ReleaseRuntimeTexture();
            runtimeTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "TransitionOverlay_RT"
            };
            runtimeTexture.Create();

            videoPlayer.targetTexture = runtimeTexture;
            if (videoDisplay != null)
            {
                videoDisplay.texture = runtimeTexture;
            }
        }

        private void ReleaseRuntimeTexture()
        {
            if (runtimeTexture == null)
            {
                return;
            }

            if (videoPlayer != null && videoPlayer.targetTexture == runtimeTexture)
            {
                videoPlayer.targetTexture = null;
            }

            if (videoDisplay != null && videoDisplay.texture == runtimeTexture)
            {
                videoDisplay.texture = null;
            }

            runtimeTexture.Release();
            Destroy(runtimeTexture);
            runtimeTexture = null;
        }
    }
}
