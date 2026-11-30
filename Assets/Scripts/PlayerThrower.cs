using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerThrower : MonoBehaviour
{
    public enum ControlMode
    {
        KeyboardMouse,
        Gamepad
    }

    [Header("Multiplayer & Input")]
    public int playerIndex = 0;
    public ControlMode controlMode = ControlMode.KeyboardMouse;
    public int gamepadIndex = 0;
    public float gamepadLookSensitivity = 135f;
    public float gamepadDeadzone = 0.14f;

    [Header("Movement & Look")]
    public float walkSpeed = 3.5f;
    public float mouseSensitivity = 2f;
    public float gravity = -9.81f;
    public float minPitch = -35f;
    public float maxPitch = 45f;
    public Transform cameraTransform;

    [Header("Animation")]
    public Animator animator;

    [Header("Subtle Bin Aim Assist")]
    public Transform binTarget;
    public float binAimHeightOffset = 0.05f;
    public bool alwaysAssistWhenLookingNearBin = true;
    public float autoAssistRange = 12f;
    [Range(1f, 45f)] public float autoAssistConeAngle = 8f;
    [Range(0f, 1f)] public float aimAssistStrength = 0.25f;
    public float assistedArcHeight = 0.45f;

    [Header("Paper (P = Spawn, Space = Throw)")]
    public GameObject paperPrefab;
    public Transform throwPoint;
    public float paperScaleInHand = 5f;
    public float throwForce = 9f;
    public float upwardArc = 0f;

    [Header("Wind Resistance (Slows After Delay)")]
    public float slowdownDelay = 1.4f;
    public float baseLinearDamping = 0.05f;
    public float airDragRampSpeed = 1.0f;
    public float maxLinearDamping = 1.5f;

    [Header("Dotted Trajectory Guide")]
    public int dotCount = 20;
    public int fixedStepsPerDot = 3;
    public float dotSize = 0.14f;
    public Color dotColor = Color.yellow;
    public Color lockedOnDotColor = Color.green;

    private CharacterController controller;
    private float pitch;
    private float verticalVelocity;
    private Rigidbody heldPaperRb;
    private bool isBinAiming;
    private Material sharedDotMat;

    private float slowMultiplier = 1f;
    private float slowEndTime;
    private Vector3 knockbackVelocity;

    private bool prevRightTriggerHeld;
    private bool prevLeftTriggerHeld;

    public bool IsHoldingPaper => heldPaperRb != null;
    public bool IsMoving { get; private set; }
    public bool IsGamepadConnected => GetAssignedGamepad() != null;
    public string ConnectedGamepadName => GetAssignedGamepad()?.displayName ?? "Waiting for RemoteGamepad...";

    private readonly List<Transform> guideDots = new List<Transform>();
    private readonly List<PaperFlightTracker> activeFlights = new List<PaperFlightTracker>();

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null)
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraTransform = cam.transform;
            else if (Camera.main != null && playerIndex == 0) cameraTransform = Camera.main.transform;
        }
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        if (binTarget == null)
        {
            GameObject binObj = GameObject.Find("BinScoreZone");
            if (binObj == null) binObj = GameObject.Find("ScoreZone");
            if (binObj != null) binTarget = binObj.transform;
        }

        BuildVisibleGuideDots();
        SetGuideDotsVisible(false);
    }

    private void OnEnable()
    {
        if (controlMode == ControlMode.KeyboardMouse)
            LockCursor(true);
    }

    private void OnDisable()
    {
        if (controlMode == ControlMode.KeyboardMouse)
            LockCursor(false);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < guideDots.Count; i++)
        {
            if (guideDots[i] != null)
                Destroy(guideDots[i].gameObject);
        }
        guideDots.Clear();
    }

    private void Update()
    {
        if (Time.timeScale == 0f) return;

        if (controlMode == ControlMode.KeyboardMouse)
            HandleCursorLock();

        HandleLookAndMove();
        HandleActions();

        UpdateGuideDots();
        UpdateActiveFlights();
    }

    private void HandleCursorLock()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;

        if (kb != null && kb.escapeKey.wasPressedThisFrame)
            LockCursor(false);

        if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            LockCursor(true);
    }

    private void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private Gamepad GetAssignedGamepad()
    {
        int count = Gamepad.all.Count;
        if (count == 0) return null;

        if (gamepadIndex > 0 && gamepadIndex < count)
            return Gamepad.all[gamepadIndex];

        for (int i = 0; i < count; i++)
        {
            Gamepad gp = Gamepad.all[i];
            if (gp != null && gp.added && HasGamepadInput(gp))
                return gp;
        }

        if (Gamepad.current != null && Gamepad.current.added)
            return Gamepad.current;

        for (int i = 0; i < count; i++)
        {
            Gamepad gp = Gamepad.all[i];
            if (gp != null && gp.added && IsRemoteGamepad(gp))
                return gp;
        }

        return (gamepadIndex >= 0 && gamepadIndex < count) ? Gamepad.all[gamepadIndex] : Gamepad.all[0];
    }

    private bool HasGamepadInput(Gamepad gp)
    {
        float stickThreshold = Mathf.Max(gamepadDeadzone, 0.2f);
        return gp.leftStick.ReadValue().magnitude >= stickThreshold
               || gp.rightStick.ReadValue().magnitude >= stickThreshold
               || gp.rightTrigger.ReadValue() > 0.5f
               || gp.leftTrigger.ReadValue() > 0.5f
               || gp.buttonSouth.isPressed
               || gp.buttonWest.isPressed
               || gp.buttonNorth.isPressed
               || gp.leftShoulder.isPressed
               || gp.rightShoulder.isPressed;
    }

    private static bool IsRemoteGamepad(Gamepad gp)
    {
        string name = gp.name ?? string.Empty;
        string display = gp.displayName ?? string.Empty;
        return name.IndexOf("remote", System.StringComparison.OrdinalIgnoreCase) >= 0
               || display.IndexOf("remote", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void HandleLookAndMove()
    {
        float lookX = 0f;
        float lookY = 0f;
        float h = 0f;
        float v = 0f;

        if (controlMode == ControlMode.KeyboardMouse)
        {
            Mouse mouse = Mouse.current;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = mouse.delta.ReadValue();
                lookX = delta.x * mouseSensitivity * 0.05f;
                lookY = delta.y * mouseSensitivity * 0.05f;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.dKey.isPressed) h += 1f;
                if (kb.aKey.isPressed) h -= 1f;
                if (kb.wKey.isPressed) v += 1f;
                if (kb.sKey.isPressed) v -= 1f;
            }
        }
        else
        {
            Gamepad pad = GetAssignedGamepad();
            if (pad != null)
            {
                Vector2 moveStick = pad.leftStick.ReadValue();
                if (moveStick.magnitude >= gamepadDeadzone)
                {
                    h = moveStick.x;
                    v = moveStick.y;
                }

                Vector2 lookStick = pad.rightStick.ReadValue();
                if (lookStick.magnitude >= gamepadDeadzone)
                {
                    lookX = lookStick.x * gamepadLookSensitivity * Time.deltaTime;
                    lookY = lookStick.y * gamepadLookSensitivity * Time.deltaTime;
                }
            }
        }

        transform.Rotate(Vector3.up * lookX);
        pitch = Mathf.Clamp(pitch - lookY, minPitch, maxPitch);
        if (cameraTransform != null)
            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);

        Vector2 inputDir = new Vector2(h, v);
        IsMoving = inputDir.sqrMagnitude > 0.01f;

        if (Time.time >= slowEndTime)
            slowMultiplier = 1f;

        float effectiveSpeed = walkSpeed * slowMultiplier;
        float currentSpeed = IsMoving ? effectiveSpeed : 0f;

        if (animator != null)
            animator.SetFloat("Speed", currentSpeed);

        Vector3 move = (transform.right * h + transform.forward * v);
        if (move.sqrMagnitude > 1f) move.Normalize();
        move *= effectiveSpeed;

        if (knockbackVelocity.sqrMagnitude > 0.001f)
        {
            move += knockbackVelocity;
            knockbackVelocity = Vector3.MoveTowards(knockbackVelocity, Vector3.zero, 18f * Time.deltaTime);
        }

        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * Time.deltaTime;

        move.y = verticalVelocity;
        controller.Move(move * Time.deltaTime);
    }

    private void HandleActions()
    {
        bool grabPressed = false;
        bool throwPressed = false;
        bool aimTogglePressed = false;

        if (controlMode == ControlMode.KeyboardMouse)
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null)
            {
                grabPressed = kb.pKey.wasPressedThisFrame;
                throwPressed = kb.spaceKey.wasPressedThisFrame;
                aimTogglePressed = kb.tabKey.wasPressedThisFrame;
            }
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
                aimTogglePressed = true;
        }
        else
        {
            Gamepad pad = GetAssignedGamepad();
            if (pad != null)
            {
                grabPressed = pad.buttonWest.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame;

                bool rtHeld = pad.rightTrigger.ReadValue() > 0.5f;
                bool ltHeld = pad.leftTrigger.ReadValue() > 0.5f;

                throwPressed = pad.buttonSouth.wasPressedThisFrame
                               || pad.rightShoulder.wasPressedThisFrame
                               || (rtHeld && !prevRightTriggerHeld);

                aimTogglePressed = pad.buttonNorth.wasPressedThisFrame
                                   || (ltHeld && !prevLeftTriggerHeld);

                prevRightTriggerHeld = rtHeld;
                prevLeftTriggerHeld = ltHeld;
            }
        }

        if (aimTogglePressed)
            isBinAiming = !isBinAiming;

        if (grabPressed && heldPaperRb == null)
            SpawnPaperInHand();

        if (throwPressed && heldPaperRb != null)
            ThrowHeldPaper();
    }

    public void ApplySlow(float multiplier, float duration)
    {
        slowMultiplier = Mathf.Clamp(multiplier, 0.2f, 1f);
        slowEndTime = Mathf.Max(slowEndTime, Time.time + duration);
    }

    public void ApplyKnockback(Vector3 horizontalImpulse)
    {
        horizontalImpulse.y = 0f;
        knockbackVelocity += horizontalImpulse;
    }

    public void KnockPaperOutOfHand()
    {
        if (heldPaperRb == null) return;
        Destroy(heldPaperRb.gameObject);
        heldPaperRb = null;
        SetGuideDotsVisible(false);
    }

    private void SpawnPaperInHand()
    {
        if (paperPrefab == null || throwPoint == null) return;

        GameObject paper = Instantiate(paperPrefab, throwPoint);
        paper.transform.localPosition = Vector3.zero;
        paper.transform.localRotation = Quaternion.identity;
        paper.transform.localScale = Vector3.one * paperScaleInHand;

        Collider col = paper.GetComponent<Collider>();
        if (col != null) col.enabled = false;

        heldPaperRb = paper.GetComponent<Rigidbody>();
        if (heldPaperRb != null)
        {
            heldPaperRb.isKinematic = true;
            heldPaperRb.useGravity = false;
            heldPaperRb.linearDamping = baseLinearDamping;
            heldPaperRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }
    }

    private void ThrowHeldPaper()
    {
        Vector3 impulse = GetThrowImpulse(out _);

        heldPaperRb.transform.SetParent(null);
        heldPaperRb.isKinematic = false;
        heldPaperRb.useGravity = true;
        heldPaperRb.linearDamping = baseLinearDamping;
        heldPaperRb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        Collider col = heldPaperRb.GetComponent<Collider>();
        if (col != null) col.enabled = true;

        heldPaperRb.linearVelocity = Vector3.zero;
        heldPaperRb.angularVelocity = Vector3.zero;
        heldPaperRb.AddForce(impulse, ForceMode.Impulse);

        activeFlights.Add(new PaperFlightTracker
        {
            rb = heldPaperRb,
            airTime = 0f
        });

        heldPaperRb = null;
        SetGuideDotsVisible(false);
    }

    private bool ShouldAssistBin(Vector3 origin, Vector3 lookDir, out Vector3 targetPos)
    {
        targetPos = Vector3.zero;
        if (binTarget == null || !alwaysAssistWhenLookingNearBin) return false;

        targetPos = binTarget.position + Vector3.up * binAimHeightOffset;
        Vector3 toTarget = targetPos - origin;
        if (toTarget.magnitude > autoAssistRange) return false;

        float angleToBin = Vector3.Angle(lookDir.normalized, toTarget.normalized);
        return angleToBin <= autoAssistConeAngle;
    }

    private Vector3 GetThrowImpulse(out bool lockedOn)
    {
        lockedOn = false;
        Vector3 origin = throwPoint != null ? throwPoint.position : transform.position + Vector3.up;
        float mass = (heldPaperRb != null && heldPaperRb.mass > 0.0001f) ? heldPaperRb.mass : 1f;

        Vector3 flatForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        if (flatForward.sqrMagnitude < 0.001f)
            flatForward = Vector3.forward;

        float pitchDeg = cameraTransform != null ? cameraTransform.localEulerAngles.x : 0f;
        if (pitchDeg > 180f) pitchDeg -= 360f;
        float launchAngleDeg = Mathf.Clamp(-pitchDeg + 20f, 5f, 75f);
        float rad = launchAngleDeg * Mathf.Deg2Rad;

        Vector3 launchDir = (flatForward * Mathf.Cos(rad)) + (Vector3.up * Mathf.Sin(rad));
        Vector3 manualImpulse = launchDir.normalized * throwForce * mass;

        if (!ShouldAssistBin(origin, cameraTransform != null ? cameraTransform.forward : flatForward, out Vector3 targetPos))
            return manualImpulse;

        Vector3 ballisticVel = CalculateBallisticVelocity(origin, targetPos, assistedArcHeight);
        Vector3 assistedImpulse = ballisticVel * mass;

        float blend = isBinAiming ? Mathf.Max(aimAssistStrength, 0.5f) : aimAssistStrength;
        lockedOn = true;
        return Vector3.Lerp(manualImpulse, assistedImpulse, blend);
    }

    private Vector3 CalculateBallisticVelocity(Vector3 start, Vector3 end, float extraArcHeight)
    {
        float g = Mathf.Abs(Physics.gravity.y);
        float arcAboveTarget = Mathf.Max(0.15f, extraArcHeight);
        float apexY = Mathf.Max(start.y, end.y) + arcAboveTarget;

        float vy = Mathf.Sqrt(Mathf.Max(0.01f, 2f * g * (apexY - start.y)));
        float timeUp = vy / g;
        float timeDown = Mathf.Sqrt(Mathf.Max(0.01f, 2f * (apexY - end.y) / g));
        float totalTime = Mathf.Clamp(timeUp + timeDown, 0.15f, 1.2f);

        Vector3 horizontalDelta = new Vector3(end.x - start.x, 0f, end.z - start.z);
        Vector3 vx = horizontalDelta / totalTime;

        return vx + Vector3.up * vy;
    }

    private void BuildVisibleGuideDots()
    {
        Shader unlitShader = Shader.Find("Unlit/Color");
        if (unlitShader == null)
            unlitShader = Shader.Find("Universal Render Pipeline/Unlit");

        sharedDotMat = unlitShader != null ? new Material(unlitShader) : null;
        SetDotColor(dotColor);

        for (int i = 0; i < dotCount; i++)
        {
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = $"TrajectoryDot_P{playerIndex}_{i}";
            dot.transform.SetParent(null);
            dot.transform.localScale = Vector3.one * dotSize;

            Collider col = dot.GetComponent<Collider>();
            if (col != null) Destroy(col);

            Renderer rend = dot.GetComponent<Renderer>();
            if (rend != null && sharedDotMat != null)
                rend.sharedMaterial = sharedDotMat;

            guideDots.Add(dot.transform);
        }
    }

    private void SetDotColor(Color color)
    {
        if (sharedDotMat == null) return;
        if (sharedDotMat.HasProperty("_Color"))
            sharedDotMat.SetColor("_Color", color);
        else if (sharedDotMat.HasProperty("_BaseColor"))
            sharedDotMat.SetColor("_BaseColor", color);
    }

    private void UpdateGuideDots()
    {
        bool hasPaperInHand = heldPaperRb != null && throwPoint != null;
        SetGuideDotsVisible(hasPaperInHand);
        if (!hasPaperInHand) return;

        float dt = Time.fixedDeltaTime;
        float mass = (heldPaperRb.mass > 0.0001f) ? heldPaperRb.mass : 1f;

        Vector3 simPos = throwPoint.position;
        Vector3 simVel = GetThrowImpulse(out bool lockedOn) / mass;
        SetDotColor(lockedOn ? lockedOnDotColor : dotColor);

        float simDamping = baseLinearDamping;
        float simTime = 0f;

        int stepsPerDot = Mathf.Max(1, fixedStepsPerDot);
        int totalSteps = dotCount * stepsPerDot;
        int dotIndex = 0;

        for (int step = 1; step <= totalSteps; step++)
        {
            simTime += dt;
            if (simTime > slowdownDelay)
            {
                simDamping = Mathf.MoveTowards(
                    simDamping,
                    maxLinearDamping,
                    airDragRampSpeed * dt
                );
            }

            simVel += Physics.gravity * dt;
            simVel *= Mathf.Clamp01(1f - simDamping * dt);
            simPos += simVel * dt;

            if (step % stepsPerDot == 0 && dotIndex < guideDots.Count)
            {
                guideDots[dotIndex].position = simPos;
                dotIndex++;
            }
        }
    }

    private void SetGuideDotsVisible(bool visible)
    {
        for (int i = 0; i < guideDots.Count; i++)
        {
            if (guideDots[i] != null && guideDots[i].gameObject.activeSelf != visible)
                guideDots[i].gameObject.SetActive(visible);
        }
    }

    private void UpdateActiveFlights()
    {
        for (int i = activeFlights.Count - 1; i >= 0; i--)
        {
            PaperFlightTracker flight = activeFlights[i];
            if (flight.rb == null)
            {
                activeFlights.RemoveAt(i);
                continue;
            }

            flight.airTime += Time.deltaTime;
            if (flight.airTime > slowdownDelay)
            {
                flight.rb.linearDamping = Mathf.MoveTowards(
                    flight.rb.linearDamping,
                    maxLinearDamping,
                    airDragRampSpeed * Time.deltaTime
                );
            }
        }
    }

    private class PaperFlightTracker
    {
        public Rigidbody rb;
        public float airTime;
    }
}
