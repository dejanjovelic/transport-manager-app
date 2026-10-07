import { readFile } from "node:fs/promises";
import { resolve } from "node:path";
import openapiTS, { astToString } from "openapi-typescript";

const schemaPath = resolve(
  "../TransportManager-be/TransportManager.Api/openapi/TransportManager.Api.json",
);
const outputPath = resolve("src/api/generated/api-schema.d.ts");
const schema = JSON.parse(await readFile(schemaPath, "utf8"));
const expected = astToString(await openapiTS(schema));
const actual = await readFile(outputPath, "utf8");

if (actual !== expected) {
  console.error(
    "Generated API contract is outdated. Run npm run generate:api after rebuilding the backend.",
  );
  process.exitCode = 1;
}
