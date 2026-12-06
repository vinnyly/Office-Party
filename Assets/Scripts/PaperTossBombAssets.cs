using UnityEngine;

internal sealed class PaperTossBombAssets : ScriptableObject
{
    [SerializeField] internal GameObject bombPrefab;
    [SerializeField] internal GameObject burstPrefab;
    [SerializeField] internal RuntimeAnimatorController dancing;
    [SerializeField] internal AudioClip impactSound;
    [SerializeField] internal AudioClip grantSound;
    [SerializeField] internal AudioClip selectSound;

    internal bool IsComplete =>
        bombPrefab != null && burstPrefab != null && dancing != null && impactSound != null;
}
