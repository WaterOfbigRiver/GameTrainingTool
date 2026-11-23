using FPS_Training.Boot;
using FPS_Training.Training.Targets;
using FPS_Training.Tests;
using UnityEngine;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 启动链路冒烟：在 Editor（无头）下跑 GameBootstrap 的启动路径（Awake → Initialize），
    /// 断言地面与主相机确实被创建出来。
    ///
    /// 背景（防回归）："整屏空白、连地平都没有"的根因是启动在**地面创建之前**抛异常
    /// —— ProjectSettings/TagManager.asset 缺 MainCamera 标签，
    /// 导致 ServiceRegistration.CreateFPSController() 的 cam.tag = "MainCamera" 抛 UnityException，
    /// 中断 Initialize()，地面/灯光/掩体全部没建。本测试即守住该缺陷不再复发。
    /// </summary>
    [TestFixture]
    public class BootSmokeTests
    {
        [Test]
        public void Bootstrap_Initialize_BuildsGroundAndCamera()
        {
            // 注意：GameObject 必须保持"激活"——GameObject.Find 只查找激活对象，
            // 而地面（Ground）是 EnvironmentBuilder 挂到本对象 transform 下的子物体。
            var go = new GameObject("BootSmoke");
            // 2026-10-20 F6：在 Bootstrap 初始化之前先订阅玩家受击事件，验证初始化不会用 `=` 整体覆盖
            // （旧实现会清掉 HUD 经 `+=` 的订阅，造成"被打没反应"且 HUD 回调悬空）。
            int hits = 0;
            System.Action<Target.PlayerDamageInfo> myHit = _ => hits++;
            Target.OnPlayerDamaged += myHit;
            try
            {
                // 活动对象上 AddComponent 通常会立即触发 Awake（其内部调用 Initialize()）。
                var boot = go.AddComponent<GameBootstrap>();
                // 若编辑器未自动触发 Awake（编辑器差异），则显式补一次，
                // 确保启动确实执行、且只执行一次（避免重复注册服务/重复建地面）。
                if (GameObject.Find("Ground") == null)
                    boot.Initialize();

                // 触发受击事件：我们的订阅必须仍在（未被 = 覆盖）
                Target.OnPlayerDamaged?.Invoke(
                    new Target.PlayerDamageInfo { Amount = 1f });
                Assert.GreaterOrEqual(hits, 1, "Bootstrap 初始化不得用 = 覆盖 OnPlayerDamaged（F6 双轨清订隐患）");
            }
            catch (System.Exception ex)
            {
                Assert.Fail($"GameBootstrap 启动（Awake → Initialize）抛异常：{ex.GetType().Name}：{ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                // 仅退订受击订阅；go 的销毁移到 Ground/Camera 检查之后（Ground 是 go 的子物体，提前销毁会让检查为假阴性）
                Target.OnPlayerDamaged -= myHit;
            }

            // 注意：必须在销毁 go 之前检查 Ground/Camera——Ground 是 go 的子物体，提前销毁会误判缺失
            var ground = GameObject.Find("Ground");
            Assert.IsTrue(ground != null, "启动后未创建 Ground 对象（地面缺失 → 整屏空白）");

            var cam = Camera.main;
            Assert.IsTrue(cam != null, "启动后未创建主相机（Camera.main 为 null → 整屏空白）");

            if (ground != null)
                Assert.IsTrue(ground.transform.localScale.x > 100f, "地面尺寸异常（可能不可见）");

            if (go != null) Object.DestroyImmediate(go);
        }
    }
}
