import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";

/**
 * Every public page, checked with axe-core against WCAG 2.2 A and AA (plus best practices). Any
 * violation fails the run, with the rule, the offending elements and a link to how to fix it.
 * Add new public pages here. Pages behind sign-in are covered by their own signed-out views.
 */
const pages = [
  "/",
  "/how-it-works",
  "/features",
  "/faq",
  "/download",
  "/download/thanks",
  "/changelog",
  "/explore",
  "/explore/upload",
  "/content-policy",
  "/docs",
  "/shop",
  "/shop/guitars",
  "/shop/drums",
  "/shop/mics",
  "/shop/accessories",
  "/shop/merch",
  "/leaderboards",
  "/room/K7Q-2MX",
  "/room/nope",
  "/fair-play",
  "/sign-in",
  "/sign-up",
  "/forgot-password",
  "/this-page-does-not-exist",
];

async function check(page: Page) {
  // Scroll-reveal sections fade in as they enter the viewport (animation-timeline: view()), so a card half way
  // in is momentarily translucent and reads as low contrast. Check the resting state, as reduced motion shows it.
  await page.emulateMedia({ reducedMotion: "reduce" });
  // Wait for the page to settle: fonts loaded and no skeletons left.
  await page.evaluate(() => document.fonts.ready);
  await expect(page.locator('[aria-busy="true"]')).toHaveCount(0, { timeout: 15_000 });
  const results = await new AxeBuilder({ page })
    .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa", "best-practice"])
    // The 3D stage is decorative (aria-hidden) and drawn in WebGL; there's nothing in it for axe to read.
    .exclude("canvas")
    .analyze();
  const report = results.violations.map((v) => ({
    rule: v.id,
    impact: v.impact,
    help: v.help,
    url: v.helpUrl,
    nodes: v.nodes.slice(0, 5).map((n) => n.target.join(" ")),
  }));
  expect(report, JSON.stringify(report, null, 2)).toEqual([]);
}

for (const path of pages) {
  test(`${path} has no accessibility violations`, async ({ page }) => {
    await page.goto(path, { waitUntil: "networkidle" });
    await check(page);
  });
}

test("an Explore song page has no accessibility violations", async ({ page }) => {
  await page.goto("/explore", { waitUntil: "networkidle" });
  const song = page.locator('a[href^="/explore/songs/"]').first();
  test.skip((await song.count()) === 0, "No catalog songs reachable from this build");
  await page.goto((await song.getAttribute("href"))!, { waitUntil: "networkidle" });
  await check(page);
});

test("a docs page has no accessibility violations", async ({ page }) => {
  await page.goto("/docs", { waitUntil: "networkidle" });
  // On phones the docs menu is collapsed, so follow the link's address rather than clicking it.
  const href = await page.locator('a[href^="/docs/"]').first().getAttribute("href");
  await page.goto(href!, { waitUntil: "networkidle" });
  await check(page);
});

test("the first Tab reaches the skip link, and it moves focus to the content", async ({ page }) => {
  await page.goto("/", { waitUntil: "networkidle" });
  await page.keyboard.press("Tab");
  const skip = page.locator(":focus");
  await expect(skip).toHaveText(/skip to content/i);
  await page.keyboard.press("Enter");
  const target = await page.evaluate(() => document.activeElement?.id || document.activeElement?.tagName);
  expect(target).not.toBe("BODY");
});
