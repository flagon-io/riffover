// Writes components/stage/crowd-glsl.ts from the game's crowd, band and gem shader includes, so the
// website's crowd and band move exactly like the game's and its gems are the same plastic. Run after changing any of
// game/assets/shaders/{crowd_rig,band_rig,figure_legs,crowd_light,gem_surface}.gdshaderinc:
//   node scripts/crowd-glsl.mjs
// tests/crowd.test.ts fails while the two are out of step.
import { writeFileSync } from "node:fs";
import { crowdGlslSource } from "./crowd-glsl-source.mjs";

writeFileSync(new URL("../components/stage/crowd-glsl.ts", import.meta.url), crowdGlslSource());
console.log("wrote components/stage/crowd-glsl.ts");
