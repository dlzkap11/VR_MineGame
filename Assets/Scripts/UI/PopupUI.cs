using UnityEngine;

public class PopupUI : MonoBehaviour
{
    public void Closed()
    {
        gameObject.SetActive(false);
    }
}
