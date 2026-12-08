using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

internal sealed class MinigameInstructions : OfficeMenuUI
{
    private static readonly Color32 BossColor = new Color32(226, 102, 99, 255);
    private RectTransform screen;
    private RectTransform panel;
    private Image backdrop;
    private Button play;
    private RectTransform chaseBoss;
    private RectTransform runner;
    private RectTransform rescueBoss;
    private RectTransform coworker;
    private RectTransform rescuer;
    private RectTransform timingMarker;

    internal void Show(RectTransform root, Action startMatch)
    {
        BuildPanel(root, "Avoid the Boss");

        RectTransform chase = AddDemo(Region("Chase", panel, 0.055f, 0.24f, 0.335f, 0.79f),
            "Run away from your boss!");
        chaseBoss = AddActor(chase, "Boss", BossColor, 1.2f);
        runner = AddActor(chase, "Worker", PlayerColors[0], 1f);

        RectTransform rescue = AddDemo(Region("Rescue", panel, 0.36f, 0.24f, 0.64f, 0.79f),
            "Save your coworker!");
        rescueBoss = AddActor(rescue, "Boss", BossColor, 1.2f);
        coworker = AddActor(rescue, "Coworker", PlayerColors[0], 1f);
        rescuer = AddActor(rescue, "Rescuer", PlayerColors[2], 1f);

        AddControls(Region("Controls", panel, 0.665f, 0.24f, 0.945f, 0.79f));

        AddStartButton(startMatch);
    }

    internal void ShowPaperToss(RectTransform root, Action startMatch)
    {
        BuildPanel(root, "Trash Basketball");
        Sprite controllerButton = CreateRoundedRectSprite(48, 23.5f);

        RectTransform shot = AddInstructionTile(Region("Aiming", panel, 0.055f, 0.24f, 0.335f, 0.79f),
            "Hold to aim, let go to shoot! Score the most to win!");
        AddTimingDemo(shot);
        AddKeyRow(shot, "W", "↑", "Y", controllerButton, OfficeUITheme.Amber);

        RectTransform bait = AddInstructionTile(Region("Baiting", panel, 0.36f, 0.24f, 0.64f, 0.79f),
            "Stun your friend!");
        AddPicture(Region("Boogie Bomb Preview", bait, 0.18f, 0.39f, 0.82f, 0.95f), "BoogieBomb");
        AddKeyRow(bait, "S", "↓", "A", controllerButton, new Color32(106, 228, 138, 255));

        RectTransform boss = AddInstructionTile(Region("Boss Peek", panel, 0.665f, 0.24f, 0.945f, 0.79f),
            "When the boss PEEKS,\n DO NOT throw.");
        AddPicture(Region("Boss Peek Preview", boss, 0f, 0f, 1f, 1f), "PaperTossBossPeek");

        AddStartButton(startMatch);
    }

    internal void ShowDance(RectTransform root, Action startMatch, Action<float> exitProgress)
    {
        BuildPanel(root, "Dance Break");

        RectTransform timing = AddInstructionTile(Region("Note Timing", panel, 0.055f, 0.24f, 0.335f, 0.79f),
            "Press keys at the right time!");
        AddDanceTimingDemo(timing);

        RectTransform score = AddInstructionTile(Region("Score", panel, 0.36f, 0.24f, 0.64f, 0.79f),
            "Score the most to win!");
        AddPicture(Region("Score Preview", score, 0.05f, 0.05f, 0.95f, 0.95f), "Instruction - Score");

        RectTransform streak = AddInstructionTile(Region("Streak", panel, 0.665f, 0.24f, 0.945f, 0.79f),
            "Streak to score more!");
        AddPicture(Region("Streak Preview", streak, 0.05f, 0.05f, 0.95f, 0.95f), "Instruction - Streak");

        AddStartButton(startMatch, "Play", exitProgress);
    }

    private void AddDanceTimingDemo(RectTransform tile)
    {
        Sprite targetOutline = CreateRoundedRectSprite(48, 9f, 4f);
        Sprite noteFill = CreateRoundedRectSprite(48, 9f);
        float[] noteHeights = { 0.59f, 0.81f, 0.43f, 0.69f };
        for (int lane = 0; lane < noteHeights.Length; lane++)
        {
            (string key, Color32 color) = DanceLanes.KeyboardNote(lane);
            float x = 0.2f + lane * 0.2f;
            RectTransform target = Region(key + " Target", tile, x - 0.075f, 0.10f, x + 0.075f, 0.30f);
            AddShape(target, Color.white, targetOutline);
            TMP_Text targetLabel = AddText("Key Label", target, key, 24f);
            SetRegion(targetLabel.rectTransform, 0f, 0f, 1f, 1f);
            targetLabel.fontStyle = FontStyles.Bold;

            float y = noteHeights[lane];
            RectTransform note = Region(key + " Note", tile, x - 0.06f, y - 0.08f, x + 0.06f, y + 0.08f);
            AddShape(note, color, noteFill);
            TMP_Text noteLabel = AddText("Key Label", note, key, 19f);
            SetRegion(noteLabel.rectTransform, 0f, 0f, 1f, 1f);
            noteLabel.color = Color.black;
        }
    }

    private void BuildPanel(RectTransform root, string heading)
    {
        screen = root;
        backdrop = gameObject.AddComponent<Image>();
        backdrop.color = Color.clear;

        roundedSquareSprite = CreateRoundedRectSprite(32, 10f);
        panel = Region("Instructions Card", screen, 0.15f, 0.15f, 0.85f, 0.85f);
        OfficeUITheme.StylePanel(panel.gameObject.AddComponent<Image>(), 12);
        panel.gameObject.SetActive(false);

        TMP_Text title = AddText("Title", panel, heading, 54f);
        SetRegion(title.rectTransform, 0.05f, 0.80f, 0.95f, 0.97f);
    }

    private void AddStartButton(Action startMatch, string label = "Start Game", Action<float> exitProgress = null)
    {
        play = CreateButton(label, panel, 0f, 230f, 44f,
            () => StartCoroutine(FallOut(startMatch, exitProgress)), out _);
        RectTransform playRect = (RectTransform)play.transform;
        playRect.anchorMin = playRect.anchorMax = new Vector2(0.5f, 0.12f);
        play.interactable = false;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        StartCoroutine(FallIn());
    }

    private void AddTimingDemo(RectTransform tile)
    {
        RectTransform meter = Region("Timing Gradient", tile, 0.196f, 0.613f, 0.804f, 0.717f);
        var pixels = new Color32[256];
        PaperTossGame.FillTimingGradient(pixels, 0.63f);
        var texture = new Texture2D(pixels.Length, 1, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply();
        generatedAssets.Add(texture);
        RawImage background = meter.gameObject.AddComponent<RawImage>();
        background.texture = texture;
        background.raycastTarget = false;

        timingMarker = CreateRect("Moving Bar", meter, Vector2.zero, new Vector2(3.2f, 19.2f));
        AddShape(timingMarker, Color.white);
        Outline outline = timingMarker.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private void AddKeyRow(RectTransform tile, string first, string second, string third,
        Sprite controllerButton, Color controllerColor)
    {
        AddKey(tile, first, 0.29f, OfficeUITheme.Ink);
        AddKey(tile, second, 0.50f, OfficeUITheme.Ink);
        AddKey(tile, third, 0.71f, controllerColor, controllerButton);
    }

    private void AddKey(RectTransform tile, string key, float x, Color color, Sprite shape = null)
    {
        RectTransform cap = Region(key + " Key", tile, x - 0.08f, 0.1465f, x + 0.08f, 0.3585f);
        AddShape(cap, color, shape);
        TMP_Text label = AddText("Key Label", cap, key, 18.4f);
        SetRegion(label.rectTransform, 0f, 0f, 1f, 1f);
        label.color = new Color32(25, 25, 25, 255);
    }

    private static void AddPicture(RectTransform region, string resource)
    {
        Texture2D texture = Resources.Load<Texture2D>(resource);
        if (texture == null)
            return;

        RectTransform picture = CreateRect("Picture", region, Vector2.zero, Vector2.zero);
        AspectRatioFitter aspect = picture.gameObject.AddComponent<AspectRatioFitter>();
        aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspect.aspectRatio = (float)texture.width / texture.height;
        RawImage image = picture.gameObject.AddComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
    }

    private TMP_Text AddText(string name, Transform parent, string value, float size)
    {
        TMP_Text label = CreateText(name, parent, Vector2.zero, Vector2.zero, size);
        label.text = value;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12f;
        label.fontSizeMax = size;
        return label;
    }

    private RectTransform AddDemo(RectTransform column, string caption)
    {
        RectTransform demo = AddInstructionTile(column, caption);
        AddShape(Region("Upper Desk", demo, 0.12f, 0.76f, 0.42f, 0.89f), new Color32(89, 71, 60, 255));
        AddShape(Region("Lower Desk", demo, 0.60f, 0.10f, 0.88f, 0.23f), new Color32(89, 71, 60, 255));
        return demo;
    }

    private void AddControls(RectTransform column)
    {
        RectTransform tile = AddInstructionTile(column, "Hold or click to move!");
        const float keyWidth = 0.105f;
        const float keyHeight = 0.14f;
        const float keyStep = 0.124f;
        const float center = 0.31f;

        for (int i = -1; i <= 1; i++)
        {
            float x = center + i * keyStep;
            AddShape(Region("Key", tile, x - keyWidth * 0.5f, 0.34f, x + keyWidth * 0.5f, 0.34f + keyHeight),
                OfficeUITheme.Ink);
        }
        AddShape(Region("Upper Key", tile, center - keyWidth * 0.5f, 0.51f,
            center + keyWidth * 0.5f, 0.51f + keyHeight), OfficeUITheme.Ink);

        AddShape(Region("Joystick Base", tile, 0.63f, 0.34f, 0.89f, 0.44f), OfficeUITheme.Ink);
        RectTransform shaft = Region("Joystick Shaft", tile, 0.744f, 0.42f, 0.789f, 0.65f);
        shaft.localRotation = Quaternion.Euler(0f, 0f, -13f);
        AddShape(shaft, OfficeUITheme.Ink);
        Sprite ball = CreateRoundedRectSprite(48, 23.5f);
        AddShape(Region("Joystick Knob", tile, 0.722f, 0.545f, 0.842f, 0.705f), OfficeUITheme.Amber, ball);
    }

    private RectTransform AddInstructionTile(RectTransform column, string caption)
    {
        TMP_Text label = AddText("Caption", column, caption, 23f);
        SetRegion(label.rectTransform, 0f, 0f, 1f, 0.23f);

        RectTransform viewport = Region("Tile Viewport", column, 0f, 0.25f, 1f, 1f);
        RectTransform tile = CreateRect("Tile", viewport, Vector2.zero, Vector2.zero);
        AspectRatioFitter aspect = tile.gameObject.AddComponent<AspectRatioFitter>();
        aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspect.aspectRatio = 4f / 3f;
        AddShape(tile, new Color32(36, 39, 43, 255));
        return tile;
    }

    private RectTransform AddActor(RectTransform parent, string name, Color color, float scale)
    {
        RectTransform actor = CreateRect(name, parent, Vector2.zero, Vector2.zero);
        actor.localScale = Vector3.one * scale;
        AddShape(Region("Shirt", actor, 0.05f, 0f, 0.95f, 0.65f), color);
        AddShape(Region("Head", actor, 0.23f, 0.40f, 0.77f, 1f), new Color32(254, 215, 168, 255));
        return actor;
    }

    private void AddShape(RectTransform rect, Color color, Sprite sprite = null)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite == null ? roundedSquareSprite : sprite;
        image.type = sprite == null ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
    }

    private void Update()
    {
        if (timingMarker != null)
        {
            float progress = Mathf.Repeat(Time.unscaledTime / 1.15f, 1f);
            timingMarker.anchorMin = timingMarker.anchorMax = new Vector2(progress, 0.5f);
        }
        if (runner == null) return;

        float time = Mathf.Repeat(Time.unscaledTime, 4f);
        MoveActor(runner, ChasePosition(time + 0.65f));
        MoveActor(chaseBoss, ChasePosition(time));

        float approach = Mathf.SmoothStep(0f, 1f, time / 1.6f);
        float escape = Mathf.SmoothStep(0f, 1f, (time - 1.6f) / 1.8f);
        float bossX = Mathf.Lerp(0.64f, 0.82f, escape);
        MoveActor(rescueBoss, new Vector2(bossX, 0.64f));
        MoveActor(rescuer, new Vector2(Mathf.Lerp(0.18f, 0.53f, approach) - escape * 0.29f, 0.46f - escape * 0.13f));
        MoveActor(coworker, new Vector2(0.57f - escape * 0.24f, 0.59f - escape * 0.22f));
    }

    private static Vector2 ChasePosition(float time)
    {
        float angle = time * Mathf.PI * 0.5f;
        return new Vector2(0.50f + 0.32f * Mathf.Cos(angle), 0.50f + 0.23f * Mathf.Sin(angle));
    }

    private static void MoveActor(RectTransform actor, Vector2 position)
    {
        Vector2 size = new Vector2(0.09f, 0.12f);
        actor.anchorMin = position - size * 0.5f;
        actor.anchorMax = position + size * 0.5f;
    }

    private IEnumerator FallIn()
    {
        while (SceneLoadTransition.IsActive)
            yield return null;

        SetFallPose(1f, 0f);
        panel.gameObject.SetActive(true);
        yield return AnimateFall(entering: true);
        play.interactable = true;
        play.Select();
    }

    private IEnumerator FallOut(Action startMatch, Action<float> exitProgress)
    {
        play.interactable = false;
        EventSystem.current?.SetSelectedGameObject(null);
        yield return AnimateFall(entering: false, progress: exitProgress);
        gameObject.SetActive(false);
        Destroy(gameObject);
        startMatch();
    }

    private IEnumerator AnimateFall(bool entering, Action<float> progress = null)
    {
        const float duration = 0.42f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float t = Mathf.Clamp01(elapsed / duration);
            float fall = t * t;
            SetFallPose(entering ? 1f - fall : -fall, entering ? t : 1f - t);
            progress?.Invoke(t);
            yield return null;
        }
    }

    private void SetFallPose(float offset, float opacity)
    {
        panel.anchoredPosition = Vector2.up * (offset * screen.rect.height);
        backdrop.color = new Color(0f, 0f, 0f, 0.55f * opacity);
    }

    private static RectTransform Region(string name, Transform parent, float left, float bottom, float right, float top)
    {
        RectTransform rect = CreateRect(name, parent, Vector2.zero, Vector2.zero);
        SetRegion(rect, left, bottom, right, top);
        return rect;
    }

    private static void SetRegion(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
