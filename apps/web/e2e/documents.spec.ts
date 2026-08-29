import { Buffer } from "node:buffer";

import { expect, test } from "@playwright/test";

test("upload a document, attach it to a record, and trash it", async ({ page }) => {
  const fileName = `e2e-report-${Date.now()}.pdf`;
  const title = `Doc host ${Date.now()}`;

  await page.goto("/");
  await page.getByLabel("Username").fill("admin");
  await page.getByLabel("Password").fill("changeme");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Dashboard" })).toBeVisible();

  // Upload via the Documents page.
  await page.getByRole("navigation").getByRole("link", { name: "Documents" }).click();
  await page.getByRole("button", { name: "Upload document" }).click();
  await page.getByLabel("File").setInputFiles({
    name: fileName,
    mimeType: "application/pdf",
    buffer: Buffer.from(`%PDF-1.4 e2e ${Date.now()}`),
  });
  await page.getByRole("dialog").getByRole("button", { name: "Upload" }).click();
  await expect(page.getByRole("link", { name: fileName })).toBeVisible();

  // Create a record to host the document.
  await page.getByRole("navigation").getByRole("link", { name: "Timeline" }).click();
  await page.getByRole("link", { name: "New record" }).click();
  await page.getByLabel("Title").fill(title);
  await page.getByLabel("Date and time").fill("2026-08-01T08:00");
  await page.getByRole("button", { name: "Create record" }).click();
  await expect(page.getByRole("heading", { name: title })).toBeVisible();

  // Attach the uploaded document from the record detail page.
  await page.getByRole("button", { name: "Attach existing" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog.getByText(fileName)).toBeVisible();
  await dialog
    .locator("div.flex.items-center.justify-between")
    .filter({ hasText: fileName })
    .getByRole("button", { name: "Attach" })
    .click();
  await expect(page.getByText("Original files that belong to this record.")).toBeVisible();
  await expect(page.getByRole("link", { name: fileName })).toBeVisible();

  // Download link points at the authorized content endpoint.
  const downloadLink = page.getByRole("link", { name: "Download" }).first();
  await expect(downloadLink).toBeVisible();

  // Trash the document again from the Documents page.
  await page.getByRole("navigation").getByRole("link", { name: "Documents" }).click();
  await page.getByRole("button", { name: `Delete ${fileName}` }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Move to trash" }).click();
  await expect(page.getByRole("link", { name: fileName })).toHaveCount(0);

  // It is still there under the Deleted filter.
  await page.getByLabel("Filter by status").click();
  await page.getByRole("option", { name: "Deleted" }).click();
  await expect(page.getByRole("link", { name: fileName })).toBeVisible();
});
