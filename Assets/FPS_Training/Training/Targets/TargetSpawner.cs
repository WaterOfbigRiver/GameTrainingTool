using System.Collections.Generic;
using FPS_Training.Core.Time;
using FPS_Training.Data.Models;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 靶体生成器实现
    /// </summary>
    public class TargetSpawner : ITargetSpawner
    {
        private readonly ITargetPool _pool;
        private readonly Transform _spawnOrigin;
        private readonly ITimeService _time;   // 会话时钟：下发给靶做反应计时（暂停冻结，与窗口口径一致）
        private SpawnConfig _config;
        private readonly List<ITarget> _active = new List<ITarget>();
        // 生成扇形半角已迁入 SpawnConfig.SpawnArcHalfDeg（默认 70°，可按场景覆盖），
        // 便于不同场景收窄扇形以匹配 FOV 视野（±45°），避免约 1/3 靶生成在屏外。
        // 靶体外观（由设置页经 SetAppearance 下发；默认白、原尺寸）
        private Color _targetColor = Color.white;
        private float _sizeScale = 1f;
        // 当前激活人物皮肤（靶体人形）：null = 内置程序化外观（default）。由设置页经 SetCharacterSkin 下发。
        private SkinDef _characterSkin;

        // 最小间距（米）：避免多个靶重叠/互相遮挡；重试上限防止在窄区域死循环
        private const float MinGap = 2.5f;
        private const int MaxSpawnTries = 8;

        // 波浪补靶状态（2026-10-18 自测精度项）：本局已投放总数（含初始，额度判定用）+
        // 下一次允许"节奏补靶"的时刻。Configure（每局一次）重置。
        private int _deployedTotal;
        private float _nextRespawnAt;

        public TargetSpawner(ITargetPool pool, Transform spawnOrigin, ITimeService time = null)
        {
            _pool = pool;
            _spawnOrigin = spawnOrigin;
            _time = time;
            _config = SpawnConfig.Default;
        }

        public void Configure(SpawnConfig config)
        {
            _config = config;
            // 新局新账本：投放额度计数与波浪补靶节奏时钟随每局配置重置
            _deployedTotal = 0;
            _nextRespawnAt = 0f;
            // 活动半径未配置（<=0）时套用默认 18m：各模式用 `new SpawnConfig{...}` 直接构造时
            // 不会带 RoamRadius，若不兜底就等于"没有边界"，移动靶仍会一路跑出训练场。
            if (_config.RoamRadius <= 0f)
            {
                _config.RoamRadius = SpawnConfig.Default.RoamRadius;
                _config.RecycleOutOfRange = true;
            }
            // 生成扇形半角未配置（<=0）时套用默认 70°：各模式用 `new SpawnConfig{...}` 直接构造时
            // 不会带该字段，若不兜底 Random.Range(-0,0) 会把所有靶生成在正前方一条线上。
            if (_config.SpawnArcHalfDeg <= 0f)
                _config.SpawnArcHalfDeg = SpawnConfig.Default.SpawnArcHalfDeg;
        }

        /// <summary>D8（2026-10-21）：运行期只改速度，不动 _deployedTotal / _nextRespawnAt（见接口注释）。</summary>
        public void SetSpeed(float speed)
        {
            _config.Speed = speed;
        }

        public int ActiveCount => _active.Count;

        /// <summary>靶体生成成功事件：把本次生成世界坐标广播给"生成方向预告"HUD（无订阅者时零开销）。</summary>
        public event System.Action<Vector3> OnTargetSpawned;

        public ITarget SpawnNext()
        {
            // 投放额度（DeployQuota>0）：本局投放总数达到额度后不再新增（"打完额度即清场"）。
            // 静默返回 null——调用方（MaintainTargetCount / 各模式补靶）对 null 均有终止处理。
            if (_config.DeployQuota > 0 && _deployedTotal >= _config.DeployQuota) return null;
            if (_active.Count >= _config.MaxActive) return null;

            var target = _pool.Get();
            if (target == null)
            {
                GameDebugger.Warn("Spawn", $"SpawnNext: 对象池返回 null（active={_active.Count}/{_config.MaxActive}），本帧不补靶");
                return null;
            }

            var skinSizeScale = _characterSkin != null ? _characterSkin.SizeScale : 1f;
            var size = UnityEngine.Random.Range(_config.MinSize, _config.MaxSize) * _sizeScale * skinSizeScale;
            var pos = PickSpawnPosition(size);
            // 靶型多样性：ProfilePool 非空时每次生成随机抽一个（综合训练混编 站/蹲/趴/移动/攻击），
            // 并受 AggressiveRatio 限制同屏攻击靶数量（攻击型占比是核心难度参数，见计划 6.4-1）。
            var profile = PickProfile();
            target.SetProfile(profile);
            target.SetRole(_config.Role);   // 阵营（默认 Enemy；人质救援按配置生成无辜者）
            target.SetColor(_targetColor);
            // 下发会话时钟：反应计时用会话时钟而非 Time.time——暂停（GamePause 冻结，不动
            // timeScale）期间 Time.time 照走而会话时钟冻结，旧口径会把暂停时长算进反应时
            //（2026-10-18 实锤：自测反应轮均 3.6~5.2s、反应分恒 0）
            target.SetReactionClock(_time);
            // 传入活动半径：移动靶跑出软边界会折返、跑出硬边界会被回收补靶
            target.Spawn(pos, size, _config.Speed, _config.RecycleOutOfRange ? _config.RoamRadius : 0f, _characterSkin);
            _active.Add(target);

            // 靶位诊断：与玩家位置/朝向对照，验证靶确实生成在"视线前方扇形"内（baseYaw±70°、距离区间内）。
            var origin = _spawnOrigin != null ? _spawnOrigin.position : Vector3.zero;
            var to = pos - origin; to.y = 0f;
            float dist = to.magnitude;
            float relYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - (_spawnOrigin != null ? _spawnOrigin.eulerAngles.y : 0f);
            while (relYaw > 180f) relYaw -= 360f;
            while (relYaw < -180f) relYaw += 360f;
            GameDebugger.Event("Spawn",
                $"生成靶 #{_active.Count}/{_config.MaxActive} go={(target as Component)?.name ?? "?"} pos={GameDebugger.Fmt(pos)} size={size:F2} speed={_config.Speed} | "
                + $"距玩家={dist:F2}m(配置 {_config.MinDistance}~{_config.MaxDistance}) 相对玩家偏航={relYaw:F1}°(扇形±{_config.SpawnArcHalfDeg}°) profile={_config.Profile}");
            if (dist < _config.MinDistance - 0.5f || dist > _config.MaxDistance + 0.5f)
                GameDebugger.Warn("Spawn", $"靶距离 {dist:F2}m 超出配置区间 [{_config.MinDistance},{_config.MaxDistance}]（容差0.5），位置选择异常");
            if (Mathf.Abs(relYaw) > _config.SpawnArcHalfDeg + 1f)
                GameDebugger.Warn("Spawn", $"靶相对偏航 {relYaw:F1}° 超出扇形 ±{_config.SpawnArcHalfDeg}°，生成到了身后/侧后？");

            target.OnTargetDespawned += OnTargetDespawned;
            _deployedTotal++;   // 投放额度计数（含初始投放，Configure 时清零）
            // 生成方向预告：成功路径末尾广播生成坐标（flick 同帧多靶会连续触发，HUD 槽位池循环承接）
            OnTargetSpawned?.Invoke(pos);
            return target;
        }

        /// <summary>
        /// 抽取本次生成的靶型档案：
        /// - ProfilePool 为空 → 直接用 Profile；
        /// - 否则随机抽一个，但同屏攻击靶达到配额（floor(MaxActive × AggressiveRatio)，至少 1）后
        ///   只抽非攻击型（配额 <=0 表示不限）。
        /// 作用：把"攻击型靶占比"从"池里放几种"变成可量化调的难度参数——旧口径下全员随机，
        /// 运气差时同屏全是攻击靶，开阔地 9~12 秒即阵亡。
        /// </summary>
        private TargetProfile PickProfile()
        {
            var pool = _config.ProfilePool;
            if (pool == null || pool.Count == 0) return _config.Profile;

            bool aggressiveAllowed = true;
            if (_config.AggressiveRatio > 0f)
            {
                int quota = Mathf.Max(1, Mathf.FloorToInt(_config.MaxActive * Mathf.Clamp01(_config.AggressiveRatio)));
                aggressiveAllowed = CountAggressive() < quota;
            }
            if (aggressiveAllowed)
                return pool[UnityEngine.Random.Range(0, pool.Count)];

            // 配额已满：只在非攻击型档案里抽（最多重试 pool.Count 次；池内全是攻击型时接受原结果）
            for (int i = 0; i < pool.Count; i++)
            {
                var candidate = pool[UnityEngine.Random.Range(0, pool.Count)];
                if (!candidate.Aggressive) return candidate;
            }
            return pool[UnityEngine.Random.Range(0, pool.Count)];
        }

        /// <summary>当前活跃靶中的攻击型数量（供 AggressiveRatio 配额判定）。</summary>
        private int CountAggressive()
        {
            int n = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                var t = _active[i];
                if (t != null && t.IsActive && t.IsAggressive) n++;
            }
            return n;
        }

        /// <summary>
        /// 维持活跃靶数：默认（RespawnDelaySec<=0）出现空位即补满（击杀即补，static/track 等旧口径）；
        /// 波浪补靶（RespawnDelaySec>0，2026-10-18 自测精度项）——空位按节奏逐个补回（带随机抖动，
        /// 场面有"越打越少"的消长感），场上活靶 ≤ MinAlive 时跳过延迟立即快速补（保证始终有靶可打）；
        /// 投放额度（DeployQuota）在 SpawnNext 内统一拦截，投满后不再新增。
        /// </summary>
        public void MaintainTargetCount()
        {
            if (_config.RespawnDelaySec <= 0f)
            {
                while (_active.Count < _config.MaxActive)
                {
                    if (SpawnNext() == null) break;
                }
                return;
            }
            // 波浪补靶：低于保底线 → 立即补（每帧至多 1 个，连续几帧补回，避免同帧满投突兀）
            if (_active.Count <= _config.MinAlive)
            {
                if (_active.Count < _config.MaxActive) SpawnNext();
                return;
            }
            // 高于保底线：按节奏逐个补（±20% 随机抖动让补靶不那么机械）
            if (_active.Count >= _config.MaxActive) return;
            if (Time.time < _nextRespawnAt) return;
            if (SpawnNext() != null)
                _nextRespawnAt = Time.time + _config.RespawnDelaySec * UnityEngine.Random.Range(0.8f, 1.2f);
        }

        /// <summary>
        /// 选落点：前向扇形随机，并与已活跃靶保持最小间距（避免重叠/互相遮挡）。
        /// 重试上限 MaxSpawnTries 次；超限则接受最后一次落点，保证补靶不被阻塞。
        /// </summary>
        private Vector3 PickSpawnPosition(float size)
        {
            var origin = _spawnOrigin != null ? _spawnOrigin.position : Vector3.zero;
            // 玩家"前" = 相机视线方向 = spawnOrigin.forward（相机挂在玩家 CameraRig 下、不翻转，
            // 与玩家 GO 同向），靶体生成在玩家视线前方（而非背后）。
            var fwdDir = _spawnOrigin != null ? _spawnOrigin.forward : Vector3.forward;
            var baseYaw = Mathf.Atan2(fwdDir.x, fwdDir.z) * Mathf.Rad2Deg;

            var pos = origin;
            for (int i = 0; i < MaxSpawnTries; i++)
            {
                var distance = UnityEngine.Random.Range(_config.MinDistance, _config.MaxDistance);
                var angle = baseYaw + UnityEngine.Random.Range(-_config.SpawnArcHalfDeg, _config.SpawnArcHalfDeg);
                pos = origin + Quaternion.Euler(0, angle, 0) * Vector3.forward * distance;
                // 2026-10-12：旧注释按"球体半径"算（pos.y = 0.5*size）只对 0.5m 球刚对，靶实际是
                // 人形（腿部 Cube 中心 local y=-0.34、高 0.5 → 脚底 local y=-0.59），原写法让脚
                // 沉到地下 ~9cm，"跳跃假人"只看到上半身在抖而脚下不动（玩家反馈「跳跃还是隐藏」）。
                // 改用人形脚底偏移 0.59*size，脚踩在地面 y=0。
                pos.y = size * 0.59f;
                // 除与活跃靶保持间距外，还要避开掩体/障碍：生成在墙里的靶会"半身入墙"，
                // 随移动时隐时现（玩家看到的就是穿模 + 一闪一闪）。
                if (IsFarEnough(pos) && !OverlapsEnvironment(pos, size)) break;
            }
            return pos;
        }

        /// <summary>落点是否与 Environment 层（掩体/障碍/房屋）重叠；层未定义时视为不重叠。</summary>
        private bool OverlapsEnvironment(Vector3 pos, float size)
        {
            int layer = LayerMask.NameToLayer("Environment");
            if (layer < 0) return false;
            return Physics.CheckSphere(pos, Mathf.Max(0.2f, size * 0.25f),
                1 << layer, QueryTriggerInteraction.Ignore);
        }

        /// <summary>与所有活跃靶的距离是否都 ≥ MinGap</summary>
        private bool IsFarEnough(Vector3 pos)
        {
            for (int i = 0; i < _active.Count; i++)
            {
                var t = _active[i];
                if (t == null || !t.IsActive) continue;
                if ((t.Position - pos).sqrMagnitude < MinGap * MinGap) return false;
            }
            return true;
        }

        public void SetAppearance(Color color, float sizeScale)
        {
            _targetColor = color;
            _sizeScale = Mathf.Max(0.1f, sizeScale);
        }

        public void SetCharacterSkin(SkinDef skin)
        {
            _characterSkin = skin;   // null = 回落内置程序化外观（default）
        }

        public void DespawnAll()
        {
            foreach (var t in _active.ToArray())
            {
                t.OnTargetDespawned -= OnTargetDespawned;
                t.Despawn();
                _pool.Return(t);
            }
            _active.Clear();
        }

        private void OnTargetDespawned(ITarget target)
        {
            target.OnTargetDespawned -= OnTargetDespawned;
            _active.Remove(target);
            _pool.Return(target);
        }
    }
}
