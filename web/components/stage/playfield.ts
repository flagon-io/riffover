/*
 * The playfield's gems and frets, as the game draws them (game/src/Stage/StageScene.cs): the same
 * meshes, colors and plastic (gem_surface, generated from the game's include into crowd-glsl.ts),
 * lit by the game's lights with Godot's light model rather than three.js's, so they shade alike.
 * tests/playfield.test.ts reads StageScene.cs and fails while these numbers are out of step.
 */
import * as THREE from "three";
import { gemSurface } from "./crowd-glsl";
import { fog } from "./crowd-shaders";
import { FOG_COLOR, FOG_DENSITY } from "./shaders";

/** Gem parts: CylinderMesh (top radius, bottom radius, height, segments), height above the deck, PlasticInstanced(emission, rim, roughness). */
export const GEM = {
  skirt: { mesh: [0.265, 0.275, 0.05, 36], y: 0.035, plastic: [0, 0.15, 0.4] },
  base: { mesh: [0.215, 0.25, 0.1, 36], y: 0.085, plastic: [0.28, 0.55, 0.2] },
  cap: { mesh: [0.11, 0.15, 0.05, 28], y: 0.155, plastic: [0.35, 0.3, 0.12] },
} as const;

/** Instance colors (linear; above 1 glows). */
export const GEM_COLORS = {
  skirt: [0.012, 0.01, 0.016],
  cap: [0.92, 0.92, 0.95],
  tapCap: [0.03, 0.025, 0.04],
  /** A HOPO's cap: white-hot (above 1, so it glows), so it reads as "no strum needed". */
  hopoCap: [1.25, 1.25, 1.3],
} as const;

/** HOPOs and taps get a wide cap: a HOPO's white-hot, a tap's dark over a glowing base, so a tap reads as a hollow ring of its color. */
export const TAP_CAP_SCALE = 1.55;
export const TAP_BASE_GLOW = 2.4;

/** Open notes: the game's kick-gem bar, (PadW * 4 - 0.2) wide, stretched to five lanes. */
export const OPEN_BAR = { size: [0.56 * 5, 0.07, 0.16], y: 0.05, plastic: [0.35, 0.4, 0.25] } as const;

/** Frets: a matte metal base, a dark inner disc that lights up on a hit, and a ring in the lane's color. */
export const FRET = {
  base: { mesh: [0.27, 0.29, 0.05, 40], y: 0.03, color: "#2a2833", metallic: 0.9, roughness: 0.6 },
  inner: { mesh: [0.2, 0.2, 0.03, 40], y: 0.05, color: "#0b0a10", emission: 0, rim: 0.2 },
  // TorusMesh inner and outer radius.
  ring: { torus: [0.2, 0.28], y: 0.065, emission: 0.25, rim: 0.5 },
} as const;

/** The lights on the playfield (the game's key and fill only light it; the omni lights light everything). */
export const LIGHTS = {
  ambient: { color: "#8a6cff", energy: 0.25 },
  // DirectionalLight3D rotation in degrees (x, y).
  key: { color: "#fff1e0", energy: 1.1, specular: 0.5, rotation: [-58, 12] },
  fill: { color: "#8a6cff", energy: 0.45, specular: 0, rotation: [-20, 180] },
  omni: [
    { position: [-6, 7, -12], color: "#ff2e88", energy: 6, range: 30, attenuation: 1.2, specular: 0.5 },
    { position: [6, 7, -12], color: "#ffb22e", energy: 6, range: 30, attenuation: 1.2, specular: 0.5 },
    { position: [0, 4, 2], color: "#b9a8ff", energy: 1.5, range: 14, attenuation: 1, specular: 0 },
  ],
} as const;

/** Toward a Godot directional light: its -Z axis (Euler YXZ, like Godot's), reversed. */
export function towardLight([x, y]: readonly number[]) {
  const e = new THREE.Euler(THREE.MathUtils.degToRad(x), THREE.MathUtils.degToRad(y), 0, "YXZ");
  return new THREE.Vector3(0, 0, -1).applyEuler(e).negate();
}

/* Godot multiplies a light's energy by pi (its BRDF divides by it); colors are linear. */
const lightColor = (hex: string, energy: number) => new THREE.Color(hex).multiplyScalar(energy * Math.PI);

const vertex = /* glsl */ `
  uniform vec3 tint;
  uniform bool use_instance_color;
  varying vec3 vColor;
  varying vec3 vWorld;
  varying vec3 vNormal;
  void main() {
    #ifdef USE_INSTANCING
      mat4 m = modelMatrix * instanceMatrix;
    #else
      mat4 m = modelMatrix;
    #endif
    vColor = tint;
    #ifdef USE_INSTANCING_COLOR
      if (use_instance_color) vColor = instanceColor;
    #endif
    vec4 w = m * vec4(position, 1.0);
    vWorld = w.xyz;
    vNormal = normalize(transpose(inverse(mat3(m))) * normal);
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

/* Godot's forward renderer's light model: Burley diffuse, GGX specular, its clearcoat lobe, and its omni falloff. */
const fragment = /* glsl */ `
  ${gemSurface}
  ${fog}
  #define GODOT_PI 3.14159265359
  uniform float emission;
  uniform float rim;
  uniform float roughness_v;
  uniform float gloss;
  uniform float coat_roughness;
  uniform vec3 ambient;
  uniform vec3 dir_l[2];
  uniform vec3 dir_color[2];
  uniform float dir_spec[2];
  uniform vec3 omni_pos[3];
  uniform vec3 omni_color[3];
  uniform vec3 omni_params[3]; // range, attenuation, specular
  varying vec3 vColor;
  varying vec3 vWorld;
  varying vec3 vNormal;

  float schlick(float u) { float m = clamp(1.0 - u, 0.0, 1.0); float m2 = m * m; return m2 * m2 * m; }
  float d_ggx(float c, float a) { float x = c * a; float k = a / (1.0 - c * c + x * x); return k * k / GODOT_PI; }
  float v_ggx(float l, float v, float a) { return 0.5 / mix(2.0 * l * v, l + v, a); }

  void godot_light(vec3 L, vec3 color, float spec_amount, vec3 N, vec3 V, vec3 f0, inout vec3 diff, inout vec3 spec) {
    float cNdotL = max(dot(N, L), 0.0);
    vec3 H = normalize(V + L);
    float cNdotV = max(dot(N, V), 1e-4);
    float cNdotH = clamp(dot(N, H), 0.0, 1.0);
    float cLdotH = clamp(dot(L, H), 0.0, 1.0);
    float fd90 = 2.0 * cLdotH * cLdotH * roughness_v - 0.5;
    diff += color * (1.0 + fd90 * schlick(cNdotV)) * (1.0 + fd90 * schlick(cNdotL)) * cNdotL / GODOT_PI;
    if (spec_amount <= 0.0 || cNdotL <= 0.0) return;
    float a = roughness_v * roughness_v;
    float lh5 = schlick(cLdotH);
    float f90 = clamp(dot(f0, vec3(50.0 * 0.33)), 0.0, 1.0);
    vec3 F = f0 * (1.0 - lh5) + vec3(f90) * lh5;
    spec += cNdotL * d_ggx(cNdotH, a) * v_ggx(cNdotL, cNdotV, a) * F * color * spec_amount;
    float Dr = d_ggx(cNdotH, mix(0.001, 0.1, coat_roughness));
    float Gr = 0.25 / max(cLdotH * cLdotH, 1e-4);
    float Fr = mix(0.04, 1.0, lh5);
    spec += gloss * Gr * Fr * Dr * cNdotL * color * spec_amount;
  }

  void main() {
    vec3 N = normalize(vNormal);
    vec3 V = normalize(cameraPosition - vWorld);
    vec3 albedo;
    float specular;
    vec3 emit;
    gem_surface(vColor, emission, rim, gloss, N, V, albedo, specular, emit);
    vec3 f0 = vec3(0.16 * specular * specular);
    vec3 diff = ambient;
    vec3 spec = vec3(0.0);
    for (int i = 0; i < 2; i++) godot_light(dir_l[i], dir_color[i], dir_spec[i], N, V, f0, diff, spec);
    for (int i = 0; i < 3; i++) {
      vec3 d = omni_pos[i] - vWorld;
      float dist = length(d);
      float nd = dist / omni_params[i].x;
      nd *= nd;
      nd *= nd;
      nd = max(1.0 - nd, 0.0);
      float atten = nd * nd * pow(max(dist, 0.0001), -omni_params[i].y);
      godot_light(d / dist, omni_color[i] * atten, omni_params[i].z, N, V, f0, diff, spec);
    }
    vec3 col = emit + diff * albedo + spec;
    gl_FragColor = vec4(mix(col, fog_color, fog_amount(vWorld)), 1.0);
  }
`;

export type PlasticOptions = { emission: number; rim: number; roughness: number; gloss: number; tint?: THREE.Color };

/** The game's gem.gdshader material: PlasticInstanced (gloss 1, per-instance colors) or Plastic (matte, one tint). */
export function plastic({ emission, rim, roughness, gloss, tint }: PlasticOptions) {
  const L = LIGHTS;
  return new THREE.ShaderMaterial({
    vertexShader: vertex,
    fragmentShader: fragment,
    uniforms: {
      tint: { value: tint ?? new THREE.Color(1, 1, 1) },
      use_instance_color: { value: !tint },
      emission: { value: emission },
      rim: { value: rim },
      roughness_v: { value: roughness },
      gloss: { value: gloss },
      coat_roughness: { value: 0.3 },
      ambient: { value: new THREE.Color(L.ambient.color).multiplyScalar(L.ambient.energy) },
      dir_l: { value: [towardLight(L.key.rotation), towardLight(L.fill.rotation)] },
      dir_color: { value: [lightColor(L.key.color, L.key.energy), lightColor(L.fill.color, L.fill.energy)] },
      dir_spec: { value: [L.key.specular, L.fill.specular] },
      omni_pos: { value: L.omni.map((o) => new THREE.Vector3(...o.position)) },
      omni_color: { value: L.omni.map((o) => lightColor(o.color, o.energy)) },
      omni_params: { value: L.omni.map((o) => new THREE.Vector3(o.range, o.attenuation, o.specular)) },
      fog_color: { value: new THREE.Color(FOG_COLOR) },
      fog_density: { value: FOG_DENSITY },
      fog_on: { value: true },
    },
  });
}

/** PlasticInstanced(emission, rim, roughness). */
export const instancedPlastic = ([emission, rim, roughness]: readonly number[]) => plastic({ emission, rim, roughness, gloss: 1 });

/** Plastic(tint, emission, rim): matte. */
export const mattePlastic = (tint: THREE.Color, emission: number, rim: number) => plastic({ emission, rim, roughness: 0.6, gloss: 0, tint });
