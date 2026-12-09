using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// ----------------------------------------------------------------------------
// Modular layout.
//
// Instead of carving random walkers / rooms and hoping they connect, the level
// is assembled from pre-made 15 x 15 tile modules (corridors, corners, T
// junctions, crossroads, dead ends, rooms, arch halls, mazes). The templates
// live in BackroomsModuleLibrary.cs (and optional TextAsset files).
//
// How a map is built:
//   1. The map is split into a grid of cells, 14 tiles apart. Neighbouring
//      cells share their border row, so walls between modules are one tile thick.
//   2. A growing-tree walk connects the cells (plus a few extra loops). Every
//      connection is either NARROW (1 tile) or WIDE (3 tiles).
//   3. For each cell a module (and one of its 4 rotations) is picked whose
//      sockets match the connections. Rooms / halls may be placed with some
//      sockets walled up. Cells that are never reached stay solid, which is
//      where stairs / tunnels / sunken halls get carved afterwards.
//   4. Templates are stamped into the tile map. The rest of the generator
//      (set pieces, lamps, doors, cubicles, lighting, culling...) is unchanged.
// ----------------------------------------------------------------------------
public partial class BackroomsLevel0
{
    public enum LayoutMode { Procedural, Modular }

    [Header("Layout Mode")]
    [Tooltip("Modular = assemble the map from the pre-made modules. Procedural = the old random carving.")]
    public LayoutMode layoutMode = LayoutMode.Modular;

    [Header("Modular Layout (pre-made modules)")]
    [Tooltip("Share of the module grid that becomes playable. The rest stays solid (room for stairs, tunnels and sunken halls).")]
    [Range(0.3f, 1f)] public float moduleFillRatio = 0.8f;
    [Tooltip("Extra connections between neighbouring modules, creating loops.")]
    [Range(0f, 0.6f)] public float moduleLoopChance = 0.25f;
    [Tooltip("Chance that a connection between two modules is a 3-tile wide opening instead of a 1-tile doorway.")]
    [Range(0f, 1f)] public float moduleWideChance = 0.3f;
    [Tooltip("Higher = longer straight runs of modules, lower = more branching blobs.")]
    [Range(0f, 1f)] public float moduleStraightBias = 0.55f;
    [Tooltip("Rooms and halls can be placed with unused sockets walled up. This multiplies their chance for every walled-up socket (lower = more real corridors and corners).")]
    [Range(0.02f, 1f)] public float moduleSealedPenalty = 0.3f;
    [Header("Module Category Weights")]
    [Tooltip("Corridor, Corner, Junction, Crossroad and DeadEnd modules.")]
    [Min(0f)] public float corridorWeight = 1f;
    [Min(0f)] public float roomWeight = 1f;
    [Tooltip("Arch halls.")]
    [Min(0f)] public float hallWeight = 1f;
    [Min(0f)] public float mazeWeight = 2f;
    [Header("Module Library")]
    public bool useBuiltInModules = true;
    [Tooltip("Your own module files (same text format as BackroomsModuleLibrary.cs). Drop .txt files here to add or test new models.")]
    public TextAsset[] extraModuleFiles;
    [Tooltip("Modules already contain their furniture. Turn on to also scatter random furniture on top.")]
    public bool addRandomFurnitureToModules = false;
    public bool logModuleSummary = false;

    public const int ModuleSize = 15;
    const int ModulePitch = ModuleSize - 1;
    const string ModuleValidChars = "#.PAaSsTtBbU";

    sealed class ModuleDef
    {
        public string name, category;
        public float weight = 1f;
        public bool sealable;
        public char[,] tiles;   // [x, z]
    }

    sealed class ModuleVariant
    {
        public ModuleDef def;
        public int rot;
        public char[,] g;
        public int[] edge = new int[4];   // per direction (E, N, W, S): 0 closed, 1 narrow, 2 wide, -1 invalid
    }

    struct ModuleProp { public Vector2Int tile; public char ch; }

    bool modularLayoutActive;
    char[,] moduleChars;
    readonly List<ModuleDef> moduleDefs = new List<ModuleDef>();
    readonly List<ModuleVariant> moduleVariants = new List<ModuleVariant>();
    readonly List<Vector2Int> moduleColumnTiles = new List<Vector2Int>();
    readonly List<ModuleProp> moduleFurnitureProps = new List<ModuleProp>();
    readonly List<Vector2Int> modulePodTiles = new List<Vector2Int>();

    // ------------------------------------------------------------------
    //  Library loading
    // ------------------------------------------------------------------

    [ContextMenu("Log Module Library")]
    void LogModuleLibrary()
    {
        var defs = new List<ModuleDef>();
        if (useBuiltInModules) ParseModules(BackroomsModuleLibrary.BuiltIn, defs, "built-in library");
        if (extraModuleFiles != null)
            foreach (var f in extraModuleFiles) if (f != null) ParseModules(f.text, defs, f.name);
        var counts = new SortedDictionary<string, int>();
        var sb = new StringBuilder();
        foreach (var d in defs)
        {
            counts.TryGetValue(d.category, out int n);
            counts[d.category] = n + 1;
            sb.AppendLine("  " + d.category + " / " + d.name + (d.sealable ? "  (sealable)" : ""));
        }
        var head = new StringBuilder("Backrooms module library: " + defs.Count + " modules  [");
        foreach (var kv in counts) head.Append(kv.Key + " " + kv.Value + "  ");
        head.Append("]\n");
        Debug.Log(head.ToString() + sb);
    }

    bool PrepareModules()
    {
        moduleDefs.Clear();
        moduleVariants.Clear();
        if (useBuiltInModules) ParseModules(BackroomsModuleLibrary.BuiltIn, moduleDefs, "built-in library");
        if (extraModuleFiles != null)
            foreach (var f in extraModuleFiles) if (f != null) ParseModules(f.text, moduleDefs, f.name);

        foreach (var def in moduleDefs)
        {
            var seen = new List<char[,]>();
            var all = new List<ModuleVariant>();
            bool badEdges = false;
            var g = def.tiles;
            for (int r = 0; r < 4; r++)
            {
                bool duplicate = false;
                foreach (var o in seen) if (SameTiles(o, g)) { duplicate = true; break; }
                if (!duplicate)
                {
                    seen.Add(g);
                    var v = new ModuleVariant { def = def, rot = r, g = g };
                    for (int d = 0; d < 4; d++)
                    {
                        v.edge[d] = EdgeType(g, d);
                        if (v.edge[d] < 0) badEdges = true;
                    }
                    all.Add(v);
                }
                g = RotateModule(g);
            }
            if (badEdges)
            {
                Debug.LogWarning("BackroomsLevel0: module '" + def.name + "' has an invalid socket and was skipped. " +
                                 "Border tiles must be wall, except a narrow socket (only the centre tile) or a wide socket (the 3 centre tiles).");
                continue;
            }
            moduleVariants.AddRange(all);
        }

        if (moduleVariants.Count == 0)
        {
            Debug.LogError("BackroomsLevel0: no valid modules found, falling back to the procedural layout.");
            return false;
        }

        // The map has to be a whole number of module cells (+1 for the shared outer wall).
        int cols = Mathf.Max(2, Mathf.RoundToInt((width - 1) / (float)ModulePitch));
        int rows = Mathf.Max(2, Mathf.RoundToInt((height - 1) / (float)ModulePitch));
        width = cols * ModulePitch + 1;
        height = rows * ModulePitch + 1;
        return true;
    }

    static bool SameTiles(char[,] a, char[,] b)
    {
        for (int x = 0; x < ModuleSize; x++)
            for (int z = 0; z < ModuleSize; z++)
                if (a[x, z] != b[x, z]) return false;
        return true;
    }

    static void ParseModules(string text, List<ModuleDef> into, string source)
    {
        if (string.IsNullOrEmpty(text)) return;
        var lines = text.Replace("\r", "").Split('\n');
        ModuleDef cur = null;
        var rows = new List<string>();

        void Flush()
        {
            if (cur == null) return;
            bool ok = rows.Count == ModuleSize;
            for (int i = 0; ok && i < rows.Count; i++) if (rows[i].Length != ModuleSize) ok = false;
            if (!ok)
            {
                Debug.LogWarning("BackroomsLevel0: module '" + cur.name + "' in " + source + " needs exactly " +
                                 ModuleSize + " rows of " + ModuleSize + " characters. Skipped.");
            }
            else
            {
                cur.tiles = new char[ModuleSize, ModuleSize];
                for (int r = 0; r < ModuleSize; r++)
                    for (int x = 0; x < ModuleSize; x++)
                    {
                        char c = rows[r][x];
                        if (ModuleValidChars.IndexOf(c) < 0)
                        {
                            Debug.LogWarning("BackroomsLevel0: unknown character '" + c + "' in module '" + cur.name + "', treated as wall.");
                            c = '#';
                        }
                        cur.tiles[x, ModuleSize - 1 - r] = c;   // top row = +Z
                    }
                into.Add(cur);
            }
            cur = null;
            rows.Clear();
        }

        foreach (var raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//")) continue;
            if (line[0] == '@')
            {
                Flush();
                var parts = line.Substring(1).Split('|');
                cur = new ModuleDef { name = parts[0].Trim(), category = parts.Length > 1 ? parts[1].Trim() : "Room" };
                if (parts.Length > 2 && float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float w)) cur.weight = w;
                if (parts.Length > 3) { string sl = parts[3].Trim().ToLowerInvariant(); cur.sealable = sl == "1" || sl == "true" || sl == "yes"; }
            }
            else if (cur != null)
            {
                rows.Add(line);
            }
        }
        Flush();
    }

    // 90 degrees counter-clockwise: east -> north -> west -> south.
    static char[,] RotateModule(char[,] g)
    {
        var n = new char[ModuleSize, ModuleSize];
        for (int x = 0; x < ModuleSize; x++)
            for (int z = 0; z < ModuleSize; z++)
                n[ModuleSize - 1 - z, x] = SwapAxis(g[x, z]);
        return n;
    }

    static char SwapAxis(char c)
    {
        switch (c)
        {
            case 'S': return 's'; case 's': return 'S';
            case 'T': return 't'; case 't': return 'T';
            case 'B': return 'b'; case 'b': return 'B';
            default: return c;
        }
    }

    static void EdgeTile(int d, int k, out int x, out int z)
    {
        switch (d)
        {
            case 0: x = ModuleSize - 1; z = k; break;
            case 1: x = k; z = ModuleSize - 1; break;
            case 2: x = 0; z = k; break;
            default: x = k; z = 0; break;
        }
    }

    // 0 = closed, 1 = narrow socket, 2 = wide socket, -1 = malformed
    static int EdgeType(char[,] g, int d)
    {
        bool o6 = false, o7 = false, o8 = false;
        int other = 0;
        for (int k = 0; k < ModuleSize; k++)
        {
            EdgeTile(d, k, out int x, out int z);
            if (g[x, z] != '.') continue;
            if (k == 6) o6 = true; else if (k == 7) o7 = true; else if (k == 8) o8 = true; else other++;
        }
        if (other > 0) return -1;
        if (!o6 && !o7 && !o8) return 0;
        if (!o6 && o7 && !o8) return 1;
        if (o6 && o7 && o8) return 2;
        return -1;
    }

    // req[d]: 0 = no connection, 1 = narrow connection, 2 = wide connection.
    // A wide socket can serve a narrow connection (its outer two tiles get walled up).
    static bool VariantMatches(ModuleVariant v, int[] req)
    {
        for (int d = 0; d < 4; d++)
        {
            int e = v.edge[d];
            if (e < 0) return false;
            int r = req[d];
            if (r == 0) { if (e != 0 && !v.def.sealable) return false; }
            else if (r == 1) { if (e < 1) return false; }
            else if (e != 2) return false;
        }
        return true;
    }

    float CategoryWeight(string category)
    {
        switch (category.ToLowerInvariant())
        {
            case "room": return roomWeight;
            case "hall": return hallWeight;
            case "maze": return mazeWeight;
            default: return corridorWeight;
        }
    }

    // ------------------------------------------------------------------
    //  Assembly
    // ------------------------------------------------------------------

    void AssembleModules()
    {
        int cols = (width - 1) / ModulePitch, rows = (height - 1) / ModulePitch;
        var used = new bool[cols, rows];
        var conn = new int[cols, rows, 4];
        var chosen = new ModuleVariant[cols, rows];

        void Connect(int x, int z, int d, int type)
        {
            conn[x, z, d] = type;
            conn[x + Dirs[d].x, z + Dirs[d].y, (d + 2) % 4] = type;
        }

        // 1. Growing-tree walk over the cell grid.
        int target = Mathf.Clamp(Mathf.RoundToInt(cols * rows * moduleFillRatio), 1, cols * rows);
        int sx = cols / 2, sz = rows / 2;
        used[sx, sz] = true;
        int count = 1;
        var frontier = new List<Vector3Int>();   // (cell x, cell z, direction)
        for (int d = 0; d < 4; d++) frontier.Add(new Vector3Int(sx, sz, d));

        while (frontier.Count > 0 && count < target)
        {
            int i = rng.NextDouble() < moduleStraightBias ? frontier.Count - 1 : rng.Next(frontier.Count);
            var f = frontier[i];
            frontier.RemoveAt(i);
            int nx = f.x + Dirs[f.z].x, nz = f.y + Dirs[f.z].y;
            if (nx < 0 || nz < 0 || nx >= cols || nz >= rows || used[nx, nz]) continue;
            used[nx, nz] = true;
            count++;
            Connect(f.x, f.y, f.z, rng.NextDouble() < moduleWideChance ? 2 : 1);

            int back = (f.z + 2) % 4;
            var others = new List<int>(2);
            for (int d = 0; d < 4; d++) if (d != back && d != f.z) others.Add(d);
            if (rng.Next(2) == 0) { int tmp = others[0]; others[0] = others[1]; others[1] = tmp; }
            foreach (int d in others) frontier.Add(new Vector3Int(nx, nz, d));
            frontier.Add(new Vector3Int(nx, nz, f.z));   // straight ahead is tried first
        }

        // 2. Extra loops between neighbouring used cells.
        for (int x = 0; x < cols; x++)
            for (int z = 0; z < rows; z++)
            {
                if (!used[x, z]) continue;
                for (int d = 0; d < 2; d++)
                {
                    int nx = x + Dirs[d].x, nz = z + Dirs[d].y;
                    if (nx >= cols || nz >= rows || !used[nx, nz] || conn[x, z, d] != 0) continue;
                    if (rng.NextDouble() < moduleLoopChance)
                        Connect(x, z, d, rng.NextDouble() < moduleWideChance ? 2 : 1);
                }
            }

        // 3. Pick a module for every used cell, in random order.
        var order = new List<Vector2Int>();
        for (int x = 0; x < cols; x++) for (int z = 0; z < rows; z++) if (used[x, z]) order.Add(new Vector2Int(x, z));
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            var tmp = order[i]; order[i] = order[j]; order[j] = tmp;
        }

        var req = new int[4];
        foreach (var cell in order)
        {
            for (int d = 0; d < 4; d++) req[d] = conn[cell.x, cell.y, d];
            var pick = PickModuleVariant(req, chosen, cell.x, cell.y, cols, rows);
            if (pick == null)
            {
                // No module has wide sockets in this pattern: downgrade the wide
                // connections to narrow. Any placed neighbour can still serve them.
                for (int d = 0; d < 4; d++)
                    if (req[d] == 2) Connect(cell.x, cell.y, d, 1);
                for (int d = 0; d < 4; d++) req[d] = conn[cell.x, cell.y, d];
                pick = PickModuleVariant(req, chosen, cell.x, cell.y, cols, rows);
            }
            if (pick == null)
            {
                Debug.LogWarning("BackroomsLevel0: no module fits cell " + cell + " - add a sealable room to the library.");
                continue;
            }
            chosen[cell.x, cell.y] = pick;
        }

        // 3b. Make sure the original Hall_Arch_Gallery model is part of the level (BackroomsLevel0_HallGallery.cs).
        EnsureHallArchGalleryPlaced(chosen, conn, cols, rows);

        // 4. Stamp the templates into one char grid.
        moduleChars = new char[width, height];   // '\0' = not written yet
        for (int cx = 0; cx < cols; cx++)
            for (int cz = 0; cz < rows; cz++)
            {
                var v = chosen[cx, cz];
                if (v == null) continue;
                var g = (char[,])v.g.Clone();

                for (int d = 0; d < 4; d++)
                {
                    int type = conn[cx, cz, d];
                    for (int k = 0; k < ModuleSize; k++)
                    {
                        EdgeTile(d, k, out int ex, out int ez);
                        if (type == 0) g[ex, ez] = '#';                                // no connection: wall it up
                        else if (type == 1 && k != 7 && g[ex, ez] == '.') g[ex, ez] = '#';   // narrow doorway in a wide socket
                    }
                }

                for (int i = 0; i < ModuleSize; i++)
                    for (int j = 0; j < ModuleSize; j++)
                    {
                        int wx = cx * ModulePitch + i, wz = cz * ModulePitch + j;
                        char ch = g[i, j];
                        bool border = i == 0 || j == 0 || i == ModuleSize - 1 || j == ModuleSize - 1;
                        if (border) { if (ch == '#' || moduleChars[wx, wz] == '\0') moduleChars[wx, wz] = ch; }   // wall wins on shared rows
                        else moduleChars[wx, wz] = ch;
                    }
            }

        // 5. Convert the char grid into the generator's tile data.
        moduleColumnTiles.Clear();
        moduleFurnitureProps.Clear();
        modulePodTiles.Clear();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < height; z++)
            {
                char ch = moduleChars[x, z];
                if (ch == '\0') { ch = '#'; moduleChars[x, z] = ch; }
                switch (ch)
                {
                    case '#': map[x, z] = 1; break;
                    case 'A': map[x, z] = 1; protectedTile[x, z] = true; break;
                    case 'a': map[x, z] = 0; protectedTile[x, z] = true; occupied[x, z] = true; break;
                    case 'P': map[x, z] = 0; moduleColumnTiles.Add(new Vector2Int(x, z)); break;
                    case 'U': map[x, z] = 0; modulePodTiles.Add(new Vector2Int(x, z)); break;
                    case '.': map[x, z] = 0; break;
                    default: map[x, z] = 0; moduleFurnitureProps.Add(new ModuleProp { tile = new Vector2Int(x, z), ch = ch }); break;
                }
            }

        RegisterModulePlacements(chosen, conn, cols, rows);   // edited models from Blender (BackroomsLevel0_ModuleKit.cs)
        BuildModuleArches();

        if (logModuleSummary)
        {
            var counts = new SortedDictionary<string, int>();
            foreach (var v in chosen)
            {
                if (v == null) continue;
                counts.TryGetValue(v.def.name, out int n);
                counts[v.def.name] = n + 1;
            }
            var sb = new StringBuilder("Backrooms modular layout: " + count + " of " + (cols * rows) + " cells used (" + cols + " x " + rows + ")\n");
            foreach (var kv in counts) sb.AppendLine("  " + kv.Key + " x" + kv.Value);
            Debug.Log(sb.ToString());
        }
    }

    ModuleVariant PickModuleVariant(int[] req, ModuleVariant[,] chosen, int cx, int cz, int cols, int rows)
    {
        var list = new List<ModuleVariant>();
        var weights = new List<float>();
        float total = 0f;

        foreach (var v in moduleVariants)
        {
            if (!VariantMatches(v, req)) continue;

            int sealedSockets = 0;
            for (int d = 0; d < 4; d++) if (req[d] == 0 && v.edge[d] > 0) sealedSockets++;
            float w = v.def.weight * CategoryWeight(v.def.category) * Mathf.Pow(moduleSealedPenalty, sealedSockets);

            // Avoid the same model twice in a row for variety.
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + Dirs[d].x, nz = cz + Dirs[d].y;
                if (nx < 0 || nz < 0 || nx >= cols || nz >= rows) continue;
                var n = chosen[nx, nz];
                if (n != null && n.def == v.def) w *= 0.3f;
            }

            list.Add(v);
            weights.Add(Mathf.Max(0f, w));
            total += Mathf.Max(0f, w);
        }

        if (list.Count == 0) return null;
        if (total <= 0f) return list[rng.Next(list.Count)];
        double r = rng.NextDouble() * total;
        for (int i = 0; i < list.Count; i++)
        {
            r -= weights[i];
            if (r <= 0) return list[i];
        }
        return list[list.Count - 1];
    }

    // Finds every run of 'a' tiles and builds its curved arch (same geometry as the procedural arch halls).
    void BuildModuleArches()
    {
        var done = new bool[width, height];
        for (int x = 0; x < width; x++)
            for (int z = 0; z < height; z++)
            {
                if (moduleChars[x, z] != 'a' || done[x, z]) continue;
                bool alongX;
                if (ModuleCharIs(x + 1, z, 'a')) alongX = true;
                else if (ModuleCharIs(x, z + 1, 'a')) alongX = false;
                else alongX = ModuleIsDivider(x - 1, z) || ModuleIsDivider(x + 1, z);

                var step = alongX ? new Vector2Int(1, 0) : new Vector2Int(0, 1);
                var p = new Vector2Int(x, z);
                int n = 0;
                while (ModuleCharIs(p.x, p.y, 'a') && !done[p.x, p.y])
                {
                    done[p.x, p.y] = true;
                    n++;
                    p += step;
                }
                BuildArchOpening(new Vector2Int(x, z), n, alongX);
            }
    }

    bool ModuleCharIs(int x, int z, char c) => x >= 0 && z >= 0 && x < width && z < height && moduleChars[x, z] == c;
    bool ModuleIsDivider(int x, int z) => ModuleCharIs(x, z, 'A') || ModuleCharIs(x, z, 'a');

    // ------------------------------------------------------------------
    //  Props drawn in the templates
    // ------------------------------------------------------------------

    // Columns, sofas, tables and benches ('P', 'S/s', 'T/t', 'B/b').
    void ApplyModuleProps()
    {
        float ps = tileSize * 0.28f;
        foreach (var t in moduleColumnTiles)
        {
            if (map[t.x, t.y] != 0 || occupied[t.x, t.y]) continue;
            occupied[t.x, t.y] = true;
            boxes.Add(new Box { tile = t, c = TileCenter(t.x, t.y) + Vector3.up * wallHeight * 0.5f, s = new Vector3(ps, wallHeight, ps) });
        }

        if (!generateFurniture) return;
        foreach (var p in moduleFurnitureProps)
        {
            var t = p.tile;
            if (map[t.x, t.y] != 0 || occupied[t.x, t.y]) continue;
            bool alongX = p.ch == 'S' || p.ch == 'T' || p.ch == 'B';
            switch (p.ch)
            {
                case 'S': case 's': AddSofa(t, alongX); break;
                case 'T': case 't': AddTable(t, alongX); break;
                default: AddBench(t, alongX); break;
            }
            occupied[t.x, t.y] = true;
        }
    }

    // Cubicle pods: every connected 2 x N block of 'U' tiles becomes one pod.
    // Called from AddOfficeDetails, after podTile / pierTile exist.
    void ApplyModulePods()
    {
        if (modulePodTiles.Count == 0) return;
        var left = new HashSet<Vector2Int>(modulePodTiles);
        var stack = new Stack<Vector2Int>();

        while (left.Count > 0)
        {
            Vector2Int first = default;
            foreach (var t in left) { first = t; break; }

            var group = new List<Vector2Int>();
            left.Remove(first);
            stack.Push(first);
            while (stack.Count > 0)
            {
                var c = stack.Pop();
                group.Add(c);
                for (int d = 0; d < 4; d++)
                {
                    var n = c + Dirs[d];
                    if (left.Remove(n)) stack.Push(n);
                }
            }

            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            foreach (var t in group)
            {
                minX = Mathf.Min(minX, t.x); maxX = Mathf.Max(maxX, t.x);
                minZ = Mathf.Min(minZ, t.y); maxZ = Mathf.Max(maxZ, t.y);
            }
            if (IsReplacedTile(minX, minZ)) continue;   // the module was replaced by an edited model
            int w = maxX - minX + 1, h = maxZ - minZ + 1;
            if (w * h != group.Count || Mathf.Min(w, h) != 2)
            {
                Debug.LogWarning("BackroomsLevel0: a cubicle pod ('U' tiles) must be a 2 x N rectangle. Skipped one at " + new Vector2Int(minX, minZ));
                continue;
            }

            bool alongX = w >= h;
            int n2 = alongX ? w : h;
            int a0 = alongX ? minX : minZ;
            int b0 = alongX ? minZ : minX;

            for (int a = a0 - 1; a <= a0 + n2; a++)
                for (int b = b0 - 1; b <= b0 + 2; b++)
                {
                    int tx = alongX ? a : b, tz = alongX ? b : a;
                    if (tx >= 0 && tz >= 0 && tx < width && tz < height) podTile[tx, tz] = true;
                }

            if (detailedCubicles) BuildDetailedPod(alongX, n2, a0, b0);
            else BuildSimplePod(alongX, n2, a0, b0);
        }
    }
}
