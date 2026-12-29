using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace VoxelPlanetEngine.GPU
{
    /// <summary>
    /// Ordered GPU work queue. Systems enqueue dispatches while building the frame's
    /// work, the main loop flushes them once. Ordering inside the queue defines the
    /// dependency order (Unity inserts UAV barriers automatically between dispatches that
    /// write and read the same resource), and outdated jobs can be cancelled by label,
    /// which the streaming stage relies on when the camera moves.
    ///
    /// Bindings are captured per dispatch: <c>ComputeShader.SetBuffer</c> stores state on
    /// the shader asset, so two queued dispatches that bind the same name would otherwise
    /// both execute with the *last* binding. <see cref="Enqueue"/> returns a builder that
    /// records the bindings for exactly that dispatch.
    /// </summary>
    public sealed class GPUComputeDispatcher : IDisposable
    {
        readonly struct BufferBinding
        {
            public readonly string Name;
            public readonly ComputeBuffer Buffer;

            public BufferBinding(string name, ComputeBuffer buffer)
            {
                Name = name;
                Buffer = buffer;
            }
        }

        readonly struct IntBinding
        {
            public readonly string Name;
            public readonly int Value;

            public IntBinding(string name, int value)
            {
                Name = name;
                Value = value;
            }
        }

        readonly struct FloatBinding
        {
            public readonly string Name;
            public readonly float Value;

            public FloatBinding(string name, float value)
            {
                Name = name;
                Value = value;
            }
        }

        readonly struct GraphicsBufferBinding
        {
            public readonly string Name;
            public readonly GraphicsBuffer Buffer;

            public GraphicsBufferBinding(string name, GraphicsBuffer buffer)
            {
                Name = name;
                Buffer = buffer;
            }
        }

        sealed class Pending
        {
            public ComputeShader Shader;
            public int Kernel;
            public int GroupsX;
            public int GroupsY;
            public int GroupsZ;
            public string Label;
            public readonly List<BufferBinding> Buffers = new List<BufferBinding>(8);
            public readonly List<GraphicsBufferBinding> GraphicsBuffers = new List<GraphicsBufferBinding>(2);
            public readonly List<IntBinding> Ints = new List<IntBinding>(2);
            public readonly List<FloatBinding> Floats = new List<FloatBinding>(2);

            public void Reset(ComputeShader shader, int kernel, int gx, int gy, int gz, string label)
            {
                Shader = shader;
                Kernel = kernel;
                GroupsX = gx;
                GroupsY = gy;
                GroupsZ = gz;
                Label = label;
                Buffers.Clear();
                GraphicsBuffers.Clear();
                Ints.Clear();
                Floats.Clear();
            }
        }

        /// <summary>
        /// Declares the bindings of one queued dispatch. All methods are no-ops when the
        /// dispatch was rejected, so call sites never need to null-check the queue state.
        /// </summary>
        public readonly struct DispatchBuilder
        {
            readonly GPUComputeDispatcher _owner;
            readonly int _index;

            public DispatchBuilder(GPUComputeDispatcher owner, int index)
            {
                _owner = owner;
                _index = index;
            }

            public DispatchBuilder Buffer(string name, ComputeBuffer buffer)
            {
                _owner?.AddBufferBinding(_index, name, buffer);
                return this;
            }

            public DispatchBuilder Buffer(string name, GraphicsBuffer buffer)
            {
                _owner?.AddGraphicsBufferBinding(_index, name, buffer);
                return this;
            }

            public DispatchBuilder Int(string name, int value)
            {
                _owner?.AddIntBinding(_index, name, value);
                return this;
            }

            public DispatchBuilder Float(string name, float value)
            {
                _owner?.AddFloatBinding(_index, name, value);
                return this;
            }
        }

        readonly List<Pending> _pending = new List<Pending>(64);
        readonly Stack<Pending> _recycled = new Stack<Pending>(32);
        readonly Dictionary<string, ProfilerMarker> _markers = new Dictionary<string, ProfilerMarker>(16);
        readonly GPUCapabilities _capabilities;

        int _dropped;
        int _dispatchedThisFrame;
        long _totalDispatches;
        long _totalGroups;
        bool _disposed;

        public GPUComputeDispatcher(in GPUCapabilities capabilities)
        {
            _capabilities = capabilities;
        }

        public int PendingCount => _pending.Count;
        public int DispatchedThisFrame => _dispatchedThisFrame;
        public long TotalDispatches => _totalDispatches;
        public long TotalGroups => _totalGroups;
        public int DroppedDispatches => _dropped;
        public int PooledDispatchObjects => _recycled.Count;

        /// <summary>
        /// Queues a dispatch. Invalid work (null shader, negative kernel, zero groups) is
        /// counted as dropped instead of throwing, so one broken system cannot stall the
        /// frame; callers that care check <see cref="DroppedDispatches"/>.
        /// </summary>
        public DispatchBuilder Enqueue(ComputeShader shader, int kernel, int groupsX, int groupsY, int groupsZ,
            string label)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(GPUComputeDispatcher));
            }
            if (!_capabilities.SupportsCompute || shader == null || kernel < 0 ||
                groupsX <= 0 || groupsY <= 0 || groupsZ <= 0)
            {
                _dropped++;
                return default;
            }

            // Clamp rather than launch an invalid group count: some drivers abort the
            // whole device on an oversized dispatch. This is the *group count* limit
            // (65535 per dimension for D3D11/D3D12/Metal), not the threads-per-group
            // limit reported by GPUCapabilities.MaxWorkGroupSize.
            const int maxGroupsPerDimension = 65535;
            if (groupsX > maxGroupsPerDimension || groupsY > maxGroupsPerDimension ||
                groupsZ > maxGroupsPerDimension)
            {
                _dropped++;
                Debug.LogWarning(
                    $"[VoxelPlanetEngine] Dispatch '{label}' clamped: ({groupsX},{groupsY},{groupsZ}) exceeds " +
                    $"{maxGroupsPerDimension} groups per dimension.");
                groupsX = Mathf.Min(groupsX, maxGroupsPerDimension);
                groupsY = Mathf.Min(groupsY, maxGroupsPerDimension);
                groupsZ = Mathf.Min(groupsZ, maxGroupsPerDimension);
            }

            Pending entry = _recycled.Count > 0 ? _recycled.Pop() : new Pending();
            entry.Reset(shader, kernel, groupsX, groupsY, groupsZ, label);
            _pending.Add(entry);
            return new DispatchBuilder(this, _pending.Count - 1);
        }

        internal void AddBufferBinding(int index, string name, ComputeBuffer buffer)
        {
            if (_disposed || buffer == null || string.IsNullOrEmpty(name) || index < 0 || index >= _pending.Count)
            {
                return;
            }
            _pending[index].Buffers.Add(new BufferBinding(name, buffer));
        }

        internal void AddGraphicsBufferBinding(int index, string name, GraphicsBuffer buffer)
        {
            if (_disposed || buffer == null || string.IsNullOrEmpty(name) || index < 0 || index >= _pending.Count)
            {
                return;
            }
            _pending[index].GraphicsBuffers.Add(new GraphicsBufferBinding(name, buffer));
        }

        internal void AddIntBinding(int index, string name, int value)
        {
            if (_disposed || string.IsNullOrEmpty(name) || index < 0 || index >= _pending.Count)
            {
                return;
            }
            _pending[index].Ints.Add(new IntBinding(name, value));
        }

        internal void AddFloatBinding(int index, string name, float value)
        {
            if (_disposed || string.IsNullOrEmpty(name) || index < 0 || index >= _pending.Count)
            {
                return;
            }
            _pending[index].Floats.Add(new FloatBinding(name, value));
        }

        /// <summary>Number of queued dispatches whose label contains the given text.</summary>
        public int CountPending(string labelContains)
        {
            int count = 0;
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].Label != null &&
                    _pending[i].Label.IndexOf(labelContains, StringComparison.Ordinal) >= 0)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// Removes queued work that is no longer needed (e.g. a chunk left the view
        /// frustum before the queue was flushed). Returns the number removed.
        /// </summary>
        public int CancelPending(string labelContains)
        {
            int removed = 0;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].Label != null &&
                    _pending[i].Label.IndexOf(labelContains, StringComparison.Ordinal) >= 0)
                {
                    Recycle(_pending[i]);
                    _pending.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        /// <summary>Executes every queued dispatch in order, with its captured bindings.</summary>
        public void Flush()
        {
            if (_disposed)
            {
                return;
            }

            _dispatchedThisFrame = 0;
            for (int i = 0; i < _pending.Count; i++)
            {
                Pending p = _pending[i];
                ProfilerMarker marker = GetMarker(p.Label);
                marker.Begin();

                for (int b = 0; b < p.Buffers.Count; b++)
                {
                    p.Shader.SetBuffer(p.Kernel, p.Buffers[b].Name, p.Buffers[b].Buffer);
                }
                for (int b = 0; b < p.GraphicsBuffers.Count; b++)
                {
                    p.Shader.SetBuffer(p.Kernel, p.GraphicsBuffers[b].Name, p.GraphicsBuffers[b].Buffer);
                }
                for (int b = 0; b < p.Ints.Count; b++)
                {
                    p.Shader.SetInt(p.Ints[b].Name, p.Ints[b].Value);
                }
                for (int b = 0; b < p.Floats.Count; b++)
                {
                    p.Shader.SetFloat(p.Floats[b].Name, p.Floats[b].Value);
                }

                p.Shader.Dispatch(p.Kernel, p.GroupsX, p.GroupsY, p.GroupsZ);
                marker.End();

                _dispatchedThisFrame++;
                _totalDispatches++;
                _totalGroups += (long)p.GroupsX * p.GroupsY * p.GroupsZ;

                Recycle(p);
            }

            _pending.Clear();
        }

        void Recycle(Pending entry)
        {
            entry.Shader = null;
            entry.Label = null;
            entry.Buffers.Clear();
            entry.GraphicsBuffers.Clear();
            entry.Ints.Clear();
            entry.Floats.Clear();
            _recycled.Push(entry);
        }

        ProfilerMarker GetMarker(string label)
        {
            string key = label ?? "Unnamed";
            if (!_markers.TryGetValue(key, out ProfilerMarker marker))
            {
                marker = new ProfilerMarker($"VoxelPlanet.{key}");
                _markers.Add(key, marker);
            }
            return marker;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _pending.Clear();
            _recycled.Clear();
            _markers.Clear();
        }
    }
}
