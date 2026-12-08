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
    [SerializeField, Min(0), Tooltip("Last playable bar, including that bar. Use zero to follow the track duration.")]
    private int lastBar;
    [Tooltip("Repeating chart. Each L, D, U or R is one step, a dot is a rest, and spaces separate phrases.")]
    public string pattern = "L.D.U.R. U.L.R.D. L.DU.R.U D.R.LU.R";
    [SerializeField, HideInInspector] private List<Edit> edits = new List<Edit>();

    public float ApproachBeats => Mathf.Clamp(approachBeats, 1f, 8f);
    internal float Volume => volume;
    public int LastBar => lastBar;
    internal double FadeStart => fadeStart;
    internal double RoundEnd => FadeStart + FadeDuration;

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

    internal bool TryBuild(out DanceChart chart, double endTime = double.PositiveInfinity)
    {
        chart = null;
        string steps = Steps;
        if (!TryGetTempo(out double bpm) || steps.Length == 0 || Regex.IsMatch(steps, "[^LDUR.]")) return false;

        var overrides = new Dictionary<int, int>(edits.Count);
        foreach (Edit edit in edits) overrides[edit.step] = edit.lane;
        chart = new DanceChart(bpm, Math.Min(clip.length, endTime), beatOffsetMs / 1000.0,
            firstBeat, stepsPerBeat, steps, overrides, lastBar);
        return chart.Count > 0;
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
        string steps, Dictionary<int, int> overrides, int lastBar = 0)
    {
        secondsPerBeat = 60.0 / bpm;
        double start = offset + Math.Max(0, firstBeat) * secondsPerBeat;
        int subdivisions = Math.Max(1, stepsPerBeat);
        double stepDuration = secondsPerBeat / subdivisions;
        long stepLimit = lastBar > 0 ? (long)lastBar * 4 * subdivisions : long.MaxValue;
        int firstStep = (int)Math.Max(0, Math.Ceiling(-start / stepDuration));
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
    internal const string Perfect = "Perfect";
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
            {
                next[lane]++;
                Misses++;
                Streak = 0;
            }
        }
        return Misses != before;
    }

    internal string Press(DanceChart chart, int lane, double time)
    {
        Expire(chart, time);
        List<double> notes = chart.lanes[lane];
        int index = next[lane];
        if (index == notes.Count || time < notes[index] - HitWindow) return null;

        next[lane]++;
        Hits++;
        BestStreak = Math.Max(BestStreak, ++Streak);
        double offset = time - notes[index];
        LastOffsetMs = offset * 1000.0;
        double error = Math.Abs(offset);
        if (error <= 0.045)
        {
            Points += 1000;
            return Perfect;
        }
        if (error <= 0.090)
        {
            Points += 700;
            return "Great";
        }
        Points += 350;
        return "Good";
    }

    internal string PenalizeOffTiming()
    {
        Streak = 0;
        Points = Math.Max(0, Points - 350);
        return "Off Timing";
    }
}
