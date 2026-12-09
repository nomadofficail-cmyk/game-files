using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// رندر فقط چیزهایی که بازیکن می‌تواند ببیند:
///   • هر چیزی که داخل میدان دید (Frustum) دوربین است            → رندر می‌شود
///   • هر چیزی که تا شعاع <see cref="behindRadius"/> متر (پشت/کنار بازیکن) است → رندر می‌شود
///   • بقیه                                                       → Renderer آن‌ها خاموش می‌شود
///
/// Occlusion (پشت دیوار): اگر grid مرحله داده شده باشد (SetOcclusionGrid)، از دوربین پرتوهای ۳۶۰ درجه
/// روی تایل‌ها انداخته می‌شود و هر آبجکت داخل فرستوم که فقط در تایل‌های «دیده‌نشده» (پشت دیوار) باشد خاموش
/// می‌شود. این روش بدون Bake کار می‌کند و برای مرحله‌ی ساخته‌شده در زمان اجرا مناسب است.
///
/// خاموش شدن Renderer یعنی آبجکت از «همه‌ی» پاس‌های رندر حذف می‌شود، از جمله
/// پاس سایه‌ی نورهای Point (که هر کدام تا ۶ بار هندسه‌ی اطراف را دوباره رندر می‌کنند).
/// Colliderها دست‌نخورده می‌مانند، پس فیزیک و برخورد هیچ تغییری نمی‌کند.
///
/// نیازی به گذاشتن دستی این اسکریپت نیست: BackroomsLevel0 بعد از Generate خودش آن را می‌سازد
/// و تنظیماتش را از Inspector خودش (بخش FOV Culling) می‌دهد.
/// </summary>
[DefaultExecutionOrder(1000)]
public class FOVCullingManager : MonoBehaviour
{
    [Header("Camera / Scope")]
    [Tooltip("اگر خالی باشد از Camera.main استفاده می‌شود")]
    public Camera targetCamera;

    [Tooltip("فقط Rendererهای زیرمجموعه‌ی این Transform مدیریت می‌شوند. خالی = کل صحنه")]
    public Transform cullRoot;

    [Header("What stays rendered")]
    [Tooltip("همه‌چیز تا این شعاع (متر) دور دوربین رندر می‌شود، حتی پشت بازیکن")]
    [Min(0f)] public float behindRadius = 20f;

    [Tooltip("حاشیه‌ی اطمینان دور میدان دید (متر). باید حداقل برابر برد نورها باشد تا سایه‌ی آبجکت‌های کنار دید نپرد")]
    [Min(0f)] public float frustumPadding = 7f;

    [Tooltip("آبجکت‌های دورتر از این فاصله حتی داخل میدان دید هم رندر نمی‌شوند. 0 = بدون محدودیت")]
    [Min(0f)] public float maxViewDistance = 0f;

    [Tooltip("آبجکتی که از دید خارج شد، این‌قدر ثانیه دیرتر خاموش می‌شود (جلوگیری از چشمک‌زدن هنگام چرخش سریع)")]
    [Min(0f)] public float hideDelay = 0.3f;

    [Header("Occlusion (walls hide what's behind them)")]
    [Tooltip("آبجکت‌هایی که داخل میدان دید هستند ولی پشت دیوار قرار دارند خاموش شوند")]
    public bool occlusionCulling = true;

    [Tooltip("همه‌چیز تا این شعاع (متر) دور دوربین همیشه روشن است، حتی اگر پشت دیوار باشد (برای سایه‌ها و جلوگیری از پاپ)")]
    [Min(0f)] public float occlusionNearRadius = 6f;

    [Tooltip("حاشیه‌ی اطمینان به تعداد تایل دور ناحیه‌ی دیده‌شده. 1 معمولاً کافی است")]
    [Min(0)] public int occlusionPadTiles = 1;

    [Tooltip("فاصله‌ی زاویه‌ای پرتوها (درجه). کمتر = دقیق‌تر ولی کمی گران‌تر")]
    [Range(0.25f, 3f)] public float occlusionRayStepDegrees = 0.5f;

    [Tooltip("حداکثر طول پرتوها (متر)")]
    [Min(10f)] public float occlusionMaxDistance = 150f;

    [Header("Options")]
    [Tooltip("Lightها هم با همین قانون خاموش/روشن شوند (فایده‌ی اضافه‌ی کم؛ Unity خودش نورهای خارج از دید را کنار می‌گذارد)")]
    public bool cullLights = false;

    [Tooltip("هر چند ثانیه یک‌بار بررسی شود (0 = هر فریم؛ هزینه‌اش ناچیز است)")]
    [Min(0f)] public float checkInterval = 0f;

    [Tooltip("Rendererهای این Layerها مدیریت می‌شوند")]
    public LayerMask affectedLayers = ~0;

    [Tooltip("خاموش = همه‌چیز دوباره رندر می‌شود (برای مقایسه‌ی FPS)")]
    public bool cullingEnabled = true;

    [Tooltip("نمایش تعداد آبجکت‌های رندرشده در گوشه‌ی صفحه (فقط Editor / Development Build)")]
    public bool showStats = false;

    public static FOVCullingManager Instance { get; private set; }

    class Item
    {
        public Renderer r;
        public Light l;
        public bool isLight;
        public Bounds b;
        public bool on = true;
        public float seen;
    }

    readonly List<Item> _items = new List<Item>(512);
    readonly Plane[] _planes = new Plane[6];
    float _nextCheck;
    bool _dirty = true;
    int _dirtyFrame = -1;
    bool _wasCulling = true;
    int _visibleRenderers, _totalRenderers;

    // ---- occlusion grid (در فضای محلی cullRoot) ----
    byte[] _blocked;
    int[] _stamp;
    int _stampId;
    int _gw, _gh;
    float _tile = 1f;
    bool _gridReady;
    bool _raysValid;
    Vector3 _lastRayPos;
    float[] _rayX = new float[0], _rayZ = new float[0];
    float _rayStepCached = -1f;

    // ------------------------------------------------------------------ API

    /// <summary>
    /// مدیر را می‌سازد (اگر وجود ندارد) و آن را به root و دوربین وصل می‌کند.
    /// فقط در Play Mode صدا زده شود.
    /// </summary>
    public static FOVCullingManager Ensure(Transform root, Camera cam)
    {
        if (Instance == null)
        {
            var go = new GameObject("FOVCullingManager");
            Instance = go.AddComponent<FOVCullingManager>();   // Awake همین‌جا اجرا می‌شود
        }
        Instance.cullRoot = root;
        if (cam != null) Instance.targetCamera = cam;
        Instance.RequestRebuild();
        return Instance;
    }

    /// <summary>
    /// نقشه‌ی تایلی برای Occlusion. blocked[x,z] = true یعنی تایل دیوار است و دید را می‌بندد.
    /// مختصات تایل‌ها در فضای محلی cullRoot است: تایل (x,z) از x*tileSize تا (x+1)*tileSize.
    /// </summary>
    public void SetOcclusionGrid(bool[,] blocked, float tileSize)
    {
        if (blocked == null || tileSize <= 0f) { _gridReady = false; return; }
        _gw = blocked.GetLength(0);
        _gh = blocked.GetLength(1);
        _tile = tileSize;
        _blocked = new byte[_gw * _gh];
        _stamp = new int[_gw * _gh];
        _stampId = 0;
        for (int x = 0; x < _gw; x++)
            for (int z = 0; z < _gh; z++)
                _blocked[x * _gh + z] = blocked[x, z] ? (byte)1 : (byte)0;
        _gridReady = true;
        _raysValid = false;
    }

    /// <summary>یک فریم بعد، همه‌ی Rendererهای زیر cullRoot دوباره جمع‌آوری می‌شوند.</summary>
    public void RequestRebuild()
    {
        _dirty = true;
        _dirtyFrame = Time.frameCount;
        _raysValid = false;
    }

    /// <summary>ثبت دستی یک Renderer که بعد از جمع‌آوری ساخته شده</summary>
    public void Register(Renderer r)
    {
        if (!Accept(r)) return;
        for (int i = 0; i < _items.Count; i++)
            if (!_items[i].isLight && _items[i].r == r) return;

        _items.Add(new Item { r = r, b = r.bounds, on = true, seen = Time.unscaledTime });
    }

    public void Unregister(Renderer r)
    {
        for (int i = _items.Count - 1; i >= 0; i--)
            if (!_items[i].isLight && _items[i].r == r) { _items.RemoveAt(i); return; }
    }

    // ------------------------------------------------------------ lifecycle

    void Awake()
    {
        Instance = this;
        if (targetCamera == null) targetCamera = Camera.main;
    }

    void OnEnable()
    {
        if (Instance == null) Instance = this;
        RequestRebuild();
    }

    void OnDisable()
    {
        RestoreAll();
        _items.Clear();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void LateUpdate()
    {
        // یک فریم صبر می‌کنیم تا بچه‌های Destroy‌شده‌ی Generate قبلی کاملاً از بین بروند
        if (_dirty && Time.frameCount > _dirtyFrame) Collect();

        if (!cullingEnabled)
        {
            if (_wasCulling) { RestoreAll(); _wasCulling = false; }
            return;
        }
        _wasCulling = true;

        if (_items.Count == 0) return;

        Camera cam = ResolveCamera();
        if (cam == null) return;

        float now = Time.unscaledTime;
        if (checkInterval > 0f)
        {
            if (now < _nextCheck) return;
            _nextCheck = now + checkInterval;
        }

        Tick(cam, now);
    }

    // ----------------------------------------------------------------- core

    Camera ResolveCamera()
    {
        if (targetCamera != null && targetCamera.isActiveAndEnabled) return targetCamera;
        var main = Camera.main;
        if (main != null) targetCamera = main;
        return targetCamera;
    }

    bool Accept(Renderer r)
    {
        if (r == null || !r.enabled) return false;                       // عمداً خاموش‌شده‌ها را دست نمی‌زنیم
        if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) return false;   // پارتیکل، Trail، Line و ...
        if ((affectedLayers.value & (1 << r.gameObject.layer)) == 0) return false;
        if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return false;   // invisible light blockers must always cast
        return true;
    }

    void Collect()
    {
        _dirty = false;
        RestoreAll();
        _items.Clear();

        Renderer[] found;
        Light[] lights = null;
        if (cullRoot != null)
        {
            found = cullRoot.GetComponentsInChildren<Renderer>(false);
            if (cullLights) lights = cullRoot.GetComponentsInChildren<Light>(false);
        }
        else
        {
            found = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (cullLights) lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }

        float now = Time.unscaledTime;
        for (int i = 0; i < found.Length; i++)
        {
            var r = found[i];
            if (!Accept(r)) continue;
            _items.Add(new Item { r = r, b = r.bounds, on = true, seen = now });
        }

        if (lights != null)
        {
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null || !l.enabled || l.type == LightType.Directional) continue;
                if (l.name.StartsWith("Window_")) continue;   // window lights have their own stable fade manager (BackroomsLevel0_Windows.cs)
                float d = Mathf.Max(0.01f, l.range) * 2f;
                _items.Add(new Item
                {
                    l = l, isLight = true, on = true, seen = now,
                    b = new Bounds(l.transform.position, new Vector3(d, d, d))
                });
            }
        }

        _nextCheck = 0f;
    }

    void Tick(Camera cam, float now)
    {
        GeometryUtility.CalculateFrustumPlanes(cam, _planes);
        Vector3 camPos = cam.transform.position;
        float behindSq = behindRadius * behindRadius;
        float nearSq = occlusionNearRadius * occlusionNearRadius;
        float maxSq = maxViewDistance > 0f ? maxViewDistance * maxViewDistance : 0f;
        float pad2 = frustumPadding * 2f;   // Bounds.Expand(x) اندازه را x بزرگ می‌کند، یعنی x/2 از هر طرف

        bool useOcc = occlusionCulling && _gridReady && cullRoot != null;
        if (useOcc) UpdateVisibleTiles(camPos);

        int vis = 0, tot = 0;

        for (int i = _items.Count - 1; i >= 0; i--)
        {
            Item it = _items[i];

            // آبجکت نابود شده → حذف (swap-remove)
            if (it.isLight ? it.l == null : it.r == null)
            {
                int last = _items.Count - 1;
                _items[i] = _items[last];
                _items.RemoveAt(last);
                continue;
            }

            // Bounds فقط وقتی آبجکت روشن است تازه می‌شود (برای درهای متحرک و ...)؛
            // Bounds یک Renderer خاموش ممکن است کهنه باشد، که با حاشیه‌ی اطمینان جبران می‌شود.
            if (!it.isLight && it.on) it.b = it.r.bounds;

            Bounds b = it.b;
            bool visible;

            float d2 = (b.ClosestPoint(camPos) - camPos).sqrMagnitude;
            if (maxSq > 0f && d2 > maxSq)
            {
                visible = false;                                      // خیلی دور
            }
            else
            {
                Bounds pb = b;
                if (pad2 > 0f) pb.Expand(pad2);
                bool inFrustum = GeometryUtility.TestPlanesAABB(_planes, pb);

                if (!inFrustum)
                    visible = d2 <= behindSq;                         // پشت/کنار بازیکن تا شعاع behindRadius
                else if (!useOcc || d2 <= nearSq)
                    visible = true;                                   // داخل دید و (نزدیک یا Occlusion خاموش)
                else
                    visible = TileRectVisible(b);                     // داخل دید ولی شاید پشت دیوار
            }

            if (visible) it.seen = now;
            bool want = visible || (now - it.seen) < hideDelay;

            if (want != it.on)
            {
                if (it.isLight) it.l.enabled = want; else it.r.enabled = want;
                it.on = want;
            }

            if (!it.isLight) { tot++; if (it.on) vis++; }
        }

        _visibleRenderers = vis;
        _totalRenderers = tot;
    }

    // ------------------------------------------------------------ occlusion

    void EnsureRayTable()
    {
        if (_rayStepCached == occlusionRayStepDegrees && _rayX.Length > 0) return;
        _rayStepCached = occlusionRayStepDegrees;
        int n = Mathf.Max(8, Mathf.CeilToInt(360f / Mathf.Max(0.1f, occlusionRayStepDegrees)));
        _rayX = new float[n];
        _rayZ = new float[n];
        for (int i = 0; i < n; i++)
        {
            float a = (i / (float)n) * Mathf.PI * 2f;
            _rayX[i] = Mathf.Cos(a);
            _rayZ[i] = Mathf.Sin(a);
        }
        _raysValid = false;
    }

    // تایل‌هایی که از جای دوربین دیده می‌شوند را علامت می‌زند (فقط وقتی دوربین ≥ ۱۰ سانتی‌متر جابه‌جا شده)
    void UpdateVisibleTiles(Vector3 camPos)
    {
        EnsureRayTable();
        if (_raysValid && (camPos - _lastRayPos).sqrMagnitude < 0.01f) return;
        _raysValid = true;
        _lastRayPos = camPos;
        _stampId++;

        Vector3 lp = cullRoot.InverseTransformPoint(camPos);
        float ox = lp.x / _tile, oz = lp.z / _tile;
        float maxT = occlusionMaxDistance / _tile;

        for (int i = 0; i < _rayX.Length; i++)
            CastRay(ox, oz, _rayX[i], _rayZ[i], maxT);
    }

    // پیمایش DDA روی grid (Amanatides & Woo). هر تایلی که پرتو از آن رد شود دیده‌شده است؛
    // تایل دیوارِ برخوردی هم علامت می‌خورد (چون سطح آن دیده می‌شود) و پرتو همان‌جا تمام می‌شود.
    void CastRay(float ox, float oz, float dx, float dz, float maxT)
    {
        int x = Mathf.FloorToInt(ox), z = Mathf.FloorToInt(oz);
        int sx = dx > 0f ? 1 : -1, sz = dz > 0f ? 1 : -1;
        float adx = Mathf.Abs(dx), adz = Mathf.Abs(dz);
        float tdx = adx > 1e-6f ? 1f / adx : float.MaxValue;
        float tdz = adz > 1e-6f ? 1f / adz : float.MaxValue;
        float tmx = adx > 1e-6f ? (dx > 0f ? (x + 1 - ox) : (ox - x)) * tdx : float.MaxValue;
        float tmz = adz > 1e-6f ? (dz > 0f ? (z + 1 - oz) : (oz - z)) * tdz : float.MaxValue;

        bool first = true;
        while (true)
        {
            if (x < 0 || z < 0 || x >= _gw || z >= _gh) return;
            int idx = x * _gh + z;
            _stamp[idx] = _stampId;
            if (!first && _blocked[idx] != 0) return;
            first = false;

            if (tmx < tmz) { if (tmx > maxT) return; x += sx; tmx += tdx; }
            else           { if (tmz > maxT) return; z += sz; tmz += tdz; }
        }
    }

    // آیا حداقل یکی از تایل‌های زیر Bounds (به‌اضافه‌ی حاشیه) دیده می‌شود؟
    bool TileRectVisible(Bounds b)
    {
        Vector3 a = cullRoot.InverseTransformPoint(b.min);
        Vector3 c = cullRoot.InverseTransformPoint(b.max);   // فرض: cullRoot چرخش ندارد یا مضرب ۹۰ درجه است

        int x0 = Mathf.FloorToInt(Mathf.Min(a.x, c.x) / _tile) - occlusionPadTiles;
        int x1 = Mathf.FloorToInt(Mathf.Max(a.x, c.x) / _tile) + occlusionPadTiles;
        int z0 = Mathf.FloorToInt(Mathf.Min(a.z, c.z) / _tile) - occlusionPadTiles;
        int z1 = Mathf.FloorToInt(Mathf.Max(a.z, c.z) / _tile) + occlusionPadTiles;

        if (x1 < 0 || z1 < 0 || x0 >= _gw || z0 >= _gh) return true;   // بیرون از grid: ریسک نمی‌کنیم
        if (x0 < 0) x0 = 0;
        if (z0 < 0) z0 = 0;
        if (x1 >= _gw) x1 = _gw - 1;
        if (z1 >= _gh) z1 = _gh - 1;

        for (int x = x0; x <= x1; x++)
        {
            int row = x * _gh;
            for (int z = z0; z <= z1; z++)
                if (_stamp[row + z] == _stampId) return true;
        }
        return false;
    }

    void RestoreAll()
    {
        for (int i = 0; i < _items.Count; i++)
        {
            Item it = _items[i];
            if (it.on) continue;
            if (it.isLight) { if (it.l != null) it.l.enabled = true; }
            else if (it.r != null) it.r.enabled = true;
            it.on = true;
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    void OnGUI()
    {
        if (!showStats) return;
        GUI.Label(new Rect(10, 10, 420, 25),
            cullingEnabled
                ? $"FOV culling: rendering {_visibleRenderers} / {_totalRenderers} renderers"
                : "FOV culling: OFF");
    }
#endif
}
