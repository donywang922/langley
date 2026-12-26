"""Create the six editable room sources, or export edited sources to Unity."""

import argparse
from math import cos, pi, radians, sin
from pathlib import Path
import struct
import sys
from tempfile import TemporaryDirectory

import bpy
import bmesh
from mathutils import Quaternion, Vector
import numpy as np

SOURCE = Path(__file__).resolve().parent
sys.path.insert(0, str(SOURCE))
from room_textures import apply_reference_textures, generate
from bed_cloth import SIMULATION, simulate_sheet

UNITY_PROJECT = SOURCE.parent / 'langley_vrc'
ASSETS = UNITY_PROJECT / 'Assets' / 'LangleyUnified' / 'Shared' / 'RoomModels'
TEXTURES = ASSETS / 'Textures'
MESHES = ASSETS / 'Meshes'
WIDTH, LENGTH, HEIGHT = 3.14, 3.64, 2.48
WINDOW = (.945, 2.715, .75, 2.08)
WINDOW_SILL_PROJECTION = .030
WINDOW_APRON_PROJECTION = .016
MONITOR_FOOT = SOURCE.parent / '参考图片' / '07_电脑桌与显示器' / '桌腿.stl'
FILES = {
    '房间': 'Room', '百叶窗': 'Blinds', '电脑桌': 'ComputerDesk',
    '缝纫桌': 'SewingDesk', '柜子': 'DrawerCabinet', '床': 'Bed',
}

WHITE, HICKORY, PINE, BED_WOOD, METAL, DARK, FABRIC, BLIND, STEEL = range(9)
PRINTED = 12
DESK_EDGE = 13


def rgba(hex_rgb):
    def linear(c):
        return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4
    return tuple(linear(int(hex_rgb[i:i+2], 16) / 255) for i in (0, 2, 4)) + (1,)


def material(name, tint, texture=None, roughness=.82):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = rgba(tint)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = mat.diffuse_color
    shader.inputs['Roughness'].default_value = roughness
    if texture:
        image = bpy.data.images.load(str(TEXTURES / (texture + '.png')), check_existing=True)
        image.pack()
        tex = mat.node_tree.nodes.new('ShaderNodeTexImage')
        tex.image = image
        tex.location = (-390, 180)
        mat.node_tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
    if texture in ('Carpet','Wall','BedSheet'):
        add_surface_normal(mat,texture)
    if name == 'LampDiffuser':
        shader.inputs['Emission Color'].default_value = rgba('fff1d6')
        shader.inputs['Emission Strength'].default_value = 1.3
    if name == 'WindowGlass':
        shader.inputs['Alpha'].default_value = .07
        mat.surface_render_method = 'DITHERED'
        mat.use_transparent_shadow = True
    return mat


def add_surface_normal(mat, texture):
    tree = mat.node_tree
    shader = tree.nodes.get('Principled BSDF')
    if shader.inputs['Normal'].is_linked:
        return
    normal = tree.nodes.new('ShaderNodeTexImage')
    normal.image = bpy.data.images.load(str(TEXTURES / (texture+'Normal.png')), check_existing=True)
    normal.image.colorspace_settings.name = 'Non-Color'
    normal.image.pack()
    normal.location = (-600,-120)
    bump = tree.nodes.new('ShaderNodeNormalMap')
    bump.inputs['Strength'].default_value = {'Carpet':.66,'Wall':.35,'BedSheet':.50}[texture]
    bump.location = (-345,-120)
    tree.links.new(normal.outputs['Color'],bump.inputs['Color'])
    tree.links.new(bump.outputs['Normal'],shader.inputs['Normal'])


class Geometry:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.uvs = []
        self.smooth = set()

    def add(self, vertices, faces, uv_points, tile, repeat=None, smooth=(), wood_band=None):
        offset = len(self.vertices)
        start = len(self.faces)
        self.vertices.extend(vertices)
        low = [min(p[i] for p in uv_points) for i in range(3)]
        high = [max(p[i] for p in uv_points) for i in range(3)]
        length_axis = max(range(3), key=lambda axis: high[axis]-low[axis])
        for face in faces:
            self.faces.append([offset + i for i in face])
            pts = [Vector(uv_points[i]) for i in face]
            normal = (pts[1] - pts[0]).cross(pts[2] - pts[0])
            major = max(range(3), key=lambda axis: abs(normal[axis]))
            u, v = [axis for axis in range(3) if axis != major]
            if (wood_band is not None or tile in (HICKORY, PINE, BED_WOOD)) and high[v]-low[v] > high[u]-low[u]:
                u, v = v, u
            if repeat:
                self.uvs.append([(p[u] / repeat, p[v] / repeat) for p in pts])
                continue
            coords = [((p[u]-low[u]) / max(.00001, high[u]-low[u]),
                       (p[v]-low[v]) / max(.00001, high[v]-low[v])) for p in pts]
            if wood_band is not None:
                band = 4 if major == length_axis else wood_band
                coords = [(.025+.95*a, (4-band+.12+.76*b)/5) for a,b in coords]
            elif tile is not None:
                row, col = divmod(tile, 4)
                coords = [((col + .06 + .88*a) / 4, (3-row + .06 + .88*b) / 4) for a,b in coords]
            self.uvs.append(coords)
        self.smooth.update(start + i for i in smooth)

    def box(self, x, y, z, width, depth, height, tile=WHITE, *, rotate=0, slant=0, repeat=None, wood_band=None):
        uv_points = [(i*width/2, j*depth/2, k*height/2) for i,j,k in
                     [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),
                      (-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
        angle = radians(rotate)
        tilt = radians(slant)
        vertices = []
        for a,b,c in uv_points:
            a,c = a*cos(tilt)+c*sin(tilt), -a*sin(tilt)+c*cos(tilt)
            vertices.append((x+a*cos(angle)-b*sin(angle), y+a*sin(angle)+b*cos(angle), z+c))
        faces = [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]
        self.add(vertices, faces, uv_points, tile, repeat, wood_band=wood_band)
        return self

    def vertical(self, x, y, profile, tile=WHITE, sides=16, seam_angle=-pi / 2):
        # Continuous cylindrical side UVs avoid box-projection seams down cylindrical legs.
        offset = len(self.vertices)
        start = len(self.faces)
        vertices = [(x + radius * cos(seam_angle + t * 2 * pi / sides),
                     y + radius * sin(seam_angle + t * 2 * pi / sides), z)
                    for radius, z in profile for t in range(sides)]
        self.vertices.extend(vertices)

        z_min = min(z for _, z in profile)
        z_max = max(z for _, z in profile)
        z_span = max(1e-5, z_max - z_min)

        def tile_uv(a, b):
            if tile is None:
                return (a, b)
            row, col = divmod(tile, 4)
            return ((col + .06 + .88 * a) / 4, (3 - row + .06 + .88 * b) / 4)

        for row in range(len(profile) - 1):
            v0 = (profile[row][1] - z_min) / z_span
            v1 = (profile[row + 1][1] - z_min) / z_span
            for i in range(sides):
                nxt = (i + 1) % sides
                a, b = row * sides + i, row * sides + nxt
                self.faces.append([offset + a, offset + b, offset + b + sides, offset + a + sides])
                u0 = i / sides
                u1 = (i + 1) / sides
                self.uvs.append([tile_uv(u0, v0), tile_uv(u1, v0), tile_uv(u1, v1), tile_uv(u0, v1)])
        self.smooth.update(range(start, len(self.faces)))

        # Bottom and top caps
        end = (len(profile) - 1) * sides
        for cap_indices, r_cap in ((tuple(reversed(range(sides))), max(1e-4, profile[0][0])),
                                   (tuple(range(end, end + sides)), max(1e-4, profile[-1][0]))):
            self.faces.append([offset + idx for idx in cap_indices])
            coords = [tile_uv(.5 + .5 * (vertices[idx][0] - x) / r_cap,
                              .5 + .5 * (vertices[idx][1] - y) / r_cap) for idx in cap_indices]
            self.uvs.append(coords)
        return self

    def round_box(self, x, y, width, depth, radius, profile, tile=WHITE):
        vertices = []
        for inset, z in profile:
            for i,(sx,sy) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1))):
                for j in range(4):
                    a = (i+j/3)*pi/2
                    vertices.append((x+sx*(width/2-radius)+(radius-inset)*cos(a),
                                     y+sy*(depth/2-radius)+(radius-inset)*sin(a),z))
        sides = 16
        faces = []
        for row in range(len(profile)-1):
            for i in range(sides):
                a,b = row*sides+i, row*sides+(i+1)%sides
                faces.append((a,b,b+sides,a+sides))
        smooth = range(len(faces))
        end = (len(profile)-1)*sides
        faces += [tuple(reversed(range(sides))), tuple(range(end,end+sides))]
        self.add(vertices, faces, vertices, tile, smooth=smooth)
        return self

    def object(self, name, mat):
        origin = [(min(p[i] for p in self.vertices) + max(p[i] for p in self.vertices)) / 2 for i in range(3)]
        vertices = [tuple(p[i]-origin[i] for i in range(3)) for p in self.vertices]
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], self.faces)
        mesh.update()
        uv = mesh.uv_layers.new(name='UVMap')
        for face, coords in zip(mesh.polygons, self.uvs):
            face.use_smooth = face.index in self.smooth
            for index, value in zip(face.loop_indices, coords):
                uv.data[index].uv = value
        mesh.materials.append(mat)
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.location = origin
        hard_surface(obj)
        return obj


def hard_surface(obj):
    # Split changes of profile, then weight the remaining shallow bevels by area.
    mesh = obj.data
    if not any(p.use_smooth for p in mesh.polygons):
        return
    mesh.set_sharp_from_angle(angle=radians(35))
    mod = obj.modifiers.new('Planar faces', 'WEIGHTED_NORMAL')
    mod.keep_sharp = True
    mod.weight = 75


def block(name, mat, *args, **kwargs):
    return Geometry().box(*args, **kwargs).object(name, mat)


def window_backdrop():
    surface = material('WindowNight', 'ffffff', 'WindowNight')
    nodes = surface.node_tree.nodes
    emission = nodes.new('ShaderNodeEmission')
    image = next(node for node in nodes if node.type == 'TEX_IMAGE')
    surface.node_tree.links.new(image.outputs['Color'], emission.inputs['Color'])
    surface.node_tree.links.new(emission.outputs[0], nodes.get('Material Output').inputs['Surface'])

    segments, heights, distance = 48, 18, 24
    y = (WINDOW[0]+WINDOW[1])/2
    z = 1.5
    backdrop = Geometry()
    uv = []
    for row in range(heights+1):
        v = row/heights
        pitch = radians(-53+95*v)
        for column in range(segments+1):
            u = column/segments
            heading = radians(-86+172*u)
            reach = distance*cos(pitch)
            backdrop.vertices.append((-.117-reach*cos(heading),y+reach*sin(heading),z+distance*sin(pitch)))
            uv.append((u,v))
    stride = segments+1
    for row in range(heights):
        for column in range(segments):
            corner = row*stride+column
            face = (corner,corner+1,corner+1+stride,corner+stride)
            backdrop.faces.append(face)
            backdrop.uvs.append([uv[i] for i in face])
    obj = backdrop.object('WindowBackdrop', surface)
    collection = bpy.data.collections.new('Window View')
    bpy.context.scene.collection.children.link(collection)
    collection.objects.link(obj)
    for owner in tuple(obj.users_collection):
        if owner != collection:
            owner.objects.unlink(obj)


def window_opening(atlas, wall, glass):
    y1,y2,z1,z2 = WINDOW
    vertices = [(x,y,z) for x in (-.11,0) for y in (0,y1,y2,LENGTH) for z in (0,z1,z2,HEIGHT)]

    def index(x, y, z):
        return 16*x+4*y+z

    faces = []
    for y in range(3):
        for z in range(3):
            if (y,z) == (1,1):
                continue
            for x in (0,1):
                face = (index(x,y,z),index(x,y+1,z),index(x,y+1,z+1),index(x,y,z+1))
                faces.append(face if x else face[::-1])

    for low, high, segments in ((0,3,range(3)),(1,2,(1,))):
        for a in segments:
            for y in (low,high):
                face = (index(0,y,a),index(1,y,a),index(1,y,a+1),index(0,y,a+1))
                reverse = (y == high) == (low == 0)
                faces.append(face[::-1] if reverse else face)
            for z in (low,high):
                face = (index(0,a,z),index(1,a,z),index(1,a+1,z),index(0,a+1,z))
                reverse = (z == low) == (low == 0)
                faces.append(face[::-1] if reverse else face)
    wall_mesh = Geometry()
    wall_mesh.add(vertices,faces,vertices,None,repeat=1.15)
    wall_mesh.object('WallWindow', wall)

    recess = Geometry()
    # Keep vinyl window frame rails back around the glass (x = -0.110..-0.072) and
    # resting cleanly above WindowSill (z1 + 0.030) so no sill top texels are buried.
    recess.box(-.091,(y1+y2)/2,z1+.047,.038,y2-y1-.006,.034)
    recess.box(-.091,(y1+y2)/2,z2-.017,.038,y2-y1-.006,.034)
    recess.box(-.096,(y1+y2)/2,(z1+.030+z2)/2,.019,.035,z2-z1-.097)
    recess.box(-.096,(y1+y2)/2,1.09,.019,y2-y1-.006,.034)
    recess.object('WindowFrame', atlas)
    block('WindowGlass', glass, -.104,(y1+y2)/2,(z1+.030+z2)/2,.003,y2-y1-.006,z2-z1-.08,None)


FLOOR_CONTACTS = (
    # (kind, cx, cy, hx_or_r, hy, depth, bowl_radius)
    # 4 BedFrame TARVA legs (0.070 x 0.070 m) — plush dip & tuft collar matching IMG_8382
    ('box', 1.552, 0.086, 0.035, 0.035, 0.0125, 0.095),
    ('box', 1.552, 2.106, 0.035, 0.035, 0.0125, 0.095),
    ('box', 3.082, 0.086, 0.035, 0.035, 0.0125, 0.095),
    ('box', 3.082, 2.106, 0.035, 0.035, 0.0125, 0.095),
    # 4 ComputerDesk ADILS legs (radius ~0.020 m) — plush dip matching IMG_8383
    ('circle', 0.136, 0.108, 0.020, 0.020, 0.0110, 0.075),
    ('circle', 0.136, 0.568, 0.020, 0.020, 0.0110, 0.075),
    ('circle', 1.394, 0.108, 0.020, 0.020, 0.0110, 0.075),
    ('circle', 1.394, 0.568, 0.020, 0.020, 0.0110, 0.075),
    # 4 SewingDesk OLOV legs (radius ~0.018 m) — plush dip matching IMG_8383
    ('circle', 0.0845, 1.595, 0.018, 0.018, 0.0105, 0.072),
    ('circle', 0.0845, 2.525, 0.018, 0.018, 0.0105, 0.072),
    ('circle', 0.3545, 1.595, 0.018, 0.018, 0.0105, 0.072),
    ('circle', 0.3545, 2.525, 0.018, 0.018, 0.0105, 0.072),
    # DrawerCabinet HELMER base
    ('box', 0.279, 0.298, 0.132, 0.220, 0.0080, 0.075),
)


def carpet_contact_sdf(x, y):
    best_d = 1e9
    best_depth = 0.0
    best_bowl = 0.08
    for kind, cx, cy, hx, hy, depth, bowl in FLOOR_CONTACTS:
        if kind == 'circle':
            d = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5 - hx
        else:
            dx = abs(x - cx) - hx
            dy = abs(y - cy) - hy
            d = (max(dx, 0.0) ** 2 + max(dy, 0.0) ** 2) ** 0.5 + min(max(dx, dy), 0.0)
        if d < best_d:
            best_d = d
            best_depth = depth
            best_bowl = bowl
    return best_d, best_depth, best_bowl


def carpet_floor(floor_mat):
    """Build CarpetFloor with locally refined plush indentation dimples & fuzzy leg collars."""
    bm = bmesh.new()
    nx, ny = 24, 28
    verts_grid = [[bm.verts.new((WIDTH * i / nx, LENGTH * j / ny, 0.0)) for i in range(nx + 1)] for j in range(ny + 1)]
    for j in range(ny):
        for i in range(nx):
            bm.faces.new((verts_grid[j][i], verts_grid[j][i + 1], verts_grid[j + 1][i + 1], verts_grid[j + 1][i]))

    # Adaptively refine near furniture footprints down to ~5-6 mm tuft scale right around each leg perimeter.
    for margin in (0.16, 0.095, 0.048, 0.024, 0.011):
        edges = set()
        for f in bm.faces:
            c = f.calc_center_median()
            d, _, _ = carpet_contact_sdf(c.x, c.y)
            if d < margin and (margin > 0.03 or d > -0.018):
                edges.update(f.edges)
        if edges:
            bmesh.ops.subdivide_edges(bm, edges=list(edges), cuts=1, use_grid_fill=True,
                                      quad_corner_type='STRAIGHT_CUT')

    # Displace top surface: readable concave bowl dipping around each leg + scalloped plush tuft rim
    # curling unevenly up around the leg base so the contact line reads soft/fuzzy (IMG_8382 / IMG_8383).
    for v in bm.verts:
        x, y = v.co.x, v.co.y
        d, depth, bowl = carpet_contact_sdf(x, y)
        if d < bowl:
            if d <= 0.0:
                z = -depth
            else:
                t = d / bowl
                s = 1.0 - t
                z = -depth * (s * s * (3.0 - 2.0 * s)) ** 1.05
            # Pronounced irregular plush tuft fibers wrapping up around the exact leg perimeter (d ~ 0..14 mm)
            collar = np.exp(-((d - 0.003) / 0.009) ** 2)
            tuft = (0.45 * sin(310.0 * x + 265.0 * y) +
                    0.35 * cos(470.0 * x - 390.0 * y) +
                    0.30 * sin(680.0 * x + 590.0 * y))
            z += collar * (0.0055 + 0.0042 * tuft)
            v.co.z = min(0.0030, z)

    # Add solid slab sides & bottom down to Z = -0.08 so CarpetFloor matches original closed thickness.
    top_faces = list(bm.faces)
    boundary_edges = [e for e in bm.edges if len(e.link_faces) == 1]
    res = bmesh.ops.extrude_edge_only(bm, edges=boundary_edges)
    ext_verts = [g for g in res['geom'] if isinstance(g, bmesh.types.BMVert)]
    for v in ext_verts:
        v.co.z = -0.08
    # Bottom cap closing the extruded perimeter
    ext_edges = [g for g in res['geom'] if isinstance(g, bmesh.types.BMEdge) and all(v in ext_verts for v in g.verts)]
    bmesh.ops.contextual_create(bm, geom=ext_edges)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    # Shift to center origin like Geometry.object()
    origin = Vector((WIDTH / 2, LENGTH / 2, -0.04))
    for v in bm.verts:
        v.co -= origin

    uv_layer = bm.loops.layers.uv.verify()
    top_set = set(top_faces)
    for f in bm.faces:
        f.smooth = f in top_set
        for l in f.loops:
            world = l.vert.co + origin
            if f in top_set or abs(f.normal.z) > 0.7:
                l[uv_layer].uv = (world.x / 0.38, world.y / 0.38)
            elif abs(f.normal.x) > abs(f.normal.y):
                l[uv_layer].uv = (world.y / 0.38, world.z / 0.38)
            else:
                l[uv_layer].uv = (world.x / 0.38, world.z / 0.38)

    mesh = bpy.data.meshes.new('CarpetFloor')
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(floor_mat)
    mesh.update()
    obj = bpy.data.objects.new('CarpetFloor', mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = origin
    return obj


ENTRIES = ((.175, 1.545, 2.035), (2.205, 3.115, 2.035))


def door_leaf(mesh, left, right, height, closet, hinge_right):
    # IMG_8346/8349/8352/8354. Recess, hardware and reveals estimated from photos.
    y = LENGTH - .003
    stile = .118 if closet else .139
    rings = [(0, 0, 0, .038), (0, 0, 0, .002), (.002, .002, .002, 0),
             (stile, .176, .141, 0), (stile+.011, .187, .152, .011)]
    vertices, faces = [], [(3, 2, 1, 0)]
    for side, bottom, top, depth in rings:
        n = len(vertices)
        x0, x1 = left+side, right-side
        z0, z1 = .010+bottom, height-.004-top
        vertices.extend(((x0, y+depth, z0), (x1, y+depth, z0),
                         (x1, y+depth, z1), (x0, y+depth, z1)))
        if n:
            for i in range(4):
                a, b = n+i, n+(i+1)%4
                faces.append((a-4, b-4, b, a))
    faces.append((n, n+1, n+2, n+3))
    mesh.add(vertices, faces, vertices, WHITE)

    sign = 1 if hinge_right else -1
    hinge = right+.001 if hinge_right else left-.001
    for h in (.21, .97, 1.76):
        mesh.vertical(hinge, y-.005, [(.005, h-.05), (.006, h-.048),
                                     (.006, h+.048), (.005, h+.05)], BLIND, 10)

    # Build the escutcheon and spindle normal to the door in local XY, then turn upright.
    x, h = (left+.066 if hinge_right else right-.066), .875
    start = len(mesh.vertices)
    # The neutral bright tile supplies chrome reflectance in Unity's DoorFinish.
    mesh.round_box(0, 0, .066, .066, .003, [(0, 0), (0, .008), (.0015, .010)], BLIND)
    for dz in (-.022, .022):
        mesh.vertical(0, dz, [(.004, .010), (.003, .012)], METAL, 10)
        mesh.box(0, dz, .0122, .004, .0009, .0006, DARK, rotate=28)
    mesh.vertical(0, 0, [(.015, .010), (.015, .015), (.011, .017), (.011, .055)], BLIND)
    mesh.round_box(.052*sign, 0, .128, .014, .003,
                   [(.001, .051), (0, .052), (0, .069), (.001, .070)], BLIND)
    mesh.vertices[start:] = [(x+u, y-w, h+v) for u, v, w in mesh.vertices[start:]]


def entry_doors(atlas):
    for a, b, z in ENTRIES:
        closet = a < 1
        casing, door = Geometry(), Geometry()
        for x, sign in ((a, -1), (b, 1)):
            outer = min(WIDTH, x+.0635*sign)
            casing.box((outer+x)/2, LENGTH-.010, z/2, abs(outer-x), .020, z)
            casing.box(x-.005*sign, LENGTH+.026, z/2, .010, .074, z)
        start, end = max(0, a-.080), min(WIDTH, b+.080)
        casing.box((start+end)/2, LENGTH-.012, z+.05715, end-start, .024, .1143)
        casing.box((a+b)/2, LENGTH+.026, z-.005, b-a-.020, .074, .010)
        # Overlap the solid wall and extend below the carpet. The reveals should
        # see a dark door stop at all angles, including beneath the threshold.
        casing.box((a+b)/2, LENGTH+.050, z/2, b-a+.040, .020, z+.040, DARK)
        casing.box((a+b)/2, LENGTH+.019, -.006, b-a, .054, .015, DARK)
        casing.object('ClosetCasing' if closet else 'EntryCasing', atlas)
        mid = (a+b)/2
        if closet:
            door_leaf(door, a+.013, mid-.002, z-.010, True, False)
        door_leaf(door, mid+.002 if closet else a+.013, b-.013, z-.010, closet, True)
        door.object('ClosetDoors' if closet else 'EntryDoor', atlas)


def update_doors():
    path = SOURCE / '房间.blend'
    bpy.ops.wm.open_mainfile(filepath=str(path))
    scene = bpy.data.scenes['Room']
    bpy.context.window.scene = scene
    original = {k: scene.objects[k] for k in ('ClosetDoors', 'EntryDoor', 'ClosetCasing', 'EntryCasing')}
    for name, obj in original.items():
        obj.name = name + '_previous'
    entry_doors(original['EntryDoor'].data.materials[0])
    bpy.context.view_layer.update()
    for name, obj in original.items():
        new = scene.objects[name]
        new.data.transform(obj.matrix_world.inverted() @ new.matrix_world)
        old = obj.data
        obj.data = new.data
        bpy.data.objects.remove(new, do_unlink=True)
        if old.users == 0:
            bpy.data.meshes.remove(old)
        obj.name = obj.data.name = name
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True)
    export_all({'房间': 'Room'})


def wall_controls(atlas):
    # IMG_8350/51 proportions, dimensions estimated in metres. Local Z points into the room.
    for switch, x, z in ((True, 2.04, 1.16), (False, 1.86, .294)):
        panel = Geometry()
        # Keep small corner radii through the broad bevel.
        for w, h, base, top, tile in [
            (.074, .119, 0, .002, WHITE),
            (.0335, .067, .006, .007, DARK),
            (.032, .0655, .007, .009, BLIND)]:
            panel.round_box(0, 0, w, h, .002, [(0, base), (.0006, top)], tile)
        bevel = Geometry().round_box(0, 0, .0728, .1178, .0014, [(0, .002), (0, .006)], WHITE)
        bevel.vertices[16:] = [(u*.83, v*.895, d) for u,v,d in bevel.vertices[16:]]
        panel.add(bevel.vertices, bevel.faces, bevel.vertices, WHITE)
        for v in (-.0476, .0476):
            panel.vertical(0,v,[(.0034,.006),(.003,.0068),(.0021,.0072)],METAL,12)
            panel.box(0,v,.0073,.00065,.0056,.0003,DARK,rotate=5)
        if switch:
            panel.round_box(0,0,.028,.061,.0016,[(0,.009),(0,.0094)],DARK)
            key = Geometry().round_box(0,0,.026,.059,.0014,[(0,-.005),(0,.004),(.0008,.005)],BLIND)
            key.vertices = [(x+u,LENGTH-.0095-d,z+v) for u,v,d in key.vertices]
            key.object('SwitchRocker',atlas)
        else:
            for v in (-.0185,.0185):
                for u,h in ((-.00635,.008),(.00635,.0066)):
                    panel.box(u,v+.004,.0093,.002,.0001+h,.00065,DARK)
                panel.vertical(0,v-.007,[(.00255,.009),(.00255,.0096)],DARK,12)
                panel.box(0,v-.0084,.0093,.0051,.0028,.0006,DARK)
        panel.vertices = [(x+u,LENGTH-d,z+v) for u,v,d in panel.vertices]
        panel.object('LightSwitch' if switch else 'WallOutlet',atlas)


def duvet_button(atlas):
    # Top headboard rail. A folded corner and contrasting cuff identify the blanket.
    key = Geometry()
    key.round_box(0,0,.068,.056,.009,[(0,0),(0,.005),(.002,.007)],WHITE)
    key.round_box(0,0,.061,.049,.007,[(0,.007),(0,.008)],DARK)
    key.round_box(0,0,.058,.046,.006,[(0,.008),(0,.010),(.0015,.0115)],10)
    key.round_box(0,.010,.032,.006,.0015,[(0,.0115),(.0003,.012)],PRINTED)
    for u in (-.011,0,.011):
        for v in (.0015,-.0085):
            if u > 0 and v < 0:
                continue
            key.round_box(u,v,.010,.009,.001,[(0,.0115),(.0003,.012)],PRINTED)
    fold = [(.006,-.0125,.012),(.0155,-.004,.012),(.006,-.004,.0125)]
    key.add(fold,[(0,1,2)],fold,9)
    key.vertices = [(2.74-u,.0995+d,.88+v) for u,v,d in key.vertices]
    key.object('DuvetButton',atlas)


def room(atlas):
    wall = material('Wall', 'ceccc7', 'Wall')
    floor = material('Carpet', '99958b', 'Carpet')
    ceiling = material('Ceiling', 'dedbd6', 'Ceiling')
    glass = material('WindowGlass', 'b3ccde', roughness=.18)
    mat = material('EntryMat', 'a4b7b3', 'EntryMat')
    lamp = material('LampDiffuser', 'f9efdf', roughness=.37)

    carpet_floor(floor)
    block('Ceiling', ceiling, WIDTH/2, LENGTH/2, HEIGHT+.045, WIDTH, LENGTH, .09, None, repeat=.95)
    block('WallDesk', wall, WIDTH/2, -.055, HEIGHT/2, WIDTH+.22, .11, HEIGHT, None, repeat=1.15)
    block('WallBed', wall, WIDTH+.055, LENGTH/2, HEIGHT/2, .11, LENGTH, HEIGHT, None, repeat=1.15)

    y1,y2,z1,_ = WINDOW
    window_opening(atlas,wall,glass)
    # Build WindowSill as a notched wooden stool: front nosing projects in front of WallWindow
    # (x = 0..WINDOW_SILL_PROJECTION) with side ears, while the recessed shelf (x = -0.11..0)
    # fits strictly inside the opening (y1..y2) so zero top-face texels are buried in the wall.
    sill = Geometry()
    sill.box(WINDOW_SILL_PROJECTION/2,(y1+y2)/2,z1+.015,WINDOW_SILL_PROJECTION,y2-y1+.12,.03)
    sill.box(-.036,(y1+y2)/2,z1+.015,.072,y2-y1,.03)
    sill.object('WindowSill', atlas)
    block('WindowApron', atlas, WINDOW_APRON_PROJECTION/2,(y1+y2)/2,z1-.030,WINDOW_APRON_PROJECTION,y2-y1+.07,.06)
    window_backdrop()

    entries = ENTRIES
    top = Geometry()
    for a,b,c in [(0,entries[0][0],0),(entries[0][1],entries[1][0],0),(entries[1][1],WIDTH,0),
                  (entries[0][0],entries[0][1],entries[0][2]),(entries[1][0],entries[1][1],entries[1][2])]:
        top.box((a+b)/2,LENGTH+.055,(HEIGHT+c)/2,b-a,.11,HEIGHT-c,None,repeat=1.15)
    top.object('WallEntry', wall)
    skirting = Geometry().box(WIDTH/2,.008,.046,WIDTH,.016,.092)
    skirting.box(.008,LENGTH/2,.046,.016,LENGTH,.092)
    skirting.box(WIDTH-.008,LENGTH/2,.046,.016,LENGTH,.092)
    for a,b in ((0,.112),(1.61,2.14)):
        skirting.box((a+b)/2,LENGTH-.008,.046,b-a,.016,.092)
    skirting.object('Baseboards', atlas)

    entry_doors(atlas)

    block('EntryMat', mat, 2.66,3.406,.007,.72,.36,.014,None)
    wall_controls(atlas)


    x,y = 1.54,1.79
    Geometry().vertical(x,y,[(.151,HEIGHT-.025),(.151,HEIGHT),(.140,HEIGHT+.002)],WHITE,32).object('LampMount',atlas)
    dome = [(.021,HEIGHT-.075),(.067,HEIGHT-.071),(.109,HEIGHT-.061),(.137,HEIGHT-.044),(.146,HEIGHT-.029),(.145,HEIGHT-.024)]
    Geometry().vertical(x,y,dome,None,32).object('CeilingLamp', lamp)
    clips = Geometry()
    for angle in (18,138,258):
        a = radians(angle)
        clips.box(x+.147*cos(a),y+.147*sin(a),HEIGHT-.035,.014,.029,.012,DARK,rotate=angle)
    clips.object('LampClips', atlas)
    smoke = Geometry().vertical(2.28,2.89,[(.043,HEIGHT-.047),(.056,HEIGHT-.040),
                                          (.060,HEIGHT-.027),(.061,HEIGHT)],WHITE,20)
    smoke.box(2.316,2.887,HEIGHT-.048,.006,.005,.002,DARK)
    smoke.object('SmokeDetector', atlas)


def blinds(atlas):
    y1,y2,z1,z2 = WINDOW
    mid = (y1+y2)/2
    width = y2-y1-.020
    mesh = Geometry().box(-.033,mid,z2-.036,.055,width,.055,BLIND)
    mesh.box(-.003,mid,z2-.032,.012,width+.016,.060,WHITE)
    mesh.box(-.024,mid,z1+.073,.045,width,.021,BLIND)
    first_slat = z1 + .105
    last_slat = z2 - .082
    count = round((last_slat-first_slat)/.039) + 1
    for i in range(count):
        z = first_slat + (last_slat-first_slat)*i/(count-1)
        mesh.box(-.030,mid,z,.0508,width-.006,.0032,BLIND,slant=-46)
    for yy in (y1+.165,mid,y2-.165):
        mesh.vertical(-.015,yy,[(.0012,z1+.075),(.0012,z2-.060)],WHITE,5)
        mesh.vertical(-.049,yy,[(.0012,z1+.075),(.0012,z2-.060)],WHITE,5)
    mesh.vertical(.003,y1+.104,[(.0014,z1+.104),(.0014,z2-.062)],WHITE,6)
    mesh.vertical(.003,y1+.104,[(.004,z1+.077),(.006,z1+.082),(.006,z1+.111)],WHITE,8)
    mesh.object('Blinds', atlas)


def monitor_foot_geometry():
    data = MONITOR_FOOT.read_bytes()
    count, = struct.unpack_from('<I', data, 80)
    triangles = struct.iter_unpack('<12fH', data[84:])
    vertices = {}
    faces = []
    for triangle in triangles:
        corners = (triangle[3:6], triangle[6:9], triangle[9:12])
        faces.append(tuple(vertices.setdefault(corner, len(vertices)) for corner in corners))
    if len(faces) != count:
        raise ValueError(f'Invalid binary STL triangle count in {MONITOR_FOOT.name}')
    return list(vertices), faces


def lagkapten_top(geom, x, y, z_top, width, depth, thickness):
    """Hard-edged LAGKAPTEN tabletop with 1 mm PVC micro-chamfer and hairline edge-banding UVs."""
    x0, x1 = x - width / 2, x + width / 2
    y0, y1 = y - depth / 2, y + depth / 2
    z0, z1 = z_top - thickness, z_top
    c, w = .0010, .0135
    xo = [x0, x0 + width / 3, x0 + 2 * width / 3, x1]
    xc = [x0 + c, x0 + width / 3, x0 + 2 * width / 3, x1 - c]
    xi = [x0 + c + w, x0 + width / 3, x0 + 2 * width / 3, x1 - c - w]

    def tile_uv(tile, a, b):
        row, col = divmod(tile, 4)
        return ((col + .06 + .88 * a) / 4, (3 - row + .06 + .88 * b) / 4)

    def band_uv(band, a, t):
        b = band * .25 + .03 + .19 * t
        return tile_uv(DESK_EDGE, a, b)

    def quad(p0, p1, p2, p3, uvs):
        base = len(geom.vertices)
        geom.vertices.extend((p0, p1, p2, p3))
        geom.faces.append([base, base + 1, base + 2, base + 3])
        geom.uvs.append(uvs)

    w_uv = [tile_uv(WHITE, 0, 0), tile_uv(WHITE, 1, 0), tile_uv(WHITE, 1, 1), tile_uv(WHITE, 0, 1)]

    for i in range(3):
        # Inner flat desktop (+Z, Tile 0 WHITE)
        quad((xi[i], y0 + c + w, z1), (xi[i + 1], y0 + c + w, z1),
             (xi[i + 1], y1 - c - w, z1), (xi[i], y1 - c - w, z1), w_uv)
        # Bottom face (-Z, Tile 0 WHITE)
        quad((xo[i + 1], y0, z0), (xo[i], y0, z0),
             (xo[i], y1, z0), (xo[i + 1], y1, z0), w_uv)

        # Front edge (y = y1): 3 unique non-repeating bands (i=0 right->band 2, i=1 mid->band 1, i=2 left->band 0)
        f_band = 2 - i
        quad((xi[i], y1 - c - w, z1), (xi[i + 1], y1 - c - w, z1),
             (xc[i + 1], y1 - c, z1), (xc[i], y1 - c, z1),
             [band_uv(f_band, 0, 1), band_uv(f_band, 1, 1), band_uv(f_band, 1, .16), band_uv(f_band, 0, .16)])
        quad((xc[i], y1 - c, z1), (xc[i + 1], y1 - c, z1),
             (xo[i + 1], y1, z1 - c), (xo[i], y1, z1 - c),
             [band_uv(f_band, 0, .16), band_uv(f_band, 1, .16), band_uv(f_band, 1, 0), band_uv(f_band, 0, 0)])
        quad((xo[i], y1, z1 - c), (xo[i + 1], y1, z1 - c),
             (xo[i + 1], y1, z0), (xo[i], y1, z0), w_uv)

        # Back edge (y = y0): Band 3 clean factory hairline seam
        quad((xc[i], y0 + c, z1), (xc[i + 1], y0 + c, z1),
             (xi[i + 1], y0 + c + w, z1), (xi[i], y0 + c + w, z1),
             [band_uv(3, 0, .16), band_uv(3, 1, .16), band_uv(3, 1, 1), band_uv(3, 0, 1)])
        quad((xo[i], y0, z1 - c), (xo[i + 1], y0, z1 - c),
             (xc[i + 1], y0 + c, z1), (xc[i], y0 + c, z1),
             [band_uv(3, 0, 0), band_uv(3, 1, 0), band_uv(3, 1, .16), band_uv(3, 0, .16)])
        quad((xo[i + 1], y0, z1 - c), (xo[i], y0, z1 - c),
             (xo[i], y0, z0), (xo[i + 1], y0, z0), w_uv)

    # Left edge (x = x1, near bed): Band 3 clean factory hairline seam
    quad((x1 - c - w, y0 + c + w, z1), (x1 - c, y0 + c, z1),
         (x1 - c, y1 - c, z1), (x1 - c - w, y1 - c - w, z1),
         [band_uv(3, 0, 1), band_uv(3, 0, .16), band_uv(3, 1, .16), band_uv(3, 1, 1)])
    quad((x1 - c, y0 + c, z1), (x1, y0, z1 - c),
         (x1, y1, z1 - c), (x1 - c, y1 - c, z1),
         [band_uv(3, 0, .16), band_uv(3, 0, 0), band_uv(3, 1, 0), band_uv(3, 1, .16)])
    quad((x1, y0, z0), (x1, y1, z0), (x1, y1, z1 - c), (x1, y0, z1 - c), w_uv)

    # Right edge (x = x0, near window): Band 3 clean factory hairline seam
    quad((x0 + c, y0 + c, z1), (x0 + c + w, y0 + c + w, z1),
         (x0 + c + w, y1 - c - w, z1), (x0 + c, y1 - c, z1),
         [band_uv(3, 0, .16), band_uv(3, 0, 1), band_uv(3, 1, 1), band_uv(3, 1, .16)])
    quad((x0, y0, z1 - c), (x0 + c, y0 + c, z1),
         (x0 + c, y1 - c, z1), (x0, y1, z1 - c),
         [band_uv(3, 0, 0), band_uv(3, 0, .16), band_uv(3, 1, .16), band_uv(3, 1, 0)])
    quad((x0, y1, z0), (x0, y0, z0), (x0, y0, z1 - c), (x0, y1, z1 - c), w_uv)
    return geom


def computer_desk(atlas):
    x,y,z = .765,.338,.730
    desk_width = 1.410
    # IKEA LAGKAPTEN tabletop: hard-edged 34 mm board with 1 mm micro-chamfer
    # and PVC edge-banding hairline seam / wear detail along the perimeter.
    desk = lagkapten_top(Geometry(), x, y, z, desk_width, .610, .034)
    for xx in (x-.629,x+.629):
        for yy in (y-.230,y+.230):
            desk.vertical(xx,yy,[(.017,-.015),(.017,0),(.0205,.013),(.0205,z-.033)],WHITE,24)
    desk.object('ComputerDesk', atlas)

    # From the chair, the left edge is at larger room X, next to the bed.
    ry, riser_width = .186, 1.219
    left_edge = x + desk_width/2
    rx = left_edge-riser_width/2
    underside = z + .080
    riser = Geometry().round_box(rx,ry,riser_width,.267,.004,
                                 [(.001,underside),(0,underside+.001),(0,underside+.018),(.001,underside+.019)],HICKORY)
    foot, faces = monitor_foot_geometry()
    for xx in (left_edge-.015, rx, rx-riser_width/2+.045):
        # The rail with screw holes mounts to the shelf. The feet point down.
        vertices = [(xx+(b-15)*.001,ry+a*.001,underside-c*.001) for a,b,c in foot]
        riser.add(vertices, faces, foot, PRINTED)
    riser.object('MonitorRiser', atlas)


def sewing_desk(atlas):
    depth = .406
    x = WINDOW_APRON_PROJECTION + .0005 + depth/2
    y,z = 2.060, WINDOW[2]
    desk = Geometry().round_box(x,y,depth,1.524,.006,[(.002,z-.019),(0,z-.017),(0,z-.002),(.002,z)],PINE)
    for xx in (x-.135,x+.135):
        for yy in (y-.465,y+.465):
            desk.vertical(xx,yy,[(.015,-.015),(.015,0),(.018,.016),(.018,.275),(.024,.282),(.024,z-.017)],WHITE,24,seam_angle=pi)
    desk.object('SewingDesk', atlas)


def cabinet(atlas):
    x,y = .279,.298
    mesh = Geometry()
    for xx in (x-.132,x+.132):
        mesh.box(xx,y,.296,.016,.440,.608)
    mesh.box(x,y,.595,.280,.440,.018)
    mesh.box(x,y,.005,.248,.427,.024)
    mesh.box(x,y-.213,.295,.248,.014,.588)
    for i in range(6):
        h = .059+i*.095
        mesh.box(x,y+.211,h,.246,.017,.091)
        for xx in (x-.037,x+.037):
            mesh.box(xx,y+.226,h,.007,.022,.006,STEEL)
        mesh.box(x,y+.238,h,.081,.007,.006,STEEL)
    mesh.object('DrawerCabinet', atlas)


def bed(atlas):
    duvet_button(atlas)
    x,y = 2.317,1.096
    pine = material('BedPine', 'c6a26d', 'BedPine', .69)
    cloth = material('BedSheet', 'd3d1c9', 'BedSheet', .94)
    mesh = Geometry()
    for side, xx in enumerate((x-.765,x+.765)):
        for yy,h in ((y-1.01,.920),(y+1.01,.320)):
            mesh.box(xx,yy,(h-.015)/2,.070,.070,h+.015,wood_band=side+2)
        mesh.box(xx,y,.245,.037,1.947,.142,wood_band=side)
        mesh.box(xx+(x-xx)*.045,y,.222,.041,1.945,.035,wood_band=side+2)
    for r,h in ((-1.01,.249),(1.01,.249)):
        mesh.box(x,y+r,h,1.461,.044,.142,wood_band=3)
    for band,(z,h) in enumerate(((.495,.065),(.646,.070),(.763,.070),(.880,.073))):
        mesh.box(x,y-1.01,z,1.460,.027,h,wood_band=3-band)
    mesh.box(x,y-1.01,.686,.028,.021,.318,wood_band=2)
    for i in range(16):
        yy = y-.950+i*.1265
        mesh.box(x,yy,.254,1.474,.056,.013,wood_band=i%4)
    frame = mesh.object('BedFrame', pine)
    mattress = Geometry().round_box(x,y,1.520,2.020,.068,
        [(.022,.259),(0,.281),(0,.472),(.021,.494)],FABRIC).object('Mattress',atlas)
    simulate_sheet(bpy.context.scene,frame,mattress,cloth)


def rebuild_bed_sheet():
    path = SOURCE/'床.blend'
    bpy.ops.wm.open_mainfile(filepath=str(path))
    scene = bpy.data.scenes['Bed']
    bpy.context.window.scene = scene
    previous = bpy.data.scenes.get(SIMULATION)
    if previous is not None:
        for obj in tuple(previous.objects):
            if len(obj.users_scene) == 1:
                bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.scenes.remove(previous)

    old = scene.objects['BedSheet']
    material = old.data.materials[0]
    bpy.data.objects.remove(old,do_unlink=True)
    sheet = simulate_sheet(scene,scene.objects['BedFrame'],scene.objects['Mattress'],material)
    if len(sheet.material_slots) != 1 or sheet.data.uv_layers.active is None:
        raise ValueError('The simulated sheet needs one material and a surface UV map')
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
    export_all({'床':'Bed'})


def create_all():
    generate(TEXTURES)
    apply_reference_textures(TEXTURES, SOURCE.parent, read_texture)
    for (name, group), build in zip(FILES.items(), (room, blinds, computer_desk, sewing_desk, cabinet, bed)):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.preferences.filepaths.save_version = 0
        scene = bpy.context.scene
        scene.name = group
        scene.unit_settings.system = 'METRIC'
        scene.unit_settings.length_unit = 'METERS'
        atlas = material('JoineryAtlas', 'dedcd6', 'JoineryAtlas', .67)
        build(atlas)
        for screen in bpy.data.screens:
            for area in screen.areas:
                if area.type == 'VIEW_3D':
                    space = area.spaces.active
                    space.region_3d.view_location = Vector((1.55,1.8,.65))
                    space.region_3d.view_distance = 5.4 if group == 'Room' else 3.8
                    space.region_3d.view_rotation = Quaternion((.808,.407,.194,.380)).normalized()
                    space.shading.color_type = 'TEXTURE'
        bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / (name + '.blend')), compress=True)


def read_texture(path):
    image = bpy.data.images.load(str(path), check_existing=False)
    try:
        width, height = image.size
        data = np.empty(len(image.pixels), dtype=np.float32)
        image.pixels.foreach_get(data)
        # Blender reads byte images bottom-up and converts channel bytes to floats.
        return np.rint(data.reshape(height,width,-1)[::-1,:,:3]*255)
    finally:
        bpy.data.images.remove(image)


def refresh_textures():
    apply_reference_textures(TEXTURES, SOURCE.parent, read_texture)
    for name in FILES:
        path = SOURCE / (name + '.blend')
        bpy.ops.wm.open_mainfile(filepath=str(path))
        updated = []
        for filename in ('JoineryAtlas.png','BedPine.png','WindowNight.png','BedSheet.png','BedSheetNormal.png',
                         'Carpet.png','CarpetNormal.png','Wall.png','WallNormal.png','Ceiling.png'):
            image = bpy.data.images.get(filename)
            if image is None:
                continue
            if image.packed_file is not None:
                image.unpack(method='REMOVE')
            image.filepath = bpy.path.relpath(str(TEXTURES / filename))
            image.reload()
            image.pack()
            updated.append(filename)
        if updated:
            bpy.context.preferences.filepaths.save_version = 0
            bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True)
            print(f'{name}: refreshed {", ".join(updated)}', flush=True)


def export_all(files=FILES):
    MESHES.mkdir(parents=True, exist_ok=True)
    triangles = 0
    with TemporaryDirectory(prefix='langley-fbx-', dir=UNITY_PROJECT) as stage:
        stage = Path(stage)
        for name,group in files.items():
            bpy.ops.wm.open_mainfile(filepath=str(SOURCE / (name + '.blend')))
            scene = bpy.data.scenes.get(group)
            if scene is not None:
                bpy.context.window.scene = scene
            objects = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
            if not objects:
                raise ValueError(f'{name} contains no meshes')
            bpy.ops.object.select_all(action='DESELECT')
            depsgraph = bpy.context.evaluated_depsgraph_get()
            count = 0
            for obj in objects:
                evaluated = obj.evaluated_get(depsgraph)
                if len(evaluated.material_slots) != 1 or evaluated.material_slots[0].material is None:
                    raise ValueError(f'{name}/{obj.name} needs one material')
                if not evaluated.data.uv_layers:
                    raise ValueError(f'{name}/{obj.name} needs a surface UV map')
                evaluated.data.calc_loop_triangles()
                count += len(evaluated.data.loop_triangles)
                obj.select_set(True)
            triangles += count
            print(f'{group}: {len(objects)} meshes, {count} triangles', flush=True)
            bpy.ops.export_scene.fbx(filepath=str(stage / (group + '.fbx')), use_selection=True,
                                     object_types={'MESH'}, bake_anim=False, use_mesh_modifiers=True,
                                     axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                                     apply_unit_scale=True, path_mode='STRIP')
        for file in stage.glob('*.fbx'):
            file.replace(MESHES / file.name)
    print(f'Total: {triangles} triangles', flush=True)


def update_floor_and_legs():
    """Update CarpetFloor plush indentations, cylindrical desk legs, cabinet/bed foot seating, and bed sheet."""
    def replace_object(blend_name, scene_name, obj_name, builder):
        path = SOURCE / (blend_name + '.blend')
        bpy.ops.wm.open_mainfile(filepath=str(path))
        scene = bpy.data.scenes[scene_name]
        bpy.context.window.scene = scene
        old = scene.objects[obj_name]
        mat = old.data.materials[0]
        bpy.data.objects.remove(old, do_unlink=True)
        builder(mat)
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True)

    # 1. Room CarpetFloor with plush indentations
    replace_object('房间', 'Room', 'CarpetFloor', lambda mat: carpet_floor(mat))

    # 2. ComputerDesk with hard-edged LAGKAPTEN tabletop, micro-chamfer & edge-banding UVs (preserving MonitorRiser)
    def build_cdesk(mat):
        x, y, z = .765, .338, .730
        desk = lagkapten_top(Geometry(), x, y, z, 1.410, .610, .034)
        for xx in (x - .629, x + .629):
            for yy in (y - .230, y + .230):
                desk.vertical(xx, yy, [(.017, -.015), (.017, 0), (.0205, .013), (.0205, z - .033)], WHITE, 24)
        desk.object('ComputerDesk', mat)
    replace_object('电脑桌', 'ComputerDesk', 'ComputerDesk', build_cdesk)

    # 3. SewingDesk with smooth 24-side cylindrical legs & continuous UVs
    replace_object('缝纫桌', 'SewingDesk', 'SewingDesk', sewing_desk)

    # 4. DrawerCabinet seated into carpet
    replace_object('柜子', 'DrawerCabinet', 'DrawerCabinet', cabinet)

    # 5. BedFrame legs seated down to -0.015 m (keep existing BedSheet without re-simulating)
    path = SOURCE / '床.blend'
    bpy.ops.wm.open_mainfile(filepath=str(path))
    scene = bpy.data.scenes['Bed']
    bpy.context.window.scene = scene
    frame = scene.objects['BedFrame']
    for v in frame.data.vertices:
        world = frame.matrix_world @ v.co
        if world.z < 0.01:
            world.z = -0.015
            v.co = frame.matrix_world.inverted() @ world
    frame.data.update()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(path), compress=True)
    export_all()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    options = parser.add_mutually_exclusive_group()
    options.add_argument('--create', action='store_true', help='Regenerate the six initial .blend sources')
    options.add_argument('--refresh-textures', action='store_true', help='Update the supplied surfaces and packed images')
    options.add_argument('--simulate-bed', action='store_true', help='Bake and export the rectangular bed sheet')
    options.add_argument('--update-contacts', action='store_true', help='Update plush carpet dimples, smooth desk legs, and bed sheet')
    options.add_argument('--update-doors', action='store_true', help='Rebuild the entry and closet in Room only')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    if args.refresh_textures:
        refresh_textures()
    elif args.simulate_bed:
        rebuild_bed_sheet()
    elif args.update_doors:
        update_doors()
    elif args.update_contacts:
        update_floor_and_legs()
    else:
        if args.create:
            create_all()
        export_all()
