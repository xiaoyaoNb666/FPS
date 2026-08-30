using StarterAssets;
using UnityEngine;

namespace GameCore
{
    /// <summary>
    /// 和平精英式辅助瞄准：准星接近敌人时，把视角向目标方向移动极小一步。
    /// 不是自瞄——玩家鼠标/触屏仍是绝对主导，这里每帧只修正很小比例的偏差，帮新手跟枪。
    /// 数据来自 GameData；参数来自 AimAssistConfig（可被云端热更覆盖）。
    /// 执行顺序设为 100，确保在 FirstPersonController.LateUpdate（默认0）之后再叠加。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class AimAssist : MonoBehaviour
    {
        [Header("配置（留空则用内置默认值）")]
        public AimAssistConfig config;

        [Header("运行时只读状态")]
        [SerializeField] private bool hasTarget;
        [SerializeField] private string targetName;

        private GameData _data;
        private StarterAssetsInputs _input;
        private Transform _pitchTarget;

        // 缓动后的实际力度（平滑接近目标力度，避免突兀）
        private float _curStrength;
        private HealthComponent _lockedTarget;

        public bool HasTarget => hasTarget;
        public HealthComponent CurrentTarget => _lockedTarget;

        private void Awake()
        {
            _data = GetComponent<GameData>();
            _input = GetComponent<StarterAssetsInputs>();
            if (_data != null) _pitchTarget = _data.cameraPitchTarget;
        }

        private void LateUpdate()
        {
            hasTarget = false;

            // 没有配置或数据中心，直接返回
            if (config == null || _data == null) return;
            if (!config.enabled) { _curStrength = 0f; return; }

            // 只在开火时吸附
            if (config.onlyWhenFiring && (_input == null || !_input.shoot))
            {
                _curStrength = Mathf.MoveTowards(_curStrength, 0f, Time.deltaTime * 2f);
                _lockedTarget = null;
                return;
            }

            // 1. 找准星锥内最近敌人
            HealthComponent target = _data.FindNearestEnemyInCrosshair(
                config.detectionAngleDeg, config.maxDistance);

            if (target == null)
            {
                _lockedTarget = null;
                _curStrength = Mathf.MoveTowards(_curStrength, 0f, Time.deltaTime * 3f);
                return;
            }

            _lockedTarget = target;
            hasTarget = true;
            targetName = target.name;

            // 2. 选瞄准点
            Vector3 aimPoint;
            switch (config.targetPoint)
            {
                case 1: aimPoint = _data.GetTargetHead(target); break;
                case 2: aimPoint = _data.GetTargetCenter(target) + Vector3.up * 0.3f; break;
                default: aimPoint = _data.GetTargetCenter(target); break;
            }

            // 3. 计算需要的 yaw / pitch 角度增量（度）
            Vector2 delta = _data.GetAimDeltaDegrees(aimPoint);

            // 4. 距离因子：近强远弱
            float dist = Vector3.Distance(_data.GetLookOrigin(), aimPoint);
            float distFactor = Mathf.Clamp01(1f - dist / config.maxDistance);
            distFactor = Mathf.Clamp(distFactor, 0.3f, 1f);

            // 5. 力度缓动（进入/离开吸附范围时平滑过渡）
            float goalStrength = config.strength * distFactor;
            _curStrength = Mathf.Lerp(_curStrength, goalStrength, config.smoothing);

            // 每帧只把偏差修正一小步：step = 力度 * 平滑，典型 ≈ 0.08*0.35 ≈ 0.028
            float step = _curStrength * config.smoothing;
            float yawMove = delta.x * step;
            float pitchMove = delta.y * step;

            // 6. 施加偏航（玩家绕 Y 轴）
            transform.Rotate(Vector3.up, yawMove, Space.Self);

            // 7. 施加俯仰（相机跟随物的 local X）
            if (_pitchTarget != null)
            {
                Vector3 e = _pitchTarget.localEulerAngles;
                float pitch = NormalizeAngle(e.x);
                pitch = Mathf.Clamp(pitch + pitchMove, -config.pitchClamp, config.pitchClamp);
                _pitchTarget.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        /// <summary>把 0~360 的欧拉角转成 -180~180</summary>
        private static float NormalizeAngle(float a)
        {
            while (a > 180f) a -= 360f;
            while (a < -180f) a += 360f;
            return a;
        }

        // ---- 对外运行时接口（UI / 热更 / 调试用）----
        public void SetEnabled(bool v) { if (config != null) config.enabled = v; }
        public void SetStrength(float v) { if (config != null) config.strength = Mathf.Clamp01(v); }
    }
}
