using UnityEngine;

// Paranoia hráče (0–1). Patří na hráče. Pořád pomalu klesá a zvedají ji události
// (výstřel ze zbraně…) přes PlayerParanoia.Add(). Podle ní hraje smyčka zvuku
// (šepot, tinnitus, tlukot srdce…) – čím paranoidnější hráč, tím hlasitější.
// Obraz: s paranoiou houstne viněta a hráč je „omámený" – obraz se pomalu kymácí,
// vlní (lens distortion), rozostřuje barvy (chromatická aberace), bledne a zrní.
public class PlayerParanoia : MonoBehaviour
{
    public static PlayerParanoia Instance { get; private set; }

    [Header("Paranoia")]
    [Tooltip("Aktuální paranoia (0 = klid, 1 = maximum). V Play módu jde měnit pro testování.")]
    [SerializeField, Range(0f, 1f)] private float paranoia = 0f;
    [Tooltip("Kolik paranoie ubude za sekundu.")]
    [SerializeField] private float decayPerSecond = 0.03f;

    [Header("Zvuk paranoie")]
    [Tooltip("Smyčka, která hraje pořád a mění se jen její hlasitost. Prázdné = bez zvuku.")]
    [SerializeField] private AudioClip paranoiaLoop;
    [Tooltip("Hlasitost při paranoie 0 a při paranoie 1.")]
    [SerializeField] private Vector2 volumeRange = new Vector2(0f, 1f);
    [Tooltip("Průběh hlasitosti podle paranoie (X = paranoia 0–1, Y = 0–1 mezi min a max hlasitostí).")]
    [SerializeField] private AnimationCurve volumeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Pitch při paranoie 0 a při paranoie 1 (stejné hodnoty = beze změny).")]
    [SerializeField] private Vector2 pitchRange = new Vector2(1f, 1f);
    [Tooltip("Jak rychle hlasitost dožene paranoiu (vyšší = svižněji). Ať zvuk po výstřelu nenaskočí skokem.")]
    [SerializeField] private float volumeSmoothing = 4f;
    [Tooltip("AudioSource pro smyčku. Prázdné = vytvoří se (2D – zvuk je „v hlavě\").")]
    [SerializeField] private AudioSource audioSource;

    [Header("Obraz (při paranoie 1)")]
    [Tooltip("Průběh síly obrazových efektů podle paranoie (X = paranoia 0–1, Y = síla 0–1).")]
    [SerializeField] private AnimationCurve visualCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
    [Tooltip("Jak rychle obraz dožene paranoiu (vyšší = svižněji).")]
    [SerializeField] private float visualSmoothing = 3f;
    [Tooltip("Viněta.")]
    [SerializeField, Range(0f, 1f)] private float vignette = 0.5f;
    [Tooltip("Pulz viněty s pomalým „dýcháním\" (přičítá se k vinětě).")]
    [SerializeField, Range(0f, 1f)] private float vignettePulse = 0.08f;
    [Tooltip("Chromatická aberace.")]
    [SerializeField, Range(0f, 1f)] private float chromatic = 0.45f;
    [Tooltip("Vlnění obrazu (lens distortion) – amplituda.")]
    [SerializeField, Range(0f, 1f)] private float lensWobble = 0.2f;
    [Tooltip("Vybledlé barvy (záporné = míň barev).")]
    [SerializeField] private float saturation = -30f;
    [Tooltip("Zrnění obrazu.")]
    [SerializeField, Range(0f, 1f)] private float grain = 0.35f;

    [Header("Omámení (kymácení pohledu při paranoie 1)")]
    [Tooltip("Pomalé kymácení pohledu (pitch, yaw, roll ve stupních).")]
    [SerializeField] private Vector3 swayAngle = new Vector3(0.8f, 1.2f, 2.5f);
    [Tooltip("Rychlost kymácení (vyšší = neklidnější).")]
    [SerializeField] private float swaySpeed = 0.35f;
    [Tooltip("„Dýchání\" FOV – o kolik stupňů se obraz pomalu přibližuje/oddaluje.")]
    [SerializeField] private float fovBreath = 2.5f;
    [Tooltip("Rychlost dýchání (cyklů za sekundu).")]
    [SerializeField] private float breathSpeed = 0.25f;

    public float Value => paranoia;
    // Vyhlazená síla obrazových efektů (0–1).
    public float Visual => visual;

    private float currentVolume;
    private float visual;
    private float seed;
    private CameraZoom zoom;

    // Zvedne paranoiu (strop 1). Když hráč komponentu nemá, nic se nestane.
    public static void Add(float amount)
    {
        if (Instance != null) Instance.paranoia = Mathf.Clamp01(Instance.paranoia + amount);
    }

    private void Awake()
    {
        if (Instance == null) Instance = this;
        seed = Random.value * 100f;

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 0f;
        }
        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.volume = 0f;
        if (paranoiaLoop != null) audioSource.clip = paranoiaLoop;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        paranoia = Mathf.Clamp01(paranoia - decayPerSecond * Time.deltaTime);
        UpdateSound();
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        float target = Mathf.Clamp01(visualCurve.Evaluate(paranoia));
        visual = Mathf.Lerp(visual, target, 1f - Mathf.Exp(-visualSmoothing * Time.deltaTime));
        if (visual < 0.001f) return;

        float v = visual;
        float t = Time.time;
        float breath = Mathf.Sin(t * breathSpeed * Mathf.PI * 2f);

        PlayerVisionFx.Request(
            vignette: v * vignette + v * vignettePulse * (0.5f + 0.5f * breath),
            chromatic: v * chromatic,
            lens: -v * lensWobble * (0.5f + 0.5f * Mathf.Sin(t * 0.7f + seed)),
            saturation: v * saturation,
            grain: v * grain);

        // Omámené kymácení – pomalý Perlin, ne třes.
        float st = t * swaySpeed;
        if (ScreenShake.Instance == null) ScreenShake.Get(Camera.main);
        ScreenShake.Sway(new Vector3(
            swayAngle.x * Noise(seed, st),
            swayAngle.y * Noise(seed + 1f, st),
            swayAngle.z * Noise(seed + 2f, st)) * v);

        if (zoom == null && Camera.main != null) zoom = CameraZoom.Get(Camera.main);
        if (zoom != null) zoom.AddOffset(breath * fovBreath * v);
    }

    private static float Noise(float s, float t) => Mathf.PerlinNoise(s, t) * 2f - 1f;

    private void UpdateSound()
    {
        if (audioSource == null || audioSource.clip == null) return;

        float k = Mathf.Clamp01(volumeCurve.Evaluate(paranoia));
        float target = Mathf.Lerp(volumeRange.x, volumeRange.y, k);
        currentVolume = Mathf.Lerp(currentVolume, target, 1f - Mathf.Exp(-volumeSmoothing * Time.deltaTime));

        audioSource.volume = currentVolume;
        audioSource.pitch = Mathf.Lerp(pitchRange.x, pitchRange.y, paranoia);

        // Smyčka hraje jen když je slyšet – v tichu neběží zbytečně.
        if (currentVolume > 0.001f)
        {
            if (!audioSource.isPlaying) audioSource.Play();
        }
        else if (audioSource.isPlaying) audioSource.Stop();
    }
}
