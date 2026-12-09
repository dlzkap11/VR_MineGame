using UnityEngine;

public class ResourceStatusPresenter
{
    private readonly ResourceInventory model;
    private readonly ResourceStatusPopupUI view;

    public ResourceStatusPresenter(ResourceInventory model, ResourceStatusPopupUI view)
    {
        this.model = model;
        this.view = view;
    }

    public void Enable()
    {
        model.OnOreChanged += view.SetOreCount;
        Refresh();                  
    }

    public void Disable() => model.OnOreChanged -= view.SetOreCount;

    private void Refresh()
    {
        foreach (OreType type in System.Enum.GetValues(typeof(OreType)))
            view.SetOreCount(type, model.GetCount(type));
    }
}
