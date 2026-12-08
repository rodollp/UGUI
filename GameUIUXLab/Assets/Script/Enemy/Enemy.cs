using System;
using UnityEngine;

public class Enemy : MonoBehaviour
{
    [SerializeField] private EnemyData enemyData;
    [SerializeField] private HealthBarUI healthBarUI;

    private EnemyStatus enemyStatus;
    private readonly EnemyPatternState patternState = new EnemyPatternState();
    [SerializeField] private int currentPatternStep;
    public EnemyStatus Status => enemyStatus;
    public EnemyData Data => enemyData;
    internal RectTransform HealthBarRect => healthBarUI != null ? healthBarUI.transform as RectTransform : null;
    public EnemyAction Intent { get; private set; }
    public int CurrentPatternStep => currentPatternStep;
    public event Action OnIntentChanged;
    public string IntentDescription => Intent == null || Status == null || Status.IsDead
        ? "" : Intent.Describe(Status);

    public string GetIntentDescription(PlayerStatus player)
    {
        return Intent == null || Status == null || Status.IsDead ? "" : Intent.Describe(Status, player);
    }

    private void Awake()
    {
        if (enemyData != null) Initialize(enemyData);
    }

    public void Initialize(EnemyData data)
    {
        enemyData = data;
        enemyStatus = new EnemyStatus(data.MaxHp);
        patternState.Reset();
        currentPatternStep = 0;
        Intent = null;
        if (healthBarUI != null) healthBarUI.Initialize(enemyStatus);
    }

    internal void SetHealthBarDebuffVisibility(bool visible)
    {
        if (healthBarUI != null) healthBarUI.SetDebuffVisibility(visible);
    }

    public void PlanNextAction()
    {
        if (Status == null || Status.IsDead) return;
        EnemyAction[] actions = enemyData.Actions;
        int index = patternState.Next(enemyData, Status.CurrentHp, Status.MaxHp);
        if (actions == null || actions.Length == 0)
        {
            currentPatternStep = 1;
            Intent = new EnemyAction();
        }
        else
        {
            currentPatternStep = index + 1;
            Intent = index < 0 ? new EnemyAction() : actions[index] ?? new EnemyAction();
        }
        OnIntentChanged?.Invoke();
    }

    public void ExecuteIntent(PlayerStatus player)
    {
        if (Status == null || Status.IsDead || player == null || player.IsDead || Intent == null)
            return;

        // 방어도는 소유자의 다음 턴 시작에 사라집니다.
        Status.ResetBlock();
        switch (Intent.Type)
        {
            case EnemyActionType.Block:
                Status.AddBlock(Math.Max(0, Intent.Amount));
                break;
            case EnemyActionType.Strength:
                Status.AddAttackPower(Math.Max(0, Intent.Amount));
                break;
            case EnemyActionType.Debuff:
                Status.NotifyDebuffCastStarted();
                player.ApplyDebuff(Intent.Debuff, Intent.DebuffTurns, duringEnemyTurn: true);
                break;
            default:
                Status.NotifyAttackStarted();
                for (int hit = 0; hit < Math.Max(1, Intent.Hits) && !player.IsDead; hit++)
                    Status.DealAttackDamage(player, Intent.Amount);
                break;
        }
    }
}

