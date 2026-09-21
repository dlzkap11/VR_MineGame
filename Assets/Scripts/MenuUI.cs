using UnityEngine;
using UnityEngine.UI;

public class MenuUI : MonoBehaviour
{
    [SerializeField] Button button;

    private void Start()
    {
        button.onClick.AddListener(Closed);
    }

    public void Closed()
    {
        gameObject.SetActive(false);
    }
}
