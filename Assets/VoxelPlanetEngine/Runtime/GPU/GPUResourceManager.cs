using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelPlanetEngine.GPU
{
    /// <summary>
    /// Owns every GPU resource of the engine: one budgeted pool, one dispatch queue and
    /// a registry of named persistent buffers. Systems never create buffers directly -
    /// they ask for a persistent buffer by name, which is resized only when a larger
    /// size class is required and is never re-allocated per frame.
    /// </summary>
    public sealed class GPUResourceManager : IDisposable
    {
        sealed class PersistentEntry
        {
            public ComputeBuffer Buffer;
            public int Stride;
            public ComputeBufferType Type;
        }

        readonly Dictionary<string, PersistentEntry> _persistent = new Dictionary<string, PersistentEntry>(16);
        readonly GPUCapabilities _capabilities;
        readonly GPUBufferPool _pool;
        readonly GPUComputeDispatcher _dispatcher;

        bool _disposed;
        int _resizes;

        /// <summary>Small per-type scratch array: uploading one struct allocates nothing.</summary>
        static class Scratch<T> where T : struct
        {
            public static readonly T[] One = new T[1];
        }

        public GPUResourceManager(in GPUCapabilities capabilities, float vramFraction = 0.25f)
        {
            _capabilities = capabilities;
            _pool = new GPUBufferPool(capabilities.SuggestedBudgetBytes(vramFraction));
            _dispatcher = new GPUComputeDispatcher(capabilities);
        }

        public GPUCapabilities Capabilities => _capabilities;
        public GPUBufferPool Pool => _pool;
        public GPUComputeDispatcher Dispatcher => _dispatcher;
        public long MemoryBudgetBytes => _pool.BudgetBytes;
        public long MemoryInUseBytes => _pool.InUseBytes;
        public int PersistentBufferCount => _persistent.Count;
        public int ResizeCount => _resizes;
        public bool IsDisposed => _disposed;

        /// <summary>
        /// Returns a stable buffer with at least <paramref name="elements"/> elements.
        /// The same buffer instance is returned while it is large enough, which keeps
        /// bindings valid; it is replaced only when a bigger size class is needed.
        /// </summary>
        public ComputeBuffer GetPersistent(string name, int elements, int stride, ComputeBufferType type)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(GPUResourceManager));
            }
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("Persistent buffer needs a name.", nameof(name));
            }

            if (_persistent.TryGetValue(name, out PersistentEntry entry))
            {
                if (entry.Buffer != null && entry.Buffer.count >= elements && entry.Stride == stride && entry.Type == type)
                {
                    return entry.Buffer;
                }

                if (entry.Buffer != null)
                {
                    _pool.Release(entry.Buffer);
                    entry.Buffer = null;
                }
                _resizes++;
            }
            else
            {
                entry = new PersistentEntry { Stride = stride, Type = type };
                _persistent.Add(name, entry);
            }

            entry.Buffer = _pool.Acquire(elements, stride, type);
            entry.Stride = stride;
            entry.Type = type;
            return entry.Buffer;
        }

        public bool TryGetPersistent(string name, out ComputeBuffer buffer)
        {
            if (_persistent.TryGetValue(name, out PersistentEntry entry) && entry.Buffer != null)
            {
                buffer = entry.Buffer;
                return true;
            }
            buffer = null;
            return false;
        }

        /// <summary>Uploads a single struct without allocating managed memory.</summary>
        public void Upload<T>(ComputeBuffer buffer, T value) where T : struct
        {
            Scratch<T>.One[0] = value;
            buffer.SetData(Scratch<T>.One);
        }

        /// <summary>Uploads a struct array; the array itself is the caller's buffer.</summary>
        public void Upload<T>(ComputeBuffer buffer, T[] values) where T : struct
        {
            buffer.SetData(values);
        }

        /// <summary>Releases a named persistent buffer back to the pool.</summary>
        public void ReleasePersistent(string name)
        {
            if (_persistent.TryGetValue(name, out PersistentEntry entry))
            {
                if (entry.Buffer != null)
                {
                    _pool.Release(entry.Buffer);
                }
                _persistent.Remove(name);
            }
        }

        public string GetMemoryReport()
        {
            return $"VoxelPlanet GPU: budget {MemoryBudgetBytes / (1024 * 1024)} MB, " +
                   $"in use {MemoryInUseBytes / (1024.0 * 1024.0):F1} MB, " +
                   $"persistent {PersistentBufferCount} buffers, resizes {_resizes} | {_pool.GetStats()}";
        }

        /// <summary>
        /// Verifies that the runtime can actually run the engine and returns a detailed
        /// report. A non-null return value means the GPU path must not be used.
        /// </summary>
        public static string VerifyEnvironment(out GPUCapabilities capabilities)
        {
            capabilities = GPUCapabilities.Detect();
            string structError = GPUStructLayouts.Validate();
            if (structError != null)
            {
                return structError;
            }
            if (!capabilities.SupportsCompute)
            {
                return capabilities.UnsupportedReason;
            }
            return null;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            _dispatcher.Dispose();
            foreach (PersistentEntry entry in _persistent.Values)
            {
                if (entry.Buffer != null)
                {
                    _pool.Release(entry.Buffer);
                    entry.Buffer = null;
                }
            }
            _persistent.Clear();
            _pool.Dispose();
        }
    }
}
