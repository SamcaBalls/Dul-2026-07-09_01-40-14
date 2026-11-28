using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// Sedí na world prefabu explozivu (Explozivum – ten, co leží na zemi / je odhozený).
// Zásah (výstřel ze zbraně přes IDestroyable) ho odpálí: všechno IDestroyable v dosahu
// dostane výbušný zásah (prorazí i zesílené dveře s Destroyable.explosionOnly),
// Rigidbody v okolí odhodí tlaková vlna a kamera se otřese podle vzdálenosti.
public class Explosive : MonoBehaviour, IDestroyable
{
    [Header("Výbuch")]
    [Tooltip("Dosah výbuchu (m).")]
    [SerializeField] private float radius = 4f;
    [Tooltip("Kolik HP výbuch ubere každému zničitelnému objektu v dosahu (velké číslo = zničí vše).")]
    [SerializeField] private int damage = 999;
    [Tooltip("Síla tlakové vlny do Rigidbody v okolí.")]
    [SerializeField] private float force = 900f;
    [Tooltip("Nadzvednutí tlakovou vlnou.")]
    [SerializeField] private float upwardsModifier = 0.5f;
    [Tooltip("Co výbuch zasáhne.")]
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Efekty")]
    [Tooltip("Prefab efektu výbuchu (particly, světlo…).")]
    [SerializeField] private GameObject explosionEffect;
    [SerializeField] private float effectLifetime = 5f;
    [SerializeField] private AudioClip explosionSound;
    [SerializeField, Range(0f, 1f)] private float explosionVolume = 1f;

    [Header("Screenshake")]
    [Tooltip("Trauma, když hráč stojí přímo u výbuchu (0–1).")]
    [SerializeField, Range(0f, 1f)] private float maxTrauma = 1f;
    [Tooltip("Od jaké vzdálenosti už se kamera netřese (m).")]
    [SerializeField] private float shakeDistance = 20f;

    [Header("Události")]
    public UnityEvent onExploded;

    private bool exploded;

    // Zásah kulkou (HeldGun) nebo jiným výbuchem → bum.
    public void TakeHit(ToolHit hit)
    {
        Explode();
    }

    public void Explode()
    {
        if (exploded) return;
        exploded = true; // dřív než zbytek – sousední explozivum nás zasáhne zpátky (řetězová reakce)

        Vector3 center = transform.position;

        if (explosionEffect != null)
        {
            GameObject fx = Instantiate(explosionEffect, center, Quaternion.identity);
            if (effectLifetime > 0f) Destroy(fx, effectLifetime);
        }
        if (explosionSound != null)
            AudioSource.PlayClipAtPoint(explosionSound, center, explosionVolume);

        Collider[] hits = Physics.OverlapSphere(center, radius, hitMask, QueryTriggerInteraction.Ignore);

        // Každý zničitelný objekt / Rigidbody jen jednou (dveře mají víc colliderů).
        HashSet<IDestroyable> damaged = new HashSet<IDestroyable>();
        HashSet<Rigidbody> pushed = new HashSet<Rigidbody>();
        foreach (Collider col in hits)
        {
            if (col.transform.IsChildOf(transform)) continue;

            Rigidbody rb = col.attachedRigidbody;
            if (rb != null && !rb.isKinematic && pushed.Add(rb))
                rb.AddExplosionForce(force, center, radius, upwardsModifier);

            IDestroyable target = col.GetComponentInParent<IDestroyable>();
            if (target == null || !damaged.Add(target)) continue;

            Vector3 point = col.ClosestPoint(center);
            Vector3 away = point - center;
            if (away.sqrMagnitude < 0.0001f) away = col.transform.position - center;

            // Normála „proti" výbuchu → Destroyable rozletí úlomky směrem od výbuchu.
            target.TakeHit(new ToolHit
            {
                point = point,
                normal = -away.normalized,
                damage = damage,
                explosive = true
            });
        }

        Camera cam = Camera.main;
        if (cam != null && shakeDistance > 0f)
        {
            ScreenShake.Get(cam);
            float k = 1f - Mathf.Clamp01(Vector3.Distance(cam.transform.position, center) / shakeDistance);
            if (k > 0f) ScreenShake.Shake(maxTrauma * k * k);
        }

        onExploded?.Invoke();
        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.4f, 0f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
