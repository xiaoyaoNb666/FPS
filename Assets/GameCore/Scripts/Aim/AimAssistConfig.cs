using UnityEngine;

namespace GameCore
{
    /// <summary>
    /// 辅助瞄准配置（ScriptableObject）。
    /// 右键 Create/GameCore/Aim Assist Config 创建资产，调参不用改代码，也方便云端热更覆盖。
    /// </summary>
    [CreateAssetMenu(fileName = "AimAssistConfig", menuName = "GameCore/Aim Assist Config")]
    public class AimAssistConfig : ScriptableObject
    {
        [Header("总开关")]
        [Tooltip("是否启用辅助瞄准")]
        public bool enabled = false;

        [Header("力度")]
        [Tooltip("吸附力度 0~1，越小越不明显。和平精英手游约 0.05~0.12")]
        [Range(0f, 1f)] public float strength = 0.08f;

        [Tooltip("平滑系数：越大越跟手，越小越柔和")]
        [Range(0.05f, 1f)] public float smoothing = 0.35f;

        [Header("触发范围")]
        [Tooltip("准星周围多少度以内有敌人才吸附（很小，避免乱吸）")]
        [Range(1f, 30f)] public float detectionAngleDeg = 6f;

        [Tooltip("最大吸附距离（米）")]
        public float maxDistance = 60f;

        [Header("触发条件")]
        [Tooltip("是否只在按住开火时才吸附")]
        public bool onlyWhenFiring = false;

        [Tooltip("瞄准点：0=身体中心 1=头部 2=胸口")]
        [Range(0, 2)] public int targetPoint = 0;

        [Tooltip("俯仰角限制（度）")]
        public float pitchClamp = 89f;

        /// <summary>运行时从云端 JSON 覆盖参数（热更用），只覆盖提供的字段</summary>
        public void OverrideFrom(AimAssistConfig other)
        {
            if (other == null) return;
            enabled = other.enabled;
            strength = other.strength;
            smoothing = other.smoothing;
            detectionAngleDeg = other.detectionAngleDeg;
            maxDistance = other.maxDistance;
            onlyWhenFiring = other.onlyWhenFiring;
            targetPoint = other.targetPoint;
        }
    }
}
