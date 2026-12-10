using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class CapturedPlayerOutline
{
    private readonly List<(SkinnedMeshRenderer source, SkinnedMeshRenderer outline)> renderers =
        new List<(SkinnedMeshRenderer, SkinnedMeshRenderer)>();
    private readonly Color? outlineColor;
    private Component player;
    private Material material;

    internal CapturedPlayerOutline(Color? outlineColor = null)
    {
        this.outlineColor = outlineColor;
    }

    internal void Show(Component captive)
    {
        if (player != captive || (captive == null && renderers.Count != 0))
        {
            ClearRenderers();
            player = captive;
            if (captive != null)
                CreateRenderers(captive);
        }

        foreach (var (source, outline) in renderers)
        {
            if (outline == null || source == null)
                continue;
            outline.enabled = source.enabled;
            for (int i = 0; i < source.sharedMesh.blendShapeCount; i++)
                outline.SetBlendShapeWeight(i, source.GetBlendShapeWeight(i));
        }
    }

    internal void SetAppearance(Color color, float widthPixels)
    {
        if (material == null)
            return;

        material.SetColor("_OutlineColor", color);
        material.SetFloat("_WidthPixels", widthPixels);
    }

    private void CreateRenderers(Component captive)
    {
        if (material == null)
        {
            Shader shader = Resources.Load<Shader>("CapturedPlayerOutline");
            if (shader == null)
                return;
            material = new Material(shader);
            if (outlineColor.HasValue)
                material.SetColor("_OutlineColor", outlineColor.Value);
        }

        foreach (SkinnedMeshRenderer source in captive.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Mesh mesh = source.sharedMesh;
            if (mesh == null)
                continue;

            var child = new GameObject("Capture Outline");
            child.layer = source.gameObject.layer;
            child.transform.SetParent(source.transform, false);
            var outline = child.AddComponent<SkinnedMeshRenderer>();
            outline.sharedMesh = mesh;
            outline.bones = source.bones;
            outline.rootBone = source.rootBone;
            outline.localBounds = source.localBounds;
            outline.quality = source.quality;
            outline.shadowCastingMode = ShadowCastingMode.Off;
            outline.receiveShadows = false;

            var materials = new Material[mesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = material;
            outline.sharedMaterials = materials;
            renderers.Add((source, outline));
        }
    }

    private void ClearRenderers()
    {
        foreach (var (_, outline) in renderers)
        {
            if (outline == null)
                continue;
            outline.enabled = false;
            Object.Destroy(outline.gameObject);
        }
        renderers.Clear();
    }

    internal void Dispose()
    {
        ClearRenderers();
        if (material != null)
            Object.Destroy(material);
    }
}
