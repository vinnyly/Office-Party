using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-20)]
public class PlayerMovement : MonoBehaviour
{
    private struct BufferedInput
    {
        public Vector2Int direction;
        public float expireTime;
    }

    private static readonly List<PlayerMovement> Active = new List<PlayerMovement>(4);
    private static readonly int IsWalking = Animator.StringToHash("IsWalking");
    private const float WalkReleaseDelay = 0.15f;
    private Animator characterAnimator;
    private float walkUntil;

    [SerializeField]
    private Vector2Int startCell = new Vector2Int(0, 0);

    [SerializeField, Min(0.01f)]
    private float cellsPerSecond = 18f;

    [SerializeField]
    private float heightOffset = 1f;

    [Header("Input Responsiveness")]
    [SerializeField, Min(0f)]
    private float inputBufferSeconds = 0.16f;

    [SerializeField, Range(0.05f, 0.5f)]
    private float stickDeadzone = 0.15f;

    [SerializeField, Min(0f)]
    private float holdStepDelay = 0.08f;

    private const int MaxBufferedInputs = 2;
    private const float ShakeDuration = 0.15f;
    private const float ShakeAmount = 0.12f;

    private BoardGrid grid;
    private PlayerControlMode controlMode = PlayerControlMode.Wasd;
    private int gamepadDeviceId = InputDevice.InvalidDeviceId;
    private Gamepad cachedGamepad;

    private Vector2Int currentCell;
    private Vector2Int destinationCell;
    private Vector3 basePosition;
    private Vector3 targetPosition;
    private bool isMoving;
    private Vector2Int? blockedBossCell;
    private Vector2Int bossBump;

    private float shakeTimer;
    private Vector2Int shakeDir;

    private Vector2Int lastHeldKey;
    private Vector2Int lastStickDirection;
    private Vector2Int bufferedStickDirection;
    private float bufferedStickExpireTime;
    private float holdDelayTimer;

    private readonly Queue<BufferedInput> inputBuffer = new Queue<BufferedInput>(4);

    private Vector2Int OccupiedCell => isMoving ? destinationCell : currentCell;
    public Vector3 Position => grid != null ? basePosition : transform.position;
    internal bool OccupiesCell(Vector2Int cell) =>
        !IsCaptured && (cell == currentCell || (isMoving && cell == destinationCell));

    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);

    private BossMovement carrier;
    private Quaternion standingRotation;
    private RuntimeAnimatorController normalController;
    public bool IsCaptured => carrier != null;

    public void BeginCarry(BossMovement boss, RuntimeAnimatorController flailing)
    {
        carrier = boss;
        standingRotation = transform.rotation;
        isMoving = false;
        shakeTimer = 0f;
        walkUntil = 0f;
        lastHeldKey = lastStickDirection = bufferedStickDirection = Vector2Int.zero;
        holdDelayTimer = 0f;
        inputBuffer.Clear();
        if (characterAnimator != null && flailing != null)
            characterAnimator.runtimeAnimatorController = flailing;
        FollowCarryPose();
    }

    // Align the animated torso across the boss's arms, using the hands as the support point.
    private void FollowCarryPose()
    {
        Quaternion facing = carrier.Facing.rotation;
        Vector3 anchor = carrier.CarryAnchor;
        if (characterAnimator != null && characterAnimator.isHuman)
        {
            var hips = characterAnimator.GetBoneTransform(HumanBodyBones.Hips);
            var head = characterAnimator.GetBoneTransform(HumanBodyBones.Head);
            var left = characterAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            var right = characterAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (hips != null && head != null && left != null && right != null)
            {
                Vector3 spine = (head.position - hips.position).normalized;
                Vector3 front = Vector3.Cross((right.position - left.position).normalized, spine);
                if (front.sqrMagnitude > 0.01f)
                {
                    Quaternion torso = Quaternion.LookRotation(front, spine);
                    Quaternion cradle = facing * Quaternion.LookRotation(Vector3.up + Vector3.forward * 0.25f, Vector3.left);
                    transform.rotation = cradle * Quaternion.Inverse(torso) * transform.rotation;
                    transform.position += anchor - Vector3.Lerp(hips.position, head.position, 0.15f);
                    return;
                }
            }
        }
        transform.SetPositionAndRotation(anchor, facing * Quaternion.Euler(0f, 0f, 75f));
    }

    public void DropAt(Vector2Int bossCell, Vector2Int direction = default)
    {
        Vector2Int drop = bossCell + direction;
        if (direction == Vector2Int.zero || !TryClearRescueCell(drop, direction))
            drop = NearestFreeCell(bossCell, excludeOrigin: direction != Vector2Int.zero);

        carrier = null;
        transform.rotation = standingRotation;
        if (characterAnimator != null)
            characterAnimator.runtimeAnimatorController = normalController;
        PlaceInCell(drop);
    }

    private bool TryClearRescueCell(Vector2Int cell, Vector2Int direction)
    {
        if (!grid.IsWalkableForPlayer(cell))
            return false;
        PlayerMovement occupant = OccupantAt(cell);
        if (occupant == null)
            return true;

        // The fourth neighbor is the boss. Prefer pushing straight down the corridor.
        Vector2Int side = new Vector2Int(-direction.y, direction.x);
        foreach (Vector2Int step in new[] { direction, side, -side })
        {
            Vector2Int next = cell + step;
            if (occupant.CanEnter(next))
            {
                occupant.PlaceInCell(next);
                return true;
            }
        }
        return false;
    }

    private Vector2Int NearestFreeCell(Vector2Int near, bool excludeOrigin)
    {
        Vector2Int drop = near;
        int best = int.MaxValue;
        for (int y = 0; y < BoardGrid.Size; y++)
        for (int x = 0; x < BoardGrid.Size; x++)
        {
            var cell = new Vector2Int(x, y);
            int distance = (cell - near).sqrMagnitude;
            if ((!excludeOrigin || distance > 0) && distance < best && CanEnter(cell))
            {
                drop = cell;
                best = distance;
            }
        }
        return drop;
    }

    private void PlaceInCell(Vector2Int cell)
    {
        isMoving = false;
        shakeTimer = 0f;
        currentCell = destinationCell = cell;
        transform.position = basePosition = targetPosition = GetPosition(cell);
    }

    public void StopAtBoss(Vector2Int bossCell, Vector2Int approach)
    {
        Vector2Int nearSide = bossCell - approach;
        PlaceInCell(nearSide != bossCell && CanEnter(nearSide)
            ? nearSide : NearestFreeCell(bossCell, excludeOrigin: true));
    }

    private void LateUpdate()
    {
        if (IsCaptured)
            FollowCarryPose();
        if (characterAnimator != null && characterAnimator.runtimeAnimatorController != null)
            characterAnimator.SetBool(IsWalking, Time.time < walkUntil);
    }

    public bool Initialize(BoardGrid board)
    {
        return Initialize(board, PlayerControlMode.Wasd, InputDevice.InvalidDeviceId);
    }

    public bool Initialize(BoardGrid board, PlayerControlMode mode, int deviceId)
    {
        grid = board;
        controlMode = mode;
        gamepadDeviceId = deviceId;
        cachedGamepad = mode == PlayerControlMode.RemoteGamepad
            ? InputSystem.GetDeviceById(deviceId) as Gamepad
            : null;

        if (!grid.IsWalkable(startCell) || cellsPerSecond <= 0f)
        {
            Debug.LogError(
                "Player needs a walkable Start Cell and positive speed.",
                this
            );

            return false;
        }

        currentCell = startCell;
        destinationCell = startCell;
        characterAnimator = GetComponentInChildren<Animator>(true);
        normalController = characterAnimator != null ? characterAnimator.runtimeAnimatorController : null;
        walkUntil = 0f;
        basePosition = GetPosition(startCell);
        targetPosition = basePosition;
        transform.position = basePosition;
        isMoving = false;
        shakeTimer = 0f;
        lastHeldKey = Vector2Int.zero;
        lastStickDirection = Vector2Int.zero;
        bufferedStickDirection = Vector2Int.zero;
        bufferedStickExpireTime = 0f;
        holdDelayTimer = 0f;
        inputBuffer.Clear();

        return true;
    }

    // A step into a carrying boss counts as a touch from the neighboring cell.
    public Vector2Int Tick(float deltaTime, Vector2Int? bossCell = null)
    {
        blockedBossCell = bossCell;
        bossBump = Vector2Int.zero;
        if (IsCaptured)
            return bossBump;

        if (isMoving && destinationCell == bossCell)
        {
            bossBump = destinationCell - currentCell;
            StopAtBoss(destinationCell, bossBump);
            return bossBump;
        }

        Vector3 previousPosition = basePosition;
        CollectInputs();
        PruneExpiredInputs();

        if (!isMoving && shakeTimer <= 0f && holdDelayTimer > 0f)
        {
            holdDelayTimer = Mathf.Max(0f, holdDelayTimer - deltaTime);
        }

        float remainingDistance = cellsPerSecond * grid.cellSize * deltaTime;

        while (remainingDistance > 0f)
        {
            if (!isMoving && !TryStartNextStep())
                break;

            float distanceToTarget = Vector3.Distance(basePosition, targetPosition);

            if (characterAnimator != null && distanceToTarget > 0f)
            {
                Vector2Int direction = destinationCell - currentCell;
                characterAnimator.transform.forward = new Vector3(direction.x, 0f, direction.y);
            }

            if (remainingDistance >= distanceToTarget)
            {
                basePosition = targetPosition;
                remainingDistance -= distanceToTarget;
                currentCell = destinationCell;
                isMoving = false;
                holdDelayTimer = holdStepDelay;
            }
            else
            {
                basePosition = Vector3.MoveTowards(
                    basePosition,
                    targetPosition,
                    remainingDistance
                );

                remainingDistance = 0f;
            }
        }

        // Hold the walk pose briefly between grid steps. A blocked step only shakes the mesh.
        if (basePosition != previousPosition)
            walkUntil = Time.time + WalkReleaseDelay;

        if (shakeTimer > 0f)
        {
            // Keep the impact visible even if the frame that detects it runs long.
            shakeTimer = Mathf.Max(0f, shakeTimer - Mathf.Min(deltaTime, ShakeDuration * 0.2f));
            float t = 1f - shakeTimer / ShakeDuration;
            float wave = Mathf.Sin(t * Mathf.PI * 4f) * (1f - t) * ShakeAmount * grid.cellSize;
            transform.position = basePosition + new Vector3(shakeDir.x, 0f, shakeDir.y) * wave;
        }
        else
        {
            transform.position = basePosition;
        }
        return bossBump;
    }

    private bool TryStartNextStep()
    {
        while (inputBuffer.Count > 0)
        {
            Vector2Int direction = inputBuffer.Dequeue().direction;

            if (TryBeginMove(direction))
                return true;

            if (TriggerShake(direction, true))
                return false;
        }

        if (controlMode == PlayerControlMode.RemoteGamepad &&
            bufferedStickDirection != Vector2Int.zero &&
            Time.unscaledTime <= bufferedStickExpireTime)
        {
            Vector2Int flickDir = bufferedStickDirection;
            bufferedStickDirection = Vector2Int.zero;

            if (TryBeginMove(flickDir))
                return true;

            TriggerShake(flickDir, true);
            return false;
        }

        if (holdDelayTimer <= 0f)
        {
            Vector2Int held = ReadHeldDirection();

            if (TryBeginMove(held))
                return true;

            TriggerShake(held, false);
        }

        return false;
    }

    private bool TryBeginMove(Vector2Int direction)
    {
        if (direction == Vector2Int.zero || bossBump != Vector2Int.zero)
            return false;

        Vector2Int next = currentCell + direction;

        if (next == blockedBossCell)
        {
            bossBump = direction;
            return false;
        }
        if (!CanEnter(next))
            return false;

        shakeTimer = 0f;
        destinationCell = next;
        targetPosition = GetPosition(next);
        isMoving = true;
        holdDelayTimer = 0f;
        return true;
    }

    private bool CanEnter(Vector2Int cell) => grid.IsWalkableForPlayer(cell) && OccupantAt(cell) == null;

    private PlayerMovement OccupantAt(Vector2Int cell)
    {
        for (int i = 0; i < Active.Count; i++)
        {
            if (Active[i] != this && !Active[i].IsCaptured && Active[i].OccupiedCell == cell)
                return Active[i];
        }

        return null;
    }

    private bool TriggerShake(Vector2Int dir, bool restart)
    {
        if (dir == Vector2Int.zero || (!restart && shakeTimer > 0f))
            return false;

        shakeDir = dir;
        shakeTimer = ShakeDuration;
        holdDelayTimer = holdStepDelay;

        Vector2Int next = currentCell + dir;
        if (next == blockedBossCell)
            return false;

        bool hitObstacle = grid.TryBumpObstacle(next, dir);
        if (hitObstacle)
            OfficeSounds.PlayObstacleBump();
        else if (!grid.IsWalkable(next) || OccupantAt(next) != null)
            OfficeSounds.PlayWallBump();

        return hitObstacle;
    }

    private bool TryReverseMidStep(Vector2Int desiredDirection)
    {
        if (!isMoving || desiredDirection == Vector2Int.zero)
            return false;

        if (desiredDirection != -(destinationCell - currentCell) || OccupantAt(currentCell) != null)
            return false;

        if (currentCell == blockedBossCell)
        {
            bossBump = desiredDirection;
            return false;
        }
        (currentCell, destinationCell) = (destinationCell, currentCell);
        targetPosition = GetPosition(destinationCell);
        return true;
    }

    private void CollectInputs()
    {
        switch (controlMode)
        {
            case PlayerControlMode.Wasd:
                CollectKeyboardInputs(true);
                break;
            case PlayerControlMode.Arrows:
                CollectKeyboardInputs(false);
                break;
            case PlayerControlMode.RemoteGamepad:
                CollectGamepadInputs();
                break;
        }
    }

    private void CollectKeyboardInputs(bool wasd)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null)
            return;

        if ((wasd ? kb.wKey : kb.upArrowKey).wasPressedThisFrame) HandleDiscreteInput(Vector2Int.up);
        if ((wasd ? kb.sKey : kb.downArrowKey).wasPressedThisFrame) HandleDiscreteInput(Vector2Int.down);
        if ((wasd ? kb.aKey : kb.leftArrowKey).wasPressedThisFrame) HandleDiscreteInput(Vector2Int.left);
        if ((wasd ? kb.dKey : kb.rightArrowKey).wasPressedThisFrame) HandleDiscreteInput(Vector2Int.right);
    }

    private void CollectGamepadInputs()
    {
        Gamepad gamepad = GetBoundGamepad();
        if (gamepad == null)
            return;

        if (gamepad.dpad.up.wasPressedThisFrame) HandleDiscreteInput(Vector2Int.up);
        if (gamepad.dpad.down.wasPressedThisFrame) HandleDiscreteInput(Vector2Int.down);
        if (gamepad.dpad.left.wasPressedThisFrame) HandleDiscreteInput(Vector2Int.left);
        if (gamepad.dpad.right.wasPressedThisFrame) HandleDiscreteInput(Vector2Int.right);

        Vector2Int referenceCell = isMoving ? destinationCell : currentCell;
        Vector2Int stickDir = ReadRawJoystickDirection(referenceCell);

        if (stickDir == Vector2Int.zero)
        {
            lastStickDirection = Vector2Int.zero;
            return;
        }

        if (stickDir != lastStickDirection)
        {
            lastStickDirection = stickDir;

            if (TryReverseMidStep(stickDir))
            {
                bufferedStickDirection = Vector2Int.zero;
                return;
            }

            bufferedStickDirection = stickDir;
            bufferedStickExpireTime = Time.unscaledTime + inputBufferSeconds;
        }
    }

    private void HandleDiscreteInput(Vector2Int direction)
    {
        lastHeldKey = direction;

        if (TryReverseMidStep(direction))
        {
            inputBuffer.Clear();
            return;
        }

        EnqueueDirection(direction);
    }

    private Vector2Int ReadHeldDirection()
    {
        if (controlMode == PlayerControlMode.RemoteGamepad)
            return ReadRawJoystickDirection(currentCell);

        if (controlMode != PlayerControlMode.Wasd && controlMode != PlayerControlMode.Arrows)
            return Vector2Int.zero;

        Keyboard kb = Keyboard.current;
        if (kb == null)
            return Vector2Int.zero;

        bool wasd = controlMode == PlayerControlMode.Wasd;
        var up = wasd ? kb.wKey : kb.upArrowKey;
        var down = wasd ? kb.sKey : kb.downArrowKey;
        var left = wasd ? kb.aKey : kb.leftArrowKey;
        var right = wasd ? kb.dKey : kb.rightArrowKey;

        if (lastHeldKey == Vector2Int.up && up.isPressed) return Vector2Int.up;
        if (lastHeldKey == Vector2Int.down && down.isPressed) return Vector2Int.down;
        if (lastHeldKey == Vector2Int.left && left.isPressed) return Vector2Int.left;
        if (lastHeldKey == Vector2Int.right && right.isPressed) return Vector2Int.right;

        if (up.isPressed) return Vector2Int.up;
        if (down.isPressed) return Vector2Int.down;
        if (left.isPressed) return Vector2Int.left;
        if (right.isPressed) return Vector2Int.right;

        return Vector2Int.zero;
    }

    private Vector2Int ReadRawJoystickDirection(Vector2Int referenceCell)
    {
        Gamepad gamepad = GetBoundGamepad();
        if (gamepad == null)
            return Vector2Int.zero;

        Vector2 stick = gamepad.leftStick.ReadUnprocessedValue();
        float absX = Mathf.Abs(stick.x);
        float absY = Mathf.Abs(stick.y);

        if (absX < stickDeadzone && absY < stickDeadzone)
            return Vector2Int.zero;

        Vector2Int horizontal = absX >= stickDeadzone
            ? new Vector2Int(stick.x > 0f ? 1 : -1, 0)
            : Vector2Int.zero;

        Vector2Int vertical = absY >= stickDeadzone
            ? new Vector2Int(0, stick.y > 0f ? 1 : -1)
            : Vector2Int.zero;

        Vector2Int primary = absX >= absY ? horizontal : vertical;
        Vector2Int secondary = absX >= absY ? vertical : horizontal;

        if (primary != Vector2Int.zero && CanEnter(referenceCell + primary))
            return primary;

        if (secondary != Vector2Int.zero && CanEnter(referenceCell + secondary))
            return secondary;

        return primary;
    }

    private Gamepad GetBoundGamepad()
    {
        if (cachedGamepad == null || !cachedGamepad.added)
        {
            cachedGamepad = InputSystem.GetDeviceById(gamepadDeviceId) as Gamepad;
        }

        return cachedGamepad;
    }

    private void EnqueueDirection(Vector2Int direction)
    {
        if (direction == Vector2Int.zero)
            return;

        while (inputBuffer.Count >= MaxBufferedInputs)
        {
            inputBuffer.Dequeue();
        }

        inputBuffer.Enqueue(new BufferedInput
        {
            direction = direction,
            expireTime = Time.unscaledTime + inputBufferSeconds
        });
    }

    private void PruneExpiredInputs()
    {
        float now = Time.unscaledTime;

        while (inputBuffer.Count > 0 && inputBuffer.Peek().expireTime < now)
        {
            inputBuffer.Dequeue();
        }

        if (bufferedStickDirection != Vector2Int.zero && bufferedStickExpireTime < now)
        {
            bufferedStickDirection = Vector2Int.zero;
        }
    }

    private Vector3 GetPosition(Vector2Int cell)
    {
        return grid.CellToWorld(cell) + Vector3.up * heightOffset;
    }
}
