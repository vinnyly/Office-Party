using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class PlayerSelectMenu : OfficeMenuUI
{
    private const string RemoteGamepadUrl = "https://remotegamepad.com/pc/";
    private const float PhoneGuideWidth = 352f;
    private const float PhoneGuideMargin = 16f;

    private class PlayerSlotView
    {
        public Color color;
        public Image outlineImage;
        public TMP_Text stateText;

        public Image wasdBg;
        public Image arrowsBg;
        public Image phoneBg;
    }

    private readonly PlayerSlotView[] slotViews = new PlayerSlotView[GameController.MaxPlayers];
    private Sprite phoneIconSprite;
    private Sprite arrowsIconSprite;
    private bool fontSupportsArrows;

    private readonly PlayerSlotState[] slots = new PlayerSlotState[GameController.MaxPlayers];
    private readonly GameObject[] previews = new GameObject[GameController.MaxPlayers];
    private RectTransform canvasRect;
    private Camera view;
    private BoxCollider platform;
    private Button playButton;
    private RectTransform phoneGuide;
    // Unity can restore the UI references on script reload before the runtime slot views exist.
    [System.NonSerialized] private bool initialized;
    private float authoredFov;
    private Vector2 layoutSize;
    private float layoutAspect;

    public void Open(Camera selectCamera, BoxCollider stage, GameObject[] workers,
        bool restore, UnityAction continueFromPlayerSelect)
    {
        view = selectCamera;
        platform = stage;
        authoredFov = view.fieldOfView;
        canvasRect = (RectTransform)transform;
        if (restore)
            PlayerSelectionSession.CopyTo(slots);
        roundedSquareSprite = CreateRoundedRectSprite(64, 16);
        phoneIconSprite = CreatePhoneIconSprite(48);
        fontSupportsArrows = CheckFontSupportsArrows(OfficeUITheme.BodyFont);
        if (!fontSupportsArrows)
            arrowsIconSprite = CreateArrowsIconSprite(64, 32);

        var poseMesh = new Mesh { name = "Player select pose measurement" };
        var poseVertices = new List<Vector3>();
        for (int i = 0; i < slots.Length; i++)
        {
            if (!slots[i].IsReady || !slots[i].IsDeviceAvailable)
                slots[i].Clear();
            Vector3 feet = SlotPosition(i);
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(view.transform.position - feet, Vector3.up));
            previews[i] = Instantiate(workers[i], feet, facing);
            Animator animator = previews[i].GetComponentInChildren<Animator>();
            if (animator != null && animator.runtimeAnimatorController != null)
                animator.Update(0f);
            float sole = SkinnedPose.LowestPoint(previews[i].GetComponentsInChildren<SkinnedMeshRenderer>(),
                poseMesh, poseVertices);
            if (!float.IsPositiveInfinity(sole))
                previews[i].transform.position += Vector3.up * (feet.y - sole);
            previews[i].SetActive(false);
        }
        Destroy(poseMesh);

        BuildPlayerSlots();
        playButton = CreateButton("Continue", canvasRect, 0f, 260f, 48f, () =>
        {
            if (!playButton.interactable) return;
            PlayerSelectionSession.Save(slots);
            continueFromPlayerSelect();
        }, out TMP_Text continueLabel);
        continueLabel.fontSize = 28f;
        RectTransform playRect = playButton.image.rectTransform;
        playRect.anchorMin = playRect.anchorMax = new Vector2(0.5f, 0.075f);
        TMP_Text hint = CreateText("Player Count Hint", canvasRect, new Vector2(0f, 40f), new Vector2(260f, 28f), 20f);
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = playRect.anchorMin;
        hint.rectTransform.pivot = new Vector2(0.5f, 0f);
        hint.text = $"{GameController.MinimumPlayers}+ players to start";
        BuildPhoneGuide();
        initialized = true;
        if (isActiveAndEnabled) ActivateSelection();
    }

    private void BuildPhoneGuide()
    {
        phoneGuide = CreateRect("How to use Phone Controller", canvasRect, Vector2.zero, Vector2.zero);
        phoneGuide.anchorMin = phoneGuide.anchorMax = phoneGuide.pivot = new Vector2(1f, 0f);
        Image background = phoneGuide.gameObject.AddComponent<Image>();
        OfficeUITheme.StylePanel(background, 6);
        background.raycastTarget = false;

        float top = 12f;
        AddPhoneGuideLine("Title", "How to use Phone Controller", 23f, 12f, ref top);
        AddPhoneGuideLine("PC Setup", "1. Download app on main device", 15f, 12f, ref top);
        TMP_Text link = AddPhoneGuideLine("PC Download Link", RemoteGamepadUrl, 15f, 28f, ref top);
        link.color = OfficeUITheme.Amber;
        link.fontStyle = FontStyles.Underline;
        link.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Ceil(link.preferredWidth) + 2f);
        link.raycastTarget = true;
        Button download = link.gameObject.AddComponent<Button>();
        download.targetGraphic = link;
        ColorBlock colors = download.colors;
        colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f);
        download.colors = colors;
        OfficeSounds.AddButtonClick(download);
        download.onClick.AddListener(() => Application.OpenURL(RemoteGamepadUrl));
        AddPhoneGuideLine("Phone Setup", "2. Download app on PHONE: Remote Gamepad (Android/iOS).", 15f, 12f, ref top);
        AddPhoneGuideLine("Wi-Fi Setup", "3a. FOR 1 PHONE, ensure both phone and device are on the same Wi-Fi.\n*Some Wi-Fis don't allow 2 phones.", 15f, 12f, ref top);
        AddPhoneGuideLine("Hotspot Setup", "3b. FOR 2+ PHONES, open device hotspot and connect phone(s) to it.\n- Windows: Settings > Network & internet > Mobile hotspot.\n- Mac: System Settings > General > Sharing > Internet Sharing.", 15f, 12f, ref top);
        AddPhoneGuideLine("Connect", "4. Connect via app instructions and use default control.", 15f, 12f, ref top);
        AddPhoneGuideLine("Join", "5. Click Phone icon and move joystick to join!", 15f, 12f, ref top);
        phoneGuide.sizeDelta = new Vector2(PhoneGuideWidth, top + 8f);
    }

    private TMP_Text AddPhoneGuideLine(string name, string text, float fontSize, float inset, ref float top)
    {
        float width = PhoneGuideWidth - inset - 12f;
        TMP_Text label = CreateText(name, phoneGuide, new Vector2(inset, -top), new Vector2(width, 0f), fontSize);
        label.text = text;
        label.alignment = TextAlignmentOptions.TopLeft;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        float height = Mathf.Ceil(label.GetPreferredValues(text, width, Mathf.Infinity).y);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        top += height + 4f;
        return label;
    }

    private Vector3 SlotPosition(int index)
    {
        float x = ((index + 0.5f) / slots.Length - 0.5f) * platform.size.x;
        // Number the slots from screen left even when the camera faces the platform's opposite side.
        if (Vector3.Dot(platform.transform.right, view.transform.right) < 0f)
            x = -x;
        return platform.transform.TransformPoint(platform.center + new Vector3(x, platform.size.y * 0.5f, 0f));
    }

    private void LayoutCards()
    {
        // Widen the vertical lens on narrow displays so the full lineup stays in frame.
        Vector2 size = canvasRect.rect.size;
        float aspect = view.aspect;
        if (size == layoutSize && Mathf.Approximately(aspect, layoutAspect)) return;
        layoutSize = size;
        layoutAspect = aspect;
        const float lineupAspect = 1.6f;
        view.fieldOfView = aspect >= lineupAspect ? authoredFov : Camera.HorizontalToVerticalFieldOfView(
            Camera.VerticalToHorizontalFieldOfView(authoredFov, lineupAspect), aspect);
        float column = Mathf.Abs(view.WorldToViewportPoint(SlotPosition(1)).x -
            view.WorldToViewportPoint(SlotPosition(0)).x) * size.x;
        float scale = Mathf.Min(column * 0.92f, size.y * 0.54f) / 220f;
        for (int i = 0; i < slots.Length; i++)
        {
            RectTransform card = slotViews[i].outlineImage.rectTransform;
            float x = view.WorldToViewportPoint(SlotPosition(i)).x;
            card.pivot = new Vector2(0.5f, 1f);
            card.anchorMin = card.anchorMax = new Vector2(x, 0.97f);
            card.localScale = Vector3.one * scale;
        }

        // Keep the right-aligned guide clear of Continue and the hint on narrow screens.
        bool sharesBottomRow = size.x * 0.5f - PhoneGuideMargin >= PhoneGuideWidth + 146f;
        float guideBottom = sharesBottomRow ? PhoneGuideMargin : size.y * 0.075f + 78f;
        float guideHeight = size.y * 0.43f - guideBottom;
        float guideScale = Mathf.Clamp01(Mathf.Min(
            (size.x - 2f * PhoneGuideMargin) / PhoneGuideWidth,
            guideHeight / phoneGuide.sizeDelta.y));
        phoneGuide.anchoredPosition = new Vector2(-PhoneGuideMargin, guideBottom);
        phoneGuide.localScale = Vector3.one * guideScale;
    }

    private void Choose(int index, PlayerControlMode mode)
    {
        bool deselect = slots[index].mode == mode ||
            (mode == PlayerControlMode.WaitingForGamepad && slots[index].mode == PlayerControlMode.RemoteGamepad);
        slots[index].Clear();
        if (!deselect)
        {
            if (mode == PlayerControlMode.Wasd || mode == PlayerControlMode.Arrows)
            {
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].mode == mode) slots[i].Clear();
            }
            slots[index].mode = mode;
        }
        Refresh();
    }

    private void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].mode != PlayerControlMode.RemoteGamepad || slots[i].gamepadDeviceId != device.deviceId)
                    continue;
                slots[i].Clear();
                Refresh();
                break;
            }
        }
        else if ((change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected) &&
            RemoteGamepadUtility.IsRemoteGamepad(device, out Gamepad pad))
            TryBind(pad);
    }

    private void Update()
    {
        if (!initialized || System.Array.FindIndex(slots, s => s.mode == PlayerControlMode.WaitingForGamepad) < 0)
            return;
        foreach (Gamepad pad in Gamepad.all)
            if (RemoteGamepadUtility.IsRemoteGamepad(pad, out _) && RemoteGamepadUtility.HasPairingInput(pad))
                TryBind(pad);
    }

    private void TryBind(Gamepad pad)
    {
        int waiting = System.Array.FindIndex(slots, s => s.mode == PlayerControlMode.WaitingForGamepad);
        if (waiting < 0 || System.Array.Exists(slots, s => s.mode == PlayerControlMode.RemoteGamepad && s.gamepadDeviceId == pad.deviceId))
            return;
        slots[waiting].mode = PlayerControlMode.RemoteGamepad;
        slots[waiting].gamepadDeviceId = pad.deviceId;
        slots[waiting].deviceLabel = pad.name;
        Refresh();
    }

    // Builds the 4 rounded-square player cards in a horizontal row.
    private void BuildPlayerSlots()
    {
        const float cardSize = 220f;
        for (int i = 0; i < GameController.MaxPlayers; i++)
        {
            int slotIndex = i;
            Color playerColor = PlayerColors[i % PlayerColors.Length];

            RectTransform outlineRect = CreateRect(
                $"Player {i + 1} Card",
                canvasRect,
                Vector2.zero,
                new Vector2(cardSize, cardSize)
            );

            Image outlineImage = outlineRect.gameObject.AddComponent<Image>();
            outlineImage.sprite = roundedSquareSprite;
            outlineImage.type = Image.Type.Sliced;
            outlineImage.color = playerColor;

            RectTransform fillRect = CreateRect(
                "Fill",
                outlineRect,
                Vector2.zero,
                Vector2.zero
            );

            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(5f, 5f);
            fillRect.offsetMax = new Vector2(-5f, -5f);

            Image fillImage = fillRect.gameObject.AddComponent<Image>();
            OfficeUITheme.StylePanel(fillImage, 6);
            fillImage.raycastTarget = false;

            TMP_Text nameText = CreateText(
                "Player Label",
                outlineRect,
                new Vector2(0, 66),
                new Vector2(190, 38),
                24
            );

            nameText.text = $"Player {i + 1}";

            TMP_Text stateText = CreateText(
                "State Label",
                outlineRect,
                new Vector2(0, 14),
                new Vector2(194, 46),
                15
            );

            stateText.text = "";

            const float btnWidth = 58f;
            const float btnHeight = 40f;
            const float btnY = -66f;
            const float btnStep = 66f;

            Button wasdBtn = CreateOptionButton(
                "WASD",
                outlineRect,
                new Vector2(-btnStep, btnY),
                new Vector2(btnWidth, btnHeight),
                () => Choose(slotIndex, PlayerControlMode.Wasd),
                out Image wasdBg
            );

            TMP_Text wasdLabel = CreateText(
                "Label",
                wasdBtn.transform,
                Vector2.zero,
                new Vector2(btnWidth - 4, btnHeight - 4),
                13
            );

            wasdLabel.color = Color.black;
            wasdLabel.text = "WASD";

            Button arrowsBtn = CreateOptionButton(
                "Arrows",
                outlineRect,
                new Vector2(0, btnY),
                new Vector2(btnWidth, btnHeight),
                () => Choose(slotIndex, PlayerControlMode.Arrows),
                out Image arrowsBg
            );

            if (fontSupportsArrows)
            {
                TMP_Text arrowsLabel = CreateText(
                    "Label",
                    arrowsBtn.transform,
                    Vector2.zero,
                    new Vector2(btnWidth - 4, btnHeight - 4),
                    13
                );

                arrowsLabel.color = Color.black;
                arrowsLabel.text = "↑←↓→";
            }
            else
            {
                CreateIcon(
                    "Arrows Icon",
                    arrowsBtn.transform,
                    new Vector2(46, 22),
                    arrowsIconSprite
                );
            }

            Button phoneBtn = CreateOptionButton(
                "Phone",
                outlineRect,
                new Vector2(btnStep, btnY),
                new Vector2(btnWidth, btnHeight),
                () => Choose(slotIndex, PlayerControlMode.WaitingForGamepad),
                out Image phoneBg
            );

            CreateIcon(
                "Phone Icon",
                phoneBtn.transform,
                new Vector2(26, 26),
                phoneIconSprite
            );

            slotViews[i] = new PlayerSlotView
            {
                color = playerColor,
                outlineImage = outlineImage,
                stateText = stateText,
                wasdBg = wasdBg,
                arrowsBg = arrowsBg,
                phoneBg = phoneBg
            };
        }
    }

    // Refreshes all 4 player square visuals (outline vs filled, button highlights, waiting text).
    private void Refresh()
    {
        int readyCount = System.Array.FindAll(slots, slot => slot.IsReady).Length;
        playButton.interactable = readyCount >= GameController.MinimumPlayers;
        for (int i = 0; i < slots.Length; i++)
        {
            PlayerSlotView view = slotViews[i];
            PlayerSlotState slot = slots[i];

            bool isSelected = slot.IsReady;
            previews[i].SetActive(isSelected);
            view.outlineImage.color = isSelected ? view.color : Color.Lerp(Color.black, view.color, 0.55f);

            switch (slot.mode)
            {
                case PlayerControlMode.Wasd:
                    view.stateText.text = "WASD";
                    break;
                case PlayerControlMode.Arrows:
                    view.stateText.text = "Arrow Keys";
                    break;
                case PlayerControlMode.WaitingForGamepad:
                    view.stateText.text = "Waiting for phone control input";
                    break;
                case PlayerControlMode.RemoteGamepad:
                    view.stateText.text = string.IsNullOrEmpty(slot.deviceLabel)
                        ? "Connected"
                        : slot.deviceLabel;
                    break;
                default:
                    view.stateText.text = "";
                    break;
            }

            SetOptionVisual(
                view.wasdBg,
                slot.mode == PlayerControlMode.Wasd,
                false
            );

            SetOptionVisual(
                view.arrowsBg,
                slot.mode == PlayerControlMode.Arrows,
                false
            );

            SetOptionVisual(
                view.phoneBg,
                slot.mode == PlayerControlMode.RemoteGamepad,
                slot.mode == PlayerControlMode.WaitingForGamepad
            );
        }
    }

    private static void SetOptionVisual(
        Image bg,
        bool isSelected,
        bool isWaiting)
    {
        OfficeUITheme.SetButtonBackground(bg, isSelected || isWaiting ? (Color)OfficeUITheme.Amber : Color.white);
    }

    private static bool CheckFontSupportsArrows(TMP_FontAsset font)
    {
        return font != null && font.HasCharacter('↑', true, true) &&
               font.HasCharacter('←', true, true) &&
               font.HasCharacter('↓', true, true) &&
               font.HasCharacter('→', true, true);
    }

    private static void CreateIcon(
        string name,
        Transform parent,
        Vector2 size,
        Sprite sprite)
    {
        Image image = CreateRect(
            name,
            parent,
            Vector2.zero,
            size
        ).gameObject.AddComponent<Image>();

        image.sprite = sprite;
        image.preserveAspect = true;
        image.color = Color.black;
        image.raycastTarget = false;

    }

    private Button CreateOptionButton(
        string name,
        Transform parent,
        Vector2 position,
        Vector2 size,
        UnityAction action,
        out Image background)
    {
        RectTransform rect = CreateRect(name, parent, position, size);

        background = rect.gameObject.AddComponent<Image>();
        background.sprite = roundedSquareSprite;
        background.type = Image.Type.Sliced;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(action);
        OfficeUITheme.StyleButton(button);
        OfficeUITheme.SetButtonBackground(background, Color.white);

        return button;
    }

    private Sprite CreatePhoneIconSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[size * size];
        float cx = size * 0.5f;
        float cy = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                float outerDist = RoundedBoxSdf(px - cx, py - cy, 11f, 18f, 3.5f);
                float innerDist = RoundedBoxSdf(px - cx, py - cy, 8.5f, 15.5f, 1.5f);

                bool isFrame = outerDist <= 0f && innerDist >= 0f;
                bool isSpeaker = Mathf.Abs(px - cx) <= 3.5f && Mathf.Abs(py - (cy + 12.2f)) <= 0.9f;
                bool isHomeBar = Mathf.Abs(px - cx) <= 3.5f && Mathf.Abs(py - (cy - 12.5f)) <= 1.0f;

                float alpha = (isFrame || isSpeaker || isHomeBar) ? 1f : 0f;
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        Sprite sprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f
        );

        generatedAssets.Add(tex);
        generatedAssets.Add(sprite);
        return sprite;
    }

    private Sprite CreateArrowsIconSprite(int width, int height)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels = new Color[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = Color.clear;
        }

        DrawArrow(pixels, width, height, 8, height / 2, Vector2Int.up);
        DrawArrow(pixels, width, height, 24, height / 2, Vector2Int.left);
        DrawArrow(pixels, width, height, 40, height / 2, Vector2Int.down);
        DrawArrow(pixels, width, height, 56, height / 2, Vector2Int.right);

        tex.SetPixels(pixels);
        tex.Apply();

        Sprite sprite = Sprite.Create(
            tex,
            new Rect(0, 0, width, height),
            new Vector2(0.5f, 0.5f),
            100f
        );

        generatedAssets.Add(tex);
        generatedAssets.Add(sprite);
        return sprite;
    }

    private static void DrawArrow(
        Color[] pixels,
        int width,
        int height,
        int cx,
        int cy,
        Vector2Int dir)
    {
        for (int step = -5; step <= 5; step++)
        {
            int px = cx + dir.x * step;
            int py = cy + dir.y * step;
            SetThickPixel(pixels, width, height, px, py);
        }

        Vector2Int perp = new Vector2Int(-dir.y, dir.x);
        int tipX = cx + dir.x * 5;
        int tipY = cy + dir.y * 5;

        for (int head = 1; head <= 4; head++)
        {
            int bx = tipX - dir.x * head;
            int by = tipY - dir.y * head;

            SetThickPixel(pixels, width, height, bx + perp.x * head, by + perp.y * head);
            SetThickPixel(pixels, width, height, bx - perp.x * head, by - perp.y * head);
        }
    }

    private static void SetThickPixel(Color[] pixels, int width, int height, int x, int y)
    {
        for (int dy = 0; dy <= 1; dy++)
        {
            for (int dx = 0; dx <= 1; dx++)
            {
                int px = x + dx;
                int py = y + dy;

                if (px >= 0 && px < width && py >= 0 && py < height)
                {
                    pixels[py * width + px] = Color.white;
                }
            }
        }
    }

    private static float RoundedBoxSdf(float x, float y, float halfW, float halfH, float radius)
    {
        float qx = Mathf.Abs(x) - (halfW - radius);
        float qy = Mathf.Abs(y) - (halfH - radius);

        float outside = Mathf.Sqrt(
            Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) +
            Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)
        );

        return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
    }

    private void LateUpdate()
    {
        if (initialized) LayoutCards();
    }

    private void OnEnable()
    {
        if (initialized) ActivateSelection();
    }

    private void ActivateSelection()
    {
        InputSystem.onDeviceChange += OnDeviceChange;
        for (int i = 0; i < slots.Length; i++)
            if (!slots[i].IsDeviceAvailable)
                slots[i].Clear();
        LayoutCards();
        Refresh();
    }

    private void OnDisable()
    {
        InputSystem.onDeviceChange -= OnDeviceChange;
        foreach (GameObject preview in previews)
            if (preview != null)
                preview.SetActive(false);
    }
}
