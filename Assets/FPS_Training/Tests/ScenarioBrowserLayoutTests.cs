using System.Reflection;
using FPS_Training.UI.Views;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 训练库（ScenarioBrowserView）布局门禁（2026-10-22 排版修正回归）：
    /// ViewBase.CreatePanel 固定挂 Root，而 HostageRow/MapRow 旧代码误以为挂在详情面板下——
    /// 实际整行按屏幕中心摆放，叠在左侧场景列表上（用户截图实证「地图选项排版混乱」）。
    /// 本测试锁死四条几何契约：
    /// ① 人质行/地图行必须挂在 Detail 面板内（不得再经 _hostageRow.parent 兜回 Root）；
    /// ② 详情面板直接子级不得越出面板纵向边界（PanelHeight=800 → ±400）；
    /// ③ 地图下拉弹出位 = 地图按钮正下方（动态锚点，防止再硬编码飘位）；
    /// ④ 下拉遮罩必须是 Root 直接子级（遮罩须盖住详情面板，下拉又须盖住遮罩）。
    /// </summary>
    [TestFixture]
    public class ScenarioBrowserLayoutTests
    {
        private GameObject _viewGo;
        private ScenarioBrowserView _view;

        private static object FieldOf(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? obj.GetType().BaseType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(obj) : null;
        }

        /// <summary>EditMode 命令行下 Awake 不自动执行，反射调用幂等的 EnsureInitialized 强制构建 UI。</summary>
        private static void EnsureBuilt(ViewBase view)
        {
            var mi = typeof(ViewBase).GetMethod("EnsureInitialized", BindingFlags.NonPublic | BindingFlags.Instance);
            mi?.Invoke(view, null);
        }

        [SetUp]
        private void Setup()
        {
            _viewGo = new GameObject("ScenarioBrowserLayoutTest");
            _view = _viewGo.AddComponent<ScenarioBrowserView>();
            EnsureBuilt(_view);
        }

        private void Teardown()
        {
            if (_view != null)
            {
                var root = FieldOf(_view, "Root") as RectTransform;
                if (root != null) Object.DestroyImmediate(root.gameObject);
                Object.DestroyImmediate(_view);
                _view = null;
            }
            if (_viewGo != null)
            {
                Object.DestroyImmediate(_viewGo);
                _viewGo = null;
            }
        }

        private RectTransform DetailPanel() => FieldOf(_view, "_detailPanel") as RectTransform;
        private RectTransform RootRect() => FieldOf(_view, "Root") as RectTransform;

        [Test]
        public void MapRow_And_HostageRow_MustParentUnderDetailPanel()
        {
            try
            {
                var detail = DetailPanel();
                Assert.IsTrue(detail != null, "应能取到详情面板 _detailPanel");
                var mapRow = detail.Find("MapRow");
                Assert.IsTrue(mapRow != null, "MapRow 应是 Detail 面板的直接子级（挂在 Root 会叠到左侧列表上）");
                var hostageRow = detail.Find("HostageRow");
                Assert.IsTrue(hostageRow != null, "HostageRow 应是 Detail 面板的直接子级（同源 bug）");
                Assert.IsTrue(mapRow.parent == detail, "MapRow.parent 必须是 Detail");
                Assert.IsTrue(hostageRow.parent == detail, "HostageRow.parent 必须是 Detail");
            }
            finally { Teardown(); }
        }

        [Test]
        public void DetailPanelChildren_MustStayInsidePanelVerticalBounds()
        {
            try
            {
                var detail = DetailPanel();
                Assert.IsTrue(detail != null, "应能取到详情面板 _detailPanel");
                float half = detail.sizeDelta.y * 0.5f;   // PanelHeight/2 = 400
                foreach (Transform child in detail)
                {
                    var rt = (RectTransform)child;
                    // 本视图全部用中心锚点 + (0.5,0.5) pivot，越出量 = |y| + 高/2
                    float overflow = Mathf.Abs(rt.anchoredPosition.y) + rt.sizeDelta.y * 0.5f;
                    Assert.IsTrue(overflow <= half + 0.01f,
                        $"Detail 子级 {child.name} 纵向越出面板：|{rt.anchoredPosition.y}|+{rt.sizeDelta.y * 0.5f}={overflow} > {half}（面板装不下即排版失控）");
                }
            }
            finally { Teardown(); }
        }

        [Test]
        public void MapDropdown_AnchorsDirectlyBelowItsButton()
        {
            try
            {
                var root = RootRect();
                var btn = (FieldOf(_view, "_mapButton") as Component)?.transform as RectTransform;
                var dd = FieldOf(_view, "_mapDropdown") as RectTransform;
                Assert.IsTrue(root != null && btn != null && dd != null, "应能取到 Root / 地图按钮 / 下拉容器");
                // 独立复算按钮在 Root 坐标系的中心（沿父链累加 anchoredPosition，全中心锚点可直接相加）
                var sum = Vector2.zero;
                var t = btn;
                while (t != null && t != root) { sum += t.anchoredPosition; t = t.parent as RectTransform; }
                var expected = sum + new Vector2(0f, -btn.sizeDelta.y * 0.5f);
                Assert.AreEqual(expected.x, dd.anchoredPosition.x, 0.01f, "下拉应与按钮横向对齐");
                Assert.AreEqual(expected.y, dd.anchoredPosition.y, 0.01f, "下拉顶边应贴按钮底边");
            }
            finally { Teardown(); }
        }

        [Test]
        public void MapBlocker_MustBeDirectChildOfRoot()
        {
            try
            {
                var root = RootRect();
                var blocker = FieldOf(_view, "_mapBlocker") as GameObject;
                Assert.IsTrue(blocker != null, "应能取到下拉遮罩 _mapBlocker");
                Assert.IsTrue(blocker.transform.parent == root, "遮罩必须是 Root 直接子级，才能盖住详情面板（下拉经 SetAsLastSibling 再盖住遮罩）");
            }
            finally { Teardown(); }
        }
    }
}
