using System.Collections.Generic;
using UnityEngine;

// ============================================================================
//  Procedural "painted on the wall" textures: a brush-stroke arrow and/or a line of
//  hand-written capitals (single-stroke marker font with jitter, slant, wobble and paint
//  drips). Everything is drawn into a transparent texture at runtime - no image files.
//  Used by BackroomsLevel0_ExitMarks.cs.
// ============================================================================
public static class BackroomsPaintMarks
{
    // ---------------------------------------------------------------- stroke font (grid 4 wide x 6 high, y up)
    static float[] S(params float[] p) { return p; }

    static readonly Dictionary<char, float[][]> Glyphs = new Dictionary<char, float[][]>
    {
        {'A', new[]{ S(0,0, 2,6, 4,0), S(0.8f,2.2f, 3.2f,2.2f) }},
        {'B', new[]{ S(0,0, 0,6, 3,6, 4,5, 4,4, 3,3, 0,3), S(3,3, 4,2, 4,1, 3,0, 0,0) }},
        {'C', new[]{ S(4,5, 3,6, 1,6, 0,5, 0,1, 1,0, 3,0, 4,1) }},
        {'D', new[]{ S(0,0, 0,6, 2.5f,6, 4,4.5f, 4,1.5f, 2.5f,0, 0,0) }},
        {'E', new[]{ S(4,6, 0,6, 0,0, 4,0), S(0,3, 3,3) }},
        {'F', new[]{ S(4,6, 0,6, 0,0), S(0,3, 3,3) }},
        {'G', new[]{ S(4,5, 3,6, 1,6, 0,5, 0,1, 1,0, 3,0, 4,1, 4,3, 2.2f,3) }},
        {'H', new[]{ S(0,0, 0,6), S(4,0, 4,6), S(0,3, 4,3) }},
        {'I', new[]{ S(1,6, 3,6), S(2,6, 2,0), S(1,0, 3,0) }},
        {'J', new[]{ S(4,6, 4,1, 3,0, 1,0, 0,1) }},
        {'K', new[]{ S(0,0, 0,6), S(4,6, 0.2f,3, 4,0) }},
        {'L', new[]{ S(0,6, 0,0, 4,0) }},
        {'M', new[]{ S(0,0, 0,6, 2,2.5f, 4,6, 4,0) }},
        {'N', new[]{ S(0,0, 0,6, 4,0, 4,6) }},
        {'O', new[]{ S(1,0, 0,1, 0,5, 1,6, 3,6, 4,5, 4,1, 3,0, 1,0) }},
        {'P', new[]{ S(0,0, 0,6, 3,6, 4,5, 4,4, 3,3, 0,3) }},
        {'Q', new[]{ S(1,0, 0,1, 0,5, 1,6, 3,6, 4,5, 4,1, 3,0, 1,0), S(2.5f,2, 4.2f,-0.4f) }},
        {'R', new[]{ S(0,0, 0,6, 3,6, 4,5, 4,4, 3,3, 0,3), S(2,3, 4,0) }},
        {'S', new[]{ S(4,5, 3,6, 1,6, 0,5, 0,4, 1,3, 3,3, 4,2, 4,1, 3,0, 1,0, 0,1) }},
        {'T', new[]{ S(0,6, 4,6), S(2,6, 2,0) }},
        {'U', new[]{ S(0,6, 0,1, 1,0, 3,0, 4,1, 4,6) }},
        {'V', new[]{ S(0,6, 2,0, 4,6) }},
        {'W', new[]{ S(0,6, 1,0, 2,3.5f, 3,0, 4,6) }},
        {'X', new[]{ S(0,6, 4,0), S(4,6, 0,0) }},
        {'Y', new[]{ S(0,6, 2,3, 4,6), S(2,3, 2,0) }},
        {'Z', new[]{ S(0,6, 4,6, 0,0, 4,0) }},
        {'!', new[]{ S(2,6, 2,2), S(2,0.3f, 2,0) }},
        {'?', new[]{ S(0,5, 1,6, 3,6, 4,5, 4,4, 2,3, 2,2), S(2,0.3f, 2,0) }},
        {'.', new[]{ S(2,0.3f, 2,0) }},
        {'-', new[]{ S(0.5f,3, 3.5f,3) }},
        {'=', new[]{ S(0.3f,2, 3.7f,2), S(0.3f,4, 3.7f,4) }},
        {'\'', new[]{ S(2,6, 2,4.4f) }},
    };

    // ---------------------------------------------------------------- canvas
    sealed class Canvas
    {
        public readonly int w, h;
        public readonly float[] a;
        public readonly System.Random r;

        public Canvas(int w, int h, System.Random r) { this.w = w; this.h = h; this.r = r; a = new float[w * h]; }

        float Rnd() { return (float)r.NextDouble(); }

        public void Stamp(float cx, float cy, float rad)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - rad - 1)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(cx + rad + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - rad - 1)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(cy + rad + 1));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float v = Mathf.Clamp01(rad - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    int i = y * w + x;
                    if (v > a[i]) a[i] = v;
                }
        }

        public void Line(Vector2 p0, Vector2 p1, float rad)
        {
            float len = Vector2.Distance(p0, p1);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(0.8f, rad * 0.3f)));
            float ph = Rnd() * 6.28f;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector2 p = Vector2.Lerp(p0, p1, t);
                float pressure = 0.92f + 0.12f * Mathf.Sin(ph + t * 5f) + 0.04f * (Rnd() - 0.5f);   // brush pressure varies a little
                Stamp(p.x, p.y, rad * pressure);
            }
        }

        public void Poly(IList<Vector2> pts, float rad)
        {
            if (pts.Count == 1) { Stamp(pts[0].x, pts[0].y, rad); return; }
            for (int i = 0; i + 1 < pts.Count; i++) Line(pts[i], pts[i + 1], rad);
        }

        // thin runny drip going down (texture y decreases downward)
        public void Drip(float x, float y, float len, float rad)
        {
            float wob = Rnd() * 6.28f;
            for (int j = 0; j < len; j++)
            {
                float k = j / len;
                Stamp(x + Mathf.Sin(wob + j * 0.15f) * 0.5f, y - j, rad * (1f - 0.55f * k));
            }
            Stamp(x, y - len, rad * 0.75f);   // little bead at the end
        }
    }

    // ---------------------------------------------------------------- public API
    // text   : null for arrow only. arrowDir: -1 = arrow points left, +1 = right, 0 = no arrow.
    public static Texture2D Make(System.Random rng, int w, int h, Color paint, string text, int arrowDir)
    {
        var c = new Canvas(w, h, rng);
        bool hasText = !string.IsNullOrEmpty(text);
        bool hasArrow = arrowDir != 0;

        if (hasArrow)
        {
            float cy = hasText ? h * 0.73f : h * 0.5f;
            float rad = hasText ? h * 0.036f : h * 0.05f;
            float len = w * (hasText ? 0.58f : 0.66f);
            DrawArrow(c, new Vector2(w * 0.5f, cy), arrowDir, len, rad);
        }
        if (hasText)
        {
            float areaH = hasArrow ? h * 0.40f : h * 0.62f;
            float y = hasArrow ? h * 0.06f : h * 0.19f;
            DrawText(c, text, new Rect(w * 0.07f, y, w * 0.86f, areaH));
        }

        return ToTexture(c, paint);
    }

    // ---------------------------------------------------------------- arrow
    static void DrawArrow(Canvas c, Vector2 centre, int dir, float len, float rad)
    {
        var r = c.r;
        Vector2 u = new Vector2(Mathf.Sign(dir), 0f);
        Vector2 perp = new Vector2(0f, 1f);
        Vector2 tail = centre - u * len * 0.5f + perp * ((float)r.NextDouble() - 0.5f) * len * 0.06f;
        Vector2 tip = centre + u * len * 0.5f + perp * ((float)r.NextDouble() - 0.5f) * len * 0.06f;
        Vector2 ctrl = (tail + tip) * 0.5f + perp * ((float)r.NextDouble() - 0.5f) * len * 0.12f;   // gentle sag

        var shaft = new List<Vector2>();
        const int N = 36;
        for (int i = 0; i <= N; i++)
        {
            float t = i / (float)N, mt = 1f - t;
            shaft.Add(mt * mt * tail + 2f * mt * t * ctrl + t * t * tip);
        }
        c.Poly(shaft, rad);

        // arrow head: two quick strokes back from the tip
        float headLen = len * 0.3f;
        for (int s = -1; s <= 1; s += 2)
        {
            float ang = (28f + (float)r.NextDouble() * 12f) * Mathf.Deg2Rad * s;
            Vector2 back = -u;
            Vector2 d = new Vector2(back.x * Mathf.Cos(ang) - back.y * Mathf.Sin(ang), back.x * Mathf.Sin(ang) + back.y * Mathf.Cos(ang));
            c.Line(tip, tip + d * headLen * (0.9f + 0.2f * (float)r.NextDouble()), rad * 0.95f);
        }

        // runny drips off the shaft
        int drips = 2 + r.Next(2);
        for (int k = 0; k < drips; k++)
        {
            var p = shaft[r.Next(4, N - 3)];
            c.Drip(p.x, p.y - rad * 0.6f, (14f + (float)r.NextDouble() * 34f) * (c.h / 256f), rad * 0.32f);
        }
    }

    // ---------------------------------------------------------------- handwriting
    static void DrawText(Canvas c, string raw, Rect area)
    {
        var r = c.r;
        string s = raw.ToUpperInvariant();

        const float glyphW = 4f, gap = 1.35f, spaceW = 3f;
        float total = 0f;
        foreach (char ch in s) total += (ch == ' ') ? spaceW : glyphW + gap;
        total -= gap;
        if (total <= 0f) return;

        float scale = Mathf.Min(area.height / 7f, area.width / total);
        float rad = scale * 0.30f;
        float x = area.x + (area.width - total * scale) * 0.5f;
        float baseY = area.y + (area.height - 6f * scale) * 0.5f;
        float tilt = ((float)r.NextDouble() - 0.5f) * 0.07f;           // the whole line leans a bit
        float cxText = area.x + area.width * 0.5f;

        foreach (char ch in s)
        {
            if (ch == ' ') { x += spaceW * scale; continue; }
            float[][] strokes;
            if (!Glyphs.TryGetValue(ch, out strokes)) { x += (glyphW + gap) * scale; continue; }

            float size = scale * (0.92f + 0.16f * (float)r.NextDouble());
            float rot = ((float)r.NextDouble() - 0.5f) * 0.14f;          // radians
            float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            float yOff = ((float)r.NextDouble() - 0.5f) * 0.45f * scale; // uneven baseline
            float ox = x + glyphW * 0.5f * scale;
            float oy = baseY + 3f * scale + yOff + tilt * (ox - cxText);

            foreach (var st in strokes)
            {
                var pts = new List<Vector2>();
                int n = st.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    float px = st[i * 2], py = st[i * 2 + 1];
                    AddHandPoint(pts, px, py, size, cs, sn, ox, oy, r);
                    if (i + 1 < n)   // wobbly mid-point so straight strokes are not ruler-straight
                    {
                        float mx = (px + st[i * 2 + 2]) * 0.5f, my = (py + st[i * 2 + 3]) * 0.5f;
                        AddHandPoint(pts, mx, my, size, cs, sn, ox, oy, r, 0.14f);
                    }
                }
                c.Poly(pts, rad * (0.92f + 0.16f * (float)r.NextDouble()));

                // occasional drip where a stroke touches the baseline
                for (int i = 0; i < n; i++)
                    if (st[i * 2 + 1] <= 0.3f && r.NextDouble() < 0.07)
                    {
                        var p = pts[Mathf.Min(pts.Count - 1, i * 2)];
                        c.Drip(p.x, p.y - rad * 0.5f, (8f + (float)r.NextDouble() * 20f) * (c.h / 256f), rad * 0.3f);
                    }
            }
            x += (glyphW + gap) * scale;
        }
    }

    static void AddHandPoint(List<Vector2> pts, float px, float py, float size, float cs, float sn, float ox, float oy, System.Random r, float jitter = 0.1f)
    {
        float gx = (px - 2f) + ((float)r.NextDouble() - 0.5f) * 2f * jitter;
        float gy = (py - 3f) + ((float)r.NextDouble() - 0.5f) * 2f * jitter;
        gx += gy * 0.16f;                                                  // italic slant
        float rx = (gx * cs - gy * sn) * size, ry = (gx * sn + gy * cs) * size;
        pts.Add(new Vector2(ox + rx, oy + ry));
    }

    // ---------------------------------------------------------------- finish
    static Texture2D ToTexture(Canvas c, Color paint)
    {
        int w = c.w, h = c.h;
        var r = c.r;

        // coarse noise so edges look like uneven paint rather than a clean vector shape
        int gw = w / 6 + 2, gh = h / 6 + 2;
        var grid = new float[gw * gh];
        for (int i = 0; i < grid.Length; i++) grid[i] = (float)r.NextDouble();

        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float gx = x / 6f, gy = y / 6f;
                int ix = (int)gx, iy = (int)gy;
                float fx = gx - ix, fy = gy - iy;
                float n00 = grid[iy * gw + ix], n10 = grid[iy * gw + ix + 1], n01 = grid[(iy + 1) * gw + ix], n11 = grid[(iy + 1) * gw + ix + 1];
                float n = Mathf.Lerp(Mathf.Lerp(n00, n10, fx), Mathf.Lerp(n01, n11, fx), fy);

                float a = Mathf.Clamp01(c.a[y * w + x] * (1.15f - 0.45f * n));
                float shade = 0.88f + 0.12f * n;                          // thicker/thinner paint
                px[y * w + x] = new Color32(
                    (byte)(Mathf.Clamp01(paint.r * shade) * 255f),
                    (byte)(Mathf.Clamp01(paint.g * shade) * 255f),
                    (byte)(Mathf.Clamp01(paint.b * shade) * 255f),
                    (byte)(a * 255f));
            }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false) { name = "Exit_Mark", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.anisoLevel = 4;
        tex.SetPixels32(px);
        tex.Apply(true);
        return tex;
    }
}
