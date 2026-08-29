import { zodResolver } from "@hookform/resolvers/zod";
import { useForm } from "react-hook-form";
import { z } from "zod";

import {
  RECORD_SOURCES,
  RECORD_TYPES,
  recordSourceLabels,
  recordTypeLabels,
  type RecordInput,
  type RecordSource,
  type RecordType,
} from "@/api/queries";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { datetimeLocalToIso } from "@/lib/format";

export const MAX_TAGS = 20;
export const MAX_TAG_LENGTH = 50;

const MAX_FUTURE_SKEW_MS = 24 * 60 * 60 * 1000;

export function splitTags(value: string): string[] {
  return value
    .split(",")
    .map((tag) => tag.trim())
    .filter((tag) => tag.length > 0);
}

const recordFormSchema = z.object({
  title: z
    .string()
    .trim()
    .min(1, "Title is required.")
    .max(200, "Title must be at most 200 characters."),
  recordType: z.enum(RECORD_TYPES),
  occurredAt: z
    .string()
    .min(1, "Date is required.")
    .refine(
      (value) => !Number.isNaN(new Date(value).getTime()) && new Date(value).getTime() <= Date.now() + MAX_FUTURE_SKEW_MS,
      "Date cannot be in the future.",
    ),
  recordedAt: z.string().refine((value) => {
    if (value === "") return true;
    const time = new Date(value).getTime();
    return !Number.isNaN(time) && time <= Date.now() + MAX_FUTURE_SKEW_MS;
  }, "Documented date cannot be in the future."),
  provider: z.string().trim().max(200, "Provider must be at most 200 characters."),
  facility: z.string().trim().max(200, "Facility must be at most 200 characters."),
  summary: z.string().trim().max(10_000, "Summary must be at most 10,000 characters."),
  source: z.enum(RECORD_SOURCES),
  tags: z.string().refine((value) => {
    const tags = splitTags(value);
    return tags.length <= MAX_TAGS && tags.every((tag) => tag.length <= MAX_TAG_LENGTH);
  }, `At most ${MAX_TAGS} tags, each up to ${MAX_TAG_LENGTH} characters.`),
});

export type RecordFormValues = z.infer<typeof recordFormSchema>;

export function formValuesToPayload(values: RecordFormValues): RecordInput {
  return {
    recordType: values.recordType,
    title: values.title,
    occurredAt: datetimeLocalToIso(values.occurredAt),
    recordedAt: values.recordedAt ? datetimeLocalToIso(values.recordedAt) : null,
    provider: values.provider || null,
    facility: values.facility || null,
    summary: values.summary || null,
    source: values.source,
    tags: splitTags(values.tags),
  };
}

export type RecordFormInitial = {
  title: string;
  recordType: RecordType;
  occurredAt: string;
  recordedAt: string;
  provider: string;
  facility: string;
  summary: string;
  source: RecordSource;
  tags: string;
};

function FieldError({ message }: { message: string | undefined }) {
  if (!message) return null;
  return <p className="text-sm text-destructive">{message}</p>;
}

export function RecordForm({
  initial,
  submitLabel,
  pending = false,
  onSubmit,
}: {
  initial?: Partial<RecordFormInitial>;
  submitLabel: string;
  pending?: boolean;
  onSubmit: (payload: RecordInput) => void | Promise<void>;
}) {
  const form = useForm<RecordFormValues>({
    resolver: zodResolver(recordFormSchema),
    defaultValues: {
      title: "",
      recordType: "Encounter",
      occurredAt: "",
      recordedAt: "",
      provider: "",
      facility: "",
      summary: "",
      source: "SelfEntered",
      tags: "",
      ...initial,
    },
  });

  const tags = form.watch("tags");
  const tagList = splitTags(tags);
  const { errors } = form.formState;

  return (
    <form
      onSubmit={form.handleSubmit((values) => void onSubmit(formValuesToPayload(values)))}
      className="space-y-5"
      noValidate
    >
      <div className="space-y-2">
        <Label htmlFor="record-title">Title</Label>
        <Input id="record-title" placeholder="e.g. Blood test" {...form.register("title")} />
        <FieldError message={errors.title?.message} />
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <div className="space-y-2">
          <Label htmlFor="record-type">Record type</Label>
          <Select
            value={form.watch("recordType")}
            onValueChange={(value) => form.setValue("recordType", value as RecordType)}
          >
            <SelectTrigger id="record-type">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {RECORD_TYPES.map((type) => (
                <SelectItem key={type} value={type}>
                  {recordTypeLabels[type]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </div>

        <div className="space-y-2">
          <Label htmlFor="record-source">Source</Label>
          <Select
            value={form.watch("source")}
            onValueChange={(value) => form.setValue("source", value as RecordSource)}
          >
            <SelectTrigger id="record-source">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {RECORD_SOURCES.map((source) => (
                <SelectItem key={source} value={source}>
                  {recordSourceLabels[source]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <p className="text-xs text-muted-foreground">Where this information came from.</p>
        </div>

        <div className="space-y-2">
          <Label htmlFor="record-occurred-at">Date and time</Label>
          <Input id="record-occurred-at" type="datetime-local" {...form.register("occurredAt")} />
          <FieldError message={errors.occurredAt?.message} />
        </div>

        <div className="space-y-2">
          <Label htmlFor="record-recorded-at">Documented at (optional)</Label>
          <Input id="record-recorded-at" type="datetime-local" {...form.register("recordedAt")} />
          <FieldError message={errors.recordedAt?.message} />
        </div>

        <div className="space-y-2">
          <Label htmlFor="record-provider">Provider (optional)</Label>
          <Input id="record-provider" placeholder="e.g. Dr. Chen" {...form.register("provider")} />
          <FieldError message={errors.provider?.message} />
        </div>

        <div className="space-y-2">
          <Label htmlFor="record-facility">Facility (optional)</Label>
          <Input id="record-facility" placeholder="e.g. Central Hospital" {...form.register("facility")} />
          <FieldError message={errors.facility?.message} />
        </div>
      </div>

      <div className="space-y-2">
        <Label htmlFor="record-summary">Summary</Label>
        <Textarea id="record-summary" placeholder="What happened, in your own words…" rows={4} {...form.register("summary")} />
        <FieldError message={errors.summary?.message} />
      </div>

      <div className="space-y-2">
        <Label htmlFor="record-tags">Tags</Label>
        <Input id="record-tags" placeholder="blood, annual, checkup" {...form.register("tags")} />
        {tagList.length > 0 ? (
          <div className="flex flex-wrap gap-1">
            {tagList.map((tag) => (
              <Badge key={tag} variant="secondary">
                #{tag}
              </Badge>
            ))}
          </div>
        ) : null}
        <FieldError message={errors.tags?.message} />
      </div>

      <div className="flex justify-end">
        <Button type="submit" disabled={pending}>
          {submitLabel}
        </Button>
      </div>
    </form>
  );
}
