using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class GameUI : OfficeMenuUI
{
    private static readonly Color SpeedUpBannerColor = new Color(0.84f, 0.24f, 0.16f, 0.96f);
    public static readonly Color RoundCompleteBannerColor = new Color(0.14f, 0.62f, 0.36f, 0.96f);
    public static readonly Color NightmareBannerColor = new Color(0.55f, 0.10f, 0.28f, 0.96f);
    private static readonly Color32 CaptureRed = new Color32(255, 22, 44, 255);
    private const float StatPadding = 12f;

    private GameObject canvasObject;
    private GameObject overlay;
    private GameObject pauseOverlay;
    private Button pauseNextGame;
    private GameObject hud;
    private RectTransform nameplateLayer;
    private sealed class Nameplate
    {
        public Behaviour actor;
        public Renderer model;
        public RectTransform badge;
        public Bounds relativeBounds;
        public Bounds? lastBounds;
        public bool followWhileDisabled;
    }

    private readonly List<Nameplate> nameplates = new List<Nameplate>(GameController.MaxPlayers + 1);
    private Matrix4x4 lastViewProjection;
    private Matrix4x4 lastLabelTransform;
    private Rect lastViewport;
    private Vector2 lastClipPlanes;
    private Vector3 bossScreenTop;
    private GameObject announcementBanner;
    private Image announcementBg;
    private TMP_Text announcementText;
    private float announcementTimer;
    private TMP_Text speedUpEffect;
    private Coroutine speedUpAnimation;
    private BossMovement bossActor;
    private readonly CapturedPlayerOutline captiveOutline = new CapturedPlayerOutline();
    private TMP_Text rescueWarning;
    private TMP_Text niceSave;
    private Vector3 niceSaveOrigin;
    private Vector2 niceSaveOffset;
    private float niceSaveStarted;
    private Transform shakingCamera;
    private Vector3 cameraRestPosition;

    private TMP_Text title;
    private TMP_Text scoreText;
    private TMP_Text details;
    private TMP_Text status;
    private TMP_Text roundLabel;
    private TMP_Text hudScore;
    private TMP_Text patrolLabel;
    private RectTransform roundStats;
    private int displayedScore = -1;
    private PatrolStyle? displayedPatrolStyle;
    private double displayedTime = double.NaN;
    private TMP_Text timerLabel;
    private RectTransform captureEffect;
    private readonly RectTransform[] captureMarks = new RectTransform[GameController.CaptureLimit];
    private Coroutine captureAnimation;
    private int capturesShown;
    private int capturesQueued;
    private bool awaitingCaptureResult;
    private TMP_Text playLabel;

    private RectTransform nextGameButton;

    // Creates the result overlay and gameplay HUD.
    public bool Build(GameController controller, PlayerMovement[] players = null, BossMovement boss = null)
    {
        if (canvasObject != null)
            return true;

        if (TMP_Settings.defaultFontAsset == null)
        {
            Debug.LogError(
                "Import TMP Essential Resources from Window > TextMeshPro.",
                this
            );

            return false;
        }

        EnsureEventSystem();
        bossActor = boss;

        roundedSquareSprite = CreateRoundedRectSprite(64, 16);
        canvasObject = new GameObject(
            "Game UI",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster)
        );

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 0.5f;

        nameplateLayer = CreateRect("Character Labels", canvasObject.transform, Vector2.zero, Vector2.zero);
        nameplateLayer.anchorMin = Vector2.zero;
        nameplateLayer.anchorMax = Vector2.one;
        nameplateLayer.gameObject.SetActive(false);
        for (int i = 0; players != null && i < Mathf.Min(players.Length, PlayerColors.Length); i++)
        {
            AddNameplate(players[i], $"P{i + 1}", PlayerColors[i], 34f);
        }
        AddNameplate(boss, "BOSS", Color.gray, 54f);
        niceSave = CreateText("Nice Save", nameplateLayer, Vector2.zero, new Vector2(220, 56), 16f);
        niceSave.text = "Nice save!";
        niceSave.gameObject.SetActive(false);

        BuildHud();
        RectTransform bannerRect = CreateRect(
            "Announcement Banner",
            canvasObject.transform,
            new Vector2(0, -106),
            new Vector2(560, 52)
        );

        bannerRect.anchorMin = bannerRect.anchorMax = new Vector2(0.5f, 1f);
        announcementBanner = bannerRect.gameObject;

        Image bannerPanel = announcementBanner.AddComponent<Image>();
        OfficeUITheme.StylePanel(bannerPanel, 2);
        bannerPanel.raycastTarget = false;
        RectTransform accent = CreateRect("Announcement Accent", bannerRect, new Vector2(8f, 0f), new Vector2(4f, 28f));
        accent.anchorMin = accent.anchorMax = new Vector2(0f, 0.5f);
        announcementBg = accent.gameObject.AddComponent<Image>();
        announcementBg.color = SpeedUpBannerColor;
        announcementBg.raycastTarget = false;

        announcementText = CreateText(
            "Announcement Text",
            bannerRect,
            Vector2.zero,
            new Vector2(530, 46),
            26
        );

        announcementBanner.SetActive(false);

        rescueWarning = CreateText("Rescue Warning", canvasObject.transform, Vector2.zero, new Vector2(570, 60), 28f);
        rescueWarning.color = CaptureRed;
        rescueWarning.gameObject.SetActive(false);
        speedUpEffect = CreateText("Speed Up Effect", canvasObject.transform, Vector2.zero, new Vector2(540, 86), 48f);
        speedUpEffect.color = CaptureRed;
        speedUpEffect.gameObject.SetActive(false);
        hud.transform.SetAsLastSibling();

        RectTransform overlayRect = CreateRect(
            "Overlay",
            canvasObject.transform,
            Vector2.zero,
            Vector2.zero
        );

        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = overlayRect.offsetMax = Vector2.zero;

        overlay = overlayRect.gameObject;
        overlay.AddComponent<Image>().color = new Color(0, 0, 0, 0.55f);

        RectTransform cardRect = CreateRect(
            "Round Result",
            overlayRect,
            Vector2.zero,
            new Vector2(620, 490)
        );

        Image cardBg = cardRect.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(cardBg, 10);

        title = CreateText("Title", cardRect, new Vector2(0, 185), new Vector2(570, 54), 40);
        scoreText = CreateText("Score", cardRect, new Vector2(0, 130), new Vector2(570, 34), 24);
        details = CreateText("Details", cardRect, new Vector2(0, 72), new Vector2(570, 78), 17);

        Button playAgain = CreateButton(
            "Play Again",
            cardRect,
            -74,
            360,
            46,
            controller.Play,
            out playLabel
        );
        OfficeUITheme.StyleWhiteResultButton(playAgain, playLabel);

        Button playerSelect = CreateButton(
            "Player Select",
            cardRect,
            -130,
            360,
            46,
            controller.ShowMenu,
            out TMP_Text playerSelectLabel
        );
        OfficeUITheme.StyleWhiteResultButton(playerSelect, playerSelectLabel);

        Button nextGame = CreateButton(
            "Next Game", cardRect, -10, 360, 50, controller.LoadNextGame, out _
        );
        nextGameButton = nextGame.image.rectTransform;
        nextGameButton.gameObject.SetActive(false);

        status = CreateText("Status", cardRect, new Vector2(0, -198), new Vector2(570, 70), 16);
        status.overflowMode = TextOverflowModes.Ellipsis;

        BuildPauseMenu(controller);
        return true;
    }

    private void BuildPauseMenu(GameController controller)
    {
        RectTransform root = CreateRect("Pause Menu", canvasObject.transform, Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        pauseOverlay = root.gameObject;
        pauseOverlay.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

        RectTransform card = CreateRect("Pause Card", root, Vector2.zero, new Vector2(420f, 330f));
        OfficeUITheme.StylePanel(card.gameObject.AddComponent<Image>(), 6);
        TMP_Text heading = CreateText("Title", card, new Vector2(0f, 107f), new Vector2(380f, 64f), 54f);
        heading.text = "Paused";

        pauseNextGame = CreateButton("Next Game", card, 33f, 360f, 50f, controller.LoadNextGame, out _);
        Button playerSelect = CreateButton("Player Select", card, -31f, 360f, 46f, controller.ShowMenu, out TMP_Text playerLabel);
        Button mainMenu = CreateButton("Main Menu", card, -87f, 360f, 46f, controller.ShowMainMenu, out TMP_Text mainLabel);
        OfficeUITheme.StyleWhiteResultButton(playerSelect, playerLabel);
        OfficeUITheme.StyleWhiteResultButton(mainMenu, mainLabel);
        pauseNextGame.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = playerSelect };
        playerSelect.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = pauseNextGame, selectOnDown = mainMenu };
        mainMenu.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = playerSelect };
        pauseOverlay.SetActive(false);
    }

    public void ShowPauseMenu(bool visible)
    {
        pauseOverlay.SetActive(visible);
        if (visible)
            pauseNextGame.Select();
        else
            EventSystem.current?.SetSelectedGameObject(null);
    }

    private void BuildHud()
    {
        RectTransform root = CreateRect("HUD", canvasObject.transform, Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        hud = root.gameObject;

        roundStats = CreateRect("Round Stats", root, new Vector2(16f, -16f), new Vector2(0f, 112f));
        roundStats.anchorMin = roundStats.anchorMax = roundStats.pivot = new Vector2(0f, 1f);
        Image background = roundStats.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(background, 3);
        background.raycastTarget = false;

        roundLabel = AddStatLabel("Round", -30f, 39f);
        hudScore = AddStatLabel("Score", -66f, 18f);
        patrolLabel = AddStatLabel("Patrol Style", -92f, 18f);
        patrolLabel.richText = true;

        timerLabel = CreateText("Timer", root, new Vector2(0f, -27f), new Vector2(150f, 44f), 34f);
        timerLabel.rectTransform.anchorMin = timerLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);

        const float cubeSize = 20f;
        const float cubeSpacing = 28f;
        for (int i = 0; i < captureMarks.Length; i++)
        {
            float x = (i - (captureMarks.Length - 1) * 0.5f) * cubeSpacing;
            RectTransform cube = CreateRect($"Capture {i + 1}", root, new Vector2(x, -61f), Vector2.one * cubeSize);
            cube.anchorMin = cube.anchorMax = new Vector2(0.5f, 1f);
            Image face = cube.gameObject.AddComponent<Image>();
            face.color = new Color32(106, 106, 106, 255);
            face.raycastTarget = false;
            captureMarks[i] = CreateCaptureX(cube, 17f);
            captureMarks[i].gameObject.SetActive(false);
        }

        captureEffect = CreateCaptureX(root, 148f);
        captureEffect.gameObject.SetActive(false);
    }

    private TMP_Text AddStatLabel(string name, float y, float fontSize)
    {
        Vector2 size = new Vector2(-2f * StatPadding, Mathf.Max(25f, fontSize + 10f));
        TMP_Text label = CreateText(name, roundStats, new Vector2(StatPadding, y), size, fontSize);
        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0f, 0.5f);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return label;
    }

    private static RectTransform CreateCaptureX(RectTransform parent, float size)
    {
        RectTransform mark = CreateRect("Red X", parent, Vector2.zero, Vector2.one * size);
        Vector2 strokeSize = new Vector2(size * 1.15f, size * 0.16f);
        for (int i = 0; i < 2; i++)
        {
            RectTransform stroke = CreateRect("Stroke", mark, Vector2.zero, strokeSize);
            stroke.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
            Image image = stroke.gameObject.AddComponent<Image>();
            image.color = CaptureRed;
            image.raycastTarget = false;
        }
        return mark;
    }

    public void ShowCapture(int totalCaptures)
    {
        capturesQueued = Mathf.Clamp(totalCaptures, capturesQueued, captureMarks.Length);
        if (capturesShown < capturesQueued && captureAnimation == null)
            captureAnimation = StartCoroutine(AnimateCaptures());
    }

    private IEnumerator AnimateCaptures()
    {
        while (capturesShown < capturesQueued)
        {
            RectTransform target = captureMarks[capturesShown];
            float targetScale = target.rect.width / captureEffect.rect.width;
            yield return AnimateImpact(captureEffect, target, targetScale);

            target.gameObject.SetActive(true);
            captureEffect.gameObject.SetActive(false);
            capturesShown++;
        }

        if (awaitingCaptureResult)
        {
            yield return new WaitForSecondsRealtime(0.18f);
            awaitingCaptureResult = false;
            RevealResultOverlay();
        }
        captureAnimation = null;
    }

    private IEnumerator AnimateImpact(RectTransform effect, RectTransform target, float targetScale, bool waitForCaptures = false)
    {
        const float growSeconds = 0.5f;
        const float accelerateSeconds = 1f;
        const float settleSeconds = 0.4f;
        const float flightSeconds = 0.38f;
        Transform parent = effect.parent;
        float elapsed = 0f;
        float phase = 0f;
        float totalSeconds = accelerateSeconds + settleSeconds + flightSeconds;
        while (elapsed < totalSeconds)
        {
            if (pauseOverlay.activeSelf)
            {
                yield return null;
                continue;
            }

            bool visible = !waitForCaptures || captureAnimation == null;
            effect.gameObject.SetActive(visible);
            if (visible)
            {
                if (elapsed < accelerateSeconds + settleSeconds)
                {
                    float settling = Mathf.Clamp01((elapsed - accelerateSeconds) / settleSeconds);
                    const float startFrequency = 4.5f;
                    const float peakFrequency = 14f;
                    float frequency = elapsed < accelerateSeconds
                        ? startFrequency * Mathf.Pow(peakFrequency / startFrequency, elapsed / accelerateSeconds)
                        : Mathf.Lerp(peakFrequency, 1.5f, settling);
                    phase += 2f * Mathf.PI * frequency * Time.unscaledDeltaTime;
                    float amplitude = Mathf.SmoothStep(3f, 16f, elapsed / growSeconds) * (1f - settling);
                    effect.localRotation = Quaternion.Euler(0f, 0f, amplitude * Mathf.Sin(phase));
                    effect.localScale = Vector3.one * Mathf.SmoothStep(0.15f, 1f, elapsed / growSeconds);
                    effect.anchoredPosition = Vector2.zero;
                }
                else
                {
                    float progress = Mathf.SmoothStep(0f, 1f, (elapsed - accelerateSeconds - settleSeconds) / flightSeconds);
                    Vector2 destination = parent.InverseTransformPoint(target.position);
                    effect.anchoredPosition = Vector2.Lerp(Vector2.zero, destination, progress);
                    effect.localScale = Vector3.one * Mathf.Lerp(1f, targetScale, progress);
                    effect.localRotation = Quaternion.identity;
                }
                elapsed += Time.unscaledDeltaTime;
            }
            yield return null;
        }
    }

    private void AddNameplate(Behaviour actor, string caption, Color characterColor, float width)
    {
        if (actor == null)
            return;

        Vector2 size = new Vector2(width, 20f);
        RectTransform badge = CreateRect(caption + " Badge", nameplateLayer, Vector2.zero, size);
        badge.pivot = new Vector2(0.5f, 1f);
        Image background = badge.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(background, 0);
        background.raycastTarget = false;
        if (actor is PlayerMovement)
        {
            background.color = characterColor;
        }
        else
        {
            RectTransform accent = CreateRect("Character Color", badge, Vector2.zero, new Vector2(width - 12f, 2f));
            accent.anchorMin = accent.anchorMax = new Vector2(0.5f, 0f);
            Image stripe = accent.gameObject.AddComponent<Image>();
            stripe.color = characterColor;
            stripe.raycastTarget = false;
        }

        TMP_Text label = CreateText("Name", badge, Vector2.zero, size, 14f);
        label.text = caption;

        Renderer model = actor.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (model == null)
            model = actor.GetComponent<Renderer>();
        nameplates.Add(new Nameplate { actor = actor, model = model, badge = badge });
    }

    private void LateUpdate()
    {
        bool playingVisible = nameplateLayer != null && nameplateLayer.gameObject.activeInHierarchy;
        captiveOutline.Show(playingVisible && bossActor != null ? bossActor.Captive : null);
        if (!playingVisible)
            return;

        Camera view = Camera.main;
        bool viewChanged = HasLabelViewChanged(view);
        if (niceSave.gameObject.activeSelf)
            UpdateNiceSave(view);
        foreach (Nameplate label in nameplates)
            UpdateNameplate(label, view, viewChanged);

        if (rescueWarning.gameObject.activeSelf)
        {
            var parent = (RectTransform)rescueWarning.transform.parent;
            if (view != null && bossScreenTop.z >= view.nearClipPlane && bossScreenTop.z <= view.farClipPlane &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, bossScreenTop, null, out Vector2 local))
            {
                rescueWarning.rectTransform.anchoredPosition = local + Vector2.up * 30f;
                rescueWarning.alpha = 1f;
            }
            else
                rescueWarning.alpha = 0f;
        }
    }

    private bool HasLabelViewChanged(Camera view)
    {
        if (view == null)
            return true;

        Matrix4x4 viewProjection = view.projectionMatrix * view.worldToCameraMatrix;
        Matrix4x4 labelTransform = nameplateLayer.worldToLocalMatrix;
        Rect viewport = view.pixelRect;
        Vector2 clipPlanes = new Vector2(view.nearClipPlane, view.farClipPlane);
        if (lastViewProjection.Equals(viewProjection) && lastLabelTransform.Equals(labelTransform) &&
            lastViewport.Equals(viewport) && lastClipPlanes.Equals(clipPlanes))
            return false;

        lastViewProjection = viewProjection;
        lastLabelTransform = labelTransform;
        lastViewport = viewport;
        lastClipPlanes = clipPlanes;
        return true;
    }

    private void UpdateNameplate(Nameplate label, Camera view, bool viewChanged)
    {
        bool visible = view != null && label.actor != null &&
            (label.followWhileDisabled ? label.actor.gameObject.activeInHierarchy : label.actor.isActiveAndEnabled) &&
            (label.model == null || (label.model.enabled && label.model.gameObject.activeInHierarchy));
        if (visible)
        {
            Bounds bounds = label.model != null ? label.model.bounds :
                new Bounds(label.actor.transform.position + label.relativeBounds.center, label.relativeBounds.size);
            if (!viewChanged && label.lastBounds.HasValue && label.lastBounds.Value.Equals(bounds))
                return;

            label.lastBounds = bounds;
            Vector3 bottom = ProjectBounds(view, bounds, out Vector3 top);
            if (label.actor == bossActor)
                bossScreenTop = top;
            visible = bottom.z >= lastClipPlanes.x && bottom.z <= lastClipPlanes.y && lastViewport.Contains(bottom);
            if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(nameplateLayer, bottom, null, out Vector2 local))
                label.badge.anchoredPosition = local + Vector2.down * 3f;
        }
        else
        {
            label.lastBounds = null;
            if (label.actor == bossActor)
                bossScreenTop = default;
        }

        if (label.badge.gameObject.activeSelf != visible)
            label.badge.gameObject.SetActive(visible);
    }

    public void ShowNiceSave(Vector3 worldPosition)
    {
        niceSaveOrigin = worldPosition;
        bool onLeft = Random.value < 0.5f;
        niceSaveOffset = onLeft ? new Vector2(-100f, 54f) : new Vector2(110f, 0f);
        niceSave.rectTransform.localRotation = Quaternion.Euler(0f, 0f, onLeft ? 15f : -15f);
        niceSaveStarted = Time.time;
        niceSave.gameObject.SetActive(true);
    }

    private void UpdateNiceSave(Camera view)
    {
        const float pop = 0.22f, hold = 0.55f, fade = 0.4f;
        float elapsed = Time.time - niceSaveStarted;
        if (view == null || elapsed >= pop + hold + fade)
        {
            niceSave.gameObject.SetActive(false);
            return;
        }

        Vector3 screen = view.WorldToScreenPoint(niceSaveOrigin);
        if (screen.z < view.nearClipPlane ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(nameplateLayer, screen, null, out Vector2 origin))
        {
            niceSave.alpha = 0f;
            return;
        }

        float popProgress = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / pop), 3f);
        niceSave.rectTransform.anchoredPosition = origin + niceSaveOffset * popProgress;
        niceSave.fontSize = Mathf.Lerp(16f, 38f, popProgress);
        niceSave.alpha = 1f - Mathf.Clamp01((elapsed - pop - hold) / fade);
    }

    internal TMP_Text CreateObstacleCounter(BreakableObstacle obstacle, Bounds relativeBounds)
    {
        TMP_Text counter = CreateText("Obstacle Hits", nameplateLayer, Vector2.zero, new Vector2(64f, 24f), 18f);
        counter.rectTransform.pivot = new Vector2(0.5f, 1f);
        nameplates.Add(new Nameplate
        {
            actor = obstacle,
            badge = counter.rectTransform,
            relativeBounds = relativeBounds,
            followWhileDisabled = true
        });
        return counter;
    }

    internal void RemoveObstacleCounter(TMP_Text counter)
    {
        for (int i = nameplates.Count - 1; i >= 0; i--)
        {
            if (nameplates[i].badge != counter.rectTransform)
                continue;
            nameplates.RemoveAt(i);
            break;
        }
        counter.gameObject.SetActive(false);
        Destroy(counter.gameObject);
    }

    // Both label positions use the same eight projected corners.
    private static Vector3 ProjectBounds(Camera view, Bounds bounds, out Vector3 top)
    {
        Vector3 bottom = top = view.WorldToScreenPoint(bounds.center);
        float near = view.nearClipPlane;
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x,
                                         (i & 2) == 0 ? min.y : max.y,
                                         (i & 4) == 0 ? min.z : max.z);
            Vector3 projected = view.WorldToScreenPoint(corner);
            if (projected.z >= near)
            {
                bottom.y = Mathf.Min(bottom.y, projected.y);
                top.y = Mathf.Max(top.y, projected.y);
            }
        }
        return bottom;
    }

    private void Update()
    {
        if (announcementBanner == null || !announcementBanner.activeSelf || announcementTimer <= 0f)
            return;

        announcementTimer -= Time.deltaTime;

        if (announcementTimer <= 0f)
        {
            HideAnnouncement();
        }
    }

    public void ShowSpeedUp(string message, float duration)
    {
        HideAnnouncement();
        speedUpEffect.text = message;
        speedUpAnimation = StartCoroutine(AnimateSpeedUp(message, duration));
    }

    private IEnumerator AnimateSpeedUp(string message, float duration)
    {
        RectTransform effect = speedUpEffect.rectTransform;
        float started = Time.time;
        yield return AnimateImpact(effect, announcementText.rectTransform,
            announcementText.fontSize / speedUpEffect.fontSize, waitForCaptures: true);
        speedUpEffect.gameObject.SetActive(false);
        speedUpAnimation = null;
        ShowAnnouncement(message, SpeedUpBannerColor, Mathf.Max(0.45f, duration - (Time.time - started)));
    }

    private void StopSpeedUp()
    {
        if (speedUpAnimation == null)
            return;
        StopCoroutine(speedUpAnimation);
        speedUpAnimation = null;
        speedUpEffect.gameObject.SetActive(false);
    }

    // Displays a banner at the top of the screen; durationSeconds <= 0 keeps it visible until hidden.
    public void ShowAnnouncement(string message, Color backgroundColor, float durationSeconds = 2.5f)
    {
        if (announcementBanner == null)
            return;

        StopSpeedUp();
        announcementText.text = message;
        announcementBg.color = backgroundColor;
        announcementTimer = durationSeconds;
        announcementBanner.SetActive(true);
    }

    public void HideAnnouncement()
    {
        if (announcementBanner == null)
            return;

        StopSpeedUp();
        announcementTimer = 0f;
        announcementBanner.SetActive(false);
    }

    // Negative elapsed times mean that the corresponding effect is inactive.
    public void SetRescueEffects(float warningSeconds, float shakeSeconds)
    {
        bool showWarning = warningSeconds >= 0f;
        if (rescueWarning != null)
        {
            if (rescueWarning.gameObject.activeSelf != showWarning)
                rescueWarning.gameObject.SetActive(showWarning);
            if (showWarning)
            {
                rescueWarning.text = shakeSeconds >= 0f ? "Save your buddy NOWW!!!" : "Save your buddy!";
            }
        }

        if (shakeSeconds < 0f)
        {
            if (shakingCamera != null)
            {
                shakingCamera.position = cameraRestPosition;
                shakingCamera = null;
            }
            return;
        }

        if (shakingCamera == null)
        {
            Camera view = Camera.main;
            if (view == null)
                return;
            shakingCamera = view.transform;
            cameraRestPosition = shakingCamera.position;
        }
        float offset = 0.055f * Mathf.Sin(shakeSeconds * 3f * 2f * Mathf.PI);
        shakingCamera.position = cameraRestPosition + shakingCamera.right * offset;
    }

    public void ShowInstructions(System.Action startMatch)
    {
        overlay.SetActive(false);
        hud.SetActive(false);
        RectTransform screen = CreateRect("Minigame Instructions", canvasObject.transform, Vector2.zero, Vector2.zero);
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
        screen.gameObject.AddComponent<MinigameInstructions>().Show(screen, startMatch);
    }

    // Hides the menu so only the gameplay HUD remains.
    public void ShowPlaying()
    {
        if (captureAnimation != null)
            StopCoroutine(captureAnimation);
        captureAnimation = null;
        awaitingCaptureResult = false;
        capturesQueued = capturesShown = 0;
        captureEffect.gameObject.SetActive(false);
        foreach (RectTransform mark in captureMarks)
            mark.gameObject.SetActive(false);

        overlay.SetActive(false);
        hud.SetActive(true);
        nameplateLayer.gameObject.SetActive(true);

        EventSystem.current.SetSelectedGameObject(null);
    }

    // Displays the round result while leaving the frozen scene visible behind it.
    public void ShowResult(
        string lossReason,
        int score,
        int highScore)
    {
        string stats = $"High score: {highScore}";
        details.richText = true;
        bool won = lossReason == null;
        awaitingCaptureResult = captureAnimation != null;
        ShowOverlay(
            won ? "You Win!" : "Game Over",
            won ? $"Score: {score}" : lossReason,
            won ? stats : $"<size={scoreText.fontSize}>Score: {score}</size>\n{stats}",
            "Play Again",
            revealImmediately: !awaitingCaptureResult
        );

        nextGameButton.gameObject.SetActive(true);
    }

    private void ShowOverlay(
        string heading,
        string score,
        string description,
        string button,
        bool revealImmediately = true)
    {
        HideAnnouncement();
        SetRescueEffects(-1f, -1f);
        niceSave.gameObject.SetActive(false);

        title.text = heading;
        scoreText.text = score;
        details.text = description;
        playLabel.text = button;
        status.text = "";

        if (revealImmediately)
            RevealResultOverlay();
    }

    private void RevealResultOverlay()
    {
        overlay.SetActive(true);
        hud.SetActive(false);
        nameplateLayer.gameObject.SetActive(false);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        EventSystem.current.SetSelectedGameObject(null);
    }

    public void ShowStartError(string message)
    {
        details.richText = false;
        ShowOverlay("Couldn’t start the round", "", message, "Try Again");
        nextGameButton.gameObject.SetActive(false);
    }

    public void SetStatus(string message)
    {
        status.text = message;
    }

    public void UpdateHud(
        string roundName,
        double timeLeft,
        int score,
        PatrolStyle patrolStyle)
    {
        bool roundChanged = roundLabel.text != roundName;
        bool scoreChanged = displayedScore != score;
        bool patrolChanged = displayedPatrolStyle != patrolStyle;
        if (roundChanged)
            roundLabel.text = roundName;
        if (scoreChanged)
        {
            hudScore.text = $"Score: {score}";
            displayedScore = score;
        }
        if (patrolChanged)
        {
            patrolLabel.text = $"Patrol Style: <color=#FFDC40>{patrolStyle}</color>";
            displayedPatrolStyle = patrolStyle;
        }
        if (roundChanged || scoreChanged || patrolChanged)
        {
            float textWidth = Mathf.Max(roundLabel.preferredWidth, Mathf.Max(hudScore.preferredWidth, patrolLabel.preferredWidth));
            float width = Mathf.Ceil(textWidth) + 2f * StatPadding;
            if (roundStats.sizeDelta.x != width)
                roundStats.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        double roundedTime = System.Math.Round(timeLeft, 1, System.MidpointRounding.AwayFromZero);
        if (displayedTime != roundedTime)
        {
            displayedTime = roundedTime;
            timerLabel.text = roundedTime.ToString("0.0");
        }
    }

    private static void EnsureEventSystem()
    {
        EventSystem system = EventSystem.current;

        if (system == null)
        {
            system = new GameObject(
                "EventSystem",
                typeof(EventSystem)
            ).GetComponent<EventSystem>();
        }

        StandaloneInputModule oldModule =
            system.GetComponent<StandaloneInputModule>();

        if (oldModule != null)
        {
            oldModule.enabled = false;
        }

        InputSystemUIInputModule module =
            system.GetComponent<InputSystemUIInputModule>();

        if (module == null)
        {
            module =
                system.gameObject.AddComponent<InputSystemUIInputModule>();
        }

        module.enabled = true;
    }

    protected override void OnDestroy()
    {
        captiveOutline.Dispose();
        if (canvasObject != null)
            Destroy(canvasObject);
        base.OnDestroy();
    }

    private void OnDisable() => captiveOutline.Show(null);
}
