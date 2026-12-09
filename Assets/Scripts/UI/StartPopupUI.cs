using UnityEngine;
using UnityEngine.UI;

public class StartPopupUI : PopupUI
{
    [SerializeField] Button button;

    private void Start()
    {
        button.onClick.AddListener(Closed);
        UIManager.Instance.PlaceInFrontOfUser(gameObject);
    }



}
