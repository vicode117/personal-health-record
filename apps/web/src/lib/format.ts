const dateFormatter = new Intl.DateTimeFormat("en-US", {
  year: "numeric",
  month: "short",
  day: "numeric",
});

const dateTimeFormatter = new Intl.DateTimeFormat("en-US", {
  year: "numeric",
  month: "short",
  day: "numeric",
  hour: "2-digit",
  minute: "2-digit",
});

export function formatDate(iso: string): string {
  return dateFormatter.format(new Date(iso));
}

export function formatDateTime(iso: string): string {
  return dateTimeFormatter.format(new Date(iso));
}

/** ISO string -> value for an <input type="datetime-local"> in the user's local time. */
export function isoToDatetimeLocal(iso: string): string {
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** datetime-local input value -> ISO string (interpreted in local time). */
export function datetimeLocalToIso(value: string): string {
  return new Date(value).toISOString();
}

/** Date-only input value -> ISO range boundary covering that local day. */
export function dateInputToRangeStart(value: string): string {
  return new Date(`${value}T00:00:00`).toISOString();
}

export function dateInputToRangeEnd(value: string): string {
  return new Date(`${value}T23:59:59`).toISOString();
}
