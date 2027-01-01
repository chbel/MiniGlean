// Starts everything for local work: database, API and website. Needs only Node and the .NET SDK.
// AI settings come from a .env file in the project root; see .env.example.
import { spawn, spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const envFile = join(root, ".env");
if (existsSync(envFile)) process.loadEnvFile(envFile);

for (const folder of ["tools/dev-db", "frontend"]) {
  if (existsSync(join(root, folder, "node_modules"))) continue;
  console.log(`Downloading libraries for ${folder}`);
  const { status } = spawnSync("npm ci", { cwd: join(root, folder), stdio: "inherit", shell: true });
  if (status !== 0) process.exit(status ?? 1);
}

const children = [];
let stopping = false;
function stop(code = 0) {
  if (stopping) return;
  stopping = true;
  for (const child of children) child.kill();
  setTimeout(() => process.exit(code), 500);
}
process.on("SIGINT", () => stop());
process.on("SIGTERM", () => stop());

/** Resolves once the program prints the given text. If any program ends, everything stops. */
function start(name, command, args, { cwd = root, env = {}, ready }) {
  return new Promise((resolve) => {
    const child = spawn(command, args, { cwd, env: { ...process.env, ...env } });
    children.push(child);
    for (const stream of [child.stdout, child.stderr]) {
      stream.on("data", (data) => {
        process.stdout.write(`[${name}] ${data}`);
        if (String(data).includes(ready)) resolve();
      });
    }
    child.on("error", (error) => { console.error(`[${name}] ${error.message}`); stop(1); });
    child.on("exit", (code) => { if (!stopping) { console.error(`[${name}] stopped`); stop(code || 1); } });
  });
}

const dbPort = process.env.DEV_DB_PORT ?? "15432";
await start("database", process.execPath, ["tools/dev-db/index.mjs", ...process.argv.slice(2)], { env: { DEV_DB_PORT: dbPort }, ready: "Ready:" });
await start("api", "dotnet", ["run", "--project", "backend/src/MiniGlean.Api", "--launch-profile", "http"], {
  env: { ConnectionStrings__Database: `Host=127.0.0.1;Port=${dbPort};Database=postgres;Username=postgres;Password=postgres;SSL Mode=Disable` },
  ready: "Now listening",
});
await start("web", process.execPath, ["node_modules/vite/bin/vite.js", "--strictPort"], { cwd: join(root, "frontend"), ready: "Local:" });
console.log("\nMiniGlean is running at http://localhost:5173 (Ctrl+C to stop)\n");
