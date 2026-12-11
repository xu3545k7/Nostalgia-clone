Shader "Nostalgia/JudgmentLineOverlay"
{
    // 判定線本體。URP unlit overlay。
    //  - ZTest Always  -> 永遠畫在鍵盤／音符上面，不會被深度擋掉。
    //  - 加法混合      -> 在深色軌道上讀成一道光。
    //  - _EmissionColor 由 JudgmentLineGlow 透過 MaterialPropertyBlock 寫入。
    //
    // **原本這支整個 fragment 只有一行**：
    //     col = _BaseColor.rgb * _BaseColor.a * _Intensity + _EmissionColor.rgb
    // 也就是**每一個像素都一樣亮**，而 JudgmentLineBar 又疊了 7 片一樣亮的四邊形
    // 去假裝邊框和內軌。量出來的結果：整條線在畫面上只有約 12 px 高（深 1.0 世界
    // 單位 × 軌道縱向約 12 px/單位），邊框 0.08 單位 ＝ 0.96 px、內軌 ＝ 0.27 px
    // —— 兩個都解析不出來，最後只是把那幾排加亮一倍。
    //
    // 所以畫面上是一條等亮度、硬邊的長方形。使用者說「判定線還是太硬」，就是這個。
    // 同一個病在這個專案裡出現過：card-gilding-scale（金線每一筆不到一個像素）、
    // plate-slice-minimum（九宮牌面小於 40 單位會被悄悄壓爛）。
    //
    // 現在改成**一片四邊形、亮度照位置算**：尖核心 + 化開的板子 + 往外拖的光暈，
    // 兩端淡出，沿著長度帶一點起伏。離線 1:1 像素對照見
    // tools/preview_judgment_rail.py。
    Properties
    {
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,0)
        _Intensity ("Base Intensity", Range(0,8)) = 1

        // 以下三個的預設值是「照使用者現在那組設定（_BaseColor.a 0.26、
        // _Intensity 1.4）算出來，整條線的總光量和舊版差不多」解出來的。
        // 乘回去的那個 drive 就是 0.26 × 1.4 = 0.364。
        _CoreColor ("Core Color", Color) = (1,0.985,0.95,1)
        _CoreGain ("Core Gain", Range(0,8)) = 2.1429
        _CoreSigma ("Core Width", Range(0.01,0.5)) = 0.085
        _PlateGain ("Plate Gain", Range(0,4)) = 0.8242
        _PlateInner ("Plate Flat To", Range(0,1)) = 0.26
        _PlateOuter ("Plate Fades By", Range(0,1)) = 0.42
        _GlowGain ("Glow Gain", Range(0,4)) = 0.4121
        _GlowFall ("Glow Falloff", Range(0.2,12)) = 2.6
        _EndFade ("End Fade", Range(0,0.5)) = 0.07
        _Grain ("Length Grain", Range(0,0.5)) = 0.07
        _GrainScale ("Grain Scale", Range(1,64)) = 11
        _GrainDrift ("Grain Drift", Range(0,2)) = 0.05
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Overlay"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "JudgmentLineOverlay"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One   // additive: glows over everything, never hidden by depth

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _EmissionColor;
                float4 _CoreColor;
                float  _Intensity;
                float  _CoreGain;
                float  _CoreSigma;
                float  _PlateGain;
                float  _PlateInner;
                float  _PlateOuter;
                float  _GlowGain;
                float  _GlowFall;
                float  _EndFade;
                float  _Grain;
                float  _GrainScale;
                float  _GrainDrift;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings   { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            float Hash1(float n) { return frac(sin(n * 127.1) * 43758.5453); }

            // 一維平滑值雜訊。**不要用兩個正弦疊加** —— 那仍然是一條處處可微的
            // 平滑曲線，而一條乾淨的曲線會被眼睛讀成一個物件的輪廓
            //（同 PedalNoteRenderer.SideGlow 那次）。
            float Noise1(float x)
            {
                float i = floor(x);
                float f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(Hash1(i), Hash1(i + 1.0), f);
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // t：0 = 線的中心、1 = 四邊形的邊緣（四邊形比線本身深，多出來的
                // 就是留給光暈的位置，所以線的佔地沒有變大）。
                float t = abs(IN.uv.y * 2.0 - 1.0);
                float u = abs(IN.uv.x * 2.0 - 1.0);

                float core  = exp(-(t / max(1e-3, _CoreSigma)) * (t / max(1e-3, _CoreSigma))) * _CoreGain;
                float plate = (1.0 - smoothstep(_PlateInner, _PlateOuter, t)) * _PlateGain;
                float glow  = exp(-t * _GlowFall) * _GlowGain;

                // 兩端淡掉。多邊形直接切斷的話，那一刀就是一條硬邊。
                float ends = 1.0 - smoothstep(1.0 - _EndFade, 1.0, u);

                float grain = 1.0 + _Grain
                    * (Noise1(IN.uv.x * _GrainScale + _Time.y * _GrainDrift) - 0.5) * 2.0;

                float drive = _BaseColor.a * _Intensity;
                half3 col = (_CoreColor.rgb * core + _BaseColor.rgb * (plate + glow))
                          * drive * grain * ends;
                col += _EmissionColor.rgb * ends;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
