using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One place that knows about the active render pipeline (Built-in, URP or HDRP).
/// Everything is done by name / reflection, so the project still compiles when the
/// HDRP (or URP) package is not installed, exactly like the old URP reflection code.
///
/// HDRP notes
///  * Lights are physical: intensity is stored in candela. Legacy intensities used by the
///    generator are converted with <see cref="HdrpCandelaPerLegacyIntensity"/>.
///  * Exposure is FIXED (EV100 = <see cref="HdrpExposureEV100"/>) by a runtime Volume, so the
///    level looks the same as it did in Built-in. Change the constants below to re-balance.
///  * RenderSettings fog / ambient are ignored by HDRP, so a runtime Volume carries them.
///  * Menu cameras get a pass-through exposure (see <see cref="PrepareUICamera"/>).
/// </summary>
public static class BackroomsRP
{
    public enum Pipeline { BuiltIn, URP, HDRP }

    // ------------------------------------------------------------------ tuning
    /// <summary>Fixed scene exposure for the game (7 = bright interior, ~150 nits is "white").</summary>
    public static float HdrpExposureEV100 = 7f;
    /// <summary>Legacy point-light intensity 1.0 -> this many candela (tuned for EV100 = 7 and 3 m walls).</summary>
    public static float HdrpCandelaPerLegacyIntensity = 2000f;
    /// <summary>Emissive brightness (nits) that maps to "full white" at the game exposure.</summary>
    public static float HdrpEmissiveNits => HdrpWhiteNits * 3f;
    /// <summary>Luminance that renders as exactly 1.0 at the fixed game exposure.</summary>
    public static float HdrpWhiteNits => 1.2f * Mathf.Pow(2f, HdrpExposureEV100);
    /// <summary>EV100 at which HDRP multiplies by exactly 1 (UI / menu cameras).</summary>
    const float PassThroughEV100 = -0.26303441f;   // log2(1 / 1.2)

    public const string VolumeObjectName = "Backrooms_HDRP_Volume";
    const string MenuVolumeObjectName = "Backrooms_HDRP_MenuVolume";

    // ---------------------------------------------------------------- pipeline
    public static Pipeline Current
    {
        get
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) return Pipeline.BuiltIn;
            return rp.GetType().Name.IndexOf("HDRender", StringComparison.OrdinalIgnoreCase) >= 0
                ? Pipeline.HDRP : Pipeline.URP;
        }
    }
    public static bool IsHDRP => Current == Pipeline.HDRP;
    public static bool IsURP => Current == Pipeline.URP;

    // ----------------------------------------------------------------- shaders
    static Shader FindFirst(params string[] names)
    {
        foreach (var n in names)
        {
            var s = Shader.Find(n);
            if (s != null) return s;
        }
        return null;
    }

    /// <summary>The pipeline's standard opaque PBR shader.</summary>
    public static Shader LitShader()
    {
        switch (Current)
        {
            case Pipeline.HDRP: return FindFirst("HDRP/Lit", "Standard");
            case Pipeline.URP: return FindFirst("Universal Render Pipeline/Lit", "Standard");
            default: return FindFirst("Standard", "Universal Render Pipeline/Lit", "HDRP/Lit");
        }
    }

    /// <summary>Plain flat-colour shader (used for panels that must never depend on lighting).</summary>
    public static Shader UnlitShader()
    {
        switch (Current)
        {
            case Pipeline.HDRP: return FindFirst("HDRP/Lit", "HDRP/Unlit");
            case Pipeline.URP: return FindFirst("Universal Render Pipeline/Unlit", "Unlit/Color", "Sprites/Default");
            default: return FindFirst("Unlit/Color", "Sprites/Default");
        }
    }

    // --------------------------------------------------------------- materials
    public static Material CreateLit(string name = null)
    {
        var sh = LitShader();
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        if (!string.IsNullOrEmpty(name)) m.name = name;
        return m;
    }

    /// <summary>
    /// A flat, always-bright surface. On HDRP this is the Lit shader with a black albedo and an
    /// emissive colour calibrated to the fixed exposure, so "white" stays white.
    /// brightness 1 = full white at the game exposure.
    /// </summary>
    public static Material CreateUnlit(Color color, float brightness = 1f, string name = null)
    {
        var sh = UnlitShader();
        if (sh == null) sh = Shader.Find("Sprites/Default");
        var m = new Material(sh);
        if (!string.IsNullOrEmpty(name)) m.name = name;
        if (IsHDRP && sh.name == "HDRP/Lit")
        {
            SetBaseColor(m, Color.black);
            SetSmoothness(m, 0f);
            SetMetallic(m, 0f);
            SetEmission(m, color, brightness);
        }
        else
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", color);
        }
        return m;
    }

    public static void SetBaseColor(Material m, Color c)
    {
        if (m == null) return;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);     // URP + HDRP
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);             // Built-in
    }

    public static Color GetBaseColor(Material m, Color fallback)
    {
        if (m == null) return fallback;
        if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
        if (m.HasProperty("_Color")) return m.GetColor("_Color");
        return fallback;
    }

    public static void SetBaseTexture(Material m, Texture tex)
    {
        if (m == null) return;
        if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);   // HDRP
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);             // URP
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);             // Built-in
    }

    public static Texture GetBaseTexture(Material m)
    {
        if (m == null) return null;
        if (m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") != null) return m.GetTexture("_BaseColorMap");
        if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null) return m.GetTexture("_BaseMap");
        if (m.HasProperty("_MainTex")) return m.GetTexture("_MainTex");
        return null;
    }

    public static void SetBaseTextureScale(Material m, Vector2 scale)
    {
        if (m == null) return;
        if (m.HasProperty("_BaseColorMap")) m.SetTextureScale("_BaseColorMap", scale);
        if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", scale);
        if (m.HasProperty("_MainTex")) m.SetTextureScale("_MainTex", scale);
        // HDRP also has a dedicated UV tiling vector
        if (m.HasProperty("_UVMappingMask")) { /* keep default (UV0) */ }
    }

    public static void SetSmoothness(Material m, float s)
    {
        if (m == null) return;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", s);          // URP + HDRP
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", s);          // Built-in
    }

    public static void SetMetallic(Material m, float v)
    {
        if (m != null && m.HasProperty("_Metallic")) m.SetFloat("_Metallic", v);
    }

    public static void SetNormalMap(Material m, Texture normal, float scale = 1f)
    {
        if (m == null || normal == null) return;
        if (m.HasProperty("_NormalMap"))          // HDRP
        {
            m.SetTexture("_NormalMap", normal);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", scale);
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        }
        else if (m.HasProperty("_BumpMap"))       // Built-in + URP
        {
            m.SetTexture("_BumpMap", normal);
            if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", scale);
            m.EnableKeyword("_NORMALMAP");
        }
    }

    /// <summary>Render both faces (door leaves, sofa cloth ...).</summary>
    public static void SetDoubleSided(Material m, bool on = true)
    {
        if (m == null) return;
        if (m.HasProperty("_DoubleSidedEnable"))   // HDRP
        {
            m.SetFloat("_DoubleSidedEnable", on ? 1f : 0f);
            if (m.HasProperty("_CullMode")) m.SetFloat("_CullMode", on ? 0f : 2f);
            if (m.HasProperty("_CullModeForward")) m.SetFloat("_CullModeForward", on ? 0f : 2f);
            if (m.HasProperty("_TransparentCullMode")) m.SetFloat("_TransparentCullMode", on ? 0f : 2f);
            if (m.HasProperty("_DoubleSidedNormalMode")) m.SetFloat("_DoubleSidedNormalMode", 1f);   // 1 = Mirror
            if (m.HasProperty("_DoubleSidedConstants")) m.SetVector("_DoubleSidedConstants", on ? new Vector4(1f, 1f, -1f, 0f) : new Vector4(1f, 1f, 1f, 0f));
            if (on) m.EnableKeyword("_DOUBLESIDED_ON"); else m.DisableKeyword("_DOUBLESIDED_ON");
        }
        else if (m.HasProperty("_Cull"))           // URP
        {
            m.SetFloat("_Cull", on ? 0f : 2f);
        }
    }

    /// <summary>Opaque alpha-tested (cut-out) surface. Works for Built-in, URP and HDRP.</summary>
    public static void SetAlphaClip(Material m, float cutoff = 0.5f)
    {
        if (m == null) return;
        if (m.HasProperty("_AlphaCutoffEnable"))   // HDRP
        {
            m.SetFloat("_AlphaCutoffEnable", 1f);
            if (m.HasProperty("_AlphaCutoff")) m.SetFloat("_AlphaCutoff", cutoff);
            if (m.HasProperty("_SurfaceType")) m.SetFloat("_SurfaceType", 0f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = 2450;
            return;
        }
        if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 1f);   // URP
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
        if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 1f);             // Built-in cutout
        if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
        m.EnableKeyword("_ALPHATEST_ON");
        m.renderQueue = 2450;
    }

    /// <summary>
    /// Self-illumination. 'intensity' is a legacy-style multiplier (1 = the colour as is).
    /// On HDRP it is converted to nits for the fixed exposure.
    /// </summary>
    public static void SetEmission(Material m, Color color, float intensity = 1f)
    {
        if (m == null) return;
        if (m.HasProperty("_EmissiveColor"))       // HDRP
        {
            if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
            if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 1f);
            var c = color.linear * (intensity * HdrpEmissiveNits / 3f);
            c.a = 1f;
            m.SetColor("_EmissiveColor", c);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else if (m.HasProperty("_EmissionColor"))  // Built-in + URP
        {
            m.SetColor("_EmissionColor", color * intensity);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
    }

    // ------------------------------------------------------------------ lights
    static Type hdLightType, hdLightUnitType, hdCameraType;
    static PropertyInfo hdIntensityProp, hdLightUnitProp;
    static bool hdLookedUp;

    static void LookupHd()
    {
        if (hdLookedUp) return;
        hdLookedUp = true;
        const string asm = ", Unity.RenderPipelines.HighDefinition.Runtime";
        hdLightType = Type.GetType("UnityEngine.Rendering.HighDefinition.HDAdditionalLightData" + asm);
        hdLightUnitType = Type.GetType("UnityEngine.Rendering.HighDefinition.LightUnit" + asm);
        hdCameraType = Type.GetType("UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData" + asm);
        if (hdLightType != null)
        {
            hdIntensityProp = hdLightType.GetProperty("intensity");
            hdLightUnitProp = hdLightType.GetProperty("lightUnit");
        }
    }

    static Component GetOrAddHdLight(Light l)
    {
        LookupHd();
        if (hdLightType == null || l == null) return null;
        var hd = l.GetComponent(hdLightType);
        if (hd == null) hd = l.gameObject.AddComponent(hdLightType);
        return hd;
    }

    /// <summary>Call once right after a Light was created. Sets up HDRP physical light data.</summary>
    public static void InitLight(Light l)
    {
        if (!IsHDRP || l == null) return;
        try
        {
            var hd = GetOrAddHdLight(l);
            if (hd != null && hdLightUnitProp != null && hdLightUnitType != null)
                hdLightUnitProp.SetValue(hd, Enum.Parse(hdLightUnitType, "Candela"));
        }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: could not init HDRP light data: " + e.Message); }
    }

    /// <summary>Set a light's brightness using the generator's legacy scale (works in every pipeline).</summary>
    public static void SetLightIntensity(Light l, float legacyIntensity)
    {
        if (l == null) return;
        if (!IsHDRP) { l.intensity = legacyIntensity; return; }
        try
        {
            LookupHd();
            if (hdLightType == null || hdIntensityProp == null) { l.intensity = legacyIntensity; return; }
            var hd = l.GetComponent(hdLightType);
            if (hd == null) { InitLight(l); hd = l.GetComponent(hdLightType); }
            if (hd != null) hdIntensityProp.SetValue(hd, legacyIntensity * HdrpCandelaPerLegacyIntensity);
        }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: SetLightIntensity failed: " + e.Message); }
    }

    /// <summary>
    /// HDRP only: softness of a light's shadows (0..1). Sets the light's shape radius, which is what HDRP uses
    /// for the penumbra of a punctual light (Light &gt; Shape &gt; Radius). Leaves the light untouched on the other
    /// pipelines and on HDRP versions that do not expose the property.
    /// The filtering itself (PCF / PCSS) is the HDRP asset's "Shadow &gt; Filtering Quality".
    /// </summary>
    public static void SetShadowSoftness(Light l, float softness)
    {
        if (!IsHDRP || l == null || softness <= 0f) return;
        try
        {
            LookupHd();
            if (hdLightType == null) return;
            var hd = l.GetComponent(hdLightType);
            if (hd == null) return;
            var radius = hdLightType.GetProperty("shadowRadius");
            if (radius != null && radius.CanWrite) radius.SetValue(hd, Mathf.Clamp01(softness) * 0.3f);
        }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: could not set shadow softness: " + e.Message); }
    }

    static PropertyInfo hdDimmerProp;
    static bool hdDimmerLooked;

    /// <summary>
    /// Smooth brightness multiplier 0..1 for a light WITHOUT touching its unit / intensity (HDRP: HDAdditionalLightData.lightDimmer).
    /// Returns false when the pipeline has no dimmer (the caller then scales Light.intensity itself).
    /// </summary>
    public static bool SetLightDimmer(Light l, float dimmer)
    {
        if (!IsHDRP || l == null) return false;
        try
        {
            LookupHd();
            if (hdLightType == null) return false;
            if (!hdDimmerLooked) { hdDimmerLooked = true; hdDimmerProp = hdLightType.GetProperty("lightDimmer"); }
            if (hdDimmerProp == null || !hdDimmerProp.CanWrite) return false;
            var hd = l.GetComponent(hdLightType);
            if (hd == null) return false;
            hdDimmerProp.SetValue(hd, dimmer);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Turns a freshly created Light into an HDRP rectangle area light (size in metres, brightness as luminance in nits).
    /// Returns false when that is not possible (not HDRP / HDRP version without the needed API); the caller then falls back to a point light.
    /// </summary>
    public static bool InitAreaLight(Light l, Vector2 size, float nits)
    {
        if (!IsHDRP || l == null) return false;
        try
        {
            LookupHd();
            if (hdLightType == null || hdLightUnitProp == null || hdLightUnitType == null || hdIntensityProp == null) return false;
            var hd = GetOrAddHdLight(l);
            if (hd == null) return false;
            const string asm = ", Unity.RenderPipelines.HighDefinition.Runtime";

            // HDRP 12+: the type lives in HDAdditionalLightData.type (HDLightType.Area). Older: the legacy Light.type.
            var hdTypeEnum = Type.GetType("UnityEngine.Rendering.HighDefinition.HDLightType" + asm);
            var typeProp = hdLightType.GetProperty("type");
            if (hdTypeEnum != null && typeProp != null && typeProp.CanWrite) typeProp.SetValue(hd, Enum.Parse(hdTypeEnum, "Area"));
            if (l.type != LightType.Rectangle) l.type = LightType.Rectangle;

            var shapeEnum = Type.GetType("UnityEngine.Rendering.HighDefinition.AreaLightShape" + asm);
            var shapeProp = hdLightType.GetProperty("areaLightShape");
            if (shapeEnum != null && shapeProp != null && shapeProp.CanWrite) shapeProp.SetValue(hd, Enum.Parse(shapeEnum, "Rectangle"));

            hdLightUnitProp.SetValue(hd, Enum.Parse(hdLightUnitType, "Nits"));
            var setSize = hdLightType.GetMethod("SetAreaLightSize", new[] { typeof(Vector2) });
            if (setSize != null) setSize.Invoke(hd, new object[] { size });
            hdIntensityProp.SetValue(hd, nits);
            return l.type == LightType.Rectangle;
        }
        catch (Exception e)
        {
            Debug.LogWarning("BackroomsRP: could not create an HDRP area light (" + e.Message + "). Falling back to a point light.");
            return false;
        }
    }

    // ------------------------------------------------------------- environment
    static GameObject envVolumeGO;

    /// <summary>
    /// Fog + ambient + exposure for HDRP (RenderSettings fog/ambient do nothing there).
    /// legacyExp2Density is the old RenderSettings.fogDensity (exp^2 mode).
    /// ambient is only used when 'pitchBlack' is false.
    /// Returns true when HDRP handled it (callers may still set RenderSettings for other pipelines).
    /// </summary>
    public static bool ApplyEnvironment(Color fogColor, float legacyExp2Density, Color ambient, bool pitchBlack)
    {
        if (!IsHDRP) return false;
        try
        {
            var vol = EnsureVolume(ref envVolumeGO, VolumeObjectName, 0, 50f, out var profile);
            if (vol == null) return true;

            // Exposure: fixed
            var exposure = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.Exposure");
            SetEnumParam(exposure, "mode", "Fixed");
            SetParam(exposure, "fixedExposure", HdrpExposureEV100);

            // Fog: exp^2 density -> HDRP attenuation distance
            var fog = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.Fog");
            SetParam(fog, "enabled", true);
            SetEnumParam(fog, "colorMode", "ConstantColor");
            SetParam(fog, "color", fogColor);
            float mfp = Mathf.Clamp(0.6f / Mathf.Max(0.0005f, legacyExp2Density), 5f, 500f);
            SetParam(fog, "meanFreePath", mfp);
            SetParam(fog, "baseHeight", 200f);        // everything in the level lies below the fog base height
            SetParam(fog, "maximumHeight", 400f);
            SetParam(fog, "enableVolumetricFog", false);

            // Ambient light: gradient sky as a flat ambient colour (or none = pure black)
            var env = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.VisualEnvironment");
            if (pitchBlack)
            {
                SetParam(env, "skyType", 0);
            }
            else
            {
                int gradient = EnumValue("UnityEngine.Rendering.HighDefinition.SkyType", "Gradient", 3);
                SetParam(env, "skyType", gradient);
                var grad = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.GradientSky");
                float peak = Mathf.Max(ambient.maxColorComponent, 0.0001f);
                Color flat = new Color(ambient.r / peak, ambient.g / peak, ambient.b / peak, 1f);
                TrySetParam(grad, "top", flat);
                TrySetParam(grad, "middle", flat);
                TrySetParam(grad, "bottom", flat);
                TrySetParam(grad, "gradientDiffusion", 1f);
                TrySetEnumParam(grad, "skyIntensityMode", "Lux");
                // legacy ambient 'a' lit a white surface to 'a'; HDRP needs ~482 lux per 1.0 at EV100 = 7
                TrySetParam(grad, "desiredLuxValue", ambient.grayscale * HdrpWhiteNits * Mathf.PI);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("BackroomsRP: HDRP environment setup failed (" + e.Message + "). " +
                             "Add a global Volume with Exposure (Fixed) and Fog manually.");
        }
        return true;
    }

    /// <summary>Make a freshly created camera behave on HDRP.</summary>
    public static void EnsureHdCamera(Camera cam)
    {
        if (!IsHDRP || cam == null) return;
        try
        {
            LookupHd();
            if (hdCameraType != null && cam.GetComponent(hdCameraType) == null) cam.gameObject.AddComponent(hdCameraType);
        }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: EnsureHdCamera: " + e.Message); }
    }

    static GameObject menuVolumeGO;

    /// <summary>
    /// For the private cameras that draw the menu UI into a RenderTexture / the screen.
    /// HDRP would otherwise run exposure, fog, sky and post-processing on top of the UI.
    /// This clears to plain black and gives those cameras their own volume layer whose
    /// fixed exposure multiplies by exactly 1.
    /// </summary>
    public static void PrepareUICamera(Camera cam, int uiLayer)
    {
        if (!IsHDRP || cam == null) return;
        try
        {
            LookupHd();
            EnsureHdCamera(cam);
            var hd = hdCameraType != null ? cam.GetComponent(hdCameraType) : null;
            if (hd != null)
            {
                SetEnumProperty(hd, "clearColorMode", "Color");
                SetProperty(hd, "backgroundColorHDR", Color.black);
                SetProperty(hd, "volumeLayerMask", (LayerMask)(1 << uiLayer));
                SetEnumProperty(hd, "antialiasing", "None");
                SetProperty(hd, "stopNaNs", false);
                SetProperty(hd, "dithering", false);
            }
            cam.allowHDR = false;

            var vol = EnsureVolume(ref menuVolumeGO, MenuVolumeObjectName, uiLayer, 100f, out var profile);
            if (vol == null) return;
            var exposure = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.Exposure");
            SetEnumParam(exposure, "mode", "Fixed");
            SetParam(exposure, "fixedExposure", PassThroughEV100);
            var fog = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.Fog");
            SetParam(fog, "enabled", false);
            var env = GetOrAddComponent(profile, "UnityEngine.Rendering.HighDefinition.VisualEnvironment");
            SetParam(env, "skyType", 0);
        }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: PrepareUICamera: " + e.Message); }
    }

    // ----------------------------------------------------- reflection plumbing
    static Component EnsureVolume(ref GameObject holder, string objName, int layer, float priority, out object profile)
    {
        profile = null;
        if (holder == null)
        {
            var existing = GameObject.Find(objName);
            holder = existing != null ? existing : new GameObject(objName);
            holder.layer = layer;
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(holder);
        }
        var volume = holder.GetComponent<Volume>();
        if (volume == null) volume = holder.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = priority;
        volume.weight = 1f;
        if (volume.sharedProfile == null || volume.sharedProfile.name != objName + "_Profile")
        {
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            p.name = objName + "_Profile";
            volume.sharedProfile = p;
        }
        profile = volume.sharedProfile;
        return volume;
    }

    static object GetOrAddComponent(object profileObj, string typeName)
    {
        var profile = (VolumeProfile)profileObj;
        var t = Type.GetType(typeName + ", Unity.RenderPipelines.HighDefinition.Runtime");
        if (t == null) throw new Exception("type not found: " + typeName);
        foreach (var c in profile.components) if (c != null && c.GetType() == t) { c.active = true; return c; }
        var comp = profile.Add(t, true);
        comp.active = true;
        return comp;
    }

    static object GetParamObject(object comp, string field)
    {
        var f = comp.GetType().GetField(field, BindingFlags.Public | BindingFlags.Instance);
        if (f == null) throw new Exception(comp.GetType().Name + "." + field + " not found");
        return f.GetValue(comp);
    }

    // Sets VolumeParameter<T>.value and marks it overridden.
    static void SetParam(object comp, string field, object value)
    {
        var p = GetParamObject(comp, field);
        var pt = p.GetType();
        var valueProp = pt.GetProperty("value");
        var target = valueProp.PropertyType;
        object v = value;
        if (target.IsEnum && value is int iv) v = Enum.ToObject(target, iv);
        else if (value != null && target != value.GetType()) v = Convert.ChangeType(value, target);
        valueProp.SetValue(p, v);
        pt.GetProperty("overrideState").SetValue(p, true);
    }

    static void TrySetParam(object comp, string field, object value)
    {
        try { SetParam(comp, field, value); }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: skipped " + field + " (" + e.Message + ")"); }
    }

    static void TrySetEnumParam(object comp, string field, string name)
    {
        try { SetEnumParam(comp, field, name); }
        catch (Exception e) { Debug.LogWarning("BackroomsRP: skipped " + field + " (" + e.Message + ")"); }
    }

    static void SetEnumParam(object comp, string field, string enumName)
    {
        var p = GetParamObject(comp, field);
        var pt = p.GetType();
        var valueProp = pt.GetProperty("value");
        valueProp.SetValue(p, Enum.Parse(valueProp.PropertyType, enumName));
        pt.GetProperty("overrideState").SetValue(p, true);
    }

    static int EnumValue(string typeName, string name, int fallback)
    {
        try
        {
            var t = Type.GetType(typeName + ", Unity.RenderPipelines.HighDefinition.Runtime");
            if (t != null) return (int)Enum.Parse(t, name);
        }
        catch { }
        return fallback;
    }

    static void SetProperty(object obj, string prop, object value)
    {
        var p = obj.GetType().GetProperty(prop);
        if (p != null && p.CanWrite) { try { p.SetValue(obj, value); } catch { } }
    }

    static void SetEnumProperty(object obj, string prop, string enumName)
    {
        var p = obj.GetType().GetProperty(prop);
        if (p == null || !p.CanWrite) return;
        try { p.SetValue(obj, Enum.Parse(p.PropertyType, enumName)); } catch { }
    }
}
