using UnityEngine;
using UnityEngine.AI;

public class BossPatrol : MonoBehaviour
{
    public Transform[] waypoints;
    public Transform[] players;
    public Animator bossAnimator; // Assign the Animator from Manager_Rig or BossNPC
    public float visionRange = 6f;
    public float visionAngle = 60f;
    public PlayerThrower[] playerThrowers;

    private NavMeshAgent agent;
    private int currentWaypoint = 0;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        if (bossAnimator == null)
            bossAnimator = GetComponentInChildren<Animator>();

        if (waypoints != null && waypoints.Length > 0)
            agent.SetDestination(waypoints[0].position);
    }

    void Update()
    {
        Patrol();
        UpdateAnimation();
        CheckForSlacking();
    }

    void Patrol()
    {
        if (waypoints == null || waypoints.Length == 0) return;

        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
        {
            currentWaypoint = (currentWaypoint + 1) % waypoints.Length;
            agent.SetDestination(waypoints[currentWaypoint].position);
        }
    }

    void UpdateAnimation()
    {
        if (bossAnimator == null) return;

        float speed = agent.velocity.magnitude;
        if (HasParameter(bossAnimator, "Speed"))
        {
            bossAnimator.SetFloat("Speed", speed);
        }
        else if (speed > 0.1f)
        {
            bossAnimator.Play("Walk");
        }
    }

    bool HasParameter(Animator anim, string paramName)
    {
        foreach (AnimatorControllerParameter param in anim.parameters)
        {
            if (param.name == paramName) return true;
        }
        return false;
    }

    void CheckForSlacking()
    {
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null) continue;

            Vector3 dirToPlayer = (players[i].position - transform.position).normalized;
            float dist = Vector3.Distance(transform.position, players[i].position);

            if (dist <= visionRange && Vector3.Angle(transform.forward, dirToPlayer) <= visionAngle * 0.5f)
            {
                if (!Physics.Raycast(transform.position + Vector3.up, dirToPlayer, out RaycastHit hit, dist)
                    || hit.transform == players[i])
                {
                    if (playerThrowers != null && playerThrowers.Length > i && playerThrowers[i] != null && playerThrowers[i].enabled)
                    {
                        Debug.Log($"Boss caught {players[i].name} slacking off!");
                    }
                }
            }
        }
    }
}