using System.Threading;

namespace Overwound.Core
{
    /// <summary>Bounded single-producer single-consumer queue. No locks and no allocation after construction.</summary>
    public sealed class SpscQueue<T> where T : struct
    {
        readonly T[] _items;
        readonly int _mask;
        int _head, _tail;

        public SpscQueue(int capacityPowerOfTwo)
        {
            if (capacityPowerOfTwo < 2 || (capacityPowerOfTwo & (capacityPowerOfTwo - 1)) != 0)
                throw new System.ArgumentException("capacity must be a power of two");
            _items = new T[capacityPowerOfTwo];
            _mask = capacityPowerOfTwo - 1;
        }

        public bool TryEnqueue(in T item)
        {
            int tail = _tail;
            if (tail - Volatile.Read(ref _head) > _mask) return false;
            _items[tail & _mask] = item;
            Volatile.Write(ref _tail, tail + 1);
            return true;
        }

        public bool TryDequeue(out T item)
        {
            int head = _head;
            if (head == Volatile.Read(ref _tail)) { item = default; return false; }
            item = _items[head & _mask];
            Volatile.Write(ref _head, head + 1);
            return true;
        }
    }
}
