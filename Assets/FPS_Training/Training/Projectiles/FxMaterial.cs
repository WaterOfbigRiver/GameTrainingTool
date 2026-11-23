using UnityEngine;

namespace FPS_Training.Training.Projectiles
{
    /// <summary>
    /// 投掷物/特效的运行时材质工厂（2026-10-20 战术对抗）。
    ///
    /// 刻意不用 Standard 着色器：Target.Vitals.BuildHumanoid 里已踩过这个坑——
    /// 打包后 Standard 可能未被打进包，<c>Shader.Find("Standard")</c> 返回 null，
    /// 随后 <c>new Material(null)</c> 抛 ArgumentNullException。
    /// 这里统一改用 Sprites/Default（必被打包的基础着色器，且自带 alpha 混合），
    /// 平涂配色与项目"图元 + 纯色"的视觉风格一致。
    /// </summary>
    public static class FxMaterial
    {
        private static Shader _cached;

        private static Shader Safe
        {
            get
            {
                if (_cached != null) return _cached;
                _cached = Shader.Find("Sprites/Default") ?? Shader.Find("Hidden/Internal-Colored");
                return _cached;
            }
        }

        /// <summary>不透明材质（手雷本体 / 血包等实心物件）。</summary>
        public static Material Opaque(Color color)
        {
            var m = Safe != null ? new Material(Safe) : null;
            if (m == null) return null;
            m.color = new Color(color.r, color.g, color.b, 1f);
            return m;
        }

        /// <summary>半透明材质（烟雾团 / 爆炸闪光 / 警示环）。</summary>
        public static Material Transparent(Color color)
        {
            var m = Safe != null ? new Material(Safe) : null;
            if (m == null) return null;
            m.color = color;
            return m;
        }

        /// <summary>给已有 Renderer 套上材质并设色（缺省着色器缺失时只设色，不抛异常）。</summary>
        public static void Apply(Renderer r, Material m)
        {
            if (r == null || m == null) return;
            r.material = m;
        }
    }
}
