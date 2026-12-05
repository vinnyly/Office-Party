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

    protected Sprite CreateRoundedRectSprite(int size, float radius)
    {
        Sprite sprite = MakeRoundedRectSprite(size, radius);
        generatedAssets.Add(sprite.texture);
        generatedAssets.Add(sprite);
        return sprite;
    }

    internal static Sprite MakeRoundedRectSprite(int size, float radius)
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
