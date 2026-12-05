using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HealthBarUI : MonoBehaviour
{
    [SerializeField] private Image hpFill;
    [SerializeField] private TextMeshProUGUI hpText;

    [SerializeField] private GameObject blockGroup;
    [SerializeField] private TextMeshProUGUI blockText;

    [SerializeField] private TextMeshProUGUI debuffText;
    private CreatureStatus status;
    private bool showDebuffs = true;
    private PlayerBuffView playerBuffs;
    private (int Current, int Max)? displayedHealth;
    private int? displayedBlock;
    private (int Vulnerable, int Weak, int Frail)? displayedDebuffs;

    public void Initialize(CreatureStatus targetStatus)
    {
        if (status != null)
            status.OnStatusChanged -= RefreshUI;

        status = targetStatus;
        displayedHealth = null;
        displayedBlock = null;
        displayedDebuffs = null;
        EnsureDebuffText();
        if (status is PlayerStatus && hpText != null)
            playerBuffs ??= new PlayerBuffView(hpText, debuffText.rectTransform);

        if (status != null)
        {
            status.OnStatusChanged += RefreshUI;
            RefreshUI();
        }
        else
        {
            playerBuffs?.Refresh(null);
        }
    }

    private void RefreshUI()
    {
        if (status == null)
            return;

        RefreshDebuffs();
        playerBuffs?.Refresh(status as PlayerStatus);

        var health = (Current: status.CurrentHp, Max: status.MaxHp);
        if (displayedHealth != health)
        {
            displayedHealth = health;
            hpFill.fillAmount = health.Max > 0 ? (float)health.Current / health.Max : 0f;
            hpText.text = $"{health.Current} / {health.Max}";
        }

        int block = status.CurrentBlock;
        if (displayedBlock != block)
        {
            displayedBlock = block;
            bool hasBlock = block > 0;
            if (blockGroup.activeSelf != hasBlock) blockGroup.SetActive(hasBlock);
            if (hasBlock) blockText.text = block.ToString();
        }
    }

    internal void SetDebuffVisibility(bool visible)
    {
        if (showDebuffs == visible) return;
        showDebuffs = visible;
        RefreshDebuffs();
    }

    private void RefreshDebuffs()
    {
        if (debuffText == null) return;
        if (showDebuffs)
        {
            var debuffs = (status?.VulnerableTurns ?? 0, status?.WeakTurns ?? 0, status?.FrailTurns ?? 0);
            if (displayedDebuffs != debuffs)
            {
                displayedDebuffs = debuffs;
                debuffText.text = status?.GetDebuffDescription(includeTurnUnit: true) ?? string.Empty;
            }
        }
        bool visible = showDebuffs && debuffText.text.Length > 0;
        if (debuffText.gameObject.activeSelf != visible) debuffText.gameObject.SetActive(visible);
    }

    private void EnsureDebuffText()
    {
        if (debuffText != null || hpText == null) return;
        debuffText = Instantiate(hpText, hpText.transform.parent);
        debuffText.name = "DebuffText";
        RectTransform rect = debuffText.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0);
        rect.pivot = new Vector2(0.5f, 1);
        rect.anchoredPosition = new Vector2(0, -5);
        rect.sizeDelta = new Vector2(240, 55);
        debuffText.fontSize = 17;
        debuffText.enableAutoSizing = true;
        debuffText.fontSizeMin = 12;
        debuffText.fontSizeMax = 17;
        debuffText.alignment = TextAlignmentOptions.Top;
        debuffText.color = new Color(1, 0.72f, 0.35f);
        debuffText.raycastTarget = false;
    }

    private void OnDestroy()
    {
        if (status != null)
            status.OnStatusChanged -= RefreshUI;
    }
}
