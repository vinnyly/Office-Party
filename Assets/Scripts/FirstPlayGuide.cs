using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class FirstPlayGuide : OfficeMenuUI
{
    internal enum Game { AvoidTheBoss = 1, PaperToss = 2 }

    internal static readonly Color BossGlowColor = new Color(1f, 0.035f, 0.045f);
    private const float TravelSeconds = 0.85f;
    private const float BreathSeconds = 0.72f;
    private const int DefaultBreathCount = 3;
    private static int playedGames;

    private Camera view;
    private (Vector3 position, float orthographicSize) normalView;
    private RectTransform layer;
    private TMP_Text skipPrompt;
    private Material skipGlow;
    private RectTransform tooltip;
    private int lastSkipFrame = -1;
    private readonly List<(Component actor, CapturedPlayerOutline outline)> outlines = new();
    private GameObject gridGlow;
    private Material gridMaterial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession() => playedGames = 0;

    internal static bool TryBegin(Game game)
    {
        int flag = (int)game;
        if ((playedGames & flag) != 0)
            return false;

        playedGames |= flag;
        return true;
    }

    internal static FirstPlayGuide Create(Transform parent, Camera view)
    {
        RectTransform layer = CreateRect("First Play Guide", parent, Vector2.zero, Vector2.zero);
        layer.anchorMin = Vector2.zero;
        layer.anchorMax = Vector2.one;
        var guide = layer.gameObject.AddComponent<FirstPlayGuide>();
        guide.layer = layer;
        guide.view = view;
        guide.normalView = (view.transform.position, view.orthographicSize);
        guide.skipPrompt = guide.CreateSkipPrompt(layer, out guide.skipGlow);
        return guide;
    }

    internal IEnumerator ShowActors(Vector3 focus, float magnification, string message, Vector2 tooltipOffset,
        IReadOnlyList<Component> actors, Color? highlight = null, int breathCount = DefaultBreathCount,
        Action begin = null, Action<float> animate = null, float revealSeconds = 0f)
    {
        Vector3 forward = view.transform.forward;
        float depth = Vector3.Dot(focus - normalView.position, forward);
        float distance = view.orthographic ? depth : Mathf.Max(2.75f, depth / magnification);
        var framedView = (focus - forward * distance, normalView.orthographicSize / magnification);

        yield return ShowStep(framedView, focus, tooltipOffset, message, () =>
        {
            begin?.Invoke();
            foreach (Component actor in actors)
            {
                var outline = new CapturedPlayerOutline();
                outline.Show(actor);
                outlines.Add((actor, outline));
            }
        }, animate, revealSeconds, highlight, breathCount);
    }

    internal IEnumerator ShowGrid(BoardGrid grid)
    {
        Vector3 farEdge = grid.transform.position + Vector3.forward * (BoardGrid.Size * 0.5f * grid.cellSize);
        yield return ShowStep(normalView, farEdge, new Vector2(0f, 18f), "Move around and AVOID HIM",
            () => CreateGridGlow(grid));
    }

    internal IEnumerator ReturnToNormalView(IEnumerator beforeTravel)
    {
        skipPrompt.gameObject.SetActive(false);
        yield return beforeTravel;
        yield return MoveCamera(normalView, skippable: false);
    }

    internal void Close()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private IEnumerator ShowStep((Vector3 position, float orthographicSize) shot, Vector3 anchor, Vector2 offset,
        string message, Action begin, Action<float> animate = null, float revealSeconds = 0f,
        Color? highlight = null, int breathCount = DefaultBreathCount)
    {
        int previousSkipFrame = lastSkipFrame;
        yield return MoveCamera(shot, skippable: true);
        if (lastSkipFrame != previousSkipFrame || ConsumeSkip())
            yield break;

        begin();
        Vector2 size = new Vector2(message.Length <= 18 ? 216f : 360f, 66f);
        tooltip = CreateGuideTooltip(layer, message, size);
        PositionTooltip(anchor, offset);
        Color glowColor = highlight ?? (Color)OfficeUITheme.Amber;
        SetGlow(glowColor, 0f);

        float duration = revealSeconds + BreathSeconds * breathCount;
        for (float elapsed = 0f; elapsed < duration; elapsed += GuideDeltaTime)
        {
            if (ConsumeSkip())
                break;

            animate?.Invoke(elapsed);
            float breath = Mathf.Max(0f, elapsed - revealSeconds) / BreathSeconds;
            SetGlow(glowColor, 0.5f - 0.5f * Mathf.Cos(breath * 2f * Mathf.PI));
            yield return null;
        }

        ClearStep();
    }

    private bool ConsumeSkip()
    {
        if (lastSkipFrame == Time.frameCount || !SkipPressed())
            return false;

        lastSkipFrame = Time.frameCount;
        return true;
    }

    private static float GuideDeltaTime => Mathf.Min(Time.unscaledDeltaTime, 0.05f);

    private IEnumerator MoveCamera((Vector3 position, float orthographicSize) shot, bool skippable)
    {
        Vector3 from = view.transform.position;
        float startingSize = view.orthographicSize;
        if ((from - shot.position).sqrMagnitude < 0.0001f && Mathf.Approximately(startingSize, shot.orthographicSize))
            yield break;

        for (float elapsed = 0f; elapsed < TravelSeconds; elapsed += GuideDeltaTime)
        {
            if (skippable && ConsumeSkip())
                yield break;

            float progress = Mathf.SmoothStep(0f, 1f, elapsed / TravelSeconds);
            ApplyView(Vector3.Lerp(from, shot.position, progress), Mathf.Lerp(startingSize, shot.orthographicSize, progress));
            yield return null;
        }

        ApplyView(shot.position, shot.orthographicSize);
    }

    private void ApplyView(Vector3 position, float orthographicSize)
    {
        view.transform.position = position;
        view.orthographicSize = orthographicSize;
    }

    private void PositionTooltip(Vector3 anchor, Vector2 offset)
    {
        var screen = view.WorldToScreenPoint(anchor);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, null, out Vector2 point);
        Rect bounds = layer.rect;
        Vector2 padding = tooltip.sizeDelta * 0.5f + Vector2.one * 16f;
        tooltip.anchoredPosition = new Vector2(
            Mathf.Clamp(point.x + offset.x, bounds.xMin + padding.x, bounds.xMax - padding.x),
            Mathf.Clamp(point.y + offset.y, bounds.yMin + padding.y, bounds.yMax - padding.y));
    }

    private void CreateGridGlow(BoardGrid grid)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return;

        gridGlow = new GameObject("Guide Grid Glow");
        gridGlow.transform.SetParent(grid.transform, false);
        gridMaterial = new Material(shader);
        float radius = grid.cellSize * 0.47f;
        for (int y = 0; y < BoardGrid.Size; y++)
        for (int x = 0; x < BoardGrid.Size; x++)
        {
            var cell = new Vector2Int(x, y);
            if (!grid.IsWalkable(cell))
                continue;

            var tile = new GameObject("Walkable Cell Glow");
            tile.transform.SetParent(gridGlow.transform, false);
            tile.transform.position = grid.CellToWorld(cell) + Vector3.up * 0.06f;
            var line = tile.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 4;
            line.SetPositions(new[] { new Vector3(-radius, 0f, -radius), new Vector3(-radius, 0f, radius),
                new Vector3(radius, 0f, radius), new Vector3(radius, 0f, -radius) });
            line.widthMultiplier = grid.cellSize * 0.055f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = gridMaterial;
        }
    }

    private void SetGlow(Color glowColor, float intensity)
    {
        Color light = glowColor * Mathf.Lerp(0.35f, 2.4f, intensity);
        light.a = Mathf.Lerp(0.15f, 1f, intensity);
        foreach (var (actor, outline) in outlines)
        {
            outline.Show(actor);
            outline.SetAppearance(light, Mathf.Lerp(1f, 7f, intensity));
        }

        if (gridMaterial != null)
            gridMaterial.color = light;
    }

    private void ClearStep()
    {
        if (tooltip != null)
        {
            tooltip.gameObject.SetActive(false);
            Destroy(tooltip.gameObject);
            tooltip = null;
        }

        foreach (var (_, outline) in outlines)
            outline.Dispose();
        outlines.Clear();

        if (gridGlow != null)
        {
            gridGlow.SetActive(false);
            Destroy(gridGlow);
        }
        if (gridMaterial != null)
            Destroy(gridMaterial);
        gridGlow = null;
        gridMaterial = null;
    }

    private void Update() => PulseSkipPrompt(skipGlow);

    private void OnDisable()
    {
        ClearStep();
        if (view != null)
            ApplyView(normalView.position, normalView.orthographicSize);
    }
}
