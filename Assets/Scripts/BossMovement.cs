using System.Collections.Generic;
using UnityEngine;

public enum PatrolStyle
{
    Outer,
    Inner,
    Mixed,
    Zigzag
}

public class BossMovement : MonoBehaviour
{
    [SerializeField]
    private Vector2Int startCell = new Vector2Int(4, 4);

    [SerializeField, Min(0.01f)]
    private float cellsPerSecond = 2f;

    [SerializeField, Range(0.1f, 0.9f), Tooltip("Fraction of each step spent moving. The boss waits at the tile center for the rest.")]
    private float stepTravelFraction = 0.35f;

    [SerializeField]
    private float heightOffset = 1f;

    [SerializeField] private GameObject stunStarsPrefab;
    private Transform stunStars;
    private Transform stunHead;
    private float stunHeight;

    private BoardGrid grid;
    private PlayerMovement[] players;
    private static readonly int IsWalking = Animator.StringToHash("IsWalking");
    private Animator characterAnimator;
    private int lastWalkFrame = -1;

    private float currentCellsPerSecond;
    private Vector2Int currentCell;
    private Vector2Int destinationCell;
    private Vector3 targetPosition;
    private bool stepInProgress;
    private float stepProgress;

    private const double TargetLockSeconds = 5.0;
    private PlayerMovement chaseTarget;
    private Vector2Int chaseDirection;
    private double movementTime;
    private double canRetargetAt;

    private readonly List<Vector2Int> patrol = new List<Vector2Int>();
    private readonly Queue<Vector2Int> frontier = new Queue<Vector2Int>(BoardGrid.Size * BoardGrid.Size);
    private readonly Dictionary<Vector2Int, int[,]> patrolDistances = new Dictionary<Vector2Int, int[,]>();
    private int patrolIndex;

    private static readonly Vector2Int[] Directions =
    {
        Vector2Int.up,
        Vector2Int.right,
        Vector2Int.down,
        Vector2Int.left
    };

    public PatrolStyle CurrentPatrolStyle { get; private set; }

    public float BaseSpeed => cellsPerSecond;
    public float CurrentSpeed => currentCellsPerSecond;

    public PlayerMovement Captive { get; private set; }
    internal bool OccupiesCell(Vector2Int cell) => cell == currentCell || (stepInProgress && cell == destinationCell);
    public Transform Facing => characterAnimator != null ? characterAnimator.transform : transform;
    private RuntimeAnimatorController normalController;
    private System.Random escapeRandom;
    private Vector2Int lastDirection;
    private readonly Vector2Int[] escapeOptions = new Vector2Int[4];

    public Vector3 CarryAnchor
    {
        get
        {
            if (characterAnimator != null && characterAnimator.isHuman)
            {
                var left = characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
                var right = characterAnimator.GetBoneTransform(HumanBodyBones.RightHand);
                if (left != null && right != null)
                    return (left.position + right.position) * 0.5f;
            }
            return transform.position + (Vector3.up + Facing.forward * 0.35f) * grid.cellSize;
        }
    }

    public void PickUp(PlayerMovement player, RuntimeAnimatorController bossCarry, RuntimeAnimatorController flailing)
    {
        Captive = player;
        chaseTarget = null;
        chaseDirection = Vector2Int.zero;
        canRetargetAt = 0;
        if (characterAnimator != null && bossCarry != null)
            characterAnimator.runtimeAnimatorController = bossCarry;
        player.BeginCarry(this, flailing);
    }

    public void Release()
    {
        ReleaseCaptive(Vector2Int.zero);
    }

    public void Rescue(PlayerMovement rescuer, Vector3 awayFromRescuer)
    {
        if (Mathf.Approximately(awayFromRescuer.x, 0f) && Mathf.Approximately(awayFromRescuer.z, 0f))
            awayFromRescuer = Facing.forward;
        Vector2Int direction = Mathf.Abs(awayFromRescuer.x) > Mathf.Abs(awayFromRescuer.z)
            ? (awayFromRescuer.x > 0f ? Vector2Int.right : Vector2Int.left)
            : (awayFromRescuer.z > 0f ? Vector2Int.up : Vector2Int.down);
        rescuer.StopAtBoss(grid.WorldToCell(transform.position), direction);
        ReleaseCaptive(direction);
    }

    private void ReleaseCaptive(Vector2Int direction)
    {
        if (Captive == null)
            return;
        Captive.DropAt(grid.WorldToCell(transform.position), direction);
        Captive = null;
        if (characterAnimator != null)
            characterAnimator.runtimeAnimatorController = normalController;
        lastWalkFrame = -1;
    }

    private Vector2Int ChooseEscapeCell()
    {
        // Keep a clear heading. At a junction, prefer clear routes over occupied sightlines.
        int count = 0;
        int bestRank = -1;
        foreach (var direction in Directions)
        {
            if (!grid.IsWalkable(currentCell + direction))
                continue;

            bool clear = true;
            foreach (var player in players)
            {
                if (!IsVisible(player))
                    continue;
                Vector3 offset = player.Position - transform.position;
                if (offset.x * direction.x + offset.z * direction.y > 0f)
                {
                    clear = false;
                    break;
                }
            }

            int rank = !clear ? 0 : direction == lastDirection ? 3 : direction == -lastDirection ? 1 : 2;
            if (rank < bestRank)
                continue;
            if (rank > bestRank)
            {
                bestRank = rank;
                count = 0;
            }
            escapeOptions[count++] = direction;
        }
        return count == 0 ? currentCell : currentCell + escapeOptions[escapeRandom.Next(count)];
    }

    // The gameplay timer drives the orbit, including pauses between rounds.
    public void SetStunRemaining(double seconds)
    {
        if (seconds <= 0)
        {
            if (stunStars != null)
                stunStars.gameObject.SetActive(false);
            return;
        }

        if (stunStars == null)
        {
            if (stunStarsPrefab == null)
                return;
            stunStars = Instantiate(stunStarsPrefab, transform).transform;
            Transform foot = null;
            if (characterAnimator != null && characterAnimator.isHuman)
            {
                stunHead = characterAnimator.GetBoneTransform(HumanBodyBones.Head);
                foot = characterAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            }
            stunHeight = stunHead != null && foot != null
                ? Vector3.Distance(stunHead.position, foot.position)
                : grid.cellSize;
            // The prefab is modeled in units of character height.
            stunStars.localScale = Vector3.one * (stunHeight / Mathf.Max(0.001f, transform.lossyScale.y));
        }

        if (!stunStars.gameObject.activeSelf)
            stunStars.gameObject.SetActive(true);
        stunStars.rotation = Quaternion.Euler(0f, (float)seconds * -210f, 0f);
        PositionStunStars();
    }

    private void PositionStunStars()
    {
        Vector3 head = stunHead != null ? stunHead.position : transform.position + Vector3.up * stunHeight;
        stunStars.position = head + Vector3.up * (stunHeight * 0.22f);
    }

    private void LateUpdate()
    {
        if (characterAnimator != null && characterAnimator.runtimeAnimatorController != null)
            characterAnimator.SetBool(IsWalking, lastWalkFrame == Time.frameCount);
        if (stunStars != null && stunStars.gameObject.activeSelf)
            PositionStunStars();
    }

    // Resets the boss at its base speed and builds the patrol for this round's seed.
    public bool Initialize(
        BoardGrid board,
        PlayerMovement[] trackedPlayers,
        int seed)
    {
        return Initialize(board, trackedPlayers, seed, cellsPerSecond);
    }

    // Resets the boss with an explicit starting speed and builds the patrol for this seed.
    public bool Initialize(
        BoardGrid board,
        PlayerMovement[] trackedPlayers,
        int seed,
        float initialSpeed)
    {
        if (grid != board)
            patrolDistances.Clear();
        grid = board;
        players = trackedPlayers;

        if (!grid.IsWalkable(startCell) || initialSpeed <= 0f)
        {
            Debug.LogError(
                "Boss needs a walkable Start Cell and positive speed.",
                this
            );

            return false;
        }

        SetStunRemaining(0);
        currentCellsPerSecond = initialSpeed;
        characterAnimator = GetComponentInChildren<Animator>(true);
        normalController = characterAnimator != null ? characterAnimator.runtimeAnimatorController : null;
        escapeRandom = new System.Random(seed);
        lastDirection = Vector2Int.zero;
        lastWalkFrame = -1;
        currentCell = startCell;
        transform.position = GetPosition(startCell);
        stepInProgress = false;
        stepProgress = 0f;
        chaseTarget = null;
        chaseDirection = Vector2Int.zero;
        movementTime = 0;
        canRetargetAt = 0;

        GeneratePatrol(seed);
        return true;
    }

    // Updates the boss's runtime movement speed without mutating the Inspector base speed.
    public void SetSpeed(float newCellsPerSecond)
    {
        currentCellsPerSecond = Mathf.Max(0.01f, newCellsPerSecond);
    }

    // Each leg follows a corridor between junctions. The last leg reconnects to the first.
    private void GeneratePatrol(int seed)
    {
        // Saved match seeds start at 1. Cycling them gives all four styles in four games.
        CurrentPatrolStyle = (PatrolStyle)((seed % 4 + 3) % 4);
        var random = new System.Random(seed);

        // Rotate the route, choose its traversal direction, and vary its starting waypoint.
        Vector2Int north = Directions[random.Next(Directions.Length)];
        Vector2Int east = new Vector2Int(north.y, -north.x);
        Vector2Int south = -north;
        Vector2Int west = -east;
        Vector2Int ne = north + east, nw = north + west;
        Vector2Int se = south + east, sw = south + west;
        Vector2Int center = Vector2Int.zero;

        Vector2Int[] route = CurrentPatrolStyle switch
        {
            // A perimeter lap, then one shortcut through the middle.
            PatrolStyle.Outer => new[] { north, ne, east, se, south, sw, west, nw, north, center, south, sw, west, nw },
            // Cross both central corridors, doubling back at their ends.
            PatrolStyle.Inner => new[] { north, center, south, center, west, center, east, center },
            // Alternate two perimeter legs with a crossing through the center.
            PatrolStyle.Mixed => new[] { north, ne, east, center, west, sw, south, center },
            // Loop through all four quadrants, turning ninety degrees at every junction.
            PatrolStyle.Zigzag => new[] { north, ne, east, center, south, se, east, center,
                                         north, nw, west, center, south, sw, west, center },
            _ => throw new System.InvalidOperationException("Unknown boss patrol style.")
        };

        int spacing = BoardGrid.Size / 2;
        Vector2Int boardCenter = new Vector2Int(spacing, spacing);
        int offset = random.Next(route.Length);
        int direction = random.Next(2) == 0 ? 1 : -1;
        int nearestDistance = int.MaxValue;
        patrol.Clear();
        for (int i = 0; i < route.Length; i++)
        {
            Vector2Int waypoint = boardCenter + route[offset] * spacing;
            patrol.Add(waypoint);
            int distance = (waypoint - currentCell).sqrMagnitude;
            if (distance < nearestDistance)
            {
                patrolIndex = i;
                nearestDistance = distance;
            }
            offset = (offset + direction + route.Length) % route.Length;
        }
    }

    // Each beat covers one adjacent tile and includes a pause at its center.
    public void Tick(float deltaTime, float? movementSpeed = null)
    {
        if (deltaTime <= 0f)
            return;

        double decisionTime = movementTime;
        movementTime += deltaTime;
        if (!stepInProgress)
        {
            destinationCell = Captive == null ? ChooseNextCell(decisionTime) : ChooseEscapeCell();

            if (destinationCell == currentCell)
            {
                stepProgress = 0f;
                return;
            }

            targetPosition = GetPosition(destinationCell);
            stepInProgress = true;
        }

        Vector3 previousPosition = transform.position;
        stepProgress += (movementSpeed ?? currentCellsPerSecond) * deltaTime;
        transform.position = Vector3.Lerp(
            GetPosition(currentCell),
            targetPosition,
            stepProgress / stepTravelFraction
        );

        if (transform.position != previousPosition)
        {
            lastWalkFrame = Time.frameCount;
            lastDirection = destinationCell - currentCell;
            Facing.forward = new Vector3(lastDirection.x, 0f, lastDirection.y);
        }

        if (stepProgress >= 1f || Mathf.Approximately(stepProgress, 1f))
        {
            currentCell = destinationCell;
            stepInProgress = false;
            // Carry fractional time forward, while showing at most one tile per tick.
            stepProgress = Mathf.Max(0f, stepProgress - 1f) % 1f;
        }
    }

    private Vector2Int ChooseNextCell(double decisionTime)
    {
        PlayerMovement visibleTarget;
        if (decisionTime < canRetargetAt)
            visibleTarget = IsVisible(chaseTarget) ? chaseTarget : null;
        else
            visibleTarget = FindNearestVisiblePlayer();

        // Out of sight, follow the last observed heading until the corridor ends.
        Vector2Int direction = chaseDirection;
        if (visibleTarget != null)
        {
            Vector3 offset = visibleTarget.Position - transform.position;
            direction = Mathf.Abs(offset.x) > Mathf.Abs(offset.z)
                ? new Vector2Int(System.Math.Sign(offset.x), 0)
                : new Vector2Int(0, System.Math.Sign(offset.z));
            if (direction == Vector2Int.zero)
                return currentCell;
        }

        Vector2Int next = currentCell + direction;
        if (direction != Vector2Int.zero && grid.IsWalkable(next))
        {
            if (visibleTarget != null && (visibleTarget != chaseTarget || chaseDirection == Vector2Int.zero))
            {
                chaseTarget = visibleTarget;
                canRetargetAt = decisionTime + TargetLockSeconds;
            }
            chaseDirection = direction;
            return next;
        }

        chaseDirection = Vector2Int.zero;
        if (currentCell == patrol[patrolIndex])
        {
            patrolIndex = (patrolIndex + 1) % patrol.Count;
        }

        return FindNextStep(patrol[patrolIndex]);
    }

    // Reports current visibility independently of the boss's previous decision.
    public bool CanSeeAnyPlayer()
    {
        foreach (PlayerMovement player in players)
        {
            if (IsVisible(player))
                return true;
        }
        return false;
    }

    internal bool IsVisible(PlayerMovement player)
    {
        return player != null && player.isActiveAndEnabled && !player.IsCaptured && HasLineOfSight(player.Position);
    }

    private PlayerMovement FindNearestVisiblePlayer()
    {
        PlayerMovement nearest = null;
        float nearestDistance = float.PositiveInfinity;

        foreach (PlayerMovement player in players)
        {
            if (!IsVisible(player))
                continue;

            Vector3 offset = player.Position - transform.position;
            float distance = Mathf.Abs(offset.x) + Mathf.Abs(offset.z);
            if (distance < nearestDistance || (distance == nearestDistance && player == chaseTarget))
            {
                nearest = player;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    // Checks horizontal or vertical alignment and treats blocked cells as walls.
    private bool HasLineOfSight(Vector3 target)
    {
        Vector3 difference = target - transform.position;
        float tolerance = grid.cellSize * 0.001f;

        if (Mathf.Abs(difference.x) > tolerance &&
            Mathf.Abs(difference.z) > tolerance)
        {
            return false;
        }

        Vector2Int cell = grid.WorldToCell(transform.position);
        Vector2Int goal = grid.WorldToCell(target);

        if (!grid.IsWalkable(cell) || !grid.IsWalkable(goal))
            return false;

        if (cell.x != goal.x && cell.y != goal.y)
            return false;

        Vector2Int step = new Vector2Int(
            System.Math.Sign(goal.x - cell.x),
            System.Math.Sign(goal.y - cell.y)
        );

        while (cell != goal)
        {
            cell += step;

            if (!grid.IsWalkable(cell))
                return false;
        }

        return true;
    }

    // Directions keeps the original tie order when two shortest paths are available.
    private Vector2Int FindNextStep(Vector2Int goal)
    {
        if (currentCell == goal || !grid.IsWalkable(goal))
            return currentCell;

        if (!patrolDistances.TryGetValue(goal, out int[,] distances))
        {
            distances = BuildPatrolDistances(goal);
            patrolDistances.Add(goal, distances);
        }

        int distance = distances[currentCell.x, currentCell.y];
        foreach (Vector2Int direction in Directions)
        {
            Vector2Int next = currentCell + direction;
            if (grid.IsWalkable(next) && distances[next.x, next.y] == distance - 1)
                return next;
        }
        return currentCell;
    }

    // The boss uses fixed corridors. Round 2 props affect only player walkability.
    private int[,] BuildPatrolDistances(Vector2Int goal)
    {
        var distances = new int[BoardGrid.Size, BoardGrid.Size];
        distances[goal.x, goal.y] = 1; // Zero represents an unvisited cell.
        frontier.Enqueue(goal);

        while (frontier.Count > 0)
        {
            Vector2Int cell = frontier.Dequeue();
            int nextDistance = distances[cell.x, cell.y] + 1;
            foreach (Vector2Int direction in Directions)
            {
                Vector2Int next = cell + direction;
                if (!grid.IsWalkable(next) || distances[next.x, next.y] != 0)
                    continue;

                distances[next.x, next.y] = nextDistance;
                frontier.Enqueue(next);
            }
        }
        return distances;
    }

    // Positions the boss's pivot at the correct height above a cell.
    private Vector3 GetPosition(Vector2Int cell)
    {
        return grid.CellToWorld(cell) + Vector3.up * heightOffset;
    }
}
