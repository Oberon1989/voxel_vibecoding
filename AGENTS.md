# AGENTS.md

## Architecture

1. This project is a custom GPU-native volumetric voxel engine.
2. A single authoritative volumetric density/material field is the source of truth.
3. The architecture must eventually support caves, tunnels, overhangs, craters and editable terrain.
4. Production must not be modified without explicit authorization.
5. The surface-generation architecture is Adaptive Dual Contouring.
6. The volumetric hierarchy uses a 2:1 balanced voxel Octree.
7. Pure QEF is the target baseline; Laplacian smoothing must not be mandatory.
8. Marching Cubes is prohibited.
9. CPU-generated mesh geometry is prohibited as a production fallback.
10. Density evaluation, topology generation, vertex generation and index generation must remain GPU-native.
11. Surface LOD must be genuinely local, with correct transitions between different LOD levels.
12. A globally uniform surface mesh does not qualify as locally adaptive mixed-LOD geometry.
13. Deterministic output is required for identical inputs and configurations.
14. Full regression testing and independent topology validation are mandatory.
15. Automated Unity testing must use background batchmode. Do not open the foreground Unity Editor for automated tests.

## Workflow

16. Do not create full project backups, SHA256 manifests or separate checkpoints for every small experiment.
17. Use Git commits to preserve meaningful working states.
18. Never force-push or rewrite shared history without explicit authorization.
19. Keep experimental work isolated from Production.
20. Preserve important historical implementations, especially Stage 16 and Stage 17.