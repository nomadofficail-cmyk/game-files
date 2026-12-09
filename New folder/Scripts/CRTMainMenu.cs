using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds a complete CRT-style main menu at runtime.
/// Add this component to an empty GameObject in your menu scene.
/// </summary>
[DisallowMultipleComponent]
public class CRTMainMenu : MonoBehaviour
{
    [Header("Game flow")]
    [Tooltip("Exact scene name from Build Settings. Change this to your gameplay scene name.")]
    public string startSceneName = "BackroomsLevel0";

    [Header("Visuals")]
    public bool enableFisheye = true;
    public Color phosphorColor = new Color(0.55f, 1f, 0.68f, 1f);
    public string gameTitle = "BACKROOMS";
    [Range(0f, 0.35f)] public float fisheyeStrength = 0.16f;
    [Range(0f, 1f)] public float scanlineStrength = 0.22f;
    [Range(0f, 1f)] public float vignetteStrength = 0.42f;
    [Range(0f, 0.02f)] public float chromaticAberration = 0.0025f;
    [Range(0f, 0.1f)] public float phosphorFlicker = 0.012f;

    private Text statusText;
    private Button startButton;
    private Button quitButton;
    private Camera menuCamera;
    private Camera outputCamera;
    private RenderTexture menuTexture;
    private RawImage outputImage;
    private int textureWidth;
    private int textureHeight;
    private Font menuFont;
    private int uiLayer;

    private void Awake()
    {
        BuildMenu();
    }

    private void Update()
    {
        EnsureRenderTextureSize();
    }

    private void OnDestroy()
    {
        if (menuTexture != null)
        {
            menuTexture.Release();
            if (Application.isPlaying) Destroy(menuTexture);
            else DestroyImmediate(menuTexture);
            menuTexture = null;
        }
    }

    private void BuildMenu()
    {
        uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer < 0) uiLayer = 5; // Unity's built-in UI layer.

        EnsureEventSystem();
        menuFont = LoadBuiltInFont();
        CreateMenuCamera();

        GameObject canvasObject = new GameObject(
            "CRT Menu Canvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = menuCamera;
        canvas.planeDistance = 1f;
        canvas.sortingOrder = 0;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform root = canvasObject.GetComponent<RectTransform>();
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;

        // Dark phosphor field.
        MakeImage("Phosphor Background", root, Vector2.zero, Vector2.zero,
            Vector2.zero, new Color(0.003f, 0.012f, 0.007f, 1f), true, true);

        // Subtle frame and corner registration marks.
        AddCorner(root, 0.045f, 0.075f, 1f, 1f);
        AddCorner(root, 0.955f, 0.075f, -1f, 1f);
        AddCorner(root, 0.045f, 0.925f, 1f, -1f);
        AddCorner(root, 0.955f, 0.925f, -1f, -1f);
        MakeImage("Upper Rule", root, new Vector2(0.5f, 0.89f), Vector2.zero,
            new Vector2(1460f, 1.5f), new Color(0.21f, 0.58f, 0.34f, 0.24f));
        MakeImage("Lower Rule", root, new Vector2(0.5f, 0.11f), Vector2.zero,
            new Vector2(1460f, 1.5f), new Color(0.21f, 0.58f, 0.34f, 0.2f));

        CreateText("Top Left Label", root, "ANALOG TERMINAL  /  00",
            new Vector2(0.065f, 0.91f), Vector2.zero, new Vector2(500f, 28f),
            15, TextAnchor.MiddleLeft, new Color(0.38f, 0.71f, 0.48f, 0.75f), FontStyle.Normal);
        CreateText("Top Right Label", root, "SIGNAL  89.4 MHz  //  MONO",
            new Vector2(0.935f, 0.91f), Vector2.zero, new Vector2(500f, 28f),
            15, TextAnchor.MiddleRight, new Color(0.38f, 0.71f, 0.48f, 0.75f), FontStyle.Normal);

        // Layered title gives a restrained RGB phosphor ghosting effect.
        Vector2 titleAnchor = new Vector2(0.5f, 0.5f);
        Vector2 titlePos = new Vector2(0f, 166f);
        Vector2 titleSize = new Vector2(1000f, 126f);
        CreateText("Title Ghost Magenta", root, gameTitle, titleAnchor,
            titlePos + new Vector2(-2f, -1f), titleSize, 88, TextAnchor.MiddleCenter,
            new Color(1f, 0.2f, 0.32f, 0.18f), FontStyle.Bold);
        CreateText("Title Ghost Cyan", root, gameTitle, titleAnchor,
            titlePos + new Vector2(2f, 1f), titleSize, 88, TextAnchor.MiddleCenter,
            new Color(0.25f, 0.88f, 1f, 0.17f), FontStyle.Bold);
        Text title = CreateText("Main Title", root, gameTitle, titleAnchor,
            titlePos, titleSize, 88, TextAnchor.MiddleCenter, phosphorColor, FontStyle.Bold);
        Outline titleOutline = title.gameObject.AddComponent<Outline>();
        titleOutline.effectColor = new Color(0.15f, 1f, 0.4f, 0.18f);
        titleOutline.effectDistance = new Vector2(2f, -2f);

        CreateText("Subtitle", root, "LEVEL 0  /  SIGNAL CONTROL",
            titleAnchor, new Vector2(0f, 78f), new Vector2(800f, 30f),
            17, TextAnchor.MiddleCenter, new Color(0.43f, 0.77f, 0.53f, 0.76f), FontStyle.Normal);

        startButton = CreateMenuButton(root, "START", new Vector2(0f, 14f));
        quitButton = CreateMenuButton(root, "QUIT", new Vector2(0f, -66f));
        ConfigureNavigation();

        statusText = CreateText("Status", root, "SYSTEM READY  //  PRESS ENTER",
            titleAnchor, new Vector2(0f, -151f), new Vector2(740f, 28f),
            14, TextAnchor.MiddleCenter, new Color(0.34f, 0.64f, 0.42f, 0.72f), FontStyle.Normal);
        CreateText("Footer Left", root, "NO SAVE DATA REQUIRED",
            new Vector2(0.065f, 0.09f), Vector2.zero, new Vector2(500f, 24f),
            13, TextAnchor.MiddleLeft, new Color(0.25f, 0.53f, 0.34f, 0.62f), FontStyle.Normal);
        CreateText("Footer Right", root, "VIDEO MODE  /  CRT-01",
            new Vector2(0.935f, 0.09f), Vector2.zero, new Vector2(500f, 24f),
            13, TextAnchor.MiddleRight, new Color(0.25f, 0.53f, 0.34f, 0.62f), FontStyle.Normal);

        SetLayerRecursively(canvasObject, uiLayer);
        CreateOutputCanvas();
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(startButton.gameObject);
    }

    private void CreateMenuCamera()
    {
        GameObject cameraObject = new GameObject("CRT Menu Source Camera");
        cameraObject.transform.SetParent(transform, false);
        menuCamera = cameraObject.AddComponent<Camera>();
        menuCamera.clearFlags = CameraClearFlags.SolidColor;
        menuCamera.backgroundColor = Color.black;
        menuCamera.cullingMask = 1 << uiLayer;
        menuCamera.depth = -1000f;
        menuCamera.nearClipPlane = 0.1f;
        menuCamera.farClipPlane = 20f;
        menuCamera.allowHDR = false;
        menuCamera.allowMSAA = false;
        BackroomsRP.PrepareUICamera(menuCamera, uiLayer);   // HDRP: plain black clear, pass-through exposure, no fog / sky
        CreateRenderTexture();
        menuCamera.targetTexture = menuTexture;

        // A second camera displays one full-screen RawImage. The shader warps the
        // whole menu texture, so the fisheye includes text and both buttons and
        // does not depend on the Built-in pipeline's OnRenderImage callback.
        GameObject outputCameraObject = new GameObject("CRT Display Camera");
        outputCameraObject.transform.SetParent(transform, false);
        outputCamera = outputCameraObject.AddComponent<Camera>();
        outputCamera.clearFlags = CameraClearFlags.SolidColor;
        outputCamera.backgroundColor = Color.black;
        outputCamera.cullingMask = 1 << 0; // Output canvas uses Default; content canvas uses UI.
        outputCamera.depth = 1000f;
        outputCamera.nearClipPlane = 0.1f;
        outputCamera.farClipPlane = 20f;
        outputCamera.allowHDR = false;
        outputCamera.allowMSAA = false;
        BackroomsRP.PrepareUICamera(outputCamera, uiLayer);
    }

    private void CreateRenderTexture()
    {
        textureWidth = Mathf.Max(1, Screen.width);
        textureHeight = Mathf.Max(1, Screen.height);
        menuTexture = new RenderTexture(textureWidth, textureHeight, 24, RenderTextureFormat.ARGB32);
        menuTexture.name = "CRT Menu Render Texture";
        menuTexture.filterMode = FilterMode.Bilinear;
        menuTexture.wrapMode = TextureWrapMode.Clamp;
        menuTexture.Create();
    }

    private void EnsureRenderTextureSize()
    {
        if (menuTexture == null || Screen.width == textureWidth && Screen.height == textureHeight) return;

        if (menuTexture != null)
        {
            menuTexture.Release();
            if (Application.isPlaying) Destroy(menuTexture);
            else DestroyImmediate(menuTexture);
        }
        CreateRenderTexture();
        if (menuCamera != null) menuCamera.targetTexture = menuTexture;
        if (outputImage != null) outputImage.texture = menuTexture;
    }

    private void CreateOutputCanvas()
    {
        GameObject outputCanvasObject = new GameObject(
            "CRT Output Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        outputCanvasObject.transform.SetParent(transform, false);

        Canvas outputCanvas = outputCanvasObject.GetComponent<Canvas>();
        outputCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        outputCanvas.worldCamera = outputCamera;
        outputCanvas.planeDistance = 1f;
        outputCanvas.sortingOrder = 0;

        CanvasScaler scaler = outputCanvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject screenObject = new GameObject("Curved CRT Screen", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        screenObject.transform.SetParent(outputCanvasObject.transform, false);
        RectTransform screenRect = screenObject.GetComponent<RectTransform>();
        screenRect.anchorMin = Vector2.zero;
        screenRect.anchorMax = Vector2.one;
        screenRect.offsetMin = Vector2.zero;
        screenRect.offsetMax = Vector2.zero;

        outputImage = screenObject.GetComponent<RawImage>();
        outputImage.texture = menuTexture;
        outputImage.color = Color.white;
        outputImage.raycastTarget = false;

        if (enableFisheye)
        {
            CRTFisheyeEffect effect = screenObject.AddComponent<CRTFisheyeEffect>();
            effect.sourceMaterial = Resources.Load<Material>("CRTFisheye");
            effect.fisheye = fisheyeStrength;
            effect.scanlineStrength = scanlineStrength;
            effect.vignetteStrength = vignetteStrength;
            effect.chromaticAberration = chromaticAberration;
            effect.flickerStrength = phosphorFlicker;
            if (effect.sourceMaterial == null)
                Debug.LogWarning("CRT menu: Assets/Resources/CRTFisheye.mat was not found. The menu will render without the CRT effect.", this);
        }
        else
        {
            outputImage.material = null;
        }
    }

    private Button CreateMenuButton(Transform parent, string label, Vector2 position)
    {
        GameObject buttonObject = new GameObject(label + " Button",
            typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(CRTMenuButtonVisual));
        buttonObject.transform.SetParent(parent, false);
        SetLayerRecursively(buttonObject, uiLayer);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(352f, 62f);

        Image background = buttonObject.GetComponent<Image>();
        background.color = new Color(0.012f, 0.045f, 0.027f, 0.92f);
        background.raycastTarget = true;

        Image accent = MakeImage("Left Phosphor Bar", rect, new Vector2(0f, 0.5f),
            new Vector2(19f, 0f), new Vector2(3f, 27f), new Color(0.19f, 0.65f, 0.34f, 0.72f));
        Text labelText = CreateText("Button Label", rect, label, new Vector2(0.5f, 0.5f),
            new Vector2(0f, 0f), new Vector2(300f, 58f), 24, TextAnchor.MiddleCenter,
            new Color(0.52f, 0.79f, 0.59f, 1f), FontStyle.Bold);
        labelText.raycastTarget = false;

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.None;
        if (label == "START") button.onClick.AddListener(StartGame);
        else button.onClick.AddListener(QuitGame);

        CRTMenuButtonVisual visual = buttonObject.GetComponent<CRTMenuButtonVisual>();
        visual.Setup(background, accent, labelText,
            new Color(0.012f, 0.045f, 0.027f, 0.92f),
            new Color(0.035f, 0.13f, 0.07f, 0.98f),
            new Color(0.52f, 0.79f, 0.59f, 1f), phosphorColor);

        return button;
    }

    private void ConfigureNavigation()
    {
        Navigation startNavigation = new Navigation { mode = Navigation.Mode.Explicit };
        startNavigation.selectOnUp = quitButton;
        startNavigation.selectOnDown = quitButton;
        startButton.navigation = startNavigation;

        Navigation quitNavigation = new Navigation { mode = Navigation.Mode.Explicit };
        quitNavigation.selectOnUp = startButton;
        quitNavigation.selectOnDown = startButton;
        quitButton.navigation = quitNavigation;
    }

    private void StartGame()
    {
        if (string.IsNullOrWhiteSpace(startSceneName))
        {
            SetStatus("START SCENE NOT SET  //  CHECK INSPECTOR");
            Debug.LogWarning("CRT menu: set Start Scene Name on CRTMainMenu.", this);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(startSceneName))
        {
            SetStatus("SCENE NOT IN BUILD SETTINGS");
            Debug.LogError("CRT menu: scene '" + startSceneName + "' could not be loaded. Check its exact name and add it to Build Settings / Build Profiles.", this);
            return;
        }

        SetStatus("LOADING SIGNAL...");
        SceneManager.LoadScene(startSceneName);
    }

    private void QuitGame()
    {
        SetStatus("DISCONNECTING...");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }

    private static void EnsureEventSystem()
    {
        EventSystem current = EventSystem.current;
        if (current == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
            current = eventSystemObject.GetComponent<EventSystem>();
        }

        if (current.GetComponent<BaseInputModule>() != null) return;

        // Support projects using the newer Input System without a hard package dependency.
        System.Type newInputModule = System.Type.GetType(
            "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
        if (newInputModule != null) current.gameObject.AddComponent(newInputModule);
        else current.gameObject.AddComponent<StandaloneInputModule>();
    }

    private static Font LoadBuiltInFont()
    {
        Font font = null;
        try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
        catch (Exception) { /* Some newer Unity versions ship only the legacy runtime font. */ }
        if (font == null)
        {
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch (Exception) { /* Unity version may not include the legacy fallback. */ }
        }
        return font;
    }

    private Text CreateText(string objectName, Transform parent, string value, Vector2 anchor,
        Vector2 position, Vector2 size, int fontSize, TextAnchor alignment, Color color, FontStyle style)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        SetLayerRecursively(textObject, uiLayer);

        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(
            alignment == TextAnchor.MiddleLeft || alignment == TextAnchor.UpperLeft || alignment == TextAnchor.LowerLeft ? 0f :
            alignment == TextAnchor.MiddleRight || alignment == TextAnchor.UpperRight || alignment == TextAnchor.LowerRight ? 1f : 0.5f,
            alignment == TextAnchor.UpperLeft || alignment == TextAnchor.UpperCenter || alignment == TextAnchor.UpperRight ? 1f :
            alignment == TextAnchor.LowerLeft || alignment == TextAnchor.LowerCenter || alignment == TextAnchor.LowerRight ? 0f : 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Text text = textObject.GetComponent<Text>();
        text.text = value;
        text.font = menuFont;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private Image MakeImage(string objectName, Transform parent, Vector2 anchor, Vector2 position,
        Vector2 size, Color color, bool stretch = false, bool blocksRaycasts = false)
    {
        GameObject imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        SetLayerRecursively(imageObject, uiLayer);

        RectTransform rect = imageObject.GetComponent<RectTransform>();
        if (stretch)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
        else
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = blocksRaycasts;
        return image;
    }

    private void AddCorner(Transform parent, float x, float y, float inwardX, float inwardY)
    {
        Vector2 anchor = new Vector2(x, y);
        Color color = new Color(0.28f, 0.68f, 0.39f, 0.5f);

        MakeAnchoredBar("Frame Corner Horizontal", parent, anchor,
            new Vector2(inwardX * 45f, 0f), new Vector2(90f, 2f),
            new Vector2(inwardX > 0f ? 0f : 1f, inwardY > 0f ? 0f : 1f), color);
        MakeAnchoredBar("Frame Corner Vertical", parent, anchor,
            new Vector2(0f, inwardY * 32f), new Vector2(2f, 64f),
            new Vector2(inwardX > 0f ? 0f : 1f, inwardY > 0f ? 0f : 1f), color);
    }

    private void MakeAnchoredBar(string objectName, Transform parent, Vector2 anchor, Vector2 position,
        Vector2 size, Vector2 pivot, Color color)
    {
        Image image = MakeImage(objectName, parent, anchor, Vector2.zero, size, color);
        RectTransform rect = image.rectTransform;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
    }

    private static void SetLayerRecursively(GameObject target, int layer)
    {
        target.layer = layer;
        foreach (Transform child in target.transform)
            SetLayerRecursively(child.gameObject, layer);
    }
}

