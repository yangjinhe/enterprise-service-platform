# 企业级综合业务服务管理平台

> Enterprise Service Platform — 覆盖**线索与商机管理、客户订单管理、业务单据审批、绩效自动核算、业务数据分析、API 实时监控、服务节点巡检、任务调度与 RBAC 权限管理**的一体化企业级中后台系统。

[![CI](https://github.com/yangjinhe/enterprise-service-platform/actions/workflows/ci.yml/badge.svg)](https://github.com/yangjinhe/enterprise-service-platform/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Vue](https://img.shields.io/badge/Vue-3.5-42b883?logo=vue.js)](https://vuejs.org/)
[![MySQL](https://img.shields.io/badge/MySQL-5.7%20%7C%208.0-4479A1?logo=mysql)](https://www.mysql.com/)
[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

![综合运行看板](docs/screenshots/02-dashboard.png)

## 项目简介

本项目是一套**前后端分离、可直接运行**的企业级综合业务服务管理平台。所有页面均对接真实 MySQL 数据与后端业务逻辑，不使用静态假数据：看板 KPI、趋势图、审批流、订单结算、**线索→商机→订单→绩效自动核算**、API 监控、节点指标、任务日志均由后端实时查询或采集。

> **v1.1.0 新增绩效自动核算闭环**：月初录入销售月度指标（线索/商机/订单/成交额目标 + 提成比例 + 奖金基数），之后每新增一条有效线索、一个商机、完成一笔订单，系统都会自动重算综合达成率、绩效等级、绩效奖金与销售提成，无需人工汇总或手工重算。

- **后端**：C# / .NET 8.0（ASP.NET Core WebAPI）+ Entity Framework Core 8 + Pomelo MySQL + JWT + BCrypt
- **前端**：Vue 3 + TypeScript + Vite + Element Plus + ECharts + Pinia + Vue Router + Axios
- **数据库**：MySQL 5.7 / 8.0（本项目在 **MySQL 5.7.44** 上完成开发、部署与全量自测）
- **工程结构**：Monorepo（`backend/` 与 `frontend/`），生产环境由后端直接托管前端构建产物，单端口即可访问

## 功能总览

| 业务域 | 已实现能力 |
| --- | --- |
| 认证与权限（RBAC） | 登录签发 12 小时 JWT；`[RequirePermission]` 权限码鉴权；菜单/按钮权限树 + **按人配置菜单权限**（角色继承 + 个人 ALLOW/DENY 覆盖）；**数据分级**（全部/本部门及下级/本部门/仅本人，按角色与所在部门自动推导）；权限变更后**立即清除权限缓存并生效**；账号/角色禁用后已签发 Token 立即失效 |
| 首页工作台 | 今日业务量（环比 + 7 日趋势）、API 总请求与成功率、近 24 小时活跃用户与历史峰值、平均响应与 P95；近 14 天业务量/API 调用双轴图；服务节点状态面板；最新业务流水筛选、分页、详情抽屉、审核、CSV 导出 |
| 业务单据管理 | 草稿 → 待审核 → 处理中 → 已完成 / 已驳回状态机；事务内 `SELECT ... FOR UPDATE` 锁行 + 审计留痕；`TR + yyyyMMdd + 3 位流水号` 并发安全生成；修改/删除仅限草稿或已驳回；UTF-8 BOM CSV 导出 |
| 客户管理 | 客户 CRUD、自动编号 `CUS-xxx`、等级/状态筛选、授信额度与占用进度、历史订单数与累计金额；存在进行中订单不可停用；授信不可低于已占用额度；有订单的客户不可删除 |
| 订单管理 | 订单 CRUD、`SO + yyyyMMdd + 3 位流水号`；创建/编辑时校验可用授信额度（授信 − 待处理/处理中订单占用）；状态流转；**完成订单时同事务自动生成待审核结算单**；支持对已完成订单手动发起结算并防重复 |
| 线索管理 | 线索 CRUD、来源/状态/归属销售筛选、`LS + yyyyMMdd + 3 位流水号`；新建/跟进中可编辑、标记无效或**一键转商机**（事务 + 行锁防重复转化）；无效线索不计入绩效 |
| 商机管理 | 直接创建或由线索转化商机，`OP + yyyyMMdd + 3 位流水号`；阶段状态机（需求确认 → 方案报价 → 商务谈判 → 赢单/输单，输单可重新激活）；**转订单自动预填订单信息**，保存订单时商机自动赢单并回写订单号 |
| 绩效自动核算 | 月初按员工录入月度指标（有效线索、新增商机、成交订单数、成交金额、提成比例、奖金基数）；线索/商机/订单变化后实时重算四项达成率、综合达成率、等级（S/A/B/C/D）、绩效奖金与销售提成；明细抽屉逐项展示加权得分与当月贡献的线索/商机/已完成订单；绩效汇总与明细按数据范围自动限定为本人/本团队/本中心/全部 |
| 业务数据分析 | 近 7 / 14 / 30 天真实聚合：业务类型分布环形图、订单金额与单据量双轴趋势、Top 5 客户成交额、审核通过率与平均处理耗时 |
| API 接口监控 | 中间件自动采集 `/api/**` 真实耗时、状态码、用户、IP、TraceId，通过内存 Channel 异步入库；监控查询接口与健康检查自动排除，避免日志自增；总量/成功率/错误率/均值/P95、慢接口 Top 10、状态码分布、明细多条件筛选 |
| 服务节点状态 | `.NET` 进程真实 CPU / 工作集内存 / GC 堆 / 线程数；MySQL `Threads_connected` 真实探活与延迟；`IMemoryCache` 权限缓存真实命中率；支持立即巡检与 30 秒自动刷新 |
| 数据同步任务 | 3 个真实处理器：补建缺失结算单、核验客户订单与授信、清理 30 天前 API 日志；同一任务防并发重入，结果持久化到 `ops_sync_tasks` |
| 任务调度中心 | `BackgroundService` 每 10 秒轮询到期任务；内置节点健康巡检、单据超时巡检、API 日志清理 3 个处理器；支持新建/编辑、启停、立即触发（MANUAL）、AUTO/MANUAL 执行日志分页查看 |
| 系统管理 | 树形部门 CRUD（组织类型、物化路径、防环、同名、子部门/用户占用保护）；用户 CRUD、角色分配、个人菜单权限配置、启停、重置密码（默认 `123456`）、自我保护；角色 CRUD、数据范围与权限树；全局写操作审计（密码自动脱敏）与多条件查询 |

## 界面预览

| 登录页 | 业务单据管理 |
| --- | --- |
| ![登录页](docs/screenshots/01-login.png) | ![业务单据管理](docs/screenshots/03-documents.png) |
| **客户管理** | **订单管理** |
| ![客户管理](docs/screenshots/04-customers.png) | ![订单管理](docs/screenshots/05-orders.png) |
| **业务数据分析** | **API 接口监控** |
| ![业务数据分析](docs/screenshots/06-analytics.png) | ![API 接口监控](docs/screenshots/07-api-monitor.png) |
| **服务节点状态** | **任务调度中心** |
| ![服务节点状态](docs/screenshots/08-service-nodes.png) | ![任务调度中心](docs/screenshots/09-jobs.png) |

**v1.1.0 绩效闭环：线索 → 商机 → 订单 → 绩效自动核算**

| 线索管理 | 商机管理 |
| --- | --- |
| ![线索管理](docs/screenshots/13-leads.png) | ![商机管理](docs/screenshots/14-opportunities.png) |
| **绩效自动核算（月初录入指标，实时重算）** | **角色权限（含线索/商机/绩效权限点）** |
| ![绩效自动核算](docs/screenshots/15-performance.png) | ![角色权限](docs/screenshots/10-roles.png) |

> 更多页面（组织与用户、系统操作日志等）见 [`docs/screenshots/`](docs/screenshots/)，共 15 张生产环境运行截图。

## 技术栈

| 层次 | 技术选型 |
| --- | --- |
| 后端框架 | ASP.NET Core 8.0 WebAPI、Swagger（开发环境 `/swagger`）、CORS |
| 数据访问 | Entity Framework Core 8.0.34、Pomelo.EntityFrameworkCore.MySql 8.0.3、Code First Migrations |
| 安全 | JWT Bearer、BCrypt.Net-Next、自定义权限码授权特性、审计脱敏 |
| 前端框架 | Vue 3.5、TypeScript 5.7、Vite 6、Element Plus 2.9、ECharts 5.6、Pinia、Vue Router、Axios |
| 数据库 | MySQL 5.7.44（代码同时兼容 MySQL 8.0，可通过 `Database:ServerVersion` 配置） |
| CI | GitHub Actions：后端 Release 构建 + 前端类型检查与生产构建 |

## 架构与目录

```text
enterprise-service-platform/
├── backend/
│   ├── Controllers/                 # Auth / Dashboard / Documents / Customers / Orders / Analytics / Ops / Sys*
│   ├── Data/
│   │   ├── AppDbContext.cs          # 小写蛇形表/列名、枚举字符串存储、索引与约束
│   │   └── DbSeeder.cs              # 幂等种子数据（首次启动自动灌入）
│   ├── Domain/{Entities,Enums}/     # 19 张业务表实体与状态枚举
│   ├── DTOs/                        # 统一响应、分页与各域请求/响应模型
│   ├── Middleware/
│   │   ├── GlobalExceptionMiddleware.cs   # 业务异常统一转为 { code, message, data }
│   │   ├── RequestBodyBufferingMiddleware.cs
│   │   ├── ApiMetricsMiddleware.cs        # API 采集中间件 + Channel 队列 + 后台批量写库
│   │   └── OperationAuditFilter.cs        # 自动审计 POST/PUT/PATCH/DELETE，敏感字段脱敏
│   ├── Services/
│   │   ├── LeadService.cs / OpportunityService.cs / PerformanceService.cs
│   │   ├── DocumentService.cs / OrderService.cs / CustomerService.cs / SettlementService.cs
│   │   ├── BusinessNoService.cs           # TR/SO 单号进程内锁 + 按日递增
│   │   ├── PermissionService.cs           # 角色权限缓存、失效与命中率指标
│   │   ├── NodeHealthService.cs           # 进程/MySQL/缓存真实巡检
│   │   ├── DashboardService.cs / AnalyticsService.cs
│   │   ├── Sync/                          # 数据同步任务处理器与执行服务
│   │   └── Jobs/                          # Job Handler、执行器与后台调度器
│   ├── Migrations/                  # EF Core 迁移（InitialCreate + AddCrmPipelineAndPerformance + AddOrgDataScopePermissions）
│   ├── Program.cs / appsettings.json
│   └── wwwroot/                     # 构建时复制的前端产物（git 忽略）
├── frontend/
│   ├── src/api/                     # Axios 封装与分模块接口
│   ├── src/components/              # BaseChart、Sparkline、单据详情抽屉、审核对话框
│   ├── src/layout/MainLayout.vue    # 深色侧边栏 + 白色顶栏 + 底部技术栈状态栏
│   ├── src/views/                   # 登录页、综合看板与 15 个业务页面（含线索、商机、绩效）
│   ├── src/stores/user.ts           # 登录态与权限码
│   ├── src/router/index.ts          # 路由、登录守卫与权限守卫（无权跳转 403）
│   └── vite.config.ts               # 开发代理 /api → http://localhost:5000
├── scripts/
│   ├── build.sh                     # 前端构建 + 复制静态资源 + 后端 Release 发布
│   └── start-production.sh          # 读取 .env 并启动 deploy/app
├── docs/screenshots/                # 运行截图
├── .env.example                     # 环境变量示例（复制为 .env 使用）
├── .github/workflows/ci.yml
└── LICENSE
```

请求链路：浏览器 → Vite 代理（开发）/ 后端静态托管（生产）→ JWT 认证 → `ApiMetricsMiddleware` 采集 → `[RequirePermission]` 权限校验 → Controller → Service → EF Core / MySQL；写操作由 `OperationAuditFilter` 在独立作用域记录审计日志。

## 快速开始（本地开发）

### 1. 环境要求

- .NET 8 SDK（已验证 8.0.428）
- Node.js 20+（已验证 22/26）、npm
- MySQL 5.7+ 或 8.0（需要一个可建表的空数据库或独立 schema；应用会自动建表并写入种子数据）

### 2. 配置数据库与 JWT

```bash
cp .env.example .env
# 编辑 .env：填写 ConnectionStrings__DefaultConnection 与 Jwt__Key（至少 32 字节随机字符串）
```

也可以直接修改 [`backend/appsettings.json`](backend/appsettings.json) 中的 `ConnectionStrings:DefaultConnection`。环境变量优先级更高，生产环境推荐使用 `.env` / 进程环境变量。

```dotenv
ConnectionStrings__DefaultConnection=Server=127.0.0.1;Port=3306;Database=enterprise_service_platform;User=root;Password=CHANGE_ME;CharSet=utf8mb4;SslMode=None;AllowPublicKeyRetrieval=True;
Jwt__Key=CHANGE_ME_use_a_random_secret_at_least_32_bytes_long
```

> - 支持的数据库版本由 `Database:ServerVersion` 控制，默认 `5.7.44`；连接 MySQL 8.0 时改为例如 `8.0.36`。
> - 首次启动会执行 `db.Database.Migrate()` 建表并初始化数据；重复启动不会重复写入。
> - **生产环境**（`ASPNETCORE_ENVIRONMENT=Production`）会拒绝仓库内置的 `CHANGE_ME` 占位 JWT 密钥，必须通过 `Jwt__Key` 提供独立密钥。

### 3. 启动后端

```bash
cd backend
dotnet restore
dotnet run
# API:     http://localhost:5000
# Swagger: http://localhost:5000/swagger   （仅 Development 环境开启）
```

### 4. 启动前端

```bash
cd frontend
npm install
npm run dev
# 打开 http://localhost:5173 ，/api 请求由 Vite 代理到 http://localhost:5000
```

## 生产构建与部署

仓库内置一键构建与启动脚本（无需把真实数据库地址、密码提交到 Git）：

```bash
# 1) 构建：前端 npm ci + build → 复制到 backend/wwwroot → 后端 Release 发布到 deploy/app
./scripts/build.sh

# 2) 配置生产环境变量（.env 已被 .gitignore 忽略，建议 chmod 600 .env）
cp .env.example .env
vim .env
chmod 600 .env

# 3) 启动（单端口同时提供前端页面与 /api，支持 SPA 路由回退）
./scripts/start-production.sh
```

- 访问 `http://<服务器IP>:5000` 即可；`ASPNETCORE_URLS` 默认 `http://0.0.0.0:5000`。
- 若使用 systemd / Docker，可参考环境变量：`ASPNETCORE_ENVIRONMENT=Production`、`ConnectionStrings__DefaultConnection`、`Jwt__Key`，启动命令为在 `deploy/app` 目录下执行 `dotnet EnterpriseServicePlatform.dll`。
- 生产环境默认不开启 Swagger；如需临时排查可将 `ASPNETCORE_ENVIRONMENT` 设为 `Development` 后访问 `/swagger`。
- 如使用 Nginx 反向代理，将 `/` 全部转发到后端端口即可（前端已由后端托管，无需额外静态站点配置）。

## 内置测试账号与权限

| 账号 | 初始密码 | 角色 | 数据范围 | 说明 |
| --- | --- | --- | --- | --- |
| `admin` | `Admin@123` | 超级管理员 `ADMIN` | 全部数据 | 固定拥有全部 **44** 个菜单/按钮权限，技术兜底账号；角色不可停用/删除，权限集合不可修改 |
| `boss` | `Boss@123` | 老板 `BOSS` | 全部数据 | 位于总公司，查看全部业务与经营数据，可配置角色、组织与人员菜单权限 |
| `director_basic` / `director_innov` | `Director@123` | 总监 `DIRECTOR` | 本部门及下级 | 分别位于基础业务中心/创新业务中心，可管理本中心及下属销售组的客户、线索、商机、订单、单据与绩效 |
| `supervisor_basic` / `supervisor_innov` | `Super@123` | 销售主管 `SALES_SUPERVISOR` | 本部门及下级 | 分别位于基础销售组/创新销售组，可管理本销售组成员的数据与绩效指标 |
| `sales_basic` / `sales_basic2` | `Sales@123` | 销售人员 `SALES` | 仅本人 | 位于基础销售组，只能查看与维护本人名下的客户、线索、商机、订单、单据与本人绩效 |
| `sales_innov` / `sales_innov2` | `Sales@123` | 销售人员 `SALES` | 仅本人 | 位于创新销售组，与基础业务中心数据完全隔离 |
| `auditor` | `Audit@123` | 业务审核员 `AUDITOR` | 全部数据 | 可查看看板、单据、客户、订单、线索、商机、分析及运维监控；可**审核/驳回/办结**与导出单据；不可维护线索/商机/指标，无运维执行与系统管理权限 |
| `operator` | `Oper@123` | 业务专员 `OPERATOR` | 仅本人 | 可维护客户、订单、线索、商机与业务单据；可查看本人绩效；无审核、办结、绩效指标管理、运维监控与系统管理权限 |

> 登录页提供“快捷填充测试账号”按钮；首次部署后请尽快修改管理员密码与演示账号密码。

## 核心业务规则

### 1. 单据审批状态机

```text
DRAFT（草稿） ──提交──▶ PENDING_AUDIT（待审核）
                          ├─审核通过──▶ PROCESSING（处理中） ──确认办结──▶ COMPLETED（已完成）
                          │                  ▲
                          └─审核通过并直接办结──┴──────────────────────────▶ COMPLETED
                          └─审核驳回──▶ REJECTED（已驳回） ──修改后重新提交──▶ PENDING_AUDIT
```

- 每次状态变更都在**同一数据库事务**内写入 `biz_document_audits`，状态流转使用 `SELECT ... FOR UPDATE` 防止并发重复操作。
- “审核通过并直接办结”会依次写入 `APPROVE` 与 `COMPLETE` 两条审计记录，且服务端强制校验操作人同时拥有 `biz:doc:complete` 权限。
- 仅 `DRAFT` / `REJECTED` 可编辑或删除；驳回必须填写原因。

### 2. 客户授信与订单结算联动

- 可用授信 = 客户授信额度 − 该客户 `PENDING` / `PROCESSING` 订单金额之和；新建/编辑订单时由后端强制校验，超额返回包含授信额度、已占用额度和可用额度的明确提示。
- 订单状态：`PENDING → PROCESSING → COMPLETED`，`PENDING/PROCESSING → CANCELLED`，`COMPLETED/CANCELLED` 为终态。
- 订单流转为 `COMPLETED` 时，在同一事务中通过 `SettlementService` 自动生成 `business_type = SETTLEMENT`、`request_service = SettlementService` 的待审核单据，并写入提交审计；**同一订单只生成一张结算单**。
- 对已完成但尚无结算单的订单，可在订单页手动“发起结算单”；重复发起会被明确拒绝。
- 种子数据特意保留 1 笔已完成但未生成结算单的订单，便于演示“立即同步 → 订单结算单补建”或“发起结算单”。

### 3. 线索 → 商机 → 订单 → 绩效自动核算闭环

**业务流转**

```text
线索（LS…）──转商机──▶ 商机（OP…）──转订单──▶ 订单（SO…）──开始处理──▶ 处理中 ──完成──▶ 已完成
   │                       │                                                                  │
   └─ 标记无效不计绩效       └─ 需求确认→方案报价→商务谈判→赢单/输单（输单可重新激活）        └─ 自动生成结算单
```

- 线索转商机在同一事务内锁定线索行，校验状态并生成商机；商机沿用线索归属销售，已转化/无效线索不可重复转化。
- 商机阶段只能按状态机流转；阶段说明追加到备注。已转订单的商机不可再改阶段或编辑基础信息。
- 商机页“转订单”会跳转订单页并自动预填客户、标题、金额与关联商机；保存订单时商机自动标记为**赢单**并回写订单号，**订单负责人同步为商机归属销售**，确保业绩归属一致。一个商机只能关联一张订单，重复关联会被拒绝。
- 取消订单时自动释放关联商机：商机回到“商务谈判”、清空订单绑定与赢单时间，可重新转订单。
- 线索与商机均使用 `进程内异步锁 + 按日 3 位流水号` 生成编号，并由数据库唯一索引兜底。

**月度指标（月初录入）**

管理员或具备 `perf:target:manage` 权限的用户在「绩效自动核算」页选择员工与月份，录入：有效线索目标数、新增商机目标数、成交订单目标数、成交金额目标、销售提成比例（0-100%）、绩效奖金基数。`(月份, 员工)` 唯一；已录入后员工与月份不可修改，仅可调整目标数值。

**实时自动核算口径**（每次查询实时计算，无需手工重算）

| 指标 | 权重 | 实际值来源 | 达成率 |
| --- | --- | --- | --- |
| 有效线索数 | 10% | 归属销售 = 员工、创建时间在考核月内、状态 ≠ 无效的线索数 | 实际 / 目标 |
| 新增商机数 | 20% | 归属销售 = 员工、创建时间在考核月内的商机数（线索转化与直接创建均计入） | 实际 / 目标 |
| 成交订单数 | 15% | 负责人 = 员工、状态 = 已完成、完成时间（`updated_at`）在考核月内的订单数 | 实际 / 目标 |
| 成交金额 | 55% | 上述已完成订单的金额合计 | 实际 / 目标 |

```text
综合达成率 = 线索达成率×10% + 商机达成率×20% + 成交订单达成率×15% + 成交金额达成率×55%
绩效得分   = 综合达成率（可超过 100）
绩效等级   = S(≥120%) / A(≥100%) / B(≥80%) / C(≥60%) / D(<60%)
绩效奖金   = 奖金基数 × min(综合达成率, 200%)      # 封顶 2 倍基数
销售提成   = 当月已完成订单金额 × 提成比例
应发合计   = 绩效奖金 + 销售提成
```

- 当月赢单商机数量与预估金额在明细中作为经营参考展示，不计入四项考核权重。
- 每个员工的核算明细可展开查看四项指标的“目标 / 实际 / 达成率 / 权重 / 加权得分”、薪酬计算过程，以及当月贡献的有效线索、商机与已完成订单一览。
- **数据权限**：绩效汇总与明细按统一数据范围过滤——老板/管理员看全部，总监看本业务中心及下属销售组，销售主管看本销售组，销售人员仅本人；录入/调整指标同样校验目标员工在当前数据范围内。
- 种子数据包含业务员（陈明）与管理岗（系统管理员）两份当前月指标，以及 14 条线索、9 个商机（含 7 个由线索转化），可直接在绩效页看到 A / B 两种等级与实时计算结果。

### 4. API 监控与节点巡检

- `ApiMetricsMiddleware` 拦截所有 `/api/**`，使用 `Stopwatch` 记录真实耗时；通过有界 `Channel<OpsApiLog>` 异步入队，由后台 `ApiLogWriterService` 批量写入 `ops_api_logs`，不阻塞主请求。
- `/api/ops/api-logs`、`/api/ops/api-metrics`、`/api/health` 自动排除，避免监控页轮询自身造成日志爆炸。
- 节点指标全部为真实运行态：
  - `API Gateway` / `Core Business Service` / `Data Sync Service`：当前 .NET 进程的增量 CPU、工作集内存、GC 堆、线程数、运行时长；
  - `MySQL Database`：实时连接执行 `SHOW STATUS LIKE 'Threads_connected'`，记录活跃连接数与探活延迟，失败标记 `DOWN`；
  - `Permission Cache`：基于 `IMemoryCache` 的角色权限缓存真实命中率（命中/未命中计数）。

### 5. 任务调度与数据同步

- `JobSchedulerService` 每 10 秒轮询 `is_enabled = 1 且 next_run_at <= 当前时间` 的任务，按 `HandlerKey` 路由到真实处理器，写入 `ops_job_logs` 并推进下次执行时间。
- 执行器以任务为粒度防重入（同一任务运行期间重复触发会被拒绝或跳过），处理器异常落库为 `FAILED` 且不中断后续调度。
- 内置处理器：
  - `NodeHealthCheckHandler`：刷新全部服务节点真实指标；
  - `OrderTimeoutCheckHandler`：扫描超过 24 小时未处理的草稿/待审核单据并输出单号清单；
  - `ApiLogCleanupHandler`：清理 30 天前 API 监控日志。
- 数据同步任务同样按 `TaskCode` 策略路由，执行后持久化处理条数、耗时、状态与结果说明。

### 6. 认证、权限与审计

- 登录校验 BCrypt 密码、账号与角色启用状态，签发包含 `UserId / Username / RealName / RoleCode` 的 JWT（默认 12 小时）。
- `JwtBearerEvents.OnTokenValidated` 每次请求校验账号与角色仍处于启用状态；禁用账号/角色后旧 Token 立即返回 401。
- 角色权限按 `roleId` 缓存在 `IMemoryCache`（5 分钟）；角色修改、权限保存、删除时主动失效，权限变更对已登录用户**立即生效**。
- **按人配置菜单**：有效权限 = 角色权限 ∪ 个人 ALLOW − 个人 DENY（DENY 优先）。用户管理页的“菜单权限”对话框可基于角色权限树逐人追加或移除菜单/按钮；保存后立即清除个人覆盖缓存，同一 Token 的后续请求即时生效。非全部数据范围账号只能配置自身拥有的权限点，避免借配置越权。
- **数据分级**：角色配置 `DataScope`（`ALL` / `DEPT_AND_CHILDREN` / `DEPT` / `SELF`），结合实际部门（物化路径/子树）计算可见数据范围。老板/管理员看全部；总监看所在业务中心及下属销售组；销售主管看所在销售组；销售人员仅本人。线索、商机、订单、单据、客户均保存归属部门快照（`owner_dept_id` / `applicant_dept_id`），由订单自动生成的结算单继承订单归属部门。
- **全链路数据范围校验**：所有列表、详情、修改、删除、状态流转、审核/办结、CSV 导出、下拉选项（客户/商机/员工）、绩效汇总与明细、看板与业务分析均应用数据范围；创建/变更负责人时校验目标用户必须在操作人范围内，防止把数据挂到范围外或通过 ID 访问他人数据。
- **系统防越权**：仅全部数据范围账号（老板/超级管理员）可维护组织架构、角色与权限；非全局范围账号不能分配 `ADMIN` 或 `DataScope=ALL` 的角色，不能管理范围外用户；超级管理员角色固定为全部数据范围与全部权限。
- `OperationAuditFilter` 自动记录所有 `POST / PUT / PATCH / DELETE` 写操作（含业务失败与异常），请求摘要中的 `password / secret / token` 字段自动替换为 `***`；操作日志查询支持操作人、模块、结果与时间范围筛选。
- 系统保护规则：不能禁用/删除当前登录账号；不能修改自己的角色；至少保留一个启用的超级管理员；超级管理员角色固定启用且权限不可修改。

## 数据库模型

首次启动自动创建 19 张业务表（另含 EF `__EFMigrationsHistory`）：

- 权限与审计：`sys_departments`（含 `type` 组织类型、`path` 物化路径、`leader_user_id`）、`sys_users`、`sys_roles`（含 `data_scope`）、`sys_permissions`、`sys_role_permissions`、`sys_user_permissions`（个人菜单权限覆盖）、`sys_operation_logs`
- 业务核心：`biz_customers`（含归属 `owner_id / owner_dept_id`）、`biz_orders`、`biz_documents`、`biz_document_audits`
- 线索商机与绩效：`biz_leads`、`biz_opportunities`、`perf_monthly_targets`（`biz_orders.opportunity_id` 外键关联商机；业务表均含归属部门快照）
- 运维调度：`ops_api_logs`、`ops_service_nodes`、`ops_sync_tasks`、`ops_scheduled_jobs`、`ops_job_logs`

迁移包含 `InitialCreate`、`AddCrmPipelineAndPerformance`、`AddOrgDataScopePermissions`；已有旧库升级启动时会自动应用新迁移并幂等补齐组织节点、岗位角色、账号、权限与存量数据的归属部门回填。

表名与列名统一 `snake_case`，字符集 `utf8mb4`，枚举以字符串存储。种子数据（仅空库首次写入）：

- 5 个组织节点（总公司 → 基础业务中心/创新业务中心 → 基础销售组/创新销售组）、7 个角色、**44 个权限点**、12 个账号
- 8 家客户、20 笔订单（12 已完成 / 3 处理中 / 3 待处理 / 2 已取消）
- 35 张业务单据（其中 11 张为订单结算单，覆盖全部 5 种状态）及对应审批历史
- 14 条线索（有效 12 条、无效 2 条，其中 7 条已转商机）、9 个商机（覆盖全部 5 个阶段，7 个由线索转化、2 个直接创建）
- 2 份当前月绩效指标（业务专员陈明、管理岗系统管理员），另有 1 名未配置员工用于演示“录入指标”快捷入口
- 500 条近 14 天 API 监控日志、5 个服务节点、3 个同步任务、3 个定时任务、36 条历史操作日志

> 种子数据的“今天”按首次启动时刻动态生成（包含零点后启动的兼容处理），因此任何时间首次启动都能在看板看到真实的当日数据。

## 主要 API

所有接口返回统一结构 `{ "code": 200, "message": "success", "data": ... }`；未登录返回 HTTP 401、无权限返回 HTTP 403，其余业务失败保持 HTTP 200 并通过 `code` 表达。分页统一返回 `{ items, total, page, pageSize }`。

| 模块 | 路由 |
| --- | --- |
| 认证 | `POST /api/auth/login`、`GET /api/auth/profile`、`PUT /api/auth/password` |
| 工作台 | `GET /api/dashboard/overview`、`GET /api/dashboard/trends?days=14`、`GET /api/dashboard/nodes` |
| 业务单据 | `GET/POST /api/documents`、`GET /api/documents/export`、`GET/PUT/DELETE /api/documents/{id}`、`POST /api/documents/{id}/submit`、`POST /api/documents/{id}/audit`、`POST /api/documents/{id}/complete` |
| 客户与订单 | `GET/POST /api/customers`、`GET /api/customers/options`、`PUT/DELETE /api/customers/{id}`、`GET/POST /api/orders`、`GET/PUT /api/orders/{id}`、`POST /api/orders/{id}/status`、`POST /api/orders/{id}/create-settlement` |
| 线索与商机 | `GET/POST /api/leads`、`GET/PUT /api/leads/{id}`、`POST /api/leads/{id}/convert`、`GET/POST /api/opportunities`、`GET/PUT /api/opportunities/{id}`、`GET /api/opportunities/options`、`POST /api/opportunities/{id}/stage` |
| 绩效自动核算 | `GET /api/performance/summary?month=YYYY-MM`、`GET /api/performance/detail?month=&userId=`、`POST /api/performance/targets`、`PUT /api/performance/targets/{id}` |
| 通用选项 | `GET /api/common/users`（按数据范围返回启用员工下拉） |
| 数据分析 | `GET /api/analytics/summary?days=14` |
| 运维与调度 | `GET /api/ops/api-logs`、`GET /api/ops/api-metrics`、`GET /api/ops/nodes`、`POST /api/ops/nodes/check`、`GET /api/ops/sync-tasks`、`POST /api/ops/sync-tasks/{id}/run`、`GET/POST /api/ops/jobs`、`PUT /api/ops/jobs/{id}`、`POST /api/ops/jobs/{id}/toggle`、`POST /api/ops/jobs/{id}/trigger`、`GET /api/ops/jobs/{id}/logs` |
| 系统管理 | `GET/POST/PUT/DELETE /api/sys/departments`、`GET/POST/PUT/DELETE /api/sys/users`、`POST /api/sys/users/{id}/reset-password`、`GET /api/sys/users/permission-tree`、`GET/PUT /api/sys/users/{id}/permissions`、`GET/POST/PUT/DELETE /api/sys/roles`、`GET /api/sys/roles/permissions/tree`、`PUT /api/sys/roles/{id}/permissions`、`GET /api/sys/operation-logs` |
| 健康检查 | `GET /api/health`（匿名，返回服务与数据库版本、服务器时间） |

开发环境可通过 Swagger UI 交互调试：`http://localhost:5000/swagger`（先调用 `/api/auth/login` 获取 Token，再点击 Authorize 填入）。

## 测试与验证

本项目在部署环境中完成了以下验证：

1. **后端构建**：`dotnet build -c Release` 0 错误 0 警告。
2. **前端构建**：`npm run build`（`vue-tsc --noEmit` 类型检查 + Vite 生产构建）0 错误。
3. **接口全流程自测**（真实 MySQL 5.7.44）：
   - 三个角色登录、错误密码/禁用账号拦截、401/403 跨角色越权访问；
   - 单据新增 → 编辑 → 提交 → 驳回 → 重新提交 → 审核并直接办结 / 普通通过 → 办结的完整状态机与审计轨迹；
   - 客户 CRUD、授信不足/占用中停用/关联订单删除保护；
   - 订单超额校验、状态流转、完成自动生成结算单、手动发起结算与重复结算保护；
   - 看板与 7/14/30 天分析聚合一致性；CSV 导出 BOM 与列头校验；
   - API 监控采集、监控接口自排除、慢接口/状态码分布、正常请求计数增长；
   - 节点真实巡检（MySQL 活跃连接 ≥ 1、探活延迟、缓存命中率）；
   - 同步任务：客户核验、过期日志清理（插入 40 天前日志后清理 1 条）、结算单补建；
   - 定时任务：新增/编辑/启停/立即触发（MANUAL）、**后台调度器 12 秒间隔任务自动触发（AUTO）**、日志落库；
   - 部门防环/重名/占用保护；角色权限树保存与权限缓存即时失效；用户禁用后旧 Token 401、重置密码、修改密码；自我保护与最后管理员保护；
   - 操作日志自动记录、密码脱敏为 `***`、失败操作 `isSuccess=false` 与错误原因、时间/模块/操作人/结果筛选。
   - **v1.1.0 绩效闭环**：线索新增/编辑/标记无效/转商机与重复转化保护；商机直接创建、阶段状态机、输单重新激活、已转订单锁定；商机转订单、重复关联保护、取消订单释放商机并二次转单、订单负责人继承商机归属销售；绩效指标录入/调整/重复校验/权限控制；有效线索、新增商机、完成订单变化后**综合达成率、等级、奖金、提成实时重算**且与公式逐项一致；普通员工仅能查看本人汇总与明细；旧库升级自动迁移并补齐新权限与种子数据。
4. **浏览器端到端验证**（Chromium，1600×1000 与 1366×768）：
   - 管理员/业务员/审核员登录与菜单差异、403 页面；
   - 业务员创建并提交单据 → 审核员直接办结 → 详情抽屉展示 JSON 载荷与时间线；
   - 管理员创建客户 → 查看订单 → 创建订单 → 开始处理 → 完成订单并自动生成结算单；
   - 任务“立即执行”通知与执行日志抽屉（AUTO + MANUAL）；
   - 顶栏全局单据号搜索直达、各页面无控制台错误；
   - 绩效页调整指标后综合达成率、奖金与应发合计即时变化；绩效明细抽屉核对加权得分、薪酬测算与贡献明细；
   - 商机页“转订单”自动预填订单表单并完成关联；业务员登录后绩效页仅展示本人、无指标录入入口；
   - 生产构建由后端单端口托管，静态资源与 SPA 深链正常。

## 说明与边界

- 本项目在 **MySQL 5.7.44** 上验证；若你的环境是 MySQL 8.0，把 `Database__ServerVersion`（或 `appsettings.json` 中 `Database:ServerVersion`）改为对应版本即可（如 `8.0.36`）。
- `API Gateway / Core Business Service / Data Sync Service` 三个节点当前共享同一个 .NET 宿主进程，因此 CPU/内存/GC 等进程级指标相同是如实反映，并非重复假数据；可通过多实例部署扩展为真实多节点。
- `Permission Cache` 使用的是进程内 `IMemoryCache`（角色权限缓存），并非 Redis；如生产需要多实例共享缓存，可将 `IPermissionService` 替换为 Redis 实现。
- 种子数据只用于演示与验收，其中的客户、联系人、金额、日志均为模拟数据；正式使用前请在空库中重新初始化并修改所有默认密码。
- 真实数据库连接串、JWT 密钥等敏感信息只通过环境变量或本地 `.env` 提供，仓库内仅包含占位符（`.env.example`）。
- 绩效核算权重固定为有效线索 10% / 新增商机 20% / 成交订单数 15% / 成交金额 55%，奖金封顶 2 倍基数；当前为应用内常量（`PerformanceService`），如需按团队/岗位差异化权重，可在此基础上扩展为可配置规则表。
- 绩效按“员工 + 自然月”自动实时计算，不做月末快照归档；目标数、提成比例与奖金基数可按月调整，调整后当月核算结果立即按新规则重算。
- ECharts 与 Element Plus 采用全量引入以换取开发简洁，生产构建会给出 vendor 包体积提示，可接受；后续可按需引入优化体积。

## 版本记录

- **权限重构（当前工作区）**：新增组织类型与物化路径、岗位角色（老板/总监/销售主管/销售人员）与数据范围（全部/本部门及下级/仅本人）、个人菜单权限覆盖、业务归属部门快照与全链路数据范围校验（含详情/写操作/导出/绩效/看板/分析），迁移 `AddOrgDataScopePermissions`。
- **v1.1.0**：新增线索管理、商机管理、线索转商机、商机转订单、月度绩效指标录入与绩效自动核算（综合达成率/等级/奖金/提成/明细追溯），数据库迁移 `AddCrmPipelineAndPerformance`，权限点扩充至 44 个。
- **v1.0.0**：业务单据审批、客户订单、数据分析、API 监控、服务节点巡检、数据同步、任务调度与 RBAC 系统管理首个可运行版本。

## License

[MIT](LICENSE) © 2026 yangjinhe
