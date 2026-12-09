using UnityEngine;

// ============================================================================
//  Baked walk cycle for the employee entity.
//  Source: X_Bot_Walking.fbx (Mixamo "Walking"), retargeted OFFLINE onto the employee's own
//  skeleton (Hips_66, Spine_55, LeftUpLeg_60 ...) and stored in Resources/employee_walk.json.
//  Because the data is just local bone rotations, it needs no Animator / Avatar / import settings
//  and works the same in the editor and in builds.
//  Used by BackroomsEmployee.cs (walking only - running is still the procedural run cycle).
// ============================================================================
public sealed class BackroomsEmployeeWalk
{
    public const string ResourceName = "employee_walk";

    [System.Serializable]
    public class Data
    {
        public float fps, duration, speedPerHip, hipsRestHeight;
        public int frames;
        public string[] bones;     // bone names without the "_NN" suffix of the glb nodes
        public float[] rot;        // frames * bones * 4  (x,y,z,w local rotation, Unity space)
        public float[] hips;       // frames * 3          (hips local position, Unity space)
    }

    static BackroomsEmployeeWalk cache;
    static bool tried;

    public readonly string[] BoneNames;
    public readonly float Fps, Duration;
    public readonly float SpeedRaw;      // m/s the feet slide at 1x playback, in the unscaled glb skeleton units
    readonly int frames, boneCount;
    readonly Quaternion[] q;
    readonly Vector3[] h;

    public static BackroomsEmployeeWalk Load()
    {
        if (cache != null) return cache;
        if (tried) return null;
        tried = true;
        var ta = Resources.Load<TextAsset>(ResourceName);
        if (ta == null)
        {
            Debug.LogWarning("Employee walk: Assets/Resources/" + ResourceName + ".json not found - using the procedural walk.");
            return null;
        }
        Data d = null;
        try { d = JsonUtility.FromJson<Data>(ta.text); } catch (System.Exception) { }
        if (d == null || d.frames < 2 || d.bones == null || d.bones.Length == 0 || d.fps <= 0f ||
            d.rot == null || d.rot.Length != d.frames * d.bones.Length * 4 || d.hips == null || d.hips.Length != d.frames * 3)
        {
            Debug.LogWarning("Employee walk: " + ResourceName + ".json is invalid - using the procedural walk.");
            return null;
        }
        cache = new BackroomsEmployeeWalk(d);
        return cache;
    }

    BackroomsEmployeeWalk(Data d)
    {
        BoneNames = d.bones; frames = d.frames; boneCount = d.bones.Length; Fps = d.fps;
        Duration = frames / Fps;                                   // one full loop (the last frame is not duplicated)
        SpeedRaw = d.speedPerHip * d.hipsRestHeight;
        q = new Quaternion[frames * boneCount];
        for (int i = 0; i < q.Length; i++)
            q[i] = new Quaternion(d.rot[i * 4], d.rot[i * 4 + 1], d.rot[i * 4 + 2], d.rot[i * 4 + 3]);
        h = new Vector3[frames];
        for (int f = 0; f < frames; f++) h[f] = new Vector3(d.hips[f * 3], d.hips[f * 3 + 1], d.hips[f * 3 + 2]);
    }

    // pose at 'time' seconds (loops). outRot must have BoneNames.Length entries.
    public void Sample(float time, Quaternion[] outRot, out Vector3 hipsLocalPos)
    {
        float f = Mathf.Repeat(time, Duration) * Fps;
        int i0 = Mathf.Min((int)f, frames - 1);
        float k = f - i0;
        int i1 = (i0 + 1) % frames;
        for (int b = 0; b < boneCount; b++)
            outRot[b] = Quaternion.Slerp(q[i0 * boneCount + b], q[i1 * boneCount + b], k);
        hipsLocalPos = Vector3.Lerp(h[i0], h[i1], k);
    }
}
