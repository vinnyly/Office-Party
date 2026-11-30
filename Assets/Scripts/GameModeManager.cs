/// <summary>
/// Singleton that persists the player's chosen game mode across the intro flow.
/// Set before gameplay starts; read by BinScoreZone and SplitScreenManager.
/// </summary>
public static class GameModeManager
{
    public enum Mode { NotSelected, SinglePlayer, MultiPlayer }

    public static Mode SelectedMode { get; private set; } = Mode.NotSelected;

    // Scoring constants (single-player baseline)
    public const int SingleWinScore  =  30;
    public const int SingleLoseScore = -20;

    // Multiplayer is 2× the baseline
    public const int MultiWinScore   =  60;
    public const int MultiLoseScore  = -40;

    // Per-throw amounts are the same regardless of mode (+5 / -3)
    public const int PointsPerBasket      =  5;
    public const int PenaltyPerMiss       =  3;

    public static int WinScore  => SelectedMode == Mode.MultiPlayer ? MultiWinScore  : SingleWinScore;
    public static int LoseScore => SelectedMode == Mode.MultiPlayer ? MultiLoseScore : SingleLoseScore;

    public static bool IsMultiplayer => SelectedMode == Mode.MultiPlayer;

    public static void SetMode(Mode mode) => SelectedMode = mode;

    /// <summary>Call this on scene reload so the choice persists through Play Again.</summary>
    public static void Reset() => SelectedMode = Mode.NotSelected;
}
