Shader "PetTower/VolumetricShield"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _CoreColor ("Core Color", Color) = (0.16, 0.72, 0.96, 1)
        _RimColor ("Rim Color", Color) = (0.68, 0.98, 1.0, 1)
        _InkColor ("Outer Ink Contour", Color) = (0.05, 0.24, 0.38, 1)
        _LayerMode ("Layer Mode (0=Back, 1=Front)", Float) = 1.0
        _SanctuaryMode ("Left-Anchored Full-Squad Arch (0=Oval, 1=Sanctuary)", Float) = 0.0
        _FresnelPow ("Fresnel Power", Range(2.0, 5.0)) = 3.45
        _HexScale ("Hex Density", Range(3.0, 14.0)) = 7.5
        _AlphaScale ("Overall Alpha", Range(0.0, 1.5)) = 1.0
        _HitFlash ("Hit Ripple Intensity", Range(0.0, 1.0)) = 0.0
        _RippleRadius ("Hit Ripple Radius", Range(0.0, 2.5)) = 0.0
        _HitDir ("Hit Direction XY", Vector) = (0.94, 0.04, 0, 0)
        _LowFlicker ("Low HP Flicker", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 uv       : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _CoreColor;
            fixed4 _RimColor;
            fixed4 _InkColor;
            float _LayerMode;
            float _SanctuaryMode;
            float _FresnelPow;
            float _HexScale;
            float _AlphaScale;
            float _HitFlash;
            float _RippleRadius;
            float4 _HitDir;
            float _LowFlicker;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.uv = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            // WebGL GLSL ES 1.0 safe hexagonal edge SDF (no fwidth/dFdx, abs-safe fmod)
            float hexEdgeMask(float2 p)
            {
                float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = abs(fmod(p + 100.0, r)) - h;
                float2 b = abs(fmod(p + 100.0 - h, r)) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                float2 ag = abs(gv);
                float dist = max(dot(ag, normalize(r)), ag.x);
                return smoothstep(0.415, 0.485, dist);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 p;
                float r;
                float edgeSoft;
                if (_SanctuaryMode > 0.5)
                {
                    // 全阵左锚定天穹护壁（覆盖整个左半战区，0% 割裂前2后3全部5只灵宠！）
                    // uv.x=0 紧贴左屏沿处于极净内部，uv.x=1 为右侧迎敌曲面晶壁外沿；
                    // 纵向乘 0.74 使后排左上弓狐头顶与左下白鹤脚底 100% 稳居 r<0.82 极净罩内，
                    // 而右侧弧面自然从顶部柔滑下弯、迎敌饱满突出并稳锚至底部青玉地坪！
                    p = float2(IN.uv.x, (IN.uv.y * 2.0 - 1.0) * 0.74);
                    float pxPos = max(0.0, p.x);
                    float sx = pow(pxPos, 2.8);
                    float sy = pow(abs(p.y), 2.8);
                    r = pow(sx + sy + 0.00001, 1.0 / 2.8);
                    float vFade = smoothstep(0.0, 0.06, IN.uv.y) * smoothstep(1.0, 0.94, IN.uv.y);
                    edgeSoft = (1.0 - smoothstep(0.955, 0.996, r)) * vFade;
                }
                else
                {
                    p = IN.uv * 2.0 - 1.0;
                    r = length(p);
                    edgeSoft = 1.0 - smoothstep(0.955, 0.996, r);
                }

                if (r >= 1.0) return fixed4(0, 0, 0, 0);

                float r2 = r * r;
                float z = sqrt(max(0.0001, 1.0 - r2));
                float3 N = normalize(float3(p.x, p.y, z));

                // 底部接地光带（营造结界由青玉地面升起包裹全阵的实体锚定感）
                float groundGlow = _SanctuaryMode > 0.5
                    ? smoothstep(0.22, 0.02, IN.uv.y) * smoothstep(0.99, 0.40, r) * (0.45 + 0.55 * smoothstep(0.15, 0.82, IN.uv.x))
                    : smoothstep(-0.48, -0.94, p.y) * smoothstep(0.99, 0.55, r);

                // 球面经纬投影六角符文晶格（仅在外弧曲率处显现，中心 0 遮挡）
                float2 sphUv = p / (z + 0.58) * _HexScale;
                sphUv.y -= _Time.y * 0.40;
                float hexLine = hexEdgeMask(sphUv);

                // 残盾预警微闪
                float flicker = 1.0 - _LowFlicker * (0.28 + 0.22 * sin(_Time.y * 24.0));

                // L1 背后凹面内壳（位于灵宠背后，极轻通透 Alpha<=0.22，建立前后立体景深）
                if (_LayerMode < 0.5)
                {
                    float backRim = pow(1.0 - z, 2.4);
                    float backHex = hexLine * smoothstep(0.55, 0.93, r) * 0.30;
                    fixed3 bCol = lerp(_CoreColor.rgb * 0.56, _RimColor.rgb * 0.74, backRim * 0.65 + backHex);
                    float bAlpha = (0.025 + backRim * 0.14 + backHex * 0.06 + groundGlow * 0.10) * edgeSoft * _AlphaScale * flicker;
                    bAlpha = min(bAlpha, 0.22);
                    return fixed4(bCol * IN.color.rgb, bAlpha * IN.color.a);
                }

                // L2 前方球面菲涅尔主罩（中心极净通透 <= 0.015 不糊 5 只灵宠，右侧迎敌弧面光壁锐亮立体！）
                float fresnel = pow(saturate(1.0 - z), _FresnelPow);
                // 在 Sanctuary 模式下强化右侧迎敌弧面立体厚度，同时让左半 5 宠所在内部极净通透
                float frontWeight = _SanctuaryMode > 0.5 ? smoothstep(0.18, 0.78, p.x) * 0.72 + 0.28 : 1.0;
                float rimBand = smoothstep(0.84, 0.952, r) * (1.0 - smoothstep(0.958, 0.993, r));
                float outerInk = smoothstep(0.952, 0.972, r) * (1.0 - smoothstep(0.978, 0.996, r));

                float hexArc = hexLine * smoothstep(0.72, 0.95, r) * frontWeight;

                // 曲面玻璃高光新月（迎敌右侧弧面主高光 + 顶部轻盈弧光）
                float3 lightDir = normalize(float3(0.64, 0.44, 0.62));
                float spec = pow(saturate(dot(N, lightDir)), 16.0) * smoothstep(0.35, 0.88, r);
                float3 lightDir2 = normalize(float3(-0.20, 0.72, 0.66));
                float spec2 = pow(saturate(dot(N, lightDir2)), 22.0) * smoothstep(0.52, 0.92, r) * 0.48;

                // 迎敌受击六角冲击波涟漪（从 _HitDir 向整道光壁扩散！）
                float distToHit = length(p - _HitDir.xy);
                float waveRing = smoothstep(0.30, 0.0, abs(distToHit - _RippleRadius));
                float impactCore = smoothstep(0.46, 0.0, distToHit) * _HitFlash;
                float hitWave = _HitFlash * (waveRing * (0.50 + 0.72 * hexLine) + impactCore * 0.90);

                fixed3 col = lerp(_CoreColor.rgb, _RimColor.rgb, saturate(fresnel * 0.86 + rimBand * 0.82 + hexArc * 0.45));
                col += fixed3(0.90, 0.99, 1.0) * (spec * 0.88 + spec2 * 0.55);
                col = lerp(col, fixed3(1.0, 0.99, 0.92), saturate(hitWave * 0.90));
                col = lerp(col, _InkColor.rgb, outerInk * 0.42);

                float baseAlpha = (fresnel * 0.58 + rimBand * 0.64 + hexArc * 0.28 + spec * 0.42 + spec2 * 0.24) * frontWeight
                                + groundGlow * 0.22 + outerInk * 0.42;
                float finalAlpha = saturate(baseAlpha + hitWave * 0.80) * edgeSoft * _AlphaScale * flicker;
                return fixed4(col * IN.color.rgb, finalAlpha * IN.color.a);
            }
            ENDCG
        }
    }
}
