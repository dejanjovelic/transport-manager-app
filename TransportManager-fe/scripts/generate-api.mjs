import { mkdir, readFile, writeFile } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import openapiTS, { astToString } from "openapi-typescript";

const schemaPath = resolve(
  "../TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json",
);
const outputPath = resolve("src/api/generated/api-schema.d.ts");
const schema = JSON.parse(await readFile(schemaPath, "utf8"));
const generated = astToString(await openapiTS(schema));

await mkdir(dirname(outputPath), { recursive: true });
await writeFile(outputPath, generated, "utf8");
