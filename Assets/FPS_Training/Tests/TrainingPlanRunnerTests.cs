using System.Collections.Generic;
using FPS_Training.Core.Time;
using FPS_Training.Data.Models;
using FPS_Training.Features.TrainingPlans;

namespace FPS_Training.Tests
{
    /// <summary>
    /// 训练计划执行器 + 计时服务的纯逻辑用例。
    /// 计划串场是"多节训练连跑"的骨架，且本轮删除了无调用方的 SkipStep 与 OnTimerEnd，
    /// 用断言固化剩余语义，避免后续误把两者加回来或改动推进顺序。
    /// </summary>
    [TestFixture]
    public class TrainingPlanRunnerTests
    {
        private static TrainingPlanDefinition MakePlan(int steps)
        {
            var plan = new TrainingPlanDefinition { Id = "p1", Name = "测试计划" };
            for (int i = 0; i < steps; i++)
                plan.Steps.Add(new TrainingPlanStep { ModeId = "static", DurationSec = 30f });
            return plan;
        }

        [Test]
        public void StartPlan_FiresFirstStep()
        {
            var runner = new TrainingPlanRunner();
            var started = new List<string>();
            runner.OnStepStarted += s => started.Add(s.ModeId);
            runner.StartPlan(MakePlan(2));
            Assert.AreEqual(1, started.Count);
            Assert.AreEqual(0, runner.CurrentStepIndex);
            Assert.IsTrue(runner.IsRunning);
        }

        [Test]
        public void NextStep_AdvancesThenCompletes()
        {
            var runner = new TrainingPlanRunner();
            bool completed = false;
            runner.OnPlanCompleted += _ => completed = true;
            runner.StartPlan(MakePlan(2));

            runner.NextStep();
            Assert.AreEqual(1, runner.CurrentStepIndex, "第一步后应推进到索引 1");
            Assert.IsFalse(completed);

            runner.NextStep();
            Assert.IsTrue(completed, "越过末步应触发计划完成");
            Assert.IsFalse(runner.IsRunning);
        }

        [Test]
        public void Abort_StopsPlan()
        {
            var runner = new TrainingPlanRunner();
            runner.StartPlan(MakePlan(3));
            runner.Abort();
            Assert.IsFalse(runner.IsRunning);
            int before = runner.CurrentStepIndex;
            runner.NextStep();
            Assert.AreEqual(before, runner.CurrentStepIndex, "中止后 NextStep 不应继续推进");
        }

        [Test]
        public void TimeService_CheckEnd_StopsTimerAtDuration()
        {
            var time = new TimeService();
            time.StartTimer();
            time.Tick(9f);
            time.CheckEnd(10f);
            Assert.IsFalse(time.IsPaused);
            Assert.AreEqual(9f, time.ElapsedSeconds, 1e-4f, "未到时不应停止计时");

            time.Tick(2f);
            time.CheckEnd(10f);
            time.Tick(5f);   // 已停止：再 Tick 不再累加
            Assert.AreEqual(11f, time.ElapsedSeconds, 1e-4f, "到时后应停止累加（CheckEnd 停表）");
        }

        [Test]
        public void TimeService_Pause_FreezesElapsed()
        {
            var time = new TimeService();
            time.StartTimer();
            time.Tick(3f);
            time.Pause();
            time.Tick(3f);
            Assert.AreEqual(3f, time.ElapsedSeconds, 1e-4f, "暂停期间不应累加");
            time.Resume();
            time.Tick(3f);
            Assert.AreEqual(6f, time.ElapsedSeconds, 1e-4f);
        }
    }
}
