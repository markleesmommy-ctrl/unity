using System;
using UnityEngine;
using UnityEngine.UI;

namespace NamoProject
{
    /// <summary>
    /// Reusable dwell/hover timer. Call TickHover(...) each frame from the owning controller.
    /// </summary>
    public class HoverTimer : MonoBehaviour
    {
        [Header("Timing")]
        [Min(0.05f)]
        [SerializeField] private float requiredDuration = 1.0f;
        [Tooltip("How fast progress decays per second when not hovering (0 = pauses instead of decaying).")]
        [Min(0f)]
        [SerializeField] private float decayRate = 1.5f;
        [SerializeField] private bool resetOnTrigger = true;

        [Header("Optional Visual")]
        [SerializeField] private Image progressFillImage;

        private float elapsed;
        private bool hasTriggered;

        public event Action<float> OnProgressChanged;
        public event Action OnTriggered;

        public float RequiredDuration
        {
            get => requiredDuration;
            set => requiredDuration = Mathf.Max(0.05f, value);
        }

        public float NormalizedProgress => requiredDuration > 0f
            ? Mathf.Clamp01(elapsed / requiredDuration)
            : 0f;

        public bool IsHovering { get; private set; }

        public void TickHover(bool isHovering, float deltaTime)
        {
            IsHovering = isHovering;

            if (!resetOnTrigger && hasTriggered)
            {
                return;
            }

            float previous = elapsed;

            if (isHovering)
            {
                elapsed = Mathf.Min(requiredDuration, elapsed + deltaTime);
            }
            else if (decayRate > 0f && elapsed > 0f)
            {
                elapsed = Mathf.Max(0f, elapsed - decayRate * deltaTime);
            }

            if (!Mathf.Approximately(previous, elapsed))
            {
                UpdateVisualAndNotify();
            }

            if (isHovering && elapsed >= requiredDuration)
            {
                hasTriggered = true;

                if (resetOnTrigger)
                {
                    elapsed = 0f;
                    hasTriggered = false;
                    UpdateVisualAndNotify();
                }

                OnTriggered?.Invoke();
            }
        }

        public void ResetTimer()
        {
            elapsed = 0f;
            hasTriggered = false;
            IsHovering = false;
            UpdateVisualAndNotify();
        }

        private void UpdateVisualAndNotify()
        {
            float progress = NormalizedProgress;
            if (progressFillImage != null)
            {
                progressFillImage.fillAmount = progress;
            }

            OnProgressChanged?.Invoke(progress);
        }
    }
}
