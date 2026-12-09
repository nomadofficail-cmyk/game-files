using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  BackroomsLevel0 - WINDOWS in the walls (white drifting fog outside)
//  Chosen in BuildChunks (BackroomsLevel0.cs) right before the meshes are built:
//    ChooseWindows()  picks wall faces,  AddWindowFace()  replaces the flat wall quad of such a face by
//    wall pieces around an opening + inner reveal + frame/sill + a fog pane (Resources/BackroomsWindowFog.shader).
//  The pane is a wall-chunk submesh, so it is part of the chunk collider (you cannot walk into it),
//  and the FOV culling manager already handles it like any other wall.
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Windows (white fog outside)")]
    public bool addWindows = true;
    [Tooltip("Chance that an eligible wall face gets a window. Spacing rules below still apply.")]
    [Range(0f, 1f)] public float windowChance = 0.32f;
    [Tooltip("Windows on the same wall are at least this many tiles apart (2 = never directly next to each other).")]
    [Range(1, 6)] public int windowMinSpacingTiles = 2;
    [Min(0)] public int windowMaxCount = 700;
    [Range(0.6f, 2.6f)] public float windowWidth = 1.9f;
    [Range(0.6f, 2.0f)] public float windowHeight = 1.2f;
    [Tooltip("Height of the sill above the floor (m).")]
    [Range(0.4f, 1.6f)] public float windowSillHeight = 0.95f;
    [Tooltip("How deep the opening is cut into the wall before the fog pane (m).")]
    [Range(0.1f, 0.8f)] public float windowDepth = 0.3f;
    [Tooltip("Optional. Leave empty to use Resources/BackroomsWindowFog.shader.")]
    public Material windowFogMaterial;
    public Color windowFogTint = new Color(0.93f, 0.96f, 1f, 1f);
    [Range(0.6f, 1.6f)] public float windowFogBrightness = 1.12f;
    [Tooltip("How visible the grey mist patches are against the white.")]
    [Range(0f, 0.6f)] public float windowMist = 0.28f;
    [Range(0f, 0.3f)] public float windowMistSpeed = 0.045f;

    [Header("Window light (the only light source besides the lamps)")]
    [Tooltip("Every window glows pure white and lights the room in front of it.")]
    public bool windowsEmitLight = true;
    [Tooltip("Legacy-scale intensity of the light behind each window (1 = same scale as lampIntensity).")]
    [Range(0f, 6f)] public float windowLightIntensity = 1.6f;
    [Range(2f, 30f)] public float windowLightRange = 10f;
    public Color windowLightColor = new Color(0.96f, 0.98f, 1f);
    [Tooltip("Safety cap on realtime window lights.")]
    [Min(0)] public int windowLightMax = 200;
    [Tooltip("OFF = the window is a flat, completely white glowing pane. ON = drifting mist shader (Resources/BackroomsWindowFog.shader).")]
    public bool windowUseMistShader = false;
    [Tooltip("How bright the white pane glows (1 = white at the game exposure, 3 = blown out).")]
    [Range(0.5f, 6f)] public float windowPaneGlow = 3f;

    [Header("Rain on the glass")]
    [Tooltip("Realistic rain on the glass of every window (Resources/BackroomsWindowRain.shader). Wins over the mist shader.")]
    public bool windowRain = true;
    [Range(0f, 1f)] public float windowRainAmount = 0.75f;
    [Range(0f, 1.5f)] public float windowRainSpeed = 0.35f;
    [Tooltip("Bigger value = smaller drops.")]
    [Range(0.6f, 4f)] public float windowRainScale = 1.6f;
    [Range(0f, 0.4f)] public float windowRainHaze = 0.14f;
    [Range(0f, 2f)] public float windowRainContrast = 1.0f;
    [Tooltip("Gusts: the rain gets heavier and lighter over time and the whole sheet speeds up and slows down a little.")]
    [Range(0f, 1f)] public float windowRainGust = 0.6f;
    [Tooltip("How visible the rain falling outside the window is (you see it through the drops and the trails they wipe).")]
    [Range(0f, 1f)] public float windowRainStreaks = 0.6f;
    [Tooltip("Colour of the overcast sky seen through the glass (cold grey-blue).")]
    public Color windowSkyTint = new Color(0.66f, 0.73f, 0.82f, 1f);
    [Tooltip("Brightness of the sky seen through the glass (1 = like a white wall at the game exposure).")]
    [Range(0.2f, 3f)] public float windowSkyGlow = 0.95f;

    [Header("Area light in every window (light from outside)")]
    [Tooltip("A rectangular area light, the size of the window, sits right in front of the glass and shines into the room. " +
             "The light comes from the whole window, so it is soft and shadows have natural blurry edges. Replaces the old point light.")]
    public bool windowAreaLight = true;
    [Tooltip("Brightness as a multiple of the 'white' luminance at the game exposure. 1 = as bright as a white wall. Low = gloomy.")]
    [Range(0f, 8f)] public float windowAreaIntensity = 2f;
    [Tooltip("How far the light reaches (m). Light fades with distance by itself; this is only the hard cut-off.")]
    [Range(5f, 80f)] public float windowAreaRange = 40f;
    [Tooltip("Cold, overcast daylight colour.")]
    public Color windowAreaColor = new Color(0.62f, 0.72f, 0.88f);
    [Tooltip("Does the area light cast shadows? (Costly: the shadow budget in BackroomsLevel0_Perf.cs limits how many cast at once. HDRP: enable the Area Light Shadow Atlas in the HDRP asset.)")]
    public bool windowAreaShadows = true;

    [Header("Window light stability (anti-flicker)")]
    [Tooltip("ON: window lights are managed by their own stable system. They are NOT part of the lamp shadow budget and NOT touched by FOV culling any more. " +
             "Only the nearest window lights are on, ALWAYS with full shadows, and they fade in/out smoothly - no popping, no light leaking through walls.")]
    public bool stabilizeWindowLights = true;
    [Tooltip("Max number of window lights that are on (and cast shadows) at the same time. Lower = more FPS.")]
    [Range(2, 40)] public int windowLightsActive = 12;
    [Tooltip("Window lights farther than this (m) from the camera are completely off.")]
    [Min(5f)] public float windowLightActiveRadius = 26f;
    [Tooltip("Where the distance fade starts, as a fraction of the radius. The light dims smoothly from here to the radius.")]
    [Range(0.2f, 0.95f)] public float windowLightFadeStart = 0.6f;
    [Tooltip("Seconds a window light takes to fade fully in or out.")]
    [Min(0.1f)] public float windowLightFadeSeconds = 0.9f;
    [Tooltip("How often (seconds) the nearest window lights are re-evaluated.")]
    [Min(0.05f)] public float windowLightInterval = 0.15f;

    [Header("Sunlight only through the windows")]
    [Tooltip("ON: put your own Directional Light in the scene. Walls, ceilings and floors fully block its light (and shadow), " +
             "ONLY the window openings let it through. The built-in point light behind each window is turned off.")]
    public bool windowsPassSunlight = true;
    [Tooltip("How much thicker than the paper-thin wall quads the invisible light blockers are (m). Increase if light still leaks at corners.")]
    [Range(0.1f, 0.6f)] public float lightBlockerThickness = 0.3f;

    const int SubFog = 6;                                           // 7th submesh of a wall chunk (only when windows exist)
    readonly HashSet<int> windowEdges = new HashSet<int>();         // EdgeKey(x, z, dir) of every wall face with a window
    readonly HashSet<int> markedEdges = new HashSet<int>();         // wall faces that already carry an exit arrow / note / sign
    Material windowMat;
    bool windowMatOwned;
    readonly HashSet<int> windowLightKeys = new HashSet<int>();

    // ---------------------------------------------------------------- light blockers
    // Everything the generator builds is made of paper-thin one-sided quads. A directional light leaks through those
    // (from behind, and along seams). So every floor tile gets an invisible, shadow-only floor slab + ceiling slab, and
    // every plain wall face a thick wall slab. Windows get theirs around the opening (AddWindowFace).
    void AddLightBlockersTile(MeshBuilder sb, Vector3 c, float hs)
    {
        if (sb == null || !windowsPassSunlight) return;
        float th = lightBlockerThickness, ts = tileSize, over = 0.15f;
        sb.Box(0, c + Vector3.up * (-th * 0.5f), new Vector3(ts + over * 2f, th, ts + over * 2f), wallHeight, ts);                       // floor slab
        sb.Box(0, c + Vector3.up * (wallHeight + th * 0.5f), new Vector3(ts + over * 2f, th, ts + over * 2f), wallHeight, ts);          // ceiling slab
    }

    void AddLightBlockersWall(MeshBuilder sb, Vector3 c, int d, float hs)
    {
        if (sb == null || !windowsPassSunlight) return;
        float th = lightBlockerThickness, ts = tileSize, over = 0.15f;
        Vector3 dir = new Vector3(Dirs[d].x, 0f, Dirs[d].y);
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        float len = ts + over * 2f, hgt = wallHeight + 0.8f;
        Vector3 ctr = c + dir * (hs + th * 0.5f) + Vector3.up * (wallHeight * 0.5f);
        Vector3 size = new Vector3(Mathf.Abs(right.x) * len + Mathf.Abs(dir.x) * th, hgt, Mathf.Abs(right.z) * len + Mathf.Abs(dir.z) * th);
        sb.Box(0, ctr, size, wallHeight, ts);
    }

    // The blocker mesh of one chunk: renders nothing, only casts shadows. Not part of the collider.
    void BuildLightBlockerChunk(int cx, int cz, MeshBuilder sb)
    {
        if (sb == null || sb.v.Count == 0 || mats == null || mats.Length == 0) return;
        var go = new GameObject($"LightBlocker_{cx}_{cz}");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = sb.Build();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { mats[0] };       // any lit material: it only needs a shadow-caster pass
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    // ---------------------------------------------------------------- selection
    void ChooseWindows()
    {
        windowEdges.Clear();
        windowRainSpots.Clear();   // rain sound positions (BackroomsLevel0_WindowRainAudio.cs)
        windowLightKeys.Clear();
        MarkWindowLightsDirty();
        if (windowMat != null && windowMatOwned) { if (Application.isPlaying) Destroy(windowMat); else DestroyImmediate(windowMat); }
        windowMat = null; windowMatOwned = false;
        if (!addWindows || map == null || windowChance <= 0f) return;

        // tiles that already hold something against a wall: furniture, pillars, door frames, sofas, cubicles ...
        var busy = new HashSet<Vector2Int>();
        foreach (var b in boxes) busy.Add(b.tile);
        foreach (var d in doorSpots) busy.Add(d.tile);
        foreach (var s in sofaSpots) busy.Add(s.tile);

        int count = 0;
        for (int x = 1; x < width - 1 && count < windowMaxCount; x++)
            for (int z = 1; z < height - 1 && count < windowMaxCount; z++)
            {
                if (map[x, z] != 0 || occupied[x, z] || protectedTile[x, z]) continue;
                if (busy.Contains(new Vector2Int(x, z))) continue;
                if (IsReplacedTile(x, z) || IsOriginalHallGalleryTile(x, z)) continue;
                if (setPieceReserved != null && setPieceReserved[x, z]) continue;
                if (podTile != null && podTile[x, z]) continue;
                if (exitTile.x >= 0 && Mathf.Abs(x - exitTile.x) <= 1 && Mathf.Abs(z - exitTile.y) <= 1) continue;   // keep the red door's surroundings clean

                for (int d = 0; d < 4 && count < windowMaxCount; d++)
                {
                    int wx = x + Dirs[d].x, wz = z + Dirs[d].y;
                    if (wx < 0 || wz < 0 || wx >= width || wz >= height) continue;
                    if (map[wx, wz] != 1 || protectedTile[wx, wz] || IsOriginalHallGalleryTile(wx, wz)) continue;
                    int key = EdgeKey(x, z, d);
                    if (openEdges.Contains(key) || markedEdges.Contains(key)) continue;

                    // spacing along the wall + a little rhythm: a window two tiles back makes another one likelier
                    Vector2Int side = new Vector2Int(-Dirs[d].y, Dirs[d].x);
                    bool tooClose = false, rhythm = false;
                    for (int k = 1; k <= 2; k++)
                        foreach (int sg in new[] { -1, 1 })
                        {
                            int sx = x + side.x * k * sg, sz = z + side.y * k * sg;
                            if (sx < 0 || sz < 0 || sx >= width || sz >= height) continue;
                            if (!windowEdges.Contains(EdgeKey(sx, sz, d))) continue;
                            if (k < windowMinSpacingTiles) tooClose = true; else if (k == 2) rhythm = true;
                        }
                    if (tooClose) continue;

                    double chance = rhythm ? Mathf.Min(0.75f, windowChance * 1.8f) : windowChance;
                    if (rng.NextDouble() >= chance) continue;
                    windowEdges.Add(key);
                    count++;
                }
            }

        if (windowEdges.Count > 0) windowMat = CreateWindowFogMaterial();
    }

    Material CreateWindowFogMaterial()
    {
        if (windowFogMaterial) return windowFogMaterial;
        Material m = null;
        if (windowRain)
        {
            Shader rs = Resources.Load<Shader>("BackroomsWindowRain");
            if (rs == null) rs = Shader.Find("Backrooms/WindowRain");
            if (rs != null && rs.isSupported)
            {
                m = new Material(rs);
                m.name = "Window_Rain";
                m.SetColor("_Tint", windowSkyTint);
                m.SetFloat("_Brightness", 1f);
                m.SetFloat("_Rain", windowRainAmount);
                m.SetFloat("_Speed", windowRainSpeed);
                m.SetFloat("_Scale", windowRainScale);
                m.SetFloat("_Haze", windowRainHaze);
                m.SetFloat("_DropContrast", windowRainContrast);
                m.SetFloat("_Gust", windowRainGust);
                m.SetFloat("_Streaks", windowRainStreaks);
                if (m.HasProperty("_WhiteNits")) m.SetFloat("_WhiteNits", BackroomsRP.HdrpWhiteNits * windowSkyGlow);
            }
        }
        if (m == null && windowUseMistShader)
        {
            Shader sh = Resources.Load<Shader>("BackroomsWindowFog");
            if (sh == null) sh = Shader.Find("Backrooms/WindowFog");
            if (sh != null && sh.isSupported)
            {
                m = new Material(sh);
                m.SetColor("_Tint", windowFogTint);
                m.SetFloat("_Brightness", windowFogBrightness);
                m.SetFloat("_Mist", windowMist);
                m.SetFloat("_Speed", windowMistSpeed);
                if (m.HasProperty("_WhiteNits")) m.SetFloat("_WhiteNits", BackroomsRP.HdrpWhiteNits * windowPaneGlow);
            }
        }
        // default: completely white, self-lit pane (pipeline-correct, no custom shader involved)
        if (m == null) m = BackroomsRP.CreateUnlit(windowFogTint, windowPaneGlow, "Window_White");
        windowMatOwned = m != null;
        return m;
    }

    // Rectangle area light the size of the window, 3 cm in front of the wall plane, facing into the room.
    void AddWindowAreaLight(Vector3 p, Vector3 into, float w, float h)
    {
        var go = new GameObject("Window_AreaLight");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = p;
        go.transform.localRotation = Quaternion.LookRotation(into, Vector3.up);   // a rectangle light shines along its forward axis
        var l = go.AddComponent<Light>();
        if (!BackroomsRP.InitAreaLight(l, new Vector2(w, h), BackroomsRP.HdrpWhiteNits * windowAreaIntensity))
        {
            // no area lights available here: old point light, a little way into the room
            l.type = LightType.Point;
            BackroomsRP.InitLight(l);
            go.transform.localPosition = p + into * 0.32f;
            BackroomsRP.SetLightIntensity(l, windowLightIntensity);
            l.range = windowLightRange;
            l.color = windowLightColor;
        }
        else
        {
            l.range = windowAreaRange;
            l.color = windowAreaColor;
        }
        l.shadows = windowAreaShadows ? LightShadows.Soft : LightShadows.None;
        l.shadowStrength = 1f;
        ZeroLightShadowBias(l);
        if (Application.isPlaying && stabilizeWindowLights) l.enabled = false;   // UpdateWindowLights() fades in the nearest ones
    }

    void AddWindowLight(Vector3 p)
    {
        var go = new GameObject("Window_Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = p;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        BackroomsRP.InitLight(l);
        l.range = windowLightRange;
        BackroomsRP.SetLightIntensity(l, windowLightIntensity);
        l.color = windowLightColor;
        l.shadows = LightShadows.Soft;      // UpdateWindowLights() limits how many are on at once
        l.shadowStrength = 1f;
        ZeroLightShadowBias(l);
        if (Application.isPlaying && stabilizeWindowLights) l.enabled = false;
    }

    // ---------------------------------------------------------------- stable window light manager
    // Why the lights used to flicker: they shared the 16 shadow slots of the lamp shadow budget (shadow toggled None <-> Soft and
    // the strength faded, so a light suddenly lit the rooms BEHIND the walls and popped), and FOV culling switched them on/off.
    // Now: the nearest N window lights are on with full shadows, all others are completely off, and every change is a slow fade of
    // the light's dimmer. A light only ever changes brightness, never its shadow mode, so nothing pops.
    Light[] wlLights = new Light[0];
    Vector3[] wlPos = new Vector3[0];
    float[] wlBase = new float[0];       // Light.intensity at collect time (only used when the pipeline has no dimmer)
    float[] wlCur = new float[0];        // current brightness multiplier 0..1
    float[] wlGoal = new float[0];       // target multiplier 0..1 (0 = off)
    bool[] wlWant = new bool[0];
    float[] wlDistSq = new float[0];
    readonly List<int> wlCandidates = new List<int>();
    System.Comparison<int> wlCompare;
    Transform wlViewer;
    float wlNextTick;
    bool wlDirty = true, wlSnap = true, wlWasStabilizing;
    int wlDirtyFrame = -1;

    void MarkWindowLightsDirty()
    {
        wlDirty = true;
        wlDirtyFrame = Time.frameCount;
        wlSnap = true;
        wlLights = new Light[0];
    }

    static bool IsWindowLight(Light l) { return l != null && l.name.StartsWith("Window_"); }

    void CollectWindowLights()
    {
        wlDirty = false;
        var found = GetComponentsInChildren<Light>(true);
        var list = new List<Light>();
        for (int i = 0; i < found.Length; i++) if (IsWindowLight(found[i])) list.Add(found[i]);

        int n = list.Count;
        wlLights = list.ToArray();
        wlPos = new Vector3[n]; wlBase = new float[n]; wlCur = new float[n]; wlGoal = new float[n];
        wlWant = new bool[n]; wlDistSq = new float[n];
        for (int i = 0; i < n; i++)
        {
            var l = wlLights[i];
            wlPos[i] = l.transform.position;
            wlBase[i] = l.intensity;
            wlCur[i] = l.enabled ? 1f : 0f;
        }
        wlCompare = (a, b) => wlDistSq[a].CompareTo(wlDistSq[b]);
        wlNextTick = 0f;
        wlSnap = true;
    }

    void SetWindowLightLevel(int i, float level)
    {
        var l = wlLights[i];
        if (l == null) return;
        if (level <= 0.001f) { if (l.enabled) l.enabled = false; return; }
        if (!l.enabled) l.enabled = true;
        if (!BackroomsRP.SetLightDimmer(l, level)) l.intensity = wlBase[i] * level;
    }

    void RestoreAllWindowLights()
    {
        for (int i = 0; i < wlLights.Length; i++) { wlCur[i] = 1f; wlGoal[i] = 1f; SetWindowLightLevel(i, 1f); }
    }

    void UpdateWindowLights()
    {
        if (!Application.isPlaying) return;
        if (wlDirty && Time.frameCount > wlDirtyFrame) CollectWindowLights();
        if (wlLights.Length == 0) return;

        if (wlViewer == null) wlViewer = FindShadowBudgetViewer();
        if (!stabilizeWindowLights || wlViewer == null)
        {
            // original behaviour: every window light simply on
            if (wlWasStabilizing || wlSnap) { RestoreAllWindowLights(); wlWasStabilizing = false; wlSnap = false; }
            return;
        }
        wlWasStabilizing = true;

        float now = Time.unscaledTime;
        if (now >= wlNextTick)
        {
            wlNextTick = now + windowLightInterval;
            ReassessWindowLights(wlViewer.position);
        }

        float step = Time.unscaledDeltaTime / Mathf.Max(0.1f, windowLightFadeSeconds);
        for (int i = 0; i < wlLights.Length; i++)
        {
            float goal = wlGoal[i], cur = wlCur[i];
            if (Mathf.Approximately(cur, goal)) continue;       // settled: no engine calls at all
            if (wlLights[i] == null) { wlCur[i] = goal; continue; }
            cur = wlSnap ? goal : Mathf.MoveTowards(cur, goal, step);
            wlCur[i] = cur;
            SetWindowLightLevel(i, cur);
        }
        wlSnap = false;
    }

    void ReassessWindowLights(Vector3 viewer)
    {
        float R = windowLightActiveRadius, r2 = R * R, rOn2 = r2 * 1.21f;     // hysteresis: a lit light stays on a little longer
        float fadeFrom = R * Mathf.Clamp01(windowLightFadeStart);
        wlCandidates.Clear();

        for (int i = 0; i < wlLights.Length; i++)
        {
            bool on = wlWant[i];
            wlWant[i] = false;
            if (wlLights[i] == null) continue;
            float d2 = (wlPos[i] - viewer).sqrMagnitude;
            wlDistSq[i] = on ? d2 * 0.7f : d2;                                // lights that are already on are preferred (no swapping back and forth)
            if (d2 <= (on ? rOn2 : r2)) wlCandidates.Add(i);
        }

        if (wlCandidates.Count > windowLightsActive) wlCandidates.Sort(wlCompare);
        int count = Mathf.Min(windowLightsActive, wlCandidates.Count);
        for (int k = 0; k < count; k++) wlWant[wlCandidates[k]] = true;

        for (int i = 0; i < wlLights.Length; i++)
        {
            if (!wlWant[i]) { wlGoal[i] = 0f; continue; }
            float d = Mathf.Sqrt((wlPos[i] - viewer).sqrMagnitude);
            float t = Mathf.Clamp01((d - fadeFrom) / Mathf.Max(0.01f, R - fadeFrom));
            wlGoal[i] = 1f - t * t * (3f - 2f * t);                           // smooth 1 -> 0 towards the radius
        }
    }

    // ---------------------------------------------------------------- geometry
    // Replaces the wall quad on the edge of floor tile 'c' towards direction index 'd'.
    // mb = wall chunk builder, tb = trim builder (frame + sill; falls back to the wall builder when there is no trim material).
    void AddWindowFace(MeshBuilder mb, MeshBuilder tb, MeshBuilder sb, Vector3 c, int d, float hs, int key)
    {
        MeshBuilder frameB = trimMat != null ? tb : mb;
        Vector3 dir = new Vector3(Dirs[d].x, 0f, Dirs[d].y);          // from the room towards the wall
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Vector3 c0 = c + dir * hs;                                      // centre of the wall face at floor level
        float H = wallHeight, ts = tileSize;

        // three window shapes, picked per face
        uint h = unchecked((uint)key * 2654435761u); h ^= h >> 15;
        int kind = (int)(h % 100u);
        float ww = windowWidth, wh = windowHeight, sill = windowSillHeight;
        if (kind >= 85) { ww = windowWidth * 1.25f; wh = windowHeight * 0.62f; sill = H * 0.45f; }              // high strip window
        else if (kind >= 60) { ww = windowWidth * 0.58f; wh = windowHeight * 1.45f; sill = windowSillHeight * 0.85f; }   // tall and narrow
        ww = Mathf.Min(ww, ts - 0.6f);
        float head = Mathf.Min(sill + wh, H - 0.3f);
        sill = Mathf.Clamp(sill, 0.2f, head - 0.4f);
        float hw = ww * 0.5f, rh = head - sill, dep = windowDepth, midY = (sill + head) * 0.5f;

        // ---- wall around the opening (same wallpaper UVs as the plain wall quad)
        void Piece(float u0, float u1, float y0, float y1)
        {
            if (u1 - u0 < 0.001f || y1 - y0 < 0.001f) return;
            Vector3 ctr = c0 + right * ((u0 + u1) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f);
            mb.Quad(SubWall, ctr, -dir, Vector3.up, (u1 - u0) * 0.5f, (y1 - y0) * 0.5f,
                    new Vector2((u0 + hs) / (2f * hs), y0 / H), new Vector2((u1 + hs) / (2f * hs), y1 / H));
        }
        Piece(-hs, hs, 0f, sill);        // below
        Piece(-hs, hs, head, H);         // above
        Piece(-hs, -hw, sill, head);     // left
        Piece(hw, hs, sill, head);       // right

        // ---- reveal: the opening is cut 'dep' metres into the wall
        mb.Quad(SubWall, c0 - right * hw + dir * (dep * 0.5f) + Vector3.up * midY, right, Vector3.up, dep * 0.5f, rh * 0.5f,
                new Vector2(0f, sill / H), new Vector2(dep / ts, head / H));
        mb.Quad(SubWall, c0 + right * hw + dir * (dep * 0.5f) + Vector3.up * midY, -right, Vector3.up, dep * 0.5f, rh * 0.5f,
                new Vector2(0f, sill / H), new Vector2(dep / ts, head / H));
        mb.Quad(SubWall, c0 + dir * (dep * 0.5f) + Vector3.up * sill, Vector3.up, dir, hw, dep * 0.5f, Vector2.zero, new Vector2(ww / ts, dep / ts));
        mb.Quad(SubWall, c0 + dir * (dep * 0.5f) + Vector3.up * head, Vector3.down, dir, hw, dep * 0.5f, Vector2.zero, new Vector2(ww / ts, dep / ts));

        // ---- invisible light blockers: thick, shadow-only boxes around the opening (the opening itself stays free)
        if (sb != null && windowsPassSunlight)
        {
            float depthB = Mathf.Max(dep, 0.1f);                       // from the room-side wall plane to the glass: the same depth as the opening itself
            float over = 0.15f, below = 0.4f, aboveWall = 0.4f;        // overlap into neighbours so no seams are left
            void Blk(float u0, float u1, float y0, float y1)
            {
                if (u1 - u0 < 0.001f || y1 - y0 < 0.001f) return;
                Vector3 ctr = c0 + right * ((u0 + u1) * 0.5f) + dir * (depthB * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f);
                float su = u1 - u0, sy = y1 - y0;
                Vector3 size = new Vector3(Mathf.Abs(right.x) * su + Mathf.Abs(dir.x) * depthB, sy, Mathf.Abs(right.z) * su + Mathf.Abs(dir.z) * depthB);
                sb.Box(0, ctr, size, H, ts);
            }
            Blk(-hs - over, hs + over, -below, sill);                  // under the window
            Blk(-hs - over, hs + over, head, H + aboveWall);           // over the window
            Blk(-hs - over, -hw, sill, head);                          // left of the opening
            Blk(hw, hs + over, sill, head);                            // right of the opening
        }

        // ---- the fog pane (also what blocks the player: part of the chunk collider)
        int fogSub = mb.t.Length > SubFog ? SubFog : SubWall;
        mb.Quad(fogSub, c0 + dir * dep + Vector3.up * midY, -dir, Vector3.up, hw, rh * 0.5f, Vector2.zero, Vector2.one);

        // ---- rain sound: the source sits a little behind the glass, outside (BackroomsLevel0_WindowRainAudio.cs)
        AddWindowRainSpot(c0 + dir * (dep + 0.25f) + Vector3.up * midY);

        // ---- light coming in through the window (white outside -> white light in the room)
        if (windowLightKeys.Count < windowLightMax && (windowAreaLight || (!windowsPassSunlight && windowsEmitLight)) && windowLightKeys.Add(key))
        {
            if (windowAreaLight) AddWindowAreaLight(c0 - dir * 0.03f + Vector3.up * midY, -dir, ww * 0.97f, rh * 0.97f);
            else AddWindowLight(c0 - dir * 0.35f + Vector3.up * midY);
        }

        // ---- frame, sill ledge and bars (render only)
        void Bx(float u, float y, float t, float su, float sy, float st)
        {
            Vector3 pos = c0 + right * u + Vector3.up * y - dir * t;    // t > 0 towards the room, < 0 into the wall
            Vector3 size = new Vector3(Mathf.Abs(right.x) * su + Mathf.Abs(dir.x) * st, sy, Mathf.Abs(right.z) * su + Mathf.Abs(dir.z) * st);
            frameB.Box(SubWall, pos, size, H, ts);
        }
        const float fw = 0.07f;
        Bx(0f, head + fw * 0.5f, 0.02f, ww + fw * 2f, fw, 0.05f);                        // head
        Bx(-(hw + fw * 0.5f), midY, 0.02f, fw, rh, 0.05f);                                // jambs
        Bx(hw + fw * 0.5f, midY, 0.02f, fw, rh, 0.05f);
        Bx(0f, sill - 0.02f, 0.07f, ww + fw * 2f + 0.12f, 0.04f, 0.16f);                  // sill ledge
        if (ww > 1.5f) Bx(0f, midY, -0.12f, 0.045f, rh, 0.045f);                           // centre bar (wide windows)
        else Bx(0f, sill + rh * 0.62f, -0.12f, ww, 0.04f, 0.045f);                         // transom (tall windows)
    }
}
