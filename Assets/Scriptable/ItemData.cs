using UnityEngine;

[CreateAssetMenu(fileName = "NewItem", menuName = "ScriptableObjects/ItemData")]
public class ItemData : ScriptableObject
{
    public string itemName;
    public Sprite itemIcon; // Ikonka do batohu
    public float weight; // Váha do kapacity
    
    [Header("In-Game")]
    public GameObject inGamePrefab; // <-- NOVÉ: Objekt, který se hráči reálně spawne v ruce

    [Tooltip("Objekt, který leží na zemi a dá se sebrat/vyhodit (potřebuje Collider + Rigidbody + WorldItem). Prázdné = použije se inGamePrefab.")]
    public GameObject worldPrefab;

    [Tooltip("Jde item dát do kapsy (a tím do ruky)? Vypni pro věci, které jen leží v batohu (např. náboje).")]
    public bool canEquip = true;
}