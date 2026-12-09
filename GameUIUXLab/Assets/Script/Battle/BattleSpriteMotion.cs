using System.Collections;
using UnityEngine;

internal sealed class BattleSpriteMotion : MonoBehaviour
{
    private const float HitDuration = .21f;
    private const float GuardDuration = .34f;
    private const float DebuffCastDuration = .42f;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private float direction = 1f;
    [SerializeField, Min(.05f)] private float attackDuration = .26f;
    [SerializeField] private float lungeDistance = .42f;
    [SerializeField] private float windupDistance;
    [SerializeField] private float breathingSpeed = 2f;
    [SerializeField] private float breathingHeight = .009f;
    [SerializeField] private DeathPose[] deathPoses;
    [SerializeField] private ArmJoints attackArm;
    [SerializeField] private Vector2 attackWindupAngles;
    [SerializeField] private Vector2 attackStrikeAngles;
    [SerializeField] private ArmJoints shieldArm;
    [SerializeField] private Vector2 guardAngles;
    private SpriteRenderer[] artLayers;
    private CreatureStatus status;
    private Vector3 basePosition;
    private float attackTime;
    private float hitTime;
    private float guardTime;
    private float debuffCastTime;
    private bool blocked;
    private bool falling;

    [System.Serializable]
    private struct ArmJoints
    {
        public Transform Shoulder;
        public Transform Elbow;
        public Vector2 RestAngles;
    }

    [System.Serializable]
    private struct DeathPose
    {
        [Min(.01f)] public float Duration;
        public Vector2 Offset;
        public float Angle;
        [Range(.1f, 1f)] public float Height;
        [Range(0f, 1f)] public float Opacity;
    }

    private void Awake()
    {
        basePosition = transform.localPosition;
        artLayers = GetComponentsInChildren<SpriteRenderer>();
    }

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
        SetArtColor(Color.Lerp(Color.white, hitColor, hitTime / HitDuration));

        if (attackArm.Shoulder != null)
            SetArmPose(attackArm, GetSwingAngles(attackProgress));
        if (shieldArm.Shoulder != null)
        {
            float guardProgress = 1f - guardTime / GuardDuration;
            float raise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .28f, guardProgress));
            float lower = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.55f, 1f, guardProgress));
            SetArmPose(shieldArm, guardAngles * (raise * lower));
        }
        attackTime = Mathf.Max(0, attackTime - Time.deltaTime);
        hitTime = Mathf.Max(0, hitTime - Time.deltaTime);
        guardTime = Mathf.Max(0, guardTime - Time.deltaTime);
        debuffCastTime = Mathf.Max(0, debuffCastTime - Time.deltaTime);
    }

    private Vector2 GetSwingAngles(float progress)
    {
        const float windupEnd = .26f;
        const float strikeEnd = .49f;
        if (progress < windupEnd)
            return Vector2.Lerp(Vector2.zero, attackWindupAngles, Mathf.SmoothStep(0f, 1f, progress / windupEnd));
        if (progress < strikeEnd)
            return Vector2.Lerp(attackWindupAngles, attackStrikeAngles,
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(windupEnd, strikeEnd, progress)));
        return Vector2.Lerp(attackStrikeAngles, Vector2.zero,
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(strikeEnd, 1f, progress)));
    }

    private static void SetArmPose(ArmJoints arm, Vector2 angles)
    {
        if (arm.Shoulder != null) arm.Shoulder.localRotation = Quaternion.Euler(0f, 0f, arm.RestAngles.x + angles.x);
        if (arm.Elbow != null) arm.Elbow.localRotation = Quaternion.Euler(0f, 0f, arm.RestAngles.y + angles.y);
    }

    private void SetArtColor(Color color)
    {
        if (artLayers == null) return;
        foreach (SpriteRenderer layer in artLayers)
            if (layer != null) layer.color = color;
    }

    private void SetArtOpacity(float opacity) => SetArtColor(new Color(1f, 1f, 1f, opacity));

    internal IEnumerator PlayDeath(bool fade)
    {
        falling = true;
        transform.localScale = Vector3.one;
        if (deathPoses == null || deathPoses.Length == 0)
        {
            yield return AnimateFall(transform, direction, fade ? SetArtOpacity : null);
            yield break;
        }

        float angle = Mathf.DeltaAngle(0f, transform.localEulerAngles.z);
        float height = 1f;
        float opacity = spriteRenderer != null ? spriteRenderer.color.a : 1f;
        Vector3 position = transform.localPosition;
        foreach (DeathPose pose in deathPoses)
        {
            Vector3 destination = basePosition + (Vector3)pose.Offset;
            float duration = Mathf.Max(.01f, pose.Duration);
            for (float time = 0f; time < duration; time += Time.deltaTime)
            {
                float progress = Mathf.SmoothStep(0f, 1f, time / duration);
                ApplyDeathPose(Vector3.Lerp(position, destination, progress),
                    Mathf.LerpAngle(angle, pose.Angle, progress),
                    Mathf.Lerp(height, pose.Height, progress),
                    fade ? Mathf.Lerp(opacity, pose.Opacity, progress) : opacity);
                yield return null;
            }
            ApplyDeathPose(destination, pose.Angle, pose.Height, fade ? pose.Opacity : opacity);
            position = destination;
            angle = pose.Angle;
            height = pose.Height;
            if (fade) opacity = pose.Opacity;
        }
    }

    private void ApplyDeathPose(Vector3 position, float angle, float height, float opacity)
    {
        transform.localPosition = position;
        transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        transform.localScale = new Vector3(1f, height, 1f);
        SetArtOpacity(opacity);
    }

    internal static IEnumerator AnimateFall(Transform body, float facing, System.Action<float> setOpacity = null)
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
            setOpacity?.Invoke(1f - Mathf.InverseLerp(.52f, 1f, progress));
            yield return null;
        }

        if (body == null) yield break;
        body.localPosition = start + new Vector3(-facing * .28f, -.12f, 0f);
        body.localRotation = rotation * Quaternion.Euler(0, 0, facing * 82f);
        setOpacity?.Invoke(0f);
    }

    private void ResetPose()
    {
        falling = false;
        attackTime = hitTime = guardTime = debuffCastTime = 0;
        transform.localPosition = basePosition;
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
        SetArmPose(attackArm, Vector2.zero);
        SetArmPose(shieldArm, Vector2.zero);
        SetArtColor(Color.white);
    }

    private void OnDisable() => ResetPose();
    private void OnDestroy() => Bind(null);
}
