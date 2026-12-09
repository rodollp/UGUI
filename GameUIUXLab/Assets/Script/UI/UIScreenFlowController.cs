using UnityEngine;

public class UIScreenFlowController : MonoBehaviour
{
    private enum UIScreenState { Title, Play, Pause, Result, Refresh, Map, Event }
    [SerializeField] private GameObject titleScreen;
    [SerializeField] private TitleMenuView titleMenu;
    [SerializeField] private GameObject playScreen;
    [SerializeField] private GameObject pauseScreen;
    [SerializeField] private GameObject resultScreen;
    [SerializeField] private GameObject refreshScreen;
    [SerializeField] private GameObject mapScreen;
    [SerializeField] private GameObject eventScreen;
    [SerializeField] private GameObject worldPlayer;
    [SerializeField] private GameObject worldEnemies;
    [SerializeField] private RunTimer runTimer;
    [SerializeField] private BattleManager battleManager;
    [SerializeField] private GameObject commonHUD;
    public bool HasCommonHUD => commonHUD != null;
    private UIScreenState currentState;
    private UIScreenState pausedFrom = UIScreenState.Play;
    private RunMapUI previewMap;
    private Transform mapParent;
    private int mapSiblingIndex;

    public bool IsPlaying => currentState == UIScreenState.Play;
    public bool IsPaused => currentState == UIScreenState.Pause;
    public bool IsMap => currentState == UIScreenState.Map;
    public bool IsEvent => currentState == UIScreenState.Event;
    public bool IsAdventureActive => IsPlaying || IsMap || IsEvent;
    public bool IsResult => currentState == UIScreenState.Result;
    public bool IsDeckOpen { get; private set; }
    public bool IsMapPreviewOpen => previewMap != null;
    public bool IsOverlayOpen => IsDeckOpen || IsMapPreviewOpen;
    public bool CanOpenMapPreview => !IsOverlayOpen && (IsPlaying
        || (IsResult && battleManager != null && battleManager.State == BattleState.Victory));

    public void SetDeckOpen(bool open)
    {
        IsDeckOpen = open;
        UpdateOverlayPause();
    }

    private void UpdateOverlayPause()
    {
        bool paused = IsOverlayOpen || IsPaused;
        Time.timeScale = paused ? 0 : 1;
        if (paused) runTimer.PauseTimer();
        else if (IsAdventureActive) runTimer.ResumeTimer();
    }

    public bool TryCloseDeck()
    {
        if (!IsDeckOpen) return false;
        GetComponent<DeckViewUI>().HandleBack();
        return true;
    }

    public void OpenMapPreview(Transform overlayRoot)
    {
        if (!CanOpenMapPreview || overlayRoot == null || mapScreen == null
            || !mapScreen.TryGetComponent(out RunMapUI map) || !map.HasMap
            || !map.TryShowPreview(CloseMapPreview, IsResult ? "보상으로 (ESC)" : "전투로 (ESC)")) return;

        Transform mapTransform = mapScreen.transform;
        mapParent = mapTransform.parent;
        mapSiblingIndex = mapTransform.GetSiblingIndex();
        previewMap = map;
        UpdateOverlayPause();
        mapTransform.SetParent(overlayRoot, false);
        mapTransform.SetAsLastSibling();
        if (IsResult) resultScreen.SetActive(false);
        mapScreen.SetActive(true);
        if (UnityEngine.EventSystems.EventSystem.current != null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
    }

    public bool TryCloseMapPreview()
    {
        if (!IsMapPreviewOpen) return false;
        CloseMapPreview();
        return true;
    }

    private void CloseMapPreview()
    {
        if (!IsMapPreviewOpen) return;
        mapScreen.SetActive(false);
        previewMap.HidePreview();
        mapScreen.transform.SetParent(mapParent, false);
        mapScreen.transform.SetSiblingIndex(mapSiblingIndex);
        previewMap = null;
        UpdateOverlayPause();
        if (IsResult) resultScreen.SetActive(true);
    }

    public bool TryBackFromRewards()
    {
        return IsResult && !IsOverlayOpen && resultScreen != null
            && resultScreen.TryGetComponent(out BattleRewardUI rewards) && rewards.TryBackToSummary();
    }

    public bool TryBackFromUpgrade()
    {
        if (!IsEvent || IsDeckOpen || eventScreen == null) return false;
        var upgrade = eventScreen.GetComponentInChildren<CardUpgradeUI>();
        return upgrade != null && upgrade.HandleBack();
    }

    public bool TryBackFromShop()
    {
        if (!IsEvent || IsDeckOpen || eventScreen == null) return false;
        var shop = eventScreen.GetComponentInChildren<ShopUI>();
        return shop != null && shop.HandleBack();
    }

    private void Start() => ShowTitleScreen();

    public void ShowTitleScreen()
    {
        if (battleManager != null) battleManager.AbortBattle();
        SetActiveScreen(UIScreenState.Title);
        titleMenu?.ShowTitle();
        Time.timeScale = 1;
        runTimer.StopTimer();
    }

    public bool TryBackFromTitleMenu()
        => currentState == UIScreenState.Title && titleMenu != null && titleMenu.TryBack();

    public void ShowPlayScreen()
    {
        bool newRun = currentState == UIScreenState.Title;
        SetActiveScreen(UIScreenState.Play);
        Time.timeScale = 1;
        if (newRun) runTimer.StartTimer(); else runTimer.ResumeTimer();
    }

    public void ShowPlayForNewRun()
    {
        SetActiveScreen(UIScreenState.Play);
        Time.timeScale = 1;
        runTimer.StartTimer();
    }

    public void ShowMapForNewRun()
    {
        SetActiveScreen(UIScreenState.Map);
        Time.timeScale = 1;
        runTimer.StartTimer();
    }

    public void ShowMapScreen()
    {
        SetActiveScreen(UIScreenState.Map);
        Time.timeScale = 1;
        runTimer.ResumeTimer();
    }

    public void ShowEventScreen()
    {
        SetActiveScreen(UIScreenState.Event);
        Time.timeScale = 1;
        runTimer.ResumeTimer();
    }

    public void ShowPauseScreen()
    {
        if ((!IsAdventureActive && !IsResult) || IsOverlayOpen
            || (IsPlaying && battleManager != null && battleManager.State == BattleState.Defeat)) return;
        pausedFrom = currentState;
        SetActiveScreen(UIScreenState.Pause);
        Time.timeScale = 0;
        runTimer.PauseTimer();
    }

    public void ResumeGame()
    {
        if (!IsPaused) return;
        SetActiveScreen(pausedFrom);
        Time.timeScale = 1;
        if (IsAdventureActive) runTimer.ResumeTimer(); else runTimer.StopTimer();
    }

    internal void ShowDefeatCinematic()
    {
        if (!IsPlaying) return;
        playScreen.SetActive(false);
        if (commonHUD != null) commonHUD.SetActive(false);
        runTimer.StopTimer();
    }

    public void ShowResultScreen()
    {
        SetActiveScreen(UIScreenState.Result);
        Time.timeScale = 1;
        runTimer.StopTimer();
    }

    public void ShowRefreshScreen()
    {
        if (battleManager != null) battleManager.AbortBattle();
        SetActiveScreen(UIScreenState.Refresh);
        Time.timeScale = 0;
        runTimer.StopTimer();
    }

    private void SetActiveScreen(UIScreenState next)
    {
        CloseMapPreview();
        if (IsDeckOpen) GetComponent<DeckViewUI>().Close();
        currentState = next;
        titleScreen.SetActive(next == UIScreenState.Title);
        playScreen.SetActive(next == UIScreenState.Play);
        pauseScreen.SetActive(next == UIScreenState.Pause);
        resultScreen.SetActive(next == UIScreenState.Result);
        refreshScreen.SetActive(next == UIScreenState.Refresh);
        if (mapScreen != null) mapScreen.SetActive(next == UIScreenState.Map);
        if (eventScreen != null) eventScreen.SetActive(next == UIScreenState.Event);
        bool defeatResult = battleManager != null && battleManager.State == BattleState.Defeat
            && (next == UIScreenState.Result || (next == UIScreenState.Pause && pausedFrom == UIScreenState.Result));
        if (commonHUD != null)
            commonHUD.SetActive(!defeatResult && (next is UIScreenState.Play or UIScreenState.Map or UIScreenState.Event
                or UIScreenState.Result or UIScreenState.Pause));
        bool inBattle = next == UIScreenState.Play || (next == UIScreenState.Pause && pausedFrom == UIScreenState.Play);
        bool showResultBackdrop = next == UIScreenState.Result && battleManager != null
            && (battleManager.State == BattleState.Victory || battleManager.State == BattleState.Defeat);
        if (worldPlayer != null) worldPlayer.SetActive(inBattle || showResultBackdrop);
        if (worldEnemies != null) worldEnemies.SetActive(inBattle);
    }
}

