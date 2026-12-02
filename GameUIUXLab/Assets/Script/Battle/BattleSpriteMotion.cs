using System.Collections;
using UnityEngine;

internal sealed class BattleSpriteMotion : MonoBehaviour
{
    private const float AttackDuration = .26f;
    private const float HitDuration = .21f;
    private SpriteRenderer spriteRenderer;
    private CreatureStatus status;
    private Vector3 basePosition;
    private float direction;
    private float attackTime;
    private float hitTime;
    private bool blocked;
    private bool falling;

    internal static BattleSpriteMotion Attach(Transform owner, Sprite sprite, float height, float direction)
    {
        // Anchor breathing at the feet, so scaling the pose does not move it off the floor.
        var groundPivot = new GameObject("Battle Sprite Pivot").transform;
        groundPivot.SetParent(owner, false);
        groundPivot.localPosition = new Vector3(0, -.48f, -.05f);

        var renderer = new GameObject("Battle Sprite", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
        renderer.transform.SetParent(groundPivot, false);
        renderer.sprite = sprite;
        renderer.sortingOrder = 5;

        float scale = height / sprite.bounds.size.y;
        renderer.transform.localScale = Vector3.one * scale;
        renderer.transform.localPosition = Vector3.up * (-sprite.bounds.min.y * scale);

        var motion = groundPivot.gameObject.AddComponent<BattleSpriteMotion>();
        motion.spriteRenderer = renderer;
        motion.basePosition = groundPivot.localPosition;
        motion.direction = direction;
        if (owner.TryGetComponent(out MeshRenderer previousRenderer)) previousRenderer.enabled = false;
        return motion;
    }

    internal void Bind(CreatureStatus nextStatus)
    {
        if (status != null)
        {
            status.OnAttackStarted -= PlayAttack;
            status.OnDamageReceived -= PlayHit;
        }

        status = nextStatus;
        if (status != null)
        {
            status.OnAttackStarted += PlayAttack;
            status.OnDamageReceived += PlayHit;
        }
        ResetPose();
    }

    private void PlayAttack() => attackTime = AttackDuration;

    private void PlayHit(bool fullyBlocked)
    {
        blocked = fullyBlocked;
        hitTime = HitDuration;
    }

    private void LateUpdate()
    {
        if (falling) return;
        float attackProgress = 1 - attackTime / AttackDuration;
        float hitProgress = 1 - hitTime / HitDuration;
        float lunge = Mathf.Sin(attackProgress * Mathf.PI) * .52f;
        float recoil = Mathf.Sin(hitProgress * Mathf.PI) * (blocked ? .11f : .24f);
        transform.localPosition = basePosition + Vector3.right * (direction * (lunge - recoil));

        float phase = Time.time * (direction > 0 ? 2f : 2.65f) + direction;
        float breathing = .5f - .5f * Mathf.Cos(phase);
        float idleWeight = 1f - Mathf.Clamp01(attackTime / AttackDuration + hitTime / HitDuration);
        float expansion = breathing * idleWeight;
        transform.localScale = new Vector3(1f + .003f * expansion, 1f + .009f * expansion, 1f);
        transform.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(phase * .5f) * .22f * idleWeight);
        Color hitColor = blocked ? new Color(.60f, .84f, 1f) : new Color(1f, .52f, .47f);
        spriteRenderer.color = Color.Lerp(Color.white, hitColor, hitTime / HitDuration);
        attackTime = Mathf.Max(0, attackTime - Time.deltaTime);
        hitTime = Mathf.Max(0, hitTime - Time.deltaTime);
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
        attackTime = hitTime = 0;
        transform.localPosition = basePosition;
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
        if (spriteRenderer != null) spriteRenderer.color = Color.white;
    }

    private void OnDisable() => ResetPose();
    private void OnDestroy() => Bind(null);
}
