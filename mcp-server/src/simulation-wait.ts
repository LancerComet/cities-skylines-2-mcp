type State = {
  simulation?: { paused?: boolean; forcedPause?: string | null };
} | null;

type Clock = { now: () => number; sleep: (milliseconds: number) => Promise<void> };

/** A single deadline covers polling, HTTP requests and the optional city overview. */
export async function waitForSimulation(
  maxSeconds: number,
  readJson: (path: string, timeoutMs: number) => Promise<unknown>,
  clock: Clock = {
    now: Date.now,
    sleep: (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds)),
  },
) {
  const deadline = clock.now() + maxSeconds * 1000;
  const remaining = () => Math.max(0, deadline - clock.now());
  let state: State = null;
  while (remaining() > 0) {
    try {
      state = (await readJson("/state", Math.min(12_000, remaining()))) as State;
    } catch (error) {
      if (state && remaining() === 0) break;
      throw error;
    }
    const sim = state?.simulation;
    if (!sim || sim.paused || sim.forcedPause === "popup") break;
    const delay = Math.min(2000, remaining());
    if (delay > 0) await clock.sleep(delay);
  }
  let overview: unknown = null;
  if (remaining() > 0) {
    overview = await readJson("/city/overview", Math.min(12_000, remaining())).catch(() => null);
  }
  const sim = state?.simulation;
  return {
    finishedWaiting: Boolean(sim?.paused),
    stillRunning: Boolean(sim && !sim.paused),
    state,
    overview,
    note: sim && !sim.paused ? "still running: call cs2_wait_simulation again or do other read-only checks" : undefined,
  };
}
