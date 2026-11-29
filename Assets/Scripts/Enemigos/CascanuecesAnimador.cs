using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Animación PROCEDURAL del cascanueces (sin Animator, puro código con senos):
///  - Dormido/Congelado: rígido como juguete.
///  - Caminando: paso de soldadito (piernas rectas, brazos contrarios, rebote).
///  - Sospecha: gira la cabeza de lado a lado.
///  - Persecución: la mandíbula "muerde" (clac-clac-clac) y se inclina hacia adelante.
///  - Aturdido: la cabeza da vueltas tambaleándose.
///  - Los OJOS brillan en rojo según qué tan alerta está (emisión del material).
/// </summary>
public class CascanuecesAnimador : MonoBehaviour
{
    public Cascanueces ia;
    public float amplitudPaso = 32f;
    // rojo intenso: con brillo 6 y algo de verde el ACES lo volvía rosa/salmón casi blanco
    public Color colorOjos = new Color(1f, 0f, 0.02f);
    public float brilloOjos = 1.4f;      // probado en Unity con ACES: 1.2-1.8 rojo intenso; 2.5 ya se aclara al centro
    [Tooltip("Cuánto abre la mandíbula al morder en Persecución (grados). Con la cara v3 más de ~14° mete la barba al pecho.")]
    public float mordidaMax = 12f;

    Transform piernaL, piernaR, brazoL, brazoR, cuerpo, cabeza, mandibula;
    Vector3 cuerpoPos0;
    NavMeshAgent agente;
    Material matOjos; int propEmision;
    float fase, despertarT = -1f;
    bool estabaDespierto;

    void Awake()
    {
        if (ia == null) ia = GetComponentInParent<Cascanueces>();
        agente = GetComponentInParent<NavMeshAgent>();
        piernaL = Buscar("Cas_PiernaL"); piernaR = Buscar("Cas_PiernaR");
        brazoL = Buscar("Cas_BrazoL"); brazoR = Buscar("Cas_BrazoR");
        cuerpo = Buscar("Cas_Cuerpo"); cabeza = Buscar("Cas_Cabeza"); mandibula = Buscar("Cas_Mandibula");
        if (cuerpo) cuerpoPos0 = cuerpo.localPosition;
        modeloPos0 = transform.localPosition;

        // Buscamos el material de los ojos en la cabeza (glTFast guarda la emisión en "emissiveFactor")
        if (cabeza != null)
        {
            var r = cabeza.GetComponent<Renderer>();
            if (r != null)
            {
                var mats = r.materials;   // copia propia: cada cascanueces brilla por separado
                foreach (var m in mats) if (m.name.StartsWith("Cas_Ojos")) matOjos = m;
                propEmision = Shader.PropertyToID(matOjos != null && matOjos.HasProperty("emissiveFactor") ? "emissiveFactor" : "_EmissionColor");
                // el material de los ojos no traía emisión en el .glb: sin esta palabra clave el shader de glTFast
                // ignora emissiveFactor y los ojos nunca brillaban
                if (matOjos != null) { matOjos.EnableKeyword("_EMISSIVE"); matOjos.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
            }
        }
    }

    Transform Buscar(string n)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
        return null;
    }

    static Quaternion X(float g) { return Quaternion.Euler(g, 0f, 0f); }

    void Update()
    {
        if (ia == null) return;
        var e = ia.EstadoActual;
        float vel = velocidadFalsa >= 0f ? velocidadFalsa : (agente != null ? agente.velocity.magnitude : 0f);
        float t = Time.time;

        // al despertar (cuando le llega el rayo): sacudida de 1 segundo
        bool despierto = ia.Despierto && !ia.EsperandoChispa;
        if (despierto && !estabaDespierto) despertarT = t;
        estabaDespierto = despierto;
        // brinco del chispazo: parábola de 0.5 s sobre el Modelo (el NavMeshAgent mueve la raíz, no el Modelo)
        if (brincoT >= 0f)
        {
            float b = (t - brincoT) / 0.5f;
            transform.localPosition = modeloPos0 + Vector3.up * (b < 1f ? 4f * b * (1f - b) * 0.35f : 0f);
            if (b >= 1f) brincoT = -1f;
        }
        float sacudida = (despertarT > 0 && t - despertarT < 1f) ? Mathf.Sin((t - despertarT) * 60f) * 8f * (1f - (t - despertarT)) : 0f;

        bool quieto = (e == Cascanueces.Estado.Dormido || e == Cascanueces.Estado.Congelado || Juego.EnemigosEnPausa || ia.EsperandoChispa) && velocidadFalsa < 0f;
        if (quieto)
        {
            Suavizar(piernaL, Quaternion.identity); Suavizar(piernaR, Quaternion.identity);
            Suavizar(brazoL, Quaternion.identity); Suavizar(brazoR, Quaternion.identity);
            Suavizar(cabeza, Quaternion.identity); Suavizar(mandibula, Quaternion.identity);
            if (cuerpo) cuerpo.localRotation = Quaternion.Euler(0f, 0f, sacudida);
            Ojos(e == Cascanueces.Estado.Congelado || e == Cascanueces.Estado.Dormido || ia.EsperandoChispa ? 0f : Mathf.Max(0.6f, ia.Alerta));   // despierto: ojos encendidos
            return;
        }

        // ---- caminar (paso de soldadito)
        fase += Time.deltaTime * (2f + vel * 2.2f);
        float k = Mathf.Clamp01(vel / 1.5f);
        float s = Mathf.Sin(fase);
        if (piernaL) piernaL.localRotation = X(s * amplitudPaso * k);
        if (piernaR) piernaR.localRotation = X(-s * amplitudPaso * k);
        if (brazoL) brazoL.localRotation = X(-s * amplitudPaso * 1.2f * k);
        if (brazoR) brazoR.localRotation = X(e == Cascanueces.Estado.Persecucion ? -80f + s * 10f : s * amplitudPaso * 1.2f * k);  // sable al frente
        float inclinacion = e == Cascanueces.Estado.Persecucion ? 12f : 0f;
        if (cuerpo)
        {
            cuerpo.localPosition = cuerpoPos0 + Vector3.up * Mathf.Abs(Mathf.Cos(fase)) * 0.05f * k;
            cuerpo.localRotation = Quaternion.Euler(inclinacion, 0f, sacudida);
        }

        // ---- cabeza y mandíbula según el estado
        Quaternion rotCabeza = Quaternion.identity;
        float abrir = 0f;
        switch (e)
        {
            case Cascanueces.Estado.Sospecha: rotCabeza = Quaternion.Euler(0f, Mathf.Sin(t * 5f) * 35f, 0f); abrir = 4f; break;
            case Cascanueces.Estado.Persecucion:
                abrir = (Mathf.Sin(t * 18f) * 0.5f + 0.5f) * mordidaMax;                 // clac clac
                rotCabeza = Quaternion.Euler(-abrir * 0.45f, 0f, 0f);                     // la cabeza se echa un poco atrás al abrir: la barba no choca con el pecho
                break;
            case Cascanueces.Estado.Aturdido: rotCabeza = Quaternion.Euler(Mathf.Sin(t * 7f) * 12f, t * 400f % 360f, Mathf.Cos(t * 7f) * 12f); abrir = mordidaMax * 0.8f; break;
        }
        if (cabeza) cabeza.localRotation = e == Cascanueces.Estado.Persecucion ? rotCabeza   // va al ritmo de la mordida
                                         : Quaternion.Slerp(cabeza.localRotation, rotCabeza, 12f * Time.deltaTime);
        if (mandibula) mandibula.localRotation = X(abrir);
        Ojos(e == Cascanueces.Estado.Aturdido ? 0.1f : 0.25f + ia.Alerta * 0.75f);
    }

    float brincoT = -1f; Vector3 modeloPos0;
    /// <summary>v1.7 (intro): si es >= 0, camina/corre con esta velocidad aunque esté dormido o en pausa
    /// (el director lo mueve a mano, sin NavMeshAgent).</summary>
    [HideInInspector] public float velocidadFalsa = -1f;
    /// <summary>Brinquito de medio segundo (el rayo de Siete le acaba de caer).</summary>
    public void Brinco() { brincoT = Time.time; }

    void Suavizar(Transform tr, Quaternion q) { if (tr) tr.localRotation = Quaternion.Slerp(tr.localRotation, q, 8f * Time.deltaTime); }

    /// <summary>Historia 1.5: al final la descarga buena de Siete les quita la cuerda y los ojos se vuelven AZULES
    /// (juguetes buenos). Mientras sea true los ojos son azules sin importar el estado. 'Parpadeo' = 0..1 (1 abierto).</summary>
    public bool ojosBuenos;
    public float parpadeo = 1f;
    public Color colorOjosBuenos = new Color(0.25f, 0.6f, 1f);
    static readonly int idBase = Shader.PropertyToID("baseColorFactor");

    /// <summary>v1.7 (intro): si es >= 0, los ojos brillan con esta fuerza sin importar el estado
    /// (los cascanueces chiquitos dentro de la caja "despiertan" con el ZAAP aunque sigan dormidos).</summary>
    [HideInInspector] public float ojosForzados = -1f;

    void Ojos(float k)
    {
        if (matOjos == null) return;
        if (ojosForzados >= 0f) k = ojosForzados;
        if (ojosBuenos)
        {
            matOjos.SetColor(propEmision, colorOjosBuenos * brilloOjos * 0.9f * parpadeo);
            if (matOjos.HasProperty(idBase)) matOjos.SetColor(idBase, Color.Lerp(Color.black, colorOjosBuenos, parpadeo));
            return;
        }
        matOjos.SetColor(propEmision, colorOjos * brilloOjos * k);
    }
}
