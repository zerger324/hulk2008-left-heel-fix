# Hulk 2008 — Left Heel Fix / 浩克跑步模型修复

Independent, offline model-weight patch for **The Incredible Hulk (2008), Windows PC**. Fixes the ordinary/movie Hulk's left heel folding/stretching during `hulk_0h_run`. This is a model skinning repair, not a replacement animation or a speed mod.

## 下载与使用

在 [Releases](https://github.com/zerger324/hulk2008-left-heel-fix/releases) 下载最新版 ZIP，完整解压后双击 **补丁工具.cmd**，输入包含 `Hulk.exe` 和 `data` 文件夹的游戏根目录。

- `1`：安装；`2`：只读检查；`3`：还原；`0`：退出。
- 写操作在交互模式下需输入大写 `YES`。
- `ORIGINAL` 为原版权重，`FIXED` 为已修复；安装/还原均可重复执行。
- 请先退出游戏；未知模型、无法验证的进程状态、归档文件占用均会拒绝写入。
- 完整中文教程见 [使用.txt](使用.txt)。不需要 Python、Node、启动器或联网下载依赖。

**环境：**64 位 Windows 10/11、Windows PowerShell 5.1、.NET Framework；建议至少 2 GB 可用内存、1 GB 可用磁盘空间。源码可直接审阅，工具使用系统编译器在解压目录 `.runtime` 内临时编译。

## 修复范围

- `hulk_model` 和 `hulk_front-end_model`，以及它们在 `DATASETS.ARC` 的内嵌副本，共四处。
- 每个模型仅修改 52 个顶点记录的权重/骨骼索引：16 个左后跟 + 36 个左踝/下段小腿的平滑过渡。
- 后跟跟随 `LLeg3Foot`；过渡区域把 `LLeg2KneeScale` 的影响平滑转移到脚骨。
- 不改变顶点位置、拓扑、法线、UV、贴图、右腿、动画、骨架或游戏程序。
- 按当前归档目录定位，不依赖旧绝对偏移；其他模组新增非目标数据集不影响模型定位。替换模型的皮肤包未承诺兼容。

## 安全措施与备份

在任何修改前校验四个目标模型的完整 SHA-256，仅接受已知原版或本补丁修复结果。两个归档从校验到备份、写入、读回始终保持独占句柄；备份位于所选游戏目录的 `HulkLeftHeelPatch-Backups/时间-编号/`。仅修改清单中的字节，写入后核验整个归档，异常时尝试回撤本次字节修改。

还原是反向应用已知权重差异，不用旧归档整包覆盖后续模组。未知目标模型拒绝处理。断电、强制结束进程或硬件故障不保证自动恢复，请保留备份。

### v1.0.1：残留进程误拦截修复

Windows 可能在游戏退出后继续枚举到零线程、零句柄的 `Hulk.exe` 记录。旧版仅看名称，因而误拦截。

新版对每个枚举项连续两次刷新线程与句柄数；只有两次都为零时才按非执行残留处理。任何非零或查询异常仍拒绝写入，不按固定 PID 豁免。退出状态查询可能被 Windows 拒绝，因此不把这种失败当作“已退出”的证据。归档独占锁与完整校验保持启用。这不是实时进程锁，仍请正常退出游戏再操作。

## 验证与边界

- 原模型修复离线证据：79 个跑步半帧采样；152 个动作各 5 个姿态/模型。约第 19.967 帧的踝部边拉伸由 4.42 倍降至约 1.06 倍。
- v1.0.1：从真实 ZIP 解压，在系统存在零线程/零句柄残留记录时完成隔离资源安装、还原、幂等、备份及不兼容拒绝测试；没有删除保护或改写测试副本源码。
- 另外启动无害的同名测试进程验证活动进程仍被拦截；独占文件锁冲突时拒绝写入且两归档不变。
- **未声称通过游戏内混合动画或全部动作的美术验收。**安装后请自行实机确认；本工具不含游戏运行时注入。

## 开发

```text
python build.py
```

生成 `dist/Hulk2008-LeftHeelFix-1.0.1.zip`；仅打包白名单中的五个运行文件。打包无需游戏资源。Python 仅供开发，不是最终用户运行依赖。

`tests/test-synthetic.py` 使用完全生成的假模型和假归档测试补丁事务，不分发游戏资源。需在 Windows 上运行 Python，并使用系统 Windows PowerShell。测试目录放在仓库 `temp/`。

## 许可证与权利边界

工具代码（C#、PowerShell、Python）采用 [MIT License](LICENSE)。`patch-data.json` 是兼容性散列和局部字节差异，不是完整模型或游戏归档；MIT 不授予对原游戏、商标或第三方内容的任何权利。请使用合法取得的游戏副本。本项目非官方，与游戏权利人无关联。

仓库不包含游戏本体、完整模型、资源归档、存档、授权凭据或个人游戏备份。
