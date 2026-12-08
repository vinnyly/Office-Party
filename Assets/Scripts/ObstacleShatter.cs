using UnityEngine;

internal sealed class ObstacleShatter : MonoBehaviour
{
    private struct Fragment
    {
        internal Transform transform;
        internal MeshRenderer renderer;
        internal Vector3 origin;
        internal Vector3 velocity;
        internal Vector3 spin;
        internal Quaternion rotation;
        internal Vector3 scale;
    }

    private const float Duration = 0.85f;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private readonly Fragment[] pieces = new Fragment[12];
    private MaterialPropertyBlock colors;
    private float elapsed;

    internal void Initialize(Mesh cube, Material material)
    {
        colors = new MaterialPropertyBlock();
        for (int i = 0; i < pieces.Length; i++)
        {
            var piece = new GameObject("Obstacle Fragment", typeof(MeshFilter), typeof(MeshRenderer));
            piece.transform.SetParent(transform, false);
            piece.GetComponent<MeshFilter>().sharedMesh = cube;
            MeshRenderer renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            pieces[i].transform = piece.transform;
            pieces[i].renderer = renderer;
        }
    }

    internal void Play(Vector3 position, Bounds bounds, Color color, Vector3 push)
    {
        transform.position = position;
        elapsed = 0f;
        for (int i = 0; i < pieces.Length; i++)
        {
            ref Fragment piece = ref pieces[i];
            colors.SetColor(BaseColor, Color.Lerp(color * 0.65f, color, Random.value));
            piece.renderer.SetPropertyBlock(colors);
            Vector3 scatter = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
            piece.origin = bounds.center + Vector3.Scale(scatter, bounds.size) * 0.36f;
            piece.velocity = scatter * 1.3f + push * 0.75f + Vector3.up * Random.Range(1.25f, 2.7f);
            piece.spin = Random.insideUnitSphere * 800f;
            piece.rotation = Random.rotationUniform;
            piece.scale = bounds.size * Random.Range(0.18f, 0.34f) + Vector3.one * 0.012f;
        }
        Animate();
        gameObject.SetActive(true);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= Duration)
            gameObject.SetActive(false);
        else
            Animate();
    }

    private void Animate()
    {
        float shrink = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - 0.4f) / (Duration - 0.4f));
        float drop = 4.9f * elapsed * elapsed;
        foreach (Fragment piece in pieces)
        {
            Vector3 position = piece.origin + piece.velocity * elapsed;
            position.y = Mathf.Max(position.y - drop, piece.scale.y * 0.5f);
            piece.transform.SetLocalPositionAndRotation(position, piece.rotation * Quaternion.Euler(piece.spin * elapsed));
            piece.transform.localScale = piece.scale * shrink;
        }
    }
}
