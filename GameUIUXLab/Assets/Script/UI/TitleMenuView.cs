using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class TitleMenuView : MonoBehaviour
{
    private enum Page { Title, Modes, Character, Settings }

    private const string VolumeKey = "Title.MasterVolume";
    private const string FullscreenKey = "Title.Fullscreen";

    [SerializeField] private AdventureController adventure;
    [SerializeField] private GameObject titlePage;
    [SerializeField] private GameObject modePage;
    [SerializeField] private GameObject characterPage;
    [SerializeField] private GameObject settingsPage;
    [SerializeField] private Button playButton;
    [SerializeField] private Button normalModeButton;
    [SerializeField] private Button confirmButton;
    [SerializeField] private Button settingsBackButton;
    [SerializeField] private Image portrait;
    [SerializeField] private TMP_Text characterName;
    [SerializeField] private TMP_Text maxHealth;
    [SerializeField] private TMP_Text characterDescription;
    [SerializeField] private Image relicIcon;
    [SerializeField] private TMP_Text relicName;
    [SerializeField] private TMP_Text relicEffect;
    [SerializeField] private TMP_Text volumeValue;
    [SerializeField] private TMP_Text displayMode;

    private Page currentPage;
    private bool fullscreen;

    private void Awake()
    {
        AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, AudioListener.volume));
        fullscreen = PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) != 0;
        if (PlayerPrefs.HasKey(FullscreenKey)) Screen.fullScreen = fullscreen;
        RefreshSettings();
    }

    public void ShowTitle() => Show(Page.Title, playButton);

    public void ShowModes() => Show(Page.Modes, normalModeButton);

    public void ShowCharacter()
    {
        PlayerData player = adventure.Run.PlayerData;
        portrait.sprite = player != null ? player.Portrait : null;
        portrait.enabled = portrait.sprite != null;
        characterName.text = player != null ? player.CharacterName : "캐릭터 정보 없음";
        maxHealth.text = player != null ? $"최대 체력 {player.MaxHp}" : string.Empty;
        characterDescription.text = player != null ? player.Description : string.Empty;

        RelicData relic = player != null ? player.StartingRelic : null;
        relicIcon.sprite = relic != null ? relic.Icon : null;
        relicIcon.enabled = relicIcon.sprite != null;
        relicName.text = relic != null ? relic.DisplayName : "없음";
        relicEffect.text = relic != null ? relic.GetEffectDescription() : string.Empty;

        confirmButton.interactable = player != null && player.StarterDeck != null;
        Show(Page.Character, confirmButton);
    }

    public void ShowSettings() => Show(Page.Settings, settingsBackButton);

    public void ConfirmCharacter()
    {
        if (currentPage == Page.Character && isActiveAndEnabled && confirmButton.interactable)
            adventure.BeginRun();
    }

    public bool TryBack()
    {
        switch (currentPage)
        {
            case Page.Character: ShowModes(); return true;
            case Page.Modes:
            case Page.Settings: ShowTitle(); return true;
            default: return false;
        }
    }

    public void DecreaseVolume() => AdjustVolume(-.1f);
    public void IncreaseVolume() => AdjustVolume(.1f);

    public void ToggleFullscreen()
    {
        fullscreen = !fullscreen;
        Screen.fullScreen = fullscreen;
        PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
        PlayerPrefs.Save();
        RefreshSettings();
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void Show(Page page, Button first)
    {
        currentPage = page;
        titlePage.SetActive(page == Page.Title);
        modePage.SetActive(page == Page.Modes);
        characterPage.SetActive(page == Page.Character);
        settingsPage.SetActive(page == Page.Settings);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(first.interactable ? first.gameObject : null);
    }

    private void AdjustVolume(float change)
    {
        AudioListener.volume = Mathf.Clamp01(AudioListener.volume + change);
        PlayerPrefs.SetFloat(VolumeKey, AudioListener.volume);
        PlayerPrefs.Save();
        RefreshSettings();
    }

    private void RefreshSettings()
    {
        volumeValue.text = $"{Mathf.RoundToInt(AudioListener.volume * 100)}%";
        displayMode.text = fullscreen ? "전체 화면" : "창 모드";
    }
}

