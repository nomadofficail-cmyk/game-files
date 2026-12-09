using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - WOODEN DOORS
//  Every framed doorway gets a real wooden door (frame + leaf + lever handles on
//  both sides). The player opens/closes the door they are looking at with E: the
//  lever is pressed down, the door swings smoothly away from the player, the lever
//  springs back; when the door closes the latch "clicks" (the lever dips briefly).
//
//  No glTF/GLB plugin needed. The model was converted to plain data files in
//  Assets/Resources/Door/ (door_frame / door_leaf / door_levers .bytes + 4 textures);
//  they become Meshes and Materials at runtime. If they are missing, the old
//  box leaf is used and nothing can be opened.
//
//  Model: "wooden door" by Pavan Salam (Sketchfab), CC-BY 4.0
//         https://sketchfab.com/3d-models/wooden-door-ea0815a578db412389bd57d945b1d6bf
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Doors")]
    [Tooltip("Use the wooden door model from Assets/Resources/Door in framed doorways. Turn off for the old static box leaf.")]
    public bool useImportedDoorModel = true;
    [Tooltip("Key used to open and close the door you are looking at.")]
    public KeyCode doorInteractKey = KeyCode.E;
    [Tooltip("How far (metres) the player can reach a door.")]
    [Range(0.8f, 4f)] public float doorInteractDistance = 2.2f;
    [Tooltip("How far the door swings open (degrees).")]
    [Range(30f, 130f)] public float doorOpenAngle = 100f;
    [Tooltip("Seconds for a full swing. Higher = slower and softer.")]
    [Range(0.3f, 2.5f)] public float doorSwingTime = 0.9f;
    [Tooltip("Show the 'E - Open door' hint when looking at a door.")]
    public bool showDoorPrompt = true;
    [Range(0f, 1f)] public float doorSmoothness = 0.3f;
    [Tooltip("How far (degrees) the lever handle is pressed down when opening the door.")]
    [Range(0f, 60f)] public float doorLeverAngle = 38f;

    struct DoorSpot
    {
        public Vector2Int tile;
        public Vector3 pos;          // floor point at the centre of the doorway (generator-local)
        public bool passageAlongZ;
        public float width, height;  // opening size
        public bool startOpen;
        public bool hingeFlip;
        public float openSign;       // initial swing direction when startOpen
    }
    readonly List<DoorSpot> doorSpots = new List<DoorSpot>();
    readonly List<BackroomsDoor> doors = new List<BackroomsDoor>();

    Mesh doorFrameMesh, doorLeafMesh, doorLeverMesh;
    Material doorWoodMat, doorSteelMat;
    Vector3 doorFrameSize, doorLeafSize, doorHingeOffset, doorLeverPivot;
    bool doorLoadTried;

    BackroomsDoor promptDoor;
    Camera doorCam;

    // ---------------------------------------------------------------- assets
    bool EnsureDoorAssets()
    {
        if (doorFrameMesh != null && doorLeafMesh != null && doorLeverMesh != null && doorWoodMat != null) return true;
        if (doorLoadTried) return false;
        doorLoadTried = true;

        doorFrameMesh = LoadDoorMesh("Door/door_frame", out doorFrameSize, out doorLeafSize, out doorHingeOffset, out doorLeverPivot);
        doorLeafMesh = LoadDoorMesh("Door/door_leaf", out _, out _, out _, out _);
        doorLeverMesh = LoadDoorMesh("Door/door_levers", out _, out _, out _, out _);
        if (doorFrameMesh == null || doorLeafMesh == null || doorLeverMesh == null)
        {
            Debug.LogWarning("Doors: Resources/Door/door_frame, door_leaf or door_levers (.bytes) missing - using the old box doors.");
            return false;
        }
        doorWoodMat = BuildDoorMaterial("Door_Wood", "Door/wood_base", "Door/wood_normal", 0f, doorSmoothness);
        doorSteelMat = BuildDoorMaterial("Door_Steel", "Door/steel_base", "Door/steel_normal", 0.7f, 0.7f);
        return doorWoodMat != null && doorSteelMat != null;
    }

    static Mesh LoadDoorMesh(string path, out Vector3 frameSize, out Vector3 leafSize, out Vector3 hingeOff, out Vector3 leverPivot)
    {
        frameSize = leafSize = hingeOff = leverPivot = Vector3.zero;
        var ta = Resources.Load<TextAsset>(path);
        if (ta == null) return null;
        byte[] b = ta.bytes;
        if (b.Length < 12 || b[0] != 'D' || b[1] != 'O' || b[2] != 'R' || b[3] != '2') return null;

        int nv = System.BitConverter.ToInt32(b, 4);
        int nsub = System.BitConverter.ToInt32(b, 8);
        if (nv <= 0 || nsub <= 0 || nsub > 8) return null;

        int p = 12;
        var counts = new int[nsub];
        int total = 0;
        for (int i = 0; i < nsub; i++) { counts[i] = System.BitConverter.ToInt32(b, p); p += 4; total += counts[i]; }
        var ex = new float[12];
        for (int i = 0; i < 12; i++) { ex[i] = System.BitConverter.ToSingle(b, p); p += 4; }
        frameSize = new Vector3(ex[0], ex[1], ex[2]);
        leafSize = new Vector3(ex[3], ex[4], ex[5]);
        hingeOff = new Vector3(ex[6], ex[7], ex[8]);
        leverPivot = new Vector3(ex[9], ex[10], ex[11]);
        if (b.Length < p + nv * 32 + total * 4) return null;

        var verts = new Vector3[nv]; var norms = new Vector3[nv]; var uvs = new Vector2[nv];
        var f3 = new float[nv * 3];
        System.Buffer.BlockCopy(b, p, f3, 0, nv * 12); p += nv * 12;
        for (int i = 0; i < nv; i++) verts[i] = new Vector3(f3[i * 3], f3[i * 3 + 1], f3[i * 3 + 2]);
        System.Buffer.BlockCopy(b, p, f3, 0, nv * 12); p += nv * 12;
        for (int i = 0; i < nv; i++) norms[i] = new Vector3(f3[i * 3], f3[i * 3 + 1], f3[i * 3 + 2]);
        var f2 = new float[nv * 2];
        System.Buffer.BlockCopy(b, p, f2, 0, nv * 8); p += nv * 8;
        for (int i = 0; i < nv; i++) uvs[i] = new Vector2(f2[i * 2], f2[i * 2 + 1]);
        var idx = new int[total];
        System.Buffer.BlockCopy(b, p, idx, 0, total * 4);

        var m = new Mesh { name = path };
        if (nv > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs);
        m.subMeshCount = nsub;
        int off = 0;
        for (int s = 0; s < nsub; s++)
        {
            var tri = new int[counts[s]];
            System.Array.Copy(idx, off, tri, 0, counts[s]); off += counts[s];
            m.SetTriangles(tri, s);
        }
        m.RecalculateBounds();
        m.RecalculateTangents();
        return m;
    }

    Material BuildDoorMaterial(string name, string basePath, string normalPath, float metallic, float smooth)
    {
        var m = BackroomsRP.CreateLit(name);
        if (m.shader == null) return null;
        var baseTex = LoadSofaTexture(basePath, false, false);
        var nrmTex = LoadSofaTexture(normalPath, true, true);
        BackroomsRP.SetBaseColor(m, Color.white);
        if (baseTex != null) BackroomsRP.SetBaseTexture(m, baseTex);
        if (nrmTex != null) BackroomsRP.SetNormalMap(m, nrmTex, 1f);
        BackroomsRP.SetMetallic(m, metallic);
        BackroomsRP.SetSmoothness(m, smooth);
        BackroomsRP.SetDoubleSided(m, true);
        return m;
    }

    // Called from AddDoorFrame. Returns true if a door model will be spawned for this doorway.
    bool TryAddDoorModel(Vector2Int tile, Vector3 centre, bool passageAlongZ, float width, float height, int swing)
    {
        if (!useImportedDoorModel || !EnsureDoorAssets()) return false;
        doorSpots.Add(new DoorSpot
        {
            tile = tile,
            pos = centre,
            passageAlongZ = passageAlongZ,
            width = width,
            height = height,
            startOpen = rng.NextDouble() < openDoorChance,
            hingeFlip = rng.Next(2) == 0,
            openSign = swing >= 0 ? 1f : -1f
        });
        return true;
    }

    // ---------------------------------------------------------------- spawn
    void BuildDoorObjects()
    {
        doors.Clear();
        promptDoor = null;
        if (doorSpots.Count == 0 || doorFrameMesh == null) return;

        var root = new GameObject("Doors");
        root.transform.SetParent(transform, false);

        for (int i = 0; i < doorSpots.Count; i++)
        {
            var s = doorSpots[i];
            float sx = s.width / doorFrameSize.x;
            float sy = s.height / doorFrameSize.y;

            var door = new GameObject("Door_" + s.tile.x + "_" + s.tile.y);
            door.transform.SetParent(root.transform, false);
            door.transform.localPosition = s.pos;
            door.transform.localRotation = Quaternion.Euler(0f, (s.passageAlongZ ? 0f : -90f) + (s.hingeFlip ? 180f : 0f), 0f);

            // frame (static, no collider: the jamb blocks already collide)
            var frame = new GameObject("Frame");
            frame.transform.SetParent(door.transform, false);
            frame.transform.localScale = new Vector3(sx, sy, 1f);
            frame.AddComponent<MeshFilter>().sharedMesh = doorFrameMesh;
            var fr = frame.AddComponent<MeshRenderer>();
            fr.sharedMaterial = doorWoodMat;
            fr.shadowCastingMode = ShadowCastingMode.On;

            // hinge pivot + leaf
            var hinge = new GameObject("Hinge");
            hinge.transform.SetParent(door.transform, false);
            hinge.transform.localPosition = new Vector3(doorHingeOffset.x * sx, doorHingeOffset.y * sy, doorHingeOffset.z);

            var leaf = new GameObject("Leaf");
            leaf.transform.SetParent(hinge.transform, false);
            leaf.transform.localScale = new Vector3(sx, sy, 1f);
            leaf.AddComponent<MeshFilter>().sharedMesh = doorLeafMesh;
            var lr = leaf.AddComponent<MeshRenderer>();
            lr.sharedMaterials = new[] { doorWoodMat, doorSteelMat };
            lr.shadowCastingMode = ShadowCastingMode.On;

            // lever handles (both faces): own object so they can turn about the spindle (door-local Z axis).
            // Uniform XY scale keeps the rotation free of skew.
            var lever = new GameObject("Levers");
            lever.transform.SetParent(hinge.transform, false);
            lever.transform.localPosition = new Vector3(doorLeverPivot.x * sx, doorLeverPivot.y * sy, 0f);
            lever.transform.localScale = new Vector3((sx + sy) * 0.5f, (sx + sy) * 0.5f, 1f);
            lever.AddComponent<MeshFilter>().sharedMesh = doorLeverMesh;
            var lvr = lever.AddComponent<MeshRenderer>();
            lvr.sharedMaterial = doorSteelMat;
            lvr.shadowCastingMode = ShadowCastingMode.On;

            var bc = leaf.AddComponent<BoxCollider>();
            bc.center = new Vector3(doorLeafSize.x * 0.5f, doorLeafSize.y * 0.5f, 0f);
            bc.size = new Vector3(doorLeafSize.x, doorLeafSize.y, 0.07f);

            var d = door.AddComponent<BackroomsDoor>();
            d.hinge = hinge.transform;
            d.lever = lever.transform;
            d.leverPressAngle = doorLeverAngle;
            if (s.startOpen) d.SetImmediate(doorOpenAngle * 0.9f * s.openSign, true);
            else d.SetImmediate(0f, false);
            doors.Add(d);
        }
    }

    // ---------------------------------------------------------------- interaction
    BackroomsDoor FindLookedAtDoor(out Vector3 camPos)
    {
        camPos = Vector3.zero;
        if (doorCam == null && player != null) doorCam = player.GetComponentInChildren<Camera>();
        if (doorCam == null) doorCam = Camera.main;
        if (doorCam == null) return null;

        Transform ct = doorCam.transform;
        camPos = ct.position;

        // 1) the door leaf directly under the crosshair
        if (Physics.Raycast(ct.position, ct.forward, out RaycastHit hit, doorInteractDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            var d = hit.collider.GetComponentInParent<BackroomsDoor>();
            if (d != null) return d;
        }

        // 2) standing close to a door and facing roughly toward it (e.g. to close a door that swung aside)
        BackroomsDoor best = null;
        float bestScore = 0f;
        for (int i = 0; i < doors.Count; i++)
        {
            var d = doors[i];
            if (d == null) continue;
            Vector3 centre = d.transform.position + Vector3.up * 1.0f;
            Vector3 to = centre - ct.position;
            float dist = to.magnitude;
            if (dist > Mathf.Min(1.6f, doorInteractDistance) || dist < 0.01f) continue;
            float dot = Vector3.Dot(to / dist, ct.forward);
            if (dot < 0.45f) continue;
            if (Physics.Raycast(ct.position, to / dist, out RaycastHit h2, dist, ~0, QueryTriggerInteraction.Ignore) &&
                h2.collider.GetComponentInParent<BackroomsDoor>() != d) continue;   // something solid in between
            float score = dot / (0.5f + dist);
            if (score > bestScore) { bestScore = score; best = d; }
        }
        return best;
    }

    void UpdateDoorInteraction()
    {
        promptDoor = null;
        if (!Application.isPlaying || doors.Count == 0 || player == null) return;
        if (BackroomsPauseMenu.IsGamePaused || Time.timeScale == 0f) return;

        var d = FindLookedAtDoor(out Vector3 camPos);
        promptDoor = d;
        if (d == null || !Input.GetKeyDown(doorInteractKey)) return;

        // don't swing a door shut through the player standing in the doorway
        if (d.IsOpen)
        {
            Vector3 flat = camPos - d.transform.position; flat.y = 0f;
            if (flat.magnitude < 0.75f) return;
        }

        // swing away from the player
        Vector3 toPlayer = camPos - d.transform.position;
        float side = Vector3.Dot(toPlayer, d.transform.forward);
        float yaw = (side >= 0f ? 1f : -1f) * doorOpenAngle;
        d.Toggle(yaw, doorSwingTime);
    }

    readonly BackroomsGlitchPrompt doorPrompt = new BackroomsGlitchPrompt();
    string lastDoorText = "";
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        bool show = showDoorPrompt && promptDoor != null;
        if (show) lastDoorText = "[" + doorInteractKey + "]  " + (promptDoor.IsOpen ? "CLOSE DOOR" : "OPEN DOOR");
        doorPrompt.Set(lastDoorText, show);     // keeps playing the glitch-out after you look away
        doorPrompt.Draw(new Rect(0f, Screen.height * 0.58f, Screen.width, Screen.height * 0.06f),
                        Mathf.Max(14, Screen.height / 42), new Color(1f, 0.95f, 0.8f, 1f));

        // pull station of a fire sprinkler (BackroomsLevel0_Sprinklers.cs)
        bool showPull = showSprinklerPrompt && promptSprinkler != null;
        if (showPull) lastSprinklerText = "[" + sprinklerInteractKey + "]  PULL FIRE ALARM";
        sprinklerPrompt.Set(lastSprinklerText, showPull);
        sprinklerPrompt.Draw(new Rect(0f, Screen.height * 0.64f, Screen.width, Screen.height * 0.06f),
                             Mathf.Max(14, Screen.height / 42), new Color(1f, 0.88f, 0.84f, 1f));
    }
}
