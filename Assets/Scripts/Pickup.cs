using ShatterStone;
using UnityEngine;

public class Pickup : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("OrePickup"))
        {
            other.GetComponent<PickupController>()?.CollectItem();
            //Debug.Log($"Ore Name : {other.GetComponent<OreIdentity>()?.Type}");
            GameManager.Instance.Inventory.AddOre(other.GetComponent<OreIdentity>().Type);
        }
    }
}
