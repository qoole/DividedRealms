using System;
using System.Reflection;
using DOL.GS.ServerProperties;
using DOL.Logging;

namespace DOL.GS
{
    public static class TickExecutorFactory
    {
        private static readonly Logger log = LoggerManager.Create(MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The executor the server's settings ask for.</summary>
        public static TickExecutor Create(int degreeOfParallelism, string threadNamePrefix, TickExecutorInitParams initParams)
        {
            return degreeOfParallelism == 1
                ? new SerialTickExecutor(initParams)
                : CreateParallel(degreeOfParallelism, threadNamePrefix, initParams,
                    Properties.GAME_LOOP_SHARED_WORKER_SEMAPHORE, Properties.GAME_LOOP_FREEZE_INTERRUPT_SECONDS);
        }

        /// <param name="sharedSemaphore">OpenDAoC-Core's way of waking workers instead of ours.</param>
        /// <param name="freezeInterruptSeconds">0 = never interrupt a frozen tick. Always off with the shared semaphore.</param>
        public static TickExecutor CreateParallel(
            int degreeOfParallelism,
            string threadNamePrefix,
            TickExecutorInitParams initParams,
            bool sharedSemaphore,
            int freezeInterruptSeconds)
        {
            string wakeUp = sharedSemaphore ? "one shared semaphore, spinning main thread" : "own signal per worker, resting main thread";
            string interrupt = freezeInterruptSeconds <= 0 || sharedSemaphore ? "off" : $"after {Math.Max(freezeInterruptSeconds, TickFreezeMonitor.REPORT_AFTER_MS / 1000)} s";

            if (log.IsInfoEnabled)
                log.Info($"Tick workers: {degreeOfParallelism - 1}, woken by {wakeUp}. Interrupt of a frozen tick: {interrupt}.");

            if (!sharedSemaphore)
                return new ParallelTickExecutor(degreeOfParallelism, threadNamePrefix, initParams, freezeInterruptSeconds);

            if (freezeInterruptSeconds > 0 && log.IsWarnEnabled)
                log.Warn("game_loop_freeze_interrupt_seconds is ignored: with game_loop_shared_worker_semaphore on, an interrupted worker could cost the next turn its wake-up.");

            return new SharedSemaphoreTickExecutor(degreeOfParallelism, threadNamePrefix, initParams);
        }
    }
}
