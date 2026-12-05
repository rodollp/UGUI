using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum BattleState { None, Preparing, PlayerTurn, EnemyTurn, Victory, Defeat }

public class BattleManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RunManager runManager;
    [SerializeField] private Player player;
    internal Player PlayerCharacter => player;
    [SerializeField] private CardManager cardManager;
    [SerializeField] private UIScreenFlowController screenFlowController;
    [SerializeField] private Transform enemyRoot;
    [SerializeField] private AdventureController adventure;
    [Header("Encounter (used when no stage sequence is assigned)")]
    [SerializeField] private EncounterData encounter;
    [SerializeField] private BattleRewardData defaultRewards;
    [SerializeField, Min(0)] private float enemyActionDelay = 0.6f;

    private const string BattleArtPath = "DungeonBattle/";
    private const float ResultScreenDelay = .68f;
    private readonly List<Enemy> enemies = new();
    private readonly HashSet<Enemy> fallenEnemies = new();
    private BattleSpriteMotion playerMotion;
    private SpriteRenderer backdrop;
    private Camera battleCamera;
    private float backdropCameraAspect;
    private float backdropCameraSize;
    private bool defeatCameraFocused;
    private Vector3 normalCameraPosition;
    private float normalCameraSize;
    private PlayerStatus playerStatus;
    private BattleRewardData battleRewards;
    private readonly System.Random rewardRandom = new System.Random();
    public BattleRewardOffer RewardOffer { get; private set; }
    private bool goldRewardClaimed;
    private bool remainingRewardsSkipped;
    public int HpRestoredByRelics { get; private set; }
    public bool HasPendingGoldReward => !remainingRewardsSkipped && !goldRewardClaimed && RewardOffer?.Gold > 0;
    public bool HasPendingRelicReward => !remainingRewardsSkipped && RewardOffer?.Relic != null
        && !runManager.OwnsRelic(RewardOffer.Relic);
    public bool HasPendingCardReward => RewardOffer != null && !RewardOffer.IsClaimed;
    public bool HasPendingRewards => HasPendingGoldReward || HasPendingRelicReward || HasPendingCardReward;
    private bool CanResolveRewards => State == BattleState.Victory && RewardOffer != null
        && ReferenceEquals(playerStatus, runManager.PlayerStatus);
    public IReadOnlyList<Enemy> Enemies => enemies;
    public BattleState State { get; private set; }
    public int Turn { get; private set; }
    public string EncounterName { get; private set; }
    public int BattleFloor { get; private set; }
    public bool CanPlayCards => State == BattleState.PlayerTurn
        && (screenFlowController == null || (screenFlowController.IsPlaying && !screenFlowController.IsOverlayOpen)) && Time.timeScale > 0;
    public event Action OnBattleChanged;
    public event Action<bool> OnBattleEnded;

    public void StartBattle() => TryStartBattle(enteringMapNode: false);

    internal bool TryStartMapBattle() => TryStartBattle(enteringMapNode: true);

    private bool TryStartBattle(bool enteringMapNode)
    {
        if (State == BattleState.Preparing || State == BattleState.PlayerTurn || State == BattleState.EnemyTurn)
            return false;
        if (State == BattleState.Victory && HasPendingRewards && !enteringMapNode) return false;
        if (runManager != null && runManager.HasMap
            && (runManager.Map.ActiveNode == null || !runManager.Map.ActiveNode.IsCombat)) return false;
        EncounterData selected = runManager != null && (runManager.HasMap || runManager.HasStageSequence)
            ? runManager.CurrentEncounter : encounter;
        if (runManager == null || runManager.PlayerStatus == null || runManager.PlayerStatus.IsDead
            || runManager.MasterDeck == null || player == null || cardManager == null
            || (runManager.HasStageSequence && runManager.IsRunComplete)
            || selected == null || !selected.IsValid())
        {
            Debug.LogError("전투를 시작할 수 없습니다. 플레이어, 덱, 적 조합 및 참조를 확인하세요.");
            return false;
        }

        BattleRewardData rewards = selected.Rewards != null ? selected.Rewards : defaultRewards;
        if (rewards == null || !rewards.IsValid())
        {
            Debug.LogError("골드 범위와 서로 다른 카드 3장 이상의 보상 풀을 설정하세요.");
            return false;
        }
        AbortBattle();
        battleRewards = rewards;
        State = BattleState.Preparing;
        BattleFloor = runManager.Floor;
        EncounterName = selected.EncounterName;
        PrepareBackdrop(selected);
        PreparePlayer();
        SpawnEnemies(selected);
        cardManager.InitializeBattle(this);
        Turn = 0;
        BeginPlayerTurn();
        return true;
    }

    private void PreparePlayer()
    {
        playerStatus = runManager.PlayerStatus;
        playerStatus.ResetCombatState();
        playerStatus.OnDead += HandlePlayerDead;
        playerStatus.OnStatusChanged += NotifyChanged;
        playerStatus.OnEnergyChanged += NotifyChanged;
        player.Initialize(playerStatus);
        playerMotion = player.GetComponentInChildren<BattleSpriteMotion>();
        if (playerMotion != null) playerMotion.Bind(playerStatus);
    }

    private void SpawnEnemies(EncounterData selected)
    {
        foreach (EnemySpawnEntry entry in selected.Enemies)
        {
            Enemy enemy = Instantiate(entry.Prefab, enemyRoot != null ? enemyRoot : transform);
            enemy.transform.localPosition = entry.LocalPosition;
            enemy.Initialize(entry.Data);
            enemy.name = entry.Data.EnemyName;
            if (enemy.GetComponentInChildren<BattleSpriteMotion>() is BattleSpriteMotion motion)
                motion.Bind(enemy.Status);
            enemy.LogPatternSource();
            enemies.Add(enemy);
            enemy.Status.OnDead += HandleEnemyDead;
            enemy.Status.OnStatusChanged += NotifyChanged;
            enemy.OnIntentChanged += NotifyChanged;
            enemy.PlanNextAction();
        }
    }

    private void PrepareBackdrop(EncounterData selected)
    {
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null || !battleCamera.orthographic) return;

        string artwork = BattleFloor <= 4 ? "Cistern" : "Passage";
        foreach (EnemySpawnEntry entry in selected.Enemies)
        {
            if (entry.Data.EnemyType != EnemyType.Boss) continue;
            artwork = "GatekeeperRoom";
            break;
        }
        Sprite sprite = Resources.Load<Sprite>(BattleArtPath + artwork);
        if (sprite == null) return;

        if (backdrop == null)
        {
            backdrop = new GameObject("Dungeon Backdrop", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            backdrop.transform.SetParent(transform, false);
            backdrop.sortingOrder = -100;
        }
        backdrop.sprite = sprite;
        backdropCameraAspect = 0;
        UpdateBackdrop();
    }

    private void LateUpdate()
    {
        if (backdrop != null && battleCamera != null) UpdateBackdrop();
    }

    private void UpdateBackdrop()
    {
        // The existing screen flow also keeps the player visible behind victory rewards.
        bool visible = State != BattleState.None && player.gameObject.activeInHierarchy;
        backdrop.enabled = visible;
        if (!visible || defeatCameraFocused || (backdropCameraAspect == battleCamera.aspect
            && backdropCameraSize == battleCamera.orthographicSize)) return;

        backdropCameraAspect = battleCamera.aspect;
        backdropCameraSize = battleCamera.orthographicSize;
        Vector2 viewSize = new Vector2(backdropCameraAspect, 1) * (2 * backdropCameraSize);
        Vector3 imageSize = backdrop.sprite.bounds.size;
        float scale = Mathf.Max(viewSize.x / imageSize.x, viewSize.y / imageSize.y);
        backdrop.transform.localScale = Vector3.one * scale;
        // Retain the floor height when a wide viewport crops the top and bottom.
        float floorOffset = (imageSize.y * scale - viewSize.y) * .14f;
        backdrop.transform.position = battleCamera.transform.position
            + battleCamera.transform.forward * (battleCamera.farClipPlane * .5f)
            + battleCamera.transform.up * floorOffset;
        backdrop.transform.rotation = battleCamera.transform.rotation;
    }

    public bool IsValidTarget(Enemy target)
    {
        return target != null && enemies.Contains(target)
            && target.Status != null && !target.Status.IsDead;
    }

    public void EndPlayerTurn()
    {
        if (!CanPlayCards || cardManager.IsResolvingCard) return;
        State = BattleState.EnemyTurn; // 버튼 연타를 코루틴 시작 전에 차단합니다.
        cardManager.DiscardPlayerHand();
        NotifyChanged();
        StartCoroutine(EnemyTurn());
    }

    private IEnumerator EnemyTurn()
    {
        foreach (Enemy enemy in enemies)
        {
            if (!IsValidTarget(enemy)) continue;
            yield return new WaitForSeconds(enemyActionDelay);
            if (State != BattleState.EnemyTurn) yield break;
            enemy.ExecuteIntent(playerStatus);
            if (State != BattleState.EnemyTurn) yield break;
        }
        // 플레이어와 모든 적의 행동을 하나의 라운드로 처리합니다.
        playerStatus.EndRoundDebuffs();
        foreach (Enemy enemy in enemies)
            if (IsValidTarget(enemy)) enemy.Status.EndRoundDebuffs();
        foreach (Enemy enemy in enemies)
            if (IsValidTarget(enemy)) enemy.PlanNextAction();
        BeginPlayerTurn();
    }

    private void BeginPlayerTurn()
    {
        if (CheckBattleEnd()) return;
        Turn++;
        playerStatus.ResetBlock();
        playerStatus.StartTurn();
        if (Turn == 1)
        {
            foreach (RelicData relic in runManager.Relics)
            {
                playerStatus.AddBlock(relic.FirstTurnBlock);
                playerStatus.GainEnergy(relic.FirstTurnEnergy);
                if (relic.FirstTurnStrength > 0) playerStatus.AddAttackPower(relic.FirstTurnStrength);
            }
        }
        State = BattleState.PlayerTurn;
        cardManager.BeginPlayerTurn();
        NotifyChanged();
    }

    // 다중 효과 카드는 모든 효과를 처리한 뒤 승리를 판정합니다.
    private void HandleEnemyDead()
    {
        foreach (Enemy enemy in enemies)
        {
            if (enemy.Status.IsDead && fallenEnemies.Add(enemy))
                StartCoroutine(PlayEnemyDeath(enemy));
        }
        if (!cardManager.IsResolvingCard) CheckBattleEnd();
        NotifyChanged();
    }

    private IEnumerator PlayEnemyDeath(Enemy enemy)
    {
        if (enemy.TryGetComponent(out Collider targetArea)) targetArea.enabled = false;
        if (enemy.HealthBarRect != null) enemy.HealthBarRect.gameObject.SetActive(false);

        BattleSpriteMotion motion = enemy.GetComponentInChildren<BattleSpriteMotion>();
        if (motion != null) yield return motion.PlayDeath(fade: true);
        else yield return BattleSpriteMotion.AnimateFall(enemy.transform, -1f);

        if (enemy != null) enemy.gameObject.SetActive(false);
    }

    private void HandlePlayerDead() => FinishBattle(false);

    public bool CheckBattleEnd()
    {
        if (State == BattleState.None || State == BattleState.Victory || State == BattleState.Defeat)
            return true;
        if (playerStatus.IsDead) { FinishBattle(false); return true; }
        foreach (Enemy enemy in enemies)
            if (enemy != null && !enemy.Status.IsDead) return false;
        FinishBattle(true);
        return true;
    }

    private void FinishBattle(bool won)
    {
        if (State == BattleState.None || State == BattleState.Victory || State == BattleState.Defeat)
            return;
        State = won ? BattleState.Victory : BattleState.Defeat;
        cardManager.EndBattle();
        playerStatus.ResetCombatState();
        int hpBeforeHealing = playerStatus.CurrentHp;
        foreach (RelicData relic in runManager.Relics)
            playerStatus.Heal(relic.BattleEndHeal);
        HpRestoredByRelics = playerStatus.CurrentHp - hpBeforeHealing;
        if (won)
        {
            RewardOffer = battleRewards.CreateOffer(rewardRandom, runManager.Relics);
            runManager.CompleteStage();
        }
        NotifyChanged();
        OnBattleEnded?.Invoke(won);
        if (State == BattleState.Defeat)
            StartCoroutine(PlayDefeatSequence());
        else if (State == BattleState.Victory && screenFlowController != null)
            StartCoroutine(ShowVictoryAfterDeath());
    }

    private IEnumerator PlayDefeatSequence()
    {
        screenFlowController?.ShowDefeatCinematic();
        yield return FocusDefeatCamera();
        if (playerMotion != null) yield return playerMotion.PlayDeath(fade: false);
        yield return new WaitForSeconds(.22f);
        if (State == BattleState.Defeat && screenFlowController != null && screenFlowController.IsPlaying)
            screenFlowController.ShowResultScreen();
    }

    private IEnumerator FocusDefeatCamera()
    {
        if (battleCamera == null) battleCamera = Camera.main;
        if (battleCamera == null || !battleCamera.orthographic || player == null) yield break;

        Transform cameraTransform = battleCamera.transform;
        normalCameraPosition = cameraTransform.position;
        normalCameraSize = battleCamera.orthographicSize;
        defeatCameraFocused = true;

        float targetSize = normalCameraSize * .50f;
        Vector3 target = player.transform.position + cameraTransform.up * .25f;
        Vector3 offset = target - normalCameraPosition;
        float horizontalRoom = (normalCameraSize - targetSize) * battleCamera.aspect;
        float verticalRoom = normalCameraSize - targetSize;
        Vector3 destination = normalCameraPosition
            + cameraTransform.right * Mathf.Clamp(Vector3.Dot(offset, cameraTransform.right), -horizontalRoom, horizontalRoom)
            + cameraTransform.up * Mathf.Clamp(Vector3.Dot(offset, cameraTransform.up), -verticalRoom, verticalRoom);

        const float duration = .36f;
        for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
        {
            float progress = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            cameraTransform.position = Vector3.Lerp(normalCameraPosition, destination, progress);
            battleCamera.orthographicSize = Mathf.Lerp(normalCameraSize, targetSize, progress);
            yield return null;
        }
        cameraTransform.position = destination;
        battleCamera.orthographicSize = targetSize;
    }

    private void ResetDefeatCamera()
    {
        if (!defeatCameraFocused) return;
        defeatCameraFocused = false;
        if (battleCamera == null) return;
        battleCamera.transform.position = normalCameraPosition;
        battleCamera.orthographicSize = normalCameraSize;
        backdropCameraAspect = 0f;
    }

    private IEnumerator ShowVictoryAfterDeath()
    {
        yield return new WaitForSeconds(ResultScreenDelay);
        while (State == BattleState.Victory && (screenFlowController.IsPaused || screenFlowController.IsOverlayOpen
            || HasPlayingEnemyDeath()))
            yield return null;
        if (State == BattleState.Victory && screenFlowController.IsPlaying)
            screenFlowController.ShowResultScreen();
    }

    private bool HasPlayingEnemyDeath()
    {
        foreach (Enemy enemy in fallenEnemies)
            if (enemy != null && enemy.gameObject.activeSelf) return true;
        return false;
    }

    public bool TryClaimGoldReward()
    {
        if (!CanResolveRewards || !HasPendingGoldReward) return false;
        goldRewardClaimed = true;
        runManager.AddGold(RewardOffer.Gold);
        NotifyChanged();
        return true;
    }

    public bool TryClaimRelicReward()
    {
        if (!CanResolveRewards || !HasPendingRelicReward || !runManager.TryAddRelic(RewardOffer.Relic))
            return false;
        NotifyChanged();
        return true;
    }

    public void ContinueAfterRewards()
    {
        if (!CanResolveRewards) return;
        if (runManager.HasMap)
        {
            adventure?.ReturnToMap();
            return;
        }
        remainingRewardsSkipped = true;
        RewardOffer.TrySkip();
        if (!runManager.HasStageSequence || runManager.IsRunComplete)
        {
            screenFlowController?.ShowTitleScreen();
            return;
        }
        StartNextBattle();
    }

    public void StartNextBattle()
    {
        if (runManager.HasMap)
        {
            if (!HasPendingRewards) adventure?.ReturnToMap();
            return;
        }
        if (State != BattleState.Victory || HasPendingRewards
            || !runManager.HasStageSequence || runManager.IsRunComplete)
            return;
        if (screenFlowController != null) screenFlowController.ShowPlayScreen();
        StartBattle();
    }

    public void AbortBattle()
    {
        StopAllCoroutines();
        ResetDefeatCamera();
        State = BattleState.None;
        RewardOffer = null;
        goldRewardClaimed = false;
        remainingRewardsSkipped = false;
        HpRestoredByRelics = 0;
        battleRewards = null;
        if (cardManager != null) cardManager.EndBattle();
        if (backdrop != null) backdrop.enabled = false;
        if (playerMotion != null) playerMotion.Bind(null);
        ReleasePlayer();
        ReleaseEnemies();
        NotifyChanged();
    }

    private void ReleasePlayer()
    {
        if (playerStatus != null)
        {
            playerStatus.OnDead -= HandlePlayerDead;
            playerStatus.OnStatusChanged -= NotifyChanged;
            playerStatus.OnEnergyChanged -= NotifyChanged;
            playerStatus = null;
        }
    }

    private void ReleaseEnemies()
    {
        foreach (Enemy enemy in enemies)
        {
            if (enemy == null) continue;
            enemy.Status.OnDead -= HandleEnemyDead;
            enemy.Status.OnStatusChanged -= NotifyChanged;
            enemy.OnIntentChanged -= NotifyChanged;
            enemy.gameObject.SetActive(false);
            Destroy(enemy.gameObject);
        }
        enemies.Clear();
        fallenEnemies.Clear();
    }

    private void NotifyChanged() => OnBattleChanged?.Invoke();

    public bool TrySelectRewardCard(int index)
    {
        if (!CanResolveRewards || runManager.MasterDeck == null
            || !RewardOffer.TryClaim(index, out CardData card)) return false;
        runManager.MasterDeck.AddCard(new CardInstance(card));
        NotifyChanged();
        return true;
    }
    private void OnDestroy() => AbortBattle();
}


