using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using DOL.Logging;

namespace DOL.GS
{
    /// <summary>
    /// Reports a tick that no longer moves: which stage, which threads and what each of them is working on, after 30 s
    /// and then every minute until it ends. As a last resort, and only when asked to, it interrupts one waiting thread
    /// per freeze. <see cref="TickWorkerWatchdog"/> keeps the first warning after 7.5 s.
    /// </summary>
    public sealed class TickFreezeMonitor
    {
        private static readonly Logger log = LoggerManager.Create(MethodBase.GetCurrentMethod().DeclaringType);

        public const int REPORT_AFTER_MS = 30_000;
        public const int REPEAT_AFTER_MS = 60_000;
        private const int STILL_MS = 5_000;         // The world only moves again once no thread stands still this long,
        private const int MOVING_FOR_MS = 10_000;   // and that for this long: a freed thread may run into the same lock again.
        private const int POLL_MS = 1_000;
        private const int MAX_STEP_MS = 5_000;      // A PC that slept for an hour is not an hour of freeze.
        private const int MAX_THREADS_SHOWN = 12;

        private readonly TickThreadProgress[] _threads;
        private readonly Func<int, object> _getItem;
        private readonly long _interruptAfterMs;    // 0 = never.
        private readonly Action<string> _report;
        private readonly int _pollMs;
        private readonly int _reportAfterMs;

        private readonly Lock _checkLock = new();
        private readonly Observation[] _observations;
        private bool _reporting;
        private bool _interruptUsed;
        private long _sinceReportMs;
        private long _movingMs;
        private long _frozenMs;                     // From the start of the freeze.
        private string _stage;

        private readonly ManualResetEvent _stop = new(false);
        private Thread _thread;

        private struct Observation
        {
            public long Batch;
            public int Item;
            public long StalledMs;
        }

        /// <param name="getItem">Gives the item at a position of the current batch.</param>
        /// <param name="report">For tests, as the ones after it. The log when left out.</param>
        public TickFreezeMonitor(TickThreadProgress[] threads, Func<int, object> getItem, int interruptAfterSeconds, Action<string> report = null,
            int pollMs = POLL_MS, int reportAfterMs = REPORT_AFTER_MS)
        {
            _threads = threads;
            _getItem = getItem;
            _interruptAfterMs = interruptAfterSeconds <= 0 ? 0 : Math.Max(interruptAfterSeconds * 1000L, REPORT_AFTER_MS);
            _report = report ?? LogReport;
            _observations = new Observation[threads.Length];
            _pollMs = pollMs;
            _reportAfterMs = reportAfterMs;
        }

        public void Start()
        {
            _thread = new(Run)
            {
                Name = $"{GameLoop.THREAD_NAME}_FreezeMonitor",
                IsBackground = true
            };
            _thread.Start();
        }

        public void Stop()
        {
            _stop.Set();
            _thread.Join();
            _stop.Dispose();
        }

        private void Run()
        {
            long lastCheck = Environment.TickCount64;

            while (!_stop.WaitOne(_pollMs))
            {
                long now = Environment.TickCount64;

                try
                {
                    Check(Math.Min(now - lastCheck, MAX_STEP_MS));
                }
                catch (Exception e)
                {
                    if (log.IsErrorEnabled)
                        log.Error(nameof(TickFreezeMonitor), e);
                }

                lastCheck = now;
            }
        }

        /// <summary>One look at every thread, <paramref name="elapsedMs"/> after the one before.</summary>
        public void Check(long elapsedMs)
        {
            lock (_checkLock)
            {
                int active = 0;
                long longestMs = 0;
                List<int> frozen = null;

                for (int i = 0; i < _threads.Length; i++)
                {
                    long batch = Volatile.Read(ref _threads[i].Batch);
                    int item = Volatile.Read(ref _threads[i].Item);
                    ref Observation seen = ref _observations[i];

                    if (batch != TickThreadProgress.IDLE)
                        active++;

                    if (batch == TickThreadProgress.IDLE || batch != seen.Batch || item != seen.Item)
                    {
                        seen = new() { Batch = batch, Item = item };
                        continue;
                    }

                    seen.StalledMs += elapsedMs;
                    longestMs = Math.Max(longestMs, seen.StalledMs);

                    if (seen.StalledMs >= _reportAfterMs)
                        (frozen ??= new()).Add(i);
                }

                _frozenMs = _reporting ? _frozenMs + elapsedMs : longestMs;
                _sinceReportMs += elapsedMs;

                if (frozen == null)
                {
                    _movingMs = longestMs < STILL_MS ? _movingMs + elapsedMs : 0;

                    if (_reporting && _movingMs >= MOVING_FOR_MS)
                        ReportEnd();

                    return;
                }

                _movingMs = 0;
                frozen.Sort((a, b) => _observations[b].StalledMs.CompareTo(_observations[a].StalledMs));

                if (!_reporting || _sinceReportMs >= REPEAT_AFTER_MS)
                {
                    _reporting = true;
                    _sinceReportMs = 0;
                    ReportFreeze(frozen);
                }

                // While any thread still gets through items the batch may well end by itself.
                if (_interruptAfterMs > 0 && !_interruptUsed && frozen.Count == active)
                    TryInterruptOne(frozen);
            }
        }

        private void ReportFreeze(List<int> frozen)
        {
            _stage = GameLoop.ActiveService?.ServiceName ?? "unknown stage";
            StringBuilder text = new($"SERVER_FROZEN stage={_stage} seconds={_frozenMs / 1000} threads={frozen.Count}:");

            foreach (int i in frozen.Take(MAX_THREADS_SHOWN))
                text.Append($" [{Describe(i)}]");

            if (frozen.Count > MAX_THREADS_SHOWN)
                text.Append($" and {frozen.Count - MAX_THREADS_SHOWN} more.");

            if (frozen.Any(i => !IsWaiting(i)))
                text.Append(" A busy thread is in an endless loop or a long native call, and the server can't stop either. If this goes on, restart the server.");
            else if (_interruptUsed)
                text.Append(" The one interrupt for this freeze did not end it. If this goes on, restart the server.");
            else if (_interruptAfterMs > 0)
                text.Append($" One waiting thread is interrupted once this has lasted {_interruptAfterMs / 1000} s, unless it is saving.");
            else
                text.Append(" If this goes on, restart the server.");

            _report(text.ToString());
        }

        private void ReportEnd()
        {
            _report($"SERVER_FROZEN ended stage={_stage} seconds={(_frozenMs - _movingMs) / 1000}: the world goes on.");
            _reporting = false;
            _interruptUsed = false;
        }

        private void TryInterruptOne(List<int> frozen)
        {
            // The others may only be waiting for a busy thread. Interrupting one of them would lose its item for nothing.
            if (frozen.Any(i => !IsWaiting(i)))
                return;

            foreach (int i in frozen)
            {
                if (_observations[i].StalledMs < _interruptAfterMs)
                    return; // Longest first.

                TickThreadProgress progress = _threads[i];
                Observation seen = _observations[i];

                if (seen.Item < 0)
                    continue; // Not in an item, so there is nothing to give up.

                string description = Describe(i);

                if (!progress.Gate.TryInterrupt(progress.Thread, () => IsStillAt(progress, seen)))
                    continue; // Saving, or it moved on.

                _interruptUsed = true;
                _report($"SERVER_FROZEN interrupt: sent once, to [{description}]. What it was working on is given up, the rest of the turn is not.");
                return;
            }
        }

        private string Describe(int i)
        {
            TickThreadProgress progress = _threads[i];
            Observation seen = _observations[i];
            string item;

            try
            {
                // The batch can end while we look. An item read after that belongs to another one.
                object value = seen.Item < 0 ? null : _getItem(seen.Item);
                item = seen.Item < 0 ? "between items" : IsStillAt(progress, seen) ? TickItemDescription.Of(value) : "already moved on";
            }
            catch (Exception e)
            {
                item = $"item {seen.Item}, can't be read ({e.GetType().Name})";
            }

            string state = !IsWaiting(i) ? "busy" : progress.Gate.IsClosed ? "waiting, inside a save" : "waiting";
            return $"{progress.Thread.Name}: {item}, {state}, {seen.StalledMs / 1000} s";
        }

        private bool IsWaiting(int i)
        {
            return (_threads[i].Thread.ThreadState & ThreadState.WaitSleepJoin) != 0;
        }

        private static bool IsStillAt(TickThreadProgress progress, Observation seen)
        {
            return Volatile.Read(ref progress.Batch) == seen.Batch && Volatile.Read(ref progress.Item) == seen.Item;
        }

        private static void LogReport(string text)
        {
            if (log.IsErrorEnabled)
                log.Error(text);
        }
    }
}
