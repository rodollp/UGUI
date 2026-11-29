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

    private readonly List<Enemy> enemies = new();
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
    }

    private void SpawnEnemies(EncounterData selected)
    {
        foreach (EnemySpawnEntry entry in selected.Enemies)
        {
            Enemy enemy = Instantiate(entry.Prefab, enemyRoot != null ? enemyRoot : transform);
            enemy.transform.localPosition = entry.LocalPosition;
            enemy.Initialize(entry.Data);
            enemy.name = entry.Data.EnemyName;
            enemy.LogPatternSource();
            enemies.Add(enemy);
            enemy.Status.OnDead += HandleEnemyDead;
            enemy.Status.OnStatusChanged += NotifyChanged;
            enemy.OnIntentChanged += NotifyChanged;
            enemy.PlanNextAction();
        }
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
            if (enemy.Status.IsDead) enemy.gameObject.SetActive(false);
        if (!cardManager.IsResolvingCard) CheckBattleEnd();
        NotifyChanged();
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
        if (screenFlowController != null) screenFlowController.ShowResultScreen();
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
        State = BattleState.None;
        RewardOffer = null;
        goldRewardClaimed = false;
        remainingRewardsSkipped = false;
        HpRestoredByRelics = 0;
        battleRewards = null;
        if (cardManager != null) cardManager.EndBattle();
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


