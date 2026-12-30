# 本地制作更新包

在 Windows 上用 PowerShell 7.4 或更高版本运行，构建还需要 .NET 8 SDK。以下命令从仓库根目录执行。脚本只生成本地文件，不推送代码、不创建 GitHub Release，也不启动 TrayHider。

## 用测试密钥演练

在仓库外单独存放测试密钥。首次演练时运行一次初始化命令，之后在同一 Windows 账户下复用该目录。

```powershell
$testKeys = Join-Path $env:LOCALAPPDATA 'TrayHiderSigning-Test'
pwsh -NoProfile -File scripts/new-update-key.ps1 -KeyDirectory $testKeys
```

下面的示例生成两个可用于本地升级演练的版本。脚本按版本号确定渠道，`X.Y.Z-beta.N` 对应 `beta`，`X.Y.Z` 对应 `stable`。版本参数省略开头的 `v`。

```powershell
pwsh -NoProfile -File scripts/package-update.ps1 -KeyDirectory $testKeys -Version 1.3.3-beta.1 -OutputDirectory dist/test-beta1
pwsh -NoProfile -File scripts/package-update.ps1 -KeyDirectory $testKeys -Version 1.3.3-beta.2 -OutputDirectory dist/test-beta2 -Notes '本地更新演练'
```

脚本分别使用 `lite-win-x64` 和 `portable-win-x64` 配置构建单文件程序，只向 ZIP 写入根目录的 `TrayHider.exe`。每次选择新的输出目录，已有同名文件时脚本会停止。第二个目录中应有四个文件。

- `TrayHider-1.3.3-beta.2-Lite-win-x64.zip`
- `TrayHider-1.3.3-beta.2-Portable-win-x64.zip`
- `update.json`
- `update.sig`

## 为已有 ZIP 签名

仅对可信构建使用 `-SignOnly`。将同一版本的两个 ZIP 按上述命名放在单独的目录中。脚本检查包内文件名、数量、大小及 EXE 版本，不执行 EXE。打包者仍需确认两个版本对应正确的发布配置，并且构建时已通过 `-p:UpdatePublicKey=...` 嵌入同一个公钥。签名不会更改已经编译的 EXE。未嵌入有效公钥的构建会禁用应用内更新。

```powershell
pwsh -NoProfile -File scripts/package-update.ps1 -KeyDirectory $testKeys -Version 1.3.3-beta.2 -OutputDirectory dist/existing-zips -SignOnly -Notes '本地更新演练'
```

`update.json` 使用无 BOM 的 UTF-8 编码，包含版本、渠道、更新说明及两个 ZIP 的文件名、字节数和 SHA-256。脚本对清单原始字节进行 ECDSA P-256 / SHA-256 签名，`update.sig` 保存 64 字节 IEEE P1363 签名的 Base64 文本。签名后保持这四个文件原样，修改换行或重新压缩都会导致校验失败。

## 正式签名密钥

准备首个支持更新的正式分发包时，再显式运行一次 `scripts/new-update-key.ps1`，省略 `-KeyDirectory` 即使用 `%LOCALAPPDATA%\TrayHiderSigning`。该目录中的 `release.private.dpapi` 使用 Windows 当前用户的 DPAPI 保护，`release.public.txt` 保存 Base64 编码的 SPKI 公钥。初始化脚本拒绝覆盖密钥，打包脚本会校验公私钥是否匹配。

对外分发的测试版和正式版都要使用同一套正式签名密钥。保留能够解密私钥的 Windows 用户环境。密钥丢失或直接换用新密钥时，已有客户端将无法验证新的更新包。密钥目录应始终位于仓库和产物目录之外。切勿提交、上传私钥或分发本地演练包。
