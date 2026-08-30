<?php
/**
 * 热更新后台（单文件，直接传到网站根目录即可，手机/电脑自适应）
 * 访问：http://你的域名/admin.php
 * 功能：登录 -> 上传文件(或zip自动解压) -> 管理版本 -> 一键生成 manifest.json
 * 游戏客户端用 UnityWebRequest GET http://你的域名/manifest.json 拉清单。
 */
session_start();
header('Content-Type: text/html; charset=utf-8');

// ============ 配置（首次使用请改密码）============
const ADMIN_PASS = 'xiaoyao888';           // 后台密码，务必修改
const FILES_DIR  = __DIR__ . '/files';      // 文件存放目录（根目录下自动创建）
const MANIFEST   = __DIR__ . '/manifest.json';
const META_FILE  = __DIR__ . '/meta.json';  // 文件元数据（key/名称/版本/类型）
const ALLOW_EXT  = ['json','txt','mp3','wav','ogg','bundle','ab','bytes','dat','zip','png','jpg','jpeg'];

if (!is_dir(FILES_DIR)) @mkdir(FILES_DIR, 0755, true);

// ============ 登出 ============
if (isset($_GET['logout'])) { session_destroy(); header('Location: admin.php'); exit; }

// ============ 登录处理 ============
$login_err = '';
if (isset($_POST['do_login'])) {
    if ($_POST['pass'] === ADMIN_PASS) { $_SESSION['login'] = 1; header('Location: admin.php'); exit; }
    else $login_err = '密码错误';
}
$is_login = !empty($_SESSION['login']);

// ============ 加载/保存元数据 ============
function load_meta() {
    if (file_exists(META_FILE)) {
        $m = json_decode(file_get_contents(META_FILE), true);
        return is_array($m) ? $m : [];
    }
    return [];
}
function save_meta($m) { file_put_contents(META_FILE, json_encode($m, JSON_UNESCAPED_UNICODE|JSON_PRETTY_PRINT)); }

$toast = '';
if ($is_login && $_SERVER['REQUEST_METHOD'] === 'POST') {

    // ---- 上传文件 / zip ----
    if (isset($_POST['do_upload']) && !empty($_FILES['file']['name'])) {
        $fname = basename($_FILES['file']['name']);
        $ext = strtolower(pathinfo($fname, PATHINFO_EXTENSION));
        if (!in_array($ext, ALLOW_EXT)) {
            $toast = '不支持的文件类型: '.$ext;
        } elseif ($_FILES['file']['error'] !== UPLOAD_ERR_OK) {
            $toast = '上传失败，错误码 '.$_FILES['file']['error'];
        } else {
            // zip：解压到 files 后删除 zip
            if ($ext === 'zip') {
                $zipPath = FILES_DIR.'/'.$fname;
                move_uploaded_file($_FILES['file']['tmp_name'], $zipPath);
                $zip = new ZipArchive;
                if ($zip->open($zipPath) === true) {
                    $zip->extractTo(FILES_DIR);
                    $zip->close();
                    @unlink($zipPath);
                    $toast = 'ZIP 已解压并删除压缩包';
                } else { @unlink($zipPath); $toast = 'ZIP 解压失败'; }
            } else {
                $dest = FILES_DIR.'/'.$fname;
                move_uploaded_file($_FILES['file']['tmp_name'], $dest);
                $meta = load_meta();
                if (!isset($meta[$fname])) {
                    $type = in_array($ext, ['mp3','wav','ogg']) ? 'audio' :
                            ($ext === 'json' ? 'config' :
                            (in_array($ext,['bundle','ab']) ? 'bundle' : 'data'));
                    $key = pathinfo($fname, PATHINFO_FILENAME);
                    $meta[$fname] = ['key'=>$key,'name'=>$fname,'ver'=>1,'type'=>$type,
                                     'saveAs'=>($type==='audio'?'audio/':'config/').$fname];
                    save_meta($meta);
                }
                $toast = '上传成功: '.$fname;
            }
        }
    }

    // ---- 修改元数据 ----
    if (isset($_POST['do_meta'])) {
        $meta = load_meta();
        foreach ($_POST['key'] as $i=>$fname) {
            if (isset($meta[$fname])) {
                $meta[$fname]['key']  = trim($_POST['key'][$i]);
                $meta[$fname]['name'] = trim($_POST['name'][$i]);
                $meta[$fname]['ver']  = max(1, (int)$_POST['ver'][$i]);
                $meta[$fname]['type'] = $_POST['type'][$i];
            }
        }
        save_meta($meta);
        $toast = '配置已保存';
    }

    // ---- 单个文件版本+1 ----
    if (isset($_POST['bump'])) {
        $fname = $_POST['bump']; $meta = load_meta();
        if (isset($meta[$fname])) { $meta[$fname]['ver']++; save_meta($meta); $toast = "$fname 版本+1"; }
    }

    // ---- 删除文件 ----
    if (isset($_POST['del'])) {
        $fname = basename($_POST['del']);
        @unlink(FILES_DIR.'/'.$fname);
        $meta = load_meta(); unset($meta[$fname]); save_meta($meta);
        $toast = "已删除 $fname";
    }

    // ---- 生成 manifest.json ----
    if (isset($_POST['do_manifest'])) {
        $meta = load_meta();
        $files = [];
        foreach ($meta as $fname=>$m) {
            $path = FILES_DIR.'/'.$fname;
            if (!file_exists($path)) continue;
            $files[] = [
                'key'=>$m['key'], 'name'=>$m['name'],
                'url'=>'files/'.$fname,
                'size'=>filesize($path),
                'md5'=>md5_file($path),
                'version'=>(int)$m['ver'],
                'type'=>$m['type'],
                'saveAs'=>$m['saveAs'],
            ];
        }
        $manifest = [
            'latestVersion'=>trim($_POST['latestVersion']),
            'versionCode'=>(int)$_POST['versionCode'],
            'forceUpdate'=>isset($_POST['forceUpdate']),
            'releaseNotes'=>trim($_POST['releaseNotes']),
            'files'=>$files,
        ];
        file_put_contents(MANIFEST, json_encode($manifest, JSON_UNESCAPED_UNICODE|JSON_UNESCAPED_SLASHES|JSON_PRETTY_PRINT));
        $toast = 'manifest.json 已生成（'.count($files).' 个文件）';
    }
}

// 读取现有 manifest 用于回填
$curManifest = file_exists(MANIFEST) ? json_decode(file_get_contents(MANIFEST), true) :
    ['latestVersion'=>'1.0.0','versionCode'=>1,'forceUpdate'=>false,'releaseNotes'=>''];
$meta = $is_login ? load_meta() : [];
?>
<!DOCTYPE html>
<html lang="zh">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1">
<title>热更新后台</title>
<style>
*{box-sizing:border-box;-webkit-tap-highlight-color:transparent}
body{margin:0;font-family:-apple-system,"PingFang SC","Microsoft YaHei",sans-serif;background:#0b0f1a;color:#e8ecf3;padding:16px}
.wrap{max-width:860px;margin:0 auto}
.card{background:rgba(255,255,255,.06);backdrop-filter:blur(20px);border:1px solid rgba(255,255,255,.1);border-radius:18px;padding:18px;margin-bottom:16px}
h2{font-size:17px;margin:0 0 14px}label{font-size:13px;opacity:.8;display:block;margin:8px 0 4px}
input,select,textarea{width:100%;padding:11px 12px;border-radius:12px;border:1px solid rgba(255,255,255,.15);background:rgba(0,0,0,.25);color:#fff;font-size:14px;outline:none}
textarea{min-height:60px;resize:vertical}
button{border:0;border-radius:12px;padding:11px 16px;font-size:14px;font-weight:600;background:linear-gradient(135deg,#3b82f6,#6366f1);color:#fff;cursor:pointer}
button.gray{background:rgba(255,255,255,.12)}button.red{background:linear-gradient(135deg,#ef4444,#dc2626)}
button.sm{padding:7px 10px;font-size:12px}
.row{display:flex;gap:10px;flex-wrap:wrap;align-items:center}.row>*{flex:1}
.toast{background:rgba(34,197,94,.15);border:1px solid rgba(34,197,94,.4);color:#86efac;padding:10px 14px;border-radius:12px;margin-bottom:14px;font-size:13px}
table{width:100%;border-collapse:collapse;font-size:13px}th,td{padding:7px 6px;border-bottom:1px solid rgba(255,255,255,.08);text-align:left}
th{opacity:.6;font-weight:500}
.file-row input,.file-row select{padding:7px 8px;font-size:12px}
.tag{display:inline-block;padding:2px 8px;border-radius:20px;font-size:11px;background:rgba(99,102,241,.3)}
a{color:#93c5fd}
.head{display:flex;justify-content:space-between;align-items:center;margin-bottom:16px}
.head h1{font-size:20px;margin:0}
@media(max-width:560px){.scroll{overflow-x:auto}table{min-width:560px}button{width:100%;margin-top:6px}}
</style>
</head>
<body><div class="wrap">
<?php if (!$is_login): ?>
  <div class="card" style="max-width:380px;margin:60px auto">
    <h2>热更新后台登录</h2>
    <?php if($login_err):?><div class="toast" style="background:rgba(239,68,68,.15);border-color:rgba(239,68,68,.4);color:#fca5a5"><?=$login_err?></div><?php endif;?>
    <form method="post">
      <label>密码</label><input type="password" name="pass" autofocus required>
      <button style="width:100%;margin-top:14px" name="do_login" value="1">登 录</button>
    </form>
  </div>
<?php else: ?>
  <div class="head"><h1>热更新后台</h1><a href="?logout"><button class="gray sm">退出</button></a></div>
  <?php if($toast):?><div class="toast"><?=htmlspecialchars($toast)?></div><?php endif;?>

  <div class="card">
    <h2>① 上传文件（单个文件 或 ZIP自动解压）</h2>
    <form method="post" enctype="multipart/form-data">
      <input type="file" name="file" required>
      <button style="margin-top:10px" name="do_upload" value="1">上传</button>
    </form>
    <p style="font-size:12px;opacity:.6;margin:10px 0 0">支持 json/mp3/wav/ogg/bundle/bytes 等；上传 zip 会自动解压到 files 并删除压缩包。</p>
  </div>

  <div class="card">
    <h2>② 文件与版本</h2>
    <form method="post">
      <div class="scroll"><table>
        <tr><th>文件</th><th>key</th><th>显示名</th><th>版本</th><th>类型</th><th>操作</th></tr>
        <?php
          $filesOnDisk = array_diff(scandir(FILES_DIR)?:[], ['.','..']);
          if (!$filesOnDisk) echo '<tr><td colspan="6" style="opacity:.6">还没有文件，先上传</td></tr>';
          foreach ($filesOnDisk as $fn):
            $m = $meta[$fn] ?? ['key'=>pathinfo($fn,PATHINFO_FILENAME),'name'=>$fn,'ver'=>1,'type'=>'data','saveAs'=>$fn];
            $size = is_file(FILES_DIR.'/'.$fn) ? round(filesize(FILES_DIR.'/'.$fn)/1024,1) : 0;
        ?>
        <tr class="file-row">
          <td><?=htmlspecialchars($fn)?><br><span class="tag"><?=$size?> KB</span></td>
          <td><input name="key[]" value="<?=htmlspecialchars($m['key'])?>"></td>
          <td><input name="name[]" value="<?=htmlspecialchars($m['name'])?>"></td>
          <td><input name="ver[]" type="number" value="<?=(int)$m['ver']?>" style="width:56px"></td>
          <td><select name="type[]">
            <?php foreach(['config'=>'配置','bundle'=>'资源包','audio'=>'音乐','data'=>'数据'] as $v=>$lb):?>
              <option value="<?=$v?>" <?=$m['type']===$v?'selected':''?>><?=$lb?></option>
            <?php endforeach;?>
          </select></td>
          <td>
            <input type="hidden" name="key[]" value="<?=htmlspecialchars($m['key'])?>" disabled>
            <button class="sm" formnovalidate name="bump" value="<?=htmlspecialchars($fn)?>">+1</button>
            <button class="sm red" formnovalidate name="del" value="<?=htmlspecialchars($fn)?>" onclick="return confirm('删除该文件？')">删</button>
          </td>
        </tr>
        <?php endforeach;?>
      </table></div>
      <button style="margin-top:12px" name="do_meta" value="1">保存文件配置</button>
    </form>
  </div>

  <div class="card">
    <h2>③ 生成 manifest.json（游戏拉这个）</h2>
    <form method="post">
      <div class="row">
        <div><label>版本名 latestVersion</label><input name="latestVersion" value="<?=htmlspecialchars($curManifest['latestVersion']??'1.0.0')?>"></div>
        <div><label>版本号 versionCode</label><input name="versionCode" type="number" value="<?=(int)($curManifest['versionCode']??1)?>"></div>
      </div>
      <label>更新说明</label><textarea name="releaseNotes"><?=htmlspecialchars($curManifest['releaseNotes']??'')?></textarea>
      <label style="display:flex;align-items:center;gap:8px;margin-top:10px">
        <input type="checkbox" name="forceUpdate" style="width:auto" <?=!empty($curManifest['forceUpdate'])?'checked':''?>> 强制更新
      </label>
      <button style="margin-top:12px" name="do_manifest" value="1">生成 / 更新 manifest.json</button>
    </form>
    <p style="font-size:12px;opacity:.6;margin:10px 0 0">清单地址：<b>manifest.json</b>（与本文件同目录），客户端 baseUrl 填网站根地址即可。</p>
  </div>
<?php endif;?>
</div></body></html>
