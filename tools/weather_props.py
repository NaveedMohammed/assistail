"""
Weather design round 2: renders a buddy (lion or cat) still with a weather prop, or a shared floating icon.

  blender -b -P tools/weather_props.py -- '{"buddy": "lion", "variant": "blanket", "out": "design/weather/lion_blanket.png"}'

Variants:
  base              the buddy alone (same framing as the others)
  blanket           wrapped up in a knit blanket, only the head out   (opts: color, color2)
  umbrella          holding an umbrella over his head                   (opts: color, color2)
  umbrella_planted  an umbrella stuck in the ground, leaning over him  (opts: color, color2)
  bask              sunny: eyes closed, chin up, warm light
  icon_sun / icon_cloud / icon_snow / icon_rainbow   shared floating icons (no buddy), opts: face
Design-only tool for now; the props would move into the animate scripts once a look is approved.
"""
import bpy, bmesh, json, math, os, sys, random
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))

def load_anim(name):
    """Load an animate_* script as a module without running its main()."""
    path = os.path.join(HERE, name + ".py")
    src = open(path, encoding="utf-8").read()
    src = src[:src.rstrip().rfind("\nmain()")]
    mod = type(sys)(name)
    mod.__file__ = path
    exec(compile(src, path, "exec"), mod.__dict__)
    return mod

def hexcol(h, a=1.0):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple((x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4) for x in c) + (a,)

# ------------------------------------------------------------------ materials
def mat_clay(name, col, rough=0.45, emit=0.0, coat=0.25):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = col
    b.inputs["Roughness"].default_value = rough
    try:
        b.inputs["Coat Weight"].default_value = coat
    except KeyError:
        pass
    if emit:
        b.inputs["Emission Color"].default_value = col
        b.inputs["Emission Strength"].default_value = emit
    return m

def mat_knit(name, col, col2=None, stripe=None):
    """Chunky knit: soft, matte, knobbly yarn bumps (Voronoi) + optional stripes along the height."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    N, L = nt.nodes, nt.links
    b = N["Principled BSDF"]
    b.inputs["Roughness"].default_value = 0.92
    try:
        b.inputs["Sheen Weight"].default_value = 0.6
        b.inputs["Sheen Roughness"].default_value = 0.5
    except KeyError:
        pass
    tc = N.new("ShaderNodeTexCoord")
    vor = N.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 24.0
    vor.feature = "F1"
    L.new(tc.outputs["Object"], vor.inputs["Vector"])
    # rows of stitches: squash the Voronoi cells a bit vertically
    mp = N.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (1.0, 1.0, 1.6)
    L.new(tc.outputs["Object"], mp.inputs["Vector"])
    L.new(mp.outputs["Vector"], vor.inputs["Vector"])
    bump = N.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.9
    bump.inputs["Distance"].default_value = 0.02
    L.new(vor.outputs["Distance"], bump.inputs["Height"])
    L.new(bump.outputs["Normal"], b.inputs["Normal"])
    # yarn shading: a little darker in the gaps between bumps
    ramp = N.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0.72, 0.72, 0.72, 1)
    ramp.color_ramp.elements[1].position = 0.55
    ramp.color_ramp.elements[1].color = (1, 1, 1, 1)
    L.new(vor.outputs["Distance"], ramp.inputs["Fac"])
    base = N.new("ShaderNodeRGB")
    base.outputs[0].default_value = col
    if col2 is not None and stripe:
        # horizontal stripes in object Z: band of col2
        sep = N.new("ShaderNodeSeparateXYZ")
        L.new(tc.outputs["Object"], sep.inputs["Vector"])
        wave = N.new("ShaderNodeMath"); wave.operation = "MULTIPLY"; wave.inputs[1].default_value = stripe
        L.new(sep.outputs["Z"], wave.inputs[0])
        fr = N.new("ShaderNodeMath"); fr.operation = "FRACT"
        L.new(wave.outputs[0], fr.inputs[0])
        st = N.new("ShaderNodeMath"); st.operation = "GREATER_THAN"; st.inputs[1].default_value = 0.72
        L.new(fr.outputs[0], st.inputs[0])
        rgb2 = N.new("ShaderNodeRGB"); rgb2.outputs[0].default_value = col2
        mix = N.new("ShaderNodeMix"); mix.data_type = "RGBA"
        L.new(st.outputs[0], mix.inputs["Factor"])
        L.new(base.outputs[0], mix.inputs[6]); L.new(rgb2.outputs[0], mix.inputs[7])
        colsrc = mix.outputs[2]
    else:
        colsrc = base.outputs[0]
    mul = N.new("ShaderNodeMix"); mul.data_type = "RGBA"; mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    L.new(colsrc, mul.inputs[6]); L.new(ramp.outputs["Color"], mul.inputs[7])
    L.new(mul.outputs[2], b.inputs["Base Color"])
    return m

# ------------------------------------------------------------------ mesh helpers
def mesh_obj(name, bm, mats=(), smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    for m in mats:
        ob.data.materials.append(m)
    if smooth:
        for p in ob.data.polygons:
            p.use_smooth = True
    return ob

def add_mod(ob, kind, **kw):
    m = ob.modifiers.new(kind.lower(), kind)
    for k, v in kw.items():
        setattr(m, k, v)
    return m

def uv_sphere(name, loc, r, mat, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, location=loc, segments=32, ring_count=16)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    ob.data.materials.append(mat)
    bpy.ops.object.shade_smooth()
    return ob

def cylinder_between(name, a, b, r, mat, verts=16):
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=d.length, location=(a + b) / 2, vertices=verts)
    ob = bpy.context.active_object
    ob.name = name
    ob.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
    ob.data.materials.append(mat)
    bpy.ops.object.shade_smooth()
    return ob

# ------------------------------------------------------------------ blanket (burrito wrap)
def wrap_layer(name, mat, rx, ry, z0, z1, flare, band, tilt, phase, cx=0.0, cy=0.0, thick=0.05, seg=72, rings=26):
    """A layer of cloth around the body: a surface of revolution (oval) clipped to a band whose
    edges run diagonally across the front (tilt), so overlapping layers read as a wrapped blanket."""
    bm = bmesh.new()
    grid = {}
    for j in range(rings + 1):
        v = j / rings
        z = z0 + (z1 - z0) * v
        # bell profile: wide at the ground, tucked in under the head
        prof = 1.0 + flare * (1 - v) ** 2.2 - 0.10 * v ** 3
        for i in range(seg):
            th = i / seg * math.tau
            # front of the body is -Y; theta=0 at front
            x = cx + rx * prof * math.sin(th)
            y = cy - ry * prof * math.cos(th)
            lo = band[0] + tilt * math.sin(th + phase)
            hi = band[1] + tilt * math.sin(th + phase)
            if lo - 0.02 <= v <= hi + 0.02:
                grid[(i, j)] = bm.verts.new((x, y, z))
    for j in range(rings):
        for i in range(seg):
            q = [(i, j), ((i + 1) % seg, j), ((i + 1) % seg, j + 1), (i, j + 1)]
            if all(k in grid for k in q):
                bm.faces.new([grid[k] for k in q])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = mesh_obj(name, bm, [mat])
    add_mod(ob, "SOLIDIFY", thickness=thick, offset=1.0)
    add_mod(ob, "SUBSURF", levels=2, render_levels=2)
    return ob

def collar(name, mat, rx, ry, z, r, cx=0.0, cy=0.0):
    """Rolled edge of the blanket around the neck: an oval torus."""
    bpy.ops.mesh.primitive_torus_add(major_radius=1.0, minor_radius=r, location=(cx, cy, z),
                                     major_segments=64, minor_segments=16)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = (rx, ry, 1.0)
    ob.data.materials.append(mat)
    bpy.ops.object.shade_smooth()
    return ob

def edge_roll(name, mat, rx, ry, top, flare, band_edge, tilt, phase, cy=0.0, r=0.07, push=1.0, span=(-1.9, 1.9)):
    """The thick rolled edge of a wrap: a tube following the diagonal band edge across the front."""
    cu = bpy.data.curves.new(name, "CURVE"); cu.dimensions = "3D"
    cu.bevel_depth = r; cu.bevel_resolution = 6; cu.use_fill_caps = True
    sp = cu.splines.new("NURBS")
    n = 28
    sp.points.add(n - 1)
    for k in range(n):
        th = span[0] + (span[1] - span[0]) * k / (n - 1)
        v = min(0.99, max(0.0, band_edge + tilt * math.sin(th + phase)))
        prof = 1.0 + flare * (1 - v) ** 2.2 - 0.10 * v ** 3
        x = rx * prof * push * math.sin(th)
        y = cy - ry * prof * push * math.cos(th)
        sp.points[k].co = (x, y, top * v, 1)
    sp.order_u = 4; sp.use_endpoint_u = True
    ob = bpy.data.objects.new(name, cu); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    return ob

def add_blanket(spec, col, col2=None, stripe=None):
    m = mat_knit("knit", col, col2, stripe)
    rx, ry, top, fl = spec["rx"], spec["ry"], spec["top"], spec["flare"]
    cy = spec.get("cy", 0.0)
    # inner cocoon, then two wraps crossing in front (like a shawl folded over), each with a thick rolled edge
    wrap_layer("blanket_core", m, rx, ry, 0.0, top, fl, (0.0, 1.0), 0.0, 0.0, cy=cy, thick=0.05)
    A = (rx * 1.07, ry * 1.09)
    wrap_layer("blanket_wrapA", m, A[0], A[1], 0.0, top, fl, (0.0, 0.62), 0.3, 0.0, cy=cy, thick=0.06)
    edge_roll("blanket_rollA", m, A[0], A[1], top, fl, 0.62, 0.3, 0.0, cy=cy, r=spec.get("roll", 0.085), push=1.04)
    Bq = (rx * 1.14, ry * 1.18)
    wrap_layer("blanket_wrapB", m, Bq[0], Bq[1], 0.0, top, fl, (0.0, 0.40), 0.3, math.pi, cy=cy, thick=0.06)
    edge_roll("blanket_rollB", m, Bq[0], Bq[1], top, fl, 0.40, 0.3, math.pi, cy=cy, r=spec.get("roll", 0.085), push=1.05)
    collar("blanket_collar", m, rx * 0.84, ry * 0.84, top - 0.03, spec.get("collar_r", 0.12), cy=cy)
    return m

# ------------------------------------------------------------------ umbrella
def umbrella(col, col2, R=0.95, H=0.34, panels=8, shaft=1.6, sag=0.07, hook=True, beads=0):
    """A chunky toy umbrella built with its apex at the origin and the shaft along -Z. Returns the root empty."""
    root = bpy.data.objects.new("umbrella", None)
    bpy.context.collection.objects.link(root)
    mA = mat_clay("umbA", col, 0.38)
    mB = mat_clay("umbB", col2, 0.38)
    mWood = mat_clay("umbWood", hexcol("#7a4a2a"), 0.5, coat=0.4)
    mTip = mat_clay("umbTip", hexcol("#f2e6cf"), 0.35)
    bm = bmesh.new()
    rings, seg = 14, panels * 12
    vs = {}
    vs["apex"] = bm.verts.new((0, 0, 0))
    for j in range(1, rings + 1):
        u = j / rings
        for i in range(seg):
            th = i / seg * math.tau
            pf = (i % 12) / 12                         # position within the panel (0 at a rib)
            r = R * u * (1 - 0.06 * math.sin(pf * math.pi) * u ** 3)   # scalloped edge between ribs
            z = -H * u ** 1.7 - sag * math.sin(pf * math.pi) * u ** 1.3
            vs[(i, j)] = bm.verts.new((r * math.cos(th), r * math.sin(th), z))
    for i in range(seg):
        f = bm.faces.new([vs["apex"], vs[((i + 1) % seg, 1)], vs[(i, 1)]])
        f.material_index = (i // 12) % 2
    for j in range(1, rings):
        for i in range(seg):
            f = bm.faces.new([vs[(i, j)], vs[((i + 1) % seg, j)], vs[((i + 1) % seg, j + 1)], vs[(i, j + 1)]])
            f.material_index = (i // 12) % 2
    can = mesh_obj("umb_canopy", bm, [mA, mB])
    add_mod(can, "SOLIDIFY", thickness=0.03, offset=-1.0)
    add_mod(can, "SUBSURF", levels=1, render_levels=2)
    can.parent = root
    tip = uv_sphere("umb_tip", (0, 0, 0.06), 0.06, mTip); tip.parent = root
    if beads:   # raindrops beaded on top of the canopy (they open and close with it)
        mw = bpy.data.materials.new("raindrop"); mw.use_nodes = True
        bd = mw.node_tree.nodes["Principled BSDF"]
        bd.inputs["Base Color"].default_value = (0.8, 0.9, 1.0, 1)
        bd.inputs["Roughness"].default_value = 0.04
        bd.inputs["Transmission Weight"].default_value = 0.95
        bd.inputs["IOR"].default_value = 1.33
        try: bd.inputs["Coat Weight"].default_value = 0.8
        except KeyError: pass
        rnd = random.Random(11)
        for k in range(beads):
            u = rnd.uniform(0.3, 0.93); th = rnd.uniform(0, math.tau)
            pf = ((th / math.tau * panels * 12) % 12) / 12
            z = -H * u ** 1.7 - sag * math.sin(pf * math.pi) * u ** 1.3
            r = R * u
            d = uv_sphere(f"umb_drop{k}", (r * math.cos(th), r * math.sin(th), z + 0.03), rnd.uniform(0.03, 0.045), mw, scale=(1, 1, 0.55))
            d.parent = can
    for i in range(panels):                            # little balls on the rib ends
        th = i / panels * math.tau
        b = uv_sphere(f"umb_rib{i}", (R * math.cos(th), R * math.sin(th), -H), 0.035, mTip); b.parent = can   # opens with the canopy
    sh = cylinder_between("umb_shaft", (0, 0, 0), (0, 0, -shaft), 0.03, mWood); sh.parent = root
    if not hook:   # planted: a pointed foot in the ground instead of the handle
        bpy.ops.mesh.primitive_cone_add(radius1=0.04, radius2=0.0, depth=0.12, location=(0, 0, -shaft - 0.05),
                                        rotation=(math.pi, 0, 0), vertices=16)
        ft = bpy.context.active_object; ft.data.materials.append(mWood); ft.parent = root
        return root
    # J handle at the bottom
    bpy.ops.mesh.primitive_torus_add(major_radius=0.11, minor_radius=0.035, location=(0.11, 0, -shaft),
                                     rotation=(math.pi / 2, 0, 0), major_segments=32, minor_segments=12)
    hk = bpy.context.active_object; hk.name = "umb_hook"; hk.data.materials.append(mWood)
    bpy.ops.object.shade_smooth()
    bm2 = bmesh.new(); bm2.from_mesh(hk.data)
    bmesh.ops.delete(bm2, geom=[v for v in bm2.verts if v.co.z > 0.02], context="VERTS")  # keep the lower half: a J
    bm2.to_mesh(hk.data); bm2.free()
    hk.parent = root
    return root

def aim(root, apex, toward_handle):
    """Place an umbrella built along -Z so its apex is at `apex` and its shaft points to `toward_handle`."""
    d = (Vector(apex) - Vector(toward_handle)).normalized()   # +Z of the umbrella = from handle to apex
    root.location = apex
    root.rotation_euler = d.to_track_quat("Z", "X").to_euler()

# ------------------------------------------------------------------ icons
def icon_sun(face=True):
    y = hexcol("#ffc53d"); o = hexcol("#ff9d2e")
    m = mat_clay("sun", y, 0.35, emit=0.35, coat=0.5)
    mr = mat_clay("ray", o, 0.4, emit=0.25)
    uv_sphere("sun_core", (0, 0, 0), 0.55, m, scale=(1, 0.75, 1))
    for i in range(10):
        a = i / 10 * math.tau
        bpy.ops.mesh.primitive_cone_add(radius1=0.13, radius2=0.02, depth=0.32, vertices=24,
                                        location=(0.82 * math.cos(a), 0, 0.82 * math.sin(a)))
        c = bpy.context.active_object
        c.rotation_euler = Vector((math.cos(a), 0, math.sin(a))).to_track_quat("Z", "Y").to_euler()
        c.data.materials.append(mr)
        add_mod(c, "BEVEL", width=0.03, segments=3)
        bpy.ops.object.shade_smooth()
    if face:
        dk = mat_clay("ink", hexcol("#5a3214"), 0.4)
        ck = mat_clay("cheek", hexcol("#ff8a5c"), 0.6)
        for s in (-1, 1):
            # closed happy eyes: small arcs
            bpy.ops.mesh.primitive_torus_add(major_radius=0.08, minor_radius=0.022, location=(0.17 * s, -0.42, 0.1),
                                             rotation=(math.pi / 2, 0, 0), major_segments=24, minor_segments=8)
            e = bpy.context.active_object; e.data.materials.append(dk); bpy.ops.object.shade_smooth()
            bm = bmesh.new(); bm.from_mesh(e.data)
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y < -0.01], context="VERTS")  # torus local Y -> world Z after rotation
            bm.to_mesh(e.data); bm.free()
            uv_sphere(f"cheek{s}", (0.3 * s, -0.37, -0.06), 0.07, ck, scale=(1, 0.4, 0.7))
        bpy.ops.mesh.primitive_torus_add(major_radius=0.1, minor_radius=0.025, location=(0, -0.43, -0.06),
                                         rotation=(math.pi / 2, 0, 0), major_segments=24, minor_segments=8)
        sm = bpy.context.active_object; sm.data.materials.append(dk); bpy.ops.object.shade_smooth()
        bm = bmesh.new(); bm.from_mesh(sm.data)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y > -0.01], context="VERTS")
        bm.to_mesh(sm.data); bm.free()

def icon_cloud(rain=False, snow=False):
    w = mat_clay("cloud", hexcol("#f4f6fa"), 0.6, coat=0.1)
    for (x, z, r) in [(-0.45, -0.05, 0.34), (-0.1, 0.15, 0.45), (0.35, 0.05, 0.38), (0.65, -0.1, 0.26), (0.1, -0.15, 0.36)]:
        uv_sphere("puff", (x, 0, z), r, w, scale=(1, 0.8, 1))
    if rain:
        bl = mat_clay("drop", hexcol("#5aa8f0"), 0.2, coat=0.6)
        for x, z in [(-0.35, -0.65), (0.05, -0.8), (0.45, -0.62)]:
            d = uv_sphere("drop", (x, -0.1, z), 0.09, bl, scale=(1, 1, 1.5))
            bpy.ops.mesh.primitive_cone_add(radius1=0.085, radius2=0.0, depth=0.16, location=(x, -0.1, z + 0.14), vertices=24)
            c = bpy.context.active_object; c.data.materials.append(bl); bpy.ops.object.shade_smooth()
    if snow:
        sw = mat_clay("flake", hexcol("#ffffff"), 0.3, coat=0.5)
        for x, z in [(-0.35, -0.65), (0.05, -0.82), (0.45, -0.62)]:
            for k in range(3):
                a = k / 3 * math.pi
                cylinder_between("flake", (x - 0.1 * math.cos(a), -0.1, z - 0.1 * math.sin(a)),
                                 (x + 0.1 * math.cos(a), -0.1, z + 0.1 * math.sin(a)), 0.022, sw, 10)

def icon_rainbow():
    cols = ["#ff6b6b", "#ffb347", "#ffe066", "#7bd389", "#5aa8f0", "#9b7bd8"]
    for i, c in enumerate(cols):
        R = 0.9 - i * 0.11
        bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=0.055, rotation=(math.pi / 2, 0, 0),
                                         major_segments=64, minor_segments=12)
        t = bpy.context.active_object; t.data.materials.append(mat_clay(f"rb{i}", hexcol(c), 0.4, coat=0.4))
        bpy.ops.object.shade_smooth()
        bm = bmesh.new(); bm.from_mesh(t.data)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y < -0.01], context="VERTS")
        bm.to_mesh(t.data); bm.free()
    w = mat_clay("cloud", hexcol("#f4f6fa"), 0.6, coat=0.1)
    for s in (-1, 1):
        for (x, z, r) in [(0.0, 0.0, 0.2), (0.18, -0.02, 0.15), (-0.16, -0.03, 0.14)]:
            uv_sphere("puff", (0.68 * s + x, -0.05, z), r, w, scale=(1, 0.8, 1))

CLOUD_SHAPES = {
    "a": [(-0.45, -0.05, 0.34), (-0.1, 0.15, 0.45), (0.35, 0.05, 0.38), (0.65, -0.1, 0.26), (0.1, -0.15, 0.36)],
    "b": [(-0.3, -0.05, 0.3), (0.05, 0.12, 0.38), (0.38, -0.06, 0.28)],                       # small and round
    "c": [(-0.7, -0.08, 0.24), (-0.4, 0.06, 0.32), (-0.05, 0.14, 0.36), (0.3, 0.05, 0.3), (0.6, -0.06, 0.24)],  # long and flat
}

def cloud_puffs(shape, mat, dx=0.0, dz=0.0, dy=0.0, k=1.0):
    for (x, z, r) in CLOUD_SHAPES[shape]:
        uv_sphere("puff", (dx + x * k, dy, dz + z * k), r * k, mat, scale=(1, 0.8, 1))

def icon_partly():
    """The sun peeking out from behind a cloud (partly cloudy)."""
    bpy.ops.object.empty_add(location=(0, 0, 0))
    before = set(bpy.context.scene.objects)
    icon_sun(True)
    for o in set(bpy.context.scene.objects) - before:
        if o.parent is None:
            o.location += Vector((0.35, 0.4, 0.35))
    w = mat_clay("cloud", hexcol("#f4f6fa"), 0.6, coat=0.1)
    cloud_puffs("a", w, dx=-0.2, dz=-0.35, dy=-0.3, k=0.95)

def icon_fog(layer):
    """A low fog bank: soft, semi-transparent flat puffs. 'back' sits behind the pet, 'front' in front of his paws."""
    m = bpy.data.materials.new("fog"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = hexcol("#eef1f5")
    b.inputs["Roughness"].default_value = 0.8
    b.inputs["Alpha"].default_value = 0.72 if layer == "front" else 0.85
    rnd = random.Random(3 if layer == "front" else 7)
    n = 8 if layer == "front" else 7
    for row, (zz, rr) in enumerate([(-0.25, 1.0), (0.12, 0.8)] if layer == "back" else [(-0.3, 0.9)]):
        for i in range(n - row):
            x = -1.9 + 3.8 * (i + 0.5 * row) / (n - 1) + rnd.uniform(-0.15, 0.15)
            r = rnd.uniform(0.3, 0.45) * rr
            uv_sphere("fogpuff", (x, 0.3 * row, zz + rnd.uniform(-0.06, 0.06)), r, m, scale=(1.35, 0.5, 0.85))

def icon_moon():
    y = hexcol("#ffe7a3")
    m = mat_clay("moon", y, 0.4, emit=0.3, coat=0.4)
    a = uv_sphere("moonA", (0, 0, 0), 0.55, m, scale=(1, 0.6, 1))
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.5, location=(0.32, -0.05, 0.18), segments=32, ring_count=16)
    cut = bpy.context.active_object; cut.scale = (1, 1.4, 1)
    bo = a.modifiers.new("cut", "BOOLEAN"); bo.object = cut; bo.operation = "DIFFERENCE"
    cut.hide_render = True
    dk = mat_clay("ink", hexcol("#8a6a2a"), 0.4)
    bpy.ops.mesh.primitive_torus_add(major_radius=0.07, minor_radius=0.02, location=(-0.22, -0.34, 0.05),
                                     rotation=(math.pi / 2, 0, 0), major_segments=24, minor_segments=8)
    e = bpy.context.active_object; e.data.materials.append(dk); bpy.ops.object.shade_smooth()
    bm = bmesh.new(); bm.from_mesh(e.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.y > -0.01], context="VERTS")
    bm.to_mesh(e.data); bm.free()

def icon_scene(kind, opts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.samples = 48; sc.cycles.use_denoising = True
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = opts.get("size", 240)
    sc.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("w"); world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.9, 0.9, 0.95, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.7
    sc.world = world
    for name, loc, e, s in [("key", (-2.5, -3.5, 4.0), 450, 3.0), ("fill", (3.5, -2.5, 2.0), 180, 4.0), ("rim", (1.5, 3.5, 3.5), 350, 2.0)]:
        ld = bpy.data.lights.new(name, "AREA"); ld.energy = e; ld.size = s
        lo = bpy.data.objects.new(name, ld); lo.location = loc; sc.collection.objects.link(lo)
        lo.rotation_euler = (Vector((0, 0, 0)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    if kind == "icon_sun": icon_sun(opts.get("face", True))
    elif kind == "icon_cloud": icon_cloud()
    elif kind == "icon_raincloud": icon_cloud(rain=True)
    elif kind == "icon_snow": icon_cloud(snow=True)
    elif kind == "icon_rainbow": icon_rainbow()
    elif kind == "icon_cloudshape": cloud_puffs(opts.get("shape", "a"), mat_clay("cloud", hexcol("#f4f6fa"), 0.6, coat=0.1))
    elif kind == "icon_partly": icon_partly()
    elif kind == "icon_fog": icon_fog(opts.get("layer", "front"))
    elif kind == "icon_moon": icon_moon()
    if opts.get("wide"):
        sc.render.resolution_x = int(sc.render.resolution_y * opts["wide"])
    cd = bpy.data.cameras.new("cam"); cd.type = "ORTHO"; cd.ortho_scale = opts.get("ortho", 2.4)
    cam = bpy.data.objects.new("cam", cd); sc.collection.objects.link(cam)
    cam.location = (0, -6, 0); cam.rotation_euler = (math.radians(90), 0, 0)
    cam.location.z = opts.get("cz", 0.0)
    sc.camera = cam

# ------------------------------------------------------------------ buddy scenes
BUDDY = {
    # head pivot / sizes measured from the build scripts; blanket fitted by eye
    "lion": {"script": "animate_lion", "blanket": {"rx": 0.74, "ry": 0.62, "top": 1.08, "flare": 0.3, "collar_r": 0.15, "cy": 0.0, "roll": 0.1},
             "paw_leg": 1, "hold_rot": (-15, -100, 25), "head_top": 2.38},
    "cat": {"script": "animate_cat", "blanket": {"rx": 0.62, "ry": 0.55, "top": 1.06, "flare": 0.32, "collar_r": 0.14, "cy": -0.04, "roll": 0.09},
            "paw_leg": 1, "hold_rot": (-20, -90, 20), "head_top": 2.25},
}

def build_buddy(buddy, opts):
    A = load_anim(BUDDY[buddy]["script"])
    if buddy == "lion":
        lion = A.lion
        p = dict(lion.DEFAULTS)
        with open(os.path.join(HERE, "..", "design", "chosen.json")) as fh:
            p.update({k: v for k, v in json.load(fh).items() if k != "note"})
        bpy.ops.wm.read_factory_settings(use_empty=True)
        lion.build_lion(p)
        lion.setup_scene(p)
        R = A.rig(p)
        engine = "CYCLES"
    else:
        sc_mod = A.sc_mod
        p = dict(sc_mod.DEFAULTS)
        with open(os.path.join(HERE, "..", "design", "chosen.json")) as fh:
            p.update(json.load(fh)["cat"])
        p["anim_parts"] = True
        bpy.ops.wm.read_factory_settings(use_empty=True)
        sc_mod.build(p)
        sc_mod.lion.setup_scene(p)
        R = A.rig(p)
        engine = "EEVEE"
    for o in bpy.context.scene.objects:   # hidden-by-default animation parts
        if o.name.startswith(("mouthopen_", "cloth_dropped", "lick_tongue")):
            o.hide_render = True
    return A, p, R, engine

def frame(engine, size):
    sc = bpy.context.scene
    sc.render.resolution_x = sc.render.resolution_y = size
    if engine == "CYCLES":
        sc.render.engine = "CYCLES"; sc.cycles.samples = 32; sc.cycles.use_denoising = True
    cam = sc.camera
    cam.data.lens = 44          # wider than the app's frames so the umbrella fits; shown at the same scale in the gallery
    target = Vector((0, -0.05, 1.5))
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()

def world_center(prefix):
    pts = []
    for o in bpy.context.scene.objects:
        if o.type == "MESH" and o.name.startswith(prefix):
            pts += [o.matrix_world @ Vector(c) for c in o.bound_box]
    if not pts:
        return None
    return sum(pts, Vector()) / len(pts), min(p.z for p in pts), max(p.z for p in pts)

def buddy_scene(buddy, variant, opts):
    A, p, R, engine = build_buddy(buddy, opts)
    B = BUDDY[buddy]
    col = hexcol(opts.get("color", "#e59a95"))
    col2 = hexcol(opts["color2"]) if opts.get("color2") else None
    if variant == "blanket":
        for o in bpy.context.scene.objects:   # paws and legs are inside the blanket
            if o.type in ("MESH", "CURVE") and o.name.startswith(("leg", "paw", "toe", "body", "chest", "belly", "bpaw", "bleg", "btoe")):
                o.hide_render = True
        add_blanket(B["blanket"], col, col2, opts.get("stripe"))
        R["head"].rotation_euler = [math.radians(a) for a in opts.get("head_rot", (6, 0, 0))]
    elif variant == "umbrella":
        R[f"leg{B['paw_leg']}"].rotation_euler = [math.radians(a) for a in B["hold_rot"]]
        R["head"].rotation_euler = [math.radians(a) for a in (-8, 0, 8)]
        bpy.context.view_layer.update()
        c = world_center("paw1") or world_center("leg1")
        paw = c[0]
        print("PAW", tuple(round(c, 2) for c in paw))
        # nearly upright, beside the head (never across the face); the canopy still covers the head
        apex = Vector((paw.x + 0.05, paw.y + 0.95, B["head_top"] + 0.3))
        u = umbrella(col, col2 or hexcol("#f6efe2"), R=1.15, H=0.38, shaft=(apex - paw).length + 0.12)
        aim(u, apex, paw)
    elif variant == "umbrella_planted":
        apex = Vector((0.05, 0.05, B["head_top"] + 0.5))
        ground = Vector((0.95, 0.55, 0.0))
        u = umbrella(col, col2 or hexcol("#f6efe2"), R=1.15, H=0.38, shaft=(apex - ground).length, hook=False)
        aim(u, apex, ground)
        R["head"].rotation_euler = [math.radians(a) for a in (-14, 0, 12)]
    elif variant == "squint":   # fog: peering into the mist
        R["head"].rotation_euler = [math.radians(a) for a in (8, 0, 12)]
        for s_ in (-1, 1):
            R[f"eye{s_}"].scale = (1, 1, 0.45)
    elif variant == "bask":
        R["head"].rotation_euler = [math.radians(a) for a in (-16, 0, -6)]
        for s in (-1, 1):
            R[f"eye{s}"].scale = (1, 1, 0.1)
        warm = bpy.data.lights.new("sunwarm", "SUN"); warm.energy = 2.2; warm.color = (1.0, 0.82, 0.55)
        lo = bpy.data.objects.new("sunwarm", warm); bpy.context.collection.objects.link(lo)
        lo.rotation_euler = (math.radians(40), math.radians(-30), math.radians(-20))
    frame(engine, opts.get("size", 360))

def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = json.load(open(argv[0])) if argv and argv[0].endswith(".json") else json.loads(argv[0])
    jobs = args if isinstance(args, list) else [args]
    for a in jobs:
        v = a["variant"]
        if v.startswith("icon_"):
            icon_scene(v, a)
        else:
            buddy_scene(a["buddy"], v, a)
        out = os.path.abspath(a["out"])
        os.makedirs(os.path.dirname(out), exist_ok=True)
        bpy.context.scene.render.filepath = out
        bpy.ops.render.render(write_still=True)
        print("RENDERED", out)

if __name__ == "__main__":   # run by Blender (-P); tools/animate_weather.py imports it instead
    main()
