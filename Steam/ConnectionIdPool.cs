using System.Collections.Generic;
using System.Diagnostics;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Hands out FishNet connection ids, holding a returned id back for a while before it is used again.
    /// </summary>
    /// <remarks>
    /// An id reused at once could carry a late message, or a late lookup by game code, to a different player.
    /// </remarks>
    internal sealed class ConnectionIdPool
    {
        private readonly Queue<ReturnedId> _returnedIds = new();
        private readonly long _holdTicks;
        private int _nextId;

        /// <summary>
        /// How long a returned id is held back by default.
        /// </summary>
        internal const double DefaultHoldSeconds = 5 * 60;

        internal ConnectionIdPool(double holdSeconds = DefaultHoldSeconds) => _holdTicks = (long)(holdSeconds * Stopwatch.Frequency);

        /// <summary>
        /// Takes an id: the oldest returned one once its hold has passed, else a new one.
        /// </summary>
        internal int Rent()
        {
            if (_returnedIds.Count > 0 && Stopwatch.GetTimestamp() >= _returnedIds.Peek().ReusableTimestamp)
                return _returnedIds.Dequeue().Id;

            // FishNet keeps int.MaxValue for its simulated client, so ids stop short of it.
            return _nextId < int.MaxValue - 1 ? _nextId++ : -1;
        }

        /// <summary>
        /// Gives an id back, to be reused once its hold has passed.
        /// </summary>
        internal void Return(int id) => _returnedIds.Enqueue(new ReturnedId(id, Stopwatch.GetTimestamp() + _holdTicks));

        /// <summary>
        /// Starts over from zero, for a new server session.
        /// </summary>
        internal void Reset()
        {
            _returnedIds.Clear();
            _nextId = 0;
        }

        private readonly struct ReturnedId
        {
            public readonly int Id;
            public readonly long ReusableTimestamp;

            public ReturnedId(int id, long reusableTimestamp)
            {
                Id = id;
                ReusableTimestamp = reusableTimestamp;
            }
        }
    }
}
