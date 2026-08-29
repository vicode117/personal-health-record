import createClient from "openapi-fetch";
import type { paths } from "./generated/schema";

// Same-origin client; the API contract lives in ./generated/schema.d.ts (never edited by hand).
export const api = createClient<paths>({ baseUrl: "" });

export interface ProblemFields {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
  traceId?: string;
}

export class HttpError extends Error {
  readonly status: number;
  readonly problem: ProblemFields | undefined;

  constructor(status: number, message: string, problem?: ProblemFields) {
    super(message);
    this.name = "HttpError";
    this.status = status;
    this.problem = problem;
  }
}

function problemFrom(error: unknown): ProblemFields | undefined {
  if (error !== null && typeof error === "object") {
    return error as ProblemFields;
  }
  return undefined;
}

function messageFrom(problem: ProblemFields | undefined, status: number): string {
  const fieldErrors = problem?.errors ? Object.values(problem.errors).flat().join(" ") : undefined;
  return [problem?.detail ?? problem?.title, fieldErrors].filter(Boolean).join(" ") || `Request failed (${status})`;
}

interface FetchResult<T> {
  data?: T;
  error?: unknown;
  response: Response;
}

/** Throws a typed HttpError for non-2xx responses; returns the parsed body otherwise. */
export async function unwrap<T>(call: Promise<FetchResult<T>>): Promise<T> {
  const { data, error, response } = await call;
  if (!response.ok) {
    const problem = problemFrom(error);
    throw new HttpError(response.status, messageFrom(problem, response.status), problem);
  }
  if (data === undefined) {
    throw new HttpError(response.status, `Request failed (${response.status})`);
  }
  return data;
}

/** For endpoints that return no body (204): throws on non-2xx. */
export function assertOk(response: Response, error?: unknown): void {
  if (!response.ok) {
    const problem = problemFrom(error);
    throw new HttpError(response.status, messageFrom(problem, response.status), problem);
  }
}
