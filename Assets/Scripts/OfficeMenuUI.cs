using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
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
    protected readonly List<Object> generatedAssets = new List<Object>();
    private RectTransform pauseCard;
    private RectTransform gameSelectCard;
    private Button gameSelectButton;
    private MasterVolumeDial pauseVolume;
    private static Sprite volumeFace;
    private static Sprite volumeRing;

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

    protected GameObject CreatePauseMenu(Transform parent, UnityAction nextGame, UnityAction playerSelect,
        UnityAction mainMenu, UnityAction<string> loadGame, out Button next, string primaryLabel = "Next Game")
    {
        RectTransform root = CreateRect("Pause Menu", parent, Vector2.zero, Vector2.zero);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
        pauseVolume = CreateMasterVolumeDial(root, bottomRight: false);

        pauseCard = CreatePauseCard(root, "Pause Card", "Paused", 422f);
        gameSelectCard = CreatePauseCard(root, "Game Select Card", "Game Select");
        next = CreateButton(primaryLabel, pauseCard, 90f, 360f, 50f, nextGame, out _);
        Button restart = AddPauseOption("Restart", pauseCard, 34f, () => loadGame(root.gameObject.scene.name));

        Button boss = AddPauseOption("Avoid the Boss", gameSelectCard, 62f, () => loadGame("Minigame 1"));
        Button basketball = AddPauseOption("Trash Basketball", gameSelectCard, 6f, () => loadGame("Minigame 2"));
        Button dance = AddPauseOption("Dance Battle", gameSelectCard, -50f, () => loadGame("Minigame 3"));
        Button back = AddPauseOption("Back", gameSelectCard, -106f, () => BackFromGameSelect());
        SetVerticalNavigation(pauseVolume, boss, basketball, dance, back);
        gameSelectCard.gameObject.SetActive(false);

        gameSelectButton = AddPauseOption("Game Select", pauseCard, -22f, () =>
        {
            pauseCard.gameObject.SetActive(false);
            gameSelectCard.gameObject.SetActive(true);
            pauseVolume.SetReturnTarget(boss);
            boss.Select();
        });
        Button select = AddPauseOption("Player Select", pauseCard, -78f, playerSelect);
        Button menu = AddPauseOption("Main Menu", pauseCard, -134f, mainMenu);
        SetVerticalNavigation(pauseVolume, next, restart, gameSelectButton, select, menu);
        pauseVolume.SetReturnTarget(next);
        root.gameObject.SetActive(false);
        return root.gameObject;
    }

    protected bool BackFromGameSelect()
    {
        if (gameSelectCard == null || !gameSelectCard.gameObject.activeSelf) return false;
        gameSelectCard.gameObject.SetActive(false);
        pauseCard.gameObject.SetActive(true);
        pauseVolume.SetReturnTarget(gameSelectButton);
        gameSelectButton.Select();
        return true;
    }

    private static RectTransform CreatePauseCard(Transform parent, string name, string title, float height = 366f)
    {
        RectTransform card = CreateRect(name, parent, Vector2.zero, new Vector2(420f, height));
        OfficeUITheme.StylePanel(card.gameObject.AddComponent<Image>(), 6);
        CreateText("Title", card, new Vector2(0f, height * 0.5f - 50f), new Vector2(380f, 64f), 54f).text = title;
        return card;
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

    internal static MasterVolumeDial CreateMasterVolumeDial(Transform parent, bool bottomRight)
    {
        RectTransform root = CreateRect("Master Volume", parent, Vector2.zero, new Vector2(136f, 116f));
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, bottomRight ? 0f : 0.5f);
        root.anchoredPosition = bottomRight ? new Vector2(-20f, 14f) : new Vector2(-24f, 0f);
        CreateText("Label", root, new Vector2(0f, 45f), new Vector2(136f, 26f), 18f).text = "Master Volume";

        if (volumeFace == null) volumeFace = MakeRoundedRectSprite(64, 32f);
        if (volumeRing == null) volumeRing = MakeRoundedRectSprite(64, 32f, 4f);
        RectTransform knob = CreateRect("Volume Dial", root, new Vector2(0f, -8f), new Vector2(88f, 88f));
        Image face = knob.gameObject.AddComponent<Image>();
        face.sprite = volumeFace;
        face.color = new Color32(24, 24, 24, 250);
        MasterVolumeDial dial = knob.gameObject.AddComponent<MasterVolumeDial>();
        dial.targetGraphic = face;
        ColorBlock colors = dial.colors;
        colors.normalColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = new Color(1f, 1f, 1f, 1f);
        colors.colorMultiplier = 2f;
        dial.colors = colors;

        Image AddRing(string name, Color color)
        {
            var rect = CreateRect(name, knob, Vector2.zero, new Vector2(82f, 82f));
            rect.localRotation = Quaternion.Euler(0f, 0f, -45f);
            Image ring = rect.gameObject.AddComponent<Image>();
            ring.sprite = volumeRing;
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Bottom;
            ring.fillAmount = MasterVolumeDial.Sweep / 360f;
            ring.color = color;
            ring.raycastTarget = false;
            return ring;
        }

        AddRing("Volume Track", new Color32(120, 120, 120, 255));
        Image fill = AddRing("Volume Level", OfficeUITheme.Amber);
        RectTransform pointer = CreateRect("Pointer", knob, Vector2.zero, Vector2.zero);
        Image mark = CreateRect("Mark", pointer, new Vector2(0f, 28f), new Vector2(3f, 9f)).gameObject.AddComponent<Image>();
        mark.color = OfficeUITheme.Ink;
        mark.raycastTarget = false;
        TMP_Text percent = CreateText("Percent", knob, Vector2.zero, new Vector2(58f, 26f), 20f);
        dial.Bind(fill, pointer, percent);
        return dial;
    }

    protected Sprite CreateRoundedRectSprite(int size, float radius, float strokeWidth = 0f)
    {
        Sprite sprite = MakeRoundedRectSprite(size, radius, strokeWidth);
        generatedAssets.Add(sprite.texture);
        generatedAssets.Add(sprite);
        return sprite;
    }

    internal static Sprite MakeRoundedRectSprite(int size, float radius, float strokeWidth = 0f)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float half = size * 0.5f;
        float innerHalf = half - radius;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float py = Mathf.Abs(y + 0.5f - half) - innerHalf;

            for (int x = 0; x < size; x++)
            {
                float px = Mathf.Abs(x + 0.5f - half) - innerHalf;
                float outside = Mathf.Sqrt(
                    Mathf.Max(px, 0f) * Mathf.Max(px, 0f) +
                    Mathf.Max(py, 0f) * Mathf.Max(py, 0f)
                );

                float inside = Mathf.Min(Mathf.Max(px, py), 0f);
                float signedDist = outside + inside - radius;
                float alpha = Mathf.Clamp01(0.5f - signedDist);
                if (strokeWidth > 0f)
                    alpha *= Mathf.Clamp01(0.5f + signedDist + strokeWidth);

                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        float border = Mathf.Ceil(radius);
        Sprite sprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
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
