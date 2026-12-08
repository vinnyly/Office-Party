using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class DanceLanes : OfficeMenuUI
{
    private const float KeySize = 42f;
    private const float NoteScale = 0.8f;
    private const float PulseSeconds = 0.11f;
    private const float HitEffectSeconds = 0.20f;
    private static readonly string[] Letters = { "A", "S", "W", "D" };
    private static readonly string[] Arrows = { "←", "↓", "↑", "→" };
    private static readonly string[] FaceButtons = { "X", "A", "Y", "B" };
    private static readonly Color32[] LaneColors =
    {
        new Color32(178, 129, 246, 255), new Color32(89, 195, 245, 255),
        new Color32(114, 222, 148, 255), new Color32(251, 132, 121, 255)
    };

    private readonly RectTransform[] targets = new RectTransform[4];
    private readonly double[] pressedAt =
        { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity };
    private readonly bool[] pulsing = new bool[4];
    private readonly int[] firstVisible = new int[4];
    private readonly int[] visibleNotes = new int[4];
    private readonly HashSet<int>[] hitNotes =
        { new HashSet<int>(), new HashSet<int>(), new HashSet<int>(), new HashSet<int>() };
    private readonly List<RectTransform>[] notes =
        { new List<RectTransform>(), new List<RectTransform>(), new List<RectTransform>(), new List<RectTransform>() };
    private readonly List<HitEffect> effects = new List<HitEffect>();

    private sealed class HitEffect
    {
        internal int lane;
        internal Image face;
        internal CanvasGroup opacity;
        internal double startedAt;
    }
    private string[] labels;
    private bool useArrows;
    private TMP_Text feedback;
    private TMP_Text celebration;
    private TMP_Text scoreLabel;
    private double feedbackUntil;
    private RectTransform row;
    private RectTransform noteLayer;
    private RectTransform hitLayer;
    private int displayedPoints;
    private float laneStep;
    private float scrollSpeed;
    private float bottom;
    private Material noteFinish;

    internal static (string key, Color32 color) KeyboardNote(int lane) => (Letters[lane], LaneColors[lane]);

    internal void Build(RectTransform hud, int number, float scoreX, PlayerControlMode mode, Sprite outline, Sprite fill,
        DanceScore score, Material noteFinish)
    {
        row = (RectTransform)transform;
        row.SetAsFirstSibling();
        labels = mode switch
        {
            PlayerControlMode.Wasd => Letters,
            PlayerControlMode.RemoteGamepad => FaceButtons,
            _ => Arrows
        };
        useArrows = labels == Arrows;
        roundedSquareSprite = fill;
        this.noteFinish = noteFinish;
        for (int lane = 0; lane < targets.Length; lane++)
        {
            RectTransform target = Key("Target", lane, outline, Color.white, row, Color.white);
            AddContrastOutline(target, 1.25f);
            if (useArrows)
                AddContrastOutline((RectTransform)target.GetChild(0), 1.25f);
            else
                target.GetComponentInChildren<TMP_Text>().fontStyle = FontStyles.Bold;
            targets[lane] = target;
            firstVisible[lane] = score.next[lane];
        }
        noteLayer = CreateRect("Falling Notes", row, Vector2.zero, Vector2.zero);
        feedback = CreateText("Timing", row, new Vector2(0f, -38f), new Vector2(210f, 29f), 19f);
        feedback.text = "";
        hitLayer = CreateRect("Hit Effects", row, Vector2.zero, Vector2.zero);
        celebration = CreateText("Super Dance", row, new Vector2(0f, -67f), new Vector2(210f, 30f), 23f);
        OfficeUITheme.StyleText(celebration, isTitle: true);
        celebration.color = new Color32(255, 229, 48, 255);
        celebration.gameObject.SetActive(false);
        scoreLabel = CreatePlayerScore(hud, number, scoreX, 90f);
        scoreLabel.SetText("0");
    }

    private static void AddContrastOutline(RectTransform rect, float width)
    {
        Outline contrast = rect.gameObject.AddComponent<Outline>();
        contrast.effectColor = new Color(0f, 0f, 0f, 0.95f);
        contrast.effectDistance = new Vector2(width, -width);
    }

    internal void ShowCelebration(string message)
    {
        celebration.text = message ?? "";
        celebration.gameObject.SetActive(message != null);
    }

    private RectTransform Key(string kind, int lane, Sprite sprite, Color color, RectTransform parent,
        Color? labelColor = null)
    {
        RectTransform rect = CreateRect(kind + " " + labels[lane], parent, Vector2.zero, Vector2.one * KeySize);
        Image key = rect.gameObject.AddComponent<Image>();
        key.sprite = sprite;
        key.color = color;
        key.raycastTarget = false;
        if (useArrows)
        {
            var arrow = CreateRect("Arrow", rect, Vector2.zero, new Vector2(23f, 21f));
            arrow.localRotation = Quaternion.Euler(0f, 0f, lane switch { 0 => 180f, 1 => -90f, 2 => 90f, _ => 0f });
            DanceArrow glyph = arrow.gameObject.AddComponent<DanceArrow>();
            glyph.raycastTarget = false;
            glyph.color = labelColor ?? Color.white;
            Shadow shadow = arrow.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(1f, -1f);
        }
        else
        {
            TMP_Text label = CreateText("Key", rect, Vector2.zero, rect.sizeDelta, 27f);
            label.text = labels[lane];
            if (labelColor.HasValue) label.color = labelColor.Value;
        }
        return rect;
    }

    internal void Judge(DanceScore score, string judgement, double time)
    {
        if (displayedPoints != score.Points)
        {
            displayedPoints = score.Points;
            scoreLabel.SetText("{0}", displayedPoints);
        }
        feedback.text = score.Streak > 1 ? $"{judgement}  ×{score.Streak}" : judgement;
        feedbackUntil = time + 0.6;
    }

    internal void SetLayout(Vector2 position, Rect viewport, float size, float gap, double lead)
    {
        if (row.anchoredPosition != position) row.anchoredPosition = position;
        float scale = size / KeySize;
        Vector3 rowScale = Vector3.one * scale;
        if (row.localScale != rowScale) row.localScale = rowScale;
        float step = (size + gap) / scale;
        if (laneStep != step)
        {
            laneStep = step;
            for (int lane = 0; lane < targets.Length; lane++)
                targets[lane].anchoredPosition = new Vector2(LaneX(lane), 0f);
        }
        scrollSpeed = Mathf.Max(size, viewport.yMax + size - position.y) / (scale * (float)lead);
        bottom = (viewport.yMin - size - position.y) / scale;
    }

    private float LaneX(int lane) => (lane - 1.5f) * laneStep;

    private float NoteY(double noteTime, double time) => (float)(noteTime - time) * scrollSpeed;

    internal bool HasOffTimingNote(DanceChart chart, int lane, double visualTime, double lead)
    {
        const float noteHeight = KeySize * NoteScale;
        const float touchingDistance = (KeySize + noteHeight) * 0.5f;
        const float nearDistance = touchingDistance + noteHeight;
        double lookaround = nearDistance / (double)scrollSpeed;
        double lastTime = visualTime + System.Math.Min(lookaround, lead);
        List<double> beats = chart.lanes[lane];
        int first = beats.BinarySearch(visualTime - lookaround);
        if (first < 0) first = ~first;

        bool nearby = false;
        for (int i = Mathf.Max(first, firstVisible[lane]); i < beats.Count && beats[i] <= lastTime; i++)
        {
            if (hitNotes[lane].Contains(i)) continue;
            float y = NoteY(beats[i], visualTime);
            if (y < bottom) continue;
            float distance = Mathf.Abs(y);
            if (distance <= touchingDistance) return false;
            nearby |= distance <= nearDistance;
        }
        return nearby;
    }

    internal void PressKey(int lane, double time) => pressedAt[lane] = time;

    internal void ShowHit(int lane, int index, double noteTime, double pressedTime, double now, bool perfect)
    {
        hitNotes[lane].Add(index);
        HitEffect effect = null;
        foreach (HitEffect candidate in effects)
        {
            if (candidate.lane != lane || candidate.face.gameObject.activeSelf) continue;
            effect = candidate;
            break;
        }
        if (effect == null)
        {
            RectTransform key = Key("Hit", lane, roundedSquareSprite, Color.white, hitLayer, Color.black);
            effect = new HitEffect
            {
                lane = lane, face = key.GetComponent<Image>(), opacity = key.gameObject.AddComponent<CanvasGroup>()
            };
            effects.Add(effect);
        }
        effect.startedAt = now;
        effect.face.color = perfect ? new Color32(255, 229, 48, 255) : Color.white;
        effect.opacity.alpha = 1f;
        effect.face.rectTransform.anchoredPosition = new Vector2(LaneX(lane), NoteY(noteTime, pressedTime));
        effect.face.rectTransform.localScale = Vector3.one * NoteScale;
        effect.face.gameObject.SetActive(true);
    }

    internal bool Render(DanceChart chart, double time, double visualTime, double lead)
    {
        bool hasNotes = false;
        if (time > feedbackUntil && feedback.text.Length != 0) feedback.text = "";
        if (celebration.gameObject.activeSelf)
            celebration.rectTransform.localRotation = OfficeButtonMotion.SwayRotation(Time.unscaledTime);
        for (int lane = 0; lane < targets.Length; lane++)
        {
            float x = LaneX(lane);
            float pulse = Mathf.Clamp01((float)((time - pressedAt[lane]) / PulseSeconds));
            if (pulse < 1f || pulsing[lane])
                targets[lane].localScale = Vector3.one * Mathf.Lerp(1.20f, 1f, pulse);
            pulsing[lane] = pulse < 1f;
            List<RectTransform> pool = notes[lane];
            int visible = 0;
            List<double> beats = chart.lanes[lane];
            while (firstVisible[lane] < beats.Count && NoteY(beats[firstVisible[lane]], visualTime) < bottom)
                hitNotes[lane].Remove(firstVisible[lane]++);

            for (int i = firstVisible[lane]; i < beats.Count && beats[i] <= visualTime + lead; i++)
            {
                if (hitNotes[lane].Contains(i)) continue;
                if (visible == pool.Count)
                {
                    RectTransform falling = Key("Note", lane, roundedSquareSprite, LaneColors[lane], noteLayer, Color.black);
                    falling.GetComponent<Image>().material = noteFinish;
                    falling.localScale = Vector3.one * NoteScale;
                    pool.Add(falling);
                }
                RectTransform note = pool[visible];
                if (visible >= visibleNotes[lane] && !note.gameObject.activeSelf) note.gameObject.SetActive(true);
                note.anchoredPosition = new Vector2(x, NoteY(beats[i], visualTime));
                visible++;
            }
            for (int i = visible; i < visibleNotes[lane]; i++) pool[i].gameObject.SetActive(false);
            visibleNotes[lane] = visible;
            hasNotes |= visible > 0;
        }
        foreach (HitEffect effect in effects)
        {
            if (!effect.face.gameObject.activeSelf) continue;
            float progress = Mathf.Clamp01((float)((time - effect.startedAt) / HitEffectSeconds));
            if (progress >= 1f)
            {
                effect.face.gameObject.SetActive(false);
                continue;
            }
            effect.opacity.alpha = 1f - progress;
            effect.face.rectTransform.localScale = Vector3.one * Mathf.Lerp(NoteScale, 1.15f, progress);
            hasNotes = true;
        }
        return hasNotes;
    }
}

// Draw the direction explicitly because the office UI font has no arrow glyphs.
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class DanceArrow : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        float w = rect.width * 0.5f;
        float h = rect.height * 0.5f;
        mesh.AddVert(new Vector2(-w, -h * 0.22f), color, Vector2.zero);
        mesh.AddVert(new Vector2(-w, h * 0.22f), color, Vector2.zero);
        mesh.AddVert(new Vector2(0f, h * 0.22f), color, Vector2.zero);
        mesh.AddVert(new Vector2(0f, -h * 0.22f), color, Vector2.zero);
        mesh.AddVert(new Vector2(0f, h), color, Vector2.zero);
        mesh.AddVert(new Vector2(w, 0f), color, Vector2.zero);
        mesh.AddVert(new Vector2(0f, -h), color, Vector2.zero);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(2, 3, 0);
        mesh.AddTriangle(4, 5, 6);
    }
}
