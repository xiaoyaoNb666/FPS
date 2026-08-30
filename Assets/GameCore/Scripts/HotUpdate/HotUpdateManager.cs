using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace GameCore.HotUpdate
{
    /// <summary>
    /// 云端热更新管理器（单例，DontDestroyOnLoad）。
    /// 功能：拉取版本清单 -> 对比本地版本 -> 列出可更新文件 -> 真实进度下载 -> MD5校验 -> 记录版本。
    /// 进度来自 UnityWebRequest.downloadProgress，是真实网络进度，不会“秒100%”。
    /// 服务器为普通 PHP/静态空间：根目录放 manifest.json + files/ 目录即可。
    /// </summary>
    public class HotUpdateManager : MonoBehaviour
    {
        public static HotUpdateManager Instance { get; private set; }

        [Header("服务器配置")]
        [Tooltip("服务器根地址（结尾带/），如 https://yourdomain.com/")]
        public string baseUrl = "https://yourdomain.com/";
        [Tooltip("清单文件名（相对根地址）")]
        public string manifestPath = "manifest.json";
        [Tooltip("下载超时秒数")]
        public float timeout = 30f;

        /// <summary>本地持久化目录（热更文件全部放这里，不写安装目录）</summary>
        public string RootDir => Application.persistentDataPath + "/hotupdate/";
        private string VersionTablePath => Application.persistentDataPath + "/local_versions.json";

        // 运行时数据
        public VersionManifest Remote { get; private set; }
        public LocalVersionTable Local { get; private set; } = new LocalVersionTable();

        // -------- 事件（UI 订阅这些来刷新界面）--------
        /// <summary>单个文件进度：key, 0~1, 已下载字节, 总字节, 速度KB/s</summary>
        public event Action<string, float, long, long, float> OnFileProgress;
        /// <summary>单个文件完成：key, 本地路径</summary>
        public event Action<string, string> OnFileDone;
        /// <summary>整体进度：0~1, 当前序号, 总数, 当前文件名</summary>
        public event Action<float, int, int, string> OnOverallProgress;
        /// <summary>全部完成：成功的文件路径列表</summary>
        public event Action<List<string>> OnAllDone;
        /// <summary>出错：错误信息</summary>
        public event Action<string> OnError;
        /// <summary>清单拉取完成：清单, 需要更新的文件列表</summary>
        public event Action<VersionManifest, List<RemoteFile>> OnManifestReady;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            if (!Directory.Exists(RootDir)) Directory.CreateDirectory(RootDir);
            LoadLocalTable();
        }

        #region 本地版本表

        public void LoadLocalTable()
        {
            try
            {
                if (File.Exists(VersionTablePath))
                {
                    var json = File.ReadAllText(VersionTablePath);
                    Local = JsonUtility.FromJson<LocalVersionTable>(json) ?? new LocalVersionTable();
                }
            }
            catch (Exception e) { Debug.LogWarning("[HotUpdate] 读取本地版本表失败: " + e.Message); }
        }

        private void SaveLocalTable()
        {
            try
            {
                File.WriteAllText(VersionTablePath, JsonUtility.ToJson(Local, true));
            }
            catch (Exception e) { Debug.LogWarning("[HotUpdate] 保存本地版本表失败: " + e.Message); }
        }

        #endregion

        #region URL 工具

        /// <summary>把清单里的 url 补全为绝对地址（已经是 http 开头则原样返回）</summary>
        public string ResolveUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return baseUrl;
            if (url.StartsWith("http://") || url.StartsWith("https://")) return url;
            return baseUrl.TrimEnd('/') + "/" + url.TrimStart('/');
        }

        /// <summary>某个 key 下载后在本地的完整路径</summary>
        public string GetLocalPath(RemoteFile f)
        {
            string name = string.IsNullOrEmpty(f.saveAs) ? (f.key + "_" + f.version) : f.saveAs;
            // 防止路径穿越
            name = name.Replace("..", "").Replace('\\', '/');
            string full = Path.Combine(RootDir, name);
            string dir = Path.GetDirectoryName(full);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return full;
        }

        #endregion

        #region 检查更新

        /// <summary>拉取云端清单并对比本地版本，结果通过 OnManifestReady 回调</summary>
        public void CheckUpdate()
        {
            StartCoroutine(CheckUpdateRoutine());
        }

        private IEnumerator CheckUpdateRoutine()
        {
            string url = ResolveUrl(manifestPath);
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = Mathf.CeilToInt(timeout);
                yield return req.SendWebRequest();
#if UNITY_2020_1_OR_NEWER
                if (req.result != UnityWebRequest.Result.Success)
#else
                if (req.isNetworkError || req.isHttpError)
#endif
                {
                    OnError?.Invoke("清单拉取失败: " + req.error + " (" + url + ")");
                    yield break;
                }
                try
                {
                    Remote = JsonUtility.FromJson<VersionManifest>(req.downloadHandler.text);
                }
                catch (Exception e)
                {
                    OnError?.Invoke("清单解析失败: " + e.Message);
                    yield break;
                }
            }

            var needUpdate = GetNeedUpdateList();
            OnManifestReady?.Invoke(Remote, needUpdate);
        }

        /// <summary>根据本地版本表，算出哪些文件需要更新（远程版本更高或本地缺失）</summary>
        public List<RemoteFile> GetNeedUpdateList()
        {
            var result = new List<RemoteFile>();
            if (Remote == null) return result;
            foreach (var f in Remote.files)
            {
                int localVer = Local.GetVersion(f.key);
                if (f.version > localVer) result.Add(f);
            }
            return result;
        }

        #endregion

        #region 下载（真实进度）

        /// <summary>下载选中的文件列表（多选/全选由 UI 决定后传入）</summary>
        public void DownloadSelected(List<RemoteFile> files)
        {
            if (files == null || files.Count == 0)
            {
                OnAllDone?.Invoke(new List<string>());
                return;
            }
            StartCoroutine(DownloadRoutine(files));
        }

        /// <summary>只下载单个文件</summary>
        public void DownloadOne(RemoteFile f)
        {
            StartCoroutine(DownloadRoutine(new List<RemoteFile> { f }));
        }

        private IEnumerator DownloadRoutine(List<RemoteFile> files)
        {
            var donePaths = new List<string>();
            int total = files.Count;

            for (int i = 0; i < total; i++)
            {
                var f = files[i];
                string localPath = GetLocalPath(f);
                string tmpPath = localPath + ".tmp";
                string url = ResolveUrl(f.url);

                float startTime = Time.time;
                long lastBytes = 0;
                float speedKbps = 0f;

                using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
                {
                    req.downloadHandler = new DownloadHandlerFile(tmpPath) { removeFileOnAbort = true };
                    req.timeout = Mathf.CeilToInt(timeout);
                    var op = req.SendWebRequest();

                    while (!op.isDone)
                    {
                        float p = req.downloadProgress; // 真实进度 0~1
                        long got = (long)req.downloadedBytes;
                        float dt = Time.time - startTime;
                        if (dt > 0.01f) speedKbps = (got - lastBytes) / dt / 1024f;
                        lastBytes = got;
                        long totalSize = f.size > 0 ? f.size : got;
                        OnFileProgress?.Invoke(f.key, p, got, totalSize, speedKbps);
                        OnOverallProgress?.Invoke((i + p) / total, i + 1, total, f.name);
                        yield return null;
                    }

#if UNITY_2020_1_OR_NEWER
                    bool failed = req.result != UnityWebRequest.Result.Success;
#else
                    bool failed = req.isNetworkError || req.isHttpError;
#endif
                    if (failed)
                    {
                        OnError?.Invoke("下载失败 " + f.name + ": " + req.error);
                        if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch { } }
                        yield break;
                    }
                }

                // MD5 校验（服务器填了 md5 才校验）
                if (!string.IsNullOrEmpty(f.md5))
                {
                    string actual = ComputeMd5(tmpPath);
                    if (!string.Equals(actual, f.md5, StringComparison.OrdinalIgnoreCase))
                    {
                        OnError?.Invoke("校验失败 " + f.name + "（MD5不符，文件可能损坏）");
                        if (File.Exists(tmpPath)) { try { File.Delete(tmpPath); } catch { } }
                        yield break;
                    }
                }

                // 替换正式文件
                if (File.Exists(localPath)) { try { File.Delete(localPath); } catch { } }
                File.Move(tmpPath, localPath);

                // 记录版本
                Local.Set(f.key, f.version, f.md5);
                SaveLocalTable();

                donePaths.Add(localPath);
                OnFileDone?.Invoke(f.key, localPath);
            }

            OnAllDone?.Invoke(donePaths);
        }

        #endregion

        #region 连通测试（大小 + 速度）

        /// <summary>
        /// 连通测试：发 HEAD/小范围 GET，回调(是否连通, 文件字节数, 首字节耗时ms, 测速KB/s)。
        /// </summary>
        public void ConnectionTest(RemoteFile f, Action<bool, long, float, float> callback)
        {
            StartCoroutine(ConnectionTestRoutine(f, callback));
        }

        private IEnumerator ConnectionTestRoutine(RemoteFile f, Action<bool, long, float, float> cb)
        {
            string url = ResolveUrl(f.url);
            float t0 = Time.realtimeSinceStartup;
            using (var req = UnityWebRequest.Head(url))
            {
                req.timeout = Mathf.CeilToInt(timeout);
                yield return req.SendWebRequest();
#if UNITY_2020_1_OR_NEWER
                bool ok = req.result == UnityWebRequest.Result.Success;
#else
                bool ok = !req.isNetworkError && !req.isHttpError;
#endif
                long len = f.size;
                string cl = req.GetResponseHeader("Content-Length");
                if (!string.IsNullOrEmpty(cl) && long.TryParse(cl, out long parsed)) len = parsed;
                float latencyMs = (Time.realtimeSinceStartup - t0) * 1000f;
                if (!ok) { cb?.Invoke(false, len, latencyMs, 0f); yield break; }
                cb?.Invoke(true, len, latencyMs, 0f);
            }
        }

        #endregion

        #region 读取已下载文件（给业务用）

        /// <summary>读取已下载的 config(json) 文本，不存在返回 null</summary>
        public string ReadConfigText(string key)
        {
            if (Remote == null) return null;
            foreach (var f in Remote.files)
            {
                if (f.key == key)
                {
                    string p = GetLocalPath(f);
                    return File.Exists(p) ? File.ReadAllText(p) : null;
                }
            }
            return null;
        }

        /// <summary>加载已下载的 AssetBundle，失败返回 null</summary>
        public AssetBundle LoadBundle(string key)
        {
            if (Remote == null) return null;
            foreach (var f in Remote.files)
            {
                if (f.key == key)
                {
                    string p = GetLocalPath(f);
                    return File.Exists(p) ? AssetBundle.LoadFromFile(p) : null;
                }
            }
            return null;
        }

        #endregion

        /// <summary>计算文件 MD5（十六进制小写）</summary>
        public static string ComputeMd5(string path)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var stream = File.OpenRead(path))
                {
                    byte[] hash = md5.ComputeHash(stream);
                    var sb = new StringBuilder(32);
                    foreach (byte b in hash) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }
    }
}
