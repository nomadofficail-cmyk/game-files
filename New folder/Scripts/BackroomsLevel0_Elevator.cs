using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  BackroomsLevel0 - ELEVATOR START
//  The game begins inside a real elevator (Assets/Resources/ElevatorModel/elevator.bytes, converted from
//  simple_elevator_with_animation.glb). The elevator is built INTO a wall of the office:
//
//    1. PlanElevatorAlcove() (called from Generate() before the chunks are built) picks an open tile whose
//       neighbour on one side is a wall tile, and removes the generated wall face between them (openEdges).
//    2. BackroomsElevatorIntro builds the elevator model inside the wall tile (wall tiles are empty space behind
//       the wall faces), closes the hole with wall panels, and puts the player in the cabin.
//
//  Hooks (all in BackroomsLevel0.cs):
//    Generate()   -> ClearElevatorIntro() at the top, PlanElevatorAlcove() after PickSpawnTile(),
//                    BeginElevatorIntro() at the very end
//    Start()      -> BeginElevatorIntro() (only warns when the level was generated in the editor)
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Elevator Start (gameplay begins inside an elevator)")]
    [Tooltip("Start the game inside an elevator (normal gameplay: walk and look around). After ~20 s it chimes and the doors open onto the office.")]
    public bool playElevatorIntro = true;
    [Tooltip("Only play it when the game starts. Levels generated later (play again after the red door) skip it.")]
    public bool elevatorIntroOnlyOnce = true;
    [Tooltip("Seconds from the start of the game until the elevator chimes and opens.")]
    [Min(1f)] public float elevatorRideSeconds = 20f;
    [Tooltip("Size of the elevator model. 0.75 makes the cabin 2.2 m wide and just under the 3 m ceiling.")]
    [Range(0.5f, 0.95f)] public float elevatorModelScale = 0.75f;
    [Tooltip("The player starts the game looking at the elevator doors.")]
    public bool elevatorFacePlayerToDoors = true;
    [Tooltip("How long the doors take to slide open.")]
    [Range(0.5f, 6f)] public float elevatorDoorOpenSeconds = 2.4f;
    [Tooltip("When the player walks away from the elevator the doors slide shut behind them and the lights go out.")]
    public bool elevatorCloseDoorsBehindPlayer = true;
    [Tooltip("Distance (m) from the cabin at which the doors close behind the player.")]
    [Range(3f, 15f)] public float elevatorCloseDistance = 5.5f;
    public Color elevatorLightColor = new Color(1f, 0.93f, 0.76f, 1f);
    [Range(0f, 3f)] public float elevatorLightIntensity = 1.1f;
    [Range(2f, 12f)] public float elevatorLightRange = 5f;
    [Range(0f, 1f)] public float elevatorVolume = 0.8f;
    [Tooltip("Optional. Leave empty to use the built-in generated sounds. Loop of the elevator motor.")]
    public AudioClip elevatorHumClip;
    [Tooltip("Optional. The chime when the elevator arrives (leave empty for the built-in 'ding').")]
    public AudioClip elevatorChimeClip;
    [Tooltip("Optional. Door sliding sound (leave empty for the built-in one).")]
    public AudioClip elevatorDoorClip;
    [Tooltip("Optional. Thud when the cabin stops (leave empty for the built-in one).")]
    public AudioClip elevatorArriveClip;

    bool elevatorIntroPlayed;
    BackroomsElevatorIntro activeElevatorIntro;

    public bool ElevatorIntroActive { get { return activeElevatorIntro != null && activeElevatorIntro.IsRunning; } }

    // ------------------------------------------------------------------ lifecycle
    void BeginElevatorIntro()
    {
        if (!Application.isPlaying || !playElevatorIntro || player == null) return;
        if (elevatorIntroOnlyOnce && elevatorIntroPlayed) return;
        if (activeElevatorIntro != null) return;
        if (!elevatorAlcove.valid)
        {
            Debug.LogWarning("Elevator start skipped: it is built into a wall while the level is generated, so the level must be generated " +
                             "at runtime (Generate On Start / Generate()), and the map needs a hall tile with a wall behind it.");
            return;
        }
        elevatorIntroPlayed = true;

        // NOT a child of the level: the FOV culling manager caches renderer bounds and would hide
        // the sliding doors for good. Outside the level root nothing culls the cabin.
        var go = new GameObject("Backrooms_ElevatorIntro");
        activeElevatorIntro = go.AddComponent<BackroomsElevatorIntro>();
        activeElevatorIntro.Begin(this);
    }

    // Called at the top of Generate(): the old level (and its elevator) is going away.
    void ClearElevatorIntro()
    {
        if (activeElevatorIntro == null) return;
        activeElevatorIntro.Abort();
        if (Application.isPlaying) Destroy(activeElevatorIntro.gameObject);
        else DestroyImmediate(activeElevatorIntro.gameObject);
        activeElevatorIntro = null;
    }

    // ------------------------------------------------------------------ holding the world still
    /// <summary>Silences the level ambience (hold = true) or fades it back in (hold = false).</summary>
    public void ElevatorMuteWorld(bool hold)
    {
        if (ambientSource) ambientSource.mute = hold;
        for (int i = 0; i < zoneAmbientSources.Count; i++)
            if (zoneAmbientSources[i]) zoneAmbientSources[i].mute = hold;
        SetWindowRainAudioMuted(hold);   // the rain at the windows is part of the world too

        if (!hold && ambientSource && isActiveAndEnabled)
        {
            ambientSource.volume = 0f;
            StartCoroutine(FadeAmbientIn());
        }
    }

    /// <summary>Keeps everything that could bother the player (employee, peeking shadow, objective text) quiet while hold = true.</summary>
    public void ElevatorHoldThreats(bool hold)
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            var c = transform.GetChild(i);
            if (c.name == "Peeking_Shadow_Encounter") c.gameObject.SetActive(!hold);
        }

        RedExitDoor.ObjectiveHeld = hold;

        foreach (var e in FindObjectsByType<BackroomsEmployee>(FindObjectsSortMode.None))
        {
            if (e == null || e.Level != this) continue;
            if (hold) e.HoldIdle(); else e.ReleaseHold();
        }
    }

    // ------------------------------------------------------------------ placement
    struct ElevatorAlcove { public bool valid; public Vector2Int hall, wall; public int dir; }
    ElevatorAlcove elevatorAlcove;

    /// <summary>Generated wall material, so the panels around the elevator doors look exactly like the walls.</summary>
    public Material ElevatorWallMaterial { get { return mats != null && mats.Length > 0 ? mats[0] : null; } }

    // Called from Generate() after PickSpawnTile() and BEFORE BuildChunks().
    // Finds a hall tile (T) with a wall tile (W) behind it. The generated wall face between them is removed;
    // the elevator is built into W. Wall tiles are not meshed by the generator (only the faces of open tiles are),
    // so the space inside W is empty and the cabin hides there.
    void PlanElevatorAlcove()
    {
        elevatorAlcove = default(ElevatorAlcove);
        if (!Application.isPlaying || !playElevatorIntro || player == null) return;
        if (elevatorIntroOnlyOnce && elevatorIntroPlayed) return;
        if (map == null || mainRegionTiles.Count == 0) return;
        if (Resources.Load<TextAsset>("ElevatorModel/elevator") == null)
        {
            Debug.LogError("Elevator start: Assets/Resources/ElevatorModel/elevator.bytes is missing.");
            return;
        }

        float bestScore = float.MinValue;
        foreach (var t in mainRegionTiles)
        {
            if (map[t.x, t.y] != 0 || occupied[t.x, t.y]) continue;
            if (IsReplacedTile(t.x, t.y) || IsOriginalHallGalleryTile(t.x, t.y)) continue;

            for (int d = 0; d < 4; d++)
            {
                int wx = t.x + Dirs[d].x, wz = t.y + Dirs[d].y;
                if (wx < 2 || wz < 2 || wx > width - 3 || wz > height - 3) continue;
                if (map[wx, wz] != 1 || protectedTile[wx, wz]) continue;
                if (IsReplacedTile(wx, wz) || IsOriginalHallGalleryTile(wx, wz)) continue;

                // the doors open toward -Dirs[d]: that side must be open floor for at least two tiles
                int fx = t.x - Dirs[d].x, fz = t.y - Dirs[d].y;
                int gx = fx - Dirs[d].x, gz = fz - Dirs[d].y;
                if (IsWall(fx, fz) || IsWall(gx, gz)) continue;
                if (occupied[fx, fz]) continue;
                // the hall tile T itself must have free floor on its sides too (not a door / pier / desk)
                // wall tile W: prefer solid wall mass around it (the elevator "sits in the building")
                int solid = 0;
                for (int k = 0; k < 4; k++)
                {
                    if (k == (d + 2) % 4) continue;   // that is the hall tile
                    if (IsWall(wx + Dirs[k].x, wz + Dirs[k].y)) solid++;
                }
                if (solid < 2) continue;

                float dist = Vector2Int.Distance(t, spawn);
                float score = solid * 10f - dist * 0.25f;
                if (score > bestScore)
                {
                    bestScore = score;
                    elevatorAlcove = new ElevatorAlcove { valid = true, hall = t, wall = new Vector2Int(wx, wz), dir = d };
                }
            }
        }

        if (!elevatorAlcove.valid) return;

        openEdges.Add(EdgeKey(elevatorAlcove.hall.x, elevatorAlcove.hall.y, elevatorAlcove.dir));   // no generated wall face here
        occupied[elevatorAlcove.hall.x, elevatorAlcove.hall.y] = true;
        occupied[elevatorAlcove.wall.x, elevatorAlcove.wall.y] = true;
        spawn = elevatorAlcove.hall;   // the level starts at the elevator
    }

    /// <summary>World position of the middle of the wall face (floor level) that holds the elevator doors, and the
    /// rotation whose +Z points out of the wall into the hall.</summary>
    public bool ElevatorGetPlacement(out Vector3 doorCenterWorld, out Quaternion rot)
    {
        doorCenterWorld = Vector3.zero;
        rot = Quaternion.identity;
        if (!elevatorAlcove.valid) return false;
        Vector3 dirVec = new Vector3(Dirs[elevatorAlcove.dir].x, 0f, Dirs[elevatorAlcove.dir].y);
        doorCenterWorld = transform.TransformPoint(TileCenter(elevatorAlcove.hall.x, elevatorAlcove.hall.y) + dirVec * (tileSize * 0.5f));
        rot = transform.rotation * Quaternion.LookRotation(-dirVec, Vector3.up);
        return true;
    }
}
