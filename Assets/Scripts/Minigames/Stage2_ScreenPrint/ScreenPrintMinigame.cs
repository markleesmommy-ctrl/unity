using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Stage 2: Screen-print shirts by sliding a 3D cube screener horizontally within [minX, maxX].
    /// Each full pass increases shirt stripe/art opacity. When complete, fades the screener out,
    /// slides the finished shirt out, slides a new shirt in, and fades the screener back in.
    /// </summary>
    public class ScreenPrintMinigame : MinigameBase
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");

        [Header("3D Cube Screener")]
        [SerializeField] private Transform screenerCube;
        [SerializeField] private MeshRenderer screenerRenderer;
        [Tooltip("Optional 2D frame sprite around the screener that fades alongside the 3D cube.")]
        [SerializeField] private SpriteRenderer screenerFrameRenderer;
        [SerializeField] private float minX = -2f;
        [SerializeField] private float maxX = 2f;
        [SerializeField] private float screenerFollowSpeed = 20f;
        [Tooltip("Distance inside minX/maxX required to register reaching an edge.")]
        [SerializeField] private float passEdgeMargin = 0.25f;

        [Header("Shirt & Art")]
        [SerializeField] private Transform shirtTransform;
        [SerializeField] private SpriteRenderer shirtArtRenderer;
        [Min(1)]
        [SerializeField] private int passesPerShirt = 4;

        [Header("PrimeTween Timings & Positions")]
        [SerializeField] private float screenerFadeDuration = 0.35f;
        [SerializeField] private float shirtSlideDuration = 0.45f;
        [SerializeField] private float shirtCenterLocalX = 0f;
        [SerializeField] private float shirtExitLocalX = 12f;
        [SerializeField] private float shirtEnterLocalX = -12f;

        private Material screenerMaterialInstance;
        private int materialColorPropId;
        private bool isInputLocked;

        protected override void OnInitialize()
        {
            isInputLocked = true;

            if (screenerRenderer != null)
            {
                // Accessing .material creates a per-instance material so we never mutate the shared asset
                screenerMaterialInstance = screenerRenderer.material;
                materialColorPropId = screenerMaterialInstance.HasProperty(BaseColorId)
                    ? BaseColorId
                    : LegacyColorId;
                SetScreenerAlphaImmediate(1f);
            }

            if (shirtTransform != null)
            {
                Vector3 pos = shirtTransform.localPosition;
                pos.x = shirtCenterLocalX;
                shirtTransform.localPosition = pos;
            }

            SetShirtArtAlpha(0f);
        }

        protected override async UniTask OnPlayAsync(CancellationToken ct)
        {
            int targetShirts = Config != null && Config.targetCount > 0 ? Config.targetCount : 5;
            int completedShirts = 0;
            ReportProgress(completedShirts, targetShirts);

            while (completedShirts < targetShirts && !ct.IsCancellationRequested)
            {
                isInputLocked = false;
                SetShirtArtAlpha(0f);

                int currentPasses = 0;
                int lastEdgeSide = 0; // -1 = left, +1 = right, 0 = none

                while (currentPasses < passesPerShirt && !ct.IsCancellationRequested)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);

                    if (isInputLocked || Input == null || screenerCube == null)
                    {
                        continue;
                    }

                    UpdateScreenerHorizontal(Input.WorldPosition.x, Time.deltaTime);

                    float currentX = screenerCube.position.x;
                    int currentEdge = 0;
                    if (currentX <= minX + passEdgeMargin)
                    {
                        currentEdge = -1;
                    }
                    else if (currentX >= maxX - passEdgeMargin)
                    {
                        currentEdge = 1;
                    }

                    if (currentEdge != 0 && currentEdge != lastEdgeSide)
                    {
                        if (lastEdgeSide != 0)
                        {
                            currentPasses++;
                            float alpha = Mathf.Clamp01((float)currentPasses / passesPerShirt);
                            SetShirtArtAlpha(alpha);
                        }

                        lastEdgeSide = currentEdge;
                    }
                }

                // Shirt finished -> lock input, fade screener, swap shirt, fade screener back
                isInputLocked = true;
                completedShirts++;
                ReportProgress(completedShirts, targetShirts);

                bool hasNextShirt = completedShirts < targetShirts;
                await SwapShirtSequenceAsync(hasNextShirt, ct);
            }
        }

        protected override void OnStop()
        {
            isInputLocked = true;
        }

        private void OnDestroy()
        {
            if (screenerMaterialInstance != null)
            {
                Destroy(screenerMaterialInstance);
                screenerMaterialInstance = null;
            }
        }

        private void UpdateScreenerHorizontal(float cursorWorldX, float deltaTime)
        {
            float clampedX = Mathf.Clamp(cursorWorldX, minX, maxX);
            Vector3 pos = screenerCube.position;

            pos.x = screenerFollowSpeed <= 0f
                ? clampedX
                : Mathf.Lerp(pos.x, clampedX, 1f - Mathf.Exp(-screenerFollowSpeed * deltaTime));

            pos.x = Mathf.Clamp(pos.x, minX, maxX);
            screenerCube.position = pos;
        }

        private async UniTask SwapShirtSequenceAsync(bool bringNextShirtIn, CancellationToken ct)
        {
            // 1. Fade screener (3D cube + optional 2D frame) out
            await FadeScreenerAsync(0f, ct);

            // 2. Slide finished shirt out
            if (shirtTransform != null)
            {
                await Tween.LocalPositionX(shirtTransform, shirtExitLocalX, shirtSlideDuration, Ease.InBack)
                    .SetCancellationToken(ct);
            }

            if (!bringNextShirtIn)
            {
                return;
            }

            // 3. Reset shirt art & slide fresh shirt in
            SetShirtArtAlpha(0f);
            if (shirtTransform != null)
            {
                Vector3 pos = shirtTransform.localPosition;
                pos.x = shirtEnterLocalX;
                shirtTransform.localPosition = pos;

                await Tween.LocalPositionX(shirtTransform, shirtCenterLocalX, shirtSlideDuration, Ease.OutCubic)
                    .SetCancellationToken(ct);
            }

            // 4. Fade screener back in
            await FadeScreenerAsync(1f, ct);
        }

        private async UniTask FadeScreenerAsync(float targetAlpha, CancellationToken ct)
        {
            UniTask cubeTask = screenerMaterialInstance != null
                ? Tween.MaterialAlpha(screenerMaterialInstance, materialColorPropId, targetAlpha, screenerFadeDuration)
                    .SetCancellationToken(ct)
                    .ToUniTask()
                : UniTask.CompletedTask;

            UniTask frameTask = screenerFrameRenderer != null
                ? Tween.Alpha(screenerFrameRenderer, targetAlpha, screenerFadeDuration)
                    .SetCancellationToken(ct)
                    .ToUniTask()
                : UniTask.CompletedTask;

            await UniTask.WhenAll(cubeTask, frameTask);
        }

        private void SetScreenerAlphaImmediate(float alpha)
        {
            if (screenerMaterialInstance != null && screenerMaterialInstance.HasProperty(materialColorPropId))
            {
                Color c = screenerMaterialInstance.GetColor(materialColorPropId);
                c.a = alpha;
                screenerMaterialInstance.SetColor(materialColorPropId, c);
            }

            if (screenerFrameRenderer != null)
            {
                Color c = screenerFrameRenderer.color;
                c.a = alpha;
                screenerFrameRenderer.color = c;
            }
        }

        private void SetShirtArtAlpha(float alpha)
        {
            if (shirtArtRenderer == null)
            {
                return;
            }

            Color c = shirtArtRenderer.color;
            c.a = alpha;
            shirtArtRenderer.color = c;
        }
    }
}
