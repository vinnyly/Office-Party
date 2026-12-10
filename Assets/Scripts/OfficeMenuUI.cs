using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public abstract class OfficeMenuUI : MonoBehaviour
{
    protected static readonly Color[] PlayerColors =
    {
        new Color(0.18f, 0.53f, 0.87f, 1f), // Player 1: Blue
        new Color(0.88f, 0.32f, 0.32f, 1f), // Player 2: Coral Red
        new Color(0.15f, 0.68f, 0.38f, 1f), // Player 3: Emerald Green
        new Color(0.85f, 0.54f, 0.10f, 1f)  // Player 4: Warm Amber
    };

    protected Sprite roundedSquareSprite;
    private Sprite pickerTileMask;
    protected readonly List<Object> generatedAssets = new List<Object>();

    private static readonly Color SpeedUpBannerColor = new Color(0.84f, 0.24f, 0.16f, 0.96f);
    private const float BossNoticeDuration = 0.7f;
    private GameObject announcementBanner;
    private Image announcementAccent;
    private TMP_Text announcementText;
    private TMP_Text speedUpEffect;
    private Coroutine announcementExpiry;
    private Coroutine speedUpAnimation;
    private System.Func<bool> announcementsPaused;
    private AudioSource speedUpWarningAudio;
    private TMP_Text bossNotice;
    private Vector3 bossNoticePosition;
    private float bossNoticeStarted;

    protected bool BossNoticeVisible => bossNotice != null && bossNotice.gameObject.activeSelf;

    protected static RectTransform CreateRect(
        string name,
        Transform parent,
        Vector2 position,
        Vector2 size)
    {
        RectTransform rect = new GameObject(
            name,
            typeof(RectTransform)
        ).GetComponent<RectTransform>();

        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        return rect;
    }

    protected static TMP_Text CreateText(
        string name,
        Transform parent,
        Vector2 position,
        Vector2 size,
        float fontSize)
    {
        TextMeshProUGUI text = CreateRect(
            name,
            parent,
            position,
            size
        ).gameObject.AddComponent<TextMeshProUGUI>();

        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.richText = false;
        OfficeUITheme.StyleText(text, isTitle: name == "Title");

        return text;
    }

    protected TMP_Text CreateSkipPrompt(Transform parent, out Material glow)
    {
        TMP_Text label = CreateText("Skip Prompt", parent, new Vector2(-24f, 18f), new Vector2(200f, 40f), 24f);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(1f, 0f);
        label.rectTransform.anchoredPosition = new Vector2(-24f, 18f);
        label.text = "Click to skip";
        label.alignment = TextAlignmentOptions.BottomRight;
        glow = new Material(label.fontSharedMaterial);
        generatedAssets.Add(glow);
        glow.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        glow.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        glow.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
        glow.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.5f);
        glow.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.75f);
        label.fontSharedMaterial = glow;
        return label;
    }

    protected static void PulseSkipPrompt(Material glow)
    {
        const float period = 1.7f;
        float pulse = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * (2f * Mathf.PI / period));
        Color color = OfficeUITheme.Amber;
        color.a = Mathf.Lerp(0.18f, 0.9f, pulse);
        glow.SetColor(ShaderUtilities.ID_UnderlayColor, color);
    }

    protected static bool SkipPressed()
    {
        Mouse mouse = Mouse.current;
        return mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame ||
            mouse.middleButton.wasPressedThisFrame || mouse.backButton.wasPressedThisFrame || mouse.forwardButton.wasPressedThisFrame);
    }

    protected static RectTransform CreateGuideTooltip(Transform parent, string message, Vector2 size)
    {
        RectTransform card = CreateRect("Guide Tooltip", parent, Vector2.zero, size);
        Image background = card.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(background, 3);
        background.raycastTarget = false;
        TMP_Text label = CreateText("Guide Text", card, Vector2.zero, size - new Vector2(24f, 8f), 23f);
        label.text = message;
        return card;
    }

    protected void BuildBossNotice(RectTransform layer)
    {
        bossNotice = CreateText("Boss Notice", layer, Vector2.zero, new Vector2(52f, 66f), 48f);
        bossNotice.text = "!";
        bossNotice.color = new Color32(255, 22, 44, 255);
        bossNotice.fontStyle = FontStyles.Bold;
        HideBossNotice();
    }

    protected void ShowBossNotice(Vector3 position)
    {
        bossNoticePosition = position;
        bossNoticeStarted = Time.time;
        bossNotice.gameObject.SetActive(true);
    }

    protected void HideBossNotice() => bossNotice.gameObject.SetActive(false);

    protected void UpdateBossNotice(Camera view, Vector3? position)
    {
        float elapsed = Time.time - bossNoticeStarted;
        if (elapsed >= BossNoticeDuration)
        {
            HideBossNotice();
            return;
        }

        // Paper Toss's boss can duck out of view before the notice has finished.
        bossNoticePosition = position ?? bossNoticePosition;
        Vector3 screen = view != null ? view.WorldToScreenPoint(bossNoticePosition) : default;
        var layer = (RectTransform)bossNotice.transform.parent;
        if (view == null || screen.z < view.nearClipPlane || screen.z > view.farClipPlane ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out Vector2 local))
        {
            bossNotice.alpha = 0f;
            return;
        }

        bossNotice.alpha = 1f;
        bossNotice.rectTransform.anchoredPosition = local + Vector2.up * 16f;
        bossNotice.rectTransform.localScale = Vector3.one * Mathf.SmoothStep(1.35f, 1f, elapsed / 0.15f);
    }

    protected void BuildAnnouncements(Transform parent, System.Func<bool> isPaused)
    {
        announcementsPaused = isPaused;
        RectTransform banner = CreateRect("Announcement Banner", parent, new Vector2(0f, -106f), new Vector2(560f, 52f));
        banner.anchorMin = banner.anchorMax = new Vector2(0.5f, 1f);
        announcementBanner = banner.gameObject;

        Image panel = announcementBanner.AddComponent<Image>();
        OfficeUITheme.StylePanel(panel, 2);
        panel.raycastTarget = false;
        RectTransform accent = CreateRect("Announcement Accent", banner, new Vector2(8f, 0f), new Vector2(4f, 28f));
        accent.anchorMin = accent.anchorMax = new Vector2(0f, 0.5f);
        announcementAccent = accent.gameObject.AddComponent<Image>();
        announcementAccent.raycastTarget = false;
        announcementText = CreateText("Announcement Text", banner, Vector2.zero, new Vector2(530f, 46f), 26f);
        announcementBanner.SetActive(false);

        speedUpEffect = CreateText("Speed Up Effect", parent, Vector2.zero, new Vector2(880f, 86f), 48f);
        speedUpEffect.color = new Color32(255, 22, 44, 255);
        speedUpEffect.textWrappingMode = TextWrappingModes.NoWrap;
        speedUpEffect.gameObject.SetActive(false);
    }

    protected void ShowSpeedUp(string message, float duration, System.Func<bool> isBlocked = null, bool playWarning = false)
    {
        HideAnnouncement();
        speedUpEffect.text = message;
        speedUpAnimation = StartCoroutine(AnimateSpeedUp(message, duration, isBlocked, playWarning ? PlaySpeedUpWarning : null));
    }

    private void PlaySpeedUpWarning()
    {
        if (speedUpWarningAudio == null)
        {
            speedUpWarningAudio = gameObject.AddComponent<AudioSource>();
            speedUpWarningAudio.playOnAwake = false;
        }
        OfficeSounds.PlaySpeedUpWarning(speedUpWarningAudio);
    }

    private IEnumerator AnimateSpeedUp(string message, float duration, System.Func<bool> isBlocked, System.Action onShown)
    {
        float started = Time.time;
        yield return AnimateImpact(speedUpEffect.rectTransform, announcementText.rectTransform,
            announcementText.fontSize / speedUpEffect.fontSize, isBlocked, onShown);
        speedUpEffect.gameObject.SetActive(false);
        speedUpAnimation = null;
        ShowAnnouncement(message, SpeedUpBannerColor, Mathf.Max(0.45f, duration - (Time.time - started)));
    }

    // A nonpositive duration keeps the banner visible until it is hidden explicitly.
    public void ShowAnnouncement(string message, Color accentColor, float durationSeconds = 2.5f)
    {
        if (announcementBanner == null)
            return;

        HideAnnouncement();
        announcementText.text = message;
        announcementAccent.color = accentColor;
        announcementBanner.SetActive(true);
        if (durationSeconds > 0f)
            announcementExpiry = StartCoroutine(ExpireAnnouncement(durationSeconds));
    }

    private IEnumerator ExpireAnnouncement(float durationSeconds)
    {
        yield return new WaitForSeconds(durationSeconds);
        announcementExpiry = null;
        announcementBanner.SetActive(false);
    }

    public void HideAnnouncement()
    {
        if (announcementBanner == null)
            return;

        if (speedUpAnimation != null)
        {
            StopCoroutine(speedUpAnimation);
            speedUpAnimation = null;
            speedUpEffect.gameObject.SetActive(false);
        }

        if (announcementExpiry != null)
        {
            StopCoroutine(announcementExpiry);
            announcementExpiry = null;
        }

        announcementBanner.SetActive(false);
    }

    protected IEnumerator AnimateImpact(RectTransform effect, RectTransform target, float targetScale,
        System.Func<bool> isBlocked = null, System.Action onShown = null)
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
            if (announcementsPaused())
            {
                yield return null;
                continue;
            }

            bool visible = isBlocked?.Invoke() != true;
            effect.gameObject.SetActive(visible);
            if (visible)
            {
                onShown?.Invoke();
                onShown = null;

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

    protected static TMP_Text CreatePlayerScore(Transform hud, int number, float x, float scoreWidth = 42f)
    {
        RectTransform card = CreateRect($"Player {number} Score", hud,
            new Vector2(x, -14f), new Vector2(58f + scoreWidth, 46f));
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
        card.pivot = new Vector2(0.5f, 1f);
        float portraitX = 5f - scoreWidth * 0.5f;
        RawImage portrait = CreateRect("Character Portrait", card, new Vector2(portraitX, -3f),
            new Vector2(36f, 36f)).gameObject.AddComponent<RawImage>();
        portrait.texture = Resources.Load<Texture2D>($"PlayerPortraits/Player{number}");
        portrait.enabled = portrait.texture != null;
        portrait.raycastTarget = false;
        TMP_Text score = CreateText("Score", card, new Vector2(33f, 0f), new Vector2(scoreWidth, 36f), 25f);
        score.alignment = TextAlignmentOptions.MidlineLeft;
        score.enableAutoSizing = true;
        score.fontSizeMin = 12f;
        score.fontSizeMax = 25f;
        score.color = Color.Lerp(Color.white, PlayerColors[number - 1], 0.45f);
        return score;
    }

    protected Button CreateButton(
        string label,
        Transform parent,
        float y,
        float width,
        float height,
        UnityAction action,
        out TMP_Text text)
    {
        RectTransform rect = CreateRect(
            label,
            parent,
            new Vector2(0, y),
            new Vector2(width, height)
        );

        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = roundedSquareSprite;
        image.type = Image.Type.Sliced;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(action);

        text = CreateText(
            "Label",
            rect,
            Vector2.zero,
            new Vector2(width - 20, height - 4),
            22
        );

        text.text = label;
        OfficeUITheme.StyleButton(button);

        return button;
    }

    protected Button BuildSelectionPicker(RectTransform root, string title, int count, int index,
        System.Func<int, string> getName, UnityAction<int> playSelection,
        System.Func<int, Texture2D> getThumbnail, UnityAction returnToPlayers = null,
        UnityAction<int> selectionChanged = null)
    {
        const int tileSize = 413;
        const float artworkY = 17f;
        const float cardHeight = 624f;
        const float footerButtonHeight = 48f;
        const float footerBottomPadding = 24f;
        const float footerY = -cardHeight * 0.5f + footerBottomPadding + footerButtonHeight * 0.5f;
        root.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
        RectTransform card = CreateRect("Selection Card", root, Vector2.zero, new Vector2(752f, cardHeight));
        root.gameObject.AddComponent<PickerCardFit>().Bind(root, card);
        OfficeUITheme.StylePanel(card.gameObject.AddComponent<Image>(), 12);
        CreateText("Title", card, new Vector2(0f, 269f), new Vector2(700f, 64f), 48f).text = title;

        var textures = new Texture2D[count];
        for (int i = 0; i < count; i++)
            textures[i] = getThumbnail(i);

        RectTransform artwork = CreateRect("Artwork Carousel", card, new Vector2(0f, artworkY), Vector2.one * tileSize);
        if (pickerTileMask == null) pickerTileMask = CreateRoundedRectSprite(tileSize, 10f);
        RawImage front = CreatePickerTile(artwork, pickerTileMask);
        RawImage incoming = CreatePickerTile(artwork, pickerTileMask);
        RectTransform frontTile = (RectTransform)front.transform.parent;
        RectTransform incomingTile = (RectTransform)incoming.transform.parent;
        SetPickerTexture(front, textures[index]);
        incomingTile.gameObject.SetActive(false);
        TMP_Text name = CreateText("Selection Name", card, new Vector2(0f, -216f), new Vector2(700f, 40f), 24f);
        name.text = getName(index);

        var browseSteps = new Queue<int>();
        bool rotating = false;

        IEnumerator RotateTiles()
        {
            rotating = true;
            while (browseSteps.Count > 0 && root != null && root.gameObject.activeInHierarchy)
            {
                int direction = browseSteps.Dequeue();
                index = (index + direction + count) % count;
                name.text = getName(index);
                selectionChanged?.Invoke(index);
                SetPickerTexture(incoming, textures[index]);
                PosePickerTile(incomingTile, incoming, direction * 90f);
                incomingTile.gameObject.SetActive(true);

                const float duration = 0.32f;
                for (float elapsed = 0f; elapsed < duration;)
                {
                    yield return null;
                    if (root == null || !root.gameObject.activeInHierarchy) break;
                    elapsed += Time.unscaledDeltaTime;
                    float turn = Mathf.SmoothStep(0f, 90f, Mathf.Clamp01(elapsed / duration));
                    PosePickerTile(frontTile, front, -direction * turn);
                    PosePickerTile(incomingTile, incoming, direction * (90f - turn));
                }
                if (root == null) break;

                PosePickerTile(incomingTile, incoming, 0f);
                frontTile.gameObject.SetActive(false);
                (front, incoming) = (incoming, front);
                (frontTile, incomingTile) = (incomingTile, frontTile);
            }
            browseSteps.Clear();
            rotating = false;
        }

        void Browse(int direction)
        {
            browseSteps.Enqueue(direction);
            if (!rotating) StartCoroutine(RotateTiles());
        }

        Button previous = CreatePickerArrow(card, "Previous", new Vector2(-334f, artworkY), () => Browse(-1));
        Button next = CreatePickerArrow(card, "Next", new Vector2(334f, artworkY), () => Browse(1));
        Button play = CreateButton("Play", card, footerY, 220f, footerButtonHeight, () => playSelection(index), out _);
        Button back = null;
        if (returnToPlayers != null)
        {
            back = CreateButton("Player Select", card, footerY, 170f, footerButtonHeight, returnToPlayers, out TMP_Text backLabel);
            OfficeUITheme.StyleWhiteResultButton(back, backLabel);
            ((RectTransform)back.transform).anchoredPosition += Vector2.left * 263f;
            back.navigation = new Navigation
                { mode = Navigation.Mode.Explicit, selectOnRight = play, selectOnUp = previous };
        }
        if (count > 1)
        {
            play.navigation = new Navigation
                { mode = Navigation.Mode.Explicit, selectOnLeft = back != null ? back : previous, selectOnRight = next, selectOnUp = next };
            previous.navigation = new Navigation
                { mode = Navigation.Mode.Explicit, selectOnRight = next, selectOnDown = back != null ? back : play };
            next.navigation = new Navigation
                { mode = Navigation.Mode.Explicit, selectOnLeft = previous, selectOnDown = play };
        }
        else
        {
            previous.interactable = next.interactable = false;
        }
        selectionChanged?.Invoke(index);
        return play;
    }

    private static RawImage CreatePickerTile(RectTransform artwork, Sprite mask)
    {
        RectTransform tile = CreateRect("Artwork Tile", artwork, Vector2.zero, artwork.sizeDelta);
        Image roundedImage = tile.gameObject.AddComponent<Image>();
        roundedImage.sprite = mask;
        roundedImage.raycastTarget = false;
        tile.gameObject.AddComponent<Mask>().showMaskGraphic = false;

        RawImage thumbnail = CreateRect("Thumbnail", tile, Vector2.zero, tile.sizeDelta).gameObject.AddComponent<RawImage>();
        thumbnail.raycastTarget = false;
        return thumbnail;
    }

    private static void SetPickerTexture(RawImage thumbnail, Texture2D texture)
    {
        thumbnail.texture = texture;
        float aspect = texture != null ? (float)texture.width / texture.height : 1f;
        float width = Mathf.Min(1f, 1f / aspect);
        float height = Mathf.Min(1f, aspect);
        thumbnail.uvRect = new Rect((1f - width) * 0.5f, (1f - height) * 0.5f, width, height);
        thumbnail.color = texture != null ? Color.white : Color.gray;
    }

    private static void PosePickerTile(RectTransform tile, RawImage thumbnail, float angle)
    {
        // Both tiles turn around the same vertical axis, half a tile behind the front face.
        float radians = angle * Mathf.Deg2Rad;
        float radius = tile.rect.width * 0.5f;
        float depth = 1f - Mathf.Cos(radians);
        tile.anchoredPosition3D = new Vector3(radius * Mathf.Sin(radians), 0f, radius * depth);
        tile.localRotation = Quaternion.Euler(0f, -angle, 0f);
        Color faceColor = thumbnail.texture != null ? Color.white : Color.gray;
        thumbnail.color = Color.Lerp(faceColor, Color.black, depth * 0.45f);
    }

    private static Button CreatePickerArrow(RectTransform card, string name, Vector2 position, UnityAction browse)
    {
        RectTransform hitArea = CreateRect(name, card, position, new Vector2(58f, 72f));
        Image hitGraphic = hitArea.gameObject.AddComponent<Image>();
        hitGraphic.color = Color.clear;
        hitGraphic.canvasRenderer.cullTransparentMesh = false;

        RectTransform arrow = CreateRect("Arrow", hitArea, Vector2.zero, new Vector2(58f, 48f));
        if (position.x < 0f) arrow.localRotation = Quaternion.Euler(0f, 0f, 180f);
        DanceArrow icon = arrow.gameObject.AddComponent<DanceArrow>();
        icon.raycastTarget = false;
        Button button = hitArea.gameObject.AddComponent<Button>();
        button.targetGraphic = icon;
        button.onClick.AddListener(browse);
        OfficeUITheme.StyleButton(button);
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.82f, 0.82f, 0.82f);
        button.colors = colors;
        return button;
    }

    protected GameObject CreatePauseMenu(Transform parent, UnityAction nextGame, UnityAction gameSelect, UnityAction playerSelect,
        UnityAction mainMenu, UnityAction<string> loadGame, out Button next, string primaryLabel = "Next Game")
    {
        RectTransform root = CreateRect("Pause Menu", parent, Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
        MasterVolumeBar pauseVolume = CreateMasterVolumeBar(root, bottomRight: false);

        const float cardHeight = 442f;
        RectTransform pauseCard = CreateRect("Pause Card", root, Vector2.zero, new Vector2(420f, cardHeight));
        OfficeUITheme.StylePanel(pauseCard.gameObject.AddComponent<Image>(), 6);
        CreateText("Title", pauseCard, new Vector2(0f, cardHeight * 0.5f - 50f), new Vector2(380f, 64f), 54f).text = "Paused";
        next = CreateButton(primaryLabel, pauseCard, 100f, 360f, 50f, nextGame, out _);
        Button restart = AddPauseOption("Restart", pauseCard, 44f, () => loadGame(root.gameObject.scene.name));
        Button gameSelectButton = AddPauseOption("Game Select", pauseCard, -32f, gameSelect);
        Button select = AddPauseOption("Player Select", pauseCard, -88f, playerSelect);
        Button menu = AddPauseOption("Main Menu", pauseCard, -144f, mainMenu);
        SetVerticalNavigation(pauseVolume, next, restart, gameSelectButton, select, menu);
        pauseVolume.SetReturnTarget(next);
        root.gameObject.SetActive(false);
        return root.gameObject;
    }

    private Button AddPauseOption(string label, Transform parent, float y, UnityAction action)
    {
        Button button = CreateButton(label, parent, y, 360f, 46f, action, out TMP_Text text);
        OfficeUITheme.StyleWhiteResultButton(button, text);
        return button;
    }

    private static void SetVerticalNavigation(Selectable right, params Button[] buttons)
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnRight = right,
                selectOnUp = i > 0 ? buttons[i - 1] : null,
                selectOnDown = i + 1 < buttons.Length ? buttons[i + 1] : null
            };
        }
    }

    internal static MasterVolumeBar CreateMasterVolumeBar(Transform parent, bool bottomRight)
    {
        RectTransform root = CreateRect("Master Volume", parent, Vector2.zero, new Vector2(166f, 78f));
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, bottomRight ? 0f : 0.5f);
        root.anchoredPosition = bottomRight ? new Vector2(-20f, 14f) : new Vector2(-24f, 0f);
        CreateText("Label", root, new Vector2(0f, 27f), new Vector2(166f, 24f), 18f).text = "Master Volume";

        RectTransform barRect = CreateRect("Volume Bar", root, Vector2.zero, new Vector2(148f, 32f));
        MasterVolumeTrack track = barRect.gameObject.AddComponent<MasterVolumeTrack>();
        MasterVolumeBar bar = barRect.gameObject.AddComponent<MasterVolumeBar>();
        bar.transition = Selectable.Transition.None;

        RectTransform divider = CreateRect("Divider", barRect, Vector2.zero, new Vector2(8f, 29f));
        divider.localRotation = Quaternion.Euler(0f, 0f, 4f);
        divider.gameObject.AddComponent<MasterVolumeDivider>();
        Outline border = divider.gameObject.AddComponent<Outline>();
        border.effectColor = Color.black;
        border.effectDistance = new Vector2(2f, -2f);

        TMP_Text percent = CreateText("Percent", root, new Vector2(0f, -27f), new Vector2(58f, 22f), 16f);
        bar.Bind(track, divider, percent);
        return bar;
    }

    protected Sprite CreateRoundedRectSprite(int size, float radius, float strokeWidth = 0f)
        => CreateRoundedRectSprite(size, size, radius, strokeWidth);

    protected Sprite CreateRoundedRectSprite(int width, int height, float radius, float strokeWidth)
    {
        Sprite sprite = MakeRoundedRectSprite(width, height, radius, strokeWidth);
        generatedAssets.Add(sprite.texture);
        generatedAssets.Add(sprite);
        return sprite;
    }

    internal static Sprite MakeRoundedRectSprite(int size, float radius, float strokeWidth = 0f)
        => MakeRoundedRectSprite(size, size, radius, strokeWidth);

    private static Sprite MakeRoundedRectSprite(int width, int height, float radius, float strokeWidth)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float halfWidth = width * 0.5f;
        float halfHeight = height * 0.5f;
        Color[] pixels = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            float py = Mathf.Abs(y + 0.5f - halfHeight) - (halfHeight - radius);

            for (int x = 0; x < width; x++)
            {
                float px = Mathf.Abs(x + 0.5f - halfWidth) - (halfWidth - radius);
                float outside = Mathf.Sqrt(
                    Mathf.Max(px, 0f) * Mathf.Max(px, 0f) +
                    Mathf.Max(py, 0f) * Mathf.Max(py, 0f)
                );

                float inside = Mathf.Min(Mathf.Max(px, py), 0f);
                float signedDist = outside + inside - radius;
                float alpha = Mathf.Clamp01(0.5f - signedDist);
                if (strokeWidth > 0f)
                    alpha *= Mathf.Clamp01(0.5f + signedDist + strokeWidth);

                pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        float border = Mathf.Ceil(radius);
        Sprite sprite = Sprite.Create(
            tex,
            new Rect(0, 0, width, height),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(border, border, border, border)
        );

        return sprite;
    }

    protected virtual void OnDestroy()
    {
        foreach (Object asset in generatedAssets)
            Destroy(asset);
    }
}

internal sealed class PickerCardFit : MonoBehaviour
{
    private RectTransform viewport;
    private RectTransform card;

    internal void Bind(RectTransform viewport, RectTransform card)
    {
        this.viewport = viewport;
        this.card = card;
        OnRectTransformDimensionsChange();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (card == null) return;

        Vector2 available = viewport.rect.size - Vector2.one * 16f;
        Vector2 size = card.sizeDelta;
        float scale = Mathf.Clamp01(Mathf.Min(available.x / size.x, available.y / size.y));
        card.localScale = Vector3.one * scale;
    }
}
