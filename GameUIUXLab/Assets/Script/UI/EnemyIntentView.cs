using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class EnemyIntentView
{
    private const float BadgeWidth = 192;
    private const float BadgeHeight = 28;
    private const float DebuffRowHeight = 30;
    private static readonly Color32 AttackIconColor = new(255, 96, 92, 255);
    private static readonly Color32 AttackDamageColor = new(255, 241, 221, 255);
    private static readonly Color32 NameColor = new(232, 221, 202, 255);
    private static readonly Color32 TextOutlineColor = new(26, 17, 16, 255);

    private readonly RectTransform parent;
    private readonly RectTransform badge;
    private readonly EnemyIntentIcon icon;
    private readonly TMP_Text enemyName;
    private readonly TMP_Text actionText;
    private readonly TMP_Text activeDebuffs;
    private Enemy enemy;
    private RectTransform healthBar;
    private Vector3 intentAnchor;
    private (EnemyActionType Type, DebuffType Debuff, int Amount, int Hits)? displayedAction;
    private (int Vulnerable, int Weak, int Frail) displayedDebuffs;
    private bool HasIntent => enemy != null && enemy.Status != null && !enemy.Status.IsDead && enemy.Intent != null;

    public EnemyIntentView(RectTransform parent, TMP_Text fontTemplate)
    {
        this.parent = parent;
        badge = new GameObject("EnemyIntent", typeof(RectTransform)).GetComponent<RectTransform>();
        badge.SetParent(parent, false);
        badge.anchorMin = badge.anchorMax = parent.pivot;
        badge.pivot = new Vector2(.5f, 0);
        badge.sizeDelta = new Vector2(BadgeWidth, BadgeHeight);
        icon = Add<EnemyIntentIcon>("ActionIcon", Vector2.zero, new Vector2(24, 24));
        actionText = Label("Action", fontTemplate, 20, Vector2.zero, new Vector2(156, 26));
        actionText.alignment = TextAlignmentOptions.MidlineLeft;
        ApplyOutline(actionText);
        enemyName = Label("EnemyName", fontTemplate, 15, Vector2.zero, new Vector2(144, 18));
        RectTransform nameRect = enemyName.rectTransform;
        nameRect.SetParent(parent, false);
        nameRect.anchorMin = nameRect.anchorMax = parent.pivot;
        nameRect.pivot = new Vector2(.5f, 0);
        enemyName.color = NameColor;
        ApplyOutline(enemyName);
        activeDebuffs = Label("ActiveDebuffs", fontTemplate, 16, new Vector2(0, -43), new Vector2(192, 30));
        activeDebuffs.color = new Color(1f, .80f, .53f);
        activeDebuffs.textWrappingMode = TextWrappingModes.Normal;
        activeDebuffs.gameObject.SetActive(false);
        Hide();
    }

    public void Refresh(Enemy target, PlayerStatus player)
    {
        Bind(target);
        if (!HasIntent)
        {
            Hide();
            return;
        }

        string name = enemy.Data.EnemyName;
        if (enemyName.text != name) enemyName.text = name;
        RefreshDebuffs(enemy.Status);
        RefreshAction(enemy.Intent, enemy.Status, player);
    }

    public void Clear()
    {
        Bind(null);
        Hide();
    }

    private void Bind(Enemy target)
    {
        if (ReferenceEquals(enemy, target)) return;
        if (enemy != null) enemy.SetHealthBarDebuffVisibility(true);
        enemy = target;
        if (enemy != null) enemy.SetHealthBarDebuffVisibility(false);
        healthBar = enemy != null ? enemy.HealthBarRect : null;
        if (enemy == null) return;

        // Capture the resting sprite position so actions do not move the intent label.
        Renderer model = enemy.GetComponentInChildren<SpriteRenderer>();
        if (model == null) model = enemy.GetComponentInChildren<MeshRenderer>();
        Vector3 top = enemy.transform.position + Vector3.up;
        if (model != null)
        {
            Bounds bounds = model.bounds;
            top.y = bounds.max.y;
        }
        intentAnchor = enemy.transform.InverseTransformPoint(top);
    }

    private void RefreshAction(EnemyAction action, EnemyStatus status, PlayerStatus player)
    {
        var next = (
            action.Type,
            Debuff: action.Type == EnemyActionType.Debuff ? action.Debuff : default,
            Amount: action.Type switch
            {
                EnemyActionType.Attack => status.CalculateAttackDamage(action.Amount, player),
                EnemyActionType.Debuff => action.DebuffTurns,
                _ => action.Amount
            },
            Hits: action.Type == EnemyActionType.Attack ? Mathf.Max(1, action.Hits) : 1);
        if (displayedAction == next) return;
        displayedAction = next;

        (string label, Color accent) = next.Type switch
        {
            EnemyActionType.Block => ($"방어 {next.Amount}", new Color(.51f, .83f, 1f)),
            EnemyActionType.Strength => ($"힘 +{next.Amount}", new Color(1f, .83f, .43f)),
            EnemyActionType.Debuff => ($"{DebuffNames.Get(next.Debuff)} {next.Amount}턴 부여", new Color(.86f, .69f, 1f)),
            _ => (next.Hits > 1 ? $"{next.Amount} × {next.Hits}" : $"{next.Amount}", (Color)AttackIconColor)
        };
        actionText.text = label;
        icon.color = accent;
        actionText.color = next.Type == EnemyActionType.Attack ? (Color)AttackDamageColor : accent;
        icon.SetKind(next.Type);

        const float iconWidth = 24;
        const float gap = 4;
        float textWidth = Mathf.Clamp(actionText.GetPreferredValues(label).x + 3, 16, 156);
        float left = -(iconWidth + gap + textWidth) * .5f;
        icon.rectTransform.anchoredPosition = new Vector2(left + iconWidth * .5f, -14);
        actionText.rectTransform.sizeDelta = new Vector2(textWidth, 26);
        actionText.rectTransform.anchoredPosition = new Vector2(left + iconWidth + gap + textWidth * .5f, -14);
    }

    private void RefreshDebuffs(EnemyStatus status)
    {
        var durations = (status.VulnerableTurns, status.WeakTurns, status.FrailTurns);
        if (displayedDebuffs == durations) return;
        displayedDebuffs = durations;
        activeDebuffs.text = status.GetDebuffDescription(includeTurnUnit: true);
        bool visible = activeDebuffs.text.Length > 0;
        badge.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, BadgeHeight + (visible ? DebuffRowHeight : 0));
        activeDebuffs.gameObject.SetActive(visible);
    }

    public void FollowEnemy(Camera battleCamera, Camera uiCamera)
    {
        if (!HasIntent || !enemy.gameObject.activeInHierarchy)
        {
            Hide();
            return;
        }

        Vector3 head = enemy.transform.TransformPoint(intentAnchor);
        bool showIntent = TryProject(head, battleCamera, uiCamera, out Vector2 intentPoint);
        if (showIntent)
        {
            Rect area = parent.rect;
            float width = activeDebuffs.gameObject.activeSelf ? BadgeWidth : actionText.rectTransform.rect.width + 28;
            float horizontalRoom = Mathf.Max(0, (area.width - width) * .5f - 6);
            intentPoint.x = Mathf.Clamp(intentPoint.x, area.center.x - horizontalRoom, area.center.x + horizontalRoom);
            intentPoint.y += 6;
            if (badge.anchoredPosition != intentPoint) badge.anchoredPosition = intentPoint;
        }
        if (badge.gameObject.activeSelf != showIntent) badge.gameObject.SetActive(showIntent);

        bool showName = false;
        if (healthBar != null && healthBar.gameObject.activeInHierarchy)
        {
            Rect rect = healthBar.rect;
            Vector3 barTop = healthBar.TransformPoint(new Vector3(rect.center.x, rect.yMax));
            showName = TryProject(barTop, battleCamera, uiCamera, out Vector2 namePoint);
            if (showName)
            {
                namePoint.y += 2;
                if (enemyName.rectTransform.anchoredPosition != namePoint)
                    enemyName.rectTransform.anchoredPosition = namePoint;
            }
        }
        if (enemyName.gameObject.activeSelf != showName) enemyName.gameObject.SetActive(showName);
    }

    private bool TryProject(Vector3 worldPoint, Camera battleCamera, Camera uiCamera, out Vector2 point)
    {
        Vector3 screenPoint = battleCamera.WorldToScreenPoint(worldPoint);
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPoint, uiCamera, out point)
            && screenPoint.z > 0 && parent.rect.Contains(point);
    }

    public void Hide()
    {
        if (badge.gameObject.activeSelf) badge.gameObject.SetActive(false);
        if (enemyName.gameObject.activeSelf) enemyName.gameObject.SetActive(false);
    }

    private T Add<T>(string name, Vector2 position, Vector2 size) where T : Graphic
    {
        var graphic = new GameObject(name, typeof(RectTransform), typeof(T)).GetComponent<T>();
        var rect = graphic.rectTransform;
        rect.SetParent(badge, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        graphic.raycastTarget = false;
        return graphic;
    }

    private static void ApplyOutline(TMP_Text text)
    {
        text.outlineColor = TextOutlineColor;
        text.outlineWidth = .16f;
        text.extraPadding = true;
    }

    private TMP_Text Label(string name, TMP_Text fontTemplate, float fontSize, Vector2 position, Vector2 size)
    {
        var text = Add<TextMeshProUGUI>(name, position, size);
        if (fontTemplate != null)
        {
            text.font = fontTemplate.font;
            text.fontSharedMaterial = fontTemplate.fontSharedMaterial;
        }
        text.enableAutoSizing = true;
        text.fontSize = text.fontSizeMax = fontSize;
        text.fontSizeMin = 12;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }
}
