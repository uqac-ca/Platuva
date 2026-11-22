# =============================================================
#  Fabrique un pion de jeu à partir d'un modèle Blender détaillé
#  python3 -I pion.py <fichier.blend> <Nom> <triangles> <exclure_bp> <reference_largeur> <sortie>
#   - copie basse définition (décimée) de tous les objets visibles
#   - UV automatiques, cuisson depuis le modèle détaillé :
#       couleur diffuse -> niveaux de gris (le détail des textures),
#       occlusion ambiante, normal map
#   - texture "détails" = gris des textures x occlusion (la couleur du joueur multiplie ce gris)
#   - pion remis à l'échelle : 1 unité de large, posé sur y = 0, centré ; export FBX pour Unity
# =============================================================
import bpy, bmesh, sys, os, math, time
import numpy as np
from mathutils import Vector, Matrix

args = sys.argv[sys.argv.index("--") + 1:]
SRC, NOM, TRIS = args[0], args[1], int(args[2])
EXCLURE_BP = [n for n in args[3].split(",") if n]       # visibles mais pas dans le pion (cuits en normal map)
REF = [n for n in args[4].split(",") if n]               # objets qui définissent la largeur (vide = tout)
OUT = args[5]
TEX = int(os.environ.get("TEX", "2048"))
AO_SAMPLES = int(os.environ.get("AO_SAMPLES", "48"))
os.makedirs(OUT, exist_ok=True)
t0 = time.time()

bpy.ops.wm.open_mainfile(filepath=SRC, load_ui=False, use_scripts=False)
scene = bpy.context.scene
sources = [o for o in scene.objects if o.type in ("MESH", "CURVE", "FONT")
           and o.visible_get() and not o.hide_render]
print("sources :", len(sources))

# ---------- basse définition ----------
dg = bpy.context.evaluated_depsgraph_get()
total = 0
morceaux = []
for o in sources:
    if o.name in EXCLURE_BP:
        continue
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=False, depsgraph=dg)
    me.transform(o.matrix_world)
    n = sum(len(p.vertices) - 2 for p in me.polygons)
    total += n
    morceaux.append((o.name, me, n))
print(f"triangles {total} -> cible {TRIS}")

# objets faits de beaucoup de petits morceaux (tuiles...) : remaillés en une seule surface,
# le détail reviendra par la normal map
REMESH = {}
for item in os.environ.get("REMESH", "").split(","):
    if ":" in item:
        k, v = item.split(":")
        REMESH[k] = float(v)


def voxel(nom):
    for k, v in REMESH.items():
        if nom == k or nom.startswith(k + "."):
            return v
    return 0.0


objs = []
for nom, me, n in morceaux:
    ob = bpy.data.objects.new("BP_" + nom, me)
    scene.collection.objects.link(ob)
    ob.data.materials.clear()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(me)
    bm.free()
    vx = voxel(nom)
    if vx:
        m = ob.modifiers.new("vox", "REMESH")
        m.mode = "VOXEL"
        m.voxel_size = vx
        m.adaptivity = 0.0
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.modifier_apply(modifier=m.name)
    objs.append((ob, n))
POIDS = {}
for item in os.environ.get("POIDS", "").split(","):
    if ":" in item:
        k, v = item.split(":")
        POIDS[k] = float(v)
poids = {ob.name: POIDS.get(ob.name[3:], 1.0) for ob, _ in objs}
total = sum(n * poids[ob.name] for ob, n in objs)
for ob, n in objs:
    budget = TRIS * n * poids[ob.name] / total
    n2 = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if n2 > 300 and budget < n2:
        m = ob.modifiers.new("dec", "DECIMATE")
        m.ratio = max(budget, 100.0) / n2
        m.use_collapse_triangulate = True
for ob, _ in objs:
    bpy.context.view_layer.objects.active = ob
    for m in list(ob.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)
# sécurité : la décimation peut créer des pointes, on recolle les sommets sortis de l'objet d'origine
for ob, _ in objs:
    src = bpy.data.objects[ob.name[3:]]
    me_s = bpy.data.meshes.new_from_object(src.evaluated_get(dg), depsgraph=dg)
    me_s.transform(src.matrix_world)
    lo = Vector([min(v.co[i] for v in me_s.vertices) for i in range(3)])
    hi = Vector([max(v.co[i] for v in me_s.vertices) for i in range(3)])
    marge = (hi - lo).length * 0.01 + 1e-4
    sortis = 0
    from mathutils.bvhtree import BVHTree
    arbre = None
    for v in ob.data.vertices:
        if any(v.co[i] < lo[i] - marge or v.co[i] > hi[i] + marge for i in range(3)):
            if arbre is None:
                arbre = BVHTree.FromPolygons([w.co for w in me_s.vertices], [p.vertices[:] for p in me_s.polygons])
            q = arbre.find_nearest(v.co)[0]
            if q is not None:
                v.co = q
                sortis += 1
    if sortis:
        print(f"  {ob.name} : {sortis} sommets en pointe recollés")
    bpy.data.meshes.remove(me_s)
lourds = sorted(((sum(len(p.vertices) - 2 for p in ob.data.polygons), ob.name) for ob, _ in objs), reverse=True)
print("plus lourds :", lourds[:8])
UNI = [n for n in os.environ.get("UNI", "").split(",") if n]
for ob, _ in objs:
    a = ob.data.attributes.new("uni", "INT", "FACE")
    val = 1 if ob.name[3:] in UNI else 0
    a.data.foreach_set("value", [val] * len(ob.data.polygons))
objs = [ob for ob, _ in objs]
bpy.ops.object.select_all(action="DESELECT")
for ob in objs:
    ob.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
for ob in objs:
    bpy.context.view_layer.objects.active = ob
    for m in list(ob.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.object.join()
bp = bpy.context.view_layer.objects.active
bp.name = NOM
bp.data.name = NOM
print("pion :", len(bp.data.polygons), "faces", sum(len(p.vertices) - 2 for p in bp.data.polygons), "triangles")

# lissage avec arêtes vives au-delà de 40°
for p in bp.data.polygons:
    p.use_smooth = True
bm = bmesh.new()
bm.from_mesh(bp.data)
for e in bm.edges:
    if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(40):
        e.smooth = False
    elif len(e.link_faces) != 2:
        e.smooth = False
bm.to_mesh(bp.data)
bm.free()

# UV
bpy.ops.object.select_all(action="DESELECT")
bp.select_set(True)
bpy.context.view_layer.objects.active = bp
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, area_weight=0.0, scale_to_bounds=True)
bpy.ops.object.mode_set(mode="OBJECT")
# surfaces "unies" (la statue de marbre) : toutes au même endroit de la texture, une case de couleur fixe
COIN = 0.985
uni_attr = bp.data.attributes.get("uni")
uni = [0] * len(bp.data.polygons)
if uni_attr:
    uni_attr.data.foreach_get("value", uni)
uv = bp.data.uv_layers.active.data
if any(uni):
    for p in bp.data.polygons:
        for li in p.loop_indices:
            if uni[p.index]:
                uv[li].uv = (COIN, COIN)
            else:
                uv[li].uv = (uv[li].uv[0] * 0.96, uv[li].uv[1] * 0.96)
    # les surfaces unies ne servent pas de cible de cuisson : on les sépare le temps de cuire
print("faces unies :", sum(uni))

# ---------- cuisson ----------
mat = bpy.data.materials.new(NOM)
mat.use_nodes = True
bp.data.materials.append(mat)
nodes = mat.node_tree.nodes
tex = nodes.new("ShaderNodeTexImage")
nodes.active = tex

taille = max((Vector(bp.bound_box[6]) - Vector(bp.bound_box[0]))[:])
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.render.bake.use_selected_to_active = True
scene.render.bake.cage_extrusion = taille * 0.004
scene.render.bake.max_ray_distance = taille * 0.02
scene.render.bake.margin = 8
# occlusion locale seulement (sinon les zones très feuilletées, plumes, cheveux, deviennent noires)
if scene.world is None:
    scene.world = bpy.data.worlds.new("monde")
scene.world.light_settings.distance = taille * float(os.environ.get("AO_DIST", "0.03"))
for o in scene.objects:
    o.select_set(False)
for o in sources:
    o.select_set(True)
bp.select_set(True)
bpy.context.view_layer.objects.active = bp


def cuire(nom, kind, samples, colorspace="sRGB", **kw):
    img = bpy.data.images.new(f"{NOM}_{nom}", TEX, TEX, alpha=False, float_buffer=True)
    img.colorspace_settings.name = colorspace
    tex.image = img
    scene.cycles.samples = samples
    bpy.ops.object.bake(type=kind, **kw)
    a = np.array(img.pixels[:], dtype=np.float32).reshape(TEX, TEX, 4)
    print(f"  cuisson {nom} ok ({time.time() - t0:.0f} s)")
    return img, a


_, couleur = cuire("couleur", "DIFFUSE", 4, pass_filter={"COLOR"})
_, ao = cuire("ao", "AO", AO_SAMPLES, "Non-Color")
img_n, normal = cuire("normal", "NORMAL", 4, "Non-Color", normal_space="TANGENT")

# ---------- texture des détails ----------
lum = 0.2126 * couleur[..., 0] + 0.7152 * couleur[..., 1] + 0.0722 * couleur[..., 2]   # linéaire
lum = np.clip(lum, 0, 1) ** (1 / 2.2)                       # perceptuel
remplie = lum > 0.002
ref = np.percentile(lum[remplie], 80) if remplie.any() else 1.0
gris = np.clip(lum / max(ref, 1e-3), 0, 1.15)
gris = 0.45 + 0.55 * np.clip(gris, 0, 1)                     # on garde la couleur du joueur bien saturée
a_o = np.clip(ao[..., 0], 0, 1)
# léger flou de l'occlusion (bruit de cuisson)
k = np.array([1, 4, 6, 4, 1], np.float32)
k /= k.sum()
for ax in (0, 1):
    a_o = sum(np.roll(a_o, i - 2, axis=ax) * k[i] for i in range(5))
detail = gris * (0.30 + 0.70 * a_o ** 0.9)
detail = np.clip(detail, 0, 1)
if any(uni):
    c0 = int(TEX * 0.97)
    detail[c0:, c0:] = float(os.environ.get("GRIS_UNI", "0.92"))
    normal[c0:, c0:, 0] = 0.5
    normal[c0:, c0:, 1] = 0.5
    normal[c0:, c0:, 2] = 1.0
rgba = np.dstack([detail, detail, detail, np.ones_like(detail)])
img_d = bpy.data.images.new(f"{NOM}_details", TEX, TEX, alpha=False)
img_d.colorspace_settings.name = "sRGB"
img_d.pixels = rgba.ravel()
img_d.filepath_raw = os.path.join(OUT, f"{NOM}_details.png")
img_d.file_format = "PNG"
img_d.save()
nn = np.clip(normal, 0, 1)
img_n2 = bpy.data.images.new(f"{NOM}_normal8", TEX, TEX, alpha=False)
img_n2.colorspace_settings.name = "Non-Color"
img_n2.pixels = nn.ravel()
img_n2.filepath_raw = os.path.join(OUT, f"{NOM}_normal.png")
img_n2.file_format = "PNG"
img_n2.save()

# ---------- échelle de jeu : 1 unité de large, base à 0, centré ----------
mw = Matrix.Identity(4)
if REF:
    pts = []
    for o in sources:
        if o.name in REF:
            pts += [o.matrix_world @ Vector(c) for c in o.bound_box]
else:
    pts = [Vector(v.co) for v in bp.data.vertices]
xmin, xmax = min(p.x for p in pts), max(p.x for p in pts)
ymin, ymax = min(p.y for p in pts), max(p.y for p in pts)
zmin = min(v.co.z for v in bp.data.vertices)
largeur = max(xmax - xmin, ymax - ymin)
cx, cy = (xmin + xmax) / 2, (ymin + ymax) / 2
s = 1.0 / largeur
bp.data.transform(Matrix.Scale(s, 4) @ Matrix.Translation((-cx, -cy, -zmin)))
bp.data.update()
dims = Vector(bp.bound_box[6]) - Vector(bp.bound_box[0])
print(f"échelle 1/{largeur:.2f} -> pion {dims.x:.3f} x {dims.y:.3f} x {dims.z:.3f}")

# matériau simple pour l'aperçu (la texture est appliquée dans Unity)
nodes.clear()
outn = nodes.new("ShaderNodeOutputMaterial")
bs = nodes.new("ShaderNodeBsdfPrincipled")
mat.node_tree.links.new(bs.outputs[0], outn.inputs[0])

for o in list(scene.objects):
    if o != bp:
        bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.object.select_all(action="DESELECT")
bp.select_set(True)
bpy.context.view_layer.objects.active = bp
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f"{NOM}.fbx"), use_selection=True,
                         apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                         bake_space_transform=True, mesh_smooth_type="OFF", use_tspace=False,
                         add_leaf_bones=False, path_mode="STRIP", object_types={"MESH"})
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f"{NOM}_pion.blend"))
print(f"FINI {NOM} en {time.time() - t0:.0f} s")
