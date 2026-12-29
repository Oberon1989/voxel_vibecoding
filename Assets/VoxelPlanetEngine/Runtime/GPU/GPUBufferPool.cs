using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelPlanetEngine.GPU
{
    /// <summary>Thrown when an allocation would exceed the GPU memory budget.</summary>
    public class GPUBufferOverflowException : Exception
    {
        public GPUBufferOverflowException(string message) : base(message) { }
    }

    /// <summary>
    /// Size-classed pool of persistent <see cref="ComputeBuffer"/>s with a hard memory
    /// budget. Buffers are recycled by (stride, type, size class) so steady-state
    /// streaming never allocates new GPU memory and never stalls on driver allocation.
    /// </summary>
    public sealed class GPUBufferPool : IDisposable
    {
        readonly struct BufferKey : IEquatable<BufferKey>
        {
            public readonly int Stride;
            public readonly int BufferType;
            public readonly int SizeClass;

            public BufferKey(int stride, ComputeBufferType type, int sizeClass)
            {
                Stride = stride;
                BufferType = (int)type;
                SizeClass = sizeClass;
            }

            public bool Equals(BufferKey other) =>
                Stride == other.Stride && BufferType == other.BufferType && SizeClass == other.SizeClass;

            public override bool Equals(object obj) => obj is BufferKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    return (Stride * 397) ^ BufferType ^ (SizeClass * 31);
                }
            }
        }

        sealed class Entry
        {
            public ComputeBuffer Buffer;
            public BufferKey Key;
            public int SizeClass;
            public int Stride;
            public bool InUse;
        }

        readonly Dictionary<BufferKey, Stack<Entry>> _free = new Dictionary<BufferKey, Stack<Entry>>(32);
        readonly Dictionary<ComputeBuffer, Entry> _entries = new Dictionary<ComputeBuffer, Entry>(64);

        long _budgetBytes;
        long _inUseBytes;
        long _freeBytes;

        int _cacheHits;
        int _cacheMisses;
        int _overflows;
        int _buffersCreated;
        int _inUseCount;
        int _freeCount;
        bool _disposed;

        public const int MinSizeClass = 64;

        public GPUBufferPool(long budgetBytes)
        {
            _budgetBytes = Math.Max(budgetBytes, 16L * 1024L * 1024L);
        }

        /// <summary>Hard limit for resident GPU buffers (in use + cached free).</summary>
        public long BudgetBytes
        {
            get => _budgetBytes;
            set
            {
                _budgetBytes = Math.Max(value, 16L * 1024L * 1024L);
                TrimToBudget();
            }
        }

        public long InUseBytes => _inUseBytes;
        public long FreeBytes => _freeBytes;
        public long TotalBytes => _inUseBytes + _freeBytes;
        public int CacheHits => _cacheHits;
        public int CacheMisses => _cacheMisses;
        public int Overflows => _overflows;
        public int BuffersCreated => _buffersCreated;
        public int InUseBufferCount => _inUseCount;
        public int FreeBufferCount => _freeCount;

        /// <summary>
        /// Rounds an element count up to its power-of-two size class (minimum 64).
        /// Pure function: covered by GPUBufferPoolTests without touching a GPU.
        /// </summary>
        public static int SizeClassFor(int elements)
        {
            if (elements <= MinSizeClass)
            {
                return MinSizeClass;
            }

            int size = MinSizeClass;
            while (size < elements)
            {
                int next = size << 1;
                if (next <= size)
                {
                    return int.MaxValue; // overflow guard
                }
                size = next;
            }
            return size;
        }

        /// <summary>Bytes a pooled buffer of the given size class and stride occupies.</summary>
        public static long BytesFor(int sizeClass, int stride) => (long)sizeClass * stride;

        /// <summary>Total resident bytes a request will need after pooling.</summary>
        public long BytesRequiredFor(int elements, int stride) => BytesFor(SizeClassFor(elements), stride);

        public ComputeBuffer Acquire(int elements, int stride, ComputeBufferType type)
        {
            if (!TryAcquire(elements, stride, type, out ComputeBuffer buffer))
            {
                _overflows++;
                throw new GPUBufferOverflowException(
                    $"GPU buffer request of {elements} x {stride} B ({BytesRequiredFor(elements, stride) / (1024 * 1024)} MB) " +
                    $"would exceed the {_budgetBytes / (1024 * 1024)} MB budget " +
                    $"(in use {_inUseBytes / (1024 * 1024)} MB, cached {_freeBytes / (1024 * 1024)} MB).");
            }
            return buffer;
        }

        /// <summary>
        /// Non-throwing allocation used on hot paths. Returns false when the request
        /// would exceed the budget; callers must handle it (streaming throttles, the
        /// debug visualiser disables itself) rather than dropping geometry silently.
        /// </summary>
        public bool TryAcquire(int elements, int stride, ComputeBufferType type, out ComputeBuffer buffer)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(GPUBufferPool));
            }
            if (elements <= 0 || stride <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(elements), "Buffer element count and stride must be positive.");
            }

            int sizeClass = SizeClassFor(elements);
            var key = new BufferKey(stride, type, sizeClass);

            if (_free.TryGetValue(key, out Stack<Entry> stack) && stack.Count > 0)
            {
                Entry recycled = stack.Pop();
                recycled.InUse = true;
                _freeCount--;
                _inUseCount++;
                _freeBytes -= BytesFor(sizeClass, stride);
                _inUseBytes += BytesFor(sizeClass, stride);
                _cacheHits++;
                buffer = recycled.Buffer;
                return true;
            }

            long bytes = BytesFor(sizeClass, stride);
            if (_inUseBytes + _freeBytes + bytes > _budgetBytes)
            {
                if (!TrimToBudget(bytes - (_budgetBytes - (_inUseBytes + _freeBytes))))
                {
                    buffer = null;
                    return false;
                }
                if (_inUseBytes + _freeBytes + bytes > _budgetBytes)
                {
                    buffer = null;
                    return false;
                }
            }

            var entry = new Entry
            {
                Buffer = new ComputeBuffer(sizeClass, stride, type),
                Key = key,
                SizeClass = sizeClass,
                Stride = stride,
                InUse = true
            };

            _entries.Add(entry.Buffer, entry);
            _cacheMisses++;
            _buffersCreated++;
            _inUseCount++;
            _inUseBytes += bytes;
            buffer = entry.Buffer;
            return true;
        }

        /// <summary>Returns a buffer to the pool. Double releases are rejected loudly.</summary>
        public void Release(ComputeBuffer buffer)
        {
            if (buffer == null || _disposed)
            {
                return;
            }

            if (!_entries.TryGetValue(buffer, out Entry entry))
            {
                Debug.LogWarning("[VoxelPlanetEngine] Release of a buffer that does not belong to this pool; ignoring.");
                return;
            }

            if (!entry.InUse)
            {
                Debug.LogError("[VoxelPlanetEngine] Double release of a pooled GPU buffer detected; ignoring.");
                return;
            }

            entry.InUse = false;
            _inUseCount--;
            _freeCount++;
            long bytes = BytesFor(entry.SizeClass, entry.Stride);
            _inUseBytes -= bytes;
            _freeBytes += bytes;

            if (!_free.TryGetValue(entry.Key, out Stack<Entry> stack))
            {
                stack = new Stack<Entry>(8);
                _free.Add(entry.Key, stack);
            }
            stack.Push(entry);
        }

        /// <summary>
        /// Pops cached free buffers until the budget has room for <paramref name="requiredBytes"/>.
        /// Returns false when even an empty cache cannot satisfy the request.
        /// </summary>
        public bool TrimToBudget(long requiredBytes = 0)
        {
            long needed = requiredBytes - (_budgetBytes - (_inUseBytes + _freeBytes));
            if (needed <= 0)
            {
                return true;
            }

            foreach (Stack<Entry> stack in _free.Values)
            {
                while (needed > 0 && stack.Count > 0)
                {
                    Entry entry = stack.Pop();
                    long bytes = BytesFor(entry.SizeClass, entry.Stride);
                    _freeBytes -= bytes;
                    _freeCount--;
                    _entries.Remove(entry.Buffer);
                    entry.Buffer.Release();
                    needed -= bytes;
                }
                if (needed <= 0)
                {
                    break;
                }
            }

            return needed <= 0;
        }

        public string GetStats()
        {
            return $"GPU pool: budget {_budgetBytes / (1024 * 1024)} MB, in use {_inUseBytes / (1024.0 * 1024.0):F1} MB " +
                   $"({_inUseCount} buffers), cached {_freeBytes / (1024.0 * 1024.0):F1} MB ({_freeCount} buffers), " +
                   $"created {_buffersCreated}, hits {_cacheHits}, misses {_cacheMisses}, overflows {_overflows}";
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            foreach (Entry entry in _entries.Values)
            {
                entry.Buffer?.Release();
            }

            _entries.Clear();
            _free.Clear();
            _inUseBytes = 0;
            _freeBytes = 0;
            _inUseCount = 0;
            _freeCount = 0;
        }
    }
}
