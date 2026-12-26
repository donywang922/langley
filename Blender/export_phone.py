"""Split the original connected parts, keeping the DeskDevices local coordinates."""
from pathlib import Path
from math import pi
import bpy
import bmesh
from mathutils import Matrix

root = Path(__file__).resolve().parents[1]
bpy.ops.wm.open_mainfile(filepath=str(root/'Blender/房间设备/手机架_悬臂支架.blend'))
source = bpy.data.objects['Phone_Boom_Stand']
if len(source.data.vertices) != 9913:
    raise ValueError('Recheck the clamp, linkage and wrist boundaries')
bpy.ops.object.select_all(action='DESELECT')
source.data.materials[0].name = 'P_Boom'
for name, start, end, budget in [
    ('Clamp', 0, 2687, 1600),
    ('Pivot', 2687, 3423, 650),
    ('Lower', 3423, 5873, 2000),
    ('Upper', 5873, 8307, 2000),
    ('Head', 8307, 9913, 1750),
]:
    mesh = source.data.copy()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    keep = lambda v: start <= v.index < end
    assert all(keep(e.verts[0]) == keep(e.verts[1]) for e in bm.edges)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not keep(v)], context='VERTS')
    bm.to_mesh(mesh)
    bm.free()
    for v in mesh.vertices:
        if v.co.z < .127:
            v.co.z -= .0023  # Same 19 mm pine top as export_props.py
    mesh.transform(Matrix.Rotation(pi/2, 4, 'Z'))
    obj = bpy.data.objects.new('P_Boom'+name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.select_set(True)
    obj.modifiers.new('Room LOD', 'DECIMATE').ratio = min(1, budget/len(mesh.loop_triangles))

bpy.ops.export_scene.fbx(filepath=str(root/'langley_vrc/Assets/LangleyUnified/Shared/RoomModels/Meshes/PhoneStand.fbx'),
    use_selection=True, object_types={'MESH'}, bake_anim=False, use_mesh_modifiers=True,
    axis_forward='-Z', axis_up='Y', bake_space_transform=True,
    apply_unit_scale=True, use_triangles=True, path_mode='STRIP')
