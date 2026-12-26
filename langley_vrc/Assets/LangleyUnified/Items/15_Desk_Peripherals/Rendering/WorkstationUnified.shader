Shader "Langley/WorkstationUnified" {
 Properties {
    _MainTex ("Application", 2D) = "white" {}
    _Mode ("Application ID", Float) = 0
    _Orbit ("Orbit", Vector) = (0.42, -0.64, 0, 0)
    _Note ("Key", Float) = -1
    _NoteMask ("Key Mask (lo16, hi9, vu, lastKey)", Vector) = (0, 0, 0, -1)
    _MusicState ("Music (startTime, duration, pausedTime, isPlaying)", Vector) = (0, 292, 0, 0)
 }
 SubShader {
  Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
  Pass {
   CGPROGRAM
   #pragma vertex vert_img
   #pragma fragment frag
   #pragma target 3.0
   #include "UnityCG.cginc"

   sampler2D _MainTex;
   float _Mode, _Note;
   float4 _Orbit;
   float4 _NoteMask;
   float4 _MusicState;

   float2 rotate2d(float2 p, float a) {
       float s = sin(a), c = cos(a);
       return float2(c * p.x - s * p.y, s * p.x + c * p.y);
   }

   // Crisp 3x5 / 5x7 bitmap glyph renderer for digits 0..9 (id 0..9) and colon ':' (id 10)
   // gx in [0, 5), gy in [0, 7) top-down
   float Glyph5x7(int id, float gx, float gy) {
       int col = (int)floor(gx);
       int row = (int)floor(gy);
       if (col < 0 || col > 4 || row < 0 || row > 6) return 0.0;
       // Each row is a 5-bit mask (bit 4 = leftmost col 0, bit 0 = rightmost col 4)
       int bits = 0;
       if (id == 0) {
           bits = (row == 0 || row == 6) ? 14 : 17;
       } else if (id == 1) {
           bits = (row == 0) ? 4 : (row == 1) ? 12 : (row == 6) ? 14 : 4;
       } else if (id == 2) {
           bits = (row == 0) ? 14 : (row == 1) ? 17 : (row == 2) ? 1 : (row == 3) ? 6 : (row == 4) ? 8 : (row == 5) ? 16 : 31;
       } else if (id == 3) {
           bits = (row == 0 || row == 6) ? 14 : (row == 1 || row == 5) ? 17 : (row == 3) ? 6 : 1;
       } else if (id == 4) {
           bits = (row == 0) ? 2 : (row == 1) ? 6 : (row == 2) ? 10 : (row == 3) ? 18 : (row == 4) ? 31 : 2;
       } else if (id == 5) {
           bits = (row == 0) ? 31 : (row == 1) ? 16 : (row == 2) ? 30 : (row == 3 || row == 4) ? 1 : (row == 5) ? 17 : 14;
       } else if (id == 6) {
           bits = (row == 0) ? 14 : (row == 1) ? 16 : (row == 2) ? 30 : (row == 3 || row == 4 || row == 5) ? 17 : 14;
       } else if (id == 7) {
           bits = (row == 0) ? 31 : (row == 1) ? 1 : (row == 2) ? 2 : (row == 3) ? 4 : (row == 4) ? 8 : 8;
       } else if (id == 8) {
           bits = (row == 0 || row == 3 || row == 6) ? 14 : 17;
       } else if (id == 9) {
           bits = (row == 0 || row == 3 || row == 6) ? 14 : (row == 1 || row == 2) ? 17 : (row == 4) ? 1 : 17;
       } else if (id == 10) { // ':'
           bits = (row == 2 || row == 5) ? 4 : 0;
       }
       int bit = 4 - col;
       return fmod(floor((float)bits / exp2((float)bit)), 2.0);
   }

   // Draws "H:MM:SS" inside rect starting at (x0, y0) with character cell (cw, ch)
   float DrawTimestamp(float2 px, float x0, float y0, float cw, float ch, float seconds) {
       float lx = px.x - x0;
       float ly = px.y - y0;
       if (lx < 0.0 || ly < 0.0 || lx >= cw * 7.0 || ly >= ch) return 0.0;
       int secTotal = (int)floor(max(0.0, seconds) + 0.001);
       int hrs = secTotal / 3600;
       int rem = secTotal - hrs * 3600;
       int mins = rem / 60;
       int secs = rem - mins * 60;

       int slot = (int)floor(lx / cw);
       float cx = (lx - slot * cw) / cw * 6.0; // 5 cols + 1 col spacing
       float cy = ly / ch * 7.0;
       int gid = 0;
       if (slot == 0) gid = hrs % 10;
       else if (slot == 1) gid = 10;
       else if (slot == 2) gid = (mins / 10) % 10;
       else if (slot == 3) gid = mins % 10;
       else if (slot == 4) gid = 10;
       else if (slot == 5) gid = (secs / 10) % 10;
       else gid = secs % 10;
       return Glyph5x7(gid, cx, cy);
   }

   // Orthographic view of the default Blender cube (Page 5: Trackball)
   half3 BlenderViewport(float2 uv, half3 bg) {
       float3 ro = float3((uv - float2(.413, .484)) * float2(1.77778, 1), -1);
       if (any(abs(ro.xy) > .34)) return bg;
       float3 rd = float3(0, 0, 1);
       ro.yz = rotate2d(ro.yz, _Orbit.x); rd.yz = rotate2d(rd.yz, _Orbit.x);
       ro.xz = rotate2d(ro.xz, _Orbit.y); rd.xz = rotate2d(rd.xz, _Orbit.y);
       float3 t = (-sign(rd) * .183 - ro) / (rd + 1e-6);
       float3 hit = abs(ro + rd * max(t.x, max(t.y, t.z)));
       if (any(hit > .184)) {
           if (abs(uv.x - .413) < .048 && abs(uv.y - .484) < .089) return .052;
           return bg;
       }
       if (dot(step(.178, hit), 1.0.xxx) > 1.5) return half3(.95, .37, .056);
       float3 n = step(.1829, hit) * -sign(rd);
       n.xz = rotate2d(n.xz, -_Orbit.y); n.yz = rotate2d(n.yz, -_Orbit.x);
       return (.11 + .55 * saturate(dot(n, normalize(float3(-.46, .72, -.59))))).xxx;
   }

   // Check if key k (0..24) is active in _NoteMask or legacy _Note
   float IsKeyActive(int k) {
       float bit = 0.0;
       if (k < 16) bit = fmod(floor(_NoteMask.x / exp2((float)k)), 2.0);
       else bit = fmod(floor(_NoteMask.y / exp2((float)(k - 16))), 2.0);
       if (_Note >= 0.0 && abs(_Note - (float)k) < 0.5) bit = 1.0;
       return bit;
   }

   half3 RenderMusicPlayer(float2 px, half3 c) {
       float dur = max(1.0, _MusicState.y);
       float curT = _MusicState.w > 0.5
           ? fmod(max(0.0, _Time.y - _MusicState.x), dur)
           : clamp(_MusicState.z, 0.0, dur);
       float remT = max(0.0, dur - curT);
       float prog = saturate(curT / dur);

       half3 bgCol = GammaToLinearSpace(half3(249.0, 245.0, 244.0) / 255.0);
       half3 trackGrey = GammaToLinearSpace(half3(137.0, 135.0, 135.0) / 255.0);
       half3 accentOrange = GammaToLinearSpace(half3(208.0, 63.0, 10.0) / 255.0);
       half3 textDark = GammaToLinearSpace(half3(34.0, 32.0, 32.0) / 255.0);

       // 1. Clean progress bar band & live orange fill + knob
       if (px.x >= 74.0 && px.x <= 1846.0 && px.y >= 969.0 && px.y <= 991.0) {
           c = bgCol;
           float knobX = lerp(77.0, 1842.0, prog);
           if (px.x >= 77.0 && px.x <= 1842.0 && abs(px.y - 980.0) <= 2.1) {
               c = (px.x <= knobX) ? accentOrange : trackGrey;
           }
           float dist = length(px - float2(knobX, 980.0));
           if (dist < 10.2) {
               half3 rimShadow = GammaToLinearSpace(half3(200.0, 194.0, 192.0) / 255.0);
               if (dist < 5.6) c = accentOrange;
               else if (dist < 8.8) c = half3(1.0, 1.0, 1.0);
               else c = lerp(rimShadow, c, smoothstep(8.8, 10.2, dist));
           }
       }

       // 2. Left elapsed timestamp (0:MM:SS)
       if (px.x >= 8.0 && px.x <= 66.0 && px.y >= 971.0 && px.y <= 990.0) {
           c = bgCol;
           float g = DrawTimestamp(px, 11.0, 974.0, 7.2, 12.5, curT);
           c = lerp(c, textDark, g);
       }

       // 3. Right remaining timestamp (0:MM:SS)
       if (px.x >= 1854.0 && px.x <= 1912.0 && px.y >= 971.0 && px.y <= 990.0) {
           c = bgCol;
           float g = DrawTimestamp(px, 1857.0, 974.0, 7.2, 12.5, remT);
           c = lerp(c, textDark, g);
       }

       // 4. Center Play/Pause button state (show Play triangle when paused)
       if (_MusicState.w < 0.5) {
           float2 bc = px - float2(960.0, 1039.0);
           if (length(bc) < 15.5) {
               c = GammaToLinearSpace(half3(250.0, 248.0, 247.0) / 255.0);
               // Right-pointing equilateral Play triangle
               float tx = bc.x + 5.0;
               float ty = abs(bc.y);
               if (tx >= 0.0 && tx <= 13.0 && ty <= (13.0 - tx) * 0.62) {
                   c = textDark;
               }
           }
       }
       return c;
   }

   half3 RenderPianoteq(float2 px, half3 c) {
       // 1. Pianoteq 9 Std 88-key piano keyboard: C3..C5 = 25 keys (k=0..24)
       // Measured exact pixel bounds in fl studio.png (1920x1080):
       // White keys C3..C5 (15 keys): x=[580..744], stride=11px, y=[721..796]
       // Black keys C#3..A#4 (10 keys): y=[721..776]
       if (px.x >= 578.0 && px.x <= 746.0 && px.y >= 721.0 && px.y <= 796.0) {
           int bkKey = -1;
           if (px.y <= 776.0) {
               if (px.x >= 586.0 && px.x <= 593.5) bkKey = 1;
               else if (px.x >= 599.0 && px.x <= 606.5) bkKey = 3;
               else if (px.x >= 618.0 && px.x <= 625.5) bkKey = 6;
               else if (px.x >= 631.0 && px.x <= 638.5) bkKey = 8;
               else if (px.x >= 643.0 && px.x <= 650.5) bkKey = 10;
               else if (px.x >= 663.0 && px.x <= 670.5) bkKey = 13;
               else if (px.x >= 676.0 && px.x <= 683.5) bkKey = 15;
               else if (px.x >= 695.0 && px.x <= 702.5) bkKey = 18;
               else if (px.x >= 708.0 && px.x <= 715.5) bkKey = 20;
               else if (px.x >= 720.0 && px.x <= 727.5) bkKey = 22;
           }

           if (bkKey >= 0) {
               if (IsKeyActive(bkKey) > 0.5) {
                   float vFrac = saturate((px.y - 721.0) / 55.0);
                   half3 pressedBk = GammaToLinearSpace(lerp(half3(0.18, 0.58, 0.96), half3(0.42, 0.85, 1.0), vFrac));
                   c = pressedBk;
               }
           } else if (px.x >= 580.0 && px.x <= 744.0) {
               int wIdx = (int)floor((px.x - 580.0) / 11.0);
               float localX = px.x - (580.0 + (float)wIdx * 11.0);
               if (wIdx >= 0 && wIdx <= 14 && localX <= 9.6) {
                   int oct = (wIdx >= 14) ? 2 : (wIdx >= 7 ? 1 : 0);
                   int deg = wIdx - oct * 7;
                   int semi = (deg == 0) ? 0 : (deg == 1) ? 2 : (deg == 2) ? 4 : (deg == 3) ? 5 : (deg == 4) ? 7 : (deg == 5) ? 9 : 11;
                   int wkKey = oct * 12 + semi;
                   if (wkKey <= 24 && IsKeyActive(wkKey) > 0.5) {
                       float vFrac = saturate((px.y - 721.0) / 75.0);
                       half3 pressedWk = GammaToLinearSpace(lerp(half3(0.28, 0.62, 0.94), half3(0.55, 0.84, 1.0), vFrac));
                       // Recessed top shadow when key is pushed down
                       float topShadow = lerp(0.55, 1.0, smoothstep(721.0, 736.0, px.y));
                       c = lerp(c, pressedWk, 0.85) * topShadow;
                   }
               }
           }
       }

       // 2. Pianoteq Stereo Output VU Meter (x=[620..744], y=[549..560])
       float vu = saturate(_NoteMask.z);
       if (px.x >= 620.0 && px.x <= 744.0 && px.y >= 549.0 && px.y <= 560.0) {
           float mFrac = (px.x - 620.0) / 124.0;
           bool isSeg = frac((px.x - 620.0) * 0.25) < 0.72 && abs(px.y - 554.5) > 0.7;
           half3 darkMeter = GammaToLinearSpace(half3(0.08, 0.09, 0.07));
           if (mFrac < vu && isSeg) {
               half3 ledCol = mFrac < 0.68
                   ? GammaToLinearSpace(half3(0.25, 0.92, 0.22))
                   : (mFrac < 0.88 ? GammaToLinearSpace(half3(0.98, 0.86, 0.14)) : GammaToLinearSpace(half3(1.0, 0.22, 0.14)));
               c = ledCol;
           } else if (vu > 0.01) {
               c = darkMeter;
           }
       }

       // 3. Pianoteq Velocity curve active hit dot when playing
       if (vu > 0.05 && px.x >= 400.0 && px.x <= 582.0 && px.y >= 555.0 && px.y <= 670.0) {
           float2 velPos = float2(lerp(424.0, 566.0, saturate(vu * 0.85 + 0.15)), lerp(658.0, 568.0, saturate(vu * 0.85 + 0.15)));
           float d = length(px - velPos);
           if (d < 5.5) {
               c = lerp(GammaToLinearSpace(half3(0.45, 0.90, 1.0)), c, smoothstep(3.0, 5.5, d));
           }
       }

       return c;
   }

   half4 frag(v2f_img i) : SV_Target {
       float2 p = i.uv;
       float2 px = float2(p.x * 1920.0, (1.0 - p.y) * 1080.0);
       half3 c = tex2D(_MainTex, p).rgb;

       if (_Mode > 4.5 && _Mode < 5.5) {
           c = BlenderViewport(p, c);
       } else if (_Mode > 5.5 && _Mode < 6.5) {
           c = RenderPianoteq(px, c);
       }
       // Mode 1 (Desktop), Mode 3 (MusicPlayer_BgClean + World-Space MusicUI), Mode 4 (Affinity) render crisp 1920x1080 textures directly.
       return half4(c, 1);
   }
   ENDCG
  }
 }
}
