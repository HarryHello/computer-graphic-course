# Runtime 运行时组件全览

`RollAndStain.Runtime`（位于 [final/Game/Assets/RollAndStain/Runtime/](../Game/Assets/RollAndStain/Runtime/)）共包含 17 个 C# 脚本，按职责可分为 **流程与界面、角色与镜头、流体与凝胶特效、自实现渲染管线** 四大模块。

---

## 1. 脚本执行顺序与全局依赖

由于同一帧 `LateUpdate` 中存在“墙体显隐 -> 墙面颜料显隐同步 -> 动态阴影剔除绘制”的因果链，项目通过 `[DefaultExecutionOrder]` 严格固定了每帧收尾阶段的执行顺序：

```mermaid
flowchart LR
    L1["1. 默认顺序 (0)<br/>QuarterCamera.LateUpdate()<br/>JellyVisuals.LateUpdate()"] --> L2["2. Order(100)<br/>LabWalls.LateUpdate()<br/>根据镜头/遮挡更新墙体 Renderer.enabled"]
    L2 --> L3["3. Order(110)<br/>PaintTrail.LateUpdate()<br/>同步墙面颜料 Renderer.enabled 匹配宿主墙体"]
    L3 --> L4["4. Order(200)<br/>PlayroomLighting.LateUpdate()<br/>绘制静态/动态阴影图并更新全局着色器参数"]
```

> **为什么这个顺序很关键**：在 `QuarterTurn` 中，`LabWalls` 隐藏中央隔墙后，`PaintTrail` 必须立即把附着在该隔墙侧面的湿漆一并隐藏，避免“墙消失了漆还飘在空中”；同时 `PlayroomLighting` 必须等待 `JellyVisuals` 更新完形变/溶解网格以及门板移动完毕后再渲染动态阴影图。

---

## 2. 流程管理、关卡资产与界面模块

### 2.1 `Campaign.cs` — 战役数据与本地进度存档
- **位置**：[Campaign.cs](../Game/Assets/RollAndStain/Runtime/Campaign.cs)
- **功能**：继承自 `ScriptableObject`，集中保存菜单场景名 `menuScene` 与有序关卡数组 `stages`（每项包含稳定 `Id`、场景名 `Scene`、显示标题 `Title` 和副标题 `Focus`）。
- **核心机制**：
  - 使用 `rollandstain.route.{id}.bestTime` 键在 `PlayerPrefs` 中保存每条路线的最快通关时间（最小钳制 `0.01s`）。
  - `IsCleared(index)` 判断 `BestTime(index) > 0f`，`IsUnlocked(index)` 规定第 0 关默认解锁、其余关卡需上一关已通关。
  - **为什么用稳定 `Id`**：调整 `Campaign.asset` 中关卡顺序时，生成器按 `Id` 匹配几何布局，且本地通关纪录随 `Id` 绑定，不会串关。

### 2.2 `GameFlow.cs` — 9 状态主流程控制器
- **位置**：[GameFlow.cs](../Game/Assets/RollAndStain/Runtime/GameFlow.cs)
- **状态机枚举 `Mode`**：`Arriving`（淡入黑幕）→ `Title` / `StageSelect`（标题页，仅当 `stageIndex < 0`）或 `Running`（关卡运行态）↔ `Paused`（暂停）→ `Respawning`（坠落溶解与复活） / `Finishing`（过门演出）→ `Cleared`（结算弹窗）→ `Loading`（淡出切场景）。
- **关键流程**：
  - **开场**：在 `Start()` 中绑定 `GameHud` 与 `FeedbackAudio`，若在关卡内则将玩家置于 `startPoint`，触发 `QuarterCamera.FrameStartWall()` 展示起点涂鸦墙，协程 `Arrive()` 淡出黑幕后开放输入。
  - **暂停与计时**：暂停与结算阶段将 `Time.timeScale` 设为 `0f`，使用 `Time.unscaledDeltaTime` 驱动 UI 黑幕淡入淡出和动画协程（`Animate()`），并在 `OnDestroy()` 中兜底恢复 `Time.timeScale = 1f`。
  - **重试与溶解**：玩家掉入 `ServiceFloor` 触发器（传出服务地面高度 `bounds.max.y`）或跌破 `deathHeight` / 按 `R` 时进入 `Respawning`；仅接触服务地面时触发 `JellyVisuals.Melt()` 协程，按 `R` 主动重试则直接黑幕快切回最近检查点或起点，并保持原形态、镜头朝向复活点 `Spawn.forward`。
  - **通关过门**：进入 `Finish` 触发区后立即停表，依次执行“滚至门前 `StagingPosition` → `SettleExitRoll()` → 播放卷帘音效并升起 `LabExitDoor` → 滚入 `InteriorPosition` → `RecordClear()` 保存成绩并弹窗”。

### 2.3 `GameHud.cs` & `FeedbackAudio.cs` — UI Toolkit 界面与音效反馈
- **位置**：[GameHud.cs](../Game/Assets/RollAndStain/Runtime/GameHud.cs)、[FeedbackAudio.cs](../Game/Assets/RollAndStain/Runtime/FeedbackAudio.cs)
- **UI 绑定**：直接操作 [Flight.uxml](../Game/Assets/RollAndStain/UI/Flight.uxml) 的 `VisualElement`，在运行时通过 `Painter2D` 矢量绘制左下角路线转向图标（`DrawTurnGlyph`），并做字段变化缓存（仅当形态、跳跃次数、朝向、0.1s 计时或重试次数变化时更新文本/CSS 类并触发 `Pulse` 缩放脉冲）。
- **防误触保护**：`waitForSubmitRelease` 在结算弹出时记录确认键是否仍处于按住状态，通过 `TrickleDown` 拦截 `NavigationSubmitEvent` 直到松手，防止按着空格/回车过关时直接跳过结算页。
- **暂停调色开关**：`ShowPause` 检测场景内是否存在 `PlayroomLighting`，动态挂载 `PHONG SHADING / GOURAUD SHADING` 按钮。
- **音效**：`FeedbackAudio` 在 `Awake()` 严格校验 9 个 `SoundCue`（`Flip, Jump, AirJump, Land, Shift, Fall, Checkpoint, Clear, Shutter`）均已绑定，随后通过 `AudioSource.PlayOneShot` 零分配播放。

### 2.4 `StageZone.cs`, `LabExitDoor.cs`, `LaunchRamp.cs` — 关卡交互触发与标记
- **[StageZone.cs](../Game/Assets/RollAndStain/Runtime/StageZone.cs)**：统一处理 `Checkpoint`（触发器，按 `checkpointOrder` 单调激活并替换亮环材质）、`Finish`（触发器，关联 `LabExitDoor`）、`ServiceFloor`（物理碰撞体 `OnCollisionEnter`，触发凝胶溶解）。
- **[LabExitDoor.cs](../Game/Assets/RollAndStain/Runtime/LabExitDoor.cs)**：管理卷帘门门板 `shutter` 的局部偏移升降及 `StagingPosition` / `InteriorPosition` 锚点。
- **[LaunchRamp.cs](../Game/Assets/RollAndStain/Runtime/LaunchRamp.cs)**：标记发射坡道，向 `ShapeMotor` 提供专属球体冲坡最高速度 `BallSpeed = 17.8f`（普通平地为 `12f`）。

---

## 3. 角色控制与摄像机模块

### 3.1 `ShapeMotor.cs` — 立方体/球体双形态物理控制器
- **位置**：[ShapeMotor.cs](../Game/Assets/RollAndStain/Runtime/ShapeMotor.cs)
- **物理基础**：禁用刚体自带重力与旋转（`useGravity = false, freezeRotation = true`），以 `ContinuousDynamic` 碰撞模式 + 半径 `0.46f` 的 `SphereCollider` 作为统一碰撞体，保证切换形态时物理边界稳定、不卡墙缝。
- **核心运动机制**：
  1. **立方体步进翻滚（`DriveCube`）**：
     - 沿相机正交四向每步精确翻滚 `1m`（贴墙时通过 `LimitCubeStep` 提前探测墙面距离缩短步长，若距离过短则表现为原地撞墙前倾动画 `leaning` 并输出挤压向量 `WallSqueeze`）。
     - 支持**半途反向回滚**（按相反方向键沿原轨迹平滑退回原格）以及**起跳打断翻滚**（按 `PastFlipMidpoint()` 以实际步长的一半判断是否完成该步朝向累积）。
  2. **球体惯性滚动与斜坡预测（`DriveBall`）**：
     - 支持全向摇杆/斜向输入，高加速 `21 m/s²`、反向急刹 `1.45×` 加速、松键低阻尼滑行 `2.2 m/s²`。
     - **上坡接缝预判**：向输入前方 `0.33m` 发射辅助射线，提前采用上坡法线投影速度，避免高速球体撞到平地转斜坡的棱角发生弹跳。
     - **形态切换动量规则**：在地面从球体切回立方体立即清零水平速度实现“急刹”；在空中切换则保留起跳速度。
  3. **跳跃手感调校（借鉴《蔚蓝》）**：
     - **土狼时间（Coyote Time）**：离开平台边缘 `0.11s` 内仍算一段跳；
     - **跳跃输入缓冲（Jump Buffer）**：落地前 `0.14s` 内按空格会在着地瞬间自动起跳；
     - **可变跳高与滞空减重**：上升期松开空格立即把竖直速度截断至 `4.6f`，长按且接近顶点（`|vy| < 1.2`）时重力乘 `0.7` 延长滞空微调窗口；支持空中二段跳（初速度 `0.91 * jumpSpeed`）。
     - **真实着地速度记录**：用 `previousVerticalSpeed` 缓存上一物理步的竖直速度，避免 PhysX 接触解算先一步清零 `velocity.y` 导致漏播着地压扁与溅墨效果。

### 3.2 `QuarterCamera.cs` 与 `LabWalls.cs`
（详见 [COURSE_REQUIREMENTS.md §1](COURSE_REQUIREMENTS.md#1-camera摄像机)）

---

## 4. 加分亮点系统：流体颜料与 Surface Nets 凝胶溶解

### 4.1 `JellyVisuals.cs` + `GelMelt.cs` + `GelSurface.cs` — 物理形变与实时等值面凝胶溶解
- **常态果冻弹性**（[JellyVisuals.cs](../Game/Assets/RollAndStain/Runtime/JellyVisuals.cs)）：监听 `ShapeMotor.Feedback` 事件（翻滚、变形、起跳、二段跳、按 `LandingSpeed` 分级的着地冲击），以二阶阻尼弹簧更新体积守恒缩放，并在二段跳时触发 `airSpin` 360° 前翻。
- **坠落凝胶溶解（`GelMelt` + `GelSurface`）**：当角色跌入服务地面时，没有使用简单的透明度淡出，而是用 CPU 实时体素场提取液态等值面网格（耗时 `0.78s`）：
  1. [GelSurface.cs](../Game/Assets/RollAndStain/Runtime/GelSurface.cs) 维护一个 `105 × 37 × 105` 的三维标量密度场（网格间距 `1/28 m`，等值阈值 `0.25`）。
  2. [GelMelt.cs](../Game/Assets/RollAndStain/Runtime/GelMelt.cs) 每帧向场内写入：
     - 主体团块：用 $L_8$ 范数与 $L_2$ 范数插值，把圆角方块自然“融化”成椭球液池并向外铺展；
     - 9 束飞溅液舌、抛物线飞滴与拉丝颈部（带入落水前的水平惯性漂移 `drift`）；
     - 8 个**负密度侵蚀球**在胶液内部撑开不规则破洞，使液膜分裂成独立收缩的小胶块直到网格完全清空（`vertexCount == 0`）。
  3. `GelSurface.Build()` 遍历超越阈值的网格边，用 **Surface Nets** 在每个交界体素内求交点均值生成平滑共享顶点与法线，直接替换角色正在使用的 `MeshFilter.sharedMesh`，从而自动继承半透明折射材质 `Slime Gel` 与动态阴影投射。

### 4.2 `PaintTrail.cs` — 多表面 GPU 湿漆流体模拟
- **位置**：[PaintTrail.cs](../Game/Assets/RollAndStain/Runtime/PaintTrail.cs)
- **核心架构**：
  1. **动态按需分配与资源预算**：角色接触任意静态 `BoxCollider` 顶面（`face = 0`）或可渲染墙面侧面（`face = 1..4`，经 `PaintableSide()` 排除隐藏碰撞壳、服务地面和活动卷帘门）时，才为其分配一对乒乓 `ARGBHalf` 线性 `RenderTexture`（按 `24 texel/m` 计算，单面最大 `320×320`），受总显存预算 `TexelBudget = 1,400,000` 与最大表面数 `MaxSurfaces = 32` 约束，蒸发殆尽或超过 `EmptyAfter = 27s` 自动释放回收。
  2. **多通道物理状态**：每个像素的 `R` 存储立方体橙漆厚度、`G` 存储球体青漆厚度、`B` 存储局部湿度（`wetness`）。
  3. **交互式流体步进**：在 `FixedUpdate()` 中调用 `Hidden/RollAndStain/Paint Flow` 着色器进行 GPU Ping-Pong 迭代（活跃期 `25 Hz`，干燥期降频至 `7 Hz` 省性能）：
     - 将角色起跳/落地/翻滚轨迹作为线段笔刷（`Segment`）沉积到对应颜料通道并激发径向冲击波（`Ripple`）；
     - 受重力沿斜坡法线投影的分量推动向下流动；
     - 结合湿度驱动的 4 邻域扩散混合（橙青相遇自动混色），随干燥与固定厚度蒸腾逐步收缩消退。
  4. **立体高度场与边缘垂滴裙边**：`CreateMesh()` 为顶面生成 `24×24` 细分网格供顶点着色器隆起，并为四周加上 `32×8` 的垂直边缘裙边（`AddEdge`），由 `Liquid Ink.shader` 渲染挂边垂落的颜料流苏。

---

## 5. 自实现光照与 Lab 展示模块

- **[PlayroomLighting.cs](../Game/Assets/RollAndStain/Runtime/PlayroomLighting.cs)**：负责正式路线与标题场景的全局光照参数上传、Z 轴分桶光源纹理 `_PlayroomLightTable` 构建，以及 2048 静态 / 1024 动态双阴影图的渲染与自动恢复。
- **[CourseLighting.cs](../Game/Assets/RollAndStain/Runtime/CourseLighting.cs)**：负责 `RenderingLab` 单光源角度/阴影/Gouraud/线框/UV 棋盘格参数分发与 1024 深度图重绘。
- **[CourseShadowMap.cs](../Game/Assets/RollAndStain/Runtime/CourseShadowMap.cs)**：封装光源空间正交视锥构造、`RFloat`（回退 `ARGBHalf`）深度 `RenderTexture` 管理与 `CommandBuffer` 深度通道提交（自动过滤空网格，并支持 `onlyVisible` 按需跳过禁用或关闭阴影投射的物体）。
- **[RenderingLab.cs](../Game/Assets/RollAndStain/Runtime/RenderingLab.cs)**：绑定 [RenderingLab.uxml](../Game/Assets/RollAndStain/UI/RenderingLab.uxml) 控件，驱动模型切换、统计网格顶点/三角面数、鼠标轨道环绕与缩放及非对称视锥偏移。
