# 部署

本仓库的**部署基线**（见 [GLOSSARY.md](../../GLOSSARY.md) 与 [ADR-0030](../adr/0030-deployment-baseline.md)）采用单节点 Docker Compose 形态：跨端编排位于 `deploy/compose/compose.yaml`，站点取值与密钥由未跟踪的 `deploy/compose/.env` 注入，镜像在所属端构建。应用配置键的权威清单见 [backend.md](backend.md#配置)，本文件只写部署侧操作口径。

## 拓扑与端口

Compose 栈默认项目名为 `wewant-iot`，包含以下服务，均使用 `restart: unless-stopped`：

- `postgres`：`postgres:17-alpine`，数据持久化到命名卷 `postgres-data`（默认卷名 `wewant-iot_postgres-data`）。健康检查使用 `pg_isready`。
- `api`：由 `backend/Dockerfile` 构建的 `wewant-iot/api` 镜像，仅加入 Compose 内部网络、不发布宿主机端口，容器内监听 8080；启动顺序等待 `postgres` 健康就绪。健康检查同时请求 `http://127.0.0.1:8080/health/live` 与 `http://127.0.0.1:8080/health/ready`。API 只信任入口代理地址（`WEWANT_WEB_IP`）发来的 `X-Forwarded-Proto` 与 `X-Forwarded-Host` 转发头，用于还原入口协议与原始主机名；其他来源的转发头不参与安全判定。
- `web`：由 `web/Dockerfile` 构建的 `wewant-iot/web` 镜像，最终阶段基于非 root 的 Nginx 提供 Web 静态资源，同时作为唯一对外同源 HTTPS 入口：终止 TLS，把 `/api` 与 `/health` 反向代理到 `api:8080`，并在转发时重写 `Host`、`X-Forwarded-Proto` 与 `X-Forwarded-Host`。启动顺序等待 `api` 健康就绪；证书目录只读挂载自 `deploy/compose/certs/`。

判活与就绪语义：`/health/live` 不检查依赖，进程存活即返回 200；`/health/ready` 包含平台治理数据库连通性检查，数据库不可连接时返回 503。数据库停止时 API 的 ready 不健康，但 live 与进程本身不受影响。由于 API 容器的健康检查同时请求两条端点，数据库不可用期间容器健康状态为 unhealthy（进程不退出，不触发 `restart`）；数据库恢复后健康状态随之恢复。

端口默认值与调整：

| 服务 | 默认发布 | 调整方式 |
|------|----------|----------|
| `web` | `0.0.0.0:443`（容器内 8443），唯一对外入口 | `.env` 的 `WEB_HTTPS_PORT` 改宿主机端口 |
| `postgres` | `127.0.0.1:5432`，仅部署机回环可达，供本机工具连接查看 | `.env` 的 `POSTGRES_PORT` 改端口；`POSTGRES_BIND_ADDRESS` 改绑定地址。绑定到非回环地址会把数据库暴露到网络，须按现场网络策略配套防火墙与访问控制 |
| `api` | 不发布宿主机端口，仅在 Compose 网络内以 `api:8080` 访问 | 基线不提供对外发布端口；部署验收或排障在容器内访问 |

内部网络使用 `bridge`，子网与 Web 入口固定地址由部署方在 `.env` 中按现场网络规划填写 `WEWANT_NETWORK_SUBNET` 与 `WEWANT_WEB_IP`（子网与地址由现场分配，仓库不内嵌默认值；Web 地址须落在子网内），API 与 PostgreSQL 地址由 Compose 动态分配；API 的可信代理地址取自 `WEWANT_WEB_IP`。地址冲突或网络策略调整时修改这两项；端口与网段策略按现场网络与防火墙要求调整，不假设固定拓扑。

## 依赖前提

- 单机 Linux x86_64，Docker Engine 与 Compose v2（开发机 Docker Desktop 按同构环境对待）。
- 构建镜像与还原依赖需要访问镜像仓库、NuGet 源与 npm 源；运行态不需要外网。
- 宿主机默认回环端口 5432 与入口 HTTPS 端口 443 未被占用；被占用时用 `POSTGRES_PORT`、`WEB_HTTPS_PORT` 调整。
- 入口启动前须准备好部署方提供的证书与私钥（`deploy/compose/certs/server.crt`、`server.key`）；缺失或不可读时入口容器启动失败。

## 配置与密钥

- 部署方将 `deploy/compose/.env.example` 复制为同目录的 `deploy/compose/.env` 并收紧权限（`chmod 600`）。`.env`、`.env.*` 与 `deploy/compose/certs/` 均被仓库忽略；填写后的 `.env`、证书与私钥不提交。
- `.env.example` 逐项列出部署所需键名、必填或可选、格式与获取方式；后端配置键统一使用双下划线形式（如 `Platform__TenantId`），与后端配置源一一对应，权威清单见 [backend.md](backend.md#配置)。
- Compose 默认把同目录 `.env` 经 `env_file` 注入 `api`，并用它插值 PostgreSQL 凭据、端口、入口端口、内部网络地址与日志轮转参数；隔离验证时用 `--env-file <文件>` 指定 Compose 插值文件，并用 `WEWANT_ENV_FILE=<文件>` 让 `api` 的 `env_file` 读取同一文件。
- `postgres` 服务只接收 `POSTGRES_DB`、`POSTGRES_USER`、`POSTGRES_PASSWORD` 三项凭据；`api` 的 `ConnectionStrings__Platform` 由 Compose 按这三项生成（主机为服务名 `postgres`、端口 5432），无需在 `.env` 中重复填写连接串。转发头信任地址由 Compose 按 `WEWANT_WEB_IP` 注入 `Platform__Http__TrustedProxies__0`，无需另配。
- `.env.example` 中的必填键缺失或非法时：Compose 在插值 `POSTGRES_*` 时直接报错；其余配置由 API 在启动校验阶段报出具体键并让宿主启动失败，不静默运行在错误站点身份、连接串或密钥上。
- 证书与私钥目录 `deploy/compose/certs/` 被仓库忽略；仓库不提交任何证书或私钥。部署方将证书与私钥准备为同目录的 `server.crt`（服务器证书或完整链）与 `server.key`（私钥），入口容器只读挂载该目录。入口以非 root 用户（UID 101）运行，证书与私钥须对该用户可读（例如 `chown 101:101` 或将私钥设为组 101 可读的 `640`），私钥不设为全局可读。
- 本地与测试使用自签证书放在未跟踪目录，不假设 ACME：

  ```bash
  mkdir -p deploy/compose/certs
  openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 365 \
    -subj "/CN=localhost" -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" \
    -keyout deploy/compose/certs/server.key -out deploy/compose/certs/server.crt
  chown 101:101 deploy/compose/certs/server.key deploy/compose/certs/server.crt
  ```

  无法调整属主时，在本地未跟踪目录中至少保证容器用户可读；使用完毕删除该目录，不提交证书或私钥。

## 首次启动与引导管理员

1. 准备配置：将 `.env.example` 复制为同目录 `.env` 并设为 600 权限，按模板注释逐项填写必填键；密钥与口令不要留在对话、日志或提交中。

   ```bash
   cp deploy/compose/.env.example deploy/compose/.env
   chmod 600 deploy/compose/.env
   ```

2. 准备证书：按[配置与密钥](#配置与密钥)放置部署方提供的 `deploy/compose/certs/server.crt` 与 `server.key`，或使用文档化命令生成本地自签证书（仅本地与测试）。

3. 启动栈并从源码构建镜像：

   ```bash
   docker compose -f deploy/compose/compose.yaml up -d --build
   ```

4. 观察健康状态：

   ```bash
   docker compose -f deploy/compose/compose.yaml ps
   ```

   `postgres` 变为 healthy 后 `api` 才会启动，`api` 变为 healthy 后 `web` 才会启动。API 启动时在 PostgreSQL advisory lock 下自动应用迁移（`Platform__Persistence__ApplyMigrationsOnStartup` 默认 `true`）；迁移失败、配置缺失或非法时宿主启动失败。空库首次启动按 `Platform__Auth__BootstrapAdmin__Username` 与 `Platform__Auth__BootstrapAdmin__Password` 创建唯一引导管理员并写入审计与安全事件；账号表非空时忽略引导管理员配置。

5. 验证运行面（自签证书用 `--cacert deploy/compose/certs/server.crt`，部署方证书按其 CA 校验；入口端口按 `WEB_HTTPS_PORT`）：

   ```bash
   curl -fsS --cacert deploy/compose/certs/server.crt https://localhost/ | head -n 1
   curl -fsS --cacert deploy/compose/certs/server.crt https://localhost/health/live
   curl -fsS --cacert deploy/compose/certs/server.crt https://localhost/health/ready
   docker compose -f deploy/compose/compose.yaml exec api curl -fsS http://127.0.0.1:8080/health/live
   psql -h 127.0.0.1 -p <POSTGRES_PORT> -U <POSTGRES_USER> -d <POSTGRES_DB> -c 'select 1'
   ```

   HTTPS 入口的静态资源与两条健康检查都应返回 200；`POSTGRES_PORT` 默认 5432。本机工具经 `127.0.0.1` 与 `.env` 中的数据库凭据可连接 PostgreSQL。API 不在宿主机发布端口，直接访问 API 不可达；PostgreSQL 默认只发布到回环地址。浏览器经 HTTPS 入口完成登录、刷新、登出与改密，响应带 HSTS，refresh Cookie 为 `__Secure-wewant_refresh`（`HttpOnly`、`Secure`、`SameSite=Lax`、`Path=/api/v1/auth`），CORS 白名单默认保持空集合。

6. 确认引导管理员创建成功后，从 `.env` 删除 `Platform__Auth__BootstrapAdmin__Username`、`Platform__Auth__BootstrapAdmin__Password` 与可选显示名，再重建 API 容器使容器环境不再携带初始口令：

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

- 镜像：`backend/Dockerfile` 多阶段构建，SDK 阶段以 `--locked-mode` 还原 NuGet 锁文件，运行时镜像运行在非 root 用户（基础镜像的 `APP_UID`）并安装 `tzdata` 与 `curl`，支持 IANA 工厂时区与容器健康检查；`backend/.dockerignore` 排除构建产物与测试项目。`web/Dockerfile` 多阶段构建，Node 阶段以 `--frozen-lockfile` 还原 pnpm 锁文件并构建静态产物，运行时只含非 root Nginx 与静态产物，不含 Node 构建工具链；`web/Dockerfile.dockerignore` 收敛构建上下文。
- 入口：`web` 容器的 Nginx 是唯一对外入口，终止 TLS 并把 `/api`、`/health` 反向代理到 `api:8080`；代理始终用入口收到的 `Host` 覆盖 `Host`、`X-Forwarded-Proto` 与 `X-Forwarded-Host`，因此客户端自带的同名转发头不会透传到 API。后端只信任 `WEWANT_WEB_IP` 的转发头，未配置可信代理时不启用转发头处理。
- 日志：API 与 Nginx 的控制台输出不写容器内文件；PostgreSQL、API 与 Web 均使用 `json-file` 驱动，默认 `max-size: 10m`、`max-file: 3`，由 `.env` 的 `LOG_MAX_SIZE`、`LOG_MAX_FILE` 覆盖。
- 查看日志与排障入口：

  ```bash
  docker compose -f deploy/compose/compose.yaml logs -f web
  docker compose -f deploy/compose/compose.yaml logs -f api
  docker compose -f deploy/compose/compose.yaml logs postgres
  docker compose -f deploy/compose/compose.yaml config
  ```

- 停止与重建：`docker compose -f deploy/compose/compose.yaml down` 停止并删除容器但保留命名卷；`up -d` 重建容器后数据仍在命名卷中。

## 部署验收

`pnpm check:deploy` 是产品栈的黑盒部署验收冒烟，需要可用的 Docker（Docker Engine 或 Docker Desktop 与 Compose v2）以及用于生成临时自签证书的 `openssl`：

- 从源码构建 `wewant-iot/api` 与 `wewant-iot/web` 镜像；
- 在操作系统临时目录生成临时部署配置：临时自签证书（`CN=localhost`，SAN 覆盖 `localhost` 与 `127.0.0.1`，只读挂载到入口容器）、随机 ES256 签名密钥、临时租户与工厂 UUID、临时引导管理员用户名与随机口令、临时 PostgreSQL 凭据、空闲的宿主机 HTTPS 与 PostgreSQL 回环端口、不与现有 Docker 网络冲突的内部子网与入口固定地址；
- 以独立的 Compose 项目名（`wewant-iot-smoke-<随机>`）、隔离端口与临时命名卷启动隔离栈，不读取或修改 `deploy/compose/.env`、`deploy/compose/certs/` 与任何已有部署的容器、网络或数据卷；临时证书只读挂载到入口容器，不落入 `deploy/compose/certs/`，也不改动基线 `compose.yaml`；
- 等待 `postgres` healthy → `api` healthy → `web` running 后，使用临时自签证书做 CA 校验（不关闭证书校验）经 HTTPS 入口断言：`GET /health/live` 与 `GET /health/ready` 返回 200；引导管理员 `POST /api/v1/auth/login` 返回 200 的 `SessionGrant` 并设置 `__Secure-wewant_refresh`（`HttpOnly`、`Secure`、`SameSite=Lax`、`Path=/api/v1/auth`）；同源 Origin 下 `POST /api/v1/auth/refresh` 返回 200 并轮换 Cookie；`POST /api/v1/auth/logout` 返回 204 并清除 Cookie；宿主机回环临时端口可连接 PostgreSQL；
- 任一步骤失败时输出本次隔离项目的各容器状态与日志，以定位入口代理、API 启动或健康检查问题；
- 无论成功、失败或中断，结束时只针对本次隔离项目停止并删除容器、网络与临时卷，并删除临时目录与临时证书/配置。运行后本机不应残留本次冒烟的项目资源。
- 定时部署检查工作流（`.github/workflows/deploy-check.yml`，固定作业名「部署检查」）在每日 UTC 定时与手动触发时复用同一条 `pnpm check:deploy`，不随 PR 触发；触发与作业名口径见 [toolchain.md](toolchain.md#钩子与-ci)。

## 覆盖边界

Compose 编排与本文覆盖 Web 同源 HTTPS 入口、证书挂载、API 与 PostgreSQL 的运行与部署验收；以下部署基线能力尚未覆盖：备份恢复与升级回退（#201）。
