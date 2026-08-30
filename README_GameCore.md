# 移动端 FPS + 辅助瞄准 + 云端热更新（Unity 2022.3 LTS）

基于开源移动端 FPS 模板（Unity 2022.3.53f1）二次开发，新增 **GameCore 模块化系统**：
和平精英式小力度辅助瞄准、云端热更新（真实进度）、GitHub Actions 云端打包 APK（本地无需装 Unity）。

---

## 一、目录说明

```
Assets/GameCore/Scripts/
├── GameData.cs              数据获取中心：找敌人/射线/视线遮挡/角度计算（以后加功能直接调它）
├── GameCoreBootstrap.cs     运行时自动引导：启动自动挂载全部模块，无需在编辑器手动拖组件
├── GameCorePanel.cs         运行时测试控制台（左上角，可开关辅助瞄准/看热更进度）
├── Aim/
│   ├── AimAssist.cs         辅助瞄准核心（小力度吸附，玩家操作仍为主导）
│   └── AimAssistConfig.cs   辅助瞄准配置（ScriptableObject，可调参/可热更覆盖）
└── HotUpdate/
    ├── VersionManifest.cs   版本清单/文件条目/本地版本表 数据结构
    └── HotUpdateManager.cs  热更新管理器（检查更新/真实进度下载/MD5校验/测速）
└── Network/                 异地联网（Photon PUN2）
    ├── NetConfig.cs         App ID/区域/房间/人数等配置
    ├── NetManager.cs        连接/房间/生成网络代理/状态/命中转发
    ├── NetPlayerProxy.cs    网络玩家代理（位置同步/远程化身/血量RPC，可被辅助瞄准锁定）
    └── CodeNetPrefabPool.cs 纯代码对象池（免编辑器联网预制体）

Assets/Photon/              已内置的 Photon PUN2 SDK（无需再导入）
Server/
├── admin.php                PHP 后台（传到网站根目录，手机/电脑自适应）
└── manifest.json            版本清单示例

.github/workflows/build-android.yml   GitHub Actions 云端自动打包 APK
```

## 二、辅助瞄准（已实现，和平精英式，力度很小）

- 默认**关闭**，进游戏后点左上角「功能」面板，勾选「开启辅助瞄准」即可。
- 参数：力度 0~0.4（默认 0.08，很轻微）、检测锥角 1~20°（默认 6°）、是否仅开火时吸附。
- 原理：每帧找准星锥内、视线内、角度最接近中心的活着敌人，把视角向目标移动**极小一步**
  （每帧约修正 2% 偏差），玩家滑动屏幕/鼠标仍是绝对主导，只是帮新手轻微跟枪，不是自瞄锁头。
- 目标识别基于 `HealthComponent`，**AI 敌人和以后的联网敌方玩家通用**，无需改辅助瞄准代码。
- 正式发布隐藏测试面板：把 `GameCorePanel.cs` 顶部 `SHOW_PANEL` 改为 `false`。

## 三、云端热更新（已实现，真实进度，不会“秒100%”）

- 进度来自 `UnityWebRequest.downloadProgress`，是真实网络字节进度，并显示已下载 KB 与速度 KB/s。
- 流程：检查更新（拉 manifest.json）→ 列出待更新文件（可多选/全选）→ 下载选中 → MD5 校验 → 记录版本。
- 文件下载到 `Application.persistentDataPath/hotupdate/`，不写安装目录；支持 config / bundle / audio / data。
- 支持「连通测试」：测文件大小、首字节延迟、下载速度（接口已在 HotUpdateManager 提供）。

### PHP 后台（你的 PHP 服务器/虚拟主机）
1. 把 `Server/admin.php` 传到网站**根目录**（访问 http://你的域名/admin.php，默认密码 `xiaoyao888`，**请先改文件里的 ADMIN_PASS**）。
2. 后台①上传文件（单个文件，或 zip 会自动解压并删除压缩包，自动建 files 目录）。
3. ②设置每个文件的 key/显示名/版本/类型，可一键版本+1。
4. ③填版本号→「生成 manifest.json」。
5. 游戏面板里「服务器根地址」填 `https://你的域名/`，点检查更新即可。
- 支持格式：json/txt/mp3/wav/ogg/bundle/ab/bytes/dat/zip/png/jpg（音乐直接传 mp3/ogg/wav）。

## 四、云端打包 APK（关键：本地电脑不用装 Unity）

1. 在 GitHub 新建一个**私有仓库**，把本项目所有文件推上去（Assets / Packages / ProjectSettings / .github 等，不要传 Library/Temp，.gitignore 已配好）。
2. 配置 Unity 许可证（你有许可证）：仓库 Settings → Secrets and variables → Actions，添加：
   - 个人版 Personal：`UNITY_LICENSE`（用 game-ci 的 activation 流程获取一次）
   - 专业/加强版：`UNITY_EMAIL`、`UNITY_PASSWORD`、`UNITY_SERIAL`
3. 推送后 Actions 自动运行，或在 Actions 页手动 Run workflow；约 20~40 分钟后，在该次运行的
   **Artifacts** 下载 `Android-APK`（里面是 game.apk，debug 签名，可直接装机测试）。
4. Unity 版本固定 `2022.3.53f1`；已设为仅 ARM64、横屏、已开启联网权限。
> 正式上架再配置自己的 keystore（workflow 里有注释位置）。

## 六、异地联网（Photon PUN2，已实现，免费云、免自建服务器）

- Photon SDK 已**内置**在 `Assets/Photon/`（不用联网拉取、不用 Asset Store 导入，云端直接编译）。
- 默认**不连接**，单机照常玩；在左上「功能」面板的“异地联机”区操作：
  1. 到 https://dashboard.photonengine.com 免费注册 → Create new app，类型选 **PUN / Multiplayer**，复制 App ID；
  2. 面板填 App ID、昵称、房间名（房间名相同的人进同一局），点「连接 / 进入房间」；
  3. 状态变绿“已进入房间 N 人”即成功，下面会列出在线玩家。
- 实现方式（零编辑器操作）：
  - 运行时自动填充 AppId（无需手动建 PhotonServerSettings.asset）；
  - 用“代码对象池”`CodeNetPrefabPool` 纯代码生成网络玩家，无需在编辑器里做联网预制体；
  - 每个客户端把本地第一人称玩家的位置/朝向以 20 次/秒写入网络流，远程玩家显示为胶囊化身 + 头顶名字，平滑插值；
  - 远程化身挂了 `HealthComponent`，所以**辅助瞄准能像锁 AI 一样锁到远程玩家**；
  - 开枪命中远程玩家走 RPC 在所有端统一扣血（`RaycastWeapon` 已最小侵入接入，AI 敌人逻辑不变）。
- 区域在 `Assets/GameCore/Scripts/Network/NetConfig.cs` 改（默认 asia 亚洲；可改 jp/us/eu 或留空自动选最快）。
- 免费额度：20 人同时在线（CCU），够小团队测试；要更多再升级。
- 当前边界（后续可迭代）：远程玩家先用蓝色胶囊占位，之后把 `NetPlayerProxy.BuildVisual()` 里的胶囊换成你的角色模型即可；本地复杂第一人称玩家保持不变。

## 七、已做的工程设置
- `ForceInternetPermission = 1`（热更新/联网必需的 INTERNET 权限）
- `AndroidTargetArchitectures = 2`（仅 ARM64，包更小、云端编译更快）
- 构建场景：`Assets/Scenes/FPS Game.unity`；横屏；minSdk 22。

