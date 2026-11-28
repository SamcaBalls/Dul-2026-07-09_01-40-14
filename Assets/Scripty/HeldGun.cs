using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Pistole v ruce. Sedí na rootu drženého prefabu (ZbranDoRuky), vedle HeldItemAnimator.
//
//  • Levé tlačítko  – výstřel (jen když je nabito, jinak cvaknutí naprázdno).
//  • Pravé (držet)  – cinematic míření: zbraň najede doprostřed před oko (hráč kouká přes mušku),
//                     kamera se přiblíží (FOV), ztlumí se bob/sway a zbraň jemně „dýchá".
//  • R              – přebití: má-li hráč v batohu náboj, přehraje animaci a nabije (1 náboj, bool).
//
// Výstřel: raycast z kamery (při míření přesný, z boku rozptyl), damage do IDestroyable,
// muzzle flash (particly + světlo), tvrdý zvuk, screenshake + škubnutí pohledu, zpětný ráz zbraně.
//
// Animator (volitelný, na modelu v childu): triggery Shoot / DryFire / Reload, bool Aiming.
// Na konec klipu přebití dej animation event ReloadDone (HeldItemAnimationEvents).
// Bez Animator Controlleru se přebíjení i zpětný ráz odehrají procedurálně.
public class HeldGun : MonoBehaviour, IPrimaryUse, IHeldItemPose, IHoldSecondaryUse, IPersistentItemState
{
    // Míří právě hráč? (např. CrosshairUI schová zaměřovač)
    public static bool IsAiming { get; private set; }

    [Header("Náboj")]
    [Tooltip("ItemData náboje, který se při přebití odebere z batohu.")]
    [SerializeField] private ItemData ammoItem;
    [Tooltip("Je zbraň nabitá, když ji hráč vezme do ruky úplně poprvé?")]
    [SerializeField] private bool startLoaded = false;

    [Header("Střelba")]
    [SerializeField] private float range = 100f;
    [Tooltip("Kolik HP ubere výstřel IDestroyable objektu.")]
    [SerializeField] private int damage = 5;
    [SerializeField] private LayerMask hitMask = ~0;
    [Tooltip("Ignorovat trigger collidery (hitboxy pro sebrání itemů apod.).")]
    [SerializeField] private bool ignoreTriggers = true;
    [Tooltip("Impulz do zasaženého Rigidbody.")]
    [SerializeField] private float impactForce = 8f;
    [Tooltip("Minimální rozestup mezi výstřely / cvaknutími (s).")]
    [SerializeField] private float fireCooldown = 0.3f;
    [Tooltip("Rozptyl při střelbě od boku (stupně).")]
    [SerializeField] private float hipSpread = 3f;
    [Tooltip("Rozptyl při míření (stupně).")]
    [SerializeField] private float aimSpread = 0f;

    [Header("Efekty výstřelu")]
    [Tooltip("Ústí hlavně (odtud se spawne flash). Prázdné = root zbraně.")]
    [SerializeField] private Transform muzzlePoint;
    [Tooltip("Particly záblesku/kouře u ústí (přehrají se i s children).")]
    [SerializeField] private ParticleSystem muzzleFlash;
    [Tooltip("Světlo záblesku – na okamžik se rozsvítí.")]
    [SerializeField] private Light muzzleLight;
    [SerializeField] private float muzzleLightTime = 0.05f;
    [Tooltip("Efekt v místě zásahu (jiskry, prach, díra…). Natočí se podle normály povrchu.")]
    [SerializeField] private GameObject impactEffectPrefab;
    [SerializeField] private float impactEffectLifetime = 5f;

    [Header("Zvuky")]
    [SerializeField] private AudioClip shotSound;
    [SerializeField, Range(0f, 1f)] private float shotVolume = 1f;
    [SerializeField] private AudioClip dryFireSound;
    [SerializeField] private AudioClip reloadSound;
    [Tooltip("Zvuk na konci přebití (zaklapnutí). Prázdné = nic.")]
    [SerializeField] private AudioClip reloadDoneSound;
    [SerializeField] private AudioClip aimInSound;
    [SerializeField, Range(0f, 1f)] private float otherVolume = 0.8f;
    [Tooltip("Prázdné = najde se na objektu, případně se vytvoří (2D).")]
    [SerializeField] private AudioSource audioSource;

    [Header("Screenshake výstřelu")]
    [Tooltip("Kolik trauma přidá výstřel (0–1).")]
    [SerializeField, Range(0f, 1f)] private float shotTrauma = 0.55f;
    [Tooltip("Škubnutí pohledu (pitch, yaw, roll) – záporný pitch = nahoru.")]
    [SerializeField] private Vector3 shotKick = new Vector3(-4f, 0f, 0f);
    [Tooltip("Náhodná složka škubnutí (± v každé ose).")]
    [SerializeField] private Vector3 shotKickRandom = new Vector3(1f, 1.5f, 3f);

    [Header("Paranoia")]
    [Tooltip("O kolik výstřel zvedne paranoiu hráče (0–1, PlayerParanoia).")]
    [SerializeField, Range(0f, 1f)] private float shotParanoia = 0.25f;

    [Header("Zpětný ráz zbraně")]
    [SerializeField] private float recoilBack = 0.07f;
    [SerializeField] private float recoilUp = 0.025f;
    [Tooltip("Zvednutí hlavně (stupně).")]
    [SerializeField] private float recoilPitch = 16f;
    [Tooltip("Náhodné přetočení do strany (± stupně).")]
    [SerializeField] private float recoilRoll = 5f;
    [SerializeField] private float recoilStiffness = 200f;
    [SerializeField] private float recoilDamping = 18f;

    [Header("Míření (držet pravé tlačítko)")]
    [Tooltip("Bod na zbrani, který má při míření sedět přesně uprostřed obrazu (zadní hledí / muška). " +
             "Když je vyplněný, pozice míření se dopočítá sama. Prázdné = použije se Aim Position Offset.")]
    [SerializeField] private Transform aimSightPoint;
    [Tooltip("Jak daleko před okem je při míření Aim Sight Point (m).")]
    [SerializeField] private float aimSightDistance = 0.28f;
    [Tooltip("Ruční posun zbraně při míření (v prostoru handSocketu) – jen když není Aim Sight Point.")]
    [SerializeField] private Vector3 aimPositionOffset = new Vector3(-0.15f, 0.06f, 0f);
    [Tooltip("Natočení zbraně při míření (stupně).")]
    [SerializeField] private Vector3 aimEuler = Vector3.zero;
    [SerializeField] private float aimInTime = 0.3f;
    [SerializeField] private float aimOutTime = 0.22f;
    [Tooltip("Změna FOV při míření (záporné = přiblížení).")]
    [SerializeField] private float aimFovDelta = -15f;
    [Tooltip("Kolik bobu/swaye zůstane při míření (0 = žádný, 1 = plný).")]
    [SerializeField, Range(0f, 1f)] private float aimMotionScale = 0.15f;
    [Tooltip("Náklon zbraně během najíždění do míření – dává přechodu švih (stupně).")]
    [SerializeField] private float aimTransitionRoll = 12f;
    [Tooltip("Oblouk najíždění – o kolik zbraň během přechodu podjede dolů (m).")]
    [SerializeField] private float aimTransitionDip = 0.03f;
    [Tooltip("Škubnutí kamery při zahájení míření (pitch, yaw, roll).")]
    [SerializeField] private Vector3 aimCameraKick = new Vector3(0.6f, 0f, -1.2f);
    [Tooltip("Dýchání při míření – posun (m).")]
    [SerializeField] private float breathAmplitude = 0.003f;
    [Tooltip("Dýchání při míření – natočení (stupně).")]
    [SerializeField] private float breathAngle = 0.4f;
    [Tooltip("Dýchání – nádechů za sekundu.")]
    [SerializeField] private float breathSpeed = 0.3f;
    [Tooltip("Jak moc se při míření potlačí Idle animace z Animatoru (1 = úplně, ať muška sedí na středu).")]
    [SerializeField, Range(0f, 1f)] private float aimIdleSuppression = 1f;
    [Tooltip("Rychlost chůze při míření (násobek, 1 = beze změny).")]
    [SerializeField, Range(0f, 1f)] private float aimMoveSpeed = 0.45f;
    [Tooltip("Citlivost myši při míření (násobek, 1 = beze změny).")]
    [SerializeField, Range(0f, 1f)] private float aimLookSpeed = 0.7f;
    [Tooltip("Síla motion bluru při míření (0 = žádný). Kamera musí mít zapnutý Post Processing.")]
    [SerializeField, Range(0f, 1f)] private float aimMotionBlur = 0.6f;

    [Header("Natáčení podle myši při míření")]
    [Tooltip("Jak moc zbraň zaostane za pohybem pohledu (stupně natočení na 1 °/s otáčení).")]
    [SerializeField] private float aimSwayAngle = 0.025f;
    [Tooltip("Náklon do strany při otáčení do stran (stupně na 1 °/s). Záporné = opačný směr.")]
    [SerializeField] private float aimSwayRoll = 0.04f;
    [Tooltip("Posun zbraně ve směru zaostání (m na 1° natočení).")]
    [SerializeField] private float aimSwayPosition = 0.002f;
    [Tooltip("Maximální natočení (stupně) – ořez při prudkém trhnutí myší.")]
    [SerializeField] private float aimSwayMaxAngle = 6f;
    [Tooltip("Tuhost pružiny – vyšší = zbraň dožene pohled rychleji.")]
    [SerializeField] private float aimSwayStiffness = 140f;
    [Tooltip("Tlumení pružiny – nižší = víc překmitne, když hráč myš zastaví.")]
    [SerializeField] private float aimSwayDamping = 13f;

    [Header("Bob")]
    [Tooltip("Procedurální houpání z PlayerEquipment. Vypni, když má zbraň vlastní Idle animaci.")]
    [SerializeField] private bool proceduralBob = false;

    [Header("Přebíjení (R)")]
    [Tooltip("Délka procedurálního přebití (bez Animator Controlleru) / čekání bez animation eventu.")]
    [SerializeField] private float reloadDuration = 1.2f;
    [Tooltip("Pojistka: nejdéle tak dlouho se čeká na animation event ReloadDone.")]
    [SerializeField] private float maxReloadDuration = 3f;
    [Tooltip("Procedurální přebití – kam zbraň sjede (m).")]
    [SerializeField] private Vector3 reloadPosition = new Vector3(0.02f, -0.1f, 0.02f);
    [Tooltip("Procedurální přebití – jak se zbraň natočí (stupně).")]
    [SerializeField] private Vector3 reloadEuler = new Vector3(30f, -10f, 50f);

    [Header("Animator (prázdný název = nepoužije se)")]
    [Tooltip("Prázdné = najde se v children.")]
    [SerializeField] private Animator animator;
    [SerializeField] private string shootTrigger = "Shoot";
    [SerializeField] private string dryFireTrigger = "DryFire";
    [SerializeField] private string reloadTrigger = "Reload";
    [SerializeField] private string aimBool = "Aiming";

    // Stav
    private bool loaded;
    private bool reloading;
    private bool reloadDoneEvent;
    private float nextFireTime;
    private bool wasAiming;

    // Míření: aimLinear = lineární průběh 0..1, aimAmount = vyhlazený.
    private float aimLinear;
    private float aimAmount;
    private Vector3 sightLocal;      // Aim Sight Point v prostoru rootu zbraně (v klidové póze)
    private bool hasSightLocal;

    // Zpětný ráz (pružina 0 = klid, 1 = plný ráz) + strana náklonu tohoto výstřelu.
    private float recoil;
    private float recoilVelocity;
    private float recoilRollSign = 1f;

    // Natáčení při míření (pitch, yaw, roll) – pružina za pohybem pohledu.
    private Vector3 aimSway;
    private Vector3 aimSwayVelocity;
    private Quaternion lastCamRotation;
    private bool hasLastCamRotation;

    // Kdy zhasne světlo záblesku (0 = nesvítí).
    private float muzzleLightOffTime;

    // Procedurální přebití 0..1.
    private float reloadPose;

    // Výsledná póza pro PlayerEquipment.
    private Vector3 posePosition;
    private Quaternion poseRotation = Quaternion.identity;
    private float motionScale = 1f;
    private float bobScale = 1f;

    // Klidová póza modelu s Animatorem (z prefabu) – k ní se při míření stáhne Idle animace.
    private Transform model;
    private Vector3 modelRestPos;
    private Quaternion modelRestRot;

    private Camera cam;
    private CameraZoom zoom;
    private AimMotionBlur motionBlur;
    private PlayerRigidbodyMovement movement;
    private HeldItemAnimationEvents animEvents;
    private readonly HashSet<string> animParams = new HashSet<string>();

    // Hledání ve scéně jen jednou (zbraň se instancuje při každém vytažení).
    private static Camera cachedCamera;
    private static PlayerRigidbodyMovement cachedMovement;

    public Vector3 PosePosition => posePosition;
    public Quaternion PoseRotation => poseRotation;
    public float MotionScale => motionScale;
    public float BobScale => bobScale;
    public bool IsLoaded => loaded;

    private void Awake()
    {
        loaded = startLoaded;

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
            foreach (AnimatorControllerParameter p in animator.parameters)
                animParams.Add(p.name);

        animEvents = GetComponentInChildren<HeldItemAnimationEvents>();
        if (animEvents != null) animEvents.onReloadDone.AddListener(OnReloadDoneEvent);

        if (muzzleLight != null) muzzleLight.enabled = false;
        if (muzzlePoint == null) muzzlePoint = transform;

        if (cachedCamera == null)
        {
            PlayerInteract interact = FindAnyObjectByType<PlayerInteract>();
            cachedCamera = interact != null && interact.playerCamera != null ? interact.playerCamera : Camera.main;
        }
        cam = cachedCamera;
        if (cam != null)
        {
            ScreenShake.Get(cam);
            zoom = CameraZoom.Get(cam);
            motionBlur = AimMotionBlur.Get(cam);
        }

        if (cachedMovement == null) cachedMovement = FindAnyObjectByType<PlayerRigidbodyMovement>();
        movement = cachedMovement;
    }

    private void Start()
    {
        // Pozici mušky si zapamatujeme v klidu – kdyby ji počítal každý snímek,
        // míření by „vyrovnávalo" animace (zpětný ráz z klipu by zmizel).
        if (aimSightPoint != null)
        {
            sightLocal = transform.InverseTransformPoint(aimSightPoint.position);
            hasSightLocal = true;
        }

        // Animator ještě nic nepřehrál → model je v klidové póze z prefabu.
        if (animator != null && animator.transform != transform)
        {
            model = animator.transform;
            modelRestPos = model.localPosition;
            modelRestRot = model.localRotation;
        }
    }

    // Po Animatoru: při míření stáhneme model z Idle animace zpátky do klidu,
    // jinak by houpání z klipu posouvalo mušku mimo střed.
    private void LateUpdate()
    {
        float k = aimAmount * aimIdleSuppression;
        if (model == null || k <= 0f) return;
        model.localPosition = Vector3.Lerp(model.localPosition, modelRestPos, k);
        model.localRotation = Quaternion.Slerp(model.localRotation, modelRestRot, k);
    }

    private void OnDestroy()
    {
        if (animEvents != null) animEvents.onReloadDone.RemoveListener(OnReloadDoneEvent);
        ResetAimEffects();
    }

    private void OnDisable()
    {
        ResetAimEffects();
    }

    // Zbraň zmizela z ruky → hráč už nesmí zůstat zpomalený.
    private void ResetAimEffects()
    {
        IsAiming = false;
        if (muzzleLight != null) muzzleLight.enabled = false;
        if (movement != null)
        {
            movement.speedMultiplier = 1f;
            movement.lookSpeedMultiplier = 1f;
        }
    }

    private void Update()
    {
        PlayerEquipment pe = PlayerEquipment.Instance;
        bool canUse = pe != null && pe.CanUseHeldItem;

        // R – přebití (stejně jako jinde: Keyboard.current místo InputActionReference).
        if (canUse && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            TryReload();

        UpdateAim(canUse && pe.IsSecondaryHeld && !reloading);
        UpdateAimSway();
        UpdateRecoil();
        BuildPose();

        if (muzzleLightOffTime > 0f && Time.time >= muzzleLightOffTime)
        {
            muzzleLight.enabled = false;
            muzzleLightOffTime = 0f;
        }
    }

    // ---------- Míření ----------

    private void UpdateAim(bool wantAim)
    {
        if (wantAim && !wasAiming)
        {
            ScreenShake.Kick(aimCameraKick);
            PlaySound(aimInSound, otherVolume);
        }
        if (wantAim != wasAiming) SetBool(aimBool, wantAim);
        wasAiming = wantAim;

        float previous = aimAmount;
        float duration = wantAim ? aimInTime : aimOutTime;
        aimLinear = Mathf.MoveTowards(aimLinear, wantAim ? 1f : 0f, duration > 0f ? Time.deltaTime / duration : 1f);
        aimAmount = Mathf.SmoothStep(0f, 1f, aimLinear);

        IsAiming = aimAmount > 0.5f;

        // V klidu (nemíří a nemířil) není co posílat – kamera i pohyb jsou už ve výchozím stavu.
        if (aimAmount <= 0f && previous <= 0f) return;

        if (zoom != null) zoom.Request(aimFovDelta * aimAmount);
        if (motionBlur != null) motionBlur.Request(aimMotionBlur, aimAmount);
        if (movement != null)
        {
            movement.speedMultiplier = Mathf.Lerp(1f, aimMoveSpeed, aimAmount);
            movement.lookSpeedMultiplier = Mathf.Lerp(1f, aimLookSpeed, aimAmount);
        }
    }

    // Zbraň zaostává za pohybem pohledu a po zastavení myši překmitne zpátky (pružina).
    // Čte rotaci kamery (ne myš), takže sedí i se zpomalením pohledu a vyhlazením kamery.
    private void UpdateAimSway()
    {
        if (cam == null) return;

        float dt = Time.deltaTime;
        Quaternion camRotation = cam.transform.rotation;
        Vector3 target = Vector3.zero;

        if (hasLastCamRotation && dt > 0f && aimAmount > 0f)
        {
            Vector3 e = (Quaternion.Inverse(lastCamRotation) * camRotation).eulerAngles;
            float pitchVel = Mathf.DeltaAngle(0f, e.x) / dt;
            float yawVel = Mathf.DeltaAngle(0f, e.y) / dt;

            target = new Vector3(
                Mathf.Clamp(-pitchVel * aimSwayAngle, -aimSwayMaxAngle, aimSwayMaxAngle),
                Mathf.Clamp(-yawVel * aimSwayAngle, -aimSwayMaxAngle, aimSwayMaxAngle),
                Mathf.Clamp(-yawVel * aimSwayRoll, -aimSwayMaxAngle, aimSwayMaxAngle));
        }
        lastCamRotation = camRotation;
        hasLastCamRotation = true;

        aimSwayVelocity += (aimSwayStiffness * (target - aimSway) - aimSwayDamping * aimSwayVelocity) * dt;
        aimSway += aimSwayVelocity * dt;
    }

    // Kam má zbraň při míření dojet, aby muška seděla přesně uprostřed pohledu.
    private Vector3 AimPosition()
    {
        Transform socket = transform.parent;
        if (!hasSightLocal || socket == null || cam == null) return aimPositionOffset;

        Vector3 camLocal = socket.InverseTransformPoint(cam.transform.position);
        Vector3 fwdLocal = socket.InverseTransformDirection(cam.transform.forward);
        return camLocal + fwdLocal * aimSightDistance - Quaternion.Euler(aimEuler) * sightLocal;
    }

    // ---------- Póza (sečte míření, dýchání, ráz a přebíjení) ----------

    private void UpdateRecoil()
    {
        float dt = Time.deltaTime;
        recoilVelocity += (-recoilStiffness * recoil - recoilDamping * recoilVelocity) * dt;
        recoil += recoilVelocity * dt;
    }

    private void BuildPose()
    {
        // Oblouk přechodu: uprostřed najíždění zbraň podjede a nakloní se, v cíli je rovně.
        float arc = Mathf.Sin(aimLinear * Mathf.PI);

        Vector3 pos = AimPosition() * aimAmount + Vector3.down * (aimTransitionDip * arc);
        Vector3 euler = aimEuler * aimAmount + new Vector3(0f, 0f, aimTransitionRoll * arc);

        // Dýchání při míření (osmička).
        float bt = Time.time * breathSpeed * Mathf.PI * 2f;
        pos += new Vector3(Mathf.Sin(bt * 0.5f), Mathf.Sin(bt), 0f) * (breathAmplitude * aimAmount);
        euler += new Vector3(Mathf.Sin(bt) * breathAngle, Mathf.Sin(bt * 0.5f) * breathAngle * 0.5f, 0f) * aimAmount;

        // Natáčení podle myši (zaostání + náklon) a posun stejným směrem.
        euler += aimSway * aimAmount;
        pos += new Vector3(aimSway.y, -aimSway.x, 0f) * (aimSwayPosition * aimAmount);

        // Zpětný ráz: dozadu, nahoru, hlaveň vzhůru, kus do strany.
        pos += new Vector3(0f, recoilUp, -recoilBack) * recoil;
        euler += new Vector3(-recoilPitch, 0f, recoilRoll * recoilRollSign) * recoil;

        // Procedurální přebití.
        float r = Mathf.SmoothStep(0f, 1f, reloadPose);
        pos += reloadPosition * r;
        euler += reloadEuler * r;

        posePosition = pos;
        poseRotation = Quaternion.Euler(euler);
        motionScale = Mathf.Lerp(1f, aimMotionScale, aimAmount);
        bobScale = proceduralBob ? motionScale : 0f;
    }

    // ---------- Střelba ----------

    // Volá PlayerEquipment při stisku levého tlačítka.
    public void OnPrimaryUse()
    {
        if (reloading || Time.time < nextFireTime) return;
        nextFireTime = Time.time + fireCooldown;

        if (!loaded)
        {
            PlaySound(dryFireSound, otherVolume);
            SetTrigger(dryFireTrigger);
            AddRecoil(0.12f);
            return;
        }

        Fire();
    }

    private void Fire()
    {
        loaded = false;

        if (cam != null)
        {
            float spread = Mathf.Lerp(hipSpread, aimSpread, aimAmount);
            Vector2 s = Random.insideUnitCircle * spread;
            Vector3 dir = cam.transform.rotation * Quaternion.Euler(s.y, s.x, 0f) * Vector3.forward;

            if (Physics.Raycast(cam.transform.position, dir, out RaycastHit hit, range, hitMask,
                    ignoreTriggers ? QueryTriggerInteraction.Ignore : QueryTriggerInteraction.Collide))
            {
                IDestroyable target = hit.collider.GetComponentInParent<IDestroyable>();
                if (target != null)
                    target.TakeHit(new ToolHit { point = hit.point, normal = hit.normal, damage = damage });

                if (hit.rigidbody != null)
                    hit.rigidbody.AddForceAtPosition(dir * impactForce, hit.point, ForceMode.Impulse);

                if (impactEffectPrefab != null)
                {
                    GameObject fx = Instantiate(impactEffectPrefab, hit.point + hit.normal * 0.01f,
                        Quaternion.LookRotation(hit.normal));
                    // Přilepí se k pohyblivým věcem (dveře, debris).
                    if (hit.rigidbody != null) fx.transform.SetParent(hit.transform, true);
                    Destroy(fx, impactEffectLifetime);
                }
            }
        }

        if (muzzleFlash != null) muzzleFlash.Play(true);
        if (muzzleLight != null)
        {
            muzzleLight.enabled = true;
            muzzleLightOffTime = Time.time + muzzleLightTime;
        }
        PlaySound(shotSound, shotVolume);

        ScreenShake.Shake(shotTrauma);
        ScreenShake.Kick(shotKick + new Vector3(
            Random.Range(-shotKickRandom.x, shotKickRandom.x),
            Random.Range(-shotKickRandom.y, shotKickRandom.y),
            Random.Range(-shotKickRandom.z, shotKickRandom.z)));
        PlayerParanoia.Add(shotParanoia);

        AddRecoil(1f);
        SetTrigger(shootTrigger);
    }

    private void AddRecoil(float amount)
    {
        recoil += amount;
        recoilRollSign = Random.value < 0.5f ? -1f : 1f;
    }

    // ---------- Přebíjení ----------

    private void TryReload()
    {
        if (loaded || reloading) return;

        if (ammoItem == null)
        {
            Debug.LogWarning($"[HeldGun] '{name}' nemá nastavený ammoItem – nejde přebít.");
            return;
        }

        if (InventoryManager.Instance == null || !InventoryManager.Instance.HasBackpackItem(ammoItem))
        {
            Debug.Log("[HeldGun] Nemáš v batohu náboj.");
            return;
        }

        StartCoroutine(ReloadRoutine());
    }

    private IEnumerator ReloadRoutine()
    {
        reloading = true;
        PlaySound(reloadSound, otherVolume);

        if (SetTrigger(reloadTrigger))
        {
            // Animace z Animatoru: čekáme na event ReloadDone (nebo pevnou dobu, když eventy nejsou).
            reloadDoneEvent = false;
            float limit = animEvents != null ? maxReloadDuration : reloadDuration;
            float t = 0f;
            while (!reloadDoneEvent && t < limit)
            {
                t += Time.deltaTime;
                yield return null;
            }
        }
        else
        {
            // Placeholder bez klipu: zbraň se skloní a natočí k sobě a zase vrátí.
            float t = 0f;
            while (t < reloadDuration)
            {
                t += Time.deltaTime;
                reloadPose = Mathf.Sin(Mathf.Clamp01(t / reloadDuration) * Mathf.PI);
                yield return null;
            }
            reloadPose = 0f;
        }

        // Náboj se odebere až teď – když hráč zbraň během přebíjení schová, o náboj nepřijde.
        if (InventoryManager.Instance != null && InventoryManager.Instance.TryConsumeBackpackItem(ammoItem))
        {
            loaded = true;
            PlaySound(reloadDoneSound, otherVolume);
        }

        reloading = false;
    }

    private void OnReloadDoneEvent()
    {
        reloadDoneEvent = true;
    }

    // ---------- Stav kusu (nabito) ----------

    public void SaveState(ItemRuntimeState state)
    {
        state.gunLoaded = loaded;
    }

    public void LoadState(ItemRuntimeState state)
    {
        loaded = state.gunLoaded ?? startLoaded;
    }

    // ---------- Pomocné ----------

    // Nastaví trigger, jen když ho Animator opravdu má. Vrací true = animace se spustila.
    private bool SetTrigger(string trigger)
    {
        if (string.IsNullOrEmpty(trigger) || !animParams.Contains(trigger)) return false;
        animator.SetTrigger(trigger);
        return true;
    }

    private void SetBool(string param, bool value)
    {
        if (string.IsNullOrEmpty(param) || !animParams.Contains(param)) return;
        animator.SetBool(param, value);
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            // Zvuk v ruce = u ucha hráče, takže 2D.
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }
        audioSource.PlayOneShot(clip, volume);
    }
}
