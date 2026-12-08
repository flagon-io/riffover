import { chmod, mkdir, readFile, rm, writeFile } from "node:fs/promises";
import { hostname } from "node:os";
import { dirname } from "node:path";

/**
 * The song server's Riffover sign-in, for sharing through the relay when it runs on its own: the same
 * device sign-in the game uses (docs/accounts-and-scores.md). The player approves a short code at
 * riffover.com/link once; the refresh token is kept in the server's data folder (readable only by its owner
 * where the system allows) and swapped for a fresh access token whenever the old one is near expiry.
 *
 * When the game runs the server, the game is signed in already and passes tokens on stdin instead.
 */

const DEVICE_CODE_GRANT = "urn:ietf:params:oauth:grant-type:device_code";

type Saved = { refresh_token: string; access_token: string; expires_at: number };

export type LinkPrompt = { userCode: string; uri: string; uriComplete: string | null };

export class Account {
  private saved: Saved | null = null;
  private loaded = false;
  private refreshing: Promise<string | null> | null = null;

  constructor(private readonly opts: { api: string; file: string; fetchImpl?: typeof fetch }) {}

  private get fetch() {
    return this.opts.fetchImpl ?? fetch;
  }

  private async load() {
    if (this.loaded) return;
    this.loaded = true;
    try {
      this.saved = JSON.parse(await readFile(this.opts.file, "utf8")) as Saved;
    } catch {
      this.saved = null;
    }
  }

  private async save(s: Saved | null) {
    this.saved = s;
    if (!s) return void (await rm(this.opts.file, { force: true }));
    await mkdir(dirname(this.opts.file), { recursive: true });
    await writeFile(this.opts.file, JSON.stringify(s), { mode: 0o600 });
    await chmod(this.opts.file, 0o600).catch(() => {});
  }

  async linked() {
    await this.load();
    return this.saved !== null;
  }

  /** A current access token, refreshed when it's within five minutes of expiring; null when not linked (or unlinked by the website). */
  async token(): Promise<string | null> {
    await this.load();
    if (!this.saved) return null;
    if (this.saved.expires_at - Date.now() > 5 * 60_000) return this.saved.access_token;
    this.refreshing ??= this.refresh().finally(() => (this.refreshing = null));
    return this.refreshing;
  }

  private async refresh(): Promise<string | null> {
    const res = await this.fetch(`${this.opts.api}/devices/tokens`, {
      method: "POST",
      headers: { "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify({ grant_type: "refresh_token", refresh_token: this.saved!.refresh_token }),
    }).catch(() => null);
    if (!res) return this.saved?.access_token ?? null; // offline: try with what we have
    if (!res.ok) {
      // Signed out from the website, or the token was used elsewhere: link again.
      await this.save(null);
      return null;
    }
    return this.store((await res.json()) as { access_token: string; refresh_token: string; expires_in: number });
  }

  private async store(t: { access_token: string; refresh_token: string; expires_in: number }) {
    await this.save({ access_token: t.access_token, refresh_token: t.refresh_token, expires_at: Date.now() + t.expires_in * 1000 });
    return t.access_token;
  }

  /** Signs in: shows a code to approve at riffover.com/link, then waits for the approval (up to the code's lifetime). */
  async link(prompt: (p: LinkPrompt) => void, platform = process.platform === "win32" ? "windows" : process.platform === "darwin" ? "macos" : "linux"): Promise<void> {
    const start = await this.fetch(`${this.opts.api}/devices/authorizations`, {
      method: "POST",
      headers: { "content-type": "application/json", accept: "application/json" },
      body: JSON.stringify({ device_name: `Riffover song server on ${hostname()}`.slice(0, 64), platform }),
    });
    if (!start.ok) throw new Error(`Riffover refused to start signing in (${start.status}).`);
    const s = (await start.json()) as { device_code: string; user_code: string; verification_uri: string; verification_uri_complete?: string; interval?: number; expires_in?: number };
    prompt({ userCode: s.user_code, uri: s.verification_uri, uriComplete: s.verification_uri_complete ?? null });
    let interval = Math.max(1, s.interval ?? 5);
    const until = Date.now() + (s.expires_in ?? 900) * 1000;
    while (Date.now() < until) {
      await new Promise((r) => setTimeout(r, interval * 1000));
      const res = await this.fetch(`${this.opts.api}/devices/tokens`, {
        method: "POST",
        headers: { "content-type": "application/json", accept: "application/json" },
        body: JSON.stringify({ grant_type: DEVICE_CODE_GRANT, device_code: s.device_code }),
      }).catch(() => null);
      if (!res) continue;
      const body = (await res.json().catch(() => ({}))) as { error?: string; message?: string; access_token?: string; refresh_token?: string; expires_in?: number };
      if (res.ok && body.access_token && body.refresh_token) {
        await this.store(body as { access_token: string; refresh_token: string; expires_in: number });
        return;
      }
      if (body.error === "authorization_pending") continue;
      if (body.error === "slow_down") {
        interval += 5;
        continue;
      }
      throw new Error(body.message ?? "Signing in didn't finish.");
    }
    throw new Error("The code expired. Start again.");
  }

  async unlink() {
    await this.save(null);
  }
}
