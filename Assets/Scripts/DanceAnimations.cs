using System;
using UnityEngine;

public sealed class DanceAnimations : ScriptableObject
{
    [Serializable]
    internal struct Spectator
    {
        public string characterName;
        public AnimationClip cheer;
        [Range(0f, 1f)] public float cycleOffset;
        [Min(0.01f)] public float speed;
    }

    [SerializeField] private AnimationClip[] danceClips = Array.Empty<AnimationClip>();
    [SerializeField] private AnimationClip[] superDanceClips = Array.Empty<AnimationClip>();
    [SerializeField] private Spectator[] spectators = Array.Empty<Spectator>();

    internal AnimationClip[] DanceClips => danceClips;
    internal AnimationClip[] SuperDanceClips => superDanceClips;
    internal Spectator[] Spectators => spectators;

    internal static DanceAnimations Load() => Resources.Load<DanceAnimations>("Dance Animations");
}
