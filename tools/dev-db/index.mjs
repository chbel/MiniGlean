// A real PostgreSQL with pgvector, running inside Node. Nothing to install; data stays in ./data.
import { mkdirSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { PGlite } from "@electric-sql/pglite";
import { vector } from "@electric-sql/pglite-pgvector";
import { PGLiteSocketServer } from "@electric-sql/pglite-socket";

const inMemory = process.argv.includes("--memory");
const port = Number(process.env.DEV_DB_PORT ?? 15432);
const dataDir = fileURLToPath(new URL("./data", import.meta.url));
if (!inMemory) mkdirSync(dataDir, { recursive: true });

const db = await PGlite.create({ dataDir: inMemory ? undefined : dataDir, extensions: { vector } });
const server = new PGLiteSocketServer({ db, port, host: "127.0.0.1", maxConnections: 50 });
await server.start();
console.log(`Ready: Host=127.0.0.1;Port=${port};Database=postgres;Username=postgres;Password=postgres;SSL Mode=Disable`);

for (const signal of ["SIGINT", "SIGTERM"]) {
  process.on(signal, async () => {
    await server.stop();
    await db.close();
    process.exit(0);
  });
}
