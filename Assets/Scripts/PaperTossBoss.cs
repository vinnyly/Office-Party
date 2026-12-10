using System;
using System.Collections;
using UnityEngine;

public sealed class PaperTossBoss : MonoBehaviour
{
    internal const float PeekSeconds = 2.5f;
    internal const float PeekRevealSeconds = 0.24f;
    private const float GrabGraceSeconds = 0.5f;
    private const float PeekSecondsAfterGrab = 1f;
    private const float CapturePeekCooldownSeconds = 5f;
    private const float PeekTravel = 0.88f;
    private const float ScuffleDelaySeconds = 0.5f;
    private const float ScuffleSeconds = 4f;
    private const float GrabHeight = 0.23f;
    private const float SmokeSizeMultiplier = 1.5f;
    private const float StarMotionMultiplier = 1.65f;
    private const float StickTopAngle = -25f;
    private const float StickBottomAngle = 130f;
    private const float StickStrikeSeconds = 0.18f;
    private const float StickHoldSeconds = 0.07f;
    private const float StickResetSeconds = 0.33f;

    [SerializeField] private Transform[] peekAngles;
    [SerializeField] private Transform[] beatingAnchors = System.Array.Empty<Transform>();
    [SerializeField] private Transform bossModel;
    [SerializeField] private GameObject bossPrefab;
    [SerializeField] private RuntimeAnimatorController bossIdle;
    [SerializeField] private RuntimeAnimatorController flailing;
    [SerializeField] private GameObject starsPrefab;
    [SerializeField] private AudioClip grabSound;
    [SerializeField] private AudioClip slapLoop;
    [SerializeField] private Transform captureHand;
    [SerializeField] private Transform[] captureFingers;

    private Transform visual;
    private Transform head;
    private AudioSource effectsAudio;
    private Vector3 boardCenter;
    private Vector3 peekDirection;
    private Vector3 peekUp;
    private Vector3 peekBase;
    private float peekElapsed;
    private float peekEndTime;
    private Transform activeAngle;
    private int activeAngleIndex;
    private Transform activeBeatingAnchor;
    private PaperTossPlayer watchedPlayer;
    private bool grabInProgress;
    private float nextPeekAllowedAt;
    private Material skin;
    private Material suit;
    private Material stickWood;
    private Material smokeMaterial;
    private Texture2D smokeTexture;

    private bool IsPeeking => activeAngle != null;
    internal bool CanStartPeek => !IsPeeking && !grabInProgress && Time.time >= nextPeekAllowedAt;
    internal Transform GuideModel => visual;
    internal Transform GetPeekMarker(int angleIndex) => angleIndex < peekAngles.Length ? peekAngles[angleIndex] : null;
    internal Vector3? NoticePosition
    {
        get
        {
            if (visual == null || !visual.gameObject.activeInHierarchy)
                return null;

            return head != null ? head.position + visual.up * 0.12f : visual.position + visual.up * 1.6f;
        }
    }

    internal void Initialize(Vector3 basket, AudioSource audioSource)
    {
        boardCenter = basket;
        effectsAudio = audioSource;
        visual = bossModel != null ? bossModel : FindSceneBoss();
        if (visual == null)
        {
            visual = Instantiate(bossPrefab, transform).transform;
            visual.name = "Peeking Boss";
        }
        Animator animator = visual.GetComponentInChildren<Animator>(true);
        head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (animator != null)
        {
            animator.runtimeAnimatorController = bossIdle;
            animator.applyRootMotion = false;
        }
        visual.gameObject.SetActive(false);
        if (captureHand != null)
            captureHand.gameObject.SetActive(false);

        HideMarkers(peekAngles);
        HideMarkers(beatingAnchors);
    }

    private static void HideMarkers(Transform[] markers)
    {
        foreach (Transform marker in markers)
        {
            if (marker != null && marker.TryGetComponent(out Renderer renderer))
                renderer.enabled = false;
        }
    }

    private Transform FindSceneBoss()
    {
        GameObject namedBoss = GameObject.Find("Boss");
        if (namedBoss != null && namedBoss.scene == gameObject.scene)
            return namedBoss.transform;

        // The Boss prefab can appear under its original Manager name.
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            if (root.name == "Boss" || root.name == "Manager")
                return root.transform;
        }
        return null;
    }

    internal void StartPeek(int angleIndex)
    {
        activeAngle = peekAngles[angleIndex];
        activeAngleIndex = angleIndex;
        peekEndTime = PeekSeconds;
        activeBeatingAnchor = angleIndex < beatingAnchors.Length ? beatingAnchors[angleIndex] : null;
        bool useMarkerRotation = angleIndex is 4 or 5;
        peekDirection = angleIndex switch
        {
            0 => Vector3.right,
            1 or 2 => Vector3.left,
            _ => useMarkerRotation ? activeAngle.up : Vector3.up
        };
        peekBase = activeAngle.position;
        // Side-peek markers anchor the feet. Rising-peek markers anchor the torso.
        if (angleIndex >= 3)
            peekBase.y -= 1.1f;
        Vector3 lookDirection = useMarkerRotation ? activeAngle.forward : boardCenter - activeAngle.position;
        peekUp = angleIndex == 4 ? activeAngle.up : Vector3.up;
        visual.rotation = angleIndex == 4
            ? activeAngle.rotation
            : Quaternion.LookRotation(LevelDirection(lookDirection));
        UpdatePeek(0f);
        visual.gameObject.SetActive(true);
    }

    internal void UpdatePeek(float elapsed)
    {
        if (!IsPeeking)
            return;

        peekElapsed = elapsed;
        if (elapsed >= peekEndTime)
        {
            EndPeek();
            return;
        }

        float reveal = Mathf.SmoothStep(0f, 1f, elapsed / PeekRevealSeconds);
        float retract = Mathf.SmoothStep(0f, 1f, (peekEndTime - elapsed) / 0.26f);
        float visibility = reveal * retract;
        visual.position = peekBase - peekDirection * (PeekTravel * (1f - visibility));
        if (watchedPlayer != null)
        {
            Vector3 lookDirection = Vector3.ProjectOnPlane(watchedPlayer.SeatPosition - visual.position, peekUp);
            if (lookDirection.sqrMagnitude > 0.001f)
            {
                Quaternion look = Quaternion.LookRotation(lookDirection, peekUp);
                visual.rotation = Quaternion.RotateTowards(visual.rotation, look, 900f * Time.deltaTime);
            }
        }
    }

    internal IEnumerator RetractGuidePeek()
    {
        if (!IsPeeking)
            yield break;

        // Run the same reveal motion backwards, including after a mid-peek skip.
        float revealedFor = Mathf.Min(peekElapsed, PeekRevealSeconds);
        for (float remaining = revealedFor; remaining > 0f; remaining -= Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            UpdatePeek(remaining);
            yield return null;
        }

        UpdatePeek(0f);
        EndPeek();
    }

    internal void EndPeek()
    {
        activeAngle = null;
        activeBeatingAnchor = null;
        watchedPlayer = null;
        if (visual != null)
            visual.gameObject.SetActive(false);
    }

    internal bool TryClaimGrab(PaperTossPlayer player, Action onGrabbed, out IEnumerator grab)
    {
        grab = null;
        if (!IsPeeking || peekElapsed < GrabGraceSeconds || watchedPlayer != null || grabInProgress)
            return false;

        grabInProgress = true;
        watchedPlayer = player;
        peekEndTime = Mathf.Min(peekEndTime, peekElapsed + PeekSecondsAfterGrab);
        Vector3 cover = activeAngle.position;
        Vector3 beatingPosition = activeBeatingAnchor != null ? activeBeatingAnchor.position : cover + Vector3.up * 0.88f;
        Vector3? stickOffset = (activeAngleIndex + 1) switch
        {
            3 => new Vector3(0.25f, 0f, -0.2f),
            4 or 7 => new Vector3(0f, -0.4f, 0f),
            _ => null
        };
        grab = Grab(player, cover, beatingPosition, stickOffset, onGrabbed);
        return true;
    }

    private IEnumerator Grab(PaperTossPlayer player, Vector3 cover, Vector3 beatingPosition, Vector3? stickOffset, Action onGrabbed)
    {
        Vector3 approach = LevelDirection(player.SeatPosition - cover);
        Vector3 coverHip = cover + Vector3.up * 0.24f - approach * 0.28f;
        Vector3 seatHip = player.SeatPosition;
        Quaternion gripRotation = Quaternion.LookRotation(approach);
        Transform[] fingers = captureFingers;
        Transform hand = captureHand != null ? captureHand : MakeHand(out fingers);
        Vector3 handOffset = Vector3.up * GrabHeight;
        Vector3 coverGrab = coverHip + handOffset;
        hand.SetPositionAndRotation(coverGrab, gripRotation);
        CurlFingers(fingers, 0f);
        hand.gameObject.SetActive(true);

        const float reachSeconds = 0.29f;
        for (float elapsed = 0f; elapsed < reachSeconds; elapsed += Time.deltaTime)
        {
            float t = elapsed / reachSeconds;
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(t * 2f, 1f));
            player.Pose(turn, 1f, Mathf.Clamp01(t * 2f));
            hand.position = Arc(coverGrab, player.HipPosition + handOffset, t, 1.05f);
            CurlFingers(fingers, Mathf.InverseLerp(0.64f, 1f, t));
            yield return null;
        }
        CurlFingers(fingers, 1f);

        Vector3 grabbedHip = player.HipPosition;
        player.Pose(0f, 0f, 0f);
        player.BeginCapture(flailing);
        onGrabbed();
        if (grabSound != null)
            effectsAudio.PlayOneShot(grabSound, 0.85f);
        const float retractSeconds = 0.49f;
        for (float elapsed = 0f; elapsed < retractSeconds; elapsed += Time.deltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / retractSeconds);
            Vector3 hip = Arc(grabbedHip, coverHip, t, 1.35f);
            player.MoveCaptured(hip, gripRotation * Quaternion.Euler(-22f * Mathf.Sin(t * Mathf.PI), 0f, 0f));
            hand.position = hip + handOffset;
            yield return null;
        }
        player.ShowModel(false);
        if (hand == captureHand)
            hand.gameObject.SetActive(false);
        else
            Destroy(hand.gameObject);

        yield return new WaitForSeconds(ScuffleDelaySeconds);
        GameObject effects = CreateScuffle(beatingPosition, out Transform stars, out ParticleSystem smoke);
        Quaternion swingFacing = Quaternion.identity;
        Transform stick = stickOffset.HasValue
            ? CreateScuffleStick(effects.transform, stickOffset.Value, out swingFacing)
            : null;
        for (float elapsed = 0f; elapsed < ScuffleSeconds; elapsed += Time.deltaTime)
        {
            float starTime = elapsed * StarMotionMultiplier;
            stars.localRotation = Quaternion.Euler(starTime * 105f, starTime * 255f, starTime * 80f);
            stars.localPosition = Vector3.up * (0.10f * Mathf.Sin(starTime * 11f));
            if (stick != null)
                stick.rotation = swingFacing * Quaternion.AngleAxis(StickAngle(elapsed), Vector3.forward);
            yield return null;
        }
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Destroy(effects);

        player.MoveCaptured(coverHip, gripRotation);
        player.ShowModel(true);
        const float returnSeconds = 0.68f;
        for (float elapsed = 0f; elapsed < returnSeconds; elapsed += Time.deltaTime)
        {
            float t = elapsed / returnSeconds;
            Vector3 hip = Arc(coverHip, seatHip, t, 1.6f);
            player.MoveCaptured(hip, gripRotation * Quaternion.Euler(-360f * t, 0f, 0f));
            yield return null;
        }
        player.ReturnToSeat();
        nextPeekAllowedAt = Time.time + CapturePeekCooldownSeconds;
        grabInProgress = false;
    }

    private Transform CreateScuffleStick(Transform effects, Vector3 offset, out Quaternion swingFacing)
    {
        if (stickWood == null)
            stickWood = CreateMaterial(new Color32(156, 96, 49, 255));

        Camera camera = Camera.main;
        swingFacing = camera != null
            ? Quaternion.LookRotation(LevelDirection(camera.transform.position - effects.position))
            : Quaternion.identity;
        Transform pivot = new GameObject("Wooden Stick").transform;
        pivot.SetParent(effects, false);
        pivot.position = effects.position + offset;
        MakePiece(pivot, stickWood, PrimitiveType.Capsule, "Wood", new Vector3(0f, 0.44f, 0f),
            new Vector3(0.13f, 0.48f, 0.13f), Quaternion.identity);
        return pivot;
    }

    private static float StickAngle(float elapsed)
    {
        float phase = Mathf.Repeat(elapsed, StickStrikeSeconds + StickHoldSeconds + StickResetSeconds);
        if (phase < StickStrikeSeconds)
        {
            float t = phase / StickStrikeSeconds;
            return Mathf.Lerp(StickTopAngle, StickBottomAngle, t * t);
        }

        return Mathf.SmoothStep(StickBottomAngle, StickTopAngle,
            (phase - StickStrikeSeconds - StickHoldSeconds) / StickResetSeconds);
    }

    private Transform MakeHand(out Transform[] fingers)
    {
        if (skin == null)
        {
            skin = CreateMaterial(new Color32(217, 161, 118, 255));
            suit = CreateMaterial(new Color32(49, 53, 65, 255));
        }

        Transform hand = new GameObject("Giant Boss Hand").transform;
        hand.SetParent(transform);
        MakePiece(hand, suit, PrimitiveType.Capsule, "Sleeve", new Vector3(-0.20f, 0f, -0.68f),
            new Vector3(0.32f, 0.58f, 0.32f), Quaternion.Euler(90f, 0f, 0f));
        MakePiece(hand, skin, PrimitiveType.Sphere, "Palm", new Vector3(-0.14f, 0.02f, -0.20f),
            new Vector3(0.66f, 0.67f, 0.26f), Quaternion.identity);

        fingers = new Transform[4];
        for (int i = 0; i < fingers.Length; i++)
        {
            Transform knuckle = new GameObject($"Finger {i + 1}").transform;
            knuckle.SetParent(hand, false);
            knuckle.localPosition = new Vector3(-0.31f, 0.26f - i * 0.15f, -0.12f);
            MakePiece(knuckle, skin, PrimitiveType.Capsule, "Finger", new Vector3(0.23f, 0f, 0f),
                new Vector3(0.14f, 0.29f - i * 0.025f, 0.14f), Quaternion.Euler(0f, 0f, 90f));
            fingers[i] = knuckle;
        }
        MakePiece(hand, skin, PrimitiveType.Capsule, "Thumb", new Vector3(0.14f, -0.15f, 0.18f),
            new Vector3(0.17f, 0.30f, 0.17f), Quaternion.Euler(10f, 0f, -42f));
        CurlFingers(fingers, 0f);
        return hand;
    }

    private static void CurlFingers(Transform[] fingers, float closed)
    {
        foreach (Transform finger in fingers)
            finger.localRotation = Quaternion.Euler(0f, Mathf.Lerp(32f, -40f, closed), 0f);
    }

    private static void MakePiece(Transform parent, Material material, PrimitiveType shape, string part,
        Vector3 position, Vector3 scale, Quaternion rotation)
    {
        GameObject piece = GameObject.CreatePrimitive(shape);
        piece.name = part;
        Collider collider = piece.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        piece.GetComponent<Renderer>().sharedMaterial = material;
        piece.transform.SetParent(parent, false);
        piece.transform.SetLocalPositionAndRotation(position, rotation);
        piece.transform.localScale = scale;
    }

    private GameObject CreateScuffle(Vector3 position, out Transform stars, out ParticleSystem smoke)
    {
        if (smokeMaterial == null)
            CreateSmokeMaterial();

        var effects = new GameObject("Behind Cover Scuffle");
        effects.transform.SetParent(transform);
        effects.transform.position = position;
        if (slapLoop != null)
        {
            AudioSource slapAudio = effects.AddComponent<AudioSource>();
            slapAudio.playOnAwake = false;
            slapAudio.clip = slapLoop;
            slapAudio.loop = true;
            slapAudio.volume = 0.45f;
            slapAudio.spatialBlend = 0.25f;
            slapAudio.Play();
        }
        stars = Instantiate(starsPrefab, effects.transform).transform;
        stars.localRotation = Quaternion.identity;
        stars.localPosition = Vector3.zero;
        stars.localScale = Vector3.one * 2.2f;

        var smokeObject = new GameObject("Scuffle Smoke");
        smokeObject.transform.SetParent(effects.transform, false);
        smoke = smokeObject.AddComponent<ParticleSystem>();
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = smoke.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.48f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.38f * SmokeSizeMultiplier, 0.75f * SmokeSizeMultiplier);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.74f, 0.75f, 0.77f),
            new Color(0.94f, 0.93f, 0.90f));
        main.gravityModifier = -0.05f;
        ParticleSystem.ShapeModule shape = smoke.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.23f * SmokeSizeMultiplier;
        ParticleSystem.VelocityOverLifetimeModule drift = smoke.velocityOverLifetime;
        drift.enabled = true;
        drift.space = ParticleSystemSimulationSpace.World;
        drift.y = 0.15f;
        ParticleSystem.EmissionModule emission = smoke.emission;
        emission.rateOverTime = 24f;
        ParticleSystem.ColorOverLifetimeModule color = smoke.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.82f, 0f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(fade);
        smokeObject.GetComponent<ParticleSystemRenderer>().sharedMaterial = smokeMaterial;
        smoke.Play();
        return effects;
    }

    private void CreateSmokeMaterial()
    {
        Shader shader = Shader.Find("Sprites/Default");
        smokeMaterial = new Material(shader);
        smokeTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[32 * 32];
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            float radius = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
            float opacity = 1f - Mathf.SmoothStep(0f, 1f, radius);
            pixels[y * 32 + x] = new Color(1f, 1f, 1f, opacity);
        }
        smokeTexture.SetPixels32(pixels);
        smokeTexture.Apply();
        smokeMaterial.mainTexture = smokeTexture;
    }

    private static Material CreateMaterial(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", color);
        return material;
    }

    private static Vector3 Arc(Vector3 from, Vector3 to, float t, float height) =>
        Vector3.Lerp(from, to, t) + Vector3.up * (4f * height * t * (1f - t));

    private static Vector3 LevelDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
    }

    private void OnDestroy()
    {
        Destroy(skin);
        Destroy(suit);
        Destroy(stickWood);
        Destroy(smokeMaterial);
        Destroy(smokeTexture);
    }
}
