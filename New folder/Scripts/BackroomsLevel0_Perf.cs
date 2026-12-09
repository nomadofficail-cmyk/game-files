using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  BackroomsLevel0 - SHADOW BUDGET (performance, look-preserving)
//
//  Problem: every ceiling lamp is a realtime POINT light with soft shadows.
//  A point-light shadow renders the surrounding geometry up to 6 times, and the
//  level has hundreds of lamps (one per 3x3 tiles). Even though only a few are
//  near the player, all visible ones pay that cost every frame.
//
//  Fix: only the lamps closest to the player keep their shadows. Far lamps keep
//  their light (colour, intensity, range, flicker - all untouched), they just
//  stop casting shadows. Shadows fade in/out so nothing pops.
//
//  Nothing about the lights themselves is modified: intensity, range, colour,
//  bias, lamp count, ambient, fog and materials stay exactly as they were.
//  Works on levels generated at runtime AND levels generated in the editor and
//  saved into the scene (it collects the lights itself on Start).
//
//  Press the toggle key (F9 by default) in Play mode to A/B compare the look and
//  the FPS with the budget on / off.
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Performance (look-preserving)")]
    [Tooltip("Only the lamps nearest to the player cast shadows. Lamps keep all their light; only far shadows are dropped.")]
    public bool limitLightShadows = true;
    [Tooltip("Maximum number of lamps that may cast shadows at once. Lower = more FPS, higher = closer to the original look.")]
    [Min(1)] public int maxShadowedLights = 16;
    [Tooltip("Lamps farther than this (metres) from the camera never cast shadows.")]
    [Min(5f)] public float shadowLightRadius = 28f;
    [Tooltip("How often (seconds) the nearest lamps are re-evaluated.")]
    [Min(0.05f)] public float shadowBudgetInterval = 0.2f;
    [Tooltip("Seconds a lamp takes to fade its shadow in or out, so nothing pops.")]
    [Min(0.05f)] public float shadowFadeSeconds = 0.6f;
    [Tooltip("Play mode only: toggles the shadow budget on/off to compare look and FPS.")]
    public KeyCode toggleShadowBudgetKey = KeyCode.F9;

    // ------------------------------------------------------------------------
    //  FOV CULLING: only render what the player can see (FOVCullingManager.cs)
    //  Everything inside the camera frustum stays rendered, plus everything within
    //  fovBehindRadius metres around the camera (so the area behind the player is
    //  always there). Everything else has its Renderer switched off, which also
    //  removes it from the point-light shadow passes. Colliders are untouched.
    // ------------------------------------------------------------------------
    [Header("FOV Culling (render only what the player sees)")]
    [Tooltip("Master switch. Only objects inside the camera's field of view (and within the radius around the player) are rendered.")]
    public bool fovCulling = true;
    [Tooltip("Everything within this distance (metres) of the camera is always rendered, including behind the player.")]
    [Min(0f)] public float fovBehindRadius = 20f;
    [Tooltip("Extra margin (metres) around the field of view. Keep it >= lampLightRange so shadows of objects just outside the view don't pop.")]
    [Min(0f)] public float fovFrustumPadding = 7f;
    [Tooltip("Objects farther than this are not rendered even inside the field of view. 0 = unlimited.")]
    [Min(0f)] public float fovMaxViewDistance = 0f;
    [Tooltip("Seconds an object stays on after leaving the view (prevents flicker when turning quickly).")]
    [Min(0f)] public float fovHideDelay = 0.3f;
    [Tooltip("Objects inside the view but hidden behind walls are not rendered (tile-grid occlusion, works on the runtime-generated level).")]
    public bool fovOcclusion = true;
    [Tooltip("Everything within this distance (metres) is always rendered even if behind a wall (safety margin for shadows / pop-in).")]
    [Min(0f)] public float fovOcclusionNearRadius = 6f;
    [Tooltip("Safety margin in tiles around the visible area. 1 is normally enough.")]
    [Min(0)] public int fovOcclusionPadTiles = 1;
    [Tooltip("Also switch lamp Lights off when they are outside the view or hidden behind walls. Big win with many lamps; lamps hidden by walls no longer cost anything.")]
    public bool fovCullLights = true;
    [Tooltip("Shows 'rendering X / Y renderers' in the corner (Editor / Development build).")]
    public bool fovShowStats = false;
    [Tooltip("Play mode only: toggles FOV culling on/off to compare look and FPS.")]
    public KeyCode toggleFovCullingKey = KeyCode.F10;

    bool fovLastCullLights;

    // Called from Generate(): (re)attach the culling manager to the freshly built level.
    void RebuildFovCulling()
    {
        if (!Application.isPlaying) return;
        var cam = (player != null) ? player.GetComponentInChildren<Camera>() : null;
        if (cam == null) cam = Camera.main;
        var mgr = FOVCullingManager.Ensure(transform, cam);

        // Occlusion grid: wall tiles block the view. Set-piece footprints (stairs, tunnels, halls)
        // live inside wall tiles but are open to the player, so they count as see-through.
        if (map != null)
        {
            int gw = map.GetLength(0), gh = map.GetLength(1);
            var blocked = new bool[gw, gh];
            for (int x = 0; x < gw; x++)
                for (int z = 0; z < gh; z++)
                    blocked[x, z] = map[x, z] == 1 && !(setPieceReserved != null && setPieceReserved[x, z]);
            mgr.SetOcclusionGrid(blocked, tileSize);
        }

        if (fovOcclusion && chunkSize > 6)
            Debug.LogWarning("Backrooms FOV culling: chunkSize is " + chunkSize + " (" + (chunkSize * tileSize) +
                             " m per chunk). Occlusion can only hide whole chunks, so use a chunkSize of 4-6 for it to be effective.");

        fovLastCullLights = fovCullLights;
        PushFovSettings();
    }

    void PushFovSettings()
    {
        var m = FOVCullingManager.Instance;
        if (m == null) return;
        m.cullingEnabled = fovCulling;
        m.behindRadius = fovBehindRadius;
        m.frustumPadding = fovFrustumPadding;
        m.maxViewDistance = fovMaxViewDistance;
        m.hideDelay = fovHideDelay;
        m.showStats = fovShowStats;
        m.cullLights = fovCullLights;
        m.occlusionCulling = fovOcclusion;
        m.occlusionNearRadius = fovOcclusionNearRadius;
        m.occlusionPadTiles = fovOcclusionPadTiles;
    }

    // Called from Update(): F10 toggle + live Inspector tuning.
    void UpdateFovCulling()
    {
        if (!Application.isPlaying) return;

        if (Input.GetKeyDown(toggleFovCullingKey))
        {
            fovCulling = !fovCulling;
            Debug.Log("Backrooms FOV culling: " + (fovCulling ? "ON" : "OFF (everything rendered)"));
        }

        var m = FOVCullingManager.Instance;
        if (m == null) return;

        PushFovSettings();
        if (fovCullLights != fovLastCullLights)
        {
            fovLastCullLights = fovCullLights;
            m.RequestRebuild();   // light list has to be collected (or released) again
        }
    }

    Light[] sbLights = new Light[0];
    Vector3[] sbPos = new Vector3[0];
    float[] sbBaseStrength = new float[0];
    LightShadows[] sbBaseMode = new LightShadows[0];
    float[] sbCurrent = new float[0];
    bool[] sbWant = new bool[0];
    float[] sbDistSq = new float[0];
    readonly List<int> sbCandidates = new List<int>();
    System.Comparison<int> sbCompare;
    Transform sbViewer;
    float sbNextTick;
    bool sbDirty = true;
    int sbDirtyFrame = -1;
    bool sbSnap = true;
    bool sbWasLimiting;

    // Called from Generate(): the lights were rebuilt, collect them again next frame
    // (destroyed children from the previous generation are still alive this frame).
    void MarkShadowBudgetDirty()
    {
        sbDirty = true;
        sbDirtyFrame = Time.frameCount;
        sbSnap = true;
    }

    void UpdateShadowBudget()
    {
        if (!Application.isPlaying) return;

        if (Input.GetKeyDown(toggleShadowBudgetKey))
        {
            limitLightShadows = !limitLightShadows;
            Debug.Log("Backrooms shadow budget: " + (limitLightShadows ? "ON" : "OFF (original look)"));
        }

        if (sbDirty && Time.frameCount > sbDirtyFrame) CollectShadowBudgetLights();
        if (sbLights.Length == 0) return;

        if (!limitLightShadows)
        {
            if (sbWasLimiting) { RestoreAllShadows(); sbWasLimiting = false; }
            return;
        }
        sbWasLimiting = true;

        if (sbViewer == null) sbViewer = FindShadowBudgetViewer();
        if (sbViewer == null) return;

        bool reassessed = false;
        float now = Time.unscaledTime;
        if (now >= sbNextTick)
        {
            sbNextTick = now + shadowBudgetInterval;
            ReassessShadowBudget(sbViewer.position);
            reassessed = true;
        }

        FadeShadowBudget(Time.unscaledDeltaTime);
        if (reassessed) sbSnap = false;
    }

    void CollectShadowBudgetLights()
    {
        sbDirty = false;
        var found = GetComponentsInChildren<Light>(true);
        var list = new List<Light>(found.Length);
        for (int i = 0; i < found.Length; i++)
        {
            var l = found[i];
            if (l != null && !l.name.StartsWith("Window_") && (l.type == LightType.Point || l.type == LightType.Rectangle) && l.shadows != LightShadows.None) list.Add(l);   // window lights: own manager
        }

        int n = list.Count;
        sbLights = list.ToArray();
        sbPos = new Vector3[n];
        sbBaseStrength = new float[n];
        sbBaseMode = new LightShadows[n];
        sbCurrent = new float[n];
        sbWant = new bool[n];
        sbDistSq = new float[n];
        for (int i = 0; i < n; i++)
        {
            var l = sbLights[i];
            sbPos[i] = l.transform.position;
            sbBaseStrength[i] = l.shadowStrength;
            sbBaseMode[i] = l.shadows;
            sbCurrent[i] = l.shadowStrength;
            sbWant[i] = true;
        }
        sbCompare = (a, b) => sbDistSq[a].CompareTo(sbDistSq[b]);
        sbNextTick = 0f;
        sbSnap = true;
    }

    Transform FindShadowBudgetViewer()
    {
        Camera cam = null;
        if (player != null) cam = player.GetComponentInChildren<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam != null) return cam.transform;
        return player;
    }

    void ReassessShadowBudget(Vector3 viewer)
    {
        float r2 = shadowLightRadius * shadowLightRadius;
        float rOn2 = r2 * 1.2f;   // hysteresis: a lamp that already has shadows keeps them a bit longer
        sbCandidates.Clear();

        for (int i = 0; i < sbLights.Length; i++)
        {
            bool on = sbWant[i];
            sbWant[i] = false;

            // A lamp that FOV culling switched off (outside the view / behind a wall) must not
            // use up one of the shadow slots.
            var lamp = sbLights[i];
            if (lamp == null || !lamp.enabled) continue;

            float d2 = (sbPos[i] - viewer).sqrMagnitude;
            sbDistSq[i] = on ? d2 * 0.8f : d2;   // slight preference for lamps that are already on (no flapping)
            if (d2 <= (on ? rOn2 : r2)) sbCandidates.Add(i);
        }

        if (sbCandidates.Count > maxShadowedLights) sbCandidates.Sort(sbCompare);
        int count = Mathf.Min(maxShadowedLights, sbCandidates.Count);
        for (int k = 0; k < count; k++) sbWant[sbCandidates[k]] = true;
    }

    void FadeShadowBudget(float dt)
    {
        float step = dt / Mathf.Max(0.05f, shadowFadeSeconds);
        for (int i = 0; i < sbLights.Length; i++)
        {
            float target = sbWant[i] ? sbBaseStrength[i] : 0f;
            float cur = sbCurrent[i];
            if (cur == target) continue;   // array-only check: no engine calls for lamps that are settled

            var l = sbLights[i];
            if (l == null) { sbCurrent[i] = target; continue; }

            if (target > cur && cur <= 0f) l.shadows = sbBaseMode[i];   // about to fade in
            cur = sbSnap ? target : Mathf.MoveTowards(cur, target, sbBaseStrength[i] * step);
            sbCurrent[i] = cur;
            l.shadowStrength = cur;
            if (cur <= 0f) l.shadows = LightShadows.None;                 // fully faded out: no shadow pass at all
        }
    }

    void RestoreAllShadows()
    {
        for (int i = 0; i < sbLights.Length; i++)
        {
            var l = sbLights[i];
            if (l != null)
            {
                l.shadows = sbBaseMode[i];
                l.shadowStrength = sbBaseStrength[i];
            }
            sbCurrent[i] = sbBaseStrength[i];
            sbWant[i] = true;
        }
        sbSnap = true;
    }
}
