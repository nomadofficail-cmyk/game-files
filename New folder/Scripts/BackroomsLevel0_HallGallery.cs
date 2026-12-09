using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - ORIGINAL HALL ARCH GALLERY (native OBJ, no plugin)
//
//  Files (put both next to each other in Assets/Resources):
//      Hall_Arch_Gallery.obj   the hand-made Blender model (shell + sofa + plant + pot)
//      Hall_Arch_Gallery.mtl
//  Unity reads OBJ natively, so no glTF / GLB package is needed. The importer
//  settings are applied automatically by Assets/Editor/HallArchGalleryImporter.cs.
//
//  How the model fits the generator
//  --------------------------------
//  * The OBJ is a 15 x 15 cell module (38.55 m = 15 cells of 2.57 m). It is the
//    exact "Hall_Arch_Gallery" module of the library: wall border, a 3-tile wide
//    socket (door) in the middle of every side, two arched divider walls.
//  * ONE OBJ cell becomes EXACTLY ONE generator tile (tileSize / 2.57 on X and Z,
//    wallHeight / 3 on Y). The old code scaled the whole model by 42 m instead of
//    45 m, which pushed the doors 1.5 m away from the tile map.
//  * Doors  = the 4 sockets, tiles 6..8 of every border. Sockets the level does
//    not use are closed with a wall block, exactly like every other module.
//  * Look   = wall / carpet / ceiling of the model use the level's own materials
//    (same textures as the rest of the level, same UV density, works in Built-in
//    and URP). Sofa, plant and pot get plain coloured materials of the right
//    pipeline (the OBJ has no textures) - or your own materials, see below.
//  * Props keep their real size when tileSize / wallHeight scale the hall.
//  * Colliders: one MeshCollider for the shell, simple BoxColliders for props.
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Original Hall Arch Gallery - fitting")]
    [Tooltip("Modular layout: make sure every generated level contains at least one Hall_Arch_Gallery (when a spot with matching doors exists).")]
    public bool guaranteeHallArchGallery = true;
    [Tooltip("Unity imports OBJ files rotated 180 degrees compared with the Blender / Module Kit orientation. 180 keeps the sofa and plant where you placed them in Blender. Set 0 if they end up on the wrong side.")]
    public float originalHallGalleryYaw = 180f;
    [Tooltip("Add simple box colliders to sofa / plant / pot (cheap) and a mesh collider to the shell.")]
    public bool addHallGalleryColliders = true;
    [Tooltip("Keep sofa, plant and pot at their authored size when tileSize or wallHeight stretch the hall.")]
    public bool keepHallGalleryPropsTrueSize = true;

    [Header("Original Hall Arch Gallery - prop materials (optional)")]
    [Tooltip("Leave empty to use the built-in plain colour. Assign a textured material if you have one.")]
    public Material hallGallerySofaMaterial;
    public Material hallGalleryPlantMaterial;
    public Material hallGalleryPotMaterial;
    public Material hallGalleryOtherPropMaterial;

    const int OriginalHallGalleryCells = 15;     // 15 x 15 cells = one module (BackroomsLevel0_Modules.cs: ModuleSize)
    const int HallGalleryStub = 3;               // procedural layout: corridor stub in front of every door

    // Same pattern as the library entry "Hall_Arch_Gallery" (top row = +Z).
    // '#' wall, 'A' arch wall, 'a' arch opening, '.' floor.
    static readonly string[] HallGalleryPattern =
    {
        "######...######",
        "#.............#",
        "#.............#",
        "#.............#",
        "#AaaaaAAAaaaaA#",
        "#.............#",
        "...............",
        "...............",
        "...............",
        "#.............#",
        "#AaaaaAAAaaaaA#",
        "#.............#",
        "#.............#",
        "#.............#",
        "######...######",
    };

    // Outer end of every door stub (procedural layout) - the places other regions connect to.
    readonly List<Vector2Int> hallGallerySocketEnds = new List<Vector2Int>();

    // ------------------------------------------------------------------
    //  Fit
    // ------------------------------------------------------------------

    // Scale factor that maps the OBJ onto the generator: one cell = one tile, 3 m = wallHeight.
    Vector3 HallGalleryFitFactor()
    {
        float xz = tileSize * OriginalHallGalleryCells / OriginalHallGallerySourceWidth;
        return new Vector3(xz, wallHeight / OriginalHallGallerySourceHeight, xz);
    }

    static Vector3 Divide(Vector3 a, Vector3 b) =>
        new Vector3(b.x != 0f ? a.x / b.x : a.x, b.y != 0f ? a.y / b.y : a.y, b.z != 0f ? a.z / b.z : a.z);

    // ------------------------------------------------------------------
    //  Finish one placed instance (used by the modular AND the procedural layout)
    // ------------------------------------------------------------------
    void FinalizeHallGalleryInstance(GameObject root, Vector3 fit)
    {
        if (!root) return;
        var cache = new Dictionary<string, Material>();

        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (!mf || !mf.sharedMesh) continue;

            bool shell = IsHallGalleryShell(mr);
            var src = mr.sharedMaterials;
            int slots = Mathf.Max(1, mf.sharedMesh.subMeshCount);
            var arr = new Material[slots];
            for (int i = 0; i < slots; i++)
            {
                Material original = i < src.Length ? src[i] : null;
                arr[i] = shell ? LevelMaterialForGalleryShell(original) : HallGalleryPropMaterial(mr.gameObject.name, original, cache);
            }
            mr.sharedMaterials = arr;

            if (shell)
            {
                mr.shadowCastingMode = ShadowCastingMode.On;
                if (addHallGalleryColliders && !mr.GetComponent<Collider>())
                    mr.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                continue;
            }

            // ---- props ------------------------------------------------
            if (keepHallGalleryPropsTrueSize && mr.transform.parent == root.transform)
                CounterScaleProp(mr.transform, mf.sharedMesh.bounds, fit);

            if (addHallGalleryColliders && !mr.GetComponent<Collider>())
            {
                Bounds b = mf.sharedMesh.bounds;
                if (b.size.y >= 0.25f)   // flat discs / decals on the floor need no collider
                {
                    var box = mr.gameObject.AddComponent<BoxCollider>();
                    box.center = b.center;
                    box.size = b.size;
                }
            }
        }
    }

    // A prop keeps its authored size: undo the parent's stretch around the prop's own floor point.
    static void CounterScaleProp(Transform t, Bounds meshBounds, Vector3 fit)
    {
        Vector3 pivot = new Vector3(meshBounds.center.x, meshBounds.min.y, meshBounds.center.z);
        Vector3 pivotInRoot = t.localPosition + Vector3.Scale(t.localScale, pivot);
        Vector3 newScale = Divide(t.localScale, fit);
        t.localScale = newScale;
        t.localPosition = pivotInRoot - Vector3.Scale(newScale, pivot);
    }

    // ------------------------------------------------------------------
    //  Materials
    // ------------------------------------------------------------------
    static string LowerName(Material m) => m ? m.name.ToLowerInvariant() : "";

    static bool IsShellMaterialName(string n) =>
        n.Contains("wall") || n.Contains("carpet") || n.Contains("ceiling") ||
        n.Contains("lamp") || n.Contains("concrete") || n.Contains("floor");

    static bool IsHallGalleryShell(MeshRenderer mr)
    {
        foreach (var m in mr.sharedMaterials)
            if (IsShellMaterialName(LowerName(m))) return true;
        // Fallback when the importer did not keep the material names: the shell object carries the model's name.
        return string.Equals(mr.gameObject.name, "Hall_Arch_Gallery", System.StringComparison.OrdinalIgnoreCase);
    }

    Material LevelMaterialForGalleryShell(Material original)
    {
        if (mats == null || mats.Length == 0) return original;
        string n = LowerName(original);
        if (n.Contains("carpet") || n.Contains("floor")) return mats[ExpCarpet];
        if (n.Contains("ceiling")) return mats[ExpCeiling];
        if (n.Contains("lamp")) return mats[ExpLamp];
        if (n.Contains("concrete")) return mats[ExpConcrete];
        return mats[ExpWall];
    }

    Material HallGalleryPropMaterial(string objectName, Material original, Dictionary<string, Material> cache)
    {
        string n = objectName.ToLowerInvariant();
        Material custom;
        Color color;
        float smooth;
        string key;

        if (n.Contains("flower_pot") || n.Contains("pot_"))
        { key = "pot"; custom = hallGalleryPotMaterial; color = new Color(0.52f, 0.26f, 0.15f); smooth = 0.25f; }
        else if (n.Contains("object_2") || n.Contains("sofa") || n.Contains("couch"))
        { key = "sofa"; custom = hallGallerySofaMaterial; color = new Color(0.50f, 0.44f, 0.36f); smooth = 0.05f; }
        else if (n.Contains("02_2_02") || n.Contains("plant") || n.Contains("leaf"))
        { key = "plant"; custom = hallGalleryPlantMaterial; color = new Color(0.10f, 0.28f, 0.09f); smooth = 0.15f; }
        else
        { key = "other"; custom = hallGalleryOtherPropMaterial; color = new Color(0.13f, 0.13f, 0.14f); smooth = 0.35f; }

        if (custom) return custom;
        if (cache.TryGetValue(key, out var cached)) return cached;

        // Same shader as the level's own materials -> correct in Built-in and URP, never pink.
        Material baseMat = (mats != null && mats.Length > ExpFurniture) ? mats[ExpFurniture] : null;
        Material m = Own(baseMat ? new Material(baseMat) : BackroomsRP.CreateLit());
        m.name = "HallGallery_" + key;
        BackroomsRP.SetBaseColor(m, color);
        BackroomsRP.SetSmoothness(m, smooth);
        BackroomsRP.SetMetallic(m, 0f);
        cache[key] = m;
        return m;
    }

    // ------------------------------------------------------------------
    //  Modular layout: make sure the gallery shows up
    //  (called by AssembleModules between "pick modules" and "stamp templates")
    // ------------------------------------------------------------------
    void EnsureHallArchGalleryPlaced(ModuleVariant[,] chosen, int[,,] conn, int cols, int rows)
    {
        if (!guaranteeHallArchGallery || !useOriginalHallArchGallery || !replaceModuleNamedHallArchGallery) return;
        if (FindReplacement("Hall_Arch_Gallery") == null) return;

        for (int x = 0; x < cols; x++)
            for (int z = 0; z < rows; z++)
                if (chosen[x, z] != null && string.Equals(chosen[x, z].def.name, "Hall_Arch_Gallery", System.StringComparison.OrdinalIgnoreCase))
                    return;   // the random pick already contains one

        var hallOptions = new List<KeyValuePair<Vector2Int, ModuleVariant>>();
        var otherOptions = new List<KeyValuePair<Vector2Int, ModuleVariant>>();
        var req = new int[4];

        for (int x = 0; x < cols; x++)
            for (int z = 0; z < rows; z++)
            {
                var current = chosen[x, z];
                if (current == null) continue;
                for (int d = 0; d < 4; d++) req[d] = conn[x, z, d];

                foreach (var v in moduleVariants)
                {
                    if (!string.Equals(v.def.name, "Hall_Arch_Gallery", System.StringComparison.OrdinalIgnoreCase)) continue;
                    if (!VariantMatches(v, req)) continue;
                    var option = new KeyValuePair<Vector2Int, ModuleVariant>(new Vector2Int(x, z), v);
                    if (string.Equals(current.def.category, "Hall", System.StringComparison.OrdinalIgnoreCase)) hallOptions.Add(option);
                    else otherOptions.Add(option);
                }
            }

        var pool = hallOptions.Count > 0 ? hallOptions : otherOptions;
        if (pool.Count == 0) return;   // no cell has doors that fit the gallery
        var pick = pool[rng.Next(pool.Count)];
        chosen[pick.Key.x, pick.Key.y] = pick.Value;
    }

    // ------------------------------------------------------------------
    //  Procedural layout: stamp the real module pattern + door stubs
    // ------------------------------------------------------------------
    void CarveOriginalHallArchGallery()
    {
        const int N = OriginalHallGalleryCells;
        int margin = HallGalleryStub + 2;
        if (width < N + margin * 2 + 1 || height < N + margin * 2 + 1) return;

        RectInt hall = new RectInt(0, 0, 0, 0);
        bool placed = false;
        for (int attempt = 0; attempt < 32 && !placed; attempt++)
        {
            int hx = rng.Next(margin, width - N - margin + 1);
            int hz = rng.Next(margin, height - N - margin + 1);
            hall = new RectInt(hx, hz, N, N);
            var padded = new RectInt(hx - HallGalleryStub - 2, hz - HallGalleryStub - 2, N + (HallGalleryStub + 2) * 2, N + (HallGalleryStub + 2) * 2);
            placed = true;
            for (int i = 0; i < placedArchHalls.Count; i++)
                if (placedArchHalls[i].Overlaps(padded)) { placed = false; break; }
        }
        if (!placed) return;
        placedArchHalls.Add(hall);
        originalHallGalleryPlacements.Add(hall);

        // The 15 x 15 block: same tiles as the module, solid walls protected from clean-up and carving.
        for (int r = 0; r < N; r++)
            for (int x = 0; x < N; x++)
            {
                int z = N - 1 - r;
                char ch = HallGalleryPattern[r][x];
                bool solid = ch == '#' || ch == 'A';
                int wx = hall.x + x, wz = hall.y + z;
                map[wx, wz] = solid ? 1 : 0;
                protectedTile[wx, wz] = solid || ch == 'a';
                occupied[wx, wz] = true;
                originalHallGalleryTile[wx, wz] = true;
            }

        // A short corridor stub in front of each door so the hall always has an outside connection.
        for (int d = 0; d < 4; d++)
        {
            for (int k = 6; k <= 8; k++)
                for (int s = 1; s <= HallGalleryStub; s++)
                {
                    int sx, sz;
                    switch (d)
                    {
                        case 0: sx = hall.x + N - 1 + s; sz = hall.y + k; break;   // east
                        case 1: sx = hall.x + k; sz = hall.y + N - 1 + s; break;   // north
                        case 2: sx = hall.x - s; sz = hall.y + k; break;           // west
                        default: sx = hall.x + k; sz = hall.y - s; break;          // south
                    }
                    Set(sx, sz, 0);
                }

            Vector2Int end;
            switch (d)
            {
                case 0: end = new Vector2Int(hall.x + N - 1 + HallGalleryStub, hall.y + 7); break;
                case 1: end = new Vector2Int(hall.x + 7, hall.y + N - 1 + HallGalleryStub); break;
                case 2: end = new Vector2Int(hall.x - HallGalleryStub, hall.y + 7); break;
                default: end = new Vector2Int(hall.x + 7, hall.y - HallGalleryStub); break;
            }
            hallGallerySocketEnds.Add(end);
        }
    }

    // Carving that never breaks the walls of a placed gallery.
    void CarvePassage(int x, int z)
    {
        if (originalHallGalleryTile != null && x >= 0 && z >= 0 && x < width && z < height &&
            originalHallGalleryTile[x, z] && map[x, z] == 1) return;
        Set(x, z, 0);
    }

    // Chooses where an unconnected region links to the main region. A region that
    // contains a gallery always connects through one of its doors, and nothing
    // ever connects to the inside of a gallery (its walls are real).
    void PickRegionLink(List<Vector2Int> region, List<Vector2Int> mainTiles, out Vector2Int a, out Vector2Int best)
    {
        bool hasGallery = false;
        foreach (var t in region)
            if (IsOriginalHallGalleryTile(t.x, t.y)) { hasGallery = true; break; }

        var anchors = new List<Vector2Int>();
        if (hasGallery)
        {
            var set = new HashSet<Vector2Int>(region);
            foreach (var e in hallGallerySocketEnds) if (set.Contains(e)) anchors.Add(e);
        }
        if (anchors.Count == 0) anchors.Add(region[rng.Next(region.Count)]);

        a = anchors[0];
        best = mainTiles[0];
        int bd = int.MaxValue;
        foreach (var anchor in anchors)
            foreach (var t in mainTiles)
            {
                if (IsOriginalHallGalleryTile(t.x, t.y)) continue;
                int dist = Mathf.Abs(t.x - anchor.x) + Mathf.Abs(t.y - anchor.y);
                if (dist < bd) { bd = dist; best = t; a = anchor; }
            }
    }
}
