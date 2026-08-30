using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace GameCore.Net
{
    /// <summary>
    /// 网络玩家代理：
    /// - 属于本地玩家时：跟随场景里的本地第一人称玩家，自身不渲染（避免挡视野），并把位置/旋转/血量写入网络流。
    /// - 属于远程玩家时：显示一个胶囊化身 + 头顶名字 + 碰撞体 + HealthComponent，
    ///   通过网络流插值移动；它带 HealthComponent，因此 GameData / AimAssist 可像识别 AI 一样识别并锁定它。
    /// </summary>
    [RequireComponent(typeof(PhotonView))]
    public class NetPlayerProxy : MonoBehaviourPun, IPunObservable
    {
        private Transform _follow;              // 本地玩家 transform（仅本地代理用）
        private GameObject _avatar;             // 远程可见化身
        private TextMesh _nameMesh;
        private HealthComponent _health;
        private CapsuleCollider _collider;

        private Vector3 _netPos;
        private Quaternion _netRot = Quaternion.identity;
        private Vector3 _sendPos;
        private Quaternion _sendRot = Quaternion.identity;
        private float _netHealth = 100f;
        private string _netName = "";
        private bool _visualBuilt;

        /// <summary>是否为本地玩家的代理。</summary>
        public bool IsLocal => photonView != null && photonView.IsMine;

        public HealthComponent Health => _health;

        /// <summary>绑定本地第一人称玩家（仅本地代理调用）。</summary>
        public void BindLocal(Transform localPlayer)
        {
            _follow = localPlayer;
        }

        /// <summary>由代码对象池调用：构建胶囊化身、碰撞、名字、血量组件。</summary>
        public void BuildVisual()
        {
            if (_visualBuilt) return;
            _visualBuilt = true;

            // 胶囊网格
            var vis = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            // 去掉自带碰撞，改用统一的角色碰撞体
            var capCol = vis.GetComponent<CapsuleCollider>();
            if (capCol != null) Object.DestroyImmediate(capCol);
            vis.name = "Avatar";
            vis.transform.SetParent(transform, false);
            var mr = vis.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                // 中性蓝色材质，避免依赖项目材质
                mr.sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                mr.sharedMaterial.color = new Color(0.25f, 0.55f, 1f);
            }
            _avatar = vis;

            // 碰撞体（供射线命中：辅助瞄准判定 + 射击命中）
            _collider = gameObject.AddComponent<CapsuleCollider>();
            _collider.height = NetConfig.AVATAR_HEIGHT;
            _collider.radius = NetConfig.AVATAR_RADIUS;
            _collider.center = new Vector3(0f, NetConfig.AVATAR_HEIGHT * 0.5f, 0f);

            // 头顶名字（TextMesh，无需 Canvas）
            var nameGo = new GameObject("NameTag");
            nameGo.transform.SetParent(transform, false);
            nameGo.transform.localPosition = new Vector3(0f, NetConfig.AVATAR_HEIGHT + 0.35f, 0f);
            _nameMesh = nameGo.AddComponent<TextMesh>();
            _nameMesh.fontSize = 48;
            _nameMesh.characterSize = 0.12f;
            _nameMesh.anchor = TextAnchor.MiddleCenter;
            _nameMesh.alignment = TextAlignment.Center;
            _nameMesh.color = Color.white;
            var tmRenderer = nameGo.GetComponent<MeshRenderer>();
            if (tmRenderer != null) tmRenderer.sharedMaterial = _nameMesh.font.material;

            // 血量组件（GameData / AimAssist 通过它识别“可锁定目标”）
            _health = gameObject.AddComponent<HealthComponent>();

            _netPos = transform.position;
        }

        private void Start()
        {
            if (photonView != null && photonView.Owner != null && _nameMesh != null)
            {
                _nameMesh.text = photonView.Owner.NickName;
                _netName = photonView.Owner.NickName;
            }
        }

        private void Update()
        {
            if (photonView == null) return;

            if (photonView.IsMine)
            {
                // 本地代理：跟随本地玩家；隐藏自身化身
                if (_follow != null)
                {
                    transform.SetPositionAndRotation(_follow.position, _follow.rotation);
                }
                if (_avatar != null && _avatar.activeSelf) _avatar.SetActive(false);
                if (_collider != null && _collider.enabled) _collider.enabled = false; // 不挡自己射线
            }
            else
            {
                // 远程代理：平滑插值到网络位置
                transform.position = Vector3.Lerp(transform.position, _netPos, Time.deltaTime * NetConfig.REMOTE_LERP);
                transform.rotation = Quaternion.Slerp(transform.rotation, _netRot, Time.deltaTime * NetConfig.REMOTE_LERP);

                // 名字面向本地相机
                if (_nameMesh != null && Camera.main != null)
                {
                    _nameMesh.transform.forward = Camera.main.transform.forward;
                }
            }
        }

        public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
        {
            if (stream.IsWriting)
            {
                // 本地权威数据
                _sendPos = _follow != null ? _follow.position : transform.position;
                _sendRot = _follow != null ? _follow.rotation : transform.rotation;
                stream.SendNext(_sendPos);
                stream.SendNext(_sendRot);
                stream.SendNext(photonView.Owner != null ? photonView.Owner.NickName : "Player");
                stream.SendNext(_health != null ? _health.CurrentHealth : 100f);
            }
            else
            {
                _netPos = (Vector3)stream.ReceiveNext();
                _netRot = (Quaternion)stream.ReceiveNext();
                _netName = (string)stream.ReceiveNext();
                _netHealth = (float)stream.ReceiveNext();

                if (_nameMesh != null && _nameMesh.text != _netName) _nameMesh.text = _netName;
            }
        }

        /// <summary>
        /// 命中远程玩家时由本地武器调用：通过 RPC 让所有客户端对该代理扣血，保证各端一致。
        /// </summary>
        public void NetworkTakeDamage(float amount)
        {
            if (photonView == null || photonView.IsMine) return;
            photonView.RPC(nameof(RpcTakeDamage), RpcTarget.AllBuffered, amount);
        }

        [PunRPC]
        public void RpcTakeDamage(float amount)
        {
            if (_health != null) _health.TakeDamage(amount);
        }
    }
}
