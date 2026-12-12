// Screen effect for the hub and the drive: soft bloom on bright lights, and the symptoms of a hypertensive
// headache growing with the clock (blur, double vision, dark tunnel, pulsing with the heartbeat).
Shader "Hidden/LastStop/HeadacheFX"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex; float4 _MainTex_TexelSize;
        sampler2D _BloomTex;
        float _Blur, _Double, _Vignette, _Pulse, _Bloom, _Threshold, _Desat;
        float4 _Tint;

        float3 Tap(float2 uv) { return tex2D(_MainTex, uv).rgb; }

        // pass 0: bright-pass + downsample
        float4 fragBright(v2f_img i) : SV_Target
        {
            float2 o = _MainTex_TexelSize.xy;
            float3 c = Tap(i.uv + o * float2(-1, -1)) + Tap(i.uv + o * float2(1, -1)) + Tap(i.uv + o * float2(-1, 1)) + Tap(i.uv + o * float2(1, 1));
            c *= 0.25;
            float l = max(c.r, max(c.g, c.b));
            return float4(c * saturate((l - _Threshold) / max(0.001, 1 - _Threshold)), 1);
        }

        // pass 1: blur (used on the small bloom texture)
        float4 fragBlur(v2f_img i) : SV_Target
        {
            float2 o = _MainTex_TexelSize.xy * 2.0;
            float3 c = Tap(i.uv) * 0.2;
            c += (Tap(i.uv + float2(o.x, 0)) + Tap(i.uv - float2(o.x, 0)) + Tap(i.uv + float2(0, o.y)) + Tap(i.uv - float2(0, o.y))) * 0.12;
            c += (Tap(i.uv + o) + Tap(i.uv - o) + Tap(i.uv + float2(o.x, -o.y)) + Tap(i.uv + float2(-o.x, o.y))) * 0.08;
            return float4(c, 1);
        }

        // pass 2: composite
        float4 fragFinal(v2f_img i) : SV_Target
        {
            float2 uv = i.uv;
            float2 d = uv - 0.5;
            float r = length(d);
            // blur grows towards the edges and with the headache
            float b = _Blur * (0.4 + r * 1.6) * 9.0;
            float2 o = _MainTex_TexelSize.xy * b;
            float3 c = Tap(uv) * 0.28;
            c += (Tap(uv + float2(o.x, 0)) + Tap(uv - float2(o.x, 0)) + Tap(uv + float2(0, o.y)) + Tap(uv - float2(0, o.y))) * 0.11;
            c += (Tap(uv + o * 0.7) + Tap(uv - o * 0.7) + Tap(uv + float2(o.x, -o.y) * 0.7) + Tap(uv + float2(-o.x, o.y) * 0.7)) * 0.07;
            // double vision: a ghost image drifting sideways
            float2 g = float2(_Double * 0.018 * (0.6 + 0.4 * sin(_Time.y * 0.9)), _Double * 0.004);
            float3 ghost = Tap(uv + g);
            c = lerp(c, ghost, _Double * 0.38);
            // bloom
            float2 buv = uv;
            #if UNITY_UV_STARTS_AT_TOP
            if (_MainTex_TexelSize.y < 0) buv.y = 1 - buv.y;
            #endif
            c += tex2D(_BloomTex, buv).rgb * _Bloom;
            // desaturate + tint
            float lum = dot(c, float3(0.299, 0.587, 0.114));
            c = lerp(c, lum.xxx, _Desat);
            c = lerp(c, c * _Tint.rgb, _Tint.a);
            // tunnel vignette pulsing with the heartbeat
            float v = smoothstep(0.25, 0.95, r) * (_Vignette + _Pulse * 0.25);
            c *= 1 - saturate(v);
            return float4(c, 1);
        }
        ENDCG

        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragBright
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragBlur
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragFinal
            ENDCG }
    }
    Fallback Off
}
