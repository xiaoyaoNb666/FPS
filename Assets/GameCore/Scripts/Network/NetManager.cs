using System;
using System.Collections;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using StarterAssets;
using UnityEngine;

namespace GameCore.Net
{
    /// <summary>
    /// 异地联网总控（Photon PUN2，免费云、免自建服务器）。
    /// 默认不自动连接，单机完全不受影响；在联机面板点“连接”后才联网。
    /// </summary>
    public class NetManager : MonoBehaviourPunCallbacks
    {
        public enum NetState { Offline, Connecting, InLobby, InRoom, Disconnected, Error }

        public static NetManager Instance { get; private set; }

        public NetState State { get; private set; } = NetState.Offline;
        public string StatusText { get; private set; } = "未联机（单机模式）";
        public event Action OnStateChanged;

        private string _appId;
        private string _roomName;
        private readonly Dictionary<int, NetPlayerProxy> _proxies = new Dictionary<int, NetPlayerProxy>();
        private readonly List<Player> _players = new List<Player>();
        public IReadOnlyList<Player> Players => _players;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        /// <summary>是否已在房间内（可联网）。</summary>
        public bool IsInRoom => State == NetState.InRoom && PhotonNetwork.InRoom;

        /// <summary>发起连接。appid 为空则用 NetConfig.DEFAULT_APP_ID。</summary>
        public void Connect(string appid, string nick, string room)
        {
            if (State == NetState.Connecting || State == NetState.InLobby || State == NetState.InRoom)
            {
                SetStatus("已在连接/房间中");
                Fire();
                return;
            }
            if (PhotonNetwork.IsConnected)
            {
                SetStatus("已连接，直接加入房间");
                JoinRoom(_roomName);
                return;
            }

            _appId = string.IsNullOrWhiteSpace(appid) ? NetConfig.DEFAULT_APP_ID : appid.Trim();
            if (string.IsNullOrWhiteSpace(_appId))
            {
                State = NetState.Error;
                SetStatus("缺少 Photon App ID（到 dashboard.photonengine.com 免费获取）");
                Fire();
                return;
            }

            _roomName = string.IsNullOrWhiteSpace(room) ? NetConfig.DEFAULT_ROOM : room.Trim();
            PhotonNetwork.NickName = string.IsNullOrWhiteSpace(nick)
                ? "Player" + UnityEngine.Random.Range(100, 999)
                : nick.Trim();

            // 运行时填充 ServerSettings（PUN 会自动创建内存实例），无需在编辑器里建 PhotonServerSettings.asset
            var settings = PhotonNetwork.PhotonServerSettings;
            if (settings.AppSettings == null) settings.AppSettings = new AppSettings();
            settings.AppSettings.AppIdRealtime = _appId;
            settings.AppSettings.AppVersion = NetConfig.APP_VERSION;
            settings.AppSettings.UseNameServer = true;
            settings.AppSettings.FixedRegion = string.IsNullOrEmpty(NetConfig.DEFAULT_REGION) ? null : NetConfig.DEFAULT_REGION;
            settings.AppSettings.EnableProtocolFallback = true;

            // 用代码对象池替代 Resources 预制体
            if (!(PhotonNetwork.PrefabPool is CodeNetPrefabPool))
                PhotonNetwork.PrefabPool = new CodeNetPrefabPool();
            PhotonNetwork.AutomaticallySyncScene = false;

            State = NetState.Connecting;
            SetStatus("正在连接 Photon 云…");
            Fire();

            if (!PhotonNetwork.ConnectUsingSettings())
            {
                State = NetState.Error;
                SetStatus("发起连接失败（查看日志）");
                Fire();
            }
        }

        private void JoinRoom(string room)
        {
            _roomName = room;
            var options = new RoomOptions
            {
                MaxPlayers = NetConfig.MAX_PLAYERS,
                IsVisible = true,
                IsOpen = true,
                CleanupCacheOnLeave = true
            };
            PhotonNetwork.JoinOrCreateRoom(_roomName, options, TypedLobby.Default);
            State = NetState.Connecting;
            SetStatus("正在加入房间 " + _roomName + " …");
            Fire();
        }

        public override void OnConnectedToMaster()
        {
            State = NetState.InLobby;
            SetStatus("已连接主服务器，正在进入房间…");
            Fire();
            JoinRoom(_roomName);
        }

        public override void OnJoinedRoom()
        {
            State = NetState.InRoom;
            RefreshPlayers();
            SetStatus($"已进入房间「{_roomName}」，当前 {PhotonNetwork.CurrentRoom.PlayerCount} 人");
            Fire();
            StartCoroutine(CoSpawnWhenPlayerReady());
        }

        public override void OnPlayerEnteredRoom(Player newPlayer)
        {
            RefreshPlayers();
            SetStatus($"玩家 {newPlayer.NickName} 进入，当前 {PhotonNetwork.CurrentRoom.PlayerCount} 人");
            Fire();
        }

        public override void OnPlayerLeftRoom(Player otherPlayer)
        {
            RefreshPlayers();
            SetStatus($"玩家 {otherPlayer.NickName} 离开，当前 {PhotonNetwork.CurrentRoom.PlayerCount} 人");
            Fire();
        }

        public override void OnJoinRoomFailed(short returnCode, string message)
        {
            State = NetState.Error;
            SetStatus($"进房失败 {returnCode}：{message}");
            Fire();
        }

        public override void OnCreateRoomFailed(short returnCode, string message)
        {
            State = NetState.Error;
            SetStatus($"建房失败 {returnCode}：{message}");
            Fire();
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            State = NetState.Disconnected;
            _proxies.Clear();
            SetStatus("已断开：" + cause);
            Fire();
        }

        /// <summary>本地玩家对象可能稍晚于进房出现，重试绑定。</summary>
        private IEnumerator CoSpawnWhenPlayerReady()
        {
            FirstPersonController fpc = null;
            for (int i = 0; i < 40 && fpc == null; i++)
            {
                fpc = FindObjectOfType<FirstPersonController>();
                if (fpc == null) yield return new WaitForSeconds(0.25f);
            }

            Vector3 pos = fpc != null ? fpc.transform.position : Vector3.zero;
            var go = PhotonNetwork.Instantiate(NetConfig.PROXY_PREFAB_ID, pos, Quaternion.identity, 0);
            if (go == null)
            {
                SetStatus("本地网络代理生成失败");
                Fire();
                yield break;
            }
            var proxy = go.GetComponent<NetPlayerProxy>();
            if (fpc != null && proxy != null) proxy.BindLocal(fpc.transform);
            if (proxy != null) _proxies[PhotonNetwork.LocalPlayer.ActorNumber] = proxy;
        }

        /// <summary>
        /// 武器命中时调用：若命中的是远程玩家代理，则走网络扣血并返回 true。
        /// </summary>
        public bool TryNetworkDamage(Component hit, float damage)
        {
            if (!IsInRoom || hit == null) return false;
            var proxy = hit.GetComponentInParent<NetPlayerProxy>();
            if (proxy != null && !proxy.IsLocal)
            {
                proxy.NetworkTakeDamage(damage);
                return true;
            }
            return false;
        }

        public void Disconnect()
        {
            if (PhotonNetwork.IsConnected) PhotonNetwork.Disconnect();
        }

        private void RefreshPlayers()
        {
            _players.Clear();
            if (PhotonNetwork.CurrentRoom != null)
                _players.AddRange(PhotonNetwork.CurrentRoom.Players.Values);
        }

        private void SetStatus(string t) { StatusText = t; }
        private void Fire() { OnStateChanged?.Invoke(); }
    }
}
