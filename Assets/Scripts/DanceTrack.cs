using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

[CreateAssetMenu(menuName = "Office Party/Dance Track")]
public sealed class DanceTrack : ScriptableObject
{
    internal const double FadeDuration = 5.0;

    [Serializable]
    private struct Edit
    {
        public int step;
        public int lane;
    }

    public AudioClip clip;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [Tooltip("Time of beat zero in the clip. Positive milliseconds move every note later.")]
    public float beatOffsetMs;
    [Min(0), Tooltip("Beats from beat zero to the start of the pattern.")]
    public int firstBeat = 4;
    [Range(1, 4)] public int stepsPerBeat = 2;
    [SerializeField, Range(1f, 8f), Tooltip("Beats a note takes to reach the target from above the screen. Lower is faster.")]
    private float approachBeats = 3f;
    [SerializeField, Min(0f), Tooltip("Seconds into the song when the five-second fade begins.")]
    private float fadeStart = 90f;
    [SerializeField, Min(0), Tooltip("Last bar before overtime. Use zero to split the chart at the normal fade end.")]
    private int lastBar;
    [SerializeField, Min(0), Tooltip("Final overtime bar and start of its fade. Use zero to fade at the end of the clip.")]
    private int overtimeLastBar;
    [Tooltip("Repeating chart. Each L, D, U or R is one step, a dot is a rest, and spaces separate phrases.")]
    public string pattern = "L.D.U.R. U.L.R.D. L.DU.R.U D.R.LU.R";
    [SerializeField, HideInInspector] private List<Edit> edits = new List<Edit>();

    public float ApproachBeats => Mathf.Clamp(approachBeats, 1f, 8f);
    internal float Volume => volume;
    public int LastBar => lastBar;
    internal double FadeStart => fadeStart;
    internal double RoundEnd => FadeStart + FadeDuration;
    internal bool HasOvertimeEndBar => overtimeLastBar > 0;

    private static readonly Regex Tempo = new Regex(@"(?<![\d.])(\d+(?:\.\d+)?)\s*bpm\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public bool TryGetTempo(out double bpm)
    {
        bpm = 0;
        if (clip == null) return false;
        Match match = Tempo.Match(clip.name);
        return match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out bpm) && bpm >= 1 && bpm <= 1000;
    }

    private string Steps => Regex.Replace(pattern ?? "", @"\s", "").ToUpperInvariant();

    internal double BarStart(int zeroBasedBar, double secondsPerBeat) =>
        beatOffsetMs / 1000.0 + (firstBeat + zeroBasedBar * 4.0) * secondsPerBeat;

    internal double OvertimeFadeStart(double secondsPerBeat) => HasOvertimeEndBar
        ? BarStart(overtimeLastBar - 1, secondsPerBeat)
        : clip.length - FadeDuration;

    internal bool TryBuildOvertime(out DanceChart chart) =>
        TryBuild(out chart, overtime: true, overtimeEndBar: overtimeLastBar);

    internal bool TryBuild(out DanceChart chart, double endTime = double.PositiveInfinity, bool overtime = false,
        int extendedPreviewBar = -1, int overtimeEndBar = 0)
    {
        chart = null;
        string steps = Steps;
        if (!TryGetTempo(out double bpm) || steps.Length == 0 || Regex.IsMatch(steps, "[^LDUR.]")) return false;

        var overrides = new Dictionary<int, int>(edits.Count);
        foreach (Edit edit in edits) overrides[edit.step] = edit.lane;
        int firstStep = 0;
        int subdivisions = Math.Max(1, stepsPerBeat);
        int finalBar = overtime ? overtimeEndBar : lastBar;
        if (extendedPreviewBar >= 0)
        {
            firstStep = extendedPreviewBar * 4 * subdivisions;
            finalBar = 0;
        }
        else if (overtime)
        {
            double secondsPerBeat = 60.0 / bpm;
            firstStep = lastBar > 0 ? lastBar * 4 * subdivisions :
                (int)Math.Ceiling((RoundEnd - BarStart(0, secondsPerBeat)) / (secondsPerBeat / subdivisions));
        }
        double chartEnd = extendedPreviewBar >= 0 ? endTime : Math.Min(clip.length, endTime);
        chart = new DanceChart(bpm, chartEnd, beatOffsetMs / 1000.0,
            firstBeat, subdivisions, steps, overrides, finalBar, firstStep);
        return chart.Count > 0 || extendedPreviewBar >= 0;
    }

#if UNITY_EDITOR
    public int GetLaneAtStep(int step)
    {
        foreach (Edit edit in edits)
            if (edit.step == step) return edit.lane;
        return PatternLane(step);
    }

    public void SetLaneAtStep(int step, int lane)
    {
        edits.RemoveAll(edit => edit.step == step);
        if (lane != PatternLane(step))
            edits.Add(new Edit { step = step, lane = lane });
    }

    private int PatternLane(int step)
    {
        string steps = Steps;
        return steps.Length == 0 ? -1 : "LDUR".IndexOf(steps[step % steps.Length]);
    }
#endif
}

internal sealed class DanceChart
{
    internal readonly List<double>[] lanes = { new List<double>(), new List<double>(), new List<double>(), new List<double>() };
    internal readonly double secondsPerBeat;
    internal int Count { get; private set; }
    internal double LastTime { get; private set; }

    internal DanceChart(double bpm, double length, double offset, int firstBeat, int stepsPerBeat,
        string steps, Dictionary<int, int> overrides, int lastBar, int firstStep)
    {
        secondsPerBeat = 60.0 / bpm;
        double start = offset + Math.Max(0, firstBeat) * secondsPerBeat;
        int subdivisions = Math.Max(1, stepsPerBeat);
        double stepDuration = secondsPerBeat / subdivisions;
        long stepLimit = lastBar > 0 ? (long)lastBar * 4 * subdivisions : long.MaxValue;
        firstStep = Math.Max(firstStep, (int)Math.Max(0, Math.Ceiling(-start / stepDuration)));
        for (int step = firstStep; step < stepLimit && start + step * stepDuration < length; step++)
        {
            if (!overrides.TryGetValue(step, out int lane))
                lane = "LDUR".IndexOf(steps[step % steps.Length]);
            if (lane < 0) continue;
            LastTime = start + step * stepDuration;
            lanes[lane].Add(LastTime);
            Count++;
        }
    }
}

internal sealed class DanceScore
{
    internal const double HitWindow = 0.150;
    internal const double GreatWindow = 0.090;
    internal const double PerfectWindow = 0.045;
    internal const string Perfect = "Perfect";
    internal const string Great = "Great";
    internal readonly int[] next = new int[4];
    internal int Hits { get; private set; }
    internal int Misses { get; private set; }
    internal int Streak { get; private set; }
    internal int BestStreak { get; private set; }
    internal int Points { get; private set; }
    internal double LastOffsetMs { get; private set; }

    internal void StartAt(DanceChart chart, double time)
    {
        for (int lane = 0; lane < next.Length; lane++)
        {
            int index = chart.lanes[lane].BinarySearch(time);
            next[lane] = index < 0 ? ~index : index;
        }
    }

    internal bool Expire(DanceChart chart, double time)
    {
        int before = Misses;
        for (int lane = 0; lane < next.Length; lane++)
        {
            List<double> notes = chart.lanes[lane];
            while (next[lane] < notes.Count && time > notes[next[lane]] + HitWindow)
                Miss(lane);
        }
        return Misses != before;
    }

    internal string Press(DanceChart chart, int lane, double time)
    {
        Expire(chart, time);
        List<double> notes = chart.lanes[lane];
        int index = next[lane];
        if (index == notes.Count || time < notes[index] - HitWindow) return null;

        double offset = time - notes[index];
        double error = Math.Abs(offset);
        if (error <= PerfectWindow)
        {
            Hit(lane, offset, 1000);
            return Perfect;
        }
        if (error <= GreatWindow)
        {
            Hit(lane, offset, 700);
            return Great;
        }
        Hit(lane, offset, 350);
        return "Good";
    }

    internal (int lane, int index, double time) NextNote(DanceChart chart, double after = double.NegativeInfinity)
    {
        var closest = (lane: -1, index: -1, time: double.PositiveInfinity);
        for (int lane = 0; lane < next.Length; lane++)
        {
            int index = next[lane];
            List<double> notes = chart.lanes[lane];
            if (index < notes.Count && notes[index] <= after)
            {
                int found = notes.BinarySearch(after);
                index = found < 0 ? ~found : found + 1;
            }
            if (index < notes.Count && notes[index] < closest.time)
                closest = (lane, index, notes[index]);
        }
        return closest;
    }

    internal void HitGreat(int lane) => Hit(lane, 0, 700);

    internal void Miss(int lane)
    {
        next[lane]++;
        Misses++;
        Streak = 0;
    }

    private void Hit(int lane, double offset, int points)
    {
        next[lane]++;
        Hits++;
        BestStreak = Math.Max(BestStreak, ++Streak);
        LastOffsetMs = offset * 1000.0;
        Points += points;
    }

    internal string PenalizeOffTiming()
    {
        Streak = 0;
        Points = Math.Max(0, Points - 350);
        return "Off Timing";
    }
}
