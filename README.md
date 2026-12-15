# Atomic Workbench（Unity 原子工作台分栏插件）

把 **vivo OriginOS 原子工作台**“按住中间交叉点，四个窗口一起无极缩放”的手感搬进 Unity Editor。

Unity 原生分栏只能单方向上下拖或左右拖，调一次田字格布局往往得拖两三遍。装上这个插件后，只要拖住窗口交汇的**十字路口**或 **T 字路口**，周围 3~4 个面板就会同步联动缩放，还顺手带上了**双击聚焦放大**和**右键一键轮转/调换**。

<!-- 录好 5~10 秒动图后放到 Documentation~/demo.gif，取消下面这行注释就能在 GitHub 首页展示 -->
<!-- ![演示动图](Documentation~/demo.gif) -->

---

## 核心功能

- **四向十字 / 三向 T 字同步缩放**  
  自动识别编辑器里所有窗口分界线的交叉点（不管是严格的 2×2 田字格，还是 Unity 默认布局里的 T 字路口），按住交汇点往任意方向拖，相连的 3~4 个面板同时跟着变大变小，且自动遵守各面板的最小尺寸，不会把界面挤变形。
- **错位分界线自动拉齐**  
  平时拖布局时左右两条横线差了几个像素对不齐？拖一下交叉点就会自动吸附对齐。
- **双击聚焦模式（比 `Shift + Space` 更顺手）**  
  双击交汇点靠近某个窗口的那一角，这个窗口会平滑放大到约 **78%** 面积，另外几个窗口自动缩成边缘窄条——**看大图的同时依然能直接点旁边的 Inspector / Hierarchy 调参数**。再双击一下原路弹回。
- **右键一键轮转 & 调换窗口**  
  在交叉点上点右键，可以直接把周围 3 个或 4 个面板组顺/逆时针轮转位置，或者一键左右/上下互换（比如快速把 Scene 和 Hierarchy 换边）。
- **大项目不卡顿（线框预览模式）**  
  场景很重、实时重绘掉帧？拖动时按住 `Shift`，只会画一条 **1px 的 Unity 原生细蓝短十字线**预览位置，松手瞬间一次性应用新布局。
- **支持隐形圆球模式，零视觉打扰**  
  觉得平时界面上有个圆点碍眼？可以直接关闭“显示十字圆球”（关掉后**哪怕拖动时也不会显示圆球**），只保留交汇处的四向箭头光标与隐形热区，看起来像 Unity 原生自带功能。
- **静默磁吸对齐**  
  拖动到 `25%` / `33%` / `50%` / `66%` / `75%` 附近时自动轻微磁吸（无多余弹窗提示），按住 `Ctrl`（macOS 为 `Cmd`）可临时关闭磁吸做像素级微调。

---

## 安装方式

本插件是纯 Editor 工具，**不会打进最终游戏包体**，也没有任何第三方依赖。

### 方式一：通过 Unity Package Manager 安装（推荐）

1. 打开 Unity 顶部菜单：`Window → Package Manager`
2. 点击左上角的 **`+`** 按钮 → 选择 **`Add package from git URL...`**
3. 粘贴下面的地址并点 `Add`：

```text
https://github.com/EstelleSchwarzer/unity-atomic-workbench.git
```

如果想锁定指定版本（推荐团队项目使用）：

```text
https://github.com/EstelleSchwarzer/unity-atomic-workbench.git#v0.1.0
```

### 方式二：直接修改 `Packages/manifest.json`

在项目的 `Packages/manifest.json` 的 `dependencies` 里加上一行：

```json
{
  "dependencies": {
    "com.atomicworkbench.editor": "https://github.com/EstelleSchwarzer/unity-atomic-workbench.git#v0.1.0"
  }
}
```

---

## 怎么用（操作速查）

装完不需要任何初始化配置，编辑器里的十字/T 字交汇点会自动生效：

| 操作 | 效果 |
|---|---|
| **左键按住交叉点拖动** | 同时缩放相连的 3~4 个窗口 |
| **按住 `Shift` + 拖动** | 临时切换线框预览模式 / 实时缩放模式 |
| **按住 `Ctrl` / `Cmd` + 拖动** | 临时关闭磁吸，自由微调 |
| **双击交叉点某一象限** | 聚焦放大该窗口（~78%）/ 再双击还原 |
| **右键点击交叉点** | 打开快捷菜单：轮转窗口、左右/上下调换、50% 居中、开关圆球等 |

---

## 个性化设置

- 快捷开关：`Tools → Atomic Workbench`
  - `Enabled`：总开关
  - `Show Crosshair Orb`：显示或完全隐藏十字圆球
  - `Refresh Intersections`：手动刷新交汇点
- 详细配置：`Tools → Atomic Workbench → Preferences...`（或 `Edit → Preferences → Atomic Workbench`）
  - 可自由调节：是否包含 3 向 T 字路口、圆球显示策略（常驻微透明 / 仅悬停显示 / 按住 `Alt` 显示）、热区大小、1px 蓝线长度、默认是否开启线框预览、磁吸阈值、聚焦比例和动画时长。

---

## 兼容性说明

- **Unity 版本**：已在 Unity `2022.3 LTS` 实测可用，理论兼容 `2021.3+`（利用 Unity 内部 `SplitView` / `DockArea` / UI Toolkit `visualTree` 实现，不同大版本若内部字段调整可能需要适配）。
- **平台**：支持 Windows 与 macOS（Windows 下额外做了原生光标采样防抖）。
- **运行范围**：仅在 Unity Editor 下编译运行（`.asmdef` 已限定 `Editor` 平台），对游戏运行时零影响。

---

## 开源协议

基于 [MIT License](LICENSE) 开源，个人与商业项目均可免费使用、修改和二次分发。
