# -*- coding: utf-8 -*-
"""
LUCES DEL PUEBLO optimizadas (28-nov). La malla LucesPueblo (aleros, farolitos y espirales de 10 pinos) tenía
1,324 focos de 64 triángulos + 1,325 socketitos SUELTOS de 36 + cables: ~178k triángulos en 2,899 piezas.

Ahora cada foco es UNA sola pieza con su socket: prisma de 6 lados (material del cable) que sigue en una gota
redondita de 6 lados (material del foco), con la MISMA posición, dirección y tamaño que el par original (se mide de las
islas viejas). 58 triángulos por foco en vez de 100. Los cables largos se simplifican aparte (Decimate solo
sobre su grupo de vértices) para no tocar los focos.
Uso: exec(optimizar.py); exec(luces_pueblo_opt.py); optimizar_luces(copia=True)   -> "LucesPueblo_OPT"
"""
import bpy, bmesh, math
from mathutils import Vector, kdtree

FOCOS = ("Amb_FocoRojo", "Amb_FocoVerde", "Amb_FocoAzul", "Foco_Amarillo")
CABLE = "Arbol_Cable"
L6 = 6


def _base(eje):
    a = Vector((1, 0, 0)) if abs(eje.x) < 0.9 else Vector((0, 1, 0))
    u = eje.cross(a).normalized(); w = eje.cross(u).normalized()
    return u, w


def foco_pieza(bm, base, eje, largo_socket, r_socket, largo_foco, r_foco, mat_cable, mat_foco):
    """base = donde el socket toca el cable; eje = hacia la punta del foco."""
    u, w = _base(eje)
    def anillo(c, r, giro=0.0):
        return [bm.verts.new(c + (u * math.cos(2 * math.pi * j / L6 + giro) + w * math.sin(2 * math.pi * j / L6 + giro)) * r)
                for j in range(L6)]
    a0 = anillo(base, r_socket)
    a1 = anillo(base + eje * largo_socket, r_socket)
    pie = base + eje * largo_socket
    # gota redondita: (fracción del largo, fracción del radio); medio giro entre anillos => menos facetas visibles
    perfil = ((0.12, 0.78), (0.38, 1.0), (0.66, 0.9), (0.88, 0.5))
    anillos = [a1] + [anillo(pie + eje * largo_foco * f, r_foco * r, giro=(k + 1) * math.pi / L6)
                      for k, (f, r) in enumerate(perfil)]
    punta = bm.verts.new(pie + eje * largo_foco)
    t = bm.faces.new(list(reversed(a0))); t.material_index = mat_cable
    for j in range(L6):
        k = (j + 1) % L6
        f = bm.faces.new((a0[j], a0[k], a1[k], a1[j])); f.material_index = mat_cable
    for n in range(len(anillos) - 1):
        a, b = anillos[n], anillos[n + 1]
        for j in range(L6):
            k = (j + 1) % L6
            f = bm.faces.new((a[j], a[k], b[k], b[j])); f.material_index = mat_foco
    for j in range(L6):
        f = bm.faces.new((anillos[-1][j], anillos[-1][(j + 1) % L6], punta)); f.material_index = mat_foco


def optimizar_luces(copia=True, ratio_cable=0.45, nombre="LucesPueblo"):
    o = bpy.data.objects[nombre]
    antes = tris_de(o.data)
    if copia:
        nom = nombre + "_OPT"
        v = bpy.data.objects.get(nom)
        if v:
            me = v.data; bpy.data.objects.remove(v, do_unlink=True)
            if me.users == 0: bpy.data.meshes.remove(me)
        c = o.copy(); c.data = o.data.copy(); c.name = nom; c.data.name = nom
        for col in o.users_collection: col.objects.link(c)
        o = c
    me = o.data
    mats = [m.name for m in me.materials]
    i_cable = mats.index(CABLE)
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    grupos = _islas(bm)
    focos, sockets, borrar = [], [], []
    for g in grupos:
        vs = [bm.verts[i] for i in g]
        caras = {f for v in vs for f in v.link_faces}
        ms = {mats[f.material_index] for f in caras}
        cen = sum((v.co for v in vs), Vector()) / len(vs)
        ext = max(max(v.co[a] for v in vs) - min(v.co[a] for v in vs) for a in range(3))
        if len(ms) == 1 and next(iter(ms)) in FOCOS and len(caras) <= 80:
            focos.append((cen, ext, next(iter(ms)), vs)); borrar += vs
        elif ms == {CABLE} and len(caras) <= 40 and ext < 0.12:
            sockets.append((cen, ext, vs)); borrar += vs
    # emparejar cada foco con su socket más cercano
    kd = kdtree.KDTree(len(sockets))
    for i, (c, e, vs) in enumerate(sockets): kd.insert(c, i)
    kd.balance()
    pares = []
    usados = set()
    for (cf, ef, mat, vsf) in focos:
        c, i, d = kd.find(cf)
        if i is None or d > 0.2: pares.append((cf, ef, mat, vsf, None)); continue
        usados.add(i)
        pares.append((cf, ef, mat, vsf, sockets[i]))
    # medir eje y tamaños ANTES de borrar
    nuevos = []
    for (cf, ef, mat, vsf, s) in pares:
        if s is None:
            eje = Vector((0, 0, -1)); cs = cf - eje * ef * 0.5; es = ef * 0.4
        else:
            cs, es, vss = s
            eje = (cf - cs).normalized()
        # largo del foco: extensión de sus vértices a lo largo del eje
        proy = [(v.co - cf).dot(eje) for v in vsf]
        lf = max(proy) - min(proy)
        rf = max(((v.co - cf) - eje * (v.co - cf).dot(eje)).length for v in vsf)
        if s is not None:
            proy_s = [(v.co - cs).dot(eje) for v in vss]
            ls = max(proy_s) - min(proy_s)
            rs = max(((v.co - cs) - eje * (v.co - cs).dot(eje)).length for v in vss)
            base = cs + eje * min(proy_s)
            ls = max(ls, ((cf + eje * min(proy)) - base).dot(eje))      # que el socket llegue hasta el foco
        else:
            ls, rs, base = lf * 0.3, rf * 0.5, cf + eje * min(proy) - eje * lf * 0.3
        nuevos.append((base, eje, ls, rs, lf, rf, mats.index(mat)))
    bmesh.ops.delete(bm, geom=list({v for v in borrar}), context="VERTS")
    # grupo de vértices "cables": lo que queda (para que el Decimate no toque los focos nuevos)
    bm.to_mesh(me); bm.free()
    vg = o.vertex_groups.get("cables") or o.vertex_groups.new(name="cables")
    vg.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    if ratio_cable < 1.0:
        d = o.modifiers.new("opt_dec", "DECIMATE"); d.decimate_type = "COLLAPSE"; d.ratio = ratio_cable
        _evaluar(o)
        me = o.data
    bm = bmesh.new(); bm.from_mesh(me)
    for (base, eje, ls, rs, lf, rf, mi) in nuevos:
        foco_pieza(bm, base, eje, ls, rs, lf - 0.0, rf, i_cable, mi)
    for f in bm.faces: f.smooth = True     # suave como antes: con caras planas los vértices se triplicaban
    bm.to_mesh(me); bm.free(); me.update()
    o.vertex_groups.clear()
    print(f"{nombre}: {antes} -> {tris_de(me)} tris | focos {len(focos)}, sockets {len(sockets)} (emparejados {len(usados)})")
    return o
