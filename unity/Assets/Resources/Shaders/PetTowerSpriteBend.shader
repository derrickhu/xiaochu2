// 灵宠消消塔 业界顶级角色活体形变 + 全身材质融合状态着色器（WebGL GLSL ES 1.0 安全，零额外贴图绑定）
// - 接地活体形变：呼吸(_Bob)、侧倾(_Shear)、压扁拉伸(_Sx/_Sy)、交替步态(_LegL/_LegR)与保明受击闪白(_Flash)
// - 全身像素级 Debuff / Buff 材质融合（彻底告别廉价卡通贴纸！）：
//   1. _BurnAmt    : 通体灼烧 —— 2 阶向上滚动熔岩火焰噪点渗入躯体炭红炽热 + 全身轮廓炽橙边缘火光 + 高亮火星热点
//   2. _DefBreakAmt: 通体破防 —— 躯干/盔甲表面龟裂暗红能量裂纹网 + 脆弱深红呼吸轮廓光
//   3. _PoisonAmt  : 通体中毒 —— 向上翻涌紫绿毒雾浸染 + 腐蚀荧光绿边缘脉动
//   4. _StunAmt    : 眩晕失神 —— 本体色彩轻度失神压灰（配合骨骼醉酒失衡摆动）
//   5. _RageAmt    : 狂暴蓄力 —— 血红过载炽光边缘 + 向上奔涌暗红斗气脉络
//   6. _BuffAmt    : 增益战意 —— 灵宠通体流动暖金/属性色战意流光与锐亮轮廓光
Shader "PetTower/SpriteBend"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Foot ("Foot", Float) = 0.02
        _Body ("Body", Float) = 0.90
        _Bob ("Bob", Float) = 0
        _Shear ("Shear", Float) = 0
        _Sx ("ScaleX", Float) = 1
        _Sy ("ScaleY", Float) = 1
        _LegL ("LegLiftL", Float) = 0
        _LegR ("LegLiftR", Float) = 0
        _LegTop ("LegTop", Float) = 0.26
        _LegCx ("LegCenterX", Float) = 0.5
        _Flash ("HitFlash", Float) = 0
        _FlashColor ("HitFlashColor", Color) = (1,0.95,0.85,1)

        // 全身状态材质通道（由 PetRigView 实时驱动，0 = 关闭零开销）
        _BurnAmt ("Burn Status", Range(0, 1)) = 0
        _DefBreakAmt ("Defense Break Status", Range(0, 1)) = 0
        _PoisonAmt ("Poison Status", Range(0, 1)) = 0
        _StunAmt ("Stun Status", Range(0, 1)) = 0
        _RageAmt ("Rage Status", Range(0, 1)) = 0
        _BuffAmt ("Buff Aura", Range(0, 1)) = 0
        _BuffColor ("Buff Rim Color", Color) = (1.0, 0.82, 0.28, 1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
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
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            float _Foot, _Body, _Bob, _Shear, _Sx, _Sy, _LegL, _LegR, _LegTop, _LegCx, _Flash;
            fixed4 _FlashColor;

            float _BurnAmt;
            float _DefBreakAmt;
            float _PoisonAmt;
            float _StunAmt;
            float _RageAmt;
            float _BuffAmt;
            fixed4 _BuffColor;

            // WebGL GLSL ES 1.0 安全轻量 2D 过程平滑噪点（无纹理绑定依赖，支持全图鉴所有骨骼/单图角色）
            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm2(float2 p)
            {
                float v = vnoise(p) * 0.65;
                v += vnoise(p * 2.15 + float2(4.7, 1.9)) * 0.35;
                return v;
            }

            // 破防龟裂纹路（锐利尖脊 Voronoi 风格折纹）
            float crackField(float2 p)
            {
                float n1 = abs(vnoise(p * 6.8) - 0.5) * 2.0;
                float n2 = abs(vnoise(p * 11.5 + float2(3.1, 7.4)) - 0.5) * 2.0;
                float ridge = min(n1, n2);
                return 1.0 - smoothstep(0.03, 0.14, ridge);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = IN.uv;
                uv.y = _Foot + (uv.y - _Foot) / max(0.25, _Sy);
                uv.x = 0.5 + (uv.x - 0.5) / max(0.25, _Sx);
                float h = (uv.y - _Foot) / max(0.1, _Body);
                uv.x -= _Shear * saturate(h);
                uv.y -= _Bob * smoothstep(0.06, 0.52, h);

                float side = smoothstep(-0.02, 0.02, uv.x - _LegCx);
                float lift = lerp(_LegL, _LegR, side);
                float legW = 1.0 - smoothstep(0.0, max(0.05, _LegTop), h);
                uv.y -= lift * legW;

                fixed4 tex = tex2D(_MainTex, uv);
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                float alpha = tex.a * IN.color.a * inside;
                if (alpha <= 0.002) return fixed4(0, 0, 0, 0);

                fixed3 outRgb = tex.rgb * IN.color.rgb;
                fixed luma = dot(outRgb, fixed3(0.30, 0.59, 0.11));

                // 仅当存在任意持续状态时才采样 8 向轮廓边缘，常态零额外采样开销！
                float anyStatus = _BurnAmt + _DefBreakAmt + _PoisonAmt + _StunAmt + _RageAmt + _BuffAmt;
                if (anyStatus > 0.005)
                {
                    float2 stepUv = max(_MainTex_TexelSize.xy * 6.0, float2(0.013, 0.013));
                    float aL = tex2D(_MainTex, saturate(uv + float2(-stepUv.x, 0.0))).a;
                    float aR = tex2D(_MainTex, saturate(uv + float2( stepUv.x, 0.0))).a;
                    float aU = tex2D(_MainTex, saturate(uv + float2(0.0,  stepUv.y))).a;
                    float aD = tex2D(_MainTex, saturate(uv + float2(0.0, -stepUv.y))).a;
                    float2 dStep = stepUv * 0.72;
                    float aLU = tex2D(_MainTex, saturate(uv + float2(-dStep.x,  dStep.y))).a;
                    float aRU = tex2D(_MainTex, saturate(uv + float2( dStep.x,  dStep.y))).a;
                    float aLD = tex2D(_MainTex, saturate(uv + float2(-dStep.x, -dStep.y))).a;
                    float aRD = tex2D(_MainTex, saturate(uv + float2( dStep.x, -dStep.y))).a;
                    float minNbr = min(min(min(aL, aR), min(aU, aD)), min(min(aLU, aRU), min(aLD, aRD)));
                    float innerRim = smoothstep(0.90, 0.10, minNbr) * smoothstep(0.16, 0.55, tex.a);
                    float t = _Time.y;

                    // ── Phase A：先做躯干材质基底色浸染（多状态叠加时互不覆盖细节） ──
                    if (_StunAmt > 0.005)
                    {
                        outRgb = lerp(outRgb, fixed3(luma, luma, luma * 1.05) * 0.91, 0.34 * _StunAmt);
                    }
                    if (_DefBreakAmt > 0.005)
                    {
                        outRgb = lerp(outRgb, outRgb * fixed3(1.14, 0.74, 0.70), 0.28 * _DefBreakAmt);
                    }
                    float flameN = 0.0;
                    float bodyHeat = 0.0;
                    if (_BurnAmt > 0.005)
                    {
                        float2 burnUv = float2(uv.x * 6.8 + sin(uv.y * 8.5 - t * 4.0) * 0.28, uv.y * 5.6 - t * 3.1);
                        flameN = fbm2(burnUv);
                        // 由脚部向肩头攀升的高温炙烤梯度，通体染出炽热焦红熔岩质感（保留角色深墨线稿与体积结构！）
                        bodyHeat = saturate((1.12 - uv.y * 0.45) * (0.62 + 0.65 * flameN));
                        fixed3 scorched = lerp(fixed3(0.46, 0.06, 0.01), fixed3(1.0, 0.46, 0.08), saturate(luma * 1.38));
                        outRgb = lerp(outRgb, scorched, 0.54 * bodyHeat * _BurnAmt);
                    }
                    if (_PoisonAmt > 0.005)
                    {
                        float2 pUv = float2(uv.x * 6.0, uv.y * 6.0 - t * 2.1);
                        float pn = fbm2(pUv);
                        fixed3 sickTint = lerp(fixed3(0.28, 0.08, 0.44), fixed3(0.56, 0.96, 0.34), smoothstep(0.42, 0.80, pn));
                        outRgb = lerp(outRgb, outRgb * fixed3(0.84, 0.74, 1.05) + sickTint * 0.30, 0.56 * _PoisonAmt);
                        outRgb += fixed3(0.60, 1.0, 0.36) * innerRim * (0.62 + 0.45 * pn) * _PoisonAmt;
                    }
                    if (_RageAmt > 0.005)
                    {
                        outRgb = lerp(outRgb, outRgb * fixed3(1.24, 0.74, 0.70), 0.36 * _RageAmt);
                    }

                    // ── Phase B：再叠高对比自发光裂纹 / 灼热轮廓焰边 / 战意轮廓流光（绝不被基底色洗淡） ──
                    if (_DefBreakAmt > 0.005)
                    {
                        float pulse = 0.68 + 0.32 * sin(t * 5.8);
                        float cracks = crackField(uv + float2(0.0, sin(t * 0.9) * 0.02)) * smoothstep(0.14, 0.48, tex.a);
                        fixed3 crackGlow = lerp(fixed3(1.0, 0.14, 0.10), fixed3(1.0, 0.78, 0.28), pulse);
                        outRgb += crackGlow * (cracks * 0.74 + innerRim * 0.46 * pulse) * _DefBreakAmt;
                    }
                    if (_BurnAmt > 0.005)
                    {
                        float heatWave = 0.80 + 0.20 * sin(t * 9.5 + uv.y * 6.5);
                        fixed3 moltenEdge = lerp(fixed3(1.0, 0.28, 0.04), fixed3(1.0, 0.94, 0.46), smoothstep(0.42, 0.84, flameN));
                        float hotSparks = smoothstep(0.65, 0.89, flameN) * heatWave;
                        outRgb += moltenEdge * (innerRim * (1.05 + 0.55 * flameN) + hotSparks * 0.76 + bodyHeat * 0.20) * _BurnAmt;
                    }
                    if (_RageAmt > 0.005)
                    {
                        float rn = fbm2(float2(uv.x * 5.5, uv.y * 5.5 - t * 3.6));
                        float rPulse = 0.72 + 0.28 * sin(t * 8.5);
                        outRgb += fixed3(1.0, 0.18, 0.14) * (innerRim * 1.15 * rPulse + smoothstep(0.56, 0.86, rn) * 0.48) * _RageAmt;
                    }
                    if (_BuffAmt > 0.005)
                    {
                        float sweep = sin(uv.y * 6.8 - t * 5.2) * 0.5 + 0.5;
                        float sheen = smoothstep(0.54, 0.95, sweep) * 0.30;
                        float rimPulse = 0.76 + 0.24 * sin(t * 6.2);
                        outRgb += _BuffColor.rgb * (innerRim * 1.05 * rimPulse + sheen) * _BuffAmt;
                    }
                }

                // 瞬时受击保明闪白（优先级最高，确保拳拳到肉反馈不受状态冲淡）
                fixed kFlash = saturate(_Flash);
                if (kFlash > 0.002)
                {
                    fixed curLuma = dot(outRgb, fixed3(0.30, 0.59, 0.11));
                    fixed3 tinted = saturate(_FlashColor.rgb * (0.48 + 0.85 * curLuma) + 0.10);
                    outRgb = lerp(outRgb, tinted, kFlash * 0.88);
                }

                return fixed4(saturate(outRgb), alpha);
            }
            ENDCG
        }
    }
}
