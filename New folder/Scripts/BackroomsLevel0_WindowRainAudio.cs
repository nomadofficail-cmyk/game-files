using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  BackroomsLevel0 - RAIN SOUND AT THE WINDOWS (3D)
//
//  Rain heard from inside the building: a looping AudioSource sits just behind the glass of the
//  windows nearest to the player, fully positional, so you can tell where a window is with your
//  eyes closed and the rain gets louder as you walk up to it.
//
//  * The clip is Assets/Resources/Audio/rain_window.ogg (rain on a window pane, recorded indoors,
//    CC0). Assign your own clip in the inspector to replace it.
//  * A level can hold hundreds of windows, so only a few voices exist (windowRainSoundVoices).
//    Every 0.25 s the nearest windows are re-evaluated and the voices move there, fading out of
//    the old window and into the new one - nothing pops and nothing is audible from far away.
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Rain sound at the windows (3D)")]
    [Tooltip("Rain heard from inside, tapping on the glass. Plays in 3D at the windows nearest to the player.")]
    public bool windowRainSound = true;
    [Tooltip("Looping rain clip. Leave empty to use Assets/Resources/Audio/rain_window.ogg.")]
    public AudioClip windowRainSoundClip;
    [Range(0f, 1f)] public float windowRainSoundVolume = 0.55f;
    [Tooltip("Full volume inside this distance from the window (m).")]
    [Min(0.3f)] public float windowRainSoundMinDistance = 1.8f;
    [Tooltip("Silent beyond this distance from the window (m).")]
    [Min(3f)] public float windowRainSoundMaxDistance = 18f;
    [Range(0.8f, 1.2f)] public float windowRainSoundPitch = 1f;
    [Tooltip("How many windows are audible at the same time (voices). Lower = more FPS.")]
    [Range(1, 12)] public int windowRainSoundVoices = 5;
    [Tooltip("Seconds a voice takes to fade out of one window and into the next.")]
    [Min(0.05f)] public float windowRainSoundFade = 0.7f;
    [Tooltip("How often the nearest windows are re-evaluated (seconds).")]
    [Min(0.05f)] public float windowRainSoundInterval = 0.25f;

    readonly List<Vector3> windowRainSpots = new List<Vector3>();   // world position just behind each pane
    AudioSource[] wrSources = new AudioSource[0];
    int[] wrSpot = new int[0];            // voice -> window index (-1 = free)
    int[] wrSpotVoice = new int[0];       // window index -> voice (-1 = none)
    bool[] wrSpotWanted = new bool[0];
    float[] wrLevel = new float[0];       // current fade 0..1
    bool[] wrWant = new bool[0];          // target: is this voice wanted right now
    readonly List<int> wrCandidates = new List<int>();
    float[] wrScore = new float[0];
    System.Comparison<int> wrCompare;
    float wrNextTick;
    bool wrMuted;

    /// <summary>Called from AddWindowFace: 'localPos' is level-local, just behind the glass.</summary>
    void AddWindowRainSpot(Vector3 localPos)
    {
        if (!windowRainSound) return;
        windowRainSpots.Add(transform.TransformPoint(localPos));
    }

    /// <summary>Silences / restores the window rain (the elevator ride holds the whole world quiet).</summary>
    public void SetWindowRainAudioMuted(bool muted)
    {
        wrMuted = muted;
        for (int i = 0; i < wrSources.Length; i++)
            if (wrSources[i] != null) wrSources[i].mute = muted;
    }

    // Called from Generate() after the chunks (and their windows) are built.
    void SetupWindowRainAudio()
    {
        for (int i = 0; i < wrSources.Length; i++)
            if (wrSources[i] != null)
            {
                if (Application.isPlaying) Destroy(wrSources[i].gameObject);
                else DestroyImmediate(wrSources[i].gameObject);
            }
        wrSources = new AudioSource[0]; wrSpot = new int[0]; wrLevel = new float[0]; wrWant = new bool[0];
        wrNextTick = 0f;
        if (!windowRainSound || windowRainSpots.Count == 0) return;

        AudioClip clip = windowRainSoundClip != null ? windowRainSoundClip : Resources.Load<AudioClip>("Audio/rain_window");
        if (clip == null)
        {
            Debug.LogWarning("Window rain sound: no clip. Assign 'Window Rain Sound Clip' or put a clip at Assets/Resources/Audio/rain_window.");
            return;
        }

        int n = Mathf.Clamp(windowRainSoundVoices, 1, windowRainSpots.Count);
        wrSources = new AudioSource[n]; wrSpot = new int[n]; wrLevel = new float[n]; wrWant = new bool[n];
        wrSpotVoice = new int[windowRainSpots.Count];
        wrSpotWanted = new bool[windowRainSpots.Count];
        wrScore = new float[windowRainSpots.Count];
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("Window_RainSound_" + i);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 1f;                       // fully 3D: it comes from the window
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = windowRainSoundMinDistance;
            s.maxDistance = Mathf.Max(windowRainSoundMinDistance + 1f, windowRainSoundMaxDistance);
            s.dopplerLevel = 0f;
            s.volume = 0f;
            s.mute = wrMuted;
            wrSources[i] = s;
            wrSpot[i] = -1;
        }
        for (int i = 0; i < wrSpotVoice.Length; i++) wrSpotVoice[i] = -1;
        wrCompare = (a, b) => wrScore[a].CompareTo(wrScore[b]);
    }

    void UpdateWindowRainAudio()
    {
        if (!Application.isPlaying || wrSources.Length == 0) return;
        Transform listener = FindShadowBudgetViewer();
        if (listener == null) return;

        float now = Time.unscaledTime;
        if (now >= wrNextTick)
        {
            wrNextTick = now + windowRainSoundInterval;
            ReassessWindowRainVoices(listener.position);
        }

        float step = Time.unscaledDeltaTime / Mathf.Max(0.05f, windowRainSoundFade);
        for (int i = 0; i < wrSources.Length; i++)
        {
            var s = wrSources[i];
            if (s == null) continue;
            float goal = wrWant[i] ? 1f : 0f;
            if (!Mathf.Approximately(wrLevel[i], goal))
            {
                wrLevel[i] = Mathf.MoveTowards(wrLevel[i], goal, step);
                s.volume = windowRainSoundVolume * wrLevel[i];
            }
            // fully faded out: the voice is free again and can move to another window
            if (!wrWant[i] && wrLevel[i] <= 0f && wrSpot[i] >= 0)
            {
                wrSpotVoice[wrSpot[i]] = -1;
                wrSpot[i] = -1;
            }
        }
    }

    void ReassessWindowRainVoices(Vector3 listener)
    {
        float maxD = Mathf.Max(windowRainSoundMinDistance + 1f, windowRainSoundMaxDistance);
        float maxD2 = maxD * maxD;

        wrCandidates.Clear();
        for (int i = 0; i < windowRainSpots.Count; i++)
        {
            float d2 = (windowRainSpots[i] - listener).sqrMagnitude;
            if (d2 > maxD2) continue;
            // a window that already has a voice is preferred, so voices do not swap back and forth
            wrScore[i] = wrSpotVoice[i] >= 0 ? d2 * 0.7f : d2;
            wrCandidates.Add(i);
        }

        int n = wrSources.Length;
        int count = Mathf.Min(n, wrCandidates.Count);
        if (wrCandidates.Count > n) wrCandidates.Sort(wrCompare);
        System.Array.Clear(wrSpotWanted, 0, wrSpotWanted.Length);
        for (int k = 0; k < count; k++) wrSpotWanted[wrCandidates[k]] = true;

        for (int v = 0; v < n; v++)
            wrWant[v] = wrSpot[v] >= 0 && wrSpotWanted[wrSpot[v]];

        for (int k = 0; k < count; k++)
        {
            int spot = wrCandidates[k];
            if (wrSpotVoice[spot] >= 0) continue;
            int v = -1;
            for (int i = 0; i < n; i++) if (wrSpot[i] < 0) { v = i; break; }
            if (v < 0) break;                        // every voice is still fading out of its old window
            AssignWindowRainVoice(v, spot);
        }
    }

    void AssignWindowRainVoice(int v, int spot)
    {
        var s = wrSources[v];
        wrSpot[v] = spot;
        wrSpotVoice[spot] = v;
        wrWant[v] = true;
        s.transform.position = windowRainSpots[spot];
        // every window starts somewhere else in the clip and a hair off pitch: the windows never sound identical
        s.pitch = windowRainSoundPitch * Random.Range(0.97f, 1.03f);
        s.volume = windowRainSoundVolume * wrLevel[v];
        if (s.clip != null && s.clip.length > 0.1f) s.time = Random.Range(0f, s.clip.length - 0.05f);
        if (!s.isPlaying) s.Play();
    }
}
