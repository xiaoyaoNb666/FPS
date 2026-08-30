namespace GameCore.Net
{
    /// <summary>
    /// 异地联网（Photon PUN2）配置。
    /// 免费、无需自建服务器：到 https://dashboard.photonengine.com 注册一个 PUN/Multiplayer 应用拿 App ID。
    /// </summary>
    public static class NetConfig
    {
        /// <summary>默认 Photon App ID（可留空，在游戏内联机面板临时输入，面板输入优先）。</summary>
        public const string DEFAULT_APP_ID = "";

        /// <summary>应用版本，不同版本的玩家会被分到不同网络段（更新版本时改这里）。</summary>
        public const string APP_VERSION = "1.0.0";

        /// <summary>固定区域：asia=亚洲，jp=日本，us=美国，eu=欧洲；留空 "" = 自动选延迟最低区域。</summary>
        public const string DEFAULT_REGION = "asia";

        /// <summary>默认房间名（相同房间名的玩家进入同一局）。</summary>
        public const string DEFAULT_ROOM = "battle_room";

        /// <summary>单房间最大人数（免费版 20 CCU 内可自行调整）。</summary>
        public const byte MAX_PLAYERS = 12;

        /// <summary>网络玩家代理的预制体 ID（自定义代码生成，不需要 Resources 预制体）。</summary>
        public const string PROXY_PREFAB_ID = "NetPlayerProxy";

        /// <summary>远程玩家位置插值平滑系数。</summary>
        public const float REMOTE_LERP = 14f;

        /// <summary>本地玩家位置发送频率（秒/次），0.05 = 每秒 20 次。</summary>
        public const float SEND_INTERVAL = 0.05f;

        /// <summary>远程玩家胶囊高度/中心（与 CharacterController 近似）。</summary>
        public const float AVATAR_HEIGHT = 1.8f;
        public const float AVATAR_RADIUS = 0.35f;
    }
}
