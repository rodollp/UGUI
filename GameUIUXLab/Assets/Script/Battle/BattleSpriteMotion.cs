using System.Collections;
using UnityEngine;

internal sealed class BattleSpriteMotion : MonoBehaviour
{
    private const float HitDuration = .21f;
    private const float GuardDuration = .24f;
    private const float DebuffCastDuration = .42f;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float direction = 1f;
    [SerializeField, Min(.05f)] private float attackDuration = .26f;
    [SerializeField] private float lungeDistance = .42f;
    [SerializeField] private float windupDistance;
    [SerializeField] private float breathingSpeed = 2f;
    [SerializeField] private float breathingHeight = .009f;
    private CreatureStatus status;
    private Vector3 basePosition;
    private float attackTime;
    private float hitTime;
    private float guardTime;
    private float debuffCastTime;
    private bool blocked;
    private bool falling;

    private void Awake() => basePosition = transform.localPosition;

    internal void Bind(CreatureStatus nextStatus)
    {
        if (status != null)
        {
            status.OnAttackStarted -= PlayAttack;
            status.OnDebuffCastStarted -= PlayDebuffCast;
            status.OnCardBlockGained -= PlayGuard;
            status.OnDamageReceived -= PlayHit;
        }

        status = nextStatus;
        if (status != null)
        {
            status.OnAttackStarted += PlayAttack;
            status.OnDebuffCastStarted += PlayDebuffCast;
            status.OnCardBlockGained += PlayGuard;
            status.OnDamageReceived += PlayHit;
        }
        ResetPose();
    }

    private void PlayAttack() => attackTime = attackDuration;

    private void PlayDebuffCast() => debuffCastTime = DebuffCastDuration;

    private void PlayGuard() => guardTime = GuardDuration;

    private void PlayHit(bool fullyBlocked)
    {
        blocked = fullyBlocked;
        hitTime = HitDuration;
    }

    private void LateUpdate()
    {
        if (falling || status == null || spriteRenderer == null) return;
        float attackProgress = 1 - attackTime / attackDuration;
        float hitProgress = 1 - hitTime / HitDuration;
        float windupEnd = windupDistance > 0f ? .28f : 0f;
        float windup = attackProgress < windupEnd
            ? Mathf.SmoothStep(0f, windupDistance, attackProgress / windupEnd)
            : Mathf.SmoothStep(windupDistance, 0f, Mathf.InverseLerp(windupEnd, .45f, attackProgress));
        float lunge = Mathf.Sin(Mathf.InverseLerp(windupEnd, 1f, attackProgress) * Mathf.PI) * lungeDistance;
        float guard = Mathf.Sin((1f - guardTime / GuardDuration) * Mathf.PI);
        float recoil = Mathf.Sin(hitProgress * Mathf.PI) * (blocked ? .11f : .24f);
        float castWeight = debuffCastTime > 0f ? Mathf.Sin(debuffCastTime / DebuffCastDuration * Mathf.PI) : 0f;
        transform.localPosition = basePosition + new Vector3(direction * (lunge - windup - recoil), .20f * castWeight, 0f);

        float phase = Time.time * breathingSpeed + direction;
        float breathing = .5f - .5f * Mathf.Cos(phase);
        float idleWeight = 1f - Mathf.Clamp01(attackTime / attackDuration + hitTime / HitDuration
            + guardTime / GuardDuration + debuffCastTime / DebuffCastDuration);
        float expansion = breathing * idleWeight;
        transform.localScale = new Vector3(1f + .003f * expansion, 1f + breathingHeight * expansion - .07f * guard - .5f * windup, 1f);
        transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(phase * .5f) * .22f * idleWeight + direction * 8f * castWeight);
        Color hitColor = blocked ? new Color(.60f, .84f, 1f) : new Color(1f, .52f, .47f);
        spriteRenderer.color = Color.Lerp(Color.white, hitColor, hitTime / HitDuration);
        attackTime = Mathf.Max(0, attackTime - Time.deltaTime);
        hitTime = Mathf.Max(0, hitTime - Time.deltaTime);
        guardTime = Mathf.Max(0, guardTime - Time.deltaTime);
        debuffCastTime = Mathf.Max(0, debuffCastTime - Time.deltaTime);
    }

    internal IEnumerator PlayDeath(bool fade)
    {
        falling = true;
        transform.localScale = Vector3.one;
        yield return AnimateFall(transform, direction, fade ? spriteRenderer : null);
    }

    internal static IEnumerator AnimateFall(Transform body, float facing, SpriteRenderer fadeSprite = null)
    {
        const float duration = .46f;
        Vector3 start = body.localPosition;
        Quaternion rotation = body.localRotation;
        for (float time = 0; time < duration && body != null; time += Time.deltaTime)
        {
            float progress = time / duration;
            float fall = Mathf.SmoothStep(0f, 1f, progress);
            body.localPosition = start + new Vector3(-facing * .28f * fall, -.12f * fall, 0f);
            body.localRotation = rotation * Quaternion.Euler(0, 0, facing * 82f * fall);
            if (fadeSprite != null)
                fadeSprite.color = new Color(1, 1, 1, 1 - Mathf.InverseLerp(.52f, 1f, progress));
            yield return null;
        }

        if (body == null) yield break;
        body.localPosition = start + new Vector3(-facing * .28f, -.12f, 0f);
        body.localRotation = rotation * Quaternion.Euler(0, 0, facing * 82f);
        if (fadeSprite != null) fadeSprite.color = Color.clear;
    }

    private void ResetPose()
    {
        falling = false;
        attackTime = hitTime = guardTime = debuffCastTime = 0;
        transform.localPosition = basePosition;
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
        if (spriteRenderer != null) spriteRenderer.color = Color.white;
    }

    private void OnDisable() => ResetPose();
    private void OnDestroy() => Bind(null);
}
