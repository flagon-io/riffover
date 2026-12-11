import { describe, expect, it, vi } from "vitest";
import {
  AWAY_MS,
  CODE_ALPHABET,
  HOST_AWAY_MS,
  MAX_MESSAGE_BYTES,
  MAX_PCS,
  Relay,
  type RelayOptions,
  type RoomMeta,
  type Verify,
  apiVerify,
  authFromApi,
  guestName,
  newCode,
  normalizeCode,
} from "../src/core/index.ts";
import { FakeConnection } from "./fake.ts";

const hello = (extra: Record<string, unknown> = {}) =>
  JSON.stringify({ type: "hello", name: "Chase", token: null, build: "0.9.0", room: null, ...extra });

function setup(options: RelayOptions = {}) {
  let clock = 1_000_000;
  const relay = new Relay({ now: () => clock, ...options });
  const connect = () => {
    const conn = new FakeConnection();
    relay.open(conn);
    return conn;
  };
  /** Opens a room; returns the host's connection and the room code. */
  const host = async (name = "Host") => {
    const conn = connect();
    await relay.message(conn, hello({ name }));
    return { conn, code: conn.last!.code as string };
  };
  const join = async (code: string, name = "Guest", extra: Record<string, unknown> = {}) => {
    const conn = connect();
    await relay.message(conn, hello({ name, room: code, ...extra }));
    return conn;
  };
  const tick = (ms: number) => {
    clock += ms;
  };
  return { relay, connect, host, join, tick, now: () => clock };
}

describe("room codes", () => {
  it("are six characters from the alphabet", () => {
    for (let i = 0; i < 200; i++) {
      const code = newCode();
      expect(code).toHaveLength(6);
      for (const c of code) expect(CODE_ALPHABET).toContain(c);
    }
    expect(newCode(() => 0)).toBe("222222");
    expect(newCode(() => 0.9999)).toBe("ZZZZZZ");
  });

  it("normalize as typed: any case, dash or spaces", () => {
    expect(normalizeCode("k7q-2mx")).toBe("K7Q2MX");
    expect(normalizeCode(" K7Q 2MX ")).toBe("K7Q2MX");
    expect(normalizeCode("K7Q2M")).toBeNull();
    expect(normalizeCode("K7Q2M0")).toBeNull(); // 0 isn't in the alphabet
    expect(normalizeCode("I7Q2MX")).toBeNull();
  });
});

describe("guest names", () => {
  it("are trimmed to 24 characters, and an empty one becomes Player N", () => {
    expect(guestName("  Chase  ", 1)).toBe("Chase");
    expect(guestName("x".repeat(30), 1)).toBe("x".repeat(24));
    expect(guestName("", 3)).toBe("Player 3");
    expect(guestName("   ", 2)).toBe("Player 2");
    expect(guestName(null, 4)).toBe("Player 4");
    expect(Array.from(guestName("🎸".repeat(30), 1))).toHaveLength(24); // cut by character, not code unit
  });
});

describe("hello", () => {
  it("with room null opens a room; the opener is PC 1 and the host", async () => {
    const { relay, host } = setup({ newCode: () => "K7Q2MX" });
    const { conn, code } = await host("Chase");
    expect(code).toBe("K7Q2MX");
    expect(conn.messages).toEqual([
      {
        type: "room",
        code: "K7Q2MX",
        you: 1,
        host: 1,
        pcs: [{ id: 1, name: "Chase", signedIn: false }],
        rejoin: expect.stringMatching(/^[0-9a-f]{32}$/),
      },
    ]);
    expect(relay.roomCount).toBe(1);
  });

  it("with a code joins; everyone gets the room with their own `you`", async () => {
    const { host, join } = setup();
    const a = await host("A");
    a.conn.clear();
    const b = await join(a.code, "B");
    const pcs = [
      { id: 1, name: "A", signedIn: false },
      { id: 2, name: "B", signedIn: false },
    ];
    expect(a.conn.messages).toEqual([{ type: "room", code: a.code, you: 1, host: 1, pcs, rejoin: expect.any(String) }]);
    expect(b.messages).toEqual([{ type: "room", code: a.code, you: 2, host: 1, pcs, rejoin: expect.any(String) }]);
    // Each PC gets its own secret, the same one each time.
    expect(b.last!.rejoin).not.toBe(a.conn.last!.rejoin);
    a.conn.clear();
    await join(a.code, "C");
    expect(a.conn.last!.rejoin).toBe(a.conn.messages[0].rejoin);
  });

  it("accepts the code as shown (lower case, with the dash)", async () => {
    const { host, join } = setup({ newCode: () => "K7Q2MX" });
    await host();
    const b = await join("k7q-2mx");
    expect(b.last).toMatchObject({ type: "room", code: "K7Q2MX", you: 2 });
  });

  it("to a room that doesn't exist is not-found", async () => {
    const { join } = setup();
    for (const code of ["ABCDEF", "nope", ""]) {
      const conn = await join(code);
      expect(conn.messages).toEqual([{ type: "error", code: "not-found", message: expect.any(String) }]);
      expect(conn.closed).not.toBeNull();
    }
  });

  it("to a room with eight PCs is full", async () => {
    const { host, join } = setup();
    const a = await host();
    for (let i = 1; i < MAX_PCS; i++) await join(a.code);
    const ninth = await join(a.code);
    expect(ninth.last).toMatchObject({ type: "error", code: "full" });
    expect(ninth.closed).not.toBeNull();
    expect(a.conn.last!.pcs).toHaveLength(MAX_PCS);
  });

  it("gives ids 1, 2, … and never reuses one", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    await relay.message(b, JSON.stringify({ type: "bye" }));
    const c = await join(a.code);
    expect(c.last).toMatchObject({ you: 3 });
    expect((c.last!.pcs as { id: number }[]).map((p) => p.id)).toEqual([1, 3]);
  });

  it("names an empty-named guest Player N, by PC id", async () => {
    const { host, join } = setup();
    const a = await host("");
    expect(a.conn.last!.pcs).toEqual([{ id: 1, name: "Player 1", signedIn: false }]);
    const b = await join(a.code, "   ");
    expect((b.last!.pcs as { name: string }[])[1].name).toBe("Player 2");
  });

  it("with a token the API knows uses the account's name and is signed in", async () => {
    const verify = vi.fn<Verify>(async (token) => (token === "good" ? { name: "Chase Account" } : null));
    const { host, join } = setup({ verify });
    const a = await host();
    const b = await join(a.code, "typed name", { token: "good" });
    expect(verify).toHaveBeenCalledWith("good");
    expect((b.last!.pcs as unknown[])[1]).toEqual({ id: 2, name: "Chase Account", signedIn: true });
  });

  it("with a token the API refuses is a guest, not an error", async () => {
    const { host, join } = setup({ verify: async () => null });
    const a = await host();
    const b = await join(a.code, "Guesty", { token: "bad" });
    expect((b.last!.pcs as unknown[])[1]).toEqual({ id: 2, name: "Guesty", signedIn: false });
  });

  it("with a verifier that throws is a guest", async () => {
    const { host } = setup({ verify: async () => Promise.reject(new Error("down")) });
    const a = await host("X");
    expect(a.conn.last).toMatchObject({ type: "room", pcs: [{ name: "X", signedIn: false }] });
  });

  it("from a build the relay doesn't accept is a build error", async () => {
    const { connect, relay } = setup({ acceptBuild: (b) => b !== "0.0.1" });
    const conn = connect();
    await relay.message(conn, hello({ build: "0.0.1" }));
    expect(conn.last).toMatchObject({ type: "error", code: "build" });
    expect(conn.closed).not.toBeNull();
    const ok = connect();
    await relay.message(ok, hello({ build: "anything" }));
    expect(ok.last).toMatchObject({ type: "room" });
  });

  it("re-checks the room after the token check: it may have filled meanwhile", async () => {
    let release!: () => void;
    const gate = new Promise<void>((r) => (release = r));
    const { host, join, relay, connect } = setup({
      verify: async () => {
        await gate;
        return { name: "Slow" };
      },
    });
    const a = await host();
    for (let i = 2; i < MAX_PCS; i++) await join(a.code);
    const slow = connect();
    const pending = relay.message(slow, hello({ room: a.code, token: "t" }));
    await join(a.code); // the last place
    release();
    await pending;
    expect(slow.last).toMatchObject({ type: "error", code: "full" });
  });

  it("handles messages that arrive while the token is checked, in order, once in", async () => {
    let release!: () => void;
    const gate = new Promise<void>((r) => (release = r));
    const { host, relay, connect } = setup({
      verify: async () => {
        await gate;
        return { name: "Slow" };
      },
    });
    const a = await host();
    a.conn.clear();
    const b = connect();
    const pending = relay.message(b, hello({ room: a.code, token: "t" }));
    await relay.message(b, JSON.stringify({ type: "seat", seats: [1] }));
    await relay.message(b, JSON.stringify({ type: "seat", seats: [2] }));
    expect(a.conn.of("seat")).toEqual([]);
    release();
    await pending;
    expect(a.conn.of("seat")).toEqual([
      { type: "seat", seats: [1], from: 2 },
      { type: "seat", seats: [2], from: 2 },
    ]);
  });

  it("from a PC that closed while its token was checked does nothing", async () => {
    let release!: () => void;
    const gate = new Promise<void>((r) => (release = r));
    const { host, relay, connect } = setup({
      verify: async () => {
        await gate;
        return null;
      },
    });
    const a = await host();
    a.conn.clear();
    const b = connect();
    const pending = relay.message(b, hello({ room: a.code, token: "t" }));
    relay.close(b);
    release();
    await pending;
    expect(a.conn.sent).toEqual([]);
    expect(b.sent).toEqual([]);
  });
});

describe("opening a room needs an account (requireAccountToOpen)", () => {
  const verify: Verify = async (token) => (token === "good" ? { name: "Account" } : null);

  it("a guest (no token) opening a room gets sign-in, without asking the API", async () => {
    const spy = vi.fn(verify);
    const { relay, connect } = setup({ verify: spy, requireAccountToOpen: true });
    const conn = connect();
    await relay.message(conn, hello({ token: null }));
    expect(conn.messages).toEqual([
      { type: "error", code: "sign-in", message: "Opening a room needs a signed-in Riffover account." },
    ]);
    expect(conn.closed).toEqual({ code: 1000, reason: "sign-in" });
    expect(spy).not.toHaveBeenCalled();
    expect(relay.roomCount).toBe(0);
  });

  it("a token the API refuses can't open a room either", async () => {
    const { relay, connect } = setup({ verify, requireAccountToOpen: true });
    const conn = connect();
    await relay.message(conn, hello({ token: "bad" }));
    expect(conn.last).toMatchObject({ type: "error", code: "sign-in" });
    expect(relay.roomCount).toBe(0);
  });

  it("a signed-in PC opens a room; guests still join it", async () => {
    const { relay, connect, join } = setup({ verify, requireAccountToOpen: true });
    const a = connect();
    await relay.message(a, hello({ token: "good" }));
    expect(a.last).toMatchObject({ type: "room", you: 1, host: 1, pcs: [{ id: 1, name: "Account", signedIn: true }] });
    const b = await join(a.last!.code as string, "Guest", { token: null });
    expect(b.last).toMatchObject({ type: "room", you: 2, pcs: [{}, { id: 2, name: "Guest", signedIn: false }] });
    const c = await join(a.last!.code as string, "Refused", { token: "bad" });
    expect(c.last).toMatchObject({ type: "room", you: 3 });
  });

  it("is off by default: anyone may open a room (local development)", async () => {
    const { relay, connect } = setup({ verify });
    const conn = connect();
    await relay.message(conn, hello({ token: null }));
    expect(conn.last).toMatchObject({ type: "room", you: 1 });
  });

  it("authFromApi turns it on only when an API is configured", () => {
    expect(authFromApi("https://api.example.test").requireAccountToOpen).toBe(true);
    expect(authFromApi(undefined).requireAccountToOpen).toBe(false);
    expect(authFromApi("  ").requireAccountToOpen).toBe(false);
  });
});

describe("bad messages", () => {
  const cases: [string, string | ArrayBuffer][] = [
    ["not JSON", "{nope"],
    ["JSON but not an object", "[1,2]"],
    ["no type", JSON.stringify({ name: "x" })],
    ["a type that isn't a string", JSON.stringify({ type: 5 })],
    ["a first message that isn't hello", JSON.stringify({ type: "ping", t: 1 })],
    ["a hello with a wrong field type", JSON.stringify({ type: "hello", room: 5 })],
    ["a hello with a rejoin that isn't a string", JSON.stringify({ type: "hello", room: null, rejoin: 5 })],
    ["binary", new ArrayBuffer(4)],
    ["too big", JSON.stringify({ type: "hello", name: "x".repeat(MAX_MESSAGE_BYTES) })],
  ];
  for (const [what, data] of cases) {
    it(`${what} is bad-message`, async () => {
      const { relay, connect } = setup();
      const conn = connect();
      await relay.message(conn, data);
      expect(conn.messages).toEqual([{ type: "error", code: "bad-message", message: expect.any(String) }]);
      expect(conn.closed).toEqual({ code: 1000, reason: "bad-message" });
    });
  }

  it("hello twice is bad-message, and the PC leaves the room", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    a.conn.clear();
    await relay.message(b, hello({ room: a.code }));
    expect(b.last).toMatchObject({ type: "error", code: "bad-message" });
    expect(a.conn.last).toMatchObject({ type: "room", pcs: [{ id: 1 }] });
  });

  it("a message of exactly 64 kB is fine; one byte more isn't", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    const base = JSON.stringify({ type: "seat", pad: "" });
    const exact = JSON.stringify({ type: "seat", pad: "é".repeat((MAX_MESSAGE_BYTES - base.length) / 2) });
    expect(new TextEncoder().encode(exact).length).toBe(MAX_MESSAGE_BYTES);
    await relay.message(b, exact);
    expect(b.closed).toBeNull();
    expect(a.conn.last).toMatchObject({ type: "seat", from: 2 });
    await relay.message(b, exact.replace('"pad"', '"pad2"').slice(0, -2) + 'x"}');
    expect(b.last).toMatchObject({ type: "error", code: "bad-message" });
  });
});

describe("ping", () => {
  it("answers pong with the PC's t and the relay's clock, and isn't forwarded", async () => {
    const { relay, host, join, now } = setup();
    const a = await host();
    const b = await join(a.code);
    a.conn.clear();
    await relay.message(b, JSON.stringify({ type: "ping", t: 12345.5 }));
    expect(b.last).toEqual({ type: "pong", t: 12345.5, relay: now() });
    expect(a.conn.sent).toEqual([]);
  });

  it("uses Date.now by default", async () => {
    const relay = new Relay();
    const conn = new FakeConnection();
    relay.open(conn);
    await relay.message(conn, hello());
    const before = Date.now();
    await relay.message(conn, JSON.stringify({ type: "ping", t: 1 }));
    const relayTime = conn.last!.relay as number;
    expect(relayTime).toBeGreaterThanOrEqual(before);
    expect(relayTime).toBeLessThanOrEqual(Date.now());
  });
});

describe("forwarding", () => {
  async function room3() {
    const s = setup();
    const a = await s.host("A");
    const b = await s.join(a.code, "B");
    const c = await s.join(a.code, "C");
    for (const conn of [a.conn, b, c]) conn.clear();
    return { ...s, a: a.conn, b, c, code: a.code };
  }

  it("sends to everyone else with from set to the sender", async () => {
    const { relay, a, b, c } = await room3();
    const snap = { type: "snap", seat: 0, seq: 4, notes: 900, first: 10, marks: "HH.M" };
    await relay.message(b, JSON.stringify(snap));
    expect(a.messages).toEqual([{ ...snap, from: 2 }]);
    expect(c.messages).toEqual([{ ...snap, from: 2 }]);
    expect(b.sent).toEqual([]);
  });

  it("overwrites any from the PC sent", async () => {
    const { relay, a, b } = await room3();
    await relay.message(b, JSON.stringify({ type: "pause", at: 12.5, from: 99 }));
    expect(a.last).toEqual({ type: "pause", at: 12.5, from: 2 });
  });

  it("sends only to `to` when the message has one", async () => {
    const { relay, a, b, c } = await room3();
    await relay.message(a, JSON.stringify({ type: "chart", key: "k", to: 3, part: 1, of: 2, data: "AA==" }));
    expect(c.messages).toEqual([{ type: "chart", key: "k", to: 3, part: 1, of: 2, data: "AA==", from: 1 }]);
    expect(b.sent).toEqual([]);
  });

  it("drops a message to a PC that isn't in the room, or to the sender", async () => {
    const { relay, a, b, c } = await room3();
    await relay.message(b, JSON.stringify({ type: "have", key: "k", answer: "have", to: 9 }));
    await relay.message(b, JSON.stringify({ type: "have", key: "k", answer: "have", to: 2 }));
    expect([...a.sent, ...b.sent, ...c.sent]).toEqual([]);
  });

  it("forwards types it doesn't know (the relay holds no game logic)", async () => {
    const { relay, a, b } = await room3();
    await relay.message(b, JSON.stringify({ type: "chart-request", key: "k" }));
    await relay.message(b, JSON.stringify({ type: "something-new", x: 1 }));
    expect(a.messages).toEqual([
      { type: "chart-request", key: "k", from: 2 },
      { type: "something-new", x: 1, from: 2 },
    ]);
  });

  for (const type of ["song", "start", "chart", "resume", "setlist"]) {
    it(`forwards ${type} from the host and drops it from anyone else`, async () => {
      const { relay, a, b, c } = await room3();
      await relay.message(b, JSON.stringify({ type, key: "k" }));
      expect(a.sent).toEqual([]);
      expect(c.sent).toEqual([]);
      expect(b.closed).toBeNull(); // dropped, not an error
      await relay.message(a, JSON.stringify({ type, key: "k" }));
      expect(b.messages).toEqual([{ type, key: "k", from: 1 }]);
      expect(c.messages).toEqual([{ type, key: "k", from: 1 }]);
    });
  }

  it("bye is forwarded, then the PC leaves", async () => {
    const { relay, a, b, c } = await room3();
    await relay.message(c, JSON.stringify({ type: "bye" }));
    expect(a.messages[0]).toEqual({ type: "bye", from: 3 });
    expect(a.last).toMatchObject({ type: "room", pcs: [{ id: 1 }, { id: 2 }] });
    expect(b.last).toMatchObject({ type: "room", pcs: [{ id: 1 }, { id: 2 }] });
    expect(c.closed).not.toBeNull();
  });
});

describe("remove", () => {
  it("from the host: the target gets removed and is closed; the others get the room", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    const c = await join(a.code);
    a.conn.clear();
    b.clear();
    await relay.message(a.conn, JSON.stringify({ type: "remove", pc: 3 }));
    expect(c.last).toMatchObject({ type: "error", code: "removed" });
    expect(c.closed).not.toBeNull();
    expect(a.conn.messages).toEqual([expect.objectContaining({ type: "room", pcs: [expect.anything(), expect.anything()] })]);
    expect(b.messages).toEqual([expect.objectContaining({ type: "room" })]);
    // Removing lasts only until they rejoin with the code, as a new PC.
    const back = await join(a.code);
    expect(back.last).toMatchObject({ type: "room", you: 4 });
  });

  it("from anyone else is dropped", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    const c = await join(a.code);
    a.conn.clear();
    await relay.message(b, JSON.stringify({ type: "remove", pc: 3 }));
    await relay.message(b, JSON.stringify({ type: "remove", pc: 1 }));
    expect(c.closed).toBeNull();
    expect(a.conn.closed).toBeNull();
    expect(a.conn.sent).toEqual([]);
  });

  it("of the host itself, or of nobody, does nothing", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    b.clear();
    await relay.message(a.conn, JSON.stringify({ type: "remove", pc: 1 }));
    await relay.message(a.conn, JSON.stringify({ type: "remove", pc: 7 }));
    await relay.message(a.conn, JSON.stringify({ type: "remove", pc: "2" }));
    expect(a.conn.closed).toBeNull();
    expect(b.closed).toBeNull();
    expect(b.sent).toEqual([]);
  });
});

const bye = JSON.stringify({ type: "bye" });

describe("leaving", () => {
  it("a guest leaving (bye) sends everyone the room", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    a.conn.clear();
    await relay.message(b, bye);
    expect(a.conn.messages).toEqual([
      { type: "bye", from: 2 },
      { type: "room", code: a.code, you: 1, host: 1, pcs: [{ id: 1, name: "Host", signedIn: false }], rejoin: expect.any(String) },
    ]);
  });

  it("the host leaving (bye) passes the room to the PC that joined first", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code, "B");
    const c = await join(a.code, "C");
    b.clear();
    c.clear();
    await relay.message(a.conn, bye);
    relay.close(a.conn);
    expect(c.messages).toEqual([
      { type: "bye", from: 1 },
      { type: "room", code: a.code, you: 3, host: 2, pcs: [{ id: 2, name: "B", signedIn: false }, { id: 3, name: "C", signedIn: false }], rejoin: expect.any(String) },
    ]);
    expect(relay.room(a.code)!.host).toBe(2);
    // The new host's host-only messages go through.
    await relay.message(b, JSON.stringify({ type: "start", key: "k", at: 5 }));
    expect(c.last).toEqual({ type: "start", key: "k", at: 5, from: 2 });
  });

  it("the host leaving passes the room to a PC that's here before one that's away", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code, "B");
    const c = await join(a.code, "C");
    relay.close(b);
    await relay.message(a.conn, bye);
    expect(c.last).toMatchObject({ type: "room", host: 3, pcs: [{ id: 2, away: true }, { id: 3 }] });
  });

  it("the host leaving with nobody here who may host closes the room: everyone gets host-left", async () => {
    const dropped: string[] = [];
    const verify: Verify = async (token) => (token === "good" ? { name: "Account" } : null);
    const { relay, connect, join } = setup({ verify, requireAccountToOpen: true, hooks: { roomDropped: (c) => dropped.push(c) } });
    const conn = connect();
    await relay.message(conn, hello({ token: "good" }));
    const a = { conn, code: conn.last!.code as string };
    const b = await join(a.code);
    const c = await join(a.code);
    b.clear();
    c.clear();
    await relay.message(a.conn, bye);
    relay.close(a.conn);
    for (const conn of [b, c]) {
      expect(conn.messages).toEqual([
        { type: "bye", from: 1 },
        { type: "error", code: "host-left", message: expect.any(String) },
      ]);
      expect(conn.closed).toEqual({ code: 1000, reason: "host-left" });
    }
    expect(relay.roomCount).toBe(0);
    expect(dropped).toEqual([a.code]);
    const late = await join(a.code);
    expect(late.last).toMatchObject({ type: "error", code: "not-found" });
  });

  it("the room is dropped when its last PC leaves", async () => {
    const { relay, host } = setup();
    const a = await host();
    expect(relay.roomCount).toBe(1);
    await relay.message(a.conn, bye);
    expect(relay.roomCount).toBe(0);
  });

  it("a close after the relay closed the socket is ignored", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    await relay.message(b, "junk");
    a.conn.clear();
    relay.close(b);
    await relay.message(b, JSON.stringify({ type: "seat" }));
    expect(a.conn.sent).toEqual([]);
  });

  it("a socket that closes before hello does nothing", () => {
    const { relay, connect } = setup();
    relay.close(connect());
    expect(relay.roomCount).toBe(0);
  });
});

describe("rate", () => {
  it("allows a burst of 240, then 120 a second, then errors", async () => {
    const { relay, host, tick } = setup();
    const a = await host(); // hello took one token
    for (let i = 0; i < 239; i++) await relay.message(a.conn, JSON.stringify({ type: "seat" }));
    expect(a.conn.closed).toBeNull();
    tick(500); // 60 more
    for (let i = 0; i < 60; i++) await relay.message(a.conn, JSON.stringify({ type: "seat" }));
    expect(a.conn.closed).toBeNull();
    await relay.message(a.conn, JSON.stringify({ type: "seat" }));
    expect(a.conn.last).toMatchObject({ type: "error", code: "rate" });
    expect(a.conn.closed).toEqual({ code: 1000, reason: "rate" });
  });

  it("120 a second forever is fine", async () => {
    const { relay, host, tick } = setup();
    const a = await host();
    for (let i = 0; i < 120 * 10; i++) {
      tick(1000 / 120);
      await relay.message(a.conn, JSON.stringify({ type: "ping", t: i }));
    }
    expect(a.conn.closed).toBeNull();
  });

  it("counts every message, even ones that are dropped", async () => {
    const { relay, host, join } = setup();
    const a = await host();
    const b = await join(a.code);
    for (let i = 0; i < 240; i++) await relay.message(b, JSON.stringify({ type: "start", at: 1 }));
    expect(b.last).toMatchObject({ type: "error", code: "rate" });
  });
});

describe("hooks and restore (Durable Object hibernation)", () => {
  it("report joins and rooms, and a restored room carries on with the same ids", async () => {
    const joined: unknown[] = [];
    const saved: unknown[] = [];
    const { host, join } = setup({
      newCode: () => "ABCDEF",
      hooks: { joined: (_c, code, pc) => joined.push({ code, ...pc }), roomSaved: (m) => saved.push(m) },
    });
    const a = await host("A");
    const b = await join(a.code, "B");
    expect(joined).toEqual([
      { code: "ABCDEF", id: 1, name: "A", signedIn: false, token: a.conn.last!.rejoin },
      { code: "ABCDEF", id: 2, name: "B", signedIn: false, token: b.last!.rejoin },
    ]);
    expect(saved.at(-1)).toEqual({ code: "ABCDEF", host: 1, nextId: 3 });

    // A new relay (the object woke up) rebuilt from what was kept.
    const relay = new Relay({ newCode: () => "ABCDEF" });
    relay.restore({ code: "ABCDEF", host: 1, nextId: 3 }, [
      { conn: a.conn, pc: { id: 1, name: "A", signedIn: false } },
      { conn: b, pc: { id: 2, name: "B", signedIn: false } },
    ]);
    a.conn.clear();
    await relay.message(b, JSON.stringify({ type: "seat", seats: [] }));
    expect(a.conn.messages).toEqual([{ type: "seat", seats: [], from: 2 }]);
    const c = new FakeConnection();
    relay.open(c);
    await relay.message(c, hello({ room: "ABCDEF", name: "C" }));
    expect(c.last).toMatchObject({ type: "room", you: 3, host: 1 });
    expect(relay.room("ABCDEF")!.pcs.map((p) => p.id)).toEqual([1, 2, 3]);
  });

  it("a restored room whose host is gone passes to the next PC that may host", () => {
    const relay = new Relay();
    const b = new FakeConnection();
    relay.restore({ code: "ABCDEF", host: 1, nextId: 3 }, [{ conn: b, pc: { id: 2, name: "B", signedIn: false } }]);
    expect(b.last).toMatchObject({ type: "room", you: 2, host: 2 });
    expect(relay.room("ABCDEF")!.host).toBe(2);
  });

  it("a restored room whose host is gone, with nobody who may host, closes with host-left", () => {
    const relay = new Relay({ requireAccountToOpen: true });
    const b = new FakeConnection();
    relay.restore({ code: "ABCDEF", host: 1, nextId: 3 }, [{ conn: b, pc: { id: 2, name: "B", signedIn: false } }]);
    expect(b.last).toMatchObject({ type: "error", code: "host-left" });
    expect(relay.roomCount).toBe(0);
  });

  it("roomSaved carries the away PCs, and again when they rejoin or run out of time", async () => {
    const saved: RoomMeta[] = [];
    const { relay, host, join, tick, now } = setup({ newCode: () => "ABCDEF", hooks: { roomSaved: (m) => saved.push(m) } });
    const a = await host("A");
    const b = await join(a.code, "B");
    const c = await join(a.code, "C");
    const bToken = b.last!.rejoin;
    relay.close(b);
    expect(saved.at(-1)).toEqual({
      code: "ABCDEF",
      host: 1,
      nextId: 4,
      away: [{ id: 2, name: "B", signedIn: false, token: bToken, until: now() + AWAY_MS }],
    });
    await join(a.code, "B", { rejoin: bToken });
    expect(saved.at(-1)).toEqual({ code: "ABCDEF", host: 1, nextId: 4 });
    relay.close(c);
    expect(saved.at(-1)!.away).toMatchObject([{ id: 3 }]);
    tick(AWAY_MS);
    relay.expire();
    expect(saved.at(-1)).toEqual({ code: "ABCDEF", host: 1, nextId: 4 });
  });

  it("a restored room keeps its away PCs: they still count, and rejoin with their secret", async () => {
    let clock = 5_000_000;
    const relay = new Relay({ now: () => clock });
    const a = new FakeConnection();
    relay.restore(
      {
        code: "ABCDEF",
        host: 1,
        nextId: 4,
        away: [
          { id: 2, name: "B", signedIn: true, token: "b-secret", until: clock + 1000 },
          { id: 3, name: "C", signedIn: false, token: "c-secret", until: clock - 1 }, // already out of time
        ],
      },
      [{ conn: a, pc: { id: 1, name: "A", signedIn: false } }], // an attachment from before rejoin secrets
    );
    expect(relay.room("ABCDEF")!.pcs).toEqual([
      { id: 1, name: "A", signedIn: false },
      { id: 2, name: "B", signedIn: true, away: true },
    ]);
    expect(a.last).toMatchObject({ type: "room", pcs: [{ id: 1 }, { id: 2, away: true }], rejoin: expect.any(String) });
    const b = new FakeConnection();
    relay.open(b);
    await relay.message(b, hello({ room: "ABCDEF", rejoin: "b-secret" }));
    expect(b.last).toMatchObject({ type: "room", you: 2, host: 1, pcs: [{ id: 1 }, { id: 2, name: "B", signedIn: true }] });
    clock += 2000;
    relay.expire();
    expect(relay.roomCount).toBe(1);
  });

  it("a restored room with only away PCs stays open; one whose host is out of time closes", () => {
    const relay = new Relay({ now: () => 100, requireAccountToOpen: true });
    relay.restore({ code: "ABCDEF", host: 1, nextId: 2, away: [{ id: 1, name: "A", signedIn: false, token: "t", until: 200 }] }, []);
    expect(relay.room("ABCDEF")!.pcs).toEqual([{ id: 1, name: "A", signedIn: false, away: true }]);
    const dropped: string[] = [];
    const later = new Relay({ now: () => 300, requireAccountToOpen: true, hooks: { roomDropped: (c) => dropped.push(c) } });
    const b = new FakeConnection();
    later.restore(
      { code: "ABCDEF", host: 1, nextId: 3, away: [{ id: 1, name: "A", signedIn: false, token: "t", until: 200 }] },
      [{ conn: b, pc: { id: 2, name: "B", signedIn: false, token: "b" } }],
    );
    expect(b.last).toMatchObject({ type: "error", code: "host-left" });
    expect(later.roomCount).toBe(0);
    expect(dropped).toEqual(["ABCDEF"]);
  });
});

describe("away and rejoin", () => {
  async function room3() {
    const s = setup();
    const a = await s.host("A");
    const b = await s.join(a.code, "B");
    const c = await s.join(a.code, "C");
    const tokens = { a: a.conn.last!.rejoin as string, b: b.last!.rejoin as string, c: c.last!.rejoin as string };
    for (const conn of [a.conn, b, c]) conn.clear();
    return { ...s, a: a.conn, b, c, code: a.code, tokens };
  }

  it("a socket closing without bye leaves the PC in the room as away", async () => {
    const { relay, a, b, c, code } = await room3();
    relay.close(b);
    const pcs = [
      { id: 1, name: "A", signedIn: false },
      { id: 2, name: "B", signedIn: false, away: true },
      { id: 3, name: "C", signedIn: false },
    ];
    expect(a.messages).toEqual([{ type: "room", code, you: 1, host: 1, pcs, rejoin: expect.any(String) }]);
    expect(c.messages).toEqual([{ type: "room", code, you: 3, host: 1, pcs, rejoin: expect.any(String) }]);
    expect(b.sent).toEqual([]);
  });

  it("a rejoin with the secret is the same PC again, and everyone sees it back", async () => {
    const { relay, a, b, code, join, tokens } = await room3();
    relay.close(b);
    a.clear();
    const back = await join(code, "Another name", { rejoin: tokens.b });
    expect(back.messages).toEqual([
      {
        type: "room",
        code,
        you: 2,
        host: 1,
        pcs: [
          { id: 1, name: "A", signedIn: false },
          { id: 2, name: "B", signedIn: false },
          { id: 3, name: "C", signedIn: false },
        ],
        rejoin: tokens.b,
      },
    ]);
    expect(a.last).toMatchObject({ pcs: [{ id: 1 }, { id: 2, name: "B" }, { id: 3 }] });
    expect((a.last!.pcs as object[])[1]).not.toHaveProperty("away");
    await relay.message(back, JSON.stringify({ type: "seat", seats: [] }));
    expect(a.last).toEqual({ type: "seat", seats: [], from: 2 });
  });

  it("a rejoin takes over a PC whose old socket is still connected; the old one is closed quietly", async () => {
    const { relay, a, b, c, code, join, tokens } = await room3();
    const back = await join(code, "B", { rejoin: tokens.b });
    expect(b.closed).toEqual({ code: 1000, reason: "replaced" });
    expect(b.sent).toEqual([]);
    expect(back.last).toMatchObject({ type: "room", you: 2, pcs: [{ id: 1 }, { id: 2 }, { id: 3 }] });
    // The old socket's close and messages are ignored.
    a.clear();
    await relay.message(b, JSON.stringify({ type: "seat" }));
    relay.close(b);
    expect(a.sent).toEqual([]);
    await relay.message(c, JSON.stringify({ type: "pause", at: 1 }));
    expect(back.last).toEqual({ type: "pause", at: 1, from: 3 });
  });

  it("a rejoin doesn't count against the room's PCs", async () => {
    const { relay, b, code, join, tokens } = await room3();
    for (let i = 3; i < MAX_PCS; i++) await join(code);
    relay.close(b);
    const back = await join(code, "B", { rejoin: tokens.b });
    expect(back.last).toMatchObject({ type: "room", you: 2 });
    const takeover = await join(code, "B", { rejoin: tokens.b });
    expect(takeover.last).toMatchObject({ type: "room", you: 2 });
  });

  it("a secret that matches nobody is an ordinary join", async () => {
    const { code, join, tokens, relay } = await room3();
    const other = await join(code, "D", { rejoin: "nope" });
    expect(other.last).toMatchObject({ type: "room", you: 4 });
    expect(other.last!.rejoin).not.toBe("nope");
    // Another room's secret doesn't work here either.
    const s2 = setup({ newCode: () => "ZZZZZZ" });
    const elsewhere = await s2.host();
    const wrongRoom = await s2.join("ZZZZZZ", "X", { rejoin: tokens.a });
    expect(wrongRoom.last).toMatchObject({ type: "room", you: 2 });
    expect(elsewhere.conn.closed).toBeNull();
    expect(relay.room(code)!.host).toBe(1);
  });

  it("the host going away doesn't close the room; it rejoins as host and still sends host-only messages", async () => {
    const { relay, a, b, c, code, join, tokens } = await room3();
    relay.close(a);
    expect(b.last).toMatchObject({ type: "room", host: 1, pcs: [{ id: 1, away: true }, { id: 2 }, { id: 3 }] });
    expect(relay.roomCount).toBe(1);
    // Host-only messages from a guest are still dropped while the host is away.
    b.clear();
    c.clear();
    await relay.message(b, JSON.stringify({ type: "start", key: "k", at: 1 }));
    expect(c.sent).toEqual([]);
    const back = await join(code, "A", { rejoin: tokens.a });
    expect(back.last).toMatchObject({ type: "room", you: 1, host: 1 });
    await relay.message(back, JSON.stringify({ type: "start", key: "k", at: 5 }));
    expect(b.last).toEqual({ type: "start", key: "k", at: 5, from: 1 });
    expect(c.last).toEqual({ type: "start", key: "k", at: 5, from: 1 });
  });

  it("a room whose PCs are all away stays open until their time is up", async () => {
    const { relay, host, join, tick } = setup();
    const a = await host();
    const token = a.conn.last!.rejoin as string;
    relay.close(a.conn);
    expect(relay.roomCount).toBe(1);
    tick(AWAY_MS - 1);
    const back = await join(a.code, "Host", { rejoin: token });
    expect(back.last).toMatchObject({ type: "room", you: 1, host: 1 });
  });

  it("an away guest whose time is up is removed, and everyone gets the room", async () => {
    const { relay, a, b, c, code, join, tick, tokens } = await room3();
    relay.close(b);
    a.clear();
    tick(AWAY_MS - 1);
    await relay.message(c, JSON.stringify({ type: "ping", t: 1 }));
    expect(a.sent).toEqual([]);
    tick(1);
    await relay.message(c, JSON.stringify({ type: "ping", t: 2 }));
    expect(a.messages).toEqual([expect.objectContaining({ type: "room", pcs: [{ id: 1, name: "A", signedIn: false }, { id: 3, name: "C", signedIn: false }] })]);
    // Its secret no longer works: that's an ordinary join.
    const late = await join(code, "B", { rejoin: tokens.b });
    expect(late.last).toMatchObject({ type: "room", you: 4 });
  });

  it("an away host whose time is up closes the room with host-left when nobody may take over", async () => {
    const dropped: string[] = [];
    const verify: Verify = async (token) => (token === "good" ? { name: "Account" } : null);
    const s = setup({ verify, requireAccountToOpen: true, hooks: { roomDropped: (code) => dropped.push(code) } });
    const conn = s.connect();
    await s.relay.message(conn, hello({ token: "good" }));
    const a = { conn, code: conn.last!.code as string };
    const b = await s.join(a.code);
    s.relay.close(a.conn);
    b.clear();
    s.tick(AWAY_MS);
    s.relay.open(new FakeConnection()); // any event sweeps
    expect(b.messages).toEqual([{ type: "error", code: "host-left", message: expect.any(String) }]);
    expect(b.closed).toEqual({ code: 1000, reason: "host-left" });
    expect(s.relay.roomCount).toBe(0);
    expect(dropped).toEqual([a.code]);
    const late = await s.join(a.code, "A", { rejoin: a.conn.messages[0].rejoin });
    expect(late.last).toMatchObject({ type: "error", code: "not-found" });
  });

  it("away PCs hold their place: a room with an away PC can be full", async () => {
    const { relay, b, code, join } = await room3();
    for (let i = 3; i < MAX_PCS; i++) await join(code);
    relay.close(b);
    const extra = await join(code);
    expect(extra.last).toMatchObject({ type: "error", code: "full" });
  });

  it("forwarding skips away PCs", async () => {
    const { relay, a, b, c } = await room3();
    relay.close(b);
    a.clear();
    c.clear();
    const sent = b.sent.length;
    await relay.message(a, JSON.stringify({ type: "snap", seat: 0 }));
    await relay.message(a, JSON.stringify({ type: "chart", key: "k", to: 2 }));
    await relay.message(a, JSON.stringify({ type: "chart", key: "k", to: [2, 3] }));
    expect(c.messages).toEqual([
      { type: "snap", seat: 0, from: 1 },
      { type: "chart", key: "k", to: [2, 3], from: 1 },
    ]);
    expect(b.sent.length).toBe(sent);
  });

  it("bye, errors and remove still take a PC out for good", async () => {
    const { relay, a, b, c, code, join, tokens } = await room3();
    await relay.message(b, bye);
    expect(a.last).toMatchObject({ pcs: [{ id: 1 }, { id: 3 }] });
    const late = await join(code, "B", { rejoin: tokens.b });
    expect(late.last).toMatchObject({ you: 4 });
    await relay.message(c, "junk");
    expect(a.last).toMatchObject({ pcs: [{ id: 1 }, { id: 4 }] });
    expect((await join(code, "C", { rejoin: tokens.c })).last).toMatchObject({ you: 5 });
  });

  it("the host can remove an away PC", async () => {
    const { relay, a, b, c, code, join, tokens } = await room3();
    relay.close(b);
    c.clear();
    await relay.message(a, JSON.stringify({ type: "remove", pc: 2 }));
    expect(c.messages).toEqual([expect.objectContaining({ type: "room", pcs: [{ id: 1, name: "A", signedIn: false }, { id: 3, name: "C", signedIn: false }] })]);
    expect((await join(code, "B", { rejoin: tokens.b })).last).toMatchObject({ you: 4 });
  });

  it("a rejoin doesn't wait for a token check: the PC keeps its name and sign-in, and its messages follow in order", async () => {
    const verify = vi.fn<Verify>(async () => ({ name: "Account" }));
    const s = setup({ verify });
    const a = await s.host("A");
    const b = await s.join(a.code, "B", { token: "good" });
    const token = b.last!.rejoin;
    s.relay.close(b);
    verify.mockImplementation(() => new Promise(() => {})); // the API never answers
    a.conn.clear();
    const back = s.connect();
    await s.relay.message(back, hello({ room: a.code, rejoin: token, token: "good" }));
    await s.relay.message(back, JSON.stringify({ type: "seat", seats: [1] }));
    expect(a.conn.messages).toEqual([
      expect.objectContaining({ type: "room", pcs: [{ id: 1, name: "A", signedIn: false }, { id: 2, name: "Account", signedIn: true }] }),
      { type: "seat", seats: [1], from: 2 },
    ]);
  });
});

describe("apiVerify", () => {
  const response = (ok: boolean, body: unknown) => ({ ok, json: async () => body });

  it("asks GET <api>/me with the bearer token and takes display_name", async () => {
    const fetchImpl = vi.fn(async () => response(true, { display_name: "Chase P", username: "chase" }));
    const verify = apiVerify("https://api.example.test/", fetchImpl);
    expect(await verify("rva_abc")).toEqual({ name: "Chase P" });
    expect(fetchImpl).toHaveBeenCalledWith(
      "https://api.example.test/me",
      expect.objectContaining({ headers: expect.objectContaining({ Authorization: "Bearer rva_abc" }) }),
    );
  });

  it("falls back to username", async () => {
    const verify = apiVerify("http://localhost:3102/api", async () => response(true, { display_name: null, username: "chase" }));
    expect(await verify("t")).toEqual({ name: "chase" });
  });

  it("is a guest when the API refuses, fails, or isn't set", async () => {
    expect(await apiVerify("https://x.test", async () => response(false, {}))("t")).toBeNull();
    expect(await apiVerify("https://x.test", async () => Promise.reject(new Error("offline")))("t")).toBeNull();
    expect(await apiVerify("https://x.test", async () => response(true, {}))("t")).toBeNull();
    const fetchImpl = vi.fn();
    expect(await apiVerify(undefined, fetchImpl)("t")).toBeNull();
    expect(await apiVerify("", fetchImpl)("t")).toBeNull();
    expect(fetchImpl).not.toHaveBeenCalled();
  });
});

describe("passing the room on", () => {
  const verify: Verify = async (token) => (token === "good" ? { name: "Account" } : null);

  async function room3(options: RelayOptions = {}, tokens: (string | null)[] = [null, null]) {
    const s = setup({ verify, ...options });
    const conn = s.connect();
    await s.relay.message(conn, hello({ name: "A", token: "good" }));
    const code = conn.last!.code as string;
    const b = await s.join(code, "B", { token: tokens[0] });
    const c = await s.join(code, "C", { token: tokens[1] });
    const secretA = conn.last!.rejoin as string;
    for (const x of [conn, b, c]) x.clear();
    return { ...s, a: conn, b, c, code, secretA };
  }

  it("host from the host gives the room to that PC; everyone gets the room", async () => {
    const saved: RoomMeta[] = [];
    const { relay, a, b, c, code } = await room3({ hooks: { roomSaved: (m) => saved.push(m) } });
    await relay.message(a, JSON.stringify({ type: "host", pc: 3 }));
    for (const conn of [a, b, c]) expect(conn.messages).toEqual([expect.objectContaining({ type: "room", code, host: 3 })]);
    expect(saved.at(-1)).toMatchObject({ host: 3 });
    // The old host is an ordinary PC now.
    await relay.message(a, JSON.stringify({ type: "start", key: "k", at: 1 }));
    expect(b.last).toMatchObject({ type: "room" });
    await relay.message(c, JSON.stringify({ type: "start", key: "k", at: 2 }));
    expect(a.last).toEqual({ type: "start", key: "k", at: 2, from: 3 });
  });

  it("host from anyone else, to the host itself, to nobody or to an away PC does nothing", async () => {
    const { relay, a, b, c, code } = await room3();
    await relay.message(b, JSON.stringify({ type: "host", pc: 2 }));
    await relay.message(a, JSON.stringify({ type: "host", pc: 1 }));
    await relay.message(a, JSON.stringify({ type: "host", pc: 9 }));
    await relay.message(a, JSON.stringify({ type: "host", pc: "2" }));
    relay.close(c);
    a.clear();
    await relay.message(a, JSON.stringify({ type: "host", pc: 3 }));
    expect(a.sent).toEqual([]);
    expect(relay.room(code)!.host).toBe(1);
  });

  it("where opening a room needs an account, only a signed-in PC may host", async () => {
    const { relay, a, b, code } = await room3({ requireAccountToOpen: true }, [null, "good"]);
    await relay.message(a, JSON.stringify({ type: "host", pc: 2 }));
    expect(relay.room(code)!.host).toBe(1);
    await relay.message(a, JSON.stringify({ type: "host", pc: 3 }));
    expect(relay.room(code)!.host).toBe(3);
    expect(b.last).toMatchObject({ type: "room", host: 3 });
  });

  it("the host leaving passes over guests to a signed-in PC, where opening a room needs an account", async () => {
    const { relay, a, b, code } = await room3({ requireAccountToOpen: true }, [null, "good"]);
    await relay.message(a, bye);
    expect(relay.room(code)!.host).toBe(3);
    expect(b.last).toMatchObject({ type: "room", host: 3 });
  });

  it("a host away for HOST_AWAY_MS passes the room on; back after that, it's an ordinary PC", async () => {
    const { relay, a, b, c, code, join, tick, secretA } = await room3();
    relay.close(a);
    b.clear();
    tick(HOST_AWAY_MS - 1);
    await relay.message(c, JSON.stringify({ type: "ping", t: 1 }));
    expect(b.sent).toEqual([]);
    expect(relay.room(code)!.host).toBe(1);
    tick(1);
    await relay.message(c, JSON.stringify({ type: "ping", t: 2 }));
    expect(relay.room(code)!.host).toBe(2);
    expect(b.last).toMatchObject({ type: "room", host: 2, pcs: [{ id: 1, away: true }, { id: 2 }, { id: 3 }] });
    const back = await join(code, "A", { rejoin: secretA });
    expect(back.last).toMatchObject({ type: "room", you: 1, host: 2 });
    c.clear();
    await relay.message(back, JSON.stringify({ type: "start", key: "k", at: 1 }));
    expect(c.sent).toEqual([]);
  });

  it("an away host keeps the room while nobody here may take over", async () => {
    const { relay, a, c, code, tick } = await room3({ requireAccountToOpen: true });
    relay.close(a);
    tick(HOST_AWAY_MS * 2);
    await relay.message(c, JSON.stringify({ type: "ping", t: 1 }));
    expect(relay.room(code)!.host).toBe(1);
    tick(AWAY_MS);
    await relay.message(c, JSON.stringify({ type: "ping", t: 2 }));
    expect(relay.roomCount).toBe(0);
    expect(c.last).toMatchObject({ type: "error", code: "host-left" });
  });
});
