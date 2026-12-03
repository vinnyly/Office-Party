using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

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

    [Header("Over-the-Shoulder Camera Orbit")]
    public bool enableCameraOrbit = true;
    public Vector3 cameraPivotOffset = new Vector3(0.52f, 1.72f, 0f);
    public float cameraDistance = 1.95f;
    public float cameraYawOffset = -4f;
    public float minCameraFOV = 58f;
    public float maxCameraNearClip = 0.08f;
    public float cameraCollisionRadius = 0.14f;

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

    [Header("Paper Charge Cooldown")]
    public int maxPaperCharges = 3;
    public float chargeReloadTime = 2.5f;
    public bool requireMovementToReload = true;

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

    private int currentCharges;
    private float reloadTimer;
    private float emptyFlashTimer;
    private float noAmmoPopupTimer;
    private bool isActuallyMoving;

    private GameObject chargeCardObj;
    private Image chargeAccentBar;
    private TMP_Text chargeHeaderText;
    private TMP_Text chargeStatusText;
    private GameObject noAmmoPopupObj;
    private TMP_Text noAmmoPopupText;
    private readonly List<RectTransform> chargeFillRects = new List<RectTransform>();
    private readonly List<Image> chargeFillImages = new List<Image>();

    public bool IsHoldingPaper => heldPaperRb != null;
    public bool IsMoving { get; private set; }
    public bool IsGamepadConnected => GetAssignedGamepad() != null;
    public string ConnectedGamepadName => GetAssignedGamepad()?.displayName ?? "Waiting for RemoteGamepad...";
    public int CurrentPaperCharges => currentCharges;
    public int MaxPaperCharges => Mathf.Max(1, maxPaperCharges);
    public float NextChargeReloadRemaining => (currentCharges >= MaxPaperCharges) ? 0f : Mathf.Max(0f, chargeReloadTime - reloadTimer);

    private readonly List<Transform> guideDots = new List<Transform>();
    private readonly List<PaperFlightTracker> activeFlights = new List<PaperFlightTracker>();

    private void Awake()
    {
        currentCharges = MaxPaperCharges;
        reloadTimer = 0f;

        controller = GetComponent<CharacterController>();
        if (cameraTransform == null)
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) cameraTransform = cam.transform;
            else if (Camera.main != null && playerIndex == 0) cameraTransform = Camera.main.transform;
        }
        InitializeCameraRig();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        // Prevent character head/body from disappearing when near camera edges
        SkinnedMeshRenderer[] skinnedRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skinnedRenderers.Length; i++)
            skinnedRenderers[i].updateWhenOffscreen = true;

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

        if (chargeCardObj != null)
            chargeCardObj.SetActive(false);
        if (noAmmoPopupObj != null)
            noAmmoPopupObj.SetActive(false);
    }

    private void OnDestroy()
    {
        for (int i = 0; i < guideDots.Count; i++)
        {
            if (guideDots[i] != null)
                Destroy(guideDots[i].gameObject);
        }
        guideDots.Clear();

        if (chargeCardObj != null)
            Destroy(chargeCardObj);
        if (noAmmoPopupObj != null)
            Destroy(noAmmoPopupObj);
    }

    private void Update()
    {
        if (Time.timeScale == 0f)
        {
            if (chargeCardObj != null && chargeCardObj.activeSelf)
                chargeCardObj.SetActive(false);
            if (noAmmoPopupObj != null && noAmmoPopupObj.activeSelf)
                noAmmoPopupObj.SetActive(false);
            return;
        }

        if (controlMode == ControlMode.KeyboardMouse)
            HandleCursorLock();

        HandleLookAndMove();
        HandleActions();

        UpdateChargeReload();
        UpdateChargeHUD();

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
        float effectiveMinPitch = Mathf.Min(minPitch, -28f);
        float effectiveMaxPitch = Mathf.Max(maxPitch, 35f);
        pitch = Mathf.Clamp(pitch - lookY, effectiveMinPitch, effectiveMaxPitch);
        UpdateCameraRigTransform();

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
        Vector3 beforePos = transform.position;
        controller.Move(move * Time.deltaTime);
        Vector3 horizDelta = transform.position - beforePos;
        horizDelta.y = 0f;
        isActuallyMoving = IsMoving && (Time.deltaTime > 0f) && (horizDelta.magnitude / Time.deltaTime > 0.35f);
    }

    private void InitializeCameraRig()
    {
        if (cameraTransform == null) return;

        Camera cam = cameraTransform.GetComponent<Camera>();
        if (cam != null)
        {
            if (cam.nearClipPlane > maxCameraNearClip)
                cam.nearClipPlane = Mathf.Max(0.03f, maxCameraNearClip);
            if (cam.fieldOfView < minCameraFOV)
                cam.fieldOfView = minCameraFOV;
        }

        float initPitch = cameraTransform.localEulerAngles.x;
        if (initPitch > 180f) initPitch -= 360f;
        pitch = Mathf.Clamp(initPitch, Mathf.Min(minPitch, -28f), Mathf.Max(maxPitch, 35f));

        UpdateCameraRigTransform();
    }

    private void UpdateCameraRigTransform()
    {
        if (cameraTransform == null) return;

        if (!enableCameraOrbit)
        {
            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            return;
        }

        Quaternion localRot = Quaternion.Euler(pitch, cameraYawOffset, 0f);
        Vector3 desiredLocalPos = cameraPivotOffset + localRot * new Vector3(0f, 0f, -Mathf.Max(0.6f, cameraDistance));
        desiredLocalPos.y = Mathf.Max(0.55f, desiredLocalPos.y);

        Vector3 pivotWorld = transform.TransformPoint(cameraPivotOffset);
        Vector3 desiredWorld = transform.TransformPoint(desiredLocalPos);
        Vector3 toCam = desiredWorld - pivotWorld;
        float dist = toCam.magnitude;

        if (dist > 0.01f)
        {
            Vector3 dir = toCam / dist;
            RaycastHit[] hits = Physics.SphereCastAll(
                pivotWorld,
                Mathf.Max(0.05f, cameraCollisionRadius),
                dir,
                dist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore
            );

            float closestDist = dist;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTf = hits[i].transform;
                if (hitTf == transform || hitTf.IsChildOf(transform)) continue;
                if (hits[i].collider.CompareTag("Paper")) continue;
                if (hits[i].distance < closestDist)
                    closestDist = hits[i].distance;
            }

            if (closestDist < dist)
                cameraTransform.position = pivotWorld + dir * Mathf.Max(0.45f, closestDist - 0.05f);
            else
                cameraTransform.position = desiredWorld;
        }
        else
        {
            cameraTransform.position = desiredWorld;
        }

        cameraTransform.localRotation = localRot;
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
        {
            if (currentCharges > 0)
            {
                SpawnPaperInHand();
            }
            else
            {
                emptyFlashTimer = 0.55f;
                noAmmoPopupTimer = 1.4f;
            }
        }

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
        currentCharges = Mathf.Max(0, currentCharges - 1);
    }

    private void UpdateChargeReload()
    {
        if (emptyFlashTimer > 0f)
            emptyFlashTimer = Mathf.Max(0f, emptyFlashTimer - Time.deltaTime);

        if (noAmmoPopupTimer > 0f)
            noAmmoPopupTimer = Mathf.Max(0f, noAmmoPopupTimer - Time.deltaTime);

        int max = MaxPaperCharges;
        if (currentCharges >= max)
        {
            currentCharges = max;
            reloadTimer = 0f;
            noAmmoPopupTimer = 0f;
            return;
        }

        if (requireMovementToReload && !isActuallyMoving)
            return;

        float reloadDuration = Mathf.Max(0.1f, chargeReloadTime);
        reloadTimer += Time.deltaTime;
        while (reloadTimer >= reloadDuration && currentCharges < max)
        {
            reloadTimer -= reloadDuration;
            currentCharges++;
        }

        if (currentCharges >= max)
            reloadTimer = 0f;
    }

    private bool IsMultiplayerUI()
    {
        if (GameModeManager.IsMultiplayer || playerIndex > 0)
            return true;

        return FindObjectsByType<PlayerThrower>(FindObjectsSortMode.None).Length > 1;
    }

    private void EnsureChargeHUD()
    {
        if (chargeCardObj != null) return;

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        TMP_FontAsset sharedFont = null;
        TMP_Text existingTmp = FindFirstObjectByType<TMP_Text>();
        if (existingTmp != null)
            sharedFont = existingTmp.font;

        bool isMultiplayer = IsMultiplayerUI();
        bool isRightSide = isMultiplayer && playerIndex > 0;

        chargeCardObj = new GameObject(isMultiplayer ? $"PaperCharges_P{playerIndex + 1}" : "PaperCharges_Solo");
        chargeCardObj.transform.SetParent(canvas.transform, false);
        chargeCardObj.transform.SetAsFirstSibling();

        RectTransform cardRect = chargeCardObj.AddComponent<RectTransform>();
        if (isRightSide)
        {
            cardRect.anchorMin = new Vector2(1f, 0f);
            cardRect.anchorMax = new Vector2(1f, 0f);
            cardRect.pivot = new Vector2(1f, 0f);
            cardRect.anchoredPosition = new Vector2(-18f, 56f);
        }
        else
        {
            cardRect.anchorMin = new Vector2(0f, 0f);
            cardRect.anchorMax = new Vector2(0f, 0f);
            cardRect.pivot = new Vector2(0f, 0f);
            cardRect.anchoredPosition = isMultiplayer ? new Vector2(18f, 56f) : new Vector2(24f, 20f);
        }
        cardRect.sizeDelta = new Vector2(304f, 58f);

        Image cardBg = chargeCardObj.AddComponent<Image>();
        cardBg.color = new Color(0.08f, 0.10f, 0.15f, 0.88f);

        Outline cardOutline = chargeCardObj.AddComponent<Outline>();
        cardOutline.effectColor = new Color(1f, 1f, 1f, 0.14f);
        cardOutline.effectDistance = new Vector2(1f, -1f);

        // Side accent stripe
        GameObject stripeObj = new GameObject("AccentStripe");
        stripeObj.transform.SetParent(chargeCardObj.transform, false);
        RectTransform stripeRect = stripeObj.AddComponent<RectTransform>();
        stripeRect.anchorMin = isRightSide ? new Vector2(1f, 0f) : new Vector2(0f, 0f);
        stripeRect.anchorMax = isRightSide ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
        stripeRect.pivot = isRightSide ? new Vector2(1f, 0.5f) : new Vector2(0f, 0.5f);
        stripeRect.anchoredPosition = Vector2.zero;
        stripeRect.sizeDelta = new Vector2(5f, 0f);
        chargeAccentBar = stripeObj.AddComponent<Image>();
        chargeAccentBar.color = new Color(0.96f, 0.65f, 0.12f, 1f);

        // Top-left label ("PAPER" or "P1 PAPER" / "P2 PAPER")
        string headerLabel = isMultiplayer ? $"P{playerIndex + 1} PAPER" : "PAPER";
        chargeHeaderText = CreateChargeTMP(
            chargeCardObj.transform,
            "HeaderLabel",
            headerLabel,
            sharedFont,
            new Vector2(0f, 0.50f),
            new Vector2(0.36f, 0.94f),
            new Vector2(12f, 0f),
            new Vector2(0f, -2f),
            14f,
            TextAlignmentOptions.Left,
            Color.white
        );

        // Top-right count / reload prompt
        chargeStatusText = CreateChargeTMP(
            chargeCardObj.transform,
            "StatusLabel",
            "3 / 3",
            sharedFont,
            new Vector2(0.33f, 0.50f),
            new Vector2(1f, 0.94f),
            new Vector2(0f, 0f),
            new Vector2(-12f, -2f),
            12f,
            TextAlignmentOptions.Right,
            new Color(0.96f, 0.65f, 0.12f, 1f)
        );
        chargeStatusText.textWrappingMode = TextWrappingModes.NoWrap;

        // Bottom row: segmented charge pips
        GameObject pipsRow = new GameObject("ChargePips");
        pipsRow.transform.SetParent(chargeCardObj.transform, false);
        RectTransform rowRect = pipsRow.AddComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0f, 0.14f);
        rowRect.anchorMax = new Vector2(1f, 0.44f);
        rowRect.offsetMin = new Vector2(12f, 0f);
        rowRect.offsetMax = new Vector2(-12f, 0f);

        chargeFillRects.Clear();
        chargeFillImages.Clear();

        int max = MaxPaperCharges;
        float gap = 0.03f;
        float segWidth = (1f - gap * (max - 1)) / max;

        for (int i = 0; i < max; i++)
        {
            float minX = i * (segWidth + gap);
            float maxX = minX + segWidth;

            GameObject slot = new GameObject($"ChargeSlot_{i}");
            slot.transform.SetParent(pipsRow.transform, false);
            RectTransform slotRect = slot.AddComponent<RectTransform>();
            slotRect.anchorMin = new Vector2(minX, 0f);
            slotRect.anchorMax = new Vector2(maxX, 1f);
            slotRect.offsetMin = Vector2.zero;
            slotRect.offsetMax = Vector2.zero;
            slot.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);

            GameObject fill = new GameObject("Fill");
            fill.transform.SetParent(slot.transform, false);
            RectTransform fillRect = fill.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            Image fillImg = fill.AddComponent<Image>();
            fillImg.color = new Color(0.96f, 0.65f, 0.12f, 1f);

            chargeFillRects.Add(fillRect);
            chargeFillImages.Add(fillImg);
        }

        // Floating pop-up warning when pressing Grab with 0 paper
        noAmmoPopupObj = new GameObject(isMultiplayer ? $"NoPaperPopup_P{playerIndex + 1}" : "NoPaperPopup_Solo");
        noAmmoPopupObj.transform.SetParent(canvas.transform, false);
        noAmmoPopupObj.transform.SetAsFirstSibling();

        RectTransform popRect = noAmmoPopupObj.AddComponent<RectTransform>();
        float anchorX = isMultiplayer ? (isRightSide ? 0.75f : 0.25f) : 0.5f;
        popRect.anchorMin = new Vector2(anchorX, 0.5f);
        popRect.anchorMax = new Vector2(anchorX, 0.5f);
        popRect.pivot = new Vector2(0.5f, 0.5f);
        popRect.anchoredPosition = new Vector2(0f, -95f);
        popRect.sizeDelta = new Vector2(360f, 44f);

        Image popBg = noAmmoPopupObj.AddComponent<Image>();
        popBg.color = new Color(0.72f, 0.10f, 0.10f, 0.92f);

        Outline popOutline = noAmmoPopupObj.AddComponent<Outline>();
        popOutline.effectColor = new Color(1f, 0.78f, 0.2f, 0.85f);
        popOutline.effectDistance = new Vector2(1.5f, -1.5f);

        noAmmoPopupText = CreateChargeTMP(
            noAmmoPopupObj.transform,
            "WarningLabel",
            "OUT OF PAPER! MOVE TO RELOAD",
            sharedFont,
            Vector2.zero,
            Vector2.one,
            new Vector2(12f, 4f),
            new Vector2(-12f, -4f),
            18f,
            TextAlignmentOptions.Center,
            Color.white
        );

        noAmmoPopupObj.SetActive(false);
    }

    private TMP_Text CreateChargeTMP(
        Transform parent,
        string objName,
        string initialText,
        TMP_FontAsset font,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax,
        float fontSize,
        TextAlignmentOptions alignment,
        Color color)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = initialText;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = alignment;
        tmp.color = color;
        return tmp;
    }

    private void UpdateChargeHUD()
    {
        EnsureChargeHUD();
        if (chargeCardObj == null) return;

        if (!chargeCardObj.activeSelf)
            chargeCardObj.SetActive(true);

        int max = MaxPaperCharges;
        float reloadDuration = Mathf.Max(0.1f, chargeReloadTime);
        float reloadProgress = Mathf.Clamp01(reloadTimer / reloadDuration);
        float remaining = NextChargeReloadRemaining;
        bool pausedByStanding = requireMovementToReload && !isActuallyMoving;

        Color goldColor = new Color(0.96f, 0.65f, 0.12f, 1f);
        Color reloadColor = new Color(0.35f, 0.78f, 1f, 1f);
        Color pausedColor = new Color(1f, 0.58f, 0.22f, 1f);
        Color emptyColor = new Color(1f, 0.30f, 0.28f, 1f);

        bool flashingEmpty = emptyFlashTimer > 0f && currentCharges == 0;

        if (chargeAccentBar != null)
            chargeAccentBar.color = flashingEmpty || currentCharges == 0 ? emptyColor : (pausedByStanding && currentCharges < max ? pausedColor : goldColor);

        if (chargeStatusText != null)
        {
            if (currentCharges >= max)
            {
                chargeStatusText.text = $"{currentCharges} / {max}";
                chargeStatusText.color = goldColor;
            }
            else if (pausedByStanding)
            {
                chargeStatusText.text = $"{currentCharges}/{max} • MOVE TO RELOAD";
                chargeStatusText.color = currentCharges == 0 ? emptyColor : pausedColor;
            }
            else if (currentCharges == 0)
            {
                chargeStatusText.text = $"RELOADING {remaining:0.0}s";
                chargeStatusText.color = reloadColor;
            }
            else
            {
                chargeStatusText.text = $"{currentCharges}/{max}  (+{remaining:0.0}s)";
                chargeStatusText.color = Color.white;
            }
        }

        for (int i = 0; i < chargeFillRects.Count; i++)
        {
            RectTransform fillRect = chargeFillRects[i];
            Image fillImg = chargeFillImages[i];
            if (fillRect == null || fillImg == null) continue;

            if (i < currentCharges)
            {
                fillRect.anchorMax = Vector2.one;
                fillImg.color = goldColor;
            }
            else if (i == currentCharges)
            {
                fillRect.anchorMax = new Vector2(reloadProgress, 1f);
                fillImg.color = flashingEmpty ? emptyColor : (pausedByStanding ? pausedColor : reloadColor);
            }
            else
            {
                fillRect.anchorMax = new Vector2(0f, 1f);
                fillImg.color = goldColor;
            }
        }

        if (noAmmoPopupObj != null)
        {
            bool showPopup = noAmmoPopupTimer > 0f && currentCharges == 0;
            if (noAmmoPopupObj.activeSelf != showPopup)
                noAmmoPopupObj.SetActive(showPopup);

            if (showPopup && noAmmoPopupText != null)
            {
                noAmmoPopupText.text = pausedByStanding
                    ? "OUT OF PAPER! MOVE TO RELOAD!"
                    : $"RELOADING PAPER... {remaining:0.0}s";
            }
        }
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
