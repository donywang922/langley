"""Settle the nine capped GN7100s in the original box. Run in a fresh background Blender.
Units here are 10x life size to reduce contact jitter. The interior of the open
box is 122.8 x 52.8 mm. Only the base and four inner walls can contact the pens.
The output is in Unity millimetres, relative to the P_MarkerBox pivot.
"""

import bpy, math, random
from pathlib import Path
from mathutils import Vector, Matrix

bpy.ops.wm.read_factory_settings(use_empty=True)
p = next(Path("Blender/房间设备").glob("笔_*.blend"))
with bpy.data.libraries.load(str(p.resolve())) as (s, d):
    d.objects = s.objects
obj = next(o for o in d.objects if o.type == "MESH")
center = Vector((0, *obj["Tip_mm"][1:])) * 0.001
verts = [(v.co - center) * (137 / 140) * 10 for v in obj.data.vertices]
mesh = bpy.data.meshes.new("marker")
mesh.from_pydata(verts, [], [f.vertices[:] for f in obj.data.polygons])


def rigid(o, active):
    bpy.context.view_layer.objects.active = o
    bpy.ops.rigidbody.object_add()
    b = o.rigid_body
    b.type = "ACTIVE" if active else "PASSIVE"
    b.collision_shape = "CONVEX_HULL" if active else "BOX"
    b.friction = 0.45
    b.restitution = 0.015
    b.linear_damping = 0.4
    b.angular_damping = 0.6
    b.use_margin = True
    b.collision_margin = 0.0006


for loc, size in [
    ((0, 0, -5), (160, 80, 10)),
    ((-66.4, 0, 75), (10, 60, 150)),
    ((66.4, 0, 75), (10, 60, 150)),
    ((0, -31.4, 75), (140, 10, 150)),
    ((0, 31.4, 75), (140, 10, 150)),
]:
    bpy.ops.mesh.primitive_cube_add(size=1, location=Vector(loc) * 0.01)
    o = bpy.context.object
    o.dimensions = Vector(size) * 0.01
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    rigid(o, False)
random.seed(8)
pens = []
for i, (x, y) in enumerate(
    [
        (-44, 8),
        (-40, -12),
        (-21, 5),
        (-13, -13),
        (1, 12),
        (11, -10),
        (23, 10),
        (36, -10),
        (45, 10),
    ]
):
    o = bpy.data.objects.new("p" + str(i), mesh)
    bpy.context.collection.objects.link(o)
    o.location = (x * 0.01, y * 0.01, 1.0 + i * 0.095)
    o.rotation_euler = (
        Matrix.Rotation(random.uniform(-0.13, 0.13), 3, "X")
        @ Matrix.Rotation(random.uniform(-0.17, 0.17), 3, "Y")
        @ Matrix.Rotation(math.pi / 2, 3, "Y")
        @ Matrix.Rotation(random.random() * 6, 3, "X")
    ).to_euler()
    rigid(o, True)
    pens.append(o)
sc = bpy.context.scene
sc.rigidbody_world.substeps_per_frame = 16
sc.rigidbody_world.solver_iterations = 40
for f in range(1, 165):
    sc.frame_set(f)


def unity(v):
    return Vector((-v.y, v.z, v.x))


poses = []
for o in pens:
    m = o.matrix_world
    pos = unity(m.translation) * 100 + Vector((10.46, 1.6, 0))
    axis = unity(-m.col[0].xyz)
    up = unity(m.col[2].xyz)
    poses.append((pos, axis, up))
from mathutils.bvhtree import BVHTree

trees = []
for o in pens:
    points = [o.matrix_world @ v for v in verts]
    tree = BVHTree.FromPolygons(points, [f.vertices[:] for f in obj.data.polygons])
    assert 0 <= min(p.z for p in points) < 0.002, "Pen not seated"
    assert (
        max(abs(p.x) for p in points) <= 0.614
        and max(abs(p.y) for p in points) <= 0.264
    ), "Outside box"
    for other in trees:
        assert not tree.overlap(other), "Pen meshes intersect"
    trees.append(tree)


def vector(v):
    return "new Vector3(" + ", ".join(f"{round(x, 5)}f" for x in v) + ")"


# Rest in MarkerSetup.cs follows the cap positions from left to right.
for pose in sorted(poses, key=lambda p: (p[0] + 68.5 * p[1]).z):
    print("(" + ", ".join(vector(v) for v in pose) + "),")
