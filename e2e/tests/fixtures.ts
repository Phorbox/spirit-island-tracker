import { test as base } from "@playwright/test";

// On a write-protected deployment (WRITE_KEY set), most tests act as the owner: the browser
// starts with the key already saved, as if the owner had entered it once. API calls made
// with the `request` fixture get the header from playwright.config.ts. read-only.spec.ts
// imports @playwright/test directly and clears the header, so it tests as a visitor.
export const test = base.extend({
  page: async ({ page }, use) => {
    const key = process.env.WRITE_KEY;
    if (key) {
      await page.addInitScript((k) => localStorage.setItem("spiritTracker.writeKey", k), key);
    }
    await use(page);
  },
});

export { expect } from "@playwright/test";
