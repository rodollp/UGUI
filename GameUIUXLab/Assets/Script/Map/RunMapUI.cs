using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RunMapUI : MonoBehaviour
{
    [SerializeField] private AdventureController adventure;
    [SerializeField] private RectTransform graphRoot;
    [SerializeField] private Button nodeTemplate;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private bool useCommonHUD;
    private const float RowSpacing = 126f;
    private const float IconSize = 68f;
    private ScrollRect scroll;
    private const int RoutesPerGraphic = 100;
    private readonly List<MapPathGraphic> pathGraphics = new();
    private int shownVersion = -1;
    private int focusedRow = -1;
    private RunMap builtMap;
    private (MapNode, MapNode, MapNode, bool, bool) displayedMapState;
    private bool isPreview;
    private Button closePreviewButton;
    private Button reopenRewardsButton;
    private readonly List<NodeView> nodeViews = new List<NodeView>();
    private readonly List<PathView> pathViews = new List<PathView>();
    private (int Gold, int Cards) displayedStatus = (-1, -1);
    private TMP_Text goldValue;
    private MapHealthView healthView;
    private RelicBarView relicBar;
    private bool? displayedComplete;
    private sealed class NodeView
    {
        public MapNode Node;
        public Button Button;
        public MapNodeIcon Icon;
        public bool Initialized, Available, Completed, Interactable;
    }
    private sealed class PathView
    {
        public MapNode From, To;
        public PathStyle Style;
    }
    private enum PathStyle { Planned, Available, Completed }
    private static readonly Color Ink = new Color(.20f,.17f,.14f);
    private static readonly Color PlannedPath = new Color32(104, 95, 80, 255);
    private static readonly Color AvailablePath = new Color32(23, 88, 81, 255);
    private static readonly Color CompletedPath = new Color32(138, 77, 36, 255);
    public bool HasMap => adventure.Run.HasMap;

    public bool TryShowPreview(UnityEngine.Events.UnityAction close, string closeLabel)
    {
        if (closePreviewButton == null)
        {
            Transform templateObject = transform.Find("MapActionButtonTemplate");
            if (templateObject == null || !templateObject.TryGetComponent(out Button template)) return false;
            closePreviewButton = Instantiate(template, transform);
            closePreviewButton.name = "CloseMapPreview";
            closePreviewButton.onClick = new Button.ButtonClickedEvent();
            closePreviewButton.onClick.AddListener(close);
        }
        closePreviewButton.GetComponentInChildren<TMP_Text>(true).text = closeLabel;
        isPreview = true;
        focusedRow = -1;
        closePreviewButton.gameObject.SetActive(true);
        return true;
    }

    public void HidePreview()
    {
        isPreview = false;
        closePreviewButton.gameObject.SetActive(false);
    }

    private void Awake()
    {
        if (useCommonHUD) return;
        const float panelGap = 12f;
        var relicPosition = new Vector2(50, -38);
        var healthPosition = relicPosition + Vector2.down * (RelicBarView.BarHeight + panelGap);
        relicBar = new RelicBarView(statusText, relicPosition, tooltipGap: MapHealthView.Height + 2 * panelGap);
        healthView = new MapHealthView(statusText, healthPosition);

        goldValue = Instantiate(statusText, transform);
        goldValue.name = "MapGold";
        goldValue.color = CompletedPath;
        goldValue.fontSize = 23;
        goldValue.alignment = TextAlignmentOptions.MidlineLeft;
        goldValue.raycastTarget = false;
        RectTransform goldRect = goldValue.rectTransform;
        goldRect.anchorMin = goldRect.anchorMax = goldRect.pivot = Vector2.up;
        goldRect.anchoredPosition = healthPosition + new Vector2(250, -5);
        goldRect.sizeDelta = new Vector2(270, 38);
    }

    private void OnEnable()
    {
        adventure.Run.OnMapChanged += Refresh;
        adventure.Run.OnGoldChanged += RefreshStatus;
        Refresh();
    }
    private void OnDisable()
    {
        adventure.Run.OnMapChanged -= Refresh;
        adventure.Run.OnGoldChanged -= RefreshStatus;
        healthView?.Bind(null);
    }

    private Vector2 Position(MapNode node, int rows)
    {
        // Stable node-specific offsets give paths a hand-drawn layout without rerolling outcomes.
        float offset = node.Type == MapNodeType.Boss ? 0 : ((node.Id * 37 + 11) % 35 - 17);
        return new Vector2((node.Column - 1) * 240 + offset,
            -(rows - 1) * RowSpacing / 2 + node.Row * RowSpacing);
    }

    private void PrepareViewport(int rows)
    {
        if (scroll == null)
        {
            var viewport = new GameObject("MapViewport", typeof(RectTransform), typeof(Image),
                typeof(RectMask2D), typeof(ScrollRect));
            var rect = viewport.GetComponent<RectTransform>();
            rect.SetParent(graphRoot.parent, false);
            rect.anchorMin = graphRoot.anchorMin; rect.anchorMax = graphRoot.anchorMax;
            rect.pivot = graphRoot.pivot; rect.anchoredPosition = graphRoot.anchoredPosition;
            rect.sizeDelta = graphRoot.sizeDelta;
            viewport.GetComponent<Image>().color = Color.clear;
            graphRoot.SetParent(rect, false);
            graphRoot.anchorMin = graphRoot.anchorMax = graphRoot.pivot = new Vector2(.5f,.5f);
            scroll = viewport.GetComponent<ScrollRect>();
            scroll.viewport = rect; scroll.content = graphRoot;
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45;

            Transform hint = transform.Find("Hint");
            if (hint != null && hint.TryGetComponent<TMP_Text>(out var hintText))
            {
                hintText.text = "휠 / 드래그로 지도 이동 · 청록색: 다음 길 · 구리색: 지나온 길";
                hintText.color = Ink;
                hintText.enableAutoSizing = true; hintText.fontSizeMin = 15; hintText.fontSizeMax = 23;
            }
        }
        graphRoot.sizeDelta = new Vector2(1100, (rows - 1) * RowSpacing + 160);
    }

    public void Refresh()
    {
        RefreshRewardButton();
        RunManager run = adventure.Run;
        healthView?.Bind(run.HasMap ? run.PlayerStatus : null);
        if (!run.HasMap || run.PlayerStatus == null) return;
        relicBar?.Refresh(run);
        RefreshStatus();
        bool rebuilt = !ReferenceEquals(builtMap, run.Map);
        if (rebuilt) BuildMap(run);
        var mapState = (run.Map.LastCompletedNode, run.Map.ActiveNode, adventure.ReopenableTreasure,
            run.PlayerStatus.IsDead, isPreview);
        if (!rebuilt && displayedMapState.Equals(mapState) && focusedRow >= 0) return;
        displayedMapState = mapState;
        foreach (NodeView view in nodeViews) UpdateNode(view, run);
        for (int i = 0; i < pathViews.Count; i++)
        {
            PathView view = pathViews[i];
            bool nextPath = view.From == run.Map.LastCompletedNode
                && (view.To == run.Map.ActiveNode || (!run.PlayerStatus.IsDead && run.Map.CanEnter(view.To.Id)));
            PathStyle style = view.From.Completed && view.To.Completed ? PathStyle.Completed
                : nextPath ? PathStyle.Available : PathStyle.Planned;
            if (view.Style == style) continue;
            view.Style = style;
            Color color = style switch
            {
                PathStyle.Completed => CompletedPath,
                PathStyle.Available => AvailablePath,
                _ => PlannedPath
            };
            Vector2 dashSize = style == PathStyle.Planned ? new Vector2(12, 4) : new Vector2(14, 6);
            pathGraphics[i / RoutesPerGraphic].SetRouteStyle(i % RoutesPerGraphic, dashSize, color);
        }

        int row = run.Map.IsComplete ? run.Map.Rows - 1 : (run.Map.LastCompletedNode?.Row + 1 ?? 0);
        if (isPreview) row = (run.Map.ActiveNode ?? run.Map.LastCompletedNode)?.Row ?? 0;
        if (shownVersion != run.RunVersion || focusedRow != row)
        {
            shownVersion = run.RunVersion; focusedRow = row;
            if (rebuilt) Canvas.ForceUpdateCanvases();
            float height = scroll.viewport.rect.height;
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = Mathf.Clamp01((80 + row * RowSpacing - height / 2)
                / Mathf.Max(1, graphRoot.rect.height - height));
        }
    }

    private void RefreshRewardButton()
    {
        bool canReopen = !isPreview && adventure.CanReopenRewards;
        if (canReopen && reopenRewardsButton == null)
        {
            Transform templateObject = transform.Find("MapActionButtonTemplate");
            if (templateObject == null || !templateObject.TryGetComponent(out Button template)) return;

            reopenRewardsButton = Instantiate(template, transform);
            reopenRewardsButton.name = "ReopenRewards";
            reopenRewardsButton.onClick = new Button.ButtonClickedEvent();
            reopenRewardsButton.onClick.AddListener(adventure.ReopenRewards);
            reopenRewardsButton.GetComponentInChildren<TMP_Text>(true).text = "보상으로 돌아가기";
        }
        if (reopenRewardsButton != null) reopenRewardsButton.gameObject.SetActive(canReopen);
    }

    private void RefreshStatus()
    {
        RunManager run = adventure.Run;
        if (!run.HasMap || run.PlayerStatus == null) return;
        var status = (run.Gold, Cards: run.MasterDeck.Cards.Count);
        if (displayedStatus != status)
        {
            displayedStatus = status;
            if (goldValue != null) goldValue.text = $"골드 {status.Gold}";
            statusText.text = $"덱 {status.Cards}장";
        }
        if (displayedComplete != run.IsRunComplete)
        {
            displayedComplete = run.IsRunComplete;
            titleText.text = run.IsRunComplete ? "탐험 완료" : "갈림길의 탑";
        }
    }

    private void BuildMap(RunManager run)
    {
        PrepareViewport(run.Map.Rows);
        foreach (Transform child in graphRoot)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        nodeViews.Clear(); pathViews.Clear(); pathGraphics.Clear();
        builtMap = run.Map;
        foreach (MapNode node in run.Map.Nodes)
            foreach (int id in node.Outgoing) DrawPath(node, run.Map.Find(id), run.Map.Rows);
        foreach (MapPathGraphic graphic in pathGraphics) graphic.SetVerticesDirty();
        foreach (MapNode node in run.Map.Nodes) DrawNode(node, run);
    }

    private void UpdateNode(NodeView view, RunManager run)
    {
        bool available = isPreview ? view.Node == run.Map.ActiveNode
            : run.Map.CanEnter(view.Node.Id) || view.Node == adventure.ReopenableTreasure;
        bool completed = view.Node.Completed;
        bool interactable = !isPreview && available && !run.PlayerStatus.IsDead;
        if (view.Initialized && view.Available == available && view.Completed == completed
            && view.Interactable == interactable) return;
        view.Initialized = true; view.Available = available; view.Completed = completed;
        view.Interactable = interactable;
        view.Button.interactable = interactable;
        view.Icon.Kind = view.Node.Type; view.Icon.Unknown = view.Node.IsUnknown && !completed;
        view.Icon.Completed = completed; view.Icon.Available = available;
        view.Icon.color = completed ? CompletedPath : available ? AvailablePath : Ink;
        view.Icon.SetVerticesDirty();
    }

    private void DrawPath(MapNode node, MapNode target, int rows)
    {
        Vector2 from = Position(node, rows), to = Position(target, rows);
        Vector2 direction = (to-from).normalized;
        from += direction * 43; to -= direction * 43;
        // Limit the vertices per Canvas mesh when a custom map has many floors.
        if (pathViews.Count % RoutesPerGraphic == 0)
        {
            var graphic = new GameObject("MapPaths", typeof(RectTransform), typeof(MapPathGraphic))
                .GetComponent<MapPathGraphic>();
            graphic.raycastTarget = false;
            RectTransform rect = graphic.rectTransform;
            rect.SetParent(graphRoot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            pathGraphics.Add(graphic);
        }
        pathGraphics[^1].AddRoute(from, to, new Vector2(12, 4), PlannedPath);
        pathViews.Add(new PathView { From = node, To = target });
    }

    private void DrawNode(MapNode node, RunManager run)
    {
        Button button = Instantiate(nodeTemplate, graphRoot);
        button.name = "MapNode_" + node.Id;
        button.gameObject.SetActive(true);
        var rect = button.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
        rect.anchoredPosition = Position(node,run.Map.Rows);
        rect.sizeDelta = new Vector2(IconSize+16,IconSize+16);
        button.transition = Selectable.Transition.None;
        button.GetComponent<Image>().color = Color.clear;
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        label.text = "";
        var iconObject = new GameObject("Icon",typeof(RectTransform),typeof(MapNodeIcon));
        var iconRect = iconObject.GetComponent<RectTransform>(); iconRect.SetParent(rect,false);
        iconRect.sizeDelta = new Vector2(IconSize,IconSize);
        var icon = iconObject.GetComponent<MapNodeIcon>();
        icon.raycastTarget = false;
        var view = new NodeView { Node = node, Button = button, Icon = icon };
        nodeViews.Add(view);
        UpdateNode(view, run);
        var floorObject = new GameObject("Floor",typeof(RectTransform),typeof(TextMeshProUGUI));
        var floor = floorObject.GetComponent<TextMeshProUGUI>();
        floor.rectTransform.SetParent(rect,false); floor.rectTransform.anchoredPosition = new Vector2(-65,0);
        floor.rectTransform.sizeDelta = new Vector2(38,24);
        floor.font = label.font; floor.fontSize = 15; floor.alignment = TextAlignmentOptions.Center;
        floor.color = new Color(.40f,.35f,.28f); floor.text = (node.Row+1).ToString(); floor.raycastTarget = false;
        int id = node.Id;
        button.onClick.AddListener(() => { if (!isPreview) adventure.SelectNode(id); });
    }
}
