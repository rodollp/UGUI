using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class RelicOfferTooltip
{
    private const float Padding = 14;
    private const float DescriptionTop = 40;
    private readonly RectTransform root;
    private readonly RectTransform panel;
    private readonly TMP_Text title;
    private readonly TMP_Text description;
    private RelicTooltipTarget hovered;

    public RelicOfferTooltip(RectTransform root, TMP_Text fontTemplate)
    {
        this.root = root;
        var background = new GameObject("RelicOfferTooltip", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        background.color = new Color(.08f, .14f, .17f, .98f);
        background.raycastTarget = false;
        panel = background.rectTransform;
        panel.SetParent(root, false);
        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.up;
        title = CreateLabel("Title", fontTemplate, 21, new Color(.91f, .65f, .37f));
        description = CreateLabel("Description", fontTemplate, 19, new Color(.98f, .92f, .81f));
        panel.gameObject.SetActive(false);
    }

    internal static Image AddIcon(Transform parent, float size, float centerX)
    {
        var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        icon.rectTransform.SetParent(parent, false);
        icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(.5f, .5f);
        icon.rectTransform.anchoredPosition = new Vector2(centerX, 0);
        icon.rectTransform.sizeDelta = new Vector2(size, size);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        return icon;
    }

    internal static void SetIcon(Image icon, RelicData relic)
    {
        icon.sprite = relic != null ? relic.Icon : null;
        icon.color = icon.sprite != null ? Color.white : DungeonUiPalette.Copper;
        icon.enabled = relic != null;
    }

    public RelicTooltipTarget Attach(Image image)
    {
        var target = image.gameObject.AddComponent<RelicTooltipTarget>();
        target.Bind(Show, Hide);
        return target;
    }

    private void Show(RelicTooltipTarget target, RelicData relic)
    {
        hovered = target;
        Rect bounds = root.rect;
        float width = Mathf.Min(360, bounds.width);
        if (width <= Padding * 2) return;

        title.text = relic.DisplayName;
        description.text = relic.GetEffectDescription();
        float textWidth = width - Padding * 2;
        float textHeight = Mathf.Ceil(description.GetPreferredValues(description.text, textWidth, Mathf.Infinity).y);
        float height = DescriptionTop + textHeight + Padding;
        title.rectTransform.anchoredPosition = new Vector2(Padding, -10);
        title.rectTransform.sizeDelta = new Vector2(textWidth, 26);
        description.rectTransform.anchoredPosition = new Vector2(Padding, -DescriptionTop);
        description.rectTransform.sizeDelta = new Vector2(textWidth, textHeight);
        panel.sizeDelta = new Vector2(width, height);

        RectTransform item = target.Rect;
        Vector3 top = root.InverseTransformPoint(item.TransformPoint(new Vector2(item.rect.center.x, item.rect.yMax)));
        Vector3 bottom = root.InverseTransformPoint(item.TransformPoint(new Vector2(item.rect.center.x, item.rect.yMin)));
        const float gap = 8;
        float above = top.y + gap + height;
        float y = above <= bounds.yMax ? above : Mathf.Max(bounds.yMin + height, bottom.y - gap);
        float x = Mathf.Clamp(top.x - width * .5f, bounds.xMin, bounds.xMax - width);
        panel.anchoredPosition = new Vector2(x - bounds.xMin, Mathf.Min(y, bounds.yMax) - bounds.yMax);
        panel.SetAsLastSibling();
        panel.gameObject.SetActive(true);
    }

    public void Hide()
    {
        hovered = null;
        panel.gameObject.SetActive(false);
    }

    private void Hide(RelicTooltipTarget target)
    {
        if (hovered == target) Hide();
    }

    private TMP_Text CreateLabel(string name, TMP_Text template, float size, Color color)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        label.rectTransform.SetParent(panel, false);
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = Vector2.up;
        label.font = template.font;
        label.fontSharedMaterial = template.fontSharedMaterial;
        label.fontSize = size;
        label.color = color;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.richText = false;
        label.raycastTarget = false;
        return label;
    }
}
