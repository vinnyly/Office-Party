using System.Collections.Generic;
using UnityEngine;

public class BossPaperWatch : MonoBehaviour
{
    [Header("Detection")]
    public Transform eyeOrigin;
    public float sightRange = 14f;
    [Range(1f, 180f)] public float viewAngle = 100f;
    public float scanInterval = 0.25f;
    public LayerMask obstacleMask;

    [Header("Boss Reaction")]
    public Animator animator;
    public string madTriggerName = "Mad";
    public bool destroySpottedPaper = true;

    [Header("Score Reference")]
    public BinScoreZone scoreZone;

    private readonly HashSet<GameObject> penalizedPapers = new HashSet<GameObject>();
    private float nextScanTime;

    private void Awake()
    {
        if (eyeOrigin == null)
            eyeOrigin = transform;
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        if (scoreZone == null)
            scoreZone = FindFirstObjectByType<BinScoreZone>();
    }

    private void Update()
    {
        if (scoreZone != null && scoreZone.GameEnded) return;
        if (Time.time < nextScanTime) return;

        nextScanTime = Time.time + scanInterval;
        ScanForVisiblePaper();
    }

    private void ScanForVisiblePaper()
    {
        GameObject[] papers = GameObject.FindGameObjectsWithTag("Paper");
        Vector3 eyePos = eyeOrigin.position;
        Vector3 forward = eyeOrigin.forward;
        bool spottedAny = false;

        for (int i = 0; i < papers.Length; i++)
        {
            GameObject taggedObj = papers[i];
            if (taggedObj == null || !taggedObj.activeInHierarchy) continue;

            GameObject paperRoot = ResolvePaperObject(taggedObj);
            if (paperRoot == null || penalizedPapers.Contains(paperRoot)) continue;

            // Ignore paper still held in the player's hand
            Rigidbody rb = paperRoot.GetComponentInChildren<Rigidbody>();
            if (rb != null && rb.isKinematic) continue;

            Vector3 targetPoint = paperRoot.transform.position;
            Vector3 toPaper = targetPoint - eyePos;
            float dist = toPaper.magnitude;
            if (dist > sightRange || dist < 0.01f) continue;

            Vector3 dir = toPaper / dist;
            if (Vector3.Angle(forward, dir) > viewAngle * 0.5f) continue;

            if (obstacleMask.value != 0 && Physics.Raycast(eyePos, dir, out RaycastHit hit, dist, obstacleMask))
            {
                if (!hit.collider.transform.IsChildOf(paperRoot.transform) && hit.collider.gameObject != paperRoot)
                    continue;
            }

            penalizedPapers.Add(paperRoot);
            spottedAny = true;

            if (scoreZone != null)
                scoreZone.PenalizeStrayPaper();

            if (destroySpottedPaper)
                Destroy(paperRoot);
        }

        if (spottedAny && animator != null && !string.IsNullOrEmpty(madTriggerName))
            animator.SetTrigger(madTriggerName);
    }

    private GameObject ResolvePaperObject(GameObject taggedObj)
    {
        Rigidbody rb = taggedObj.GetComponentInParent<Rigidbody>();
        if (rb != null) return rb.gameObject;
        return taggedObj;
    }
}