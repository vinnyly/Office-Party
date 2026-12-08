using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
internal sealed class RoundTwoObstacles : MonoBehaviour
{
    [System.Serializable]
    private struct ObstacleType
    {
        public Transform template;
        [Min(1)] public int hits;
        public Color fragmentColor;
    }

    private const double PlacementInterval = 7.0;
    private const int UpperCubicleCellCount = 3;
    private static readonly Vector2Int[] PlacementOffsets =
    {
        new Vector2Int(-2, 0),
        new Vector2Int(-2, -1),
        new Vector2Int(-2, -2),
        new Vector2Int(0, -2),
        new Vector2Int(-1, -2)
    };

    [SerializeField] private CubicleWorker[] workers;
    [SerializeField] private ObstacleType[] obstacleTypes;

    private readonly List<BreakableObstacle> obstacles = new List<BreakableObstacle>();
    private readonly List<CubicleWorker> eligibleWorkers = new List<CubicleWorker>(4);
    private readonly List<Vector2Int> availableCells = new List<Vector2Int>(5);
    private BoardGrid grid;
    private BossMovement boss;
    private IReadOnlyList<PlayerMovement> players;
    private GameUI ui;
    private System.Random random;
    private int activeTypeCount;
    private double nextPlacement;
    private Coroutine placement;
    private CubicleWorker placingWorker;
    private readonly List<ObstacleShatter> shatters = new List<ObstacleShatter>();
    private Mesh fragmentMesh;
    private Material fragmentMaterial;
    private bool running;

    private void Awake()
    {
        foreach (ObstacleType type in obstacleTypes)
            type.template.gameObject.SetActive(false);
    }

    internal void BeginRound(BoardGrid board, BossMovement roundBoss, IReadOnlyList<PlayerMovement> roundPlayers,
        GameUI gameUI, int seed, int typeLimit)
    {
        EndRound();
        activeTypeCount = Mathf.Min(typeLimit, obstacleTypes.Length);
        if (activeTypeCount <= 0)
            return;

        if (shatters.Count == 0)
        {
            fragmentMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
                fragmentMaterial = new Material(shader) { name = "Obstacle Fragments" };
            CreateShatter();
        }
        grid = board;
        boss = roundBoss;
        players = roundPlayers;
        ui = gameUI;
        random = new System.Random(seed);
        nextPlacement = PlacementInterval;
        running = true;
    }

    internal void Tick(double roundElapsed)
    {
        if (!running || placement != null || roundElapsed < nextPlacement)
            return;

        nextPlacement += PlacementInterval;
        obstacles.RemoveAll(obstacle => obstacle == null);
        eligibleWorkers.Clear();
        foreach (CubicleWorker worker in workers)
        {
            if (worker == null || !worker.isActiveAndEnabled)
                continue;
            CollectAvailableCells(worker);
            if (availableCells.Count > 0)
                eligibleWorkers.Add(worker);
        }

        if (eligibleWorkers.Count == 0)
            return;

        placingWorker = eligibleWorkers[random.Next(eligibleWorkers.Count)];
        CollectAvailableCells(placingWorker);
        Vector2Int cell = availableCells[random.Next(availableCells.Count)];
        // In Round 3, the first two objects each get two of the five outcomes.
        int typeIndex = activeTypeCount == 3 ? random.Next(5) / 2 : random.Next(activeTypeCount);
        ObstacleType type = obstacleTypes[typeIndex];
        placement = StartCoroutine(SlideObstacle(placingWorker, cell, type));
    }

    private void CollectAvailableCells(CubicleWorker worker)
    {
        availableCells.Clear();
        Vector2Int center = worker.CubicleCenter;
        int count = center.y >= BoardGrid.Size / 2 ? UpperCubicleCellCount : PlacementOffsets.Length;
        for (int i = 0; i < count; i++)
        {
            Vector2Int cell = center + PlacementOffsets[i];
            if (CanPlaceAt(cell))
                availableCells.Add(cell);
        }
    }

    private bool CanPlaceAt(Vector2Int cell)
    {
        if (!grid.IsWalkableForPlayer(cell) || boss.OccupiesCell(cell))
            return false;

        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].OccupiesCell(cell))
                return false;
        }
        return true;
    }

    private IEnumerator SlideObstacle(CubicleWorker worker, Vector2Int cell, ObstacleType type)
    {
        const float windup = 0.23f;
        const float slide = 0.62f;
        const float recover = 0.19f;
        Vector3 destination = grid.CellToWorld(cell);
        Vector3 origin = worker.BeginPush(destination);

        var root = new GameObject(type.template.name + " Obstacle");
        root.transform.SetParent(transform, false);
        root.transform.position = origin;
        var obstacle = root.AddComponent<BreakableObstacle>();
        obstacle.Setup(type.template, type.hits, type.fragmentColor, this, grid.cellSize);
        obstacles.Add(obstacle);

        for (float elapsed = 0f; elapsed < windup + slide + recover; elapsed += Time.deltaTime)
        {
            float progress = Mathf.Clamp01((elapsed - windup) / slide);
            float movement = Mathf.SmoothStep(0f, 1f, progress);
            root.transform.position = Vector3.Lerp(origin, destination, movement);
            float windupWeight = Mathf.SmoothStep(0f, 1f, elapsed / windup);
            float turn = windupWeight
                * (1f - Mathf.SmoothStep(0f, 1f, (elapsed - windup - slide * 0.35f) / 0.53f));
            float reach = windupWeight
                * (1f - Mathf.SmoothStep(0f, 1f, (progress - 0.1f) / 0.3f));
            worker.PosePush(obstacle.ContactPoint, turn, reach);
            yield return null;
        }
        worker.RestoreSeatedPose();

        bool landed = TryLand(obstacle, cell);
        if (!landed)
        {
            // A player can reach the destination while the prop is sliding.
            CollectAvailableCells(worker);
            if (availableCells.Count > 0)
            {
                cell = availableCells[random.Next(availableCells.Count)];
                Vector3 from = root.transform.position;
                Vector3 alternate = grid.CellToWorld(cell);
                const float redirect = 0.3f;
                for (float elapsed = 0f; elapsed < redirect; elapsed += Time.deltaTime)
                {
                    root.transform.position = Vector3.Lerp(from, alternate, Mathf.SmoothStep(0f, 1f, elapsed / redirect));
                    yield return null;
                }
                landed = TryLand(obstacle, cell);
            }
        }
        if (!landed)
            obstacle.Remove();

        placingWorker = null;
        placement = null;
    }

    private bool TryLand(BreakableObstacle obstacle, Vector2Int cell) =>
        CanPlaceAt(cell) && obstacle.Place(grid, cell, ui);

    private ObstacleShatter CreateShatter()
    {
        var root = new GameObject("Obstacle Shatter");
        root.SetActive(false);
        root.transform.SetParent(transform, false);
        var shatter = root.AddComponent<ObstacleShatter>();
        shatter.Initialize(fragmentMesh, fragmentMaterial != null ? fragmentMaterial :
            Resources.GetBuiltinResource<Material>("Default-Material.mat"));
        shatters.Add(shatter);
        return shatter;
    }

    internal void PlayShatter(Vector3 position, Bounds bounds, Color color, Vector3 push)
    {
        foreach (ObstacleShatter shatter in shatters)
        {
            if (!shatter.gameObject.activeSelf)
            {
                shatter.Play(position, bounds, color, push);
                return;
            }
        }
        CreateShatter().Play(position, bounds, color, push);
    }

    internal void EndRound()
    {
        running = false;
        if (placement != null)
            StopCoroutine(placement);
        if (placingWorker != null)
            placingWorker.RestoreSeatedPose();
        placement = null;
        placingWorker = null;
        foreach (BreakableObstacle obstacle in obstacles)
        {
            if (obstacle != null)
                obstacle.Remove();
        }
        obstacles.Clear();
        foreach (ObstacleShatter shatter in shatters)
            if (shatter != null && shatter.gameObject.activeSelf)
                shatter.gameObject.SetActive(false);
    }

    private void OnDisable() => EndRound();

    private void OnDestroy()
    {
        if (fragmentMaterial != null)
            Destroy(fragmentMaterial);
    }
}
