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

const surgeFns = /* glsl */ `
  float hash2(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
  }

  // Smooth noise, 0..1. Its cells repeat every 289, so an hour on the clock is as smooth as the first second.
  float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    vec2 a = mod(i, 289.0);
    vec2 b = mod(i + 1.0, 289.0);
    return mix(mix(hash2(a), hash2(vec2(b.x, a.y)), f.x), mix(hash2(vec2(a.x, b.y)), hash2(b), f.x), f.y);
  }

  // Jagged noise in -1..1: straight runs between random kinks, like a lightning bolt.
  float jag(float x, float seed) {
    float i = floor(x);
    return mix(hash2(vec2(i, seed)), hash2(vec2(i + 1.0, seed)), fract(x)) * 2.0 - 1.0;
  }
`;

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
  // Surge's layers, all drawn here and only while uSurge > 0 (the game's board.gdshader, surge_layers;
  // see Scene.tsx's Surge for what each is).
  uniform float uSurge;        // 0..1 while Surge is on: the board goes electric
  uniform int uSurgeQuality;   // 1: lighter (phones), 2: full
  uniform float uSurgeTime;    // the stage clock, seconds
  uniform float uSurgeArcs;    // 0..1: how much power is left (thins out as the meter drains)
  uniform float uSurgeWave;    // the activation front's distance up the highway from the strike line (< 0: none)
  uniform float uSurgeWaveK;   // its strength, 1 at activation, fading as it runs
  uniform float uStrikeL;      // a strike on the left or right rail, 1 as it lands, burning out
  uniform float uStrikeR;
  uniform float uSurgeFlash;   // the strike line's white flash at activation
  uniform float uHitX[5];      // hits while Surge is on: each lane's x and its charge, 1 at the hit, fading
  uniform float uHitK[5];
  varying vec3 vWorld;

  float line(float d, float w) { return 1.0 - smoothstep(0.0, w, abs(d)); }

${surgeFns}

  const vec3 SURGE_DEEP = vec3(0.03, 0.09, 0.42);  // the plasma below the board
  const vec3 SURGE_GLOW = vec3(0.10, 0.55, 1.20);  // cyan glow (5cc8ff, pushed to bloom)
  const vec3 SURGE_CORE = vec3(1.40, 1.80, 2.30);  // the white-hot core of the beams and the front

  // Surge's layers on the board, in the highway's space (x across, z along, s scrolled with the notes).
  vec3 surgeLayers(vec3 col, float x, float z, float s, float halfW, float aa) {
    float ax = abs(x);
    float inLanes = step(ax, halfW);
    float t = uSurgeTime;
    float k = uSurge;
    float up = uStrikeZ - z; // how far up the highway from the strike line

    // 1. The board darkens and cools, so the light on and under it reads as depth.
    vec3 c = col * mix(vec3(1.0), vec3(0.3, 0.5, 0.95), k);

    float edgeD = max(0.0, halfW - ax);
    // 2. Plasma under the glass, rushing at the player: 0.7 units down, seen with real parallax
    // (LOW: on the board itself, one layer).
    vec3 q = vec3(x, 0.0, z);
    if (uSurgeQuality >= 2) {
      vec3 dir = normalize(vWorld - cameraPosition);
      q = vWorld + dir * (0.7 / max(-dir.y, 0.12));
    }
    vec2 p = vec2(q.x / uLaneW, q.z);
    float warp = vnoise(vec2(p.x * 1.1, p.y * 0.3 - t * 2.4));
    float n = vnoise(vec2(p.x * 1.7 + warp * 2.2, p.y * 0.24 - t * 3.4));
    if (uSurgeQuality >= 2) {
      n = n * 0.62 + vnoise(vec2(p.x * 5.0 + warp * 3.0, p.y * 0.5 - t * 8.0)) * 0.38;
    }
    float heat = smoothstep(0.38, 0.86, n);
    float depthFade = smoothstep(uFarZ + 1.0, uFarZ + 12.0, z);
    vec3 field = SURGE_DEEP * (0.12 + 1.1 * n * n) + SURGE_GLOW * heat * heat * 0.13;
    c += field * depthFade * inLanes * k * (0.55 + 0.45 * uSurgeArcs);

    // 3. The lane dividers carry current: a steady line of light, and comets running down it.
    float laneAt = x / uLaneW + 2.5;
    float divider = floor(laneAt + 0.5);
    if (divider > 0.5 && divider < 4.5) {
      float dx = abs(laneAt - divider) * uLaneW;
      float w = max(0.011, aa);
      float core = exp(-dx * dx / (w * w)) * min(1.0, 0.011 / w * 1.6);
      float gap = 11.0;
      float run = fract(z / gap - t * 1.7 + hash2(vec2(divider, 3.0)));
      float comet = exp(-(1.0 - run) * gap / 1.5) * smoothstep(1.0, 0.985, run) * uSurgeArcs;
      c += (SURGE_GLOW * core * 0.5 + (SURGE_CORE * core * 1.3 + SURGE_GLOW * exp(-dx / 0.055) * 0.8) * comet) * k * depthFade;
    }

    // 4. Both lane edges burn: a white-hot beam and its glow over the lanes beside it, brighter
    // where the power runs through, and flaring with a strike on that rail.
    float flow = 0.55 + 0.75 * vnoise(vec2(z * 0.8 - t * 9.0, x > 0.0 ? 4.0 : 11.0));
    float strike = x > 0.0 ? uStrikeR : uStrikeL;
    c += SURGE_CORE * exp(-edgeD / 0.02) * (0.45 + strike * 0.6) * inLanes * k;
    c += SURGE_GLOW * (exp(-edgeD / 0.09) * 0.42 * flow + exp(-edgeD / 0.35) * (0.04 + strike * 0.13)) * inLanes * k;

    // 5. A hit fires its charge: a ring bursts from the fret and a bolt of light shoots back up
    // the lane, under the notes.
    for (int i = 0; i < 5; i++) {
      if (uHitK[i] < 0.02) {
        continue;
      }
      float age = -log(uHitK[i]) / 9.0; // uHitK decays as exp(-9 t)
      float dx = x - uHitX[i];
      float r = length(vec2(dx, up));
      float ring = (r - 0.2 - age * 5.0) / (0.05 + age * 0.25);
      c += (SURGE_CORE * 0.2 + SURGE_GLOW * 0.6) * exp(-ring * ring) * uHitK[i] * inLanes;
      float shot = up - age * 34.0;
      float inLane = 1.0 - smoothstep(uLaneW * 0.3, uLaneW * 0.5, abs(dx));
      float beam = step(0.0, up) * (shot < 0.0 ? exp(shot * 0.35) : exp(-shot * shot * 6.0));
      c += (SURGE_GLOW * inLane * 0.22 + SURGE_CORE * exp(-dx * dx / 0.003) * 0.35) * beam * sqrt(uHitK[i]) * inLanes;
    }

    // 6. The activation front: a wall of charge racing up the highway, lighting what it passes.
    if (uSurgeWave >= 0.0) {
      float dz = uSurgeWave - up + (vnoise(vec2(x * 5.0, t * 22.0)) - 0.5) * 0.9;
      float front = exp(-dz * dz / (dz > 0.0 ? 0.5 : 0.06));
      float trail = step(0.0, dz) * exp(-dz * 0.2) * step(-0.5, up) * (0.5 + 0.8 * n);
      c += (SURGE_CORE * front * 0.8 + SURGE_GLOW * trail * 0.28) * uSurgeWaveK * inLanes;
    }

    // 7. The strike line flashes white as Surge goes on.
    // Squared by hand: pow() of a negative base is undefined, and NaN on phone GPUs (a flashing strike line).
    float sz = (z - uStrikeZ) / 0.09;
    c += vec3(1.2, 1.4, 1.6) * exp(-sz * sz) * uSurgeFlash * inLanes;
    return c;
  }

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

    // Surge on: electricity on, around and under the lanes (see surgeLayers).
    if (uSurge > 0.001 || uSurgeFlash > 0.001) {
      col = surgeLayers(col, x, z, s, half5, fwidth(x));
    }

    // Fade the far end into the stage.
    float alpha = smoothstep(uFarZ, uFarZ + 7.0, z);
    vec3 fogged = applyFog(col, distance(cameraPosition, vWorld));
    gl_FragColor = vec4(fogged, alpha);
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
  uniform float uPointScale; // pixels per unit of size at depth 1 (see pointScale in Scene.tsx)
  varying vec3 vColor;
  varying float vAlpha;
  void main() {
    vColor = aColor;
    vAlpha = aAlpha;
    vec4 mv = modelViewMatrix * vec4(position, 1.0);
    gl_PointSize = aSize * uPointScale / -mv.z;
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

/* ---------- Surge curtains and spill (same as game/assets/shaders/surge_curtain.gdshader) ---------- */

/*
 * Surge's power standing up off the highway's edges. Additive, so it only adds light, drawn on a quad
 * that stands on each lane edge leaning outward, over the rail, never over the lanes.
 * uMode 0, the curtain: the rail burns as a white-hot beam with blue fire blown back off it; on the beat
 * a forked bolt leaps along it, holds its shape and burns out; the activation front races up it.
 * uMode 1, the spill: a flat quad on the floor outside the edge, the soft light Surge throws there.
 */
export const surgeCurtainVertex = /* glsl */ `
  varying vec3 vLocal;
  void main() {
    vLocal = position;
    gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
  }
`;

export const surgeCurtainFragment = /* glsl */ `
  uniform int uMode;
  uniform vec2 uSize;     // curtain: length along the highway, height (world units)
  uniform float uSide;    // which edge (+1 right, -1 left), so the two don't burn in step
  uniform float uSurge;   // 0..1, as on the board
  uniform int uQuality;   // 1 lighter (phones), 2 full
  uniform float uSurgeTime;
  uniform float uArcs;    // 0..1: how much power is left
  uniform float uWave;    // the activation front's distance from the curtain's near end (< 0: none)
  uniform float uWaveK;
  uniform float uStrikeK;    // a strike on this rail, 1 as it lands, burning out
  uniform float uStrikeSeed; // its shape
  varying vec3 vLocal;

${surgeFns}

  const vec3 GLOW = vec3(0.10, 0.55, 1.20);
  const vec3 CORE = vec3(1.40, 1.80, 2.30);
  const vec3 DEEP = vec3(0.05, 0.14, 0.85);

  // The spill: y is how far out from the edge (0..uSize.y), x along the highway as the curtain.
  vec3 spill(float t) {
    float outD = vLocal.y + uSize.y * 0.5;
    float d = vLocal.x + uSize.x * 0.5;
    float fall = exp(-outD / (uSize.y * 0.3));
    float along = smoothstep(-1.0, 1.0, d) * (1.0 - smoothstep(uSize.x * 0.35, uSize.x * 0.8, d));
    float flow = 0.45 + 0.8 * vnoise(vec2(d * 0.6 + t * 5.0, uSide * 9.0));
    vec3 c = mix(GLOW, DEEP, 0.4) * fall * along * (flow * 0.26 + uStrikeK * 0.55);
    if (uWave >= 0.0) {
      c += GLOW * exp(-(d - uWave) * (d - uWave) / 0.6) * fall * uWaveK * 0.9;
    }
    return c;
  }

  // The main bolt's height above the rail at d: it leaps off the rail, arches and lands again.
  float boltPath(float d, float start, float len, float seed) {
    float u = clamp((d - start) / len, 0.0, 1.0);
    float env = sin(3.14159 * u);
    float y = 0.5 * sqrt(max(env, 0.0));
    y += (jag(d * 0.8, seed) * 0.26 + jag(d * 2.1, seed + 1.0) * 0.13 + jag(d * 5.7, seed + 2.0) * 0.06) * min(1.0, env * 2.5);
    if (uQuality >= 2) {
      y += jag(d * 14.0, seed + 3.0) * 0.022;
    }
    return 0.03 + max(y, 0.0);
  }

  // Light from a line that is f above or below here and climbs at this slope: measured across the line
  // as it's seen (px and pd: world units a pixel, up and along), so steep stretches are as thick as flat ones.
  vec3 boltLight(float f, float slope, float px, float pd, float coreW, float glowW) {
    float across = abs(f) * px / length(vec2(px, slope * pd));
    float glow = max(across, abs(f) * 0.75); // well above a steep stretch, that runs short
    float w = max(coreW, px * 0.8);
    float core = exp(-across * across / (w * w)) * min(1.0, coreW / w * 1.4);
    return CORE * core * 1.5 + GLOW * exp(-glow / glowW) * 0.55 + DEEP * exp(-glow / (glowW * 3.5)) * 0.35;
  }

  vec3 curtain(float t) {
    // d along the highway from the curtain's near end, y up from the deck.
    float d = vLocal.x + uSize.x * 0.5;
    float y = vLocal.y + uSize.y * 0.5;
    float px = length(vec2(dFdx(y), dFdy(y)));
    float pd = length(vec2(dFdx(d), dFdy(d)));
    float ends = smoothstep(0.7, 2.6, d) * (1.0 - smoothstep(uSize.x * 0.35, uSize.x * 0.8, d));
    float top = 1.0 - smoothstep(uSize.y * 0.75, uSize.y, y);

    // The beam the rail itself becomes.
    vec3 c = CORE * exp(-y / 0.02) * 0.4 + GLOW * exp(-y / 0.08) * 0.35;

    float front = 0.0;
    if (uWave >= 0.0) {
      float dz = d - uWave;
      front = (exp(-dz * dz / 0.5) + step(dz, 0.0) * exp(dz * 0.35) * 0.55) * uWaveK;
    }

    // Blue fire off the rail, blown back toward the player: taller with more meter left, and leaping
    // up as the activation front goes by.
    float h = 0.34 + 0.22 * uArcs + front * 0.75 + uStrikeK * 0.12;
    float warp = vnoise(vec2(d * 0.9 + t * 4.5, y * 2.2 - t * 1.6 + uSide * 7.0));
    float n = vnoise(vec2(d * 1.7 + t * 9.0 + warp * 1.8, y * 3.2 - t * 3.0 + uSide * 13.0));
    if (uQuality >= 2) {
      n = n * 0.64 + vnoise(vec2(d * 4.6 + t * 19.0 + warp * 3.0, y * 7.5 - t * 6.5)) * 0.36;
    }
    float fire = clamp(n * 1.25 + 0.22 - y / h, 0.0, 1.0);
    c += DEEP * fire * 0.75 + GLOW * fire * fire * 0.6 + CORE * fire * fire * fire * fire * 0.22;
    c += (CORE * exp(-y / 0.2) * 0.4 + GLOW * exp(-y / 0.5) * 0.4) * front * front;

    // A strike: one forked bolt leaping along the rail on the beat. It holds its shape and burns out,
    // so it reads as a hit of power; it never crawls.
    if (uStrikeK > 0.01) {
      float start = 1.6 + hash2(vec2(uStrikeSeed, 1.0)) * 1.6;
      float len = 7.0 + hash2(vec2(uStrikeSeed, 2.0)) * 4.0;
      float yc = boltPath(d, start, len, uStrikeSeed);
      float slope = (boltPath(d + 0.05, start, len, uStrikeSeed) - boltPath(d - 0.05, start, len, uStrikeSeed)) * 10.0;
      float on = smoothstep(start, start + 0.15, d) * (1.0 - smoothstep(start + len - 0.3, start + len, d));
      float thick = 0.4 + 0.6 * uStrikeK;
      vec3 b = boltLight(y - yc, slope, px, pd, 0.02 * thick, 0.075) * on;
      // The air between the bolt and the rail lights up.
      b += GLOW * on * step(y, yc) * 0.10;

      if (uQuality >= 2) {
        for (int i = 0; i < 4; i++) {
          float sd = uStrikeSeed + float(i) * 5.3 + 20.0;
          float from = start + len * (0.12 + 0.2 * float(i) + 0.1 * hash2(vec2(sd, 1.0)));
          float run = 0.7 + 1.1 * hash2(vec2(sd, 2.0));
          float u = (d - from) / run;
          if (u > 0.0 && u < 1.0) {
            float rise = 0.25 + 0.45 * hash2(vec2(sd, 3.0));
            float yb = boltPath(from, start, len, uStrikeSeed) + rise * u
              + (jag(d * 3.1, sd) * 0.11 + jag(d * 8.0, sd + 1.0) * 0.045) * min(1.0, u * 4.0);
            b += boltLight(y - yb, rise / run, px, pd, 0.011 * thick, 0.035) * (1.0 - u) * 0.8;
          }
        }
      }
      c += b * uStrikeK * 1.25;
    }

    return c * ends * top;
  }

  void main() {
    vec3 c = (uMode == 1 ? spill(uSurgeTime) : curtain(uSurgeTime)) * uSurge;
    gl_FragColor = vec4(c, 1.0);
  }
`;
