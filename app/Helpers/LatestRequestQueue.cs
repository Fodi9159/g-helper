namespace GHelper.Helpers
{
    // Runs theme switches one at a time and always finishes on the newest requested state.
    // Requests that arrive while a switch is applying are coalesced into one follow-up apply
    // of the latest target, so a rapid burst can't interleave registry writes or end on a stale value.
    internal sealed class LatestRequestQueue
    {
        private readonly object sync = new();
        private readonly Func<bool> readCurrent;
        private readonly Action<bool> apply;
        private readonly Action<Action> schedule;
        private readonly Action<Exception> reportError;

        private bool running;   // a worker is scheduled or applying
        private bool pending;   // target changed since the worker last took it
        private bool target;    // latest requested state while running

        public LatestRequestQueue(Func<bool> readCurrent, Action<bool> apply, Action<Action> schedule, Action<Exception> reportError)
        {
            this.readCurrent = readCurrent;
            this.apply = apply;
            this.schedule = schedule;
            this.reportError = reportError;
        }

        public void Request(bool dark)
        {
            lock (sync)
            {
                target = dark;
                pending = true;
                StartWorkerLocked();
            }
        }

        // Toggles from the latest requested state, or from the registry when idle, so an external
        // Windows Settings change is respected. Returns the target that will be applied.
        public bool Toggle()
        {
            lock (sync)
            {
                bool current = running ? target : readCurrent();
                target = !current;
                pending = true;
                StartWorkerLocked();
                return target;
            }
        }

        private void StartWorkerLocked()
        {
            if (running) return;
            running = true;
            schedule(ProcessRequests);
        }

        private void ProcessRequests()
        {
            while (true)
            {
                bool value;
                lock (sync)
                {
                    if (!pending)
                    {
                        running = false;
                        return;
                    }
                    pending = false;
                    value = target;
                }

                // Apply outside the lock so requests from the UI thread never wait on a registry write or broadcast.
                try
                {
                    apply(value);
                }
                catch (Exception ex)
                {
                    reportError(ex);
                }
            }
        }
    }
}
