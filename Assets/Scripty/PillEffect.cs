using System.Collections.Generic;
using UnityEngine;

// Účinek snědené pilulky (povzbuzovák). Patří na hráče (vedle PlayerParanoia).
// Pilulku sní HeldPill (konec Secondary animace) → PillEffect.Ingest().
//
// Průběh jedné dávky (jako v realitě – nic hned):
//   1) latence     – náhodně onsetMinutes (2–8 min) se neděje nic
//   2) nástup      – účinek naroste (come-up)
//   3) vrchol      – rychlejší chůze/sprint, svižnější pohled, rozšířené zornice (světlejší obraz),
//                    tlukot srdce ve vinětě, chromatická aberace, jemný třes rukou, paranoia občas poskočí,
//                    občas „něco zahlédneš koutkem oka“ (škubnutí pohledu + skok paranoie),
//                    obraz se s tepem kymácí a „bouchá“ (FOV), zrní
//   4) odeznění    – do endMinutes (11–16 min od snědení) účinek opadne
//   5) dojezd      – crashMinutes únava: pomalejší pohyb, vybledlé barvy, tmavší okraje
// Víc pilulek se sčítá (do maxStack) – nad 1 = předávkování: víc třesu, aberace a paranoie.
public class PillEffect : MonoBehaviour
{
    public static PillEffect Instance { get; private set; }

    [Header("Časování dávky (minuty od snědení)")]
    [Tooltip("Za jak dlouho se účinek začne projevovat (náhodně mezi X a Y).")]
    [SerializeField] private Vector2 onsetMinutes = new Vector2(2f, 8f);
    [Tooltip("Kdy účinek úplně odezní (náhodně mezi X a Y).")]
    [SerializeField] private Vector2 endMinutes = new Vector2(11f, 16f);
    [Tooltip("Průběh síly mezi nástupem (X=0) a koncem (X=1). Y = síla 0–1.")]
    [SerializeField] private AnimationCurve intensityCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.15f, 1f), new Keyframe(0.7f, 0.9f), new Keyframe(1f, 0f));
    [Tooltip("Jak dlouho po odeznění trvá dojezd (únava).")]
    [SerializeField] private float crashMinutes = 3f;
    [Tooltip("Strop součtu dávek (1 = jedna pilulka naplno, víc = předávkování).")]
    [SerializeField] private float maxStack = 2f;
    [Tooltip("Zrychlení času účinku pro testování (např. 20 = 16 minut uběhne za 48 s).")]
    [SerializeField] private float debugTimeScale = 1f;

    [Header("Povzbuzení (při plném účinku)")]
    [Tooltip("Násobek rychlosti pohybu (chůze, sprint, plížení).")]
    [SerializeField] private float speedBoost = 1.3f;
    [Tooltip("Násobek citlivosti pohledu – hráč je „nabuzený“.")]
    [SerializeField] private float lookBoost = 1.15f;

    [Header("Dojezd (při plném dojezdu)")]
    [Tooltip("Násobek rychlosti během dojezdu.")]
    [SerializeField] private float crashSpeed = 0.8f;
    [Tooltip("Násobek citlivosti pohledu během dojezdu.")]
    [SerializeField] private float crashLook = 0.9f;

    [Header("Paranoia (vlny: nahoru → samo opadne → klid → další vlna)")]
    [Tooltip("Rozestup vln při plném účinku (s, náhodně mezi X a Y). Reálný čas – debugTimeScale ho nezrychluje.")]
    [SerializeField] private Vector2 paranoiaWaveGap = new Vector2(15f, 40f);
    [Tooltip("O kolik paranoia jednou vlnou vyskočí (náhodně mezi X a Y).")]
    [SerializeField] private Vector2 paranoiaWaveSize = new Vector2(0.12f, 0.3f);
    [Tooltip("Za kolik sekund vlna vystoupá nahoru (pak paranoia sama klesá ~0.03/s).")]
    [SerializeField] private float paranoiaWaveRise = 2f;
    [Tooltip("Strop, přes který pilulka paranoiu nezvedne (0–1) – ať nejde na vrchol.")]
    [SerializeField, Range(0f, 1f)] private float paranoiaWaveCap = 0.5f;
    [Tooltip("Škubnutí pohledu na začátku vlny – „něco koutkem oka“ (stupně).")]
    [SerializeField] private float glimpseKick = 1.5f;

    [Header("Třes rukou / kamery")]
    [Tooltip("Trvalý třes (trauma ScreenShake) při plném účinku. Síla jde s druhou mocninou.")]
    [SerializeField] private float tremor = 0.2f;
    [Tooltip("Třes navíc při předávkování (stack 2).")]
    [SerializeField] private float overdoseTremor = 0.25f;

    [Header("Srdce")]
    [Tooltip("Tep v klidu a při plném účinku (údery za minutu).")]
    [SerializeField] private Vector2 heartRate = new Vector2(70f, 140f);
    [Tooltip("Smyčka tlukotu srdce (jeden úder na smyčku při klidovém tepu). Prázdné = bez zvuku.")]
    [SerializeField] private AudioClip heartbeatLoop;
    [SerializeField, Range(0f, 1f)] private float heartbeatVolume = 0.6f;

    [Header("Obraz (post-processing)")]
    [Tooltip("Viněta při plném účinku + kolik pulzuje s tepem.")]
    [SerializeField] private float vignette = 0.3f;
    [SerializeField] private float vignettePulse = 0.12f;
    [Tooltip("Chromatická aberace při plném účinku a při předávkování.")]
    [SerializeField] private Vector2 chromatic = new Vector2(0.35f, 0.9f);
    [Tooltip("„Dýchání“ obrazu (lens distortion) při plném účinku.")]
    [SerializeField] private float lensBreath = 0.12f;
    [Tooltip("Rozšířené zornice – zesvětlení obrazu (EV) při plném účinku. Pomáhá vidět ve tmě.")]
    [SerializeField] private float exposure = 0.35f;
    [Tooltip("Sytost barev při plném účinku / při dojezdu.")]
    [SerializeField] private Vector2 saturation = new Vector2(20f, -35f);
    [Tooltip("Viněta při plném dojezdu.")]
    [SerializeField] private float crashVignette = 0.35f;
    [Tooltip("Zesílení všech obrazových efektů výše (1 = jak jsou nastavené).")]
    [SerializeField] private float visualBoost = 1.5f;
    [Tooltip("Zrnění obrazu při plném účinku (při dojezdu polovina).")]
    [SerializeField, Range(0f, 1f)] private float grain = 0.3f;

    [Header("Omámení (při plném účinku)")]
    [Tooltip("Kymácení pohledu (pitch, yaw, roll ve stupních). Při předávkování dvojnásob.")]
    [SerializeField] private Vector3 swayAngle = new Vector3(1f, 1.5f, 3f);
    [Tooltip("Rychlost kymácení.")]
    [SerializeField] private float swaySpeed = 0.5f;
    [Tooltip("„Bouchnutí“ obrazu s každým úderem srdce (FOV ve stupních, záporné = přiblížení).")]
    [SerializeField] private float heartFovPulse = -2f;

    private class Dose
    {
        public float time;   // sekundy od snědení
        public float onset;  // sekundy
        public float end;    // sekundy
    }

    private readonly List<Dose> doses = new List<Dose>();
    private PlayerRigidbodyMovement movement;
    private AudioSource heartSource;
    private CameraZoom zoom;
    private float seed;
    private float heartPhase;
    private float nextWave;
    private float waveLeft; // kolik paranoie z aktuální vlny ještě přibude
    private float waveRate; // za sekundu

    // Aktuální síla účinku (0 = nic, 1 = plný, víc = předávkování) a dojezdu (0–1).
    public float High { get; private set; }
    public float Crash { get; private set; }

    // Sní pilulku. Když hráč komponentu nemá, nic se nestane.
    public static void Ingest()
    {
        if (Instance != null) Instance.AddDose();
    }

    private void AddDose()
    {
        float onset = Random.Range(onsetMinutes.x, onsetMinutes.y) * 60f;
        float end = Mathf.Max(onset + 1f, Random.Range(endMinutes.x, endMinutes.y) * 60f);
        doses.Add(new Dose { time = 0f, onset = onset, end = end });
    }

    private void Awake()
    {
        if (Instance == null) Instance = this;
        movement = GetComponentInParent<PlayerRigidbodyMovement>();
        if (movement == null) movement = GetComponentInChildren<PlayerRigidbodyMovement>();
        nextWave = RollWave();
        seed = Random.value * 100f;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        float dt = Time.deltaTime * Mathf.Max(0f, debugTimeScale);
        UpdateDoses(dt);

        float h = High;
        float h1 = Mathf.Clamp01(h);                                       // běžný účinek
        float od = Mathf.Clamp01((h - 1f) / Mathf.Max(0.01f, maxStack - 1f)); // předávkování
        float c = Crash * (1f - h1);                                       // dojezd přebije nová dávka

        UpdateMovement(h1, c);
        UpdateParanoia(h1, Time.deltaTime);
        UpdateTremor(h1, od);

        float bpm = Mathf.Lerp(heartRate.x, heartRate.y, Mathf.Clamp01(h));
        heartPhase = Mathf.Repeat(heartPhase + bpm / 60f * Time.deltaTime, 1f);
        UpdateHeartbeat(h1, bpm);
        UpdateVisuals(h1, od, c);
    }

    private void UpdateDoses(float dt)
    {
        float high = 0f, crash = 0f;
        float crashLen = Mathf.Max(1f, crashMinutes * 60f);

        for (int i = doses.Count - 1; i >= 0; i--)
        {
            Dose d = doses[i];
            d.time += dt;

            if (d.time < d.onset) continue; // latence – ještě nic
            if (d.time < d.end)
            {
                float u = (d.time - d.onset) / (d.end - d.onset);
                high += Mathf.Max(0f, intensityCurve.Evaluate(u));
            }
            else if (d.time < d.end + crashLen)
            {
                crash = Mathf.Max(crash, 1f - (d.time - d.end) / crashLen);
            }
            else doses.RemoveAt(i);
        }

        High = Mathf.Min(high, maxStack);
        Crash = crash;
    }

    private void UpdateMovement(float h, float c)
    {
        if (movement == null) return;
        float speed = Mathf.Lerp(1f, speedBoost, h) * Mathf.Lerp(1f, crashSpeed, c);
        float look = Mathf.Lerp(1f, lookBoost, h) * Mathf.Lerp(1f, crashLook, c);
        movement.effectSpeedMultiplier = speed;
        movement.effectLookSpeedMultiplier = look;
    }

    // Mezi vlnami pilulka paranoiu vůbec nepřidává – PlayerParanoia sama klesá, takže to jde nahoru a dolů.
    private void UpdateParanoia(float h, float dt)
    {
        // Rozjetá vlna doběhne, i kdyby účinek zrovna opadal.
        if (waveLeft > 0f)
        {
            float add = Mathf.Min(waveLeft, waveRate * dt);
            waveLeft -= add;
            AddParanoia(add);
        }

        if (h <= 0f) return;
        nextWave -= dt * h; // slabší účinek = řidší vlny
        if (nextWave > 0f) return;

        nextWave = RollWave();
        waveLeft = Random.Range(paranoiaWaveSize.x, paranoiaWaveSize.y) * h;
        waveRate = waveLeft / Mathf.Max(0.1f, paranoiaWaveRise);
        float side = Random.value < 0.5f ? -1f : 1f;
        ScreenShake.Kick(new Vector3(-0.3f, side, 0.5f * side) * glimpseKick);
    }

    // Přidá paranoiu, ale jen do stropu paranoiaWaveCap (co je nad ním z jiných zdrojů, nechá být).
    private void AddParanoia(float amount)
    {
        if (PlayerParanoia.Instance == null) return;
        float room = paranoiaWaveCap - PlayerParanoia.Instance.Value;
        if (room > 0f) PlayerParanoia.Add(Mathf.Min(amount, room));
    }

    private float RollWave() => Random.Range(paranoiaWaveGap.x, paranoiaWaveGap.y);

    private void UpdateTremor(float h, float od)
    {
        float t = tremor * h + overdoseTremor * od;
        if (t <= 0f) return;
        if (ScreenShake.Instance == null) ScreenShake.Get(Camera.main);
        ScreenShake.Hold(t);
    }

    private void UpdateHeartbeat(float h, float bpm)
    {
        if (heartbeatLoop == null) return;
        if (heartSource == null)
        {
            heartSource = gameObject.AddComponent<AudioSource>();
            heartSource.clip = heartbeatLoop;
            heartSource.loop = true;
            heartSource.playOnAwake = false;
            heartSource.spatialBlend = 0f; // v hlavě
        }

        heartSource.volume = heartbeatVolume * h;
        heartSource.pitch = bpm / Mathf.Max(1f, heartRate.x);
        if (h > 0.01f) { if (!heartSource.isPlaying) heartSource.Play(); }
        else if (heartSource.isPlaying) heartSource.Stop();
    }

    private void UpdateVisuals(float h, float od, float c)
    {
        if (h <= 0.001f && c <= 0.001f) return;

        // Tep: krátký úder na začátku cyklu, pak klid.
        float beat = Mathf.Exp(-heartPhase * 9f);
        float b = visualBoost;

        PlayerVisionFx.Request(
            vignette: b * (h * (vignette + vignettePulse * beat) + c * crashVignette),
            chromatic: b * h * Mathf.Lerp(chromatic.x, chromatic.y, od),
            lens: b * h * -lensBreath * (0.5f + 0.5f * Mathf.Sin(Time.time * 0.8f)),
            exposure: b * h * exposure,
            saturation: b * (h * saturation.x + c * saturation.y),
            grain: grain * (h + 0.5f * c));

        if (h <= 0.001f) return;

        // Omámené kymácení (při předávkování silnější) a „bouchnutí“ obrazu s tepem.
        float st = Time.time * swaySpeed;
        if (ScreenShake.Instance == null) ScreenShake.Get(Camera.main);
        ScreenShake.Sway(new Vector3(
            swayAngle.x * Noise(seed, st),
            swayAngle.y * Noise(seed + 1f, st),
            swayAngle.z * Noise(seed + 2f, st)) * (h * (1f + od)));

        if (zoom == null && Camera.main != null) zoom = CameraZoom.Get(Camera.main);
        if (zoom != null) zoom.AddOffset(heartFovPulse * beat * h);
    }

    private static float Noise(float s, float t) => Mathf.PerlinNoise(s, t) * 2f - 1f;
}
