Shader "Custom/CRT Fisheye"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Fisheye ("Fisheye / Barrel Distortion", Range(0, 0.35)) = 0.16
        _ScanlineStrength ("Scanline Strength", Range(0, 1)) = 0.22
        _VignetteStrength ("Vignette Strength", Range(0, 1)) = 0.42
        _ChromaticAberration ("Chromatic Aberration", Range(0, 0.02)) = 0.0025
        _FlickerStrength ("Phosphor Flicker", Range(0, 0.1)) = 0.012
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Fisheye;
            float _ScanlineStrength;
            float _VignetteStrength;
            float _ChromaticAberration;
            float _FlickerStrength;
            float _TimeSeconds;

            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 centered = i.uv * 2.0 - 1.0;
                float radius2 = dot(centered, centered);

                // Radial barrel distortion creates the CRT glass / fisheye look.
                float2 warped = centered * (1.0 + _Fisheye * radius2);
                float2 uv = warped * 0.5 + 0.5;

                float edgeMask = step(0.0, uv.x) * step(uv.x, 1.0) *
                                 step(0.0, uv.y) * step(uv.y, 1.0);
                float2 radialDir = normalize(centered + float2(0.0001, 0.0001));
                float2 ca = radialDir * _ChromaticAberration * (0.35 + radius2);

                fixed red = tex2D(_MainTex, uv + ca).r;
                fixed green = tex2D(_MainTex, uv).g;
                fixed blue = tex2D(_MainTex, uv - ca).b;
                float3 col = float3(red, green, blue);

                // Thin horizontal scanlines, sampled in screen-pixel space.
                float scan = 0.5 + 0.5 * sin(i.uv.y * _ScreenParams.y * 1.5707963);
                col *= 1.0 - _ScanlineStrength * (1.0 - scan) * 0.65;

                // Softly darkened glass edges; keep the center readable.
                float vignette = 1.0 - _VignetteStrength * smoothstep(0.22, 1.42, radius2);
                col *= vignette;

                // Very restrained analogue flicker so the menu remains legible.
                float flicker = 1.0 - _FlickerStrength * (0.5 + 0.5 * sin(_TimeSeconds * 47.0));
                col *= flicker;

                // Mild phosphor green tint without turning white text completely green.
                col *= float3(0.91, 1.0, 0.92);
                return fixed4(col * edgeMask, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
