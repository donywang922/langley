"""Prepare metric source geometry for export_props.py. Run from the repo with
uv run --python 3.12 --with trimesh,fast-simplification,cadquery Blender/prepare_prints.py
"""
from pathlib import Path
from zipfile import ZipFile
from io import BytesIO
import numpy as np
import trimesh as tm

root = Path(__file__).resolve().parents[1]
out = root / '.work/prints'
out.mkdir(exist_ok=True, parents=True)


def reduce(mesh, count):
    if len(mesh.faces) > count:
        mesh = mesh.simplify_quadric_decimation(face_count=count)
    return mesh


def load(pattern, count):
    return reduce(tm.load(next((root / '模型').rglob(pattern))), count)


def seat(mesh):
    mesh.apply_translation(-mesh.bounds.mean(axis=0))
    mesh.apply_translation([0, 0, mesh.extents[2]/2])
    return mesh


def save(name, mesh):
    mesh.export(out / (name + '.stl'))


save('Shell', seat(load('LargeConche.stl', 3000)).apply_scale(.58))
head = seat(load('*点击器.stl', 3800))
base = seat(load('*点击器2.stl', 400))
save('Clicker', (base + head.apply_translation([0, 0, 15])).apply_scale(.72))
save('Swatches', load('*Display Bottom.stl', 1300) + load('*Display Top.stl', 2300))
holder = load('*v2-base.stl', 1200)
stick = load('*v2-stick.stl', 500)
save('SpoolMount', seat(holder + stick.apply_translation([0, 0, -22])))

# Only the exterior housing and front glass. Omit the optical cones and internals.
import cadquery as cq
part = cq.importers.importStep(str(next((root / '模型').rglob('*.stp'))))
for label, solid in zip(('Gemini', 'LensPlate'), sorted(part.solids().vals(), key=lambda s: -s.Volume())):
    verts, faces = solid.tessellate(.12, .32)
    mesh = tm.Trimesh([v.toTuple() for v in verts], faces)
    save(label, reduce(mesh, 2600))

# Melonshu 1031850, front of the physical print in IMG_8296. Coordinates in mm.
with ZipFile(next((root/'模型/MakerWorld').glob('1031850*/*.zip'))) as outer:
    with ZipFile(BytesIO(outer.read('Miyabi eating melon stl files by Melonshu.zip'))) as files:
        def piece(part):
            data = files.read(next(n for n in files.namelist() if n.endswith('/'+part+'.STL')))
            return tm.load(BytesIO(data), file_type='stl')

        front = piece('front frame')
        face = piece('face').apply_translation([35, 4, -1.9])
        ear = piece('ear').apply_translation([48.4, 66.2, -4.5])
        back = piece('back frame')
        back.vertices[:,2] *= -1
        back.invert()
        back.apply_translation([-4,0,-5])
        save('Melon', front+face+ear+back)
