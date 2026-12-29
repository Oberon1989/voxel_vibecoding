import random
from v3_audit import *
from v3_audit_tests import random_signs

for arc in (False, True):
    print("arc_vertices =", arc)
    ok = 0
    for seed in range(1, 21):
        cells = generate_octree(seed, root_level=3, p_split=0.25 + 0.15 * (seed % 4))
        arr = Arrangement(cells)
        signs = random_signs(arr, random.Random(1000 + seed))
        try:
            m = build_mesh(arr, signs, make_pairing_random(random.Random(9000 + seed)), arc_vertices=arc)
            v = validate_mesh(m)
            if v["closed_manifold"]:
                ok += 1
            else:
                print("  seed", seed, {k: v[k] for k in ("V", "E", "F", "boundary_edges", "nonmanifold_edges",
                                                         "link_bad_vertices", "same_direction_edges", "components", "chis")})
        except AssertionError as e:
            print("  seed", seed, "ASSERT", e)
    print("  closed manifold:", ok, "/ 20")
