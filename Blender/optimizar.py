# -*- coding: utf-8 -*-
"""
OPTIMIZAR MODELOS (28-nov): mismo diseño, una sola pieza conectada y muchos menos polígonos.

Por qué: muchos modelos se armaron con piezas SUELTAS encimadas (una esfera de cabeza metida en el cuerpo,
tubos de brazos clavados, tiritas de glaseado flotando encima, la franja roja de un bastón enroscada sobre el
blanco). Eso tiene 3 problemas:
  1) no se ve "conectado": en cada unión hay un corte, la franja empieza y termina de golpe;
  2) las partes metidas dentro de otra se dibujan aunque nadie las vea (triángulos tirados a la basura);
  3) cada pieza suelta tiene su propia orilla con muchos segmentos.

Cómo:
  fusionar(o)   -> separa las piezas (islas), las une con un BOOLEANO EXACTO (Union) en UN cuerpo cerrado:
                   desaparece todo lo que quedaba por dentro y las uniones quedan como un solo borde continuo.
                   Cada cara conserva su material (el color no cambia).
  simplificar(o, ratio, angulo)
                -> 1) disuelve caras casi planas (sin cruzar bordes de material: el dibujo se respeta)
                   2) Decimate por colapso hasta 'ratio' (opcional) y caras planas (estilo low-poly).
  optimizar(nombre, ratio, angulo, copia=True) -> todo junto; con copia=True trabaja sobre "<nombre>_OPT"
                   (el original no se toca hasta que el alumno aprueba; aplicar(nombre) lo pasa al original).
  analizar(nombre) -> triángulos, piezas sueltas y materiales.

Uso: exec(modelado.py); exec(vista.py); exec(optimizar.py); optimizar("Galleta", ratio=0.3)
"""
import bpy, bmesh, math, mathutils


def _islas(bm):
    bm.verts.ensure_lookup_table()
    vistos, grupos = set(), []
    for v in bm.verts:
        if v.index in vistos: continue
        pila, g = [v], []
        vistos.add(v.index)
        while pila:
            x = pila.pop(); g.append(x.index)
            for e in x.link_edges:
                w = e.other_vert(x)
                if w.index not in vistos: vistos.add(w.index); pila.append(w)
        grupos.append(g)
    return grupos


def tris_de(me):
    return sum(len(p.vertices) - 2 for p in me.polygons)


def analizar(nombre):
    o = bpy.data.objects[nombre]
    bm = bmesh.new(); bm.from_mesh(o.data)
    n = len(_islas(bm)); bm.free()
    r = dict(objeto=nombre, tris=tris_de(o.data), piezas=n, materiales=len(o.data.materials))
    print(r)
    return r


def _escena_de(o):
    return o.users_scene[0] if o.users_scene else bpy.data.scenes["Scene"]


def _evaluar(o):
    """Aplica los modificadores de o sobre su propia malla (sin bpy.ops, sin cambiar la ventana)."""
    esc = _escena_de(o); vl = esc.view_layers[0]
    temporal = not o.visible_get(view_layer=vl)  # colección oculta o excluida (p. ej. PinosLOD): sin esto NO se evalúan los modificadores
    if temporal: esc.collection.objects.link(o)
    dg = vl.depsgraph
    dg.update()
    nueva = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    if temporal: esc.collection.objects.unlink(o)
    for m in list(o.modifiers): o.modifiers.remove(m)
    viejo = o.data
    if len(nueva.materials) == 0:
        for m in viejo.materials: nueva.materials.append(m)
    o.data = nueva
    nombre = viejo.name
    # las copias enlazadas (VT_ de la Vitrina) también pasan a la malla nueva; si no, la vieja sigue viva y la nueva
    # queda como "X.001" => Unity pierde la referencia al reexportar
    for otro in bpy.data.objects:
        if otro.data == viejo: otro.data = nueva
    if viejo.users == 0: bpy.data.meshes.remove(viejo)
    nueva.name = nombre


def fusionar(o, solver="EXACT"):
    """Une todas las piezas sueltas de o en un solo cuerpo (booleano Union)."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    grupos = _islas(bm)
    if len(grupos) <= 1:
        bm.free(); return 1
    # cada isla a un objeto temporal dentro de una colección temporal
    _escena_de(o).view_layers[0].update()     # matrix_world al día (si se acaba de mover, seguía la vieja)
    col = bpy.data.collections.new("_fusion_tmp")
    _escena_de(o).collection.children.link(col)
    bm.verts.ensure_lookup_table()
    # la isla más grande se queda en o; las demás son operandos
    grupos.sort(key=len, reverse=True)
    temporales = []
    for g in grupos[1:]:
        sel = set(g)
        b2 = bm.copy()
        b2.verts.ensure_lookup_table()
        bmesh.ops.delete(b2, geom=[v for v in b2.verts if v.index not in sel], context="VERTS")
        me = bpy.data.meshes.new("_isla"); b2.to_mesh(me); b2.free()
        for m in o.data.materials: me.materials.append(m)
        t = bpy.data.objects.new("_isla", me); t.matrix_world = o.matrix_world.copy()
        col.objects.link(t); temporales.append(t)
    keep = set(grupos[0])
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in keep], context="VERTS")
    bm.to_mesh(o.data); bm.free()
    mod = o.modifiers.new("fusion", "BOOLEAN")
    mod.operation = "UNION"; mod.operand_type = "COLLECTION"; mod.collection = col
    mod.solver = solver
    if solver == "EXACT":
        mod.use_self = True; mod.use_hole_tolerant = True
        try: mod.material_mode = "TRANSFER"
        except Exception: pass
    _evaluar(o)
    for t in temporales:
        me = t.data; bpy.data.objects.remove(t, do_unlink=True); bpy.data.meshes.remove(me)
    bpy.data.collections.remove(col)
    return len(grupos)


def simplificar(o, ratio=1.0, angulo=4.0, soldar=0.0008, plano=None):
    """plano=None respeta el sombreado que ya tenía (mayoría de caras). OJO: caras planas = cada cara con sus propios
    vértices; en mallas de piezas chiquitas (focos, hojitas) eso TRIPLICA los vértices aunque bajen los triángulos."""
    me = o.data
    if plano is None:
        suaves = sum(1 for p in me.polygons if p.use_smooth)
        plano = suaves < len(me.polygons) / 2
    bm = bmesh.new(); bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=soldar)
    # caras planas juntas -> polígonos grandes (sin cruzar bordes de material)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(angulo), use_dissolve_boundaries=False,
                             verts=bm.verts, edges=bm.edges, delimit={"MATERIAL"})
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(me); bm.free()
    if ratio < 1.0:
        d = o.modifiers.new("opt_dec", "DECIMATE"); d.decimate_type = "COLLAPSE"; d.ratio = ratio
        d.use_collapse_triangulate = True
        _evaluar(o)
        me = o.data
    bm = bmesh.new(); bm.from_mesh(me)
    for f in bm.faces: f.smooth = not plano
    bm.to_mesh(me); bm.free()
    for e in me.edges: e.use_edge_sharp = False
    me.update()


def optimizar(nombre, ratio=1.0, angulo=4.0, copia=True, fusion=True):
    o = bpy.data.objects[nombre]
    antes = tris_de(o.data)
    if copia:
        nom = nombre + "_OPT"
        viejo = bpy.data.objects.get(nom)
        if viejo:
            me = viejo.data; bpy.data.objects.remove(viejo, do_unlink=True)
            if me.users == 0: bpy.data.meshes.remove(me)
        c = o.copy(); c.data = o.data.copy(); c.name = nom; c.data.name = nom
        for col in o.users_collection: col.objects.link(c)
        c.parent = None; c.matrix_world = o.matrix_world.copy()
        c.location = c.location + mathutils.Vector((1.0, 0, 0)) * max(o.dimensions)   # a un lado: que no se encimen
        o = c
    for m in list(o.modifiers):
        if m.type in {"SUBSURF", "WEIGHTED_NORMAL", "DECIMATE"}: o.modifiers.remove(m)
    piezas = fusionar(o) if fusion else None
    simplificar(o, ratio=ratio, angulo=angulo)
    despues = tris_de(o.data)
    bm = bmesh.new(); bm.from_mesh(o.data); n = len(_islas(bm)); bm.free()
    print(f"{nombre}: {antes} -> {despues} tris ({100 * despues / max(antes, 1):.0f}%), piezas {piezas} -> {n}")
    return o


def aplicar(nombre):
    """Pasa la malla de <nombre>_OPT al objeto original (mismo nombre de objeto y de malla, mismo pivote)."""
    o = bpy.data.objects[nombre]; c = bpy.data.objects[nombre + "_OPT"]
    me_nueva = c.data
    me_vieja = o.data; nom = me_vieja.name
    bpy.data.objects.remove(c, do_unlink=True)
    # la copia se generó con la matriz de mundo del original: pasar sus vértices al espacio local del original
    o.data = me_nueva
    if me_vieja.users == 0: bpy.data.meshes.remove(me_vieja)
    me_nueva.name = nom
    for m in list(o.modifiers):
        if m.type in {"SUBSURF", "WEIGHTED_NORMAL", "DECIMATE"}: o.modifiers.remove(m)
    print("aplicado", nombre, tris_de(me_nueva), "tris")


def simplificar_protegiendo(o, ratio, angulo, proteger=("Foco",)):
    """Como simplificar(), pero las islas que tocan materiales cuyo nombre contiene algo de 'proteger' (focos chiquitos)
    se apartan y regresan intactas. El Decimate borraba los focos de la corona del portón (el grupo de vértices
    del modificador solo baja la prioridad, no los protege)."""
    me = o.data; mats = [m.name for m in me.materials]
    idx = {i for i, n in enumerate(mats) if any(p in n for p in proteger)}
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table()
    sel = set()
    for g in _islas(bm):
        if any(f.material_index in idx for i in g for f in bm.verts[i].link_faces): sel |= set(g)
    aparte = bm.copy(); aparte.verts.ensure_lookup_table()
    bmesh.ops.delete(aparte, geom=[v for v in aparte.verts if v.index not in sel], context="VERTS")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index in sel], context="VERTS")
    bm.to_mesh(me); bm.free()
    simplificar(o, ratio=ratio, angulo=angulo)
    me = o.data; tmp = bpy.data.meshes.new("_aparte"); aparte.to_mesh(tmp); aparte.free()
    bm = bmesh.new(); bm.from_mesh(me); bm.from_mesh(tmp); bm.to_mesh(me); bm.free(); bpy.data.meshes.remove(tmp)
    me.validate(); me.update()
    return len(sel)
