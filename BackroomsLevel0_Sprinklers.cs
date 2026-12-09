using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - FIRE SPRINKLERS  (water system rebuilt from scratch: real 3D, glass-like water)
//
//  A ceiling sprinkler head hangs in halls and rooms; a red manual pull station sits on the wall next to it.
//  Look at the pull station and press E: the handle drops, the glass bulb of every sprinkler in the zone bursts and
//  the water comes out the way it does in real life: a gush that settles, a thin film that bends over like an
//  umbrella and tears into ligaments and droplets, droplets flying in arcs, fine mist hanging in the air, splashes
//  and rings where it lands, a carpet that soaks through and a puddle that grows, walls that stream.
//
//  NOTHING in the water is a flat card any more. Everything is geometry that is lit and bent like water:
//    * head          chrome escutcheon, threaded body, two curved frame arms, toothed deflector (lathe + tube meshes,
//                    several thousand triangles) and a glass bulb with its red liquid
//    * pull station  red box, white T handle that swings down, printed "FIRE / PULL" label
//    * film          dense 3D grid on seven nested umbrella shells (parabolic paths). The vertex shader makes fingers
//                    and ripples as real displacement, the fragment shader tears it into holes with thick glass-like
//                    rims                                                  (Resources/BackroomsSprinklerSpray.shader)
//    * droplets      thousands of closed, high-poly balls of water (~270 to ~1200 triangles each, see 'Water Quality'),
//                    every one on its own ballistic path computed in the vertex shader: squeezed into an ellipsoid
//                    while it is fast, ringing after it leaves the deflector. The fragment shader makes each one a
//                    real lens: it refracts the room behind it (upside-down picture, dispersion), mirrors the lamps
//                    on the rim and shines the lamps through itself as inverted bright spots
//                    (Resources/BackroomsSprinklerDrop.shader, kind 0)
//    * ligaments     long threads of water torn off the film that pull themselves into round drops (kind 2)
//    * mist          soft 3D clouds: a low-poly ball is only the proxy, the shader computes the exact distance the
//                    view ray travels inside it and shades that thickness with 3D noise (kind 1)
//    * splash        small balls that hop up where the water lands (mode 1)
//    * wet floor     dense polar mesh that follows the walls: soaked carpet, a puddle with real depth and a rounded
//                    meniscus edge, ripple rings as real height + per-pixel normals, refraction of the carpet below,
//                    screen-space reflection of the room and sharp lamp glints (BackroomsSprinklerWet.shader)
//    * wet walls     beads of water (each a little half ball that bends the wall behind it), sliding drops with a
//                    wet trail, rivulets (BackroomsSprinklerWall.shader)
//    * sound         Assets/Resources/Audio/sprinkler_water.ogg, 3D, at the head
//
//  The water is lit by the four strongest lamps / window lights near each head (positions in the object's own
//  space, converted to camera-relative world space in the shaders), so it does not glow in a dark corridor and turns
//  warm under the yellow lamps. Shared optics: Resources/BackroomsSprinklerCommon.hlsl
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Fire sprinklers")]
    [Tooltip("Ceiling sprinkler heads with a pull station on the wall next to them.")]
    public bool addSprinklers = true;
    [Tooltip("Chance that a room / hall gets its two sprinklers.")]
    [Range(0f, 1f)] public float sprinklerChance = 1f;
    [Min(0)] public int sprinklerMaxCount = 80;
    [Tooltip("The two sprinklers of one room are at least (this + 1) tiles apart.")]
    [Min(1)] public int sprinklerMinSpacingTiles = 3;
    [Tooltip("How many seconds a sprinkler runs after its station is pulled. Then the spray stops by itself (the water that is already in the air still lands, the floor stays wet).")]
    [Min(3f)] public float sprinklerRunSeconds = 15f;
    [Tooltip("ON: the two sprinklers of a room hang next to a wall, right beside their pull station. OFF: they hang in the middle of the room and the station is on a wall further away.")]
    public bool sprinklerNextToWall = true;
    [Tooltip("Pull stations are placed this many tiles (walking distance) away from their sprinkler, so the sprinkler hangs in the middle of the hall and the button is on a wall further away.")]
    [Range(3, 14)] public int sprinklerStationDistance = 7;
    [Tooltip("Key used to pull the station you are looking at.")]
    public KeyCode sprinklerInteractKey = KeyCode.E;
    [Tooltip("How far (metres) the player can reach a pull station.")]
    [Range(0.8f, 4f)] public float sprinklerInteractDistance = 2.4f;
    [Tooltip("Show the 'E - pull' hint when looking at a pull station.")]
    public bool showSprinklerPrompt = true;
    [Tooltip("Volume of the water at the sprinkler head (3D).")]
    [Range(0f, 1f)] public float sprinklerVolume = 0.8f;
    [Tooltip("Looping water clip. Leave empty to use Assets/Resources/Audio/sprinkler_water.ogg.")]
    public AudioClip sprinklerWaterClip;
    [Tooltip("Seconds until the floor under a sprinkler is completely wet.")]
    [Min(2f)] public float sprinklerWetSeconds = 12f;
    [Tooltip("How far (m) the water spreads from the head before it stops.")]
    [Min(0.5f)] public float sprinklerWetRadius = 2.7f;
    [Tooltip("Seconds the standing water takes to drain away and dry up once the spray has stopped. The carpet stays damp after the puddle is gone.")]
    [Min(10f)] public float sprinklerDryingSeconds = 120f;
    public enum SprinklerQuality { High, Ultra, Cinematic }
    [Header("Water quality (every drop is a real 3D ball of mesh)")]
    [Tooltip("Triangles per drop at full detail: High ~290, Ultra ~440, Cinematic ~870. Far sprinklers always use fewer.")]
    public SprinklerQuality sprinklerQuality = SprinklerQuality.Ultra;
    [Tooltip("Glass droplets in the air per sprinkler at full detail. They are computed on the GPU; the cost is triangles, so lower this first on a slow GPU.")]
    [Range(500, 9000)] public int sprinklerDropletCount = 2600;
    [Tooltip("Long threads of water torn off the film (they pull themselves into round drops while they fly). 0 = none.")]
    [Range(0, 1500)] public int sprinklerLigamentCount = 360;
    [Tooltip("Strength of the refraction in the water: the room seen through drops, film, puddle and wall beads. 0 = no bending.")]
    [Range(0f, 2f)] public float sprinklerRefraction = 1f;
    [Tooltip("How strongly the puddle mirrors the room (screen-space reflection + lamps).")]
    [Range(0f, 2f)] public float sprinklerReflection = 1f;
    [Tooltip("Depth of the puddle in the middle (metres). It is real height, with a rounded edge.")]
    [Range(0.002f, 0.015f)] public float sprinklerPuddleDepth = 0.007f;
    [Header("Water look")]
    [Tooltip("Size of the droplets (1 = 2.6 to 6.8 mm across).")]
    [Range(0.3f, 3f)] public float sprinklerDropletSize = 1.5f;
    [Tooltip("How much a fast droplet is stretched along its flight: the ball is squeezed into an ellipsoid as long as the distance travelled in this many seconds (volume is kept).")]
    [Range(0f, 0.06f)] public float sprinklerShutter = 0.012f;
    [Tooltip("Brightness of the water in a well-lit spot. The water is lit by the lamps / windows around it, so in a dark corner it is dimmer.")]
    [Range(0f, 2f)] public float sprinklerBrightness = 1f;
    [Tooltip("How strongly the lamps glint on the water.")]
    [Range(0f, 2f)] public float sprinklerSparkle = 1f;
    [Tooltip("How strongly the water glows when a lamp is behind it (forward scattering, also lights the mist).")]
    [Range(0f, 2f)] public float sprinklerScatter = 1f;
    [Tooltip("How glassy the water is: the lamps seen through the drops (bright inverted spots, split into a small rainbow) and the bright rims of the water film.")]
    [Range(0f, 2f)] public float sprinklerGlass = 1f;
    [Tooltip("How much fine mist hangs in the air under and around a running sprinkler. 0 = none.")]
    [Range(0f, 2f)] public float sprinklerMist = 1f;
    [Tooltip("Splashes where the water lands and ripples on the puddle.")]
    public bool sprinklerSplashes = true;
    [Tooltip("Sprinklers closer than about half of this to the player (m) run at full detail; further away they thin out to save droplets. 0 = always full detail.")]
    [Min(0f)] public float sprinklerDetailDistance = 26f;

    struct SprinklerSpot { public Vector2Int tile; public Vector2Int station; public int dir; }      // tile = head (middle of the room); station = floor tile in front of the wall that carries its pull station; dir = that wall side

    sealed class SprinklerUnit
    {
        public Vector2Int tile;
        public Vector3 headPos;              // world
        public Vector3 stationPos;            // world
        public Transform head, bulb, handle;
        public GameObject water;              // everything that is switched on when the bulb bursts
        public MeshFilter sheet, drops, ligaments, mist, floorMist, splash, floor, wall;
        public MeshRenderer dropsR, ligR, mistR, floorMistR, splashR;
        public Material sheetMat, dropMat, ligMat, mistMat, floorMistMat, splashMat, floorMat, wallMat;   // own copies: light, start-up and reach differ per head
        public AudioSource audio;
        public float seed;                    // variation of the noise
        public float wet;                     // 0..1
        public float puddle;                  // 0..1 depth of the standing water (before it drains)
        public float drySeconds;              // seconds since the spray was finished (the puddle drains and dries)
        public float handleT;                 // 0..1 (handle swung down)
        public bool active;
        public float runT;                    // seconds since the head burst
        public bool finished;                 // the spray has stopped and everything in the air has landed
        public float strength;                // 0..1, the water front travelling outwards at start-up
        public float gush;                    // 1 -> 0, the gush of the first moments
        public float[] reach;                 // how far the water goes in each of the SprkReachN directions (walls stop it)
        public float lookClock;               // seconds until the lighting / detail is refreshed
        public float lightLevel = 1f;         // how much light the water catches (0..1)
        public Color tint = Color.white;      // colour of that light
        public Color ambient = new Color(0.3f, 0.3f, 0.3f, 1f);
        public Vector3[] lightPos = new Vector3[4];     // the four strongest lights near the head (world)
        public Vector3[] lightCol = new Vector3[4];     // their share of the light that reaches the water
        public float[] lightRange = new float[4];
        public float detail = 1f;             // 1 = full droplet count (close to the player), 0 = none (far away)
        public int lod = -1;
    }

    readonly List<SprinklerSpot> sprinklerSpots = new List<SprinklerSpot>();
    readonly List<SprinklerUnit> sprinklers = new List<SprinklerUnit>();
    readonly HashSet<Vector2Int> sprinklerTiles = new HashSet<Vector2Int>();
    System.Random sprinklerRng;               // own stream: the level's own random sequence stays untouched
    Mesh sprinklerHeadMesh, pullStationMesh, bulbMesh, handleMesh;
    Material sprinklerMetalMat, sprinklerBulbMat, pullRedMat, pullWhiteMat, pullLabelMat;
    Material sprayMat, dropletMat, mistMat, floorMat, wallMat;          // water templates: film, droplets / mist / splash, wet floor, wet walls
    Mesh[] dropletLods;                   // droplet field at full / half / fifth detail (shared by every head)
    int dropletLodKey = -1;
    Mesh ligamentMesh, splashMesh, headMistMesh, headMistLodMesh, floorMistMesh;
    Texture2D pullLabelTex;
    const int SprkReachN = 48;            // directions around the head: walls stop the water in each of them
    const int SprkSplashCount = 900;
    const int SprkHeadMistCount = 110;
    const int SprkFloorMistCount = 60;
    static readonly int StrengthId = Shader.PropertyToID("_Strength");
    static readonly int SprkGushId = Shader.PropertyToID("_Gush");
    static readonly int SprkWetId = Shader.PropertyToID("_Wet");
    static readonly int SprkPuddleId = Shader.PropertyToID("_Puddle");
    static readonly int TintId = Shader.PropertyToID("_Tint");
    static readonly int SprkIntensityId = Shader.PropertyToID("_Intensity");
    static readonly int SprkAmbientId = Shader.PropertyToID("_Ambient");
    static readonly int SprkTime0Id = Shader.PropertyToID("_Time0");
    static readonly int SprkSeedId = Shader.PropertyToID("_Seed");
    static readonly int SprkReachId = Shader.PropertyToID("_Reach");
    static readonly int SprkShutterId = Shader.PropertyToID("_Shutter");
    static readonly int SprkGlassId = Shader.PropertyToID("_Glass");
    static readonly int SprkRefractId = Shader.PropertyToID("_Refract");
    static readonly int SprkReflectId = Shader.PropertyToID("_Reflect");
    static readonly int[] SprkLightPosId = { Shader.PropertyToID("_LightPos0"), Shader.PropertyToID("_LightPos1"), Shader.PropertyToID("_LightPos2"), Shader.PropertyToID("_LightPos3") };
    static readonly int[] SprkLightColId = { Shader.PropertyToID("_LightCol0"), Shader.PropertyToID("_LightCol1"), Shader.PropertyToID("_LightCol2"), Shader.PropertyToID("_LightCol3") };
    readonly float[] sprkW = new float[4];
    readonly Vector3[] sprkC = new Vector3[4];
    readonly Vector3[] sprkP = new Vector3[4];
    readonly float[] sprkR = new float[4];
    SprinklerUnit promptSprinkler;
    readonly BackroomsGlitchPrompt sprinklerPrompt = new BackroomsGlitchPrompt();
    string lastSprinklerText = "";
    Camera sprinklerCam;

    // ------------------------------------------------------------------ planning
    // Called from Generate() once the map exists. Only records the tiles; nothing is built yet.
    //  * every room / hall (a connected area of floor tiles that have floor on all 8 sides) gets TWO heads in its middle:
    //    the first on the tile furthest from any wall, the second as far from the first as the room allows
    //  * every head gets its OWN pull station on a plain wall face about 'sprinklerStationDistance' tiles away, never next to it
    bool SprkEligible(int x, int z)
    {
        if (x < 0 || z < 0 || x >= width || z >= height) return false;
        if (map[x, z] != 0 || occupied[x, z] || protectedTile[x, z]) return false;
        if (IsReplacedTile(x, z) || IsOriginalHallGalleryTile(x, z)) return false;
        if (setPieceReserved != null && setPieceReserved[x, z]) return false;
        if (podTile != null && podTile[x, z]) return false;
        return true;
    }

    void PlanSprinklers()
    {
        sprinklerSpots.Clear();
        sprinklerTiles.Clear();
        if (!addSprinklers || map == null) return;

        // distance (tiles, 8 neighbours) from every tile to the nearest wall
        var dist = new int[width, height];
        var queue = new Queue<Vector2Int>();
        for (int x = 0; x < width; x++)
            for (int z = 0; z < height; z++)
            {
                bool border = x == 0 || z == 0 || x == width - 1 || z == height - 1;
                if (map[x, z] != 0 || border) { dist[x, z] = 0; queue.Enqueue(new Vector2Int(x, z)); }
                else dist[x, z] = -1;
            }
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nx = c.x + dx, nz = c.y + dz;
                    if (nx < 0 || nz < 0 || nx >= width || nz >= height || dist[nx, nz] >= 0) continue;
                    dist[nx, nz] = dist[c.x, c.y] + 1;
                    queue.Enqueue(new Vector2Int(nx, nz));
                }
        }

        // rooms / halls: connected areas of interior tiles
        var seen = new bool[width, height];
        var stations = new List<Vector2Int>();
        int minSep = Mathf.Max(3, sprinklerMinSpacingTiles + 1);
        for (int x0 = 2; x0 < width - 2; x0++)
            for (int z0 = 2; z0 < height - 2; z0++)
            {
                if (seen[x0, z0] || dist[x0, z0] < 2 || !SprkEligible(x0, z0)) continue;
                var comp = new List<Vector2Int>();
                var stack = new Stack<Vector2Int>();
                stack.Push(new Vector2Int(x0, z0));
                seen[x0, z0] = true;
                while (stack.Count > 0)
                {
                    var c = stack.Pop();
                    comp.Add(c);
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = c.x + Dirs[d].x, nz = c.y + Dirs[d].y;
                        if (nx < 0 || nz < 0 || nx >= width || nz >= height || seen[nx, nz]) continue;
                        if (dist[nx, nz] < 2 || !SprkEligible(nx, nz)) continue;
                        seen[nx, nz] = true;
                        stack.Push(new Vector2Int(nx, nz));
                    }
                }
                if (sprinklerRng.NextDouble() >= sprinklerChance) continue;

                Vector2 centroid = Vector2.zero;
                foreach (var c in comp) centroid += new Vector2(c.x, c.y);
                centroid /= comp.Count;

                if (sprinklerNextToWall)
                {
                    // wall-side tiles of this room: next to a room tile, one tile from a wall, with a plain wall face
                    var ring = new List<Vector2Int>();
                    var ringDir = new List<int>();
                    var ringSeen = new HashSet<Vector2Int>();
                    foreach (var c in comp)
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                var r = new Vector2Int(c.x + dx, c.y + dz);
                                if (r.x < 1 || r.y < 1 || r.x >= width - 1 || r.y >= height - 1 || ringSeen.Contains(r)) continue;
                                ringSeen.Add(r);
                                if (dist[r.x, r.y] != 1 || !SprkEligible(r.x, r.y)) continue;
                                int rd = -1;
                                for (int d = 0; d < 4 && rd < 0; d++)
                                {
                                    int wx = r.x + Dirs[d].x, wz = r.y + Dirs[d].y;
                                    if (IsWall(wx, wz) && !protectedTile[wx, wz] && !openEdges.Contains(EdgeKey(r.x, r.y, d))) rd = d;
                                }
                                if (rd < 0) continue;
                                ring.Add(r); ringDir.Add(rd);
                            }
                    if (ring.Count == 0) continue;
                    int i1 = sprinklerRng.Next(ring.Count);
                    int i2 = -1; int bestD = -1;
                    for (int i = 0; i < ring.Count; i++)
                    {
                        int dd = Mathf.Max(Mathf.Abs(ring[i].x - ring[i1].x), Mathf.Abs(ring[i].y - ring[i1].y));
                        if (dd >= minSep && dd > bestD) { bestD = dd; i2 = i; }
                    }
                    var picks = new List<int> { i1 };
                    if (i2 >= 0) picks.Add(i2);
                    foreach (int k in picks)
                    {
                        if (sprinklerSpots.Count >= sprinklerMaxCount) return;
                        sprinklerSpots.Add(new SprinklerSpot { tile = ring[k], station = ring[k], dir = ringDir[k] });
                        sprinklerTiles.Add(ring[k]);
                        stations.Add(ring[k]);
                    }
                    continue;
                }

                // head 1: furthest from every wall, then closest to the middle of the room
                int best = -1; float bestScore = float.MinValue;
                for (int pass = 0; pass < 2 && best < 0; pass++)
                    for (int i = 0; i < comp.Count; i++)
                    {
                        var c = comp[i];
                        bool lamp = Open8(c.x, c.y) && c.x % lampSpacing == 0 && c.y % lampSpacing == 0;
                        if (pass == 0 && lamp) continue;                       // not under a ceiling lamp (second pass: if there is nothing else)
                        float sc = dist[c.x, c.y] * 100f - (new Vector2(c.x, c.y) - centroid).sqrMagnitude;
                        if (sc > bestScore) { bestScore = sc; best = i; }
                    }
                if (best < 0) continue;
                var h1 = comp[best];

                // head 2: at least minSep tiles from head 1, as central as possible and as far from head 1 as possible
                int best2 = -1; float bestScore2 = float.MinValue;
                for (int i = 0; i < comp.Count; i++)
                {
                    var c = comp[i];
                    int cheb = Mathf.Max(Mathf.Abs(c.x - h1.x), Mathf.Abs(c.y - h1.y));
                    if (cheb < minSep) continue;
                    if (Open8(c.x, c.y) && c.x % lampSpacing == 0 && c.y % lampSpacing == 0) continue;
                    float sc = dist[c.x, c.y] * 6f + cheb;
                    if (sc > bestScore2) { bestScore2 = sc; best2 = i; }
                }

                var heads = new List<Vector2Int> { h1 };
                if (best2 >= 0) heads.Add(comp[best2]);
                foreach (var h in heads)
                {
                    if (sprinklerSpots.Count >= sprinklerMaxCount) return;
                    if (!FindStation(h, stations, out Vector2Int st, out int dir)) continue;
                    stations.Add(st);
                    sprinklerSpots.Add(new SprinklerSpot { tile = h, station = st, dir = dir });
                    sprinklerTiles.Add(h);
                }
            }
    }

    // Walks over the floor from the head and picks a wall-side tile with a plain wall face about 'sprinklerStationDistance' away.
    bool FindStation(Vector2Int head, List<Vector2Int> used, out Vector2Int station, out int dir)
    {
        station = head; dir = -1;
        const int maxSteps = 18;
        var steps = new Dictionary<Vector2Int, int>();
        var q = new Queue<Vector2Int>();
        steps[head] = 0; q.Enqueue(head);
        float bestScore = float.MaxValue;
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            int st = steps[c];
            if (st >= 3 && SprkEligible(c.x, c.y))
            {
                bool far = true;
                foreach (var u in used) if (Mathf.Max(Mathf.Abs(u.x - c.x), Mathf.Abs(u.y - c.y)) < 3) { far = false; break; }
                if (far)
                    for (int d = 0; d < 4; d++)
                    {
                        int wx = c.x + Dirs[d].x, wz = c.y + Dirs[d].y;
                        if (wx < 0 || wz < 0 || wx >= width || wz >= height || !IsWall(wx, wz)) continue;
                        if (protectedTile[wx, wz] || openEdges.Contains(EdgeKey(c.x, c.y, d))) continue;
                        float score = Mathf.Abs(st - sprinklerStationDistance) + (st < 4 ? 3f : 0f) + (float)sprinklerRng.NextDouble() * 0.9f;
                        if (score < bestScore) { bestScore = score; station = c; dir = d; }
                    }
            }
            if (st >= maxSteps) continue;
            for (int d = 0; d < 4; d++)
            {
                var n = new Vector2Int(c.x + Dirs[d].x, c.y + Dirs[d].y);
                if (n.x < 0 || n.y < 0 || n.x >= width || n.y >= height || map[n.x, n.y] != 0 || steps.ContainsKey(n)) continue;
                steps[n] = st + 1;
                q.Enqueue(n);
            }
        }
        return dir >= 0;
    }

    // A wall face cannot carry the pull station when it has a window, a doorway or a painted mark on it.
    bool FaceIsTaken(Vector2Int tile, int d)
    {
        int key = EdgeKey(tile.x, tile.y, d);
        return openEdges.Contains(key) || windowEdges.Contains(key) || markedEdges.Contains(key);
    }

    // ------------------------------------------------------------------ build
    // Called from Generate() after the chunks exist.
    void SetupSprinklers()
    {
        sprinklers.Clear();
        promptSprinkler = null;
        if (!addSprinklers || sprinklerSpots.Count == 0) return;

        BuildSprinklerMeshes();
        BuildSprinklerMaterials();
        if (sprinklerHeadMesh == null) return;

        AudioClip clip = sprinklerWaterClip != null ? sprinklerWaterClip : Resources.Load<AudioClip>("Audio/sprinkler_water");
        if (clip == null)
            Debug.LogWarning("Sprinklers: no water clip. Assign 'Sprinkler Water Clip' or put a clip at Assets/Resources/Audio/sprinkler_water.");

        var root = new GameObject("Sprinklers");
        root.transform.SetParent(transform, false);

        for (int i = 0; i < sprinklerSpots.Count; i++)
        {
            var s = sprinklerSpots[i];
            // the wall face must be plain: no window, no painted arrow / note (those are only known after BuildChunks)
            int dir = s.dir;
            if (FaceIsTaken(s.station, dir))
            {
                dir = -1;
                for (int d = 0; d < 4; d++)
                {
                    if (FaceIsTaken(s.station, d) || !IsWall(s.station.x + Dirs[d].x, s.station.y + Dirs[d].y)) continue;
                    dir = d;
                    break;
                }
                if (dir < 0) continue;      // no plain wall face for the pull station: no sprinkler here
            }

            Vector3 c = TileCenter(s.tile.x, s.tile.y);                       // the head hangs in the middle of the room
            Vector3 sc = TileCenter(s.station.x, s.station.y);                // its pull station is on a wall elsewhere
            Vector3 wallDir = new Vector3(Dirs[dir].x, 0f, Dirs[dir].y);
            var u = new SprinklerUnit { tile = s.tile, seed = (float)sprinklerRng.NextDouble() * 100f };

            // ---- head on the ceiling
            var head = new GameObject("Sprinkler_Head");
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = c + Vector3.up * wallHeight;
            head.AddComponent<MeshFilter>().sharedMesh = sprinklerHeadMesh;
            var hr = head.AddComponent<MeshRenderer>();
            hr.sharedMaterial = sprinklerMetalMat;
            u.head = head.transform;

            var bulb = new GameObject("Sprinkler_Bulb");
            bulb.transform.SetParent(head.transform, false);
            bulb.transform.localPosition = new Vector3(0f, -0.0625f, 0f);
            bulb.AddComponent<MeshFilter>().sharedMesh = bulbMesh;
            var br = bulb.AddComponent<MeshRenderer>();
            br.sharedMaterial = sprinklerBulbMat;
            br.shadowCastingMode = ShadowCastingMode.Off;
            u.bulb = bulb.transform;

            // ---- water: film, droplets and mist hang from the head; splashes, haze and the wet patch sit on the floor.
            //      All of it is switched on when the station is pulled.
            if (sprayMat != null && dropletMat != null && floorMat != null)
            {
                var water = new GameObject("Sprinkler_Water");
                water.transform.SetParent(root.transform, false);
                water.transform.localPosition = c + Vector3.up * wallHeight;
                u.water = water;

                float drop = Mathf.Max(0.6f, wallHeight - 0.11f);        // deflector to floor
                float lifeMax = 0.98f * Mathf.Sqrt(2f * drop / 9.81f);   // longest flight: the water leaves almost horizontally
                float land = Mathf.Max(0.6f, sprinklerWetRadius);
                float size = Mathf.Max(0.2f, sprinklerDropletSize);

                // film under the deflector
                u.sheetMat = Own(new Material(sprayMat));
                u.sheetMat.SetFloat(SprkSeedId, u.seed);
                u.sheet = NewWaterObject("Sprinkler_Film", water.transform, new Vector3(0f, -0.09f, 0f), u.sheetMat, null);

                // droplets: closed high-poly balls; the shader moves, stretches and lights every one of them
                if (dropletLods != null && dropletLods.Length > 0 && dropletLods[0] != null)
                {
                    u.dropMat = Own(new Material(dropletMat));
                    SetWaterKind(u.dropMat, 0f, 0f);
                    u.dropMat.SetFloat("_Cull", 2f);
                    u.dropMat.SetFloat("_Stretch", 1.5f);
                    u.dropMat.SetVector("_Life", new Vector4(0.60f * lifeMax, lifeMax, 0f, 0f));
                    u.dropMat.SetVector("_Land", new Vector4(0.25f, land, 0f, 0f));
                    u.dropMat.SetFloat("_Drop", drop);
                    u.dropMat.SetVector("_Size", new Vector4(0.0013f * size, 0.0034f * size, 0f, 0f));
                    u.dropMat.SetFloat(SprkSeedId, u.seed);
                    u.drops = NewWaterObject("Sprinkler_Droplets", water.transform, new Vector3(0f, -0.09f, 0f), u.dropMat, dropletLods[0]);
                    u.dropsR = u.drops.GetComponent<MeshRenderer>();
                }

                // ligaments: threads torn off the film
                if (ligamentMesh != null)
                {
                    u.ligMat = Own(new Material(dropletMat));
                    SetWaterKind(u.ligMat, 2f, 0f);
                    u.ligMat.SetFloat("_Cull", 2f);
                    u.ligMat.SetFloat("_Stretch", 11f);
                    u.ligMat.SetVector("_Life", new Vector4(0.16f, 0.34f, 0f, 0f));
                    u.ligMat.SetVector("_Land", new Vector4(0.15f, Mathf.Min(1.7f, land), 0f, 0f));
                    u.ligMat.SetFloat("_Drop", drop);
                    u.ligMat.SetVector("_Size", new Vector4(0.0009f * size, 0.0017f * size, 0f, 0f));
                    u.ligMat.SetFloat(SprkSeedId, u.seed + 13f);
                    u.ligaments = NewWaterObject("Sprinkler_Ligaments", water.transform, new Vector3(0f, -0.09f, 0f), u.ligMat, ligamentMesh);
                    u.ligR = u.ligaments.GetComponent<MeshRenderer>();
                }

                // mist under the head
                if (mistMat != null && headMistMesh != null)
                {
                    u.mistMat = Own(new Material(mistMat));
                    SetWaterKind(u.mistMat, 1f, 0f);
                    u.mistMat.SetFloat("_Cull", 1f);
                    u.mistMat.SetVector("_Life", new Vector4(1.6f, 3.0f, 0f, 0f));
                    u.mistMat.SetVector("_Land", new Vector4(0.15f, Mathf.Min(2.2f, land), 0f, 0f));
                    u.mistMat.SetFloat("_Drop", drop);
                    u.mistMat.SetVector("_Size", new Vector4(0.45f, 1.0f, 0f, 0f));
                    u.mistMat.SetFloat(SprkSeedId, u.seed);
                    u.mist = NewWaterObject("Sprinkler_Mist", water.transform, new Vector3(0f, -0.12f, 0f), u.mistMat, headMistMesh);
                    u.mistR = u.mist.GetComponent<MeshRenderer>();
                }

                // splashes where the water lands
                if (splashMesh != null)
                {
                    u.splashMat = Own(new Material(dropletMat));
                    SetWaterKind(u.splashMat, 0f, 1f);
                    u.splashMat.SetVector("_Life", new Vector4(0.16f, 0.42f, 0f, 0f));
                    u.splashMat.SetVector("_Land", new Vector4(0.04f, 0.5f, 0f, 0f));
                    u.splashMat.SetVector("_Size", new Vector4(0.0010f * size, 0.0026f * size, 0f, 0f));
                    u.splashMat.SetFloat("_Cull", 2f);
                    u.splashMat.SetFloat("_Stretch", 1.3f);
                    u.splashMat.SetFloat(SprkSeedId, u.seed + 31f);
                    u.splash = NewWaterObject("Sprinkler_Splash", water.transform, new Vector3(0f, -wallHeight + 0.02f, 0f), u.splashMat, splashMesh);
                    u.splashR = u.splash.GetComponent<MeshRenderer>();
                }

                // haze over the wet floor
                if (mistMat != null && floorMistMesh != null)
                {
                    u.floorMistMat = Own(new Material(mistMat));
                    SetWaterKind(u.floorMistMat, 1f, 1f);
                    u.floorMistMat.SetFloat("_Cull", 1f);
                    u.floorMistMat.SetVector("_Life", new Vector4(2.2f, 3.8f, 0f, 0f));
                    u.floorMistMat.SetVector("_Land", new Vector4(0.0f, Mathf.Min(1.9f, land * 0.7f), 0f, 0f));
                    u.floorMistMat.SetFloat("_Rise", 0.7f);
                    u.floorMistMat.SetVector("_Size", new Vector4(0.5f, 1.1f, 0f, 0f));
                    u.floorMistMat.SetFloat(SprkSeedId, u.seed + 57f);
                    u.floorMist = NewWaterObject("Sprinkler_FloorMist", water.transform, new Vector3(0f, -wallHeight + 0.05f, 0f), u.floorMistMat, floorMistMesh);
                    u.floorMistR = u.floorMist.GetComponent<MeshRenderer>();
                }

                // wet carpet + puddle (the outline is built when the head bursts: it follows the walls)
                u.floorMat = Own(new Material(floorMat));
                u.floorMat.SetFloat(SprkSeedId, u.seed);
                u.floorMat.SetFloat("_Depth", sprinklerPuddleDepth);
                u.floor = NewWaterObject("Sprinkler_WetFloor", water.transform, new Vector3(0f, -wallHeight + 0.012f, 0f), u.floorMat, null);

                // walls the spray reaches get wet too (the faces are collected when the head bursts)
                if (wallMat != null)
                {
                    u.wallMat = Own(new Material(wallMat));
                    u.wallMat.SetFloat(SprkSeedId, u.seed);
                    u.wallMat.SetFloat("_Drop", drop);
                    u.wallMat.SetFloat("_WallH", wallHeight);
                    u.wallMat.SetFloat("_Radius", land);
                    u.wall = NewWaterObject("Sprinkler_WetWall", water.transform, Vector3.zero, u.wallMat, null);
                }

                water.SetActive(false);
            }
            else if (sprayMat == null || dropletMat == null || floorMat == null)
                Debug.LogWarning("Sprinklers: a water shader is missing or not supported - the heads will stay dry.");

            var audioGo = new GameObject("Sprinkler_Sound");
            audioGo.transform.SetParent(head.transform, false);
            audioGo.transform.localPosition = new Vector3(0f, -0.4f, 0f);
            u.audio = audioGo.AddComponent<AudioSource>();
            u.audio.clip = clip;
            u.audio.loop = true;
            u.audio.playOnAwake = false;
            u.audio.spatialBlend = 1f;
            u.audio.rolloffMode = AudioRolloffMode.Logarithmic;
            u.audio.minDistance = 2f;
            u.audio.maxDistance = 24f;
            u.audio.dopplerLevel = 0f;
            u.audio.pitch = 0.96f + (float)sprinklerRng.NextDouble() * 0.08f;   // heads do not sound exactly alike
            u.audio.volume = 0f;

            // ---- pull station on the wall
            Vector3 face = sc + wallDir * (tileSize * 0.5f);
            var st = new GameObject("Sprinkler_PullStation");
            st.transform.SetParent(root.transform, false);
            st.transform.localPosition = face - wallDir * 0.02f + Vector3.up * 1.35f;
            st.transform.localRotation = Quaternion.LookRotation(-wallDir, Vector3.up);
            st.AddComponent<MeshFilter>().sharedMesh = pullStationMesh;
            var str = st.AddComponent<MeshRenderer>();
            str.sharedMaterials = new[] { pullRedMat, pullWhiteMat, pullLabelMat };
            var bc = st.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0f, 0.03f);
            bc.size = new Vector3(0.16f, 0.22f, 0.09f);

            var handle = new GameObject("Sprinkler_Handle");
            handle.transform.SetParent(st.transform, false);
            handle.transform.localPosition = new Vector3(0f, 0.012f, 0.03f);
            handle.AddComponent<MeshFilter>().sharedMesh = handleMesh;
            handle.AddComponent<MeshRenderer>().sharedMaterial = pullWhiteMat;
            u.handle = handle.transform;

            var pull = st.AddComponent<BackroomsSprinklerPull>();
            pull.level = this;
            pull.index = sprinklers.Count;

            u.headPos = head.transform.position;
            u.stationPos = st.transform.position;
            sprinklers.Add(u);
        }
    }

    // One object of the water: a mesh (or none: the outline is built when the head bursts) and its own material.
    static MeshFilter NewWaterObject(string name, Transform parent, Vector3 localPos, Material mat, Mesh mesh)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var mf = go.AddComponent<MeshFilter>();
        if (mesh != null) mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mf;
    }

    static void SetWaterKind(Material m, float kind, float mode)
    {
        m.SetFloat("_Kind", kind);
        m.SetFloat("_Mode", mode);
    }

    // ------------------------------------------------------------------ runtime
    void UpdateSprinklers()
    {
        if (!Application.isPlaying || sprinklers.Count == 0) return;
        if (BackroomsPauseMenu.IsGamePaused || Time.timeScale == 0f) return;

        // ---- interaction: the pull station under the crosshair
        promptSprinkler = null;
        if (sprinklerCam == null && player != null) sprinklerCam = player.GetComponentInChildren<Camera>();
        if (sprinklerCam == null) sprinklerCam = Camera.main;
        if (sprinklerCam != null &&
            Physics.Raycast(sprinklerCam.transform.position, sprinklerCam.transform.forward, out RaycastHit hit,
                            sprinklerInteractDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            var pull = hit.collider.GetComponentInParent<BackroomsSprinklerPull>();
            if (pull != null && pull.level == this && pull.index >= 0 && pull.index < sprinklers.Count && !sprinklers[pull.index].active)
                promptSprinkler = sprinklers[pull.index];
        }
        if (promptSprinkler != null && Input.GetKeyDown(sprinklerInteractKey)) PullSprinkler(promptSprinkler);

        // ---- animation
        float dt = Time.deltaTime;
        for (int i = 0; i < sprinklers.Count; i++)
        {
            var u = sprinklers[i];
            if (u.handle != null && u.handleT > 0f && u.handleT < 1f)
            {
                u.handleT = Mathf.MoveTowards(u.handleT, 1f, dt * 5f);
                u.handle.localRotation = Quaternion.Euler(-42f * u.handleT, 0f, 0f);
            }
            if (!u.active) continue;
            if (u.finished) { DryWetFloor(u, dt); continue; }
            u.runT += dt;
            float run = Mathf.Max(3f, sprinklerRunSeconds);
            float after = u.runT - run;                                    // seconds since the water was shut off

            u.strength = Mathf.MoveTowards(u.strength, 1f, dt / 0.55f);    // the water front travels outwards
            u.gush = Mathf.MoveTowards(u.gush, 0f, dt * 0.6f);             // the first moments are a gush that settles
            if (after < 1.5f) u.wet = Mathf.MoveTowards(u.wet, 1f, dt / Mathf.Max(2f, sprinklerWetSeconds));   // the floor keeps what it has soaked up

            if (u.sheetMat != null)
            {
                u.sheetMat.SetFloat(StrengthId, u.strength);
                u.sheetMat.SetFloat(SprkGushId, u.gush);
            }
            if (u.dropMat != null) u.dropMat.SetFloat(SprkGushId, u.gush);
            if (u.ligMat != null) u.ligMat.SetFloat(SprkGushId, u.gush);
            if (u.floorMat != null)
            {
                float w = 1f - u.wet;
                u.floorMat.SetFloat(SprkWetId, 1f - w * w);                     // the patch spreads quickly, then slows down
                u.puddle = Mathf.Clamp01((u.wet - 0.3f) / 0.5f);
                u.floorMat.SetFloat(SprkPuddleId, u.puddle);
            }
            if (u.wallMat != null)
            {
                u.wallMat.SetFloat(SprkWetId, Mathf.Clamp01(u.wet * 2.5f));    // the walls soak through long before the floor is full
                if (after > 0f) u.wallMat.SetFloat("_Drip", Mathf.Lerp(1f, 0.15f, Mathf.Clamp01((after - 1.5f) / 8f)));   // the running water thins out
            }
            if (after > 0f && u.floorMat != null)
                u.floorMat.SetFloat("_Ripple", Mathf.Clamp01(1f - (after - 0.8f) / 3f));   // the puddle calms down

            u.lookClock -= dt;
            if (u.lookClock <= 0f)
            {
                u.lookClock = 0.45f + (i % 4) * 0.05f;
                RefreshSprinklerLook(u);
            }
            if (u.audio != null && u.audio.clip != null)
            {
                float target = sprinklerVolume * (u.audio.isPlaying ? 1f : 0f) * (after > 0f ? Mathf.Clamp01(1f - after / 2.5f) : 1f);
                u.audio.volume = Mathf.MoveTowards(u.audio.volume, target, dt * 2.5f);
                if (after > 2.6f && u.audio.isPlaying) u.audio.Stop();
            }

            // everything in the air is gone: switch the air renderers off, the wet floor and walls stay
            if (after > 6f)
            {
                u.finished = true;
                if (u.dropsR != null) u.dropsR.enabled = false;
                if (u.ligR != null) u.ligR.enabled = false;
                if (u.mistR != null) u.mistR.enabled = false;
                if (u.floorMistR != null) u.floorMistR.enabled = false;
                if (u.splashR != null) u.splashR.enabled = false;
                if (u.sheet != null) { var sr = u.sheet.GetComponent<MeshRenderer>(); if (sr != null) sr.enabled = false; }
                if (u.floorMat != null) u.floorMat.SetFloat("_Ripple", 0f);
                if (u.wallMat != null) u.wallMat.SetFloat("_Drip", 0.15f);
            }
        }
    }

    /// <summary>Once the spray is over the puddle drains into the floor and the carpet dries slowly, not all at once.</summary>
    void DryWetFloor(SprinklerUnit u, float dt)
    {
        if (u.floorMat == null) return;
        u.drySeconds += dt;
        float d = Mathf.Clamp01(u.drySeconds / Mathf.Max(10f, sprinklerDryingSeconds));
        float w = 1f - u.wet;
        u.floorMat.SetFloat(SprkPuddleId, u.puddle * (1f - Mathf.SmoothStep(0f, 1f, d)));   // the standing water drains first
        u.floorMat.SetFloat(SprkWetId, (1f - w * w) * (1f - 0.75f * d));                     // the carpet stays damp far longer
        if (u.wallMat != null)
            u.wallMat.SetFloat(SprkWetId, Mathf.Clamp01(u.wet * 2.5f) * (1f - Mathf.SmoothStep(0f, 1f, d)));   // the walls run dry, the wet streaks go first
    }

    /// <summary>Pulls a station: the handle drops and every sprinkler of the zone bursts.</summary>
    void PullSprinkler(SprinklerUnit station)
    {
        if (station == null || station.active) return;
        station.handleT = 0.001f;
        ActivateSprinkler(station);          // only the sprinkler that belongs to this station goes off
    }

    void ActivateSprinkler(SprinklerUnit u)
    {
        u.active = true;
        u.runT = 0f;
        u.finished = false;
        u.wet = 0f;
        u.puddle = 0f;
        u.drySeconds = 0f;
        u.strength = 0f;
        u.gush = 1f;
        u.lod = -1;
        u.reach = BuildWetReach(u);                                   // how far the water goes in every direction (walls stop it)
        if (u.bulb != null) u.bulb.gameObject.SetActive(false);      // the glass bulb bursts

        if (u.water != null)
        {
            float t0 = Time.time;                                     // the shaders run their own clock from here
            if (u.sheet != null) u.sheet.sharedMesh = Own(BuildSpraySheet(u));
            if (u.floor != null) u.floor.sharedMesh = Own(BuildWetFloorMesh(u));
            if (u.wall != null) u.wall.sharedMesh = Own(BuildWetWallMesh(u));

            SetWaterStart(u.sheetMat, t0, null);
            SetWaterStart(u.dropMat, t0, u.reach);
            SetWaterStart(u.ligMat, t0, u.reach);
            SetWaterStart(u.mistMat, t0, u.reach);
            SetWaterStart(u.floorMistMat, t0, u.reach);
            SetWaterStart(u.splashMat, t0, u.reach);
            SetWaterStart(u.floorMat, t0, null);
            SetWaterStart(u.wallMat, t0, null);
            if (u.wallMat != null) u.wallMat.SetFloat(SprkWetId, 0f);
            if (u.splashMat != null)
            {
                float avg = 0f;
                for (int i = 0; i < u.reach.Length; i++) avg += u.reach[i];
                u.splashMat.SetFloat("_Spread", Mathf.Max(0.3f, avg / u.reach.Length * 0.85f));   // the splashes sit where the water lands
            }
            if (u.sheetMat != null) u.sheetMat.SetFloat(StrengthId, 0f);
            if (u.floorMat != null) { u.floorMat.SetFloat(SprkWetId, 0f); u.floorMat.SetFloat(SprkPuddleId, 0f); }

            float run = Mathf.Max(3f, sprinklerRunSeconds);
            SetStop(u.sheetMat, run);
            SetStop(u.dropMat, run);
            SetStop(u.ligMat, run);
            SetStop(u.mistMat, run);
            SetStop(u.floorMistMat, run + 0.4f);
            SetStop(u.splashMat, run + 0.6f);     // the last water still has to land before it can splash
            if (u.floorMat != null) u.floorMat.SetFloat("_Ripple", 1f);
            if (u.wallMat != null) u.wallMat.SetFloat("_Drip", 1f);

            u.water.SetActive(true);
            RefreshSprinklerLook(u);      // light of the lamps around the head, droplet detail from the distance
            u.lookClock = 0.45f;
        }

        if (u.audio != null && u.audio.clip != null)
        {
            u.audio.time = Random.Range(0f, Mathf.Max(0f, u.audio.clip.length - 0.1f));
            u.audio.volume = 0f;
            u.audio.Play();
        }
    }

    // The shaders stop launching new water (film, droplets, mist) after this many seconds; what is already in the air lands.
    static void SetStop(Material m, float seconds)
    {
        if (m != null && m.HasProperty("_Stop")) m.SetFloat("_Stop", seconds);
    }

    static void SetWaterStart(Material m, float t0, float[] reach)
    {
        if (m == null) return;
        m.SetFloat(SprkTime0Id, t0);
        if (reach != null) m.SetFloatArray(SprkReachId, reach);      // the shaders stop the water at the walls
    }

    // The water catches the light around it: how bright it is and what colour it has comes from the lamps and the
    // window lights near the head (so it does not glow in a dark corridor and looks warm under the yellow lamps).
    // The four strongest of them are handed to the shaders as real lights, so the droplets glint and the water
    // glows when a lamp is behind it. Far away from the player the droplet field thins out.
    void RefreshSprinklerLook(SprinklerUnit u)
    {
        Vector3 p = u.headPos + Vector3.down * 1.1f;      // the middle of the spray
        for (int k = 0; k < 4; k++) { sprkW[k] = 0f; sprkC[k] = Vector3.zero; sprkP[k] = p + Vector3.up; sprkR[k] = 1f; }
        float sum = 0f;
        Vector3 colSum = Vector3.zero;
        for (int i = 0; i < lights.Count; i++) GatherSprinklerLight(lights[i], p, 0.55f, ref sum, ref colSum, true);
        if (wlLights != null)
            for (int i = 0; i < wlLights.Length; i++) GatherSprinklerLight(wlLights[i], p, 1f, ref sum, ref colSum, false);

        u.lightLevel = Mathf.Lerp(0.03f, 1f, 1f - Mathf.Exp(-sum * 1.3f));      // no light around the head = no glow
        Color coolWhite = new Color(0.90f, 0.94f, 1f);
        if (sum > 0.001f)
        {
            Vector3 avg = colSum / sum;
            float mx = Mathf.Max(0.001f, Mathf.Max(avg.x, Mathf.Max(avg.y, avg.z)));
            Color lc = new Color(avg.x / mx, avg.y / mx, avg.z / mx);
            u.tint = Color.Lerp(coolWhite, lc, 0.55f * Mathf.Clamp01(sum));
        }
        else u.tint = coolWhite;

        float w4 = sprkW[0] + sprkW[1] + sprkW[2] + sprkW[3];
        for (int k = 0; k < 4; k++)
        {
            float f = w4 > 1e-5f ? sprkW[k] / w4 : 0f;
            u.lightCol[k] = sprkC[k] * (f * u.lightLevel);
            u.lightPos[k] = sprkP[k];
            u.lightRange[k] = sprkR[k];
        }
        float amb = u.lightLevel * 0.32f;
        u.ambient = new Color(u.tint.r * amb, u.tint.g * amb, u.tint.b * amb, 1f);

        // distance to the player: far sprinklers only need a thin spray
        Vector3 camPos = u.headPos;
        if (sprinklerCam != null) camPos = sprinklerCam.transform.position;
        else if (player != null) camPos = player.position;
        float far = sprinklerDetailDistance;
        u.detail = far <= 0f ? 1f : Mathf.Clamp01(Mathf.InverseLerp(far * 1.6f, far * 0.45f, Vector3.Distance(camPos, u.headPos)));

        int lod = u.detail > 0.66f ? 0 : (u.detail > 0.30f ? 1 : 2);
        if (lod != u.lod && dropletLods != null && lod < dropletLods.Length)
        {
            u.lod = lod;
            if (u.drops != null) u.drops.sharedMesh = dropletLods[lod];
            if (u.mist != null && headMistLodMesh != null) u.mist.sharedMesh = lod == 0 ? headMistMesh : headMistLodMesh;
        }
        bool near = u.detail > 0.02f;
        bool mist = sprinklerMist > 0f && u.detail > 0.08f;
        if (u.dropsR != null) u.dropsR.enabled = near;
        if (u.ligR != null) u.ligR.enabled = near;
        if (u.splashR != null) u.splashR.enabled = near && sprinklerSplashes;
        if (u.mistR != null) u.mistR.enabled = mist;
        if (u.floorMistR != null) u.floorMistR.enabled = mist;

        float b = sprinklerBrightness;
        PushWaterLights(u.sheetMat, u.sheet, u, b, 1f);
        PushWaterLights(u.dropMat, u.drops, u, b, 1f);
        PushWaterLights(u.ligMat, u.ligaments, u, b, 1f);
        PushWaterLights(u.splashMat, u.splash, u, b, sprinklerSplashes ? 1f : 0f);
        PushWaterLights(u.mistMat, u.mist, u, b * 0.35f * sprinklerMist, 1f);
        PushWaterLights(u.floorMistMat, u.floorMist, u, b * 0.30f * sprinklerMist, 1f);
        PushWaterLights(u.floorMat, u.floor, u, b, 1f);
        PushWaterLights(u.wallMat, u.wall, u, b, 1f);
    }

    // Hands the tint, the brightness and the four lights (in the object's own space) to one water material.
    void PushWaterLights(Material m, MeshFilter f, SprinklerUnit u, float intensity, float alpha)
    {
        if (m == null || f == null) return;
        m.SetColor(TintId, u.tint);
        m.SetFloat(SprkIntensityId, intensity);
        if (m.HasProperty("_Alpha")) m.SetFloat("_Alpha", alpha);
        if (m.HasProperty("_Sparkle")) m.SetFloat("_Sparkle", sprinklerSparkle);
        if (m.HasProperty("_Scatter")) m.SetFloat("_Scatter", sprinklerScatter);
        if (m.HasProperty("_Shutter")) m.SetFloat("_Shutter", sprinklerShutter);
        if (m.HasProperty(SprkGlassId)) m.SetFloat(SprkGlassId, sprinklerGlass);
        if (m.HasProperty(SprkRefractId)) m.SetFloat(SprkRefractId, sprinklerRefraction);
        if (m.HasProperty(SprkReflectId)) m.SetFloat(SprkReflectId, sprinklerReflection);
        for (int k = 0; k < 4; k++)
        {
            Vector3 lp = f.transform.InverseTransformPoint(u.lightPos[k]);
            m.SetVector(SprkLightPosId[k], new Vector4(lp.x, lp.y, lp.z, Mathf.Max(0.1f, u.lightRange[k])));
            Vector3 c = u.lightCol[k];
            m.SetVector(SprkLightColId[k], new Vector4(c.x, c.y, c.z, 1f));
        }
        m.SetColor(SprkAmbientId, u.ambient);
    }

    // Every lamp that reaches the spray adds to its brightness; the four strongest are kept as real lights.
    void GatherSprinklerLight(Light l, Vector3 p, float weight, ref float sum, ref Vector3 colSum, bool occlude)
    {
        if (l == null || !l.enabled || !l.gameObject.activeInHierarchy) return;
        float range = Mathf.Max(0.1f, l.range);
        float d2 = (l.transform.position - p).sqrMagnitude;
        if (d2 >= range * range) return;
        float f = 1f - Mathf.Sqrt(d2) / range;
        float w = f * f * weight;
        if (w <= 0f) return;
        if (occlude)
        {
            // a lamp behind a wall does not light the water
            Vector3 to = l.transform.position - p;
            float len = to.magnitude;
            if (len > 0.5f && Physics.Linecast(p, p + to * ((len - 0.3f) / len), ~0, QueryTriggerInteraction.Ignore)) w *= 0.08f;
        }
        float mx = Mathf.Max(l.color.r, Mathf.Max(l.color.g, l.color.b));
        if (mx <= 0f) return;
        Vector3 tint = new Vector3(l.color.r, l.color.g, l.color.b) / mx;
        sum += w;
        colSum += tint * w;
        for (int k = 0; k < 4; k++)
        {
            if (w <= sprkW[k]) continue;
            for (int j = 3; j > k; j--)
            {
                sprkW[j] = sprkW[j - 1];
                sprkC[j] = sprkC[j - 1];
                sprkP[j] = sprkP[j - 1];
                sprkR[j] = sprkR[j - 1];
            }
            sprkW[k] = w;
            sprkC[k] = tint;
            sprkP[k] = l.transform.position;
            sprkR[k] = range;
            break;
        }
    }

    // ------------------------------------------------------------------ how far the water gets
    // The water spreads from the head outwards and stops where a wall begins.
    float WetReach(Vector2Int tile, Vector3 dir)
    {
        Vector3 c = TileCenter(tile.x, tile.y);
        float reach = 0f;
        for (float d = 0.15f; d <= sprinklerWetRadius + 0.6f; d += 0.15f)
        {
            int tx = Mathf.FloorToInt((c.x + dir.x * d) / tileSize);
            int tz = Mathf.FloorToInt((c.z + dir.z * d) / tileSize);
            if (IsWall(tx, tz) || (setPieceReserved != null && setPieceReserved[tx, tz])) break;
            reach = d;
        }
        return Mathf.Max(0.2f, Mathf.Min(reach, sprinklerWetRadius) - 0.06f);
    }

    // How far the water goes from the head in each direction before a wall (or a set piece) stops it.
    float[] BuildWetReach(SprinklerUnit u)
    {
        var r = new float[SprkReachN];
        for (int i = 0; i < SprkReachN; i++)
        {
            float a = (i / (float)SprkReachN) * Mathf.PI * 2f;
            r[i] = WetReach(u.tile, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
        }
        return r;
    }

    static float ReachAt(float[] reach, float angle)
    {
        float f = angle / (Mathf.PI * 2f) * reach.Length;
        f -= Mathf.Floor(f / reach.Length) * reach.Length;
        int i0 = Mathf.Min((int)f, reach.Length - 1);
        int i1 = (i0 + 1) % reach.Length;
        return Mathf.Lerp(reach[i0], reach[i1], f - i0);
    }

    // ------------------------------------------------------------------ water meshes
    // Nested umbrella shells. Every shell is the path of water that leaves the deflector sideways and is pulled
    // down by gravity (a parabola), so the film bends over like an umbrella instead of running in straight lines
    // to the floor. The shells have different launch angles and speeds, which gives the spray its volume. Near a
    // wall the shells are pulled in, so the water lands in front of the wall instead of passing through it.
    // Built when the sprinkler bursts, in real metres: apex at the spray origin (9 cm under the ceiling), floor
    // at the bottom.
    //   uv.x  = angle around (0..1)
    //   uv.y  = 0 at the deflector -> 1 where the path reaches the floor (linear in time)
    //   uv1.x = seed of the shell, uv1.y = seconds its water needs to reach the floor
    Mesh BuildSpraySheet(SprinklerUnit u)
    {
        const int seg = 192, rings = 48;
        const float g = 9.81f;
        float[] launchDeg = { 4f, 12f, 21f, 31f, 42f, 54f, 66f };      // launch angle below the horizontal
        float[] speed = { 5.6f, 5.3f, 4.9f, 4.4f, 3.9f, 3.3f, 2.7f };  // m/s
        float drop = Mathf.Max(0.6f, wallHeight - 0.11f);

        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var uv1 = new List<Vector2>();
        var t = new List<int>();
        for (int s = 0; s < launchDeg.Length; s++)
        {
            float th = launchDeg[s] * Mathf.Deg2Rad;
            float vx = speed[s] * Mathf.Cos(th), vy = speed[s] * Mathf.Sin(th);
            float tFloor = (-vy + Mathf.Sqrt(vy * vy + 2f * g * drop)) / g;     // seconds until the water reaches the floor
            float xFloor = vx * tFloor;
            float seed = 0.11f + s * 0.37f + u.seed * 0.013f;
            int b0 = v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float k = r / (float)rings;
                float x = vx * tFloor * k;
                float y = -(vy * tFloor * k + 0.5f * g * tFloor * tFloor * k * k);
                for (int i = 0; i <= seg; i++)
                {
                    float ang = (i / (float)seg) * Mathf.PI * 2f;
                    float pull = 1f;
                    if (u.reach != null) pull = Mathf.Clamp((ReachAt(u.reach, ang) + 0.15f) / xFloor, 0.3f, 1f);
                    v.Add(new Vector3(Mathf.Cos(ang) * x * pull, y, Mathf.Sin(ang) * x * pull));
                    uv.Add(new Vector2(i / (float)seg, k));
                    uv1.Add(new Vector2(seed, tFloor));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int i = 0; i < seg; i++)
                {
                    int a = b0 + r * (seg + 1) + i, b = a + 1, c = a + seg + 1, d = c + 1;
                    t.Add(a); t.Add(c); t.Add(b);
                    t.Add(b); t.Add(c); t.Add(d);
                }
        }
        var m = new Mesh { name = "SprinklerSpraySheet", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v);
        m.SetUVs(0, uv);
        m.SetUVs(1, uv1);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // The wet patch: a fan whose rim follows the walls. The shader does the ragged edge, the growth and the
    // puddle; uv.x is 0 at the centre and 1 at the rim, so the patch can grow without rebuilding the mesh.
    Mesh BuildWetFloorMesh(SprinklerUnit u)
    {
        const int seg = 96, rings = 34;
        var verts = new Vector3[(rings + 1) * (seg + 1)];
        var uvs = new Vector2[verts.Length];
        var tris = new int[rings * seg * 6];
        for (int j = 0; j <= rings; j++)
        {
            float f = j / (float)rings;
            for (int i = 0; i <= seg; i++)
            {
                float a = (i / (float)seg) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float r = (u.reach != null && u.reach.Length == SprkReachN) ? ReachAt(u.reach, a) : WetReach(u.tile, dir);
                verts[j * (seg + 1) + i] = dir * (r * f);
                uvs[j * (seg + 1) + i] = new Vector2(f, i / (float)seg);
            }
        }
        int t = 0;
        for (int j = 0; j < rings; j++)
            for (int i = 0; i < seg; i++)
            {
                int a0 = j * (seg + 1) + i, b0 = a0 + 1, c0 = a0 + seg + 1, d0 = c0 + 1;
                tris[t++] = a0; tris[t++] = c0; tris[t++] = b0;
                tris[t++] = b0; tris[t++] = c0; tris[t++] = d0;
            }
        var m = new Mesh { name = "Sprinkler_WetFloor" };
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.bounds = new Bounds(new Vector3(0f, 0.01f, 0f), new Vector3(sprinklerWetRadius * 2.4f, 0.2f, sprinklerWetRadius * 2.4f));
        return m;
    }

    // Every wall face the spray reaches gets wet: one quad per face, in the space of the water object (the head
    // is the origin), so the shader can tell how far from the head each point is and neighbouring faces blend
    // without a seam. Doorways and windows are left alone.
    Mesh BuildWetWallMesh(SprinklerUnit u)
    {
        var verts = new List<Vector3>();
        var nrm = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        Vector3 head = TileCenter(u.tile.x, u.tile.y) + Vector3.up * wallHeight;
        float maxDist = sprinklerWetRadius + 0.25f;
        int lateral = Mathf.CeilToInt(maxDist / tileSize);

        for (int d = 0; d < 4; d++)
        {
            Vector2Int dv = Dirs[d];
            Vector3 dir = new Vector3(dv.x, 0f, dv.y);
            Vector3 side = new Vector3(-dv.y, 0f, dv.x);
            for (int j = -lateral; j <= lateral; j++)
            {
                int sx = u.tile.x + Mathf.RoundToInt(side.x) * j;
                int sz = u.tile.y + Mathf.RoundToInt(side.z) * j;
                if (sx < 0 || sz < 0 || sx >= width || sz >= height) continue;

                // walk away from the head until a wall begins
                for (int k = 0; k <= 8; k++)
                {
                    int fx = sx + dv.x * k, fz = sz + dv.y * k;
                    if (fx < 0 || fz < 0 || fx >= width || fz >= height) break;
                    if (IsWall(fx, fz)) break;                                        // the water never gets to this column
                    if (setPieceReserved != null && setPieceReserved[fx, fz]) break;
                    int wx = fx + dv.x, wz = fz + dv.y;
                    if (wx < 0 || wz < 0 || wx >= width || wz >= height) break;
                    if (!IsWall(wx, wz)) continue;                                    // still open floor ahead

                    // the wall face between (fx, fz) and (wx, wz)
                    int key = EdgeKey(fx, fz, d);
                    if (openEdges.Contains(key) || windowEdges.Contains(key)) break;  // a doorway or a window: nothing to soak
                    float depth = (k + 0.5f) * tileSize;
                    float lat = j * tileSize;
                    if (depth * depth + lat * lat > maxDist * maxDist) break;

                    Vector3 o = TileCenter(fx, fz) + dir * (tileSize * 0.5f - 0.012f) - head;
                    o.y = 0f;                                                          // top of the wall (ceiling) in head space
                    Vector3 a = side * (tileSize * 0.5f);
                    int b0 = verts.Count;
                    verts.Add(o - a - Vector3.up * wallHeight);                        // floor level = -wallHeight
                    verts.Add(o + a - Vector3.up * wallHeight);
                    verts.Add(o + a);
                    verts.Add(o - a);
                    for (int c = 0; c < 4; c++) nrm.Add(-dir);
                    uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                    tris.Add(b0); tris.Add(b0 + 1); tris.Add(b0 + 2);
                    tris.Add(b0); tris.Add(b0 + 2); tris.Add(b0 + 3);
                    break;
                }
            }
        }

        var m = new Mesh { name = "Sprinkler_WetWall" };
        m.SetVertices(verts);
        m.SetNormals(nrm);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return m;
    }

    // Unit ball (lat/long): positions double as normals. Winding is clockwise seen from outside (Cull Back).
    static void BuildBaseBall(int seg, int rings, out Vector3[] v, out int[] t)
    {
        v = new Vector3[(seg + 1) * (rings + 1)];
        for (int r = 0; r <= rings; r++)
        {
            float th = Mathf.PI * r / rings;
            float sy = Mathf.Cos(th), sr = Mathf.Sin(th);
            for (int s = 0; s <= seg; s++)
            {
                float ph = 2f * Mathf.PI * s / seg;
                v[r * (seg + 1) + s] = new Vector3(sr * Mathf.Cos(ph), sy, sr * Mathf.Sin(ph));
            }
        }
        var tl = new List<int>(seg * rings * 6);
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < seg; s++)
            {
                int a = r * (seg + 1) + s, b = a + 1, c = a + seg + 1, d = c + 1;
                if (r != 0) { tl.Add(a); tl.Add(b); tl.Add(c); }                 // no sliver at the poles
                if (r != rings - 1) { tl.Add(b); tl.Add(d); tl.Add(c); }
            }
        t = tl.ToArray();
    }

    // Thousands of closed balls in ONE mesh. Every ball carries six random numbers (uv1, uv2); the vertex shader turns
    // each into a droplet / ligament / mist cloud and moves it along its own path. Shared by every head.
    static Mesh BuildBallField(string name, int count, int seg, int rings, int seed)
    {
        BuildBaseBall(seg, rings, out Vector3[] bv, out int[] bt);
        int vc = bv.Length, tc = bt.Length;
        var rng = new System.Random(seed);
        var verts = new Vector3[count * vc];
        var uv1 = new Vector3[count * vc];
        var uv2 = new Vector3[count * vc];
        var tris = new int[count * tc];
        for (int i = 0; i < count; i++)
        {
            var a = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
            var b = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
            int v0 = i * vc;
            for (int j = 0; j < vc; j++) { verts[v0 + j] = bv[j]; uv1[v0 + j] = a; uv2[v0 + j] = b; }
            int t0 = i * tc;
            for (int j = 0; j < tc; j++) tris[t0 + j] = bt[j] + v0;
        }
        var m = new Mesh { name = name, indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(verts);
        m.SetNormals(verts);                      // unit ball: normal = position
        m.SetUVs(1, uv1);
        m.SetUVs(2, uv2);
        m.SetTriangles(tris, 0, false);
        m.bounds = new Bounds(new Vector3(0f, -1.5f, 0f), new Vector3(10f, 8f, 10f));   // the shader places the balls; keep them from being culled
        m.UploadMeshData(true);
        return m;
    }

    // ------------------------------------------------------------------ hardware
    sealed class PartBuilder
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        // quad facing 'nrm', half extents along the (computed) right axis and along 'u'
        public void Quad(Vector3 c, Vector3 nrm, Vector3 u, float hr, float hu)
        {
            Vector3 r = Vector3.Cross(u, -nrm).normalized;
            int i = v.Count;
            v.Add(c - r * hr - u * hu); v.Add(c - r * hr + u * hu); v.Add(c + r * hr + u * hu); v.Add(c + r * hr - u * hu);
            n.Add(nrm); n.Add(nrm); n.Add(nrm); n.Add(nrm);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        public void Box(Vector3 c, Vector3 s)
        {
            Vector3 e = s * 0.5f;
            Quad(c + Vector3.up * e.y, Vector3.up, Vector3.forward, e.x, e.z);
            Quad(c - Vector3.up * e.y, Vector3.down, Vector3.forward, e.x, e.z);
            Quad(c + Vector3.right * e.x, Vector3.right, Vector3.up, e.z, e.y);
            Quad(c - Vector3.right * e.x, Vector3.left, Vector3.up, e.z, e.y);
            Quad(c + Vector3.forward * e.z, Vector3.forward, Vector3.up, e.x, e.y);
            Quad(c - Vector3.forward * e.z, Vector3.back, Vector3.up, e.x, e.y);
        }

        // cylinder along Y, centred on c
        public void Cylinder(Vector3 c, float radius, float height, int seg, bool caps = true)
        {
            float hh = height * 0.5f;
            int b0 = v.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = (i / (float)seg) * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(c + d * radius + Vector3.up * hh); n.Add(d); uv.Add(new Vector2(i / (float)seg, 1f));
                v.Add(c + d * radius - Vector3.up * hh); n.Add(d); uv.Add(new Vector2(i / (float)seg, 0f));
            }
            for (int i = 0; i < seg; i++)
            {
                int a = b0 + i * 2, b = a + 1, c2 = a + 2, d2 = a + 3;
                t.Add(a); t.Add(d2); t.Add(b);
                t.Add(a); t.Add(c2); t.Add(d2);
            }
            if (!caps) return;
            Cap(c + Vector3.up * hh, Vector3.up, radius, seg);
            Cap(c - Vector3.up * hh, Vector3.down, radius, seg);
        }

        void Cap(Vector3 c, Vector3 nrm, float radius, int seg)
        {
            int ci = v.Count;
            v.Add(c); n.Add(nrm); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i <= seg; i++)
            {
                float a = (i / (float)seg) * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(c + d * radius); n.Add(nrm); uv.Add(new Vector2(0.5f + 0.5f * d.x, 0.5f + 0.5f * d.z));
            }
            for (int i = 0; i < seg; i++)
            {
                if (nrm.y > 0f) { t.Add(ci); t.Add(ci + 2 + i); t.Add(ci + 1 + i); }
                else { t.Add(ci); t.Add(ci + 1 + i); t.Add(ci + 2 + i); }
            }
        }

        // box rotated around Y
        public void BoxR(Vector3 c, Vector3 s, float yawDeg)
        {
            Quaternion q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 e = s * 0.5f;
            Quad(c + q * (Vector3.up * e.y), q * Vector3.up, q * Vector3.forward, e.x, e.z);
            Quad(c - q * (Vector3.up * e.y), q * Vector3.down, q * Vector3.forward, e.x, e.z);
            Quad(c + q * (Vector3.right * e.x), q * Vector3.right, q * Vector3.up, e.z, e.y);
            Quad(c - q * (Vector3.right * e.x), q * Vector3.left, q * Vector3.up, e.z, e.y);
            Quad(c + q * (Vector3.forward * e.z), q * Vector3.forward, q * Vector3.up, e.x, e.y);
            Quad(c - q * (Vector3.forward * e.z), q * Vector3.back, q * Vector3.up, e.x, e.y);
        }

        // Surface of revolution around Y. profile = (radius, y); consecutive identical points make a hard edge.
        // Walk the profile so that the outside is on the left of the walking direction (top face: centre -> rim;
        // side: top -> bottom; bottom face: rim -> centre).
        public void Lathe(IList<Vector2> prof, int seg, float yShift = 0f)
        {
            int cnt = prof.Count;
            int b0 = v.Count;
            for (int p = 0; p < cnt; p++)
            {
                int pi = (p > 0 && prof[p - 1] != prof[p]) ? p - 1 : p;
                int ni = (p < cnt - 1 && prof[p + 1] != prof[p]) ? p + 1 : p;
                Vector2 tg = prof[ni] - prof[pi];
                Vector2 nn = tg.sqrMagnitude > 1e-12f ? new Vector2(-tg.y, tg.x).normalized : Vector2.up;
                for (int i = 0; i <= seg; i++)
                {
                    float a = (i / (float)seg) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    v.Add(new Vector3(prof[p].x * ca, prof[p].y + yShift, prof[p].x * sa));
                    this.n.Add(new Vector3(nn.x * ca, nn.y, nn.x * sa));
                    uv.Add(new Vector2(i / (float)seg, p / (float)Mathf.Max(1, cnt - 1)));
                }
            }
            for (int p = 0; p < cnt - 1; p++)
            {
                if (prof[p] == prof[p + 1]) continue;
                for (int i = 0; i < seg; i++)
                {
                    int a = b0 + p * (seg + 1) + i, b = a + 1, c = a + seg + 1, d = c + 1;
                    AddOut(a, b, c); AddOut(b, d, c);
                }
            }
        }

        // add a triangle so that its geometric normal agrees with the vertex normals (Unity: clockwise = front)
        void AddOut(int a, int b, int c)
        {
            Vector3 gn = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            Vector3 vn = this.n[a] + this.n[b] + this.n[c];
            if (Vector3.Dot(gn, vn) >= 0f) { t.Add(a); t.Add(b); t.Add(c); }
            else { t.Add(a); t.Add(c); t.Add(b); }
        }

        // round tube along a path
        public void Tube(IList<Vector3> path, float radius, int seg, Vector3 side)
        {
            int b0 = v.Count;
            int n = path.Count;
            for (int p = 0; p < n; p++)
            {
                Vector3 tg = (path[Mathf.Min(p + 1, n - 1)] - path[Mathf.Max(p - 1, 0)]).normalized;
                Vector3 sd = Vector3.Cross(tg, side).normalized;
                Vector3 up2 = Vector3.Cross(sd, tg).normalized;
                for (int i = 0; i <= seg; i++)
                {
                    float a = (i / (float)seg) * Mathf.PI * 2f;
                    Vector3 d = sd * Mathf.Cos(a) + up2 * Mathf.Sin(a);
                    v.Add(path[p] + d * radius);
                    this.n.Add(d);
                    uv.Add(new Vector2(i / (float)seg, p / (float)(n - 1)));
                }
            }
            for (int p = 0; p < n - 1; p++)
                for (int i = 0; i < seg; i++)
                {
                    int a = b0 + p * (seg + 1) + i, b = a + 1, c = a + seg + 1, d = c + 1;
                    AddOut(a, b, c); AddOut(b, d, c);
                }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }

    // Meshes and pipeline-independent materials: built once and reused by every generation.
    void BuildSprinklerMeshes()
    {
        if (sprinklerHeadMesh != null) return;

        // ---- head (pendent sprinkler): dished escutcheon, threaded body, two curved frame arms, hub, toothed deflector.
        //      y = 0 is the ceiling. Lathe + tube meshes, a few thousand triangles.
        var hb = new PartBuilder();
        {
            // escutcheon: shallow dish with a rolled rim (outside on the left: top face centre->rim, then down the side, then back in)
            var esc = new List<Vector2>
            {
                new Vector2(0.0195f, 0.0000f), new Vector2(0.0195f, 0.0000f),
                new Vector2(0.050f, -0.0006f), new Vector2(0.0535f, -0.0018f), new Vector2(0.0545f, -0.0040f),
                new Vector2(0.0545f, -0.0040f), new Vector2(0.0535f, -0.0066f), new Vector2(0.0500f, -0.0078f),
                new Vector2(0.0500f, -0.0078f), new Vector2(0.0300f, -0.0090f), new Vector2(0.0205f, -0.0100f),
                new Vector2(0.0205f, -0.0100f), new Vector2(0.0195f, -0.0100f),
            };
            hb.Lathe(esc, 48);

            // threaded body: rings of a thread profile, a hex-like shoulder and the seat of the bulb
            var body = new List<Vector2>();
            body.Add(new Vector2(0.0000f, -0.0100f));
            body.Add(new Vector2(0.0155f, -0.0100f)); body.Add(new Vector2(0.0155f, -0.0100f));
            for (int k = 0; k < 14; k++)
            {
                float y0 = -0.0100f - k * 0.0014f;
                body.Add(new Vector2(0.0128f, y0));
                body.Add(new Vector2(0.0140f, y0 - 0.0004f));
                body.Add(new Vector2(0.0140f, y0 - 0.0009f));
                body.Add(new Vector2(0.0128f, y0 - 0.0014f));
            }
            body.Add(new Vector2(0.0128f, -0.0300f));
            body.Add(new Vector2(0.0150f, -0.0300f)); body.Add(new Vector2(0.0150f, -0.0300f));
            body.Add(new Vector2(0.0150f, -0.0360f)); body.Add(new Vector2(0.0150f, -0.0360f));
            body.Add(new Vector2(0.0100f, -0.0375f)); body.Add(new Vector2(0.0100f, -0.0375f));
            body.Add(new Vector2(0.0080f, -0.0440f));
            hb.Lathe(body, 40);

            // frame arms: two curved legs from the shoulder to the hub, slightly bowed outwards
            for (int side = -1; side <= 1; side += 2)
            {
                var path = new List<Vector3>();
                for (int k = 0; k <= 14; k++)
                {
                    float f = k / 14f;
                    float x = side * (0.0150f + 0.0050f * Mathf.Sin(f * Mathf.PI) - 0.0075f * f * f);
                    float y = -0.0360f - f * 0.0470f;
                    path.Add(new Vector3(x, y, 0f));
                }
                hb.Tube(path, 0.0032f, 10, Vector3.forward);
            }

            // hub / pip cap under the arms and the screw that holds the deflector
            var hub = new List<Vector2>
            {
                new Vector2(0.0000f, -0.0800f), new Vector2(0.0060f, -0.0804f), new Vector2(0.0095f, -0.0825f),
                new Vector2(0.0105f, -0.0855f), new Vector2(0.0095f, -0.0880f), new Vector2(0.0060f, -0.0892f), new Vector2(0.0000f, -0.0895f),
            };
            hb.Lathe(hub, 28);

            // deflector: slightly dished plate with a thick rim, 16 tines hang off its edge
            var defl = new List<Vector2>
            {
                new Vector2(0.0000f, -0.0840f), new Vector2(0.0150f, -0.0845f), new Vector2(0.0260f, -0.0860f),
                new Vector2(0.0330f, -0.0872f), new Vector2(0.0345f, -0.0878f), new Vector2(0.0345f, -0.0878f),
                new Vector2(0.0348f, -0.0890f), new Vector2(0.0340f, -0.0902f), new Vector2(0.0340f, -0.0902f),
                new Vector2(0.0260f, -0.0895f), new Vector2(0.0150f, -0.0888f), new Vector2(0.0000f, -0.0885f),
            };
            hb.Lathe(defl, 64);
            for (int i = 0; i < 16; i++)
            {
                float yaw = i * (360f / 16f);
                float rad = yaw * Mathf.Deg2Rad;
                Vector3 c = new Vector3(Mathf.Cos(rad) * 0.0372f, -0.0900f, -Mathf.Sin(rad) * 0.0372f);
                hb.BoxR(c, new Vector3(0.0070f, 0.0042f, 0.0036f), yaw);
            }
        }
        sprinklerHeadMesh = hb.Build("SprinklerHead");

        // ---- glass bulb: capsule filled with red liquid (its own mesh: it disappears when the head bursts)
        var bb = new PartBuilder();
        {
            var cap = new List<Vector2>();
            const float R = 0.0034f, half = 0.0135f;
            for (int k = 0; k <= 10; k++) { float a = (k / 10f) * Mathf.PI * 0.5f; cap.Add(new Vector2(Mathf.Sin(a) * R, half + Mathf.Cos(a) * R)); }
            for (int k = 0; k <= 10; k++) { float a = (k / 10f) * Mathf.PI * 0.5f; cap.Add(new Vector2(Mathf.Cos(a) * R, -half - Mathf.Sin(a) * R)); }
            bb.Lathe(cap, 20);
            var seat = new List<Vector2>
            {
                new Vector2(0f, 0.0190f), new Vector2(0.0050f, 0.0190f), new Vector2(0.0050f, 0.0190f), new Vector2(0.0050f, 0.0165f), new Vector2(0.0050f, 0.0165f),
                new Vector2(0.0030f, 0.0160f), new Vector2(0.0030f, 0.0160f), new Vector2(0f, 0.0160f),
            };
            bb.Lathe(seat, 20);
        }
        bulbMesh = bb.Build("SprinklerBulb");

        // ---- pull station: red body, white face plate, printed label
        var sb = new PartBuilder();
        sb.Box(new Vector3(0f, 0f, 0.018f), new Vector3(0.125f, 0.175f, 0.036f));
        var wb = new PartBuilder();
        wb.Box(new Vector3(0f, 0.052f, 0.0375f), new Vector3(0.105f, 0.050f, 0.003f));  // label plate
        var lb = new PartBuilder();
        lb.Quad(new Vector3(0f, 0.052f, 0.0395f), Vector3.forward, Vector3.up, 0.048f, 0.021f);
        pullStationMesh = MergeParts(sb.Build("PullBody"), wb.Build("PullPlate"), lb.Build("PullLabel"));

        // ---- T handle of the pull station; the pivot is its top edge so it can swing down
        var hdb = new PartBuilder();
        hdb.Box(new Vector3(0f, -0.030f, 0.006f), new Vector3(0.085f, 0.020f, 0.014f));
        hdb.Box(new Vector3(0f, -0.008f, 0.004f), new Vector3(0.016f, 0.030f, 0.008f));
        handleMesh = hdb.Build("PullHandle");

        // ---- materials that do not depend on the level
        sprinklerMetalMat = BackroomsRP.CreateLit("Sprinkler_Chrome");
        BackroomsRP.SetBaseColor(sprinklerMetalMat, new Color(0.74f, 0.72f, 0.66f));
        BackroomsRP.SetSmoothness(sprinklerMetalMat, 0.85f);
        BackroomsRP.SetMetallic(sprinklerMetalMat, 0.85f);

        sprinklerBulbMat = BackroomsRP.CreateLit("Sprinkler_Bulb");
        BackroomsRP.SetBaseColor(sprinklerBulbMat, new Color(0.75f, 0.05f, 0.04f));
        BackroomsRP.SetSmoothness(sprinklerBulbMat, 0.9f);
        BackroomsRP.SetMetallic(sprinklerBulbMat, 0f);
        BackroomsRP.SetEmission(sprinklerBulbMat, new Color(0.55f, 0.03f, 0.02f), 0.25f);   // the bulb reads in the dark

        pullRedMat = BackroomsRP.CreateLit("PullStation_Red");
        BackroomsRP.SetBaseColor(pullRedMat, new Color(0.62f, 0.05f, 0.04f));
        BackroomsRP.SetSmoothness(pullRedMat, 0.45f);
        BackroomsRP.SetMetallic(pullRedMat, 0f);

        pullWhiteMat = BackroomsRP.CreateLit("PullStation_White");
        BackroomsRP.SetBaseColor(pullWhiteMat, new Color(0.86f, 0.85f, 0.80f));
        BackroomsRP.SetSmoothness(pullWhiteMat, 0.35f);

        pullLabelTex = BuildPullLabelTexture();
        pullLabelMat = BackroomsRP.CreateLit("PullStation_Label");
        BackroomsRP.SetBaseTexture(pullLabelMat, pullLabelTex);
        BackroomsRP.SetBaseColor(pullLabelMat, Color.white);
        BackroomsRP.SetSmoothness(pullLabelMat, 0.3f);
    }

    // The water: the three shader materials (built once) and the quad meshes the shaders animate.
    void BuildSprinklerMaterials()
    {
        if (sprayMat == null && dropletMat == null && floorMat == null && wallMat == null)
        {
            sprayMat = MakeWaterMaterial("BackroomsSprinklerSpray", "Backrooms/SprinklerSpray", "Sprinkler_Film");
            dropletMat = MakeWaterMaterial("BackroomsSprinklerDrop", "Backrooms/SprinklerDrop", "Sprinkler_Droplets");
            mistMat = MakeWaterMaterial("BackroomsSprinklerDrop", "Backrooms/SprinklerDrop", "Sprinkler_Mist");
            floorMat = MakeWaterMaterial("BackroomsSprinklerWet", "Backrooms/SprinklerWet", "Sprinkler_WetFloor");
            wallMat = MakeWaterMaterial("BackroomsSprinklerWall", "Backrooms/SprinklerWall", "Sprinkler_WetWall");
            if (sprayMat == null) Debug.LogWarning("Sprinklers: BackroomsSprinklerSpray.shader not found or not supported - no water film.");
            if (dropletMat == null || mistMat == null) Debug.LogWarning("Sprinklers: BackroomsSprinklerDrop.shader not found or not supported - no droplets, mist or splashes.");
            if (floorMat == null) Debug.LogWarning("Sprinklers: BackroomsSprinklerWet.shader not found or not supported - no wet floor.");
            if (wallMat == null) Debug.LogWarning("Sprinklers: BackroomsSprinklerWall.shader not found or not supported - the walls stay dry.");
        }

        // droplet field: every head uses the same balls, at three levels of detail
        int segN, ringN;
        switch (sprinklerQuality)
        {
            case SprinklerQuality.High: segN = 16; ringN = 10; break;
            case SprinklerQuality.Cinematic: segN = 28; ringN = 16; break;
            default: segN = 20; ringN = 12; break;
        }
        int key = sprinklerDropletCount * 100 + (int)sprinklerQuality * 10 + (sprinklerLigamentCount > 0 ? 1 : 0);
        if (dropletLods == null || dropletLodKey != key)
        {
            dropletLodKey = key;
            int count = Mathf.Clamp(sprinklerDropletCount, 0, 9000);
            dropletLods = count > 0
                ? new[]
                {
                    BuildBallField("Sprinkler_Droplets", count, segN, ringN, 1201),
                    BuildBallField("Sprinkler_Droplets_Half", Mathf.Max(1, count / 2), 12, 8, 1201),
                    BuildBallField("Sprinkler_Droplets_Thin", Mathf.Max(1, count / 5), 8, 5, 1201),
                }
                : null;
            ligamentMesh = sprinklerLigamentCount > 0 ? BuildBallField("Sprinkler_Ligaments", sprinklerLigamentCount, 14, 9, 1777) : null;
        }
        if (splashMesh == null) splashMesh = BuildBallField("Sprinkler_Splash", SprkSplashCount, 12, 8, 2203);
        if (headMistMesh == null)
        {
            headMistMesh = BuildBallField("Sprinkler_Mist", SprkHeadMistCount, 10, 6, 3307);          // proxy balls of the 3D clouds
            headMistLodMesh = BuildBallField("Sprinkler_Mist_Half", SprkHeadMistCount / 2, 10, 6, 3307);
        }
        if (floorMistMesh == null) floorMistMesh = BuildBallField("Sprinkler_FloorMist", SprkFloorMistCount, 10, 6, 4409);
    }

    static Mesh MergeParts(Mesh a, Mesh b, Mesh c)
    {
        var m = new Mesh { name = "PullStation" };
        m.CombineMeshes(new[]
        {
            new CombineInstance { mesh = a, transform = Matrix4x4.identity, subMeshIndex = 0 },
            new CombineInstance { mesh = b, transform = Matrix4x4.identity, subMeshIndex = 0 },
            new CombineInstance { mesh = c, transform = Matrix4x4.identity, subMeshIndex = 0 },
        }, false, true);
        return m;
    }

    static Material MakeWaterMaterial(string resourceName, string shaderName, string matName)
    {
        Shader sh = Resources.Load<Shader>(resourceName);
        if (sh == null) sh = Shader.Find(shaderName);
        if (sh == null || !sh.isSupported) return null;
        var m = new Material(sh) { name = matName };
        if (m.HasProperty("_WhiteNits")) m.SetFloat("_WhiteNits", BackroomsRP.HdrpWhiteNits * 0.5f);
        return m;
    }

    // ------------------------------------------------------------------ textures
    static readonly Dictionary<char, string[]> TinyFont = new Dictionary<char, string[]>
    {
        { 'F', new[] { "11111", "10000", "11110", "10000", "10000", "10000", "10000" } },
        { 'I', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" } },
        { 'R', new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" } },
        { 'E', new[] { "11111", "10000", "11110", "10000", "10000", "10000", "11111" } },
        { 'P', new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" } },
        { 'U', new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" } },
        { 'L', new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" } },
    };

    // red plate, white frame, "FIRE" on top and "PULL" at the bottom - like the label of a real pull station
    static Texture2D BuildPullLabelTexture()
    {
        const int W = 128, H = 64;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[W * H];
        Color red = new Color(0.60f, 0.05f, 0.04f), white = new Color(0.92f, 0.90f, 0.86f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool frame = x < 3 || y < 3 || x >= W - 3 || y >= H - 3;
                px[y * W + x] = frame ? white : red;
            }
        DrawTiny(px, W, H, "FIRE", 8, 36, 3);
        DrawTiny(px, W, H, "PULL", 8, 8, 3);
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    static void DrawTiny(Color[] px, int W, int H, string text, int x0, int y0, int scale)
    {
        int x = x0;
        foreach (char ch in text)
        {
            string[] rows;
            if (!TinyFont.TryGetValue(ch, out rows)) { x += 6 * scale; continue; }
            for (int r = 0; r < 7; r++)
                for (int c = 0; c < 5; c++)
                    if (rows[6 - r][c] == '1')
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int ix = x + c * scale + sx, iy = y0 + r * scale + sy;
                                if (ix >= 0 && iy >= 0 && ix < W && iy < H) px[iy * W + ix] = new Color(0.92f, 0.90f, 0.86f);
                            }
            x += 6 * scale;
        }
    }
}

/// <summary>Marker on a pull station, so the interaction raycast can find the sprinkler it belongs to.</summary>
public sealed class BackroomsSprinklerPull : MonoBehaviour
{
    public BackroomsLevel0 level;
    public int index;
}
