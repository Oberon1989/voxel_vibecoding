# V3 GPU prototype architecture: canonical sheets, components and plateaus

Status: isolated prototype specification. No production integration.

## Invariants

I1. Determinism: every record has a canonical integer identity derived from lattice or face coordinates. No hash-table order, atomics order or floating-point sort decides ownership.

I2. GPU-native topology: all classification, ownership, connectivity, QEF grouping, polygons and validation run in compute kernels. CPU only schedules dispatches.

I3. Shared-face canonicality: one face record exists for a cell pair. Adjacent cells read the same crossing list, arcs and sheet labels. A shared face cannot choose different owners on its two sides.

I4. No silent merge: records with different sheet identities never join in one component or QEF. If identity is ambiguous, the face/cell becomes unresolved and the input is rejected or requested for refinement; no partial mesh is emitted.

I5. No duplicate geometry: one owner emits each polygon or plateau patch. Validation rejects duplicate polygons, duplicate triangles, repeated identifiers and coincident arcs in the same sheet.

I6. Manifold per sheet: every emitted sheet has zero boundary edges, zero non-manifold edges, zero same-direction shared edges, consistent vertex links and valid orientation.

## A. Canonical identity and ownership

### Lattice samples
`S(x,y,z)` is the integer lattice point in `[0,8]^3`. Sign is derived from `Feff` only.

### Geometric edge crossings
An edge is `E(axis, s, len)` with its existing canonical slot. Its geometric crossing point `P_E` is unique for that edge. If one edge crosses more than one sheet at the same point, it receives one crossing record per sheet only when the incident faces give the same unambiguous sheet key. Otherwise it is a singular ambiguity and is rejected.

### Face records and face arcs
A face is the canonical unordered cell pair `F = (minCell,maxCell)`. It owns:
- the ordered crossing-edge list `cross[0..k-1]`;
- arcs `A(F,r)` with endpoints `cross[pa], cross[pb]`;
- a sheet key for each arc.

Arc identity is `(F, r)`. Local sheet key is the canonical rank of the arc branch on that face, assigned from the smallest endpoint crossing. A crossing edge used by two or more faces must receive the same propagated sheet key on both sides of a cell. If propagation conflicts, the cell is unresolved.

### Sheet identity
A sheet key is not a quantized normal. It is a canonical branch identity produced by face and cell topology:
1. On a regular face, trace each zero curve from its boundary crossing through the face sample graph. One traced branch gets one key.
2. On a face with a singular crossing point, locate the point where `Feff = 0` and the in-face gradient vanishes. Build the four incident arms. Pair arms only when their directions from the singular point are opposite within a strict tolerance and the traced zero set is continuous through the point. Each pair is one smooth branch and gets one key.
3. If the singular point cannot be bracketed, if there are not four arms, if the Hessian is not saddle-like, or if two opposite-arm choices are ambiguous, the face is unresolved. Normal angle is diagnostic evidence only; it is never the sole decision.
4. A cell copies sheet keys from its incident face arcs. Adjacent face arcs that meet at one cell crossing occurrence must carry the same key.

### Cell components and QEF vertices
Within a cell, graph vertices are crossing occurrences `(cell, edge, sheetKey)`. Graph edges are only face arcs with the same sheetKey. A component is a connected component of this sheet-filtered graph. Its canonical rank follows the smallest crossing-edge slot in the component.

QEF vertex identity is `V(cell, componentRank)`. Its constraints are the crossing normals of only that component's sheetKey. Constraints from another sheet key cannot enter the same QEF. A component with conflicting keys or an unresolved crossing is rejected.

### Polygons
A polygon is owned by one crossing edge and one sheet key: `P(edge, sheetKey)`. Its boundary cycle contains:
- cell QEF vertices whose component has that sheetKey;
- face arc vertices whose arc has that sheetKey.

If a crossing edge is shared by several sheets, each sheet emits its own polygon with separate vertex identities. No polygon mixes sheet keys.

### Plateau faces and regions
A plateau record is a canonical exact-zero region on a lattice face:
`Z(face, patch)` where `face` is the canonical cell-pair face and `patch` is the maximal certified zero sub-rectangle/sub-face on it. Zero certification uses interval bounds and exact sample signs, not an analytic special case.

Ownership rule: the owner is the lexicographically smallest canonical cell identity adjacent to that face. Only the owner emits the plateau cap and its boundary links. The other cell reads the same plateau record and emits no cap for that face.

## B. Propagation across shared faces and LOD levels

- Edge slots include length 1, 2 and 4. The existing ownership rule remains: an L0 cell touching a length-2 edge disables the parent length-2 edge and activates its unit children. A face side subdivides to the same active child edges.
- Face records are keyed by cell pair, so both sides read identical crossings, arcs and sheet keys.
- Parent and child edge crossings are not independent identities: when a parent yields, only child edges are active and appear in face lists and polygons.
- Plateau records use canonical face coordinates plus canonical cell ID owner. LOD transition faces cannot create a second plateau patch for the same geometric region.
- All ordering is by integer slot: cell ID, edge slot, face ID, arc index, component rank. Repeated runs must produce identical counters and all five hashes.

## C. Crossing sheets on one shared face

For a four-crossing face, the classifier separates:
- regular saddle/hyperbola topology, traced from sampled sign graph;
- singular transverse intersection, where the zero set has four arms at one point.

For a singular intersection, the face records two smooth branches, each connecting a pair of opposite arms. The two branches have different sheet keys. A polygon for sheet A uses only sheet A's arc; sheet B uses only sheet B's arc. If the branch pairing cannot be proven, the face is unresolved and rejected. Normal clustering alone is not accepted as proof.

## D. Multiple sheets in one cell

The cell adjacency graph is partitioned by sheet key. Crossing occurrences carry `(edge,sheetKey)`; face arcs connect only equal keys. Therefore:
- two sheets entering the same cell form two components;
- QEF A sees only sheet A constraints;
- QEF B sees only sheet B constraints;
- separate QEF vertices and separate polygons result.

If keys conflict at one crossing or a face is unresolved, the cell component stage does not run and the input is rejected.

## E. Singular intersections

A singular intersection is an explicit record, not an ordinary smooth component:
- on a face: a point with four zero arms and two smooth branch pairs;
- in a cell: the intersection curve is where two sheet components meet geometrically.

Each sheet keeps its own keys and vertex identities. Separate sheet polygons may share the same geometric position along the intersection curve, but they do not share topological edges or vertices with the other sheet. This keeps each sheet manifold. If the model cannot establish two smooth branches or a unique pairing, the input is rejected/requested for refinement.

## F. Plateau ownership and cap connection

- Zero-region certification uses exact lattice zero signs and interval bounds. A face with mixed zero and positive samples is not silently declared a full plateau face; unresolved boundary parts reject or request refinement.
- A certified plateau face has exactly one owner: the smallest adjacent canonical cell ID.
- The owner emits one cap layer from canonical plateau face vertices. The non-owner side emits no cap.
- Plateau boundary edges connect to ordinary sheet arcs at the same canonical face boundary vertices. Ordinary cells may reference those boundary vertices but cannot emit another cap.
- Duplicate cap checks verify that no plateau face produces more than one polygon set and no ordinary polygon covers a plateau interior.

## G. GPU execution and rejection

- Kernels remain deterministic GPU dispatches with dense canonical buffers.
- New buffers must be fixed-capacity, canonically indexed and reset each pass.
- Any unresolved face, conflicting sheet key, ambiguous singular point or unowned plateau sets the existing unresolved/rejected counters. No topology is emitted; buffers still contain zero polygons/triangles.
- Geometric and topological gates stay at the current thresholds. A test that cannot pass is reported as rejected or failed, never accepted partially.

## Mandatory regression expectations

| Case | Expected ownership / topology |
|---|---|
| QuadraticK6 | Cell 168 separates plane and ellipse QEF constraints when sheets are distinguishable. Face F84647 pairs plane arms together and ellipse arms together. Expected closed sheets pass all current gates; if a boundary pair is ambiguous, reject instead of merging. |
| PlaneDisk | Exact-zero z=4 plateau has one canonical owner per plateau face, one cap, no duplicate component positions; all gates pass or case is explicitly rejected for unresolved partial plateau boundary. |
| PlaneCoarse / PlaneMixedLOD | Same plateau ownership across L2/L1/L0; no double crossing from a zero endpoint; no partial output. |
| MultiLevelMixed sphere | Existing 64 L0 + 48 L1 + 1 L2 configuration remains accepted with Euler 2, 1 component, all gates and identical hashes. |
| Synthetic two crossing sheets in one face | Two distinct sheet keys, two arcs, no mixed polygons; closed or explicitly rejected if pairing ambiguous. |
| Two sheets in one cell, no crossing in that cell | Two cell components, separate QEFs, no merged constraints. |
| Exact-zero face shared by two cells | One plateau owner, one cap, zero duplicate polygons. |
| Exact-zero face with curved surface | Plateau cap joins curved sheet at canonical boundary; no crack or duplicate cap; otherwise explicit rejection. |
| Plateau across coarse/fine transition | One owner across levels, child edges replace parent edges; no duplicate plateau patch. |
