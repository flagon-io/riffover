import type { Connection } from "../src/core/index.ts";

/** A connection that records what the relay sends it. */
export class FakeConnection implements Connection {
  readonly sent: string[] = [];
  closed: { code: number; reason: string } | null = null;

  send(text: string): void {
    if (this.closed) throw new Error("send after close");
    this.sent.push(text);
  }

  close(code: number, reason: string): void {
    this.closed ??= { code, reason };
  }

  /** Every message received, parsed. */
  get messages(): Record<string, unknown>[] {
    return this.sent.map((s) => JSON.parse(s) as Record<string, unknown>);
  }

  /** The last message received, parsed. */
  get last(): Record<string, unknown> | undefined {
    return this.messages.at(-1);
  }

  /** The messages of one type. */
  of(type: string): Record<string, unknown>[] {
    return this.messages.filter((m) => m.type === type);
  }

  clear(): void {
    this.sent.length = 0;
  }
}
