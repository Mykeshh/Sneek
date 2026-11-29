
using UnityEngine;

public class SlimeRepairInput : MonoBehaviour
{
    [Header("Reference")]
    public LeafDamage leafDamage;
    public SnakeMovement snakeMovement;

    [Header("Ovladani")]
    public KeyCode repairKey = KeyCode.H;

    [Header("Vzdalenost pred hlavou")]
    public float repairDistance = 0.6f;

    void Start()
    {
        if (snakeMovement == null)
            snakeMovement = GetComponent<SnakeMovement>();

        if (snakeMovement == null)
            snakeMovement = GetComponentInParent<SnakeMovement>();
    }

    void Update()
    {
        if (leafDamage == null || snakeMovement == null)
            return;

        if (Input.GetKeyDown(repairKey))
        {
            if (!snakeMovement.HasPatch())
            {
                Debug.Log("Slimak nema zadnou ulozenou zaplatu!");
                return;
            }

            // Pokladani zaplaty pred hlavu podle lokalni osy X.
            Vector2 repairPosition =
                (Vector2)transform.position +
                (Vector2)transform.right * repairDistance;

            bool repairSuccessful = leafDamage.Repair(repairPosition);

            if (repairSuccessful)
            {
                snakeMovement.UsePatch();
                Debug.Log("Zaplata byla uspesne pouzita!");
            }
            else
            {
                Debug.Log("Tady neni co opravovat. Zaplata zustava ulozena.");
            }
        }
    }
}
