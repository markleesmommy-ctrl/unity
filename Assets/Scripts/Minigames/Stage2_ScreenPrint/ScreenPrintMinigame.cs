using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using PrimeTween;
using UnityEngine;

namespace NamoProject
{
    /// <summary>
    /// Stage 2: Screen-print shirts by sliding a 3D cube screener horizontally within [minX, maxX].
    /// Simulates 1-point perspective in an Orthographic camera by rotating/tilting the 3D cube
    /// (plus per-face vertex shading & subtle far-end taper) as it slides, while staying locked to
    /// the table's parallax layer.
    /// </summary>
    public class ScreenPrintMinigame : MinigameBase
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");

        [Header("3D Cube Screener")]
        [SerializeField] private Transform screenerCube;
        [SerializeField] private MeshRenderer screenerRenderer;
        [Tooltip("Optional frame renderers (SpriteRenderer or MeshRenderer) that fade out/in together alongside the 3D cube.")]
        [SerializeField] private List<Renderer> screenerFrameRenderers = new List<Renderer>();

        [Header("Slide Range (How Far Left & Right It Slides)")]
        [Tooltip("Leftmost X position (relative to stage/table) the screener can slide to.")]
        [SerializeField] private float minX = -1.4f;
        [Tooltip("Rightmost X position (relative to stage/table) the screener can slide to.")]
        [SerializeField] private float maxX = 1.4f;
        [Tooltip("If true, maps full screen width (left -> right) cleanly across [minX, maxX]. If false, follows cursor world X directly.")]
        [SerializeField] private bool mapFullScreenToSlideRange = true;
        [Tooltip("Sensitivity multiplier on horizontal cursor travel when not mapping full screen width.")]
        [SerializeField] private float slideSensitivity = 1f;
        [SerializeField] private float screenerFollowSpeed = 20f;
        [Tooltip("Distance inside minX/maxX required to register reaching an edge.")]
        [SerializeField] private float passEdgeMargin = 0.25f;

        [Header("Orthographic Perspective Tilt")]
        [SerializeField] private bool enablePerspectiveRotation = true;
        [Tooltip("Base tilt (Euler degrees) at center X = 0. X pitches the bar toward the tabletop angle.")]
        [SerializeField] private Vector3 baseEulerAngles = new Vector3(15f, 0f, 0f);
        [Tooltip("Max Y rotation at the left/right edges so the cube's inner side wall becomes visible.")]
        [SerializeField] private float maxYawY = 22f;
        [Tooltip("Max Z tilt at the left/right edges so the bar aligns with the frame's converging side walls.")]
        [SerializeField] private float maxRollZ = 18f;
        [SerializeField] private bool invertYaw = false;
        [SerializeField] private bool invertRoll = false;

        [Header("3D Cube Face Shading & Taper")]
        [Tooltip("Applies distinct vertex colors per face so the 3D sides read clearly under Sprite-Unlit-Default.")]
        [SerializeField] private bool applyFaceShading = true;
        [SerializeField] private Color topFaceColor = new Color(0.95f, 0.85f, 0.72f, 1f);
        [SerializeField] private Color frontFaceColor = new Color(0.78f, 0.65f, 0.50f, 1f);
        [SerializeField] private Color sideFaceColor = new Color(0.55f, 0.43f, 0.32f, 1f);
        [Tooltip("Subtly narrows the far/top end of the cube mesh for 1-point foreshortening (1 = no taper).")]
        [SerializeField, Range(0.5f, 1f)] private float farEndTaper = 0.85f;

        [Header("Table Parallax Lock")]
        [Tooltip("Optional parallax ground/table transform (e.g. Foreground_0). Keeps screener & shirt glued to the frame.")]
        [SerializeField] private Transform tableParallaxParent;

        [Header("Shirt & Art")]
        [SerializeField] private Transform shirtTransform;
        [Tooltip("Logo / printed-art renderers that fade in together as the player slides across the shirt. If a renderer is also in screenerFrameRenderers, it fades out with the frame and stays hidden until revealed on the next shirt.")]
        [SerializeField] private List<Renderer> shirtArtRenderers = new List<Renderer>();
        [Min(1)]
        [SerializeField] private int passesPerShirt = 4;
        [Tooltip("When true, smoothly fades the logo in continuously as the screener slides across each pass instead of stepping only at the edges.")]
        [SerializeField] private bool smoothLogoReveal = true;

        [Header("PrimeTween Timings & Positions")]
        [SerializeField] private float screenerFadeDuration = 0.35f;
        [SerializeField] private float shirtSlideDuration = 0.45f;
        [SerializeField] private float shirtCenterLocalX = 0f;
        [SerializeField] private float shirtExitLocalX = 6f;
        [SerializeField] private float shirtEnterLocalX = -6f;

        private readonly Dictionary<Renderer, (Material material, int colorPropId)> runtimeMaterials =
            new Dictionary<Renderer, (Material, int)>();
        private Material screenerMaterialInstance;
        private Mesh clonedCubeMesh;
        private int materialColorPropId;
        private bool isInputLocked;

        private Transform tableParallaxPivot;
        private Vector3 tableParallaxInitialPos;
        private bool hasParallaxAnchor;

        protected override void OnInitialize()
        {
            isInputLocked = true;

            SetupTableParallaxPivot();
            SetupCubeMeshVisuals();

            if (screenerRenderer != null)
            {
                // Accessing .material creates a per-instance material so we never mutate the shared asset
                screenerMaterialInstance = screenerRenderer.material;
                materialColorPropId = screenerMaterialInstance.HasProperty(BaseColorId)
                    ? BaseColorId
                    : LegacyColorId;
            }

            SetScreenerAlphaImmediate(1f);

            if (screenerCube != null)
            {
                Vector3 cubePos = screenerCube.localPosition;
                cubePos.x = Mathf.Clamp(cubePos.x, minX, maxX);
                screenerCube.localPosition = cubePos;
                ApplyPerspectiveRotation(cubePos.x);
            }

            if (shirtTransform != null)
            {
                Vector3 pos = shirtTransform.localPosition;
                pos.x = shirtCenterLocalX;
                shirtTransform.localPosition = pos;
            }

            SetShirtArtAlpha(0f);
        }

        private void LateUpdate()
        {
            if (hasParallaxAnchor && tableParallaxPivot != null && tableParallaxParent != null)
            {
                Vector3 parallaxDelta = tableParallaxParent.position - tableParallaxInitialPos;
                tableParallaxPivot.position = transform.position + parallaxDelta;
            }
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
                float revealedAlpha = 0f;

                while (currentPasses < passesPerShirt && !ct.IsCancellationRequested)
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);

                    if (isInputLocked || Input == null || screenerCube == null)
                    {
                        continue;
                    }

                    UpdateScreenerHorizontal(Input.WorldPosition.x, Time.deltaTime);

                    float currentX = screenerCube.localPosition.x;
                    float effectiveMargin = Mathf.Min(passEdgeMargin, Mathf.Max(0.01f, (maxX - minX) * 0.45f));
                    float leftEdgeX = minX + effectiveMargin;
                    float rightEdgeX = maxX - effectiveMargin;

                    int currentEdge = 0;
                    if (currentX <= leftEdgeX)
                    {
                        currentEdge = -1;
                    }
                    else if (currentX >= rightEdgeX)
                    {
                        currentEdge = 1;
                    }

                    if (currentEdge != 0 && currentEdge != lastEdgeSide)
                    {
                        if (lastEdgeSide != 0)
                        {
                            currentPasses++;
                            AudioManager.Instance?.PlaySfx(SoundId.Stage2_ScreenerSlide);
                        }

                        lastEdgeSide = currentEdge;
                    }

                    float targetAlpha;
                    if (smoothLogoReveal)
                    {
                        float inPassProgress = 0f;
                        if (currentPasses < passesPerShirt && lastEdgeSide != 0)
                        {
                            inPassProgress = lastEdgeSide < 0
                                ? Mathf.InverseLerp(leftEdgeX, rightEdgeX, currentX)
                                : Mathf.InverseLerp(rightEdgeX, leftEdgeX, currentX);
                        }

                        targetAlpha = Mathf.Clamp01((currentPasses + inPassProgress) / passesPerShirt);
                    }
                    else
                    {
                        targetAlpha = Mathf.Clamp01((float)currentPasses / passesPerShirt);
                    }

                    if (targetAlpha > revealedAlpha)
                    {
                        revealedAlpha = targetAlpha;
                        SetShirtArtAlpha(revealedAlpha);
                    }
                }

                SetShirtArtAlpha(1f);

                // Shirt finished -> lock input, play success SFX, fade screener, swap shirt, fade screener back
                isInputLocked = true;
                AudioManager.Instance?.PlaySfx(SoundId.Stage2_ItemSuccess);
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

            foreach (var entry in runtimeMaterials.Values)
            {
                if (entry.material != null)
                {
                    Destroy(entry.material);
                }
            }

            runtimeMaterials.Clear();

            if (clonedCubeMesh != null)
            {
                Destroy(clonedCubeMesh);
                clonedCubeMesh = null;
            }
        }

        private void SetupTableParallaxPivot()
        {
            if (tableParallaxParent == null || tableParallaxPivot != null)
            {
                return;
            }

            tableParallaxInitialPos = tableParallaxParent.position;
            hasParallaxAnchor = true;

            var pivotGo = new GameObject("TableParallaxPivot");
            pivotGo.transform.SetParent(transform, false);
            pivotGo.transform.localPosition = Vector3.zero;
            pivotGo.transform.localRotation = Quaternion.identity;
            pivotGo.transform.localScale = Vector3.one;
            tableParallaxPivot = pivotGo.transform;

            if (screenerCube != null)
            {
                screenerCube.SetParent(tableParallaxPivot, worldPositionStays: true);
            }

            if (shirtTransform != null)
            {
                shirtTransform.SetParent(tableParallaxPivot, worldPositionStays: true);
            }

            if (screenerFrameRenderers != null)
            {
                for (int i = 0; i < screenerFrameRenderers.Count; i++)
                {
                    Renderer frameRenderer = screenerFrameRenderers[i];
                    if (frameRenderer != null && ShouldReparentFrameTransform(frameRenderer.transform))
                    {
                        frameRenderer.transform.SetParent(tableParallaxPivot, worldPositionStays: true);
                    }
                }
            }
        }

        private bool ShouldReparentFrameTransform(Transform candidate)
        {
            if (candidate == null || candidate == tableParallaxParent || candidate.IsChildOf(tableParallaxPivot))
            {
                return false;
            }

            if (shirtTransform != null && candidate.IsChildOf(shirtTransform))
            {
                return false;
            }

            if (screenerFrameRenderers != null)
            {
                for (int i = 0; i < screenerFrameRenderers.Count; i++)
                {
                    Renderer other = screenerFrameRenderers[i];
                    if (other != null && other.transform != candidate && candidate.IsChildOf(other.transform))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void SetupCubeMeshVisuals()
        {
            if (screenerCube == null || (!applyFaceShading && Mathf.Approximately(farEndTaper, 1f)))
            {
                return;
            }

            MeshFilter mf = screenerCube.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                return;
            }

            if (clonedCubeMesh != null)
            {
                Destroy(clonedCubeMesh);
            }

            clonedCubeMesh = Instantiate(mf.sharedMesh);
            clonedCubeMesh.name = mf.sharedMesh.name + "_ScreenerInstance";

            Vector3[] vertices = clonedCubeMesh.vertices;
            Vector3[] normals = clonedCubeMesh.normals;

            if (farEndTaper < 0.999f)
            {
                // Taper along whichever axis is the screener's length (Y if upright, Z if lying into depth)
                bool taperAlongY = screenerCube.localScale.y >= screenerCube.localScale.z;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 v = vertices[i];
                    bool isFarEnd = taperAlongY ? v.y > 0f : v.z > 0f;
                    if (isFarEnd)
                    {
                        v.x *= farEndTaper;
                        vertices[i] = v;
                    }
                }

                clonedCubeMesh.vertices = vertices;
                clonedCubeMesh.RecalculateBounds();
            }

            if (applyFaceShading && normals != null && normals.Length == vertices.Length)
            {
                Color[] colors = new Color[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 n = normals[i];
                    if (Mathf.Abs(n.x) > 0.5f)
                    {
                        colors[i] = sideFaceColor;
                    }
                    else if (n.y > 0.5f)
                    {
                        colors[i] = topFaceColor;
                    }
                    else
                    {
                        colors[i] = frontFaceColor;
                    }
                }

                clonedCubeMesh.colors = colors;
            }

            mf.sharedMesh = clonedCubeMesh;
        }

        private void UpdateScreenerHorizontal(float cursorWorldX, float deltaTime)
        {
            float targetLocalX;
            if (mapFullScreenToSlideRange && Input != null && Screen.width > 0)
            {
                float normScreenX = Mathf.Clamp01(Input.ScreenPosition.x / Screen.width);
                targetLocalX = Mathf.Lerp(minX, maxX, normScreenX);
            }
            else
            {
                float parentWorldX = screenerCube.parent != null ? screenerCube.parent.position.x : 0f;
                targetLocalX = (cursorWorldX - parentWorldX) * slideSensitivity;
            }

            float clampedLocalX = Mathf.Clamp(targetLocalX, minX, maxX);

            Vector3 pos = screenerCube.localPosition;
            pos.x = screenerFollowSpeed <= 0f
                ? clampedLocalX
                : Mathf.Lerp(pos.x, clampedLocalX, 1f - Mathf.Exp(-screenerFollowSpeed * deltaTime));

            pos.x = Mathf.Clamp(pos.x, minX, maxX);
            screenerCube.localPosition = pos;

            ApplyPerspectiveRotation(pos.x);
        }

        private void OnDrawGizmosSelected()
        {
            if (screenerCube == null)
            {
                return;
            }

            Transform space = screenerCube.parent != null ? screenerCube.parent : transform;
            Vector3 localPos = screenerCube.localPosition;
            Vector3 leftWorld = space.TransformPoint(new Vector3(minX, localPos.y, localPos.z));
            Vector3 rightWorld = space.TransformPoint(new Vector3(maxX, localPos.y, localPos.z));

            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(leftWorld, rightWorld);
            Gizmos.DrawWireSphere(leftWorld, 0.08f);
            Gizmos.DrawWireSphere(rightWorld, 0.08f);
        }

        private void ApplyPerspectiveRotation(float localX)
        {
            if (!enablePerspectiveRotation || screenerCube == null)
            {
                return;
            }

            float normalizedU = !Mathf.Approximately(minX, maxX)
                ? Mathf.InverseLerp(minX, maxX, localX) * 2f - 1f
                : 0f;

            float yawSign = invertYaw ? 1f : -1f;
            float rollSign = invertRoll ? -1f : 1f;

            Vector3 euler = new Vector3(
                baseEulerAngles.x,
                baseEulerAngles.y + normalizedU * maxYawY * yawSign,
                baseEulerAngles.z + normalizedU * maxRollZ * rollSign
            );

            screenerCube.localRotation = Quaternion.Euler(euler);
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
            var fadeTasks = new List<UniTask>();

            if (screenerMaterialInstance != null)
            {
                fadeTasks.Add(
                    Tween.MaterialAlpha(screenerMaterialInstance, materialColorPropId, targetAlpha, screenerFadeDuration)
                        .SetCancellationToken(ct)
                        .ToUniTask()
                );
            }

            if (screenerFrameRenderers != null && screenerFrameRenderers.Count > 0)
            {
                var seen = new HashSet<Renderer>();
                for (int i = 0; i < screenerFrameRenderers.Count; i++)
                {
                    Renderer frameRenderer = screenerFrameRenderers[i];
                    if (frameRenderer == null || !seen.Add(frameRenderer))
                    {
                        continue;
                    }

                    // Renderers shared with shirtArtRenderers (e.g. inked canvas overlay) fade out with the frame
                    // when hiding, but stay at alpha 0 when the frame reappears for the next shirt.
                    if (targetAlpha > 0f && IsInShirtArtList(frameRenderer))
                    {
                        continue;
                    }

                    fadeTasks.Add(FadeRendererAsync(frameRenderer, targetAlpha, screenerFadeDuration, ct));
                }
            }

            if (fadeTasks.Count > 0)
            {
                await UniTask.WhenAll(fadeTasks);
            }
        }

        private void SetScreenerAlphaImmediate(float alpha)
        {
            if (screenerMaterialInstance != null && screenerMaterialInstance.HasProperty(materialColorPropId))
            {
                Color c = screenerMaterialInstance.GetColor(materialColorPropId);
                c.a = alpha;
                screenerMaterialInstance.SetColor(materialColorPropId, c);
            }

            if (screenerFrameRenderers != null)
            {
                for (int i = 0; i < screenerFrameRenderers.Count; i++)
                {
                    Renderer frameRenderer = screenerFrameRenderers[i];
                    if (frameRenderer == null)
                    {
                        continue;
                    }

                    if (alpha > 0f && IsInShirtArtList(frameRenderer))
                    {
                        continue;
                    }

                    SetRendererAlphaImmediate(frameRenderer, alpha);
                }
            }
        }

        private void SetShirtArtAlpha(float alpha)
        {
            if (shirtArtRenderers == null)
            {
                return;
            }

            for (int i = 0; i < shirtArtRenderers.Count; i++)
            {
                Renderer artRenderer = shirtArtRenderers[i];
                if (artRenderer != null)
                {
                    SetRendererAlphaImmediate(artRenderer, alpha);
                }
            }
        }

        private bool IsInShirtArtList(Renderer candidate)
        {
            return shirtArtRenderers != null && shirtArtRenderers.Contains(candidate);
        }

        private void SetRendererAlphaImmediate(Renderer targetRenderer, float alpha)
        {
            if (targetRenderer is SpriteRenderer spriteRenderer)
            {
                Color c = spriteRenderer.color;
                c.a = alpha;
                spriteRenderer.color = c;
                return;
            }

            var (mat, colorPropId) = GetOrCreateRuntimeMaterial(targetRenderer);
            if (mat != null && mat.HasProperty(colorPropId))
            {
                Color c = mat.GetColor(colorPropId);
                c.a = alpha;
                mat.SetColor(colorPropId, c);
            }
        }

        private UniTask FadeRendererAsync(Renderer targetRenderer, float targetAlpha, float duration, CancellationToken ct)
        {
            if (targetRenderer is SpriteRenderer spriteRenderer)
            {
                return Tween.Alpha(spriteRenderer, targetAlpha, duration)
                    .SetCancellationToken(ct)
                    .ToUniTask();
            }

            var (mat, colorPropId) = GetOrCreateRuntimeMaterial(targetRenderer);
            if (mat != null && mat.HasProperty(colorPropId))
            {
                return Tween.MaterialAlpha(mat, colorPropId, targetAlpha, duration)
                    .SetCancellationToken(ct)
                    .ToUniTask();
            }

            return UniTask.CompletedTask;
        }

        private (Material material, int colorPropId) GetOrCreateRuntimeMaterial(Renderer targetRenderer)
        {
            if (targetRenderer == null)
            {
                return (null, 0);
            }

            if (runtimeMaterials.TryGetValue(targetRenderer, out var cached))
            {
                return cached;
            }

            Material instance = targetRenderer.material;
            int propId = instance != null && instance.HasProperty(BaseColorId) ? BaseColorId : LegacyColorId;
            var entry = (instance, propId);
            runtimeMaterials[targetRenderer] = entry;
            return entry;
        }
    }
}
