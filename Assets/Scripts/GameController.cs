using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class GameController : MonoBehaviour
{
    public const int MaxPlayers = 4;
    private const string NextGameScene = "Demo 2 - Office Set 1";
    private const double RescueWarningStart = 3.0;
    private const double RescueShakeStart = 7.0;
    private const double RescueDeadline = 12.0;

    private enum GameState
    {
        Starting,
        Playing,
        RoundTransition,
        CaptureLimitReached,
        Victory,
        RescueTimedOut
    }

    [SerializeField] private BoardGrid grid;
    [SerializeField] private BossMovement boss;
    [SerializeField] private PlayerMovement[] players;

    public const int MinimumPlayers = 2;
    public const int CaptureLimit = 5;
    [SerializeField] private RuntimeAnimatorController bossCarryController;
    [SerializeField] private RuntimeAnimatorController flailingController;

    [Header("Next Game Music")]
    [SerializeField] private AudioSource minigameMusic;
    [SerializeField, Min(0f)] private float musicFadeOutSeconds = 1.25f;
    private bool loadingNextGame;
    private bool paused;
    private float timeScaleBeforePause;
    private CursorLockMode cursorLockBeforePause;
    private bool cursorVisibleBeforePause;
    private bool musicWasPlaying;

    [Header("Round & Speed Progression")]
    [SerializeField, Min(1f)]
    private float speedIncreaseInterval = 14f;

    [SerializeField, Min(0.1f)]
    private float speedIncrement = 1f;

    [SerializeField, Min(0)]
    private int round1SpeedUps = 2; // 2 -> 3 -> 4 over 42s

    [SerializeField, Min(0f)]
    private float nightmareStartSpeedBonus = 1f; // Jumps to 5 at Nightmare start

    [SerializeField, Min(0)]
    private int nightmareSpeedUps = 3; // 5 -> 6 -> 7 -> 8 over 56s

    [SerializeField, Min(0.5f)]
    private float speedUpBannerDuration = 2.5f;

    [SerializeField, Min(0.5f)]
    private float roundCompletePause = 2.5f;

    [SerializeField, Min(0.5f)]
    private float nightmareIntroPause = 2f;

    [Header("Scoring & Catch")]
    [SerializeField, Min(0)]
    private int seenPenaltyPerSecond = 1;

    [SerializeField, Range(0.05f, 0.49f)]
    private float catchDistanceInCells = 0.3f;

    [SerializeField] private GameState state;
    [SerializeField] private int currentSeed;

    private readonly PlayerSlotState[] slots = new PlayerSlotState[MaxPlayers];
    private readonly List<PlayerMovement> activePlayers = new List<PlayerMovement>(MaxPlayers);
    private readonly List<int> activeSlotIndices = new List<int>(MaxPlayers);

    private GameSaveStore saves;
    private GameUI ui;
    private bool recordsLoaded;

    private int currentRound;
    private double roundElapsed;
    private double currentRoundDuration;
    private int currentRoundMaxSpeedUps;
    private int speedUpsTriggered;

    private double runSpeedInterval;
    private float runSpeedIncrement;
    private float runNightmareStartBonus;
    private int runPenalty;

    private double totalElapsed;
    private double seenSeconds;

    private double transitionTimer;
    private bool nightmarePrepared;

    private Vector3[] previousPlayers;
    private string saveError = "";

    private int score;
    private int captureCount;
    private double freeSeconds;
    private double capturedSeconds;
    private double holdElapsed;
    private double stunRemaining;

    private string CurrentRoundName =>
        currentRound == 1 ? "Round 1" : "Round 2";

    private double RoundTimeLeft => Math.Max(0, currentRoundDuration - roundElapsed);
    private bool IsRoundActive => state == GameState.Playing || state == GameState.RoundTransition;

    private void OnEnable()
    {
        QualitySettings.vSyncCount = 0;
        QualitySettings.maxQueuedFrames = 1;
        Application.targetFrameRate = 240;

        InputSystem.pollingFrequency = 500f;
    }

    private void OnDisable()
    {
        if (paused)
            SetPaused(false);
        if (ui != null)
            ui.SetRescueEffects(-1f, -1f);
    }

    private void Start()
    {
        state = GameState.Starting;
        if (!PlayerSelectionSession.CopyTo(slots))
        {
            ShowMenu();
            return;
        }

        ui = GetComponent<GameUI>();

        if (ui == null)
        {
            ui = gameObject.AddComponent<GameUI>();
        }

        if (!ui.Build(this, players, boss))
        {
            enabled = false;
            return;
        }

        saves = new GameSaveStore(Application.persistentDataPath);

        Debug.Log("Save file: " + saves.SavePath, this);

        ui.ShowInstructions(Play);
    }

    // Checks scene references and configures only the selected players for Round 1.
    private bool PrepareActors(int seed)
    {
        if (grid == null || boss == null || players == null || players.Length == 0)
        {
            ShowError("Assign Grid, Boss and Players on GameController.");
            return false;
        }

        if (grid.cellSize <= 0f || !boss.isActiveAndEnabled)
        {
            ShowError("Use a positive Cell Size and enable the boss.");
            return false;
        }

        int ready = Array.FindAll(slots, slot => slot.IsReady).Length;
        if (ready < MinimumPlayers)
        {
            ShowMenu();
            return false;
        }

        boss.Release();
        activePlayers.Clear();
        activeSlotIndices.Clear();

        for (int i = 0; i < MaxPlayers; i++)
        {
            bool hasActor = i < players.Length && players[i] != null;

            if (!slots[i].IsReady)
            {
                if (hasActor)
                {
                    players[i].gameObject.SetActive(false);
                }

                continue;
            }

            if (!hasActor)
            {
                ShowError(
                    $"Player {i + 1} is selected, but GameController.players[{i}] is not assigned."
                );

                return false;
            }

            if (!slots[i].IsDeviceAvailable)
            {
                ShowMenu();
                return false;
            }

            players[i].gameObject.SetActive(true);

            if (!players[i].Initialize(grid, slots[i].mode, slots[i].gamepadDeviceId))
            {
                ShowError($"Check Player {i + 1}'s Start Cell and speed.");
                return false;
            }

            activePlayers.Add(players[i]);
            activeSlotIndices.Add(i);
        }

        if (!boss.Initialize(grid, activePlayers.ToArray(), seed, boss.BaseSpeed))
        {
            ShowError("Check the boss's Start Cell and speed.");
            return false;
        }

        return true;
    }

    // Resets actors to their start cells for Nightmare Round with the escalated boss speed.
    private void PrepareNightmareActors()
    {
        for (int i = 0; i < activePlayers.Count; i++)
        {
            int slotIndex = activeSlotIndices[i];
            activePlayers[i].Initialize(
                grid,
                slots[slotIndex].mode,
                slots[slotIndex].gamepadDeviceId
            );
        }

        float nightmareStartSpeed = boss.CurrentSpeed + runNightmareStartBonus;
        int nightmareSeed = unchecked(currentSeed * 31 + 17);

        boss.Initialize(grid, activePlayers.ToArray(), nightmareSeed, nightmareStartSpeed);
    }

    // Starts a fresh match at Round 1 and saves the seed to use next time.
    public void Play()
    {
        if (loadingNextGame || state == GameState.Playing || state == GameState.RoundTransition)
            return;

        if (!recordsLoaded)
        {
            recordsLoaded = saves.Load(out saveError);

            if (!recordsLoaded)
            {
                ShowError(saveError);
                return;
            }
        }

        currentSeed = saves.Data.nextBossSeed;

        if (!PrepareActors(currentSeed))
            return;

        saves.Data.nextBossSeed =
            currentSeed == int.MaxValue ? 1 : currentSeed + 1;

        if (!saves.Save(out saveError))
        {
            saves.Data.nextBossSeed = currentSeed;
            ShowError(saveError);
            return;
        }

        runSpeedInterval = Math.Max(1.0, speedIncreaseInterval);
        runSpeedIncrement = Mathf.Max(0.1f, speedIncrement);
        runNightmareStartBonus = Mathf.Max(0f, nightmareStartSpeedBonus);
        runPenalty = Math.Max(0, seenPenaltyPerSecond);

        totalElapsed = 0;
        seenSeconds = freeSeconds = capturedSeconds = holdElapsed = stunRemaining = 0;
        score = captureCount = 0;

        BeginRoundConfig(1, Math.Max(0, round1SpeedUps));

        previousPlayers = new Vector3[activePlayers.Count];
        state = GameState.Playing;

        ui.ShowPlaying();
        ui.HideAnnouncement();
        UpdateHud();
    }

    private void BeginRoundConfig(int roundNumber, int maxSpeedUps)
    {
        currentRound = roundNumber;
        roundElapsed = 0;
        speedUpsTriggered = 0;
        currentRoundMaxSpeedUps = maxSpeedUps;
        currentRoundDuration = (maxSpeedUps + 1) * runSpeedInterval;
    }

    // Advances round transitions and active gameplay.
    private void Update()
    {
        if (loadingNextGame || SceneLoadTransition.IsActive) return;

        if (IsRoundActive && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            SetPaused(!paused);
            return;
        }

        if (paused)
            return;

        if (state == GameState.RoundTransition)
        {
            TickRoundTransition(Time.deltaTime);
            return;
        }

        if (state != GameState.Playing)
            return;

        double dt = Math.Min(Time.deltaTime, RoundTimeLeft);
        if (boss.Captive != null)
            dt = Math.Min(dt, RescueDeadline - holdElapsed);
        if (dt <= 0)
            return;

        TickMatch(dt);
        if (state != GameState.Playing)
            return;
        if (boss.Captive != null && holdElapsed >= RescueDeadline)
        {
            EndMatch(GameState.RescueTimedOut);
            return;
        }
        if (RoundTimeLeft <= 1e-7)
        {
            if (currentRound == 1)
                StartNightmareTransition();
            else
                EndMatch(GameState.Victory);
            return;
        }
        CheckSpeedEscalation();
        double held = boss.Captive != null ? holdElapsed : 0.0;
        ui.SetRescueEffects(
            (float)(held - RescueWarningStart),
            (float)(held - RescueShakeStart)
        );
        UpdateHud();
    }

    private void TickMatch(double dt)
    {
        Vector3 previousBoss = boss.transform.position;
        bool carrying = boss.Captive != null;
        bool seen = !carrying && boss.CanSeeAnyPlayer();
        Vector2Int? blockedCell = carrying || stunRemaining > 0 ? grid.WorldToCell(previousBoss) : null;
        PlayerMovement bumpRescuer = null;
        Vector2Int bumpDirection = Vector2Int.zero;
        for (int i = 0; i < activePlayers.Count; i++)
        {
            previousPlayers[i] = activePlayers[i].Position;
            Vector2Int bump = activePlayers[i].Tick((float)dt, blockedCell);
            if (carrying && bumpRescuer == null && bump != Vector2Int.zero)
            {
                bumpRescuer = activePlayers[i];
                bumpDirection = bump;
            }
        }
        if (bumpRescuer != null)
        {
            AccountTime(dt, true, false);
            CompleteRescue(bumpRescuer, new Vector3(bumpDirection.x, 0f, bumpDirection.y));
            return;
        }

        double stunned = Math.Min(stunRemaining, dt);
        stunRemaining -= stunned;
        if (stunned > 0)
            boss.SetStunRemaining(stunRemaining);
        if (stunned >= dt)
        {
            AccountTime(dt, false, seen);
            return;
        }

        boss.Tick((float)(dt - stunned));
        // During a partial stun frame the boss only moves over the remaining interval.
        double start = stunned / dt;
        for (int i = 0; i < activePlayers.Count; i++)
            previousPlayers[i] = Vector3.Lerp(previousPlayers[i], activePlayers[i].Position, (float)start);
        double movingTime = dt - stunned;
        AccountTime(stunned, false, seen);

        double contact = FindContact(previousBoss, 0, out PlayerMovement touched);
        if (touched == null)
        {
            AccountTime(movingTime, carrying, seen);
            return;
        }

        AccountTime(movingTime * contact, carrying, seen);
        if (!carrying)
        {
            captureCount++;
            ui.ShowCapture(captureCount);
            holdElapsed = 0;
            boss.PickUp(touched, bossCarryController, flailingController);
            if (captureCount == CaptureLimit)
            {
                EndMatch(GameState.CaptureLimitReached);
                return;
            }
            // Another player can make contact later in the very same frame.
            double rescue = FindContact(previousBoss, contact, out touched);
            if (touched == null)
            {
                AccountTime(movingTime * (1 - contact), true, false);
                return;
            }
            AccountTime(movingTime * (rescue - contact), true, false);
            contact = rescue;
        }

        // A fast rescuer can cross the boss before the frame ends. Use the side at first contact.
        Vector3 rescuerStart = previousPlayers[activePlayers.IndexOf(touched)];
        Vector3 away = Vector3.Lerp(previousBoss - rescuerStart,
            boss.transform.position - touched.Position, (float)contact);
        if (Mathf.Approximately(away.x, 0f) && Mathf.Approximately(away.z, 0f))
            away = (touched.Position - rescuerStart) - (boss.transform.position - previousBoss);
        CompleteRescue(touched, away);
        AccountTime(movingTime * (1 - contact), false, false);
    }

    private void CompleteRescue(PlayerMovement rescuer, Vector3 away)
    {
        boss.Rescue(rescuer, away);
        stunRemaining = 3.0;
        boss.SetStunRemaining(stunRemaining);
        ui.ShowNiceSave(boss.CarryAnchor);
    }

    private void AccountTime(double seconds, bool carrying, bool seen)
    {
        roundElapsed += seconds;
        totalElapsed += seconds;
        if (carrying)
        {
            int before = RoundRules.WholeSeconds(holdElapsed);
            holdElapsed += seconds;
            capturedSeconds += seconds;
            score = Math.Max(0, score - 3 * (RoundRules.WholeSeconds(holdElapsed) - before));
            return;
        }

        int earnedBefore = RoundRules.WholeSeconds(freeSeconds);
        int seenBefore = RoundRules.WholeSeconds(seenSeconds);
        freeSeconds += seconds;
        if (seen)
            seenSeconds += seconds;
        long change = 10L * (RoundRules.WholeSeconds(freeSeconds) - earnedBefore)
            - (long)runPenalty * (RoundRules.WholeSeconds(seenSeconds) - seenBefore);
        score = (int)Math.Clamp(score + change, 0L, int.MaxValue);
    }

    // Increases the boss's speed and plays the central speed-up animation.
    private void CheckSpeedEscalation()
    {
        int expectedSpeedUps = Math.Min(
            currentRoundMaxSpeedUps,
            (int)Math.Floor((roundElapsed + 1e-6) / runSpeedInterval)
        );

        while (speedUpsTriggered < expectedSpeedUps)
        {
            speedUpsTriggered++;
            boss.SetSpeed(boss.CurrentSpeed + runSpeedIncrement);

            bool finalSpeedUp = currentRound == 2 && speedUpsTriggered == currentRoundMaxSpeedUps;
            ui.ShowSpeedUp(finalSpeedUp ? "Final speedup!" : "Boss is speeding up!", speedUpBannerDuration);
        }
    }

    // Freezes gameplay briefly to show "Round Complete!" before starting Nightmare Round.
    private void StartNightmareTransition()
    {
        state = GameState.RoundTransition;
        transitionTimer = 0;
        nightmarePrepared = false;

        ui.SetRescueEffects(-1f, -1f);
        ui.ShowAnnouncement("Round Complete!", GameUI.RoundCompleteBannerColor, 0f);

        UpdateHud();
    }

    private void TickRoundTransition(float deltaTime)
    {
        transitionTimer += deltaTime;

        if (!nightmarePrepared && transitionTimer >= roundCompletePause)
        {
            nightmarePrepared = true;
            if (boss.Captive == null && stunRemaining <= 0)
                PrepareNightmareActors();
            else
                boss.SetSpeed(boss.CurrentSpeed + runNightmareStartBonus);
            BeginRoundConfig(2, Math.Max(0, nightmareSpeedUps));

            ui.ShowAnnouncement(
                "Nightmare Round!",
                GameUI.NightmareBannerColor,
                0f
            );

            UpdateHud();
        }

        if (transitionTimer >= roundCompletePause + nightmareIntroPause)
        {
            ui.HideAnnouncement();
            state = GameState.Playing;
            UpdateHud();
        }
    }

    // Checks whether an active player touched or crossed the boss during this frame.
    private double FindContact(Vector3 previousBoss, double start, out PlayerMovement touched)
    {
        touched = null;
        double earliest = -1;
        double radius = catchDistanceInCells * grid.cellSize;

        for (int i = 0; i < activePlayers.Count; i++)
        {
            if (activePlayers[i].IsCaptured)
                continue;

            Vector3 before = previousPlayers[i] - previousBoss;

            Vector3 after =
                activePlayers[i].Position - boss.transform.position;

            before = Vector3.Lerp(before, after, (float)start);
            double time = RoundRules.CatchFraction(
                before.x,
                before.z,
                after.x,
                after.z,
                radius
            );

            if (time >= 0 && (earliest < 0 || time < earliest))
            {
                earliest = time;
                touched = activePlayers[i];
            }
        }

        return touched == null ? -1 : start + (1 - start) * earliest;
    }

    // Updates the high-score record, saves the completed match, and shows its result.
    private void EndMatch(GameState outcome)
    {
        if (state != GameState.Playing)
            return;

        state = outcome;
        int finalScore = score;

        if (finalScore >= saves.Data.highScore)
        {
            saves.Data.highScore = finalScore;
            saves.Data.highScoreRoundElapsedSeconds = totalElapsed;
        }

        if (saves.Data.totalRoundsPlayed < int.MaxValue)
        {
            saves.Data.totalRoundsPlayed++;
        }

        bool saved = saves.Save(out saveError);

        ui.ShowResult(
            outcome switch
            {
                GameState.CaptureLimitReached => "You got caught too many times!",
                GameState.RescueTimedOut => "Your buddy got caught!",
                _ => null
            },
            finalScore,
            saves.Data.highScore,
            totalElapsed,
            RoundRules.WholeSeconds(capturedSeconds)
        );

        if (!saved)
        {
            ShowError(saveError);
        }
    }

    public void LoadNextGame()
    {
        if (loadingNextGame) return;
        loadingNextGame = SceneLoadTransition.TryLoad(NextGameScene, minigameMusic, musicFadeOutSeconds);
    }

    public void ShowMenu()
    {
        if (IsRoundActive && !paused)
            return;

        ReturnToIntro(PlayerSelectionSession.IntroScreen.PlayerSelect);
    }

    public void ShowMainMenu()
    {
        if (paused)
            ReturnToIntro(PlayerSelectionSession.IntroScreen.MainMenu);
    }

    private void ReturnToIntro(PlayerSelectionSession.IntroScreen screen)
    {
        if (loadingNextGame)
            return;
        loadingNextGame = true;
        PlayerSelectionSession.OpenInIntro(screen);
    }

    private void SetPaused(bool value)
    {
        paused = value;
        if (paused)
        {
            timeScaleBeforePause = Time.timeScale;
            cursorLockBeforePause = Cursor.lockState;
            cursorVisibleBeforePause = Cursor.visible;
            musicWasPlaying = minigameMusic != null && minigameMusic.isPlaying;
            if (musicWasPlaying)
                minigameMusic.Pause();

            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Time.timeScale = timeScaleBeforePause;
            Cursor.lockState = cursorLockBeforePause;
            Cursor.visible = cursorVisibleBeforePause;
            if (musicWasPlaying && minigameMusic != null)
                minigameMusic.UnPause();
        }

        if (ui != null)
            ui.ShowPauseMenu(paused);
    }

    private void UpdateHud()
    {
        ui.UpdateHud(
            CurrentRoundName,
            RoundTimeLeft,
            score,
            boss.CurrentPatrolStyle
        );
    }

    // Shows a useful error both on the overlay and in the Console.
    private void ShowError(string message)
    {
        if (state == GameState.Starting)
            ui.ShowStartError(message);
        else
            ui.SetStatus(message);
        Debug.LogError(message, this);
    }
}
