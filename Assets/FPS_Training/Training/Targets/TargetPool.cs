using System.Collections.Generic;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 靶体对象池实现
    /// </summary>
    public class TargetPool : ITargetPool
    {
        private readonly Queue<ITarget> _pool = new Queue<ITarget>();
        private readonly GameObject _prefab;
        private readonly Transform _parent;

        public TargetPool(GameObject prefab, Transform parent = null)
        {
            _prefab = prefab;
            _parent = parent;
        }

        public ITarget Get()
        {
            while (_pool.Count > 0)
            {
                var t = _pool.Dequeue();
                if (t != null && !t.IsActive) return t;
            }
            return CreateNew();
        }

        public void Return(ITarget target)
        {
            if (target == null) return;
            _pool.Enqueue(target);
        }

        public void PreWarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                var t = CreateNew();
                t.Despawn();
                _pool.Enqueue(t);
            }
        }

        private ITarget CreateNew()
        {
            GameObject go;
            if (_prefab != null)
            {
                go = Object.Instantiate(_prefab, _parent);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.transform.SetParent(_parent);
                go.layer = LayerMask.NameToLayer("Target") >= 0
                    ? LayerMask.NameToLayer("Target")
                    : go.layer;
            }
            go.SetActive(false);
            var target = go.GetComponent<Target>();
            if (target == null) target = go.AddComponent<Target>();
            // 战术 AI 大脑（2026-10-20）：一律先挂上，档案不是 Tactical 时 OnSpawn 自行停用。
            // 挂在对象池创建期而非 Spawn 期：Spawner 每局都会重投靶，
            // 在生成路径上 AddComponent 会给每次生成都加一次组件获取开销。
            if (go.GetComponent<EnemyBrain>() == null) go.AddComponent<EnemyBrain>();
            return target;
        }
    }
}
