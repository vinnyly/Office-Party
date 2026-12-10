using UnityEngine;

internal sealed class PaperTossBombAssets : ScriptableObject
{
    internal const string ResourceName = "Paper Toss Boogie Bomb";
    internal const float TargetSelectVolume = 0.65f;

    [SerializeField] internal GameObject bombPrefab;
    [SerializeField] internal GameObject burstPrefab;
    [SerializeField] internal RuntimeAnimatorController dancing;
    [SerializeField] internal AudioClip impactSound;
    [SerializeField] internal AudioClip grantSound;
    [SerializeField] internal AudioClip selectSound;

    internal bool IsComplete =>
        bombPrefab != null && burstPrefab != null && dancing != null && impactSound != null;
}
