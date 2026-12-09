// Wet walls next to a running sprinkler: the spray that reaches a wall soaks it, beads of water cling to it and run down.
//
// The mesh (BuildWetWallMesh) is one quad per wall face the spray reaches, in the space of the water object - the
// sprinkler head is the origin, y = 0 is the ceiling and the floor is at y = -_WallH.
//
// The water on the wall is built from three layers, each shaded as real water:
//   * soaked plaster   darker and glossy where the spray lands
//   * beads            thousands of tiny drops, each a little half-ball of water: per pixel the shader rebuilds the
//                      ball's normal, so every bead bends the wall behind it (upside down image, from the colour
//                      pyramid), mirrors the lamps and has a bright rim
//   * running drops    larger drops slide down with a thin wet trail behind them, and thin rivulets run between them
//
//   positionOS.xz = metres from the head, positionOS.y = metres below the head, normalOS = the wall normal
Shader "Backrooms/SprinklerWall"
{
    Properties
    {
        _Tint ("Water Tint (set from script)", Color) = (0.92, 0.95, 1.0, 1)
        _Intensity ("Brightness", Range(0, 4)) = 1.0
        _Darken ("Soaked Wall Darkening", Range(0, 1)) = 0.45
        _Wet ("Wetness 0..1 (set from script)", Range(0, 1)) = 0
        _Radius ("Reach of the spray (m)", Float) = 2.7
        _Drop ("Head to floor (m)", Float) = 2.9
        _WallH ("Wall height (m, set from script)", Float) = 3.0
        _Speed ("Speed of the water that reaches the wall (m/s)", Float) = 4.5
        _Drip ("Running Water", Range(0, 3)) = 1.0
        _Refract ("Refraction strength", Range(0, 2)) = 1
        _Time0 ("Start time (set from script)", Float) = 0
        _Seed ("Seed (set from script)", Float) = 0
        _Sparkle ("Lamp Reflections", Range(0, 4)) = 1.0
        _Scatter ("(unused)", Float) = 1
        _Glass ("(unused)", Float) = 1
        _Ambient ("Ambient Light (set from script)", Color) = (0.3, 0.3, 0.3, 1)
        _LightPos0 ("Light 0 (object space xyz, range w)", Vector) = (0, 1, 0, 10)
        _LightPos1 ("Light 1 (object space xyz, range w)", Vector) = (0, 1, 0, 10)
        _LightPos2 ("Light 2 (object space xyz, range w)", Vector) = (0, 1, 0, 10)
        _LightPos3 ("Light 3 (object space xyz, range w)", Vector) = (0, 1, 0, 10)
        _LightCol0 ("Light 0 Colour", Color) = (0, 0, 0, 1)
        _LightCol1 ("Light 1 Colour", Color) = (0, 0, 0, 1)
        _LightCol2 ("Light 2 Colour", Color) = (0, 0, 0, 1)
        _LightCol3 ("Light 3 Colour", Color) = (0, 0, 0, 1)
        _WhiteNits ("White Luminance in nits (set from script)", Float) = 153.6
    }

    SubShader
    {
        // drawn after the opaque walls but before the water in the air
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Intensity;
                float _Darken;
                float _Wet;
                float _Radius;
                float _Drop;
                float _WallH;
                float _Speed;
                float _Drip;
                float _Refract;
                float _Time0;
                float _Seed;
                float _Sparkle;
                float _Scatter;
                float _Glass;
                float4 _Ambient;
                float4 _LightPos0;
                float4 _LightPos1;
                float4 _LightPos2;
                float4 _LightPos3;
                float4 _LightCol0;
                float4 _LightCol1;
                float4 _LightCol2;
                float4 _LightCol3;
                float _WhiteNits;
            CBUFFER_END

            #include "BackroomsSprinklerCommon.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posOS      : TEXCOORD0;
                float3 nrmOS      : TEXCOORD1;
                float3 posRWS     : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.posRWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.posRWS);
                o.posOS = v.positionOS;
                o.nrmOS = v.normalOS;
                return o;
            }

            // A field of drops on the wall plane. Every cell holds one drop (a half ball) at a random place and radius.
            // Returns the drop's surface normal in the wall frame (x along the wall, y up, z out of the wall) and coverage.
            // slide > 0 lets the drop of the cell slide down with its own speed (and leave a trail).
            float4 DropField(float2 q, float cell, float rMin, float rMax, float presence, float slide, float2 seed2, out float trail)
            {
                float2 id = floor(q / cell);
                float2 f = frac(q / cell);
                float4 hs = hash42(id + seed2);
                float4 hs2 = hash42(id * 1.7 + seed2 + 11.0);
                trail = 0.0;
                if (hs.z > presence) return float4(0, 0, 1, 0);

                float rad = lerp(rMin, rMax, hs.w * hs.w) / cell;               // in cell units
                float2 ctr = lerp(float2(rad, rad), float2(1.0 - rad, 1.0 - rad), hs.xy);
                float ph = 0.0;                                                  // how far the sliding drop has run down its cell (0 top .. 1 bottom)
                if (slide > 0.0)
                {
                    // the drop slides down its cell and starts again at the top; the cell above's trail is not needed: one cell is tall
                    float spd = (0.05 + 0.25 * hs2.x) * slide;
                    ph = frac(_TimeParameters.x * spd + hs2.y);
                    ctr.y = lerp(1.0 - rad, rad, ph * ph);                       // gravity: it starts slowly and speeds up
                    // thin wet trail above the drop: longer the faster it runs
                    float above = f.y - ctr.y;
                    trail = step(0.0, above) * SpS(0.4 + 0.5 * ph, 0.0, above) * SpS(rad * 0.5, rad * 0.15, abs(f.x - ctr.x)) * 0.8;
                }
                float2 d = (f - ctr) / rad;
                // drops that slide are longer than they are wide, and stretch more the faster they fall
                if (slide > 0.0)
                {
                    d.y *= lerp(0.78, 0.62, ph);
                    // teardrop: narrow at the top where the water is pulled from, round at the bottom
                    d.x /= lerp(1.0, 0.55, saturate(d.y));
                }
                float r2 = dot(d, d);
                if (r2 >= 1.0) return float4(0, 0, 1, 0);
                float nz = sqrt(1.0 - r2);
                return float4(d.x, d.y, nz, 1.0);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 amb = SprkAmb(i.positionCS.xy * _ScreenSize.zw);
                float3 p = i.posOS;
                float dist = length(p.xz);                       // metres from the head
                float h = p.y + _WallH;                          // height above the floor
                float3 wallN = normalize(i.nrmOS);
                bool alongZ = abs(wallN.x) > 0.5;                // which way the wall runs
                float along = alongZ ? p.z : p.x;
                float3 tangent = alongZ ? float3(0.0, 0.0, 1.0) : float3(1.0, 0.0, 0.0);
                float t = max(_TimeParameters.x - _Time0, 0.0);

                float2 q = float2(along, h) + _Seed * 3.7;
                float n = vnoise(q * 5.0) * 0.6 + vnoise(q * 13.0 + 7.3) * 0.4;

                // ---- where the water lands: the spray is a cone that falls, so a far wall is hit lower than a near one,
                //      and everything below runs down to the floor
                float reach = _Radius * (0.35 + 0.65 * _Wet);
                float m = SpS(reach, reach - 0.50, dist + (n - 0.5) * 0.40);
                float tt = dist / max(_Speed, 0.5);
                float top = _Drop - 0.5 * 9.81 * tt * tt;        // where the fastest water crosses the wall
                float band = SpS(top + 0.10, top - 0.45, h + (n - 0.5) * 0.35);
                float run = SpS(0.60, 0.0, h);                   // the bottom of the wall is soaked anyway
                m *= max(band, run * 0.85) * step(0.001, _Wet);
                if (m < 0.003) return float4(0, 0, 0, 0);

                // ---- thin rivulets between the drops
                float u = along * 9.0;
                float ci = floor(u), cf = frac(u);
                float rnd = N21(float2(ci, 3.7 + _Seed));
                float slide = h * 1.4 + t * (0.30 + 0.55 * rnd) + rnd * 17.0;
                float riv = SpS(0.60, 0.90, vnoise(float2(ci * 1.31 + 0.5, slide)))
                          * SpS(0.45, 0.15, abs(cf - 0.5)) * step(0.30, rnd) * m * _Drip;

                // ---- beads (many, tiny, static) and running drops (fewer, larger, sliding)
                float trailA, trailB;
                float4 beadS = DropField(q * 1.0, 0.032, 0.0032, 0.0075, 0.55 * m, 0.0, float2(_Seed, 3.0), trailA);
                float4 beadL = DropField(q * 1.0 + float2(0.0, 0.0), 0.10, 0.0065, 0.0140, 0.28 * m * _Drip, 1.0, float2(_Seed + 9.0, 5.0), trailB);
                float4 bead = beadL.w > 0.5 ? beadL : beadS;
                float beadCover = max(beadS.w, beadL.w);

                // ---- surface normal (wall frame -> object space; the object is only translated, so this is world space)
                float3 N = wallN;
                N += tangent * ((cf - 0.5) * riv * 1.6) + float3(0.0, (n - 0.5) * 0.25 * m, 0.0);
                if (beadCover > 0.5) N = normalize(tangent * bead.x * 1.0 + float3(0.0, bead.y, 0.0) + wallN * bead.z);
                N = normalize(N);
                float3 Nw = TransformObjectToWorldDir(N, true);
                float3 P = i.posRWS;
                float3 V = normalize(-P);
                if (dot(Nw, V) < 0.0) Nw = reflect(Nw, TransformObjectToWorldDir(wallN, true));   // seen from behind: keep it facing the eye
                float ndv = saturate(dot(Nw, V));
                float fres = SprkFresnel(ndv);
                float3 Rf = reflect(-V, Nw);

                // ---- wet plaster: darker, glossy, lamps as soft patches
                float3 wetN = normalize(TransformObjectToWorldDir(wallN, true) + float3(0, (n - 0.5) * 0.08, 0));
                float3 sheen = SprkSpecular(P, wetN, V, 70.0) * 0.14 + amb * fres * 0.25;
                float3 wetCol = SprkExpose(sheen * _Tint.rgb * m * 0.6);
                // the tide line: where the spray's water dried at its edge the plaster is a little darker in a thin band
                float tide = saturate(1.0 - abs(m - 0.3) / 0.12) * _Darken * 0.6;
                float wetA = saturate(m * _Darken + tide + riv * 0.16 + max(trailA, trailB) * 0.10 * m);

                // ---- drops: little lenses of water on the wall
                float2 uv0 = i.positionCS.xy * _ScreenSize.zw;
                float3 Nv = mul((float3x3)UNITY_MATRIX_V, Nw);
                float2 shift = -SprkViewToUV(Nv.xy) * 0.045 * _Refract;
                float3 bg = SprkExpose(amb * 0.3);
                float3 scene = SprkRefractScene(uv0, shift, 0.0, bg) * (1.0 - fres) * float3(0.85, 0.88, 0.90);
                float3 mirror = amb * lerp(0.35, 1.2, saturate(Rf.y * 0.5 + 0.5)) * fres * 1.4;
                float3 lamps = SprkSpecular(P, Nw, V, 500.0) * _Sparkle * (0.35 + fres);
                float rim = pow(1.0 - ndv, 2.0);
                float3 beadCol = scene + SprkExpose((mirror + lamps + amb * rim * 0.20) * _Tint.rgb);
                float ba = beadCover * saturate(m * 1.4);
            #if !SPRK_PYRAMID
                ba *= saturate(0.2 + 0.6 * fres + 0.3 * rim);
            #endif

                float3 col = wetCol * (1.0 - ba) + beadCol * ba;
                float a = wetA * (1.0 - ba) + ba;
                return float4(col, saturate(a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
