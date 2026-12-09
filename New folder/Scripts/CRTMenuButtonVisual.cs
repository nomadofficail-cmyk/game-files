using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Small visual state component for mouse and keyboard focus.</summary>
public class CRTMenuButtonVisual : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    private Image background;
    private Image accent;
    private Text label;
    private Color normalBackground;
    private Color highlightedBackground;
    private Color normalLabel;
    private Color highlightedLabel;
    private bool pointerOver;
    private bool selected;

    public void Setup(Image buttonBackground, Image leftAccent, Text buttonLabel,
        Color backgroundColor, Color hoverBackground, Color labelColor, Color hoverLabel)
    {
        background = buttonBackground;
        accent = leftAccent;
        label = buttonLabel;
        normalBackground = backgroundColor;
        highlightedBackground = hoverBackground;
        normalLabel = labelColor;
        highlightedLabel = hoverLabel;
        Refresh();
    }

    public void OnPointerEnter(PointerEventData eventData) { pointerOver = true; Refresh(); }
    public void OnPointerExit(PointerEventData eventData) { pointerOver = false; Refresh(); }
    public void OnSelect(BaseEventData eventData) { selected = true; Refresh(); }
    public void OnDeselect(BaseEventData eventData) { selected = false; Refresh(); }

    private void Refresh()
    {
        bool active = pointerOver || selected;
        if (background != null) background.color = active ? highlightedBackground : normalBackground;
        if (label != null) label.color = active ? highlightedLabel : normalLabel;
        if (accent != null) accent.color = active
            ? new Color(0.55f, 1f, 0.66f, 1f)
            : new Color(0.19f, 0.65f, 0.34f, 0.72f);
    }
}
