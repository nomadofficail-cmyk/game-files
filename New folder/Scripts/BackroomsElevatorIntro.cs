using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  ELEVATOR START  -  the game begins inside a real elevator that is built into a wall of the office
//
//  * The elevator model (Resources/ElevatorModel/elevator.bytes, converted from simple_elevator_with_animation.glb)
//    is placed inside the wall tile chosen by BackroomsLevel0.PlanElevatorAlcove(). Wall tiles are empty space
//    behind the generated wall faces, so the cabin sits "inside the building". The hole in the wall around the
//    doors is closed with panels that use the level's own wall material.
//  * The player simply stands in the cabin with normal controls. Walls and doors are solid.
//  * Ride: motor hum, ceiling light. Near the end the light flickers, power cuts, the cabin stops.
//  * CHIME - lights come back - the doors (both pairs, with the model's own animation curve) slide open.
//  * When the player has walked away the doors slide shut behind them and the cabin goes dark.
//
//  While the doors are closed the level ambience is muted and the employee / peeking shadow / objective text wait.
//  Sounds are generated in code; assign clips on BackroomsLevel0 (Elevator Start section) to replace them.
// ============================================================================
public sealed class BackroomsElevatorIntro : MonoBehaviour
{
    // ---- model facts (cabin space, unscaled model units; +Z points out of the wall into the hall, door plane at Z = 0)
    const float HoleHalfW = 0.99f, HoleTop = 2.871f;           // opening in the wall the frame covers
    const float CabinCenterX = -0.04f;
    const float PlayerDepth = -1.9f;                            // where the player stands (distance behind the wall face)

    enum Phase { Prepare, Ride, Arriving, Chime, Opening, Open, Closing, Done }
    Phase phase = Phase.Prepare;

    BackroomsLevel0 level;
    Transform player;

    // settings (copied from the level)
    float rideSeconds, doorSeconds, volume, closeDistance, lightBase, lightRange, modelScale;
    bool closeBehind, facePlayer;
    Color lightColor;

    // placement
    Vector3 doorCenter;
    Quaternion cabinRot;
    float playerHeight = 1.1f;

    // parts
    Transform cabin, modelRoot;
    Light cabinLight;
    Material panelMat;          // ceiling light panel (flickers with the light)
    readonly List<Transform>[] doorParts = { null, new List<Transform>(), new List<Transform>(), new List<Transform>(), new List<Transform>() };
    readonly Vector3[] doorDisp = new Vector3[5];
    float[] openCurve;
    float modelOpenDur = 2.04f, modelInnerDelay = 0.375f, modelCloseLead = 0.417f;

    // audio
    AudioSource humSrc;
    AudioClip humClip, chimeClip, doorClip, arriveClip, powerClip;

    bool released;      // threats released (employee / shadow / objective text)
    bool worldHeld;     // ambience muted / threats held

    // timeline
    float clock;
    float openT, closeT;
    bool thudDone, powerDone, chimeDone, doorSoundDone;
    float nextFlicker;
    float lightMul = 1f;
    bool aborted;

    public bool IsRunning { get { return phase != Phase.Done && !aborted; } }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    // ================================================================== entry points
    public void Begin(BackroomsLevel0 lvl)
    {
        level = lvl;
        player = lvl.player;
        rideSeconds = Mathf.Max(3f, lvl.elevatorRideSeconds);
        doorSeconds = Mathf.Max(0.5f, lvl.elevatorDoorOpenSeconds);
        volume = lvl.elevatorVolume;
        closeBehind = lvl.elevatorCloseDoorsBehindPlayer;
        closeDistance = lvl.elevatorCloseDistance;
        lightColor = lvl.elevatorLightColor;
        lightBase = lvl.elevatorLightIntensity;
        lightRange = lvl.elevatorLightRange;
        modelScale = lvl.elevatorModelScale;
        facePlayer = lvl.elevatorFacePlayerToDoors;

        // no control is taken away from the player: only the level's ambience / enemies wait
        worldHeld = true;
        level.ElevatorMuteWorld(true);
        level.ElevatorHoldThreats(true);

        if (!level.ElevatorGetPlacement(out doorCenter, out cabinRot) || !BuildCabin())
        {
            Debug.LogWarning("Elevator start: could not build the elevator.");
            Abort();
            return;
        }
        BuildAudio();
        PlacePlayer();

        phase = Phase.Ride;
        clock = 0f;
        if (humSrc != null) { humSrc.volume = 0f; humSrc.Play(); }
        ApplyLight(1f);
    }

    /// <summary>Removes every hold right now (level is being regenerated / object destroyed).</summary>
    public void Abort()
    {
        if (aborted) return;
        aborted = true;
        ReleasePlayer();
        ReleaseWorld();
        phase = Phase.Done;
    }

    void OnDestroy()
    {
        if (!aborted)
        {
            ReleasePlayer();
            ReleaseWorld();
        }
    }

    // ================================================================== player
    void PlacePlayer()
    {
        var cc = player.GetComponentInChildren<CharacterController>();
        bool ccWas = cc != null && cc.enabled;
        if (ccWas) cc.enabled = false;

        Vector3 p = cabin.TransformPoint(new Vector3(CabinCenterX * modelScale, 0.02f, PlayerDepth * modelScale));
        player.position = new Vector3(p.x, doorCenter.y + playerHeight, p.z);
        if (facePlayer) player.rotation = Quaternion.Euler(0f, cabinRot.eulerAngles.y, 0f);

        if (ccWas) cc.enabled = true;
        Physics.SyncTransforms();
    }

    void ReleasePlayer()
    {
        if (released) return;
        released = true;
        if (level != null && level.isActiveAndEnabled) level.ElevatorHoldThreats(false);
        else RedExitDoor.ObjectiveHeld = false;
    }

    void ReleaseWorld()
    {
        if (!worldHeld) return;
        worldHeld = false;
        if (level != null) level.ElevatorMuteWorld(false);
    }

    // ================================================================== update
    void Update()
    {
        if (aborted || phase == Phase.Prepare || phase == Phase.Done) return;
        float dt = Time.deltaTime;

        if (phase == Phase.Ride || phase == Phase.Arriving || phase == Phase.Chime) clock += dt;

        float arriveAt = Mathf.Max(1f, rideSeconds - 3f);     // flicker / slow-down starts here

        switch (phase)
        {
            case Phase.Ride:
            {
                if (humSrc != null)
                {
                    humSrc.volume = volume * 0.55f * Smooth(clock / 2.5f);
                    humSrc.pitch = 1f + 0.015f * Mathf.Sin(clock * 0.7f);
                }
                lightMul = 1f - 0.06f * Mathf.PerlinNoise(clock * 1.7f, 3.3f);
                if (clock >= arriveAt) { phase = Phase.Arriving; nextFlicker = 0f; }
                break;
            }

            case Phase.Arriving:
            {
                float toGo = rideSeconds - clock;
                if (humSrc != null && !powerDone)
                {
                    float slow = Smooth(1f - toGo / 3f);
                    humSrc.pitch = Mathf.Lerp(1f, 0.62f, slow);
                    humSrc.volume = volume * 0.55f * Mathf.Lerp(1f, 0.7f, slow);
                }
                if (!powerDone)
                {
                    if (toGo <= 1.2f)
                    {
                        powerDone = true;
                        lightMul = 0f;
                        if (humSrc != null) humSrc.Stop();
                        Play(powerClip, 0.8f, 1f);
                    }
                    else if (Time.time >= nextFlicker)
                    {
                        float severity = Mathf.Clamp01(1f - toGo / 3f);
                        nextFlicker = Time.time + UnityEngine.Random.Range(0.04f, 0.28f);
                        lightMul = UnityEngine.Random.value < 0.25f + 0.5f * severity ? UnityEngine.Random.Range(0.05f, 0.3f) : UnityEngine.Random.Range(0.8f, 1f);
                    }
                }
                if (!thudDone && toGo <= 0.9f)
                {
                    thudDone = true;
                    Play(arriveClip, 1f, 1f);
                }
                if (clock >= rideSeconds) DoChime();
                break;
            }

            case Phase.Chime:
                lightMul = 1f;
                if (clock >= rideSeconds + 0.9f) StartOpening();
                break;

            case Phase.Opening:
            {
                openT += dt;
                AnimateDoors(openT, false);
                float total = doorSeconds * (1f + modelInnerDelay / modelOpenDur);
                if (!released && openT >= doorSeconds * 0.7f) ReleasePlayer();
                if (openT >= total)
                {
                    AnimateDoors(total, false);
                    phase = Phase.Open;
                }
                break;
            }

            case Phase.Open:
                lightMul = 1f - 0.04f * Mathf.PerlinNoise(Time.time * 1.3f, 9.1f);
                if (closeBehind && released && cabin != null && player != null)
                {
                    float d = Vector3.Distance(player.position, cabin.position);
                    if (d > closeDistance)
                    {
                        phase = Phase.Closing;
                        closeT = 0f;
                        Play(doorClip, 0.9f, DoorPitch());
                    }
                }
                break;

            case Phase.Closing:
            {
                closeT += dt;
                float total = doorSeconds * (1f + modelCloseLead / modelOpenDur);
                AnimateDoors(closeT, true);
                if (closeT >= total)
                {
                    AnimateDoors(total, true);
                    // lights die with a short flicker, then the cabin is dark and silent
                    float k = closeT - total;
                    lightMul = Mathf.Clamp01(1f - k / 0.9f);
                    if (UnityEngine.Random.value < 0.4f) lightMul *= 0.3f;
                    if (k >= 0.9f)
                    {
                        lightMul = 0f;
                        ApplyLight(0f);
                        phase = Phase.Done;
                        enabled = false;
                        return;
                    }
                }
                break;
            }
        }

        ApplyLight(lightMul);
    }

    // ================================================================== events
    void DoChime()
    {
        if (chimeDone) return;
        chimeDone = true;
        phase = Phase.Chime;
        lightMul = 1f;
        Play(chimeClip, 1f, 1f);
    }

    void StartOpening()
    {
        phase = Phase.Opening;
        openT = 0f;
        if (!doorSoundDone) { doorSoundDone = true; Play(doorClip, 0.9f, DoorPitch()); }
        ReleaseWorld();     // the office ambience rushes in as the doors move
    }

    float DoorPitch()
    {
        return doorClip != null && doorClip.length > 0.1f ? Mathf.Clamp(doorClip.length * 0.9f / doorSeconds, 0.6f, 1.6f) : 1f;
    }

    // ------------------------------------------------------------------ door animation
    // The model animates 4 door leaves: outside pair (1 left, 2 right) and cabin pair (3 left, 4 right).
    // The outside pair starts first when opening; the cabin pair starts closing first. Curve: the model's own.
    float Curve(float u)
    {
        if (openCurve == null || openCurve.Length < 2) return Smooth(u);
        u = Mathf.Clamp01(u);
        float f = u * (openCurve.Length - 1);
        int i = Mathf.Min(openCurve.Length - 2, (int)f);
        return Mathf.Lerp(openCurve[i], openCurve[i + 1], f - i);
    }

    void AnimateDoors(float t, bool closing)
    {
        float k = doorSeconds / modelOpenDur;
        float innerShift = modelInnerDelay * k;
        float closeShift = modelCloseLead * k;
        float outer, inner;
        if (!closing)
        {
            outer = Curve(t / doorSeconds);
            inner = Curve((t - innerShift) / doorSeconds);
        }
        else
        {
            // the cabin pair closes first, the hall pair 0.4 s later
            inner = 1f - Curve(t / doorSeconds);
            outer = 1f - Curve((t - closeShift) / doorSeconds);
        }
        SetDoorPair(1, outer);
        SetDoorPair(2, outer);
        SetDoorPair(3, inner);
        SetDoorPair(4, inner);
    }

    void SetDoorPair(int id, float p)
    {
        var list = doorParts[id];
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null) list[i].localPosition = doorDisp[id] * p;
    }

    // ================================================================== light
    static void SetGlow(Material m, Color c, float brightness)
    {
        if (m == null) return;
        if (BackroomsRP.IsHDRP) BackroomsRP.SetEmission(m, c, brightness);
        else
        {
            BackroomsRP.SetBaseColor(m, c * brightness);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c * brightness);
        }
    }

    float lastAppliedLight = -1f;
    void ApplyLight(float mul)
    {
        mul = Mathf.Clamp01(mul);
        if (Mathf.Abs(mul - lastAppliedLight) < 0.002f) return;
        lastAppliedLight = mul;
        if (cabinLight != null)
        {
            BackroomsRP.SetLightIntensity(cabinLight, lightBase * mul);
            cabinLight.enabled = mul > 0.01f;
        }
        SetGlow(panelMat, lightColor, mul);
    }

    // ================================================================== audio
    void BuildAudio()
    {
        humClip = level.elevatorHumClip != null ? level.elevatorHumClip : ElevatorSynth.Hum();
        chimeClip = level.elevatorChimeClip != null ? level.elevatorChimeClip : ElevatorSynth.Chime();
        doorClip = level.elevatorDoorClip != null ? level.elevatorDoorClip : ElevatorSynth.DoorSlide();
        arriveClip = level.elevatorArriveClip != null ? level.elevatorArriveClip : ElevatorSynth.Thud();
        powerClip = ElevatorSynth.PowerDown();

        var go = new GameObject("ElevatorHum");
        go.transform.SetParent(cabin, false);
        go.transform.localPosition = new Vector3(0f, 1.2f, -1.5f * modelScale);
        humSrc = go.AddComponent<AudioSource>();
        humSrc.playOnAwake = false;
        humSrc.loop = true;
        humSrc.spatialBlend = 0f;
        humSrc.clip = humClip;
        humSrc.volume = 0f;
    }

    void Play(AudioClip clip, float vol, float pitch)
    {
        if (clip == null) return;
        var go = new GameObject("ElevatorSfx");
        go.transform.SetParent(cabin != null ? cabin : transform, false);
        go.transform.localPosition = new Vector3(0f, 1.2f, -1.5f * modelScale);
        var src = go.AddComponent<AudioSource>();
        src.spatialBlend = 0f;
        src.pitch = pitch;
        src.volume = Mathf.Clamp01(vol * volume);
        src.clip = clip;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(0.1f, Mathf.Abs(pitch)) + 0.5f);
    }

    // ================================================================== geometry
    static Material Lit(string name, Color color, float smooth, float metallic)
    {
        var m = BackroomsRP.CreateLit(name);
        BackroomsRP.SetBaseColor(m, color);
        BackroomsRP.SetSmoothness(m, smooth);
        BackroomsRP.SetMetallic(m, metallic);
        return m;
    }

    sealed class PartData
    {
        public string name;
        public int mat, anim;
        public Vector3 disp;
        public Vector3[] pos, nor;
        public Vector2[] uv;
        public int[] idx;
    }

    static float[] ReadFloats(BinaryReader r, int count)
    {
        var bytes = r.ReadBytes(count * 4);
        var f = new float[count];
        Buffer.BlockCopy(bytes, 0, f, 0, bytes.Length);
        return f;
    }

    List<PartData> LoadModel()
    {
        var ta = Resources.Load<TextAsset>("ElevatorModel/elevator");
        if (ta == null) { Debug.LogError("Elevator start: Resources/ElevatorModel/elevator.bytes not found."); return null; }
        var parts = new List<PartData>();
        using (var r = new BinaryReader(new MemoryStream(ta.bytes)))
        {
            if (new string(r.ReadChars(4)) != "ELV1") { Debug.LogError("Elevator start: bad model file."); return null; }
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var p = new PartData();
                p.name = r.ReadString();
                p.mat = r.ReadByte();
                p.anim = r.ReadByte();
                p.disp = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                int vc = r.ReadInt32(), ic = r.ReadInt32();
                var f = ReadFloats(r, vc * 3);
                p.pos = new Vector3[vc];
                for (int k = 0; k < vc; k++) p.pos[k] = new Vector3(f[k * 3], f[k * 3 + 1], f[k * 3 + 2]);
                f = ReadFloats(r, vc * 3);
                p.nor = new Vector3[vc];
                for (int k = 0; k < vc; k++) p.nor[k] = new Vector3(f[k * 3], f[k * 3 + 1], f[k * 3 + 2]);
                f = ReadFloats(r, vc * 2);
                p.uv = new Vector2[vc];
                for (int k = 0; k < vc; k++) p.uv[k] = new Vector2(f[k * 2], f[k * 2 + 1]);
                var ib = r.ReadBytes(ic * 4);
                p.idx = new int[ic];
                Buffer.BlockCopy(ib, 0, p.idx, 0, ib.Length);
                parts.Add(p);
            }
            int cn = r.ReadInt32();
            openCurve = ReadFloats(r, cn);
            modelOpenDur = r.ReadSingle();
            modelInnerDelay = r.ReadSingle();
            modelCloseLead = r.ReadSingle();
        }
        return parts;
    }

    void AddBoxCollider(string name, float x0, float x1, float y0, float y1, float z0, float z1)
    {
        var g = new GameObject(name);
        g.transform.SetParent(modelRoot, false);
        var c = g.AddComponent<BoxCollider>();
        c.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
        c.size = new Vector3(x1 - x0, y1 - y0, z1 - z0);
    }

    bool BuildCabin()
    {
        var parts = LoadModel();
        if (parts == null) return false;

        var root = new GameObject("Elevator_InWall");
        root.transform.SetParent(transform, false);
        root.transform.SetPositionAndRotation(doorCenter, cabinRot);
        cabin = root.transform;

        var mm = new GameObject("Model");
        mm.transform.SetParent(cabin, false);
        mm.transform.localScale = Vector3.one * modelScale;
        modelRoot = mm.transform;

        // ---- materials (flat colours: the level is lit by a few lights, no reflections)
        panelMat = BackroomsRP.CreateUnlit(lightColor, 1f, "Elevator_LightPanel");
        var matMetal = Lit("Elevator_Metal", new Color(0.60f, 0.60f, 0.58f), 0.40f, 0.20f);
        var matDark = Lit("Elevator_DarkMetal", new Color(0.08f, 0.08f, 0.08f), 0.35f, 0.30f);
        var matMirror = Lit("Elevator_Mirror", new Color(0.78f, 0.80f, 0.80f), 0.95f, 0.50f);
        var matButtons = Lit("Elevator_Buttons", Color.white, 0.30f, 0f);
        var tex = Resources.Load<Texture2D>("ElevatorModel/ElevatorButtons");
        if (tex != null) BackroomsRP.SetBaseTexture(matButtons, tex);
        var matHall = BackroomsRP.CreateUnlit(new Color(1f, 0.62f, 0.2f), 0.5f, "Elevator_HallLight");
        Material[] byId = { matMetal, matMetal, panelMat, matButtons, matDark, matMirror, matHall };

        // ---- model parts (already in cabin space; door leaves are moved by AnimateDoors)
        foreach (var p in parts)
        {
            var g = new GameObject(p.name);
            g.transform.SetParent(modelRoot, false);
            var mesh = new Mesh { name = p.name };
            mesh.vertices = p.pos;
            mesh.normals = p.nor;
            mesh.uv = p.uv;
            mesh.triangles = p.idx;
            mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = byId[Mathf.Clamp(p.mat, 0, byId.Length - 1)];
            if (p.mat == 2 || p.mat == 6) { mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; }

            if (p.anim > 0)
            {
                doorParts[p.anim].Add(g.transform);
                doorDisp[p.anim] = p.disp;
                var bc = g.AddComponent<BoxCollider>();   // the closed door is solid; the collider travels with the leaf
                bc.center = mesh.bounds.center;
                bc.size = mesh.bounds.size;
            }
        }

        // ---- solid shell (simple boxes: the model has no colliders). Cabin space, unscaled.
        AddBoxCollider("Col_Floor", -1.70f, 1.55f, -0.30f, 0.012f, -3.06f, 0.0f);
        AddBoxCollider("Col_Back", -1.72f, 1.65f, 0f, 4.3f, -3.115f, -2.80f);
        AddBoxCollider("Col_Left", -1.72f, -1.425f, 0f, 4.3f, -3.115f, -0.184f);
        AddBoxCollider("Col_Right", 1.345f, 1.65f, 0f, 4.3f, -3.115f, -0.184f);
        AddBoxCollider("Col_Ceiling", -1.72f, 1.65f, 3.93f, 4.3f, -3.115f, -0.184f);
        AddBoxCollider("Col_FrontL", -1.72f, -0.80f, 0f, 4.3f, -0.304f, -0.184f);
        AddBoxCollider("Col_FrontR", 0.80f, 1.65f, 0f, 4.3f, -0.304f, -0.184f);
        AddBoxCollider("Col_Header", -0.80f, 0.80f, 2.85f, 4.3f, -0.304f, -0.184f);

        BuildSill(matMetal);
        BuildWallPanels();

        // ---- cabin light (inside, under the ceiling panel)
        var lg = new GameObject("CabinLight");
        lg.transform.SetParent(modelRoot, false);
        lg.transform.localPosition = new Vector3(CabinCenterX, 3.45f, -1.5f);
        cabinLight = lg.AddComponent<Light>();
        cabinLight.type = LightType.Point;
        BackroomsRP.InitLight(cabinLight);
        cabinLight.color = lightColor;
        cabinLight.range = lightRange;
        cabinLight.shadows = LightShadows.Soft;
        BackroomsRP.SetLightIntensity(cabinLight, lightBase);

        for (int i = 1; i <= 4; i++) AnimateDoors(0f, false);
        return true;
    }

    // The model has no floor between the cabin floor (its front edge is at z = -0.193) and the hall floor
    // (z = 0): with the doors open you look straight down into the void under the elevator. This is the
    // metal threshold plate that closes that hole. Cabin space, unscaled model units.
    void BuildSill(Material mat)
    {
        const float x0 = -0.900f, x1 = 0.880f;      // the doorway, tucked a few mm into the frame jambs
        const float y0 = -0.020f, y1 = 0.017f;      // top sits a hair above the cabin floor (0.015), so nothing z-fights
        const float z0 = -0.260f, z1 = 0.093f;      // from under the cabin doors to the front of the frame

        var g = new GameObject("Sill");
        g.transform.SetParent(modelRoot, false);

        var mesh = new Mesh { name = "ElevatorSill" };
        mesh.vertices = new[]
        {
            // top (normal +Y)
            new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1),
            // front (normal +Z)
            new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1),
        };
        mesh.normals = new[]
        {
            Vector3.up, Vector3.up, Vector3.up, Vector3.up,
            Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
        };
        mesh.uv = new Vector2[8];
        mesh.triangles = new[] { 0, 3, 2, 0, 2, 1, 4, 5, 6, 4, 6, 7 };
        mesh.RecalculateBounds();
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    // Wall around the doors: the generator removed its wall face for this tile edge, so three panels
    // (left, right, above) with the level's wall material close the rest of the 3 m x 3 m face.
    void BuildWallPanels()
    {
        float ts = level.tileSize, wh = level.wallHeight, hs = ts * 0.5f;
        float holeHalf = HoleHalfW * modelScale, holeTop = HoleTop * modelScale;
        var wallMat = level.ElevatorWallMaterial;
        if (wallMat == null) wallMat = Lit("Elevator_WallFallback", new Color(0.75f, 0.7f, 0.5f), 0.1f, 0f);

        var pr = new GameObject("WallPanels");
        pr.transform.SetParent(cabin, false);

        WallQuad(pr.transform, wallMat, -hs, -holeHalf, 0f, wh, ts, wh);                // left of the doors
        WallQuad(pr.transform, wallMat, holeHalf, hs, 0f, wh, ts, wh);                  // right of the doors
        WallQuad(pr.transform, wallMat, -holeHalf, holeHalf, holeTop, wh, ts, wh);     // above the doors

        // thin solid slabs behind the faces (the generated wall face itself is only a collider quad)
        PanelCollider(pr.transform, -hs, -holeHalf, 0f, wh);
        PanelCollider(pr.transform, holeHalf, hs, 0f, wh);
        PanelCollider(pr.transform, -holeHalf, holeHalf, holeTop, wh);
    }

    static void PanelCollider(Transform parent, float x0, float x1, float y0, float y1)
    {
        var g = new GameObject("PanelCollider");
        g.transform.SetParent(parent, false);
        var c = g.AddComponent<BoxCollider>();
        c.center = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, -0.1f);
        c.size = new Vector3(x1 - x0, y1 - y0, 0.2f);
    }

    static void WallQuad(Transform parent, Material mat, float x0, float x1, float y0, float y1, float ts, float wh)
    {
        var g = new GameObject("WallPanel");
        g.transform.SetParent(parent, false);
        float hs = ts * 0.5f;
        // clockwise when seen from the hall (+Z looking toward -Z): bottom-left is the larger X
        var v = new[] { new Vector3(x1, y0, 0f), new Vector3(x1, y1, 0f), new Vector3(x0, y1, 0f), new Vector3(x0, y0, 0f) };
        var uv = new Vector2[4];
        for (int i = 0; i < 4; i++) uv[i] = new Vector2((v[i].x + hs) / ts, v[i].y / wh);
        var mesh = new Mesh { name = "ElevatorWallPanel" };
        mesh.vertices = v;
        mesh.uv = uv;
        mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }
}

// ============================================================================
//  Procedural elevator sounds (no audio files needed).
// ============================================================================
static class ElevatorSynth
{
    const int SR = 44100;

    static AudioClip Make(string name, float[] d)
    {
        var c = AudioClip.Create(name, d.Length, 1, SR, false);
        c.SetData(d, 0);
        return c;
    }

    static void Normalize(float[] d, float peak)
    {
        float m = 0.0001f;
        for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
        float g = peak / m;
        for (int i = 0; i < d.Length; i++) d[i] *= g;
    }

    // 2 s seamless loop: every partial has a whole number of cycles inside the clip
    public static AudioClip Hum()
    {
        int n = SR * 2;
        var d = new float[n];
        var rnd = new System.Random(11);
        const int extra = 20;
        var f = new float[extra]; var ph = new float[extra]; var am = new float[extra];
        for (int i = 0; i < extra; i++)
        {
            f[i] = (60 + rnd.Next(0, 700)) * 0.5f;                    // 30..380 Hz in 0.5 Hz steps
            ph[i] = (float)rnd.NextDouble() * Mathf.PI * 2f;
            am[i] = 0.012f + (float)rnd.NextDouble() * 0.012f;
        }
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float s = 0.34f * Mathf.Sin(2f * Mathf.PI * 55f * t)
                    + 0.18f * Mathf.Sin(2f * Mathf.PI * 110f * t + 0.8f)
                    + 0.07f * Mathf.Sin(2f * Mathf.PI * 165f * t + 1.9f)
                    + 0.03f * Mathf.Sin(2f * Mathf.PI * 330f * t + 0.4f);
            for (int k = 0; k < extra; k++) s += am[k] * Mathf.Sin(2f * Mathf.PI * f[k] * t + ph[k]);
            s *= 1f + 0.12f * Mathf.Sin(2f * Mathf.PI * 6f * t);       // slow motor wobble
            d[i] = s;
        }
        Normalize(d, 0.6f);
        return Make("Elevator_Hum", d);
    }

    // classic elevator "ding"
    public static AudioClip Chime()
    {
        int n = (int)(SR * 2.4f);
        var d = new float[n];
        const float f0 = 1046.5f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float attack = Mathf.Min(1f, t / 0.004f);
            float s = Mathf.Sin(2f * Mathf.PI * f0 * t) * Mathf.Exp(-t * 2.3f)
                    + 0.45f * Mathf.Sin(2f * Mathf.PI * f0 * 2f * t) * Mathf.Exp(-t * 3.8f)
                    + 0.22f * Mathf.Sin(2f * Mathf.PI * f0 * 3f * t + 0.3f) * Mathf.Exp(-t * 5.5f)
                    + 0.12f * Mathf.Sin(2f * Mathf.PI * f0 * 2.76f * t) * Mathf.Exp(-t * 7f);
            d[i] = s * attack;
        }
        Normalize(d, 0.75f);
        return Make("Elevator_Chime", d);
    }

    // doors sliding: latch clunk, motor whine + rubbery whoosh, soft stop
    public static AudioClip DoorSlide()
    {
        float len = 3.0f;
        int n = (int)(SR * len);
        var d = new float[n];
        var rnd = new System.Random(5);
        float lp = 0f, lp2 = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float u = Mathf.Clamp01((t - 0.18f) / (len - 0.5f));            // 0..1 over the movement
            float env = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.7f) * (t > 0.18f && t < len - 0.3f ? 1f : 0f);
            float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
            lp += (white - lp) * Mathf.Lerp(0.02f, 0.09f, Mathf.Sin(Mathf.PI * u));
            lp2 += (lp - lp2) * 0.25f;
            float freq = 92f + 38f * Mathf.Sin(Mathf.PI * u);
            phase += 2f * Mathf.PI * freq / SR;
            float motor = Mathf.Sin(phase) * 0.08f + Mathf.Sin(phase * 2f) * 0.03f;
            float s = (lp2 * 1.6f + motor) * env;
            // latch clunk at the start and a soft bump at the end
            if (t < 0.25f) s += Mathf.Sin(2f * Mathf.PI * 68f * t) * Mathf.Exp(-t * 26f) * 0.7f;
            float te = t - (len - 0.3f);
            if (te > 0f && te < 0.3f) s += Mathf.Sin(2f * Mathf.PI * 58f * te) * Mathf.Exp(-te * 22f) * 0.45f;
            d[i] = s;
        }
        Normalize(d, 0.7f);
        return Make("Elevator_Door", d);
    }

    // the cabin stops
    public static AudioClip Thud()
    {
        int n = (int)(SR * 0.9f);
        var d = new float[n];
        var rnd = new System.Random(3);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            lp += ((float)(rnd.NextDouble() * 2.0 - 1.0) - lp) * 0.06f;
            float s = Mathf.Sin(2f * Mathf.PI * 48f * t) * Mathf.Exp(-t * 7f) * 0.9f
                    + Mathf.Sin(2f * Mathf.PI * 92f * t) * Mathf.Exp(-t * 12f) * 0.3f
                    + lp * Mathf.Exp(-t * 18f) * 0.6f;
            d[i] = s;
        }
        Normalize(d, 0.9f);
        return Make("Elevator_Thud", d);
    }

    // lights / motor losing power
    public static AudioClip PowerDown()
    {
        int n = (int)(SR * 0.7f);
        var d = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float freq = Mathf.Lerp(420f, 38f, Mathf.Clamp01(t / 0.6f));
            phase += 2f * Mathf.PI * freq / SR;
            d[i] = (Mathf.Sin(phase) * 0.6f + Mathf.Sin(phase * 0.5f) * 0.4f) * Mathf.Exp(-t * 4.5f) * Mathf.Min(1f, t / 0.01f);
        }
        Normalize(d, 0.5f);
        return Make("Elevator_PowerDown", d);
    }
}
