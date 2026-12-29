# Approach B — transition geometry subdivision

Status: REJECTED (GPU prototype integration failure, not accepted).

Implementation branch: `Stage17SphereMeshE2B.compute` plus the PhaseE2 generator/harness `-Approach B` branch. It keeps the authoritative octree and creates temporary transition extraction cells (octant children) for leaves with finer neighbours, then runs the same GPU DC topology on those cells.

The prototype ran under isolated Unity batchmode but produced invalid counts at uniform L5 step 0 (272 vertices, 1,113,824 triangles with zero indices instead of 540 triangles). It was stopped, preserved, and rejected. It is not a valid candidate.
