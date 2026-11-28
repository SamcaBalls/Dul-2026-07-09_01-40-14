using System.Collections;
using UnityEngine;

// Krabička nábojů ležící ve světě. Do batohu se sama nedává – po sebrání (F)
// zmizí ze země, hráč ji vezme do ruky (verze do ruky = itemData.inGamePrefab),
// tam se vysype (HeldAmmoBox) a do batohu padnou jen vypadlé náboje.
//
// itemData = ItemData KRABIČKY (název do promptu + inGamePrefab s HeldAmmoBox).
public class AmmoBox : WorldItem
{
    public override bool TryPickUp()
    {
        if (itemData == null || itemData.inGamePrefab == null)
        {
            Debug.LogWarning($"[AmmoBox] '{name}' nemá itemData s inGamePrefab (verze do ruky) – nelze sebrat.");
            return false;
        }

        if (PlayerEquipment.Instance == null) return false;

        // Sekvence běží na PlayerEquipment, takže krabičku na zemi můžeme hned zničit.
        bool started = PlayerEquipment.Instance.PlayTemporaryHeldItem(itemData.inGamePrefab, SpillInHand, slideIn: false);
        if (started) Destroy(gameObject);
        return started;
    }

    private static IEnumerator SpillInHand(GameObject held)
    {
        HeldAmmoBox box = held.GetComponentInChildren<HeldAmmoBox>();
        if (box == null)
        {
            Debug.LogWarning($"[AmmoBox] Verze do ruky '{held.name}' nemá HeldAmmoBox – nic se nevysype.");
            yield break;
        }

        yield return box.Spill();
    }
}
