using System.Collections.Generic;
using UnityEngine;

namespace Godhome;

// NailSlash 在两次动画事件间启用攻击多边形。长帧里两次事件间可能没有物理步，
// 触发器收不到 Enter。只为启用瞬间碰到的换像杆补一次首击。
internal sealed class LeverContacts : MonoBehaviour
{
    private readonly List<tk2dSpriteAnimator> animators = new();
    private readonly List<Collider2D> hits = new();
    private readonly Dictionary<tk2dSpriteAnimator,
        (tk2dSpriteAnimationClip Clip, double Step, HeroController.ConfigGroup Group, StatueLever Lever)> pending = new();

    private void OnEnable()
    {
        foreach (var slash in HeroController.SilentInstance.GetComponentsInChildren<NailSlash>(true))
        {
            if (slash.TryGetComponent<tk2dSpriteAnimator>(out var animator))
            {
                animator.AnimationEventTriggeredEvent += OnStrike;
                animators.Add(animator);
            }
        }
    }

    private void OnDisable()
    {
        foreach (var animator in animators)
        {
            if (animator != null)
            {
                animator.AnimationEventTriggeredEvent -= OnStrike;
            }
        }
        animators.Clear();
        pending.Clear();
    }

    private static bool Blocked(HeroController hero) =>
        ModeController.Instance?.State != LoomState.Lobby || !Sanctum.Prepared || Sanctum.InteractionBlocked
        || Time.timeScale <= 0f || hero.cState.isPaused || GameManager.instance.IsGamePaused();

    private void LateUpdate()
    {
        // 暂停时物理时钟也会停，不能在恢复后把旧的接触当作新命中。
        if (pending.Count != 0 && Blocked(HeroController.SilentInstance))
        {
            pending.Clear();
        }
    }

    private void OnStrike(tk2dSpriteAnimator animator, tk2dSpriteAnimationClip clip, int frame)
    {
        if (clip.frames[frame].eventInfo == "Bounce")
        {
            return;
        }

        bool opened = pending.Remove(animator, out var start);
        var hero = HeroController.SilentInstance;
        if (Blocked(hero) || !animator.TryGetComponent<NailSlash>(out var slash) || !slash.isActiveAndEnabled)
        {
            return;
        }

        var damage = slash.EnemyDamager;
        if (damage == null || !damage.isActiveAndEnabled || damage.manualTrigger || damage.OnlyDamageEnemies)
        {
            return;
        }
        if (slash.IsSlashOut)
        {
            if (!slash.TryGetComponent<PolygonCollider2D>(out var poly) || !poly.isActiveAndEnabled)
            {
                return;
            }
            var filter = new ContactFilter2D { useTriggers = true };
            filter.SetLayerMask(Physics2D.GetLayerCollisionMask(poly.gameObject.layer));
            poly.Overlap(filter, hits);
            foreach (var hit in hits)
            {
                if (hit.TryGetComponent<StatueLever>(out var lever) && !Physics2D.GetIgnoreCollision(poly, hit))
                {
                    pending[animator] = (clip, Time.fixedTimeAsDouble, hero.CurrentConfigGroup, lever);
                }
            }
            hits.Clear();
        }
        else if (opened && start.Clip == clip && start.Step == Time.fixedTimeAsDouble
                 && start.Group == hero.CurrentConfigGroup && start.Lever != null && start.Lever.isActiveAndEnabled)
        {
            start.Lever.Hit(new HitInstance
            {
                Source = damage.gameObject,
                AttackType = damage.attackType,
                IsNailTag = DamageEnemies.IsNailAttackObject(damage.gameObject),
                IsFirstHit = true,
                Direction = damage.GetDirection(),
            });
        }
    }
}
