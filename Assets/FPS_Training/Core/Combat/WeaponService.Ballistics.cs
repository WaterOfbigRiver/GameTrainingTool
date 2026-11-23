using FPS_Training.Core.Character;
using FPS_Training.Debugging;
using UnityEngine;

namespace FPS_Training.Core.Combat
{
    /// <summary>
    /// WeaponService 的「弹道」部分（T7 第二刀拆出的 partial，行为不变）：
    /// 姿态对扩散/后坐的影响、连发热度(bloom) 的采样口径、随机散布与三环同心随机后坐采样、
    /// 霰弹弹丸锥形散布采样、由相机前向合成弹道方向的 ComputeDirection、开火后的 ApplyRecoil，
    /// 以及必须与弹道同口径的准星张开 EffectiveSpreadDeg。
    ///
    /// 契约（改动前必读，武器设计文档 4.9 节）：EffectiveSpreadDeg 必须与 ComputeDirection 逐项同口径——
    ///  · 随机抖动：同乘 JitterSpreadScale × 姿态倍率 × jitterScale × bloom × magK；
    ///  · 随机后坐：取典型半径（RandomRecoilTypicalRatio）而非最大幅度，且不受姿态/magK 影响
    ///    （四周散布是训练核心，开镜也须保持完整幅度）；
    ///  · 呼吸抖动：同乘 magK 与 jitterScale，不受姿态倍率影响；
    ///  · 霰弹弹丸锥：不受 magK / 姿态影响；
    ///  · 确定性主后坐 _recoil 只按 0.15 折算进抖动项（压枪上飘本身不撑准星，也不随倍率缩放）。
    /// 状态字段集中声明在 WeaponService.cs（被弹道/开火/近战/换弹共用）。
    /// </summary>
    public partial class WeaponService
    {
        // ===== P4 姿态对弹道稳定性的影响（2026-10-10）=====
        // 蹲/趴降低扩散与后坐（趴最低），对齐真实 FPS 身法：站姿最不稳、趴姿最稳。
        private const float STANCE_SPREAD_STAND = 1f;
        private const float STANCE_SPREAD_CROUCH = 0.7f;
        private const float STANCE_SPREAD_PRONE = 0.45f;
        private const float STANCE_RECOIL_STAND = 1f;
        private const float STANCE_RECOIL_CROUCH = 0.8f;
        private const float STANCE_RECOIL_PRONE = 0.6f;

        // 随机散布（"抖动"）形状：以准星为中心的概率分布。
        // 垂直(上下)对称、范围大于水平(左右)——贴合"纵向抖动大、横向小"的真实手感；
        // 整体系数收敛原先等宽且偏大的散布（"范围太大"）。确定性主后座 _recoil（上飘/压枪训练核心）不在此列。
        private const float JitterSpreadScale = 0.6f;    // 整体散布缩小系数

        // ===== 连发热度（bloom）：点射抖动小、持续连发抖动变大，上限即设置的抖动值 =====
        private const float BloomPerShot = 0.1f;        // 每发热度增量：连续开火 10 发到顶（约 0.9s @700rpm）
        private const float BloomRecoverSec = 0.7f;     // 停火后从顶回到底所需秒数
        private const float BloomCoolGraceSec = 0.15f;  // 停火判定宽限：距上一发超过此值才开始回落（连发间隙不冷却）
        private const float BloomBaseFraction = 0.4f;   // 点射基线比例：热度 0 时抖动 = 设置值 × 0.4
        private const float JitterVertRatio = 1.0f;      // 垂直散布占比（上下对称）
        private const float JitterHorizRatio = 0.55f;    // 水平散布占比（< 垂直，满足"大于左右概率"）

        // ===== 随机后坐（RandomRecoil 武器）的三环同心分布 =====
        // 旧做法是 Pitch/Yaw 各自独立均匀采样（在 ±最大幅度 的矩形内均匀），
        // 导致中心占比很低（内 42% 椭圆区仅约 14% 命中），玩家感知"打不准"。
        // 改为按概率划分三个同心环：内圈 70% / 二环 20% / 三环 10%，中心密度显著提高。
        // 三把连发枪（机枪/突击步枪/冲锋枪，均 RandomRecoil=true）共用此分布，
        // 各枪"散布幅度"仍由 WeaponDef.RecoilPitchDeg/RecoilYawDeg 按后坐力区分。
        private const float Ring1Prob = 0.70f;   // 内圈命中占比
        private const float Ring2Prob = 0.20f;   // 二环命中占比
        private const float Ring3Prob = 0.10f;   // 三环（最外）命中占比
        private const float Ring1Radius = 0.42f; // 内圈外边界（归一化半径，1.0=武器最大散布）
        private const float Ring2Radius = 0.72f; // 二环外边界
        private const float Ring3Radius = 1.00f; // 三环外边界（= 武器最大散布）

        // 霰弹弹丸锥形散布的横向占比（横向半角 = PelletSpreadDeg × 本值），< 1 保持"纵向大于横向"。
        private const float PelletHorizRatio = 0.75f;

        // 随机后坐（三环同心分布）中"典型弹着"占最大幅度的比例——准星张开用，不参与实际弹道。
        // 三环分布（命中占比 70%/20%/10%、边界 0.42/0.72/1.0、环内按面积均匀取半径）的平均半径为
        //   E[r] = 0.70×0.28 + 0.20×0.583 + 0.10×0.868 ≈ 0.40
        // 取 0.45 让准星大致圈住七成弹着。直接用最大幅度（旧实现的做法）会把准星撑到恒定顶格：
        // 既高估散布（玩家觉得"准星骗人"），也让"开火张开 / 停火收回"的反馈彻底失效。
        private const float RandomRecoilTypicalRatio = 0.45f;

        /// <summary>当前姿态的扩散倍率（站/蹲/趴），控制器未注入时按站姿处理。</summary>
        private float StanceSpreadMul()
        {
            if (_controller == null) return STANCE_SPREAD_STAND;
            switch (_controller.CurrentStance)
            {
                case Stance.Crouch: return STANCE_SPREAD_CROUCH;
                case Stance.Prone: return STANCE_SPREAD_PRONE;
                default: return STANCE_SPREAD_STAND;
            }
        }
        /// <summary>当前姿态的后坐倍率（站/蹲/趴），控制器未注入时按站姿处理。</summary>
        private float StanceRecoilMul()
        {
            if (_controller == null) return STANCE_RECOIL_STAND;
            switch (_controller.CurrentStance)
            {
                case Stance.Crouch: return STANCE_RECOIL_CROUCH;
                case Stance.Prone: return STANCE_RECOIL_PRONE;
                default: return STANCE_RECOIL_STAND;
            }
        }

        /// <summary>
        /// Z1（2026-10-21）：移动射击散布倍率。仅当武器 <c>MovementInaccuracy &gt; 1</c> 且玩家确在移动时，
        /// 才把当前散布放大相应倍数；否则返回 1（恒等，旧行为）。
        /// 与 <see cref="ComputeDirection"/> 的 spread、<see cref="EffectiveSpreadDeg"/> 的 jitter 同口径相乘，
        /// 保证"准星张开"与"实际弹着"都反映移动惩罚。判定用 <c>IFPSController.HorizontalVelocity</c>
        /// （接口已暴露，无需给接口加成员；该向量静止时为 0，移动时非 0）。
        /// </summary>
        private float MovingSpreadMul()
        {
            if (_movementInaccuracy <= 1f) return 1f;          // 默认 1：不放大
            if (_controller == null) return 1f;
            if (_controller.HorizontalVelocity.magnitude <= MoveSpeedEps) return 1f; // 站定：不放大
            return _movementInaccuracy;
        }

        /// <summary>
        /// 准星张开用的"有效散布（度）"。必须与 <see cref="ComputeDirection"/> 的实际出弹散布同口径，
        /// 否则玩家会看到"准星张很大却很准 / 反之"。分项对齐如下（旧实现三项都与实际不一致）：
        ///  · 随机抖动：与实际同样乘 JitterSpreadScale、姿态倍率与 magK（=1/mag²，T5④ 补齐——
        ///    旧实现开镜后准星不收窄，与已乘 magK 的实际弹道脱节，表现为"开镜反而张得更大"）；
        ///  · 随机后坐（RandomRecoil）：取典型半径而非最大幅度（见 RandomRecoilTypicalRatio），
        ///    且与实际同样受 _recoilScale 缩放、不受姿态倍率影响、不乘 magK（四周散布是训练核心）；
        ///  · 呼吸抖动：与实际同样乘 magK（T5④）与 _jitterScale，不受姿态倍率影响（旧实现连姿态也乘了）；
        ///  · 霰弹弹丸锥：与实际同样不受 magK / 姿态倍率影响。
        /// 确定性主后坐 _recoil 只按 0.15 折算进"抖动"项，与实际一致（压枪上飘本身不撑准星）。
        /// 连发热度：随机抖动与随机后坐两项乘 JitterBloomMul()（点射 0.4 → 持续连发 1.0），准星张开随之变大。
        /// </summary>
        public float EffectiveSpreadDeg
        {
            get
            {
                // T8：ads_scale（内容包开镜收束系数，默认 1 = 与旧行为一致）乘进 magK
                float magK = _weapon.AdsScale / (_magnification * _magnification);
                float bloom = JitterBloomMul();
                float jitter = (_weapon.SpreadDeg + (_weapon.RandomRecoil ? 0f : _recoil * 0.15f))
                               * JitterSpreadScale * StanceSpreadMul() * _jitterScale * bloom * magK * MovingSpreadMul();
                float randomRecoil = _weapon.RandomRecoil
                    ? Mathf.Max(_weapon.RecoilPitchDeg, _weapon.RecoilYawDeg) * _recoilScale * RandomRecoilTypicalRatio * bloom
                    : 0f;
                return jitter + randomRecoil + _weapon.SwayAmplitudeDeg * _jitterScale * magK + _weapon.PelletSpreadDeg;
            }
        }

        /// <summary>
        /// 由相机前向叠加：后座上飘 + 呼吸抖动 + 随机扩散 + 水平随机后座。
        /// </summary>
        private Vector3 ComputeDirection(Transform cam)
        {
            // 倍率越高，抖动/散布角越小：magK=1/mag² 使世界角缩到 1/mag²，
            // 经倍镜缩小后的 FOV（1/mag），屏幕上的弹着三角随倍率进一步收窄
            // （倍镜越高越精确，误差范围缩小而非放大）。magK=1 即腰射，行为不变。
            // T8：内容包 ads_scale（开镜收束系数，默认 1 = 与旧行为一致）乘进 magK。
            // 注：仅缩放"随机抖动/散布"（呼吸 sway + 扩散 spread + 水平后座 yaw），
            // 确定性主后座 _recoil（上飘，压枪训练核心）保持物理真实、不缩放。
            float magK = _weapon.AdsScale / (_magnification * _magnification);
            var baseRot = cam.rotation;
            // 抖动倍率（设置 RecoilJitterScale）× 连发热度：只乘在随机散布 spread 上，
            // 0=无抖动（纯机械弹道，压枪基准），1=武器默认，3=三倍；连发热度使其从设置值×0.4 爬到设置值。后坐确定性分量不乘。
            var spread = (_weapon.SpreadDeg + _recoil * 0.15f) * StanceSpreadMul() * magK * JitterSpreadScale * _jitterScale * JitterBloomMul() * MovingSpreadMul();

            var swayPitch = Mathf.Sin(_swayPhase) * _weapon.SwayAmplitudeDeg * magK * _jitterScale;
            var swayYaw = Mathf.Cos(_swayPhase * 0.7f) * _weapon.SwayAmplitudeDeg * 0.6f * magK * _jitterScale;
            // 随机扩散：以准星为中心的概率分布——垂直(上下)对称、范围大于水平(左右)。
            var rndPitch = UnityEngine.Random.Range(-spread * JitterVertRatio, spread * JitterVertRatio);
            var rndYaw = UnityEngine.Random.Range(-spread * JitterHorizRatio, spread * JitterHorizRatio);
            // 后坐分量：
            // - 随机后坐武器（机枪等，WeaponDef.RandomRecoil=true）：每发垂直 ±RecoilPitchDeg、水平 ±RecoilYawDeg
            //   独立随机，围绕准星散开（纵向:横向≈60%:40%），无确定性上爬 → 弹着是"周围分布"云团而非向上的竖线。
            //   幅度乘连发热度：点射时环径 0.4×（准），持续连发爬到 1×（设置的散开幅度）。
            // - 其余武器：垂直沿用确定性累积上爬 _recoil（压枪训练核心），水平为 ±RecoilYawDeg 随机（同样随连发热度扩大）。
            float bloomMul = JitterBloomMul();
            float recoilPitch, recoilYaw;
            if (_weapon.RandomRecoil)
            {
                // 随机后坐：故意不乘 magK——否则开镜后分布被倍率平方压成几乎看不见。
                // 四周散布是训练核心，必须无论腰射/开镜都保持完整幅度（仅受后坐强度 _recoilScale 与连发热度控制）。
                // 2026-10-13：三环同心分布（内圈 50% / 二环 35% / 三环 15%），
                // 替代原先 Pitch/Yaw 各自独立的矩形均匀采样，显著提高中心占比。
                SampleRingOffset(_weapon.RecoilPitchDeg * _recoilScale * bloomMul,
                                 _weapon.RecoilYawDeg * _recoilScale * bloomMul,
                                 out recoilPitch, out recoilYaw);
            }
            else
            {
                recoilPitch = _recoil;
                recoilYaw = UnityEngine.Random.Range(-_weapon.RecoilYawDeg, _weapon.RecoilYawDeg) * magK * _recoilScale * bloomMul;
            }

            var pitch = swayPitch + rndPitch + recoilPitch;
            var yaw = swayYaw + rndYaw + recoilYaw;

            // 视线方向 = baseRot * Vector3.forward（Unity 相机 +Z 即视线）。
            // 后座/扩散在此基础上叠加：pitch = swayPitch + rndPitch + _recoil（_recoil 随开火单调递增）。
            // Euler(-x) 使 +Z 上抬（(0, sinx, cosx)），故取 Euler(-pitch) 让真实 FPS 后座使弹道上飘。
            // （2026-10-09 更正：此前基于"相机看本地 -Z"用 rot*Vector3.back + Euler(+pitch)，
            //   翻转约定移除后统一为 forward 基向量 + 负俯仰。）
            var rot = baseRot * Quaternion.Euler(-pitch, yaw, 0f);
            return rot * Vector3.forward;
        }

        private void ApplyRecoil()
        {
            // 连发热度：每开一发 +0.1（10 发到顶）；回落见 Tick（停火超过宽限才冷却）。
            // 对所有武器生效——半自动点射因发间停火自然冷却，热度始终贴近点射基线。
            _timeSinceShot = 0f;
            float prevBloom = _bloom;
            _bloom = Mathf.Min(1f, _bloom + BloomPerShot);
            _bloomPeak = Mathf.Max(_bloomPeak, _bloom);
            if (prevBloom < 1f && _bloom >= 1f)
                GameDebugger.Event("Weapon", $"连发热度到顶：已连发 10 发，抖动达设置值（{_jitterScale:0.##}x）——维持最大散布，停火后 {BloomRecoverSec:0.#}s 回落");
            // 随机后坐武器：后坐为每发独立随机抖动（无确定性累积上爬），跳过 _recoil 累加。
            if (_weapon.RandomRecoil) return;
            _recoil = Mathf.Min(_weapon.MaxRecoilDeg, _recoil + _weapon.RecoilPitchDeg * StanceRecoilMul() * _recoilScale);
        }

        /// <summary>连发热度对"随机散布/随机后坐环"的缩放：热度 0（点射）= 设置抖动值 × 0.4，热度 1（持续连发）= 设置抖动值 100%</summary>
        private float JitterBloomMul() => Mathf.Lerp(BloomBaseFraction, 1f, _bloom);

        /// <summary>
        /// 三环同心采样：先按 50%/35%/15% 的概率选环，再在该环带内按面积均匀取半径、角度均匀取方向，
        /// 最后按武器纵/横最大幅度缩放（纵向 maxPitch 更大 → 形成纵向略长的同心椭圆环）。
        /// 结果 pitch/yaw 均在 ±max* 范围内，且中心密度远高于旧的矩形均匀采样。
        /// </summary>
        private static void SampleRingOffset(float maxPitch, float maxYaw, out float pitch, out float yaw)
        {
            // 1) 按权重选环
            var u = UnityEngine.Random.value;
            float rIn, rOut;
            if (u < Ring1Prob) { rIn = 0f; rOut = Ring1Radius; }
            else if (u < Ring1Prob + Ring2Prob) { rIn = Ring1Radius; rOut = Ring2Radius; }
            else { rIn = Ring2Radius; rOut = Ring3Radius; }

            // 2) 环带内按面积均匀取半径（避免贴内边界堆积）：r = sqrt(lerp(rIn², rOut², t))
            var t = UnityEngine.Random.value;
            var r = Mathf.Sqrt(Mathf.Lerp(rIn * rIn, rOut * rOut, t));

            // 3) 角度均匀
            var ang = UnityEngine.Random.value * Mathf.PI * 2f;
            // 归一化坐标：水平 nx、垂直 ny，再按武器纵/横幅度缩放
            pitch = Mathf.Sin(ang) * r * maxPitch;
            yaw = Mathf.Cos(ang) * r * maxYaw;
        }

        /// <summary>
        /// 霰弹弹丸锥形散布：在半角 coneDeg 的锥内按面积均匀铺开（r=√t，避免圆心堆积），
        /// 纵向 = coneDeg，横向 = coneDeg × PelletHorizRatio（略窄，与其它枪"纵向大于横向"一致）。
        /// </summary>
        private static void SamplePelletCone(float coneDeg, out float pitch, out float yaw)
        {
            var r = Mathf.Sqrt(UnityEngine.Random.value) * coneDeg;
            var ang = UnityEngine.Random.value * Mathf.PI * 2f;
            pitch = Mathf.Sin(ang) * r;
            yaw = Mathf.Cos(ang) * r * PelletHorizRatio;
        }
    }
}
