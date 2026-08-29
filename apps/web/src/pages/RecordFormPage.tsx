import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { Link, useNavigate, useParams } from "react-router";
import { toast } from "sonner";

import { recordOptions, useCreateRecord, useUpdateRecord, type RecordDto } from "@/api/queries";
import { RecordForm, type RecordFormInitial } from "@/components/RecordForm";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { isoToDatetimeLocal } from "@/lib/format";

function recordToFormValues(record: RecordDto): RecordFormInitial {
  return {
    title: record.title,
    recordType: record.recordType,
    occurredAt: isoToDatetimeLocal(record.occurredAt),
    recordedAt: record.recordedAt ? isoToDatetimeLocal(record.recordedAt) : "",
    provider: record.provider ?? "",
    facility: record.facility ?? "",
    summary: record.summary ?? "",
    source: record.source,
    tags: record.tags.join(", "),
  };
}

export function RecordFormPage({ mode }: { mode: "create" | "edit" }) {
  const { id = "" } = useParams<{ id: string }>();
  const navigate = useNavigate();

  const recordQuery = useQuery({ ...recordOptions(id), enabled: mode === "edit" });
  const createRecord = useCreateRecord();
  const updateRecord = useUpdateRecord(id);

  if (mode === "edit" && recordQuery.isPending) {
    return <p className="py-10 text-center text-sm text-muted-foreground">Loading…</p>;
  }

  if (mode === "edit" && recordQuery.isError) {
    return (
      <Card>
        <CardContent className="p-10 text-center text-sm text-muted-foreground">
          Failed to load this record for editing.
        </CardContent>
      </Card>
    );
  }

  const backTo = mode === "edit" ? `/records/${id}` : "/";
  const editing = mode === "edit" ? recordQuery.data : undefined;

  return (
    <div className="mx-auto max-w-2xl">
      <Button variant="ghost" size="sm" asChild className="mb-2 -ml-2">
        <Link to={backTo}>
          <ArrowLeft aria-hidden />
          {mode === "edit" ? "Record" : "Timeline"}
        </Link>
      </Button>
      <h1 className="mb-1 text-xl font-semibold">{mode === "create" ? "New record" : "Edit record"}</h1>
      <p className="mb-6 text-sm text-muted-foreground">
        {mode === "create"
          ? "Add something that happened: a visit, a test, a medication change."
          : "Update the details of this record."}
      </p>

      <RecordForm
        initial={editing ? recordToFormValues(editing) : undefined}
        submitLabel={mode === "create" ? "Create record" : "Save changes"}
        pending={createRecord.isPending || updateRecord.isPending}
        onSubmit={async (payload) => {
          try {
            if (mode === "create") {
              const created = await createRecord.mutateAsync(payload);
              toast.success("Record created.");
              navigate(`/records/${created.id}`);
            } else {
              await updateRecord.mutateAsync(payload);
              toast.success("Record updated.");
              navigate(backTo);
            }
          } catch (error) {
            toast.error(error instanceof Error ? error.message : "Something went wrong.");
          }
        }}
      />
    </div>
  );
}
