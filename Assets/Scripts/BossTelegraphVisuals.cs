using UnityEngine;

/// <summary>
/// Procedurally builds and updates world-space 3D telegraphs and recovery rings
/// so all boss attacks have clear visual warnings without requiring extra prefabs.
/// </summary>
public class BossTelegraphVisuals : MonoBehaviour
{
    private const float FloorOffset = 0.04f;
    private const int CircleSegments = 40;

    private Material lineMat;
    private Material circleFillMat;
    private Material circleOutlineMat;
    private Material coneMat;
    private Material recoveryMat;

    private GameObject laneObj;
    private Material laneMat;

    private GameObject circleOutlineObj;
    private GameObject circleFillObj;

    private GameObject coneObj;
    private Mesh coneMesh;

    private GameObject recoveryObj;

    private void Awake()
    {
        lineMat = CreateTelegraphMaterial(new Color(1f, 0.2f, 0.15f, 0.75f));
        laneMat = CreateTelegraphMaterial(new Color(1f, 0.15f, 0.15f, 0.45f));
        circleOutlineMat = CreateTelegraphMaterial(new Color(1f, 0.1f, 0.1f, 0.85f));
        circleFillMat = CreateTelegraphMaterial(new Color(1f, 0.2f, 0.15f, 0.35f));
        coneMat = CreateTelegraphMaterial(new Color(1f, 0.65f, 0.05f, 0.42f));
        recoveryMat = CreateTelegraphMaterial(new Color(0.2f, 0.95f, 0.45f, 0.75f));

        BuildLaneVisual();
        BuildCircleVisuals();
        BuildConeVisual();
        BuildRecoveryVisual();
        HideAll();
    }

    private Material CreateTelegraphMaterial(Color color)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");

        Material mat = new Material(shader);
        SetMaterialColor(mat, color);
        return mat;
    }

    private void SetMaterialColor(Material mat, Color color)
    {
        if (mat == null) return;
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
    }

    private void BuildLaneVisual()
    {
        laneObj = GameObject.CreatePrimitive(PrimitiveType.Quad);
        laneObj.name = "BossTelegraph_Lane";
        Destroy(laneObj.GetComponent<Collider>());
        laneObj.GetComponent<Renderer>().sharedMaterial = laneMat;
        laneObj.SetActive(false);
    }

    private void BuildCircleVisuals()
    {
        circleOutlineObj = new GameObject("BossTelegraph_CircleOutline");
        LineRenderer lr = circleOutlineObj.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.positionCount = CircleSegments;
        lr.startWidth = 0.12f;
        lr.endWidth = 0.12f;
        lr.sharedMaterial = circleOutlineMat;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        for (int i = 0; i < CircleSegments; i++)
        {
            float angle = (i / (float)CircleSegments) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
        }
        circleOutlineObj.SetActive(false);

        circleFillObj = new GameObject("BossTelegraph_CircleFill");
        MeshFilter mf = circleFillObj.AddComponent<MeshFilter>();
        MeshRenderer mr = circleFillObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = circleFillMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mf.sharedMesh = CreateDiscMesh(CircleSegments);
        circleFillObj.SetActive(false);
    }

    private void BuildConeVisual()
    {
        coneObj = new GameObject("BossTelegraph_Cone");
        MeshFilter mf = coneObj.AddComponent<MeshFilter>();
        MeshRenderer mr = coneObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = coneMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        coneMesh = new Mesh();
        mf.sharedMesh = coneMesh;
        coneObj.SetActive(false);
    }

    private void BuildRecoveryVisual()
    {
        recoveryObj = new GameObject("BossTelegraph_RecoveryRing");
        LineRenderer lr = recoveryObj.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.positionCount = CircleSegments;
        lr.startWidth = 0.15f;
        lr.endWidth = 0.15f;
        lr.sharedMaterial = recoveryMat;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        for (int i = 0; i < CircleSegments; i++)
        {
            float angle = (i / (float)CircleSegments) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * 1.25f, 0f, Mathf.Sin(angle) * 1.25f));
        }
        recoveryObj.SetActive(false);
    }

    private Mesh CreateDiscMesh(int segments)
    {
        Mesh mesh = new Mesh();
        Vector3[] verts = new Vector3[segments + 1];
        int[] tris = new int[segments * 3];
        verts[0] = Vector3.zero;
        for (int i = 0; i < segments; i++)
        {
            float angle = (i / (float)segments) * Mathf.PI * 2f;
            verts[i + 1] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            int next = (i + 1) % segments;
            tris[i * 3] = 0;
            tris[i * 3 + 1] = next + 1;
            tris[i * 3 + 2] = i + 1;
        }
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        return mesh;
    }

    public void ShowLane(Vector3 startPos, Vector3 flatDir, float length, float width, Color color)
    {
        if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
        flatDir.y = 0f;
        flatDir.Normalize();

        SetMaterialColor(laneMat, color);
        laneObj.SetActive(true);
        laneObj.transform.position = new Vector3(startPos.x, startPos.y + FloorOffset, startPos.z) + flatDir * (length * 0.5f);
        laneObj.transform.rotation = Quaternion.LookRotation(flatDir) * Quaternion.Euler(90f, 0f, 0f);
        laneObj.transform.localScale = new Vector3(width, length, 1f);
    }

    public void ShowExpandingCircle(Vector3 center, float maxRadius, float progress01)
    {
        Vector3 floorPos = new Vector3(center.x, center.y + FloorOffset, center.z);
        circleOutlineObj.SetActive(true);
        circleOutlineObj.transform.position = floorPos;
        circleOutlineObj.transform.localScale = Vector3.one * maxRadius;

        circleFillObj.SetActive(true);
        circleFillObj.transform.position = new Vector3(center.x, center.y + FloorOffset + 0.01f, center.z);
        float fillRadius = Mathf.Lerp(0.2f, maxRadius, Mathf.Clamp01(progress01));
        circleFillObj.transform.localScale = Vector3.one * fillRadius;
    }

    public void ShowCone(Vector3 origin, Vector3 flatForward, float range, float angleDeg, Color color)
    {
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        flatForward.y = 0f;
        flatForward.Normalize();

        SetMaterialColor(coneMat, color);
        coneObj.SetActive(true);
        coneObj.transform.position = new Vector3(origin.x, origin.y + FloorOffset, origin.z);
        coneObj.transform.rotation = Quaternion.LookRotation(flatForward);

        int steps = 20;
        Vector3[] verts = new Vector3[steps + 2];
        int[] tris = new int[steps * 3];
        verts[0] = Vector3.zero;
        float halfRad = angleDeg * 0.5f * Mathf.Deg2Rad;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float a = Mathf.Lerp(-halfRad, halfRad, t);
            verts[i + 1] = new Vector3(Mathf.Sin(a) * range, 0f, Mathf.Cos(a) * range);
            if (i < steps)
            {
                tris[i * 3] = 0;
                tris[i * 3 + 1] = i + 1;
                tris[i * 3 + 2] = i + 2;
            }
        }
        coneMesh.Clear();
        coneMesh.vertices = verts;
        coneMesh.triangles = tris;
        coneMesh.RecalculateNormals();
    }

    public void ShowRecoveryRing(Vector3 center, float pulseSpeed = 4f)
    {
        recoveryObj.SetActive(true);
        recoveryObj.transform.position = new Vector3(center.x, center.y + FloorOffset + 0.02f, center.z);
        float pulse = 1f + Mathf.Sin(Time.time * pulseSpeed) * 0.12f;
        recoveryObj.transform.localScale = Vector3.one * pulse;
    }

    public void HideAll()
    {
        if (laneObj != null) laneObj.SetActive(false);
        if (circleOutlineObj != null) circleOutlineObj.SetActive(false);
        if (circleFillObj != null) circleFillObj.SetActive(false);
        if (coneObj != null) coneObj.SetActive(false);
        if (recoveryObj != null) recoveryObj.SetActive(false);
    }

    private void OnDestroy()
    {
        if (laneObj != null) Destroy(laneObj);
        if (circleOutlineObj != null) Destroy(circleOutlineObj);
        if (circleFillObj != null) Destroy(circleFillObj);
        if (coneObj != null) Destroy(coneObj);
        if (recoveryObj != null) Destroy(recoveryObj);
    }
}
