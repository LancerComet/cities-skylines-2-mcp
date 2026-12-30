import test from "node:test";
import assert from "node:assert/strict";
import http from "node:http";
import { fileURLToPath } from "node:url";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

async function openBridge(t) {
  const requests = [];
  const server = http.createServer((request, response) => {
    const url = new URL(request.url, "http://localhost");
    if (url.pathname !== "/zones") requests.push({ method: request.method, url }); // the look at the zone names before painting
    response.writeHead(200, { "Content-Type": "application/json" });
    response.end(JSON.stringify({ zoned: true }));
  });
  await new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(0, "127.0.0.1", resolve);
  });
  t.after(() => new Promise((resolve) => server.close(resolve)));
  const transport = new StdioClientTransport({
    command: process.execPath,
    args: [fileURLToPath(new URL("../dist/index.js", import.meta.url))],
    env: { ...process.env, CS2_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` },
    stderr: "pipe",
  });
  const client = new Client({ name: "regression-tests", version: "1.0.0" });
  t.after(() => client.close());
  await client.connect(transport);
  return { client, requests };
}

test("zoning tools validate and forward rectangle, square and overwrite options", async (t) => {
  const { client, requests } = await openBridge(t);
  const rectangle = await client.callTool({ name: "cs2_zone_area", arguments: {
    zone: "Residential Low", x1: 0, z1: 8, x2: 32, z2: 40, overwrite: false,
  } });
  assert.ok(!rectangle.isError, JSON.stringify(rectangle));
  assert.equal(requests[0].method, "POST");
  assert.equal(requests[0].url.searchParams.get("zone"), "Residential Low");
  assert.equal(requests[0].url.searchParams.get("x1"), "0");
  assert.equal(requests[0].url.searchParams.get("z2"), "40");
  assert.equal(requests[0].url.searchParams.get("overwrite"), "false");
  assert.ok(!requests[0].url.searchParams.has("x"));

  const partial = await client.callTool({ name: "cs2_zone_area", arguments: {
    zone: "Residential Low", x: 0, z: 0, x1: 8,
  } });
  assert.equal(partial.isError, true);
  assert.equal(requests.length, 1);

  const missing = await client.callTool({ name: "cs2_zone_area", arguments: { zone: "None" } });
  assert.equal(missing.isError, true);
  assert.equal(requests.length, 1);

  await client.callTool({ name: "cs2_zone_area", arguments: { zone: "None", x: 0, z: 0, radius: 32 } });
  assert.equal(requests[1].url.searchParams.get("radius"), "32");
  assert.equal(requests[1].url.searchParams.get("zone"), "None");
  const tools = await client.listTools();
  const zoning = tools.tools.find((tool) => tool.name === "cs2_zone_area");
  assert.match(zoning.description, /square/);
  assert.ok(!zoning.inputSchema.required.includes("x"));
});

test("PR 4 tools preserve POST mutations, GET diagnostics, encoding and dry runs", async (t) => {
  const { client, requests } = await openBridge(t);
  const call = async (name, args) => {
    const result = await client.callTool({ name, arguments: args });
    assert.ok(!result.isError, JSON.stringify(result));
    return requests.at(-1);
  };
  let request = await call("cs2_resource_tax", { resource: "Minerals", rate: -10 });
  assert.equal(request.method, "POST");
  assert.equal(request.url.searchParams.get("rate"), "-10");
  const count = requests.length;
  const invalid = await client.callTool({ name: "cs2_resource_tax", arguments: { rate: -10 } });
  assert.equal(invalid.isError, true);
  assert.equal(requests.length, count);

  request = await call("cs2_create_route", { type: "airplane", cargo: true,
    stops: [{ index: 1, version: 2 }, { index: 3, version: 4 }], name: "Airport + Cargo" });
  assert.equal(request.method, "POST");
  assert.equal(request.url.searchParams.get("name"), "Airport + Cargo");
  assert.equal(request.url.searchParams.get("stops"), "1:2;3:4");

  request = await call("cs2_connect_road", { prefab: "Small Road", x1: 0, z1: 0, x2: 80, z2: 0, dryRun: true });
  assert.equal(request.method, "POST");
  assert.equal(request.url.searchParams.get("dryRun"), "true");

  request = await call("cs2_build_grid", { x0: 0, z0: 0, x1: 80, z1: 80, dx: 40, dz: 40,
    minor: "Small Road", force: true, dryRun: true });
  assert.equal(request.method, "POST");
  assert.equal(request.url.searchParams.get("dryRun"), "true");
  assert.equal(request.url.searchParams.get("force"), "true");
  assert.equal((await call("cs2_grid_status", {})).method, "GET");
  assert.equal((await call("cs2_tool_status", {})).method, "GET");
  assert.equal((await call("cs2_specialized_area", { list: true })).method, "GET");

  const tools = await client.listTools();
  for (const name of ["cs2_popups", "cs2_wait_simulation", "cs2_zone_area", "cs2_build_grid",
    "cs2_district_detail", "cs2_replace_net", "cs2_specialized_area", "cs2_create_route", "cs2_tool_status"]) {
    assert.ok(tools.tools.some((tool) => tool.name === name), `Missing tool: ${name}`);
  }
});
