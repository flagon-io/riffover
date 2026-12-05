/*
 * The crowd's and band's shaders: the game's crowd.gdshader, crowd_outline.gdshader, band.gdshader
 * and band_outline.gdshader around the shared rig and light code (crowd-glsl.ts, generated from
 * the game's includes). Instanced: per-person data in aCustom, mesh attributes in aAttr/aDeform.
 */
import { bandRig, concertLight, crowdRig } from "./crowd-glsl";

export const fog = /* glsl */ `
  uniform vec3 fog_color;
  uniform float fog_density;
  uniform bool fog_on;
  float fog_amount(vec3 world) {
    float d = distance(cameraPosition, world);
    return fog_on ? 1.0 - exp(-fog_density * fog_density * d * d) : 0.0;
  }
`;

/* Flat shading from the world-space slope, facing the camera (the game's flat_normal). */
const flat = /* glsl */ `
  vec3 world_flat_normal(vec3 world) {
    vec3 n = normalize(cross(dFdx(world), dFdy(world)));
    return dot(n, world - cameraPosition) > 0.0 ? -n : n;
  }
`;

const attrs = /* glsl */ `
  attribute vec4 aAttr;
  attribute vec2 aDeform;
  attribute vec4 aCustom;
  varying vec3 vWorld;
`;

export const crowdVertex = /* glsl */ `
  ${crowdRig}
  ${attrs}
  varying vec3 vAlbedo;
  varying vec3 vGlow;
  void main() {
    mat4 inst = modelMatrix * instanceMatrix;
    vec3 v = position;
    vec3 n = normal;
    vec3 albedo;
    vec3 glow;
    crowd_rig(v, n, aAttr, aDeform, aCustom, inst[3].xyz, length(inst[0].xyz), albedo, glow);
    vAlbedo = albedo;
    vGlow = glow;
    vec4 w = inst * vec4(v, 1.0);
    vWorld = w.xyz;
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

export const crowdFragment = /* glsl */ `
  ${concertLight}
  ${fog}
  ${flat}
  uniform float back_boost;
  varying vec3 vAlbedo;
  varying vec3 vGlow;
  varying vec3 vWorld;
  void main() {
    vec3 col = vAlbedo * concert_light(world_flat_normal(vWorld), back_boost) + vGlow;
    col = mix(col, fog_color, fog_amount(vWorld) * (1.0 - 0.5 * step(0.01, vGlow.b)));
    gl_FragColor = vec4(col, 1.0);
  }
`;

export const crowdOutlineVertex = /* glsl */ `
  ${crowdRig}
  ${attrs}
  uniform float width;
  void main() {
    mat4 inst = modelMatrix * instanceMatrix;
    vec3 v = position;
    vec3 n = normal;
    vec3 albedo;
    vec3 glow;
    if (crowd_rig(v, n, aAttr, aDeform, aCustom, inst[3].xyz, length(inst[0].xyz), albedo, glow)) {
      v += normalize(n) * width;
    }
    vec4 w = inst * vec4(v, 1.0);
    vWorld = w.xyz;
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

export const outlineFragment = /* glsl */ `
  ${fog}
  varying vec3 vWorld;
  void main() {
    gl_FragColor = vec4(mix(vec3(0.0009, 0.0006, 0.0018), fog_color, fog_amount(vWorld)), 1.0);
  }
`;

export const bandVertex = /* glsl */ `
  ${bandRig}
  ${attrs}
  varying vec3 vAlbedo;
  void main() {
    mat4 inst = modelMatrix * instanceMatrix;
    vec3 v = position;
    vec3 n = normal;
    vec3 albedo;
    band_rig(v, n, aAttr, aDeform, aCustom, albedo);
    vAlbedo = albedo;
    vec4 w = inst * vec4(v, 1.0);
    vWorld = w.xyz;
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

export const bandFragment = /* glsl */ `
  ${concertLight}
  ${fog}
  ${flat}
  uniform float back_boost;
  uniform float spot;
  varying vec3 vAlbedo;
  varying vec3 vWorld;
  void main() {
    vec3 n = world_flat_normal(vWorld);
    vec3 light = concert_light(n, back_boost);
    light += vec3(1.0, 0.85, 0.7) * (0.25 + spot) * cel_band(dot(n, normalize(vec3(0.0, 4.0, 1.5))));
    vec3 col = mix(vAlbedo * light, fog_color, fog_amount(vWorld));
    gl_FragColor = vec4(col, 1.0);
  }
`;

export const bandOutlineVertex = /* glsl */ `
  ${bandRig}
  ${attrs}
  uniform float width;
  void main() {
    mat4 inst = modelMatrix * instanceMatrix;
    vec3 v = position;
    vec3 n = normal;
    vec3 albedo;
    if (band_rig(v, n, aAttr, aDeform, aCustom, albedo)) {
      v += normalize(n) * width;
    }
    vec4 w = inst * vec4(v, 1.0);
    vWorld = w.xyz;
    gl_Position = projectionMatrix * viewMatrix * w;
  }
`;

