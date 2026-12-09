using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

// ----------------------------------------------------------------------------
// Module Kit: Blender round trip for the modular layout.
//
//   1. EXPORT   Tools > Backrooms > Export Modules For Blender (OBJ)
//               (or right-click the BackroomsLevel0 component header)
//               Every module of the library (built-in + extra files) is written
//               as its own .obj file: floor, ceiling, walls, columns, arches,
//               furniture and cubicle placeholders. One file = one piece.
//   2. EDIT     Open / edit the .obj files in Blender. Keep the file names.
//   3. IMPORT   Tools > Backrooms > Import Edited Modules (OBJ)
//               The edited meshes become Mesh assets and are registered in the
//               "Module Replacements" list of the generator.
//   4. GENERATE Every placed module whose name is in the list is replaced by
//               the edited model (rotated like the original, sockets that the
//               level closed are plugged with wall blocks).
//
// Orientation / units (Blender default OBJ import AND export settings):
//   1 Blender unit = 1 metre, +X = east, +Y = north, +Z = up, floor at Z = 0,
//   origin = centre of the module's middle tile.
//
// Material slots (keep these names, ".001" suffixes are fine):
//   Wall, Carpet, Ceiling, Lamp, Furniture, Concrete
//   They are mapped to the level's own materials (index 0..5).
// ----------------------------------------------------------------------------
public partial class BackroomsLevel0
{
    [System.Serializable]
    public class ModuleReplacement
    {
        [Tooltip("Exact module name from the library, e.g. Corridor_Narrow")]
        public string moduleName;
        [Tooltip("Mesh imported from a Blender OBJ (filled automatically by the import command).")]
        public Mesh mesh;
        [Tooltip("Alternative to Mesh: a whole prefab / imported FBX. Used instead of the mesh when set. Its origin must be the centre of the module's middle tile, floor at y = 0.")]
        public GameObject prefab;
        [Tooltip("Replace the materials with the level's materials by sub-mesh index (Wall, Carpet, Ceiling, Lamp, Furniture, Concrete). Turn off to keep the prefab's own materials.")]
        public bool useLevelMaterials = true;
        [Tooltip("Add a MeshCollider to every mesh that has none.")]
        public bool addMeshCollider = true;
        [Tooltip("Fit this prefab to one module cell's pitch and the generator's wall height. Intended for the supplied Hall_Arch_Gallery OBJ.")]
        public bool fitPrefabToModuleFootprint = false;
        [Tooltip("Extra rotation around Y in degrees (useful if a prefab comes in rotated).")]
        public float yawOffset = 0f;
        [Tooltip("Offset in module space (metres), rotated together with the module.")]
        public Vector3 positionOffset = Vector3.zero;
        public bool enabled = true;
    }

    [Header("Module Replacement (Blender round trip)")]
    [Tooltip("Master switch. Off = the generator ignores the replacement list.")]
    public bool useModuleReplacements = true;
    [Tooltip("Keep the generator's ceiling lamps (panel + light) on the usual lamp grid inside replaced modules. Turn off if your edited modules bring their own lamps and lights.")]
    public bool keepLampsInReplacedModules = true;
    public List<ModuleReplacement> moduleReplacements = new List<ModuleReplacement>();
    [Tooltip("Folder used by the export / import commands. Keep it OUTSIDE the Assets folder.")]
    public string moduleExportFolder = "";

    const int ExpWall = 0, ExpCarpet = 1, ExpCeiling = 2, ExpLamp = 3, ExpFurniture = 4, ExpConcrete = 5;
    static readonly string[] ExpMaterialNames = { "Wall", "Carpet", "Ceiling", "Lamp", "Furniture", "Concrete" };
    const string ExpMtlFile = "BackroomsModules.mtl";

    sealed class PlacedModule
    {
        public ModuleDef def;
        public int cx, cz, rot;
        public ModuleReplacement rep;
    }

    readonly List<PlacedModule> placedModules = new List<PlacedModule>();
    bool[,] replacedTile;   // every tile (15 x 15 per module, borders included) covered by a replaced module

    bool IsReplacedTile(int x, int z) =>
        replacedTile != null && x >= 0 && z >= 0 && x < width && z < height && replacedTile[x, z];

    void ResetModuleReplacementState()
    {
        placedModules.Clear();
        replacedTile = null;
    }

    ModuleReplacement FindReplacement(string moduleName)
    {
        if (!useModuleReplacements || moduleReplacements == null) return null;
        foreach (var r in moduleReplacements)
        {
            if (r == null || !r.enabled || string.IsNullOrEmpty(r.moduleName)) continue;
            if (!r.mesh && !r.prefab) continue;
            if (string.Equals(r.moduleName.Trim(), moduleName, System.StringComparison.OrdinalIgnoreCase)) return r;
        }
        return null;
    }

    // ------------------------------------------------------------------
    //  Generation: decide which placed modules get replaced
    //  (called from AssembleModules once the tile map is stamped)
    // ------------------------------------------------------------------
    void RegisterModulePlacements(ModuleVariant[,] chosen, int[,,] conn, int cols, int rows)
    {
        ResetModuleReplacementState();
        if (!useModuleReplacements || moduleReplacements == null || moduleReplacements.Count == 0) return;

        for (int cx = 0; cx < cols; cx++)
            for (int cz = 0; cz < rows; cz++)
            {
                var v = chosen[cx, cz];
                if (v == null) continue;
                var rep = FindReplacement(v.def.name);
                if (rep == null) continue;

                if (replacedTile == null) replacedTile = new bool[width, height];

                // A module that looks the same after 90 / 180 degrees (a straight corridor, a
                // plain room...) can use any of those rotations, so an asymmetric edited model
                // shows up in every orientation instead of only two.
                var rotations = new List<int>();
                var probe = v.def.tiles;
                for (int r = 0; r < 4; r++)
                {
                    if (SameTiles(probe, v.g)) rotations.Add(r);
                    probe = RotateModule(probe);
                }
                int rot = rotations.Count > 0 ? rotations[rng.Next(rotations.Count)] : v.rot;

                placedModules.Add(new PlacedModule { def = v.def, cx = cx, cz = cz, rot = rot, rep = rep });

                // The whole 15 x 15 footprint belongs to the replacement: the generator draws no floor,
                // ceiling, walls, props or random extras there any more.
                for (int i = 0; i < ModuleSize; i++)
                    for (int j = 0; j < ModuleSize; j++)
                    {
                        int wx = cx * ModulePitch + i, wz = cz * ModulePitch + j;
                        replacedTile[wx, wz] = true;
                        occupied[wx, wz] = true;
                    }

                // Sockets the level closed (no neighbour, or a narrow door in a wide socket) are still
                // open in the edited model -> plug them with a wall block.
                // The Hall_Arch_Gallery OBJ always has its 3-tile doors in the middle of every side,
                // so there the model decides which tiles are open (not the module's own pattern).
                bool galleryModel = rep.prefab && rep.fitPrefabToModuleFootprint;
                for (int d = 0; d < 4; d++)
                {
                    int type = conn[cx, cz, d];
                    for (int k = 0; k < ModuleSize; k++)
                    {
                        EdgeTile(d, k, out int ex, out int ez);
                        bool moduleOpen = v.g[ex, ez] == '.';
                        bool modelOpen = galleryModel ? (k >= 6 && k <= 8) : moduleOpen;
                        if (!modelOpen) continue;
                        bool passes = moduleOpen && (type == 2 || (type == 1 && k == 7));
                        if (!passes) AddModulePlug(cx * ModulePitch + ex, cz * ModulePitch + ez);
                    }
                }
            }

        if (logModuleSummary && placedModules.Count > 0)
            Debug.Log("Backrooms module kit: " + placedModules.Count + " modules replaced by edited models.");
    }

    void AddModulePlug(int wx, int wz)
    {
        float s = tileSize - 0.02f;
        boxes.Add(new Box
        {
            tile = new Vector2Int(wx, wz),
            c = TileCenter(wx, wz) + Vector3.up * wallHeight * 0.5f,
            s = new Vector3(s, wallHeight, s),
            submesh = ExpWall,
            plug = true
        });
    }

    // ------------------------------------------------------------------
    //  Generation: create the replacement objects (called after BuildChunks)
    // ------------------------------------------------------------------
    void BuildModuleReplacementObjects()
    {
        if (placedModules.Count == 0) return;

        var root = new GameObject("Replaced_Modules");
        root.transform.SetParent(transform, false);

        foreach (var pm in placedModules)
        {
            var rep = pm.rep;
            GameObject go;
            Quaternion prefabRot = Quaternion.identity;

            if (rep.prefab)
            {
                go = Instantiate(rep.prefab, root.transform, false);
                prefabRot = rep.prefab.transform.localRotation;
            }
            else
            {
                go = new GameObject();
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = rep.mesh;
                go.AddComponent<MeshRenderer>();
            }

            go.name = pm.def.name + "_" + pm.cx + "_" + pm.cz;
            Quaternion modRot = Quaternion.Euler(0f, -90f * pm.rot, 0f);
            Vector3 center = TileCenter(pm.cx * ModulePitch + ModuleSize / 2, pm.cz * ModulePitch + ModuleSize / 2);
            go.transform.localPosition = center + modRot * rep.positionOffset;
            go.transform.localRotation = modRot * Quaternion.Euler(0f, rep.yawOffset, 0f) * prefabRot;
            if (rep.prefab && rep.fitPrefabToModuleFootprint)
            {
                // One OBJ cell = one generator tile (15 cells = the whole module, borders included).
                Vector3 fit = HallGalleryFitFactor();
                go.transform.localScale = Vector3.Scale(rep.prefab.transform.localScale, fit);
                FinalizeHallGalleryInstance(go, fit);   // level materials, true-size props, colliders (BackroomsLevel0_HallGallery.cs)
                continue;
            }

            if ((rep.useLevelMaterials || !rep.prefab) && mats != null && mats.Length > 0) ApplyLevelMaterials(go);
            if (rep.addMeshCollider) AddMissingMeshColliders(go);
        }
    }

    void ApplyLevelMaterials(GameObject go)
    {
        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            int subs = (mf && mf.sharedMesh) ? Mathf.Max(1, mf.sharedMesh.subMeshCount) : 1;
            var arr = new Material[subs];
            for (int i = 0; i < subs; i++) arr[i] = mats[Mathf.Min(i, mats.Length - 1)];
            mr.sharedMaterials = arr;
        }
    }

    static void AddMissingMeshColliders(GameObject go)
    {
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || mf.GetComponent<Collider>()) continue;
            mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }
    }

    // ------------------------------------------------------------------
    //  Export: one OBJ per module
    // ------------------------------------------------------------------
    List<ModuleDef> CollectModuleDefs()
    {
        var defs = new List<ModuleDef>();
        if (useBuiltInModules) ParseModules(BackroomsModuleLibrary.BuiltIn, defs, "built-in library");
        if (extraModuleFiles != null)
            foreach (var f in extraModuleFiles) if (f != null) ParseModules(f.text, defs, f.name);
        return defs;
    }

    static string SafeFileName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name.Trim())
            sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
        return sb.Length == 0 ? "Module" : sb.ToString();
    }

    // Writes every module as <Name>.obj into the folder. Returns how many files were written.
    public int ExportModulesToObj(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return 0;
        var defs = CollectModuleDefs();
        if (defs.Count == 0)
        {
            Debug.LogWarning("BackroomsLevel0: no modules to export (is 'Use Built In Modules' on?).");
            return 0;
        }

        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ExpMtlFile), BuildMtlText());

        var used = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        var index = new StringBuilder();
        int count = 0;
        foreach (var def in defs)
        {
            string file = SafeFileName(def.name);
            if (!used.Add(file))
            {
                Debug.LogWarning("BackroomsLevel0: duplicate module name '" + def.name + "' skipped in the export.");
                continue;
            }

            var mesh = BuildModuleExportGeometry(def).Build();
            File.WriteAllText(Path.Combine(folder, file + ".obj"), BuildObjText(mesh, file));
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);

            index.AppendLine("  " + file + ".obj   (" + def.category + (def.sealable ? ", sealable" : "") + ")");
            count++;
        }

        File.WriteAllText(Path.Combine(folder, "README_Blender_Workflow.txt"), BuildReadmeText(count, index.ToString()));
        return count;
    }

    // Builds one module (unrotated template) in module space:
    // origin = centre of the middle tile, floor at y = 0, +X east, +Z north.
    MeshBuilder BuildModuleExportGeometry(ModuleDef def)
    {
        const int N = ModuleSize;
        var t = def.tiles;
        float ts = tileSize, hs = ts * 0.5f, wh = wallHeight;
        var mb = new MeshBuilder(6);

        bool Solid(int i, int j) => i < 0 || j < 0 || i >= N || j >= N || t[i, j] == '#' || t[i, j] == 'A';
        Vector3 Center(int i, int j) => new Vector3((i - N / 2) * ts, 0f, (j - N / 2) * ts);
        void FBox(Vector3 c, Vector3 s) => mb.Box(ExpFurniture, c + Vector3.up * furnitureYOffset, s, wh, ts);

        for (int i = 0; i < N; i++)
            for (int j = 0; j < N; j++)
            {
                if (Solid(i, j)) continue;
                Vector3 c = Center(i, j);

                mb.Quad(ExpCarpet, c, Vector3.up, Vector3.forward, hs, hs, new Vector2(i, j) * 0.25f, new Vector2(i + 1, j + 1) * 0.25f);
                mb.Quad(ExpCeiling, c + Vector3.up * wh, Vector3.down, Vector3.forward, hs, hs, Vector2.zero, Vector2.one);

                for (int d = 0; d < 4; d++)
                {
                    if (!Solid(i + Dirs[d].x, j + Dirs[d].y)) continue;
                    Vector3 dir = new Vector3(Dirs[d].x, 0, Dirs[d].y);
                    mb.Quad(ExpWall, c + dir * hs + Vector3.up * wh * 0.5f, -dir, Vector3.up, hs, wh * 0.5f, Vector2.zero, Vector2.one);
                }

                char ch = t[i, j];
                bool alongX = ch == 'S' || ch == 'T' || ch == 'B';
                switch (ch)
                {
                    case 'P':
                    {
                        float ps = ts * 0.28f;
                        mb.Box(ExpWall, c + Vector3.up * wh * 0.5f, new Vector3(ps, wh, ps), wh, ts);
                        break;
                    }
                    case 'S':
                    case 's':
                    {
                        Vector3 axis = alongX ? Vector3.right : Vector3.forward;
                        Vector3 side = alongX ? Vector3.forward : Vector3.right;
                        float w = ts * 0.82f, dd = ts * 0.52f;
                        FBox(c + side * dd * 0.18f + Vector3.up * 0.32f, alongX ? new Vector3(w, 0.42f, dd * 0.62f) : new Vector3(dd * 0.62f, 0.42f, w));
                        FBox(c - side * dd * 0.22f + Vector3.up * 0.72f, alongX ? new Vector3(w, 0.72f, dd * 0.18f) : new Vector3(dd * 0.18f, 0.72f, w));
                        FBox(c + axis * w * 0.32f + Vector3.up * 0.62f, alongX ? new Vector3(w * 0.16f, 0.5f, dd * 0.62f) : new Vector3(dd * 0.62f, 0.5f, w * 0.16f));
                        break;
                    }
                    case 'T':
                    case 't':
                    {
                        Vector3 top = alongX ? new Vector3(ts * 0.72f, 0.12f, ts * 0.5f) : new Vector3(ts * 0.5f, 0.12f, ts * 0.72f);
                        FBox(c + Vector3.up * 0.82f, top);
                        float leg = ts * 0.10f;
                        FBox(c + new Vector3(-top.x * 0.36f, 0.4f, -top.z * 0.36f), new Vector3(leg, 0.8f, leg));
                        FBox(c + new Vector3(top.x * 0.36f, 0.4f, -top.z * 0.36f), new Vector3(leg, 0.8f, leg));
                        FBox(c + new Vector3(-top.x * 0.36f, 0.4f, top.z * 0.36f), new Vector3(leg, 0.8f, leg));
                        FBox(c + new Vector3(top.x * 0.36f, 0.4f, top.z * 0.36f), new Vector3(leg, 0.8f, leg));
                        break;
                    }
                    case 'B':
                    case 'b':
                    {
                        Vector3 size = alongX ? new Vector3(ts * 0.82f, 0.16f, ts * 0.28f) : new Vector3(ts * 0.28f, 0.16f, ts * 0.82f);
                        FBox(c + Vector3.up * 0.48f, size);
                        float leg = ts * 0.09f;
                        FBox(c + Vector3.up * 0.24f + Vector3.left * size.x * 0.3f, new Vector3(leg, 0.48f, leg));
                        FBox(c + Vector3.up * 0.24f + Vector3.right * size.x * 0.3f, new Vector3(leg, 0.48f, leg));
                        break;
                    }
                }
            }

        // Cubicle pods: every connected 2 x N block of 'U' tiles (simple placeholder pod).
        var left = new HashSet<Vector2Int>();
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++) if (t[i, j] == 'U') left.Add(new Vector2Int(i, j));
        var stack = new Stack<Vector2Int>();
        while (left.Count > 0)
        {
            Vector2Int first = default;
            foreach (var p in left) { first = p; break; }
            var group = new List<Vector2Int>();
            left.Remove(first);
            stack.Push(first);
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                group.Add(cur);
                for (int d = 0; d < 4; d++)
                {
                    var n = cur + Dirs[d];
                    if (left.Remove(n)) stack.Push(n);
                }
            }

            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            foreach (var p in group)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y);
            }
            int gw = maxX - minX + 1, gh = maxZ - minZ + 1;
            if (gw * gh != group.Count || Mathf.Min(gw, gh) != 2) continue;

            bool podAlongX = gw >= gh;
            int n2 = podAlongX ? gw : gh;
            int a0 = podAlongX ? minX : minZ;
            int b0 = podAlongX ? minZ : minX;

            float tt = partitionThickness, capT = tt + 0.2f, capH = 0.06f;
            float top2 = partitionHeight, tooth = partitionHeight - 0.03f;
            float half = N * 0.5f;                                   // tile-edge index of the module centre
            float spineB = (b0 + 1 - half) * ts;
            float lenA = n2 * ts;
            float centerA = (a0 + n2 * 0.5f - half) * ts;
            Vector3 W(float A, float B, float y) => podAlongX ? new Vector3(A, y, B) : new Vector3(B, y, A);
            Vector3 Sz(float al, float h, float ac) => podAlongX ? new Vector3(al, h, ac) : new Vector3(ac, h, al);

            mb.Box(ExpWall, W(centerA, spineB, (top2 - capH) * 0.5f), Sz(lenA, top2 - capH, tt), wh, ts);
            mb.Box(ExpWall, W(centerA, spineB, top2 - capH * 0.5f), Sz(lenA, capH, capT), wh, ts);
            for (int k = 0; k <= n2; k++)
            {
                float A = (a0 + k - half) * ts;
                mb.Box(ExpWall, W(A, spineB, (tooth - capH) * 0.5f), Sz(tt, tooth - capH, 2f * ts), wh, ts);
                mb.Box(ExpWall, W(A, spineB, tooth - capH * 0.5f), Sz(capT, capH, 2f * ts), wh, ts);
            }
            for (int k = 0; k < n2; k++)
                for (int row = 0; row < 2; row++)
                {
                    float sgn = row == 0 ? -1f : 1f;
                    float A = (a0 + k + 0.5f - half) * ts;
                    float B = spineB + sgn * (capT * 0.5f + 0.45f);
                    FBox(W(A, B, 0.72f), Sz(1.8f, 0.05f, 0.8f));
                    FBox(W(A - 0.85f, B, 0.35f), Sz(0.05f, 0.7f, 0.7f));
                    FBox(W(A + 0.85f, B, 0.35f), Sz(0.05f, 0.7f, 0.7f));
                }
        }

        // Arches: reuse the generator's own arch builder on a scratch 15 x 15 map.
        bool Is(int x, int z, char ch) => x >= 0 && z >= 0 && x < N && z < N && t[x, z] == ch;
        bool Divider(int x, int z) => Is(x, z, 'A') || Is(x, z, 'a');

        var savedOccupied = occupied;
        int savedW = width, savedH = height;
        var savedCustom = new List<CustomMeshHolder>(customMeshes);
        var archHolders = new List<CustomMeshHolder>();
        try
        {
            width = N; height = N;
            occupied = new bool[N, N];
            customMeshes.Clear();

            var done = new bool[N, N];
            for (int x = 0; x < N; x++)
                for (int z = 0; z < N; z++)
                {
                    if (t[x, z] != 'a' || done[x, z]) continue;
                    bool alongX;
                    if (Is(x + 1, z, 'a')) alongX = true;
                    else if (Is(x, z + 1, 'a')) alongX = false;
                    else alongX = Divider(x - 1, z) || Divider(x + 1, z);

                    var step = alongX ? new Vector2Int(1, 0) : new Vector2Int(0, 1);
                    var p = new Vector2Int(x, z);
                    int n = 0;
                    while (Is(p.x, p.y, 'a') && !done[p.x, p.y]) { done[p.x, p.y] = true; n++; p += step; }
                    BuildArchOpening(new Vector2Int(x, z), n, alongX);
                }
            archHolders.AddRange(customMeshes);
        }
        finally
        {
            width = savedW; height = savedH;
            occupied = savedOccupied;
            customMeshes.Clear();
            customMeshes.AddRange(savedCustom);
        }

        Vector3 shift = TileCenter(N / 2, N / 2);   // arch holders are in "tile index" world space
        foreach (var h in archHolders)
        {
            var verts = new List<Vector3>(h.verts.Count);
            foreach (var v in h.verts) verts.Add(v - shift);
            mb.Append(ExpWall, verts, h.uvs, h.tris);
        }

        return mb;
    }

    // ------------------------------------------------------------------
    //  OBJ / MTL writing  (Unity -> OBJ: x, y, -z and flipped winding, which Blender's
    //  default import settings turn into +X east, +Y north, +Z up)
    // ------------------------------------------------------------------
    static string Fmt(float f) => f.ToString("0.#####", CultureInfo.InvariantCulture);

    string BuildObjText(Mesh mesh, string objectName)
    {
        var sb = new StringBuilder(1 << 16);
        sb.Append("# Backrooms module: ").Append(objectName).Append('\n');
        sb.Append("# 1 unit = 1 metre. Blender default OBJ import/export: +X east, +Y north, +Z up.\n");
        sb.Append("# Keep the material names Wall / Carpet / Ceiling / Lamp / Furniture / Concrete.\n");
        sb.Append("mtllib ").Append(ExpMtlFile).Append('\n');
        sb.Append("o ").Append(objectName).Append('\n');

        var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
        for (int i = 0; i < v.Length; i++)
            sb.Append("v ").Append(Fmt(v[i].x)).Append(' ').Append(Fmt(v[i].y)).Append(' ').Append(Fmt(-v[i].z)).Append('\n');
        for (int i = 0; i < uv.Length; i++)
            sb.Append("vt ").Append(Fmt(uv[i].x)).Append(' ').Append(Fmt(uv[i].y)).Append('\n');
        for (int i = 0; i < n.Length; i++)
            sb.Append("vn ").Append(Fmt(n[i].x)).Append(' ').Append(Fmt(n[i].y)).Append(' ').Append(Fmt(-n[i].z)).Append('\n');

        for (int s = 0; s < mesh.subMeshCount && s < ExpMaterialNames.Length; s++)
        {
            var tris = mesh.GetTriangles(s);
            if (tris.Length == 0) continue;
            sb.Append("usemtl ").Append(ExpMaterialNames[s]).Append('\n');
            sb.Append("s off\n");
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                int a = tris[k] + 1, b = tris[k + 1] + 1, c = tris[k + 2] + 1;
                sb.Append("f ").Append(a).Append('/').Append(a).Append('/').Append(a)
                  .Append(' ').Append(c).Append('/').Append(c).Append('/').Append(c)
                  .Append(' ').Append(b).Append('/').Append(b).Append('/').Append(b).Append('\n');
            }
        }
        return sb.ToString();
    }

    string BuildMtlText()
    {
        var colors = new[]
        {
            wallTint,
            new Color(0.45f, 0.38f, 0.16f),
            new Color(0.85f, 0.84f, 0.78f),
            new Color(1f, 0.95f, 0.78f),
            new Color(0.20f, 0.08f, 0.045f),
            new Color(0.50f, 0.50f, 0.50f)
        };
        var sb = new StringBuilder("# Backrooms module materials (approximate colours, textures are generated in Unity)\n");
        for (int i = 0; i < ExpMaterialNames.Length; i++)
        {
            sb.Append("newmtl ").Append(ExpMaterialNames[i]).Append('\n');
            sb.Append("Kd ").Append(Fmt(colors[i].r)).Append(' ').Append(Fmt(colors[i].g)).Append(' ').Append(Fmt(colors[i].b)).Append('\n');
            if (i == ExpLamp) sb.Append("Ke 1 0.95 0.78\n");
            sb.Append("d 1\nillum 1\n\n");
        }
        return sb.ToString();
    }

    string BuildReadmeText(int count, string index)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BACKROOMS MODULES - BLENDER WORKFLOW");
        sb.AppendLine("====================================");
        sb.AppendLine();
        sb.AppendLine("This folder holds " + count + " modules, one .obj file each:");
        sb.AppendLine(index);
        sb.AppendLine("1) Blender: File > Import > Wavefront (.obj), DEFAULT settings (Forward -Z, Up Y).");
        sb.AppendLine("   Work on ONE module per Blender scene (or keep the module you export at the origin).");
        sb.AppendLine("2) Edit freely: walls with thickness, new ceiling, skirting, real lamps, props...");
        sb.AppendLine("   - Origin = centre of the module's middle tile, floor at Z = 0, 1 unit = 1 metre.");
        sb.AppendLine("   - Module size: " + (ModuleSize * tileSize) + " x " + (ModuleSize * tileSize) + " m (" + ModuleSize + " x " + ModuleSize + " tiles of " + tileSize + " m).");
        sb.AppendLine("   - The outer ring of tiles is solid wall space shared with the neighbouring module; the");
        sb.AppendLine("     generated walls sit on its inner edge. Door sockets (1 or 3 tiles wide, centred on each");
        sb.AppendLine("     edge) pass through that ring - keep them where they are so modules still line up.");
        sb.AppendLine("   - Sockets that a level leaves closed are plugged with a wall block automatically.");
        sb.AppendLine("   - Keep the material names: Wall, Carpet, Ceiling, Lamp, Furniture, Concrete.");
        sb.AppendLine("     (A suffix like .001 is fine. Any other name is treated as Wall.)");
        sb.AppendLine("   - The generator rotates the module in 90 degree steps, so model it as exported.");
        sb.AppendLine("   - Ceiling lamps: the generator still places its own lamps + lights on the lamp grid.");
        sb.AppendLine("     To use your own lamps, turn off 'Keep Lamps In Replaced Modules'.");
        sb.AppendLine("3) Blender: File > Export > Wavefront (.obj), DEFAULT settings (Forward -Z, Up Y),");
        sb.AppendLine("   enable 'Materials' (and 'Selected Only' if the scene holds other objects),");
        sb.AppendLine("   and save over the SAME file name. Triangulating is optional.");
        sb.AppendLine("   (Only the modules you changed need to be re-exported.)");
        sb.AppendLine("4) Unity: Tools > Backrooms > Import Edited Modules (OBJ), pick this folder.");
        sb.AppendLine("   The meshes are stored in Assets/BackroomsModules/Imported and added to the");
        sb.AppendLine("   'Module Replacements' list of the generator. Then press Generate.");
        sb.AppendLine();
        sb.AppendLine("Tip: keep this folder OUTSIDE the Unity Assets folder, otherwise Unity imports the");
        sb.AppendLine("OBJ files as normal models too.");
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    //  OBJ reading (Blender default export -> Unity mesh with 6 sub-meshes)
    // ------------------------------------------------------------------
    static int MapObjMaterial(string name, List<string> warnings)
    {
        if (string.IsNullOrEmpty(name)) return ExpWall;
        string n = name.Trim().ToLowerInvariant();

        int dot = n.LastIndexOf('.');
        if (dot > 0 && dot < n.Length - 1)
        {
            bool digits = true;
            for (int i = dot + 1; i < n.Length; i++) if (!char.IsDigit(n[i])) { digits = false; break; }
            if (digits) n = n.Substring(0, dot);
        }

        for (int i = 0; i < ExpMaterialNames.Length; i++)
            if (n.StartsWith(ExpMaterialNames[i].ToLowerInvariant())) return i;
        if (n.StartsWith("floor")) return ExpCarpet;
        if (n.StartsWith("light")) return ExpLamp;

        string msg = "material '" + name + "' is not one of Wall / Carpet / Ceiling / Lamp / Furniture / Concrete - used Wall.";
        if (warnings != null && !warnings.Contains(msg)) warnings.Add(msg);
        return ExpWall;
    }

    static int ResolveObjIndex(string s, int count)
    {
        if (string.IsNullOrEmpty(s) || !int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) || i == 0) return -1;
        i = i > 0 ? i - 1 : count + i;
        return i >= 0 && i < count ? i : -1;
    }

    static bool TryFloat(string s, out float f) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f);

    // Blender default OBJ export (Forward -Z, Up Y): file (x, y, z) -> Unity (x, y, -z), winding flipped.
    public static Mesh ParseObjToMesh(string text, string meshName, List<string> warnings)
    {
        var vs = new List<Vector3>();
        var vts = new List<Vector2>();
        var vns = new List<Vector3>();

        var outV = new List<Vector3>();
        var outUV = new List<Vector2>();
        var outN = new List<Vector3>();
        var lookup = new Dictionary<Vector3Int, int>();
        var tris = new List<int>[ExpMaterialNames.Length];
        for (int i = 0; i < tris.Length; i++) tris[i] = new List<int>();

        int cur = ExpWall;
        bool allNormals = true;
        int faceCount = 0;
        var face = new List<int>();

        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length < 2 || line[0] == '#') continue;
            var p = line.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;

            switch (p[0])
            {
                case "v":
                    if (p.Length >= 4 && TryFloat(p[1], out float vx) && TryFloat(p[2], out float vy) && TryFloat(p[3], out float vz))
                        vs.Add(new Vector3(vx, vy, -vz));
                    break;
                case "vt":
                    if (p.Length >= 3 && TryFloat(p[1], out float tu) && TryFloat(p[2], out float tv))
                        vts.Add(new Vector2(tu, tv));
                    break;
                case "vn":
                    if (p.Length >= 4 && TryFloat(p[1], out float nx) && TryFloat(p[2], out float ny) && TryFloat(p[3], out float nz))
                        vns.Add(new Vector3(nx, ny, -nz));
                    break;
                case "usemtl":
                    cur = MapObjMaterial(line.Substring(6).Trim(), warnings);
                    break;
                case "f":
                    face.Clear();
                    for (int k = 1; k < p.Length; k++)
                    {
                        var parts = p[k].Split('/');
                        int vi = ResolveObjIndex(parts[0], vs.Count);
                        int ti = parts.Length > 1 ? ResolveObjIndex(parts[1], vts.Count) : -1;
                        int ni = parts.Length > 2 ? ResolveObjIndex(parts[2], vns.Count) : -1;
                        if (vi < 0) continue;

                        var key = new Vector3Int(vi, ti, ni);
                        if (!lookup.TryGetValue(key, out int index))
                        {
                            index = outV.Count;
                            lookup.Add(key, index);
                            outV.Add(vs[vi]);
                            outUV.Add(ti >= 0 ? vts[ti] : Vector2.zero);
                            if (ni >= 0) outN.Add(vns[ni]); else { outN.Add(Vector3.up); allNormals = false; }
                        }
                        face.Add(index);
                    }
                    for (int k = 1; k + 1 < face.Count; k++)
                    {
                        tris[cur].Add(face[0]);
                        tris[cur].Add(face[k + 1]);   // flipped winding
                        tris[cur].Add(face[k]);
                        faceCount++;
                    }
                    break;
            }
        }

        if (faceCount == 0 || outV.Count == 0) return null;

        var m = new Mesh { name = meshName, indexFormat = IndexFormat.UInt32 };
        m.SetVertices(outV);
        m.SetUVs(0, outUV);
        m.subMeshCount = tris.Length;
        for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
        if (allNormals) m.SetNormals(outN); else m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // ------------------------------------------------------------------
    //  Editor commands
    // ------------------------------------------------------------------
#if UNITY_EDITOR
    static BackroomsLevel0 FindGeneratorForMenu()
    {
        BackroomsLevel0 g = null;
        if (Selection.activeGameObject) g = Selection.activeGameObject.GetComponentInParent<BackroomsLevel0>();
        if (!g)
        {
#if UNITY_2022_2_OR_NEWER
            g = FindFirstObjectByType<BackroomsLevel0>();
#else
            g = FindObjectOfType<BackroomsLevel0>();
#endif
        }
        if (!g) EditorUtility.DisplayDialog("Backrooms modules", "No BackroomsLevel0 component found in the open scene.", "OK");
        return g;
    }

    [MenuItem("Tools/Backrooms/Export Modules For Blender (OBJ)")]
    static void MenuExportModules() { var g = FindGeneratorForMenu(); if (g) g.ExportModulesInteractive(); }

    [MenuItem("Tools/Backrooms/Import Edited Modules (OBJ)")]
    static void MenuImportModules() { var g = FindGeneratorForMenu(); if (g) g.ImportModulesInteractive(); }

    [MenuItem("Tools/Backrooms/Clear Module Replacements")]
    static void MenuClearReplacements() { var g = FindGeneratorForMenu(); if (g) g.ClearReplacementsInteractive(); }

    [ContextMenu("Backrooms: Export modules for Blender (OBJ)")]
    void CtxExportModules() { ExportModulesInteractive(); }

    [ContextMenu("Backrooms: Import edited modules (OBJ)")]
    void CtxImportModules() { ImportModulesInteractive(); }

    [ContextMenu("Backrooms: Clear module replacements")]
    void CtxClearReplacements() { ClearReplacementsInteractive(); }

    string DefaultModuleFolder()
    {
        if (!string.IsNullOrEmpty(moduleExportFolder)) return moduleExportFolder;
        return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "BackroomsModulesExport");
    }

    static bool IsInsideAssets(string folder)
    {
        string a = Path.GetFullPath(Application.dataPath).Replace('\\', '/').TrimEnd('/') + "/";
        string f = Path.GetFullPath(folder).Replace('\\', '/').TrimEnd('/') + "/";
        return f.StartsWith(a, System.StringComparison.OrdinalIgnoreCase);
    }

    void ExportModulesInteractive()
    {
        string start = DefaultModuleFolder();
        string parent = Directory.GetParent(start) != null ? Directory.GetParent(start).FullName : start;
        string folder = EditorUtility.SaveFolderPanel("Folder for the module OBJ files (outside Assets)", parent, Path.GetFileName(start));
        if (string.IsNullOrEmpty(folder)) return;

        if (IsInsideAssets(folder) &&
            !EditorUtility.DisplayDialog("Backrooms modules",
                "This folder is inside Assets, so Unity will also import the OBJ files as normal models.\nContinue anyway?", "Continue", "Cancel"))
            return;

        Undo.RecordObject(this, "Export Backrooms modules");
        moduleExportFolder = folder;
        EditorUtility.SetDirty(this);

        int n = ExportModulesToObj(folder);
        EditorUtility.DisplayDialog("Backrooms modules",
            n + " modules exported to:\n" + folder + "\n\nSee README_Blender_Workflow.txt in that folder.", "OK");
        EditorUtility.RevealInFinder(folder);
    }

    void ImportModulesInteractive()
    {
        string folder = EditorUtility.OpenFolderPanel("Folder with the OBJ files exported from Blender", DefaultModuleFolder(), "");
        if (string.IsNullOrEmpty(folder)) return;
        moduleExportFolder = folder;
        ImportModulesFromFolder(folder);
    }

    void ClearReplacementsInteractive()
    {
        if (!EditorUtility.DisplayDialog("Backrooms modules", "Remove all entries from the Module Replacements list?\n(The imported mesh assets stay in the project.)", "Clear", "Cancel")) return;
        Undo.RecordObject(this, "Clear module replacements");
        if (moduleReplacements == null) moduleReplacements = new List<ModuleReplacement>();
        moduleReplacements.Clear();
        EditorUtility.SetDirty(this);
    }

    static void EnsureAssetFolder(string path)
    {
        var parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    void SetReplacementMesh(string moduleName, Mesh mesh)
    {
        if (moduleReplacements == null) moduleReplacements = new List<ModuleReplacement>();
        foreach (var r in moduleReplacements)
        {
            if (r == null || !string.Equals(r.moduleName, moduleName, System.StringComparison.OrdinalIgnoreCase)) continue;
            r.mesh = mesh;
            r.enabled = true;
            return;
        }
        moduleReplacements.Add(new ModuleReplacement { moduleName = moduleName, mesh = mesh });
    }

    public void ImportModulesFromFolder(string folder)
    {
        var files = Directory.GetFiles(folder, "*.obj");
        if (files.Length == 0)
        {
            EditorUtility.DisplayDialog("Backrooms modules", "No .obj files found in:\n" + folder, "OK");
            return;
        }

        var byFile = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var d in CollectModuleDefs()) byFile[SafeFileName(d.name)] = d.name;

        const string assetDir = "Assets/BackroomsModules/Imported";
        EnsureAssetFolder(assetDir);
        Undo.RecordObject(this, "Import Backrooms modules");

        int imported = 0, skipped = 0;
        var report = new StringBuilder();
        foreach (var file in files)
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (!byFile.TryGetValue(stem, out string moduleName))
            {
                skipped++;
                report.AppendLine("skipped (no module with this name): " + stem + ".obj");
                continue;
            }

            var warnings = new List<string>();
            Mesh mesh = ParseObjToMesh(File.ReadAllText(file), stem, warnings);
            if (mesh == null)
            {
                skipped++;
                report.AppendLine("skipped (no faces found): " + stem + ".obj");
                continue;
            }

            string assetPath = assetDir + "/" + stem + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing)
            {
                EditorUtility.CopySerialized(mesh, existing);
                DestroyImmediate(mesh);
                mesh = existing;
                EditorUtility.SetDirty(mesh);
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
            }

            SetReplacementMesh(moduleName, mesh);
            imported++;
            foreach (var w in warnings) report.AppendLine(stem + ": " + w);
        }

        EditorUtility.SetDirty(this);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string summary = imported + " modules imported, " + skipped + " skipped.\nMeshes: " + assetDir +
                         "\n\nPress Generate to see them in the level." +
                         (report.Length > 0 ? "\n\n" + report : "");
        Debug.Log("Backrooms module kit: " + summary);
        EditorUtility.DisplayDialog("Backrooms modules", summary, "OK");
    }
#endif
}
