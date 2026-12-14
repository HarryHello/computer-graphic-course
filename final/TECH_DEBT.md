# Roll & Stain 技术债清单

优先级分数为（影响 + 风险）×（6 − 工作量）。三项均按 1 至 5 分估计，影响衡量日常开发成本，风险衡量出错后对试玩或交付的影响。工时按一人完成实现与验证估算。已处理项保留修改前的评分。

## 本轮已处理

| 分数 | 影响 / 风险 / 工作量 | 估时 | 问题与处理 |
| ---: | :---: | --- | --- |
| 36 | 5 / 4 / 2 | 3–5 小时 | 构建前自动检查六个场景和共享预制件。路线检查覆盖真实复活点、出口、支撑高度、跳跃和冲坡。断链会指出对象与字段名。[验证入口](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Validation.cs) · [路线检查](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Traversal.cs) |
| 32 | 4 / 4 / 2 | 2–4 小时 | 全量重建会写回旧文案，调整路线次序也可能串关。现在按稳定 ID 选择布局，从关卡资产读取顺序和场景名，重建前拒绝重复 ID 和重复场景。[关卡资产](Game/Assets/RollAndStain/Campaign.asset) · [重建入口](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.cs) |
| 30 | 3 / 3 / 1 | 1–2 小时 | 摄像机静止时仍会逐帧写入所有墙板的可见性，隔墙恢复时还会打开原本禁用的部件。现在只在显隐变化时更新初始启用的部件。[墙体显示](Game/Assets/RollAndStain/Runtime/LabWalls.cs) |
| 27 | 4 / 5 / 3 | 1–2 天 | 键盘试玩已移入 Play Mode 测试。虚拟键盘控制角色通过四关，核对检查点、冲坡、卷帘门、结算及返回标题，结束后恢复本机成绩和输入设置。[通关测试](Game/Assets/RollAndStain/Tests/PlayMode/CampaignPlayTests.cs) |
| 24 | 4 / 2 / 2 | 2–3 小时 | 原场景生成器超过一千行，改一条路线需要同时辨认房间、材质和检查逻辑。已按路线、房间、验证和共享构建流程拆分。[路线](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Routes.cs) · [房间](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.Room.cs) |
| 20 | 2 / 2 / 1 | 0.5–1 小时 | 新项目自带的欢迎页会运行初始化脚本，示例场景也容易被误当作游戏入口。已移除模板教程与示例场景。PC 和移动端渲染管线仍引用的 [SampleSceneProfile](Game/Assets/Settings/SampleSceneProfile.asset) 已保留。 |

## 后续计划

| 分数 | 影响 / 风险 / 工作量 | 估时 | 时机与验收标准 |
| ---: | :---: | --- | --- |
| 16 | 4 / 4 / 4 | 2–4 天 | **下次多人同时编辑场景前**，先在单关试验按稳定标识更新已有对象。重建会销毁再创建大量物体，六场景重建实验产生了约九万行新增和等量删除，容易掩盖真正的布局变化。验收时连续重建同一关两次，第二次场景文件应无差异，再扩展到其余场景。[构建逻辑](Game/Assets/RollAndStain/Editor/LabCampaignBuilder.cs) |

修改布局或移动参数后，运行[场景检查和两组测试](README.md#重建与检查)。转向时的视线、涂鸦可读性和光照观感仍需在游戏中查看。
