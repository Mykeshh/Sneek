
using UnityEngine;

public class SlimeRepairInput : MonoBehaviour
{
    [Header("Reference")]
    public LeafDamage leafDamage;

    [Header("Ovladani")]
    public KeyCode repairKey = KeyCode.H;

    [Header("Vzdalenost pred hlavou")]
    public float repairDistance = 0.6f;

    void Update()
    {
        if (leafDamage == null)
            return;

        if (Input.GetKeyDown(repairKey))
        {
            Vector2 repairPosition =
                (Vector2)transform.position +
                (Vector2)transform.up * repairDistance;

            leafDamage.Repair(repairPosition);

            Debug.Log("Slimak pouzil sliz!");
        }
    }
}
