"""Check the editor and ClientSim surface snapshots using Blender's triangle BVH.
blender --background --factory-startup --python-exit-code 1 --python Blender/check_duvet.py -- pbd vbd
"""
from pathlib import Path
import sys
import numpy as np
from mathutils.bvhtree import BVHTree


def quilt_faces():
    # Same diagonal as QuiltGrid(), with the two shells joined only at the hem.
    i = np.arange(63*63).reshape(63, 63)[:-1, :-1].ravel()
    layer = np.vstack([np.stack([i, i+63, i+1], 1), np.stack([i+1, i+63, i+64], 1)])
    return np.vstack([layer, layer+63*63])


def intersections(path, faces):
    points = np.fromfile(path, '<f4').reshape(2*63*63, 3)
    if not np.isfinite(points).all() or np.ptp(points[:, 0]) < .2:
        raise ValueError(f'{path}: invalid surface')
    tree = BVHTree.FromPolygons(points.tolist(), faces.tolist(), all_triangles=True)
    # The hem has duplicate vertices because it uses a different fabric on each side.
    indices = np.arange(len(points))
    x, z = indices % 63, (indices // 63) % 63
    border = (x == 0) | (z == 0) | (x == 62) | (z == 62)
    indices[border] %= 63*63
    ids = indices[faces].tolist()
    return sum(1 for a, b in tree.overlap(tree) if a < b and set(ids[a]).isdisjoint(ids[b]))


if __name__ == '__main__':
    folder = Path(__file__).resolve().parents[1] / '.work'
    faces = quilt_faces()
    samples = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ['pbd', 'vbd']
    bad = 0
    for sample in samples:
        if sample == 'quilt':
            stages = ['editor']
        elif sample.endswith('-fold'):
            stages = ['start', *(f'move{i}' for i in range(102, 159, 2)), 'middle', 'up', 'end']
        else:
            stages = 'rest pull drop flat both release body arm clear night'.split()
        for stage in stages:
            source = folder / f'{sample}-{stage}.quilt'
            hits = intersections(source, faces)
            print(f'{source.stem}: {hits} intersecting pairs', flush=True)
            bad += hits
    if bad:
        raise ValueError(f'{bad} intersections across test snapshots')
