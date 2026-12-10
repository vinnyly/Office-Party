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

public sealed partial class DanceGame : OfficeMenuUI
{
    internal const int SuperDanceStreak = 20;
    private const int FeverStreak = SuperDanceStreak + 10;
    private const float FeverWalkSpeed = 2.2f;
    private const float FeverWalkForward = 0.95f;
    private const float SlapDistance = 0.68f;
    private const float SlapSoundAt = 0.35f;
    private const float StreakCheerDelay = 0.6f;
    private const int KnockoutSeconds = 10;
    private const float KnockoutFloorClearance = 0.015f;
    private const int GreenPlayerSlot = 2;
    private const float FeverBurstSeconds = 0.38f;
    private const double FeverGraceSeconds = 1.0;
    private const double SuperDanceInterval = 4.0;
    private const double TrackDanceDelay = 2.0;
    private const int TrackPreviewStartSeconds = 30;
    private const float TrackPreviewVolume = 0.4f;
    private const float TrackPreviewFadeSeconds = 0.5f;
    private static readonly double[] DanceIntervals = { 7, 9, 8, 6 };
    private static readonly string[] SuperDanceMessages = { "HIGH PERFORMER!", "ON FIREEE!", "SUPER STAR" };
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Transform[] dancers;
    [SerializeField] private StreakSpotlights streakSpotlights;
    [SerializeField] private DanceTrack[] tracks;
    [SerializeField] private AudioClip instructionsMusicClip;
    [SerializeField, Range(0f, 1f)] private float instructionsMusicVolume = 0.65f;
    [SerializeField] private Shader noteFinishShader;
    [SerializeField] private Shader feverRainbowShader;
    [SerializeField] private AudioClip streakCheerSound;
    [SerializeField] private AudioClip feverButtonSound;
    [SerializeField] private AudioClip duelCountdownSound;
    [SerializeField] private AudioClip slapSound;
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
        internal Vector3 homePosition;
        internal Quaternion homeRotation;
        internal Animator animator;
        internal RuntimeAnimatorController idleController;
        internal AnimationPlayableOutput danceOutput;
        internal AnimationClipPlayable dancePlayable;
        internal int danceIndex;
        internal double nextDanceAt;
        internal bool superDancing;
        internal DanceScore score;
        internal DanceLanes lanes;
        internal (int lane, int index) feverNote = (-1, -1);
        internal bool feverActive;
        internal int feverTarget = -1;
        internal Coroutine feverAction;
        internal Player feverOpponent;
        internal double feverGraceUntil = double.NegativeInfinity;
        internal double knockedOutUntil = double.NegativeInfinity;
        internal float knockoutLift;
        internal SkinnedMeshRenderer[] skins;
        internal float floorHeight;
        internal bool respawnAtHome;
        internal readonly CapturedPlayerOutline feverOutline = new(new Color32(255, 81, 169, 255));
    }

    private readonly List<Player> players = new List<Player>();
    private AnimationClip[] danceClips = Array.Empty<AnimationClip>();
    private AnimationClip[] superDanceClips = Array.Empty<AnimationClip>();
    private AnimationClip feverWalk;
    private AnimationClip feverSlap;
    private AnimationClip knockoutClip;
    private Mesh poseMesh;
    private readonly List<Vector3> poseVertices = new List<Vector3>();
    private DanceCrowd crowd;
    private Player greenPlayer;
    private Transform greenPlayerModel;
    private Player activeFeverDancer;
    private RectTransform canvas;
    private RectTransform screen;
    private TMP_Text songLabel;
    private AudioSource music;
    private AudioSource menuMusic;
    private Coroutine trackPreview;
    private float roundMusicVolume;
    private AudioSource hitSounds;
    private AudioSource doDirtyConfirmSounds;
    private AudioClip keyHit;
    private AudioClip feverTargetSelectSound;
    private PlayableGraph danceGraph;
    private Sprite outline;
    private Material noteFinish;
    private Sprite feverOutline;
    private Material feverRainbow;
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
    private double danceStartsAt = double.PositiveInfinity;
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
            feverWalk = Array.Find(superDanceClips, clip => clip.name == "SuperDance2");
            feverSlap = library.FeverSlap;
            knockoutClip = library.KnockoutClip;
            duelWalk = library.DuelWalk;
        }
        if (danceClips.Length == 0 || superDanceClips.Length == 0)
            Debug.LogError("Dance Animations needs humanoid clips for both dance modes.", this);
        if (feverWalk == null || !IsHumanoidClip(feverSlap))
            Debug.LogError("Fever Mode needs humanoid SuperDance2 and Slap clips in Dance Animations.", this);
        if (!IsHumanoidClip(knockoutClip))
            Debug.LogError("Dance Animations needs a humanoid Dead clip for slap knockouts.", this);
        if (!IsHumanoidClip(duelWalk))
            Debug.LogError("Dance Animations needs the humanoid Boss Walk clip for duel movement.", this);
        crowd = DanceCrowd.EnsureInScene(gameObject.scene);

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
        int feverWidth = Mathf.RoundToInt(48f * (4f + 3f * keyGap / keySize));
        feverOutline = CreateRoundedRectSprite(feverWidth, 48, 9f, 4f);
        if (noteFinishShader != null)
        {
            noteFinish = new Material(noteFinishShader);
            generatedAssets.Add(noteFinish);
        }
        if (feverRainbowShader != null)
        {
            feverRainbow = new Material(feverRainbowShader);
            generatedAssets.Add(feverRainbow);
        }
        music = gameObject.AddComponent<AudioSource>();
        music.playOnAwake = false;
        menuMusic = gameObject.AddComponent<AudioSource>();
        menuMusic.playOnAwake = false;
        hitSounds = gameObject.AddComponent<AudioSource>();
        hitSounds.playOnAwake = false;
        hitSounds.priority = 64;
        doDirtyConfirmSounds = gameObject.AddComponent<AudioSource>();
        doDirtyConfirmSounds.playOnAwake = false;
        doDirtyConfirmSounds.priority = hitSounds.priority;
        doDirtyConfirmSounds.pitch = 1.25f;
        keyHit = OfficeSounds.KeyHit;
        PaperTossBombAssets bombAssets = Resources.Load<PaperTossBombAssets>(PaperTossBombAssets.ResourceName);
        if (bombAssets != null) feverTargetSelectSound = bombAssets.selectSound;
        if (feverTargetSelectSound != null && feverTargetSelectSound.loadState == AudioDataLoadState.Unloaded)
            feverTargetSelectSound.LoadAudioData();
        if (streakCheerSound != null && streakCheerSound.loadState == AudioDataLoadState.Unloaded) streakCheerSound.LoadAudioData();
        if (feverButtonSound != null && feverButtonSound.loadState == AudioDataLoadState.Unloaded) feverButtonSound.LoadAudioData();
        if (duelCountdownSound != null && duelCountdownSound.loadState == AudioDataLoadState.Unloaded) duelCountdownSound.LoadAudioData();
        if (slapSound != null && slapSound.loadState == AudioDataLoadState.Unloaded) slapSound.LoadAudioData();
        BuildLineup();
        NewScreen("Dance Instructions");
        if (instructionsMusicClip != null)
        {
            menuMusic.loop = true;
            menuMusic.clip = instructionsMusicClip;
            menuMusic.volume = instructionsMusicVolume;
            menuMusic.Play();
        }
        screen.gameObject.AddComponent<MinigameInstructions>().ShowDance(screen, ShowSongPicker, FadeInstructionsMusic, feverRainbow);
    }

    private void FadeInstructionsMusic(float progress)
    {
        menuMusic.volume = instructionsMusicVolume * (1f - progress);
        if (progress >= 1f) menuMusic.Stop();
    }

    private static bool IsHumanoidClip(AnimationClip clip) => clip != null && clip.humanMotion;

    private void BuildLineup()
    {
        poseMesh = new Mesh { name = "Dance pose measurement" };
        generatedAssets.Add(poseMesh);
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
            if (animator.runtimeAnimatorController != null) animator.Update(0f);
            SkinnedMeshRenderer[] skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            float sole = SkinnedPose.LowestPoint(skins, poseMesh, poseVertices);
            float floor = DanceFloorHeight(position);
            if (!float.IsPositiveInfinity(sole))
            {
                position.y += floor - sole;
                model.position = position;
            }
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            var player = new Player
            {
                slot = i, binding = slots[i], animator = animator, idleController = animator.runtimeAnimatorController,
                skins = skins, floorHeight = floor,
                homePosition = position, homeRotation = model.rotation,
                // Keep the timing line steady while the animated head moves.
                head = new Vector3(position.x, head.position.y + 0.22f, position.z)
            };
            players.Add(player);
            if (i == GreenPlayerSlot)
            {
                greenPlayer = player;
                greenPlayerModel = model;
                var stageMark = new GameObject("Player 3 Stage Mark").transform;
                stageMark.SetParent(model.parent, false);
                stageMark.SetPositionAndRotation(model.position, model.rotation);
                model.SetParent(stageMark, true);
                dancers[i] = stageMark;
            }
        }

        SetSpotlightLineup();
    }

    private void SetSpotlightLineup()
    {
        if (streakSpotlights == null) return;
        var targets = new StreakSpotlights.Target[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            Transform dancer = dancers[player.slot];
            if (dancer == null) return;
            float chestHeight = player.head.y - dancer.position.y - 0.65f;
            targets[i] = new StreakSpotlights.Target(dancer, chestHeight);
        }
        streakSpotlights.SetLineup(targets);
    }

    private void NewScreen(string title)
    {
        StopMenuMusic();
        if (screen != null)
        {
            HideAnnouncement();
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
        int index = Mathf.Max(0, choices.FindIndex(choice => choice.track == selectedTrack));
        pickPlay = BuildSelectionPicker(screen, "Select a Song", choices.Count, index,
            i => choices[i].track.clip.name, i =>
            {
                (selectedTrack, chart) = choices[i];
                StartCoroutine(StartSong(selectedTrack, 0));
            }, i => Resources.Load<Texture2D>($"Track {Array.IndexOf(tracks, choices[i].track) + 1} Thumbnail"),
            selectionChanged: i =>
            {
                CancelTrackPreview();
                trackPreview = StartCoroutine(PlayTrackPreview(choices[i].track.clip));
            });
        BuildOvertimeToggle();
        if (!SceneLoadTransition.IsActive) pickPlay.Select();
    }

    private void StopMenuMusic()
    {
        CancelTrackPreview();
        if (menuMusic != null) menuMusic.Stop();
    }

    private void CancelTrackPreview()
    {
        if (trackPreview == null) return;
        StopCoroutine(trackPreview);
        trackPreview = null;
    }

    private IEnumerator PlayTrackPreview(AudioClip clip)
    {
        if (menuMusic.isPlaying && menuMusic.volume > 0f)
            yield return FadeTrackPreview(0f);
        menuMusic.Stop();

        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        while (clip.loadState == AudioDataLoadState.Loading) yield return null;
        if (clip.loadState != AudioDataLoadState.Loaded) yield break;

        // Let the picker render and wait out a loading reveal before starting the audio.
        yield return null;
        while (SceneLoadTransition.IsActive) yield return null;

        menuMusic.clip = clip;
        menuMusic.loop = false;
        menuMusic.volume = 0f;
        int startSample = TrackPreviewStartSeconds * clip.frequency;
        menuMusic.timeSamples = startSample < clip.samples ? startSample : 0;
        double startAt = AudioSettings.dspTime + 0.08;
        menuMusic.PlayScheduled(startAt);
        while (AudioSettings.dspTime < startAt) yield return null;
        yield return FadeTrackPreview(TrackPreviewVolume);
    }

    private IEnumerator FadeTrackPreview(float targetVolume)
    {
        float startVolume = menuMusic.volume;
        float elapsed = 0f;
        while (elapsed < TrackPreviewFadeSeconds)
        {
            menuMusic.volume = Mathf.Lerp(startVolume, targetVolume, elapsed / TrackPreviewFadeSeconds);
            yield return null;
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        }
        menuMusic.volume = targetVolume;
    }

#if UNITY_EDITOR
    public bool PreviewBar(DanceTrack track, int bar)
    {
        if (canvas == null || track == null || !track.TryGetTempo(out double bpm)) return false;
        int stepsPerBar = 4 * Math.Max(1, track.stepsPerBeat);
        if (bar < 0 || bar >= int.MaxValue / stepsPerBar) return false;
        double beat = 60.0 / bpm;
        double time = track.BarStart(bar, beat);
        double nextBar = track.BarStart(bar + 1, beat);
        bool extended = nextBar > track.clip.length;
        bool continuation = track.LastBar > 0 ? bar >= track.LastBar : time >= track.RoundEnd;
        double previewEnd = continuation || track.LastBar == 0 ? double.PositiveInfinity : track.RoundEnd;
        if (extended) previewEnd = nextBar;
        if (!track.TryBuild(out DanceChart preview, previewEnd, continuation, extended ? bar : -1)) return false;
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
        StartCoroutine(StartSong(track, Math.Max(0, time), extended ? nextBar : 0));
        return true;
    }
#endif

    private IEnumerator StartSong(DanceTrack track, double from, double previewEnd = 0)
    {
        ResetOvertime();
        if (streakSpotlights != null) streakSpotlights.SetStreaks(0);
        NewScreen("Dance Round");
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

        foreach (Player player in players)
        {
            player.score = new DanceScore();
            player.score.StartAt(chart, from - 0.000001);
        }
        BuildRoundHud(track);
        resumedAt = 0;
        // In a bar preview, let the player hear the approach to the first editable note.
        noteLeadSeconds = chart.secondsPerBeat * track.ApproachBeats;
        double audioFrom = Math.Max(0, from - noteLeadSeconds);
        bool hasAudio = audioFrom < music.clip.length;
        double audioStart = audioFrom;
        if (hasAudio)
        {
            int startSample = Mathf.Clamp((int)Math.Round(audioFrom * music.clip.frequency), 0, music.clip.samples - 1);
            music.timeSamples = startSample;
            audioStart = (double)startSample / music.clip.frequency;
        }
        double start = AudioSettings.dspTime + Math.Max(0.25, noteLeadSeconds - (from - audioFrom));
        songStart = start - audioStart;
        fadeStart = previewBar < 0 || (previewEnd == 0 && track.LastBar > 0 && previewBar < track.LastBar)
            ? track.FadeStart : double.PositiveInfinity;
        double fadeEnd = fadeStart + DanceTrack.FadeDuration;
        endTime = Math.Min(fadeEnd, Math.Max(Math.Max(music.clip.length, previewEnd), chart.LastTime + DanceScore.HitWindow + 0.001));
        if (hasAudio)
        {
            music.PlayScheduled(start);
            if (music.clip.length > fadeEnd) music.SetScheduledEndTime(songStart + fadeEnd);
        }
        PrepareOvertime(track);
        if (previewBar < 0)
            danceStartsAt = audioStart + TrackDanceDelay;
        else
            StartDances(audioFrom);
        visualClockSample = double.NaN;
        playing = true;
    }

    private void BuildRoundHud(DanceTrack track)
    {
        songLabel = CreateText("Song", screen, new Vector2(0f, 26f), new Vector2(780f, 38f), 22f);
        songLabel.rectTransform.anchorMin = songLabel.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        songLabel.text = previewBar < 0 ? track.clip.name : $"{track.clip.name}    ·    Testing bar {previewBar + 1}";

        // The lane canvas batches all moving notes separately from the mostly static HUD.
        RectTransform laneCanvas = CreateRect("Note Lanes", screen, Vector2.zero, Vector2.zero);
        laneCanvas.anchorMin = Vector2.zero;
        laneCanvas.anchorMax = Vector2.one;
        laneCanvas.SetAsFirstSibling();
        laneCanvas.gameObject.AddComponent<Canvas>();
        for (int i = 0; i < players.Count; i++)
            BuildLanes(players[i], laneCanvas, (i - (players.Count - 1) * 0.5f) * 150f);
        if (overtimeBoss != null)
        {
            BuildLanes(overtimeBoss, laneCanvas, 0f);
            BuildAnnouncements(screen, () => paused);
        }
        pauseOverlay = CreatePauseMenu(screen, () => SetPaused(false),
            () => LeaveRound(PlayerSelectionSession.IntroScreen.GameSelect),
            () => LeaveRound(PlayerSelectionSession.IntroScreen.PlayerSelect),
            () => LeaveRound(PlayerSelectionSession.IntroScreen.MainMenu), LoadGame, out resumeButton, "Resume");
    }

    private void BuildLanes(Player player, RectTransform laneCanvas, float scoreX)
    {
        int number = player.slot + 1;
        var row = CreateRect(number == 0 ? "Boss Keys" : $"Player {number} Keys", laneCanvas, Vector2.zero, Vector2.zero);
        player.lanes = row.gameObject.AddComponent<DanceLanes>();
        player.lanes.Build(screen, number, scoreX, player.binding.mode, outline, roundedSquareSprite, player.score,
            noteFinish, feverOutline, feverRainbow);
    }

    private void StartDances(double firstAudioTime)
    {
        if (danceClips.Length == 0) return;
        danceGraph = PlayableGraph.Create("Dance Break Animations");
        foreach (Player player in players) StartDancer(player, firstAudioTime);
        if (overtimeBoss != null) StartDancer(overtimeBoss, firstAudioTime);
        danceGraph.Play();
    }

    private void StartDancer(Player player, double firstAudioTime)
    {
        player.animator.applyRootMotion = false;
        player.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        player.animator.runtimeAnimatorController = null;
        player.danceOutput = AnimationPlayableOutput.Create(danceGraph, player.animator.name, player.animator);
        player.dancePlayable = default;
        player.danceIndex = -1;
        player.superDancing = false;
        player.nextDanceAt = firstAudioTime + DanceIntervals[Math.Max(0, player.slot)];
        SwitchDance(player, danceClips);
    }

    private void UpdateDance(Player player, double time)
    {
        if (!danceGraph.IsValid() || (activeFeverDancer == player && (!IsDueling(player) || !duel.Dancing))) return;
        bool superDance = player.score.Streak >= SuperDanceStreak;
        double interval = superDance ? SuperDanceInterval : DanceIntervals[Math.Max(0, player.slot)];
        if (superDance != player.superDancing)
        {
            player.superDancing = superDance;
            player.danceIndex = -1;
            player.nextDanceAt = time;
            if (!IsDueling(player))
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
        PlayDanceClip(player, clips[index]);
        player.danceIndex = index;
    }

    private void PlayDanceClip(Player player, AnimationClip clip)
    {
        AnimationClipPlayable next = AnimationClipPlayable.Create(danceGraph, clip);
        player.danceOutput.SetSourcePlayable(next);
        if (player.dancePlayable.IsValid()) player.dancePlayable.Destroy();
        player.dancePlayable = next;
    }

    private void StopDances()
    {
        danceStartsAt = double.PositiveInfinity;
        ClearDanceActions();
        if (greenPlayerModel != null) greenPlayerModel.localPosition = Vector3.zero;
        if (!danceGraph.IsValid()) return;
        danceGraph.Destroy();
        danceGraph = default;
        foreach (Player player in players)
            if (player.animator != null) player.animator.runtimeAnimatorController = player.idleController;
        if (overtimeBoss != null) overtimeBoss.animator.runtimeAnimatorController = overtimeBoss.idleController;
    }

    private void ClearDanceActions(bool resumeDancing = false)
    {
        if (doDirtyConfirmSounds != null) doDirtyConfirmSounds.Stop();
        if (crowd != null) crowd.StopJumping();
        foreach (Player player in players)
        {
            bool awayFromHome = player == activeFeverDancer || IsDueling(player) || player.respawnAtHome;
            bool interrupted = awayFromHome || player.knockedOutUntil > double.NegativeInfinity;
            CancelFever(player);
            ClearKnockoutLift(player);
            player.knockedOutUntil = double.NegativeInfinity;
            player.feverOutline.Show(null);
            if (awayFromHome)
                RestoreHome(player);
            player.respawnAtHome = false;
            if (resumeDancing && interrupted && danceGraph.IsValid()) SwitchDance(player, danceClips);
        }
        activeFeverDancer = null;
        approachingTarget = null;
        duelAccepted = false;
        duel = null;
    }

    private void CancelFever(Player player)
    {
        if (player.feverAction != null) StopCoroutine(player.feverAction);
        player.feverAction = null;
        player.feverActive = false;
        player.feverNote = (-1, -1);
        player.feverTarget = -1;
        player.feverOpponent = null;
        player.feverGraceUntil = double.NegativeInfinity;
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
        StopMenuMusic();
        if (hitSounds != null) hitSounds.Stop();
        SetPaused(false);
        StopDances();
        ResetOvertime();
    }

    protected override void OnDestroy()
    {
        foreach (Player player in players) player.feverOutline.Dispose();
        base.OnDestroy();
    }

    private void Update()
    {
        if (!playing || SceneLoadTransition.IsActive) return;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true || PausePressedOnGamepad())
        {
            SetPaused(!paused);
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
        StopDances();
        ResetOvertime();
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
        foreach (Player player in players)
        {
            if (time < player.knockedOutUntil) continue;
            if (IsDueling(player))
            {
                HandleDuelInput(player, input, device, visualPressTime);
                continue;
            }
            if (player.feverActive)
            {
                if (player.feverTarget >= 0) HandleFeverInput(player, input, device);
                continue;
            }
            if (time >= endTime) continue;
            if (time <= player.feverGraceUntil) continue;
            if (player.feverGraceUntil > double.NegativeInfinity)
            {
                AutoHitFeverNotes(player, player.feverGraceUntil, now);
                player.feverGraceUntil = double.NegativeInfinity;
            }
            for (int lane = 0; lane < 4; lane++)
            {
                if (!PressedInEvent(player.binding, device, input, lane)) continue;
                PressNote(player, lane, time, visualPressTime, now);
                if (player.feverActive) break;
            }
        }
    }

    private void PressNote(Player player, int lane, double time, double visualPressTime, double now)
    {
        player.lanes.PressKey(lane, now);
        LayoutKeys(player, canvas.rect);
        DanceScore score = player.score;
        int misses = score.Misses;
        string judgement = score.Press(chart, lane, time);
        if (judgement != null)
        {
            int index = score.next[lane] - 1;
            ShowNoteHit(player, lane, index, chart.lanes[lane][index], visualPressTime, now, judgement);
            if (score.Streak == SuperDanceStreak)
            {
                if (crowd != null) crowd.Jump();
                if (streakCheerSound != null) StartCoroutine(PlayStreakCheer(songStart));
            }
            if (score.Streak > FeverStreak && player.feverNote == (lane, index))
                BeginFever(player);
            else if (score.Streak == FeverStreak && player.feverNote.lane < 0 && danceGraph.IsValid() &&
                players.Count > 1 && feverWalk != null && IsHumanoidClip(feverSlap))
            {
                // The notes already falling keep their colors. Mark the first one beyond the spawn line.
                var next = score.NextNote(chart, visualSongTime + noteLeadSeconds);
                player.feverNote = (next.lane, next.index);
            }
            if (previewBar >= 0)
            {
                double offset = score.LastOffsetMs;
                songLabel.text = $"Testing bar {previewBar + 1}    ·    P{player.slot + 1}    ·    " +
                    $"{Math.Abs(offset):0} ms {(offset < 0 ? "early" : "late")}";
            }
        }
        else if (player.lanes.HasOffTimingNote(chart, lane, visualPressTime, noteLeadSeconds))
            judgement = score.PenalizeOffTiming();

        ClearUnavailableFeverNote(player);
        if (judgement != null || misses != score.Misses)
            player.lanes.Judge(score, judgement ?? "Miss", time);
    }

    private static void ClearUnavailableFeverNote(Player player)
    {
        var (lane, index) = player.feverNote;
        if (lane >= 0 && (player.score.Streak < FeverStreak || player.score.next[lane] > index))
            player.feverNote = (-1, -1);
    }

    private IEnumerator PlayStreakCheer(double roundStart)
    {
        yield return new WaitForSeconds(StreakCheerDelay);
        if (playing && songStart == roundStart) hitSounds.PlayOneShot(streakCheerSound, 0.5f);
    }

    private void ShowNoteHit(Player player, int lane, int index, double noteTime, double visualPressTime, double now, string judgement)
    {
        if (keyHit != null) hitSounds.PlayOneShot(keyHit);
        player.lanes.ShowHit(lane, index, noteTime, visualPressTime, now, judgement == DanceScore.Perfect);
    }

    private static bool PressedInEvent(PlayerSlotState slot, InputDevice device, InputEventPtr input, int lane)
    {
        ButtonControl button = ButtonFor(slot, device, lane);
        return button != null && !button.isPressed && button.ReadValueFromEvent(input, out float value)
            && value >= button.pressPointOrDefault;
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
            return lane switch { 0 => pad.buttonWest, 1 => pad.buttonSouth, 2 => pad.buttonNorth, _ => pad.buttonEast };
        return null;
    }

    private void BeginFever(Player player)
    {
        player.feverNote = (-1, -1);
        player.feverActive = true;
        player.feverTarget = players.IndexOf(player);
        CycleFeverTarget(player, 1);
        player.lanes.ShowFever();
        if (feverButtonSound != null) hitSounds.PlayOneShot(feverButtonSound);
    }

    private void CycleFeverTarget(Player player, int direction)
    {
        do
        {
            player.feverTarget = (player.feverTarget + direction + players.Count) % players.Count;
        } while (players[player.feverTarget] == player);
    }

    private void HandleFeverInput(Player player, InputEventPtr input, InputDevice device)
    {
        int previousTarget = player.feverTarget;
        if (PressedInEvent(player.binding, device, input, 0))
            CycleFeverTarget(player, -1);
        if (PressedInEvent(player.binding, device, input, 3))
            CycleFeverTarget(player, 1);
        if (player.feverTarget != previousTarget && feverTargetSelectSound != null)
            hitSounds.PlayOneShot(feverTargetSelectSound, PaperTossBombAssets.TargetSelectVolume);
        if (!PressedInEvent(player.binding, device, input, 2)) return;
        if (feverTargetSelectSound != null)
            doDirtyConfirmSounds.PlayOneShot(feverTargetSelectSound, PaperTossBombAssets.TargetSelectVolume);

        Player target = players[player.feverTarget];
        player.feverTarget = -1;
        player.feverOpponent = target;
        if (activeFeverDancer == target && approachingTarget == player && dancers[target.slot].position != slapDestination)
            duelAccepted = true;
        player.lanes.HideFeverControls();
        player.feverAction = StartCoroutine(PerformFever(player, target));
    }

    private IEnumerator PerformFever(Player player, Player target)
    {
        // Keep the target on their mark while another Fever action crosses the stage.
        while (activeFeverDancer != null || target.respawnAtHome || paused) yield return null;
        activeFeverDancer = player;
        Transform model = dancers[player.slot];
        Vector3 forward = player.homeRotation * Vector3.forward;
        Vector3 front = player.homePosition + forward * FeverWalkForward;
        Vector3 targetPosition = new Vector3(target.homePosition.x, front.y, target.homePosition.z);
        Vector3 slapPosition = targetPosition + forward * SlapDistance;

        approachingTarget = target;
        slapDestination = slapPosition;
        duelAccepted = target.feverOpponent == player;
        if (!duelAccepted)
        {
            PlayDanceClip(player, feverWalk);
            yield return WalkFeverLeg(model, front, StopForDuel, moonwalk: true);
            yield return WalkFeverLeg(model, slapPosition, StopForDuel, moonwalk: true);
        }
        approachingTarget = null;
        if (duelAccepted)
        {
            duelAccepted = false;
            yield return PerformDuel(player, target);
            yield break;
        }
        player.feverOpponent = null;
        model.rotation = Quaternion.LookRotation(targetPosition - slapPosition);
        PlayDanceClip(player, feverSlap);
        yield return new WaitForSeconds(SlapSoundAt);
        if (slapSound != null) hitSounds.PlayOneShot(slapSound);
        KnockOut(target);
        yield return new WaitForSeconds(Mathf.Max(0f, feverSlap.length - SlapSoundAt));

        PlayDanceClip(player, feverWalk);
        yield return WalkFeverLeg(model, front, moonwalk: true);
        yield return WalkFeverLeg(model, player.homePosition, moonwalk: true);
        model.SetPositionAndRotation(player.homePosition, player.homeRotation);
        activeFeverDancer = null;
        player.nextDanceAt = AudioSettings.dspTime - songStart;
        UpdateDance(player, player.nextDanceAt);

        for (float elapsed = 0f; elapsed < FeverBurstSeconds; elapsed += Time.deltaTime)
        {
            player.lanes.AnimateFeverBurst(elapsed / FeverBurstSeconds);
            yield return null;
        }
        player.lanes.HideFever();
        player.feverGraceUntil = AudioSettings.dspTime - songStart + FeverGraceSeconds;
        player.feverActive = false;
        player.feverAction = null;
    }

    private void KnockOut(Player target)
    {
        if (target.feverActive) target.lanes.HideFever();
        CancelFever(target);
        ApplyKnockout(target);
    }

    private void ApplyKnockout(Player target)
    {
        ClearKnockoutLift(target);
        target.knockedOutUntil = AudioSettings.dspTime - songStart + KnockoutSeconds;
        target.lanes.SetCountdown(KnockoutSeconds);
        target.lanes.ShowCelebration(null);
        if (!IsHumanoidClip(knockoutClip)) return;

        if (target == greenPlayer) greenPlayerModel.localPosition = Vector3.zero;
        PlayDanceClip(target, knockoutClip);
        // Sample Dead before measuring the mesh. The previous dance pose has a different floor level.
        danceGraph.Evaluate(0f);
        GroundKnockout(target);
    }

    private void GroundKnockout(Player target)
    {
        Transform model = dancers[target.slot];
        float lowest = SkinnedPose.LowestPoint(target.skins, poseMesh, poseVertices);
        if (float.IsPositiveInfinity(lowest)) return;

        float floor = DanceFloorHeight(model.position);
        target.knockoutLift = Mathf.Max(0f, floor + KnockoutFloorClearance - lowest);
        model.position += Vector3.up * target.knockoutLift;
    }

    private static float DanceFloorHeight(Vector3 position) =>
        Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit hit, 2f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : 0f;

    private void GroundGreenPlayer()
    {
        if (greenPlayerModel == null || !greenPlayer.dancePlayable.IsValid() ||
            greenPlayer.dancePlayable.GetAnimationClip() == knockoutClip) return;

        // Retargeted clips can drive this rig below the floor. Lift its pose without moving its stage mark.
        Vector3 stageMark = dancers[GreenPlayerSlot].position;
        float previousLift = greenPlayerModel.position.y - stageMark.y;
        float sole = SkinnedPose.LowestPoint(greenPlayer.skins, poseMesh, poseVertices);
        float lift = Mathf.Max(0f, previousLift + greenPlayer.floorHeight - sole);
        greenPlayerModel.position = stageMark + Vector3.up * lift;
    }

    private void ClearKnockoutLift(Player player)
    {
        if (player.knockoutLift <= 0f) return;
        Transform model = dancers[player.slot];
        if (model != null) model.position -= Vector3.up * player.knockoutLift;
        player.knockoutLift = 0f;
    }

    private bool UpdateKnockout(Player player, double time)
    {
        if (time < player.knockedOutUntil)
        {
            player.lanes.SetCountdown((int)Math.Ceiling(player.knockedOutUntil - time));
            return true;
        }
        if (player.knockedOutUntil > double.NegativeInfinity)
        {
            ClearKnockoutLift(player);
            if (player.respawnAtHome) RestoreHome(player);
            player.respawnAtHome = false;
            player.knockedOutUntil = double.NegativeInfinity;
            player.lanes.SetCountdown(0);
            player.superDancing = false;
            player.nextDanceAt = time;
        }
        return false;
    }

    private static IEnumerator WalkFeverLeg(Transform model, Vector3 destination, Func<bool> stop = null, bool moonwalk = false)
    {
        while (model.position != destination && (stop == null || !stop()))
        {
            StepTowards(model, destination, moonwalk);
            if (model.position != destination) yield return null;
        }
    }

    private void AutoHitFeverNotes(Player player, double through, double now)
    {
        DanceScore score = player.score;
        bool dueling = IsDueling(player);
        bool hit = false;
        var note = score.NextNote(chart);
        while (note.lane >= 0 && note.time <= through)
        {
            score.HitGreat(note.lane);
            if (dueling) player.lanes.HideNote(note.lane, note.index);
            else ShowNoteHit(player, note.lane, note.index, note.time, note.time, now, DanceScore.Great);
            hit = true;
            note = score.NextNote(chart);
        }
        if (hit) player.lanes.Judge(score, DanceScore.Great, now);
    }

    private void LateUpdate()
    {
        if (!playing || paused) return;
        GroundGreenPlayer();
        double time = AudioSettings.dspTime - songStart;
        UpdateVisualClock(time, Time.realtimeSinceStartupAsDouble);
        UpdateRoundVolume(time);
        if (time >= danceStartsAt)
        {
            StartDances(danceStartsAt);
            danceStartsAt = double.PositiveInfinity;
        }
        if (time >= overtimeAnnouncementAt)
        {
            overtimeAnnouncementAt = double.PositiveInfinity;
            ShowSpeedUp("Overtime!!", 2.5f);
        }
        bool hasNotes = false;
        int streakMask = 0;
        int feverTargets = 0;
        Rect viewport = canvas.rect;
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            bool dueling = IsDueling(player);
            bool knockedOut = UpdateKnockout(player, time);
            if (knockedOut)
                player.score.Expire(chart, time);
            else if (player.feverActive)
                AutoHitFeverNotes(player, visualSongTime, time);
            else
            {
                if (player.feverGraceUntil > double.NegativeInfinity)
                {
                    bool graceEnded = time > player.feverGraceUntil;
                    double through = graceEnded ? player.feverGraceUntil : Math.Min(player.feverGraceUntil, visualSongTime);
                    AutoHitFeverNotes(player, through, time);
                    if (graceEnded) player.feverGraceUntil = double.NegativeInfinity;
                }
                if (player.feverGraceUntil == double.NegativeInfinity && player.score.Expire(chart, time))
                {
                    ClearUnavailableFeverNote(player);
                    player.lanes.Judge(player.score, "Miss", time);
                }
            }
            if (player.feverTarget >= 0) feverTargets |= 1 << player.feverTarget;
            if (!knockedOut)
            {
                if (!dueling && player.score.Streak >= SuperDanceStreak) streakMask |= 1 << i;
                if (!dueling || duel.Dancing) UpdateDance(player, time);
            }
            LayoutKeys(player, viewport);
            if (dueling)
                RenderDuel(player);
            else
                hasNotes |= player.lanes.Render(chart, time, visualSongTime, noteLeadSeconds, player.feverNote);
            hasNotes |= player.feverAction != null || player.respawnAtHome;
        }
        for (int i = 0; i < players.Count; i++)
            players[i].feverOutline.Show((feverTargets & (1 << i)) != 0 ? dancers[players[i].slot] : null);
        if (streakSpotlights != null) streakSpotlights.SetStreaks(streakMask);
        if (overtimeBoss != null) hasNotes |= UpdateOvertimeBoss(time, viewport);
        if (CheckOvertimeBreak(time)) return;
        if (time >= endTime && (!hasNotes || (overtimeBoss != null && roundTrack.HasOvertimeEndBar))) Finish();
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
        bool dueling = IsDueling(player);
        Vector2 position = KeyHudPosition(player, canvasRect, dueling || player.respawnAtHome);
        if (dueling && duel.Round != null)
        {
            if (player == duel.Second)
                position.y = Mathf.Max(position.y, KeyHudPosition(duel.First, canvasRect, true).y + 2.6f * keySize);
            float margin = 2.9f * keySize;
            position.x = Mathf.Clamp(position.x, canvasRect.xMin + margin, canvasRect.xMax - margin);
        }
        float size = overtimeBoss != null
            ? Mathf.Min(keySize, canvasRect.width / ((players.Count + 1) * 6.8f)) : keySize;
        player.lanes.SetLayout(position, canvasRect, size, keyGap, noteLeadSeconds);
    }

    private Vector2 KeyHudPosition(Player player, Rect canvasRect, bool followDancer)
    {
        Vector3 head = player.head;
        if (followDancer) head += dancers[player.slot].position - player.homePosition - Vector3.up * player.knockoutLift;
        Vector2 viewport = mainCamera.WorldToViewportPoint(head);
        Vector2 position = Vector2.Scale(viewport - Vector2.one * 0.5f, canvasRect.size);
        position.y += keySize * 1.1f + 18f;
        if (player.slot >= 0 && player.slot < keyOffsets.Length) position += keyOffsets[player.slot];
        return position;
    }

    private void Finish()
    {
        playing = false;
        if (streakSpotlights != null) streakSpotlights.SetStreaks(0);
        music.volume = 0f;
        music.Stop();
        AnimationClipPlayable bossDance = overtimeBoss?.dancePlayable ?? default;
        var floorDancer = (character: overtimeActor != null ? overtimeActor.gameObject : null,
            clip: bossDance.IsValid() ? bossDance.GetAnimationClip() : null,
            time: bossDance.IsValid() ? bossDance.GetTime() : 0.0);
        StopDances();
        var entries = new PaperTossResults.Entry[players.Count];
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            DanceScore score = player.score;
            score.Expire(chart, double.PositiveInfinity);
            Transform model = player == greenPlayer ? greenPlayerModel : dancers[player.slot];
            entries[i] = new PaperTossResults.Entry(model.gameObject, player.slot + 1, score.Points);
        }
        SceneLoadTransition.PlayInScene(() =>
        {
            NewScreen("Dance Results");
            mainCamera.gameObject.SetActive(false);
            results = new GameObject("Dance Podium").AddComponent<PaperTossResults>();
            results.transform.SetParent(transform, false);
            results.Show(screen, entries, Replay, OpenPlayerSelect,
                () => PlayerSelectionSession.OpenInIntro(PlayerSelectionSession.IntroScreen.MainMenu),
                "Play Again", floorDancer);
            ResetOvertime();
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
