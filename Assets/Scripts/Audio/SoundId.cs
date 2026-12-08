namespace NamoProject
{
    /// <summary>
    /// Central sound identifiers used across the entire project.
    /// Explicit numeric values keep serialized StageConfig / AudioLibrary entries stable
    /// even when new sounds are added later.
    /// </summary>
    public enum SoundId
    {
        None = 0,

        // Universal UI / Flow
        LevelEntered = 1,
        LevelCleared = 2,
        MainMenuBGM = 3,
        ClockRotate = 4,

        // Portals (per stage)
        Portal_Stage1 = 10,
        Portal_Stage2 = 11,
        Portal_Stage3 = 12,
        PortalArrive = 13,

        // Stage Ambience (looping)
        Ambience_Stage1 = 20,
        Ambience_Stage2 = 21,
        Ambience_Stage3 = 22,

        // Stage 1: Digging
        Stage1_Dig = 100,
        Stage1_SeedSowing = 101,
        Stage1_TreeGrowing = 102,
        Stage1_ItemSuccess = 103,

        // Stage 2: Screen Shirt
        Stage2_ScreenerSlide = 200,
        Stage2_ItemSuccess = 201,

        // Stage 3: Toast Bread
        Stage3_GrillLoop = 300,
        Stage3_ItemSuccess = 301
    }
}
