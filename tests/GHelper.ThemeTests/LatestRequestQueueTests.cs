using GHelper.Helpers;

internal static class Program
{
    private static int Main()
    {
        var checks = new (string Name, Action Run)[]
        {
            (nameof(ExplicitRequests_SerializeInOrder), ExplicitRequests_SerializeInOrder),
            (nameof(RapidExplicitRequests_CoalesceToLastTarget), RapidExplicitRequests_CoalesceToLastTarget),
            (nameof(IdleToggle_UsesLatestExternalWindowsState), IdleToggle_UsesLatestExternalWindowsState),
            (nameof(RapidToggles_PreserveParityAndFinalTarget), RapidToggles_PreserveParityAndFinalTarget),
            (nameof(Toggle_during_apply_uses_latest_requested_target), Toggle_during_apply_uses_latest_requested_target),
            (nameof(ApplyException_IsReportedAndQueueContinues), ApplyException_IsReportedAndQueueContinues),
        };

        int failures = 0;
        foreach (var (name, run) in checks.Concat(ThemeEntryPointChecks.All))
        {
            try
            {
                run();
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void ExplicitRequests_SerializeInOrder()
    {
        var (queue, theme, scheduler) = New(initial: false);
        queue.Request(true);
        scheduler.RunAll();
        queue.Request(false);
        scheduler.RunAll();
        Check.Equal(new[] { true, false }, theme.Applied);
        Check.Equal(false, theme.Current);
    }

    private static void RapidExplicitRequests_CoalesceToLastTarget()
    {
        var (queue, theme, scheduler) = New(initial: false);
        queue.Request(true);
        queue.Request(false);
        queue.Request(true);
        scheduler.RunAll();
        Check.Equal(new[] { true }, theme.Applied);
        Check.Equal(true, theme.Current);
    }

    private static void IdleToggle_UsesLatestExternalWindowsState()
    {
        var (queue, theme, scheduler) = New(initial: false);
        Check.Equal(true, queue.Toggle());
        scheduler.RunAll();
        theme.Current = false; // Simulate an external Windows Settings change.
        Check.Equal(true, queue.Toggle());
        scheduler.RunAll();
        Check.Equal(new[] { true, true }, theme.Applied);
    }

    private static void RapidToggles_PreserveParityAndFinalTarget()
    {
        var (queue, theme, scheduler) = New(initial: false);
        Check.Equal(true, queue.Toggle());
        Check.Equal(false, queue.Toggle());
        scheduler.RunAll();
        Check.Equal(new[] { false }, theme.Applied);
        Check.Equal(false, theme.Current);
    }

    private static void Toggle_during_apply_uses_latest_requested_target()
    {
        var (queue, theme, scheduler) = New(initial: false);
        bool toggled = false;
        theme.OnApply = dark =>
        {
            if (dark && !toggled)
            {
                toggled = true;
                Check.Equal(false, queue.Toggle());
            }
        };
        queue.Request(true);
        scheduler.RunAll();
        Check.Equal(new[] { true, false }, theme.Applied);
        Check.Equal(false, theme.Current);
    }

    private static void ApplyException_IsReportedAndQueueContinues()
    {
        var errors = new List<Exception>();
        var (queue, theme, scheduler) = New(initial: false, errors);
        theme.OnApply = dark => { if (dark) throw new InvalidOperationException("boom"); };
        queue.Request(true);
        scheduler.RunAll();
        queue.Request(false);
        scheduler.RunAll();
        Check.Equal(1, errors.Count);
        Check.Equal(false, theme.Current);
    }

    private static (LatestRequestQueue Queue, FakeTheme Theme, ManualScheduler Scheduler) New(
        bool initial,
        List<Exception>? errors = null)
    {
        var theme = new FakeTheme { Current = initial };
        var scheduler = new ManualScheduler();
        var queue = new LatestRequestQueue(
            theme.Read,
            theme.Apply,
            scheduler.Schedule,
            ex => { if (errors is null) throw ex; errors.Add(ex); });
        return (queue, theme, scheduler);
    }

    private sealed class FakeTheme
    {
        public bool Current;
        public List<bool> Applied = new();
        public Action<bool>? OnApply;

        public bool Read() => Current;

        public void Apply(bool dark)
        {
            Current = dark;
            Applied.Add(dark);
            OnApply?.Invoke(dark);
        }
    }

    private sealed class ManualScheduler
    {
        private readonly Queue<Action> work = new();

        public void Schedule(Action action) => work.Enqueue(action);

        public void RunAll()
        {
            while (work.Count > 0) work.Dequeue()();
        }
    }

    private static class Check
    {
        public static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"expected {expected}, actual {actual}");
        }

        public static void Equal<T>(IEnumerable<T> expected, IEnumerable<T> actual)
        {
            string e = string.Join(",", expected), a = string.Join(",", actual);
            if (e != a) throw new InvalidOperationException($"expected [{e}], actual [{a}]");
        }
    }
}
