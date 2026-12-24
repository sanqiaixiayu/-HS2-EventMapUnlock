# HS2 EventMapUnlock

用于尝试修复《Honey Select 2 DX》自由约会地图选择界面中，部分地图的“从这张地图开始”按钮无法点击的问题。

## 目标地图

- 淋浴
- 浴室
- 西式马桶
- 日式马桶

## 当前状态

**本项目仍处于开发和验证阶段，尚未确认插件能够在游戏中成功解锁上述地图。**

当前源码版本为 2.6.0。地图编号 `50、51、52、53` 仍属于待运行日志确认的候选编号，不应视为已经最终验证。

## 环境

目前构建配置针对以下环境：

- Honey Select 2 DX
- BepInEx 5.4.23.2
- Unity 2018.4.11
- .NET Framework 4.0

## 自动编译

仓库通过 GitHub Actions 自动编译。

1. 将仓库文件提交到 `main` 分支，或在 GitHub 的 **Actions** 页面手动运行构建工作流。
2. 等待名为“构建 HS2 EventMapUnlock”的工作流完成。
3. 成功后，进入该次运行页面底部的 **Artifacts**。
4. 下载 `HS2-EventMapUnlock-DLL`，解压得到 `HS2.EventMapUnlock.dll`。

## 安装

1. 先关闭游戏。
2. 将 `HS2.EventMapUnlock.dll` 放入游戏目录下的 `BepInEx/Plugins/`。
3. 确认目录中没有同时启用旧版同名插件。
4. 启动游戏，查看 `BepInEx/LogOutput.log` 中是否出现 `[HS2EMU_260]` 日志。

如果插件没有加载，或日志出现补丁安装失败，请先不要继续尝试其他 DLL；应根据完整日志排查。

## 编译说明

项目使用 BepInEx 发行包中的 `BepInEx.dll` 和 `0Harmony.dll`，并从 Unity 2018.4.11 引用库中提取 `UnityEngine.CoreModule.dll`。

构建工作流会在复制 Unity 引用程序集前设置读取权限，避免 Linux 运行器因文件权限导致复制失败。

项目文件只显式引用一份 `0Harmony.dll`。不要再额外添加 `0Harmony20.dll` 或另一份 Harmony NuGet/模板引用，否则可能出现 `CS0433` 类型重复定义错误。

## 已知限制

- 当前地图编号尚未通过完整运行日志确认。
- 插件补丁逻辑尚未完成游戏内验证。
- GitHub Actions 编译成功只代表 DLL 成功生成，不代表地图解锁功能已经验证成功。
