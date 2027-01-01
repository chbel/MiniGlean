# Technical guide

## Overview

One ASP.NET Core application serves the website and the API, and PostgreSQL stores everything.

| Folder | Content |
|---|---|
| `backend/src/MiniGlean.Api/Domain` | Entities |
| `.../Data` | Database context, workspace isolation, migrations |
| `.../Auth` | Sessions, roles, invitations |
| `.../Documents` | Reading, splitting and indexing files |
| `.../Chat` | Hybrid search and the answering agent |
| `.../Ai` | Client for the model host |
| `.../Controllers` | HTTP endpoints |
| `backend/tests` | Tests against a real PostgreSQL |
| `frontend/src` | Website |
| `tools` | Local database and launcher |

## How workspaces stay separate

All workspaces share the same tables, and each row carries a `WorkspaceId`.

1. The workspace ID is inside the signed access token. The browser cannot choose another one. A token is signed, not encrypted: its content can be read but not changed.
2. On every request, the API checks in the database that the user is still a member, and loads their role. Removing someone therefore works immediately.
3. `AppDbContext` adds a query filter to every entity that implements `IWorkspaceOwned`. This is done in a loop, so a new entity cannot be forgotten.
4. When saving, new rows receive the current workspace ID, and changing another workspace's row throws an error.

## Sessions

- The access token lasts 15 minutes and lives only in the page's memory.
- The refresh token is in an `HttpOnly`, `SameSite=Strict` cookie. It changes at each use, and only its hash is stored.
- If an old refresh token is used again, the whole session ends, because it may have been stolen. Reuse within 20 seconds is accepted, since two tabs can refresh together.

## From file to searchable text

1. The upload is checked by its real content, not only its extension, then stored in PostgreSQL.
2. A background worker takes the next queued document. The queue is the `Status` column, so a restart loses nothing.
3. Text is extracted and split into passages of up to 1,000 characters, with 150 of overlap so no idea is cut in half.
4. `bge-m3` turns each passage into 1,024 numbers that represent its meaning.
5. The model writes a summary and three questions. If this step fails, the document is still searchable.

## From question to answer

1. **Plan.** The model rewrites the question as one to three standalone searches, using the conversation to resolve words like "it".
2. **Search.** Each query runs twice: by meaning (cosine distance) and by words (PostgreSQL full text). Reciprocal rank fusion merges the lists.
3. **Check** (deep search only). The model judges whether the passages are enough and can search again, twice at most.
4. **Answer.** The model answers from numbered passages only and cites them. Text is streamed with server-sent events.

There is no approximate vector index on purpose. Scanning one workspace exactly is fast at this size, while a shared index can miss results once filtered by workspace.

## Security notes

- Documents are untrusted: prompts tell the model to ignore instructions inside them, and the website drops images from answers. Prompt injection cannot be fully excluded, but an answer only ever has access to the asker's own workspace.
- Sign-in and AI endpoints are rate limited, and a strict Content Security Policy is set.
- Secrets come from environment variables. The app refuses to start in production without a strong `Jwt__Key`.

## Known limits

- The worker assumes a single running instance.
- Files are stored in the database, which suits small teams. Neon's free plan holds 1 GB per project.
- Cloudflare's free allowance resets daily. When it is used up, the app says so.
