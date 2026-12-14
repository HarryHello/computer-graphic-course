# 验证测试体系、报告素材与答辩指南

本文件总结项目的自动化验证工具链（均已在 `b11039583` 版本实测全部通过），并提供直接可用的课程报告结构、截图清单与答辩高发问答参考。

---

## 1. 自动化质量保障体系

### 1.1 静态路线与构建门禁（`Validation` + `Traversal` + `RollAndStainBuildCheck`）
- **预构建拦截**：[RollAndStainBuildCheck.cs](../Game/Assets/RollAndStain/Editor/RollAndStainBuildCheck.cs) 在任意打包前自动触发 `LabCampaignBuilder.ValidateBuildScenes()`。
- **场景与预制件检查**（[LabCampaignBuilder.Validation.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Validation.cs)）：
  - 核对 `EditorBuildSettings` 中 6 个场景均启用且标题场景位于首位；
  - 核对 `Player.prefab`、`Flight Systems.prefab`、9 个音效槽位及材质、相机、灯光、颜料、出口门、`RenderingLab` 标本所有部件引用非空；
  - 核对每关起点涂鸦材质启用了 `_WALL_ART` 且图集关闭 Mipmap、采样边界合法；
  - 核对 `StageZone` 包含 1–3 号检查点（Spawn 在触发盒内且下方有支撑）、1 个 `Finish`（门前后均有支撑且卷帘碰撞有效）以及 1 个 `ServiceFloor`（非触发器且高度匹配 `-4.8m`）。
- **物理与几何连通性检查**（[LabCampaignBuilder.Traversal.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Traversal.cs)）：
  - `RequireFloor`：发射射线检测所有起点、路标、起跳/落点、复活点与门内外位置下方的碰撞高度偏差不超过 `0.045m`（并屏蔽上方遮挡与 `StageZone` 触发盒）；
  - `CheckGroundPath`：沿 `J0` 地面路线每 `0.1m` 采样一次，允许的最大板缝不超过 `ShapeMotor.ProbeRadius`（`0.38m`），相邻落差不超过 `0.14m`；
  - `CheckJump` & `CheckLaunch`：直接读取角色真实的 `jumpSpeed`、`AirJumpScale`、`CubeAirSpeed`、`RiseGravity`、`FallGravity` 与 `LaunchRamp.BallSpeed`，通过抛物线运动学公式校验每段一段跳/二段跳和冲坡飞跃是否物理可达。

### 1.2 EditMode 与 PlayMode 自动化测试（已实测通过）

| 测试套件 | 测试文件 | 用例数 & 实测结果 | 验证内容 |
| :--- | :--- | :--- | :--- |
| **构建场景验证** | `LabCampaignBuilder.ValidateBuildScenes` | 6 场景 4 路线全部通过 | 命令行无图形校验全量场景与预制件 |
| **EditMode Tests** | [SceneValidationTests.cs](../Game/Assets/RollAndStain/Tests/EditMode/SceneValidationTests.cs)<br>[SurfaceTests.cs](../Game/Assets/RollAndStain/Tests/EditMode/SurfaceTests.cs) | **28 / 28 通过**（0 失败） | 反向变异注入测试（故意破坏字段/悬空起点/禁用坡道/截断窄梁/篡改跳跃速度等验证校验器必报错）+ 墙体退避几何与侧面涂漆过滤单元测试 |
| **PlayMode Tests** | [CampaignPlayTests.cs](../Game/Assets/RollAndStain/Tests/PlayMode/CampaignPlayTests.cs)<br>[PlayroomTests.cs](../Game/Assets/RollAndStain/Tests/PlayMode/PlayroomTests.cs) | **9 / 9 通过**（0 失败，耗时 19.3s） | **虚拟键盘端到端跑通全部 4 关**（核对检查点、双坡飞跃、卷帘物理升起过门、结算按钮与返回标题）；以及阴影丢帧恢复、隐藏隔墙静态阴影保留、卷帘门不沾侧漆/起跑墙正常沾漆、暂停/Gouraud 切换/R 重试、RenderingLab 交互、标题 4 关列表、高速落地与双形态溶解复活 |

#### 复现验证命令（在仓库根目录运行）
> 执行前请关闭占用当前项目的 Unity 编辑器，并将 `UNITY_EDITOR` 设为 `/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity`（或本地对应路径）。

```sh
# 1. 构建前全场景与预制件校验
"$UNITY_EDITOR" -batchmode -nographics -projectPath "$PWD/final/Game" \
  -executeMethod LabCampaignBuilder.ValidateBuildScenes -quit -logFile -

# 2. 运行 EditMode 测试
mkdir -p final/build
"$UNITY_EDITOR" -batchmode -projectPath "$PWD/final/Game" -runTests \
  -testPlatform EditMode -testResults "$PWD/final/build/edit.xml" -logFile -

# 3. 运行 PlayMode 测试（需要图形环境）
"$UNITY_EDITOR" -batchmode -projectPath "$PWD/final/Game" -runTests \
  -testPlatform PlayMode -testResults "$PWD/final/build/play.xml" -logFile -
```

---

## 2. 课程报告 & PPT 推荐结构

1. **项目概述与选题设计**：介绍游戏概念（立方体步进 vs 球体动量双形态平台跳跃）、四条递进式关卡设计（见 [DESIGN.md](../DESIGN.md)）与整体软件架构（引用 [docs/README.md](README.md) 架构图）。
2. **核心图形学必做项实现（重点篇幅）**：按 [COURSE_REQUIREMENTS.md](COURSE_REQUIREMENTS.md) 的 8 个模块展开，突出说明**禁用 Unity 原生平行光与阴影后，如何从矩阵推导到 HLSL 片元完成自实现 Phong 光照、Gouraud 对比及双分辨率线性深度阴影图**。
3. **三维建模与材质管线**：介绍 Blender `PlatformTrestle.fbx` 建模导出流程、C# 程序化倒角/拼插垫网格生成（耳切法三角化）以及 Python 确定性生成的无缝 PBR 贴图。
4. **物理交互与拓展亮点**：
   - 《蔚蓝》式跳跃容错机制（土狼时间、输入缓冲、可变跳高）与形态切换速度规则；
   - 基于 GPU Ping-Pong `RenderTexture` 的多表面混合湿漆流体（扩散、斜面重力流、边缘垂滴）；
   - 基于 3D 密度场与 Surface Nets 实时等值面的凝胶溅落溶解特效。
5. **工程质量与测试验证**：介绍 `ValidateBuildScenes` 物理/运动学静态检验以及 28 个 EditMode + 9 个 PlayMode 自动化测试用例。

---

## 3. 截图与演示视频拍摄清单

建议按以下清单截取高分辨率画面用于报告配图与 `demo/` 提交包：

| 对应需求 / 亮点 | 推荐拍摄场景 | 操作与展示重点 |
| :--- | :--- | :--- |
| **Model import & Mesh viewing** | `RenderingLab` | 切换 **Trestle**，勾选 **Triangle mesh**，截取展示 Blender 导入模型、三角线框及右侧顶点数/面数统计 |
| **Phong vs Gouraud 对比** | `RenderingLab`（选 **Sphere**） | 保持机位与 `Light direction` 不变，分别截 **Phong** 与 **Gouraud** 两张图拼成对比（球面高光圆滑 vs 菱形插值失真最明显） |
| **Texture mapping** | `RenderingLab` & `FirstMarks` | 在 Lab 勾选 **UV checker** 截棋盘格；在关卡开头截“涂鸦墙 + EVA 泡棉颗粒质感 + 紫色箭头” |
| **Shadow 实时转动** | `RenderingLab` | 拖动 `Light direction` 从 `-90°` 到 `+90°`，或对比 `Shadows` 开/关画面；在关卡内截角色与高台/隔墙投下的双层软阴影 |
| **关卡内光照模式切换** | `FirstMarks` 或 `QuarterTurn` | 按 `Esc` 展示暂停菜单的 **PHONG / GOURAUD SHADING** 按钮，并截切模式后场景与果冻角色高光变化 |
| **湿漆流体与混色** | `Slipstream` 或 `FirstMarks` | 先以立方体留下橙漆，再切换球体轧过留下青漆，近景截取混色与边缘垂滴（Edge Drip）效果 |
| **Surface Nets 凝胶溶解** | 任意关卡服务地垫 | 跳下平台落到靛蓝地垫，录屏或连拍液滴飞溅与膜面破洞收缩消失过程 |
| **过门动画与结算** | 任意关卡终点 | 触发终点后录制角色停步→卷帘升起→滚入暗门→结算弹窗完整序列 |

---

## 4. 现场演示建议流程（3–5 分钟）

1. **标题页起手（20s）**：展示 `RollAndStainTitle` 透明凝胶展台与 UI，点击 **RENDERING LAB**。
2. **Rendering Lab 集中验明 8 项必做（90s）**：
   - 选 **Sphere** → 切换 **Phong / Gouraud** 对比高光 → 拖动 **Light direction** 演示自实现阴影随光源转动 → 开关 **Shadows** 对比；
   - 鼠标拖拽环绕、滚轮缩放演示 **Camera** 与 **Transform**；
   - 切到 **Trestle** → 打开 **Triangle mesh** 与 **UV checker** 展示 **Model import & Mesh viewing** 与 **Texture mapping**。
3. **正式关卡实机演示（90–120s）**：
   - 返回标题进入 **First Marks**：展示开场涂鸦运镜、立方体 1m 翻滚、地面/墙面双色湿漆混色、按 `Esc` 演示关卡内 **Phong / Gouraud** 切换；
   - 故意跌落服务地垫演示 **Surface Nets 凝胶溅落溶解** 与保留形态复活；
   - 演示 **Slipstream** 冲坡飞跃或 **Quarter Turn** `Q/E` 四向视角与中央隔墙遮挡隐藏，最后过门弹出结算完成闭环。

---

## 5. 老师与助教高发提问 Q&A

**Q1：你们用的 Unity3D，怎么证明 Phong 光照和阴影不是引擎自带管线算的？**
> **答**：在 `LabCampaignBuilder.Room.cs` 和 `RenderingLabBuilder.cs` 中，我们把 `RenderSettings.sun` 设为 `null`、关闭了相机的 `renderShadows`、并且把场景里所有 Unity `Light` 组件都 `enabled = false`。真正负责渲染的是自写的 `Playroom Phong.shader`、`Course Surface.shader` 和 `Slime Gel.shader`：光照计算直接调用 `RollAndStainPhong.hlsl` 里的 `dot(N, L)` 和 `pow(saturate(dot(reflect(-L, N), V)), exponent)`；阴影图由 C# 的 `PlayroomLighting` / `CourseLighting` 通过 `CommandBuffer` 主动提交自定义 Pass `CourseDepth` 绘制到 `RFloat` `RenderTexture`，片元阶段再用 `RollAndStainDepthPCF()` 手动投影并做 3×3 PCF 比较。

**Q2：你们的 Phong 高光公式用的是标准 Phong 还是 Blinn-Phong？背光面怎么处理的？**
> **答**：是标准 Phong，使用内置反射向量 `reflect(-toLight, normal)` 与视线 `view` 点乘求幂，并且做了 `diffuse > 0.0 ? specular : 0.0` 判断，防止背面出现穿透高光。

**Q3：为什么切换 Gouraud 模式时，壁灯的光斑没有像大面片顶点那样剧烈失真？**
> **答**：这是我们专门做的处理（见 `RollAndStainPlayroomLighting.hlsl` 第 41 行注释）。场景主顶灯与补光会严格按 `_PlayroomGouraud` 切换为顶点着色器求值并在片元插值，这在 Rendering Lab 的低模球和关卡角色上非常明显；而局部壁灯射程短、变化剧烈，若强行放在粗网格大墙面的顶点算，墙面三角剖分方向会拉出条带，所以保留在片元按 Z 分桶表采样。

**Q4：你们场景里有那么多壁灯，在自定义着色器里怎么避免每像素遍历所有灯光卡顿？**
> **答**：`PlayroomLighting.UploadLamps()` 在加载时沿房间 Z 轴每 6 米划分一个格子，把所有壁灯的参数和每个格子命中的灯光索引编码进一张 `RGBAFloat` 浮点纹理 `_PlayroomLightTable`。片元着色器根据世界坐标 Z 算出所属格子索引，只需读那一行里的有效灯索引做局部循环。

**Q5：阴影图为什么用两张？如果物体旋转或斜面出现“阴影粉刺（Shadow Acne）”怎么解决的？**
> **答**：正式关卡面积大（最长达 100 多米），单张阴影图覆盖全图会导致角色阴影极度模糊。因此我们用 **2048×2048 静态阴影图** 只在加载时烘焙一次静止平台和隔墙，再用 **1024×1024 动态阴影图** 紧贴角色周围 21×17×24m 区域每帧更新（涵盖角色、溶解凝胶与升降卷帘），采样时取两张图可见度的最小值。深度比较时在 `RollAndStainDepthPCF()` 中根据表面法线与光线夹角 $\cos\theta$ 插值偏移量 `lerp(nearBias, slopeBias, 1 - N·L)`，同时消除斜坡粉刺和阴影悬浮。

**Q6：Rendering Lab 的“Triangle mesh”是怎么不依赖几何着色器实现抗锯齿线框的？**
> **答**：为了让跨平台（包括 macOS Metal）兼容，我们没有用 Geometry Shader，而是在编辑器预处理阶段（`RenderingLabBuilder.TriangleMesh()`）为线框版网格按三角形拆分顶点，向 `UV2` 写入重心坐标 `(1,0,0)`、`(0,1,0)`、`(0,0,1)`。片元阶段利用硬件偏导数 `fwidth(input.barycentric)` 配合 `smoothstep` 判断像素到三条边的屏幕空间像素距离，无论拉多远多近都能画出恒定宽度的抗锯齿边线。

**Q7：角色切换成立方体和球体时，为什么不直接换 `BoxCollider` 和 `SphereCollider`？**
> **答**：因为地板是分段拼装的平台块，如果立方体在地面用 `BoxCollider` 翻滚，棱角很容易卡进两块平台间的微小缝隙并产生不可控的物理弹跳。所以我们统一使用半径 `0.46m` 的 `SphereCollider` 配合较小半径的 `SphereCast(0.38m)` 探测地面，用数学运动学和四元数精确控制立方体外观的 `1m` 步进、质心抬升和撞墙挤压，既有稳健的物理碰撞又有扎实的视觉反馈。

**Q8：地板上的湿漆混合、流动和掉落溶解特效是怎么做的？**
> **答**：地板和墙面的湿漆是 `PaintTrail` 动态按需分配 `ARGBHalf` 纹理，用 `Paint Flow.shader` 做 GPU Ping-Pong 求解：R/G 通道分别存橙/青颜料量、B 通道存湿度，按斜坡重力方向流动、按湿度向四邻域扩散混色，并用顶点高度场 + 边缘裙边渲染立体厚度与挂边滴落；角色掉入服务地垫时，`GelMelt` + `GelSurface` 在 `105×37×105` 三维体素网格上叠加正密度液滴与负密度空洞，每帧用 Surface Nets 实时提取平滑等值面三角网格替换角色模型，无缝衔接原有透明折射材质和动态阴影。
