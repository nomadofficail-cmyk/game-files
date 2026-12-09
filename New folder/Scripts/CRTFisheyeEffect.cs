using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Applies the CRT glass effect to a full-screen RawImage fed by a RenderTexture.
/// This approach warps the whole menu (including the buttons) and avoids relying
/// on Camera.OnRenderImage, so it is suitable for Built-in and many URP setups.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RawImage))]
public class CRTFisheyeEffect : MonoBehaviour
{
    [Tooltip("Material using the Custom/CRT Fisheye shader. If unset, it loads Resources/CRTFisheye.")]
    public Material sourceMaterial;
    [Range(0f, 0.35f)] public float fisheye = 0.16f;
    [Range(0f, 1f)] public float scanlineStrength = 0.22f;
    [Range(0f, 1f)] public float vignetteStrength = 0.42f;
    [Range(0f, 0.02f)] public float chromaticAberration = 0.0025f;
    [Range(0f, 0.1f)] public float flickerStrength = 0.012f;

    private RawImage targetImage;
    private Material runtimeMaterial;

    private void OnEnable()
    {
        targetImage = GetComponent<RawImage>();
        CreateMaterial();
    }

    private void CreateMaterial()
    {
        if (runtimeMaterial != null) return;
        if (sourceMaterial == null) sourceMaterial = Resources.Load<Material>("CRTFisheye");
        if (sourceMaterial != null)
            runtimeMaterial = new Material(sourceMaterial) { hideFlags = HideFlags.HideAndDontSave };
        else
        {
            Shader shader = Shader.Find("Custom/CRT Fisheye");
            if (shader != null)
                runtimeMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        if (targetImage != null && runtimeMaterial != null)
            targetImage.material = runtimeMaterial;
    }

    private void Update()
    {
        if (targetImage == null) targetImage = GetComponent<RawImage>();
        if (runtimeMaterial == null) CreateMaterial();
        if (runtimeMaterial == null) return;

        runtimeMaterial.SetFloat("_Fisheye", fisheye);
        runtimeMaterial.SetFloat("_ScanlineStrength", scanlineStrength);
        runtimeMaterial.SetFloat("_VignetteStrength", vignetteStrength);
        runtimeMaterial.SetFloat("_ChromaticAberration", chromaticAberration);
        runtimeMaterial.SetFloat("_FlickerStrength", flickerStrength);
        runtimeMaterial.SetFloat("_TimeSeconds", Application.isPlaying ? Time.time : Time.realtimeSinceStartup);
    }

    private void OnDisable()
    {
        if (targetImage != null && targetImage.material == runtimeMaterial)
            targetImage.material = null;
        if (runtimeMaterial == null) return;
        if (Application.isPlaying) Destroy(runtimeMaterial);
        else DestroyImmediate(runtimeMaterial);
        runtimeMaterial = null;
    }
}
