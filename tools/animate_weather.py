"""
B7 weather animations for any buddy (the lion or the cat), with the same rig, camera and manifest as their other states.

  blender -b -P tools/animate_weather.py -- '{"buddy": "lion", "state": "umbrella_in", "outdir": "design/anim"}'
  optional: "size" (default 360), "preview": true (fewer samples, for review galleries)

States (each "_in" is also played backwards by the app as the way out):
  bask_in, bask            sunny: chin up, eyes closing, warm light; then a contented loop
  blanket_in, blanket      cold/snow: the dusty-pink knit blanket rises around him up to the chin; then a cosy loop with a shiver
  umbrella_in, umbrella    rain: paw up, the red umbrella pops open; then a loop holding it
  squint_in, squint        fog: eyes narrow, peering left and right into the mist
Props come from tools/weather_props.py (approved in the weather design rounds, design/weather-round*.html).
"""
import bpy, json, math, os, sys, importlib.util
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("weather_props", os.path.join(HERE, "weather_props.py"))
WP = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(WP)

ARGS = {}    # the command-line options (main fills it in)
STATES = {   # name: (frames, loops)
    "bask_in": (10, False), "bask": (60, True),
    "blanket_in": (20, False), "blanket": (60, True),
    "umbrella_in": (18, False), "umbrella": (45, True),
    "squint_in": (6, False), "squint": (40, True),
}
BLANKET_PINK = "#d98c88"           # B1
UMBRELLA = ("#e0524a", "#f6efe2")  # U1: red and cream
HIDDEN_IN_BLANKET = ("leg", "paw", "toe", "body", "chest", "belly", "bpaw", "bleg", "btoe")

def smooth(a, b, f):
    """0→1 between frames a..b (cosine ease)."""
    return 0.5 - 0.5 * math.cos(math.pi * min(1.0, max(0.0, (f - a) / max(1, b - a))))

def back_out(u, k=1.6):
    """Ease out with a small overshoot (for things that pop open)."""
    u = min(1.0, max(0.0, u)) - 1
    return 1 + (k + 1) * u ** 3 + k * u ** 2

def blink(f, at, dur=4):
    d = abs(f - at)
    return 1.0 if d >= dur / 2 + 1 else max(0.1, d / (dur / 2 + 1))

def key(obj, frame, loc=None, rot=None, scale=None):
    if loc is not None:
        obj.location = loc; obj.keyframe_insert("location", frame=frame)
    if rot is not None:
        obj.rotation_euler = [math.radians(a) for a in rot]; obj.keyframe_insert("rotation_euler", frame=frame)
    if scale is not None:
        obj.scale = scale; obj.keyframe_insert("scale", frame=frame)

def key_hidden(objs, frame, hidden):
    for o in objs:
        o.hide_render = hidden
        o.keyframe_insert("hide_render", frame=frame)

def group(name, objs, loc=(0, 0, 0)):
    """An empty at `loc` that `objs` hang from (keeping where they are), so they can be scaled/moved together."""
    e = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(e)
    e.location = loc
    bpy.context.view_layer.update()
    for o in objs:
        mw = o.matrix_world.copy()
        o.parent = e
        o.matrix_parent_inverse = e.matrix_world.inverted()
        o.matrix_world = mw
    return e

def warm_light(energy_keys):
    """The sun on him while he basks: a warm sun lamp whose strength is keyed per frame."""
    ld = bpy.data.lights.new("sunwarm", "SUN"); ld.color = (1.0, 0.82, 0.55)
    lo = bpy.data.objects.new("sunwarm", ld); bpy.context.collection.objects.link(lo)
    lo.rotation_euler = (math.radians(40), math.radians(-30), math.radians(-20))
    for fr, e in energy_keys:
        ld.energy = e; ld.keyframe_insert("energy", frame=fr)

def head_sphere(R):
    """His head (with mane/ears) as a sphere: centre and radius from the head group's meshes."""
    pts = []
    for o in R["head"].children_recursive:
        if o.type in ("MESH", "CURVE") and not o.hide_render and "whisker" not in o.name:
            pts += [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c = (lo + hi) / 2
    return c, max(hi.x - lo.x, hi.y - lo.y) / 2 * 0.95

def frame_along(d, out):
    """Rotation whose Z is the shaft `d` and whose X leans toward `out` (so the J hook curls away from him)."""
    from mathutils import Matrix
    z = d.normalized()
    x = out - z * out.dot(z)
    x = x.normalized() if x.length > 1e-4 else Vector((1, 0, 0))
    y = z.cross(x)
    return Matrix((x, y, z)).transposed().to_quaternion()

def plan_umbrella(paw, head_c, head_r, head_top):
    """
    Where the umbrella's top goes so the shaft (paw → top) passes beside his head, never through it, and the open
    canopy stays inside the frame: the top as close over his head as that allows; the canopy shrinks a little if needed.
    """
    from bpy_extras.object_utils import world_to_camera_view
    sc = bpy.context.scene
    def clearance(apex):
        best = 1e9
        for i in range(21):
            q = paw + (apex - paw) * (i / 20)
            best = min(best, (q - head_c).length)
        return best
    def fits(apex, radius):
        d = (apex - paw).normalized()
        rot = frame_along(d, Vector((1, 0, 0))).to_matrix()
        for k in range(16):
            a = k / 16 * math.tau
            p = apex + rot @ Vector((radius * math.cos(a), radius * math.sin(a), -0.38 * radius / 1.15))
            v = world_to_camera_view(sc, sc.camera, p)
            if not (0.01 <= v.x <= 0.99 and 0.01 <= 1 - v.y): return False
        return True
    def canopy_clear(apex, radius):
        d = (apex - paw).normalized()
        rot = frame_along(d, Vector((1, 0, 0))).to_matrix()
        H = 0.38 * radius / 1.15
        for u in (0.35, 0.7, 1.0):
            for k in range(16):
                a = k / 16 * math.tau
                q = apex + rot @ Vector((radius * u * math.cos(a), radius * u * math.sin(a), -H * u ** 1.7 - 0.05))
                over_head = Vector((q.x - head_c.x, q.y - head_c.y)).length < head_r * 1.05
                if over_head and q.z < head_top + 0.04: return False      # stays above the ears/mane
        return True
    for radius in (1.15, 1.05, 0.95, 0.88, 0.8, 0.72):
        for dx in [i * 0.04 for i in range(0, 30)]:
            for dy in (0.0, 0.25, 0.5, -0.25):
              for dz in (0.2, 0.35, 0.5, 0.65):
                apex = Vector((head_c.x + dx, head_c.y + dy, head_top + dz))
                if clearance(apex) >= head_r * 1.15 and canopy_clear(apex, radius) and fits(apex, radius):
                    print(f"UMBRELLA_PLAN apex={tuple(round(v, 2) for v in apex)} R={radius} clearance={clearance(apex):.2f}/{head_r:.2f}")
                    return apex, radius
    near = sorted(((clearance(Vector((head_c.x + i * 0.04, head_c.y, head_top + 0.2))) / head_r, i) for i in range(30)), reverse=True)[:2]
    print(f"UMBRELLA_PLAN fallback paw={tuple(round(v, 2) for v in paw)} head_c={tuple(round(v, 2) for v in head_c)} r={head_r:.2f} top={head_top:.2f} best clearance/r={near}")
    return Vector((head_c.x + 1.0, head_c.y, head_top + 0.2)), 0.88

# ------------------------------------------------------------------ the states

def animate(state, buddy, R):
    frames, loops = STATES[state]
    B = WP.BUDDY[buddy]
    tau = math.tau
    base_body = R["body"].location.copy()
    sc = bpy.context.scene

    extra = {}
    if state.startswith("bask"):
        warm_light([(1, 0.0), (frames, 2.2)] if state == "bask_in" else [(1, 2.2)])
    if state.startswith("blanket"):
        WP.add_blanket(B["blanket"], WP.hexcol(BLANKET_PINK))
        blanket = [o for o in sc.objects if o.name.startswith("blanket")]
        extra["wrap"] = group("blanket_grp", blanket, (0, B["blanket"].get("cy", 0.0), 0))
        extra["inside"] = [o for o in sc.objects if o.type in ("MESH", "CURVE") and o.name.startswith(HIDDEN_IN_BLANKET)]
        if state == "blanket": key_hidden(extra["inside"], 1, True)
    if state.startswith("umbrella"):
        # Build it in the final holding pose, then hang it from the paw so it follows the leg.
        leg = R[f"leg{B['paw_leg']}"]
        leg.rotation_euler = [math.radians(a) for a in B["hold_rot"]]
        bpy.context.view_layer.update()
        paw = (WP.world_center("paw1") or WP.world_center("leg1"))[0]
        apex, radius = plan_umbrella(paw, *head_sphere(R), B["head_top"])
        reach = (apex - paw).length
        u = WP.umbrella(WP.hexcol(UMBRELLA[0]), WP.hexcol(UMBRELLA[1]), R=radius, H=0.38 * radius / 1.15, shaft=reach + 0.06, beads=ARGS.get("beads", 0))   # beads: raindrops on the canopy (tried; at taskbar size they read as polka dots)
        extra["umb"] = u
        hc, _ = head_sphere(R)
        extra["out"] = Vector((paw.x - hc.x, paw.y - hc.y, 0)).normalized()   # the hook curls this way (away from him)
        extra["dir"] = (apex - paw).normalized()      # shaft direction when held (from the paw to the top)
        extra["reach"] = reach
        extra["canopy"] = next(o for o in sc.objects if o.name == "umb_canopy")
        extra["hold"] = list(B["hold_rot"])
        leg.rotation_euler = (0, 0, 0)

    lifts = []
    for f in range(frames):
        fr = f + 1
        t = f / frames
        body_rot, body_s = [0, 0, 0], [1, 1, 1 + 0.012 * math.sin(t * tau * 2)]   # breathing
        head_rot, tail_rot = [0, 0, 0], [0, 0, 6 * math.sin(t * tau)]
        leg_rot = {-1: [0, 0, 0], 1: [0, 0, 0]}
        ear_rot = {-1: [0, 0, 0], 1: [0, 0, 0]}
        eye = 1.0

        if state.startswith("umbrella"):
            pass   # the umbrella is placed after the leg is posed (below)
        if state == "bask_in":
            u = smooth(0, frames - 1, f)
            head_rot = [-16 * u, 0, -6 * u]
            eye = 1 - 0.9 * smooth(2, frames - 1, f)
        elif state == "bask":
            head_rot = [-16 + 1.5 * math.sin(t * tau), 0, -6 + 3 * math.sin(t * tau)]
            eye = 0.1
            if 38 <= f <= 46:   # a contented little ear flick
                ear_rot[1] = [0, 0, 14 * math.sin((f - 38) / 8 * math.pi)]
            tail_rot = [0, 0, 10 * math.sin(t * tau)]
        elif state == "blanket_in":
            g = back_out(smooth(0, 14, f) if f < 15 else 1.0, 1.2)
            key(extra["wrap"], fr, scale=[0.92 + 0.08 * g, 0.92 + 0.08 * g, max(0.02, g)])
            if f == 0: key_hidden(extra["inside"], fr, False)
            if f <= 1: key_hidden([o for o in sc.objects if o.name.startswith("blanket") and o.type != "EMPTY"], fr, f == 0)
            if f == 6: key_hidden(extra["inside"], fr, True)       # covered by now: legs and chest go
            head_rot = [8 * smooth(4, 14, f), 0, 0]                 # snuggles down into it
            if f >= 15: body_rot = [0, 0, 2.5 * math.sin((f - 15) * 2.3)]   # a little shiver as it settles
            eye = blink(f, 16)
        elif state == "blanket":
            look = 10 * math.sin(t * tau)
            shiver = 2.2 * math.sin(f * 2.4) * (1 if 32 <= f <= 40 else 0)
            head_rot = [8, 0, look + shiver]
            key(extra["wrap"], fr, rot=[0, 0, shiver * 0.6], scale=[1, 1, 1 + 0.015 * math.sin(t * tau * 2)])
            eye = min(blink(f, 18), blink(f, 50))
        elif state == "umbrella_in":
            r = smooth(0, 9, f)
            leg_rot[B["paw_leg"]] = [a * r for a in extra["hold"]]
            extra["tilt"] = r          # 0: held upright, closed; 1: tilted into place, open
            extra["pop"] = back_out(smooth(5, 8, f), 1.4) if f >= 5 else 0.0   # appears once the paw is out to the side
            o = back_out(smooth(8, 15, f), 0.8)   # a small bounce: a bigger one pokes out of the frame
            key(extra["canopy"], fr, scale=[0.14 + 0.86 * o, 0.14 + 0.86 * o, 1.5 - 0.5 * min(1.0, o)])
            head_rot = [-10 * smooth(10, 17, f), 0, 8 * smooth(10, 17, f)]
            eye = blink(f, 5)
        elif state == "umbrella":
            sway = math.sin(t * tau)
            leg_rot[B["paw_leg"]] = [extra["hold"][0] + 2 * sway, extra["hold"][1] + 2.5 * math.sin(t * tau * 2), 0]
            extra["tilt"], extra["pop"] = 1.0, 1.0
            head_rot = [-10 + 3 * math.sin(t * tau + 1), 0, 8 + 6 * sway]
            eye = blink(f, 26)
        elif state == "squint_in":
            u = smooth(0, frames - 1, f)
            eye = 1 - 0.55 * u
            head_rot = [8 * u, 0, 0]
        elif state == "squint":
            eye = 0.45
            head_rot = [8, 0, 14 * math.sin(t * tau)]
            ear_rot[-1] = [0, 0, -8 * math.sin(t * tau * 2)]

        if state.startswith("umbrella"):
            # Hold it in the paw: pose the leg, find the paw, and put the handle there, the shaft turning from upright
            # (while it comes up) to its held angle.
            leg = R[f"leg{B['paw_leg']}"]
            leg.rotation_euler = [math.radians(a) for a in leg_rot[B["paw_leg"]]]
            bpy.context.view_layer.update()
            paw = (WP.world_center("paw1") or WP.world_center("leg1"))[0]
            d = extra["dir"]          # leaning out from the start, so it never crosses his face
            u = extra["umb"]
            u.location = paw + d * extra["reach"]
            u.rotation_euler = frame_along(d, extra["out"]).to_euler()
            u.scale = [max(0.01, extra["pop"])] * 3
            for path in ("location", "rotation_euler", "scale"): u.keyframe_insert(path, frame=fr)

        lifts.append(0.0)
        key(R["body"], fr, loc=base_body, rot=body_rot, scale=body_s)
        key(R["head"], fr, rot=head_rot)
        key(R["tail"], fr, rot=tail_rot)
        for s in (-1, 1):
            key(R[f"leg{s}"], fr, rot=leg_rot[s])
            key(R[f"ear{s}"], fr, rot=ear_rot[s])
            key(R[f"eye{s}"], fr, scale=[1, 1, eye])
    if loops:
        for fc in [c for o in sc.objects if o.animation_data and o.animation_data.action for c in o.animation_data.action.fcurves]:
            for kp in fc.keyframe_points: kp.interpolation = "LINEAR"
    return lifts

def write_canopy(outdir, state, bins=16):
    """
    Adds "canopy" to <state>.json: per frame, the canopy's top edge as [x, y] points (fractions of the image, left to right),
    or [] while it's closed or hidden. Made from the canopy's mesh, highest point per column.
    """
    from bpy_extras.object_utils import world_to_camera_view
    sc = bpy.context.scene
    can = next(o for o in sc.objects if o.name == "umb_canopy")
    out = []
    for fr in range(1, STATES[state][0] + 1):
        sc.frame_set(fr)
        dg = bpy.context.evaluated_depsgraph_get()
        ev = can.evaluated_get(dg)
        if min(ev.matrix_world.to_scale()) < 0.6:      # still closed: no rain stops on it
            out.append([]); continue
        pts = [world_to_camera_view(sc, sc.camera, ev.matrix_world @ v.co) for v in ev.data.vertices]
        xs = [p.x for p in pts]; lo, hi = min(xs), max(xs)
        cols = [None] * bins
        for p in pts:
            k = min(bins - 1, int((p.x - lo) / max(1e-6, hi - lo) * bins))
            y = 1 - p.y
            if cols[k] is None or y < cols[k][1]: cols[k] = (p.x, y)
        out.append([[round(c[0], 4), round(c[1], 4)] for c in cols if c])
    path = os.path.join(outdir, f"{state}.json")
    m = json.load(open(path))
    m["canopy"] = out
    with open(path, "w") as fh:
        json.dump(m, fh)

def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = json.load(open(argv[0])) if argv and argv[0].endswith(".json") else json.loads(argv[0])
    ARGS.update(args)
    buddy, state = args["buddy"], args["state"]
    if "hold_rot" in args: WP.BUDDY[buddy]["hold_rot"] = tuple(args["hold_rot"])   # for trying out holding poses
    A, p, R, engine = WP.build_buddy(buddy, {})
    A.STATES.update(STATES)
    outdir = os.path.abspath(args["outdir"])
    size = args.get("size", 360)
    # The camera first: the umbrella is planned to fit inside its frame.
    if buddy == "lion": A.setup_render(outdir, state, size)
    else: A.setup_render(outdir, state, size, engine)
    bpy.context.view_layer.update()
    lifts = animate(state, buddy, R)
    if buddy == "lion": A.write_manifest(outdir, state, lifts, size)
    else: A.write_manifest(outdir, state, lifts, size, p)
    sc = bpy.context.scene
    if args.get("preview"):
        if sc.render.engine == "CYCLES": sc.cycles.samples = 6
        else:
            try: sc.eevee.taa_render_samples = 12
            except Exception: pass
    # The umbrella: its canopy's top outline per frame goes in the manifest (the app stops raindrops on it), and the
    # top must stay inside the frame.
    if state.startswith("umbrella"):
        from bpy_extras.object_utils import world_to_camera_view
        write_canopy(outdir, state)
        sc.frame_set(STATES[state][0])
        tip = next(o for o in sc.objects if o.name == "umb_tip").matrix_world.translation
        v = world_to_camera_view(sc, sc.camera, tip)
        print(f"UMBRELLA_TOP y={1 - v.y:.3f} (0 = top edge)")
    if args.get("probe"): sc.frame_end = sc.frame_start   # one frame only
    bpy.ops.render.render(animation=True)
    print("ANIMATED", buddy, state)

main()
