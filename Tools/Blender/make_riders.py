"""Generate the low-poly rider (mountain bike, helmet and character) as one FBX.

Usage (from the repository root):

    Blender -b --python Tools/Blender/make_riders.py
    Blender -b --python Tools/Blender/make_riders.py -- --out <directory>
    Blender -b --python Tools/Blender/make_riders.py -- --preview <directory>

Every run rebuilds the model and overwrites <out>/Rider.fbx; <out> defaults to
Assets/Art/Riders. With --preview, PNG renders (rider-closeup.png,
rider-closeup-back.png, rider-side.png, rider-front.png, rider-game.png,
rider-game-close.png, rider-variants.png) are also written to <directory>,
which must be outside Assets/.

The model is an enduro rider standing on level pedals in the downhill "attack"
position: hips back, chest low, elbows out, left foot forward. It is drawn
chunky on purpose: the game shows riders 2.2 times life size from far above, so
the silhouette matters far more than detail, and anything thin would vanish.

Rider.fbx holds four mesh objects, so the game can spin the wheels and repaint
the parts on their own:

  * Frame       the bike without its wheels: frame, fork, bar, saddle, cranks
                and pedals. Origin on the ground between the wheels.
  * WheelFront  one wheel, its origin at its axle, placed at the front axle.
  * WheelRear   the same wheel, placed at the rear axle.
  * Body        the rider: helmet with peak and goggles, pack, limbs, shoes.
                Origin on the ground between the wheels, like Frame.

Axes. The model is life-size in metres and stands with both tyres touching the
ground plane at the origin. In Blender (Z up) the rider looks along -Y and its
left hand is on +X. The export uses the same settings as make_plants.py
(forward -Z, up Y, baked space transform), which turn Blender (x, y, z) into
FBX (x, z, -y); Unity then mirrors X on import, so in Unity the rider points
along +Z, stands along +Y and has its left hand on -X. A wheel rolls forward
when it turns about its local X axis (positive angle in Unity).

Everything below is written in "rider space" instead, which is easier to think
in: x to the rider's right, y forward, z up (right-handed). `to_blender` turns
that half a turn around Z when the meshes are created.

Conventions the Unity side relies on (the same as the scenery kit):
  * identity rotation and scale on every object; only the wheels are moved;
  * triangles only, flat shading, outward normals, no UVs, no vertex colours;
  * material slots named after swatches of the game's palette (the Swatch enum
    in PaletteAtlas.cs); the game picks the final tone per face itself.

Swatches. Besides existing swatches the model uses a few that the palette does
not have yet: they are listed in REQUESTED_SWATCHES with the ramp they are
meant to get, and the swatch check only holds the others against the enum.
VARIANTS lists colour variants of the rider as plain swatch substitutions, so
one FBX serves them all.

Written for Blender 5.x (tested with 5.3).
"""

import math
import os
import re
import sys

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

TAU = math.tau

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUTPUT_DIR = os.path.join(REPO_ROOT, "Assets", "Art", "Riders")
SWATCH_SOURCE = os.path.join(REPO_ROOT, "Assets", "Scripts", "Gameplay", "PaletteAtlas.cs")
FILE_NAME = "Rider.fbx"

# Swatches of the game's palette the model or its variants use, with their dark
# and light tones (copied from Palette.cs; they only serve the previews). Slot
# order on every object follows the order of these two dictionaries.
PALETTE_SWATCHES = {
    "Marker": ("#D4522A", "#F26B3A"),   # bike frame, goggle lens
    "Tyre": ("#2B2D35", "#4A4D57"),     # tyres, fork lowers, bar, saddle, pedals, gloves, goggle strap
    "Rock": ("#7E8084", "#B9B8B3"),     # bare metal: spokes, hubs, stanchions, cranks
    "Jersey": ("#2C62B4", "#3F86E0"),
    "Helmet": ("#D9D4C6", "#F8F5EC"),
    # Only reached through VARIANTS.
    "Water": ("#1F86AE", "#7FDDD2"),
    "Heather": ("#A672C2", "#E9A9C9"),
    "Blossom": ("#F4CF4E", "#FFFDF0"),
}

# Swatches the palette does not have yet: asked for, with the ramp they should get.
REQUESTED_SWATCHES = {
    "Skin": ("#C98A62", "#EDB98F"),      # forearms, calves, neck
    "Shorts": ("#39465A", "#55657F"),    # baggy shorts, slate blue
    "Pack": ("#B98524", "#E6B446"),      # backpack, mustard
    "Shoe": ("#BDB8AA", "#EDE9DD"),      # shoes, pale canvas
    # Only reached through VARIANTS.
    "JerseyRed": ("#B8362F", "#E2564A"),
    "SkinDeep": ("#6F4A36", "#96664A"),
}

# Colour variants: each one repaints the same model by swapping swatches, every
# face painted as the left-hand swatch taking the right-hand one instead. The
# swaps are not chained: in Sunny the helmet takes the real Marker, not Tyre.
VARIANTS = {
    "Classic": {},
    "Teal": {"Jersey": "Marker", "Marker": "Water", "Helmet": "Tyre", "Pack": "Shorts", "Shoe": "Tyre"},
    "Heather": {"Jersey": "Heather", "Marker": "Jersey", "Skin": "SkinDeep", "Pack": "Tyre"},
    "Sunny": {"Jersey": "Blossom", "Marker": "Tyre", "Helmet": "Marker", "Shorts": "Tyre", "Pack": "Water"},
    "Racer": {"Jersey": "JerseyRed", "Marker": "Blossom", "Helmet": "JerseyRed", "Shorts": "Tyre",
              "Pack": "Rock", "Shoe": "Tyre"},
}

# Inclusive triangle budgets. There will be many riders on a busy day.
TRIANGLE_BUDGETS = {
    "Frame": (150, 280),
    "WheelFront": (60, 100),
    "WheelRear": (60, 100),
    "Body": (180, 320),
}
TOTAL_BUDGET = (400, 700)

# --------------------------------------------------------------------------- #
# The bike and the pose, in rider space (x right, y forward, z up), in metres
# --------------------------------------------------------------------------- #

UP = Vector((0.0, 0.0, 1.0))
RIGHT = Vector((1.0, 0.0, 0.0))
FORWARD = Vector((0.0, 1.0, 0.0))


def side_point(forward, up, right=0.0):
    return Vector((right, forward, up))


WHEEL_RADIUS = 0.36
WHEEL_SIDES = 10
TYRE_HALF_WIDTH = 0.085
HUB_HALF_WIDTH = 0.1
REAR_AXLE = side_point(-0.56, WHEEL_RADIUS)
FRONT_AXLE = side_point(0.60, WHEEL_RADIUS)

CRANK = side_point(-0.05, 0.34)
CRANK_LENGTH = 0.17
HEAD_BOTTOM = side_point(0.405, 0.79)
HEAD_TOP = side_point(0.335, 0.945)
FORK_CROWN = side_point(0.42, 0.755)
FORK_HALF_WIDTH = 0.13
SEAT_CLUSTER = side_point(-0.21, 0.70)
SADDLE = side_point(-0.27, 0.80)
BAR = side_point(0.385, 1.015)
BAR_HALF_WIDTH = 0.39
STAY_HALF_WIDTH = 0.125

HIPS = side_point(-0.25, 0.99)
SHOULDERS = side_point(0.13, 1.33)
HEAD = side_point(0.27, 1.555)
HEAD_TILT = math.radians(-9.0)  # nose down: eyes on the trail ahead
HAND_HALF_WIDTH = 0.33
FOOT_HALF_WIDTH = 0.185

# --------------------------------------------------------------------------- #
# Geometry helpers
# --------------------------------------------------------------------------- #


class MeshBuilder:
    """Collects vertices and material-tagged triangles for one object.

    Every helper below emits triangles wound counter-clockwise when seen from
    outside, so normals point outward without a recalculation pass. The
    triangles come in shells (one per call to add_loft); `check_shells` proves
    the winding afterwards.
    """

    def __init__(self):
        self.vertices = []
        self.triangles = []
        self.materials = []
        self.shells = []  # (first triangle, is closed)

    def vertex(self, position):
        self.vertices.append(tuple(position))
        return len(self.vertices) - 1

    def triangle(self, a, b, c, material):
        self.triangles.append((a, b, c))
        self.materials.append(material)


def cross_axes(direction, hint=UP):
    """Two unit vectors across `direction`: `across` lies level (for the default
    hint) and `over` is the top side, with across x over = direction."""
    along = Vector(direction).normalized()
    across = Vector(hint).cross(along)
    if across.length < 1e-4:
        across = FORWARD.cross(along)
    across.normalize()
    return across, along.cross(across)


def box_ring(center, across, over, width, depth):
    """Four corners of a rectangle, counter-clockwise around across x over."""
    x, y = across * (width * 0.5), over * (depth * 0.5)
    return [center - x - y, center + x - y, center + x + y, center - x + y]


def add_loft(builder, rings, materials, caps=(True, True), start_apex=None, end_apex=None):
    """Skin stretched over a row of rings, each a list of the same number of points.

    Each ring must run counter-clockwise when seen from the next ring's side.

    materials   one name, or one entry per band between two rings; an entry may
                itself be a list giving each face of the band its own name.
    caps        whether the first and the last ring are closed by a flat face.
                Leave a cap out only where it is buried inside another part.
    start_apex, end_apex
                a point closing that end as a fan instead (takes over the cap).
    """
    count = len(rings[0])
    bands = len(rings) - 1
    if isinstance(materials, str):
        materials = [materials] * bands

    def face_material(band, face):
        entry = materials[band]
        return entry if isinstance(entry, str) else entry[face]

    first_triangle = len(builder.triangles)
    indices = [[builder.vertex(point) for point in ring] for ring in rings]
    for band in range(bands):
        lower, upper = indices[band], indices[band + 1]
        for i in range(count):
            j = (i + 1) % count
            material = face_material(band, i)
            builder.triangle(lower[i], lower[j], upper[j], material)
            builder.triangle(lower[i], upper[j], upper[i], material)

    first, last = indices[0], indices[-1]
    if start_apex is not None:
        apex = builder.vertex(start_apex)
        for i in range(count):
            builder.triangle(apex, first[(i + 1) % count], first[i], face_material(0, i))
    elif caps[0]:
        for i in range(1, count - 1):
            builder.triangle(first[0], first[i + 1], first[i], face_material(0, 0))
    if end_apex is not None:
        apex = builder.vertex(end_apex)
        for i in range(count):
            builder.triangle(apex, last[i], last[(i + 1) % count], face_material(bands - 1, i))
    elif caps[1]:
        for i in range(1, count - 1):
            builder.triangle(last[0], last[i], last[i + 1], face_material(bands - 1, 0))

    closed = (start_apex is not None or caps[0]) and (end_apex is not None or caps[1])
    builder.shells.append((first_triangle, closed))


def add_beam(builder, start, end, size, material, end_size=None, hint=UP, caps=(True, True)):
    """Box stretched between two points. `size` is (width, depth): the width runs
    level across the beam, the depth the other way; `end_size` tapers it."""
    start, end = Vector(start), Vector(end)
    across, over = cross_axes(end - start, hint)
    add_loft(builder, [box_ring(start, across, over, *size),
                       box_ring(end, across, over, *(end_size or size))], material, caps)


def bend(start, end, first, second, toward):
    """Where the joint of a two-bone limb sits (the knee, the elbow), given the
    length of both bones and the side the joint points to."""
    reach = end - start
    distance = min(reach.length, (first + second) * 0.999)
    along = reach.normalized()
    foot = (first * first - second * second + distance * distance) / (2.0 * distance)
    height = math.sqrt(max(first * first - foot * foot, 0.0))
    side = Vector(toward) - along * Vector(toward).dot(along)
    return start + along * foot + side.normalized() * height


# --------------------------------------------------------------------------- #
# The four objects
# --------------------------------------------------------------------------- #


def build_wheel():
    """One wheel around the origin, its axle along x.

    An open wheel: a fat tyre, three bars across it for six spokes, a hub. The
    two edges of the tread are half a step out of line, which facets the tread
    like knobs and rounds the wheel's outline for free. One corner of the tyre
    points straight down, so the wheel stands on z = -radius.
    """
    builder = MeshBuilder()
    inner = WHEEL_RADIUS * 0.64

    def ring(x, radius, lead):
        angles = [TAU * (i + lead) / WHEEL_SIDES for i in range(WHEEL_SIDES)]
        return [builder.vertex((x, radius * math.sin(angle), -radius * math.cos(angle))) for angle in angles]

    # The tyre's section is a triangle: the tread, and two flanks meeting on the rim.
    left, right, rim = ring(-TYRE_HALF_WIDTH, WHEEL_RADIUS, 0.0), ring(TYRE_HALF_WIDTH, WHEEL_RADIUS, 0.5), \
        ring(0.0, inner, 0.25)
    for lower, upper, leads in ((left, right, True), (right, rim, False), (rim, left, False)):
        for i in range(WHEEL_SIDES):
            j = (i + 1) % WHEEL_SIDES
            if leads:  # the upper ring runs ahead: cut each face the short way
                builder.triangle(lower[i], lower[j], upper[i], "Tyre")
                builder.triangle(lower[j], upper[j], upper[i], "Tyre")
            else:
                builder.triangle(lower[i], lower[j], upper[j], "Tyre")
                builder.triangle(lower[i], upper[j], upper[i], "Tyre")
    builder.shells.append((0, True))

    for spoke in range(3):
        angle = TAU * (spoke + 0.25) / 6.0
        reach = Vector((0.0, math.cos(angle), math.sin(angle))) * (inner + 0.03)
        add_beam(builder, -reach, reach, (0.05, 0.04), "Rock", hint=RIGHT, caps=(False, False))
    add_beam(builder, RIGHT * -HUB_HALF_WIDTH, RIGHT * HUB_HALF_WIDTH, (0.06, 0.06), "Rock", caps=(False, False))
    return builder


def build_frame():
    """The bike without its wheels."""
    builder = MeshBuilder()
    fork = (FORK_CROWN - FRONT_AXLE).normalized()

    # Front triangle. Thicker than a real frame: it has to read from far above.
    add_beam(builder, HEAD_BOTTOM - fork * 0.02, HEAD_TOP + fork * 0.02, (0.1, 0.1), "Marker")
    add_beam(builder, CRANK + side_point(-0.02, -0.03), HEAD_BOTTOM + side_point(-0.02, 0.0), (0.09, 0.115), "Marker")
    add_beam(builder, HEAD_TOP + side_point(0.0, -0.035), SEAT_CLUSTER + side_point(0.03, -0.04), (0.08, 0.09),
             "Marker", caps=(False, False))
    add_beam(builder, CRANK, SEAT_CLUSTER, (0.085, 0.095), "Marker")

    # Rear triangle, one stay above and one below the axle on each side of the wheel.
    for side in (-1.0, 1.0):
        axle = REAR_AXLE + RIGHT * (side * STAY_HALF_WIDTH)
        add_beam(builder, CRANK + RIGHT * (side * 0.085), axle + side_point(-0.045, 0.0), (0.055, 0.075), "Marker",
                 caps=(False, True))
        add_beam(builder, axle, SEAT_CLUSTER + side_point(0.03, -0.07, side * 0.06), (0.05, 0.06), "Marker")

    # Dropped seat post and saddle.
    post = (SADDLE - SEAT_CLUSTER).normalized()
    add_beam(builder, SEAT_CLUSTER - post * 0.04, SADDLE + post * 0.035, (0.05, 0.05), "Tyre", caps=(False, False))
    add_beam(builder, SADDLE + side_point(-0.15, 0.035), SADDLE + side_point(0.17, 0.02), (0.17, 0.05), "Tyre",
             end_size=(0.07, 0.04))

    # Suspension fork: dark lowers, bright stanchions, a crown across.
    for side in (-1.0, 1.0):
        axle = FRONT_AXLE + RIGHT * (side * FORK_HALF_WIDTH)
        crown = FORK_CROWN + RIGHT * (side * FORK_HALF_WIDTH)
        add_beam(builder, axle - fork * 0.05, axle + fork * 0.25, (0.075, 0.085), "Tyre")
        add_beam(builder, axle + fork * 0.2, crown, (0.05, 0.05), "Rock", caps=(False, False))
    add_beam(builder, FORK_CROWN - RIGHT * (FORK_HALF_WIDTH + 0.04), FORK_CROWN + RIGHT * (FORK_HALF_WIDTH + 0.04),
             (0.085, 0.06), "Tyre", hint=fork)

    # Stem and a wide bar.
    add_beam(builder, HEAD_TOP, BAR, (0.07, 0.065), "Tyre", end_size=(0.05, 0.05), caps=(True, False))
    add_beam(builder, BAR - RIGHT * BAR_HALF_WIDTH, BAR + RIGHT * BAR_HALF_WIDTH, (0.055, 0.055), "Tyre")

    # Cranks level, left pedal forward.
    add_beam(builder, CRANK - RIGHT * 0.115, CRANK + RIGHT * 0.115, (0.08, 0.08), "Tyre")
    for side in (-1.0, 1.0):
        pedal = CRANK + RIGHT * (side * 0.125) - FORWARD * (side * CRANK_LENGTH)
        add_beam(builder, CRANK + RIGHT * (side * 0.125), pedal, (0.04, 0.055), "Rock")
        add_beam(builder, pedal + RIGHT * (side * 0.01), pedal + RIGHT * (side * 0.13), (0.11, 0.035), "Tyre")
    return builder


def helmet_ring(height, half_width, front, back, bevel):
    """Outline of the helmet at one height, seen from above: a rectangle with its
    four corners cut, starting on the right side and running counter-clockwise.
    Faces in that order: right, front right, front, front left, left, back left,
    back, back right."""
    return [Vector((x, y, height)) for x, y in (
        (half_width, back + bevel), (half_width, front - bevel),
        (half_width - bevel, front), (-half_width + bevel, front),
        (-half_width, front - bevel), (-half_width, back + bevel),
        (-half_width + bevel, back), (half_width - bevel, back))]


def build_body():
    """The rider, standing on the pedals."""
    builder = MeshBuilder()

    # Torso: seat of the shorts, then the jersey up to the shoulders.
    spine = (SHOULDERS - HIPS).normalized()
    across, back = cross_axes(spine)
    torso = [(-0.1, 0.0, (0.3, 0.2)), (0.1, 0.01, (0.32, 0.22)), (0.34, 0.025, (0.37, 0.25)), (0.53, 0.0, (0.41, 0.17))]
    add_loft(builder, [box_ring(HIPS + spine * along + back * arch, across, back, *size)
                       for along, arch, size in torso], ["Shorts", "Jersey", "Jersey"])
    add_beam(builder, HIPS + spine * 0.1 + back * 0.17, HIPS + spine * 0.43 + back * 0.19, (0.27, 0.13), "Pack",
             end_size=(0.24, 0.11))

    # Full-face helmet: chin bar, goggles in the eye port, peak on top. It is
    # built upright around the head's centre, then tilted.
    place = Matrix.Translation(HEAD) @ Matrix.Rotation(HEAD_TILT, 4, "X")
    strap, lens = "Tyre", "Marker"
    rings = [helmet_ring(-0.19, 0.12, 0.17, -0.12, 0.05),
             helmet_ring(-0.11, 0.165, 0.235, -0.17, 0.06),
             helmet_ring(-0.03, 0.175, 0.2, -0.2, 0.06),
             helmet_ring(0.045, 0.175, 0.175, -0.205, 0.06),
             helmet_ring(0.135, 0.145, 0.13, -0.18, 0.065)]
    add_loft(builder, [[place @ point for point in ring] for ring in rings],
             ["Helmet", "Helmet", [strap, lens, lens, lens, strap, strap, strap, strap], "Helmet"],
             end_apex=place @ Vector((0.0, -0.03, 0.195)))
    add_beam(builder, place @ Vector((0.0, 0.07, 0.125)), place @ Vector((0.0, 0.315, 0.16)), (0.27, 0.04), "Helmet",
             end_size=(0.19, 0.03))
    add_beam(builder, SHOULDERS + side_point(-0.03, -0.05), HEAD + side_point(-0.03, -0.1), (0.13, 0.13), "Skin",
             caps=(False, False))

    for side in (-1.0, 1.0):
        out = RIGHT * side

        # Arm: short sleeve, bare forearm, glove on the grip. Elbows out.
        shoulder = SHOULDERS + out * 0.2 - spine * 0.04
        hand = BAR + out * HAND_HALF_WIDTH + UP * 0.02
        elbow = bend(shoulder, hand, 0.28, 0.27, out + UP * 0.25 - FORWARD * 0.15)
        upper = (elbow - shoulder).normalized()
        add_beam(builder, shoulder, elbow + upper * 0.03, (0.13, 0.13), "Jersey", end_size=(0.12, 0.12))
        add_beam(builder, elbow - upper * 0.03, hand, (0.095, 0.095), "Skin",
                 end_size=(0.085, 0.085), caps=(False, False))
        add_beam(builder, hand - FORWARD * 0.06, hand + FORWARD * 0.065, (0.11, 0.11), "Tyre")

        # Leg: baggy shorts to the knee, bare calf, shoe flat on the pedal.
        hip = HIPS + out * 0.1 - UP * 0.02
        pedal = CRANK + out * FOOT_HALF_WIDTH - FORWARD * (side * CRANK_LENGTH)
        ankle = pedal + side_point(-0.04, 0.075)
        knee = bend(hip, ankle, 0.37, 0.39, FORWARD + out * 0.25)
        thigh = (knee - hip).normalized()
        add_beam(builder, hip, knee + thigh * 0.05, (0.17, 0.17), "Shorts", end_size=(0.15, 0.15), hint=RIGHT)
        add_beam(builder, knee - thigh * 0.03, ankle, (0.115, 0.115), "Skin", end_size=(0.09, 0.09), hint=RIGHT,
                 caps=(False, False))
        add_beam(builder, pedal + side_point(-0.12, 0.07), pedal + side_point(0.14, 0.06), (0.115, 0.1), "Shoe",
                 end_size=(0.105, 0.075))
    return builder


def build_all():
    """Returns {object name: (MeshBuilder, origin in rider space)}."""
    origin = Vector((0.0, 0.0, 0.0))
    return {
        "Frame": (build_frame(), origin),
        "WheelFront": (build_wheel(), FRONT_AXLE),
        "WheelRear": (build_wheel(), REAR_AXLE),
        "Body": (build_body(), origin),
    }


# --------------------------------------------------------------------------- #
# Blender objects, checks and export
# --------------------------------------------------------------------------- #


def to_blender(point):
    """Rider space (x right, y forward, z up) to Blender, where the rider looks
    along -Y with its left hand on +X: half a turn around Z."""
    return Vector((-point[0], -point[1], point[2]))


def srgb_to_linear(value):
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def hex_to_linear_rgba(hex_color):
    return (*(srgb_to_linear(int(hex_color[i:i + 2], 16) / 255.0) for i in (1, 3, 5)), 1.0)


def preview_rgba(ramp, shade=0.6):
    """One tone of a swatch's dark-to-light ramp: 0 is its darkest, 1 its lightest."""
    dark, light = (tuple(int(tone[i:i + 2], 16) / 255.0 for i in (1, 3, 5)) for tone in ramp)
    return (*(srgb_to_linear(low + (high - low) * shade) for low, high in zip(dark, light)), 1.0)


def make_material(name, rgba):
    material = bpy.data.materials.new(name)
    material.diffuse_color = rgba  # viewport colour
    material.use_backface_culling = True  # previews then show holes the way Unity would
    shader = next(node for node in material.node_tree.nodes if node.bl_idname == "ShaderNodeBsdfPrincipled")
    shader.inputs["Base Color"].default_value = rgba
    shader.inputs["Roughness"].default_value = 1.0
    return material


def make_object(name, builder, origin, materials):
    """Turns a MeshBuilder into a flat-shaded mesh object linked to the scene."""
    used = [slot for slot in materials if slot in set(builder.materials)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([to_blender(vertex) for vertex in builder.vertices], [], builder.triangles)
    for slot in used:
        mesh.materials.append(materials[slot])
    mesh.polygons.foreach_set("material_index", [used.index(slot) for slot in builder.materials])
    mesh.polygons.foreach_set("use_smooth", [False] * len(mesh.polygons))
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    obj.location = to_blender(origin)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def check_shells(name, builder):
    """Proves the winding: every shell must be consistently wound, watertight
    unless it was built with a cap left out, and not inside out."""
    ends = [first for first, _ in builder.shells[1:]] + [len(builder.triangles)]
    for number, ((first, closed), end) in enumerate(zip(builder.shells, ends)):
        triangles = builder.triangles[first:end]
        edges = set()
        for triangle in triangles:
            for i in range(3):
                edge = (triangle[i], triangle[(i + 1) % 3])
                if edge in edges:
                    raise ValueError(f"{name}: shell {number} is not wound consistently")
                edges.add(edge)
        if closed and any((b, a) not in edges for a, b in edges):
            raise ValueError(f"{name}: shell {number} is not watertight")
        corners = [Vector(builder.vertices[index]) for triangle in triangles for index in triangle]
        middle = sum(corners, Vector()) / len(corners)
        volume = sum((a - middle).dot((b - middle).cross(c - middle))
                     for a, b, c in zip(corners[0::3], corners[1::3], corners[2::3]))
        if volume <= 0.0:
            raise ValueError(f"{name}: shell {number} is inside out")


# Slanted on purpose: a ray along an axis would graze the faces of the boxes.
INSIDE_RAYS = [Vector(ray).normalized() for ray in (
    (0.31, 0.2, 0.93), (-0.7, 0.1, -0.7), (0.1, -0.9, 0.42), (0.5, 0.5, -0.7), (-0.2, 0.8, 0.55))]


def check_open_ends(builders):
    """A shell built with a cap left out shows its inside unless that end is
    buried: every corner of an open end must lie inside another shell."""
    shells = []
    for name, (builder, origin) in builders.items():
        vertices = [Vector(vertex) + origin for vertex in builder.vertices]
        ends = [first for first, _ in builder.shells[1:]] + [len(builder.triangles)]
        for number, ((first, closed), end) in enumerate(zip(builder.shells, ends)):
            triangles = builder.triangles[first:end]
            shells.append((f"{name}: shell {number}", closed, vertices, triangles,
                           BVHTree.FromPolygons(vertices, triangles)))

    def inside(point, tree):
        # Count the walls crossed on the way out, along a few slanted rays: an open
        # shell can fool one ray, not most of them.
        votes = 0
        for ray in INSIDE_RAYS:
            start, crossed = point, 0
            while True:
                hit = tree.ray_cast(start, ray)[0]
                if hit is None:
                    break
                start, crossed = hit + ray * 1e-5, crossed + 1
            votes += crossed % 2
        return votes * 2 > len(INSIDE_RAYS)

    for label, closed, vertices, triangles, _ in shells:
        if closed:
            continue
        edges = {(triangle[i], triangle[(i + 1) % 3]) for triangle in triangles for i in range(3)}
        for corner in sorted({a for a, b in edges if (b, a) not in edges}):
            if not any(inside(vertices[corner], tree) for other, _, _, _, tree in shells if other != label):
                place = ", ".join(f"{value:.3f}" for value in vertices[corner])
                raise ValueError(f"{label} has an open end that is not buried, at ({place})")


def describe(obj):
    """Validates one object against the kit rules and returns a report line."""
    mesh = obj.data
    name = obj.name
    low, high = TRIANGLE_BUDGETS[name]
    triangles = len(mesh.polygons)
    if not low <= triangles <= high:
        raise ValueError(f"{name}: {triangles} triangles, budget is {low}-{high}")
    if any(len(polygon.vertices) != 3 for polygon in mesh.polygons):
        raise ValueError(f"{name}: not triangulated")
    if any(polygon.area < 1e-5 for polygon in mesh.polygons):
        raise ValueError(f"{name}: degenerate face")
    corners = [obj.matrix_world @ vertex.co for vertex in mesh.vertices]
    low_corner = [min(corner[i] for corner in corners) for i in range(3)]
    high_corner = [max(corner[i] for corner in corners) for i in range(3)]
    if low_corner[2] < -1e-4 or (name.startswith("Wheel") and low_corner[2] > 1e-4):
        raise ValueError(f"{name}: lowest point is {low_corner[2]:.3f}, the tyres must stand on z = 0")
    faces = {slot.name: 0 for slot in obj.material_slots}
    for polygon in mesh.polygons:
        faces[obj.material_slots[polygon.material_index].name] += 1
    origin = " ".join(f"{value:.3f}" for value in obj.location)
    box = " ".join(f"{axis}[{low_corner[i]:.2f}, {high_corner[i]:.2f}]" for i, axis in enumerate("xyz"))
    return f"{name:<11} {triangles:>3} tris  origin ({origin})  {box}  {faces}"


def check_swatches(used):
    """Every material slot must be named after a swatch, or the game rejects the
    model. Swatches the palette is still to get are listed apart and not held
    against the enum, but a name must not be both asked for and already there."""
    requested = sorted(name for name in used if name in REQUESTED_SWATCHES)
    if requested:
        print(f"Requested swatches (not in the palette yet): {', '.join(requested)}")
    for variant, swaps in VARIANTS.items():
        for name in list(swaps) + list(swaps.values()):
            if name not in PALETTE_SWATCHES and name not in REQUESTED_SWATCHES:
                raise ValueError(f"variant {variant}: {name} is neither a swatch nor a requested one")
    if not os.path.exists(SWATCH_SOURCE):
        print(f"Swatch names not checked: {SWATCH_SOURCE} not found")
        return
    with open(SWATCH_SOURCE, encoding="utf-8") as source:
        body = re.search(r"enum\s+Swatch\s*\{(.*?)\}", source.read(), re.DOTALL).group(1)
    swatches = set(re.findall(r"^\s*(\w+)\s*,?\s*$", body, re.MULTILINE))
    unknown = [name for name in PALETTE_SWATCHES if name not in swatches]
    if unknown:
        raise ValueError(f"no swatch of the palette is called {unknown}")
    granted = [name for name in REQUESTED_SWATCHES if name in swatches]
    if granted:
        print(f"Now in the palette, move them out of REQUESTED_SWATCHES: {', '.join(granted)}")


def export_fbx(objects, path):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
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

GAME_PITCH = math.radians(35.0)  # the game's isometric camera looks 35 degrees down
GAME_VIEW_HEIGHT = 28.0          # metres from top to bottom of the screen at the closest zoom
GAME_RIDER_SCALE = 2.2           # riders are drawn bigger than life
GAME_TRAIL_WIDTH = 2.4
MEADOW = "#7FA94E"
SOIL = "#9C6D47"


def place_rider(objects, location, heading=0.0, scale=1.0, variant=None, materials=None):
    """Copies the four objects under one empty. `heading` turns the rider
    counter-clockwise seen from above; at 0 it rides along -Y."""
    root = bpy.data.objects.new("PreviewRider", None)
    root.location = location
    root.rotation_euler = (0.0, 0.0, heading)
    root.scale = (scale, scale, scale)
    bpy.context.scene.collection.objects.link(root)
    copies = [root]
    for source in objects.values():
        mesh = source.data
        if variant:
            mesh = mesh.copy()
            for index, material in enumerate(mesh.materials):
                mesh.materials[index] = materials[VARIANTS[variant].get(material.name, material.name)]
        copy = bpy.data.objects.new(source.name + "_preview", mesh)
        copy.location = source.location
        copy.parent = root
        bpy.context.scene.collection.objects.link(copy)
        copies.append(copy)
    return copies


def add_slab(name, corners, height, rgba):
    """Flat preview ground: a four-cornered face at a given height."""
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([(x, y, height) for x, y in corners], [], [(0, 1, 2, 3)])
    mesh.materials.append(make_material(name, rgba))
    slab = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(slab)
    return slab


def render_preview(path, subjects, yaw, pitch, resolution, view_height=None, target=None, ground=MEADOW,
                   trails=()):
    """Renders `subjects` with an orthographic camera `pitch` down, turned `yaw`.

    view_height   metres from top to bottom of the picture; fitted to the
                  subjects when left out.
    trails        ((x, y), (x, y)) centre lines of trail strips laid on the ground.
    """
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    forward = Vector((math.sin(yaw) * math.cos(pitch), math.cos(yaw) * math.cos(pitch), -math.sin(pitch)))
    right = Vector((math.cos(yaw), -math.sin(yaw), 0.0))
    up = right.cross(forward)

    meshes = [obj for obj in subjects if obj.type == "MESH"]
    corners = [obj.matrix_world @ Vector(corner) for obj in meshes for corner in obj.bound_box]
    spans = [(min(c.dot(axis) for c in corners), max(c.dot(axis) for c in corners)) for axis in (right, up, forward)]
    middle = sum((axis * (low + high) / 2.0 for axis, (low, high) in zip((right, up, forward), spans)), Vector())
    width, tall = spans[0][1] - spans[0][0], spans[1][1] - spans[1][0]
    aspect = resolution[0] / resolution[1]
    if view_height is None:
        view_height = max(width / aspect, tall) * 1.1
    if target is not None:
        middle = Vector(target)

    extras = []
    camera = bpy.data.objects.new("PreviewCamera", bpy.data.cameras.new("PreviewCamera"))
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = view_height * max(aspect, 1.0)
    camera.data.clip_end = 1000.0
    camera.rotation_euler = forward.to_track_quat("-Z", "Y").to_euler()
    camera.location = middle - forward * 300.0
    extras.append(camera)

    # A late-morning sun from the side, as the game opens on.
    sun = bpy.data.objects.new("PreviewSun", bpy.data.lights.new("PreviewSun", "SUN"))
    sun.data.energy = 2.6
    sun.data.angle = math.radians(2.0)
    level = Vector((forward.x, forward.y, 0.0)).normalized()
    sun.rotation_euler = (right * 0.75 + level * 0.35 - Vector((0.0, 0.0, 0.75))).to_track_quat("-Z", "Y").to_euler()
    extras.append(sun)

    extras.append(add_slab("PreviewGround", [(-500, -500), (500, -500), (500, 500), (-500, 500)], 0.0,
                           hex_to_linear_rgba(ground)))
    for number, (start, end) in enumerate(trails):
        start, end = Vector(start), Vector(end)
        along = (end - start).normalized()
        half = Vector((-along.y, along.x)) * (GAME_TRAIL_WIDTH * 0.5)
        extras.append(add_slab(f"PreviewTrail{number}", [start - half, end - half, end + half, start + half],
                               0.004 * (number + 1), hex_to_linear_rgba(SOIL)))
    for obj in extras[:2]:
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


def render_previews(directory, objects, materials):
    os.makedirs(directory, exist_ok=True)
    for obj in objects.values():
        obj.hide_render = True

    def shot(file_name, riders, **settings):
        copies = [copy for rider in riders for copy in rider]
        render_preview(os.path.join(directory, file_name), copies, **settings)
        for copy in copies:
            bpy.data.objects.remove(copy)

    studio = "#C9CDD2"
    origin = (0.0, 0.0, 0.0)
    # Three quarter close-up from the front left and from the back right, then the
    # drive side and the front, level with the rider.
    shot("rider-closeup.png", [place_rider(objects, origin)], yaw=math.radians(40.0), pitch=math.radians(22.0),
         resolution=(1400, 1400), ground=studio)
    shot("rider-closeup-back.png", [place_rider(objects, origin)], yaw=math.radians(215.0), pitch=GAME_PITCH,
         resolution=(1400, 1400), ground=studio)
    shot("rider-side.png", [place_rider(objects, origin)], yaw=math.radians(90.0), pitch=0.0,
         resolution=(1400, 1400), ground=studio)
    shot("rider-front.png", [place_rider(objects, origin)], yaw=0.0, pitch=0.0,
         resolution=(1000, 1400), ground=studio)

    # As the game shows it: 2.2 times life size on trails 2.4 m wide, seen 35 degrees
    # down by a camera turned 45 degrees, 28 m of land from top to bottom of a
    # 1080-line screen. Four riders on a crossing, one for each way they can face.
    trails = [((-60.0, 0.0), (60.0, 0.0)), ((0.0, -60.0), (0.0, 60.0))]
    spots = [((0.0, -4.2), 0.0), ((4.2, 0.0), TAU * 0.25), ((0.0, 4.2), TAU * 0.5), ((-4.2, 0.0), TAU * 0.75)]

    def crossing():
        return [place_rider(objects, (x, y, 0.0), heading, GAME_RIDER_SCALE) for (x, y), heading in spots]

    shot("rider-game.png", crossing(), yaw=math.radians(45.0), pitch=GAME_PITCH, resolution=(1920, 1080),
         view_height=GAME_VIEW_HEIGHT, target=(0.0, 0.0, 2.2), trails=trails)
    shot("rider-game-close.png", crossing(), yaw=math.radians(45.0), pitch=GAME_PITCH, resolution=(1920, 1080),
         view_height=GAME_VIEW_HEIGHT / 3.0, target=(0.0, 0.0, 2.2), trails=trails)

    # The colour variants side by side.
    spacing = 2.3
    row = [place_rider(objects, ((index - (len(VARIANTS) - 1) / 2.0) * spacing, 0.0, 0.0), variant=variant,
                       materials=materials)
           for index, variant in enumerate(VARIANTS)]
    shot("rider-variants.png", row, yaw=math.radians(35.0), pitch=math.radians(28.0), resolution=(2400, 1000))


# --------------------------------------------------------------------------- #


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    output_directory = arguments[arguments.index("--out") + 1] if "--out" in arguments else OUTPUT_DIR
    preview_directory = arguments[arguments.index("--preview") + 1] if "--preview" in arguments else None

    bpy.ops.wm.read_factory_settings(use_empty=True)
    ramps = {**PALETTE_SWATCHES, **REQUESTED_SWATCHES}
    materials = {name: make_material(name, preview_rgba(ramp)) for name, ramp in ramps.items()}
    builders = build_all()
    for name, (builder, _) in builders.items():
        check_shells(name, builder)
    check_open_ends(builders)
    objects = {name: make_object(name, builder, origin, materials) for name, (builder, origin) in builders.items()}
    bpy.context.view_layer.update()

    check_swatches({slot.name for obj in objects.values() for slot in obj.material_slots})
    report = [describe(obj) for obj in objects.values()]  # raises before anything is written
    total = sum(len(obj.data.polygons) for obj in objects.values())
    if not TOTAL_BUDGET[0] <= total <= TOTAL_BUDGET[1]:
        raise ValueError(f"{total} triangles in all, budget is {TOTAL_BUDGET[0]}-{TOTAL_BUDGET[1]}")
    os.makedirs(output_directory, exist_ok=True)
    export_fbx(list(objects.values()), os.path.join(output_directory, FILE_NAME))
    print("\n".join(["", "Rider:"] + report + [f"{'Total':<11} {total:>3} tris"]))

    if preview_directory:
        render_previews(preview_directory, objects, materials)


if __name__ == "__main__":
    main()
