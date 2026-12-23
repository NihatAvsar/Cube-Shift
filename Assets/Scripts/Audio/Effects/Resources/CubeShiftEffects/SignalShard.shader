Shader "CubeShift/SignalShard"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "SignalShard"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // A chamfered ceramic chip rather than an untextured square. Derivatives preserve a soft
                // one-pixel edge as board size and mobile viewport change.
                float2 p = abs(i.uv * 2.0 - 1.0);
                float d = max(max(p.x,p.y) - .82, p.x + p.y - 1.29);
                // Preserve float derivative coverage until the final bounded alpha.
                float coverage = saturate(.5 - d / max(fwidth(d),.035));
                float alpha = saturate(i.color.a * coverage);
                return (half4)float4(i.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
