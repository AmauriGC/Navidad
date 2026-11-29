using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// INTRO ANIMADA (v1.7). Antes la intro eran letras sobre pantalla negra; ahora cada línea del guion se VE:
///   1. "Polo Norte · 11:47"           -> negro (como antes)
///   2. "Todos se fueron a dormir"     -> vista del pueblo: las ventanas de las casas se apagan una por una
///   3. "Todos... menos Tilo"          -> Tilo junto al Gran Árbol ARMADO
///   4. "NO tocar la Máquina 7"        -> la cámara pasa a Siete
///   5. "Fue por su chocolate"         -> Tilo camina hacia la bodega (la cámara lo sigue)
///   6. ¡ZAAP! (IntroZaap, ya existía) -> los 3 cascanueces SALEN de la caja, corren, tumban el árbol
///                                        (las piezas salen volando) y se van a sus lugares a "dormir"
///   7. Tilo regresa con la taza humeando, ve el árbol... y se le cae el chocolate.
/// Luego sigue lo de siempre: diálogo IntroTaller con el árbol desarmado.
/// Los subtítulos (Linea.S) van en la caja de abajo para que la escena se vea detrás.
/// </summary>
public partial class DirectorJuego
{
    static readonly Vector3 PuntoTilo = new Vector3(-0.9f, 0f, -2.6f);      // frente al árbol, haciendo guardia
    static readonly Vector3 PuntoBodega = new Vector3(11f, 0f, -2.5f);      // la puerta al establo (por ahí sale y por ahí regresa)
    // ruta de salida a mano (la del NavMesh pasaba ENCIMA de Regalo_3: los regalos no recortan el NavMesh y Tilo
    // se subía y bajaba del regalo). Revisada con CapsuleCast: no toca regalos, letreros, mesas ni cubetas.
    static readonly Vector3[] RutaSalida = {
        new Vector3(1.6f, 0f, -2.4f), new Vector3(3.4f, 0f, -0.6f), new Vector3(6.8f, 0f, -0.6f),
        new Vector3(11f, 0f, -1.2f), new Vector3(13f, 0f, -0.9f), new Vector3(13.6f, 0f, 2.4f) };   // el último: dentro del establo, fuera de cuadro
    static readonly Vector3 PuntoRegreso = new Vector3(3.7f, 0f, -0.8f);    // donde se detiene al ver el árbol (piso libre, fuera del tapete)

    readonly List<Renderer> ventanasApagadas = new List<Renderer>();

    // ------------------------------------------------------------------ cascanueces en la caja
    const float EscalaEnCaja = 0.27f;                 // 2.1 m -> ~57 cm: caben parados en la caja del lote 24
    readonly Dictionary<Cascanueces, Pose> lugarCascanueces = new Dictionary<Cascanueces, Pose>();
    readonly Dictionary<Cascanueces, Vector3> escalaCascanueces = new Dictionary<Cascanueces, Vector3>();

    static Vector3 HuecoCaja(int i) { return new Vector3(PosCajaLote.x - 0.32f + i * 0.32f, 0.04f, PosCajaLote.z); }

    // ------------------------------------------------------------------ piezas sueltas
    // Mientras el árbol está ARMADO (inicio de la intro) no deben verse sus piezas regadas por el taller:
    // se esconden y aparecen justo cuando los cascanueces lo tumban.
    readonly List<Behaviour> piezasEscondidas = new List<Behaviour>();
    readonly List<Renderer> piezasEscondidasR = new List<Renderer>();

    void EsconderPiezasSueltas()
    {
        piezasEscondidas.Clear(); piezasEscondidasR.Clear();
        // por TIPO (los objetos se llaman Esfera_1, Rama_2, Maceta...: filtrar por nombre "Pieza_" dejaba fuera casi todas)
        var tipos = new HashSet<string> { "Maceta", "Rama", "Esfera", "Guirnalda", "EstrellaRota", "Estrella", "Refaccion" };
        foreach (var r in FindObjectsByType<Recogible>(FindObjectsSortMode.None))
        {
            if (!tipos.Contains(r.tipo)) continue;      // la zanahoria (muñeco de nieve) se queda
            foreach (var rend in r.GetComponentsInChildren<Renderer>()) if (rend.enabled) { rend.enabled = false; piezasEscondidasR.Add(rend); }
            foreach (var l in r.GetComponentsInChildren<Light>()) if (l.enabled) { l.enabled = false; piezasEscondidas.Add(l); }
        }
    }

    void MostrarPiezasSueltas()
    {
        foreach (var r in piezasEscondidasR) if (r != null) r.enabled = true;
        foreach (var l in piezasEscondidas) if (l != null) l.enabled = true;
        piezasEscondidasR.Clear(); piezasEscondidas.Clear();
    }

    // ------------------------------------------------------------------ huellas de los cascanueces
    // "Huellas pequeñitas... de madera" (Tilo lo dice en IntroTaller): al correr dejan huellas de aserrín
    // que se quedan en el piso toda la noche.
    Transform huellas;
    Material matHuella;

    void Huella(Vector3 pos, Vector3 dir, bool izquierda)
    {
        if (huellas == null) huellas = new GameObject("Huellas_Cascanueces").transform;
        dir.y = 0f; if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();
        Vector3 lado = Vector3.Cross(Vector3.up, dir) * (izquierda ? -0.08f : 0.08f);
        var h = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(h.GetComponent<Collider>());
        h.name = "Huella"; h.transform.SetParent(huellas, true);
        h.transform.position = new Vector3(pos.x, 0.004f, pos.z) + lado;
        h.transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0f, Random.Range(-6f, 6f), 0f);
        h.transform.localScale = new Vector3(0.1f, 0.004f, 0.17f);
        var r = h.GetComponent<Renderer>();
        // el material por defecto de CreatePrimitive no viene en los builds (salía MORADO en web/teléfono):
        // se usa un material glTF de la taza (Resources) y el color aserrín va en el MaterialPropertyBlock
        if (matHuella == null)
        {
            var taza = Resources.Load<GameObject>("Taza");
            if (taza != null) foreach (var tr in taza.GetComponentsInChildren<Renderer>(true))
                foreach (var m in tr.sharedMaterials) if (m != null && m.name.StartsWith("Taza_Blanco")) matHuella = m;
        }
        if (matHuella != null) r.sharedMaterial = matHuella;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = true;
        var mpb = new MaterialPropertyBlock();
        Color aserrin = new Color(0.86f, 0.72f, 0.5f);
        mpb.SetColor("_BaseColor", aserrin); mpb.SetColor("baseColorFactor", aserrin); mpb.SetFloat("_Smoothness", 0.05f);
        mpb.SetFloat("metallicFactor", 0f); mpb.SetFloat("roughnessFactor", 0.95f); mpb.SetColor("emissiveFactor", Color.black);
        r.SetPropertyBlock(mpb);
    }

    void MeterCascanuecesEnCaja()
    {
        lugarCascanueces.Clear(); escalaCascanueces.Clear();
        int i = 0;
        foreach (var c in cascanueces)
        {
            if (c == null) continue;
            lugarCascanueces[c] = new Pose(c.transform.position, c.transform.rotation);
            escalaCascanueces[c] = c.transform.localScale;
            var ag = c.GetComponent<NavMeshAgent>(); if (ag) ag.enabled = false;
            c.transform.SetPositionAndRotation(HuecoCaja(i), Quaternion.LookRotation(Vector3.forward));   // viendo hacia afuera de la caja
            c.transform.localScale = escalaCascanueces[c] * EscalaEnCaja;
            i++;
        }
    }

    /// <summary>Cada cascanueces a su lugar, de su tamaño, dormido y con su agente (en negro, al terminar la escena).</summary>
    void RegresarCascanueces()
    {
        foreach (var kv in lugarCascanueces)
        {
            var c = kv.Key; if (c == null) continue;
            var anim = c.GetComponentInChildren<CascanuecesAnimador>(); if (anim) { anim.velocidadFalsa = -1f; anim.ojosForzados = -1f; }
            c.transform.SetPositionAndRotation(kv.Value.position, kv.Value.rotation);
            c.transform.localScale = escalaCascanueces[c];
            var ag = c.GetComponent<NavMeshAgent>();
            if (ag) { ag.enabled = true; ag.Warp(kv.Value.position); }
        }
    }

    IEnumerator IntroAnimada()
    {
        // 1) Polo Norte (negro). Mientras, los cascanueces se van a la caja del lote 24 (chiquitos): así no se ven
        //    parados en el taller antes de tiempo
        MeterCascanuecesEnCaja();
        EsconderPiezasSueltas();
        yield return UIHistoria.Esperar(Guion.IntroPolo);

        // 2) el pueblo se va a dormir
        UIFundido.Negro(1f);
        Vector3 camPueblo = new Vector3(6f, 15f, -12f), miraPueblo = new Vector3(-26f, 2f, -32f);
        MoverCamaraFija(camPueblo, miraPueblo);
        yield return null;
        StartCoroutine(UIFundido.A(0f, 1f));
        StartCoroutine(MoverCamara(camPueblo, camPueblo + new Vector3(-4f, -2.5f, -3f), miraPueblo, 10f, false));
        StartCoroutine(ApagarPueblo(camPueblo));
        yield return UIHistoria.Esperar(Guion.IntroPueblo);
        yield return UIFundido.A(1f, 0.6f);

        // 3) Tilo junto al árbol (armado y bonito)
        var partes = PartesArbol();
        foreach (var p in partes) p.go.SetActive(true);
        // Tilo hace guardia frente al árbol, mirando hacia la cámara (el árbol queda detrás de él)
        Vector3 c0 = new Vector3(-2.2f, 1.5f, -7.2f), c1 = new Vector3(-1.5f, 1.4f, -6.6f);
        Vector3 haciaCam = c0 - PuntoTilo; haciaCam.y = 0f;
        if (elfo != null) { elfo.Guiar(Vector3.zero); elfo.Teletransportar(PuntoTilo, Quaternion.LookRotation(haciaCam)); }
        Vector3 miraTilo = Vector3.Lerp(PuntoTilo, arbol.transform.position, 0.5f) + Vector3.up * 1.6f;
        MoverCamaraFija(c0, miraTilo);
        yield return null;
        StartCoroutine(UIFundido.A(0f, 0.8f));
        StartCoroutine(MoverCamara(c0, c1, miraTilo, 6f, false));
        yield return UIHistoria.Esperar(Guion.IntroTilo);

        // 4) la regla: NO tocar la Máquina 7 (la cámara pasa a Siete)
        // corte (si la cámara viaja, atraviesa el árbol) y acercamiento lento a Siete
        Vector3 camSiete = PosSiete + new Vector3(-2.6f, 0.5f, -4.2f);
        MoverCamaraFija(camSiete, PosSiete);
        StartCoroutine(MoverCamara(camSiete, PosSiete + new Vector3(-1.9f, 0.35f, -3.1f), PosSiete, 4f, false));
        yield return UIHistoria.Esperar(Guion.IntroRegla);

        // 5) Tilo va por su chocolate (primero voltea hacia la bodega: la cámara va DETRÁS de él y si
        //    siguiera mirando a la cámara, "detrás" quedaría dentro del árbol)
        if (elfo != null)
        {
            var ruta = new NavMeshPath();
            Vector3 dirSalida = RutaSalida[0] - jugador.position; dirSalida.y = 0f;
            if (dirSalida.sqrMagnitude > 0.01f) elfo.Teletransportar(jugador.position, Quaternion.LookRotation(dirSalida));
        }
        bool siguiendo = true;
        // la cámara lo sigue hasta la puerta y ahí se queda: Tilo cruza y se pierde dentro del establo
        StartCoroutine(SeguirElfo(() => siguiendo && jugador.position.x < PuntoBodega.x - 2.2f));
        var camino = StartCoroutine(CaminarRuta(RutaSalida, 9f));
        yield return UIHistoria.Esperar(Guion.IntroChocolate);
        yield return camino;
        yield return UIFundido.A(1f, 0.6f);
        siguiendo = false;
        if (elfo != null) elfo.Guiar(Vector3.zero);
        var ocultos = new List<Renderer>();                                               // está en la bodega
        foreach (var r in jugador.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; ocultos.Add(r); }

        // 6) ¡ZAAP! y los cascanueces tumban el árbol
        yield return IntroZaap();
        yield return CascanuecesTumbanArbol(partes);

        // 7) Tilo regresa con su chocolate... y se le cae
        RestaurarPueblo();
        foreach (var r in ocultos) if (r != null) r.enabled = true;
        yield return RegresaTilo();
        // ahora sí aparecen las piezas regadas: la siguiente toma es "¿¡EL ÁRBOL!?" con el taller desarmado
        MostrarPiezasSueltas();
    }

    // ------------------------------------------------------------------ 2) pueblo
    IEnumerator ApagarPueblo(Vector3 desde)
    {
        var casas = new List<Renderer>();
        foreach (var r in FindObjectsByType<MeshRenderer>())
            if (r.name.StartsWith("Casa_") && r.enabled && r.gameObject.activeInHierarchy) casas.Add(r);
        // primero las que se ven en la toma (más cerca de la cámara), luego las demás
        casas.Sort((a, b) => (a.bounds.center - desde).sqrMagnitude.CompareTo((b.bounds.center - desde).sqrMagnitude));
        yield return new WaitForSeconds(1.2f);
        var mpb = new MaterialPropertyBlock();
        foreach (var r in casas)
        {
            r.GetPropertyBlock(mpb);
            mpb.SetColor("emissiveFactor", Color.black); mpb.SetColor("_EmissionColor", Color.black);
            r.SetPropertyBlock(mpb);
            ventanasApagadas.Add(r);
            GestorAudio.Efecto("tick", 0.25f, 0.1f);
            yield return new WaitForSeconds(Random.Range(0.45f, 0.8f));
        }
    }

    void RestaurarPueblo()
    {
        foreach (var r in ventanasApagadas) if (r != null) r.SetPropertyBlock(null);
        ventanasApagadas.Clear();
    }

    // ------------------------------------------------------------------ 5) caminar / seguir al elfo
    /// <summary>Lleva al elfo caminando por el NavMesh hasta 'destino' (máximo 'maxSeg' segundos).</summary>
    IEnumerator CaminarElfo(Vector3 destino, float maxSeg)
    {
        if (elfo == null) yield break;
        var path = new NavMeshPath();
        Vector3[] puntos = NavMesh.CalculatePath(jugador.position, destino, NavMesh.AllAreas, path) && path.corners.Length > 1
            ? path.corners : new[] { jugador.position, destino };
        yield return CaminarRuta(puntos, maxSeg, 1);
    }

    /// <summary>Tilo camina por estos puntos, en orden (desde 'desde'; 0 = el primero de la lista).</summary>
    IEnumerator CaminarRuta(Vector3[] puntos, float maxSeg, int desde = 0)
    {
        if (elfo == null) yield break;
        float t0 = Time.time;
        for (int i = desde; i < puntos.Length; i++)
        {
            while (Time.time - t0 < maxSeg)
            {
                Vector3 d = puntos[i] - jugador.position; d.y = 0f;
                if (d.magnitude < 0.35f) break;
                elfo.Guiar(d.normalized);
                yield return null;
            }
        }
        elfo.Guiar(Vector3.zero);
    }

    /// <summary>La cámara va detrás y a un lado del elfo mientras 'sigue()' sea true.</summary>
    IEnumerator SeguirElfo(System.Func<bool> sigue)
    {
        bool primero = true; Vector3 pos = Vector3.zero;
        int mia = ++tomaCamara;
        while (sigue() && mia == tomaCamara)
        {
            Vector3 atras = -jugador.forward; atras.y = 0f;
            // a un lado: el que queda LEJOS del árbol (si no, al pasar junto a él la cámara se mete en las ramas)
            Vector3 lado = Vector3.Cross(Vector3.up, atras).normalized;
            Vector3 alArbol = arbol.transform.position - jugador.position; alArbol.y = 0f;
            if (Vector3.Dot(lado, alArbol) > 0f) lado = -lado;
            Vector3 meta = jugador.position + atras.normalized * 3.6f + lado * 1.4f + Vector3.up * 2.2f;
            pos = primero ? meta : Vector3.Lerp(pos, meta, 2.5f * Time.deltaTime);   // empieza con corte: si viaja, cruza el árbol
            if (primero) Cortar();
            primero = false;
            camCinematica.transform.position = pos;
            camCinematica.transform.LookAt(jugador.position + Vector3.up * 1.0f);
            yield return null;
        }
    }

    // ------------------------------------------------------------------ 6) cascanueces + árbol
    struct ParteArbol { public GameObject go; public Vector3 pos; public Quaternion rot; public Vector3 escala; }

    List<ParteArbol> PartesArbol()
    {
        var l = new List<ParteArbol>();
        foreach (var e in arbol.etapas)
            foreach (var p in e.partes)
                if (p) l.Add(new ParteArbol { go = p, pos = p.transform.localPosition, rot = p.transform.localRotation, escala = p.transform.localScale });
        return l;
    }

    IEnumerator CascanuecesTumbanArbol(List<ParteArbol> partes)
    {
        // primero la CAJA: se sacude y los tres brincan fuera creciendo en el aire
        Vector3 camCaja = PosCajaLote + new Vector3(0.9f, 1.3f, 4.2f), miraCaja = PosCajaLote + new Vector3(0f, 0.5f, 1.2f);
        MoverCamaraFija(camCaja, miraCaja);
        yield return null;
        StartCoroutine(UIFundido.A(0f, 0.6f));
        StartCoroutine(MoverCamara(camCaja, camCaja + new Vector3(0.3f, 0.2f, 0.6f), miraCaja, 3f, false));

        // la caja se sacude: algo quiere salir
        var caja = GameObject.Find("Caja_Lote24");
        Vector3 caja0 = caja != null ? caja.transform.position : Vector3.zero;
        for (float t = 0f; t < 1.1f; t += Time.deltaTime)
        {
            Vector3 sacudida = new Vector3(Random.Range(-1f, 1f), Random.Range(0f, 1f), Random.Range(-1f, 1f)) * 0.025f;
            if (caja != null) caja.transform.position = caja0 + sacudida;
            int k = 0;   // los de adentro se sacuden con la caja
            foreach (var c in cascanueces) if (c != null) c.transform.position = HuecoCaja(k++) + sacudida;
            if (Random.value < 0.06f) GestorAudio.Efecto3D("clac", PosCajaLote, 0.8f);
            yield return null;
        }
        if (caja != null) caja.transform.position = caja0;

        // ¡salen los tres! (uno tras otro) y corren al árbol
        var lista = new List<Cascanueces>();
        foreach (var c in cascanueces) if (c != null) lista.Add(c);
        int llegaron = 0; bool tumbado = false;
        var corridas = new List<Coroutine>();
        for (int i = 0; i < lista.Count; i++)
        {
            var c = lista[i];
            corridas.Add(StartCoroutine(SalirYCorrer(c, i, () => { llegaron++; })));
            yield return new WaitForSeconds(0.35f);
        }
        yield return new WaitForSeconds(0.55f);       // el último termina de crecer

        // luego, plano abierto desde un lado: corren hacia el árbol
        Vector3 cam = new Vector3(-6.8f, 3.4f, -1.2f), mira = new Vector3(0.6f, 0.9f, -3.6f);
        MoverCamaraFija(cam, mira);
        StartCoroutine(MoverCamara(cam, cam + new Vector3(0.6f, -0.3f, -0.8f), mira, 7f, false));
        // en cuanto el primero llega al árbol: ¡PUM!
        float espera = 0f;
        while (llegaron == 0 && espera < 4f) { espera += Time.deltaTime; yield return null; }
        if (!tumbado) { tumbado = true; StartCoroutine(TumbarArbol(partes)); }
        yield return new WaitForSeconds(2.4f);
        yield return UIFundido.A(1f, 0.6f);

        // en negro: cada uno en su lugar, dormido y como estaba
        foreach (var co in corridas) if (co != null) StopCoroutine(co);
        RegresarCascanueces();
        // el árbol, desarmado como lo espera el juego (por si alguna pieza no terminó de volar)
        foreach (var p in partes)
        {
            p.go.SetActive(false);
            p.go.transform.localPosition = p.pos; p.go.transform.localRotation = p.rot; p.go.transform.localScale = p.escala;
        }
    }

    /// <summary>Un cascanueces brinca fuera de la caja, corre al árbol, lo empuja y sale corriendo hacia su lugar.</summary>
    IEnumerator SalirYCorrer(Cascanueces c, int i, System.Action alLlegar)
    {
        var ag = c.GetComponent<NavMeshAgent>(); if (ag) ag.enabled = false;
        var anim = c.GetComponentInChildren<CascanuecesAnimador>();
        Vector3 lugar = lugarCascanueces.ContainsKey(c) ? lugarCascanueces[c].position : c.transform.position;
        Vector3 escala = escalaCascanueces.ContainsKey(c) ? escalaCascanueces[c] : c.transform.localScale;
        Vector3 chico = escala * EscalaEnCaja;
        // brinco fuera de la caja: sale chiquito y CRECE en el aire (la cuerda mágica de Siete)
        Vector3 a = c.transform.position, b = PosCajaLote + new Vector3(-0.5f + i * 0.5f, -0.35f, 1.3f);
        GestorAudio.Efecto3D("boing", a, 0.9f);
        GestorAudio.Efecto3D("cas_arranque", a, 0.7f);
        Vector3 dirSalto = b - a; dirSalto.y = 0f;
        c.transform.rotation = Quaternion.LookRotation(dirSalto);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.45f)
        {
            c.transform.position = Vector3.Lerp(a, b, t) + Vector3.up * 4f * t * (1f - t) * 0.9f;
            float crece = Mathf.SmoothStep(0f, 1f, t);
            c.transform.localScale = Vector3.Lerp(chico, escala, crece) * (1f + Mathf.Sin(t * Mathf.PI) * 0.12f);   // un "pop" al crecer
            yield return null;
        }
        c.transform.localScale = escala;
        c.transform.position = new Vector3(b.x, 0f, b.z);
        // corre al árbol (cada uno por un lado) y luego a su lugar
        if (anim) anim.velocidadFalsa = 3.6f;
        Vector3 lado = Quaternion.Euler(0f, -35f + i * 35f, 0f) * Vector3.back;
        Vector3 alArbol = arbol.transform.position + lado * 1.25f; alArbol.y = 0f;
        yield return CorrerPor(c, alArbol, 3.8f);
        if (alLlegar != null) alLlegar();
        GestorAudio.Efecto3D("clac", c.transform.position + Vector3.up, 1.2f);
        yield return new WaitForSeconds(0.25f);
        yield return CorrerPor(c, lugar, 3.8f);
        if (anim) anim.velocidadFalsa = 0f;
    }

    IEnumerator CorrerPor(Cascanueces c, Vector3 destino, float vel)
    {
        Vector3[] pts = RutaLibre(c.transform.position, destino);
        float paso = 0f; bool izq = false;
        for (int k = 1; k < pts.Length; k++)
        {
            while (true)
            {
                Vector3 d = pts[k] - c.transform.position; d.y = 0f;
                if (d.magnitude < 0.08f) break;
                float avance = Mathf.Min(d.magnitude, vel * Time.deltaTime);
                c.transform.position += d.normalized * avance;
                paso += avance;
                if (paso > 0.55f) { paso = 0f; izq = !izq; Huella(c.transform.position, d, izq); }
                c.transform.rotation = Quaternion.Slerp(c.transform.rotation, Quaternion.LookRotation(d), 12f * Time.deltaTime);
                yield return null;
            }
        }
    }

    // ------------------------------------------------------------------ camino libre (A*)
    // El NavMesh NO esquiva regalos, mesas ni letreros (no recortan la malla) y los cascanueces de la intro se
    // mueven a mano: los atravesaban. Aquí se busca un camino en una rejilla de 0.3 m donde cada celda está en el
    // NavMesh y no choca con nada (OverlapCapsule), y luego se "estira" quitando puntos que se ven entre sí.
    const float CeldaRuta = 0.3f, RadioRuta = 0.3f;

    bool Bloquea(Collider col)
    {
        if (col.isTrigger) return false;
        if (col.GetComponentInParent<Cascanueces>() != null) return false;
        if (jugador != null && col.transform.IsChildOf(jugador)) return false;
        return true;
    }

    bool PuntoLibre(Vector3 p)
    {
        NavMeshHit h;
        if (!NavMesh.SamplePosition(p, out h, 0.35f, NavMesh.AllAreas)) return false;
        foreach (var c in Physics.OverlapCapsule(p + Vector3.up * (0.3f + RadioRuta), p + Vector3.up * 1.3f, RadioRuta, ~(1 << 9), QueryTriggerInteraction.Ignore))
            if (Bloquea(c)) return false;
        return true;
    }

    bool TramoLibre(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a; d.y = 0f; float L = d.magnitude;
        if (L < 0.01f) return true;
        Vector3 a1 = a + Vector3.up * (0.3f + RadioRuta);
        foreach (var h in Physics.CapsuleCastAll(a1, a1 + Vector3.up * 0.7f, RadioRuta, d / L, L, ~(1 << 9), QueryTriggerInteraction.Ignore))
            if (Bloquea(h.collider)) return false;
        NavMeshHit nh;
        return !NavMesh.Raycast(a, b, out nh, NavMesh.AllAreas);
    }

    Vector3[] RutaLibre(Vector3 desde, Vector3 hasta)
    {
        desde.y = 0f; hasta.y = 0f;
        if (TramoLibre(desde, hasta)) return new[] { desde, hasta };
        float minX = Mathf.Min(desde.x, hasta.x) - 5f, minZ = Mathf.Min(desde.z, hasta.z) - 5f;
        int nx = Mathf.CeilToInt((Mathf.Abs(desde.x - hasta.x) + 10f) / CeldaRuta), nz = Mathf.CeilToInt((Mathf.Abs(desde.z - hasta.z) + 10f) / CeldaRuta);
        System.Func<int, int, Vector3> P = (i, j) => new Vector3(minX + i * CeldaRuta, 0f, minZ + j * CeldaRuta);
        var libre = new sbyte[nx, nz];   // 0 = sin revisar, 1 = libre, -1 = ocupado
        System.Func<int, int, bool> L = (i, j) =>
        {
            if (i < 0 || j < 0 || i >= nx || j >= nz) return false;
            if (libre[i, j] == 0) libre[i, j] = (sbyte)(PuntoLibre(P(i, j)) ? 1 : -1);
            return libre[i, j] == 1;
        };
        int si = Mathf.RoundToInt((desde.x - minX) / CeldaRuta), sj = Mathf.RoundToInt((desde.z - minZ) / CeldaRuta);
        int gi = Mathf.RoundToInt((hasta.x - minX) / CeldaRuta), gj = Mathf.RoundToInt((hasta.z - minZ) / CeldaRuta);
        // la meta: la celda libre más cercana (junto al árbol hay regalos)
        if (!L(gi, gj))
        {
            float mejor = float.MaxValue; int bi = gi, bj = gj;
            for (int r = 1; r <= 8 && mejor == float.MaxValue; r++)
                for (int i = gi - r; i <= gi + r; i++) for (int j = gj - r; j <= gj + r; j++)
                    if (L(i, j)) { float dd = (P(i, j) - hasta).sqrMagnitude; if (dd < mejor) { mejor = dd; bi = i; bj = j; } }
            gi = bi; gj = bj;
        }
        var g = new Dictionary<int, float>(); var de = new Dictionary<int, int>();
        var abiertos = new List<int>();
        int ini = si * nz + sj, meta = gi * nz + gj;
        g[ini] = 0f; abiertos.Add(ini);
        int[] di = { 1, -1, 0, 0, 1, 1, -1, -1 }, dj = { 0, 0, 1, -1, 1, -1, 1, -1 };
        bool encontrado = false; int vueltas = 0;
        while (abiertos.Count > 0 && vueltas++ < 20000)
        {
            int mejorK = 0; float mejorF = float.MaxValue;
            for (int k = 0; k < abiertos.Count; k++)
            {
                int c = abiertos[k]; float f = g[c] + Vector2.Distance(new Vector2(c / nz, c % nz), new Vector2(gi, gj));
                if (f < mejorF) { mejorF = f; mejorK = k; }
            }
            int act = abiertos[mejorK]; abiertos.RemoveAt(mejorK);
            if (act == meta) { encontrado = true; break; }
            int ai = act / nz, aj = act % nz;
            for (int k = 0; k < 8; k++)
            {
                int ni = ai + di[k], nj = aj + dj[k];
                if (!L(ni, nj)) continue;
                int n = ni * nz + nj; float ng = g[act] + (k < 4 ? 1f : 1.414f);
                float viejo;
                if (g.TryGetValue(n, out viejo) && viejo <= ng) continue;
                g[n] = ng; de[n] = act;
                if (!abiertos.Contains(n)) abiertos.Add(n);
            }
        }
        if (!encontrado)
        {
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(desde, hasta, NavMesh.AllAreas, path) && path.corners.Length > 1 ? path.corners : new[] { desde, hasta };
        }
        var celdas = new List<Vector3>();
        for (int c = meta; ; c = de[c]) { celdas.Add(P(c / nz, c % nz)); if (c == ini || !de.ContainsKey(c)) break; }
        celdas.Reverse(); celdas[0] = desde;
        // estirar: de cada punto, saltar al más lejano que se vea sin chocar
        var ruta = new List<Vector3> { celdas[0] };
        int idx = 0;
        while (idx < celdas.Count - 1)
        {
            int sig = idx + 1;
            for (int k = celdas.Count - 1; k > idx + 1; k--) if (TramoLibre(celdas[idx], celdas[k])) { sig = k; break; }
            ruta.Add(celdas[sig]); idx = sig;
        }
        return ruta.ToArray();
    }

    /// <summary>¡PUM! Las piezas del árbol salen volando en arco, girando, y desaparecen al caer.</summary>
    IEnumerator TumbarArbol(List<ParteArbol> partes)
    {
        GestorAudio.Efecto("susto", 0.5f, 0f);
        GestorAudio.Efecto3D("soltar", arbol.transform.position + Vector3.up, 1f);
        TemblorCamara.Sacudir(0.35f);
        foreach (var p in partes)
            if (p.go.activeSelf) StartCoroutine(VolarParte(p));
        yield return new WaitForSeconds(0.6f);
        GestorAudio.Efecto3D("colocar", arbol.transform.position, 0.8f);
    }

    IEnumerator VolarParte(ParteArbol p)
    {
        var t = p.go.transform;
        Vector3 desde = t.position;
        Vector3 dir = desde - arbol.transform.position; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Random.insideUnitSphere;
        dir.y = 0f; dir = (dir.normalized + Random.insideUnitSphere * 0.4f).normalized;
        Vector3 hasta = desde + dir * Random.Range(1.2f, 3f); hasta.y = 0.15f;
        Vector3 giro = Random.onUnitSphere * Random.Range(300f, 600f);
        float dur = Random.Range(0.6f, 0.95f), alto = Random.Range(0.6f, 1.4f);
        yield return new WaitForSeconds(Random.Range(0f, 0.12f));
        for (float k = 0f; k < 1f; k += Time.deltaTime / dur)
        {
            t.position = Vector3.Lerp(desde, hasta, k) + Vector3.up * 4f * k * (1f - k) * alto;
            t.Rotate(giro * Time.deltaTime, Space.World);
            t.localScale = p.escala * Mathf.Lerp(1f, 0.6f, k);
            yield return null;
        }
        p.go.SetActive(false);
        t.localPosition = p.pos; t.localRotation = p.rot; t.localScale = p.escala;
    }

    // ------------------------------------------------------------------ 7) la taza
    IEnumerator RegresaTilo()
    {
        if (elfo == null) yield break;
        // regresa por la MISMA ruta por la que salió, al revés: empieza dentro del establo (fuera de cuadro) y cruza
        // la puerta por en medio (antes aparecía en (11, -2.5), pegado al marco, y se veía atravesando la madera)
        var rutaRegreso = new List<Vector3>();
        for (int k = RutaSalida.Length - 1; k >= 2; k--) rutaRegreso.Add(RutaSalida[k]);
        rutaRegreso.Add(PuntoRegreso);
        Vector3 haciaDentro = rutaRegreso[1] - rutaRegreso[0]; haciaDentro.y = 0f;
        elfo.Teletransportar(rutaRegreso[0], Quaternion.LookRotation(haciaDentro));
        var animador = jugador.GetComponentInChildren<ElfoAnimador>();
        GameObject taza = null;
        var prefab = Resources.Load<GameObject>("Taza");
        Transform mano = null;
        foreach (var t in jugador.GetComponentsInChildren<Transform>(true)) if (t.name == "PuntoMano") { mano = t; break; }
        if (prefab != null && mano != null)
        {
            taza = Instantiate(prefab, mano);
            taza.transform.localPosition = Vector3.zero; taza.transform.localRotation = Quaternion.identity;
        }
        if (animador) animador.llevaTaza = true;

        // plano: Tilo entra caminando hacia la cámara, contento con su chocolate
        Vector3 cam = new Vector3(0.6f, 1.5f, -4.4f);
        MoverCamaraFija(cam, jugador.position + Vector3.up);
        yield return null;
        StartCoroutine(UIFundido.A(0f, 0.6f));
        var camina = StartCoroutine(CaminarRuta(rutaRegreso.ToArray(), 8f, 1));
        for (float t = 0f; t < 9f && Vector3.Distance(Plano(jugador.position), Plano(PuntoRegreso)) > 0.4f; t += Time.deltaTime)
        {
            camCinematica.transform.LookAt(jugador.position + Vector3.up * 0.9f);
            yield return null;
        }
        yield return camina;
        // voltea al árbol...
        Vector3 haciaArbol = arbol.transform.position - jugador.position; haciaArbol.y = 0f;
        Quaternion r0 = jugador.rotation, r1 = Quaternion.LookRotation(haciaArbol);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.35f) { jugador.rotation = Quaternion.Slerp(r0, r1, t); yield return null; }
        jugador.rotation = r1;
        // cámara del lado del árbol: se le ve la cara de susto (y el árbol tumbado en primer plano)
        Vector3 lado = Vector3.Cross(Vector3.up, haciaArbol.normalized);
        Vector3 cabeza = jugador.position + Vector3.up * 1.0f;
        Vector3 camCara = CamaraLibre(cabeza, new[] {
            jugador.position + haciaArbol.normalized * 2.6f + lado * 1.1f + Vector3.up * 1.4f,
            jugador.position + haciaArbol.normalized * 2.6f - lado * 1.1f + Vector3.up * 1.4f,
            jugador.position + haciaArbol.normalized * 1.8f + lado * 1.6f + Vector3.up * 1.2f,
            jugador.position + lado * 2.4f + Vector3.up * 1.4f });
        StartCoroutine(MoverCamara(camCinematica.transform.position, camCara, jugador.position + Vector3.up * 1.0f, 0.8f, true));
        yield return new WaitForSeconds(1.2f);
        // ...y se le cae el chocolate
        if (animador) animador.llevaTaza = false;
        if (taza != null) yield return TirarTaza(taza);
    }

    static Vector3 Plano(Vector3 v) { v.y = 0f; return v; }

    /// <summary>El primer lugar de 'opciones' desde donde se ve 'objetivo' sin nada en medio (muebles, letreros, paredes).
    /// Ignora al elfo y la capa SoloCamara... pero NO la de Decoración: un letrero enfrente sí estorba.</summary>
    Vector3 CamaraLibre(Vector3 objetivo, Vector3[] opciones)
    {
        int mascara = ~(1 << 9);
        foreach (var o in opciones)
        {
            bool tapado = false;
            foreach (var h in Physics.RaycastAll(o, objetivo - o, Vector3.Distance(o, objetivo) - 0.25f, mascara, QueryTriggerInteraction.Ignore))
                if (!h.transform.IsChildOf(jugador)) { tapado = true; break; }
            if (!tapado && !Physics.CheckSphere(o, 0.2f, mascara, QueryTriggerInteraction.Ignore)) return o;
        }
        return opciones[0];
    }

    IEnumerator TirarTaza(GameObject taza)
    {
        var t = taza.transform;
        t.SetParent(null, true);
        Vector3 desde = t.position;
        Vector3 hasta = desde + jugador.forward * 0.45f; hasta.y = 0.0f;
        Quaternion r0 = t.rotation, r1 = Quaternion.AngleAxis(100f, jugador.right) * r0;
        GestorAudio.Efecto("susto", 0.35f, 0f);
        for (float k = 0f; k < 1f; k += Time.deltaTime / 0.5f)
        {
            t.position = Vector3.Lerp(desde, hasta, k) + Vector3.up * 4f * k * (1f - k) * 0.25f;
            t.rotation = Quaternion.Slerp(r0, r1, k * k);
            yield return null;
        }
        t.position = hasta + Vector3.up * 0.06f; t.rotation = r1;
        GestorAudio.Efecto3D("soltar", hasta, 1f);
        GestorAudio.Efecto3D("impacto_nieve", hasta, 0.8f);
        TemblorCamara.Sacudir(0.12f);
        var vapor = taza.GetComponentInChildren<ParticleSystem>(); if (vapor) vapor.Stop();
        // charquito de chocolate que crece (se queda en el piso toda la noche)
        Material choco = null;
        var rend = taza.GetComponentInChildren<Renderer>();
        if (rend != null) foreach (var m in rend.sharedMaterials) if (m != null && m.name.StartsWith("Taza_Chocolate")) choco = m;
        var charco = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(charco.GetComponent<Collider>());
        charco.name = "Charco_Chocolate";
        charco.transform.position = hasta + jugador.forward * 0.25f + Vector3.up * 0.012f;
        var rc = charco.GetComponent<Renderer>(); if (choco != null) rc.sharedMaterial = choco;
        rc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (float k = 0f; k < 1f; k += Time.deltaTime / 0.7f)
        {
            float e = Mathf.Sin(k * Mathf.PI * 0.5f);
            charco.transform.localScale = new Vector3(0.75f * e, 0.004f, 0.55f * e);
            yield return null;
        }
        // cámara a la taza tirada
        Vector3 tz = t.position;
        Vector3 haciaCam = camCinematica.transform.position - tz; haciaCam.y = 0f; haciaCam.Normalize();
        Vector3 ladoT = Vector3.Cross(Vector3.up, haciaCam);
        Vector3 camTaza = CamaraLibre(tz + Vector3.up * 0.1f, new[] {
            tz + haciaCam * 1.4f + ladoT * 0.4f + Vector3.up * 0.8f, tz - haciaCam * 1.4f + Vector3.up * 0.8f,
            tz + ladoT * 1.4f + Vector3.up * 0.8f, tz - ladoT * 1.4f + Vector3.up * 0.8f });
        yield return MoverCamara(camCinematica.transform.position, camTaza, tz + Vector3.up * 0.1f, 0.9f, true);
        yield return new WaitForSeconds(1.4f);
    }
}
