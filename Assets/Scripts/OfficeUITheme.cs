using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class OfficeUITheme
{
    internal static readonly Color32 Ink = new Color32(242, 240, 239, 255);
    internal static readonly Color32 Amber = new Color32(255, 184, 56, 255);
    private static readonly Color32 Panel = new Color32(17, 17, 17, 255);
    private static readonly Color32 Line = new Color32(20, 20, 20, 255);

    private static TMP_FontAsset bodyFont;
    private static TMP_FontAsset titleFont;
    private static Material bodyShadow;
    private static Material titleShadow;
    private static Sprite panelSprite;
    private static Sprite lineSprite;
    private static Sprite mainPlaySprite;

    internal static TMP_FontAsset BodyFont => LoadFont(ref bodyFont, "Ubuntu-Medium");

    private static TMP_FontAsset LoadFont(ref TMP_FontAsset asset, string name)
    {
        if (asset == null)
        {
            Font source = Resources.Load<Font>("UIFonts/" + name);
            asset = source != null ? TMP_FontAsset.CreateFontAsset(source) : TMP_Settings.defaultFontAsset;
        }
        return asset;
    }

    internal static void StyleText(TMP_Text text, bool isTitle = false, bool isButton = false)
    {
        TMP_FontAsset font = isTitle ? LoadFont(ref titleFont, "BBHBogle-Regular") : BodyFont;
        if (font != null)
        {
            text.font = font;
            text.fontSharedMaterial = isTitle
                ? ShadowMaterial(font, ref titleShadow)
                : ShadowMaterial(font, ref bodyShadow);
        }
        text.fontStyle = isButton ? FontStyles.UpperCase : FontStyles.Normal;
        text.color = isButton ? Color.white : (Color)Ink;
    }

    private static Material ShadowMaterial(TMP_FontAsset font, ref Material material)
    {
        if (material == null)
        {
            material = new Material(font.material);
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.9f));
            material.SetFloat("_UnderlayOffsetX", 0.65f);
            material.SetFloat("_UnderlayOffsetY", -0.65f);
            material.SetFloat("_UnderlaySoftness", 0.2f);
        }
        return material;
    }

    internal static void StyleButton(Button button)
    {
        OfficeSounds.AddButtonClick(button);
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = Color.white;
        colors.selectedColor = Color.white;
        colors.pressedColor = new Color(0.82f, 0.82f, 0.82f);
        button.colors = colors;
        foreach (TMP_Text label in button.GetComponentsInChildren<TMP_Text>(true))
            StyleText(label, isButton: true);
        button.GetComponent<OfficeButtonMotion>().SetBackground(Amber);
    }

    internal static void StyleWhiteResultButton(Button button, TMP_Text label)
    {
        SetButtonBackground(button.image, Color.white);
        label.color = Color.black;

        ColorBlock colors = button.colors;
        colors.selectedColor = Amber;
        colors.pressedColor = Amber;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.Vertical };
    }

    internal static void SetButtonBackground(Image image, Color color)
    {
        image.GetComponent<OfficeButtonMotion>().SetBackground(color);
    }

    internal static void RoundMainPlayButton(Image image)
    {
        if (mainPlaySprite == null)
            mainPlaySprite = OfficeMenuUI.MakeRoundedRectSprite(48, 20f);
        image.sprite = mainPlaySprite;
        image.type = Image.Type.Sliced;
    }

    internal static void StylePanel(Image image, int lineCount)
    {
        if (panelSprite == null)
            panelSprite = OfficeMenuUI.MakeRoundedRectSprite(32, 10f);
        if (lineSprite == null)
            lineSprite = OfficeMenuUI.MakeRoundedRectSprite(12, 4f);

        image.sprite = panelSprite;
        image.type = Image.Type.Sliced;
        image.color = Panel;

        const float verticalPadding = 0.02f;
        for (int i = 0; i < lineCount; i++)
        {
            var line = new GameObject("Scan Line", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)line.transform;
            rect.SetParent(image.transform, false);
            rect.SetSiblingIndex(i);
            float y = Mathf.Lerp(verticalPadding, 1f - verticalPadding, (i + 0.5f) / lineCount);
            rect.anchorMin = new Vector2(0f, y);
            rect.anchorMax = new Vector2(1f, y);
            rect.sizeDelta = new Vector2(-20f, 3f);

            Image stripe = line.GetComponent<Image>();
            stripe.sprite = lineSprite;
            stripe.type = Image.Type.Sliced;
            stripe.pixelsPerUnitMultiplier = 4f;
            stripe.color = Line;
            stripe.raycastTarget = false;
        }
    }
}
