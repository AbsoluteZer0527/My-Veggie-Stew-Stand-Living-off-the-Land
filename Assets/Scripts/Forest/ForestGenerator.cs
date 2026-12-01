using System.Collections;
using UnityEngine.AI;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

public class ForestGenerator : MonoBehaviour
{
    public const int Wall = 0, Corridor = 1, Room = 2;

    [Header("Layout (in tiles)")]
    public int width = 41;                         // rounded up to fit whole maze passages
    public int height = 41;
    [Min(1), Tooltip("Maze passage width in tiles. Walls between passages remain one tile thick.")]
    public int corridorWidth = 2;
    public float tileSize = 4f;                    // one tile in world units
    public float wallHeight = 4f;
    [Range(0f, 1f)] public float loopChance = 0.1f; // extra openings so the maze has loops
    public int roomCount = 25;
    public int minRoomSize = 3, maxRoomSize = 7;
    public int startRoomSize = 5;

    [Header("World")]
    public GameObject wallPrefab;
    [SerializeField] ForestWallArt wallArt;
    public Transform ground;
    public NavMeshSurface navSurface;
    public float spawnClearRadius = 8f;            // no trees/creatures near the door

    [Header("Door (back wall of the start room, on the map's south edge)")]
    [Tooltip("DoorToKitchen. Moved onto the door tile every visit (keeps its own height).")]
    public Transform door;
    [Tooltip("Optional store-back illustration (e.g. a SpriteRenderer). Placed on the door tile's wall, " +
             "and the forest wall painting is left off that tile. Keeps its own height.")]
    public Transform storeBack;
    [Tooltip("Player is placed this far in front of the door, facing into the forest.")]
    public Transform player;
    public float playerSpawnDistance = 3f;

    [Header("Trees")]
    public GameObject[] treePrefabs;
    public int roomTreeCount = 250;
    [Range(0f, 1f)] public float corridorTreeChance = 0.15f;
    public float treeSpacing = 2.5f;               // keep >= 2.5 so trees never block a path

    [Header("Bushes")]
    public Vegetation bushPrefab;
    [Min(0)] public int bushCount = 70;
    [Min(0f)] public float bushSpacing = 1.5f;

    [Header("Creatures")]
    [SerializeField] ForestRoster roster;
    [Tooltip("Creatures on day 1. Each later day adds Creatures Per Day (no cap).")]
    public int baseCreatureCount = 250;
    public int creaturesPerDay = 25;
    public float creatureSpacing = 4f;
    [SerializeField, Min(0f), Tooltip("Extra space between a creature's sprite edge and solid walls, including the painted tree panels.")]
    float creatureWallClearance = 2.5f;
    [SerializeField, Min(0f), Tooltip("Extra space between creature sprites and tree/bush sprites.")]
    float creatureTreeClearance = 0.75f;

    [Header("Goat encounter")]
    [SerializeField, Min(1f), Tooltip("Keep this clearing and the approach from the door free of trees and bushes.")]
    float goatClearingRadius = 6f;

    // Read by the minimap
    public int[,] Tiles { get; private set; }
    public int Width => width;
    public int Height => height;
    // The store-back tile: a wall tile in the outer south wall, behind the start room. Its floor side faces +Z.
    public Vector2Int DoorTile => new Vector2Int(width / 2, 0);
    public Vector3 DoorFace => TileToWorld(DoorTile.x, DoorTile.y) + Vector3.forward * (tileSize / 2f);
    public Vector3 SpawnPoint => DoorFace + Vector3.forward * playerSpawnDistance;
    Vector3 GoatSpawnPoint => TileToWorld(DoorTile.x, Mathf.Max(1, startRoomSize - 1));

    readonly List<Vector3> used = new();
    readonly List<(Vector3 position, float radius)> vegetation = new();
    readonly List<Vector2Int> roomTiles = new(), corridorTiles = new(), floorTiles = new();
    System.Random rng;
    NavMeshData generatedNavMesh;
    float vegetationReservationRadius;

    void OnDestroy()
    {
        if (navSurface) navSurface.RemoveData();
        if (generatedNavMesh) Destroy(generatedNavMesh);
    }

    public bool IsReady { get; private set; }

    IEnumerator Start()
    {
        AudioManager.Instance?.PlayMusic("huntingMusic", resumeFromLast: true);
        corridorWidth = Mathf.Max(1, corridorWidth);
        int stride = corridorWidth + 1;
        width = Mathf.Max(stride + 1, Mathf.CeilToInt((width - 1f) / stride) * stride + 1);
        height = Mathf.Max(stride + 1, Mathf.CeilToInt((height - 1f) / stride) * stride + 1);

        var gm = GameManager.I;
        rng = new System.Random(gm != null ? gm.ForestSeed : 12345);

        GenerateLayout();
        foreach (var prefab in treePrefabs)
            if (prefab) vegetationReservationRadius = Mathf.Max(vegetationReservationRadius, VegetationRadius(prefab) * 1.3f);
        if (bushPrefab) vegetationReservationRadius = Mathf.Max(vegetationReservationRadius, VegetationRadius(bushPrefab.gameObject));
        yield return BuildWalls();
        PlaceDoor();
        if (ground)
        {
            ground.position = Vector3.zero;
            ground.localScale = new Vector3(width * tileSize / 10f, 1f, height * tileSize / 10f);
        }
        yield return SpawnTrees();
        yield return SpawnBushes();
        if (navSurface)
        {
            Physics.SyncTransforms();
            navSurface.RemoveData();
            generatedNavMesh = new NavMeshData(navSurface.agentTypeID);
            generatedNavMesh.position = navSurface.transform.position;
            generatedNavMesh.rotation = navSurface.transform.rotation;
            yield return navSurface.UpdateNavMesh(generatedNavMesh);
            navSurface.navMeshData = generatedNavMesh;
            navSurface.AddData();
        }
        yield return SpawnCreatures(gm);
        yield return null; // Allow the spawned components to finish Start.
        IsReady = true;
    }

    // ---------------- Layout ----------------
    void GenerateLayout()
    {
        var t = new int[width, height];

        // 1) Maze: square passage nodes separated by one tile of wall.
        int stride = corridorWidth + 1;
        var stack = new Stack<Vector2Int>();
        Fill(t, 1, 1, corridorWidth, corridorWidth, Corridor);
        stack.Push(new Vector2Int(1, 1));
        Vector2Int[] dirs = { new(stride, 0), new(-stride, 0), new(0, stride), new(0, -stride) };
        var options = new List<Vector2Int>(4);

        while (stack.Count > 0)
        {
            var c = stack.Peek();
            options.Clear();
            foreach (var d in dirs)
            {
                var n = c + d;
                if (Inside(n) && t[n.x, n.y] == Wall) options.Add(d);
            }
            if (options.Count == 0) { stack.Pop(); continue; }

            var pick = options[rng.Next(options.Count)];
            Fill(t, Mathf.Min(c.x, c.x + pick.x), Mathf.Min(c.y, c.y + pick.y),
                corridorWidth + Mathf.Abs(pick.x), corridorWidth + Mathf.Abs(pick.y), Corridor);
            stack.Push(c + pick);
        }

        // 2) Loops: open some walls that sit between two corridors
        for (int x = 1; x < width - 1; x += stride)
        for (int y = 1; y < height - 1; y += stride)
        {
            if (x + stride < width - 1 && t[x + corridorWidth, y] == Wall && rng.NextDouble() < loopChance)
                Fill(t, x + corridorWidth, y, 1, corridorWidth, Corridor);
            if (y + stride < height - 1 && t[x, y + corridorWidth] == Wall && rng.NextDouble() < loopChance)
                Fill(t, x, y + corridorWidth, corridorWidth, 1, Corridor);
        }

        // 3) Rooms (any rectangle 2+ tiles wide overlaps the maze, so it's always connected)
        int minR = Mathf.Max(2, minRoomSize);
        for (int i = 0; i < roomCount; i++)
        {
            int w = Mathf.Min(rng.Next(minR, maxRoomSize + 1), width - 2);
            int h = Mathf.Min(rng.Next(minR, maxRoomSize + 1), height - 2);
            int x0 = rng.Next(1, width - w);
            int y0 = rng.Next(1, height - h);
            Fill(t, x0, y0, w, h, Room);
        }

        // 4) Start room against the south edge, centered on the door tile (door + player spawn)
        int s = startRoomSize;
        Fill(t, width / 2 - s / 2, 1, s, s, Room);

        Tiles = t;
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            if (t[x, y] == Wall) continue;
            var p = new Vector2Int(x, y);
            floorTiles.Add(p);
            (t[x, y] == Room ? roomTiles : corridorTiles).Add(p);
        }
    }

    bool Inside(Vector2Int p) => p.x >= 1 && p.x <= width - 2 && p.y >= 1 && p.y <= height - 2;

    void Fill(int[,] t, int x0, int y0, int w, int h, int value)
    {
        for (int x = Mathf.Max(1, x0); x < Mathf.Min(width - 1, x0 + w); x++)
        for (int y = Mathf.Max(1, y0); y < Mathf.Min(height - 1, y0 + h); y++)
            t[x, y] = value;
    }

    public Vector3 TileToWorld(int x, int y) =>
        new Vector3((x - width / 2) * tileSize, 0f, (y - height / 2) * tileSize);

    public Vector2 WorldToTileF(Vector3 p) =>
        new Vector2(p.x / tileSize + width / 2, p.z / tileSize + height / 2);

    // ---------------- Walls ----------------
    IEnumerator BuildWalls()
    {
        var root = new GameObject("Walls").transform;
        root.SetParent(transform);

        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            if ((x * height + y) % 32 == 0) yield return null;
            if (Tiles[x, y] != Wall || !TouchesFloor(x, y)) continue;
            var w = Instantiate(wallPrefab, TileToWorld(x, y) + Vector3.up * (wallHeight / 2f),
                                Quaternion.identity, root);
            w.transform.localScale = new Vector3(tileSize, wallHeight, tileSize);
            if (wallArt) w.GetComponent<MeshRenderer>().enabled = false;
        }
        yield return null;
        if (wallArt) wallArt.Build(this);
        else StaticBatchingUtility.Combine(root.gameObject);
    }

    // Door + store back sit flush on the wall face; the player starts in front, looking into the forest.
    void PlaceDoor()
    {
        Vector3 face = DoorFace + Vector3.forward * 0.02f;   // just off the wall so it doesn't z-fight
        if (door) door.SetPositionAndRotation(new Vector3(face.x, door.position.y, face.z), Quaternion.identity);
        if (storeBack) storeBack.position = new Vector3(face.x, storeBack.position.y, face.z);
        if (player)
        {
            // CharacterController overwrites teleports while enabled.
            var cc = player.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            player.SetPositionAndRotation(new Vector3(SpawnPoint.x, player.position.y, SpawnPoint.z), Quaternion.identity);
            if (cc) cc.enabled = true;
        }
    }

    bool TouchesFloor(int x, int y)
    {
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
        {
            int nx = x + dx, ny = y + dy;
            if (nx >= 0 && ny >= 0 && nx < width && ny < height && Tiles[nx, ny] != Wall) return true;
        }
        return false;
    }

    // ---------------- Trees ----------------
    IEnumerator SpawnTrees()
    {
        float roomJitter = tileSize / 2f - 0.6f;
        for (int i = 0; i < roomTreeCount; i++)
        {
            if (i % 16 == 0) yield return null;
            if (TryFloorPoint(roomTiles, roomJitter, treeSpacing, out var p)) PlaceTree(p);
        }

        int corridorIndex = 0;
        foreach (var tile in corridorTiles)
        {
            if (corridorIndex++ % 32 == 0) yield return null;
            if (rng.NextDouble() >= corridorTreeChance) continue;
            // near the tile center only, so there's always room to walk around it
            Vector3 p = TileToWorld(tile.x, tile.y) + new Vector3(Range(-0.3f, 0.3f), 0f, Range(-0.3f, 0.3f));
            if (TryUse(p, treeSpacing)) PlaceTree(p);
        }
    }

    void PlaceTree(Vector3 p)
    {
        var prefab = treePrefabs[rng.Next(treePrefabs.Length)];
        float yaw = Range(0f, 360f);
        float scale = Range(0.8f, 1.3f);
        var tree = Instantiate(prefab, p, Quaternion.Euler(0, yaw, 0), transform);
        tree.transform.localScale *= scale;
        RegisterVegetation(tree);
    }

    IEnumerator SpawnBushes()
    {
        if (!bushPrefab) yield break;

        float jitter = tileSize / 2f - 0.6f;
        for (int i = 0; i < bushCount; i++)
        {
            if (i % 16 == 0) yield return null;
            if (!TryFloorPoint(roomTiles, jitter, bushSpacing, out var p)) continue;
            var bush = Instantiate(bushPrefab, p, Quaternion.identity, transform);
            bush.PickSprite(rng);
            RegisterVegetation(bush.gameObject);
        }
    }

    // ---------------- Creatures ----------------
    IEnumerator SpawnCreatures(GameManager gm)
    {
        if (!roster) yield break;
        if (gm && gm.GoatStory.SpecialForest)
        {
            SpawnStoryGoat(gm, remains: false);
            yield break;
        }
        float jitter = tileSize / 2f - 1f;
        var today = roster.Today(gm != null ? gm.ForestSeed : 12345);   // today's species (see roster's Daily Selection)
        int day = gm != null ? gm.Day : 1;
        int creatureCount = baseCreatureCount + creaturesPerDay * Mathf.Max(0, day - 1);
        for (int i = 0; i < creatureCount; i++)
        {
            if (i % 8 == 0) yield return null;
            var species = roster.Pick(rng, today);
            if (!species) continue;
            if (!TryCreaturePoint(species, jitter, out var p)) continue;
            // Consume all rolls for this slot even when it was killed on a previous visit.
            float yaw = Range(0f, 360f);
            if (gm != null && gm.KilledCreatures.Contains(i)) continue;
            var behavior = Instantiate(species.behaviorPrefab, p, Quaternion.Euler(0, yaw, 0), transform);
            behavior.GetComponent<Creature>().Initialize(species, i);
        }
        if (gm && gm.GoatStory.Killed && gm.GoatDeathDay == gm.Day && gm.GoatPositionSeed == gm.ForestSeed)
            SpawnStoryGoat(gm, remains: true);
    }

    void SpawnStoryGoat(GameManager gm, bool remains)
    {
        var data = roster.StoryGoat;
        if (!data) { Debug.LogError("ForestRoster > Story Goat is missing. Assign Data/Creatures/Goat.", roster); return; }
        if (!data.behaviorPrefab) { Debug.LogError("Goat data > Behavior Prefab is missing. Assign Prefabs/Goat (GoatAI).", data); return; }
        Vector3 wanted = gm.HasGoatPosition && gm.GoatPositionSeed == gm.ForestSeed ? gm.GoatPosition : GoatSpawnPoint;
        Vector3 position;
        bool found = remains ? TryWalkablePoint(wanted, out position) : TryGoatPoint(wanted, data, out position);
        if (!found)
        {
            Debug.LogError("No clear, reachable position for the goat in the start room. Check the ground NavMesh and Goat Clearing Radius.", this);
            return;
        }
        var goat = Instantiate(data.behaviorPrefab, position, Quaternion.identity, transform).GetComponent<Creature>();
        goat.Initialize(data, int.MaxValue, gm.GoatStory.Health);
        if (remains) goat.ShowRemains();
        else gm.RememberGoatPosition(position);
    }

    bool TryGoatPoint(Vector3 wanted, CreatureData data, out Vector3 point)
    {
        float radius = CreatureRadius(data);
        var candidates = new List<Vector3> { wanted };
        // A rejected point must not silently remove the only creature. Search the interior of the main room.
        var interior = new List<Vector3>();
        int half = startRoomSize / 2;
        for (int x = DoorTile.x - half + 1; x < DoorTile.x - half + startRoomSize - 1; x++)
        for (int y = 2; y < startRoomSize; y++) interior.Add(TileToWorld(x, y));
        interior.Sort((a, b) => (a - GoatSpawnPoint).sqrMagnitude.CompareTo((b - GoatSpawnPoint).sqrMagnitude));
        candidates.AddRange(interior);
        var path = new NavMeshPath();
        foreach (var candidate in candidates)
        {
            if (!TryWalkablePoint(candidate, out point) || !ClearsScenery(point, radius)) continue;
            if (!TryWalkablePoint(SpawnPoint, out var entrance) ||
                !NavMesh.CalculatePath(entrance, point, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            return true;
        }
        point = default;
        return false;
    }

    bool TryCreaturePoint(CreatureData species, float jitter, out Vector3 point)
    {
        float radius = CreatureRadius(species);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            var tile = floorTiles[rng.Next(floorTiles.Count)];
            Vector3 wanted = TileToWorld(tile.x, tile.y) + new Vector3(Range(-jitter, jitter), 0f, Range(-jitter, jitter));
            if (!TryWalkablePoint(wanted, out var p) ||
                (p - SpawnPoint).sqrMagnitude < species.minSpawnDistance * species.minSpawnDistance ||
                !ClearsScenery(p, radius) || !TryUse(p, creatureSpacing)) continue;
            point = p;
            return true;
        }
        point = default;
        return false;
    }

    static bool TryWalkablePoint(Vector3 wanted, out Vector3 point)
    {
        // A wide search can snap onto a wall top or the opposite side of a wall.
        if (NavMesh.SamplePosition(wanted, out var hit, 0.75f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - wanted.y) < 0.5f)
        {
            point = hit.position;
            return true;
        }
        point = default;
        return false;
    }

    static float CreatureRadius(CreatureData data)
    {
        var body = data.behaviorPrefab.GetComponent<Creature>();
        if (!body || !body.Visual || !data.worldSprite) return 0.5f;
        float visualScale = body.transform.InverseTransformVector(body.Visual.transform.TransformVector(Vector3.right)).magnitude;
        return Mathf.Max(0.5f, data.worldSprite.bounds.extents.x * visualScale * data.worldScale);
    }

    bool ClearsScenery(Vector3 p, float radius)
    {
        if (!ForestSpawnGeometry.ClearsWalls(Tiles, Wall, tileSize, p.x, p.z, radius + creatureWallClearance)) return false;
        foreach (var obstacle in vegetation)
        {
            Vector3 delta = p - obstacle.position;
            delta.y = 0f;
            float distance = radius + obstacle.radius + creatureTreeClearance;
            if (delta.sqrMagnitude < distance * distance) return false;
        }
        return true;
    }

    void RegisterVegetation(GameObject obj) => vegetation.Add((obj.transform.position, VegetationRadius(obj)));

    static float VegetationRadius(GameObject obj)
    {
        float radius = 0.5f;
        foreach (var sprite in obj.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!sprite.sprite) continue;
            Vector3 offset = sprite.transform.position - obj.transform.position;
            offset.y = 0f;
            radius = Mathf.Max(radius, offset.magnitude + sprite.sprite.bounds.extents.x * Mathf.Abs(sprite.transform.lossyScale.x));
        }
        return radius;
    }

    // ---------------- Helpers ----------------
    bool TryFloorPoint(List<Vector2Int> tiles, float jitter, float spacing, out Vector3 point, float minFromSpawn = 0f)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var t = tiles[rng.Next(tiles.Count)];
            Vector3 p = TileToWorld(t.x, t.y) + new Vector3(Range(-jitter, jitter), 0f, Range(-jitter, jitter));
            if ((p - SpawnPoint).sqrMagnitude < minFromSpawn * minFromSpawn) continue;
            if (TryUse(p, spacing)) { point = p; return true; }
        }
        point = default;
        return false;
    }

    bool TryUse(Vector3 p, float spacing)
    {
        if ((p - SpawnPoint).sqrMagnitude < spawnClearRadius * spawnClearRadius) return false;
        // Reserve the goat's clearing and its visible approach before placing any trees or bushes.
        float clearing = goatClearingRadius + vegetationReservationRadius;
        if (GameManager.I && GameManager.I.GoatForestSeed == GameManager.I.ForestSeed &&
            ForestSpawnGeometry.SegmentDistanceSquared(p.x, p.z, SpawnPoint.x, SpawnPoint.z, GoatSpawnPoint.x, GoatSpawnPoint.z) <
                clearing * clearing) return false;
        foreach (var u in used)
            if ((u - p).sqrMagnitude < spacing * spacing) return false;
        used.Add(p);
        return true;
    }

    float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
}
