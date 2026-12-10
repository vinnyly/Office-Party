using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class SceneLoadTransition : OfficeMenuUI
{
    private const string StartupScene = "Startup";
    private const string IntroScene = "Intro Cutscene Outside";
    private const float DropSeconds = 0.42f;
    private const float BounceSeconds = 0.48f;
    private const float ExitSeconds = 0.36f;
    private const float StartupAnimationSpeed = 0.7f;
    private const float StartupHoldSeconds = 1.4f;
    private static SceneLoadTransition active;
    public static bool IsActive => active != null;

    private RectTransform panel;
    private readonly Image[] dots = new Image[3];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ShowAtStartup()
    {
        string firstScene = SceneManager.GetActiveScene().name;
        bool loadIntro = firstScene == StartupScene;
        // Starting Play mode directly in the intro should show the same transition.
        if (!loadIntro && firstScene != IntroScene) return;
        if (loadIntro && !CanLoadScene(IntroScene)) return;

        Cursor.visible = false;
        SceneLoadTransition transition = CreateTransition(persist: loadIntro);
        transition.GetComponent<Image>().color = Color.black;
        transition.StartCoroutine(transition.LoadIntroAtStartup(loadIntro));
    }

    public static bool TryLoad(string sceneName, AudioSource outgoingMusic = null, float fadeSeconds = 0f)
    {
        if (IsActive || !CanLoadScene(sceneName)) return false;

        AsyncOperation load = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (load == null) return false;
        load.allowSceneActivation = false;

        SceneLoadTransition transition = CreateTransition(persist: true);
        transition.StartCoroutine(transition.RevealWhenLoaded(load, outgoingMusic, fadeSeconds, null, null));
        return true;
    }

    internal static void PlayInScene(Action covered, Action revealed, AudioSource outgoingMusic)
    {
        if (IsActive) return;

        SceneLoadTransition transition = CreateTransition(persist: false);
        transition.StartCoroutine(transition.RevealWhenLoaded(null, outgoingMusic,
            DropSeconds + BounceSeconds, covered, revealed));
    }

    private static bool CanLoadScene(string sceneName)
    {
        if (Application.CanStreamedLevelBeLoaded(sceneName)) return true;

        Debug.LogError($"Cannot load scene '{sceneName}'. Check the scenes enabled in the build.");
        return false;
    }

    private static SceneLoadTransition CreateTransition(bool persist)
    {
        var root = new GameObject("Scene Loading Screen", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(Image));
        if (persist)
            DontDestroyOnLoad(root);
        active = root.AddComponent<SceneLoadTransition>();
        active.BuildScreen();
        EventSystem.current?.SetSelectedGameObject(null);
        return active;
    }

    private IEnumerator LoadIntroAtStartup(bool loadIntro)
    {
        // Give the loading canvas a frame to draw before beginning the scene load.
        yield return null;

        AsyncOperation load = null;
        if (loadIntro)
        {
            load = SceneManager.LoadSceneAsync(IntroScene, LoadSceneMode.Single);
            if (load != null) load.allowSceneActivation = false;
        }

        yield return RevealWhenLoaded(load, null, 0f, null, null, startup: true);
    }

    private void BuildScreen()
    {
        Canvas canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MaxValue;
        CanvasScaler scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        // Block clicks everywhere, including the portion the moving panel has yet to cover.
        GetComponent<Image>().color = Color.clear;

        panel = CreateRect("Loading Panel", transform, Vector2.zero, Vector2.zero);
        SetEntryPose(0f);
        panel.gameObject.AddComponent<Image>().color = new Color32(183, 224, 248, 255);

        var logo = CreateRect("Game Logo", panel, Vector2.zero, new Vector2(104f, 104f)).gameObject.AddComponent<Image>();
        logo.sprite = Resources.Load<Sprite>("Logo");
        logo.preserveAspect = true;
        logo.raycastTarget = false;

        Sprite circle = CreateRoundedRectSprite(36, 16f);
        for (int i = 0; i < dots.Length; i++)
        {
            var rect = CreateRect("Loading Dot " + (i + 1), panel, Vector2.zero, Vector2.one * 10f);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.085f);
            dots[i] = rect.gameObject.AddComponent<Image>();
            dots[i].sprite = circle;
            dots[i].raycastTarget = false;
        }
        AnimateDots();
    }

    private void Update() => AnimateDots();

    private void AnimateDots()
    {
        for (int i = 0; i < dots.Length; i++)
        {
            float phase = Mathf.Repeat(Time.unscaledTime - i * 0.14f, 1.08f);
            float pulse = Mathf.Sin(Mathf.PI * Mathf.Clamp01(phase / 0.48f));
            dots[i].rectTransform.anchoredPosition = new Vector2((i - 1) * 22f, 6f * pulse);
            dots[i].color = new Color(0.10f, 0.26f, 0.39f, 0.4f + 0.6f * pulse);
        }
    }

    private void SetPanelHeight(float offset)
    {
        // Move by a fraction of the viewport so resizing during a load keeps the panel full-screen.
        panel.anchorMin = new Vector2(0f, offset);
        panel.anchorMax = new Vector2(1f, 1f + offset);
    }

    private static float EntryOffset(float elapsed)
    {
        if (elapsed < DropSeconds)
        {
            float fall = elapsed / DropSeconds;
            return 1f - fall * fall;
        }

        float bounce = Mathf.Clamp01((elapsed - DropSeconds) / BounceSeconds);
        return 0.055f * 4f * bounce * (1f - bounce);
    }

    private static float EntryAngle(float elapsed)
    {
        if (elapsed < DropSeconds)
            return Mathf.Lerp(-8f, -13f, elapsed / DropSeconds);

        float bounce = Mathf.Clamp01((elapsed - DropSeconds) / BounceSeconds);
        float remaining = 1f - bounce;
        return -13f * remaining * remaining * Mathf.Cos(3f * Mathf.PI * bounce);
    }

    private void SetEntryPose(float elapsed)
    {
        float angle = EntryAngle(elapsed);
        panel.localRotation = Quaternion.Euler(0f, 0f, angle);

        // Lift the center as the panel tips so the lower corner lands on the bottom edge.
        Rect viewport = ((RectTransform)transform).rect;
        float radians = angle * Mathf.Deg2Rad;
        float cornerLift = 0.5f * (Mathf.Abs(Mathf.Sin(radians)) * viewport.width /
            Mathf.Max(1f, viewport.height) + Mathf.Cos(radians) - 1f);
        SetPanelHeight(EntryOffset(elapsed) + cornerLift);
    }

    private IEnumerator RevealWhenLoaded(AsyncOperation load, AudioSource music, float fadeSeconds,
        Action covered, Action revealed, bool startup = false)
    {
        float animationSpeed = startup ? StartupAnimationSpeed : 1f;
        float fade = music != null && music.isPlaying ? Mathf.Max(0f, fadeSeconds) : 0f;
        float volume = music != null ? music.volume : 0f;
        float elapsed = 0f;
        float animationTime = 0f;
        while (animationTime < DropSeconds + BounceSeconds || elapsed < fade || (load != null && load.progress < 0.9f))
        {
            yield return null;
            elapsed += Time.unscaledDeltaTime;
            // A slow loading frame should not skip the entire drop or bounce.
            float step = Mathf.Min(Time.unscaledDeltaTime, 0.05f) * animationSpeed;
            animationTime = animationTime < DropSeconds
                ? Mathf.Min(DropSeconds, animationTime + step)
                : animationTime + step;
            SetEntryPose(animationTime);
            if (music != null && fade > 0f)
                music.volume = volume * (1f - Mathf.Clamp01(elapsed / fade));
        }

        double coveredAt = Time.realtimeSinceStartupAsDouble;
        if (music != null) music.Stop();
        if (load != null)
        {
            load.allowSceneActivation = true;
            yield return load;
        }
        else
            covered?.Invoke();
        // Let the destination run Start and draw behind the settled panel before revealing it.
        yield return null;

        if (startup)
        {
            OutsideIntroCutscene intro = FindFirstObjectByType<OutsideIntroCutscene>();
            if (intro != null) yield return intro.WaitForMenuBackground();
            while (Time.realtimeSinceStartupAsDouble < coveredAt + StartupHoldSeconds)
                yield return null;
            GetComponent<Image>().color = Color.clear;
        }

        float exitTime = 0f;
        while (exitTime < ExitSeconds)
        {
            yield return null;
            exitTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f) * animationSpeed;
            float fall = Mathf.Clamp01(exitTime / ExitSeconds);
            SetPanelHeight(-fall * fall);
        }
        Destroy(gameObject);
        revealed?.Invoke();
    }
}
