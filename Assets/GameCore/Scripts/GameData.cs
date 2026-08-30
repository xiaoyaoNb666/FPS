using System.Collections.Generic;
using UnityEngine;

namespace GameCore
{
    /// <summary>
    /// 游戏数据获取中心 —— 统一提供所有游戏数据查询接口。
    /// 以后加新功能（辅助瞄准 / 透视 / 雷达 / 统计）直接调用本类，不重复写遍历逻辑。
    /// 纯查询，不修改任何游戏状态。
    /// 挂在本地玩家身上，自动识别所有带 HealthComponent 的目标（AI 敌人、联网玩家通用）。
    /// </summary>
    public class GameData : MonoBehaviour
    {
        [Header("本地引用（留空自动查找）")]
        [Tooltip("本地玩家的相机，用于准星射线与方向。留空自动用 MainCamera")]
        public Camera aimCamera;
        [Tooltip("俯仰旋转目标（Cinemachine 相机跟随物）。辅助瞄准会用到")]
        public Transform cameraPitchTarget;
        [Tooltip("视线遮挡层：这些层会挡住辅助瞄准（通常是墙壁/环境）")]
        public LayerMask sightBlockMask = ~0;
        [Tooltip("目标所在层（敌人/玩家碰撞体）")]
        public LayerMask targetMask = ~0;

        /// <summary>本地玩家缓存</summary>
        public Transform LocalPlayer { get; private set; }

        /// <summary>全局单例，方便其它脚本直接 GameData.Instance.xxx()</summary>
        public static GameData Instance { get; private set; }

        private HealthComponent[] _allHealthCache;
        private float _cacheTimer;
        private readonly List<HealthComponent> _enemyBuffer = new List<HealthComponent>(32);
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[24];

        private void Awake()
        {
            Instance = this;
            LocalPlayer = transform;
            if (aimCamera == null && Camera.main != null) aimCamera = Camera.main;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // --------------------------------------------------------------- 玩家 / 目标

        public Vector3 GetLocalPosition() => LocalPlayer != null ? LocalPlayer.position : Vector3.zero;
        public Camera GetAimCamera() => aimCamera;
        public Vector3 GetLookOrigin() => aimCamera != null ? aimCamera.transform.position : GetLocalPosition();
        public Vector3 GetLookDirection() => aimCamera != null ? aimCamera.transform.forward : transform.forward;

        /// <summary>
        /// 获取所有可作为敌人的目标：带 HealthComponent、不是自己、未死亡。
        /// 联网时给敌方玩家挂上 HealthComponent 即可被同样识别，无需改这里。
        /// 0.25 秒缓存一次，避免每帧 FindObjectsOfType 卡帧。
        /// </summary>
        public List<HealthComponent> GetEnemies()
        {
            _cacheTimer -= Time.deltaTime;
            if (_allHealthCache == null || _cacheTimer <= 0f)
            {
                _allHealthCache = FindObjectsOfType<HealthComponent>();
                _cacheTimer = 0.25f;
            }

            _enemyBuffer.Clear();
            for (int i = 0; i < _allHealthCache.Length; i++)
            {
                var h = _allHealthCache[i];
                if (h == null) continue;
                if (h.transform == LocalPlayer) continue;      // 排除自己
                if (h.CurrentHealth <= 0.01f) continue;         // 排除死亡
                _enemyBuffer.Add(h);
            }
            return _enemyBuffer;
        }

        // --------------------------------------------------------------- 射线 / 视线

        public bool RaycastFromCrosshair(float maxDistance, out RaycastHit hit)
        {
            return Physics.Raycast(GetLookOrigin(), GetLookDirection(), out hit, maxDistance);
        }

        /// <summary>
        /// 从 A 到 B 是否被环境遮挡（true=被墙挡住）。忽略 ignore 自身及其子物体的碰撞体，
        /// 这样射线穿过敌人自己的身体不会被误判成“被墙挡住”。
        /// </summary>
        public bool HasLineOfSight(Vector3 from, Vector3 to, Transform ignore = null)
        {
            Vector3 dir = to - from;
            float dist = dir.magnitude;
            if (dist < 0.01f) return false;

            int count = Physics.RaycastNonAlloc(from, dir / dist, _hitBuffer, dist,
                sightBlockMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var h = _hitBuffer[i];
                // 跳过目标自身层级
                if (ignore != null && (h.transform == ignore || h.transform.IsChildOf(ignore))) continue;
                // 第一个有效命中点若明显比目标近，说明被挡
                if (h.distance < dist - 0.4f) return true;
            }
            return false;
        }

        // --------------------------------------------------------------- 目标搜索

        /// <summary>找准星锥体内、视线内、角度最小（最接近准星中心）的活着的敌人。</summary>
        public HealthComponent FindNearestEnemyInCrosshair(float maxAngleDeg, float maxDistance)
        {
            HealthComponent best = null;
            float bestAngle = maxAngleDeg;
            Vector3 origin = GetLookOrigin();
            Vector3 lookDir = GetLookDirection();
            Vector3 eye = origin + Vector3.up * 0.2f;

            var enemies = GetEnemies();
            for (int i = 0; i < enemies.Count; i++)
            {
                var enemy = enemies[i];
                Vector3 center = GetTargetCenter(enemy);
                Vector3 to = center - origin;
                float dist = to.magnitude;
                if (dist > maxDistance || dist < 0.5f) continue;

                float angle = Vector3.Angle(lookDir, to / dist);
                if (angle > bestAngle) continue;

                if (HasLineOfSight(eye, center, enemy.transform)) continue;

                bestAngle = angle;
                best = enemy;
            }
            return best;
        }

        public Vector3 GetTargetCenter(HealthComponent t) => t.transform.position + Vector3.up * 1.2f;
        public Vector3 GetTargetHead(HealthComponent t) => t.transform.position + Vector3.up * 1.7f;

        // --------------------------------------------------------------- 角度计算

        /// <summary>
        /// 计算从当前视角转向目标点需要的偏航(yaw)/俯仰(pitch)角度增量（度）。
        /// x=yaw（正=向右转），y=pitch（正=向上抬）。
        /// </summary>
        public Vector2 GetAimDeltaDegrees(Vector3 targetPoint)
        {
            Transform t = aimCamera != null ? aimCamera.transform : transform;
            Vector3 origin = t.position;
            Vector3 targetDir = (targetPoint - origin).normalized;

            Vector3 flatCur = new Vector3(t.forward.x, 0f, t.forward.z).normalized;
            Vector3 flatTgt = new Vector3(targetDir.x, 0f, targetDir.z).normalized;
            float yaw = Vector3.SignedAngle(flatCur, flatTgt, Vector3.up);

            float curPitch = Mathf.Asin(Mathf.Clamp(t.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float tgtPitch = Mathf.Asin(Mathf.Clamp(targetDir.y, -1f, 1f)) * Mathf.Rad2Deg;
            float pitch = tgtPitch - curPitch;

            return new Vector2(yaw, pitch);
        }

        // --------------------------------------------------------------- 状态数据（预留扩展）

        public HealthComponent GetLocalHealth() =>
            LocalPlayer != null ? LocalPlayer.GetComponent<HealthComponent>() : null;

        /// <summary>所有敌人简要信息（雷达/小地图/统计用）</summary>
        public List<TargetInfo> GetEnemyInfoList()
        {
            var list = new List<TargetInfo>();
            Vector3 myPos = GetLocalPosition();
            var enemies = GetEnemies();
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                list.Add(new TargetInfo
                {
                    health = e,
                    position = e.transform.position,
                    distance = Vector3.Distance(myPos, e.transform.position),
                    currentHealth = e.CurrentHealth,
                    maxHealth = e.MaxHealth,
                });
            }
            return list;
        }

        public struct TargetInfo
        {
            public HealthComponent health;
            public Vector3 position;
            public float distance;
            public float currentHealth;
            public float maxHealth;
        }
    }
}
