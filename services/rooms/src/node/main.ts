/** `npm run dev` / `npm start`: the room relay on PORT (default 8787), at ws://localhost:PORT/rooms, and shares at /shares. */
import { apiShareVerify, authFromApi } from "../core/index.ts";
import { startServer } from "./server.ts";

const port = Number(process.env.PORT ?? 8787);
const api = process.env.RIFFOVER_API;
const trustProxy = ["1", "true"].includes((process.env.RIFFOVER_TRUST_PROXY ?? "").toLowerCase());
const server = await startServer({ port, ...authFromApi(api), shareVerify: apiShareVerify(api), trustProxy });
console.log(`Riffover rooms on ws://localhost:${server.port}/rooms (${api ? `sign-in via ${api}` : "no RIFFOVER_API: guests only, anyone may open a room"})`);

const stop = () => {
  void server.close().then(() => process.exit(0));
};
process.on("SIGINT", stop);
process.on("SIGTERM", stop);
