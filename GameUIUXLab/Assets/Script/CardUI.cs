
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

[RequireComponent(typeof(RectTransform))]
public class CardUI : MonoBehaviour,IPointerEnterHandler,IPointerExitHandler,IBeginDragHandler,IDragHandler,IEndDragHandler,IInitializePotentialDragHandler
{
    [Header("Card Information")]
    [SerializeField] private TMP_Text costText;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text typeText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private Image artworkImage;

    [Header("Hover Settings")]
    [SerializeField] private float hoverMoveY = 100f;
    [SerializeField] private float hoverScale = 1.3f;
    [SerializeField] private float moveSpeed = 12f;

    private static readonly Color UnaffordableCostColor = new Color(1f, .68f, .58f);
    private Color defaultCostColor;
    private RectTransform rectTransform;
    private RectTransform parentRect;

    private Vector2 basePosition;
    private Vector3 baseScale;

    private Vector2 targetPosition;
    private Vector3 targetScale;

    private bool isDragging;
    private bool isRewardCard;
    private ScrollRect browseScroll;
    private bool scrollingList;
    private Vector2 dragOffset;
    private CardTargetArrow targetArrow;
    private Canvas targetArrowCanvas;
    private bool isAiming;
    private bool isHovered;
    private PlayerStatus damagePreviewPlayer;
    private EnemyStatus damagePreviewTarget;
    private Func<Vector2, EnemyStatus> getDamagePreviewTarget;
    private Action onInsufficientEnergy;

    public event Action<CardUI> OnCardClicked;
    public event Action<CardUI,Vector2> OnCardDropped;

    public CardInstance CardInstance { get; private set; }

    private void Awake()
    {
        if (costText != null) defaultCostColor = costText.color;
        rectTransform = GetComponent<RectTransform>();
        parentRect = rectTransform.parent as RectTransform;

        basePosition = rectTransform.anchoredPosition;
        baseScale = rectTransform.localScale;

        targetPosition = basePosition;
        targetScale = baseScale;
    }

    private void Update()
    {
        if (isDragging && IsCancelPressed()) CancelDrag();
        if (!isDragging && rectTransform.anchoredPosition != targetPosition)
        {
            Vector2 nextPosition = Vector2.Lerp(
                rectTransform.anchoredPosition,
                targetPosition,
                moveSpeed * Time.deltaTime
            );
            rectTransform.anchoredPosition = (nextPosition - targetPosition).sqrMagnitude < .01f
                ? targetPosition : nextPosition;
        }

        if (rectTransform.localScale != targetScale)
        {
            Vector3 nextScale = Vector3.Lerp(rectTransform.localScale, targetScale, moveSpeed * Time.deltaTime);
            rectTransform.localScale = (nextScale - targetScale).sqrMagnitude < .0001f ? targetScale : nextScale;
        }
    }

    public void SetCard(CardInstance cardInstance, PlayerStatus player = null,
        Func<Vector2, EnemyStatus> findTarget = null, Action onInsufficientEnergy = null)
    {
        if (cardInstance == null)
        {
            ClearCard();
            return;
        }

        SetDamagePreviewTarget(null);
        SetDamagePreviewPlayer(player);
        getDamagePreviewTarget = findTarget;
        this.onInsufficientEnergy = onInsufficientEnergy;
        CardInstance = cardInstance;
        CardVersion data = cardInstance.Version;

        nameText.text = data.CardName;
        RefreshCost();
        typeText.text = data.Type.ToString();
        RefreshDescription();
        if (artworkImage != null)
        {
            artworkImage.sprite = data.Artwork;
            artworkImage.enabled = data.Artwork != null;
        }
    }

    public void ClearCard()
    {
        CardInstance = null;
        SetDamagePreviewTarget(null);
        SetDamagePreviewPlayer(null);
        getDamagePreviewTarget = null;
        onInsufficientEnergy = null;

        CancelDrag();

        nameText.text = "";
        costText.text = "";
        costText.color = defaultCostColor;
        typeText.text = "";
        descriptionText.text = "";
        if (artworkImage != null)
        {
            artworkImage.sprite = null;
            artworkImage.enabled = false;
        }

        targetPosition = basePosition;
        targetScale = baseScale;

        rectTransform.localScale = baseScale;
    }

    private void RefreshCost()
    {
        if (CardInstance == null) return;
        int cost = CardInstance.CurrentCost;
        costText.text = cost.ToString();
        costText.color = damagePreviewPlayer != null && damagePreviewPlayer.CurrentEnergy < cost
            ? UnaffordableCostColor : defaultCostColor;
    }

    private void RefreshDescription()
    {
        if (CardInstance != null)
            descriptionText.text = CardInstance.Version.GetDescription(damagePreviewPlayer, damagePreviewTarget);
    }

    private void SetDamagePreviewPlayer(PlayerStatus player)
    {
        if (damagePreviewPlayer == player) return;
        if (damagePreviewPlayer != null)
        {
            damagePreviewPlayer.OnStatusChanged -= RefreshDescription;
            damagePreviewPlayer.OnEnergyChanged -= RefreshCost;
        }
        damagePreviewPlayer = player;
        if (isActiveAndEnabled && player != null)
        {
            player.OnStatusChanged += RefreshDescription;
            player.OnEnergyChanged += RefreshCost;
        }
    }

    private void SetDamagePreviewTarget(EnemyStatus target)
    {
        if (damagePreviewTarget == target) return;
        if (damagePreviewTarget != null) damagePreviewTarget.OnStatusChanged -= RefreshDescription;
        damagePreviewTarget = target;
        if (target != null) target.OnStatusChanged += RefreshDescription;
        RefreshDescription();
    }

    private void OnEnable()
    {
        if (damagePreviewPlayer == null) return;
        damagePreviewPlayer.OnStatusChanged += RefreshDescription;
        damagePreviewPlayer.OnEnergyChanged += RefreshCost;
        RefreshDescription();
        RefreshCost();
    }

    public void OnClickCard()
    {
        if (CardInstance == null || isDragging)
            return;

        OnCardClicked?.Invoke(this);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isDragging)
            return;

        isHovered = true;
        RefreshRestPose();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (isDragging)
            return;

        isHovered = false;
        RefreshRestPose();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (browseScroll != null && eventData != null && eventData.button == PointerEventData.InputButton.Left)
        {
            scrollingList = true;
            eventData.eligibleForClick = false;
            browseScroll.OnBeginDrag(eventData);
            return;
        }
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left
            || CardInstance == null || isRewardCard)
            return;

        if (damagePreviewPlayer != null && damagePreviewPlayer.CurrentEnergy < CardInstance.CurrentCost)
        {
            eventData.eligibleForClick = false;
            onInsufficientEnergy?.Invoke();
            return;
        }

        isDragging = true;
        isHovered = false;
        isAiming = CardInstance.Version.TargetType == CardTargetType.Enemy;
        SetDamagePreviewTarget(getDamagePreviewTarget?.Invoke(eventData.position));
        targetScale = baseScale * hoverScale;

        if (isAiming)
        {
            rectTransform.anchoredPosition = basePosition + Vector2.up * hoverMoveY;
            UpdateTargetArrow(eventData);
            return;
        }

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventData.pressEventCamera,
            out Vector2 localPoint))
        {
            dragOffset = rectTransform.anchoredPosition - localPoint;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (scrollingList) { browseScroll.OnDrag(eventData); return; }
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left || !isDragging)
            return;

        if (IsCancelPressed()) { CancelDrag(); return; }
        SetDamagePreviewTarget(getDamagePreviewTarget?.Invoke(eventData.position));
        if (isAiming)
        {
            UpdateTargetArrow(eventData);
            return;
        }
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect,
            eventData.position,
            eventData.pressEventCamera,
            out Vector2 localPoint))
        {
            rectTransform.anchoredPosition = localPoint + dragOffset;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (scrollingList)
        {
            scrollingList = false;
            browseScroll.OnEndDrag(eventData);
            return;
        }
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left || !isDragging)
            return;

        // EventSystem may deliver the release before this component's Update.
        if (IsCancelPressed()) { CancelDrag(); return; }

        isDragging = false;
        HideTargetArrow();
        SetDamagePreviewTarget(null);
        RefreshRestPose();

        OnCardDropped?.Invoke(this, eventData.position);
    }

    private void UpdateTargetArrow(PointerEventData eventData)
    {
        if (targetArrow == null)
        {
            Canvas parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas == null) return;
            targetArrowCanvas = parentCanvas.rootCanvas;

            var arrow = new GameObject("Card Target Arrow", typeof(RectTransform), typeof(CanvasRenderer));
            arrow.SetActive(false);
            arrow.layer = targetArrowCanvas.gameObject.layer;
            arrow.transform.SetParent(targetArrowCanvas.transform, false);
            targetArrow = arrow.AddComponent<CardTargetArrow>();
            targetArrow.raycastTarget = false;
            targetArrow.maskable = false;
            targetArrow.rectTransform.anchorMin = Vector2.zero;
            targetArrow.rectTransform.anchorMax = Vector2.one;
            targetArrow.rectTransform.sizeDelta = Vector2.zero;
            targetArrow.rectTransform.anchoredPosition = Vector2.zero;
        }

        RectTransform arrowRect = targetArrow.rectTransform;
        Vector3 top = rectTransform.TransformPoint(new Vector3(rectTransform.rect.center.x, rectTransform.rect.yMax));
        Vector2 origin = arrowRect.InverseTransformPoint(top);
        Camera arrowCamera = targetArrowCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null : targetArrowCanvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
            arrowRect, eventData.position, arrowCamera, out Vector2 destination))
        {
            if (!targetArrow.gameObject.activeSelf) arrowRect.SetAsLastSibling();
            targetArrow.Show(origin, destination, damagePreviewTarget != null);
        }
    }

    private void HideTargetArrow()
    {
        isAiming = false;
        if (targetArrow != null) targetArrow.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (targetArrow != null) Destroy(targetArrow.gameObject);
    }

    private static bool IsCancelPressed() => Mouse.current != null
        && (Mouse.current.rightButton.wasPressedThisFrame || Mouse.current.rightButton.isPressed);

    public void CancelDrag()
    {
        scrollingList = false;
        isDragging = false;
        isHovered = false;
        HideTargetArrow();
        SetDamagePreviewTarget(null);
        RefreshRestPose();
        if (rectTransform == null) return;
        rectTransform.anchoredPosition = basePosition;
        rectTransform.localScale = baseScale;
    }

    private void OnDisable()
    {
        if (damagePreviewPlayer != null)
        {
            damagePreviewPlayer.OnStatusChanged -= RefreshDescription;
            damagePreviewPlayer.OnEnergyChanged -= RefreshCost;
        }
        CancelDrag();
    }

    public void SetBasePosition(Vector2 position, float scale = 1f, bool compactHover = false)
    {
        basePosition = position;
        baseScale = Vector3.one * scale;
        if (compactHover)
        {
            hoverMoveY = 22f * scale;
            hoverScale = 1.07f;
        }
        if (!isDragging) RefreshRestPose();
        else if (isAiming)
        {
            rectTransform.anchoredPosition = basePosition + Vector2.up * hoverMoveY;
            targetScale = baseScale * hoverScale;
        }
    }

    private void RefreshRestPose()
    {
        targetPosition = isHovered ? basePosition + Vector2.up * hoverMoveY : basePosition;
        targetScale = isHovered ? baseScale * hoverScale : baseScale;
    }

    public void SetRewardMode()
    {
        isRewardCard = true;
        hoverMoveY = 0;
        hoverScale = 1.06f;
    }

    public void SetBrowseMode()
    {
        SetRewardMode();
        browseScroll = GetComponentInParent<ScrollRect>();
    }

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        if (browseScroll != null) browseScroll.OnInitializePotentialDrag(eventData);
    }
}
