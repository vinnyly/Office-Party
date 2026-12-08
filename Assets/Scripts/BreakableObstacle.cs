using TMPro;
using UnityEngine;

internal sealed class BreakableObstacle : MonoBehaviour
{
    private const float RecoilSeconds = 0.14f;

    private BoardGrid grid;
    private Vector2Int cell;
    private Transform model;
    private Vector3 modelRestPosition;
    private Bounds modelBounds;
    private TMP_Text counter;
    private GameUI ui;
    private RoundTwoObstacles owner;
    private Color fragmentColor;
    private int maxHits;
    private int hitsLeft;
    private bool placed;
    private float recoilTime;
    private Vector3 recoilDirection;

    internal Vector3 ContactPoint => transform.position + Vector3.up * (modelBounds.size.y * 0.55f);

    internal void Setup(Transform template, int hits, Color debrisColor, RoundTwoObstacles manager, float cellSize)
    {
        enabled = false; // Only the recoil needs a per-frame update.
        maxHits = hitsLeft = hits;
        fragmentColor = debrisColor;
        owner = manager;

        model = Instantiate(template, transform, false);
        model.localPosition = Vector3.zero;
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        model.gameObject.SetActive(true);

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        Bounds bounds = MeasureModel(renderers);
        float width = Mathf.Max(bounds.size.x, bounds.size.z);
        if (width > cellSize * 0.82f)
        {
            model.localScale *= cellSize * 0.82f / width;
            bounds = MeasureModel(renderers);
        }

        model.position += transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        modelRestPosition = model.localPosition;
        modelBounds = new Bounds(Vector3.up * bounds.extents.y, bounds.size);
    }

    private Bounds MeasureModel(Renderer[] renderers)
    {
        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        if (renderers.Length == 0)
            return bounds;

        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return bounds;
    }

    internal bool Place(BoardGrid board, Vector2Int target, GameUI gameUI)
    {
        if (!board.TryPlaceObstacle(target, this))
            return false;

        transform.position = board.CellToWorld(target);
        grid = board;
        cell = target;
        placed = true;
        ui = gameUI;
        counter = ui.CreateObstacleCounter(this, modelBounds);
        UpdateCounter();
        return true;
    }

    internal void Bump(Vector2Int direction)
    {
        if (!placed)
            return;

        hitsLeft--;
        Vector3 push = new Vector3(direction.x, 0f, direction.y);
        if (hitsLeft == 0)
        {
            Vector3 position = transform.position;
            Remove();
            owner.PlayShatter(position, modelBounds, fragmentColor, push);
            return;
        }

        UpdateCounter();
        recoilTime = RecoilSeconds;
        recoilDirection = push * (grid.cellSize * 0.1f);
        enabled = true;
    }

    private void UpdateCounter() => counter.text = $"{hitsLeft}/{maxHits}";

    internal void Remove()
    {
        FreeCell();
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void FreeCell()
    {
        if (placed && grid != null)
            grid.RemoveObstacle(cell, this);
        placed = false;
        if (counter != null && ui != null)
        {
            ui.RemoveObstacleCounter(counter);
            counter = null;
        }
    }

    private void Update()
    {
        recoilTime = Mathf.Max(0f, recoilTime - Time.deltaTime);
        float progress = 1f - recoilTime / RecoilSeconds;
        model.localPosition = modelRestPosition + recoilDirection * (Mathf.Sin(progress * Mathf.PI) * (1f - progress));
        if (recoilTime == 0f)
            enabled = false;
    }

    private void OnDestroy() => FreeCell();
}
