"""Split connected islands in the measured source meshes, retaining UVs and materials."""
import bpy
import bmesh
from mathutils import Vector


def articulate(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    remaining = set(bm.verts)
    groups = {}
    while remaining:
        stack = [remaining.pop()]
        verts = []
        while stack:
            v = stack.pop()
            verts.append(v)
            for edge in v.link_edges:
                w = edge.other_vert(v)
                if w in remaining:
                    remaining.remove(w)
                    stack.append(w)
        lo, hi = [Vector(f(v.co[i] for v in verts) for i in range(3)) for f in (min, max)]
        x, y, z = (hi + lo) * 500
        width, depth, height = (hi - lo) * 1000
        if obj.name == 'Intuos' and y < -72:
            # The barrel and its rocker move. Leave the USB socket, side
            # buttons and individual end faces of the strap on the tablet.
            if width > 100 or (x < -10 and z > 8 and width > 8):
                groups.setdefault('Stylus', []).extend(verts)
        if obj.name == 'SlimBlade' and abs(width-55) < .1 and height > 54:
            groups['Ball'] = verts
        if obj.name == 'MiniLab':
            if y > 30 and ((8 < width < 11 and 57 < depth < 61) or
                           (18 < width < 21 and 86 < depth < 92 and z > 18)):
                groups.setdefault(round(x), []).extend(verts)
            if -22 < y < -14 and 19 < width < 24 and z > 34:
                groups.setdefault('Pads', []).extend(verts)
    notes = sorted([k for k in groups if isinstance(k, int)], reverse=True)
    assert len(groups) == (26 if obj.name == 'MiniLab' else 1), groups.keys()
    bm.verts.index_update()
    for k in sorted(groups, key=str):
        label = ('Key%02d' % notes.index(k)) if isinstance(k, int) else k
        indices = {v.index for v in groups[k]}
        part = bm.copy()
        bmesh.ops.delete(part, geom=[v for v in part.verts if v.index not in indices], context='VERTS')
        if label == 'Pads':
            # One upper pad face in the source is wound backwards.
            for face in part.faces:
                if face.calc_center_median().z > .037 and face.normal.z < -.95:
                    face.normal_flip()
        mesh = bpy.data.meshes.new(label)
        part.to_mesh(mesh)
        part.free()
        mesh.materials.append(obj.data.materials[0])
        node = bpy.data.objects.new('P_' + label, mesh)
        bpy.context.collection.objects.link(node)
        node.parent = obj
        center = sum((Vector(v) for v in node.bound_box), Vector()) / 8
        for v in mesh.vertices:
            v.co -= center
        node.location = center
        print(label, tuple(round(a*1000,2) for a in center), len(mesh.vertices))
    bmesh.ops.delete(bm, geom=[v for group in groups.values() for v in group], context='VERTS')
    bm.to_mesh(obj.data)
    bm.free()
