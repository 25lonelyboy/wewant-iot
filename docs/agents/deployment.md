# 部署

本仓库的**部署基线**（见 [GLOSSARY.md](../../GLOSSARY.md) 与 [ADR-0030](../adr/0030-deployment-baseline.md)）采用单节点 Docker Compose 形态：跨端编排位于 `deploy/compose/compose.yaml`，站点取值与密钥由未跟踪的 `deploy/compose/.env` 注入，镜像在所属端构建。应用配置键的权威清单见 [backend.md](backend.md#配置)，本文件只写部署侧操作口径。

## 拓扑与端口

Compose 栈默认项目名为 `wewant-iot`，包含以下服务，均使用 `restart: unless-stopped`：

- `postgres`：`postgres:17-alpine`，数据持久化到命名卷 `postgres-data`（默认卷名 `wewant-iot_postgres-data`）。健康检查使用 `pg_isready`。
- `api`：由 `backend/Dockerfile` 构建的 `wewant-iot/api` 镜像，仅加入 Compose 内部网络、不发布宿主机端口，容器内监听 8080；启动顺序等待 `postgres` 健康就绪。健康检查同时请求 `http://127.0.0.1:8080/health/live` 与 `http://127.0.0.1:8080/health/ready`。

判活与就绪语义：`/health/live` 不检查依赖，进程存活即返回 200；`/health/ready` 包含平台治理数据库连通性检查，数据库不可连接时返回 503。数据库停止时 API 的 ready 不健康，但 live 与进程本身不受影响。由于 API 容器的健康检查同时请求两条端点，数据库不可用期间容器健康状态为 unhealthy（进程不退出，不触发 `restart`）；数据库恢复后健康状态随之恢复。

端口默认值与调整：

| 服务 | 默认发布 | 调整方式 |
|------|----------|----------|
| `postgres` | `127.0.0.1:5432`，仅部署机回环可达，供本机工具连接查看 | `.env` 的 `POSTGRES_PORT` 改端口；`POSTGRES_BIND_ADDRESS` 改绑定地址。绑定到非回环地址会把数据库暴露到网络，须按现场网络策略配套防火墙与访问控制 |
| `api` | 不发布宿主机端口，仅在 Compose 网络内以 `api:8080` 访问 | 基线不提供对外发布端口；部署验收或排障在容器内访问 |

## 依赖前提

- 单机 Linux x86_64，Docker Engine 与 Compose v2（开发机 Docker Desktop 按同构环境对待）。
- 构建镜像与还原依赖需要访问镜像仓库与 NuGet 源；运行态不需要外网。
- 宿主机默认回环端口 5432 未被占用；被占用时用 `POSTGRES_PORT` 调整。

## 配置与密钥

- 部署方将 `deploy/compose/.env.example` 复制为同目录的 `deploy/compose/.env` 并收紧权限（`chmod 600`）。`.env`、`.env.*` 与 `deploy/compose/certs/` 均被仓库忽略；填写后的 `.env`、证书与私钥不提交。
- `.env.example` 逐项列出部署所需键名、必填或可选、格式与获取方式；后端配置键统一使用双下划线形式（如 `Platform__TenantId`），与后端配置源一一对应，权威清单见 [backend.md](backend.md#配置)。
- Compose 默认把同目录 `.env` 经 `env_file` 注入 `api`，并用它插值 PostgreSQL 凭据、端口与日志轮转参数；隔离验证时用 `--env-file <文件>` 指定 Compose 插值文件，并用 `WEWANT_ENV_FILE=<文件>` 让 `api` 的 `env_file` 读取同一文件。
- `postgres` 服务只接收 `POSTGRES_DB`、`POSTGRES_USER`、`POSTGRES_PASSWORD` 三项凭据；`api` 的 `ConnectionStrings__Platform` 由 Compose 按这三项生成（主机为服务名 `postgres`、端口 5432），无需在 `.env` 中重复填写连接串。
- `.env.example` 中的必填键缺失或非法时：Compose 在插值 `POSTGRES_*` 时直接报错；其余配置由 API 在启动校验阶段报出具体键并让宿主启动失败，不静默运行在错误站点身份、连接串或密钥上。
- 证书与私钥目录 `deploy/compose/certs/` 被仓库忽略；仓库不提交任何证书或私钥。

## 首次启动与引导管理员

1. 准备配置：将 `.env.example` 复制为同目录 `.env` 并设为 600 权限，按模板注释逐项填写必填键；密钥与口令不要留在对话、日志或提交中。

   ```bash
   cp deploy/compose/.env.example deploy/compose/.env
   chmod 600 deploy/compose/.env
   ```

2. 启动栈并从源码构建镜像：

   ```bash
   docker compose -f deploy/compose/compose.yaml up -d --build
   ```

3. 观察健康状态：

   ```bash
   docker compose -f deploy/compose/compose.yaml ps
   ```

   `postgres` 变为 healthy 后 `api` 才会启动。API 启动时在 PostgreSQL advisory lock 下自动应用迁移（`Platform__Persistence__ApplyMigrationsOnStartup` 默认 `true`）；迁移失败、配置缺失或非法时宿主启动失败。空库首次启动按 `Platform__Auth__BootstrapAdmin__Username` 与 `Platform__Auth__BootstrapAdmin__Password` 创建唯一引导管理员并写入审计与安全事件；账号表非空时忽略引导管理员配置。

4. 验证运行面：

   ```bash
   docker compose -f deploy/compose/compose.yaml exec api curl -fsS http://127.0.0.1:8080/health/live
   docker compose -f deploy/compose/compose.yaml exec api curl -fsS http://127.0.0.1:8080/health/ready
   psql -h 127.0.0.1 -p <POSTGRES_PORT> -U <POSTGRES_USER> -d <POSTGRES_DB> -c 'select 1'
   ```

   两条健康检查都应返回 200；`POSTGRES_PORT` 默认 5432。本机工具经 `127.0.0.1` 与 `.env` 中的数据库凭据可连接 PostgreSQL。

5. 确认引导管理员创建成功后，从 `.env` 删除 `Platform__Auth__BootstrapAdmin__Username`、`Platform__Auth__BootstrapAdmin__Password` 与可选显示名，再重建 API 容器使容器环境不再携带初始口令：

   ```bash
   docker compose -f deploy/compose/compose.yaml up -d --force-recreate api
   ```

   非空库忽略引导管理员配置，后续启动不再需要这三项。若仍需要创建管理员，先修正配置再启动，不要把引导口令长期留在部署环境中。

## 数据卷与配置配对

- 命名卷 `postgres-data` 中的数据与站点身份、签名密钥及数据库凭据绑定：持久化栈必须成对保留该卷与同一份 `deploy/compose/.env`（`Platform__TenantId`、`Platform__FactoryId`、`Platform__Auth__SigningKeyId`/`SigningKey` 与 `POSTGRES_*`）。更换上述配置后不得继续使用旧数据卷，应按新站点重新初始化数据卷与引导管理员。
- 使用临时配置（部署验收或隔离验证）时必须同时使用独立 Compose 项目名与临时卷，结束后清理，不得连接持久化栈的命名卷；`WEWANT_ENV_FILE` 指向的临时配置只与独立项目名和临时卷配套使用。
- 清空数据只能显式执行 `docker compose -f deploy/compose/compose.yaml down -v`；常规 `down`、容器重建与 `up -d` 保留命名卷与其中数据。

## 日常开发

日常开发使用本机工具链（Vite、dotnet 原生运行）；只需数据库时用 Compose 单起 PostgreSQL：

```bash
docker compose -f deploy/compose/compose.yaml up -d postgres
```

此时 `.env` 至少填写 `POSTGRES_DB`、`POSTGRES_USER`、`POSTGRES_PASSWORD`（其余键可留空），本机原生运行的 API 通过环境变量或命令行提供其余配置并连接 `127.0.0.1:5432`。停止数据库用 `docker compose -f deploy/compose/compose.yaml down postgres`；数据保留在命名卷中，需要连同数据清除时显式使用 `down -v`。

## 运行保障与日志

- 镜像：`backend/Dockerfile` 多阶段构建，SDK 阶段以 `--locked-mode` 还原 NuGet 锁文件，运行时镜像运行在非 root 用户（基础镜像的 `APP_UID`）并安装 `tzdata` 与 `curl`，支持 IANA 工厂时区与容器健康检查；`backend/.dockerignore` 排除构建产物与测试项目。
- 日志：API 控制台输出结构化 JSON（含作用域、UTC 时间戳与可解析的 `traceId`），不写容器内文件；PostgreSQL 与 API 均使用 `json-file` 驱动，默认 `max-size: 10m`、`max-file: 3`，由 `.env` 的 `LOG_MAX_SIZE`、`LOG_MAX_FILE` 覆盖。
- 查看日志与排障入口：

  ```bash
  docker compose -f deploy/compose/compose.yaml logs -f api
  docker compose -f deploy/compose/compose.yaml logs postgres
  docker compose -f deploy/compose/compose.yaml config
  ```

- 停止与重建：`docker compose -f deploy/compose/compose.yaml down` 停止并删除容器但保留命名卷；`up -d` 重建容器后数据仍在命名卷中。

## 覆盖边界

Compose 编排与本文覆盖 API 与 PostgreSQL 的运行；以下部署基线能力尚未覆盖：Web 同源 HTTPS 入口与证书挂载（#198）、部署验收与定时部署检查（#199、#200）、备份恢复与升级回退（#201）。
