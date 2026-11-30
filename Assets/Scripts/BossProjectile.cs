using System;
using UnityEngine;

/// <summary>
/// Projectile fired by the Boss's Stapler Toss attack.
/// Notifies the boss if it hit the player or missed so dodge bonuses can be awarded.
/// </summary>
public class BossProjectile : MonoBehaviour
{
    private Vector3 velocity;
    private float lifetime = 3f;
    private int scorePenalty = 3;
    private float slowDuration = 1.8f;
    private float knockbackForce = 6f;
    private GameObject owner;
    private Action<bool> onResolved;
    private bool resolved;

    public void Initialize(
        Vector3 launchVelocity,
        GameObject bossOwner,
        int penalty,
        float slowTime,
        float knockback,
        Action<bool> resolvedCallback)
    {
        velocity = launchVelocity;
        owner = bossOwner;
        scorePenalty = penalty;
        slowDuration = slowTime;
        knockbackForce = knockback;
        onResolved = resolvedCallback;
    }

    private void Update()
    {
        if (resolved) return;

        float dt = Time.deltaTime;
        Vector3 step = velocity * dt;
        float dist = step.magnitude;

        if (dist > 0.001f && Physics.SphereCast(transform.position, 0.25f, step.normalized, out RaycastHit hit, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (owner != null && (hit.collider.gameObject == owner || hit.collider.transform.IsChildOf(owner.transform)))
            {
                transform.position += step;
            }
            else
            {
                HandleImpact(hit.collider);
                return;
            }
        }
        else
        {
            transform.position += step;
        }

        transform.Rotate(Vector3.right, 540f * dt);

        lifetime -= dt;
        if (lifetime <= 0f)
            Resolve(false);
    }

    private void HandleImpact(Collider other)
    {
        PlayerThrower player = other.GetComponentInParent<PlayerThrower>();
        if (player != null)
        {
            BinScoreZone zone = FindFirstObjectByType<BinScoreZone>();
            if (zone != null)
                zone.ApplyPenalty(scorePenalty);

            Vector3 pushDir = new Vector3(velocity.x, 0f, velocity.z).normalized;
            player.ApplyKnockback(pushDir * knockbackForce);
            player.ApplySlow(0.55f, slowDuration);
            player.KnockPaperOutOfHand();
            Resolve(true);
            return;
        }

        Resolve(false);
    }

    private void Resolve(bool hitPlayer)
    {
        if (resolved) return;
        resolved = true;
        onResolved?.Invoke(hitPlayer);
        Destroy(gameObject);
    }
}
