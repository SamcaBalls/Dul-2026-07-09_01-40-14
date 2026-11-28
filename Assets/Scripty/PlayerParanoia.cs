using UnityEngine;

// Paranoia hráče (0–1). Patří na hráče. Pořád pomalu klesá a zvedají ji události
// (výstřel ze zbraně…) přes PlayerParanoia.Add(). Podle ní hraje smyčka zvuku
// (šepot, tinnitus, tlukot srdce…) – čím paranoidnější hráč, tím hlasitější.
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

    public float Value => paranoia;

    private float currentVolume;

    // Zvedne paranoiu (strop 1). Když hráč komponentu nemá, nic se nestane.
    public static void Add(float amount)
    {
        if (Instance != null) Instance.paranoia = Mathf.Clamp01(Instance.paranoia + amount);
    }

    private void Awake()
    {
        if (Instance == null) Instance = this;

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
    }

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
