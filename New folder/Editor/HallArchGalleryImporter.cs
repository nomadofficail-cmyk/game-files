#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// ----------------------------------------------------------------------------
//  Hall_Arch_Gallery.obj - automatic import settings (no plugin needed, Unity
//  reads OBJ natively). Applies whenever the file in a Resources folder is
//  (re)imported, so the model always arrives the way the generator expects:
//    * 1 unit = 1 metre, no extra scale
//    * Read/Write ON  (the generator adds colliders at runtime, builds need it)
//    * normals from the file, tangents calculated (the level's wall/carpet
//      materials use normal maps), no mesh compression
//  Menu: Tools > Backrooms > Check Hall Arch Gallery   (validates the model)
// ----------------------------------------------------------------------------
public class HallArchGalleryImporter : AssetPostprocessor
{
    const string FileName = "hall_arch_gallery.obj";

    static bool IsGalleryModel(string path) =>
        path.ToLowerInvariant().EndsWith("/resources/" + FileName);

    void OnPreprocessModel()
    {
        if (!IsGalleryModel(assetPath)) return;
        var importer = assetImporter as ModelImporter;
        if (importer == null) return;

        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.isReadable = true;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.addCollider = false;            // the generator adds its own colliders
    }

    [MenuItem("Tools/Backrooms/Check Hall Arch Gallery")]
    static void Check()
    {
        var prefab = Resources.Load<GameObject>("Hall_Arch_Gallery");
        if (!prefab)
        {
            Debug.LogError("Hall Arch Gallery: Hall_Arch_Gallery.obj was not found in any Resources folder. " +
                           "Copy Hall_Arch_Gallery.obj and Hall_Arch_Gallery.mtl into Assets/Resources.");
            return;
        }

        Bounds b = default;
        bool first = true;
        int tris = 0, renderers = 0;
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            renderers++;
            tris += mf.sharedMesh.triangles.Length / 3;
            Bounds mb = mf.sharedMesh.bounds;
            if (first) { b = mb; first = false; } else b.Encapsulate(mb);
        }

        bool sizeOk = Mathf.Abs(b.size.x - 38.55f) < 0.1f && Mathf.Abs(b.size.z - 38.55f) < 0.1f;
        string msg = "Hall Arch Gallery: " + renderers + " meshes, " + tris + " triangles, size " +
                     b.size.x.ToString("0.00") + " x " + b.size.y.ToString("0.00") + " x " + b.size.z.ToString("0.00") + " m.";
        if (sizeOk) Debug.Log(msg + " OK - fits the 15 x 15 module.");
        else Debug.LogWarning(msg + " Expected about 38.55 x 3.0 x 38.55 m (15 cells of 2.57 m). " +
                              "Check the import scale of the OBJ.");
    }
}
#endif
