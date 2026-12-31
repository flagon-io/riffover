import { describe, expect, it } from "vitest";
import worker, { type Env } from "../src/index.ts";
import { parsePing } from "../src/ping.ts";

const good = { event: "played", build: 46, os: "windows", first: ["day", "week"] };

function setup(allowed = true) {
  const written: AnalyticsEngineDataPoint[] = [];
  const env = {
    COUNTS: { writeDataPoint: (p: AnalyticsEngineDataPoint) => void written.push(p) },
    LIMIT: { limit: async () => ({ success: allowed }) },
  } as unknown as Env;
  const post = (body: string) =>
    worker.fetch(
      new Request("https://counts.riffover.com/", {
        method: "POST",
        body,
        headers: { "Content-Length": String(body.length), "CF-Connecting-IP": "203.0.113.7" },
      }),
      env,
    );
  return { written, env, post };
}

describe("a ping", () => {
  it("is counted, with nothing about who sent it", async () => {
    const { written, post } = setup();
    expect((await post(JSON.stringify(good))).status).toBe(204);
    expect(written).toEqual([{ indexes: ["played"], blobs: ["played", "windows", "46"], doubles: [1, 1, 0] }]);
  });

  it.each([
    ["an extra field", { ...good, player: "sam" }],
    ["a missing field", { event: "played", build: 46, os: "windows" }],
    ["another event", { ...good, event: "quit" }],
    ["another OS", { ...good, os: "beos" }],
    ["a build that isn't a number", { ...good, build: "46" }],
    ["a negative build", { ...good, build: -1 }],
    ["no day", { ...good, first: ["week"] }],
    ["the same thing twice", { ...good, first: ["day", "day"] }],
    ["another period", { ...good, first: ["day", "year"] }],
    ["a list", [good]],
    ["null", null],
  ])("with %s is refused and not counted", async (_, body) => {
    const { written, post } = setup();
    expect((await post(JSON.stringify(body))).status).toBe(400);
    expect(written).toEqual([]);
  });

  it("that isn't JSON is refused", () => expect(parsePing("{")).toBeNull());

  it("that's too big is refused before it's read", async () => {
    const { written, post } = setup();
    expect((await post("x".repeat(5000))).status).toBe(413);
    expect(written).toEqual([]);
  });

  it("over the limit isn't counted", async () => {
    const { written, post } = setup(false);
    expect((await post(JSON.stringify(good))).status).toBe(429);
    expect(written).toEqual([]);
  });
});

it("answers only POST /", async () => {
  const { env } = setup();
  expect((await worker.fetch(new Request("https://counts.riffover.com/"), env)).status).toBe(405);
  expect((await worker.fetch(new Request("https://counts.riffover.com/x", { method: "POST" }), env)).status).toBe(404);
});
