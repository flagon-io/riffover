import { describe, expect, it } from "vitest";
import { hasArt } from "@/components/shop/ProductArt";
import { products } from "@/lib/shop";

describe("shop", () => {
  it("has a drawing of every product", () => {
    expect(products.filter((p) => !hasArt(p)).map((p) => p.id)).toEqual([]);
  });
});
