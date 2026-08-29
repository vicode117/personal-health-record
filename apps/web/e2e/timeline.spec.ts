import { expect, test } from "@playwright/test";

test("login, create, find on the timeline, trash and restore a record", async ({ page }) => {
  const title = `E2E record ${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;

  // Unauthenticated users are sent to the login page.
  await page.goto("/");
  await expect(page).toHaveURL(/\/login$/);
  await page.getByLabel("Username").fill("admin");
  await page.getByLabel("Password").fill("changeme");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Dashboard" })).toBeVisible();

  // Create a record through the form.
  await page.getByRole("navigation").getByRole("link", { name: "Timeline" }).click();
  await page.getByRole("link", { name: "New record" }).click();
  await page.getByLabel("Title").fill(title);
  await page.getByLabel("Date and time").fill("2026-08-20T09:30");
  await page.getByLabel("Provider (optional)").fill("Dr. E2E");
  await page.getByLabel("Tags").fill("e2e");
  await page.getByRole("button", { name: "Create record" }).click();

  // The detail page shows the record with its provenance.
  await expect(page.getByRole("heading", { name: title })).toBeVisible();
  await expect(page.getByText("Self-entered").first()).toBeVisible();
  await expect(page.getByText("Dr. E2E").first()).toBeVisible();

  // It appears on the timeline and is findable via search.
  await page.getByRole("navigation").getByRole("link", { name: "Timeline" }).click();
  await page.getByLabel("Search records").fill(title);
  await expect(page.getByTestId("timeline-item")).toHaveCount(1);
  await expect(page.getByTestId("timeline-item")).toContainText(title);

  // Delete moves it to the trash.
  await page.getByTestId("timeline-item").click();
  await page.getByRole("button", { name: "Delete", exact: true }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Move to trash" }).click();
  await expect(page).toHaveURL(/\/trash$/);
  await expect(page.getByRole("link", { name: title })).toBeVisible();

  // It is gone from the active timeline while in the trash.
  await page.getByRole("navigation").getByRole("link", { name: "Timeline" }).click();
  await page.getByLabel("Search records").fill(title);
  await expect(page.getByTestId("timeline-item")).toHaveCount(0);

  // Restore it from the trash.
  await page.getByRole("navigation").getByRole("link", { name: "Trash" }).click();
  await page.getByRole("button", { name: "Restore" }).click();
  await page.getByRole("navigation").getByRole("link", { name: "Timeline" }).click();
  await page.getByLabel("Search records").fill(title);
  await expect(page.getByTestId("timeline-item")).toHaveCount(1);
});
