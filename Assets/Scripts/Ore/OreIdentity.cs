using UnityEngine;

public class OreIdentity : MonoBehaviour
{
    [SerializeField] private OreType type;

    public OreType Type => type;
}
