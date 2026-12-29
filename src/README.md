# 东尼值班 0.8.8 二创源码

解压后在 TonyDuty 文件夹打开 PowerShell。需要 .NET 9 SDK 和 Windows 版《杀戮尖塔 2》。游戏程序集请使用自己的游戏安装文件，包里没有附带。

## 编译和试用

在 Steam 中选择游戏的“浏览本地文件”，打开 data_sts2_windows_x86_64 文件夹，确认里面有 sts2.dll、GodotSharp.dll、0Harmony.dll。复制这个文件夹的完整路径，执行下面两行，按提示粘贴路径。

```powershell
$data = (Read-Host '游戏数据文件夹路径').Trim('"')
dotnet build .\TonyDuty.csproj -c Release "-p:GameData=$data"
```

编译成功后，在游戏安装目录的 mods 下建 TonyDuty 文件夹，放入以下两个文件。已有同名目录请先备份，测试时避免同时加载工坊原版和本地版。

- bin/Release/net9.0/TonyDuty.dll
- 工程根目录的 TonyDuty.json

贴图、声音和笑话会嵌入 DLL，修改后要重新编译。无需导出 PCK。

## 从哪里改

- 表情看 assets/tony 和 src/PetFaces.cs，动作看 src/PetMotion.cs 和 src/TonySprite.cs。
- 对话看 src/PetSpeech.cs、src/TonyReactions.cs，气泡看 src/PetSpeechBubble.cs。笑话在 assets/speech/defect-jokes.zhs.json，保留了桔子洲头《鸡煲笑话总集篇》的来源记录。
- 音效在 assets/sounds，播放和音量设置看 src/PetAudio 开头的文件。替换现有素材时保留原文件名和格式。新增素材需在工程文件注册并在代码中引用。
- 启动入口在 src/Main.cs。原版按游戏版本及程序集指纹检查兼容性，支持正式版 0.107.1、0.111.1 和 public-beta 0.111.0、0.114.0。其他版本可能编译成功但不启动，可先看游戏日志和 src/SupportedGameGate.cs。

## 独立发布

二创可以修改、发布，无需再向原 Mod 作者确认。第三方素材请按各自授权处理。独立发布前请区分模组名称和 ID，检查清单、程序集名、补丁 ID、设置路径及资源引用，避免与原版冲突。不要直接全局替换资源名，工程里的 LogicalName 要与读取代码一致。
