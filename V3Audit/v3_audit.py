"""
V3 arc-dual adaptive Dual Contouring - CPU reference audit library.
Isolated test code. No production files touched.

Conventions
-----------
Cell = (x, y, z, L).  size = 2**L.  L=0 is finest.  x,y,z are multiples of size.
Box  = [x, x+s] x [y, y+s] x [z, z+s]  in integer level-0 lattice units.
0-cells = lattice points (integer tuples).
1-cells = maximal elementary segments contained in >= 3 cell closures.
2-cells = maximal rectangles that are pairwise intersections of two cell closures.
"""
from __future__ import annotations

import hashlib
import random
from collections import defaultdict, deque
from fractions import Fraction as Fr

# ----------------------------------------------------------------------------
# Basic geometry
# ----------------------------------------------------------------------------

def box(c):
    x, y, z, L = c
    s = 1 << L
    return (x, y, z, x + s, y + s, z + s)

def all_corners(c):
    x0, y0, z0, x1, y1, z1 = box(c)
    return [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]

def split_cell(c):
    x, y, z, L = c
    s = 1 << (L - 1)
    return [(x + dx * s, y + dy * s, z + dz * s, L - 1)
            for dx in (0, 1) for dy in (0, 1) for dz in (0, 1)]

def inter_dims(ca, cb):
    a = box(ca); b = box(cb)
    return [min(a[3 + i], b[3 + i]) - max(a[i], b[i]) for i in range(3)]

def face_adjacent(ca, cb):
    if ca == cb:
        return False
    d = inter_dims(ca, cb)
    zero = sum(1 for v in d if v == 0)
    return zero == 1 and all(v >= 0 for v in d) and all(v > 0 for v in d if v != 0)

def cell_edges(c):
    x0, y0, z0, x1, y1, z1 = box(c)
    lo = [x0, y0, z0]; hi = [x1, y1, z1]
    out = []
    for a in range(3):
        for du in (0, 1):
            for dv in (0, 1):
                p = [0, 0, 0]
                u = (a + 1) % 3; v = (a + 2) % 3
                p[a] = lo[a]
                p[u] = lo[u] if du == 0 else hi[u]
                p[v] = lo[v] if dv == 0 else hi[v]
                out.append((tuple(p), a, hi[a] - lo[a]))
    return out

def seg_contains(c, start, axis, length):
    x0, y0, z0, x1, y1, z1 = box(c)
    cmin = (x0, y0, z0); cmax = (x1, y1, z1)
    for i in range(3):
        if i == axis:
            if cmin[i] > start[i] or start[i] + length > cmax[i]:
                return False
        else:
            if not (cmin[i] <= start[i] <= cmax[i]):
                return False
    return True

# ----------------------------------------------------------------------------
# Balanced octree generation
# ----------------------------------------------------------------------------

def generate_octree(seed, root_level=3, p_split=0.35):
    rng = random.Random(seed)
    out = []
    stack = [(0, 0, 0, root_level)]
    while stack:
        c = stack.pop()
        if c[3] > 0 and rng.random() < p_split:
            stack.extend(split_cell(c))
        else:
            out.append(c)
    changed = True
    guard = 0
    while changed:
        guard += 1
        if guard > 500:
            raise RuntimeError("balance did not converge")
        changed = False
        for i in range(len(out)):
            for j in range(len(out)):
                if i == j:
                    continue
                if abs(out[i][3] - out[j][3]) > 1 and face_adjacent(out[i], out[j]):
                    deeper = out[i] if out[i][3] > out[j][3] else out[j]
                    out.remove(deeper)
                    out.extend(split_cell(deeper))
                    changed = True
                    break
            if changed:
                break
    out.sort()
    return out

# ----------------------------------------------------------------------------
# Arrangement
# ----------------------------------------------------------------------------

class Arrangement:
    def __init__(self, cells):
        self.cells = sorted(cells)
        self.corners = set()
        for c in self.cells:
            self.corners.update(all_corners(c))

        raw_edges = set()
        for c in self.cells:
            for (st, a, ln) in cell_edges(c):
                raw_edges.add((a, st[0], st[1], st[2], ln))
        segments = set()
        for (a, sx, sy, sz, ln) in raw_edges:
            start = [sx, sy, sz]
            cuts = [0, ln]
            for p in self.corners:
                t = p[a] - start[a]
                if t <= 0 or t >= ln:
                    continue
                ok = True
                for i in range(3):
                    if i != a and p[i] != start[i]:
                        ok = False
                        break
                if ok:
                    cuts.append(t)
            cuts = sorted(set(cuts))
            for k in range(len(cuts) - 1):
                l = cuts[k + 1] - cuts[k]
                if l <= 0:
                    continue
                s2 = list(start)
                s2[a] = start[a] + cuts[k]
                segments.add((a, s2[0], s2[1], s2[2], l))

        self.one_cells = {}
        self.seg_geom = {}
        self.boundary_segs = set()
        for key in sorted(segments):
            a, sx, sy, sz, ln = key
            st = (sx, sy, sz)
            inc = [c for c in self.cells if seg_contains(c, st, a, ln)]
            en = list(st); en[a] += ln
            if len(inc) >= 3:
                self.one_cells[key] = (st, tuple(en), a, ln, inc)
                self.seg_geom[key] = (st, tuple(en), a, ln)
            elif len(inc) == 2:
                self.seg_geom[key] = (st, tuple(en), a, ln)
                self.boundary_segs.add(key)
        self.one_endpoints = {k: (v[0], v[1]) for k, v in self.one_cells.items()}

        self.two_cells = {}
        cells = self.cells
        for i in range(len(cells)):
            for j in range(i + 1, len(cells)):
                a = box(cells[i]); b = box(cells[j])
                lo = [max(a[k], b[k]) for k in range(3)]
                hi = [min(a[k + 3], b[k + 3]) for k in range(3)]
                d = [hi[k] - lo[k] for k in range(3)]
                if any(v < 0 for v in d):
                    continue
                zero_axes = [k for k in range(3) if d[k] == 0]
                if len(zero_axes) != 1:
                    continue
                n = zero_axes[0]
                if d[(n + 1) % 3] <= 0 or d[(n + 2) % 3] <= 0:
                    continue
                u = (n + 1) % 3; v = (n + 2) % 3
                k = (n, lo[0], lo[1], lo[2], d[u], d[v])
                if k in self.two_cells:
                    raise AssertionError("two-cell from multiple pairs: %r" % (k,))
                self.two_cells[k] = {
                    "axis": n, "u": u, "v": v,
                    "lo": tuple(lo), "hi": tuple(hi),
                    "cells": (cells[i], cells[j]),
                    "lenU": d[u], "lenV": d[v],
                }

        self.two_boundary = {fk: self._walk_two_cell_boundary(fk, f)
                             for fk, f in self.two_cells.items()}

        self.cell_one_cells = defaultdict(list)
        self.cell_two_cells = defaultdict(list)
        for ek, (st, en, a, ln, inc) in self.one_cells.items():
            for c in inc:
                self.cell_one_cells[c].append(ek)
        for fk, f in self.two_cells.items():
            for c in f["cells"]:
                self.cell_two_cells[c].append(fk)

        self.edge_two_cells = defaultdict(list)
        for fk, chain in self.two_boundary.items():
            for (ek, ps, pe) in chain:
                if ek in self.one_cells:
                    self.edge_two_cells[ek].append(fk)

        for c in self.cells:
            self.cell_one_cells[c].sort()
            self.cell_two_cells[c].sort()

    def _walk_two_cell_boundary(self, fk, f):
        n = f["axis"]; u = f["u"]; v = f["v"]
        u0, u1 = f["lo"][u], f["hi"][u]
        v0, v1 = f["lo"][v], f["hi"][v]
        fixed = f["lo"][n]

        def pt(uu, vv):
            p = [0, 0, 0]
            p[n] = fixed; p[u] = uu; p[v] = vv
            return tuple(p)

        c00 = pt(u0, v0); c10 = pt(u1, v0); c11 = pt(u1, v1); c01 = pt(u0, v1)
        sides = [(c00, c10, u, False), (c10, c11, v, False),
                 (c11, c01, u, True), (c01, c00, v, True)]
        res = []
        for (A, B, along, dec) in sides:
            r0 = min(A[along], B[along]); r1 = max(A[along], B[along])
            other_axis = [x for x in (u, v) if x != along][0]
            fixed_other = A[other_axis]
            cands = []
            for ek, (st, en, a, ln) in self.seg_geom.items():
                if a != along:
                    continue
                if st[n] != fixed or en[n] != fixed:
                    continue
                if st[other_axis] != fixed_other or en[other_axis] != fixed_other:
                    continue
                a0 = min(st[along], en[along]); a1 = max(st[along], en[along])
                if a0 < r0 or a1 > r1:
                    continue
                t0 = a0 - r0; t1 = a1 - r0
                if dec:
                    t0, t1 = (r1 - r0) - t1, (r1 - r0) - t0
                if not dec:
                    ps, pe = (st, en) if st[along] < en[along] else (en, st)
                else:
                    ps, pe = (st, en) if st[along] > en[along] else (en, st)
                cands.append((t0, t1, ek, ps, pe))
            cands.sort()
            pos = 0
            for (t0, t1, ek, ps, pe) in cands:
                if t0 != pos:
                    raise AssertionError("2-cell boundary gap/overlap fk=%r pos=%d t0=%d" % (fk, pos, t0))
                pos = t1
                res.append((ek, ps, pe))
            if pos != r1 - r0:
                raise AssertionError("2-cell boundary does not close fk=%r side=%r" % (fk, (A, B)))
        if not res:
            raise AssertionError("empty 2-cell boundary")
        return tuple(res)

    def ring_of(self, ek, signs):
        st, en, a, ln, inc = self.one_cells[ek]
        u = (a + 1) % 3; v = (a + 2) % 3
        pattern = [(+1, +1), (-1, +1), (-1, -1), (+1, -1)]
        if signs[st] == signs[en]:
            raise AssertionError("ring_of on non-crossing edge")
        if signs[st] > 0:  # direction negative axis: reverse cycle
            pattern = [pattern[0], pattern[3], pattern[2], pattern[1]]
        sector_to_cell = {}
        for c in inc:
            bx = box(c)
            cmin = (bx[0], bx[1], bx[2]); cmax = (bx[3], bx[4], bx[5])

            def side_set(coord, lo, hi):
                if lo == coord:
                    return (+1,)
                if hi == coord:
                    return (-1,)
                if lo < coord < hi:
                    return (+1, -1)
                raise AssertionError("cell does not touch edge")

            su = side_set(st[u], cmin[u], cmax[u])
            sv = side_set(st[v], cmin[v], cmax[v])
            for du in su:
                for dv in sv:
                    if (du, dv) in sector_to_cell:
                        raise AssertionError("two cells in one sector")
                    sector_to_cell[(du, dv)] = c
        ring = []
        for sec in pattern:
            c = sector_to_cell.get(sec)
            if c is None:
                raise AssertionError("sector not covered: %r %r" % (ek, sec))
            if not ring or ring[-1] != c:
                ring.append(c)
        if len(ring) > 1 and ring[0] == ring[-1]:
            ring.pop()
        if len(ring) not in (3, 4) or len(set(ring)) != len(ring):
            raise AssertionError("bad ring %r for edge %r" % (ring, ek))
        return ring

# ----------------------------------------------------------------------------
# Pairing helpers
# ----------------------------------------------------------------------------

def is_non_crossing(pairs, ordered):
    pos = {e: i for i, e in enumerate(ordered)}
    ivals = []
    for (a, b) in pairs:
        pa, pb = pos[a], pos[b]
        if pa > pb:
            pa, pb = pb, pa
        ivals.append((pa, pb))
    for i in range(len(ivals)):
        for j in range(i + 1, len(ivals)):
            a, b = ivals[i]; c, d = ivals[j]
            if (a < c < b) != (a < d < b):
                return False
    return True

def perfect_matching(pairs, elements):
    flat = []
    for a, b in pairs:
        if a == b:
            return False
        flat.extend([a, b])
    return sorted(flat) == sorted(elements)

def random_nc_matching(elements, rng):
    if not elements:
        return []
    if len(elements) == 2:
        return [(elements[0], elements[1])]
    n = len(elements)
    j = rng.choice(list(range(1, n, 2)))
    res = [(elements[0], elements[j])]
    res += random_nc_matching(elements[1:j], rng)
    res += random_nc_matching(elements[j + 1:], rng)
    return res

def pair_4_centre(ordered, signs, centre_sign, ends):
    """ordered: 4 crossing edges in boundary walk order; ends[i]: point reached after edge i."""
    e0, e1, e2, e3 = ordered
    s_seg0 = signs[ends[0]]
    if centre_sign == s_seg0:
        return [(e1, e2), (e3, e0)]
    return [(e0, e1), (e2, e3)]

# ----------------------------------------------------------------------------
# Pairing factories  (signature: fk, ordered, directed, arr) -> pairs
# ----------------------------------------------------------------------------

def make_pairing_random(rng):
    def fn(fk, ordered, directed, arr):
        if not ordered:
            return []
        return random_nc_matching(ordered, rng)
    return fn

def make_pairing_analytic(F, signs):
    def fn(fk, ordered, directed, arr):
        k = len(ordered)
        if k == 0:
            return []
        if k == 2:
            return [(ordered[0], ordered[1])]
        f = arr.two_cells[fk]
        n = f["axis"]; u = f["u"]; v = f["v"]
        if k == 4:
            cu = (Fr(f["lo"][u]) + Fr(f["hi"][u])) / 2
            cv = (Fr(f["lo"][v]) + Fr(f["hi"][v])) / 2
            p = [Fr(0)] * 3
            p[n] = Fr(f["lo"][n]); p[u] = cu; p[v] = cv
            cs = 1 if F(tuple(float(x) for x in p)) >= 0 else -1
            return pair_4_centre(ordered, signs, cs, [d[2] for d in directed])
        # k >= 6 : one quadtree split
        return pair_quadtree(fk, ordered, directed, arr, F, signs)
    return fn

def _seg_key(pA, pB):
    return (pA, pB) if pA <= pB else (pB, pA)

def pair_quadtree(fk, ordered, directed, arr, F, signs):
    f = arr.two_cells[fk]
    n = f["axis"]; u = f["u"]; v = f["v"]
    u0, u1 = Fr(f["lo"][u]), Fr(f["hi"][u])
    v0, v1 = Fr(f["lo"][v]), Fr(f["hi"][v])
    um = (u0 + u1) / 2; vm = (v0 + v1) / 2

    def p3(uu, vv):
        p = [Fr(0)] * 3
        p[n] = Fr(f["lo"][n]); p[u] = uu; p[v] = vv
        return tuple(p)

    def fs(p):
        return F(tuple(float(x) for x in p))

    grid = {}
    for (uu, vv) in [(u0, v0), (um, v0), (u1, v0), (u0, vm), (um, vm), (u1, vm),
                     (u0, v1), (um, v1), (u1, v1)]:
        grid[(uu, vv)] = 1 if fs(p3(uu, vv)) >= 0 else -1

    # consistency: every arrangement 1-cell that crosses maps to one half-edge
    outer_half = []  # (ptA, ptB)
    outer_half += [(p3(u0, v0), p3(um, v0)), (p3(um, v0), p3(u1, v0))]
    outer_half += [(p3(u1, v0), p3(u1, vm)), (p3(u1, vm), p3(u1, v1))]
    outer_half += [(p3(u1, v1), p3(um, v1)), (p3(um, v1), p3(u0, v1))]
    outer_half += [(p3(u0, v1), p3(u0, vm)), (p3(u0, vm), p3(u0, v0))]

    # map crossing half-edge node -> arrangement crossing edge
    node_to_edge = {}
    for (A, B) in outer_half:
        sA = 1 if fs(A) >= 0 else -1
        sB = 1 if fs(B) >= 0 else -1
        if sA == sB:
            continue
        key = _seg_key(A, B)
        # find arrangement 1-cell containing this half-edge
        found = None
        for ek in ordered:
            st, en = arr.one_endpoints[ek]
            stF = tuple(Fr(x) for x in st); enF = tuple(Fr(x) for x in en)
            lo = tuple(min(stF[i], enF[i]) for i in range(3))
            hi = tuple(max(stF[i], enF[i]) for i in range(3))
            if all(lo[i] <= A[i] <= hi[i] and lo[i] <= B[i] <= hi[i] for i in range(3)):
                found = ek
                break
        if found is None:
            raise AssertionError("outer half-edge crossing not inside any arrangement 1-cell")
        if key in node_to_edge:
            raise AssertionError("duplicate outer node")
        node_to_edge[key] = found

    # check each arrangement crossing 1-cell appears exactly once
    if sorted(node_to_edge.values()) != sorted(ordered):
        raise AssertionError("outer half-edge mapping mismatch: %r vs %r" %
                             (list(node_to_edge.values()), ordered))

    # quadrants
    quads = [
        [(u0, v0), (um, v0), (um, vm), (u0, vm)],
        [(um, v0), (u1, v0), (u1, vm), (um, vm)],
        [(um, vm), (u1, vm), (u1, v1), (um, v1)],
        [(u0, vm), (um, vm), (um, v1), (u0, v1)],
    ]
    edges = []  # (nodeA, nodeB, quadrant_index)
    for qi, q in enumerate(quads):
        pts = [p3(a, b) for (a, b) in q]
        sg = [grid[(a, b)] for (a, b) in q]
        qedges = [_seg_key(pts[i], pts[(i + 1) % 4]) for i in range(4)]
        cross = [i for i in range(4) if sg[i] != sg[(i + 1) % 4]]
        if len(cross) == 0:
            continue
        if len(cross) == 2:
            edges.append((qedges[cross[0]], qedges[cross[1]], qi))
        elif len(cross) == 4:
            # centre of quadrant
            cu = sum(Fr(x[0]) for x in q) / 4
            cv = sum(Fr(x[1]) for x in q) / 4
            cs = 1 if fs(p3(cu, cv)) >= 0 else -1
            if cs == sg[1]:
                edges.append((qedges[1], qedges[2], qi))
                edges.append((qedges[3], qedges[0], qi))
            else:
                edges.append((qedges[0], qedges[1], qi))
                edges.append((qedges[2], qedges[3], qi))
        else:
            raise AssertionError("odd crossing count in quadrant")

    # graph
    adj = defaultdict(list)
    for idx, (A, B, qi) in enumerate(edges):
        adj[A].append((B, idx))
        adj[B].append((A, idx))
    outer_nodes = set(node_to_edge.keys())
    for nd, lst in adj.items():
        if nd in outer_nodes:
            if len(lst) != 1:
                raise AssertionError("outer node degree != 1")
        else:
            if len(lst) != 2:
                raise AssertionError("internal node degree != 2: %r" % (nd,))

    used = set()
    pairs = []
    inner_loops = 0
    for start in sorted(outer_nodes, key=repr):
        if start not in adj:
            raise AssertionError("outer crossing node not in graph")
        if any(idx in used for (_, idx) in adj[start]):
            continue
        cur = start
        prev_edge = None
        while True:
            nxts = [(o, idx) for (o, idx) in adj[cur] if idx != prev_edge]
            if not nxts:
                raise AssertionError("dead end")
            o, idx = nxts[0]
            used.add(idx)
            prev_edge = idx
            cur = o
            if cur in outer_nodes:
                break
        if cur == start:
            raise AssertionError("path returned to itself")
        pairs.append((node_to_edge[start], node_to_edge[cur]))
    # internal loops
    for idx in range(len(edges)):
        if idx not in used:
            inner_loops += 1
            used.add(idx)
    if not perfect_matching(pairs, ordered):
        raise AssertionError("quadtree pairing not a perfect matching")
    if not is_non_crossing(pairs, ordered):
        raise AssertionError("quadtree pairing is crossing")
    return pairs

# ----------------------------------------------------------------------------
# Mesh construction + validation
# ----------------------------------------------------------------------------

def canonical_hash(vertex_keys, polygons):
    h = hashlib.sha256()
    h.update(repr(tuple(sorted(vertex_keys))).encode())
    polys = sorted((repr(ek), tuple(repr(v) for v in vs)) for ek, vs in polygons)
    h.update(repr(tuple(polys)).encode())
    return h.hexdigest()[:16]

def build_mesh(arr, signs, pairing_fn, arc_vertices=True):
    crossing_1cells = []
    for ek, (st, en, a, ln, inc) in arr.one_cells.items():
        if signs[st] != signs[en]:
            crossing_1cells.append(ek)
    crossing_set = set(crossing_1cells)

    pairings = {}
    for fk, chain in arr.two_boundary.items():
        for (ek, ps, pe) in chain:
            if ek in arr.boundary_segs:
                st, en = arr.seg_geom[ek][0], arr.seg_geom[ek][1]
                if signs[st] != signs[en]:
                    raise AssertionError("boundary segment crosses")
        X = [(ek, ps, pe) for (ek, ps, pe) in chain if ek in crossing_set]
        if not X:
            continue
        if len(X) % 2 != 0:
            raise AssertionError("odd crossing count on 2-cell %r: %r" % (fk, [x[0] for x in X]))
        ordered = [x[0] for x in X]
        directed = X
        pairs = pairing_fn(fk, ordered, directed, arr)
        if not perfect_matching(pairs, ordered):
            raise AssertionError("pairing not a perfect matching on %r" % (fk,))
        if not is_non_crossing(pairs, ordered):
            raise AssertionError("crossing pairing on %r" % (fk,))
        pairings[fk] = pairs

    pair_to_fk = {}
    for fk, f in arr.two_cells.items():
        pair_to_fk[tuple(sorted(f["cells"]))] = fk
    arc_vertex_keys = set()

    vertex_keys = set()
    comp_of = {}
    cell_cycles = {}
    for c in arr.cells:
        bc = [ek for ek in arr.cell_one_cells.get(c, []) if ek in crossing_set]
        if not bc:
            continue
        adj = defaultdict(list)
        for fk in arr.cell_two_cells.get(c, []):
            for (ea, eb) in pairings.get(fk, []):
                adj[ea].append(eb)
                adj[eb].append(ea)
        for e in bc:
            if len(adj.get(e, [])) != 2:
                raise AssertionError("cell %r edge %r degree %d != 2" % (c, e, len(adj.get(e, []))))
            # 2-cycles (parallel arcs) are legal: they are counted, not rejected
        seen = set()
        cycles = []
        for e in bc:
            if e in seen:
                continue
            cyc = [e]
            seen.add(e)
            prev = None
            cur = e
            while True:
                n0, n1 = adj[cur]
                nxt = n0 if n0 != prev else n1
                if nxt == e:
                    break
                if nxt in seen:
                    raise AssertionError("cell %r merged/crossing cycle" % (c,))
                seen.add(nxt)
                cyc.append(nxt)
                prev, cur = cur, nxt
            if len(cyc) < 2:
                raise AssertionError("cell %r cycle len %d < 2" % (c, len(cyc)))
            cycles.append(cyc)
        if sorted(x for cyc in cycles for x in cyc) != sorted(bc):
            raise AssertionError("cycles do not partition cell %r" % (c,))
        cell_cycles[c] = cycles
        for cyc in cycles:
            vk = ("V", c, min(cyc))
            vertex_keys.add(vk)
            for e in cyc:
                if (c, e) in comp_of:
                    raise AssertionError("edge in two cycles")
                comp_of[(c, e)] = vk

    polygons = []
    for ek in sorted(crossing_set):
        ring = arr.ring_of(ek, signs)
        vs = []
        for i, c in enumerate(ring):
            vk = comp_of.get((c, ek))
            if vk is None:
                raise AssertionError("cell %r in ring of %r lacks vertex" % (c, ek))
            vs.append(vk)
            if arc_vertices:
                c2 = ring[(i + 1) % len(ring)]
                fk = pair_to_fk[tuple(sorted((c, c2)))]
                pair = None
                for (a, b) in pairings.get(fk, []):
                    if a == ek or b == ek:
                        pair = (a, b)
                        break
                if pair is None:
                    raise AssertionError("no arc on %r incident to %r" % (fk, ek))
                ak = ("A", fk, min(pair))
                arc_vertex_keys.add(ak)
                vs.append(ak)
        if len(set(vs)) != len(vs):
            raise AssertionError("polygon repeated vertex edge=%r" % (ek,))
        polygons.append((ek, tuple(vs)))
    vertex_keys |= arc_vertex_keys

    return {
        "pairings": pairings,
        "vertex_keys": sorted(vertex_keys),
        "comp_of": comp_of,
        "cell_cycles": cell_cycles,
        "polygons": polygons,
        "crossing_set": crossing_set,
        "hash": canonical_hash(vertex_keys, polygons),
    }

def validate_mesh(mesh):
    vertex_keys = mesh["vertex_keys"]
    vidx = {vk: i for i, vk in enumerate(vertex_keys)}
    polygons = [(ek, tuple(vidx[v] for v in vs)) for ek, vs in mesh["polygons"]]
    V = len(vertex_keys)
    F = len(polygons)
    bad = []
    for i, (ek, vs) in enumerate(polygons):
        if len(vs) < 3:
            bad.append("face_too_small")
        if len(set(vs)) != len(vs):
            bad.append("face_repeated_vertex")
    seen_poly = set()
    dup = 0
    for ek, vs in polygons:
        k = tuple(sorted(vs))
        if k in seen_poly:
            dup += 1
        seen_poly.add(k)
    undirected = defaultdict(list)
    for fi, (ek, vs) in enumerate(polygons):
        n = len(vs)
        for i in range(n):
            a = vs[i]; b = vs[(i + 1) % n]
            if a == b:
                bad.append("edge_self_loop")
                continue
            undirected[(min(a, b), max(a, b))].append((fi, a, b))
    E = len(undirected)
    boundary_edges = 0
    nonmanifold_edges = 0
    same_dir = 0
    for k, lst in undirected.items():
        if len(lst) == 1:
            boundary_edges += 1
        elif len(lst) > 2:
            nonmanifold_edges += 1
        else:
            (f1, a1, b1), (f2, a2, b2) = lst
            if a1 == a2 and b1 == b2:
                same_dir += 1
    inc = defaultdict(list)
    for fi, (ek, vs) in enumerate(polygons):
        n = len(vs)
        for i in range(n):
            inc[vs[i]].append((fi, vs[i - 1], vs[(i + 1) % n]))
    link_bad = 0
    link_bad_comps = []
    multi_edge_links = 0
    for v, corners in inc.items():
        lj = defaultdict(list)
        for (fi, a, b) in corners:
            lj[a].append(b); lj[b].append(a)
        ok = True
        for nd, nbrs in lj.items():
            if len(nbrs) != 2:
                ok = False
        # count connected components of link
        vis = set()
        comps = 0
        for nd in lj:
            if nd in vis:
                continue
            comps += 1
            st = [nd]; vis.add(nd)
            while st:
                x = st.pop()
                for y in lj[x]:
                    if y not in vis:
                        vis.add(y); st.append(y)
        if comps != 1:
            ok = False
        # check simple cycle: number of link edges == number of link nodes and each degree 2
        if len(lj) == 0:
            ok = False
        for nd, nbrs in lj.items():
            if nbrs[0] == nbrs[1]:
                multi_edge_links += 1
        if not ok:
            link_bad += 1
            link_bad_comps.append(comps)
    face_adj = defaultdict(set)
    for k, lst in undirected.items():
        for i in range(len(lst)):
            for j in range(i + 1, len(lst)):
                face_adj[lst[i][0]].add(lst[j][0])
                face_adj[lst[j][0]].add(lst[i][0])
    comps = []
    seen = set()
    for f in range(F):
        if f in seen:
            continue
        st = [f]; seen.add(f); comp = []
        while st:
            x = st.pop(); comp.append(x)
            for y in face_adj[x]:
                if y not in seen:
                    seen.add(y); st.append(y)
        comps.append(comp)
    chis = []
    for comp in comps:
        vset = set()
        ekeys = set()
        for fi in comp:
            ek, vs = polygons[fi]
            vset.update(vs)
            for i in range(len(vs)):
                a = vs[i]; b = vs[(i + 1) % len(vs)]
                ekeys.add((min(a, b), max(a, b)))
        chis.append(len(vset) - len(ekeys) + len(comp))
    return {
        "V": V, "E": E, "F": F,
        "boundary_edges": boundary_edges,
        "nonmanifold_edges": nonmanifold_edges,
        "same_direction_edges": same_dir,
        "duplicate_polygons": dup,
        "link_bad_vertices": link_bad,
        "link_bad_components": link_bad_comps,
        "multi_edge_links": multi_edge_links,
        "components": len(comps),
        "chis": chis,
        "euler_total": V - E + F,
        "bad_flags": sorted(set(bad)),
        "closed_manifold": (boundary_edges == 0 and nonmanifold_edges == 0 and link_bad == 0
                            and not bad and dup == 0),
    }

# ----------------------------------------------------------------------------
# Arrangement audit
# ----------------------------------------------------------------------------

def audit_arrangement(arr, signs=None):
    res = {}
    res["cells"] = len(arr.cells)
    res["one_cells"] = len(arr.one_cells)
    res["two_cells"] = len(arr.two_cells)
    res["corners"] = len(arr.corners)
    bad = []

    # 1-cell incident counts
    inc_counts = [len(v[4]) for v in arr.one_cells.values()]
    res["edge_inc_min"] = min(inc_counts) if inc_counts else 0
    res["edge_inc_max"] = max(inc_counts) if inc_counts else 0
    if any(c not in (3, 4) for c in inc_counts):
        bad.append("edge_inc_not_3_or_4")

    # 1-cell key properties
    align_bad = 0
    canonical_len_bad = 0
    for ek, (st, en, a, ln, inc) in arr.one_cells.items():
        if (ln & (ln - 1)) != 0:
            bad.append("edge_len_not_pow2")
        if any(st[i] % ln != 0 for i in range(3)):
            align_bad += 1
        minlvl = min(c[3] for c in inc)
        if ln != (1 << minlvl):
            canonical_len_bad += 1
    res["alignment_bad"] = align_bad
    res["canonical_len_bad"] = canonical_len_bad

    # 2-cell boundary sizes
    bc_max = 0
    bc_min = 999
    for fk, chain in arr.two_boundary.items():
        bc_max = max(bc_max, len(chain))
        bc_min = min(bc_min, len(chain))
    res["two_boundary_1cells_min"] = bc_min if bc_min < 999 else 0
    res["two_boundary_1cells_max"] = bc_max
    if bc_max > 8:
        bad.append("two_cell_boundary_gt_8")

    # each 1-cell on dC is in exactly 2 boundary 2-cells of C
    deg_bad = 0
    for c in arr.cells:
        for ek in arr.cell_one_cells[c]:
            n = sum(1 for fk in arr.edge_two_cells[ek] if c in arr.two_cells[fk]["cells"])
            if n != 2:
                deg_bad += 1
    res["edge_in_two_2cells_bad"] = deg_bad
    if deg_bad:
        bad.append("edge_not_in_two_face_cells")

    # per-cell complexity
    max1 = max2 = 0
    for c in arr.cells:
        max1 = max(max1, len(arr.cell_one_cells[c]))
        max2 = max(max2, len(arr.cell_two_cells[c]))
    res["max_1cells_on_cell"] = max1
    res["max_2cells_on_cell"] = max2
    if max1 > 48:
        bad.append("cell_1cells_gt_48")
    if max2 > 24:
        bad.append("cell_2cells_gt_24")

    if signs is not None:
        xs = []
        bcross = 0
        for fk, chain in arr.two_boundary.items():
            k = 0
            for (ek, ps, pe) in chain:
                st, en = arr.seg_geom[ek][0], arr.seg_geom[ek][1]
                if signs[st] != signs[en]:
                    if ek in arr.boundary_segs:
                        bcross += 1
                    k += 1
            xs.append(k)
            if k % 2 != 0:
                bad.append("odd_crossings_on_2cell")
            if k > 8:
                bad.append("crossings_gt_8")
        res["boundary_seg_crossings"] = bcross
        if bcross:
            bad.append("boundary_segment_crosses")
        res["max_crossings_on_2cell"] = max(xs) if xs else 0
        res["crossing_count_distribution"] = {k: xs.count(k) for k in sorted(set(xs))}
        # ring sizes
        rs = []
        for ek, (st, en, a, ln, inc) in arr.one_cells.items():
            if signs[st] != signs[en]:
                rs.append(len(arr.ring_of(ek, signs)))
        res["crossing_1cells"] = len(rs)
        res["ring_min"] = min(rs) if rs else 0
        res["ring_max"] = max(rs) if rs else 0
        if any(r not in (3, 4) for r in rs):
            bad.append("ring_not_3_or_4")

    res["bad"] = sorted(set(bad))
    return res
