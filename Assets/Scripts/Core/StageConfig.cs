using UnityEngine;
using UnityEngine.Video;

namespace NamoProject
{
    [CreateAssetMenu(fileName = "StageConfig", menuName = "NamoProject/Stage Config")]
    public class StageConfig : ScriptableObject
    {
        [Header("Stage Info")]
        public int stageNumber = 1;
        public string eraTitle = "Stage 1";
        [TextArea(2, 4)]
        public string objectiveText;
        [Tooltip("Format string for progress counter, e.g. '{0} / {1}'")]
        public string progressFormat = "{0} / {1}";
        [Min(1)]
        public int targetCount = 3;

        [Header("UI Sprites")]
        public Sprite playingUISprite;
        public Sprite clearedUISprite;
        public Sprite clearedPromptSprite;
        public Sprite tutorialSprite;

        [Header("Clock & Media")]
        [Tooltip("Target Z rotation (degrees) the pocket-watch clock rotates to before entering this stage.")]
        public float clockTargetAngleZ = -90f;
        public VideoClip introTransitionVideo;
        public SoundId portalSound = SoundId.None;
        public SoundId ambienceSound = SoundId.None;

        [Header("Minigame Prefab")]
        public MinigameBase stagePrefab;
    }
}
