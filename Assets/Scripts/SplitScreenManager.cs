using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// Sets up 2-player side-by-side split-screen:
/// - Left half: Player 1 (Keyboard + Mouse)
/// - Right half: Player 2 (RemoteGamepad / Unity InputSystem Gamepad)
/// Automatically clones Player 2 if only one PlayerThrower exists in the scene.
/// </summary>
public class SplitScreenManager : MonoBehaviour
{
    [Header("Split Screen Settings")]
    public bool enableSplitScreen = true;
    public int p2GamepadIndex = 0;
    public Vector3 p2SpawnOffset = new Vector3(1.5f, 0f, 0f);

    [Header("P2 Appearance")]
    [Tooltip("Assign the Receptionist (or any other character) prefab here to use as P2's visual mesh. " +
             "The prefab's mesh/renderers are parented onto the P2 controller object. Leave empty to use the default tinted-clone look.")]
    public GameObject p2CharacterPrefab;

    private bool setupDone;
    private GameObject dividerLine;
    private GameObject p1Badge;
    private GameObject p2Badge;
    private TMP_Text p2StatusText;
    private PlayerThrower player1;
    private PlayerThrower player2;

    public static SplitScreenManager EnsureInitialized()
    {
        // In single-player mode the split-screen is never needed.
        if (GameModeManager.SelectedMode == GameModeManager.Mode.SinglePlayer)
            return null;

        SplitScreenManager existing = FindFirstObjectByType<SplitScreenManager>();
        if (existing == null)
        {
            GameObject host = new GameObject("SplitScreenManager");
            existing = host.AddComponent<SplitScreenManager>();
        }
        existing.InitializeSplitScreen();
        return existing;
    }

    private void Awake()
    {
        // Only auto-init when multiplayer has already been selected (e.g. Play Again reload).
        if (GameModeManager.IsMultiplayer)
            InitializeSplitScreen();
    }

    public void InitializeSplitScreen()
    {
        if (setupDone || !enableSplitScreen) return;
        if (!GameModeManager.IsMultiplayer) return;   // single-player: skip entirely

        PlayerThrower[] existingPlayers = FindObjectsByType<PlayerThrower>(FindObjectsSortMode.None);
        if (existingPlayers == null || existingPlayers.Length == 0) return;

        setupDone = true;

        // Identify Player 1
        player1 = existingPlayers[0];
        for (int i = 0; i < existingPlayers.Length; i++)
        {
            if (existingPlayers[i].playerIndex == 0)
            {
                player1 = existingPlayers[i];
                break;
            }
        }

        ConfigurePlayer1(player1);

        // Identify or spawn Player 2
        for (int i = 0; i < existingPlayers.Length; i++)
        {
            if (existingPlayers[i] != player1)
            {
                player2 = existingPlayers[i];
                break;
            }
        }

        if (player2 == null)
            player2 = SpawnPlayer2From(player1);

        if (player2 != null)
            ConfigurePlayer2(player2);

        BuildSplitScreenUI();
    }

    private void ConfigurePlayer1(PlayerThrower p1)
    {
        p1.playerIndex = 0;
        p1.controlMode = PlayerThrower.ControlMode.KeyboardMouse;

        Camera p1Cam = p1.GetComponentInChildren<Camera>();
        if (p1Cam != null)
            p1Cam.rect = new Rect(0f, 0f, 0.5f, 1f);
    }

    private PlayerThrower SpawnPlayer2From(PlayerThrower p1)
    {
        Vector3 spawnPos = FindSafeSpawnPosition(p1);
        GameObject p2Obj = Instantiate(p1.gameObject, spawnPos, p1.transform.rotation);
        p2Obj.name = "Player2_RemoteGamepad";

        // Ensure CharacterController respects exact spawn position
        CharacterController cc = p2Obj.GetComponent<CharacterController>();
        if (cc != null)
        {
            cc.enabled = false;
            p2Obj.transform.position = spawnPos;
            cc.enabled = true;
        }

        if (p2CharacterPrefab != null)
        {
            // ── Receptionist (or custom) visual swap ──────────────────────────
            // 1. Remove old Animator and Renderer children from the clone so the
            //    original mesh/rig animator doesn't show through or conflict with P2's visual.
            Animator[] oldAnimators = p2Obj.GetComponentsInChildren<Animator>(true);
            foreach (Animator oldAnim in oldAnimators)
            {
                oldAnim.enabled = false;
                Object.Destroy(oldAnim);
            }

            Renderer[] oldRenderers = p2Obj.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in oldRenderers)
            {
                // Don't destroy the Camera child – only mesh/skinned-mesh renderers
                if (r is MeshRenderer || r is SkinnedMeshRenderer)
                    Object.Destroy(r.gameObject);
            }

            // 2. Instantiate the character prefab and parent it to P2's root.
            //    Preserve the prefab's own scale (set in the Inspector, e.g. 0.8).
            GameObject visualRoot = Instantiate(p2CharacterPrefab, p2Obj.transform);
            visualRoot.name = "P2_Visual";
            visualRoot.transform.localPosition = Vector3.zero;
            visualRoot.transform.localRotation = Quaternion.identity;
            visualRoot.transform.localScale    = p2CharacterPrefab.transform.localScale; // keep prefab scale

            // 3. Remove any physics/nav components that may live on the visual prefab
            //    (the controller already lives on p2Obj).
            foreach (Collider col in visualRoot.GetComponentsInChildren<Collider>(true))
                Object.Destroy(col);
            foreach (Rigidbody rb in visualRoot.GetComponentsInChildren<Rigidbody>(true))
                Object.Destroy(rb);

            // 4. Wire up the Animator on PlayerThrower, re-using P1's controller
            //    and root-motion settings while keeping the prefab's own Humanoid Avatar
            //    so the walking animation retargets cleanly onto P2's skeleton.
            PlayerThrower pt = p2Obj.GetComponent<PlayerThrower>();
            if (pt != null)
            {
                if (pt.throwPoint != null && pt.throwPoint.parent != null && !pt.throwPoint.IsChildOf(visualRoot.transform))
                {
                    Transform matchingBone = FindChildRecursive(visualRoot.transform, pt.throwPoint.parent.name);
                    if (matchingBone != null)
                        pt.throwPoint.SetParent(matchingBone, false);
                }

                Animator newAnim = visualRoot.GetComponentInChildren<Animator>(true);
                if (newAnim != null)
                {
                    Animator p1Anim = p1 != null
                        ? p1.GetComponentInChildren<Animator>(true)
                        : null;

                    if (p1Anim != null)
                    {
                        newAnim.runtimeAnimatorController = p1Anim.runtimeAnimatorController;
                        if (newAnim.avatar == null)
                            newAnim.avatar = p1Anim.avatar;
                        newAnim.applyRootMotion = p1Anim.applyRootMotion;
                        newAnim.updateMode      = p1Anim.updateMode;
                        newAnim.cullingMode     = p1Anim.cullingMode;
                    }

                    newAnim.Rebind();
                    newAnim.Update(0f);
                    pt.animator = newAnim;
                }
            }
        }
        else
        {
            // Fallback: subtle cool tint so players can tell each other apart
            Renderer[] renderers = p2Obj.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].material != null && renderers[i].material.HasProperty("_BaseColor"))
                {
                    Color c = renderers[i].material.GetColor("_BaseColor");
                    renderers[i].material.SetColor("_BaseColor", Color.Lerp(c, new Color(0.55f, 0.85f, 1f, 1f), 0.25f));
                }
            }
        }

        return p2Obj.GetComponent<PlayerThrower>();
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null || string.IsNullOrEmpty(targetName)) return null;
        if (root.name == targetName) return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildRecursive(root.GetChild(i), targetName);
            if (found != null)
                return found;
        }

        return null;
    }

    private void ConfigurePlayer2(PlayerThrower p2)
    {
        p2.playerIndex = 1;
        p2.controlMode = PlayerThrower.ControlMode.Gamepad;
        p2.gamepadIndex = p2GamepadIndex;

        Camera p2Cam = p2.GetComponentInChildren<Camera>();
        if (p2Cam != null)
        {
            p2Cam.tag = "Untagged";
            p2Cam.rect = new Rect(0.5f, 0f, 0.5f, 1f);

            AudioListener extraListener = p2Cam.GetComponent<AudioListener>();
            if (extraListener != null)
                Destroy(extraListener);
        }
    }

    private Vector3 FindSafeSpawnPosition(PlayerThrower p1)
    {
        Vector3[] candidates =
        {
            p1.transform.position + p1.transform.TransformDirection(p2SpawnOffset),
            p1.transform.position + p1.transform.right * 1.5f,
            p1.transform.position - p1.transform.right * 1.5f,
            p1.transform.position + p1.transform.forward * 1.5f,
            p1.transform.position - p1.transform.forward * 1.5f
        };

        for (int i = 0; i < candidates.Length; i++)
        {
            Vector3 candidate = candidates[i];
            if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 1.5f, NavMesh.AllAreas))
            {
                Vector3 pos = new Vector3(navHit.position.x, p1.transform.position.y, navHit.position.z);
                if (!Physics.CheckSphere(pos + Vector3.up * 0.9f, 0.35f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    return pos;
            }
        }

        return p1.transform.position + p1.transform.right * 1.4f;
    }

    private void BuildSplitScreenUI()
    {
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        TMP_FontAsset sharedFont = null;
        TMP_Text existingTmp = FindFirstObjectByType<TMP_Text>();
        if (existingTmp != null)
            sharedFont = existingTmp.font;

        // Vertical Split-Screen Divider Line
        dividerLine = new GameObject("SplitScreen_Divider");
        dividerLine.transform.SetParent(canvas.transform, false);
        dividerLine.transform.SetAsFirstSibling();
        RectTransform divRect = dividerLine.AddComponent<RectTransform>();
        divRect.anchorMin = new Vector2(0.5f, 0f);
        divRect.anchorMax = new Vector2(0.5f, 1f);
        divRect.pivot = new Vector2(0.5f, 0.5f);
        divRect.anchoredPosition = Vector2.zero;
        divRect.sizeDelta = new Vector2(3f, 0f);
        dividerLine.AddComponent<Image>().color = new Color(0.96f, 0.65f, 0.12f, 0.75f);

        // Bottom-Left P1 Badge
        p1Badge = CreateCornerBadge(
            canvas.transform,
            "P1_Badge",
            new Vector2(0f, 0f),
            new Vector2(0f, 0f),
            new Vector2(18f, 14f),
            new Vector2(390f, 34f),
            "P1: WASD + Mouse  |  P: Grab  •  Space: Throw",
            sharedFont,
            out _
        );

        // Bottom-Right P2 RemoteGamepad Badge
        p2Badge = CreateCornerBadge(
            canvas.transform,
            "P2_Badge",
            new Vector2(1f, 0f),
            new Vector2(1f, 0f),
            new Vector2(-18f, 14f),
            new Vector2(460f, 34f),
            "P2: Waiting for RemoteGamepad...",
            sharedFont,
            out p2StatusText
        );
    }

    private GameObject CreateCornerBadge(
        Transform parent,
        string objName,
        Vector2 anchor,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 size,
        string initialText,
        TMP_FontAsset font,
        out TMP_Text textOut)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(parent, false);
        obj.transform.SetAsFirstSibling();

        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        obj.AddComponent<Image>().color = new Color(0.07f, 0.09f, 0.13f, 0.85f);

        GameObject txtObj = new GameObject("Label");
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform trt = txtObj.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(10f, 2f);
        trt.offsetMax = new Vector2(-10f, -2f);

        TextMeshProUGUI tmp = txtObj.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = initialText;
        tmp.fontSize = 15f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        textOut = tmp;

        return obj;
    }

    private void Update()
    {
        bool showGameplayOverlay = Time.timeScale > 0f;

        if (dividerLine != null && dividerLine.activeSelf != showGameplayOverlay)
            dividerLine.SetActive(showGameplayOverlay);

        if (p1Badge != null && p1Badge.activeSelf != showGameplayOverlay)
            p1Badge.SetActive(showGameplayOverlay);

        if (p2Badge != null && p2Badge.activeSelf != showGameplayOverlay)
            p2Badge.SetActive(showGameplayOverlay);

        if (showGameplayOverlay && p2StatusText != null && player2 != null)
        {
            if (player2.IsGamepadConnected)
            {
                p2StatusText.text = "P2 (RemoteGamepad): X/L1 Grab • A/R1/RT Throw • Y Aim";
                p2StatusText.color = new Color(0.94f, 0.96f, 0.98f, 1f);
            }
            else
            {
                p2StatusText.text = "P2: Connect RemoteGamepad (Phone Controller)";
                p2StatusText.color = new Color(0.96f, 0.65f, 0.12f, 1f);
            }
        }
    }
}
