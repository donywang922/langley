"""Export the desk arrangement without modifying the individual prop sources."""
from pathlib import Path
from math import radians
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Matrix

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from export_props import arrange
from export_marker import export_marker
from desk_parts import articulate
from desk_shadows import bake_shadows
from build_room import ASSETS, MESHES, hard_surface

OUT = ASSETS / "Textures"
TOP = .730
SHELF = .829
PAD = TOP + .0032


def bitmap(name, pixels):
    h, w = pixels.shape[:2]
    im = bpy.data.images.new(name, width=w, height=h, alpha=False)
    im.pixels.foreach_set(pixels.astype('f').ravel())
    im.filepath_raw = str(OUT / (name + '.png'))
    im.file_format = 'PNG'
    im.save()


def export_part(source, name, pos, angle=180, pitch=0):
    with bpy.data.libraries.load(str(HERE / '房间设备' / (source + '.blend'))) as (data, dest):
        dest.objects = data.objects
    obj, = [o for o in dest.objects if o.type == 'MESH']
    for index, mat in enumerate(list(obj.data.materials)):
        label = name + ('Screen' if index else '')
        image = next(n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image)
        if not image.packed_file:
            raise ValueError(f'Missing packed image on {source}')
        if name == 'Huntsman':
            # Separate the translucent legends from the photographed pink
            # under-key spill. The metal deck is not an emissive surface.
            w, h = image.size
            pix = np.empty(w*h*4, 'f')
            image.pixels.foreach_get(pix)
            pix = pix.reshape(h, w, 4)
            assert (w, h) == (2048, 2048)
            mask = np.zeros((1024,1024,4), 'f')
            ink = np.clip((pix[:,:,0]-pix[:,:,1])*1.65, 0, 1)
            ink[:1390] = 0
            coverage = ink.reshape(1024,2,1024,2).mean((1,3))
            mask[:,:,0] = coverage**.78
            mask[:,:,3] = 1
            pink = pix[:,:,0] > pix[:,:,1] * 1.35
            pix[pink,:3] = pix[pink,1:2] * .8
            bitmap(label, pix)
            # The green channel carries the always-on white indicators.
            for x in (.705,.742,.778):
                mask[505:510,round(x*1024)-2:round(x*1024)+2,1] = 1
            bitmap('HuntsmanLED', mask)
        else:
            (OUT / (label + '.png')).write_bytes(image.packed_file.data)
        mat.name = label
        mesh = obj.data.copy()
        if name == 'Strix':
            # Several sheet-metal panels in the source are single-sided, with
            # normals facing the internals. Give them an inner and outer face.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            sheets = [f for f in bm.faces if any(e.is_boundary for e in f.edges)]
            copies = bmesh.ops.duplicate(bm, geom=sheets)['geom']
            bmesh.ops.reverse_faces(bm, faces=[f for f in copies if isinstance(f, bmesh.types.BMFace)])
            bm.to_mesh(mesh)
            bm.free()
        if len(mesh.materials) > 1:
            # Panels have their own UV layout. Keep each as a separate one-slot mesh.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index != index],context='FACES')
            for f in bm.faces:
                f.material_index = 0
            bm.to_mesh(mesh)
            bm.free()
        mesh.materials.clear()
        mesh.materials.append(mat)
        transform = Matrix.Rotation(radians(angle),4,'Z') @ Matrix.Rotation(radians(pitch),4,'X')
        mesh.transform(transform @ obj.matrix_world)
        part = bpy.data.objects.new(label, mesh)
        bpy.context.collection.objects.link(part)
        part.location = pos
        print(label, [tuple(round(float(c),4) for c in a) for a in (np.min([v.co for v in mesh.vertices],0)+pos,np.max([v.co for v in mesh.vertices],0)+pos)])


bpy.ops.wm.read_factory_settings(use_empty=True)
export_part('显示器_ASUS TUF VG279Q3A','VG279Q3A',(1.131,.184,SHELF),183)
export_part('显示器_Acer SA240Y','SA240Y',(.548,.181,SHELF),174)
export_part('主机_ASUS ROG Strix G16CH','Strix',(.155,.284,TOP))
export_part('键盘_Razer Huntsman V3 Pro','Huntsman',(1.042,.498,TOP))
export_part('鼠标垫_樱花玻璃','Sakura',(.58,.437,TOP))
export_part('鼠标_Razer DeathAdder V3','DeathAdder',(.689,.495,PAD),164)
export_part('数位板_Wacom Intuos S','Intuos',(1.209,.236,TOP))
export_part('轨迹球_Kensington SlimBlade Pro','SlimBlade',(.988,.234,TOP))
# Front edge rests on the back of the glass pad. Back feet rest on the desk.
export_part('MIDI键盘_Arturia MiniLab 3','MiniLab',(.581,.172,TOP+.00204),180,-1.07)
export_part('耳机_Logitech G432','G432',(.473,.456,PAD),270)
for device in ('Intuos', 'SlimBlade', 'MiniLab'):
    articulate(bpy.data.objects[device])
arrange(OUT, bitmap)
for obj in bpy.context.scene.objects:
    if obj.name in {'P_Brother', 'P_Meter', 'P_Carton', 'P_Dell', 'P_Infrared',
                    'P_ThreadBin', 'P_Crimper', 'P_Boom', 'SlimBlade'}:
        hard_surface(obj)
bake_shadows(bitmap)
bpy.context.view_layer.update()
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=str(MESHES/'DeskDevices.fbx'), use_selection=True,
                         object_types={'MESH'}, bake_anim=False, use_mesh_modifiers=True,
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                         apply_unit_scale=True, use_triangles=True, path_mode='STRIP')
export_marker(MESHES, bitmap)
