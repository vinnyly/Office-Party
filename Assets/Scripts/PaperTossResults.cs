using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Playables;
using UnityEngine.UI;

internal sealed class PaperTossResults : OfficeMenuUI
{
    internal readonly struct Entry
    {
        internal readonly GameObject character;
        internal readonly int playerNumber;
        internal readonly int score;
        internal Entry(GameObject character, int playerNumber, int score)
        {
            this.character = character;
            this.playerNumber = playerNumber;
            this.score = score;
        }
    }

    private static readonly Vector3 StageOrigin = new Vector3(1000f, 0f, 0f);
    private const float PodiumSpacing = 2.5f;
    private readonly List<(RectTransform label, Vector3 point)> scores =
        new List<(RectTransform, Vector3)>();
    private RectTransform hud;
    private Camera resultsCamera;
    private PlayableGraph animations;
    private Button[] buttons;
    private float stageWidth;

    internal void Show(RectTransform canvas, Entry[] entries, UnityAction next, UnityAction select, UnityAction menu,
        string nextLabel = "Next Game", (GameObject character, AnimationClip clip, double time) floorDancer = default)
    {
        hud = canvas;
        var assets = Resources.Load<PaperTossResultsAssets>("Paper Toss Results");
        if (assets == null || assets.breakdance == null || assets.sad == null ||
            assets.cheer == null || assets.music == null)
            Debug.LogError("Paper Toss Results needs its two animations and audio clips.", this);

        int highestScore = int.MinValue;
        foreach (Entry entry in entries)
            highestScore = Mathf.Max(highestScore, entry.score);

        stageWidth = Mathf.Max(6f, entries.Length * PodiumSpacing + 0.7f);
        float floorDancerX = (entries.Length + 1) * PodiumSpacing * 0.5f;
        if (floorDancer.character != null)
            stageWidth = Mathf.Max(stageWidth, 2f * (floorDancerX + 1.5f));
        CreateCamera();
        CreateFaceLight();
        CreateBox("Stage Floor", StageOrigin - Vector3.up * 0.16f, new Vector3(35f, 0.3f, 22f),
            new Color32(99, 159, 194, 255));

        animations = PlayableGraph.Create("Paper Toss Results");
        for (int i = 0; i < entries.Length; i++)
        {
            Entry entry = entries[i];
            bool winner = entry.score == highestScore;
            float height = winner ? 0.82f : 0.42f;
            Vector3 spot = StageOrigin + Vector3.right * ((i - (entries.Length - 1) * 0.5f) * PodiumSpacing);
            Color color = PlayerColors[entry.playerNumber - 1];
            string name = $"Player {entry.playerNumber}";
            CreateBox($"{name} Podium", spot + Vector3.up * (height * 0.5f),
                new Vector3(2.15f, height, 1.85f), Color.Lerp(color, Color.white, 0.45f));

            Vector3 podiumTop = spot + Vector3.up * height;
            GameObject model = Instantiate(entry.character, podiumTop, Quaternion.Euler(0f, 180f, 0f), transform);
            model.name = $"Results {name}";
            PlayAnimation(model, winner ? assets?.breakdance : assets?.sad);
            if (winner)
                AddConfetti(podiumTop + Vector3.up * 2.25f);

            if (entry.score != 0)
            {
                TMP_Text score = CreateText($"Results {name} Score", hud,
                    Vector2.zero, new Vector2(164f, 58f), 46f);
                score.text = entry.score.ToString();
                score.color = color;
                scores.Add((score.rectTransform, podiumTop + Vector3.up * 1.95f));
            }
        }
        if (floorDancer.character != null)
        {
            Vector3 spot = StageOrigin + new Vector3(floorDancerX, floorDancer.character.transform.position.y, 0f);
            GameObject model = Instantiate(floorDancer.character, spot, Quaternion.Euler(0f, 180f, 0f), transform);
            model.name = "Results Boss";
            PlayAnimation(model, floorDancer.clip != null ? floorDancer.clip : assets?.breakdance, floorDancer.time);
        }
        animations.Play();

        if (assets != null)
        {
            AudioSource audio = gameObject.AddComponent<AudioSource>();
            audio.loop = true;
            audio.clip = assets.music;
            audio.volume = 0.60f;
            if (audio.clip != null)
                audio.Play();
            if (assets.cheer != null)
                audio.PlayOneShot(assets.cheer, 0.95f);
        }

        BuildButtons(next, select, menu, nextLabel);
        PositionScores();
    }

    private void CreateCamera()
    {
        var cameraObject = new GameObject("Results Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.transform.SetParent(transform, false);
        cameraObject.transform.position = StageOrigin + new Vector3(0f, 3.4f, -12f);
        cameraObject.transform.LookAt(StageOrigin + Vector3.up * 1.35f);
        resultsCamera = cameraObject.GetComponent<Camera>();
        resultsCamera.orthographic = true;
        resultsCamera.clearFlags = CameraClearFlags.SolidColor;
        resultsCamera.backgroundColor = new Color32(172, 221, 245, 255);
        resultsCamera.farClipPlane = 32f;
    }

    private void CreateFaceLight()
    {
        var lightObject = new GameObject("Results Face Light", typeof(Light));
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.position = StageOrigin + new Vector3(0f, 3.2f, -7f);
        lightObject.transform.LookAt(StageOrigin + Vector3.up * 1.8f);

        Light light = lightObject.GetComponent<Light>();
        light.type = LightType.Spot;
        light.spotAngle = 110f;
        light.innerSpotAngle = 95f;
        light.range = 18f;
        light.intensity = 32f;
    }

    private void CreateBox(string label, Vector3 position, Vector3 size, Color color)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = label;
        box.transform.SetParent(transform, false);
        box.transform.position = position;
        box.transform.localScale = size;
        box.GetComponent<Collider>().enabled = false;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", 0.28f);
        generatedAssets.Add(material);
        box.GetComponent<Renderer>().sharedMaterial = material;
    }

    private void PlayAnimation(GameObject model, AnimationClip clip, double startingTime = 0.0)
    {
        Animator animator = model.GetComponentInChildren<Animator>(true);
        if (animator == null)
            return;
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;
        if (clip == null)
            return;

        var output = AnimationPlayableOutput.Create(animations, model.name, animator);
        var playable = AnimationClipPlayable.Create(animations, clip);
        playable.SetTime(startingTime);
        output.SetSourcePlayable(playable);
    }

    private void AddConfetti(Vector3 position)
    {
        var confetti = new GameObject("Winner Confetti");
        confetti.transform.SetParent(transform, false);
        confetti.transform.position = position;
        ParticleSystem particles = confetti.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.maxParticles = 180;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.1f);
        main.startSpeed = 0.2f;
        main.startSize3D = true;
        main.startSizeX = 0.10f;
        main.startSizeY = 0.055f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0.24f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var colors = new Gradient { mode = GradientMode.Fixed };
        colors.SetKeys(new[]
        {
            new GradientColorKey(new Color32(255, 65, 157, 255), 0f),
            new GradientColorKey(new Color32(31, 245, 200, 255), 0.32f),
            new GradientColorKey(new Color32(255, 208, 51, 255), 0.65f),
            new GradientColorKey(new Color32(142, 63, 244, 255), 0.98f)
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        main.startColor = new ParticleSystem.MinMaxGradient(colors) { mode = ParticleSystemGradientMode.RandomColor };
        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2.05f, 0.12f, 0.85f);
        var emission = particles.emission;
        emission.rateOverTime = 30;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)25) });
        var spin = particles.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-2.5f, 2.5f);
        var material = new Material(Shader.Find("Sprites/Default"));
        generatedAssets.Add(material);
        confetti.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
        particles.Play();
    }

    private void BuildButtons(UnityAction next, UnityAction select, UnityAction menu, string nextLabel)
    {
        RectTransform row = CreateRect("Results Navigation", hud, new Vector2(0f, 44f), Vector2.zero);
        row.anchorMin = row.anchorMax = new Vector2(0.5f, 0f);
        roundedSquareSprite = CreateRoundedRectSprite(64, 16f);
        buttons = new[]
        {
            CreateButton(nextLabel, row, 0f, 194f, 48f, next, out _),
            CreateButton("Player Select", row, 0f, 194f, 48f, select, out TMP_Text selectLabel),
            CreateButton("Main Menu", row, 0f, 194f, 48f, menu, out TMP_Text menuLabel)
        };
        OfficeUITheme.StyleWhiteResultButton(buttons[1], selectLabel);
        OfficeUITheme.StyleWhiteResultButton(buttons[2], menuLabel);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            ((RectTransform)button.transform).anchoredPosition = new Vector2((i - 1) * 210f, 0f);
            button.interactable = false;
            button.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = i > 0 ? buttons[i - 1] : null,
                selectOnRight = i + 1 < buttons.Length ? buttons[i + 1] : null
            };
        }
    }

    internal void EnableNavigation()
    {
        foreach (Button button in buttons)
            button.interactable = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        EventSystem.current?.SetSelectedGameObject(buttons[0].gameObject);
    }

    private void LateUpdate() => PositionScores();

    private void PositionScores()
    {
        if (resultsCamera == null)
            return;
        resultsCamera.orthographicSize = Mathf.Max(2.75f, stageWidth / (2f * resultsCamera.aspect));
        foreach (var (label, point) in scores)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, resultsCamera.WorldToScreenPoint(point),
                null, out Vector2 position);
            label.anchoredPosition = position;
        }
    }

    protected override void OnDestroy()
    {
        if (animations.IsValid())
            animations.Destroy();
        base.OnDestroy();
    }
}
