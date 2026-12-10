using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Playables;
using UnityEngine.UI;
using UnityEngine.Video;

[DisallowMultipleComponent]
public sealed class OutsideIntroCutscene : OfficeMenuUI
{
    private const float VideoLoadTimeoutSeconds = 20f;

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
    private TMP_Text skipPrompt;
    private Material skipPromptGlow;
    private GameObject mainMenuVolume;
    private ResourceRequest menuBackgroundLoad;
    private VideoPlayer menuBackground;
    private RawImage menuBackgroundImage;
    private long firstMenuVideoFrame = -1;
    private bool menuBackgroundFailed;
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
        skipPrompt = CreateSkipPrompt(mainMenu.transform.parent, out skipPromptGlow);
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

        PrepareMenuBackground();
        if (SceneLoadTransition.IsActive)
        {
            skipPrompt.gameObject.SetActive(false);
            while (SceneLoadTransition.IsActive) yield return null;
            skipPrompt.gameObject.SetActive(true);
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

        yield return CutAt(17.5);
        ShowMainMenu();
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
        if (menuBackground != null && menuBackground.isPaused && !menuBackgroundFailed)
            menuBackground.Play();
        mainMenu.SetActive(true);
        mainMenuVolume.SetActive(true);
        Cursor.visible = true;
        startButton.Select();
        PlayMenuTheme();
    }

    internal IEnumerator WaitForMenuBackground()
    {
        PrepareMenuBackground();

        double deadline = Time.realtimeSinceStartupAsDouble + VideoLoadTimeoutSeconds;
        while (!menuBackgroundFailed && (menuBackgroundImage == null || !menuBackgroundImage.enabled))
        {
            if (Time.realtimeSinceStartupAsDouble >= deadline)
            {
                Debug.LogWarning("Timed out waiting for the main menu background video to advance.", this);
                yield break;
            }
            yield return null;
        }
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
        if (clip == null)
        {
            menuBackgroundFailed = true;
            Debug.LogWarning("The main menu background video could not be loaded.", this);
            return;
        }

        // The decoder writes to the same texture before and after the menu camera becomes visible.
        var target = new RenderTexture((int)clip.width, (int)clip.height, 0, RenderTextureFormat.ARGB32)
        {
            name = "Main Menu Video",
            wrapMode = TextureWrapMode.Clamp
        };
        generatedAssets.Add(target);
        if (!target.Create())
        {
            menuBackgroundFailed = true;
            Debug.LogWarning("Could not create the main menu video texture.", this);
            return;
        }
        menuBackgroundImage = CreateMenuVideoBackdrop(target, clip);
        menuBackground = gameObject.AddComponent<VideoPlayer>();
        menuBackground.playOnAwake = false;
        menuBackground.clip = clip;
        menuBackground.renderMode = VideoRenderMode.RenderTexture;
        menuBackground.targetTexture = target;
        menuBackground.audioOutputMode = VideoAudioOutputMode.None;
        menuBackground.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        if (menuBackground.canSetSkipOnDrop)
            menuBackground.skipOnDrop = false;
        menuBackground.isLooping = true;
        menuBackground.sendFrameReadyEvents = true;
        menuBackground.frameReady += OnMenuVideoFrame;
        menuBackground.errorReceived += OnMenuBackgroundError;
        menuBackground.Play();
    }

    private RawImage CreateMenuVideoBackdrop(RenderTexture target, VideoClip clip)
    {
        var backdrop = new GameObject("Menu Video Backdrop", typeof(RectTransform), typeof(Canvas));
        backdrop.transform.SetParent(menuCamera.transform, false);
        generatedAssets.Add(backdrop);
        var canvas = backdrop.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = menuCamera;
        canvas.planeDistance = Mathf.Lerp(menuCamera.nearClipPlane, menuCamera.farClipPlane, 0.99f);
        canvas.sortingOrder = short.MinValue;

        var rect = CreateRect("Video", backdrop.transform, Vector2.zero, Vector2.zero);
        var image = rect.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.texture = target;
        image.enabled = false;
        var fit = rect.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectRatio = (float)target.width / target.height;
        if (clip.pixelAspectRatioNumerator > 0 && clip.pixelAspectRatioDenominator > 0)
            fit.aspectRatio *= (float)clip.pixelAspectRatioNumerator / clip.pixelAspectRatioDenominator;
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        return image;
    }

    private void OnMenuVideoFrame(VideoPlayer video, long frame)
    {
        if (frame < 0 || frame == firstMenuVideoFrame) return;
        if (firstMenuVideoFrame < 0)
        {
            firstMenuVideoFrame = frame;
            return;
        }
        menuBackgroundImage.enabled = true;
        video.sendFrameReadyEvents = false;
    }

    private void OnMenuBackgroundError(VideoPlayer video, string message)
    {
        menuBackgroundFailed = true;
        menuBackgroundImage.enabled = false;
        video.sendFrameReadyEvents = false;
        Debug.LogWarning($"The main menu background video could not be played: {message}", video);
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
        if (activeCamera == menuCamera && menuBackground != null && menuBackground.isPlaying)
            menuBackground.Pause();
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

            PulseSkipPrompt(skipPromptGlow);
        }
        if (!shaking) return;

        float seconds = (float)(Time.timeAsDouble - shakeStartedAt);
        float yaw = 2f * Mathf.Sin(seconds * 11f * 2f * Mathf.PI);
        Vector3 vertical = head.parent.InverseTransformDirection(Vector3.up);
        head.localRotation = Quaternion.AngleAxis(yaw, vertical) * restingHeadRotation;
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
        {
            menuBackground.frameReady -= OnMenuVideoFrame;
            menuBackground.errorReceived -= OnMenuBackgroundError;
            menuBackground.targetTexture = null;
        }
        if (bossAnimation.IsValid())
            bossAnimation.Destroy();
        base.OnDestroy();
    }
}
