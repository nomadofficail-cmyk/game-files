using UnityEngine;

/// <summary>
/// Shadow figure that stands at a wall corner and stares at the player.
/// - Slides out from behind the wall to the exact corner vertex (peekPosition).
/// - Once there, it stands upright ON the corner surface, rotating to face the player.
/// - When the player looks directly at it, it freezes briefly then slides back.
/// </summary>
public sealed class BackroomsShadowFigure : MonoBehaviour
{
    // ---- references ------------------------------------------------
    Transform player;
    Camera    playerCamera;

    // ---- world-space anchors ---------------------------------------
    // cornerPivot  : exact geometric inner-corner vertex of the wall L-shape
    // hidePosition : deep inside the wall (not visible)
    // peekPosition : right on the corner surface (visible, staring at player)
    Vector3    cornerPivot;
    Vector3    hidePosition;
    Vector3    peekPosition;
    Quaternion peekRotation;   // look straight at player, upright
    Quaternion hideRotation;   // face along the wall when retreating

    // ---- state -----------------------------------------------------
    float peekProgress     = 0f;
    bool  isRetracting     = false;
    bool  hasSeenPlayer    = false;
    float timeSpentPeeking = 0f;
    float seenHoldTimer    = 0f;

    // ---- tuning ----------------------------------------------------
    const float PEEK_SPEED         = 2.8f;
    const float RETRACT_SPEED      = 9.0f;
    const float RETRACT_BOOST      = 1.8f;   // multiplier after being spotted
    const float MAX_PEEK_TIME      = 7.0f;
    const float SEEN_HOLD          = 0.45f;  // freeze duration before retreating
    const float SEEN_THRESHOLD     = 0.30f;  // peekProgress must exceed this
    const float CAM_FOV_HALF       = 55f;

    // ================================================================
    //  Public API
    // ================================================================

    /// <param name="corner">
    ///   Geometric inner-corner vertex of the wall L-shape in world space.
    ///   This is where the shadow stands when fully peeked.
    /// </param>
    /// <param name="wallDir">
    ///   Direction from <paramref name="corner"/> INTO the wall mass
    ///   (along the perpendicular wall segment, the "back" of the L).
    ///   The shadow retreats in this direction when hiding.
    /// </param>
    /// <param name="openingDir">
    ///   Direction from <paramref name="corner"/> toward the open corridor/room.
    ///   Used only for the look-at vector — NOT for positioning the peekPosition.
    /// </param>
    public void InitializePeek(
        Transform target,
        Camera    cam,
        Vector3   corner,
        Vector3   wallDir,
        Vector3   openingDir,
        AudioClip soundClip)
    {
        player       = target;
        playerCamera = cam;
        cornerPivot  = corner;

        // ------------------------------------------------------------------
        // POSITIONS
        // ------------------------------------------------------------------
        // peekPosition  =  exactly the geometric corner vertex.
        //                  The shadow stands right on the wall-corner surface.
        //                  No openingDir offset — it does NOT float into the corridor.
        peekPosition = corner + Vector3.up * 0.02f;

        // hidePosition  =  deep along wallDir so the figure is fully inside
        //                  the wall mass and invisible to the player.
        hidePosition = corner + wallDir * 1.4f;

        // ------------------------------------------------------------------
        // ROTATIONS
        // ------------------------------------------------------------------
        // peekRotation : look straight at the player, standing upright.
        //                No sideways lean — the shadow just stares.
        Vector3 toPlayer = Vector3.ProjectOnPlane(
            player.position - corner, Vector3.up);
        if (toPlayer.sqrMagnitude < 0.01f) toPlayer = openingDir;

        peekRotation = Quaternion.LookRotation(toPlayer.normalized);

        // hideRotation : face along wallDir (as if walking away into the wall).
        hideRotation = Quaternion.LookRotation(wallDir);

        // Start fully hidden.
        transform.position = hidePosition;
        transform.rotation = hideRotation;

        // ------------------------------------------------------------------
        // AUDIO — spatial lure from the corner to make the player turn around
        // ------------------------------------------------------------------
        if (soundClip != null)
        {
            var src          = gameObject.AddComponent<AudioSource>();
            src.clip         = soundClip;
            src.spatialBlend = 1f;
            src.minDistance  = 3f;
            src.maxDistance  = 35f;
            src.rolloffMode  = AudioRolloffMode.Logarithmic;
            src.volume       = 0.85f;
            src.Play();
        }
    }

    // ================================================================
    //  Runtime
    // ================================================================
    void Update()
    {
        if (!player || !playerCamera) { Destroy(gameObject); return; }

        // ---- Visibility test ----------------------------------------
        // Cast a ray from the camera to the figure's head position.
        Vector3 headPos   = transform.position + Vector3.up * 1.75f;
        Vector3 camToHead = headPos - playerCamera.transform.position;
        float   angleToCam = Vector3.Angle(playerCamera.transform.forward, camToHead);

        bool visible = false;
        if (angleToCam < CAM_FOV_HALF)
        {
            bool blocked = Physics.Raycast(
                playerCamera.transform.position,
                camToHead.normalized,
                out RaycastHit hit,
                camToHead.magnitude - 0.25f,
                ~0,
                QueryTriggerInteraction.Ignore);

            visible = !blocked ||
                      (hit.transform != null && hit.transform.IsChildOf(transform));
        }

        // ---- State machine ------------------------------------------
        if (!isRetracting)
        {
            if (visible && peekProgress > SEEN_THRESHOLD)
            {
                // Player is looking at the shadow — hold briefly then flee.
                seenHoldTimer += Time.deltaTime;
                if (seenHoldTimer >= SEEN_HOLD)
                {
                    isRetracting  = true;
                    hasSeenPlayer = true;
                }
                // Do NOT advance peekProgress while holding — shadow freezes.
            }
            else
            {
                seenHoldTimer = 0f;
                peekProgress  = Mathf.MoveTowards(
                    peekProgress, 1f, Time.deltaTime * PEEK_SPEED);

                timeSpentPeeking += Time.deltaTime;
                if (timeSpentPeeking > MAX_PEEK_TIME)
                    isRetracting = true;
            }
        }
        else
        {
            float spd = hasSeenPlayer
                ? RETRACT_SPEED * RETRACT_BOOST
                : RETRACT_SPEED;

            peekProgress = Mathf.MoveTowards(
                peekProgress, 0f, Time.deltaTime * spd);

            if (peekProgress <= 0.01f)
            {
                Destroy(gameObject);
                return;
            }
        }

        // ---- Animation: slide out and rotate to face player ----------
        float t = Mathf.SmoothStep(0f, 1f, peekProgress);
        transform.position = Vector3.Lerp(hidePosition, peekPosition, t);

        // Keep the look-at direction updated every frame so the shadow
        // tracks the player even after it has fully peeked out.
        Vector3 liveDir = Vector3.ProjectOnPlane(
            player.position - transform.position, Vector3.up);
        if (liveDir.sqrMagnitude > 0.01f)
            peekRotation = Quaternion.LookRotation(liveDir.normalized);

        transform.rotation = Quaternion.Slerp(hideRotation, peekRotation, t);
    }
}
