import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { fireEvent } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

import { RecordForm, formValuesToPayload, splitTags } from "./RecordForm";

describe("splitTags", () => {
  it("splits, trims and drops empty tags", () => {
    expect(splitTags(" blood , annual ,, checkup ")).toEqual(["blood", "annual", "checkup"]);
  });
});

describe("formValuesToPayload", () => {
  it("converts datetimes to ISO and empty strings to null", () => {
    const payload = formValuesToPayload({
      title: "Blood test",
      recordType: "LabResult",
      occurredAt: "2026-08-28T10:00",
      recordedAt: "",
      provider: "Dr. Chen",
      facility: "",
      summary: "",
      source: "SelfEntered",
      tags: "blood, annual",
    });

    expect(payload.occurredAt).toBe(new Date("2026-08-28T10:00").toISOString());
    expect(payload.recordedAt).toBeNull();
    expect(payload.provider).toBe("Dr. Chen");
    expect(payload.facility).toBeNull();
    expect(payload.tags).toEqual(["blood", "annual"]);
  });
});

describe("RecordForm", () => {
  it("shows validation errors when submitting empty", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn();
    render(<RecordForm submitLabel="Create record" onSubmit={onSubmit} />);

    await user.click(screen.getByRole("button", { name: "Create record" }));

    expect(await screen.findByText("Title is required.")).toBeInTheDocument();
    expect(screen.getByText("Date is required.")).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("submits a normalized payload for a valid record", async () => {
    const user = userEvent.setup();
    const onSubmit = vi.fn();
    render(<RecordForm submitLabel="Create record" onSubmit={onSubmit} />);

    await user.type(screen.getByLabelText("Title"), "Blood test");
    await user.type(screen.getByLabelText("Provider (optional)"), "Dr. Chen");
    await user.type(screen.getByLabelText("Tags"), "blood, annual");

    // datetime-local inputs don't accept per-character typing; set the value as a change event.
    fireEvent.change(screen.getByLabelText("Date and time"), { target: { value: "2026-08-28T10:00" } });

    await user.click(screen.getByRole("button", { name: "Create record" }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1));
    const payload = onSubmit.mock.calls[0]?.[0];
    expect(payload?.title).toBe("Blood test");
    expect(payload?.provider).toBe("Dr. Chen");
    expect(payload?.tags).toEqual(["blood", "annual"]);
    expect(payload?.recordType).toBe("Encounter");
    expect(payload?.occurredAt).toBe(new Date("2026-08-28T10:00").toISOString());
  });
});
