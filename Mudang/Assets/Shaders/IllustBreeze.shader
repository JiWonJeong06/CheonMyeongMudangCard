// 대기실 일러스트: 산들바람에 머리카락 · 옷자락이 살짝 흔들리고, 숨쉬듯 조금 오르내림.
// _FlexTex(움직임 지도, 흰색일수록 많이 흔들림): Resources/IllustMask/캐릭터아이디.png (얇은 끝 · 가장자리 = 흰색, 몸 가운데 · 얼굴 = 검정)
// uGUI Image용 (UI/Default 바탕: 스텐실 · RectMask2D 지원)
Shader "Mudang/UI/IllustBreeze"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FlexTex ("움직임 지도", 2D) = "black" {}
        _WindAmp ("바람 세기 (화면 비율)", Range(0, 0.01)) = 0.0028
        _WindSpeed ("바람 빠르기", Range(0, 5)) = 1.0
        _WindScale ("물결 촘촘함", Range(0, 30)) = 7
        _GustSpeed ("돌풍 주기 빠르기", Range(0, 2)) = 0.3
        _BreathAmp ("숨쉬기 크기", Range(0, 0.02)) = 0.0035
        _BreathSpeed ("숨쉬기 빠르기", Range(0, 5)) = 1.5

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
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t { float4 vertex : POSITION; float4 color : COLOR; float2 texcoord : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 texcoord : TEXCOORD0; float4 worldPosition : TEXCOORD1; };

            sampler2D _MainTex; sampler2D _FlexTex;
            fixed4 _Color; fixed4 _TextureSampleAdd; float4 _ClipRect;
            float _WindAmp, _WindSpeed, _WindScale, _GustSpeed, _BreathAmp, _BreathSpeed;

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(o.worldPosition);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 uv = i.texcoord;

                // 숨쉬기: 바닥 기준으로 아주 조금 늘었다 줄었다
                float breath = sin(t * _BreathSpeed) * _BreathAmp;
                uv.y = uv.y / (1.0 + breath);

                // 산들바람: 느린 돌풍 세기 x 두 겹 물결, 움직임 지도만큼
                float flex = tex2D(_FlexTex, uv).r;
                float gust = 0.55 + 0.45 * sin(t * _GustSpeed + 1.3) * sin(t * _GustSpeed * 0.37 + 0.4);
                float wx = sin(t * _WindSpeed * 1.3 + uv.y * _WindScale + uv.x * 2.1) * 0.65
                         + sin(t * _WindSpeed * 2.9 + uv.y * _WindScale * 2.3 - uv.x * 3.0) * 0.35;
                float wy = sin(t * _WindSpeed * 1.7 + uv.x * _WindScale * 1.2) * 0.4;
                uv -= float2(wx, wy * 0.6) * _WindAmp * gust * flex;

                half4 color = (tex2D(_MainTex, uv) + _TextureSampleAdd) * i.color;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
