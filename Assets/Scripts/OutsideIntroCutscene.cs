using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Playables;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class OutsideIntroCutscene : MonoBehaviour
{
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
    [SerializeField] private string gameplayScene;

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
    private GameObject mainMenuVolume;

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
            OfficeUITheme.StyleText(label, isTitle: label.gameObject.name == "Title");
        startButton.transform.localScale *= 1.5f;
        OfficeUITheme.StyleButton(startButton);
        OfficeUITheme.RoundMainPlayButton(startButton.image);
        MasterVolumeDial dial = OfficeMenuUI.CreateMasterVolumeDial(mainMenu.transform.parent, bottomRight: true);
        dial.SetReturnTarget(startButton);
        startButton.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = dial, selectOnDown = dial };
        mainMenuVolume = dial.transform.parent.gameObject;
        mainMenuVolume.SetActive(false);
        skipPrompt = CreateSkipPrompt();
        startButton.onClick.AddListener(() => ShowPlayerSelect(false));

        soundtrack = CreateLoopingSource(birdsChirping, 1f);
        reaction = CreateLoopingSource(angry, 1f);
        nagging.LoadAudioData();
        menuTheme.LoadAudioData();
        PlayerSelectionSession.IntroScreen requestedScreen = PlayerSelectionSession.TakeRequestedScreen();
        if (requestedScreen == PlayerSelectionSession.IntroScreen.MainMenu)
        {
            ShowMainMenu();
            yield break;
        }

        if (requestedScreen == PlayerSelectionSession.IntroScreen.PlayerSelect)
        {
            PlayMenuTheme();
            ShowPlayerSelect(true);
            yield break;
        }
        head = worker.GetBoneTransform(HumanBodyBones.Head);
        soundtrack.Play();

        // Give the establishing shot a frame to render before starting its clock.
        yield return null;
        startedAt = Time.timeAsDouble;

        yield return CutAt(3);
        CutTo(shots[1]);
        soundtrack.Stop();
        soundtrack.clip = nagging;
        soundtrack.volume = 1f;
        soundtrack.Play();

        yield return CutAt(6.5);
        CutTo(shots[2]);
        boss.applyRootMotion = false;
        AnimationPlayableUtilities.PlayClip(boss, naggingGesture, out bossAnimation);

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
        mainMenu.SetActive(true);
        mainMenuVolume.SetActive(true);
        Cursor.visible = true;
        startButton.Select();
        PlayMenuTheme();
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
        if (skipPrompt.gameObject.activeSelf && SkipPressed())
        {
            StopAllCoroutines();
            StopCutsceneEffects();
            ShowMainMenu();
            return;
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

        var root = new GameObject("Player Select Menu", typeof(RectTransform));
        var rect = (RectTransform)root.transform;
        rect.SetParent(mainMenu.transform.parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        root.AddComponent<PlayerSelectMenu>().Open(playerSelectCamera, playerSelectPlatform,
            playerModels, restore, StartGame);
    }

    private bool StartGame() => SceneLoadTransition.TryLoad(gameplayScene, soundtrack, 0.4f);

    private void OnDestroy()
    {
        if (bossAnimation.IsValid())
            bossAnimation.Destroy();
    }
}
