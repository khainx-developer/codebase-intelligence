// NFR-4: job status is polled every 5 seconds, matching the Worker's poll interval.
export const POLL_INTERVAL_MS = 5000;

const TERMINAL_STATUSES: ReadonlySet<string> = new Set(["Succeeded", "Failed"]);

export function isTerminalStatus(status: string): boolean {
  return TERMINAL_STATUSES.has(status);
}

// Stop when the job is terminal, and also when there is no job yet to watch.
export function shouldKeepPolling(job: { status: string } | null): boolean {
  return job !== null && !isTerminalStatus(job.status);
}
