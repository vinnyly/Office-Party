using UnityEngine;

[DisallowMultipleComponent]
public sealed class BackSpotlightSweep : MonoBehaviour
{
    [SerializeField] private Shader beamShader;
    [SerializeField, Range(0f, 75f)] private float sweepAngle = 28f;
    [SerializeField, Min(0.1f)] private float cycleSeconds = 6.4f;
    [SerializeField, Min(0f)] private float beamStrength = 0.7f;

    private struct Fixture
    {
        public Transform head;
        public Quaternion restRotation;
        public Vector3 yawAxis;
        public Transform lens;
        public Vector3 lensPosition;
        public Quaternion lensRotation;
        public float phase;
    }

    private Fixture[] fixtures;
    private SpotlightBeams beams;
    private float elapsed;

    private void Awake()
    {
        Light[] lights = GetComponentsInChildren<Light>();
        fixtures = new Fixture[lights.Length];
        if (beamShader != null) beams = new SpotlightBeams(beamShader);
        for (int i = 0; i < lights.Length; i++)
        {
            Light light = lights[i];
            Transform head = light.transform.parent;
            Transform lens = head.parent.Find("Lense");
            fixtures[i] = new Fixture
            {
                head = head,
                restRotation = head.localRotation,
                yawAxis = head.parent.InverseTransformDirection(transform.up),
                lens = lens,
                lensPosition = lens != null ? head.InverseTransformPoint(lens.position) : Vector3.zero,
                lensRotation = lens != null ? Quaternion.Inverse(head.rotation) * lens.rotation : Quaternion.identity,
                phase = 0.07f + (float)i / lights.Length
            };
            if (beams != null)
            {
                MeshRenderer beam = beams.Add(light, light.spotAngle);
                beams.SetAppearance(beam, Color.Lerp(light.color, Color.white, 0.25f), beamStrength);
            }
        }
        ApplyPose(0f);
    }

    private void Update()
    {
        elapsed = Mathf.Repeat(elapsed + Time.deltaTime, cycleSeconds);
        ApplyPose(elapsed / cycleSeconds);
    }

    private void ApplyPose(float cycle)
    {
        foreach (Fixture fixture in fixtures)
        {
            float yaw = sweepAngle * Mathf.Sin((cycle + fixture.phase) * Mathf.PI * 2f);
            fixture.head.localRotation = Quaternion.AngleAxis(yaw, fixture.yawAxis) * fixture.restRotation;
            if (fixture.lens != null)
                fixture.lens.SetPositionAndRotation(
                    fixture.head.TransformPoint(fixture.lensPosition), fixture.head.rotation * fixture.lensRotation);
        }
    }

    private void OnDestroy() => beams?.Dispose();
}
