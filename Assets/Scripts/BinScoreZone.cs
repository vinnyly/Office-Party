using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class BinScoreZone : MonoBehaviour
{
    [Header("Scoring & Win/Lose")]
    public int pointsPerBasket = 5;
    public int penaltyPerSpottedPaper = 3;
    public int winScore = 30;
    public int loseScore = -20;
    public int startingScore = 0;

    [Header("Paper Cleanup")]
    public bool destroyPaperOnScore = true;
    public float destroyDelay = 0.05f;

    [Header("UI")]
    public TMP_Text scoreText;
    public string scorePrefix = "Score: ";
    public TMP_Text statusText;
    public string winMessage = "YOU WIN!";

    [Header("Lose / End Screen UI")]
    public GameObject losePanel;
    public TMP_Text loseTitleText;
    public string loseMessage = "YOU'RE FIRED!";
    public Button playAgainButton;
    public bool pauseTimeOnLose = true;
    public bool usePolishedEndCard = true;

    private static readonly Color BgDark = new Color(0.07f, 0.09f, 0.13f, 0.98f);
    private static readonly Color SurfaceDark = new Color(0.10f, 0.13f, 0.19f, 1f);
    private static readonly Color AccentGold = new Color(0.96f, 0.65f, 0.12f, 1f);
    private static readonly Color TextLight = new Color(0.92f, 0.94f, 0.97f, 1f);

    private readonly HashSet<GameObject> scoredPapers = new HashSet<GameObject>();
    private TMP_Text endCardTitleText;
    private TMP_Text endCardSubText;
    private TMP_Text endCardScoreValueText;
    private bool endCardBuilt;

    public static int SharedScore { get; private set; }
    public bool GameEnded { get; private set; }
    public int ScoreMultiplier { get; set; } = 1;

    private void Awake()
    {
        Time.timeScale = 1f;
        SharedScore = Mathf.Max(0, startingScore);
        ScoreMultiplier = 1;
        GameEnded = false;

        // On a Play-Again reload the mode is already known — apply immediately.
        // On a fresh start the mode isn't chosen yet; IntroController will call
        // ApplyGameMode() once the player picks Single / Co-op.
        if (GameModeManager.SelectedMode != GameModeManager.Mode.NotSelected)
            ApplyGameMode();

        if (statusText != null)
            statusText.text = "";

        if (losePanel != null)
        {
            if (usePolishedEndCard)
                BuildPolishedEndCard();
            losePanel.SetActive(false);
        }

        if (playAgainButton != null)
        {
            playAgainButton.onClick.RemoveAllListeners();
            playAgainButton.onClick.AddListener(PlayAgain);
        }

        RefreshAllUI();
    }

    /// <summary>
    /// Called by IntroController once the player has picked Single or Co-op.
    /// Applies the correct win/lose thresholds and refreshes all score UI.
    /// </summary>
    public void ApplyGameMode()
    {
        winScore               = GameModeManager.WinScore;
        loseScore              = GameModeManager.LoseScore;
        pointsPerBasket        = GameModeManager.PointsPerBasket;
        penaltyPerSpottedPaper = GameModeManager.PenaltyPerMiss;
        RefreshAllUI();
    }

    private void OnDestroy()
    {
        if (pauseTimeOnLose)
            Time.timeScale = 1f;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (GameEnded || other == null) return;

        GameObject paperObj = FindTaggedPaperObject(other);
        if (paperObj == null || scoredPapers.Contains(paperObj)) return;

        scoredPapers.Add(paperObj);
        AddScore(pointsPerBasket * Mathf.Max(1, ScoreMultiplier));

        if (destroyPaperOnScore)
            Destroy(paperObj, destroyDelay);
    }

    private GameObject FindTaggedPaperObject(Collider other)
    {
        Transform current = other.transform;
        while (current != null)
        {
            if (current.CompareTag("Paper"))
            {
                Rigidbody rb = current.GetComponent<Rigidbody>();
                return rb != null ? rb.gameObject : current.gameObject;
            }
            current = current.parent;
        }

        if (other.attachedRigidbody != null && other.attachedRigidbody.CompareTag("Paper"))
            return other.attachedRigidbody.gameObject;

        return null;
    }

    public void AddScore(int delta)
    {
        if (GameEnded) return;
        SharedScore += delta;
        RefreshAllUI();
        CheckWinLose();
    }

    public void PenalizeStrayPaper()
    {
        ApplyPenalty(penaltyPerSpottedPaper);
    }

    public void ApplyPenalty(int amount)
    {
        if (GameEnded) return;
        SharedScore -= Mathf.Abs(amount);
        RefreshAllUI();
        CheckWinLose();
    }

    public void TriggerTimeoutLose(string timeoutMessage = "TIME'S UP! YOU'RE FIRED!")
    {
        if (GameEnded) return;
        GameEnded = true;
        ShowEndScreen(won: false, headline: "TIME'S UP!", subline: timeoutMessage);
    }

    private void CheckWinLose()
    {
        if (SharedScore <= loseScore)
        {
            GameEnded = true;
            ShowEndScreen(won: false, headline: "YOU'RE FIRED!", subline: "Your score dropped too low. The Boss had enough.");
        }
        else if (SharedScore >= winScore)
        {
            GameEnded = true;
            ShowEndScreen(won: true, headline: winMessage, subline: "You hit the target before the Boss lost it!");
        }
    }

    private void ShowEndScreen(bool won, string headline, string subline)
    {
        BossHUD hud = FindFirstObjectByType<BossHUD>();
        if (hud != null)
            hud.ClearAlert();

        if (endCardBuilt)
        {
            if (endCardTitleText != null) endCardTitleText.text = headline;
            if (endCardSubText != null) endCardSubText.text = subline;
            if (endCardScoreValueText != null) endCardScoreValueText.text = $"{SharedScore} / {winScore}";
        }
        else
        {
            if (loseTitleText != null)
                loseTitleText.text = headline;
            else if (statusText != null)
                statusText.text = headline;
        }

        if (losePanel != null)
        {
            losePanel.SetActive(true);
            losePanel.transform.SetAsLastSibling();
        }
        else if (statusText != null)
        {
            statusText.text = headline;
        }

        Canvas.ForceUpdateCanvases();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (pauseTimeOnLose)
            Time.timeScale = 0f;
    }

    private void BuildPolishedEndCard()
    {
        if (endCardBuilt || losePanel == null) return;
        endCardBuilt = true;

        RectTransform panelRect = losePanel.GetComponent<RectTransform>();
        if (panelRect != null)
        {
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;
        }

        Image backdrop = losePanel.GetComponent<Image>();
        if (backdrop != null)
            backdrop.color = new Color(0.03f, 0.04f, 0.07f, 0.88f);

        TMP_FontAsset sharedFont = null;
        TMP_Text[] existingTexts = losePanel.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < existingTexts.Length; i++)
        {
            if (existingTexts[i].font != null)
                sharedFont = existingTexts[i].font;

            if (playAgainButton == null || !existingTexts[i].transform.IsChildOf(playAgainButton.transform))
                existingTexts[i].gameObject.SetActive(false);
        }

        if (sharedFont == null && scoreText != null)
            sharedFont = scoreText.font;

        // Almost Full-Screen Card matching IntroPanel
        GameObject cardObj = new GameObject("EndGameCard");
        cardObj.transform.SetParent(losePanel.transform, false);
        RectTransform cardRect = cardObj.AddComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.06f, 0.06f);
        cardRect.anchorMax = new Vector2(0.94f, 0.94f);
        cardRect.offsetMin = Vector2.zero;
        cardRect.offsetMax = Vector2.zero;
        cardObj.AddComponent<Image>().color = BgDark;
        AddCrispBorder(cardObj.transform, AccentGold, 2f);

        // Top Gold Accent Bar
        GameObject accentObj = new GameObject("TopAccentStrip");
        accentObj.transform.SetParent(cardObj.transform, false);
        RectTransform accentRect = accentObj.AddComponent<RectTransform>();
        accentRect.anchorMin = new Vector2(0f, 1f);
        accentRect.anchorMax = new Vector2(1f, 1f);
        accentRect.pivot = new Vector2(0.5f, 1f);
        accentRect.anchoredPosition = Vector2.zero;
        accentRect.sizeDelta = new Vector2(0f, 8f);
        accentObj.AddComponent<Image>().color = AccentGold;

        CreateAnchoredText(
            cardObj.transform,
            "Kicker",
            "PERFORMANCE REVIEW",
            sharedFont,
            new Vector2(0.06f, 0.80f),
            new Vector2(0.94f, 0.88f),
            22f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            AccentGold
        );

        endCardTitleText = CreateAnchoredText(
            cardObj.transform,
            "EndTitle",
            loseMessage,
            sharedFont,
            new Vector2(0.06f, 0.63f),
            new Vector2(0.94f, 0.79f),
            64f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            Color.white
        );

        endCardSubText = CreateAnchoredText(
            cardObj.transform,
            "EndSubtitle",
            "",
            sharedFont,
            new Vector2(0.10f, 0.52f),
            new Vector2(0.90f, 0.62f),
            26f,
            FontStyles.Normal,
            TextAlignmentOptions.Center,
            TextLight
        );

        // Score Summary Box
        GameObject scoreBox = new GameObject("FinalScoreBox");
        scoreBox.transform.SetParent(cardObj.transform, false);
        RectTransform scoreBoxRect = scoreBox.AddComponent<RectTransform>();
        scoreBoxRect.anchorMin = new Vector2(0.32f, 0.27f);
        scoreBoxRect.anchorMax = new Vector2(0.68f, 0.47f);
        scoreBoxRect.offsetMin = Vector2.zero;
        scoreBoxRect.offsetMax = Vector2.zero;
        scoreBox.AddComponent<Image>().color = SurfaceDark;
        AddCrispBorder(scoreBox.transform, new Color(1f, 1f, 1f, 0.14f), 1.5f);

        CreateAnchoredText(
            scoreBox.transform,
            "FinalScoreLabel",
            "FINAL SCORE",
            sharedFont,
            new Vector2(0.05f, 0.56f),
            new Vector2(0.95f, 0.86f),
            20f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            AccentGold
        );

        endCardScoreValueText = CreateAnchoredText(
            scoreBox.transform,
            "FinalScoreValue",
            "0 / 30",
            sharedFont,
            new Vector2(0.05f, 0.12f),
            new Vector2(0.95f, 0.56f),
            44f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            Color.white
        );

        if (playAgainButton != null)
        {
            playAgainButton.transform.SetParent(cardObj.transform, false);
            RectTransform btnRect = playAgainButton.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.36f, 0.08f);
            btnRect.anchorMax = new Vector2(0.64f, 0.19f);
            btnRect.offsetMin = Vector2.zero;
            btnRect.offsetMax = Vector2.zero;

            Image btnImg = playAgainButton.GetComponent<Image>();
            if (btnImg != null) btnImg.color = AccentGold;

            ColorBlock colors = playAgainButton.colors;
            colors.normalColor = AccentGold;
            colors.highlightedColor = new Color(1f, 0.76f, 0.26f, 1f);
            colors.pressedColor = new Color(0.80f, 0.50f, 0.06f, 1f);
            colors.selectedColor = colors.highlightedColor;
            playAgainButton.colors = colors;

            TMP_Text btnLabel = playAgainButton.GetComponentInChildren<TMP_Text>(true);
            if (btnLabel != null)
            {
                btnLabel.text = "PLAY AGAIN";
                btnLabel.fontSize = 30f;
                btnLabel.fontStyle = FontStyles.Bold;
                btnLabel.color = BgDark;
            }
        }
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

    public static bool SkipIntroOnReload { get; set; }

    public void PlayAgain()
    {
        SkipIntroOnReload = true;
        Time.timeScale = 1f;
        Scene currentScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(currentScene.buildIndex);
    }

    private void RefreshAllUI()
    {
        BinScoreZone[] zones = FindObjectsByType<BinScoreZone>(FindObjectsSortMode.None);
        for (int i = 0; i < zones.Length; i++)
        {
            if (zones[i].scoreText != null)
                zones[i].scoreText.text = $"{zones[i].scorePrefix}{SharedScore} / {zones[i].winScore}";
        }
    }
}
