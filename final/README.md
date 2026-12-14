# Roll & Stain

小组选择 **第 7 题：游戏建模和动画**，用 Unity 制作单人 3D 平台跳跃游戏。玩家在四间封闭实验室中切换立方体和球体，跨越平台和坡道，在地面和可触及的墙面留下颜料。

## 试玩

用 Unity **6000.3.28f1** 打开项目，在 Project 窗口打开标题场景后点击 Play。首次游玩选择 **Start Run**，也可通过 **Select Route** 进入已经解锁的关卡。[Unity 项目](Game/) · [标题场景](Game/Assets/RollAndStain/Scenes/RollAndStainTitle.unity)

| 按键 | 操作 |
| --- | --- |
| WASD 或方向键 | 按当前视角移动 |
| Tab | 切换球体与立方体 |
| 空格 | 跳跃，空中可再按一次 |
| Q / E | 左转或右转镜头 90° |
| R | 保持当前形态，回到最近的检查点或起点 |
| Esc | 暂停或继续 |

每关有三个检查点。角色掉到服务地面后会溅出胶滴，地上的凝胶逐渐破开、收缩并消失。复活时保留原形态，回到最近的检查点或起点，镜头朝向下一段主路线。按 R 可以直接重试。暂停菜单中的 **Restart Route** 会重开整关。

抵达出口后，角色在卷帘门前停下，等门升起后滚进门内。结算显示用时、重试次数及最快纪录提示。选择 **Next Route** 后画面淡入黑场，再进入下一关。最后一关的主按钮返回标题。每条路线在本机保存最快用时，首次通关解锁下一条路线。

## 项目结构

- 移动规则、关卡节奏和视觉约定见[游戏设计](DESIGN.md)。代码维护优先级和验证方法见[技术债清单](TECH_DEBT.md)。
- 面向课程报告、PPT 与答辩的完整项目文档见[项目文档总览](docs/README.md)与[课程要求逐项技术对照](docs/COURSE_REQUIREMENTS.md)。
- 六个场景包括标题、四个关卡和 Rendering Lab。可以直接打开任一关卡进入 Play 模式调试。[场景目录](Game/Assets/RollAndStain/Scenes/)
- [Runtime](Game/Assets/RollAndStain/Runtime/) 编译为随游戏发布的 `RollAndStain.Runtime`。[Editor](Game/Assets/RollAndStain/Editor/) 负责生成资产、重建场景和构建前校验。测试程序集和标有 `EditorOnly` 的路线锚点只用于开发。
- 关卡顺序、场景名、标题和选关页的练习重点统一在关卡资产里编辑。`Id` 关联布局与本机通关纪录，调整顺序时请移动完整条目。玩家预制件保存共享的控制参数。[Campaign.asset](Game/Assets/RollAndStain/Campaign.asset) · [Player.prefab](Game/Assets/RollAndStain/Player.prefab)
- 关卡布局定义踏板、坡道、检查点和出口。房间生成器负责墙板、壁灯和阴影投射物。各场景的 **Route Markers** 包含检查点和终点。[路线布局](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Routes.cs) · [房间生成器](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Room.cs)

## 重建与检查

修改单关布局后，保存编辑器中的工作，通过 **Roll & Stain → Rebuild route** 选择对应关卡。调整关卡顺序后，运行 **Rebuild laboratory campaign (all scenes)** 更新各场景的关卡序号。重建会重新生成并保存所选场景中的平台、房间和路标。只改标题或练习重点时，直接保存关卡资产即可。

**Roll & Stain → Validate laboratory routes** 检查当前关卡的起点、复活点、终点和门内外落脚点。它还会沿路线检查连续支撑、冲坡方向和飞跃距离，并根据角色的移动参数检查跳跃落点。[路线检查](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Traversal.cs)

**Roll & Stain → Validate build scenes** 检查六个场景、共享预制件、音效、涂鸦、灯光、阴影和 Rendering Lab 的模型引用。已打开的场景按编辑器中的当前状态检查。构建游戏前也会自动执行这项检查，全量重建通过检查后会把失去引用的尺寸网格移到废纸篓。[场景检查](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Validation.cs)

要检查已保存的版本，关闭该项目的编辑器，将 `UNITY_EDITOR` 设为 Unity 6000.3.28f1 可执行文件的完整路径，在仓库根目录运行以下命令。检查失败时会返回非零退出码。

```sh
"$UNITY_EDITOR" -batchmode -nographics -projectPath "$PWD/final/Game" \
  -executeMethod LabCampaignBuilder.ValidateBuildScenes -quit -logFile -
```

在 Unity 的 **Test Runner** 运行两组测试，或在仓库根目录依次执行以下命令。

```sh
mkdir -p final/build
"$UNITY_EDITOR" -batchmode -projectPath "$PWD/final/Game" -runTests \
  -testPlatform EditMode -testResults "$PWD/final/build/edit.xml" -logFile -
"$UNITY_EDITOR" -batchmode -projectPath "$PWD/final/Game" -runTests \
  -testPlatform PlayMode -testResults "$PWD/final/build/play.xml" -logFile -
```

[Edit Mode](Game/Assets/RollAndStain/Tests/EditMode/) 会在独立场景中模拟悬空复活点、缺失音效、失效坡道等错误，检查校验能否拦截。[Play Mode](Game/Assets/RollAndStain/Tests/PlayMode/) 需要图形设备。测试使用虚拟键盘跑完四关，检查过门、结算、返回标题、落地反馈、溶解复活和阴影图恢复。试玩结束后恢复测试前的成绩和输入设置。

构建时使用 Unity 的 **File → Build Profiles**，目标为 macOS 和 Windows。标题场景放在启用列表的第一位。

## 课程演示

标题场景和四条正式路线采用自实现的 Phong 光照。游玩中按 **Esc**，点击 **PHONG SHADING** 可让场景和角色的顶灯与补光切换为 Gouraud 逐顶点计算。局部壁灯在两种模式下都按像素计算光斑，避免在粗网格的墙面上拉出亮带。

关卡为平台和隔墙生成 2048 × 2048 固定阴影图，并用随角色更新的 1024 × 1024 阴影图记录角色和卷帘。两张图都从顶灯方向记录最近遮挡面的线性深度。接收面比较深度并做 3 × 3 邻域过滤。[关卡照明](Game/Assets/RollAndStain/Runtime/PlayroomLighting.cs) · [场景着色器](Game/Assets/RollAndStain/Art/Shaders/Playroom%20Phong.shader) · [共用光照与深度比较](Game/Assets/RollAndStain/Art/Shaders/RollAndStainPhong.hlsl)

从标题菜单选择 **Rendering Lab**。选中 **Sphere**，保持机位和灯光方向不变，即可对照 Phong 逐像素计算与 Gouraud 逐顶点计算的高光。调整 **Light direction** 可以观察阴影随光源转动，**Shadows** 用于对比开启和关闭的画面。拖动观察台可环绕模型，滚轮可拉近或拉远。

选择 **Trestle** 查看 Blender 导入的 FBX 平台支架。**Triangle mesh** 显示渲染模型的三角边，面板列出原始网格的顶点和三角形数量。**UV checker** 显示模型的 UV 分布，常态下展台和模型使用 B1 的 EVA 颜色贴图。[Blender 模块](art/RollAndStainLabKit.blend) · [导入模型](Game/Assets/RollAndStain/Art/Rendering%20Lab/PlatformTrestle.fbx)

演示场景与正式路线共用 Phong 漫反射、反射向量高光和阴影图绘制。编辑器内可用 **Roll & Stain → Rebuild rendering lab** 重建展示场景。[演示着色器](Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader) · [阴影图绘制](Game/Assets/RollAndStain/Runtime/CourseShadowMap.cs)

## 软胶拼插垫美术

主菜单使用完整手绘风字标，选关、暂停和结算面板使用 `R&S` 缩写。应用图标取自角色翻滚和留下颜料的动作。这组三张透明 PNG 由 OpenAI 图像模型生成。[字标与图标原图](Game/Assets/RollAndStain/UI/Brand/)

四条路线采用 B1「软胶拼插垫」风格。薄荷色墙板由带倒角的实体拼齿拼合，薄紫色拼缝位于墙板下方。第三关隔墙用连续的薄荷绿圆边包住双面的竖向拼板。踏板、窄梁和坡道使用奶油黄 EVA 软垫和厚圆角紫色底座。壁灯采用斜向下的暖白椭圆灯罩，终点采用可升起的浅紫软卷帘。

角色坠落时，[GelMelt](Game/Assets/RollAndStain/Runtime/GelMelt.cs) 在落点附近叠加三维密度场。正值形成胶液和飞溅的液滴，负值在胶液中撑开孔洞。[GelSurface](Game/Assets/RollAndStain/Runtime/GelSurface.cs) 用 Surface Nets 逐帧生成等值面网格，角色材质和动态阴影共用这张网格。复活时恢复原模型。

Unity 的 **Roll & Stain → Rebuild laboratory campaign (all scenes)** 从路线几何生成模型、关卡和标题场景。拼齿轮廓、倒角、踏板尺寸和灯罩由编辑器脚本生成，生成的网格和材质位于 [Soft Playroom](Game/Assets/RollAndStain/Art/Soft%20Playroom/)。修改模型后使用正常关卡入口试玩，并检查窄梁、斜坡、转向时的隔墙两面和出口动画。[场景生成器](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.cs) · [建模与材质生成器](Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs)

起点墙板共用一张由 OpenAI 图像模型生成的[透明涂鸦图集](Game/Assets/RollAndStain/Art/Soft%20Playroom/Route%20doodles.png)。[关卡布局](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Routes.cs)中的 `GuideFinish` 以图集左上角为原点选取各关的像素范围。带涂鸦的墙始终使用一块面板。图集关闭 Mipmap，着色器将采样限制在选区边缘的像素中心，防止相邻图案串色。替换图集时，若尺寸或排版有变化，需同步调整范围并重建四关。

MiniMax M4 制作了 EVA 和服务地垫的可平铺贴图。每套包括 1K 颜色、切线空间法线和打包的表面贴图。Unity 材质赋予墙板、踏板和服务地垫颜色。[贴图来源](Game/Assets/RollAndStain/Art/Soft%20Playroom/Surfaces/SOURCES.md) · [贴图生成脚本](art/generate_b1_surfaces.py) · [Nunito 字体许可](Game/Assets/RollAndStain/UI/Fonts/Nunito-OFL.txt)

## 题目要求

使用 OpenGL 或 Unity3D，结合建模工具，实现一个完整的游戏或动画。两种开发方式均需包含：

- 摄像机。
- 添加基本对象，例如线、立方体或贝塞尔曲线。
- 平移、旋转和缩放变换。
- 基础 Phong 光照。
- Phong 和 Gouraud 着色模式。
- 纹理映射和阴影。
- 模型导入与网格查看。

若使用 Unity3D，必须自行实现 Phong 光照和阴影；项目中有一两个光源和阴影由小组自行实现即可，无需所有对象都自行实现。题目对可使用的库不作限制，包括物理引擎库和动画库。

## 展示与提交

- 制作 PPT，介绍完成的基础功能和额外功能；现场演示程序，并回答老师和助教的问题。
- 提交包包含 `code/`（相关代码）、`release/`（可执行程序）、`README.md`（项目与实现简述）和 `demo/`（演示视频与结果图片）。提交前清理编译中间文件和无关文件。
- 题目文档注明截止时间为 **12 月 17 日 24:00**，未注明年份，请以课程最新通知为准。

题目来源：课程资料 `FinalProject.pdf`。
