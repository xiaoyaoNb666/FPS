using StarterAssets;
using UnityEngine;
using GameCore.HotUpdate;
using GameCore.Net;

namespace GameCore
{
    /// <summary>
    /// 运行时自动引导：游戏启动即自动创建所有 GameCore 模块，无需在 Unity 编辑器里手动挂组件。
    /// 适合“电脑跑不动 Unity、只靠云端打包”的工作流——代码提交后运行即生效。
    /// </summary>
    public static class GameCoreBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            // 1) 热更新管理器（持久单例）
            if (HotUpdateManager.Instance == null)
            {
                var hu = new GameObject("[HotUpdateManager]");
                hu.AddComponent<HotUpdateManager>();
            }

            // 2) 玩家模块自动绑定器（等玩家生成后自动挂 GameData / AimAssist）
            if (Object.FindObjectOfType<PlayerModuleBinder>() == null)
            {
                var binder = new GameObject("[PlayerModuleBinder]");
                binder.AddComponent<PlayerModuleBinder>();
                Object.DontDestroyOnLoad(binder);
            }

            // 3) 异地联网总控（Photon PUN2，默认不连接，由联机面板发起；单机不受影响）
            if (NetManager.Instance == null && Object.FindObjectOfType<NetManager>() == null)
            {
                var net = new GameObject("[NetManager]");
                net.AddComponent<NetManager>();
            }

            // 4) 运行时测试控制台（辅助瞄准开关 / 热更进度 / 联机），正式发布可在该类里关闭
            GameCorePanel.Create();
        }
    }

    /// <summary>
    /// 监听本地玩家出现，自动为其挂载并配置 GameData + AimAssist。
    /// 玩家重生/切场景后也会重新绑定。
    /// </summary>
    public class PlayerModuleBinder : MonoBehaviour
    {
        private Transform _bound;
        // 玩家模型大约高度，用于找不到 Cinemachine 目标时的兜底
        private void LateUpdate()
        {
            // 优先用组件定位玩家（不依赖 Tag，原工程玩家是 Untagged），Tag 作为备选
            GameObject player = null;
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.gameObject;
            if (player == null) player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) { _bound = null; return; }
            if (_bound == player.transform && player.GetComponent<AimAssist>() != null) return;
            _bound = player.transform;
            Bind(player);
        }

        private void Bind(GameObject player)
        {
            // --- GameData ---
            var data = player.GetComponent<GameData>();
            if (data == null) data = player.AddComponent<GameData>();

            if (data.aimCamera == null)
            {
                var cam = Camera.main;
                if (cam == null) cam = FindObjectOfType<Camera>();
                data.aimCamera = cam;
            }

            // 俯仰目标：优先用 FirstPersonController 公开的 CinemachineCameraTarget
            if (data.cameraPitchTarget == null)
            {
                var fpc = player.GetComponent<FirstPersonController>();
                if (fpc != null && fpc.CinemachineCameraTarget != null)
                    data.cameraPitchTarget = fpc.CinemachineCameraTarget.transform;
                else
                {
                    // 兜底：按名字找相机跟随物
                    var root = FindDeepChild(player.transform, "CinemachineCameraTarget");
                    if (root == null) root = FindDeepChild(player.transform, "PlayerCameraRoot");
                    data.cameraPitchTarget = root;
                }
            }
            // 视线遮挡默认用 Default 层（环境）；目标层留全部
            if (data.sightBlockMask.value == 0 || data.sightBlockMask == ~0)
                data.sightBlockMask = LayerMask.GetMask("Default");

            // --- AimAssist ---
            var aim = player.GetComponent<AimAssist>();
            if (aim == null) aim = player.AddComponent<AimAssist>();
            if (aim.config == null)
            {
                // 没有手动制作 .asset 时，运行时生成一份默认配置
                var cfg = ScriptableObject.CreateInstance<AimAssistConfig>();
                aim.config = cfg;
            }
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (c.name == name) return c;
                var r = FindDeepChild(c, name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
