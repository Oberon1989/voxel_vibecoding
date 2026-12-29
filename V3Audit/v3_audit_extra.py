"""
V3 audit extra tests: 8-crossing face (quadtree pairing) and maximum complexity construction.
"""
import hashlib
import math
import random
from collections import defaultdict
from v3_audit import (
    Arrangement, build_mesh, validate_mesh, audit_arrangement,
    make_pairing_random, make_pairing_analytic, pair_quadtree,
    perfect_matching, is_non_crossing,
)

def note(s):
    print(s, flush=True)

def build_3x3x3_with_split_neighbours():
    cells = [(x, y, z, 1) for x in (0, 2, 4) for y in (0, 2, 4) for z in (0, 2, 4)]
    centre = (2, 2, 2, 1)
    # face neighbours of centre
    nb = []
    for axis in range(3):
        for s in (-2, 2):
            c = list(centre)
            c[axis] += s
            nb.append(tuple(c))
    for c in nb:
        cells.remove(c)
        x, y, z, L = c
        for dx in (0, 1):
            for dy in (0, 1):
                for dz in (0, 1):
                    cells.append((x + dx, y + dy, z + dz, 0))
    return cells, centre

def test_max_complexity():
    note("=== TEST 6: maximum complexity construction (all 6 faces subdivided on one cell) ===")
    cells, centre = build_3x3x3_with_split_neighbours()
    arr = Arrangement(cells)
    a = audit_arrangement(arr)
    n1 = len(arr.cell_one_cells[centre])
    n2 = len(arr.cell_two_cells[centre])
    note("  cells=%d centre=(2,2,2,1): boundary 1-cells=%d boundary 2-cells=%d max1=%d max2=%d bad=%r"
         % (len(arr.cells), n1, n2, a["max_1cells_on_cell"], a["max_2cells_on_cell"], a["bad"]))
    # random signs with forced boundary +1, test manifold over seeds
    S = 6
    ok = 0
    max_arcs = 0
    max_cycles = 0
    for rs in range(1, 31):
        rng = random.Random(4000 + rs)
        signs = {}
        for p in sorted(arr.corners):
            if any(c in (0, S) for c in p):
                signs[p] = 1
            else:
                signs[p] = rng.choice((-1, 1))
        b = audit_arrangement(arr, signs)
        if b["bad"]:
            note("   seed %d arrangement bad %r" % (rs, b["bad"]))
        try:
            m = build_mesh(arr, signs, make_pairing_random(random.Random(5000 + rs)))
            v = validate_mesh(m)
            if v["closed_manifold"]:
                ok += 1
            else:
                note("   seed %d mesh bad: %r" % (rs, {k: v[k] for k in (
                    "boundary_edges", "nonmanifold_edges", "link_bad_vertices", "duplicate_polygons")}))
            max_cycles = max(max_cycles, max((len(c) for c in m["cell_cycles"].values()), default=0))
            for c in arr.cells:
                arcs = sum(len(m["pairings"].get(fk, [])) for fk in arr.cell_two_cells.get(c, []))
                max_arcs = max(max_arcs, arcs)
        except AssertionError as e:
            note("   seed %d assert: %s" % (rs, e))
    note("  manifold_ok=%d/30 observed max cycles=%d observed max arcs=%d" % (ok, max_cycles, max_arcs))

def test_8_crossing_face():
    note("=== TEST 7: 8-crossing 2-cell, quadtree pairing ===")
    # 3x3x3 level-1 grid covering [0,6]^3; split the 4 side cells around the face
    # between C=(2,2,2,1) and A=(2,2,4,1) so that face f (z=4, x,y in [2,4]) has 8 boundary 1-cells.
    cells = [(x, y, z, 1) for x in (0, 2, 4) for y in (0, 2, 4) for z in (0, 2, 4)]
    side = [(2, 0, 4, 1), (2, 4, 4, 1), (0, 2, 4, 1), (4, 2, 4, 1)]
    for c in side:
        cells.remove(c)
        x, y, z, L = c
        for dx in (0, 1):
            for dy in (0, 1):
                for dz in (0, 1):
                    cells.append((x + dx, y + dy, z + dz, 0))
    arr = Arrangement(cells)
    # find the 2-cell between (2,2,2,1) and (2,2,4,1)
    target = None
    for fk, f in arr.two_cells.items():
        if set(f["cells"]) == {(2, 2, 2, 1), (2, 2, 4, 1)}:
            target = fk
            break
    note("  target 2-cell: %r boundary 1-cells=%d" % (target, len(arr.two_boundary[target])))
    # field on the face plane z=4: alternating pattern along the 8 boundary 1-cells
    def Fface(p):
        x, y, z = p
        return math.cos(math.pi * (x - 2.0)) * math.cos(math.pi * (y - 2.0)) + 0.1
    # signs on arrangement corners: use Fface for corners (independent of z)
    signs = {}
    S = 6
    rng = random.Random(12345)
    for p in sorted(arr.corners):
        if any(c in (0, S) for c in p):
            signs[p] = 1
        else:
            signs[p] = 1 if Fface(tuple(float(c) for c in p)) >= 0 else -1
    b = audit_arrangement(arr, signs)
    k = sum(1 for (ek, ps, pe) in arr.two_boundary[target]
            if signs[arr.seg_geom[ek][0]] != signs[arr.seg_geom[ek][1]])
    note("  crossings on target 2-cell = %d ; all faces dist=%r bad=%r"
         % (k, b["crossing_count_distribution"], b["bad"]))

    # build the mesh: quadtree pairing on target face, random non-crossing on others
    def pairing_fn(fk, ordered, directed, arr_):
        if fk == target:
            return pair_quadtree(fk, ordered, directed, arr_, Fface, signs)
        if not ordered:
            return []
        from v3_audit import random_nc_matching
        return random_nc_matching(ordered, random.Random(hashlib.sha256(repr(fk).encode()).hexdigest()))
    try:
        m = build_mesh(arr, signs, pairing_fn)
        v = validate_mesh(m)
        note("  mesh: closed=%s V=%d E=%d F=%d boundary=%d nonmanifold=%d link_bad=%d same_dir=%d comps=%d chi=%r"
             % (v["closed_manifold"], v["V"], v["E"], v["F"], v["boundary_edges"],
                v["nonmanifold_edges"], v["link_bad_vertices"], v["same_direction_edges"],
                v["components"], v["chis"]))
        note("  pairing on target: %r" % ([(str(a), str(b)) for a, b in m["pairings"][target]],))
    except AssertionError as e:
        note("  ASSERT: %s" % e)

def test_6_crossing_face():
    note("=== TEST 8: 6-crossing 2-cell, quadtree pairing (one boundary 1-cell non-crossing) ===")
    cells = [(x, y, z, 1) for x in (0, 2, 4) for y in (0, 2, 4) for z in (0, 2, 4)]
    side = [(2, 0, 4, 1), (2, 4, 4, 1), (0, 2, 4, 1), (4, 2, 4, 1)]
    for c in side:
        cells.remove(c)
        x, y, z, L = c
        for dx in (0, 1):
            for dy in (0, 1):
                for dz in (0, 1):
                    cells.append((x + dx, y + dy, z + dz, 0))
    arr = Arrangement(cells)
    target = None
    for fk, f in arr.two_cells.items():
        if set(f["cells"]) == {(2, 2, 2, 1), (2, 2, 4, 1)}:
            target = fk
            break
    # field with alternating signs along 6 of the 8 boundary segments:
    # signs at boundary 0-cells around the face perimeter (x,y): (2,2)+,(3,2)-,(4,2)+,(4,3)-,(4,4)+,(3,4)+,(2,4)-,(2,3)+
    def Fface(p):
        x, y, z = p
        return (math.cos(math.pi * (x - 2.0)) * math.cos(math.pi * (y - 2.0)) + 0.1
                + 1.5 * math.exp(-((x - 2.0) ** 2 + (y - 3.0) ** 2)))
    signs = {}
    S = 6
    for p in sorted(arr.corners):
        if any(c in (0, S) for c in p):
            signs[p] = 1
        else:
            signs[p] = 1 if Fface(tuple(float(c) for c in p)) >= 0 else -1
    k = sum(1 for (ek, ps, pe) in arr.two_boundary[target]
            if signs[arr.seg_geom[ek][0]] != signs[arr.seg_geom[ek][1]])
    note("  crossings on target 2-cell = %d" % k)
    if k == 6:
        def pairing_fn(fk, ordered, directed, arr_):
            if fk == target:
                return pair_quadtree(fk, ordered, directed, arr_, Fface, signs)
            if not ordered:
                return []
            from v3_audit import random_nc_matching
            return random_nc_matching(ordered, random.Random(hashlib.sha256(repr(fk).encode()).hexdigest()))
        try:
            m = build_mesh(arr, signs, pairing_fn)
            v = validate_mesh(m)
            note("  mesh: closed=%s boundary=%d nonmanifold=%d link_bad=%d" %
                 (v["closed_manifold"], v["boundary_edges"], v["nonmanifold_edges"], v["link_bad_vertices"]))
        except AssertionError as e:
            note("  ASSERT: %s" % e)
    else:
        note("  (target face did not produce 6 crossings; skipped)")

if __name__ == "__main__":
    test_max_complexity()
    test_8_crossing_face()
    test_6_crossing_face()
