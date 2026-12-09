using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Simple "paused video tape" pause screen. No buttons: press the pause key to freeze the game
/// (frozen frame + VHS tracking noise + "PAUSE" on-screen text), press it again to resume.
///
/// Put this component on any GameObject in the game scene (Tools/Backrooms/Add Pause Menu does it for you).
/// Everything is built at runtime; only Assets/Resources/BackroomsVHSPause.shader is needed.
/// </summary>
[DisallowMultipleComponent]
public sealed class BackroomsPauseMenu : MonoBehaviour
{
    /// <summary>True while the game is frozen by this pause screen.</summary>
    public static bool IsGamePaused { get; private set; }

    [Header("Input")]
    public KeyCode pauseKey = KeyCode.Escape;
    public KeyCode alternatePauseKey = KeyCode.P;

    [Header("While paused")]
    [Tooltip("Set Time.timeScale to 0 and pause all audio while paused.")]
    public bool freezeTime = true;
    [Tooltip("Disable every script on BackroomsLevel0.player (movement, mouse look...) and on BackroomsLevel0 itself while paused. Cameras and audio listeners are left alone.")]
    public bool autoDisablePlayerScripts = true;
    [Tooltip("Extra scripts to disable while paused (only needed if auto-detect misses something).")]
    public MonoBehaviour[] extraScriptsToDisable;

    [Header("Text")]
    public string pauseText = "PAUSE";
    public string resumeText = "PLAY";
    public string hintText = "ESC - RESUME";
    public bool showHint = true;
    [Tooltip("Optional. Leave empty to use a monospace OS font.")]
    public Font font;
    public Color osdColor = new Color(0.92f, 1f, 0.92f);

    [Header("Tape Look")]
    [Range(0f, 2f)] public float distortion = 1f;
    [Range(0f, 0.2f)] public float trackingBandSize = 0.05f;
    [Range(0f, 1f)] public float desaturation = 0.35f;
    [Range(0f, 0.4f)] public float grain = 0.10f;
    [Range(0f, 0.5f)] public float scanlines = 0.12f;
    public float fadeInTime = 0.15f;
    [Tooltip("How long the 'PLAY' text stays after resuming.")]
    public float playTextTime = 0.7f;

    [Header("Audio")]
    public bool proceduralSounds = true;
    public AudioClip pauseSound;
    public AudioClip tapeHissLoop;
    [Range(0f, 1f)] public float sfxVolume = 0.5f;
    [Range(0f, 1f)] public float hissVolume = 0.04f;

    Canvas canvas;
    RawImage frame;
    Material mat;
    Texture2D frozen;
    Text pauseLabel, hintLabel;
    GameObject iconRoot;
    Font uiFont;

    AudioSource sfx, hiss;
    AudioClip pauseClip, hissClip;

    readonly List<MonoBehaviour> disabled = new List<MonoBehaviour>();
    Coroutine hideRoutine;
    bool capturing;
    float strength;
    float prevTimeScale = 1f;
    bool prevAudioPause;

    void Awake()
    {
        BuildOverlay();
        BuildAudio();
        canvas.enabled = false;
    }

    void OnDestroy()
    {
        if (IsGamePaused) Unfreeze();
        IsGamePaused = false;
        if (frozen) Destroy(frozen);
        if (mat) Destroy(mat);
    }

    void Update()
    {
        if (Input.GetKeyDown(pauseKey) || Input.GetKeyDown(alternatePauseKey)) Toggle();

        if (IsGamePaused && !capturing)
        {
            strength = fadeInTime <= 0f ? 1f : Mathf.Min(1f, strength + Time.unscaledDeltaTime / fadeInTime);
            PushShaderParams();
        }
    }

    // ------------------------------------------------------------------ flow

    void Toggle()
    {
        if (capturing) return;
        if (IsGamePaused) { Resume(); return; }
        if (MainMenuIsOpen()) return; // don't stack on top of the CRT main menu
        StartCoroutine(PauseRoutine());
    }

    static bool MainMenuIsOpen()
    {
#if UNITY_2023_1_OR_NEWER
        return Object.FindFirstObjectByType<BackroomsMainMenu>() != null;
#else
        return Object.FindObjectOfType<BackroomsMainMenu>() != null;
#endif
    }

    IEnumerator PauseRoutine()
    {
        if (hideRoutine != null) { StopCoroutine(hideRoutine); hideRoutine = null; }
        capturing = true;
        IsGamePaused = true;

        // Grab exactly what the player is looking at (with this overlay still hidden).
        canvas.enabled = false;
        yield return new WaitForEndOfFrame();
        if (frozen) Destroy(frozen);
        frozen = ScreenCapture.CaptureScreenshotAsTexture();
        frozen.wrapMode = TextureWrapMode.Clamp;
        frozen.filterMode = FilterMode.Bilinear;
        frame.texture = frozen;

        Freeze();

        pauseLabel.text = pauseText;
        iconRoot.SetActive(true);
        hintLabel.gameObject.SetActive(showHint);
        frame.enabled = true;
        strength = 0f;
        PushShaderParams();
        canvas.enabled = true;

        if (sfx && pauseClip) sfx.PlayOneShot(pauseClip, sfxVolume);
        if (hiss && hissClip) { hiss.clip = hissClip; hiss.volume = hissVolume; hiss.Play(); }
        capturing = false;
    }

    void Resume()
    {
        IsGamePaused = false;
        Unfreeze();
        if (hiss) hiss.Stop();
        if (sfx && pauseClip) sfx.PlayOneShot(pauseClip, sfxVolume * 0.6f);

        frame.enabled = false;
        if (frozen) { Destroy(frozen); frozen = null; }
        iconRoot.SetActive(false);
        hintLabel.gameObject.SetActive(false);
        pauseLabel.text = resumeText; // VCR-style "PLAY" flash
        hideRoutine = StartCoroutine(HidePlayText());
    }

    IEnumerator HidePlayText()
    {
        yield return new WaitForSecondsRealtime(playTextTime);
        canvas.enabled = false;
        hideRoutine = null;
    }

    void Freeze()
    {
        if (freezeTime)
        {
            prevTimeScale = Time.timeScale;
            prevAudioPause = AudioListener.pause;
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }

        disabled.Clear();
        if (autoDisablePlayerScripts)
        {
#if UNITY_2023_1_OR_NEWER
            var level = FindFirstObjectByType<BackroomsLevel0>();
#else
            var level = FindObjectOfType<BackroomsLevel0>();
#endif
            if (level != null)
            {
                DisableScript(level);
                if (level.player != null)
                    foreach (var mb in level.player.GetComponentsInChildren<MonoBehaviour>()) DisableScript(mb);
            }
        }
        if (extraScriptsToDisable != null)
            foreach (var mb in extraScriptsToDisable) DisableScript(mb);
    }

    void Unfreeze()
    {
        if (freezeTime)
        {
            Time.timeScale = prevTimeScale;
            AudioListener.pause = prevAudioPause;
        }
        foreach (var mb in disabled) if (mb) mb.enabled = true;
        disabled.Clear();
    }

    void DisableScript(MonoBehaviour mb)
    {
        if (mb == null || mb == this || !mb.enabled || mb is BackroomsMainMenu) return;
        mb.enabled = false;
        disabled.Add(mb);
    }

    void PushShaderParams()
    {
        if (mat == null) return;
        mat.SetFloat("_Strength", strength);
        mat.SetFloat("_Distortion", distortion);
        mat.SetFloat("_BandSize", trackingBandSize);
        mat.SetFloat("_Desat", desaturation);
        mat.SetFloat("_Noise", grain);
        mat.SetFloat("_Scan", scanlines);
        mat.SetFloat("_T", Time.unscaledTime);
    }

    // ------------------------------------------------------------------ building

    void BuildOverlay()
    {
        const int layer = 5;
        var cgo = new GameObject("Pause Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        cgo.layer = layer;
        cgo.transform.SetParent(transform, false);
        canvas = cgo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000; // above the game UI, below the CRT main menu (32000)
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)cgo.transform;

        // Frozen frame, drawn through the tape shader.
        var fr = NewRect("Frozen Frame", root, typeof(RawImage));
        fr.anchorMin = Vector2.zero; fr.anchorMax = Vector2.one;
        fr.offsetMin = Vector2.zero; fr.offsetMax = Vector2.zero;
        frame = fr.GetComponent<RawImage>();
        frame.raycastTarget = false;

        Shader sh = Resources.Load<Shader>("BackroomsVHSPause");
        if (sh == null) sh = Shader.Find("Backrooms/VHSPause");
        if (sh == null)
        {
            Debug.LogError("BackroomsPauseMenu: shader 'Backrooms/VHSPause' not found. Make sure Assets/Resources/BackroomsVHSPause.shader exists.");
            sh = Shader.Find("UI/Default");
        }
        mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        frame.material = mat;

        uiFont = font != null ? font : Font.CreateDynamicFontFromOSFont(
            new[] { "Consolas", "Lucida Console", "Courier New", "Menlo", "DejaVu Sans Mono", "Liberation Mono" }, 64);

        // VCR-style on-screen display: pause bars + text, top-left.
        iconRoot = NewRect("Pause Icon", root).gameObject;
        var ir = (RectTransform)iconRoot.transform;
        Place(ir, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(110f, -100f), new Vector2(52f, 60f));
        for (int i = 0; i < 2; i++)
        {
            var b = NewRect("Bar " + i, ir, typeof(Image));
            Place(b, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(i * 34f, 0f), new Vector2(18f, 60f));
            var img = b.GetComponent<Image>();
            img.color = osdColor;
            img.raycastTarget = false;
            AddOutline(b.gameObject);
        }

        pauseLabel = MakeText("OSD Text", root, pauseText, 64, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(190f, -92f), new Vector2(600f, 80f), TextAnchor.UpperLeft);
        hintLabel = MakeText("OSD Hint", root, hintText, 34, new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-110f, 90f), new Vector2(700f, 50f), TextAnchor.LowerRight);
    }

    void BuildAudio()
    {
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f; sfx.ignoreListenerPause = true;
        hiss = gameObject.AddComponent<AudioSource>();
        hiss.playOnAwake = false; hiss.loop = true; hiss.spatialBlend = 0f; hiss.ignoreListenerPause = true;

        pauseClip = pauseSound;
        hissClip = tapeHissLoop;
        if (proceduralSounds)
        {
            if (pauseClip == null) pauseClip = MakeClunk();
            if (hissClip == null) hissClip = MakeHiss();
        }
    }

    static RectTransform NewRect(string name, Transform parent, params System.Type[] extra)
    {
        var types = new System.Type[extra.Length + 1];
        types[0] = typeof(RectTransform);
        extra.CopyTo(types, 1);
        var go = new GameObject(name, types);
        go.layer = 5;
        var r = go.GetComponent<RectTransform>();
        r.SetParent(parent, false);
        return r;
    }

    static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = anchor; r.anchorMax = anchor; r.pivot = pivot;
        r.anchoredPosition = pos; r.sizeDelta = size;
    }

    static void AddOutline(GameObject go)
    {
        var o = go.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.9f);
        o.effectDistance = new Vector2(3f, -3f);
    }

    Text MakeText(string name, Transform parent, string str, int size, Vector2 anchor, Vector2 pivot,
                  Vector2 pos, Vector2 box, TextAnchor align)
    {
        var r = NewRect(name, parent, typeof(Text));
        Place(r, anchor, pivot, pos, box);
        var t = r.GetComponent<Text>();
        t.font = uiFont;
        t.text = str;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = osdColor;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        t.raycastTarget = false;
        AddOutline(r.gameObject);
        return t;
    }

    // ------------------------------------------------------------------ procedural audio

    static AudioClip MakeClunk()
    {
        const int sr = 44100;
        int n = (int)(sr * 0.18f);
        var d = new float[n];
        var rnd = new System.Random(3);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float body = Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-t * 28f);
            float click = ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 90f) * 0.6f;
            d[i] = (body * 0.8f + click) * Mathf.Min(1f, i / (sr * 0.001f));
        }
        var c = AudioClip.Create("tape_clunk", n, 1, sr, false);
        c.SetData(d, 0);
        return c;
    }

    static AudioClip MakeHiss()
    {
        const int sr = 44100;
        int n = sr * 2;
        var d = new float[n];
        var rnd = new System.Random(11);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float w = (float)rnd.NextDouble() * 2f - 1f;
            lp += (w - lp) * 0.6f; // gentle low-pass so the loop seam is not a click
            d[i] = lp;
        }
        var c = AudioClip.Create("tape_hiss", n, 1, sr, false);
        c.SetData(d, 0);
        return c;
    }
}
