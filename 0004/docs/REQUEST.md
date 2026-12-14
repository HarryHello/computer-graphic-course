# 实验 4　Bézier 曲线

题目和 SDL2 框架来自课程压缩包 `Assignment4_Bezier_Curve.rar` 中的 `Assignment4.pdf` 与 `CGAssignment4/`，框架的 MIT 许可见 [LICENSE.txt](../LICENSE.txt)。

- 基础任务（60%）在 `Utils.cpp` 的 `basicTask` 中按 Bernstein 多项式定义求值，展示结果并说明做法。
- 提升任务（30%）在 `improvementTask` 中使用 `Point2D::lerp` 逐层插值，展示 de Casteljau 算法的结果。
- 挑战任务（10%）根据曲线与像素中心的距离对相邻像素着色，实现反走样。

## 构建与使用

在 `0004/` 执行下列命令。需要 CMake 3.16 以上、C++11 编译器、带 CMake 配置的 SDL2 开发包。macOS 可使用 Homebrew 的 `sdl2`。测试导出 PNG 时复用仓库的 `0000/deps/stb_image_write.h`，仅构建交互程序可在配置时加 `-DBUILD_TESTING=OFF`。

```sh
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build --parallel
ctest --test-dir build --output-on-failure
./build/CGAssignment4
```

左键依次添加至少三个控制点，按 `1` 选 Bernstein（默认）或 `2` 选 de Casteljau，再按 `G` 生成。完成后可以继续绘制其他曲线。`A` 随时切换反走样（默认开启），`C` 清空画面并取消生成，`Esc` 退出。窗口标题显示当前算法和反走样状态。

框架修改包括保留亚像素坐标、按整数步采样两个端点、支持运行时选择算法，并用短线段距离计算笔画覆盖率。窗口与绘制逻辑分开，测试通过模拟 SDL 输入事件调用同一绘制函数，无需打开窗口。

## 复现实验报告

按仓库约定在 `Report-Templates/info.typ` 中配置个人信息，格式见 `info.example.typ`。以下命令从 `0004/` 运行，会更新五张报告插图并编译 PDF。

```sh
./build/bezier_tests report/images
typst compile --root .. report/REPORT.typ report/REPORT.pdf
```

提交包按 `学号+姓名+HW4.zip` 命名，只放编译好的 PDF 和 `src/` 中的五个源文件。个人信息文件、PDF、`submission/` 和构建目录不入库。
