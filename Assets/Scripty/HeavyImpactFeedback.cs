using UnityEngine;

// Sedí na těžkém objektu, který spadne na zem (reinforced dveře vyražené výbuchem –
// Destroyable s Destroy Mode = BlowOff). Při dopadu otřese kamerou hráče podle síly
// nárazu a vzdálenosti a přehraje zvuk. Reaguje jen když má objekt vlastní pohyblivé
// Rigidbody – dokud dveře visí v pantech, náraz glowsticku apod. nic neudělá.
public class HeavyImpactFeedback : MonoBehaviour
{
    [Header("Náraz")]
    [Tooltip("Rychlost dopadu (m/s), pod kterou se nic nestane (dosedání, klouzání).")]
    [SerializeField] private float minImpactSpeed = 1.5f;
    [Tooltip("Rychlost dopadu (m/s), při které je otřes i zvuk na maximu.")]
    [SerializeField] private float maxImpactSpeed = 8f;
    [Tooltip("Na co se dopad počítá (např. jen Ground). Everything = jakýkoli náraz.")]
    [SerializeField] private LayerMask impactMask = ~0;
    [Tooltip("Minimální pauza mezi dvěma dopady (s) – při poskakování se nespamuje.")]
    [SerializeField] private float cooldown = 0.15f;

    [Header("Screenshake")]
    [Tooltip("Trauma při maximálním nárazu, když hráč stojí přímo u dveří (0–1).")]
    [SerializeField, Range(0f, 1f)] private float maxTrauma = 0.6f;
    [Tooltip("Od jaké vzdálenosti už se kamera netřese (m).")]
    [SerializeField] private float shakeDistance = 15f;

    [Header("Zvuk")]
    [Tooltip("Zvuky dopadu – vybere se náhodně jeden. Prázdné = bez zvuku.")]
    [SerializeField] private AudioClip[] impactSounds = new AudioClip[0];
    [Tooltip("Hlasitost při slabém (minImpactSpeed) a silném (maxImpactSpeed) nárazu.")]
    [SerializeField] private Vector2 volumeRange = new Vector2(0.4f, 1f);
    [Tooltip("Rozsah náhodného pitche (min, max).")]
    [SerializeField] private Vector2 pitchRange = new Vector2(0.9f, 1.05f);
    [Tooltip("AudioSource pro zvuk. Prázdné = najde se na objektu, a když žádný není, vytvoří se (3D).")]
    [SerializeField] private AudioSource audioSource;

    private Rigidbody rb;
    private float lastImpactTime = -999f;

    private void OnCollisionEnter(Collision collision)
    {
        // Rigidbody přidá Destroyable až při vyražení → zjišťujeme líně.
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (rb == null || rb.isKinematic) return;

        if ((impactMask.value & (1 << collision.gameObject.layer)) == 0) return;

        float speed = collision.relativeVelocity.magnitude;
        if (speed < minImpactSpeed) return;
        if (Time.time - lastImpactTime < cooldown) return;
        lastImpactTime = Time.time;

        float t = Mathf.InverseLerp(minImpactSpeed, maxImpactSpeed, speed);
        Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;

        Shake(point, t);
        PlaySound(t);
    }

    private void Shake(Vector3 point, float t)
    {
        Camera cam = Camera.main;
        if (cam == null || shakeDistance <= 0f) return;

        ScreenShake.Get(cam);
        float k = 1f - Mathf.Clamp01(Vector3.Distance(cam.transform.position, point) / shakeDistance);
        if (k > 0f) ScreenShake.Shake(maxTrauma * Mathf.Lerp(0.3f, 1f, t) * k * k);
    }

    private void PlaySound(float t)
    {
        if (impactSounds == null || impactSounds.Length == 0) return;
        AudioClip clip = impactSounds[Random.Range(0, impactSounds.Length)];
        if (clip == null) return;

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f; // 3D – zvuk je slyšet z místa dopadu
        }

        audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        audioSource.PlayOneShot(clip, Mathf.Lerp(volumeRange.x, volumeRange.y, t));
    }
}
