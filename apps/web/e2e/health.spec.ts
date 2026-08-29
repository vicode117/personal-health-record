import { expect, test } from "@playwright/test";

test("add a lab result and a medication through the health pages", async ({ page }) => {
  const marker = Date.now();

  await page.goto("/");
  await page.getByLabel("Username").fill("admin");
  await page.getByLabel("Password").fill("changeme");
  await page.getByRole("button", { name: "Sign in" }).click();
  await expect(page.getByRole("heading", { name: "Dashboard" })).toBeVisible();

  // Add a lab result with its original value, unit and reference range.
  await page.getByRole("navigation").getByRole("link", { name: "Health" }).click();
  await expect(page.getByRole("heading", { name: "Health data" })).toBeVisible();
  await page.getByRole("button", { name: "Add lab result" }).click();
  await page.getByLabel("Test name").fill(`Glucose e2e ${marker}`);
  await page.getByLabel("Date").fill("2026-08-28");
  await page.getByLabel("Value (as reported)").fill("5.7");
  await page.getByLabel("Unit").fill("mmol/L");
  await page.getByLabel("Reference range (from report)").fill("3.9-5.6 mmol/L");
  await page.getByLabel("Flag (as reported)").click();
  await page.getByRole("option", { name: "High" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Add lab result" }).click();

  const glucoseRow = page.getByTestId("lab-result-row").filter({ hasText: `Glucose e2e ${marker}` });
  await expect(glucoseRow).toBeVisible();
  await expect(glucoseRow).toContainText("5.7");
  await expect(glucoseRow).toContainText("mmol/L");
  await expect(glucoseRow).toContainText("Reference range (from report): 3.9-5.6 mmol/L");
  await expect(glucoseRow).toContainText("High");

  // The flag comes from the report, not from a threshold: a high value without a flag stays unlabelled.
  await page.getByRole("button", { name: "Add lab result" }).click();
  await page.getByLabel("Test name").fill(`Creatinine e2e ${marker}`);
  await page.getByLabel("Date").fill("2026-08-28");
  await page.getByLabel("Value (as reported)").fill("400");
  await page.getByRole("dialog").getByRole("button", { name: "Add lab result" }).click();

  const creatinineRow = page.getByTestId("lab-result-row").filter({ hasText: `Creatinine e2e ${marker}` });
  await expect(creatinineRow).toBeVisible();
  await expect(creatinineRow).toContainText("Not reported");

  // Add a current medication.
  await page.getByRole("link", { name: "Medications" }).click();
  await page.getByRole("button", { name: "Add medication" }).click();
  await page.getByLabel("Name").fill(`Amlodipine e2e ${marker}`);
  await page.getByLabel("Dose (as prescribed)").fill("5 mg");
  await page.getByLabel("Frequency").fill("once daily");
  await page.getByRole("dialog").getByRole("button", { name: "Add medication" }).click();

  const medication = page.getByTestId("medication-name").filter({ hasText: `Amlodipine e2e ${marker}` });
  await expect(medication).toBeVisible();
  await expect(page.getByRole("heading", { name: "Current" })).toBeVisible();

  // Condition and allergy round-trip.
  await page.getByRole("link", { name: "Conditions" }).click();
  await page.getByRole("button", { name: "Add condition" }).click();
  await page.getByLabel("Name").fill(`Hypertension e2e ${marker}`);
  await page.getByRole("dialog").getByRole("button", { name: "Add condition" }).click();
  await expect(page.getByTestId("condition-name").filter({ hasText: `Hypertension e2e ${marker}` })).toBeVisible();

  await page.getByRole("link", { name: "Allergies" }).click();
  await page.getByRole("button", { name: "Add allergy" }).click();
  await page.getByLabel("Substance").fill(`Penicillin e2e ${marker}`);
  await page.getByLabel("Reaction").fill("rash, hives");
  await page.getByRole("dialog").getByRole("button", { name: "Add allergy" }).click();
  await expect(page.getByTestId("allergy-substance").filter({ hasText: `Penicillin e2e ${marker}` })).toBeVisible();
});
