# Probably Stolen MCP Agent Bridge（深空当铺 MCP 桥接 & 全自动 AI 掌柜）

> [!WARNING]
> **当前仍处于初步开发状态（Early Development / Work in Progress）**
>
> - 本项目仍在快速迭代中，HTTP 接口协议、动作参数、AI 决策逻辑与文档结构均可能随时调整。
> - 部分复杂玩法（如特殊机器控件组合、长线剧情分支与跨流派策略）尚在持续实测与完善中，欢迎通过 Issue 反馈问题或建议。
> - **许可证说明**：仓库暂未添加开源许可证（License TBD），当前仅用于展示与技术交流。

面向 Steam 游戏《深空当铺：可能是偷的》（*Probably Stolen*，当前实测适配版本 `1.0.2.2` / Unity `2021.3.45f2`）的 **原生 C# Mod + Python MCP Server + 全自动 AI 掌柜引擎（v1.1.1）**。

## 核心特性

1. **原生 C# Mod 桥接（`ProbablyStolenMcpBridge/`，v1.1.1）**
   - 直接由游戏自带 `ModLoader`（`IMod`）加载，无需 BepInEx。
   - 合规通过 `ModScanner v6`：仅声明并使用了 `network` 权限，零反射、零线程、零文件 IO、零 `HardFlags`。
   - 提供 **8 个本地 HTTP 端点**与 **157 个动作**，覆盖 16 大活跃玩法系统（含夜间清洁/保险服务、Wild Network 升级、暗灯 3 档调谐 `set_black_lamp_target`、通用机器 `Machinery*` 控件、料斗自动化、特化机器升级、嵌套走私舱 `smuggler_bay*`、`inspect_and_confront_all`、`auto_stock_showcase`、`new_game`）。
   - 支持最高 **`8.0` 倍速**（`Time.timeScale`）与 **零丢失对话快进**（默认 `drain_dialogue=True` 返回 `drainedTexts`）。
2. **精简 2-Tool MCP Server（`mcp_server/`）**
   - 默认 `lean` 模式仅暴露 2 个工具：`read_game`（`readOnlyHint=True` 只读免审）和 `play_actions`（批量执行动作，减少客户端审批弹窗）。
   - 保留 `--profile legacy` 模式以兼容旧版细粒度工具。
3. **全自动 AI 掌柜（`auto_player/`）**
   - 支持 `rule`（零成本纯规则）、`hybrid`（推荐：机械步规则高速执行 + 清晨/夜间大模型自由规划窗口）和 `llm` 三种模式。
   - 内置 SQLite 账本与跨天 `build_plan` 持久化、原生 Tooltip 自动发现缓存、本地客观规则百科 `wiki_query`、思考自动暂停（`0.0` 倍速）与看门狗。
4. **源码审计规则文档与单步 CLI（`docs/`、`play_cli.py`）**
   - 基于游戏 `Assembly-CSharp.dll` 全量 1,007 个类型整理的客观规则与架构文档（见 [docs/README.md](docs/README.md)）。
   - 提供轻量命令行调试助手 `play_cli.py`（支持 `status` / `opps` / `desc` / `wiki` / `nested` / `catalog` / `logs` / `services` / `wild` 等快捷命令）。

## 架构概览

```text
  全自动 AI 掌柜 (auto_player/)              AI 客户端 (Antigravity / Claude / Codex)
  ├─ Hybrid 每日晨/夜自由规划窗口 + wiki_query        │  MCP (stdio: 默认 lean 2-tool / 可选 legacy)
  ├─ SQLite 账本/build_plan + JSONL 回放 + 看门狗    ▼
  └─ Tooltip 发现 + 思考自动暂停(0~8x)       Python MCP Server (mcp_server/server.py)
               │                                     │
               └────────── HTTP JSON (127.0.0.1:19876, 8 端点) ──────────┘
                                     ▼
               原生 C# Mod (ProbablyStolenMcpBridge.dll, v1.1.1)
               └─ 单线程非阻塞 TcpListener，MonoBehaviour.Update() 主线程轮询
                  Application.runInBackground = true，切屏不掉线
                                     ▼
               Assembly-CSharp 纯 PUBLIC API（零反射、零线程、仅 network 权限）
```

## 目录结构

```text
.
├── ProbablyStolenMcpBridge/   # 原生 C# Mod 源码、.csproj 与 manifest.xml
├── mcp_server/                # Python MCP Server（server.py、pyproject.toml、tests/）
├── auto_player/               # 全自动 AI 游玩引擎（rule / hybrid / llm、wiki、memory、tests/）
├── docs/                      # 规则审计与接口设计文档（入口：docs/README.md）
└── play_cli.py                # 轻量单命令实盘调试 CLI
```

## 快速开始

### 1. 编译与部署 C# Mod

若游戏正在运行，请先关闭游戏以避免文件占用。`.csproj` 内默认引用了开发机的 `GameManagedDir`，在其他环境中可通过 `-p:GameManagedDir` 覆盖为你的游戏目录：

```powershell
dotnet build ".\ProbablyStolenMcpBridge\ProbablyStolenMcpBridge.csproj" -c Release -p:GameManagedDir="<SteamLibrary>\steamapps\common\Probably Stolen\Probably Stolen_Data\Managed"
```

仅需复制以下 **2 个文件** 到游戏 Mod 目录 `<SteamLibrary>\steamapps\common\Probably Stolen\Mods\ProbablyStolen.McpBridge\`：

- `ProbablyStolenMcpBridge\bin\Release\ProbablyStolenMcpBridge.dll`
- `ProbablyStolenMcpBridge\manifest.xml`

启动游戏，在主菜单 **Mods** 面板启用 **Probably Stolen MCP Bridge** 并允许 `network` 权限后重启游戏。验证桥接在线：

```powershell
Invoke-RestMethod http://127.0.0.1:19876/health
```

正常应返回 `"ok": true`、`"version": "1.1.1"` 与 8 个端点列表。

### 2. 准备 Python 环境

```powershell
cd mcp_server
uv sync
```

## 使用方式

### 模式一：接入 MCP 客户端（`mcp_server`）

默认 `lean` 模式仅注册 **2 个工具**：

| 工具名 | 注解 | 说明 |
| :--- | :--- | :--- |
| `read_game` | `readOnlyHint=True`（只读） | 支持 `view="state"\|"opportunities"\|"descriptions"\|"wiki"\|"health"\|"nested"\|"catalog"\|"logs"\|"inventory"\|"client"\|"dialogue"` 及 `include_descriptions=True` |
| `play_actions` | 动作执行 | 批量执行 1~N 条动作（含 `inspect_and_confront_all`、`auto_stock_showcase`、`drain_dialogue`、`finish_blackscreen`、`set_time_scale` 等），默认 `drain_dialogue=True` 返回 `drainedTexts` 与最新状态 |

客户端 JSON 配置示例（将 `<path-to-repo>` 替换为本地仓库路径）：

```json
{
  "mcpServers": {
    "probably-stolen": {
      "command": "uv",
      "args": [
        "--directory",
        "<path-to-repo>/mcp_server",
        "run",
        "python",
        "server.py"
      ]
    }
  }
}
```

如需旧版细粒度工具，可在 `args` 中追加 `"--profile", "legacy"`，或设置环境变量 `PROBABLY_STOLEN_MCP_PROFILE=legacy`。

### 模式二：全自动 AI 接管游玩（`auto_player`）

在仓库根目录下运行：

```powershell
# 零成本纯规则全自动游玩（支持最高 8.0 倍速）
& ".\mcp_server\.venv\Scripts\python.exe" -m auto_player.runner --mode rule --speed 4.0
```

混合智能模式（`--mode hybrid`）：

```powershell
# DeepSeek
$env:DEEPSEEK_API_KEY="YOUR_DEEPSEEK_API_KEY"
& ".\mcp_server\.venv\Scripts\python.exe" -m auto_player.runner --mode hybrid --model deepseek-chat --speed 3.0

# OpenAI
$env:OPENAI_API_KEY="YOUR_OPENAI_API_KEY"
& ".\mcp_server\.venv\Scripts\python.exe" -m auto_player.runner --mode hybrid --model gpt-4o-mini --speed 3.0

# Gemini（OpenAI 兼容接口）
$env:GEMINI_API_KEY="YOUR_GEMINI_API_KEY"
& ".\mcp_server\.venv\Scripts\python.exe" -m auto_player.runner --mode hybrid --model gemini-2.5-flash --speed 3.0

# 本地 Ollama（无需 API Key）
& ".\mcp_server\.venv\Scripts\python.exe" -m auto_player.runner --mode hybrid --base-url http://127.0.0.1:11434/v1 --model qwen2.5:14b
```

### 模式三：单步 CLI 助手（`play_cli.py`）

```powershell
# 查看状态 / 客观机会清单 / 查物品原生说明 / 查本地规则百科
& ".\mcp_server\.venv\Scripts\python.exe" .\play_cli.py status
& ".\mcp_server\.venv\Scripts\python.exe" .\play_cli.py opps
& ".\mcp_server\.venv\Scripts\python.exe" .\play_cli.py desc 12 21
& ".\mcp_server\.venv\Scripts\python.exe" .\play_cli.py wiki 水培

# 查看/开关夜间服务与 Wild Network 升级
& ".\mcp_server\.venv\Scripts\python.exe" .\play_cli.py services JANITORIAL_SERVICE on
& ".\mcp_server\.venv\Scripts\python.exe" .\play_cli.py wild --ready-only
```

## 测试

```powershell
# 编译检查 C# Mod
dotnet build ".\ProbablyStolenMcpBridge\ProbablyStolenMcpBridge.csproj" -c Release

# 运行 MCP Server 单元测试
& ".\mcp_server\.venv\Scripts\python.exe" -m unittest discover -s ".\mcp_server\tests" -v

# 运行全自动 AI 掌柜模拟测试
& ".\mcp_server\.venv\Scripts\python.exe" -m unittest discover -s ".\auto_player\tests" -v
```

## 当前局限与后续计划

- **版本范围**：目前仅在 Windows + Steam 版《深空当铺》`1.0.2.2` 上完成验证，后续游戏更新可能引起 API 变化。
- **平台范围**：本地 HTTP 桥接绑定 `127.0.0.1:19876`，目前仅在 Windows PowerShell 环境下完成构建与测试。
- **实战样本**：暗灯调档、各类特化机器控件组合、长线剧情分支与跨流派 AI 策略仍在持续实测调优中。
- **分发方式**：暂未提供预编译 Release 压缩包，目前需自行编译 C# Mod 并部署。
