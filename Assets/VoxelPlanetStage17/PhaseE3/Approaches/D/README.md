# Approach D — local one-step extraction-cell expansion

Status: REJECTED as a complete solution (useful diagnostic evidence preserved).

Hypothesis: splitting only surface extraction leaves that have a finer octree neighbour, by one level and only locally, removes the collapsed three-vertex transition rings without global refinement.

Implementation: `Resources/ApproachD/Stage17SphereMeshE3D.compute`, selected by `-Approach D` in the Phase E.3 harness. It keeps Pure QEF, the authoritative octree, GPU topology and the existing validator. `MarkExpansion` splits a surface leaf only when `FinerNeighborBox` finds a finer published leaf; `LookupCell` probes all extraction levels. A cell's children are deduplicated into the same keyed hash table. No smoothing or geometry post-processing is used.

Results (CPU validation of GPU output; evidence under `Logs/.../PhaseE3_Evidence`):

- Historical: 10/11 pass (`e3-D-hist-03`). Step 9 fails with 16 inward triangles (V=50280, T=100556, L8/L9/L10 output, 1664 transition triangles). Boundary, non-manifold, winding, degenerate and duplicate counters are zero; one component, Euler 2.
- 59-sample route: 44/59 pass (`e3-D-route-01`). All 15 rejected samples have only inward orientation failures (2–16 triangles); all other topology counters are clean.
- Genuine local adaptivity is present: e.g. historical step 10 passes with V=59656, T=119308 (L8/L9/L10 output, 1800 transition triangles), not the globally refined L10 mesh V=294296/T=588588. `samples.jsonl` now records vertex/triangle LOD histograms and sorted triangle LOD signature counts. Sample 9 of the historical run reproduces the preserved `e3-B-hist-07` raw mesh bit-for-bit.

Root cause isolated by the GPU readback:

- Every failing triangle has one coarse vertex and two fine vertices at the next level: L9/L10/L10 in historical step 9 and L7/L8/L8 in route sample 5.
- The coarse vertex lies outside the fine chord, not between its endpoints (projection parameter about +1.65 or -0.65), and the triangle's geometric normal points almost exactly inward (radial dot about -0.9998).
- The two fine vertices are children of a leaf split by Approach D; the coarse vertex belongs to an adjacent unsplit coarse leaf occupying two quadrants around the fine primal edge. That coarse leaf is repeated in the cyclic ring and maps to one canonical dual vertex, collapsing the four-quadrant ring to a three-vertex triangle that folds inward.
- This is the same failure pattern one level finer than the original Phase E.3 collapsed triangles. Local splitting moves the mixed interface to the boundary of the split leaf; it does not close it.

Hypotheses H1–H6 from this evidence: repeated coarse references are legitimate for a coarse leaf spanning two quadrants, but mapping both to one QEF vertex is insufficient for a valid transition polygon; the ring's cyclic order and ownership are consistent (no winding/boundary/non-manifold defects), so the remaining failure is geometric folding from the single coarse QEF vertex, not lookup ordering. A valid local solution needs explicit transition-cell closure (multiple coherent representatives / subcell dual vertices for the coarse side connected to the coarse dual vertex), not global refinement, smoothing or triangle removal.

Next justified investigation: implement a coherent local transition complex for a coarse leaf with finer neighbours — subdivide its fine-adjacent face region into octant/subcell dual representatives, and close the boundary loop to the coarse dual vertex with transition faces owned as part of the same GPU topology system. Validate that every transition edge has exactly two incident polygons and an outward QEF normal before running the historical and route suites.
