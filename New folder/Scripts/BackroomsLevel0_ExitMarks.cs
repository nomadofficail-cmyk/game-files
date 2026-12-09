using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - EXIT GUIDANCE
//  Hand-painted arrows and scribbled notes on the walls along the shortest route from the
//  player's spawn to the red door, plus an "EXIT" scrawl above the door itself.
//  Marks are spaced out (not a continuous trail) and get denser near the door.
//  Called from Generate() right after BuildExitDoor().
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Exit Guidance (painted arrows & notes)")]
    [Tooltip("Paint arrows and handwritten notes on the walls that lead toward the red door.")]
    public bool addExitGuidance = true;
    [Tooltip("Average number of tiles between two marks along the route (lower = more hints).")]
    [Range(3, 20)] public int guidanceSpacingTiles = 8;
    [Tooltip("Chance that an arrow also has a handwritten note under it.")]
    [Range(0f, 1f)] public float guidanceTextChance = 0.45f;
    [Tooltip("Chance that a mark is just a note with no arrow (creepy flavour text).")]
    [Range(0f, 1f)] public float guidanceTextOnlyChance = 0.15f;
    [Tooltip("Paint colour of the arrows (notes are sometimes black marker instead).")]
    public Color guidancePaintColor = new Color(0.72f, 0.04f, 0.03f, 1f);
    [Tooltip("Paint an 'EXIT' scrawl above the red door.")]
    public bool guidanceExitSign = true;
    [Tooltip("Handwritten notes. Capital letters, digits not supported. Characters supported: A-Z ! ? . - = '")]
    public string[] guidanceMessages =
    {
        "THIS WAY", "KEEP GOING", "FOLLOW THE RED", "EXIT", "DON'T STOP", "ALMOST OUT",
        "THE RED DOOR", "RED = OUT", "GO!", "DON'T LOOK BACK", "RUN"
    };

    Vector2Int exitDir;                 // direction from the exit tile toward the wall holding the red door
    int[,] exitWalkDist;                // walking distance from the spawn (filled by BuildExitDoor)
    readonly List<Object> exitMarkAssets = new List<Object>();

    static readonly string[] FallbackGuidanceMessages = { "THIS WAY", "KEEP GOING", "EXIT" };
    Mesh exitMarkQuad;

    // ---------------------------------------------------------------- build
    void BuildExitGuidance()
    {
        ClearExitMarkAssets();
        if (!addExitGuidance || !addRedExitDoor || exitTile.x < 0 || exitWalkDist == null) return;

        // ----- shortest route spawn -> exit tile, by walking back down the BFS distances
        var path = new List<Vector2Int>();
        Vector2Int cur = exitTile;
        for (int guard = 0; guard < width * height; guard++)
        {
            path.Add(cur);
            int d = exitWalkDist[cur.x, cur.y];
            if (d <= 0) break;
            bool found = false;
            for (int k = 0; k < 4; k++)
            {
                int nx = cur.x + Dirs[k].x, nz = cur.y + Dirs[k].y;
                if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                if (exitWalkDist[nx, nz] != d - 1) continue;
                cur = new Vector2Int(nx, nz);
                found = true;
                break;
            }
            if (!found) break;
        }
        path.Reverse();
        if (path.Count < 6) { if (guidanceExitSign) BuildExitSign(); return; }

        string[] msgs = (guidanceMessages != null && guidanceMessages.Length > 0) ? guidanceMessages : FallbackGuidanceMessages;

        int sinceLast = guidanceSpacingTiles - 3;          // first mark shortly after the spawn
        int lastMsg = -1;
        for (int i = 2; i < path.Count - 1; i++)
        {
            int remaining = path.Count - i;
            int spacing = remaining < 14 ? Mathf.Max(3, guidanceSpacingTiles / 2) : guidanceSpacingTiles;   // denser near the door
            sinceLast++;
            if (sinceLast < spacing) continue;

            Vector2Int p = path[i];
            if (Mathf.Abs(p.x - exitTile.x) <= 1 && Mathf.Abs(p.y - exitTile.y) <= 1) continue;
            if (occupied[p.x, p.y] || IsOriginalHallGalleryTile(p.x, p.y)) continue;
            if (ExitNearOccupied(p.x, p.y, 1)) continue;

            Vector2Int ahead = path[Mathf.Min(i + 4, path.Count - 1)];
            Vector2 v = new Vector2(ahead.x - p.x, ahead.y - p.y);
            float vlen = v.magnitude;
            if (vlen < 0.5f) continue;

            bool textOnly = rng.NextDouble() < guidanceTextOnlyChance;

            // ----- choose the wall: flat wall run next to this path tile whose arrow reads sideways
            int bestDir = -1; float bestScore = -1f; int bestSign = 1;
            for (int k = 0; k < 4; k++)
            {
                var d = Dirs[k];
                int wx = p.x + d.x, wz = p.y + d.y;
                if (!IsWall(wx, wz) || protectedTile[wx, wz] || IsOriginalHallGalleryTile(wx, wz)) continue;
                var side = new Vector2Int(-d.y, d.x);
                if (!IsWall(wx + side.x, wz + side.y) || !IsWall(wx - side.x, wz - side.y)) continue;

                Vector3 dv = new Vector3(d.x, 0f, d.y);
                Vector3 right = Vector3.Cross(Vector3.up, dv);             // what the viewer facing this wall sees as "right"
                float rx = v.x * right.x + v.y * right.z;
                float score = (textOnly ? 1f : Mathf.Abs(rx) / vlen) + (float)rng.NextDouble() * 0.05f;
                if (score > bestScore) { bestScore = score; bestDir = k; bestSign = rx >= 0f ? 1 : -1; }
            }
            if (bestDir < 0) continue;
            if (!textOnly && bestScore < 0.55f) continue;                 // no wall here where a sideways arrow would be correct

            bool withText = textOnly || rng.NextDouble() < guidanceTextChance;
            int mi = rng.Next(msgs.Length);
            if (msgs.Length > 1 && mi == lastMsg) mi = (mi + 1) % msgs.Length;
            lastMsg = mi;
            string msg = withText ? msgs[mi] : null;

            Color paint = guidancePaintColor;
            if (withText && (textOnly || rng.NextDouble() < 0.35)) paint = new Color(0.09f, 0.07f, 0.06f, 1f);   // black marker

            PlaceExitMark(p, Dirs[bestDir], msg, textOnly ? 0 : bestSign, paint, 1.25f + (float)rng.NextDouble() * 0.45f, ((float)rng.NextDouble() - 0.5f) * 1.1f);
            sinceLast = 0;
        }

        if (guidanceExitSign) BuildExitSign();
    }

    void BuildExitSign()
    {
        if (exitTile.x < 0 || (exitDir.x == 0 && exitDir.y == 0)) return;
        PlaceExitMark(exitTile, exitDir, "EXIT", 0, guidancePaintColor, 2.62f, 0f, 1.15f, 0.45f, 512, 192);
    }

    // ---------------------------------------------------------------- one decal
    // tile = floor tile next to the wall, dir = direction from that tile to the wall, arrowSign = -1 / +1 / 0 (none)
    void PlaceExitMark(Vector2Int tile, Vector2Int dir, string text, int arrowSign, Color paint, float centreHeight, float sideOffset,
                       float worldW = -1f, float worldH = -1f, int texW = -1, int texH = -1)
    {
        int markDir = System.Array.IndexOf(Dirs, dir);
        if (markDir >= 0) markedEdges.Add(EdgeKey(tile.x, tile.y, markDir));   // no window on a face that carries an arrow / note
        bool hasText = !string.IsNullOrEmpty(text);
        if (worldW < 0f) { worldW = hasText && arrowSign != 0 ? 1.9f : (hasText ? 1.7f : 1.35f); }
        if (worldH < 0f) { worldH = hasText && arrowSign != 0 ? 0.95f : (hasText ? 0.5f : 0.62f); }
        if (texW < 0) { texW = hasText && arrowSign != 0 ? 768 : 512; }
        if (texH < 0) { texH = hasText && arrowSign != 0 ? 384 : (hasText ? 160 : 256); }

        Texture2D tex = BackroomsPaintMarks.Make(rng, texW, texH, paint, text, arrowSign);
        Material mat = BuildExitMarkMaterial(tex);
        exitMarkAssets.Add(tex);
        exitMarkAssets.Add(mat);

        Vector3 dv = new Vector3(dir.x, 0f, dir.y);
        Vector3 right = Vector3.Cross(Vector3.up, dv);
        Vector3 wallFace = TileCenter(tile.x, tile.y) + dv * (tileSize * 0.5f);

        var go = new GameObject("ExitMark");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = wallFace - dv * 0.02f + right * sideOffset + Vector3.up * centreHeight;
        go.transform.localRotation = Quaternion.LookRotation(dv, Vector3.up);          // quad's visible side faces the room
        go.transform.localScale = new Vector3(worldW, worldH, 1f);

        go.AddComponent<MeshFilter>().sharedMesh = GetExitMarkQuad();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
    }

    Mesh GetExitMarkQuad()
    {
        if (exitMarkQuad != null) return exitMarkQuad;
        exitMarkQuad = new Mesh { name = "ExitMarkQuad" };
        exitMarkQuad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
        exitMarkQuad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
        exitMarkQuad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
        exitMarkQuad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        exitMarkQuad.RecalculateBounds();
        return exitMarkQuad;
    }

    // Lit (so the paint is dark where the wall is dark) with alpha-clip. Works in Built-in, URP and HDRP.
    Material BuildExitMarkMaterial(Texture2D tex)
    {
        var m = BackroomsRP.CreateLit("Exit_Mark");
        BackroomsRP.SetBaseTexture(m, tex);
        BackroomsRP.SetBaseColor(m, Color.white);
        BackroomsRP.SetMetallic(m, 0f);
        BackroomsRP.SetSmoothness(m, 0.05f);
        BackroomsRP.SetAlphaClip(m, 0.5f);
        return m;
    }

    void ClearExitMarkAssets()
    {
        foreach (var o in exitMarkAssets)
        {
            if (o == null) continue;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
        exitMarkAssets.Clear();
    }
}
