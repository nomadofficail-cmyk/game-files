using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  BackroomsLevel0 - SOFA MODEL (IKEA Nockeby)
//  No glTF/GLB plugin needed: the sofa was converted to plain data files that
//  live in Assets/Resources/Sofa/ and are turned into a Mesh + Material at
//  runtime:
//      sofa_mesh.bytes    vertices, normals, UVs, triangles
//      sofa_base.bytes    base colour texture (PNG data)
//      sofa_normal.bytes  normal map (PNG data)
//  If any of these are missing, the old box sofa is used instead.
//
//  Model: "Sofa - IKEA NOCKEBY" by Filipe.Soares (Sketchfab), CC-BY 4.0
//         https://sketchfab.com/3d-models/sofa-ikea-nockeby-db5d6bbf7f34482ca1be89456fcc4070
// ============================================================================
public partial class BackroomsLevel0
{
    [Header("Sofa Model")]
    [Tooltip("Use the IKEA Nockeby sofa from Assets/Resources/Sofa instead of the box sofa. Turn off to get the old sofas back.")]
    public bool useImportedSofaModel = true;
    [Tooltip("1 = real size (about 2.03 m wide, 0.84 m deep, 0.72 m tall). 1.25 = about 2.5 m wide, 0.9 m tall.")]
    [Range(0.5f, 2f)] public float sofaSize = 1.25f;
    [Tooltip("Extra yaw in degrees if the sofa ends up facing the wrong way (try 180).")]
    public float sofaYawOffset = 0f;
    [Tooltip("Fabric roughness. 0 = shiny, 1 = completely matte.")]
    [Range(0f, 1f)] public float sofaRoughness = 0.9f;

    struct SofaSpot
    {
        public Vector2Int tile;
        public Vector3 pos;      // floor point at the centre of the sofa (generator-local)
        public Vector3 facing;   // horizontal direction the seat faces
    }
    readonly List<SofaSpot> sofaSpots = new List<SofaSpot>();

    Mesh sofaMesh;
    Material sofaMat;
    bool sofaLoadTried;

    // Called from AddSofa. Returns true when a model sofa was queued (so the box sofa is skipped).
    bool TryAddSofaModel(Vector2Int tile, Vector3 tileCentre, Vector3 facing)
    {
        if (!useImportedSofaModel || !EnsureSofaAssets()) return false;
        sofaSpots.Add(new SofaSpot { tile = tile, pos = tileCentre + Vector3.up * furnitureYOffset, facing = facing });
        return true;
    }

    bool EnsureSofaAssets()
    {
        if (sofaMesh != null && sofaMat != null) return true;
        if (sofaLoadTried) return false;
        sofaLoadTried = true;

        sofaMesh = LoadSofaMesh();
        if (sofaMesh == null) { Debug.LogWarning("Sofa: Resources/Sofa/sofa_mesh.bytes not found or invalid - using the box sofa."); return false; }
        sofaMat = BuildSofaMaterial();
        return sofaMat != null;
    }

    Mesh LoadSofaMesh()
    {
        var ta = Resources.Load<TextAsset>("Sofa/sofa_mesh");
        if (ta == null) return null;
        byte[] b = ta.bytes;
        if (b.Length < 12 || b[0] != 'S' || b[1] != 'O' || b[2] != 'F' || b[3] != 'A') return null;

        int nv = System.BitConverter.ToInt32(b, 4);
        int ni = System.BitConverter.ToInt32(b, 8);
        if (nv <= 0 || ni <= 0 || b.Length < 12 + nv * 32 + ni * 4) return null;

        var verts = new Vector3[nv];
        var norms = new Vector3[nv];
        var uvs = new Vector2[nv];
        int pOff = 12, nOff = 12 + nv * 12, uOff = 12 + nv * 24, iOff = 12 + nv * 32;
        var tmp = new float[nv * 3];
        System.Buffer.BlockCopy(b, pOff, tmp, 0, nv * 12);
        for (int i = 0; i < nv; i++) verts[i] = new Vector3(tmp[i * 3], tmp[i * 3 + 1], tmp[i * 3 + 2]);
        System.Buffer.BlockCopy(b, nOff, tmp, 0, nv * 12);
        for (int i = 0; i < nv; i++) norms[i] = new Vector3(tmp[i * 3], tmp[i * 3 + 1], tmp[i * 3 + 2]);
        var tmp2 = new float[nv * 2];
        System.Buffer.BlockCopy(b, uOff, tmp2, 0, nv * 8);
        for (int i = 0; i < nv; i++) uvs[i] = new Vector2(tmp2[i * 2], tmp2[i * 2 + 1]);
        var idx = new int[ni];
        System.Buffer.BlockCopy(b, iOff, idx, 0, ni * 4);

        var m = new Mesh { name = "IkeaNockebySofa" };
        if (nv > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(verts);
        m.SetNormals(norms);
        m.SetUVs(0, uvs);
        m.SetTriangles(idx, 0);
        m.RecalculateBounds();
        m.RecalculateTangents();
        return m;
    }

    static Texture2D LoadSofaTexture(string path, bool linear, bool packAsDxt5nm)
    {
        var ta = Resources.Load<TextAsset>(path);
        if (ta == null) return null;
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
        if (!t.LoadImage(ta.bytes, false)) { Object.Destroy(t); return null; }

        if (packAsDxt5nm && !Application.isMobilePlatform)
        {
            // Lit shaders read desktop normal maps from the A (x) and G (y) channels.
            var px = t.GetPixels32();
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, px[i].g, 255, px[i].r);
            t.SetPixels32(px);
        }
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Trilinear;
        t.anisoLevel = 4;
        t.Apply(true);
        return t;
    }

    Material BuildSofaMaterial()
    {
        var m = BackroomsRP.CreateLit("Sofa_Nockeby");
        if (m.shader == null) return null;
        var baseTex = LoadSofaTexture("Sofa/sofa_base", false, false);
        var nrmTex = LoadSofaTexture("Sofa/sofa_normal", true, true);

        BackroomsRP.SetBaseColor(m, Color.white);
        if (baseTex != null) BackroomsRP.SetBaseTexture(m, baseTex);
        if (nrmTex != null) BackroomsRP.SetNormalMap(m, nrmTex, 1f);
        BackroomsRP.SetMetallic(m, 0f);
        BackroomsRP.SetSmoothness(m, 1f - sofaRoughness);
        BackroomsRP.SetDoubleSided(m, true);   // the source material is double sided
        return m;
    }

    // Spawned after generation, parented under the generator (see Generate()).
    void BuildSofaObjects()
    {
        if (sofaSpots.Count == 0 || sofaMesh == null || sofaMat == null) return;

        var root = new GameObject("Sofas");
        root.transform.SetParent(transform, false);
        Vector3 size = sofaMesh.bounds.size;   // pivot is bottom-centre, so x/z are centred

        foreach (var s in sofaSpots)
        {
            var go = new GameObject("Sofa_" + s.tile.x + "_" + s.tile.y);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = s.pos;
            go.transform.localRotation = Quaternion.LookRotation(s.facing, Vector3.up) * Quaternion.Euler(0f, sofaYawOffset, 0f);
            go.transform.localScale = Vector3.one * sofaSize;

            go.AddComponent<MeshFilter>().sharedMesh = sofaMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sofaMat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            // seat block + taller back block (sofa local space: +Z = front, the back is at -Z)
            var seat = go.AddComponent<BoxCollider>();
            seat.center = new Vector3(0f, size.y * 0.30f, 0f);
            seat.size = new Vector3(size.x, size.y * 0.60f, size.z);
            var back = go.AddComponent<BoxCollider>();
            back.center = new Vector3(0f, size.y * 0.5f, -size.z * 0.5f + 0.15f);
            back.size = new Vector3(size.x, size.y, 0.30f);
        }
    }
}
