using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  BackroomsLevel0 - SET PIECES
//
//  Hand-built landmark spaces that are carved into SOLID wall mass after the
//  normal layout has been generated, so they can never break existing halls:
//
//    1. Twin Stairs   - two narrow side-by-side stair corridors that descend
//                       into an underground hall.
//    2. Sunken Hall   - a wide staircase down into a very tall, dark pit hall
//                       with columns and a lonely sofa.
//    3. Squeeze Tunnel- a corridor that gets narrower and lower, then turns
//                       into a narrow staircase leading to a tiny closet room.
//    4. Tall Hall     - one huge empty chamber whose ceiling sits far above the
//                       normal level, with full-height columns and pendant lamps.
//
//  Every piece has exactly one doorway, on the edge of an ordinary floor tile.
//  Local frame used by the builders:
//      u = direction of travel into the structure (away from the entrance tile)
//      v = sideways
//      y = height, 0 = the normal upper floor
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Set Pieces (stairs, sunken hall, tunnels, tall hall)")]
    [Tooltip("Master switch. Set pieces are only placed inside solid wall mass.")]
    public bool generateSetPieces = true;
    [Tooltip("Two narrow stair corridors side by side that lead down into an underground hall.")]
    [Min(0)] public int twinStairCount = 2;
    [Tooltip("A wide staircase down into a tall sunken hall.")]
    [Min(0)] public int sunkenHallCount = 1;
    [Tooltip("A corridor that narrows and lowers, ending in narrow stairs down to a tiny room.")]
    [Min(0)] public int squeezeTunnelCount = 2;
    [Tooltip("Minimum distance (in tiles) between two set-piece entrances, when space allows.")]
    [Min(0)] public int setPieceMinSpacing = 24;

    [Header("Set Piece Tuning")]
    [Tooltip("Total drop of the twin stairs, in metres.")]
    [Min(1f)] public float stairDepth = 3f;
    [Range(0.12f, 0.24f)] public float stairStepRise = 0.18f;
    [Tooltip("Horizontal length of the twin stairs, in tiles.")]
    [Range(1, 3)] public int stairLengthTiles = 2;
    [Range(0.9f, 1.6f)] public float narrowCorridorWidth = 1.25f;
    [Range(0.2f, 1f)] public float stairDividerThickness = 0.4f;
    [Tooltip("Headroom above the stair nosing line. Also the ceiling height of the underground hall.")]
    [Range(2.2f, 3f)] public float stairHeadroom = 2.6f;
    [Range(2, 5)] public int underHallLengthTiles = 3;
    [Tooltip("Odd numbers only (even values are rounded up).")]
    [Range(3, 7)] public int underHallWidthTiles = 3;
    [Range(1f, 3f)] public float sunkenDepth = 1.8f;
    [Range(3, 9)] public int sunkenHallLengthTiles = 5;
    [Tooltip("Odd numbers only (even values are rounded up).")]
    [Range(3, 9)] public int sunkenHallWidthTiles = 5;
    [Range(3, 12)] public int squeezeMinTiles = 6;
    [Range(3, 12)] public int squeezeMaxTiles = 9;
    [Range(0.9f, 1.6f)] public float squeezeEndWidth = 1.2f;
    [Range(2f, 2.8f)] public float squeezeEndHeight = 2.3f;
    [Tooltip("Drop of the staircase at the end of the squeeze tunnel, in metres.")]
    [Min(1f)] public float squeezeDepth = 2.4f;
    [Tooltip("Adds an invisible smooth ramp over every staircase so the player glides up and down instead of bouncing on each step.")]
    public bool smoothStairColliders = true;
    [Tooltip("Optional custom material for stairwell concrete. Leave empty for the built-in one.")]
    public Material concreteMaterial;

    [Header("Tall Hall")]
    [Tooltip("One immense chamber with a ceiling far above the normal 3 m level.")]
    [Min(0)] public int tallHallCount = 1;
    [Tooltip("Ceiling height of the tall hall, in metres.")]
    [Range(6f, 30f)] public float tallHallHeight = 12f;
    [Tooltip("Length of the hall in tiles, measured in from the entrance.")]
    [Range(3, 12)] public int tallHallLengthTiles = 6;
    [Tooltip("Width of the hall in tiles. Odd numbers only (even values are rounded up).")]
    [Range(3, 11)] public int tallHallWidthTiles = 5;
    [Tooltip("Thickness of the tall hall walls in metres. Real thickness seals their bases and stops lamp light and shadows leaking through.")]
    [Range(0.15f, 0.9f)] public float tallHallWallThickness = 0.45f;

    [Header("Tall Hall Lamp Model")]
    [Tooltip("Optional prefab for the hanging lamps in the tall hall. Leave empty to use the built-in panel. Each lamp is a separate object under 'TallHall_Lamps' in the hierarchy. Pivot should sit at the cable end, +X along the hall. The cable and point light are still generated separately.")]
    public GameObject tallHallLampModel;

    // ---------------- internal state ----------------

    const int SubWall = 0, SubCarpet = 1, SubCeiling = 2, SubLamp = 3, SubFurniture = 4, SubConcrete = 5;
    const int SubmeshCount = 6;
    const int KindTwinStairs = 0, KindSunkenHall = 1, KindSqueeze = 2, KindTallHall = 3;
    const int SqueezeStairTiles = 2;

    bool[,] setPieceReserved;
    float furnitureYOffset;
    readonly HashSet<int> openEdges = new HashSet<int>();
    readonly List<Vector2Int> setPieceAnchors = new List<Vector2Int>();
    struct TallHallLampSpot { public Vector3 pos; public Quaternion rot; }
    readonly List<TallHallLampSpot> tallHallLampSpots = new List<TallHallLampSpot>();

    int EdgeKey(int x, int z, int d) => (x * height + z) * 4 + d;

    Vector2Int TileAt(Vector2Int e, int d, int a, int b)
    {
        return e + Dirs[d] * a + Dirs[(d + 1) % 4] * b;
    }

    // ------------------------------------------------------------------
    //  Mesh builder for one set piece (local u/v/y -> generator space)
    // ------------------------------------------------------------------
    sealed class SetPieceBuilder
    {
        public readonly Vector3 U, V;
        public readonly CustomMeshHolder[] holders = new CustomMeshHolder[SubmeshCount];
        readonly Vector3 origin;
        readonly float ts, wallH;

        public SetPieceBuilder(Vector2Int anchor, Vector3 origin, Vector3 u, Vector3 v, float tileSize, float wallHeight)
        {
            this.origin = origin;
            U = u; V = v;
            ts = tileSize; wallH = wallHeight;
            for (int i = 0; i < holders.Length; i++)
                holders[i] = new CustomMeshHolder { tile = anchor, submesh = i };
        }

        public Vector3 P(float u, float v, float y)
        {
            return origin + U * u + V * v + Vector3.up * y;
        }

        Vector2 UV(Vector3 p, Vector3 n, int sub)
        {
            if (Mathf.Abs(n.y) > 0.5f)
            {
                float k = sub == SubCarpet ? 0.25f : 1f;
                return new Vector2(p.x, p.z) * (k / ts);
            }
            Vector3 t = new Vector3(-n.z, 0f, n.x).normalized;
            return new Vector2(Vector3.Dot(p, t) / ts, p.y / wallH);
        }

        // a,b,c,d must go around the quad in order. The front face looks along 'normal'.
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            normal = normal.normalized;
            var h = holders[sub];
            int i = h.verts.Count;
            h.verts.Add(a); h.verts.Add(b); h.verts.Add(c); h.verts.Add(d);
            h.uvs.Add(UV(a, normal, sub)); h.uvs.Add(UV(b, normal, sub));
            h.uvs.Add(UV(c, normal, sub)); h.uvs.Add(UV(d, normal, sub));
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;
            if (flip)
            {
                h.tris.Add(i); h.tris.Add(i + 2); h.tris.Add(i + 1);
                h.tris.Add(i); h.tris.Add(i + 3); h.tris.Add(i + 2);
            }
            else
            {
                h.tris.Add(i); h.tris.Add(i + 1); h.tris.Add(i + 2);
                h.tris.Add(i); h.tris.Add(i + 2); h.tris.Add(i + 3);
            }
        }

        // Same, but the front face is the side where the 'inside' point is.
        public void QuadIn(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(n, inside - a) < 0f) n = -n;
            Quad(sub, a, b, c, d, n);
        }

        // Free-standing box (column). Five outward faces, bottom is never seen.
        public void SolidBox(int sub, float u0, float u1, float v0, float v1, float y0, float y1)
        {
            Quad(sub, P(u1, v0, y0), P(u1, v1, y0), P(u1, v1, y1), P(u1, v0, y1), U);
            Quad(sub, P(u0, v0, y0), P(u0, v1, y0), P(u0, v1, y1), P(u0, v0, y1), -U);
            Quad(sub, P(u0, v1, y0), P(u1, v1, y0), P(u1, v1, y1), P(u0, v1, y1), V);
            Quad(sub, P(u0, v0, y0), P(u1, v0, y0), P(u1, v0, y1), P(u0, v0, y1), -V);
            Quad(sub, P(u0, v0, y1), P(u1, v0, y1), P(u1, v1, y1), P(u0, v1, y1), Vector3.up);
        }

        // Thick wall slab running along U. No end caps: the ends are meant to
        // be buried in adjoining walls, while the long faces stay visible.
        public void WallSlabU(int sub, float u0, float u1, float v0, float v1, float y0, float y1)
        {
            Quad(sub, P(u0, v0, y0), P(u1, v0, y0), P(u1, v0, y1), P(u0, v0, y1), -V);
            Quad(sub, P(u0, v1, y0), P(u1, v1, y0), P(u1, v1, y1), P(u0, v1, y1), V);
            Quad(sub, P(u0, v0, y0), P(u1, v0, y0), P(u1, v1, y0), P(u0, v1, y0), Vector3.down);
            Quad(sub, P(u0, v0, y1), P(u1, v0, y1), P(u1, v1, y1), P(u0, v1, y1), Vector3.up);
        }

        // Thick wall slab running along V. No end caps, same as above.
        public void WallSlabV(int sub, float u0, float u1, float v0, float v1, float y0, float y1)
        {
            Quad(sub, P(u0, v0, y0), P(u0, v1, y0), P(u0, v1, y1), P(u0, v0, y1), -U);
            Quad(sub, P(u1, v0, y0), P(u1, v1, y0), P(u1, v1, y1), P(u1, v0, y1), U);
            Quad(sub, P(u0, v0, y0), P(u1, v0, y0), P(u1, v1, y0), P(u0, v1, y0), Vector3.down);
            Quad(sub, P(u0, v0, y1), P(u1, v0, y1), P(u1, v1, y1), P(u0, v1, y1), Vector3.up);
        }
    }

    SetPieceBuilder NewSetPieceBuilder(Vector2Int e, int d)
    {
        Vector2Int u = Dirs[d], v = Dirs[(d + 1) % 4];
        Vector3 U = new Vector3(u.x, 0f, u.y), V = new Vector3(v.x, 0f, v.y);
        // origin = middle of the edge between the entrance tile and the first footprint tile
        Vector3 origin = TileCenter(e.x, e.y) + U * (tileSize * 0.5f);
        return new SetPieceBuilder(e + u, origin, U, V, tileSize, wallHeight);
    }

    void FinishSetPiece(SetPieceBuilder sp)
    {
        for (int i = 0; i < sp.holders.Length; i++)
            if (sp.holders[i].verts.Count > 0) customMeshes.Add(sp.holders[i]);
    }

    // ---- small face helpers (axis aligned, explicit normals) ----

    void SPFaceU(SetPieceBuilder sp, int sub, float u, float va, float vb, float y0, float y1, Vector3 normal)
    {
        if (vb - va < 0.01f || y1 - y0 < 0.01f) return;
        sp.Quad(sub, sp.P(u, va, y0), sp.P(u, vb, y0), sp.P(u, vb, y1), sp.P(u, va, y1), normal);
    }

    void SPFaceV(SetPieceBuilder sp, int sub, float v, float ua, float ub, float y0, float y1, Vector3 normal)
    {
        if (ub - ua < 0.01f || y1 - y0 < 0.01f) return;
        sp.Quad(sub, sp.P(ua, v, y0), sp.P(ub, v, y0), sp.P(ub, v, y1), sp.P(ua, v, y1), normal);
    }

    void SPFloor(SetPieceBuilder sp, int sub, float u0, float u1, float v0, float v1, float y, bool facingUp)
    {
        sp.Quad(sub, sp.P(u0, v0, y), sp.P(u1, v0, y), sp.P(u1, v1, y), sp.P(u0, v1, y),
            facingUp ? Vector3.up : Vector3.down);
    }

    // Fluorescent panel + its real light. 'slope' = how fast the ceiling drops along +u (0 when flat).
    void SPCeilingLamp(SetPieceBuilder sp, float u, float v, float yCeil, float slope, float rangeMul)
    {
        Vector3 c = sp.P(u, v, yCeil - 0.025f);
        Vector3 along = (sp.U + Vector3.up * (-slope)).normalized;
        Vector3 across = sp.V;
        sp.QuadIn(SubLamp,
            c - along * 0.42f - across * 0.12f, c + along * 0.42f - across * 0.12f,
            c + along * 0.42f + across * 0.12f, c - along * 0.42f + across * 0.12f,
            c + Vector3.down);
        AddLight(sp.P(u, v, yCeil - 0.18f), rangeMul);
    }

    // Invisible smooth ramp over a staircase (corners given in order around the quad).
    void CreateRampCollider(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        if (!smoothStairColliders) return;
        var go = new GameObject("SetPiece_StairRamp");
        go.transform.SetParent(transform, false);
        var mesh = new Mesh();
        mesh.vertices = new[] { a, b, c, d };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }; // double sided
        mesh.RecalculateBounds();
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    // ------------------------------------------------------------------
    //  Generic staircase flight, descending along +u.
    //  Step i has its tread at yTop-(i+1)*rise. The nosing line runs from
    //  (u0, yTop) down to (u0+steps*run, yTop-steps*rise).
    // ------------------------------------------------------------------
    void SPFlight(SetPieceBuilder sp, float v0, float v1, float u0, int steps, float run, float rise, float yTop,
        float headroom, bool slopedCeiling, float flatTop, bool sideWalls,
        int treadSub, int riserSub, int wallSub, int ceilSub)
    {
        float s = rise / run;
        float length = steps * run;

        for (int i = 0; i < steps; i++)
        {
            float ua = u0 + i * run, ub = ua + run;
            float yHi = yTop - i * rise;
            float yLo = yTop - (i + 1) * rise;

            sp.Quad(treadSub, sp.P(ua, v0, yLo), sp.P(ub, v0, yLo), sp.P(ub, v1, yLo), sp.P(ua, v1, yLo), Vector3.up);
            // the riser is exposed on the downhill side, so it faces +u
            sp.Quad(riserSub, sp.P(ua, v0, yLo), sp.P(ua, v1, yLo), sp.P(ua, v1, yHi), sp.P(ua, v0, yHi), sp.U);

            if (sideWalls)
            {
                float tA = slopedCeiling ? yTop + headroom - s * (ua - u0) : flatTop;
                float tB = slopedCeiling ? yTop + headroom - s * (ub - u0) : flatTop;
                sp.Quad(wallSub, sp.P(ua, v0, yLo), sp.P(ub, v0, yLo), sp.P(ub, v0, tB), sp.P(ua, v0, tA), sp.V);
                sp.Quad(wallSub, sp.P(ua, v1, yLo), sp.P(ub, v1, yLo), sp.P(ub, v1, tB), sp.P(ua, v1, tA), -sp.V);
            }
        }

        if (slopedCeiling)
        {
            float yc0 = yTop + headroom;
            float yc1 = yc0 - s * length;
            sp.QuadIn(ceilSub,
                sp.P(u0, v0, yc0), sp.P(u0 + length, v0, yc1), sp.P(u0 + length, v1, yc1), sp.P(u0, v1, yc0),
                sp.P(u0 + length * 0.5f, (v0 + v1) * 0.5f, (yc0 + yc1) * 0.5f - 1f));
        }

        float yEnd = yTop - steps * rise;
        CreateRampCollider(
            sp.P(u0, v0, yTop - 0.02f), sp.P(u0 + length, v0, yEnd - 0.02f),
            sp.P(u0 + length, v1, yEnd - 0.02f), sp.P(u0, v1, yTop - 0.02f));
    }

    // ------------------------------------------------------------------
    //  Placement
    // ------------------------------------------------------------------

    void AddSetPieces()
    {
        openEdges.Clear();
        setPieceAnchors.Clear();
        tallHallLampSpots.Clear();
        furnitureYOffset = 0f;
        setPieceReserved = new bool[width, height];
        if (!generateSetPieces) return;

        underHallWidthTiles = Mathf.Max(3, underHallWidthTiles) | 1;
        sunkenHallWidthTiles = Mathf.Max(3, sunkenHallWidthTiles) | 1;
        tallHallWidthTiles = Mathf.Max(3, tallHallWidthTiles) | 1;
        squeezeMaxTiles = Mathf.Max(squeezeMinTiles, squeezeMaxTiles);

        for (int i = 0; i < tallHallCount; i++) PlaceSetPiece(KindTallHall);
        for (int i = 0; i < twinStairCount; i++) PlaceSetPiece(KindTwinStairs);
        for (int i = 0; i < sunkenHallCount; i++) PlaceSetPiece(KindSunkenHall);
        for (int i = 0; i < squeezeTunnelCount; i++) PlaceSetPiece(KindSqueeze);
    }

    void SunkenStairs(out int steps, out float rise, out float run)
    {
        float depth = Mathf.Max(0.5f, sunkenDepth);
        steps = Mathf.Max(3, Mathf.RoundToInt(depth / Mathf.Max(0.05f, stairStepRise)));
        rise = depth / steps;
        run = rise * 2.2f;
    }

    bool PlaceSetPiece(int kind)
    {
        int len, wid, taper = 0;
        switch (kind)
        {
            case KindTwinStairs:
                len = stairLengthTiles + underHallLengthTiles;
                wid = underHallWidthTiles;
                break;
            case KindSunkenHall:
            {
                SunkenStairs(out int steps, out float rise, out float run);
                len = Mathf.Max(sunkenHallLengthTiles, Mathf.CeilToInt(steps * run / tileSize) + 2);
                wid = sunkenHallWidthTiles;
                break;
            }
            case KindTallHall:
                len = Mathf.Max(3, tallHallLengthTiles);
                wid = tallHallWidthTiles;
                break;
            default:
                taper = rng.Next(squeezeMinTiles, squeezeMaxTiles + 1);
                len = taper + SqueezeStairTiles + 1;
                wid = 1;
                break;
        }

        // every floor tile that has a big enough block of solid wall right behind it
        var all = new List<Vector3Int>();
        var spaced = new List<Vector3Int>();
        for (int x = 2; x < width - 2; x++)
            for (int z = 2; z < height - 2; z++)
            {
                if (map[x, z] != 0 || occupied[x, z]) continue;
                for (int d = 0; d < 4; d++)
                {
                    if (!FootprintFree(x, z, d, len, wid)) continue;
                    var c = new Vector3Int(x, z, d);
                    all.Add(c);
                    if (FarFromAnchors(x, z)) spaced.Add(c);
                }
            }

        if (all.Count == 0)
        {
            Debug.LogWarning("BackroomsLevel0: no solid space left for a set piece (kind " + kind +
                             "). Use a bigger map, fewer rooms, or lower the set piece counts / sizes.");
            return false;
        }

        var pool = spaced.Count > 0 ? spaced : all;
        Vector3Int pick = pool[rng.Next(pool.Count)];
        Vector2Int e = new Vector2Int(pick.x, pick.y);
        int dir = pick.z;

        // reserve the footprint and open the doorway
        Vector2Int u = Dirs[dir], v = Dirs[(dir + 1) % 4];
        int halfW = wid / 2;
        for (int a = 1; a <= len; a++)
            for (int b = -halfW; b <= halfW; b++)
                setPieceReserved[e.x + u.x * a + v.x * b, e.y + u.y * a + v.y * b] = true;
        openEdges.Add(EdgeKey(e.x, e.y, dir));
        occupied[e.x, e.y] = true; // no lamp / lintel / furniture on the doorway tile
        setPieceAnchors.Add(e);

        switch (kind)
        {
            case KindTwinStairs: BuildTwinStairs(e, dir, wid); break;
            case KindSunkenHall: BuildSunkenHall(e, dir, len, wid); break;
            case KindTallHall: BuildTallHall(e, dir, len, wid); break;
            default: BuildSqueezeTunnel(e, dir, taper); break;
        }
        return true;
    }

    bool FootprintFree(int x, int z, int d, int len, int wid)
    {
        Vector2Int u = Dirs[d], v = Dirs[(d + 1) % 4];
        int halfW = wid / 2;
        for (int a = 1; a <= len; a++)
            for (int b = -halfW; b <= halfW; b++)
            {
                int tx = x + u.x * a + v.x * b, tz = z + u.y * a + v.y * b;
                if (tx < 1 || tz < 1 || tx >= width - 1 || tz >= height - 1) return false;
                if (map[tx, tz] != 1 || setPieceReserved[tx, tz] || protectedTile[tx, tz]) return false;
            }
        return true;
    }

    bool FarFromAnchors(int x, int z)
    {
        long minSq = (long)setPieceMinSpacing * setPieceMinSpacing;
        for (int i = 0; i < setPieceAnchors.Count; i++)
        {
            long dx = setPieceAnchors[i].x - x, dz = setPieceAnchors[i].y - z;
            if (dx * dx + dz * dz < minSq) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------
    //  1) TWIN STAIRS
    // ------------------------------------------------------------------
    void BuildTwinStairs(Vector2Int e, int d, int wid)
    {
        float ts = tileSize;
        var sp = NewSetPieceBuilder(e, d);

        float depth = Mathf.Max(1f, stairDepth);
        int steps = Mathf.Max(2, Mathf.RoundToInt(depth / Mathf.Max(0.05f, stairStepRise)));
        float rise = depth / steps;
        float L = stairLengthTiles * ts;
        float run = L / steps;
        float slope = rise / run;
        float H = Mathf.Min(stairHeadroom, wallHeight);

        // two corridors + a thin divider fill exactly one tile of width
        float div = Mathf.Clamp(stairDividerThickness, 0.2f, ts * 0.5f);
        float w = Mathf.Min(narrowCorridorWidth, (ts - div - 0.1f) * 0.5f);
        float outer = (ts - div - 2f * w) * 0.5f;
        float half = ts * 0.5f;
        float lv0 = -half + outer, lv1 = -div * 0.5f;
        float rv0 = div * 0.5f, rv1 = half - outer;

        // doorway face (looks back at the landing tile): jambs, divider, lintels
        SPFaceU(sp, SubWall, 0f, -half, lv0, 0f, wallHeight, -sp.U);
        SPFaceU(sp, SubWall, 0f, lv1, rv0, 0f, wallHeight, -sp.U);
        SPFaceU(sp, SubWall, 0f, rv1, half, 0f, wallHeight, -sp.U);
        if (H < wallHeight - 0.01f)
        {
            SPFaceU(sp, SubWall, 0f, lv0, lv1, H, wallHeight, -sp.U);
            SPFaceU(sp, SubWall, 0f, rv0, rv1, H, wallHeight, -sp.U);
        }

        SPFlight(sp, lv0, lv1, 0f, steps, run, rise, 0f, H, true, 0f, true, SubConcrete, SubConcrete, SubConcrete, SubConcrete);
        SPFlight(sp, rv0, rv1, 0f, steps, run, rise, 0f, H, true, 0f, true, SubConcrete, SubConcrete, SubConcrete, SubConcrete);

        float lampU = L * 0.45f;
        float lampY = H - slope * lampU;
        SPCeilingLamp(sp, lampU, (lv0 + lv1) * 0.5f, lampY, slope, 0.8f);
        SPCeilingLamp(sp, lampU, (rv0 + rv1) * 0.5f, lampY, slope, 0.8f);

        // underground hall at the bottom
        float hu0 = L, hu1 = L + underHallLengthTiles * ts;
        float hw = wid * ts * 0.5f;
        float yF = -depth, yC = -depth + H;

        SPFloor(sp, SubCarpet, hu0, hu1, -hw, hw, yF, true);
        SPFloor(sp, SubCeiling, hu0, hu1, -hw, hw, yC, false);
        SPFaceU(sp, SubWall, hu1, -hw, hw, yF, yC, -sp.U);
        SPFaceV(sp, SubWall, -hw, hu0, hu1, yF, yC, sp.V);
        SPFaceV(sp, SubWall, hw, hu0, hu1, yF, yC, -sp.V);
        SPFaceU(sp, SubWall, hu0, -hw, lv0, yF, yC, sp.U);
        SPFaceU(sp, SubWall, hu0, lv1, rv0, yF, yC, sp.U);
        SPFaceU(sp, SubWall, hu0, rv1, hw, yF, yC, sp.U);

        float cs = ts * 0.14f;
        float cu = (hu0 + hu1) * 0.5f;
        foreach (float cv in new[] { -hw * 0.55f, hw * 0.55f })
            sp.SolidBox(SubWall, cu - cs, cu + cs, cv - cs, cv + cs, yF, yC);

        SPCeilingLamp(sp, hu0 + ts * 0.5f, 0f, yC, 0f, 1.1f);
        SPCeilingLamp(sp, hu1 - ts * 0.5f, 0f, yC, 0f, 1.1f);

        int a = stairLengthTiles + (underHallLengthTiles + 1) / 2;
        furnitureYOffset = yF;
        AddTable(TileAt(e, d, a, 0), rng.Next(2) == 0);
        furnitureYOffset = 0f;

        FinishSetPiece(sp);
    }

    // ------------------------------------------------------------------
    //  2) SUNKEN HALL
    // ------------------------------------------------------------------
    void BuildSunkenHall(Vector2Int e, int d, int len, int wid)
    {
        float ts = tileSize, half = ts * 0.5f;
        var sp = NewSetPieceBuilder(e, d);

        SunkenStairs(out int steps, out float rise, out float run);
        float depth = steps * rise;
        float Ls = steps * run;
        float hw = wid * ts * 0.5f;
        float Lh = len * ts;
        float yF = -depth, top = wallHeight;

        // wide carpeted staircase, full width of the hall, open ceiling height = normal ceiling
        SPFlight(sp, -hw, hw, 0f, steps, run, rise, 0f, 0f, false, top, true, SubCarpet, SubCarpet, SubWall, SubCeiling);

        // front wall around the one-tile doorway
        SPFaceU(sp, SubWall, 0f, -hw, -half, 0f, top, sp.U);
        SPFaceU(sp, SubWall, 0f, half, hw, 0f, top, sp.U);

        // pit
        SPFloor(sp, SubCarpet, Ls, Lh, -hw, hw, yF, true);
        SPFaceV(sp, SubWall, -hw, Ls, Lh, yF, top, sp.V);
        SPFaceV(sp, SubWall, hw, Ls, Lh, yF, top, -sp.V);
        SPFaceU(sp, SubWall, Lh, -hw, hw, yF, top, -sp.U);
        SPFloor(sp, SubCeiling, 0f, Lh, -hw, hw, top, false);

        // two rows of tall columns
        float cs = ts * 0.14f;
        for (float cu = Ls + ts * 1.5f; cu <= Lh - ts; cu += ts * 2f)
            foreach (float cv in new[] { -hw * 0.5f, hw * 0.5f })
                sp.SolidBox(SubWall, cu - cs, cu + cs, cv - cs, cv + cs, yF, top);

        // three lamps far above the floor, so give them a long reach
        for (int k = 1; k <= 3; k++)
            SPCeilingLamp(sp, Ls + (Lh - Ls) * (k / 4f), 0f, top, 0f, 1.7f);

        // a lonely sofa in the middle of the pit
        int a = Mathf.Clamp(Mathf.FloorToInt((Ls + Lh) * 0.5f / ts) + 1, 1, len);
        furnitureYOffset = yF;
        AddSofa(TileAt(e, d, a, 0), rng.Next(2) == 0);
        furnitureYOffset = 0f;

        FinishSetPiece(sp);
    }

    // ------------------------------------------------------------------
    //  3) SQUEEZE TUNNEL  (taper -> narrow stairs -> tiny closet)
    // ------------------------------------------------------------------
    void BuildSqueezeTunnel(Vector2Int e, int d, int taper)
    {
        float ts = tileSize, half = ts * 0.5f;
        var sp = NewSetPieceBuilder(e, d);

        float Lc = taper * ts;
        float w1 = Mathf.Clamp(squeezeEndWidth, 0.9f, ts - 0.3f);
        float h1 = Mathf.Clamp(squeezeEndHeight, 2f, wallHeight);
        float taperSlope = (wallHeight - h1) / Lc;

        // tapering corridor: full tile wide and full height at the door, w1 x h1 at the far end
        Vector3 inside = sp.P(Lc * 0.5f, 0f, 1f);
        sp.QuadIn(SubCarpet, sp.P(0f, -half, 0f), sp.P(Lc, -w1 * 0.5f, 0f), sp.P(Lc, w1 * 0.5f, 0f), sp.P(0f, half, 0f), inside);
        sp.QuadIn(SubCeiling, sp.P(0f, -half, wallHeight), sp.P(Lc, -w1 * 0.5f, h1), sp.P(Lc, w1 * 0.5f, h1), sp.P(0f, half, wallHeight), inside);
        sp.QuadIn(SubWall, sp.P(0f, -half, 0f), sp.P(Lc, -w1 * 0.5f, 0f), sp.P(Lc, -w1 * 0.5f, h1), sp.P(0f, -half, wallHeight), inside);
        sp.QuadIn(SubWall, sp.P(0f, half, 0f), sp.P(Lc, w1 * 0.5f, 0f), sp.P(Lc, w1 * 0.5f, h1), sp.P(0f, half, wallHeight), inside);

        // narrow staircase continues straight on, same cross-section
        float depth = Mathf.Max(1f, squeezeDepth);
        int steps = Mathf.Max(2, Mathf.RoundToInt(depth / Mathf.Max(0.05f, stairStepRise)));
        float rise = depth / steps;
        float L2 = SqueezeStairTiles * ts;
        float run = L2 / steps;
        float slope = rise / run;
        SPFlight(sp, -w1 * 0.5f, w1 * 0.5f, Lc, steps, run, rise, 0f, h1, true, 0f, true,
            SubConcrete, SubConcrete, SubConcrete, SubConcrete);

        // tiny closet at the bottom
        float ru0 = Lc + L2, ru1 = ru0 + ts;
        float yF = -depth, yC = -depth + h1;
        SPFloor(sp, SubCarpet, ru0, ru1, -half, half, yF, true);
        SPFloor(sp, SubCeiling, ru0, ru1, -half, half, yC, false);
        SPFaceU(sp, SubWall, ru1, -half, half, yF, yC, -sp.U);
        SPFaceV(sp, SubWall, -half, ru0, ru1, yF, yC, sp.V);
        SPFaceV(sp, SubWall, half, ru0, ru1, yF, yC, -sp.V);
        SPFaceU(sp, SubWall, ru0, -half, -w1 * 0.5f, yF, yC, sp.U);
        SPFaceU(sp, SubWall, ru0, w1 * 0.5f, half, yF, yC, sp.U);

        // lights: two in the taper, one on the stairs, one in the closet
        foreach (float lu in new[] { Lc * 0.3f, Lc * 0.7f })
            SPCeilingLamp(sp, lu, 0f, wallHeight - taperSlope * lu, taperSlope, 0.9f);
        float su = L2 * 0.5f;
        SPCeilingLamp(sp, Lc + su, 0f, h1 - slope * su, slope, 0.8f);
        SPCeilingLamp(sp, (ru0 + ru1) * 0.5f, 0f, yC, 0f, 1f);

        FinishSetPiece(sp);
    }

    // ------------------------------------------------------------------
    //  4) TALL HALL  (one enormous chamber under a distant ceiling)
    // ------------------------------------------------------------------
    void BuildTallHall(Vector2Int e, int d, int len, int wid)
    {
        float ts = tileSize, half = ts * 0.5f;
        var sp = NewSetPieceBuilder(e, d);

        float H = Mathf.Clamp(tallHallHeight, wallHeight + 3f, 60f);
        float hw = wid * ts * 0.5f;
        float L = len * ts;
        float doorTop = Mathf.Min(wallHeight * 0.85f, H - 1f);

        // Floor, and the ceiling far overhead.
        SPFloor(sp, SubCarpet, 0f, L, -hw, hw, 0f, true);
        SPFloor(sp, SubCeiling, 0f, L, -hw, hw, H, false);

        // Real wall thickness. It sits just inside the reserved footprint so it
        // can never z-fight with the smooth wall faces of the surrounding chunks.
        // The slabs also reach below the floor, which seals the base and stops
        // lamp light from leaking out under the walls.
        const float wallInset = 0.01f;
        float wallT = Mathf.Clamp(tallHallWallThickness, 0.15f, Mathf.Min(hw * 0.2f, 1.5f));
        float outer = hw - wallInset;
        float inner = outer - wallT;
        const float wallBase = -0.5f;

        sp.WallSlabU(SubWall, 0f, L, -outer, -inner, wallBase, H);    // left wall
        sp.WallSlabU(SubWall, 0f, L, inner, outer, wallBase, H);      // right wall
        sp.WallSlabV(SubWall, L - wallInset - wallT, L - wallInset, -outer, outer, wallBase, H); // back wall

        // Entrance wall either side of the one-tile doorway, facing into the hall.
        sp.WallSlabV(SubWall, 0f, wallT, -outer, -half, wallBase, H);
        sp.WallSlabV(SubWall, 0f, wallT, half, outer, wallBase, H);
        // Close the exposed wing ends with real door-reveal faces.
        SPFaceV(sp, SubWall, -half, 0f, wallT, wallBase, H, sp.V);
        SPFaceV(sp, SubWall, half, 0f, wallT, wallBase, H, -sp.V);

        // Thick lintel with a visible underside, carrying the wall over the
        // doorway all the way up to the high ceiling.
        sp.WallSlabV(SubWall, 0f, wallT, -half, half, doorTop, H);

        // Two rows of full-height columns.
        float cs = ts * 0.16f;
        for (float cu = ts * 1.5f; cu <= L - ts; cu += ts * 2f)
            foreach (float cv in new[] { -hw + ts * 0.9f, hw - ts * 0.9f })
                sp.SolidBox(SubWall, cu - cs, cu + cs, cv - cs, cv + cs, 0f, H);

        // Fluorescent panels hanging on long cables, so the height reads even
        // though the ceiling itself stays in the dark. The panels themselves are
        // separate objects (see BuildTallHallLampObjects) so their models can be
        // replaced in the hierarchy.
        float lampY = Mathf.Clamp(H * 0.42f, wallHeight + 0.4f, H - 1.2f);
        for (int k = 1; k <= 3; k++)
        {
            float lu = L * (k / 4f);
            sp.SolidBox(SubConcrete, lu - 0.03f, lu + 0.03f, -0.03f, 0.03f, lampY, H);
            AddLight(sp.P(lu, 0f, lampY - 0.18f), 2f);
            tallHallLampSpots.Add(new TallHallLampSpot
            {
                pos = sp.P(lu, 0f, lampY),
                rot = Quaternion.LookRotation(sp.V, Vector3.up)
            });
        }

        FinishSetPiece(sp);
    }

    // ------------------------------------------------------------------
    //  Replaceable tall-hall lamps (one object per hanging pendant)
    // ------------------------------------------------------------------
    void BuildTallHallLampObjects()
    {
        if (tallHallLampSpots.Count == 0) return;

        var root = new GameObject("TallHall_Lamps");
        root.transform.SetParent(transform, false);

        Mesh panelMesh = null;
        for (int i = 0; i < tallHallLampSpots.Count; i++)
        {
            var spot = tallHallLampSpots[i];
            if (tallHallLampModel != null)
            {
                var model = Instantiate(tallHallLampModel, root.transform, false);
                model.name = "TallHall_Lamp_" + i;
                model.transform.localPosition = spot.pos;
                model.transform.localRotation = spot.rot;
            }
            else
            {
                if (panelMesh == null) panelMesh = CreateTallHallLampPanelMesh();
                var lamp = new GameObject("TallHall_Lamp_" + i);
                lamp.transform.SetParent(root.transform, false);
                lamp.transform.localPosition = spot.pos;
                lamp.transform.localRotation = spot.rot;
                lamp.AddComponent<MeshFilter>().sharedMesh = panelMesh;
                lamp.AddComponent<MeshRenderer>().sharedMaterial = mats[SubLamp];
            }
        }
    }

    Mesh CreateTallHallLampPanelMesh()
    {
        var mb = new MeshBuilder(1);
        mb.Quad(0, new Vector3(0f, -0.025f, 0f), Vector3.down, Vector3.forward,
            0.42f, 0.12f, Vector2.zero, Vector2.one);
        return mb.Build();
    }

    // ------------------------------------------------------------------
    //  Concrete texture for stairwells
    // ------------------------------------------------------------------
    Texture2D ConcreteTexture()
    {
        var tex = NewTex();
        var px = new Color[TS * TS];
        Color baseC = new Color(0.52f, 0.50f, 0.44f);
        for (int y = 0; y < TS; y++)
            for (int x = 0; x < TS; x++)
            {
                float u = (float)x / TS, v = (float)y / TS;
                float n = Fbm(u, v, 6, 5, 31);
                float fine = Fbm(u, v, 64, 2, 33);
                float grain = Hash(x, y, 7);
                float k = 0.80f + n * 0.16f + fine * 0.07f + grain * 0.05f;
                bool seam = x % (TS / 2) < 2 || y % (TS / 2) < 2;
                if (seam) k *= 0.82f;
                px[y * TS + x] = new Color(baseC.r * k, baseC.g * k, baseC.b * k, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }
}
