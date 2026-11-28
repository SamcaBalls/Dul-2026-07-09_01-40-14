using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Krabička nábojů v ruce (verze do ruky). Sedí na child objektu s Animatorem
// (stejně jako HeldItemAnimator) – ne na rootu, ten posouvá PlayerEquipment.
//
// Spill(): náhodně určí, kolik nábojů vypadne (0 / 1 / oba), přehraje animaci
// vysypání a po jejím konci přidá vypadlé náboje do batohu.
// Spouští ho AmmoBox na zemi přes PlayerEquipment.PlayTemporaryHeldItem.
//
// Animator: trigger "Vysypat" (+ volitelně int "Count" = kolik nábojů vypadne).
// Klip má vysypat VŠECHNY náboje – ty navíc skript předem skryje (vypne jim Renderer).
// Na konec klipů dej animation event SpillDone (jinak se čeká maxSpillDuration).
// Bez Animator Controlleru se krabička vysype procedurálně (placeholder).
public class HeldAmmoBox : MonoBehaviour
{
    [Header("Náboje")]
    [Tooltip("ItemData náboje – to, co padá do batohu.")]
    public ItemData bulletItem;

    [Tooltip("Váhy pro počet vysypaných nábojů: [0] = žádný, [1] = jeden, [2] = oba…")]
    public float[] countWeights = { 1f, 2f, 3f };

    [Tooltip("Náboje v modelu. Prázdné = najdou se samy (děti s materiálem, jehož název obsahuje 'Kulka').")]
    public Transform[] bullets;

    [Tooltip("Část názvu materiálu, podle které se náboje hledají, když pole Bullets je prázdné.")]
    public string bulletMaterialHint = "Kulka";

    [Header("Animace (Animator)")]
    [Tooltip("Prázdné = zkusí se najít na tomto objektu.")]
    [SerializeField] private Animator animator;
    [SerializeField] private string spillTrigger = "Vysypat";
    [SerializeField] private string countParameter = "Count";
    [Tooltip("Pojistka: nejdéle tak dlouho se čeká na animation event SpillDone.")]
    [SerializeField] private float maxSpillDuration = 3f;

    [Header("Procedurální vysypání (jen když Animator nemá controller)")]
    [Tooltip("O kolik se krabička otočí při vysypávání.")]
    public Vector3 pourEuler = new Vector3(0f, 0f, 150f);
    public float pourDuration = 0.3f;
    public float shakeDuration = 0.45f;
    public float shakeAmount = 0.02f;
    public float bulletFallDuration = 0.45f;
    [Tooltip("Jak daleko dolů (v metrech) náboj spadne, než zmizí.")]
    public float bulletFallDistance = 0.45f;
    [Tooltip("Zpoždění mezi vypadnutím jednotlivých nábojů.")]
    public float bulletInterval = 0.12f;

    private bool spillDone;

    private void Reset()
    {
        animator = GetComponent<Animator>();
    }

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
    }

    // Volá animation event na konci klipu vysypání (Function = SpillDone).
    public void SpillDone()
    {
        spillDone = true;
    }

    public IEnumerator Spill()
    {
        List<Transform> inside = FindBullets();
        int max = inside.Count > 0 ? inside.Count : countWeights.Length - 1;
        int count = RollCount(max);

        if (animator != null && animator.runtimeAnimatorController != null && !string.IsNullOrEmpty(spillTrigger))
        {
            // Animace vysype vždy všechny náboje – ty, které nemají vypadnout, předem zneviditelníme.
            // (Renderer místo SetActive, aby to nepřebil klip, který animuje transformy nábojů.)
            Shuffle(inside);
            for (int i = count; i < inside.Count; i++)
                foreach (Renderer r in inside[i].GetComponentsInChildren<Renderer>())
                    r.enabled = false;

            spillDone = false;
            if (!string.IsNullOrEmpty(countParameter)) animator.SetInteger(countParameter, count);
            animator.SetTrigger(spillTrigger);

            float t = 0f;
            while (!spillDone && t < maxSpillDuration)
            {
                t += Time.deltaTime;
                yield return null;
            }
        }
        else
        {
            yield return ProceduralSpill(inside, count);
        }

        for (int i = 0; i < count; i++)
            AddBullet();
    }

    // Placeholder bez animačního klipu: krabička se otočí, zatřese a vypadlé náboje spadnou dolů z obrazu.
    private IEnumerator ProceduralSpill(List<Transform> inside, int count)
    {
        Quaternion startRot = transform.localRotation;
        Quaternion pourRot = startRot * Quaternion.Euler(pourEuler);
        yield return Tween(pourDuration, k =>
            transform.localRotation = Quaternion.Slerp(startRot, pourRot, EaseOut(k)));

        Shuffle(inside);
        int falling = Mathf.Min(count, inside.Count);
        int pending = falling;
        for (int i = 0; i < falling; i++)
            StartCoroutine(BulletFallRoutine(inside[i], i * bulletInterval, () => pending--));

        Vector3 startPos = transform.localPosition;
        yield return Tween(shakeDuration, k =>
            transform.localPosition = startPos
                + Vector3.right * Mathf.Sin(k * Mathf.PI * 6f) * shakeAmount * (1f - k));

        while (pending > 0) yield return null;
    }

    private IEnumerator BulletFallRoutine(Transform bullet, float delay, Action onDone)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);

        // Odpojíme od otáčející se krabičky, ale necháme pod rootem v ruce, ať padá „v obraze“.
        bullet.SetParent(transform.parent, true);
        Vector3 from = bullet.localPosition;
        Quaternion fromRot = bullet.localRotation;
        Vector3 fromScale = bullet.localScale;
        Vector3 drift = new Vector3(UnityEngine.Random.Range(-0.08f, 0.08f), 0f, UnityEngine.Random.Range(-0.03f, 0.03f));
        Vector3 spin = UnityEngine.Random.insideUnitSphere * 540f;

        yield return Tween(bulletFallDuration, k =>
        {
            // k*k = zrychlující pád (jako gravitace).
            bullet.localPosition = from + Vector3.down * bulletFallDistance * k * k + drift * k;
            bullet.localRotation = fromRot * Quaternion.Euler(spin * k);
            // Zmenšení až na konci pádu.
            bullet.localScale = Vector3.Lerp(fromScale, Vector3.zero, Mathf.InverseLerp(0.6f, 1f, k));
        });

        bullet.gameObject.SetActive(false);
        onDone();
    }

    // Přidá náboj do batohu. Když je plný, náboj spadne na zem (pokud má worldPrefab).
    private void AddBullet()
    {
        if (bulletItem == null)
        {
            Debug.LogWarning($"[HeldAmmoBox] '{name}' nemá nastavený bulletItem – náboj se nepřidá.");
            return;
        }

        if (InventoryManager.Instance != null && InventoryManager.Instance.TryAddRandomItemToBackpack(bulletItem))
            return;

        GameObject prefab = bulletItem.worldPrefab != null ? bulletItem.worldPrefab : bulletItem.inGamePrefab;
        if (prefab == null) return;

        GameObject obj = Instantiate(prefab, transform.position, Quaternion.identity);
        WorldItem worldItem = obj.GetComponent<WorldItem>();
        if (worldItem == null) worldItem = obj.AddComponent<WorldItem>();
        worldItem.itemData = bulletItem;
    }

    private List<Transform> FindBullets()
    {
        List<Transform> result = new List<Transform>();

        if (bullets != null && bullets.Length > 0)
        {
            foreach (Transform b in bullets)
                if (b != null) result.Add(b);
            return result;
        }

        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r.transform == transform || r.sharedMaterial == null) continue;
            if (r.sharedMaterial.name.Contains(bulletMaterialHint)) result.Add(r.transform);
        }
        return result;
    }

    // Náhodný počet vysypaných nábojů podle countWeights (index = počet).
    private int RollCount(int max)
    {
        float total = 0f;
        for (int i = 0; i <= max && i < countWeights.Length; i++)
            total += Mathf.Max(0f, countWeights[i]);

        if (total <= 0f) return max;

        float roll = UnityEngine.Random.value * total;
        for (int i = 0; i <= max && i < countWeights.Length; i++)
        {
            roll -= Mathf.Max(0f, countWeights[i]);
            if (roll <= 0f) return i;
        }
        return max;
    }

    private static void Shuffle(List<Transform> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static IEnumerator Tween(float duration, Action<float> step)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            step(Mathf.Clamp01(t / duration));
            yield return null;
        }
        step(1f);
    }

    private static float EaseOut(float k) => 1f - (1f - k) * (1f - k);
}
