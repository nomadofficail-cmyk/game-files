using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public partial class BackroomsLevel0 : MonoBehaviour
{
    [Header("Map")]
    public int width = 140;
    public int height = 140;
    public float tileSize = 3f;
    public float wallHeight = 3f;
    public int chunkSize = 16;
    public bool randomSeed = true;
    public int seed = 12345;

    [Header("Layout")]
    public int corridorWalkers = 18;
    public int minCorridor = 12;
    public int maxCorridor = 50;
    public int roomCount = 30;
    public int minRoom = 4;
    public int maxRoom = 16;
    public int mazeZones = 4;
    [Range(0, 1)] public float pillarRoomChance = 0.45f;
    [Tooltip("Big rooms get a ring of columns with doorway gaps instead of the old solid wall block.")]
    [Range(0, 1)] public float ringRoomChance = 0.2f;
    [Range(0, 1)] public float lintelChance = 0.4f;
    [Tooltip("Disabled: random partitions used to spawn stray wall slivers in the middle of open halls. The field is kept only so old scenes keep serializing.")]
    [Range(0, 1)] public float partitionChance = 0f;

    [Header("Arch Halls")]
    [Tooltip("Big halls split by a wall with arched openings (the reference look).")]
    public int archHallCount = 5;
    public int minArchHall = 10;
    public int maxArchHall = 18;
    [Tooltip("Opening width in tiles. The old fixed width caused cramped and intersecting arches.")]
    [Range(2, 8)] public int archOpeningWidth = 4;
    [Tooltip("How much of the opening height is curved instead of vertical jamb.")]
    [Range(0.35f, 0.9f)] public float archCurveHeight = 0.68f;
    [Range(0.5f, 1f)] public float archPeakRatio = 0.98f;   // top of the arch, as a fraction of wallHeight
    [Range(0.4f, 0.9f)] public float archSpringRatio = 0.62f; // lower spring line for a deeper curve

    [Header("Original Hall Arch Gallery (native OBJ, no plugin)")]
    [Tooltip("If the original Hall_Arch_Gallery model is present in Assets/Resources, use it instead of the hand-built arch hall.")]
    public bool useOriginalHallArchGallery = true;
    [Tooltip("Also replace a modular library entry whose exact name is Hall_Arch_Gallery.")]
    public bool replaceModuleNamedHallArchGallery = true;
    [Tooltip("Optional explicit model prefab. If empty, the generator loads it from Resources.")]
    public GameObject originalHallArchGalleryPrefab;
    [Tooltip("Path relative to any Resources folder. Leave as Hall_Arch_Gallery when using the included files.")]
    public string originalHallArchGalleryResourcePath = "Hall_Arch_Gallery";
    [Tooltip("Keep the generator's ceiling lights on when the original model replaces a procedural arch hall.")]
    public bool keepGeneratorLampsInOriginalHallGallery = true;

    [Header("Generation")]
    [Tooltip("Keep false to generate the level from the Inspector before Play.")]
    public bool generateOnStart = false;
    public bool clearGeneratedChildrenOnGenerate = true;

    [Header("Lighting & Realism")]
    public bool setupRealisticLighting = true;
    [Tooltip("Keep the gameplay environment pitch black so only lamps define the space.")]
    public bool pitchBlackEnvironment = true;
    public int reflectionProbeSpacing = 32;
    public Color wallTint = new Color(0.82f, 0.72f, 0.38f, 1f);

    [Header("Custom Materials (optional)")]
    [Tooltip("Leave empty to use the built-in generated material.")]
    public Material wallMaterial;
    public Material floorMaterial;
    public Material ceilingMaterial;
    [Tooltip("Optional custom material for the fluorescent lamp panels. Leave empty for the built-in build-safe always-bright panel.")]
    public Material lampMaterial;
    [Min(1)] public int lampSpacing = 3;
    [Range(0.5f, 1f)] public float lampShadowStrength = 1f;
    [Range(0.5f, 3f)] public float lampIntensity = 1.15f;
    [Tooltip("Ceiling lamps only give this percent of lampIntensity. The room is lit mostly by the windows.")]
    [Range(0f, 100f)] public float lampLightPercent = 2f;
    float LampLight => lampIntensity * lampLightPercent * 0.01f;
    public float lampLightRange = 7f;
    [Range(0f, 1f)] public float shadowStrength = 1f;
    [Tooltip("Colour of the light the ceiling lamps give.")]
    public Color lampLightColor = new Color(1f, 0.82f, 0.55f);
    [Tooltip("Every lamp gets its own brightness, +/- this fraction, so a row of lamps is not a row of copies.")]
    [Range(0f, 0.25f)] public float lampIntensityVariation = 0.06f;
    [Tooltip("How often a lamp near the player flickers for a moment (0 = never, 1 = constantly).")]
    [Range(0f, 1f)] public float lampFlickerChance = 0.25f;
    [Tooltip("Shadow bias of the lamp shadows. 0 = none, as before; raise it a little if you see shadow acne on the walls. HDRP ignores it.")]
    [Range(0f, 0.2f)] public float lampShadowBias = 0f;
    [Tooltip("HDRP only: softness of the lamp shadows. 0 = leave the pipeline default; higher = softer penumbra.")]
    [Range(0f, 1f)] public float lampShadowSoftness = 0f;
    public int pointLightSpacing = 0; // Legacy field; ceiling lamps now own their exact lights.
    public Transform player;

    [Header("Random Furniture")]
    public bool generateFurniture = true;
    [Range(0f, 1f)] public float furnitureChance = 0.18f;
    [Min(0)] public int maxFurnitureItems = 45;
    public bool furnitureInRooms = true;
    public bool furnitureInCorridors = true;

    [Header("Peeking Shadow Encounter")]
    public bool enableShadowEncounters = true;
    [Range(0f, 1f)] public float shadowEncounterChance = 0.35f;
    public Vector2 shadowDistance = new Vector2(8f, 22f);
    public KeyCode spawnShadowKey = KeyCode.O;
    [Tooltip("Sound played behind the player from the doorway/corner to provoke turning around.")]
    public AudioClip shadowPeekSound;

    [Header("Backrooms Ambient Audio")]
    [Tooltip("Assign one or more looping ambience clips. One clip is selected per generated level.")]
    public AudioClip[] ambientClips;
    public bool playAmbientOnGenerate = true;
    [Range(0f, 1f)] public float ambientVolume = 0.32f;
    [Range(0f, 1f)] public float ambientSpatialBlend = 0f;
    [Range(0f, 1f)] public float ambientStereoPan = 0f;
    [Range(0.5f, 1.5f)] public float ambientPitch = 1f;
    [Min(0f)] public float ambientFadeIn = 1.5f;
    public bool randomizeAmbientStart = true;
    [Header("3D Zone Ambience")]
    [Tooltip("Looping ambience placed around ceiling lamps in lit halls.")]
    public AudioClip[] litHallAmbientClips;
    [Tooltip("Looping ambience placed through unlit open corridors.")]
    public AudioClip[] darkCorridorAmbientClips;
    [Range(0f, 1f)] public float litHallAmbientVolume = 0.26f;
    [Range(0f, 1f)] public float darkCorridorAmbientVolume = 0.34f;
    [Min(1)] public int darkAmbientSpacing = 12;
    [Min(1f)] public float ambientMinDistance = 3f;
    [Min(2f)] public float ambientMaxDistance = 18f;
    public AudioRolloffMode ambientRolloff = AudioRolloffMode.Logarithmic;

    int[,] map;            // 1 = wall, 0 = floor
    bool[,] occupied;      // pillar/lintel tiles (no lamp)
    bool[,] protectedTile; // arch divider tiles the cleanup pass must keep
    System.Random rng;
    readonly List<Box> boxes = new List<Box>();
    readonly List<RectInt> pillarRooms = new List<RectInt>();
    readonly List<RectInt> columnRings = new List<RectInt>();
    readonly List<RectInt> placedArchHalls = new List<RectInt>();
    readonly List<RectInt> originalHallGalleryPlacements = new List<RectInt>();
    bool[,] originalHallGalleryTile;
    const float OriginalHallGallerySourceWidth = 38.55f;
    const float OriginalHallGallerySourceHeight = 3.0f;   // shell height (floor 0 -> ceiling 3.0 m)
    readonly List<Vector2Int> mainRegionTiles = new List<Vector2Int>();
    readonly List<Light> lights = new List<Light>();
    readonly List<AudioSource> zoneAmbientSources = new List<AudioSource>();
    AudioSource ambientSource;
    public class CustomMeshHolder
    {
        public Vector2Int tile;
        public int submesh;
        public List<Vector3> verts = new List<Vector3>();
        public List<Vector2> uvs = new List<Vector2>();
        public List<int> tris = new List<int>();

        public void WeldForSmoothNormals()
        {
            var newVerts = new List<Vector3>();
            var newUvs = new List<Vector2>();
            var remap = new int[verts.Count];
            var lookup = new Dictionary<Vector3Int, int>();
            const float precision = 10000f;

            for (int i = 0; i < verts.Count; i++)
            {
                var key = new Vector3Int(
                    Mathf.RoundToInt(verts[i].x * precision),
                    Mathf.RoundToInt(verts[i].y * precision),
                    Mathf.RoundToInt(verts[i].z * precision));
                if (!lookup.TryGetValue(key, out int index))
                {
                    index = newVerts.Count;
                    lookup.Add(key, index);
                    newVerts.Add(verts[i]);
                    newUvs.Add(uvs[i]);
                }
                remap[i] = index;
            }

            for (int i = 0; i < tris.Count; i++) tris[i] = remap[tris[i]];
            verts = newVerts;
            uvs = newUvs;
        }
    }
    readonly List<CustomMeshHolder> customMeshes = new List<CustomMeshHolder>();
    Material[] mats;
    Vector2Int spawn;

    // ---- lamp flicker: a lamp near the player dips and jumps for a moment, then goes back to exactly
    //      its own brightness. (The old version picked any lamp in the whole level and left it dim.)
    readonly List<float> lampBase = new List<float>();      // brightness of every lamp at rest
    readonly List<int> flickerLamps = new List<int>();
    readonly List<float> flickerEnd = new List<float>();
    readonly List<float> flickerNext = new List<float>();
    float nextFlicker;
    System.Random lampRng;      // brightness variation of the lamps; separate so the level's own random sequence is untouched

    struct Box { public Vector2Int tile; public Vector3 c, s; public int submesh; public bool plug; }   // plug = wall block that closes a socket of a replaced module (BackroomsLevel0_ModuleKit.cs)
    static readonly Vector2Int[] Dirs = { new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1) };

    void Start()
    {
        if (pitchBlackEnvironment) SetPitchBlackEnvironment();
        if (generateOnStart) Generate();
        else BeginElevatorIntro();   // level was generated in the editor: start inside the elevator (BackroomsLevel0_Elevator.cs)
    }

    GameObject ResolveOriginalHallArchGalleryPrefab()
    {
        if (originalHallArchGalleryPrefab) return originalHallArchGalleryPrefab;
        if (!useOriginalHallArchGallery || string.IsNullOrWhiteSpace(originalHallArchGalleryResourcePath)) return null;
        return Resources.Load<GameObject>(originalHallArchGalleryResourcePath.Trim());
    }

    void EnsureOriginalHallArchGalleryModuleReplacement(GameObject prefab)
    {
        if (!useOriginalHallArchGallery || !replaceModuleNamedHallArchGallery || !prefab) return;
        if (moduleReplacements == null) moduleReplacements = new List<ModuleReplacement>();

        ModuleReplacement replacement = null;
        foreach (var entry in moduleReplacements)
        {
            if (entry != null && string.Equals(entry.moduleName?.Trim(), "Hall_Arch_Gallery", System.StringComparison.OrdinalIgnoreCase))
            {
                replacement = entry;
                break;
            }
        }

        if (replacement == null)
        {
            replacement = new ModuleReplacement { moduleName = "Hall_Arch_Gallery" };
            moduleReplacements.Add(replacement);
        }

        replacement.prefab = prefab;
        replacement.mesh = null;
        replacement.useLevelMaterials = false; // preserve the OBJ's own imported materials
        replacement.addMeshCollider = true;
        replacement.fitPrefabToModuleFootprint = true;
        replacement.yawOffset = originalHallGalleryYaw;
        replacement.positionOffset = Vector3.zero;
        replacement.enabled = true;
    }

    bool IsOriginalHallGalleryTile(int x, int z) =>
        originalHallGalleryTile != null && x >= 0 && z >= 0 && x < width && z < height && originalHallGalleryTile[x, z];

    [ContextMenu("Generate")]
    public void Generate()
    {
        if (!ValidateSettings()) return;
        if (clearGeneratedChildrenOnGenerate)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(transform.GetChild(i).gameObject);
                else DestroyImmediate(transform.GetChild(i).gameObject);
            }
        }
        ClearElevatorIntro();   // old elevator cabin goes away with the old level (BackroomsLevel0_Elevator.cs)
        FreeGeneratedAssets();  // the previous level's generated materials / textures (they piled up otherwise).
                                // Must happen before anything of the new level creates its own materials.
        windowEdges.Clear(); markedEdges.Clear(); sofaSpots.Clear(); doorSpots.Clear(); doors.Clear(); boxes.Clear(); pillarRooms.Clear(); columnRings.Clear(); lights.Clear(); customMeshes.Clear();
        lampBase.Clear(); flickerLamps.Clear(); flickerEnd.Clear(); flickerNext.Clear();
        sprinklers.Clear(); promptSprinkler = null;
        placedArchHalls.Clear(); originalHallGalleryPlacements.Clear(); hallGallerySocketEnds.Clear(); mainRegionTiles.Clear();
        ResetModuleReplacementState();   // edited module models (BackroomsLevel0_ModuleKit.cs)
        GameObject originalGalleryPrefab = useOriginalHallArchGallery ? ResolveOriginalHallArchGalleryPrefab() : null;
        if (originalGalleryPrefab) EnsureOriginalHallArchGalleryModuleReplacement(originalGalleryPrefab);
        if (randomSeed) seed = System.Environment.TickCount;
        rng = new System.Random(seed);
        lampRng = new System.Random(seed ^ 0x5F3759DF);
        sprinklerRng = new System.Random(seed ^ 0x2F6E2B1);

        // Modular mode snaps the map to a whole number of module cells, so this
        // has to run before the map arrays are allocated (BackroomsLevel0_Modules.cs).
        modularLayoutActive = layoutMode == LayoutMode.Modular && PrepareModules();

        map = new int[width, height];
        occupied = new bool[width, height];
        protectedTile = new bool[width, height];
        originalHallGalleryTile = new bool[width, height];
        for (int x = 0; x < width; x++) for (int z = 0; z < height; z++) map[x, z] = 1;

        if (modularLayoutActive)
        {
            AssembleModules();   // pre-made corridor / room / hall modules (BackroomsLevel0_Modules.cs)
        }
        else
        {
            for (int i = 0; i < mazeZones; i++) CarveMazeZone();
            for (int i = 0; i < corridorWalkers; i++) CarveWalker();
            for (int i = 0; i < roomCount; i++) CarveRoom();
            for (int i = 0; i < archHallCount; i++) CarveArchHall();
        }
        ConnectRegions();
        // Modules never overlap, and their inner walls are intentional, so the
        // floating-wall cleanup is only needed for the procedural layout.
        if (!modularLayoutActive) RemoveFloatingWallFragments();
        AddSetPieces();   // stairs / sunken hall / tunnels / tall hall (BackroomsLevel0_SetPieces.cs)
        AddLintels();
        AddDetails();
        if (modularLayoutActive) ApplyModuleProps();   // columns + furniture drawn in the module templates
        if (generateFurniture && (!modularLayoutActive || addRandomFurnitureToModules)) AddFurniture();
        AddOfficeDetails();   // piers, cubicle pods (BackroomsLevel0_Office.cs)
        PickSpawnTile();
        PlanElevatorAlcove();   // carve the elevator alcove into a wall (BackroomsLevel0_Elevator.cs)
        PlanSprinklers();       // ceiling tiles that get a fire sprinkler (BackroomsLevel0_Sprinklers.cs)

        // Rebuild materials every time so texture and lighting settings stay in sync.
        mats = CreateMaterials();
        trimMat = CreateTrimMaterial();
        BuildOfficeDeskObjects();      // replaceable desk objects (BackroomsLevel0_Office.cs)
        BuildSofaObjects();            // imported sofa models (BackroomsLevel0_Sofa.cs)
        BuildDoorObjects();            // wooden doors the player can open (BackroomsLevel0_Doors.cs)
        BuildExitDoor();               // red door that finishes the level (BackroomsLevel0_ExitDoor.cs)
        BuildExitGuidance();           // painted arrows + handwritten notes toward the red door (BackroomsLevel0_ExitMarks.cs)
        BuildEmployee();               // faceless employee entity (BackroomsLevel0_Employee.cs)
        BuildTallHallLampObjects();    // replaceable tall-hall lamps (BackroomsLevel0_SetPieces.cs)
        BuildChunks();
        SetupSprinklers();      // sprinkler heads, pull stations, spray and wet floor (BackroomsLevel0_Sprinklers.cs)
        BuildOriginalHallGalleryObjects();
        BuildModuleReplacementObjects();   // edited module models from Blender (BackroomsLevel0_ModuleKit.cs)
        if (setupRealisticLighting) SetupRealisticLighting();
        else SetupAtmosphere();   // both set ambient + fog; running the second one after the first threw the first away
        SetupAmbientAudio();
        SetupWindowRainAudio();            // 3D rain at the nearest windows (BackroomsLevel0_WindowRainAudio.cs)
        SetupShadowEncounter();
        ApplyZeroShadowBiasToAllLights();   // every light in the scene: bias / normal bias / near plane = 0
        MarkShadowBudgetDirty();            // shadow budget re-collects the new lamps (BackroomsLevel0_Perf.cs)
        RebuildFovCulling();                // FOV culling re-collects the new renderers (BackroomsLevel0_Perf.cs)

        if (player) player.position = transform.TransformPoint(TileCenter(spawn.x, spawn.y) + Vector3.up * 1.1f);

        BeginElevatorIntro();   // opening cut-scene: the game starts inside an elevator (BackroomsLevel0_Elevator.cs)
    }

    bool ValidateSettings()
    {
        width = Mathf.Max(9, width);
        height = Mathf.Max(9, height);
        tileSize = Mathf.Max(0.1f, tileSize);
        wallHeight = Mathf.Max(0.5f, wallHeight);
        chunkSize = Mathf.Max(1, chunkSize);
        minCorridor = Mathf.Max(1, minCorridor);
        maxCorridor = Mathf.Max(minCorridor + 1, maxCorridor);
        minRoom = Mathf.Max(2, minRoom);
        maxRoom = Mathf.Max(minRoom, maxRoom);
        minArchHall = Mathf.Max(6, minArchHall);
        maxArchHall = Mathf.Max(minArchHall, maxArchHall);
        // Keep halls (and their divider lines) fully inside the playable area so
        // opening/occupied writes can never run out of bounds on very small maps.
        int maxHall = Mathf.Max(6, Mathf.Min(width, height) - 8);
        minArchHall = Mathf.Min(minArchHall, maxHall);
        maxArchHall = Mathf.Max(minArchHall, Mathf.Min(maxArchHall, maxHall));
        archSpringRatio = Mathf.Clamp(archSpringRatio, 0.35f, 0.85f);
        archPeakRatio = Mathf.Clamp(archPeakRatio, archSpringRatio + 0.05f, 1f);
        archOpeningWidth = Mathf.Max(2, archOpeningWidth);
        archCurveHeight = Mathf.Clamp(archCurveHeight, 0.35f, 0.9f);
        lampSpacing = Mathf.Max(1, lampSpacing);
        return true;
    }

    void SetPitchBlackEnvironment()
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        RenderSettings.ambientIntensity = 0f;
        RenderSettings.reflectionIntensity = 0f;
        RenderSettings.skybox = null;
        RenderSettings.fogColor = Color.black;
        RenderSettings.fogDensity = 0.012f;
        RenderSettings.fog = true;
        // HDRP ignores RenderSettings fog / ambient: a runtime Volume carries them (no-op on other pipelines)
        BackroomsRP.ApplyEnvironment(Color.black, 0.012f, Color.black, true);
    }

    void SetupAmbientAudio()
    {
        if (!playAmbientOnGenerate) return;
        SetupZoneAmbientAudio();
        if (ambientClips == null || ambientClips.Length == 0) return;
        if (!ambientSource)
        {
            var go = new GameObject("Backrooms_AmbientAudio");
            go.transform.SetParent(transform, false);
            ambientSource = go.AddComponent<AudioSource>();
        }

        AudioClip clip = ambientClips[rng != null ? rng.Next(ambientClips.Length) : Random.Range(0, ambientClips.Length)];
        ambientSource.clip = clip;
        ambientSource.loop = true;
        ambientSource.playOnAwake = false;
        ambientSource.spatialBlend = ambientSpatialBlend;
        ambientSource.panStereo = ambientStereoPan;
        ambientSource.pitch = ambientPitch;
        ambientSource.volume = 0f;
        if (randomizeAmbientStart && clip.length > 0.1f)
            ambientSource.time = Random.Range(0f, Mathf.Max(0f, clip.length - 0.05f));

        if (Application.isPlaying)
        {
            ambientSource.Play();
            StartCoroutine(FadeAmbientIn());
        }
    }


    void SetupShadowEncounter(bool force = false)
    {
        if (!Application.isPlaying || !player || map == null) return;
        if (!force && !enableShadowEncounters) return;
        var cam = player.GetComponentInChildren<Camera>();
        if (!cam) return;
        if (!force && Random.value > shadowEncounterChance) return;

        if (force)
        {
            for (int k = transform.childCount - 1; k >= 0; k--)
                if (transform.GetChild(k).name == "Peeking_Shadow_Encounter")
                    Destroy(transform.GetChild(k).gameObject);
        }

        Vector3 camPos = cam.transform.position;
        Vector3 camFwd = cam.transform.forward;

        Vector3 pLocal = transform.InverseTransformPoint(player.position);
        int px = Mathf.Clamp(Mathf.FloorToInt(pLocal.x / tileSize), 1, width - 2);
        int pz = Mathf.Clamp(Mathf.FloorToInt(pLocal.z / tileSize), 1, height - 2);

        // ----------------------------------------------------------------
        // Find the best L-shaped wall corner for the shadow to peek from.
        //
        // We search for a wall tile W that satisfies:
        //   1. Has an adjacent floor tile F in direction d1  (shadow peeks toward F)
        //   2. Has an adjacent wall tile W2 in direction d2  (perpendicular to d1)
        //      — this creates a real 90-degree corner (L-shape)
        //
        // The geometric corner pivot is placed at the exact inner corner vertex
        // of the L, which is:
        //   WallTileCenter + d1 * (tileSize/2) + d2 * (tileSize/2)
        //
        // wallDir   = d2 world direction  (shadow retreats into W2 to hide)
        // openingDir= d1 world direction  (shadow peeks out toward floor F)
        // ----------------------------------------------------------------

        Vector3 bestCorner     = Vector3.zero;
        Vector3 bestWallDir    = Vector3.zero;
        Vector3 bestOpeningDir = Vector3.zero;
        float   bestScore      = float.MinValue;
        bool    found          = false;

        int rangeTiles = Mathf.CeilToInt(shadowDistance.y / tileSize);

        for (int dx = -rangeTiles; dx <= rangeTiles; dx++)
        {
            for (int dz = -rangeTiles; dz <= rangeTiles; dz++)
            {
                int wx = px + dx;
                int wz = pz + dz;
                if (wx < 1 || wz < 1 || wx >= width - 1 || wz >= height - 1) continue;
                if (map[wx, wz] != 1) continue; // Must be a wall tile

                // d1: direction from wall tile (W) toward the adjacent floor tile (F)
                //     This becomes openingDir — the direction the shadow peeks into.
                for (int d1 = 0; d1 < 4; d1++)
                {
                    int fx = wx + Dirs[d1].x;
                    int fz = wz + Dirs[d1].y;
                    if (fx < 0 || fz < 0 || fx >= width || fz >= height) continue;
                    if (map[fx, fz] != 0) continue; // Must be an open floor tile

                    // d2: perpendicular direction from W toward another wall tile (W2)
                    //     This becomes wallDir — the direction the shadow hides into.
                    for (int d2 = 0; d2 < 4; d2++)
                    {
                        // d2 must be exactly perpendicular to d1 (not same, not opposite)
                        if (d2 == d1 || (d2 + 2) % 4 == d1) continue;

                        int lx = wx + Dirs[d2].x;
                        int lz = wz + Dirs[d2].y;
                        if (lx < 0 || lz < 0 || lx >= width || lz >= height) continue;
                        if (map[lx, lz] != 1) continue; // Must be wall (completes the L)

                        // World-space direction vectors
                        Vector3 d1w = transform.TransformDirection(
                            new Vector3(Dirs[d1].x, 0f, Dirs[d1].y)).normalized;
                        Vector3 d2w = transform.TransformDirection(
                            new Vector3(Dirs[d2].x, 0f, Dirs[d2].y)).normalized;

                        // Exact geometric inner corner of the L-shape:
                        // Start at W tile center, move half a tile toward F (d1)
                        // and half a tile toward W2 (d2).
                        Vector3 wCenter   = transform.TransformPoint(TileCenter(wx, wz));
                        Vector3 cornerPos = wCenter
                                          + d1w * (tileSize * 0.5f)
                                          + d2w * (tileSize * 0.5f);
                        cornerPos.y = transform.position.y + 0.05f;

                        // Distance and behind-player angle check
                        Vector3 toCorner = cornerPos - camPos;
                        float   dist     = toCorner.magnitude;
                        if (dist < shadowDistance.x || dist > shadowDistance.y) continue;

                        float angle = Vector3.Angle(camFwd, toCorner);
                        // When spawning naturally the corner must be behind/to-the-side of the player.
                        if (!force && angle < 70f) continue;

                        // ---- Scoring ------------------------------------------------
                        // Prefer: more behind the player, mid-range distance.
                        float score = angle * 0.12f;
                        score -= Mathf.Abs(dist - (shadowDistance.x + shadowDistance.y) * 0.5f) * 0.4f;

                        // Large bonus if the peek position has clear line-of-sight
                        // to the player camera — means the player WILL see it on turning around.
                        Vector3 peekCheck = cornerPos + d1w * 0.6f + Vector3.up * 1.6f;
                        Vector3 toCam     = camPos - peekCheck;
                        bool    hasSight  = !Physics.Raycast(
                            peekCheck, toCam.normalized,
                            toCam.magnitude - 0.2f,
                            ~0, QueryTriggerInteraction.Ignore);
                        if (hasSight) score += 30f;

                        // Small bonus for lamp-lit areas (more dramatic effect)
                        if (!occupied[fx, fz] &&
                            fx % lampSpacing == 0 && fz % lampSpacing == 0)
                            score += 12f;

                        if (score > bestScore)
                        {
                            bestScore      = score;
                            bestCorner     = cornerPos;
                            bestWallDir    = d2w; // hide along d2 (into perpendicular wall)
                            bestOpeningDir = d1w; // peek along d1 (toward open floor)
                            found          = true;
                        }
                    }
                }
            }
        }

        if (!found) return;

        var go = new GameObject("Peeking_Shadow_Encounter");
        go.transform.SetParent(transform, false);
        go.transform.position = bestCorner;

        var figure = go.AddComponent<BackroomsShadowFigure>();
        figure.InitializePeek(player, cam, bestCorner, bestWallDir, bestOpeningDir, shadowPeekSound);
        BuildShadowFigure(go);
    }

    void BuildShadowFigure(GameObject root)
    {
        var mat = BackroomsRP.CreateLit("ShadowFigure");
        BackroomsRP.SetBaseColor(mat, new Color(0.002f, 0.002f, 0.002f, 1f));
        BackroomsRP.SetSmoothness(mat, 0f);
        BackroomsRP.SetMetallic(mat, 0f);
        BackroomsRP.SetEmission(mat, Color.black, 0f);
        foreach (var part in new[] {
            CreateShadowPart(root, PrimitiveType.Capsule, new Vector3(0f, 0.9f, 0f), new Vector3(0.42f, 0.95f, 0.3f)),
            CreateShadowPart(root, PrimitiveType.Sphere, new Vector3(0f, 1.95f, 0f), new Vector3(0.34f, 0.42f, 0.34f)),
            CreateShadowPart(root, PrimitiveType.Cube, new Vector3(-0.28f, 1.1f, 0f), new Vector3(0.12f, 0.78f, 0.12f)),
            CreateShadowPart(root, PrimitiveType.Cube, new Vector3(0.28f, 1.1f, 0f), new Vector3(0.12f, 0.78f, 0.12f)) })
        {
            part.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(part.GetComponent<Collider>());
        }
    }

    GameObject CreateShadowPart(GameObject root, PrimitiveType type, Vector3 localPos, Vector3 localScale)
    {
        var part = GameObject.CreatePrimitive(type);
        part.transform.SetParent(root.transform, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = localScale;
        return part;
    }

    void SetupZoneAmbientAudio()
    {
        zoneAmbientSources.Clear();
        if (litHallAmbientClips != null && litHallAmbientClips.Length > 0)
            for (int i = 0; i < lights.Count; i++)
                CreateZoneAmbient(lights[i].transform.localPosition, litHallAmbientClips, litHallAmbientVolume, "LitHall");

        if (darkCorridorAmbientClips == null || darkCorridorAmbientClips.Length == 0) return;
        int stride = Mathf.Max(1, darkAmbientSpacing);
        int offset = rng != null ? rng.Next(stride) : 0;
        for (int x = 2; x < width - 2; x++)
            for (int z = 2; z < height - 2; z++)
            {
                if ((x + z + offset) % stride != 0 || map[x, z] != 0 || occupied[x, z]) continue;
                bool nearLamp = false;
                for (int i = 0; i < lights.Count; i++)
                {
                    Vector3 lp = lights[i].transform.localPosition;
                    Vector3 p = TileCenter(x, z);
                    if ((new Vector2(lp.x - p.x, lp.z - p.z)).sqrMagnitude < tileSize * tileSize * 9f)
                    {
                        nearLamp = true;
                        break;
                    }
                }
                if (!nearLamp) CreateZoneAmbient(TileCenter(x, z), darkCorridorAmbientClips, darkCorridorAmbientVolume, "DarkCorridor");
            }
    }

    void CreateZoneAmbient(Vector3 localPosition, AudioClip[] clips, float volume, string label)
    {
        AudioClip clip = clips[rng != null ? rng.Next(clips.Length) : Random.Range(0, clips.Length)];
        if (!clip) return;
        var go = new GameObject("Backrooms_3D_" + label + "_Ambient");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPosition;
        var source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = ambientRolloff;
        source.minDistance = ambientMinDistance;
        source.maxDistance = Mathf.Max(ambientMinDistance + 1f, ambientMaxDistance);
        source.volume = volume;
        source.pitch = ambientPitch;
        if (randomizeAmbientStart && clip.length > 0.1f)
            source.time = Random.Range(0f, Mathf.Max(0f, clip.length - 0.05f));
        zoneAmbientSources.Add(source);
        if (Application.isPlaying) source.Play();
    }

    System.Collections.IEnumerator FadeAmbientIn()
    {
        float t = 0f;
        float duration = Mathf.Max(0.01f, ambientFadeIn);
        while (t < duration && ambientSource)
        {
            t += Time.deltaTime;
            ambientSource.volume = Mathf.Lerp(0f, ambientVolume, t / duration);
            yield return null;
        }
        if (ambientSource) ambientSource.volume = ambientVolume;
    }

    // ---------------- LAYOUT ----------------

    void Set(int x, int z, int v) { if (x > 0 && z > 0 && x < width - 1 && z < height - 1) map[x, z] = v; }
    bool IsWall(int x, int z) => x < 0 || z < 0 || x >= width || z >= height || map[x, z] == 1;
    Vector3 TileCenter(int x, int z) => new Vector3((x + 0.5f) * tileSize, 0, (z + 0.5f) * tileSize);

    bool Open8(int x, int z)
    {
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (IsWall(x + dx, z + dz)) return false;
        return true;
    }

    void Carve(int x, int z, int w)
    {
        for (int i = 0; i < w; i++) for (int j = 0; j < w; j++) Set(x + i, z + j, 0);
    }

    void CarveWalker()
    {
        int x = rng.Next(2, width - 2), z = rng.Next(2, height - 2);
        int d = rng.Next(4);
        int segments = rng.Next(3, 9);
        for (int s = 0; s < segments; s++)
        {
            int len = rng.Next(minCorridor, maxCorridor);
            int w = rng.NextDouble() < 0.3 ? 2 : 1;
            for (int i = 0; i < len; i++)
            {
                Carve(x, z, w);
                int nx = x + Dirs[d].x, nz = z + Dirs[d].y;
                if (nx < 2 || nz < 2 || nx >= width - 3 || nz >= height - 3) break;
                x = nx; z = nz;
            }
            d = (d + (rng.Next(2) == 0 ? 1 : 3)) % 4;
        }
    }

    void CarveRoom()
    {
        int w = rng.Next(minRoom, maxRoom + 1), h = rng.Next(minRoom, maxRoom + 1);
        int x0 = rng.Next(1, Mathf.Max(2, width - w - 1)), z0 = rng.Next(1, Mathf.Max(2, height - h - 1));
        for (int x = x0; x < x0 + w; x++) for (int z = z0; z < z0 + h; z++) Set(x, z, 0);

        if (w >= 8 && h >= 8 && rng.NextDouble() < ringRoomChance)
        {
            // Was: fill the middle of the room with solid wall — that block read
            // as a random wall dropped in the middle of the hall and left debris
            // behind when other rooms carved into it. Now: an open colonnade of
            // columns (decorative boxes only, no map walls).
            columnRings.Add(new RectInt(x0, z0, w, h));
        }
        else if (w >= 6 && h >= 6 && rng.NextDouble() < pillarRoomChance)
            pillarRooms.Add(new RectInt(x0, z0, w, h));
    }

    void CarveMazeZone()
    {
        int cw = rng.Next(5, 13), ch = rng.Next(5, 13);
        int ox = rng.Next(1, Mathf.Max(2, width - cw * 2 - 2)) | 1;
        int oz = rng.Next(1, Mathf.Max(2, height - ch * 2 - 2)) | 1;
        var visited = new bool[cw, ch];
        var stack = new Stack<Vector2Int>();
        var start = new Vector2Int(rng.Next(cw), rng.Next(ch));
        visited[start.x, start.y] = true;
        stack.Push(start);
        Set(ox + start.x * 2, oz + start.y * 2, 0);
        var opts = new List<int>(4);

        while (stack.Count > 0)
        {
            var c = stack.Peek();
            opts.Clear();
            for (int d = 0; d < 4; d++)
            {
                int nx = c.x + Dirs[d].x, ny = c.y + Dirs[d].y;
                if (nx >= 0 && ny >= 0 && nx < cw && ny < ch && !visited[nx, ny]) opts.Add(d);
            }
            if (opts.Count == 0) { stack.Pop(); continue; }
            int dd = opts[rng.Next(opts.Count)];
            var n = c + Dirs[dd];
            visited[n.x, n.y] = true;
            Set(ox + c.x * 2 + Dirs[dd].x, oz + c.y * 2 + Dirs[dd].y, 0);
            Set(ox + n.x * 2, oz + n.y * 2, 0);
            stack.Push(n);
        }
    }

    void ConnectRegions()
    {
        var label = new int[width, height];
        for (int x = 0; x < width; x++) for (int z = 0; z < height; z++) label[x, z] = -1;
        var regions = new List<List<Vector2Int>>();
        var q = new Queue<Vector2Int>();

        for (int x = 0; x < width; x++)
            for (int z = 0; z < height; z++)
            {
                if (map[x, z] != 0 || label[x, z] != -1) continue;
                int id = regions.Count;
                var reg = new List<Vector2Int>();
                label[x, z] = id;
                q.Enqueue(new Vector2Int(x, z));
                while (q.Count > 0)
                {
                    var p = q.Dequeue();
                    reg.Add(p);
                    foreach (var d in Dirs)
                    {
                        var n = p + d;
                        if (!IsWall(n.x, n.y) && label[n.x, n.y] == -1)
                        {
                            label[n.x, n.y] = id;
                            q.Enqueue(n);
                        }
                    }
                }
                regions.Add(reg);
            }

        if (regions.Count == 0)
        {
            Set(width / 2, height / 2, 0);
            spawn = new Vector2Int(width / 2, height / 2);
            mainRegionTiles.Add(spawn);
            return;
        }

        int main = 0;
        for (int i = 1; i < regions.Count; i++) if (regions[i].Count > regions[main].Count) main = i;
        var mainTiles = new List<Vector2Int>(regions[main]);

        for (int i = 0; i < regions.Count; i++)
        {
            if (i == main) continue;
            // A region with an original Hall_Arch_Gallery links through one of its doors, and
            // nothing links through the gallery's walls (BackroomsLevel0_HallGallery.cs).
            PickRegionLink(regions[i], mainTiles, out Vector2Int a, out Vector2Int best);
            CarveL(a, best);
            mainTiles.AddRange(regions[i]);
        }
        mainRegionTiles.Clear();
        mainRegionTiles.AddRange(mainTiles);
        spawn = mainTiles[rng.Next(mainTiles.Count)];
    }

    // Picks the spawn tile after every pillar, lintel, furniture piece and arch
    // opening has been placed, so the player can never start stuck inside a prop.
    void PickSpawnTile()
    {
        if (mainRegionTiles.Count == 0) return;
        var clean = new List<Vector2Int>();
        foreach (var t in mainRegionTiles)
            if (!occupied[t.x, t.y] && Open8(t.x, t.y)) clean.Add(t);
        if (clean.Count == 0)
            foreach (var t in mainRegionTiles)
                if (!occupied[t.x, t.y]) clean.Add(t);
        if (clean.Count > 0) spawn = clean[rng.Next(clean.Count)];
    }

    // ------------------------------------------------------------------
    // Cleanup pass: deletes leftover wall islands that no longer touch the
    // outer wall mass. Rooms, corridors and halls carve over each other and
    // slice old walls into free-standing pieces that show up as random extra
    // walls in the middle of open halls. Every wall tile reachable from the
    // map border through wall tiles is kept; isolated fragments are reopened.
    // Arch divider lines are marked protected and never touched.
    // ------------------------------------------------------------------
    void RemoveFloatingWallFragments()
    {
        var reachable = new bool[width, height];
        var q = new Queue<Vector2Int>();

        void Seed(int x, int z)
        {
            if (map[x, z] != 1 || reachable[x, z]) return;
            reachable[x, z] = true;
            q.Enqueue(new Vector2Int(x, z));
        }

        for (int x = 0; x < width; x++) { Seed(x, 0); Seed(x, height - 1); }
        for (int z = 0; z < height; z++) { Seed(0, z); Seed(width - 1, z); }

        while (q.Count > 0)
        {
            var p = q.Dequeue();
            for (int d = 0; d < 4; d++)
            {
                int nx = p.x + Dirs[d].x, nz = p.y + Dirs[d].y;
                if (nx < 0 || nz < 0 || nx >= width || nz >= height) continue;
                if (reachable[nx, nz] || map[nx, nz] != 1) continue;
                reachable[nx, nz] = true;
                q.Enqueue(new Vector2Int(nx, nz));
            }
        }

        for (int x = 1; x < width - 1; x++)
            for (int z = 1; z < height - 1; z++)
                if (map[x, z] == 1 && !reachable[x, z] && !protectedTile[x, z])
                    map[x, z] = 0;
    }

    void CarveL(Vector2Int a, Vector2Int b)
    {
        int x = a.x, z = a.y;
        bool xFirst = rng.Next(2) == 0;
        for (int pass = 0; pass < 2; pass++)
        {
            if ((pass == 0) == xFirst)
                while (x != b.x) { x += x < b.x ? 1 : -1; CarvePassage(x, z); }
            else
                while (z != b.y) { z += z < b.y ? 1 : -1; CarvePassage(x, z); }
        }
    }

    bool Wide(int x, int z, bool alongZ)
    {
        if (IsWall(x, z)) return false;
        return alongZ ? (!IsWall(x - 1, z) || !IsWall(x + 1, z)) : (!IsWall(x, z - 1) || !IsWall(x, z + 1));
    }

    // Big hall split by a wall with arched openings, like the reference image.
    void CarveArchHall()
    {
        if (useOriginalHallArchGallery && ResolveOriginalHallArchGalleryPrefab() != null)
        {
            // The supplied OBJ is the 15 x 15 module "Hall_Arch_Gallery": stamp its real tile
            // pattern (walls, arches, 4 doors) so the map matches the model (BackroomsLevel0_HallGallery.cs).
            CarveOriginalHallArchGallery();
            return;
        }

        int w = rng.Next(minArchHall, maxArchHall + 1);
        int h = rng.Next(minArchHall, maxArchHall + 1);

        // Pick a spot that does not overlap another arch hall. Overlapping halls
        // used to slice each other's divider walls apart and leave random wall
        // stubs standing in the middle of the merged halls.
        RectInt hall = new RectInt(0, 0, 0, 0);
        bool placed = false;
        for (int attempt = 0; attempt < 24 && !placed; attempt++)
        {
            int cx = rng.Next(3, Mathf.Max(4, width - w - 3));
            int cz = rng.Next(3, Mathf.Max(4, height - h - 3));
            hall = new RectInt(cx, cz, w, h);
            placed = true;
            var padded = new RectInt(cx - 2, cz - 2, w + 4, h + 4);
            for (int i = 0; i < placedArchHalls.Count; i++)
                if (placedArchHalls[i].Overlaps(padded)) { placed = false; break; }
        }
        if (!placed) return;
        placedArchHalls.Add(hall);

        for (int x = hall.x; x < hall.x + w; x++)
            for (int z = hall.y; z < hall.y + h; z++)
            {
                Set(x, z, 0);
            }

        // The divider wall runs across the middle of the hall, along X or Z.
        bool alongX = rng.Next(2) == 0;
        int line = alongX ? hall.y + h / 2 : hall.x + w / 2;
        int start = alongX ? hall.x : hall.y;
        int len = alongX ? w : h;
        Vector2Int P(int a) => alongX ? new Vector2Int(a, line) : new Vector2Int(line, a);

        // Space portals using their real width, so neighbouring openings never overlap.
        int openingTiles = Mathf.Clamp(archOpeningWidth, 2, Mathf.Max(2, len - 2));
        int openings = Mathf.Max(1, len / (openingTiles + 3));
        var centers = new List<int>();
        for (int k = 1; k <= openings; k++) centers.Add(start + (k * len) / (openings + 1));

        var isOpening = new bool[len];
        foreach (int c in centers)
        {
            int left = (openingTiles - 1) / 2;
            int right = openingTiles / 2;
            for (int a = c - left; a <= c + right; a++)
                if (a >= start && a < start + len) isOpening[a - start] = true;
        }

        for (int a = start; a < start + len; a++)
        {
            if (isOpening[a - start]) continue;
            var p = P(a);
            Set(p.x, p.y, 1);
        }

        // Mark the whole divider line (walls and openings) as protected so the
        // floating-fragment cleanup pass can never delete the arch walls.
        for (int a = start; a < start + len; a++)
        {
            var p = P(a);
            if (p.x < 0 || p.y < 0 || p.x >= width || p.y >= height) continue;
            protectedTile[p.x, p.y] = true;
        }

        foreach (int c in centers)
        {
            int left = (openingTiles - 1) / 2;
            BuildArchOpening(P(c - left), openingTiles, alongX);
        }
    }

    // ------------------------------------------------------------------
    // One arched opening in a one-tile-thick divider wall. Shared by the
    // procedural arch halls and the modular layout ('a' tiles in a module).
    //   firstTile    : first tile of the opening, counting along the divider
    //   openingTiles : width of the opening in tiles (>= 2 looks best)
    //   alongX       : true when the divider wall runs along X
    // ------------------------------------------------------------------
    void BuildArchOpening(Vector2Int firstTile, int openingTiles, bool alongX)
    {
        float ts = tileSize;
        // A lower spring line creates a visibly deeper, more generous curve without
        // letting the custom mesh spill into the neighbouring wall tiles.
        const float archClearance = 0.0125f;
        float half = Mathf.Max(0.05f, openingTiles * ts * 0.5f - archClearance);
        float spring = wallHeight * archSpringRatio;
        float peak = wallHeight * archPeakRatio;
        // Match the divider's actual grid-cell depth. The opening center below is
        // shifted to the midpoint of the occupied tiles, so both outer faces land
        // exactly on the same planes as the generated wall faces.
        float wallThick = Mathf.Max(0.05f, ts - archClearance * 2f);
        float halfThick = wallThick * 0.5f;

        Vector3 A = alongX ? Vector3.right : Vector3.forward;   // along divider wall
        Vector3 T = alongX ? Vector3.forward : Vector3.right;   // perpendicular through wall
        const int seg = 48; // smooth curve


        int left = (openingTiles - 1) / 2;
        Vector2Int step = alongX ? new Vector2Int(1, 0) : new Vector2Int(0, 1);
        var centerTile = firstTile + step * left;
        Vector3 origin = TileCenter(firstTile.x, firstTile.y) + A * ((openingTiles - 1) * 0.5f) * ts;
        for (int k = 0; k < openingTiles; k++)
        {
            var t = firstTile + step * k;
            if (t.x >= 0 && t.y >= 0 && t.x < width && t.y < height) occupied[t.x, t.y] = true;
        }

        var holder = new CustomMeshHolder { tile = centerTile, submesh = 0 };

        // Calculate points along arch curve
        Vector3[] pFront = new Vector3[seg + 1];
        Vector3[] pBack = new Vector3[seg + 1];
        Vector2[] uvFront = new Vector2[seg + 1];
        Vector2[] uvBack = new Vector2[seg + 1];

        for (int i = 0; i <= seg; i++)
        {
            float u = -1f + 2f * i / seg;
            float xLocal = u * half;
            float yLocal = spring + (peak - spring) * Mathf.Sqrt(Mathf.Clamp01(1f - u * u));

            pFront[i] = origin + A * xLocal + Vector3.up * yLocal + T * halfThick;
            pBack[i] = origin + A * xLocal + Vector3.up * yLocal - T * halfThick;

            uvFront[i] = new Vector2((xLocal + half) / ts, yLocal / wallHeight);
            uvBack[i] = new Vector2((xLocal + half) / ts, yLocal / wallHeight);
        }

        // Top ceiling edge points for the arch front and back faces
        Vector3 topLFront = origin - A * half + Vector3.up * wallHeight + T * halfThick;
        Vector3 topRFront = origin + A * half + Vector3.up * wallHeight + T * halfThick;
        Vector3 topLBack = origin - A * half + Vector3.up * wallHeight - T * halfThick;
        Vector3 topRBack = origin + A * half + Vector3.up * wallHeight - T * halfThick;

        // 1. Spandrel Front Face (above curve to ceiling)
        // Fan or trapezoid strips from ceiling edge down to exact curve points
        for (int i = 0; i < seg; i++)
        {
            float t0 = (float)i / seg;
            float t1 = (float)(i + 1) / seg;
            Vector3 c0Front = Vector3.Lerp(topLFront, topRFront, t0);
            Vector3 c1Front = Vector3.Lerp(topLFront, topRFront, t1);

            Vector2 uvC0 = new Vector2(t0 * (2f * half / ts), 1f);
            Vector2 uvC1 = new Vector2(t1 * (2f * half / ts), 1f);

            // Build every surface from its intended outward normal. This removes
            // the old hand-guessed winding that made some arches render black.
            AddQuadFacing(holder, c0Front, c1Front, pFront[i + 1], pFront[i],
                uvC0, uvC1, uvFront[i + 1], uvFront[i], T);

            // Quad back: c1Back -> c0Back -> pBack[i] -> pBack[i+1] (CCW facing -T)
            Vector3 c0Back = Vector3.Lerp(topLBack, topRBack, t0);
            Vector3 c1Back = Vector3.Lerp(topLBack, topRBack, t1);
            AddQuadFacing(holder, c1Back, c0Back, pBack[i], pBack[i + 1],
                uvC1, uvC0, uvBack[i], uvBack[i + 1], -T);
        }

        // 2. Arch Soffit (inner curved underside connecting front and back)
        for (int i = 0; i < seg; i++)
        {
            // Underside quads: pFront[i] -> pFront[i+1] -> pBack[i+1] -> pBack[i] (facing into arch)
            float u0 = (float)i / seg * 3f;
            float u1 = (float)(i + 1) / seg * 3f;
            Vector2 uv0F = new Vector2(u0, 0f);
            Vector2 uv1F = new Vector2(u1, 0f);
            Vector2 uv1B = new Vector2(u1, wallThick / ts);
            Vector2 uv0B = new Vector2(u0, wallThick / ts);

            AddQuadFacing(holder, pFront[i], pFront[i + 1], pBack[i + 1], pBack[i],
                uv0F, uv1F, uv1B, uv0B, Vector3.down);
        }

        // 3. Side vertical jambs (from floor y=0 up to spring line at left and right edges)
        // Left jamb: x = -half, y from 0 to spring
        Vector3 jLFrontBottom = origin - A * half + T * halfThick;
        Vector3 jLFrontSpring = pFront[0];
        Vector3 jLBackSpring = pBack[0];
        Vector3 jLBackBottom = origin - A * half - T * halfThick;
        // Face pointing towards center (+A)
        AddQuadFacing(holder, jLFrontSpring, jLBackSpring, jLBackBottom, jLFrontBottom,
            new Vector2(0f, spring / wallHeight), new Vector2(wallThick / ts, spring / wallHeight),
            new Vector2(wallThick / ts, 0f), new Vector2(0f, 0f), A);

        // Right jamb: x = +half, y from 0 to spring
        Vector3 jRFrontBottom = origin + A * half + T * halfThick;
        Vector3 jRFrontSpring = pFront[seg];
        Vector3 jRBackSpring = pBack[seg];
        Vector3 jRBackBottom = origin + A * half - T * halfThick;
        // Face pointing towards center (-A)
        AddQuadFacing(holder, jRBackSpring, jRFrontSpring, jRFrontBottom, jRBackBottom,
            new Vector2(0f, spring / wallHeight), new Vector2(wallThick / ts, spring / wallHeight),
            new Vector2(wallThick / ts, 0f), new Vector2(0f, 0f), -A);

        holder.WeldForSmoothNormals();
        customMeshes.Add(holder);
    }

    void AddQuadToHolder(CustomMeshHolder h, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
    {
        int i = h.verts.Count;
        h.verts.Add(p0); h.verts.Add(p1); h.verts.Add(p2); h.verts.Add(p3);
        h.uvs.Add(u0); h.uvs.Add(u1); h.uvs.Add(u2); h.uvs.Add(u3);
        h.tris.Add(i); h.tris.Add(i + 1); h.tris.Add(i + 2);
        h.tris.Add(i); h.tris.Add(i + 2); h.tris.Add(i + 3);
    }

    void AddQuadFacing(CustomMeshHolder h, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
        Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3, Vector3 desiredNormal)
    {
        int i = h.verts.Count;
        h.verts.Add(p0); h.verts.Add(p1); h.verts.Add(p2); h.verts.Add(p3);
        h.uvs.Add(u0); h.uvs.Add(u1); h.uvs.Add(u2); h.uvs.Add(u3);
        Vector3 normal = Vector3.Cross(p1 - p0, p2 - p0);
        bool reverse = Vector3.Dot(normal, desiredNormal) < 0f;
        if (reverse)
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

    void AddLintels()
    {
        float bottom = wallHeight * 0.75f, thick = 0.25f, hgt = wallHeight - bottom;
        for (int x = 1; x < width - 1; x++)
            for (int z = 1; z < height - 1; z++)
            {
                if (map[x, z] != 0 || occupied[x, z]) continue;
                bool wallsX = IsWall(x - 1, z) && IsWall(x + 1, z);
                bool wallsZ = IsWall(x, z - 1) && IsWall(x, z + 1);
                Vector3 c = TileCenter(x, z) + Vector3.up * (bottom + hgt * 0.5f);

                if (wallsX && !wallsZ)
                {
                    bool door = Wide(x, z + 1, true) || Wide(x, z - 1, true);
                    if (rng.NextDouble() < (door ? lintelChance : 0.03))
                    { boxes.Add(new Box { tile = new Vector2Int(x, z), c = c, s = new Vector3(tileSize, hgt, thick) }); occupied[x, z] = true; if (door) AddDoorFrame(x, z, true, Wide(x, z + 1, true) ? 1 : -1); }
                }
                else if (wallsZ && !wallsX)
                {
                    bool door = Wide(x + 1, z, false) || Wide(x - 1, z, false);
                    if (rng.NextDouble() < (door ? lintelChance : 0.03))
                    { boxes.Add(new Box { tile = new Vector2Int(x, z), c = c, s = new Vector3(thick, hgt, tileSize) }); occupied[x, z] = true; if (door) AddDoorFrame(x, z, false, Wide(x + 1, z, false) ? 1 : -1); }
                }
            }
    }

    void AddDetails()
    {
        float ps = tileSize * 0.28f;
        foreach (var r in pillarRooms)
        {
            int step = rng.Next(2, 4);
            for (int x = r.xMin + 1; x < r.xMax - 1; x += step)
                for (int z = r.yMin + 1; z < r.yMax - 1; z += step)
                {
                    if (!Open8(x, z) || occupied[x, z]) continue;
                    occupied[x, z] = true;
                    boxes.Add(new Box { tile = new Vector2Int(x, z), c = TileCenter(x, z) + Vector3.up * wallHeight * 0.5f, s = new Vector3(ps, wallHeight, ps) });
                }
        }

        // Random partition walls were removed on purpose: they were the main
        // source of stray wall slivers appearing in the middle of open halls.

        // Column rings replace the old solid wall blocks: the room keeps an
        // architectural colonnade but the centre stays fully open.
        foreach (var r in columnRings)
        {
            int inset = 2;
            int xA = r.xMin + inset, xB = r.xMax - 1 - inset;
            int zA = r.yMin + inset, zB = r.yMax - 1 - inset;
            if (xB - xA < 3 || zB - zA < 3) continue;
            int midX = (xA + xB) / 2, midZ = (zA + zB) / 2;

            for (int x = xA; x <= xB; x += 2)
            {
                if (Mathf.Abs(x - midX) <= 1) continue; // doorway gap
                TryPlaceColumn(x, zA, ps); TryPlaceColumn(x, zB, ps);
            }
            for (int z = zA + 1; z < zB; z += 2)
            {
                if (Mathf.Abs(z - midZ) <= 1) continue; // doorway gap
                TryPlaceColumn(xA, z, ps); TryPlaceColumn(xB, z, ps);
            }
        }
    }

    void TryPlaceColumn(int x, int z, float ps)
    {
        if (x < 1 || z < 1 || x >= width - 1 || z >= height - 1) return;
        if (occupied[x, z] || !Open8(x, z)) return;
        occupied[x, z] = true;
        boxes.Add(new Box { tile = new Vector2Int(x, z), c = TileCenter(x, z) + Vector3.up * wallHeight * 0.5f, s = new Vector3(ps, wallHeight, ps) });
    }

    void AddFurniture()
    {
        int placed = 0;
        for (int x = 2; x < width - 2 && placed < maxFurnitureItems; x++)
            for (int z = 2; z < height - 2 && placed < maxFurnitureItems; z++)
            {
                if (occupied[x, z] || !Open8(x, z) || rng.NextDouble() > furnitureChance) continue;
                bool roomSpot = Open8(x - 2, z) && Open8(x + 2, z) && Open8(x, z - 2) && Open8(x, z + 2);
                bool corridorSpot = Wide(x, z, rng.Next(2) == 0);
                if ((roomSpot && !furnitureInRooms) || (corridorSpot && !furnitureInCorridors)) continue;
                if (!roomSpot && !corridorSpot) continue;

                int kind = rng.Next(3);
                bool alongX = rng.Next(2) == 0;
                if (kind == 0) AddSofa(new Vector2Int(x, z), alongX);
                else if (kind == 1) AddTable(new Vector2Int(x, z), alongX);
                else AddBench(new Vector2Int(x, z), alongX);
                occupied[x, z] = true;
                placed++;
            }
    }

    void AddFurnitureBox(Vector2Int tile, Vector3 center, Vector3 size)
    {
        boxes.Add(new Box { tile = tile, c = center + Vector3.up * furnitureYOffset, s = size, submesh = 4 });
    }

    void AddSofa(Vector2Int tile, bool alongX)
    {
        Vector3 c = TileCenter(tile.x, tile.y);
        Vector3 axis = alongX ? Vector3.right : Vector3.forward;
        Vector3 side = alongX ? Vector3.forward : Vector3.right;
        if (TryAddSofaModel(tile, c, side)) return;   // imported sofa model (BackroomsLevel0_Sofa.cs)
        float w = tileSize * 0.82f, d = tileSize * 0.52f;
        AddFurnitureBox(tile, c + side * d * 0.18f + Vector3.up * 0.32f,
            alongX ? new Vector3(w, 0.42f, d * 0.62f) : new Vector3(d * 0.62f, 0.42f, w));
        AddFurnitureBox(tile, c - side * d * 0.22f + Vector3.up * 0.72f,
            alongX ? new Vector3(w, 0.72f, d * 0.18f) : new Vector3(d * 0.18f, 0.72f, w));
        AddFurnitureBox(tile, c + axis * w * 0.32f + Vector3.up * 0.62f,
            alongX ? new Vector3(w * 0.16f, 0.5f, d * 0.62f) : new Vector3(d * 0.62f, 0.5f, w * 0.16f));
    }

    void AddTable(Vector2Int tile, bool alongX)
    {
        Vector3 c = TileCenter(tile.x, tile.y);
        Vector3 top = alongX ? new Vector3(tileSize * 0.72f, 0.12f, tileSize * 0.5f)
                             : new Vector3(tileSize * 0.5f, 0.12f, tileSize * 0.72f);
        AddFurnitureBox(tile, c + Vector3.up * 0.82f, top);
        float leg = tileSize * 0.10f;
        foreach (Vector3 p in new[] {
            new Vector3(-top.x * 0.36f, 0.4f, -top.z * 0.36f),
            new Vector3(top.x * 0.36f, 0.4f, -top.z * 0.36f),
            new Vector3(-top.x * 0.36f, 0.4f, top.z * 0.36f),
            new Vector3(top.x * 0.36f, 0.4f, top.z * 0.36f) })
            AddFurnitureBox(tile, c + p, new Vector3(leg, 0.8f, leg));
    }

    void AddBench(Vector2Int tile, bool alongX)
    {
        Vector3 c = TileCenter(tile.x, tile.y);
        Vector3 size = alongX ? new Vector3(tileSize * 0.82f, 0.16f, tileSize * 0.28f)
                              : new Vector3(tileSize * 0.28f, 0.16f, tileSize * 0.82f);
        AddFurnitureBox(tile, c + Vector3.up * 0.48f, size);
        float leg = tileSize * 0.09f;
        AddFurnitureBox(tile, c + Vector3.up * 0.24f + Vector3.left * size.x * 0.3f, new Vector3(leg, 0.48f, leg));
        AddFurnitureBox(tile, c + Vector3.up * 0.24f + Vector3.right * size.x * 0.3f, new Vector3(leg, 0.48f, leg));
    }

    // ---------------- MESH ----------------

    class MeshBuilder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] t;

        public MeshBuilder(int subs)
        {
            t = new List<int>[subs];
            for (int i = 0; i < subs; i++) t[i] = new List<int>();
        }

        public void Quad(int sub, Vector3 c, Vector3 n, Vector3 up, float hw, float hh, Vector2 a, Vector2 b)
        {
            Vector3 r = Vector3.Cross(up, -n).normalized * hw;
            Vector3 u = up * hh;
            int i = v.Count;
            v.Add(c - r - u); v.Add(c - r + u); v.Add(c + r + u); v.Add(c + r - u);
            uv.Add(new Vector2(a.x, a.y)); uv.Add(new Vector2(a.x, b.y)); uv.Add(new Vector2(b.x, b.y)); uv.Add(new Vector2(b.x, a.y));
            t[sub].Add(i); t[sub].Add(i + 1); t[sub].Add(i + 2);
            t[sub].Add(i); t[sub].Add(i + 2); t[sub].Add(i + 3);
        }

        public void Box(int sub, Vector3 c, Vector3 s, float wallH, float ts)
        {
            Vector3 e = s * 0.5f;
            Vector2 a = new Vector2(0, (c.y - e.y) / wallH);
            Vector2 bz = new Vector2(s.z / ts, (c.y + e.y) / wallH);
            Vector2 bx = new Vector2(s.x / ts, (c.y + e.y) / wallH);
            Quad(sub, c + Vector3.right * e.x, Vector3.right, Vector3.up, e.z, e.y, a, bz);
            Quad(sub, c - Vector3.right * e.x, Vector3.left, Vector3.up, e.z, e.y, a, bz);
            Quad(sub, c + Vector3.forward * e.z, Vector3.forward, Vector3.up, e.x, e.y, a, bx);
            Quad(sub, c - Vector3.forward * e.z, Vector3.back, Vector3.up, e.x, e.y, a, bx);
            Quad(sub, c + Vector3.up * e.y, Vector3.up, Vector3.forward, e.x, e.z, Vector2.zero, new Vector2(s.x / ts, s.z / ts));
            Quad(sub, c - Vector3.up * e.y, Vector3.down, Vector3.forward, e.x, e.z, Vector2.zero, new Vector2(s.x / ts, s.z / ts));
        }

        public void AddTriangle(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector2 uv0, Vector2 uv1, Vector2 uv2)
        {
            int i = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2);
            uv.Add(uv0); uv.Add(uv1); uv.Add(uv2);
            t[sub].Add(i); t[sub].Add(i + 1); t[sub].Add(i + 2);
        }

        public void AddQuad(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3)
        {
            int i = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
            uv.Add(uv0); uv.Add(uv1); uv.Add(uv2); uv.Add(uv3);
            t[sub].Add(i); t[sub].Add(i + 1); t[sub].Add(i + 2);
            t[sub].Add(i); t[sub].Add(i + 2); t[sub].Add(i + 3);
        }

        public void Append(int sub, List<Vector3> inV, List<Vector2> inUV, List<int> inT)
        {
            int offset = v.Count;
            v.AddRange(inV);
            uv.AddRange(inUV);
            for (int k = 0; k < inT.Count; k++)
                t[sub].Add(offset + inT[k]);
        }

        public Mesh Build()
        {
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.subMeshCount = t.Length;
            for (int i = 0; i < t.Length; i++) m.SetTriangles(t[i], i);
            m.RecalculateNormals();
            m.RecalculateTangents();   // HDRP Lit needs tangents for the normal maps
            m.RecalculateBounds();
            return m;
        }
    }

    void BuildOriginalHallGalleryObjects()
    {
        if (originalHallGalleryPlacements.Count == 0) return;
        GameObject prefab = ResolveOriginalHallArchGalleryPrefab();
        if (!prefab)
        {
            Debug.LogWarning("Hall_Arch_Gallery was reserved during generation, but no model prefab was found. Put Hall_Arch_Gallery.obj inside Assets/Resources or assign Original Hall Arch Gallery Prefab.");
            return;
        }

        var root = new GameObject("Original_Hall_Arch_Galleries");
        root.transform.SetParent(transform, false);
        Vector3 fit = HallGalleryFitFactor();
        foreach (var hall in originalHallGalleryPlacements)
        {
            GameObject instance = Instantiate(prefab, root.transform, false);
            instance.name = "Hall_Arch_Gallery_" + hall.x + "_" + hall.y;
            // Origin of the model = centre of its middle tile, floor at y = 0.
            instance.transform.localPosition = TileCenter(hall.x + hall.width / 2, hall.y + hall.height / 2);
            instance.transform.localRotation = Quaternion.Euler(0f, originalHallGalleryYaw, 0f) * prefab.transform.localRotation;
            instance.transform.localScale = Vector3.Scale(prefab.transform.localScale, fit);
            FinalizeHallGalleryInstance(instance, fit);   // level materials, true-size props, colliders
        }
    }

    void BuildChunks()
    {
        float hs = tileSize * 0.5f;
        ChooseWindows();   // wall faces that get a window (BackroomsLevel0_Windows.cs)
        Material[] chunkMats = mats;
        if (windowMat != null)
        {
            chunkMats = new Material[mats.Length + 1];   // wall chunks get the fog pane as an extra (7th) submesh
            for (int i = 0; i < mats.Length; i++) chunkMats[i] = mats[i];
            chunkMats[SubFog] = windowMat;
        }
        var boxByChunk = new Dictionary<Vector2Int, List<Box>>();
        foreach (var b in boxes)
        {
            var key = new Vector2Int(b.tile.x / chunkSize, b.tile.y / chunkSize);
            if (!boxByChunk.TryGetValue(key, out var list)) boxByChunk[key] = list = new List<Box>();
            list.Add(b);
        }

        for (int cx = 0; cx * chunkSize < width; cx++)
            for (int cz = 0; cz * chunkSize < height; cz++)
            {
                var mb = new MeshBuilder(windowMat != null ? 7 : 6); // 0 wall, 1 carpet, 2 ceiling, 3 lamp, 4 furniture, 5 concrete, 6 window fog
                var tb = new MeshBuilder(1); // baseboards (render only)
                var sb = windowsPassSunlight && windowEdges.Count > 0 ? new MeshBuilder(1) : null;   // invisible light blockers (BackroomsLevel0_Windows.cs)
                int xEnd = Mathf.Min(width, (cx + 1) * chunkSize), zEnd = Mathf.Min(height, (cz + 1) * chunkSize);

                for (int x = cx * chunkSize; x < xEnd; x++)
                    for (int z = cz * chunkSize; z < zEnd; z++)
                    {
                        if (map[x, z] != 0) continue;
                        Vector3 c = TileCenter(x, z);

                        // Tiles of a module that was replaced by an edited model (BackroomsLevel0_ModuleKit.cs)
                        // get no generated floor, ceiling, walls or baseboards - the model brings them.
                        bool replaced = IsReplacedTile(x, z);
                        bool originalGallery = IsOriginalHallGalleryTile(x, z);
                        if (!replaced && !originalGallery)
                        {
                            mb.Quad(1, c, Vector3.up, Vector3.forward, hs, hs, new Vector2(x, z) * 0.25f, new Vector2(x + 1, z + 1) * 0.25f);
                            mb.Quad(2, c + Vector3.up * wallHeight, Vector3.down, Vector3.forward, hs, hs, Vector2.zero, Vector2.one);
                            AddLightBlockersTile(sb, c, hs);

                            for (int d = 0; d < 4; d++)
                            {
                                if (!IsWall(x + Dirs[d].x, z + Dirs[d].y)) continue;
                                if (openEdges.Contains(EdgeKey(x, z, d))) continue; // set-piece doorway
                                Vector3 dir = new Vector3(Dirs[d].x, 0, Dirs[d].y);
                                int wKey = EdgeKey(x, z, d);
                                if (windowEdges.Contains(wKey)) AddWindowFace(mb, tb, sb, c, d, hs, wKey);   // wall with an opening + fog pane
                                else
                                {
                                    mb.Quad(0, c + dir * hs + Vector3.up * wallHeight * 0.5f, -dir, Vector3.up, hs, wallHeight * 0.5f, Vector2.zero, Vector2.one);
                                    AddLightBlockersWall(sb, c, d, hs);
                                }
                                if (generateBaseboards) AddBaseboard(tb, c, dir, hs);
                            }
                        }

                        // One fixture and one light share the exact same tile and position.
                        // Open8 keeps fixtures away from walls, pillars, and partitions.
                        // (Replaced modules mark all their tiles occupied, so they use their own switch.)
                        bool ceilingMount = (originalGallery ? keepGeneratorLampsInOriginalHallGallery :
                                            (replaced ? keepLampsInReplacedModules : !occupied[x, z])) && Open8(x, z) &&
                                            x % lampSpacing == 0 && z % lampSpacing == 0;
                        if (ceilingMount)
                        {
                            Vector3 lampPos = c + Vector3.up * (wallHeight - 0.025f);
                            mb.Quad(3, lampPos, Vector3.down, Vector3.forward, 0.42f, 0.12f, Vector2.zero, Vector2.one);
                            AddLight(c + Vector3.up * (wallHeight - 0.18f));
                        }
                    }

                foreach (var cm in customMeshes)
                    if (cm.tile.x / chunkSize == cx && cm.tile.y / chunkSize == cz &&
                        !IsReplacedTile(cm.tile.x, cm.tile.y) && !IsOriginalHallGalleryTile(cm.tile.x, cm.tile.y))
                        mb.Append(cm.submesh, cm.verts, cm.uvs, cm.tris);

                if (boxByChunk.TryGetValue(new Vector2Int(cx, cz), out var bl))
                    foreach (var b in bl)
                    {
                        if (!b.plug && (IsReplacedTile(b.tile.x, b.tile.y) || IsOriginalHallGalleryTile(b.tile.x, b.tile.y))) continue;
                        mb.Box(b.submesh, b.c, b.s, wallHeight, tileSize);
                    }

                if (mb.v.Count == 0) continue;

                var go = new GameObject($"Chunk_{cx}_{cz}");
                go.transform.SetParent(transform, false);
                var mesh = mb.Build();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var chunkRenderer = go.AddComponent<MeshRenderer>();
                chunkRenderer.sharedMaterials = chunkMats;
                // the generated walls / ceilings are one-sided quads: they must also block light that hits their back side
                if (windowsPassSunlight) chunkRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                BuildTrimChunk(cx, cz, tb);
                BuildLightBlockerChunk(cx, cz, sb);
            }
    }

    // Shadow bias, normal bias and shadow near plane forced to exactly 0.
    static void ZeroLightShadowBias(Light l)
    {
        if (l == null) return;
        l.shadowBias = 0f;
        l.shadowNormalBias = 0f;
        l.shadowNearPlane = BackroomsRP.IsHDRP ? 0.01f : 0f;   // HDRP rejects a near plane of exactly 0

        // URP ignores the Light's own bias values while "Use Pipeline Settings" is on.
        // Done with reflection so the project still compiles without the URP package.
        var ald = l.GetComponent("UniversalAdditionalLightData");
        if (ald != null)
        {
            var prop = ald.GetType().GetProperty("usePipelineSettings");
            if (prop != null && prop.CanWrite) prop.SetValue(ald, false, null);
        }
    }

    void ApplyZeroShadowBiasToAllLights()
    {
#if UNITY_2022_2_OR_NEWER
        var all = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
        var all = FindObjectsOfType<Light>();
#endif
        foreach (var l in all) ZeroLightShadowBias(l);
    }

    void AddLight(Vector3 p, float rangeMul = 1f)
    {
        // Point lights avoid the giant circular spotlight pools and preserve natural falloff.
        var go = new GameObject("CeilingLamp_Light");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = p;

        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        BackroomsRP.InitLight(l);            // HDRP: physical light data (candela)
        l.range = lampLightRange * rangeMul;
        // every lamp has its own brightness, so a row of lamps is not a row of copies
        // (own random stream: the main 'rng' sequence - and with it the level - stays exactly as it was)
        float vary = lampIntensityVariation <= 0f ? 0f
                   : (lampRng != null ? (float)(lampRng.NextDouble() * 2.0 - 1.0) : Random.Range(-1f, 1f));
        float baseIntensity = LampLight * (1f + vary * lampIntensityVariation);
        BackroomsRP.SetLightIntensity(l, baseIntensity);
        l.bounceIntensity = 0.55f;
        l.color = lampLightColor;
        l.shadows = LightShadows.Soft;
        l.shadowStrength = Mathf.Clamp01(lampShadowStrength * shadowStrength);
        ZeroLightShadowBias(l);   // bias, normal bias and near plane all 0
        if (lampShadowBias > 0f) { l.shadowBias = lampShadowBias; l.shadowNormalBias = lampShadowBias * 0.5f; }
        if (lampShadowSoftness > 0f) BackroomsRP.SetShadowSoftness(l, lampShadowSoftness);
        l.cullingMask = ~0;
#if UNITY_EDITOR
        // Light.lightmapBakeType is an Editor-only API (it configures baking and is
        // compiled out of player builds -> CS1061 at Build time). Lights are Realtime
        // by default at runtime anyway, so skipping this in builds changes nothing.
        l.lightmapBakeType = LightmapBakeType.Realtime;
#endif
        lights.Add(l);
        lampBase.Add(baseIntensity);
    }

    // A lamp near the player dips and jumps for a moment, then returns to exactly its own brightness.
    void UpdateLampFlicker()
    {
        if (lights.Count == 0) return;
        float now = Time.time;

        for (int i = flickerLamps.Count - 1; i >= 0; i--)
        {
            int li = flickerLamps[i];
            Light l = li < lights.Count ? lights[li] : null;
            if (l == null) { RemoveFlicker(i); continue; }
            if (now >= flickerEnd[i])
            {
                if (li < lampBase.Count) BackroomsRP.SetLightIntensity(l, lampBase[li]);
                RemoveFlicker(i);
                continue;
            }
            if (now >= flickerNext[i])
            {
                flickerNext[i] = now + Random.Range(0.04f, 0.13f);
                if (li < lampBase.Count) BackroomsRP.SetLightIntensity(l, lampBase[li] * Random.Range(0.45f, 0.92f));
            }
        }

        if (now < nextFlicker) return;
        nextFlicker = now + Random.Range(0.5f, 2.2f);
        if (lampFlickerChance <= 0f || Random.value > lampFlickerChance || flickerLamps.Count >= 4) return;

        // a lamp near the player, so the flicker happens where it can be seen
        Transform viewer = FindShadowBudgetViewer();
        if (viewer == null) return;
        Vector3 vp = viewer.position;
        int best = -1, near = 0;
        for (int li = 0; li < lights.Count; li++)
        {
            var cand = lights[li];
            if (cand == null || !cand.enabled || flickerLamps.Contains(li)) continue;
            if ((cand.transform.position - vp).sqrMagnitude > 25f * 25f) continue;
            near++;
            if (Random.Range(0, near) == 0) best = li;      // reservoir pick: one of the near lamps, equally likely
        }
        if (best < 0) return;

        flickerLamps.Add(best);
        flickerEnd.Add(now + Random.Range(0.25f, 1.1f));
        flickerNext.Add(now);
    }

    void RemoveFlicker(int i)
    {
        flickerLamps.RemoveAt(i);
        flickerEnd.RemoveAt(i);
        flickerNext.RemoveAt(i);
    }

    void Update()
    {
        UpdateShadowBudget();      // only the nearest lamps cast shadows (BackroomsLevel0_Perf.cs)
        UpdateWindowLights();      // stable fade in/out of the window lights (BackroomsLevel0_Windows.cs)
        UpdateWindowRainAudio();   // 3D rain at the nearest windows (BackroomsLevel0_WindowRainAudio.cs)
        UpdateSprinklers();        // pull stations, spray and wet floor (BackroomsLevel0_Sprinklers.cs)
        UpdateFovCulling();        // F10 toggle + live tuning of the FOV culling (BackroomsLevel0_Perf.cs)
        UpdateDoorInteraction();   // E = open / close the door you look at (BackroomsLevel0_Doors.cs)
        if (Application.isPlaying && map != null && Input.GetKeyDown(spawnShadowKey)) SetupShadowEncounter(true);
        if (Application.isPlaying) UpdateLampFlicker();
    }

    void SetupRealisticLighting()
    {
        if (pitchBlackEnvironment)
        {
            SetPitchBlackEnvironment();
            return;
        }
        // Skybox ambient + skybox reflections only when the scene really has a skybox: with none, a
        // skybox ambient would be black and the level would lose its fill light.
        if (RenderSettings.skybox != null)
        {
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 0.72f;
            RenderSettings.reflectionIntensity = 0.40f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        }
        else
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.48f, 0.43f, 0.30f);
            RenderSettings.reflectionIntensity = 0.40f;
        }
        // the same fog the plain atmosphere uses, so nothing is lost when this path is the one that runs
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.45f, 0.41f, 0.25f);
        RenderSettings.fogDensity = 0.004f;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowProjection = ShadowProjection.CloseFit;
        QualitySettings.shadowDistance = Mathf.Max(35f, lampLightRange * 4f);
        QualitySettings.shadowCascades = 4;
        RenderSettings.subtractiveShadowColor = new Color(0.12f, 0.10f, 0.06f);
        BackroomsRP.ApplyEnvironment(new Color(0.45f, 0.41f, 0.25f), 0.004f, new Color(0.48f, 0.43f, 0.30f) * 0.72f, false);

        // Do not spawn overlapping realtime probes. They are a common source of black
        // clipping/artifacts in large procedural scenes. The skybox handles reflections.
        // Add a few baked probes manually later if the project needs glossy reflections.
    }

    void SetupAtmosphere()
    {
        if (pitchBlackEnvironment)
        {
            SetPitchBlackEnvironment();
            return;
        }
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.48f, 0.43f, 0.30f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.45f, 0.41f, 0.25f);
        RenderSettings.fogDensity = 0.004f;
        BackroomsRP.ApplyEnvironment(new Color(0.45f, 0.41f, 0.25f), 0.004f, new Color(0.48f, 0.43f, 0.30f), false);
    }

    // ---------------- MATERIALS & PROCEDURAL TEXTURES ----------------

    Material[] CreateMaterials()
    {
        Material Make(Texture2D tex, float smooth)
        {
            var m = BackroomsRP.CreateLit();
            if (tex != null) BackroomsRP.SetBaseTexture(m, tex);
            BackroomsRP.SetSmoothness(m, smooth);
            BackroomsRP.SetMetallic(m, 0f);
            return m;
        }

        Material wallMat = wallMaterial;
        if (!wallMat)
        {
            var wall = Own(WallTexture());
            wallMat = Own(Make(wall, 0.08f));
            BackroomsRP.SetNormalMap(wallMat, Own(BuildNormalMap(wall, 1.2f)), 1f);
        }

        Material carpetMat = floorMaterial;
        if (!carpetMat)
        {
            var carpet = Own(CarpetTexture());
            carpetMat = Own(Make(carpet, 0.02f));
            BackroomsRP.SetNormalMap(carpetMat, Own(BuildNormalMap(carpet, 5.5f)), 0.65f);
            BackroomsRP.SetSmoothness(carpetMat, 0f);
            BackroomsRP.SetMetallic(carpetMat, 0f);
        }
        BackroomsRP.SetSmoothness(carpetMat, 0f);
        BackroomsRP.SetMetallic(carpetMat, 0f);

        // ---- Fluorescent panel material (build-safe) ------------------------
        // Preference order:
        //   1) A material assigned in the inspector (serialized -> always shipped).
        //   2) BackroomsRP.CreateUnlit: a flat always-bright panel. Built-in/URP use an unlit
        //      shader; HDRP uses HDRP/Lit with an exposure-calibrated emissive colour (its
        //      variants are kept in builds by Editor/LampEmissionVariantKeeper.cs).
        Material lamp = lampMaterial;
        if (!lamp)
        {
            // Always-bright warm panel that never depends on scene lighting.
            //  * Built-in / URP: flat unlit colour (zero keyword variants -> nothing for the build to strip).
            //  * HDRP: HDRP/Lit with a black albedo and an emissive colour calibrated to the fixed
            //    exposure (see BackroomsRP). Its keyword variants are kept in builds by
            //    Editor/LampEmissionVariantKeeper.cs.
            lamp = Own(BackroomsRP.CreateUnlit(new Color(1f, 0.95f, 0.78f, 1f), 2f, "CeilingLamp_Panel"));
        }

        Material ceilingMat = ceilingMaterial;
        if (!ceilingMat)
        {
            var ceiling = Own(CeilingTexture());
            ceilingMat = Own(Make(ceiling, 0.12f));
            BackroomsRP.SetNormalMap(ceilingMat, Own(BuildNormalMap(ceiling, 0.7f)), 1f);
            BackroomsRP.SetSmoothness(ceilingMat, 0f);
            BackroomsRP.SetMetallic(ceilingMat, 0f);
        }
        var furniture = Own(Make(null, 0.18f));
        BackroomsRP.SetBaseColor(furniture, new Color(0.20f, 0.08f, 0.045f));
        Material concreteMat = concreteMaterial;
        if (!concreteMat)
        {
            var concrete = Own(ConcreteTexture());
            concreteMat = Own(Make(concrete, 0.04f));
            BackroomsRP.SetNormalMap(concreteMat, Own(BuildNormalMap(concrete, 2.2f)), 1f);
        }
        return new[] { wallMat, carpetMat, ceilingMat, lamp, furniture, concreteMat };
    }

    // Materials and textures this generator created (never the ones assigned in the inspector).
    // They are freed at the start of the next Generate(), so playing level after level does not pile up
    // half a dozen materials and 512x512 textures on the GPU every single time.
    readonly List<Object> generatedAssets = new List<Object>();

    T Own<T>(T asset) where T : Object
    {
        if (asset != null) generatedAssets.Add(asset);
        return asset;
    }

    void FreeGeneratedAssets()
    {
        for (int i = 0; i < generatedAssets.Count; i++)
        {
            var a = generatedAssets[i];
            if (a == null) continue;
            if (Application.isPlaying) Destroy(a); else DestroyImmediate(a);
        }
        generatedAssets.Clear();
    }

    const int TS = 512;

    static Texture2D NewTex() => new Texture2D(TS, TS, TextureFormat.RGBA32, true)
    { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };

    static float Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    // tileable value noise
    static float TileNoise(float x, float y, int p, int s)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        int xa = ((x0 % p) + p) % p, xb = (xa + 1) % p;
        int ya = ((y0 % p) + p) % p, yb = (ya + 1) % p;
        float a = Hash(xa, ya, s), b = Hash(xb, ya, s), c = Hash(xa, yb, s), d = Hash(xb, yb, s);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Fbm(float u, float v, int period, int oct, int s)
    {
        float sum = 0, amp = 0.5f, norm = 0;
        for (int i = 0; i < oct; i++)
        {
            sum += amp * TileNoise(u * period, v * period, period, s + i * 17);
            norm += amp;
            amp *= 0.5f;
            period *= 2;
        }
        return sum / norm;
    }

    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

    Texture2D WallTexture()
    {
        var tex = NewTex();
        var px = new Color[TS * TS];
        Color baseC = wallTint;
        for (int y = 0; y < TS; y++)
            for (int x = 0; x < TS; x++)
            {
                float u = (float)x / TS, v = (float)y / TS;
                float n = Fbm(u, v, 8, 5, 1);
                float grain = Hash(x, y, 3) * 0.06f;
                float stripe = 0.97f + 0.04f * Mathf.Sin(u * Mathf.PI * 2f * 20f);
                // Clean painted yellow wall: only a very subtle paint variation, no stains or dirt.
                float k = 0.96f + n * 0.035f + grain * 0.02f;
                px[y * TS + x] = new Color(baseC.r * k, baseC.g * k, baseC.b * k * 0.97f, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    Texture2D CarpetTexture()
    {
        var tex = NewTex();
        var px = new Color[TS * TS];
        Color baseC = new Color(0.66f, 0.58f, 0.33f);
        for (int y = 0; y < TS; y++)
            for (int x = 0; x < TS; x++)
            {
                float u = (float)x / TS, v = (float)y / TS;
                float fib = Fbm(u, v, 128, 2, 11);
                float grain = Hash(x, y, 5);
                float mid = Fbm(u, v, 6, 4, 12);
                // Clean carpet: procedural fibers/noise only, no stains or grime.
                float k = 0.88f + fib * 0.10f + grain * 0.035f + mid * 0.035f;
                px[y * TS + x] = new Color(baseC.r * k, baseC.g * k, baseC.b * k, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    Texture2D BuildNormalMap(Texture2D source, float strength)
    {
        // linear = true: a normal map must NOT be sRGB-decoded when it is sampled, otherwise every
        // normal comes out tilted (0.5 -> 0.21) and the walls / carpet / ceiling are lit from the wrong side.
        var normal = new Texture2D(TS, TS, TextureFormat.RGBA32, true, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };
        var src = source.GetPixels();
        var dst = new Color[src.Length];
        float inv = 1f / TS;
        for (int y = 0; y < TS; y++)
            for (int x = 0; x < TS; x++)
            {
                int xm = ((x - 1 + TS) % TS) + y * TS;
                int xp = ((x + 1) % TS) + y * TS;
                int ym = x + ((y - 1 + TS) % TS) * TS;
                int yp = x + ((y + 1) % TS) * TS;
                float dx = (src[xp].grayscale - src[xm].grayscale) * strength;
                float dy = (src[yp].grayscale - src[ym].grayscale) * strength;
                Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                dst[x + y * TS] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        normal.SetPixels(dst);
        normal.Apply(true);
        return normal;
    }

    Texture2D CeilingTexture()
    {
        var tex = NewTex();
        var px = new Color[TS * TS];
        Color baseC = new Color(0.86f, 0.83f, 0.70f);
        int cell = TS / 4;
        for (int y = 0; y < TS; y++)
            for (int x = 0; x < TS; x++)
            {
                float u = (float)x / TS, v = (float)y / TS;
                bool line = x % cell < 3 || y % cell < 3;
                float n = Fbm(u, v, 16, 3, 21);
                float k = (0.94f + n * 0.035f) * (line ? 0.82f : 1f);
                px[y * TS + x] = new Color(baseC.r * k, baseC.g * k, baseC.b * k, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }
}