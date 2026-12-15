"""Export the desk arrangement without modifying the individual prop sources."""
from pathlib import Path
from math import radians, pi, sin, cos
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from build_room import ASSETS, Geometry, MESHES, rgba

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
            # Desaturate the photographed pink backlight with the monitor asleep.
            w, h = image.size
            pix = np.empty(w*h*4, 'f')
            image.pixels.foreach_get(pix)
            pix = pix.reshape(h, w, 4)
            pink = pix[:,:,0] > pix[:,:,1] * 1.35
            pix[pink,:3] = pix[pink,1:2] * .8
            bitmap(label, pix)
            # White lock indicators inside the small display above the cursor keys.
            mask = np.zeros((1024,1024,4))
            mask[:,:,3] = 1
            for x in (.705,.742,.778):
                mask[504:511,round(x*1024)-3:round(x*1024)+3,:3] = 1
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


def gamepad():
    # G7 SE study from IMG_8330-33 and 8337. Cross sections in mm.
    g = Geometry()
    colors = ['e8e8e5','c9cccb','8c9593','393d40','59bbaf','e35c57','5599c6','efbe50',
              '7fb758','fafafa','111217','ffffff']
    atlas = np.ones((128,128,4))
    mask = np.zeros_like(atlas)
    mask[:,:,3] = 1
    for i, color in enumerate(colors):
        y, x = 3-i//4, i%4
        atlas[y*32:y*32+32,x*32:x*32+32] = rgba(color)
        if i == 11:
            mask[y*32:y*32+32,x*32:x*32+32,:3] = 1
    bitmap('GameSir', atlas)
    bitmap('GameSirLED', mask)
    profile = [(0,-16,42,10,42),(19,-17,43,10,42),(30,-19,44,9,42),
               (39,-26,44,6,42),(47,-42,43,2,42),(54,-50,41,0,42),
               (60,-51,38,0,41),(65,-48,33,1,39),(69,-43,24,3,35),
               (72,-35,9,6,30),(74,-26,-7,11,24),(74.5,-20,-15,15,19)]
    sections = [(-x,*rest) for x,*rest in profile[:0:-1]] + profile
    # Rings follow the grips with a rounded rectangular cross-section.
    verts, faces = [], []
    n = 24
    for j,(x,lo,hi,base,top) in enumerate(sections):
        for i in range(n):
            a = i*2*pi/n
            def curve(v):
                return np.sign(v)*abs(v)**.56
            y = curve(cos(a))
            z = curve(sin(a))
            verts.append((x, (hi+lo+y*(hi-lo))*.5, (top+base+z*(top-base))*.5))
            if j:
                k = (j-1)*n
                u, v = k+i, k+(i+1)%n
                faces.append((u,v,v+n,u+n))
    faces += [tuple(reversed(range(n))),tuple(range(len(verts)-n,len(verts)))]
    g.add(verts,faces,verts,0,smooth=range(len(faces)))
    for x,y in [(-45,19),(21,-2)]:
        g.vertical(x,y,[(11.5,37),(11.5,42),(10.6,43)],4,24)
        g.vertical(x,y,[(9.8,42),(9,44),(5,47),(5,51),(9,52),(9,55),(8,56)],2,24)
    for x,y,t in [(47,8,8),(57,18,5),(37,18,6),(47,28,7)]:
        g.vertical(x,y,[(5.5,38),(5.5,42),(5,42.5)],2,18)
        g.vertical(x,y,[(5,42.5),(5,44),(4.5,45)],9,18)
        g.vertical(x,y,[(1.55,45),(1.55,45.15)],t,10)
    for w,d in ((19,6),(6,19)):
        g.box(-22,-1,42,w,d,5,1)
    for x in (-17,17):
        g.vertical(x,20,[(3.8,41),(3.8,43)],1,16)
    g.vertical(0,23,[(6.5,41),(6.5,43)],10,24)
    for a in (-42,42):
        start = len(g.vertices)
        g.box(0,0,43.1,1.6,12,.25,0)
        for i in range(start,len(g.vertices)):
            g.vertices[i] = Matrix.Rotation(radians(a),3,'Z') @ Vector(g.vertices[i]) + Vector((0,23,0))
    g.box(0,34,42,5,2.2,2,11)
    g.box(0,46,25,10,12,6,1)
    for x in (-44,44):
        g.round_box(x,41,30,11,3,[(1,14),(0,16),(0,31),(1,33)],1)
    # USB lead turns just over the front edge, then climbs beside the tower.
    points = [Vector(v) for v in [(0,49,25),(0,64,23),(0,74,13),(-4,79,1),
              (-18,82,-6),(-66,80,-9),(-95,78,-6),(-109,73,0),(-115,56,11),
              (-115,20,18),(-115,-55,30),(-113,-127,104),(-124,-162,278),
              (-121,-165,451),(-105,-158,508),(-88,-153,530),(-67,-151,536),
              (-51,-148,528),(-47,-148,497)]]
    tube, quads = [], []
    axis = Vector((1,0,0))
    for k,p in enumerate(points):
        along = (points[min(k+1,len(points)-1)]-points[max(k-1,0)]).normalized()
        side = along.cross(axis).normalized()
        axis = side.cross(along).normalized()
        for j in range(8):
            angle = j*pi/4
            tube.append(tuple(p + 1.85*(axis*cos(angle)+side*sin(angle))))
            if k:
                a, b = 8*(k-1)+j, 8*(k-1)+(j+1)%8
                quads.append((a,b,b+8,a+8))
    g.add(tube,quads,tube,1,smooth=range(len(quads)))
    g.box(-47,-148,504,13,7,18,0)
    g.vertices = [tuple(c*.001 for c in v) for v in g.vertices]
    pad = g.object('GameSir', bpy.data.materials.new('GameSir'))
    pad.location += Vector((.156,.574,TOP))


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
gamepad()
bpy.context.view_layer.update()
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=str(MESHES/'DeskDevices.fbx'), use_selection=True,
                         object_types={'MESH'}, bake_anim=False, use_mesh_modifiers=True,
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                         apply_unit_scale=True, use_triangles=True, path_mode='STRIP')
