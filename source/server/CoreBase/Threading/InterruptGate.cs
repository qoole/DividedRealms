using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DOL.Threading
{
    /// <summary>
    /// Says when a thread may be interrupted. It is closed until its thread opens it for work that may be lost, and a
    /// database save closes it again (<see cref="Protect"/>). The check and the interrupt are one step: whoever closes
    /// the gate first waits for an interrupt that is being sent and takes it out, so none can land behind a closed gate.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 128)] // Not on the same cache line as another thread's gate.
    public sealed class InterruptGate
    {
        private const int OPEN = 0;     // Above 0: closed, the number of nested closes.
        private const int SENDING = -1;
        private const int SENT = -2;

        [ThreadStatic] private static InterruptGate _current;

        [FieldOffset(64)] private int _state = 1;
        [FieldOffset(68)] private bool _wasInterrupted;

        public static InterruptGate ForCurrentThread()
        {
            return _current ??= new();
        }

        /// <summary>
        /// Keeps the calling thread from being interrupted until the result is disposed. Does nothing on a thread
        /// without a gate, because nothing interrupts those.
        /// </summary>
        public static Protection Protect()
        {
            InterruptGate gate = _current;
            gate?.Close();
            return new(gate);
        }

        public bool IsClosed => Volatile.Read(ref _state) > OPEN;

        // Only for the owner. True until Settle, also when the interrupt was already thrown and caught.
        public bool WasInterrupted => _wasInterrupted;

        // Only for the owner.
        public void Open()
        {
            // Nobody else writes the state while it is above 0.
            Volatile.Write(ref _state, _state - 1);
        }

        // Only for the owner.
        public void Close()
        {
            while (true)
            {
                int state = WaitWhileSending();

                if (state > OPEN)
                {
                    Volatile.Write(ref _state, state + 1);
                    return;
                }

                if (state == SENT)
                    TakePendingInterrupt();

                if (Interlocked.CompareExchange(ref _state, 1, state) == state)
                    return;
            }
        }

        /// <summary>
        /// Only for the owner: ends the effect of an interrupt sent since the last call, thrown or not.
        /// </summary>
        /// <returns>Whether there was one.</returns>
        public bool Settle()
        {
            if (!_wasInterrupted)
                return false;

            if (WaitWhileSending() == SENT)
            {
                TakePendingInterrupt();
                Volatile.Write(ref _state, OPEN);
            }

            _wasInterrupted = false;
            return true;
        }

        /// <summary>
        /// Interrupts the owner if its gate is open and <paramref name="stillNeeded"/> says so once the gate is held.
        /// </summary>
        public bool TryInterrupt(Thread owner, Func<bool> stillNeeded)
        {
            if (Interlocked.CompareExchange(ref _state, SENDING, OPEN) != OPEN)
                return false;

            int newState = OPEN;

            try
            {
                if (!stillNeeded())
                    return false;

                _wasInterrupted = true;
                newState = SENT;
                owner.Interrupt();
                return true;
            }
            finally
            {
                Volatile.Write(ref _state, newState);
            }
        }

        private int WaitWhileSending()
        {
            int state;

            // Yield, unlike a sleep or a wait, can't throw the interrupt that is on its way.
            while ((state = Volatile.Read(ref _state)) == SENDING)
                Thread.Yield();

            return state;
        }

        private static void TakePendingInterrupt()
        {
            try
            {
                Thread.Sleep(1);
            }
            catch (ThreadInterruptedException) { }
        }

        public readonly struct Protection : IDisposable
        {
            private readonly InterruptGate _gate;

            internal Protection(InterruptGate gate)
            {
                _gate = gate;
            }

            public void Dispose()
            {
                _gate?.Open();
            }
        }
    }
}
