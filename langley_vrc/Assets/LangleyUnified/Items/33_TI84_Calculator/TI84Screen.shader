Shader "Langley/TI84Screen"
{
    Properties
    {
        _StatusTex ("Status Bar Texture (TI-84 Ref)", 2D) = "white" {}
        _On ("Power On", Range(0, 1)) = 0
        _Progress ("Draw Progress (0..1)", Range(0, 1)) = 0
        _Brightness ("Backlight Brightness", Range(0.1, 2.0)) = 0.92
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler2D _StatusTex;
            float _On;
            float _Progress;
            float _Brightness;
            float _UdonLangleyNight;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos    : SV_POSITION;
                float2 uv     : TEXCOORD0;
                float3 wPos   : TEXCOORD1;
                float3 wNorm  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.wPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wNorm = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            // Crisp 1-pixel TI-84 Plus CE line helper in graph coordinates
            float CurveMask(float yVal, float yCurve, float dyDx, float pxSizeY)
            {
                // Compensate for steep slope near ellipse edges so curve thickness stays uniform
                float dist = abs(yVal - yCurve) / sqrt(1.0 + dyDx * dyDx * 0.55);
                return 1.0 - smoothstep(pxSizeY * 0.95, pxSizeY * 1.65, dist);
            }

            // Anti-aliased periodic hatch line (zero Moire aliasing at any camera distance)
            float HatchLine(float coord, float period, float duty)
            {
                float t = coord / period;
                float fw = max(fwidth(t), 0.001);
                float f = frac(t);
                // Distance to the stripe centered at [0, duty]
                float edge0 = smoothstep(0.0, fw * 0.85, f);
                float edge1 = 1.0 - smoothstep(duty - fw * 0.85, duty + fw * 0.15, f);
                float lineMask = edge0 * edge1;
                // Smoothly filter to average duty when sub-pixel so no Moire bands ever appear
                return lerp(lineMask, duty, saturate((fw - 0.35) / 0.45));
            }

            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.uv;
                half3 wNorm = normalize(i.wNorm);
                half3 viewDir = normalize(UnityWorldSpaceViewDir(i.wPos));
                half ndv = saturate(dot(wNorm, viewDir));
                half fresnel = pow(1.0 - ndv, 4.0);
                half nightMul = lerp(1.0, 0.08, saturate(_UdonLangleyNight));

                // Dark reflective LCD glass when powered off
                half3 offCol = half3(0.015, 0.018, 0.022) * nightMul + half3(0.08, 0.09, 0.10) * fresnel * nightMul;
                if (_On < 0.01)
                {
                    return half4(offCol, 1.0);
                }

                // Default outer bezel border (TI-84 Plus CE light cool gray)
                half3 lcd = half3(0.76, 0.79, 0.83);

                // Top status bar: v >= 0.896 -> sample pixel-sharp status bar from reference texture
                if (uv.y >= 0.896)
                {
                    lcd = tex2D(_StatusTex, uv).rgb;
                    // TI-84 Plus CE animated yellow busy spinner just left of battery icon while graphing
                    if (_Progress > 0.002 && _Progress < 0.995)
                    {
                        float2 bCenter = float2(0.875, 0.950);
                        float2 bp = (uv - bCenter) / float2(0.024, 0.032);
                        float r = length(bp);
                        if (r < 1.0 && r > 0.25)
                        {
                            float ang = atan2(bp.y, bp.x) + _Time.y * 8.5;
                            float seg = frac(ang / 6.2831853 * 4.0);
                            if (seg < 0.48)
                                lcd = half3(0.98, 0.84, 0.12);
                        }
                    }
                }
                else
                {
                    // Graph canvas box matching m11_TI84_Plus_CE_ScreenDefault.png
                    float2 cMin = float2(0.0875, 0.0729);
                    float2 cMax = float2(0.9141, 0.8458);
                    if (all(uv >= cMin) && all(uv <= cMax))
                    {
                        float2 guv = (uv - cMin) / (cMax - cMin);
                        // TI-84 graph window: X in [-11.4, 11.4], Y in [-8.0, 8.0]
                        float X = lerp(-11.4, 11.4, guv.x);
                        float Y = lerp(-8.0, 8.0, guv.y);
                        float pxX = 22.8 / 264.0;
                        float pxY = 16.0 / 186.0;

                        // Clean white canvas + subtle TI-84 grid dots
                        lcd = half3(0.97, 0.975, 0.98);
                        float gx = abs(frac(X + 0.5) - 0.5);
                        float gy = abs(frac(Y + 0.5) - 0.5);
                        if (gx < 0.06 && gy < 0.06 && abs(X) <= 10.2 && abs(Y) <= 7.2)
                            lcd = lerp(lcd, half3(0.84, 0.86, 0.88), 0.7);

                        // Coordinate axes & integer tick marks
                        float axisLine = max(
                            1.0 - smoothstep(pxY * 0.55, pxY * 1.1, abs(Y)),
                            1.0 - smoothstep(pxX * 0.55, pxX * 1.1, abs(X))
                        );
                        float xTick = (abs(Y) < 0.24 && abs(X) <= 10.15 && abs(X) > 0.4)
                            ? (1.0 - smoothstep(pxX * 0.45, pxX * 0.95, abs(X - round(X)))) : 0.0;
                        float yTick = (abs(X) < 0.24 && abs(Y) <= 7.15 && abs(Y) > 0.4)
                            ? (1.0 - smoothstep(pxY * 0.45, pxY * 0.95, abs(Y - round(Y)))) : 0.0;
                        float axes = saturate(max(axisLine, max(xTick, yTick)));
                        lcd = lerp(lcd, half3(0.18, 0.20, 0.22), axes);

                        // ----------------------------------------------------------
                        // Sequential 5-equation TI-84 Plus CE graphing animation:
                        //   Stage 1 [0.00..0.16]: Y1 = -2 - sqrt(9 - X^2)              (Blue smile arc)
                        //   Stage 2 [0.16..0.37]: Y2 = 3 + 4/3*sqrt(9 - (X - 6)^2)     (Right eye top + vertical shade below)
                        //   Stage 3 [0.37..0.58]: Y3 = 3 - 4/3*sqrt(9 - (X - 6)^2)     (Right eye bottom + horizontal shade above -> grid)
                        //   Stage 4 [0.58..0.79]: Y4 = 3 + 4/3*sqrt(9 - (X + 6)^2)     (Left eye top + / diag shade below)
                        //   Stage 5 [0.79..1.00]: Y5 = 3 - 4/3*sqrt(9 - (X + 6)^2)     (Left eye bottom + \ diag shade above -> crosshatch)
                        // ----------------------------------------------------------
                        float p = saturate(_Progress);
                        half3 tiBlue = half3(0.05, 0.24, 0.88);
                        half3 tiRed  = half3(0.86, 0.14, 0.10);

                        // Pixel coordinates on canvas for crisp hatch patterns (matching real TI-84 320x240 LCD)
                        float2 pix = guv * float2(264.0, 186.0);

                        // Stage 1: Y1 = -2 - sqrt(9 - X^2), X in [-3, 3]
                        float s1 = saturate(p / 0.16);
                        if (s1 > 0.0)
                        {
                            float xLim1 = lerp(-3.0, 3.0, s1);
                            if (X >= -3.0 && X <= xLim1)
                            {
                                float rad1 = max(0.0, 9.0 - X * X);
                                float sRad1 = sqrt(rad1);
                                float y1 = -2.0 - sRad1;
                                float d1 = X / max(sRad1, 0.15);
                                float m1 = CurveMask(Y, y1, d1, pxY * 1.05);
                                lcd = lerp(lcd, tiBlue, m1);
                            }
                        }

                        // Stage 2: Y2 = 3 + (4/3)*sqrt(9 - (X - 6)^2), Shade Below (vertical red lines)
                        float s2 = saturate((p - 0.16) / 0.21);
                        if (s2 > 0.0)
                        {
                            float xLim2 = lerp(3.0, 9.0, s2);
                            if (X >= 3.0 && X <= xLim2)
                            {
                                float dx = X - 6.0;
                                float rad = max(0.0, 9.0 - dx * dx);
                                float sRad = sqrt(rad);
                                float y2 = 3.0 + (4.0 / 3.0) * sRad;
                                float d2 = -(4.0 / 3.0) * dx / max(sRad, 0.15);
                                if (Y <= y2)
                                {
                                    // Vertical hatch every 3.5 LCD pixels (anti-aliased)
                                    float vHatch = HatchLine(pix.x, 3.5, 0.38);
                                    lcd = lerp(lcd, tiRed, vHatch * 0.82);
                                }
                                float m2 = CurveMask(Y, y2, d2, pxY * 1.0);
                                lcd = lerp(lcd, tiRed, m2);
                            }
                        }

                        // Stage 3: Y3 = 3 - (4/3)*sqrt(9 - (X - 6)^2), Shade Above (horizontal red lines -> cross grid inside right eye!)
                        float s3 = saturate((p - 0.37) / 0.21);
                        if (s3 > 0.0)
                        {
                            float xLim3 = lerp(3.0, 9.0, s3);
                            if (X >= 3.0 && X <= xLim3)
                            {
                                float dx = X - 6.0;
                                float rad = max(0.0, 9.0 - dx * dx);
                                float sRad = sqrt(rad);
                                float y3 = 3.0 - (4.0 / 3.0) * sRad;
                                float d3 = (4.0 / 3.0) * dx / max(sRad, 0.15);
                                if (Y >= y3)
                                {
                                    // Horizontal hatch every 3.5 LCD pixels (anti-aliased, overlaps Y2 inside right eye!)
                                    float hHatch = HatchLine(pix.y, 3.5, 0.38);
                                    lcd = lerp(lcd, tiRed, hHatch * 0.82);
                                }
                                float m3 = CurveMask(Y, y3, d3, pxY * 1.0);
                                lcd = lerp(lcd, tiRed, m3);
                            }
                        }

                        // Stage 4: Y4 = 3 + (4/3)*sqrt(9 - (X + 6)^2), Shade Below (forward-slash / diag red lines)
                        float s4 = saturate((p - 0.58) / 0.21);
                        if (s4 > 0.0)
                        {
                            float xLim4 = lerp(-9.0, -3.0, s4);
                            if (X >= -9.0 && X <= xLim4)
                            {
                                float dx = X + 6.0;
                                float rad = max(0.0, 9.0 - dx * dx);
                                float sRad = sqrt(rad);
                                float y4 = 3.0 + (4.0 / 3.0) * sRad;
                                float d4 = -(4.0 / 3.0) * dx / max(sRad, 0.15);
                                if (Y <= y4)
                                {
                                    float dHatch1 = HatchLine(pix.x - pix.y, 4.4, 0.36);
                                    lcd = lerp(lcd, tiRed, dHatch1 * 0.82);
                                }
                                float m4 = CurveMask(Y, y4, d4, pxY * 1.0);
                                lcd = lerp(lcd, tiRed, m4);
                            }
                        }

                        // Stage 5: Y5 = 3 - (4/3)*sqrt(9 - (X + 6)^2), Shade Above (back-slash \ diag red lines -> diamond crosshatch inside left eye!)
                        float s5 = saturate((p - 0.79) / 0.21);
                        if (s5 > 0.0)
                        {
                            float xLim5 = lerp(-9.0, -3.0, s5);
                            if (X >= -9.0 && X <= xLim5)
                            {
                                float dx = X + 6.0;
                                float rad = max(0.0, 9.0 - dx * dx);
                                float sRad = sqrt(rad);
                                float y5 = 3.0 - (4.0 / 3.0) * sRad;
                                float d5 = (4.0 / 3.0) * dx / max(sRad, 0.15);
                                if (Y >= y5)
                                {
                                    float dHatch2 = HatchLine(pix.x + pix.y, 4.4, 0.36);
                                    lcd = lerp(lcd, tiRed, dHatch2 * 0.82);
                                }
                                float m5 = CurveMask(Y, y5, d5, pxY * 1.0);
                                lcd = lerp(lcd, tiRed, m5);
                            }
                        }
                    }
                }

                // Convert authored sRGB LCD colors to linear space and scale by backlight brightness
                half3 litCol = GammaToLinearSpace(saturate(lcd)) * _Brightness + half3(0.04, 0.045, 0.05) * fresnel * nightMul;
                half3 finalCol = lerp(offCol, litCol, saturate(_On));
                return half4(finalCol, 1.0);
            }
            ENDCG
        }
    }
    FallBack "Unlit/Color"
}
