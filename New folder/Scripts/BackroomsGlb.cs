using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

// ============================================================================
//  Minimal GLB (glTF 2.0 binary) loader - no packages / plugins needed.
//  Loads: node hierarchy, meshes, skinned meshes + bones + bind poses, materials (base colour,
//  alpha-mask), embedded PNG/JPEG textures. Converts glTF (right-handed) to Unity (left-handed)
//  by mirroring X. Not supported: animations, morph targets, sparse accessors, external files.
// ============================================================================
public static class BackroomsGlb
{
    // skipTexturesFor: materials whose name contains one of these get no texture decoded (saves memory
    // for parts that are hidden anyway). assets: every Mesh / Material / Texture created is added here
    // so the caller can destroy them later.
    public static GameObject Load(byte[] data, string[] skipTexturesFor, List<UnityEngine.Object> assets, float targetHeight = 1.75f)
    {
        if (data == null || data.Length < 28 || BitConverter.ToUInt32(data, 0) != 0x46546C67u)
        {
            Debug.LogError("GLB loader: not a valid .glb file");
            return null;
        }
        int jsonLen = (int)BitConverter.ToUInt32(data, 12);
        string json = Encoding.UTF8.GetString(data, 20, jsonLen);
        int binOff = -1, p = 20 + jsonLen;
        if (p + 8 <= data.Length && BitConverter.ToUInt32(data, p + 4) == 0x004E4942u) binOff = p + 8;

        var c = new Ctx
        {
            root = Json.Parse(json) as Dictionary<string, object>,
            bin = data, binOff = binOff,
            skip = skipTexturesFor ?? new string[0],
            assets = assets ?? new List<UnityEngine.Object>()
        };
        if (c.root == null || binOff < 0) { Debug.LogError("GLB loader: unreadable file"); return null; }
        c.nodes = A(c.root, "nodes"); c.meshes = A(c.root, "meshes"); c.skins = A(c.root, "skins");
        c.materials = A(c.root, "materials"); c.textures = A(c.root, "textures"); c.images = A(c.root, "images");
        c.accessors = A(c.root, "accessors"); c.bufferViews = A(c.root, "bufferViews");
        if (c.nodes == null) return null;

        var rootGo = new GameObject("Employee_GLB");
        var inner = new GameObject("Scene").transform;
        inner.SetParent(rootGo.transform, false);

        // ---- nodes
        int nN = c.nodes.Count;
        var tr = new Transform[nN];
        for (int i = 0; i < nN; i++)
        {
            var nd = O(c.nodes[i]);
            string nm = S(nd, "name");
            tr[i] = new GameObject(string.IsNullOrEmpty(nm) ? "Node_" + i : nm).transform;
            var mat = A(nd, "matrix");
            if (mat != null && mat.Count == 16)
            {
                Matrix4x4 m = ConvM(Floats(mat), 0);
                tr[i].localPosition = m.GetColumn(3);
                tr[i].localRotation = m.rotation;
                tr[i].localScale = m.lossyScale;
            }
            else
            {
                var t = A(nd, "translation"); var r = A(nd, "rotation"); var s = A(nd, "scale");
                if (t != null && t.Count == 3) tr[i].localPosition = new Vector3(-Fl(t[0]), Fl(t[1]), Fl(t[2]));
                if (r != null && r.Count == 4) tr[i].localRotation = new Quaternion(Fl(r[0]), -Fl(r[1]), -Fl(r[2]), Fl(r[3]));
                if (s != null && s.Count == 3) tr[i].localScale = new Vector3(Fl(s[0]), Fl(s[1]), Fl(s[2]));
            }
        }
        var hasParent = new bool[nN];
        for (int i = 0; i < nN; i++)
        {
            var ch = A(O(c.nodes[i]), "children");
            if (ch == null) continue;
            foreach (var o in ch) { int k = (int)(double)o; tr[k].SetParent(tr[i], false); hasParent[k] = true; }
        }
        for (int i = 0; i < nN; i++) if (!hasParent[i]) tr[i].SetParent(inner, false);

        // ---- meshes / skins
        var skinBind = new Dictionary<int, Matrix4x4[]>();
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < nN; i++)
        {
            var nd = O(c.nodes[i]);
            int mi = I(nd, "mesh"); if (mi < 0 || c.meshes == null) continue;
            int si = I(nd, "skin");
            var prims = A(O(c.meshes[mi]), "primitives"); if (prims == null) continue;

            for (int pi = 0; pi < prims.Count; pi++)
            {
                var prim = O(prims[pi]);
                if (I(prim, "mode", 4) != 4) continue;                       // triangles only
                GameObject host = tr[i].gameObject;
                if (prims.Count > 1) { host = new GameObject(tr[i].name + "_" + pi); host.transform.SetParent(tr[i], false); }

                bool skinned = si >= 0;
                Mesh mesh = c.BuildMesh(prim, tr[i].name + "_mesh" + pi, skinned, ref minY, ref maxY);
                if (mesh == null) continue;
                Material mt = c.GetMat(I(prim, "material"));

                if (skinned)
                {
                    var skin = O(c.skins[si]);
                    var joints = A(skin, "joints");
                    var bones = new Transform[joints.Count];
                    for (int j = 0; j < bones.Length; j++) bones[j] = tr[(int)(double)joints[j]];
                    if (!skinBind.TryGetValue(si, out var bp))
                    {
                        bp = new Matrix4x4[bones.Length];
                        int ibm = I(skin, "inverseBindMatrices");
                        if (ibm >= 0) { var f = c.ReadAcc(ibm, out _); for (int j = 0; j < bp.Length; j++) bp[j] = ConvM(f, j * 16); }
                        else for (int j = 0; j < bp.Length; j++) bp[j] = Matrix4x4.identity;
                        skinBind[si] = bp;
                    }
                    mesh.bindposes = bp;
                    var smr = host.AddComponent<SkinnedMeshRenderer>();
                    smr.sharedMesh = mesh;
                    smr.sharedMaterial = mt;
                    smr.bones = bones;
                    int sk = I(skin, "skeleton");
                    smr.rootBone = sk >= 0 ? tr[sk] : bones[0];
                    smr.updateWhenOffscreen = true;                          // never culled by stale bounds
                }
                else
                {
                    host.AddComponent<MeshFilter>().sharedMesh = mesh;
                    host.AddComponent<MeshRenderer>().sharedMaterial = mt;
                }
            }
        }

        // ---- fit to a human height, feet on the ground (bind-pose world position == vertex position)
        if (maxY > minY && targetHeight > 0f)
        {
            float s = targetHeight / (maxY - minY);
            inner.localScale = Vector3.one * s;
            inner.localPosition = new Vector3(0f, -minY * s, 0f);
        }
        return rootGo;
    }

    // ---------------------------------------------------------------- context
    sealed class Ctx
    {
        public Dictionary<string, object> root;
        public byte[] bin; public int binOff;
        public string[] skip;
        public List<UnityEngine.Object> assets;
        public List<object> nodes, meshes, skins, materials, textures, images, accessors, bufferViews;
        readonly Dictionary<int, Texture2D> texCache = new Dictionary<int, Texture2D>();
        readonly Dictionary<int, Material> matCache = new Dictionary<int, Material>();

        public float[] ReadAcc(int ai, out int comps)
        {
            var a = O(accessors[ai]);
            string type = S(a, "type");
            comps = type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : type == "MAT4" ? 16 : 1;
            int ct = I(a, "componentType"), count = I(a, "count");
            bool norm = a.TryGetValue("normalized", out var nv) && nv is bool nb && nb;
            int es = (ct == 5126 || ct == 5125) ? 4 : (ct == 5123 || ct == 5122) ? 2 : 1;
            var res = new float[count * comps];
            int bvi = I(a, "bufferView");
            if (bvi < 0) return res;
            var bv = O(bufferViews[bvi]);
            int stride = I(bv, "byteStride", 0); if (stride <= 0) stride = comps * es;
            int off = binOff + I(bv, "byteOffset", 0) + I(a, "byteOffset", 0);
            for (int i = 0; i < count; i++)
                for (int j = 0; j < comps; j++)
                {
                    int o = off + i * stride + j * es;
                    float v;
                    switch (ct)
                    {
                        case 5126: v = BitConverter.ToSingle(bin, o); break;
                        case 5125: v = BitConverter.ToUInt32(bin, o); break;
                        case 5123: v = BitConverter.ToUInt16(bin, o); if (norm) v /= 65535f; break;
                        case 5122: v = BitConverter.ToInt16(bin, o); if (norm) v /= 32767f; break;
                        case 5121: v = bin[o]; if (norm) v /= 255f; break;
                        case 5120: v = (sbyte)bin[o]; if (norm) v /= 127f; break;
                        default: v = 0f; break;
                    }
                    res[i * comps + j] = v;
                }
            return res;
        }

        public Mesh BuildMesh(Dictionary<string, object> prim, string name, bool skinned, ref float minY, ref float maxY)
        {
            var at = D(prim, "attributes");
            int pa = I(at, "POSITION"); if (pa < 0) return null;
            var pos = ReadAcc(pa, out _);
            int n = pos.Length / 3;

            var v = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(-pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]);
                if (skinned) { if (v[i].y < minY) minY = v[i].y; if (v[i].y > maxY) maxY = v[i].y; }
            }

            var m = new Mesh { name = name };
            if (n > 65535) m.indexFormat = IndexFormat.UInt32;
            m.vertices = v;

            int na = I(at, "NORMAL");
            if (na >= 0)
            {
                var f = ReadAcc(na, out _); var nr = new Vector3[n];
                for (int i = 0; i < n; i++) nr[i] = new Vector3(-f[i * 3], f[i * 3 + 1], f[i * 3 + 2]);
                m.normals = nr;
            }
            int ua = I(at, "TEXCOORD_0");
            if (ua >= 0)
            {
                var f = ReadAcc(ua, out _); var uv = new Vector2[n];
                for (int i = 0; i < n; i++) uv[i] = new Vector2(f[i * 2], 1f - f[i * 2 + 1]);
                m.uv = uv;
            }

            int ia = I(prim, "indices");
            int[] idx;
            if (ia >= 0) { var f = ReadAcc(ia, out _); idx = new int[f.Length]; for (int i = 0; i < idx.Length; i++) idx[i] = (int)f[i]; }
            else { idx = new int[n]; for (int i = 0; i < n; i++) idx[i] = i; }
            for (int i = 0; i + 2 < idx.Length; i += 3) { int t = idx[i + 1]; idx[i + 1] = idx[i + 2]; idx[i + 2] = t; }   // mirrored => flip winding
            m.triangles = idx;

            if (skinned)
            {
                int ja = I(at, "JOINTS_0"), wa = I(at, "WEIGHTS_0");
                if (ja >= 0 && wa >= 0)
                {
                    var jf = ReadAcc(ja, out _); var wf = ReadAcc(wa, out _);
                    var bw = new BoneWeight[n];
                    for (int i = 0; i < n; i++)
                    {
                        var ji = new int[4]; var wi = new float[4];
                        for (int k = 0; k < 4; k++) { ji[k] = (int)jf[i * 4 + k]; wi[k] = wf[i * 4 + k]; }
                        for (int a = 1; a < 4; a++)                              // sort by weight, biggest first
                            for (int b = a; b > 0 && wi[b] > wi[b - 1]; b--)
                            { float tw = wi[b]; wi[b] = wi[b - 1]; wi[b - 1] = tw; int tj = ji[b]; ji[b] = ji[b - 1]; ji[b - 1] = tj; }
                        bw[i] = new BoneWeight
                        {
                            boneIndex0 = ji[0], boneIndex1 = ji[1], boneIndex2 = ji[2], boneIndex3 = ji[3],
                            weight0 = wi[0], weight1 = wi[1], weight2 = wi[2], weight3 = wi[3]
                        };
                    }
                    m.boneWeights = bw;
                }
            }
            if (na < 0) m.RecalculateNormals();
            m.RecalculateBounds();
            assets.Add(m);
            return m;
        }

        public Material GetMat(int mi)
        {
            if (matCache.TryGetValue(mi, out var cached)) return cached;
            var mat = BackroomsRP.CreateLit();

            Color col = Color.white; Texture2D tex = null; float rough = 0.7f, metal = 0f;
            string mode = "OPAQUE"; float cutoff = 0.5f;
            string nm = "Material_" + mi;
            if (mi >= 0 && materials != null && mi < materials.Count)
            {
                var md = O(materials[mi]);
                string n2 = S(md, "name"); if (!string.IsNullOrEmpty(n2)) nm = n2;
                var pbr = D(md, "pbrMetallicRoughness");
                var bf = A(pbr, "baseColorFactor");
                if (bf != null && bf.Count >= 4) col = new Color(Fl(bf[0]), Fl(bf[1]), Fl(bf[2]), Fl(bf[3]));
                rough = F(pbr, "roughnessFactor", 0.7f); metal = F(pbr, "metallicFactor", 0f);
                string al = S(md, "alphaMode"); if (!string.IsNullOrEmpty(al)) mode = al;
                cutoff = F(md, "alphaCutoff", 0.5f);

                bool skipTex = false;
                string low = nm.ToLowerInvariant();
                foreach (var k in skip) if (!string.IsNullOrEmpty(k) && low.Contains(k)) skipTex = true;
                int ti = I(D(pbr, "baseColorTexture"), "index");
                if (!skipTex && ti >= 0) tex = GetTex(ti);
            }
            mat.name = nm;
            BackroomsRP.SetBaseColor(mat, col);
            if (tex != null) BackroomsRP.SetBaseTexture(mat, tex);
            BackroomsRP.SetMetallic(mat, Mathf.Clamp01(metal));
            BackroomsRP.SetSmoothness(mat, Mathf.Clamp01(1f - rough));
            if (mode == "MASK") BackroomsRP.SetAlphaClip(mat, cutoff);
            assets.Add(mat);
            matCache[mi] = mat;
            return mat;
        }

        Texture2D GetTex(int ti)
        {
            if (texCache.TryGetValue(ti, out var cached)) return cached;
            Texture2D tex = null;
            if (textures != null && ti < textures.Count)
            {
                int src = I(O(textures[ti]), "source");
                if (src >= 0 && images != null && src < images.Count)
                {
                    int bvi = I(O(images[src]), "bufferView");
                    if (bvi >= 0)
                    {
                        var bv = O(bufferViews[bvi]);
                        var bytes = new byte[I(bv, "byteLength")];
                        Buffer.BlockCopy(bin, binOff + I(bv, "byteOffset", 0), bytes, 0, bytes.Length);
                        tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                        if (!tex.LoadImage(bytes)) { UnityEngine.Object.DestroyImmediate(tex); tex = null; }
                        else { tex.name = "glb_tex_" + ti; tex.wrapMode = TextureWrapMode.Repeat; tex.anisoLevel = 4; assets.Add(tex); }
                    }
                }
            }
            texCache[ti] = tex;
            return tex;
        }
    }

    // ---------------------------------------------------------------- helpers
    // glTF -> Unity: mirror X. For matrices that is M' = S M S with S = diag(-1,1,1,1).
    static Matrix4x4 ConvM(float[] a, int o)
    {
        var m = new Matrix4x4();
        for (int c = 0; c < 4; c++)
            for (int r = 0; r < 4; r++)
            {
                float v = a[o + c * 4 + r];
                if ((r == 0) ^ (c == 0)) v = -v;
                m[r, c] = v;
            }
        return m;
    }

    static float Fl(object o) { return o is double d ? (float)d : 0f; }
    static float[] Floats(List<object> l) { var f = new float[l.Count]; for (int i = 0; i < f.Length; i++) f[i] = Fl(l[i]); return f; }
    static Dictionary<string, object> O(object o) { return o as Dictionary<string, object>; }
    static Dictionary<string, object> D(Dictionary<string, object> d, string k) { return d != null && d.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null; }
    static List<object> A(Dictionary<string, object> d, string k) { return d != null && d.TryGetValue(k, out var v) ? v as List<object> : null; }
    static int I(Dictionary<string, object> d, string k, int def = -1) { return d != null && d.TryGetValue(k, out var v) && v is double x ? (int)x : def; }
    static float F(Dictionary<string, object> d, string k, float def) { return d != null && d.TryGetValue(k, out var v) && v is double x ? (float)x : def; }
    static string S(Dictionary<string, object> d, string k) { return d != null && d.TryGetValue(k, out var v) ? v as string : null; }

    // ---------------------------------------------------------------- tiny JSON parser
    sealed class Json
    {
        string s; int p;
        public static object Parse(string text) { return new Json { s = text }.Val(); }

        void Ws() { while (p < s.Length && char.IsWhiteSpace(s[p])) p++; }

        object Val()
        {
            Ws();
            char c = s[p];
            if (c == '{')
            {
                p++; var d = new Dictionary<string, object>(); Ws();
                if (s[p] == '}') { p++; return d; }
                while (true)
                {
                    Ws(); string k = Str(); Ws(); p++;               // skip ':'
                    d[k] = Val(); Ws();
                    if (s[p] == ',') { p++; continue; }
                    p++; return d;
                }
            }
            if (c == '[')
            {
                p++; var l = new List<object>(); Ws();
                if (s[p] == ']') { p++; return l; }
                while (true)
                {
                    l.Add(Val()); Ws();
                    if (s[p] == ',') { p++; continue; }
                    p++; return l;
                }
            }
            if (c == '"') return Str();
            if (c == 't') { p += 4; return true; }
            if (c == 'f') { p += 5; return false; }
            if (c == 'n') { p += 4; return null; }
            int st = p;
            while (p < s.Length && "+-0123456789.eE".IndexOf(s[p]) >= 0) p++;
            return double.Parse(s.Substring(st, p - st), CultureInfo.InvariantCulture);
        }

        string Str()
        {
            p++; var sb = new StringBuilder();
            while (s[p] != '"')
            {
                if (s[p] == '\\')
                {
                    p++;
                    switch (s[p])
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'u': sb.Append((char)Convert.ToInt32(s.Substring(p + 1, 4), 16)); p += 4; break;
                        default: sb.Append(s[p]); break;
                    }
                }
                else sb.Append(s[p]);
                p++;
            }
            p++;
            return sb.ToString();
        }
    }
}
