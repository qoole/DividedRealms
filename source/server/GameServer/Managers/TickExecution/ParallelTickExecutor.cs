using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using DOL.Logging;

namespace DOL.GS
{
    // A very specialized thread pool, meant to be used by the game loop and its dedicated thread exclusively.
    public sealed class ParallelTickExecutor : TickExecutor
    {
        private static readonly Logger log = LoggerManager.Create(MethodBase.GetCurrentMethod().DeclaringType);

        // Shapes an inverse power-law curve for work distribution.
        // Higher values -> smaller, more numerous chunks, better for uneven workloads.
        // Lower values -> larger chunks, better for uniform workloads.
        // 2.5 is a good balance found through empirical testing.
        private const double WORK_SPLIT_BIAS_FACTOR = 2.5;
        private const int MAX_DEGREE_OF_PARALLELISM = 128;

        // Thread pool configuration and state.
        private int _degreeOfParallelism;               // Total threads, including caller.
        private int _workerCount;                       // Number of dedicated worker threads (= _degreeOfParallelism - 1).
        private double[] _workSplitBiasTable;           // Lookup table for chunk size biasing.

        // Thread management.
        private Thread[] _workers;                      // Worker threads (excludes caller).
        private long[] _workerCycle;                    // Worker cycle phase, used to detect stuck threads.
        private readonly string _threadNamePrefix;
        private TickWorkerWatchdog _watchdog;           // Monitors worker health; restarts if needed.
        private readonly TickThreadProgress[] _progress; // What each thread is working on. The last one is the caller's.
        private readonly TickFreezeMonitor _freezeMonitor;
        private CancellationTokenSource _shutdownToken;

        // Work coordination.
        private CountdownEvent _workerStartLatch;       // Signals when all workers are initialized.
        private ManualResetEventSlim[] _workReady;      // Per-worker event to trigger work.

        // Work processing.
        private WorkProcessor _workProcessor;           // Current work processor instance, reused for each execution.
        private readonly WorkState _workState = new();  // Shared state for work distribution and completion tracking.
        private readonly CountdownEvent _workCompleted = new(0);
        private SynchronizationContext _callerContext;  // Context of the caller thread.
        private Exception _workException;

        [StructLayout(LayoutKind.Explicit)]
        private class WorkState
        {
            [FieldOffset(0)]   public int RemainingWork;         // Total items left to process.
            [FieldOffset(128)] public int CompletedWorkerCount;  // Count of workers finished for current iteration.
        }

        public ParallelTickExecutor(int degreeOfParallelism, string threadNamePrefix, TickExecutorInitParams initParams, int freezeInterruptSeconds = 0)
            : base(initParams)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(degreeOfParallelism, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(degreeOfParallelism, MAX_DEGREE_OF_PARALLELISM);
            _degreeOfParallelism = degreeOfParallelism;
            _threadNamePrefix = threadNamePrefix ?? nameof(ParallelTickExecutor);
            _progress = new TickThreadProgress[degreeOfParallelism];

            for (int i = 0; i < _progress.Length; i++)
                _progress[i] = new();

            _freezeMonitor = new(_progress, index => _workProcessor.GetItem(index), freezeInterruptSeconds);
        }

        public override bool Start()
        {
            if (!base.Start())
                return false;

            Configure();
            BuildChunkDivisorTable();
            StartWorkers();
            StartWatchdog();
            _freezeMonitor.Start();
            return true;

            void Configure()
            {
                _workerCount = _degreeOfParallelism - 1;
                _workers = new Thread[_workerCount];
                _workerCycle = new long[_workerCount];
                _workerStartLatch = new(_workerCount);
                _workReady = new ManualResetEventSlim[_workerCount];

                for (int i = 0; i < _workerCount; i++)
                    _workReady[i] = new(false);

                _shutdownToken = new();
            }

            void BuildChunkDivisorTable()
            {
                _workSplitBiasTable = new double[_degreeOfParallelism + 1];

                for (int i = 1; i <= _degreeOfParallelism; i++)
                    _workSplitBiasTable[i] = Math.Pow(i, WORK_SPLIT_BIAS_FACTOR);

                _workSplitBiasTable[0] = 1; // Prevent division by zero, fallback.
            }

            void StartWorkers()
            {
                for (int i = 0; i < _workerCount; i++)
                {
                    Thread worker = new(new ParameterizedThreadStart(InitWorker))
                    {
                        Name = $"{_threadNamePrefix}_Worker_{i}",
                        IsBackground = true
                    };
                    worker.Start((i, false));
                }

                _workerStartLatch.Wait(); // If for some reason a thread fails to start, we'll be waiting here forever.
            }

            void StartWatchdog()
            {
                _watchdog = new(_workers, _workerCycle, RestartWorkers);
                _watchdog.Start();
            }
        }

        public override void ExecuteForEach<T>(List<T> items, int toExclusive, Action<T> action)
        {
            try
            {
                int count = Math.Min(items.Count, toExclusive);

                if (count <= 0)
                    return;

                // Most client stages on an offline server contain one human.
                // Do not wake eleven threads or capture execution context just
                // to process that one actor. The caller already owns context.
                if (count == 1)
                {
                    _workProcessor = WorkProcessorCache<T>.Instance.Set(items, action);
                    ExecuteSingle();
                    return;
                }

                _workProcessor = WorkProcessorCache<T>.Instance.Set(items, action);
                ExecuteForEachInternal(count);
            }
            catch (Exception e)
            {
                if (log.IsFatalEnabled)
                    log.Fatal($"Critical error encountered in \"{nameof(ParallelTickExecutor)}\"", e);

                // The owning game loop handles fatal shutdown only after all
                // workers have left this batch. A worker must never join the
                // game-loop thread while that thread is waiting for it.
                throw;
            }
            finally
            {
                _workProcessor?.Clear();
            }
        }

        public override void ExecuteForEachSharded<T>(List<T>[] shards, int[] shardStartIndices, int totalCount, Action<T> action)
        {
            try
            {
                if (totalCount <= 0)
                    return;

                if (totalCount == 1)
                {
                    _workProcessor = ShardedWorkProcessorCache<T>.Instance.Set(shards, shardStartIndices, totalCount, action);
                    ExecuteSingle();
                    return;
                }

                _workProcessor = ShardedWorkProcessorCache<T>.Instance.Set(shards, shardStartIndices, totalCount, action);
                ExecuteForEachInternal(totalCount);
            }
            catch (Exception e)
            {
                if (log.IsFatalEnabled)
                    log.Fatal($"Critical error encountered in \"{nameof(ParallelTickExecutor)}\"", e);

                // Same as ExecuteForEach: the game loop owns the shutdown.
                throw;
            }
            finally
            {
                _workProcessor?.Clear();
            }
        }

        private void ExecuteSingle()
        {
            CheckResetTick();
            _workException = null;
            TickThreadProgress progress = _progress[^1];
            progress.Begin();

            try { _workProcessor.Process(0, 1, progress, ref _workException); }
            finally { progress.End(); }

            if (_workException != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(_workException).Throw();
        }

        private void ExecuteForEachInternal(int count)
        {
            _callerContext = SynchronizationContext.Current;
            _workState.RemainingWork = count;
            _workState.CompletedWorkerCount = 0;
            _workException = null;

            // If the count is less than the degree of parallelism, only signal the required number of workers.
            // The caller thread will also be used, so in this case we need to subtract one from the amount of workers to start.
            int workersToStart = count < _degreeOfParallelism ? count - 1 : _workerCount;
            _workCompleted.Reset(workersToStart + 1);

            for (int i = 0; i < workersToStart; i++)
                _workReady[i].Set();

            TickThreadProgress progress = _progress[^1];
            progress.Begin();

            try { ProcessWorkActions(progress); }
            catch (Exception exception) { Interlocked.CompareExchange(ref _workException, exception, null); }
            finally
            {
                progress.End();
                Interlocked.Increment(ref _workState.CompletedWorkerCount);
                _workCompleted.Signal();
            }

            // Brief adaptive spinning is built into CountdownEvent. Longer
            // waits park the caller, leaving CPU capacity for the workers,
            // network and database instead of burning a core at a barrier.
            long waitStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            _workCompleted.Wait();
            GameLoopWorkMetrics.RecordBarrierWait(waitStarted);
            if (_workException != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(_workException).Throw();
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposing)
                return;

            _freezeMonitor.Stop();
            _watchdog.Stop();
            _workerStartLatch.Wait(); // Make sure any worker being (re)started has finished.
            _shutdownToken.Cancel();

            for (int i = 0; i < _workers.Length; i++)
            {
                Thread worker = _workers[i];

                if (worker != null && Thread.CurrentThread != worker && worker.IsAlive)
                    worker.Join();
            }
            foreach (ManualResetEventSlim ready in _workReady) ready.Dispose();
            _workCompleted.Dispose();
            _workerStartLatch.Dispose();
            _shutdownToken.Dispose();
        }

        protected override void InitWorker(object obj)
        {
            (int Id, _) = ((int, bool)) obj;
            _workers[Id] = Thread.CurrentThread;
            _workerCycle[Id] = TickWorkerWatchdog.IDLE_CYCLE;
            base.InitWorker(obj);
            _workerStartLatch.Signal();
            RunWorkerLoop(Id, _shutdownToken.Token);
        }

        private void RestartWorkers(List<int> _workersToRestart)
        {
            _workerStartLatch = new(_workersToRestart.Count);

            foreach (int id in _workersToRestart)
            {
                if (log.IsWarnEnabled)
                    log.Warn($"Restarting thread \"{_workers[id].Name}\"");

                _workers[id] = null;
                Thread newThread = new(new ParameterizedThreadStart(InitWorker))
                {
                    Name = $"{_threadNamePrefix}_Worker_{id}",
                    IsBackground = true,
                };
                newThread.Start((id, true));
            }
        }

        private void RunWorkerLoop(int id, CancellationToken cancellationToken)
        {
            ManualResetEventSlim workReady = _workReady[id];
            TickThreadProgress progress = _progress[id];
            ref long workerCycle = ref _workerCycle[id];
            long cycle = TickWorkerWatchdog.IDLE_CYCLE;

            while (Volatile.Read(ref _running))
            {
                bool participating = false;
                try
                {
                    workReady.Wait(cancellationToken);
                    participating = true;
                    workerCycle = ++cycle;
                    progress.Begin();
                    ProcessWorkActions(progress);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ThreadInterruptedException)
                {
                    if (log.IsWarnEnabled)
                        log.Warn($"Thread \"{Thread.CurrentThread.Name}\" was interrupted");
                    // A watchdog interrupt can arrive after work has finished,
                    // at the next idle wait. Keep this worker available: exiting
                    // and clearing an unconsumed signal strands the next batch.
                    continue;
                }
                catch (Exception e)
                {
                    if (log.IsFatalEnabled)
                        log.Fatal($"Critical error encountered in \"{nameof(ParallelTickExecutor)}\"", e);

                    Interlocked.CompareExchange(ref _workException, e, null);
                }
                finally
                {
                    workerCycle = TickWorkerWatchdog.IDLE_CYCLE;
                    if (participating)
                    {
                        progress.End();
                        workReady.Reset();
                        Interlocked.Increment(ref _workState.CompletedWorkerCount);
                        _workCompleted.Signal();
                    }
                }
            }

            if (log.IsInfoEnabled)
                log.Info($"Thread \"{Thread.CurrentThread.Name}\" is stopping");
        }

        private void ProcessWorkActions(TickThreadProgress progress)
        {
            SynchronizationContext previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(_callerContext);

            try
            {
                CheckResetTick();
                int remainingWork = Volatile.Read(ref _workState.RemainingWork);

                while (remainingWork > 0)
                {
                    int workersRemaining = _degreeOfParallelism - Volatile.Read(ref _workState.CompletedWorkerCount);
                    int chunkSize = (int) (remainingWork / _workSplitBiasTable[workersRemaining]);

                    if (chunkSize < 1)
                        chunkSize = 1;

                    // Never strand a large tail on one worker when the remaining
                    // items include uneven-cost bot decisions or navigation jobs.
                    chunkSize = Math.Min(chunkSize, 32);

                    int start = Interlocked.Add(ref _workState.RemainingWork, -chunkSize);
                    int end = start + chunkSize;

                    if (end < 1)
                        break;

                    if (start < 0)
                        start = 0;

                    // Processors record an item's exception and carry on with the next one.
                    _workProcessor.Process(start, end, progress, ref _workException);

                    // start is the number of unclaimed items, not an inclusive
                    // item index. Subtracting one can strand item zero when only
                    // one worker remains. Re-read shared work after every chunk.
                    remainingWork = Volatile.Read(ref _workState.RemainingWork);
                }
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
        }

        private static class WorkProcessorCache<T>
        {
            public static readonly WorkProcessor<T> Instance = new();
        }

        private static class ShardedWorkProcessorCache<T>
        {
            public static readonly ShardedWorkProcessor<T> Instance = new();
        }

        private sealed class WorkProcessor<T> : WorkProcessor
        {
            private List<T> _items;
            private Action<T> _action;

            public WorkProcessor() { }

            public WorkProcessor<T> Set(List<T> items, Action<T> action)
            {
                _items = items;
                _action = action;
                return this;
            }

            public override void Process(int start, int end, TickThreadProgress progress, ref Exception firstException)
            {
                for (int i = start; i < end; i++)
                    Invoke(_action, _items[i], i, progress, ref firstException);
            }

            public override object GetItem(int index)
            {
                return _items[index];
            }

            public override void Clear()
            {
                _items = null;
                _action = null;
            }
        }

        private sealed class ShardedWorkProcessor<T> : WorkProcessor
        {
            private List<T>[] _shards;
            private int[] _shardStartIndices; 
            private int _totalCount;
            private Action<T> _action;

            public ShardedWorkProcessor<T> Set(
                List<T>[] shards,
                int[] shardStartIndices,
                int totalCount,
                Action<T> action)
            {
                _shards = shards;
                _shardStartIndices = shardStartIndices;
                _totalCount = totalCount;
                _action = action;
                return this;
            }

            public override void Process(int start, int end, TickThreadProgress progress, ref Exception firstException)
            {
                int currentShardIdx = _shardStartIndices.Length - 1;

                while (currentShardIdx > 0 && start < _shardStartIndices[currentShardIdx])
                    currentShardIdx--;

                int itemsLeft = end - start;
                int localIdx = start - _shardStartIndices[currentShardIdx];

                while (itemsLeft > 0)
                {
                    int shardValidCount;

                    // Derive the exact number of valid items in this shard using the boundaries.
                    if (currentShardIdx < _shardStartIndices.Length - 1)
                        shardValidCount = _shardStartIndices[currentShardIdx + 1] - _shardStartIndices[currentShardIdx];
                    else
                        shardValidCount = _totalCount - _shardStartIndices[currentShardIdx];

                    int availableInShard = shardValidCount - localIdx;
                    int itemsToProcess = Math.Min(itemsLeft, availableInShard);

                    if (itemsToProcess <= 0)
                    {
                        currentShardIdx++;
                        localIdx = 0;
                        continue;
                    }

                    List<T> currentShard = _shards[currentShardIdx];

                    for (int i = 0; i < itemsToProcess; i++)
                        Invoke(_action, currentShard[localIdx + i], end - itemsLeft + i, progress, ref firstException);

                    itemsLeft -= itemsToProcess;
                    currentShardIdx++;
                    localIdx = 0;
                }
            }

            public override object GetItem(int index)
            {
                int shard = _shardStartIndices.Length - 1;

                while (shard > 0 && index < _shardStartIndices[shard])
                    shard--;

                return _shards[shard][index - _shardStartIndices[shard]];
            }

            public override void Clear()
            {
                _shards = null;
                _shardStartIndices = null;
                _action = null;
            }
        }

        private abstract class WorkProcessor
        {
            public abstract void Process(int start, int end, TickThreadProgress progress, ref Exception firstException);
            public abstract object GetItem(int index); // For the freeze monitor, from its own thread.
            public abstract void Clear();

            protected static void Invoke<T>(Action<T> action, T item, int index, TickThreadProgress progress, ref Exception firstException)
            {
                progress.Item = index;

                try
                {
                    action(item);
                }
                catch (Exception exception)
                {
                    // Given up by the freeze monitor. Only this item is lost: an error here would stop the server.
                    if (progress.Gate.Settle())
                    {
                        if (log.IsErrorEnabled)
                            log.Error($"Item {index} was interrupted and given up", exception);

                        return;
                    }

                    // Finish the batch barrier, then propagate on its
                    // owner. Never replay a partially executed action.
                    Interlocked.CompareExchange(ref firstException, exception, null);
                }

                // The item caught the interrupt itself, or ended before it landed. Don't let it reach the next item.
                if (progress.Gate.WasInterrupted)
                    progress.Gate.Settle();
            }
        }
    }
}
