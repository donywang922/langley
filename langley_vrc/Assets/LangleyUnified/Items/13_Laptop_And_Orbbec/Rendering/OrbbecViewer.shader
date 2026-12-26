Shader "Langley/OrbbecViewer" {
 Properties {
    _Panel ("Orbbec UI Frame", 2D) = "black" {}
    _Live ("Gemini RGB", 2D) = "black" {}
    _LiveDepth ("Gemini Depth", 2D) = "black" {}
    _IrDots ("Real White-Wall IR Dot Matrix", 2D) = "black" {}
    _On ("Power On", Float) = 0
    _CamClip ("Camera Clip (near, far, maxDepth, irGain)", Vector) = (0.08, 6.5, 3.6, 1.0)
    _ImuAccel ("IMU Accel (x, y, z, tempC)", Vector) = (-0.48, -9.70, -1.73, 25.63)
    _ImuGyro ("IMU Gyro (x, y, z, timeSec)", Vector) = (0.004, -0.004, -0.007, 0)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard
  #pragma target 3.0
  #include "UnityCG.cginc"

  sampler2D _Panel;
  sampler2D _Live;
  sampler2D _IrDots;
  UNITY_DECLARE_DEPTH_TEXTURE(_LiveDepth);
  float _On;
  float4 _CamClip;
  float4 _ImuAccel;
  float4 _ImuGyro;

  struct Input {
      float2 uv_Panel;
  };

  float Hash12(float2 p) {
      float3 p3 = frac(float3(p.xyx) * 0.1031);
      p3 += dot(p3, p3.yzx + 33.33);
      return frac((p3.x + p3.y) * p3.z);
  }

  float SampleLinearDepth(float2 uv) {
      float d = SAMPLE_DEPTH_TEXTURE(_LiveDepth, uv);
      #if defined(UNITY_REVERSED_Z)
          d = 1.0 - d;
      #endif
      float n = max(0.01, _CamClip.x);
      float f = max(n + 0.1, _CamClip.y);
      return (n * f) / max(1e-5, f - d * (f - n));
  }

  // Authentic Orbbec Viewer rainbow/jet depth colormap (sRGB space)
  float3 OrbbecJet(float t) {
      t = saturate(t);
      float3 c;
      if (t < 0.20) {
          c = lerp(float3(0.02, 0.06, 0.92), float3(0.0, 0.88, 1.0), t / 0.20);
      } else if (t < 0.45) {
          c = lerp(float3(0.0, 0.88, 1.0), float3(0.18, 0.98, 0.20), (t - 0.20) / 0.25);
      } else if (t < 0.68) {
          c = lerp(float3(0.18, 0.98, 0.20), float3(1.0, 0.94, 0.02), (t - 0.45) / 0.23);
      } else if (t < 0.86) {
          c = lerp(float3(1.0, 0.94, 0.02), float3(1.0, 0.36, 0.0), (t - 0.68) / 0.18);
      } else {
          c = lerp(float3(1.0, 0.36, 0.0), float3(0.68, 0.0, 0.0), (t - 0.86) / 0.14);
      }
      return c;
  }

  // 5x7 crisp bitmap font using a flat lookup table (zero parser stack depth!):
  // 0..9 = digits, 10=':', 11='-', 12='.', 13=' ', 14='x', 15='y', 16='z',
  // 17='m', 18='/', 19='s', 20='^', 21='r', 22='a', 23='d'
  float Glyph5x7(int id, float gx, float gy) {
      int col = (int)floor(gx);
      int row = (int)floor(gy);
      if (col < 0 || col > 4 || row < 0 || row > 6 || id < 0 || id > 23) return 0.0;
      static const int ROWS[168] = {
          // 0..9
          14,17,17,17,17,17,14,
           4,12, 4, 4, 4, 4,14,
          14,17, 1, 6, 8,16,31,
          14,17, 1, 6, 1,17,14,
           2, 6,10,18,31, 2, 2,
          31,16,30, 1, 1,17,14,
          14,16,30,17,17,17,14,
          31, 1, 2, 4, 8, 8, 8,
          14,17,17,14,17,17,14,
          14,17,17,14, 1,17,14,
          // 10:':'  11:'-'  12:'.'  13:' '
           0, 0, 4, 0, 0, 4, 0,
           0, 0, 0,14, 0, 0, 0,
           0, 0, 0, 0, 0, 0, 4,
           0, 0, 0, 0, 0, 0, 0,
          // 14:'x'  15:'y'  16:'z'
           0, 0,17,10, 4,10,17,
           0, 0,17,17,10, 4, 8,
           0, 0,31, 2, 4, 8,31,
          // 17:'m'  18:'/'  19:'s'  20:'^'
           0, 0,26,21,21,21,21,
           0, 1, 2, 4, 8,16, 0,
           0, 0,15,16,14, 1,30,
           4,10, 0, 0, 0, 0, 0,
          // 21:'r'  22:'a'  23:'d'
           0, 0,22,25,16,16,16,
           0, 0,14, 1,15,17,15,
           1, 1,15,17,17,17,15
      };
      int bits = ROWS[id * 7 + row];
      int bit = 4 - col;
      return fmod(floor((float)bits / exp2((float)bit)), 2.0);
  }

  float DrawImuLine(float2 px, float x0, float y0, float cw, float ch, int axisGlyph, float val, bool isGyro) {
      float lx = px.x - x0;
      float ly = px.y - y0;
      if (lx < 0.0 || ly < 0.0 || lx >= cw * 16.0 || ly >= ch) return 0.0;
      int slot = (int)floor(lx / cw);
      float cx = (lx - slot * cw) / cw * 6.0;
      float cy = ly / ch * 7.0;

      bool neg = val < 0.0;
      float av = min(abs(val), 99.999);
      // The sign is drawn separately. The magnitude is at most 99.999.
      uint scaled = (uint)floor(av * 1000.0 + 0.5);
      uint iPart = scaled / 1000u;
      uint fPart = scaled - iPart * 1000u;
      int dTens = (int)(iPart / 10u);
      int dOnes = (int)(iPart % 10u);
      int f1 = (int)(fPart / 100u);
      int f2 = (int)((fPart / 10u) % 10u);
      int f3 = (int)(fPart % 10u);

      int lineIds[16];
      lineIds[0] = axisGlyph;
      lineIds[1] = 10;
      lineIds[2] = 13;
      lineIds[3] = neg ? 11 : 13;
      lineIds[4] = (dTens > 0) ? dTens : 13;
      lineIds[5] = dOnes;
      lineIds[6] = 12;
      lineIds[7] = f1;
      lineIds[8] = f2;
      lineIds[9] = f3;
      lineIds[10] = 13;
      lineIds[11] = isGyro ? 21 : 17;
      lineIds[12] = isGyro ? 22 : 18;
      lineIds[13] = isGyro ? 23 : 19;
      lineIds[14] = isGyro ? 18 : 20;
      lineIds[15] = isGyro ? 19 : 2;
      int gid = lineIds[clamp(slot, 0, 15)];
      return Glyph5x7(gid, cx, cy);
  }

  half3 RenderImuBar(float2 px, float yMin, float yMax, int axisGlyph, float val, float maxRange, bool isGyro) {
      half3 barBg = GammaToLinearSpace(half3(41.0, 69.0, 115.0) / 255.0);
      half3 barFill = GammaToLinearSpace(half3(58.0, 118.0, 212.0) / 255.0);
      half3 barBorder = GammaToLinearSpace(half3(64.0, 102.0, 162.0) / 255.0);
      half3 zeroLine = GammaToLinearSpace(half3(105.0, 150.0, 220.0) / 255.0);

      half3 c = barBg;
      float normVal = clamp(val / maxRange, -1.0, 1.0);
      float xCenter = 760.0;
      float xFillEnd = xCenter + normVal * 355.0;
      if ((normVal >= 0.0 && px.x >= xCenter && px.x <= xFillEnd) ||
          (normVal < 0.0 && px.x <= xCenter && px.x >= xFillEnd)) {
          c = barFill;
      }
      if (abs(px.x - xCenter) < 1.2) c = zeroLine;
      if (px.x < 397.0 || px.x > 1123.0 || px.y < yMin + 1.5 || px.y > yMax - 1.5) c = barBorder;

      float textW = 16.0 * 11.5;
      float textX = xCenter - textW * 0.5;
      float textY = (yMin + yMax) * 0.5 - 9.0;
      float g = DrawImuLine(px, textX, textY, 11.5, 18.0, axisGlyph, val, isGyro);
      c = lerp(c, half3(0.95, 0.97, 1.0), g);
      return c;
  }

  // 4x6 DOE projector regional brightness variation (6 cols x 4 rows)
  // Matches real Orbbec Gemini 335 white-wall capture + clear 4x6 sub-array modulation
  float Region4x6Gain(float2 uv) {
      float2 gridUV = float2(uv.x * 6.0, (1.0 - uv.y) * 4.0);
      float2 tileId = floor(gridUV);
      float2 tileFrac = frac(gridUV);
      // Slight distinct per-tile gain across the 4x6 grid (0.72..1.18) on top of the real capture's radial/DOE pattern
      float h = Hash12(tileId + float2(5.3, 2.9));
      float perTile = lerp(0.74, 1.18, h);
      // Subtle VCSEL/DOE sub-array seam border
      float sx = smoothstep(0.0, 0.035, tileFrac.x) * smoothstep(0.0, 0.035, 1.0 - tileFrac.x);
      float sy = smoothstep(0.0, 0.045, tileFrac.y) * smoothstep(0.0, 0.045, 1.0 - tileFrac.y);
      float seam = lerp(0.72, 1.0, sx * sy);
      return perTile * seam;
  }

  void surf(Input IN, inout SurfaceOutputStandard o) {
      o.Albedo = half3(0.008, 0.008, 0.009);
      o.Smoothness = 0.72;
      if (_On < 0.5) {
          o.Emission = 0;
          return;
      }

      float2 p = IN.uv_Panel;
      float2 px = float2(p.x * 1920.0, (1.0 - p.y) * 1080.0);
      half3 col = tex2D(_Panel, p).rgb;

      // 1. TOP-LEFT PANEL: Color (彩色) x=[375..1143], y=[112..545]
      if (px.x >= 375.0 && px.x <= 1143.0 && px.y >= 112.0 && px.y <= 545.0) {
          float2 uv = float2((px.x - 375.0) / 768.0, 1.0 - (px.y - 112.0) / 433.0);
          col = tex2D(_Live, uv).rgb;
      }
      // 2. TOP-RIGHT PANEL: Depth (深度) x=[1148..1916], y=[111..546]
      else if (px.x >= 1148.0 && px.x <= 1916.0 && px.y >= 111.0 && px.y <= 546.0) {
          float2 uv = float2((px.x - 1148.0) / 768.0, 1.0 - (px.y - 111.0) / 435.0);
          float z = SampleLinearDepth(uv);
          float disp = clamp(0.014 / max(z, 0.25), 0.004, 0.045);
          float zNeighbor = SampleLinearDepth(float2(min(0.998, uv.x + disp), uv.y));
          bool invalid = (z < 0.14) || (z > (_CamClip.y - 0.15)) || ((z - zNeighbor) > 0.22);
          if (invalid) {
              col = half3(0, 0, 0);
          } else {
              float t = saturate((z - 0.25) / max(0.5, _CamClip.z));
              col = GammaToLinearSpace(OrbbecJet(t));
          }
      }
      // 3. BOTTOM-RIGHT PANEL: Left IR Structured-Light Dot Matrix (左红外) x=[1148..1916], y=[604..1039]
      //    Samples the real captured Orbbec white-wall dot-matrix texture with depth disparity,
      //    inverse-distance brightness falloff, and 4x6 grid regional brightness variation!
      else if (px.x >= 1148.0 && px.x <= 1916.0 && px.y >= 604.0 && px.y <= 1039.0) {
          float2 uv = float2((px.x - 1148.0) / 768.0, 1.0 - (px.y - 604.0) / 435.0);
          float z = SampleLinearDepth(uv);
          half3 rgb = tex2D(_Live, uv).rgb;
          float luma = pow(saturate(dot(rgb, float3(0.299, 0.587, 0.114))), 0.45);

          // Real stereo baseline horizontal shift of projected dots on foreground vs background surfaces
          float2 dotUV = float2(frac(uv.x + 0.016 / max(z, 0.25)), uv.y);
          float rawDot = tex2D(_IrDots, dotUV).r;

          // Distance-based brightness falloff (bright close, dim far) + 4x6 grid regional brightness
          float distGain = saturate(1.48 / (0.18 + z * z * 0.85));
          float gridGain = Region4x6Gain(uv);

          // Base monochrome IR scene reflectance (also slightly distance-lit + 4x6 flood modulated)
          float floodDist = saturate(1.10 / (0.35 + z * z * 0.52));
          float baseIr = luma * (0.15 + 0.34 * floodDist) * lerp(0.82, 1.12, gridGain * 0.85);

          // Projected IR dots modulated by surface IR reflectance (very dark hair/cloth absorbs slightly more)
          float surfRefl = lerp(0.45, 1.15, luma);
          float dotContrib = rawDot * distGain * gridGain * surfRefl * _CamClip.w;

          float noise = (Hash12(floor(px * 0.5) + frac(_Time.y * 17.0)) - 0.5) * 0.022;
          float irSrgb = saturate(baseIr + dotContrib + noise);
          col = GammaToLinearSpace(irSrgb.xxx);
      }
      // 4. BOTTOM-LEFT PANEL: IMU Live Accelerometer & Gyroscope (x=[395..1125])
      else if (px.x >= 395.0 && px.x <= 1125.0 && px.y >= 638.0 && px.y <= 1021.0) {
          if (px.y >= 638.0 && px.y <= 689.0) col = RenderImuBar(px, 638.0, 689.0, 14, _ImuAccel.x, 15.0, false);
          else if (px.y >= 694.0 && px.y <= 745.0) col = RenderImuBar(px, 694.0, 745.0, 15, _ImuAccel.y, 15.0, false);
          else if (px.y >= 750.0 && px.y <= 801.0) col = RenderImuBar(px, 750.0, 801.0, 16, _ImuAccel.z, 15.0, false);
          else if (px.y >= 858.0 && px.y <= 909.0) col = RenderImuBar(px, 858.0, 909.0, 14, _ImuGyro.x, 4.0, true);
          else if (px.y >= 914.0 && px.y <= 965.0) col = RenderImuBar(px, 914.0, 965.0, 15, _ImuGyro.y, 4.0, true);
          else if (px.y >= 970.0 && px.y <= 1021.0) col = RenderImuBar(px, 970.0, 1021.0, 16, _ImuGyro.z, 4.0, true);
      }

      o.Emission = col * _On * 0.85;
  }
  ENDCG
 }
 Fallback "Diffuse"
}
