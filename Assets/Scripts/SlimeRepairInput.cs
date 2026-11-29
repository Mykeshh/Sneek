
using UnityEngine;

[DisallowMultipleComponent]
public class SlimeRepairInput : MonoBehaviour
{
    [Header("Reference")]
    public LeafDamage leafDamage;
    public SnakeMovement snakeMovement;

    [Header("Ovladani")]
    public KeyCode repairKey = KeyCode.H;

    [Header("Vzdalenost pred hlavou")]
    [Min(0f)]
    public float repairDistance = 0.6f;

    private void Awake()
    {
        if (snakeMovement == null)
            snakeMovement = GetComponent<SnakeMovement>();

        if (snakeMovement == null)
            snakeMovement = GetComponentInParent<SnakeMovement>();
    }

    private void Update()
    {
        if (leafDamage == null || snakeMovement == null)
            return;

        if (!Input.GetKeyDown(repairKey))
            return;

        TryRepair();
    }

    private void TryRepair()
    {
        if (!snakeMovement.HasPatch())
        {
            Debug.Log("Slimak nema zadnou ulozenou zaplatu!", this);
            return;
        }

        Vector2 repairPosition =
            (Vector2)transform.position +
            (Vector2)transform.right * repairDistance;

        bool repairSuccessful = leafDamage.Repair(repairPosition);

        if (!repairSuccessful)
        {
            Debug.Log("Tady neni co opravovat. Zaplata zustava ulozena.", this);
            return;
        }

        snakeMovement.UsePatch();

        Debug.Log("Zaplata byla uspesne pouzita!", this);
    }
}
