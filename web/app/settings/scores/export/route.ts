import { getCurrentUser } from "@/lib/server/session";
import { exportPlays } from "@/lib/server/scores";

/** Settings → Scores → Download my data: every uploaded score of the signed-in player, as a JSON file. */
export async function GET(request: Request) {
  const user = await getCurrentUser(request.headers);
  if (!user) return Response.json({ message: "Sign in to download your data." }, { status: 401 });
  const plays = await exportPlays(user.id);
  const body = JSON.stringify({ username: user.username, exportedAt: new Date().toISOString(), plays }, null, 2);
  const day = new Date().toISOString().slice(0, 10);
  return new Response(body, {
    headers: {
      "content-type": "application/json; charset=utf-8",
      "content-disposition": `attachment; filename="riffover-scores-${user.username}-${day}.json"`,
      "cache-control": "private, no-store",
    },
  });
}
