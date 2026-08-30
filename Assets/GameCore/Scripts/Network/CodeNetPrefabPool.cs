using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

namespace GameCore.Net
{
    /// <summary>
    /// 纯代码网络对象池：不依赖 Resources 里的预制体（本项目无法在编辑器里手工做联网预制体）。
    /// PhotonNetwork.Instantiate 时由本池用代码动态构建“网络玩家代理”。
    /// </summary>
    public class CodeNetPrefabPool : IPunPrefabPool
    {
        public GameObject Instantiate(string prefabId, Vector3 position, Quaternion rotation)
        {
            if (prefabId != NetConfig.PROXY_PREFAB_ID)
            {
                Debug.LogError("[Net] 未知网络对象 ID：" + prefabId);
                return null;
            }

            var go = new GameObject(prefabId);
            go.SetActive(false); // PUN 要求池返回未激活对象，由 PUN 配置好 ViewID 后再激活

            var view = go.AddComponent<PhotonView>();
            var proxy = go.AddComponent<NetPlayerProxy>();
            view.ObservedComponents = new List<Component> { proxy };
            view.Synchronization = ViewSynchronization.Unreliable; // 位置移动用不可靠传输更流畅
            view.observableSearch = PhotonView.ObservableSearch.Manual;

            proxy.BuildVisual();

            go.transform.position = position;
            go.transform.rotation = rotation;
            return go;
        }

        public void Destroy(GameObject gameObject)
        {
            if (gameObject != null) Object.Destroy(gameObject);
        }
    }
}
