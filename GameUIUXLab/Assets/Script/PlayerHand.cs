using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayerHand : MonoBehaviour
{
    [Header("Card Pool")]
    [SerializeField] private CardUI cardPrefab;
    [SerializeField] private int maxHandSize = 10;

    [Header("Hand Layout")]
    [SerializeField] private float cardSpacing = 220f;
    [SerializeField] private float maxHandWidth = 1200f;
    [SerializeField] private float cardHigh;

    private const float CornerClearance = 470f;
    private float handCeiling = float.PositiveInfinity;

    private readonly List<CardUI> cardPool = new();
    private readonly List<CardUI> activeCards = new();

    public bool HasRoom => activeCards.Count < cardPool.Count;

    public event Action<CardUI> OnCardClicked;
    public event Action<CardUI, Vector2> OnCardDropped;

    private void Awake()
    {
        CreateCardPool();
    }

    private void CreateCardPool()
    {
        for (int i = 0; i < maxHandSize; i++)
        {
            CardUI card = Instantiate(cardPrefab, transform);

            card.OnCardClicked += HandleCardClicked;
            card.OnCardDropped += HandleCardDropped;

            card.gameObject.SetActive(false);

            cardPool.Add(card);
        }
    }

    private void HandleCardClicked(CardUI card)
    {
        OnCardClicked?.Invoke(card);
    }
    private void HandleCardDropped(CardUI card, Vector2 screenPosition)
    {
        OnCardDropped?.Invoke(card, screenPosition);
    }
    public void AddCard(CardInstance cardInstance, PlayerStatus player = null,
        Func<Vector2, EnemyStatus> getDamagePreviewTarget = null, Action onInsufficientEnergy = null)
    {
        if (cardInstance == null)
            return;

        foreach (CardUI card in cardPool)
        {
            if (!card.gameObject.activeSelf)
            {
                card.SetCard(cardInstance, player, getDamagePreviewTarget, onInsufficientEnergy);
                card.gameObject.SetActive(true);

                RefreshLayout();
                return;
            }
        }
    }


    public bool OwnsCard(CardUI card) => card != null && cardPool.Contains(card)
        && card.gameObject.activeSelf;

    public void RemoveCard(CardUI card)
    {
        if (card == null)
            return;

        if (!cardPool.Contains(card))
            return;

        card.gameObject.SetActive(false);

        RefreshLayout();
    }

    private void RefreshLayout()
    {
        activeCards.Clear();

        foreach (CardUI card in cardPool)
        {
            if (card.gameObject.activeSelf)
            {
                activeCards.Add(card);
            }
        }

        int cardCount = activeCards.Count;

        if (cardCount == 0)
            return;

        var handRect = (RectTransform)transform;
        Rect cardRect = ((RectTransform)activeCards[0].transform).rect;
        float bottom = handRect.rect.yMin + 14f + cardHigh;
        float availableHeight = Mathf.Min(handRect.rect.yMin + handRect.rect.height * .75f, handCeiling) - bottom - 8f;
        // Include the hover pose in the fit so it also stays below the health bars.
        float scale = Mathf.Clamp(availableHeight / (cardRect.height * 1.07f + 22f), .05f, .82f);
        if (handRect.rect.width > 0)
            scale = Mathf.Min(scale, handRect.rect.width * .30f / cardRect.width);
        float spacing = cardSpacing * scale;

        if (cardCount > 1)
        {
            float availableWidth = maxHandWidth;
            if (handRect.rect.width > 0)
            {
                // Keep the lower corners clear for the combat controls.
                float clearance = Mathf.Min(CornerClearance, handRect.rect.width * .40f);
                availableWidth = Mathf.Min(availableWidth,
                    Mathf.Max(0, handRect.rect.width - clearance - cardRect.width * scale * 1.07f));
            }
            spacing = Mathf.Min(spacing, availableWidth / (cardCount - 1));
        }

        float totalWidth = spacing * (cardCount - 1);
        float startX = -totalWidth * 0.5f;

        for (int i = 0; i < cardCount; i++)
        {
            float x = startX + spacing * i;

            float centerLift = totalWidth > 0 ? 8f * (1f - Mathf.Abs(x) / (totalWidth * .5f)) : 0f;
            activeCards[i].SetBasePosition(new Vector2(x, bottom - handRect.rect.yMin + centerLift), scale, compactHover: true);
        }
    }

    public void SetScreenCeiling(float screenY, Camera uiCamera)
    {
        float ceiling = float.PositiveInfinity;
        if (float.IsFinite(screenY) && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)transform, new Vector2(Screen.width * .5f, screenY), uiCamera, out Vector2 point))
        {
            ceiling = point.y - 24f;
        }
        if (handCeiling == ceiling || Mathf.Abs(handCeiling - ceiling) < .5f) return;
        handCeiling = ceiling;
        RefreshLayout();
    }

    private void OnRectTransformDimensionsChange() => RefreshLayout();

    public void ClearHand()
    {
        foreach (CardUI card in cardPool)
        {
            if (card.gameObject.activeSelf)
            {
                card.gameObject.SetActive(false);
            }
        }

        RefreshLayout();
    }
}
