using FPS_Training.Core.Combat;
using UnityEngine;

namespace FPS_Training.Training.Targets
{
    /// <summary>
    /// 挂在靶体各身体部件子物体上，标识该部件对应的命中部位（BodyPart），
    /// 供 ShootingService 命中后精确判定分区伤害（不再仅靠命中世界高度估算）。
    /// </summary>
    public class BodyPartMarker : MonoBehaviour
    {
        public BodyPart Part = BodyPart.Chest;
    }
}
