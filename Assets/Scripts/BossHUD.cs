using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays the Boss phase, Enrage/Timeout countdown, active attack telegraphs,
/// recovery 2x bonus window, and clean-dodge skill popups.
/// Automatically creates a lightweight HUD on the scene Canvas if UI fields are left unassigned.
/// </summary>
public class BossHUD : MonoBehaviour
{
    [Header("Optional UI References (Auto-created if empty)")]
    public TMP_Text phaseText;
    public TMP_Text timerText;
    public TMP_Text alertText;
    public TMP_Text skillPopupText;
    public Image alertBackground;

    private GameObject statusPanelObj;
    private Image statusAccentBar;
    private GameObject scoreCardObj;
    private float skillPopupHideTime;
    private bool initialized;

    public void EnsureUI()
    {
        if (initialized) return;
        initialized = true;

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObj = new GameObject("BossHUD_Canvas");
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObj.AddComponent<CanvasScaler>();
            canvasObj.AddComponent<GraphicRaycaster>();
        }

        TMP_FontAsset sharedFont = null;
        TMP_Text existingTmp = FindFirstObjectByType<TMP_Text>();
        if (existingTmp != null)
            sharedFont = existingTmp.font;

        StyleExistingScoreText(canvas, sharedFont);

        if (phaseText == null || timerText == null)
        {
            // Top-Left Boss Status Card
            statusPanelObj = new GameObject("BossStatusPanel");
            statusPanelObj.transform.SetParent(canvas.transform, false);
            statusPanelObj.transform.SetAsFirstSibling();

            RectTransform panelRect = statusPanelObj.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(24f, -20f);
            panelRect.sizeDelta = new Vector2(336f, 84f);

            Image panelBg = statusPanelObj.AddComponent<Image>();
            panelBg.color = new Color(0.08f, 0.10f, 0.15f, 0.88f);

            Outline panelOutline = statusPanelObj.AddComponent<Outline>();
            panelOutline.effectColor = new Color(1f, 1f, 1f, 0.14f);
            panelOutline.effectDistance = new Vector2(1f, -1f);

            // Colored left phase stripe
            GameObject stripeObj = new GameObject("PhaseAccent");
            stripeObj.transform.SetParent(statusPanelObj.transform, false);
            RectTransform stripeRect = stripeObj.AddComponent<RectTransform>();
            stripeRect.anchorMin = new Vector2(0f, 0f);
            stripeRect.anchorMax = new Vector2(0f, 1f);
            stripeRect.pivot = new Vector2(0f, 0.5f);
            stripeRect.anchoredPosition = Vector2.zero;
            stripeRect.sizeDelta = new Vector2(6f, 0f);
            statusAccentBar = stripeObj.AddComponent<Image>();
            statusAccentBar.color = new Color(0.35f, 0.78f, 1f, 1f);

            if (phaseText == null)
                phaseText = CreateTMP(statusPanelObj.transform, "PhaseText", sharedFont, new Vector2(20f, -10f), new Vector2(304f, 32f), 21f, TextAlignmentOptions.Left, Color.white);

            if (timerText == null)
                timerText = CreateTMP(statusPanelObj.transform, "TimerText", sharedFont, new Vector2(20f, -44f), new Vector2(304f, 30f), 17f, TextAlignmentOptions.Left, new Color(0.95f, 0.9f, 0.6f, 1f));

            // Keep hidden until gameplay actually starts
            statusPanelObj.SetActive(false);
        }

        if (alertText == null)
        {
            GameObject alertObj = new GameObject("BossAlertBanner");
            alertObj.transform.SetParent(canvas.transform, false);
            alertObj.transform.SetAsFirstSibling();

            RectTransform alertRect = alertObj.AddComponent<RectTransform>();
            alertRect.anchorMin = new Vector2(0.5f, 1f);
            alertRect.anchorMax = new Vector2(0.5f, 1f);
            alertRect.pivot = new Vector2(0.5f, 1f);
            alertRect.anchoredPosition = new Vector2(0f, -20f);
            alertRect.sizeDelta = new Vector2(560f, 48f);

            alertBackground = alertObj.AddComponent<Image>();
            alertBackground.color = new Color(0.75f, 0.1f, 0.1f, 0.9f);

            Outline alertOutline = alertObj.AddComponent<Outline>();
            alertOutline.effectColor = new Color(1f, 1f, 1f, 0.25f);
            alertOutline.effectDistance = new Vector2(1.5f, -1.5f);

            alertText = CreateTMP(alertObj.transform, "AlertText", sharedFont, Vector2.zero, new Vector2(540f, 44f), 21f, TextAlignmentOptions.Center, Color.white);
            RectTransform rt = alertText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(12f, 4f);
            rt.offsetMax = new Vector2(-12f, -4f);

            alertBackground.gameObject.SetActive(false);
        }

        if (skillPopupText == null)
        {
            GameObject popupObj = new GameObject("SkillPopupText");
            popupObj.transform.SetParent(canvas.transform, false);
            popupObj.transform.SetAsFirstSibling();

            RectTransform rt = popupObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -76f);
            rt.sizeDelta = new Vector2(520f, 40f);

            skillPopupText = popupObj.AddComponent<TextMeshProUGUI>();
            if (sharedFont != null) skillPopupText.font = sharedFont;
            skillPopupText.fontSize = 24f;
            skillPopupText.fontStyle = FontStyles.Bold;
            skillPopupText.alignment = TextAlignmentOptions.Center;
            skillPopupText.color = new Color(0.3f, 1f, 0.45f, 1f);
            skillPopupText.gameObject.SetActive(false);
        }
    }

    private void StyleExistingScoreText(Canvas canvas, TMP_FontAsset fallbackFont)
    {
        BinScoreZone zone = FindFirstObjectByType<BinScoreZone>();
        if (zone == null || zone.scoreText == null || scoreCardObj != null) return;

        TMP_Text scoreTmp = zone.scoreText;

        scoreCardObj = new GameObject("ScoreStatusCard");
        scoreCardObj.transform.SetParent(canvas.transform, false);
        scoreCardObj.transform.SetAsFirstSibling();

        RectTransform cardRect = scoreCardObj.AddComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(1f, 1f);
        cardRect.anchorMax = new Vector2(1f, 1f);
        cardRect.pivot = new Vector2(1f, 1f);
        cardRect.anchoredPosition = new Vector2(-24f, -20f);
        cardRect.sizeDelta = new Vector2(240f, 56f);

        Image cardBg = scoreCardObj.AddComponent<Image>();
        cardBg.color = new Color(0.08f, 0.10f, 0.15f, 0.88f);

        Outline cardOutline = scoreCardObj.AddComponent<Outline>();
        cardOutline.effectColor = new Color(1f, 1f, 1f, 0.14f);
        cardOutline.effectDistance = new Vector2(1f, -1f);

        GameObject stripeObj = new GameObject("ScoreAccent");
        stripeObj.transform.SetParent(scoreCardObj.transform, false);
        RectTransform stripeRect = stripeObj.AddComponent<RectTransform>();
        stripeRect.anchorMin = new Vector2(1f, 0f);
        stripeRect.anchorMax = new Vector2(1f, 1f);
        stripeRect.pivot = new Vector2(1f, 0.5f);
        stripeRect.anchoredPosition = Vector2.zero;
        stripeRect.sizeDelta = new Vector2(6f, 0f);
        stripeObj.AddComponent<Image>().color = new Color(0.96f, 0.68f, 0.18f, 1f);

        scoreTmp.transform.SetParent(scoreCardObj.transform, false);
        RectTransform scoreRect = scoreTmp.rectTransform;
        scoreRect.anchorMin = Vector2.zero;
        scoreRect.anchorMax = Vector2.one;
        scoreRect.offsetMin = new Vector2(16f, 4f);
        scoreRect.offsetMax = new Vector2(-18f, -4f);

        if (scoreTmp.font == null && fallbackFont != null)
            scoreTmp.font = fallbackFont;
        scoreTmp.color = Color.white;
        scoreTmp.fontSize = 26f;
        scoreTmp.fontStyle = FontStyles.Bold;
        scoreTmp.alignment = TextAlignmentOptions.Center;

        scoreCardObj.SetActive(Time.timeScale > 0f);
    }

    private TMP_Text CreateTMP(
        Transform parent,
        string objName,
        TMP_FontAsset font,
        Vector2 anchoredPos,
        Vector2 size,
        float fontSize,
        TextAlignmentOptions alignment,
        Color color)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = alignment;
        tmp.color = color;
        return tmp;
    }

    private void Update()
    {
        bool gameplayActive = Time.timeScale > 0f;
        if (statusPanelObj != null && statusPanelObj.activeSelf != gameplayActive)
            statusPanelObj.SetActive(gameplayActive);

        if (scoreCardObj != null && scoreCardObj.activeSelf != gameplayActive)
            scoreCardObj.SetActive(gameplayActive);

        if (skillPopupText != null && skillPopupText.gameObject.activeSelf && (!gameplayActive || Time.unscaledTime >= skillPopupHideTime))
            skillPopupText.gameObject.SetActive(false);
    }

    public void UpdatePhaseAndTimers(string phaseLabel, Color phaseColor, float enrageRemaining, float timeoutRemaining, bool isEnraged, bool showTimeout)
    {
        EnsureUI();
        if (statusPanelObj != null && !statusPanelObj.activeSelf && Time.timeScale > 0f)
            statusPanelObj.SetActive(true);

        if (statusAccentBar != null)
            statusAccentBar.color = phaseColor;

        if (phaseText != null)
        {
            phaseText.text = phaseLabel;
            phaseText.color = phaseColor;
        }

        if (timerText != null)
        {
            if (!isEnraged)
            {
                timerText.text = $"Enrage in: {Mathf.CeilToInt(Mathf.Max(0f, enrageRemaining))}s";
                timerText.color = enrageRemaining <= 15f ? new Color(1f, 0.45f, 0.28f, 1f) : new Color(0.84f, 0.88f, 0.94f, 1f);
            }
            else if (showTimeout)
            {
                timerText.text = $"ENRAGED! Fired in: {Mathf.CeilToInt(Mathf.Max(0f, timeoutRemaining))}s";
                timerText.color = new Color(1f, 0.3f, 0.3f, 1f);
            }
            else
            {
                timerText.text = "BOSS ENRAGED!";
                timerText.color = new Color(1f, 0.3f, 0.3f, 1f);
            }
        }
    }

    public void ShowAlert(string message, Color bgColor)
    {
        EnsureUI();
        if (alertText != null)
            alertText.text = message;

        if (alertBackground != null)
        {
            alertBackground.color = bgColor;
            alertBackground.gameObject.SetActive(true);
        }
        else if (alertText != null)
        {
            alertText.gameObject.SetActive(true);
        }
    }

    public void ClearAlert()
    {
        if (alertBackground != null)
            alertBackground.gameObject.SetActive(false);
        else if (alertText != null)
            alertText.gameObject.SetActive(false);
    }

    public void ShowSkillPopup(string message, Color color, float duration = 1.8f)
    {
        EnsureUI();
        if (skillPopupText == null) return;
        skillPopupText.text = message;
        skillPopupText.color = color;
        skillPopupText.gameObject.SetActive(true);
        skillPopupHideTime = Time.unscaledTime + duration;
    }
}
