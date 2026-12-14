# Roll & Stain 项目文档总览与导读

本套文档面向课程小组成员编写，用于快速理解期末项目 **Roll & Stain** 的代码结构、图形学自实现模块、自动化建模与测试体系，并直接作为撰写课程报告、制作展示 PPT 与准备现场答辩的技术参考。

> 基线版本：`final-project` 分支（提交 `b11039583`，Unity `6000.3.28f1` + URP `17.3.0`）。

---

## 1. 文档导航与分工建议

| 文档 | 核心内容 | 适用场景 / 推荐阅读成员 |
| :--- | :--- | :--- |
| [COURSE_REQUIREMENTS.md](COURSE_REQUIREMENTS.md) | 课程 8 项必做要求逐项对照（含 Unity 必须自实现的 Phong 光照与阴影源码拆解） | 报告主体章节、PPT 核心算法页、答辩技术问答 |
| [RUNTIME_COMPONENTS.md](RUNTIME_COMPONENTS.md) | `Runtime/` 下全部 17 个脚本的职责、状态机、物理机制、流体颜料与 Surface Nets 凝胶溶解 | 报告“系统设计与实现”章节、玩法与加分亮点说明 |
| [SHADERS_AND_ART.md](SHADERS_AND_ART.md) | 7 个着色器/HLSL 文件、Editor 程序化建模与场景生成器、贴图与资产溯源 | 报告“着色器与建模管线”章节、美术与资产来源声明 |
| [TESTING_AND_REPORT_GUIDE.md](TESTING_AND_REPORT_GUIDE.md) | 场景校验、EditMode/PlayMode 测试清单、报告/PPT 大纲、截图标注表与答辩 Q&A | 测试验证章节、截图录制、现场演示与 QA 演练 |

已有上游设计文档：
- 玩法与视觉设计约定：[DESIGN.md](../DESIGN.md)
- 上手运行与命令速查：[README.md](../README.md)
- 技术债与演进记录：[TECH_DEBT.md](../TECH_DEBT.md)

---

## 2. 技术栈与程序集划分

项目位于 [final/Game/](../Game/)，总计约 7,558 行自写代码与着色器（含 C# 运行时、编辑器工具、HLSL 着色器及自动化测试）：

- **引擎与管线**：Unity `6000.3.28f1`、Universal Render Pipeline (`com.unity.render-pipelines.universal` `17.3.0`)
- **输入与界面**：Input System (`1.20.1`)、UI Toolkit (`Flight.uxml` / `Flight.uss` + `RenderingLab.uxml` / `RenderingLab.uss`)
- **建模与贴图**：Blender ([RollAndStainLabKit.blend](../art/RollAndStainLabKit.blend))、Python 程序化纹理脚本 ([generate_b1_surfaces.py](../art/generate_b1_surfaces.py))、编辑器几何生成 (`SoftPlayroomArt.cs`)
- **测试框架**：Unity Test Framework (`1.6.0`)

代码通过 4 个 `.asmdef` 明确隔离编译边界：

| 程序集 | 目录 | 职责与发布属性 |
| :--- | :--- | :--- |
| `RollAndStain.Runtime` | [Runtime/](../Game/Assets/RollAndStain/Runtime/RollAndStain.Runtime.asmdef) | 游戏核心运行逻辑、自定义光照/阴影、UI 与视觉特效；随正式构建发布 |
| `RollAndStain.Editor` | [Editor/](../Game/Assets/RollAndStain/Editor/RollAndStain.Editor.asmdef) | 程序化网格与材质生成、六场景重建、路线可行性校验、构建前检查；仅限 Editor |
| `RollAndStain.EditModeTests` | [Tests/EditMode/](../Game/Assets/RollAndStain/Tests/EditMode/RollAndStain.EditModeTests.asmdef) | 场景断链/校验器变异测试与数学几何单元测试（28 个用例） |
| `RollAndStain.PlayModeTests` | [Tests/PlayMode/](../Game/Assets/RollAndStain/Tests/PlayMode/RollAndStain.PlayModeTests.asmdef) | 真实渲染管线与输入驱动的端到端通关、暂停/Lab/阴影恢复测试（9 个用例） |

> 注：`Runtime/AssemblyInfo.cs` 与 `Editor/AssemblyInfo.cs` 使用 `[assembly: InternalsVisibleTo(...)]` 向测试程序集开放 `internal` 成员，避免为测试破坏对外 API 封装。

---

## 3. 整体架构图

```mermaid
flowchart LR
    subgraph Authoring["外部建模与纹理管线"]
        BL["Blender<br/>RollAndStainLabKit.blend"] -->|PlatformTrestle.fbx| ED_LAB
        PY["Python 脚本<br/>generate_b1_surfaces.py"] -->|6 张 1K PBR 贴图| ED_ART
        ATLAS["起点涂鸦图集<br/>Route doodles.png"] --> ED_ART
    end

    subgraph Editor["Editor 构建与验证管线 (RollAndStain.Editor)"]
        ED_ART["SoftPlayroomArt<br/>程序化网格与材质"] --> ED_CAMP["LabCampaignBuilder<br/>Routes / Room / 主流程"]
        ED_LAB["RenderingLabBuilder<br/>展示台与线框拓扑网格"] --> SCENES
        ED_CAMP --> SCENES
        ED_CAMP --> VAL["Validation + Traversal<br/>静态支撑/跳跃/冲坡/引用检查"]
        CHK["RollAndStainBuildCheck<br/>IPreprocessBuildWithReport"] --> VAL
    end

    subgraph Assets["场景与共享预制件"]
        SCENES["6 个 Build 场景<br/>Title + 4 关卡 + RenderingLab"]
        PREFAB["Campaign.asset<br/>Player.prefab / Flight Systems.prefab"]
        PREFAB --> SCENES
    end

    subgraph Runtime["运行时系统 (RollAndStain.Runtime)"]
        FLOW["GameFlow / GameHud<br/>流程状态机与 UI"]
        MOTOR["ShapeMotor + QuarterCamera<br/>角色控制与四向镜头"]
        VFX["JellyVisuals + GelMelt/GelSurface<br/>PaintTrail + Liquid Ink/Paint Flow"]
        LIGHT["PlayroomLighting / CourseLighting<br/>CourseShadowMap + 自实现 HLSL"]
    end

    SCENES --> Runtime
    TESTS["EditMode (28) & PlayMode (9)<br/>自动化回归测试"] -.验证.-> VAL
    TESTS -.端到端试玩与渲染验证.-> Runtime
```

---

## 4. 场景、预制件与目录清单

### 4.1 构建场景（按 `EditorBuildSettings.asset` 启用顺序）

| 序号 | 场景文件 | 作用 | 主要挂载核心组件 |
| :---: | :--- | :--- | :--- |
| 0 | [RollAndStainTitle.unity](../Game/Assets/RollAndStain/Scenes/RollAndStainTitle.unity) | 主标题与选关入口、动态凝胶展台 | `GameFlow` (`stageIndex = -1`), `GameHud`, `PlayroomLighting`, `LabWalls` |
| 1 | [FirstMarks.unity](../Game/Assets/RollAndStain/Scenes/FirstMarks.unity) | 第 1 关：方块 1m 步幅、二段跳与训练隔墙视线处理 | `GameFlow` (`0`), `ShapeMotor`, `QuarterCamera`, `PaintTrail`, `PlayroomLighting`, `LabWalls` |
| 2 | [Slipstream.unity](../Game/Assets/RollAndStain/Scenes/Slipstream.unity) | 第 2 关：球体加速、上下坡与高速冲坡飞跃 | 同上（`stageIndex = 1`，含 `LaunchRamp`） |
| 3 | [QuarterTurn.unity](../Game/Assets/RollAndStain/Scenes/QuarterTurn.unity) | 第 3 关：四向镜头旋转（Q/E）与双面软垫中央隔墙 | 同上（`stageIndex = 2`，含 `Switchback divider`） |
| 4 | [TransferWing.unity](../Game/Assets/RollAndStain/Scenes/TransferWing.unity) | 第 4 关：形态切换综合路线与逐级升高平台 | 同上（`stageIndex = 3`，含 `LaunchRamp`） |
| 5 | [RenderingLab.unity](../Game/Assets/RollAndStain/Scenes/RenderingLab.unity) | 课程图形学核心要求交互展示台 | `RenderingLab`, `CourseLighting` |

### 4.2 关键共享资产

- **[Campaign.asset](../Game/Assets/RollAndStain/Campaign.asset)**：唯一权威的关卡顺序、场景名、稳定 `Id`、标题和选关页练习重点配置。
- **[Player.prefab](../Game/Assets/RollAndStain/Player.prefab)**：玩家物理刚体（`Rigidbody` + `SphereCollider`）、`ShapeMotor` 移动参数及 `JellyVisuals` 形变/溶解外观。
- **[Flight Systems.prefab](../Game/Assets/RollAndStain/Flight%20Systems.prefab)**：`GameFlow`、`GameHud`、`UIDocument`（[Flight.uxml](../Game/Assets/RollAndStain/UI/Flight.uxml)）及 `FeedbackAudio`（9 个 `SoundCue` 音效）。

---

## 5. 建议的报告阅读路线

1. **先通读 [COURSE_REQUIREMENTS.md](COURSE_REQUIREMENTS.md)**：逐条核对老师列出的 8 项必做要求和 2 项自实现重点，可以直接对应到报告正文小节。
2. **再看 [RUNTIME_COMPONENTS.md](RUNTIME_COMPONENTS.md) 与 [SHADERS_AND_ART.md](SHADERS_AND_ART.md)**：补充物理手感设计、自定义表面液滴与 Surface Nets 凝胶溶解、程序化拼插垫建模等“额外亮点”。
3. **最后使用 [TESTING_AND_REPORT_GUIDE.md](TESTING_AND_REPORT_GUIDE.md)**：按截图标注表录制演示素材，用实测数据完成测试章节与答辩 Q&A 准备。
