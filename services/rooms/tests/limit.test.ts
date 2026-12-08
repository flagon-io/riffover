import { describe, expect, it } from "vitest";
import {
  ClientLimits,
  JOIN_FAILURES,
  LIMIT_WINDOW_MS,
  MAX_PCS,
  ROOM_OPENS,
  Relay,
  WindowLimiter,
  clientKey,
  countsAsFailedJoin,
  errorMessage,
} from "../src/core/index.ts";
import { FakeConnection } from "./fake.ts";

describe("WindowLimiter", () => {
  it("allows `limit` slots per key in any window, then refuses until the oldest leaves it", () => {
    let clock = 0;
    const limiter = new WindowLimiter(3, 1000, () => clock);
    expect(limiter.take("a")).toBe(true);
    clock = 100;
    expect(limiter.take("a")).toBe(true);
    clock = 200;
    expect(limiter.take("a")).toBe(true);
    expect(limiter.take("a")).toBe(false);
    expect(limiter.remaining("a")).toBe(0);
    expect(limiter.take("b")).toBe(true); // keys are separate
    clock = 999;
    expect(limiter.take("a")).toBe(false);
    clock = 1000; // the slot from 0 is out of the window
    expect(limiter.take("a")).toBe(true);
    expect(limiter.take("a")).toBe(false);
    clock = 1200;
    expect(limiter.remaining("a")).toBe(2);
  });

  it("a refused take takes nothing", () => {
    let clock = 0;
    const limiter = new WindowLimiter(1, 1000, () => clock);
    expect(limiter.take("a")).toBe(true);
    for (let i = 0; i < 50; i++) {
      clock += 10;
      expect(limiter.take("a")).toBe(false);
    }
    clock = 1000;
    expect(limiter.take("a")).toBe(true);
  });

  it("refund gives back the newest slot", () => {
    let clock = 0;
    const limiter = new WindowLimiter(2, 1000, () => clock);
    limiter.take("a");
    limiter.take("a");
    expect(limiter.take("a")).toBe(false);
    limiter.refund("a");
    expect(limiter.take("a")).toBe(true);
    limiter.refund("nobody"); // no-op
    expect(limiter.remaining("nobody")).toBe(2);
  });

  it("snapshot and restore keep the slots in the window; clearAt is when the newest leaves", () => {
    let clock = 0;
    const limiter = new WindowLimiter(3, 1000, () => clock);
    expect(limiter.clearAt).toBeNull();
    limiter.take("a");
    clock = 500;
    limiter.take("a");
    limiter.take("b");
    expect(limiter.clearAt).toBe(1500);
    clock = 600;
    const saved = limiter.snapshot();
    expect(saved).toEqual({ a: [0, 500], b: [500] });
    const again = new WindowLimiter(3, 1000, () => clock);
    again.restore(saved);
    expect(again.remaining("a")).toBe(1);
    clock = 1000;
    expect(again.snapshot()).toEqual({ a: [500], b: [500] });
    clock = 1500;
    expect(again.snapshot()).toEqual({});
  });

  it("forgets keys whose slots are all old", () => {
    let clock = 0;
    const limiter = new WindowLimiter(2, 1000, () => clock);
    for (let i = 0; i < 100; i++) limiter.take(`k${i}`);
    clock = 5000;
    limiter.take("new");
    expect(Object.keys(limiter.snapshot())).toEqual(["new"]);
  });
});

describe("ClientLimits", () => {
  it("counts only joins that failed with not-found or full", () => {
    expect(countsAsFailedJoin("not-found")).toBe(true);
    expect(countsAsFailedJoin("full")).toBe(true);
    expect(countsAsFailedJoin(null)).toBe(false);
    expect(countsAsFailedJoin("build")).toBe(false);
    expect(countsAsFailedJoin("slow-down")).toBe(false);

    let clock = 0;
    const limits = new ClientLimits(() => clock);
    for (let i = 0; i < 100; i++) {
      expect(limits.take("ip", "join")).toBe(true);
      limits.settle("ip", "join", null); // got in
    }
    for (let i = 0; i < JOIN_FAILURES; i++) {
      expect(limits.take("ip", "join")).toBe(true);
      limits.settle("ip", "join", i % 2 ? "full" : "not-found");
    }
    expect(limits.take("ip", "join")).toBe(false);
    expect(limits.take("other", "join")).toBe(true);
    clock = LIMIT_WINDOW_MS;
    expect(limits.take("ip", "join")).toBe(true);
  });

  it("caps opens at 20 a window, separately from joins", () => {
    let clock = 0;
    const limits = new ClientLimits(() => clock);
    for (let i = 0; i < ROOM_OPENS; i++) {
      expect(limits.take("ip", "open")).toBe(true);
      limits.settle("ip", "open", null);
    }
    expect(limits.take("ip", "open")).toBe(false);
    expect(limits.take("ip", "join")).toBe(true);
    clock = LIMIT_WINDOW_MS - 1;
    expect(limits.take("ip", "open")).toBe(false);
    clock = LIMIT_WINDOW_MS;
    expect(limits.take("ip", "open")).toBe(true);
  });

  it("joins sent at once can't get past the limit before their answers come", () => {
    const limits = new ClientLimits(() => 0);
    let taken = 0;
    for (let i = 0; i < 50; i++) if (limits.take("ip", "join")) taken++;
    expect(taken).toBe(JOIN_FAILURES);
  });

  it("snapshot/restore round-trips both limits", () => {
    let clock = 0;
    const limits = new ClientLimits(() => clock);
    for (let i = 0; i < JOIN_FAILURES; i++) limits.take("c", "join");
    limits.take("c", "open");
    const again = new ClientLimits(() => clock);
    again.restore(limits.snapshot());
    expect(again.take("c", "join")).toBe(false);
    expect(again.opens.remaining("c")).toBe(ROOM_OPENS - 1);
    expect(again.clearAt).toBe(LIMIT_WINDOW_MS);
  });
});

describe("clientKey", () => {
  it("keeps IPv4, unwraps IPv4-mapped IPv6, and groups IPv6 by /64", () => {
    expect(clientKey("203.0.113.7")).toBe("203.0.113.7");
    expect(clientKey("::ffff:203.0.113.7")).toBe("203.0.113.7");
    expect(clientKey("2001:db8:1:2:3:4:5:6")).toBe("2001:db8:1:2::/64");
    expect(clientKey("2001:DB8:1:2::99")).toBe("2001:db8:1:2::/64");
    expect(clientKey("[2001:db8:0001:2::1]")).toBe("2001:db8:1:2::/64");
    expect(clientKey("fe80::1%eth0")).toBe("fe80:0:0:0::/64");
    expect(clientKey("::1")).toBe("0:0:0:0::/64");
    expect(clientKey("")).toBe("unknown");
    expect(clientKey(null)).toBe("unknown");
  });
});

describe("Relay with limits", () => {
  const hello = (extra: Record<string, unknown> = {}) =>
    JSON.stringify({ type: "hello", name: "P", token: null, build: "0.9.0", room: null, ...extra });

  function setup() {
    let clock = 1_000_000;
    let next = 0;
    const codes = ["K7Q2MX", "H4RD3R", "ABCDEF"];
    const relay = new Relay({ now: () => clock, limits: new ClientLimits(() => clock), newCode: () => codes[next++ % codes.length] });
    const say = async (client: string, extra: Record<string, unknown> = {}) => {
      const conn = new FakeConnection();
      relay.open(conn, client);
      await relay.message(conn, hello(extra));
      return conn;
    };
    return { relay, say, tick: (ms: number) => (clock += ms) };
  }

  it("after 10 failed joins (not-found and full) an address gets slow-down, until the window passes", async () => {
    const { say, tick } = setup();
    const host = await say("host");
    const code = host.last!.code as string;
    for (let i = 1; i < MAX_PCS; i++) expect((await say(`friend${i}`, { room: code })).last).toMatchObject({ type: "room" });
    for (let i = 0; i < 4; i++) expect((await say("attacker", { room: code })).last).toMatchObject({ code: "full" });
    for (let i = 0; i < 6; i++) expect((await say("attacker", { room: "222222" })).last).toMatchObject({ code: "not-found" });
    const refused = await say("attacker", { room: code });
    expect(refused.messages).toEqual([errorMessage("slow-down")]);
    expect(refused.closed).toMatchObject({ reason: "slow-down" });
    expect(errorMessage("slow-down")).toEqual({ type: "error", code: "slow-down", message: "Too many room codes tried. Wait a few minutes." });
    // A real code doesn't help, and nor does a malformed one: everything's refused.
    expect((await say("attacker", { room: "zz" })).last).toMatchObject({ code: "slow-down" });
    // Another address isn't affected.
    expect((await say("someone", { room: "222222" })).last).toMatchObject({ code: "not-found" });
    tick(LIMIT_WINDOW_MS);
    expect((await say("attacker", { room: "222222" })).last).toMatchObject({ code: "not-found" });
  });

  it("successful joins and rejoins don't count", async () => {
    const { say } = setup();
    const host = await say("host");
    const code = host.last!.code as string;
    const guest = await say("guest", { room: code });
    const rejoin = guest.last!.rejoin as string;
    for (let i = 0; i < 30; i++) {
      const again = await say("guest", { room: code, rejoin });
      expect(again.last).toMatchObject({ type: "room", you: 2 });
    }
    for (let i = 0; i < JOIN_FAILURES; i++) expect((await say("guest", { room: "222222" })).last).toMatchObject({ code: "not-found" });
    expect((await say("guest", { room: code })).last).toMatchObject({ code: "slow-down" });
    // Over the limit, a PC still comes back to its own room with its secret (others on a shared address can't
    // keep it out), but a wrong secret is just another join.
    expect((await say("guest", { room: code, rejoin })).last).toMatchObject({ type: "room", you: 2 });
    expect((await say("guest", { room: code, rejoin: "0".repeat(32) })).last).toMatchObject({ code: "slow-down" });
  });

  it("other refusals (build) don't count", async () => {
    let clock = 0;
    const relay = new Relay({ now: () => clock, limits: new ClientLimits(() => clock), acceptBuild: () => false });
    for (let i = 0; i < 30; i++) {
      const conn = new FakeConnection();
      relay.open(conn, "ip");
      await relay.message(conn, hello({ room: "222222" }));
      expect(conn.last).toMatchObject({ code: "build" });
    }
  });

  it("caps room opens at 20 per address in a window", async () => {
    const { relay, say } = setup();
    for (let i = 0; i < ROOM_OPENS; i++) {
      const conn = await say("opener");
      expect(conn.last).toMatchObject({ type: "room" });
      await relay.message(conn, JSON.stringify({ type: "bye" }));
    }
    expect((await say("opener")).last).toMatchObject({ code: "slow-down" });
    expect((await say("opener2")).last).toMatchObject({ type: "room" });
  });

  it("without a client address, nothing is limited", async () => {
    const relay = new Relay({ limits: new ClientLimits() });
    for (let i = 0; i < 30; i++) {
      const conn = new FakeConnection();
      relay.open(conn);
      await relay.message(conn, hello({ room: "222222" }));
      expect(conn.last).toMatchObject({ code: "not-found" });
    }
  });
});
