using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Backrooms CRT main menu: START / QUIT with a fisheye CRT look.
/// Everything is built at runtime - just put this component on an empty GameObject.
///
/// How it works: the flat menu is drawn by a private camera into a RenderTexture, and a
/// full-screen overlay shows that texture through the "Backrooms/CRTMenu" shader (fisheye,
/// scanlines, bloom, ...). Mouse input is pushed through the same fisheye formula so
/// hovering/clicking lines up with what you see on the curved glass.
///
/// Two modes:
///  * gameSceneName set   -> START loads that scene (must be in Build Settings).
///  * gameSceneName empty -> overlay mode inside the game scene: the menu pauses the game
///                           and closes on START.
/// </summary>
[DisallowMultipleComponent]
public sealed class BackroomsMainMenu : MonoBehaviour
{
    [Header("Flow")]
    [Tooltip("Scene loaded by START (must be in Build Settings). Leave empty to use the menu as an overlay inside the game scene.")]
    public string gameSceneName = "";
    [Tooltip("Overlay mode only: objects disabled while the menu is open (e.g. the Player).")]
    public GameObject[] disableWhileMenuOpen;
    [Tooltip("Overlay mode only: freeze time/audio while the menu is open.")]
    public bool pauseTimeWhileOpen = true;
    [Tooltip("Lock + hide the cursor after START (typical for a first-person game).")]
    public bool lockCursorOnStart = true;

    [Header("Text")]
    public string title = "THE BACKROOMS";
    public string subtitle = "LEVEL 0  -  THE LOBBY";
    public string startLabel = "START";
    public string quitLabel = "QUIT";
    public bool showControlsHint = true;
    [Tooltip("Optional. Leave empty to use a monospace OS font (Consolas / Courier New / Menlo).")]
    public Font font;

    [Header("Colors")]
    public Color textColor = new Color(0.95f, 0.88f, 0.48f);
    public Color dimColor = new Color(0.62f, 0.56f, 0.28f);
    public Color selectedTextColor = new Color(0.06f, 0.05f, 0.01f);
    public Color recColor = new Color(0.95f, 0.15f, 0.10f);
    public Color backgroundGlow = new Color(0.20f, 0.17f, 0.05f);

    [Header("CRT")]
    [Range(0f, 0.8f)] public float fisheye = 0.38f;
    [Range(0f, 1f)] public float scanlines = 0.35f;
    [Range(100f, 600f)] public float scanlineCount = 280f;
    [Range(0f, 0.5f)] public float phosphorMask = 0.18f;
    [Range(0f, 0.02f)] public float chromaticAberration = 0.004f;
    [Range(0f, 4f)] public float glow = 1.2f;
    [Range(0f, 0.3f)] public float noise = 0.05f;
    [Range(0f, 0.2f)] public float flicker = 0.03f;
    [Range(0f, 1.5f)] public float vignette = 0.6f;
    [Range(0f, 0.01f)] public float lineJitter = 0.0015f;
    [Range(0.5f, 2.5f)] public float brightness = 1.05f;
    [Tooltip("Height of the internal menu image. Lower = softer, more retro.")]
    [Min(240)] public int internalHeight = 720;
    public float powerOnTime = 0.9f;
    public float powerOffTime = 0.55f;

    [Header("Audio (optional - generated if empty)")]
    public bool proceduralSounds = true;
    public AudioClip hoverSound;
    public AudioClip clickSound;
    public AudioClip powerOnSound;
    public AudioClip humLoop;
    [Range(0f, 1f)] public float sfxVolume = 0.5f;
    [Range(0f, 1f)] public float humVolume = 0.07f;

    enum State { PoweringOn, Idle, Closing }

    const float RefH = 1080f;      // menu layout height in canvas units
    const int UILayer = 5;         // built-in "UI" layer
    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    static readonly Vector2 ButtonSize = new Vector2(520f, 92f);
    const float HitPadding = 18f;

    Camera menuCam;
    Canvas contentCanvas;
    RawImage display;
    RenderTexture rt;
    Material crtMat;
    Font uiFont;

    Text titleText, subtitleText, timecodeText;
    RectTransform titleRT;
    Vector2 titleBase;
    RawImage recDot;
    readonly Text[] labels = new Text[2];
    readonly Image[] blocks = new Image[2];
    readonly Vector2[] buttonCenters = new Vector2[2];

    AudioSource sfx, hum;
    AudioClip hoverClip, clickClip, powerClip, humClip;
    AudioListener ownListener;

    State state = State.PoweringOn;
    int selected;
    float power;
    bool overlay;
    bool restored;
    float prevTimeScale = 1f;
    bool prevPause;
    Vector3 lastMouse;
    float glitchTimer = 2.5f, glitchLeft;
    int lastSecond = -1;

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        overlay = string.IsNullOrEmpty(gameSceneName);

        if (overlay)
        {
            prevTimeScale = Time.timeScale;
            prevPause = AudioListener.pause;
            if (pauseTimeWhileOpen) { Time.timeScale = 0f; AudioListener.pause = true; }
            if (disableWhileMenuOpen != null)
                foreach (var go in disableWhileMenuOpen) if (go) go.SetActive(false);
        }
        else
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        BuildCamera();
        BuildCanvases();
        BuildContent();
        BuildAudio();
        EnsureRenderTexture();
        PushShaderParams();
    }

    void Start()
    {
        StartCoroutine(PowerOnRoutine());
    }

    void OnDestroy()
    {
        RestoreGameState();
        if (rt != null) { rt.Release(); Destroy(rt); }
        if (crtMat != null) Destroy(crtMat);
    }

    void Update()
    {
        EnsureRenderTexture();
        PushShaderParams();
        AnimateUI();
        if (hum != null) hum.volume = humVolume * Mathf.Clamp01(power * 1.5f);
        if (state == State.Idle) HandleInput();
    }

    // ------------------------------------------------------------------ building

    void BuildCamera()
    {
        var go = new GameObject("CRT Menu Camera");
        go.transform.SetParent(transform, false);
        menuCam = go.AddComponent<Camera>();
        menuCam.orthographic = true;
        menuCam.orthographicSize = 1f;
        menuCam.nearClipPlane = 0.1f;
        menuCam.farClipPlane = 10f;
        menuCam.clearFlags = CameraClearFlags.SolidColor;
        menuCam.backgroundColor = Color.black;
        menuCam.cullingMask = 1 << UILayer;
        menuCam.depth = -100f;
        menuCam.allowHDR = false;
        menuCam.allowMSAA = false;
        BackroomsRP.PrepareUICamera(menuCam, UILayer);   // HDRP: plain black clear, pass-through exposure, no fog / sky

        // Menu sounds need a listener; the game's own camera may be disabled or absent.
#if UNITY_2023_1_OR_NEWER
        var existing = FindFirstObjectByType<AudioListener>();
#else
        var existing = FindObjectOfType<AudioListener>();
#endif
        if (existing == null) ownListener = go.AddComponent<AudioListener>();
    }

    void BuildCanvases()
    {
        // 1) Flat menu, rendered by the private camera into the RenderTexture.
        var cgo = new GameObject("CRT Menu Content", typeof(RectTransform), typeof(Canvas));
        cgo.layer = UILayer;
        cgo.transform.SetParent(transform, false);
        contentCanvas = cgo.GetComponent<Canvas>();
        contentCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        contentCanvas.worldCamera = menuCam;
        contentCanvas.planeDistance = 1f;

        // 2) Full-screen overlay that shows the texture through the CRT shader.
        var dgo = new GameObject("CRT Menu Display", typeof(RectTransform), typeof(Canvas));
        dgo.layer = UILayer;
        dgo.transform.SetParent(transform, false);
        var dc = dgo.GetComponent<Canvas>();
        dc.renderMode = RenderMode.ScreenSpaceOverlay;
        dc.sortingOrder = 32000;

        var rgo = new GameObject("CRT Screen", typeof(RectTransform), typeof(RawImage));
        rgo.layer = UILayer;
        var rr = rgo.GetComponent<RectTransform>();
        rr.SetParent(dgo.transform, false);
        Stretch(rr);
        display = rgo.GetComponent<RawImage>();
        display.raycastTarget = false;

        Shader sh = Resources.Load<Shader>("BackroomsCRTMenu");
        if (sh == null) sh = Shader.Find("Backrooms/CRTMenu");
        if (sh == null)
        {
            Debug.LogError("BackroomsMainMenu: shader 'Backrooms/CRTMenu' not found. Make sure Assets/Resources/BackroomsCRTMenu.shader exists. Falling back to a flat menu.");
            sh = Shader.Find("UI/Default");
        }
        crtMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        display.material = crtMat;
    }

    void BuildContent()
    {
        var root = (RectTransform)contentCanvas.transform;

        uiFont = font != null ? font : Font.CreateDynamicFontFromOSFont(
            new[] { "Consolas", "Lucida Console", "Courier New", "Menlo", "DejaVu Sans Mono", "Liberation Mono" }, 64);

        // Soft radial glow behind everything.
        var bgRect = NewRect("Background", root, typeof(RawImage));
        Stretch(bgRect);
        var bg = bgRect.GetComponent<RawImage>();
        bg.texture = MakeRadialTexture(backgroundGlow);
        bg.raycastTarget = false;

        titleText = MakeText("Title", root, title, 140, textColor, FontStyle.Bold,
            Center, Center, new Vector2(0f, 210f), new Vector2(1800f, 200f), TextAnchor.MiddleCenter);
        titleRT = titleText.rectTransform;
        titleBase = titleRT.anchoredPosition;

        subtitleText = MakeText("Subtitle", root, subtitle, 40, dimColor, FontStyle.Normal,
            Center, Center, new Vector2(0f, 110f), new Vector2(1400f, 60f), TextAnchor.MiddleCenter);

        string[] names = { startLabel, quitLabel };
        float[] ys = { -60f, -185f };
        for (int i = 0; i < 2; i++)
        {
            buttonCenters[i] = new Vector2(0f, ys[i]);

            var br = NewRect("Button Block " + i, root, typeof(Image));
            Place(br, Center, Center, buttonCenters[i], ButtonSize);
            blocks[i] = br.GetComponent<Image>();
            blocks[i].color = textColor;
            blocks[i].raycastTarget = false;

            labels[i] = MakeText("Button Label " + i, root, names[i], 64, dimColor, FontStyle.Bold,
                Center, Center, buttonCenters[i], ButtonSize, TextAnchor.MiddleCenter);
        }

        // Camcorder-style corners.
        var dotRect = NewRect("REC Dot", root, typeof(RawImage));
        Place(dotRect, new Vector2(0f, 1f), Center, new Vector2(72f, -72f), new Vector2(26f, 26f));
        recDot = dotRect.GetComponent<RawImage>();
        recDot.texture = MakeCircleTexture();
        recDot.color = recColor;
        recDot.raycastTarget = false;

        MakeText("REC", root, "REC", 36, textColor, FontStyle.Normal,
            new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(100f, -72f), new Vector2(300f, 50f), TextAnchor.MiddleLeft);

        timecodeText = MakeText("Timecode", root, "PLAY  00:00:00", 36, textColor, FontStyle.Normal,
            new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-60f, -72f), new Vector2(600f, 50f), TextAnchor.MiddleRight);

        if (showControlsHint)
        {
            var hint = MakeText("Hint", root, "W/S OR UP/DOWN - MOVE      ENTER - SELECT", 26, dimColor, FontStyle.Normal,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 50f), new Vector2(1400f, 40f), TextAnchor.MiddleCenter);
            var c = hint.color; c.a = 0.75f; hint.color = c;
        }
    }

    void BuildAudio()
    {
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f; sfx.ignoreListenerPause = true;

        hum = gameObject.AddComponent<AudioSource>();
        hum.playOnAwake = false; hum.loop = true; hum.spatialBlend = 0f; hum.ignoreListenerPause = true;
        hum.volume = 0f;

        hoverClip = hoverSound;
        clickClip = clickSound;
        powerClip = powerOnSound;
        humClip = humLoop;
        if (proceduralSounds)
        {
            if (hoverClip == null) hoverClip = MakeBlip("crt_hover", 900f, 900f, 0.05f);
            if (clickClip == null) clickClip = MakeBlip("crt_click", 520f, 180f, 0.14f);
            if (powerClip == null) powerClip = MakeThump();
            if (humClip == null) humClip = MakeHum();
        }
        if (humClip != null) { hum.clip = humClip; hum.Play(); }
    }

    // ------------------------------------------------------------------ render texture + shader

    void EnsureRenderTexture()
    {
        int h = Mathf.Max(240, internalHeight);
        float aspect = Mathf.Max(0.5f, (float)Screen.width / Mathf.Max(1, Screen.height));
        int w = Mathf.Max(16, Mathf.RoundToInt(h * aspect));
        if (rt != null && rt.width == w && rt.height == h) return;

        if (rt != null) { menuCam.targetTexture = null; rt.Release(); Destroy(rt); }
        rt = new RenderTexture(w, h, 24)
        {
            name = "CRT Menu RT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            antiAliasing = 1
        };
        rt.Create();
        menuCam.targetTexture = rt;
        display.texture = rt;
        contentCanvas.scaleFactor = h / RefH; // canvas stays RefH units tall at any internal resolution
    }

    void PushShaderParams()
    {
        if (crtMat == null) return;
        crtMat.SetFloat("_Fisheye", fisheye);
        crtMat.SetFloat("_Scan", scanlines);
        crtMat.SetFloat("_Lines", scanlineCount);
        crtMat.SetFloat("_Mask", phosphorMask);
        crtMat.SetFloat("_Aberration", chromaticAberration);
        crtMat.SetFloat("_Glow", glow);
        crtMat.SetFloat("_Noise", noise);
        crtMat.SetFloat("_Flicker", flicker);
        crtMat.SetFloat("_Vignette", vignette);
        crtMat.SetFloat("_Jitter", lineJitter);
        crtMat.SetFloat("_Brightness", brightness);
        crtMat.SetFloat("_Power", power);
        crtMat.SetFloat("_T", Time.unscaledTime); // unscaled so the CRT keeps animating while paused
    }

    // ------------------------------------------------------------------ animation

    void AnimateUI()
    {
        float t = Time.unscaledTime;
        float dt = Time.unscaledDeltaTime;

        for (int i = 0; i < 2; i++)
        {
            bool sel = i == selected;
            blocks[i].enabled = sel;
            if (sel)
            {
                var c = textColor;
                c.a = 0.88f + 0.12f * Mathf.Sin(t * 8f);
                blocks[i].color = c;
            }
            labels[i].color = sel ? selectedTextColor : dimColor;
        }

        recDot.enabled = ((int)(t * 1.2f)) % 2 == 0;
        subtitleText.text = subtitle + (((int)(t * 2f)) % 2 == 0 ? "_" : " ");

        int sec = (int)t;
        if (sec != lastSecond)
        {
            lastSecond = sec;
            timecodeText.text = string.Format("PLAY  {0:00}:{1:00}:{2:00}", sec / 3600, (sec / 60) % 60, sec % 60);
        }

        // Short title glitch every few seconds.
        glitchTimer -= dt;
        if (glitchTimer <= 0f) { glitchTimer = Random.Range(2.5f, 6f); glitchLeft = 0.12f; }
        if (glitchLeft > 0f)
        {
            glitchLeft -= dt;
            titleRT.anchoredPosition = titleBase + new Vector2(Random.Range(-14f, 14f), Random.Range(-3f, 3f));
            var c = textColor; c.a = Random.Range(0.55f, 1f);
            titleText.color = c;
        }
        else
        {
            titleRT.anchoredPosition = titleBase;
            titleText.color = textColor;
        }
    }

    // ------------------------------------------------------------------ input

    // Same formula as Fish() in the shader: where on the flat menu a screen point really lands.
    Vector2 Fish(Vector2 d)
    {
        float k = fisheye;
        return d * (1f / (1f + k)) * (1f + k * Vector2.Dot(d, d));
    }

    int HitTest(Vector3 mouse)
    {
        if (Screen.width <= 0 || Screen.height <= 0 || rt == null) return -1;
        Vector2 d = new Vector2(mouse.x / Screen.width, mouse.y / Screen.height) * 2f - Vector2.one;
        Vector2 s = Fish(d);
        if (Mathf.Abs(s.x) > 1f || Mathf.Abs(s.y) > 1f) return -1;

        float canvasW = RefH * rt.width / rt.height;
        float cx = s.x * 0.5f * canvasW;
        float cy = s.y * 0.5f * RefH;
        for (int i = 0; i < 2; i++)
        {
            if (Mathf.Abs(cx - buttonCenters[i].x) <= ButtonSize.x * 0.5f + HitPadding &&
                Mathf.Abs(cy - buttonCenters[i].y) <= ButtonSize.y * 0.5f + HitPadding)
                return i;
        }
        return -1;
    }

    void HandleInput()
    {
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) Select((selected + 1) % 2);
        if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) Select((selected + 1) % 2);
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
        {
            Activate(selected);
            return;
        }

        Vector3 mp = Input.mousePosition;
        int hover = HitTest(mp);
        if (mp != lastMouse)
        {
            lastMouse = mp;
            if (hover >= 0 && hover != selected) Select(hover);
        }
        if (Input.GetMouseButtonDown(0) && hover >= 0)
        {
            Select(hover);
            Activate(hover);
        }
    }

    void Select(int i)
    {
        if (i == selected) return;
        selected = i;
        PlaySfx(hoverClip);
    }

    void Activate(int i)
    {
        if (state != State.Idle) return;
        PlaySfx(clickClip);
        StartCoroutine(i == 0 ? StartRoutine() : QuitRoutine());
    }

    // ------------------------------------------------------------------ flow

    IEnumerator Ramp(float to, float duration)
    {
        float from = power, t = 0f;
        duration = Mathf.Max(0.01f, duration);
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            power = Mathf.Lerp(from, to, Mathf.Clamp01(t / duration));
            yield return null;
        }
        power = to;
    }

    IEnumerator PowerOnRoutine()
    {
        state = State.PoweringOn;
        power = 0f;
        yield return new WaitForSecondsRealtime(0.15f);
        PlaySfx(powerClip);
        yield return Ramp(1f, powerOnTime);
        lastMouse = Input.mousePosition;
        state = State.Idle;
    }

    IEnumerator StartRoutine()
    {
        AsyncOperation op = null;
        if (!overlay)
        {
            op = SceneManager.LoadSceneAsync(gameSceneName);
            if (op == null)
            {
                Debug.LogError("BackroomsMainMenu: could not load scene '" + gameSceneName + "'. Add it to File > Build Settings.");
                yield break;
            }
            op.allowSceneActivation = false;
        }

        state = State.Closing;
        yield return Ramp(0f, powerOffTime);
        yield return new WaitForSecondsRealtime(0.25f);

        if (op != null)
        {
            while (op.progress < 0.9f) yield return null;
            op.allowSceneActivation = true;
        }
        else
        {
            CloseOverlay();
        }
    }

    IEnumerator QuitRoutine()
    {
        state = State.Closing;
        yield return Ramp(0f, powerOffTime);
        yield return new WaitForSecondsRealtime(0.3f);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void CloseOverlay()
    {
        if (ownListener) ownListener.enabled = false;
        RestoreGameState();
        if (lockCursorOnStart) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        Destroy(gameObject);
    }

    void RestoreGameState()
    {
        if (restored || !overlay) return;
        restored = true;
        if (pauseTimeWhileOpen) { Time.timeScale = prevTimeScale; AudioListener.pause = prevPause; }
        if (disableWhileMenuOpen != null)
            foreach (var go in disableWhileMenuOpen) if (go) go.SetActive(true);
    }

    void PlaySfx(AudioClip c)
    {
        if (c != null && sfx != null) sfx.PlayOneShot(c, sfxVolume);
    }

    // ------------------------------------------------------------------ UI helpers

    static RectTransform NewRect(string name, Transform parent, params System.Type[] extra)
    {
        var types = new System.Type[extra.Length + 1];
        types[0] = typeof(RectTransform);
        extra.CopyTo(types, 1);
        var go = new GameObject(name, types);
        go.layer = UILayer;
        var r = go.GetComponent<RectTransform>();
        r.SetParent(parent, false);
        return r;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        r.anchorMin = anchor;
        r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    Text MakeText(string name, Transform parent, string str, int size, Color col, FontStyle style,
                  Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, TextAnchor align)
    {
        var r = NewRect(name, parent, typeof(Text));
        Place(r, anchor, pivot, pos, box);
        var t = r.GetComponent<Text>();
        t.font = uiFont;
        t.text = str;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = col;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = false;
        t.raycastTarget = false;
        return t;
    }

    static Texture2D MakeRadialTexture(Color center)
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Pow(1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy)), 2f);
                px[y * n + x] = new Color(center.r * a, center.g * a, center.b * a, 1f);
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static Texture2D MakeCircleTexture()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * n * 0.5f);
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // ------------------------------------------------------------------ procedural audio

    static AudioClip MakeBlip(string clipName, float f0, float f1, float duration)
    {
        const int sr = 44100;
        int n = Mathf.CeilToInt(sr * duration);
        var d = new float[n];
        float ph = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n;
            ph += 2f * Mathf.PI * Mathf.Lerp(f0, f1, k) / sr;
            float env = Mathf.Min(1f, i / (sr * 0.003f)) * Mathf.Exp(-5f * k);
            d[i] = (Mathf.Sin(ph) + 0.35f * Mathf.Sin(3f * ph)) * 0.5f * env;
        }
        var c = AudioClip.Create(clipName, n, 1, sr, false);
        c.SetData(d, 0);
        return c;
    }

    static AudioClip MakeThump()
    {
        const int sr = 44100;
        int n = sr / 2;
        var d = new float[n];
        var rnd = new System.Random(7);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float body = Mathf.Sin(2f * Mathf.PI * 52f * t) * Mathf.Exp(-t * 9f);
            float hiss = ((float)rnd.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 35f) * 0.35f;
            d[i] = (body * 0.9f + hiss) * Mathf.Min(1f, i / (sr * 0.002f));
        }
        var c = AudioClip.Create("crt_power", n, 1, sr, false);
        c.SetData(d, 0);
        return c;
    }

    static AudioClip MakeHum()
    {
        const int sr = 44100;
        int n = sr * 2; // 2 s = whole cycles of 60/120/180 Hz, so it loops without a click
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            d[i] = (0.5f * Mathf.Sin(2f * Mathf.PI * 60f * t)
                  + 0.25f * Mathf.Sin(2f * Mathf.PI * 120f * t)
                  + 0.12f * Mathf.Sin(2f * Mathf.PI * 180f * t)) * 0.6f;
        }
        var c = AudioClip.Create("crt_hum", n, 1, sr, false);
        c.SetData(d, 0);
        return c;
    }
}
