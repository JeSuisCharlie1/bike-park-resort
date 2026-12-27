"""Generate the low-poly rock kit of Bike Park Resort.

Run headless; every FBX under Assets/Art/Scenery/Rocks is regenerated:

    Blender -b --python Tools/Blender/make_rocks.py

Optional arguments, after a "--" separator:

    --out DIR          export folder (default: Assets/Art/Scenery/Rocks)
    --preview PNG      also render a labelled contact sheet of the kit
    --preview-yaw DEG  turn every model by DEG around Z in the contact sheet
    --lenient          report broken rules instead of stopping (shape tuning)

Every rock is a convex polytope, or the union of two, described as a list of
cutting planes: big flat facets and a clear silhouette, no noise. Shapes are
seeded, so the kit is the same on every run.

Conventions the game relies on (checked by `validate`):
  * one mesh object per file, named like the file, identity transform;
  * metres, Z up, origin at the centre of the footprint at ground level;
  * the base continues below z = 0 so the rock still meets a sloped ground;
  * the longest horizontal extent is 2 m (spires: 2 m wide, 4-5 m tall);
  * closed triangulated mesh, flat shaded, a single material named "Rock".
"""

import argparse
import math
import os
import random
import sys
from itertools import combinations

import bmesh
import bpy
from mathutils import Matrix, Vector

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DEFAULT_OUT_DIR = os.path.join(REPO_ROOT, "Assets", "Art", "Scenery", "Rocks")

MATERIAL_NAME = "Rock"
ROCK_SRGB = (0x9A / 255, 0x9B / 255, 0x9C / 255)

FOOTPRINT = 2.0  # longest horizontal extent of every model, in metres
BURIED_RATIO = 0.19  # buried depth / height above ground (= 16 % of the total height)
WELD_DISTANCE = 0.06  # corners closer than this are merged: no sliver facets
SLIVER_WIDTH = 0.01  # triangles thinner than this are collapsed
MIN_TRIANGLE_AREA = 1e-3

# Triangle budget per family: (min, max).
BUDGETS = {
    "Boulder": (20, 44),
    "Block": (20, 50),
    "Spire": (20, 40),
    "Slab": (12, 24),
}


# --------------------------------------------------------------------------
# Shape description: convex parts made of cutting planes
# --------------------------------------------------------------------------

def direction(azimuth, elevation):
    """Unit vector from an azimuth (around Z) and an elevation, in degrees."""
    az, el = math.radians(azimuth), math.radians(elevation)
    return Vector((math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el)))


class Part:
    """A convex solid: the intersection of half-spaces `normal . p <= offset`.

    The ground is z = 0. The bottom is left open here; `points` closes it with
    a horizontal plane once the buried depth of the whole model is known.
    """

    def __init__(self):
        self.planes = []

    def cut(self, normal, point):
        """Keep what lies behind the plane through `point` facing `normal`."""
        n = Vector(normal).normalized()
        self.planes.append((n, n.dot(Vector(point))))
        return self

    def tangent(self, normal, center, radii, factor=1.0):
        """Cut along a plane tangent to an ellipsoid (scaled by `factor`)."""
        n = Vector(normal).normalized()
        reach = math.sqrt(sum((r * c) ** 2 for r, c in zip(radii, n)))
        self.planes.append((n, n.dot(Vector(center)) + reach * factor))
        return self

    def chip(self, normal, depth):
        """Shave `depth` metres off whatever sticks out the most along `normal`."""
        n = Vector(normal).normalized()
        top = max(p.z for p in self.points(0.0))
        reach = max(n.dot(p) for p in self.points(-BURIED_RATIO * top))
        self.planes.append((n, reach - depth))
        return self

    def points(self, bottom_z):
        """Corners of the solid once closed by a floor at `bottom_z`."""
        planes = self.planes + [(Vector((0.0, 0.0, -1.0)), -bottom_z)]
        corners = []
        for (n1, d1), (n2, d2), (n3, d3) in combinations(planes, 3):
            m = Matrix((n1, n2, n3))
            if abs(m.determinant()) < 1e-7:
                continue
            p = m.inverted() @ Vector((d1, d2, d3))
            if all(n.dot(p) <= d + 1e-6 for n, d in planes):
                corners.append(p)
        return corners


def lump(rng, center, radii, sides, shoulders, side_lean=(3, 16), shoulder_lean=(36, 56),
         top_lean=(80, 88), top_factor=(0.82, 0.94)):
    """Rounded-angular boulder: planes tangent to an ellipsoid.

    A ring of near-vertical `sides` (leaning inwards, so the rock widens
    towards the ground), an optional ring of sloping `shoulders`, and one top
    facet.
    """
    part = Part()
    start = rng.uniform(0, 360)
    step = 360 / sides
    for i in range(sides):
        az = start + step * (i + rng.uniform(-0.25, 0.25))
        part.tangent(direction(az, rng.uniform(*side_lean)), center, radii, rng.uniform(0.86, 1.0))
    start += rng.uniform(0, 360)
    for i in range(shoulders):
        az = start + 360 / shoulders * (i + rng.uniform(-0.25, 0.25))
        part.tangent(direction(az, rng.uniform(*shoulder_lean)), center, radii, rng.uniform(0.80, 0.95))
    part.tangent(direction(rng.uniform(0, 360), rng.uniform(*top_lean)), center, radii,
                 rng.uniform(*top_factor))
    return part


def box(rng, center, size, height, wall_lean=(0, 5), wall_yaw=5, top_tilt=(3, 7)):
    """Cliff block: four slightly crooked walls and a slightly tilted flat top."""
    part = Part()
    cx, cy = center
    half = (size[0] / 2, size[1] / 2, size[0] / 2, size[1] / 2)
    for i in range(4):
        az = 90 * i + rng.uniform(-wall_yaw, wall_yaw)
        n = direction(az, rng.uniform(*wall_lean))
        outward = direction(90 * i, 0)
        part.cut(n, Vector((cx, cy, 0.0)) + outward * half[i])
    top_normal = direction(rng.uniform(0, 360), 90 - rng.uniform(*top_tilt))
    part.cut(top_normal, (cx, cy, height))
    return part


# --------------------------------------------------------------------------
# The kit
# --------------------------------------------------------------------------

def boulder_a(rng):
    """Squat boulder with a broad, nearly flat top."""
    return [lump(rng, (0, 0, 0.06), (1.0, 0.82, 0.62), sides=5, shoulders=4,
                 shoulder_lean=(34, 50), top_lean=(82, 88), top_factor=(0.78, 0.86))]


def boulder_b(rng):
    """Tall boulder with a strongly slanted top."""
    return [lump(rng, (0, 0, 0.25), (0.78, 0.68, 1.45), sides=5, shoulders=3,
                 side_lean=(4, 12), shoulder_lean=(40, 58), top_lean=(62, 72),
                 top_factor=(0.80, 0.88))]


def boulder_c(rng):
    """Wedge: a long ramp rising to a short crest at the back."""
    part = box(rng, (0, 0), (2.0, 1.35), 1.2, wall_lean=(6, 14), wall_yaw=7, top_tilt=(4, 8))
    part.cut(direction(rng.uniform(-12, 12), 62), (0.15, 0, 0.78))  # the ramp
    part.chip(direction(-140, 30), 0.22)
    part.chip(direction(125, 38), 0.26)
    part.chip(direction(50, 12), 0.20)
    part.chip(direction(-60, 20), 0.16)
    return [part]


def boulder_d(rng):
    """Boulder split in two lumps by a V-shaped cleft."""
    big = lump(rng, (-0.42, 0.0, 0.1), (0.74, 0.82, 1.3), sides=5, shoulders=0,
               side_lean=(3, 10), top_lean=(72, 80), top_factor=(0.74, 0.82))
    big.cut(direction(rng.uniform(-10, 10), 20), (0.1, 0, 0))
    small = lump(rng, (0.58, 0.08, 0.05), (0.62, 0.66, 0.66), sides=4, shoulders=0,
                 top_lean=(72, 82))
    return [big, small]


def block_a(rng):
    """Long block."""
    part = box(rng, (0, 0), (2.0, 0.92), 0.9, wall_lean=(0, 3))
    part.chip(direction(32, 36), 0.34)
    part.chip(direction(-150, 30), 0.26)
    part.chip(direction(-84, 50), 0.16)
    part.chip(direction(146, 2), 0.22)
    return [part]


def block_b(rng):
    """Tall block."""
    part = box(rng, (0, 0), (1.5, 1.22), 2.0, wall_lean=(0, 3), top_tilt=(6, 10))
    part.chip(direction(40, 40), 0.42)
    part.chip(direction(-138, 30), 0.30)
    part.chip(direction(176, 52), 0.18)
    part.chip(direction(-40, 16), 0.34)
    part.chip(direction(128, 4), 0.18)
    return [part]


def block_c(rng):
    """Cube-ish block."""
    part = box(rng, (0, 0), (1.9, 1.7), 1.5, wall_lean=(0, 3))
    part.chip(direction(-40, 34), 0.44)
    part.chip(direction(135, 42), 0.30)
    part.chip(direction(48, 2), 0.28)
    part.chip(direction(4, 50), 0.16)
    part.chip(direction(-132, 10), 0.24)
    return [part]


def block_d(rng):
    """Stepped block: a low ledge in front of a taller back step."""
    low = box(rng, (0, 0), (2.0, 1.5), 0.7, wall_lean=(0, 3), top_tilt=(2, 5))
    low.chip(direction(35, 38), 0.26)
    low.chip(direction(-48, 4), 0.24)
    high = box(rng, (-0.36, 0.02), (1.16, 1.32), 1.5, wall_lean=(0, 3), top_tilt=(4, 8))
    high.chip(direction(-150, 38), 0.30)
    return [low, high]


def spire_a(rng):
    """Single leaning fang: steep on one side, a long sloping back."""
    part = Part()
    for az, lean, reach in ((5, 3, 0.95), (95, 8, 0.80), (185, 14, 1.0), (275, 6, 0.85),
                            (232, 12, 0.92), (48, 5, 0.98)):
        az += rng.uniform(-8, 8)
        part.cut(direction(az, lean), direction(az, 0) * reach)
    part.cut(direction(188, 32), (-0.35, 0.0, 2.6))  # long back of the tip
    part.cut(direction(20, 62), (0.7, 0.0, 4.1))  # blunt tip
    part.cut(direction(118, 28), (0.0, 0.44, 2.9))  # shoulder
    return [part]


def spire_b(rng):
    """Pinnacle with a shorter, chunky shard leaning against it."""
    main = Part()
    for i, lean in enumerate((5, 11, 10, 4)):
        az = 90 * i + 30 + rng.uniform(-12, 12)
        main.cut(direction(az, lean), Vector((-0.22, 0.05, 0.0)) + direction(az, 0) * rng.uniform(0.68, 0.8))
    main.cut(direction(-60, 40), (-0.2, 0.0, 4.4))
    main.cut(direction(150, 36), (-0.35, 0.15, 3.5))
    side = Part()
    for i, lean in enumerate((2, 8, 20, 10)):
        az = 90 * i - 10 + rng.uniform(-12, 12)
        side.cut(direction(az, lean), Vector((0.52, -0.12, 0.0)) + direction(az, 0) * rng.uniform(0.5, 0.6))
    side.cut(direction(150, 40), (0.6, -0.1, 2.5))
    side.cut(direction(-20, 62), (0.75, -0.1, 2.35))
    return [main, side]


def slab_a(rng):
    """Broad flat stone for a lake shore."""
    part = Part()
    for i in range(6):
        az = 60 * i + rng.uniform(-16, 16)
        part.tangent(direction(az, rng.uniform(14, 30)), (0, 0, 0), (1.0, 0.8, 0.5), rng.uniform(0.88, 1.0))
    part.cut(direction(rng.uniform(0, 360), 87), (0, 0, 0.34))
    return [part]


def slab_b(rng):
    """Narrow stepping stone with two cut corners."""
    part = box(rng, (0, 0), (2.0, 1.05), 0.3, wall_lean=(12, 24), wall_yaw=11, top_tilt=(2, 5))
    part.chip(direction(40, 14), 0.24)
    part.chip(direction(-145, 18), 0.18)
    return [part]


# name -> (recipe, seed, height above ground in metres or None to keep proportions)
KIT = {
    "Rock_Boulder_A": (boulder_a, 11, None),
    "Rock_Boulder_B": (boulder_b, 23, None),
    "Rock_Boulder_C": (boulder_c, 31, None),
    "Rock_Boulder_D": (boulder_d, 47, None),
    "Rock_Block_A": (block_a, 5, None),
    "Rock_Block_B": (block_b, 17, None),
    "Rock_Block_C": (block_c, 29, None),
    "Rock_Block_D": (block_d, 41, None),
    "Rock_Spire_A": (spire_a, 7, 4.8),
    "Rock_Spire_B": (spire_b, 19, 4.4),
    "Rock_Slab_A": (slab_a, 3, None),
    "Rock_Slab_B": (slab_b, 13, None),
}


# --------------------------------------------------------------------------
# Mesh construction
# --------------------------------------------------------------------------

def weld(points, distance):
    """Drop every point closer than `distance` to one already kept."""
    kept = []
    for p in points:
        if all((p - q).length > distance for q in kept):
            kept.append(p)
    return kept


def convex_hull(points):
    """Closed triangle mesh around `points`."""
    bm = bmesh.new()
    for p in points:
        bm.verts.new(p)
    bmesh.ops.convex_hull(bm, input=bm.verts[:])
    unused = [v for v in bm.verts if not v.link_faces]
    if unused:
        bmesh.ops.delete(bm, geom=unused, context='VERTS')
    return bm


def union(parts):
    """Boolean union of several closed bmeshes (they are freed)."""
    objects = []
    for i, part in enumerate(parts):
        mesh = bpy.data.meshes.new(f"_part{i}")
        part.to_mesh(mesh)
        part.free()
        obj = bpy.data.objects.new(mesh.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        objects.append(obj)
    base = objects[0]
    for other in objects[1:]:
        modifier = base.modifiers.new("Union", 'BOOLEAN')
        modifier.operation = 'UNION'
        modifier.solver = 'EXACT'
        modifier.object = other
    result = bmesh.new()
    result.from_object(base, bpy.context.evaluated_depsgraph_get())
    for obj in objects:
        mesh = obj.data
        bpy.data.objects.remove(obj)
        bpy.data.meshes.remove(mesh)
    # The seam between the parts can crowd corners together: weld them too.
    bmesh.ops.remove_doubles(result, verts=result.verts[:], dist=WELD_DISTANCE)
    return result


def retriangulate(bm):
    """Merge coplanar triangles, then split the flat polygons cleanly again."""
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.5), verts=bm.verts[:],
                             edges=bm.edges[:], delimit=set())
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    # A boolean union can leave needle triangles: collapse them.
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=SLIVER_WIDTH)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])


def normalise(bm, height):
    """Centre the footprint on the origin and scale it to FOOTPRINT metres.

    The ground (z = 0) stays where it is. With `height`, Z is scaled on its own
    so that the model rises exactly that far above the ground.
    """
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    top = max(v.co.z for v in bm.verts)
    scale = FOOTPRINT / max(max(xs) - min(xs), max(ys) - min(ys))
    scale_z = height / top if height else scale
    offset = Vector(((max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2, 0.0))
    for v in bm.verts:
        p = v.co - offset
        v.co = Vector((p.x * scale, p.y * scale, p.z * scale_z))


def build(name):
    """Build one model of the kit and return it as a bmesh."""
    recipe, seed, height = KIT[name]
    parts = recipe(random.Random(seed))
    top = max(p.z for part in parts for p in part.points(0.0))
    bottom = -BURIED_RATIO * top
    hulls = [convex_hull(weld(part.points(bottom), WELD_DISTANCE)) for part in parts]
    bm = union(hulls) if len(hulls) > 1 else hulls[0]
    normalise(bm, height)
    retriangulate(bm)
    return bm


def validate(name, bm, lenient=False):
    """Raise if the model breaks a rule the game relies on; return its stats.

    With `lenient` the problems are only printed, to look at a broken shape.
    """
    family = name.split("_")[1]
    problems = []
    triangles = len(bm.faces)
    low, high = BUDGETS[family]
    if not low <= triangles <= high:
        problems.append(f"{triangles} triangles, budget is {low}-{high}")
    if any(len(f.verts) != 3 for f in bm.faces):
        problems.append("not triangulated")
    if any(len(e.link_faces) != 2 or not e.is_manifold for e in bm.edges):
        problems.append("not watertight")
    if any(not v.is_manifold for v in bm.verts):
        problems.append("non-manifold vertex")
    smallest = min(f.calc_area() for f in bm.faces)
    if smallest < MIN_TRIANGLE_AREA:
        problems.append(f"degenerate triangle ({smallest:.5f} m2)")
    if bm.calc_volume(signed=True) <= 0:
        problems.append("normals point inwards")

    lo = Vector([min(v.co[i] for v in bm.verts) for i in range(3)])
    hi = Vector([max(v.co[i] for v in bm.verts) for i in range(3)])
    size = hi - lo
    if abs(max(size.x, size.y) - FOOTPRINT) > 1e-4:
        problems.append(f"footprint is {max(size.x, size.y):.3f} m")
    if abs(lo.x + hi.x) > 1e-4 or abs(lo.y + hi.y) > 1e-4:
        problems.append("footprint is not centred")
    buried = -lo.z / size.z
    if not 0.15 <= buried <= 0.20:
        problems.append(f"{buried:.0%} of the height is buried, expected 15-20 %")
    if family == "Spire" and not 4.0 <= hi.z <= 5.0:
        problems.append(f"spire is {hi.z:.2f} m tall, expected 4-5 m")
    if problems and not lenient:
        raise ValueError(f"{name}: " + "; ".join(problems))
    for problem in problems:
        print(f"{name}: INVALID, {problem}")
    return triangles, lo, hi


# --------------------------------------------------------------------------
# Scene objects and export
# --------------------------------------------------------------------------

def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def flat_material(name, srgb):
    material = bpy.data.materials.new(name)
    colour = tuple(srgb_to_linear(c) for c in srgb) + (1.0,)
    material.diffuse_color = colour
    material.roughness = 1.0
    if material.node_tree is None:  # Blender < 5.0
        material.use_nodes = True
    for node in material.node_tree.nodes:
        if node.type == 'BSDF_PRINCIPLED':
            node.inputs["Base Color"].default_value = colour
            node.inputs["Roughness"].default_value = 1.0
    return material


def make_object(name, bm, material):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    mesh.materials.append(material)
    for polygon in mesh.polygons:
        polygon.use_smooth = False
        polygon.material_index = 0
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def export_fbx(obj, path):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={'MESH'},
        apply_scale_options='FBX_SCALE_UNITS',
        bake_space_transform=True,
        axis_forward='-Z',
        axis_up='Y',
        mesh_smooth_type='FACE',
        use_mesh_modifiers=True,
        use_tspace=False,
        use_custom_props=False,
        bake_anim=False,
        add_leaf_bones=False,
    )


# --------------------------------------------------------------------------
# Contact sheet
# --------------------------------------------------------------------------

PREVIEW_PITCH = 35.0  # degrees below the horizon, like the game camera
PREVIEW_COLUMNS = 4
PREVIEW_COLUMN_STEP = 4.3
PREVIEW_ROWS = (  # (names, height of the row on screen, in metres)
    (("Rock_Boulder_A", "Rock_Boulder_B", "Rock_Boulder_C", "Rock_Boulder_D"), 4.2),
    (("Rock_Block_A", "Rock_Block_B", "Rock_Block_C", "Rock_Block_D"), 4.8),
    (("Rock_Spire_A", "Rock_Spire_B", "Rock_Slab_A", "Rock_Slab_B"), 6.2),
)


def render_preview(objects, path, yaw):
    """Render every model on a pale ground, seen like in the game."""
    scene = bpy.context.scene
    pitch = math.radians(PREVIEW_PITCH)
    view_rotation = (math.pi / 2 - pitch, 0.0, 0.0)  # looking along +Y, pitched down

    ground_mesh = bpy.data.meshes.new("Ground")
    ground_bm = bmesh.new()
    bmesh.ops.create_grid(ground_bm, x_segments=1, y_segments=1, size=200.0)
    ground_bm.to_mesh(ground_mesh)
    ground_bm.free()
    ground_mesh.materials.append(flat_material("Ground", (0.80, 0.84, 0.80)))
    scene.collection.objects.link(bpy.data.objects.new("Ground", ground_mesh))

    ink = flat_material("Ink", (0.12, 0.14, 0.16))
    total = sum(height for _, height in PREVIEW_ROWS)
    screen_y = total / 2
    for names, row_height in PREVIEW_ROWS:
        screen_y -= row_height
        ground_y = (screen_y + 1.1) / math.sin(pitch)  # screen offset -> distance on the ground
        for column, name in enumerate(names):
            x = (column - (PREVIEW_COLUMNS - 1) / 2) * PREVIEW_COLUMN_STEP
            obj = objects[name]
            obj.location = (x, ground_y, 0.0)
            obj.rotation_euler = (0.0, 0.0, math.radians(yaw))
            triangles = len(obj.data.polygons)
            curve = bpy.data.curves.new(name + "_Label", 'FONT')
            curve.body = f"{name[5:]}  {triangles} tris"
            curve.size = 0.36
            curve.align_x = 'CENTER'
            curve.materials.append(ink)
            label = bpy.data.objects.new(curve.name, curve)
            label.location = (x, ground_y - 1.75 / math.sin(pitch) * 0.55, 0.12)
            label.rotation_euler = view_rotation
            label.visible_shadow = False
            scene.collection.objects.link(label)

    camera_data = bpy.data.cameras.new("PreviewCamera")
    camera_data.type = 'ORTHO'
    camera_data.ortho_scale = PREVIEW_COLUMNS * PREVIEW_COLUMN_STEP + 1.0
    camera_data.clip_end = 500.0
    camera = bpy.data.objects.new("PreviewCamera", camera_data)
    camera.rotation_euler = view_rotation
    camera.location = Vector((0.0, 0.0, 0.0)) - Vector((0.0, math.cos(pitch), -math.sin(pitch))) * 100.0
    scene.collection.objects.link(camera)
    scene.camera = camera

    sun_data = bpy.data.lights.new("PreviewSun", 'SUN')
    sun_data.energy = 3.0
    sun_data.angle = math.radians(2.0)
    sun = bpy.data.objects.new("PreviewSun", sun_data)
    sun.rotation_euler = Vector((0.55, 0.25, -0.8)).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(sun)

    world = bpy.data.worlds.new("PreviewWorld")
    if world.node_tree is None:  # Blender < 5.0
        world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.78, 0.86, 1.0, 1.0)
    background.inputs["Strength"].default_value = 0.7
    scene.world = world

    scene.render.engine = 'BLENDER_EEVEE' if bpy.app.version >= (5, 0, 0) else 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x = 1800
    scene.render.resolution_y = round(1800 * total / camera_data.ortho_scale)
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'Standard'
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


# --------------------------------------------------------------------------

def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="Generate the rock kit")
    parser.add_argument("--out", default=DEFAULT_OUT_DIR)
    parser.add_argument("--preview")
    parser.add_argument("--preview-yaw", type=float, default=0.0)
    parser.add_argument("--lenient", action="store_true")
    args = parser.parse_args(argv)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(args.out, exist_ok=True)
    material = flat_material(MATERIAL_NAME, ROCK_SRGB)

    objects = {}
    for name in KIT:
        bm = build(name)
        triangles, lo, hi = validate(name, bm, args.lenient)
        obj = make_object(name, bm, material)
        bm.free()
        export_fbx(obj, os.path.join(args.out, name + ".fbx"))
        objects[name] = obj
        print(f"{name}: {triangles} tris, "
              f"min ({lo.x:.2f}, {lo.y:.2f}, {lo.z:.2f}) max ({hi.x:.2f}, {hi.y:.2f}, {hi.z:.2f})")

    if args.preview:
        render_preview(objects, os.path.abspath(args.preview), args.preview_yaw)


if __name__ == "__main__":
    main()
