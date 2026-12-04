using UnityEngine;

namespace HyraxDefender
{
    /// <summary>
    /// Tuning and look for one stage. Create new stages with
    /// Assets > Create > Hyrax Defender > Stage Data and save them in Assets/Data/Stages.
    /// (Godot: StageData Resource, data/stages/*.tres)
    /// </summary>
    [CreateAssetMenu(fileName = "NewStage", menuName = "Hyrax Defender/Stage Data")]
    public class StageData : ScriptableObject
    {
        public string id = "stage";
        public string displayName = "Stage";
        [TextArea] public string description = "";
        [Tooltip("Seed for the scenery layout, so a stage always looks the same.")]
        public int rngSeed = 1;
        [Tooltip("Time for the camera to travel the whole rail (the GDD targets 3-5 minutes).")]
        public float durationSec = 180f;

        [Header("Pacing")]
        public float firstEncounterDelay = 2f;
        public float encounterIntervalMin = 2.5f;
        public float encounterIntervalMax = 4f;
        [Tooltip("How long a hyrax stays out before escaping safely.")]
        public float hyraxExposureTime = 4.5f;

        [Header("Threats")]
        public float eagleWeight = 1f;
        public float leopardWeight = 1f;
        public float snakeWeight = 1f;
        public float rockWeight = 0.5f;
        [Tooltip("Chance that a leopard or snake breaks off and rushes the screen.")]
        [Range(0f, 1f)] public float rushChance = 0.15f;

        [Header("Look")]
        public Color groundColor = new Color(0.62f, 0.5f, 0.36f);
        public Color propColor = new Color(0.5f, 0.42f, 0.36f);
        [Range(0f, 1f)] public float propDensity = 0.6f;
    }
}
