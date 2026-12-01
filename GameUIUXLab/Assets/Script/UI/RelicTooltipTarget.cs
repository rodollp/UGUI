using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public sealed class RelicTooltipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private Action<RelicTooltipTarget, RelicData> showTooltip;
    private Action<RelicTooltipTarget> hideTooltip;
    private RelicData relic;
    private Image background;

    internal RectTransform Rect => (RectTransform)transform;

    private void Awake() => background = GetComponent<Image>();

    internal void Bind(Action<RelicTooltipTarget, RelicData> show, Action<RelicTooltipTarget> hide)
    {
        showTooltip = show;
        hideTooltip = hide;
    }

    internal void SetRelic(RelicData data)
    {
        if (relic == data) return;
        hideTooltip?.Invoke(this);
        relic = data;
    }

    internal void SetHighlighted(bool highlighted) => background.color = highlighted
        ? new Color(.24f, .33f, .35f) : Color.clear;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (relic != null) showTooltip?.Invoke(this, relic);
    }

    public void OnPointerExit(PointerEventData eventData) => hideTooltip?.Invoke(this);

    private void OnDisable() => hideTooltip?.Invoke(this);
}
