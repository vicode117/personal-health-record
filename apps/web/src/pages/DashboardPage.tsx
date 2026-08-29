import { queryOptions, useQuery } from "@tanstack/react-query";
import { FileText, FlaskConical, Pill, Plus, Sparkles, Stethoscope } from "lucide-react";
import { Link } from "react-router";

import { extractionCandidatesOptions } from "@/api/extraction";
import { medicationsListOptions } from "@/api/healthData";
import { documentsListOptions, recordsListOptions } from "@/api/queries";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { formatDate, formatDateTime } from "@/lib/format";

type LabRow = { id: string; testName: string; value: string; unit: string | null; observedAt: string };

function dashboardLabsOptions() {
  return queryOptions({
    queryKey: ["lab-results", "dashboard"],
    queryFn: async ({ signal }) => {
      const response = await fetch("/api/lab-results?pageSize=5", { signal, credentials: "same-origin" });
      if (!response.ok) throw new Error(`Failed to load lab results (${response.status})`);
      const page = (await response.json()) as { items: LabRow[]; total: number };
      return page;
    },
  });
}

function SectionCard({
  title,
  icon,
  moreHref,
  moreLabel,
  children,
}: {
  title: string;
  icon: React.ReactNode;
  moreHref: string;
  moreLabel: string;
  children: React.ReactNode;
}) {
  return (
    <Card>
      <CardHeader className="flex flex-row items-center justify-between space-y-0 pb-2">
        <CardTitle className="flex items-center gap-2 text-sm font-medium text-muted-foreground">
          {icon}
          {title}
        </CardTitle>
        <Link to={moreHref} className="text-xs text-primary hover:underline">
          {moreLabel}
        </Link>
      </CardHeader>
      <CardContent>{children}</CardContent>
    </Card>
  );
}

function Empty({ text }: { text: string }) {
  return <p className="text-sm text-muted-foreground">{text}</p>;
}

export function DashboardPage() {
  const recordsQuery = useQuery(recordsListOptions({}));
  const medicationsQuery = useQuery(medicationsListOptions({ active: true }));
  const labsQuery = useQuery(dashboardLabsOptions());
  const documentsQuery = useQuery(documentsListOptions({}));
  const reviewQuery = useQuery(extractionCandidatesOptions("Pending"));

  const records = (recordsQuery.data?.items ?? []).slice(0, 5);
  const activeMedications = (medicationsQuery.data?.items ?? []).slice(0, 5);
  const labs = (labsQuery.data?.items ?? []).slice(0, 5);
  const documents = (documentsQuery.data?.items ?? []).slice(0, 5);
  const pendingReview = reviewQuery.data?.total ?? 0;

  return (
    <div>
      <div className="mb-6 flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-xl font-semibold">Dashboard</h1>
          <p className="text-sm text-muted-foreground">Your health information at a glance.</p>
        </div>
        <div className="flex gap-2">
          <Button asChild>
            <Link to="/records/new">
              <Plus aria-hidden />
              New record
            </Link>
          </Button>
          <Button asChild variant="outline">
            <Link to="/ask">
              <Sparkles aria-hidden />
              Ask my records
            </Link>
          </Button>
        </div>
      </div>

      {pendingReview > 0 ? (
        <Card className="mb-6 border-primary/40">
          <CardContent className="flex flex-wrap items-center justify-between gap-3 p-4">
            <div className="flex items-center gap-3">
              <Sparkles className="size-5 text-primary" aria-hidden />
              <div>
                <p className="text-sm font-medium">
                  {pendingReview} AI {pendingReview === 1 ? "candidate" : "candidates"} waiting for review
                </p>
                <p className="text-xs text-muted-foreground">Nothing enters your records until you confirm it.</p>
              </div>
            </div>
            <Button asChild size="sm" variant="outline">
              <Link to="/review">Review now</Link>
            </Button>
          </CardContent>
        </Card>
      ) : null}

      <div className="grid gap-4 lg:grid-cols-2">
        <SectionCard
          title="Recent records"
          icon={<Stethoscope className="size-4" aria-hidden />}
          moreHref="/timeline"
          moreLabel="Timeline"
        >
          {recordsQuery.isPending ? (
            <Empty text="Loading…" />
          ) : records.length === 0 ? (
            <Empty text="No records yet." />
          ) : (
            <ul className="space-y-2">
              {records.map((record) => (
                <li key={record.id} className="text-sm">
                  <Link to={`/records/${record.id}`} className="font-medium hover:underline">
                    {record.title}
                  </Link>
                  <span className="ml-2 text-xs text-muted-foreground">{formatDate(record.occurredAt)}</span>
                </li>
              ))}
            </ul>
          )}
        </SectionCard>

        <SectionCard
          title="Current medications"
          icon={<Pill className="size-4" aria-hidden />}
          moreHref="/health/medications"
          moreLabel="All medications"
        >
          {medicationsQuery.isPending ? (
            <Empty text="Loading…" />
          ) : activeMedications.length === 0 ? (
            <Empty text="No current medications." />
          ) : (
            <ul className="space-y-2">
              {activeMedications.map((medication) => (
                <li key={medication.id} className="text-sm">
                  <span className="font-medium">{medication.name}</span>
                  {medication.dose ? <span className="ml-2 text-muted-foreground">{medication.dose}</span> : null}
                  {medication.frequency ? (
                    <span className="ml-1 text-muted-foreground">· {medication.frequency}</span>
                  ) : null}
                </li>
              ))}
            </ul>
          )}
        </SectionCard>

        <SectionCard
          title="Recent lab results"
          icon={<FlaskConical className="size-4" aria-hidden />}
          moreHref="/health/labs"
          moreLabel="All lab results"
        >
          {labsQuery.isPending ? (
            <Empty text="Loading…" />
          ) : labs.length === 0 ? (
            <Empty text="No lab results yet." />
          ) : (
            <ul className="space-y-2">
              {labs.map((lab) => (
                <li key={lab.id} className="text-sm">
                  <span className="font-medium">{lab.testName}</span>
                  <span className="ml-2 font-mono" style={{ fontVariantNumeric: "tabular-nums" }}>
                    {lab.value}
                    {lab.unit ? ` ${lab.unit}` : ""}
                  </span>
                  <span className="ml-2 text-xs text-muted-foreground">{formatDate(lab.observedAt)}</span>
                </li>
              ))}
            </ul>
          )}
        </SectionCard>

        <SectionCard
          title="Recent documents"
          icon={<FileText className="size-4" aria-hidden />}
          moreHref="/documents"
          moreLabel="All documents"
        >
          {documentsQuery.isPending ? (
            <Empty text="Loading…" />
          ) : documents.length === 0 ? (
            <Empty text="No documents yet." />
          ) : (
            <ul className="space-y-2">
              {documents.map((document) => (
                <li key={document.id} className="text-sm">
                  <a
                    href={`/api/documents/${document.id}/content`}
                    download={document.originalFileName}
                    className="font-medium hover:underline"
                  >
                    {document.originalFileName}
                  </a>
                  <span className="ml-2 text-xs text-muted-foreground">{formatDateTime(document.uploadedAt)}</span>
                </li>
              ))}
            </ul>
          )}
        </SectionCard>
      </div>
    </div>
  );
}
