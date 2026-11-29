# -*- coding: utf-8 -*-
"""
TAZA DE CHOCOLATE (v1.7, intro animada): Tilo regresa de la bodega con su chocolate, ve el árbol tumbado y se le cae.
Low-poly (caras planas, ~400 triángulos), UNA sola malla:
  - cuerpo = perfil de revolución de 12 lados (por fuera, borde redondeado y por dentro: es hueca de verdad);
  - franja blanca a media altura = caras del mismo cuerpo con otro material (sin piezas encimadas);
  - asa = tubo de 6 lados que entra en la pared;
  - chocolate (disco con un poco de onda) y 3 bombones (cubitos biselados) flotando.
El origen queda en el centro de la base (para pararla en la mano / el piso). Mira a -Y (el asa hacia +X).
El vapor NO va en el modelo: son partículas en Unity (se ve mejor y no pesa).
Uso: exec(modelado.py); exec(taza.py); hacer_taza(); exportar_glb(con_hijos(o), "Taza.glb", raiz=o)
"""
import bpy, bmesh, math
from mathutils import Vector

LADOS_T = 12
ROJO, BLANCO, CHOCO, BOMBON = range(4)


def _revolucion(bm, perfil, mats):
    """perfil = [(r, z), ...] de afuera-abajo a adentro-abajo; mats[i] = material del tramo i -> i+1."""
    anillos = []
    for (r, z) in perfil:
        if r < 1e-6:
            anillos.append([bm.verts.new((0, 0, z))])
        else:
            anillos.append([bm.verts.new((r * math.cos(2 * math.pi * j / LADOS_T), r * math.sin(2 * math.pi * j / LADOS_T), z))
                            for j in range(LADOS_T)])
    for i in range(len(anillos) - 1):
        a, b = anillos[i], anillos[i + 1]
        for j in range(LADOS_T):
            k = (j + 1) % LADOS_T
            if len(a) == 1: f = bm.faces.new((a[0], b[k], b[j]))
            elif len(b) == 1: f = bm.faces.new((a[j], a[k], b[0]))
            else: f = bm.faces.new((a[j], a[k], b[k], b[j]))
            f.material_index = mats[i]


def taza(bm):
    R, H, G = 0.055, 0.12, 0.006      # radio, alto, grosor de pared
    perfil = [(0.0, 0.0), (R - 0.008, 0.0), (R - 0.002, 0.004), (R, 0.012),     # base
              (R + 0.002, 0.048), (R + 0.002, 0.068),                            # franja blanca
              (R + 0.004, H - 0.004), (R + 0.002, H), (R - G + 0.001, H),       # borde redondeado
              (R - G, H - 0.01), (R - G - 0.002, 0.016), (0.0, 0.014)]          # por dentro, hasta el fondo
    mats = [ROJO, ROJO, ROJO, ROJO, BLANCO, ROJO, ROJO, ROJO, ROJO, ROJO, ROJO]
    _revolucion(bm, perfil, mats)
    # chocolate: disco con onda suave (un poco abajo del borde)
    zc, rc = H - 0.016, R - G - 0.0005
    centro = bm.verts.new((0, 0, zc + 0.002))
    aro = [bm.verts.new((rc * math.cos(2 * math.pi * j / LADOS_T), rc * math.sin(2 * math.pi * j / LADOS_T),
                         zc + 0.0015 * math.sin(3 * 2 * math.pi * j / LADOS_T))) for j in range(LADOS_T)]
    for j in range(LADOS_T):
        f = bm.faces.new((centro, aro[j], aro[(j + 1) % LADOS_T])); f.material_index = CHOCO
    # asa: tubo que sale de la pared y regresa (los extremos quedan metidos en la pared)
    asa = [(R - 0.004, 0, 0.098), (R + 0.022, 0, 0.102), (R + 0.036, 0, 0.078), (R + 0.034, 0, 0.048),
           (R + 0.018, 0, 0.032), (R - 0.004, 0, 0.034)]
    loft(bm, asa, [(0.0075, 0.0095)] * len(asa), mat=ROJO, segs=6, sub=2, tapas=(False, False), arriba=Vector((0, 1, 0)))
    # bombones: cubitos biselados medio hundidos en el chocolate
    import mathutils
    for (x, y, giro) in ((-0.014, 0.012, 0.3), (0.016, 0.004, -0.5), (-0.002, -0.017, 1.0)):
        caja(bm, (x, y, zc + 0.006), (0.019, 0.019, 0.016), mat=BOMBON, bisel=0.004, segs=1,
             giro=mathutils.Matrix.Rotation(giro, 3, "Z") @ mathutils.Matrix.Rotation(0.25, 3, "X"))


def hacer_taza():
    mats = [material("Taza_Rojo", (0.72, 0.07, 0.07), rugosidad=0.35),
            material("Taza_Blanco", (0.93, 0.9, 0.86), rugosidad=0.4),
            material("Taza_Chocolate", (0.23, 0.11, 0.05), rugosidad=0.25),
            material("Taza_Bombon", (1.0, 0.95, 0.92), rugosidad=0.8)]
    col = bpy.data.collections.get("Taza")
    if col is None:
        col = bpy.data.collections.new("Taza"); bpy.data.scenes["Scene"].collection.children.link(col)
    o = bpy.data.objects.get("Taza")
    if o is None:
        o = bpy.data.objects.new("Taza", bpy.data.meshes.new("Taza")); col.objects.link(o)
    o.location = (0, 0, 0)
    me_vieja = o.data
    bm = bmesh.new(); taza(bm)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = False
    me = bpy.data.meshes.new("Taza_tmp"); bm.to_mesh(me); bm.free()
    for m in mats: me.materials.append(m)
    o.data = me
    if me_vieja.users == 0: bpy.data.meshes.remove(me_vieja)
    me.name = "Taza"
    for m in list(o.modifiers): o.modifiers.remove(m)
    print("Taza:", sum(len(p.vertices) - 2 for p in me.polygons), "triángulos")
    return o
