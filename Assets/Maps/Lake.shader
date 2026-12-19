Shader "Forest/Lake"
{
    Properties
    {
        _DepthColor("Water tint", Color)=(0.035,0.265,0.31,1)
        _Ripple("Ripples", Range(0,0.15))=0.028
        [HideInInspector]_LakeCube("Shore",Cube)="black"{}
        [HideInInspector]_Captured("Captured",Float)=0
        [HideInInspector]_Daylight("Environment light",Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-20" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            // Keep the opaque terrain's coverage in the editor's RGBA preview.
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURECUBE(_LakeCube);
            SAMPLER(sampler_LakeCube);
            CBUFFER_START(UnityPerMaterial)
                half4 _DepthColor;
                half _Ripple;
                half _Captured;
                half _Daylight;
            CBUFFER_END
            struct Vertex { float4 pos:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Data { float4 pos:SV_POSITION; float3 world:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Data vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Data o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(v.pos.xyz);
                o.pos=TransformWorldToHClip(o.world);
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p=i.world.xz;
                float t=_Time.y;
                float2 broad=sin(float2(dot(p,float2(.8,2.1)),dot(p,float2(-1.9,.65)))+t*float2(.7,-.9));
                float2 detail=sin(float2(dot(p,float2(8.7,5.6)),dot(p,float2(-4.3,12.4)))+broad.yx*2+t*float2(1.7,-2.1));
                half3 v=GetWorldSpaceNormalizeViewDir(i.world);
                half nearFade=saturate(1-distance(i.world,GetCameraPositionWS())*.012);
                half2 slope=(broad+detail*nearFade*.62)*_Ripple;
                half3 n=normalize(half3(slope.x,1,slope.y));
                half3 r=reflect(-v,n);
                half f=pow(1-saturate(dot(n,v)),3);
                half3 env=GlossyEnvironmentReflection(r,.13h,1.0h);
                if(_Captured>.5h)
                    env=SAMPLE_TEXTURECUBE_LOD(_LakeCube,sampler_LakeCube,r,0).rgb;
                Light sun=GetMainLight();
                half spec=pow(saturate(dot(sun.direction,r)),180.0);
                half3 body=_DepthColor.rgb*(.25h*_Daylight+max(0,sun.direction.y)*sun.color);
                env*=half3(.60h,.79h,.9h)*_Daylight;
                return half4(lerp(body,env,.075h+.85h*f)+sun.color*spec*.85h,.91h+.08h*f);
            }
            ENDHLSL
        }
    }
}
