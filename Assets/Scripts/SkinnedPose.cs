using System.Collections.Generic;
using UnityEngine;

internal static class SkinnedPose
{
    internal static float LowestPoint(SkinnedMeshRenderer[] skins, Mesh mesh, List<Vector3> vertices)
    {
        float lowest = float.PositiveInfinity;
        foreach (SkinnedMeshRenderer skin in skins)
        {
            if (!skin.enabled || !skin.gameObject.activeInHierarchy || skin.sharedMesh == null) continue;
            skin.BakeMesh(mesh);
            mesh.GetVertices(vertices);
            Matrix4x4 toWorld = skin.transform.localToWorldMatrix;
            foreach (Vector3 vertex in vertices)
                lowest = Mathf.Min(lowest, toWorld.MultiplyPoint3x4(vertex).y);
        }
        return lowest;
    }
}
