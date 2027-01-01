Shader "Panda/UI/Attribute Badge Outline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _OutlineColor ("Outer Border", Color) = (0.30980393,0.1764706,0.043137256,1)
        _OutlineTexels ("Outer Border Source Texels", Range(0,16)) = 16
        _InnerOutlineTexels ("Inward Border Source Texels", Range(0,32)) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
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
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                half4 mask : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST, _MainTex_TexelSize;
            fixed4 _Color, _OutlineColor, _TextureSampleAdd;
            float4 _ClipRect;
            float _OutlineTexels, _InnerOutlineTexels, _UIMaskSoftnessX, _UIMaskSoftnessY;

            v2f vert(appdata_t input)
            {
                v2f output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.texcoord = TRANSFORM_TEX(input.texcoord, _MainTex);
                output.color = input.color * _Color;
                float2 pixelSize = output.vertex.w / abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                output.mask = half4(input.vertex.xy * 2 - rect.xy - rect.zw,
                    0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return output;
            }

            // This material belongs only to the approved 1774 x 887 seven-sprite sheet.
            // Clamp every neighbour inside its own 416px slice, including half-texel edges.
            float4 ApprovedSlice(float2 uv)
            {
                float2 pixel = uv * float2(1774,887);
                float2 origin;
                if (pixel.y >= 440)
                {
                    origin.y = 445;
                    origin.x = pixel.x < 451.5 ? 26 : pixel.x < 885.5 ? 461 : pixel.x < 1321.5 ? 894 : 1333;
                }
                else
                {
                    origin.y = 19;
                    origin.x = pixel.x < 450 ? 26 : pixel.x < 883.5 ? 458 : 893;
                }
                return float4((origin + 0.5) / float2(1774,887), (origin + 415.5) / float2(1774,887));
            }

            half NeighbourAlpha(float2 uv, float4 slice)
            {
                return tex2D(_MainTex, clamp(uv, slice.xy, slice.zw)).a;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                half4 source = tex2D(_MainTex, input.texcoord) + _TextureSampleAdd;
                half maximumAlpha = source.a;
                half innerAlpha = 0;
                // Future atlas packing preserves the source image and disables only this
                // sheet-specific outline. No atlas-neighbour sampling or colour bleeding.
                if (abs(_MainTex_TexelSize.z - 1774) < 0.5 && abs(_MainTex_TexelSize.w - 887) < 0.5)
                {
                    float4 slice = ApprovedSlice(input.texcoord);
                    float2 distance = min(max(_OutlineTexels,0),16) * _MainTex_TexelSize.xy;
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord + float2(distance.x,0),slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord - float2(distance.x,0),slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord + float2(0,distance.y),slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord - float2(0,distance.y),slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord + distance,slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord - distance,slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord + float2(distance.x,-distance.y),slice));
                    maximumAlpha = max(maximumAlpha, NeighbourAlpha(input.texcoord + float2(-distance.x,distance.y),slice));
                    // Only list materials opt in. Keep the main-detail material's
                    // zero-inner path free of erosion texture reads.
                    UNITY_BRANCH
                    if (_InnerOutlineTexels > 0)
                    {
                        float2 inward = min(_InnerOutlineTexels,32) * _MainTex_TexelSize.xy;
                        half erodedAlpha = source.a;
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord + float2(inward.x,0),slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord - float2(inward.x,0),slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord + float2(0,inward.y),slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord - float2(0,inward.y),slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord + inward,slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord - inward,slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord + float2(inward.x,-inward.y),slice));
                        erodedAlpha = min(erodedAlpha, NeighbourAlpha(input.texcoord + float2(-inward.x,inward.y),slice));
                        innerAlpha = saturate(source.a - erodedAlpha) * _OutlineColor.a;
                    }
                }
                half outerAlpha = saturate(maximumAlpha - source.a) * _OutlineColor.a;
                half alpha = saturate(source.a + outerAlpha);
                half3 rgb;
                UNITY_BRANCH
                if (_InnerOutlineTexels > 0)
                    // Replace only the inward edge colour. Alpha and outer bounds stay identical.
                    rgb = (source.rgb * (source.a - innerAlpha) + _OutlineColor.rgb * (outerAlpha + innerAlpha)) / max(alpha,0.0001);
                else
                    // Preserve the original main-detail RGB expression when inner width is zero.
                    rgb = (source.rgb * source.a + _OutlineColor.rgb * outerAlpha) / max(alpha,0.0001);
                half4 color = half4(rgb,alpha) * input.color;
                #ifdef UNITY_UI_CLIP_RECT
                    half2 clipAmount = saturate((_ClipRect.zw - _ClipRect.xy - abs(input.mask.xy)) * input.mask.zw);
                    color.a *= clipAmount.x * clipAmount.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - 0.001);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
