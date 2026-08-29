import { describe, expect, it } from "vitest";

import {
  dateInputToRangeEnd,
  dateInputToRangeStart,
  formatBytes,
  formatDate,
  formatDateTime,
  isoToDatetimeLocal,
} from "./format";

describe("formatBytes", () => {
  it("formats bytes and larger units", () => {
    expect(formatBytes(18)).toBe("18 B");
    expect(formatBytes(2048)).toBe("2.0 KB");
    expect(formatBytes(5 * 1024 * 1024)).toBe("5.0 MB");
    expect(formatBytes(3 * 1024 * 1024 * 1024)).toBe("3.0 GB");
  });
});

describe("formatDate", () => {
  it("formats an ISO timestamp as a short date", () => {
    expect(formatDate("2026-08-28T02:00:00Z")).toBe("Aug 28, 2026");
  });
});

describe("formatDateTime", () => {
  it("formats an ISO timestamp as a short date and time", () => {
    expect(formatDateTime("2026-08-28T02:30:00Z")).toBe("Aug 28, 2026, 02:30 AM");
  });
});

describe("isoToDatetimeLocal", () => {
  it("converts ISO to a datetime-local input value (UTC in tests)", () => {
    expect(isoToDatetimeLocal("2026-08-28T02:05:00Z")).toBe("2026-08-28T02:05");
  });
});

describe("date input range conversion", () => {
  it("expands a date-only value to the full local day", () => {
    const start = dateInputToRangeStart("2026-08-28");
    const end = dateInputToRangeEnd("2026-08-28");
    expect(new Date(start).toISOString()).toBe("2026-08-28T00:00:00.000Z");
    expect(new Date(end).toISOString()).toBe("2026-08-28T23:59:59.000Z");
  });
});
