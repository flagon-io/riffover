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
  float hash2(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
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
  uniform float uSurgeArcs;    // 0..1: how many arcs are alive (thins out as the meter drains)
  uniform float uSurgeWave;    // the activation front's distance up the highway from the strike line (< 0: none)
  uniform float uSurgeWaveK;   // its strength, 1 at activation, fading as it runs
  uniform float uSurgeFlash;   // the strike line's white flash at activation
  uniform float uHitX[5];      // hits while Surge is on: each lane's x and crackle, 0..1
  uniform float uHitK[5];
  varying vec3 vWorld;

  float line(float d, float w) { return 1.0 - smoothstep(0.0, w, abs(d)); }

${surgeFns}

  const vec3 SURGE_DEEP = vec3(0.03, 0.09, 0.42);  // the energy field below the board
  const vec3 SURGE_GLOW = vec3(0.10, 0.55, 1.20);  // cyan glow (5cc8ff, pushed to bloom)
  const vec3 SURGE_CORE = vec3(1.40, 1.80, 2.30);  // the white-hot core of arcs and the front

  // A bolt at distance d (world units): a white-hot core a pixel or two wide and a soft glow.
  vec3 bolt(float d, float aa, float coreW, float glowW) {
    float w = max(coreW, aa);
    float core = exp(-d * d / (w * w)) * min(1.0, coreW / w * 1.5);
    float glow = exp(-abs(d) / glowW);
    return vec3(1.5, 1.9, 2.4) * core + vec3(0.08, 0.42, 1.0) * glow * 0.55;
  }

  // Surge's layers on the board (x across, z along, s scrolled with the notes).
  vec3 surgeLayers(vec3 col, float x, float z, float s, float halfW, float aa) {
    float ax = abs(x);
    float inLanes = step(ax, halfW);
    float t = uSurgeTime;
    float k = uSurge;

    // 1. The board darkens and cools, so the light on and under it reads as depth.
    vec3 c = col * mix(vec3(1.0), vec3(0.3, 0.5, 0.95), k);

    if (uSurgeQuality >= 2) {
      // 2. An energy field 0.9 units under the board, seen through it with real parallax: a circuit
      // grid moving with the notes, its nodes lit, and charge running down its traces.
      vec3 dir = normalize(vWorld - cameraPosition);
      float depth = 0.9;
      vec3 q = vWorld + dir * (depth / max(-dir.y, 0.05));
      float qz = q.z - uTime * uSpeed;
      float cellZ = uLaneW * 1.6;
      vec2 g = vec2(q.x / uLaneW + 0.5, qz / cellZ);
      vec2 f = abs(fract(g) - 0.5);
      vec2 gw = fwidth(g) * 1.2 + 0.008;
      float grid = max(1.0 - smoothstep(0.0, gw.x, 0.5 - f.x), 1.0 - smoothstep(0.0, gw.y, 0.5 - f.y));
      float node = exp(-dot(0.5 - f, 0.5 - f) * 90.0);
      vec2 cell = floor(g);
      // Charge: a pulse runs down every other trace toward the player.
      float laneLine = 1.0 - smoothstep(0.0, gw.x, 0.5 - f.x);
      float colId = floor(q.x / uLaneW + 1.0);
      float run = fract(qz / (cellZ * 5.0) + t * 0.9 + hash2(vec2(colId, 3.0)));
      float charge = exp(-abs(run - 0.5) * 30.0) * laneLine * step(0.5, hash2(vec2(colId, 9.0)));
      float lit = 0.45 + 0.55 * hash2(cell + floor(t * 1.5));
      float farFade = smoothstep(uFarZ, uFarZ + 14.0, q.z) * exp(-max(0.0, depth / max(-dir.y, 0.05) - 1.0) * 0.25);
      vec3 field = SURGE_DEEP * (grid * 0.55 + 0.1) + SURGE_GLOW * (node * lit * 0.3 + charge * 0.7);
      c += field * farFade * inLanes * k * 0.75;
    } else {
      // Lighter: the field's grid on the board itself, no parallax.
      float gx = abs(fract(x / uLaneW + 0.5) - 0.5);
      float gz = abs(fract(s / (uLaneW * 1.6)) - 0.5);
      float grid = max(smoothstep(0.47, 0.5, gx), smoothstep(0.47, 0.5, gz));
      c += SURGE_DEEP * (grid * 0.6 + 0.2) * inLanes * k;
    }

    // 3. Glow along both lane edges, the light the arcs on the rails throw onto the board.
    float edge = exp(-max(0.0, halfW - ax) / 0.1) * inLanes;
    c += SURGE_GLOW * edge * 0.55 * k * (0.75 + 0.25 * sin(z * 1.3 + t * 7.0));

    // 4. Arcs jumping between nodes along the lane dividers: each a jagged bolt pinned at both ends,
    // its shape re-rolled 14 times a second, fading in and out on its own (never a strobe).
    float zc = z + t * 3.0; // they creep toward the player
    float segLen = 2.4;
    float seg = floor(zc / segLen);
    float u = fract(zc / segLen);
    float shape = floor(t * 14.0);
    for (int i = 1; i <= 4; i++) {
      float x0 = (float(i) - 2.5) * uLaneW;
      if (abs(x - x0) > 0.3) continue;
      float id = float(i) * 17.0 + seg * 3.1;
      float phase = t * 1.1 + hash2(vec2(id, 1.0)) * 7.0;
      float life = fract(phase);
      float alive = step(hash2(vec2(id, floor(phase))), 0.6 * uSurgeArcs) * sin(3.14159 * life);
      if (alive <= 0.0) continue;
      float sd = id + shape * 7.3;
      float off = jag(zc * 2.6, sd) * 0.07 + jag(zc * 8.0, sd + 5.0) * 0.025;
      if (uSurgeQuality >= 2) off += jag(zc * 21.0, sd + 9.0) * 0.009;
      off *= sin(3.14159 * u); // pinned at its two nodes
      vec3 b = bolt(x - x0 - off, aa, 0.007, 0.05) * alive;
      b += SURGE_GLOW * exp(-length(vec2(x - x0, u * segLen)) / 0.06) * alive; // its nodes
      c += b * k * smoothstep(uFarZ + 2.0, uFarZ + 10.0, z);
    }

    // 5. Hits while Surge is on crackle: short bolts out from the fret, for a moment.
    for (int i = 0; i < 5; i++) {
      if (uHitK[i] < 0.02) continue;
      vec2 p = vec2(x - uHitX[i], (z - uStrikeZ) * 1.2);
      float r = length(p);
      float reach = 0.3 + 0.55 * uHitK[i];
      if (r > reach + 0.1 || r < 0.22) continue;
      float a = atan(p.y, p.x) / 6.28318 * 7.0;
      float bId = floor(a);
      float sd = bId + float(i) * 13.0 + floor(t * 20.0) * 3.7;
      float da = (fract(a) - 0.5 - (hash2(vec2(sd, 2.0)) - 0.5) * 0.5) * 6.28318 / 7.0 * r;
      da += jag(r * 16.0, sd) * 0.03;
      float span = smoothstep(0.22, 0.3, r) * (1.0 - smoothstep(reach - 0.15, reach + 0.05, r));
      c += bolt(da, aa, 0.006, 0.03) * span * uHitK[i] * 0.9;
    }

    // 6. The activation front: a jagged wall of charge racing up the highway, lighting what it passes.
    if (uSurgeWave >= 0.0) {
      float zf = uStrikeZ - uSurgeWave + jag(x * 6.0, floor(t * 24.0)) * 0.18;
      float dz = z - zf;
      float front = exp(-dz * dz / 0.2);
      float trail = step(0.0, dz) * exp(-dz * 0.22) * step(z, uStrikeZ + 0.5);
      c += (SURGE_CORE * front * 1.1 + SURGE_GLOW * trail * 0.7) * uSurgeWaveK * inLanes;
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
 * Surge's electricity standing up off the highway's edges. Additive, so it only adds light, drawn on a
 * quad that stands on each lane edge leaning outward, over the rail, never over the lanes.
 * uMode 0, the curtain: a glow rising off the edge, lightning crawling along it toward the strike line
 * (each bolt a jagged line with a white core, its shape re-rolled 12 times a second, a fainter branch
 * flicking up off it), and the activation front racing up it.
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
  uniform float uSide;    // which edge (+1 right, -1 left), so the two don't crackle in step
  uniform float uSurge;   // 0..1, as on the board
  uniform int uQuality;   // 1 lighter (phones), 2 full
  uniform float uSurgeTime;
  uniform float uArcs;    // 0..1: how many bolts are alive
  uniform float uWave;    // the activation front's distance from the curtain's near end (< 0: none)
  uniform float uWaveK;
  varying vec3 vLocal;

${surgeFns}

  const vec3 GLOW = vec3(0.10, 0.55, 1.20);
  const vec3 CORE = vec3(1.40, 1.80, 2.30);
  const vec3 DEEP = vec3(0.10, 0.18, 0.95);

  vec3 bolt(float d, float aa, float coreW, float glowW) {
    float w = max(coreW, aa);
    float core = exp(-d * d / (w * w)) * min(1.0, coreW / w * 1.5);
    return CORE * core + GLOW * exp(-abs(d) / glowW) * 0.6;
  }

  // The spill: y is how far out from the edge (0..uSize.y), x along the highway as the curtain.
  vec3 spill(float t) {
    float outD = vLocal.y + uSize.y * 0.5;
    float d = vLocal.x + uSize.x * 0.5;
    float fall = exp(-outD / (uSize.y * 0.3));
    float along = smoothstep(-1.0, 1.0, d) * (1.0 - smoothstep(uSize.x * 0.35, uSize.x * 0.8, d));
    float flow = 0.8 + 0.2 * sin(d * 1.3 + t * 7.0);
    vec3 c = mix(GLOW, DEEP, 0.4) * fall * along * flow * 0.22;
    if (uWave >= 0.0) c += GLOW * exp(-(d - uWave) * (d - uWave) / 0.6) * fall * uWaveK * 0.9;
    return c;
  }

  vec3 curtain(float t) {
    vec3 c = vec3(0.0);
    // d along the highway from the curtain's near end, y up from the deck.
    float d = vLocal.x + uSize.x * 0.5;
    float y = vLocal.y + uSize.y * 0.5;
    float aa = fwidth(y);
    float ends = smoothstep(-0.6, 0.4, d) * (1.0 - smoothstep(uSize.x * 0.35, uSize.x * 0.8, d));

    // The glow rising off the edge, flowing toward the player.
    float flow = 0.75 + 0.25 * sin(d * 1.2 + t * 6.0 + uSide);
    c += GLOW * (exp(-y / 0.06) * 0.45 + exp(-y / 0.3) * 0.14) * flow;

    // Lightning crawling toward the strike line: a few bolts, each a run of a few units.
    int n = uQuality >= 2 ? 4 : 2;
    float shape = floor(t * 12.0);
    for (int i = 0; i < 4; i++) {
      if (i >= n) break;
      float fi = float(i);
      float seed = fi * 7.31 + uSide * 3.7;
      float run = 4.0 + 3.0 * hash2(vec2(seed, 4.0));
      float speed = 0.22 + 0.12 * hash2(vec2(seed, 5.0));
      float cyc = t * speed + hash2(vec2(seed, 6.0));
      float head = (1.0 - fract(cyc)) * (uSize.x + run) - run * 0.5; // from the far end to the strike line
      float u = (d - head) / run;                                     // 0 at its head, 1 at its tail
      if (u < 0.0 || u > 1.0) continue;
      float alive = step(hash2(vec2(seed, floor(cyc))), 0.35 + 0.65 * uArcs);
      float taper = sin(3.14159 * u) * alive;
      float sd = seed + shape * 5.1;
      float yc = 0.12 + 0.2 * (0.5 + 0.5 * jag(d * 1.4, sd)) + jag(d * 5.5, sd + 1.0) * 0.06;
      if (uQuality >= 2) yc += jag(d * 16.0, sd + 2.0) * 0.018;
      c += bolt(y - yc, aa, 0.012, 0.06) * taper;

      // A branch: a fainter bolt flicking up off the main one, where it forks.
      float fork = smoothstep(0.35, 0.75, jag(d * 0.9, sd + 3.0));
      float yb = yc + fork * (0.16 + 0.12 * jag(d * 3.0, sd + 4.0)) + jag(d * 9.0, sd + 5.0) * 0.03;
      c += bolt(y - yb, aa, 0.008, 0.04) * taper * fork * 0.7;
    }

    // The activation front: a wall of light racing up both edges.
    if (uWave >= 0.0) {
      float dz = d - uWave;
      float front = exp(-dz * dz / 0.15) * exp(-y / 0.35);
      float trail = step(dz, 0.0) * exp(dz * 0.4) * exp(-y / 0.12);
      c += (CORE * front * 1.4 + GLOW * trail * 0.6) * uWaveK;
    }

    return c * ends;
  }

  void main() {
    vec3 c = (uMode == 1 ? spill(uSurgeTime) : curtain(uSurgeTime)) * uSurge;
    gl_FragColor = vec4(c, 1.0);
  }
`;
