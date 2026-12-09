using UnityEngine;
using UnityEngine.InputSystem;

public class MenuSummoner : MonoBehaviour
{
    [SerializeField] private InputActionProperty toggleAction;
    [SerializeField] private GameObject menuRoot;
    [SerializeField] private bool startHidden;

    private void Awake()
    {
        if(menuRoot != null)
        {
            menuRoot.SetActive(!startHidden);
        }
    }

    private void OnEnable()
    {
        if (toggleAction.action == null)
            return;

        toggleAction.action.Enable();
        toggleAction.action.performed += OnTogglePressed;
        
    }
    private void OnDisable()
    {
        if (toggleAction.action == null)
            return;

        toggleAction.action.performed -= OnTogglePressed;
        toggleAction.action.Disable();
    }

    private void OnTogglePressed(InputAction.CallbackContext context)
    {
        // 메뉴 키고 끄는거
        ToggleMenu();
    }

    public void ToggleMenu()
    {
        if (menuRoot == null)
            return;

        bool show = !menuRoot.activeSelf;
        
        if (show)
            UIManager.Instance.PlaceInFrontOfUser(menuRoot);
        menuRoot.SetActive(show);
    }
}
