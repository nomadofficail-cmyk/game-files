using UnityEngine;

// ============================================================================
//  BackroomsGlitchPrompt - a single line of on-screen text that glitches IN and OUT.
//  Plain text (monospace, same look as the menus), no boxes or icons:
//    appear : characters decode left-to-right from noise, with RGB split + a flickering alpha
//    idle   : clean, with a short glitch burst every few seconds
//    change : text swap (Open -> Close) re-decodes quickly
//    hide   : noise takes over, jitter + slice tear, flickers out
//  Usage (inside OnGUI, Repaint event):  prompt.Set("[E]  OPEN DOOR", visible);  prompt.Draw(rect, fontSize, color);
//  It keeps animating after visible=false until the out-animation has finished.
// ============================================================================
public sealed class BackroomsGlitchPrompt
{
    enum Phase { Hidden, In, Steady, Out }

    const float InTime = 0.50f, OutTime = 0.34f, MorphTime = 0.28f, BurstTime = 0.14f;
    const string Noise = "!<>-_\\/[]{}=+*^?#%&01";

    Phase phase = Phase.Hidden;
    float phaseT, nextBurst, burstT = -10f, phaseDur = InTime;
    string target = "";
    string previous = "";          // text shown before a morph, scrambled toward the new one
    GUIStyle style;
    static Font font;

    public void Set(string text, bool visible)
    {
        float now = Time.unscaledTime;
        if (visible)
        {
            if (phase == Phase.Hidden || phase == Phase.Out)
            {
                target = text; previous = "";
                phase = Phase.In; phaseT = now; phaseDur = InTime;
                nextBurst = now + Random.Range(2f, 4f);
            }
            else if (text != target)
            {
                previous = target; target = text;
                phase = Phase.In; phaseT = now; phaseDur = MorphTime;     // quick re-decode
            }
        }
        else if (phase == Phase.In || phase == Phase.Steady)
        {
            phase = Phase.Out; phaseT = now;
        }
    }

    public void Draw(Rect r, int fontSize, Color color)
    {
        if (phase == Phase.Hidden) return;
        float now = Time.unscaledTime;
        float age = now - phaseT;

        if (style == null)
        {
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Lucida Console", "Courier New", "Menlo", "DejaVu Sans Mono", "Liberation Mono" }, 32);
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            style.font = font;
        }
        style.fontSize = fontSize;

        int step = (int)(now * 28f);           // glitch "frame" rate: noise changes ~28x per second, not every render frame
        float glitch;                          // 0..1 intensity of RGB split / jitter / tear
        float alpha = 1f;
        string text;

        switch (phase)
        {
            case Phase.In:
            {
                float p = Mathf.Clamp01(age / phaseDur);
                glitch = (1f - p) * (previous.Length > 0 ? 0.55f : 1f);
                text = Decode(previous, target, p, step);
                if (previous.Length == 0) alpha = p < 0.7f ? (Hash(step, 99) < 0.35f + p ? 1f : 0.12f) : 1f;   // flicker on
                if (p >= 1f) { phase = Phase.Steady; phaseT = now; }
                break;
            }
            case Phase.Out:
            {
                float p = Mathf.Clamp01(age / OutTime);
                glitch = 0.55f + 0.45f * p;
                text = Decode(target, null, p, step);                                   // progressively replaced by noise
                alpha = (1f - p * p) * (Hash(step, 77) < 0.75f - p * 0.45f ? 1f : 0.1f);
                if (p >= 1f) { phase = Phase.Hidden; return; }
                break;
            }
            default:   // Steady: clean text, short burst every 2-4.5 s
            {
                if (now >= nextBurst) { burstT = now; nextBurst = now + Random.Range(2f, 4.5f); }
                float b = (now - burstT) / BurstTime;
                glitch = b >= 0f && b < 1f ? 0.5f * (1f - b) + 0.15f : 0f;
                text = target;
                if (glitch > 0f) text = Sprinkle(target, step);                          // swap 1-2 characters for noise during the burst
                break;
            }
        }

        // ---- draw: RGB-split ghosts, soft shadow, main text, then a displaced slice (tear)
        float jx = glitch > 0.01f ? (Hash(step, 5) - 0.5f) * 2f * glitch * fontSize * 0.18f : 0f;
        float split = glitch * fontSize * 0.16f + (glitch > 0.01f ? 0.5f : 0f);
        var rr = new Rect(r.x + jx, r.y, r.width, r.height);

        if (glitch > 0.01f)
        {
            Label(rr, text, new Color(1f, 0.10f, 0.15f, 0.65f * alpha), -split, 0f);
            Label(rr, text, new Color(0.10f, 0.95f, 1f, 0.65f * alpha), split, 0f);
        }
        Label(rr, text, new Color(0f, 0f, 0f, 0.75f * alpha), 2f, 2f);
        Label(rr, text, new Color(color.r, color.g, color.b, color.a * alpha), 0f, 0f);

        if (glitch > 0.2f && Hash(step, 11) < 0.7f)
        {
            float bh = r.height * Mathf.Lerp(0.18f, 0.38f, Hash(step, 12));
            float by = r.y + (r.height - bh) * Hash(step, 13);
            float shift = (Hash(step, 14) - 0.5f) * 2f * glitch * fontSize * 1.1f;
            var band = new Rect(0f, by, Screen.width, bh);
            GUI.BeginGroup(band);
            Label(new Rect(rr.x + shift, r.y - by, rr.width, rr.height), text, new Color(color.r, color.g, color.b, color.a * alpha), 0f, 0f);
            GUI.EndGroup();
        }
    }

    void Label(Rect r, string text, Color c, float dx, float dy)
    {
        style.normal.textColor = c;
        GUI.Label(new Rect(r.x + dx, r.y + dy, r.width, r.height), text, style);
    }

    // characters resolve left-to-right from 'from' (or noise) into 'to'. to == null: 'from' decays into noise.
    static string Decode(string from, string to, float p, int step)
    {
        if (to == null)
        {
            var sb = new System.Text.StringBuilder(from.Length);
            for (int i = 0; i < from.Length; i++)
            {
                char c = from[i];
                bool gone = Hash(i, 31) < p * 1.25f - 0.1f;        // each char has its own moment to dissolve
                sb.Append(c == ' ' ? ' ' : gone ? NoiseChar(i, step) : c);
            }
            return sb.ToString();
        }
        int n = to.Length;
        var o = new System.Text.StringBuilder(n);
        float reveal = p * (n + 3);                                 // sweep position
        for (int i = 0; i < n; i++)
        {
            char c = to[i];
            if (c == ' ') { o.Append(' '); continue; }
            float jitter = Hash(i, 21) * 2.5f;
            if (i + jitter < reveal) o.Append(c);
            else o.Append(from != null && i < from.Length && Hash(i, step) < 0.3f ? from[i] : NoiseChar(i, step));
        }
        return o.ToString();
    }

    static string Sprinkle(string s, int step)
    {
        if (s.Length == 0) return s;
        var a = s.ToCharArray();
        int k = 1 + (Hash(step, 41) > 0.6f ? 1 : 0);
        for (int j = 0; j < k; j++)
        {
            int i = Mathf.Min(a.Length - 1, (int)(Hash(step, 42 + j) * a.Length));
            if (a[i] != ' ') a[i] = NoiseChar(i, step + j);
        }
        return new string(a);
    }

    static char NoiseChar(int i, int step) { return Noise[(int)(Hash(i * 7 + 3, step) * Noise.Length) % Noise.Length]; }

    // cheap deterministic 0..1 hash so noise only changes when 'step' changes
    static float Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }
}
