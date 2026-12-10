using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class DanceGame
{
    private const double OvertimeFadeOut = 3.15;
    private const double OvertimeFadeIn = 0.35;
    private const double OvertimeAnnouncementDelay = 0.5;
    private const float BossMissChance = 0.24f;

    [SerializeField] private DanceOvertimeCutscene overtimeCutscene;

    private bool forceOvertime;
    private DanceChart overtimeChart;
    private DanceTrack roundTrack;
    private double overtimeBreak;
    private double overtimeAnnouncementAt = double.PositiveInfinity;
    private Coroutine overtimeSequence;
    private Transform overtimeActor;
    private Player overtimeBoss;
    private Vector3[] regularLineup;
    private double bossNoteAt = double.NaN;
    private double bossNoteOffset;
    private bool bossWillMiss;

    private void BuildOvertimeToggle()
    {
        RectTransform rect = CreateRect("Force Overtime", screen, new Vector2(-24f, 24f), new Vector2(214f, 46f));
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        Image background = rect.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(background, 6);
        var toggle = rect.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = background;
        Image box = CreateRect("Checkbox", rect, new Vector2(-81f, 0f), new Vector2(24f, 24f))
            .gameObject.AddComponent<Image>();
        box.sprite = outline;
        box.raycastTarget = false;
        Image check = CreateRect("Check", box.transform, Vector2.zero, new Vector2(13f, 13f))
            .gameObject.AddComponent<Image>();
        check.sprite = roundedSquareSprite;
        check.color = DanceLanes.BossColor;
        check.raycastTarget = false;
        toggle.graphic = check;
        toggle.SetIsOnWithoutNotify(forceOvertime);
        toggle.onValueChanged.AddListener(value => forceOvertime = value);
        CreateText("Label", rect, new Vector2(14f, 0f), new Vector2(150f, 38f), 20f).text = "FORCE OVERTIME";

        Navigation playNavigation = pickPlay.navigation;
        playNavigation.mode = Navigation.Mode.Explicit;
        playNavigation.selectOnDown = toggle;
        pickPlay.navigation = playNavigation;
        toggle.navigation = new Navigation
            { mode = Navigation.Mode.Explicit, selectOnUp = pickPlay, selectOnLeft = pickPlay };
    }

    private void PrepareOvertime(DanceTrack track)
    {
        roundTrack = track;
        if (previewBar >= 0 || players.Count == 0 || overtimeCutscene == null) return;

        double split = track.LastBar > 0 ? track.BarStart(track.LastBar, chart.secondsPerBeat) : track.RoundEnd;
        if (split > endTime || split >= music.clip.length ||
            !track.TryBuildOvertime(out DanceChart continuation)) return;

        // Align the interruption and continuation to the same sample at the chart's bar line.
        overtimeChart = continuation;
        overtimeBreak = Math.Floor(split * music.clip.frequency) / music.clip.frequency;
    }

    private bool ShouldPlayOvertime()
    {
        if (forceOvertime) return true;
        int first = 0;
        int second = 0;
        foreach (Player player in players)
        {
            int points = player.score.Points;
            if (points > first)
            {
                second = first;
                first = points;
            }
            else if (points > second)
            {
                second = points;
            }
        }
        return players.Count > 1 && first > 0 && second * 10L < first * 7L;
    }

    private void UpdateRoundVolume(double time)
    {
        double volume = 1.0 - (time - fadeStart) / DanceTrack.FadeDuration;
        if (overtimeBoss != null)
            volume = Math.Min(volume, (time - overtimeBreak) / OvertimeFadeIn);
        else if (overtimeChart != null && time >= overtimeBreak - OvertimeFadeOut && ShouldPlayOvertime())
            volume = Math.Min(volume, (overtimeBreak - time) / OvertimeFadeOut);
        music.volume = roundMusicVolume * Mathf.Clamp01((float)volume);
    }

    private bool CheckOvertimeBreak(double time)
    {
        if (overtimeChart == null || overtimeBoss != null || time < overtimeBreak) return false;
        if (!ShouldPlayOvertime())
        {
            overtimeChart = null;
            return false;
        }

        playing = false;
        music.volume = 0f;
        music.Stop();
        hitSounds.Stop();
        ClearDanceActions(resumeDancing: true);
        if (streakSpotlights != null) streakSpotlights.SetStreaks(0);
        canvas.gameObject.SetActive(false);
        foreach (Player player in players)
        {
            player.score.Expire(chart, double.PositiveInfinity);
            RestoreHome(player);
        }
        overtimeSequence = StartCoroutine(PlayOvertime());
        return true;
    }

    private IEnumerator PlayOvertime()
    {
        var lineup = new (int slot, Transform model)[players.Count];
        for (int i = 0; i < players.Count; i++)
            lineup[i] = (players[i].slot, dancers[players[i].slot]);
        yield return overtimeCutscene.Play(mainCamera, lineup, hitSounds, duelWalk, StopDances);

        overtimeActor = overtimeCutscene.Boss;
        overtimeActor.SetParent(transform, true);
        overtimeCutscene.End();
        PlaceOvertimeLineup();
        SetSpotlightLineup();

        chart = overtimeChart;
        foreach (Player player in players) player.score.StartAt(chart, overtimeBreak - 0.000001);
        overtimeBoss.score.StartAt(chart, overtimeBreak - 0.000001);
        NewScreen("Dance Overtime");
        BuildRoundHud(roundTrack);
        canvas.gameObject.SetActive(true);

        int sample = (int)Math.Round(overtimeBreak * music.clip.frequency);
        music.timeSamples = sample;
        music.volume = 0f;
        // Give the next bar a full visual approach while the audio is cued at the interruption.
        double start = AudioSettings.dspTime + noteLeadSeconds;
        songStart = start - overtimeBreak;
        fadeStart = Math.Max(overtimeBreak + OvertimeFadeIn, roundTrack.OvertimeFadeStart(chart.secondsPerBeat));
        endTime = roundTrack.HasOvertimeEndBar ? Math.Min(music.clip.length, fadeStart + DanceTrack.FadeDuration) : music.clip.length;
        danceStartsAt = overtimeBreak;
        overtimeAnnouncementAt = overtimeBreak - noteLeadSeconds + OvertimeAnnouncementDelay;
        music.PlayScheduled(start);
        if (endTime < music.clip.length) music.SetScheduledEndTime(songStart + endTime);
        resumedAt = Time.realtimeSinceStartupAsDouble;
        visualClockSample = double.NaN;
        overtimeSequence = null;
        playing = true;
    }

    private void PlaceOvertimeLineup()
    {
        regularLineup = new Vector3[players.Count];
        Vector3 center = (players[0].homePosition + players[^1].homePosition) * 0.5f;
        Vector3 right = Vector3.ProjectOnPlane(mainCamera.transform.right, Vector3.up).normalized;
        float spacing = players.Count == 4 ? 1.42f : 1.73f;
        int bossColumn = (players.Count + 1) / 2;
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];
            regularLineup[i] = player.homePosition;
            int column = i < bossColumn ? i : i + 1;
            Vector3 position = center + right * ((column - players.Count * 0.5f) * spacing);
            position.y = player.homePosition.y;
            player.head += position - player.homePosition;
            player.homePosition = position;
            RestoreHome(player);
        }

        Animator animator = overtimeActor.GetComponentInChildren<Animator>();
        Vector3 bossPosition = center + right * ((bossColumn - players.Count * 0.5f) * spacing);
        bossPosition.y = overtimeActor.position.y;
        Vector3 facing = Vector3.ProjectOnPlane(mainCamera.transform.position - bossPosition, Vector3.up);
        overtimeActor.SetPositionAndRotation(bossPosition, Quaternion.LookRotation(facing));
        animator.Update(0f);
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        overtimeBoss = new Player
        {
            slot = -1, score = new DanceScore(), animator = animator,
            idleController = animator.runtimeAnimatorController,
            head = new Vector3(bossPosition.x, head.position.y + 0.22f, bossPosition.z)
        };
    }

    private bool UpdateOvertimeBoss(double time, Rect viewport)
    {
        Player boss = overtimeBoss;
        var note = boss.score.NextNote(chart);
        while (note.lane >= 0)
        {
            if (double.IsNaN(bossNoteAt))
            {
                bossWillMiss = UnityEngine.Random.value < BossMissChance;
                bossNoteOffset = UnityEngine.Random.Range(-0.12f, 0.12f);
                bossNoteAt = note.time + (bossWillMiss ? DanceScore.HitWindow : bossNoteOffset);
            }
            if (time < bossNoteAt) break;
            if (bossWillMiss)
            {
                boss.score.Miss(note.lane);
                boss.lanes.Judge(boss.score, "Miss", time);
            }
            else
            {
                string judgement = boss.score.Press(chart, note.lane, bossNoteAt);
                boss.lanes.PressKey(note.lane, time);
                boss.lanes.ShowHit(note.lane, note.index, note.time,
                    note.time + bossNoteOffset, time, judgement == DanceScore.Perfect);
                boss.lanes.Judge(boss.score, judgement, time);
            }
            bossNoteAt = double.NaN;
            note = boss.score.NextNote(chart);
        }
        UpdateDance(boss, time);
        LayoutKeys(boss, viewport);
        return boss.lanes.Render(chart, time, visualSongTime, noteLeadSeconds, (-1, -1));
    }

    private void ResetOvertime()
    {
        if (overtimeSequence != null) StopCoroutine(overtimeSequence);
        overtimeSequence = null;
        overtimeChart = null;
        overtimeAnnouncementAt = double.PositiveInfinity;
        bossNoteAt = double.NaN;
        if (regularLineup != null)
        {
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                player.head += regularLineup[i] - player.homePosition;
                player.homePosition = regularLineup[i];
                RestoreHome(player);
            }
            regularLineup = null;
            SetSpotlightLineup();
        }
        if (overtimeBoss != null) HideAnnouncement();
        overtimeActor = null;
        overtimeBoss = null;
        if (overtimeCutscene != null) overtimeCutscene.ResetStage();
        if (canvas != null) canvas.gameObject.SetActive(true);
    }
}
