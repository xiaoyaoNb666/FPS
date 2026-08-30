using System.Collections;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.Net;
using UnityEngine;

namespace GameCore
{
    /// <summary>
    /// GameCore 运行时测试面板（IMGUI，无需 Canvas、无需挂载，启动自动出现）。
    /// 功能：辅助瞄准开关/力度、热更检查/下载/真实进度、锁定状态显示。
    /// 正式发布时把 SHOW_PANEL 改成 false 即可隐藏。
    /// </summary>
    public class GameCorePanel : MonoBehaviour
    {
        public const bool SHOW_PANEL = true;

        private bool _folded = false;
        private Rect _win = new Rect(10, 10, 300, 580);
        private Vector2 _scroll;

        // 联机状态
        private string _netAppId = NetConfig.DEFAULT_APP_ID;
        private string _netNick = "Player" + Random.Range(100, 999);
        private string _netRoom = NetConfig.DEFAULT_ROOM;

        // 热更状态
        private List<RemoteFile> _needList = new List<RemoteFile>();
        private readonly HashSet<string> _selected = new HashSet<string>();
        private string _overall = "尚未检查";
        private float _overallPct;
        private string _fileLine = "";
        private string _testLine = "";
        private string _serverUrl = "https://yourdomain.com/";

        private AimAssist Aim =>
            GameData.Instance != null ? GameData.Instance.GetComponent<AimAssist>() : null;

        public static void Create()
        {
            if (!SHOW_PANEL) return;
            if (FindObjectOfType<GameCorePanel>() != null) return;
            var go = new GameObject("[GameCorePanel]");
            DontDestroyOnLoad(go);
            go.AddComponent<GameCorePanel>();
        }

        private void OnEnable()
        {
            var hu = HotUpdateManager.Instance;
            if (hu != null)
            {
                _serverUrl = hu.baseUrl;
                hu.OnManifestReady += OnManifest;
                hu.OnFileProgress += OnFileProgress;
                hu.OnOverallProgress += OnOverall;
                hu.OnAllDone += OnAllDone;
                hu.OnError += OnError;
            }
        }

        private void OnDisable()
        {
            var hu = HotUpdateManager.Instance;
            if (hu == null) return;
            hu.OnManifestReady -= OnManifest;
            hu.OnFileProgress -= OnFileProgress;
            hu.OnOverallProgress -= OnOverall;
            hu.OnAllDone -= OnAllDone;
            hu.OnError -= OnError;
        }

        // ---------- 热更回调 ----------
        private void OnManifest(VersionManifest m, List<RemoteFile> need)
        {
            _needList = need;
            _selected.Clear();
            foreach (var f in need) _selected.Add(f.key);
            _overall = $"最新 {m.latestVersion}（{need.Count} 个文件待更新）";
        }
        private void OnFileProgress(string key, float p, long got, long total, float speed)
        {
            _fileLine = $"{key}: {p * 100f:F0}%  {got / 1024}KB  {speed:F0}KB/s";
        }
        private void OnOverall(float p, int idx, int total, string name)
        {
            _overallPct = p;
            _overall = $"总进度 {idx}/{total}：{name}";
        }
        private void OnAllDone(List<string> paths)
        {
            _overall = $"全部完成，共 {paths.Count} 个文件";
            _fileLine = "";
        }
        private void OnError(string err) => _overall = "错误：" + err;

        // 逐个对选中文件做连通测试，显示大小/首字节延迟
        private IEnumerator CoConnectionTest(List<RemoteFile> files)
        {
            if (files == null || files.Count == 0) { _testLine = "没有可测试的文件，请先检查更新并勾选"; yield break; }
            var hu = HotUpdateManager.Instance;
            foreach (var f in files)
            {
                _testLine = $"测试 {f.name} …";
                bool done = false;
                hu.ConnectionTest(f, (ok, bytes, latency, speed) =>
                {
                    _testLine = ok
                        ? $"✓ {f.name}：{bytes / 1024}KB，首字节 {latency:F0}ms"
                        : $"✗ {f.name}：连不通（{latency:F0}ms），检查地址/网络" ;
                    done = true;
                });
                while (!done) yield return null;
                yield return new WaitForSeconds(0.2f);
            }
        }

        // ---------- UI ----------
        private void OnGUI()
        {
            if (!SHOW_PANEL) return;
            if (_folded)
            {
                if (GUI.Button(new Rect(10, 10, 64, 32), "功能")) _folded = false;
                return;
            }
            _win = GUI.Window(GetInstanceID(), _win, DrawWindow, "GameCore 控制台");
        }

        private void DrawWindow(int id)
        {
            _scroll = GUILayout.BeginScrollView(_scroll);

            GUILayout.Label("<b>辅助瞄准</b>");
            var aim = Aim;
            if (aim == null || aim.config == null)
            {
                GUILayout.Label("等待本地玩家生成…");
            }
            else
            {
                aim.config.enabled = GUILayout.Toggle(aim.config.enabled, " 开启辅助瞄准（小力度）");
                GUILayout.Label($"力度: {aim.config.strength:F2}");
                aim.config.strength = GUILayout.HorizontalSlider(aim.config.strength, 0f, 0.4f);
                GUILayout.Label($"检测角度: {aim.config.detectionAngleDeg:F0}°");
                aim.config.detectionAngleDeg = GUILayout.HorizontalSlider(aim.config.detectionAngleDeg, 1f, 20f);
                aim.config.onlyWhenFiring = GUILayout.Toggle(aim.config.onlyWhenFiring, " 仅开火时吸附");
                GUI.color = aim.HasTarget ? Color.green : Color.gray;
                GUILayout.Label(aim.HasTarget ? ("● 已锁定：" + aim.CurrentTarget.name) : "○ 无目标");
                GUI.color = Color.white;
            }

            GUILayout.Space(8);
            GUILayout.Label("<b>云端热更新</b>");
            GUILayout.Label("服务器根地址：");
            _serverUrl = GUILayout.TextField(_serverUrl);
            if (GUILayout.Button("保存服务器地址"))
                HotUpdateManager.Instance.baseUrl = _serverUrl;

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("检查更新"))
            {
                HotUpdateManager.Instance.baseUrl = _serverUrl;
                _overall = "正在拉取清单…";
                HotUpdateManager.Instance.CheckUpdate();
            }
            if (GUILayout.Button("全选/全不选"))
            {
                if (_selected.Count == _needList.Count) _selected.Clear();
                else foreach (var f in _needList) _selected.Add(f.key);
            }
            GUILayout.EndHorizontal();

            foreach (var f in _needList)
            {
                bool on = _selected.Contains(f.key);
                bool now = GUILayout.Toggle(on, $" {f.name}  v{f.version}  {f.size / 1024}KB  [{f.type}]");
                if (now) _selected.Add(f.key); else _selected.Remove(f.key);
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("下载选中（真实进度）"))
            {
                var pick = _needList.FindAll(f => _selected.Contains(f.key));
                HotUpdateManager.Instance.DownloadSelected(pick);
            }
            if (GUILayout.Button("连通测试"))
            {
                var pick = _needList.FindAll(f => _selected.Contains(f.key));
                StartCoroutine(CoConnectionTest(pick));
            }
            GUILayout.EndHorizontal();

            // 进度条
            GUILayout.Label(_overall);
            GUILayout.HorizontalSlider(Mathf.Clamp01(_overallPct), 0f, 1f);
            GUILayout.Label(_fileLine);
            if (!string.IsNullOrEmpty(_testLine)) GUILayout.Label(_testLine);

            GUILayout.Space(8);
            DrawNetwork();

            GUILayout.Space(8);
            if (GUILayout.Button("收起面板")) _folded = true;

            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 10000));
        }

        // ---------- 异地联机 ----------
        private void DrawNetwork()
        {
            GUILayout.Label("<b>异地联机（Photon 云，免服务器）</b>");
            var net = NetManager.Instance;
            if (net == null)
            {
                GUILayout.Label("联网模块未就绪");
                return;
            }

            bool inRoom = net.IsInRoom;
            GUI.enabled = !inRoom;
            GUILayout.Label("Photon App ID：");
            _netAppId = GUILayout.TextField(string.IsNullOrEmpty(_netAppId) ? "" : _netAppId);
            GUILayout.BeginHorizontal();
            GUILayout.Label("昵称:", GUILayout.Width(40));
            _netNick = GUILayout.TextField(_netNick);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("房间:", GUILayout.Width(40));
            _netRoom = GUILayout.TextField(_netRoom);
            GUILayout.EndHorizontal();
            GUI.enabled = true;

            GUILayout.BeginHorizontal();
            if (!inRoom && GUILayout.Button("连接 / 进入房间"))
                net.Connect(_netAppId, _netNick, _netRoom);
            if (inRoom && GUILayout.Button("断开联机"))
                net.Disconnect();
            GUILayout.EndHorizontal();

            // 状态
            GUI.color = inRoom ? Color.green : Color.yellow;
            GUILayout.Label(net.StatusText);
            GUI.color = Color.white;

            if (inRoom && net.Players != null)
            {
                GUILayout.Label($"在线玩家（{net.Players.Count}）：");
                foreach (var p in net.Players)
                {
                    string mark = p.IsLocal ? "（我）" : "";
                    GUILayout.Label("  • " + p.NickName + mark);
                }
            }
        }
    }
}
