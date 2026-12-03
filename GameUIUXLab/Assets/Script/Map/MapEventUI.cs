using System.Collections;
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
    [SerializeField] private Image eventIllustration;
    [SerializeField] private Image shopIllustration;
    private ShopUI shopUI;
    private Button treasureChest;
    private Sprite closedChestSprite, openChestSprite;
    private Sprite defaultIllustration;
    private Image treasureRelicIcon;
    private RelicTooltipTarget treasureRelicTarget;
    private Coroutine chestAnimation;
    private RectTransform goldBurst;
    private Image[] coins;
    private TMP_Text goldGainText;
    private Texture2D coinTexture;
    private Sprite coinSprite;

    private void Awake()
    {
        defaultIllustration = eventIllustration != null ? eventIllustration.sprite : null;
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
    private void OnDisable()
    {
        adventure.OnEventChanged -= Refresh;
        if (chestAnimation != null) StopCoroutine(chestAnimation);
        ResetChestAnimation();
    }

    private void OnDestroy()
    {
        if (coinSprite != null) Destroy(coinSprite);
        if (coinTexture != null) Destroy(coinTexture);
    }

    private void Refresh()
    {
        MapEventData data = adventure.CurrentEvent;
        if (upgradePanel != null) upgradePanel.SetActive(adventure.IsChoosingUpgrade);
        shopUI.gameObject.SetActive(adventure.IsShopping);

        bool showChest = data != null && adventure.IsTreasureEvent;
        bool showEvent = data != null && !adventure.IsShopping && !adventure.IsChoosingUpgrade;
        titleText.gameObject.SetActive(showEvent);
        descriptionText.gameObject.SetActive(showEvent);
        statusText.gameObject.SetActive(showEvent);
        RefreshIllustrations(data, showEvent);
        if (adventure.IsShopping) shopUI.transform.SetAsLastSibling();
        if (showEvent) RefreshEventText(data);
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

    private void RefreshIllustrations(MapEventData data, bool showEvent)
    {
        if (eventIllustration != null)
        {
            eventIllustration.sprite = data != null && data.Illustration != null ? data.Illustration : defaultIllustration;
            eventIllustration.gameObject.SetActive(showEvent);
        }

        if (shopIllustration != null)
        {
            Sprite artwork = adventure.Run.Map?.ActiveNode?.Shop?.Illustration;
            if (artwork == null && data != null) artwork = data.Illustration;
            shopIllustration.sprite = artwork != null ? artwork : defaultIllustration;
            bool visible = adventure.IsShopping && shopIllustration.sprite != null;
            shopIllustration.gameObject.SetActive(visible);
            if (visible) shopIllustration.transform.SetAsLastSibling();
        }
    }

    private void BuildTreasureChest()
    {
        closedChestSprite = Resources.Load<Sprite>("TreasureChestClosed");
        openChestSprite = Resources.Load<Sprite>("TreasureChestOpen");
        treasureChest = CreateTreasureButton("TreasureChest", new Vector2(0, -72), new Vector2(368, 256));
        treasureChest.onClick.AddListener(OpenTreasureChest);
        treasureChest.gameObject.SetActive(false);

        Button relicButton = CreateTreasureButton("TreasureRelicIcon", new Vector2(0, -30), new Vector2(72, 72));
        relicButton.onClick.AddListener(() => adventure.TryClaimTreasureRelic());
        treasureRelicIcon = relicButton.image;
        treasureRelicTarget = new RelicOfferTooltip((RectTransform)transform, titleText).Attach(treasureRelicIcon);
        treasureRelicIcon.gameObject.SetActive(false);
    }

    private void OpenTreasureChest()
    {
        int previousGold = adventure.Run.Gold;
        if (!adventure.ChooseEvent(0) || !isActiveAndEnabled) return;

        int goldGained = adventure.Run.Gold - previousGold;
        chestAnimation = StartCoroutine(AnimateChestOpening(goldGained));
    }

    private IEnumerator AnimateChestOpening(int goldGained)
    {
        RectTransform chest = treasureChest.image.rectTransform;
        if (goldGained > 0)
        {
            if (goldBurst == null) BuildGoldBurst();
            goldBurst.anchoredPosition = chest.anchoredPosition + Vector2.up * 62;
            goldBurst.SetAsLastSibling();
            goldBurst.gameObject.SetActive(true);
            goldGainText.text = $"+{goldGained} 골드";
        }

        const float duration = 1.05f;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float pop = Mathf.Clamp01(elapsed / .32f);
            chest.localScale = Vector3.one * (1f + .12f * Mathf.Sin(pop * Mathf.PI));
            if (goldGained > 0)
            {
                for (int i = 0; i < coins.Length; i++)
                {
                    Image coin = coins[i];
                    float time = elapsed - i * .012f;
                    float drift = (i % 2 == 0 ? 1 : -1) * (95 + i * 23);
                    float lift = 410 + (i % 5) * 55;
                    float flight = Mathf.Max(0, time);
                    RectTransform rect = coin.rectTransform;
                    rect.anchoredPosition = new Vector2(drift * flight, lift * flight - 640 * flight * flight);
                    rect.localScale = new Vector3(.35f + .65f * Mathf.Abs(Mathf.Cos(flight * 11 + i)), 1, 1);
                    rect.localRotation = Quaternion.Euler(0, 0, drift * flight * .45f);
                    coin.color = new Color(1, 1, 1, time < 0 ? 0 : 1 - Mathf.InverseLerp(.58f, .89f, flight));
                }

                float progress = elapsed / duration;
                goldGainText.rectTransform.anchoredPosition = Vector2.up * Mathf.Lerp(46, 172, Mathf.Sqrt(progress));
                goldGainText.alpha = Mathf.Clamp01(elapsed / .12f) * (1 - Mathf.InverseLerp(.68f, 1, progress));
            }
            yield return null;
        }
        ResetChestAnimation();
    }

    private void ResetChestAnimation()
    {
        chestAnimation = null;
        if (treasureChest != null) treasureChest.transform.localScale = Vector3.one;
        if (goldBurst != null) goldBurst.gameObject.SetActive(false);
    }

    private void BuildGoldBurst()
    {
        const int textureSize = 24;
        coinTexture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);
        var pixels = new Color[textureSize * textureSize];
        for (int y = 0; y < textureSize; y++)
        {
            for (int x = 0; x < textureSize; x++)
            {
                Vector2 offset = new Vector2(x + .5f, y + .5f) - Vector2.one * (textureSize / 2f);
                float radius = offset.magnitude;
                Color color = new Color(.58f, .27f, .055f, Mathf.Clamp01(11.7f - radius));
                if (radius < 10)
                    color = radius > 8 ? new Color(1f, .86f, .38f) : new Color(.96f, .59f, .14f);
                if (Mathf.Abs(offset.x) < 1.5f && Mathf.Abs(offset.y) < 5f)
                    color = new Color(1f, .92f, .58f);
                pixels[y * textureSize + x] = color;
            }
        }
        coinTexture.SetPixels(pixels);
        coinTexture.Apply(false, true);
        coinSprite = Sprite.Create(coinTexture, new Rect(0, 0, textureSize, textureSize), Vector2.one * .5f);

        goldBurst = new GameObject("TreasureGoldBurst", typeof(RectTransform)).GetComponent<RectTransform>();
        goldBurst.SetParent(transform, false);
        goldBurst.anchorMin = goldBurst.anchorMax = treasureChest.image.rectTransform.anchorMin;
        coins = new Image[14];
        for (int i = 0; i < coins.Length; i++)
        {
            Image coin = new GameObject("Coin", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            coin.rectTransform.SetParent(goldBurst, false);
            coin.rectTransform.sizeDelta = Vector2.one * (18 + i % 4 * 3);
            coin.sprite = coinSprite;
            coin.raycastTarget = false;
            coins[i] = coin;
        }

        goldGainText = new GameObject("GoldGain", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        goldGainText.rectTransform.SetParent(goldBurst, false);
        goldGainText.rectTransform.sizeDelta = new Vector2(360, 56);
        goldGainText.font = titleText.font;
        goldGainText.fontSharedMaterial = titleText.fontSharedMaterial;
        goldGainText.fontSize = 38;
        goldGainText.alignment = TextAlignmentOptions.Center;
        goldGainText.color = new Color(1, .85f, .42f);
        goldGainText.raycastTarget = false;
    }

    private Button CreateTreasureButton(string name, Vector2 position, Vector2 size)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.preserveAspect = true;
        RectTransform rect = image.rectTransform;
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.30f, .53f);
        rect.pivot = new Vector2(.5f, .5f);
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
                + (choice.GoldCost > 0 ? $"  <color=#DFC17D>[골드 {choice.GoldCost}]</color>" : "")
                + (choice.HealthCost > 0 ? $"  <color=#FF9B88>[체력 {choice.HealthCost}]</color>" : "");
            if (choice.UpgradeCard && !adventure.HasUpgradeableCards)
                label.text += "  [강화할 카드 없음]";
        }
    }
}

