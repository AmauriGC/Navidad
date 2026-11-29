# -*- coding: utf-8 -*-
"""
GALLETA v3 (28-nov, optimización): el MISMO diseño de galleta.py (mismas medidas, glaseado, ojos, cachetes,
sonrisa, botones y moño) pero:
  - menos segmentos y SIN Subsurf (antes 4180 triángulos por galleta, con 10 en la escena = 41.8k);
  - las decoraciones se hunden 1.5 mm en la masa (antes flotaban 3-6 mm encima) para que el booleano
    las una con el cuerpo: queda UNA sola pieza, sin cortes, y sin caras escondidas por dentro.
Uso: exec(modelado.py); exec(vista.py); exec(optimizar.py); exec(galleta_v3.py); hacer_galleta_v3()
     -> objeto "Galleta_OPT" para comparar; aplicar("Galleta") lo pasa al original; exportar con exportar_glb.
"""
import bpy, bmesh, math
from mathutils import Vector

G3 = 0.045        # medio grosor (igual que galleta.py)
H = 0.0015        # cuánto se hunden las decoraciones en la masa


def galleta_v3(bm):
    MASA, GLAS, ROJO, VERDE, NEGRO = range(5)
    esfera(bm, (0, 0, 0.17), (0.115, G3, 0.11), mat=MASA, segs=14, anillos=7)                       # cabeza
    loft(bm, [(0, 0, 0.08), (0, 0, -0.02), (0, 0, -0.1)], [(0.1, G3), (0.115, G3), (0.1, G3)], mat=MASA, segs=12, sub=2,
         domo=0.5, arriba=Vector((0, 1, 0)))                                                          # cuerpo
    for s in (-1, 1):
        brazo = [(s * 0.04, 0, 0.04), (s * 0.15, 0, 0.06), (s * 0.21, 0, 0.1)]
        loft(bm, brazo, [(0.05, G3 * 0.95), (0.045, G3 * 0.95), (0.042, G3 * 0.95)], mat=MASA, segs=10, sub=2, domo=0.9,
             arriba=Vector((0, 1, 0)))
        pierna = [(s * 0.03, 0, -0.06), (s * 0.08, 0, -0.17), (s * 0.11, 0, -0.25)]
        loft(bm, pierna, [(0.055, G3 * 0.95), (0.05, G3 * 0.95), (0.048, G3 * 0.95)], mat=MASA, segs=10, sub=2, domo=0.9,
             arriba=Vector((0, 1, 0)))
        for lado in (-1, 1):
            y = lado * (G3 * 0.95 + 0.004 - H)
            for (cx, cz, ang) in ((s * 0.19, 0.09, 0.4 * s), (s * 0.1, -0.22, 1.3 * s)):
                zz = []
                for k in range(7):
                    t = (k / 6 - 0.5) * 0.085
                    d = Vector((math.cos(ang), 0, math.sin(ang)))
                    perp = Vector((-d.z, 0, d.x))
                    zz.append(tuple(Vector((cx, y, cz)) + perp * t + d * (0.014 if k % 2 else -0.014)))
                loft(bm, zz, [(0.008, 0.006)] * 7, mat=GLAS, segs=4, sub=1, domo=0.9)
        esfera(bm, (s * 0.04, -G3 - 0.003 + H, 0.19), (0.016, 0.01, 0.02), mat=NEGRO, segs=8, anillos=4)
        esfera(bm, (s * 0.075, -G3 - 0.002 + H, 0.14), (0.016, 0.006, 0.012), mat=ROJO, segs=8, anillos=3)
    arco = [(0.045 * math.sin(a), -G3 - 0.004 + H, 0.135 - 0.02 * math.cos(a)) for a in (-1.2, -0.6, 0, 0.6, 1.2)]
    loft(bm, arco, [(0.007, 0.006)] * 5, mat=GLAS, segs=4, sub=2, domo=0.9)
    for k, z in enumerate((0.04, -0.01, -0.06)):
        esfera(bm, (0, -G3 - 0.006 + H, z), (0.022, 0.012, 0.022), mat=ROJO if k % 2 == 0 else VERDE, segs=8, anillos=4)
    for s in (-1, 1):
        loft(bm, [(0, -G3 - 0.004 + H, 0.075), (s * 0.035, -G3 - 0.008 + H, 0.09), (s * 0.045, -G3 - 0.006 + H, 0.07),
                  (0, -G3 - 0.004 + H, 0.075)], [(0.012, 0.006)] * 4, mat=ROJO, segs=4, sub=2, domo=0.5)


def hacer_galleta_v3(ratio=1.0, angulo=3.0):
    orig = bpy.data.objects["Galleta"]
    nom = "Galleta_OPT"
    viejo = bpy.data.objects.get(nom)
    if viejo:
        me = viejo.data; bpy.data.objects.remove(viejo, do_unlink=True)
        if me.users == 0: bpy.data.meshes.remove(me)
    me = bpy.data.meshes.new(nom); o = bpy.data.objects.new(nom, me)
    for c in orig.users_collection: c.objects.link(o)
    for m in orig.data.materials: me.materials.append(m)
    bm = bmesh.new(); galleta_v3(bm)
    # la galleta original se exportó con su escala real: medir la caja y ajustar a la misma
    bm.to_mesh(me); bm.free()
    o.matrix_world = orig.matrix_world.copy()
    import mathutils
    def caja(ob):
        vs = [v.co for v in ob.data.vertices]
        return mathutils.Vector([max(v[i] for v in vs) - min(v[i] for v in vs) for i in range(3)])
    k = caja(orig).z / caja(o).z
    me.transform(mathutils.Matrix.Scale(k, 4))
    piezas = fusionar(o)
    simplificar(o, ratio=ratio, angulo=angulo)
    bm = bmesh.new(); bm.from_mesh(o.data); n = len(_islas(bm)); bm.free()
    o.location = orig.location + mathutils.Vector((0.7, 0, 0))     # a un lado del original para compararlas
    print("Galleta v3:", tris_de(orig.data), "->", tris_de(o.data), "tris | piezas", piezas, "->", n, "| escala", round(k, 3))
    return o
