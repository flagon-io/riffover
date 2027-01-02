/** The relay's letters and digits: no 0, 1, I, L or O (services/rooms, and DeepLink.cs in the game). */
const ROOM_CODE = /^[2-9A-HJKMNP-Z]{6}$/;

/** "k7q-2mx" as "K7Q2MX", or null for anything that can't be a room's code. */
export function roomCode(raw: string): string | null {
  const code = raw.trim().toUpperCase().replace(/^(.{3})-(.{3})$/, "$1$2");
  return ROOM_CODE.test(code) ? code : null;
}

/** "K7Q2MX" as the game shows it: "K7Q-2MX". */
export const prettyRoomCode = (code: string) => `${code.slice(0, 3)}-${code.slice(3)}`;

/** The link that opens the game in the room. */
export const roomDeepLink = (code: string) => `riffover://room/${code}`;

/** An address without the room code in it: a code lets people in, so visitor counts never get one. */
export const withoutRoomCode = (url: string) => url.replace(/\/room\/[^/?#]+/, "/room/[code]");
