using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  Faceless employee entity - chases the player
//   - wanders the maze slowly until it SEES the player (line of sight, in range, in front of it)
//   - then it RUNS at the player; reaching the player ends the run (screen goes black, level restarts)
//   - to escape: break line of sight (hide behind a wall) AND be at least 'loseDistance' (20 m)
//     away from it for a moment. It then goes to the last place it saw you, searches, and wanders again.
//  Walking uses the baked X_Bot_Walking cycle (BackroomsEmployeeWalk / Resources/employee_walk.json);
//  running is still the procedural run cycle below. The model is prepared at runtime: eyes / teeth / hair / glasses are hidden, the face is
//  smoothed flat, skin gets a plain pale material, and the T-pose arms are lowered.
//  Spawned by BackroomsLevel0_Employee.cs.
// ============================================================================
public sealed class BackroomsEmployee : MonoBehaviour
{
    // serialized so a level generated in the editor and saved with the scene still works at play time
    [SerializeField, HideInInspector] BackroomsLevel0 level;
    [SerializeField, HideInInspector] float patrolSpeed = 1.8f, chaseSpeed = 6.5f, sightRange = 30f, loseDistance = 20f, catchDistance = 1.1f, startDelay = 8f, scale = 1f, width = 1f;
    [SerializeField, HideInInspector] Transform head;

    Transform playerT;
    Camera cam;

    // necktie physics (BackroomsEmployeeTie / Resources/employee_tie.json); null = tie stays rigid
    BackroomsEmployeeTie tie;

    // baked walk cycle (X_Bot_Walking.fbx retargeted to this skeleton). null = fall back to the procedural walk.
    BackroomsEmployeeWalk clip;
    Transform[] clipBones;
    Quaternion[] clipRest, clipPose;
    Vector3 clipHipsRest;
    float clipTime, clipNaturalSpeed, procW = 1f;

    // procedural cycle (running, and walking when the clip is missing) - the .glb has no animations of its own
    Transform hips, spine, lThigh, lShin, lFoot, rThigh, rShin, rFoot, lArmB, lForeB, rArmB, rForeB;
    Quaternion qSpine, qLThigh, qLShin, qRThigh, qRShin, qLArm, qLFore, qRArm, qRFore, relLFoot, relRFoot;
    Vector3 hipsRestPos;
    bool walkReady;
    float walkPhase, walkBlend;           // phase = position in the step cycle, blend = 0 (rest pose) .. 1 (full stride)
    Quaternion headBase = Quaternion.identity;
    float yaw, pitch;                      // current head turn toward the player (degrees, relative to the body)
    float born, caughtT;
    bool caught;
    readonly List<MonoBehaviour> frozen = new List<MonoBehaviour>();
    GUIStyle style;

    public BackroomsLevel0 Level { get { return level; } }

    // Elevator intro: stay idle (never start wandering / hunting) until the player has left the elevator.
    bool holdIdle;
    public void HoldIdle() { holdIdle = true; }
    public void ReleaseHold() { holdIdle = false; born = Time.time; }   // the normal start delay counts from now

    // ---------------------------------------------------------------- setup
    public void Init(BackroomsLevel0 lvl, GameObject prefab, float modelScale, float modelWidth, float patrol, float chase, float sight, float lose, float delay, float catchDist)
    {
        level = lvl; scale = modelScale; width = modelWidth; patrolSpeed = patrol; chaseSpeed = chase; sightRange = sight; loseDistance = lose; startDelay = delay; catchDistance = catchDist;
        born = Time.time;

        var model = Instantiate(prefab, transform);
        model.name = "EmployeeModel";
        model.SetActive(true);                                    // the loaded template is inactive
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one * scale;
        PrepareModel(model);                                       // pose / face edits with a uniform scale
        model.transform.localScale = new Vector3(scale * width, scale, scale * width);   // then make it broader
    }

    void Start()
    {
        born = Time.time;
        if (head == null)
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Head" || t.name.StartsWith("Head_")) { head = t; break; }
        if (head != null) headBase = head.localRotation;
        BindWalkBones();
        BindTie();
    }

    void BindTie()
    {
        Transform torso = FindBone("Spine2", "Spine2_");
        if (torso == null) return;
        foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.sharedMesh == null || smr.sharedMaterial == null) continue;
            if (!smr.sharedMaterial.name.ToLowerInvariant().Contains("outfit_top")) continue;
            tie = BackroomsEmployeeTie.Create(smr, torso, transform, transform);   // the tie is part of the jacket mesh
            break;
        }
    }

    void OnDestroy()
    {
        if (tie != null) tie.Dispose();
    }

    Transform FindBone(string exact, string prefix)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == exact || t.name.StartsWith(prefix)) return t;
        return null;
    }

    // rest pose is captured here: at this point the arms are already lowered and no walk has been applied yet
    void BindWalkBones()
    {
        hips = FindBone("Hips", "Hips_");   spine = FindBone("Spine", "Spine_");
        lThigh = FindBone("LeftUpLeg", "LeftUpLeg_");   lShin = FindBone("LeftLeg", "LeftLeg_");   lFoot = FindBone("LeftFoot", "LeftFoot_");
        rThigh = FindBone("RightUpLeg", "RightUpLeg_"); rShin = FindBone("RightLeg", "RightLeg_"); rFoot = FindBone("RightFoot", "RightFoot_");
        lArmB = FindBone("LeftArm", "LeftArm_");   lForeB = FindBone("LeftForeArm", "LeftForeArm_");
        rArmB = FindBone("RightArm", "RightArm_"); rForeB = FindBone("RightForeArm", "RightForeArm_");
        BindClip();
        walkReady = hips != null && lThigh != null && lShin != null && lFoot != null && rThigh != null && rShin != null && rFoot != null;
        if (!walkReady) return;
        hipsRestPos = hips.localPosition;
        if (spine != null) qSpine = spine.localRotation;
        qLThigh = lThigh.localRotation; qLShin = lShin.localRotation; qRThigh = rThigh.localRotation; qRShin = rShin.localRotation;
        if (lArmB != null && lForeB != null) { qLArm = lArmB.localRotation; qLFore = lForeB.localRotation; }
        if (rArmB != null && rForeB != null) { qRArm = rArmB.localRotation; qRFore = rForeB.localRotation; }
        Quaternion inv = Quaternion.Inverse(transform.rotation);
        relLFoot = inv * lFoot.rotation; relRFoot = inv * rFoot.rotation;       // keep the feet flat on the floor
    }

    // finds the clip's bones by name (glb node names carry a "_NN" suffix, e.g. Hips_66) and stores their rest pose
    void BindClip()
    {
        clip = BackroomsEmployeeWalk.Load();
        if (clip == null) return;
        if (hips == null) { clip = null; return; }
        var map = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            string n = StripSuffix(t.name);
            if (!map.ContainsKey(n)) map[n] = t;
        }
        int count = clip.BoneNames.Length, found = 0;
        clipBones = new Transform[count]; clipRest = new Quaternion[count]; clipPose = new Quaternion[count];
        for (int i = 0; i < count; i++)
        {
            if (map.TryGetValue(clip.BoneNames[i], out var b)) { clipBones[i] = b; clipRest[i] = b.localRotation; found++; }
            else clipRest[i] = Quaternion.identity;
        }
        if (found < count / 2)
        {
            Debug.LogWarning("Employee walk: only " + found + "/" + count + " bones matched - using the procedural walk.");
            clip = null; return;
        }
        clipHipsRest = hips.localPosition;
        // speed (m/s) at which the clip's feet move at 1x playback, measured on the scaled model
        float zs = hips.parent != null ? hips.parent.TransformVector(Vector3.forward).magnitude : scale;
        clipNaturalSpeed = Mathf.Max(0.1f, clip.SpeedRaw * zs);
    }

    static string StripSuffix(string n)
    {
        int i = n.LastIndexOf('_');
        if (i <= 0 || i >= n.Length - 1) return n;
        for (int k = i + 1; k < n.Length; k++) if (!char.IsDigit(n[k])) return n;
        return n.Substring(0, i);
    }

    // rotate a bone by 'deg' around the body's right axis, on top of its rest pose (positive = limb swings backward)
    void Swing(Transform t, Quaternion restLocal, float deg)
    {
        if (t == null || t.parent == null) return;
        Quaternion target = Quaternion.AngleAxis(deg, transform.right) * (t.parent.rotation * restLocal);
        t.rotation = procW >= 0.999f ? target : Quaternion.Slerp(t.rotation, target, procW);
    }

    // pose the bones from the baked walk clip, eased in/out of the rest pose by 'a'
    void ApplyClip(float a)
    {
        clip.Sample(clipTime, clipPose, out Vector3 hp);
        for (int i = 0; i < clipBones.Length; i++)
        {
            var t = clipBones[i];
            if (t == null) continue;
            t.localRotation = a >= 0.999f ? clipPose[i] : Quaternion.Slerp(clipRest[i], clipPose[i], a);
        }
        hips.localPosition = Vector3.Lerp(clipHipsRest, hp, a);
    }

    void Animate()
    {
        if (walkBlend < 0.001f) return;
        float a = walkBlend;
        if (clip != null) ApplyClip(a);                                              // walking = baked X Bot walk
        procW = clip != null ? Mathf.SmoothStep(0f, 1f, runBlend) : 1f;             // running fades the procedural cycle in
        if (!walkReady || procW < 0.001f) return;
        float s = Mathf.Sin(walkPhase), c = Mathf.Cos(walkPhase);

        float legA = Mathf.Lerp(28f, 48f, runBlend), kneeA = Mathf.Lerp(46f, 75f, runBlend), armA = Mathf.Lerp(22f, 55f, runBlend);
        float lLegF = legA * s * a, rLegF = -lLegF;                      // forward swing (deg), legs opposite
        float lKnee = (6f + kneeA * Mathf.Max(0f, c)) * a, rKnee = (6f + kneeA * Mathf.Max(0f, -c)) * a;
        float lArmF = -armA * s * a, rArmF = armA * s * a;               // arms swing against the same-side leg

        Vector3 procHips = hips.parent.TransformPoint(hipsRestPos) + Vector3.up * (-Mathf.Lerp(0.035f, 0.07f, runBlend) * scale * Mathf.Abs(s) * a);
        hips.position = procW >= 0.999f ? procHips : Vector3.Lerp(hips.position, procHips, procW);
        if (spine != null) Swing(spine, qSpine, Mathf.Lerp(4f, 18f, runBlend) * a);                 // slight forward lean

        Swing(lThigh, qLThigh, -lLegF);  Swing(lShin, qLShin, lKnee);
        Swing(rThigh, qRThigh, -rLegF);  Swing(rShin, qRShin, rKnee);
        lFoot.rotation = procW >= 0.999f ? transform.rotation * relLFoot : Quaternion.Slerp(lFoot.rotation, transform.rotation * relLFoot, procW);
        rFoot.rotation = procW >= 0.999f ? transform.rotation * relRFoot : Quaternion.Slerp(rFoot.rotation, transform.rotation * relRFoot, procW);

        if (lArmB != null && lForeB != null)
        {
            Swing(lArmB, qLArm, -lArmF);
            Swing(lForeB, qLFore, -(12f + Mathf.Lerp(14f, 45f, runBlend) * Mathf.Max(0f, lArmF / armA)) * a);
        }
        if (rArmB != null && rForeB != null)
        {
            Swing(rArmB, qRArm, -rArmF);
            Swing(rForeB, qRFore, -(12f + Mathf.Lerp(14f, 45f, runBlend) * Mathf.Max(0f, rArmF / armA)) * a);
        }
    }

    void PrepareModel(GameObject model)
    {
        Transform lArm = null, lFore = null, rArm = null, rFore = null;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n == "Head" || n.StartsWith("Head_")) head = t;
            else if (n.StartsWith("LeftArm")) lArm = t;
            else if (n.StartsWith("LeftForeArm")) lFore = t;
            else if (n.StartsWith("RightArm")) rArm = t;
            else if (n.StartsWith("RightForeArm")) rFore = t;
        }

        LowerArm(lArm, lFore);
        LowerArm(rArm, rFore);
        if (head != null) headBase = head.localRotation;

        Material plain = MakeSkinMaterial();
        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mats = smr.sharedMaterials;
            string all = "";
            foreach (var m in mats) all += (m != null ? m.name : "") + "|";
            all = all.ToLowerInvariant();

            if (all.Contains("eye") || all.Contains("teeth") || all.Contains("hair") || all.Contains("glass") || all.Contains("beard"))
            {
                smr.gameObject.SetActive(false);                       // no eyes, teeth, hair, glasses
                continue;
            }
            if (all.Contains("skin") || all.Contains("body"))
            {
                if (all.Contains("skin")) FlattenFace(smr);            // head mesh: erase nose / lips / eye sockets
                var arr = new Material[mats.Length];
                for (int i = 0; i < arr.Length; i++) arr[i] = plain;   // plain pale skin, no painted face texture
                smr.sharedMaterials = arr;
            }
            smr.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    // RPM avatars are in a T-pose: swing each arm down along the body.
    static void LowerArm(Transform arm, Transform fore)
    {
        if (arm == null || fore == null) return;
        Vector3 dir = (fore.position - arm.position).normalized;
        Vector3 outward = Vector3.ProjectOnPlane(dir, Vector3.up).normalized;
        Vector3 target = (Vector3.down * 0.97f + outward * 0.2f).normalized;
        arm.rotation = Quaternion.FromToRotation(dir, target) * arm.rotation;
    }

    static Material MakeSkinMaterial()
    {
        var m = BackroomsRP.CreateLit("Employee_Skin");
        BackroomsRP.SetBaseColor(m, new Color(0.76f, 0.66f, 0.59f, 1f));
        BackroomsRP.SetSmoothness(m, 0.12f);
        BackroomsRP.SetMetallic(m, 0f);
        return m;
    }

    // Smooths the front-of-head vertices (Laplacian smoothing, seams welded) so the nose, lips
    // and eye sockets melt away into a blank surface.
    static void FlattenFace(SkinnedMeshRenderer smr)
    {
        var src = smr.sharedMesh;
        if (src == null) return;
        var mesh = Object.Instantiate(src);
        smr.sharedMesh = mesh;

        var bones = smr.bones;
        var bind = mesh.bindposes;
        int hi = -1, le = -1, re = -1;
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] == null) continue;
            string n = bones[i].name;
            if (n == "Head" || n.StartsWith("Head_")) hi = i;
            else if (n.StartsWith("LeftEye")) le = i;
            else if (n.StartsWith("RightEye")) re = i;
        }
        if (hi < 0) return;

        Vector3 headP = bind[hi].inverse.MultiplyPoint3x4(Vector3.zero);
        Vector3 fwd = Vector3.forward;
        if (le >= 0 && re >= 0)
        {
            Vector3 eyes = (bind[le].inverse.MultiplyPoint3x4(Vector3.zero) + bind[re].inverse.MultiplyPoint3x4(Vector3.zero)) * 0.5f;
            Vector3 f = eyes - headP; f.y = 0f;
            if (f.sqrMagnitude > 1e-6f) fwd = f.normalized;
        }

        var v = mesh.vertices; var bw = mesh.boneWeights; int nV = v.Length;
        var isHead = new bool[nV];
        Vector3 cen = Vector3.zero; int cnt = 0;
        for (int i = 0; i < nV; i++)
        {
            float w = 0f;
            if (bw[i].boneIndex0 == hi) w += bw[i].weight0;
            if (bw[i].boneIndex1 == hi) w += bw[i].weight1;
            if (bw[i].boneIndex2 == hi) w += bw[i].weight2;
            if (bw[i].boneIndex3 == hi) w += bw[i].weight3;
            isHead[i] = w > 0.8f && v[i].y > headP.y + 0.02f;
            if (isHead[i]) { cen += v[i]; cnt++; }
        }
        if (cnt < 50) return;
        cen /= cnt;
        float R = 0f;
        for (int i = 0; i < nV; i++) if (isHead[i]) R += (v[i] - cen).magnitude;
        R /= cnt;

        // weld vertices that share a position (UV seams) so they move together
        var lookup = new Dictionary<Vector3Int, int>();
        var grp = new int[nV]; int gc = 0;
        for (int i = 0; i < nV; i++)
        {
            var k = new Vector3Int(Mathf.RoundToInt(v[i].x * 10000f), Mathf.RoundToInt(v[i].y * 10000f), Mathf.RoundToInt(v[i].z * 10000f));
            if (!lookup.TryGetValue(k, out int g)) { g = gc++; lookup[k] = g; }
            grp[i] = g;
        }
        var pos = new Vector3[gc]; var face = new bool[gc]; var adj = new List<int>[gc];
        for (int i = 0; i < nV; i++)
        {
            pos[grp[i]] = v[i];
            if (isHead[i] && Vector3.Dot(v[i] - cen, fwd) > R * 0.15f) face[grp[i]] = true;
        }
        var tris = mesh.triangles;
        for (int t = 0; t < tris.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = grp[tris[t + e]], b = grp[tris[t + (e + 1) % 3]];
                if (a == b) continue;
                if (adj[a] == null) adj[a] = new List<int>();
                if (adj[b] == null) adj[b] = new List<int>();
                adj[a].Add(b); adj[b].Add(a);
            }

        var next = new Vector3[gc];
        for (int it = 0; it < 24; it++)
        {
            for (int g = 0; g < gc; g++)
            {
                if (!face[g] || adj[g] == null || adj[g].Count == 0) { next[g] = pos[g]; continue; }
                Vector3 avg = Vector3.zero;
                foreach (int nb in adj[g]) avg += pos[nb];
                avg /= adj[g].Count;
                next[g] = Vector3.Lerp(pos[g], avg, 0.6f);
            }
            var tmp = pos; pos = next; next = tmp;
        }

        for (int i = 0; i < nV; i++) if (face[grp[i]]) v[i] = pos[grp[i]];
        mesh.vertices = v;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    // ---------------------------------------------------------------- behaviour
    enum Mode { Idle, Wander, Chase, Search }
    Mode mode = Mode.Idle;
    int[,] pathField;
    Vector2Int pathGoal = new Vector2Int(-9999, -9999);
    float repathAt, lostTimer, modeTimer, curSpeed, runBlend;
    Vector3 lastSeenPos, wanderGoal;
    bool hasWanderGoal, searchArrived, moved;
    const float SightFov = 160f;                   // degrees in front of it in which it notices the player

    void Update()
    {
        if (level == null) { Destroy(gameObject); return; }     // level was destroyed / rebuilt: clean up
        if (level.player == null) return;
        if (playerT == null) playerT = level.player.transform;
        if (cam == null) { cam = playerT.GetComponentInChildren<Camera>(); if (cam == null) cam = Camera.main; }
        if (cam == null) return;

        if (caught)
        {
            caughtT += Time.unscaledDeltaTime;
            if (caughtT > 2.6f) Restart();
            return;
        }
        if (BackroomsPauseMenu.IsGamePaused) return;

        moved = false;
        float dt = Time.deltaTime;
        Vector3 flat = playerT.position - transform.position; flat.y = 0f;
        if (mode != Mode.Idle && mode != Mode.Chase) UpdateHunt(dt);   // keep it from drifting off to the far side of the map

        switch (mode)
        {
            case Mode.Idle:
                if (!holdIdle && Time.time - born > startDelay) mode = Mode.Wander;
                break;

            case Mode.Wander:
                if (CanSeePlayer(true)) { StartChase(); break; }
                Wander(dt);
                break;

            case Mode.Chase:
                UpdateChase(flat.magnitude, dt);
                break;

            case Mode.Search:
                if (CanSeePlayer(true)) { StartChase(); break; }
                if (!searchArrived)
                {
                    if (MoveToward(lastSeenPos, chaseSpeed * 0.55f, dt)) { searchArrived = true; modeTimer = 0f; }
                }
                else
                {
                    modeTimer += dt;                                    // stands still and looks around
                    if (modeTimer > 5f) { mode = Mode.Wander; hasWanderGoal = false; modeTimer = 0f; }
                }
                break;
        }

        if (moved && clip != null) clipTime += dt * Mathf.Clamp(curSpeed / clipNaturalSpeed, 0f, 2.5f);   // playback rate follows the walk speed
        if (!moved) curSpeed = Mathf.MoveTowards(curSpeed, 0f, 20f * dt);
        runBlend = Mathf.MoveTowards(runBlend, Mathf.Clamp01((curSpeed - 2.5f) / 3f), 4f * dt);
    }

    void StartChase()
    {
        mode = Mode.Chase;
        lostTimer = 0f;
        lastSeenPos = playerT.position;
    }

    void UpdateChase(float dist, float dt)
    {
        bool los = CanSeePlayer(false);
        if (los) { lastSeenPos = playerT.position; lostTimer = 0f; }
        else if (dist >= loseDistance)
        {
            lostTimer += dt;                                            // hidden AND far enough: it is losing you
            if (lostTimer >= 1.2f)
            {
                mode = Mode.Search; searchArrived = false; modeTimer = 0f; hasWanderGoal = false;
                return;
            }
        }
        else lostTimer = 0f;                                            // hidden but still close: it keeps tracking you

        MoveToward(playerT.position, chaseSpeed, dt);
        if (dist < catchDistance) Catch();
    }

    // ---------------------------------------------------------------- hunting (stay near the player)
    int playerPathDist = -1;            // walking distance (tiles) from the employee to the player, refreshed about once a second
    float distCheckAt, leashTimer, repickTimer;

    bool Hunting { get { return level != null && level.employeeHuntsPlayer; } }

    void UpdateHunt(float dt)
    {
        if (!Hunting) return;
        distCheckAt -= dt;
        if (distCheckAt <= 0f)
        {
            distCheckAt = 1f;
            playerPathDist = -1;
            var f = level.EmployeeDistanceField(level.WorldToTileXZ(playerT.position));
            Vector2Int t = level.WorldToTileXZ(transform.position);
            if (f != null && t.x >= 0 && t.y >= 0 && t.x < f.GetLength(0) && t.y < f.GetLength(1)) playerPathDist = f[t.x, t.y];
        }

        bool tooFar = playerPathDist < 0 || playerPathDist > level.employeeLeashTiles;
        leashTimer = tooFar ? leashTimer + dt : 0f;
        if (leashTimer < level.employeeLeashSeconds) return;

        // too far for too long: put it at a hidden spot near the player (never while the player can see it)
        leashTimer = level.employeeLeashSeconds * 0.5f;                  // if this fails, try again in a few seconds
        if (VisibleToPlayer()) return;
        Vector3 spot;
        if (!level.EmployeeRelocatePoint(playerT.position, cam, level.employeeRelocateMinTiles, level.employeeRelocateMaxTiles, out spot)) return;

        Vector3 look = playerT.position - spot; look.y = 0f;
        transform.position = new Vector3(spot.x, transform.position.y, spot.z);
        if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look);
        pathField = null; hasWanderGoal = false; modeTimer = 0f; leashTimer = 0f; distCheckAt = 0f;
        mode = Mode.Wander;
    }

    // true if the player's camera could currently see this entity (in the view cone and no wall in between)
    bool VisibleToPlayer()
    {
        Vector3 eye = head != null ? head.position : transform.position + Vector3.up * 1.6f * scale;
        Vector3 vp = cam.WorldToViewportPoint(eye);
        bool inView = vp.z > 0f && vp.x > -0.15f && vp.x < 1.15f && vp.y > -0.15f && vp.y < 1.15f;
        if (!inView) return false;
        return Clear(eye, cam.transform.position);
    }

    void Wander(float dt)
    {
        bool hunt = Hunting;
        if (!hasWanderGoal)
        {
            if (modeTimer > 0f) { modeTimer -= dt; return; }            // short pause between walks
            bool ok;
            if (hunt)   // patrol around the PLAYER, not around itself
                ok = level.EmployeeRandomPoint(playerT.position, level.employeeHuntMinTiles, level.employeeHuntMaxTiles, out wanderGoal)
                     || level.EmployeeRandomPoint(transform.position, 8, 40, out wanderGoal);
            else
                ok = level.EmployeeRandomPoint(transform.position, 8, 40, out wanderGoal);
            if (ok) { hasWanderGoal = true; repickTimer = 0f; }
            else modeTimer = 1f;
            return;
        }

        float spd = patrolSpeed;
        if (hunt)
        {
            repickTimer += dt;
            if (repickTimer > 8f) { hasWanderGoal = false; modeTimer = 0f; return; }   // the player has moved on: pick a new spot near them
            if (playerPathDist < 0 || playerPathDist > level.employeeHuntMaxTiles)
                spd = Mathf.Max(patrolSpeed, level.employeeCatchUpSpeed);              // far away: hurry back
        }
        if (MoveToward(wanderGoal, spd, dt)) { hasWanderGoal = false; modeTimer = hunt ? Random.Range(0.5f, 1.5f) : Random.Range(1f, 3f); }
    }

    // walks along the maze corridors toward 'goal'; returns true once it has arrived
    bool MoveToward(Vector3 goal, float spd, float dt)
    {
        Vector2Int gt = level.WorldToTileXZ(goal);
        repathAt -= dt;
        if (pathField == null || gt != pathGoal || repathAt <= 0f)
        {
            pathField = level.EmployeeDistanceField(gt);
            pathGoal = gt;
            repathAt = 0.5f;
        }

        Vector3 toGoal = goal - transform.position; toGoal.y = 0f;
        if (toGoal.magnitude < 0.6f) return true;

        Vector3 target = goal;
        Vector2Int t = level.WorldToTileXZ(transform.position);
        if (pathField != null && t != gt && t.x >= 0 && t.y >= 0 && t.x < pathField.GetLength(0) && t.y < pathField.GetLength(1))
        {
            int d = pathField[t.x, t.y];
            if (d > 0)
            {
                Vector2Int[] ds = { new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1) };
                foreach (var o in ds)
                {
                    int nx = t.x + o.x, nz = t.y + o.y;
                    if (nx < 0 || nz < 0 || nx >= pathField.GetLength(0) || nz >= pathField.GetLength(1)) continue;
                    if (pathField[nx, nz] == d - 1) { target = level.TileToWorldPos(nx, nz); break; }
                }
            }
        }

        Vector3 dir = target - transform.position; dir.y = 0f;
        float len = dir.magnitude;
        if (len < 0.01f) return false;

        curSpeed = Mathf.MoveTowards(curSpeed, spd, 18f * dt);
        float stepLen = Mathf.Min(curSpeed * dt, len);
        transform.position += dir / len * stepLen;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * dt);
        walkPhase += stepLen / (Mathf.Lerp(1.7f, 2.6f, runBlend) * scale) * Mathf.PI * 2f;   // longer strides when running
        walkBlend = Mathf.MoveTowards(walkBlend, 1f, 5f * dt);
        moved = true;
        return false;
    }

    // line of sight from its head to the player's eyes (or chest). useFov = must also be in front of it.
    bool CanSeePlayer(bool useFov)
    {
        Vector3 eye = head != null ? head.position : transform.position + Vector3.up * 1.6f * scale;
        Vector3 p0 = cam.transform.position;
        Vector3 to = p0 - eye;
        if (to.magnitude > sightRange) return false;
        if (useFov)
        {
            Vector3 f = to; f.y = 0f;
            if (f.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, f) > SightFov * 0.5f) return false;
        }
        return Clear(eye, p0) || Clear(eye, p0 - Vector3.up * 0.7f);
    }

    bool Clear(Vector3 from, Vector3 to)
    {
        if (Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            return hit.transform == playerT || hit.transform.IsChildOf(playerT);   // only the player's own collider is in the way
        return true;
    }

    // the head turns to look at the player while chasing, scans left/right while searching
    void LateUpdate()
    {
        if (!moved) walkBlend = Mathf.MoveTowards(walkBlend, 0f, 4f * Time.deltaTime);
        Animate();
        if (tie != null) tie.Step(Time.deltaTime);                   // after the body pose, before rendering
        if (head == null || head.parent == null) return;
        Quaternion rest = head.parent.rotation * headBase;

        float ty = 0f, tp = 0f;
        if (mode == Mode.Chase && cam != null && !caught)
        {
            Vector3 local = transform.InverseTransformDirection(cam.transform.position - head.position);
            float len = local.magnitude;
            if (len > 0.01f)
            {
                ty = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -110f, 110f);
                tp = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(local.y / len, -1f, 1f)) * Mathf.Rad2Deg, -45f, 45f);
            }
        }
        else if (mode == Mode.Search && searchArrived) ty = Mathf.Sin(Time.time * 1.3f) * 65f;

        yaw = Mathf.MoveTowardsAngle(yaw, ty, 300f * Time.deltaTime);
        pitch = Mathf.MoveTowardsAngle(pitch, tp, 300f * Time.deltaTime);
        Quaternion delta = transform.rotation * Quaternion.Euler(pitch, yaw, 0f) * Quaternion.Inverse(transform.rotation);
        head.rotation = delta * rest;
    }

    // ---------------------------------------------------------------- caught
    void Catch()
    {
        caught = true; caughtT = 0f;
        frozen.Clear();
        foreach (var mb in level.player.GetComponentsInChildren<MonoBehaviour>())
            if (mb != null && mb.enabled) { mb.enabled = false; frozen.Add(mb); }
    }

    void Restart()
    {
        foreach (var mb in frozen) if (mb != null) mb.enabled = true;
        frozen.Clear();
        caught = false;
        level.Generate();   // new level, new employee
    }

    void OnGUI()
    {
        if (!caught || Event.current.type != EventType.Repaint) return;
        float a = Mathf.Clamp01(caughtT / 0.5f);
        GUI.color = new Color(0f, 0f, 0f, a);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        style.fontSize = Mathf.Max(18, Screen.height / 22);
        style.normal.textColor = new Color(0.8f, 0.1f, 0.08f, Mathf.Clamp01((caughtT - 0.6f) / 0.6f));
        GUI.Label(new Rect(0, 0, Screen.width, Screen.height), "IT FOUND YOU", style);
    }
}
