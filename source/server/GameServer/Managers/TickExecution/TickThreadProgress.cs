using System.Runtime.InteropServices;
using System.Threading;
using DOL.Threading;

namespace DOL.GS
{
    /// <summary>
    /// What one thread of a parallel executor is working on. Written by that thread, read by <see cref="TickFreezeMonitor"/>.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 256)] // Written for every item: must not share a cache line with another thread's.
    public sealed class TickThreadProgress
    {
        public const long IDLE = -1;

        [FieldOffset(128)] public int Item = -1;    // Position in the batch of the item in hand.
        [FieldOffset(136)] public long Batch = IDLE; // Different for every batch this thread takes part in.
        [FieldOffset(144)] private long _batchCount;
        [FieldOffset(152)] public Thread Thread;
        [FieldOffset(160)] public InterruptGate Gate;

        // Between Begin and End the thread may be interrupted, except where InterruptGate.Protect is in force.
        public void Begin()
        {
            Thread thread = Thread.CurrentThread;

            if (Thread != thread)
            {
                Gate = InterruptGate.ForCurrentThread();
                Thread = thread;
            }

            Item = -1;
            Volatile.Write(ref Batch, ++_batchCount);
            Gate.Open();
        }

        public void End()
        {
            Gate.Close();
            Gate.Settle();
            Volatile.Write(ref Batch, IDLE);
        }
    }
}
