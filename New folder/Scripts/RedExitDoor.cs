using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  The red door that ends the level.
//  Built and placed by BackroomsLevel0_ExitDoor.cs. The player looks at it and presses
//  the interact key (E by default): the door swings open onto a bright light, the screen
//  fades to white and "LEVEL COMPLETE" appears. ENTER then generates a new level.
// ============================================================================
public sealed class RedExitDoor : MonoBehaviour
{
    [HideInInspector] public BackroomsLevel0 level;
    [HideInInspector] public Transform hinge;
    [HideInInspector] public Collider leafCollider;
    [HideInInspector] public Light glow;
    [HideInInspector] public float glowIntensity = 1.6f;
    [HideInInspector] public float openYaw = -100f;     // negative = swings toward the room
    [HideInInspector] public float reach = 2.4f;
    [HideInInspector] public KeyCode key = KeyCode.E;
    [HideInInspector] public string objectiveText = "FIND THE RED DOOR";
    [HideInInspector] public bool showObjective = true;
    [HideInInspector] public string menuSceneName = "";

    enum State { Idle, Opening, Fading, Complete }
    State state = State.Idle;
    float stateTime;
    float spawnedAt;
    bool lookingAt;
    Camera cam;
    readonly List<MonoBehaviour> frozen = new List<MonoBehaviour>();
    GUIStyle big, small, hint;
    readonly BackroomsGlitchPrompt redPrompt = new BackroomsGlitchPrompt();

    static float Smoother(float x) { x = Mathf.Clamp01(x); return x * x * x * (x * (x * 6f - 15f) + 10f); }

    // Elevator intro: the "FIND THE RED DOOR" text waits until the elevator doors have opened.
    public static bool ObjectiveHeld;

    void Start() { spawnedAt = Time.unscaledTime; }

    void Update()
    {
        if (ObjectiveHeld) spawnedAt = Time.unscaledTime;   // objective text timer starts when the hold ends
        // pulsing red glow so the door can be spotted down a dark corridor
        if (glow != null && state != State.Complete)
            BackroomsRP.SetLightIntensity(glow, glowIntensity * (0.85f + 0.15f * Mathf.Sin(Time.time * 2.2f)));

        switch (state)
        {
            case State.Idle: UpdateIdle(); break;

            case State.Opening:
                stateTime += Time.deltaTime;
                if (hinge != null)
                    hinge.localRotation = Quaternion.Euler(0f, openYaw * Smoother(stateTime / 1.3f), 0f);
                if (stateTime >= 1.8f) { state = State.Fading; stateTime = 0f; }
                break;

            case State.Fading:
                stateTime += Time.unscaledDeltaTime;
                if (stateTime >= 1.4f) CompleteLevel();
                break;

            case State.Complete:
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) PlayAgain();
                else if (!string.IsNullOrEmpty(menuSceneName) && Input.GetKeyDown(KeyCode.M))
                {
                    Time.timeScale = 1f;
                    UnityEngine.SceneManagement.SceneManager.LoadScene(menuSceneName);
                }
                break;
        }
    }

    void UpdateIdle()
    {
        lookingAt = false;
        if (BackroomsPauseMenu.IsGamePaused || Time.timeScale == 0f) return;
        if (cam == null && level != null && level.player != null) cam = level.player.GetComponentInChildren<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        Transform ct = cam.transform;
        Vector3 centre = transform.position + Vector3.up * 1.0f;
        Vector3 to = centre - ct.position;
        float dist = to.magnitude;
        if (dist > reach || dist < 0.01f) return;
        if (Vector3.Dot(to / dist, ct.forward) < 0.6f) return;

        // something solid in front of the door (not the door itself) blocks the interaction
        if (Physics.Raycast(ct.position, to / dist, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
        {
            bool ours = hit.collider.GetComponentInParent<RedExitDoor>() == this;
            if (!ours && hit.distance < dist - 0.9f) return;
        }

        lookingAt = true;
        if (Input.GetKeyDown(key))
        {
            if (leafCollider != null) leafCollider.enabled = false;   // the swinging leaf must not shove the player
            state = State.Opening;
            stateTime = 0f;
        }
    }

    void CompleteLevel()
    {
        state = State.Complete;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // stop the player controller / mouse look while the end screen is up
        frozen.Clear();
        if (level != null && level.player != null)
        {
            foreach (var mb in level.player.GetComponentsInChildren<MonoBehaviour>())
                if (mb != null && mb.enabled && mb != this) { mb.enabled = false; frozen.Add(mb); }
        }
    }

    void PlayAgain()
    {
        foreach (var mb in frozen) if (mb != null) mb.enabled = true;
        frozen.Clear();
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        state = State.Idle;
        if (level != null) level.Generate();   // builds a fresh level (and a new red door), moves the player to the new spawn
    }

    void OnDestroy()
    {
        // never leave the game frozen if the level is rebuilt while the end screen is up
        if (state == State.Complete) Time.timeScale = 1f;
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            small = new GUIStyle(big);
            hint = new GUIStyle(big);
        }

        // objective text at the start of the level
        float age = Time.unscaledTime - spawnedAt;
        if (showObjective && state == State.Idle && age < 9f)
        {
            float a = Mathf.Clamp01(Mathf.Min(age / 1.2f, (9f - age) / 1.5f));
            hint.fontSize = Mathf.Max(16, Screen.height / 34);
            var r = new Rect(0f, Screen.height * 0.08f, Screen.width, Screen.height * 0.06f);
            hint.normal.textColor = new Color(0f, 0f, 0f, 0.8f * a);
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), objectiveText, hint);
            hint.normal.textColor = new Color(0.95f, 0.15f, 0.12f, a);
            GUI.Label(r, objectiveText, hint);
        }

        // interaction prompt (glitch in / out)
        bool showPrompt = lookingAt && state == State.Idle;
        redPrompt.Set("[" + key + "]  OPEN THE RED DOOR", showPrompt);
        redPrompt.Draw(new Rect(0f, Screen.height * 0.58f, Screen.width, Screen.height * 0.06f),
                       Mathf.Max(14, Screen.height / 42), new Color(1f, 0.55f, 0.5f, 1f));

        // fade to white + end screen
        if (state == State.Fading || state == State.Complete)
        {
            float a = state == State.Complete ? 1f : Smoother(stateTime / 1.4f);
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (state == State.Complete)
            {
                big.fontSize = Mathf.Max(28, Screen.height / 12);
                big.normal.textColor = new Color(0.1f, 0.1f, 0.1f, 1f);
                GUI.Label(new Rect(0, Screen.height * 0.34f, Screen.width, Screen.height * 0.14f), "LEVEL COMPLETE", big);

                small.fontSize = Mathf.Max(16, Screen.height / 34);
                small.normal.textColor = new Color(0.25f, 0.25f, 0.25f, 1f);
                string sub = "Press ENTER to play again";
                if (!string.IsNullOrEmpty(menuSceneName)) sub += "     M - main menu";
                GUI.Label(new Rect(0, Screen.height * 0.52f, Screen.width, Screen.height * 0.08f), sub, small);
            }
        }
    }
}
