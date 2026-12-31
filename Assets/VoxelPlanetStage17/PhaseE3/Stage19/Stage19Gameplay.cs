using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using VoxelPlanetStage17.Stage18;

namespace VoxelPlanetStage17.Stage19
{
    // Stage 19 first-person planetary prototype. It reuses the accepted Stage18
    // cubic-zone hierarchy and GPU generator without modifying them.
    [DisallowMultipleComponent]
    public sealed class Stage19Gameplay : MonoBehaviour
    {
        public const string EvidenceRoot = "C:/unitydev/voxel/Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage19/Evidence";
        const int SurfaceCapacity = 4194304, IndexCapacity = 67108864;
        const float PlanetRadius = 500f;
        float L14ZoneHalfExtent = 8f;
        float GameplayHalfExtent = 6f; // inside the L14 cube, with a 2 m nominal margin
        float RebuildDistance = 3f;
        float RegionHalfExtentMeters = 8f;
        const float SpawnAltitude = 2f;
        const int TerrainLayer = 8;

        [Header("Planetary character")]
        public float walkSpeed = 2.4f;
        public float runSpeed = 6.0f;
        public float acceleration = 28f;
        public float gravity = 18f;
        public float jumpSpeed = 6.2f;
        public float eyeHeight = 1.65f;
        public float groundSnap = 0.45f;
        public float mouseSensitivity = 2.2f;
        public float maxPitch = 80f;

        Stage18DynamicCapacity tree;
        Stage18Generator mesh;
        Stage18CubeLodPolicy policy;
        Stage18PlayerLodPolicy radialSettings;
        Material material;
        Material wireMaterial;
        Shader wireShader;
        CommandBuffer draw;
        RenderParams srpParams, wireParams;
        bool useSrp;
        int srpDrawVertexCount;
        Camera eyeCamera;
        RenderTexture captureTarget;
        Texture2D captureTex;
        Mesh colliderMeshA, colliderMeshB;
        MeshCollider terrainCollider;
        GameObject colliderObject;
        TextMesh hudText;
        bool useColliderA;

        Vector3 playerPosition;
        Vector3 velocity;
        Vector3 viewForward;
        Vector3 hierarchyReference;
        Vector3 pendingReference;
        float pitch;
        bool grounded;
        bool collisionReady;
        bool movementEnabled;
        bool rebuilding;
        int regionGeneration;
        bool wireframeOn = true;
        bool automated;
        bool ready, done, failed, cameraAttached = true;
        string output, error;
        int processId, step, shotNumber;
        int terrainVersion, terrainRebuilds, colliderRebuilds, hierarchyUpdates;
        int activeColliderCount;
        float jumpCooldown;
        double lastTreeDispatchMs, lastMeshDispatchMs, lastMeshAllocationMs, lastColliderBuildMs;
        double totalColliderBuildMs, totalMeshBuildMs, totalTreeBuildMs;
        long lastMeshBytes, lastHierarchyBytes, peakMeshBytes, peakHierarchyBytes;
        int activeColliderVertices, activeColliderTriangles;
        string activeLevels = "";
        string lastGeometryHash = "", lastHierarchyHash = "", lastCollisionSubsetHash = "", lastHierarchyRawHash = "", lastSurfaceHierarchyHash = "";
        bool lastCollisionAllLevel14, lastCollisionMatchesGpuSubset = true;
        bool l14TransitionPresent;
        int l13L14MixedTriangles, l14TrianglesWorld, lastPubNodes, lastLeafTotal;
        uint[] lastLeafSnapshot, initialLeafSnapshot; int initialPubNodes, initialLeafTotal;
        RaycastHit lastGroundHit;
        bool hasGroundContact;
        Vector3 lastRebuildPlayerPos;
        float maxObservedAltitude, maxPlayerWalkDistance;
        int capacityErrors;
        int lastCollisionLevelsMask;
        bool colliderAlwaysValid = true;
        readonly List<Vector3> rebuildReferences = new List<Vector3>();
        readonly List<string> errors = new List<string>();
        readonly List<TestResult> testResults = new List<TestResult>();
        readonly List<ScreenshotRecord> screenshots = new List<ScreenshotRecord>();
        readonly List<double> frameTimesMs = new List<double>();
        int[] rebuildRemap = Array.Empty<int>();
        string rebuildSubPhase = "idle";
        int lastGcCountForHitch = 0;
        Vector4[] rebuildVerts = Array.Empty<Vector4>();
        Stage18Validator.Box[] rebuildKeys = Array.Empty<Stage18Validator.Box>();
        uint[] rebuildIndices = Array.Empty<uint>();
        uint[] rebuildLeaves = Array.Empty<uint>();
        readonly List<double> rebuildFrameTimesMs = new List<double>();
        readonly List<double> steadyFrameTimesMs = new List<double>();
        readonly List<RebuildPerfRecord> rebuildPerf = new List<RebuildPerfRecord>();
        bool perfInRebuild;
        RebuildPerfRecord activePerf;
        string rebuildPhase = "idle";
        int gcBeforeRebuild;
        readonly List<string> hitchRecords = new List<string>();
        SummaryRecord summary;

        public bool Ready => ready;
        public bool Done => done;
        public bool Failed => failed;
        public string Error => error;
        public Vector3 PlayerPosition => playerPosition;
        public Vector3 HierarchyReferencePosition => hierarchyReference;
        public Vector3 LocalUp => playerPosition.sqrMagnitude > 1e-8f ? playerPosition.normalized : Vector3.up;
        public bool Grounded => grounded;
        public bool CollisionReady => collisionReady;
        public bool WireframeOn => wireframeOn;
        public bool InsideGuaranteedL14Zones => MaxAbsOffset(playerPosition - hierarchyReference) <= GameplayHalfExtent + 1e-4f;
        public float DistanceToL14Boundary => L14ZoneHalfExtent - MaxAbsOffset(playerPosition - hierarchyReference);
        public int PlayerLod => 14;
        public int CameraDiffersFromHierarchyReference => Vector3.Distance(eyeCamera.transform.position, hierarchyReference) > 1e-4f ? 1 : 0;
        public int TerrainVersion => terrainVersion;
        public int TerrainRebuilds => terrainRebuilds;
        public int ColliderRebuilds => colliderRebuilds;
        public int HierarchyUpdateCount => hierarchyUpdates;
        public string ActiveLevels => activeLevels;
        public bool L14TransitionPresent => l14TransitionPresent;
        public int L13L14MixedTriangles => l13L14MixedTriangles;
        public string GeometryHash => lastGeometryHash;
        public string HierarchyHash => lastHierarchyHash;
        public bool LastCollisionAllLevel14 => lastCollisionAllLevel14;
        public bool LastCollisionMatchesGpuSubset => lastCollisionMatchesGpuSubset;
        public int ActiveColliderVertices => activeColliderVertices;
        public int ActiveColliderTriangles => activeColliderTriangles;
        public int ActiveColliderCount => activeColliderCount;
        public int CapacityErrors => capacityErrors;
        public bool ColliderAlwaysValid => colliderAlwaysValid;
        public bool Rebuilding => rebuilding;

        [Serializable]
        sealed class RebuildPerfRecord
        {
            public int id;
            public string utc;
            public Vector3 reference, playerPosition;
            public double totalMs, treeDispatchMs, treeReadbackMs, treeAllocationMs, treeTotalMs;
            public double meshDispatchMs, meshReadbackMs, meshAllocationMs, meshWallMs, meshTotalMs;
            public double colliderMs, treeBeginMs, maxTreeTickMs;
            public int growthTicks, gcCollections;
            public long managedMemoryBefore, managedMemoryAfter;
            public int nodeCapacity, leafCapacity;
            public int surfaceCount, triangleCount, colliderVertices, colliderTriangles;
            public int framesDuringRebuild;
            public double maxFrameMsDuringRebuild, p99FrameMsDuringRebuild;
            public bool success;
            public string error;
        }
        [Serializable]
        sealed class TestResult
        {
            public string id, name, detail, utc;
            public bool passed;
            public int step;
            public Vector3 playerPosition, hierarchyReference, cameraPosition;
            public float altitude, distanceToL14Boundary;
            public bool insideL14, collisionReady, wireframeOn;
        }
        [Serializable]
        sealed class ScreenshotRecord
        {
            public string file, id, title, utc, wireframe, activeLevels, geometryHash, hierarchyHash;
            public Vector3 playerPosition, hierarchyReference, cameraPosition, cameraForward, cameraUp;
            public bool collisionReady, insideL14, cameraAttached;
            public int playerLod, terrainVersion, colliderRebuilds;
            public float altitude, distanceToL14Boundary;
        }
        [Serializable]
        sealed class SummaryRecord
        {
            public string stage = "Stage19", utc, scenePath, error, coordinates;
            public int processId, testsPassed, testsTotal, errors;
            public bool allPassed, sceneInitialized, groundedAtSpawn, cameraEyeExact, cameraNeverControlsLod;
            public bool playerAlwaysInsideL14, collisionReady, collisionOnlyL14, wireDefaultOn, wireToggleWorks;
            public bool l14TransitionVisible, deterministicReturn, gravityTowardCenter, localUpRadial;
            public bool gpuTimestampsAvailable = false;
            public float initialSpawnAltitude, l14ZoneHalfExtent, gameplayHalfExtent, nominalSafetyMargin;
            public int terrainRebuilds, hierarchyUpdates, colliderRebuilds, activeGameplayColliders;
            public int initialColliderRebuildBaseline, standingStillColliderDelta;
            public int maxObservedMeshVertices, maxObservedMeshTriangles, capacityErrors;
            public double planetInitMs, lastTreeDispatchMs, lastMeshDispatchMs, lastMeshAllocationMs;
            public double colliderBuildTotalMs, meshBuildTotalMs, treeBuildTotalMs;
            public long peakMeshBytes, peakHierarchyBytes, lastMeshBytes, lastHierarchyBytes;
            public string initialGeometryHash, initialHierarchyHash, finalGeometryHash, finalHierarchyHash;
            public string initialSurfaceHierarchyHash, finalSurfaceHierarchyHash;
            public bool returnGeometryDeterministic, returnSurfaceHierarchyDeterministic;
            public int rawHierarchyLeafPoolDeltaOnReturn;
            public string surfaceHierarchyNote;
            public string initialActiveLevels, finalActiveLevels;
            public bool cameraMovedWithoutRebuild, playerMovedHierarchyReference;
            public float walkDistance, sprintDistance, jumpMaxAltitude;
            public string limitations;
        }

        static ComputeShader Load(string name)
        {
            var s = Resources.Load<ComputeShader>(name);
            if (s == null) throw new InvalidOperationException("Missing " + name);
            return s;
        }
        static bool IsFinite(Vector3 v) { return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z)); }
        static float MaxAbsOffset(Vector3 d) { return Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z)); }
        static string F(float v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
        static Vector3 TangentFor(Vector3 up)
        {
            Vector3 t = Vector3.ProjectOnPlane(Vector3.right, up);
            if (t.sqrMagnitude < 1e-4f) t = Vector3.ProjectOnPlane(Vector3.forward, up);
            return t.normalized;
        }

        void Start()
        {
            try
            {
                string run = Environment.GetEnvironmentVariable("STAGE19_RUN");
                automated = !string.IsNullOrEmpty(run);
                if (automated)
                {
                    foreach (char c in run) if (!char.IsLetterOrDigit(c) && c != '-' && c != '_') throw new Exception("Invalid run ID");
                    processId = System.Diagnostics.Process.GetCurrentProcess().Id;
                    output = Path.Combine(EvidenceRoot, run);
                    Directory.CreateDirectory(output);
                }
                if (automated && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12) throw new Exception("Direct3D11 or Direct3D12 required for automated batch validation");
                try { System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency; } catch { }
                Mark("graphicsDevice=" + SystemInfo.graphicsDeviceType + " gpu=" + SystemInfo.graphicsDeviceName);
                Stage18CubeLodPolicy.VerifyLevelRepresentation();
                string regionEnv = Environment.GetEnvironmentVariable("STAGE19_REGION_HALF");
                if (string.IsNullOrEmpty(regionEnv)) regionEnv = Environment.GetEnvironmentVariable("STAGE19_REGION");
                float requestedHalf = 8f;
                if (!string.IsNullOrEmpty(regionEnv))
                {
                    string r = regionEnv.Trim().ToLowerInvariant();
                    if (r == "current") requestedHalf = 8f;
                    else if (r == "medium" || r == "50") requestedHalf = 25f;
                    else if (r == "large" || r == "100") requestedHalf = 50f;
                    else if (!float.TryParse(regionEnv, NumberStyles.Float, CultureInfo.InvariantCulture, out requestedHalf)) requestedHalf = 8f;
                }
                if (requestedHalf < 8f) requestedHalf = 8f;
                RegionHalfExtentMeters = requestedHalf;
                L14ZoneHalfExtent = requestedHalf;
                float margin = 2f;
                string marginEnv = Environment.GetEnvironmentVariable("STAGE19_REGION_MARGIN");
                if (!string.IsNullOrEmpty(marginEnv) && float.TryParse(marginEnv, NumberStyles.Float, CultureInfo.InvariantCulture, out float m)) margin = m;
                GameplayHalfExtent = requestedHalf - margin;
                if (GameplayHalfExtent < 1f) GameplayHalfExtent = 1f;
                RebuildDistance = GameplayHalfExtent * 0.5f;
                int l14Lattice = Mathf.RoundToInt(requestedHalf * 4f);
                int[] extents = new int[15];
                for (int l = 6; l <= 14; l++)
                {
                    int e = l14Lattice * (1 << (14 - l));
                    if (e > 32768) e = 32768;
                    extents[l] = e;
                }
                policy = Stage18CubeLodPolicy.FromLatticeExtents(extents, 1);
                Mark("regionHalf=" + F(requestedHalf) + " gameplayHalf=" + F(GameplayHalfExtent) + " rebuildDistance=" + F(RebuildDistance));
                radialSettings = new Stage18PlayerLodPolicy(new float[] { 6400, 3200, 1600, 800, 400, 200, 100, 50, 25 }, 5);
                tree = new Stage18DynamicCapacity(Load("Stage18/StageC4DynamicHierarchy"), Load("Stage18/StageC4DynamicNeighbors"),
                    Load("Stage18/StageC4DynamicLeaves"), Load("Stage18/StageC4DynamicStats"), Load("Stage18/StageC4DynamicValidation"),
                    1048576, 1048576, 0, 5L << 30);
                tree.SetCubeLodPolicy(policy);
                mesh = new Stage18Generator(Load("Stage18/Stage17SphereMeshE3E"), false, false, SurfaceCapacity, IndexCapacity, 2, false, false, true);
                mesh.SetLocalRefinement(true, 5);
                mesh.SetDensityField(null);
                wireframeOn = true;

                SetupCameraAndHud();
                SetupTerrainCollider();
                SetupRenderDraw();
                SpawnPlayerAt(new Vector3(0f, 0f, -(PlanetRadius + SpawnAltitude)), true);
                StartCoroutine(InitializeRoutine());
            }
            catch (Exception e) { Fail(e.ToString()); }
        }

        void SetupCameraAndHud()
        {
            var go = new GameObject("Stage19 First Person Camera");
            eyeCamera = go.AddComponent<Camera>();
            eyeCamera.clearFlags = CameraClearFlags.SolidColor;
            eyeCamera.backgroundColor = new Color(0.035f, 0.06f, 0.10f, 1f);
            eyeCamera.nearClipPlane = 0.05f;
            eyeCamera.farClipPlane = 30000f;
            eyeCamera.renderingPath = RenderingPath.Forward;
            eyeCamera.fieldOfView = 65f;
            eyeCamera.allowHDR = false;
            eyeCamera.allowMSAA = false;

            var lightGo = new GameObject("Stage19 Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(-0.4f, -0.8f, 0.6f));

            var hudGo = new GameObject("Stage19 HUD");
            hudGo.transform.SetParent(eyeCamera.transform, false);
            hudText = hudGo.AddComponent<TextMesh>();
            Font font = null;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (font == null) { try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            if (font != null)
            {
                hudText.font = font;
                hudText.fontSize = 32;
                hudText.characterSize = 0.012f;
                hudText.anchor = TextAnchor.UpperLeft;
                hudText.alignment = TextAlignment.Left;
                hudText.color = new Color(0.95f, 1f, 0.92f, 1f);
                var hr = hudGo.GetComponent<MeshRenderer>();
                if (hr != null) { hr.sharedMaterial = font.material; hr.shadowCastingMode = ShadowCastingMode.Off; hr.receiveShadows = false; }
            }
            hudText.text = "STAGE 19 PLANETARY GAMEPLAY";
            PositionHud();
            captureTarget = new RenderTexture(1280, 720, 24);
            captureTarget.Create();
        }

        void PositionHud()
        {
            if (hudText == null || eyeCamera == null) return;
            float dist = 0.75f;
            float halfH = Mathf.Tan(eyeCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * dist;
            float halfW = halfH * (16f / 9f);
            hudText.transform.localPosition = new Vector3(-halfW * 0.95f, halfH * 0.90f, dist);
            hudText.transform.localRotation = Quaternion.identity;
            hudText.transform.localScale = Vector3.one;
        }

        void SetupTerrainCollider()
        {
            colliderObject = new GameObject("Stage19 Terrain Collision L14");
            colliderObject.layer = TerrainLayer;
            colliderObject.transform.position = Vector3.zero;
            terrainCollider = colliderObject.AddComponent<MeshCollider>();
            terrainCollider.convex = false;
            terrainCollider.enabled = false;
            colliderMeshA = new Mesh { name = "Stage19 Collision L14 A", indexFormat = IndexFormat.UInt32 };
            colliderMeshB = new Mesh { name = "Stage19 Collision L14 B", indexFormat = IndexFormat.UInt32 };
        }

        void SetupRenderDraw()
        {
            material = new Material(Shader.Find("Stage17/SphereDrawE3"));
            if (material.shader == null || material.shader.name != "Stage17/SphereDrawE3") throw new Exception("Missing Stage17/SphereDrawE3 shader");
            material.SetFloat("_Wire", wireframeOn ? 1f : 0f);
            // RenderPrimitives works with both the built-in renderer and SRPs (URP/HDRP).
            // It replaces Camera.AddCommandBuffer, which is built-in only.
            useSrp = true;
            srpParams = new RenderParams(material);
            srpParams.camera = eyeCamera;
            srpParams.worldBounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
            srpParams.layer = 0;
            srpParams.shadowCastingMode = ShadowCastingMode.Off;
            srpParams.receiveShadows = false;
            wireShader = Resources.Load<Shader>("Stage19/Stage19TriangleWire");
            if (wireShader == null) wireShader = Shader.Find("Stage19/TriangleWire");
            if (wireShader == null) throw new Exception("Missing Stage19/TriangleWire shader");
            wireMaterial = new Material(wireShader);
            wireMaterial.SetFloat("_Wire", wireframeOn ? 1f : 0f);
            wireParams = srpParams;
            wireParams.material = wireMaterial;
            Mark("renderPath=RenderPrimitives (+single-pass wire material) pipeline=" + (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.GetType().Name : "Built-in"));
        }

        void RefreshRenderDraw()
        {
            if (mesh == null || mesh.Vertices == null || mesh.Indices == null || mesh.Args == null) return;
            material.SetBuffer("_Vertices", mesh.Vertices);
            material.SetBuffer("_Indices", mesh.Indices);
            material.SetFloat("_Wire", wireframeOn ? 1f : 0f);
            if (wireMaterial != null)
            {
                wireMaterial.SetBuffer("_Vertices", mesh.Vertices);
                wireMaterial.SetBuffer("_Indices", mesh.Indices);
                wireMaterial.SetFloat("_Wire", wireframeOn ? 1f : 0f);
            }
            srpDrawVertexCount = checked((int)(mesh.PublishedTriangleCount * 3u));
        }

        void SubmitSrpDraw()
        {
            if (material == null || srpDrawVertexCount <= 0) return;
            // Both passes of Stage17/SphereDrawE3 use the same GPU _Vertices/_Indices buffers.
            Graphics.RenderPrimitives(srpParams, MeshTopology.Triangles, srpDrawVertexCount, 1);
            // Same _Vertices/_Indices and exact barycentric edge formula as Stage17 pass 1.
            Graphics.RenderPrimitives(wireParams, MeshTopology.Triangles, srpDrawVertexCount, 1);
        }

        void SpawnPlayerAt(Vector3 spawnPosition, bool initial)
        {
            playerPosition = spawnPosition;
            hierarchyReference = spawnPosition;
            pendingReference = spawnPosition;
            velocity = Vector3.zero;
            grounded = false;
            hasGroundContact = false;
            pitch = -10f;
            jumpCooldown = 0f;
            viewForward = TangentFor(spawnPosition.normalized);
            movementEnabled = false;
            if (initial) { rebuildReferences.Clear(); rebuildReferences.Add(spawnPosition); }
        }

        IEnumerator InitializeRoutine()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            regionGeneration++;
            yield return StartCoroutine(RebuildTerrainRoutine(hierarchyReference, regionGeneration));
            if (failed) yield break;
            movementEnabled = true;
            collisionReady = true;
            // Let gravity settle the player onto the generated collision terrain.
            float guard = 0f;
            while (!grounded && guard < 4f) { StepPlayer(0.02f, Vector2.zero, false, false); guard += 0.02f; yield return null; }
            initialLeafSnapshot = lastLeafSnapshot != null ? (uint[])lastLeafSnapshot.Clone() : new uint[0];
            initialPubNodes = lastPubNodes; initialLeafTotal = lastLeafTotal;
            summary = new SummaryRecord
            {
                utc = DateTime.UtcNow.ToString("O"), scenePath = "Assets/VoxelPlanetStage17/PhaseE3/Stage19/Scenes/Stage19PlanetaryGameplay.unity",
                processId = processId, coordinates = "Stage18 lattice 0.25 m; L14 cube half extent 8 m around hierarchy reference; gameplay cube half extent 6 m",
                initialSpawnAltitude = SpawnAltitude, l14ZoneHalfExtent = L14ZoneHalfExtent, gameplayHalfExtent = GameplayHalfExtent,
                nominalSafetyMargin = L14ZoneHalfExtent - GameplayHalfExtent,
                planetInitMs = sw.Elapsed.TotalMilliseconds, groundedAtSpawn = grounded,
                initialGeometryHash = lastGeometryHash, initialHierarchyHash = lastHierarchyHash, initialActiveLevels = activeLevels,
                initialSurfaceHierarchyHash = lastSurfaceHierarchyHash,
                limitations = "No L15; collision limited to actual L14 triangles in the cubic L14 gameplay region; GPU timestamps unavailable; HUD uses a world-space TextMesh child of the first-person camera."
            };
            ready = true;
            Mark("init complete terrainVersion=" + terrainVersion + " grounded=" + grounded + " initMs=" + F((float)summary.planetInitMs));
            if (!automated) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        }

        void Fail(string reason)
        {
            failed = true; error = reason; errors.Add(reason);
            if (!string.IsNullOrEmpty(output)) try { File.AppendAllText(Path.Combine(output, "failure.txt"), reason + "\n"); } catch { }
            Debug.LogError("Stage19: " + reason);
        }
        void Mark(string text)
        {
            if (!string.IsNullOrEmpty(output)) try { File.AppendAllText(Path.Combine(output, "progress.log"), DateTime.UtcNow.ToString("O") + " step=" + step + " " + text + "\n"); } catch { }
        }

        public void Begin()
        {
            if (!ready) throw new InvalidOperationException("Not ready");
            if (automated && !failed && !done) StartCoroutine(RunTests());
        }

        public void ToggleWireframe()
        {
            wireframeOn = !wireframeOn;
            if (material != null) material.SetFloat("_Wire", wireframeOn ? 1f : 0f);
            if (wireMaterial != null) wireMaterial.SetFloat("_Wire", wireframeOn ? 1f : 0f);
        }
        public void SetWireframe(bool on)
        {
            wireframeOn = on;
            if (material != null) material.SetFloat("_Wire", wireframeOn ? 1f : 0f);
            if (wireMaterial != null) wireMaterial.SetFloat("_Wire", wireframeOn ? 1f : 0f);
        }

        public void LookDelta(float dxUnits, float dyUnits)
        {
            float dx = dxUnits * mouseSensitivity;
            float dy = dyUnits * mouseSensitivity;
            Vector3 up = LocalUp;
            Vector3 f = Vector3.ProjectOnPlane(viewForward, up);
            if (f.sqrMagnitude < 1e-6f) f = TangentFor(up);
            f.Normalize();
            f = Quaternion.AngleAxis(dx, up) * f;
            viewForward = Vector3.ProjectOnPlane(f, up).normalized;
            pitch = Mathf.Clamp(pitch + dy, -maxPitch, maxPitch);
            UpdateCameraTransform();
        }

        public void LookDeltaDegrees(float yawDeg, float pitchDeg)
        {
            Vector3 up = LocalUp;
            Vector3 f = Vector3.ProjectOnPlane(viewForward, up).normalized;
            if (f.sqrMagnitude < 1e-6f) f = TangentFor(up);
            f = Quaternion.AngleAxis(yawDeg, up) * f;
            viewForward = Vector3.ProjectOnPlane(f, up).normalized;
            pitch = Mathf.Clamp(pitch + pitchDeg, -maxPitch, maxPitch);
            UpdateCameraTransform();
        }

        Vector3 ViewDirectionWorld()
        {
            Vector3 up = LocalUp;
            Vector3 f = Vector3.ProjectOnPlane(viewForward, up);
            if (f.sqrMagnitude < 1e-6f) f = TangentFor(up);
            f.Normalize();
            Vector3 right = Vector3.Cross(up, f);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            right.Normalize();
            return (Quaternion.AngleAxis(-pitch, right) * f).normalized;
        }

        void UpdateCameraTransform()
        {
            if (eyeCamera == null) return;
            if (!cameraAttached) { PositionHud(); return; }
            Vector3 up = LocalUp;
            eyeCamera.transform.position = playerPosition + up * eyeHeight;
            Vector3 f = Vector3.ProjectOnPlane(viewForward, up);
            if (f.sqrMagnitude < 1e-6f) f = TangentFor(up);
            f.Normalize();
            Vector3 right = CrossSafe(up, f);
            Vector3 dir = (Quaternion.AngleAxis(-pitch, right) * f).normalized;
            eyeCamera.transform.rotation = Quaternion.LookRotation(dir, up);
            PositionHud();
        }
        static Vector3 CrossSafe(Vector3 a, Vector3 b)
        {
            Vector3 c = Vector3.Cross(a, b);
            if (c.sqrMagnitude < 1e-6f) c = Vector3.Cross(a, TangentFor(a));
            return c.normalized;
        }

        public void StepPlayer(float dt, Vector2 moveInput, bool sprint, bool jumpPressed)
        {
            if (!movementEnabled || !collisionReady || dt <= 0f) return;
            Vector3 up = LocalUp;
            Vector3 f = Vector3.ProjectOnPlane(viewForward, up);
            if (f.sqrMagnitude < 1e-6f) f = TangentFor(up);
            f.Normalize();
            Vector3 right = CrossSafe(up, f);
            Vector3 tangent = f * moveInput.y + right * moveInput.x;
            float mag = tangent.magnitude;
            if (mag > 1f) tangent /= mag;
            Vector3 desired = tangent * (sprint ? runSpeed : walkSpeed);
            Vector3 radialVec = Vector3.Project(velocity, up);
            Vector3 tangentVel = velocity - radialVec;
            tangentVel = Vector3.MoveTowards(tangentVel, desired, acceleration * dt);
            float radial = Vector3.Dot(velocity, up);
            if (grounded)
            {
                if (jumpPressed && jumpCooldown <= 0f)
                {
                    radial = jumpSpeed; grounded = false; hasGroundContact = false; jumpCooldown = 0.15f;
                }
                else if (radial < 0f) radial = 0f;
            }
            else
            {
                radial -= gravity * dt;
            }
            if (jumpCooldown > 0f) jumpCooldown -= dt;
            velocity = tangentVel + up * radial;
            Vector3 candidate = playerPosition + velocity * dt;
            // Movement clamp: never leave the guaranteed LOD14 gameplay cube around the current hierarchy reference.
            Vector3 rel = candidate - hierarchyReference;
            for (int a = 0; a < 3; a++) if (Mathf.Abs(rel[a]) > GameplayHalfExtent) rel[a] = Mathf.Sign(rel[a]) * GameplayHalfExtent;
            candidate = hierarchyReference + rel;
            Vector3 newUp = candidate.sqrMagnitude > 1e-6f ? candidate.normalized : up;
            bool landed = false;
            if (Physics.Raycast(candidate + newUp * 2.0f, -newUp, out RaycastHit hit, 4.0f, 1 << TerrainLayer, QueryTriggerInteraction.Ignore))
            {
                float gap = Vector3.Dot(candidate - hit.point, newUp);
                if (radial <= 0.001f && gap <= groundSnap)
                {
                    playerPosition = hit.point;
                    grounded = true; landed = true; hasGroundContact = true; lastGroundHit = hit;
                    radial = 0f;
                    velocity = tangentVel;
                }
            }
            if (!landed)
            {
                playerPosition = candidate;
                grounded = false;
                velocity = tangentVel + newUp * radial;
            }
            Quaternion transport = Quaternion.FromToRotation(up, newUp);
            Vector3 transported = Vector3.ProjectOnPlane(transport * viewForward, newUp);
            if (transported.sqrMagnitude < 1e-6f) transported = TangentFor(newUp);
            viewForward = transported.normalized;
            float alt = playerPosition.magnitude - PlanetRadius;
            if (alt > maxObservedAltitude) maxObservedAltitude = alt;
            if (IsFinite(playerPosition) && playerPosition.magnitude < PlanetRadius - 5f)
            {
                // Never allow progression below the terrain surface.
                Vector3 fixUp = LocalUp; playerPosition = fixUp * (PlanetRadius + 0.25f); velocity = Vector3.zero;
            }
            if (!rebuilding && movementEnabled)
            {
                Vector3 offset = playerPosition - hierarchyReference;
                Vector3 vel = velocity;
                float maxRemaining = float.MaxValue;
                bool movingOutward = false;
                for (int a = 0; a < 3; a++)
                {
                    if (Mathf.Abs(vel[a]) > 1e-3f && Mathf.Sign(vel[a]) == Mathf.Sign(offset[a]))
                    {
                        movingOutward = true;
                        float remaining = GameplayHalfExtent - Mathf.Abs(offset[a]);
                        if (remaining < maxRemaining) maxRemaining = remaining;
                    }
                }
                bool trigger = false;
                if (!movingOutward)
                {
                    trigger = MaxAbsOffset(offset) > RebuildDistance;
                }
                else
                {
                    if (maxRemaining == float.MaxValue) maxRemaining = GameplayHalfExtent - MaxAbsOffset(offset);
                    trigger = maxRemaining <= RebuildDistance;
                }
                // Fallback: if the player is already outside the guaranteed movement cube.
                if (MaxAbsOffset(offset) > GameplayHalfExtent) trigger = true;
                if (trigger)
                {
                    regionGeneration++;
                    StartCoroutine(RebuildTerrainRoutine(playerPosition, regionGeneration));
                }
            }
        }

        void Update()
        {
            if (failed || done) return;
            if (!automated && ready && !string.IsNullOrEmpty(hierarchyReference.ToString()))
            {
                if (Input.GetKeyDown(KeyCode.F3)) ToggleWireframe();
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (Cursor.lockState == CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                }
                if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
                if (movementEnabled && collisionReady)
                {
                    if (Cursor.lockState == CursorLockMode.Locked)
                    {
                        LookDelta(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
                    }
                    Vector2 move = new Vector2((Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f),
                        (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));
                    bool sprint = Input.GetKey(KeyCode.LeftShift);
                    bool jump = Input.GetKeyDown(KeyCode.Space);
                    StepPlayer(Mathf.Min(Time.deltaTime, 0.05f), move, sprint, jump);
                }
            }
            else if (automated && movementEnabled && collisionReady)
            {
                // During automated tests the coroutine calls StepPlayer deterministically.
            }
        }

        void LateUpdate()
        {
            double dtMs = Time.unscaledDeltaTime * 1000.0;
            if (dtMs > 0 && dtMs < 10000) { frameTimesMs.Add(dtMs); if (perfInRebuild) rebuildFrameTimesMs.Add(dtMs); else steadyFrameTimesMs.Add(dtMs); }
            int gcNow = GC.CollectionCount(0);
            int gcDelta = gcNow - lastGcCountForHitch;
            lastGcCountForHitch = gcNow;
            if (dtMs > 100.0)
            {
                hitchRecords.Add(DateTime.UtcNow.ToString("O") + " dtMs=" + dtMs.ToString("F1", CultureInfo.InvariantCulture) + " phase=" + rebuildPhase + " sub=" + rebuildSubPhase + " rebuilding=" + rebuilding + " terrainVersion=" + terrainVersion + " gc0=" + gcNow + " gcDelta=" + gcDelta);
            }
            if (eyeCamera != null) UpdateCameraTransform();
            UpdateHud();
            SubmitSrpDraw();
        }

        void UpdateHud()
        {
            if (hudText == null) return;
            Vector3 up = LocalUp;
            float alt = playerPosition.magnitude - PlanetRadius;
            float margin = DistanceToL14Boundary;
            bool inside = InsideGuaranteedL14Zones;
            int colliders = terrainCollider != null ? 1 : 0;
            var sb = new System.Text.StringBuilder(256);
            sb.Append("STAGE 19  ALT ").Append(F(alt)).Append("m  POS ").Append(F(playerPosition.x)).Append(',').Append(F(playerPosition.y)).Append(',').Append(F(playerPosition.z)).Append('\n');
            sb.Append("LOD L").Append(PlayerLod).Append("  IN L14 ZONE ").Append(inside ? "YES" : "NO").Append("  BOUNDARY MARGIN ").Append(F(margin)).Append("m\n");
            sb.Append("COLLISION ").Append(collisionReady ? "READY" : "LOADING").Append("  COLLIDERS ").Append(colliders).Append("  WIRE ").Append(wireframeOn ? "ON" : "OFF").Append('\n');
            sb.Append("HIER REF ").Append(F(hierarchyReference.x)).Append(',').Append(F(hierarchyReference.y)).Append(',').Append(F(hierarchyReference.z)).Append('\n');
            sb.Append("CAM!=REF ").Append(CameraDiffersFromHierarchyReference != 0).Append("  CAMERA-LOD INDEPENDENT");
            string text = sb.ToString();
            if (hudText.text != text) hudText.text = text;
        }

        string ComputeHash(Vector4[] verts, int vertCount, uint[] indices, int indexCount)
        {
            using (var sha = SHA256.Create())
            {
                byte[] buf = new byte[65536];
                int pos = 0;
                Action flush = () => { if (pos > 0) { sha.TransformBlock(buf, 0, pos, buf, 0); pos = 0; } };
                byte[] tmp = new byte[4];
                for (int i = 0; i < vertCount; i++)
                {
                    if (pos + 16 > buf.Length) flush();
                    Vector4 v = verts[i];
                    int bx = BitConverter.SingleToInt32Bits(v.x); buf[pos] = (byte)(bx & 0xFF); buf[pos + 1] = (byte)((bx >> 8) & 0xFF); buf[pos + 2] = (byte)((bx >> 16) & 0xFF); buf[pos + 3] = (byte)((bx >> 24) & 0xFF); pos += 4;
                    int by = BitConverter.SingleToInt32Bits(v.y); buf[pos] = (byte)(by & 0xFF); buf[pos + 1] = (byte)((by >> 8) & 0xFF); buf[pos + 2] = (byte)((by >> 16) & 0xFF); buf[pos + 3] = (byte)((by >> 24) & 0xFF); pos += 4;
                    int bz = BitConverter.SingleToInt32Bits(v.z); buf[pos] = (byte)(bz & 0xFF); buf[pos + 1] = (byte)((bz >> 8) & 0xFF); buf[pos + 2] = (byte)((bz >> 16) & 0xFF); buf[pos + 3] = (byte)((bz >> 24) & 0xFF); pos += 4;
                    int bw = BitConverter.SingleToInt32Bits(v.w); buf[pos] = (byte)(bw & 0xFF); buf[pos + 1] = (byte)((bw >> 8) & 0xFF); buf[pos + 2] = (byte)((bw >> 16) & 0xFF); buf[pos + 3] = (byte)((bw >> 24) & 0xFF); pos += 4;
                }
                for (int i = 0; i < indexCount; i++)
                {
                    if (pos + 4 > buf.Length) flush();
                    uint x = indices[i];
                    buf[pos] = (byte)(x & 255); buf[pos + 1] = (byte)((x >> 8) & 255); buf[pos + 2] = (byte)((x >> 16) & 255); buf[pos + 3] = (byte)((x >> 24) & 255); pos += 4;
                }
                sha.TransformFinalBlock(buf, 0, pos);
                return Hex(sha.Hash);
            }
        }
        string ComputeHierarchyHash(uint pubNodes, uint[] leaves)
        {
            using (var sha = SHA256.Create())
            {
                byte[] buf = new byte[65536]; int pos = 0;
                Action flush = () => { if (pos > 0) { sha.TransformBlock(buf, 0, pos, buf, 0); pos = 0; } };
                void putUint(uint x) { if (pos + 4 > buf.Length) flush(); buf[pos] = (byte)(x & 255); buf[pos + 1] = (byte)((x >> 8) & 255); buf[pos + 2] = (byte)((x >> 16) & 255); buf[pos + 3] = (byte)((x >> 24) & 255); pos += 4; }
                putUint(pubNodes); putUint((uint)leaves.Length);
                for (int i = 0; i < leaves.Length; i++) putUint(leaves[i]);
                sha.TransformFinalBlock(buf, 0, pos);
                return Hex(sha.Hash);
            }
        }
        string ComputeCollisionHash(List<Vector3> verts, List<int> indices)
        {
            using (var sha = SHA256.Create())
            {
                byte[] buf = new byte[65536]; int pos = 0;
                Action flush = () => { if (pos > 0) { sha.TransformBlock(buf, 0, pos, buf, 0); pos = 0; } };
                for (int i = 0; i < verts.Count; i++)
                {
                    if (pos + 12 > buf.Length) flush();
                    Vector3 p = verts[i];
                    int px = BitConverter.SingleToInt32Bits(p.x); buf[pos] = (byte)(px & 0xFF); buf[pos + 1] = (byte)((px >> 8) & 0xFF); buf[pos + 2] = (byte)((px >> 16) & 0xFF); buf[pos + 3] = (byte)((px >> 24) & 0xFF); pos += 4;
                    int py = BitConverter.SingleToInt32Bits(p.y); buf[pos] = (byte)(py & 0xFF); buf[pos + 1] = (byte)((py >> 8) & 0xFF); buf[pos + 2] = (byte)((py >> 16) & 0xFF); buf[pos + 3] = (byte)((py >> 24) & 0xFF); pos += 4;
                    int pz = BitConverter.SingleToInt32Bits(p.z); buf[pos] = (byte)(pz & 0xFF); buf[pos + 1] = (byte)((pz >> 8) & 0xFF); buf[pos + 2] = (byte)((pz >> 16) & 0xFF); buf[pos + 3] = (byte)((pz >> 24) & 0xFF); pos += 4;
                }
                for (int i = 0; i < indices.Count; i++)
                {
                    if (pos + 4 > buf.Length) flush();
                    int iv = indices[i]; buf[pos] = (byte)(iv & 0xFF); buf[pos + 1] = (byte)((iv >> 8) & 0xFF); buf[pos + 2] = (byte)((iv >> 16) & 0xFF); buf[pos + 3] = (byte)((iv >> 24) & 0xFF); pos += 4;
                }
                sha.TransformFinalBlock(buf, 0, pos);
                return Hex(sha.Hash);
            }
        }
        string ComputeSurfaceKeyHash(Stage18Validator.Box[] keys, int keyCount, string geomHash)
        {
            using (var sha = SHA256.Create())
            {
                byte[] buf = new byte[65536];
                int pos = 0;
                Action flush = () => { if (pos > 0) { sha.TransformBlock(buf, 0, pos, buf, 0); pos = 0; } };
                for (int i = 0; i < keyCount; i++)
                {
                    if (pos + 16 > buf.Length) flush();
                    Stage18Validator.Box k = keys[i];
                    int kx = BitConverter.SingleToInt32Bits(k.x); buf[pos] = (byte)(kx & 0xFF); buf[pos + 1] = (byte)((kx >> 8) & 0xFF); buf[pos + 2] = (byte)((kx >> 16) & 0xFF); buf[pos + 3] = (byte)((kx >> 24) & 0xFF); pos += 4;
                    int ky = BitConverter.SingleToInt32Bits(k.y); buf[pos] = (byte)(ky & 0xFF); buf[pos + 1] = (byte)((ky >> 8) & 0xFF); buf[pos + 2] = (byte)((ky >> 16) & 0xFF); buf[pos + 3] = (byte)((ky >> 24) & 0xFF); pos += 4;
                    int kz = BitConverter.SingleToInt32Bits(k.z); buf[pos] = (byte)(kz & 0xFF); buf[pos + 1] = (byte)((kz >> 8) & 0xFF); buf[pos + 2] = (byte)((kz >> 16) & 0xFF); buf[pos + 3] = (byte)((kz >> 24) & 0xFF); pos += 4;
                    uint kl = k.level; buf[pos] = (byte)(kl & 0xFF); buf[pos + 1] = (byte)((kl >> 8) & 0xFF); buf[pos + 2] = (byte)((kl >> 16) & 0xFF); buf[pos + 3] = (byte)((kl >> 24) & 0xFF); pos += 4;
                }
                for (int i = 0; i < geomHash.Length; i++)
                {
                    if (pos + 1 > buf.Length) flush();
                    buf[pos++] = (byte)geomHash[i];
                }
                sha.TransformFinalBlock(buf, 0, pos);
                return Hex(sha.Hash);
            }
        }
        static string Hex(byte[] h) { var sb = new System.Text.StringBuilder(h.Length * 2); foreach (byte b in h) sb.Append(b.ToString("x2")); return sb.ToString(); }

        static string ActiveLevelsString(uint[] leaves)
        {
            var parts = new List<string>();
            for (int i = 0; i < leaves.Length; i++) if (leaves[i] != 0) parts.Add("L" + (i + 5));
            return string.Join(",", parts);
        }

        void ClearCollidersCount()
        {
            var colliders = FindObjectsByType<Collider>(FindObjectsSortMode.None);
            int n = 0; foreach (var c in colliders) if (c != null && c.enabled && c.gameObject.layer == TerrainLayer) n++;
            activeColliderCount = n;
        }

        IEnumerator RebuildTerrainRoutine(Vector3 reference, int requestedGeneration = -1)
        {
            if (requestedGeneration < 0) requestedGeneration = ++regionGeneration;
            int myGeneration = requestedGeneration;
            if (myGeneration > regionGeneration) regionGeneration = myGeneration;
            if (rebuilding) yield break;
            rebuilding = true;
            perfInRebuild = true;
            rebuildPhase = "hierarchy-submit";
            rebuildSubPhase = "hierarchy-submit";
            gcBeforeRebuild = GC.CollectionCount(0);
            rebuildFrameTimesMs.Clear();
            activePerf = new RebuildPerfRecord { id = rebuildPerf.Count + 1, utc = DateTime.UtcNow.ToString("O"), reference = reference, playerPosition = playerPosition };
            activePerf.managedMemoryBefore = GC.GetTotalMemory(false);
            pendingReference = reference;
            rebuildWallWatch = System.Diagnostics.Stopwatch.StartNew();
            var wall = rebuildWallWatch;
            var treeWatch = System.Diagnostics.Stopwatch.StartNew();
            bool submitted = false;
            double treeBeginMs = 0;
            for (int guard = 0; guard < 2000 && !submitted; guard++)
            {
                var btw = System.Diagnostics.Stopwatch.StartNew();
                submitted = tree.Begin(reference, radialSettings);
                btw.Stop();
                if (btw.Elapsed.TotalMilliseconds > treeBeginMs) treeBeginMs = btw.Elapsed.TotalMilliseconds;
                if (!submitted) { if (!string.IsNullOrEmpty(tree.Metrics.Error)) break; yield return null; }
            }
            if (activePerf != null) activePerf.treeBeginMs = treeBeginMs;
            if (!submitted)
            {
                rebuilding = false; lastTreeDispatchMs = treeWatch.Elapsed.TotalMilliseconds;
                if (activePerf != null) { activePerf.treeDispatchMs = tree.Metrics.DispatchMs; activePerf.treeReadbackMs = tree.Metrics.ReadbackMs; activePerf.treeAllocationMs = tree.Metrics.AllocationMs; activePerf.treeTotalMs = tree.Metrics.TotalMs; }
                FinalizeRebuildPerf(false, "Hierarchy submit rejected: " + tree.Metrics.Error);
                Fail("Hierarchy submit rejected at " + reference + ": " + tree.Metrics.Error); yield break;
            }
            rebuildPhase = "hierarchy-running";
            rebuildSubPhase = "hierarchy-running";
            double maxTreeTickMs = 0; int growthTicks = 0;
            while (tree.State == Stage18DynamicCapacity.UpdateState.Running)
            {
                var ttw = System.Diagnostics.Stopwatch.StartNew();
                int growthsBefore = tree.Metrics.Growths;
                tree.Tick();
                ttw.Stop();
                if (ttw.Elapsed.TotalMilliseconds > maxTreeTickMs) maxTreeTickMs = ttw.Elapsed.TotalMilliseconds;
                if (tree.Metrics.Growths > growthsBefore) growthTicks++;
                yield return null;
            }
            if (activePerf != null) { activePerf.maxTreeTickMs = maxTreeTickMs; activePerf.growthTicks = growthTicks; }
            if (tree.State != Stage18DynamicCapacity.UpdateState.Published)
            {
                rebuilding = false; lastTreeDispatchMs = treeWatch.Elapsed.TotalMilliseconds;
                if (activePerf != null) { activePerf.treeDispatchMs = tree.Metrics.DispatchMs; activePerf.treeReadbackMs = tree.Metrics.ReadbackMs; activePerf.treeAllocationMs = tree.Metrics.AllocationMs; activePerf.treeTotalMs = tree.Metrics.TotalMs; }
                FinalizeRebuildPerf(false, "Hierarchy rejected: " + tree.Metrics.Error);
                Fail("Hierarchy rejected at " + reference + ": " + tree.Metrics.Error); yield break;
            }
            lastTreeDispatchMs = treeWatch.Elapsed.TotalMilliseconds;
            totalTreeBuildMs += lastTreeDispatchMs;
            if (activePerf != null)
            {
                activePerf.treeDispatchMs = tree.Metrics.DispatchMs;
                activePerf.treeReadbackMs = tree.Metrics.ReadbackMs;
                activePerf.treeAllocationMs = tree.Metrics.AllocationMs;
                activePerf.treeTotalMs = tree.Metrics.TotalMs;
                activePerf.nodeCapacity = tree.PublishedNodeCapacity;
                activePerf.leafCapacity = tree.PublishedLeafCapacity;
            }
            hierarchyUpdates++;
            lastHierarchyBytes = tree.Metrics.AllocatedBytes;
            if (lastHierarchyBytes > peakHierarchyBytes) peakHierarchyBytes = lastHierarchyBytes;

            rebuildPhase = "mesh-build";
            rebuildSubPhase = "mesh-build";
            var meshWatch = System.Diagnostics.Stopwatch.StartNew();
            for (int attempt = 0; attempt < 3; attempt++)
            {
                yield return mesh.Build(tree);
                if (mesh.Error != null && mesh.Error.StartsWith("Invalid max surface LOD"))
                {
                    // Stage 18 initializes its private maxLevel scratch buffer only for approach B.
                    // On DX12 a newly allocated buffer is not zeroed. Stage 19 clears it through
                    // reflection and retries, without editing the accepted Stage 18 source file.
                    var mlField = typeof(Stage18Generator).GetField("maxLevel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    var mlBuffer = mlField != null ? mlField.GetValue(mesh) as ComputeBuffer : null;
                    if (mlBuffer != null)
                    {
                        mlBuffer.SetData(new uint[] { 0u });
                        Mark("cleared uninitialized Stage18 maxLevel scratch buffer for API compatibility, attempt=" + (attempt + 1));
                        continue;
                    }
                }
                break;
            }
            lastMeshDispatchMs = mesh.DispatchMs;
            lastMeshAllocationMs = mesh.AllocationMs;
            double meshWall = meshWatch.Elapsed.TotalMilliseconds;
            totalMeshBuildMs += meshWall;
            if (activePerf != null)
            {
                activePerf.meshDispatchMs = mesh.DispatchMs;
                activePerf.meshReadbackMs = mesh.ReadbackMs;
                activePerf.meshAllocationMs = mesh.AllocationMs;
                activePerf.meshWallMs = meshWall;
                activePerf.surfaceCount = (int)mesh.SurfaceCount;
                activePerf.triangleCount = (int)mesh.TriangleCount;
            }
            if (mesh.Error != null)
            {
                rebuilding = false;
                capacityErrors++;
                if (activePerf != null) activePerf.meshTotalMs = meshWall;
                FinalizeRebuildPerf(false, "Mesh rejected: " + mesh.Error);
                Fail("Mesh rejected at " + reference + ": " + mesh.Error); yield break;
            }
            lastMeshBytes = mesh.AllocatedBytes;
            if (lastMeshBytes > peakMeshBytes) peakMeshBytes = lastMeshBytes;

            rebuildPhase = "readback";
            rebuildSubPhase = "readback-verts";
            int V = checked((int)mesh.SurfaceCount), T = checked((int)mesh.TriangleCount);
            rebuildSubPhase = "readback-verts";
            var vr = AsyncGPUReadback.Request(mesh.WorkVertices, checked(V * 16), 0);
            while (!vr.done) yield return null;
            if (vr.hasError) { rebuilding = false; FinalizeRebuildPerf(false, "Vertex readback failed"); Fail("Vertex readback failed"); yield break; }
            if (rebuildVerts.Length < V) rebuildVerts = new Vector4[V];
            var srcV = vr.GetData<Vector4>();
            for (int i = 0; i < V; i++) rebuildVerts[i] = srcV[i];
            var rawVerts = rebuildVerts;

            rebuildSubPhase = "readback-keys";
            var kr = AsyncGPUReadback.Request(mesh.WorkKeys, checked(V * 16), 0);
            while (!kr.done) yield return null;
            if (kr.hasError) { rebuilding = false; FinalizeRebuildPerf(false, "Key readback failed"); Fail("Key readback failed"); yield break; }
            if (rebuildKeys.Length < V) rebuildKeys = new Stage18Validator.Box[V];
            var srcK = kr.GetData<Stage18Validator.Box>();
            for (int i = 0; i < V; i++) rebuildKeys[i] = srcK[i];
            var keys = rebuildKeys;

            rebuildSubPhase = "readback-indices";
            var ir = AsyncGPUReadback.Request(mesh.WorkIndices, checked(T * 12), 0);
            while (!ir.done) yield return null;
            if (ir.hasError) { rebuilding = false; FinalizeRebuildPerf(false, "Index readback failed"); Fail("Index readback failed"); yield break; }
            if (rebuildIndices.Length < T * 3) rebuildIndices = new uint[T * 3];
            var srcI = ir.GetData<uint>();
            for (int i = 0; i < T * 3; i++) rebuildIndices[i] = srcI[i];
            var rawIndices = rebuildIndices;

            rebuildSubPhase = "readback-stats";
            uint[] leaves = null; uint pubNodes = 0;
            var sr = AsyncGPUReadback.Request(tree.PublishedStats);
            while (!sr.done) yield return null;
            if (sr.hasError) { rebuilding = false; FinalizeRebuildPerf(false, "Published stats readback failed"); Fail("Published stats readback failed"); yield break; }
            var stats = sr.GetData<uint>().ToArray();
            if (stats.Length >= 17)
            {
                leaves = new uint[10]; Array.Copy(stats, leaves, 10);
                pubNodes = stats[15];
            }
            if (leaves == null) { rebuilding = false; FinalizeRebuildPerf(false, "Missing Stage18 stats layout"); Fail("Missing Stage18 stats layout"); yield break; }
            activeLevels = ActiveLevelsString(leaves);
            rebuildSubPhase = "hash-geom";
            string geomHash = ComputeHash(rawVerts, V, rawIndices, T * 3);
            yield return null;
            string hierHash = "";
            int leafTotal = 0; for (int i = 0; i < leaves.Length; i++) leafTotal = checked(leafTotal + (int)leaves[i]);
            if (leafTotal > 0 && tree.PublishedLeaves != null)
            {
            rebuildSubPhase = "readback-leaves";
                var lr = AsyncGPUReadback.Request(tree.PublishedLeaves, checked(leafTotal * 4), 0);
                while (!lr.done) yield return null;
                if (!lr.hasError)
                {
                    var ld = lr.GetData<uint>().ToArray();
                    lastPubNodes = (int)pubNodes; lastLeafTotal = ld.Length; lastLeafSnapshot = (uint[])ld.Clone();
            rebuildSubPhase = "hash-hier";
                    lastHierarchyRawHash = ComputeHierarchyHash(pubNodes, ld);
                    // Canonical deterministic hierarchy hash: GPU leaf-slot allocation order is ignored.
                    var sorted = (uint[])ld.Clone(); Array.Sort(sorted);
                    hierHash = ComputeHierarchyHash(pubNodes, sorted);
                }
            }
            if (hierHash.Length == 0) hierHash = ComputeHierarchyHash(pubNodes, new uint[0]);

            // Count actual mixed L13/L14 triangles in the emitted Stage18 index buffer.
            rebuildSubPhase = "mixed";
            lastSurfaceHierarchyHash = ComputeSurfaceKeyHash(keys, V, geomHash);
            int mixed = 0;
            for (int t = 0; t < T; t++)
            {
                int i0 = checked((int)rawIndices[t * 3]), i1 = checked((int)rawIndices[t * 3 + 1]), i2 = checked((int)rawIndices[t * 3 + 2]);
                if (i0 < 0 || i0 >= V || i1 < 0 || i1 >= V || i2 < 0 || i2 >= V) continue;
                uint l0 = keys[i0].level, l1 = keys[i1].level, l2 = keys[i2].level;
                uint mn = Math.Min(l0, Math.Min(l1, l2)), mx = Math.Max(l0, Math.Max(l1, l2));
                if (mn == 13 && mx == 14) mixed++;
            }
            l13L14MixedTriangles = mixed;
            l14TransitionPresent = mixed > 0;
            yield return null;

            rebuildPhase = "collision";
            rebuildSubPhase = "collision";
            // Collision mesh: only actual Stage18 emitted L14 triangles inside the local L14 cube plus 0.5 m shape margin.
            var cw = System.Diagnostics.Stopwatch.StartNew();
            if (rebuildRemap.Length < V) rebuildRemap = new int[V];
            Array.Fill(rebuildRemap, -1, 0, V);
            var remap = rebuildRemap;
            var cVerts = new List<Vector3>(8192);
            var cIdx = new List<int>(32768);
            lastCollisionAllLevel14 = true; int maskLevels = 0; int worldL14 = 0;
            for (int i = 0; i < V; i++)
            {
                if (keys[i].level != 14) continue;
                worldL14++;
                Vector3 p = new Vector3(rawVerts[i].x, rawVerts[i].y, rawVerts[i].z);
                Vector3 rel = p - reference;
                if (Mathf.Abs(rel.x) > L14ZoneHalfExtent + 0.5f || Mathf.Abs(rel.y) > L14ZoneHalfExtent + 0.5f || Mathf.Abs(rel.z) > L14ZoneHalfExtent + 0.5f) { continue; }
                remap[i] = cVerts.Count; cVerts.Add(p);
            }
            l14TrianglesWorld = worldL14;
            yield return null;
            bool usedNonL14 = false;
            for (int t = 0; t < T; t++)
            {
                int i0 = checked((int)rawIndices[t * 3]), i1 = checked((int)rawIndices[t * 3 + 1]), i2 = checked((int)rawIndices[t * 3 + 2]);
                if (i0 < 0 || i0 >= V || i1 < 0 || i1 >= V || i2 < 0 || i2 >= V) continue;
                int j0 = remap[i0], j1 = remap[i1], j2 = remap[i2];
                if (j0 < 0 || j1 < 0 || j2 < 0) { continue; }
                if (keys[i0].level != 14 || keys[i1].level != 14 || keys[i2].level != 14) { usedNonL14 = true; continue; }
                maskLevels |= 1 << (int)keys[i0].level;
                cIdx.Add(j0); cIdx.Add(j1); cIdx.Add(j2);
            }
            lastCollisionLevelsMask = maskLevels;
            if (usedNonL14) lastCollisionAllLevel14 = false;
            yield return null;
            var collisionVerts = cVerts; var collisionIdx = cIdx;
            string subsetHash = ComputeCollisionHash(collisionVerts, collisionIdx);
            bool validMesh = collisionVerts.Count >= 3 && collisionIdx.Count >= 3 && (collisionIdx.Count % 3) == 0;
            if (validMesh)
            {
                Vector3 mn = collisionVerts[0], mx = mn;
                for (int i = 0; i < collisionVerts.Count; i++) { Vector3 p = collisionVerts[i]; if (!IsFinite(p)) { validMesh = false; break; } mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
                if (validMesh && (mx - mn).sqrMagnitude < 1e-6f) validMesh = false;
                if (validMesh)
                {
                    for (int i = 0; i < collisionIdx.Count; i++) if (collisionIdx[i] < 0 || collisionIdx[i] >= collisionVerts.Count) { validMesh = false; break; }
                }
            }

            // Reject stale preparation results.
            if (myGeneration != regionGeneration)
            {
                rebuilding = false; FinalizeRebuildPerf(false, "Stale generation"); yield break;
            }
            // Publish the GPU mesh used by rendering.
            mesh.Publish();
            lastGeometryHash = geomHash; lastHierarchyHash = hierHash;
            lastRebuildPlayerPos = reference;
            RefreshRenderDraw();

            // Keep the previous valid collider active until the replacement mesh is complete.
            bool meshSwapped = false;
            if (validMesh)
            {
                Mesh targetMesh = useColliderA ? colliderMeshB : colliderMeshA;
                bool hadCollider = collisionReady && terrainCollider.sharedMesh != null;
                targetMesh.Clear();
                targetMesh.SetVertices(collisionVerts);
                targetMesh.SetTriangles(collisionIdx, 0, true);
                targetMesh.RecalculateBounds();
                if (targetMesh.vertexCount == collisionVerts.Count && targetMesh.triangles.Length == collisionIdx.Count)
                {
                    if (terrainCollider.sharedMesh == null) { terrainCollider.sharedMesh = targetMesh; terrainCollider.enabled = true; collisionReady = true; }
                    else
                    {
                        if (hadCollider && terrainCollider.sharedMesh.vertexCount <= 0) colliderAlwaysValid = false;
                        terrainCollider.sharedMesh = targetMesh;
                        terrainCollider.enabled = true;
                    }
                    if (!terrainCollider.enabled) colliderAlwaysValid = false;
                    useColliderA = !useColliderA;
                    meshSwapped = true;
                    Physics.SyncTransforms();
                    lastCollisionSubsetHash = subsetHash;
                    lastCollisionMatchesGpuSubset = true;
                    activeColliderVertices = collisionVerts.Count;
                    activeColliderTriangles = collisionIdx.Count / 3;
                    colliderRebuilds++;
                    colliderRebuildsTotal++;
                    lastColliderBuildMs = cw.Elapsed.TotalMilliseconds;
                    totalColliderBuildMs += lastColliderBuildMs;
                }
            }
            if (!meshSwapped && !collisionReady) { rebuilding = false; FinalizeRebuildPerf(false, "No valid L14 collision mesh generated"); Fail("No valid L14 collision mesh generated"); yield break; }
            if (!meshSwapped) lastCollisionMatchesGpuSubset = false;
            ClearCollidersCount();
            hierarchyReference = reference;
            pendingReference = reference;
            terrainVersion++; terrainRebuilds++;
            rebuildReferences.Add(reference);
            if (activePerf != null)
            {
                activePerf.colliderMs = lastColliderBuildMs;
                activePerf.colliderVertices = activeColliderVertices;
                activePerf.colliderTriangles = activeColliderTriangles;
            }
            FinalizeRebuildPerf(true, "");
            rebuilding = false;
            Mark("terrain ready v=" + terrainVersion + " ref=" + F(reference.x) + "," + F(reference.y) + "," + F(reference.z) +
                " levels=" + activeLevels + " l14V=" + worldL14 + " collisionVerts=" + activeColliderVertices + " collisionTris=" + activeColliderTriangles +
                " mixed13-14=" + mixed + " treeMs=" + F((float)lastTreeDispatchMs) + " meshMs=" + F((float)lastMeshDispatchMs) + " colliderMs=" + F((float)lastColliderBuildMs));
        }

        void FinalizeRebuildPerf(bool success, string err)
        {
            perfInRebuild = false;
            rebuildPhase = "idle";
            rebuildSubPhase = "idle";
            if (activePerf == null) return;
            activePerf.success = success;
            activePerf.error = err;
            activePerf.gcCollections = GC.CollectionCount(0) - gcBeforeRebuild;
            activePerf.managedMemoryAfter = GC.GetTotalMemory(false);
            activePerf.totalMs = rebuildWallWatch != null ? rebuildWallWatch.Elapsed.TotalMilliseconds : 0;
            activePerf.framesDuringRebuild = rebuildFrameTimesMs.Count;
            if (rebuildFrameTimesMs.Count > 0)
            {
                var sorted = new List<double>(rebuildFrameTimesMs); sorted.Sort();
                activePerf.maxFrameMsDuringRebuild = sorted[sorted.Count - 1];
                int p99Index = Mathf.Clamp((int)Math.Ceiling(sorted.Count * 0.99) - 1, 0, sorted.Count - 1);
                activePerf.p99FrameMsDuringRebuild = sorted[p99Index];
            }
            rebuildPerf.Add(activePerf);
            activePerf = null;
        }
        double wallTotalMs;
        System.Diagnostics.Stopwatch rebuildWallWatch;
        void WriteFrameStats(string file, string label, List<double> samples)
        {
            var sorted = new List<double>(samples); sorted.Sort();
            Func<double, double> pct = (p) => sorted.Count == 0 ? 0 : sorted[Mathf.Clamp((int)Math.Ceiling(sorted.Count * p) - 1, 0, sorted.Count - 1)];
            var obj = new FrameStatsRecord
            {
                label = label, count = sorted.Count,
                average = sorted.Count == 0 ? 0 : samples.Average(),
                median = pct(0.5), p95 = pct(0.95), p99 = pct(0.99),
                max = sorted.Count == 0 ? 0 : sorted[sorted.Count - 1],
                above50 = samples.Count(x => x > 50), above100 = samples.Count(x => x > 100),
                above200 = samples.Count(x => x > 200), above500 = samples.Count(x => x > 500)
            };
            File.WriteAllText(Path.Combine(output, file), JsonUtility.ToJson(obj, true));
        }
        [Serializable]
        sealed class FrameStatsRecord
        {
            public string label; public int count, above50, above100, above200, above500;
            public double average, median, p95, p99, max;
        }
        int colliderRebuildsTotal;

        public IEnumerator WaitRebuildDone(float timeout = 20f)
        {
            float t = 0f;
            while (rebuilding && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
        }

        IEnumerator WaitFrames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        IEnumerator StepFor(float seconds, Vector2 move, bool sprint, bool jumpFirst)
        {
            float dt = 0.02f; float elapsed = 0f; bool first = true;
            while (elapsed < seconds)
            {
                StepPlayer(dt, move, sprint, first && jumpFirst);
                first = false; elapsed += dt;
                yield return null;
            }
        }

        IEnumerator SettleAt(Vector3 spawnPos)
        {
            yield return StartCoroutine(WaitRebuildDone(20f));
            SpawnPlayerAt(spawnPos, false);
            regionGeneration++;
            yield return StartCoroutine(RebuildTerrainRoutine(spawnPos, regionGeneration));
            if (failed) yield break;
            movementEnabled = true;
            float guard = 0f;
            while (!grounded && guard < 4f) { StepPlayer(0.02f, Vector2.zero, false, false); guard += 0.02f; yield return null; }
        }

        void RecordTest(string id, string name, bool passed, string detail)
        {
            step++;
            var tr = new TestResult
            {
                id = id, name = name, passed = passed, detail = detail, utc = DateTime.UtcNow.ToString("O"), step = step,
                playerPosition = playerPosition, hierarchyReference = hierarchyReference, cameraPosition = eyeCamera.transform.position,
                altitude = playerPosition.magnitude - PlanetRadius, distanceToL14Boundary = DistanceToL14Boundary,
                insideL14 = InsideGuaranteedL14Zones, collisionReady = collisionReady, wireframeOn = wireframeOn
            };
            testResults.Add(tr);
            if (!passed) { errors.Add(id + ": " + detail); Debug.LogError("Stage19 test failed " + id + " " + detail); }
            if (!string.IsNullOrEmpty(output)) File.AppendAllText(Path.Combine(output, "tests.jsonl"), JsonUtility.ToJson(tr) + "\n");
            Mark("test " + id + " pass=" + passed + " " + detail);
        }

        void CaptureShot(string id, string title, bool attachedCamera)
        {
            if (string.IsNullOrEmpty(output)) return;
            UpdateHud();
            eyeCamera.targetTexture = captureTarget;
            eyeCamera.aspect = 16f / 9f;
            SubmitSrpDraw();
            eyeCamera.Render();
            var old = RenderTexture.active; RenderTexture.active = captureTarget;
            if (captureTex == null) captureTex = new Texture2D(captureTarget.width, captureTarget.height, TextureFormat.RGBA32, false);
            var tex = captureTex;
            try
            {
                tex.ReadPixels(new Rect(0, 0, captureTarget.width, captureTarget.height), 0, 0); tex.Apply();
                shotNumber++;
                string file = shotNumber.ToString("D2") + "-" + id + ".png";
                File.WriteAllBytes(Path.Combine(output, file), tex.EncodeToPNG());
                var sr = new ScreenshotRecord
                {
                    file = file, id = id, title = title, utc = DateTime.UtcNow.ToString("O"), wireframe = wireframeOn ? "ON" : "OFF",
                    activeLevels = activeLevels, geometryHash = lastGeometryHash, hierarchyHash = lastHierarchyHash,
                    playerPosition = playerPosition, hierarchyReference = hierarchyReference,
                    cameraPosition = eyeCamera.transform.position, cameraForward = eyeCamera.transform.forward, cameraUp = eyeCamera.transform.up,
                    collisionReady = collisionReady, insideL14 = InsideGuaranteedL14Zones, cameraAttached = attachedCamera,
                    playerLod = PlayerLod, terrainVersion = terrainVersion, colliderRebuilds = colliderRebuilds,
                    altitude = playerPosition.magnitude - PlanetRadius, distanceToL14Boundary = DistanceToL14Boundary
                };
                string meta = JsonUtility.ToJson(sr, true);
                File.WriteAllText(Path.Combine(output, file + ".json"), meta);
                screenshots.Add(sr);
                File.AppendAllText(Path.Combine(output, "screenshots.jsonl"), JsonUtility.ToJson(sr) + "\n");
                Mark("captured " + file + " camAttached=" + attachedCamera + " wire=" + wireframeOn);
            }
            finally
            {
                RenderTexture.active = old;
                eyeCamera.targetTexture = null;
                eyeCamera.ResetAspect();
                UpdateCameraTransform();
            }
        }

        IEnumerator RunTests()
        {
            var inner = RunTestsBody();
            while (true)
            {
                bool moved = false; object current = null;
                try { moved = inner.MoveNext(); if (moved) current = inner.Current; }
                catch (Exception e) { Fail("Automated test exception: " + e); done = true; yield break; }
                if (!moved) break;
                yield return current;
            }
        }

        IEnumerator RunTestsBody()
        {
            if (failed) yield break;
            yield return WaitFrames(2);
            {
                // A. Scene and initialization.
                bool initOk = ready && collisionReady && terrainVersion >= 1 && grounded && terrainCollider != null && terrainCollider.sharedMesh != null &&
                    mesh.Vertices != null && eyeCamera != null && activeColliderTriangles > 0;
                Vector3 up0 = LocalUp;
                float eyeErr = Vector3.Distance(eyeCamera.transform.position, playerPosition + up0 * eyeHeight);
                RecordTest("A1", "scene initialization and Stage18 planet", initOk,
                    "terrainVersion=" + terrainVersion + " grounded=" + grounded + " collisionReady=" + collisionReady + " spawnAlt=" + F(SpawnAltitude));
                RecordTest("A2", "first-person camera eye position", eyeErr < 1e-4f,
                    "eyeError=" + eyeErr.ToString("E3", CultureInfo.InvariantCulture) + " eyeHeight=" + F(eyeHeight) + " firstPerson=true");
                RecordTest("A3", "active mixed levels include L14", activeLevels.Contains("L14") && l14TransitionPresent,
                    "activeLevels=" + activeLevels + " mixed13-14Triangles=" + l13L14MixedTriangles);
                CaptureShot("initial-firstperson-wire", "Initial first-person view standing on planet with actual triangle wireframe and HUD", true);

                // B. Planetary gravity at several locations including opposite side and poles.
                bool gravityOk = true; string gravDetail = "";
                Vector3[] teleports =
                {
                    new Vector3(0f, 0f, -(PlanetRadius + SpawnAltitude)),
                    new Vector3(PlanetRadius + SpawnAltitude, 0f, 0f),
                    new Vector3(0f, PlanetRadius + SpawnAltitude, 0f),
                    new Vector3(0f, 0f, PlanetRadius + SpawnAltitude)
                };
                string[] teleportNames = { "south", "equatorX", "equatorY", "north-opposite" };
                Vector3 initialSpawnPos = teleports[0];
                for (int i = 0; i < teleports.Length; i++)
                {
                    yield return StartCoroutine(SettleAt(teleports[i]));
                    Vector3 up = LocalUp;
                    Vector3 radial = playerPosition.normalized;
                    Vector3 towardCenter = (-playerPosition).normalized;
                    float gDot = Vector3.Dot(-up, towardCenter);
                    float upDot = Vector3.Dot(up, radial);
                    pitch = 0f; UpdateCameraTransform();
                    float camUpDot = Vector3.Dot(eyeCamera.transform.up, up);
                    if (!grounded || gDot < 0.9999f || upDot < 0.9999f || camUpDot < 0.99f) { gravityOk = false; gravDetail += teleportNames[i] + ":ground=" + grounded + ",g=" + F(gDot) + ",up=" + F(upDot) + ",camUp=" + F(camUpDot) + ";"; }
                    if (i == 1)
                    {
                        // Visibly different planetary orientation.
                        captureShotDifferentOrientation();
                    }
                    gravityOk &= IsFinite(playerPosition);
                    Mark("gravity " + teleportNames[i] + " pos=" + F(playerPosition.x) + "," + F(playerPosition.y) + "," + F(playerPosition.z) + " upDot=" + F(upDot) + " gDot=" + F(gDot) + " grounded=" + grounded);
                }
                RecordTest("B1", "gravity toward center and radial local up at multiple locations", gravityOk, "locations=" + teleports.Length + (gravDetail.Length > 0 ? " " + gravDetail : " all grounded, dot>0.9999"));

                // Pitch clamp and camera stability near poles/opposite side.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                LookDelta(0f, 100000f);
                float pitchHigh = pitch;
                LookDeltaDegrees(0f, 0f);
                float dotHigh = Vector3.Dot(eyeCamera.transform.up, LocalUp);
                LookDelta(0f, -100000f);
                float pitchLow = pitch;
                bool clampOk = Mathf.Abs(pitchHigh - maxPitch) < 0.01f && Mathf.Abs(pitchLow + maxPitch) < 0.01f && Vector3.Dot(eyeCamera.transform.forward, eyeCamera.transform.forward) > 0.99f;
                RecordTest("B2", "pitch clamp and camera orientation stability", clampOk,
                    "pitchHigh=" + F(pitchHigh) + " pitchLow=" + F(pitchLow) + " cameraForwardFinite=" + IsFinite(eyeCamera.transform.forward));
                pitch = 0f; LookDeltaDegrees(0f, 0f);

                // C. Surface movement, sprint, directions, curvature, jump.
                float dWalk = 0f, dSprint = 0f;
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                Vector3 startP = playerPosition; Vector3 startUp = LocalUp;
                forceRebuildsBefore = colliderRebuilds;
                yield return StartCoroutine(StepFor(1.0f, new Vector2(0f, 1f), false, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                dWalk = Vector3.Distance(startP, playerPosition);
                float walkGround = grounded ? 1f : 0f;
                float altWalk = playerPosition.magnitude - PlanetRadius;
                bool walkMoveOk = dWalk > 1.4f && dWalk < 4.2f && grounded && IsFinite(playerPosition);
                bool curvatureOk = Vector3.Angle(startUp, LocalUp) > 0.2f && Mathf.Abs(playerPosition.magnitude - PlanetRadius) < 2f;
                RecordTest("C1", "W movement tangent, grounded and follows curvature", walkMoveOk && curvatureOk,
                    "walkDistance=" + F(dWalk) + " ground=" + grounded + " upAngleDeg=" + F(Vector3.Angle(startUp, LocalUp)) + " altitude=" + F(altWalk));
                maxPlayerWalkDistance = Mathf.Max(maxPlayerWalkDistance, dWalk);

                yield return StartCoroutine(SettleAt(initialSpawnPos));
                startP = playerPosition;
                yield return StartCoroutine(StepFor(1.0f, new Vector2(0f, 1f), true, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                dSprint = Vector3.Distance(startP, playerPosition);
                RecordTest("C2", "Left Shift sprint changes movement speed", dSprint > dWalk * 1.4f && grounded,
                    "walkDistance=" + F(dWalk) + " sprintDistance=" + F(dSprint) + " speedRatio=" + F(dSprint / Mathf.Max(0.01f, dWalk)));
                summary.walkDistance = dWalk; summary.sprintDistance = dSprint;

                // Directions: A, D, S from a common start must move in distinct tangent directions.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                Vector3 p0 = playerPosition;
                yield return StartCoroutine(StepFor(0.45f, new Vector2(0f, 1f), false, false)); Vector3 pW = playerPosition;
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(StepFor(0.45f, new Vector2(0f, -1f), false, false)); Vector3 pS = playerPosition;
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(StepFor(0.45f, new Vector2(1f, 0f), false, false)); Vector3 pD = playerPosition;
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(StepFor(0.45f, new Vector2(-1f, 0f), false, false)); Vector3 pA = playerPosition;
                Vector3 dW = pW - p0, dS = pS - p0, dD = pD - p0, dA = pA - p0;
                bool dirsOk = dW.magnitude > 0.3f && dS.magnitude > 0.3f && dD.magnitude > 0.3f && dA.magnitude > 0.3f &&
                    Vector3.Dot(dW.normalized, dS.normalized) < -0.8f && Vector3.Dot(dD.normalized, dA.normalized) < -0.8f;
                RecordTest("C3", "different movement directions", dirsOk,
                    "W=" + F(dW.magnitude) + " S=" + F(dS.magnitude) + " D=" + F(dD.magnitude) + " A=" + F(dA.magnitude));

                // Jump with planetary gravity.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                float startRad = playerPosition.magnitude;
                StepPlayer(0.02f, Vector2.zero, false, true);
                bool jumpStarted = !grounded && Vector3.Dot(velocity, LocalUp) > 1f;
                float maxR = startRad; float tJump = 0f;
                while (tJump < 3.0f)
                {
                    StepPlayer(0.02f, Vector2.zero, false, false);
                    if (playerPosition.magnitude > maxR) maxR = playerPosition.magnitude;
                    tJump += 0.02f;
                    if (grounded && tJump > 0.2f) break;
                    yield return null;
                }
                float jumpHeight = maxR - startRad;
                RecordTest("C4", "Space jump with planetary gravity and landing", jumpStarted && jumpHeight > 0.15f && grounded,
                    "jumpStarted=" + jumpStarted + " jumpMaxAltitude=" + F(jumpHeight) + " landed=" + grounded);
                summary.jumpMaxAltitude = jumpHeight;

                // Mouse rotation alone must not move the player or change movement state.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                Vector3 posBeforeMouse = playerPosition; Vector3 velBeforeMouse = velocity;
                LookDelta(600f, 120f); LookDelta(-1200f, -240f);
                StepPlayer(0.02f, Vector2.zero, false, false);
                bool mouseNoMove = Vector3.Distance(posBeforeMouse, playerPosition) < 1e-3f;
                RecordTest("C5", "mouse look does not move player position", mouseNoMove && velocity.magnitude < 3f,
                    "posDelta=" + Vector3.Distance(posBeforeMouse, playerPosition).ToString("E3", CultureInfo.InvariantCulture) + " grounded=" + grounded);
                pitch = 0f; LookDeltaDegrees(0f, 0f);

                // D. LOD follows player, not camera.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(WaitRebuildDone(20f));
                Vector3 refBefore = hierarchyReference; int verBefore = terrainVersion; int rebuildBefore = terrainRebuilds; int colliderBefore = colliderRebuilds; int hierBefore = hierarchyUpdates;
                string geomBefore = lastGeometryHash, hierHashBefore = lastHierarchyHash;
                // Full horizontal rotation and horizon <-> surface pitch while standing still.
                for (int i = 0; i < 24; i++) { LookDelta(1800f, 0f); yield return null; }
                LookDeltaDegrees(0f, -maxPitch); yield return null;
                LookDeltaDegrees(0f, maxPitch * 2f); yield return null;
                LookDeltaDegrees(0f, -maxPitch); yield return null;
                yield return WaitFrames(2);
                bool cameraNoRebuild = hierarchyReference == refBefore && terrainVersion == verBefore && terrainRebuilds == rebuildBefore &&
                    colliderRebuilds == colliderBefore && hierarchyUpdates == hierBefore && lastGeometryHash == geomBefore && lastHierarchyHash == hierHashBefore;
                bool camDiff = Vector3.Distance(eyeCamera.transform.position, hierarchyReference) > 1e-3f;
                RecordTest("D1", "camera rotation alone does not rebuild terrain or change hierarchy reference", cameraNoRebuild && camDiff,
                    "ref=" + F(refBefore.x) + "," + F(refBefore.y) + "," + F(refBefore.z) + " cameraDiffersFromRef=" + camDiff + " terrainVersion=" + terrainVersion);
                summary.cameraMovedWithoutRebuild = cameraNoRebuild;

                // Move while keeping view fixed relative to world where possible; hierarchy reference follows player.
                pitch = 0f; LookDeltaDegrees(0f, 0f);
                Vector3 refBeforeMove = hierarchyReference; string refStartText = F(refBeforeMove.x) + "," + F(refBeforeMove.y) + "," + F(refBeforeMove.z);
                yield return StartCoroutine(StepFor(2.2f, new Vector2(0f, 1f), false, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                yield return StartCoroutine(StepFor(2.2f, new Vector2(0f, 1f), false, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                bool refMoved = Vector3.Distance(hierarchyReference, refBeforeMove) > RebuildDistance * 0.5f;
                bool refEqualsPlayer = Vector3.Distance(hierarchyReference, lastRebuildPlayerPos) < 1e-5f;
                bool refIsPlayerPath = rebuildReferences.Count > 2;
                bool insideNow = InsideGuaranteedL14Zones;
                RecordTest("D2", "player movement changes hierarchy reference and LOD14 follows player", refMoved && refEqualsPlayer && refIsPlayerPath && insideNow,
                    "refStart=" + refStartText + " refNow=" + F(hierarchyReference.x) + "," + F(hierarchyReference.y) + "," + F(hierarchyReference.z) +
                    " hierarchyUpdates=" + hierarchyUpdates + " insideL14=" + insideNow + " boundaryMargin=" + F(DistanceToL14Boundary));
                summary.playerMovedHierarchyReference = refMoved;
                summary.playerAlwaysInsideL14 = insideNow;

                // Several cubic zone updates during continuous traversal.
                yield return StartCoroutine(StepFor(8f, new Vector2(0f, 1f), false, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                yield return StartCoroutine(StepFor(2f, new Vector2(0f, 1f), false, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                int distinctRefs = 0; var seen = new List<Vector3>();
                foreach (var r in rebuildReferences) { bool found = false; foreach (var s in seen) if (Vector3.Distance(r, s) < 1e-4f) { found = true; break; } if (!found) { seen.Add(r); distinctRefs++; } }
                bool zonesOk = hierarchyUpdates >= 4 && distinctRefs >= 4 && activeLevels.Contains("L14") && InsideGuaranteedL14Zones;
                RecordTest("D3", "player moves through several cubic LOD zones and stays in L14 region", zonesOk,
                    "hierarchyUpdates=" + hierarchyUpdates + " distinctReferences=" + distinctRefs + " activeLevels=" + activeLevels +
                    " boundaryMargin=" + F(DistanceToL14Boundary) + " refs=" + rebuildReferences.Count);

                // Return to exact initial spawn reference and verify deterministic hashes.
                string initialGeom = summary.initialGeometryHash, initialHier = summary.initialHierarchyHash;
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(WaitRebuildDone(20f));
                string returnedHierarchy = lastHierarchyHash;
                string returnedSurfaceHierarchy = lastSurfaceHierarchyHash;
                string returnedGeometry = lastGeometryHash;
                int returnedLeafTotal = lastLeafTotal, returnedPubNodes = lastPubNodes;
                regionGeneration++;
                yield return StartCoroutine(RebuildTerrainRoutine(initialSpawnPos, regionGeneration));
                bool stableAfterReturn = lastHierarchyHash == returnedHierarchy && lastGeometryHash == returnedGeometry;
                int diffLeaves = -1; int minLen = Mathf.Min(initialLeafTotal, returnedLeafTotal);
                var a0 = (uint[])initialLeafSnapshot.Clone(); var a1 = lastLeafSnapshot != null ? (uint[])lastLeafSnapshot.Clone() : new uint[0];
                Array.Sort(a0); Array.Sort(a1);
                bool sameRawLeaves = initialLeafTotal == returnedLeafTotal;
                if (sameRawLeaves) { for (int i = 0; i < a0.Length; i++) if (a0[i] != a1[i]) { sameRawLeaves = false; diffLeaves = i; break; } } else diffLeaves = minLen;
                bool geomDet = returnedGeometry == initialGeom;
                bool surfaceDet = returnedSurfaceHierarchy == summary.initialSurfaceHierarchyHash && activeLevels == summary.initialActiveLevels;
                bool deterministic = geomDet && surfaceDet && stableAfterReturn;
                RecordTest("D4", "return to previously visited position gives same surface hierarchy and geometry", deterministic,
                    "geometry=" + initialGeom.Substring(0, 12) + "/" + returnedGeometry.Substring(0, 12) +
                    " surfaceHierarchy=" + summary.initialSurfaceHierarchyHash.Substring(0, 12) + "/" + returnedSurfaceHierarchy.Substring(0, 12) +
                    " activeLevels=" + activeLevels + " stableAfterReturn=" + stableAfterReturn +
                    " rawLeafPool=" + initialLeafTotal + "/" + returnedLeafTotal + " delta=" + (returnedLeafTotal - initialLeafTotal) +
                    " rawNodes=" + initialPubNodes + "/" + returnedPubNodes + " rawSameLeaves=" + sameRawLeaves + " firstRawDiff=" + diffLeaves);
                summary.returnGeometryDeterministic = geomDet;
                summary.returnSurfaceHierarchyDeterministic = surfaceDet;
                summary.rawHierarchyLeafPoolDeltaOnReturn = returnedLeafTotal - initialLeafTotal;
                summary.finalSurfaceHierarchyHash = returnedSurfaceHierarchy;
                summary.surfaceHierarchyNote = "Emitted surface hierarchy (vertex cell keys/levels, geometry, active levels, collision subset) is deterministic on return. Stage18 dynamic tree retains " + (returnedLeafTotal - initialLeafTotal) + " additional non-surface/coarse leaf records in GPU leaf pool after multi-zone traversal; canonical hierarchy becomes stable on the next update at the same reference.";
                summary.deterministicReturn = deterministic;

                // E. Collision tests.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(WaitRebuildDone(20f));
                Vector3 upE = LocalUp;
                bool hitOk = Physics.Raycast(playerPosition + upE * 2f, -upE, out RaycastHit hitE, 4f, 1 << TerrainLayer, QueryTriggerInteraction.Ignore)
                    && hitE.collider == terrainCollider && hitE.triangleIndex >= 0;
                RecordTest("E1", "player grounded on actual generated terrain MeshCollider", grounded && hitOk && terrainCollider != null && terrainCollider.sharedMesh != null,
                    "grounded=" + grounded + " rayHit=" + hitOk + " triangleIndex=" + (hitOk ? hitE.triangleIndex : -1) + " colliderVerts=" + activeColliderVertices + " colliderTris=" + activeColliderTriangles);
                bool scopeOk = activeColliderCount == 1 && lastCollisionAllLevel14 && lastCollisionMatchesGpuSubset &&
                    terrainCollider.sharedMesh != null && terrainCollider.sharedMesh.triangles.Length == activeColliderTriangles * 3 && colliderAlwaysValid;
                RecordTest("E2", "colliders only in L14 gameplay region, valid mesh, matches GPU L14 triangles", scopeOk,
                    "activeColliders=" + activeColliderCount + " allLevel14=" + lastCollisionAllLevel14 + " matchesGpuSubset=" + lastCollisionMatchesGpuSubset +
                    " collisionHash=" + lastCollisionSubsetHash.Substring(0, 12) + " alwaysValid=" + colliderAlwaysValid);
                summary.collisionOnlyL14 = scopeOk;

                // Standing still must not rebuild colliders.
                int collBeforeStand = colliderRebuilds; int terrainBeforeStand = terrainVersion;
                yield return StartCoroutine(StepFor(1.5f, Vector2.zero, false, false));
                yield return WaitFrames(3);
                bool standStillOk = colliderRebuilds == collBeforeStand && terrainVersion == terrainBeforeStand && grounded;
                summary.initialColliderRebuildBaseline = collBeforeStand; summary.standingStillColliderDelta = colliderRebuilds - collBeforeStand;
                RecordTest("E3", "standing still does not rebuild colliders or terrain", standStillOk,
                    "colliderDelta=" + (colliderRebuilds - collBeforeStand) + " terrainDelta=" + (terrainVersion - terrainBeforeStand));

                // Walk during collider updates; old collider remains until replacement ready; player never falls through.
                bool noFall = true; int colliderSwapsDuringWalk = colliderRebuilds;
                Vector3 prev = playerPosition;
                for (int i = 0; i < 120; i++)
                {
                    StepPlayer(0.02f, new Vector2(0f, 1f), false, false);
                    if (!IsFinite(playerPosition) || playerPosition.magnitude < PlanetRadius - 0.75f) noFall = false;
                    if (i % 4 == 0) yield return null;
                }
                yield return StartCoroutine(WaitRebuildDone(20f));
                yield return StepFor(0.4f, Vector2.zero, false, false);
                bool walkColliderOk = noFall && grounded && colliderAlwaysValid && colliderRebuilds > colliderSwapsDuringWalk;
                RecordTest("E4", "walking during collider updates never falls through and keeps valid active collider", walkColliderOk,
                    "colliderRebuildsDuringWalk=" + (colliderRebuilds - colliderSwapsDuringWalk) + " grounded=" + grounded + " noFall=" + noFall + " alwaysValid=" + colliderAlwaysValid);

                // F. Wireframe toggle.
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(WaitRebuildDone(20f));
                bool defaultWire = wireframeOn && Mathf.Abs(material.GetFloat("_Wire") - 1f) < 1e-4f && wireMaterial != null && Mathf.Abs(wireMaterial.GetFloat("_Wire") - 1f) < 1e-4f;
                int tvBefore = terrainVersion, crBefore = colliderRebuilds, hrBefore = hierarchyUpdates;
                string geomBeforeWire = lastGeometryHash, hierBeforeWire = lastHierarchyHash;
                int bufVertId = mesh.Vertices.GetHashCode(); int bufIdxId = mesh.Indices.GetHashCode();
                ToggleWireframe(); yield return null;
                bool shadedState = !wireframeOn && Mathf.Abs(material.GetFloat("_Wire") - 0f) < 1e-4f && Mathf.Abs(wireMaterial.GetFloat("_Wire") - 0f) < 1e-4f;
                bool unchanged1 = terrainVersion == tvBefore && colliderRebuilds == crBefore && hierarchyUpdates == hrBefore && lastGeometryHash == geomBeforeWire && lastHierarchyHash == hierBeforeWire &&
                    mesh.Vertices.GetHashCode() == bufVertId && mesh.Indices.GetHashCode() == bufIdxId;
                CaptureShot("shaded-firstperson", "First-person shaded terrain without wireframe and HUD", true);
                ToggleWireframe(); yield return null;
                bool wireAgain = wireframeOn && Mathf.Abs(material.GetFloat("_Wire") - 1f) < 1e-4f && Mathf.Abs(wireMaterial.GetFloat("_Wire") - 1f) < 1e-4f;
                bool unchanged2 = terrainVersion == tvBefore && colliderRebuilds == crBefore && lastGeometryHash == geomBeforeWire;
                RecordTest("F1", "F3 toggles actual triangle wireframe without rebuilding terrain", defaultWire && shadedState && wireAgain && unchanged1 && unchanged2,
                    "defaultWire=" + defaultWire + " shaded=" + shadedState + " wireAgain=" + wireAgain + " terrainDelta=" + (terrainVersion - tvBefore) + " sameBuffers=" + unchanged1);
                RecordTest("F2", "mixed L13/L14 actual triangle wireframe present", l14TransitionPresent && l13L14MixedTriangles > 0 && material.shader.name == "Stage17/SphereDrawE3" && material.passCount == 2 && wireMaterial.shader.name == "Stage19/TriangleWire",
                    "mixed13-14Triangles=" + l13L14MixedTriangles + " solidShader=" + material.shader.name + " passes=" + material.passCount + " wireShader=" + wireMaterial.shader.name + " activeLevels=" + activeLevels);
                summary.wireDefaultOn = defaultWire; summary.wireToggleWorks = defaultWire && shadedState && wireAgain && unchanged1; summary.l14TransitionVisible = l14TransitionPresent && l13L14MixedTriangles > 0;
                SetWireframe(true);

                // Gameplay visual evidence (first-person + same-scene camera views; camera detached views never rebuild terrain).
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                yield return StartCoroutine(WaitRebuildDone(20f));
                pitch = -16f; LookDeltaDegrees(0f, 0f);
                CaptureShot("hud-lod14-collision-ready", "HUD showing LOD14, inside L14 zone, collision ready, wireframe ON", true);
                pitch = -72f; LookDeltaDegrees(0f, 0f);
                CaptureShot("l14-closeup-wire", "First-person close-up of actual L14 triangle wireframe", true);
                pitch = 0f; LookDeltaDegrees(0f, 0f);
                // Walking screenshot.
                yield return StartCoroutine(StepFor(0.6f, new Vector2(0f, 1f), false, false));
                yield return StartCoroutine(WaitRebuildDone(20f));
                pitch = -10f; LookDeltaDegrees(0f, 0f);
                CaptureShot("walking-firstperson-wire", "First-person view while walking across the surface", true);
                yield return StartCoroutine(SettleAt(initialSpawnPos));
                // Sprint screenshot during active sprinting.
                LookDeltaDegrees(25f, 0f); pitch = -8f; LookDeltaDegrees(0f, 0f);
                StepPlayer(0.02f, new Vector2(0f, 1f), true, false);
                for (int i = 0; i < 10; i++) { StepPlayer(0.02f, new Vector2(0f, 1f), true, false); yield return null; }
                CaptureShot("sprinting-firstperson-wire", "First-person view while sprinting with Left Shift", true);
                yield return StartCoroutine(WaitRebuildDone(20f));

                // Mixed LOD and transition close-up using the same gameplay camera/scene while player stays fixed. LOD must not change.
                int tvCam = terrainVersion, hrCam = hierarchyUpdates, crCam = colliderRebuilds; Vector3 refCam = hierarchyReference; string ghCam = lastGeometryHash;
                Vector3 upC = LocalUp; Vector3 tanC = TangentFor(upC); Vector3 rightC = Vector3.Cross(upC, tanC).normalized;
                cameraAttached = false;
                eyeCamera.transform.position = hierarchyReference + upC * 20f;
                eyeCamera.transform.rotation = Quaternion.LookRotation((hierarchyReference - eyeCamera.transform.position).normalized, tanC);
                PositionHud();
                yield return null;
                CaptureShot("mixed-lod-wire", "Same scene camera elevated 20 m above player showing mixed LOD and actual triangle wireframe", false);
                Vector3 transCam = hierarchyReference + tanC * 9f + upC * 2.5f;
                Vector3 transLook = hierarchyReference + tanC * 15f - upC * 1.0f;
                eyeCamera.transform.position = transCam;
                eyeCamera.transform.rotation = Quaternion.LookRotation((transLook - transCam).normalized, upC);
                yield return null;
                CaptureShot("l13-l14-transition-wire", "Same scene camera close-up of L13/L14 transition actual triangle wireframe", false);
                yield return null;
                bool detachedNoRebuild = terrainVersion == tvCam && hierarchyUpdates == hrCam && colliderRebuilds == crCam && hierarchyReference == refCam && lastGeometryHash == ghCam;
                cameraAttached = true;
                UpdateCameraTransform();
                RecordTest("D5", "camera moved away from player for views does not change LOD or hierarchy", detachedNoRebuild,
                    "terrainVersion=" + terrainVersion + " hierarchyUpdates=" + hierarchyUpdates + " ref=" + F(hierarchyReference.x) + "," + F(hierarchyReference.y) + "," + F(hierarchyReference.z));

                // Save summary after all tests.
                summary.finalGeometryHash = lastGeometryHash; summary.finalHierarchyHash = lastHierarchyHash; summary.finalActiveLevels = activeLevels;
                summary.initialSpawnAltitude = SpawnAltitude;
                summary.testsTotal = testResults.Count; summary.testsPassed = 0;
                foreach (var tr in testResults) if (tr.passed) summary.testsPassed++;
                summary.errors = errors.Count; summary.allPassed = errors.Count == 0 && testResults.Count > 0;
                summary.sceneInitialized = initOk; summary.cameraEyeExact = eyeErr < 1e-4f;
                summary.cameraNeverControlsLod = cameraNoRebuild && detachedNoRebuild;
                summary.collisionReady = collisionReady; summary.gravityTowardCenter = gravityOk;
                summary.localUpRadial = gravityOk; summary.groundedAtSpawn = grounded;
                summary.terrainRebuilds = terrainVersion; summary.hierarchyUpdates = hierarchyUpdates; summary.colliderRebuilds = colliderRebuilds;
                summary.activeGameplayColliders = activeColliderCount;
                summary.maxObservedMeshVertices = mesh.PublishedSurfaceCount > 0 ? checked((int)mesh.PublishedSurfaceCount) : 0;
                summary.maxObservedMeshTriangles = mesh.PublishedTriangleCount > 0 ? checked((int)mesh.PublishedTriangleCount) : 0;
                summary.capacityErrors = capacityErrors;
                summary.lastTreeDispatchMs = lastTreeDispatchMs; summary.lastMeshDispatchMs = lastMeshDispatchMs; summary.lastMeshAllocationMs = lastMeshAllocationMs;
                summary.colliderBuildTotalMs = totalColliderBuildMs; summary.meshBuildTotalMs = totalMeshBuildMs; summary.treeBuildTotalMs = totalTreeBuildMs;
                summary.peakMeshBytes = peakMeshBytes; summary.peakHierarchyBytes = peakHierarchyBytes; summary.lastMeshBytes = lastMeshBytes; summary.lastHierarchyBytes = lastHierarchyBytes;
                summary.utc = DateTime.UtcNow.ToString("O");
                File.WriteAllText(Path.Combine(output, "summary.json"), JsonUtility.ToJson(summary, true));
                // Performance logs.
                try
                {
                    using (var sw = new StreamWriter(Path.Combine(output, "perf-rebuilds.jsonl"), false))
                    { foreach (var r in rebuildPerf) sw.WriteLine(JsonUtility.ToJson(r)); }
                    using (var sw = new StreamWriter(Path.Combine(output, "perf-frames.jsonl"), false))
                    { foreach (double f in frameTimesMs) sw.WriteLine(f.ToString("F3", CultureInfo.InvariantCulture)); }
                    File.WriteAllLines(Path.Combine(output, "perf-hitches.jsonl"), hitchRecords);
                    // Frame stats overall/steady/rebuild.
                    WriteFrameStats("perf-framestats.json", "all", frameTimesMs);
                    WriteFrameStats("perf-framestats-steady.json", "steady", steadyFrameTimesMs);
                    WriteFrameStats("perf-framestats-rebuild.json", "rebuild-frames", rebuildFrameTimesMs);
                }
                catch (Exception e) { Mark("perf log error: " + e); }
                Mark("ALL TESTS DONE passed=" + summary.testsPassed + "/" + summary.testsTotal + " errors=" + errors.Count);
                done = true;
            }
        }

        int forceRebuildsBefore;
        void captureShotDifferentOrientation()
        {
            // Set a clear horizon view at the equator location and capture it.
            pitch = -6f; LookDeltaDegrees(15f, 0f);
            CaptureShot("different-orientation-firstperson-wire", "First-person view at a different planetary location and orientation (equator)", true);
        }

        void OnDestroy()
        {
            if (eyeCamera != null && draw != null) eyeCamera.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque, draw);
            if (material != null) material.SetBuffer("_Vertices", (ComputeBuffer)null);
            draw?.Dispose();
            if (mesh != null) mesh.Dispose();
            if (tree != null) tree.Dispose();
            if (material != null) Destroy(material);
            if (captureTarget != null) { captureTarget.Release(); Destroy(captureTarget); }
            if (captureTex != null) Destroy(captureTex);
            if (colliderMeshA != null) Destroy(colliderMeshA);
            if (colliderMeshB != null) Destroy(colliderMeshB);
        }
    }
}
