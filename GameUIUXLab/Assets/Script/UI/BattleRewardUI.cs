using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BattleRewardUI : MonoBehaviour
{
    [SerializeField] private BattleManager battleManager;
    [SerializeField] private RunManager runManager;
    [SerializeField] private GameObject choicesRoot;
    [SerializeField] private CardUI[] rewardCards;
    [SerializeField] private TMP_Text goldText;
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button retryButton;
    private BattleRewardOffer activeOffer, displayedOffer;
    private RectTransform summary;
    private GameObject backdrop;
    private Image relicIcon;
    private RelicTooltipTarget relicRewardTooltip;
    private Button goldRewardButton, relicRewardButton, cardRewardButton, backButton;
    private GameObject resultHeading;
    private Transform titleButton;
    private bool cardChoicesOpen;

    private void Awake()
    {
        resultHeading = transform.Find("BattleResultText")?.gameObject;
        titleButton = transform.Find("TitleButton");
        BuildRewardSummary();
        if (continueButton != null) continueButton.onClick.AddListener(Continue);
        foreach (CardUI card in rewardCards)
        {
            card.SetRewardMode();
            card.OnCardClicked += HandleChoice;
        }
    }

    private void OnEnable()
    {
        battleManager.OnBattleChanged += Refresh;
        Refresh();
    }

    private void OnDisable() => battleManager.OnBattleChanged -= Refresh;

    private void OnDestroy()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(Continue);
        if (rewardCards == null) return;
        foreach (CardUI card in rewardCards)
            if (card != null) card.OnCardClicked -= HandleChoice;
    }

    private void HandleChoice(CardUI card)
    {
        if (cardChoicesOpen && choicesRoot.activeInHierarchy)
            battleManager.TrySelectRewardCard(Array.IndexOf(rewardCards, card));
    }

    public void Continue()
    {
        if (!TryBackToSummary()) battleManager.ContinueAfterRewards();
    }

    public bool TryBackToSummary()
    {
        if (!cardChoicesOpen) return false;
        SetCardChoicesOpen(false);
        return true;
    }

    private void SetCardChoicesOpen(bool open)
    {
        cardChoicesOpen = open && battleManager.State == BattleState.Victory
            && battleManager.HasPendingCardReward;
        Refresh();
    }

    private void Refresh()
    {
        BattleRewardOffer offer = battleManager.RewardOffer;
        bool won = battleManager.State == BattleState.Victory && offer != null;
        bool pending = won && battleManager.HasPendingCardReward;
        if (!ReferenceEquals(activeOffer, offer))
        {
            activeOffer = offer;
            displayedOffer = null;
            cardChoicesOpen = false;
        }
        if (!pending) cardChoicesOpen = false;

        bool lost = battleManager.State == BattleState.Defeat;
        if (titleButton != null) titleButton.gameObject.SetActive(lost);
        if (retryButton != null) retryButton.gameObject.SetActive(lost);
        backdrop.SetActive(won);
        summary.gameObject.SetActive(won && !cardChoicesOpen);
        choicesRoot.SetActive(cardChoicesOpen);
        if (resultHeading != null) resultHeading.SetActive(!cardChoicesOpen);
        promptText.gameObject.SetActive(cardChoicesOpen);
        backButton.gameObject.SetActive(cardChoicesOpen);
        if (continueButton != null) continueButton.interactable = !cardChoicesOpen;
        if (!won) return;

        goldRewardButton.gameObject.SetActive(battleManager.HasPendingGoldReward);
        goldText.text = $"골드 {offer.Gold}";
        bool relicPending = battleManager.HasPendingRelicReward;
        RelicData relic = relicPending ? offer.Relic : null;
        RelicOfferTooltip.SetIcon(relicIcon, relic);
        relicRewardTooltip.SetRelic(relic);
        relicRewardButton.gameObject.SetActive(relicPending);
        cardRewardButton.gameObject.SetActive(pending);

        if (!cardChoicesOpen || ReferenceEquals(displayedOffer, offer)) return;
        displayedOffer = offer;
        for (int i = 0; i < rewardCards.Length; i++)
        {
            rewardCards[i].gameObject.SetActive(true);
            rewardCards[i].SetCard(new CardInstance(offer.Choices[i]));
        }
    }

    private void BuildRewardSummary()
    {
        var shade = new GameObject("RewardBackdrop", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        shade.transform.SetParent(transform, false);
        shade.transform.SetAsFirstSibling();
        Stretch(shade.rectTransform, 0);
        shade.color = DungeonUiPalette.Shade;
        shade.raycastTarget = false;
        backdrop = shade.gameObject;

        summary = new GameObject("RewardSummary", typeof(RectTransform), typeof(Image),
            typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
        summary.SetParent(transform, false);
        summary.anchorMin = summary.anchorMax = new Vector2(.5f, .5f);
        summary.anchoredPosition = new Vector2(0, 44);
        summary.sizeDelta = new Vector2(500, 0);
        var background = summary.GetComponent<Image>();
        background.color = DungeonUiPalette.Panel;
        background.raycastTarget = false;
        var border = summary.gameObject.AddComponent<Outline>();
        border.effectColor = DungeonUiPalette.Copper;
        border.effectDistance = new Vector2(2, -2);
        var layout = summary.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(22, 22, 18, 22);
        layout.spacing = 10;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        summary.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var title = AddLabel(summary, "Heading", "보상", 36);
        title.color = DungeonUiPalette.Copper;
        title.alignment = TextAlignmentOptions.Center;
        SetRowHeight(title, 56);
        var divider = new GameObject("Divider", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        divider.transform.SetParent(summary, false);
        divider.color = DungeonUiPalette.Copper;
        divider.raycastTarget = false;
        divider.gameObject.AddComponent<LayoutElement>().preferredHeight = 2;

        goldRewardButton = AddRewardRow("GoldRow", goldText, new Color(.95f, .72f, .32f),
            () => battleManager.TryClaimGoldReward());
        relicRewardButton = AddButton(summary, "RewardRelic", null, () => battleManager.TryClaimRelicReward());
        relicRewardButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 68;
        relicIcon = RelicOfferTooltip.AddIcon(relicRewardButton.transform, 56, 0);
        relicRewardTooltip = new RelicOfferTooltip((RectTransform)transform, goldText).Attach(relicRewardButton.image);
        cardRewardButton = AddButton(summary, "OpenCardReward", "카드 보상   ›", () => SetCardChoicesOpen(true));
        cardRewardButton.image.color = DungeonUiPalette.Button;
        cardRewardButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 54;

        if (continueButton != null)
        {
            var next = (RectTransform)continueButton.transform;
            next.anchorMin = next.anchorMax = new Vector2(1, .5f);
            next.anchoredPosition = new Vector2(-195, -170);
            next.sizeDelta = new Vector2(230, 66);
            if (continueButton.image != null) continueButton.image.color = DungeonUiPalette.Primary;
            var nextLabel = continueButton.GetComponentInChildren<TMP_Text>(true);
            if (nextLabel != null) nextLabel.fontSize = 36;
        }

        promptText.text = "카드 한 장을 선택하세요";
        backButton = AddButton(transform, "BackToRewards", "보상 목록으로 (ESC)", () => TryBackToSummary());
        var backRect = (RectTransform)backButton.transform;
        backRect.anchorMin = backRect.anchorMax = new Vector2(.5f, 0);
        backRect.anchoredPosition = new Vector2(0, 76);
        backRect.sizeDelta = new Vector2(280, 52);
    }

    private Button AddRewardRow(string name, TMP_Text label, Color accent, UnityEngine.Events.UnityAction click)
    {
        var row = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement)).GetComponent<Image>();
        row.transform.SetParent(summary, false);
        row.color = DungeonUiPalette.Button;
        row.GetComponent<LayoutElement>().preferredHeight = 53;
        label.rectTransform.SetParent(row.transform, false);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        Stretch(label.rectTransform, 40);

        var marker = new GameObject("Marker", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        marker.transform.SetParent(row.transform, false);
        marker.rectTransform.anchorMin = marker.rectTransform.anchorMax = new Vector2(0, .5f);
        marker.rectTransform.anchoredPosition = new Vector2(21, 0);
        marker.rectTransform.sizeDelta = new Vector2(10, 10);
        marker.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        marker.color = accent;
        marker.raycastTarget = false;

        label.raycastTarget = false;
        Button button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = row;
        button.onClick.AddListener(click);
        return button;
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, 0);
        rect.offsetMax = Vector2.zero;
    }

    private static void SetRowHeight(TMP_Text label, float height) =>
        label.gameObject.AddComponent<LayoutElement>().preferredHeight = height;

    private TMP_Text AddLabel(Transform parent, string name, string caption, float size)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        label.rectTransform.SetParent(parent, false);
        label.font = goldText.font;
        label.fontSharedMaterial = goldText.fontSharedMaterial;
        label.color = DungeonUiPalette.Ivory;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
        label.richText = false;
        label.text = caption;
        return label;
    }

    private Button AddButton(Transform parent, string name, string caption, UnityEngine.Events.UnityAction click)
    {
        var button = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
        button.transform.SetParent(parent, false);
        var image = button.GetComponent<Image>();
        image.color = DungeonUiPalette.Button;
        button.targetGraphic = image;
        button.onClick.AddListener(click);
        if (caption == null) return button;
        var label = AddLabel(button.transform, "Label", caption, 26);
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        return button;
    }
}

