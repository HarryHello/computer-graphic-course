# 着色器、程序化建模与编辑器管线

本文件详细介绍项目中的全部 **自定义 HLSL 着色器**、**Editor 程序化关卡/美术生成器** 以及 **贴图与外部资产溯源**。

---

## 1. 自定义着色器与 HLSL 库（7 个文件）

全部位于 [final/Game/Assets/RollAndStain/Art/Shaders/](../Game/Assets/RollAndStain/Art/Shaders/)：

| 文件 | 渲染管线 / 类型 | 核心功能与技术亮点 |
| :--- | :--- | :--- |
| [RollAndStainPhong.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPhong.hlsl) | 公共 HLSL 库 | 提供 `RollAndStainPhong()`（经典 Lambert + 反射向量高光）与 `RollAndStainDepthPCF()`（斜率自适应深度偏移 + 3×3 PCF 阴影采样） |
| [RollAndStainPlayroomLighting.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPlayroomLighting.hlsl) | Playroom 光照库 | 声明全球方向光、双阴影图与 Z 分桶光源表；实现 `PlayroomVisibility()`（静动态阴影合并）与 `PlayroomLamps()`（O(1) 分桶多光源循环） |
| [Playroom Phong.shader](../Game/Assets/RollAndStain/Art/Shaders/Playroom%20Phong.shader) | URP Opaque 主场景着色器 | 负责全部软胶墙板、踏板、坡道、地垫与卷帘。支持切线空间法线贴图、`Gouraud/Phong` 全局切换、环境反射探针，以及 `_WALL_ART` 局部投影涂鸦分支（用 `_WallArtRect` 钳制采样防止图集串色）；含 `DepthNormalsOnly` Pass |
| [Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader) | URP Lab 着色器 + 通用深度 Pass | 服务于 `RenderingLab` 展台与标本。支持 **Phong/Gouraud 切换**、**UV checker** 程序化棋盘格、基于 `fwidth(barycentric)` 的**抗锯齿三角线框**；同时提供 `LightMode = "RollAndStainCourseDepth"` 的 `CourseDepth` Pass，供全项目所有阴影图统一调用 |
| [Slime Gel.shader](../Game/Assets/RollAndStain/Art/Shaders/Slime%20Gel.shader) | URP Transparent 凝胶角色着色器 | 负责半透明果冻角色与溶解液态网格。包含 Fresnel 边缘光、双层清漆高光、内部条纹与环境反射，并采样 URP `_CameraOpaqueTexture`（`SampleSceneColor`）实现折射；支持 `Gouraud/Phong` 切换 |
| [Paint Flow.shader](../Game/Assets/RollAndStain/Art/Shaders/Paint%20Flow.shader) | URP Blit 求解器（Hidden） | 在 GPU 上通过 `Graphics.Blit` 迭代更新 `ARGBHalf` 颜料高度与湿度场：含胶囊线段笔刷沉积、落地径向冲击波、斜坡重力流、湿度驱动扩散混色及固定速率蒸腾 |
| [Liquid Ink.shader](../Game/Assets/RollAndStain/Art/Shaders/Liquid%20Ink.shader) | URP Transparent-10 湿漆着色器 | 读取求解器生成的 `_InkState`：顶点着色器按厚度隆起液面并贴合边缘；片元着色器结合高度梯度与双波叠加微法线实现湿润反光，并在四周裙边按位置正弦噪声裁剪出垂落液滴；受 `PlayroomVisibility` 阴影与壁灯高光影响 |

> **关键着色器设计巧思：`Slime Gel` 的差分折射**
>
> 因为 `Liquid Ink`（湿漆）渲染在 `Transparent-10` 队列，位于 `OpaqueTexture` 抓屏之后、角色（`Transparent`）之前，若角色直接用折射后的 `SampleSceneColor` 覆盖底色，会把脚下刚画出的湿漆擦除。因此 [Slime Gel.shader](../Game/Assets/RollAndStain/Art/Shaders/Slime%20Gel.shader#L91-L104) 只叠加 `(bent - straight) * 0.24` 折射扰动，再与 Alpha 混合协同保留背景湿漆。

---

## 2. 编辑器自动化管线（`RollAndStain.Editor`）

全部位于 [final/Game/Assets/RollAndStain/Editor/](../Game/Assets/RollAndStain/Editor/)，通过 Unity 顶部菜单 **Roll & Stain/** 提供一键重建与验证能力：

### 2.1 关卡与场景生成器（`LabCampaignBuilder` 分部类）
| 文件 | 菜单入口 / 职责 |
| :--- | :--- |
| [LabCampaignBuilder.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.cs) | 主重建入口（`RebuildCampaign`、单关重建、标题页重建），在保留场景原有 `Player`/`Camera`/`GameFlow`/`PaintTrail` 基础上重建房间、踏板、坡道、支架、检查点与出口，并在全量重建后执行验证与孤立网格清理（`PruneMeshes`） |
| [LabCampaignBuilder.Routes.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Routes.cs) | 声明 4 条路线的稳定 `Id`、房间跨度、出口位置、涂鸦图集像素选区 `GuideFinish`，以及各关精确的平台/坡道/检查点/箭头/测试路标定义 |
| [LabCampaignBuilder.Room.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Room.cs) | 生成 B1 软胶房间四壁、带门洞的后墙、天花板、第 1 关遮挡训练墙、服务地垫及排水口；布置壁灯并收集场景内所有 `staticCasters` 与 `movingCasters` 写入 `PlayroomLighting`，配置 `LabWalls` 与自定义 `ReflectionProbe` |
| [LabCampaignBuilder.Traversal.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Traversal.cs) | 路线物理与几何连通性校验（详见 [TESTING_AND_REPORT_GUIDE.md](TESTING_AND_REPORT_GUIDE.md)） |
| [LabCampaignBuilder.Validation.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Validation.cs) | 6 个场景、共享预制件、组件序列化引用、涂鸦材质与 RenderLab 标本完整校验（详见 [TESTING_AND_REPORT_GUIDE.md](TESTING_AND_REPORT_GUIDE.md)） |

### 2.2 程序化建模与 Lab 生成器
- **[SoftPlayroomArt.cs](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs)**：
  - 统一生成并维护 `Soft Playroom/Materials/` 下所有泡棉、胶体、湿漆与起点涂鸦材质（含自动纠正贴图导入参数及强制关闭图集 Mipmap）。
  - 依据尺寸毫米键值缓存与复写 `Soft Playroom/Meshes/` 下的程序化网格资产，并在 `PruneMeshes()` 中通过 `AssetDatabase.GetDependencies` 清理失去引用的旧网格文件，防止调参产生垃圾资产。
- **[RenderingLabBuilder.cs](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs)**：
  - 菜单 `Roll & Stain/Rebuild rendering lab` 一键重建 `RenderingLab.unity`，生成展示台、10×18 UV 球、倒角立方体，实例化外部模型 `PlatformTrestle.fbx` 并用 `FitModel()` 归一化，最后调用 `TriangleMesh()` 为所有标本烘焙 `UV2` 重心坐标线框网格。
- **[RollAndStainBuildCheck.cs](../Game/Assets/RollAndStain/Editor/RollAndStainBuildCheck.cs)**：
  - 实现 `IPreprocessBuildWithReport`，在执行 Unity Build 打包（macOS / Windows）前自动拦截并运行 `ValidateBuildScenes()`。
- **[MacPlayerDisplayName.cs](../Game/Assets/RollAndStain/Editor/MacPlayerDisplayName.cs)**：
  - 在 `#if UNITY_STANDALONE_OSX` 下通过 `[PostProcessBuild]` 回调修改 macOS `.app` 包内 `Contents/Info.plist` 的 `CFBundleName` 与 `CFBundleDisplayName` 为 `PlayerSettings.productName`（`Roll & Stain`），并调用 `MacOSCodeSigning.CodeSignAppBundle` 重新签名。

---

## 3. 美术资产与外部来源清单（用于报告引用与合规声明）

| 资产 / 目录 | 生成方式 / 版权来源 | 用途 |
| :--- | :--- | :--- |
| `foam_*` / `floor_*`（6 张 1K 贴图） | MiniMax M4 编写的确定性 Python 脚本 [generate_b1_surfaces.py](../art/generate_b1_surfaces.py)（纯 `numpy + Pillow`，固定种子 `20261210`），无外部图片与 AI 生图 | 墙板、踏板与服务地垫的 Albedo、切线法线及 AO/光滑度贴图（详见 [SOURCES.md](../Game/Assets/RollAndStain/Art/Soft%20Playroom/Surfaces/SOURCES.md)） |
| [Route doodles.png](../Game/Assets/RollAndStain/Art/Soft%20Playroom/Route%20doodles.png) | OpenAI 图像模型生成的 1774×887 透明图集 | 4 关起点操作教学涂鸦（WASD+Space / Tab / Q+E / 二段跳） |
| [UI/Brand/](../Game/Assets/RollAndStain/UI/Brand/)（`AppIcon.png`、`Wordmark.png`、`Tag.png`） | OpenAI 图像模型生成的 3 张透明 PNG | 桌面应用图标、标题页手绘风字标，以及选关/暂停/结算面板 `R&S` 徽标 |
| [PlatformTrestle.fbx](../Game/Assets/RollAndStain/Art/Rendering%20Lab/PlatformTrestle.fbx) | 小组在 Blender 中建模的 [RollAndStainLabKit.blend](../art/RollAndStainLabKit.blend) 导出 | 课程要求的“Model import & Mesh viewing”外部建模导入展示 |
| `Nunito-Display.ttf` / `Nunito-Medium.ttf` | SIL Open Font License 1.1（[Nunito-OFL.txt](../Game/Assets/RollAndStain/UI/Fonts/Nunito-OFL.txt)） | UI Toolkit 界面圆体字 |
| `Art/Audio/*.wav`（9 个音效） | 项目内置音效资源 | 翻滚、跳跃、二段跳、着地、变形、坠落、检查点、通关与卷帘门反馈 |
