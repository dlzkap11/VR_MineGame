using System;
using UnityEngine;

public class ResourceInventory
{
    private readonly int[] counts;
    public int Money { get; private set; }
    public event Action<OreType, int> OnOreChanged;

    public ResourceInventory(int oreKinds) => counts = new int[oreKinds];

    public void AddOre(OreType type, int amount = 1)
    {
        counts[(int)type] += amount;
        OnOreChanged?.Invoke(type, counts[(int)type]);
    }

    public int GetCount(OreType type) => counts[(int)type];
}
