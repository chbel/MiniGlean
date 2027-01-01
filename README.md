# MiniGlean

Ask your company's documents and get answers with the exact passage they came from. Each company works in its own private workspace.

![CI](https://github.com/chbel/MiniGlean/actions/workflows/ci.yml/badge.svg)

[Technical guide (English)](README_EN.md) · [Guide technique (français)](README_FR.md)

## Features

- **Cited answers**, streamed as they are written. Each citation opens the source passage, highlighted in its document
- **Hybrid search** that matches both meaning and exact words, in many languages
- **Deep search**, where the assistant checks what it found and searches again for what is missing
- **Library** for PDF, Word, text and Markdown, with collections, automatic summaries and suggested questions
- **Workspaces** with Owner, Admin and Member roles and single-use invite links
- **Private conversations**, with history, pinning and feedback. Admins see usage totals, never questions
- Command palette (Ctrl+K), light and dark themes, mobile layout

## Technology

| Part | Choice |
|---|---|
| Website | React 19, TypeScript, Tailwind CSS 4, Vite |
| API | ASP.NET Core (.NET 10), Entity Framework Core |
| Database | PostgreSQL with pgvector: accounts, files, text and vectors |
| Answers | `gpt-oss-120b` (Apache 2.0), with `qwen3-30b-a3b` as fallback |
| Search vectors | `bge-m3` (MIT), multilingual |

The models are open-weight and run on Cloudflare Workers AI, which has a free daily allowance. Any OpenAI-compatible host works instead.

## Put it online for free

You need three free accounts.

1. **Database:** create a project on [Neon](https://neon.com) and copy its connection string (`postgresql://...`).
2. **AI:** on [Cloudflare](https://dash.cloudflare.com), copy your account ID and create an API token with the *Workers AI* permission.
3. **Website:** on [Render](https://render.com), choose **New > Blueprint**, select this repository and paste the three values when asked.

Render's free plan sleeps after 15 minutes without visitors, and the next visit takes about a minute to load.

## Run it on your computer

You need Node 24 and the .NET 10 SDK. The database runs inside Node, so there is nothing else to install.

```
cp .env.example .env     # then add your Cloudflare values
node tools/dev.mjs       # opens on http://localhost:5173
```

Without AI values the app still runs, but it cannot index documents or answer questions.

## Tests

```
npm start --prefix tools/dev-db -- --memory
```

Then, in another terminal:

```
export TEST_DATABASE="Host=127.0.0.1;Port=15432;Database=postgres;Username=postgres;Password=postgres;SSL Mode=Disable"
dotnet test backend/MiniGlean.slnx
npm test --prefix frontend
```

## Good to know

- Scanned PDFs without selectable text cannot be read, because there is no OCR.
- Invite links are copied and sent by hand, because the app does not send email. There is no password reset by email either.
- Questions and the relevant passages are sent to the AI host you configure.
- `agenticrag-proj/` is the original Python prototype. Its decompose, retrieve and reflect design lives on in the API, and the app no longer uses the folder.
