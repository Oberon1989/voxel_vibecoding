using System.Text;
using UnityEngine;
using VoxelPlanetEngine.Core;
using VoxelPlanetEngine.Generation;
using VoxelPlanetEngine.GPU;

namespace VoxelPlanetEngine.Debugging
{
    /// <summary>
    /// Diagnostics overlay required by the project specification (active nodes, chunks,
    /// LOD, vertex/triangle counts, GPU memory, compute timings, streaming queue).
    /// Stage 1 fills the members that exist at this stage; later stages add octree, LOD,
    /// transition-cell and streaming counters to the same panel.
    ///
    /// Uses IMGUI on purpose: it allocates nothing in the normal frame loop and does not
    /// depend on UI Toolkit or the input system.
    /// </summary>
    [AddComponentMenu("Voxel Planet/Profiler Overlay")]
    public sealed class PlanetProfiler : MonoBehaviour
    {
        [SerializeField]
        VoxelPlanetManager _manager;

        [SerializeField]
        PlanetDensityVisualizer _visualizer;

        [SerializeField]
        bool _visible = true;

        [SerializeField]
        float _readbackInterval = 1f;

        [SerializeField]
        Rect _panel = new Rect(12f, 12f, 460f, 290f);

        readonly StringBuilder _builder = new StringBuilder(1024);

        int _instanceCount = -1;
        bool _readbackPending;
        float _nextReadbackAt;
        string _memoryReport = "n/a";
        float _nextMemoryAt;

        void Awake()
        {
            Resolve();
        }

        void Resolve()
        {
            if (_manager == null)
            {
                _manager = GetComponent<VoxelPlanetManager>();
            }
            if (_manager == null)
            {
                _manager = FindAnyObjectByType<VoxelPlanetManager>();
            }
            if (_visualizer == null)
            {
                _visualizer = FindAnyObjectByType<PlanetDensityVisualizer>();
            }
        }

        void Update()
        {
            if (!_visible)
            {
                return;
            }
            Resolve();
            if (_manager == null || _manager.Resources == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now >= _nextMemoryAt)
            {
                _nextMemoryAt = now + 0.5f;
                _memoryReport = _manager.Resources.GetMemoryReport();
            }

            if (!_readbackPending && _visualizer != null && _visualizer.IsReady && now >= _nextReadbackAt)
            {
                _nextReadbackAt = now + Mathf.Max(_readbackInterval, 0.1f);
                _readbackPending = true;
                _visualizer.RequestInstanceCountReadback(count =>
                {
                    _instanceCount = count;
                    _readbackPending = false;
                });
            }
        }

        void OnGUI()
        {
            if (GUI.Button(new Rect(_panel.x, _panel.y, 150f, 22f), _visible ? "Hide (Voxel Planet)" : "Show (Voxel Planet)"))
            {
                _visible = !_visible;
            }

            if (!_visible)
            {
                return;
            }
            if (_manager == null)
            {
                Resolve();
                if (_manager == null)
                {
                    GUI.Label(new Rect(_panel.x, _panel.y + 26f, 400f, 20f), "No VoxelPlanetManager in the scene.");
                    return;
                }
            }

            GPUCapabilities capabilities = _manager.Resources != null
                ? _manager.Resources.Capabilities
                : default;

            _builder.Length = 0;
            _builder.AppendLine(_manager.DescribeState());
            _builder.Append("Device: ").AppendLine(string.IsNullOrEmpty(capabilities.DeviceName)
                ? "n/a"
                : $"{capabilities.DeviceName} [{capabilities.GraphicsApi}] {capabilities.GraphicsMemoryMB} MB");

            PlanetData planet = _manager.Planet;
            if (planet.IsValid)
            {
                DensityGridDescGPU grid = planet.ProbeGrid;
                _builder.Append("Planet: R=").Append((planet.Parameters.Radius / 1000f).ToString("F1")).Append(" km, D=")
                        .Append(planet.Parameters.DiameterKm.ToString("F1")).Append(" km, seed=")
                        .AppendLine(planet.Parameters.Seed.ToString());
                _builder.Append("Probe grid: ").Append(grid.SizeX).Append('x').Append(grid.SizeY).Append('x').Append(grid.SizeZ)
                        .Append(" = ").Append(grid.SampleCount).Append(" samples @ ").Append(grid.VoxelSize.ToString("F1"))
                        .AppendLine(" m");
                _builder.Append("Density bytes: ").Append((DensityFieldManager.BytesForGrid(grid.SampleCount) / 1024f).ToString("F1"))
                        .AppendLine(" KB");
            }
            else
            {
                _builder.AppendLine("Planet: not generated");
            }

            if (_visualizer != null)
            {
                _builder.Append("Compacted voxels (GPU): ")
                        .AppendLine(_instanceCount >= 0 ? _instanceCount.ToString() : "reading back...");
                _builder.Append("Instance capacity: ").Append(_visualizer.InstanceCapacity).Append(", blocks: ")
                        .AppendLine(_visualizer.BlockCount.ToString());
                _builder.Append("Draw calls: ").AppendLine(_visualizer.InstanceDrawCallCount.ToString());
                if (!string.IsNullOrEmpty(_visualizer.Failure))
                {
                    _builder.Append("Visualiser: ").AppendLine(_visualizer.Failure);
                }
            }

            if (_manager.Dispatcher != null)
            {
                _builder.Append("Dispatches: frame ").Append(_manager.LastFlushDispatches).Append(", total ")
                        .Append(_manager.Dispatcher.TotalDispatches).Append(", groups ")
                        .AppendLine(_manager.Dispatcher.TotalGroups.ToString());
            }
            _builder.Append("Generate (CPU submit): ").Append(_manager.LastGenerateCpuMs.ToString("F3")).AppendLine(" ms");
            _builder.AppendLine(_memoryReport);

            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, wordWrap = true };
            GUI.Box(_panel, GUIContent.none);
            GUI.Label(new Rect(_panel.x + 8f, _panel.y + 26f, _panel.width - 16f, _panel.height - 34f), _builder.ToString(), style);
        }
    }
}
