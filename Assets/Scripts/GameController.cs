using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class GameController : MonoBehaviour
{
    public const int MaxPlayers = 4;
    private const string NextGameScene = "Minigame 2";
    private const double RescueWarningStart = 3.0;
    private const double RescueShakeStart = 7.0;
    private const double RescueDeadline = 12.0;
    private const int FinalRound = 3;
    private const string NightmareRoundName = "Nightmare Round";
    private const float RoundStartPause = 1.5f;
    private const double RandomSpeedInterval = 5.0;
    private const int MinRandomSpeed = 5;
    private const int MinRandomSpeedWithLargerGroup = 3;
    private const int MaxRandomSpeed = 7;
    private const double SightBurstChance = 0.10;
    private const double SightBurstDuration = 0.5;
    private const float SightBurstSpeed = 20f;

    private enum GameState
    {
        Starting,
        Playing,
        RoundTransition,
        CaptureLimitReached,
        Victory,
        RescueTimedOut,
        VisualGuide,
        RoundStarting
    }

    [SerializeField] private BoardGrid grid;
    [SerializeField] private BossMovement boss;
    [SerializeField] private PlayerMovement[] players;
    [SerializeField] private OfficeBirdFlyby birdFlyby;
    [SerializeField] private RoundTwoObstacles roundTwoObstacles;

    public const int MinimumPlayers = 2;
    public const int CaptureLimit = 8;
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
    private float nightmareStartSpeedBonus = 1f; // Jumps to 5 at the start of Round 2

    [SerializeField, Min(0)]
    private int nightmareSpeedUps = 1; // 5 -> 6 over 56s

    [SerializeField, Min(1f)]
    private float nightmareSpeedIncreaseInterval = 28f;

    [SerializeField, Min(5f)]
    private float finalRoundDuration = 56f;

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
    private FirstPlayGuide firstPlayGuide;
    private bool recordsLoaded;

    private int currentRound;
    private double roundElapsed;
    private double currentRoundDuration;
    private double currentRoundSpeedInterval;
    private int currentRoundMaxSpeedUps;
    private int speedUpsTriggered;

    private float runSpeedIncrement;
    private float runNightmareStartBonus;
    private int runPenalty;

    private double totalElapsed;
    private double seenSeconds;

    private double transitionTimer;
    private bool nextRoundPrepared;
    private float roundStartRemaining;

    private System.Random finalRoundRandom;
    private readonly bool[] previouslyVisible = new bool[MaxPlayers];
    private bool useSecondNotice;
    private int randomSpeed;
    private int BossSpeedReduction => activePlayers.Count >= 3 ? 1 : 0;
    private int RandomSpeedMinimum => BossSpeedReduction == 0 ? MinRandomSpeed : MinRandomSpeedWithLargerGroup;
    private int RandomSpeedMaximum => MaxRandomSpeed - BossSpeedReduction;
    private double nextRandomSpeedTime;
    private double sightBurstEndsAt;

    private Vector3[] previousPlayers;
    private string saveError = "";

    private int score;
    private int captureCount;
    private double freeSeconds;
    private double holdElapsed;
    private double stunRemaining;

    private string CurrentRoundName => currentRound == FinalRound ? NightmareRoundName : $"Round {currentRound}";

    private double RoundTimeLeft => Math.Max(0, currentRoundDuration - roundElapsed);
    private bool IsRoundActive => state == GameState.Playing || state == GameState.RoundTransition || state == GameState.RoundStarting;

    private void OnEnable()
    {
        QualitySettings.vSyncCount = 0;
        QualitySettings.maxQueuedFrames = 1;
        Application.targetFrameRate = 240;

        InputSystem.pollingFrequency = 500f;
    }

    private void OnDisable()
    {
        if (firstPlayGuide != null)
        {
            firstPlayGuide.Close();
            firstPlayGuide = null;
            state = GameState.Starting;
        }
        if (birdFlyby != null)
            birdFlyby.EndMatch();
        if (roundTwoObstacles != null)
            roundTwoObstacles.EndRound();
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

        float startingSpeed = Mathf.Max(0.01f, boss.BaseSpeed - BossSpeedReduction);
        if (!boss.Initialize(grid, activePlayers.ToArray(), seed, startingSpeed))
        {
            ShowError("Check the boss's Start Cell and speed.");
            return false;
        }

        return true;
    }

    // Resets free actors to their start cells and builds a new boss patrol.
    private void ResetRoundActors(int seed, float startingSpeed)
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

        boss.Initialize(grid, activePlayers.ToArray(), seed, startingSpeed);
    }

    // Starts a fresh match at Round 1 and saves the seed to use next time.
    public void Play()
    {
        if (loadingNextGame || IsRoundActive || state == GameState.VisualGuide)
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

        runSpeedIncrement = Mathf.Max(0.1f, speedIncrement);
        runNightmareStartBonus = Mathf.Max(0f, nightmareStartSpeedBonus);
        runPenalty = Math.Max(0, seenPenaltyPerSecond);

        totalElapsed = 0;
        seenSeconds = freeSeconds = holdElapsed = stunRemaining = 0;
        score = captureCount = 0;
        useSecondNotice = false;

        BeginRoundConfig(1, Math.Max(0, round1SpeedUps));

        previousPlayers = new Vector3[activePlayers.Count];
        Camera view = Camera.main;
        if (view != null && FirstPlayGuide.TryBegin(FirstPlayGuide.Game.AvoidTheBoss))
        {
            state = GameState.VisualGuide;
            firstPlayGuide = ui.CreateFirstPlayGuide(view);
            firstPlayGuide.StartCoroutine(ShowFirstPlayGuide(firstPlayGuide));
            return;
        }

        PrepareRoundStart();
    }

    private IEnumerator ShowFirstPlayGuide(FirstPlayGuide guide)
    {
        Vector3 playerCenter = Vector3.zero;
        foreach (PlayerMovement player in activePlayers)
            playerCenter += player.Position;
        playerCenter = playerCenter / activePlayers.Count + Vector3.up * 0.7f;

        yield return guide.ShowActors(playerCenter, 2f, "This is YOU", new Vector2(-110f, 180f), activePlayers);
        Vector3 bossCenter = boss.transform.position + Vector3.up * 0.8f;
        yield return guide.ShowActors(bossCenter, 2.35f, "This is your BOSS", new Vector2(0f, 145f), new[] { boss },
            highlight: FirstPlayGuide.BossGlowColor);
        yield return guide.ShowGrid(grid);

        firstPlayGuide = null;
        guide.Close();
        PrepareRoundStart();
    }

    private void PrepareRoundStart()
    {
        state = GameState.RoundStarting;
        roundStartRemaining = RoundStartPause;

        if (currentRound == 1)
            ui.ShowPlaying();
        ui.HideAnnouncement();
        UpdateHud();
    }

    private void TickRoundStart(float deltaTime)
    {
        roundStartRemaining -= deltaTime;
        if (roundStartRemaining > 0f)
            return;

        state = GameState.Playing;
        if (currentRound == 1)
        {
            if (birdFlyby != null)
                birdFlyby.BeginMatch();
        }
        else if (roundTwoObstacles != null)
        {
            int typeLimit = currentRound == FinalRound ? 3 : 2;
            int obstacleSeed = unchecked(currentSeed * 37 + (currentRound == FinalRound ? 24 : 23));
            roundTwoObstacles.BeginRound(grid, boss, activePlayers, ui, obstacleSeed, typeLimit);
        }
    }

    private void BeginRoundConfig(int roundNumber, int maxSpeedUps)
    {
        currentRound = roundNumber;
        Array.Clear(previouslyVisible, 0, previouslyVisible.Length);
        roundElapsed = 0;
        speedUpsTriggered = 0;
        currentRoundMaxSpeedUps = maxSpeedUps;
        currentRoundSpeedInterval = Math.Max(1.0,
            roundNumber == 2 ? nightmareSpeedIncreaseInterval : speedIncreaseInterval);
        currentRoundDuration = roundNumber == FinalRound
            ? Math.Max(RandomSpeedInterval, finalRoundDuration)
            : (maxSpeedUps + 1) * currentRoundSpeedInterval;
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

        if (state == GameState.RoundStarting)
        {
            TickRoundStart(Time.deltaTime);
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
            if (currentRound < FinalRound)
                StartRoundTransition();
            else
                EndMatch(GameState.Victory);
            return;
        }
        if (currentRound == FinalRound)
            CheckRandomSpeedChange();
        else
            CheckSpeedEscalation();
        if (currentRound >= 2 && roundTwoObstacles != null)
            roundTwoObstacles.Tick(roundElapsed);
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
        bool seen = CheckSightings(carrying);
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

        double movingTime = dt - stunned;
        if (currentRound == FinalRound && sightBurstEndsAt > roundElapsed + stunned)
        {
            double boostedTime = Math.Min(movingTime, sightBurstEndsAt - roundElapsed - stunned);
            // Integrate the burst and regular speeds if the burst expires within this frame.
            float speed = Mathf.Lerp(boss.CurrentSpeed, SightBurstSpeed - BossSpeedReduction, (float)(boostedTime / movingTime));
            boss.Tick((float)movingTime, speed);
        }
        else
        {
            boss.Tick((float)movingTime);
        }
        // During a partial stun frame the boss only moves over the remaining interval.
        double start = stunned / dt;
        for (int i = 0; i < activePlayers.Count; i++)
            previousPlayers[i] = Vector3.Lerp(previousPlayers[i], activePlayers[i].Position, (float)start);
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
            OfficeSounds.PlayCapture();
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
        OfficeSounds.PlayRescue();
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
            (int)Math.Floor((roundElapsed + 1e-6) / currentRoundSpeedInterval)
        );

        while (speedUpsTriggered < expectedSpeedUps)
        {
            speedUpsTriggered++;
            boss.SetSpeed(boss.CurrentSpeed + runSpeedIncrement);

            bool finalSpeedUp = currentRound == 2 && speedUpsTriggered == currentRoundMaxSpeedUps;
            ui.ShowSpeedUp(finalSpeedUp ? "Final speedup!" : "Boss is speeding up!", speedUpBannerDuration,
                playWarning: !finalSpeedUp);
        }
    }

    private bool CheckSightings(bool carrying)
    {
        bool finalRound = currentRound == FinalRound;
        bool anyVisible = false;
        bool newSighting = false;
        for (int i = 0; i < activePlayers.Count; i++)
        {
            bool visible = boss.IsVisible(activePlayers[i]);
            if (visible && !previouslyVisible[i])
            {
                newSighting = true;
                if (finalRound && finalRoundRandom.NextDouble() < SightBurstChance)
                    sightBurstEndsAt = roundElapsed + SightBurstDuration;
            }

            previouslyVisible[i] = visible;
            anyVisible |= visible;
        }

        if (newSighting)
        {
            ui.ShowBossNotice();
            OfficeSounds.PlayBossNotice(useSecondNotice);
            useSecondNotice = !useSecondNotice;
        }

        return anyVisible && !carrying;
    }

    private void CheckRandomSpeedChange()
    {
        int minimum = RandomSpeedMinimum;
        int speedCount = RandomSpeedMaximum - minimum + 1;
        while (roundElapsed >= nextRandomSpeedTime)
        {
            // Pick a different speed even if a sight burst is currently active.
            int offset = finalRoundRandom.Next(1, speedCount);
            randomSpeed = minimum + (randomSpeed - minimum + offset) % speedCount;
            boss.SetSpeed(randomSpeed);
            nextRandomSpeedTime += RandomSpeedInterval;
        }
    }

    private void StartRoundTransition()
    {
        state = GameState.RoundTransition;
        transitionTimer = 0;
        nextRoundPrepared = false;
        if (currentRound == 2 && roundTwoObstacles != null)
            roundTwoObstacles.EndRound();

        ui.SetRescueEffects(-1f, -1f);
        ui.ShowAnnouncement("Round Complete!", GameUI.RoundCompleteBannerColor, 0f);

        UpdateHud();
    }

    private void TickRoundTransition(float deltaTime)
    {
        transitionTimer += deltaTime;

        if (!nextRoundPrepared && transitionTimer >= roundCompletePause)
        {
            nextRoundPrepared = true;
            int nextRound = currentRound + 1;
            bool isFinalRound = nextRound == FinalRound;
            int seed = unchecked(currentSeed * 31 + 17);
            float startingSpeed = boss.CurrentSpeed + runNightmareStartBonus;
            if (isFinalRound)
            {
                seed = unchecked(currentSeed * 41 + 29);
                finalRoundRandom = new System.Random(seed);
                randomSpeed = finalRoundRandom.Next(RandomSpeedMinimum, RandomSpeedMaximum + 1);
                startingSpeed = randomSpeed;
                nextRandomSpeedTime = RandomSpeedInterval;
                sightBurstEndsAt = 0;
            }

            if (boss.Captive == null && stunRemaining <= 0)
                ResetRoundActors(seed, startingSpeed);
            else
                boss.SetSpeed(startingSpeed);
            BeginRoundConfig(nextRound, isFinalRound ? 0 : Math.Max(0, nightmareSpeedUps));

            ui.ShowAnnouncement(
                $"{CurrentRoundName}!",
                GameUI.NightmareBannerColor,
                0f
            );

            UpdateHud();
        }

        if (transitionTimer >= roundCompletePause + nightmareIntroPause)
            PrepareRoundStart();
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
        OfficeSounds.PlayGameEnd();
        if (birdFlyby != null)
            birdFlyby.EndMatch();
        if (roundTwoObstacles != null)
            roundTwoObstacles.EndRound();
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
            saves.Data.highScore
        );

        if (!saved)
        {
            ShowError(saveError);
        }
    }

    public void LoadNextGame() => LoadGame(NextGameScene);

    internal void LoadGame(string scene)
    {
        if (loadingNextGame || SceneLoadTransition.IsActive) return;
        bool wasPaused = paused;
        if (wasPaused) SetPaused(false);
        loadingNextGame = SceneLoadTransition.TryLoad(scene, minigameMusic, musicFadeOutSeconds);
        if (!loadingNextGame && wasPaused) SetPaused(true);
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

    internal void ShowGameSelect()
    {
        if (paused)
            ReturnToIntro(PlayerSelectionSession.IntroScreen.GameSelect);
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
