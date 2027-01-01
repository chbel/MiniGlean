import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { App } from "../App";
import { ToastProvider } from "../components/ui";
import { setAccessToken } from "../lib/api";
import { AuthProvider } from "../lib/auth";

type Handler = (body: unknown, request: { headers: Headers }) => Response | Promise<Response>;
const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status, headers: { "Content-Type": "application/json" } });
const workspace = { id: "w1", name: "Northwind", role: "Owner" };
const session = { accessToken: "token-1", me: { id: "u1", name: "Ana Silva", email: "ana@example.com", workspace, workspaces: [workspace] } };
const source = { number: 1, documentId: "d1", title: "Handbook", page: 14, passageId: 5, text: "Up to five unused days may be carried over." };

let calls: string[];
function serve(routes: Record<string, Handler>) {
  calls = [];
  const all: Record<string, Handler> = {
    "GET /api/conversations": () => json([]),
    "GET /api/collections": () => json([]),
    "GET /api/documents": () => json({ items: [], total: 0 }),
    "GET /api/status": () => json({ aiReady: true }),
    ...routes,
  };
  vi.stubGlobal("fetch", vi.fn(async (url: string, init: RequestInit = {}) => {
    const key = `${init.method ?? "GET"} ${url.split("?")[0]}`;
    calls.push(key);
    const handler = all[key];
    if (!handler) throw new Error(`Unexpected request: ${key}`);
    return handler(typeof init.body === "string" ? JSON.parse(init.body) : init.body, { headers: new Headers(init.headers) });
  }));
}

function open(path: string) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider><MemoryRouter initialEntries={[path]}><AuthProvider><App /></AuthProvider></MemoryRouter></ToastProvider>
    </QueryClientProvider>,
  );
  return userEvent.setup();
}

beforeEach(() => setAccessToken(null));
afterEach(() => vi.unstubAllGlobals());

const signedOut = { "POST /api/auth/refresh": () => json({ title: "Not signed in." }, 401) };
const signedIn = { "POST /api/auth/refresh": () => json(session) };

test("signing in shows the server's reason on failure, then opens the app", async () => {
  let attempts = 0;
  serve({ ...signedOut, "POST /api/auth/login": () => (attempts++ === 0 ? json({ title: "Email or password is incorrect." }, 401) : json(session)) });
  const user = open("/library");
  await user.type(await screen.findByLabelText("Email"), "ana@example.com");
  await user.type(screen.getByLabelText("Password"), "correct horse");
  await user.click(screen.getByRole("button", { name: "Sign in" }));
  expect(await screen.findByText("Email or password is incorrect.")).toBeInTheDocument();
  await user.click(screen.getByRole("button", { name: "Sign in" }));
  // Returns to the page that asked for the sign-in.
  expect(await screen.findByRole("heading", { name: "Library" })).toBeInTheDocument();
});

test("a streamed answer shows citations that open the exact passage", async () => {
  const events = [
    ["conversation", { id: "c1", title: "Leave" }], ["step", { kind: "search", detail: "carry over" }], ["sources", [source]],
    ["token", { text: "Up to five days " }], ["token", { text: "[1]." }], ["done", { messageId: "m2" }],
  ].map(([name, data]) => `event: ${name}\ndata: ${JSON.stringify(data)}\n\n`).join("");
  const asked = vi.fn();
  serve({
    ...signedIn,
    "POST /api/chat": (body) => {
      asked(body);
      const bytes = new TextEncoder().encode(events);
      // Split at an awkward place, as networks do.
      return new Response(new ReadableStream({ start(c) { c.enqueue(bytes.slice(0, 37)); c.enqueue(bytes.slice(37)); c.close(); } }));
    },
    "GET /api/conversations/c1": () => json({ id: "c1", title: "Leave", pinned: false, messages: [
      { id: "m1", role: "User", content: "Can I carry leave over?", sources: [], helpful: null },
      { id: "m2", role: "Assistant", content: "Up to five days [1].", sources: [source], helpful: null },
    ] }),
  });
  const user = open("/ask");
  await user.type(await screen.findByLabelText("Your question"), "Can I carry leave over?{Enter}");
  await user.click((await screen.findAllByRole("button", { name: "Source 1: Handbook, page 14" }))[0]!);
  expect(screen.getByText(source.text)).toBeInTheDocument();
  expect(asked).toHaveBeenCalledWith({ question: "Can I carry leave over?", deep: false });
  expect(await screen.findByLabelText("Conversation title")).toHaveValue("Leave");
});

test("when answering fails, the reason is shown and the question is kept", async () => {
  serve({ ...signedIn, "POST /api/chat": () => json({ title: "AI is not set up yet." }, 503) });
  const user = open("/ask");
  await user.type(await screen.findByLabelText("Your question"), "Hello there{Enter}");
  expect(await screen.findByText("AI is not set up yet.")).toBeInTheDocument();
  expect(screen.getByLabelText("Your question")).toHaveValue("Hello there");
});

test("requests with an expired token share one refresh and then succeed", async () => {
  let refreshes = 0;
  const guarded = (data: unknown): Handler => (_, { headers }) => (headers.get("Authorization") === "Bearer token-2" ? json(data) : json({}, 401));
  serve({
    "POST /api/auth/refresh": () => json({ ...session, accessToken: `token-${++refreshes}` }),
    "GET /api/documents": guarded({ items: [], total: 0 }), "GET /api/collections": guarded([]), "GET /api/conversations": guarded([]),
  });
  open("/library");
  expect(await screen.findByText("Add your first document")).toBeInTheDocument();
  expect(calls.filter((c) => c === "POST /api/auth/refresh")).toHaveLength(2);
});

test("files that are too large are refused before uploading", async () => {
  serve(signedIn);
  const user = open("/library");
  const file = new File(["x"], "big.pdf");
  Object.defineProperty(file, "size", { value: 11 * 1024 * 1024 });
  await user.upload(await screen.findByTestId("file-input"), file);
  expect(await screen.findByText("big.pdf: Files can be up to 10 MB.")).toBeInTheDocument();
  expect(calls).not.toContain("POST /api/documents");
});

test("a document is deleted from the library only after confirming, and only by people who may", async () => {
  const doc = { id: "d1", title: "Wrong file", fileName: "wrong.pdf", extension: ".pdf", size: 10, status: "Ready", error: null, collectionId: null, collectionName: null, uploadedBy: "Ana", canManage: true, createdAt: "2027-01-01T10:00:00Z", summary: null, suggestedQuestions: [] };
  let items = [doc, { ...doc, id: "d2", title: "Someone else's file", canManage: false }];
  serve({ ...signedIn, "GET /api/documents": () => json({ items, total: items.length }), "DELETE /api/documents/d1": () => { items = items.slice(1); return new Response(null, { status: 204 }); } });
  const user = open("/library");
  await user.click(await screen.findByRole("button", { name: "Delete Wrong file" }));
  expect(screen.queryByRole("button", { name: "Delete Someone else's file" })).not.toBeInTheDocument();
  expect(calls).not.toContain("DELETE /api/documents/d1");
  await user.click(screen.getByRole("button", { name: "Delete document", hidden: true }));
  await waitFor(() => expect(screen.queryByText("Wrong file")).not.toBeInTheDocument());
  expect(screen.getByText("Someone else's file")).toBeInTheDocument();
});

test("members do not see admin pages", async () => {
  const member = { ...workspace, role: "Member" };
  serve({ "POST /api/auth/refresh": () => json({ ...session, me: { ...session.me, workspace: member, workspaces: [member] } }) });
  open("/insights");
  expect(await screen.findByRole("heading", { name: /What do you want to know, Ana/ })).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByText("Insights")).not.toBeInTheDocument());
});
