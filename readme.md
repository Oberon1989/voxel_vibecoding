# Voxel Planet Engine

GPU-native volumetric voxel engine for Unity 6.

## Overview
This Unity project contains a custom GPU-driven voxel planet engine. Density evaluation, octree processing, topology generation, vertex generation and index generation are intended to remain GPU-native.

## Architecture
- Single authoritative volumetric density/material field.
- 2:1 balanced voxel octree.
- Adaptive Dual Contouring surface generation.
- Pure QEF target baseline.
- No Marching Cubes and no CPU mesh fallback.

## Stage Locations
- Stage 16: `Assets/VoxelPlanetStage16/`
- Stage 17 (including Phases E, E.1, E.2 and E.3): `Assets/VoxelPlanetStage17/`
- Production source: preserved under existing Production paths.

## Branches
- `main`: stable project baseline.
- `develop`: integration branch for validated development work.
- `feature/stage17-local-mixed-lod`: active experimental development for genuine locally adaptive mixed-LOD geometry.

## Tests
Run Unity batchmode scripts from the corresponding Stage folders, for example:
`Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1`

Use background batchmode. Do not open the foreground Unity Editor for automated tests.