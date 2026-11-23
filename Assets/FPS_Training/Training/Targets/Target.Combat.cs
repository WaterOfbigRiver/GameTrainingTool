using System;
using FPS_Training.Core.Character;
using FPS_Training.Core.Combat;
using FPS_Training.Debugging;
using UnityEngine;
using GamePause = FPS_Training.Core.Time.GamePause;

namespace FPS_Training.Training.Targets
{
    /// <summary>Target 的攻击型开火（曳光 / 命中判定 / 伤害回调）+ 命中处理 / 部位分区 / 反应时。
    /// 从单体文件拆出的 partial，行为不变。</summary>
    public partial class Target
    {
        // —— 攻击型靶调参读取：档案字段 <=0 时回落到 AggressiveFireModel 默认档 ——
        private float DamageMin => _profile.DamageMin > 0f ? _profile.DamageMin : AggressiveFireModel.DefaultDamageMin;
        private float DamageMax => _profile.DamageMax > 0f ? _profile.DamageMax : AggressiveFireModel.DefaultDamageMax;
        private float FireIntervalMin => _profile.FireIntervalMin > 0f ? _profile.FireIntervalMin : AggressiveFireModel.DefaultIntervalMin;
        private float FireIntervalMax => _profile.FireIntervalMax > 0f ? _profile.FireIntervalMax : AggressiveFireModel.DefaultIntervalMax;
        private float FirstShotDelayMin => _profile.FirstShotDelayMin > 0f ? _profile.FirstShotDelayMin : AggressiveFireModel.DefaultFirstDelayMin;
        private float FirstShotDelayMax => _profile.FirstShotDelayMax > 0f ? _profile.FirstShotDelayMax : AggressiveFireModel.DefaultFirstDelayMax;

        /// <summary>
        /// 攻击型靶开火：从「眼部位置」（头部中心 + 当前朝向向前 0.10m）朝玩家躯干射击。
        /// 三层判定，逐层降低"必中必痛"：
        /// 1) 射线被 Environment 层（掩体/墙/房屋/车辆）挡住 → 短曳光止于遮挡点（橙色 0.12s），不扣血；
        /// 2) 无遮挡再按 <see cref="AggressiveFireModel"/> 掷命中率（距离/玩家移动/玩家姿态），
        ///    未命中 → 短曳光偏出目标（黄色 0.12s），不扣血；
        /// 3) 命中 → **长弹道**（红色 0.30s、0.05m 粗，按寿命淡出 alpha = 真·"子弹飞过来"）+ 按档案伤害区间扣血。
        ///
        /// 2026-10-12（计划 6.4-2 瞄准玩家）：开火前 Update 已用 RotateTowards 把靶身旋向玩家，
        /// 故 muzzle 在头部中心 + transform.forward * 0.1*size 即"面部眼睛前"——肉眼可见的"枪口"。
        /// </summary>
        /// <summary>
        /// 战术 AI 的开火入口（2026-10-20）：与攻击型靶完全同口径（掩体拦截 / 概率命中 / 长弹道），
        /// 只多乘一个档位命中率倍率（新兵 0.6 → 精英 1.0）。
        /// 刻意复用同一条链路而不另写一份：玩家看到的曳光、听到的判定、吃的伤害必须一致，
        /// 否则"战术敌人打的枪"和"普通攻击靶打的枪"手感会分裂。
        /// </summary>
        public void AiFire(float accuracyScale) => FireAtPlayer(accuracyScale);

        private void FireAtPlayer(float accuracyScale = 1f)
        {
            if (PlayerTransform == null) return;
            // 2026-10-20 人质局：扣火瞬间即暴露——掩体拦截/打偏也有可见曳光，
            // 由模式订阅本事件把标记隐藏期（浅蓝）的开火者强制变红，「蓝色身份不允许开火」。
            OnTargetFired?.Invoke(this);
            // 2026-10-12：muzzle 从"头顶"改为"眼睛前"（头部中心 + 当前朝向向前 0.10m*size），
            // 与 Update 里"持续面向玩家"的旋转配合，让弹道起点真正在头部而非身侧/脚下。
            var headCenter = transform.position + Vector3.up * (0.62f * _size * PostureHeightScale());
            var muzzle = headCenter + transform.forward * (0.10f * _size);
            var to = PlayerTransform.position + Vector3.up * 1f;

            int mask = EnvMask();
            if (mask != 0 && Physics.Linecast(muzzle, to, out var blockHit, mask, QueryTriggerInteraction.Ignore))
            {
                // 被掩体拦截：短指示曳光（0.12s、细线）到遮挡点，无伤
                OnEnemyTracer?.Invoke(muzzle, blockHit.point, new Color(1f, 0.55f, 0.2f), EnemyTracer.LifeSeconds);
                return;
            }

            float chance = AggressiveFireModel.Chance(
                Vector3.Distance(muzzle, to),
                PlayerSpeedProvider != null ? PlayerSpeedProvider() : 0f,
                PlayerStanceProvider != null ? PlayerStanceProvider() : Stance.Stand)
                * Mathf.Clamp01(accuracyScale);   // 战术档位倍率：普通攻击靶恒为 1，行为不变

            if (UnityEngine.Random.value >= chance)
            {
                // 打偏（玩家靠距离/移动/姿态规避）：短指示曳光（0.12s）偏出一段，无伤
                var miss = to + UnityEngine.Random.insideUnitSphere * 0.9f;
                OnEnemyTracer?.Invoke(muzzle, miss, new Color(1f, 0.85f, 0.3f), EnemyTracer.LifeSeconds);
                return;
            }

            // 命中：长弹道（0.30s、0.05m 粗、按剩余寿命 alpha 淡出）—— 真·"子弹飞过来"。
            OnEnemyTracer?.Invoke(muzzle, to, Color.red, EnemyTracer.TracerLifeSeconds);
            OnPlayerDamaged?.Invoke(new PlayerDamageInfo
            {
                Amount = UnityEngine.Random.Range(DamageMin, DamageMax),
                Source = PlayerDamageSource.Shot,
                OriginWorldPos = muzzle
            });
        }

        public bool OnHit(HitResult hit)
        {
            if (!_isActive || _dying) return false;

            var zone = hit.HitZone != BodyPart.None ? hit.HitZone : GetZone(hit.HitPoint);
            if (_profile.ExposedUpperOnly && zone == BodyPart.Leg)
                return false; // 暴露部位（探头）：腿部被掩体挡住，无效命中

            _hp -= hit.Damage;
            // 战术 AI：挨打要立刻被感知到（触发闪避/换位倾向），否则敌人会站着挨完整梭子
            if (_brain != null) _brain.NotifyHit();
            UpdateHpBar();
            SpawnDamageNumber(hit.HitPoint, hit.Damage);
            FlashBlood();
            OnTargetHit?.Invoke(this, hit);

            if (_hp <= 0f)
            {
                // 不直接消失：白闪 + 放大动画，让"击杀"清晰可见（0.09s 后由 Update 回收）
                ApplyColor(Color.white);
                _dying = true;
                _dyingT = 0f;
            }
            return true;
        }

        public BodyPart GetZone(Vector3 worldPoint)
        {
            // 命中高度兜底分区（精确分区优先走 BodyPartMarker）。
            // 身体近似半高 ≈ 0.68 * size，按世界高度映射：头/胸/腹/腿（臂在两侧由标记精确识别）。
            //
            // 2026-10-12 修正（计划 6.4-4）：两处姿态修正，此前蹲/趴靶的兜底分区会整体错位——
            //   ① 高度按姿态缩放（蹲 0.62 / 趴 0.3），否则趴姿靶几乎任何命中都被判成"头"；
            //   ② 沿"身体纵轴"而非世界 Y 取值：趴姿 bodyRoot 被旋转 90° 平躺，纵轴≈水平前向，
            //      此时再用世界 Y 会让整条身体落在同一区间（全部判成腿）。
            var h = 0.68f * _size * PostureHeightScale();
            var axis = _bodyRoot != null ? _bodyRoot.transform.up : Vector3.up;
            var y = Vector3.Dot(worldPoint - transform.position, axis);
            if (y > 0.42f * h) return BodyPart.Head;
            if (y > -0.02f * h) return BodyPart.Chest;
            if (y > -0.18f * h) return BodyPart.Abdomen;
            return BodyPart.Leg;
        }

        public float GetReactionMs()
        {
            // 2026-10-18 改会话时钟：与模式侧瞬现窗口（Time.ElapsedSeconds）同源口径，
            // 暂停（GamePause 冻结、不动 timeScale）期间不再把暂停时长算进反应时；
            // 无时钟注入（测试/手工构造）时兜底 Time.time 旧口径。
            if (_reactionClock != null) return (_reactionClock.ElapsedSeconds - _spawnStamp) * 1000f;
            return (Time.time - _spawnStamp) * 1000f;
        }

        /// <summary>
        /// 本次生成的序号（详见 <see cref="ITarget.SpawnSeq"/>）：在 <c>Spawn()</c> 里自增。
        /// 对象池复用的是同一个实例，只有 Spawn 才代表"新的一次生成"——
        /// 反应时去重必须以此为键，按实例去重会让循环复用场景（reflex）整局只采到一个样本。
        /// </summary>
        public int SpawnSeq => _spawnSeq;
    }
}
