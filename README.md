# 拾件 · PartsDesk

[English](README.en.md) · [![GPL-3.0-only](docs/gpl-3.0-only.svg)](LICENSE)

面向 PCB 备料的 Windows 原生离线工作台。找到元件放在哪个盒格、登记这次收到或领走多少，再用 BOM 查看明确缺口和待核对项。

![拾件 Beta 在 Windows 实际运行，画面为合成演示数据](docs/screenshots/workbench.png)

[窄窗口实拍](docs/screenshots/workbench-narrow.png) · [操作流程图解（GIF）](docs/screenshots/quick-start.gif)

## 启动

在安装了 .NET Framework 4.8 的 Windows 10/11 x64 上，从这个仓库目录运行：

```powershell
.\build.ps1
.\out\PartsDesk.exe --demo  # 用合成库存试用
.\out\PartsDesk.exe         # 正常库存，首次启动为空
```

正常库存位于 `%LOCALAPPDATA%\PartsDeskWorkbench\parts.db`。`--demo` 只打开同目录下独立的 `demo.db`。首次使用可逐项新增，也可批量导入表格。要换电脑，可从「数据管理」恢复已保存的拾件备份。仓库提供源码和本机构建方式，不是已签名的安装包。

## Beta 便携包与数据

从 [GitHub Releases](https://github.com/YYC8039/partsdesk/releases/tag/v0.1.0-beta) 下载并完整解压 PartsDesk-0.1.0-beta-windows-x64.zip，双击 PartsDesk.exe。保留 EXE 旁的 PartsDesk.portable 标记。普通库存存于 Data/parts.db，带 --demo 启动使用独立的 Data/demo.db。未打包的源码构建默认使用 %LOCALAPPDATA%\PartsDeskWorkbench；显式 --data-dir 优先，适合指定独立测试目录。换电脑或升级前先做手工快照，不要覆盖现用 Data。

Beta 目标为 Windows 11 x64，使用系统 .NET Framework 组件，不是自包含或已签名应用。Windows 10、干净离线环境和各档 DPI 的实测范围见发布说明。

普通库非空且应用运行时，每天最多生成一次 SQLite 自动快照，同库目录的 auto-backups 下保留最近 30 份 partsdesk-auto-日期-随机标记.db；手工备份单独保留。

可用合成 EasyEDA/嘉立创 EDA BOM 表头测试字段映射，未验证真实立创商城订单。库存导入读取 XLSX 首张可见表，BOM 允许选表；公式请先粘贴为值。导入文件最多 16 MiB。

## 目前可用

- **库存与找料：** Ctrl+K 跨页面找型号或盒位；新增、编辑、盘点、归档。以 `楼层 / 柜 / 盒` 写多级盒号并填写格号。同一品目可跨盒位存放，库存工作台不重复计算品目数。
- **变动与批量入库：** 从精确库存详情登记入库、出库、退料及转移。所有通过的批量记录同事务保存；支持 CSV、TSV、XLSX 或粘贴，先预览。指定已有记录补货时填写库存 ID，重复或不明确的行不会静默覆盖。流水保留新操作发生时的盒位；缺值的旧记录不补造。
- **BOM：** 读取 CSV、TSV、XLSX；可手选工作表、表头和字段，设置板数与每行额外备料。检查不写库存，确认时只扣足量、已盘点的精确库存。不同关键规格、估算和未知数量不会自动视为可替代。导出明确缺料 CSV 或 XLSX，最近一批符合条件的 BOM 领料可撤销。
- **备份与恢复：** 手动创建 SQLite 快照、确认后恢复。恢复先校验备份和数据库版本，保留恢复前的完整回退文件，备份源不会改动。库存表格适合浏览和交换，不是完整备份。

合成输入见[样例说明](samples/README.md)。项目预算/历史、物料的企业级联动、签名安装器及更多兼容性测试仍未完成，不把此阶段称为完整 V1.0。

## 验证

```powershell
.\test.ps1 -CoreOnly              # Windows 非交互单测
.\test.ps1                       # 再跑隔离普通空库及实际 WPF 流程
.\test.ps1 -CoreOnly -Benchmark   # 可选：10,000 条合成库存、500 行 BOM 引擎
```

[验收说明](docs/TESTING.md)说明实测范围和限制。[发布核对清单](docs/RELEASE-CHECKLIST.md)提醒不要提交库存、真实采购表、截图原件或凭据。

## Beta 进度与反馈

这是 v0.1.0-beta 预发布版源码。Windows 下载与对应源码入口见 [GitHub Releases](https://github.com/YYC8039/partsdesk/releases)。建议先用演示库试用；反馈请使用合成数据。参见[更新记录](CHANGELOG.md)和[路线图](docs/ROADMAP.md)。

## 许可证

拾件项目源码以及项目有权授权的原始素材采用 [GNU GPL 第 3 版、仅限第 3 版](LICENSE)（SPDX：`GPL-3.0-only`），不包含“或任何以后版本”。参见[版权声明](COPYRIGHT)和[第三方依赖及素材说明](THIRD-PARTY-NOTICES.md)。项目许可不授予第三方 Windows 组件、字体或来源未核实素材的再分发权。公开分发二进制时须同时提供对应版本源码的获取方式。
