#!/usr/bin/env bash
set -u
cd /c/unitydev/voxel
RUNNER='Assets/VoxelPlanetStage17/PhaseE3/Tools~/RunStage17PhaseE3.ps1'
LOG='Logs/TerrainDelivery/MultiRegion/ComponentDCProtoNext/Stage18/Stage17RegressionCommands.log'
mkdir -p "$(dirname "$LOG")"
: > "$LOG"
common() {
  unset STAGE17_PHASE_E3_FIELD_MODE STAGE17_PHASE_E3_NOISE_COUNT STAGE17_PHASE_E3_NOISE_AMP0 STAGE17_PHASE_E3_NOISE_AMP1 STAGE17_PHASE_E3_NOISE_AMP2 STAGE17_PHASE_E3_NOISE_K0 STAGE17_PHASE_E3_NOISE_K1 STAGE17_PHASE_E3_NOISE_K2 STAGE17_PHASE_E3_NOISE_PHASE0 STAGE17_PHASE_E3_NOISE_PHASE1 STAGE17_PHASE_E3_NOISE_PHASE2 STAGE17_PHASE_E3_REFINE STAGE17_PHASE_E3_CUBE_CPU_VALIDATE STAGE17_PHASE_E3_DENSITY_LEVEL STAGE17_PHASE_E3_DENSITY_ONLY
  export STAGE17_PHASE_E3_APPROACH=E STAGE17_PHASE_E3_SPATIAL_POLICY=cubic STAGE17_PHASE_E3_CUBE_CELLS=32 STAGE17_PHASE_E3_CUBE_HYSTERESIS=1 STAGE17_PHASE_E3_QEFDIAG=0 STAGE17_PHASE_E3_QEFDIV=2 STAGE17_PHASE_E3_CONTINUE=1
}
run() {
  local name=$1; shift
  echo "=== $name $(date -u +%FT%TZ)" | tee -a "$LOG"
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$RUNNER" -Run "$name" "$@" >> "$LOG" 2>&1
  echo "=== $name exit=$? $(date -u +%FT%TZ)" | tee -a "$LOG"
}
common
export STAGE17_PHASE_E3_CUBE_CPU_VALIDATE=1
run s18-reg-historical -Mode historical -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue

common
source /c/Users/NB-sreznikovskiy/AppData/Local/Temp/route03_env.sh
export STAGE17_PHASE_E3_APPROACH=E STAGE17_PHASE_E3_SPATIAL_POLICY=cubic
export STAGE17_PHASE_E3_REFINE=0
run s18-reg-route03-off -Mode route -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue
export STAGE17_PHASE_E3_REFINE=1
run s18-reg-route03-on -Mode route -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue

common
source /c/Users/NB-sreznikovskiy/AppData/Local/Temp/route05_env.sh
export STAGE17_PHASE_E3_APPROACH=E STAGE17_PHASE_E3_SPATIAL_POLICY=cubic
export STAGE17_PHASE_E3_REFINE=0
run s18-reg-route05-off -Mode route -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue
export STAGE17_PHASE_E3_REFINE=1
run s18-reg-route05-on -Mode route -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue

common
run s18-reg-uniform -Mode uniform -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue

common
run s18-reg-movement -Mode cube -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue

common
run s18-reg-density -Mode density -Surface pure -Approach E -QefDiv 2 -NoQefDiagnostics -Continue
echo ALL_DONE | tee -a "$LOG"
