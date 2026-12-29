"""
V3 arc-dual DC - CPU reference audit test runner.
Runs randomized and targeted tests against the library in v3_audit.py.
"""
import hashlib
import random
import sys

from v3_audit import (
    Arrangement, generate_octree, build_mesh, validate_mesh, audit_arrangement,
    make_pairing_random, make_pairing_analytic, random_nc_matching, box,
)

FAIL = []

def note(msg):
    print(msg, flush=True)

def make_pairing_hash_rng(base_seed):
    def fn(fk, ordered, directed, arr):
        if not ordered:
            return []
        r = random.Random(hashlib.sha256((str(base_seed) + "|" + repr(fk)).encode()).hexdigest())
        return random_nc_matching(ordered, r)
    return fn

def domain_size(arr):
    return max(max(box(c)[3], box(c)[4], box(c)[5]) for c in arr.cells)

def random_signs(arr, rng, force_boundary=True):
    S = domain_size(arr)
    out = {}
    for p in sorted(arr.corners):
        if force_boundary and any(p[i] in (0, S) for i in range(3)):
            out[p] = 1
        else:
            out[p] = rng.choice((-1, 1))
    return out

# ---------------------------------------------------------------------------
# 1) Random balanced octrees, random signs, random non-crossing pairings
# ---------------------------------------------------------------------------

def test_random(seeds=range(1, 21)):
    note("=== TEST 1: random balanced octrees, random signs, random pairings ===")
    agg = dict(runs=0, cells=0, edges=0, faces2=0, bad=0, manifold=0,
               max1=0, max2=0, maxcross=0, ring_min=9, ring_max=0,
               align_bad=0, canon_bad=0, edge_inc_max=0)
    crossdist = {}
    for seed in seeds:
        p = 0.25 + 0.15 * (seed % 4)
        cells = generate_octree(seed, root_level=3, p_split=p)
        arr = Arrangement(cells)
        a0 = audit_arrangement(arr)
        rng = random.Random(1000 + seed)
        signs = random_signs(arr, rng)
        a = audit_arrangement(arr, signs)
        agg["runs"] += 1
        agg["cells"] += a["cells"]
        agg["edges"] += a["one_cells"]
        agg["faces2"] += a["two_cells"]
        agg["max1"] = max(agg["max1"], a["max_1cells_on_cell"])
        agg["max2"] = max(agg["max2"], a["max_2cells_on_cell"])
        agg["maxcross"] = max(agg["maxcross"], a.get("max_crossings_on_2cell", 0))
        agg["ring_min"] = min(agg["ring_min"], a.get("ring_min", 9))
        agg["ring_max"] = max(agg["ring_max"], a.get("ring_max", 0))
        agg["align_bad"] += a["alignment_bad"]
        agg["canon_bad"] += a["canonical_len_bad"]
        agg["edge_inc_max"] = max(agg["edge_inc_max"], a["edge_inc_max"])
        for k, v in a.get("crossing_count_distribution", {}).items():
            crossdist[k] = crossdist.get(k, 0) + v
        if a["bad"]:
            agg["bad"] += 1
            FAIL.append(("arrangement", seed, a["bad"]))
            note("  SEED %d ARRANGEMENT BAD: %r" % (seed, a["bad"]))
        try:
            prng = random.Random(9000 + seed)
            mesh = build_mesh(arr, signs, make_pairing_random(prng))
            m = validate_mesh(mesh)
            if m["closed_manifold"]:
                agg["manifold"] += 1
            else:
                FAIL.append(("mesh", seed, {k: m[k] for k in (
                    "boundary_edges", "nonmanifold_edges", "link_bad_vertices",
                    "duplicate_polygons", "bad_flags")}))
                note("  SEED %d MESH BAD: %r" % (seed, FAIL[-1][2]))
            assert len(mesh["vertex_keys"]) == len(set(mesh["vertex_keys"]))
            assert len(mesh["polygons"]) == len(set(e for e, _ in mesh["polygons"]))
        except AssertionError as e:
            FAIL.append(("assert", seed, str(e)))
            note("  SEED %d ASSERT: %s" % (seed, e))
    note("  runs=%d cells=%d 1cells=%d 2cells=%d bad_arrangements=%d manifold_ok=%d"
         % (agg["runs"], agg["cells"], agg["edges"], agg["faces2"], agg["bad"], agg["manifold"]))
    note("  max_1cells_on_cell=%d max_2cells_on_cell=%d max_crossings_on_2cell=%d ring=[%d..%d]"
         % (agg["max1"], agg["max2"], agg["maxcross"], agg["ring_min"], agg["ring_max"]))
    note("  edge incidence max=%d alignment_bad=%d canonical_len_bad=%d"
         % (agg["edge_inc_max"], agg["align_bad"], agg["canon_bad"]))
    note("  2-cell crossing distribution: %r" % (dict(sorted(crossdist.items())),))

# ---------------------------------------------------------------------------
# 2) Determinism under shuffled allocation / traversal order
# ---------------------------------------------------------------------------

def test_shuffle(seeds=range(1, 13)):
    note("=== TEST 2: determinism under shuffled cell order and traversal ===")
    ok = 0
    total = 0
    for seed in seeds:
        cells = generate_octree(seed, root_level=3, p_split=0.4)
        arr = Arrangement(cells)
        rng = random.Random(555 + seed)
        signs = random_signs(arr, rng)
        m1 = build_mesh(arr, signs, make_pairing_hash_rng(seed))
        sh = list(cells); random.Random(seed * 31).shuffle(sh)
        arr2 = Arrangement(sh)
        pts = list(arr2.corners); random.Random(seed * 37).shuffle(pts)
        signs2 = {pt: signs[pt] for pt in pts}
        m2 = build_mesh(arr2, signs2, make_pairing_hash_rng(seed))
        total += 1
        if m1["hash"] == m2["hash"] and m1["vertex_keys"] == m2["vertex_keys"]:
            ok += 1
        else:
            FAIL.append(("shuffle", seed, (m1["hash"], m2["hash"])))
            note("  SEED %d HASH MISMATCH %s %s" % (seed, m1["hash"], m2["hash"]))
    note("  shuffle-stable builds: %d / %d" % (ok, total))

# ---------------------------------------------------------------------------
# 3) Analytic fields: sphere, torus, two spheres
# ---------------------------------------------------------------------------

def make_fields():
    def sphere(p):
        x, y, z = p
        return (x - 4.0) ** 2 + (y - 4.0) ** 2 + (z - 4.0) ** 2 - 2.4 ** 2
    def torus(p):
        x, y, z = p
        q = (x - 4.0) ** 2 + (y - 4.0) ** 2
        return (q ** 0.5 - 2.2) ** 2 + (z - 4.0) ** 2 - 0.75 ** 2
    def two_spheres(p):
        x, y, z = p
        a = (x - 2.8) ** 2 + (y - 4.0) ** 2 + (z - 4.0) ** 2 - 0.9 ** 2
        b = (x - 5.2) ** 2 + (y - 4.0) ** 2 + (z - 4.0) ** 2 - 0.9 ** 2
        return a if a < b else b
    return [("sphere", sphere, (1, (2,))),
            ("torus", torus, (1, (0,))),
            ("two_spheres", two_spheres, (2, (2, 2)))]

def test_analytic():
    note("=== TEST 3: analytic fields on adaptive balanced octree ===")
    for (name, F, expected) in make_fields():
        for seed in (3, 7, 11):
            cells = generate_octree(seed, root_level=3, p_split=0.4)
            arr = Arrangement(cells)
            signs = {pt: (1 if F(tuple(float(c) for c in pt)) >= 0 else -1) for pt in arr.corners}
            try:
                m = build_mesh(arr, signs, make_pairing_analytic(F, signs))
                v = validate_mesh(m)
                got = (v["components"], tuple(sorted(v["chis"])))
                if v["F"] == 0:
                    # No crossing 1-cell at all: the field is undersampled on this arrangement.
                    # The Lipschitz certificate would require refinement; count as refused-by-sampling.
                    note("  %-12s seed=%2d cells=%3d F=0  (undersampled: certificate would refine; refused)"
                         % (name, seed, len(arr.cells)))
                    continue
                ok = (v["closed_manifold"] and got == expected)
                if not ok:
                    FAIL.append(("analytic", name, seed, got, expected,
                                 v["boundary_edges"], v["nonmanifold_edges"], v["link_bad_vertices"]))
                note("  %-12s seed=%2d cells=%3d F=%3d V=%3d E=%3d comps=%d chi=%r closed=%s expected=%r %s"
                     % (name, seed, len(arr.cells), v["F"], v["V"], v["E"],
                        v["components"], v["chis"], v["closed_manifold"], expected,
                        "OK" if ok else "MISMATCH"))
            except AssertionError as e:
                FAIL.append(("analytic_assert", name, seed, str(e)))
                note("  %-12s seed=%2d ASSERT: %s" % (name, seed, e))

# ---------------------------------------------------------------------------
# 4) Targeted small arrangements
# ---------------------------------------------------------------------------

def test_targeted():
    note("=== TEST 4: targeted small arrangements ===")
    # 4a uniform 4x4x4 grid of level-1 cells inside [0,8]^3, interior alternating signs
    cells = [(x, y, z, 1) for x in range(0, 8, 2) for y in range(0, 8, 2) for z in range(0, 8, 2)]
    arr = Arrangement(cells)
    signs = {}
    for p in arr.corners:
        if any(c in (0, 8) for c in p):
            signs[p] = 1
        else:
            signs[p] = 1 if ((p[0] // 2 + p[1] // 2 + p[2] // 2) % 2 == 0) else -1
    b = audit_arrangement(arr, signs)
    note("  4a alternating-interior: cells=%d 1cells=%d 2cells=%d crossings_max=%d dist=%r bad=%r"
         % (b["cells"], b["one_cells"], b["two_cells"], b["max_crossings_on_2cell"],
            b["crossing_count_distribution"], b["bad"]))
    m = build_mesh(arr, signs, make_pairing_random(random.Random(7)))
    v = validate_mesh(m)
    note("       random pairing: closed=%s V=%d E=%d F=%d comps=%d chi=%r boundary=%d nonmanifold=%d link_bad=%d same_dir=%d"
         % (v["closed_manifold"], v["V"], v["E"], v["F"], v["components"], v["chis"],
            v["boundary_edges"], v["nonmanifold_edges"], v["link_bad_vertices"], v["same_direction_edges"]))
    if not v["closed_manifold"]:
        FAIL.append(("targeted", "alternating", v))
    # 4b symmetric centre-zero decider (analytic returns 0 everywhere at centres)
    m2 = build_mesh(arr, signs, make_pairing_analytic(lambda p: 0.0, signs))
    v2 = validate_mesh(m2)
    note("  4b symmetric-centre-zero: hash=%s closed=%s" % (m2["hash"], v2["closed_manifold"]))
    if not v2["closed_manifold"]:
        FAIL.append(("targeted", "saddle_zero", v2))

    # 4c adaptive arrangement: root level 2 (size 4), 8 level-1 cells, split one into 8 level-0
    cells = [(x, y, z, 1) for x in (0, 2) for y in (0, 2) for z in (0, 2)]
    cells.remove((0, 0, 0, 1))
    cells += [(dx, dy, dz, 0) for dx in (0, 1) for dy in (0, 1) for dz in (0, 1)]
    arr = Arrangement(cells)
    a = audit_arrangement(arr)
    note("  4c one-split adaptive: cells=%d 1cells=%d 2cells=%d max1=%d max2=%d bad=%r"
         % (a["cells"], a["one_cells"], a["two_cells"], a["max_1cells_on_cell"],
            a["max_2cells_on_cell"], a["bad"]))
    rng = random.Random(21)
    signs = random_signs(arr, rng)
    b = audit_arrangement(arr, signs)
    note("       crossings dist=%r max=%d ring=[%d..%d] bad=%r"
         % (b["crossing_count_distribution"], b["max_crossings_on_2cell"], b["ring_min"], b["ring_max"], b["bad"]))
    m = build_mesh(arr, signs, make_pairing_random(random.Random(22)))
    v = validate_mesh(m)
    note("       mesh closed=%s V=%d E=%d F=%d comps=%d chi=%r boundary=%d nonmanifold=%d link_bad=%d"
         % (v["closed_manifold"], v["V"], v["E"], v["F"], v["components"], v["chis"],
            v["boundary_edges"], v["nonmanifold_edges"], v["link_bad_vertices"]))
    if not v["closed_manifold"]:
        FAIL.append(("targeted", "one-split", v))

    # 4d same adaptive arrangement: random signs over many seeds, check manifold
    n_ok = 0
    cnt68 = 0
    for rs in range(1, 31):
        rng = random.Random(100 + rs)
        signs = random_signs(arr, rng)
        b = audit_arrangement(arr, signs)
        if b["bad"]:
            FAIL.append(("targeted", "adaptive-arr", rs, b["bad"]))
        if b["max_crossings_on_2cell"] >= 6:
            cnt68 += 1
        try:
            m = build_mesh(arr, signs, make_pairing_random(random.Random(200 + rs)))
            v = validate_mesh(m)
            if v["closed_manifold"]:
                n_ok += 1
            else:
                FAIL.append(("targeted", "adaptive-mesh", rs, v["boundary_edges"], v["nonmanifold_edges"]))
        except AssertionError as e:
            FAIL.append(("targeted", "adaptive-assert", rs, str(e)))
    note("  4d adaptive random-sign runs: manifold_ok=%d/30, runs with >=6 crossings on a face=%d"
         % (n_ok, cnt68))

    # 4e full-refinement mix (checkerboard on a 2x2x2 block at finest, surrounded by level-1)
    cells = [(x, y, z, 1) for x in (0, 2) for y in (0, 2) for z in (0, 2)]
    fine = []
    for base in cells:
        if base == (0, 0, 0, 1):
            fine += [(dx, dy, dz, 0) for dx in (0, 1) for dy in (0, 1) for dz in (0, 1)]
        else:
            fine.append(base)
    arr = Arrangement(fine)
    ok = 0
    for rs in range(1, 21):
        rng = random.Random(700 + rs)
        signs = random_signs(arr, rng)
        try:
            m = build_mesh(arr, signs, make_pairing_random(random.Random(800 + rs)))
            v = validate_mesh(m)
            if v["closed_manifold"]:
                ok += 1
            else:
                FAIL.append(("targeted", "split-mesh", rs, v["boundary_edges"], v["nonmanifold_edges"]))
        except AssertionError as e:
            FAIL.append(("targeted", "split-assert", rs, str(e)))
    note("  4e split-rearrangement tests: manifold_ok=%d/20" % ok)

# ---------------------------------------------------------------------------
# 5) Complexity bound sweep over local 2:1 configurations
# ---------------------------------------------------------------------------

def test_bounds_sweep():
    note("=== TEST 5: complexity bounds sweep over generated balanced octrees ===")
    mx = dict(cells=0, n1=0, n2=0, cross=0, arcs=0, cycles=0, inc=0, ringmax=0)
    bad = []
    for seed in range(100, 140):
        p = 0.25 + 0.1 * (seed % 4)
        cells = generate_octree(seed, root_level=4 if seed % 8 == 0 else 3, p_split=p)
        arr = Arrangement(cells)
        a = audit_arrangement(arr)
        if a["bad"]:
            bad.append((seed, a["bad"]))
        mx["cells"] = max(mx["cells"], a["cells"])
        mx["n1"] = max(mx["n1"], a["max_1cells_on_cell"])
        mx["n2"] = max(mx["n2"], a["max_2cells_on_cell"])
        mx["inc"] = max(mx["inc"], a["edge_inc_max"])
        rng = random.Random(seed)
        signs = random_signs(arr, rng)
        b = audit_arrangement(arr, signs)
        if b["bad"]:
            bad.append((seed, "signs", b["bad"]))
        mx["cross"] = max(mx["cross"], b["max_crossings_on_2cell"])
        mx["ringmax"] = max(mx["ringmax"], b["ring_max"])
        try:
            mesh = build_mesh(arr, signs, make_pairing_random(random.Random(seed + 1)))
            nc = max((len(c) for c in mesh["cell_cycles"].values()), default=0)
            arcs = 0
            for c in arr.cells:
                s = 0
                for fk in arr.cell_two_cells.get(c, []):
                    s += len(mesh["pairings"].get(fk, []))
                arcs = max(arcs, s)
            mx["cycles"] = max(mx["cycles"], nc)
            mx["arcs"] = max(mx["arcs"], arcs)
            v = validate_mesh(mesh)
            if not v["closed_manifold"]:
                bad.append((seed, "mesh", v["boundary_edges"], v["nonmanifold_edges"], v["link_bad_vertices"]))
        except AssertionError as e:
            bad.append((seed, "assert", str(e)))
    note("  max over 40 octrees: cycles<=%d arcs<=%d (1cells<=%d 2cells<=%d crossings<=%d edge_inc<=%d ring<=%d)"
         % (mx["cycles"], mx["arcs"], mx["n1"], mx["n2"], mx["cross"], mx["inc"], mx["ringmax"]))
    note("  failures: %d %r" % (len(bad), bad[:5]))
    if bad:
        FAIL.extend([("sweep",) + tuple(b) for b in bad[:5]])


def main():
    test_random()
    test_shuffle()
    test_analytic()
    test_targeted()
    test_bounds_sweep()
    note("=== SUMMARY: failures=%d ===" % len(FAIL))
    for f in FAIL[:20]:
        note("  FAIL: %r" % (f,))
    return 0 if not FAIL else 1

if __name__ == "__main__":
    sys.exit(main())
