using System;
using UnityEngine;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public sealed class StreakSpotlights : MonoBehaviour
{
    [Serializable]
    private struct LightPair
    {
        public Light front;
        public Light back;
    }

    internal readonly struct Target
    {
        private readonly Transform dancer;
        private readonly float height;

        internal Target(Transform dancer, float height)
        {
            this.dancer = dancer;
            this.height = height;
        }

        internal Vector3 Position => dancer.position + Vector3.up * height;
    }

    private sealed class Fixture
    {
        internal readonly Light light;
        internal readonly Transform head;
        internal readonly Quaternion lightToHead;
        internal readonly float normalIntensity;
        internal readonly float phase;
        internal int player = -1;
        internal bool boosted;
        internal Quaternion aim;
        internal Quaternion startAim;
        internal float startIntensity;
        internal float progress;
        internal MeshRenderer beam;
        internal float beamVisibility;
        internal float appliedBeamStrength;
        internal Color appliedBeamColor;
        internal float beamRange;
        internal float startBeamRange;

        internal Fixture(Light light, float phase)
        {
            this.light = light;
            this.phase = phase;
            head = light.transform.parent;
            lightToHead = Quaternion.Inverse(light.transform.localRotation);
            normalIntensity = light.intensity;
        }
    }

    [SerializeField, Tooltip("One front and back spotlight per column, from left to right.")]
    private LightPair[] pairs = Array.Empty<LightPair>();
    [SerializeField, Range(0f, 10f)] private float sweepAngle = 3f;
    [SerializeField, Min(0.1f)] private float sweepSeconds = 6.4f;
    [SerializeField, Min(0.01f)] private float swivelSeconds = 1.25f;
    [SerializeField, Min(0f)] private float intensityBoost = 2f;
    [SerializeField] private Shader beamShader;
    [SerializeField, Min(0f), Tooltip("Visibility of the cone in the air. Separate from the light on players and the floor.")]
    private float beamStrength = 1f;
    [SerializeField, Range(1f, 45f), Tooltip("Width of the visible cone in degrees.")]
    private float beamAngle = 18f;

    private Fixture[] fixtures;
    private SpotlightBeams beams;
    private Target[] targets = Array.Empty<Target>();
    private int streakMask;
    private float cycle;

    private void Awake()
    {
        if (beamShader != null) beams = new SpotlightBeams(beamShader);
        fixtures = new Fixture[pairs.Length * 2];
        for (int i = 0; i < pairs.Length; i++)
        {
            fixtures[i * 2] = CreateFixture(pairs[i].front, 0.07f + (float)i / pairs.Length);
            fixtures[i * 2 + 1] = CreateFixture(pairs[i].back, 0.19f + (float)i / pairs.Length);
        }
    }

    private Fixture CreateFixture(Light light, float phase)
    {
        if (light == null) return null;
        var fixture = new Fixture(light, phase);
        if (beams != null)
        {
            fixture.beam = beams.Add(light, beamAngle);
            fixture.beam.enabled = false;
            fixture.beamRange = light.range;
        }
        return fixture;
    }

    internal void SetLineup(Target[] lineup)
    {
        targets = lineup;
        streakMask = 0;
        AssignFixtures(instant: true);
    }

    internal void SetStreaks(int mask)
    {
        if (mask == streakMask) return;
        streakMask = mask;
        AssignFixtures(instant: false);
    }

    private void AssignFixtures(bool instant)
    {
        if (targets.Length == 0) return;
        var streaking = new int[targets.Length];
        int streakCount = 0;
        for (int player = 0; player < targets.Length; player++)
            if ((streakMask & (1 << player)) != 0)
                streaking[streakCount++] = player;

        // One or two streaks borrow the whole rig. With three or four, each column keeps its normal assignment.
        bool shareRig = streakCount == 1 || streakCount == 2;
        int groupSize = shareRig ? streakCount : targets.Length;
        for (int column = 0; column < pairs.Length; column++)
        {
            int groupIndex = ((2 * column + 1) * groupSize) / (2 * pairs.Length);
            int player = shareRig ? streaking[groupIndex] : groupIndex;
            bool boosted = (streakMask & (1 << player)) != 0;
            Assign(fixtures[column * 2], player, boosted, instant);
            Assign(fixtures[column * 2 + 1], player, boosted, instant);
        }
    }

    private void Assign(Fixture fixture, int player, bool boosted, bool instant)
    {
        if (fixture == null || (!instant && fixture.player == player && fixture.boosted == boosted)) return;
        fixture.startAim = fixture.aim;
        fixture.startIntensity = fixture.light.intensity;
        fixture.startBeamRange = fixture.beamRange;
        fixture.player = player;
        fixture.boosted = boosted;
        fixture.progress = instant ? 1f : 0f;
        if (instant)
        {
            fixture.startAim = AimAt(fixture);
            ApplyPose(fixture);
        }
    }

    private Quaternion AimAt(Fixture fixture)
    {
        Vector3 direction = targets[fixture.player].Position - fixture.head.position;
        return Quaternion.LookRotation(direction, transform.up) * fixture.lightToHead;
    }

    private void LateUpdate() => Advance(Time.deltaTime);

    private void Advance(float deltaTime)
    {
        if (targets.Length == 0 || deltaTime <= 0f) return;
        cycle = Mathf.Repeat(cycle + deltaTime / sweepSeconds, 1f);
        foreach (Fixture fixture in fixtures)
        {
            if (fixture == null) continue;
            fixture.progress = Mathf.MoveTowards(fixture.progress, 1f, deltaTime / swivelSeconds);
            ApplyPose(fixture);
            if (fixture.beam == null) continue;
            // Bring up the beam before the turn finishes so the sweep can be seen across the room.
            fixture.beamVisibility = Mathf.MoveTowards(fixture.beamVisibility, fixture.boosted ? 1f : 0f, deltaTime / 0.2f);
            float strength = beamStrength * fixture.beamVisibility;
            Color color = strength > 0f ? fixture.light.color : fixture.appliedBeamColor;
            if (strength != fixture.appliedBeamStrength || color != fixture.appliedBeamColor)
            {
                beams.SetAppearance(fixture.beam, color, strength);
                fixture.appliedBeamStrength = strength;
                fixture.appliedBeamColor = color;
            }
        }
    }

    private void ApplyPose(Fixture fixture)
    {
        float blend = Mathf.SmoothStep(0f, 1f, fixture.progress);
        fixture.aim = Quaternion.Slerp(fixture.startAim, AimAt(fixture), blend);
        float yaw = sweepAngle * Mathf.Sin((cycle + fixture.phase) * Mathf.PI * 2f);
        fixture.head.rotation = Quaternion.AngleAxis(yaw, transform.up) * fixture.aim;
        float targetIntensity = fixture.normalIntensity + (fixture.boosted ? intensityBoost : 0f);
        float intensity = Mathf.Lerp(fixture.startIntensity, targetIntensity, blend);
        if (fixture.light.intensity != intensity) fixture.light.intensity = intensity;
        if (fixture.beam != null)
        {
            // Let the visible cone taper out around the dancer while the spotlight still illuminates the floor.
            float targetRange = Vector3.Distance(fixture.light.transform.position, targets[fixture.player].Position);
            fixture.beamRange = Mathf.Lerp(fixture.startBeamRange, Mathf.Min(fixture.light.range, targetRange + 0.4f), blend);
            SpotlightBeams.SetCone(fixture.beam, beamAngle, fixture.beamRange);
        }
    }

    private void OnDestroy() => beams?.Dispose();
}
