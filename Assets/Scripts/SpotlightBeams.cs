using UnityEngine;
using UnityEngine.Rendering;

internal sealed class SpotlightBeams : System.IDisposable
{
    private static readonly int BeamColor = Shader.PropertyToID("_BeamColor");
    private static readonly int BeamStrength = Shader.PropertyToID("_BeamStrength");

    private readonly Mesh bounds;
    private readonly Material material;
    private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

    internal SpotlightBeams(Shader shader)
    {
        material = new Material(shader);
        bounds = new Mesh { name = "Spotlight Beam Bounds" };
        // Enclose the shader's round cone tightly so pixels outside the beam skip the depth and lighting work.
        const int sides = 16;
        float radius = 1f / Mathf.Cos(Mathf.PI / sides);
        var vertices = new Vector3[sides + 2];
        var triangles = new int[sides * 6];
        vertices[1] = Vector3.forward;
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            int current = i + 2;
            int next = (i + 1) % sides + 2;
            vertices[current] = new Vector3(radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), 1f);
            int index = i * 6;
            triangles[index] = 0;
            triangles[index + 1] = next;
            triangles[index + 2] = current;
            triangles[index + 3] = 1;
            triangles[index + 4] = current;
            triangles[index + 5] = next;
        }
        bounds.vertices = vertices;
        bounds.triangles = triangles;
    }

    internal MeshRenderer Add(Light light, float angle)
    {
        var beam = new GameObject("Spotlight Beam", typeof(MeshFilter), typeof(MeshRenderer));
        beam.layer = light.gameObject.layer;
        beam.transform.SetParent(light.transform, false);
        beam.GetComponent<MeshFilter>().sharedMesh = bounds;
        MeshRenderer renderer = beam.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        SetCone(renderer, angle, light.range);
        return renderer;
    }

    internal static void SetCone(MeshRenderer beam, float angle, float range)
    {
        float radius = range * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad);
        Vector3 scale = new Vector3(radius, radius, range);
        Transform beamTransform = beam.transform;
        if (beamTransform.localScale != scale) beamTransform.localScale = scale;
    }

    internal void SetAppearance(MeshRenderer beam, Color color, float strength)
    {
        beam.enabled = strength > 0f;
        if (!beam.enabled) return;
        properties.SetColor(BeamColor, color);
        properties.SetFloat(BeamStrength, strength);
        beam.SetPropertyBlock(properties);
    }

    public void Dispose()
    {
        Object.Destroy(material);
        Object.Destroy(bounds);
    }
}
