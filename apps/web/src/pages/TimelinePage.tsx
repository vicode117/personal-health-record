import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Plus, SearchX } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router";

import {
  PAGE_SIZE,
  RECORD_TYPES,
  recordSourceLabels,
  recordTypeLabels,
  recordsListOptions,
  tagsOptions,
  type RecordDto,
  type RecordFilters,
  type RecordType,
} from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { dateInputToRangeEnd, dateInputToRangeStart, formatDate } from "@/lib/format";

function setParam(current: URLSearchParams, key: string, value: string | null): URLSearchParams {
  const next = new URLSearchParams(current);
  if (value) {
    next.set(key, value);
  } else {
    next.delete(key);
  }
  return next;
}

function parseType(value: string | null): RecordType | undefined {
  return RECORD_TYPES.find((type) => type === value);
}

function groupByDate(items: RecordDto[]): { date: string; records: RecordDto[] }[] {
  const groups: { date: string; records: RecordDto[] }[] = [];
  for (const record of items) {
    const date = formatDate(record.occurredAt);
    const last = groups.at(-1);
    if (last && last.date === date) {
      last.records.push(record);
    } else {
      groups.push({ date, records: [record] });
    }
  }
  return groups;
}

function TimelineItem({ record }: { record: RecordDto }) {
  return (
    <Card className="transition-colors hover:border-primary/40">
      <CardContent className="flex items-start justify-between gap-4 p-4">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <Badge variant="accent">{recordTypeLabels[record.recordType]}</Badge>
            {record.source !== "SelfEntered" ? (
              <Badge variant="muted">{recordSourceLabels[record.source]}</Badge>
            ) : null}
          </div>
          <Link
            to={`/records/${record.id}`}
            data-testid="timeline-item"
            className="mt-1 block truncate font-medium hover:underline"
          >
            {record.title}
          </Link>
          {record.provider || record.facility ? (
            <p className="mt-0.5 text-sm text-muted-foreground">
              {[record.provider, record.facility].filter(Boolean).join(" · ")}
            </p>
          ) : null}
          {record.summary ? (
            <p className="mt-1 line-clamp-2 text-sm text-muted-foreground">{record.summary}</p>
          ) : null}
        </div>
        {record.tags.length > 0 ? (
          <div className="hidden max-w-40 flex-wrap justify-end gap-1 sm:flex">
            {record.tags.map((tag) => (
              <Badge key={tag} variant="secondary">
                #{tag}
              </Badge>
            ))}
          </div>
        ) : null}
      </CardContent>
    </Card>
  );
}

export function TimelinePage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [searchInput, setSearchInput] = useState(searchParams.get("q") ?? "");

  // Debounce the search box into the ?q= URL parameter so timeline links are shareable.
  useEffect(() => {
    const timer = setTimeout(() => {
      if (searchInput !== (searchParams.get("q") ?? "")) {
        setSearchParams((prev) => setParam(setParam(prev, "q", searchInput || null), "page", null), {
          replace: true,
        });
      }
    }, 300);
    return () => clearTimeout(timer);
  }, [searchInput, searchParams, setSearchParams]);

  const page = Math.max(Number(searchParams.get("page") ?? "1") || 1, 1);

  const filters: RecordFilters = useMemo(() => {
    const from = searchParams.get("from");
    const to = searchParams.get("to");
    return {
      q: searchParams.get("q") || undefined,
      type: parseType(searchParams.get("type")),
      tag: searchParams.get("tag") || undefined,
      provider: searchParams.get("provider") || undefined,
      facility: searchParams.get("facility") || undefined,
      from: from ? dateInputToRangeStart(from) : undefined,
      to: to ? dateInputToRangeEnd(to) : undefined,
      page,
    };
  }, [searchParams, page]);

  const recordsQuery = useQuery({ ...recordsListOptions(filters), placeholderData: keepPreviousData });
  const tagsQuery = useQuery(tagsOptions());

  const hasActiveFilters = ["type", "tag", "from", "to", "provider", "facility", "q"].some((key) =>
    searchParams.has(key),
  );

  const goToPage = (next: number) => {
    setSearchParams((prev) => setParam(prev, "page", next === 1 ? null : String(next)));
  };

  const items = recordsQuery.data?.items ?? [];

  return (
    <div>
      <div className="mb-4 flex items-start justify-between gap-4">
        <div>
          <h1 className="text-xl font-semibold">Timeline</h1>
          <p className="text-sm text-muted-foreground">Your health history, newest first.</p>
        </div>
        <Button asChild>
          <Link to="/records/new">
            <Plus aria-hidden />
            New record
          </Link>
        </Button>
      </div>

      <Card className="mb-6">
        <CardContent className="grid gap-3 p-4 sm:grid-cols-2 lg:grid-cols-4">
          <div className="sm:col-span-2">
            <Input
              type="search"
              aria-label="Search records"
              placeholder="Search title, summary, provider, facility, tags…"
              value={searchInput}
              onChange={(event) => setSearchInput(event.target.value)}
            />
          </div>
          <Select
            value={searchParams.get("type") ?? "all"}
            onValueChange={(value) => setSearchParams((prev) => setParam(setParam(prev, "type", value === "all" ? null : value), "page", null))}
          >
            <SelectTrigger aria-label="Filter by record type">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">All types</SelectItem>
              {RECORD_TYPES.map((type) => (
                <SelectItem key={type} value={type}>
                  {recordTypeLabels[type]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Select
            value={searchParams.get("tag") ?? "all"}
            onValueChange={(value) => setSearchParams((prev) => setParam(setParam(prev, "tag", value === "all" ? null : value), "page", null))}
          >
            <SelectTrigger aria-label="Filter by tag">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">All tags</SelectItem>
              {(tagsQuery.data ?? []).map((tag) => (
                <SelectItem key={tag.id} value={tag.id}>
                  #{tag.name} ({tag.recordCount})
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Input
            type="date"
            aria-label="From date"
            value={searchParams.get("from") ?? ""}
            max="9999-12-31"
            onChange={(event) => setSearchParams((prev) => setParam(setParam(prev, "from", event.target.value || null), "page", null))}
          />
          <Input
            type="date"
            aria-label="To date"
            value={searchParams.get("to") ?? ""}
            max="9999-12-31"
            onChange={(event) => setSearchParams((prev) => setParam(setParam(prev, "to", event.target.value || null), "page", null))}
          />
          <Input
            aria-label="Provider"
            placeholder="Provider"
            value={searchParams.get("provider") ?? ""}
            onChange={(event) => setSearchParams((prev) => setParam(setParam(prev, "provider", event.target.value || null), "page", null))}
          />
          <Input
            aria-label="Facility"
            placeholder="Facility"
            value={searchParams.get("facility") ?? ""}
            onChange={(event) => setSearchParams((prev) => setParam(setParam(prev, "facility", event.target.value || null), "page", null))}
          />
        </CardContent>
      </Card>

      {recordsQuery.isPending ? (
        <div className="space-y-3">
          {[0, 1, 2].map((i) => (
            <Card key={i}>
              <CardContent className="p-4">
                <div className="h-12 animate-pulse rounded bg-muted" />
              </CardContent>
            </Card>
          ))}
        </div>
      ) : recordsQuery.isError ? (
        <Card>
          <CardContent className="p-6 text-sm text-destructive">
            {recordsQuery.error instanceof Error ? recordsQuery.error.message : "Failed to load records."}
          </CardContent>
        </Card>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="flex flex-col items-center gap-3 p-10 text-center">
            <SearchX className="size-8 text-muted-foreground" aria-hidden />
            {hasActiveFilters ? (
              <>
                <p className="text-sm text-muted-foreground">No records match these filters.</p>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => {
                    setSearchParams((prev) => {
                      const next = new URLSearchParams(prev);
                      for (const key of ["q", "type", "tag", "from", "to", "provider", "facility", "page"]) {
                        next.delete(key);
                      }
                      return next;
                    });
                    setSearchInput("");
                  }}
                >
                  Clear filters
                </Button>
              </>
            ) : (
              <>
                <p className="text-sm text-muted-foreground">No records yet.</p>
                <Button asChild variant="outline" size="sm">
                  <Link to="/records/new">Add your first record</Link>
                </Button>
              </>
            )}
          </CardContent>
        </Card>
      ) : (
        <div className="space-y-5">
          {groupByDate(items).map((group) => (
            <div key={group.date}>
              <h2 className="mb-2 text-sm font-medium text-muted-foreground">{group.date}</h2>
              <div className="space-y-3">
                {group.records.map((record) => (
                  <TimelineItem key={record.id} record={record} />
                ))}
              </div>
            </div>
          ))}
        </div>
      )}

      {recordsQuery.data && recordsQuery.data.total > PAGE_SIZE ? (
        <div className="mt-6 flex items-center justify-between">
          <p className="text-sm text-muted-foreground">
            {recordsQuery.data.total} record{recordsQuery.data.total === 1 ? "" : "s"}
          </p>
          <div className="flex gap-2">
            <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => goToPage(page - 1)}>
              Previous
            </Button>
            <Button
              variant="outline"
              size="sm"
              disabled={page * PAGE_SIZE >= recordsQuery.data.total}
              onClick={() => goToPage(page + 1)}
            >
              Next
            </Button>
          </div>
        </div>
      ) : null}
    </div>
  );
}
