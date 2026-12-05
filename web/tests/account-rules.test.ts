import { describe, expect, it } from "vitest";
import { countryOptions, isCountryCode, passwordOk, usernameProblem } from "@/lib/account-rules";

describe("account rules", () => {
  it("passwords: 15+ characters, or 8+ with a number and a lowercase letter", () => {
    expect(passwordOk("abcdefg1")).toBe(true);
    expect(passwordOk("ABCDEFGHIJKLMNO")).toBe(true);
    expect(passwordOk("abcdefgh")).toBe(false);
    expect(passwordOk("ABCDEFG1")).toBe(false);
    expect(passwordOk("a1")).toBe(false);
    expect(passwordOk("a1".repeat(80))).toBe(false);
  });

  it("usernames: alphanumerics and single inner hyphens, up to 39", () => {
    expect(usernameProblem("a")).toBeNull();
    expect(usernameProblem("Riff-Player-9")).toBeNull();
    expect(usernameProblem("a".repeat(39))).toBeNull();
    for (const bad of ["", "-a", "a-", "a--b", "a_b", "a.b", "a b", "a".repeat(40), "admin", "Riffover"]) expect(usernameProblem(bad)).not.toBeNull();
  });

  it("countries: ISO codes with names", () => {
    expect(isCountryCode("US")).toBe(true);
    expect(isCountryCode("XX")).toBe(false);
    expect(countryOptions().find((c) => c.code === "DE")?.name).toBe("Germany");
  });
});
