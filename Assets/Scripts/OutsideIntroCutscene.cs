using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.UI;
using UnityEngine.Video;

[DisallowMultipleComponent]
public sealed class OutsideIntroCutscene : OfficeMenuUI
{
    private static readonly (string name, string scene)[] Games =
    {
        ("Avoid the Boss", "Minigame 1"),
        ("Trash Basketball", "Minigame 2"),
        ("Dance Break", "Minigame 3")
    };

    [Header("Camera cuts, in playback order")]
    [SerializeField] private Camera[] shots;
    [SerializeField] private Camera menuCamera;

    [Header("Player select")]
    [SerializeField] private Camera playerSelectCamera;
    [SerializeField] private BoxCollider playerSelectPlatform;
    [SerializeField] private GameObject[] playerModels;

    [Header("Cast")]
    [SerializeField] private Animator boss;
    [SerializeField] private AnimationClip naggingGesture;
    [SerializeField] private Animator worker;

    [Header("Soundtrack")]
    [SerializeField] private AudioClip birdsChirping;
    [SerializeField] private AudioClip nagging;
    [SerializeField] private AudioClip angry;
    [SerializeField] private AudioClip menuTheme;

    [Header("Screen overlays")]
    [SerializeField] private GameObject mainMenu;
    [SerializeField] private Button startButton;

    private Camera activeCamera;
    private AudioSource soundtrack;
    private AudioSource reaction;
    private PlayableGraph bossAnimation;
    private Transform head;
    private Quaternion restingHeadRotation;
    private double startedAt;
    private double shakeStartedAt;
    private bool shaking;
    private TextMeshProUGUI skipPrompt;
    private Material skipPromptGlow;
    private GameObject mainMenuVolume;
    private ResourceRequest menuBackgroundLoad;
    private VideoPlayer menuBackground;
    private PlayerSelectMenu playerSelect;
    private string playerSelectReturnScene;
    private RectTransform gameSelect;
    private Button gameSelectPlay;

    private IEnumerator Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;
        foreach (Camera shot in shots)
            shot.gameObject.SetActive(shot == shots[0]);
        activeCamera = shots[0];
        menuCamera.gameObject.SetActive(false);
        playerSelectCamera.gameObject.SetActive(false);
        playerSelectPlatform.gameObject.SetActive(false);
        mainMenu.SetActive(false);
        foreach (TMP_Text label in mainMenu.GetComponentsInChildren<TMP_Text>(true))
        {
            bool isTitle = label.gameObject.name == "Title";
            OfficeUITheme.StyleText(label, isTitle);
            if (!isTitle) continue;

            TMP_Text byline = CreateText("Byline", label.transform, new Vector2(0f, -4f), new Vector2(0f, 24f), 18f);
            byline.text = "By Vincent Ly and Stanley Xiao";
            byline.enableAutoSizing = true;
            byline.fontSizeMin = 12f;
            byline.fontSizeMax = 18f;
            RectTransform bylineRect = byline.rectTransform;
            bylineRect.anchorMin = Vector2.zero;
            bylineRect.anchorMax = Vector2.right;
            bylineRect.pivot = new Vector2(0.5f, 1f);
            bylineRect.anchoredPosition = new Vector2(0f, -4f);
        }
        var playRect = (RectTransform)startButton.transform;
        playRect.anchoredPosition = new Vector2(playRect.anchoredPosition.x, -300f);
        playRect.localScale *= 1.5f;
        OfficeUITheme.StyleButton(startButton);
        OfficeUITheme.RoundMainPlayButton(startButton.image);
        MasterVolumeBar volumeBar = OfficeMenuUI.CreateMasterVolumeBar(mainMenu.transform.parent, bottomRight: true);
        volumeBar.SetReturnTarget(startButton);
        startButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = volumeBar, selectOnDown = volumeBar };
        mainMenuVolume = volumeBar.transform.parent.gameObject;
        mainMenuVolume.SetActive(false);
        skipPrompt = CreateSkipPrompt();
        startButton.onClick.AddListener(() => ShowPlayerSelect(false));

        soundtrack = CreateLoopingSource(birdsChirping, 1f);
        reaction = CreateLoopingSource(angry, 1f);
        nagging.LoadAudioData();
        menuTheme.LoadAudioData();
        var (requestedScreen, returnScene) = PlayerSelectionSession.TakeIntroRequest();
        if (requestedScreen == PlayerSelectionSession.IntroScreen.MainMenu)
        {
            ShowMainMenu();
            yield break;
        }

        if (requestedScreen == PlayerSelectionSession.IntroScreen.PlayerSelect)
        {
            playerSelectReturnScene = returnScene;
            PlayMenuTheme();
            ShowPlayerSelect(true);
            yield break;
        }
        if (requestedScreen == PlayerSelectionSession.IntroScreen.GameSelect)
        {
            skipPrompt.gameObject.SetActive(false);
            PlayMenuTheme();
            ShowGameSelect();
            yield break;
        }
        head = worker.GetBoneTransform(HumanBodyBones.Head);
        soundtrack.Play();

        // Give the establishing shot a frame to render before starting its clock.
        yield return null;
        startedAt = Time.timeAsDouble;

        yield return CutAt(3);
        CutTo(shots[1]);
        boss.applyRootMotion = false;
        AnimationPlayableUtilities.PlayClip(boss, naggingGesture, out bossAnimation);
        soundtrack.Stop();
        soundtrack.clip = nagging;
        soundtrack.volume = 1f;
        soundtrack.Play();

        yield return CutAt(6.5);
        CutTo(shots[2]);

        yield return CutAt(10);
        CutTo(shots[3]);
        restingHeadRotation = head.localRotation;
        shakeStartedAt = Time.timeAsDouble;
        shaking = true;
        reaction.Play();

        yield return CutAt(12.5);
        CutTo(shots[4]);

        yield return CutAt(14.5);
        activeCamera.cullingMask = 0;
        activeCamera.clearFlags = CameraClearFlags.SolidColor;
        activeCamera.backgroundColor = Color.black;
        StopCutsceneEffects();
        PrepareMenuBackground();

        yield return CutAt(17.5);
        ShowMainMenu();
    }

    private TextMeshProUGUI CreateSkipPrompt()
    {
        var label = new GameObject("Skip Prompt", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        RectTransform rect = label.rectTransform;
        rect.SetParent(mainMenu.transform.parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = new Vector2(-24f, 18f);
        rect.sizeDelta = new Vector2(200f, 40f);
        label.text = "Click to skip";
        label.fontSize = 24f;
        label.alignment = TextAlignmentOptions.BottomRight;
        OfficeUITheme.StyleText(label);
        skipPromptGlow = new Material(label.fontSharedMaterial);
        generatedAssets.Add(skipPromptGlow);
        skipPromptGlow.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        skipPromptGlow.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        skipPromptGlow.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
        skipPromptGlow.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.5f);
        skipPromptGlow.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.75f);
        label.fontSharedMaterial = skipPromptGlow;
        label.raycastTarget = false;
        return label;
    }

    private void StopCutsceneEffects()
    {
        soundtrack.Stop();
        reaction.Stop();
        if (shaking)
        {
            shaking = false;
            head.localRotation = restingHeadRotation;
        }
        if (bossAnimation.IsValid())
            bossAnimation.Destroy();
    }

    private void ShowMainMenu()
    {
        skipPrompt.gameObject.SetActive(false);
        CutTo(menuCamera);
        PrepareMenuBackground();
        if (menuBackground != null && menuBackground.isPrepared)
            menuBackground.Play();
        mainMenu.SetActive(true);
        mainMenuVolume.SetActive(true);
        Cursor.visible = true;
        startButton.Select();
        PlayMenuTheme();
    }

    private void PrepareMenuBackground()
    {
        if (menuBackgroundLoad != null) return;
        menuBackgroundLoad = Resources.LoadAsync<VideoClip>("Main_Menu_Background_Video");
        menuBackgroundLoad.completed += OnMenuBackgroundLoaded;
    }

    private void OnMenuBackgroundLoaded(AsyncOperation operation)
    {
        if (activeCamera == playerSelectCamera) return;
        var clip = ((ResourceRequest)operation).asset as VideoClip;
        if (clip == null) return;

        // Prepare on the active controller while the menu camera is still disabled.
        menuBackground = gameObject.AddComponent<VideoPlayer>();
        menuBackground.playOnAwake = false;
        menuBackground.clip = clip;
        menuBackground.targetCamera = menuCamera;
        menuBackground.renderMode = VideoRenderMode.CameraFarPlane;
        menuBackground.aspectRatio = VideoAspectRatio.FitOutside;
        menuBackground.audioOutputMode = VideoAudioOutputMode.None;
        menuBackground.isLooping = true;
        menuBackground.prepareCompleted += OnMenuBackgroundPrepared;
        menuBackground.Prepare();
    }

    private void OnMenuBackgroundPrepared(VideoPlayer video)
    {
        if (activeCamera == menuCamera)
            video.Play();
    }

    private void PlayMenuTheme()
    {
        soundtrack.clip = menuTheme;
        soundtrack.volume = 0.68f;
        soundtrack.Play();
    }

    private WaitUntil CutAt(double seconds) =>
        new WaitUntil(() => Time.timeAsDouble >= startedAt + seconds);

    private void CutTo(Camera next)
    {
        if (activeCamera == next) return;
        if (activeCamera == menuCamera && menuBackground != null)
            menuBackground.Stop();
        // Each shot carries its own listener as well as its authored lens and framing.
        activeCamera.gameObject.SetActive(false);
        next.gameObject.SetActive(true);
        activeCamera = next;
    }

    private AudioSource CreateLoopingSource(AudioClip clip, float volume)
    {
        clip.LoadAudioData();
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.clip = clip;
        source.volume = volume;
        return source;
    }

    private void LateUpdate()
    {
        // Read the skip after UI input processing so this press cannot also activate Start.
        if (skipPrompt != null && skipPrompt.gameObject.activeSelf)
        {
            if (SkipPressed())
            {
                StopAllCoroutines();
                StopCutsceneEffects();
                ShowMainMenu();
                return;
            }

            const float glowPeriod = 1.7f;
            float pulse = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * (2f * Mathf.PI / glowPeriod));
            Color glow = OfficeUITheme.Amber;
            glow.a = Mathf.Lerp(0.18f, 0.9f, pulse);
            skipPromptGlow.SetColor(ShaderUtilities.ID_UnderlayColor, glow);
        }
        if (!shaking) return;

        float seconds = (float)(Time.timeAsDouble - shakeStartedAt);
        float yaw = 2f * Mathf.Sin(seconds * 11f * 2f * Mathf.PI);
        Vector3 vertical = head.parent.InverseTransformDirection(Vector3.up);
        head.localRotation = Quaternion.AngleAxis(yaw, vertical) * restingHeadRotation;
    }

    private static bool SkipPressed()
    {
        Mouse mouse = Mouse.current;
        return mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame ||
            mouse.middleButton.wasPressedThisFrame || mouse.backButton.wasPressedThisFrame || mouse.forwardButton.wasPressedThisFrame);
    }

    private void ShowPlayerSelect(bool restore)
    {
        mainMenu.SetActive(false);
        mainMenuVolume.SetActive(false);
        skipPrompt.gameObject.SetActive(false);
        CutTo(playerSelectCamera);
        playerSelectPlatform.gameObject.SetActive(true);
        Cursor.visible = true;

        if (gameSelect != null)
        {
            EventSystem.current?.SetSelectedGameObject(null);
            gameSelect.gameObject.SetActive(false);
        }
        if (playerSelect != null)
        {
            playerSelect.gameObject.SetActive(true);
            return;
        }

        playerSelect = CreateMenuRoot("Player Select Menu").gameObject.AddComponent<PlayerSelectMenu>();
        playerSelect.Open(playerSelectCamera, playerSelectPlatform, playerModels, restore, ContinueFromPlayerSelect);
    }

    private void ContinueFromPlayerSelect()
    {
        if (string.IsNullOrEmpty(playerSelectReturnScene))
            ShowGameSelect();
        else
            SceneLoadTransition.TryLoad(playerSelectReturnScene, soundtrack, 0.4f);
    }

    private void ShowGameSelect()
    {
        CutTo(playerSelectCamera);
        if (playerSelect != null) playerSelect.gameObject.SetActive(false);
        playerSelectPlatform.gameObject.SetActive(false);
        Cursor.visible = true;

        if (gameSelect == null)
        {
            gameSelect = CreateMenuRoot("Game Select Menu");
            roundedSquareSprite = CreateRoundedRectSprite(48, 9f);
            gameSelectPlay = BuildSelectionPicker(gameSelect, "Select a Game", Games.Length, 0,
                index => Games[index].name, PlayGame, index => Resources.Load<Texture2D>($"Minigame {index + 1} Thumbnail"),
                () => ShowPlayerSelect(true));
        }
        gameSelect.gameObject.SetActive(true);
        gameSelectPlay.Select();
    }

    private void PlayGame(int index)
    {
        var slots = new PlayerSlotState[GameController.MaxPlayers];
        PlayerSelectionSession.CopyTo(slots);
        int ready = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].IsReady && slots[i].IsDeviceAvailable)
                ready++;
            else
                slots[i].Clear();
        }

        if (ready < GameController.MinimumPlayers)
        {
            ShowPlayerSelect(true);
            return;
        }
        if (SceneLoadTransition.TryLoad(Games[index].scene, soundtrack, 0.4f))
            PlayerSelectionSession.Save(slots);
    }

    private RectTransform CreateMenuRoot(string name)
    {
        RectTransform root = CreateRect(name, mainMenu.transform.parent, Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        return root;
    }

    protected override void OnDestroy()
    {
        if (menuBackgroundLoad != null)
            menuBackgroundLoad.completed -= OnMenuBackgroundLoaded;
        if (menuBackground != null)
            menuBackground.prepareCompleted -= OnMenuBackgroundPrepared;
        if (bossAnimation.IsValid())
            bossAnimation.Destroy();
        base.OnDestroy();
    }
}
