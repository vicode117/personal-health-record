import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { FileX2 } from "lucide-react";
import { useState } from "react";
import { useSearchParams } from "react-router";

import {
  DOCUMENT_TYPES,
  documentTypeLabels,
  documentsListOptions,
  type DocumentDto,
  type DocumentFilters,
  type DocumentType,
} from "@/api/queries";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { DeleteDocumentDialog, DocumentRow, EditDocumentDialog } from "@/components/documents/DocumentDialogs";
import { UploadDocumentDialog } from "@/components/documents/UploadDocumentDialog";

function parseType(value: string | null): DocumentType | undefined {
  return DOCUMENT_TYPES.find((type) => type === value);
}

export function DocumentsPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [editTarget, setEditTarget] = useState<DocumentDto | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<DocumentDto | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);

  const status = searchParams.get("status") === "Deleted" ? "Deleted" : searchParams.get("status") === "All" ? "All" : "Active";
  const filters: DocumentFilters = {
    q: searchParams.get("q") || undefined,
    documentType: parseType(searchParams.get("type")),
    status,
  };

  const documentsQuery = useQuery({ ...documentsListOptions(filters), placeholderData: keepPreviousData });
  const items = documentsQuery.data?.items ?? [];

  return (
    <div>
      <div className="mb-4 flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-xl font-semibold">Documents</h1>
          <p className="text-sm text-muted-foreground">
            Original reports and scans. Files are stored unchanged — the originals are authoritative.
          </p>
        </div>
        <UploadDocumentDialog triggerLabel="Upload document" />
      </div>

      <Card className="mb-6">
        <CardContent className="grid gap-3 p-4 sm:grid-cols-2 lg:grid-cols-4">
          <Input
            type="search"
            aria-label="Search documents"
            placeholder="Search file name, description…"
            value={searchParams.get("q") ?? ""}
            onChange={(event) =>
              setSearchParams(
                (prev) => {
                  const next = new URLSearchParams(prev);
                  if (event.target.value) next.set("q", event.target.value);
                  else next.delete("q");
                  return next;
                },
                { replace: true },
              )
            }
          />
          <Select
            value={searchParams.get("type") ?? "all"}
            onValueChange={(value) =>
              setSearchParams((prev) => {
                const next = new URLSearchParams(prev);
                if (value === "all") next.delete("type");
                else next.set("type", value);
                return next;
              })
            }
          >
            <SelectTrigger aria-label="Filter by document type">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="all">All types</SelectItem>
              {DOCUMENT_TYPES.map((type) => (
                <SelectItem key={type} value={type}>
                  {documentTypeLabels[type]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Select
            value={status}
            onValueChange={(value) =>
              setSearchParams((prev) => {
                const next = new URLSearchParams(prev);
                if (value === "Active") next.delete("status");
                else next.set("status", value);
                return next;
              })
            }
          >
            <SelectTrigger aria-label="Filter by status">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="Active">Active</SelectItem>
              <SelectItem value="Deleted">Deleted</SelectItem>
              <SelectItem value="All">All</SelectItem>
            </SelectContent>
          </Select>
        </CardContent>
      </Card>

      {documentsQuery.isPending ? (
        <Card>
          <CardContent className="p-6 text-sm text-muted-foreground">Loading…</CardContent>
        </Card>
      ) : items.length === 0 ? (
        <Card>
          <CardContent className="flex flex-col items-center gap-3 p-10 text-center">
            <FileX2 className="size-8 text-muted-foreground" aria-hidden />
            <p className="text-sm text-muted-foreground">
              {searchParams.toString() ? "No documents match these filters." : "No documents yet."}
            </p>
          </CardContent>
        </Card>
      ) : (
        <Card>
          <CardContent className="divide-y p-4">
            {items.map((document) => (
              <div key={document.id} className="py-3 first:pt-0 last:pb-0">
                <DocumentRow
                  document={document}
                  onEdit={(doc) => {
                    setEditTarget(doc);
                    setEditOpen(true);
                  }}
                  onDelete={(doc) => {
                    setDeleteTarget(doc);
                    setDeleteOpen(true);
                  }}
                />
              </div>
            ))}
          </CardContent>
        </Card>
      )}

      <EditDocumentDialog document={editTarget} open={editOpen} onOpenChange={setEditOpen} />
      <DeleteDocumentDialog document={deleteTarget} open={deleteOpen} onOpenChange={setDeleteOpen} />
    </div>
  );
}
