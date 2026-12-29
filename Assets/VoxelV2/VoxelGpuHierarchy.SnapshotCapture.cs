using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

// Diagnostic GPU snapshot capture for the adaptive octree.
//
// Diagnostic only. Source buffers are read with AsyncGPUReadback, which returns
// raw bytes for any structured stride. GetData() cannot read stride 24/48
// buffers: Unity rejects element sizes that do not match the buffer stride.
// This file never writes source buffers, never changes their layout and never
// runs production kernels.
public partial class VoxelGpuHierarchy
{
    public sealed class SnapshotCaptureResult
    {
        public bool ok;
        public string stage = "none";
        public string error;
        public string path;
        public long bytes;
        public uint hash;
        public int bufferCount;
    }

    public SnapshotCaptureResult LastSnapshot { get; private set; }

    private int topologyGeneration;
    private bool captureLock;

    public int TopologyGeneration => topologyGeneration;

    public bool CaptureLocked => captureLock;

    private void BumpTopologyGeneration()
    {
        topologyGeneration++;
    }

    // Returns the header fields of the last verified snapshot file.
    public string DescribeLastSnapshot()
    {
        SnapshotCaptureResult result = LastSnapshot;

        if (result == null)
            return "no capture attempt";

        return $"ok={result.ok} stage={result.stage} error={result.error ?? "none"} " +
               $"path={result.path ?? "none"} bytes={result.bytes} hash=0x{result.hash:X8} " +
               $"buffers={result.bufferCount}";
    }

    public IEnumerator DiagCaptureSnapshotCoroutine()
    {
        var result = new SnapshotCaptureResult();
        LastSnapshot = result;
        result.stage = "precheck";

        LogDebug($"[Cap] stage={result.stage} generation={topologyGeneration} " +
            $"initialized={initialized}");

        if (!initialized || octreeNodeBuffer == null || activeLeafBuffer == null)
        {
            result.error = "hierarchy not initialized or buffers missing";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            yield break;
        }

        captureLock = true;

        try
        {
            yield return DiagCaptureBody(result);
        }
        finally
        {
            captureLock = false;
        }

        LogDebug($"[Cap] stage=end ok={result.ok} error={result.error ?? "none"} " +
            $"path={result.path ?? "none"} bytes={result.bytes} hash=0x{result.hash:X8}");
    }

    private IEnumerator DiagCaptureBody(SnapshotCaptureResult result)
    {
        int generation = topologyGeneration;

        result.stage = "counters";

        uint[] counters = new uint[8];

        if (!SnapReadUint("activeLeafCount", activeLeafCountBuffer, counters, 0) ||
            !SnapReadUint("vertexCount", vertexCountBuffer, counters, 1) ||
            !SnapReadUint("indexCount", indexCountBuffer, counters, 2) ||
            !SnapReadUint("overflowFlags", meshOverflowFlagsBuffer, counters, 3) ||
            !SnapReadUint("minLod", activeLeafMinLodBuffer, counters, 4) ||
            !SnapReadUint("maxLod", activeLeafMaxLodBuffer, counters, 5) ||
            !SnapReadUint("hierarchyChanged", hierarchyChangedCountBuffer, counters, 6) ||
            !SnapReadUint("freeNodeCount", octreeFreeNodeCountBuffer, counters, 7))
        {
            result.error = "counter read failed";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            yield break;
        }

        int activeCount = Mathf.Min((int) counters[0], maxActiveLeaves);

        LogDebug($"[Cap] counters leaves={counters[0]} verts={counters[1]} indices={counters[2]} " +
            $"flags=0x{counters[3]:X8} minLod={counters[4]} maxLod={counters[5]} " +
            $"hierarchyChanged={counters[6]} freeNodes={counters[7]}");

        var names = new[]
        {
            "octreeNodes",
            "activeLeaves",
            "activeLeafMeshSlots",
            "activeLeafNeighborTopology",
            "activeLeafTransitionTopology",
            "activeLeafMeshInfo",
            "vertexHashKeys",
            "vertexHashValues",
            "densityEdits"
        };

        var buffers = new[]
        {
            octreeNodeBuffer,
            activeLeafBuffer,
            activeLeafMeshSlotBuffer,
            activeLeafNeighborTopologyBuffer,
            activeLeafTransitionTopologyBuffer,
            activeLeafMeshInfoBuffer,
            activeLeafMeshVertexHashKeyBuffer,
            activeLeafMeshVertexHashValueBuffer,
            densityEditBuffer
        };

        var requests = new AsyncGPUReadbackRequest[buffers.Length];
        var payloads = new byte[buffers.Length][];
        var strides = new int[buffers.Length];
        var counts = new int[buffers.Length];

        result.stage = "request";

        for (int i = 0; i < buffers.Length; i++)
        {
            GraphicsBuffer buffer = buffers[i];

            if (buffer == null)
            {
                result.error = $"buffer null: {names[i]}";
                LogDebug($"[Cap] FAIL stage={result.stage} error={result.error} generation={generation}");
                yield break;
            }

            strides[i] = buffer.stride;
            counts[i] = buffer.count;

            LogDebug($"[Cap] request id={i} name={names[i]} type={buffer.GetType().Name} " +
                $"count={buffer.count} stride={buffer.stride} " +
                $"expectedBytes={(long) buffer.count * buffer.stride} generation={generation}");

            requests[i] = AsyncGPUReadback.Request(buffer, PlannedReadback);

            if (requests[i].hasError)
            {
                result.error = $"request error at issue: {names[i]}";
                LogDebug($"[Cap] FAIL stage={result.stage} name={names[i]} " +
                    $"error={result.error} generation={generation}");
                yield break;
            }
        }

        result.stage = "wait";

        int guard = 0;

        while (true)
        {
            bool allDone = true;

            for (int i = 0; i < requests.Length; i++)
            {
                if (!requests[i].done)
                {
                    allDone = false;
                    break;
                }
            }

            if (allDone)
                break;

            guard++;

            if (guard > 1800)
            {
                result.error = "readback timeout";
                LogDebug($"[Cap] FAIL stage={result.stage} error={result.error} " +
                    $"guard={guard} generation={generation}");
                yield break;
            }

            yield return null;
        }

        result.stage = "done-check";

        for (int i = 0; i < requests.Length; i++)
        {
            bool done = requests[i].done;
            bool hasError = requests[i].hasError;
            long expected = (long) counts[i] * strides[i];
            long actual = hasError ? -1 : requests[i].GetData<byte>().Length;

            LogDebug($"[Cap] readback id={i} name={names[i]} done={done} hasError={hasError} " +
                $"expectedBytes={expected} actualBytes={actual}");

            if (!done || hasError)
            {
                result.error = $"readback failed: {names[i]} done={done} hasError={hasError}";
                LogDebug($"[Cap] FAIL stage={result.stage} error={result.error} " +
                    $"generation={generation}");
                yield break;
            }

            if (actual != expected)
            {
                result.error = $"byte length mismatch: {names[i]} " +
                    $"expected={expected} actual={actual}";
                LogDebug($"[Cap] FAIL stage={result.stage} error={result.error} " +
                    $"generation={generation}");
                yield break;
            }
        }

        result.stage = "gather";

        for (int i = 0; i < requests.Length; i++)
        {
            var native = requests[i].GetData<byte>();
            var copy = new byte[native.Length];
            native.CopyTo(copy);
            payloads[i] = copy;
        }

        if (topologyGeneration != generation)
        {
            result.error = $"generation changed {generation} -> {topologyGeneration}";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            yield break;
        }

        result.stage = "serialize";

        int rootSpan = DEFAULT_CHUNK_RESOLUTION << Mathf.Clamp(effectiveRootLod, 0, 20);

        string directory = System.IO.Path.Combine(
            Application.dataPath, "..", "Snapshots");
        System.IO.Directory.CreateDirectory(directory);

        string finalPath = System.IO.Path.Combine(
            directory, $"snapshot_gen{generation}_leaves{activeCount}.bin");
        string tempPath = finalPath + ".tmp";

        uint hash;

        try
        {
            using (var stream = new System.IO.FileStream(
                tempPath, System.IO.FileMode.Create, System.IO.FileAccess.Write))
            using (var writer = new System.IO.BinaryWriter(stream))
            {
                var hasher = new SnapshotHasher();

                hasher.WriteInt(writer, 0x50414E53);
                hasher.WriteInt(writer, 2);
                hasher.WriteInt(writer, 1);
                hasher.WriteString(writer, Application.unityVersion);
                hasher.WriteString(writer, SystemInfo.graphicsDeviceType.ToString());
                hasher.WriteInt(writer, generation);
                hasher.WriteInt(writer, activeCount);
                hasher.WriteInt(writer, maxOctreeNodes);
                hasher.WriteInt(writer, maxActiveLeaves);
                hasher.WriteInt(writer, meshVertexHashCapacity);
                hasher.WriteInt(writer, effectiveRootLod);
                hasher.WriteInt(writer, rootCanonicalOrigin.x);
                hasher.WriteInt(writer, rootCanonicalOrigin.y);
                hasher.WriteInt(writer, rootCanonicalOrigin.z);
                hasher.WriteInt(writer, rootSpan);
                hasher.WriteInt(writer, DEFAULT_CHUNK_RESOLUTION);
                hasher.WriteFloat(writer, BASE_LATTICE_SIZE);
                hasher.WriteInt(writer, densityEditCount);
                hasher.WriteInt(writer, 0);
                hasher.WriteInt(writer, 0);
                hasher.WriteInt(writer, buffers.Length);
                hasher.WriteFloat(writer, activePlanetCenter.x);
                hasher.WriteFloat(writer, activePlanetCenter.y);
                hasher.WriteFloat(writer, activePlanetCenter.z);
                hasher.WriteFloat(writer, activePlanetRadius);
                hasher.WriteFloat(writer, activeNoiseHeight);
                hasher.WriteInt(writer, activeNoiseSeed);
                hasher.WriteFloat(writer, activeNoiseFrequency);
                hasher.WriteFloat(writer, lodSplitDistanceMultiplier);
                hasher.WriteFloat(writer, lodMergeDistanceMultiplier);

                long offset = 0;

                for (int i = 0; i < buffers.Length; i++)
                {
                    hasher.WriteInt(writer, i);
                    hasher.WriteString(writer, names[i]);
                    hasher.WriteInt(writer, strides[i]);
                    hasher.WriteInt(writer, counts[i]);
                    hasher.WriteInt(writer, payloads[i].Length);
                    hasher.WriteLong(writer, offset);
                    offset += payloads[i].Length;
                }

                for (int i = 0; i < buffers.Length; i++)
                    hasher.WriteBytes(writer, payloads[i]);

                hash = hasher.Hash;
            }
        }
        catch (Exception e)
        {
            result.error = $"write failed: {e.GetType().Name}: {e.Message}";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            Debug.LogException(e);
            yield break;
        }

        result.stage = "verify";

        uint readBackHash;
        string verifyError;

        if (!VerifySnapshotFile(tempPath, out readBackHash, out verifyError))
        {
            result.error = $"verify failed: {verifyError}";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            yield break;
        }

        if (readBackHash != hash)
        {
            result.error = $"hash mismatch written=0x{hash:X8} read=0x{readBackHash:X8}";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            yield break;
        }

        result.stage = "commit";

        try
        {
            if (System.IO.File.Exists(finalPath))
                System.IO.File.Delete(finalPath);

            System.IO.File.Move(tempPath, finalPath);
        }
        catch (Exception e)
        {
            result.error = $"commit failed: {e.GetType().Name}: {e.Message}";
            LogDebug($"[Cap] FAIL stage={result.stage} error={result.error}");
            Debug.LogException(e);
            yield break;
        }

        result.stage = "done";
        result.ok = true;
        result.path = finalPath;
        result.bytes = new System.IO.FileInfo(finalPath).Length;
        result.hash = hash;
        result.bufferCount = buffers.Length;

        LogDebug($"[Cap] snapshot path={finalPath} bytes={result.bytes} " +
            $"buffers={buffers.Length} hash=0x{hash:X8} verified=0x{readBackHash:X8}");
    }

    private static void PlannedReadback(AsyncGPUReadbackRequest request)
    {
    }

    private bool SnapReadUint(string name, GraphicsBuffer buffer, uint[] target, int slot)
    {
        if (buffer == null)
        {
            LogDebug($"[Cap] counter {name} buffer null");
            return false;
        }

        try
        {
            uint[] one = new uint[1];
            buffer.GetData(one, 0, 0, 1);
            target[slot] = one[0];
            return true;
        }
        catch (Exception e)
        {
            LogDebug($"[Cap] counter {name} EXCEPTION {e.GetType().Name}: {e.Message}");
            Debug.LogException(e);
            return false;
        }
    }

    public bool VerifySnapshotFile(string path, out uint hash, out string error)
    {
        hash = 0u;
        error = null;

        try
        {
            using (var stream = new System.IO.FileStream(
                path, System.IO.FileMode.Open, System.IO.FileAccess.Read))
            using (var reader = new System.IO.BinaryReader(stream))
            {
                var hasher = new SnapshotHasher();

                int magic = hasher.ReadInt(reader);
                int version = hasher.ReadInt(reader);
                int endian = hasher.ReadInt(reader);
                string unity = hasher.ReadString(reader);
                string backend = hasher.ReadString(reader);

                if (magic != 0x50414E53 || version != 2 || endian != 1)
                {
                    error = $"bad header magic=0x{magic:X8} version={version} endian={endian}";
                    return false;
                }

                int generation = hasher.ReadInt(reader);
                int leaves = hasher.ReadInt(reader);
                int maxNodes = hasher.ReadInt(reader);
                int maxLeaves = hasher.ReadInt(reader);
                int hashCap = hasher.ReadInt(reader);
                int rootLod = hasher.ReadInt(reader);
                int rootX = hasher.ReadInt(reader);
                int rootY = hasher.ReadInt(reader);
                int rootZ = hasher.ReadInt(reader);
                int rootSpan = hasher.ReadInt(reader);
                int cellCount = hasher.ReadInt(reader);
                float lattice = hasher.ReadFloat(reader);
                int edits = hasher.ReadInt(reader);
                int reserved = hasher.ReadInt(reader);
                int zero = hasher.ReadInt(reader);
                int bufferCount = hasher.ReadInt(reader);
                float px = hasher.ReadFloat(reader);
                float py = hasher.ReadFloat(reader);
                float pz = hasher.ReadFloat(reader);
                float radius = hasher.ReadFloat(reader);
                float noiseH = hasher.ReadFloat(reader);
                int seed = hasher.ReadInt(reader);
                float noiseF = hasher.ReadFloat(reader);
                float split = hasher.ReadFloat(reader);
                float merge = hasher.ReadFloat(reader);

                if (bufferCount <= 0 || bufferCount > 64)
                {
                    error = $"bad bufferCount={bufferCount}";
                    return false;
                }

                var descIds = new int[bufferCount];
                var descNames = new string[bufferCount];
                var descStride = new int[bufferCount];
                var descCount = new int[bufferCount];
                var descBytes = new int[bufferCount];
                var descOffset = new long[bufferCount];

                for (int i = 0; i < bufferCount; i++)
                {
                    descIds[i] = hasher.ReadInt(reader);
                    descNames[i] = hasher.ReadString(reader);
                    descStride[i] = hasher.ReadInt(reader);
                    descCount[i] = hasher.ReadInt(reader);
                    descBytes[i] = hasher.ReadInt(reader);
                    descOffset[i] = hasher.ReadLong(reader);

                    if (descStride[i] <= 0 || descCount[i] < 0 ||
                        descBytes[i] != descCount[i] * descStride[i])
                    {
                        error = $"descriptor invalid: {descNames[i]} " +
                            $"stride={descStride[i]} count={descCount[i]} bytes={descBytes[i]}";
                        return false;
                    }
                }

                long fileBytes = stream.Length;

                for (int i = 0; i < bufferCount; i++)
                {
                    byte[] data = reader.ReadBytes(descBytes[i]);

                    if (data.Length != descBytes[i])
                    {
                        error = $"payload short read {descNames[i]} " +
                            $"want={descBytes[i]} got={data.Length}";
                        return false;
                    }

                    hasher.HashBytes(data, data.Length);
                }

                long consumed = stream.Position;

                if (consumed != fileBytes)
                {
                    error = $"trailing bytes file={fileBytes} consumed={consumed}";
                    return false;
                }

                hash = hasher.Hash;

                LogDebug($"[Cap] verify ok path={path} bytes={fileBytes} version={version} " +
                    $"backend={backend} unity={unity} generation={generation} leaves={leaves} " +
                    $"maxNodes={maxNodes} maxLeaves={maxLeaves} hashCap={hashCap} rootLod={rootLod} " +
                    $"root=({rootX},{rootY},{rootZ}) span={rootSpan} cellCount={cellCount} " +
                    $"lattice={lattice} edits={edits} reserved={reserved} zero={zero} " +
                    $"center=({px},{py},{pz}) radius={radius} noiseH={noiseH} seed={seed} " +
                    $"noiseF={noiseF} split={split} merge={merge} buffers={bufferCount} " +
                    $"hash=0x{hash:X8}");

                for (int i = 0; i < bufferCount; i++)
                {
                    LogDebug($"[Cap] buffer id={descIds[i]} name={descNames[i]} " +
                        $"stride={descStride[i]} count={descCount[i]} bytes={descBytes[i]} " +
                        $"offset={descOffset[i]}");
                }

                return true;
            }
        }
        catch (Exception e)
        {
            error = $"{e.GetType().Name}: {e.Message}";
            Debug.LogException(e);
            return false;
        }
    }

    private struct SnapshotHasher
    {
        private uint state;

        public uint Hash => state == 0u ? 2166136261u : state;

        private void Init()
        {
            if (state == 0u)
                state = 2166136261u;
        }

        public void HashBytes(byte[] data, int length)
        {
            Init();

            for (int i = 0; i < length; i++)
            {
                state ^= data[i];
                state *= 16777619u;
            }
        }

        private void HashWord(uint value)
        {
            Init();
            state ^= value & 0xFFu;
            state *= 16777619u;
            state ^= (value >> 8) & 0xFFu;
            state *= 16777619u;
            state ^= (value >> 16) & 0xFFu;
            state *= 16777619u;
            state ^= (value >> 24) & 0xFFu;
            state *= 16777619u;
        }

        public void WriteInt(System.IO.BinaryWriter writer, int value)
        {
            writer.Write(value);
            HashWord(unchecked((uint) value));
        }

        public int ReadInt(System.IO.BinaryReader reader)
        {
            int value = reader.ReadInt32();
            HashWord(unchecked((uint) value));
            return value;
        }

        public void WriteLong(System.IO.BinaryWriter writer, long value)
        {
            writer.Write(value);
            HashWord(unchecked((uint) (value & 0xFFFFFFFFL)));
            HashWord(unchecked((uint) ((value >> 32) & 0xFFFFFFFFL)));
        }

        public long ReadLong(System.IO.BinaryReader reader)
        {
            long value = reader.ReadInt64();
            HashWord(unchecked((uint) (value & 0xFFFFFFFFL)));
            HashWord(unchecked((uint) ((value >> 32) & 0xFFFFFFFFL)));
            return value;
        }

        public void WriteFloat(System.IO.BinaryWriter writer, float value)
        {
            writer.Write(value);
            HashWord(unchecked((uint) BitConverter.SingleToInt32Bits(value)));
        }

        public float ReadFloat(System.IO.BinaryReader reader)
        {
            float value = reader.ReadSingle();
            HashWord(unchecked((uint) BitConverter.SingleToInt32Bits(value)));
            return value;
        }

        public void WriteString(System.IO.BinaryWriter writer, string value)
        {
            string text = value ?? string.Empty;
            writer.Write(text);
            Init();
            HashWord((uint) text.Length);

            for (int i = 0; i < text.Length; i++)
                HashWord(text[i]);
        }

        public string ReadString(System.IO.BinaryReader reader)
        {
            string value = reader.ReadString();
            Init();
            HashWord((uint) value.Length);

            for (int i = 0; i < value.Length; i++)
                HashWord(value[i]);

            return value;
        }

        public void WriteBytes(System.IO.BinaryWriter writer, byte[] data)
        {
            writer.Write(data);
            HashBytes(data, data.Length);
        }
    }
}
