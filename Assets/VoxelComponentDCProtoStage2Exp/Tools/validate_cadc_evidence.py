#!/usr/bin/env python3
"""Independent validator for CADC prototype evidence (stdlib only)."""
import json, math, os, sys, struct

ROOT = 'Logs/TerrainDelivery/MultiRegion/ComponentDCPrototype/evidence'
TESTS = [
 'T1_ThinWallTwoSheets','T2_RimOneLoopMultiSheet','T3_MultipleComponentsInCell',
 'T4a_MultipleRootsOnEdge','T4b_MultiRootCapacity','T5_SaddleStable','T5_SaddleAmbiguous',
 'T6a_GrazingTangent','T6b_GrazingNearTangent','T7_LodTransitionThinFeature',
 'T8_CaveRoofOverhang','T9_RefinementRequiredSphere','T10a_CriticalTangentZeroSet',
 'T10b_UndersampledCapacity','T10c_SheetCapacityOverflow']

def field(mode, p, param=0.0):
    x, y, z = p
    pi = math.pi
    if mode == 0: return abs(x) - 0.3
    if mode == 1:
        r = math.hypot(x, y); return max(r - 0.32, z - 0.29)
    if mode == 2:
        a = math.dist(p, (0.2,0.2,0.2)) - 0.38
        b = math.dist(p, (0.8,0.8,0.8)) - 0.38
        return min(a, b)
    if mode == 3: return abs(x) - 0.15
    if mode == 4: return math.sin(10.0*pi*x)
    if mode == 5: return x*y - param
    if mode == 6: return math.dist(p, (0.5,0.5,0.0)) - 0.5
    if mode == 7: return math.dist(p, (0.5,0.499,0.0)) - 0.5
    if mode == 8: return abs((x+y)*0.7071067811865476) - 0.15
    if mode == 9:
        r = math.sqrt(x*x+y*y+z*z); a = y-0.7; b = 0.5-r; d = a-b
        return 0.5*(a+b+math.sqrt(d*d+0.05*0.05))
    if mode == 10: return math.sqrt(x*x+y*y+z*z) - 0.12
    if mode == 11:
        d = x*x+y*y+z*z - 0.25; return d*d
    if mode == 12: return math.sin(110.0*pi*x)
    raise ValueError('unknown mode')

def grad(mode, p, param=0.0):
    x, y, z = p
    pi = math.pi
    if mode == 0: return (1.0 if x >= 0 else -1.0, 0.0, 0.0)
    if mode == 1:
        r = math.hypot(x, y)
        if (r-0.32) >= (z-0.29):
            return (x/r, y/r, 0.0) if r > 1e-12 else (0.0,0.0,0.0)
        return (0.0, 0.0, 1.0)
    if mode == 2:
        a = (x-0.2, y-0.2, z-0.2); b = (x-0.8, y-0.8, z-0.8)
        la = math.sqrt(sum(c*c for c in a)); lb = math.sqrt(sum(c*c for c in b))
        da, db = la-0.38, lb-0.38
        v = a if da <= db else b; l = la if da <= db else lb
        return tuple(c/l for c in v) if l > 1e-12 else (0.0,0.0,0.0)
    if mode == 3: return (1.0 if x >= 0 else -1.0, 0.0, 0.0)
    if mode == 4: return (10.0*pi*math.cos(10.0*pi*x), 0.0, 0.0)
    if mode == 5: return (y, x, 0.0)
    if mode == 6:
        a = (x-0.5, y-0.5, z); l = math.sqrt(sum(c*c for c in a))
        return tuple(c/l for c in a) if l > 1e-12 else (0.0,0.0,0.0)
    if mode == 7:
        a = (x-0.5, y-0.499, z); l = math.sqrt(sum(c*c for c in a))
        return tuple(c/l for c in a) if l > 1e-12 else (0.0,0.0,0.0)
    if mode == 8:
        s = 1.0 if (x+y) >= 0 else -1.0
        return (s*0.7071067811865476, s*0.7071067811865476, 0.0)
    if mode == 9:
        r = math.sqrt(x*x+y*y+z*z)
        db = (-x/r, -y/r, -z/r) if r > 1e-12 else (0.0,0.0,0.0)
        da = (0.0, 1.0, 0.0)
        a = y-0.7; b = 0.5-r; d = a-b; q = math.sqrt(d*d+0.0025)
        return tuple(0.5*(da[i]+db[i]+(d/q)*(da[i]-db[i])) for i in range(3))
    if mode == 10:
        r = math.sqrt(x*x+y*y+z*z)
        return (x/r, y/r, z/r) if r > 1e-12 else (0.0,0.0,0.0)
    if mode == 11:
        d = x*x+y*y+z*z-0.25; return (4.0*d*x, 4.0*d*y, 4.0*d*z)
    if mode == 12: return (110.0*pi*math.cos(110.0*pi*x), 0.0, 0.0)
    raise ValueError('unknown mode')

def sub(a,b): return (a[0]-b[0], a[1]-b[1], a[2]-b[2])
def cross(a,b): return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])
def dot(a,b): return a[0]*b[0]+a[1]*b[1]+a[2]*b[2]
def norm(a): return math.sqrt(dot(a,a))

def parse_obj(path):
    verts, faces = [], []
    with open(path, 'r', encoding='utf-8') as f:
        for line in f:
            if line.startswith('v '):
                toks = line.split()
                verts.append((float(toks[1]), float(toks[2]), float(toks[3])))
            elif line.startswith('f '):
                toks = line.split()
                faces.append(tuple(int(t.split('/')[0])-1 for t in toks[1:4]))
    return verts, faces

def unpack_prov(key):
    lvl = key & 7
    ix = (key >> 3) & 63
    iy = (key >> 9) & 63
    iz = (key >> 15) & 63
    sheet = (key >> 24) & 3
    return lvl, ix, iy, iz, sheet

def validate_test(name):
    jpath = os.path.join(ROOT, name + '.json')
    meta = json.load(open(jpath, encoding='utf-8'))
    mode = meta['fieldMode']; param = meta['fieldParam']
    res = {'name': name, 'accepted': bool(meta['regionValid']), 'rejectCode': meta['rejectCode'],
           'jsonVertices': meta['acceptedVertices'], 'jsonTriangles': meta['acceptedTriangles'],
           'failures': []}
    if not meta['regionValid']:
        obj = os.path.join(ROOT, name + '.obj')
        verts, faces = parse_obj(obj) if os.path.exists(obj) else ([], [])
        res['objVertices'] = len(verts); res['objTriangles'] = len(faces)
        if len(verts) != 0 or len(faces) != 0:
            res['failures'].append('rejected region exported geometry')
        if meta['rejectCode'] == 0:
            res['failures'].append('rejected region has zero reject code')
        return res

    verts, faces = parse_obj(os.path.join(ROOT, name + '.obj'))
    provbytes = open(os.path.join(ROOT, name + '_prov.bin'), 'rb').read()
    prov = list(struct.unpack('<%dI' % (len(provbytes)//4), provbytes)) if provbytes else []
    res['objVertices'] = len(verts); res['objTriangles'] = len(faces); res['provCount'] = len(prov)
    if len(verts) != meta['acceptedVertices'] or len(faces) != meta['acceptedTriangles']:
        res['failures'].append('OBJ/JSON count mismatch')
    if len(prov) != len(verts):
        res['failures'].append('provenance count mismatch')

    fails = res['failures']
    EMax = meta['eMax']; epsOrient = math.sin(meta['thetaNum'])
    domain = meta['domainMin']; fineDim = meta['fineDim']; maxLevel = meta['maxLevel']; hMin = meta['hMin']

    # vertex provenance and geometry
    used = [False]*len(verts)
    vdist = []
    vgmin = []
    for i, p in enumerate(verts):
        if i < len(prov):
            lvl, ix, iy, iz, sh = unpack_prov(prov[i])
            if lvl > maxLevel: fails.append('bad prov level')
        g = grad(mode, p, param); gl = norm(g)
        f = field(mode, p, param)
        vgmin.append(gl)
        vdist.append(abs(f)/gl if gl > 1e-12 else float('inf'))

    # triangles
    edges = {}
    directed = {}
    tri_keys = set()
    min_area = float('inf')
    orient_min = float('inf')
    centroid_dist = []
    mesh_faces_for_edge = {}
    for ti, tri in enumerate(faces):
        if len(set(tri)) != 3:
            fails.append('repeated vertex in triangle'); continue
        if any((v < 0 or v >= len(verts)) for v in tri):
            fails.append('vertex index out of range'); continue
        for v in tri: used[v] = True
        a, b, c = verts[tri[0]], verts[tri[1]], verts[tri[2]]
        n = cross(sub(b,a), sub(c,a)); area = 0.5*norm(n)
        min_area = min(min_area, area)
        if area <= 1e-12: fails.append('degenerate triangle')
        key = tuple(sorted(tri))
        if key in tri_keys: fails.append('duplicate triangle')
        tri_keys.add(key)
        cent = ((a[0]+b[0]+c[0])/3.0, (a[1]+b[1]+c[1])/3.0, (a[2]+b[2]+c[2])/3.0)
        g = grad(mode, cent, param); gl = norm(g)
        f = field(mode, cent, param)
        if gl > 1e-12:
            centroid_dist.append(abs(f)/gl)
            dge = dot(n, g)/(norm(n)*gl) if norm(n) > 1e-12 else -1.0
            orient_min = min(orient_min, dge)
            if dge <= 0.0 or dge < epsOrient or dge < -0.05:
                fails.append('orientation/fold failure')
        else:
            fails.append('zero gradient at triangle centroid')
        for k in range(3):
            u, v = tri[k], tri[(k+1)%3]
            e = (min(u,v), max(u,v))
            edges[e] = edges.get(e, 0) + 1
            mesh_faces_for_edge.setdefault(e, []).append(ti)
            directed[(u,v)] = directed.get((u,v), 0) + 1
    if any(not u for u in used): fails.append('unreferenced accepted vertex')

    # edge incidence and orientation consistency
    bnd = 0; bnd_untagged = 0; nonmanifold = 0; inconsistent = 0
    for e, cnt in edges.items():
        if cnt > 2: nonmanifold += 1
        if cnt == 1:
            bnd += 1
            u, v = e
            # boundary edge allowed only when both endpoint provenance cells lie on domain boundary
            if u < len(prov) and v < len(prov):
                def is_boundary_vertex(pid):
                    lvl, ix, iy, iz, sh = unpack_prov(pid)
                    gN = fineDim >> (maxLevel - lvl)
                    return ix == 0 or ix == gN-1 or iy == 0 or iy == gN-1 or iz == 0 or iz == gN-1
                if not (is_boundary_vertex(prov[u]) and is_boundary_vertex(prov[v])):
                    bnd_untagged += 1
    if nonmanifold: fails.append('non-manifold edge (%d)' % nonmanifold)
    if bnd_untagged: fails.append('boundary edge not tagged at domain boundary (%d)' % bnd_untagged)
    # directed edge balance for internal edges
    for (u,v), cnt in directed.items():
        if edges[(min(u,v), max(u,v))] == 2 and directed.get((v,u),0) != cnt:
            inconsistent += 1
    if inconsistent: fails.append('inconsistent winding (%d)' % inconsistent)

    # bowtie: link graph connected per used vertex
    link_adj = {}
    for tri in faces:
        if len(set(tri)) != 3 or any(v < 0 or v >= len(verts) for v in tri): continue
        for k in range(3):
            c = tri[k]; a = tri[(k+1)%3]; b = tri[(k+2)%3]
            link_adj.setdefault(c, {}).setdefault(a, set()).add(b)
            link_adj[c].setdefault(b, set()).add(a)
    bowties = 0
    for v, adj in link_adj.items():
        if not adj: continue
        seen = set(); stack = [next(iter(adj))]
        while stack:
            x = stack.pop()
            if x in seen: continue
            seen.add(x)
            for y in adj.get(x, ()):
                if y not in seen: stack.append(y)
        if len(seen) != len(adj): bowties += 1
    if bowties: fails.append('bowtie vertices (%d)' % bowties)

    # provenance/sheet locality: three cell keys at same level, coordinate spread <=1, one common axis cell coord
    bad_celltri = 0
    if len(prov) == len(verts):
        for tri in faces:
            pk = [unpack_prov(prov[v]) for v in tri]
            if len({q[0] for q in pk}) != 1: bad_celltri += 1; continue
            coords = [[q[1],q[2],q[3]] for q in pk]
            spreads = [max(c[a] for c in coords)-min(c[a] for c in coords) for a in range(3)]
            if any(s > 1 for s in spreads) or not any(s == 0 for s in spreads): bad_celltri += 1
    if bad_celltri: fails.append('triangle cell-provenance locality failure (%d)' % bad_celltri)

    # geometry error
    max_vdist = max(vdist) if vdist else 0.0
    max_cdist = max(centroid_dist) if centroid_dist else 0.0
    res['metrics'] = {
        'minArea': min_area, 'minOrientDot': orient_min, 'maxVertexZeroDist': max_vdist,
        'maxCentroidZeroDist': max_cdist, 'boundaryEdges': bnd, 'nonManifold': nonmanifold,
        'bowties': bowties, 'inconsistentWinding': inconsistent, 'usedVertices': sum(used),
        'minVertexGrad': min(vgmin) if vgmin else 0.0
    }
    if max_vdist > EMax * 1.0 + 1e-9:
        fails.append('vertex geometry error %.3g > E_max %.3g' % (max_vdist, EMax))
    if max_cdist > EMax * 1.0 + 1e-9:
        fails.append('centroid geometry error %.3g > E_max %.3g' % (max_cdist, EMax))
    return res

def main():
    out = {'tests': [], 'summary': {}}
    for t in TESTS:
        try:
            r = validate_test(t)
        except Exception as e:
            r = {'name': t, 'failures': ['validator exception: ' + repr(e)]}
        out['tests'].append(r)
    acc = [r for r in out['tests'] if r.get('accepted')]
    bad = [r for r in out['tests'] if r.get('failures')]
    out['summary'] = {'total': len(out['tests']), 'accepted': len(acc),
                      'rejectedOrFailed': len(out['tests'])-len(acc),
                      'validatorFailureTests': len(bad)}
    os.makedirs(ROOT, exist_ok=True)
    with open(os.path.join(ROOT, 'independent_validation.json'), 'w', encoding='utf-8') as f:
        json.dump(out, f, indent=2, sort_keys=True)
    for r in out['tests']:
        print(r['name'], 'ACCEPT' if r.get('accepted') else 'REJECT', 'V/T', r.get('objVertices'), r.get('objTriangles'),
              'FAILS', r.get('failures'), r.get('metrics', ''))
    print('SUMMARY', out['summary'])

if __name__ == '__main__':
    main()
