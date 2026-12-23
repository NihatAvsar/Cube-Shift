Shader "CubeShift/FloorContact"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "Contact"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 2.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct In {float4 pos:POSITION;float3 contact:TEXCOORD0;};
            struct Out {float4 pos:SV_POSITION;float3 contact:TEXCOORD0;};
            Out vert(In v) {Out o;o.pos=TransformObjectToHClip(v.pos.xyz);o.contact=v.contact;return o;}
            half4 frag(Out v):SV_Target
            {
                // Keep the radial fade in float at small silhouettes; only the
                // final bounded blend color needs the compact half precision.
                float d2=dot(v.contact.xy,v.contact.xy);
                float fade=1.0-smoothstep(0.18,1.0,d2);
                float alpha=saturate(v.contact.z*fade);
                return (half4)float4(.014,.023,.032,alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
