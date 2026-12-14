# 课程要求逐项技术对照

本文件严格对照课程题目要求，逐项说明 **Roll & Stain** 的实现位置、核心算法、数学原理与可展示证据。

> **Unity3D 小组特别要求（必须自行实现）**：
> 1. **Simple lighting (Phong)**
> 2. **Shadow**
>
> 本项目已在所有关卡、标题场景与 Rendering Lab 中**彻底禁用 Unity 默认平行光与 URP 原生阴影**（见 [LabCampaignBuilder.Room.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Room.cs#L140-L143) 与 [RenderingLabBuilder.cs](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs#L47)）：
> - `RenderSettings.sun = null`、`RenderSettings.skybox = null`
> - `camera.GetUniversalAdditionalCameraData().renderShadows = false`
> - 场景中所有 `Light` 组件在构建期均执行 `bulb.enabled = false`（只将其 Transform、颜色、强度、射程、张角作为参数读取，不让 URP 管线渲染它们）
> - 所有光照（Lambert 漫反射 + 反射向量高光）、着色模式切换（Phong/Gouraud）及阴影图渲染/采样（RFloat 线性深度图 + 斜率偏移 + 3×3 PCF）**100% 由自写 C# + HLSL 完成**。

---

## 一览表：课程 8 项核心要求映射

| 课程要求 | 核心实现文件 | 演示入口 / 直观现象 |
| :--- | :--- | :--- |
| 1. Camera | [QuarterCamera.cs](../Game/Assets/RollAndStain/Runtime/QuarterCamera.cs), [LabWalls.cs](../Game/Assets/RollAndStain/Runtime/LabWalls.cs), [RenderingLab.cs](../Game/Assets/RollAndStain/Runtime/RenderingLab.cs) | 关卡内 Q/E 旋转 90°、速度前瞻与开场/过门运镜；Rendering Lab 拖曳环绕与滚轮缩放 |
| 2. Adding basic object | [SoftPlayroomArt.cs](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs), [RenderingLabBuilder.cs](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs), [LabCampaignBuilder.cs](../Game/Assets/RollAndStain/Editor/LabCampaignBuilder.cs) | 程序化生成的 UV 球、圆角倒角立方体、拼齿墙板、箭头、圆环、灯罩与线框拓扑网格 |
| 3. Transformation (T/R/S) | [ShapeMotor.cs](../Game/Assets/RollAndStain/Runtime/ShapeMotor.cs), [JellyVisuals.cs](../Game/Assets/RollAndStain/Runtime/JellyVisuals.cs), [LabExitDoor.cs](../Game/Assets/RollAndStain/Runtime/LabExitDoor.cs), [CourseShadowMap.cs](../Game/Assets/RollAndStain/Runtime/CourseShadowMap.cs) | 立方体枢轴翻滚、球体滚动、守恒体积挤压拉伸、卷帘局部抬升、光源空间矩阵变换 |
| 4. Simple lighting (Phong) ★ | [RollAndStainPhong.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPhong.hlsl), [RollAndStainPlayroomLighting.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPlayroomLighting.hlsl), [PlayroomLighting.cs](../Game/Assets/RollAndStain/Runtime/PlayroomLighting.cs) | 全部关卡与 Rendering Lab 的主光/补光/空间网格壁灯逐像素反射高光 |
| 5. Shading mode (Phong / Gouraud) | [Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader), [Playroom Phong.shader](../Game/Assets/RollAndStain/Art/Shaders/Playroom%20Phong.shader), [Slime Gel.shader](../Game/Assets/RollAndStain/Art/Shaders/Slime%20Gel.shader) | Rendering Lab 的 **Phong / Gouraud** 按钮；关卡内按 `Esc` 切换 **PHONG / GOURAUD SHADING** |
| 6. Texture mapping | [generate_b1_surfaces.py](../art/generate_b1_surfaces.py), [Playroom Phong.shader](../Game/Assets/RollAndStain/Art/Shaders/Playroom%20Phong.shader), [Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader) | 平铺 EVA 泡棉/地垫三件套贴图（反照率+法线+AO/光滑度）、起点涂鸦图集、UV checker 棋盘格 |
| 7. Shadow ★ | [CourseShadowMap.cs](../Game/Assets/RollAndStain/Runtime/CourseShadowMap.cs), [PlayroomLighting.cs](../Game/Assets/RollAndStain/Runtime/PlayroomLighting.cs), [CourseLighting.cs](../Game/Assets/RollAndStain/Runtime/CourseLighting.cs), [RollAndStainPhong.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPhong.hlsl) | 关卡 2048 静态阴影图 + 1024 跟随动态阴影图；Rendering Lab 旋转光源方向观察实时阴影 |
| 8. Model import & Mesh viewing | [RollAndStainLabKit.blend](../art/RollAndStainLabKit.blend), PlatformTrestle.fbx, [RenderingLabBuilder.cs](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs), [RenderingLab.cs](../Game/Assets/RollAndStain/Runtime/RenderingLab.cs) | Rendering Lab 选择 **Trestle** 查看 Blender 导出的 FBX 模型、顶点数/三角面数及 **Triangle mesh** 线框 |

---

## 1. Camera（摄像机）

项目中有两套面向不同交互目的的摄像机系统：

### 1.1 关卡四向跟随摄像机（`QuarterCamera` + `LabWalls`）
代码位于 [QuarterCamera.cs](../Game/Assets/RollAndStain/Runtime/QuarterCamera.cs)：
- **四向离散轨道旋转**：维护 `Heading`（0/1/2/3 对应 0°/90°/180°/270°），按 `Q / E` 调用 `Turn(steps)`，通过 `Mathf.DeltaAngle` 取最短旋转弧度并在 `turnDuration = 0.34s` 内用 `Mathf.SmoothStep` 平滑插值 `yaw`。`ControlRotation` 同步给 `ShapeMotor` 用来重映射玩家移动输入。
- **速度前瞻与动态视场角**：在 `LateUpdate()` 中将水平速度前瞻 `Vector3.ClampMagnitude(lead * 0.12f, 1.45f)` 叠加到目标点，使用 `Vector3.SmoothDamp` 平滑阻尼追踪（滞后时间 `0.13s`，着地静止时归零微抖）；FOV 随速度在 `fieldOfView` 到 `fieldOfView + 5°` 之间指数平滑过渡。
- **三段运镜状态**：
  1. **开场构图（`FrameStartWall`）**：偏转 `-36°`、压低视角并按屏幕纵横比 `Mathf.Clamp(1.65f / lens.aspect, 1f, 1.4f)` 自动调节退距，使起跑平台与左侧教学涂鸦墙同时入画；玩家首次移动/跳跃/变形/转向立即调用 `LeaveStartWall()` 平滑切回跟随视角。
  2. **终点演出（`BeginExitFrame` / `FrameExit`）**：角色触发终点时平滑飞向门前斜上方机位，注视卷帘门升起与角色滚入门内。
  3. **墙体防穿插与遮挡剔除**：
     - `ClearWall()`（[QuarterCamera.cs](../Game/Assets/RollAndStain/Runtime/QuarterCamera.cs#L143-L173)）针对第一关的 `Training bay wall` 按墙体局部法线计算平滑推离权重（仅在墙体有效高度与长度范围内生效，越过边界平滑衰减）。
     - [LabWalls.cs](../Game/Assets/RollAndStain/Runtime/LabWalls.cs) 对房间四面外墙与天花板用点乘 `Vector3.Dot(cameraPosition - wall.position, wall.forward) > cutawayMargin` 判断镜头是否退到墙外，并对第 3 关 `Switchback divider` 做射线遮挡检测，自动隐藏挡住视野的墙板（同时保留碰撞体）。

### 1.2 Rendering Lab 轨道观察摄像机（`RenderingLab`）
代码位于 [RenderingLab.cs](../Game/Assets/RollAndStain/Runtime/RenderingLab.cs#L158-L205)：
- **指针拖动环绕**：监听 UI Toolkit 的 `PointerDownEvent` / `PointerMoveEvent` / `PointerUpEvent`，用 `CapturePointer` 锁定拖拽，更新 `yaw` 与俯仰角 `pitch`（限制在 `13°..68°` 防止穿地或万向锁）。
- **指数滚轮缩放**：`distance = Mathf.Clamp(distance * Mathf.Exp(evt.delta.y * .025f), 5.8f, 13f)`，保证不同距离下缩放手感线性均匀。
- **非对称视锥体偏移**：左侧控制面板占据了一定屏幕宽度，因此 `FrameView()` 不偏转相机朝向，而是直接修改相机投影矩阵的水平偏移分量 `projection.m02`，将模型视觉中心向右推到空旷区域中央，避免透视畸变。

---

## 2. Adding basic object（基本几何对象生成）

除直接使用 `GameObject.CreatePrimitive(PrimitiveType.Cube)`（`LabCampaignBuilder.Block()`）搭建碰撞壳外，编辑器脚本在代码中直接构造了多类基础网格与曲面几何：

| 几何体 | 生成方法与位置 | 构造原理 |
| :--- | :--- | :--- |
| **UV 球体** | [RenderingLabBuilder.Sphere()](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs#L158-L187) | 按 `10` 纬环 × `18` 经片采样球面参数方程，手动生成顶点、解析法线与极点收口三角面（故意保留低面数以突出 Gouraud 逐顶点失真） |
| **倒角圆角长方体** | [SoftPlayroomArt.Box()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L204-L212) | 先采样四角圆弧轮廓 `RoundedRectangle`，再沿 Z 轴通过 `Extrude()` 挤出 4 段圆角倒角环与凸多边形端盖 |
| **拼插齿墙板** | [SoftPlayroomArt.Interlock()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L230-L275) | 按边位掩码生成梯形拼齿轮廓，沿外法线统一内缩留出拼缝，用二次贝塞尔近似 `RoundCorners` 圆化锐角后，用 **耳切法（Ear-clipping）** `Triangulate()` 三角化凹多边形端盖 |
| **圆边隔墙包边** | [SoftPlayroomArt.DividerRim()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L277-L321) | 沿圆角矩形跑道扫掠半圆形截面，生成环形管道几何体 |
| **箭头与圆环** | [SoftPlayroomArt.Arrow()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L344-L381) / `Ring()` | 箭头为 7 点多边形圆角化后挤出；检查点圆环为 96 段圆周内外双圈三角带 |
| **椭圆灯罩与穹顶** | [SoftPlayroomArt.LampHousing()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L389-L432) / `Dome()` | 基于参数曲线 `LampOutline(angle)` 分别挤出底座与经纬网格穹顶 |
| **线框拓扑网格** | [RenderingLabBuilder.TriangleMesh()](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs#L189-L226) | 将任意网格的每个三角形拆分为 3 个独立顶点，分别写入重心坐标 `(1,0,0), (0,1,0), (0,0,1)` 到 `UV2` |
| **动态凝胶等值面** | [GelSurface.cs](../Game/Assets/RollAndStain/Runtime/GelSurface.cs) | 运行时每帧用 **Surface Nets** 算法从 3D 密度场实时提取等值面三角形网格 |

---

## 3. Transformation（平移、旋转、缩放与矩阵变换）

项目中同时用到了 Unity 层级变换与底层矩阵运算：

1. **平移（Translate）**
   - 立方体倒角抬升与挤出：`ShapeMotor.DriveCube()`（[ShapeMotor.cs](../Game/Assets/RollAndStain/Runtime/ShapeMotor.cs#L409-L419)）随翻滚角 $\theta$ 计算质心抬高 $\text{lift} = (0.5 - r)(\sin\theta + \cos\theta - 1)$，并在贴墙时沿墙法线做视觉压缩内缩 `inset`。
   - 卷帘门局部空间升降：`LabExitDoor.SetOpenAmount()`（[LabExitDoor.cs](../Game/Assets/RollAndStain/Runtime/LabExitDoor.cs#L33-L37)）通过 `shutter.parent.InverseTransformVector(transform.up * liftHeight)` 将门框世界向上方向转换到门板父节点局部坐标进行平移。
   - Rendering Lab 模型对齐：`RenderingLabBuilder.FitModel()`（[RenderingLabBuilder.cs](../Game/Assets/RollAndStain/Editor/RenderingLabBuilder.cs#L129-L138)）计算所有子网格包围盒后将底面中心平移至展台原点。

2. **旋转（Rotation）**
   - 立方体步进翻滚：`ShapeMotor.DriveCube()` 根据输入与平面法线叉乘出旋转轴 `Vector3.Cross(Vector3.up, flipDirection)`，由位移反解翻滚角 $\theta = \arcsin((2d - 1)/\sqrt{2}) + \pi/4$，再通过四元数 `Quaternion.AngleAxis(...) * cubeRest` 驱动姿态；支持半途反向回滚与跨墙角贴合。
   - 球体滚动与空中前空翻：`ShapeMotor.RollSphere()` 按表面投影位移增量 `alongSurface.magnitude / Radius * Mathf.Rad2Deg` 绕 `Cross(normal, alongSurface)` 在世界空间旋转球体；`JellyVisuals` 在二段跳时在 `0.27s` 内用三次平滑多项式 `360 * t^2 * (3 - 2t)` 绕水平侧轴旋转 `airSpin` 一周。

3. **缩放（Scaling）**
   - 体积守恒弹性形变：`JellyVisuals.LateUpdate()`（[JellyVisuals.cs](../Game/Assets/RollAndStain/Runtime/JellyVisuals.cs#L85-L92)）用二阶阻尼弹簧更新 `stretch`，令垂直缩放 $h = 1 + s$、水平缩放 $w = 1/\sqrt{h}$ 保持近似体积守恒，并叠加撞墙挤压分量 `WallSqueeze`。
   - 父子非均匀缩放抵消：`SoftPlayroomArt.Units()`（[SoftPlayroomArt.cs](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L186-L193)）针对被 `localScale` 拉伸的碰撞盒，创建子挂载点设置倒数缩放 `(1/x, 1/y, 1/z)`，确保外观圆角与拼齿不受父节点缩放畸变。
   - 外部模型归一化缩放：`FitModel()` 按 `Mathf.Min(3.15f / max(size.x, size.z), 2.6f / size.y)` 统一缩放导入的 `PlatformTrestle.fbx`。

4. **显式变换矩阵（Matrix）**
   - 光源空间 View & Projection 矩阵：`CourseShadowMap.Frame()`（[CourseShadowMap.cs](../Game/Assets/RollAndStain/Runtime/CourseShadowMap.cs#L45-L56)）手动构造右手观察矩阵 `Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.TRS(origin, rotation, Vector3.one).inverse` 与正交投影矩阵 `Matrix4x4.Ortho(...)`，再经 `GL.GetGPUProjectionMatrix(projection, true)` 转为平台一致的 `_LightClipFromWorld`。
   - `GelMelt` 坐标空间变换：`JellyVisuals.Melt()`（[JellyVisuals.cs](../Game/Assets/RollAndStain/Runtime/JellyVisuals.cs#L110-L119)）构造 `toLocal = melting.transform.worldToLocalMatrix * Matrix4x4.Translate(origin + slide)`，将世界地面坐标系下生成的凝胶网格实时变换回受先前翻滚旋转影响的角色子节点局部空间。

---

## 4. Simple lighting (Phong) ★（Unity3D 必自实现项）

### 4.1 公共 Phong 公式（`RollAndStainPhong.hlsl`）
代码位于 [RollAndStainPhong.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPhong.hlsl#L4-L9)：

```hlsl
float2 RollAndStainPhong(float3 normal, float3 view, float3 toLight, float exponent)
{
    float diffuse = saturate(dot(normal, toLight));
    float specular = pow(saturate(dot(reflect(-toLight, normal), view)), exponent);
    return float2(diffuse, diffuse > 0.0 ? specular : 0.0);
}
```

严格采用经典 **Phong 反射模型**（而非 Blinn-Phong 半程向量）：
$$I_{\text{diff}} = \max(0, \mathbf{N}\cdot\mathbf{L}), \qquad I_{\text{spec}} = \begin{cases} (\max(0, \mathbf{R}\cdot\mathbf{V}))^{s}, & I_{\text{diff}} > 0 \\ 0, & I_{\text{diff}} \le 0 \end{cases}$$
其中反射向量 $\mathbf{R} = \operatorname{reflect}(-\mathbf{L}, \mathbf{N}) = 2(\mathbf{N}\cdot\mathbf{L})\mathbf{N} - \mathbf{L}$，且当面背向光源（$I_{\text{diff}} = 0$）时强制裁掉高光，避免背面出现伪高光漏光。

### 4.2 关卡多光源系统（`PlayroomLighting` + `RollAndStainPlayroomLighting.hlsl`）
由于一个关卡有数十盏壁灯（聚光灯 + 点光源），若每像素遍历所有光源开销过高，[PlayroomLighting.cs](../Game/Assets/RollAndStain/Runtime/PlayroomLighting.cs#L67-L113) 实现了自建的 **Z 轴分桶光源表**：
1. 固定两盏全局方向光：主顶灯 `_PlayroomKey`（暖白 `(0.89, 0.81, 0.70)`，朝向 `Euler(66, -33, 0)`）与补光 `_PlayroomFill`（冷紫 `(0.21, 0.19, 0.27)`，朝向 `Euler(40, 152, 0)`）。
2. 将房间沿 Z 轴按每 `6 m`（`LightCellSize = 6f`）划分为若干网格桶，每个局部壁灯（此时原生 `Light.enabled = false`）的参数（位置、平方射程倒数、线性光强、圆锥衰减系数、朝向）及每个 Z 桶内相交光源的索引列表，打包写入一张 `RGBAFloat` 浮点纹理 `_PlayroomLightTable`。
3. 片元着色器调用 [PlayroomLamps()](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPlayroomLighting.hlsl#L43-L77)，按 `position.z` 直接查表 `LOAD_TEXTURE2D` 只循环当前桶内有效壁灯，完成平滑距离衰减 `(1 - (d/R)^2)^2 / max(d^2, 0.16)`、聚光灯圆锥衰减与 Phong 漫反射/高光累加。

### 4.3 Rendering Lab 单光源系统（`CourseLighting` + `Course Surface.shader`）
[CourseLighting.cs](../Game/Assets/RollAndStain/Runtime/CourseLighting.cs) 根据滑条角度 `azimuth`（俯角固定 `48°`）向 `MaterialPropertyBlock` 注入 `_ToLight`、`LightOrigin` 等参数，由 [Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader#L73-L118) 直接调用 `RollAndStainPhong` 计算环境光 + 漫反射 + 高光。

---

## 5. Shading mode（Phong vs Gouraud 着色模式）

项目在 **Rendering Lab** 和 **正式关卡暂停菜单** 两处均提供了实时切换：

| 着色模式 | 计算位置 | 效果差异与实现细节 |
| :--- | :--- | :--- |
| **Phong（逐像素）** | Fragment Shader | 对顶点法线（及切线空间法线贴图）插值并归一化后，在每像素处调用 `RollAndStainPhong` 计算漫反射与高光，高光圆润清晰 |
| **Gouraud（逐顶点）** | Vertex Shader | 在顶点阶段调用 `PlayroomDirectional` / `PhongTerms` 计算光照并存入 `TEXCOORD` 插值器，片元阶段直接读取插值结果，在低面数网格（如 10×18 的 UV 球）上能清晰看到三角面插值菱形与高光失真 |

### 工程细节说明（答辩可主动说明的设计取舍）
1. **Rendering Lab（`_Gouraud`）**：[Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader#L96-L117) 对选中的展示模型切换 `_Gouraud`（展台始终逐像素以保持阴影与桌面基准稳定）；切换到 Gouraud 时 `light.x` 与 `light.y` 均由顶点输出并线性插值，再与片元纹理反照率和阴影可见度相乘。
2. **正式关卡（`_PlayroomGouraud`）**：按 `Esc` 打开暂停菜单点击 **PHONG SHADING / GOURAUD SHADING**，调用 `PlayroomLighting.SetGouraud()` 切换场景（[Playroom Phong.shader](../Game/Assets/RollAndStain/Art/Shaders/Playroom%20Phong.shader#L102-L123)）与凝胶角色（[Slime Gel.shader](../Game/Assets/RollAndStain/Art/Shaders/Slime%20Gel.shader#L73-L101)）的主光和补光计算位置；局部壁灯在两种模式下都保持逐像素采样，避免在宽大低模墙面上拉出不自然的条带（见源码注释 `RollAndStainPlayroomLighting.hlsl:41`）。

---

## 6. Texture mapping（纹理映射）

1. **程序化可平铺 PBR 三件套贴图**
   - [generate_b1_surfaces.py](../art/generate_b1_surfaces.py) 使用 FFT 频域噪声与周期性 Worley 细胞格，确定性生成两套 1024×1024 无缝平铺贴图（EVA 泡棉 `foam_*` 对应 0.8m 平铺尺度；服务地垫 `floor_*` 对应 4.0m 尺度）：
     - `*_base.png`：sRGB 中性灰白反照率，在 Unity 材质中通过 `_BaseColor` 统一着色；
     - `*_normal.png`：基于高度场中心差分计算的切线空间法线（OpenGL Y+），在 `Playroom Phong.shader` 中通过 `UnpackNormalScale` 结合顶点切线空间转换到世界法线；
     - `*_surface.png`：通道打包贴图，G 通道存孔隙微遮蔽（AO）、A 通道存光滑度（`1 - roughness`）。
2. **局部投影与防串色图集映射（起点教学墙涂鸦）**
   - 4 关起点墙共用一张 1774×887 透明图集 [Route doodles.png](../Game/Assets/RollAndStain/Art/Soft%20Playroom/Route%20doodles.png)。
   - [SoftPlayroomArt.PaintedPanel()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L124-L150) 关闭图集 Mipmap，以像素坐标向 Shader 传入 `_WallArt_ST`（含 `-size.x / width` 水平翻转以匹配面朝 `+Z` 的墙板坐标系）和像素中心安全边界 `_WallArtRect`。
   - [Playroom Phong.shader](../Game/Assets/RollAndStain/Art/Shaders/Playroom%20Phong.shader#L99-L140) 在顶点阶段将物体局部坐标 `input.positionOS.xy` 投影为涂鸦 UV（仅对 `normalOS.z > 0` 的正面生效），并在片元阶段 `clamp(input.print.xy, _WallArtRect.xy, _WallArtRect.zw)` 彻底防止相邻象限图案渗色。
3. **程序化纹理、条纹贴图与立方体贴图**
   - `BallStripe.png`（球体纹理滚动参照）、程序化柔和环境反射立方体贴图 `Playroom softbox.asset`（[SoftPlayroomArt.StudioReflection()](../Game/Assets/RollAndStain/Editor/SoftPlayroomArt.cs#L662-L699)）、以及 Rendering Lab 中的程序化棋盘格 **UV checker**（[Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader#L105-L110) 直接按 `floor(input.uv * 10.0)` 着色，清晰展示不同模型的 UV 展开密度与接缝）。

---

## 7. Shadow ★（Unity3D 必自实现项）

项目完整自实现了两阶段 **线性深度阴影贴图（Shadow Mapping + 3×3 PCF）**，流程图如下：

```mermaid
flowchart LR
    A["CPU: CourseShadowMap.Frame()<br/>计算光源 View 与正交 Projection 矩阵"] --> B["CommandBuffer 绑定 RFloat RenderTexture<br/>清除深度/颜色为 1.0 (white)"]
    B --> C["Pass: CourseDepth (Cull Off, ColorMask R)<br/>输出线性深度 dot(origin - posWS, toLight) / range"]
    C --> D["着色器: RollAndStainDepthPCF()<br/>投影到 clip.xy -> UV (处理 UNITY_UV_STARTS_AT_TOP)"]
    D --> E["计算法线斜率自适应偏移<br/>lerp(nearBias, slopeBias, 1 - saturate(N·L))"]
    E --> F["3×3 邻域 PCF 采样过滤 (步长 1.4 texel)<br/>输出软化阴影可见度 [0, 1]"]
```

### 关键实现要点
1. **高精度线性深度存储**（[CourseShadowMap.cs](../Game/Assets/RollAndStain/Runtime/CourseShadowMap.cs#L19-L30)）：优先选用 `RenderTextureFormat.RFloat`（不可用时回退 `ARGBHalf`），点采样 + Clamp 寻址。深度 Pass 在 [Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader#L130-L163)（`LightMode = "RollAndStainCourseDepth"`）输出 `saturate(dot(_LightOrigin - positionWS, _ToLight) * _InverseLightRange)`。
2. **斜率偏移 + 3×3 PCF 抗锯齿**（[RollAndStainPhong.hlsl](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPhong.hlsl#L11-L37)）：
   - 对平台差异处理 `#if UNITY_UV_STARTS_AT_TOP uv.y = 1.0 - uv.y; #endif`；
   - 根据法线与光源夹角动态插值深度偏移 `lerp(nearBias, slopeBias, 1.0 - saturate(dot(normal, toLight)))`，消除斜面上常见的 Shadow Acne（阴影粉刺）同时避免 Peter-Panning（阴影脱离）；
   - 在 `uv` 周围按 `1.4 * texelSize` 步长做 3×3 邻域比较求平均可见度。
3. **关卡双阴影图分层加速与防丢失机制**（[PlayroomLighting.cs](../Game/Assets/RollAndStain/Runtime/PlayroomLighting.cs#L121-L144)）：
   - **静态阴影图 `_PlayroomRoomDepth`（2048×2048）**：覆盖整个房间边界，仅在首帧或检测到 `!roomMap.Texture.IsCreated()`（如窗口/分辨率重建）时烘焙一次；且**不启用 `onlyVisible`**，确保即便第 3 关 `LabWalls` 暂时隐藏了中央隔墙渲染器，其阴影仍完整保留在静态阴影图中。
   - **动态阴影图 `_PlayroomMovingDepth`（1024×1024）**：每帧围绕角色下方 `21×17×24 m` 包围盒紧密重建，仅绘制角色本体（含溶解态的 Surface Nets 实时网格）和终点升降卷帘门，极大提高阴影有效像素密度。
   - 最终阴影可见度在 [PlayroomVisibility()](../Game/Assets/RollAndStain/Art/Shaders/RollAndStainPlayroomLighting.hlsl#L18-L33) 取 `min(room, actors)`，并映射到 `[0.20, 1.0]`，使阴影区保持通透的冷紫环境感。
4. **Rendering Lab 交互控制**：[CourseLighting.cs](../Game/Assets/RollAndStain/Runtime/CourseLighting.cs) 维护 1024×1024 深度图，拖动 **Light direction** 滑条或切换 **Shadows** 开关时实时重绘深度图并更新。

---

## 8. Model import & Mesh viewing（模型导入与网格查看）

1. **Blender 建模与 FBX 导入**
   - 在 Blender 中创建的可编辑资产位于 [RollAndStainLabKit.blend](../art/RollAndStainLabKit.blend)，导出后的模型 [PlatformTrestle.fbx](../Game/Assets/RollAndStain/Art/Rendering%20Lab/PlatformTrestle.fbx) 导入 Unity 工程并由 `RenderingLabBuilder.Rebuild()` 实例化与自动缩放对齐。
2. **网格统计与无锯齿线框查看**
   - 选择 **Sphere / Cube / Trestle** 后，[RenderingLab.SelectSpecimen()](../Game/Assets/RollAndStain/Runtime/RenderingLab.cs#L111-L134) 遍历各子 `MeshFilter`，读取原始未拆分的 `part.surface` 计算并显示精确的总顶点数与总三角形面数（如 `10×18` UV 球、倒角立方体、导入的支架模型）。
   - 勾选 **Triangle mesh** 后，`SetDisplay()` 将 `MeshFilter.sharedMesh` 切换为构建期生成的拓扑网格 `part.wire`（含重心坐标 `UV2`），并开启着色器 `_Wireframe` 开关；[Course Surface.shader](../Game/Assets/RollAndStain/Art/Shaders/Course%20Surface.shader#L119-L124) 使用屏幕空间偏导数 `fwidth(input.barycentric) * 1.45` + `smoothstep` 绘制宽度恒定、抗锯齿的深紫色三角网格边，同时保留当前 Phong/Gouraud 光照、阴影与 UV 棋盘格效果。
