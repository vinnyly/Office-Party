using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class IntroController : MonoBehaviour
{
    public enum TypingSoundStyle
    {
        RealisticKeyboard,
        HighPitchPip,
        SoftKeycapThock,
        RetroDialogueBlip,
        CrispTypewriter
    }

    [Header("UI & Gameplay References")]
    public GameObject introPanel;
    public Button continueButton;
    public PlayerThrower playerThrower;

    [Header("Behavior")]
    public bool pauseTimeDuringIntro = true;
    public bool useStoryModeIntro = true;

    [Header("Story Script")]
    [TextArea(2, 4)]
    public string[] storyLines =
    {
        "Good morning! Your shift just started... and nobody here actually wants to work today.",
        "Your goal is to reach <color=#F5A61F><b>30 points</b></color> by tossing crumpled paper into the trash bin (<color=#F5A61F><b>+5 pts</b></color> each, <color=#F5A61F><b>-3 pts</b></color> if the Boss spots a miss).",
        "P1 (Left): <color=#F5A61F><b>WASD + Mouse</b></color> (<color=#F5A61F><b>P</b></color> Grab, <color=#F5A61F><b>Space</b></color> Throw, <color=#F5A61F><b>Tab</b></color> Aim).  P2 (Right): <color=#F5A61F><b>RemoteGamepad</b></color> (<color=#F5A61F><b>L/R Stick</b></color>, <color=#F5A61F><b>X/L1</b></color> Grab, <color=#F5A61F><b>A/R1/RT</b></color> Throw).",
        "Watch out for the Boss! He escalates through <color=#F5A61F><b>3 phases</b></color> before <color=#F5A61F><b>Enraging</b></color>, and attacks in <color=#F5A61F><b>4 ways</b></color>: Stapler Toss, Surprise Audits, Angry Rush, and Yell Shockwave.",
        "Dodge red telegraphs for <color=#F5A61F><b>+2 pts</b></color>, stand still on orange Audits, and score <color=#F5A61F><b>2x bin points</b></color> while the Boss is winded. Good luck!"
    };

    [Header("Typewriter & Audio")]
    public float charactersPerSecond = 45f;
    public TypingSoundStyle typingSoundStyle = TypingSoundStyle.RealisticKeyboard;
    public float minTickInterval = 0.042f;
    public AudioClip customTypingClip;
    [Range(0f, 1f)] public float typingVolume = 0.65f;

    private static readonly Color BgDark = new Color(0.07f, 0.09f, 0.13f, 0.96f);
    private static readonly Color AccentGold = new Color(0.96f, 0.65f, 0.12f, 1f);
    private static readonly Color TextLight = new Color(0.94f, 0.96f, 0.98f, 1f);

    private bool uiBuilt;
    private TMP_Text storyBodyText;
    private TMP_Text progressBadgeText;
    private TMP_Text hintText;
    private TMP_Text continueButtonLabel;
    private AudioSource audioSource;
    private AudioClip[] activeTypingClips;

    private int currentLineIndex;
    private int totalVisibleChars;
    private float charRevealProgress;
    private int lastRevealedCount;
    private float nextTickAudioTime;
    private bool isTyping;
    private bool introActive;

    // ── Mode-Select UI ──────────────────────────────────────────────────────
    private bool modeSelected;          // true once player has picked a mode
    private GameObject modeSelectPanel; // the mode-select overlay

    private void Awake()
    {
        if (introPanel == null)
            introPanel = gameObject;

        SetupAudio();

        if (continueButton != null)
        {
            continueButton.onClick.RemoveAllListeners();
            OfficeSounds.AddButtonClick(continueButton);
            continueButton.onClick.AddListener(useStoryModeIntro ? OnAdvancePressed : StartGameplay);
        }

        if (useStoryModeIntro)
            BuildStoryModeUI();
    }

    private void Start()
    {
        if (BinScoreZone.SkipIntroOnReload)
        {
            // On Play Again we already know the mode — skip straight to game
            SplitScreenManager.EnsureInitialized();

            if (introPanel != null)
                introPanel.SetActive(false);

            SetAllPlayersEnabled(true);

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            introActive = false;
            modeSelected = true;
            return;
        }

        // Show mode-select FIRST; story intro follows after the player picks.
        ShowModeSelect();
    }

    private void Update()
    {
        if (!introActive || !useStoryModeIntro) return;

        if (isTyping)
        {
            charRevealProgress += Mathf.Max(5f, charactersPerSecond) * Time.unscaledDeltaTime;
            int targetVisible = Mathf.Min(totalVisibleChars, Mathf.FloorToInt(charRevealProgress));

            if (targetVisible > lastRevealedCount)
            {
                storyBodyText.maxVisibleCharacters = targetVisible;
                PlayTypingTickIfNeeded(lastRevealedCount, targetVisible);
                lastRevealedCount = targetVisible;
            }

            if (targetVisible >= totalVisibleChars)
                FinishCurrentLineTyping();
        }

        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        bool advancePressed = (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                              || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));

        if (advancePressed)
            OnAdvancePressed();
    }

    // ── Mode-Select ─────────────────────────────────────────────────────────

    private void ShowModeSelect()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;
        SetAllPlayersEnabled(false);

        if (pauseTimeDuringIntro)
            Time.timeScale = 0f;

        BuildModeSelectUI();

        if (modeSelectPanel != null)
            modeSelectPanel.SetActive(true);
    }

    private void OnModeChosen(GameModeManager.Mode mode)
    {
        GameModeManager.SetMode(mode);
        modeSelected = true;

        if (modeSelectPanel != null)
            modeSelectPanel.SetActive(false);

        // Initialise split-screen now that we know the mode
        if (mode == GameModeManager.Mode.MultiPlayer)
            SplitScreenManager.EnsureInitialized();

        // Apply win/lose thresholds to BinScoreZone NOW (Awake ran before mode was set)
        BinScoreZone zone = FindFirstObjectByType<BinScoreZone>();
        if (zone != null)
            zone.ApplyGameMode();

        // Update the story line that describes the win condition before showing it
        if (storyLines != null && storyLines.Length > 1)
        {
            int win  = GameModeManager.WinScore;
            int lose = Mathf.Abs(GameModeManager.LoseScore);
            storyLines[1] = mode == GameModeManager.Mode.MultiPlayer
                ? $"Your goal is to reach <color=#F5A61F><b>{win} points</b></color> together — toss paper into the bin (<color=#F5A61F><b>+5 pts</b></color> each, <color=#F5A61F><b>-3 pts</b></color> if the Boss spots a miss). Lose at <color=#F5A61F><b>-{lose} pts</b></color>."
                : $"Your goal is to reach <color=#F5A61F><b>{win} points</b></color> by tossing crumpled paper into the trash bin (<color=#F5A61F><b>+5 pts</b></color> each, <color=#F5A61F><b>-3 pts</b></color> if the Boss spots a miss).";
        }

        ShowIntro();
    }

    private void BuildModeSelectUI()
    {
        if (modeSelectPanel != null) return; // already built

        // Find the canvas to parent into
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        // Gather font from existing UI
        TMP_FontAsset sharedFont = null;
        TMP_Text existingTmp = FindFirstObjectByType<TMP_Text>();
        if (existingTmp != null) sharedFont = existingTmp.font;

        // Semi-transparent full-screen backdrop
        modeSelectPanel = new GameObject("ModeSelectPanel");
        modeSelectPanel.transform.SetParent(canvas.transform, false);
        modeSelectPanel.transform.SetAsLastSibling();

        RectTransform rootRect = modeSelectPanel.AddComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;
        modeSelectPanel.AddComponent<Image>().color = new Color(0.02f, 0.03f, 0.06f, 0.80f);

        // Centred card
        GameObject card = new GameObject("ModeCard");
        card.transform.SetParent(modeSelectPanel.transform, false);
        RectTransform cardRect = card.AddComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.25f, 0.22f);
        cardRect.anchorMax = new Vector2(0.75f, 0.78f);
        cardRect.offsetMin = Vector2.zero;
        cardRect.offsetMax = Vector2.zero;

        Color BgDark    = new Color(0.07f, 0.09f, 0.13f, 0.98f);
        Color AccentGold = new Color(0.96f, 0.65f, 0.12f, 1f);
        Color TextLight  = new Color(0.94f, 0.96f, 0.98f, 1f);

        card.AddComponent<Image>().color = BgDark;
        AddModeBorder(card.transform, AccentGold, 2f);

        // Gold top bar
        GameObject bar = new GameObject("TopBar");
        bar.transform.SetParent(card.transform, false);
        RectTransform barRect = bar.AddComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0f, 1f);
        barRect.anchorMax = new Vector2(1f, 1f);
        barRect.pivot     = new Vector2(0.5f, 1f);
        barRect.anchoredPosition = Vector2.zero;
        barRect.sizeDelta = new Vector2(0f, 7f);
        bar.AddComponent<Image>().color = AccentGold;

        // Headline
        CreateModeText(card.transform, "ModeTitle", "OFFICE PARTY",
            sharedFont, new Vector2(0.05f, 0.78f), new Vector2(0.95f, 0.95f),
            38f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);

        CreateModeText(card.transform, "ModeSubtitle", "Select a mode to begin your shift",
            sharedFont, new Vector2(0.05f, 0.63f), new Vector2(0.95f, 0.78f),
            22f, FontStyles.Normal, TextAlignmentOptions.Center, TextLight);

        // Single-Player button
        CreateModeButton(card.transform, "BtnSingle",
            new Vector2(0.08f, 0.33f), new Vector2(0.47f, 0.58f),
            "SINGLE PLAYER\n<size=70%>30 pts to win  •  -20 to lose</size>",
            sharedFont, AccentGold, BgDark,
            () => OnModeChosen(GameModeManager.Mode.SinglePlayer));

        // Multiplayer button
        CreateModeButton(card.transform, "BtnMulti",
            new Vector2(0.53f, 0.33f), new Vector2(0.92f, 0.58f),
            "2-PLAYER CO-OP\n<size=70%>60 pts to win  •  -40 to lose</size>",
            sharedFont, AccentGold, BgDark,
            () => OnModeChosen(GameModeManager.Mode.MultiPlayer));

        // Control legend
        CreateModeText(card.transform, "ModeLegend",
            "P1: WASD + Mouse  •  P2: Gamepad (Co-Op only)",
            sharedFont, new Vector2(0.05f, 0.12f), new Vector2(0.95f, 0.26f),
            16f, FontStyles.Italic, TextAlignmentOptions.Center,
            new Color(0.70f, 0.74f, 0.80f, 0.9f));
    }

    private void CreateModeButton(Transform parent, string objName,
        Vector2 anchorMin, Vector2 anchorMax,
        string label, TMP_FontAsset font,
        Color bgColor, Color textColor,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image img = go.AddComponent<Image>();
        img.color = bgColor;

        Button btn = go.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor      = bgColor;
        cb.highlightedColor = new Color(bgColor.r + 0.08f, bgColor.g + 0.08f, bgColor.b + 0.08f, 1f);
        cb.pressedColor     = new Color(0.80f, 0.50f, 0.06f, 1f);
        cb.selectedColor    = cb.highlightedColor;
        btn.colors = cb;
        OfficeSounds.AddButtonClick(btn);
        btn.onClick.AddListener(onClick);

        AddModeBorder(go.transform, new Color(0.96f, 0.65f, 0.12f, 1f), 2f);

        CreateModeText(go.transform, "Label", label, font,
            new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f),
            20f, FontStyles.Bold | FontStyles.UpperCase, TextAlignmentOptions.Center, textColor);
    }

    private TMP_Text CreateModeText(Transform parent, string name, string content,
        TMP_FontAsset font, Vector2 anchorMin, Vector2 anchorMax,
        float fontSize, FontStyles style, TextAlignmentOptions alignment, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text             = content;
        tmp.fontSize         = fontSize;
        tmp.fontStyle        = style;
        tmp.alignment        = alignment;
        tmp.color            = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.enableWordWrapping = true;
        return tmp;
    }

    private void AddModeBorder(Transform parent, Color color, float thickness)
    {
        CreateModeBorderEdge(parent, "BTop",   new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero, color);
        CreateModeBorderEdge(parent, "BBot",   Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness), color);
        CreateModeBorderEdge(parent, "BLeft",  Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f), color);
        CreateModeBorderEdge(parent, "BRight", new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero, color);
    }

    private void CreateModeBorderEdge(Transform parent, string name,
        Vector2 minA, Vector2 maxA, Vector2 offMin, Vector2 offMax, Color color)
    {
        GameObject e = new GameObject(name);
        e.transform.SetParent(parent, false);
        RectTransform rt = e.AddComponent<RectTransform>();
        rt.anchorMin = minA; rt.anchorMax = maxA;
        rt.offsetMin = offMin; rt.offsetMax = offMax;
        e.AddComponent<Image>().color = color;
    }

    // ── Story Intro ──────────────────────────────────────────────────────────

    public void ShowIntro()
    {
        introActive = true;

        if (introPanel != null)
        {
            introPanel.SetActive(true);
            introPanel.transform.SetAsLastSibling();
        }

        SetAllPlayersEnabled(false);

        if (pauseTimeDuringIntro)
            Time.timeScale = 0f;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (useStoryModeIntro && storyLines != null && storyLines.Length > 0)
            StartStoryLine(0);
    }

    public void StartGameplay()
    {
        introActive = false;
        isTyping = false;

        if (pauseTimeDuringIntro)
            Time.timeScale = 1f;

        if (introPanel != null)
            introPanel.SetActive(false);

        SetAllPlayersEnabled(true);

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void SetAllPlayersEnabled(bool enabledState)
    {
        PlayerThrower[] allPlayers = FindObjectsByType<PlayerThrower>(FindObjectsSortMode.None);
        for (int i = 0; i < allPlayers.Length; i++)
        {
            if (allPlayers[i] != null)
                allPlayers[i].enabled = enabledState;
        }

        if (playerThrower != null)
            playerThrower.enabled = enabledState;
    }

    private void OnAdvancePressed()
    {
        if (!introActive) return;

        if (isTyping)
        {
            FinishCurrentLineTyping();
            return;
        }

        if (storyLines != null && currentLineIndex < storyLines.Length - 1)
            StartStoryLine(currentLineIndex + 1);
        else
            StartGameplay();
    }

    private void StartStoryLine(int index)
    {
        currentLineIndex = Mathf.Clamp(index, 0, storyLines.Length - 1);

        if (progressBadgeText != null)
            progressBadgeText.text = $"SHIFT LOG  •  {currentLineIndex + 1} / {storyLines.Length}";

        storyBodyText.text = storyLines[currentLineIndex];
        storyBodyText.ForceMeshUpdate();
        totalVisibleChars = storyBodyText.textInfo.characterCount;

        storyBodyText.maxVisibleCharacters = 0;
        charRevealProgress = 0f;
        lastRevealedCount = 0;
        isTyping = true;

        if (hintText != null)
            hintText.text = "Press Space / Click to skip typing";

        if (continueButtonLabel != null)
            continueButtonLabel.text = "SKIP LINE";
    }

    private void FinishCurrentLineTyping()
    {
        isTyping = false;
        storyBodyText.maxVisibleCharacters = totalVisibleChars;
        lastRevealedCount = totalVisibleChars;

        bool isLastLine = storyLines == null || currentLineIndex >= storyLines.Length - 1;

        if (hintText != null)
            hintText.text = isLastLine ? "Press Space / Click to begin your shift" : "Press Space / Click to continue";

        if (continueButtonLabel != null)
            continueButtonLabel.text = isLastLine ? "START SHIFT" : "NEXT";
    }

    private void PlayTypingTickIfNeeded(int fromIndex, int toIndex)
    {
        if (audioSource == null || activeTypingClips == null || activeTypingClips.Length == 0 || typingVolume <= 0f) return;
        if (Time.unscaledTime < nextTickAudioTime) return;
        if (storyBodyText.textInfo == null || storyBodyText.textInfo.characterInfo == null) return;

        // Play tick if any newly revealed character is non-whitespace
        for (int i = fromIndex; i < toIndex; i++)
        {
            if (i < 0 || i >= storyBodyText.textInfo.characterInfo.Length) continue;
            char c = storyBodyText.textInfo.characterInfo[i].character;
            if (!char.IsWhiteSpace(c))
            {
                AudioClip clip = activeTypingClips[Random.Range(0, activeTypingClips.Length)];
                audioSource.pitch = Random.Range(0.95f, 1.07f);
                audioSource.PlayOneShot(clip, typingVolume);
                nextTickAudioTime = Time.unscaledTime + Mathf.Max(0.02f, minTickInterval);
                break;
            }
        }
    }

    private void SetupAudio()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
        audioSource.ignoreListenerPause = true;

        if (customTypingClip != null)
        {
            activeTypingClips = new[] { customTypingClip };
        }
        else if (typingSoundStyle == TypingSoundStyle.RealisticKeyboard)
        {
            activeTypingClips = CreateRealisticKeyboardClips(6);
        }
        else
        {
            activeTypingClips = new[] { CreateProceduralTypingClip(typingSoundStyle) };
        }
    }

    private AudioClip[] CreateRealisticKeyboardClips(int variations)
    {
        const int sampleRate = 44100;
        const float duration = 0.036f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        AudioClip[] clips = new AudioClip[variations];

        for (int v = 0; v < variations; v++)
        {
            float[] samples = new float[sampleCount];
            System.Random rng = new System.Random(500 + v * 37);

            // Vary keycap resonant frequency & bottom-out delay per key variation
            float bodyCenterHz = Mathf.Lerp(1300f, 2250f, v / (float)Mathf.Max(1, variations - 1));
            float snapCenterHz = Mathf.Lerp(3200f, 4800f, v / (float)Mathf.Max(1, variations - 1));
            float bottomOutDelay = Mathf.Lerp(0.0035f, 0.0065f, (v % 3) * 0.5f);

            // Simple 2-pole resonant bandpass filter states for plastic keycap acoustics
            float bodyY1 = 0f, bodyY2 = 0f;
            float snapY1 = 0f, snapY2 = 0f;
            float prevRaw = 0f;

            float bodyW = 2f * Mathf.PI * bodyCenterHz / sampleRate;
            float bodyR = 0.88f;
            float snapW = 2f * Mathf.PI * snapCenterHz / sampleRate;
            float snapR = 0.80f;

            float peak = 0.001f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float raw = (float)rng.NextDouble() * 2f - 1f;
                // High-pass raw noise slightly to eliminate muddy DC/rumble
                float hp = raw - prevRaw * 0.85f;
                prevRaw = raw;

                // 1) Initial sharp switch snap at t = 0
                float snapEnv = Mathf.Exp(-t * 420f);
                float snapIn = hp * snapEnv;
                float snapOut = snapIn + 2f * snapR * Mathf.Cos(snapW) * snapY1 - snapR * snapR * snapY2;
                snapY2 = snapY1;
                snapY1 = snapOut;

                // 2) Hollow plastic keycap bottom-out clack shortly after
                float dtBottom = t - bottomOutDelay;
                float bodyOut = 0f;
                if (dtBottom >= 0f)
                {
                    float bodyEnv = Mathf.Exp(-dtBottom * 195f);
                    float bodyIn = hp * bodyEnv;
                    bodyOut = bodyIn + 2f * bodyR * Mathf.Cos(bodyW) * bodyY1 - bodyR * bodyR * bodyY2;
                    bodyY2 = bodyY1;
                    bodyY1 = bodyOut;
                }

                float mixed = snapOut * 0.45f + bodyOut * 0.65f;
                samples[i] = mixed;
                if (Mathf.Abs(mixed) > peak) peak = Mathf.Abs(mixed);
            }

            // Normalize cleanly to crisp transient level with smooth tail fade
            for (int i = 0; i < sampleCount; i++)
            {
                float tailFade = 1f - Mathf.Clamp01((i - sampleCount * 0.7f) / (sampleCount * 0.3f));
                samples[i] = Mathf.Clamp((samples[i] / peak) * 0.85f * tailFade, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create($"RealisticKey_{v}", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            clips[v] = clip;
        }

        return clips;
    }

    private AudioClip CreateProceduralTypingClip(TypingSoundStyle style)
    {
        const int sampleRate = 44100;
        float duration = (style == TypingSoundStyle.RetroDialogueBlip || style == TypingSoundStyle.HighPitchPip) ? 0.036f : 0.026f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] samples = new float[sampleCount];

        System.Random rng = new System.Random(101);
        float lpNoise = 0f;

        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;
            float normT = i / (float)sampleCount;
            float fadeIn = Mathf.Clamp01(t / 0.002f);

            if (style == TypingSoundStyle.HighPitchPip)
            {
                // Bright, clean high-pitched story-mode typing pip (1050 -> 1400 Hz)
                float freq = Mathf.Lerp(1050f, 1400f, normT);
                float env = fadeIn * Mathf.Exp(-t * 95f) * (1f - normT);
                float overtone = Mathf.Sin(2f * Mathf.PI * freq * 1.5f * t) * 0.2f;
                samples[i] = Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * freq * t) + overtone) * env * 0.45f, -1f, 1f);
            }
            else if (style == TypingSoundStyle.RetroDialogueBlip)
            {
                // Warm story-dialogue blip (420 -> 510 Hz) with smooth envelope
                float freq = Mathf.Lerp(420f, 510f, normT);
                float env = fadeIn * Mathf.Exp(-t * 75f) * (1f - normT);
                samples[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.42f;
            }
            else if (style == TypingSoundStyle.CrispTypewriter)
            {
                // Light filtered mechanical typewriter snap
                float raw = (float)rng.NextDouble() * 2f - 1f;
                lpNoise = Mathf.Lerp(lpNoise, raw, 0.35f);
                float env = fadeIn * Mathf.Exp(-t * 190f);
                float body = Mathf.Sin(2f * Mathf.PI * 320f * t) * 0.3f;
                samples[i] = Mathf.Clamp((lpNoise * 0.85f + body) * env * 0.7f, -1f, 1f);
            }
            else
            {
                // SoftKeycapThock: warm tactile keyboard switch thock (no harsh high beep)
                float raw = (float)rng.NextDouble() * 2f - 1f;
                lpNoise = Mathf.Lerp(lpNoise, raw, 0.18f);
                float thumpEnv = fadeIn * Mathf.Exp(-t * 165f);
                float clickEnv = fadeIn * Mathf.Exp(-t * 320f);
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 130f, normT) * t) * 0.65f * thumpEnv;
                float tap = lpNoise * 0.55f * clickEnv;
                samples[i] = Mathf.Clamp((thump + tap) * 0.75f, -1f, 1f);
            }
        }

        AudioClip clip = AudioClip.Create($"ProceduralType_{style}", sampleCount, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void BuildStoryModeUI()
    {
        if (uiBuilt || introPanel == null) return;
        uiBuilt = true;

        // Stretch backdrop to cover the screen lightly so the office environment remains visible
        RectTransform panelRect = introPanel.GetComponent<RectTransform>();
        if (panelRect != null)
        {
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
        }

        Image backdrop = introPanel.GetComponent<Image>();
        if (backdrop != null)
            backdrop.color = new Color(0.02f, 0.03f, 0.06f, 0.55f);

        // Reuse existing TMP font and hide legacy raw paragraph
        TMP_FontAsset sharedFont = null;
        TMP_Text[] existingTexts = introPanel.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < existingTexts.Length; i++)
        {
            if (existingTexts[i].font != null)
                sharedFont = existingTexts[i].font;

            if (continueButton == null || !existingTexts[i].transform.IsChildOf(continueButton.transform))
                existingTexts[i].gameObject.SetActive(false);
        }

        // Top Title Header Badge
        GameObject titleBanner = new GameObject("StoryTitleBadge");
        titleBanner.transform.SetParent(introPanel.transform, false);
        RectTransform titleRect = titleBanner.AddComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0.06f, 0.80f);
        titleRect.anchorMax = new Vector2(0.45f, 0.92f);
        titleRect.offsetMin = Vector2.zero;
        titleRect.offsetMax = Vector2.zero;
        titleBanner.AddComponent<Image>().color = BgDark;
        AddCrispBorder(titleBanner.transform, AccentGold, 2f);

        CreateAnchoredText(
            titleBanner.transform,
            "GameTitleText",
            "OFFICE PARTY",
            sharedFont,
            new Vector2(0.06f, 0.12f),
            new Vector2(0.94f, 0.88f),
            44f,
            FontStyles.Bold,
            TextAlignmentOptions.Left,
            Color.white
        );

        // Bottom Story Dialogue Box
        GameObject boxObj = new GameObject("StoryDialogueBox");
        boxObj.transform.SetParent(introPanel.transform, false);
        RectTransform boxRect = boxObj.AddComponent<RectTransform>();
        boxRect.anchorMin = new Vector2(0.06f, 0.06f);
        boxRect.anchorMax = new Vector2(0.94f, 0.44f);
        boxRect.offsetMin = Vector2.zero;
        boxRect.offsetMax = Vector2.zero;

        boxObj.AddComponent<Image>().color = BgDark;
        AddCrispBorder(boxObj.transform, AccentGold, 2f);

        // Clicking anywhere on the dialogue box advances the story
        Button boxAdvanceBtn = boxObj.AddComponent<Button>();
        boxAdvanceBtn.transition = Selectable.Transition.None;
        OfficeSounds.AddButtonClick(boxAdvanceBtn);
        boxAdvanceBtn.onClick.AddListener(OnAdvancePressed);

        // Top Accent Bar on Dialogue Box
        GameObject accentObj = new GameObject("TopAccentStrip");
        accentObj.transform.SetParent(boxObj.transform, false);
        RectTransform accentRect = accentObj.AddComponent<RectTransform>();
        accentRect.anchorMin = new Vector2(0f, 1f);
        accentRect.anchorMax = new Vector2(1f, 1f);
        accentRect.pivot = new Vector2(0.5f, 1f);
        accentRect.anchoredPosition = Vector2.zero;
        accentRect.sizeDelta = new Vector2(0f, 7f);
        accentObj.AddComponent<Image>().color = AccentGold;

        // Speaker / Progress Tag
        progressBadgeText = CreateAnchoredText(
            boxObj.transform,
            "ShiftLogTag",
            "SHIFT LOG  •  1 / 5",
            sharedFont,
            new Vector2(0.035f, 0.80f),
            new Vector2(0.70f, 0.94f),
            22f,
            FontStyles.Bold,
            TextAlignmentOptions.Left,
            AccentGold
        );

        // Skip All Button at Top-Right of Dialogue Box
        GameObject skipObj = new GameObject("SkipAllButton");
        skipObj.transform.SetParent(boxObj.transform, false);
        RectTransform skipRect = skipObj.AddComponent<RectTransform>();
        skipRect.anchorMin = new Vector2(0.84f, 0.80f);
        skipRect.anchorMax = new Vector2(0.965f, 0.93f);
        skipRect.offsetMin = Vector2.zero;
        skipRect.offsetMax = Vector2.zero;
        skipObj.AddComponent<Image>().color = new Color(0.14f, 0.17f, 0.24f, 1f);
        AddCrispBorder(skipObj.transform, new Color(1f, 1f, 1f, 0.2f), 1f);

        Button skipBtn = skipObj.AddComponent<Button>();
        OfficeSounds.AddButtonClick(skipBtn);
        skipBtn.onClick.AddListener(StartGameplay);
        CreateAnchoredText(skipObj.transform, "SkipLabel", "SKIP >>", sharedFont, Vector2.zero, Vector2.one, 18f, FontStyles.Bold, TextAlignmentOptions.Center, TextLight);

        // Main Typewriter Dialogue Body
        storyBodyText = CreateAnchoredText(
            boxObj.transform,
            "StoryBodyText",
            "",
            sharedFont,
            new Vector2(0.035f, 0.24f),
            new Vector2(0.965f, 0.77f),
            30f,
            FontStyles.Normal,
            TextAlignmentOptions.TopLeft,
            TextLight
        );

        // Bottom Prompt Hint
        hintText = CreateAnchoredText(
            boxObj.transform,
            "StoryHintText",
            "Press Space / Click to continue",
            sharedFont,
            new Vector2(0.035f, 0.06f),
            new Vector2(0.68f, 0.20f),
            20f,
            FontStyles.Italic,
            TextAlignmentOptions.Left,
            new Color(0.75f, 0.79f, 0.85f, 0.9f)
        );

        // Style & Reparent Continue Button to Bottom-Right of Dialogue Box
        if (continueButton != null)
        {
            continueButton.transform.SetParent(boxObj.transform, false);
            RectTransform btnRect = continueButton.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.74f, 0.06f);
            btnRect.anchorMax = new Vector2(0.965f, 0.22f);
            btnRect.offsetMin = Vector2.zero;
            btnRect.offsetMax = Vector2.zero;

            Image btnImg = continueButton.GetComponent<Image>();
            if (btnImg != null) btnImg.color = AccentGold;

            ColorBlock colors = continueButton.colors;
            colors.normalColor = AccentGold;
            colors.highlightedColor = new Color(1f, 0.76f, 0.26f, 1f);
            colors.pressedColor = new Color(0.80f, 0.50f, 0.06f, 1f);
            colors.selectedColor = colors.highlightedColor;
            continueButton.colors = colors;

            Outline oldOutline = continueButton.GetComponent<Outline>();
            if (oldOutline != null) Destroy(oldOutline);

            continueButtonLabel = continueButton.GetComponentInChildren<TMP_Text>(true);
            if (continueButtonLabel != null)
            {
                continueButtonLabel.text = "NEXT";
                continueButtonLabel.fontSize = 24f;
                continueButtonLabel.fontStyle = FontStyles.Bold;
                continueButtonLabel.color = BgDark;
            }
        }
    }

    private TMP_Text CreateAnchoredText(
        Transform parent,
        string name,
        string content,
        TMP_FontAsset font,
        Vector2 anchorMin,
        Vector2 anchorMax,
        float fontSize,
        FontStyles style,
        TextAlignmentOptions alignment,
        Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }

    private void AddCrispBorder(Transform parent, Color color, float thickness)
    {
        CreateBorderEdge(parent, "BorderTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -thickness), Vector2.zero, color);
        CreateBorderEdge(parent, "BorderBottom", Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, thickness), color);
        CreateBorderEdge(parent, "BorderLeft", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(thickness, 0f), color);
        CreateBorderEdge(parent, "BorderRight", new Vector2(1f, 0f), Vector2.one, new Vector2(-thickness, 0f), Vector2.zero, color);
    }

    private void CreateBorderEdge(Transform parent, string name, Vector2 minAnchor, Vector2 maxAnchor, Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        GameObject edge = new GameObject(name);
        edge.transform.SetParent(parent, false);
        RectTransform rt = edge.AddComponent<RectTransform>();
        rt.anchorMin = minAnchor;
        rt.anchorMax = maxAnchor;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        edge.AddComponent<Image>().color = color;
    }
}
