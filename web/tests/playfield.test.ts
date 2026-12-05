import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { FRET, GEM, GEM_COLORS, LIGHTS, OPEN_BAR, TAP_BASE_GLOW, TAP_CAP_SCALE, towardLight } from "@/components/stage/playfield";

/* The game's StageScene, read as text: the website's gems, frets and playfield lights copy its numbers. */
const stage = readFileSync(new URL("../../game/src/Stage/StageScene.cs", import.meta.url), "utf8");
const drums = readFileSync(new URL("../../game/src/Stage/StageScene.Drums.cs", import.meta.url), "utf8");
const num = (s: string) => Number(s.replace(/f$/, ""));
const F = "([-\\d.]+)f?";

function match(src: string, re: string) {
  const m = src.match(new RegExp(re));
  if (!m) throw new Error(`not found in the game: ${re}`);
  return m.slice(1).map(num);
}

describe("the playfield is the game's", () => {
  it("has the game's gem meshes and plastic", () => {
    for (const [field, part] of [
      ["_gemRim", GEM.skirt],
      ["_gemBase", GEM.base],
      ["_gemCap", GEM.cap],
    ] as const) {
      const got = match(
        stage,
        `${field} = Instanced\\(new CylinderMesh \\{ TopRadius = ${F}, BottomRadius = ${F}, Height = ${F}, RadialSegments = (\\d+), Rings = \\d+ \\}, MaxGems,\\s*PlasticInstanced\\(${F}, ${F}, ${F}\\)\\)`,
      );
      expect(got).toEqual([...part.mesh, ...part.plastic]);
    }
    expect(match(stage, `_gemRim\\.SetInstanceTransform\\(gi, new Transform3D\\(basis, new Vector3\\(x, DeckY \\+ ${F}`)).toEqual([GEM.skirt.y]);
    expect(match(stage, `_gemBase\\.SetInstanceTransform\\(bi, new Transform3D\\(basis, new Vector3\\(x, DeckY \\+ ${F}`)).toEqual([GEM.base.y]);
    expect(match(stage, `DeckY \\+ \\(cymbal \\? [\\d.]+f : ${F}\\)`)).toEqual([GEM.cap.y]);
  });

  it("colors gems like the game (skirt, white cap, a tap's dark cap over a glowing body)", () => {
    expect(match(stage, `_gemRim\\.SetInstanceColor\\(gi, new Color\\(${F}, ${F}, ${F}\\)\\)`)).toEqual([...GEM_COLORS.skirt]);
    expect(match(stage, `new Color\\(${F}, ${F}, ${F}\\) : n\\.Hopo`)).toEqual([...GEM_COLORS.tapCap]);
    expect(match(stage, `n\\.Hopo \\? new Color\\(${F}, ${F}, ${F}\\)`)).toEqual([...GEM_COLORS.hopoCap]);
    expect(match(stage, `surge \\? lane \\* 2\\.2f : new Color\\(${F}, ${F}, ${F}\\)`)).toEqual([...GEM_COLORS.cap]);
    expect(match(stage, `\\(n\\.Hopo \\|\\| n\\.Tap\\) && !n\\.Missed \\? ${F}`)).toEqual([TAP_CAP_SCALE]);
    expect(match(stage, `SurgeLinear\\.Lerp\\(lane, 0\\.3f\\) : lane\\) \\* ${F}`)).toEqual([TAP_BASE_GLOW]);
  });

  it("draws open notes as the game's bar", () => {
    const [h, d, e, r, ro] = match(drums, `new BoxMesh \\{ Size = new Vector3\\(width, ${F}, ${F}\\) \\}, 32, PlasticInstanced\\(${F}, ${F}, ${F}\\)\\)`);
    expect([h, d]).toEqual([OPEN_BAR.size[1], OPEN_BAR.size[2]]);
    expect([e, r, ro]).toEqual([...OPEN_BAR.plastic]);
    // The kick bar, stretched to five lanes.
    expect(stage).toContain(`public const float LaneW = ${OPEN_BAR.size[0] / 5}f;`);
    expect(stage).toContain("AddKickGem(ref ki, headZ, fadeIn, open, n.Surge && !n.Missed, LaneW * 5 / (PadW * 4 - 0.2f));");
    expect(match(drums, `new Vector3\\(0, DeckY \\+ ${F}, headZ\\)`)).toEqual([OPEN_BAR.y]);
  });

  it("has the game's frets", () => {
    expect(match(stage, `TopRadius = ${F}, BottomRadius = ${F}, Height = ${F}, RadialSegments = (\\d+), Rings = 1 \\},\\s*MaterialOverride = metal`)).toEqual([...FRET.base.mesh]);
    expect(match(stage, `var metal = new StandardMaterial3D \\{ AlbedoColor = new Color\\("([0-9a-f]+)"\\), Metallic = ${F}, Roughness = ${F}`).slice(1)).toEqual([FRET.base.metallic, FRET.base.roughness]);
    expect(stage).toContain(`AlbedoColor = new Color("${FRET.base.color.slice(1)}")`);
    expect(match(stage, `Plastic\\(new Color\\("0b0a10"\\)\\.SrgbToLinear\\(\\), emission: ${F}, rim: ${F}\\)`)).toEqual([FRET.inner.emission, FRET.inner.rim]);
    expect(stage).toContain(`new Color("${FRET.inner.color.slice(1)}").SrgbToLinear()`);
    expect(match(stage, `TopRadius = ${F}, BottomRadius = ${F}, Height = ${F}, RadialSegments = (\\d+), Rings = 1 \\},\\s*MaterialOverride = innerMat`)).toEqual([...FRET.inner.mesh]);
    expect(match(stage, `new TorusMesh \\{ InnerRadius = ${F}, OuterRadius = ${F}, Rings = 48, RingSegments = 16 \\}`)).toEqual([...FRET.ring.torus]);
    expect(match(stage, `Plastic\\(LaneLinear\\[l\\], emission: ${F}, rim: ${F}\\)`)).toEqual([FRET.ring.emission, FRET.ring.rim]);
  });

  it("lights the playfield with the game's lights", () => {
    const L = LIGHTS;
    expect(stage).toContain(`AmbientLightColor = new Color("${L.ambient.color.slice(1)}")`);
    expect(match(stage, `AmbientLightEnergy = ${F}`)).toEqual([L.ambient.energy]);
    const key = match(stage, `LightColor = new Color\\("fff1e0"\\),\\s*LightEnergy = ${F},[\\s\\S]*?LightSpecular = ${F},`);
    expect(key).toEqual([L.key.energy, L.key.specular]);
    expect(stage).toContain(`LightColor = new Color("${L.key.color.slice(1)}")`);
    expect(match(stage, `key\\.Rotation = new Vector3\\(Mathf\\.DegToRad\\(${F}\\), Mathf\\.DegToRad\\(${F}\\), 0\\)`)).toEqual([...L.key.rotation]);
    expect(
      match(stage, `new DirectionalLight3D \\{ LightColor = new Color\\("${L.fill.color.slice(1)}"\\), LightEnergy = ${F}, LightCullMask = PlayLayer, LightSpecular = ${F} \\}`),
    ).toEqual([L.fill.energy, L.fill.specular]);
    expect(match(stage, `fill\\.Rotation = new Vector3\\(Mathf\\.DegToRad\\(${F}\\), Mathf\\.DegToRad\\(${F}\\), 0\\)`)).toEqual([...L.fill.rotation]);
    for (const o of L.omni) {
      const [x, y, z] = o.position;
      const extra = o.specular === 0 ? ", LightSpecular = 0f" : "";
      const atten = o.attenuation === 1 ? "" : `, OmniAttenuation = ${o.attenuation}f`;
      expect(stage).toContain(
        `new OmniLight3D { Position = new Vector3(${x}, ${y}, ${z}), LightColor = new Color("${o.color.slice(1)}"), LightEnergy = ${o.energy}f${extra}, OmniRange = ${o.range}f${atten}`,
      );
    }
  });

  it("points Godot's directional lights the way Godot does", () => {
    // The key light shines from above, behind the camera (+z) and a little to the right.
    const k = towardLight(LIGHTS.key.rotation);
    expect(k.y).toBeGreaterThan(0.8);
    expect(k.z).toBeGreaterThan(0.4);
    expect(k.x).toBeGreaterThan(0);
    // The fill comes from the far end of the stage.
    expect(towardLight(LIGHTS.fill.rotation).z).toBeLessThan(-0.9);
  });
});
