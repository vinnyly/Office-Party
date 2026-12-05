using UnityEngine;

[DisallowMultipleComponent]
public sealed class OfficeBirdFlyby : MonoBehaviour
{
    private const double FirstFlightDelay = 3.0;
    private const double FlightInterval = 25.0;

    [SerializeField] private Transform flock;
    [SerializeField] private Vector3 flightOffset = new Vector3(-0.25f, 0.3f, 14.5f);
    [SerializeField, Range(0.1f, 25f)] private float flightDuration = 4.2f;

    private double matchStartedAt;
    private bool matchActive;

    public void BeginMatch()
    {
        EndMatch();
        matchStartedAt = Time.timeAsDouble;
        matchActive = true;
    }

    public void EndMatch()
    {
        matchActive = false;
        if (flock == null)
            return;

        flock.gameObject.SetActive(false);
        flock.localPosition = Vector3.zero;
    }

    private void Update()
    {
        if (!matchActive || flock == null)
            return;

        double elapsed = Time.timeAsDouble - matchStartedAt - FirstFlightDelay;
        double flightTime = elapsed % FlightInterval;
        bool inFlight = elapsed >= 0.0 && flightTime < flightDuration;
        if (inFlight)
            flock.localPosition = flightOffset * (float)(flightTime / flightDuration);
        if (flock.gameObject.activeSelf != inFlight)
            flock.gameObject.SetActive(inFlight);
    }

    private void OnDisable() => EndMatch();

    private void OnDrawGizmosSelected()
    {
        Vector3 end = transform.TransformPoint(flightOffset);
        Gizmos.color = new Color(1f, 0.72f, 0.22f);
        Gizmos.DrawLine(transform.position, end);
        Gizmos.DrawWireSphere(transform.position, 0.2f);
        Gizmos.DrawWireSphere(end, 0.2f);
    }
}
