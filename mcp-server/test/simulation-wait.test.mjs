import test from "node:test";
import assert from "node:assert/strict";
import { waitForSimulation } from "../dist/simulation-wait.js";

function fakeClock() {
  let time = 0;
  return {
    now: () => time,
    sleep: async (milliseconds) => { time += milliseconds; },
    advance: (milliseconds) => { time += milliseconds; },
  };
}

test("one-second wait never rounds up to a two-second poll", async () => {
  const clock = fakeClock();
  const paths = [];
  const result = await waitForSimulation(1, async (path) => {
    paths.push(path);
    return { simulation: { paused: false } };
  }, clock);
  assert.equal(clock.now(), 1000);
  assert.deepEqual(paths, ["/state"]);
  assert.equal(result.stillRunning, true);
  assert.equal(result.overview, null);
});

test("slow requests share the overall deadline, including the last poll", async () => {
  const clock = fakeClock();
  const budgets = [];
  const result = await waitForSimulation(55, async (path, timeoutMs) => {
    assert.equal(path, "/state");
    budgets.push(timeoutMs);
    clock.advance(Math.min(9000, timeoutMs));
    if (timeoutMs < 9000) throw new Error("request timed out");
    return { simulation: { paused: false } };
  }, clock);
  assert.equal(clock.now(), 55000);
  assert.equal(budgets.at(-1), 11000);
  assert.equal(result.stillRunning, true);
});

test("a poll timeout at the deadline preserves the last observed state", async () => {
  const clock = fakeClock();
  let calls = 0;
  const result = await waitForSimulation(4, async (path, timeoutMs) => {
    assert.equal(path, "/state");
    if (++calls === 1) return { simulation: { paused: false } };
    clock.advance(timeoutMs);
    throw new Error("request timed out");
  }, clock);
  assert.equal(clock.now(), 4000);
  assert.equal(result.stillRunning, true);
});

test("pause returns early and gives the overview only the remaining time", async () => {
  const clock = fakeClock();
  const calls = [];
  const result = await waitForSimulation(5, async (path, timeoutMs) => {
    calls.push([path, timeoutMs]);
    clock.advance(1000);
    return path === "/state" ? { simulation: { paused: true } } : { population: 123 };
  }, clock);
  assert.deepEqual(calls, [["/state", 5000], ["/city/overview", 4000]]);
  assert.equal(clock.now(), 2000);
  assert.equal(result.finishedWaiting, true);
  assert.deepEqual(result.overview, { population: 123 });
});

test("network failures before the deadline are reported", async () => {
  await assert.rejects(waitForSimulation(5, async () => {
    throw new Error("bridge unavailable");
  }, fakeClock()), /bridge unavailable/);
});
