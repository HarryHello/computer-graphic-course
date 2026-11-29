#import "../../Report-Templates/templates/report.typ": *
#import "../../Report-Templates/info.typ": info

#let reportInfo = (
  title: "Ray Tracing",
  subtitle: "计算机图形学实验 3",
  time: "2026 年 11 月",
  banner: "../../Report-Templates/images/sysu.png",
)
#show: report.with(..reportInfo, ..info)
#show heading: it => block(sticky: true, it)
#show raw: set text(font: ("Menlo", "DejaVu Sans Mono", "Courier New"))
#let results = json("results.json")
#let bench = results.benchmark_summary
#let number(x) = str(calc.round(x, digits: 3))
#let pair(a, b, ca, cb) = grid(
  columns: (1fr, 1fr), gutter: 10pt,
  image("images/" + a + ".png", width: 100%),
  image("images/" + b + ".png", width: 100%),
  align(center, ca), align(center, cb),
)

= 开发环境与流程

本实验在搭载 Apple Silicon 的 Mac 上完成，使用 Apple Clang 21 编译 C++17 代码，并用 CMake 管理构建。窗口与事件循环沿用课程提供的 SDL2 框架，向量运算直接使用框架自带的 `vec3`，纹理读入和 PNG 导出则调用仓库已有的 `stb_image` 与 `stb_image_write`。

摄像机向像素内的随机采样点发射射线。命中物体时，渲染器累加材质的自发光，并按材质采样散射方向，用衰减系数为后续路径的贡献加权。射线未命中物体时，累加天空或背景的贡献。每个像素的线性颜色样本取平均后，再做平方根 Gamma 校正。工作线程逐行计算并发布完整行，SDL 主线程加锁读取共享画布后刷新显示。

= 基础任务

== 射线、摄像机与天空背景

每条射线由起点 $o$、方向 $d$ 以及快门采样时刻组成，参数 $t$ 对应的空间位置为 $p(t) = o + t d$。摄像机根据自身位置、观察目标点和上方向构建正交基，用于生成穿过像素平面的射线。当射线没有击中任何物体时，按单位方向向量的竖直分量在白色和蓝色之间做线性插值，得到渐变的天空背景。

== 球体、法线与抗锯齿

将射线方程代入球面方程，取有效区间内最小的实根。交点记录保存朝向入射侧的法线、正反面标记、纹理坐标（UV）和材质。法线着色将法线分量映射到 $[0, 1]$ 作为 RGB 颜色。对像素内的随机样本求平均可以减轻轮廓锯齿。

#figure(pair("sky", "sphere", [天空背景], [球体和地面]), caption: [天空渐变与法线着色。])

#pagebreak()
== 漫反射、金属与电介质

漫反射材质把表面法线与随机采样的单位向量相加，得到近似余弦分布的散射方向（若两者相加接近零向量，则直接沿法线方向散射）。金属材质在理想镜面反射方向上叠加受粗糙度控制的随机扰动。电介质（玻璃）则根据光线是从外部射入还是从内部射出，确定两侧折射率之比：先判断是否满足全反射条件，不满足时用 Snell 定律计算折射方向，并结合 Schlick 近似按概率随机决定反射或折射。左侧的空心玻璃球通过两层同心球面来模拟内外两层空气与玻璃的界面。

#figure(image("images/materials.png", width: 72%), caption: [玻璃、漫反射和金属。640 × 360，每像素 256 个样本。])

== 可调整摄像机与聚焦模糊

薄透镜模型将像素采样点映射到焦平面，再从光圈圆盘内随机选取射线起点。光圈直径为 0 时，所有射线均从摄像机中心出发，模型退化为针孔摄像机。两图只改变光圈直径。右图的蓝色球仍较清晰，离焦的地面边缘和反射细节更模糊。

#figure(pair("pinhole", "defocus", [光圈直径 0], [光圈直径 0.4]), caption: [景深对比。每像素 256 个样本。])

#pagebreak()
== 第一册最终场景

参照第一册第 13 章，场景由棋盘纹理地面、随机撒布的小球和三个主体球组成，顶层一共 486 个物体。小球的布局种子固定为 2026，涵盖漫反射、金属和玻璃三种材质。摄像机放在 $(13, 2, 3)$，朝向原点，垂直视场角 20°，焦平面距离 10，光圈直径 0.1。

#figure(image("images/random.png", width: 100%), caption: [800 × 450，每像素 256 个样本，最大路径深度 40。])

渲染时将求交参数的下界设为 0.001，以减少散射射线与出发表面的自相交。

#pagebreak()
== BVH 构建与计时对比

BVH 为每个物体维护轴对齐包围盒（AABB），其中运动球的包围盒由它在起止两个时刻的包围盒合并得到。建树时沿着当前节点包围盒的最长轴，按各物体包围盒中心坐标的中位数切分，再递归构建左右子树。遍历时先检测节点包围盒；若第一棵子树已经命中，就把命中处的参数 $t$ 作为第二棵子树的搜索上界，提前剪枝。

实现中还处理了两个边界情况：当射线在某一轴上的方向分量接近零时，直接判断起点是否落在该轴的包围区间内，避免除零；对于平面矩形，给它的包围盒略微增加厚度，避免零厚度包围盒漏检。另外，每个叶节点只存放一个物体，以免后续在同一叶节点里对参与介质重复采样。

计时对比使用同一套含 486 个物体的随机场景，分辨率 320 × 180，每像素 16 个样本，最大路径深度 40，8 线程，路径采样种子 2026。共跑三轮，每轮分别测试开启和关闭 BVH，并交替两者的运行顺序。计时范围从启动工作线程前到所有线程结束为止（包含路径积分和 Gamma 校正）；场景与 BVH 构建单独统计，PNG 编码写入在计时结束后执行。

#table(
  columns: (auto, 1fr, 1fr),
  align: (left, right, right), inset: 8pt,
  [*轮次*], [*BVH 渲染时间（s）*], [*逐物体求交渲染时间（s）*],
  ..range(1, 4).map(n => {
    let fast = results.benchmark.filter(r => r.repetition == n and r.bvh).first()
    let slow = results.benchmark.filter(r => r.repetition == n and not r.bvh).first()
    (str(n), number(fast.render_s), number(slow.render_s))
  }).flatten(),
  [中位数], number(bench.median_bvh_s), number(bench.median_list_s),
)

按两组渲染时间的中位数计算，BVH 在该场景和配置下的加速比为 *#number(bench.median_list_s / bench.median_bvh_s) 倍*。六次渲染所得 PNG 文件的 SHA-256 校验值一致。

在含运动球和经过旋转、平移的盒子的场景中，另对 12,000 条射线比较两种求交方式。命中状态及正反面标记一致，求交参数 $t$ 之差的绝对值和法线向量之差的模均小于 $10^(-9)$。

== 理解与收获

沿用课程框架实现路径追踪时，我把求交与材质散射分开，再在同一个迭代循环中累积反射、折射与间接光照。景深由摄像机的光圈采样产生。BVH 减少几何求交的开销，增加采样数则降低蒙特卡洛估计的方差。

本实现按材质的散射分布采样方向，路径命中发光体时才累加该光源的贡献。Cornell Box 使用每像素 2048 个样本后，暗部仍有可见噪声。后续可用相同场景和采样预算，比较引入显式光源采样（NEE）和多重重要性采样（MIS）后的收敛表现。

#pagebreak()
= 提升任务

== 运动模糊

摄像机在快门区间内均匀采样时刻，运动球的球心随时间线性插值，散射射线继承同一时刻。两图使用同一场景、机位和采样种子。左图固定在快门开启时刻，右图在 $[0, 1]$ 内采样，部分小球的轮廓沿运动方向拉长。

#figure(pair("motion-still", "motion", [快门时刻固定为 0], [快门区间为 0 至 1]), caption: [运动模糊对比。每像素 128 个样本。])

== 实体纹理、Perlin 噪声与图像纹理

三维棋盘纹理按交点位置切换颜色。Perlin 噪声使用梯度向量、置换表和 Hermite 平滑插值。七层噪声加权叠加后形成湍流，用于扰动正弦波的相位，生成大理石条纹。图像纹理用球面的经纬角计算 UV 坐标，再从 RGB 图像中取色。

#figure(
  grid(columns: (1fr, 1fr, 1fr), gutter: 8pt,
    image("images/textures.png"), image("images/noise.png"), image("images/image.png"),
    align(center, [三维棋盘]), align(center, [Perlin 大理石]), align(center, [图像 UV 映射])),
  caption: [三种纹理的渲染结果。每像素 128 个样本。],
)

图像纹理场景和综合场景都读取自制测试图 `assets/uv-map.ppm`。蓝、橙色块和格线用于检查 UV 方向与接缝。测试图替代教程的地球贴图，并随源码打包。

== 矩形、光源与实例变换

场景中的矩形由一个角点和两条正交边向量定义。求得射线与平面的交点后，检查面内坐标是否落在 $[0, 1]^2$ 内。盒子由六个矩形组成。旋转、平移后的实例在局部坐标系中求交，再将交点和法线变换回世界坐标系。

#pagebreak()
#figure(
  grid(columns: (1fr, 1fr), gutter: 12pt,
    image("images/light.png", width: 100%), image("images/cornell.png", width: 100%),
    align(center, [发光球与矩形]), align(center, [Cornell Box 与变换实例])),
  caption: [左图每像素 1024 个样本，右图每像素 2048 个样本。],
)

左图由发光球和矩形照亮地面与物体。右图的顶部面积光源照亮 Cornell Box 内的两个白色盒子。红墙和绿墙反射的光让盒子侧面带上相应色调，这就是颜色渗染（color bleeding）。

== 参与介质

将射线在介质内的有效参数区间长度乘以方向向量的模，得到穿行距离。若指数分布抽得的自由程短于该距离，就生成散射点，并按各向同性分布采样新方向。图中的两团烟雾密度均为 0.01，边界是经过旋转和平移的盒子。

#figure(image("images/smoke.png", width: 52%), caption: [Cornell Box 中的黑、白烟雾。480 × 480，每像素 1024 个样本。])

对沿直径穿过密度为 0.5 的单位球的射线抽样 20,000 次。散射比例与理论概率 $1 - exp(-1)$ 相差小于 0.015，所有采得的散射点均位于球内。

#pagebreak()
== 第二册综合场景

综合场景包含 400 个高度随机的地面盒子、矩形光源、运动球、玻璃球、粗糙金属球、球形边界内的彩色介质、全局稀薄介质、两个纹理球和由 1,000 个白球组成的球簇。地面和球簇各有内部 BVH。球簇经过旋转和平移后，与其余物体一起纳入顶层 BVH。

#figure(image("images/final.png", width: 70%), caption: [600 × 600，每像素 2048 个样本，最大路径深度 40。])

摄像机位于 $(478, 278, -600)$，朝向 $(278, 278, 0)$，垂直视场角 40°。场景整体布局参照第二册第 10 章，布局种子取 519，路径采样种子为 2026；图像纹理球使用前述自制网格图，金属球的粗糙度系数设为 0.35。

= 验证与复现

全部 13 类场景均在 Release 构建下运行。小尺寸渲染通过 AddressSanitizer 和 UndefinedBehaviorSanitizer 检查。无效参数会触发非零退出，SDL 窗口使用虚拟视频驱动通过启动检查。固定种子时，测试中的单线程与 8 线程输出一致。

复现渲染图时，按下表设置 `--scene`、`--width`、`--height` 和 `--samples`，并统一使用 `--depth 40 --threads 8 --seed 2026`。

#pagebreak()
= 渲染记录与参考资料

下表记录了 15 幅报告图像的分辨率、每像素样本数以及实测渲染耗时。

#table(
  columns: (1.4fr, auto, auto, auto),
  align: (left, right, right, right), inset: 5pt,
  [*场景*], [*分辨率*], [*样本/像素*], [*渲染时间（s）*],
  ..results.renders.map(r => (
    r.figure, str(r.width) + " × " + str(r.height),
    str(r.samples), number(r.render_s),
  )).flatten(),
)

其中复现 `pinhole` 需使用 `--scene defocus --aperture 0`，复现 `motion-still` 需使用 `--scene motion --shutter 0`；其余图像直接把表中的场景名称传给 `--scene` 即可。

实现参考了 Peter Shirley 随作业附带的两册教程，并按课程框架接口组织代码；课程窗口框架采用 Wencong Yang 的 MIT 许可证。

- Peter Shirley，_Ray Tracing in One Weekend_，2020-12-07 版，第 4–13 章。
- Peter Shirley，_Ray Tracing: The Next Week_，3.2.3 版（2020-12-07），第 2–10 章。
- 中山大学计算机图形学课程，_Assignment 3: Ray Tracing_ 与配套代码框架。

#pagebreak()
= 提交包结构与运行

提交包以解压目录为根，报告、源码、头文件与运行时纹理按如下目录组织：

```text
.
├── REPORT.pdf
├── LICENSE.txt
├── src/
├── include/
│   ├── RayTracer/
│   ├── stb_image.h
│   └── stb_image_write.h
└── assets/
    └── uv-map.ppm
```

`src/` 下包含程序入口、窗口、渲染器、场景、纹理和 PNG 输出共六个 C++ 源文件；`include/RayTracer/` 存放对应头文件，两个 stb 头文件用于图像读写；`assets/uv-map.ppm` 为运行时加载的测试纹理，`LICENSE.txt` 为课程框架许可证。

编译需要支持 C++17 的编译器和 SDL2 开发库。在包含 `src/`、`include/` 和 `assets/` 的解压目录下运行以下命令即可编译并测试（macOS 与 Linux 通用，通过 `sdl2-config` 获取编译和链接参数）：

```sh
c++ -O3 -std=c++17 -Iinclude/RayTracer -Iinclude \
  $(sdl2-config --cflags) src/*.cpp \
  $(sdl2-config --libs) -pthread -o CGAssignment3
./CGAssignment3 --scene image --width 640 --samples 128 \
  --depth 40 --threads 8 --seed 2026 --output image.png
```

程序运行时会从当前工作目录下的 `assets/` 读取纹理，上面的命令会把图像纹理场景渲染到 `image.png`。直接运行 `./CGAssignment3` 不带参数时，会在窗口中实时渲染并展示第一册的最终球体场景，按 Esc 或关闭窗口即可退出。

复现 BVH 计时对比时，每轮按先后轮换执行下面两条命令，共跑三轮，记录终端输出的渲染时间和两个 PNG 的 SHA-256 校验值，最后对比两组时间的中位数并核对校验和即可。

```sh
./CGAssignment3 --scene random --width 320 --height 180 \
  --samples 16 --depth 40 --threads 8 --seed 2026 \
  --output bvh.png
./CGAssignment3 --scene random --width 320 --height 180 \
  --samples 16 --depth 40 --threads 8 --seed 2026 \
  --no-bvh --output list.png
```
