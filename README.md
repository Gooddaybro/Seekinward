# Seekinward

原生 macOS（Swift + SwiftUI）AI Agent 桌面伴侣与统一通知小管家，支持 **Antigravity、Claude Code、Codex**。

## 核心特性

- **双形态一键切换**（顶部菜单栏或右键小机器人）：
  - **像素小机器人模式**：纯 SwiftUI `Canvas` 16×16 像素帧动画（待机眨眼、思考扫视、执行敲键盘、等待审批问号、完成跳跃撒花、报错冒烟）。
  - **极简悬浮胶囊模式**：macOS `.hudWindow` 毛玻璃胶囊，支持贴合 MacBook Air 刘海下方。
- **拖拽 & 磁吸停靠**：自由拖拽，靠近屏幕四边或刘海两侧自动吸附并带触觉反馈。
- **随时一键隐藏与呼出**：
  - 全局快捷键 **`⌥⌘P`**（无需辅助功能权限，菜单栏可切 `⌃⌥S` / `⌥⇧S` / 关闭），在任意应用下秒藏秒开。
  - 鼠标悬停小机器人/胶囊左上角浮现隐藏小按钮，或从右键菜单 / 顶部菜单栏首行切换显示与隐藏；可选开启「隐藏时有新提醒自动现身」。
- **前台免打扰 & 单条覆盖气泡**：当前停留在目标应用（如 Antigravity）内时自动静默不弹窗不响铃，切出到其他应用后才弹出常驻提醒气泡；新消息到来直接覆盖上一条，保持桌面清爽（历史记录保留在顶部菜单栏），切回目标应用或点击气泡即自动消除。
- **极速不阻塞 Hook 桥**：`seekinward-hook` 通过用户私有 Unix Domain Socket（`0600`）上报，毫秒级返回（Antigravity 严格输出 `{}`，不修改权限审批策略）。

## 常用命令

```bash
# 运行协议与 Socket 单元测试
swift run SeekinwardTests

# 编译 Release 并组装 ~/Applications/Seekinward.app
./scripts/build-app.sh

# 安装 / 更新 Hooks（默认仅 Antigravity；--all 同时配置 Antigravity + Claude Code + Codex）
./scripts/install-hooks.sh --all

# 启动应用
open ~/Applications/Seekinward.app

# 配置登录自启（卸载加 --uninstall）
./scripts/install-launchagent.sh
```

## 快速测试通知

```bash
~/Applications/Seekinward.app/Contents/MacOS/seekinward-hook \
  --source antigravity --test done --summary "构建与单测全部通过！"
```
