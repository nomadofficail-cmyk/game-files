using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  BackroomsLevel0 - EMPLOYEE ENTITY spawner (see BackroomsEmployee.cs)
//  Called from Generate() after the exit guidance is built.
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Employee Entity (faceless chaser)")]
    public bool addEmployeeEntity = true;
    [Tooltip("Optional. Leave empty to load Resources/company_employee.bytes (the .glb) with the built-in loader - no plugin needed.")]
    public GameObject employeePrefab;
    [Tooltip("Name of the .glb renamed to .bytes inside a Resources folder (no extension).")]
    public string employeeResourceName = "company_employee";
    [Tooltip("Walking speed (m/s) while it wanders around, before it has seen you.")]
    [Range(0.5f, 6f)] public float employeePatrolSpeed = 1.8f;
    [Tooltip("Running speed (m/s) once it has seen you. Compare with your player's run speed.")]
    [Range(2f, 14f)] public float employeeChaseSpeed = 6.5f;
    [Tooltip("How far (m) it can see you when there is a clear line of sight.")]
    [Range(10f, 80f)] public float employeeSightRange = 30f;
    [Tooltip("To escape: be out of its line of sight (behind a wall) AND at least this far (m) from it.")]
    [Range(8f, 60f)] public float employeeLoseDistance = 20f;
    [Tooltip("Minimum walking distance (tiles) between the player's spawn and the employee's spawn.")]
    [Range(10, 120)] public int employeeSpawnMinPathTiles = 30;
    [Tooltip("Seconds after the level starts before it starts wandering / can notice you.")]
    public float employeeStartDelay = 8f;
    [Tooltip("Height multiplier (1 = about 1.75 m).")]
    [Range(0.5f, 2.5f)] public float employeeHeightScale = 1.25f;
    [Tooltip("Extra width multiplier on top of the height (1 = normal proportions).")]
    [Range(0.8f, 2.5f)] public float employeeWidthScale = 1.3f;
    [Tooltip("If it gets this close while chasing, the player is caught.")]
    public float employeeCatchDistance = 1.1f;

    [Header("Employee Hunting (keeps it near the player)")]
    [Tooltip("If on, the employee does not wander the whole map randomly: it patrols around the player and is kept within reach.")]
    public bool employeeHuntsPlayer = true;
    [Tooltip("Patrol goals are picked this many tiles (walking distance, 1 tile = tileSize) away from the PLAYER: minimum.")]
    [Range(3, 40)] public int employeeHuntMinTiles = 6;
    [Tooltip("Patrol goals are picked this many tiles away from the PLAYER: maximum.")]
    [Range(6, 80)] public int employeeHuntMaxTiles = 20;
    [Tooltip("If its walking distance to the player is above this (tiles) for 'Leash Seconds', it is moved to a hidden spot near the player.")]
    [Range(15, 120)] public int employeeLeashTiles = 35;
    [Tooltip("How long (s) it may stay beyond the leash distance before it is relocated.")]
    [Range(1f, 30f)] public float employeeLeashSeconds = 5f;
    [Tooltip("Walking speed (m/s) used while it is farther than 'Hunt Max Tiles' from you, so it catches up quickly (never below patrol speed).")]
    [Range(1f, 8f)] public float employeeCatchUpSpeed = 4f;
    [Tooltip("When relocated, it appears this many tiles (walking distance) from the player, out of sight: minimum.")]
    [Range(6, 60)] public int employeeRelocateMinTiles = 12;
    [Tooltip("When relocated: maximum.")]
    [Range(10, 80)] public int employeeRelocateMaxTiles = 24;

    // helpers used by the entity
    public Vector2Int WorldToTileXZ(Vector3 world)
    {
        Vector3 l = transform.InverseTransformPoint(world);
        return new Vector2Int(Mathf.FloorToInt(l.x / tileSize), Mathf.FloorToInt(l.z / tileSize));
    }

    public Vector3 TileToWorldPos(int x, int z) { return transform.TransformPoint(TileCenter(x, z)); }

    // walking distance from 'target' to every floor tile (-1 = unreachable)
    public int[,] EmployeeDistanceField(Vector2Int target)
    {
        if (map == null) return null;
        if (target.x < 0 || target.y < 0 || target.x >= width || target.y >= height || map[target.x, target.y] != 0)
        {
            bool ok = false;                                   // player is on a wall edge: use a floor neighbour
            foreach (var d in Dirs)
            {
                int nx = target.x + d.x, nz = target.y + d.y;
                if (nx >= 0 && nz >= 0 && nx < width && nz < height && map[nx, nz] == 0) { target = new Vector2Int(nx, nz); ok = true; break; }
            }
            if (!ok) return null;
        }
        var dist = new int[width, height];
        for (int x = 0; x < width; x++) for (int z = 0; z < height; z++) dist[x, z] = -1;
        var q = new Queue<Vector2Int>();
        dist[target.x, target.y] = 0; q.Enqueue(target);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var d in Dirs)
            {
                int nx = c.x + d.x, nz = c.y + d.y;
                if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                if (map[nx, nz] != 0 || dist[nx, nz] >= 0) continue;
                dist[nx, nz] = dist[c.x, c.y] + 1;
                q.Enqueue(new Vector2Int(nx, nz));
            }
        }
        return dist;
    }

    // a random reachable floor point between minTiles and maxTiles (walking distance) away - used for wandering
    public bool EmployeeRandomPoint(Vector3 from, int minTiles, int maxTiles, out Vector3 point)
    {
        point = from;
        var f = EmployeeDistanceField(WorldToTileXZ(from));
        if (f == null) return false;
        var list = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < height; z++)
                if (f[x, z] >= minTiles && f[x, z] <= maxTiles) list.Add(new Vector2Int(x, z));
        if (list.Count == 0) return false;
        var p = list[rng.Next(list.Count)];
        point = TileToWorldPos(p.x, p.y);
        return true;
    }

    // a floor point near the player that the player can NOT currently see (no line of sight, or outside the camera view),
    // used to bring a too-distant employee back without it popping into view
    public bool EmployeeRelocatePoint(Vector3 playerPos, Camera cam, int minTiles, int maxTiles, out Vector3 point)
    {
        point = playerPos;
        if (cam == null) return false;
        var f = EmployeeDistanceField(WorldToTileXZ(playerPos));
        if (f == null) return false;
        var list = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < height; z++)
                if (map[x, z] == 0 && f[x, z] >= minTiles && f[x, z] <= maxTiles) list.Add(new Vector2Int(x, z));
        if (list.Count == 0) return false;

        Vector3 camPos = cam.transform.position;
        for (int tries = 0; tries < 60 && list.Count > 0; tries++)
        {
            int i = rng.Next(list.Count);
            var c = list[i]; list.RemoveAt(i);
            Vector3 w = TileToWorldPos(c.x, c.y);
            Vector3 head = w + Vector3.up * 1.6f;
            Vector3 vp = cam.WorldToViewportPoint(head);
            bool inView = vp.z > 0f && vp.x > -0.15f && vp.x < 1.15f && vp.y > -0.15f && vp.y < 1.15f;
            if (inView)
            {
                // inside the camera cone: only OK when a wall is in the way
                if (!Physics.Linecast(camPos, head, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore)) continue;
            }
            point = w;
            return true;
        }
        return false;
    }

    void BuildEmployee()
    {
        if (map == null) return;
        if (!addEmployeeEntity) { RemoveOldEmployees(); return; }
        RemoveOldEmployees();
        ClearEmployeeAssets();
        GameObject template = employeePrefab, loaded = null;
        if (template == null)
        {
            var ta = Resources.Load<TextAsset>(employeeResourceName);
            if (ta == null) { Debug.LogWarning("Employee entity: put the .glb in Assets/Resources as '" + employeeResourceName + ".bytes' (or assign Employee Prefab)."); return; }
            loaded = BackroomsGlb.Load(ta.bytes, new[] { "hair", "eye", "teeth", "glass" }, employeeAssets);   // hidden parts get no textures
            if (loaded == null) return;
            loaded.SetActive(false);
            template = loaded;
        }

        int[,] dist = ExitWalkDistances();                      // from the player's spawn
        var far = new List<Vector2Int>();
        Vector2Int farthest = spawn; int farD = -1;
        for (int x = 1; x < width - 1; x++)
            for (int z = 1; z < height - 1; z++)
            {
                int d = dist[x, z];
                if (d < 0 || map[x, z] != 0 || occupied[x, z]) continue;
                if (d > farD) { farD = d; farthest = new Vector2Int(x, z); }
                if (d >= employeeSpawnMinPathTiles) far.Add(new Vector2Int(x, z));
            }
        Vector2Int pick = far.Count > 0 ? far[rng.Next(far.Count)] : farthest;

        var go = new GameObject("Employee");
        // NOT a child of the level: the FOV culling manager caches renderer bounds at build time and would
        // hide a moving character for good (its stale bounds stay at the spawn point). Outside the level
        // root it is never culled.
        go.transform.position = transform.TransformPoint(TileCenter(pick.x, pick.y));
        go.transform.rotation = transform.rotation * Quaternion.Euler(0f, rng.Next(360), 0f);
        go.AddComponent<BackroomsEmployee>().Init(this, template, employeeHeightScale, employeeWidthScale, employeePatrolSpeed, employeeChaseSpeed, employeeSightRange, employeeLoseDistance, employeeStartDelay, employeeCatchDistance);

        if (loaded != null)   // the entity holds its own copy; drop the template (meshes/materials/textures stay shared)
        { if (Application.isPlaying) Destroy(loaded); else DestroyImmediate(loaded); }
    }

    // the employee lives outside the level root, so Generate() does not clear it: remove old ones here
    void RemoveOldEmployees()
    {
        foreach (var e in FindObjectsByType<BackroomsEmployee>(FindObjectsSortMode.None))
        {
            if (e == null || e.Level != this) continue;
            if (Application.isPlaying) Destroy(e.gameObject); else DestroyImmediate(e.gameObject);
        }
    }

    readonly List<Object> employeeAssets = new List<Object>();
    void ClearEmployeeAssets()
    {
        foreach (var o in employeeAssets)
            if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        employeeAssets.Clear();
    }
}
