using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - RED EXIT DOOR
//  One red door is mounted on a wall far (by walking distance) from the player's
//  spawn. The player has to find it and press E to finish the level (see RedExitDoor.cs).
//  Called from Generate() right after the normal wooden doors are built.
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Exit (Red Door)")]
    [Tooltip("Place a red door somewhere on the map. Opening it finishes the level.")]
    public bool addRedExitDoor = true;
    [Tooltip("The door is picked at random among this fraction of the farthest wall spots (0.05 = the very farthest 5%).")]
    [Range(0.02f, 0.6f)] public float exitFarthestFraction = 0.12f;
    [Tooltip("Strength of the red glow that makes the door visible down dark corridors.")]
    [Range(0f, 4f)] public float exitGlowIntensity = 1.6f;
    [Range(3f, 20f)] public float exitGlowRange = 9f;
    public string exitObjectiveText = "FIND THE RED DOOR";
    [Tooltip("Optional: scene name to offer ('M - main menu') on the level-complete screen. Must be in Build Settings.")]
    public string exitMenuSceneName = "";

    Vector2Int exitTile = new Vector2Int(-1, -1);   // floor tile in front of the red door (debug / gizmo use)

    // ---------------------------------------------------------------- placement
    struct ExitCandidate { public Vector2Int tile; public Vector2Int dir; public int dist; }

    int[,] ExitWalkDistances()
    {
        var dist = new int[width, height];
        for (int x = 0; x < width; x++) for (int z = 0; z < height; z++) dist[x, z] = -1;
        var q = new Queue<Vector2Int>();
        dist[spawn.x, spawn.y] = 0;
        q.Enqueue(spawn);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            for (int i = 0; i < 4; i++)
            {
                int nx = c.x + Dirs[i].x, nz = c.y + Dirs[i].y;
                if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                if (map[nx, nz] != 0 || dist[nx, nz] >= 0) continue;
                dist[nx, nz] = dist[c.x, c.y] + 1;
                q.Enqueue(new Vector2Int(nx, nz));
            }
        }
        return dist;
    }

    bool ExitNearOccupied(int x, int z, int r)
    {
        for (int dx = -r; dx <= r; dx++)
            for (int dz = -r; dz <= r; dz++)
            {
                int nx = x + dx, nz = z + dz;
                if (nx < 0 || nz < 0 || nx >= width || nz >= height) return true;
                if (occupied[nx, nz]) return true;
                if (IsOriginalHallGalleryTile(nx, nz)) return true;
            }
        return false;
    }

    List<ExitCandidate> FindExitCandidates(int[,] dist, bool strict)
    {
        var list = new List<ExitCandidate>();
        for (int x = 2; x < width - 2; x++)
            for (int z = 2; z < height - 2; z++)
            {
                int d = dist[x, z];
                if (d < 8) continue;                                  // never right next to the spawn
                if (map[x, z] != 0 || occupied[x, z]) continue;
                if (protectedTile[x, z] || IsOriginalHallGalleryTile(x, z)) continue;
                if (ExitNearOccupied(x, z, strict ? 1 : 0)) continue; // keep clear of pillars, door frames, furniture

                for (int i = 0; i < 4; i++)
                {
                    var dir = Dirs[i];
                    int wx = x + dir.x, wz = z + dir.y;
                    if (!IsWall(wx, wz) || protectedTile[wx, wz]) continue;

                    // the wall must be a flat run: wall tiles on both sides of the door tile
                    var side = new Vector2Int(-dir.y, dir.x);
                    if (!IsWall(wx + side.x, wz + side.y) || !IsWall(wx - side.x, wz - side.y)) continue;

                    // open floor in front of the door so the player can stand and see it
                    int fx = x - dir.x, fz = z - dir.y;
                    if (IsWall(fx, fz) || occupied[fx, fz]) continue;

                    list.Add(new ExitCandidate { tile = new Vector2Int(x, z), dir = dir, dist = d });
                }
            }
        return list;
    }

    // ---------------------------------------------------------------- build
    void BuildExitDoor()
    {
        exitTile = new Vector2Int(-1, -1);
        exitDir = Vector2Int.zero;
        exitWalkDist = null;
        if (!addRedExitDoor || map == null) return;

        int[,] dist = ExitWalkDistances();
        var cands = FindExitCandidates(dist, true);
        if (cands.Count == 0) cands = FindExitCandidates(dist, false);
        if (cands.Count == 0)
        {
            Debug.LogWarning("Red exit door: no free wall spot found on this map - level has no exit. Try a bigger map or another seed.");
            return;
        }

        cands.Sort((a, b) => b.dist.CompareTo(a.dist));
        int pool = Mathf.Clamp(Mathf.CeilToInt(cands.Count * exitFarthestFraction), 1, cands.Count);
        var pick = cands[rng.Next(pool)];
        exitTile = pick.tile;
        exitDir = pick.dir;
        exitWalkDist = dist;

        float dw = Mathf.Clamp(doorWidth, 0.9f, tileSize - 0.4f);
        float hgt = wallHeight * 0.75f;
        bool haveModel = EnsureDoorAssets();

        Material redMat = BuildExitRedMaterial(haveModel ? doorWoodMat : null);
        Material lightMat = BuildExitLightMaterial();

        Vector3 into = new Vector3(-pick.dir.x, 0f, -pick.dir.y);               // from the wall into the room
        Vector3 wallFace = TileCenter(pick.tile.x, pick.tile.y) + new Vector3(pick.dir.x, 0f, pick.dir.y) * (tileSize * 0.5f);
        float frameDepth = haveModel ? doorFrameSize.z : 0.12f;

        var root = new GameObject("RedExitDoor");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = wallFace + into * (frameDepth * 0.5f + 0.01f);
        root.transform.localRotation = Quaternion.LookRotation(into, Vector3.up);   // local +Z points into the room

        Transform hinge;
        Collider leafCol;

        if (haveModel)
        {
            float sx = dw / doorFrameSize.x, sy = hgt / doorFrameSize.y;

            var frame = new GameObject("Frame");
            frame.transform.SetParent(root.transform, false);
            frame.transform.localScale = new Vector3(sx, sy, 1f);
            frame.AddComponent<MeshFilter>().sharedMesh = doorFrameMesh;
            frame.AddComponent<MeshRenderer>().sharedMaterial = redMat;

            var h = new GameObject("Hinge");
            h.transform.SetParent(root.transform, false);
            h.transform.localPosition = new Vector3(doorHingeOffset.x * sx, doorHingeOffset.y * sy, doorHingeOffset.z);
            hinge = h.transform;

            var leaf = new GameObject("Leaf");
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localScale = new Vector3(sx, sy, 1f);
            leaf.AddComponent<MeshFilter>().sharedMesh = doorLeafMesh;
            leaf.AddComponent<MeshRenderer>().sharedMaterials = new[] { redMat, doorSteelMat };   // red leaf, steel hardware

            var lever = new GameObject("Levers");
            lever.transform.SetParent(hinge, false);
            lever.transform.localPosition = new Vector3(doorLeverPivot.x * sx, doorLeverPivot.y * sy, 0f);
            lever.transform.localScale = new Vector3((sx + sy) * 0.5f, (sx + sy) * 0.5f, 1f);
            lever.AddComponent<MeshFilter>().sharedMesh = doorLeverMesh;
            lever.AddComponent<MeshRenderer>().sharedMaterial = doorSteelMat;

            var bc = leaf.AddComponent<BoxCollider>();
            bc.center = new Vector3(doorLeafSize.x * 0.5f, doorLeafSize.y * 0.5f, 0f);
            bc.size = new Vector3(doorLeafSize.x, doorLeafSize.y, 0.07f);
            leafCol = bc;
        }
        else
        {
            // door model files missing: simple red slab hinged on one side
            var h = new GameObject("Hinge");
            h.transform.SetParent(root.transform, false);
            h.transform.localPosition = new Vector3(-dw * 0.5f, 0f, 0f);
            hinge = h.transform;

            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Leaf";
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = new Vector3(dw * 0.5f, hgt * 0.5f, 0f);
            leaf.transform.localScale = new Vector3(dw, hgt, 0.06f);
            leaf.GetComponent<MeshRenderer>().sharedMaterial = redMat;
            leafCol = leaf.GetComponent<BoxCollider>();
        }

        // bright "exit" light behind the door: visible when the door swings open
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "ExitLight";
        var qc = quad.GetComponent<Collider>();
        if (Application.isPlaying) Destroy(qc); else DestroyImmediate(qc);
        quad.transform.SetParent(root.transform, false);
        quad.transform.localPosition = new Vector3(0f, hgt * 0.5f, -frameDepth * 0.5f + 0.012f);
        quad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // Quad faces -Z; turn it toward the room
        quad.transform.localScale = new Vector3(dw, hgt, 1f);
        var qr = quad.GetComponent<MeshRenderer>();
        qr.sharedMaterial = lightMat;
        qr.shadowCastingMode = ShadowCastingMode.Off;
        qr.receiveShadows = false;

        // red glow in front of the door
        var lg = new GameObject("RedGlow");
        lg.transform.SetParent(root.transform, false);
        lg.transform.localPosition = new Vector3(0f, hgt * 0.8f, 0.9f);
        var glow = lg.AddComponent<Light>();
        glow.type = LightType.Point;
        BackroomsRP.InitLight(glow);
        glow.color = new Color(1f, 0.1f, 0.06f);
        glow.range = exitGlowRange;
        BackroomsRP.SetLightIntensity(glow, exitGlowIntensity);
        glow.shadows = LightShadows.None;

        var ctl = root.AddComponent<RedExitDoor>();
        ctl.level = this;
        ctl.hinge = hinge;
        ctl.leafCollider = leafCol;
        ctl.glow = glow;
        ctl.glowIntensity = exitGlowIntensity;
        ctl.openYaw = -doorOpenAngle;
        ctl.reach = Mathf.Max(doorInteractDistance, 2.2f);
        ctl.key = doorInteractKey;
        ctl.objectiveText = exitObjectiveText;
        ctl.menuSceneName = exitMenuSceneName;
    }

    // ---------------------------------------------------------------- materials
    Material BuildExitRedMaterial(Material woodSource)
    {
        Material m;
        if (woodSource != null) m = Own(new Material(woodSource));   // keeps the wood grain + normal map, tinted red below
        else m = Own(BackroomsRP.CreateLit());
        m.name = "Door_Red";
        BackroomsRP.SetBaseColor(m, new Color(0.85f, 0.03f, 0.03f, 1f));
        BackroomsRP.SetEmission(m, new Color(0.22f, 0.0f, 0.0f), 1f);   // faint self-glow so it reads in the dark
        BackroomsRP.SetMetallic(m, 0f);
        return m;
    }

    Material BuildExitLightMaterial()
    {
        return Own(BackroomsRP.CreateUnlit(Color.white, 1f, "Exit_Light"));
    }
}
