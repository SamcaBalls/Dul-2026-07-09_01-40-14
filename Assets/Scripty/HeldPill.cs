using UnityEngine;

// Sedí na rootu držené pilulky (stejný objekt jako HeldItemAnimator).
// Pravé tlačítko = sníst: na konci Secondary animace (animation event SecondaryHit
// přes HeldItemAnimationEvents u Animatoru) pilulka zmizí z ruky i inventáře
// a hráči se spustí PillEffect (projeví se až za pár minut).
[RequireComponent(typeof(HeldItemAnimator))]
public class HeldPill : MonoBehaviour
{
    [Tooltip("Zvuk polknutí. Prázdné = bez zvuku.")]
    [SerializeField] private AudioClip swallowSound;
    [SerializeField, Range(0f, 1f)] private float swallowVolume = 1f;
    [Tooltip("Pojistka bez HeldItemAnimationEvents: za jak dlouho po kliknutí se pilulka sní (≈ délka Secondary klipu).")]
    [SerializeField] private float fallbackDelay = 0.75f;

    private HeldItemAnimator heldAnimator;
    private HeldItemAnimationEvents animEvents;
    private bool eaten;

    private void Awake()
    {
        heldAnimator = GetComponent<HeldItemAnimator>();
        animEvents = GetComponentInChildren<HeldItemAnimationEvents>();

        if (animEvents != null) animEvents.onSecondaryHit.AddListener(Eat);
        else Debug.LogWarning($"[HeldPill] '{name}' nemá HeldItemAnimationEvents u Animatoru – sní se po {fallbackDelay} s od kliknutí.");

        if (heldAnimator != null) heldAnimator.onSecondaryUse.AddListener(OnSecondary);
    }

    private void OnDestroy()
    {
        if (heldAnimator != null) heldAnimator.onSecondaryUse.RemoveListener(OnSecondary);
        if (animEvents != null) animEvents.onSecondaryHit.RemoveListener(Eat);
    }

    private void OnSecondary()
    {
        if (animEvents == null) Invoke(nameof(Eat), fallbackDelay);
    }

    // Konec animace: pilulka je v puse.
    private void Eat()
    {
        if (eaten || PlayerEquipment.Instance == null) return;
        if (!PlayerEquipment.Instance.ConsumeActiveHeldItem()) return;

        eaten = true;
        if (swallowSound != null)
            AudioSource.PlayClipAtPoint(swallowSound, transform.position, swallowVolume);
        PillEffect.Ingest();
    }
}
