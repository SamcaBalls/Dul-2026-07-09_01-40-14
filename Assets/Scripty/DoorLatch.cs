using UnityEngine;

// Zástrčka dveří. Dej na dítě křídla (Door) s malým colliderem na straně, kde zástrčka je
// (stejná strana jako "Latch Side" v Door). F na zástrčku = zamknout / odemknout –
// jde jen z té strany a jen když jsou dveře zavřené.
//
// Volitelně "Bolt": objekt závory, který se při zamčení posune o "Locked Offset" (lokálně).
public class DoorLatch : MonoBehaviour
{
    [Tooltip("Dveře, které zástrčka zamyká. Prázdné = najde se v rodičích.")]
    [SerializeField] private Door door;

    [Header("Vizuál (volitelné)")]
    [Tooltip("Objekt závory, který se při zamčení zasune.")]
    [SerializeField] private Transform bolt;
    [Tooltip("O kolik se závora posune při zamčení (lokálně vůči výchozí poloze).")]
    [SerializeField] private Vector3 lockedOffset = new Vector3(0.05f, 0f, 0f);
    [SerializeField] private float boltSpeed = 0.4f;

    private Vector3 boltUnlockedPos;

    public Door Door => door;

    public string PromptText => door == null ? string.Empty : (door.IsLocked ? "[F] Odemknout" : "[F] Zamknout");

    private void Awake()
    {
        if (door == null) door = GetComponentInParent<Door>();
        if (bolt != null) boltUnlockedPos = bolt.localPosition;
        if (door == null) Debug.LogWarning("[DoorLatch] Nenašel jsem Door v rodičích.", this);
    }

    private void Update()
    {
        if (bolt == null || door == null) return;
        Vector3 target = door.IsLocked ? boltUnlockedPos + lockedOffset : boltUnlockedPos;
        bolt.localPosition = Vector3.MoveTowards(bolt.localPosition, target, boltSpeed * Time.deltaTime);
    }

    public bool CanUseFrom(Vector3 playerPosition) => door != null && door.CanToggleLatchFrom(playerPosition);

    public void Interact(GameObject player)
    {
        if (door != null) door.ToggleLock(player);
    }
}
