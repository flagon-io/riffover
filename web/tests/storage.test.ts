import { afterEach, describe, expect, it, vi } from "vitest";
import { s3Storage } from "@/lib/server/storage";

describe("s3 storage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("puts the bytes themselves, with their length, so the bucket never sees a chunked upload", async () => {
    const calls: { url: string; init: RequestInit }[] = [];
    vi.stubGlobal("fetch", async (url: string | URL, init: RequestInit) => {
      calls.push({ url: String(url), init });
      return new Response(null, { status: 200 });
    });
    const storage = s3Storage({ endpoint: "https://bucket.example", region: "auto", bucket: "b", accessKeyId: "k", secretAccessKey: "s" });
    const bytes = new Uint8Array([1, 2, 3, 4, 5]);
    await storage.put("replays/x.json.gz", bytes, "application/gzip");

    expect(calls).toHaveLength(1);
    const { url, init } = calls[0];
    expect(url).toBe("https://bucket.example/b/replays/x.json.gz");
    expect(init.body).toBe(bytes);
    const headers = new Headers(init.headers);
    expect(headers.get("content-length")).toBe("5");
    expect(headers.get("content-type")).toBe("application/gzip");
    expect(headers.get("authorization")).toMatch(/^AWS4-HMAC-SHA256 /);
  });
});
