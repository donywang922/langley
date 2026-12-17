"""GN7100 pickup. Unity +Z points to the brush and the barrel center is the grip."""

from pathlib import Path
import bpy
import bmesh
import numpy as np
from mathutils import Vector


def export_marker(meshes, bitmap):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    path = Path(__file__).parent / "房间设备" / "笔_广纳GN7100马克笔.blend"
    with bpy.data.libraries.load(str(path)) as (data, dest):
        dest.objects = data.objects
    (obj,) = [o for o in dest.objects if o.type == "MESH"]
    tip = Vector(obj["Tip_mm"]) * 0.001
    center = Vector((0, tip.y, tip.z))
    cap = obj.vertex_groups["Cap"].index
    ids = {v.index for v in obj.data.vertices if any(g.group == cap for g in v.groups)}
    posted = obj.data.shape_keys.key_blocks["Cap Posted"]
    for i in ids:
        x, y, z = obj.data.vertices[i].co - center
        assert (
            posted.data[i].co - center - Vector((0.0362 - x, y, -z))
        ).length < 0.00001
    obj.shape_key_clear()
    mat = obj.data.materials[0]
    mat.name = "P_Marker"
    image = next(
        n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image
    )
    image.scale(1024, 512)
    pixels = np.empty(1024 * 512 * 4, "f")
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(512, 1024, 4)
    lid_print(bitmap)
    # Recolour the moulded plastic and felt swatches only, keeping the printed barrel.
    swatches = pixels[:70, :, :3]
    mask = (swatches[:, :, 1] > swatches[:, :, 0] * 1.6) & (
        swatches[:, :, 2] > swatches[:, :, 0] * 1.6
    )
    value = swatches[mask].max(axis=1, keepdims=True)
    for name, rgb in PALETTE:
        swatches[mask] = np.minimum(1, value / 0.67) * (np.array(rgb) / 255)
        bitmap("P_Marker" + name, pixels)
    for part in ["Barrel", "Cap"]:
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bmesh.ops.delete(
            bm,
            geom=[v for v in bm.verts if (v.index in ids) != (part == "Cap")],
            context="VERTS",
        )
        for v in bm.verts:
            x, y, z = v.co - center
            v.co = (y, -x, z)
        mesh = bpy.data.meshes.new(part)
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(mat)
        for a in list(mesh.color_attributes):
            mesh.color_attributes.remove(a)
        bpy.context.collection.objects.link(bpy.data.objects.new(part, mesh))
    bpy.ops.export_scene.fbx(
        filepath=str(meshes / "GN7100.fbx"),
        object_types={"MESH"},
        bake_anim=False,
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        apply_unit_scale=True,
        use_triangles=True,
        path_mode="STRIP",
    )


# Pen colour, cap plastic and ink. Order matches the buttons across the lid.
PALETTE = [
    ("Coral", (224, 38, 51)),
    ("Orange", (247, 109, 25)),
    ("Gold", (250, 202, 24)),
    ("Green", (36, 168, 81)),
    ("", (9, 180, 196)),
    ("Blue", (40, 86, 228)),
    ("Violet", (143, 65, 206)),
    ("Black", (27, 26, 32)),
    ("White", (246, 245, 236)),
]


def lid_print(bitmap):
    """A multiply decal sheet. Paper shows through between the dry felt strokes."""
    atlas = np.ones((256, 1024, 4), "f")
    rng = np.random.default_rng(7100)
    y, x = np.mgrid[:128, :112].astype("f")
    x = (x - 56) / 1.12 + 50
    y = (y - 64) / 1.12 + 50
    for i, (_, rgb) in enumerate(PALETTE):
        ink = np.array(rgb) / 255
        for row in range(2):
            tile = atlas[row * 128 : row * 128 + 128, i * 112 : (i + 1) * 112, :3]
            dark = (0.14, 0.12, 0.15)

            def draw(path, width, tint, alpha=1):
                dist = np.full_like(x, 100)
                points = np.array(path) + rng.normal(0, 0.48, (len(path), 2))
                for a, b in zip(points, points[1:]):
                    dx, dy = b - a
                    t = np.clip(
                        ((x - a[0]) * dx + (y - a[1]) * dy) / (dx * dx + dy * dy), 0, 1
                    )
                    dist = np.minimum(
                        dist, np.hypot(x - a[0] - t * dx, y - a[1] - t * dy)
                    )
                opacity = np.clip(
                    width * 0.5 - dist + 0.4 + 0.34 * np.sin(x * 0.39 + y * 0.25), 0, 1
                )
                opacity *= alpha * rng.uniform(0.85, 1, x.shape)
                tile[:] += (tint - tile) * opacity[:, :, None]

            if row:
                # Curved return arrow with a doubled pen outline.
                t = np.linspace(2.95, -2.38, 29)
                arc = list(zip(50 + 32 * np.cos(t), 50 + 31 * np.sin(t)))
                head = [(7, 69), (18, 51), (38, 61)]
                for w, c in [(13, dark), (7, ink)]:
                    draw(arc, w, c)
                    draw(head, w, c)
                draw([(39, 17), (45, 15), (58, 16)], 2, dark, 0.7)
            else:
                # Slanted eraser and the last few crumbs of a stroke.
                for k in range(6):
                    draw([(39 + 4 * k, 54 - 4 * k), (66 + 4 * k, 81 - 4 * k)], 6, ink)
                draw(
                    [
                        (12, 38),
                        (60, 86),
                        (66, 86),
                        (89, 62),
                        (89, 57),
                        (49, 17),
                        (33, 17),
                        (12, 36),
                        (12, 40),
                    ],
                    5,
                    dark,
                )
                draw([(35, 60), (62, 33)], 5, dark)
                draw([(18, 14), (57, 14), (78, 15)], 3.3, dark)
                draw([(74, 29), (79, 31)], 3, dark)
                draw([(86, 23), (88, 24)], 3, dark)
    bitmap("LidInk", atlas)
