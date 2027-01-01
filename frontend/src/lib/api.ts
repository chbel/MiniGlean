import type { Session, Source } from "./types";

export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

// Kept in memory only: page scripts cannot read the refresh cookie, and nothing sensitive sits in localStorage.
let accessToken: string | null = null;
let onSession: (session: Session | null) => void = () => {};
let refreshing: Promise<Session | null> | null = null;

export const setAccessToken = (token: string | null) => { accessToken = token; };
export const onSessionChange = (listener: typeof onSession) => { onSession = listener; };

/** Parallel requests that all find an expired token share one refresh. */
export function refreshSession(): Promise<Session | null> {
  refreshing ??= fetch("/api/auth/refresh", { method: "POST" })
    .then(async (response) => {
      if (response.status === 401) return null;
      if (!response.ok) throw await toError(response);
      return (await response.json()) as Session;
    })
    .then((session) => {
      accessToken = session?.accessToken ?? null;
      onSession(session);
      return session;
    })
    .finally(() => { refreshing = null; });
  return refreshing;
}

async function toError(response: Response): Promise<ApiError> {
  const body = await response.json().catch(() => null);
  const fieldError = body?.errors && (Object.values(body.errors) as string[][])[0]?.[0];
  const fallback = response.status === 429 ? "Too many requests. Wait a minute and try again."
    : response.status === 413 ? "Files can be up to 10 MB."
    : "Something went wrong. Try again.";
  return new ApiError(response.status, fieldError ?? (response.status === 429 || response.status >= 500 && response.status !== 503 ? fallback : body?.title) ?? fallback);
}

async function send(path: string, init: RequestInit): Promise<Response> {
  const attempt = () => {
    const headers = new Headers(init.headers);
    if (accessToken) headers.set("Authorization", `Bearer ${accessToken}`);
    return fetch(path, { ...init, headers }).catch((error) => {
      if (error instanceof DOMException && error.name === "AbortError") throw error;
      throw new ApiError(0, "Cannot reach the server. Check your connection.");
    });
  };
  let response = await attempt();
  if (response.status === 401 && accessToken && (await refreshSession())) response = await attempt();
  if (!response.ok) throw await toError(response);
  return response;
}

async function request<T>(method: string, path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const isForm = body instanceof FormData;
  const response = await send(path, {
    method,
    signal,
    headers: body && !isForm ? { "Content-Type": "application/json" } : undefined,
    body: isForm ? body : body === undefined ? undefined : JSON.stringify(body),
  });
  return response.status === 204 ? (undefined as T) : response.json();
}

export const api = {
  get: <T>(path: string, signal?: AbortSignal) => request<T>("GET", path, undefined, signal),
  post: <T>(path: string, body?: unknown) => request<T>("POST", path, body),
  patch: <T>(path: string, body: unknown) => request<T>("PATCH", path, body),
  put: <T>(path: string, body: unknown) => request<T>("PUT", path, body),
  delete: (path: string) => request<void>("DELETE", path),
  blob: async (path: string) => (await send(path, { method: "GET" })).blob(),
};

export interface Question { question: string; conversationId?: string; collectionId?: string; documentId?: string; deep: boolean }
export type ChatEvent =
  | { name: "conversation"; data: { id: string; title: string } }
  | { name: "step"; data: { kind: "search" | "check" | "write"; detail: string } }
  | { name: "sources"; data: Source[] }
  | { name: "token"; data: { text: string } }
  | { name: "done"; data: { messageId: string } }
  | { name: "error"; data: { message: string } };

export async function* askStream(question: Question, signal: AbortSignal): AsyncGenerator<ChatEvent> {
  const response = await send("/api/chat", {
    method: "POST", signal, body: JSON.stringify(question), headers: { "Content-Type": "application/json" },
  });
  const reader = response.body!.pipeThrough(new TextDecoderStream()).getReader();
  let buffer = "";
  for (;;) {
    const { done, value } = await reader.read();
    if (done) return;
    buffer += value;
    const blocks = buffer.split("\n\n");
    buffer = blocks.pop()!;
    for (const block of blocks) {
      const name = /^event: (.+)$/m.exec(block)?.[1];
      const data = /^data: (.+)$/m.exec(block)?.[1];
      if (name && data) yield { name, data: JSON.parse(data) } as ChatEvent;
    }
  }
}
