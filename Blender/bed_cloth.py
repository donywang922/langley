"""Bake a realistic flat cotton bed sheet onto the Langley bed with Blender Cloth."""

from math import cos, exp, pi, sin

import bpy
import bmesh
from mathutils import Vector


SIMULATION = 'BedSheet Simulation'
FINAL_FRAME = 90

# Mattress bounds in room coordinates (from build_room.py):
# X: 1.557 .. 3.077 (width 1.520 m), Y: 0.086 .. 2.106 (length 2.020 m), Z: 0.259 .. 0.494
MATTRESS_X = (1.557, 3.077)
MATTRESS_Y = (0.086, 2.106)
MATTRESS_Z = (0.259, 0.494)

# Flat sheet dimensions:
# Desk side (X_min): ~25.5 cm overhang — tucked cleanly into side rail along Y < 1.85,
#   and forms the natural triangular hanging corner ear (down to Z ~ 0.16-0.18 m) at the foot-desk corner.
# Wall side (X_max): ~14.5 cm overhang — drops cleanly between mattress and wall X=3.14.
# Head side (Y_min): ~7.0 cm wrap behind head of mattress.
# Foot side (Y_max): ~19.5 cm overhang — hugs mattress vertical face down to footboard top (Z ~ 0.31 m).
X_BOUNDS = (1.302, 3.208)
Y_BOUNDS = (0.016, 2.301)
PATTERN_TILE_METERS = 0.080  # 2x2 motif tile -> 4.0 cm per dark square (matches real photo)


def set_collision(obj, friction=3.5, thickness=0.0025):
    mod = obj.modifiers.new('Cloth collision', 'COLLISION')
    obj.collision.thickness_outer = thickness
    obj.collision.thickness_inner = 0.015
    obj.collision.cloth_friction = friction
    return mod


def collider(scene, name, points, faces, friction=2.5):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    set_collision(obj, friction=friction)
    return obj


def smooth_mattress_collider(scene):
    """Build a smoothly beveled, high-segment mattress collision proxy."""
    cx = (MATTRESS_X[0] + MATTRESS_X[1]) / 2
    cy = (MATTRESS_Y[0] + MATTRESS_Y[1]) / 2
    width = MATTRESS_X[1] - MATTRESS_X[0]
    depth = MATTRESS_Y[1] - MATTRESS_Y[0]
    radius = 0.056

    bevel = 0.023
    profile = [(bevel, MATTRESS_Z[0])]
    for step in range(1, 4):
        a = step * (pi / 2) / 3
        profile.append((bevel * (1 - sin(a)), MATTRESS_Z[0] + bevel * (1 - cos(a))))
    for frac in (0.28, 0.56, 0.82):
        z = (MATTRESS_Z[0] + bevel) + frac * ((MATTRESS_Z[1] - bevel) - (MATTRESS_Z[0] + bevel))
        profile.append((0.0, z))
    for step in range(6):
        a = step * (pi / 2) / 5
        profile.append((bevel * (1 - cos(a)), MATTRESS_Z[1] - bevel + bevel * sin(a)))

    def perimeter(inset):
        r = max(0.005, radius - inset)
        hx = width / 2 - radius
        hy = depth / 2 - radius
        pts = []
        corners = ((1, 1, 0), (-1, 1, pi / 2), (-1, -1, pi), (1, -1, 3 * pi / 2))
        for idx, (sx, sy, a0) in enumerate(corners):
            for s in range(8):
                a = a0 + s * (pi / 2) / 8
                pts.append((cx + sx * hx + r * cos(a), cy + sy * hy + r * sin(a)))
            nx, ny, na0 = corners[(idx + 1) % 4]
            p0 = (cx + sx * hx + r * cos(a0 + pi / 2), cy + sy * hy + r * sin(a0 + pi / 2))
            p1 = (cx + nx * hx + r * cos(na0), cy + ny * hy + r * sin(na0))
            segs = 10 if idx in (0, 2) else 14
            for s in range(1, segs):
                t = s / segs
                pts.append((p0[0] + (p1[0] - p0[0]) * t, p0[1] + (p1[1] - p0[1]) * t))
        return pts

    verts = []
    faces = []
    ring_len = len(perimeter(0.0))
    for inset, z in profile:
        for px, py in perimeter(inset):
            verts.append((px, py, z))
    for row in range(len(profile) - 1):
        for i in range(ring_len):
            a = row * ring_len + i
            b = row * ring_len + (i + 1) % ring_len
            faces.append((a, b, b + ring_len, a + ring_len))

    top_inset, top_z = profile[-1]
    prev_start = (len(profile) - 1) * ring_len
    for shrink in (0.75, 0.45, 0.18):
        cur_start = len(verts)
        for px, py in perimeter(top_inset):
            verts.append((cx + (px - cx) * shrink, cy + (py - cy) * shrink, top_z))
        for i in range(ring_len):
            a = prev_start + i
            b = prev_start + (i + 1) % ring_len
            c = cur_start + (i + 1) % ring_len
            d = cur_start + i
            faces.append((a, b, c, d))
        prev_start = cur_start
    center_idx = len(verts)
    verts.append((cx, cy, top_z))
    for i in range(ring_len):
        faces.append((prev_start + i, prev_start + (i + 1) % ring_len, center_idx))

    bot_center = len(verts)
    verts.append((cx, cy, MATTRESS_Z[0]))
    for i in range(ring_len):
        faces.append(((i + 1) % ring_len, i, bot_center))

    mesh = bpy.data.meshes.new('Mattress collision')
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new('Mattress collision', mesh)
    scene.collection.objects.link(obj)
    set_collision(obj, friction=3.8, thickness=0.0025)
    return obj


def adaptive_axis(start, end, intervals):
    pts = [start]
    for target, step in intervals:
        prev = pts[-1]
        span = target - prev
        n = max(1, round(span / step))
        for k in range(1, n + 1):
            pts.append(prev + span * k / n)
    if abs(pts[-1] - end) > 1e-6:
        pts[-1] = end
    return pts


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def rectangle(scene, material):
    start_x, end_x = X_BOUNDS
    start_y, end_y = Y_BOUNDS

    xs = adaptive_axis(start_x, end_x, [
        (1.52, 0.015),  # desk-side skirt & corner drape
        (1.70, 0.019),  # desk-side mattress bevel
        (2.94, 0.044),  # flat bed interior
        (3.09, 0.020),  # wall-side bevel
        (end_x, 0.020), # wall-side drop
    ])
    ys = adaptive_axis(start_y, end_y, [
        (0.14, 0.026),  # head wrap
        (1.80, 0.048),  # flat bed interior
        (2.04, 0.020),  # approach to foot edge
        (end_y, 0.015), # foot skirt & hanging corner drape
    ])

    cols = len(xs) - 1
    rows = len(ys) - 1
    rest_z = MATTRESS_Z[1] + 0.004

    vertices = []
    faces = []
    for j, y in enumerate(ys):
        for i, x in enumerate(xs):
            vertices.append((x, y, rest_z))
            if i < cols and j < rows:
                k = j * (cols + 1) + i
                faces.append((k, k + 1, k + cols + 2, k + cols + 1))

    mesh = bpy.data.meshes.new('Rectangular sheet')
    mesh.from_pydata(vertices, [], faces)
    mesh.update()

    # Orient UV so dark square diagonal hatching tilts '/' when viewing from the foot (matching IMG_8378).
    uv = mesh.uv_layers.new(name='UVMap')
    for polygon in mesh.polygons:
        polygon.use_smooth = True
        for face_loop in polygon.loop_indices:
            vx, vy, _ = vertices[mesh.loops[face_loop].vertex_index]
            uv.data[face_loop].uv = ((end_x - vx) / PATTERN_TILE_METERS,
                                     (end_y - vy) / PATTERN_TILE_METERS)
    mesh.materials.append(material)

    sheet = bpy.data.objects.new('Flat sheet · Cloth', mesh)
    scene.collection.objects.link(sheet)

    rest = sheet.shape_key_add(name='Flat rectangle')
    laid = sheet.shape_key_add(name='Starting drape')
    laid.value = 1.0
    pins = sheet.vertex_groups.new(name='Tucked edges')

    mx0, mx1 = MATTRESS_X
    my0, my1 = MATTRESS_Y
    top_z = MATTRESS_Z[1] + 0.0045
    r_edge = 0.026

    def bend_down(excess, r=r_edge):
        arc = r * pi / 2
        if excess <= arc:
            ang = excess / r
            return r * sin(ang), -r * (1.0 - cos(ang))
        return r, -r - (excess - arc)

    for index, (x, y, _) in enumerate(vertices):
        px, py, pz = x, y, top_z

        # Subtle natural cotton sleep/smoothing creases across the flat top (~3-5 mm),
        # keeping the global plane flat & crisp like IMG_8378.
        interior_x = smoothstep(mx0 + 0.05, mx0 + 0.22, x) * smoothstep(mx1 - 0.05, mx1 - 0.22, x)
        interior_y = smoothstep(my0 + 0.10, my0 + 0.30, y) * smoothstep(my1 - 0.06, my1 - 0.24, y)
        interior = interior_x * interior_y
        # A few elongated subtle diagonal creases (like someone smoothed out a slept-on bed)
        c1 = exp(-((y - 1.48 + 0.55 * (x - 2.30)) / 0.085) ** 2) * exp(-((x - 2.25) / 0.52) ** 2)
        c2 = exp(-((y - 1.10 - 0.45 * (x - 2.15)) / 0.075) ** 2) * exp(-((x - 2.35) / 0.48) ** 2)
        c3 = exp(-((y - 1.76 - 0.25 * (x - 2.05)) / 0.065) ** 2) * exp(-((x - 2.05) / 0.42) ** 2)
        c4 = exp(-((y - 0.72 + 0.35 * (x - 2.45)) / 0.080) ** 2) * exp(-((x - 2.45) / 0.45) ** 2)
        pz += interior * (0.0045 * c1 - 0.0038 * c2 + 0.0042 * c3 + 0.0032 * c4)
        # Gentle micro-undulation along foot top edge so the edge isn't ruler-straight CAD
        edge_band = exp(-((y - my1) / 0.08) ** 2) * smoothstep(mx0 + 0.08, mx0 + 0.25, x) * smoothstep(mx1 - 0.08, mx1 - 0.25, x)
        pz += 0.0022 * edge_band * sin(13.0 * x + 1.1)

        ex_desk = max(0.0, mx0 - x)
        ex_wall = max(0.0, x - mx1)
        ex_head = max(0.0, my0 - y)
        ex_foot = max(0.0, y - my1)

        drop_z = 0.0

        # 1. Wall side (X > mx1): drop smoothly into the gap between mattress (3.077) and wall (3.140)
        if ex_wall > 0.0:
            dx_out, dz_wall = bend_down(ex_wall, r=0.024)
            px = mx1 + min(dx_out, 0.028)
            drop_z += dz_wall

        # 2. Headboard side (Y < my0): wrap tightly behind head of mattress
        if ex_head > 0.0:
            dy_out, dz_head = bend_down(ex_head, r=0.022)
            py = my0 - dy_out
            if ex_desk > 0.0:
                diag = (ex_desk ** 2 + ex_head ** 2) ** 0.5
                _, drop_z = bend_down(diag, r=0.022)
            elif ex_wall > 0.0:
                diag = (ex_wall ** 2 + ex_head ** 2) ** 0.5
                _, drop_z = bend_down(diag, r=0.022)
            else:
                drop_z += dz_head

        # 3. Desk side (X < mx0):
        #    Tucked cleanly INSIDE the wooden side rail (inner face X=1.570, top Z=0.316)
        #    along Y < 1.72, sweeping gradually and smoothly outward toward the front-right corner
        #    without creating a pinched pocket fold above the rail.
        if ex_desk > 0.0:
            corner_free = smoothstep(1.66, 2.02, y)
            dx_out, dz_desk = bend_down(ex_desk, r=0.025)
            tuck_in = (1.0 - corner_free) * (0.024 * smoothstep(0.04, 0.14, ex_desk) + 0.042 * smoothstep(0.14, 0.255, ex_desk))
            corner_out = corner_free * 0.018 * smoothstep(0.04, 0.19, ex_desk)
            px = mx0 - dx_out + tuck_in - corner_out
            if ex_head == 0.0:
                drop_z += dz_desk

        # 4. Foot edge (Y > my1): drop cleanly down the vertical front face of the mattress
        if ex_foot > 0.0:
            dy_out, dz_foot = bend_down(ex_foot, r=0.026)
            # Near front-right corner, clear the footboard rail/post cleanly so the ear drapes in front of the post
            right_corner = smoothstep(1.80, 1.56, x)
            extra_out = right_corner * 0.026 * smoothstep(0.04, 0.19, ex_foot)
            # Slight organic crinkle along the vertical foot skirt
            skirt_crinkle = 0.004 * smoothstep(0.04, 0.16, ex_foot) * sin(16.0 * x + 9.0 * ex_foot)
            py = my1 + dy_out + extra_out + skirt_crinkle
            if ex_desk > 0.0:
                diag = (ex_desk ** 2 + ex_foot ** 2) ** 0.5
                _, dz_diag = bend_down(diag, r=0.026)
                drop_z = dz_diag
                # Nudge corner excess slightly inward toward the front of the corner post (matching crop_corner.jpg)
                px += 0.025 * smoothstep(0.05, 0.24, diag)
                py += 0.014 * smoothstep(0.04, 0.22, diag)
                # Gentle 2-pleat seed so corner folds softly under gravity
                pleat_ang = (ex_desk - ex_foot) / max(0.05, ex_desk + ex_foot)
                px -= 0.009 * sin(3.2 * pleat_ang) * smoothstep(0.05, 0.22, diag)
                py += 0.009 * cos(3.2 * pleat_ang) * smoothstep(0.05, 0.22, diag)
            elif ex_wall > 0.0:
                diag = (ex_wall ** 2 + ex_foot ** 2) ** 0.5
                _, dz_diag = bend_down(diag, r=0.024)
                drop_z = dz_diag
                # Keep wall-foot corner draped smoothly down behind the corner post without flipping up
                px = min(px, 3.095)
                py = min(py, 2.122)
            else:
                drop_z += dz_foot

        pz += drop_z

        # Clamp tucked desk-side lower edge cleanly inside the frame above the slats and behind side rail inner face
        if ex_desk > 0.0 and y < 1.76:
            pz = max(pz, 0.292)
            if ex_desk > 0.15:
                px = max(px, 1.572)

        laid.data[index].co = (px, py, pz)

        # Pin weights:
        # 1) Headboard tucked bottom edge
        head_pin = smoothstep(0.025, 0.055, ex_head)
        # 2) Desk-side tucked lower strip (Y < 1.78) — firmly tucked inside wooden side rail
        desk_tuck_pin = smoothstep(0.14, 0.21, ex_desk) * smoothstep(1.80, 1.62, y)
        # 3) Wall-side tucked lower strip (keeps wall-foot corner neat and never flipped up)
        wall_tuck_pin = smoothstep(0.085, 0.125, ex_wall)
        w = max(head_pin * 0.96, desk_tuck_pin * 0.98, wall_tuck_pin * 0.90)
        if w > 0.02:
            pins.add([index], min(1.0, w), 'REPLACE')

    cloth = sheet.modifiers.new('Cloth drape', 'CLOTH')
    cloth.settings.quality = 10
    cloth.settings.mass = 0.23
    cloth.settings.tension_stiffness = 18.0
    cloth.settings.compression_stiffness = 16.0
    cloth.settings.shear_stiffness = 10.0
    cloth.settings.bending_stiffness = 0.075
    cloth.settings.tension_damping = 6.0
    cloth.settings.compression_damping = 6.0
    cloth.settings.shear_damping = 5.0
    cloth.settings.bending_damping = 0.6
    cloth.settings.air_damping = 1.6
    cloth.settings.vertex_group_mass = pins.name
    cloth.settings.pin_stiffness = 1.0
    cloth.settings.rest_shape_key = rest
    cloth.collision_settings.distance_min = 0.0025
    cloth.collision_settings.collision_quality = 4
    cloth.collision_settings.use_self_collision = True
    cloth.collision_settings.self_distance_min = 0.0020
    cloth.collision_settings.self_friction = 3.5
    cloth.point_cache.frame_end = FINAL_FRAME
    return sheet


def add_seamless_hem_backing(mesh, thickness=0.0024):
    """Add inward cloth thickness & hem rim ONLY on the true outer hem of the visible skirt.

    Unlike partial Solidify, this never inserts rim faces along the internal cut boundary,
    so the outer surface stays 100% smooth-shaded with zero normal seam lines.
    """
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv.verify()

    # True outer perimeter boundary edges of the original sheet
    outer_boundary_edges = {e for e in bm.edges if len(e.link_faces) == 1}

    # Visible skirt/corner faces that could show hem edges or backfaces
    skirt_faces = []
    for f in bm.faces:
        c = f.calc_center_median()
        near_free_corner = (c.x < MATTRESS_X[0] + 0.06 and c.y > 1.76)
        near_foot_skirt = (c.y > MATTRESS_Y[1] - 0.03 and c.z < 0.44)
        near_wall_corner = (c.x > MATTRESS_X[1] - 0.03 and c.y > 1.90 and c.z < 0.44)
        if near_free_corner or near_foot_skirt or near_wall_corner:
            skirt_faces.append(f)

    if not skirt_faces:
        bm.free()
        return

    # Duplicate vertices of skirt faces shifted inward along vertex normal
    vert_map = {}
    for f in skirt_faces:
        for v in f.verts:
            if v not in vert_map:
                new_v = bm.verts.new(v.co - v.normal * thickness)
                vert_map[v] = new_v

    # Create flipped backside faces preserving UVs
    for f in skirt_faces:
        orig_loops = list(f.loops)
        back_verts = [vert_map[l.vert] for l in reversed(orig_loops)]
        back_uvs = [l[uv_layer].uv.copy() for l in reversed(orig_loops)]
        try:
            bf = bm.faces.new(back_verts)
            bf.smooth = True
            for l, uv in zip(bf.loops, back_uvs):
                l[uv_layer].uv = uv
        except ValueError:
            pass

    # Bridge ONLY true outer boundary edges belonging to skirt faces -> clean stitched hem rim!
    skirt_set = set(skirt_faces)
    for e in outer_boundary_edges:
        linked = [f for f in e.link_faces if f in skirt_set]
        if not linked:
            continue
        f = linked[0]
        # Find loop order along this boundary edge so the rim face normal points outward
        v0, v1 = None, None
        uv0, uv1 = None, None
        for l in f.loops:
            if l.edge == e:
                v0 = l.vert
                v1 = l.link_loop_next.vert
                uv0 = l[uv_layer].uv.copy()
                uv1 = l.link_loop_next[uv_layer].uv.copy()
                break
        if v0 in vert_map and v1 in vert_map:
            try:
                rf = bm.faces.new((v1, v0, vert_map[v0], vert_map[v1]))
                rf.smooth = True
                for l, uv in zip(rf.loops, (uv1, uv0, uv0, uv1)):
                    l[uv_layer].uv = uv
            except ValueError:
                pass

    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.update()


def simulate_sheet(main, frame, mattress, material):
    scene = bpy.data.scenes.new(SIMULATION)
    scene.unit_settings.system = 'METRIC'
    scene.frame_end = FINAL_FRAME

    frame_col = frame.copy()
    scene.collection.objects.link(frame_col)
    set_collision(frame_col, friction=4.0, thickness=0.003)

    smooth_mattress_collider(scene)
    collider(scene, 'Wall collision', [(3.14, -0.1, 0), (3.14, -0.1, 1.2), (3.14, 2.7, 1.2), (3.14, 2.7, 0)], [(0, 1, 2, 3)], friction=2.0)
    collider(scene, 'Headwall collision', [(1.0, 0.0, 0), (3.14, 0.0, 0), (3.14, 0.0, 1.2), (1.0, 0.0, 1.2)], [(0, 1, 2, 3)], friction=2.0)
    collider(scene, 'Floor collision', [(1.0, -0.1, 0), (3.14, -0.1, 0), (3.14, 2.7, 0), (1.0, 2.7, 0)], [(0, 1, 2, 3)], friction=5.0)

    bpy.context.window.scene = scene
    sheet = rectangle(scene, material)
    for time in range(1, FINAL_FRAME + 1):
        scene.frame_set(time)
        _ = sheet.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.vertices[0].co
        if time % 15 == 0 or time == FINAL_FRAME:
            print(f'Cloth simulation frame {time}/{FINAL_FRAME}', flush=True)

    graph = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(sheet.evaluated_get(graph), preserve_all_data_layers=True, depsgraph=graph)
    scene.frame_set(1)

    bpy.context.window.scene = main
    obj = bpy.data.objects.new('BedSheet', mesh)
    main.collection.objects.link(obj)

    smooth = obj.modifiers.new('Cloth polish', 'SMOOTH')
    smooth.factor = 0.22
    smooth.iterations = 2
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.modifier_apply(modifier=smooth.name)

    # Ensure tucked desk-side hem stays smoothly behind the outer face of the wooden side rail
    # using a wide gradual transition (Y=1.60..1.84) so no sharp fold pocket or dark crevice forms.
    for v in obj.data.vertices:
        if v.co.y < 1.84 and v.co.z < 0.322 and v.co.x < 1.572:
            tuck_fade = smoothstep(1.84, 1.62, v.co.y) * smoothstep(0.322, 0.298, v.co.z)
            v.co.x = max(v.co.x, 1.536 + 0.034 * tuck_fade)

    # Smooth the desk-rail-to-corner transition zone so no pinched dark crevice triangle remains.
    trans_group = obj.vertex_groups.new(name='Rail transition relax')
    for v in obj.data.vertices:
        if v.co.x < 1.60 and 1.66 < v.co.y < 2.00 and v.co.z < 0.40:
            wy = smoothstep(1.66, 1.76, v.co.y) * smoothstep(2.00, 1.90, v.co.y)
            wz = smoothstep(0.40, 0.33, v.co.z)
            w = wy * wz
            if w > 0.01:
                trans_group.add([v.index], w, 'REPLACE')
    trans_smooth = obj.modifiers.new('Rail transition polish', 'SMOOTH')
    trans_smooth.factor = 0.50
    trans_smooth.iterations = 6
    trans_smooth.vertex_group = trans_group.name
    bpy.ops.object.modifier_apply(modifier=trans_smooth.name)
    vg = obj.vertex_groups.get('Rail transition relax')
    if vg is not None:
        obj.vertex_groups.remove(vg)

    # Relax and slightly round the hanging front-right corner tip so the 90-deg sheet corner
    # reads as a soft folded cotton hem instead of a sharp single-vertex needle.
    tip_group = obj.vertex_groups.new(name='Corner tip relax')
    for v in obj.data.vertices:
        if v.co.x < 1.62 and v.co.y > 2.02 and v.co.z < 0.28:
            tip_group.add([v.index], smoothstep(0.28, 0.20, v.co.z), 'REPLACE')
    tip_smooth = obj.modifiers.new('Corner tip polish', 'SMOOTH')
    tip_smooth.factor = 0.65
    tip_smooth.iterations = 14
    tip_smooth.vertex_group = tip_group.name
    bpy.ops.object.modifier_apply(modifier=tip_smooth.name)
    vg = obj.vertex_groups.get('Corner tip relax')
    if vg is not None:
        obj.vertex_groups.remove(vg)

    add_seamless_hem_backing(obj.data)

    mesh = obj.data
    mesh.name = 'BedSheet'
    mesh.calc_loop_triangles()
    obj['Simulation'] = f'{SIMULATION}, frame {FINAL_FRAME}'
    obj['Flat cut (m)'] = f'{X_BOUNDS[1] - X_BOUNDS[0]:.3f} × {Y_BOUNDS[1] - Y_BOUNDS[0]:.3f}'
    zs = [v.co.z for v in mesh.vertices]
    print(f'BedSheet: {len(mesh.vertices)} verts, {len(mesh.loop_triangles)} triangles; '
          f'Z range {min(zs):.3f}..{max(zs):.3f} m', flush=True)
    return obj
