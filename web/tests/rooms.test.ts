import { describe, expect, it } from "vitest";
import { prettyRoomCode, roomCode, roomDeepLink, withoutRoomCode } from "@/lib/rooms";

describe("room invite links", () => {
  it("reads a code however it was typed", () => {
    for (const raw of ["K7Q-2MX", "K7Q2MX", "k7q-2mx", " k7q2mx "]) expect(roomCode(raw)).toBe("K7Q2MX");
  });

  it("takes nothing the game would refuse", () => {
    // 0, 1, I, L and O are never in a code; the rest are the wrong shape, or an attempt at another link.
    for (const raw of ["", "K7Q", "K7Q-2MXX", "K7-Q2MX", "K0Q2MX", "K1Q2MX", "KIQ2MX", "KLQ2MX", "KOQ2MX", "../song/x", "K7Q2M\""]) expect(roomCode(raw)).toBeNull();
  });

  it("opens the room in the game", () => {
    expect(roomDeepLink("K7Q2MX")).toBe("riffover://room/K7Q2MX");
    expect(prettyRoomCode("K7Q2MX")).toBe("K7Q-2MX");
  });

  it("keeps codes out of visitor counts", () => {
    expect(withoutRoomCode("https://www.riffover.com/room/K7Q-2MX?from=chat")).toBe("https://www.riffover.com/room/[code]?from=chat");
    expect(withoutRoomCode("https://www.riffover.com/explore")).toBe("https://www.riffover.com/explore");
  });
});
