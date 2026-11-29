# -*- coding: utf-8 -*-
"""
FAROLITOS v4 (28-nov, optimización): el bastón de caramelo en UNA sola pieza.

Antes (v3): poste negro + espiral roja ENCIMA (otra pieza, empezaba y terminaba cortada) + arco negro aparte +
5 anillos rojos sueltos en el arco. ~1,500 triángulos solo en eso y se notaban los cortes.
Ahora: un TUBO continuo que sube por el poste y se dobla en el arco hasta la punta de donde cuelga la linterna.
La franja roja son CARAS DEL MISMO TUBO pintadas de rojo: los anillos del tubo están "torcidos" (cada anillo gira
un poco más que el anterior) para que las aristas sigan exactamente la hélice; así la franja tiene orillas
limpias, sin escalones y sin cortes desde la base hasta la punta del arco.
Después se fusiona todo el farolito (booleano) en un solo cuerpo y se simplifica (optimizar.py).

Lo demás (base, anillos, linterna, alambre, moño, ramita, nieve) se conserva igual => el centro del vidrio sigue
en (0, -0.27, 1.32): las luces de Unity y las guirnaldas entre farolitos no se mueven.
Uso: exec(modelado.py); exec(optimizar.py); exec(farolitos_v4.py); farolito_v4("Farolito_00", copia=True)
     hacer_farolitos_v4()  -> los 42
"""
import bpy, bmesh, math
from mathutils import Vector

TOP_F = 1.78
R_ARCO = 0.135          # = |VIDRIO.y| / 2 de farolitos.py
LADOS = 6
PASO = 0.34             # metros por vuelta de la franja
ROJAS = (0, 1)          # 2 de 6 caras de cada anillo => franja de 1/3 del contorno
SUB = 2                 # anillos por cada cara de giro (con 1 el tubo se veía como cuerda torcida, con dientes)


def _camino(s_total_poste, z0):
    """Devuelve función s -> (punto, tangente, radio) y la longitud total."""
    L_arco = math.pi * R_ARCO
    L = s_total_poste + L_arco

    def f(s):
        if s <= s_total_poste:
            z = z0 + s
            r = 0.037 - 0.007 * (z - z0) / s_total_poste   # 0.037: no coincidir con la base (0.04)
            return Vector((0, 0, z)), Vector((0, 0, 1)), r
        a = (s - s_total_poste) / R_ARCO
        p = Vector((0, -R_ARCO + math.cos(a) * R_ARCO, TOP_F + math.sin(a) * R_ARCO))
        t = Vector((0, -math.sin(a), math.cos(a)))
        return p, t, 0.03
    return f, L


def baston(bm, mat_negro, mat_rojo, z0=0.15):
    f, L = _camino(TOP_F - z0, z0)
    n = max(2, int(round(L / PASO * LADOS * SUB)))
    anillos = []
    for k in range(n + 1):
        s = L * k / n
        p, t, r = f(s)
        u = Vector((1, 0, 0))                     # el camino vive en el plano YZ: X siempre es perpendicular
        w = t.cross(u).normalized()
        giro = 2 * math.pi * s / PASO
        anillo = []
        for j in range(LADOS):
            th = 2 * math.pi * j / LADOS + giro
            anillo.append(bm.verts.new(p + (u * math.cos(th) + w * math.sin(th)) * r))
        anillos.append(anillo)
    for k in range(n):
        a, b = anillos[k], anillos[k + 1]
        for j in range(LADOS):
            cara = bm.faces.new((a[j], a[(j + 1) % LADOS], b[(j + 1) % LADOS], b[j]))
            cara.material_index = mat_rojo if j in ROJAS else mat_negro
    # tapa de abajo (queda dentro de la base) y punta redondeada (cono corto) al final del arco
    c0 = bm.faces.new(list(reversed(anillos[0]))); c0.material_index = mat_negro
    p, t, r = f(L)
    tip = bm.verts.new(p + t * r * 0.6)
    for j in range(LADOS):
        cara = bm.faces.new((anillos[-1][j], anillos[-1][(j + 1) % LADOS], tip))
        cara.material_index = mat_negro
    return n


def _quitar_baston_viejo(bm, mats):
    """Borra poste, espiral roja, arco y anillos rojos del arco (las islas que forman el bastón v3)."""
    bm.verts.ensure_lookup_table()
    grupos = _islas(bm)
    borrar = []
    for g in grupos:
        vs = [bm.verts[i] for i in g]
        zs = [v.co.z for v in vs]; ys = [v.co.y for v in vs]; rs = [v.co.xy.length for v in vs]
        caras = {f for v in vs for f in v.link_faces}
        nombres = {mats[f.material_index].name for f in caras}
        zmin, zmax, ymin = min(zs), max(zs), min(ys)
        poste = nombres == {"Ext_MetalNegro"} and zmin < 0.25 and zmax > 1.7 and max(rs) < 0.06
        espiral = nombres == {"Amb_Rojo"} and zmin < 0.3 and zmax > 1.6 and max(rs) < 0.09
        arco = nombres == {"Ext_MetalNegro"} and zmin > 1.7 and zmax > 1.9 and ymin < -0.25 and len(caras) > 100
        anillo_rojo = nombres == {"Amb_Rojo"} and zmin > 1.76 and (zmax - zmin) < 0.1 and ymin > -0.33
        if poste or espiral or arco or anillo_rojo:
            borrar += vs
    bmesh.ops.delete(bm, geom=borrar, context="VERTS")
    return len(borrar)


def farolito_v4(nombre, copia=False, ratio=0.85, fusion=False):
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
        c.location = c.location + Vector((0.8, 0, 0))
        o = c
    me = o.data
    mats = list(me.materials)
    idx = {m.name: i for i, m in enumerate(mats)}
    bm = bmesh.new(); bm.from_mesh(me)
    _quitar_baston_viejo(bm, mats)
    bm.to_mesh(me); bm.free(); me.update()
    piezas = fusionar(o) if fusion else None   # la linterna cuelga y el moño va amarrado: piezas aparte a propósito
    # se simplifica TODO MENOS el bastón: el Decimate junta caras a lo largo del tubo y revolvía la franja roja
    simplificar(o, ratio=ratio, angulo=3.0)
    me = o.data
    bm = bmesh.new(); bm.from_mesh(me)
    baston(bm, idx["Ext_MetalNegro"], idx["Amb_Rojo"])
    for f in bm.faces: f.smooth = False
    bm.to_mesh(me); bm.free(); me.update()
    bm = bmesh.new(); bm.from_mesh(o.data); n = len(_islas(bm)); bm.free()
    print(f"{nombre}: {antes} -> {tris_de(o.data)} tris | piezas {piezas} -> {n}")
    return o


def hacer_farolitos_v4(ratio=0.85):
    tot0 = tot1 = 0
    for o in sorted([o for o in bpy.data.objects if o.name.startswith("Farolito_") and not o.name.endswith("_OPT")
                     and o.type == "MESH" and o.users_scene and o.users_scene[0].name == "Scene"], key=lambda o: o.name):
        tot0 += tris_de(o.data)
        farolito_v4(o.name, copia=False, ratio=ratio)
        tot1 += tris_de(o.data)
    print("farolitos v4:", tot0, "->", tot1)
