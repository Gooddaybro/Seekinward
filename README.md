# Seekinward

原生 macOS（Swift + SwiftUI）AI Agent 桌面伴侣与统一通知小管家，支持 **Antigravity、Claude Code、Codex**。

## 核心特性

- **双形态一键切换**（顶部菜单栏或右键小机器人）：
  - **像素小机器人模式**：纯 SwiftUI `Canvas` 16×16 像素帧动画（待机眨眼、思考扫视、执行敲键盘、等待审批问号、完成跳跃撒花、报错冒烟）。
  - **极简悬浮胶囊模式**：macOS `.hudWindow` 毛玻璃胶囊，支持贴合 MacBook Air 刘海下方。
- **拖拽 & 磁吸停靠**：自由拖拽，靠近屏幕四边或刘海两侧自动吸附并带触觉反馈。
- **常驻完成气泡**：收到 `Stop`（完成/报错）或 `Notification`（审批）后气泡一直保留，**点击气泡直接唤起对应窗口**（如 Antigravity）并标记已读。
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
