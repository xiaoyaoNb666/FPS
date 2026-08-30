using System;
using System.Collections.Generic;

namespace GameCore.HotUpdate
{
    /// <summary>
    /// 云端版本清单（服务器 manifest.json 返回的结构，用 Unity 内置 JsonUtility 解析）。
    /// </summary>
    [Serializable]
    public class VersionManifest
    {
        /// <summary>最新版本名，如 "1.0.1"</summary>
        public string latestVersion = "1.0.0";
        /// <summary>最新版本号（整数，越大越新）</summary>
        public int versionCode = 1;
        /// <summary>是否强制更新</summary>
        public bool forceUpdate = false;
        /// <summary>更新说明</summary>
        public string releaseNotes = "";
        /// <summary>需要更新的文件列表</summary>
        public List<RemoteFile> files = new List<RemoteFile>();
    }

    /// <summary>
    /// 单个远程可更新文件。
    /// type: "config"(json配置) / "bundle"(AssetBundle) / "audio"(音乐) / "data"(其它数据)
    /// </summary>
    [Serializable]
    public class RemoteFile
    {
        /// <summary>唯一标识，如 aim_config / bgm_01</summary>
        public string key = "";
        /// <summary>显示名（UI 列表给玩家看）</summary>
        public string name = "";
        /// <summary>下载地址（绝对URL 或相对服务器根目录的路径，管理器会自动补全）</summary>
        public string url = "";
        /// <summary>文件字节数（用于显示大小与进度，未知可填0）</summary>
        public long size = 0;
        /// <summary>MD5 校验值（可选，用于判断是否变化/防损坏）</summary>
        public string md5 = "";
        /// <summary>该文件自身的版本号</summary>
        public int version = 1;
        /// <summary>类型：config/bundle/audio/data</summary>
        public string type = "data";
        /// <summary>保存为的本地文件名（含相对子目录），留空则用 key</summary>
        public string saveAs = "";
    }

    /// <summary>本地已安装文件的版本记录（存 persistentDataPath/local_versions.json）</summary>
    [Serializable]
    public class LocalVersionTable
    {
        public List<LocalFileEntry> files = new List<LocalFileEntry>();

        [Serializable]
        public class LocalFileEntry
        {
            public string key = "";
            public int version = 0;
            public string md5 = "";
            public LocalFileEntry() { }
            public LocalFileEntry(string k, int v, string m) { key = k; version = v; md5 = m; }
        }

        public int GetVersion(string key)
        {
            foreach (var f in files) if (f.key == key) return f.version;
            return 0;
        }

        public string GetMd5(string key)
        {
            foreach (var f in files) if (f.key == key) return f.md5;
            return "";
        }

        public void Set(string key, int version, string md5)
        {
            foreach (var f in files)
            {
                if (f.key == key) { f.version = version; f.md5 = md5; return; }
            }
            files.Add(new LocalFileEntry(key, version, md5));
        }
    }
}
