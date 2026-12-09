using UnityEngine;

// ============================================================================
//  Necktie physics for the employee entity (only the tie - nothing else is simulated).
//
//  The tie is a few separate shells inside the Wolf3D_Outfit_Top mesh. Their vertex indices are stored in
//  Resources/employee_tie.json ("knot" stays rigid on the neck, "body" is the hanging part).
//  At setup:
//    - a chain of 'Points' extra bones is created down the middle of the tie,
//    - the body vertices are re-skinned to those bones (the rest of the jacket is untouched),
//  every frame (BackroomsEmployee.LateUpdate, after the animation):
//    - the top particle is pinned to the chest, the others are simulated (verlet: gravity, drag, fixed
//      segment length, a soft spring back to the rest shape, and the chest as a wall so the tie never goes
//      through the body) in world space, so it swings / lags / flies back when the entity walks, turns or runs,
//    - the bones follow the particles.
//  The extra bones are NOT children of the (non-uniformly scaled) model, so nothing gets sheared.
// ============================================================================
public sealed class BackroomsEmployeeTie
{
    public const string ResourceName = "employee_tie";

    // ---- feel (tweak here)
    const int   Points      = 8;       // particles / bones along the tie
    const float Gravity     = 9.81f;   // m/s^2
    const float Drag        = 2.2f;    // air drag (1/s) - higher = calmer
    const float Stiffness   = 7f;      // 1/s, pull back to the rest shape (the tie is fabric, not a rope); lower toward the tip
    const float TipLoosen   = 0.75f;   // 0..1: how much looser the tip is than the top
    const int   Iterations  = 6;       // distance-constraint passes per sub-step
    const float SubStep     = 1f / 90f;
    const float ChestSkin   = 0.002f;  // m, tolerance: how far into the chest surface the tie may sink

    [System.Serializable]
    public class Data { public int vertexCount; public int[] knot; public int[] body; }

    Transform torso;                               // Spine2: the tie hangs from it
    Transform root;                                // holder of the tie bones (unscaled)
    Transform[] bones;
    Mesh mesh;
    readonly Vector3[] pos = new Vector3[Points], prev = new Vector3[Points];
    readonly Vector3[] restLocal = new Vector3[Points];          // rest position in torso space
    readonly Vector3[] refDirLocal = new Vector3[Points];        // rest segment direction in torso space
    readonly float[] segLen = new float[Points];
    Vector3 fwdLocal;                              // chest-forward axis in torso space
    Vector3 lastTorsoPos;
    bool ready;

    public static BackroomsEmployeeTie Create(SkinnedMeshRenderer smr, Transform torsoBone, Transform holder, Transform modelRoot)
    {
        var ta = Resources.Load<TextAsset>(ResourceName);
        if (ta == null) { Debug.LogWarning("Employee tie: Assets/Resources/" + ResourceName + ".json not found - no tie physics."); return null; }
        Data d = null;
        try { d = JsonUtility.FromJson<Data>(ta.text); } catch (System.Exception) { }
        if (d == null || d.body == null || d.body.Length < 10) { Debug.LogWarning("Employee tie: " + ResourceName + ".json is invalid."); return null; }
        var t = new BackroomsEmployeeTie();
        return t.Setup(smr, torsoBone, holder, modelRoot, d) ? t : null;
    }

    bool Setup(SkinnedMeshRenderer smr, Transform torsoBone, Transform holder, Transform modelRoot, Data d)
    {
        var src = smr != null ? smr.sharedMesh : null;
        if (src == null || torsoBone == null) return false;
        if (src.vertexCount != d.vertexCount) { Debug.LogWarning("Employee tie: mesh vertex count differs (" + src.vertexCount + " vs " + d.vertexCount + ") - no tie physics."); return false; }

        var sb = smr.bones;
        int ti = System.Array.IndexOf(sb, torsoBone);
        if (ti < 0) { Debug.LogWarning("Employee tie: torso bone is not part of the outfit skin."); return false; }

        torso = torsoBone;
        mesh = Object.Instantiate(src);                      // own copy: the loaded template mesh is shared
        smr.sharedMesh = mesh;
        var verts = mesh.vertices;
        var bind = mesh.bindposes;
        var bw = mesh.boneWeights;
        if (bw == null || bw.Length != verts.Length) return false;

        // rest world position of every tie vertex (skeleton is still in its bind pose here)
        Matrix4x4 meshToWorld = torso.localToWorldMatrix * bind[ti];
        int n = d.body.Length;
        var wp = new Vector3[n];
        float yTop = float.MinValue, yBot = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            wp[i] = meshToWorld.MultiplyPoint3x4(verts[d.body[i]]);
            if (wp[i].y > yTop) yTop = wp[i].y;
            if (wp[i].y < yBot) yBot = wp[i].y;
        }
        if (yTop - yBot < 0.05f) return false;

        // parameter along the tie (0 = top, Points-1 = tip) from the height, and the centre line of the tie
        var s = new float[n];
        var sum = new Vector3[Points]; var wsum = new float[Points];
        for (int i = 0; i < n; i++)
        {
            s[i] = Mathf.Clamp((yTop - wp[i].y) / (yTop - yBot) * (Points - 1), 0f, Points - 1);
            for (int k = Mathf.Max(0, (int)s[i] - 1); k <= Mathf.Min(Points - 1, (int)s[i] + 1); k++)
            {
                float w = Mathf.Max(0f, 1f - Mathf.Abs(s[i] - k));
                sum[k] += wp[i] * w; wsum[k] += w;
            }
        }
        var rest = new Vector3[Points];
        Vector3 topC = Vector3.zero, botC = Vector3.zero; bool haveTop = false, haveBot = false;
        for (int k = 0; k < Points; k++) if (wsum[k] > 1e-3f) { rest[k] = sum[k] / wsum[k]; if (!haveTop) { topC = rest[k]; haveTop = true; } botC = rest[k]; haveBot = true; }
        if (!haveTop || !haveBot) return false;
        for (int k = 0; k < Points; k++)
            if (wsum[k] <= 1e-3f) rest[k] = Vector3.Lerp(topC, botC, k / (float)(Points - 1));   // (should not happen)

        // bones (children of an unscaled holder, placed in world space)
        root = new GameObject("TieBones").transform;
        root.SetParent(holder, false);
        root.localPosition = Vector3.zero; root.localRotation = Quaternion.identity; root.localScale = Vector3.one;
        bones = new Transform[Points];
        var newBones = new Transform[sb.Length + Points];
        System.Array.Copy(sb, newBones, sb.Length);
        var newBind = new Matrix4x4[bind.Length + Points];
        System.Array.Copy(bind, newBind, bind.Length);
        Quaternion torsoRot = torso.rotation;
        for (int k = 0; k < Points; k++)
        {
            var go = new GameObject("TieBone_" + k).transform;
            go.SetParent(root, false);
            go.position = rest[k]; go.rotation = torsoRot;
            bones[k] = go;
            newBones[sb.Length + k] = go;
            newBind[bind.Length + k] = Matrix4x4.TRS(rest[k], torsoRot, Vector3.one).inverse * meshToWorld;
        }
        mesh.bindposes = newBind;
        smr.bones = newBones;

        // re-skin the hanging part of the tie to the chain (2 bones per vertex, blended along the length)
        int baseIdx = sb.Length;
        for (int i = 0; i < n; i++)
        {
            int k0 = Mathf.Min((int)s[i], Points - 1), k1 = Mathf.Min(k0 + 1, Points - 1);
            float f = s[i] - k0;
            bw[d.body[i]] = new BoneWeight { boneIndex0 = baseIdx + k0, weight0 = 1f - f, boneIndex1 = baseIdx + k1, weight1 = f };
        }
        mesh.boneWeights = bw;

        // simulation state
        for (int k = 0; k < Points; k++)
        {
            pos[k] = prev[k] = rest[k];
            restLocal[k] = torso.InverseTransformPoint(rest[k]);
        }
        for (int k = 0; k < Points - 1; k++)
        {
            segLen[k] = Vector3.Distance(rest[k], rest[k + 1]);
            refDirLocal[k] = torso.InverseTransformDirection((rest[k + 1] - rest[k]).normalized);
        }
        refDirLocal[Points - 1] = refDirLocal[Points - 2]; segLen[Points - 1] = 0f;
        fwdLocal = torso.InverseTransformDirection(modelRoot != null ? modelRoot.forward : Vector3.forward).normalized;
        lastTorsoPos = torso.position;
        ready = true;
        return true;
    }

    // call once per frame after the body has been animated
    public void Step(float dt)
    {
        if (!ready || torso == null || dt <= 0f) return;
        dt = Mathf.Min(dt, 0.05f);

        // teleported (level regenerated / big jump): snap back to the rest shape instead of whipping across the map
        if ((torso.position - lastTorsoPos).sqrMagnitude > 2.5f * 2.5f)
            for (int k = 0; k < Points; k++) pos[k] = prev[k] = torso.TransformPoint(restLocal[k]);
        lastTorsoPos = torso.position;

        int steps = Mathf.Clamp(Mathf.CeilToInt(dt / SubStep), 1, 5);
        float h = dt / steps;
        Vector3 fwdW = torso.TransformDirection(fwdLocal);

        for (int st = 0; st < steps; st++)
        {
            // pinned top
            pos[0] = prev[0] = torso.TransformPoint(restLocal[0]);

            for (int k = 1; k < Points; k++)
            {
                Vector3 v = (pos[k] - prev[k]) * Mathf.Clamp01(1f - Drag * h);
                prev[k] = pos[k];
                pos[k] += v + Vector3.down * (Gravity * h * h);

                float stiff = Stiffness * Mathf.Lerp(1f, 1f - TipLoosen, k / (float)(Points - 1));
                Vector3 target = torso.TransformPoint(restLocal[k]);
                pos[k] += (target - pos[k]) * Mathf.Clamp01(stiff * h);
            }

            for (int it = 0; it < Iterations; it++)
            {
                for (int k = 0; k < Points - 1; k++)                       // keep segment lengths
                {
                    Vector3 delta = pos[k + 1] - pos[k];
                    float len = delta.magnitude;
                    if (len < 1e-6f) continue;
                    Vector3 corr = delta * ((len - segLen[k]) / len);
                    if (k == 0) pos[k + 1] -= corr;
                    else { pos[k] += corr * 0.5f; pos[k + 1] -= corr * 0.5f; }
                }
                for (int k = 1; k < Points; k++)                           // the chest is a wall
                {
                    Vector3 rp = torso.TransformPoint(restLocal[k]);
                    float depth = Vector3.Dot(pos[k] - rp, fwdW) + ChestSkin;
                    if (depth < 0f) pos[k] -= fwdW * depth;
                }
            }
        }

        // drive the bones
        Quaternion torsoRot = torso.rotation;
        Vector3 lastDir = Vector3.down;
        for (int k = 0; k < Points; k++)
        {
            Vector3 dir = k < Points - 1 ? (pos[k + 1] - pos[k]) : lastDir;
            if (dir.sqrMagnitude < 1e-10f) dir = lastDir;
            dir.Normalize(); lastDir = dir;
            Vector3 refDir = torso.TransformDirection(refDirLocal[k]);
            bones[k].SetPositionAndRotation(pos[k], Quaternion.FromToRotation(refDir, dir) * torsoRot);
        }
    }

    public void Dispose()
    {
        if (mesh != null) Object.Destroy(mesh);
        if (root != null) Object.Destroy(root.gameObject);
        ready = false;
    }
}
