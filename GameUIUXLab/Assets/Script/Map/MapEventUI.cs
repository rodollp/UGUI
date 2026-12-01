using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MapEventUI : MonoBehaviour
{
    [SerializeField] private AdventureController adventure;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button[] choiceButtons;
    [SerializeField] private Button continueButton;
    [SerializeField] private GameObject upgradePanel;
    private ShopUI shopUI;
    private Button treasureChest;
    private Sprite closedChestSprite, openChestSprite;
    private Image treasureRelicIcon;
    private RelicTooltipTarget treasureRelicTarget;

    private void Awake()
    {
        var shopRoot = new GameObject("ShopPanel", typeof(RectTransform));
        shopRoot.transform.SetParent(transform, false);
        shopRoot.SetActive(false);
        shopUI = shopRoot.AddComponent<ShopUI>();
        shopUI.Initialize(adventure, upgradePanel.GetComponentsInChildren<CardUI>(true)[0], titleText);
        for (int i = 0; i < choiceButtons.Length; i++)
        {
            int index = i;
            choiceButtons[i].onClick.AddListener(() => adventure.ChooseEvent(index));
        }
        continueButton.onClick.AddListener(adventure.ReturnFromEvent);
        BuildTreasureChest();
    }
    private void OnEnable() { adventure.OnEventChanged += Refresh; Refresh(); }
    private void OnDisable() => adventure.OnEventChanged -= Refresh;

    private void Refresh()
    {
        MapEventData data = adventure.CurrentEvent;
        if (upgradePanel != null) upgradePanel.SetActive(adventure.IsChoosingUpgrade);
        shopUI.gameObject.SetActive(adventure.IsShopping);
        if (adventure.IsShopping) shopUI.transform.SetAsLastSibling();

        bool showChest = data != null && adventure.IsTreasureEvent;
        titleText.gameObject.SetActive(!showChest);
        descriptionText.gameObject.SetActive(!showChest);
        statusText.gameObject.SetActive(!showChest);
        if (data != null && !showChest) RefreshEventText(data);
        bool showChoices = data != null && !adventure.EventResolved
            && !adventure.IsChoosingUpgrade && !adventure.IsShopping;
        RefreshChoices(showChoices && !showChest ? data.Choices : null);
        treasureChest.gameObject.SetActive(showChest);
        treasureChest.image.sprite = adventure.EventResolved ? openChestSprite : closedChestSprite;
        treasureChest.interactable = showChest && adventure.CanChooseEvent(0);
        continueButton.gameObject.SetActive(adventure.EventResolved);
        RelicData relic = adventure.PendingTreasureRelic;
        treasureRelicTarget.SetRelic(relic);
        treasureRelicIcon.sprite = relic != null ? relic.Icon : null;
        treasureRelicIcon.color = treasureRelicIcon.sprite != null ? Color.white : new Color(.91f, .65f, .37f);
        treasureRelicIcon.gameObject.SetActive(relic != null);
    }

    private void BuildTreasureChest()
    {
        closedChestSprite = Resources.Load<Sprite>("TreasureChestClosed");
        openChestSprite = Resources.Load<Sprite>("TreasureChestOpen");
        treasureChest = CreateTreasureButton("TreasureChest", new Vector2(0, -140), new Vector2(230, 160));
        treasureChest.onClick.AddListener(() => adventure.ChooseEvent(0));
        treasureChest.gameObject.SetActive(false);

        Button relicButton = CreateTreasureButton("TreasureRelicIcon", new Vector2(0, -116), new Vector2(72, 72));
        relicButton.onClick.AddListener(() => adventure.TryClaimTreasureRelic());
        treasureRelicIcon = relicButton.image;
        treasureRelicTarget = new RelicOfferTooltip((RectTransform)transform, titleText).Attach(treasureRelicIcon);
        treasureRelicIcon.gameObject.SetActive(false);
    }

    private Button CreateTreasureButton(string name, Vector2 position, Vector2 size)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.preserveAspect = true;
        RectTransform rect = image.rectTransform;
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.disabledColor = Color.white;
        button.colors = colors;
        return button;
    }

    private void RefreshEventText(MapEventData data)
    {
        RunManager run = adventure.Run;
        titleText.text = data.Title;
        descriptionText.text = adventure.EventResolved ? adventure.EventResult : data.Description;
        statusText.text = $"체력 {run.PlayerStatus.CurrentHp}/{run.PlayerStatus.MaxHp}  ·  골드 {run.Gold}  ·  덱 {run.MasterDeck.Cards.Count}장";
    }

    private void RefreshChoices(MapEventChoice[] choices)
    {
        for (int i = 0; i < choiceButtons.Length; i++)
        {
            Button button = choiceButtons[i];
            bool visible = choices != null && i < choices.Length && !adventure.Run.OwnsRelic(choices[i].Relic);
            button.gameObject.SetActive(visible);
            if (!visible) continue;

            MapEventChoice choice = choices[i];
            button.interactable = adventure.CanChooseEvent(i);
            TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
            label.text = choice.Label
                + (choice.GoldCost > 0 ? $"  [골드 {choice.GoldCost}]" : "")
                + (choice.HealthCost > 0 ? $"  [체력 {choice.HealthCost}]" : "");
            if (choice.UpgradeCard && !adventure.HasUpgradeableCards)
                label.text += "  [강화할 카드 없음]";
        }
    }
}

