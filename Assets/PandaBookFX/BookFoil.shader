Shader "Panda/UI/BookFoilR2"
{
    Properties
    {
        [PerRendererData] _MainTex ("Frame", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [IntRange] _Grade ("Grade", Range(1,5)) = 1
        _Intensity ("Intensity", Range(0,1)) = 1
        _Cycle ("Seconds per cycle", Range(1,12)) = 4
        _Offset ("Phase", Range(0,1)) = 0
        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("UI Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            Name "BookFoil"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "BookFoil.cginc"
            struct Inputs
            {
                float4 pos : POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
                float4 mask : TEXCOORD1;
                float phase : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            half4 _Color, _TextureSampleAdd;
            float4 _ClipRect;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;
            float _Grade, _Intensity, _Cycle, _Offset;
            Varyings vert(Inputs v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.pos);
                o.uv=v.uv;
                o.tint=v.tint*_Color;
                o.phase=frac(_Time.y / max(1.0,_Cycle)+_Offset);
                float2 pixelSize=o.pos.w/abs(mul((float2x2)UNITY_MATRIX_P,_ScreenParams.xy));
                float4 cr=clamp(_ClipRect,-2.0e10,2.0e10);
                float2 softness=float2(_UIMaskSoftnessX,_UIMaskSoftnessY);
                o.mask=float4(v.pos.xy*2.0-cr.xy-cr.zw,0.25/(0.25*softness+abs(pixelSize)));
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 src=tex2D(_MainTex,i.uv)+_TextureSampleAdd;
                float2 uv=float2(i.uv.x,1.0-i.uv.y);
                // Leave unlit texels identical, including in Linear projects.
                if(_Intensity>0.0 && src.a>0.001 && (uv.x<0.20 || uv.x>0.82 || uv.y<0.19 || uv.y>0.77))
                {
                    float3 displayRGB=src.rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                    displayRGB=LinearToGammaSpace(src.rgb);
                    #endif
                    float3 lit=BookFoil(displayRGB,uv,_Grade,i.phase,_Intensity);
                    if(any(abs(lit-displayRGB)>0.0001))
                    {
                        #ifndef UNITY_COLORSPACE_GAMMA
                        lit=GammaToLinearSpace(lit);
                        #endif
                        src.rgb=lit;
                    }
                }
                half4 color=src*i.tint;
                #ifdef UNITY_UI_CLIP_RECT
                half2 mask=saturate((_ClipRect.zw-_ClipRect.xy-abs(i.mask.xy))*i.mask.zw);
                color.a*=mask.x*mask.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a-0.001);
                #endif
                color.rgb*=color.a;
                return color;
            }
            ENDCG
        }
    }
}
