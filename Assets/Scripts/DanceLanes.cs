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
    private const float DuelCountdownPulseSeconds = 0.24f;
    private const float DuelOutlineStartScale = 3f;
    private static readonly Color DuelHighlight = new Color32(255, 235, 38, 255);
    internal static readonly Color BossColor = new Color32(243, 192, 118, 255);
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
    private readonly List<Image>[] notes =
        { new List<Image>(), new List<Image>(), new List<Image>(), new List<Image>() };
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
    private Sprite bossLogo;
    private Material bossLogoMaterial;
    private RectTransform feedbackRow;
    private TMP_Text feedback;
    private TMP_Text streakLabel;
    private RectTransform streakFlame;
    private TMP_Text countdown;
    private int countdownSeconds;
    private bool duelMode;
    private RectTransform duelPanel;
    private readonly Graphic[] duelGlyphs = new Graphic[DuelRound.KeyCount];
    private readonly Image[] duelKeyBorders = new Image[DuelRound.KeyCount];
    private readonly Image[] duelOutlines = new Image[DuelRound.KeyCount];
    private TMP_Text celebration;
    private TMP_Text scoreLabel;
    private double feedbackUntil;
    private RectTransform row;
    private RectTransform noteLayer;
    private RectTransform hitLayer;
    private RectTransform feverPanel;
    private RectTransform feverBanner;
    private RectTransform feverControls;
    private CanvasGroup feverBannerOpacity;
    private CanvasGroup feverBurst;
    private readonly RectTransform[] feverFragments = new RectTransform[12];
    private Material feverRainbow;
    private int displayedPoints;
    private float laneStep;
    private float scrollSpeed;
    private float bottom;
    private Material noteFinish;

    internal static (string key, Color32 color) KeyboardNote(int lane) => (Letters[lane], LaneColors[lane]);

    internal void Build(RectTransform hud, int number, float scoreX, PlayerControlMode mode, Sprite outline, Sprite fill,
        DanceScore score, Material noteFinish, Sprite feverOutline, Material feverRainbow)
    {
        row = (RectTransform)transform;
        row.SetAsFirstSibling();
        labels = mode switch
        {
            PlayerControlMode.Wasd => Letters,
            PlayerControlMode.RemoteGamepad => FaceButtons,
            _ => Arrows
        };
        bool boss = number == 0;
        useArrows = boss || labels == Arrows;
        if (boss)
        {
            bossLogo = Resources.Load<Sprite>("Logo");
            Shader silhouette = Resources.Load<Shader>("DanceBossKey");
            if (bossLogo != null && silhouette != null)
            {
                bossLogoMaterial = new Material(silhouette);
                generatedAssets.Add(bossLogoMaterial);
            }
        }
        roundedSquareSprite = fill;
        this.noteFinish = noteFinish;
        this.feverRainbow = feverRainbow;
        for (int lane = 0; lane < targets.Length; lane++)
        {
            RectTransform target = Key("Target", lane, outline, Color.white, row, Color.white);
            AddContrastOutline(target, 1.25f);
            if (bossLogoMaterial == null)
            {
                if (useArrows)
                    AddContrastOutline((RectTransform)target.GetChild(0), 1.25f);
                else
                    target.GetComponentInChildren<TMP_Text>().fontStyle = FontStyles.Bold;
            }
            targets[lane] = target;
            firstVisible[lane] = score.next[lane];
        }
        noteLayer = CreateRect("Falling Notes", row, Vector2.zero, Vector2.zero);
        feedbackRow = CreateRect("Hit Feedback", row, new Vector2(0f, -38f), new Vector2(210f, 29f));
        feedback = CreateText("Timing", feedbackRow, Vector2.zero, feedbackRow.sizeDelta, 19f);
        streakLabel = CreateText("Streak", feedbackRow, Vector2.zero, new Vector2(80f, 29f), 19f);
        streakLabel.color = Color.white;
        streakFlame = CreateRect("Streak Flame", streakLabel.rectTransform, Vector2.zero, new Vector2(12f, 19f));
        streakFlame.gameObject.AddComponent<DanceStreakFlame>().raycastTarget = false;
        ClearFeedback();
        hitLayer = CreateRect("Hit Effects", row, Vector2.zero, Vector2.zero);
        celebration = CreateText("Super Dance", row, new Vector2(0f, -67f), new Vector2(210f, 30f), 23f);
        OfficeUITheme.StyleText(celebration, isTitle: true);
        celebration.color = new Color32(255, 229, 48, 255);
        celebration.gameObject.SetActive(false);
        BuildFeverPanel(outline, feverOutline);
        countdown = CreateText("Countdown", row, Vector2.zero, new Vector2(100f, 52f), 42f);
        countdown.fontStyle = FontStyles.Bold;
        countdown.gameObject.SetActive(false);
        BuildDuelPanel(outline);
        if (!boss)
        {
            scoreLabel = CreatePlayerScore(hud, number, scoreX, 90f);
            displayedPoints = score.Points;
            scoreLabel.SetText("{0}", displayedPoints);
        }
    }

    private void BuildFeverPanel(Sprite keyOutline, Sprite longOutline)
    {
        float width = longOutline.rect.width * KeySize / longOutline.rect.height;
        Vector2 size = new Vector2(width, KeySize);
        feverPanel = CreateRect("Fever Mode", row, Vector2.zero, Vector2.zero);
        feverBanner = CreateRect("Banner", feverPanel, Vector2.zero, size);
        feverBannerOpacity = feverBanner.gameObject.AddComponent<CanvasGroup>();
        Image background = feverBanner.gameObject.AddComponent<Image>();
        background.sprite = roundedSquareSprite;
        background.type = Image.Type.Sliced;
        background.pixelsPerUnitMultiplier = roundedSquareSprite.rect.height / KeySize;
        background.color = new Color32(26, 13, 38, 255);
        background.raycastTarget = false;

        RectTransform border = CreateRect("Rainbow Outline", feverBanner, Vector2.zero, size);
        Image rainbow = border.gameObject.AddComponent<Image>();
        rainbow.sprite = longOutline;
        rainbow.material = feverRainbow;
        rainbow.raycastTarget = false;
        TMP_Text heading = CreateText("Fever Label", feverBanner, Vector2.zero, size, 23f);
        heading.fontStyle = FontStyles.Bold;
        heading.text = "FEVER MODE";

        feverControls = CreateRect("Fever Controls", feverPanel, Vector2.zero, Vector2.zero);
        AddFeverControl("Select", -37f, width, keyOutline, 0, 3);
        AddFeverControl("Do Dirty", -67f, width, keyOutline, 2);

        RectTransform fragments = CreateRect("Outline Burst", feverPanel, Vector2.zero, Vector2.zero);
        feverBurst = fragments.gameObject.AddComponent<CanvasGroup>();
        for (int i = 0; i < feverFragments.Length; i++)
        {
            RectTransform shard = CreateRect("Outline Fragment", fragments, Vector2.zero, new Vector2(15f, 4f));
            Image image = shard.gameObject.AddComponent<Image>();
            image.sprite = roundedSquareSprite;
            image.material = feverRainbow;
            image.raycastTarget = false;
            feverFragments[i] = shard;
        }
        feverPanel.gameObject.SetActive(false);
    }

    private void AddFeverControl(string action, float y, float width, Sprite outline, int firstLane, int secondLane = -1)
    {
        float x = -width * 0.5f + 15f;
        AddFeverKey(firstLane, outline, new Vector2(x, y));
        if (secondLane >= 0) AddFeverKey(secondLane, outline, new Vector2(x + 30f, y));
        TMP_Text label = CreateText(action, feverControls, new Vector2(0f, y), new Vector2(width - 12f, 26f), 19f);
        label.alignment = TextAlignmentOptions.Right;
        label.text = action;
    }

    private void AddFeverKey(int lane, Sprite outline, Vector2 position)
    {
        RectTransform key = Key("Fever Control", lane, outline, Color.white, feverControls);
        key.anchoredPosition = position;
        key.localScale = Vector3.one * 0.62f;
        AddContrastOutline(key, 1.25f);
    }

    internal void ShowFever()
    {
        foreach (RectTransform target in targets) target.gameObject.SetActive(false);
        feverBanner.localScale = Vector3.one;
        feverBannerOpacity.alpha = 1f;
        feverBurst.gameObject.SetActive(false);
        feverControls.gameObject.SetActive(true);
        feedbackRow.anchoredPosition = new Vector2(0f, -96f);
        celebration.rectTransform.anchoredPosition = new Vector2(0f, -122f);
        feverPanel.gameObject.SetActive(true);
    }

    internal void HideFeverControls() => feverControls.gameObject.SetActive(false);

    internal void AnimateFeverBurst(float progress)
    {
        feverBanner.localScale = Vector3.one * (1f + progress * 0.22f);
        feverBannerOpacity.alpha = 1f - Mathf.Clamp01(progress * 2.5f);
        feverBurst.gameObject.SetActive(true);
        feverBurst.alpha = 1f - progress;
        float travel = 1f - (1f - progress) * (1f - progress);
        for (int i = 0; i < feverFragments.Length; i++)
        {
            float angle = (i + 0.5f) * Mathf.PI * 2f / feverFragments.Length;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            RectTransform fragment = feverFragments[i];
            Vector2 edge = Vector2.Scale(direction, feverBanner.sizeDelta * 0.5f);
            fragment.anchoredPosition = edge + direction * (24f + i % 3 * 11f) * travel;
            fragment.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg + progress * (i % 2 == 0 ? 110f : -110f));
            fragment.localScale = Vector3.one * (1f - progress * 0.65f);
        }
    }

    internal void HideFever()
    {
        feverPanel.gameObject.SetActive(false);
        ShowNormalTargets();
        feedbackRow.anchoredPosition = new Vector2(0f, -38f);
        celebration.rectTransform.anchoredPosition = new Vector2(0f, -67f);
    }

    internal void SetCountdown(int seconds)
    {
        if (countdownSeconds == seconds) return;
        bool show = seconds > 0;
        bool wasShowing = countdownSeconds > 0;
        countdownSeconds = seconds;
        countdown.rectTransform.localScale = Vector3.one;
        if (show != wasShowing)
        {
            ShowNormalTargets();
            countdown.gameObject.SetActive(show);
            ClearFeedback();
        }
        if (show) countdown.SetText("{0}", seconds);
    }

    internal void SetDuelCountdown(double remaining)
    {
        int seconds = Mathf.CeilToInt((float)remaining);
        SetCountdown(seconds);
        float progress = Mathf.Clamp01((float)((seconds - remaining) / DuelCountdownPulseSeconds));
        float scale = 1f + Mathf.Sin(progress * Mathf.PI) * 0.28f;
        countdown.rectTransform.localScale = Vector3.one * scale;
    }

    private void ShowNormalTargets()
    {
        bool show = countdownSeconds == 0 && !duelMode && !feverPanel.gameObject.activeSelf;
        foreach (RectTransform target in targets) target.gameObject.SetActive(show);
    }

    internal void SetDuelMode(bool active)
    {
        duelMode = active;
        HideFever();
        duelPanel.gameObject.SetActive(false);
        noteLayer.gameObject.SetActive(!active);
        hitLayer.gameObject.SetActive(!active);
        feedbackRow.gameObject.SetActive(!active);
        ClearFeedback();
        if (active) ShowCelebration(null);
    }

    private void BuildDuelPanel(Sprite outline)
    {
        const float step = 44f;
        duelPanel = CreateRect("Duel Keys", row, Vector2.zero,
            new Vector2(step * DuelRound.KeyCount + 12f, 54f));
        Image background = duelPanel.gameObject.AddComponent<Image>();
        background.sprite = roundedSquareSprite;
        background.type = Image.Type.Sliced;
        background.color = Color.black;
        background.raycastTarget = false;
        for (int i = 0; i < DuelRound.KeyCount; i++)
        {
            RectTransform key = Key("Duel Key", 0, outline, Color.white, duelPanel);
            key.anchoredPosition = new Vector2((i - (DuelRound.KeyCount - 1) * 0.5f) * step, 0f);
            key.localScale = Vector3.one * 0.84f;
            duelGlyphs[i] = key.GetChild(0).GetComponent<Graphic>();
            duelKeyBorders[i] = key.GetComponent<Image>();
        }
        for (int i = 0; i < DuelRound.KeyCount; i++)
        {
            RectTransform cue = CreateRect("Timing Outline", duelPanel,
                new Vector2((i - (DuelRound.KeyCount - 1) * 0.5f) * step, 0f), Vector2.one * KeySize * 0.84f);
            Image border = cue.gameObject.AddComponent<Image>();
            border.sprite = outline;
            border.color = DuelHighlight;
            border.raycastTarget = false;
            duelOutlines[i] = border;
        }
        duelPanel.gameObject.SetActive(false);
    }

    internal void ShowDuelKeys(int[] lanes)
    {
        for (int i = 0; i < DuelRound.KeyCount; i++)
        {
            Graphic glyph = duelGlyphs[i];
            if (glyph is TMP_Text text) text.text = labels[lanes[i]];
            else glyph.rectTransform.localRotation = ArrowRotation(lanes[i]);
            glyph.color = Color.white;
            duelKeyBorders[i].color = Color.white;
            duelOutlines[i].gameObject.SetActive(false);
        }
        duelPanel.gameObject.SetActive(true);
    }

    internal void HideDuelKeys() => duelPanel.gameObject.SetActive(false);

    internal void RenderDuelKeys(DuelRound round, bool first, double time)
    {
        for (int i = 0; i < DuelRound.KeyCount; i++)
        {
            double remaining = round.HitAt(i) - time;
            Image outline = duelOutlines[i];
            bool showCue = remaining <= DuelRound.ShrinkSeconds && remaining >= -DanceScore.GreatWindow;
            if (outline.gameObject.activeSelf != showCue) outline.gameObject.SetActive(showCue);
            if (showCue)
                outline.rectTransform.localScale = Vector3.one *
                    Mathf.Lerp(1f, DuelOutlineStartScale, Mathf.Clamp01((float)(remaining / DuelRound.ShrinkSeconds)));
            Color color = round.Hit(first, i) ? DuelHighlight : Color.white;
            duelKeyBorders[i].color = color;
            duelGlyphs[i].color = color;
        }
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
        if (bossLogoMaterial != null)
        {
            Image glyph = CreateRect("Worker Logo", rect, Vector2.zero, Vector2.one * 27f)
                .gameObject.AddComponent<Image>();
            glyph.sprite = bossLogo;
            glyph.material = bossLogoMaterial;
            glyph.preserveAspect = true;
            glyph.raycastTarget = false;
        }
        else if (useArrows)
        {
            var arrow = CreateRect("Arrow", rect, Vector2.zero, new Vector2(23f, 21f));
            arrow.localRotation = ArrowRotation(lane);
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

    private static Quaternion ArrowRotation(int lane) =>
        Quaternion.Euler(0f, 0f, lane switch { 0 => 180f, 1 => -90f, 2 => 90f, _ => 0f });

    internal void Judge(DanceScore score, string judgement, double time)
    {
        if (scoreLabel != null && displayedPoints != score.Points)
        {
            displayedPoints = score.Points;
            scoreLabel.SetText("{0}", displayedPoints);
        }
        feedback.text = judgement;
        feedback.color = judgement switch
        {
            DanceScore.Perfect => new Color32(255, 229, 48, 255),
            DanceScore.Great => new Color32(89, 195, 245, 255),
            "Good" => new Color32(114, 222, 148, 255),
            "Miss" => new Color32(255, 96, 94, 255),
            "Off Timing" => new Color32(255, 156, 64, 255),
            _ => Color.white
        };
        streakLabel.gameObject.SetActive(score.Streak > 1);
        bool showFlame = score.Streak >= DanceGame.SuperDanceStreak;
        streakFlame.gameObject.SetActive(showFlame);
        feedback.rectTransform.anchoredPosition = Vector2.zero;
        if (score.Streak > 1)
        {
            const float gap = 18f;
            streakLabel.SetText("×{0}", score.Streak);
            float streakWidth = streakLabel.preferredWidth;
            float flamePadding = showFlame ? 16f : 0f;
            feedback.rectTransform.anchoredPosition = Vector2.left * ((streakWidth + gap + flamePadding) * 0.5f);
            streakLabel.rectTransform.anchoredPosition = Vector2.right * ((feedback.preferredWidth + gap - flamePadding) * 0.5f);
            if (showFlame) streakFlame.anchoredPosition = Vector2.right * (streakWidth * 0.5f + 10f);
        }
        feedbackUntil = time + 0.6;
    }

    private void ClearFeedback()
    {
        feedback.text = "";
        streakLabel.gameObject.SetActive(false);
        streakFlame.gameObject.SetActive(false);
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

    internal void HideNote(int lane, int index) => hitNotes[lane].Add(index);

    internal void ShowHit(int lane, int index, double noteTime, double pressedTime, double now, bool perfect)
    {
        HideNote(lane, index);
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

    internal bool Render(DanceChart chart, double time, double visualTime, double lead, (int lane, int index) feverNote)
    {
        bool hasNotes = false;
        if (time > feedbackUntil && feedback.text.Length != 0) ClearFeedback();
        if (streakFlame.gameObject.activeInHierarchy)
            streakFlame.localScale = new Vector3(1f, 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 24f), 1f);
        if (celebration.gameObject.activeSelf)
            celebration.rectTransform.localRotation = OfficeButtonMotion.SwayRotation(Time.unscaledTime);
        for (int lane = 0; lane < targets.Length; lane++)
        {
            float x = LaneX(lane);
            float pulse = Mathf.Clamp01((float)((time - pressedAt[lane]) / PulseSeconds));
            if (pulse < 1f || pulsing[lane])
                targets[lane].localScale = Vector3.one * Mathf.Lerp(1.20f, 1f, pulse);
            pulsing[lane] = pulse < 1f;
            List<Image> pool = notes[lane];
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
                    falling.localScale = Vector3.one * NoteScale;
                    pool.Add(falling.GetComponent<Image>());
                }
                Image note = pool[visible];
                if (visible >= visibleNotes[lane] && !note.gameObject.activeSelf) note.gameObject.SetActive(true);
                bool special = feverNote.lane == lane && feverNote.index == i;
                note.material = special ? feverRainbow : noteFinish;
                note.color = special ? Color.white : LaneColors[lane];
                note.rectTransform.anchoredPosition = new Vector2(x, NoteY(beats[i], visualTime));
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

[RequireComponent(typeof(CanvasRenderer))]
internal sealed class DanceStreakFlame : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Color32 orange = new Color32(255, 98, 24, 245);
        Color32 gold = new Color32(255, 199, 53, 255);
        mesh.AddVert(new Vector2(0f, -6f), gold, Vector2.zero);
        mesh.AddVert(new Vector2(-4f, -1f), orange, Vector2.zero);
        mesh.AddVert(new Vector2(-2f, 5f), orange, Vector2.zero);
        mesh.AddVert(new Vector2(0f, 1f), gold, Vector2.zero);
        mesh.AddVert(new Vector2(4f, 9f), orange, Vector2.zero);
        mesh.AddVert(new Vector2(4f, -2f), gold, Vector2.zero);
        mesh.AddTriangle(0, 1, 3);
        mesh.AddTriangle(1, 2, 3);
        mesh.AddTriangle(0, 3, 5);
        mesh.AddTriangle(3, 4, 5);
    }
}
