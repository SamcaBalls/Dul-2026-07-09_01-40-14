using UnityEngine;

// Otevírací dveře. Otevírají se přes interakci (F, PlayerInteract) nebo vběhnutím sprintem.
// Zamykají se zástrčkou (DoorLatch) – ta je jen z jedné strany dveří.
//
// Setup:
//  • Skript dej na OTOČNÝ objekt křídla, jehož pivot je v PANTU (osa otáčení = jeho lokální Y,
//    křídlo vede od pantu po lokální ±X, plocha dveří je kolmo na lokální Z). Rodič (zárubeň) se nehýbe.
//    Výchozí natočení křídla = zavřeno. Když pivot modelu není v pantu, udělej prázdný objekt v pantu
//    a model pod něj.
//  • Collider(y) křídla můžou být na něm nebo na dětech. Rigidbody (kinematic) si skript přidá sám –
//    přes něj se křídlo otáčí (MoveRotation), takže fyzikálně tlačí hráče a chodí kolize pro sprint.
//  • Zamykání: na dítě křídla (malý collider na straně, kde má zástrčka být) dej DoorLatch.
//    "Latch Side" říká, na které straně dveří zástrčka je (+1 = ve směru lokálního +Z křídla).
[RequireComponent(typeof(Rigidbody))]
public class Door : MonoBehaviour
{
    [Header("Otevírání")]
    [Tooltip("O kolik stupňů se dveře otevřou.")]
    [SerializeField] private float openAngle = 100f;
    [Tooltip("Rychlost otevírání/zavírání přes F (stupně za sekundu).")]
    [SerializeField] private float openSpeed = 140f;
    [Tooltip("Otevírají se dveře vždy směrem OD hráče? Vypnuto = jen na jednu stranu (Fixed Open Direction).")]
    [SerializeField] private bool swingAwayFromPlayer = true;
    [Tooltip("Směr otevření, když Swing Away From Player je vypnuté (+1 / -1).")]
    [SerializeField] private int fixedOpenDirection = 1;

    [Header("Zamykání")]
    [SerializeField] private bool isLocked = false;
    [Tooltip("Na které straně dveří je zástrčka: +1 = strana ve směru lokálního +Z křídla (v zavřené poloze), -1 = opačná.")]
    [SerializeField] private int latchSide = 1;

    [Header("Sprint")]
    [Tooltip("Jde dveře rozrazit vběhnutím sprintem?")]
    [SerializeField] private bool canBashOpen = true;
    [Tooltip("Jak rychle musí hráč běžet SMĚREM do dveří (m/s), aby je rozrazil.")]
    [SerializeField] private float bashMinSpeed = 2.5f;
    [Tooltip("Rychlost rozražení (stupně za sekundu).")]
    [SerializeField] private float bashSpeed = 520f;
    [Tooltip("Síla třesu kamery při rozražení (trauma 0–1).")]
    [SerializeField] private float bashShake = 0.25f;
    [Tooltip("Síla třesu při nárazu do zamčených dveří.")]
    [SerializeField] private float lockedBumpShake = 0.15f;

    [Header("Zvuky (volitelné)")]
    [SerializeField] private AudioClip openClip;
    [SerializeField] private AudioClip closeClip;
    [SerializeField] private AudioClip bashClip;
    [Tooltip("Zachrastění zamčených dveří (F nebo náraz).")]
    [SerializeField] private AudioClip lockedClip;
    [SerializeField] private AudioClip lockClip;
    [SerializeField] private AudioClip unlockClip;

    // Ochrana proti spamu zvuku/třesu, když hráč běží do zamčených dveří.
    private const float LockedFeedbackCooldown = 0.6f;

    private Rigidbody rb;
    private AudioSource audioSource;
    private Quaternion closedLocalRotation;

    private float currentAngle;
    private float targetAngle;
    private float currentSpeed;
    private float lastLockedFeedbackTime = -10f;

    // Na které straně pantu (lokální ±X) leží křídlo – podle středu jeho colliderů.
    private int leafSide = 1;

    public bool IsLocked => isLocked;
    public bool IsOpen => !Mathf.Approximately(targetAngle, 0f);
    // Dveře jsou v klidu úplně zavřené (zamykat jde jen tehdy).
    public bool IsFullyClosed => Mathf.Approximately(targetAngle, 0f) && Mathf.Approximately(currentAngle, 0f);

    // Text do HUD promptu, když hráč míří na dveře.
    public string PromptText => IsOpen ? "[F] Zavřít" : (isLocked ? "Zamčeno" : "[F] Otevřít");

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f;
        }

        closedLocalRotation = transform.localRotation;

        Collider[] colliders = GetComponentsInChildren<Collider>();
        if (colliders.Length > 0)
        {
            Bounds b = colliders[0].bounds;
            foreach (Collider c in colliders) b.Encapsulate(c.bounds);
            leafSide = transform.InverseTransformPoint(b.center).x >= 0f ? 1 : -1;
        }
    }

    private void FixedUpdate()
    {
        if (Mathf.Approximately(currentAngle, targetAngle)) return;

        currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, currentSpeed * Time.fixedDeltaTime);

        Quaternion local = closedLocalRotation * Quaternion.Euler(0f, currentAngle, 0f);
        rb.MoveRotation(transform.parent != null ? transform.parent.rotation * local : local);

        // Dovřeno – bouchnutí.
        if (Mathf.Approximately(currentAngle, 0f) && Mathf.Approximately(targetAngle, 0f))
            Play(closeClip);
    }

    // F na dveře (volá PlayerInteract).
    public void Interact(GameObject player)
    {
        if (IsOpen)
        {
            SetTarget(0f, openSpeed);
            return;
        }

        if (isLocked)
        {
            LockedFeedback(0f);
            return;
        }

        SetTarget(openAngle * OpenDirectionAwayFrom(player.transform.position), openSpeed);
        Play(openClip);
    }

    // F na zástrčku (volá DoorLatch). Jde jen ze strany zástrčky a jen u zavřených dveří.
    public bool CanToggleLatchFrom(Vector3 playerPosition) => IsFullyClosed && SideOf(playerPosition) == latchSide;

    public void ToggleLock(GameObject player)
    {
        if (!CanToggleLatchFrom(player.transform.position)) return;
        SetLocked(!isLocked);
    }

    // Pro ostatní mechaniky (skripty, eventy). Zamknout jde jen zavřené dveře.
    public void SetLocked(bool locked)
    {
        if (locked && !IsFullyClosed) return;
        if (isLocked == locked) return;
        isLocked = locked;
        Play(locked ? lockClip : unlockClip);
    }

    private void OnCollisionEnter(Collision collision) => TryBash(collision);
    // Stay = i když hráč stál u dveří a sprint zapnul až potom.
    private void OnCollisionStay(Collision collision) => TryBash(collision);

    private void TryBash(Collision collision)
    {
        if (!canBashOpen || IsOpen) return;
        if (collision.rigidbody == null) return;

        PlayerRigidbodyMovement player = collision.rigidbody.GetComponent<PlayerRigidbodyMovement>();
        if (player == null || !player.IsSprinting) return;

        // Rychlost hráče SMĚREM do dveří (kolmo na plochu dveří, ze strany, kde stojí).
        Vector3 playerPos = player.transform.position;
        Vector3 intoDoor = -DoorNormal() * SideOf(playerPos);
        float speedIntoDoor = Vector3.Dot(player.DesiredVelocity, intoDoor);
        if (speedIntoDoor < bashMinSpeed) return;

        if (isLocked)
        {
            LockedFeedback(lockedBumpShake);
            return;
        }

        SetTarget(openAngle * OpenDirectionAwayFrom(playerPos), bashSpeed);
        Play(bashClip != null ? bashClip : openClip);
        ShakeCamera(bashShake);
    }

    private void SetTarget(float angle, float speed)
    {
        targetAngle = angle;
        currentSpeed = speed;
    }

    private void LockedFeedback(float shake)
    {
        if (Time.time - lastLockedFeedbackTime < LockedFeedbackCooldown) return;
        lastLockedFeedbackTime = Time.time;
        Play(lockedClip);
        ShakeCamera(shake);
    }

    // +1 / -1 = kterým směrem otočit křídlo (znaménko úhlu), aby se otevřelo OD hráče.
    private float OpenDirectionAwayFrom(Vector3 playerPosition)
    {
        if (!swingAwayFromPlayer) return fixedOpenDirection >= 0 ? 1f : -1f;

        // V lokálním prostoru zavřeného křídla: otočení o +úhel kolem Y posune volný konec
        // (střed křídla na lokální X) směrem k −Z, když leafSide = +1, jinak k +Z.
        // Chceme, aby se posunul na opačnou stranu, než stojí hráč.
        return leafSide == SideOf(playerPosition) ? 1f : -1f;
    }

    // Na které straně dveří stojí bod: +1 = ve směru normály (lokální +Z zavřeného křídla), -1 = opačně.
    private int SideOf(Vector3 point)
    {
        float d = Vector3.Dot(point - transform.position, DoorNormal());
        return d >= 0f ? 1 : -1;
    }

    // Normála ZAVŘENÝCH dveří (lokální +Z zavřeného křídla) – nemění se s otáčením křídla.
    private Vector3 DoorNormal() => FrameRotation() * closedLocalRotation * Vector3.forward;

    private Quaternion FrameRotation() => transform.parent != null ? transform.parent.rotation : Quaternion.identity;

    private void ShakeCamera(float amount)
    {
        if (amount <= 0f) return;
        ScreenShake.Get(Camera.main);
        ScreenShake.Shake(amount);
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip);
    }
}
