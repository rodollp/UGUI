using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayHUD : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI turnText;
    [SerializeField] private TextMeshProUGUI timeText;
    [SerializeField] private TextMeshProUGUI energyText;
    [SerializeField] private TextMeshProUGUI goldText;
    [SerializeField] private TextMeshProUGUI stageText;
    [SerializeField] private RectTransform enemyIntentRoot;
    [SerializeField] private TextMeshProUGUI resultText;
    [SerializeField] private Button endTurnButton;
    [SerializeField] private Button nextBattleButton;
    [SerializeField] private RunTimer runTimer;
    [SerializeField] private UIScreenFlowController screenFlowController;
    [SerializeField] private BattleManager battleManager;
    [SerializeField] private RunManager runManager;
    [Header("Turn Announcement")]
    [SerializeField] private CanvasGroup turnAnnouncement;
    [SerializeField] private TMP_Text announcementText;
    [SerializeField] private Color enemyTurnColor = new Color32(238, 150, 127, 255);
    private const float IntroDuration = .65f;
    private const float TurnBannerDuration = .52f;
    private Coroutine announcementRoutine;
    private (int Turn, BattleState State) announcedTurn;
    private bool uiDirty;
    private int displayedSecond = -1;
    private int displayedGold = int.MinValue;
    private (int, bool) displayedTurn = (-1, false);
    private (int, string) displayedStage = (-1, null);
    private EnemyIntentOverlay enemyIntents;
    private TMP_Text nextBattleLabel;
    private BattleResourcesView resources;
    private RelicBarView relicBar;

    private void Awake()
    {
        if (turnText != null && (screenFlowController == null || !screenFlowController.HasCommonHUD))
            relicBar = new RelicBarView(turnText, new Vector2(50, -112), tooltipGap: 76);
        if (energyText != null) resources = new BattleResourcesView(energyText);
        if (enemyIntentRoot != null)
            enemyIntents = new EnemyIntentOverlay(enemyIntentRoot, stageText != null ? stageText : turnText);
    }

    public void SetPileCounts(int draw, int discard) => resources?.SetPileCounts(draw, discard);

    public void ShowEnergyShortfall()
    {
        if (battleManager != null) resources?.ShowEnergyShortfall(battleManager.PlayerCharacter);
    }

    private void OnEnable()
    {
        if (battleManager != null) battleManager.OnBattleChanged += MarkDirty;
        if (runManager != null) runManager.OnGoldChanged += MarkDirty;
        displayedSecond = -1;
        if (nextBattleButton != null) nextBattleLabel = nextBattleButton.GetComponentInChildren<TMP_Text>(true);
        RefreshUI();
    }

    private void OnDisable()
    {
        if (battleManager != null) battleManager.OnBattleChanged -= MarkDirty;
        if (runManager != null) runManager.OnGoldChanged -= MarkDirty;
        enemyIntents?.Clear();
        resources?.ClearEnergyShortfall();
        ClearAnnouncement();
    }

    private void Update()
    {
        if (timeText != null && timeText.isActiveAndEnabled && runTimer != null)
        {
            int second = (int)runTimer.PlayTime;
            if (displayedSecond != second)
            {
                displayedSecond = second;
                timeText.text = $"Time : {System.TimeSpan.FromSeconds(second):mm\\:ss}";
            }
        }
        if (endTurnButton != null)
        {
            bool canEnd = battleManager != null && battleManager.CanPlayCards
                && (turnAnnouncement == null || !turnAnnouncement.blocksRaycasts);
            if (endTurnButton.interactable != canEnd) endTurnButton.interactable = canEnd;
        }
    }

    private void MarkDirty()
    {
        uiDirty = true;
        RefreshAnnouncement();
        // Result/next-action controls must be correct immediately, including reward clicks.
        RefreshControls();
    }

    private void RefreshAnnouncement()
    {
        if (turnAnnouncement == null || announcementText == null || battleManager == null) return;

        BattleState state = battleManager.State;
        if (state is not (BattleState.PlayerTurn or BattleState.EnemyTurn))
        {
            announcedTurn = default;
            ClearAnnouncement();
            return;
        }

        var turn = (battleManager.Turn, state);
        if (announcedTurn == turn) return;
        announcedTurn = turn;
        ClearAnnouncement();
        announcementRoutine = StartCoroutine(AnnounceTurn(state, turn.Item1 == 1 && state == BattleState.PlayerTurn));
    }

    private IEnumerator AnnounceTurn(BattleState state, bool firstTurn)
    {
        turnAnnouncement.transform.SetAsLastSibling();
        if (firstTurn)
        {
            turnAnnouncement.blocksRaycasts = true;
            if (endTurnButton != null) endTurnButton.interactable = false;
            yield return ShowAnnouncement("전투 시작", DungeonUiPalette.Copper, IntroDuration);
            turnAnnouncement.blocksRaycasts = false;
        }
        bool enemy = state == BattleState.EnemyTurn;
        yield return ShowAnnouncement(enemy ? "적 턴" : "내 턴",
            enemy ? enemyTurnColor : DungeonUiPalette.Ivory, TurnBannerDuration);
        turnAnnouncement.gameObject.SetActive(false);
        announcementRoutine = null;
    }

    private IEnumerator ShowAnnouncement(string caption, Color color, float duration)
    {
        announcementText.text = caption;
        announcementText.color = color;
        turnAnnouncement.alpha = 0f;
        turnAnnouncement.gameObject.SetActive(true);
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float fade = Mathf.Min(elapsed / .10f, (duration - elapsed) / .13f);
            turnAnnouncement.alpha = Mathf.Clamp01(fade);
            yield return null;
        }
    }

    private void ClearAnnouncement()
    {
        if (announcementRoutine != null) StopCoroutine(announcementRoutine);
        announcementRoutine = null;
        if (turnAnnouncement == null) return;
        turnAnnouncement.blocksRaycasts = false;
        if (turnAnnouncement.gameObject.activeSelf) turnAnnouncement.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (uiDirty) RefreshUI();
        bool battleScreenVisible = screenFlowController == null
            || (screenFlowController.IsPlaying && !screenFlowController.IsOverlayOpen);
        enemyIntents?.UpdatePositions(battleScreenVisible);
        if (battleScreenVisible && battleManager != null && battleManager.CanPlayCards)
            resources?.UpdateEnergyShortfall();
        else
            resources?.ClearEnergyShortfall();
    }

    public void ResetHUD()
    {
        resources?.ClearEnergyShortfall();
        RefreshUI();
    }
    public void NextTurn() => RefreshUI();

    private void RefreshUI()
    {
        uiDirty = false;
        if (battleManager == null || runManager == null) return;
        relicBar?.Refresh(runManager);
        if (goldText != null && displayedGold != runManager.Gold)
        {
            displayedGold = runManager.Gold;
            goldText.text = $"골드 {displayedGold}";
        }
        var turn = (battleManager.Turn, battleManager.State == BattleState.EnemyTurn);
        if (turnText != null && !displayedTurn.Equals(turn))
        {
            displayedTurn = turn;
            turnText.text = $"Turn : {battleManager.Turn} / " +
                (battleManager.State == BattleState.EnemyTurn ? "적 턴" : "플레이어 턴");
        }
        var playerStatus = runManager.PlayerStatus;
        resources?.SetEnergy(playerStatus?.CurrentEnergy, playerStatus?.MaxEnergy);
        var stage = (battleManager.BattleFloor, battleManager.EncounterName);
        if (stageText != null && !displayedStage.Equals(stage))
        {
            displayedStage = stage;
            stageText.text = $"{battleManager.BattleFloor}층 · {battleManager.EncounterName}";
        }
        if (battleManager.State is BattleState.PlayerTurn or BattleState.EnemyTurn)
            enemyIntents?.Refresh(battleManager.Enemies, playerStatus);
        else
            enemyIntents?.Clear();
        RefreshControls();
    }

    private void RefreshControls()
    {
        if (battleManager == null || runManager == null) return;
        bool won = battleManager.State == BattleState.Victory;
        if (resultText != null)
        {
            string text = won ? (runManager.IsRunComplete ? "모든 층을 클리어했습니다!" : "전투 승리!") : "패배";
            if (resultText.text != text) resultText.text = text;
        }
        if (nextBattleButton != null)
        {
            if (nextBattleButton.gameObject.activeSelf != won) nextBattleButton.gameObject.SetActive(won);
            if (nextBattleLabel != null)
            {
                string text = runManager.HasMap ? "지도로 이동"
                    : battleManager.HasPendingRewards ? "보상 넘기기"
                    : (!runManager.HasStageSequence || runManager.IsRunComplete)
                        ? "완료" : "다음으로";
                if (nextBattleLabel.text != text) nextBattleLabel.text = text;
            }
        }
    }
}


