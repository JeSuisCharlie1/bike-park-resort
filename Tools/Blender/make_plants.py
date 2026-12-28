"""Generate the low-poly plant kit (alpine trees, bushes, dead wood, ground
dressing) as FBX files.

Usage (from the repository root):

    Blender -b --python Tools/Blender/make_plants.py
    Blender -b --python Tools/Blender/make_plants.py -- --preview <directory>
    Blender -b --python Tools/Blender/make_plants.py -- --only Grass,Reed
    Blender -b --python Tools/Blender/make_plants.py -- --out <directory>

Every run rebuilds all models from fixed seeds and overwrites
Assets/Art/Scenery/Plants/<Name>.fbx (or <directory>/<Name>.fbx with --out, to
look at a change before it reaches the game). With --only, every model is still
built and checked, but only the files whose name starts with one of the given
prefixes are written. With --preview, five PNG renders (plants-preview.png,
forest-preview.png, grove-preview.png, dressing-preview.png, meadow-preview.png)
are also written to <directory>, which must be outside Assets/.

Conventions the Unity side relies on:
  * one mesh object per file, named like the file, identity transform;
  * metres, Z up in Blender, origin at the centre of the trunk's foot (z = 0);
  * the trunk (or the bush body) continues ROOT_DEPTH below z = 0 so the model
    still meets the ground on a slope; ground dressing is small and roots
    shallower (see ROOT_DEPTHS), and a fallen log only sinks LOG_SINK;
  * a fallen log lies along the X axis, centred on the origin;
  * triangles only, flat shading, outward normals, no UVs, no vertex colours;
  * material slots named after swatches of the game's palette (the Swatch enum
    in PaletteAtlas.cs: Trunk, Birch, Pine, Leaf, Lime, Snow...); the game picks the
    final tone per face itself.

Written for Blender 5.x (tested with 5.3).
"""

import math
import os
import random
import re
import sys

import bpy
from mathutils import Vector

TAU = math.tau
GOLDEN_ANGLE = math.pi * (3.0 - math.sqrt(5.0))
ROOT_DEPTH = 0.6
# How deep the families that do not go down to ROOT_DEPTH reach, by name prefix.
ROOT_DEPTHS = {
    "Grass": 0.25,
    "Reed": 0.3,
    "Stump": 0.4,
    "Log": 0.1,
}
LOG_SINK = ROOT_DEPTHS["Log"]

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUTPUT_DIR = os.path.join(REPO_ROOT, "Assets", "Art", "Scenery", "Plants")
SWATCH_SOURCE = os.path.join(REPO_ROOT, "Assets", "Scripts", "Gameplay", "PaletteAtlas.cs")

# Slot order on every model follows this dictionary's order. Every name must be
# a swatch of the game's palette; the colours only serve the previews.
MATERIAL_COLORS = {
    "Trunk": "#6E4C36",
    "Pine": "#2F6B45",
    "Leaf": "#7BAA4B",
    "Lime": "#A9CC5D",         # young foliage: the paler green of some crowns, and of birches
    "Birch": "#D9D0C0",        # pale bark
    "Snow": "#F4F8FB",
    "Alpine": "#A3B062",       # dry grass, reed leaves
    "ForestFloor": "#4E7838",  # moss
    "Sand": "#D8CAA0",         # sawn wood
    "Soil": "#9C6D47",         # torn, weathered wood
    "Blossom": "#FAE69F",
}

# Inclusive triangle budgets, looked up by the first matching name prefix. They
# are tight on purpose: a wooded map stamps about ten thousand of these.
TRIANGLE_BUDGETS = {
    "Pine_Snowy": (44, 52),
    "Pine": (26, 44),
    "Broadleaf": (48, 60),
    "Bush": (18, 24),
    "Deadwood": (14, 22),
    "Grass": (15, 30),
    "Reed": (30, 60),
    "Stump": (20, 50),
    "Log": (36, 80),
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


def add_trunk(builder, axis, profile, tip_z, sides=4, phase=0.0, material="Trunk"):
    """Tapered trunk: rings given as (z, radius), closed by a point at tip_z.

    The first ring belongs below ground; the tip is meant to end up hidden in
    the crown, which is why a point (the cheapest closure) is enough. The rings
    stay level whatever the axis does, so a bend costs one ring and no more.
    """
    rings = [add_ring(builder, axis(z), radius, z, sides, phase) for z, radius in profile]
    for lower, upper in zip(rings, rings[1:]):
        add_band(builder, lower, upper, material)
    tip = builder.vertex((*axis(tip_z), tip_z))
    add_fan(builder, tip, rings[-1], material)


def bent_axis(knots):
    """Trunk axis running from the origin through `knots` (x, y, z), bottom to top.

    Straight between two knots, and below ground it carries on the way it
    leaves it, so the foot is at the origin however much the trunk leans.
    """
    points = [(0.0, 0.0, 0.0)] + list(knots)

    def axis(z):
        for low, high in zip(points, points[1:]):
            if z <= high[2] or high is points[-1]:
                t = (z - low[2]) / (high[2] - low[2])
                return (low[0] + (high[0] - low[0]) * t, low[1] + (high[1] - low[1]) * t)

    return axis


def add_stub(builder, origin, heading, rise, length, radius, material="Trunk"):
    """Dead branch stub: a three-sided spike whose open base sits inside the trunk."""
    direction = Vector((math.cos(heading), math.sin(heading), rise)).normalized()
    side = direction.orthogonal().normalized()
    up = direction.cross(side)
    start = Vector(origin)
    base = [
        builder.vertex(start + (side * math.cos(TAU * i / 3) + up * math.sin(TAU * i / 3)) * radius)
        for i in range(3)
    ]
    add_fan(builder, builder.vertex(start + direction * length), base, material)


def add_limb(builder, start, end, radius, material="Trunk"):
    """Limb forking off a trunk: a stub from `start`, on the trunk's axis, to `end`,
    which is meant to end up hidden in the lump of leaves it carries."""
    reach = Vector(end) - Vector(start)
    add_stub(builder, start, math.atan2(reach.y, reach.x), reach.z / math.hypot(reach.x, reach.y),
             reach.length, radius, material)


def add_spruce_tier(builder, rng, center, rim_z, apex, radius, tips, lopsided=0.0, snow=None):
    """One skirt of a conifer: a wide cone with a few big facets and a zigzag hem.

    The rim alternates between "tips" (far out, drooping) and "notches" (lifted,
    and pulled in just enough to crease the cone), each with its own random
    offsets: from far away the tier reads as one angular shape whose lower edge
    hangs unevenly, not as a star. `lopsided` stretches the tier towards one
    random side. Costs 2 triangles per tip, 4 with a snow fringe.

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
    lift_range = tier_height * 0.05, tier_height * 0.12

    def reach(angle):
        return radius * (1.0 + lopsided * math.cos(angle - heavy_side))

    apex_index = builder.vertex(apex)
    tip_points, rim = [], []
    for i in range(tips):
        tip_angle = phase + (i + rng.uniform(-0.2, 0.2)) * TAU / tips
        tip = polar(center, tip_angle, reach(tip_angle) * rng.uniform(0.92, 1.14),
                    rim_z - radius * rng.uniform(0.08, 0.32))
        notch_angle = phase + (i + 0.5 + rng.uniform(-0.1, 0.1)) * TAU / tips
        notch = polar(center, notch_angle, reach(notch_angle) * rng.uniform(0.76, 0.9),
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


def add_lump(builder, rng, center, radii, sides, material, jitter=0.14, flat=False):
    """Closed faceted blob (an icosahedron when sides == 5) for leafy crowns.

    The topmost vertex is not jittered so crown heights stay exact.
    flat  closes the underside with a cap across the lower ring instead of a
          point: 2 triangles less, and nothing the game's camera could tell on
          a lump wider than tall, whose underside it never sees from above.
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
    add_fan(builder, top, upper, material)
    for i in range(sides):
        j = (i + 1) % sides
        builder.triangle(upper[i], lower[i], upper[j], material)
        builder.triangle(upper[j], lower[i], lower[j], material)
    if flat:
        for i in range(1, sides - 1):
            builder.triangle(lower[0], lower[i + 1], lower[i], material)
    else:
        add_fan(builder, builder.vertex((cx, cy, cz - rz * 0.92)), lower[::-1], material)


def add_mound(builder, rng, center, radius, height, sides, material, belly=True):
    """Bush body: a chunky faceted dome, its belly about half-way up, whose open
    foot is buried ROOT_DEPTH deep.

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
                             radius * rng.uniform(0.85, 1.15), height * rng.uniform(0.38, 0.6)))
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


def add_spike(builder, rng, foot, radius, tip, material):
    """Grass blade or reed stem: three faces from a level, buried foot up to a point.

    Returns the tip's vertex index.
    """
    base = add_ring(builder, foot[:2], radius, foot[2], 3, rng.uniform(0.0, TAU))
    apex = builder.vertex(tip)
    add_fan(builder, apex, base, material)
    return apex


def add_broken_branch(builder, origin, heading, rise, lengths, radius):
    """Broken branch of a fallen trunk: a short three-sided prism that thins out
    and ends in one slanted face, its open base inside the trunk (7 triangles).

    lengths  how far each of the three edges runs before the break.
    """
    direction = Vector((math.cos(heading), math.sin(heading), rise)).normalized()
    side = direction.orthogonal().normalized()
    up = direction.cross(side)
    start = Vector(origin)
    spokes = [side * math.cos(TAU * i / 3) + up * math.sin(TAU * i / 3) for i in range(3)]
    base = [builder.vertex(start + spoke * radius) for spoke in spokes]
    end = [builder.vertex(start + spoke * radius * 0.6 + direction * length)
           for spoke, length in zip(spokes, lengths)]
    add_band(builder, base, end, "Trunk")
    builder.triangle(end[0], end[1], end[2], "Trunk")


def add_root(builder, heading, trunk_radius, top_z, reach, depth):
    """Flared root: a ridge running from the side of a stump down into the ground.

    Two faces only; the underside is underground and left open.
    """
    top = builder.vertex(polar((0.0, 0.0), heading, trunk_radius * 0.7, top_z))
    left = builder.vertex(polar((0.0, 0.0), heading + 0.7, trunk_radius * 1.05, -depth))
    right = builder.vertex(polar((0.0, 0.0), heading - 0.7, trunk_radius * 1.05, -depth))
    toe = builder.vertex(polar((0.0, 0.0), heading, reach, -depth * 0.4))
    builder.triangle(top, right, toe, "Trunk")
    builder.triangle(top, toe, left, "Trunk")


# --------------------------------------------------------------------------- #
# Models
# --------------------------------------------------------------------------- #


def build_conifer(seed, height, crown_base, crown_radius, trunk_radius, tips,
                  overlap=0.5, taper=0.85, shrink=0.86, lean=0.03, irregularity=0.1,
                  lopsided=0.08, top_width=0.42, snowy=False, bare_trunk=False, trunk_sides=4, stubs=()):
    """Spruce-like conifer: a trunk and a stack of wide, stepped skirts.

    tips          star points per tier, bottom to top (so len(tips) tiers).
    overlap       how far a tier's apex reaches into the tier above, as a share
                  of that tier's height; negative leaves trunk visible between.
    taper         crown profile exponent (1 = straight cone, lower = fuller).
    shrink        height ratio between one tier and the one below it.
    lean          horizontal drift of the trunk per metre of height.
    irregularity  random spread of tier radius and of tier centre offset.
    lopsided      how far a tier is stretched to one random side (fades upward).
    top_width     widest the top tier may be, as a share of its height.
    bare_trunk    the trunk shows below/between tiers and needs a real taper.
    stubs         dead branch stubs on a bare trunk, as (height, heading, length).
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
    for z, heading, length in stubs:
        add_stub(builder, (*axis(z), z), heading, 0.5, length, trunk_radius * 0.38)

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
            radius = min(radius, top_width * (height - rim_z))  # pointed tip, whatever the crown profile
        offset_heading = rng.uniform(0.0, TAU)
        offset = radius * irregularity * rng.uniform(0.0, 1.0)
        ax, ay = axis(rim_z)
        center = (ax + math.cos(offset_heading) * offset, ay + math.sin(offset_heading) * offset)
        snow = ("full" if k == count - 1 else "fringe") if snowy else None
        add_spruce_tier(builder, rng, center, rim_z, (*axis(apex_z), apex_z), radius, tips[k],
                        lopsided=lopsided * profile_share, snow=snow)
    return builder


def build_broadleaf(seed, trunk_radius, trunk, lumps, limbs=(), bark="Trunk", trunk_sides=4):
    """Broadleaved tree: a thin, bent trunk under a crown of a few big lumps.

    trunk  knots (x, y, z) of the trunk's axis above the foot: one ring per
           knot, the last knot being the tip hidden in the crown.
    lumps  (center, radii, sides, material), the first one on top. Big, few and
           of different sizes: the crown must never read as one neat ball.
           Those wider than tall get a flat underside (see add_lump).
    limbs  (z, lump): a limb leaving the trunk at height z for that lump's heart.
    """
    rng = random.Random(seed)
    builder = MeshBuilder()
    axis = bent_axis(trunk)
    tip_z = trunk[-1][2]
    profile = [(-ROOT_DEPTH, trunk_radius * 1.15)]
    profile += [(z, trunk_radius * (1.0 - 0.45 * z / tip_z)) for _, _, z in trunk[:-1]]
    add_trunk(builder, axis, profile, tip_z=tip_z, sides=trunk_sides, material=bark)
    for z, lump in limbs:
        add_limb(builder, (*axis(z), z), lumps[lump][0], trunk_radius * (1.0 - 0.45 * z / tip_z) * 0.8, bark)
    for center, radii, sides, material in lumps:
        add_lump(builder, rng, center, radii, sides, material, jitter=0.2,
                 flat=radii[2] <= min(radii[0], radii[1]))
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


def build_grass(seed, height, spread, blades, flowers=0, width=0.12):
    """Tuft of tall grass: spikes fanning out of one foot, the tallest in the middle.

    blades   material of each blade, from the middle of the tuft outward.
    flowers  how many thin upright stalks carry a flower head (4 triangles each)
             on top of their 3; the first one sets the tuft's height.
    width    how wide a blade is where it leaves the ground.
    """
    rng = random.Random(seed)
    builder = MeshBuilder()
    depth = ROOT_DEPTHS["Grass"]
    turn = rng.uniform(0.0, TAU)

    for i in range(flowers):
        angle = turn + i * TAU / max(flowers, 1) + rng.uniform(-0.4, 0.4)
        top_z = height if i == 0 else height * rng.uniform(0.8, 0.9)
        head_radius = rng.uniform(0.075, 0.09)
        foot = polar((0.0, 0.0), angle, spread * 0.06, -depth)
        top = polar((0.0, 0.0), angle, spread * rng.uniform(0.12, 0.2), top_z)
        add_spike(builder, rng, foot, width * 0.4, lerp3(foot, top, 0.97), "Alpine")
        # The head: a cup standing on its point, closed by one face looking up.
        cup = builder.vertex(lerp3(foot, top, (top_z - head_radius * 1.5 + depth) / (top_z + depth)))
        rim = add_ring(builder, top[:2], head_radius, top_z, 3, rng.uniform(0.0, TAU))
        for a in range(3):
            builder.triangle(cup, rim[(a + 1) % 3], rim[a], "Blossom")
        builder.triangle(rim[0], rim[1], rim[2], "Blossom")

    count = len(blades)
    for i, material in enumerate(blades):
        share = i / (count - 1)  # 0 in the middle of the tuft, 1 on its rim
        angle = turn + 1.0 + i * GOLDEN_ANGLE + rng.uniform(-0.25, 0.25)
        tallest = i == 0 and flowers == 0
        top_z = height if tallest else height * (0.95 - 0.42 * share) * rng.uniform(0.88, 1.08)
        reach = spread * 0.5 * (1.0 if i == count - 1 else (0.22 + 0.78 * share) * rng.uniform(0.85, 1.0))
        foot = polar((0.0, 0.0), angle, reach * 0.22, -depth)
        # The foot is buried: widen it so the blade has its width at ground level.
        radius = width * rng.uniform(0.85, 1.15) / math.sqrt(3.0) * (top_z + depth) / top_z
        add_spike(builder, rng, foot, radius, polar((0.0, 0.0), angle + rng.uniform(-0.3, 0.3), reach, top_z),
                  material)
    return builder


def build_reeds(seed, height, spread, stems, heads):
    """Clump of lakeside reeds: thin upright stems, the tallest ones in the middle
    carrying a dark cattail head (6 triangles), shorter leaning leaves around."""
    rng = random.Random(seed)
    builder = MeshBuilder()
    depth = ROOT_DEPTHS["Reed"]
    turn = rng.uniform(0.0, TAU)
    for i in range(stems):
        share = i / (stems - 1)
        angle = turn + i * GOLDEN_ANGLE + rng.uniform(-0.3, 0.3)
        headed = i < heads
        top_z = height if i == 0 else height * (0.95 - 0.35 * share) * rng.uniform(0.9, 1.08)
        foot = polar((0.0, 0.0), angle, spread * 0.5 * 0.6 * math.sqrt(share), -depth)
        lean = top_z * (rng.uniform(0.02, 0.07) if headed else rng.uniform(0.08, 0.2))
        tip = (foot[0] + math.cos(angle) * lean, foot[1] + math.sin(angle) * lean, top_z)
        if i == stems - 1:
            tip = polar((0.0, 0.0), angle, spread * 0.5, top_z)
        material = "Leaf" if headed or i % 2 == 0 else "Alpine"
        add_spike(builder, rng, foot, rng.uniform(0.055, 0.065) if headed else rng.uniform(0.065, 0.085),
                  tip, material)
        if not headed:
            continue
        # The head: a long diamond threaded on the stem, whose tip sticks out above it.
        low = lerp3(foot, tip, (top_z * 0.58 + depth) / (top_z + depth))
        middle = lerp3(foot, tip, (top_z * 0.7 + depth) / (top_z + depth))
        high = builder.vertex(lerp3(foot, tip, (top_z * 0.9 + depth) / (top_z + depth)))
        girdle = add_ring(builder, middle[:2], rng.uniform(0.085, 0.1), middle[2], 3, rng.uniform(0.0, TAU))
        bottom = builder.vertex(low)
        add_fan(builder, high, girdle, "Trunk")
        for a in range(3):
            builder.triangle(bottom, girdle[(a + 1) % 3], girdle[a], "Trunk")
    return builder


def build_stump(seed, height, trunk_radius, reach, roots, sides=6, snapped=False):
    """Tree stump: a short tapered column, flared roots, and a pale top.

    reach    how far the roots run from the axis.
    snapped  False: sawn, a slightly tilted cut (Sand). True: broken off, the rim
             a crown of splinters around a hollow (Soil).
    """
    rng = random.Random(seed)
    builder = MeshBuilder()
    depth = ROOT_DEPTHS["Stump"]
    phase = rng.uniform(0.0, TAU)
    foot = add_ring(builder, (0.0, 0.0), trunk_radius * 1.25, -depth, sides, phase)
    splinter = rng.randrange(sides)
    top = []
    for i in range(sides):
        if snapped:
            tooth = (i - splinter) % 2 == 0
            z = height if i == splinter else height * (rng.uniform(0.78, 0.95) if tooth else rng.uniform(0.56, 0.68))
        else:
            z = height - height * 0.16 * (1.0 - math.cos(TAU * (i - splinter) / sides)) / 2.0
        top.append(builder.vertex(polar((0.0, 0.0), phase + TAU * i / sides,
                                        trunk_radius * rng.uniform(0.82, 0.98), z)))
    add_band(builder, foot, top, "Trunk")
    if snapped:
        add_fan(builder, builder.vertex((0.0, 0.0, height * 0.5)), top, "Soil")
    else:
        for i in range(1, sides - 1):
            builder.triangle(top[0], top[i], top[i + 1], "Sand")

    heading = rng.uniform(0.0, TAU)
    for i in range(roots):
        add_root(builder, heading + (i + rng.uniform(-0.22, 0.22)) * TAU / roots, trunk_radius,
                 min(height * rng.uniform(0.4, 0.6), 0.36), reach if i == 0 else reach * rng.uniform(0.75, 0.95),
                 depth)
    return builder


def build_log(seed, length, radius, sides, stubs, taper=0.75, bends=1, snapped=False, moss=False):
    """Fallen trunk lying along X, centred on the origin, sunk LOG_SINK into the ground.

    The butt end (-X, the thick one) is sawn; the other end is sawn too, or
    snapped off into splinters around a hollow.
    bends  rings between the two ends, each a little off the axis.
    moss   an uneven patch of the thick end's top is overgrown.
    """
    rng = random.Random(seed)
    builder = MeshBuilder()
    # One face looks (almost) straight up: face 0, which is where moss grows.
    phase = TAU / 4.0 - TAU / (2.0 * sides) + rng.uniform(-0.15, 0.15)
    half = length / 2.0
    stations = [-half] + [half * (2.0 * (k + 1) / (bends + 1) - 1.0 + rng.uniform(-0.15, 0.15))
                          for k in range(bends)] + [half]

    def girth(x):
        return radius * (1.0 + (taper - 1.0) * (x + half) / length)

    splinter = rng.randrange(sides)
    rings, centers = [], []
    for k, x in enumerate(stations):
        end = k in (0, len(stations) - 1)
        center = (x, 0.0 if end else rng.uniform(-0.14, 0.14), girth(x) - LOG_SINK)
        ring = []
        for i in range(sides):
            angle = phase + TAU * i / sides
            reach = girth(x) * rng.uniform(0.9, 1.08)
            pull = rng.uniform(0.15, 0.7) if snapped and k == len(stations) - 1 and i != splinter else 0.0
            ring.append(builder.vertex((x - pull, center[1] + math.cos(angle) * reach,
                                        center[2] + math.sin(angle) * reach)))
        rings.append(ring)
        centers.append(center)

    for k, (lower, upper) in enumerate(zip(rings, rings[1:])):
        for i in range(sides):
            j = (i + 1) % sides
            # Moss: the top face of the first stretch, and half faces around it.
            near = moss and (i == 0 and k <= 1 or i == 1 and k == 0)
            far = moss and i == 0 and k == 0
            builder.triangle(lower[i], lower[j], upper[j], "ForestFloor" if near else "Trunk")
            builder.triangle(lower[i], upper[j], upper[i], "ForestFloor" if far else "Trunk")

    butt = builder.vertex(centers[0])
    for i in range(sides):
        builder.triangle(butt, rings[0][(i + 1) % sides], rings[0][i], "Sand")
    if snapped:
        x, y, z = centers[-1]
        add_fan(builder, builder.vertex((x - 0.75, y, z)), rings[-1], "Soil")
    else:
        add_fan(builder, builder.vertex(centers[-1]), rings[-1], "Sand")

    # Broken branches, on alternating sides, never pointing into the ground.
    side = rng.choice((-1.0, 1.0))
    for k in range(stubs):
        x = half * (2.0 * (k + 0.5) / stubs - 1.0) * 0.72 + rng.uniform(-0.3, 0.3)
        heading = side * (TAU / 4.0 + rng.uniform(-0.6, 0.6))
        reach = girth(x) + rng.uniform(0.25, 0.5)
        add_broken_branch(builder, (x, 0.0, girth(x) - LOG_SINK), heading, rng.uniform(0.45, 1.6),
                          [reach * share for share in (1.0, rng.uniform(0.7, 0.85), rng.uniform(0.8, 0.95))],
                          rng.uniform(0.13, 0.17))
        side = -side

    # Settle the log: whatever the bark's bumps, its underside sinks exactly LOG_SINK.
    drop = min(vertex[2] for vertex in builder.vertices) + LOG_SINK
    builder.vertices = [(x, y, z - drop) for x, y, z in builder.vertices]
    return builder


def build_all():
    """Returns {name: MeshBuilder} in kit order."""
    return {
        # Tall: the only conifer that affords a fourth tier.
        "Pine_A": build_conifer(seed=11, height=14.0, crown_base=3.4, crown_radius=3.1,
                                trunk_radius=0.38, tips=(5, 4, 4, 3), overlap=0.3, taper=0.8),
        # Medium and fuller.
        "Pine_B": build_conifer(seed=23, height=11.0, crown_base=3.3, crown_radius=3.0,
                                trunk_radius=0.34, tips=(5, 4, 4), overlap=0.3, taper=0.75),
        # Young and short.
        "Pine_C": build_conifer(seed=37, height=7.0, crown_base=2.4, crown_radius=2.0,
                                trunk_radius=0.24, tips=(4, 4, 3), overlap=0.3, taper=0.75, shrink=0.9),
        # Old: bare lower trunk, lopsided crown of flat tiers.
        "Pine_D": build_conifer(seed=61, height=15.0, crown_base=5.6, crown_radius=3.0,
                                trunk_radius=0.38, tips=(5, 4, 4), overlap=0.2, taper=0.75,
                                shrink=0.9, lean=0.045, irregularity=0.2, lopsided=0.22,
                                bare_trunk=True, stubs=((4.2, 0.8, 1.1),)),
        # Tall trunks: a long bare pole and a small crown at the very top.
        "Pine_E": build_conifer(seed=73, height=15.5, crown_base=10.6, crown_radius=2.6,
                                trunk_radius=0.36, tips=(5, 4), overlap=0.3, taper=0.7,
                                lean=0.03, lopsided=0.2, top_width=0.5, bare_trunk=True,
                                stubs=((6.5, 2.2, 1.0), (8.6, 5.0, 0.8))),
        # Stocky high-ground conifers carrying snow.
        "Pine_Snowy_A": build_conifer(seed=53, height=9.0, crown_base=2.8, crown_radius=2.6,
                                      trunk_radius=0.3, tips=(5, 4, 3), overlap=0.3, taper=0.75, snowy=True),
        "Pine_Snowy_B": build_conifer(seed=67, height=12.0, crown_base=3.3, crown_radius=3.0,
                                      trunk_radius=0.34, tips=(5, 4, 4), overlap=0.3, taper=0.75, snowy=True),
        # Spreading: the trunk forks under a crown much wider than tall.
        "Broadleaf_A": build_broadleaf(seed=71, trunk_radius=0.26, trunk_sides=3,
                                       trunk=[(0.3, 0.1, 1.8), (-1.2, -0.2, 4.4)], lumps=[
            ((0.4, 0.5, 5.1), (2.8, 2.3, 1.9), 5, "Leaf"),
            ((-2.1, -0.6, 4.2), (2.1, 2.0, 1.6), 4, "Leaf"),
            ((2.1, -1.3, 4.0), (1.9, 1.7, 1.4), 4, "Leaf"),
        ], limbs=[(2.0, 2)]),
        # Tall and leaning, in the paler green.
        "Broadleaf_B": build_broadleaf(seed=83, trunk_radius=0.3, trunk_sides=3,
                                       trunk=[(0.5, 0.2, 2.8), (0.3, 0.6, 6.6)], lumps=[
            ((0.2, 0.6, 6.9), (2.4, 2.8, 2.1), 5, "Lime"),
            ((-1.7, -0.6, 5.5), (2.1, 1.9, 1.6), 4, "Lime"),
            ((2.2, -0.6, 5.2), (1.9, 1.8, 1.5), 4, "Leaf"),
        ], limbs=[(3.4, 2)]),
        # Birches: a tall, thin, pale trunk and small light crowns high up.
        "Broadleaf_C": build_broadleaf(seed=89, trunk_radius=0.2, bark="Birch",
                                       trunk=[(0.3, 0.1, 3.0), (0.2, 0.3, 6.2), (0.7, 0.4, 8.2)], lumps=[
            ((0.7, 0.4, 7.7), (1.2, 1.15, 1.8), 5, "Lime"),
            ((-0.8, -0.3, 6.3), (1.0, 0.95, 1.5), 4, "Lime"),
        ], limbs=[(4.6, 1)]),
        "Broadleaf_D": build_broadleaf(seed=103, trunk_radius=0.17, trunk_sides=3, bark="Birch",
                                       trunk=[(0.6, -0.2, 3.4), (1.4, -0.4, 6.6)], lumps=[
            ((1.4, -0.4, 6.3), (1.1, 1.05, 1.7), 4, "Lime"),
            ((0.0, 0.6, 5.3), (0.9, 0.85, 1.35), 4, "Lime"),
            ((1.9, -1.3, 4.7), (0.7, 0.65, 1.05), 3, "Lime"),
        ], limbs=[(3.6, 1), (3.3, 2)]),
        # Young and compact on a bent trunk, with a tuft of new leaves.
        "Broadleaf_E": build_broadleaf(seed=107, trunk_radius=0.22, trunk_sides=3,
                                       trunk=[(-0.35, 0.1, 1.5), (0.1, -0.1, 3.9)], lumps=[
            ((0.3, -0.2, 4.4), (2.3, 2.0, 1.6), 5, "Leaf"),
            ((-1.5, 0.9, 3.5), (1.6, 1.5, 1.2), 4, "Lime"),
            ((1.5, 1.1, 3.4), (1.5, 1.3, 1.1), 4, "Leaf"),
        ], limbs=[(1.9, 1)]),
        "Bush_A": build_bush(seed=97, material="Leaf", mounds=[
            ((0.0, 0.0), 0.85, 1.05, 5, True),
            ((0.75, -0.45), 0.55, 0.72, 3, True),
        ]),
        # Dwarf mountain pine: wider, flatter, conifer green.
        "Bush_B": build_bush(seed=101, material="Pine", mounds=[
            ((0.1, 0.0), 1.15, 1.3, 5, True),
            ((-0.95, 0.55), 0.65, 0.85, 3, True),
        ]),
        "Deadwood_A": build_deadwood(seed=113, height=5.0),

        # Ground dressing, stamped by the thousand: every triangle counts.
        # Low, wide tuft of meadow grass.
        "Grass_A": build_grass(seed=127, height=0.5, spread=0.7,
                               blades=("Leaf", "Alpine", "Leaf", "Leaf", "Alpine", "Leaf", "Alpine", "Leaf")),
        # Flowering tuft: two stalks with a pale head above a few blades.
        "Grass_B": build_grass(seed=131, height=0.75, spread=0.6, flowers=2,
                               blades=("Leaf", "Alpine", "Leaf", "Leaf", "Alpine")),
        # Tall, dry and narrow.
        "Grass_C": build_grass(seed=137, height=0.9, spread=0.5, width=0.11,
                               blades=("Alpine", "Alpine", "Leaf", "Alpine", "Alpine", "Leaf", "Alpine", "Leaf",
                                       "Alpine")),
        "Reed_A": build_reeds(seed=139, height=1.6, spread=0.6, stems=7, heads=3),
        "Reed_B": build_reeds(seed=149, height=2.2, spread=0.8, stems=10, heads=4),
        # Wide and low, sawn off.
        "Stump_A": build_stump(seed=151, height=0.5, trunk_radius=0.34, reach=0.6, roots=4),
        # Thinner and taller, snapped by a storm.
        "Stump_B": build_stump(seed=157, height=0.9, trunk_radius=0.29, reach=0.5, roots=3, snapped=True),
        "Log_A": build_log(seed=163, length=5.0, radius=0.3, sides=6, stubs=3),
        # Old and mossy, snapped at its thin end.
        "Log_B": build_log(seed=167, length=6.6, radius=0.4, sides=5, stubs=4, taper=0.7, bends=2,
                           snapped=True, moss=True),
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
    root_depth = next((depth for prefix, depth in ROOT_DEPTHS.items() if name.startswith(prefix)), ROOT_DEPTH)
    if abs(low_corner[2] + root_depth) > 1e-4:
        raise ValueError(f"{name}: lowest point is {low_corner[2]:.3f}, expected {-root_depth}")
    faces = {slot.name: 0 for slot in obj.material_slots}
    for polygon in mesh.polygons:
        faces[obj.material_slots[polygon.material_index].name] += 1
    box = " ".join(f"{axis}[{low_corner[i]:.2f}, {high_corner[i]:.2f}]" for i, axis in enumerate("xyz"))
    # Height and radius the way the game measures them: above the foot, around the origin.
    radius = max(math.hypot(v.co[0], v.co[1]) for v in mesh.vertices)
    return f"{name:<13} {triangles:>3} tris  h {high_corner[2]:.2f}  r {radius:.2f}  {box}  {faces}"


def check_swatches():
    """Every material slot must be named after a swatch, or the game's baker rejects the model."""
    if not os.path.exists(SWATCH_SOURCE):
        print(f"Swatch names not checked: {SWATCH_SOURCE} not found")
        return
    with open(SWATCH_SOURCE, encoding="utf-8") as source:
        body = re.search(r"enum\s+Swatch\s*\{(.*?)\}", source.read(), re.DOTALL).group(1)
    swatches = set(re.findall(r"^\s*(\w+)\s*,?\s*$", body, re.MULTILINE))
    unknown = [name for name in MATERIAL_COLORS if name not in swatches]
    if unknown:
        raise ValueError(f"no swatch of the palette is called {unknown}")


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
        ["Pine_A", "Pine_B", "Pine_C", "Pine_D", "Pine_E", "Pine_Snowy_A", "Pine_Snowy_B"],
        ["Broadleaf_A", "Broadleaf_B", "Broadleaf_C", "Broadleaf_D", "Broadleaf_E", "Bush_A", "Bush_B", "Deadwood_A"],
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

    # Forest patch the way the game plants it: one tree somewhere in each cell of
    # its grid, picked evenly within the family, one broadleaved tree for four
    # pines; then every leafy model on the rim, where nothing hides it.
    rng = random.Random(7)
    cell = 6.5
    pines = ["Pine_A", "Pine_B", "Pine_C", "Pine_D", "Pine_E"]
    broadleaves = ["Broadleaf_A", "Broadleaf_B", "Broadleaf_C", "Broadleaf_D", "Broadleaf_E"]
    copies = []
    for column in range(8):
        for row in range(7):
            if rng.random() < 0.1:
                continue
            location = ((column + rng.random()) * cell, (row + rng.random()) * cell, 0.0)
            copies.append(place_copy(objects[rng.choice(pines if rng.random() < 0.8 else broadleaves)], location,
                                     rng.uniform(0.0, TAU), rng.uniform(0.82, 1.18)))
    for name, location in [("Broadleaf_A", (-6.0, 6.0, 0.0)), ("Broadleaf_B", (6.0, -8.0, 0.0)),
                           ("Broadleaf_C", (16.0, -6.0, 0.0)), ("Broadleaf_D", (-7.0, 17.0, 0.0)),
                           ("Broadleaf_E", (27.0, -7.0, 0.0)), ("Bush_A", (-3.5, -2.0, 0.0)),
                           ("Bush_B", (12.0, -11.0, 0.0)), ("Bush_A", (21.0, -5.5, 0.0)),
                           ("Deadwood_A", (-5.0, 27.0, 0.0)), ("Pine_Snowy_A", (-8.0, 38.0, 0.0)),
                           ("Pine_Snowy_B", (40.0, -8.0, 0.0))]:
        copies.append(place_copy(objects[name], location, rng.uniform(0.0, TAU)))
    bpy.context.view_layer.update()
    render_preview(os.path.join(directory, "forest-preview.png"), copies,
                   ground_rgba=hex_to_linear_rgba("#6F9A52"), yaw=math.radians(45.0), resolution=(1800, 1350))
    for copy in copies:
        bpy.data.objects.remove(copy)

    # Broadleaved grove: the leafy trees and the birches on their own, with bushes
    # along the edge, to judge the crowns and the two greens of a wood.
    rng = random.Random(13)
    copies = []
    for column in range(5):
        for row in range(4):
            location = ((column + rng.random()) * cell, (row + rng.random()) * cell, 0.0)
            copies.append(place_copy(objects[rng.choice(broadleaves)], location, rng.uniform(0.0, TAU),
                                     rng.uniform(0.82, 1.18)))
    for name, location in [("Bush_A", (-2.0, 3.0, 0.0)), ("Bush_B", (5.0, -3.0, 0.0)),
                           ("Bush_A", (14.0, -2.5, 0.0)), ("Bush_A", (-3.0, 15.0, 0.0)),
                           ("Pine_B", (36.0, 4.0, 0.0)), ("Pine_E", (-5.0, 29.0, 0.0))]:
        copies.append(place_copy(objects[name], location, rng.uniform(0.0, TAU)))
    bpy.context.view_layer.update()
    render_preview(os.path.join(directory, "grove-preview.png"), copies,
                   ground_rgba=hex_to_linear_rgba("#7FA94E"), yaw=math.radians(45.0), resolution=(1800, 1350))
    for copy in copies:
        bpy.data.objects.remove(copy)

    # Ground dressing contact sheet: logs at the back, then stumps and reeds, grass in
    # front, each model seen from two sides, and a bush and a young pine for scale.
    meadow = hex_to_linear_rgba("#7FA94E")
    copies = []
    rows = [
        (9.5, 7.5, ["Log_A", "Log_B"]),
        (6.5, 7.5, ["Log_A", "Log_B"]),
        (2.4, 1.9, ["Stump_A", "Stump_A", "Stump_B", "Stump_B", "Reed_A", "Reed_A", "Reed_B", "Reed_B"]),
        (0.0, 1.5, ["Grass_A", "Grass_A", "Grass_B", "Grass_B", "Grass_C", "Grass_C", "Bush_A"]),
    ]
    for row_index, (y, step, row) in enumerate(rows):
        for column, name in enumerate(row):
            x = (column - (len(row) - 1) / 2.0) * step
            turned = column % 2 == 1 if row_index >= 2 else row_index == 1
            copies.append(place_copy(objects[name], (x, y, 0.0), math.radians(160.0) if turned else 0.0))
    copies.append(place_copy(objects["Pine_C"], (10.5, 4.0, 0.0)))
    bpy.context.view_layer.update()
    render_preview(os.path.join(directory, "dressing-preview.png"), copies,
                   ground_rgba=meadow, yaw=0.0, resolution=(2400, 1500))
    for copy in copies:
        bpy.data.objects.remove(copy)

    # Meadow by a lake: the dressing scattered at the scale and density the game shows it.
    rng = random.Random(19)
    lake_mesh = bpy.data.meshes.new("PreviewLake")
    lake_mesh.from_pydata([polar((0.0, 0.0), TAU * i / 12, 9.0, 0.02) for i in range(12)], [], [tuple(range(12))])
    lake_mesh.materials.append(make_material("PreviewLake", hex_to_linear_rgba("#4FB2C0")))
    lake = bpy.data.objects.new("PreviewLake", lake_mesh)
    lake.location = (-4.0, 26.0, 0.0)
    bpy.context.scene.collection.objects.link(lake)
    copies = [lake]

    def scatter(names, count, area, keep=lambda x, y: True):
        placed = 0
        while placed < count:
            x, y = rng.uniform(area[0], area[1]), rng.uniform(area[2], area[3])
            if keep(x, y):
                copies.append(place_copy(objects[rng.choice(names)], (x, y, 0.0), rng.uniform(0.0, TAU),
                                         rng.uniform(0.85, 1.2)))
                placed += 1

    def shore(x, y):
        return 9.0 < math.hypot(x + 4.0, y - 26.0) < 10.6

    def dry(x, y):
        return math.hypot(x + 4.0, y - 26.0) > 9.6

    scatter(["Reed_A", "Reed_B"], 26, (-14.0, 8.0, 14.0, 26.0), shore)
    scatter(["Grass_A", "Grass_B", "Grass_C"], 110, (-14.0, 14.0, 0.0, 22.0), dry)
    scatter(["Stump_A", "Stump_B"], 5, (2.0, 13.0, 2.0, 12.0), dry)
    for name, location, yaw in [("Log_A", (6.0, 5.0, 0.0), 0.5), ("Log_B", (-6.5, 6.5, 0.0), 2.6),
                                ("Log_A", (10.5, 14.0, 0.0), 1.9), ("Pine_B", (11.0, 9.0, 0.0), 0.0),
                                ("Pine_C", (-11.0, 3.0, 0.0), 1.0), ("Pine_A", (13.0, 19.0, 0.0), 2.0),
                                ("Bush_A", (1.0, 3.0, 0.0), 0.3), ("Broadleaf_A", (-13.0, 12.0, 0.0), 0.0)]:
        copies.append(place_copy(objects[name], location, yaw))
    bpy.context.view_layer.update()
    render_preview(os.path.join(directory, "meadow-preview.png"), copies,
                   ground_rgba=meadow, yaw=0.0, resolution=(2000, 1500))
    for copy in copies:
        bpy.data.objects.remove(copy)


# --------------------------------------------------------------------------- #


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    preview_directory = arguments[arguments.index("--preview") + 1] if "--preview" in arguments else None
    only = tuple(arguments[arguments.index("--only") + 1].split(",")) if "--only" in arguments else None
    output_directory = arguments[arguments.index("--out") + 1] if "--out" in arguments else OUTPUT_DIR

    bpy.ops.wm.read_factory_settings(use_empty=True)
    materials = {name: make_material(name, hex_to_linear_rgba(color)) for name, color in MATERIAL_COLORS.items()}
    objects = {name: make_object(name, builder, materials) for name, builder in build_all().items()}

    check_swatches()
    report = [describe(obj) for obj in objects.values()]  # raises before anything is written
    os.makedirs(output_directory, exist_ok=True)
    written = [name for name in objects if only is None or name.startswith(only)]
    for name in written:
        export_fbx(objects[name], os.path.join(output_directory, name + ".fbx"))
    print("\n".join(["", "Plant kit:"] + report))
    if only is not None:
        print(f"Written: {', '.join(written) or 'nothing'}")

    if preview_directory:
        render_previews(preview_directory, objects)


if __name__ == "__main__":
    main()
