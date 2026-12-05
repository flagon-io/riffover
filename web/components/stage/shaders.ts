/** Shared GLSL for the stage. Fog is applied by hand to match the scene's FogExp2. */

export const FOG_COLOR = "#0c0814";
export const FOG_DENSITY = 0.028;

const fogFn = /* glsl */ `
  uniform vec3 uFogColor;
  uniform float uFogDensity;
  vec3 applyFog(vec3 c, float dist) {
    float f = 1.0 - exp(-uFogDensity * uFogDensity * dist * dist);
    return mix(c, uFogColor, clamp(f, 0.0, 1.0));
  }
`;

/* ---------- Highway board ---------- */

export const boardVertex = /* glsl */ `
  varying vec3 vWorld;
  void main() {
    vec4 w = modelMatrix * vec4(position, 1.0);
    vWorld = w.xyz;
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

export const boardFragment = /* glsl */ `
  ${fogFn}
  uniform float uTime;
  uniform float uSpeed;
  uniform float uBeatLen;
  uniform float uLaneW;
  uniform float uStrikeZ;
  uniform float uFarZ;
  uniform float uEnergy;
  varying vec3 vWorld;

  float line(float d, float w) { return 1.0 - smoothstep(0.0, w, abs(d)); }

  void main() {
    float x = vWorld.x;
    float z = vWorld.z;
    float half5 = uLaneW * 2.5;
    float ax = abs(x);

    // Base: near-black with a faint warm sheen toward the strike line.
    float toStrike = clamp((z - uFarZ) / (uStrikeZ - uFarZ), 0.0, 1.0);
    vec3 col = mix(vec3(0.018, 0.016, 0.026), vec3(0.05, 0.042, 0.06), toStrike);

    // Subtle grain along the board.
    col += 0.012 * sin(z * 9.0 + sin(x * 40.0) * 0.6);

    // Lane separators.
    float sep = 0.0;
    for (int i = 1; i <= 4; i++) {
      sep += line(x - (float(i) - 2.5) * uLaneW, 0.012);
    }
    col += sep * 0.06;

    // Beat lines scrolling toward the player; every 4th is a bar line.
    float s = z - uStrikeZ + uTime * uSpeed;
    float beatD = mod(s, uBeatLen);
    float beatLine = line(min(beatD, uBeatLen - beatD), 0.02);
    float barD = mod(s, uBeatLen * 4.0);
    float barLine = line(min(barD, uBeatLen * 4.0 - barD), 0.04);
    col += (beatLine * 0.09 + barLine * 0.16) * step(ax, half5);

    // Strike line.
    col += vec3(1.0) * line(z - uStrikeZ, 0.03) * 0.6 * step(ax, half5);

    // Rails: metal edge with a hot inner line.
    float rail = smoothstep(half5, half5 + 0.02, ax);
    col = mix(col, vec3(0.07, 0.07, 0.08), rail);
    float inner = line(ax - half5, 0.025);
    vec3 railCol = mix(vec3(1.0, 0.75, 0.35), vec3(0.3, 0.85, 1.0), step(0.0, x));
    col += railCol * inner * (1.3 + uEnergy * 1.5);

    // The meters on the rails are the Rails component (railFragment).

    // Fade the far end into the stage.
    float alpha = smoothstep(uFarZ, uFarZ + 7.0, z);
    vec3 fogged = applyFog(col, distance(cameraPosition, vWorld));
    gl_FragColor = vec4(fogged, alpha);
  }
`;

/* ---------- Crowd (instanced, rim-lit silhouettes; same as game/assets/shaders/crowd.gdshader) ---------- */

/*
 * Per instance (aCustom): x = beat phase / 2π, y = jump (hoppers > 0.6), z = sway amount, w = tint.
 * Per vertex (aPart): r = raised-fist punch weight, g = head nod, b = phone screen.
 */
export const crowdVertex = /* glsl */ `
  attribute vec3 aPart;
  attribute vec4 aCustom;
  uniform float uBounce;
  uniform float uEnergy;
  uniform float uTime;
  varying vec3 vNormalW;
  varying vec3 vView;
  varying float vDist;
  varying float vHeight;
  varying float vScreen;
  varying float vTint;
  varying float vFlicker;
  void main() {
    float phase = aCustom.x * 6.2831853;
    vHeight = position.y;
    vScreen = aPart.b;
    vTint = aCustom.w;
    vFlicker = 0.85 + 0.15 * sin(uTime * 2.0 + phase * 3.0);

    vec3 pos = position;
    vec3 n = normal;
    // Fists punch up on the beat; heads nod toward the stage.
    pos.y += aPart.r * uBounce * (0.07 + uEnergy * 0.07) * (0.6 + aCustom.y * 0.8);
    pos += aPart.g * vec3(0.0, -0.022, -0.03) * uBounce;
    // Arms-up fans sway side to side.
    float sway = aCustom.z * sin(uTime * 2.2 + phase) * 0.12;
    mat2 r = mat2(cos(sway), sin(sway), -sin(sway), cos(sway));
    pos.xy = r * pos.xy;
    n.xy = r * n.xy;
    // Hoppers jump on the beat; everyone else bobs.
    pos.y += aCustom.y > 0.6 ? uBounce * 0.22 * (0.6 + uEnergy) : uBounce * 0.05;

    vec4 p = vec4(pos, 1.0);
    #ifdef USE_INSTANCING
      p = instanceMatrix * p;
      n = mat3(instanceMatrix) * n;
    #endif
    vec4 w = modelMatrix * p;
    vNormalW = normalize(mat3(modelMatrix) * n);
    vView = normalize(cameraPosition - w.xyz);
    vDist = distance(cameraPosition, w.xyz);
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

export const crowdFragment = /* glsl */ `
  ${fogFn}
  uniform vec3 uRimA;
  uniform vec3 uRimB;
  uniform float uMix;
  uniform float uEnergy;
  varying vec3 vNormalW;
  varying vec3 vView;
  varying float vDist;
  varying float vHeight;
  varying float vScreen;
  varying float vTint;
  varying float vFlicker;
  void main() {
    vec3 n = normalize(vNormalW);
    float rim = pow(1.0 - max(dot(n, vView), 0.0), 2.6);
    float back = max(dot(n, normalize(vec3(0.0, 0.5, -1.0))), 0.0);
    vec3 rimCol = mix(uRimA, uRimB, uMix);
    float nearDark = smoothstep(5.0, 14.0, vDist);
    // Mostly black, with a little variety in clothing so the crowd isn't one flat shape.
    vec3 col = mix(vec3(0.010, 0.009, 0.014), vec3(0.026, 0.021, 0.03), vTint * vTint);
    col += rimCol * rim * (0.32 + uEnergy * 0.3) * smoothstep(0.6, 1.7, vHeight) * (0.35 + 0.65 * nearDark);
    col += rimCol * back * 0.06 * nearDark;
    // The rig overhead catches the tops of heads, shoulders and raised arms.
    col += rimCol * pow(max(n.y, 0.0), 4.0) * smoothstep(1.05, 1.5, vHeight) * (0.05 + uEnergy * 0.05) * nearDark;
    // Keep silhouettes dark: fog only partially, so they read against the haze.
    float f = 1.0 - exp(-uFogDensity * uFogDensity * vDist * vDist);
    col = mix(col, uFogColor, f * 0.55);
    // Phone screens glow through the haze.
    col = mix(col, vec3(0.5, 0.68, 1.0) * 1.8 * vFlicker, step(0.5, vScreen) * (1.0 - f * 0.4));
    gl_FragColor = vec4(col, 1.0);
  }
`;

/* ---------- Volumetric light cone ---------- */

export const coneVertex = /* glsl */ `
  uniform float uLength;
  varying float vAlong;
  varying float vFacing;
  void main() {
    vAlong = clamp(-position.y / uLength, 0.0, 1.0);
    vec3 nView = normalize(normalMatrix * normal);
    vec4 mv = modelViewMatrix * vec4(position, 1.0);
    vFacing = abs(dot(nView, normalize(-mv.xyz)));
    gl_Position = projectionMatrix * mv;
  }
`;

export const coneFragment = /* glsl */ `
  uniform vec3 uColor;
  uniform float uIntensity;
  varying float vAlong;
  varying float vFacing;
  void main() {
    float a = pow(1.0 - vAlong, 1.6) * pow(vFacing, 1.8);
    a *= smoothstep(0.0, 0.06, vAlong);
    gl_FragColor = vec4(uColor * a * uIntensity, a);
  }
`;

/* ---------- LED wall ---------- */

export const ledVertex = /* glsl */ `
  varying vec2 vUv;
  void main() {
    vUv = uv;
    gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
  }
`;

export const ledFragment = /* glsl */ `
  uniform float uTime;
  uniform float uBeat;
  uniform float uEnergy;
  uniform vec2 uGrid;
  uniform float uSeed;
  varying vec2 vUv;

  float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7)) + uSeed) * 43758.5453); }

  void main() {
    vec2 g = vUv * uGrid;
    vec2 cell = floor(g);
    vec2 f = fract(g) - 0.5;
    float dotMask = 1.0 - smoothstep(0.28, 0.42, length(f));
    vec2 c = (cell + 0.5) / uGrid;

    // Equalizer columns.
    float col = floor(c.x * 28.0);
    float h = 0.25 + 0.55 * abs(sin(uTime * (1.3 + hash(vec2(col, 1.0)) * 2.4) + col));
    h += uEnergy * 0.25;
    float eq = step(c.y, h) * step(0.06, fract(c.x * 28.0));

    // A ring pulse from the center on every beat.
    float d = distance(c * vec2(2.4, 1.0), vec2(1.2, 0.5));
    float ring = 1.0 - smoothstep(0.0, 0.05, abs(d - (1.0 - uBeat) * 0.15 - uBeat * 1.4));
    ring *= (1.0 - uBeat);

    vec3 magenta = vec3(1.0, 0.18, 0.53);
    vec3 amber = vec3(1.0, 0.7, 0.18);
    vec3 violet = vec3(0.45, 0.25, 1.0);
    vec3 grad = mix(violet, magenta, c.y);
    grad = mix(grad, amber, step(0.85, c.y) * 0.8);

    vec3 lit = grad * eq * 0.28 + amber * ring * 1.1;
    lit += hash(cell + floor(uTime * 6.0)) > 0.985 ? vec3(0.6) : vec3(0.0);
    vec3 base = vec3(0.02, 0.015, 0.03);
    gl_FragColor = vec4((base + lit) * dotMask, 1.0);
  }
`;

/* ---------- Hit flame ---------- */

export const flameVertex = ledVertex;

export const flameFragment = /* glsl */ `
  uniform vec3 uColor;
  uniform float uFlash;
  uniform float uTime;
  varying vec2 vUv;
  float hash(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
  float noise(vec2 p) {
    vec2 i = floor(p); vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
  }
  void main() {
    float y = vUv.y;
    float n = noise(vec2(vUv.x * 5.0, y * 4.0 - uTime * 6.0));
    float width = 0.42 - y * 0.3 + (n - 0.5) * 0.2;
    float body = 1.0 - smoothstep(width * 0.4, width, abs(vUv.x - 0.5));
    float fade = pow(1.0 - y, 1.4) * smoothstep(0.0, 0.05, y);
    float a = body * fade * uFlash * (0.6 + n * 0.7);
    // Even out the lanes: yellow and green read far brighter than red at the same value, and
    // the yellow flame sits right over the middle of the highway.
    float luma = dot(uColor, vec3(0.2126, 0.7152, 0.0722));
    float balance = clamp(0.5 / max(luma, 0.01), 0.55, 1.15);
    vec3 col = mix(uColor, vec3(1.0), body * (1.0 - y) * 0.3);
    gl_FragColor = vec4(col * a * 1.7 * balance, a);
  }
`;

/* ---------- Sparks / dust points ---------- */

export const pointsVertex = /* glsl */ `
  attribute float aSize;
  attribute vec3 aColor;
  attribute float aAlpha;
  uniform float uPixelRatio;
  varying vec3 vColor;
  varying float vAlpha;
  void main() {
    vColor = aColor;
    vAlpha = aAlpha;
    vec4 mv = modelViewMatrix * vec4(position, 1.0);
    gl_PointSize = aSize * uPixelRatio * (220.0 / -mv.z);
    gl_Position = projectionMatrix * mv;
  }
`;

export const pointsFragment = /* glsl */ `
  varying vec3 vColor;
  varying float vAlpha;
  void main() {
    float d = length(gl_PointCoord - 0.5);
    float a = (1.0 - smoothstep(0.1, 0.5, d)) * vAlpha;
    gl_FragColor = vec4(vColor * a, a);
  }
`;

/* ---------- Rail meters (same as game/assets/shaders/rail.gdshader and rail_cap.gdshader) ---------- */

/*
 * A meter built into the highway's raised edge: a box along z whose top face carries the segments in
 * Riffover's cut (top-left and bottom-right corners cut off), lit from the strike line up. Everything
 * (fill, the flash of a stretch just earned, the hot glow) comes from uniforms: one draw per rail.
 */
export const railVertex = /* glsl */ `
  varying vec3 vLocal;
  varying vec3 vNrm;
  varying vec3 vWorld;
  varying vec2 vUv;
  void main() {
    vLocal = position;
    vNrm = normal;
    vUv = uv;
    vec4 w = modelMatrix * vec4(position, 1.0);
    vWorld = w.xyz;
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

const cutFns = /* glsl */ `
  const float SQ2 = 1.41421356;
  // Signed distance inside a w x h rect (x right, y up) with its top-left and bottom-right corners cut by c.
  float cutRect(vec2 p, vec2 wh, float c) {
    float d = min(min(p.x, wh.x - p.x), min(p.y, wh.y - p.y));
    d = min(d, (p.x + (wh.y - p.y) - c) / SQ2);
    d = min(d, ((wh.x - p.x) + p.y - c) / SQ2);
    return d;
  }
  float coverage(float d) {
    float aa = max(fwidth(d), 1e-4);
    return clamp(d / aa + 0.5, 0.0, 1.0);
  }
`;

export const railFragment = /* glsl */ `
  ${fogFn}
  ${cutFns}
  uniform vec3 uSize;
  uniform float uInner;
  uniform float uSegStart;
  uniform float uSegments;
  uniform float uFill;
  uniform vec3 uLit;
  uniform float uPulse;
  uniform float uZone;
  uniform vec3 uZoneColor;
  uniform float uMark;
  uniform vec3 uMarkColor;
  uniform float uFlashLo;
  uniform float uFlashHi;
  uniform float uFlash;
  uniform float uHot;
  uniform vec3 uHotColor;
  uniform float uTime;
  varying vec3 vLocal;
  varying vec3 vNrm;
  varying vec3 vWorld;

  const vec3 METAL = vec3(0.04, 0.036, 0.05);
  const vec3 SOCKET = vec3(0.055, 0.05, 0.068);

  void main() {
    float len = uSize.z - uSegStart;
    float v = (uSize.z * 0.5 - vLocal.z - uSegStart) / len;
    float onRail = step(0.0, v);
    v = clamp(v, 0.0, 1.0);
    float nseg = uSegments;
    float segLen = len / nseg;
    float s = v * nseg;
    float idx = min(floor(s), nseg - 1.0);
    float lit = clamp(uFill * nseg - idx, 0.0, 1.0);
    float pos = (idx + 0.5) / nseg;
    float earned = uFlash * step(uFlashLo * nseg - 0.001, idx) * step(idx, uFlashHi * nseg - 0.001);

    float wave = 0.5 + 0.5 * sin(v * 18.0 + uTime * 7.0);
    vec3 body = METAL + uHotColor * uHot * (0.22 + 0.2 * wave);

    vec3 segCol = uLit * (0.82 + 0.36 * pos) * uPulse;
    vec3 socket = mix(SOCKET, uZoneColor, step(pos, uZone));
    vec3 cell = mix(socket, segCol, lit);
    cell += (uLit * 0.9 + vec3(0.35)) * earned * max(lit, 0.35);
    cell += uHotColor * uHot * 0.18 * (1.0 - lit);

    vec3 col = body;
    if (vNrm.y > 0.5) {
      float inset = 0.026;
      float gap = min(0.07, segLen * 0.22);
      vec2 wh = vec2(uSize.x - inset * 2.0, segLen - gap);
      vec2 p = vec2(vLocal.x + uSize.x * 0.5 - inset, (s - idx) * segLen - gap * 0.5);
      float c = min(wh.x * 0.32, 0.045);
      float inside = coverage(cutRect(p, wh, c)) * onRail;
      col = mix(body, cell, inside);
      if (uMark >= 0.0) {
        float dm = abs(v - uMark) * len;
        col = mix(col, uMarkColor, 1.0 - smoothstep(gap * 0.18, gap * 0.42, dm));
      }
    } else if (vNrm.x * uInner > 0.5) {
      float edge = smoothstep(uSize.y * 0.1, uSize.y * 0.45, vLocal.y);
      col = body + (segCol * lit * 0.55 + (uLit * 0.6 + vec3(0.3)) * earned * 0.5) * edge * onRail;
    }

    gl_FragColor = vec4(applyFog(col, distance(cameraPosition, vWorld)), 1.0);
  }
`;

/* The cap: a small upright tile in the cut with its chip, showing the meter's icon (0: the crowd, 1: Surge's bolt). */
export const railCapFragment = /* glsl */ `
  ${fogFn}
  ${cutFns}
  uniform vec2 uSize;
  uniform vec3 uLit;
  uniform float uIcon;
  uniform vec3 uIconColor;
  uniform float uLive;
  varying vec2 vUv;
  varying vec3 vWorld;

  float sdCircle(vec2 p, vec2 c, float r) { return length(p - c) - r; }

  float sdCrowd(vec2 p) {
    float d = sdCircle(p, vec2(0.0, 0.2), 0.2);
    d = min(d, max(sdCircle(p, vec2(0.0, -0.42), 0.4), -p.y - 0.62));
    float side = min(sdCircle(p, vec2(-0.52, 0.28), 0.15), sdCircle(p, vec2(0.52, 0.28), 0.15));
    side = min(side, max(min(sdCircle(p, vec2(-0.55, -0.22), 0.3), sdCircle(p, vec2(0.55, -0.22), 0.3)), -p.y - 0.42));
    float halo = sdCircle(p, vec2(0.0, 0.2), 0.27);
    halo = min(halo, max(sdCircle(p, vec2(0.0, -0.42), 0.47), -p.y - 0.62));
    return min(d, max(side, -halo));
  }

  float sdBolt(vec2 p) {
    vec2 v[6] = vec2[6](vec2(0.2, 0.82), vec2(-0.42, -0.06), vec2(-0.03, -0.06), vec2(-0.2, -0.82), vec2(0.42, 0.1), vec2(0.03, 0.1));
    float d = dot(p - v[0], p - v[0]);
    float s = 1.0;
    for (int i = 0, j = 5; i < 6; j = i, i++) {
      vec2 e = v[j] - v[i];
      vec2 w = p - v[i];
      vec2 b = w - e * clamp(dot(w, e) / dot(e, e), 0.0, 1.0);
      d = min(d, dot(b, b));
      bvec3 c = bvec3(p.y >= v[i].y, p.y < v[j].y, e.x * w.y > e.y * w.x);
      if (all(c) || all(not(c))) s *= -1.0;
    }
    return s * sqrt(d);
  }

  void main() {
    vec2 wh = uSize;
    vec2 p = vUv * wh;
    float c = min(wh.x, wh.y) * 0.24;
    float d = cutRect(p, wh, c);
    float inside = coverage(d);
    float k = min(c - 0.012 * SQ2, c * 0.55);
    float chip = coverage(k - ((wh.x - p.x) + p.y)) * step(p.x, wh.x) * step(0.0, p.y);
    float border = 1.0 - coverage(d - 0.008);
    vec3 col = vec3(0.012, 0.01, 0.018);
    col = mix(col, mix(vec3(0.16), uLit * 0.8, uLive), border);
    vec2 q = (p / wh * 2.0 - 1.0) * vec2(wh.x / wh.y, 1.0) * 1.45;
    float sd = uIcon < 0.5 ? sdCrowd(q) : sdBolt(q);
    col = mix(col, uIconColor, coverage(-sd));
    col = mix(col, uLit * (0.6 + 0.6 * uLive), chip * uLive);
    float a = max(inside, chip * uLive);
    if (a < 0.01) discard;
    gl_FragColor = vec4(applyFog(col, distance(cameraPosition, vWorld)), a);
  }
`;
