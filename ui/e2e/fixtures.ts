import { expect, test as base } from '@playwright/test';

/**
 * The Playwright test with one addition: a test fails when the page throws or logs an error,
 * such as a script the backend served with the wrong type (REQ-020).
 */
export const test = base.extend<{ browserErrors: string[] }>({
  browserErrors: [
    async ({ page }, use) => {
      const errors: string[] = [];
      page.on('pageerror', (error) => errors.push(error.message));
      page.on('console', (message) => {
        // A refusal the page shows is a 4xx the browser logs as a failed load: not an error of the UI.
        if (message.type() === 'error' && !/the server responded with a status of 4\d\d/.test(message.text())) {
          errors.push(message.text());
        }
      });
      await use(errors);
      expect(errors, 'errors in the browser').toEqual([]);
    },
    { auto: true }
  ]
});

export { expect };
