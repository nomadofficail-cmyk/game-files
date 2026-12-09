using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - OFFICE ARCHITECTURE
//  Modelled on the classic reference photo: thick square piers attached to the
//  walls, low cubicle partitions with a wide ledge on top, narrow door frames
//  with a door standing open, and white baseboards along every wall.
//  Cubicles are built by BuildDetailedPod (fabric panels, L-desks, chairs).
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Office Architecture (reference photo)")]
    [Tooltip("Master switch for wall piers and cubicle partitions. Door frames and baseboards have their own switches.")]
    public bool generateOfficeDetails = true;

    [Header("Wall Piers")]
    [Tooltip("Chance that a suitable spot along a straight wall gets a thick square pier.")]
    [Range(0f, 1f)] public float wallPierChance = 0.45f;
    [Min(0)] public int maxWallPiers = 90;
    [Tooltip("How far a pier sticks out of the wall (metres).")]
    [Range(0.5f, 1.5f)] public float pierDepth = 0.9f;
    [Tooltip("Width of a pier along the wall (metres).")]
    [Range(0.8f, 2.5f)] public float pierWidth = 1.6f;

    [Header("Cubicle Partitions")]
    [Tooltip("Double rows of open-front cubicles with low walls, placed in big open halls.")]
    [Min(0)] public int cubiclePodCount = 6;
    [Range(0.9f, 1.5f)] public float partitionHeight = 1.15f;
    [Range(0.08f, 0.3f)] public float partitionThickness = 0.14f;
    [Tooltip("Chance that a cubicle contains a desk.")]
    [Range(0f, 1f)] public float deskChance = 0.6f;

    [Header("Cubicle Detail (upgrade)")]
    [Tooltip("Upgraded cubicles: fabric panels with trim and ledge, L-shaped desks with drawers, chairs and clutter. Turn off to get the old plain boxes back.")]
    public bool detailedCubicles = true;
    [Tooltip("Base colour of the partition fabric. Each pod picks a slightly different variant of it.")]
    public Color partitionFabricColor = new Color(0.50f, 0.56f, 0.55f, 1f);
    [Tooltip("Desk laminate colour.")]
    public Color deskColor = new Color(0.50f, 0.36f, 0.22f, 1f);
    [Range(0f, 1f)] public float chairChance = 0.8f;
    [Tooltip("Papers, binders, sticky notes, mugs, bins. 0 = tidy, 1 = a mess.")]
    [Range(0f, 1f)] public float clutterAmount = 0.6f;
    [Tooltip("Chair seats/backs block the player. Turn off if the player snags on them.")]
    public bool chairsHaveCollision = true;
    [Tooltip("Cubicle props cast shadows. Disable for a small performance gain.")]
    public bool cubicleShadows = true;

    [Header("Replaceable Models")]
    [Tooltip("Optional prefab spawned for every detailed cubicle desk. Leave empty for the built-in procedural desks. Desks are separate objects under 'Office_Desks' in the hierarchy, so you can also swap meshes after generating. The prefab's pivot should be at the back-centre of the desk, +Z facing out of the cubicle, and its top around 0.74 m high so the phone and clutter still sit on it.")]
    public GameObject officeDeskModel;
    [Tooltip("When 'Office Desk Model' is empty, automatically use Assets/Resources/OfficeDesk/table.fbx (the imported office desk with monitors, keyboard and mouse). Turn off to get the procedural desks back.")]
    public bool useImportedDeskModel = true;
    [Tooltip("Extra scale multiplier for the imported desk (1 = real-world size; the FBX is already about 1.76 m x 1.07 m x 0.75 m).")]
    [Range(0.5f, 2f)] public float officeDeskScale = 1f;
    [Tooltip("Gap in metres between the back of the desk and the cubicle partition.")]
    [Range(0f, 0.2f)] public float officeDeskBackGap = 0.03f;
    [Tooltip("Extra yaw (degrees) added to the imported desk if it ends up facing the wrong way. Normally leave at 0: the facing is detected automatically from the keyboard/monitor positions.")]
    public float officeDeskYawOffset = 0f;

    [Header("Door Frames")]
    [Tooltip("Doorways that get a lintel are also narrowed to a real door-sized opening.")]
    public bool narrowDoorways = true;
    [Tooltip("Clear width of a framed doorway. Keep it wider than your player capsule.")]
    [Range(0.9f, 2.4f)] public float doorWidth = 1.3f;
    [Range(0f, 1f)] public float openDoorChance = 0.6f;

    [Header("Baseboards")]
    public bool generateBaseboards = true;
    [Range(0.05f, 0.4f)] public float baseboardHeight = 0.14f;
    [Tooltip("Optional custom material for the trim. Leave empty for the built-in cream paint.")]
    public Material trimMaterial;

    // ---------------- internal state ----------------
    readonly List<Box> trimBoxes = new List<Box>();
    bool[,] pierTile;
    bool[,] podTile;
    Material trimMat;

    // ---------------- detailed cubicle state ----------------
    struct OBox { public Vector2Int tile; public Vector3 c, s; public Quaternion r; public int mat; public bool collide; }

    readonly List<OBox> officeBoxes = new List<OBox>();
    Material[] officeMats;

    struct DeskSpot
    {
        public Vector2Int tile;
        public Vector3 pos;
        public Quaternion rot;
        public Vector3 colliderCenter;
        public Vector3 colliderSize;
        public Vector3 returnCenter;
        public Vector3 returnSize;
        public List<OBox> boxes;
    }
    readonly List<DeskSpot> deskSpots = new List<DeskSpot>();

    // Imported desk model, measured once per generation so it can be placed exactly.
    struct DeskFit
    {
        public bool ready;
        public Vector3 offset;     // from cubicle origin to the model pivot (cubicle frame)
        public float yaw;          // rotation about Y so the keyboard side faces out of the cubicle (+Z)
        public float scale;        // unit fix * user scale, multiplied into the prefab scale
        public Vector3 size;       // footprint of the model after yaw/scale
    }
    GameObject deskPrefab;
    DeskFit deskFit;
    Material[] deskModelMats;      // URP/Standard-safe copies of the FBX materials (cached per generation)
    readonly Dictionary<Material, Material> deskMatMap = new Dictionary<Material, Material>();

    GameObject ResolveDeskPrefab()
    {
        if (officeDeskModel != null) return officeDeskModel;
        if (!useImportedDeskModel) return null;
        return Resources.Load<GameObject>("OfficeDesk/table");
    }

    static bool TryGetWorldBounds(GameObject go, out Bounds b)
    {
        b = new Bounds();
        bool any = false;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            var m = mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var w = m.MultiplyPoint3x4(corner);
                if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
            }
        }
        foreach (var sk in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (sk.sharedMesh == null) continue;
            var mb = sk.sharedMesh.bounds;
            var m = sk.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var w = m.MultiplyPoint3x4(corner);
                if (!any) { b = new Bounds(w, Vector3.zero); any = true; } else b.Encapsulate(w);
            }
        }
        return any;
    }

    static Transform FindByName(Transform root, string part)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>())
            if (t.name.ToLowerInvariant().Contains(part)) return t;
        return null;
    }

    void ComputeDeskFit()
    {
        deskFit = default;
        deskMatMap.Clear();
        deskPrefab = ResolveDeskPrefab();
        if (deskPrefab == null) return;

        var tmp = new GameObject("__deskMeasure") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var inst = Instantiate(deskPrefab, tmp.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            if (!TryGetWorldBounds(inst, out Bounds raw)) return;

            // Unit fix: if the FBX was imported in centimetres without conversion it is ~100x too big.
            float k = 1f;
            if (raw.size.y > 10f) k = 0.01f;
            k *= officeDeskScale;

            // Facing: the keyboard sits on the user's side, the monitors at the back.
            // Rotate so (monitor -> keyboard) points along +Z = out of the cubicle toward the chair.
            float yaw = 180f;
            var kb = FindByName(inst.transform, "keyboard");
            var mon = FindByName(inst.transform, "monitor");
            if (kb != null && mon != null &&
                TryGetWorldBounds(kb.gameObject, out Bounds kbB) && TryGetWorldBounds(mon.gameObject, out Bounds monB))
            {
                Vector3 v = kbB.center - monB.center; v.y = 0f;
                if (v.sqrMagnitude > 1e-6f)
                {
                    float ang = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;   // angle of v from +Z
                    yaw = Mathf.Round(-ang / 90f) * 90f;                   // snap to a right angle
                }
            }
            yaw += officeDeskYawOffset;

            tmp.transform.localScale = Vector3.one * k;
            tmp.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (!TryGetWorldBounds(inst, out Bounds b)) return;

            deskFit.ready = true;
            deskFit.yaw = yaw;
            deskFit.scale = k;
            deskFit.size = b.size;
            // x centred in the cubicle, floor at y = 0, back edge officeDeskBackGap from the partition
            deskFit.offset = new Vector3(-b.center.x, -b.min.y, -b.min.z + officeDeskBackGap);
        }
        finally
        {
            if (Application.isPlaying) Destroy(tmp); else DestroyImmediate(tmp);
        }
    }

    // FBX materials come in as Standard/legacy shaders (pink under URP). Swap in working Lit copies, keeping the colour.
    void FixDeskMaterials(GameObject model)
    {
        Shader lit = BackroomsRP.LitShader();
        if (lit == null) return;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            var src = r.sharedMaterials;
            var dst = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var m = src[i];
                if (m == null) { dst[i] = null; continue; }
                if (m.shader == lit) { dst[i] = m; continue; }
                if (!deskMatMap.TryGetValue(m, out Material fixedMat))
                {
                    Color c = BackroomsRP.GetBaseColor(m, Color.gray);
                    fixedMat = new Material(lit) { name = m.name + "_fixed" };
                    BackroomsRP.SetBaseColor(fixedMat, c);
                    Texture tex = BackroomsRP.GetBaseTexture(m);
                    if (tex != null) BackroomsRP.SetBaseTexture(fixedMat, tex);
                    BackroomsRP.SetSmoothness(fixedMat, 0.25f);
                    BackroomsRP.SetMetallic(fixedMat, 0f);
                    deskMatMap[m] = fixedMat;
                }
                dst[i] = fixedMat;
            }
            r.sharedMaterials = dst;
        }
    }

    // material slots of the office decor mesh
    const int MFabric = 0;          // 0..2  fabric variants
    const int MFabricLight = 3;     // 3..5  lighter inset panels
    const int MLedge = 6;
    const int MLaminate = 7;
    const int MEdge = 8;
    const int MMetal = 9;
    const int MPlasticBeige = 10;
    const int MPlasticDark = 11;
    const int MPaper = 12;
    const int MChair = 13;
    const int MStickyY = 14;
    const int MStickyP = 15;
    const int MBinderR = 16;
    const int MBinderB = 17;
    const int MBinderG = 18;
    const int MMug = 19;
    const int MOfficeCount = 20;

    const float BaseboardThickness = 0.022f;

    // ------------------------------------------------------------------
    //  Entry point (called from Generate after furniture has been placed)
    // ------------------------------------------------------------------
    void AddOfficeDetails()
    {
        trimBoxes.Clear();
        officeBoxes.Clear();
        deskSpots.Clear();
        officeMats = null;
        ComputeDeskFit();
        pierTile = new bool[width, height];
        podTile = new bool[width, height];
        if (!generateOfficeDetails) return;
        if (modularLayoutActive) ApplyModulePods();   // pods drawn as 'U' tiles in the module templates
        AddWallPiers();
        AddCubiclePods();
    }

    // ------------------------------------------------------------------
    //  Wall piers
    // ------------------------------------------------------------------
    void AddWallPiers()
    {
        if (maxWallPiers <= 0 || wallPierChance <= 0f) return;

        var tiles = new List<Vector2Int>();
        for (int x = 3; x < width - 3; x++)
            for (int z = 3; z < height - 3; z++)
                if (map[x, z] == 0 && !occupied[x, z]) tiles.Add(new Vector2Int(x, z));

        // shuffle so piers are not biased toward the map origin
        for (int i = tiles.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            var tmp = tiles[i]; tiles[i] = tiles[j]; tiles[j] = tmp;
        }

        int placed = 0;
        foreach (var t in tiles)
        {
            if (placed >= maxWallPiers) break;
            if (rng.NextDouble() > wallPierChance) continue;
            for (int d = 0; d < 4; d++)
                if (TryPlacePier(t.x, t.y, d)) { placed++; break; }
        }
    }

    bool TryPlacePier(int x, int z, int d)
    {
        Vector2Int fwd = Dirs[d];                 // toward the wall
        Vector2Int side = Dirs[(d + 1) % 4];      // along the wall
        if (!IsWall(x + fwd.x, z + fwd.y)) return false;

        // needs a straight wall and a real room in front of it (2 tiles each side, 2 tiles deep)
        for (int k = -2; k <= 2; k++)
        {
            int sx = x + side.x * k, sz = z + side.y * k;
            if (IsWall(sx, sz) || occupied[sx, sz] || podTile[sx, sz]) return false;
            if (!IsWall(sx + fwd.x, sz + fwd.y)) return false;
            if (IsWall(sx - fwd.x, sz - fwd.y)) return false;
            if (IsWall(sx - fwd.x * 2, sz - fwd.y * 2)) return false;
        }
        for (int k = -1; k <= 1; k += 2)
            if (pierTile[x + side.x * k, z + side.y * k]) return false;
        if (pierTile[x, z]) return false;

        float ts = tileSize;
        Vector3 dirV = new Vector3(fwd.x, 0f, fwd.y);
        Vector3 sideV = new Vector3(side.x, 0f, side.y);
        Vector3 tc = TileCenter(x, z);
        Vector2Int tile = new Vector2Int(x, z);

        Vector3 center = tc + dirV * (ts * 0.5f - pierDepth * 0.5f) + Vector3.up * (wallHeight * 0.5f);
        bool depthAlongX = fwd.x != 0;
        Vector3 size = depthAlongX ? new Vector3(pierDepth, wallHeight, pierWidth)
                                   : new Vector3(pierWidth, wallHeight, pierDepth);
        boxes.Add(new Box { tile = tile, c = center, s = size, submesh = SubWall });

        if (generateBaseboards)
        {
            float t = BaseboardThickness, bh = baseboardHeight, y = bh * 0.5f;
            // front
            Vector3 fc = tc + dirV * (ts * 0.5f - pierDepth - t * 0.5f) + Vector3.up * y;
            AddTrimBox(tile, fc, depthAlongX ? new Vector3(t, bh, pierWidth + 2f * t) : new Vector3(pierWidth + 2f * t, bh, t));
            // two sides
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 sc = tc + dirV * (ts * 0.5f - pierDepth * 0.5f) + sideV * (s * (pierWidth * 0.5f + t * 0.5f)) + Vector3.up * y;
                AddTrimBox(tile, sc, depthAlongX ? new Vector3(pierDepth, bh, t) : new Vector3(t, bh, pierDepth));
            }
        }

        pierTile[x, z] = true;
        return true;
    }

    void AddTrimBox(Vector2Int tile, Vector3 center, Vector3 size)
    {
        trimBoxes.Add(new Box { tile = tile, c = center, s = size, submesh = 0 });
    }

    // ------------------------------------------------------------------
    //  Cubicle pods: a spine wall with open-front cubicles on both sides
    // ------------------------------------------------------------------
    void AddCubiclePods()
    {
        if (cubiclePodCount <= 0 || modularLayoutActive) return;   // modular layouts place pods from their templates
        int placed = 0;
        for (int attempt = 0; attempt < 600 && placed < cubiclePodCount; attempt++)
            if (TryPlacePod()) placed++;
    }

    bool TryPlacePod()
    {
        bool alongX = rng.Next(2) == 0;
        int n = rng.Next(4, 8);                              // cubicles per row
        int sizeA = alongX ? width : height;
        int sizeB = alongX ? height : width;
        if (sizeA - n - 3 <= 4 || sizeB - 6 <= 4) return false;
        int a0 = rng.Next(4, sizeA - n - 3);
        int b0 = rng.Next(4, sizeB - 6);

        // all core tiles + a one tile margin must be open floor, nothing else there
        for (int a = a0 - 1; a <= a0 + n; a++)
            for (int b = b0 - 1; b <= b0 + 2; b++)
            {
                int tx = alongX ? a : b, tz = alongX ? b : a;
                if (map[tx, tz] != 0 || podTile[tx, tz] || pierTile[tx, tz]) return false;
                bool core = a >= a0 && a < a0 + n && (b == b0 || b == b0 + 1);
                if (core && occupied[tx, tz]) return false;
            }
        for (int a = a0 - 1; a <= a0 + n; a++)
            for (int b = b0 - 1; b <= b0 + 2; b++)
                podTile[alongX ? a : b, alongX ? b : a] = true;

        if (detailedCubicles) BuildDetailedPod(alongX, n, a0, b0);
        else BuildSimplePod(alongX, n, a0, b0);
        return true;
    }

    // The original plain-box pod (used when 'Detailed Cubicles' is off).
    void BuildSimplePod(bool alongX, int n, int a0, int b0)
    {
        float ts = tileSize;
        float t = partitionThickness;
        float capT = t + 0.2f, capH = 0.06f;
        float spineTop = partitionHeight;
        float toothTop = partitionHeight - 0.03f;   // slightly lower so overlaps never z-fight
        float spineB = (b0 + 1) * ts;
        float lenA = n * ts;
        float centerA = (a0 + n * 0.5f) * ts;
        Vector2Int anchor = alongX ? new Vector2Int(a0, b0) : new Vector2Int(b0, a0);

        // helper: meters along/across -> generator space
        Vector3 W(float A, float B, float y) => alongX ? new Vector3(A, y, B) : new Vector3(B, y, A);
        Vector3 Sz(float alongLen, float h, float acrossLen) => alongX ? new Vector3(alongLen, h, acrossLen) : new Vector3(acrossLen, h, alongLen);

        // spine: body + ledge
        boxes.Add(new Box { tile = anchor, c = W(centerA, spineB, (spineTop - capH) * 0.5f), s = Sz(lenA, spineTop - capH, t), submesh = SubWall });
        boxes.Add(new Box { tile = anchor, c = W(centerA, spineB, spineTop - capH * 0.5f), s = Sz(lenA, capH, capT), submesh = SubWall });

        // dividers every tile boundary, crossing the spine
        for (int k = 0; k <= n; k++)
        {
            float A = (a0 + k) * ts;
            Vector2Int tile = alongX ? new Vector2Int(a0 + Mathf.Min(k, n - 1), b0) : new Vector2Int(b0, a0 + Mathf.Min(k, n - 1));
            boxes.Add(new Box { tile = tile, c = W(A, spineB, (toothTop - capH) * 0.5f), s = Sz(t, toothTop - capH, 2f * ts), submesh = SubWall });
            boxes.Add(new Box { tile = tile, c = W(A, spineB, toothTop - capH * 0.5f), s = Sz(capT, capH, 2f * ts), submesh = SubWall });
        }

        // desks
        for (int k = 0; k < n; k++)
            for (int row = 0; row < 2; row++)
            {
                if (rng.NextDouble() > deskChance) continue;
                float sgn = row == 0 ? -1f : 1f;
                float A = (a0 + k + 0.5f) * ts;
                float B = spineB + sgn * (capT * 0.5f + 0.45f);
                Vector2Int tile = alongX ? new Vector2Int(a0 + k, b0 + row) : new Vector2Int(b0 + row, a0 + k);
                AddFurnitureBox(tile, W(A, B, 0.72f), Sz(1.8f, 0.05f, 0.8f));
                foreach (float legA in new[] { -0.85f, 0.85f })
                    AddFurnitureBox(tile, W(A + legA, B, 0.35f), Sz(0.05f, 0.7f, 0.7f));
            }
    }

    // ------------------------------------------------------------------
    //  Door frames (called from AddLintels when a doorway lintel is placed)
    // ------------------------------------------------------------------
    void AddDoorFrame(int x, int z, bool passageAlongZ, int swing)
    {
        if (!narrowDoorways) return;

        float ts = tileSize;
        float dw = Mathf.Clamp(doorWidth, 0.9f, ts - 0.4f);
        float jw = (ts - dw) * 0.5f;                  // width of each jamb block
        float thick = 0.25f;                          // same thickness as the lintel
        float hgt = wallHeight * 0.75f;               // jambs run up to the underside of the lintel
        Vector3 c = TileCenter(x, z);
        Vector2Int tile = new Vector2Int(x, z);
        Vector3 across = passageAlongZ ? Vector3.right : Vector3.forward;
        Vector3 along = passageAlongZ ? Vector3.forward : Vector3.right;

        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 center = c + across * (s * (dw * 0.5f + jw * 0.5f)) + Vector3.up * (hgt * 0.5f);
            Vector3 size = passageAlongZ ? new Vector3(jw, hgt, thick) : new Vector3(thick, hgt, jw);
            boxes.Add(new Box { tile = tile, c = center, s = size, submesh = SubWall });
        }

        // wooden door model with frame; the player can open/close it with E (BackroomsLevel0_Doors.cs)
        if (TryAddDoorModel(tile, c, passageAlongZ, dw, hgt, swing)) return;

        // fallback: a door leaf standing open at 90 degrees, hinged on one jamb
        if (rng.NextDouble() < openDoorChance)
        {
            int hinge = rng.Next(2) == 0 ? -1 : 1;
            float leafLen = dw - 0.08f, leafT = 0.045f, leafH = hgt - 0.1f;
            Vector3 center = c
                + across * (hinge * (dw * 0.5f - leafT * 0.5f - 0.01f))
                + along * (swing * (thick * 0.5f + leafLen * 0.5f + 0.01f))
                + Vector3.up * (leafH * 0.5f);
            Vector3 size = passageAlongZ ? new Vector3(leafT, leafH, leafLen) : new Vector3(leafLen, leafH, leafT);
            boxes.Add(new Box { tile = tile, c = center, s = size, submesh = SubFurniture });
        }
    }

    // ------------------------------------------------------------------
    //  Baseboards (separate mesh per chunk, rendering only - no collider)
    // ------------------------------------------------------------------
    void AddBaseboard(MeshBuilder tb, Vector3 tileCenter, Vector3 dir, float hs)
    {
        float t = BaseboardThickness;
        Vector3 c = tileCenter + dir * (hs - t * 0.5f) + Vector3.up * (baseboardHeight * 0.5f);
        Vector3 size = Mathf.Abs(dir.x) > 0.5f ? new Vector3(t, baseboardHeight, tileSize) : new Vector3(tileSize, baseboardHeight, t);
        tb.Box(0, c, size, wallHeight, tileSize);
    }

    void BuildTrimChunk(int cx, int cz, MeshBuilder tb)
    {
        BuildOfficeDecorChunk(cx, cz);   // detailed cubicle props (render + collision)
        if (generateBaseboards)
            for (int i = 0; i < trimBoxes.Count; i++)
            {
                var b = trimBoxes[i];
                if (b.tile.x / chunkSize == cx && b.tile.y / chunkSize == cz)
                    tb.Box(0, b.c, b.s, wallHeight, tileSize);
            }
        if (tb.v.Count == 0 || trimMat == null) return;

        var go = new GameObject($"Trim_{cx}_{cz}");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = tb.Build();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = trimMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
    }

    Material CreateTrimMaterial()
    {
        if (!generateBaseboards) return null;
        if (trimMaterial) return trimMaterial;
        var m = Own(BackroomsRP.CreateLit("Trim"));
        BackroomsRP.SetBaseColor(m, new Color(0.92f, 0.89f, 0.78f, 1f));
        BackroomsRP.SetSmoothness(m, 0.3f);
        BackroomsRP.SetMetallic(m, 0f);
        return m;
    }

    // ==================================================================
    //  DETAILED CUBICLES
    //  Everything is boxes/quads again, but split in two groups:
    //    * collide = true  -> also written to a collision-only mesh
    //    * everything      -> one render mesh per chunk with its own materials
    //  (the chunk mesh from BackroomsLevel0.cs is not touched)
    // ==================================================================
    float OffR(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }
    bool OffChance(float p) { return rng.NextDouble() < p; }

    void BuildDetailedPod(bool alongX, int n, int a0, int b0)
    {
        float ts = tileSize, t = partitionThickness;
        float capT = t + 0.2f, capH = 0.06f;
        float top = partitionHeight;
        float toothTop = partitionHeight - 0.03f;   // a hair lower than the spine so caps never z-fight
        float spineB = (b0 + 1) * ts;
        float lenA = n * ts;
        float centerA = (a0 + n * 0.5f) * ts;
        Vector2Int anchor = alongX ? new Vector2Int(a0, b0) : new Vector2Int(b0, a0);
        int fv = rng.Next(3);                        // fabric variant for the whole pod
        int mF = MFabric + fv, mFL = MFabricLight + fv;

        Vector3 W(float A, float B, float y) => alongX ? new Vector3(A, y, B) : new Vector3(B, y, A);
        Vector3 Sz(float alongLen, float h, float acrossLen) => alongX ? new Vector3(alongLen, h, acrossLen) : new Vector3(acrossLen, h, alongLen);
        void Put(Vector2Int tile, Vector3 c, Vector3 s, int mat, bool collide)
            => officeBoxes.Add(new OBox { tile = tile, c = c, s = s, r = Quaternion.identity, mat = mat, collide = collide });

        float bodyH = top - capH;
        float insetBottom = 0.16f;
        float insetH = (bodyH - 0.09f) - insetBottom;
        float insetY = insetBottom + insetH * 0.5f;

        // ---------------- spine ----------------
        Put(anchor, W(centerA, spineB, bodyH * 0.5f), Sz(lenA, bodyH, t), mF, true);                          // fabric body
        Put(anchor, W(centerA, spineB, 0.05f), Sz(lenA, 0.10f, t + 0.012f), MMetal, false);                   // metal skirt
        Put(anchor, W(centerA, spineB, top - capH * 0.5f), Sz(lenA, capH, capT), MLedge, true);               // wide ledge
        for (int k = 0; k < n; k++)                                                                           // framed fabric insets
        {
            float A = (a0 + k + 0.5f) * ts;
            Vector2Int ct = alongX ? new Vector2Int(a0 + k, b0) : new Vector2Int(b0, a0 + k);
            Put(ct, W(A, spineB, insetY), Sz(ts - 0.34f, insetH, t + 0.014f), mFL, false);
        }

        // ---------------- dividers ----------------
        float dBody = toothTop - capH;
        for (int k = 0; k <= n; k++)
        {
            float A = (a0 + k) * ts;
            Vector2Int tile = alongX ? new Vector2Int(a0 + Mathf.Min(k, n - 1), b0) : new Vector2Int(b0, a0 + Mathf.Min(k, n - 1));
            Put(tile, W(A, spineB, dBody * 0.5f), Sz(t, dBody, 2f * ts), mF, true);
            Put(tile, W(A, spineB, 0.05f), Sz(t + 0.012f, 0.10f, 2f * ts + 0.012f), MMetal, false);
            Put(tile, W(A, spineB, toothTop - capH * 0.5f), Sz(capT, capH, 2f * ts), MLedge, true);
            for (int s = -1; s <= 1; s += 2)
            {
                Put(tile, W(A, spineB + s * ts * 0.5f, insetY), Sz(t + 0.014f, insetH, ts - 0.6f), mFL, false);   // inset panel
                Put(tile, W(A, spineB + s * (ts - 0.015f), dBody * 0.5f), Sz(t + 0.03f, dBody, 0.05f), MMetal, false); // end post
            }
        }

        // ---------------- workstations ----------------
        for (int k = 0; k < n; k++)
            for (int row = 0; row < 2; row++)
            {
                float sgn = row == 0 ? -1f : 1f;
                Vector2Int tile = alongX ? new Vector2Int(a0 + k, b0 + row) : new Vector2Int(b0 + row, a0 + k);
                BuildCubicleCell(tile, alongX, (a0 + k + 0.5f) * ts, spineB, sgn, t, ts);
            }
    }

    // One cubicle. Local frame: a = along the spine, d = out of the spine into the cubicle, y = up.
    void BuildCubicleCell(Vector2Int tile, bool alongX, float Ac, float spineB, float sgn, float t, float ts)
    {
        Vector3 vOut = alongX ? new Vector3(0f, 0f, sgn) : new Vector3(sgn, 0f, 0f);
        Quaternion fq = Quaternion.LookRotation(vOut, Vector3.up);   // local +Z = out of the spine
        Vector3 rAx = fq * Vector3.right;
        Vector3 origin = alongX ? new Vector3(Ac, 0f, spineB + sgn * t * 0.5f) : new Vector3(spineB + sgn * t * 0.5f, 0f, Ac);

        Vector3 P(float a, float d, float y) => origin + rAx * a + vOut * d + Vector3.up * y;
        void Add(float a, float d, float y, float sa, float sy, float sd, int mat, bool col = false, float yaw = 0f)
            => officeBoxes.Add(new OBox { tile = tile, c = P(a, d, y), s = new Vector3(sa, sy, sd), r = fq * Quaternion.Euler(0f, yaw, 0f), mat = mat, collide = col });

        // Desk parts live in their own local frame so each desk can become a
        // separate, replaceable object in the hierarchy.
        var deskBoxes = new List<OBox>();
        void AddDesk(float a, float d, float y, float sa, float sy, float sd, int mat, bool col = false, float yaw = 0f)
            => deskBoxes.Add(new OBox { tile = tile, c = new Vector3(a, y, d), s = new Vector3(sa, sy, sd), r = Quaternion.Euler(0f, yaw, 0f), mat = mat, collide = col });

        float rs = rng.Next(2) == 0 ? -1f : 1f;                      // side of the L-shaped return
        float hw = (ts - t - 0.04f) * 0.5f;                          // half desk width
        float deskD = 0.72f, rLen = 0.95f, rW = 0.70f;
        float topC = 0.72f, surf = 0.74f;

        // empty cubicle: sometimes a lone chair, nothing else
        if (!OffChance(deskChance))
        {
            if (OffChance(0.3f * chairChance))
                AddChair(tile, P(OffR(-0.8f, 0.8f), OffR(0.9f, 2.0f), 0f), fq * Quaternion.Euler(0f, OffR(0f, 360f), 0f));
            return;
        }

        // ---- desk: main slab + return ----
        AddDesk(0f, deskD * 0.5f, topC, hw * 2f, 0.04f, deskD, MLaminate, true);
        AddDesk(0f, deskD, topC, hw * 2f, 0.044f, 0.012f, MEdge);
        float retA = rs * (hw - rW * 0.5f), retD = deskD + rLen * 0.5f;
        AddDesk(retA, retD, topC, rW, 0.04f, rLen, MLaminate, true);
        AddDesk(retA, deskD + rLen, topC, rW, 0.044f, 0.012f, MEdge);
        AddDesk(rs * (hw - rW), retD, topC, 0.012f, 0.044f, rLen, MEdge);

        // ---- supports ----
        AddDesk(-rs * (hw - 0.015f), deskD * 0.5f, 0.35f, 0.03f, 0.70f, deskD - 0.04f, MMetal, true);          // end panel
        AddDesk(rs * (hw - rW + 0.015f), retD, 0.35f, 0.03f, 0.70f, rLen - 0.04f, MMetal, true);               // return inner panel
        AddDesk(retA, deskD + rLen - 0.03f, 0.35f, rW - 0.06f, 0.70f, 0.03f, MMetal, true);                    // return front panel

        // ---- drawer pedestal ----
        float pa = -rs * (hw - 0.24f);
        AddDesk(pa, 0.35f, 0.345f, 0.42f, 0.69f, 0.68f, MMetal, true);
        for (int i = 0; i < 3; i++)
        {
            float y = 0.12f + i * 0.22f;
            AddDesk(pa, 0.69f + 0.006f, y, 0.38f, 0.19f, 0.012f, MLaminate);
            AddDesk(pa, 0.69f + 0.02f, y + 0.05f, 0.14f, 0.018f, 0.02f, MPlasticDark);
        }

        bool customDesk = deskFit.ready;   // imported desk already has monitors, keyboard, mouse on it

        // ---- phone ----
        if (!customDesk && OffChance(0.7f))
        {
            float ph = rs * (hw - 0.30f);
            Add(ph, 0.30f, surf + 0.03f, 0.20f, 0.06f, 0.20f, MPlasticBeige);
            Add(ph, 0.30f, surf + 0.077f, 0.06f, 0.035f, 0.22f, MPlasticDark, false, OffR(-12f, 12f));
        }

        // ---- clutter ----
        int papers = customDesk ? 0 : Mathf.RoundToInt(Mathf.Lerp(1f, 7f, clutterAmount) * OffR(0.7f, 1.2f));
        for (int i = 0; i < papers; i++)
        {
            float pa2, pd;
            if (OffChance(0.35f)) { pa2 = retA + OffR(-0.2f, 0.2f); pd = deskD + OffR(0.2f, 0.75f); }
            else { pa2 = OffR(-hw + 0.3f, hw - 0.5f); pd = OffR(0.2f, 0.60f); }
            float h = OffR(0.004f, 0.04f);
            Add(pa2, pd, surf + h * 0.5f, 0.21f, h, 0.297f, MPaper, false, OffR(-50f, 50f));
        }

        if (!customDesk && OffChance(0.35f + 0.5f * clutterAmount))       // binders against the panel
        {
            int[] bm = { MBinderR, MBinderB, MBinderG, MPlasticDark };
            int bn = rng.Next(2, 6);
            float ba = OffR(-hw + 0.4f, hw - 0.75f);
            for (int i = 0; i < bn; i++)
            {
                float bh = OffR(0.26f, 0.32f);
                Add(ba + i * 0.056f, 0.15f, surf + bh * 0.5f, 0.05f, bh, 0.24f, bm[rng.Next(bm.Length)], false, OffR(-3f, 3f));
            }
        }

        if (!customDesk && OffChance(0.3f + 0.5f * clutterAmount))        // mug on the return
            Add(retA + OffR(-0.15f, 0.15f), deskD + OffR(0.15f, 0.8f), surf + 0.045f, 0.075f, 0.09f, 0.075f, MMug);

        int notes = Mathf.RoundToInt(Mathf.Lerp(0f, 6f, clutterAmount) * OffR(0.5f, 1.2f));
        for (int i = 0; i < notes; i++)                                   // sticky notes on the fabric
        {
            float na = OffR(-1.15f, 1.15f);
            Add(na, 0.0095f, OffR(0.82f, 0.98f), 0.075f, 0.075f, 0.003f, OffChance(0.6f) ? MStickyY : MStickyP, false, 0f);
        }

        if (OffChance(0.35f))                                             // waste bin
            Add(-rs * (hw - 0.10f), 1.05f, 0.15f, 0.26f, 0.30f, 0.26f, MPlasticDark, false, OffR(0f, 45f));

        // ---- chair ----
        if (OffChance(chairChance))
        {
            float ca = OffR(-0.35f, 0.35f) - rs * 0.1f;
            float cd = customDesk ? deskFit.size.z + officeDeskBackGap + OffR(0.30f, 0.55f) : OffR(1.05f, 1.5f);
            if (customDesk) ca = OffR(-0.25f, 0.25f);
            AddChair(tile, P(ca, cd, 0f), fq * Quaternion.Euler(0f, 180f + OffR(-40f, 40f), 0f));   // faces the desk
        }

        deskSpots.Add(new DeskSpot
        {
            tile = tile,
            pos = origin,
            rot = fq,
            colliderCenter = new Vector3(0f, 0.37f, deskD * 0.5f),
            colliderSize = new Vector3(hw * 2f, 0.74f, deskD),
            returnCenter = new Vector3(retA, 0.37f, deskD + rLen * 0.5f),
            returnSize = new Vector3(rW, 0.74f, rLen),
            boxes = deskBoxes
        });
    }

    // Swivel chair. cq = chair rotation (local +Z = front of the seat).
    void AddChair(Vector2Int tile, Vector3 pos, Quaternion cq)
    {
        bool col = chairsHaveCollision;
        void Part(Vector3 off, Vector3 size, Quaternion extra, int mat, bool collide)
            => officeBoxes.Add(new OBox { tile = tile, c = pos + cq * off, s = size, r = cq * extra, mat = mat, collide = collide });

        float spin = OffR(0f, 72f);
        for (int i = 0; i < 5; i++)                                       // 5-star base with casters
        {
            Quaternion sq = Quaternion.Euler(0f, spin + i * 72f, 0f);
            Part(sq * new Vector3(0f, 0.10f, 0.15f), new Vector3(0.045f, 0.028f, 0.30f), sq, MPlasticDark, false);
            Part(sq * new Vector3(0f, 0.045f, 0.285f), new Vector3(0.05f, 0.05f, 0.05f), sq, MPlasticDark, false);
        }
        Part(new Vector3(0f, 0.26f, 0f), new Vector3(0.05f, 0.31f, 0.05f), Quaternion.identity, MMetal, false);          // gas lift
        Part(new Vector3(0f, 0.405f, 0f), new Vector3(0.30f, 0.03f, 0.30f), Quaternion.identity, MPlasticDark, false);   // seat plate
        Part(new Vector3(0f, 0.45f, 0f), new Vector3(0.47f, 0.07f, 0.45f), Quaternion.identity, MChair, col);            // seat

        Quaternion tilt = Quaternion.Euler(-10f, 0f, 0f);
        Part(new Vector3(0f, 0.52f, -0.20f), new Vector3(0.05f, 0.18f, 0.04f), tilt, MPlasticDark, false);               // back post
        Part(new Vector3(0f, 0.76f, -0.24f), new Vector3(0.44f, 0.42f, 0.06f), tilt, MChair, col);                       // backrest

        if (OffChance(0.6f))
            for (int s = -1; s <= 1; s += 2)
            {
                Part(new Vector3(s * 0.25f, 0.54f, -0.02f), new Vector3(0.03f, 0.17f, 0.03f), Quaternion.identity, MPlasticDark, false);
                Part(new Vector3(s * 0.25f, 0.64f, 0.00f), new Vector3(0.06f, 0.03f, 0.26f), Quaternion.identity, MPlasticDark, false);
            }
    }

    // ------------------------------------------------------------------
    //  Render + collision meshes for all office props of one chunk
    // ------------------------------------------------------------------
    void EmitOBox(MeshBuilder mb, int sub, Vector3 c, Vector3 s, Quaternion q)
    {
        Vector3 X = q * Vector3.right, Y = q * Vector3.up, Z = q * Vector3.forward;
        Vector3 e = s * 0.5f;
        float ts = tileSize;
        Vector2 z0 = Vector2.zero;
        Vector2 uvX = new Vector2(s.z / ts, s.y / ts);
        Vector2 uvZ = new Vector2(s.x / ts, s.y / ts);
        Vector2 uvY = new Vector2(s.x / ts, s.z / ts);
        mb.Quad(sub, c + X * e.x, X, Y, e.z, e.y, z0, uvX);
        mb.Quad(sub, c - X * e.x, -X, Y, e.z, e.y, z0, uvX);
        mb.Quad(sub, c + Z * e.z, Z, Y, e.x, e.y, z0, uvZ);
        mb.Quad(sub, c - Z * e.z, -Z, Y, e.x, e.y, z0, uvZ);
        mb.Quad(sub, c + Y * e.y, Y, Z, e.x, e.z, z0, uvY);
        mb.Quad(sub, c - Y * e.y, -Y, Z, e.x, e.z, z0, uvY);
    }

    void BuildOfficeDecorChunk(int cx, int cz)
    {
        if (officeBoxes.Count == 0) return;
        if (officeMats == null) officeMats = CreateOfficeMaterials();

        var vis = new MeshBuilder(MOfficeCount);
        var col = new MeshBuilder(1);

        for (int i = 0; i < officeBoxes.Count; i++)
        {
            var b = officeBoxes[i];
            if (b.tile.x / chunkSize != cx || b.tile.y / chunkSize != cz) continue;
            EmitOBox(vis, b.mat, b.c, b.s, b.r);
            if (b.collide) EmitOBox(col, 0, b.c, b.s, b.r);
        }
        if (vis.v.Count > 0)
        {
            var go = new GameObject($"Office_{cx}_{cz}");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = vis.Build();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = officeMats;
            mr.shadowCastingMode = cubicleShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (col.v.Count > 0) go.AddComponent<MeshCollider>().sharedMesh = col.Build();
        }
    }

    // ------------------------------------------------------------------
    //  One replaceable desk object per cubicle (or one custom prefab each)
    // ------------------------------------------------------------------
    void BuildOfficeDeskObjects()
    {
        if (deskSpots.Count == 0) return;
        if (!deskFit.ready && officeMats == null)
            officeMats = CreateOfficeMaterials();

        var root = new GameObject("Office_Desks");
        root.transform.SetParent(transform, false);

        for (int i = 0; i < deskSpots.Count; i++)
        {
            var spot = deskSpots[i];
            string name = "OfficeDesk_" + spot.tile.x + "_" + spot.tile.y;

            if (deskFit.ready)
            {
                var model = Instantiate(deskPrefab, root.transform, false);
                model.name = name;
                model.transform.localPosition = spot.pos + spot.rot * deskFit.offset;
                model.transform.localRotation = spot.rot * Quaternion.Euler(0f, deskFit.yaw, 0f);
                model.transform.localScale = deskPrefab.transform.localScale * deskFit.scale;
                FixDeskMaterials(model);

                bool hasSolidCollider = false;
                foreach (var c in model.GetComponentsInChildren<Collider>())
                    if (!c.isTrigger) { hasSolidCollider = true; break; }
                if (!hasSolidCollider)
                {
                    // one solid block for the table body (monitors above it don't block the player)
                    float h = 0.76f * officeDeskScale;
                    var colGO = new GameObject(name + "_Collider");
                    colGO.transform.SetParent(root.transform, false);
                    colGO.transform.localPosition = spot.pos;
                    colGO.transform.localRotation = spot.rot;
                    var bc = colGO.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, h * 0.5f, officeDeskBackGap + deskFit.size.z * 0.5f);
                    bc.size = new Vector3(deskFit.size.x, h, deskFit.size.z);
                }
                continue;
            }

            var vis = new MeshBuilder(MOfficeCount);
            for (int b = 0; b < spot.boxes.Count; b++)
            {
                var box = spot.boxes[b];
                EmitOBox(vis, box.mat, box.c, box.s, box.r);
            }
            if (vis.v.Count == 0) continue;

            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = spot.pos;
            go.transform.localRotation = spot.rot;
            go.AddComponent<MeshFilter>().sharedMesh = vis.Build();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = officeMats;
            mr.shadowCastingMode = cubicleShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            AddDeskColliders(go, spot);
        }
    }

    // Main desktop plus the L-return. Keeping them separate leaves the open
    // front of the cubicle (and the chair) walkable.
    void AddDeskColliders(GameObject go, DeskSpot spot)
    {
        var main = go.AddComponent<BoxCollider>();
        main.center = spot.colliderCenter;
        main.size = spot.colliderSize;
        var ret = go.AddComponent<BoxCollider>();
        ret.center = spot.returnCenter;
        ret.size = spot.returnSize;
    }

    // ------------------------------------------------------------------
    //  Materials / procedural textures for the cubicles
    // ------------------------------------------------------------------
    Material[] CreateOfficeMaterials()
    {
        var m = new Material[MOfficeCount];

        Material Lit(Color c, float smooth, Texture2D tex = null, float tiling = 1f)
        {
            var mat = Own(BackroomsRP.CreateLit());
            BackroomsRP.SetBaseColor(mat, c);
            BackroomsRP.SetSmoothness(mat, smooth);
            BackroomsRP.SetMetallic(mat, 0f);
            if (tex != null) { BackroomsRP.SetBaseTexture(mat, tex); BackroomsRP.SetBaseTextureScale(mat, new Vector2(tiling, tiling)); }
            return mat;
        }
        Color Mul(Color c, float k) { return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f); }

        Texture2D fabricTex = Own(MakeFabricTexture());
        Color f0 = partitionFabricColor;
        Color f1 = Color.Lerp(f0, new Color(0.60f, 0.50f, 0.45f), 0.55f);   // dusty rose / tan
        Color f2 = Color.Lerp(f0, new Color(0.45f, 0.47f, 0.58f), 0.50f);   // blue-grey
        Color[] fabrics = { f0, f1, f2 };
        for (int i = 0; i < 3; i++)
        {
            m[MFabric + i] = Lit(fabrics[i], 0.02f, fabricTex, 24f);
            m[MFabricLight + i] = Lit(Mul(fabrics[i], 1.13f), 0.02f, fabricTex, 24f);
        }

        m[MLedge] = Lit(new Color(0.60f, 0.57f, 0.50f), 0.30f);
        m[MLaminate] = Lit(deskColor, 0.30f);
        m[MEdge] = Lit(new Color(0.12f, 0.09f, 0.07f), 0.20f);
        m[MMetal] = Lit(new Color(0.45f, 0.46f, 0.45f), 0.38f);
        m[MPlasticBeige] = Lit(new Color(0.72f, 0.68f, 0.56f), 0.25f);
        m[MPlasticDark] = Lit(new Color(0.08f, 0.08f, 0.08f), 0.25f);
        m[MPaper] = Lit(new Color(0.88f, 0.86f, 0.78f), 0.05f);
        m[MChair] = Lit(new Color(0.12f, 0.13f, 0.15f), 0.05f, fabricTex, 24f);
        m[MStickyY] = Lit(new Color(0.95f, 0.88f, 0.35f), 0.02f);
        m[MStickyP] = Lit(new Color(0.92f, 0.55f, 0.65f), 0.02f);
        m[MBinderR] = Lit(new Color(0.45f, 0.14f, 0.12f), 0.20f);
        m[MBinderB] = Lit(new Color(0.14f, 0.20f, 0.35f), 0.20f);
        m[MBinderG] = Lit(new Color(0.12f, 0.30f, 0.20f), 0.20f);
        m[MMug] = Lit(new Color(0.85f, 0.85f, 0.82f), 0.55f);
        return m;
    }

    static Texture2D MakeFabricTexture()
    {
        const int S = 64;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float weave = ((x + y) & 1) == 0 ? 1f : 0.93f;
                float rows = (y % 8 == 0) ? 0.94f : 1f;
                float v = (0.80f + 0.20f * Hash(x, y, 31)) * weave * rows;
                byte b = (byte)(Mathf.Clamp01(v) * 255f);
                px[y * S + x] = new Color32(b, b, b, 255);
            }
        tex.SetPixels32(px);
        tex.Apply(true);
        return tex;
    }
}
