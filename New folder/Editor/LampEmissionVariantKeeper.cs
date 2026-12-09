#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// ----------------------------------------------------------------------------
//  HDRP shader-variant keeper + project check.
//
//  The level builds all of its materials at runtime and switches keywords on
//  them (_NORMALMAP, _ALPHATEST_ON, _DOUBLESIDED_ON ...). Player builds strip every
//  shader variant that no material in the build uses, and a keyword enabled at
//  runtime is invisible to that collector, so the normal maps / cut-out marks /
//  double sided doors would silently disappear in a build.
//
//  This tool creates small "keeper" materials in Assets/Resources/HDRPVariantKeeper.
//  Everything under Resources ships with the build, so the variants they use are kept.
//
//  Menu:  Tools > Backrooms > HDRP > Create Variant Keeper Materials
//         Tools > Backrooms > HDRP > Check Project
//  It also runs once automatically when the project is opened with HDRP active.
// ----------------------------------------------------------------------------
[InitializeOnLoad]
public static class LampEmissionVariantKeeper
{
    const string Folder = "Assets/Resources/HDRPVariantKeeper";

    static LampEmissionVariantKeeper()
    {
        EditorApplication.delayCall += () =>
        {
            if (!IsHdrp()) return;
            if (!Directory.Exists(Folder)) CreateKeepers(false);
        };
    }

    static bool IsHdrp()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        return rp != null && rp.GetType().Name.IndexOf("HDRender", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    [MenuItem("Tools/Backrooms/HDRP/Create Variant Keeper Materials")]
    static void CreateKeepersMenu() => CreateKeepers(true);

    static void CreateKeepers(bool log)
    {
        var lit = Shader.Find("HDRP/Lit");
        if (lit == null)
        {
            if (log) Debug.LogWarning("Backrooms HDRP: shader 'HDRP/Lit' not found. Install the High Definition RP package and assign an HDRP asset first.");
            return;
        }

        if (!Directory.Exists(Folder)) Directory.CreateDirectory(Folder);

        // name, keywords, float properties
        Make(lit, "Keeper_Plain", new string[0], new (string, float)[0]);
        Make(lit, "Keeper_NormalMap", new[] { "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE" }, new (string, float)[0]);
        Make(lit, "Keeper_NormalMap_DoubleSided", new[] { "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_DOUBLESIDED_ON" },
             new[] { ("_DoubleSidedEnable", 1f), ("_CullMode", 0f), ("_CullModeForward", 0f), ("_DoubleSidedNormalMode", 1f) });
        Make(lit, "Keeper_AlphaTest", new[] { "_ALPHATEST_ON" }, new[] { ("_AlphaCutoffEnable", 1f), ("_AlphaCutoff", 0.5f) });
        Make(lit, "Keeper_AlphaTest_NormalMap", new[] { "_ALPHATEST_ON", "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE" },
             new[] { ("_AlphaCutoffEnable", 1f), ("_AlphaCutoff", 0.5f) });
        Make(lit, "Keeper_Emissive", new string[0], new[] { ("_UseEmissiveIntensity", 0f) });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        if (log) Debug.Log("Backrooms HDRP: variant keeper materials written to " + Folder);
    }

    static void Make(Shader lit, string name, string[] keywords, (string, float)[] floats)
    {
        string path = Folder + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(lit) { name = name };
        else m.shader = lit;

        foreach (var (prop, v) in floats)
            if (m.HasProperty(prop)) m.SetFloat(prop, v);
        foreach (var k in keywords) m.EnableKeyword(k);
        if (name == "Keeper_Emissive" && m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.white);

        // Let HDRP finish the keyword state itself when its editor API is reachable.
        TryResetHdrpKeywords(m);
        foreach (var k in keywords) m.EnableKeyword(k);    // ensure ours survive the reset

        if (isNew) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
    }

    static void TryResetHdrpKeywords(Material m)
    {
        try
        {
            var t = Type.GetType("UnityEditor.Rendering.HighDefinition.HDShaderUtils, Unity.RenderPipelines.HighDefinition.Editor");
            var mi = t?.GetMethod("ResetMaterialKeywords", new[] { typeof(Material) });
            mi?.Invoke(null, new object[] { m });
        }
        catch (Exception) { /* optional */ }
    }

    [MenuItem("Tools/Backrooms/HDRP/Check Project")]
    static void Check()
    {
        int problems = 0;
        var rp = GraphicsSettings.currentRenderPipeline;
        if (rp == null) { Debug.LogWarning("Backrooms HDRP: no render pipeline asset assigned (Project Settings > Graphics). The project is still on Built-in."); problems++; }
        else if (!IsHdrp()) { Debug.LogWarning("Backrooms HDRP: the active pipeline is '" + rp.GetType().Name + "', not HDRP."); problems++; }

        if (Shader.Find("HDRP/Lit") == null) { Debug.LogWarning("Backrooms HDRP: shader 'HDRP/Lit' not found - install com.unity.render-pipelines.high-definition."); problems++; }

        var fog = Shader.Find("Backrooms/WindowFog");
        if (fog == null) { Debug.LogWarning("Backrooms HDRP: shader 'Backrooms/WindowFog' not found."); problems++; }
        else if (ShaderUtil.ShaderHasError(fog)) { Debug.LogWarning("Backrooms HDRP: 'Backrooms/WindowFog' has compile errors - check the include paths for your HDRP version."); problems++; }
        else if (!fog.isSupported) { Debug.LogWarning("Backrooms HDRP: 'Backrooms/WindowFog' is not supported by the active pipeline."); problems++; }

        foreach (var s in new[] { "Backrooms/WindowRain", "Backrooms/CRTMenu", "Backrooms/VHSPause", "Custom/CRT Fisheye" })
        {
            var sh = Shader.Find(s);
            if (sh == null) { Debug.LogWarning("Backrooms HDRP: shader '" + s + "' not found."); problems++; }
            else if (ShaderUtil.ShaderHasError(sh)) { Debug.LogWarning("Backrooms HDRP: shader '" + s + "' has compile errors."); problems++; }
        }

        if (!Directory.Exists(Folder)) { Debug.LogWarning("Backrooms HDRP: no variant keeper materials yet. Run Tools > Backrooms > HDRP > Create Variant Keeper Materials."); problems++; }

        if (problems == 0) Debug.Log("Backrooms HDRP: project check passed.");
    }
}
#endif
