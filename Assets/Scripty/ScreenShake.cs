using UnityEngine;

// Třes kamery. Patří na kameru hráče (když na ní není, HeldGun ho tam přidá sám).
//
// Dva druhy:
//  • Shake(trauma)  – náhodný třes (Perlin), který plynule odezní. Síla roste s trauma², takže
//                     malé otřesy jsou jemné a velké (výstřel) pořádně kopnou.
//  • Kick(euler)    – okamžité „škubnutí" pohledu (zpětný ráz), které se pružinou vrátí zpět.
//  • Sway(euler)    – trvalé natočení jen pro tento snímek (pomalé „omámené" kymácení). Volat každý snímek.
//
// Offset se přičítá jen na konec snímku (LateUpdate) a na začátku dalšího snímku (Update) se zase
// odečte – ostatní skripty (headbob, skrýš, raycasty) tak vidí kameru vždy bez třesu.
[DefaultExecutionOrder(-1000)]
public class ScreenShake : MonoBehaviour
{
    public static ScreenShake Instance { get; private set; }

    [Header("Třes (trauma)")]
    [Tooltip("Maximální výchylka při plném trauma (pitch, yaw, roll) ve stupních.")]
    [SerializeField] private Vector3 maxAngle = new Vector3(3f, 3f, 5f);
    [Tooltip("Maximální posun kamery při plném trauma (m). 0 = jen rotace.")]
    [SerializeField] private float maxOffset = 0.04f;
    [Tooltip("Jak rychle se třese (vyšší = zběsilejší).")]
    [SerializeField] private float frequency = 25f;
    [Tooltip("Kolik trauma ubude za sekundu (vyšší = rychleji odezní).")]
    [SerializeField] private float traumaDecay = 1.5f;
    [Tooltip("Exponent síly – 2 = malé otřesy jemné, velké tvrdé.")]
    [SerializeField] private float traumaExponent = 2f;

    [Header("Kick (škubnutí pohledu)")]
    [Tooltip("Tuhost pružiny – vyšší = rychlejší návrat.")]
    [SerializeField] private float kickStiffness = 180f;
    [Tooltip("Tlumení pružiny – nižší = víc překmitne.")]
    [SerializeField] private float kickDamping = 20f;

    [Header("Globální")]
    [Tooltip("Celková síla všech efektů (např. pro nastavení ve hře).")]
    [SerializeField, Range(0f, 2f)] private float globalMultiplier = 1f;

    private float trauma;
    private float seed;
    private Vector3 kickAngle;
    private Vector3 kickVelocity;
    private Vector3 swayAngle; // součet Sway() za tento snímek

    // Co jsme na kameru přičetli tento snímek (aby šlo přesně odečíst).
    private Vector3 appliedPos;
    private Quaternion appliedRot = Quaternion.identity;

    // Najde/přidá ScreenShake na danou kameru.
    public static ScreenShake Get(Camera cam)
    {
        if (Instance != null) return Instance;
        if (cam == null) return null;
        ScreenShake s = cam.GetComponent<ScreenShake>();
        return s != null ? s : cam.gameObject.AddComponent<ScreenShake>();
    }

    // Přidá trauma (0–1). Více zásahů se sčítá, strop je 1.
    public static void Shake(float amount)
    {
        if (Instance != null) Instance.trauma = Mathf.Clamp01(Instance.trauma + amount);
    }

    // Udrží trauma aspoň na dané hodnotě (trvalý třes, např. z pilulky). Volat každý snímek.
    public static void Hold(float amount)
    {
        if (Instance != null) Instance.trauma = Mathf.Max(Instance.trauma, Mathf.Clamp01(amount));
    }

    // Okamžité škubnutí pohledu (pitch, yaw, roll ve stupních; záporný pitch = nahoru).
    public static void Kick(Vector3 euler)
    {
        if (Instance != null) Instance.kickAngle += euler;
    }

    // Natočení pohledu jen pro tento snímek (pitch, yaw, roll ve stupních). Více zdrojů se sčítá.
    public static void Sway(Vector3 euler)
    {
        if (Instance != null) Instance.swayAngle += euler;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        seed = Random.value * 100f;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnDisable()
    {
        Restore();
        trauma = 0f;
        kickAngle = kickVelocity = Vector3.zero;
    }

    // Úplně první Update snímku – vrátíme kameru do „čisté" polohy.
    private void Update()
    {
        Restore();
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        // V klidu (žádné trauma, kick doznělý) kameru vůbec nepřepisujeme.
        if (trauma <= 0f && kickAngle.sqrMagnitude < 1e-6f && kickVelocity.sqrMagnitude < 1e-4f &&
            swayAngle.sqrMagnitude < 1e-8f)
        {
            kickAngle = kickVelocity = Vector3.zero;
            return;
        }

        // Pružina kicku (semi-implicitní Euler – stabilní i při kolísání FPS).
        kickVelocity += (-kickStiffness * kickAngle - kickDamping * kickVelocity) * dt;
        kickAngle += kickVelocity * dt;

        float shake = Mathf.Pow(trauma, traumaExponent) * globalMultiplier;
        float t = Time.time * frequency;

        Vector3 rot = (kickAngle + swayAngle) * globalMultiplier;
        swayAngle = Vector3.zero;
        Vector3 pos = Vector3.zero;
        if (shake > 0f)
        {
            rot += new Vector3(
                maxAngle.x * Noise(seed, t),
                maxAngle.y * Noise(seed + 1f, t),
                maxAngle.z * Noise(seed + 2f, t)) * shake;
            pos = new Vector3(Noise(seed + 3f, t), Noise(seed + 4f, t), Noise(seed + 5f, t)) * (maxOffset * shake);
        }

        trauma = Mathf.Max(0f, trauma - traumaDecay * dt);

        appliedRot = Quaternion.Euler(rot);
        appliedPos = pos;
        transform.localRotation *= appliedRot;
        transform.localPosition += appliedPos;
    }

    private void Restore()
    {
        transform.localPosition -= appliedPos;
        transform.localRotation *= Quaternion.Inverse(appliedRot);
        appliedPos = Vector3.zero;
        appliedRot = Quaternion.identity;
    }

    // Perlin šum v rozsahu -1..1.
    private static float Noise(float s, float t) => Mathf.PerlinNoise(s, t) * 2f - 1f;
}
