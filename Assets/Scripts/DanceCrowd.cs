using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public sealed class DanceCrowd : MonoBehaviour
{
    private const float JumpDuration = 4.5f;
    private static readonly (float delay, float period, float airtime, float height)[] JumpPatterns =
    {
        (0f, 0.70f, 0.48f, 0.65f), (0.17f, 0.83f, 0.54f, 0.80f),
        (0.09f, 0.66f, 0.40f, 0.44f), (0.34f, 0.93f, 0.60f, 0.95f),
        (0.24f, 0.75f, 0.48f, 0.57f), (0.41f, 0.88f, 0.51f, 0.69f),
        (0.05f, 0.80f, 0.56f, 0.86f), (0.29f, 0.69f, 0.42f, 0.52f),
        (0.12f, 0.98f, 0.56f, 0.75f)
    };
    private readonly List<(Transform character, Vector3 floor)> jumpers = new();
    private PlayableGraph cheers;
    private float jumpTime;
    private float jumpRemaining;

    internal static DanceCrowd EnsureInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != "npcs") continue;
            return root.TryGetComponent(out DanceCrowd crowd) ? crowd : root.AddComponent<DanceCrowd>();
        }
        return null;
    }

    private void Start()
    {
        foreach (Transform character in transform) jumpers.Add((character, character.localPosition));

        DanceAnimations library = DanceAnimations.Load();
        if (library == null) return;

        cheers = PlayableGraph.Create("Dance Crowd Cheers");
        foreach (DanceAnimations.Spectator spectator in library.Spectators)
        {
            Transform character = transform.Find(spectator.characterName);
            if (character == null || spectator.cheer == null || !spectator.cheer.humanMotion) continue;
            Animator animator = character.GetComponentInChildren<Animator>(true);
            if (animator == null) continue;

            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            animator.runtimeAnimatorController = null;
            var clip = AnimationClipPlayable.Create(cheers, spectator.cheer);
            clip.SetTime(spectator.cheer.length * spectator.cycleOffset);
            clip.SetSpeed(spectator.speed);
            var output = AnimationPlayableOutput.Create(cheers, character.name, animator);
            output.SetSourcePlayable(clip);
        }
        cheers.Play();
    }

    internal void Jump()
    {
        if (jumpRemaining <= 0f) jumpTime = 0f;
        jumpRemaining = JumpDuration;
    }

    private void LateUpdate()
    {
        if (jumpRemaining <= 0f || Time.deltaTime <= 0f) return;
        jumpTime += Time.deltaTime;
        jumpRemaining = Mathf.Max(0f, jumpRemaining - Time.deltaTime);
        float landing = Mathf.Clamp01(jumpRemaining / 0.22f);
        // Keep the jump heights consistent when the crowd parent is scaled.
        Vector3 localUp = transform.InverseTransformVector(Vector3.up);
        for (int i = 0; i < jumpers.Count; i++)
        {
            var (character, floor) = jumpers[i];
            var (delay, period, airtime, height) = JumpPatterns[i % JumpPatterns.Length];
            float elapsed = jumpTime - delay;
            float phase = elapsed > 0f ? Mathf.Clamp01(elapsed % period / airtime) : 0f;
            character.localPosition = floor + localUp * (4f * phase * (1f - phase) * height * landing);
        }
    }

    internal void StopJumping()
    {
        jumpRemaining = 0f;
        foreach (var (character, floor) in jumpers)
            if (character != null) character.localPosition = floor;
    }

    private void OnDestroy()
    {
        if (cheers.IsValid()) cheers.Destroy();
    }
}
