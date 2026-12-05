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

    // Left rail: a multiplier meter that fills in segments. Right rail: a steady cyan glow.
    float railBand = step(half5 + 0.05, ax) * (1.0 - step(half5 + 0.17, ax));
    float seg = step(0.25, fract(z * 1.2));
    float meterFill = step(uStrikeZ - z, 2.0 + 4.0 * fract(uTime * 0.12));
    vec3 meterCol = mix(vec3(0.24, 0.86, 0.52), vec3(1.0, 0.3, 0.37), clamp((uStrikeZ - z) / 6.0, 0.0, 1.0));
    col += step(x, 0.0) * railBand * seg * meterFill * meterCol * 1.8 * step(z, uStrikeZ + 0.3);
    col += step(0.0, x) * railBand * seg * vec3(0.25, 0.85, 1.0) * 0.9 * smoothstep(uFarZ, uStrikeZ, z);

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
