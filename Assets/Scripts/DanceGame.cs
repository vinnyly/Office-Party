using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.Playables;
using UnityEngine.UI;

public sealed class DanceGame : OfficeMenuUI
{
    private const int SuperDanceStreak = 20;
    private const double SuperDanceInterval = 4.0;
    private static readonly double[] DanceIntervals = { 7, 9, 8, 6 };
    private static readonly string[] SuperDanceMessages = { "HIGH PERFORMER!", "ON FIREEE!", "SUPER STAR" };
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform[] dancers;
    [SerializeField] private StreakSpotlights streakSpotlights;
    [SerializeField] private DanceTrack[] tracks;
    [SerializeField] private AudioClip instructionsMusicClip;
    [SerializeField, Range(0f, 1f)] private float instructionsMusicVolume = 0.65f;
    [SerializeField] private Shader noteFinishShader;
    [SerializeField, Tooltip("Sync to the display refresh rate. Leave off for uncapped desktop FPS.")]
    private bool syncToDisplay = false;
    [Header("Falling keys")]
    [SerializeField, Range(20f, 72f)] private float keySize = 42f;
    [SerializeField, Range(0f, 20f)] private float keyGap = 5f;
    [Tooltip("Canvas offsets from the standing head position, in player slot order.")]
    [SerializeField] private Vector2[] keyOffsets = new Vector2[4];

    private sealed class Player
    {
        internal int slot;
        internal PlayerSlotState binding;
        internal Vector3 head;
        internal Animator animator;
        internal RuntimeAnimatorController idleController;
        internal AnimationPlayableOutput danceOutput;
        internal AnimationClipPlayable dancePlayable;
        internal int danceIndex;
        internal double nextDanceAt;
        internal bool superDancing;
        internal DanceScore score;
        internal DanceLanes lanes;
    }

    private readonly List<Player> players = new List<Player>();
    private AnimationClip[] danceClips = Array.Empty<AnimationClip>();
    private AnimationClip[] superDanceClips = Array.Empty<AnimationClip>();
    private RectTransform canvas;
    private RectTransform screen;
    private TMP_Text songLabel;
    private AudioSource music;
    private AudioSource instructionsMusic;
    private float roundMusicVolume;
    private AudioSource hitSounds;
    private AudioClip keyHit;
    private PlayableGraph danceGraph;
    private Sprite outline;
    private Material noteFinish;
    private DanceChart chart;
    private PaperTossResults results;
    private DanceTrack selectedTrack;
    private Button pickPlay;
    private GameObject pauseOverlay;
    private Button resumeButton;
    private bool paused;
    private float timeScaleBeforePause;
    private bool audioPausedBefore;
    private bool cursorVisibleBeforePause;
    private CursorLockMode cursorLockBeforePause;
    private double resumedAt;
    private double songStart;
    private double fadeStart;
    private double endTime;
    private double noteLeadSeconds;
    private double visualSongTime;
    private double visualClockSample = double.NaN;
    private int previousVSyncCount;
    private int previousFrameRate;
    private bool playing;
    private int previewBar = -1;

    private void Start()
    {
        DanceAnimations library = DanceAnimations.Load();
        if (library != null)
        {
            danceClips = Array.FindAll(library.DanceClips, IsHumanoidClip);
            superDanceClips = Array.FindAll(library.SuperDanceClips, IsHumanoidClip);
        }
        if (danceClips.Length == 0 || superDanceClips.Length == 0)
            Debug.LogError("Dance Animations needs humanoid clips for both dance modes.", this);
        DanceCrowd.EnsureInScene(gameObject.scene);

        if (EventSystem.current == null)
            new GameObject("Dance Event System", typeof(EventSystem), typeof(InputSystemUIInputModule))
                .transform.SetParent(transform, false);
        var hud = new GameObject("Dance HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        hud.transform.SetParent(transform, false);
        hud.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        canvas = hud.GetComponent<RectTransform>();
        roundedSquareSprite = CreateRoundedRectSprite(48, 9f);
        outline = CreateRoundedRectSprite(48, 9f, 4f);
        if (noteFinishShader != null)
        {
            noteFinish = new Material(noteFinishShader);
            generatedAssets.Add(noteFinish);
        }
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        hitSounds = gameObject.AddComponent<AudioSource>();
        hitSounds.playOnAwake = false;
        hitSounds.priority = 64;
        keyHit = OfficeSounds.KeyHit;
        BuildLineup();
        NewScreen("Dance Instructions");
        if (instructionsMusicClip != null)
        {
            instructionsMusic = gameObject.AddComponent<AudioSource>();
            instructionsMusic.playOnAwake = false;
            instructionsMusic.loop = true;
            instructionsMusic.clip = instructionsMusicClip;
            instructionsMusic.volume = instructionsMusicVolume;
            instructionsMusic.Play();
        }
        screen.gameObject.AddComponent<MinigameInstructions>().ShowDance(screen, ShowSongPicker, FadeInstructionsMusic);
    }

    private void FadeInstructionsMusic(float progress)
    {
        if (instructionsMusic == null) return;
        instructionsMusic.volume = instructionsMusicVolume * (1f - progress);
        if (progress >= 1f) instructionsMusic.Stop();
    }

    private static bool IsHumanoidClip(AnimationClip clip) => clip != null && clip.humanMotion;

    private void BuildLineup()
    {
        var slots = new PlayerSlotState[GameController.MaxPlayers];
        if (!PlayerSelectionSession.CopyTo(slots))
        {
            slots[0].mode = PlayerControlMode.Wasd;
            slots[1].mode = PlayerControlMode.Arrows;
        }

        Vector3 first = dancers[0].position;
        Vector3 last = dancers[dancers.Length - 1].position;
        Vector3 center = (first + last) * 0.5f;
        Vector3 spacing = Vector3.ProjectOnPlane(last - first, Vector3.up) / (dancers.Length - 1);
        int count = Array.FindAll(slots, slot => slot.IsReady).Length;
        for (int i = 0; i < dancers.Length; i++)
        {
            Transform model = dancers[i];
            model.gameObject.SetActive(slots[i].IsReady);
            if (!slots[i].IsReady) continue;
            Vector3 position = center + spacing * (players.Count - (count - 1) * 0.5f);
            position.y = model.position.y;
            Vector3 facing = Vector3.ProjectOnPlane(mainCamera.transform.position - position, Vector3.up);
            model.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
            Animator animator = model.GetComponentInChildren<Animator>();
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            players.Add(new Player
            {
                slot = i, binding = slots[i], animator = animator, idleController = animator.runtimeAnimatorController,
                // Keep the timing line steady while the animated head moves.
                head = new Vector3(position.x, head.position.y + 0.22f, position.z)
            });
        }

        if (streakSpotlights == null) return;
        var targets = new StreakSpotlights.Target[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            Transform dancer = dancers[player.slot];
            float chestHeight = player.head.y - dancer.position.y - 0.65f;
            targets[i] = new StreakSpotlights.Target(dancer, chestHeight);
        }
        streakSpotlights.SetLineup(targets);
    }

    private void NewScreen(string title)
    {
        if (screen != null)
        {
            screen.gameObject.SetActive(false);
            Destroy(screen.gameObject);
        }
        screen = CreateRect(title, canvas, Vector2.zero, Vector2.zero);
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
    }

    private void ShowSongPicker()
    {
        previewBar = -1;
        var choices = new List<(DanceTrack track, DanceChart chart)>();
        foreach (DanceTrack track in tracks)
        {
            if (track != null && track.TryBuild(out DanceChart candidate, track.RoundEnd))
                choices.Add((track, candidate));
        }
        if (choices.Count == 0)
        {
            ShowMessage("No playable tracks", "Assign a track with a BPM in its clip name and at least one note.");
            return;
        }

        NewScreen("Song Selection");
        screen.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
        RectTransform card = CreateRect("Song Card", screen, Vector2.zero, new Vector2(650f, 430f));
        OfficeUITheme.StylePanel(card.gameObject.AddComponent<Image>(), 12);
        CreateText("Title", card, new Vector2(0f, 164f), new Vector2(600f, 64f), 48f).text = "Select a Song";
        RectTransform artwork = CreateRect("Artwork Placeholder", card, new Vector2(0f, 24f), Vector2.one * 172f);
        Image placeholder = artwork.gameObject.AddComponent<Image>();
        placeholder.sprite = outline;
        placeholder.color = new Color32(138, 138, 138, 255);
        placeholder.raycastTarget = false;
        TMP_Text title = CreateText("Song Name", card, new Vector2(0f, -94f), new Vector2(580f, 52f), 24f);
        int index = Mathf.Max(0, choices.FindIndex(choice => choice.track == selectedTrack));
        title.text = choices[index].track.clip.name;

        void Browse(int direction)
        {
            index = (index + direction + choices.Count) % choices.Count;
            title.text = choices[index].track.clip.name;
        }

        Button previous = CreateSongArrow(card, "Previous Song", -132f, () => Browse(-1));
        Button next = CreateSongArrow(card, "Next Song", 132f, () => Browse(1));
        pickPlay = CreateButton("Play", card, -161f, 220f, 48f, () =>
        {
            (selectedTrack, chart) = choices[index];
            StartCoroutine(StartSong(selectedTrack, 0));
        }, out _);
        Button play = pickPlay;
        if (choices.Count > 1)
        {
            play.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = previous, selectOnRight = next, selectOnUp = next };
            previous.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = next, selectOnDown = play };
            next.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = previous, selectOnDown = play };
        }
        else
        {
            previous.interactable = next.interactable = false;
        }
        if (!SceneLoadTransition.IsActive) play.Select();
    }

    private Button CreateSongArrow(RectTransform card, string name, float x, UnityEngine.Events.UnityAction browse)
    {
        Button button = CreateButton(name, card, 24f, 54f, 54f, browse, out TMP_Text label);
        label.enabled = false;
        RectTransform buttonRect = (RectTransform)button.transform;
        buttonRect.anchoredPosition += Vector2.right * x;
        RectTransform arrow = CreateRect("Arrow", buttonRect, Vector2.zero, new Vector2(23f, 21f));
        if (x < 0f) arrow.localRotation = Quaternion.Euler(0f, 0f, 180f);
        DanceArrow icon = arrow.gameObject.AddComponent<DanceArrow>();
        icon.color = Color.black;
        icon.raycastTarget = false;
        return button;
    }

#if UNITY_EDITOR
    public bool PreviewBar(DanceTrack track, int bar)
    {
        if (canvas == null || bar < 0 || (track.LastBar > 0 && bar >= track.LastBar)) return false;
        double previewEnd = track.LastBar > 0 ? track.RoundEnd : double.PositiveInfinity;
        if (!track.TryBuild(out DanceChart preview, previewEnd)) return false;
        if (SceneLoadTransition.IsActive) return false;
        SetPaused(false);
        CloseResults();
        StopAllCoroutines();
        music.Stop();
        hitSounds.Stop();
        StopDances();
        playing = false;
        chart = preview;
        previewBar = bar;
        double time = track.beatOffsetMs / 1000.0 + (track.firstBeat + bar * 4) * chart.secondsPerBeat;
        StartCoroutine(StartSong(track, Math.Max(0, time)));
        return true;
    }
#endif

    private IEnumerator StartSong(DanceTrack track, double from)
    {
        if (instructionsMusic != null) instructionsMusic.Stop();
        if (streakSpotlights != null) streakSpotlights.SetStreaks(0);
        NewScreen("Dance Round");
        songLabel = CreateText("Song", screen, new Vector2(0f, 26f), new Vector2(780f, 38f), 22f);
        songLabel.rectTransform.anchorMin = songLabel.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        songLabel.text = previewBar < 0 ? track.clip.name : $"{track.clip.name}    ·    Testing bar {previewBar + 1}";
        music.clip = track.clip;
        roundMusicVolume = track.Volume;
        music.volume = roundMusicVolume;
        if (music.clip.loadState == AudioDataLoadState.Unloaded) music.clip.LoadAudioData();
        while (music.clip.loadState == AudioDataLoadState.Loading) yield return null;
        if (music.clip.loadState != AudioDataLoadState.Loaded)
        {
            ShowMessage("Track unavailable", track.clip.name);
            yield break;
        }

        // The lane canvas batches all moving notes separately from the mostly static HUD.
        var laneCanvas = CreateRect("Note Lanes", screen, Vector2.zero, Vector2.zero);
        laneCanvas.anchorMin = Vector2.zero;
        laneCanvas.anchorMax = Vector2.one;
        laneCanvas.SetAsFirstSibling();
        laneCanvas.gameObject.AddComponent<Canvas>();
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            player.score = new DanceScore();
            player.score.StartAt(chart, from - 0.000001);
            var row = CreateRect($"Player {player.slot + 1} Keys", laneCanvas, Vector2.zero, Vector2.zero);
            player.lanes = row.gameObject.AddComponent<DanceLanes>();
            player.lanes.Build(screen, player.slot + 1, (i - (players.Count - 1) * 0.5f) * 150f,
                player.binding.mode, outline, roundedSquareSprite, player.score, noteFinish);
        }
        pauseOverlay = CreatePauseMenu(screen, () => SetPaused(false),
            () => LeaveRound(PlayerSelectionSession.IntroScreen.PlayerSelect),
            () => LeaveRound(PlayerSelectionSession.IntroScreen.MainMenu), LoadGame, out resumeButton, "Resume");
        resumedAt = 0;
        // In a bar preview, let the player hear the approach to the first editable note.
        noteLeadSeconds = chart.secondsPerBeat * track.ApproachBeats;
        double audioFrom = Math.Max(0, from - noteLeadSeconds);
        int startSample = Mathf.Clamp((int)Math.Round(audioFrom * music.clip.frequency), 0, music.clip.samples - 1);
        music.timeSamples = startSample;
        double start = AudioSettings.dspTime + Math.Max(0.25, noteLeadSeconds - (from - audioFrom));
        songStart = start - (double)startSample / music.clip.frequency;
        fadeStart = previewBar < 0 || track.LastBar > 0 ? track.FadeStart : double.PositiveInfinity;
        double fadeEnd = fadeStart + DanceTrack.FadeDuration;
        endTime = Math.Min(fadeEnd, Math.Max(music.clip.length, chart.LastTime + DanceScore.HitWindow + 0.001));
        music.PlayScheduled(start);
        if (music.clip.length > fadeEnd)
            music.SetScheduledEndTime(songStart + fadeEnd);
        StartDances(audioFrom);
        visualClockSample = double.NaN;
        playing = true;
    }

    private void StartDances(double firstAudioTime)
    {
        if (danceClips.Length == 0) return;
        danceGraph = PlayableGraph.Create("Dance Battle Animations");
        foreach (Player player in players)
        {
            player.animator.applyRootMotion = false;
            player.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            player.animator.runtimeAnimatorController = null;
            player.danceOutput = AnimationPlayableOutput.Create(danceGraph, $"Player {player.slot + 1}", player.animator);
            player.dancePlayable = default;
            player.danceIndex = -1;
            player.superDancing = false;
            player.nextDanceAt = firstAudioTime + DanceIntervals[player.slot];
            SwitchDance(player, danceClips);
        }
        danceGraph.Play();
    }

    private void UpdateDance(Player player, double time)
    {
        if (!danceGraph.IsValid()) return;
        bool superDance = player.score.Streak >= SuperDanceStreak;
        double interval = superDance ? SuperDanceInterval : DanceIntervals[player.slot];
        if (superDance != player.superDancing)
        {
            player.superDancing = superDance;
            player.danceIndex = -1;
            player.nextDanceAt = time;
            player.lanes.ShowCelebration(superDance
                ? SuperDanceMessages[UnityEngine.Random.Range(0, SuperDanceMessages.Length)] : null);
        }
        if (time < player.nextDanceAt) return;

        SwitchDance(player, superDance && superDanceClips.Length > 0 ? superDanceClips : danceClips);
        player.nextDanceAt += interval * (1 + Math.Floor((time - player.nextDanceAt) / interval));
    }

    private void SwitchDance(Player player, AnimationClip[] clips)
    {
        int count = clips.Length;
        if (count == 0) return;
        int index = UnityEngine.Random.Range(0, player.danceIndex >= 0 && count > 1 ? count - 1 : count);
        if (count > 1 && player.danceIndex >= 0 && index >= player.danceIndex) index++;
        AnimationClip clip = clips[index];

        AnimationClipPlayable next = AnimationClipPlayable.Create(danceGraph, clip);
        player.danceOutput.SetSourcePlayable(next);
        if (player.dancePlayable.IsValid()) player.dancePlayable.Destroy();
        player.dancePlayable = next;
        player.danceIndex = index;
    }

    private void StopDances()
    {
        if (!danceGraph.IsValid()) return;
        danceGraph.Destroy();
        danceGraph = default;
        foreach (Player player in players)
            if (player.animator != null) player.animator.runtimeAnimatorController = player.idleController;
    }

    private void OnEnable()
    {
        InputSystem.onEvent += OnInput;
        if (!Application.isMobilePlatform)
        {
            previousVSyncCount = QualitySettings.vSyncCount;
            previousFrameRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = syncToDisplay ? 1 : 0;
            Application.targetFrameRate = -1;
        }
    }

    private void OnDisable()
    {
        InputSystem.onEvent -= OnInput;
        if (!Application.isMobilePlatform)
        {
            QualitySettings.vSyncCount = previousVSyncCount;
            Application.targetFrameRate = previousFrameRate;
        }
        playing = false;
        if (music != null) music.Stop();
        if (instructionsMusic != null) instructionsMusic.Stop();
        if (hitSounds != null) hitSounds.Stop();
        SetPaused(false);
        StopDances();
    }

    private void Update()
    {
        if (!playing || SceneLoadTransition.IsActive) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || PausePressedOnGamepad())
        {
            if (!paused || !BackFromGameSelect()) SetPaused(!paused);
        }
    }

    private bool PausePressedOnGamepad()
    {
        foreach (Player player in players)
            if (player.binding.mode == PlayerControlMode.RemoteGamepad &&
                InputSystem.GetDeviceById(player.binding.gamepadDeviceId) is Gamepad pad &&
                pad.startButton.wasPressedThisFrame)
                return true;
        return false;
    }

    private void SetPaused(bool value)
    {
        if (paused == value) return;
        paused = value;
        if (paused)
        {
            timeScaleBeforePause = Time.timeScale;
            audioPausedBefore = AudioListener.pause;
            cursorVisibleBeforePause = Cursor.visible;
            cursorLockBeforePause = Cursor.lockState;
            // AudioListener.pause freezes DSP time and preserves the scheduled start and end.
            AudioListener.pause = true;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            pauseOverlay.SetActive(true);
            resumeButton.Select();
        }
        else
        {
            resumedAt = Time.realtimeSinceStartupAsDouble;
            visualClockSample = double.NaN;
            AudioListener.pause = audioPausedBefore;
            Time.timeScale = timeScaleBeforePause;
            Cursor.lockState = cursorLockBeforePause;
            Cursor.visible = cursorVisibleBeforePause;
            BackFromGameSelect();
            if (pauseOverlay != null) pauseOverlay.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
        }
    }

    private void LoadGame(string scene)
    {
        if (!paused || !SceneLoadTransition.TryLoad(scene)) return;
        playing = false;
        music.Stop();
        hitSounds.Stop();
        SetPaused(false);
    }

    private void LeaveRound(PlayerSelectionSession.IntroScreen destination)
    {
        enabled = false;
        PlayerSelectionSession.OpenInIntro(destination);
    }

    private void OnInput(InputEventPtr input, InputDevice device)
    {
#if UNITY_EDITOR
        if (InputState.currentUpdateType == InputUpdateType.Editor) return;
#endif
        if (!playing || paused || input.time < resumedAt || (!input.IsA<StateEvent>() && !input.IsA<DeltaStateEvent>())) return;
        // Input events use the realtime clock. Preserve their age when mapping onto the audio timeline.
        double now = AudioSettings.dspTime - songStart;
        double realtime = Time.realtimeSinceStartupAsDouble;
        double time = now + (input.time - realtime);
        double visualPressTime = double.IsNaN(visualClockSample) ? time : visualSongTime + (input.time - visualClockSample);
        if (time >= endTime) return;
        foreach (Player player in players)
        {
            for (int lane = 0; lane < 4; lane++)
            {
                ButtonControl button = ButtonFor(player.binding, device, lane);
                if (button == null || button.isPressed || !button.ReadValueFromEvent(input, out float value)
                    || value < button.pressPointOrDefault) continue;
                player.lanes.PressKey(lane, now);
                LayoutKeys(player, canvas.rect);
                int misses = player.score.Misses;
                string judgement = player.score.Press(chart, lane, time);
                bool hit = judgement != null;
                if (hit)
                {
                    if (keyHit != null) hitSounds.PlayOneShot(keyHit);
                    int index = player.score.next[lane] - 1;
                    player.lanes.ShowHit(lane, index, chart.lanes[lane][index], visualPressTime, now, judgement == DanceScore.Perfect);
                }
                else if (player.lanes.HasOffTimingNote(chart, lane, visualPressTime, noteLeadSeconds))
                {
                    judgement = player.score.PenalizeOffTiming();
                }
                if (judgement != null || misses != player.score.Misses)
                    player.lanes.Judge(player.score, judgement ?? "Miss", time);
                if (previewBar >= 0 && hit)
                {
                    double offset = player.score.LastOffsetMs;
                    songLabel.text = $"Testing bar {previewBar + 1}    ·    P{player.slot + 1}    ·    " +
                        $"{Math.Abs(offset):0} ms {(offset < 0 ? "early" : "late")}";
                }
            }
        }
    }

    private static ButtonControl ButtonFor(PlayerSlotState slot, InputDevice device, int lane)
    {
        if (device is Keyboard keys)
        {
            if (slot.mode == PlayerControlMode.Wasd)
                return lane switch { 0 => keys.aKey, 1 => keys.sKey, 2 => keys.wKey, _ => keys.dKey };
            if (slot.mode == PlayerControlMode.Arrows)
                return lane switch { 0 => keys.leftArrowKey, 1 => keys.downArrowKey, 2 => keys.upArrowKey, _ => keys.rightArrowKey };
        }
        if (slot.mode == PlayerControlMode.RemoteGamepad && device.deviceId == slot.gamepadDeviceId && device is Gamepad pad)
            return lane switch { 0 => pad.dpad.left, 1 => pad.dpad.down, 2 => pad.dpad.up, _ => pad.dpad.right };
        return null;
    }

    private void LateUpdate()
    {
        if (!playing || paused) return;
        double time = AudioSettings.dspTime - songStart;
        UpdateVisualClock(time, Time.realtimeSinceStartupAsDouble);
        if (time >= fadeStart)
            music.volume = roundMusicVolume * Mathf.Clamp01((float)(1.0 - (time - fadeStart) / DanceTrack.FadeDuration));
        bool hasNotes = false;
        int streakMask = 0;
        Rect viewport = canvas.rect;
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            if (player.score.Expire(chart, time)) player.lanes.Judge(player.score, "Miss", time);
            if (player.score.Streak >= SuperDanceStreak) streakMask |= 1 << i;
            UpdateDance(player, time);
            LayoutKeys(player, viewport);
            hasNotes |= player.lanes.Render(chart, time, visualSongTime, noteLeadSeconds);
        }
        if (streakSpotlights != null) streakSpotlights.SetStreaks(streakMask);
        if (time >= endTime && !hasNotes) Finish();
    }

    private void UpdateVisualClock(double audioTime, double realtime)
    {
        double elapsed = realtime - visualClockSample;
        double predictedTime = visualSongTime + elapsed;
        double error = audioTime - predictedTime;
        // DSP time arrives in blocks. Let the render clock advance every frame with a gradual correction.
        visualSongTime = double.IsNaN(elapsed) || Math.Abs(error) > 0.1
            ? audioTime
            : predictedTime + Math.Clamp(error * elapsed * 4.0, -elapsed * 0.05, elapsed * 0.05);
        visualClockSample = realtime;
    }

    private void LayoutKeys(Player player, Rect canvasRect)
    {
        Vector2 viewport = mainCamera.WorldToViewportPoint(player.head);
        Vector2 position = Vector2.Scale(viewport - Vector2.one * 0.5f, canvasRect.size);
        position.y += keySize * 1.1f + 18f;
        if (player.slot < keyOffsets.Length) position += keyOffsets[player.slot];
        player.lanes.SetLayout(position, canvasRect, keySize, keyGap, noteLeadSeconds);
    }

    private void Finish()
    {
        playing = false;
        if (streakSpotlights != null) streakSpotlights.SetStreaks(0);
        music.volume = 0f;
        music.Stop();
        StopDances();
        var entries = new PaperTossResults.Entry[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            DanceScore score = player.score;
            score.Expire(chart, double.PositiveInfinity);
            entries[i] = new PaperTossResults.Entry(dancers[player.slot].gameObject, player.slot + 1, score.Points);
        }
        SceneLoadTransition.PlayInScene(() =>
        {
            NewScreen("Dance Results");
            mainCamera.gameObject.SetActive(false);
            results = new GameObject("Dance Podium").AddComponent<PaperTossResults>();
            results.transform.SetParent(transform, false);
            results.Show(screen, entries, Replay, OpenPlayerSelect,
                () => PlayerSelectionSession.OpenInIntro(PlayerSelectionSession.IntroScreen.MainMenu), "Play Again");
        }, () => results.EnableNavigation(), null);
    }

    private void Replay()
    {
        SceneLoadTransition.PlayInScene(() =>
        {
            CloseResults();
            ShowSongPicker();
        }, () =>
        {
            if (pickPlay != null) pickPlay.Select();
        }, null);
    }

    private void CloseResults()
    {
        if (results == null) return;
        results.gameObject.SetActive(false);
        Destroy(results.gameObject);
        results = null;
        mainCamera.gameObject.SetActive(true);
    }

    private static void OpenPlayerSelect() =>
        PlayerSelectionSession.OpenInIntro(PlayerSelectionSession.IntroScreen.PlayerSelect);

    private void ShowMessage(string title, string body)
    {
        NewScreen("Dance Results");
        RectTransform card = CreateRect("Results Card", screen, Vector2.zero, new Vector2(690f, 330f));
        OfficeUITheme.StylePanel(card.gameObject.AddComponent<Image>(), 6);
        CreateText("Title", card, new Vector2(0f, 106f), new Vector2(650f, 64f), 45f).text = title;
        CreateText("Results", card, new Vector2(0f, 4f), new Vector2(650f, 140f), 22f).text = body;
        Button replay = CreateButton("Song Selection", card, -110f, 200f, 46f, ShowSongPicker, out _);
        Button select = CreateButton("Player Select", card, -110f, 200f, 46f,
            OpenPlayerSelect, out _);
        ((RectTransform)replay.transform).anchoredPosition += Vector2.left * 110f;
        ((RectTransform)select.transform).anchoredPosition += Vector2.right * 110f;
        replay.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = select };
        select.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = replay };
        replay.Select();
    }
}
