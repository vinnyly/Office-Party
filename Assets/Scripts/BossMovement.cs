using System.Collections.Generic;
using UnityEngine;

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
    private int patrolIndex;

    private static readonly Vector2Int[] Directions =
    {
        Vector2Int.up,
        Vector2Int.right,
        Vector2Int.down,
        Vector2Int.left
    };

    public float BaseSpeed => cellsPerSecond;
    public float CurrentSpeed => currentCellsPerSecond;

    public PlayerMovement Captive { get; private set; }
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
        if (Captive == null)
            return;
        Captive.DropAt(grid.WorldToCell(transform.position));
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

    private void LateUpdate()
    {
        if (characterAnimator != null && characterAnimator.runtimeAnimatorController != null)
            characterAnimator.SetBool(IsWalking, lastWalkFrame == Time.frameCount);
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

    // Shuffles the nine corners and intersections into a repeatable route.
    private void GeneratePatrol(int seed)
    {
        patrol.Clear();

        int spacing = BoardGrid.Size / 2;

        for (int x = 0; x < BoardGrid.Size; x += spacing)
        {
            for (int y = 0; y < BoardGrid.Size; y += spacing)
            {
                patrol.Add(new Vector2Int(x, y));
            }
        }

        System.Random random = new System.Random(seed);

        for (int i = patrol.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);

            Vector2Int temporary = patrol[i];
            patrol[i] = patrol[j];
            patrol[j] = temporary;
        }

        patrolIndex = 0;
    }

    // Each beat covers one adjacent tile and includes a pause at its center.
    public void Tick(float deltaTime)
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
        stepProgress += currentCellsPerSecond * deltaTime;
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

    private bool IsVisible(PlayerMovement player)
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

    // Uses breadth-first search to find one step along a shortest valid path.
    private Vector2Int FindNextStep(Vector2Int goal)
    {
        if (currentCell == goal)
            return currentCell;

        Queue<Vector2Int> frontier = new Queue<Vector2Int>();

        Dictionary<Vector2Int, Vector2Int> previous =
            new Dictionary<Vector2Int, Vector2Int>();

        frontier.Enqueue(currentCell);
        previous[currentCell] = currentCell;

        while (frontier.Count > 0)
        {
            Vector2Int cell = frontier.Dequeue();

            if (cell == goal)
            {
                Vector2Int next = goal;

                while (previous[next] != currentCell)
                {
                    next = previous[next];
                }

                return next;
            }

            foreach (Vector2Int direction in Directions)
            {
                Vector2Int next = cell + direction;

                if (!grid.IsWalkable(next) || previous.ContainsKey(next))
                    continue;

                previous[next] = cell;
                frontier.Enqueue(next);
            }
        }

        return currentCell;
    }

    // Positions the boss's pivot at the correct height above a cell.
    private Vector3 GetPosition(Vector2Int cell)
    {
        return grid.CellToWorld(cell) + Vector3.up * heightOffset;
    }
}
