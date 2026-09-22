using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ResourceStatusPopupUI : PopupUI
{
    [SerializeField] GameObject[] OreInfo;
    [SerializeField] TextMeshProUGUI[] OreText;
    [SerializeField] TextMeshProUGUI MoneyText;
    [SerializeField] Button button;

    private ResourceStatusPresenter presenter;

    private void Awake()
    {
        presenter = new ResourceStatusPresenter(GameManager.Instance.Inventory, this);
    }

    private void OnEnable() => presenter.Enable();
    private void OnDisable() => presenter.Disable();

    private void Start()
    {
        button.onClick.AddListener(Closed);
    }

    public void SetOreCount(OreType type, int count) =>
        OreText[(int)type].text = count.ToString();
}
