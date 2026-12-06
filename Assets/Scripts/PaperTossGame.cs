using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
public sealed class PaperTossGame : OfficeMenuUI
{
    [Serializable]
    private struct Station
    {
        public Transform chair;
        public Transform computer;
        public Vector3 hipOffset;
        public GameObject character;
    }

    private sealed class Player
    {
        public PlayerSlotState slot;
        public PaperTossPlayer actor;
        public TMP_Text scoreLabel;
        public RectTransform meter;
        public Texture2D gradient;
        public RectTransform marker;
        public Color32[] pixels = new Color32[256];
        public int number;
        public int score;
        public bool aiming;
        public bool throwing;
        public bool beingCaptured;
        public float aimStarted;
        public float greenCenter;
        public GameObject paper;
        public GameObject heldBomb;
        public double releaseTime = double.PositiveInfinity;
    }

    private readonly struct ReleasedShot
    {
        public readonly Player player;
        public readonly double time;
        public readonly float timing;

        public ReleasedShot(Player player, double time, float timing)
        {
            this.player = player;
            this.time = time;
            this.timing = timing;
        }
    }

    private const float GreenRadius = 0.065f;
    private const float OrangeRadius = 0.18f;
    private const float MeterWidth = 134f;
    private const float SweepSeconds = 0.85f;
    private const float ThrowSeconds = 0.5f;
    private const float ReleaseSeconds = 0.15f;
    private const int RoundCount = 2;
    private const string NextGameScene = "Minigame 3";
    private const float RoundSeconds = 90f;
    private const float BoogieGrantSeconds = RoundSeconds / 2f;
    private const float DanceSeconds = 9f;
    private const float BombFlightSeconds = 0.56f;
    private const float BombAudioLeadSeconds = 0.15f;
    private const string BombResource = "Paper Toss Boogie Bomb";
    private const int FirstPeekRollSecond = 4;
    private const float LastPossiblePeek = RoundSeconds - PaperTossBoss.PeekSeconds;
    private const float PeekChancePerSecond = 0.10f;
    private static readonly int[] PeekWeights = { 18, 18, 18, 18, 13, 10, 5 };

    private static readonly Color Red = new Color32(225, 57, 65, 255);
    private static readonly Color Orange = new Color32(251, 149, 49, 255);
    private static readonly Color Green = new Color32(68, 217, 120, 255);

    [SerializeField] private Camera mainCamera;
    [SerializeField] private BoxCollider basketOpening;
    [SerializeField] private GameObject paperPrefab;
    [SerializeField] private RuntimeAnimatorController typing;
    [SerializeField] private Station[] stations;
    [SerializeField] private PaperTossBoss boss;
    [SerializeField] private AudioClip throwSound;
    [SerializeField] private AudioClip trashCanSound;
    [SerializeField] private AudioClip typingLoop;

    private readonly List<Player> players = new List<Player>(GameController.MaxPlayers);
    private readonly List<ReleasedShot> releasedShots = new List<ReleasedShot>(GameController.MaxPlayers);
    private readonly CapturedPlayerOutline bombTargetOutline = new CapturedPlayerOutline(new Color(2f, 0.06f, 0.85f));
    private Vector3 rimCenter;
    private float rimRadius;
    private float floorHeight;
    private RectTransform hud;
    private AudioSource effectsAudio;
    private AudioSource typingAudio;
    private AudioSource boogieAudio;
    private Player boogieAudioTarget;
    private TMP_Text roundLabel;
    private TMP_Text timerLabel;
    private TMP_Text roundBanner;
    private int round;
    private int nextPeekRollSecond;
    private int lastDisplayedSecond = -1;
    private int shotsInFlight;
    private float roundElapsed;
    private float peekStarted;
    private bool roundPlaying;
    private bool matchFinished;
    private PaperTossResults results;
    private PaperTossBombAssets bombAssets;
    private bool bombGranted;
    private Player bombHolder;
    private int bombTargetIndex;
    private float bombGrantedAt;
    private Player dancingPlayer;
    private RectTransform bombPrompt;
    private TMP_Text selectKey;
    private TMP_Text throwKey;
    private GameObject pauseOverlay;
    private Button pauseNextGame;
    private bool paused;
    private float timeScaleBeforePause;
    private bool audioPausedBefore;
    private bool cursorVisibleBeforePause;
    private CursorLockMode cursorLockBeforePause;

    private void OnEnable() => InputSystem.onEvent += RecordRelease;

    private void OnDisable()
    {
        InputSystem.onEvent -= RecordRelease;
        bombTargetOutline.Show(null);
        if (paused)
            SetPaused(false);
        if (typingAudio != null)
            typingAudio.Stop();
        if (boogieAudio != null)
            boogieAudio.Stop();
    }

    protected override void OnDestroy()
    {
        bombTargetOutline.Dispose();
        base.OnDestroy();
    }

    private void Start()
    {
        mainCamera.rect = new Rect(0f, 0f, 1f, 1f);
        Bounds opening = basketOpening.bounds;
        rimCenter = new Vector3(opening.center.x, opening.max.y, opening.center.z);
        rimRadius = Mathf.Min(opening.extents.x, opening.extents.z);
        floorHeight = basketOpening.transform.parent.position.y + 0.06f;
        effectsAudio = gameObject.AddComponent<AudioSource>();
        effectsAudio.playOnAwake = false;
        boss.Initialize(rimCenter, effectsAudio);

        bombAssets = Resources.Load<PaperTossBombAssets>(BombResource);
        if (bombAssets == null || !bombAssets.IsComplete)
        {
            Debug.LogError($"The {BombResource} asset needs a bomb prefab, burst prefab, dance controller, and impact sound.", this);
            bombAssets = null;
        }
        else
        {
            boogieAudio = gameObject.AddComponent<AudioSource>();
            boogieAudio.playOnAwake = false;
            boogieAudio.clip = bombAssets.impactSound;
            boogieAudio.volume = 0.85f;
        }

        var slots = new PlayerSlotState[GameController.MaxPlayers];
        if (!PlayerSelectionSession.CopyTo(slots))
        {
            // Opening this scene directly in the editor gives both keyboard layouts a seat.
            slots[0].mode = PlayerControlMode.Wasd;
            slots[1].mode = PlayerControlMode.Arrows;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (!slots[i].IsReady)
                continue;

            Station station = stations[i];
            GameObject model = Instantiate(station.character, station.chair.position, station.chair.rotation, transform);
            model.name = $"Player {i + 1}";
            Animator animator = model.GetComponentInChildren<Animator>(true);
            PaperTossPlayer actor = animator != null ? animator.gameObject.AddComponent<PaperTossPlayer>() : null;
            if (actor == null || !actor.Initialize(model.transform, station.chair, station.computer, rimCenter,
                    station.hipOffset, typing))
            {
                Debug.LogError($"Paper Toss player {i + 1} needs a humanoid rig with hips, head and right hand.", model);
                Destroy(model);
                continue;
            }

            players.Add(new Player { slot = slots[i], actor = actor, number = i + 1 });
        }

        CreateHudCanvas();
        RectTransform instructions = CreateRect("Trash Basketball Instructions", hud, Vector2.zero, Vector2.zero);
        instructions.anchorMin = Vector2.zero;
        instructions.anchorMax = Vector2.one;
        instructions.gameObject.AddComponent<MinigameInstructions>().ShowPaperToss(instructions, BeginMatch);
    }

    private void BeginMatch()
    {
        BuildHud();
        if (typingLoop != null)
        {
            typingAudio = gameObject.AddComponent<AudioSource>();
            typingAudio.playOnAwake = false;
            typingAudio.clip = typingLoop;
            typingAudio.loop = true;
            typingAudio.volume = 0.22f;
            typingAudio.Play();
        }
        StartRound();
    }

    private void Update()
    {
        if (round == 0 || SceneLoadTransition.IsActive)
            return;

        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            if (matchFinished)
                OpenPlayerSelect();
            else
                SetPaused(!paused);
            return;
        }

        if (paused || !roundPlaying)
            return;

        roundElapsed += Time.deltaTime;
        if (roundElapsed >= RoundSeconds)
        {
            StartCoroutine(CompleteRound());
            return;
        }

        UpdateRoundTimer();
        UpdateBossPeeks();
        if (dancingPlayer != null && dancingPlayer.actor.IsDancing && !dancingPlayer.beingCaptured)
            TryCapturePlayer(dancingPlayer);
        UpdateBoogieBomb();

        releasedShots.Clear();
        foreach (Player player in players)
        {
            double releaseTime = player.releaseTime;
            player.releaseTime = double.PositiveInfinity;
            if (player.throwing || player.beingCaptured || player == bombHolder || player.actor.IsDancing)
                continue;

            ButtonControl button = AimButton(player.slot);
            if (player.aiming && button == null)
            {
                CancelAim(player);
                continue;
            }

            if (button?.wasPressedThisFrame == true && !player.aiming)
                BeginAim(player);

            if (!player.aiming)
                continue;

            float progress = Mathf.PingPong((Time.time - player.aimStarted) / SweepSeconds, 1f);
            player.marker.anchoredPosition = new Vector2((progress - 0.5f) * MeterWidth, 0f);
            float cockWeight = Mathf.SmoothStep(0f, 1f, (Time.time - player.aimStarted) / ReleaseSeconds);
            player.actor.Pose(0f, cockWeight, 0f);
            if (button.wasReleasedThisFrame || !button.isPressed)
                releasedShots.Add(new ReleasedShot(player, releaseTime, progress));
        }

        if (releasedShots.Count > 1)
            releasedShots.Sort(CompareReleases);
        foreach (ReleasedShot shot in releasedShots)
        {
            PlaySound(throwSound, 0.65f);
            if (!TryCapturePlayer(shot.player))
                ShootPaper(shot.player, shot.timing);
        }
    }

    private void UpdateBossPeeks()
    {
        boss.UpdatePeek(roundElapsed - peekStarted);
        int elapsedSecond = Mathf.FloorToInt(roundElapsed);
        if (elapsedSecond < nextPeekRollSecond)
            return;

        nextPeekRollSecond = elapsedSecond + 1;
        if (!boss.CanStartPeek || roundElapsed > LastPossiblePeek)
            return;

        if (UnityEngine.Random.value < PeekChancePerSecond)
        {
            peekStarted = roundElapsed;
            boss.StartPeek(PickPeekAngle(UnityEngine.Random.Range(0, 100)));
        }
    }

    private static int CompareReleases(ReleasedShot first, ReleasedShot second)
    {
        int byTime = first.time.CompareTo(second.time);
        return byTime != 0 ? byTime : first.player.number.CompareTo(second.player.number);
    }

    private void RecordRelease(InputEventPtr inputEvent, InputDevice device)
    {
        if (paused || !roundPlaying || (!inputEvent.IsA<StateEvent>() && !inputEvent.IsA<DeltaStateEvent>()))
            return;

        foreach (Player player in players)
        {
            ButtonControl button = AimButton(player.slot);
            if (button == null || button.device != device || !button.isPressed
                || !button.ReadValueFromEvent(inputEvent, out float value))
                continue;

            if (value <= button.pressPointOrDefault * InputSystem.settings.buttonReleaseThreshold)
                player.releaseTime = Math.Min(player.releaseTime, inputEvent.time);
        }
    }

    private void StartRound()
    {
        round++;
        foreach (Player player in players)
            player.releaseTime = double.PositiveInfinity;
        roundElapsed = 0f;
        nextPeekRollSecond = FirstPeekRollSecond;
        lastDisplayedSecond = -1;
        bombGranted = false;
        dancingPlayer = null;

        roundPlaying = true;
        UpdateRoundTimer();
    }

    internal static int PickPeekAngle(int roll)
    {
        for (int i = 0; i < PeekWeights.Length - 1; i++)
        {
            roll -= PeekWeights[i];
            if (roll < 0)
                return i;
        }
        return PeekWeights.Length - 1;
    }

    private void UpdateRoundTimer()
    {
        int seconds = Mathf.CeilToInt(Mathf.Max(0f, RoundSeconds - roundElapsed));
        if (seconds == lastDisplayedSecond)
            return;
        lastDisplayedSecond = seconds;
        roundLabel.text = $"Round {round}";
        timerLabel.text = $"Time Left: {seconds / 60}:{seconds % 60:00}";
    }

    private IEnumerator CompleteRound()
    {
        roundPlaying = false;
        UpdateRoundTimer();
        boss.EndPeek();
        ClearHeldBomb();
        foreach (Player player in players)
            if (player.aiming)
                CancelAim(player);

        roundBanner.text = "Round Complete!";
        roundBanner.transform.parent.gameObject.SetActive(true);
        yield return new WaitForSeconds(2.5f);
        while (HasPendingActions())
            yield return null;

        roundBanner.transform.parent.gameObject.SetActive(false);
        if (round < RoundCount)
        {
            StartRound();
            yield break;
        }
        ShowResults();
    }

    private bool HasPendingActions()
    {
        if (shotsInFlight > 0 || (dancingPlayer != null && dancingPlayer.actor.IsDancing))
            return true;
        foreach (Player player in players)
            if (player.throwing || player.beingCaptured)
                return true;
        return false;
    }

    private void CancelAim(Player player)
    {
        Destroy(player.paper);
        player.paper = null;
        player.aiming = false;
        player.meter.gameObject.SetActive(false);
        player.actor.Pose(0f, 0f, 0f);
    }

    private bool TryCapturePlayer(Player player)
    {
        if (!boss.TryClaimGrab(player.actor, () => StopBoogieAudio(player), out IEnumerator grab))
            return false;

        StartCoroutine(CapturePlayer(player, grab));
        return true;
    }

    private IEnumerator CapturePlayer(Player player, IEnumerator grab)
    {
        player.beingCaptured = true;
        if (player.aiming)
            CancelAim(player);
        yield return grab;
        player.beingCaptured = false;
    }

    private void OpenPlayerSelect() => OpenIntro(PlayerSelectionSession.IntroScreen.PlayerSelect);

    private void OpenMainMenu() => OpenIntro(PlayerSelectionSession.IntroScreen.MainMenu);

    private void OpenIntro(PlayerSelectionSession.IntroScreen screen)
    {
        if (paused)
            SetPaused(false);
        enabled = false;
        PlayerSelectionSession.OpenInIntro(screen);
    }

    private void LoadNextGame()
    {
        if (paused && SceneLoadTransition.TryLoad(NextGameScene))
            SetPaused(false);
    }

    private void SetPaused(bool value)
    {
        paused = value;
        if (paused)
        {
            timeScaleBeforePause = Time.timeScale;
            audioPausedBefore = AudioListener.pause;
            cursorVisibleBeforePause = Cursor.visible;
            cursorLockBeforePause = Cursor.lockState;
            foreach (Player player in players)
            {
                player.releaseTime = double.PositiveInfinity;
                if (player.aiming)
                    CancelAim(player);
            }

            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            pauseOverlay.SetActive(true);
            pauseNextGame.Select();
        }
        else
        {
            Time.timeScale = timeScaleBeforePause;
            AudioListener.pause = audioPausedBefore;
            Cursor.lockState = cursorLockBeforePause;
            Cursor.visible = cursorVisibleBeforePause;
            if (pauseOverlay != null)
                pauseOverlay.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
        }
    }

    private void LateUpdate()
    {
        if (round == 0 || matchFinished)
            return;

        foreach (Player player in players)
        {
            if (player.paper != null)
                player.paper.transform.position = player.actor.HandPosition;
            if (player.heldBomb != null)
                player.heldBomb.transform.SetPositionAndRotation(player.actor.HandPosition,
                    player.actor.transform.rotation);

            if (player.meter.gameObject.activeSelf)
            {
                Vector3 head = player.actor.HeadPosition;
                Vector3 screenPoint = mainCamera.WorldToScreenPoint(head);
                screenPoint.y = mainCamera.WorldToScreenPoint(head + Vector3.up * 0.25f).y;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, screenPoint, null, out Vector2 position);
                Rect bounds = hud.rect;
                player.meter.anchoredPosition = new Vector2(
                    Mathf.Clamp(position.x, bounds.xMin + MeterWidth / 2f + 6f, bounds.xMax - MeterWidth / 2f - 6f),
                    Mathf.Clamp(position.y + 12f, bounds.yMin + 14f, bounds.yMax - 16f));
            }
        }

        if (bombHolder != null)
        {
            Player target = players[bombTargetIndex];
            bombTargetOutline.Show(target.beingCaptured ? null : target.actor.ModelRoot);
            Vector3 head = bombHolder.actor.HeadPosition;
            Vector3 point = mainCamera.WorldToScreenPoint(head + Vector3.up * 0.3f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, point, null, out Vector2 position);
            Rect bounds = hud.rect;
            Vector2 halfSize = bombPrompt.sizeDelta * 0.5f;
            bombPrompt.anchoredPosition = new Vector2(
                Mathf.Clamp(position.x, bounds.xMin + halfSize.x, bounds.xMax - halfSize.x),
                Mathf.Clamp(position.y + halfSize.y, bounds.yMin + halfSize.y, bounds.yMax - halfSize.y));
        }
    }

    private static ButtonControl AimButton(PlayerSlotState slot) => slot.mode switch
    {
        PlayerControlMode.Wasd => Keyboard.current?.wKey,
        PlayerControlMode.Arrows => Keyboard.current?.upArrowKey,
        PlayerControlMode.RemoteGamepad => (InputSystem.GetDeviceById(slot.gamepadDeviceId) as Gamepad)?.buttonNorth,
        _ => null
    };

    private static ButtonControl SelectButton(PlayerSlotState slot) => slot.mode switch
    {
        PlayerControlMode.Wasd => Keyboard.current?.sKey,
        PlayerControlMode.Arrows => Keyboard.current?.downArrowKey,
        PlayerControlMode.RemoteGamepad => (InputSystem.GetDeviceById(slot.gamepadDeviceId) as Gamepad)?.buttonSouth,
        _ => null
    };

    private void UpdateBoogieBomb()
    {
        if (bombAssets == null)
            return;

        if (!bombGranted && roundElapsed >= BoogieGrantSeconds && players.Count > 1)
        {
            var eligible = players.FindAll(player => !player.throwing && !player.beingCaptured && AimButton(player.slot) != null);
            if (eligible.Count > 0)
            {
                GrantBoogieBomb(eligible[UnityEngine.Random.Range(0, eligible.Count)]);
                return;
            }
        }

        if (bombHolder == null)
            return;

        Player holder = bombHolder;
        ButtonControl throwButton = AimButton(holder.slot);
        if (throwButton == null || holder.heldBomb == null)
        {
            ClearHeldBomb();
            bombGranted = false;
            return;
        }

        int previousTarget = bombTargetIndex;
        if (SelectButton(holder.slot)?.wasPressedThisFrame == true || players[bombTargetIndex].beingCaptured)
            AdvanceBombTarget();
        if (bombTargetIndex != previousTarget)
            PlaySound(bombAssets.selectSound, 0.65f);

        Player target = players[bombTargetIndex];
        float cockWeight = Mathf.SmoothStep(0f, 1f, (Time.time - bombGrantedAt) / ReleaseSeconds);
        Vector3 targetSeat = target.actor.SeatPosition;
        holder.actor.Pose(1f, cockWeight, 0f, targetSeat);
        if (target.beingCaptured || !throwButton.wasPressedThisFrame)
            return;

        bombHolder = null;
        bombTargetOutline.Show(null);
        bombPrompt.gameObject.SetActive(false);
        PlaySound(throwSound, 0.65f);
        StartCoroutine(Throw(holder, targetSeat, () =>
        {
            GameObject bomb = holder.heldBomb;
            holder.heldBomb = null;
            if (bomb != null)
                StartCoroutine(FlyBoogieBomb(bomb.transform, target));
        }));
    }

    private void GrantBoogieBomb(Player player)
    {
        GameObject bomb = Instantiate(bombAssets.bombPrefab, player.actor.HandPosition, player.actor.transform.rotation, transform);
        bomb.transform.localScale *= 2f;
        if (player.aiming)
            CancelAim(player);

        player.heldBomb = bomb;
        bombGranted = true;
        bombGrantedAt = Time.time;
        bombHolder = player;
        bombTargetIndex = players.IndexOf(player);
        AdvanceBombTarget();
        if (players[bombTargetIndex] == player)
            bombTargetIndex = (bombTargetIndex + 1) % players.Count;

        player.actor.Pose(1f, 0f, 0f, players[bombTargetIndex].actor.SeatPosition);
        (selectKey.text, throwKey.text) = player.slot.mode switch
        {
            PlayerControlMode.Wasd => ("S", "W"),
            PlayerControlMode.Arrows => ("↓", "↑"),
            _ => ("A", "Y")
        };
        bombPrompt.gameObject.SetActive(true);
        PlaySound(bombAssets.grantSound, 0.8f);
    }

    private void AdvanceBombTarget()
    {
        int index = bombTargetIndex;
        for (int i = 0; i < players.Count; i++)
        {
            index = (index + 1) % players.Count;
            Player candidate = players[index];
            if (candidate == bombHolder || candidate.beingCaptured)
                continue;

            bombTargetIndex = index;
            return;
        }
    }

    private void ClearHeldBomb()
    {
        if (bombHolder == null)
            return;

        Destroy(bombHolder.heldBomb);
        bombHolder.heldBomb = null;
        bombHolder.actor.Pose(0f, 0f, 0f);
        bombHolder = null;
        bombTargetOutline.Show(null);
        bombPrompt.gameObject.SetActive(false);
    }

    private IEnumerator FlyBoogieBomb(Transform bomb, Player target)
    {
        shotsInFlight++;
        yield return AnimateArc(bomb, () => target.actor.HipPosition + Vector3.up * 0.35f, BombFlightSeconds, 0.83f,
            BombAudioLeadSeconds, () =>
            {
                if (target.beingCaptured)
                    return;
                boogieAudioTarget = target;
                boogieAudio.Play();
            });
        Vector3 impact = bomb.position;
        Destroy(bomb.gameObject);
        Instantiate(bombAssets.burstPrefab, impact, Quaternion.identity, transform);
        if (target.aiming)
            CancelAim(target);
        dancingPlayer = target;
        target.actor.BeginDance(bombAssets.dancing, DanceSeconds);
        shotsInFlight--;
    }

    private void StopBoogieAudio(Player target)
    {
        if (boogieAudioTarget != target)
            return;

        boogieAudio.Stop();
        boogieAudioTarget = null;
    }

    private void BeginAim(Player player)
    {
        player.aiming = true;
        player.aimStarted = Time.time;
        player.greenCenter = UnityEngine.Random.Range(OrangeRadius + 0.04f, 1f - OrangeRadius - 0.04f);
        player.meter.gameObject.SetActive(true);

        FillTimingGradient(player.pixels, player.greenCenter);
        player.gradient.SetPixels32(player.pixels);
        player.gradient.Apply();

        player.paper = Instantiate(paperPrefab, player.actor.HandPosition, Quaternion.identity, transform);
        foreach (Collider collider in player.paper.GetComponentsInChildren<Collider>())
            collider.enabled = false;
        foreach (Rigidbody body in player.paper.GetComponentsInChildren<Rigidbody>())
        {
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
        }

        Renderer renderer = player.paper.GetComponentInChildren<Renderer>();
        if (renderer != null)
        {
            Vector3 size = renderer.bounds.size;
            float longestSide = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            if (longestSide > 0f)
                player.paper.transform.localScale *= 0.13f / longestSide;
        }
    }

    internal static void FillTimingGradient(Color32[] pixels, float greenCenter)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            float distance = Mathf.Abs(i / (pixels.Length - 1f) - greenCenter);
            pixels[i] = distance <= GreenRadius
                ? Color.Lerp(Green, Orange, 0.25f * distance / GreenRadius)
                : Color.Lerp(Orange, Red, Mathf.InverseLerp(GreenRadius, OrangeRadius + 0.045f, distance));
        }
    }

    private void ShootPaper(Player player, float timing)
    {
        player.aiming = false;
        float distance = Mathf.Abs(timing - player.greenCenter);
        bool green = distance <= GreenRadius;
        bool bounce = !green && distance <= OrangeRadius;
        bool scored = green || (bounce && UnityEngine.Random.value < 0.5f);
        bounce |= green && UnityEngine.Random.value < 0.35f;

        StartCoroutine(Throw(player, null, () =>
        {
            if (player.actor.IsDancing)
            {
                CancelAim(player);
                return;
            }

            GameObject paper = player.paper;
            player.paper = null;
            player.meter.gameObject.SetActive(false);
            StartCoroutine(FlyPaper(player, paper.transform, scored, bounce));
        }));
    }

    private IEnumerator Throw(Player player, Vector3? target, Action release)
    {
        player.throwing = true;
        float started = Time.time;
        while (Time.time - started < ReleaseSeconds)
        {
            float progress = (Time.time - started) / ReleaseSeconds;
            float turn = target.HasValue ? 1f : Mathf.SmoothStep(0f, 1f, progress);
            player.actor.Pose(turn, 1f, progress * progress, target);
            yield return null;
        }
        player.actor.Pose(1f, 1f, 1f, target);
        release();

        while (Time.time - started < ThrowSeconds)
        {
            float recover = Mathf.InverseLerp(ReleaseSeconds, ThrowSeconds, Time.time - started);
            float weight = 1f - Mathf.SmoothStep(0f, 1f, recover);
            player.actor.Pose(weight, weight, 1f, target);
            yield return null;
        }
        player.actor.Pose(0f, 0f, 0f);
        player.throwing = false;
    }

    private IEnumerator FlyPaper(Player player, Transform paper, bool scored, bool bounce)
    {
        shotsInFlight++;
        Vector3 approach = Vector3.ProjectOnPlane(rimCenter - paper.position, Vector3.up).normalized;
        Vector3 sideways = Vector3.Cross(Vector3.up, approach) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
        Vector3 rimHit = rimCenter - approach * rimRadius;
        Vector3 inside = rimCenter - Vector3.up * 0.12f;
        Vector3 miss = rimCenter + sideways * (rimRadius + 0.85f) + approach * 0.3f;
        miss.y = floorHeight;

        if (bounce)
        {
            yield return AnimateArc(paper, () => rimHit, 0.60f, 0.95f);
            PlaySound(trashCanSound, 0.75f);
            yield return AnimateArc(paper, () => scored ? inside : miss, 0.29f, 0.19f);
        }
        else
        {
            // A direct make clears the rim before dropping through the opening.
            yield return AnimateArc(paper, () => scored ? rimCenter : miss, 0.67f, 1.05f);
            if (scored)
            {
                yield return AnimateArc(paper, () => inside, 0.10f, 0f);
                PlaySound(trashCanSound, 0.75f);
            }
        }

        if (scored)
        {
            player.score++;
            UpdateScore(player);
        }
        Destroy(paper.gameObject, scored ? 0.12f : 0.8f);
        shotsInFlight--;
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip != null)
            effectsAudio.PlayOneShot(clip, volume);
    }

    private static IEnumerator AnimateArc(Transform item, Func<Vector3> destination, float duration, float lift,
        float cueLeadSeconds = 0f, Action cue = null)
    {
        Vector3 origin = item.position;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            if (cue != null && elapsed >= duration - cueLeadSeconds)
            {
                cue();
                cue = null;
            }
            float t = elapsed / duration;
            item.position = Vector3.Lerp(origin, destination(), t) + Vector3.up * (4f * lift * t * (1f - t));
            item.Rotate(500f * Time.deltaTime, 370f * Time.deltaTime, 0f);
            yield return null;
        }
        cue?.Invoke();
        item.position = destination();
    }

    private static void UpdateScore(Player player) => player.scoreLabel.SetText("{0}", player.score);

    private void CreateHudCanvas()
    {
        var canvasObject = new GameObject("Paper Toss HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        hud = canvasObject.GetComponent<RectTransform>();
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
    }

    private void BuildHud()
    {
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            float x = (i - (players.Count - 1) * 0.5f) * 108f;
            RectTransform card = CreateRect($"Player {player.number} Score", hud,
                new Vector2(x, -14f), new Vector2(100f, 46f));
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
            card.pivot = new Vector2(0.5f, 1f);
            Color color = PlayerColors[player.number - 1];
            RawImage portrait = CreateRect("Character Portrait", card, new Vector2(-16f, -3f), new Vector2(36f, 36f))
                .gameObject.AddComponent<RawImage>();
            portrait.texture = Resources.Load<Texture2D>($"PlayerPortraits/Player{player.number}");
            portrait.enabled = portrait.texture != null;
            portrait.raycastTarget = false;
            player.scoreLabel = CreateText("Score", card, new Vector2(33f, 0f), new Vector2(42f, 36f), 25f);
            player.scoreLabel.alignment = TextAlignmentOptions.MidlineLeft;
            player.scoreLabel.enableAutoSizing = true;
            player.scoreLabel.fontSizeMin = 12f;
            player.scoreLabel.fontSizeMax = 25f;
            player.scoreLabel.color = Color.Lerp(Color.white, color, 0.45f);
            UpdateScore(player);

            player.meter = CreateRect($"Player {player.number} Timing Meter", hud, Vector2.zero,
                new Vector2(MeterWidth + 6f, 22f));
            OfficeUITheme.StylePanel(player.meter.gameObject.AddComponent<Image>(), 2);
            RectTransform gradient = CreateRect("Gradient", player.meter, Vector2.zero, new Vector2(MeterWidth, 16f));
            player.gradient = new Texture2D(player.pixels.Length, 1, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp };
            generatedAssets.Add(player.gradient);
            gradient.gameObject.AddComponent<RawImage>().texture = player.gradient;
            player.marker = CreateRect("Release Marker", gradient, Vector2.zero, new Vector2(4f, 24f));
            player.marker.gameObject.AddComponent<Image>().color = Color.white;
            Outline outline = player.marker.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(1f, -1f);
            player.meter.gameObject.SetActive(false);
        }

        // Keep the scoreboard above the meters when a player is near the top of the view.
        foreach (Player player in players)
            player.meter.SetAsFirstSibling();

        RectTransform roundCard = CreateRect("Round Stats", hud, new Vector2(16f, -16f), new Vector2(200f, 96f));
        roundCard.anchorMin = roundCard.anchorMax = roundCard.pivot = new Vector2(0f, 1f);
        Image roundBackground = roundCard.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(roundBackground, 3);
        roundBackground.raycastTarget = false;
        roundLabel = CreateText("Round", roundCard, new Vector2(0f, 20f), new Vector2(168f, 44f), 32f);
        roundLabel.alignment = TextAlignmentOptions.MidlineLeft;
        timerLabel = CreateText("Time Left", roundCard, new Vector2(0f, -21f), new Vector2(168f, 32f), 22f);
        timerLabel.alignment = TextAlignmentOptions.MidlineLeft;
        timerLabel.textWrappingMode = TextWrappingModes.NoWrap;

        RectTransform banner = CreateRect("Round Complete Banner", hud, new Vector2(0f, 75f), new Vector2(360f, 72f));
        OfficeUITheme.StylePanel(banner.gameObject.AddComponent<Image>(), 5);
        roundBanner = CreateText("Round Complete Text", banner, Vector2.zero, banner.sizeDelta, 34f);
        banner.gameObject.SetActive(false);

        roundedSquareSprite = CreateRoundedRectSprite(64, 16f);
        bombPrompt = CreateRect("Boogie Bomb Controls", hud, Vector2.zero, new Vector2(93f, 60f));
        Image promptBackground = bombPrompt.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(promptBackground, 0);
        promptBackground.raycastTarget = false;
        selectKey = AddBombPromptRow("Select", 14f);
        throwKey = AddBombPromptRow("Throw", -14f);
        bombPrompt.gameObject.SetActive(false);
        pauseOverlay = CreatePauseMenu(hud, LoadNextGame, OpenPlayerSelect, OpenMainMenu, out pauseNextGame);
    }

    private TMP_Text AddBombPromptRow(string action, float y)
    {
        RectTransform cap = CreateRect(action + " Key", bombPrompt, new Vector2(-28f, y), new Vector2(23f, 22f));
        Image background = cap.gameObject.AddComponent<Image>();
        background.sprite = roundedSquareSprite;
        background.type = Image.Type.Sliced;
        background.color = OfficeUITheme.Ink;
        background.raycastTarget = false;
        TMP_Text key = CreateText("Binding", cap, Vector2.zero, cap.sizeDelta, 15f);
        key.color = Color.black;
        TMP_Text label = CreateText(action, bombPrompt, new Vector2(14f, y), new Vector2(51f, 22f), 16f);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.text = action;
        return key;
    }

    private void ShowResults()
    {
        if (paused)
            SetPaused(false);
        matchFinished = true;
        if (typingAudio != null)
            typingAudio.Stop();

        var entries = new PaperTossResults.Entry[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            entries[i] = new PaperTossResults.Entry(stations[player.number - 1].character, player.number, player.score);
        }

        AudioSource music = GameObject.Find("Minigame Music")?.GetComponent<AudioSource>();
        SceneLoadTransition.PlayInScene(() =>
        {
            for (int i = 0; i < hud.childCount; i++)
                hud.GetChild(i).gameObject.SetActive(false);
            mainCamera.gameObject.SetActive(false);
            results = new GameObject("Paper Toss Results").AddComponent<PaperTossResults>();
            results.transform.SetParent(transform, false);
            results.Show(hud, entries, () => SceneLoadTransition.TryLoad(NextGameScene), OpenPlayerSelect, OpenMainMenu);
        }, () => results.EnableNavigation(), music);
    }
}
