"""Generate the low-poly plant kit (alpine trees, bushes, dead wood) as FBX files.

Usage (from the repository root):

    Blender -b --python Tools/Blender/make_plants.py
    Blender -b --python Tools/Blender/make_plants.py -- --preview <directory>

Every run rebuilds all models from fixed seeds and overwrites
Assets/Art/Scenery/Plants/<Name>.fbx. With --preview, two PNG renders
(plants-preview.png, forest-preview.png) are also written to <directory>, which
must be outside Assets/.

Conventions the Unity side relies on:
  * one mesh object per file, named like the file, identity transform;
  * metres, Z up in Blender, origin at the centre of the trunk's foot (z = 0);
  * the trunk (or the bush body) continues ROOT_DEPTH below z = 0 so the model
    still meets the ground on a slope;
  * triangles only, flat shading, outward normals, no UVs, no vertex colours;
  * material slots named Trunk / Pine / Leaf / Snow; the game picks the final
    tone per face itself.

Written for Blender 5.x (tested with 5.3).
"""

import math
import os
import random
import sys

import bpy
from mathutils import Vector

TAU = math.tau
ROOT_DEPTH = 0.6

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUTPUT_DIR = os.path.join(REPO_ROOT, "Assets", "Art", "Scenery", "Plants")

# Slot order on every model follows this dictionary's order.
MATERIAL_COLORS = {
    "Trunk": "#6E4C36",
    "Pine": "#2F6B45",
    "Leaf": "#7BAA4B",
    "Snow": "#F4F8FB",
}

# Inclusive triangle budgets, looked up by the first matching name prefix. They
# are tight on purpose: a wooded map stamps about ten thousand of these.
TRIANGLE_BUDGETS = {
    "Pine_Snowy": (40, 52),
    "Pine_D": (36, 46),
    "Pine": (30, 40),
    "Broadleaf": (30, 44),
    "Bush": (12, 18),
    "Deadwood": (14, 22),
}


# --------------------------------------------------------------------------- #
# Geometry helpers
# --------------------------------------------------------------------------- #


class MeshBuilder:
    """Collects vertices and material-tagged triangles for one model.

    Every helper below emits triangles wound counter-clockwise when seen from
    outside, so normals point outward without a recalculation pass.
    """

    def __init__(self):
        self.vertices = []
        self.triangles = []
        self.materials = []

    def vertex(self, position):
        self.vertices.append(tuple(position))
        return len(self.vertices) - 1

    def triangle(self, a, b, c, material):
        self.triangles.append((a, b, c))
        self.materials.append(material)


def polar(center, angle, radius, z):
    return (center[0] + math.cos(angle) * radius, center[1] + math.sin(angle) * radius, z)


def lerp3(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def add_ring(builder, center, radius, z, sides, phase=0.0):
    return [builder.vertex(polar(center, phase + TAU * i / sides, radius, z)) for i in range(sides)]


def add_band(builder, lower, upper, material):
    """Side wall between two rings with the same vertex count."""
    count = len(lower)
    for i in range(count):
        j = (i + 1) % count
        builder.triangle(lower[i], lower[j], upper[j], material)
        builder.triangle(lower[i], upper[j], upper[i], material)


def add_fan(builder, apex, ring, material):
    """Cone or cap from an apex lying above (or outside of) a ring."""
    count = len(ring)
    for i in range(count):
        builder.triangle(apex, ring[i], ring[(i + 1) % count], material)


def add_trunk(builder, axis, profile, tip_z, sides=4, phase=0.0):
    """Tapered trunk: rings given as (z, radius), closed by a point at tip_z.

    The first ring belongs below ground; the tip is meant to end up hidden in
    the crown, which is why a point (the cheapest closure) is enough.
    """
    rings = [add_ring(builder, axis(z), radius, z, sides, phase) for z, radius in profile]
    for lower, upper in zip(rings, rings[1:]):
        add_band(builder, lower, upper, "Trunk")
    tip = builder.vertex((*axis(tip_z), tip_z))
    add_fan(builder, tip, rings[-1], "Trunk")


def add_stub(builder, origin, heading, rise, length, radius):
    """Dead branch stub: a three-sided spike whose open base sits inside the trunk."""
    direction = Vector((math.cos(heading), math.sin(heading), rise)).normalized()
    side = direction.orthogonal().normalized()
    up = direction.cross(side)
    start = Vector(origin)
    base = [
        builder.vertex(start + (side * math.cos(TAU * i / 3) + up * math.sin(TAU * i / 3)) * radius)
        for i in range(3)
    ]
    add_fan(builder, builder.vertex(start + direction * length), base, "Trunk")


def add_spruce_tier(builder, rng, center, rim_z, apex, radius, tips, lopsided=0.0, snow=None):
    """One skirt of a conifer: a cone whose rim is a jagged star.

    The rim alternates between "tips" (far out, drooping) and "notches" (pulled
    in and lifted), each with its own random offsets, which gives the uneven,
    hanging lower edge of a spruce branch layer. `lopsided` stretches the tier
    towards one random side. Costs 2 triangles per tip, 4 with a snow fringe.

    snow  None: all green.
          "fringe": white cap from the apex down to an uneven snow line on the
          ridges, green jagged fringe below it.
          "full": the whole tier is white (no extra triangles; meant for the
          narrow top tier, which then reads as a snow-covered tip).
    """
    phase = rng.uniform(0.0, TAU)
    heavy_side = rng.uniform(0.0, TAU)
    # Notch lift follows the tier height, with a floor so flat tiers stay jagged.
    tier_height = max(apex[2] - rim_z, 1.6 * radius)
    lift_range = tier_height * 0.06, tier_height * 0.14

    def reach(angle):
        return radius * (1.0 + lopsided * math.cos(angle - heavy_side))

    apex_index = builder.vertex(apex)
    tip_points, rim = [], []
    for i in range(tips):
        tip_angle = phase + (i + rng.uniform(-0.2, 0.2)) * TAU / tips
        tip = polar(center, tip_angle, reach(tip_angle) * rng.uniform(0.88, 1.14),
                    rim_z - radius * rng.uniform(0.0, 0.24))
        notch_angle = phase + (i + 0.5 + rng.uniform(-0.1, 0.1)) * TAU / tips
        notch = polar(center, notch_angle, reach(notch_angle) * rng.uniform(0.68, 0.84),
                      rim_z + rng.uniform(*lift_range))
        tip_points.append(tip)
        rim += [builder.vertex(tip), builder.vertex(notch)]

    if snow != "fringe":
        add_fan(builder, apex_index, rim, "Snow" if snow == "full" else "Pine")
        return

    # Snow line: one vertex on each ridge (apex -> tip), nudged up for thickness.
    snow_line = []
    for tip in tip_points:
        x, y, z = lerp3(apex, tip, rng.uniform(0.5, 0.72))
        snow_line.append(builder.vertex((x, y, z + radius * 0.06)))
    add_fan(builder, apex_index, snow_line, "Snow")
    for i in range(tips):
        j = (i + 1) % tips
        tip, notch, next_tip = rim[2 * i], rim[2 * i + 1], rim[2 * j]
        builder.triangle(snow_line[i], tip, notch, "Pine")
        builder.triangle(snow_line[i], notch, snow_line[j], "Pine")
        builder.triangle(snow_line[j], notch, next_tip, "Pine")


def add_lump(builder, rng, center, radii, sides, material, jitter=0.14):
    """Closed faceted blob (an icosahedron when sides == 5) for leafy crowns.

    The topmost vertex is not jittered so crown heights stay exact.
    """
    cx, cy, cz = center
    rx, ry, rz = radii
    phase = rng.uniform(0.0, TAU)

    def point(angle, radial, height):
        scale = rng.uniform(1.0 - jitter, 1.0 + jitter)
        return builder.vertex((cx + math.cos(angle) * rx * radial * scale,
                               cy + math.sin(angle) * ry * radial * scale,
                               cz + rz * height * scale))

    top = builder.vertex((cx + rx * rng.uniform(-0.15, 0.15), cy + ry * rng.uniform(-0.15, 0.15), cz + rz))
    upper = [point(phase + TAU * i / sides, 0.9, 0.42) for i in range(sides)]
    lower = [point(phase + TAU * (i + 0.5) / sides, 0.86, -0.46) for i in range(sides)]
    bottom = builder.vertex((cx, cy, cz - rz * 0.92))
    add_fan(builder, top, upper, material)
    for i in range(sides):
        j = (i + 1) % sides
        builder.triangle(upper[i], lower[i], upper[j], material)
        builder.triangle(upper[j], lower[i], lower[j], material)
        builder.triangle(bottom, lower[j], lower[i], material)


def add_mound(builder, rng, center, radius, height, sides, material, belly=True):
    """Bush body: a faceted dome whose open foot is buried ROOT_DEPTH deep.

    Without a belly ring it is a plain spike, good enough for a side shoot.
    """
    phase = rng.uniform(0.0, TAU)
    top = builder.vertex((center[0] + radius * rng.uniform(-0.2, 0.2),
                          center[1] + radius * rng.uniform(-0.2, 0.2), height))
    if not belly:
        add_fan(builder, top, add_ring(builder, center, radius, -ROOT_DEPTH, sides, phase), material)
        return
    belly = [
        builder.vertex(polar(center, phase + (i + rng.uniform(-0.15, 0.15)) * TAU / sides,
                             radius * rng.uniform(0.85, 1.15), height * rng.uniform(0.28, 0.5)))
        for i in range(sides)
    ]
    foot = [
        builder.vertex(polar(center, phase + (i + 0.5) * TAU / sides, radius * 0.8, -ROOT_DEPTH))
        for i in range(sides)
    ]
    add_fan(builder, top, belly, material)
    for i in range(sides):
        j = (i + 1) % sides
        builder.triangle(belly[i], foot[i], belly[j], material)
        builder.triangle(belly[j], foot[i], foot[j], material)


# --------------------------------------------------------------------------- #
# Models
# --------------------------------------------------------------------------- #


def build_conifer(seed, height, crown_base, crown_radius, trunk_radius, tips,
                  overlap=0.5, taper=0.85, shrink=0.86, lean=0.03, irregularity=0.14,
                  lopsided=0.08, snowy=False, bare_trunk=False, trunk_sides=4):
    """Spruce-like conifer: a trunk and a stack of jagged skirts.

    tips          star points per tier, bottom to top (so len(tips) tiers).
    overlap       how far a tier's apex reaches into the tier above, as a share
                  of that tier's height; negative leaves trunk visible between.
    taper         crown profile exponent (1 = straight cone, lower = fuller).
    shrink        height ratio between one tier and the one below it.
    lean          horizontal drift of the trunk per metre of height.
    irregularity  random spread of tier radius and of tier centre offset.
    lopsided      how far a tier is stretched to one random side (fades upward).
    bare_trunk    the trunk shows below/between tiers and needs a real taper.
    """
    rng = random.Random(seed)
    builder = MeshBuilder()
    lean_heading = rng.uniform(0.0, TAU)

    def axis(z):
        return (math.cos(lean_heading) * lean * z, math.sin(lean_heading) * lean * z)

    count = len(tips)
    lengths = [shrink ** k * rng.uniform(0.88, 1.12) for k in range(count)]
    unit = (height - crown_base) / sum(lengths)
    lengths = [length * unit for length in lengths]
    rim_heights = [crown_base + sum(lengths[:k]) for k in range(count)]

    if bare_trunk:
        profile = [(-ROOT_DEPTH, trunk_radius * 1.1), (crown_base + lengths[0] * 0.5, trunk_radius * 0.62)]
        add_trunk(builder, axis, profile, tip_z=rim_heights[-1] + lengths[-1] * 0.5, sides=trunk_sides)
    else:
        add_trunk(builder, axis, [(-ROOT_DEPTH, trunk_radius * 1.1)], tip_z=height * 0.6, sides=trunk_sides)

    for k in range(count):
        rim_z = rim_heights[k]
        if k == count - 1:
            apex_z = height
        else:
            # The tier under the top one always reaches into it, to keep the tip compact.
            reach = max(overlap, 0.4) if k == count - 2 else overlap
            apex_z = min(rim_z + lengths[k] + reach * lengths[k + 1], height - 0.3)
        profile_share = (height - rim_z) / (height - crown_base)
        radius = crown_radius * profile_share ** taper * rng.uniform(1.0 - irregularity, 1.0 + irregularity)
        if k == count - 1:
            radius = min(radius, 0.28 * (height - rim_z))  # sharp tip, whatever the crown profile
        offset_heading = rng.uniform(0.0, TAU)
        offset = radius * irregularity * rng.uniform(0.0, 1.0)
        ax, ay = axis(rim_z)
        center = (ax + math.cos(offset_heading) * offset, ay + math.sin(offset_heading) * offset)
        snow = ("full" if k == count - 1 else "fringe") if snowy else None
        add_spruce_tier(builder, rng, center, rim_z, (*axis(apex_z), apex_z), radius, tips[k],
                        lopsided=lopsided * profile_share, snow=snow)
    return builder


def build_broadleaf(seed, trunk_radius, trunk_top, lumps):
    """Round-crowned tree; lumps are (center, radii, sides), the first one on top."""
    rng = random.Random(seed)
    builder = MeshBuilder()
    add_trunk(builder, lambda z: (0.0, 0.0), [(-ROOT_DEPTH, trunk_radius * 1.15)], tip_z=trunk_top)
    for center, radii, sides in lumps:
        add_lump(builder, rng, center, radii, sides, "Leaf")
    return builder


def build_bush(seed, material, mounds):
    """Low bush; mounds are (center, radius, height, sides, belly)."""
    rng = random.Random(seed)
    builder = MeshBuilder()
    for center, radius, height, sides, belly in mounds:
        add_mound(builder, rng, center, radius, height, sides, material, belly)
    return builder


def build_deadwood(seed, height):
    """Dead snag: a bare, leaning trunk snapped off at the top, with two stubs."""
    rng = random.Random(seed)
    builder = MeshBuilder()
    sides = 4

    def axis(z):
        return (0.05 * z, -0.03 * z)

    foot = add_ring(builder, axis(-ROOT_DEPTH), 0.36, -ROOT_DEPTH, sides)
    # Snapped top: every rim vertex at its own height, one long splinter.
    break_z = height * 0.8
    splinter = rng.randrange(sides)
    top = [
        builder.vertex(polar(axis(break_z), 0.5 + TAU * i / sides, 0.2,
                             height if i == splinter else break_z + rng.uniform(-0.4, 0.3)))
        for i in range(sides)
    ]
    add_band(builder, foot, top, "Trunk")
    hollow = builder.vertex((*axis(break_z), break_z - 0.5))
    add_fan(builder, hollow, top, "Trunk")

    add_stub(builder, (*axis(height * 0.55), height * 0.55), 0.4, 0.45, 1.3, 0.12)
    add_stub(builder, (*axis(height * 0.33), height * 0.33), 3.4, 0.3, 0.9, 0.11)
    return builder


def build_all():
    """Returns {name: MeshBuilder} in kit order."""
    return {
        # Tall and slim: the only conifer that affords a fourth tier.
        "Pine_A": build_conifer(seed=11, height=14.0, crown_base=1.4, crown_radius=1.9,
                                trunk_radius=0.28, tips=(5, 4, 4, 4)),
        # Medium and fuller.
        "Pine_B": build_conifer(seed=23, height=11.0, crown_base=1.0, crown_radius=2.3,
                                trunk_radius=0.27, tips=(6, 5, 5), taper=0.75),
        # Young and short: two big skirts, the lower one close to the ground.
        "Pine_C": build_conifer(seed=37, height=7.0, crown_base=0.6, crown_radius=1.5,
                                trunk_radius=0.17, tips=(7, 6), shrink=0.9),
        # Old: bare lower trunk, sparse lopsided crown of short, flat tiers.
        "Pine_D": build_conifer(seed=61, height=15.0, crown_base=6.2, crown_radius=2.3,
                                trunk_radius=0.34, tips=(5, 5, 4, 4), overlap=0.0, taper=0.75,
                                shrink=0.9, lean=0.045, irregularity=0.22, lopsided=0.22,
                                bare_trunk=True, trunk_sides=3),
        # Stocky high-ground conifers carrying snow.
        "Pine_Snowy_A": build_conifer(seed=53, height=9.0, crown_base=0.8, crown_radius=2.1,
                                      trunk_radius=0.25, tips=(5, 4, 4), taper=0.8, snowy=True),
        "Pine_Snowy_B": build_conifer(seed=67, height=12.0, crown_base=1.0, crown_radius=2.5,
                                      trunk_radius=0.3, tips=(5, 5, 4), taper=0.8, snowy=True),
        "Broadleaf_A": build_broadleaf(seed=71, trunk_radius=0.22, trunk_top=4.4, lumps=[
            ((0.25, 0.0, 4.7), (2.2, 2.1, 2.3), 5),
            ((-1.3, 0.7, 3.7), (1.5, 1.4, 1.3), 3),
        ]),
        "Broadleaf_B": build_broadleaf(seed=83, trunk_radius=0.3, trunk_top=5.6, lumps=[
            ((-0.5, 0.2, 6.3), (2.5, 2.4, 2.7), 5),
            ((1.7, -0.7, 5.0), (2.0, 1.9, 1.8), 4),
        ]),
        "Bush_A": build_bush(seed=97, material="Leaf", mounds=[
            ((0.0, 0.0), 0.68, 1.05, 4, True),
            ((0.5, -0.35), 0.4, 0.7, 3, False),
        ]),
        # Dwarf mountain pine: wider, flatter, conifer green.
        "Bush_B": build_bush(seed=101, material="Pine", mounds=[
            ((0.1, 0.0), 1.05, 1.3, 5, True),
            ((-0.85, 0.5), 0.6, 0.85, 3, False),
        ]),
        "Deadwood_A": build_deadwood(seed=113, height=5.0),
    }


# --------------------------------------------------------------------------- #
# Blender objects, checks and export
# --------------------------------------------------------------------------- #


def srgb_to_linear(value):
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def hex_to_linear_rgba(hex_color):
    return (*(srgb_to_linear(int(hex_color[i:i + 2], 16) / 255.0) for i in (1, 3, 5)), 1.0)


def make_material(name, rgba):
    material = bpy.data.materials.new(name)
    material.diffuse_color = rgba  # viewport colour
    material.use_backface_culling = True  # previews then show holes the way Unity would
    shader = next(node for node in material.node_tree.nodes if node.bl_idname == "ShaderNodeBsdfPrincipled")
    shader.inputs["Base Color"].default_value = rgba
    shader.inputs["Roughness"].default_value = 1.0
    return material


def make_object(name, builder, materials):
    """Turns a MeshBuilder into a flat-shaded mesh object linked to the scene."""
    used = [slot for slot in MATERIAL_COLORS if slot in set(builder.materials)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(builder.vertices, [], builder.triangles)
    for slot in used:
        mesh.materials.append(materials[slot])
    mesh.polygons.foreach_set("material_index", [used.index(slot) for slot in builder.materials])
    mesh.polygons.foreach_set("use_smooth", [False] * len(mesh.polygons))
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def describe(obj):
    """Validates one model against the kit rules and returns a report line."""
    mesh = obj.data
    name = obj.name
    family = next(prefix for prefix in TRIANGLE_BUDGETS if name.startswith(prefix))
    low, high = TRIANGLE_BUDGETS[family]
    triangles = len(mesh.polygons)
    if not low <= triangles <= high:
        raise ValueError(f"{name}: {triangles} triangles, budget is {low}-{high}")
    if any(len(polygon.vertices) != 3 for polygon in mesh.polygons):
        raise ValueError(f"{name}: not triangulated")
    if any(polygon.area < 1e-5 for polygon in mesh.polygons):
        raise ValueError(f"{name}: degenerate face")
    low_corner = [min(v.co[i] for v in mesh.vertices) for i in range(3)]
    high_corner = [max(v.co[i] for v in mesh.vertices) for i in range(3)]
    if abs(low_corner[2] + ROOT_DEPTH) > 1e-4:
        raise ValueError(f"{name}: lowest point is {low_corner[2]:.3f}, expected {-ROOT_DEPTH}")
    faces = {slot.name: 0 for slot in obj.material_slots}
    for polygon in mesh.polygons:
        faces[obj.material_slots[polygon.material_index].name] += 1
    box = " ".join(f"{axis}[{low_corner[i]:.2f}, {high_corner[i]:.2f}]" for i, axis in enumerate("xyz"))
    return f"{name:<13} {triangles:>3} tris  {box}  {faces}"


def export_fbx(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"MESH"},
        apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True,
        axis_forward="-Z",
        axis_up="Y",
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        bake_anim=False,
        add_leaf_bones=False,
    )


# --------------------------------------------------------------------------- #
# Optional preview renders (never exported)
# --------------------------------------------------------------------------- #

PREVIEW_PITCH = math.radians(35.0)  # the game's isometric camera looks 35 degrees down


def place_copy(source, location, yaw=0.0, scale=1.0):
    copy = bpy.data.objects.new(source.name + "_preview", source.data)
    copy.location = location
    copy.rotation_euler = (0.0, 0.0, yaw)
    copy.scale = (scale, scale, scale)
    bpy.context.scene.collection.objects.link(copy)
    return copy


def render_preview(path, subjects, ground_rgba, yaw, resolution):
    """Renders `subjects` with an orthographic camera pitched like the game's."""
    scene = bpy.context.scene
    forward = Vector((math.sin(yaw) * math.cos(PREVIEW_PITCH), math.cos(yaw) * math.cos(PREVIEW_PITCH),
                      -math.sin(PREVIEW_PITCH)))
    right = Vector((math.cos(yaw), -math.sin(yaw), 0.0))
    up = right.cross(forward)

    corners = [obj.matrix_world @ Vector(corner) for obj in subjects for corner in obj.bound_box]
    spans = [(min(c.dot(axis) for c in corners), max(c.dot(axis) for c in corners)) for axis in (right, up, forward)]
    middle = sum((axis * (low + high) / 2.0 for axis, (low, high) in zip((right, up, forward), spans)), Vector())
    width, tall = spans[0][1] - spans[0][0], spans[1][1] - spans[1][0]

    extras = []
    camera = bpy.data.objects.new("PreviewCamera", bpy.data.cameras.new("PreviewCamera"))
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = max(width, tall * resolution[0] / resolution[1]) * 1.06
    camera.data.clip_end = 1000.0
    camera.rotation_euler = forward.to_track_quat("-Z", "Y").to_euler()
    camera.location = middle - forward * 300.0
    extras.append(camera)

    sun = bpy.data.objects.new("PreviewSun", bpy.data.lights.new("PreviewSun", "SUN"))
    sun.data.energy = 2.6
    sun.data.angle = math.radians(2.0)
    sun.rotation_euler = (right * 0.75 + forward * 0.35 - Vector((0.0, 0.0, 0.55))).to_track_quat("-Z", "Y").to_euler()
    extras.append(sun)

    ground_mesh = bpy.data.meshes.new("PreviewGround")
    ground_mesh.from_pydata([(-500, -500, 0), (500, -500, 0), (500, 500, 0), (-500, 500, 0)], [], [(0, 1, 2, 3)])
    ground_mesh.materials.append(make_material("PreviewGround", ground_rgba))
    extras.append(bpy.data.objects.new("PreviewGround", ground_mesh))
    for obj in extras:
        scene.collection.objects.link(obj)

    world = bpy.data.worlds.new("PreviewWorld")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.85, 0.9, 1.0, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.55
    scene.world = world
    scene.camera = camera
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = resolution
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)

    for obj in extras:
        bpy.data.objects.remove(obj)


def render_previews(directory, objects):
    os.makedirs(directory, exist_ok=True)
    for obj in objects.values():
        obj.hide_render = True

    # Contact sheet: conifers on the back row, everything else in front.
    rows = [
        ["Pine_A", "Pine_B", "Pine_C", "Pine_D", "Pine_Snowy_A", "Pine_Snowy_B"],
        ["Broadleaf_A", "Broadleaf_B", "Bush_A", "Bush_B", "Deadwood_A"],
    ]
    copies = []
    for row_index, row in enumerate(rows):
        for column, name in enumerate(row):
            x = (column - (len(row) - 1) / 2.0) * 7.5
            copies.append(place_copy(objects[name], (x, -19.0 * row_index, 0.0)))
    bpy.context.view_layer.update()
    render_preview(os.path.join(directory, "plants-preview.png"), copies,
                   ground_rgba=(0.78, 0.8, 0.82, 1.0), yaw=0.0, resolution=(2000, 1500))
    for copy in copies:
        bpy.data.objects.remove(copy)

    # Forest patch: pines packed on a jittered grid, a few leafy plants on the rim.
    rng = random.Random(7)
    pines = ["Pine_A"] * 4 + ["Pine_B"] * 4 + ["Pine_C"] * 2 + ["Pine_D"]
    copies = []
    for column in range(9):
        for row in range(7):
            if rng.random() < 0.06:
                continue
            location = (column * 3.3 + rng.uniform(-1.2, 1.2), row * 3.3 + rng.uniform(-1.2, 1.2), 0.0)
            copies.append(place_copy(objects[rng.choice(pines)], location, rng.uniform(0.0, TAU),
                                     rng.uniform(0.8, 1.2)))
    for name, location in [("Broadleaf_A", (-5.0, 3.0, 0.0)), ("Broadleaf_B", (4.0, -6.5, 0.0)),
                           ("Bush_A", (-3.5, -2.0, 0.0)), ("Bush_B", (9.5, -4.0, 0.0)),
                           ("Bush_A", (15.0, -4.5, 0.0)), ("Deadwood_A", (-4.0, 11.0, 0.0)),
                           ("Pine_Snowy_A", (-6.5, 19.0, 0.0)), ("Pine_Snowy_B", (22.0, -6.0, 0.0))]:
        copies.append(place_copy(objects[name], location, rng.uniform(0.0, TAU)))
    bpy.context.view_layer.update()
    render_preview(os.path.join(directory, "forest-preview.png"), copies,
                   ground_rgba=hex_to_linear_rgba("#6F9A52"), yaw=math.radians(45.0), resolution=(1800, 1350))
    for copy in copies:
        bpy.data.objects.remove(copy)


# --------------------------------------------------------------------------- #


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    preview_directory = arguments[arguments.index("--preview") + 1] if "--preview" in arguments else None

    bpy.ops.wm.read_factory_settings(use_empty=True)
    materials = {name: make_material(name, hex_to_linear_rgba(color)) for name, color in MATERIAL_COLORS.items()}
    objects = {name: make_object(name, builder, materials) for name, builder in build_all().items()}

    report = [describe(obj) for obj in objects.values()]  # raises before anything is written
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    for name, obj in objects.items():
        export_fbx(obj, os.path.join(OUTPUT_DIR, name + ".fbx"))
    print("\n".join(["", "Plant kit:"] + report))

    if preview_directory:
        render_previews(preview_directory, objects)


if __name__ == "__main__":
    main()
