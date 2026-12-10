using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed partial class DanceGame
{
    private const int DuelCountdownSeconds = 3;
    private const float DuelCountdownVolume = 1f;
    private const float DuelSpacing = 0.84f;
    private const float DuelSideOffset = 0.15f;

    private sealed class FeverDuel
    {
        internal readonly Player First;
        internal readonly Player Second;
        internal DuelRound Round;
        internal Player Loser;
        internal bool Dancing;

        internal FeverDuel(Player first, Player second)
        {
            First = first;
            Second = second;
        }
    }

    private AnimationClip duelWalk;
    private Player approachingTarget;
    private Vector3 slapDestination;
    private bool duelAccepted;
    private FeverDuel duel;

    private bool StopForDuel() => duelAccepted;

    private bool IsDueling(Player player) =>
        duel != null && player != duel.Loser && (player == duel.First || player == duel.Second);

    private IEnumerator PerformDuel(Player first, Player second)
    {
        duel = new FeverDuel(first, second);
        CancelFever(second);
        second.feverActive = true;
        first.feverOpponent = null;
        first.lanes.SetDuelMode(true);
        second.lanes.SetDuelMode(true);

        var (firstSpot, secondSpot, needsAisle, forward) = DuelPositions(first, second);
        Transform firstModel = dancers[first.slot];
        Transform secondModel = dancers[second.slot];
        yield return WalkToDuel(first, second, firstSpot, secondSpot, needsAisle, forward);
        Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(secondSpot - firstSpot, Vector3.up));
        firstModel.rotation = facing;
        secondModel.rotation = facing * Quaternion.Euler(0f, 180f, 0f);
        duel.Dancing = true;
        first.nextDanceAt = second.nextDanceAt = AudioSettings.dspTime - songStart;

        double playAt = visualSongTime + DuelCountdownSeconds;
        if (duelCountdownSound != null) hitSounds.PlayOneShot(duelCountdownSound, DuelCountdownVolume);
        while (visualSongTime < playAt)
        {
            double remaining = playAt - visualSongTime;
            first.lanes.SetDuelCountdown(remaining);
            second.lanes.SetDuelCountdown(remaining);
            yield return null;
        }
        first.lanes.SetCountdown(0);
        second.lanes.SetCountdown(0);

        DuelRound round = null;
        do
        {
            round = new DuelRound(visualSongTime, round?.Keys);
            duel.Round = round;
            first.lanes.ShowDuelKeys(round.Keys);
            second.lanes.ShowDuelKeys(round.Keys);
            while (visualSongTime <= round.End) yield return null;
        } while (round.FirstHits == round.SecondHits);

        Player winner = round.FirstHits > round.SecondHits ? first : second;
        Player loser = winner == first ? second : first;
        duel.Dancing = false;
        duel.Round = null;
        first.lanes.HideDuelKeys();
        second.lanes.HideDuelKeys();
        PlayDanceClip(winner, feverSlap);
        yield return new WaitForSeconds(SlapSoundAt);
        if (slapSound != null) hitSounds.PlayOneShot(slapSound);
        duel.Loser = loser;
        loser.feverActive = false;
        loser.respawnAtHome = true;
        ApplyKnockout(loser);
        loser.lanes.SetDuelMode(false);
        yield return new WaitForSeconds(Mathf.Max(0f, feverSlap.length - SlapSoundAt));

        Transform winnerModel = dancers[winner.slot];
        PlayDanceClip(winner, IsHumanoidClip(duelWalk) ? duelWalk : feverWalk);
        Vector3 aisleOffset = forward * FeverWalkForward;
        yield return WalkFeverLeg(winnerModel, winnerModel.position + aisleOffset);
        yield return WalkFeverLeg(winnerModel, winner.homePosition + aisleOffset);
        yield return WalkFeverLeg(winnerModel, winner.homePosition);
        RestoreHome(winner);
        winner.lanes.SetDuelMode(false);
        winner.feverActive = false;
        winner.superDancing = false;
        winner.feverGraceUntil = AudioSettings.dspTime - songStart + FeverGraceSeconds;
        winner.nextDanceAt = AudioSettings.dspTime - songStart;
        first.feverAction = null;
        duel = null;
        activeFeverDancer = null;
        UpdateDance(winner, winner.nextDanceAt);
    }

    private (Vector3 first, Vector3 second, bool needsAisle, Vector3 forward) DuelPositions(Player first, Player second)
    {
        int firstIndex = players.IndexOf(first);
        int secondIndex = players.IndexOf(second);
        int left = Math.Min(firstIndex, secondIndex);
        int right = Math.Max(firstIndex, secondIndex);
        Vector3 axis = Vector3.ProjectOnPlane(players[players.Count - 1].homePosition - players[0].homePosition, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(Vector3.up, axis);
        bool needsAisle = right - left > 1;
        Vector3 center = (first.homePosition + second.homePosition) * 0.5f;
        if (needsAisle)
        {
            bool useRight = left > 0 && right == players.Count - 1;
            Player edge = useRight ? players[players.Count - 1] : players[0];
            bool edgeIsDueling = edge == first || edge == second;
            float offset = edgeIsDueling ? DuelSideOffset : DuelSpacing * 2f;
            center = edge.homePosition + axis * (useRight ? offset : -offset);
        }
        Vector3 separation = axis * (firstIndex < secondIndex ? DuelSpacing * 0.5f : -DuelSpacing * 0.5f);
        Vector3 firstSpot = center - separation;
        Vector3 secondSpot = center + separation;
        firstSpot.y = first.homePosition.y;
        secondSpot.y = second.homePosition.y;
        return (firstSpot, secondSpot, needsAisle, forward);
    }

    private IEnumerator WalkToDuel(Player first, Player second, Vector3 firstSpot, Vector3 secondSpot, bool needsAisle, Vector3 forward)
    {
        Transform firstModel = dancers[first.slot];
        Transform secondModel = dancers[second.slot];
        AnimationClip walk = IsHumanoidClip(duelWalk) ? duelWalk : feverWalk;
        if (firstModel.position != firstSpot || needsAisle) PlayDanceClip(first, walk);
        if (secondModel.position != secondSpot || needsAisle) PlayDanceClip(second, walk);
        if (needsAisle)
        {
            Vector3 aisleOffset = forward * FeverWalkForward;
            Vector3 firstEntry = first.homePosition + aisleOffset;
            // The first player may already be across the aisle when the return confirmation arrives.
            firstEntry = firstModel.position + forward * Mathf.Max(0f, Vector3.Dot(firstEntry - firstModel.position, forward));
            Vector3 secondEntry = second.homePosition + aisleOffset;
            yield return WalkDuelLeg(firstModel, firstEntry, secondModel, secondEntry);
            yield return WalkDuelLeg(firstModel, firstSpot + aisleOffset, secondModel, secondSpot + aisleOffset);
        }
        yield return WalkDuelLeg(firstModel, firstSpot, secondModel, secondSpot);
    }

    private static IEnumerator WalkDuelLeg(Transform first, Vector3 firstSpot, Transform second, Vector3 secondSpot)
    {
        while (first.position != firstSpot || second.position != secondSpot)
        {
            StepTowards(first, firstSpot);
            StepTowards(second, secondSpot);
            yield return null;
        }
    }

    private static void StepTowards(Transform model, Vector3 destination, bool moonwalk = false)
    {
        Vector3 direction = destination - model.position;
        if (direction.sqrMagnitude <= 0.000001f)
        {
            model.position = destination;
            return;
        }
        Quaternion facing = Quaternion.LookRotation(moonwalk ? -direction : direction);
        model.rotation = Quaternion.RotateTowards(model.rotation, facing, 900f * Time.deltaTime);
        model.position = Vector3.MoveTowards(model.position, destination, FeverWalkSpeed * Time.deltaTime);
    }

    private void RestoreHome(Player player)
    {
        Transform model = dancers[player.slot];
        if (model != null) model.SetPositionAndRotation(player.homePosition, player.homeRotation);
    }

    private void HandleDuelInput(Player player, InputEventPtr input, InputDevice device, double time)
    {
        DuelRound round = duel.Round;
        if (round == null) return;
        bool first = player == duel.First;
        for (int lane = 0; lane < 4; lane++)
        {
            if (!PressedInEvent(player.binding, device, input, lane)) continue;
            AudioClip sound = round.Press(first, lane, time) switch
            {
                DuelRound.Judgement.Perfect => feverButtonSound,
                DuelRound.Judgement.Great => keyHit,
                _ => null
            };
            if (sound != null) hitSounds.PlayOneShot(sound);
            break;
        }
    }

    private void RenderDuel(Player player)
    {
        DuelRound round = duel.Round;
        if (round != null)
            player.lanes.RenderDuelKeys(round, player == duel.First, visualSongTime);
    }
}

internal sealed class DuelRound
{
    internal enum Judgement { Miss, Great, Perfect }
    internal const int KeyCount = 4;
    internal const double ShrinkSeconds = 0.55;
    private const double KeyInterval = 0.78;

    internal readonly int[] Keys = new int[KeyCount];
    private readonly double start;
    private readonly int[] attempted = new int[2];
    private readonly int[] hits = new int[2];
    private readonly int[] score = new int[2];

    internal DuelRound(double start, int[] previous)
    {
        this.start = start;
        bool same = previous != null;
        for (int i = 0; i < KeyCount; i++)
        {
            Keys[i] = UnityEngine.Random.Range(0, 4);
            same = same && Keys[i] == previous[i];
        }
        if (same) Keys[KeyCount - 1] = (Keys[KeyCount - 1] + UnityEngine.Random.Range(1, 4)) % 4;
    }

    internal int FirstHits => score[0];
    internal int SecondHits => score[1];
    internal double End => HitAt(KeyCount - 1) + DanceScore.GreatWindow;
    internal double HitAt(int key) => start + ShrinkSeconds + key * KeyInterval;
    internal bool Hit(bool first, int key) => (hits[first ? 0 : 1] & (1 << key)) != 0;

    internal Judgement Press(bool first, int lane, double time)
    {
        int player = first ? 0 : 1;
        for (int i = 0; i < KeyCount; i++)
        {
            double error = Math.Abs(time - HitAt(i));
            if (error > DanceScore.GreatWindow) continue;
            int bit = 1 << i;
            if ((attempted[player] & bit) != 0) return Judgement.Miss;
            attempted[player] |= bit;
            if (Keys[i] != lane) return Judgement.Miss;
            hits[player] |= bit;
            score[player]++;
            return error <= DanceScore.PerfectWindow ? Judgement.Perfect : Judgement.Great;
        }
        return Judgement.Miss;
    }
}
