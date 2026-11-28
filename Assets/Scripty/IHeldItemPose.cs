using UnityEngine;

// Držený item, který si sám posouvá pózu v ruce (např. zbraň při míření / zpětném rázu).
// PlayerEquipment ji přičte ke klidové pozici, bobu, swayi a holsteru.
public interface IHeldItemPose
{
    Vector3 PosePosition { get; }    // posun v prostoru handSocketu (m)
    Quaternion PoseRotation { get; } // natočení navíc
    float MotionScale { get; }       // 1 = plný sway, 0 = žádný (např. při míření)
    float BobScale { get; }          // 1 = plný procedurální bob, 0 = žádný (item má vlastní Idle animaci)
}

// Item si pravé tlačítko čte sám jako držení (PlayerEquipment.IsSecondaryHeld),
// takže PlayerEquipment mu při stisku neposílá jednorázový TrySecondaryUse.
public interface IHoldSecondaryUse { }
