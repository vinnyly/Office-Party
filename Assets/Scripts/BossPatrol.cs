using UnityEngine;
using UnityEngine.AI;

public class BossPatrol : MonoBehaviour
{
    public enum BossPhase
    {
        Phase1 = 1,
        Phase2 = 2,
        Phase3 = 3,
        Enraged = 4
    }

    public enum BossState
    {
        Patrolling,
        Telegraphing,
        ExecutingAttack,
        Recovery
    }

    public enum AttackType
    {
        StaplerToss = 0,
        AuditSweep = 1,
        AngryRush = 2,
        YellShockwave = 3
    }

    [Header("Existing Patrol & References")]
    public Transform[] waypoints;
    public Transform[] players;
    public Animator bossAnimator;
    public float visionRange = 6f;
    public float visionAngle = 60f;
    public PlayerThrower[] playerThrowers;

    [Header("Phase Transitions (Time or Score)")]
    public bool allowScoreTransitions = true;
    public float phase2Time = 35f;
    public float phase3Time = 70f;
    public int phase2Score = 10;
    public int phase3Score = 20;

    [Header("Enrage & Timeout")]
    public float enrageTime = 110f;
    public bool enableHardTimeout = true;
    public float hardTimeoutTime = 150f;

    [Header("Phase Speeds")]
    public float phase1Speed = 2.5f;
    public float phase2Speed = 3.2f;
    public float phase3Speed = 4.0f;
    public float enragedSpeed = 4.9f;

    [Header("Attack Pacing & Cooldowns")]
    public bool unlockAllAttacksInPhase1 = false;
    public float initialGraceDelay = 7f;
    public float globalCooldownPhase1 = 4.5f;
    public float globalCooldownPhase2 = 3.5f;
    public float globalCooldownPhase3 = 2.5f;
    public float globalCooldownEnraged = 1.4f;

    public float staplerCooldown = 8.0f;
    public float auditCooldown = 14.0f;
    public float rushCooldown = 11.0f;
    public float shockwaveCooldown = 13.0f;

    [Header("Attack Tuning")]
    public GameObject staplerPrefab;
    public float staplerScale = 2.0f;
    public float staplerTelegraphTime = 1.5f;
    public float staplerSpeed = 10f;
    public int staplerPenalty = 1;

    public float auditTelegraphTime = 1.6f;
    public float auditDuration = 2.0f;
    public float auditRange = 11f;
    public float auditAngle = 60f;
    public int auditPenalty = 2;

    public float rushTelegraphTime = 1.6f;
    public float rushDuration = 0.75f;
    public float rushDistance = 9f;
    public float rushWidth = 2.0f;
    public int rushPenalty = 2;

    public float shockwaveTelegraphTime = 1.7f;
    public float shockwaveRadius = 6.0f;
    public int shockwavePenalty = 2;

    [Header("Skill Mechanics (Recovery & Clean Dodge)")]
    public float rushMissRecoveryTime = 3.5f;
    public float shockwaveRecoveryTime = 3.0f;
    public int recoveryScoreMultiplier = 2;
    public int cleanDodgeBonus = 2;

    private NavMeshAgent agent;
    private BossPaperWatch paperWatch;
    private BinScoreZone scoreZone;
    private BossHUD hud;
    private BossTelegraphVisuals visuals;
    private PlayerThrower targetPlayer;

    private int currentWaypoint;
    private BossPhase currentPhase = BossPhase.Phase1;
    private BossState currentState = BossState.Patrolling;

    private float fightTime;
    private float stateTimer;
    private float stateDuration;
    private float nextGlobalAttackTime;
    private readonly float[] nextAttackReadyTime = new float[4];
    private int attackRotationOffset;

    private AttackType activeAttack;
    private Vector3 lockedDirection;
    private Vector3 attackOrigin;
    private bool playerStartedInDangerZone;
    private bool rushHitPlayer;
    private bool auditCaughtPlayer;
    private int pendingVolleyCount;
    private bool volleyAnyHit;
    private bool volleyEligibleForDodge;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (bossAnimator == null)
            bossAnimator = GetComponentInChildren<Animator>();

        paperWatch = GetComponent<BossPaperWatch>();
        scoreZone = FindFirstObjectByType<BinScoreZone>();

        hud = GetComponent<BossHUD>();
        if (hud == null) hud = gameObject.AddComponent<BossHUD>();

        visuals = GetComponent<BossTelegraphVisuals>();
        if (visuals == null) visuals = gameObject.AddComponent<BossTelegraphVisuals>();

        ResolvePlayerReference();
    }

    private void Start()
    {
        SplitScreenManager.EnsureInitialized();
        ResolvePlayerReference();
        hud.EnsureUI();
        EnsureTrashBinObstacles();
        nextGlobalAttackTime = initialGraceDelay;

        if (agent != null && waypoints != null && waypoints.Length > 0)
        {
            agent.speed = phase1Speed;
            agent.SetDestination(waypoints[0].position);
        }

        ApplyPhaseSettings(BossPhase.Phase1, announce: false);
    }

    private void ResolvePlayerReference()
    {
        PlayerThrower[] found = FindObjectsByType<PlayerThrower>(FindObjectsSortMode.None);
        if (found != null && found.Length > 0)
        {
            playerThrowers = found;
            players = new Transform[found.Length];
            for (int i = 0; i < found.Length; i++)
                players[i] = found[i].transform;
        }
        targetPlayer = GetNearestPlayer();
    }

    private PlayerThrower GetNearestPlayer()
    {
        if (playerThrowers == null || playerThrowers.Length == 0) return null;

        PlayerThrower best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < playerThrowers.Length; i++)
        {
            PlayerThrower p = playerThrowers[i];
            if (p == null) continue;
            float dSq = (p.transform.position - transform.position).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = p;
            }
        }
        return best;
    }

    private void EnsureTrashBinObstacles()
    {
        MeshRenderer[] renderers = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        for (int i = 0; i < renderers.Length; i++)
        {
            GameObject go = renderers[i].gameObject;
            string lowerName = go.name.ToLowerInvariant();
            if (!lowerName.Contains("trash_bin") && !lowerName.Contains("trash bin"))
                continue;

            NavMeshObstacle obstacle = go.GetComponent<NavMeshObstacle>();
            if (obstacle == null)
                obstacle = go.AddComponent<NavMeshObstacle>();

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds localBounds = mf.sharedMesh.bounds;
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = localBounds.center;
                obstacle.size = new Vector3(
                    localBounds.size.x + 0.04f,
                    localBounds.size.y + 0.1f,
                    localBounds.size.z + 0.04f
                );
            }

            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;
        }
    }

    private void Update()
    {
        if (Time.timeScale == 0f) return;
        if (scoreZone != null && scoreZone.GameEnded)
        {
            visuals.HideAll();
            hud.ClearAlert();
            if (scoreZone != null) scoreZone.ScoreMultiplier = 1;
            return;
        }

        if (playerThrowers == null || playerThrowers.Length == 0)
            ResolvePlayerReference();
        targetPlayer = GetNearestPlayer();

        fightTime += Time.deltaTime;

        UpdatePhaseProgression();
        UpdateHUDTimers();
        UpdateStateMachine();
        UpdateAnimation();
    }

    private void UpdatePhaseProgression()
    {
        if (enableHardTimeout && fightTime >= hardTimeoutTime)
        {
            if (scoreZone != null)
                scoreZone.TriggerTimeoutLose("SHIFT OVER! YOU TOOK TOO LONG!");
            return;
        }

        if (currentPhase != BossPhase.Enraged && fightTime >= enrageTime)
        {
            TransitionToPhase(BossPhase.Enraged);
            return;
        }

        if (currentPhase == BossPhase.Phase1)
        {
            bool timeReached = fightTime >= phase2Time;
            bool scoreReached = allowScoreTransitions && BinScoreZone.SharedScore >= phase2Score;
            if (timeReached || scoreReached)
                TransitionToPhase(BossPhase.Phase2);
        }
        else if (currentPhase == BossPhase.Phase2)
        {
            bool timeReached = fightTime >= phase3Time;
            bool scoreReached = allowScoreTransitions && BinScoreZone.SharedScore >= phase3Score;
            if (timeReached || scoreReached)
                TransitionToPhase(BossPhase.Phase3);
        }
    }

    private void TransitionToPhase(BossPhase nextPhase)
    {
        if (currentPhase == nextPhase) return;
        currentPhase = nextPhase;
        ApplyPhaseSettings(nextPhase, announce: true);
    }

    private void ApplyPhaseSettings(BossPhase phase, bool announce)
    {
        if (agent != null)
        {
            agent.speed = phase switch
            {
                BossPhase.Phase1 => phase1Speed,
                BossPhase.Phase2 => phase2Speed,
                BossPhase.Phase3 => phase3Speed,
                BossPhase.Enraged => enragedSpeed,
                _ => phase1Speed
            };
        }

        if (paperWatch != null)
        {
            switch (phase)
            {
                case BossPhase.Phase1:
                    paperWatch.SetPhaseModifiers(1f, 1f, 1f);
                    break;
                case BossPhase.Phase2:
                    paperWatch.SetPhaseModifiers(1.15f, 1.2f, 0.85f);
                    break;
                case BossPhase.Phase3:
                    paperWatch.SetPhaseModifiers(1.3f, 1.35f, 0.7f);
                    break;
                case BossPhase.Enraged:
                    paperWatch.SetPhaseModifiers(1.5f, 1.6f, 0.5f);
                    break;
            }
        }

        if (announce)
        {
            string msg = phase switch
            {
                BossPhase.Phase2 => "PHASE 2: BOSS IS GETTING SUSPICIOUS!",
                BossPhase.Phase3 => "PHASE 3: OFFICE MELTDOWN!",
                BossPhase.Enraged => "BOSS ENRAGED! ALL ATTACKS ACCELERATED!",
                _ => "PHASE 1"
            };
            Color popupColor = phase == BossPhase.Enraged
                ? new Color(1f, 0.2f, 0.2f, 1f)
                : new Color(1f, 0.75f, 0.2f, 1f);
            hud.ShowSkillPopup(msg, popupColor, 2.6f);
        }
    }

    private void UpdateHUDTimers()
    {
        string label = currentPhase switch
        {
            BossPhase.Phase1 => "PHASE 1 / 3  (Patrol)",
            BossPhase.Phase2 => "PHASE 2 / 3  (Suspicious)",
            BossPhase.Phase3 => "PHASE 3 / 3  (Meltdown)",
            BossPhase.Enraged => "ENRAGED!",
            _ => "BOSS"
        };

        Color color = currentPhase switch
        {
            BossPhase.Phase1 => Color.white,
            BossPhase.Phase2 => new Color(1f, 0.85f, 0.3f, 1f),
            BossPhase.Phase3 => new Color(1f, 0.5f, 0.2f, 1f),
            BossPhase.Enraged => new Color(1f, 0.22f, 0.22f, 1f),
            _ => Color.white
        };

        hud.UpdatePhaseAndTimers(
            label,
            color,
            enrageTime - fightTime,
            hardTimeoutTime - fightTime,
            currentPhase == BossPhase.Enraged,
            enableHardTimeout
        );
    }

    private void UpdateStateMachine()
    {
        switch (currentState)
        {
            case BossState.Patrolling:
                UpdatePatrolMovement();
                TryStartNextAttack();
                break;

            case BossState.Telegraphing:
                UpdateTelegraphState();
                break;

            case BossState.ExecutingAttack:
                UpdateAttackExecutionState();
                break;

            case BossState.Recovery:
                UpdateRecoveryState();
                break;
        }
    }

    private void UpdatePatrolMovement()
    {
        if (agent == null) return;
        agent.isStopped = false;

        // Only close distance when Enraged and far away; otherwise patrol waypoints so the player has room to aim
        if (currentPhase == BossPhase.Enraged && targetPlayer != null)
        {
            float dist = Vector3.Distance(transform.position, targetPlayer.transform.position);
            if (dist > 5.5f)
            {
                agent.SetDestination(targetPlayer.transform.position);
                return;
            }
        }

        if (waypoints == null || waypoints.Length == 0) return;

        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
        {
            currentWaypoint = (currentWaypoint + 1) % waypoints.Length;
            agent.SetDestination(waypoints[currentWaypoint].position);
        }
    }

    private void TryStartNextAttack()
    {
        if (targetPlayer == null || fightTime < nextGlobalAttackTime) return;

        float distToPlayer = Vector3.Distance(transform.position, targetPlayer.transform.position);
        AttackType[] order =
        {
            AttackType.StaplerToss,
            AttackType.AuditSweep,
            AttackType.AngryRush,
            AttackType.YellShockwave
        };

        for (int i = 0; i < order.Length; i++)
        {
            AttackType candidate = order[(i + attackRotationOffset) % order.Length];
            if (!IsAttackUnlocked(candidate)) continue;
            if (fightTime < nextAttackReadyTime[(int)candidate]) continue;
            if (!IsPlayerInAttackRange(candidate, distToPlayer)) continue;

            attackRotationOffset = (attackRotationOffset + 1) % order.Length;
            BeginTelegraph(candidate);
            return;
        }
    }

    private bool IsAttackUnlocked(AttackType type)
    {
        if (unlockAllAttacksInPhase1 || currentPhase == BossPhase.Enraged || currentPhase == BossPhase.Phase3)
            return true;

        return type switch
        {
            AttackType.StaplerToss => true,
            AttackType.AuditSweep => true,
            AttackType.AngryRush => currentPhase >= BossPhase.Phase2,
            AttackType.YellShockwave => currentPhase >= BossPhase.Phase3,
            _ => false
        };
    }

    private bool IsPlayerInAttackRange(AttackType type, float dist)
    {
        return type switch
        {
            AttackType.StaplerToss => dist <= 18f,
            AttackType.AuditSweep => dist <= auditRange + 2f,
            AttackType.AngryRush => dist <= rushDistance + 4f,
            AttackType.YellShockwave => dist <= shockwaveRadius + 3f,
            _ => false
        };
    }

    private void BeginTelegraph(AttackType type)
    {
        activeAttack = type;
        currentState = BossState.Telegraphing;
        stateTimer = 0f;
        attackOrigin = transform.position;

        if (agent != null)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }

        Vector3 toPlayer = targetPlayer.transform.position - transform.position;
        toPlayer.y = 0f;
        lockedDirection = toPlayer.sqrMagnitude > 0.001f ? toPlayer.normalized : transform.forward;
        transform.rotation = Quaternion.LookRotation(lockedDirection);

        float telegraphScale = currentPhase == BossPhase.Enraged ? 0.72f : (currentPhase == BossPhase.Phase3 ? 0.85f : 1f);

        switch (type)
        {
            case AttackType.StaplerToss:
                stateDuration = staplerTelegraphTime * telegraphScale;
                volleyEligibleForDodge = IsAnyPlayerNearLine(attackOrigin, lockedDirection, 18f, 1.4f);
                hud.ShowAlert("INCOMING: STAPLER TOSS!", new Color(0.85f, 0.2f, 0.1f, 0.88f));
                break;

            case AttackType.AuditSweep:
                stateDuration = auditTelegraphTime * telegraphScale;
                hud.ShowAlert("SURPRISE AUDIT! STAND STILL OR TAKE COVER!", new Color(0.85f, 0.5f, 0.05f, 0.9f));
                break;

            case AttackType.AngryRush:
                stateDuration = rushTelegraphTime * telegraphScale;
                playerStartedInDangerZone = IsAnyPlayerNearLine(attackOrigin, lockedDirection, rushDistance, rushWidth * 0.5f + 0.5f);
                hud.ShowAlert("BOSS CHARGING! DODGE THE RED LANE!", new Color(0.9f, 0.12f, 0.12f, 0.9f));
                break;

            case AttackType.YellShockwave:
                stateDuration = shockwaveTelegraphTime * telegraphScale;
                playerStartedInDangerZone = IsAnyPlayerInRadius(transform.position, shockwaveRadius);
                hud.ShowAlert("BOSS MELTDOWN! BACK AWAY FROM THE RING!", new Color(0.9f, 0.1f, 0.25f, 0.9f));
                break;
        }
    }

    private void UpdateTelegraphState()
    {
        stateTimer += Time.deltaTime;
        float progress = Mathf.Clamp01(stateTimer / Mathf.Max(0.05f, stateDuration));

        switch (activeAttack)
        {
            case AttackType.StaplerToss:
                if (targetPlayer != null && progress < 0.5f)
                {
                    Vector3 toPlayer = targetPlayer.transform.position - transform.position;
                    toPlayer.y = 0f;
                    if (toPlayer.sqrMagnitude > 0.001f)
                        lockedDirection = toPlayer.normalized;
                }
                transform.rotation = Quaternion.LookRotation(lockedDirection);
                visuals.ShowLane(transform.position, lockedDirection, 16f, 0.5f, new Color(1f, 0.25f, 0.15f, 0.55f + 0.3f * progress));
                break;

            case AttackType.AuditSweep:
                transform.rotation = Quaternion.LookRotation(lockedDirection);
                visuals.ShowCone(transform.position, lockedDirection, auditRange, auditAngle, new Color(1f, 0.65f, 0.05f, 0.3f + 0.25f * progress));
                break;

            case AttackType.AngryRush:
                transform.rotation = Quaternion.LookRotation(lockedDirection);
                visuals.ShowLane(attackOrigin, lockedDirection, rushDistance, rushWidth, new Color(1f, 0.12f, 0.12f, 0.35f + 0.45f * progress));
                break;

            case AttackType.YellShockwave:
                visuals.ShowExpandingCircle(transform.position, shockwaveRadius, progress);
                break;
        }

        if (stateTimer >= stateDuration)
            BeginAttackExecution();
    }

    private void BeginAttackExecution()
    {
        currentState = BossState.ExecutingAttack;
        stateTimer = 0f;
        visuals.HideAll();

        switch (activeAttack)
        {
            case AttackType.StaplerToss:
                FireStaplerVolley();
                FinishAttack(enterRecovery: false, recoveryDuration: 0f);
                break;

            case AttackType.AuditSweep:
                stateDuration = auditDuration;
                auditCaughtPlayer = false;
                if (paperWatch != null) paperWatch.IsPaused = true;
                break;

            case AttackType.AngryRush:
                stateDuration = rushDuration;
                rushHitPlayer = false;
                break;

            case AttackType.YellShockwave:
                TriggerShockwave();
                FinishAttack(enterRecovery: true, recoveryDuration: shockwaveRecoveryTime);
                break;
        }
    }

    private void UpdateAttackExecutionState()
    {
        stateTimer += Time.deltaTime;

        if (activeAttack == AttackType.AngryRush)
        {
            float dashSpeed = rushDistance / Mathf.Max(0.1f, rushDuration);
            if (agent != null)
                agent.Move(lockedDirection * (dashSpeed * Time.deltaTime));
            else
                transform.position += lockedDirection * (dashSpeed * Time.deltaTime);

            if (!rushHitPlayer && playerThrowers != null)
            {
                for (int i = 0; i < playerThrowers.Length; i++)
                {
                    PlayerThrower p = playerThrowers[i];
                    if (p == null) continue;
                    Vector3 delta = p.transform.position - transform.position;
                    delta.y = 0f;
                    if (delta.magnitude <= 1.4f)
                    {
                        rushHitPlayer = true;
                        if (scoreZone != null) scoreZone.ApplyPenalty(rushPenalty);
                        p.ApplyKnockback(lockedDirection * 9f);
                        p.ApplySlow(0.5f, 2f);
                        p.KnockPaperOutOfHand();
                    }
                }
            }

            if (stateTimer >= stateDuration)
            {
                if (!rushHitPlayer && playerStartedInDangerZone)
                    AwardCleanDodge("CLEAN DODGE! +" + cleanDodgeBonus);

                FinishAttack(enterRecovery: !rushHitPlayer, recoveryDuration: rushMissRecoveryTime);
            }
        }
        else if (activeAttack == AttackType.AuditSweep)
        {
            float t = Mathf.Clamp01(stateTimer / Mathf.Max(0.1f, stateDuration));
            float sweepOffset = Mathf.Sin(t * Mathf.PI * 2f) * 35f;
            Vector3 sweepDir = Quaternion.Euler(0f, sweepOffset, 0f) * lockedDirection;
            transform.rotation = Quaternion.LookRotation(sweepDir);
            visuals.ShowCone(transform.position, sweepDir, auditRange, auditAngle, new Color(1f, 0.25f, 0.05f, 0.5f));

            if (!auditCaughtPlayer && playerThrowers != null)
            {
                Vector3 eyePos = transform.position + Vector3.up * 1.4f;
                for (int i = 0; i < playerThrowers.Length; i++)
                {
                    PlayerThrower p = playerThrowers[i];
                    if (p == null) continue;

                    Vector3 playerCenter = p.transform.position + Vector3.up * 1f;
                    Vector3 toPlayer = playerCenter - eyePos;
                    float dist = toPlayer.magnitude;

                    if (dist <= auditRange && Vector3.Angle(sweepDir, new Vector3(toPlayer.x, 0f, toPlayer.z)) <= auditAngle * 0.5f)
                    {
                        bool hasLOS = !Physics.Raycast(eyePos, toPlayer.normalized, out RaycastHit hit, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                                      || hit.transform == p.transform
                                      || hit.transform.IsChildOf(p.transform);

                        if (hasLOS && (p.IsMoving || p.IsHoldingPaper))
                        {
                            auditCaughtPlayer = true;
                            if (scoreZone != null) scoreZone.ApplyPenalty(auditPenalty);
                            p.KnockPaperOutOfHand();
                            p.ApplySlow(0.6f, 1.5f);
                            break;
                        }
                    }
                }
            }

            if (stateTimer >= stateDuration)
            {
                if (paperWatch != null) paperWatch.IsPaused = false;
                if (!auditCaughtPlayer)
                    AwardCleanDodge("AUDIT EVADED! +" + cleanDodgeBonus);

                FinishAttack(enterRecovery: false, recoveryDuration: 0f);
            }
        }
    }

    private void FireStaplerVolley()
    {
        int count = (currentPhase == BossPhase.Phase3 || currentPhase == BossPhase.Enraged) ? 3 : 1;
        float spreadStep = 14f;
        pendingVolleyCount = count;
        volleyAnyHit = false;

        Vector3 spawnPos = transform.position + Vector3.up * 1.3f + lockedDirection * 0.8f;
        GameObject sourcePrefab = staplerPrefab != null ? staplerPrefab : GameObject.Find("stapler (1)");

        for (int i = 0; i < count; i++)
        {
            float angleOffset = count == 1 ? 0f : (i - 1) * spreadStep;
            Vector3 dir = Quaternion.Euler(0f, angleOffset, 0f) * lockedDirection;

            GameObject projObj;
            if (sourcePrefab != null)
            {
                projObj = Instantiate(sourcePrefab, spawnPos, Quaternion.LookRotation(dir));
                projObj.name = "BossStaplerProjectile";
                projObj.transform.localScale = Vector3.one * Mathf.Max(0.5f, staplerScale);

                Collider[] colliders = projObj.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < colliders.Length; c++)
                    colliders[c].enabled = false;
            }
            else
            {
                projObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                projObj.name = "BossStaplerProjectile";
                projObj.transform.position = spawnPos;
                projObj.transform.localScale = new Vector3(0.28f, 0.18f, 0.42f);
                projObj.transform.rotation = Quaternion.LookRotation(dir);

                Collider col = projObj.GetComponent<Collider>();
                if (col != null) col.enabled = false;

                Renderer rend = projObj.GetComponent<Renderer>();
                if (rend != null)
                {
                    Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                    if (shader == null) shader = Shader.Find("Unlit/Color");
                    if (shader != null)
                    {
                        Material mat = new Material(shader);
                        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.95f, 0.15f, 0.15f, 1f));
                        if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.95f, 0.15f, 0.15f, 1f));
                        rend.sharedMaterial = mat;
                    }
                }
            }

            BossProjectile proj = projObj.AddComponent<BossProjectile>();
            proj.Initialize(dir * staplerSpeed, gameObject, staplerPenalty, 1.8f, 6.5f, OnVolleyProjectileResolved);
        }
    }

    private void OnVolleyProjectileResolved(bool hitPlayer)
    {
        if (hitPlayer) volleyAnyHit = true;
        pendingVolleyCount--;

        if (pendingVolleyCount <= 0 && !volleyAnyHit && volleyEligibleForDodge)
            AwardCleanDodge("CLEAN DODGE! +" + cleanDodgeBonus);
    }

    private void TriggerShockwave()
    {
        if (playerThrowers == null || playerThrowers.Length == 0) return;

        bool hitAny = false;
        for (int i = 0; i < playerThrowers.Length; i++)
        {
            PlayerThrower p = playerThrowers[i];
            if (p == null) continue;

            Vector3 delta = p.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude <= shockwaveRadius)
            {
                hitAny = true;
                if (scoreZone != null) scoreZone.ApplyPenalty(shockwavePenalty);
                Vector3 push = delta.sqrMagnitude > 0.001f ? delta.normalized : transform.forward;
                p.ApplyKnockback(push * 8.5f);
                p.ApplySlow(0.45f, 2.2f);
                p.KnockPaperOutOfHand();
            }
        }

        if (!hitAny && playerStartedInDangerZone)
            AwardCleanDodge("CLEAN DODGE! +" + cleanDodgeBonus);
    }

    private void FinishAttack(bool enterRecovery, float recoveryDuration)
    {
        visuals.HideAll();

        float cooldownScale = currentPhase switch
        {
            BossPhase.Phase1 => 1f,
            BossPhase.Phase2 => 0.85f,
            BossPhase.Phase3 => 0.7f,
            BossPhase.Enraged => 0.5f,
            _ => 1f
        };

        float baseCooldown = activeAttack switch
        {
            AttackType.StaplerToss => staplerCooldown,
            AttackType.AuditSweep => auditCooldown,
            AttackType.AngryRush => rushCooldown,
            AttackType.YellShockwave => shockwaveCooldown,
            _ => 6f
        };

        nextAttackReadyTime[(int)activeAttack] = fightTime + (baseCooldown * cooldownScale);

        float globalCd = currentPhase switch
        {
            BossPhase.Phase1 => globalCooldownPhase1,
            BossPhase.Phase2 => globalCooldownPhase2,
            BossPhase.Phase3 => globalCooldownPhase3,
            BossPhase.Enraged => globalCooldownEnraged,
            _ => globalCooldownPhase1
        };
        nextGlobalAttackTime = fightTime + globalCd;

        if (enterRecovery && recoveryDuration > 0f)
        {
            currentState = BossState.Recovery;
            stateTimer = 0f;
            stateDuration = recoveryDuration;
            if (paperWatch != null) paperWatch.IsPaused = true;
            if (scoreZone != null) scoreZone.ScoreMultiplier = Mathf.Max(1, recoveryScoreMultiplier);
            hud.ShowAlert($"BOSS WINDED! {recoveryScoreMultiplier}x BIN POINTS!", new Color(0.15f, 0.65f, 0.28f, 0.9f));
        }
        else
        {
            currentState = BossState.Patrolling;
            hud.ClearAlert();
            if (agent != null) agent.isStopped = false;
        }
    }

    private void UpdateRecoveryState()
    {
        stateTimer += Time.deltaTime;
        visuals.ShowRecoveryRing(transform.position);

        if (stateTimer >= stateDuration)
        {
            visuals.HideAll();
            hud.ClearAlert();
            if (paperWatch != null) paperWatch.IsPaused = false;
            if (scoreZone != null) scoreZone.ScoreMultiplier = 1;
            currentState = BossState.Patrolling;
            if (agent != null) agent.isStopped = false;
        }
    }

    private void AwardCleanDodge(string message)
    {
        if (scoreZone != null)
            scoreZone.AddScore(cleanDodgeBonus);
        hud.ShowSkillPopup(message, new Color(0.3f, 1f, 0.45f, 1f), 1.6f);
    }

    private bool IsAnyPlayerNearLine(Vector3 origin, Vector3 flatDir, float length, float halfWidth)
    {
        if (playerThrowers == null) return false;
        for (int i = 0; i < playerThrowers.Length; i++)
        {
            PlayerThrower p = playerThrowers[i];
            if (p == null) continue;
            Vector3 toPlayer = p.transform.position - origin;
            toPlayer.y = 0f;
            float forwardProj = Vector3.Dot(toPlayer, flatDir);
            if (forwardProj < -0.5f || forwardProj > length) continue;
            if (Vector3.Cross(flatDir, toPlayer).magnitude <= halfWidth)
                return true;
        }
        return false;
    }

    private bool IsAnyPlayerInRadius(Vector3 origin, float radius)
    {
        if (playerThrowers == null) return false;
        for (int i = 0; i < playerThrowers.Length; i++)
        {
            PlayerThrower p = playerThrowers[i];
            if (p != null && Vector3.Distance(origin, p.transform.position) <= radius)
                return true;
        }
        return false;
    }

    private void UpdateAnimation()
    {
        if (bossAnimator == null) return;

        float speed = agent != null ? agent.velocity.magnitude : 0f;
        if (HasParameter(bossAnimator, "Speed"))
            bossAnimator.SetFloat("Speed", speed);
        else if (speed > 0.1f && bossAnimator.HasState(0, Animator.StringToHash("Walk")))
            bossAnimator.Play("Walk");
    }

    private bool HasParameter(Animator anim, string paramName)
    {
        if (anim == null || string.IsNullOrEmpty(paramName)) return false;
        foreach (AnimatorControllerParameter param in anim.parameters)
        {
            if (param.name == paramName) return true;
        }
        return false;
    }
}
