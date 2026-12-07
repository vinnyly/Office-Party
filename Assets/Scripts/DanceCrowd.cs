using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public sealed class DanceCrowd : MonoBehaviour
{
    private PlayableGraph cheers;

    internal static void EnsureInScene(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != "npcs") continue;
            if (!root.TryGetComponent<DanceCrowd>(out _)) root.AddComponent<DanceCrowd>();
            return;
        }
    }

    private void Start()
    {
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

    private void OnDestroy()
    {
        if (cheers.IsValid()) cheers.Destroy();
    }
}
