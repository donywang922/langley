"""Export the X3 around its bearing, leaving the measured source untouched."""
from pathlib import Path

import bmesh
import bpy

here = Path(__file__).resolve().parent
assets = here.parent / "langley_vrc/Assets/LangleyUnified/Shared/RoomModels"
bpy.ops.wm.open_mainfile(filepath=str(here / "房间设备/溜溜球_LeShare X3.blend"))
obj = bpy.data.objects["YoYo_LeShare_X3"]
mesh = obj.data
obj.name = mesh.name = obj.data.materials[0].name = "YoYo"
for v in mesh.vertices:
    v.co.z -= 0.0427 / 2

# Both cups in the source are wound inward. Unity culls their front faces.
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
bm.to_mesh(mesh)
bm.free()

# Red and green carry the source roughness and metallic values. Mark the
# wound string in blue so the shader can retract it inside the bearing.
surface = mesh.color_attributes["Surface"]
for c in surface.data:
    r, g, _, a = c.color
    c.color = (r, g, float(r > 0.8), a)

image = bpy.data.images["YoYo_LeShare_X3_BaseColor"]
image.scale(1024, 1024)
image.filepath_raw = str(assets / "Textures/YoYo.png")
image.file_format = "PNG"
image.save()
bpy.ops.object.select_all(action="DESELECT")
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
reduce = obj.modifiers.new("World budget", "DECIMATE")
reduce.ratio = 0.46
bpy.ops.export_scene.fbx(
    filepath=str(assets / "Meshes/YoYo.fbx"), use_selection=True,
    axis_forward="-Z", axis_up="Y", bake_space_transform=True,
    colors_type="LINEAR", bake_anim=False, add_leaf_bones=False,
    path_mode="STRIP", apply_scale_options="FBX_SCALE_ALL",
)
