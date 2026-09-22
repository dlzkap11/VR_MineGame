using UnityEngine;

public class GameManager : MonoBehaviour
{
    private static GameManager _instance;
    public static GameManager Instance { get { return _instance; } }

    public ResourceInventory Inventory;

    private void Awake()
    {
        if (_instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        Inventory = new ResourceInventory(System.Enum.GetValues(typeof(OreType)).Length);
    }

    private void OnDestroy()
    {
        if (_instance == this)
            _instance = null;
    }
}
