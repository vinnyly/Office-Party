using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

internal sealed class DanceOvertimeCutscene : MonoBehaviour
{
    private const float DoorSwing = 103f;
    private const float DoorSwingSeconds = 0.20f;
    private const float DoorRevealHold = 1f;
    private const float DoorApproachSeconds = 4.76f;
    private const float BombFlightTime = 0.72f;
    private const float AisleHalfWidth = 1.34f;
    private const float CrowdRowHalfWidth = 4.8f;

    [SerializeField] private Transform boss;
    [SerializeField] private Transform doorwayBoss;
    [SerializeField] private Transform cutsceneDoor;
    [SerializeField] private Transform gameplayDoor;
    [SerializeField] private Transform crowd;
    [SerializeField] private Transform[] cast;
    [SerializeField] private Camera[] cameras = new Camera[9];
    [SerializeField] private Vector3 roomOffset = new(17.69f, 0f, 0f);
    [SerializeField] private AnimationClip playerIdle;
    [SerializeField] private AnimationClip scared;
    [SerializeField] private AudioClip doorSlam;
    [SerializeField] private AudioClip bombHit;
    [SerializeField] private AudioClip tenseMusic;
    [SerializeField] private AudioClip shiver;
    [SerializeField] private AudioClip bossGrowl;
    [SerializeField] private AudioClip bombThrow;

    private Camera mainCamera;
    private Camera activeShot;
    private Transform lookingDown;
    private Transform lookingDownHead;
    private Transform stagedBomb;
    private GameObject impactBurst;
    private AudioSource tenseSource;
    private AudioSource shiverSource;
    private bool crowdTracking;
    private PlayableGraph animations;
    private readonly Dictionary<Animator, (RuntimeAnimatorController controller, AnimationPlayableOutput output,
        AnimationClipPlayable clip)> actors = new();

    private Transform bossParent;
    private Vector3 bossHome;
    private Quaternion bossHomeFacing;
    private (Pose pose, float fieldOfView)[] cameraSetup;
    private bool doorwayBossWasActive;
    private Quaternion gameplayDoorClosed;
    private Quaternion cutsceneDoorClosed;
    private Vector3[] crowdPositions;
    private bool initialized;

    internal Transform Boss => boss;

    internal IEnumerator Play(Camera gameplayCamera, (int slot, Transform model)[] lineup,
        AudioSource effects, AnimationClip walk, Action finishGameplayDance)
    {
        if (!initialized)
        {
            initialized = true;
            bossParent = boss.parent;
            bossHome = boss.localPosition;
            bossHomeFacing = boss.localRotation;
            doorwayBossWasActive = doorwayBoss.gameObject.activeSelf;
            cameraSetup = new (Pose, float)[cameras.Length];
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera camera = cameras[i];
                cameraSetup[i] = (new Pose(camera.transform.position, camera.transform.rotation), camera.fieldOfView);
            }
            gameplayDoorClosed = gameplayDoor.rotation;
            cutsceneDoorClosed = cutsceneDoor.rotation;
            crowdPositions = new Vector3[crowd.childCount];
            for (int i = 0; i < crowd.childCount; i++) crowdPositions[i] = crowd.GetChild(i).localPosition;
        }

        mainCamera = gameplayCamera;
        mainCamera.enabled = false;
        gameObject.SetActive(true);
        animations = PlayableGraph.Create("Overtime Cutscene");
        animations.Play();

        foreach (Transform model in cast) model.gameObject.SetActive(false);
        var players = new Transform[lineup.Length];
        for (int i = 0; i < lineup.Length; i++)
        {
            var (slot, model) = lineup[i];
            players[i] = cast[slot];
            players[i].SetPositionAndRotation(model.position + roomOffset, model.rotation);
            players[i].gameObject.SetActive(true);
            AnimateActor(players[i], playerIdle);
        }
        Transform first = players[0];
        Transform second = players.Length > 1 ? players[1] : first;
        Vector3 center = (first.position + players[^1].position) * 0.5f;
        // Door C is modeled with its pivot on the hinge and the panel extending to the left.
        Vector3 doorway = cutsceneDoor.position + cutsceneDoorClosed * (Vector3.left * 0.49f);
        Vector3 forward = FlatDirection(center - doorway);
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        ArrangeCrowdAisle(doorway, forward, side, Vector3.Distance(doorway, center));
        Vector3 entrance = doorwayBoss.position + roomOffset;
        boss.SetPositionAndRotation(entrance, doorwayBoss.rotation);
        AnimateActor(boss, playerIdle);
        foreach (Transform model in players) Face(model, entrance);

        Camera shot = ShowCamera(0);
        yield return MoveToDoor(shot);
        if (doorSlam != null) effects.PlayOneShot(doorSlam, 0.7f);
        yield return ForSeconds(DoorSwingSeconds, t =>
        {
            Quaternion swing = Quaternion.AngleAxis(DoorSwing * (1f - (1f - t) * (1f - t)), Vector3.up);
            gameplayDoor.rotation = swing * gameplayDoorClosed;
            cutsceneDoor.rotation = swing * cutsceneDoorClosed;
        });
        yield return new WaitForSeconds(DoorRevealHold);

        finishGameplayDance();
        doorwayBoss.gameObject.SetActive(false);
        boss.rotation = Quaternion.LookRotation(forward);
        shot = ShowCamera(1);
        PlayCue(tenseMusic, 0.6f, true, ref tenseSource);
        crowdTracking = true;
        foreach (Transform npc in crowd) AnimateActor(npc, playerIdle);
        AnimateActor(boss, walk, 0.5);
        Transform bossHead = Bone(boss, HumanBodyBones.Head);
        Vector3 eyeOffset = Vector3.up * (bossHead.position.y - boss.position.y) + forward * 0.34f;
        yield return WalkBoss(3.5f, 1.6f, forward, () =>
            Frame(shot, boss.position + eyeOffset, center + Vector3.up * 1.2f, 58f));

        shot = ShowCamera(2);
        foreach (Transform model in players) AnimateActor(model, scared);
        Vector3 revealOffset = forward * 2.55f + side * 0.64f + Vector3.up * 1.55f;
        yield return WalkBoss(5.5f, 2.4f, forward, () => Frame(shot, boss.position + revealOffset, Chest(boss), 52f));

        shot = ShowCamera(3);
        AnimateActor(boss, playerIdle);
        Face(first, boss.position);
        Vector3 firstStart = first.position;
        Vector3 firstEnd = firstStart - first.forward * 0.49f;
        Vector3 firstCamera = Chest(first) + first.forward * 2.60f + side * 0.20f + Vector3.up * 0.11f;
        const float stepBackSeconds = 1f;
        const float jumpSeconds = 0.28f;
        const float turnSeconds = 0.48f;
        const float reactionShotSeconds = 3.02f;
        AnimateActor(first, walk, -0.72);
        yield return ForSeconds(stepBackSeconds, t =>
        {
            first.position = Vector3.Lerp(firstStart, firstEnd, t);
            Frame(shot, firstCamera, Chest(first) + Vector3.up * 0.04f, 42f);
        });
        AnimateActor(first, playerIdle);
        OfficeSounds.PlayObstacleBump(effects);
        yield return ForSeconds(jumpSeconds, t => first.position = firstEnd + Vector3.up * (0.11f * Mathf.Sin(Mathf.PI * t)));
        Quaternion firstFacing = first.rotation;
        Quaternion turn = Quaternion.AngleAxis(145f, Vector3.up) * firstFacing;
        lookingDown = first;
        lookingDownHead = Bone(first, HumanBodyBones.Head);
        yield return ForSeconds(turnSeconds, t => first.rotation = Quaternion.Slerp(firstFacing, turn, t));
        yield return new WaitForSeconds(reactionShotSeconds - stepBackSeconds - jumpSeconds - turnSeconds);

        shot = ShowCamera(4);
        var bombAssets = Resources.Load<PaperTossBombAssets>(PaperTossBombAssets.ResourceName);
        Vector3 bombSpot = first.position + first.forward * 0.51f;
        bombSpot.y = doorway.y;
        stagedBomb = bombAssets?.bombPrefab != null
            ? Instantiate(bombAssets.bombPrefab, bombSpot, Quaternion.identity, transform).transform : null;
        if (stagedBomb != null && stagedBomb.TryGetComponent(out Renderer bombRenderer))
            stagedBomb.position += Vector3.up * (bombSpot.y - bombRenderer.bounds.min.y + 0.01f);
        Vector3 feet = new(first.position.x, bombSpot.y, first.position.z);
        Vector3 floorShot = Vector3.Lerp(feet, bombSpot, 0.55f);
        Vector3 floorAngle = FlatDirection(first.forward + first.right * 0.84f);
        Frame(shot, floorShot + floorAngle * 1.34f + Vector3.up * 0.34f, floorShot + Vector3.up * 0.11f, 43f);
        yield return new WaitForSeconds(2.2f);

        shot = ShowCamera(5);
        lookingDown = null;
        if (stagedBomb != null) stagedBomb.gameObject.SetActive(false);
        AnimateActor(second, scared);
        AnimateActor(boss, walk, 0.5);
        Vector3 twoShotSide = FlatDirection(Vector3.Cross(Vector3.up, boss.position - second.position));
        Vector3 approachCamera = (second.position + boss.position) * 0.5f + twoShotSide * 2.8f +
            forward * 0.45f + Vector3.up * 1.69f;
        yield return WalkBoss(4f, 1.6f, forward, () => Frame(shot, approachCamera,
            (Chest(boss) + Chest(second)) * 0.5f, 59f));

        shot = ShowCamera(6);
        AnimateActor(boss, playerIdle);
        Face(boss, second.position);
        FrameFace(shot, boss);
        if (bossGrowl != null) effects.PlayOneShot(bossGrowl, 0.9f);
        yield return new WaitForSeconds(2.5f);

        shot = ShowCamera(7);
        PlayCue(shiver, 0.7f, false, ref shiverSource);
        Face(second, boss.position);
        FrameFace(shot, second);
        yield return new WaitForSeconds(2.5f);

        shot = ShowCamera(8);
        StopCues();
        float handDepth = shot.WorldToViewportPoint(Bone(first, HumanBodyBones.RightHand).position).z;
        float throwDepth = Mathf.Max(1.5f, handDepth - 0.8f);
        // Pad the right edge in world units so the entire prop starts outside the frame.
        Vector3 throwOrigin = shot.ViewportToWorldPoint(new Vector3(1f, 0.43f, throwDepth))
            + shot.transform.right * 0.72f;
        first.gameObject.SetActive(false);
        const float bombShotSeconds = 6.5f;
        const float throwDelay = 1.5f;
        yield return new WaitForSeconds(throwDelay);
        if (stagedBomb != null)
        {
            stagedBomb.SetPositionAndRotation(throwOrigin, Quaternion.identity);
            stagedBomb.gameObject.SetActive(true);
            if (bombThrow != null) effects.PlayOneShot(bombThrow, 0.8f);
            yield return PaperTossGame.AnimateArc(stagedBomb, () => Chest(boss), BombFlightTime, 0.73f);
            Destroy(stagedBomb.gameObject);
            stagedBomb = null;
        }
        else
        {
            yield return new WaitForSeconds(BombFlightTime);
        }
        if (bombAssets?.burstPrefab != null)
            impactBurst = Instantiate(bombAssets.burstPrefab, Chest(boss), Quaternion.identity, transform);
        if (bombHit != null) effects.PlayOneShot(bombHit);
        AnimationClip[] dance = bombAssets?.dancing?.animationClips;
        if (dance != null && dance.Length > 0) AnimateActor(boss, dance[0]);
        yield return new WaitForSeconds(bombShotSeconds - throwDelay - BombFlightTime);
    }

    internal void End()
    {
        StopCues();
        if (activeShot != null) activeShot.enabled = false;
        activeShot = null;
        if (mainCamera != null)
        {
            // Restore the editor framing of the shots that move at runtime.
            for (int i = 0; i < 8; i++)
            {
                Camera camera = cameras[i];
                if (camera == null) continue;
                var (pose, fieldOfView) = cameraSetup[i];
                camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
                camera.fieldOfView = fieldOfView;
            }
            mainCamera.enabled = true;
        }
        mainCamera = null;
        lookingDown = null;
        crowdTracking = false;
        if (stagedBomb != null) Destroy(stagedBomb.gameObject);
        if (impactBurst != null) Destroy(impactBurst);
        stagedBomb = null;
        impactBurst = null;
        if (animations.IsValid()) animations.Destroy();
        foreach (var (animator, state) in actors)
            if (animator != null) animator.runtimeAnimatorController = state.controller;
        actors.Clear();
        gameObject.SetActive(false);
    }

    internal void ResetStage()
    {
        if (!initialized) return;
        End();
        if (boss != null)
        {
            boss.SetParent(bossParent, false);
            boss.SetLocalPositionAndRotation(bossHome, bossHomeFacing);
        }
        if (gameplayDoor != null) gameplayDoor.rotation = gameplayDoorClosed;
        if (cutsceneDoor != null) cutsceneDoor.rotation = cutsceneDoorClosed;
        if (doorwayBoss != null) doorwayBoss.gameObject.SetActive(doorwayBossWasActive);
    }

    private IEnumerator MoveToDoor(Camera shot)
    {
        Pose start = new Pose(mainCamera.transform.position, mainCamera.transform.rotation);
        float startFov = mainCamera.fieldOfView;
        var (end, endFov) = cameraSetup[1];
        Vector3 lateral = Vector3.Project(end.position - start.position,
            FlatDirection(start.rotation * Vector3.right));
        return ForSeconds(DoorApproachSeconds, t =>
        {
            float progress = Mathf.SmoothStep(0f, 1f, t);
            float remaining = 1f - progress;
            float lateralProgress = 1f - remaining * remaining * remaining * remaining;
            // Ease toward the fixture gap early, keeping the lateral motion in one direction.
            Vector3 position = Vector3.Lerp(start.position, end.position, progress);
            position += lateral * (lateralProgress - progress);
            position.y = Mathf.Lerp(start.position.y, end.position.y, t);
            shot.transform.SetPositionAndRotation(position, Quaternion.Slerp(start.rotation, end.rotation, progress));
            shot.fieldOfView = Mathf.Lerp(startFov, endFov, progress);
        });
    }

    private void ArrangeCrowdAisle(Vector3 doorway, Vector3 forward, Vector3 side, float length)
    {
        for (int i = 0; i < crowdPositions.Length; i++)
        {
            Transform npc = crowd.GetChild(i);
            npc.localPosition = crowdPositions[i];
            Vector3 relative = npc.position - doorway;
            float along = Vector3.Dot(relative, forward);
            float across = Vector3.Dot(relative, side);
            if (along < 0f || along > length || Mathf.Abs(across) >= CrowdRowHalfWidth) continue;

            // Preserve spacing within each row while leaving the boss a clear path down the middle.
            float distance = Mathf.Lerp(AisleHalfWidth, CrowdRowHalfWidth, Mathf.Abs(across) / CrowdRowHalfWidth);
            npc.position += side * (Mathf.Sign(across) * distance - across);
        }
    }

    private Camera ShowCamera(int index)
    {
        if (activeShot != null) activeShot.enabled = false;
        Camera shot = cameras[index];
        shot.enabled = true;
        activeShot = shot;
        return shot;
    }

    private void PlayCue(AudioClip clip, float volume, bool loop, ref AudioSource source)
    {
        if (clip == null) return;
        if (source == null)
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
        }
        source.clip = clip;
        source.volume = volume;
        source.loop = loop;
        source.Play();
    }

    private void StopCues()
    {
        if (tenseSource != null) tenseSource.Stop();
        if (shiverSource != null) shiverSource.Stop();
    }

    private void AnimateActor(Transform model, AnimationClip clip, double speed = 1.0)
    {
        if (clip == null) return;
        Animator animator = model.GetComponentInChildren<Animator>(true);
        if (animator == null || !animator.isHuman) return;
        if (!actors.TryGetValue(animator, out var state))
        {
            state.controller = animator.runtimeAnimatorController;
            state.output = AnimationPlayableOutput.Create(animations, model.name, animator);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = null;
        }

        var next = AnimationClipPlayable.Create(animations, clip);
        next.SetSpeed(speed);
        if (speed < 0.0) next.SetTime(clip.length);
        state.output.SetSourcePlayable(next);
        if (state.clip.IsValid()) state.clip.Destroy();
        actors[animator] = (state.controller, state.output, next);
    }

    private void LateUpdate()
    {
        if (crowdTracking)
            foreach (Transform npc in crowd) Face(npc, boss.position);
        if (lookingDown != null && lookingDownHead != null)
            lookingDownHead.rotation = Quaternion.AngleAxis(26f, lookingDown.right) * lookingDownHead.rotation;
    }

    private IEnumerator WalkBoss(float seconds, float distance, Vector3 forward, Action frame)
    {
        Vector3 start = boss.position;
        return ForSeconds(seconds, t =>
        {
            boss.position = start + forward * (distance * t);
            frame();
        });
    }

    private static IEnumerator ForSeconds(float seconds, Action<float> pose)
    {
        pose(0f);
        return Advance();

        IEnumerator Advance()
        {
            for (float elapsed = 0f; elapsed < seconds;)
            {
                yield return null;
                elapsed += Time.deltaTime;
                pose(Mathf.Clamp01(elapsed / seconds));
            }
        }
    }

    private static Vector3 FlatDirection(Vector3 direction) => Vector3.ProjectOnPlane(direction, Vector3.up).normalized;

    private static void Face(Transform actor, Vector3 target)
    {
        Vector3 direction = FlatDirection(target - actor.position);
        if (direction != Vector3.zero) actor.rotation = Quaternion.LookRotation(direction);
    }

    private static Transform Bone(Transform model, HumanBodyBones bone) =>
        model.GetComponentInChildren<Animator>(true).GetBoneTransform(bone);

    private static Vector3 Chest(Transform model) => model.position + Vector3.up * 1.25f;

    private static void FrameFace(Camera camera, Transform model)
    {
        Vector3 face = Bone(model, HumanBodyBones.Head).position + Vector3.up * 0.10f;
        Frame(camera, face + model.forward * 0.91f + model.right * 0.12f, face, 37f);
    }

    private static void Frame(Camera camera, Vector3 position, Vector3 focus, float fov)
    {
        camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
        camera.fieldOfView = fov;
    }
}
