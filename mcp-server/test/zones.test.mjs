import test from "node:test";
import assert from "node:assert/strict";
import http from "node:http";
import { fileURLToPath } from "node:url";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";
import { paintInstead } from "../dist/zones.js";

async function open(t, answer) {
  const seen = [];
  const server = http.createServer((request, response) => {
    const url = new URL(request.url, "http://localhost");
    seen.push(`${request.method} ${url.pathname} ${url.searchParams.get("index") ?? ""}`.trim());
    const [status, body] = answer(url);
    response.writeHead(status, { "Content-Type": "application/json" });
    response.end(JSON.stringify(body));
  });
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  t.after(() => new Promise((resolve) => server.close(resolve)));
  const client = new Client({ name: "test", version: "1" });
  t.after(() => client.close());
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL("../dist/index.js", import.meta.url))],
    env: { ...process.env, CS2_BRIDGE_URL: `http://127.0.0.1:${server.address().port}` }, stderr: "pipe",
  }));
  const call = async (name, args) => {
    const result = await client.callTool({ name, arguments: args });
    return { failed: Boolean(result.isError), text: result.content.map((part) => part.text ?? "").join("\n") };
  };
  return { call, seen };
}

test("a zone that no building belongs to is not painted, not listed, and pointed out", async (t) => {
  const zones = ["Residential Low", "EU Residential Low", "NA Residential Low", "Office Low", "EU Residential Low Waterfront"].map((name) => ({ name, locked: false }));
  const { call, seen } = await open(t, (url) => url.pathname === "/zones" ? [200, { zones }]
    : url.pathname === "/city/zoning" ? [200, { byZone: { "Residential Low": { empty: 9 }, "Office Low": { empty: 1 } } }] : [200, { zoned: true }]);
  const box = { x1: 0, z1: 0, x2: 80, z2: 80 };
  const refused = await call("cs2_zone_area", { zone: "residential low", ...box });
  assert.equal(refused.failed, true);
  assert.match(refused.text, /use 'EU Residential Low' or 'NA Residential Low'$/);
  const grid = { x0: 0, z0: 0, x1: 80, z1: 80, dx: 40, dz: 40, minor: "Small Road" };
  assert.equal((await call("cs2_build_grid", { ...grid, zone: "Residential Low" })).failed, true);
  assert.equal((await call("cs2_build_grid", { ...grid, zone: [{ x0: 0, z0: 0, x1: 9, z1: 9, zone: "Residential Low" }] })).failed, true);
  assert.equal(seen.some((line) => line.startsWith("POST")), false);
  for (const zone of ["EU Residential Low", "Office Low", "None"]) assert.equal((await call("cs2_zone_area", { zone, ...box })).failed, false);
  const list = (await call("cs2_list_zones", {})).text;
  assert.match(list, /NA Residential Low/);
  assert.doesNotMatch(list, /"Residential Low"/);
  const now = (await call("cs2_zoning", {})).text;
  assert.match(now, /Residential Low: repaint as EU Residential Low or NA Residential Low/);
  assert.doesNotMatch(now, /Office Low: repaint/);
});

test("the number of buildings decides, also with zones from an asset pack", () => {
  const zone = (name, buildings) => ({ name, buildings });
  const all = [zone("Residential Low", 0), zone("EU Residential Low", 93), zone("NA Residential Low", 0), zone("JP Residential Low", 40),
    zone("Office Low", 65), zone("EU Office Low", 5), zone("NA Office Low", 5), zone("Industrial Oil", 0)];
  assert.deepEqual(paintInstead("residential low", all), ["EU Residential Low", "JP Residential Low"]);
  for (const name of ["Office Low", "JP Residential Low", "Industrial Oil"]) assert.deepEqual(paintInstead(name, all), []);
  const older = ["Residential Low", "EU Residential Low", "NA Residential Low", "JP Residential Low", "Office Low", "JP Office Low"].map((name) => ({ name }));
  assert.deepEqual(paintInstead("Residential Low", older), ["EU Residential Low", "NA Residential Low", "JP Residential Low"]);
  assert.deepEqual(paintInstead("Office Low", older), []);
});
