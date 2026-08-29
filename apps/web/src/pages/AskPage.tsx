import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Brain, Database, Link2, Send } from "lucide-react";
import { useRef, useState } from "react";
import { Link } from "react-router";
import { toast } from "sonner";

import { askStatusOptions, useReindex, type AskSource } from "@/api/ask";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Textarea } from "@/components/ui/textarea";
import { cn } from "@/lib/utils";

const sourceKindLabels: Record<string, string> = {
  record: "Record",
  lab_result: "Lab result",
  medication: "Medication",
  condition: "Condition",
  allergy: "Allergy",
};

function sourceHref(source: AskSource): string | null {
  if (source.documentId) return `/api/documents/${source.documentId}/content`;
  if (source.recordId) return `/records/${source.recordId}`;
  return null;
}

export function AskPage() {
  const statusQuery = useQuery(askStatusOptions());
  const queryClient = useQueryClient();
  const reindex = useReindex();
  const [reindexing, setReindexing] = useState(false);
  const [question, setQuestion] = useState("");
  const [answer, setAnswer] = useState("");
  const [sources, setSources] = useState<AskSource[]>([]);
  const [streaming, setStreaming] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const abortRef = useRef<AbortController | null>(null);

  const status = statusQuery.data;
  const enabled = status?.aiEnabled ?? false;
  const indexed = status?.indexedChunks ?? 0;

  const rebuild = async () => {
    setReindexing(true);
    try {
      const chunks = await reindex();
      toast.success(`Index rebuilt: ${chunks} entries.`);
      void queryClient.invalidateQueries({ queryKey: ["ask", "status"] });
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Reindex failed.");
    } finally {
      setReindexing(false);
    }
  };

  const ask = async () => {
    if (!question.trim() || streaming) return;
    setStreaming(true);
    setAnswer("");
    setSources([]);
    setError(null);
    const controller = new AbortController();
    abortRef.current = controller;

    try {
      const { askStream } = await import("@/api/ask");
      for await (const event of askStream(question, controller.signal)) {
        if (event.type === "delta") setAnswer((prev) => prev + event.text);
        else if (event.type === "sources") setSources(event.sources);
        else if (event.type === "error") setError(event.message);
        else if (event.type === "done") break;
      }
    } catch (requestError) {
      if (!controller.signal.aborted) {
        setError(requestError instanceof Error ? requestError.message : "Ask failed.");
      }
    } finally {
      setStreaming(false);
      abortRef.current = null;
    }
  };

  return (
    <div className="mx-auto max-w-3xl">
      <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold">Ask my records</h1>
          <p className="text-sm text-muted-foreground">
            Answers come only from your own confirmed records, with links to the sources.
          </p>
        </div>
        <Button variant="outline" size="sm" onClick={() => void rebuild()} disabled={!enabled || reindexing}>
          <Database aria-hidden />
          {reindexing ? "Rebuilding…" : "Rebuild index"}
        </Button>
      </div>

      <Card className="mb-4">
        <CardContent className="p-4">
          <div className="flex items-center gap-2 text-sm">
            {enabled ? (
              <Badge variant="secondary">
                <Brain className="size-3" aria-hidden />
                AI configured
              </Badge>
            ) : (
              <Badge variant="muted">AI not configured</Badge>
            )}
            <span className="text-muted-foreground">
              {indexed} indexed {indexed === 1 ? "entry" : "entries"}
            </span>
          </div>
          {!enabled ? (
            <p className="mt-2 text-xs text-muted-foreground">
              Set <code>Ai__BaseUrl</code> and <code>Ai__ApiKey</code> (OpenAI-compatible) to enable Ask and extraction.
            </p>
          ) : null}
        </CardContent>
      </Card>

      <Card className="mb-4">
        <CardContent className="p-4">
          <form
            className="flex flex-col gap-3 sm:flex-row sm:items-end"
            onSubmit={(event) => {
              event.preventDefault();
              void ask();
            }}
          >
            <Textarea
              aria-label="Question"
              placeholder="e.g. How has my glucose changed this year?"
              value={question}
              onChange={(event) => setQuestion(event.target.value)}
              rows={2}
              className="flex-1"
            />
            <Button type="submit" disabled={streaming || !question.trim()}>
              <Send aria-hidden />
              {streaming ? "Thinking…" : "Ask"}
            </Button>
          </form>
        </CardContent>
      </Card>

      {answer || streaming || error ? (
        <Card className={cn("mb-4", error && "border-destructive/40")}>
          <CardContent className="p-4">
            {error ? (
              <p className="text-sm text-destructive">{error}</p>
            ) : (
              <p className="whitespace-pre-wrap text-sm leading-relaxed">
                {answer}
                {streaming ? <span className="animate-pulse">▍</span> : null}
              </p>
            )}
          </CardContent>
        </Card>
      ) : null}

      {sources.length > 0 ? (
        <Card>
          <CardContent className="p-4">
            <h2 className="mb-2 text-sm font-medium text-muted-foreground">Sources</h2>
            <ul className="space-y-2">
              {sources.map((source, index) => {
                const href = sourceHref(source);
                return (
                  <li key={`${source.kind}-${source.refId}`} className="flex items-start gap-2 text-sm">
                    <span className="text-muted-foreground">[{index + 1}]</span>
                    <Badge variant="outline">{sourceKindLabels[source.kind] ?? source.kind}</Badge>
                    <span className="min-w-0 flex-1">
                      {href ? (
                        <a href={href} target="_blank" rel="noreferrer" className="font-medium hover:underline">
                          {source.label}
                        </a>
                      ) : (
                        <span className="font-medium">{source.label}</span>
                      )}
                      <span className="block truncate text-xs text-muted-foreground">{source.snippet}</span>
                    </span>
                    {source.recordId ? (
                      <Link to={`/records/${source.recordId}`} className="shrink-0 text-xs text-muted-foreground hover:underline">
                        <Link2 className="inline size-3" aria-hidden /> record
                      </Link>
                    ) : null}
                  </li>
                );
              })}
            </ul>
          </CardContent>
        </Card>
      ) : null}
    </div>
  );
}
