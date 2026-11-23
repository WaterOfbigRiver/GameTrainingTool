using FPS_Training.Data;
using FPS_Training.Debugging;
using FPS_Training.Training.Targets;
using UnityEngine;
using UnityEngine.UI;

namespace FPS_Training.UI.Views
{
    /// <summary>
    /// TrainingHUDView 的「玩家血条与受击反馈」部分（T7 第二刀拆出的 partial，行为不变）：
    /// 血条（惰性构建，按血量阈值配色 + 重击时的缩放冲击）、受伤瞬间的三重视觉反馈
    /// （屏幕红 overlay / 上下左右四条红色 vignette / 中央掉血飘字）、受击来源与来向提示。
    ///
    /// 衰减全部由 SetPlayerHealth 每帧推进——主循环每帧都会调它，故本文件不需要自己的 Update。
    /// 本块的节点都是惰性构建（首次调用才建），不在 BuildUI 内，
    /// 因此语言重建 Rebuild 不会把它们连同清掉（与顶栏/武器栏的一次性状态不同）。
    /// </summary>
    public partial class TrainingHUDView
    {
        // —— 玩家生命值（被攻击型靶扣减）的 HUD 血条，首次调用时惰性构建 ——
        private RectTransform _hpBar;
        private Image _hpFill;
        private Text _hpText;
        // 2026-10-12（计划 6.4-2 玩家被击中的掉血效果）：受伤瞬间的视觉反馈——
        //  ① 屏幕红色全屏 overlay：半透红色淡出（"屏幕一红"的瞬间反馈）；
        //  ② 屏幕边缘红色 vignette（上/下/左/右四条红色横/竖条），比中心 overlay 明显得多；
        //  ③ 屏幕中央飘出 "-X" 掉血数字（向上漂 + 淡出），让"掉多少血"一眼可见；
        //  ④ 血条填充色短期变红，让掉血事件在 HUD 血条上也有"被击中"的爆点。
        // 衰减由 SetPlayerHealth 每帧推进（每帧都会被 TrainingLoopController 调一次，无需另起 Update）。
        private RectTransform _hitOverlay;
        private Image _hitOverlayImg;
        // 屏幕边缘红色 vignette（4 块 Image：上/下/左/右，alpha 受 _hitFlashT 驱动）
        private Image[] _vignetteEdges;            // 0=上 1=下 2=左 3=右
        // 屏幕中央掉血飘字：受击瞬间浮现"-X"，向上漂 + 淡出
        private Text _damagePopup;
        private RectTransform _damagePopupRt;
        private float _damagePopupT;               // 飘字动画剩余时间（秒）；<=0 表示无飘字
        private float _damagePopupLast;            // 本次飘字显示的数值（避免每帧重设 text）
        private const float DAMAGE_POPUP_DURATION = 0.85f;
        private const float DAMAGE_POPUP_RISE = 60f;   // 飘字向上漂的像素距离
        // 受击来源与来向（调试提示用）：OnPlayerDamaged 事件在受击瞬间写入，飘字显示时读取。
        private Target.PlayerDamageSource _lastDamageSource;
        private string _lastDamageDirLabel = "";
        private bool _damageEventWired;
        // 受击来源/来向的小字提示（"被枪击·前右" / "被撞击·左"），随飘字一同淡出。
        private Text _damageHint;
        private RectTransform _damageHintRt;
        // 视觉常量
        private float _lastPlayerHp = -1f;        // -1 标记首次调用不视为掉血
        private float _lastDamageDelta;           // 本帧受击伤害（用于飘字显示）
        private float _hitFlashT;                 // 剩余衰减时间（秒）；<=0 表示无闪
        private const float HIT_FLASH_DURATION = 0.65f;        // 比旧值 0.45 略长，给玩家更多反应时间
        private const float HIT_FLASH_MAX_ALPHA = 0.55f;       // 比旧值 0.42 更红，中心 overlay 真的能"看见"
        private const float HIT_VIGNETTE_MAX_ALPHA = 0.85f;    // 边缘 vignette 接近不透明，最显眼的"被打"信号
        // 2026-10-12 重击阈值：单次伤害 ≥ 此值视为"重击"（车撞人 35、霰弹贴脸、攻击型靶近距），
        // 触发更强反馈：overlay 更深、vignette 更厚、飘字更大更久、血条"缩放一拳"。
        private const float HEAVY_HIT_THRESHOLD = 20f;
        // 重击叠加常量
        private const float HEAVY_OVERLAY_ALPHA = 0.78f;   // 普通 0.55 → 重击 0.78
        private const float HEAVY_VIGNETTE_ALPHA = 0.95f;  // 普通 0.85 → 重击 0.95
        private const float HEAVY_POPUP_FONT_SIZE = 80f;   // 普通 56 → 重击 80
        private const float HEAVY_POPUP_DURATION = 1.20f;  // 普通 0.85s → 重击 1.20s
        private const float NORMAL_POPUP_FONT_SIZE = 56f;
        private const float NORMAL_POPUP_DURATION = 0.85f;
        private const float HP_BAR_PUNCH_DURATION = 0.25f; // 血条"缩放一拳"动画时长
        private float _hpBarPunchT;               // 血条 punch 动画剩余时间（秒）
        // 2026-10-12：本次受伤用的飘字字号/持续时间（重击 80/1.20s，普通 56/0.85s），触发飘字后写入。
        private float _lastPopupFontSize;
        private float _lastPopupDuration;
        // 视觉色
        private static readonly Color HitOverlayColor = new Color(1f, 0.18f, 0.18f, 1f);   // 偏鲜红的受击色
        private static readonly Color HitBarColor = new Color(1f, 0.35f, 0.30f);            // 血条闪红时的填充色
        private static readonly Color HitVignetteColor = new Color(1f, 0.15f, 0.15f, 1f);    // vignette 红，比 overlay 偏暗以避免糊住全屏
        private static readonly Color DamagePopupColor = new Color(1f, 0.95f, 0.85f, 1f);   // 偏暖白底，让 "-X" 数字在红屏上仍可读

        public void SetPlayerHealth(float hp, float maxHp)
        {
            if (_hpBar == null) BuildHealthUI();
            if (_hitOverlay == null) BuildHitOverlay();
            if (_vignetteEdges == null) BuildHitVignette();
            if (_damagePopup == null) BuildDamagePopup();
            EnsureDamageEventWired();
            if (_hpBar == null) return;
            // 受伤判定：HP 下降 >0.5 即视为一次掉血事件，重置闪红计时。
            // 用 0.5 阈值防同一帧多次 0 伤害或浮点误差造成的假触发。
            if (_lastPlayerHp >= 0f && hp + 0.5f < _lastPlayerHp)
            {
                // 受到的伤害越大、闪得越久（HIT_FLASH_DURATION~0.85s 上限），让"重击"反馈比"擦伤"明显。
                float lost = _lastPlayerHp - hp;
                _lastDamageDelta = lost;
                // 2026-10-12 HP 变化日志：区分"数据没掉血"与"血条没刷新"——
                // 若伤害发生但此日志缺失 → SetPlayerHealth 没被调/实例不对；若日志有但血条没变 → 渲染问题。
                GameDebugger.Event("HUD",
                    $"[HP] {_lastPlayerHp:F1} → {hp:F1} (Δ-{lost:F1}) 填充={Mathf.Clamp01(hp / Mathf.Max(1f, maxHp)):P0}");
                _hitFlashT = Mathf.Clamp(HIT_FLASH_DURATION + lost * 0.012f, HIT_FLASH_DURATION, 0.85f);
                // 2026-10-12 重击（车撞人 35HP / 霰弹贴脸）放大反馈：飘字更大更久、overlay 更深、vignette 更厚、血条 punch。
                bool isHeavy = lost >= HEAVY_HIT_THRESHOLD;
                _lastPopupFontSize = isHeavy ? HEAVY_POPUP_FONT_SIZE : NORMAL_POPUP_FONT_SIZE;
                _lastPopupDuration = isHeavy ? HEAVY_POPUP_DURATION : NORMAL_POPUP_DURATION;
                _damagePopupT = _lastPopupDuration;
                if (isHeavy) _hpBarPunchT = HP_BAR_PUNCH_DURATION;     // 重击血条"缩放一拳"
            }
            _lastPlayerHp = hp;

            float ratio = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
            // 2026-10-12：锚点宽度驱动填充（替代 Image.Filled.fillAmount，后者无 sprite 时不生效）。
            // 可用宽 = 条宽 - 左右各 2px 内缩；30/100 → 1/3 黄、其余透明只露边框。
            if (_hpFill != null)
            {
                var frt = _hpFill.rectTransform;
                var s = frt.sizeDelta;
                s.x = Mathf.Max(0f, (_hpBar.rect.width - 4f) * ratio);
                frt.sizeDelta = s;
            }
            // 基础配色（按血量阈值）；闪红期叠加鲜红——用 Lerp 让闪红从鲜红平滑回到基础色。
            // 2026-10-15：满血段由金黄改为绿色（用户要求"血条绿色"）；黄/红低血量警示段保留。
            Color baseColor = ratio > 0.5f ? new Color(0.35f, 0.85f, 0.40f) : (ratio > 0.25f ? Color.yellow : Color.red);
            // 2026-10-12：重击期间基础色也强制压成红（避免"闪红期外显示绿色"造成"血已经掉很多但条还绿"的错觉）
            if (_hitFlashT > 0f && _lastDamageDelta >= HEAVY_HIT_THRESHOLD) baseColor = Color.red;
            float flashRatio = _hitFlashT > 0f ? Mathf.Clamp01(_hitFlashT / HIT_FLASH_DURATION) : 0f;
            _hpFill.color = Color.Lerp(baseColor, HitBarColor, flashRatio);
            _hpText.text = $"HP {Mathf.CeilToInt(hp)}/{Mathf.CeilToInt(maxHp)}";

            // 2026-10-12 血条"缩放一拳"（重击时）：1.0 → 1.18 → 1.0 弹性回弹，anchor 在左上角故用 anchoredPosition 修正位移避免"瞬移"。
            if (_hpBar != null && _hpBarPunchT > 0f)
            {
                float t = 1f - Mathf.Clamp01(_hpBarPunchT / HP_BAR_PUNCH_DURATION);   // 0→1 推进
                // 半正弦曲线：t=0.5 时达到峰值 1.18，t=0/1 时为 1.0
                float scale = 1f + 0.18f * Mathf.Sin(t * Mathf.PI);
                _hpBar.localScale = new Vector3(scale, scale, 1f);
            }
            else if (_hpBar != null)
            {
                _hpBar.localScale = Vector3.one;
            }

            // 屏幕红 overlay 推进衰减。
            // 2026-10-12：重击时 alpha 上限从 0.55 提到 0.78，让"被打飞"真的红屏。
            float overlayCap = (_lastDamageDelta >= HEAVY_HIT_THRESHOLD) ? HEAVY_OVERLAY_ALPHA : HIT_FLASH_MAX_ALPHA;
            if (_hitOverlayImg != null)
            {
                float a = flashRatio * overlayCap;
                var c = HitOverlayColor;
                c.a = a;
                _hitOverlayImg.color = c;
                if (_hitOverlay.gameObject.activeSelf != (a > 0f))
                    _hitOverlay.gameObject.SetActive(a > 0f);
            }
            // 屏幕边缘红色 vignette 推进衰减（比中心 overlay 更显眼，是"被打中"的主信号）。
            // 2026-10-12：重击时 vignette 上限从 0.85 提到 0.95，接近不透明。
            if (_vignetteEdges != null)
            {
                float vigCap = (_lastDamageDelta >= HEAVY_HIT_THRESHOLD) ? HEAVY_VIGNETTE_ALPHA : HIT_VIGNETTE_MAX_ALPHA;
                float va = flashRatio * vigCap;
                var vc = HitVignetteColor;
                vc.a = va;
                for (int i = 0; i < _vignetteEdges.Length; i++)
                    if (_vignetteEdges[i] != null) _vignetteEdges[i].color = vc;
            }
            // 屏幕中央掉血飘字：受击瞬间浮现"-X"，向上漂 + 淡出；下方小字标"被枪击/被撞击 + 来向"。
            if (_damagePopup != null && _damagePopupT > 0f)
            {
                // 2026-10-12：动画时长按"是否重击"使用不同值（普 0.85s / 重 1.20s），飘字大小同步切换。
                float dur = _lastPopupDuration > 0f ? _lastPopupDuration : NORMAL_POPUP_DURATION;
                float tNorm = 1f - Mathf.Clamp01(_damagePopupT / dur);   // 0→1 推进
                if (!Mathf.Approximately(_damagePopupLast, _lastDamageDelta))
                {
                    _damagePopup.text = $"-{Mathf.CeilToInt(_lastDamageDelta)}";
                    _damagePopupLast = _lastDamageDelta;
                    _damagePopup.fontSize = Mathf.RoundToInt(_lastPopupFontSize);
                    // 重击时飘字用更亮的红色（鲜红→白底）以提高对比
                    var heavyColor = new Color(1f, 0.6f, 0.6f, 1f);
                    _damagePopup.color = (_lastDamageDelta >= HEAVY_HIT_THRESHOLD) ? heavyColor : DamagePopupColor;
                    // 来源/来向小字随数值一并刷新：枪击 vs 撞击 + 相对玩家朝向（前/后/左/右/复合）
                    string src = _lastDamageSource == Target.PlayerDamageSource.Collision ? Localization.Tr("被撞击") : Localization.Tr("被枪击");
                    _damageHint.text = _lastDamageDirLabel.Length > 0 ? $"{src}·{_lastDamageDirLabel}" : src;
                }
                var pc = _damagePopup.color;
                pc.a = 1f - tNorm;                                                    // 整体淡出
                _damagePopup.color = pc;
                // 起始在屏幕中央偏下，向上漂 DAMAGE_POPUP_RISE 像素（用 anchoredPosition 局部空间）
                _damagePopupRt.anchoredPosition = new Vector2(0f, -40f + DAMAGE_POPUP_RISE * tNorm);
                if (_damagePopup.gameObject.activeSelf != true) _damagePopup.gameObject.SetActive(true);
                // 小字提示：比飘字略低、同步淡出
                if (_damageHint != null)
                {
                    var hc = DamagePopupColor;
                    hc.a = (1f - tNorm) * 0.9f;
                    _damageHint.color = hc;
                    _damageHintRt.anchoredPosition = new Vector2(0f, -90f + DAMAGE_POPUP_RISE * tNorm);
                    if (_damageHint.gameObject.activeSelf != true) _damageHint.gameObject.SetActive(true);
                }
            }
            else if (_damagePopup != null && _damagePopup.gameObject.activeSelf)
            {
                _damagePopup.gameObject.SetActive(false);
                if (_damageHint != null && _damageHint.gameObject.activeSelf) _damageHint.gameObject.SetActive(false);
            }

            if (_hitFlashT > 0f) _hitFlashT = Mathf.Max(0f, _hitFlashT - Time.deltaTime);
            if (_damagePopupT > 0f) _damagePopupT = Mathf.Max(0f, _damagePopupT - Time.deltaTime);
            if (_hpBarPunchT > 0f) _hpBarPunchT = Mathf.Max(0f, _hpBarPunchT - Time.deltaTime);
        }

        /// <summary>屏幕红色 overlay：全屏 Image，alpha 由 SetPlayerHealth 控制。
        /// 挂在 HUD Root 的最顶层（sibling last），保证盖在所有 HUD 元素之上。
        /// 不参与 Raycast（raycastTarget=false），避免挡住开火/点击。</summary>
        private void BuildHitOverlay()
        {
            if (Root == null) return;
            var go = new GameObject("HitOverlay", typeof(RectTransform));
            _hitOverlay = go.GetComponent<RectTransform>();
            _hitOverlay.SetParent(Root, false);
            _hitOverlay.anchorMin = Vector2.zero;
            _hitOverlay.anchorMax = Vector2.one;
            _hitOverlay.pivot = new Vector2(0.5f, 0.5f);
            _hitOverlay.anchoredPosition = Vector2.zero;
            _hitOverlay.sizeDelta = Vector2.zero;
            _hitOverlay.SetAsLastSibling();   // 始终在最上

            _hitOverlayImg = go.AddComponent<Image>();
            _hitOverlayImg.color = new Color(HitOverlayColor.r, HitOverlayColor.g, HitOverlayColor.b, 0f);
            _hitOverlayImg.raycastTarget = false;
            _hitOverlay.gameObject.SetActive(false);
        }

        /// <summary>屏幕边缘红色 vignette：上/下/左/右 4 块红色横/竖条，alpha 跟着 _hitFlashT 走。
        /// 比中心 overlay 显眼得多——玩家在画面任何位置都能秒辨"挨打了"。</summary>
        private void BuildHitVignette()
        {
            if (Root == null) return;
            _vignetteEdges = new Image[4];
            // 边缘条宽（占屏幕高度/宽度的比例，调大更"沉浸"，调小更"克制"）
            const float edgeThicknessFrac = 0.10f;
            // 上
            _vignetteEdges[0] = CreateEdge("HitVignetteTop",
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), edgeThicknessFrac, true);
            // 下
            _vignetteEdges[1] = CreateEdge("HitVignetteBottom",
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), edgeThicknessFrac, true);
            // 左
            _vignetteEdges[2] = CreateEdge("HitVignetteLeft",
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), edgeThicknessFrac, false);
            // 右
            _vignetteEdges[3] = CreateEdge("HitVignetteRight",
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), edgeThicknessFrac, false);
            // 拖到 HitOverlay 之下、HUD 其他元素之上（sibling 倒数第二）
            if (_hitOverlay != null) _hitOverlay.SetAsLastSibling();
            for (int i = 0; i < _vignetteEdges.Length; i++)
                if (_vignetteEdges[i] != null) _vignetteEdges[i].transform.SetAsLastSibling();
            if (_hitOverlay != null) _hitOverlay.SetAsLastSibling();   // overlay 仍然压顶
        }

        /// <summary>单条 vignette 边。horizontal=true 时长度=全宽、厚度取屏幕高×frac；反之亦然。</summary>
        private Image CreateEdge(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            float thicknessFrac, bool horizontal)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(Root, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = Vector2.zero;
            // 尺寸：horiz=全宽×屏幕高×frac；vert=屏幕宽×frac×全高
            if (horizontal) rt.sizeDelta = new Vector2(0f, 0f);   // anchor 占满整条水平，sizeDelta=0 即全宽
            else rt.sizeDelta = new Vector2(0f, 0f);
            // 厚度：通过 offsetMin/offsetMax 在 anchored 端按比例缩进
            if (horizontal)
            {
                // 上下两条：上贴顶 / 下贴底
                bool isTop = pivot.y > 0.5f;
                int thicknessPx = Mathf.RoundToInt(Screen.height * thicknessFrac);
                if (isTop) { rt.offsetMin = new Vector2(0f, -thicknessPx); rt.offsetMax = new Vector2(0f, 0f); }
                else       { rt.offsetMin = new Vector2(0f, 0f);        rt.offsetMax = new Vector2(0f, thicknessPx); }
            }
            else
            {
                bool isLeft = pivot.x < 0.5f;
                int thicknessPx = Mathf.RoundToInt(Screen.width * thicknessFrac);
                if (isLeft) { rt.offsetMin = new Vector2(0f, 0f);      rt.offsetMax = new Vector2(thicknessPx, 0f); }
                else        { rt.offsetMin = new Vector2(-thicknessPx, 0f); rt.offsetMax = new Vector2(0f, 0f); }
            }
            var img = go.AddComponent<Image>();
            img.color = new Color(HitVignetteColor.r, HitVignetteColor.g, HitVignetteColor.b, 0f);
            img.raycastTarget = false;
            return img;
        }

        /// <summary>屏幕中央掉血飘字：受击瞬间浮现 "-X"，向上漂 + 淡出。Sizing 用大字号 + Outline 模拟加粗。</summary>
        private void BuildDamagePopup()
        {
            if (Root == null) return;
            var go = new GameObject("DamagePopup", typeof(RectTransform));
            _damagePopupRt = go.GetComponent<RectTransform>();
            _damagePopupRt.SetParent(Root, false);
            _damagePopupRt.anchorMin = new Vector2(0.5f, 0.5f);
            _damagePopupRt.anchorMax = new Vector2(0.5f, 0.5f);
            _damagePopupRt.pivot = new Vector2(0.5f, 0.5f);
            _damagePopupRt.sizeDelta = new Vector2(280f, 100f);
            _damagePopupRt.anchoredPosition = new Vector2(0f, -40f);

            _damagePopup = go.AddComponent<Text>();
            _damagePopup.font = UITheme.BodyFont;
            _damagePopup.fontSize = 56;
            _damagePopup.alignment = TextAnchor.MiddleCenter;
            _damagePopup.fontStyle = FontStyle.Bold;
            _damagePopup.color = new Color(DamagePopupColor.r, DamagePopupColor.g, DamagePopupColor.b, 0f);
            _damagePopup.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0.6f, 0f, 0f, 1f);   // 暗红描边
            outline.effectDistance = new Vector2(2f, -2f);
            _damagePopup.gameObject.SetActive(false);
        }

        /// <summary>受击来源/来向小字（"被枪击·前右" / "被撞击·左"），调试用：区分枪击与撞击、并提示来向。</summary>
        private void BuildDamageHint()
        {
            if (Root == null) return;
            var go = new GameObject("DamageHint", typeof(RectTransform));
            _damageHintRt = go.GetComponent<RectTransform>();
            _damageHintRt.SetParent(Root, false);
            _damageHintRt.anchorMin = new Vector2(0.5f, 0.5f);
            _damageHintRt.anchorMax = new Vector2(0.5f, 0.5f);
            _damageHintRt.pivot = new Vector2(0.5f, 0.5f);
            _damageHintRt.sizeDelta = new Vector2(360f, 40f);
            _damageHintRt.anchoredPosition = new Vector2(0f, -90f);
            _damageHint = go.AddComponent<Text>();
            _damageHint.font = UITheme.BodyFont;
            _damageHint.fontSize = 24;
            _damageHint.alignment = TextAnchor.MiddleCenter;
            _damageHint.fontStyle = FontStyle.Bold;
            _damageHint.color = new Color(DamagePopupColor.r, DamagePopupColor.g, DamagePopupColor.b, 0f);
            _damageHint.raycastTarget = false;
            _damageHint.gameObject.SetActive(false);
        }

        /// <summary>一次性订阅玩家受击事件（语言切换 Rebuild 时 BuildUI 重跑，用 _damageEventWired 防重复订阅）。
        /// 仅记录来源类型与来向，真正的掉血闪屏/飘字仍在 SetPlayerHealth（HP 下降）里触发，二者同帧发生、数值一致。</summary>
        private void EnsureDamageEventWired()
        {
            if (_damageEventWired) return;
            _damageEventWired = true;
            if (_damageHint == null) BuildDamageHint();
            Target.OnPlayerDamaged += OnPlayerDamagedEvent;
        }

        /// <summary>
        /// 2026-10-20 修复（F6）：订阅的是静态委托 Target.OnPlayerDamaged，视图销毁时必须退订，
        /// 否则 GameObject 被销毁后回调仍挂在静态字段上（悬空引用 + 内存泄漏 + 派发到已死实例）。
        /// 同时复位 _damageEventWired，便于重建后重新接线。
        /// </summary>
        private void OnDestroy()
        {
            Target.OnPlayerDamaged -= OnPlayerDamagedEvent;
            _damageEventWired = false;
        }

        private void OnPlayerDamagedEvent(Target.PlayerDamageInfo info)
        {
            _lastDamageSource = info.Source;
            _lastDamageDirLabel = DamageDirLabel(info.OriginWorldPos);
        }

        /// <summary>把伤害来源世界坐标换算成相对玩家（相机）朝向的口语方向（前/后/左/右 + 复合），调试提示用。</summary>
        private static string DamageDirLabel(Vector3 originWorldPos)
        {
            var pt = Target.PlayerTransform;
            if (pt == null) return "";
            Vector3 to = originWorldPos - pt.position;
            if (to.sqrMagnitude < 1e-6f) return "";
            float f = Vector3.Dot(to, pt.forward);   // >0 在玩家前方
            float r = Vector3.Dot(to, pt.right);     // >0 在玩家右侧
            string vert = f >= 0f ? Localization.Tr("前") : Localization.Tr("后");
            string horiz = r >= 0f ? Localization.Tr("右") : Localization.Tr("左");
            // 某一分量占绝对主导时只报单方向，否则报复合方向（如前右/后左）
            if (Mathf.Abs(f) > Mathf.Abs(r) * 2.5f) return vert;
            if (Mathf.Abs(r) > Mathf.Abs(f) * 2.5f) return horiz;
            return vert + horiz;
        }

        private void BuildHealthUI()
        {
            if (Root == null) return;
            var bar = new GameObject("HealthBar", typeof(RectTransform));
            _hpBar = bar.GetComponent<RectTransform>();
            _hpBar.SetParent(Root, false);
            // 2026-10-12 血条放大：300×24 → 360×32（+60×8），更显眼。位置略下移避免与顶栏贴在一起。
            _hpBar.anchorMin = new Vector2(0f, 1f);
            _hpBar.anchorMax = new Vector2(0f, 1f);
            _hpBar.pivot = new Vector2(0f, 1f);
            _hpBar.anchoredPosition = new Vector2(20f, -96f);
            _hpBar.sizeDelta = new Vector2(360f, 32f);

            // 2026-10-12 边框：在血条外再加一层稍大的深色底（描边感），并把背景压暗一档，让填充色更"跳"。
            var outline = new GameObject("HealthBarOutline", typeof(Image));
            var outlineRt = outline.GetComponent<RectTransform>();
            outlineRt.SetParent(_hpBar, false);
            outlineRt.anchorMin = Vector2.zero; outlineRt.anchorMax = Vector2.one; outlineRt.pivot = new Vector2(0.5f, 0.5f);
            outlineRt.anchoredPosition = Vector2.zero; outlineRt.sizeDelta = new Vector2(4f, 4f);   // 外扩 2px
            outline.GetComponent<Image>().color = new Color(0.05f, 0.05f, 0.06f, 0.95f);

            var bg = new GameObject("HealthBarBg", typeof(Image));
            var bgRt = bg.GetComponent<RectTransform>();
            bgRt.SetParent(_hpBar, false);
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one; bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.anchoredPosition = Vector2.zero; bgRt.sizeDelta = Vector2.zero;
            // 2026-10-12：未填充部分透明（用户要求"血量 30/100 时只有 1/3 黄、其余空、仅边框可见"）。
            bg.GetComponent<Image>().color = new Color(0.15f, 0.15f, 0.17f, 0f);

            var fill = new GameObject("HealthBarFill", typeof(Image));
            _hpFill = fill.GetComponent<Image>();
            // 2026-10-12 修复"血条永远满格"：不再依赖 Image.Type.Filled——无 sprite 的 Filled 在
            // 本项目运行环境下 fillAmount 不生效（文本/颜色都更新但填充恒满）。改用锚点宽度驱动：
            // anchorMin/Max.x = 0（左锚点），每帧 sizeDelta.x = 可用宽 × ratio，行为完全确定性。
            var fillRt = fill.GetComponent<RectTransform>();
            fillRt.SetParent(_hpBar, false);
            fillRt.anchorMin = new Vector2(0f, 0f); fillRt.anchorMax = new Vector2(0f, 1f); fillRt.pivot = new Vector2(0f, 0.5f);
            // 左/下内缩 2px（与 outline 间隙匹配）；高度由 offsetMin.y=2 + offsetMax.y=-2 决定；
            // 宽度每帧由 SetPlayerHealth 按 ratio 驱动（sizeDelta.x）。
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(2f, -2f);
            fillRt.sizeDelta = new Vector2(0f, -4f);
            _hpFill.color = UITheme.Highlight;

            var txt = new GameObject("HealthText", typeof(Text));
            _hpText = txt.GetComponent<Text>();
            var txtRt = _hpText.rectTransform;
            txtRt.SetParent(_hpBar, false);
            txtRt.anchorMin = new Vector2(0.5f, 0.5f); txtRt.anchorMax = new Vector2(0.5f, 0.5f); txtRt.pivot = new Vector2(0.5f, 0.5f);
            // 2026-10-12：血条放大同步——文本框 360×32、字号 16→18、字体加粗。
            txtRt.anchoredPosition = Vector2.zero; txtRt.sizeDelta = new Vector2(360f, 32f);
            _hpText.font = UITheme.BodyFont;
            _hpText.alignment = TextAnchor.MiddleCenter;
            _hpText.fontSize = 18;
            _hpText.fontStyle = FontStyle.Bold;
            // 阴影：白字配深色阴影，浅色血条填充时仍可读
            var hs = _hpText.gameObject.GetComponent<Shadow>() ?? _hpText.gameObject.AddComponent<Shadow>();
            hs.effectColor = new Color(0f, 0f, 0f, 0.85f);
            hs.effectDistance = new Vector2(1f, -1f);
            _hpText.color = Color.white;
        }
    }
}
