using System.Collections;
using UnityEngine;

// Sedí na rootu drženého explozivu (ExplozivumDoRuky), vedle HeldItemAnimator.
// Levé tlačítko přehraje animaci UsePrimary a po jejím dohrání explozivum vyletí z ruky.
// Moment hodu: animation event PrimaryHit (HeldItemAnimationEvents na objektu s Animatorem),
// a když v klipu není, tak konec klipu (délka Primary Clip Name, případně Throw Delay).
// Výbuch pak spouští výstřel do odhozeného kusu (Explosive na world prefabu).
[RequireComponent(typeof(HeldItemAnimator))]
public class HeldExplosive : MonoBehaviour
{
    [Header("Hod")]
    [Tooltip("Síla hodu dopředu.")]
    [SerializeField] private float throwForce = 7f;
    [Tooltip("Svislá složka hodu (oblouček).")]
    [SerializeField] private float throwUp = 1.5f;
    [Tooltip("Odkud explozivum vyletí (pozice + natočení). Prázdné = animovaný model v ruce (objekt s Animatorem).")]
    [SerializeField] private Transform throwSpawnPoint;

    [Header("Načasování")]
    [Tooltip("Název klipu primárního použití v Animatoru – jeho délka určí, kdy explozivum vyletí.")]
    [SerializeField] private string primaryClipName = "ExplozivumPrimary";
    [Tooltip("Záložní čekání (s), když se klip nenajde.")]
    [SerializeField] private float throwDelay = 0.6f;
    [Tooltip("Hodit už v momentu animation eventu PrimaryHit, je-li v klipu (jinak až na konci klipu).")]
    [SerializeField] private bool throwOnAnimationEvent = true;

    private HeldItemAnimator heldAnimator;
    private HeldItemAnimationEvents animEvents;
    private float clipLength;
    private bool throwing;
    private bool eventFired;

    private void Awake()
    {
        heldAnimator = GetComponent<HeldItemAnimator>();
        animEvents = GetComponentInChildren<HeldItemAnimationEvents>();

        Animator modelAnimator = GetComponentInChildren<Animator>();
        if (throwSpawnPoint == null)
            throwSpawnPoint = modelAnimator != null ? modelAnimator.transform : transform;

        clipLength = FindClipLength(modelAnimator);

        if (heldAnimator != null) heldAnimator.onPrimaryUse.AddListener(OnPrimary);
        if (throwOnAnimationEvent && animEvents != null) animEvents.onPrimaryHit.AddListener(OnPrimaryHitEvent);
    }

    private void OnDestroy()
    {
        if (heldAnimator != null) heldAnimator.onPrimaryUse.RemoveListener(OnPrimary);
        if (animEvents != null) animEvents.onPrimaryHit.RemoveListener(OnPrimaryHitEvent);
    }

    private void OnPrimary()
    {
        if (throwing) return;
        StartCoroutine(ThrowAfterAnimation());
    }

    private void OnPrimaryHitEvent()
    {
        eventFired = true;
    }

    // Čeká na event PrimaryHit nebo na konec klipu – co přijde dřív.
    private IEnumerator ThrowAfterAnimation()
    {
        throwing = true;
        eventFired = false;

        float wait = clipLength > 0f ? clipLength : throwDelay;
        float t = 0f;
        while (!eventFired && t < wait)
        {
            t += Time.deltaTime;
            yield return null;
        }

        // Hod zničí tenhle objekt (ruka se vyprázdní) – když se nepovede
        // (např. hráč zrovna přepíná), jde to zkusit znovu.
        if (PlayerEquipment.Instance != null)
            PlayerEquipment.Instance.ThrowActiveHeldItem(throwForce, throwUp, throwSpawnPoint);

        throwing = false;
    }

    private float FindClipLength(Animator modelAnimator)
    {
        if (modelAnimator == null || modelAnimator.runtimeAnimatorController == null
            || string.IsNullOrEmpty(primaryClipName))
            return 0f;

        // U override controlleru vrací už přepsané klipy.
        foreach (AnimationClip clip in modelAnimator.runtimeAnimatorController.animationClips)
            if (clip != null && clip.name == primaryClipName)
                return clip.length;

        Debug.LogWarning($"[HeldExplosive] '{name}': klip '{primaryClipName}' v Animatoru není – hod po {throwDelay} s.");
        return 0f;
    }
}
