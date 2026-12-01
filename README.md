# 无主之地 2 Mac 存档编辑器

面向 Apple Silicon Mac 的《无主之地 2》（Borderlands 2）中文原生桌面存档编辑器，基于 **.NET 10 + Avalonia UI** 构建，不依赖 Windows、Wine 或 CrossOver。

> **安全提示**：使用前请退出游戏并自行做好存档备份。本工具仅支持 PC / Steam Mac 格式的角色存档（`.sav`），不支持主机存档及账号文件 `profile.bin`。

---

## 下载与使用（Releases）

1. 前往本仓库右侧 **Releases** 页面，下载最新的 `Borderlands2-Mac-Editor-*-osx-arm64.zip`（内置 .NET 运行时，无需额外安装开发环境）。
2. 解压后得到 `无主之地2存档编辑器.app`，可拖入「应用程序」文件夹。
3. **首次打开提示处理**：由于未经过苹果付费开发者公证，macOS 首次打开可能提示“已损坏”或“无法验证开发者”。在终端执行以下命令解除隔离属性后即可正常双击打开：
   ```sh
   xattr -cr /Applications/无主之地2存档编辑器.app
   ```
   （如果放在桌面或下载目录，将路径替换为实际位置即可。）

---

## 主要功能

- **人物与成长**：编辑角色名称、等级与经验（1–80 级升降级与 XP 校验）、未分配技能点、四种货币（金钱 / 镒矿 / 炽天使水晶 / 托格代币）、**OP 等级**（已解锁 / 上次选择，0–10）。
- **黑市扩容与进度**：调整背包格数、武器快捷槽（2–4）、仓库格数，支持一键满级黑市扩容（39 格背包 / 24 格仓库 / 弹药 SDU 全满）、周目解锁（普通 / TVHM / UVHM）以及一键解锁全部 26 个主线快速旅行点。
- **背包与仓库管理**：装备浏览、中英文搜索与分类筛选、已装备/收藏/垃圾状态标识、复制、删除、修改数量/标记/装备槽、背包与仓库双向转移，以及批量同步装备等级（支持「人物等级 + OP」）。
- **装备深度编辑与创建**：单件等级/阶段联动编辑、武器 OP 等级换算（72/80 级规则）、类型/平衡定义/制造商及各部位配件编辑（含中文厂商/枪种/元素提示与部位过滤）。
- **装备代码导入与导出**：支持查看/复制规范 `BL2(...)` 代码、单条及**多行批量**代码检查与导入（含已识别的基础与 DLC 装备），以及从零选择部件生成代码并一键预览导入。
- **连续编辑与安全保存**：
  - 所有确认操作累积到内存工作副本，支持撤销/重做（`⌘Z` / `⌘⇧Z`）与恢复检查点；
  - 底层采用**原始 Protobuf wire 局部补丁**，保留所有未编辑字段和未知字段，避免旧模型反序列化导致的数据丢失；
  - 提供三种安全保存方式：**另存为…**、**保存为新人物…**（自动扫描空闲槽位并同步内部 `SaveGameId`）以及**备份并覆盖保存**（先生成并校验带时间戳的 `.bak` 备份，再原子替换原文件）。

---

## 从源码构建与打包

### 依赖要求
- Apple Silicon Mac（macOS arm64）
- Python 3.12+、Git、curl

### 1. 拉取锁定工具链与上游资源
```sh
python3 tools/bootstrap.py
```
该脚本会将锁定版本的 .NET 10 SDK 与上游参考源码下载到 `.local/`（不纳入 Git）。

### 2. 开发编译与运行
```sh
sh tools/dev.sh restore Borderlands2.sln --locked-mode
sh tools/dev.sh build Borderlands2.sln -c Release --no-restore
sh tools/dev.sh run --project src/Borderlands2.Mac -c Release --no-build
```

### 3. 打包独立 Release（`.app` + `.zip`）
```sh
python3 tools/publish-release.py
```
会在 `artifacts/` 下生成完全自包含、不依赖本机环境的 `无主之地2存档编辑器.app` 和可直接上传到 GitHub Releases 的 `.zip` 压缩包。

---

## 目录结构

```text
src/
├── Borderlands2.Core           # 存档解包/重编码、raw Protobuf 补丁、装备序列与代码编解码
├── Borderlands2.Infrastructure # MiniLZO 适配、本地资源表加载、安全读写与备份服务
├── Borderlands2.Application    # 编辑会话状态机、工作副本与撤销/重做历史
└── Borderlands2.Mac            # Avalonia 中文桌面界面
tools/
├── bootstrap.py                # 准备锁定 SDK 与上游依赖
├── dev.sh                      # 使用项目本地 .NET SDK 执行命令
├── create-preview-app.py       # 生成本机开发预览 .app
└── publish-release.py          # 打包独立自包含 Release (.app / .zip)
```

---

## 致谢与许可

- 本项目采用 [GNU General Public License v3.0](LICENSE)（GPL-3.0-or-later）开源。
- 存档结构、CRC32、经验公式及装备序列格式参考了 [Gibbed.Borderlands2](https://github.com/gibbed/Gibbed.Borderlands2)（`1.0.46`，zlib License），相关移植文件保留了原始版权与许可声明，见 [src/Borderlands2.Core/Upstream/LICENSE.txt](src/Borderlands2.Core/Upstream/LICENSE.txt)。
- LZO 压缩使用上游锁定的 `MiniLZO`（GPL-2.0-or-later），由 `tools/bootstrap.py` 在本地获取，未直接提交至本仓库。
- 桌面界面基于 [Avalonia UI](https://github.com/AvaloniaUI/Avalonia)（MIT License）。
